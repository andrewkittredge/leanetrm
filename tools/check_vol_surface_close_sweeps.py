#!/usr/bin/env python3
"""Native PostgreSQL 19 qualification for D512 Phase B (D519): scheduled close-triggered
volatility surface fitting sweeps (0472_vol_surface_close_sweeps.sql)."""
import argparse
from datetime import datetime, timedelta, timezone
import json
import os
from pathlib import Path
import shlex
import shutil
import subprocess
import sys
import tempfile
from uuid import uuid4

SOURCE = Path(__file__).resolve().parents[1]
MIGRATION = '0472_vol_surface_close_sweeps.sql'
MODEL = 'smile_quadratic_log_moneyness_v1'
CRR = 'american_futures_option_crr_v1'

GUARDED_FUNCTIONS = (
    'automation.admit_occurrence_inputs()',
    'automation.authorized(automation.jobs)',
    'automation.pilot_authorized(automation.jobs,uuid)',
    'automation.pilot_service_eligible(automation.jobs,automation.workers)',
    'security.has_permission(text)',
    'security.authority_until(text)',
    'automation.edit_reason(automation.jobs)',
    'automation.finish_run(uuid,bigint,uuid,boolean,text,timestamp with time zone)',
    'risk.authorized(risk.jobs)',
)

parser = argparse.ArgumentParser(description='Qualify 0472 scheduled close-triggered volatility surface sweeps.')
parser.add_argument('--pg-bin', type=Path, required=True)
PG = parser.parse_args().pg_bin.resolve()
sys.path.insert(0, str(SOURCE / 'tools'))
from assistant_context import check_guard, migration_body
from preview_fixture import fixture as baseline
from exchange_fixture import fixture as exchange
from native_read_transport import NativeReadTransport
from seed_fixture_market import load_market
from seed_session_closes import publish_session, record_close

env = {k: v for k, v in os.environ.items() if not k.startswith('PG')}
env['PGTZ'] = 'UTC'
owned = Path(tempfile.mkdtemp(prefix='openetrm-vol-sweep-', dir='/tmp')).resolve()
data = owned / 'data'
marker = str(uuid4())
(owned / '.check-owned').write_text(marker)
port = '55471'
psql = [str(PG / 'psql'), '-X', '-h', str(owned), '-p', port, '-U', 'preview_owner', '-d', 'postgres', '-qAt', '-v', 'ON_ERROR_STOP=1']
transport = None


def query(sql, checked=True):
    r = subprocess.run(psql, input=transport.prepare(sql) if transport else sql, text=True, capture_output=True, env=env, timeout=60, cwd=SOURCE)
    if checked and r.returncode:
        raise RuntimeError(r.stderr)
    if transport and r.returncode == 0:
        r.stdout = transport.receive(r.stdout)
    return r.stdout.strip() if checked else r


def literal(value):
    return "'" + str(value).replace("'", "''") + "'"


def jlit(value):
    return literal(json.dumps(value)) + '::jsonb'


def check(name, condition, actual=None):
    assert condition, f'{name}: {actual}'
    print('PASS ' + name, flush=True)


def expect_error(sql, fragment, label):
    r = query(sql, checked=False)
    assert r.returncode != 0 and fragment in r.stderr, f'{label}: expected {fragment!r}, got rc={r.returncode} stderr={r.stderr!r}'
    print('PASS ' + label, flush=True)


