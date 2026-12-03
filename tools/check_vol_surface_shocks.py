#!/usr/bin/env python3
"""Native PostgreSQL 19 qualification for D512 Increment 4 (D518): relative default volatility shocks (0, 0.5),
fit sensitivity basis parity, portfolio volatilityBumps/volatilityStress job admission & pinning, and relative
joint scenario volatility shifts."""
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
MIGRATION = '0470_vol_surface_shocks.sql'

parser = argparse.ArgumentParser(description='Qualify 0470 volatility surface shocks and relative shock defaults.')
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
owned = Path(tempfile.mkdtemp(prefix='openetrm-vol-shocks-', dir='/tmp')).resolve()
data = owned / 'data'
marker = str(uuid4())
(owned / '.check-owned').write_text(marker)
port = '55469'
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
        f"SELECT id||'|'||series_id FROM market_data.observations "
        f"WHERE(catalog_id,definition_revision_id,observed_at)=('{catalog}','{rev_id}','{frame_at}') ORDER BY id LIMIT 2;").splitlines()]
    pins = [obs_rows[0][0], obs_rows[1][0]]
    book_id = query(f"SELECT id FROM trading.books WHERE catalog_id='{catalog}' ORDER BY id LIMIT 1;")
    trader_id = query(f"SELECT principal_id FROM security.identity_bindings WHERE issuer='{issuer}' AND subject='trader';")

    worker_login = 'preview_risk_worker'
    provision_worker(query, manifest, worker_login)
    fitter_role, fitter_grant = str(uuid4()), str(uuid4())
    query(f"INSERT INTO security.roles VALUES('{fitter_role}','synthetic_vol_shock_fitter','Synthetic vol shock fitter');"
          f"INSERT INTO security.role_permissions VALUES('{fitter_role}','PublishMarketData');"
          f"INSERT INTO security.role_grants VALUES('{fitter_grant}','{trader_id}','{fitter_role}','{tenant}','{workspace}',clock_timestamp(),'9999-12-31',false);")

    def as_user(subject, sql, end='COMMIT'):
        token = query(f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
                      f"'{issuer}','{subject}','human_interactive','{tenant}','{workspace}',NULL,'preview_runtime',60);")
        return query(f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{token}');{sql}{end};")

    def as_worker(sql):
        return query(f"SET SESSION AUTHORIZATION {worker_login};BEGIN;{sql}COMMIT;")

    def capture(subject='approver', effective_day=day):
        return as_user(subject, f"SELECT security.resolve_operation_context('{catalog}','{effective_day}',NULL);")

    def bound(ctx):
        return f"SELECT security.use_market_context('{catalog}','{ctx}');SELECT security.use_trading_context('{catalog}','{frame_at}');"

    def publish_def(code, name, product, shock_default):
        save = json.loads(as_user('editor',
            f"SELECT security.save_vol_surface_definition('{catalog}',{jlit({'requestId': str(uuid4()), 'definition': {'code': code, 'name': name, 'product': product, 'model': MODEL, 'solverPolicy': CRR}, 'id': None, 'version': None, 'generation': None, 'expectedState': None})})::text;"))
        pub = json.loads(as_user('approver',
            f"SELECT security.publish_vol_surface_definition('{catalog}',{jlit({'requestId': str(uuid4()), 'id': save['id'], 'version': save['version'], 'generation': save['generation'], 'shockDefault': shock_default})})::text;"))
        return save['id'], save['version'], pub

    # 1. Publish definition with relative start default (0.05) and verify boundary validation.
    rel_def_id, rel_def_ver, rel_pub = publish_def('on_rel_quad', 'ON Relative Quad', product_on, {'basis': 'relative', 'amount': '0.05'})
    check('publish_vol_surface_definition admits relative default shock 0.05',
          rel_pub['shockDefault']['default'] == {'basis': 'relative', 'amount': '0.05'}, rel_pub)

    # Reject relative boundaries: 0, -0.05, 0.5, 0.6, odd 18th place, unknown basis.
    owner = {'catalogId': catalog, 'definitionId': rel_def_id, 'version': rel_def_ver}
    ctx1 = capture('approver')
    for bad in [{'basis': 'relative', 'amount': '0'}, {'basis': 'relative', 'amount': '-0.05'},
                {'basis': 'relative', 'amount': '0.5'}, {'basis': 'relative', 'amount': '0.6'},
                {'basis': 'relative', 'amount': '0.000000000000000001'}, {'basis': 'trading_ticks', 'amount': '0.01'}]:
        cmd = {'requestId': str(uuid4()), 'owner': owner, 'expectedRevision': 1, 'default': bad,
               'effectiveAt': frame_at, 'reason': 'Bad shock'}
        as_user('approver', rejection(
            f"PERFORM security.record_vol_surface_shock_default('{catalog}','{ctx1}','{frame_at}'::timestamptz,{jlit(cmd)})",
            'vol_surface_shock_default_input'), end='ROLLBACK')
    check('record_vol_surface_shock_default refuses relative boundaries and unknown basis', True)

    # Record valid max relative (0.499999999999999998), restore 0.05 relative, then switch to absolute 0.02 at later date.
    later_at = (at_dt + timedelta(days=1)).isoformat().replace('+00:00', 'Z')
    rec2 = json.loads(as_user('approver',
        f"SELECT security.record_vol_surface_shock_default('{catalog}','{ctx1}','{frame_at}'::timestamptz,"
        f"{jlit({'requestId': str(uuid4()), 'owner': owner, 'expectedRevision': 1, 'default': {'basis': 'relative', 'amount': '0.499999999999999998'}, 'effectiveAt': frame_at, 'reason': 'Max valid relative'})})::text;"))
    check('record_vol_surface_shock_default accepts 0.499999999999999998 relative',
          rec2['revision'] == 2 and rec2['default'] == {'basis': 'relative', 'amount': '0.499999999999999998'}, rec2)

    ctx2 = capture('approver')
    rec3 = json.loads(as_user('approver',
        f"SELECT security.record_vol_surface_shock_default('{catalog}','{ctx2}','{frame_at}'::timestamptz,"
        f"{jlit({'requestId': str(uuid4()), 'owner': owner, 'expectedRevision': 2, 'default': {'basis': 'relative', 'amount': '0.05'}, 'effectiveAt': frame_at, 'reason': 'Restore 5% relative'})})::text;"))
    ctx3 = capture('approver')
    rec4 = json.loads(as_user('approver',
        f"SELECT security.record_vol_surface_shock_default('{catalog}','{ctx3}','{frame_at}'::timestamptz,"
        f"{jlit({'requestId': str(uuid4()), 'owner': owner, 'expectedRevision': 3, 'default': {'basis': 'absolute', 'amount': '0.02'}, 'effectiveAt': later_at, 'reason': 'Switch to absolute later'})})::text;"))
    check('dated revisions switch cleanly between relative and absolute',
          rec3['revision'] == 3 and rec4['revision'] == 4 and rec4['default']['basis'] == 'absolute')

    # Direct CHECK constraint refuses relative >= 0.5.
    bad_insert = f"INSERT INTO market_data.vol_surface_shock_defaults VALUES('{catalog}','{uuid4()}','{rel_def_id}',{rel_def_ver},99,'{rec4['id']}','relative',0.5,'{later_at}',999999,'{trader_id}','{uuid4()}','direct')"
    query("BEGIN;" + rejection(bad_insert, None, '23514') + "ROLLBACK;")
    check('table CHECK constraint directly rejects relative >= 0.5', True)

    # 2. Surface fit admission + worker read + finish basis parity.
    frame_spec = next(f for f in manifest['frames'] if f['at'].startswith('2026-10-16'))
    all_pins = list(dict.fromkeys(list(frame_spec['observationIds']) + pins))
    def fit_frame_doc(ctx):
        return {'id': str(uuid4()), 'name': 'Synthetic shock fit frame', 'contextId': ctx, 'at': frame_at, 'businessDate': day,
                'sourceInputs': None, 'resolvesLatestCorrection': False,
                'source': {'definitionRevisionId': rev_id, 'referenceCatalogId': ref_catalog, 'referenceRevisionId': ref_revision},
                'observationIds': all_pins, 'curveContracts': frame_spec['curveContracts'], 'frozenObservationIds': []}

    def fit_req(basis, amount, sens_basis='__same__'):
        sens = {'policy': 'option_sensitivities_layers_v1', 'volatilityBump': amount}
        if sens_basis == '__same__':
            sens['volatilityBumpBasis'] = basis
        elif sens_basis is not None:
            sens['volatilityBumpBasis'] = sens_basis
        return {
            'convention': 'vol_surface_fit_v1', 'engineVersion': 'engine_v1', 'product': product_on,
            'businessDate': day, 'model': MODEL, 'solverPolicy': CRR,
            'futuresConvention': 'contract_lot_execution_pnl_v2',
            'sensitivities': sens,
            'surfaceDefinition': {'id': rel_def_id, 'version': rel_def_ver},
            'shockDefault': {'id': rec3['id'], 'revision': 3, 'basis': basis, 'amount': amount},
        }

    # Omitting volatilityBumpBasis or passing 'absolute' against a relative active shock default is refused!
    ctx_t = capture('trader')
    for bad_basis in [None, 'absolute', 'unknown']:
        as_user('trader', bound(ctx_t) + rejection(
            f"PERFORM risk.submit_vol_surface_fit('{catalog}','{uuid4()}','{ctx_t}','{rev_id}','{frame_at}'::timestamptz,"
            f"{jlit(fit_req('relative', '0.05', bad_basis))},{jlit(fit_frame_doc(ctx_t))})",
            'vol_surface_shock_default_mismatch'), end='ROLLBACK')
    check('submit_vol_surface_fit refuses missing, absolute or unknown volatilityBumpBasis against relative default', True)

    # Valid relative fit submits, worker reads relative basis, refuses mismatched surface basis on finish, and succeeds with matching basis!
    fit_job = json.loads(as_user('trader', bound(ctx_t)
        + f"SELECT risk.submit_vol_surface_fit('{catalog}','{uuid4()}','{ctx_t}','{rev_id}','{frame_at}'::timestamptz,"
        + f"{jlit(fit_req('relative', '0.05'))},{jlit(fit_frame_doc(ctx_t))})::text;"))
    claimed = json.loads(as_worker("SELECT risk.claim(60,'engine_v1')::text;"))
    job_id, lease = claimed['jobId'], claimed['leaseToken']
    pinned_def = json.loads(as_worker(f"SELECT risk.read_vol_surface_fit_definition('{job_id}','{lease}')::text;"))
    check('worker read_vol_surface_fit_definition returns relative shockDefault',
          pinned_def['shockDefault']['basis'] == 'relative' and pinned_def['shockDefault']['amount'] == '0.05', pinned_def)

    bad_surf = {'modelId': MODEL, 'strikeAxis': [], 'sensitivities': {'policy': 'option_sensitivities_layers_v1', 'volatilityBump': '0.05', 'volatilityBumpBasis': 'absolute'},
                'surfaceDefinition': {'id': rel_def_id, 'version': rel_def_ver, 'code': 'on_rel_quad', 'name': 'ON Relative Quad'},
                'shockDefault': {'revisionId': rec3['id'], 'revision': 3, 'basis': 'relative', 'amount': '0.05'}, 'expiries': [], 'series': []}
    bad_surf_no_basis = {'modelId': MODEL, 'strikeAxis': [], 'sensitivities': {'policy': 'option_sensitivities_layers_v1', 'volatilityBump': '0.05'},
                         'surfaceDefinition': {'id': rel_def_id, 'version': rel_def_ver, 'code': 'on_rel_quad', 'name': 'ON Relative Quad'},
                         'shockDefault': {'revisionId': rec3['id'], 'revision': 3, 'basis': 'relative', 'amount': '0.05'}, 'expiries': [], 'series': []}
    bad_surf_shock_basis = {'modelId': MODEL, 'strikeAxis': [], 'sensitivities': {'policy': 'option_sensitivities_layers_v1', 'volatilityBump': '0.05', 'volatilityBumpBasis': 'relative'},
                            'surfaceDefinition': {'id': rel_def_id, 'version': rel_def_ver, 'code': 'on_rel_quad', 'name': 'ON Relative Quad'},
                            'shockDefault': {'revisionId': rec3['id'], 'revision': 3, 'basis': 'absolute', 'amount': '0.05'}, 'expiries': [], 'series': []}
    measures = {'series': 0, 'solves': 0, 'elapsedMs': 1, 'analyticsTreePrices': 0, 'analyticsMs': 1}
    pins_arr = 'ARRAY[' + ','.join(literal(p) for p in pins) + ']::uuid[]'
    for bad_s in [bad_surf, bad_surf_no_basis, bad_surf_shock_basis]:
        as_worker(rejection(f"PERFORM risk.finish_vol_surface_fit('{job_id}','{lease}',{pins_arr},{jlit(bad_s)},{literal(digest(bad_s))},{jlit(measures)})", 'vol_surface_input'))
    check('finish_vol_surface_fit refuses surface JSON with missing or mismatched volatilityBumpBasis / shockDefault.basis', True)

    good_surf = {'modelId': MODEL, 'strikeAxis': [], 'sensitivities': {'policy': 'option_sensitivities_layers_v1', 'volatilityBump': '0.05', 'volatilityBumpBasis': 'relative'},
                 'surfaceDefinition': {'id': rel_def_id, 'version': rel_def_ver, 'code': 'on_rel_quad', 'name': 'ON Relative Quad'},
                 'shockDefault': {'revisionId': rec3['id'], 'revision': 3, 'basis': 'relative', 'amount': '0.05'}, 'expiries': [], 'series': []}
    done = as_worker(f"SELECT risk.finish_vol_surface_fit('{job_id}','{lease}',{pins_arr},{jlit(good_surf)},{literal(digest(good_surf))},{jlit(measures)});")
    check('finish_vol_surface_fit completes and records relative-basis surface', done == 'completed', done)
    surf_rev_id = query(f"SELECT id FROM trading.vol_surface_revisions WHERE(catalog_id,surface_definition_id,surface_definition_version)=('{catalog}','{rel_def_id}',{rel_def_ver}) LIMIT 1;")

    # Bind nymex_on to rel_def_id v1 so we can submit vol_surface_bound_v1 portfolio risk jobs!
    ctx_b = capture('approver')
    bind_res = json.loads(as_user('approver',
        f"SELECT security.record_vol_surface_binding('{catalog}','{ctx_b}','{frame_at}'::timestamptz,"
        f"{jlit({'requestId': str(uuid4()), 'product': product_on, 'expectedRevision': 0, 'definition': {'id': rel_def_id, 'version': rel_def_ver}, 'effectiveAt': None, 'reason': 'Bind relative surface'})})::text;"))
    binding_id = bind_res['id']

    # 3. Portfolio risk job admission for volatilityBumps, volatilityStress, and relative joint volatility shifts.
    target_on = {'definitionRevisionId': rev_id, 'product': product_on}
    target_lo = {'definitionRevisionId': rev_id, 'product': product_lo}
    pinned_binding = {'definitionRevisionId': rev_id, 'product': product_on, 'bindingId': binding_id, 'bindingRevision': 1,
                      'definitionId': rel_def_id, 'definitionVersion': rel_def_ver, 'surfaceRevisionId': surf_rev_id,
                      'model': MODEL, 'solverPolicy': CRR}
    connected_market = [{'revisionId': rev_id, 'manifestId': 'b' * 64, 'sourceExecutionConvention': 'contract_lot_execution_pnl_v2',
                         'recipes': [], 'samples': []}]

    def base_policy(scenario_policy='vol_surface_bound_v1'):
        return {
            'curveNumericalPolicy': 'exact_18_fractional_abs_lt_1e24_v1',
            'riskNumericalPolicy': 'exact_rational_portfolio_repricing_v1',
            'futuresConvention': 'contract_lot_execution_pnl_v2',
            'swapConvention': 'independent_side_financial_swap_v2',
            'rateNumericalPolicy': 'rate_curve_lattice30_to_even_18_v1',
            'discountInterpolationPolicy': 'log_discount_geometric_root_to_even_18_v1',
            'bumpConvention': 'absolute_quote_v1',
            'bumpBasis': 'trading_tick',
            'bumpTicks': 1,
            'futuresOptions': {
                'numericalPolicy': CRR,
                'scenarioPolicy': scenario_policy,
                'observationRole': 'daily_settlement',
                'calibrationFallback': 'option_settlement_at_intrinsic_v1',
            },
        }

    ctx_r = capture('risk')
    def submit_portfolio(req_extra, scenario_policy='vol_surface_bound_v1', include_bindings=True):
        frame_id = str(uuid4())
        req = {
            'context': {'knowledgeMode': 'retained', 'contextId': ctx_r, 'snapshotId': frame_id, 'convention': 'trading_workspace_v1'},
            'bookIds': [book_id], 'portfolioIds': [], 'bumps': [], 'stress': [],
            'convention': 'portfolio_instrument_repricing_v1',
            'numericalPolicy': 'exact_rational_portfolio_repricing_v1',
            'pricingPolicy': base_policy(scenario_policy),
            'detail': 'holdings', 'engineVersion': 'engine_v1',
            **req_extra,
        }
        frame = {
            'id': frame_id, 'name': 'Synthetic vol shock risk frame', 'contextId': ctx_r, 'at': frame_at, 'businessDate': day,
            'sourceInputs': None, 'resolvesLatestCorrection': False,
            'source': {'definitionRevisionId': rev_id, 'referenceCatalogId': ref_catalog, 'referenceRevisionId': ref_revision},
            'observationIds': all_pins, 'curveContracts': frame_spec['curveContracts'], 'frozenObservationIds': [],
            'supplementalMarkets': {}, 'swapMarketSelections': {}, 'connectedMarkets': connected_market,
            'scenarioAxes': [], 'excludedPositions': [], 'optionCalibrations': [],
            'ppaReadContexts': [], 'scope': {'bookIds': [book_id], 'portfolioIds': []},
        }
        if include_bindings and scenario_policy == 'vol_surface_bound_v1':
            frame['volSurfaceBindings'] = [pinned_binding]
        return req, frame

    def run_submit(req, frame, expect_error=None):
        op = str(uuid4())
        stmt = f"risk.submit('{catalog}','{op}','{ctx_r}','{rev_id}','{frame_at}'::timestamptz,{jlit(req)},{jlit(frame)})"
        if expect_error is None:
            return json.loads(as_user('risk', bound(ctx_r) + f"SELECT {stmt}::text;"))
        as_user('risk', bound(ctx_r) + rejection(f"PERFORM {stmt}", expect_error), end='ROLLBACK')
        return None

    # Vol-only run with BOTH absolute and relative bumps on the same bound surface + sequential vol stresses!
    req_ok, frame_ok = submit_portfolio({
        'volatilityBumps': [
            {'target': target_on, 'basis': 'absolute', 'size': '0.01', 'convention': 'absolute_annualized_volatility_symmetric_v1'},
            {'target': target_on, 'basis': 'relative', 'size': '0.05', 'convention': 'relative_annualized_volatility_symmetric_v1'},
        ],
        'volatilityStress': [
            {'target': target_on, 'size': '0.02', 'convention': 'absolute_annualized_volatility_parent_additive_v1'},
            {'target': target_on, 'size': '0.1', 'convention': 'relative_annualized_volatility_parent_multiplicative_v1'},
        ],
    })
    vol_job = run_submit(req_ok, frame_ok)
    check('vol-only portfolio risk job admits absolute+relative volatilityBumps, sequential volatilityStress, and reports shocks=2 in risk.summary',
          vol_job['state'] == 'queued' and vol_job['shocks'] == 2, vol_job)

    # M5: Explicit JSON null volatilityBumpBasis must be rejected even against an absolute active shock default!
    abs_def_id, abs_def_ver, abs_pub = publish_def('on_abs_null_test', 'ON Abs Null Test', product_on, {'basis': 'absolute', 'amount': '0.01'})
    ctx_t_abs = capture('trader')
    null_basis_req = {
        'convention': 'vol_surface_fit_v1', 'engineVersion': 'engine_v1', 'product': product_on,
        'businessDate': day, 'model': MODEL, 'solverPolicy': CRR,
        'futuresConvention': 'contract_lot_execution_pnl_v2',
        'sensitivities': {'policy': 'option_sensitivities_layers_v1', 'volatilityBump': '0.01', 'volatilityBumpBasis': None},
        'surfaceDefinition': {'id': abs_def_id, 'version': abs_def_ver},
        'shockDefault': {'id': abs_pub['shockDefault']['id'], 'revision': 1, 'basis': 'absolute', 'amount': '0.01'},
    }
    as_user('trader', bound(ctx_t_abs) + rejection(
        f"PERFORM risk.submit_vol_surface_fit('{catalog}','{uuid4()}','{ctx_t_abs}','{rev_id}','{frame_at}'::timestamptz,"
        f"{jlit(null_basis_req)},{jlit(fit_frame_doc(ctx_t_abs))})",
        'vol_surface_shock_default_mismatch'), end='ROLLBACK')
    check('submit_vol_surface_fit refuses explicit JSON null volatilityBumpBasis even against absolute default', True)

    # Refused under option_implied_volatility_held_v1!
    req_held, frame_held = submit_portfolio({
        'volatilityBumps': [{'target': target_on, 'basis': 'absolute', 'size': '0.01', 'convention': 'absolute_annualized_volatility_symmetric_v1'}],
    }, scenario_policy='option_implied_volatility_held_v1', include_bindings=False)
    run_submit(req_held, frame_held, expect_error='vol_surface_shock_policy')
    check('volatilityBumps refused under option_implied_volatility_held_v1 (vol_surface_shock_policy)', True)

    req_held_s, frame_held_s = submit_portfolio({
        'volatilityStress': [{'target': target_on, 'size': '0.05', 'convention': 'absolute_annualized_volatility_parent_additive_v1'}],
    }, scenario_policy='option_implied_volatility_held_v1', include_bindings=False)
    run_submit(req_held_s, frame_held_s, expect_error='vol_surface_shock_policy')
    check('volatilityStress refused under option_implied_volatility_held_v1 (vol_surface_shock_policy)', True)

    # Duplicate (target, basis) refused!
    req_dup, frame_dup = submit_portfolio({
        'volatilityBumps': [
            {'target': target_on, 'basis': 'absolute', 'size': '0.01', 'convention': 'absolute_annualized_volatility_symmetric_v1'},
            {'target': target_on, 'basis': 'absolute', 'size': '0.02', 'convention': 'absolute_annualized_volatility_symmetric_v1'},
        ],
    })
    run_submit(req_dup, frame_dup, expect_error='risk_axis_input')
    check('duplicate (surface, basis) in volatilityBumps refused', True)

    # Size >= 1, mismatched convention, relative stress <= -1, missing/null convention (H1), and unbound surface target all refused!
    for bad_extra, code in [
        ({'volatilityBumps': [{'target': target_on, 'basis': 'relative', 'size': '1', 'convention': 'relative_annualized_volatility_symmetric_v1'}]}, 'risk_axis_input'),
        ({'volatilityBumps': [{'target': target_on, 'basis': 'relative', 'size': '0.05', 'convention': 'absolute_annualized_volatility_symmetric_v1'}]}, 'risk_axis_input'),
        ({'volatilityBumps': [{'target': target_on, 'basis': 'absolute', 'size': '0.01', 'convention': 'absolute_annualized_volatility_symmetric_v1'}],
          'volatilityStress': [{'target': target_on, 'size': '-1', 'convention': 'relative_annualized_volatility_parent_multiplicative_v1'}]}, 'risk_axis_input'),
        ({'volatilityBumps': [{'target': target_on, 'basis': 'absolute', 'size': '0.01', 'convention': 'absolute_annualized_volatility_symmetric_v1'}],
          'volatilityStress': [{'target': target_on, 'size': '-5'}]}, 'risk_axis_input'),
        ({'volatilityBumps': [{'target': target_on, 'basis': 'absolute', 'size': '0.01', 'convention': 'absolute_annualized_volatility_symmetric_v1'}],
          'volatilityStress': [{'target': target_on, 'size': '-5', 'convention': None}]}, 'risk_axis_input'),
        ({'volatilityBumps': [{'target': target_lo, 'basis': 'absolute', 'size': '0.01', 'convention': 'absolute_annualized_volatility_symmetric_v1'}]}, 'risk_job_input'),
    ]:
        r_bad, f_bad = submit_portfolio(bad_extra)
        run_submit(r_bad, f_bad, expect_error=code)
    check('invalid volatilityBump sizes/conventions, relative stress <= -1, missing/null convention, and unbound target refused', True)

    # Joint named scenario admits relative_annualized_volatility_parent_multiplicative_v1 (> -1) and refuses <= -1 or missing/null convention (H1)!
    vol_id = str(uuid4())
    req_j_ok, frame_j_ok = submit_portfolio({
        'joint': {
            'convention': 'portfolio_joint_risk_v1',
            'scenarios': {
                'id': 'rel_vol_set', 'version': 'v1', 'convention': 'independent_joint_absolute_curve_scenarios_v1',
                'scenarios': [{'id': 's1', 'label': 'Vol +20%', 'shifts': [],
                               'volatility': [{'inputId': vol_id, 'size': '0.2', 'convention': 'relative_annualized_volatility_parent_multiplicative_v1'}]}],
            },
            'derivatives': None,
        },
    })
    j_ok = run_submit(req_j_ok, frame_j_ok)
    check('joint named scenario admits relative_annualized_volatility_parent_multiplicative_v1', j_ok['state'] == 'queued', j_ok)

    for bad_j_vol in [
        {'inputId': vol_id, 'size': '-1', 'convention': 'relative_annualized_volatility_parent_multiplicative_v1'},
        {'inputId': vol_id, 'size': '-5'},
        {'inputId': vol_id, 'size': '-5', 'convention': None},
    ]:
        req_j_bad, frame_j_bad = submit_portfolio({
            'joint': {
                'convention': 'portfolio_joint_risk_v1',
                'scenarios': {
                    'id': 'rel_vol_bad', 'version': 'v1', 'convention': 'independent_joint_absolute_curve_scenarios_v1',
                    'scenarios': [{'id': 's1', 'label': 'Bad vol', 'shifts': [], 'volatility': [bad_j_vol]}],
                },
                'derivatives': None,
            },
        })
        run_submit(req_j_bad, frame_j_bad, expect_error='risk_joint_input')
    check('joint named scenario refuses relative volatility shift <= -1 and missing/null convention', True)

    print('All 0470 volatility surface shock database checks passed.', flush=True)
finally:
    if startup_attempted and (owned / '.check-owned').exists() and (owned / '.check-owned').read_text() == marker:
        subprocess.run([str(PG / 'pg_ctl'), '-D', str(data), '-m', 'fast', 'stop'], capture_output=True, env=env, cwd=SOURCE)
        shutil.rmtree(owned, ignore_errors=True)
