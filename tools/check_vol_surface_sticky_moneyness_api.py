"""End-to-end HTTP + risk-worker checks for D512 Increment 3 (D522 — Sticky Moneyness):
- Surface definition transportWingRule authoring/validation/echo (None, model_continuation_v1, refuse, 422 invalid),
- Risk catalog volatilityDynamicsChoices & transportWingRule under vol_surface_bound_v1 vs empty under held IV,
- Sensitivity under sticky_moneyness_model_v1 vs sticky_strike_v1: identical base PV, distinct Delta/Gamma,
  explicit volatilityDynamics/deltaMeasure/gammaMeasure, CalibrationTreePrices == 0,
- Joint derivatives & named scenarios under sticky_moneyness_model_v1,
- Queued worker replay pinning for sticky_moneyness_model_v1 with bit-for-bit parity & CalibrationTreePrices == 0,
- Refusals: vol_dynamics, vol_dynamics_policy, vol_dynamics_wing_rule_missing, vol_dynamics_wing_refused,
- P&L Explain fixed-strike vs fixed-moneyness option volatility attribution + saved P&L bound-surface reauthorization."""
from decimal import Decimal
from uuid import uuid4

MODEL = 'smile_quadratic_log_moneyness_v1'
CRR = 'american_futures_option_crr_v1'
OPTION = 'futures_option_premium_v1'
TRADING = 'trading_workspace_v1'
TIMEOUT = 300