startup_attempted = False
try:
    subprocess.run([str(PG / 'initdb'), '-D', str(data), '--auth-local=trust', '--auth-host=reject', '--encoding=UTF8', '--locale=C',
                    '--no-instructions', '--username=preview_owner'], check=True, capture_output=True, env=env, cwd=SOURCE)
    startup_attempted = True
    subprocess.run([str(PG / 'pg_ctl'), '-D', str(data), '-w', '-t', '15', '-l', str(owned / 'postgres.log'), '-o',
                    shlex.join(['-k', str(owned), '-h', '', '-p', port, '-c', 'track_commit_timestamp=on']), 'start'],
                   check=True, capture_output=True, env=env, cwd=SOURCE)
    assert Path(query('SHOW data_directory;')).resolve() == data

    migrations = sorted((SOURCE / 'db/migrations').glob('[0-9][0-9][0-9][0-9]_*.sql'))
    target_path = next((p for p in migrations if p.name == MIGRATION), None)
    assert target_path is not None, f'Missing migration {MIGRATION}'
    prior = [p for p in migrations if p.name < MIGRATION]
    later = [p for p in migrations if p.name > MIGRATION]
    query((SOURCE / 'db/bootstrap.sql').read_text() + '\n' + '\n'.join(p.read_text() for p in prior))

    # 1. Upgrade guards: refuse tampered wrapped functions and automation.jobs constraints.
    sql_0472 = target_path.read_text()
    check_guard(query, sql_0472, '0472', 'vol_surface_sweep_upgrade',
                [(f"ALTER FUNCTION {sig} SET work_mem='64kB';", sig) for sig in GUARDED_FUNCTIONS])
    for cname, replacement in (
        ('jobs_operation_check', "CHECK(operation IS NOT NULL)"),
        ('jobs_check', "CHECK(operation IS NOT NULL)"),
    ):
        r = query(f"BEGIN;ALTER TABLE automation.jobs DROP CONSTRAINT {cname};"
                  f"ALTER TABLE automation.jobs ADD CONSTRAINT {cname} {replacement};"
                  + migration_body(sql_0472) + "ROLLBACK;", checked=False)
        assert r.returncode != 0 and 'vol_surface_sweep_upgrade' in r.stderr, f'Guard for {cname} failed: {r.stderr}'
        print(f'PASS migration 0472 refuses tampered constraint {cname}', flush=True)

    query(sql_0472 + '\n' + '\n'.join(p.read_text() for p in later))

    # 2. Seed baseline + exchange fixture (real option products, published definitions, shock defaults, closes).
    transport = NativeReadTransport()
    reference, market, security, baseline_manifest = baseline(SOURCE)
    query(reference)
    security = load_market(query, market, security, baseline_manifest)
    if security.strip():
        query(security)
    reference, market, security, trading, manifest = exchange(SOURCE)
    query(reference)
    security = load_market(query, market, security, manifest)
    if security.strip():
        query(security)
    query(trading)

    catalog = manifest['catalogId']
    tenant = manifest['tenantId']
    workspace = manifest['workspaceId']
    revision = manifest['revisionId']
    ref_catalog = manifest['referenceCatalogId']
    ref_revision = manifest['referenceRevisionId']

    # Provision roles, logins, and principals:
    # - vol_sweeper (human): ONLY RunJobs, ReadMarketData, ReadTrades, PublishMarketData (NO AmendTrade, NO BookTrade!)
    # - vol_reader (human): RunJobs, ReadMarketData, ReadTrades (missing PublishMarketData)
    # - vol_agent (agent): delegated all 4 permissions by vol_sweeper (still MUST be refused!)
    # - vol_sweep_service (service) + dedicated scheduler/runtime PG logins: ONLY the 4 required permissions (NO AmendTrade/BookTrade!)
    sweeper_id = str(uuid4())
    reader_id = str(uuid4())
    agent_id = str(uuid4())
    delegation_id = str(uuid4())
    service_id = str(uuid4())
    role_sweeper = str(uuid4())
    role_reader = str(uuid4())
    scheduler_login = 'vol_sweep_sched_login'
    runtime_login = 'vol_sweep_rt_login'

    query(f"""
DO $$ BEGIN
 IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname={literal(scheduler_login)}) THEN
  CREATE ROLE {scheduler_login} LOGIN INHERIT IN ROLE openetrm_scheduler;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname={literal(runtime_login)}) THEN
  CREATE ROLE {runtime_login} LOGIN INHERIT IN ROLE openetrm_runtime;
 END IF;
END $$;
INSERT INTO security.principals(id,kind,enabled) VALUES
 ({literal(sweeper_id)},'human',true),
 ({literal(reader_id)},'human',true),
 ({literal(agent_id)},'agent',true),
 ({literal(service_id)},'service',true);
INSERT INTO security.workspace_memberships(tenant_id,workspace_id,principal_id,login_handle,display_name,enabled,version) VALUES
 ({literal(tenant)},{literal(workspace)},{literal(sweeper_id)},'vol_sweeper','Synthetic Vol Sweeper',true,1),
 ({literal(tenant)},{literal(workspace)},{literal(reader_id)},'vol_reader','Synthetic Vol Reader',true,1),
 ({literal(tenant)},{literal(workspace)},{literal(agent_id)},'vol_agent','Synthetic Vol Agent',true,1),
 ({literal(tenant)},{literal(workspace)},{literal(service_id)},'vol_sweep_service','Synthetic Vol Sweep Service',true,1);
INSERT INTO security.roles(id,code,name) VALUES
 ({literal(role_sweeper)},'synthetic_vol_sweeper','Synthetic Vol Sweeper'),
 ({literal(role_reader)},'synthetic_vol_reader','Synthetic Vol Reader');
INSERT INTO security.role_permissions(role_id,permission) VALUES
 ({literal(role_sweeper)},'RunJobs'),({literal(role_sweeper)},'ReadMarketData'),
 ({literal(role_sweeper)},'ReadTrades'),({literal(role_sweeper)},'PublishMarketData'),
 ({literal(role_sweeper)},'CreateDelegations'),
 ({literal(role_reader)},'RunJobs'),({literal(role_reader)},'ReadMarketData'),({literal(role_reader)},'ReadTrades');
INSERT INTO security.role_grants(id,principal_id,role_id,tenant_id,workspace_id,granted_from,granted_to,revoked) VALUES
 (gen_random_uuid(),{literal(sweeper_id)},{literal(role_sweeper)},{literal(tenant)},{literal(workspace)},now()-interval '1 hour',now()+interval '2 days',false),
 (gen_random_uuid(),{literal(reader_id)},{literal(role_reader)},{literal(tenant)},{literal(workspace)},now()-interval '1 hour',now()+interval '2 days',false),
 (gen_random_uuid(),{literal(agent_id)},'a0000000-0000-0000-0000-000000000007',{literal(tenant)},{literal(workspace)},now()-interval '1 hour',now()+interval '2 days',false),
 (gen_random_uuid(),{literal(service_id)},{literal(role_sweeper)},{literal(tenant)},{literal(workspace)},now()-interval '1 hour',now()+interval '2 days',false);
INSERT INTO security.agent_delegations(id,agent_id,delegator_id,tenant_id,workspace_id,granted_from,granted_to,revoked)
VALUES ({literal(delegation_id)},{literal(agent_id)},{literal(sweeper_id)},{literal(tenant)},{literal(workspace)},now()-interval '1 hour',now()+interval '2 days',false);
INSERT INTO security.delegation_permissions(delegation_id,permission)
VALUES ({literal(delegation_id)},'RunJobs'),({literal(delegation_id)},'ReadMarketData'),
       ({literal(delegation_id)},'ReadTrades'),({literal(delegation_id)},'PublishMarketData');
INSERT INTO automation.workers(login,principal_id,tenant_id,workspace_id,kind)
VALUES ({literal(scheduler_login)},{literal(service_id)},{literal(tenant)},{literal(workspace)},'scheduler');
INSERT INTO automation.pilot_runtime_logins(worker_login,runtime_login,catalog_id)
VALUES ({literal(scheduler_login)},{literal(runtime_login)},{literal(catalog)});
""")

    def as_actor(actor_id, body_sql, delegation=None):
        token = str(uuid4())
        del_expr = 'NULL' if delegation is None else literal(delegation)
        return query(f"""
INSERT INTO security.request_contexts(id,actor_id,tenant_id,workspace_id,delegation_id,runtime_login,expires_at)
VALUES ({literal(token)},{literal(actor_id)},{literal(tenant)},{literal(workspace)},{del_expr},{literal(runtime_login)},clock_timestamp()+interval '10 minutes');
SET SESSION AUTHORIZATION {runtime_login};
BEGIN;
SELECT security.use_context({literal(token)});
{body_sql}
SELECT security.finish_operation_read();
COMMIT;
RESET SESSION AUTHORIZATION;
""")

    def as_actor_raw(actor_id, body_sql, delegation=None):
        token = str(uuid4())
        del_expr = 'NULL' if delegation is None else literal(delegation)
        return query(f"""
INSERT INTO security.request_contexts(id,actor_id,tenant_id,workspace_id,delegation_id,runtime_login,expires_at)
VALUES ({literal(token)},{literal(actor_id)},{literal(tenant)},{literal(workspace)},{del_expr},{literal(runtime_login)},clock_timestamp()+interval '10 minutes');
SET SESSION AUTHORIZATION {runtime_login};
BEGIN;
SELECT security.use_context({literal(token)});
{body_sql}
SELECT security.finish_operation_read();
COMMIT;
""", checked=False)

    def as_scheduler(sql):
        return query(f"SET SESSION AUTHORIZATION {scheduler_login};\n{sql}\nRESET SESSION AUTHORIZATION;")

    # Publish two synthetic close sessions (configured vs unconfigured) matching the latest exchange frame
    # with full listed option settlements, using the shared seed_session_closes helper.
    configured_session = 'synthetic_vol_sweep_a'
    unconfigured_session = 'synthetic_vol_sweep_b'
    seed_frame = max(manifest['frames'], key=lambda f: f['at'])
    close_day = seed_frame['at'][:10]
    close_at = seed_frame['at']
    close_def_rev = revision
    close_window = [{'curves': sorted(seed_frame['curveContracts']), 'cutoff': close_at[11:16], 'from': '2020-01-01', 'to': '2100-01-01'}]
    publish_session(query, manifest, configured_session, 'Synthetic Vol Sweep A', close_window, calendar='source_business_days', owner=sweeper_id)
    publish_session(query, manifest, unconfigured_session, 'Synthetic Vol Sweep B', close_window, calendar='source_business_days', owner=sweeper_id)

    # Publish two real surface definitions (NYMEX ON with absolute 0.01, NYMEX LO with relative 0.05)
    # and save one unpublished draft definition through the real security RPCs.
    issuer = manifest['identityIssuer']
    def as_seed_user(subject, sql):
        token = query(f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
                      f"'{issuer}','{subject}','human_interactive','{tenant}','{workspace}',NULL,'preview_runtime',60);")
        return query(f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{token}');{sql}COMMIT;RESET SESSION AUTHORIZATION;")

    def publish_def(code, name, prod_code, shock_default):
        product = {'referenceCatalogId': ref_catalog, 'referenceRevisionId': ref_revision, 'code': prod_code}
        save = json.loads(as_seed_user('editor',
            f"SELECT security.save_vol_surface_definition('{catalog}',{jlit({'requestId': str(uuid4()), 'definition': {'code': code, 'name': name, 'product': product, 'model': MODEL, 'solverPolicy': CRR}, 'id': None, 'version': None, 'generation': None, 'expectedState': None})})::text;"))
        as_seed_user('approver',
            f"SELECT security.publish_vol_surface_definition('{catalog}',{jlit({'requestId': str(uuid4()), 'id': save['id'], 'version': save['version'], 'generation': save['generation'], 'shockDefault': shock_default})})::text;")
        return save['id'], save['version']

    publish_def('on_quad_sweep', 'NYMEX ON Sweep Surface', 'nymex_on', {'basis': 'absolute', 'amount': '0.01'})
    publish_def('lo_quad_sweep', 'NYMEX LO Sweep Surface', 'nymex_lo', {'basis': 'relative', 'amount': '0.05'})
    draft_save = json.loads(as_seed_user('editor',
        f"SELECT security.save_vol_surface_definition('{catalog}',{jlit({'requestId': str(uuid4()), 'definition': {'code': 'synthetic_draft_vol_surface', 'name': 'Synthetic Draft Surface', 'product': {'referenceCatalogId': ref_catalog, 'referenceRevisionId': ref_revision, 'code': 'nymex_on'}, 'model': MODEL, 'solverPolicy': CRR}, 'id': None, 'version': None, 'generation': None, 'expectedState': None})})::text;"))
    draft_id = draft_save['id']

    # 3. Choices & permission boundaries (WITHOUT AmendTrade or BookTrade!).
    choices_out = as_actor(sweeper_id, f"SELECT automation.vol_surface_sweep_choices({literal(catalog)})::text;")
    choices = json.loads(next(line for line in choices_out.splitlines() if line.startswith('{')))
    pub_defs = choices['definitions']
    check('vol_sweeper (no AmendTrade/BookTrade) sees choices & canEnroll',
          choices['canEnroll'] is True
          and configured_session in [s['code'] for s in choices['sessions']]
          and len(pub_defs) >= 2
          and all(d['id'] != draft_id for d in pub_defs),
          choices)

    reader_choices = json.loads(next(line for line in as_actor(reader_id, f"SELECT automation.vol_surface_sweep_choices({literal(catalog)})::text;").splitlines() if line.startswith('{')))
    check('principal missing PublishMarketData cannot enroll', reader_choices['canEnroll'] is False, reader_choices)

    agent_choices_res = as_actor_raw(agent_id, f"SELECT automation.vol_surface_sweep_choices({literal(catalog)})::text;", delegation=delegation_id)
    check('agent principal with delegation refused on choices (job_denied)',
          agent_choices_res.returncode != 0 and 'job_denied' in agent_choices_res.stderr, agent_choices_res.stderr)

    # Sort two published definitions deterministically by (id, version)
    targets = sorted([{'id': d['id'], 'version': d['version']} for d in pub_defs[:2]], key=lambda x: (x['id'], x['version']))
    target_meta = {(d['id'], d['version']): d for d in pub_defs}
    close_day_dt = datetime.fromisoformat(close_day).date()
    win_from = close_day
    win_to = (close_day_dt + timedelta(days=5)).isoformat()

    def make_request(enrollment_id=None, expected_revision=0, job_id=None, expected_job_version=None,
                     source_overrides=None, schedule_overrides=None):
        now = datetime.now(timezone.utc)
        src = {
            'session': configured_session,
            'from': win_from,
            'to': win_to,
            'targets': targets,
            'sensitivities': {
                'policy': 'option_sensitivities_layers_v1',
                'bump': {
                    'ticks': 1,
                    'priceSteps': 2,
                    'absoluteTolerance': '0.000001',
                    'deltaRelativeTolerance': '0.15',
                    'gammaRelativeTolerance': '0.1',
                },
            },
            'discoveryPolicy': 'vol_surface_close_sweep_v1',
            'knowledgePolicy': 'current_knowledge_at_execution_v1',
            'pageLimit': 8,
            'dispatchLimit': 1,
        }
        if source_overrides:
            src.update(source_overrides)
        sched = {
            'requestId': str(uuid4()),
            'name': 'Synthetic Vol Surface Sweep',
            'operation': 'vol_surface_close_sweep_v1',
            'dueAt': (now - timedelta(seconds=1)).isoformat(),
            'expiresAt': (now + timedelta(hours=2)).isoformat(),
            'intervalSeconds': 60,
            'timeZone': 'UTC',
            'misfire': 'run_once',
            'overlap': 'forbid',
            'timeoutSeconds': 30,
            'maximumAttempts': 2,
            'profileId': None,
            'profileVersion': None,
        }
        if schedule_overrides:
            sched.update(schedule_overrides)
        return {
            'schedule': sched,
            'enrollmentId': enrollment_id or str(uuid4()),
            'expectedRevision': expected_revision,
            'jobId': job_id,
            'expectedJobVersion': expected_job_version,
            'source': src,
        }

    # 4. Enrollment rejections: missing permission, agent, bad inputs, draft definition, overlong window, invalid interval.
    r = as_actor_raw(reader_id, f"SELECT automation.save_vol_surface_sweep_enrollment({literal(catalog)},{jlit(make_request())})::text;")
    check('missing PublishMarketData refused on enroll', r.returncode != 0 and 'job_denied' in r.stderr, r.stderr)

    r = as_actor_raw(agent_id, f"SELECT automation.save_vol_surface_sweep_enrollment({literal(catalog)},{jlit(make_request())})::text;", delegation=delegation_id)
    check('agent with delegation refused on enroll', r.returncode != 0 and 'job_denied' in r.stderr, r.stderr)

    for label, overrides, sched_ov, expected_code in (
        ('unknown session', {'session': 'no_such_session'}, None, 'close_session'),
        ('overlong window (>366d)', {'to': (close_day_dt + timedelta(days=400)).isoformat()}, None, 'vol_surface_sweep_enrollment'),
        ('empty targets', {'targets': []}, None, 'vol_surface_sweep_enrollment'),
        ('duplicate targets', {'targets': [targets[0], targets[0]]}, None, 'vol_surface_sweep_enrollment'),
        ('draft surface target', {'targets': [{'id': draft_id, 'version': 1}]}, None, 'vol_surface_sweep_target'),
        ('invalid sensitivity ticks', {'sensitivities': {'policy': 'option_sensitivities_layers_v1', 'bump': {'ticks': 0, 'priceSteps': 2, 'absoluteTolerance': '0.000001', 'deltaRelativeTolerance': '0.15', 'gammaRelativeTolerance': '0.1'}}}, None, 'vol_surface_sweep_enrollment'),
        ('invalid priceSteps', {'sensitivities': {'policy': 'option_sensitivities_layers_v1', 'bump': {'ticks': 1, 'priceSteps': 3, 'absoluteTolerance': '0.000001', 'deltaRelativeTolerance': '0.15', 'gammaRelativeTolerance': '0.1'}}}, None, 'vol_surface_sweep_enrollment'),
        ('dispatchLimit > pageLimit', {'pageLimit': 2, 'dispatchLimit': 3}, None, 'vol_surface_sweep_enrollment'),
        ('intervalSeconds < 60', None, {'intervalSeconds': 30}, 'vol_surface_sweep_enrollment'),
        ('intervalSeconds > 3600', None, {'intervalSeconds': 7200}, 'vol_surface_sweep_enrollment'),
    ):
        req = make_request(source_overrides=overrides, schedule_overrides=sched_ov)
        res = as_actor_raw(sweeper_id, f"SELECT automation.save_vol_surface_sweep_enrollment({literal(catalog)},{jlit(req)})::text;")
        check(f'enroll refuses {label}', res.returncode != 0 and expected_code in res.stderr, res.stderr)

    # 5. Valid enrollment & D238 idempotency + job_conflict + edit_reason refusal.
    enroll_req = make_request()
    saved_lines = as_actor(sweeper_id, f"SELECT automation.save_vol_surface_sweep_enrollment({literal(catalog)},{jlit(enroll_req)})::text;").splitlines()
    saved = json.loads(next(l for l in saved_lines if l.startswith('{')))['outcome']
    job_id = saved['id']
    enrollment_id = saved['enrollmentId']
    check('vol_sweeper enrolls valid vol_surface_close_sweep_v1 without AmendTrade/BookTrade',
          saved['operation'] == 'vol_surface_close_sweep_v1'
          and saved['enrollmentRevision'] == 1
          and saved['canEdit'] is False
          and saved['source']['session'] == configured_session,
          saved)

    replay = json.loads(next(l for l in as_actor(sweeper_id, f"SELECT automation.save_vol_surface_sweep_enrollment({literal(catalog)},{jlit(enroll_req)})::text;").splitlines() if l.startswith('{')))['outcome']
    check('D238 exact requestId replay returns identical job', replay == saved, replay)

    alias_req = json.loads(json.dumps(enroll_req))
    alias_req['schedule']['requestId'] = str(uuid4())
    alias_replay = json.loads(next(l for l in as_actor(sweeper_id, f"SELECT automation.save_vol_surface_sweep_enrollment({literal(catalog)},{jlit(alias_req)})::text;").splitlines() if l.startswith('{')))['outcome']
    check('D238 identical payload with new requestId returns same job', alias_replay['id'] == job_id, alias_replay)

    conflict_req = json.loads(json.dumps(enroll_req))
    conflict_req['source']['pageLimit'] = 4
    res = as_actor_raw(sweeper_id, f"SELECT automation.save_vol_surface_sweep_enrollment({literal(catalog)},{jlit(conflict_req)})::text;")
    check('same requestId with different payload raises job_conflict', res.returncode != 0 and 'job_conflict' in res.stderr, res.stderr)

    # Generic automation.update_job is refused via edit_reason.
    upd_req = {
        'requestId': str(uuid4()), 'id': job_id, 'expectedVersion': 1, 'name': 'Tampered',
        'dueAt': enroll_req['schedule']['dueAt'], 'expiresAt': enroll_req['schedule']['expiresAt'],
        'intervalSeconds': 60, 'timeZone': 'UTC', 'misfire': 'run_once', 'overlap': 'forbid',
        'timeoutSeconds': 30, 'maximumAttempts': 2,
    }
    res = as_actor_raw(sweeper_id, f"SELECT automation.update_job({jlit(upd_req)})::text;")
    check('generic update_job refused on vol_surface_close_sweep_v1', res.returncode != 0 and 'job_transition' in res.stderr, res.stderr)

    # Short-lived grant expiring before COMMIT is refused by deferred commit trigger.
    short_id = str(uuid4())
    query(f"""
INSERT INTO security.principals(id,kind,enabled) VALUES ({literal(short_id)},'human',true);
INSERT INTO security.workspace_memberships(tenant_id,workspace_id,principal_id,login_handle,display_name,enabled,version)
VALUES ({literal(tenant)},{literal(workspace)},{literal(short_id)},'short_sweeper','Short Grant',true,1);
INSERT INTO security.role_grants(id,principal_id,role_id,tenant_id,workspace_id,granted_from,granted_to,revoked)
VALUES (gen_random_uuid(),{literal(short_id)},{literal(role_sweeper)},{literal(tenant)},{literal(workspace)},now()-interval '1 minute',now()+interval '150 milliseconds',false);
""")
    res = as_actor_raw(short_id, f"SELECT automation.save_vol_surface_sweep_enrollment({literal(catalog)},{jlit(make_request())})::text; SELECT pg_sleep(0.25);")
    check('deferred commit trigger refuses grant expiring before COMMIT',
          res.returncode != 0 and 'vol_surface_sweep_authority' in res.stderr, res.stderr)

    # Helper to record a real close in a given session using the latest exchange frame.
    def register_close(session_code, day_str, at_str, label):
        return record_close(query, manifest, session_code, 1, seed_frame, owner=sweeper_id)

    def due_now(jid):
        query(f"UPDATE automation.jobs SET next_due_at=clock_timestamp()-interval '1 second' WHERE id={literal(jid)};")

    def claim_and_admit():
        claim = json.loads(as_scheduler(f"SELECT automation.claim_vol_surface_sweep_next({literal(str(uuid4()))},120)::text;"))
        tok = as_scheduler(f"SELECT automation.issue_vol_surface_sweep_context({literal(claim['id'])},{claim['fence']},{literal(claim['workerId'])});")
        query(f"""
SET SESSION AUTHORIZATION {runtime_login};
BEGIN;
SELECT security.use_context({literal(tok)});
SELECT automation.admit_occurrence_inputs();
SELECT security.finish_operation_read();
COMMIT;
RESET SESSION AUTHORIZATION;
""")
        return claim

    # 6. Unconfigured session close -> sweep finds NO close and fits NOTHING!
    unconf_close = register_close(unconfigured_session, close_day, close_at, 'Synthetic Unconfigured Session Close')
    claim0 = claim_and_admit()
    # Even if the service principal also holds AmendTrade, a vol_surface_close_sweep_v1 run context MUST still deny it!
    role_amend = str(uuid4())
    query(f"""
INSERT INTO security.roles(id,code,name) VALUES ({literal(role_amend)},'synthetic_extra_amend','Synthetic Extra Amend');
INSERT INTO security.role_permissions(role_id,permission) VALUES ({literal(role_amend)},'AmendTrade');
INSERT INTO security.role_grants(id,principal_id,role_id,tenant_id,workspace_id,granted_from,granted_to,revoked)
VALUES (gen_random_uuid(),{literal(service_id)},{literal(role_amend)},{literal(tenant)},{literal(workspace)},now()-interval '1 hour',now()+interval '2 days',false);
""")
    tok0 = as_scheduler(f"SELECT automation.issue_vol_surface_sweep_context({literal(claim0['id'])},{claim0['fence']},{literal(claim0['workerId'])});")
    perm_out = query(f"""
SET SESSION AUTHORIZATION {runtime_login};
BEGIN;
SELECT security.use_context({literal(tok0)});
SELECT jsonb_build_object(
 'RunJobs',security.has_permission('RunJobs'),
 'ReadMarketData',security.has_permission('ReadMarketData'),
 'ReadTrades',security.has_permission('ReadTrades'),
 'PublishMarketData',security.has_permission('PublishMarketData'),
 'AmendTrade',security.has_permission('AmendTrade'),
 'BookTrade',security.has_permission('BookTrade'),
 'SealMarketDefinitions',security.has_permission('SealMarketDefinitions')
)::text;
SELECT automation.capture_vol_surface_sweep_source()::text;
SELECT automation.publish_vol_surface_sweep_result(NULL,'[]'::jsonb,false,false)::text;
SELECT security.finish_operation_read();
COMMIT;
RESET SESSION AUTHORIZATION;
""").splitlines()
    query(f"DELETE FROM security.role_grants WHERE principal_id={literal(service_id)} AND role_id={literal(role_amend)};")
    json_lines = [json.loads(l) for l in perm_out if l.startswith('{')]
    perms, captured0, published0 = json_lines[0], json_lines[1], json_lines[2]
    check('sweep run context exposes ONLY the 4 minimal permissions (denies AmendTrade even if service holds it)',
          perms == {'RunJobs': True, 'ReadMarketData': True, 'ReadTrades': True, 'PublishMarketData': True,
                    'AmendTrade': False, 'BookTrade': False, 'SealMarketDefinitions': False},
          perms)
    check('unconfigured session close produces empty sweep scan (fits nothing)',
          captured0['close'] is None and published0['closeId'] is None and published0['items'] == 0 and published0['dispatched'] == 0,
          (captured0, published0))
    check('vol_surface_sweep_completed confirms sealed run',
          as_scheduler(f"SELECT automation.vol_surface_sweep_completed({literal(claim0['id'])},{claim0['fence']},{literal(claim0['workerId'])});") == 't')

    # 7. Configured session close C1 -> verify finish_run(succeeded=true) refused, forged riskJobId refused,
    # real risk.submit_vol_surface_fit succeeds under sweep context, backpressure retains cursor, page 2 finishes C1!
    c1 = register_close(configured_session, close_day, close_at, 'Synthetic Configured Vol Sweep Close 1')
    due_now(job_id)
    claim1 = claim_and_admit()

    # finish_run(..., succeeded => true, ...) MUST be refused without a scan result!
    r_fin = query(f"""
SET SESSION AUTHORIZATION {scheduler_login};
SELECT automation.finish_run({literal(claim1['id'])},{claim1['fence']},{literal(claim1['workerId'])},true,NULL,clock_timestamp()+interval '60 seconds');
""", checked=False)
    check('finish_run(succeeded=true) refused without scan result',
          r_fin.returncode != 0 and 'vol_surface_sweep_result_required' in r_fin.stderr, r_fin.stderr)

    # Helper to construct the exact D233 canonical close frame for a recorded market close.
    def canonical_close_frame(close_id, at_str, day_str):
        row = json.loads(query(f"""
SELECT jsonb_build_object(
 'session', c.session_code,
 'sessionVersion', c.session_version,
 'definitionRevisionId', c.definition_revision_id,
 'referenceCatalogId', c.reference_catalog_id,
 'referenceRevisionId', c.reference_revision_id,
 'observationIds', coalesce((SELECT jsonb_agg(p.observation_id ORDER BY p.observation_id) FROM market_data.market_close_pins p WHERE (p.catalog_id,p.close_id)=(c.catalog_id,c.id)), '[]'::jsonb),
 'frozenObservationIds', coalesce((SELECT jsonb_agg(p.observation_id ORDER BY p.observation_id) FROM market_data.market_close_pins p WHERE (p.catalog_id,p.close_id)=(c.catalog_id,c.id) AND p.input_use='frozen'), '[]'::jsonb),
 'curveContracts', coalesce((SELECT jsonb_object_agg(m.curve_code, m.ids) FROM (SELECT curve_code, jsonb_agg(contract_id ORDER BY ordinal) ids FROM market_data.market_close_members WHERE (catalog_id,close_id)=(c.catalog_id,c.id) GROUP BY curve_code) m), '{{}}'::jsonb)
)::text
FROM market_data.market_closes c WHERE (c.catalog_id,c.id)=({literal(catalog)},{literal(close_id)});
"""))
        src_desc = {
            'definitionRevisionId': row['definitionRevisionId'],
            'referenceCatalogId': row['referenceCatalogId'],
            'referenceRevisionId': row['referenceRevisionId'],
        }
        src_part = {
            'source': src_desc,
            'observationIds': row['observationIds'],
            'frozenObservationIds': row['frozenObservationIds'],
            'curveContracts': row['curveContracts'],
            'rootCurves': sorted(row['curveContracts'].keys()),
        }
        return {
            'id': close_id,
            'originCloseId': close_id,
            'at': at_str,
            'businessDate': day_str,
            'resolvesLatestCorrection': False,
            'source': src_desc,
            'observationIds': row['observationIds'],
            'frozenObservationIds': row['frozenObservationIds'],
            'curveContracts': row['curveContracts'],
            'sourceInputs': {row['definitionRevisionId']: src_part},
            'close': {'session': row['session'], 'sessionVersion': row['sessionVersion'], 'businessDate': day_str},
        }

    # Helper to build a real risk.submit_vol_surface_fit call inside a sweep run context.
    def submit_real_fit_sql(tdef, close_id, day_str, at_str, req_id, frame=None, ticks=1):
        meta = target_meta[(tdef['id'], tdef['version'])]
        prod = meta['product']
        # Read active shock default for this definition from DB
        shock = json.loads(query(f"""
SELECT jsonb_build_object('id',id,'revision',revision,'basis',basis,'amount',trim_scale(amount)::text)::text
FROM market_data.vol_surface_shock_defaults
WHERE(catalog_id,definition_id,definition_version)=({literal(catalog)},{literal(tdef['id'])},{tdef['version']})
 AND(effective_at IS NULL OR effective_at<={literal(at_str)}::timestamptz)
ORDER BY revision DESC LIMIT 1;
"""))
        fit_req = {
            'convention': 'vol_surface_fit_v1',
            'engineVersion': 'openetrm-synthetic-test',
            'product': {'referenceCatalogId': prod['referenceCatalogId'], 'referenceRevisionId': prod['referenceRevisionId'], 'code': prod['code']},
            'businessDate': day_str,
            'model': meta['model'],
            'solverPolicy': meta['solverPolicy'],
            'futuresConvention': manifest['futuresConvention'],
            'sensitivities': {
                'policy': 'option_sensitivities_layers_v1',
                'bump': {'ticks': ticks, 'priceSteps': 2, 'absoluteTolerance': '0.000001', 'deltaRelativeTolerance': '0.15', 'gammaRelativeTolerance': '0.1'},
                'volatilityBump': shock['amount'],
                'volatilityBumpBasis': shock['basis'],
                'clock': None,
            },
            'surfaceDefinition': {'id': tdef['id'], 'version': tdef['version']},
            'shockDefault': shock,
        }
        frame_obj = canonical_close_frame(close_id, at_str, day_str)
        return f"""
DO $fit$
DECLARE ctx uuid; res jsonb; f jsonb = {jlit(frame_obj)};
BEGIN
 ctx = security.resolve_operation_context({literal(catalog)}, {literal(day_str)}::date, NULL);
 PERFORM security.use_market_context({literal(catalog)}, ctx);
 PERFORM security.use_trading_context({literal(catalog)}, {literal(at_str)}::timestamptz);
 f = f || jsonb_build_object('contextId', ctx);
 res = risk.submit_vol_surface_fit({literal(catalog)}, {literal(req_id)}, ctx, {literal(close_def_rev)}, {literal(at_str)}::timestamptz, {jlit(fit_req)}, f);
 PERFORM set_config('app.last_fit_job', res->>'jobId', true);
END $fit$;
"""

    # Verify forged non-existent riskJobId is refused by publish_vol_surface_sweep_result!
    tok1_forge = as_scheduler(f"SELECT automation.issue_vol_surface_sweep_context({literal(claim1['id'])},{claim1['fence']},{literal(claim1['workerId'])});")
    forged_dispatches = [
        {'definitionId': targets[0]['id'], 'definitionVersion': targets[0]['version'], 'state': 'queued', 'reason': None, 'riskJobId': str(uuid4())},
        {'definitionId': targets[1]['id'], 'definitionVersion': targets[1]['version'], 'state': 'deferred', 'reason': 'dispatch_limit', 'riskJobId': None},
    ]
    r_forge = query(f"""
SET SESSION AUTHORIZATION {runtime_login};
BEGIN;
SELECT security.use_context({literal(tok1_forge)});
SELECT automation.publish_vol_surface_sweep_result({literal(c1)},{jlit(forged_dispatches)},true,false)::text;
ROLLBACK;
""", checked=False)
    check('publish_vol_surface_sweep_result refuses forged riskJobId',
          r_forge.returncode != 0 and 'vol_surface_sweep_result' in r_forge.stderr, r_forge.stderr)

    # Execute page 1 on C1: dispatch target 0 (real risk.jobs row), defer target 1 (dispatchLimit=1 -> backpressure=true).
    tok1 = as_scheduler(f"SELECT automation.issue_vol_surface_sweep_context({literal(claim1['id'])},{claim1['fence']},{literal(claim1['workerId'])});")
    p1_out = query(f"""
SET SESSION AUTHORIZATION {runtime_login};
BEGIN;
SELECT security.use_context({literal(tok1)});
SELECT automation.capture_vol_surface_sweep_source()::text;
{submit_real_fit_sql(targets[0], c1, close_day, close_at, str(uuid4()))}
SELECT automation.publish_vol_surface_sweep_result(
 {literal(c1)},
 jsonb_build_array(
  jsonb_build_object('definitionId',{literal(targets[0]['id'])},'definitionVersion',{targets[0]['version']},'state','queued','reason',NULL,'riskJobId',current_setting('app.last_fit_job')::uuid),
  jsonb_build_object('definitionId',{literal(targets[1]['id'])},'definitionVersion',{targets[1]['version']},'state','deferred','reason','dispatch_limit','riskJobId',NULL)
 ),
 true,
 false
)::text;
SELECT security.finish_operation_read();
COMMIT;
RESET SESSION AUTHORIZATION;
""").splitlines()
    p1_jsons = [json.loads(l) for l in p1_out if l.startswith('{')]
    cap1, pub1 = p1_jsons[0], p1_jsons[1]
    rj1 = pub1['dispatches'][0]['riskJobId']
    check('page 1 dispatches real risk.jobs row and defers target 2 under dispatchLimit=1',
          cap1['close']['id'] == c1 and pub1['dispatched'] == 1 and pub1['backpressure'] is True
          and pub1['dispatches'][0]['state'] == 'queued' and rj1 is not None
          and pub1['dispatches'][1]['state'] == 'deferred' and pub1['dispatches'][1]['reason'] == 'dispatch_limit',
          pub1)
    prog1 = query(f"SELECT coalesce(close_id::text,'none')||'|'||swept_order FROM automation.vol_surface_sweep_progress WHERE profile_id=(SELECT vol_surface_sweep_profile_id FROM automation.jobs WHERE id={literal(job_id)});")
    check('backpressure retains close_id and keeps swept_order=0', prog1 == f'{c1}|0', prog1)

    # Page 2 on C1: capture sees target 0 existingJobId=rj1, dispatches target 1 (rj2), finishes C1 and advances swept_order!
    due_now(job_id)
    claim2 = claim_and_admit()
    tok2 = as_scheduler(f"SELECT automation.issue_vol_surface_sweep_context({literal(claim2['id'])},{claim2['fence']},{literal(claim2['workerId'])});")
    p2_out = query(f"""
SET SESSION AUTHORIZATION {runtime_login};
BEGIN;
SELECT security.use_context({literal(tok2)});
SELECT automation.capture_vol_surface_sweep_source()::text;
{submit_real_fit_sql(targets[1], c1, close_day, close_at, str(uuid4()))}
SELECT automation.publish_vol_surface_sweep_result(
 {literal(c1)},
 jsonb_build_array(
  jsonb_build_object('definitionId',{literal(targets[0]['id'])},'definitionVersion',{targets[0]['version']},'state','existing_job','reason',NULL,'riskJobId',{literal(rj1)}::uuid),
  jsonb_build_object('definitionId',{literal(targets[1]['id'])},'definitionVersion',{targets[1]['version']},'state','queued','reason',NULL,'riskJobId',current_setting('app.last_fit_job')::uuid)
 ),
 false,
 false
)::text;
SELECT security.finish_operation_read();
COMMIT;
RESET SESSION AUTHORIZATION;
""").splitlines()
    p2_jsons = [json.loads(l) for l in p2_out if l.startswith('{')]
    cap2, pub2 = p2_jsons[0], p2_jsons[1]
    rj2 = pub2['dispatches'][1]['riskJobId']
    c1_order = query(f"SELECT publication_order FROM market_data.market_closes WHERE id={literal(c1)};")
    prog2 = query(f"SELECT coalesce(close_id::text,'none')||'|'||swept_order FROM automation.vol_surface_sweep_progress WHERE profile_id=(SELECT vol_surface_sweep_profile_id FROM automation.jobs WHERE id={literal(job_id)});")
    check('page 2 reuses existing_job for target 1, dispatches target 2, and advances swept_order to C1',
          cap2['targets'][0]['existingJobId'] == rj1
          and cap2['targets'][1]['existingJobId'] is None
          and pub2['dispatched'] == 1 and pub2['backpressure'] is False and rj2 != rj1
          and prog2 == f'none|{c1_order}',
          (cap2, pub2, prog2))

    # 8. Same-session revision preserves swept_order; replacement close C2 triggers fresh refit!
    rev_req = make_request(
        enrollment_id=enrollment_id,
        expected_revision=1,
        job_id=job_id,
        expected_job_version=int(query(f"SELECT version FROM automation.jobs WHERE id={literal(job_id)};")),
        source_overrides={'dispatchLimit': 8},
    )
    rev_saved = json.loads(next(l for l in as_actor(sweeper_id, f"SELECT automation.save_vol_surface_sweep_enrollment({literal(catalog)},{jlit(rev_req)})::text;").splitlines() if l.startswith('{')))['outcome']
    prog_rev = query(f"SELECT swept_order FROM automation.vol_surface_sweep_progress WHERE profile_id=(SELECT vol_surface_sweep_profile_id FROM automation.jobs WHERE id={literal(job_id)});")
    check('same-session revision preserves swept_order', rev_saved['enrollmentRevision'] == 2 and prog_rev == c1_order, (rev_saved, prog_rev))

    # Idle run after C1 finds no close waiting.
    due_now(job_id)
    claim3 = claim_and_admit()
    tok3 = as_scheduler(f"SELECT automation.issue_vol_surface_sweep_context({literal(claim3['id'])},{claim3['fence']},{literal(claim3['workerId'])});")
    p3_out = query(f"""
SET SESSION AUTHORIZATION {runtime_login};
BEGIN;
SELECT security.use_context({literal(tok3)});
SELECT automation.capture_vol_surface_sweep_source()::text;
SELECT automation.publish_vol_surface_sweep_result(NULL,'[]'::jsonb,false,false)::text;
SELECT security.finish_operation_read();
COMMIT;
RESET SESSION AUTHORIZATION;
""").splitlines()
    cap3 = json.loads(next(l for l in p3_out if l.startswith('{')))
    check('idle run after C1 sees no close waiting', cap3['close'] is None, cap3)

    # Replacement close C2 on SAME session and SAME business day -> higher publication_order -> refits BOTH targets!
    c2 = register_close(configured_session, close_day, close_at, 'Synthetic Configured Vol Sweep Replacement Close 2')
    assert c2 != c1
    due_now(job_id)
    claim4 = claim_and_admit()
    obs_ids = list(seed_frame['observationIds'])
    frozen_ids = list(seed_frame.get('frozenObservationIds', []))
    curve_contracts = seed_frame['curveContracts']
    def build_fit_payload(tdef):
        meta = target_meta[(tdef['id'], tdef['version'])]
        prod = meta['product']
        shock = json.loads(query(f"""
SELECT jsonb_build_object('id',id,'revision',revision,'basis',basis,'amount',trim_scale(amount)::text)::text
FROM market_data.vol_surface_shock_defaults
WHERE(catalog_id,definition_id,definition_version)=({literal(catalog)},{literal(tdef['id'])},{tdef['version']})
 AND(effective_at IS NULL OR effective_at<={literal(close_at)}::timestamptz)
ORDER BY revision DESC LIMIT 1;
"""))
        return {
            'convention': 'vol_surface_fit_v1',
            'engineVersion': 'openetrm-synthetic-test',
            'product': {'referenceCatalogId': prod['referenceCatalogId'], 'referenceRevisionId': prod['referenceRevisionId'], 'code': prod['code']},
            'businessDate': close_day,
            'model': meta['model'],
            'solverPolicy': meta['solverPolicy'],
            'futuresConvention': manifest['futuresConvention'],
            'sensitivities': {
                'policy': 'option_sensitivities_layers_v1',
                'bump': {'ticks': 1, 'priceSteps': 2, 'absoluteTolerance': '0.000001', 'deltaRelativeTolerance': '0.15', 'gammaRelativeTolerance': '0.1'},
                'volatilityBump': shock['amount'],
                'volatilityBumpBasis': shock['basis'],
                'clock': None,
            },
            'surfaceDefinition': {'id': tdef['id'], 'version': tdef['version']},
            'shockDefault': shock,
        }
    frame_c2 = canonical_close_frame(c2, close_at, close_day)
    tok4b = as_scheduler(f"SELECT automation.issue_vol_surface_sweep_context({literal(claim4['id'])},{claim4['fence']},{literal(claim4['workerId'])});")
    p4_out = query(f"""
SET SESSION AUTHORIZATION {runtime_login};
BEGIN;
SELECT security.use_context({literal(tok4b)});
SELECT automation.capture_vol_surface_sweep_source()::text;
DO $both$
DECLARE ctx uuid; f jsonb = {jlit(frame_c2)}; r0 jsonb; r1 jsonb;
BEGIN
 ctx = security.resolve_operation_context({literal(catalog)}, {literal(close_day)}::date, NULL);
 PERFORM security.use_market_context({literal(catalog)}, ctx);
 PERFORM security.use_trading_context({literal(catalog)}, {literal(close_at)}::timestamptz);
 f = f || jsonb_build_object('contextId', ctx);
 r0 = risk.submit_vol_surface_fit({literal(catalog)}, {literal(str(uuid4()))}, ctx, {literal(close_def_rev)}, {literal(close_at)}::timestamptz, {jlit(build_fit_payload(targets[0]))}, f);
 r1 = risk.submit_vol_surface_fit({literal(catalog)}, {literal(str(uuid4()))}, ctx, {literal(close_def_rev)}, {literal(close_at)}::timestamptz, {jlit(build_fit_payload(targets[1]))}, f);
 PERFORM set_config('app.fit_job_0', r0->>'jobId', true);
 PERFORM set_config('app.fit_job_1', r1->>'jobId', true);
END $both$;
SELECT automation.publish_vol_surface_sweep_result(
 {literal(c2)},
 jsonb_build_array(
  jsonb_build_object('definitionId',{literal(targets[0]['id'])},'definitionVersion',{targets[0]['version']},'state','queued','reason',NULL,'riskJobId',current_setting('app.fit_job_0')::uuid),
  jsonb_build_object('definitionId',{literal(targets[1]['id'])},'definitionVersion',{targets[1]['version']},'state','queued','reason',NULL,'riskJobId',current_setting('app.fit_job_1')::uuid)
 ),
 false,
 false
)::text;
SELECT security.finish_operation_read();
COMMIT;
RESET SESSION AUTHORIZATION;
""").splitlines()
    p4_jsons = [json.loads(l) for l in p4_out if l.startswith('{')]
    cap4, pub4 = p4_jsons[0], p4_jsons[1]
    rj3, rj4 = pub4['dispatches'][0]['riskJobId'], pub4['dispatches'][1]['riskJobId']
    c2_order = query(f"SELECT publication_order FROM market_data.market_closes WHERE id={literal(c2)};")
    prog4 = query(f"SELECT coalesce(close_id::text,'none')||'|'||swept_order FROM automation.vol_surface_sweep_progress WHERE profile_id=(SELECT vol_surface_sweep_profile_id FROM automation.jobs WHERE id={literal(job_id)});")
    check('replacement close C2 triggers fresh refit of both definitions and advances swept_order',
          cap4['close']['id'] == c2
          and all(t['existingJobId'] is None for t in cap4['targets'])
          and pub4['dispatched'] == 2 and rj3 not in (rj1, rj2) and rj4 not in (rj1, rj2, rj3)
          and prog4 == f'none|{c2_order}',
          (cap4, pub4, prog4))

    # 9. Job result report returns sweptThrough=C2, targets, and scans with real risk job states.
    rep_out = as_actor(sweeper_id, f"SELECT automation.vol_surface_sweep_job_result({literal(job_id)})::text;").splitlines()
    report = json.loads(next(l for l in rep_out if l.startswith('{')))['outcome']
    check('vol_surface_sweep_job_result returns sweptThrough=C2 and dispatched risk jobs',
          report['job']['id'] == job_id
          and report['sweptThrough']['id'] == c2
          and len(report['scans']) >= 1
          and any(d['riskJobId'] == rj3 and d['riskJobState'] == 'queued' for s in report['scans'] for d in s['dispatches']),
          report)

    # 10. Revision changing session resets swept_order to 0; failure path via finish_run(succeeded=false) blocks job.
    rev2_req = make_request(
        enrollment_id=enrollment_id,
        expected_revision=2,
        job_id=job_id,
        expected_job_version=int(query(f"SELECT version FROM automation.jobs WHERE id={literal(job_id)};")),
        source_overrides={'session': unconfigured_session, 'dispatchLimit': 8},
    )
    as_actor(sweeper_id, f"SELECT automation.save_vol_surface_sweep_enrollment({literal(catalog)},{jlit(rev2_req)})::text;")
    prog_reset = query(f"SELECT swept_order FROM automation.vol_surface_sweep_progress WHERE profile_id=(SELECT vol_surface_sweep_profile_id FROM automation.jobs WHERE id={literal(job_id)});")
    check('changing session on revision resets swept_order=0', prog_reset == '0', prog_reset)

    due_now(job_id)
    claim5 = claim_and_admit()
    as_scheduler(f"SELECT automation.finish_run({literal(claim5['id'])},{claim5['fence']},{literal(claim5['workerId'])},false,'vol_surface_sweep_failed',NULL);")
    state_after_fail = query(f"SELECT state FROM automation.jobs WHERE id={literal(job_id)};")
    check('finish_run(succeeded=false) blocks sweep job cleanly', state_after_fail == 'blocked', state_after_fail)

    # 10b. Adversarial hardening regressions: F8, F6, F2, F14, F1, F3.
    # F8: agent with delegation refused on vol_surface_sweep_job_result.
    r_agent_rep = as_actor_raw(agent_id, f"SELECT automation.vol_surface_sweep_job_result({literal(job_id)})::text;", delegation=delegation_id)
    check('agent with delegation refused on vol_surface_sweep_job_result (F8)',
          r_agent_rep.returncode != 0 and 'job_denied' in r_agent_rep.stderr, r_agent_rep.stderr)

    # F6: queued child risk.jobs row stays bound to live human owner authority and non-cancelled sweep state.
    check('queued child risk job authorized while human owner holds grant and sweep active/blocked (F6)',
          query(f"SELECT risk.authorized(j) FROM risk.jobs j WHERE j.id={literal(rj3)};") == 't')
    query(f"UPDATE security.role_grants SET revoked=true WHERE principal_id={literal(sweeper_id)};")
    auth_revoked = query(f"SELECT risk.authorized(j) FROM risk.jobs j WHERE j.id={literal(rj3)};")
    query(f"UPDATE security.role_grants SET revoked=false WHERE principal_id={literal(sweeper_id)};")
    auth_restored = query(f"SELECT risk.authorized(j) FROM risk.jobs j WHERE j.id={literal(rj3)};")
    query(f"UPDATE automation.jobs SET state='cancelled' WHERE id={literal(job_id)};")
    auth_cancelled = query(f"SELECT risk.authorized(j) FROM risk.jobs j WHERE j.id={literal(rj3)};")
    check('revoking human owner or cancelling sweep denies risk.authorized on queued child fit (F6)',
          auth_revoked == 'f' and auth_restored == 't' and auth_cancelled == 'f',
          (auth_revoked, auth_restored, auth_cancelled))

    # F2 + F14 + F1: dedicated sweep job testing scope triggers, deferred sealing, mid-flight pause, and failed child retry.
    hard_req = make_request(source_overrides={'dispatchLimit': 1})
    hard_saved = json.loads(next(l for l in as_actor(sweeper_id, f"SELECT automation.save_vol_surface_sweep_enrollment({literal(catalog)},{jlit(hard_req)})::text;").splitlines() if l.startswith('{')))['outcome']
    hard_job = hard_saved['id']
    c_hard = register_close(configured_session, close_day, close_at, 'Synthetic Hardening Close')
    due_now(hard_job)
    claim_h = claim_and_admit()
    tok_h = as_scheduler(f"SELECT automation.issue_vol_surface_sweep_context({literal(claim_h['id'])},{claim_h['fence']},{literal(claim_h['workerId'])});")

    # F2a: non-fit PublishMarketData write triggers are installed.
    trig_count = query("""
SELECT count(*) FROM pg_trigger t JOIN pg_class c ON c.oid=t.tgrelid JOIN pg_namespace n ON n.oid=c.relnamespace
WHERE NOT t.tgisinternal AND (
 (n.nspname='market_data' AND c.relname='market_closes' AND t.tgname='vol_surface_sweep_forbid_close_writes') OR
 (n.nspname='market_data' AND c.relname='observations' AND t.tgname='vol_surface_sweep_forbid_obs_writes') OR
 (n.nspname='trading' AND c.relname='vol_surface_revisions' AND t.tgname='vol_surface_sweep_forbid_surface_writes') OR
 (n.nspname='risk' AND c.relname='jobs' AND t.tgname='vol_surface_sweep_fit_guard') OR
 (n.nspname='risk' AND c.relname='jobs' AND t.tgname='vol_surface_sweep_fit_sealed'));
""")
    check('all five sweep write-scope and deferred-seal triggers installed (F2)', trig_count == '5', trig_count)

    # F2b: submitting fit with mismatched sensitivity ticks is refused immediately by vol_surface_sweep_fit_guard.
    r_bad_ticks = query(f"""
SET SESSION AUTHORIZATION {runtime_login};
BEGIN;
SELECT security.use_context({literal(tok_h)});
{submit_real_fit_sql(targets[0], c_hard, close_day, close_at, str(uuid4()), ticks=2)}
COMMIT;
""", checked=False)
    check('vol_surface_sweep_fit_guard refuses fit with mismatched sensitivity ticks (F2)',
          r_bad_ticks.returncode != 0 and 'vol_surface_sweep_scope' in r_bad_ticks.stderr, r_bad_ticks.stderr)

    # F2c: submitting valid fit and committing WITHOUT publish_vol_surface_sweep_result fails at COMMIT via deferred seal trigger.
    r_unsealed = query(f"""
SET SESSION AUTHORIZATION {runtime_login};
BEGIN;
SELECT security.use_context({literal(tok_h)});
{submit_real_fit_sql(targets[0], c_hard, close_day, close_at, str(uuid4()))}
COMMIT;
""", checked=False)
    check('deferred vol_surface_sweep_fit_sealed trigger refuses unsealed risk.jobs commit (F2)',
          r_unsealed.returncode != 0 and 'vol_surface_sweep_result' in r_unsealed.stderr, r_unsealed.stderr)

    # F2d: save_vol_surface_sweep_enrollment refused inside a sweep run context.
    r_self_enroll = query(f"""
SET SESSION AUTHORIZATION {runtime_login};
BEGIN;
SELECT security.use_context({literal(tok_h)});
SELECT automation.save_vol_surface_sweep_enrollment({literal(catalog)},{jlit(make_request())})::text;
COMMIT;
""", checked=False)
    check('save_vol_surface_sweep_enrollment refused inside sweep run context (F2)',
          r_self_enroll.returncode != 0 and 'vol_surface_sweep_enrollment_scope' in r_self_enroll.stderr, r_self_enroll.stderr)

    # F14: pausing sweep mid-flight raises job_paused on capture and finish_run(false, 'job_paused') preserves paused state.
    query(f"UPDATE automation.jobs SET state='paused' WHERE id={literal(hard_job)};")
    r_paused = query(f"""
SET SESSION AUTHORIZATION {runtime_login};
BEGIN;
SELECT security.use_context({literal(tok_h)});
SELECT automation.capture_vol_surface_sweep_source()::text;
COMMIT;
""", checked=False)
    check('mid-flight paused sweep raises job_paused on capture (F14)',
          r_paused.returncode != 0 and 'job_paused' in r_paused.stderr, r_paused.stderr)
    as_scheduler(f"SELECT automation.finish_run({literal(claim_h['id'])},{claim_h['fence']},{literal(claim_h['workerId'])},false,'job_paused',NULL);")
    check('finish_run(false, job_paused) preserves paused state instead of blocking (F14)',
          query(f"SELECT state FROM automation.jobs WHERE id={literal(hard_job)};") == 'paused')

    # F1: failed child risk job allows clean retry on next page without 23505 PK violation and increments priorFailedAttempts.
    query(f"UPDATE automation.jobs SET state='active' WHERE id={literal(hard_job)};")
    due_now(hard_job)
    claim_f1a = claim_and_admit()
    tok_f1a = as_scheduler(f"SELECT automation.issue_vol_surface_sweep_context({literal(claim_f1a['id'])},{claim_f1a['fence']},{literal(claim_f1a['workerId'])});")
    f1a_out = query(f"""
SET SESSION AUTHORIZATION {runtime_login};
BEGIN;
SELECT security.use_context({literal(tok_f1a)});
{submit_real_fit_sql(targets[0], c_hard, close_day, close_at, str(uuid4()))}
SELECT automation.publish_vol_surface_sweep_result(
 {literal(c_hard)},
 jsonb_build_array(
  jsonb_build_object('definitionId',{literal(targets[0]['id'])},'definitionVersion',{targets[0]['version']},'state','queued','reason',NULL,'riskJobId',current_setting('app.last_fit_job')::uuid),
  jsonb_build_object('definitionId',{literal(targets[1]['id'])},'definitionVersion',{targets[1]['version']},'state','deferred','reason','dispatch_limit','riskJobId',NULL)
 ),
 true,
 false
)::text;
SELECT security.finish_operation_read();
COMMIT;
RESET SESSION AUTHORIZATION;
""").splitlines()
    rj_f1a = json.loads(next(l for l in f1a_out if l.startswith('{')))['dispatches'][0]['riskJobId']
    query(f"UPDATE risk.jobs SET state='failed', finished_at=clock_timestamp(), error_code='synthetic_test_failure' WHERE id={literal(rj_f1a)};")
    due_now(hard_job)
    claim_f1b = claim_and_admit()
    tok_f1b = as_scheduler(f"SELECT automation.issue_vol_surface_sweep_context({literal(claim_f1b['id'])},{claim_f1b['fence']},{literal(claim_f1b['workerId'])});")
    f1b_out = query(f"""
SET SESSION AUTHORIZATION {runtime_login};
BEGIN;
SELECT security.use_context({literal(tok_f1b)});
SELECT automation.capture_vol_surface_sweep_source()::text;
{submit_real_fit_sql(targets[0], c_hard, close_day, close_at, str(uuid4()))}
SELECT automation.publish_vol_surface_sweep_result(
 {literal(c_hard)},
 jsonb_build_array(
  jsonb_build_object('definitionId',{literal(targets[0]['id'])},'definitionVersion',{targets[0]['version']},'state','queued','reason',NULL,'riskJobId',current_setting('app.last_fit_job')::uuid),
  jsonb_build_object('definitionId',{literal(targets[1]['id'])},'definitionVersion',{targets[1]['version']},'state','deferred','reason','dispatch_limit','riskJobId',NULL)
 ),
 true,
 false
)::text;
SELECT security.finish_operation_read();
COMMIT;
RESET SESSION AUTHORIZATION;
""").splitlines()
    f1b_jsons = [json.loads(l) for l in f1b_out if l.startswith('{')]
    cap_f1b, pub_f1b = f1b_jsons[0], f1b_jsons[1]
    rj_f1b = pub_f1b['dispatches'][0]['riskJobId']
    check('failed child job exposes priorFailedAttempts=1 and retries cleanly without 23505 (F1)',
          cap_f1b['targets'][0]['existingJobId'] is None
          and cap_f1b['targets'][0]['priorFailedAttempts'] == 1
          and rj_f1b is not None and rj_f1b != rj_f1a,
          (cap_f1b['targets'][0], rj_f1a, rj_f1b))
    query(f"UPDATE automation.jobs SET state='cancelled' WHERE id={literal(hard_job)};")

    # F3: multi-day close chaining — binding Day 1 market_context_id must NOT blind publish_vol_surface_sweep_result to Day 2 close!
    frames_by_day = {}
    for fr in sorted(manifest['frames'], key=lambda x: x['at']):
        frames_by_day.setdefault(fr['at'][:10], fr)
    distinct_days = sorted(frames_by_day.keys())
    assert len(distinct_days) >= 2, f'Expected >=2 distinct fixture days for F3 test, got {distinct_days}'
    day1, day2 = distinct_days[-2], distinct_days[-1]
    fr1, fr2 = frames_by_day[day1], frames_by_day[day2]
    chain_session = 'synthetic_vol_sweep_chain'
    publish_session(query, manifest, chain_session, 'Synthetic Vol Sweep Chain', [
        {'curves': sorted(fr1['curveContracts']), 'cutoff': fr1['at'][11:16], 'from': '2020-01-01', 'to': day2},
        {'curves': sorted(fr2['curveContracts']), 'cutoff': fr2['at'][11:16], 'from': day2, 'to': '2100-01-01'},
    ], calendar='source_business_days', owner=sweeper_id)
    c_day1 = record_close(query, manifest, chain_session, 1, fr1, owner=sweeper_id)
    c_day2 = record_close(query, manifest, chain_session, 2, fr2, owner=sweeper_id)
    chain_to = (datetime.fromisoformat(day2).date() + timedelta(days=2)).isoformat()
    chain_req = make_request(source_overrides={'session': chain_session, 'from': day1, 'to': chain_to, 'targets': [targets[0]], 'dispatchLimit': 1})
    chain_job = json.loads(next(l for l in as_actor(sweeper_id, f"SELECT automation.save_vol_surface_sweep_enrollment({literal(catalog)},{jlit(chain_req)})::text;").splitlines() if l.startswith('{')))['outcome']['id']
    due_now(chain_job)
    claim_ch = claim_and_admit()
    tok_ch = as_scheduler(f"SELECT automation.issue_vol_surface_sweep_context({literal(claim_ch['id'])},{claim_ch['fence']},{literal(claim_ch['workerId'])});")
    ch_out = query(f"""
SET SESSION AUTHORIZATION {runtime_login};
BEGIN;
SELECT security.use_context({literal(tok_ch)});
{submit_real_fit_sql(targets[0], c_day1, day1, fr1['at'], str(uuid4()), frame=fr1)}
SELECT automation.publish_vol_surface_sweep_result(
 {literal(c_day1)},
 jsonb_build_array(
  jsonb_build_object('definitionId',{literal(targets[0]['id'])},'definitionVersion',{targets[0]['version']},'state','queued','reason',NULL,'riskJobId',current_setting('app.last_fit_job')::uuid)
 ),
 false,
 false
)::text;
SELECT security.finish_operation_read();
COMMIT;
RESET SESSION AUTHORIZATION;
""").splitlines()
    pub_ch = json.loads(next(l for l in ch_out if l.startswith('{')))
    check('Day 1 sweep with bound market_context_id detects waiting Day 2 close with more=true (F3)',
          pub_ch['closeId'] == c_day1 and pub_ch['dispatched'] == 1 and pub_ch['more'] is True,
          (pub_ch, c_day1, c_day2))
    query(f"UPDATE automation.jobs SET state='cancelled' WHERE id={literal(chain_job)};")

    # 11. Live end-to-end managed execution: REAL OpenEtrm.Worker --once + REAL OpenEtrm.Api --risk-worker once.
    dotnet_bin = os.environ.get('DOTNET') or (str(Path.home() / '.dotnet/dotnet') if (Path.home() / '.dotnet/dotnet').is_file() else shutil.which('dotnet'))
    worker_dll = next((p for p in (
        SOURCE / 'src/OpenEtrm.Worker/bin/Release/net10.0/OpenEtrm.Worker.dll',
        SOURCE / 'src/OpenEtrm.Worker/bin/Debug/net10.0/OpenEtrm.Worker.dll',
    ) if p.is_file()), None)
    api_dll = next((p for p in (
        SOURCE / 'src/OpenEtrm.Api/bin/Release/net10.0/OpenEtrm.Api.dll',
        SOURCE / 'src/OpenEtrm.Api/bin/Debug/net10.0/OpenEtrm.Api.dll',
    ) if p.is_file()), None)
    if dotnet_bin and worker_dll and api_dll:
        from check_risk_jobs_db import provision_worker
        risk_worker_login = 'vol_sweep_risk_worker'
        provision_worker(query, manifest, risk_worker_login)
        # Ensure risk worker also holds ReadTrades (required by risk.bind for vol_surface_fit_v1).
        rw_role = str(uuid4())
        query(f"""
INSERT INTO security.roles(id,code,name) VALUES ({literal(rw_role)},'synthetic_rw_trades','Synthetic RW Trades');
INSERT INTO security.role_permissions(role_id,permission) VALUES ({literal(rw_role)},'ReadTrades');
INSERT INTO security.role_grants(id,principal_id,role_id,tenant_id,workspace_id,granted_from,granted_to,revoked)
SELECT gen_random_uuid(),principal_id,{literal(rw_role)},{literal(tenant)},{literal(workspace)},now()-interval '1 hour',now()+interval '2 days',false
FROM risk.workers WHERE login={literal(risk_worker_login)};
""")
        sched_conn = owned / 'sched.connection'
        rt_conn = owned / 'rt.connection'
        rw_conn = owned / 'rw.connection'
        for p, login_name, app, cmd_t in (
            (sched_conn, scheduler_login, 'vol-sweep-sched', 5),
            (rt_conn, runtime_login, 'vol-sweep-rt', 5),
            (rw_conn, risk_worker_login, 'vol-sweep-risk', 30),
        ):
            p.write_text(f'Host={owned};Port={port};Database=postgres;Username={login_name};SSL Mode=Disable;Timeout=5;Command Timeout={cmd_t};Maximum Pool Size=2;Application Name={app}')
            p.chmod(0o600)
        manifest_file = owned / 'manifest.json'
        manifest_file.write_text(json.dumps({**manifest, 'mode': 'local-synthetic-preview'}))
        manifest_file.chmod(0o600)
        rw_cfg = owned / 'risk-worker.json'
        rw_cfg.write_text(json.dumps({'connectionFile': str(rw_conn), 'leaseSeconds': 60, 'pollSeconds': 1, 'timeoutSeconds': 300}))
        rw_cfg.chmod(0o600)

        w_env = {k: v for k, v in os.environ.items() if not k.startswith(('PG', 'OPENETRM_PREVIEW_', 'ASPNETCORE_'))}
        w_env.update(
            PGTZ='UTC',
            OPENETRM_WORKER_CONNECTION_FILE=str(sched_conn),
            OPENETRM_PILOT_RUNTIME_CONNECTION_FILE=str(rt_conn),
            OPENETRM_PILOT_MANIFEST_FILE=str(manifest_file),
            OPENETRM_WORKER_POLL_SECONDS='1',
            OPENETRM_WORKER_LEASE_SECONDS='120',
            ASPNETCORE_URLS='not-an-http-listener',
        )
        rw_env = {k: v for k, v in os.environ.items() if not k.startswith(('PG', 'OPENETRM_PREVIEW_', 'ASPNETCORE_'))}
        rw_env.update(PGTZ='UTC', OPENETRM_RISK_WORKER_CONFIG=str(rw_cfg))

        # Enroll a fresh live sweep watching configured_session for one published surface definition (fast American CRR fit).
        live_target = next((d for d in pub_defs if d['product']['code'] == 'nymex_on'), pub_defs[0])
        live_req = make_request(source_overrides={'targets': [{'id': live_target['id'], 'version': live_target['version']}], 'dispatchLimit': 8})
        live_saved = json.loads(next(l for l in as_actor(sweeper_id, f"SELECT automation.save_vol_surface_sweep_enrollment({literal(catalog)},{jlit(live_req)})::text;").splitlines() if l.startswith('{')))['outcome']
        live_job = live_saved['id']

        # Register close C3 on configured_session (new in-force replacement of C2) and run real OpenEtrm.Worker --once!
        c3 = register_close(configured_session, close_day, close_at, 'Synthetic Live E2E Close 3')
        due_now(live_job)
        r_sched = subprocess.run([dotnet_bin, str(worker_dll), '--once'], cwd=SOURCE, env=w_env, capture_output=True, text=True, timeout=60)
        assert r_sched.returncode == 0, f'OpenEtrm.Worker --once failed:\nSTDOUT:\n{r_sched.stdout}\nSTDERR:\n{r_sched.stderr}'

        live_rep_1 = json.loads(next(l for l in as_actor(sweeper_id, f"SELECT automation.vol_surface_sweep_job_result({literal(live_job)})::text;").splitlines() if l.startswith('{')))['outcome']
        dispatches_c3 = [d for s in live_rep_1['scans'] if s['closeId'] == c3 for d in s['dispatches']]
        check('live OpenEtrm.Worker --once swept C3 and queued vol_surface_fit_v1 job',
              live_rep_1['sweptThrough']['id'] == c3 and len(dispatches_c3) == 1
              and dispatches_c3[0]['state'] == 'queued' and dispatches_c3[0]['riskJobState'] == 'queued',
              live_rep_1)
        rj_live = dispatches_c3[0]['riskJobId']

        # Cancel earlier synthetic SQL-only risk jobs so --risk-worker once executes rj_live directly!
        query(f"UPDATE risk.jobs SET state='cancelled', finished_at=clock_timestamp() WHERE id<>{literal(rj_live)} AND state='queued';")
        r_rw = subprocess.run([dotnet_bin, str(api_dll), '--risk-worker', 'once'], cwd=SOURCE, env=rw_env, capture_output=True, text=True, timeout=360)
        assert r_rw.returncode == 0, f'OpenEtrm.Api --risk-worker once failed:\nSTDOUT:\n{r_rw.stdout}\nSTDERR:\n{r_rw.stderr}'

        live_rep_2 = json.loads(next(l for l in as_actor(sweeper_id, f"SELECT automation.vol_surface_sweep_job_result({literal(live_job)})::text;").splitlines() if l.startswith('{')))['outcome']
        dispatches_c3_done = [d for s in live_rep_2['scans'] if s['closeId'] == c3 for d in s['dispatches']]
        surface_rev = dispatches_c3_done[0]['surfaceRevisionId']
        rev_exists = query(f"SELECT count(*) FROM trading.vol_surface_revisions WHERE id={literal(surface_rev)} AND close_id={literal(c3)};") if surface_rev else '0'
        check('live OpenEtrm.Api --risk-worker once calibrated and published real fitted surface for C3',
              dispatches_c3_done[0]['riskJobState'] == 'completed' and surface_rev is not None and rev_exists == '1',
              (dispatches_c3_done, rev_exists, r_rw.stdout, r_rw.stderr))

        # Unconfigured session close fits NOTHING via live OpenEtrm.Worker --once!
        _unconf_2 = register_close(unconfigured_session, close_day, close_at, 'Synthetic Live E2E Unconfigured Close')
        due_now(live_job)
        r_sched_idle = subprocess.run([dotnet_bin, str(worker_dll), '--once'], cwd=SOURCE, env=w_env, capture_output=True, text=True, timeout=60)
        assert r_sched_idle.returncode == 0, f'OpenEtrm.Worker --once idle failed:\n{r_sched_idle.stdout}\n{r_sched_idle.stderr}'
        live_rep_idle = json.loads(next(l for l in as_actor(sweeper_id, f"SELECT automation.vol_surface_sweep_job_result({literal(live_job)})::text;").splitlines() if l.startswith('{')))['outcome']
        check('live OpenEtrm.Worker --once ignores unconfigured session close (fits nothing)',
              live_rep_idle['scans'][0]['closeId'] is None and live_rep_idle['scans'][0]['dispatched'] == 0,
              live_rep_idle['scans'][0])

        # Replacement close C4 on configured_session triggers fresh refit via live OpenEtrm.Worker --once!
        c4 = register_close(configured_session, close_day, close_at, 'Synthetic Live E2E Replacement Close 4')
        due_now(live_job)
        r_sched_c4 = subprocess.run([dotnet_bin, str(worker_dll), '--once'], cwd=SOURCE, env=w_env, capture_output=True, text=True, timeout=60)
        assert r_sched_c4.returncode == 0, f'OpenEtrm.Worker --once C4 failed:\n{r_sched_c4.stdout}\n{r_sched_c4.stderr}'
        live_rep_c4 = json.loads(next(l for l in as_actor(sweeper_id, f"SELECT automation.vol_surface_sweep_job_result({literal(live_job)})::text;").splitlines() if l.startswith('{')))['outcome']
        dispatches_c4 = [d for s in live_rep_c4['scans'] if s['closeId'] == c4 for d in s['dispatches']]
        check('live OpenEtrm.Worker --once refits replacement close C4 with a new vol_surface_fit_v1 job',
              live_rep_c4['sweptThrough']['id'] == c4 and len(dispatches_c4) == 1
              and dispatches_c4[0]['state'] == 'queued' and dispatches_c4[0]['riskJobId'] != rj_live,
              live_rep_c4['scans'][0])
    else:
        raise AssertionError('Managed OpenEtrm.Worker.dll / OpenEtrm.Api.dll binaries are required for live E2E verification')

    print('PASS all 0472 vol_surface_close_sweep_v1 native PostgreSQL 19 + live worker checks', flush=True)
finally:
    if startup_attempted and (data / 'postmaster.pid').exists():
        subprocess.run([str(PG / 'pg_ctl'), '-D', str(data), '-m', 'fast', 'stop'], capture_output=True, env=env, cwd=SOURCE)
    if owned.exists() and (owned / '.check-owned').read_text() == marker:
        shutil.rmtree(owned, ignore_errors=True)
