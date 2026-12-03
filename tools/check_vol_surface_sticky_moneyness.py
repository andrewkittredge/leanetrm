#!/usr/bin/env python3
"""Native PostgreSQL 19 qualification for D512 Increment 3 (D520): optional nullable
transport_wing_rule on volatility surface definitions (zero synthetic backfill), D238 replay
compatibility, reader echoing, risk.jobs volatilityDynamics admission & summary echo,
wing-rule & unfitted-expiry refusals, and worker-fenced risk.read_job_vol_surfaces."""
import argparse
from datetime import datetime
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
MIGRATION = '0473_vol_surface_sticky_moneyness.sql'

parser = argparse.ArgumentParser(description='Qualify 0473 volatility surface sticky moneyness migration.')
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
owned = Path(tempfile.mkdtemp(prefix='openetrm-vol-sticky-', dir='/tmp')).resolve()
data = owned / 'data'
marker = str(uuid4())
(owned / '.check-owned').write_text(marker)
port = '55475'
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

    # Apply pre-0473 migrations first, seed a pre-0473 definition, then apply 0473 to verify zero backfill and D238 replay!
    all_migrations = sorted((SOURCE / 'db/migrations').glob('[0-9][0-9][0-9][0-9]_*.sql'))
    mig_0473 = next((p for p in all_migrations if p.name == MIGRATION), None)
    assert mig_0473 is not None, f'Missing migration {MIGRATION}'
    pre_migs = [p for p in all_migrations if p.name < MIGRATION]
    post_migs = [p for p in all_migrations if p.name >= MIGRATION]
    query((SOURCE / 'db/bootstrap.sql').read_text() + '\n' + '\n'.join(p.read_text() for p in pre_migs))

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
    frame_spec = next(f for f in manifest['frames'] if f['at'].startswith('2026-10-16'))
    frame_at = frame_spec['at']
    day = frame_at[:10]
    product_on = {'referenceCatalogId': ref_catalog, 'referenceRevisionId': ref_revision, 'code': 'nymex_on'}
    product_lo = {'referenceCatalogId': ref_catalog, 'referenceRevisionId': ref_revision, 'code': 'nymex_lo'}
    obs_rows = [row.split('|') for row in query(
        f"SELECT id||'|'||series_id FROM market_data.observations "
        f"WHERE(catalog_id,definition_revision_id,observed_at)=('{catalog}','{rev_id}','{frame_at}') ORDER BY id LIMIT 2;").splitlines()]
    pins = [obs_rows[0][0], obs_rows[1][0]]
    all_pins = list(dict.fromkeys(list(frame_spec['observationIds']) + pins))
    book_id = query(f"SELECT id FROM trading.books WHERE catalog_id='{catalog}' ORDER BY id LIMIT 1;")
    trader_id = query(f"SELECT principal_id FROM security.identity_bindings WHERE issuer='{issuer}' AND subject='trader';")

    worker_login = 'preview_risk_worker'
    provision_worker(query, manifest, worker_login)
    fitter_role, fitter_grant = str(uuid4()), str(uuid4())
    query(f"INSERT INTO security.roles VALUES('{fitter_role}','synthetic_vol_sticky_fitter','Synthetic vol sticky fitter');"
          f"INSERT INTO security.role_permissions VALUES('{fitter_role}','PublishMarketData');"
          f"INSERT INTO security.role_grants VALUES('{fitter_grant}','{trader_id}','{fitter_role}','{tenant}','{workspace}',clock_timestamp(),'9999-12-31',false);")

    def as_user(subject, sql, end='COMMIT'):
        token = query(f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
                      f"'{issuer}','{subject}','human_interactive','{tenant}','{workspace}',NULL,'preview_runtime',60);")
        return query(f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{token}');{sql}{end};")

    def as_worker(sql):
        return query(f"SET SESSION AUTHORIZATION {worker_login};BEGIN;{sql}COMMIT;")

    def capture(subject='approver'):
        return as_user(subject, f"SELECT security.resolve_operation_context('{catalog}','{day}',NULL);")

    def bound(ctx):
        return f"SELECT security.use_market_context('{catalog}','{ctx}');SELECT security.use_trading_context('{catalog}','{frame_at}');"

    # Seed a pre-0473 published definition (before 0473 runs!) to verify zero synthetic backfill & exact D238 replay.
    pre_req_id = str(uuid4())
    pre_save_body = {
        'requestId': pre_req_id,
        'definition': {'code': 'on_pre_0473', 'name': 'ON Pre 0473', 'product': product_on, 'model': MODEL, 'solverPolicy': CRR},
        'id': None, 'version': None, 'generation': None, 'expectedState': None,
    }
    pre_saved = json.loads(as_user('editor', f"SELECT security.save_vol_surface_definition('{catalog}',{jlit(pre_save_body)})::text;"))
    pre_pub = json.loads(as_user('approver', f"SELECT security.publish_vol_surface_definition('{catalog}',"
        f"{jlit({'requestId': str(uuid4()), 'id': pre_saved['id'], 'version': pre_saved['version'], 'generation': pre_saved['generation'], 'shockDefault': {'basis': 'absolute', 'amount': '0.01'}})})::text;"))
    pre_def_id, pre_def_ver, pre_shock_id = pre_saved['id'], pre_saved['version'], pre_pub['shockDefault']['id']

    # Apply 0473_vol_surface_sticky_moneyness.sql (and any later migrations) as superuser.
    query("SET SESSION AUTHORIZATION preview_owner;\n" + '\n'.join(p.read_text() for p in post_migs))
    check('0473_vol_surface_sticky_moneyness.sql applies cleanly over pre-0473 definitions', True)

    # 1. Verify pre-0473 row has transport_wing_rule IS NULL (zero synthetic backfill) and D238 replay matches!
    defs_after = json.loads(as_user('editor', f"SELECT security.read_vol_surface_definitions('{catalog}',NULL)::text;"))
    pre_row = next(d for d in defs_after if d['code'] == 'on_pre_0473')
    check('pre-0473 definition keeps transportWingRule null (zero backfill)', pre_row['transportWingRule'] is None, pre_row)

    replayed_omitted = json.loads(as_user('editor', f"SELECT security.save_vol_surface_definition('{catalog}',{jlit(pre_save_body)})::text;"))
    pre_save_explicit_null = {**pre_save_body, 'definition': {**pre_save_body['definition'], 'transportWingRule': None}}
    replayed_null = json.loads(as_user('editor', f"SELECT security.save_vol_surface_definition('{catalog}',{jlit(pre_save_explicit_null)})::text;"))
    check('D238 pre-0473 save replays identically with omitted or null transportWingRule',
          replayed_omitted == pre_saved and replayed_null == pre_saved, (replayed_omitted, replayed_null))

    pre_save_conflict = {**pre_save_body, 'definition': {**pre_save_body['definition'], 'transportWingRule': 'model_continuation_v1'}}
    as_user('editor', rejection(f"PERFORM security.save_vol_surface_definition('{catalog}',{jlit(pre_save_conflict)})",
                                'vol_surface_definition_conflict'), end='ROLLBACK')
    check('D238 replay with different transportWingRule raises vol_surface_definition_conflict', True)

    # 2. Invalid transportWingRule rejected at both SQL function and table CHECK constraint.
    for bad_wing in ['flat_wing_v1', 'linear', 123, '']:
        bad_save = {'requestId': str(uuid4()), 'definition': {'code': 'on_bad_wing', 'name': 'Bad Wing', 'product': product_on,
                    'model': MODEL, 'solverPolicy': CRR, 'transportWingRule': bad_wing},
                    'id': None, 'version': None, 'generation': None, 'expectedState': None}
        as_user('editor', rejection(f"PERFORM security.save_vol_surface_definition('{catalog}',{jlit(bad_save)})",
                                    'vol_surface_definition'), end='ROLLBACK')
    # 3. Branch pre-0473 definition to v2 with model_continuation_v1, edit draft to refuse, then switch back to model_continuation_v1 and publish.
    v2_draft = json.loads(as_user('editor', f"SELECT security.save_vol_surface_definition('{catalog}',"
        f"{jlit({'requestId': str(uuid4()), 'definition': {'code': 'on_pre_0473', 'name': 'ON Wing v2', 'product': product_on, 'model': MODEL, 'solverPolicy': CRR, 'transportWingRule': 'refuse'}, 'id': pre_def_id, 'version': 1, 'generation': 1, 'expectedState': 'published'})})::text;"))
    query("BEGIN;" + rejection(
        f"UPDATE market_data.vol_surface_definition_versions SET transport_wing_rule='flat_wing_v1', generation=generation+1 WHERE definition_id='{pre_def_id}' AND version={v2_draft['version']}",
        None, '23514') + "ROLLBACK;")
    check('invalid transportWingRule refused by function and table CHECK constraint', True)
    v2_edited = json.loads(as_user('editor', f"SELECT security.save_vol_surface_definition('{catalog}',"
        f"{jlit({'requestId': str(uuid4()), 'definition': {'code': 'on_pre_0473', 'name': 'ON Wing v2', 'product': product_on, 'model': MODEL, 'solverPolicy': CRR, 'transportWingRule': 'model_continuation_v1'}, 'id': pre_def_id, 'version': v2_draft['version'], 'generation': v2_draft['generation'], 'expectedState': 'draft'})})::text;"))
    v2_pub = json.loads(as_user('approver', f"SELECT security.publish_vol_surface_definition('{catalog}',"
        f"{jlit({'requestId': str(uuid4()), 'id': pre_def_id, 'version': v2_edited['version'], 'generation': v2_edited['generation'], 'shockDefault': {'basis': 'absolute', 'amount': '0.01'}})})::text;"))
    v2_shock_id = v2_pub['shockDefault']['id']
    defs_v2 = json.loads(as_user('editor', f"SELECT security.read_vol_surface_definitions('{catalog}',NULL)::text;"))
    by_ver = {d['version']: d for d in defs_v2 if d['id'] == pre_def_id}
    check('v1 remains null while branched published v2 stores model_continuation_v1',
          by_ver[1]['transportWingRule'] is None and by_ver[2]['transportWingRule'] == 'model_continuation_v1', by_ver)

    # Also publish a refuse-wing definition on nymex_lo.
    lo_save = json.loads(as_user('editor', f"SELECT security.save_vol_surface_definition('{catalog}',"
        f"{jlit({'requestId': str(uuid4()), 'definition': {'code': 'lo_refuse', 'name': 'LO Refuse', 'product': product_lo, 'model': MODEL, 'solverPolicy': CRR, 'transportWingRule': 'refuse'}, 'id': None, 'version': None, 'generation': None, 'expectedState': None})})::text;"))
    lo_pub = json.loads(as_user('approver', f"SELECT security.publish_vol_surface_definition('{catalog}',"
        f"{jlit({'requestId': str(uuid4()), 'id': lo_save['id'], 'version': lo_save['version'], 'generation': lo_save['generation'], 'shockDefault': {'basis': 'relative', 'amount': '0.05'}})})::text;"))
    check('definition with refuse wing rule saves and publishes cleanly',
          any(d['id'] == lo_save['id'] and d['transportWingRule'] == 'refuse'
              for d in json.loads(as_user('editor', f"SELECT security.read_vol_surface_definitions('{catalog}',NULL)::text;"))))

    # 4. Fit surfaces for v1 (null wing rule) and v2 (model_continuation_v1, with one fitted expiry and one gap expiry).
    def fit_and_record(def_id, def_ver, def_code, def_name, shock_id, expiries, series):
        ctx_t = capture('trader')
        frame_doc = {'id': str(uuid4()), 'name': 'Synthetic sticky fit frame', 'contextId': ctx_t, 'at': frame_at, 'businessDate': day,
                     'sourceInputs': None, 'resolvesLatestCorrection': False,
                     'source': {'definitionRevisionId': rev_id, 'referenceCatalogId': ref_catalog, 'referenceRevisionId': ref_revision},
                     'observationIds': all_pins, 'curveContracts': frame_spec['curveContracts'], 'frozenObservationIds': []}
        req = {
            'convention': 'vol_surface_fit_v1', 'engineVersion': 'engine_v1', 'product': product_on,
            'businessDate': day, 'model': MODEL, 'solverPolicy': CRR,
            'futuresConvention': 'contract_lot_execution_pnl_v2',
            'sensitivities': {'policy': 'option_sensitivities_layers_v1', 'volatilityBump': '0.01', 'volatilityBumpBasis': 'absolute'},
            'surfaceDefinition': {'id': def_id, 'version': def_ver},
            'shockDefault': {'id': shock_id, 'revision': 1, 'basis': 'absolute', 'amount': '0.01'},
        }
        as_user('trader', bound(ctx_t) + f"SELECT risk.submit_vol_surface_fit('{catalog}','{uuid4()}','{ctx_t}','{rev_id}','{frame_at}'::timestamptz,{jlit(req)},{jlit(frame_doc)})::text;")
        claimed = json.loads(as_worker("SELECT risk.claim(60,'engine_v1')::text;"))
        job_id, lease = claimed['jobId'], claimed['leaseToken']
        fit_def = json.loads(as_worker(f"SELECT risk.read_vol_surface_fit_definition('{job_id}','{lease}')::text;"))
        surf = {
            'modelId': MODEL, 'strikeAxis': ['3', '3.25'],
            'sensitivities': {'policy': 'option_sensitivities_layers_v1', 'volatilityBump': '0.01', 'volatilityBumpBasis': 'absolute'},
            'surfaceDefinition': {'id': def_id, 'version': def_ver, 'code': def_code, 'name': def_name},
            'shockDefault': {'revisionId': shock_id, 'revision': 1, 'basis': 'absolute', 'amount': '0.01'},
            'expiries': expiries, 'series': series,
        }
        measures = {'series': len(series), 'solves': len(series), 'elapsedMs': 1, 'analyticsTreePrices': 0, 'analyticsMs': 1}
        pins_arr = 'ARRAY[' + ','.join(literal(p) for p in pins) + ']::uuid[]'
        done = as_worker(f"SELECT risk.finish_vol_surface_fit('{job_id}','{lease}',{pins_arr},{jlit(surf)},{literal(digest(surf))},{jlit(measures)});")
        assert done == 'completed', done
        surf_id = query(f"SELECT id FROM trading.vol_surface_revisions WHERE(catalog_id,surface_definition_id,surface_definition_version)=('{catalog}','{def_id}',{def_ver}) ORDER BY publication_order DESC LIMIT 1;")
        return surf_id, fit_def

    expiries_mixed = [
        {'expiryAt': '2026-11-24T19:30:00Z', 'underlyingCode': 'ng_z26', 'futures': '3.2', 'status': 'fitted',
         'parameters': {'a': '0.4', 'b': '-0.2', 'c': '0.3'}, 'points': 5, 'rmsResidual': '0', 'maxAbsResidual': '0', 'grid': [], 'atTheMoneyStrike': '3.25'},
        {'expiryAt': '2026-12-24T19:30:00Z', 'underlyingCode': 'ng_f27', 'futures': '3.3', 'status': 'vol_fit_insufficient_strikes',
         'parameters': None, 'points': 0, 'rmsResidual': None, 'maxAbsResidual': None, 'grid': [], 'atTheMoneyStrike': '3.25'},
    ]
    series_mixed = [
        {'series': {'code': 'on_fitted_call', 'right': 'call', 'strike': '3.25', 'expiryAt': '2026-11-24T19:30:00Z',
                    'underlyingCode': 'ng_z26', 'settlement': '0.1', 'outcome': 'solved', 'marketVolatility': '0.4'},
         'logMoneyness': '0.0155', 'fitted': '0.4', 'richCheap': '0', 'fitPoint': True, 'inTheMoney': False},
        {'series': {'code': 'on_gap_call', 'right': 'call', 'strike': '3.25', 'expiryAt': '2026-12-24T19:30:00Z',
                    'underlyingCode': 'ng_f27', 'settlement': '0.1', 'outcome': 'solved', 'marketVolatility': '0.4'},
         'logMoneyness': '-0.015', 'fitted': None, 'richCheap': None, 'fitPoint': False, 'inTheMoney': True},
    ]
    surf_v1_id, fit_def_v1 = fit_and_record(pre_def_id, 1, 'on_pre_0473', 'ON Pre 0473', pre_shock_id, expiries_mixed, series_mixed)
    surf_v2_id, fit_def_v2 = fit_and_record(pre_def_id, 2, 'on_pre_0473', 'ON Wing v2', v2_shock_id, expiries_mixed, series_mixed)
    check('read_vol_surface_fit_definition echoes transportWingRule (null for v1, model_continuation_v1 for v2)',
          fit_def_v1['definition']['transportWingRule'] is None and fit_def_v2['definition']['transportWingRule'] == 'model_continuation_v1',
          (fit_def_v1['definition'], fit_def_v2['definition']))

    # 5. Bind product to v1 (null wing rule), verify readers echo null, then test sticky_moneyness_model_v1 refusal!
    ctx_b1 = capture('approver')
    bind_v1 = json.loads(as_user('approver', f"SELECT security.record_vol_surface_binding('{catalog}','{ctx_b1}','{frame_at}'::timestamptz,"
        f"{jlit({'requestId': str(uuid4()), 'product': product_on, 'expectedRevision': 0, 'definition': {'id': pre_def_id, 'version': 1}, 'effectiveAt': None, 'reason': 'Bind v1 null wing'})})::text;"))
    check('record_vol_surface_binding echoes null transportWingRule for v1', bind_v1['definition']['transportWingRule'] is None, bind_v1)

    ctx_r1 = capture('risk')
    connected_market = [{'revisionId': rev_id, 'manifestId': 'c' * 64, 'sourceExecutionConvention': 'contract_lot_execution_pnl_v2', 'recipes': [], 'samples': []}]
    def base_policy(scenario_policy='vol_surface_bound_v1'):
        return {
            'curveNumericalPolicy': 'exact_18_fractional_abs_lt_1e24_v1',
            'riskNumericalPolicy': 'exact_rational_portfolio_repricing_v1',
            'futuresConvention': 'contract_lot_execution_pnl_v2',
            'swapConvention': 'independent_side_financial_swap_v2',
            'rateNumericalPolicy': 'rate_curve_lattice30_to_even_18_v1',
            'discountInterpolationPolicy': 'log_discount_geometric_root_to_even_18_v1',
            'bumpConvention': 'absolute_quote_v1', 'bumpBasis': 'trading_tick', 'bumpTicks': 1,
            'futuresOptions': {'numericalPolicy': CRR, 'scenarioPolicy': scenario_policy,
                               'observationRole': 'daily_settlement', 'calibrationFallback': 'option_settlement_at_intrinsic_v1'},
        }

    target_on = {'definitionRevisionId': rev_id, 'product': product_on}
    vol_bump_on = [{'target': target_on, 'basis': 'absolute', 'size': '0.01', 'convention': 'absolute_annualized_volatility_symmetric_v1'}]

    def build_job(ctx, binding_id, binding_rev, def_ver, surf_id, *, scenario_policy='vol_surface_bound_v1', req_extra=None, option_cals=None):
        frame_id = str(uuid4())
        req = {
            'context': {'knowledgeMode': 'retained', 'contextId': ctx, 'snapshotId': frame_id, 'convention': 'trading_workspace_v1'},
            'bookIds': [book_id], 'portfolioIds': [], 'bumps': [], 'stress': [],
            'volatilityBumps': vol_bump_on if scenario_policy == 'vol_surface_bound_v1' and not (req_extra and any(k in req_extra for k in ('parametric', 'historical', 'monteCarlo', 'economic', 'joint'))) else None,
            'convention': 'portfolio_instrument_repricing_v1',
            'numericalPolicy': 'exact_rational_portfolio_repricing_v1',
            'pricingPolicy': base_policy(scenario_policy),
            'detail': 'holdings', 'engineVersion': 'engine_v1',
            **(req_extra or {}),
        }
        if req['volatilityBumps'] is None:
            del req['volatilityBumps']
        frame = {
            'id': frame_id, 'name': 'Synthetic sticky job frame', 'contextId': ctx, 'at': frame_at, 'businessDate': day,
            'sourceInputs': None, 'resolvesLatestCorrection': False,
            'source': {'definitionRevisionId': rev_id, 'referenceCatalogId': ref_catalog, 'referenceRevisionId': ref_revision},
            'observationIds': all_pins, 'curveContracts': frame_spec['curveContracts'], 'frozenObservationIds': [],
            'supplementalMarkets': {}, 'swapMarketSelections': {}, 'connectedMarkets': connected_market,
            'scenarioAxes': [], 'excludedPositions': [], 'optionCalibrations': option_cals or [],
            'ppaReadContexts': [], 'scope': {'bookIds': [book_id], 'portfolioIds': []},
        }
        if scenario_policy == 'vol_surface_bound_v1':
            frame['volSurfaceBindings'] = [{
                'definitionRevisionId': rev_id, 'product': product_on, 'bindingId': binding_id, 'bindingRevision': binding_rev,
                'definitionId': pre_def_id, 'definitionVersion': def_ver, 'surfaceRevisionId': surf_id,
                'model': MODEL, 'solverPolicy': CRR,
            }]
        return req, frame

    def submit(ctx, req, frame, expect_error=None):
        stmt = f"risk.submit('{catalog}','{uuid4()}','{ctx}','{rev_id}','{frame_at}'::timestamptz,{jlit(req)},{jlit(frame)})"
        if expect_error is None:
            return json.loads(as_user('risk', bound(ctx) + f"SELECT {stmt}::text;"))
        as_user('risk', bound(ctx) + rejection(f"PERFORM {stmt}", expect_error), end='ROLLBACK')
        return None

    # Invalid volatilityDynamics refused with vol_dynamics.
    for bad_dyn in ['sticky_delta_v1', '', 42]:
        req, frm = build_job(ctx_r1, bind_v1['id'], 1, 1, surf_v1_id, req_extra={'volatilityDynamics': bad_dyn})
        submit(ctx_r1, req, frm, expect_error='vol_dynamics')
    check('invalid volatilityDynamics refused with vol_dynamics', True)

    # volatilityDynamics outside vol_surface_bound_v1 refused with vol_dynamics_policy.
    req_held, frm_held = build_job(ctx_r1, bind_v1['id'], 1, 1, surf_v1_id,
                                   scenario_policy='option_implied_volatility_held_v1',
                                   req_extra={'volatilityDynamics': 'sticky_moneyness_model_v1', 'bumps': []})
    submit(ctx_r1, req_held, frm_held, expect_error='vol_dynamics_policy')
    check('volatilityDynamics under option_implied_volatility_held_v1 refused with vol_dynamics_policy', True)

    # volatilityDynamics on parametric/historical/monteCarlo refused with vol_dynamics_policy.
    for stat_key, stat_val in [('parametric', {'policy': {}}), ('historical', {'factors': []}), ('monteCarlo', {'factors': []})]:
        req_s, frm_s = build_job(ctx_r1, bind_v1['id'], 1, 1, surf_v1_id,
                                 req_extra={'volatilityDynamics': 'sticky_moneyness_model_v1', stat_key: stat_val})
        submit(ctx_r1, req_s, frm_s, expect_error='vol_dynamics_policy')
    check('volatilityDynamics on parametric/historical/monteCarlo refused with vol_dynamics_policy', True)

    # sticky_moneyness_model_v1 against v1 (transport_wing_rule IS NULL) refused with vol_dynamics_wing_rule_missing!
    req_missing_wing, frm_missing_wing = build_job(ctx_r1, bind_v1['id'], 1, 1, surf_v1_id,
                                                   req_extra={'volatilityDynamics': 'sticky_moneyness_model_v1'})
    submit(ctx_r1, req_missing_wing, frm_missing_wing, expect_error='vol_dynamics_wing_rule_missing')
    check('sticky_moneyness_model_v1 against null-wing definition refused with vol_dynamics_wing_rule_missing', True)

    # sticky_strike_v1 against v1 (null wing rule) SUCCEEDS!
    req_ss_v1, frm_ss_v1 = build_job(ctx_r1, bind_v1['id'], 1, 1, surf_v1_id, req_extra={'volatilityDynamics': 'sticky_strike_v1'})
    job_ss_v1 = submit(ctx_r1, req_ss_v1, frm_ss_v1)
    check('sticky_strike_v1 succeeds against null-wing v1 definition and echoes volatilityDynamics in summary',
          job_ss_v1.get('volatilityDynamics') == 'sticky_strike_v1', job_ss_v1)

    # 6. Bind product to v2 (transport_wing_rule = model_continuation_v1), verify readers echo transportWingRule!
    ctx_b2 = capture('approver')
    bind_v2 = json.loads(as_user('approver', f"SELECT security.record_vol_surface_binding('{catalog}','{ctx_b2}','{frame_at}'::timestamptz,"
        f"{jlit({'requestId': str(uuid4()), 'product': product_on, 'expectedRevision': 1, 'definition': {'id': pre_def_id, 'version': 2}, 'effectiveAt': frame_at, 'reason': 'Bind v2 model_continuation_v1'})})::text;"))
    ctx_r2 = capture('risk')
    read_bind = json.loads(as_user('risk', f"SELECT security.read_vol_surface_bindings('{catalog}','{ctx_r2}','{frame_at}'::timestamptz,{jlit([product_on])})::text;"))
    bound_surf = json.loads(as_user('risk', bound(ctx_r2) +
        f"SELECT security.read_bound_vol_surface('{catalog}','{rev_id}',{jlit(product_on)},'{day}'::date,NULL::uuid,'{frame_at}'::timestamptz,"
        f"ARRAY[{','.join(literal(p) for p in all_pins)}]::uuid[],'{pre_def_id}',2)::text;"))
    read_surf = json.loads(as_user('trader', bound(ctx_r2) +
        f"SELECT security.read_vol_surface('{catalog}','{rev_id}',{jlit(product_on)},'{day}'::date,'{MODEL}',NULL::uuid,'{frame_at}'::timestamptz,"
        f"ARRAY[{','.join(literal(p) for p in all_pins)}]::uuid[],'{pre_def_id}',2)::text;"))
    lib_surf = json.loads(as_user('trader', bound(ctx_r2) +
        f"SELECT security.vol_surface_library('{catalog}','{rev_id}','{ref_catalog}','{ref_revision}','nymex_on','{MODEL}',NULL::uuid,'{frame_at}'::timestamptz,"
        f"ARRAY[{','.join(literal(p) for p in all_pins)}]::uuid[],0,10,'{pre_def_id}',2)::text;"))
    check('binding, bound-surface, surface read, and library all echo transportWingRule=model_continuation_v1',
          bind_v2['definition']['transportWingRule'] == 'model_continuation_v1'
          and read_bind[0]['selected']['definition']['transportWingRule'] == 'model_continuation_v1'
          and bound_surf['transportWingRule'] == 'model_continuation_v1'
          and bound_surf['surfaceDefinition']['transportWingRule'] == 'model_continuation_v1'
          and read_surf['surfaceDefinition']['transportWingRule'] == 'model_continuation_v1'
          and lib_surf['surfaces'][0]['surfaceDefinition']['transportWingRule'] == 'model_continuation_v1',
          (bound_surf.get('transportWingRule'), read_surf['surfaceDefinition'], lib_surf['surfaces'][0]['surfaceDefinition']))

    # 7. Gap expiry solved option under sticky_moneyness_model_v1 is refused with vol_dynamics_unfitted at SQL admission!
    cal_gap = [{'instrumentId': str(uuid4()), 'series': {'revision': {'catalogId': ref_catalog, 'revisionId': ref_revision}, 'code': 'on_gap_call'},
                'numericalPolicy': CRR, 'scenarioPolicy': 'vol_surface_bound_v1', 'baseFutures': '3.3', 'settlement': '0.1',
                'discountToExpiry': '1', 'mode': 'solved', 'volatility': '0.4',
                'surface': {'bindingId': bind_v2['id'], 'definitionId': pre_def_id, 'definitionVersion': 2, 'surfaceRevisionId': surf_v2_id}}]
    req_gap, frm_gap = build_job(ctx_r2, bind_v2['id'], 2, 2, surf_v2_id,
                                 req_extra={'volatilityDynamics': 'sticky_moneyness_model_v1'}, option_cals=cal_gap)
    submit(ctx_r2, req_gap, frm_gap, expect_error='vol_dynamics_unfitted')
    check('sticky_moneyness_model_v1 with solved option on gap expiry refused with vol_dynamics_unfitted', True)

    # 7b. F2: missing/malformed/unpinned optionCalibrations refused with risk_job_input (cannot bypass gap-expiry check).
    req_no_cals, frm_no_cals = build_job(ctx_r2, bind_v2['id'], 2, 2, surf_v2_id, req_extra={'volatilityDynamics': 'sticky_moneyness_model_v1'})
    frm_no_cals.pop('optionCalibrations', None)
    submit(ctx_r2, req_no_cals, frm_no_cals, expect_error='risk_job_input')
    cal_null_surf = [{**cal_gap[0], 'surface': None}]
    req_ns, frm_ns = build_job(ctx_r2, bind_v2['id'], 2, 2, surf_v2_id, req_extra={'volatilityDynamics': 'sticky_moneyness_model_v1'}, option_cals=cal_null_surf)
    submit(ctx_r2, req_ns, frm_ns, expect_error='risk_job_input')
    cal_bad_uuid = [{**cal_gap[0], 'surface': {'surfaceRevisionId': 'not-a-uuid'}}]
    req_bu, frm_bu = build_job(ctx_r2, bind_v2['id'], 2, 2, surf_v2_id, req_extra={'volatilityDynamics': 'sticky_moneyness_model_v1'}, option_cals=cal_bad_uuid)
    submit(ctx_r2, req_bu, frm_bu, expect_error='risk_job_input')
    cal_unpinned = [{**cal_gap[0], 'surface': {'surfaceRevisionId': str(uuid4())}}]
    req_up, frm_up = build_job(ctx_r2, bind_v2['id'], 2, 2, surf_v2_id, req_extra={'volatilityDynamics': 'sticky_moneyness_model_v1'}, option_cals=cal_unpinned)
    submit(ctx_r2, req_up, frm_up, expect_error='risk_job_input')
    check('missing, null, non-UUID, and unpinned optionCalibrations surfaceRevisionId refused with risk_job_input (F2)', True)

    # 8. Fitted expiry solved option under sticky_moneyness_model_v1 submits cleanly, echoes in summary, and worker reader echoes transportWingRule!
    cal_fitted = [{'instrumentId': str(uuid4()), 'series': {'revision': {'catalogId': ref_catalog, 'revisionId': ref_revision}, 'code': 'on_fitted_call'},
                   'numericalPolicy': CRR, 'scenarioPolicy': 'vol_surface_bound_v1', 'baseFutures': '3.2', 'settlement': '0.1',
                   'discountToExpiry': '1', 'mode': 'solved', 'volatility': '0.4',
                   'surface': {'bindingId': bind_v2['id'], 'definitionId': pre_def_id, 'definitionVersion': 2, 'surfaceRevisionId': surf_v2_id}}]
    req_ok, frm_ok = build_job(ctx_r2, bind_v2['id'], 2, 2, surf_v2_id,
                               req_extra={'volatilityDynamics': 'sticky_moneyness_model_v1'}, option_cals=cal_fitted)
    job_sm = submit(ctx_r2, req_ok, frm_ok)
    check('sticky_moneyness_model_v1 job submits cleanly and summary echoes volatilityDynamics',
          job_sm.get('volatilityDynamics') == 'sticky_moneyness_model_v1', job_sm)

    # Claim the earlier sticky_strike job and finish it, then claim the sticky_moneyness job and verify worker reader!
    c1 = json.loads(as_worker("SELECT risk.claim(60,'engine_v1')::text;"))
    w1 = json.loads(as_worker(f"SELECT risk.read_job_vol_surfaces('{c1['jobId']}','{c1['leaseToken']}')::text;"))
    as_worker(f"SELECT risk.finish('{c1['jobId']}','{c1['leaseToken']}',NULL,'cancelled');")
    c2 = json.loads(as_worker("SELECT risk.claim(60,'engine_v1')::text;"))
    w2 = json.loads(as_worker(f"SELECT risk.read_job_vol_surfaces('{c2['jobId']}','{c2['leaseToken']}')::text;"))
    check('worker risk.read_job_vol_surfaces echoes transportWingRule (null for v1, model_continuation_v1 for v2)',
          w1[0]['transportWingRule'] is None and w2[0]['transportWingRule'] == 'model_continuation_v1', (w1[0]['transportWingRule'], w2[0]['transportWingRule']))

    print('All 0473 sticky moneyness DB checks passed.', flush=True)
finally:
    if startup_attempted:
        subprocess.run([str(PG / 'pg_ctl'), '-D', str(data), '-m', 'immediate', 'stop'], capture_output=True, env=env)
    if (owned / '.check-owned').exists() and (owned / '.check-owned').read_text() == marker:
        shutil.rmtree(owned, ignore_errors=True)
