#!/usr/bin/env python3
"""Native PostgreSQL 19 qualification for D508 Increment 2 (D510): certified per-product volatility surface bindings,
bound surface freshness checks, retained portfolio risk job surface pinning, and attempt-fenced worker reads."""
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
MIGRATION = '0460_vol_surface_bindings.sql'

parser = argparse.ArgumentParser(description='Qualify volatility surface bindings, freshness reads, risk job pinning and worker fencing.')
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
owned = Path(tempfile.mkdtemp(prefix='openetrm-vol-bind-', dir='/tmp')).resolve()
data = owned / 'data'
marker = str(uuid4())
(owned / '.check-owned').write_text(marker)
port = '55460'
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
    assert any(p.name == MIGRATION for p in migrations), f'Missing migration {MIGRATION}'
    query((SOURCE / 'db/bootstrap.sql').read_text() + '\n' + '\n'.join(p.read_text() for p in migrations))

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
    rev_id = manifest['revisionId']
    frame_at = next(f['at'] for f in manifest['frames'] if f['at'].startswith('2026-10-16'))
    at_dt = datetime.fromisoformat(frame_at.replace('Z', '+00:00'))
    day = frame_at[:10]
    product_on = {'referenceCatalogId': ref_catalog, 'referenceRevisionId': ref_revision, 'code': 'nymex_on'}
    product_lo = {'referenceCatalogId': ref_catalog, 'referenceRevisionId': ref_revision, 'code': 'nymex_lo'}
    obs_rows = [row.split('|') for row in query(
        f"SELECT id||'|'||series_id||'|'||source_code||'|'||source_event_id||'|'||role "
        f"FROM market_data.observations WHERE(catalog_id,definition_revision_id,observed_at)=('{catalog}','{rev_id}','{frame_at}') "
        f"ORDER BY id LIMIT 3;").splitlines()]
    pins = [obs_rows[0][0], obs_rows[1][0]]
    other_pin = obs_rows[2][0]
    pins_sql = 'ARRAY[' + ','.join(literal(p) for p in pins) + ']::uuid[]'
    book_id = query(f"SELECT id FROM trading.books WHERE catalog_id='{catalog}' ORDER BY id LIMIT 1;")
    trader_id = query(f"SELECT principal_id FROM security.identity_bindings WHERE issuer='{issuer}' AND subject='trader';")

    # Provision risk worker + grant trader PublishMarketData (for fitting) before testing.
    worker_login = 'preview_risk_worker'
    provision_worker(query, manifest, worker_login)
    fitter_role, fitter_grant = str(uuid4()), str(uuid4())
    query(f"INSERT INTO security.roles VALUES('{fitter_role}','synthetic_vol_bind_fitter','Synthetic fitter');"
          f"INSERT INTO security.role_permissions VALUES('{fitter_role}','PublishMarketData');"
          f"INSERT INTO security.role_grants VALUES('{fitter_grant}','{trader_id}','{fitter_role}','{tenant}','{workspace}',clock_timestamp(),'9999-12-31',false);")

    def as_user(subject, sql, end='COMMIT'):
        token = query(f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
                      f"'{issuer}','{subject}','human_interactive','{tenant}','{workspace}',NULL,'preview_runtime',60);")
        return query(f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{token}');{sql}{end};")

    def capture(subject='approver', effective_day=day):
        return as_user(subject, f"SELECT security.resolve_operation_context('{catalog}','{effective_day}',NULL);")

    def publish_def(product, code, name, amount='0.01'):
        saved = json.loads(as_user('editor', f"SELECT security.save_vol_surface_definition('{catalog}',{jlit({'requestId': str(uuid4()), 'definition': {'code': code, 'name': name, 'product': product, 'model': MODEL, 'solverPolicy': CRR}, 'id': None, 'version': None, 'generation': None, 'expectedState': None})})::text;"))
        pub = json.loads(as_user('approver', f"SELECT security.publish_vol_surface_definition('{catalog}',{jlit({'requestId': str(uuid4()), 'id': saved['id'], 'version': saved['version'], 'generation': saved['generation'], 'shockDefault': {'basis': 'absolute', 'amount': amount}})})::text;"))
        return pub

    # 1. Zero fabricated bindings and zero new xid8 columns.
    check('migration 0460 fabricates zero synthetic bindings and adds zero xid8 columns',
          query("SELECT (SELECT count(*) FROM market_data.vol_surface_bindings)::text||(SELECT count(*) FROM risk.job_vol_surfaces)::text;") == '00'
          and query("SELECT count(*) FROM pg_attribute a JOIN pg_class c ON c.oid=a.attrelid JOIN pg_namespace n ON n.oid=c.relnamespace "
                    "WHERE a.atttypid='xid8'::regtype AND a.attnum>0 AND NOT a.attisdropped "
                    "AND (n.nspname||'.'||c.relname) IN('market_data.vol_surface_bindings','market_data.vol_surface_binding_commands','risk.job_vol_surfaces');") == '0')

    risk_id = query(f"SELECT principal_id FROM security.identity_bindings WHERE issuer='{issuer}' AND subject='risk';")

    def bound(ctx):
        return f"SELECT security.use_market_context('{catalog}','{ctx}');SELECT security.use_trading_context('{catalog}','{frame_at}');"

    # Publish two definitions on nymex_on, one on nymex_lo, and save one unpublished draft on nymex_on.
    def_on_1 = publish_def(product_on, 'on_bind_primary', 'NYMEX ON Primary Surface')
    def_on_2 = publish_def(product_on, 'on_bind_alt', 'NYMEX ON Alternate Surface', '0.02')
    def_lo_1 = publish_def(product_lo, 'lo_bind_primary', 'NYMEX LO Primary Surface')
    draft_on = json.loads(as_user('editor', f"SELECT security.save_vol_surface_definition('{catalog}',{jlit({'requestId': str(uuid4()), 'definition': {'code': 'on_bind_draft', 'name': 'NYMEX ON Draft', 'product': product_on, 'model': MODEL, 'solverPolicy': CRR}, 'id': None, 'version': None, 'generation': None, 'expectedState': None})})::text;"))

    # 2. Governance without ReadTrades: viewer reads unbound state; editor denied write; approver writes.
    ctx0 = capture('viewer')
    unbound = json.loads(as_user('viewer', f"SELECT security.read_vol_surface_bindings('{catalog}','{ctx0}','{frame_at}'::timestamptz,{jlit([product_on])})::text;"))
    check('viewer without ReadTrades reads unbound product state cleanly',
          len(unbound) == 1 and unbound[0]['status'] == 'unbound' and unbound[0]['selected'] is None and unbound[0]['headRevision'] == 0, unbound)

    check('editor without SealMarketDefinitions cannot record a product binding',
          as_user('editor',
                  f"SELECT security.resolve_operation_context('{catalog}','{day}',NULL);"
                  + rejection(f"PERFORM security.record_vol_surface_binding('{catalog}','{ctx0}','{frame_at}'::timestamptz,"
                              f"{jlit({'requestId': str(uuid4()), 'product': product_on, 'expectedRevision': 0, 'definition': {'id': def_on_1['id'], 'version': 1}, 'effectiveAt': None, 'reason': 'Unauthorized'})})",
                              'vol_surface_binding_denied', '42501'),
                  end='ROLLBACK') is not None)

    ctx_bind1 = capture('approver')
    # Cross-product and draft definition bindings refused.
    check('cross-product and draft-definition bindings are structurally refused',
          as_user('approver',
                  rejection(f"PERFORM security.record_vol_surface_binding('{catalog}','{ctx_bind1}','{frame_at}'::timestamptz,"
                            f"{jlit({'requestId': str(uuid4()), 'product': product_on, 'expectedRevision': 0, 'definition': {'id': def_lo_1['id'], 'version': 1}, 'effectiveAt': None, 'reason': 'Cross product'})})",
                            'vol_surface_binding_source', '42501')
                  + rejection(f"PERFORM security.record_vol_surface_binding('{catalog}','{ctx_bind1}','{frame_at}'::timestamptz,"
                              f"{jlit({'requestId': str(uuid4()), 'product': product_on, 'expectedRevision': 0, 'definition': {'id': draft_on['id'], 'version': 1}, 'effectiveAt': None, 'reason': 'Draft target'})})",
                              'vol_surface_binding_source', '42501'),
                  end='ROLLBACK') is not None)

    # Record binding rev 1 (null effectiveAt = from start).
    req_b1 = str(uuid4())
    cmd_b1 = {'requestId': req_b1, 'product': product_on, 'expectedRevision': 0,
              'definition': {'id': def_on_1['id'], 'version': 1}, 'effectiveAt': None, 'reason': 'Initial ON binding'}
    b1 = json.loads(as_user('approver', f"SELECT security.record_vol_surface_binding('{catalog}','{ctx_bind1}','{frame_at}'::timestamptz,{jlit(cmd_b1)})::text;"))
    check('approver without ReadTrades records revision 1 binding',
          b1['revision'] == 1 and b1['changed'] is True and b1['definition']['id'] == def_on_1['id'] and b1['definition']['version'] == 1, b1)

    # 3. D238 replay, conflict, status, same-fact no-op, stale expectedRevision.
    b1_replay = json.loads(as_user('approver', f"SELECT security.record_vol_surface_binding('{catalog}','{ctx_bind1}','{frame_at}'::timestamptz,{jlit(cmd_b1)})::text;"))
    b1_upper = json.loads(as_user('approver', f"SELECT security.record_vol_surface_binding('{catalog}','{ctx_bind1}','{frame_at}'::timestamptz,"
                                              f"{jlit({**cmd_b1, 'requestId': req_b1.upper()})})::text;"))
    check('D238 exact binding replay returns first outcome without duplicating row (including uppercase UUID)',
          b1_replay == b1 and b1_upper == b1 and query(f"SELECT count(*) FROM market_data.vol_surface_bindings WHERE catalog_id='{catalog}';") == '1', (b1_replay, b1_upper))

    b1_status = json.loads(as_user('approver', f"SELECT security.vol_surface_binding_status('{catalog}','{req_b1}')::text;"))
    b_unknown = json.loads(as_user('approver', f"SELECT security.vol_surface_binding_status('{catalog}','{uuid4()}')::text;"))
    check('binding status reports recorded and not_recorded cleanly',
          b1_status['state'] == 'recorded' and b1_status['outcome'] == b1 and b_unknown['state'] == 'not_recorded', (b1_status, b_unknown))

    check('D238 conflicting payload for same requestId raises vol_surface_binding_request_conflict',
          as_user('approver', rejection(
              f"PERFORM security.record_vol_surface_binding('{catalog}','{ctx_bind1}','{frame_at}'::timestamptz,"
              f"{jlit({**cmd_b1, 'reason': 'Different reason'})})", 'vol_surface_binding_request_conflict'), end='ROLLBACK') is not None)

    ctx_after_b1 = capture('approver')
    b1_noop = json.loads(as_user('approver', f"SELECT security.record_vol_surface_binding('{catalog}','{ctx_after_b1}','{frame_at}'::timestamptz,"
                                             f"{jlit({**cmd_b1, 'requestId': str(uuid4()), 'expectedRevision': 1})})::text;"))
    b1_concurrent_noop = json.loads(as_user('approver', f"SELECT security.record_vol_surface_binding('{catalog}','{ctx_after_b1}','{frame_at}'::timestamptz,"
                                                        f"{jlit({**cmd_b1, 'requestId': str(uuid4()), 'expectedRevision': 0})})::text;"))
    check('identical binding target with new requestId is a no-op even with stale expectedRevision (D238)',
          b1_noop['changed'] is False and b1_noop['id'] == b1['id'] and b1_noop['revision'] == 1
          and b1_concurrent_noop['changed'] is False and b1_concurrent_noop['id'] == b1['id']
          and query(f"SELECT count(*) FROM market_data.vol_surface_bindings WHERE catalog_id='{catalog}';") == '1', (b1_noop, b1_concurrent_noop))

    check('stale expectedRevision for a different target raises vol_surface_binding_stale',
          as_user('approver', rejection(
              f"PERFORM security.record_vol_surface_binding('{catalog}','{ctx_after_b1}','{frame_at}'::timestamptz,"
              f"{jlit({**cmd_b1, 'requestId': str(uuid4()), 'expectedRevision': 0, 'definition': {'id': def_on_2['id'], 'version': 1}})})",
              'vol_surface_binding_stale'), end='ROLLBACK') is not None)

    check('C1: NULL writing flag and bound historical context writes/status are refused 42501',
          as_user('approver',
                  rejection(f"PERFORM security.vol_surface_binding_authority('{catalog}',NULL)", 'vol_surface_binding_denied', '42501')
                  + f"SELECT security.use_market_context('{catalog}','{ctx_after_b1}');"
                  + rejection(f"PERFORM security.vol_surface_binding_authority('{catalog}',true)", 'vol_surface_binding_denied', '42501')
                  + rejection(f"PERFORM security.vol_surface_binding_status('{catalog}','{req_b1}')", 'vol_surface_binding_denied', '42501')
                  + rejection(f"PERFORM security.record_vol_surface_binding('{catalog}','{ctx_after_b1}','{frame_at}'::timestamptz,{jlit({**cmd_b1, 'requestId': str(uuid4())})})",
                              'vol_surface_binding_denied', '42501'),
                  end='ROLLBACK') is not None)

    # Capture cutoff K1 BEFORE recording binding rev 2.
    k1 = capture('viewer')
    t_earlier = (at_dt - timedelta(hours=1)).isoformat().replace('+00:00', 'Z')
    t_rev2 = frame_at
    cmd_b2 = {'requestId': str(uuid4()), 'product': product_on, 'expectedRevision': 1,
              'definition': {'id': def_on_2['id'], 'version': 1}, 'effectiveAt': t_rev2, 'reason': 'Switch ON to alt surface'}
    b2 = json.loads(as_user('approver', f"SELECT security.record_vol_surface_binding('{catalog}','{ctx_after_b1}','{frame_at}'::timestamptz,{jlit(cmd_b2)})::text;"))
    k2 = capture('viewer')

    # 4. D375 knowledge cutoffs, effective_at monotonicity, paged history and immutability.
    read_k1 = json.loads(as_user('viewer', f"SELECT security.read_vol_surface_bindings('{catalog}','{k1}','{t_rev2}'::timestamptz,{jlit([product_on])})::text;"))[0]
    read_k2_before = json.loads(as_user('viewer', f"SELECT security.read_vol_surface_bindings('{catalog}','{k2}','{t_earlier}'::timestamptz,{jlit([product_on])})::text;"))[0]
    read_k2_at = json.loads(as_user('viewer', f"SELECT security.read_vol_surface_bindings('{catalog}','{k2}','{t_rev2}'::timestamptz,{jlit([product_on])})::text;"))[0]
    check('D375 knowledge cutoff and effective_at select exact revision without leakage',
          b2['revision'] == 2 and read_k1['selected']['id'] == b1['id']
          and read_k2_before['selected']['id'] == b1['id']
          and read_k2_at['selected']['id'] == b2['id']
          and read_k2_at['selected']['definition']['code'] == 'on_bind_alt', (read_k1, read_k2_before, read_k2_at))

    hist_p1 = json.loads(as_user('viewer', f"SELECT security.vol_surface_binding_history('{catalog}','{k2}','{t_rev2}'::timestamptz,{jlit(product_on)},0,1)::text;"))
    hist_p2 = json.loads(as_user('viewer', f"SELECT security.vol_surface_binding_history('{catalog}','{k2}','{t_rev2}'::timestamptz,{jlit(product_on)},1,1)::text;"))
    check('paged binding history honors offset/limit and hasMore',
          len(hist_p1['revisions']) == 1 and hist_p1['revisions'][0]['revision'] == 2 and hist_p1['hasMore'] is True
          and len(hist_p2['revisions']) == 1 and hist_p2['revisions'][0]['revision'] == 1 and hist_p2['hasMore'] is False, (hist_p1, hist_p2))

    ctx_after_b2 = capture('approver')
    check('null or earlier effectiveAt after dated binding raises vol_surface_binding_time',
          as_user('approver',
                  rejection(f"PERFORM security.record_vol_surface_binding('{catalog}','{ctx_after_b2}','{frame_at}'::timestamptz,"
                            f"{jlit({'requestId': str(uuid4()), 'product': product_on, 'expectedRevision': 2, 'definition': {'id': def_on_1['id'], 'version': 1}, 'effectiveAt': None, 'reason': 'Back to null'})})",
                            'vol_surface_binding_time')
                  + rejection(f"PERFORM security.record_vol_surface_binding('{catalog}','{ctx_after_b2}','{frame_at}'::timestamptz,"
                              f"{jlit({'requestId': str(uuid4()), 'product': product_on, 'expectedRevision': 2, 'definition': {'id': def_on_1['id'], 'version': 1}, 'effectiveAt': t_earlier, 'reason': 'Backdated'})})",
                              'vol_surface_binding_time'),
                  end='ROLLBACK') is not None)

    check('vol_surface_bindings rows are immutable against UPDATE and DELETE',
          query(f"BEGIN;{rejection('UPDATE market_data.vol_surface_bindings SET reason=reason', None, '55000')}"
                f"{rejection('DELETE FROM market_data.vol_surface_bindings', None, '55000')}ROLLBACK;") is not None)

    # 5. security.read_bound_vol_surface: missing -> fresh -> pin drift -> inputsRevised.
    # Bind nymex_lo to def_lo_1 for clean surface tests (leaving def_on_2 bound on nymex_on).
    ctx_lo = capture('approver')
    b_lo = json.loads(as_user('approver', f"SELECT security.record_vol_surface_binding('{catalog}','{ctx_lo}','{frame_at}'::timestamptz,"
                                          f"{jlit({'requestId': str(uuid4()), 'product': product_lo, 'expectedRevision': 0, 'definition': {'id': def_lo_1['id'], 'version': 1}, 'effectiveAt': None, 'reason': 'Initial LO binding'})})::text;"))
    ctx_pre_fit = capture('trader')
    missing_raw = as_user('trader',
                          bound(ctx_pre_fit)
                          + f"SELECT coalesce(security.read_bound_vol_surface('{catalog}','{rev_id}',{jlit(product_lo)},'{day}',NULL,'{frame_at}'::timestamptz,{pins_sql},'{def_lo_1['id']}',1)::text,'NULL');",
                          end='ROLLBACK')
    check('read_bound_vol_surface returns NULL when no surface has been fitted for the bound definition', missing_raw == 'NULL', missing_raw)

    # Record surface revision S1 for def_lo_1.
    s1_payload = {
        'modelId': MODEL, 'strikeAxis': [], 'expiries': [], 'series': [],
        'sensitivities': {'policy': 'option_sensitivities_layers_v1', 'volatilityBump': '0.01'},
        'surfaceDefinition': {'id': def_lo_1['id'], 'version': 1, 'code': 'lo_bind_primary', 'name': 'NYMEX LO Primary Surface'},
        'shockDefault': {'revisionId': def_lo_1['shockDefault']['id'], 'revision': 1, 'basis': 'absolute', 'amount': '0.01'},
    }
    s1_rec = json.loads(query(
        f"SELECT trading.record_vol_surface_revision('{catalog}','{trader_id}','{uuid4()}',{jlit(product_lo)},'{day}','{MODEL}','{CRR}',"
        f"'{uuid4()}',NULL,'{frame_at}'::timestamptz,{pins_sql},{jlit(s1_payload)},'{digest(s1_payload)}','{def_lo_1['id']}',1,'{def_lo_1['shockDefault']['id']}')::text;"))
    s1_id = s1_rec['revision']

    ctx_s1 = capture('risk')
    read_s1 = json.loads(as_user('risk',
                                 bound(ctx_s1)
                                 + f"SELECT security.read_bound_vol_surface('{catalog}','{rev_id}',{jlit(product_lo)},'{day}',NULL,'{frame_at}'::timestamptz,{pins_sql},'{def_lo_1['id']}',1)::text;",
                                 end='ROLLBACK'))
    check('read_bound_vol_surface returns fresh surface with inputsRevised=false and pinsMatch=true',
          read_s1['revision'] == s1_id and read_s1['inputsRevised'] is False and read_s1['pinsMatch'] is True
          and read_s1['solverPolicy'] == CRR and sorted(read_s1['inputs']) == sorted(pins), read_s1)

    read_drifted = json.loads(as_user('risk',
                                      bound(ctx_s1)
                                      + f"SELECT security.read_bound_vol_surface('{catalog}','{rev_id}',{jlit(product_lo)},'{day}',NULL,'{frame_at}'::timestamptz,ARRAY['{other_pin}']::uuid[],'{def_lo_1['id']}',1)::text;",
                                      end='ROLLBACK'))
    check('read_bound_vol_surface distinguishes pin drift (pinsMatch=false) from missing surface',
          read_drifted['revision'] == s1_id and read_drifted['pinsMatch'] is False, read_drifted)

    check('H1: read_bound_vol_surface refuses NULL-element or unknown observation pins with vol_surface_context',
          as_user('risk',
                  bound(ctx_s1)
                  + rejection(f"PERFORM security.read_bound_vol_surface('{catalog}','{rev_id}',{jlit(product_lo)},'{day}',NULL,'{frame_at}'::timestamptz,ARRAY[NULL::uuid],'{def_lo_1['id']}',1)", 'vol_surface_context')
                  + rejection(f"PERFORM security.read_bound_vol_surface('{catalog}','{rev_id}',{jlit(product_lo)},'{day}',NULL,'{frame_at}'::timestamptz,ARRAY['{uuid4()}']::uuid[],'{def_lo_1['id']}',1)", 'vol_surface_context'),
                  end='ROLLBACK') is not None)

    # 6. Retained risk.jobs pinning (risk.job_vol_surfaces) and attempt-fenced risk.read_job_vol_surfaces(job_id, token).
    check('openetrm_risk_worker holds zero direct table SELECT grants on bindings, job_vol_surfaces or vol_surface_revisions',
          query(f"SELECT has_table_privilege('{worker_login}','market_data.vol_surface_bindings','SELECT')::text"
                f"||has_table_privilege('{worker_login}','market_data.vol_surface_binding_commands','SELECT')::text"
                f"||has_table_privilege('{worker_login}','risk.job_vol_surfaces','SELECT')::text"
                f"||has_table_privilege('{worker_login}','trading.vol_surface_revisions','SELECT')::text;") == 'falsefalsefalsefalse')
    check('M3: binding and job_vol_surfaces tables are owned by openetrm_security_owner with no dead openetrm_runtime policy',
          query("SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace JOIN pg_roles r ON r.oid=c.relowner "
                "WHERE(n.nspname,c.relname) IN(('market_data','vol_surface_bindings'),('market_data','vol_surface_binding_commands'),('risk','job_vol_surfaces')) "
                "AND r.rolname='openetrm_security_owner';") == '3'
          and query("SELECT count(*) FROM pg_policies WHERE schemaname='market_data' AND tablename='vol_surface_bindings' AND policyname='scoped_read';") == '0')

    frame_spec = next(f for f in manifest['frames'] if f['at'].startswith('2026-10-16'))
    first_curve_code = next(iter(frame_spec['curveContracts']))
    curve_ref = {'revision': {'catalogId': catalog, 'revisionId': rev_id}, 'code': first_curve_code}
    factor_ref = {'coordinate': 'market_quote', 'target': {'kind': 'parallel', 'curve': curve_ref}}
    axis_ref = {'id': 'a' * 64, 'marketRevisionId': rev_id, 'factor': factor_ref,
                'points': [{'curve': curve_ref, 'pointId': str(uuid4())}]}
    connected_ref = [{'revisionId': rev_id, 'manifestId': 'b' * 64,
                      'sourceExecutionConvention': 'contract_lot_execution_pnl_v2', 'recipes': [], 'samples': []}]

    def make_job_args(ctx, scenario_policy, vol_bindings=None, extra_option_policy=None, extra_request=None):
        frame_id = str(uuid4())
        opt_pol = {'observationRole': 'daily_settlement', 'numericalPolicy': CRR, 'scenarioPolicy': scenario_policy,
                   'calibrationFallback': 'option_settlement_at_intrinsic_v1', **(extra_option_policy or {})}
        req = {
            'convention': 'portfolio_instrument_repricing_v1', 'numericalPolicy': 'exact_rational_portfolio_repricing_v1',
            'engineVersion': 'synthetic_engine_v1', 'detail': 'books',
            'context': {'knowledgeMode': 'retained', 'contextId': ctx, 'snapshotId': frame_id, 'convention': 'trading_workspace_v1'},
            'bookIds': [book_id], 'portfolioIds': [],
            'bumps': [{'factor': factor_ref, 'size': '0.01', 'convention': 'absolute_curve_coordinate_symmetric_v1'}],
            'stress': [],
            'pricingPolicy': {
                'curveNumericalPolicy': 'exact_18_fractional_abs_lt_1e24_v1', 'riskNumericalPolicy': 'exact_rational_portfolio_repricing_v1',
                'futuresConvention': 'contract_lot_execution_pnl_v2', 'swapConvention': 'independent_side_financial_swap_v2',
                'rateNumericalPolicy': 'rate_curve_lattice30_to_even_18_v1', 'discountInterpolationPolicy': 'log_discount_geometric_root_to_even_18_v1',
                'bumpConvention': 'absolute_quote_v1', 'bumpBasis': 'trading_tick', 'bumpTicks': 1, 'futuresOptions': opt_pol,
            },
            **(extra_request or {}),
        }
        frm = {
            'id': frame_id, 'name': 'Synthetic binding check frame', 'contextId': ctx, 'at': frame_at, 'businessDate': day,
            'sourceInputs': None, 'resolvesLatestCorrection': False,
            'source': {'definitionRevisionId': rev_id, 'referenceCatalogId': ref_catalog, 'referenceRevisionId': ref_revision},
            'observationIds': list(dict.fromkeys(list(frame_spec['observationIds']) + pins)), 'frozenObservationIds': [],
            'curveContracts': frame_spec['curveContracts'],
            'supplementalMarkets': {}, 'swapMarketSelections': {}, 'connectedMarkets': connected_ref,
            'scenarioAxes': [axis_ref], 'excludedPositions': [], 'optionCalibrations': [], 'ppaReadContexts': [],
            'scope': {'bookIds': [book_id], 'portfolioIds': []},
        }
        if vol_bindings is not None:
            frm['volSurfaceBindings'] = vol_bindings
        return req, frm

    def submit_portfolio_job(ctx, scenario_policy, vol_bindings=None, extra_option_policy=None, extra_request=None):
        req, frm = make_job_args(ctx, scenario_policy, vol_bindings, extra_option_policy, extra_request)
        return as_user('risk',
                       bound(ctx)
                       + f"SELECT risk.submit('{catalog}','{uuid4()}','{ctx}','{rev_id}','{frame_at}'::timestamptz,{jlit(req)},{jlit(frm)})::text;")

    valid_pin = [{
        'definitionRevisionId': rev_id,
        'product': product_lo,
        'bindingId': b_lo['id'],
        'bindingRevision': 1,
        'definitionId': def_lo_1['id'],
        'definitionVersion': 1,
        'surfaceRevisionId': s1_id,
        'model': MODEL,
        'solverPolicy': CRR,
    }]

    def submit_rejected(code, scenario_policy='vol_surface_bound_v1', vol_bindings=None, extra_opt=None, extra_req=None):
        req, frm = make_job_args(ctx_s1, scenario_policy, vol_bindings, extra_opt, extra_req)
        return as_user('risk',
                       bound(ctx_s1)
                       + rejection(f"PERFORM risk.submit('{catalog}','{uuid4()}','{ctx_s1}','{rev_id}','{frame_at}'::timestamptz,{jlit(req)},{jlit(frm)})", code),
                       end='ROLLBACK') is not None

    # Non-surface policy with unexpected volSurfaceBindings refused.
    check('option_implied_volatility_held_v1 job with volSurfaceBindings in frame is refused',
          submit_rejected('risk_job_input', scenario_policy='option_implied_volatility_held_v1', vol_bindings=valid_pin))

    # H3: SQL-level solver-policy mismatch (Leisen-Reimer against CRR surface) refused at admission.
    check('H3: vol_surface_bound_v1 refuses solver-policy mismatch at SQL admission',
          submit_rejected('vol_surface_solver_policy', vol_bindings=valid_pin,
                          extra_opt={'numericalPolicy': 'american_futures_option_leisen_reimer_v1'}))

    # Lifecycle/physical/cashFunding refused under vol_surface_bound_v1.
    check('vol_surface_bound_v1 refuses physical, cashFunding and economic projections at SQL admission',
          submit_rejected('option_policy', vol_bindings=valid_pin, extra_opt={'physical': {'version': 'v1', 'options': []}})
          and submit_rejected('option_policy', vol_bindings=valid_pin, extra_opt={'cashFunding': {'version': 'v1', 'options': []}})
          and submit_rejected(None, vol_bindings=valid_pin, extra_req={'economic': {'implementation': 'v1'}}))

    # Submit valid vol_surface_bound_v1 job pinning b_lo + s1_id.
    submitted = json.loads(submit_portfolio_job(ctx_s1, 'vol_surface_bound_v1', valid_pin))
    job_id = submitted['jobId']
    check('vol_surface_bound_v1 job submission pins exact binding and surface revision in risk.job_vol_surfaces',
          query(f"SELECT binding_id||'|'||definition_id||'|'||definition_version||'|'||surface_revision_id "
                f"FROM risk.job_vol_surfaces WHERE(catalog_id,job_id)=('{catalog}','{job_id}');")
          == f"{b_lo['id']}|{def_lo_1['id']}|1|{s1_id}")

    check('risk.job_vol_surfaces rows are immutable against UPDATE and DELETE',
          query(f"BEGIN;{rejection('UPDATE risk.job_vol_surfaces SET ordinal=2', None, '55000')}"
                f"{rejection('DELETE FROM risk.job_vol_surfaces', None, '55000')}ROLLBACK;") is not None)

    # NOW advance the world AFTER submission:
    # 1) Record a newer surface revision S2 on def_lo_1 (after changing shock default to 0.02).
    # 2) Record a newer binding rev 2 on nymex_lo pointing to a NEW definition def_lo_2.
    # 3) Record a revised observation for pins[0] (known AFTER job.input_known_at!).
    # The worker MUST STILL read exact b_lo (rev 1) and S1 (NEVER S2 or def_lo_2) with inputsRevised=false!
    def_lo_2 = publish_def(product_lo, 'lo_bind_alt', 'NYMEX LO Alt Surface', '0.02')
    ctx_post = capture('approver')
    as_user('approver', f"SELECT security.record_vol_surface_binding('{catalog}','{ctx_post}','{frame_at}'::timestamptz,"
                        f"{jlit({'requestId': str(uuid4()), 'product': product_lo, 'expectedRevision': 1, 'definition': {'id': def_lo_2['id'], 'version': 1}, 'effectiveAt': frame_at, 'reason': 'Post-submit binding change'})})::text;")
    s2_shock = json.loads(as_user('approver', f"SELECT security.record_vol_surface_shock_default('{catalog}','{ctx_post}','{frame_at}'::timestamptz,"
                                              f"{jlit({'requestId': str(uuid4()), 'owner': {'catalogId': catalog, 'definitionId': def_lo_1['id'], 'version': 1}, 'expectedRevision': 1, 'default': {'basis': 'absolute', 'amount': '0.02'}, 'effectiveAt': frame_at, 'reason': 'Post-submit shock change'})})::text;"))
    s2_payload = {**s1_payload, 'sensitivities': {'policy': 'option_sensitivities_layers_v1', 'volatilityBump': '0.02'},
                  'shockDefault': {'revisionId': s2_shock['id'], 'revision': 2, 'basis': 'absolute', 'amount': '0.02'}}
    s2_rec = json.loads(query(
        f"SELECT trading.record_vol_surface_revision('{catalog}','{trader_id}','{uuid4()}',{jlit(product_lo)},'{day}','{MODEL}','{CRR}',"
        f"'{uuid4()}',NULL,'{frame_at}'::timestamptz,{pins_sql},{jlit(s2_payload)},'{digest(s2_payload)}','{def_lo_1['id']}',1,'{s2_shock['id']}')::text;"))
    assert s2_rec['revision'] != s1_id

    # Revise one of pins[0] observations AFTER job submission.
    rev_obs_id = str(uuid4())
    o_id = obs_rows[0][0]
    query(f"INSERT INTO market_data.observations "
          f"SELECT (jsonb_populate_record(NULL::market_data.observations,to_jsonb(o)||jsonb_build_object("
          f"'id','{rev_obs_id}','source_revision_id',o.source_revision_id||'_rev2','received_at',clock_timestamp(),'value',o.value+0.01))).* "
          f"FROM market_data.observations o WHERE(o.catalog_id,o.id)=('{catalog}','{o_id}');")
    ctx_after_obs = capture('risk')
    read_s1_now = json.loads(as_user('risk',
                                     bound(ctx_after_obs)
                                     + f"SELECT security.read_bound_vol_surface('{catalog}','{rev_id}',{jlit(product_lo)},'{day}',NULL,'{frame_at}'::timestamptz,{pins_sql},'{def_lo_1['id']}',1)::text;",
                                     end='ROLLBACK'))
    check('after input observation revision, read_bound_vol_surface marks inputsRevised=true at current cutoff',
          read_s1_now['inputsRevised'] is True, read_s1_now)

    # Worker claims job and calls risk.read_job_vol_surfaces(job_id, lease_token).
    claimed = json.loads(query(f"SET SESSION AUTHORIZATION {worker_login};BEGIN;SELECT risk.claim(60,'synthetic_engine_v1')::text;COMMIT;"))
    assert claimed['jobId'] == job_id, claimed
    lease = claimed['leaseToken']
    worker_surfaces = json.loads(query(
        f"SET SESSION AUTHORIZATION {worker_login};BEGIN;SELECT risk.read_job_vol_surfaces('{job_id}','{lease}')::text;COMMIT;"))
    check('fenced worker reader returns exact pinned binding and surface S1 (never newer binding or S2) with inputsRevised=false at job.input_known_at',
          len(worker_surfaces) == 1
          and worker_surfaces[0]['bindingId'] == b_lo['id']
          and worker_surfaces[0]['definitionId'] == def_lo_1['id']
          and worker_surfaces[0]['definitionVersion'] == 1
          and worker_surfaces[0]['surfaceRevisionId'] == s1_id
          and worker_surfaces[0]['inputsRevised'] is False
          and sorted(worker_surfaces[0]['inputs']) == sorted(pins), worker_surfaces)

    # Wrong lease token rejected.
    check('wrong lease token is refused risk_job_fence',
          query(f"SET SESSION AUTHORIZATION {worker_login};BEGIN;"
                + rejection(f"PERFORM risk.read_job_vol_surfaces('{job_id}','{uuid4()}')", 'risk_job_fence', '42501')
                + "ROLLBACK;") is not None)

    # Revoking actor permission refuses worker read with risk_job_authority_changed.
    query(f"UPDATE security.role_grants SET revoked=true WHERE principal_id='{risk_id}';")
    check('revoking actor authority causes worker fenced read to refuse risk_job_authority_changed',
          query(f"SET SESSION AUTHORIZATION {worker_login};BEGIN;"
                + rejection(f"PERFORM risk.read_job_vol_surfaces('{job_id}','{lease}')", 'risk_job_authority_changed', '42501')
                + "ROLLBACK;") is not None)

    # C1: agent principal holding SealMarketDefinitions cannot record bindings; short-lived granted_to fails at deferred COMMIT.
    seal_role_id = query(f"SELECT role_id FROM security.role_permissions WHERE permission='SealMarketDefinitions' LIMIT 1;")
    read_role_id = query(f"SELECT role_id FROM security.role_permissions WHERE permission='ReadMarketData' LIMIT 1;")
    agent_id, temp_approver_id = str(uuid4()), str(uuid4())
    query(f"INSERT INTO security.principals(id,kind,enabled) VALUES('{agent_id}','agent',true),('{temp_approver_id}','human',true);"
          f"INSERT INTO security.identity_bindings(issuer,subject,principal_id,login_kind) VALUES('{issuer}','vol_bind_agent','{agent_id}','agent_credential'),('{issuer}','vol_bind_temp','{temp_approver_id}','human_interactive');"
          f"INSERT INTO security.workspace_memberships(tenant_id,workspace_id,principal_id,login_handle,display_name,enabled,version) VALUES('{tenant}','{workspace}','{agent_id}','vol_bind_agent','Synthetic Binding Agent',true,1),('{tenant}','{workspace}','{temp_approver_id}','vol_bind_temp','Synthetic Short-Lived Approver',true,1);"
          f"INSERT INTO security.role_grants VALUES('{uuid4()}','{agent_id}','a0000000-0000-0000-0000-000000000007','{tenant}','{workspace}',clock_timestamp(),'9999-12-31',false),"
          f"('{uuid4()}','{temp_approver_id}','{read_role_id}','{tenant}','{workspace}',clock_timestamp(),'9999-12-31',false);")
    agent_token = query(f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
                        f"'{issuer}','vol_bind_agent','agent_credential','{tenant}','{workspace}',NULL,'preview_runtime',60);")
    ctx_c1 = capture('approver')
    check('C1: agent principal is denied binding writes (42501)',
          query(f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{agent_token}');"
                + rejection(f"PERFORM security.record_vol_surface_binding('{catalog}','{uuid4()}','{frame_at}'::timestamptz,"
                            f"{jlit({'requestId': str(uuid4()), 'product': product_lo, 'expectedRevision': 2, 'definition': {'id': def_lo_1['id'], 'version': 1}, 'effectiveAt': frame_at, 'reason': 'Agent attempt'})})",
                            'vol_surface_binding_denied', '42501')
                + "ROLLBACK;") is not None)

    before_exp_count = query(f"SELECT count(*) FROM market_data.vol_surface_bindings WHERE catalog_id='{catalog}';")
    query(f"INSERT INTO security.role_grants VALUES('{uuid4()}','{temp_approver_id}','{seal_role_id}','{tenant}','{workspace}',clock_timestamp(),clock_timestamp()+interval '1500 milliseconds',false);")
    temp_token = query(f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
                       f"'{issuer}','vol_bind_temp','human_interactive','{tenant}','{workspace}',NULL,'preview_runtime',60);")
    exp_res = query(
        f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{temp_token}');"
        f"SELECT security.record_vol_surface_binding('{catalog}','{ctx_c1}','{frame_at}'::timestamptz,"
        f"{jlit({'requestId': str(uuid4()), 'product': product_lo, 'expectedRevision': 2, 'definition': {'id': def_lo_1['id'], 'version': 1}, 'effectiveAt': frame_at, 'reason': 'Grant expires before commit'})})::text;"
        f"SELECT 'RECORDED_IN_TXN';SELECT pg_sleep(1.8);COMMIT;",
        checked=False)
    after_exp_count = query(f"SELECT count(*) FROM market_data.vol_surface_bindings WHERE catalog_id='{catalog}';")
    check('C1: short-lived granted_to deadline expiring before COMMIT is refused by deferred commit trigger with zero row committed',
          'RECORDED_IN_TXN' in exp_res.stdout and exp_res.returncode != 0 and 'vol_surface_binding_denied' in exp_res.stderr and after_exp_count == before_exp_count,
          (exp_res.returncode, exp_res.stdout, exp_res.stderr, before_exp_count, after_exp_count))

    # M2: pilot_close_profiles defense-in-depth trigger refuses vol_surface_bound_v1 with option_policy.
    check('M2: guard_pilot_close_vol_surface trigger is installed on automation.pilot_close_profiles',
          query("SELECT count(*) FROM pg_trigger t JOIN pg_class c ON c.oid=t.tgrelid JOIN pg_namespace n ON n.oid=c.relnamespace "
                "WHERE n.nspname='automation' AND c.relname='pilot_close_profiles' AND t.tgname='guard_pilot_close_vol_surface' AND NOT t.tgisinternal;") == '1')

    print('All volatility surface binding checks passed.', flush=True)
finally:
    if startup_attempted:
        subprocess.run([str(PG / 'pg_ctl'), '-D', str(data), '-m', 'fast', '-w', 'stop'], capture_output=True, env=env, cwd=SOURCE)
    if (owned / '.check-owned').exists() and (owned / '.check-owned').read_text() == marker:
        shutil.rmtree(owned, ignore_errors=True)
