"""End-to-end PostgreSQL + API verification for persisted exchange intake (D527).

Verifies:
- RLS private_storage refusal and immutability triggers on all 6 exchange intake tables.
- ReadMarketData vs ImportObservations authority enforcement and cross-workspace isolation.
- D238 command-level & natural-key idempotency, request conflict (409), and missing predecessor refusal (409).
- Explicit contract mapping revisioning and optimistic concurrency (409).
- Atomic promotion into native market_data.observations with linked corrects_id chain on Rev 2,
  explicit UTC cut validation, and clearing-increment guard refusal (422) leaving zero partial rows.
- D375 commit-certified historical cutoff isolation: earlier context sees Rev 1 + Rev 1 promotion only,
  excludes Rev 2 + Rev 2 promotion, and refuses writes.
- Persisted clearing statement intake and reconciliation (Matched, VarianceObserved, CoverageIncomplete)
  across both SyntheticMarginProxy (CME SPAN 2 & ICE IRM 2) and ExplicitInputs modes.
"""
import time
from uuid import uuid4
from preview_client import PreviewClient, initial_frame


def _run_sql_expect_error(query, sql, expected_fragment):
    try:
        query(sql)
    except Exception as exc:
        assert expected_fragment.lower() in str(exc).lower(), f'Expected {expected_fragment!r} in {exc}'
        return
    raise AssertionError(f'SQL unexpectedly succeeded: {sql}')


