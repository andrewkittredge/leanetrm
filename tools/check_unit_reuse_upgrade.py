#!/usr/bin/env python3
"""Populated upgrade checks for D516 migrations 0468 (heat-rate calls) and 0469 (REC forwards)."""
from copy import deepcopy
import json
from uuid import uuid4
from check_reference_editing import main
from check_heat_rate_call_storage import BOOKED_AT, exercise
from preview_fixture import fixture, trading_fixture, trade_booking


def qualification():
    retained = {}

    def runtime(query, manifest, sql, actor='trader'):
        token = query("SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
            f"'https://preview.invalid','{actor}','human_interactive','{manifest['tenantId']}','{manifest['workspaceId']}',NULL,'preview_runtime',120);")
        return query('\\set VERBOSITY verbose\nBEGIN;SET LOCAL SESSION AUTHORIZATION preview_runtime;'
            f"SELECT security.use_context('{token}');" + sql + 'COMMIT;')

    def before(query, migration):
        if migration.name == '0468_heat_rate_call_instrument_reuse.sql':
            root = migration.parents[2]
            reference, market, security, manifest = fixture(root)
            from seed_fixture_market import load_market
            query(reference)
            security = load_market(query, market, security, manifest)
            if security:
                query(security)
            catalog = manifest['catalogId']
            query(trading_fixture(catalog))
            terms = dict(definitionRevisionId=manifest['revisionId'], referenceCatalogId=manifest['referenceCatalogId'],
                referenceRevisionId=manifest['referenceRevisionId'], quantity='50', capacityQuantity='test_power_quantity',
                powerCurve='local_power', fuelCurve='local_gas', heatRate='7.5', strike='3',
                exerciseStyle='daily_automatic_cash_exercise_v1', model='spread_call_kirk_lognormal_v1',
                dayCount='act_365_fixed_instant_v1', deliveryFrom='2021-02-01', deliveryTo='2021-02-04',
                clock='test_utc', intervalMinutes=60,
                hours=dict(membership='all', touProduct=None, touVersion=None, calendar='test_business'),
                exerciseRule=dict(implementation='business_day_lead_local_cutoff_v1', leadBusinessDays=1, localCutoff='15:00', calendar='test_business'),
                paymentRule=dict(frequency='monthly', rule='days_after_period_end', days=10, dayOfMonth=None,
                    dayBasis='calendar_days', shortMonth=None, adjustment='unadjusted', calendar=None, implementation='monthly_payment_date_rules_v1'))
            body = dict(operationId=str(uuid4()), convention='heat_rate_call_trade_v1',
                bookId='d1000000-0000-0000-0000-000000000001', **trade_booking(), reason='Legacy pre-0468 option', terms=terms)
            prepared = dict(instrumentId=str(uuid4()), exercises=[
                exercise('2021-02-01', '2021-01-29T15:00:00.000000Z'),
                exercise('2021-02-02', '2021-02-01T15:00:00.000000Z'),
                exercise('2021-02-03', '2021-02-02T15:00:00.000000Z')])
            literal = lambda v: json.dumps(v).replace("'", "''")
            legacy = json.loads(runtime(query, manifest,
                f"SELECT security.book_heat_rate_call('{catalog}','{literal(body)}'::jsonb,'{literal(prepared)}'::jsonb,'{BOOKED_AT}');"))
            assert legacy['changed'] is True and 'bindingId' not in legacy, legacy
            legacy2_body = deepcopy(body)
            legacy2_body.update(operationId=str(uuid4()), bookId='d1000000-0000-0000-0000-000000000002', reason='Second legacy pre-0468 option')
            legacy2_body['terms']['quantity'] = '30'
            legacy2 = json.loads(runtime(query, manifest,
                f"SELECT security.book_heat_rate_call('{catalog}','{literal(legacy2_body)}'::jsonb,'{literal(dict(prepared, instrumentId=str(uuid4())))}'::jsonb,'{BOOKED_AT}');"))
            assert legacy2['changed'] is True and legacy2['instrumentId'] != legacy['instrumentId'], (legacy, legacy2)
            retained.update(manifest=manifest, body=body, prepared=prepared, legacy=legacy, legacy2=legacy2)

    def after(query, _):
        manifest = retained['manifest']
        catalog = manifest['catalogId']
        body = retained['body']
        prepared = retained['prepared']
        legacy = retained['legacy']
        legacy2 = retained['legacy2']
        literal = lambda v: json.dumps(v).replace("'", "''")
        book = lambda b, p, at=BOOKED_AT: f"SELECT security.book_heat_rate_call('{catalog}','{literal(b)}'::jsonb,'{literal(p)}'::jsonb,'{at}');"

        # 1. Legacy pre-0468 rows remained untouched (immutable triggers stayed active); generated economic columns backfilled.
        state = query(f"SELECT (r.binding_id IS NULL)::text || '|' || (r.trade_facts IS NULL)::text || '|' || "
                      f"(h.economic_terms IS NOT NULL AND octet_length(h.economic_hash)=32)::text "
                      f"FROM trading.heat_rate_call_trade_revisions r JOIN trading.heat_rate_call_instruments h USING(catalog_id,instrument_id) "
                      f"WHERE r.trade_id='{legacy['tradeId']}';")
        assert state == 'true|true|true', state

        # 2. Exact trade-fact retry against legacy pre-0468 trade under a new operationId stays a D238 no-op.
        again = deepcopy(body); again.update(operationId=str(uuid4()), reason='Retry after 0468')
        again['terms'].update(strike='3.00', heatRate='7.50')
        no_op = json.loads(runtime(query, manifest, book(again, dict(prepared, instrumentId=str(uuid4())))))
        assert no_op == {**legacy, 'operationId': again['operationId'], 'bindingId': legacy['instrumentId'], 'changed': False}, no_op

        # 3. New post-0468 trade in Book B with opposite capacity reuses the first legacy pre-0468 instrument_id with a fresh binding_id.
        reused_body = deepcopy(body)
        reused_body.update(operationId=str(uuid4()), bookId='d1000000-0000-0000-0000-000000000002', reason='Post-0468 cross-book reuse')
        reused_body['terms'].update(quantity='-25', strike='3.00', heatRate='7.50')
        reused = json.loads(runtime(query, manifest, book(reused_body, dict(prepared, instrumentId=str(uuid4())))))
        assert reused['changed'] is True and reused['tradeId'] not in (legacy['tradeId'], legacy2['tradeId']), reused
        assert reused['instrumentId'] == legacy['instrumentId'], (legacy, reused)
        assert reused['bindingId'] and reused['bindingId'] != legacy['instrumentId'], reused
        assert query("SELECT (SELECT count(*) FROM trading.heat_rate_call_instruments)||'/'||(SELECT count(*) FROM trading.heat_rate_call_trade_revisions);") == '2/3'

        # 4. Post-0468 instrument booked at T2 then reused at earlier snapshot T1 stays visible at T1 (D375).
        later_body = deepcopy(body)
        later_body.update(operationId=str(uuid4()), reason='Post-0468 at T2')
        later_body['terms'].update(strike='4', quantity='10')
        later = json.loads(runtime(query, manifest, book(later_body, dict(prepared, instrumentId=str(uuid4())), at='2020-12-16T16:00:00Z')))
        earlier_body = deepcopy(later_body)
        earlier_body.update(operationId=str(uuid4()), bookId='d1000000-0000-0000-0000-000000000002', reason='Post-0468 at T1')
        earlier_body['terms']['quantity'] = '15'
        earlier = json.loads(runtime(query, manifest, book(earlier_body, dict(prepared, instrumentId=str(uuid4())), at='2020-12-15T16:00:00Z')))
        assert earlier['instrumentId'] == later['instrumentId'] and earlier['bindingId'] != later['bindingId'], (later, earlier)
        assert query(f"SELECT effective_at <= '2020-12-15T16:00:00Z'::timestamptz FROM trading.instruments WHERE id='{later['instrumentId']}';") == 't'

        # 5. Position reads project both legacy trades (binding_id == instrument_id) and post-0468 trades together cleanly at T1.
        context = runtime(query, manifest, f"SELECT security.resolve_operation_context('{catalog}','2020-12-15',NULL);")
        selected = f"SELECT security.use_market_context('{catalog}','{context}');SELECT security.use_trading_context('{catalog}','2020-12-15T23:59:59.999999Z');"
        held = json.loads(runtime(query, manifest, selected + f"SELECT security.read_heat_rate_call_positions('{catalog}',ARRAY[]::uuid[],ARRAY[]::uuid[],NULL);"))
        by_trade = {row['head']['trade_id']: row['head'] for row in held}
        assert by_trade[legacy['tradeId']]['instrument_id'] == legacy['instrumentId'] and by_trade[legacy['tradeId']]['binding_id'] == legacy['instrumentId']
        assert by_trade[legacy2['tradeId']]['instrument_id'] == legacy2['instrumentId'] and by_trade[legacy2['tradeId']]['binding_id'] == legacy2['instrumentId']
        assert by_trade[reused['tradeId']]['instrument_id'] == legacy['instrumentId'] and by_trade[reused['tradeId']]['binding_id'] == reused['bindingId']
        assert by_trade[earlier['tradeId']]['instrument_id'] == later['instrumentId'] and by_trade[earlier['tradeId']]['binding_id'] == earlier['bindingId']
        assert later['tradeId'] not in by_trade

        # 6. Migration 0469 REC forward generated economic columns and binding index are present and operational.
        assert query("SELECT count(*) FROM information_schema.columns WHERE table_schema='trading' AND table_name='rec_forward_instruments' AND column_name IN('economic_terms','economic_hash') AND is_generated='ALWAYS';") == '2'
        assert query("SELECT count(*) FROM pg_indexes WHERE schemaname='trading' AND tablename='rec_forward_trade_revisions' AND indexname='rec_forward_trade_revisions_binding_key';") == '1'
        print('PASS populated unit-reuse upgrade (0467 -> 0468 -> 0469): legacy pre-0468 trades stay immutable and coexist, exact-fact retries stay no-ops, post-0468 bookings reuse legacy instrument_ids, and T2->T1 earlier-snapshot reuse preserves D375 visibility', flush=True)

    # Fixture is already seeded inside `before` prior to 0468; supply a no-op factory for the post-migration hook.
    main(checks=after, before_migration=before, fixture_factory=lambda _root: ('', '', '', {}))


if __name__ == '__main__':
    qualification()
