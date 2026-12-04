#!/usr/bin/env python3
"""Native PostgreSQL 19 qualification for single-pass security.has_permission dispatch
(0475_single_pass_permission_dispatch.sql)."""
import argparse
import os
from pathlib import Path
import shlex
import shutil
import subprocess
import sys
import tempfile
from uuid import uuid4

SOURCE = Path(__file__).resolve().parents[1]
MIGRATION = '0475_single_pass_permission_dispatch.sql'

GUARDED_FUNCTIONS = (
    'security.has_permission(text)',
    'security.has_permission_pre_vol_surface_sweeps(text)',
    'security.has_permission_pre_lifecycle_jobs(text)',
    'security.has_pre_pilot_permission(text)',
    'security.principal_has_permission(uuid,uuid,uuid,text,timestamp with time zone)',
)

parser = argparse.ArgumentParser(description='Qualify 0475 single-pass permission dispatch.')
parser.add_argument('--pg-bin', type=Path, required=True)
PG = parser.parse_args().pg_bin.resolve()
sys.path.insert(0, str(SOURCE / 'tools'))
from assistant_context import check_guard, migration_body
from exchange_fixture import fixture as exchange
from preview_fixture import fixture as baseline, trading_fixture
from seed_fixture_market import load_market
from seed_session_closes import seed as seed_session_closes
from seed_vol_surface_definitions import publish_definition as publish_vol_surface_definition

env = {k: v for k, v in os.environ.items() if not k.startswith('PG')}
env['PGTZ'] = 'UTC'
owned = Path(tempfile.mkdtemp(prefix='openetrm-perm-dispatch-', dir='/tmp')).resolve()
data = owned / 'data'
port = '55474'
psql = [str(PG / 'psql'), '-X', '-h', str(owned), '-p', port, '-U', 'preview_owner', '-d', 'postgres', '-qAt', '-v', 'ON_ERROR_STOP=1']


def query(sql, checked=True):
    r = subprocess.run(psql, input=sql, text=True, capture_output=True, env=env, timeout=60, cwd=SOURCE)
    if checked and r.returncode:
        raise RuntimeError(r.stderr)
    return r.stdout.strip() if checked else r


def check(name, condition, actual=None):
    assert condition, f'{name}: {actual}'
    print('PASS ' + name, flush=True)


def expect_guard_failure(mutation, label, body):
    r = query(f'BEGIN;{mutation}\n{body}\nROLLBACK;', checked=False)
    assert r.returncode != 0 and 'permission_dispatch_upgrade' in r.stderr, f'{label}: rc={r.returncode} stderr={r.stderr!r}'
    print('PASS migration 0475 refuses ' + label, flush=True)


def assert_zero_wrappers(label, expected_fn=None):
    counts = query("""
        SELECT coalesce(sum(calls) FILTER (WHERE funcname='has_permission'), 0) || '|' ||
               coalesce(sum(calls) FILTER (WHERE funcname='has_permission_pre_vol_surface_sweeps'), 0) || '|' ||
               coalesce(sum(calls) FILTER (WHERE funcname='has_permission_pre_lifecycle_jobs'), 0) || '|' ||
               coalesce(sum(calls) FILTER (WHERE funcname='has_pre_pilot_permission'), 0) || '|' ||
               coalesce(sum(calls) FILTER (WHERE funcname='pilot_context_live'), 0) || '|' ||
               coalesce(sum(calls) FILTER (WHERE funcname='lifecycle_context_until'), 0) || '|' ||
               coalesce(sum(calls) FILTER (WHERE funcname='vol_surface_sweep_context_until'), 0)
        FROM pg_stat_user_functions WHERE schemaname IN ('security', 'automation');
    """)
    parts = [int(x) for x in counts.split('|')]
    ok = parts[0] > 0 and parts[1:4] == [0, 0, 0]
    if expected_fn == 'pilot_context_live':
        ok = ok and parts[4] > 0
    elif expected_fn == 'lifecycle_context_until':
        ok = ok and parts[5] > 0
    elif expected_fn == 'vol_surface_sweep_context_until':
        ok = ok and parts[6] > 0
    check(label, ok, counts)