def run_checks(*, risk, trader, editor, approver, refresh_risk_client, run_worker,
               product_on, def_on, alt_pub, book_on, base_policy, surface_policy,
               base_cat, surf_cat, ng_factor, retained, val_frame, t_frames, a_frame,
               sensitivities, query=None):
    def check(name, condition, actual=None):
        assert condition, f'{name}: {actual}'
        print('PASS ' + name, flush=True)

    # 1. Surface definition transportWingRule HTTP authoring & refusal.
    bad_wing = editor.call('vol-surface-definitions/save', {
        'requestId': str(uuid4()),
        'definition': {
            'code': 'nymex_on_bad_wing', 'name': 'NYMEX ON Bad Wing',
            'product': product_on, 'model': MODEL, 'solverPolicy': CRR,
            'transportWingRule': 'flat_extrapolation',
        },
    }, expected=422)
    check('vol-surface-definitions/save refuses unknown transportWingRule with 422',
          bad_wing['code'] == 'vol_surface_definition', bad_wing)

    refuse_save = editor.call('vol-surface-definitions/save', {
        'requestId': str(uuid4()),
        'definition': {
            'code': 'nymex_on_refuse_wing', 'name': 'NYMEX ON Refuse Wing Surface',
            'product': product_on, 'model': MODEL, 'solverPolicy': CRR,
            'transportWingRule': 'refuse',
        },
    })
    refuse_pub = approver.call('vol-surface-definitions/publish', {
        'requestId': str(uuid4()), 'id': refuse_save['id'], 'version': refuse_save['version'],
        'generation': refuse_save['generation'], 'shockDefault': {'basis': 'relative', 'amount': '0.05'},
    })
    defs_after = approver.call('vol-surface-definitions')['definitions']
    by_code = {d['code']: d for d in defs_after if d['state'] == 'published'}
    check('vol-surface-definitions echoes transportWingRule accurately for model_continuation_v1, refuse, and NULL',
          by_code['nymex_on_default'].get('transportWingRule') == 'model_continuation_v1'
          and by_code['nymex_on_refuse_wing'].get('transportWingRule') == 'refuse'
          and by_code['nymex_on_alt_val'].get('transportWingRule') is None,
          {k: by_code[k].get('transportWingRule') for k in ('nymex_on_default', 'nymex_on_refuse_wing', 'nymex_on_alt_val')})

    # 2. Catalog exposes volatilityDynamicsChoices & transportWingRule under surface_policy only.
    check('risk catalog exposes volatilityDynamicsChoices and transportWingRule under vol_surface_bound_v1 only',
          base_cat.get('volatilityDynamicsChoices') == []
          and [c['id'] for c in surf_cat.get('volatilityDynamicsChoices', [])] == ['sticky_strike_v1', 'sticky_moneyness_model_v1']
          and surf_cat['volSurfaceTargets'][0].get('transportWingRule') == 'model_continuation_v1',
          (base_cat.get('volatilityDynamicsChoices'), surf_cat.get('volatilityDynamicsChoices'), surf_cat['volSurfaceTargets'][0]))

    # 3. Sensitivity: sticky_moneyness_model_v1 vs sticky_strike_v1 on bound def_on (model_continuation_v1).
    def sens_req(pricing, dynamics=None, bump_size='0.50', extra=None):
        body = {
            'context': retained, 'bookIds': [book_on], 'portfolioIds': [],
            'bumps': [{'factor': ng_factor['factor'], 'size': bump_size, 'convention': surf_cat['bumpConvention']}],
            'convention': surf_cat['convention'], 'numericalPolicy': surf_cat['numericalPolicy'],
            'pricingPolicy': pricing, 'stress': [], 'detail': 'holdings',
        }
        if dynamics is not None:
            body['volatilityDynamics'] = dynamics
        if extra:
            body.update(extra)
        return body

    bad_dyn = risk.call('portfolio/risk', sens_req(surface_policy, 'sticky_delta_v1'), expected=422, timeout=TIMEOUT)
    bad_pol = risk.call('portfolio/risk', sens_req(base_policy, 'sticky_moneyness_model_v1'), expected=422, timeout=TIMEOUT)
    check('risk refuses unknown volatilityDynamics (vol_dynamics) and held-IV pairing (vol_dynamics_policy)',
          bad_dyn['code'] == 'vol_dynamics' and bad_pol['code'] == 'vol_dynamics_policy',
          (bad_dyn, bad_pol))

    ss_rep = risk.call('portfolio/risk', sens_req(surface_policy, 'sticky_strike_v1'), timeout=TIMEOUT)
    sm_rep = risk.call('portfolio/risk', sens_req(surface_policy, 'sticky_moneyness_model_v1'), timeout=TIMEOUT)
    ss_vals = ss_rep['factors'][0]['totals'][0]['values']
    sm_vals = sm_rep['factors'][0]['totals'][0]['values']
    check('sticky_moneyness_model_v1 matches sticky_strike_v1 base PV bit-for-bit, shifts Delta/Gamma, labels measures, and runs zero calibration solves',
          ss_rep['volatilityDynamics'] == 'sticky_strike_v1'
          and ss_rep['deltaMeasure'] == 'sticky_strike_delta'
          and ss_rep['gammaMeasure'] == 'sticky_strike_gamma'
          and sm_rep['volatilityDynamics'] == 'sticky_moneyness_model_v1'
          and sm_rep['deltaMeasure'] == 'sticky_moneyness_delta'
          and sm_rep['gammaMeasure'] == 'sticky_moneyness_gamma'
          and sm_rep['optionWork']['calibrationTreePrices'] == 0
          and ss_vals['base'] == sm_vals['base']
          and ss_vals['delta'] != sm_vals['delta']
          and ss_vals['gamma'] != sm_vals['gamma'],
          (ss_vals, sm_vals, sm_rep['optionWork']))

    # Combined curve stress + relative vol stress + curve & vol bumps under sticky_moneyness_model_v1.
    vol_target = surf_cat['volSurfaceTargets'][0]['target']
    combined_sm_req = sens_req(surface_policy, 'sticky_moneyness_model_v1', extra={
        'stress': [{'factor': ng_factor['factor'], 'size': '0.15', 'convention': surf_cat['stressConvention']}],
        'volatilityStress': [{'target': vol_target, 'size': '0.05', 'convention': surf_cat['volatilityStressConventions']['relative']}],
        'volatilityBumps': [{'target': vol_target, 'basis': 'relative', 'size': '0.05', 'convention': surf_cat['volatilityBumpConventions']['relative']}],
    })
    combined_sm = risk.call('portfolio/risk', combined_sm_req, timeout=TIMEOUT)
    check('combined curve stress + relative vol stress + curve & vol bumps succeeds under sticky_moneyness_model_v1 with zero calibration solves',
          combined_sm['volatilityDynamics'] == 'sticky_moneyness_model_v1'
          and len(combined_sm['factors']) == 1 and len(combined_sm['volatilityFactors']) == 1
          and combined_sm['optionWork']['calibrationTreePrices'] == 0,
          (combined_sm.get('volatilityDynamics'), combined_sm.get('optionWork')))

    # 4. Joint derivatives & joint named scenarios under sticky_moneyness_model_v1.
    joint_deriv_req = {
        'context': retained, 'bookIds': [book_on], 'portfolioIds': [], 'bumps': [], 'stress': [],
        'convention': surf_cat['convention'], 'numericalPolicy': surf_cat['numericalPolicy'],
        'pricingPolicy': surface_policy, 'volatilityDynamics': 'sticky_moneyness_model_v1', 'detail': 'books',
        'joint': {
            'convention': 'portfolio_joint_risk_v1',
            'scenarios': None,
            'derivatives': {
                'convention': 'exact_central_half_nominal_double_v1',
                'axes': [{
                    'id': 'ng_dec',
                    'bump': {'factor': ng_factor['factor'], 'size': '0.25', 'convention': surf_cat['bumpConvention']},
                    'deltaTolerance': {'absolute': '0.000001', 'relative': '0.25'},
                    'gammaTolerance': {'absolute': '0.000001', 'relative': '0.25'},
                }],
                'mixed': [],
            },
        },
    }
    jd_sm = risk.call('portfolio/risk', joint_deriv_req, timeout=TIMEOUT)
    jd_measures = {d['formula']: d.get('measure') for d in jd_sm['joint']['derivatives']}
    check('joint derivatives under sticky_moneyness_model_v1 emit dynamics-named measures on report and derivatives',
          jd_sm['volatilityDynamics'] == 'sticky_moneyness_model_v1'
          and jd_sm['deltaMeasure'] == 'sticky_moneyness_delta'
          and jd_sm['gammaMeasure'] == 'sticky_moneyness_gamma'
          and jd_sm['mixedGammaMeasure'] == 'sticky_moneyness_mixed_gamma'
          and jd_measures.get('central_first_difference_v1') == 'sticky_moneyness_delta'
          and jd_measures.get('central_diagonal_second_difference_v1') == 'sticky_moneyness_gamma',
          (jd_sm.get('deltaMeasure'), jd_measures))

    v_in = surf_cat['volatilityInputs'][0]
    def joint_scen_req(dynamics):
        return {
            'context': retained, 'bookIds': [book_on], 'portfolioIds': [], 'bumps': [], 'stress': [],
            'convention': surf_cat['convention'], 'numericalPolicy': surf_cat['numericalPolicy'],
            'pricingPolicy': surface_policy, 'volatilityDynamics': dynamics, 'detail': 'books',
            'joint': {
                'convention': 'portfolio_joint_risk_v1',
                'scenarios': {
                    'id': 'sm_joint_check', 'version': 'v1', 'convention': 'independent_joint_absolute_curve_scenarios_v1',
                    'scenarios': [{
                        'id': 'up_curve_and_vol', 'label': 'Up curve + relative vol shift',
                        'shifts': [{'factor': ng_factor['factor'], 'size': '0.40', 'convention': surf_cat['stressConvention']}],
                        'volatility': [{'inputId': v_in['id'], 'size': '0.05', 'convention': surf_cat['volatilityStressConventions']['relative']}],
                    }],
                },
                'derivatives': None,
            },
        }
    js_ss = risk.call('portfolio/risk', joint_scen_req('sticky_strike_v1'), timeout=TIMEOUT)
    js_sm = risk.call('portfolio/risk', joint_scen_req('sticky_moneyness_model_v1'), timeout=TIMEOUT)
    check('joint named scenario combining curve shift + relative vol shift differs between sticky_moneyness_model_v1 and sticky_strike_v1',
          js_sm['volatilityDynamics'] == 'sticky_moneyness_model_v1'
          and js_ss['joint']['samples'][0]['totals'][0]['values']['value'] != js_sm['joint']['samples'][0]['totals'][0]['values']['value'],
          (js_ss['joint']['samples'][0]['totals'][0]['values'], js_sm['joint']['samples'][0]['totals'][0]['values']))

    # 5. Queued worker replay for sticky_moneyness_model_v1.
    queued_sm = risk.call('portfolio/risk/jobs', {'requestId': str(uuid4()), 'request': combined_sm_req}, timeout=TIMEOUT)
    run_worker()
    done_sm = risk.call('portfolio/risk/jobs/' + queued_sm['id'])
    check('queued sticky_moneyness_model_v1 job replays bit-for-bit in risk worker with zero calibration solves',
          done_sm['state'] == 'completed'
          and done_sm['result']['volatilityDynamics'] == 'sticky_moneyness_model_v1'
          and done_sm['result']['deltaMeasure'] == 'sticky_moneyness_delta'
          and done_sm['result']['factors'] == combined_sm['factors']
          and done_sm['result']['volatilityFactors'] == combined_sm['volatilityFactors']
          and done_sm['result']['optionWork']['calibrationTreePrices'] == 0,
          (done_sm.get('state'), done_sm.get('error')))

    # 6. NULL wing rule (alt_pub already bound at revision 2) -> vol_dynamics_wing_rule_missing;
    #    refuse wing rule -> vol_dynamics_wing_refused on out-of-range curve move (including vol-only stress admission!).
    trader.call('vol-surfaces/fit', {
        'requestId': str(uuid4()), 'snapshotId': val_frame['id'], 'product': 'nymex_on', 'model': MODEL,
        'surfaceDefinition': {'id': alt_pub['id'], 'version': alt_pub['version']},
        'sensitivities': {**sensitivities, 'volatilityBump': '0.02', 'volatilityBumpBasis': 'absolute'},
    }, timeout=TIMEOUT)
    run_worker()
    risk_alt, _, retained_alt = refresh_risk_client()
    alt_ss = risk_alt.call('portfolio/risk', {**sens_req(surface_policy, 'sticky_strike_v1'), 'context': retained_alt}, timeout=TIMEOUT)
    alt_sm_refused = risk_alt.call('portfolio/risk', {**sens_req(surface_policy, 'sticky_moneyness_model_v1'), 'context': retained_alt}, expected=422, timeout=TIMEOUT)
    check('bound surface with NULL transportWingRule succeeds under sticky_strike_v1 and refuses sticky_moneyness_model_v1 with vol_dynamics_wing_rule_missing',
          alt_ss['volatilityDynamics'] == 'sticky_strike_v1' and alt_sm_refused['code'] == 'vol_dynamics_wing_rule_missing',
          alt_sm_refused)

    # Bind nymex_on_refuse_wing (rev 3) and fit it.
    a_bind_refuse = approver.call('vol-surface-bindings/setup', {'snapshotId': a_frame['id'], 'products': [product_on]})
    expected_rev = a_bind_refuse['states'][0]['headRevision']
    b_refuse = approver.call('vol-surface-bindings/record', {
        'context': a_bind_refuse['context'], 'asOf': a_bind_refuse['asOf'],
        'command': {'requestId': str(uuid4()), 'product': product_on, 'expectedRevision': expected_rev,
                    'definition': {'id': refuse_pub['id'], 'version': refuse_pub['version']},
                    'effectiveAt': val_frame['at'], 'reason': 'Bind refuse-wing definition for sticky-moneyness test'},
    })
    trader.call('vol-surfaces/fit', {
        'requestId': str(uuid4()), 'snapshotId': val_frame['id'], 'product': 'nymex_on', 'model': MODEL,
        'surfaceDefinition': {'id': refuse_pub['id'], 'version': refuse_pub['version']},
        'sensitivities': {**sensitivities, 'volatilityBump': '0.05', 'volatilityBumpBasis': 'relative'},
    }, timeout=TIMEOUT)
    run_worker()
    risk_ref, _, retained_ref = refresh_risk_client()
    ref_cat = risk_ref.call('portfolio/risk/catalog', {'context': retained_ref, 'bookIds': [book_on], 'portfolioIds': [], 'pricingPolicy': surface_policy}, timeout=TIMEOUT)
    ref_vol_target = ref_cat['volSurfaceTargets'][0]['target']
    ref_small = risk_ref.call('portfolio/risk', {**sens_req(surface_policy, 'sticky_moneyness_model_v1', bump_size='0.35'), 'context': retained_ref}, timeout=TIMEOUT)
    ref_large = risk_ref.call('portfolio/risk', {**sens_req(surface_policy, 'sticky_moneyness_model_v1', bump_size='2.50'), 'context': retained_ref}, expected=422, timeout=TIMEOUT)
    jobs_before_refuse = int(query("SELECT count(*) FROM risk.jobs;")) if query is not None else None
    ref_vol_only_stress = risk_ref.call('portfolio/risk/jobs', {
        'requestId': str(uuid4()),
        'request': {
            'context': retained_ref, 'bookIds': [book_on], 'portfolioIds': [], 'bumps': [],
            'stress': [{'factor': ng_factor['factor'], 'size': '2.50', 'convention': surf_cat['stressConvention']}],
            'volatilityBumps': [{'target': ref_vol_target, 'basis': 'relative', 'size': '0.05', 'convention': surf_cat['volatilityBumpConventions']['relative']}],
            'convention': surf_cat['convention'], 'numericalPolicy': surf_cat['numericalPolicy'],
            'pricingPolicy': surface_policy, 'volatilityDynamics': 'sticky_moneyness_model_v1', 'detail': 'holdings',
        },
    }, expected=422, timeout=TIMEOUT)
    ref_joint_curve_only = risk_ref.call('portfolio/risk/jobs', {
        'requestId': str(uuid4()),
        'request': {
            'context': retained_ref, 'bookIds': [book_on], 'portfolioIds': [], 'bumps': [], 'stress': [],
            'joint': {
                'convention': 'portfolio_joint_risk_v1',
                'scenarios': {
                    'id': 'refuse_curve_only_wing', 'version': '1', 'convention': 'independent_joint_scenarios_v1',
                    'scenarios': [{'id': 'wing_breach', 'label': 'Curve-only shift crossing refuse wing',
                                   'shifts': [{'factor': ng_factor['factor'], 'size': '2.50', 'convention': surf_cat['stressConvention']}]}],
                },
                'derivatives': None,
            },
            'convention': surf_cat['convention'], 'numericalPolicy': surf_cat['numericalPolicy'],
            'pricingPolicy': surface_policy, 'volatilityDynamics': 'sticky_moneyness_model_v1', 'detail': 'holdings',
        },
    }, expected=422, timeout=TIMEOUT)
    jobs_after_refuse = int(query("SELECT count(*) FROM risk.jobs;")) if query is not None else None
    check('refuse wing rule allows small in-range moves and refuses out-of-range curve move, vol-only stressed job, and curve-only joint job without creating a job',
          ref_small['volatilityDynamics'] == 'sticky_moneyness_model_v1'
          and ref_large['code'] == 'vol_dynamics_wing_refused'
          and ref_vol_only_stress['code'] == 'vol_dynamics_wing_refused'
          and ref_joint_curve_only['code'] == 'vol_dynamics_wing_refused'
          and jobs_before_refuse == jobs_after_refuse,
          (ref_large, ref_vol_only_stress, ref_joint_curve_only, jobs_before_refuse, jobs_after_refuse))

    # 7. Restore binding to def_on at val_frame['at'] (b1 already covers prior closes from start!) and run P&L Explain across two closes!
    a_bind_restore = approver.call('vol-surface-bindings/setup', {'snapshotId': a_frame['id'], 'products': [product_on]})
    b_restore = approver.call('vol-surface-bindings/record', {
        'context': a_bind_restore['context'], 'asOf': a_bind_restore['asOf'],
        'command': {'requestId': str(uuid4()), 'product': product_on, 'expectedRevision': b_refuse['revision'],
                    'definition': {'id': def_on['id'], 'version': def_on['version']},
                    'effectiveAt': val_frame['at'], 'reason': 'Restore default model_continuation_v1 binding for P&L and staleness checks'},
    })

    prev_frame = max((f for f in t_frames if f['at'] < val_frame['at'] and 'T16' in f['at']), key=lambda f: f['at'])
    trader.call('vol-surfaces/fit', {
        'requestId': str(uuid4()), 'snapshotId': prev_frame['id'], 'product': 'nymex_on', 'model': MODEL,
        'surfaceDefinition': {'id': def_on['id'], 'version': def_on['version']},
        'sensitivities': {**sensitivities, 'volatilityBump': '0.05', 'volatilityBumpBasis': 'relative'},
    }, timeout=TIMEOUT)
    run_worker()

    risk_pnl, _, _ = refresh_risk_client()
    policies = risk_pnl.call('portfolio/pnl/policies')
    check('portfolio/pnl/policies exposes volatilityAttribution, surfaceBoundPricingPolicy, and volatilityDynamicsChoices',
          policies.get('volatilityAttribution') == 'opening_central_greeks_with_volatility_v1'
          and policies.get('surfaceBoundPricingPolicy', {}).get('futuresOptions', {}).get('scenarioPolicy') == 'vol_surface_bound_v1'
          and [c['id'] for c in policies.get('volatilityDynamicsChoices', [])] == ['sticky_strike_v1', 'sticky_moneyness_model_v1'],
          policies)

    # Refresh cutoff after fitting prev_frame surface.
    cutoff = risk_pnl.call('trading/blotter', {
        'context': {'snapshotId': val_frame['id'], 'knowledgeMode': 'current', 'convention': TRADING},
        'view': {'mode': 'trades', 'bookIds': [book_on], 'portfolioIds': [], 'groupBy': [], 'measures': [], 'pivotConvention': None},
    }, timeout=TIMEOUT)['context']['knownAt']
    ny_clock = next(c for c in policies['clocks'] if c.get('ianaZone') == 'America/New_York')
    pnl_time = {'mode': 'one_calendar_day_model_decay_v1', 'policy': policies['clockPolicy'],
                'clock': None if prev_frame.get('close') else ny_clock}
    endpoint = lambda f: {'snapshotId': f['id'], 'convention': TRADING, 'knowledgeMode': 'at'}

    def pnl_run(dynamics=None):
        body = {
            'opening': endpoint(prev_frame), 'closing': endpoint(val_frame),
            'knownAt': None, 'knowledge': {'mode': 'restated_v1', 'openingKnownAt': cutoff, 'closingKnownAt': cutoff},
            'bookIds': [book_on], 'portfolioIds': [], 'tradeIds': None,
            'accountingPolicy': policies['accounting'],
            'attributionPolicy': policies['volatilityAttribution'] if dynamics else policies['attribution'],
            'factorPolicy': policies['factors'],
            'factorBump': policies['factorBump']['offered'],
            'pricingPolicy': policies['surfaceBoundPricingPolicy'] if dynamics else policies['pricingPolicy'],
            'time': pnl_time,
        }
        if dynamics:
            body['volatilityDynamics'] = dynamics
        return risk_pnl.call('portfolio/pnl/run', body, timeout=TIMEOUT)

    pnl_legacy = pnl_run(None)
    pnl_ss = pnl_run('sticky_strike_v1')
    pnl_sm = pnl_run('sticky_moneyness_model_v1')
    ss_vf = pnl_ss['report']['volatilityFactors'][0]
    sm_vf = pnl_sm['report']['volatilityFactors'][0]
    ss_bridge = {s['label']: s for s in pnl_ss['report']['totals'][0]['bridge']}
    sm_bridge = {s['label']: s for s in pnl_sm['report']['totals'][0]['bridge']}
    check('P&L Explain supports fixed-strike and fixed-moneyness option volatility attribution with exact smile-slide decomposition',
          pnl_legacy['report']['volatilityFactors'] == []
          and pnl_ss['report']['volatilityDynamics'] == 'sticky_strike_v1'
          and ss_vf['smileSlide'] == '0'
          and 'Fixed-strike vega' in ss_bridge and 'Sticky-strike delta' in ss_bridge
          and pnl_sm['report']['volatilityDynamics'] == 'sticky_moneyness_model_v1'
          and sm_vf['smileSlide'] is not None
          and 'Fixed-moneyness vega' in sm_bridge and 'Sticky-moneyness delta' in sm_bridge
          and Decimal(sm_vf['opening']['volatility']) + Decimal(sm_vf['smileSlide']) + Decimal(sm_vf['change']['volatility']) == Decimal(sm_vf['closing']['volatility'])
          and pnl_sm['saveRefusal'] is None and pnl_sm['artifact'] is not None,
          (ss_vf, sm_vf, list(sm_bridge.keys())))

    saved_sm = risk_pnl.call('portfolio/pnl/save', {
        'requestId': str(uuid4()), 'name': 'Sticky moneyness P&L check', 'artifact': pnl_sm['artifact'],
    }, timeout=TIMEOUT)
    reloaded_sm = risk_pnl.call('portfolio/pnl/saved/' + pnl_sm['report']['id'], timeout=TIMEOUT)
    listed_sm = risk_pnl.call('portfolio/pnl/saved', timeout=TIMEOUT)
    check('saving, listing, and reloading sticky_moneyness_model_v1 P&L report reauthorizes pinned bound surfaces cleanly',
          saved_sm['report'] == pnl_sm['report']
          and reloaded_sm['report'] == pnl_sm['report']
          and any(r['id'] == pnl_sm['report']['id'] for r in listed_sm['reports']),
          (saved_sm.get('name'), reloaded_sm.get('name'), len(listed_sm.get('reports', []))))

    return b_restore['revision']