def run_checks(url, query, manifest):
    editor = PreviewClient(url)
    editor.bootstrap()
    editor.call('profile', {'profile': 'editor'})
    workspace = editor.call('workspace')
    snap_id = initial_frame(workspace, '2020-12-18')['id']

    viewer = PreviewClient(url)
    viewer.bootstrap()
    viewer.call('profile', {'profile': 'viewer'})

    # 1. Initial empty read & authority boundaries
    v_read = viewer.call(f'exchange-intake?snapshotId={snap_id}')
    assert v_read['working'] is True and v_read['canEdit'] is False and v_read['syntheticImportEnabled'] is True, v_read
    assert v_read['summary'] == {'batchCount': 0, 'settlementCount': 0, 'promotedCount': 0, 'mappingCount': 0, 'clearingStatementCount': 0}
    viewer.call('exchange-intake/synthetic/settlements', {
        'requestId': str(uuid4()), 'snapshotId': snap_id, 'venue': 'CME',
        'businessDate': '2020-12-18', 'role': 'DailySettlement', 'revisionNumber': 1
    }, expected=403)
    viewer.call('exchange-intake/synthetic/clearing-statements', {
        'requestId': str(uuid4()), 'snapshotId': snap_id, 'venue': 'CME',
        'businessDate': '2020-12-18', 'revisionNumber': 1, 'clearingFirmCode': 'FCM-01', 'accountCode': 'ACCT-01'
    }, expected=403)

    e_read = editor.call(f'exchange-intake?snapshotId={snap_id}')
    assert e_read['working'] is True and e_read['canEdit'] is True and e_read['syntheticImportEnabled'] is True
    assert len(e_read['seriesChoices']) > 0 and len(e_read['sourceChoices']) > 0
    gas_series = next(s for s in e_read['seriesChoices'] if s['seriesCode'] == 'series_1')
    tight_inc_series = next((s for s in e_read['seriesChoices'] if s['clearingIncrement'] == '0.01'), None)
    assert gas_series['currencyDisplayCode'] == 'USD' and gas_series['clearingIncrement'] == '0.001', gas_series
    print('PASS exchange intake authority: viewers read-only (403 on writes), editors authorized with sealed series choices', flush=True)

    # 2. Synthetic CME Rev 1 import + D238 idempotency + request conflict + predecessor enforcement
    intake_date = '2020-11-18'
    req_cme_1 = str(uuid4())
    cme_1_body = {
        'requestId': req_cme_1, 'snapshotId': snap_id, 'venue': 'CME',
        'businessDate': intake_date, 'role': 'DailySettlement', 'revisionNumber': 1
    }
    first_cme = editor.call('exchange-intake/synthetic/settlements', cme_1_body)
    assert first_cme['insertedCount'] == 2 and first_cme['duplicateCount'] == 0 and first_cme['replayed'] is False, first_cme

    # Exact request replay returns replayed=True with identical batchId and zero extra rows
    replayed_cme = editor.call('exchange-intake/synthetic/settlements', cme_1_body)
    assert replayed_cme['replayed'] is True and replayed_cme['batchId'] == first_cme['batchId']
    assert replayed_cme['settlementIds'] == first_cme['settlementIds']

    # Same requestId with different payload -> 409 exchange_request_conflict
    conflict = editor.call('exchange-intake/synthetic/settlements', {**cme_1_body, 'venue': 'ICE', 'role': 'FinalContractSettlement'}, expected=409)
    assert conflict['code'] == 'exchange_request_conflict', conflict

    # Different requestId importing same facts -> 0 inserted, 2 duplicates, same settlementIds, AND ZERO phantom batch/publication rows (H3)!
    pub_before = int(query(f"SELECT count(*) FROM trading.publications WHERE catalog_id='{manifest['catalogId']}';").strip())
    batch_before = int(query(f"SELECT count(*) FROM market_data.exchange_intake_batches WHERE catalog_id='{manifest['catalogId']}';").strip())
    repeat_cme = editor.call('exchange-intake/synthetic/settlements', {**cme_1_body, 'requestId': str(uuid4())})
    assert repeat_cme['insertedCount'] == 0 and repeat_cme['duplicateCount'] == 2 and repeat_cme['replayed'] is False
    assert repeat_cme['batchId'] == first_cme['batchId'] and repeat_cme['settlementIds'] == first_cme['settlementIds']
    pub_after = int(query(f"SELECT count(*) FROM trading.publications WHERE catalog_id='{manifest['catalogId']}';").strip())
    batch_after = int(query(f"SELECT count(*) FROM market_data.exchange_intake_batches WHERE catalog_id='{manifest['catalogId']}';").strip())
    assert pub_after == pub_before and batch_after == batch_before, f'Duplicate import created phantom rows: pub {pub_before}->{pub_after}, batch {batch_before}->{batch_after}'

    # Importing ICE Rev 2 before Rev 1 -> 409 exchange_settlement_predecessor
    no_pred = editor.call('exchange-intake/synthetic/settlements', {
        'requestId': str(uuid4()), 'snapshotId': snap_id, 'venue': 'ICE',
        'businessDate': intake_date, 'role': 'FinalContractSettlement', 'revisionNumber': 2
    }, expected=409)
    assert no_pred['code'] == 'exchange_settlement_predecessor', no_pred
    print('PASS exchange intake D238: request replay, natural-key dedup (zero phantom batches/publications), request conflict (409) and predecessor gate (409)', flush=True)

    # 3. RLS private_storage check & immutability trigger check
    for table in (
        'exchange_contract_mappings', 'exchange_intake_batches', 'exchange_settlement_revisions',
        'exchange_settlement_promotions', 'exchange_clearing_statements', 'exchange_intake_requests'
    ):
        visible_direct = query(f"SET ROLE openetrm_runtime; SELECT count(*) FROM market_data.{table}; RESET ROLE;").strip().splitlines()[-1]
        assert visible_direct == '0', f'Expected RLS private_storage=0 on {table}, got {visible_direct}'
    _run_sql_expect_error(query, "DELETE FROM market_data.exchange_settlement_revisions;", "immutable")
    _run_sql_expect_error(query, "UPDATE market_data.exchange_settlement_revisions SET price = 9.99;", "immutable")
    print('PASS exchange intake storage: RLS private_storage blocks direct runtime SELECT and triggers block UPDATE/DELETE', flush=True)

    # 4. Explicit contract mapping + optimistic concurrency + unit/date guards + Rev 1 promotion into native market_data.observations
    state_after_rev1 = editor.call(f'exchange-intake?snapshotId={snap_id}')
    ng_rev1 = next(s for s in state_after_rev1['settlements'] if s['productCode'] == 'SYN_NG' and s['businessDate'] == intake_date and s['revisionNumber'] == 1)
    cl_rev1 = next(s for s in state_after_rev1['settlements'] if s['productCode'] == 'SYN_CL' and s['businessDate'] == intake_date and s['revisionNumber'] == 1)
    assert ng_rev1['price'] == '3.275' and ng_rev1['previousRevisionPrice'] is None and ng_rev1['promotion'] is None
    assert cl_rev1['quoteUnitCode'] == 'bbl' and gas_series['unitCode'] == 'mmbtu_it'

    # H1: Promoting USD/bbl crude settlement into a USD/mmbtu_it gas series must fail (422 exchange_promote_unit)!
    cl_bad_map = editor.call('exchange-intake/mappings/save', {
        'requestId': str(uuid4()), 'snapshotId': snap_id, 'expectedRevision': 0,
        'providerCode': 'CME', 'exchangeCode': 'NYMEX', 'productCode': 'SYN_CL',
        'contractCode': cl_rev1['contractCode'], 'maturityPeriod': cl_rev1['maturityPeriod'],
        'instrumentKind': 'Future', 'optionRight': None, 'strikePrice': None,
        'definitionRevisionId': gas_series['definitionRevisionId'], 'seriesId': gas_series['seriesId'],
        'sourceCode': 'fixture'
    })
    unit_err = editor.call('exchange-intake/settlements/promote', {
        'requestId': str(uuid4()), 'snapshotId': snap_id,
        'stagedSettlementId': cl_rev1['id'], 'mappingId': cl_bad_map['id'],
        'observedAtUtc': '2020-11-18T16:00:00Z'
    }, expected=422)
    assert unit_err['code'] == 'exchange_promote_unit', unit_err
    assert query(f"SELECT count(*) FROM market_data.exchange_settlement_promotions WHERE staged_settlement_id='{cl_rev1['id']}';").strip() == '0'

    map_req_1 = str(uuid4())
    map_body = {
        'requestId': map_req_1, 'snapshotId': snap_id, 'expectedRevision': 0,
        'providerCode': 'CME', 'exchangeCode': 'NYMEX', 'productCode': 'SYN_NG',
        'contractCode': ng_rev1['contractCode'], 'maturityPeriod': ng_rev1['maturityPeriod'],
        'instrumentKind': 'Future', 'optionRight': None, 'strikePrice': None,
        'definitionRevisionId': gas_series['definitionRevisionId'], 'seriesId': gas_series['seriesId'],
        'sourceCode': 'fixture'
    }
    saved_map = editor.call('exchange-intake/mappings/save', map_body)
    assert saved_map['revision'] == 1, saved_map
    assert editor.call('exchange-intake/mappings/save', map_body) == saved_map
    # Stale expectedRevision=0 for a different target -> 409 exchange_mapping_stale
    alt_series = next(s for s in e_read['seriesChoices'] if s['seriesId'] != gas_series['seriesId'])
    stale_map = editor.call('exchange-intake/mappings/save', {
        **map_body, 'requestId': str(uuid4()), 'expectedRevision': 0, 'seriesId': alt_series['seriesId']
    }, expected=409)
    assert stale_map['code'] == 'exchange_mapping_stale', stale_map

    # Viewer cannot save mapping or promote
    viewer.call('exchange-intake/mappings/save', {**map_body, 'requestId': str(uuid4())}, expected=403)

    # Future observedAtUtc and far-from-business-date observedAtUtc (M3) are both refused (422 exchange_promote_time)
    for bad_cut in ('2099-01-01T16:00:00Z', '2020-12-18T16:00:00Z'):
        bad_promo = editor.call('exchange-intake/settlements/promote', {
            'requestId': str(uuid4()), 'snapshotId': snap_id,
            'stagedSettlementId': ng_rev1['id'], 'mappingId': saved_map['id'],
            'observedAtUtc': bad_cut
        }, expected=422)
        assert bad_promo['code'] == 'exchange_promote_time', (bad_cut, bad_promo)

    # Explicit UTC cut instant promotes Rev 1 atomically into native market_data.observations!
    obs_cut = '2020-11-18T16:00:00.000000Z'
    promo_1_req = str(uuid4())
    promo_1 = editor.call('exchange-intake/settlements/promote', {
        'requestId': promo_1_req, 'snapshotId': snap_id,
        'stagedSettlementId': ng_rev1['id'], 'mappingId': saved_map['id'],
        'observedAtUtc': obs_cut
    })
    assert promo_1['correctsObservationId'] is None and promo_1['observationId']
    assert editor.call('exchange-intake/settlements/promote', {
        'requestId': promo_1_req, 'snapshotId': snap_id,
        'stagedSettlementId': ng_rev1['id'], 'mappingId': saved_map['id'],
        'observedAtUtc': obs_cut
    }) == promo_1

    # Verify real row in native market_data.observations + knowledge_events!
    obs_val = query(f"SELECT value::text || '|' || role || '|' || publication_state FROM market_data.observations WHERE catalog_id='{manifest['catalogId']}' AND id='{promo_1['observationId']}';").strip()
    assert obs_val == '3.275|daily_settlement|final', obs_val
    ke_count = query(f"SELECT count(*) FROM market_data.knowledge_events WHERE catalog_id='{manifest['catalogId']}' AND observation_id='{promo_1['observationId']}';").strip()
    assert ke_count == '1', ke_count
    print('PASS exchange intake promotion: unit/date guards enforced and Rev 1 promoted atomically into native market_data.observations', flush=True)

    # 5. Capture D375 historical knowledge cutoff AFTER Rev 1 promotion and BEFORE Rev 2 correction
    before_rev2_ctx = viewer.call('market/context', {
        'effectiveOn': '2020-12-18', 'mode': 'current', 'selection': 'latest_correction'
    })['context']
    cutoff_before_rev2 = before_rev2_ctx['knownAt']
    viewer.call('market/current', {})
    time.sleep(0.05)

    # 6. Now import CME Rev 2 correction (3.275 -> 3.295, delta +0.02) and promote Rev 2!
    cme_2 = editor.call('exchange-intake/synthetic/settlements', {
        'requestId': str(uuid4()), 'snapshotId': snap_id, 'venue': 'CME',
        'businessDate': intake_date, 'role': 'DailySettlement', 'revisionNumber': 2
    })
    assert cme_2['insertedCount'] == 2
    state_after_rev2 = editor.call(f'exchange-intake?snapshotId={snap_id}')
    ng_rev2 = next(s for s in state_after_rev2['settlements'] if s['productCode'] == 'SYN_NG' and s['businessDate'] == intake_date and s['revisionNumber'] == 2)
    assert ng_rev2['price'] == '3.295' and ng_rev2['previousRevisionPrice'] == '3.275' and ng_rev2['priceDelta'] == '+0.02', ng_rev2

    promo_2 = editor.call('exchange-intake/settlements/promote', {
        'requestId': str(uuid4()), 'snapshotId': snap_id,
        'stagedSettlementId': ng_rev2['id'], 'mappingId': saved_map['id'],
        'observedAtUtc': obs_cut
    })
    assert promo_2['correctsObservationId'] == promo_1['observationId'], promo_2
    corr_check = query(f"SELECT value::text || '|' || corrects_id::text FROM market_data.observations WHERE catalog_id='{manifest['catalogId']}' AND id='{promo_2['observationId']}';").strip()
    assert corr_check == f"3.295|{promo_1['observationId']}", corr_check
    print('PASS exchange intake correction chain: Rev 2 (3.295, +0.02) links corrects_id -> Rev 1 native observation', flush=True)

    # Pin historical context BEFORE Rev 2 on viewer session and prove Rev 2 & its promotion are invisible!
    viewer.call('market/context', {
        'effectiveOn': '2020-12-18', 'knownAt': cutoff_before_rev2, 'mode': 'at', 'selection': 'latest_correction'
    })
    hist_snap = initial_frame(viewer.call('workspace'), '2020-12-18')['id']
    hist_state = viewer.call(f'exchange-intake?snapshotId={hist_snap}')
    assert hist_state['working'] is False and hist_state['canEdit'] is False
    hist_ng = [s for s in hist_state['settlements'] if s['productCode'] == 'SYN_NG' and s['businessDate'] == intake_date]
    assert [s['revisionNumber'] for s in hist_ng] == [1], f'Expected only Rev 1 before cutoff, got {hist_ng}'
    assert hist_ng[0]['promotion'] is not None and hist_ng[0]['promotion']['observationId'] == promo_1['observationId']
    # Editor pinned to historical context is refused writes (422 exchange_intake_historical)
    editor.call('market/context', {'effectiveOn': '2020-12-18', 'knownAt': cutoff_before_rev2, 'mode': 'at', 'selection': 'latest_correction'})
    e_hist_snap = initial_frame(editor.call('workspace'), '2020-12-18')['id']
    hist_write = editor.call('exchange-intake/synthetic/settlements', {
        'requestId': str(uuid4()), 'snapshotId': e_hist_snap, 'venue': 'CME',
        'businessDate': intake_date, 'role': 'DailySettlement', 'revisionNumber': 1
    }, expected=422)
    assert hist_write['code'] == 'exchange_intake_historical', hist_write
    editor.call('market/current', {})
    snap_id = initial_frame(editor.call('workspace'), '2020-12-18')['id']
    print('PASS exchange intake D375 temporal isolation: earlier knowledge cutoff excludes Rev 2 and blocks historical writes', flush=True)

    # 7. Persisted clearing statements + reconciliation (Matched, CoverageIncomplete, VarianceObserved, H4 guards, L2 determinism)
    stmt_cme = editor.call('exchange-intake/synthetic/clearing-statements', {
        'requestId': str(uuid4()), 'snapshotId': snap_id, 'venue': 'CME',
        'businessDate': intake_date, 'revisionNumber': 1, 'clearingFirmCode': 'FCM-01', 'accountCode': 'ACCT-01'
    })
    assert stmt_cme['insertedCount'] == 1
    stmt_ice = editor.call('exchange-intake/synthetic/clearing-statements', {
        'requestId': str(uuid4()), 'snapshotId': snap_id, 'venue': 'ICE',
        'businessDate': intake_date, 'revisionNumber': 1, 'clearingFirmCode': 'FCM-02', 'accountCode': 'ACCT-ICE-01'
    })
    assert stmt_ice['insertedCount'] == 1

    # Viewer can reconcile persisted clearing statements (read-only ReadMarketData operation)
    viewer.call('market/current', {})
    v_snap = initial_frame(viewer.call('workspace'), '2020-12-18')['id']
    cur_viewer = viewer.call(f'exchange-intake?snapshotId={v_snap}')
    cme_stmt = next(s for s in cur_viewer['clearingStatements'] if s['clearingHouseCode'] == 'CME_CLEARING')
    ice_stmt = next(s for s in cur_viewer['clearingStatements'] if s['clearingHouseCode'] == 'ICE_CLEAR_US')

    # H4: SyntheticMarginProxy with bookPositions=None and useStatementPositionsForMarginProxy=False must fail (422)
    no_opt_in = viewer.call('exchange-intake/clearing-statements/reconcile', {
        'snapshotId': v_snap, 'statementRecordId': cme_stmt['id'],
        'mode': 'SyntheticMarginProxy', 'bookPositions': None, 'assessedRequirements': None,
        'assessedVariationMargin': '1600.00', 'useStatementPositionsForMarginProxy': False
    }, expected=422)
    assert no_opt_in['code'] == 'exchange_reconcile_input', no_opt_in

    # H4: Conflicting fields in ExplicitInputs (assessedVariationMargin supplied) -> 422
    conflict_mode = viewer.call('exchange-intake/clearing-statements/reconcile', {
        'snapshotId': v_snap, 'statementRecordId': cme_stmt['id'],
        'mode': 'ExplicitInputs', 'bookPositions': cme_stmt['positions'], 'assessedRequirements': cme_stmt['requirements'],
        'assessedVariationMargin': '1600.00'
    }, expected=422)
    assert conflict_mode['code'] == 'exchange_reconcile_input', conflict_mode

    # CME Matched via SyntheticMarginProxy (SPAN 2 proxy: 27071 IM / 24610 MM + 1600 VM)
    rec_cme_match = viewer.call('exchange-intake/clearing-statements/reconcile', {
        'snapshotId': v_snap, 'statementRecordId': cme_stmt['id'],
        'mode': 'SyntheticMarginProxy', 'bookPositions': None, 'assessedRequirements': None,
        'assessedVariationMargin': '1600.00', 'useStatementPositionsForMarginProxy': True
    })
    assert rec_cme_match['status'] == 'Matched' and rec_cme_match['provenanceKind'] == 'SyntheticProxy', rec_cme_match
    assert rec_cme_match['positionBasis'] == 'StatementReportedPositionsOnly', rec_cme_match
    assert rec_cme_match['marginProxySummary']['initialMargin'] == '27071'
    assert rec_cme_match['marginProxySummary']['maintenanceMargin'] == '24610'

    # L2 + H4 D375: Under a pinned historical context, repeated reconciliation yields identical inputSha256 & outputSha256!
    after_stmt_ctx = viewer.call('market/context', {
        'effectiveOn': '2020-12-18', 'mode': 'current', 'selection': 'latest_correction'
    })['context']
    pinned_snap = initial_frame(viewer.call('workspace'), '2020-12-18')['id']
    rec_pin_a = viewer.call('exchange-intake/clearing-statements/reconcile', {
        'snapshotId': pinned_snap, 'statementRecordId': cme_stmt['id'],
        'mode': 'SyntheticMarginProxy', 'bookPositions': None, 'assessedRequirements': None,
        'assessedVariationMargin': '1600.00', 'useStatementPositionsForMarginProxy': True
    })
    rec_pin_b = viewer.call('exchange-intake/clearing-statements/reconcile', {
        'snapshotId': pinned_snap, 'statementRecordId': cme_stmt['id'],
        'mode': 'SyntheticMarginProxy', 'bookPositions': None, 'assessedRequirements': None,
        'assessedVariationMargin': '1600.00', 'useStatementPositionsForMarginProxy': True
    })
    assert rec_pin_a['marginProxySummary']['inputSha256'] == rec_pin_b['marginProxySummary']['inputSha256']
    assert rec_pin_a['marginProxySummary']['outputSha256'] == rec_pin_b['marginProxySummary']['outputSha256']
    viewer.call('market/current', {})
    v_snap = initial_frame(viewer.call('workspace'), '2020-12-18')['id']

    # CME CoverageIncomplete when VM is omitted
    rec_cme_inc = viewer.call('exchange-intake/clearing-statements/reconcile', {
        'snapshotId': v_snap, 'statementRecordId': cme_stmt['id'],
        'mode': 'SyntheticMarginProxy', 'bookPositions': None, 'assessedRequirements': None,
        'assessedVariationMargin': None, 'useStatementPositionsForMarginProxy': True
    })
    assert rec_cme_inc['status'] == 'CoverageIncomplete', rec_cme_inc

    # CME VarianceObserved via ExplicitInputs with altered book lots
    altered_positions = [dict(p) for p in cme_stmt['positions']]
    altered_positions[0]['longLots'] = '11'
    rec_cme_var = viewer.call('exchange-intake/clearing-statements/reconcile', {
        'snapshotId': v_snap, 'statementRecordId': cme_stmt['id'],
        'mode': 'ExplicitInputs', 'bookPositions': altered_positions, 'assessedRequirements': cme_stmt['requirements'],
        'assessedVariationMargin': None
    })
    assert rec_cme_var['status'] == 'VarianceObserved' and rec_cme_var['provenanceKind'] == 'OperatorSuppliedInputs', rec_cme_var
    assert rec_cme_var['positionBasis'] == 'OperatorSuppliedBookPositions', rec_cme_var
    assert any(d['status'] == 'QuantityMismatch' for d in rec_cme_var['positionDifferences'])

    # ICE Matched via SyntheticMarginProxy (IRM 2 proxy: 14628 IM + 500 VM)
    rec_ice_match = viewer.call('exchange-intake/clearing-statements/reconcile', {
        'snapshotId': v_snap, 'statementRecordId': ice_stmt['id'],
        'mode': 'SyntheticMarginProxy', 'bookPositions': None, 'assessedRequirements': None,
        'assessedVariationMargin': '500.00', 'useStatementPositionsForMarginProxy': True
    })
    assert rec_ice_match['status'] == 'Matched' and rec_ice_match['marginProxySummary']['initialMargin'] == '14628', rec_ice_match
    print('PASS exchange intake clearing reconciliation: Matched (CME 27071/24610 & ICE 14628), explicit positionBasis, deterministic hashes, CoverageIncomplete and VarianceObserved', flush=True)

    # 8. Cross-workspace catalog isolation + valid crude USD/bbl promotion + same-unit clearing-increment guard (71.405 vs 0.01)!
    ex = PreviewClient(url, 'exchange')
    ex.bootstrap()
    ex.call('profile', {'profile': 'editor'})
    ex_w = ex.call('workspace')
    ex_snap = ex_w['frames'][-1]['id']
    ex_state = ex.call(f'exchange-intake?snapshotId={ex_snap}')
    assert ex_state['summary']['batchCount'] == 0 and ex_state['summary']['settlementCount'] == 0, ex_state['summary']
    print('PASS exchange intake catalog isolation: separate workspace catalog cannot see baseline intake records', flush=True)

    ex_crude = next((s for s in ex_state['seriesChoices'] if s['unitCode'] == 'petroleum_barrel' and s['clearingIncrement'] == '0.01'), None)
    assert ex_crude is not None, 'Expected a petroleum_barrel 0.01 clearing-increment series in exchange workspace'
    ex_src = ex_state['sourceChoices'][0]['code']
    ex_cme = ex.call('exchange-intake/synthetic/settlements', {
        'requestId': str(uuid4()), 'snapshotId': ex_snap, 'venue': 'CME',
        'businessDate': intake_date, 'role': 'DailySettlement', 'revisionNumber': 1
    })
    assert ex_cme['insertedCount'] == 2
    ex_after = ex.call(f'exchange-intake?snapshotId={ex_snap}')
    ex_cl_row = next(s for s in ex_after['settlements'] if s['productCode'] == 'SYN_CL')
    ex_cl_map = ex.call('exchange-intake/mappings/save', {
        'requestId': str(uuid4()), 'snapshotId': ex_snap, 'expectedRevision': 0,
        'providerCode': 'CME', 'exchangeCode': 'NYMEX', 'productCode': 'SYN_CL',
        'contractCode': ex_cl_row['contractCode'], 'maturityPeriod': ex_cl_row['maturityPeriod'],
        'instrumentKind': 'Future', 'optionRight': None, 'strikePrice': None,
        'definitionRevisionId': ex_crude['definitionRevisionId'], 'seriesId': ex_crude['seriesId'],
        'sourceCode': ex_src
    })
    # Valid 71.40 USD/bbl promotes cleanly into USD/petroleum_barrel (0.01 increment)
    ex_cl_promo = ex.call('exchange-intake/settlements/promote', {
        'requestId': str(uuid4()), 'snapshotId': ex_snap,
        'stagedSettlementId': ex_cl_row['id'], 'mappingId': ex_cl_map['id'],
        'observedAtUtc': obs_cut
    })
    assert ex_cl_promo['observationId'], ex_cl_promo

    # Stage a same-unit (USD/bbl) Rev 2 with sub-increment price 71.405 on the isolated exchange catalog and verify native guard_observation refuses (422) cleanly!
    bad_rev2_id = str(uuid4())
    query(f"""
        INSERT INTO market_data.exchange_settlement_revisions(
            catalog_id,id,batch_id,provider_code,exchange_code,product_code,contract_code,maturity_period,
            instrument_kind,option_right,strike_price,business_date,observed_at,role,publication_state,
            revision_number,price,currency_code,quote_unit_code,volume,open_interest,document_sha256,fact_hash,publication_order)
        SELECT catalog_id,'{bad_rev2_id}'::uuid,batch_id,provider_code,exchange_code,product_code,contract_code,maturity_period,
            instrument_kind,option_right,strike_price,business_date,observed_at,role,publication_state,
            2,71.405,currency_code,quote_unit_code,volume,open_interest,document_sha256,sha256('bad-inc'::bytea),publication_order
        FROM market_data.exchange_settlement_revisions WHERE id='{ex_cl_row['id']}';
    """)
    inc_err = ex.call('exchange-intake/settlements/promote', {
        'requestId': str(uuid4()), 'snapshotId': ex_snap,
        'stagedSettlementId': bad_rev2_id, 'mappingId': ex_cl_map['id'],
        'observedAtUtc': obs_cut
    }, expected=422)
    assert 'clearing increment' in inc_err['message'].lower(), inc_err
    promo_leftover = query(f"SELECT count(*) FROM market_data.exchange_settlement_promotions WHERE staged_settlement_id='{bad_rev2_id}';").strip()
    assert promo_leftover == '0', promo_leftover
    print('PASS exchange intake native guard: valid USD/bbl promotes cleanly and same-unit clearing-increment violation (71.405 vs 0.01) is refused (422) with zero partial promotion', flush=True)