startup_attempted = False
try:
    subprocess.run([str(PG / 'initdb'), '-D', str(data), '--auth-local=trust', '--auth-host=reject', '--encoding=UTF8', '--locale=C',
                    '--no-instructions', '--username=preview_owner'], check=True, capture_output=True, env=env, cwd=SOURCE)
    startup_attempted = True
    subprocess.run([str(PG / 'pg_ctl'), '-D', str(data), '-w', '-t', '15', '-l', str(owned / 'postgres.log'), '-o',
                    shlex.join(['-k', str(owned), '-h', '', '-p', port, '-c', 'track_commit_timestamp=on', '-c', 'track_functions=all']), 'start'],
                   check=True, capture_output=True, env=env, cwd=SOURCE)
    assert Path(query('SHOW data_directory;')).resolve() == data

    migrations = sorted((SOURCE / 'db/migrations').glob('[0-9][0-9][0-9][0-9]_*.sql'))
    target_path = next((p for p in migrations if p.name == MIGRATION), None)
    assert target_path is not None, f'Missing migration {MIGRATION}'
    prior = [p for p in migrations if p.name < MIGRATION]
    later = [p for p in migrations if p.name > MIGRATION]
    query((SOURCE / 'db/bootstrap.sql').read_text() + '\n' + '\n'.join(p.read_text() for p in prior))

    # 1. Upgrade guards: config/body, ACL, owner, attributes and missing helper tampering.
    sql_0475 = target_path.read_text()
    body_0475 = migration_body(sql_0475)
    check_guard(query, sql_0475, '0475', 'permission_dispatch_upgrade',
                [(f"ALTER FUNCTION {sig} SET work_mem='64kB';", sig) for sig in GUARDED_FUNCTIONS])
    expect_guard_failure('GRANT EXECUTE ON FUNCTION security.has_permission(text) TO PUBLIC;', 'PUBLIC execute grant', body_0475)
    expect_guard_failure('REVOKE EXECUTE ON FUNCTION security.has_permission(text) FROM openetrm_runtime;', 'revoked runtime grant', body_0475)
    expect_guard_failure('ALTER FUNCTION security.has_permission(text) OWNER TO CURRENT_USER;', 'owner drift', body_0475)
    expect_guard_failure('ALTER FUNCTION security.has_permission(text) SECURITY INVOKER;', 'SECURITY INVOKER drift', body_0475)
    expect_guard_failure('ALTER FUNCTION security.has_permission(text) STRICT;', 'STRICT attribute drift', body_0475)
    expect_guard_failure('ALTER FUNCTION security.has_permission(text) STABLE;', 'volatility drift', body_0475)
    expect_guard_failure('ALTER FUNCTION security.has_permission(text) PARALLEL SAFE;', 'parallelism drift', body_0475)
    expect_guard_failure('CREATE OR REPLACE FUNCTION security.has_permission_pre_lifecycle_jobs(permission text) RETURNS boolean LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$ SELECT false $$;', 'predecessor body drift', body_0475)
    expect_guard_failure('DROP FUNCTION security.has_permission_pre_vol_surface_sweeps(text);', 'missing guarded predecessor', body_0475)

    query(sql_0475 + '\n' + '\n'.join(p.read_text() for p in later))

    # 2. Exact metadata and ACL preservation on security.has_permission(text).
    meta = query("""
        SELECT p.proowner::regrole::text || '|' || coalesce(p.proacl::text,'') || '|' || p.prosecdef::text || '|' ||
               p.provolatile::text || '|' || p.proparallel::text || '|' || p.proisstrict::text || '|' || p.proleakproof::text || '|' ||
               coalesce(array_to_string(p.proconfig, ','), '')
        FROM pg_proc p WHERE p.oid='security.has_permission(text)'::regprocedure;
    """)
    expected_meta = 'openetrm_security_owner|{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner}|true|v|u|false|false|search_path=pg_catalog'
    check('security.has_permission preserves owner, ACL, SECURITY DEFINER, volatility and search_path', meta == expected_meta, meta)

    # 3. Seed baseline workspace, market, trading books and session closes.
    reference, market, security, manifest = baseline(SOURCE)
    query(reference)
    security = load_market(query, market, security, manifest)
    if security.strip():
        query(security)
    query(trading_fixture(manifest['catalogId'], swap_defaults=False, bilateral_products=None))
    seed_session_closes(query, manifest, working=(), input_markets=[])

    tenant = manifest['tenantId']
    workspace = manifest['workspaceId']
    catalog = manifest['catalogId']
    def_rev = manifest['revisionId']
    ref_cat = manifest['referenceCatalogId']
    ref_rev = manifest['referenceRevisionId']
    human = query(f"SELECT p.id FROM security.principals p JOIN security.workspace_memberships m ON m.principal_id=p.id WHERE m.tenant_id='{tenant}' AND m.workspace_id='{workspace}' AND p.kind='human' AND m.login_handle='trader';")
    assert human, 'Missing baseline trader principal'

    def run_as_runtime(token, sql, login='preview_runtime'):
        return query(f"""BEGIN;
            SET LOCAL SESSION AUTHORIZATION {login};
            SELECT security.use_context('{token}');
            {sql}
            ROLLBACK;""")

    # 4. Unbound transaction & mismatched runtime_login.
    unbound = query("BEGIN; SET LOCAL SESSION AUTHORIZATION preview_runtime; SELECT security.has_permission('ReadMarketData') || '|' || security.has_permission(NULL); ROLLBACK;")
    check('unbound runtime transaction denies permissions including NULL', unbound == 'false|false', unbound)

    tok_human = str(uuid4())
    query(f"INSERT INTO security.request_contexts(id,actor_id,tenant_id,workspace_id,delegation_id,runtime_login,expires_at) VALUES('{tok_human}','{human}','{tenant}','{workspace}',NULL,'preview_runtime',clock_timestamp()+interval '10 minutes');")
    tok_wrong_login = str(uuid4())
    query(f"INSERT INTO security.request_contexts(id,actor_id,tenant_id,workspace_id,delegation_id,runtime_login,expires_at) VALUES('{tok_wrong_login}','{human}','{tenant}','{workspace}',NULL,'other_runtime_login',clock_timestamp()+interval '10 minutes');")
    res = query(f"BEGIN; UPDATE security.request_contexts SET backend_pid=pg_backend_pid(), transaction_id=pg_current_xact_id() WHERE id='{tok_wrong_login}'; SET LOCAL SESSION AUTHORIZATION preview_runtime; SELECT security.has_permission('BookTrade'); ROLLBACK;")
    check('mismatched runtime_login denies permission', res == 'f', res)

    # 5. Human runtime context: allowed, ungranted, NULL, single-pass count, expired, disabled, revoked/expired/future grants.
    res = run_as_runtime(tok_human, "SELECT security.has_permission('BookTrade') || '|' || security.has_permission('ManageAccess') || '|' || security.has_permission(NULL);")
    check('human context allows granted permission and denies ungranted and NULL', res == 'true|false|false', res)

    query('SELECT pg_stat_reset();')
    passed_count = run_as_runtime(tok_human, "SELECT count(*) FROM generate_series(1, 50) g WHERE security.has_permission('BookTrade');")
    check('human repeated permission probe evaluates true on every call', passed_count == '50', passed_count)
    assert_zero_wrappers('human single-pass dispatch invokes has_permission without stacked wrapper calls')

    tok_expired = str(uuid4())
    query(f"INSERT INTO security.request_contexts(id,actor_id,tenant_id,workspace_id,delegation_id,runtime_login,expires_at) VALUES('{tok_expired}','{human}','{tenant}','{workspace}',NULL,'preview_runtime',clock_timestamp()-interval '1 second');")
    res = query(f"BEGIN; UPDATE security.request_contexts SET backend_pid=pg_backend_pid(), transaction_id=pg_current_xact_id() WHERE id='{tok_expired}'; SET LOCAL SESSION AUTHORIZATION preview_runtime; SELECT security.has_permission('BookTrade'); ROLLBACK;")
    check('expired request context denies permission', res == 'f', res)

    res = query(f"BEGIN; UPDATE security.principals SET enabled=false WHERE id='{human}'; SET LOCAL SESSION AUTHORIZATION preview_runtime; SELECT security.use_context('{tok_human}'); SELECT security.has_permission('BookTrade'); ROLLBACK;")
    check('disabled principal denies permission', res == 'f', res)

    res = query(f"BEGIN; UPDATE security.workspace_memberships SET enabled=false WHERE (tenant_id,workspace_id,principal_id)=('{tenant}','{workspace}','{human}'); SET LOCAL SESSION AUTHORIZATION preview_runtime; SELECT security.use_context('{tok_human}'); SELECT security.has_permission('BookTrade'); ROLLBACK;")
    check('disabled workspace membership denies permission', res == 'f', res)

    res = query(f"BEGIN; UPDATE security.role_grants SET revoked=true WHERE principal_id='{human}'; SET LOCAL SESSION AUTHORIZATION preview_runtime; SELECT security.use_context('{tok_human}'); SELECT security.has_permission('BookTrade'); ROLLBACK;")
    check('revoked role grant denies permission', res == 'f', res)

    res = query(f"BEGIN; UPDATE security.role_grants SET granted_to=clock_timestamp()-interval '1 second' WHERE principal_id='{human}'; SET LOCAL SESSION AUTHORIZATION preview_runtime; SELECT security.use_context('{tok_human}'); SELECT security.has_permission('BookTrade'); ROLLBACK;")
    check('expired role grant denies permission', res == 'f', res)

    res = query(f"BEGIN; UPDATE security.role_grants SET granted_from=clock_timestamp()+interval '1 hour', granted_to=clock_timestamp()+interval '2 hours' WHERE principal_id='{human}'; SET LOCAL SESSION AUTHORIZATION preview_runtime; SELECT security.use_context('{tok_human}'); SELECT security.has_permission('BookTrade'); ROLLBACK;")
    check('future-dated role grant denies permission', res == 'f', res)

    # 6. Delegated agent, service principal with delegation, rename safety, and delegation denial boundaries.
    agent_a, agent_b, service_p = str(uuid4()), str(uuid4()), str(uuid4())
    trader_role = query("SELECT id FROM security.roles WHERE code='trader';")
    agent_role = query("SELECT id FROM security.roles WHERE code='agent_reader';")
    deleg, deleg_b = str(uuid4()), str(uuid4())
    tok_agent, tok_agent_nodeleg, tok_agent_wrong_deleg = str(uuid4()), str(uuid4()), str(uuid4())
    tok_human_with_deleg, tok_service_with_deleg = str(uuid4()), str(uuid4())
    query(f"""
        INSERT INTO security.principals VALUES('{agent_a}','agent',true),('{agent_b}','agent',true),('{service_p}','service',true);
        INSERT INTO security.workspace_memberships VALUES
          ('{tenant}','{workspace}','{agent_a}','synth_agent_a','Synthetic Agent A',true,1),
          ('{tenant}','{workspace}','{agent_b}','synth_agent_b','Synthetic Agent B',true,1),
          ('{tenant}','{workspace}','{service_p}','synth_svc_perm','Synthetic Service',true,1);
        INSERT INTO security.role_grants VALUES
          ('{uuid4()}','{agent_a}','{agent_role}','{tenant}','{workspace}',clock_timestamp()-interval '1 minute',clock_timestamp()+interval '1 hour',false),
          ('{uuid4()}','{agent_b}','{agent_role}','{tenant}','{workspace}',clock_timestamp()-interval '1 minute',clock_timestamp()+interval '1 hour',false),
          ('{uuid4()}','{service_p}','{trader_role}','{tenant}','{workspace}',clock_timestamp()-interval '1 minute',clock_timestamp()+interval '1 hour',false);
        INSERT INTO security.agent_delegations VALUES
          ('{deleg}','{agent_a}','{human}','{tenant}','{workspace}',clock_timestamp()-interval '1 minute',clock_timestamp()+interval '1 hour',false),
          ('{deleg_b}','{agent_b}','{human}','{tenant}','{workspace}',clock_timestamp()-interval '1 minute',clock_timestamp()+interval '1 hour',false);
        INSERT INTO security.delegation_permissions VALUES('{deleg}','ReadMarketData'),('{deleg}','BookTrade'),('{deleg_b}','ReadMarketData');
        INSERT INTO security.request_contexts(id,actor_id,tenant_id,workspace_id,delegation_id,runtime_login,expires_at) VALUES
          ('{tok_agent}','{agent_a}','{tenant}','{workspace}','{deleg}','preview_runtime',clock_timestamp()+interval '10 minutes'),
          ('{tok_agent_nodeleg}','{agent_a}','{tenant}','{workspace}',NULL,'preview_runtime',clock_timestamp()+interval '10 minutes'),
          ('{tok_agent_wrong_deleg}','{agent_a}','{tenant}','{workspace}','{deleg_b}','preview_runtime',clock_timestamp()+interval '10 minutes'),
          ('{tok_human_with_deleg}','{human}','{tenant}','{workspace}','{deleg}','preview_runtime',clock_timestamp()+interval '10 minutes'),
          ('{tok_service_with_deleg}','{service_p}','{tenant}','{workspace}','{deleg}','preview_runtime',clock_timestamp()+interval '10 minutes');
    """)
    query('SELECT pg_stat_reset();')
    res = run_as_runtime(tok_agent, "SELECT security.has_permission('ReadMarketData') || '|' || security.has_permission('ReadTrades') || '|' || security.has_permission('BookTrade') || '|' || security.has_permission(NULL);")
    check('delegated agent admits delegated+held permission and denies undelegated, agent-unheld and NULL', res == 'true|false|false|false', res)
    assert_zero_wrappers('delegated agent single-pass dispatch invokes zero stacked wrappers')

    # Verify rename safety ($1 instead of has_permission.permission) for agent callers.
    res = query(f"""BEGIN;
        ALTER FUNCTION security.has_permission(text) RENAME TO probe_renamed_has_permission;
        SET LOCAL SESSION AUTHORIZATION preview_runtime;
        SELECT security.use_context('{tok_agent}');
        SELECT security.probe_renamed_has_permission('ReadMarketData') || '|' || security.probe_renamed_has_permission('ReadTrades');
        ROLLBACK;""")
    check('renamed security.has_permission executes cleanly for delegated agent callers', res == 'true|false', res)

    check('agent without delegation denies permission', run_as_runtime(tok_agent_nodeleg, "SELECT security.has_permission('ReadMarketData');") == 'f')
    check('agent presenting another agent delegation denies permission', run_as_runtime(tok_agent_wrong_deleg, "SELECT security.has_permission('ReadMarketData');") == 'f')
    check('human with non-null delegation_id denies permission', run_as_runtime(tok_human_with_deleg, "SELECT security.has_permission('ReadMarketData');") == 'f')
    check('service principal with non-null delegation_id denies permission', run_as_runtime(tok_service_with_deleg, "SELECT security.has_permission('ReadMarketData');") == 'f')

    res = query(f"BEGIN; UPDATE security.agent_delegations SET revoked=true WHERE id='{deleg}'; SET LOCAL SESSION AUTHORIZATION preview_runtime; SELECT security.use_context('{tok_agent}'); SELECT security.has_permission('ReadMarketData'); ROLLBACK;")
    check('revoked agent delegation denies permission', res == 'f', res)

    res = query(f"BEGIN; UPDATE security.agent_delegations SET granted_to=clock_timestamp()-interval '1 second' WHERE id='{deleg}'; SET LOCAL SESSION AUTHORIZATION preview_runtime; SELECT security.use_context('{tok_agent}'); SELECT security.has_permission('ReadMarketData'); ROLLBACK;")
    check('expired agent delegation denies permission', res == 'f', res)

    res = query(f"BEGIN; UPDATE security.agent_delegations SET granted_from=clock_timestamp()+interval '1 hour', granted_to=clock_timestamp()+interval '2 hours' WHERE id='{deleg}'; SET LOCAL SESSION AUTHORIZATION preview_runtime; SELECT security.use_context('{tok_agent}'); SELECT security.has_permission('ReadMarketData'); ROLLBACK;")
    check('future-dated agent delegation denies permission', res == 'f', res)

    res = [line for line in query(f"BEGIN; WITH del AS (DELETE FROM security.role_permissions WHERE role_id='{trader_role}' AND permission='CreateDelegations' RETURNING 1) SELECT (SELECT count(*) FROM del); SET LOCAL SESSION AUTHORIZATION preview_runtime; SELECT security.use_context('{tok_agent}'); SELECT security.has_permission('ReadMarketData'); ROLLBACK;").splitlines() if line]
    check('delegated agent denies permission when delegator lacks CreateDelegations', res == ['1', 'f'], res)

    res = [line for line in query(f"BEGIN; WITH del AS (DELETE FROM security.role_permissions WHERE role_id='{trader_role}' AND permission='ReadMarketData' RETURNING 1) SELECT (SELECT count(*) FROM del); SET LOCAL SESSION AUTHORIZATION preview_runtime; SELECT security.use_context('{tok_agent}'); SELECT security.has_permission('ReadMarketData'); ROLLBACK;").splitlines() if line]
    check('delegated agent denies permission when delegator lacks requested permission', res == ['1', 'f'], res)

    # 7. Pilot, lifecycle, and vol_surface_close_sweep pilot_run_contexts dispatch branches.
    pilot_role = str(uuid4())
    sched_principal = str(uuid4())
    worker_id = str(uuid4())
    close_id = query(f"SELECT id FROM market_data.market_closes WHERE catalog_id='{catalog}' ORDER BY publication_order LIMIT 1;")
    session_code = query(f"SELECT code FROM market_data.close_sessions WHERE catalog_id='{catalog}' ORDER BY code LIMIT 1;")
    book_id = query(f"SELECT id FROM trading.books WHERE catalog_id='{catalog}' ORDER BY id LIMIT 1;")
    assert close_id and session_code and book_id, (close_id, session_code, book_id)

    query(f"""
        CREATE ROLE perm_dispatch_sched LOGIN IN ROLE openetrm_scheduler;
        CREATE ROLE perm_dispatch_runtime LOGIN IN ROLE openetrm_runtime;
        INSERT INTO security.roles(id,code,name) VALUES('{pilot_role}','synth_pilot_all','Synthetic Pilot All');
        INSERT INTO security.role_permissions SELECT '{pilot_role}'::uuid, p FROM unnest(ARRAY[
          'RunJobs','ReadMarketData','ReadTrades','RunValuation','RunScenario','ImportObservations','PublishMarketData','AmendTrade','BookTrade','ManageJobs'
        ]) p;
        INSERT INTO security.principals VALUES('{sched_principal}','service',true);
        INSERT INTO security.workspace_memberships VALUES('{tenant}','{workspace}','{sched_principal}','synth_sched_svc','Synthetic Scheduler',true,1);
        INSERT INTO security.role_grants VALUES
          ('{uuid4()}','{sched_principal}','{pilot_role}','{tenant}','{workspace}',clock_timestamp()-interval '1 minute',clock_timestamp()+interval '1 hour',false),
          ('{uuid4()}','{human}','{pilot_role}','{tenant}','{workspace}',clock_timestamp()-interval '1 minute',clock_timestamp()+interval '1 hour',false);
        INSERT INTO automation.workers(login,principal_id,tenant_id,workspace_id,kind) VALUES('perm_dispatch_sched','{sched_principal}','{tenant}','{workspace}','scheduler');
        INSERT INTO automation.pilot_runtime_logins(worker_login,catalog_id,runtime_login) VALUES('perm_dispatch_sched','{catalog}','perm_dispatch_runtime');
    """)

    # 7a. generated_pilot_close_v1 (0056 pilot_run_contexts branch: pilot_publication false/true, expired lease, NULL).
    p_profile, p_job, p_run, tok_pilot = [str(uuid4()) for _ in range(4)]
    val_policy = '{"curveNumericalPolicy":"p","riskNumericalPolicy":"p","futuresConvention":"p","swapConvention":"p","rateNumericalPolicy":"p","discountInterpolationPolicy":"p","bumpConvention":"p","bumpBasis":"p","bumpTicks":1}'
    query(f"""
        INSERT INTO automation.pilot_close_profiles VALUES(
          '{p_profile}',1,'{tenant}','{workspace}','{catalog}','{def_rev}','{close_id}','{ref_cat}','{ref_rev}','fixture',
          1,'seeded_clearing_tick_move_v1','clearing_increment','carry_exact_anchor_v1','carry_exact_anchor_frozen_facts_v1',
          'retained_live_members_v1','every_utc_calendar_day_v1','utc_due_instant_v1','{val_policy}'::jsonb,'{session_code}'
        );
        INSERT INTO automation.jobs(id,tenant_id,workspace_id,owner_id,delegation_id,name,operation,state,version,next_due_at,expires_at,interval_seconds,time_zone,misfire,overlap_policy,timeout_seconds,maximum_attempts,created_at,pilot_profile_id,pilot_profile_version)
        VALUES('{p_job}','{tenant}','{workspace}','{human}',NULL,'Pilot Perm Test','generated_pilot_close_v1','active',1,clock_timestamp(),clock_timestamp()+interval '1 hour',86400,'UTC','run_once','forbid',300,1,clock_timestamp(),'{p_profile}',1);
        INSERT INTO automation.runs(id,job_id,tenant_id,workspace_id,due_at,job_version,state,fence,attempt,worker_id,worker_login,lease_until,started_at,deadline_at)
        VALUES('{p_run}','{p_job}','{tenant}','{workspace}',clock_timestamp(),1,'running',1,1,'{worker_id}','perm_dispatch_sched',clock_timestamp()+interval '10 minutes',clock_timestamp(),clock_timestamp()+interval '10 minutes');
        INSERT INTO security.request_contexts(id,actor_id,tenant_id,workspace_id,delegation_id,runtime_login,expires_at,pilot_publication)
        VALUES('{tok_pilot}','{sched_principal}','{tenant}','{workspace}',NULL,'perm_dispatch_runtime',clock_timestamp()+interval '10 minutes',false);
        INSERT INTO automation.pilot_run_contexts VALUES('{tok_pilot}','{p_run}',1,'{worker_id}','perm_dispatch_sched');
    """)
    query('SELECT pg_stat_reset();')
    res = run_as_runtime(tok_pilot, "SELECT security.has_permission('ReadMarketData') || '|' || security.has_permission('ImportObservations') || '|' || security.has_permission('PublishMarketData') || '|' || security.has_permission(NULL);", login='perm_dispatch_runtime')
    check('generated_pilot_close_v1 with pilot_publication=false allows ReadMarketData and denies publication/NULL', res == 'true|false|false|false', res)
    assert_zero_wrappers('generated_pilot_close_v1 dispatches via pilot_context_live with zero stacked wrappers', expected_fn='pilot_context_live')

    res = query(f"BEGIN; UPDATE security.request_contexts SET pilot_publication=true WHERE id='{tok_pilot}'; SET LOCAL SESSION AUTHORIZATION perm_dispatch_runtime; SELECT security.use_context('{tok_pilot}'); SELECT security.has_permission('ReadMarketData') || '|' || security.has_permission('ImportObservations') || '|' || security.has_permission('PublishMarketData') || '|' || security.has_permission(NULL); ROLLBACK;")
    check('generated_pilot_close_v1 with pilot_publication=true admits publication and denies NULL', res == 'true|true|true|false', res)

    res = query(f"BEGIN; UPDATE automation.runs SET lease_until=clock_timestamp()-interval '1 second' WHERE id='{p_run}'; SET LOCAL SESSION AUTHORIZATION perm_dispatch_runtime; SELECT security.use_context('{tok_pilot}'); SELECT security.has_permission('ReadMarketData'); ROLLBACK;")
    check('generated_pilot_close_v1 denies permission when pilot_context_live is false (expired lease)', res == 'f', res)

    # 7b. vol_surface_close_sweep_v1 (0472 pilot_run_contexts branch: allowed, unallowed even if service holds it, NULL, owner revocation without fallthrough).
    ex_ref, ex_mkt, ex_sec, ex_trd, ex_manifest = exchange(SOURCE)
    query(ex_ref)
    ex_sec = load_market(query, ex_mkt, ex_sec, ex_manifest)
    if ex_sec.strip():
        query(ex_sec)
    query(ex_trd)
    ex_cat, ex_ten, ex_ws = ex_manifest['catalogId'], ex_manifest['tenantId'], ex_manifest['workspaceId']
    seed_session_closes(query, ex_manifest, working=(), input_markets=[])
    ex_session = query(f"SELECT code FROM market_data.close_sessions WHERE catalog_id='{ex_cat}' ORDER BY code LIMIT 1;")
    ex_def_id = publish_vol_surface_definition(query, ex_manifest, 'nymex_on', 'nymex_on_perm_disp', 'NYMEX Perm Dispatch', transport_wing_rule='model_continuation_v1')['id']
    ex_owner = query(f"SELECT p.id FROM security.principals p JOIN security.workspace_memberships m ON m.principal_id=p.id WHERE m.tenant_id='{ex_ten}' AND m.workspace_id='{ex_ws}' AND p.kind='human' ORDER BY p.id LIMIT 1;")
    ex_sched_p = str(uuid4())
    query(f"""
        CREATE ROLE perm_dispatch_ex_sched LOGIN IN ROLE openetrm_scheduler;
        CREATE ROLE perm_dispatch_ex_runtime LOGIN IN ROLE openetrm_runtime;
        INSERT INTO security.principals VALUES('{ex_sched_p}','service',true);
        INSERT INTO security.workspace_memberships VALUES('{ex_ten}','{ex_ws}','{ex_sched_p}','synth_ex_sched','Synthetic Ex Sched',true,1);
        INSERT INTO security.role_grants VALUES
          ('{uuid4()}','{ex_sched_p}','{pilot_role}','{ex_ten}','{ex_ws}',clock_timestamp()-interval '1 minute',clock_timestamp()+interval '1 hour',false),
          ('{uuid4()}','{ex_owner}','{pilot_role}','{ex_ten}','{ex_ws}',clock_timestamp()-interval '1 minute',clock_timestamp()+interval '1 hour',false);
        INSERT INTO automation.workers(login,principal_id,tenant_id,workspace_id,kind) VALUES('perm_dispatch_ex_sched','{ex_sched_p}','{ex_ten}','{ex_ws}','scheduler');
        INSERT INTO automation.pilot_runtime_logins(worker_login,catalog_id,runtime_login) VALUES('perm_dispatch_ex_sched','{ex_cat}','perm_dispatch_ex_runtime');
    """)
    sec_gen = query("SELECT generation FROM security.epoch;")
    vs_profile, vs_enroll, vs_job, vs_run, tok_vs = [str(uuid4()) for _ in range(5)]
    query(f"""
        BEGIN;
        INSERT INTO automation.vol_surface_sweep_profiles VALUES(
          '{vs_profile}','{ex_ten}','{ex_ws}','{ex_cat}','{ex_session}',DATE '2020-12-01',DATE '2021-01-31',
          'vol_surface_close_sweep_v1','current_knowledge_at_execution_v1','option_sensitivities_layers_v1',
          1,2,0.01,0.01,0.01,4,2
        );
        INSERT INTO automation.vol_surface_sweep_enrollments VALUES('{vs_enroll}',1,'{vs_profile}','{ex_cat}','{vs_job}');
        INSERT INTO automation.vol_surface_sweep_targets VALUES('{vs_profile}','{ex_cat}','{ex_def_id}',1);
        INSERT INTO automation.jobs(id,tenant_id,workspace_id,owner_id,delegation_id,name,operation,state,version,next_due_at,expires_at,interval_seconds,time_zone,misfire,overlap_policy,timeout_seconds,maximum_attempts,created_at,vol_surface_sweep_profile_id)
        VALUES('{vs_job}','{ex_ten}','{ex_ws}','{ex_owner}',NULL,'VS Sweep Perm Test','vol_surface_close_sweep_v1','active',1,clock_timestamp(),clock_timestamp()+interval '1 hour',60,'UTC','run_once','forbid',30,1,clock_timestamp(),'{vs_profile}');
        COMMIT;
        INSERT INTO automation.runs(id,job_id,tenant_id,workspace_id,due_at,job_version,state,fence,attempt,worker_id,worker_login,lease_until,started_at,deadline_at)
        VALUES('{vs_run}','{vs_job}','{ex_ten}','{ex_ws}',clock_timestamp(),1,'running',1,1,'{worker_id}','perm_dispatch_ex_sched',clock_timestamp()+interval '10 minutes',clock_timestamp(),clock_timestamp()+interval '10 minutes');
        INSERT INTO security.request_contexts(id,actor_id,tenant_id,workspace_id,delegation_id,runtime_login,expires_at)
        VALUES('{tok_vs}','{ex_sched_p}','{ex_ten}','{ex_ws}',NULL,'perm_dispatch_ex_runtime',clock_timestamp()+interval '10 minutes');
        INSERT INTO automation.pilot_run_contexts VALUES('{tok_vs}','{vs_run}',1,'{worker_id}','perm_dispatch_ex_sched');
        INSERT INTO automation.vol_surface_sweep_admissions VALUES('{tok_vs}',{sec_gen},clock_timestamp()+interval '10 minutes',clock_timestamp()-interval '1 second');
    """)
    query('SELECT pg_stat_reset();')
    res = run_as_runtime(tok_vs, "SELECT security.has_permission('RunJobs') || '|' || security.has_permission('PublishMarketData') || '|' || security.has_permission('AmendTrade') || '|' || security.has_permission(NULL);", login='perm_dispatch_ex_runtime')
    check('vol_surface_close_sweep_v1 admits sweep permissions and denies AmendTrade (held by service) and NULL', res == 'true|true|false|false', res)
    assert_zero_wrappers('vol_surface_close_sweep_v1 dispatches via vol_surface_sweep_context_until with zero stacked wrappers', expected_fn='vol_surface_sweep_context_until')

    res = query(f"BEGIN; UPDATE security.role_grants SET revoked=true WHERE principal_id='{ex_owner}'; SET LOCAL SESSION AUTHORIZATION perm_dispatch_ex_runtime; SELECT security.use_context('{tok_vs}'); SELECT security.has_permission('RunJobs') || '|' || security.has_permission('ReadMarketData'); ROLLBACK;")
    check('vol_surface_close_sweep_v1 denies permissions on owner revocation without ordinary fallthrough', res == 'false|false', res)

    # 7c. lifecycle_action_v1 (0279 pilot_run_contexts branch: allowed, unallowed even if service holds it, NULL, owner revocation without fallthrough).
    lc_profile, lc_enroll, lc_job, lc_run, tok_lc = [str(uuid4()) for _ in range(5)]
    query(f"""
        BEGIN;
        INSERT INTO automation.lifecycle_profiles(
          id,tenant_id,workspace_id,catalog_id,handler,action,knowledge_policy,settings_policy,input_policy
        ) VALUES(
          '{lc_profile}','{tenant}','{workspace}','{catalog}','lifecycle_close_sweep','lifecycle.close_sweep',
          'current_knowledge_at_execution_v1','source_known_exact_action_settings_v1','source_derived_only_no_cash_corrections_v1'
        );
        INSERT INTO automation.close_sweep_enrollments VALUES(
          '{lc_enroll}',1,'{lc_profile}','{catalog}','{lc_job}','{session_code}',DATE '2020-12-01',DATE '2021-01-31',
          false,true,false,false,NULL,NULL,NULL,'lifecycle_close_sweep_v1',4,2,30,1
        );
        INSERT INTO automation.close_sweep_books VALUES('{lc_profile}','{catalog}','{book_id}');
        INSERT INTO automation.jobs(id,tenant_id,workspace_id,owner_id,delegation_id,name,operation,state,version,next_due_at,expires_at,interval_seconds,time_zone,misfire,overlap_policy,timeout_seconds,maximum_attempts,created_at,lifecycle_profile_id)
        VALUES('{lc_job}','{tenant}','{workspace}','{human}',NULL,'LC Sweep Perm Test','lifecycle_action_v1','active',1,clock_timestamp(),clock_timestamp()+interval '1 hour',60,'UTC','run_once','forbid',30,1,clock_timestamp(),'{lc_profile}');
        COMMIT;
        INSERT INTO automation.runs(id,job_id,tenant_id,workspace_id,due_at,job_version,state,fence,attempt,worker_id,worker_login,lease_until,started_at,deadline_at)
        VALUES('{lc_run}','{lc_job}','{tenant}','{workspace}',clock_timestamp(),1,'running',1,1,'{worker_id}','perm_dispatch_sched',clock_timestamp()+interval '10 minutes',clock_timestamp(),clock_timestamp()+interval '10 minutes');
        INSERT INTO security.request_contexts(id,actor_id,tenant_id,workspace_id,delegation_id,runtime_login,expires_at)
        VALUES('{tok_lc}','{sched_principal}','{tenant}','{workspace}',NULL,'perm_dispatch_runtime',clock_timestamp()+interval '10 minutes');
        INSERT INTO automation.pilot_run_contexts VALUES('{tok_lc}','{lc_run}',1,'{worker_id}','perm_dispatch_sched');
        INSERT INTO automation.lifecycle_admissions VALUES('{tok_lc}',{sec_gen},clock_timestamp()+interval '10 minutes',clock_timestamp()-interval '1 second');
    """)
    query('SELECT pg_stat_reset();')
    res = run_as_runtime(tok_lc, "SELECT security.has_permission('RunJobs') || '|' || security.has_permission('ReadMarketData') || '|' || security.has_permission('PublishMarketData') || '|' || security.has_permission(NULL);", login='perm_dispatch_runtime')
    check('lifecycle_action_v1 admits lifecycle permissions and denies PublishMarketData (held by service) and NULL', res == 'true|true|false|false', res)
    assert_zero_wrappers('lifecycle_action_v1 dispatches via lifecycle_context_until with zero stacked wrappers', expected_fn='lifecycle_context_until')

    res = query(f"BEGIN; UPDATE security.role_grants SET revoked=true WHERE principal_id='{human}'; SET LOCAL SESSION AUTHORIZATION perm_dispatch_runtime; SELECT security.use_context('{tok_lc}'); SELECT security.has_permission('RunJobs') || '|' || security.has_permission('ReadMarketData'); ROLLBACK;")
    check('lifecycle_action_v1 denies permissions on owner revocation without ordinary fallthrough', res == 'false|false', res)

    print('PASS 0475 single-pass security.has_permission dispatch checks completed', flush=True)
finally:
    if startup_attempted:
        subprocess.run([str(PG / 'pg_ctl'), '-D', str(data), '-m', 'fast', 'stop'], capture_output=True, env=env)
    shutil.rmtree(owned, ignore_errors=True)
