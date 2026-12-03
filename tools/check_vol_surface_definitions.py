#!/usr/bin/env python3
"""Native PostgreSQL 19 qualification for D512 Increment 1: versioned volatility surface definitions,
dated absolute default shocks, populated-upgrade legacy preservation, and worker attempt fencing."""
import argparse
from datetime import datetime, timedelta
import hashlib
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
MODEL = 'smile_quadratic_log_moneyness_v1'
CRR = 'american_futures_option_crr_v1'
BLACK76 = 'european_futures_option_black76_v1'
MIGRATION = '0465_vol_surface_definitions.sql'

parser = argparse.ArgumentParser(description='Qualify volatility surface definitions, dated defaults, worker fencing and populated upgrade.')
parser.add_argument('--pg-bin', type=Path, required=True)
PG = parser.parse_args().pg_bin.resolve()
sys.path.insert(0, str(SOURCE / 'tools'))
from preview_fixture import fixture as baseline
from exchange_fixture import fixture as exchange
from native_read_transport import NativeReadTransport
from seed_fixture_market import load_market
from check_risk_jobs_db import provision_worker

env = {k: v for k, v in os.environ.items() if not k.startswith('PG')}
env['PGTZ'] = 'UTC'
owned = Path(tempfile.mkdtemp(prefix='openetrm-vol-def-', dir='/tmp')).resolve()
data = owned / 'data'
marker = str(uuid4())
(owned / '.check-owned').write_text(marker)
port = '55458'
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


def digest(surface):
    return hashlib.sha256(json.dumps(surface, sort_keys=True).encode()).hexdigest()


def check(name, condition, actual=None):
    assert condition, f'{name}: {actual}'
    print('PASS ' + name, flush=True)


def rejection(body, code=None, state='P0001'):
    guard = '' if code is None else f"IF SQLERRM<>{literal(code)} THEN RAISE;END IF;"
    return f"DO $$ BEGIN {body};RAISE EXCEPTION 'Expected rejection';EXCEPTION WHEN SQLSTATE '{state}' THEN {guard}END $$;"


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
    before_0465 = [p for p in migrations if p.name < MIGRATION]
    after_0465 = [p for p in migrations if p.name >= MIGRATION]
    query((SOURCE / 'db/bootstrap.sql').read_text() + '\n' + '\n'.join(p.read_text() for p in before_0465))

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

    catalog, tenant, workspace = (manifest[k] for k in ('catalogId', 'tenantId', 'workspaceId'))
    issuer = manifest['identityIssuer']
    ref_catalog, ref_revision = manifest['referenceCatalogId'], manifest['referenceRevisionId']
    frame_at = next(f['at'] for f in manifest['frames'] if f['at'].startswith('2026-10-16'))
    at_dt = datetime.fromisoformat(frame_at.replace('Z', '+00:00'))
    day = frame_at[:10]
    product_on = {'referenceCatalogId': ref_catalog, 'referenceRevisionId': ref_revision, 'code': 'nymex_on'}
    product_lo = {'referenceCatalogId': ref_catalog, 'referenceRevisionId': ref_revision, 'code': 'nymex_lo'}
    pins = query(f"SELECT string_agg(id::text,',' ORDER BY id) FROM(SELECT id FROM market_data.observations "
                 f"WHERE(catalog_id,definition_revision_id,observed_at)=('{catalog}','{manifest['revisionId']}','{frame_at}') ORDER BY id LIMIT 2)x;").split(',')
    trader_id = query(f"SELECT principal_id FROM security.identity_bindings WHERE issuer='{issuer}' AND subject='trader';")
    editor_id = query(f"SELECT principal_id FROM security.identity_bindings WHERE issuer='{issuer}' AND subject='editor';")
    approver_id = query(f"SELECT principal_id FROM security.identity_bindings WHERE issuer='{issuer}' AND subject='approver';")
    viewer_id = query(f"SELECT principal_id FROM security.identity_bindings WHERE issuer='{issuer}' AND subject='viewer';")

    # Record a pre-0465 legacy surface row before applying 0465 to verify populated-upgrade preservation.
    legacy_surface = {'synthetic': 'legacy_pre_0465', 'sensitivities': {'policy': 'synthetic_selection', 'volatilityBump': '0.01'},
                      'expiries': [], 'series': []}
    legacy_frame = str(uuid4())
    legacy_pins_sql = 'ARRAY[' + ','.join(literal(p) for p in pins) + ']::uuid[]'
    legacy_recorded = json.loads(query(
        f"SELECT trading.record_vol_surface_revision('{catalog}','{trader_id}','{uuid4()}',{jlit(product_on)},'{day}','{MODEL}','{CRR}',"
        f"'{legacy_frame}',NULL,'{frame_at}'::timestamptz,{legacy_pins_sql},{jlit(legacy_surface)},'{digest(legacy_surface)}')::text;"))
    legacy_rev = legacy_recorded['revision']

    # Apply 0465_vol_surface_definitions.sql (and any later migrations).
    assert any(p.name == MIGRATION for p in after_0465), f'Missing migration {MIGRATION}'
    for path in after_0465:
        query(path.read_text())

    # Grant trader PublishMarketData and provision worker before submitting jobs (so security.epoch stays stable).
    fit_role, fit_grant = str(uuid4()), str(uuid4())
    query(f"INSERT INTO security.roles(id,code,name) VALUES('{fit_role}','synthetic_vol_def_fitter','Synthetic vol def fitter');"
          f"INSERT INTO security.role_permissions VALUES('{fit_role}','PublishMarketData');"
          f"INSERT INTO security.role_grants VALUES('{fit_grant}','{trader_id}','{fit_role}','{tenant}','{workspace}',clock_timestamp()-interval '1 minute','9999-12-31',false);")
    provision_worker(query, manifest, 'synthetic_def_worker')

    def token(subject, ttl=60):
        return query(f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
                     f"'{issuer}','{subject}','human_interactive','{tenant}','{workspace}',NULL,'preview_runtime',{ttl});")

    def as_user(subject, statements, end='COMMIT'):
        return query(f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{token(subject)}');{statements}{end};")

    def as_user_refused(subject, body, code=None, state='P0001', prefix=''):
        return as_user(subject, prefix + rejection(body, code, state), end='ROLLBACK') is not None

    def capture(subject='approver'):
        return as_user(subject, f"SELECT security.resolve_operation_context('{catalog}','{day}',NULL);")

    # 1. Populated-upgrade legacy continuity & zero backfills.
    check('migration 0465 leaves legacy pre-0465 row intact with null definition/default and invents zero authored definitions or defaults',
          query(f"SELECT concat_ws('|',surface_definition_id IS NULL,surface_definition_version IS NULL,shock_default_id IS NULL,content_sha256) "
                f"FROM trading.vol_surface_revisions WHERE(catalog_id,id)=('{catalog}','{legacy_rev}');") == f"t|t|t|{digest(legacy_surface)}"
          and query("SELECT concat_ws('|',(SELECT count(*) FROM market_data.vol_surface_definitions),(SELECT count(*) FROM market_data.vol_surface_definition_versions),(SELECT count(*) FROM market_data.vol_surface_shock_defaults));") == '0|0|0'
          and query("SELECT count(*) FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace WHERE n.nspname='trading' AND p.proname='record_vol_surface_revision' AND p.pronargs=13;") == '0')
    check('legacy pre-0465 row remains immutable after upgrade',
          query(f"BEGIN;{rejection('UPDATE trading.vol_surface_revisions SET catalog_id=catalog_id', None, '55000')}"
                f"{rejection('DELETE FROM trading.vol_surface_revisions', None, '55000')}ROLLBACK;") is not None)

    ctx_before_publish = capture('trader')
    legacy_read = json.loads(as_user('trader',
        f"SELECT security.use_market_context('{catalog}','{ctx_before_publish}');"
        f"SELECT security.use_trading_context('{catalog}','{frame_at}');"
        f"SELECT security.read_vol_surface('{catalog}','{manifest['revisionId']}',{jlit(product_on)},'{day}','{MODEL}',NULL,'{frame_at}'::timestamptz,{legacy_pins_sql})::text;",
        end='ROLLBACK'))
    check('legacy pre-0465 row reads cleanly as legacy with null definition and shockDefault',
          legacy_read['revision'] == legacy_rev and legacy_read['legacy'] is True
          and legacy_read['surfaceDefinition'] is None and legacy_read['shockDefault'] is None, legacy_read)

    # 2. Permission boundary: viewer/editor/approver hold NO ReadTrades; direct table access is denied.
    for slug, pid in (('viewer', viewer_id), ('editor', editor_id), ('approver', approver_id)):
        check(f'{slug} holds no ReadTrades permission',
              query(f"SELECT security.principal_has_permission('{pid}','{tenant}','{workspace}','ReadTrades',clock_timestamp());") == 'f')
    for tbl in ('vol_surface_definitions', 'vol_surface_definition_versions', 'vol_surface_definition_requests',
                'vol_surface_shock_defaults', 'vol_surface_shock_default_commands'):
        check(f'runtime and risk worker hold no direct table access to market_data.{tbl}',
              query(f"SELECT has_table_privilege('openetrm_runtime','market_data.{tbl}','SELECT') "
                    f"OR has_table_privilege('openetrm_risk_worker','market_data.{tbl}','SELECT');") == 'f')

    # 3. Draft save, exercise-style / solver-policy parity, and D238 replay/conflict.
    def save_body(request_id, code='nymex_on_default', name='NYMEX ON Default', product=None, model=MODEL, solver=CRR,
                  def_id=None, version=None, generation=None, expected_state=None):
        return {
            'requestId': request_id,
            'definition': {'code': code, 'name': name, 'product': product or product_on, 'model': model, 'solverPolicy': solver},
            'id': def_id, 'version': version, 'generation': generation, 'expectedState': expected_state,
        }

    req_save1 = str(uuid4())
    draft_payload = save_body(req_save1)
    check('viewer and approver (without WriteMarketDefinitions) cannot save a surface definition draft',
          as_user_refused('viewer', f"PERFORM security.save_vol_surface_definition('{catalog}',{jlit(draft_payload)})", 'vol_surface_definition_denied', '42501')
          and as_user_refused('approver', f"PERFORM security.save_vol_surface_definition('{catalog}',{jlit(draft_payload)})", 'vol_surface_definition_denied', '42501'))
    check('saving an American product with Black-76 or unknown model or bad code is refused',
          as_user_refused('editor', f"PERFORM security.save_vol_surface_definition('{catalog}',{jlit(save_body(str(uuid4()), solver=BLACK76))})", 'vol_surface_definition')
          and as_user_refused('editor', f"PERFORM security.save_vol_surface_definition('{catalog}',{jlit(save_body(str(uuid4()), model='smile_unknown_v1'))})", 'vol_model_unknown')
          and as_user_refused('editor', f"PERFORM security.save_vol_surface_definition('{catalog}',{jlit(save_body(str(uuid4()), code='BadCode'))})", 'vol_surface_definition'))

    # European product solver parity in a rolled-back probe.
    eur_check = query(
        "BEGIN;"
        "SET LOCAL session_replication_role=replica;"
        f"UPDATE ref_data.futures_option_products SET exercise_style='european' WHERE(catalog_id,revision_id,code)=('{ref_catalog}','{ref_revision}','nymex_lo');"
        "SET LOCAL session_replication_role=origin;"
        f"SET LOCAL SESSION AUTHORIZATION preview_runtime;"
        f"SELECT security.use_context('{token('editor')}');"
        + rejection(f"PERFORM security.save_vol_surface_definition('{catalog}',{jlit(save_body(str(uuid4()), code='nymex_lo_eur', product=product_lo, solver=CRR))})", 'vol_surface_definition')
        + f"SELECT security.save_vol_surface_definition('{catalog}',{jlit(save_body(str(uuid4()), code='nymex_lo_eur', product=product_lo, solver=BLACK76))})::text;"
        "ROLLBACK;")
    check('a European product refuses CRR and accepts Black-76',
          json.loads(eur_check.splitlines()[-1])['state'] == 'draft', eur_check)

    saved1 = json.loads(as_user('editor', f"SELECT security.save_vol_surface_definition('{catalog}',{jlit(draft_payload)})::text;"))
    def_id = saved1['id']
    check('editor without ReadTrades saves a valid draft (v1 gen1)',
          saved1['version'] == 1 and saved1['generation'] == 1 and saved1['state'] == 'draft', saved1)
    replay1 = json.loads(as_user('editor', f"SELECT security.save_vol_surface_definition('{catalog}',{jlit(draft_payload)})::text;"))
    check('D238 save replay returns identical outcome and payload mismatch conflicts',
          replay1 == saved1
          and as_user_refused('editor', f"PERFORM security.save_vol_surface_definition('{catalog}',{jlit(save_body(req_save1, name='Other Name'))})", 'vol_surface_definition_conflict'))

    # Edit draft -> gen 2; stale gen fails.
    edit_payload = save_body(str(uuid4()), name='NYMEX ON Default Surface', def_id=def_id, version=1, generation=1, expected_state='draft')
    saved2 = json.loads(as_user('editor', f"SELECT security.save_vol_surface_definition('{catalog}',{jlit(edit_payload)})::text;"))
    check('editing draft bumps generation and stale generation conflicts',
          saved2['generation'] == 2 and saved2['version'] == 1
          and as_user_refused('editor', f"PERFORM security.save_vol_surface_definition('{catalog}',{jlit(save_body(str(uuid4()), name='Stale', def_id=def_id, version=1, generation=1, expected_state='draft'))})", 'vol_surface_definition_conflict'))

    check('draft is visible to editor and approver, hidden from viewer',
          len(json.loads(as_user('editor', f"SELECT security.read_vol_surface_definitions('{catalog}',NULL)::text;", end='ROLLBACK'))) == 1
          and len(json.loads(as_user('approver', f"SELECT security.read_vol_surface_definitions('{catalog}',NULL)::text;", end='ROLLBACK'))) == 1
          and len(json.loads(as_user('viewer', f"SELECT security.read_vol_surface_definitions('{catalog}',NULL)::text;", end='ROLLBACK'))) == 0)

    # 4. Atomic publish with required absolute default shock (SealMarketDefinitions, NO ReadTrades).
    def pub_body(request_id, shock_default, version=1, generation=2):
        return {'requestId': request_id, 'id': def_id, 'version': version, 'generation': generation, 'shockDefault': shock_default}

    req_pub1 = str(uuid4())
    pub_payload = pub_body(req_pub1, {'basis': 'absolute', 'amount': '0.0100'})
    check('editor and viewer cannot publish a surface definition',
          as_user_refused('editor', f"PERFORM security.publish_vol_surface_definition('{catalog}',{jlit(pub_payload)})", 'vol_surface_definition_denied', '42501')
          and as_user_refused('viewer', f"PERFORM security.publish_vol_surface_definition('{catalog}',{jlit(pub_payload)})", 'vol_surface_definition_denied', '42501'))
    check('publish without shock default or with invalid/out-of-range/non-half-divisible shock default is refused',
          as_user_refused('approver', f"PERFORM security.publish_vol_surface_definition('{catalog}',{jlit(pub_body(str(uuid4()), None))})", 'vol_surface_shock_default_required', '23514')
          and as_user_refused('approver', f"PERFORM security.publish_vol_surface_definition('{catalog}',{jlit(pub_body(str(uuid4()), {'basis': 'relative', 'amount': '0.5'}))})", 'vol_surface_shock_default_input')
          and as_user_refused('approver', f"PERFORM security.publish_vol_surface_definition('{catalog}',{jlit(pub_body(str(uuid4()), {'basis': 'trading_ticks', 'amount': '0.01'}))})", 'vol_surface_shock_default_input')
          and as_user_refused('approver', f"PERFORM security.publish_vol_surface_definition('{catalog}',{jlit(pub_body(str(uuid4()), {'basis': 'absolute', 'amount': '0'}))})", 'vol_surface_shock_default_input')
          and as_user_refused('approver', f"PERFORM security.publish_vol_surface_definition('{catalog}',{jlit(pub_body(str(uuid4()), {'basis': 'absolute', 'amount': '1'}))})", 'vol_surface_shock_default_input')
          and as_user_refused('approver', f"PERFORM security.publish_vol_surface_definition('{catalog}',{jlit(pub_body(str(uuid4()), {'basis': 'absolute', 'amount': '0.000000000000000001'}))})", 'vol_surface_shock_default_input'))

    # Independent deferred constraint trigger check (even superuser cannot publish without a revision-1 effective_at IS NULL default).
    check('deferred constraint trigger refuses publishing a definition version without a revision-1 default shock',
          query("BEGIN;"
                "INSERT INTO trading.publications SELECT catalog_id,coalesce(max(publication_order),0)+1,pg_current_xact_id() "
                f"FROM trading.publications WHERE catalog_id='{catalog}' GROUP BY catalog_id;"
                f"UPDATE market_data.vol_surface_definition_versions SET state='published',"
                f"publication_order=(SELECT max(publication_order) FROM trading.publications WHERE catalog_id='{catalog}'),"
                f"published_at=clock_timestamp(),publication_xid=pg_current_xact_id() "
                f"WHERE(catalog_id,definition_id,version)=('{catalog}','{def_id}',1);"
                + rejection("SET CONSTRAINTS ALL IMMEDIATE", 'vol_surface_shock_default_required', '23514')
                + "ROLLBACK;") is not None)

    published1 = json.loads(as_user('approver', f"SELECT security.publish_vol_surface_definition('{catalog}',{jlit(pub_payload)})::text;"))
    shock_rev1_id = published1['shockDefault']['id']
    check('approver without ReadTrades atomically publishes v1 with canonicalized first absolute default 0.01',
          published1['state'] == 'published' and published1['version'] == 1
          and published1['shockDefault']['revision'] == 1 and published1['shockDefault']['effectiveAt'] is None
          and published1['shockDefault']['default'] == {'basis': 'absolute', 'amount': '0.01'}, published1)
    check('D238 publish replay returns identical outcome and payload mismatch conflicts',
          json.loads(as_user('approver', f"SELECT security.publish_vol_surface_definition('{catalog}',{jlit(pub_payload)})::text;")) == published1
          and as_user_refused('approver', f"PERFORM security.publish_vol_surface_definition('{catalog}',{jlit(pub_body(req_pub1, {'basis': 'absolute', 'amount': '0.02'}))})", 'vol_surface_definition_conflict'))

    # Published definition immutability & v2 draft creation; cannot switch product on v2.
    check('published version is immutable and saving an edit starts v2 draft without changing product',
          query(f"BEGIN;{rejection('UPDATE market_data.vol_surface_definition_versions SET name=name', None, '55000')}ROLLBACK;") is not None
          and as_user_refused('editor', f"PERFORM security.save_vol_surface_definition('{catalog}',{jlit(save_body(str(uuid4()), product=product_lo, def_id=def_id, version=1, generation=2, expected_state='published'))})", 'vol_surface_definition'))
    v2_draft = json.loads(as_user('editor', f"SELECT security.save_vol_surface_definition('{catalog}',{jlit(save_body(str(uuid4()), name='NYMEX ON v2 draft', def_id=def_id, version=1, generation=2, expected_state='published'))})::text;"))
    check('v2 draft created cleanly; viewer sees published v1 only',
          v2_draft['version'] == 2 and v2_draft['state'] == 'draft'
          and [d['version'] for d in json.loads(as_user('viewer', f"SELECT security.read_vol_surface_definitions('{catalog}',NULL)::text;", end='ROLLBACK'))] == [1])

    # 5. Dated shock-default revisions, D238 replay/conflict, D375 historical knowledge cutoffs.
    ctx_after_publish = capture('approver')
    owner = {'catalogId': catalog, 'definitionId': def_id, 'version': 1}
    check('historical cutoff before publish sees neither definition nor shock default',
          json.loads(as_user('viewer', f"SELECT security.read_vol_surface_definitions('{catalog}','{ctx_before_publish}')::text;", end='ROLLBACK')) == []
          and as_user_refused('viewer', f"PERFORM security.read_vol_surface_shock_defaults('{catalog}','{ctx_before_publish}','{frame_at}'::timestamptz,{jlit([owner])})",
                              'vol_surface_shock_default_source', '42501'))
    read_after_pub = json.loads(as_user('viewer', f"SELECT security.read_vol_surface_shock_defaults('{catalog}','{ctx_after_publish}','{frame_at}'::timestamptz,{jlit([owner])})::text;", end='ROLLBACK'))
    check('viewer reads initial absolute shock default 0.01 after publish',
          read_after_pub[0]['status'] == 'configured' and read_after_pub[0]['headRevision'] == 1
          and read_after_pub[0]['selected']['revision'] == 1 and read_after_pub[0]['selected']['default'] == {'basis': 'absolute', 'amount': '0.01'},
          read_after_pub)

    def rec_cmd(req_id, expected_rev, amount, effective_at, reason='Desk vol bump revision'):
        return {'requestId': req_id, 'owner': owner, 'expectedRevision': expected_rev,
                'default': {'basis': 'absolute', 'amount': amount}, 'effectiveAt': effective_at, 'reason': reason}

    req_rev2 = str(uuid4())
    cmd_rev2 = rec_cmd(req_rev2, 1, '0.02', frame_at, 'Wider vol step')
    check('editor and viewer cannot record a dated shock-default revision',
          as_user_refused('editor', f"PERFORM security.record_vol_surface_shock_default('{catalog}','{ctx_after_publish}','{frame_at}'::timestamptz,{jlit(cmd_rev2)})", 'vol_surface_shock_default_denied', '42501')
          and as_user_refused('viewer', f"PERFORM security.record_vol_surface_shock_default('{catalog}','{ctx_after_publish}','{frame_at}'::timestamptz,{jlit(cmd_rev2)})", 'vol_surface_shock_default_denied', '42501'))
    rev2 = json.loads(as_user('approver', f"SELECT security.record_vol_surface_shock_default('{catalog}','{ctx_after_publish}','{frame_at}'::timestamptz,{jlit(cmd_rev2)})::text;"))
    check('approver without ReadTrades records dated revision 2 (0.02) and D238 replay/conflict/status hold',
          rev2['revision'] == 2 and rev2['changed'] is True and rev2['default'] == {'basis': 'absolute', 'amount': '0.02'}
          and json.loads(as_user('approver', f"SELECT security.record_vol_surface_shock_default('{catalog}','{ctx_after_publish}','{frame_at}'::timestamptz,{jlit(cmd_rev2)})::text;")) == rev2
          and as_user_refused('approver', f"PERFORM security.record_vol_surface_shock_default('{catalog}','{ctx_after_publish}','{frame_at}'::timestamptz,{jlit(rec_cmd(req_rev2, 1, '0.02', frame_at, 'Changed reason'))})", 'vol_surface_shock_default_request_conflict')
          and json.loads(as_user('approver', f"SELECT security.vol_surface_shock_default_status('{catalog}','{req_rev2}')::text;", end='ROLLBACK'))['state'] == 'recorded', rev2)

    same_fact = json.loads(as_user('approver', f"SELECT security.record_vol_surface_shock_default('{catalog}','{ctx_after_publish}','{frame_at}'::timestamptz,{jlit(rec_cmd(str(uuid4()), 2, '0.02', frame_at, 'Duplicate fact'))})::text;"))
    rev3 = json.loads(as_user('approver', f"SELECT security.record_vol_surface_shock_default('{catalog}','{ctx_after_publish}','{frame_at}'::timestamptz,{jlit(rec_cmd(str(uuid4()), 2, '0.01', frame_at, 'Revert'))})::text;"))
    rev4 = json.loads(as_user('approver', f"SELECT security.record_vol_surface_shock_default('{catalog}','{ctx_after_publish}','{frame_at}'::timestamptz,{jlit(rec_cmd(str(uuid4()), 3, '0.02', frame_at, 'Restate 0.02'))})::text;"))
    shock_rev4_id = rev4['id']
    earlier_at = (at_dt - timedelta(hours=1)).isoformat().replace('+00:00', 'Z')
    check('same-fact no-op, restating superseded default, stale expectedRevision, and non-monotonic effectiveAt behave per D238/D502',
          same_fact['changed'] is False and same_fact['id'] == rev2['id']
          and (rev3['revision'], rev3['changed'], rev4['revision'], rev4['changed']) == (3, True, 4, True)
          and as_user_refused('approver', f"PERFORM security.record_vol_surface_shock_default('{catalog}','{ctx_after_publish}','{frame_at}'::timestamptz,{jlit(rec_cmd(str(uuid4()), 2, '0.03', frame_at))})", 'vol_surface_shock_default_stale')
          and as_user_refused('approver', f"PERFORM security.record_vol_surface_shock_default('{catalog}','{ctx_after_publish}','{frame_at}'::timestamptz,{jlit(rec_cmd(str(uuid4()), 4, '0.03', earlier_at))})", 'vol_surface_shock_default_time')
          and as_user_refused('approver', f"PERFORM security.record_vol_surface_shock_default('{catalog}','{ctx_after_publish}','{frame_at}'::timestamptz,{jlit(rec_cmd(str(uuid4()), 4, '0.03', None))})", 'vol_surface_shock_default_time'))

    ctx_after_rev4 = capture('approver')
    at_earlier_ctx = json.loads(as_user('viewer', f"SELECT security.read_vol_surface_shock_defaults('{catalog}','{ctx_after_publish}','{frame_at}'::timestamptz,{jlit([owner])})::text;", end='ROLLBACK'))[0]
    at_later_ctx = json.loads(as_user('viewer', f"SELECT security.read_vol_surface_shock_defaults('{catalog}','{ctx_after_rev4}','{frame_at}'::timestamptz,{jlit([owner])})::text;", end='ROLLBACK'))[0]
    before_eff_ctx = json.loads(as_user('viewer', f"SELECT security.read_vol_surface_shock_defaults('{catalog}','{ctx_after_rev4}','{earlier_at}'::timestamptz,{jlit([owner])})::text;", end='ROLLBACK'))[0]
    hist_p1 = json.loads(as_user('viewer', f"SELECT security.vol_surface_shock_default_history('{catalog}','{ctx_after_rev4}','{frame_at}'::timestamptz,{jlit(owner)},0,1)::text;", end='ROLLBACK'))
    hist_p2 = json.loads(as_user('viewer', f"SELECT security.vol_surface_shock_default_history('{catalog}','{ctx_after_rev4}','{frame_at}'::timestamptz,{jlit(owner)},1,5)::text;", end='ROLLBACK'))
    check('D375 knowledge cutoff, business effective_at selection, and paged history work cleanly',
          at_earlier_ctx['selected']['revision'] == 1 and at_earlier_ctx['selected']['default']['amount'] == '0.01'
          and at_later_ctx['selected']['revision'] == 4 and at_later_ctx['selected']['default']['amount'] == '0.02'
          and before_eff_ctx['selected']['revision'] == 1 and before_eff_ctx['selected']['default']['amount'] == '0.01'
          and [r['revision'] for r in hist_p1['revisions']] == [4] and hist_p1['hasMore'] is True
          and [r['revision'] for r in hist_p2['revisions']] == [3, 2, 1] and hist_p2['hasMore'] is False)

    # 6. Fit submission pinning, worker attempt fencing, and refit after dated default shock revision.
    def fit_frame(ctx, frame_id=None):
        return {'contextId': ctx, 'id': frame_id or str(uuid4()), 'at': frame_at, 'observationIds': pins, 'curveContracts': {},
                'frozenObservationIds': [], 'businessDate': day, 'sourceInputs': None, 'resolvesLatestCorrection': False,
                'source': {'definitionRevisionId': manifest['revisionId'], 'referenceCatalogId': ref_catalog, 'referenceRevisionId': ref_revision}}

    def fit_request(def_ver, shock_id, shock_rev, amount, bump=None):
        return {
            'businessDate': day, 'convention': 'vol_surface_fit_v1', 'engineVersion': 'synthetic_def_engine_v1',
            'futuresConvention': manifest['futuresConvention'], 'model': MODEL, 'product': product_on,
            'sensitivities': {'policy': 'synthetic_selection', 'volatilityBump': bump or amount},
            'solverPolicy': CRR,
            'surfaceDefinition': {'id': def_id, 'version': def_ver},
            'shockDefault': {'id': shock_id, 'revision': shock_rev, 'basis': 'absolute', 'amount': amount},
        }

    def scope(ctx):
        return f"SELECT security.use_market_context('{catalog}','{ctx}');SELECT security.use_trading_context('{catalog}','{frame_at}');"

    bad_missing = {k: v for k, v in fit_request(1, shock_rev1_id, 1, '0.01').items() if k not in ('surfaceDefinition', 'shockDefault')}
    check('fit submission refuses missing definition, draft definition, bump mismatch, and future/stale shock default',
          as_user_refused('trader', f"PERFORM risk.submit_vol_surface_fit('{catalog}','{uuid4()}','{ctx_after_rev4}','{manifest['revisionId']}','{frame_at}',{jlit(bad_missing)},{jlit(fit_frame(ctx_after_rev4))})", 'risk_job_input', prefix=scope(ctx_after_rev4))
          and as_user_refused('trader', f"PERFORM risk.submit_vol_surface_fit('{catalog}','{uuid4()}','{ctx_after_rev4}','{manifest['revisionId']}','{frame_at}',{jlit(fit_request(2, shock_rev1_id, 1, '0.01'))},{jlit(fit_frame(ctx_after_rev4))})", 'risk_job_denied', '42501', prefix=scope(ctx_after_rev4))
          and as_user_refused('trader', f"PERFORM risk.submit_vol_surface_fit('{catalog}','{uuid4()}','{ctx_after_rev4}','{manifest['revisionId']}','{frame_at}',{jlit(fit_request(1, shock_rev4_id, 4, '0.02', bump='0.01'))},{jlit(fit_frame(ctx_after_rev4))})", 'vol_surface_shock_default_mismatch', prefix=scope(ctx_after_rev4))
          and as_user_refused('trader', f"PERFORM risk.submit_vol_surface_fit('{catalog}','{uuid4()}','{ctx_after_rev4}','{manifest['revisionId']}','{frame_at}',{jlit(fit_request(1, shock_rev1_id, 1, '0.01'))},{jlit(fit_frame(ctx_after_rev4))})", 'vol_surface_shock_default_stale', prefix=scope(ctx_after_rev4)))

    # Submit a valid fit pinned to shock rev 4 (0.02) at current knowledge.
    # Also test a second definition version or first fit with rev 1? Since rev 4 is now active at frame_at,
    # publish a fresh second definition for nymex_lo OR test rev 1 at earlier_at vs rev 4 at frame_at!
    # Wait: even cleaner — publish a second definition for nymex_on ('nymex_on_alt') at 0.01, fit it, record 0.02, refit it!
    alt_save = json.loads(as_user('editor', f"SELECT security.save_vol_surface_definition('{catalog}',{jlit(save_body(str(uuid4()), code='nymex_on_alt', name='NYMEX ON Alt'))})::text;"))
    alt_id = alt_save['id']
    alt_pub = json.loads(as_user('approver', f"SELECT security.publish_vol_surface_definition('{catalog}',{jlit({'requestId': str(uuid4()), 'id': alt_id, 'version': 1, 'generation': 1, 'shockDefault': {'basis': 'absolute', 'amount': '0.01'}})})::text;"))
    alt_shock1 = alt_pub['shockDefault']['id']
    ctx_fit1 = capture('trader')

    def alt_request(shock_id, shock_rev, amount):
        return {
            'businessDate': day, 'convention': 'vol_surface_fit_v1', 'engineVersion': 'synthetic_def_engine_v1',
            'futuresConvention': manifest['futuresConvention'], 'model': MODEL, 'product': product_on,
            'sensitivities': {'policy': 'synthetic_selection', 'volatilityBump': amount},
            'solverPolicy': CRR,
            'surfaceDefinition': {'id': alt_id, 'version': 1},
            'shockDefault': {'id': shock_id, 'revision': shock_rev, 'basis': 'absolute', 'amount': amount},
        }

    job1 = json.loads(as_user('trader', scope(ctx_fit1) +
        f"SELECT risk.submit_vol_surface_fit('{catalog}','{uuid4()}','{ctx_fit1}','{manifest['revisionId']}','{frame_at}',{jlit(alt_request(alt_shock1, 1, '0.01'))},{jlit(fit_frame(ctx_fit1))})::text;"))

    def worker(sql):
        return query('SET SESSION AUTHORIZATION synthetic_def_worker;' + sql)

    held1 = json.loads(worker("SELECT risk.claim(30,'synthetic_def_engine_v1')::text;"))
    assert held1['jobId'] == job1['jobId']

    # Worker direct access to security.* functions is denied; attempt-fenced reader checks lease + actor authority.
    worker_read_defs = f"PERFORM security.read_vol_surface_definitions('{catalog}',NULL)"
    worker_read_shocks = f"PERFORM security.read_vol_surface_shock_defaults('{catalog}','{ctx_fit1}','{frame_at}'::timestamptz,{jlit([owner])})"
    worker_fenced_bad = f"PERFORM risk.read_vol_surface_fit_definition('{held1['jobId']}','{uuid4()}')"
    worker_fenced_ok = f"PERFORM risk.read_vol_surface_fit_definition('{held1['jobId']}','{held1['leaseToken']}')"
    check('risk worker cannot call runtime definition/shock-default readers directly',
          query(f"SET SESSION AUTHORIZATION synthetic_def_worker;BEGIN;{rejection(worker_read_defs, None, '42501')}"
                f"{rejection(worker_read_shocks, None, '42501')}ROLLBACK;") is not None)
    check('risk.read_vol_surface_fit_definition refuses wrong lease token',
          query(f"SET SESSION AUTHORIZATION synthetic_def_worker;BEGIN;"
                f"{rejection(worker_fenced_bad, 'risk_job_fence', '42501')}ROLLBACK;") is not None)
    fenced = json.loads(worker(f"SELECT risk.read_vol_surface_fit_definition('{held1['jobId']}','{held1['leaseToken']}')::text;"))
    check('risk.read_vol_surface_fit_definition returns pinned definition and shock default under valid lease',
          fenced['definition']['id'] == alt_id and fenced['definition']['version'] == 1 and fenced['definition']['code'] == 'nymex_on_alt'
          and fenced['shockDefault']['revisionId'] == alt_shock1 and fenced['shockDefault']['amount'] == '0.01', fenced)
    check('risk.read_vol_surface_fit_definition refuses expired lease and revoked actor PublishMarketData',
          query(f"BEGIN;SET LOCAL session_replication_role=replica;UPDATE risk.jobs SET lease_expires_at=clock_timestamp()-interval '1 second' WHERE id='{held1['jobId']}';"
                f"SET LOCAL session_replication_role=origin;SET LOCAL SESSION AUTHORIZATION synthetic_def_worker;"
                f"{rejection(worker_fenced_ok, 'risk_job_fence', '42501')}ROLLBACK;") is not None
          and query(f"BEGIN;UPDATE security.role_grants SET revoked=true WHERE id='{fit_grant}';"
                    f"SET LOCAL SESSION AUTHORIZATION synthetic_def_worker;"
                    f"{rejection(worker_fenced_ok, 'risk_job_authority_changed', '42501')}ROLLBACK;") is not None)

    measures = {'series': 2, 'solves': 2, 'elapsedMs': 5, 'analyticsTreePrices': 4, 'analyticsMs': 3}
    surf1 = {'synthetic': 'fit_0.01', 'sensitivities': {'policy': 'synthetic_selection', 'volatilityBump': '0.01'}, 'expiries': [], 'series': []}
    worker(f"SELECT risk.finish_vol_surface_fit('{held1['jobId']}','{held1['leaseToken']}',{legacy_pins_sql},{jlit(surf1)},'{digest(surf1)}',{jlit(measures)});")
    ctx_after_fit1 = capture('trader')

    # Record rev 2 (0.02) on nymex_on_alt without minting a new definition version, then refit!
    alt_owner = {'catalogId': catalog, 'definitionId': alt_id, 'version': 1}
    alt_rev2 = json.loads(as_user('approver',
        f"SELECT security.record_vol_surface_shock_default('{catalog}','{ctx_after_fit1}','{frame_at}'::timestamptz,"
        f"{jlit({'requestId': str(uuid4()), 'owner': alt_owner, 'expectedRevision': 1, 'default': {'basis': 'absolute', 'amount': '0.02'}, 'effectiveAt': frame_at, 'reason': 'Double vol bump'})})::text;"))
    alt_shock2 = alt_rev2['id']
    ctx_fit2 = capture('trader')
    job2 = json.loads(as_user('trader', scope(ctx_fit2) +
        f"SELECT risk.submit_vol_surface_fit('{catalog}','{uuid4()}','{ctx_fit2}','{manifest['revisionId']}','{frame_at}',{jlit(alt_request(alt_shock2, 2, '0.02'))},{jlit(fit_frame(ctx_fit2))})::text;"))
    held2 = json.loads(worker("SELECT risk.claim(30,'synthetic_def_engine_v1')::text;"))
    assert held2['jobId'] == job2['jobId']
    surf2 = {'synthetic': 'fit_0.02', 'sensitivities': {'policy': 'synthetic_selection', 'volatilityBump': '0.02'}, 'expiries': [], 'series': []}
    worker(f"SELECT risk.finish_vol_surface_fit('{held2['jobId']}','{held2['leaseToken']}',{legacy_pins_sql},{jlit(surf2)},'{digest(surf2)}',{jlit(measures)});")
    ctx_after_fit2 = capture('trader')

    read_fit1 = json.loads(as_user('trader', scope(ctx_after_fit1) +
        f"SELECT security.read_vol_surface('{catalog}','{manifest['revisionId']}',{jlit(product_on)},'{day}','{MODEL}',NULL,'{frame_at}'::timestamptz,{legacy_pins_sql},'{alt_id}',1)::text;", end='ROLLBACK'))
    read_fit2 = json.loads(as_user('trader', scope(ctx_after_fit2) +
        f"SELECT security.read_vol_surface('{catalog}','{manifest['revisionId']}',{jlit(product_on)},'{day}','{MODEL}',NULL,'{frame_at}'::timestamptz,{legacy_pins_sql},'{alt_id}',1)::text;", end='ROLLBACK'))
    lib = json.loads(as_user('trader', scope(ctx_after_fit2) +
        f"SELECT security.vol_surface_library('{catalog}','{manifest['revisionId']}','{ref_catalog}','{ref_revision}','nymex_on','{MODEL}',NULL,'{frame_at}'::timestamptz,{legacy_pins_sql},0,20)::text;", end='ROLLBACK'))
    check('refit after shock-default revision records a distinct surface revision; historical cutoffs see each revision and library shows both legacy and defined surfaces',
          read_fit1['revision'] != read_fit2['revision']
          and read_fit1['legacy'] is False and read_fit2['legacy'] is False
          and read_fit1['surfaceDefinition']['id'] == alt_id and read_fit1['shockDefault']['amount'] == '0.01'
          and read_fit2['surfaceDefinition']['id'] == alt_id and read_fit2['shockDefault']['amount'] == '0.02'
          and any(s['legacy'] is True and s['revision'] == legacy_rev for s in lib['surfaces'])
          and any(s['legacy'] is False and s['revision'] == read_fit2['revision'] and s['shockDefault']['amount'] == '0.02' for s in lib['surfaces']),
          (read_fit1, read_fit2, lib))
    check('reading with a draft or unknown surface definition is refused with vol_surface_definition_source',
          as_user_refused('trader',
              f"PERFORM security.read_vol_surface('{catalog}','{manifest['revisionId']}',{jlit(product_on)},'{day}','{MODEL}',NULL,'{frame_at}'::timestamptz,{legacy_pins_sql},'{def_id}',2)",
              'vol_surface_definition_source', prefix=scope(ctx_after_fit2)))

    # Finding #1: omitting surfaceDefinition when multiple distinct definitions exist (legacy + nymex_on_alt) refuses rather than choosing arbitrarily.
    check('reading without surfaceDefinition refuses with vol_surface_definition_ambiguous when both legacy and defined surfaces exist',
          as_user_refused('trader',
              f"PERFORM security.read_vol_surface('{catalog}','{manifest['revisionId']}',{jlit(product_on)},'{day}','{MODEL}',NULL,'{frame_at}'::timestamptz,{legacy_pins_sql},NULL,NULL)",
              'vol_surface_definition_ambiguous', prefix=scope(ctx_after_fit2)))

    # Finding #2: D238 replay of submit_vol_surface_fit survives a subsequent shock-default revision; conflict still refuses; fresh stale fails.
    replay_op, replay_frame_id = str(uuid4()), str(uuid4())
    req_002 = alt_request(alt_shock2, 2, '0.02')
    job_r = json.loads(as_user('trader', scope(ctx_after_fit2) +
        f"SELECT risk.submit_vol_surface_fit('{catalog}','{replay_op}','{ctx_after_fit2}','{manifest['revisionId']}','{frame_at}',{jlit(req_002)},{jlit(fit_frame(ctx_after_fit2, replay_frame_id))})::text;"))
    alt_rev3 = json.loads(as_user('approver',
        f"SELECT security.record_vol_surface_shock_default('{catalog}','{ctx_after_fit2}','{frame_at}'::timestamptz,"
        f"{jlit({'requestId': str(uuid4()), 'owner': alt_owner, 'expectedRevision': 2, 'default': {'basis': 'absolute', 'amount': '0.03'}, 'effectiveAt': frame_at, 'reason': 'Triple vol bump'})})::text;"))
    ctx_after_rev3 = capture('trader')
    replay_lookup = json.loads(as_user('trader', scope(ctx_after_rev3) +
        f"SELECT risk.vol_surface_fit_replay('{catalog}','{replay_op}')::text;", end='ROLLBACK'))
    job_r_replay = json.loads(as_user('trader', scope(ctx_after_rev3) +
        f"SELECT risk.submit_vol_surface_fit('{catalog}','{replay_op}','{ctx_after_rev3}','{manifest['revisionId']}','{frame_at}',{jlit(req_002)},{jlit(fit_frame(ctx_after_rev3, replay_frame_id))})::text;"))
    req_003 = alt_request(alt_rev3['id'], 3, '0.03')
    check('D238 fit retry survives a later shock-default revision while mismatched payload conflicts and fresh stale refuses',
          replay_lookup['summary']['jobId'] == job_r['jobId']
          and replay_lookup['request']['shockDefault']['amount'] == '0.02'
          and job_r_replay['jobId'] == job_r['jobId']
          and as_user_refused('trader',
              f"PERFORM risk.submit_vol_surface_fit('{catalog}','{replay_op}','{ctx_after_rev3}','{manifest['revisionId']}','{frame_at}',{jlit(req_003)},{jlit(fit_frame(ctx_after_rev3, replay_frame_id))})",
              'risk_job_conflict', prefix=scope(ctx_after_rev3))
          and as_user_refused('trader',
              f"PERFORM risk.submit_vol_surface_fit('{catalog}','{uuid4()}','{ctx_after_rev3}','{manifest['revisionId']}','{frame_at}',{jlit(req_002)},{jlit(fit_frame(ctx_after_rev3))})",
              'vol_surface_shock_default_stale', prefix=scope(ctx_after_rev3)),
          (replay_lookup, job_r_replay))

    # Finding #3: unconditional volatilityBump check on admission and worker finish (missing or mismatched bump is refused).
    req_no_bump = {**req_003, 'sensitivities': {'policy': 'synthetic_selection'}}
    check('submit_vol_surface_fit refuses missing volatilityBump unconditionally',
          as_user_refused('trader',
              f"PERFORM risk.submit_vol_surface_fit('{catalog}','{uuid4()}','{ctx_after_rev3}','{manifest['revisionId']}','{frame_at}',{jlit(req_no_bump)},{jlit(fit_frame(ctx_after_rev3))})",
              'vol_surface_shock_default_mismatch', prefix=scope(ctx_after_rev3)))
    held_r = json.loads(worker("SELECT risk.claim(30,'synthetic_def_engine_v1')::text;"))
    assert held_r['jobId'] == job_r['jobId']
    bad_surf_mismatch = {'synthetic': 'mismatch', 'sensitivities': {'policy': 'synthetic_selection', 'volatilityBump': '0.01'}, 'expiries': [], 'series': []}
    bad_surf_nobump = {'synthetic': 'nobump', 'sensitivities': {'policy': 'synthetic_selection'}, 'expiries': [], 'series': []}
    finish_mismatch_sql = f"PERFORM risk.finish_vol_surface_fit('{held_r['jobId']}','{held_r['leaseToken']}',{legacy_pins_sql},{jlit(bad_surf_mismatch)},'{digest(bad_surf_mismatch)}',{jlit(measures)})"
    finish_nobump_sql = f"PERFORM risk.finish_vol_surface_fit('{held_r['jobId']}','{held_r['leaseToken']}',{legacy_pins_sql},{jlit(bad_surf_nobump)},'{digest(bad_surf_nobump)}',{jlit(measures)})"
    check('finish_vol_surface_fit refuses surface whose volatilityBump omits or contradicts the pinned shock default',
          query(f"SET SESSION AUTHORIZATION synthetic_def_worker;BEGIN;"
                f"{rejection(finish_mismatch_sql, 'vol_surface_input')}"
                f"{rejection(finish_nobump_sql, 'vol_surface_input')}"
                f"ROLLBACK;") is not None)
    # Also verify risk.vol_surface_fit_job refuses ambiguity when two definitions have jobs at the same location.
    job_def1 = json.loads(as_user('trader', scope(ctx_after_rev3) +
        f"SELECT risk.submit_vol_surface_fit('{catalog}','{uuid4()}','{ctx_after_rev3}','{manifest['revisionId']}','{frame_at}',"
        f"{jlit(fit_request(1, shock_rev4_id, 4, '0.02'))},"
        f"{jlit(fit_frame(ctx_after_rev3))})::text;"))
    check('risk.vol_surface_fit_job refuses with vol_surface_definition_ambiguous when multiple definitions have jobs and surfaceDefinition is omitted',
          job_def1['jobId'] is not None and as_user_refused('trader',
              f"PERFORM risk.vol_surface_fit_job('{catalog}','{manifest['revisionId']}',{jlit(product_on)},'{day}','{MODEL}',NULL,'{frame_at}'::timestamptz,{legacy_pins_sql},NULL,NULL)",
              'vol_surface_definition_ambiguous', prefix=scope(ctx_after_rev3)))

finally:
    if startup_attempted:
        assert (owned / '.check-owned').read_text() == marker
        assert data.resolve() == owned / 'data' and not data.is_symlink()
        subprocess.run([str(PG / 'pg_ctl'), '-D', str(data), '-m', 'immediate', '-w', '-t', '15', 'stop'], capture_output=True, env=env, cwd=SOURCE, timeout=20)
        status = subprocess.run([str(PG / 'pg_ctl'), '-D', str(data), 'status'], capture_output=True, env=env, cwd=SOURCE, timeout=5)
        if status.returncode != 3:
            raise RuntimeError('Owned PostgreSQL stop is uncertain; retain its directory: ' + str(owned))
    shutil.rmtree(owned)

print('PASS native volatility surface definitions, dated defaults, worker fencing and populated upgrade checks; owned cluster removed.', flush=True)
