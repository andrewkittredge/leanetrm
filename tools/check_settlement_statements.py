"""Counterparty settlement statements over issued gas trade bills, through the native operations (D515).

Two synthetic January 2021 gas trades between the fixture's second entity and second counterparty, both admitted under
their agreement entity_2_party_2 (other checks in the same preview book January gas with the first pair):

- A buys 100 a day on 1 and 2 January, pays 3.00 due 2 February 00:00 UTC and receives a 0.10 fee due 3 February:
  -300 and +10 a day.
- B sells 50 a day on the same days and receives 4.00 due 2 February 12:00 UTC: +200 a day.

Summed by hand: pay -600 (A), receive +400 (B) and +20 (A's fee). A later correction of A's 1 January quantity to
98 adds a pay-direction contribution of +6 due 2 March.
"""
import json
from datetime import datetime, timedelta
from uuid import uuid4
from zoneinfo import ZoneInfo
from preview_client import PreviewClient, initial_frame
from synthetic_side_calendars import side_calendar_policy
from check_physical_operations import january_delivery_frame

MONTH = '2021-01-01'
AGREEMENT = 'entity_2_party_2'
PARTIES = {'legalEntityId': 'd4000000-0000-0000-0000-000000000002', 'legalEntityRevision': 1,
           'counterpartyId': 'd5000000-0000-0000-0000-000000000002', 'counterpartyRevision': 1}
DAYS = ('2021-01-01', '2021-01-02')


def run_checks(url, query, manifest):
    c = PreviewClient(url); c.bootstrap(); c.call('profile', {'profile': 'trader'})
    # The contracts officer works in its own session, so the trader's retained views stay its own.
    e = PreviewClient(url); e.bootstrap(); e.call('profile', {'profile': 'editor'})
    workspace = c.call('workspace')
    before = {'snapshotId': initial_frame(workspace, '2020-12-18')['id'], 'convention': 'physical_gas_fixed_quantity_v4', 'knowledgeMode': 'current'}
    after = {**before, 'snapshotId': january_delivery_frame(workspace)}
    catalog = c.call('gas/catalog', before)
    calendar = next(row['reference'] for row in catalog['sideCalendars'] if row['code'] == 'test_utc_every_day')
    point = next(p for p in catalog['locations'] if p['deliveryPoint'] == 'synthetic_gas_point_a')

    def policy(payment):
        return side_calendar_policy(calendar, delivery=True, observation=False, payment=payment)

    def book(direction, quantity, cash):
        terms = {**before, **PARTIES, 'operationId': str(uuid4()), 'bookId': catalog['books'][0]['id'],
                 'definitionRevisionId': point['definitionRevisionId'], 'gasSetupId': catalog['gasSetupId'], 'discounting': False,
                 'profile': 'fixed_gas_composition_v1',
                 'physicalSides': [{'code': 'gas', 'pipeline': point['pipeline'], 'zone': point['zone'], 'deliveryPoint': point['deliveryPoint'],
                                    'product': point['product'], 'direction': direction, 'deliveryFrom': DAYS[0], 'deliveryTo': '2021-01-03',
                                    'quantityBasis': 'per_operating_day', 'quantity': quantity, 'link': None, 'calendarPolicy': policy(False)}],
                 'cashSides': [{'share': '1', 'source': 'gas', 'stage': 'delivery', 'tariffCode': None, 'calendarPolicy': policy(True), **side}
                               for side in cash]}
        return c.call('gas/composition/book', terms)['tradeId']

    def statements(view=after, **filters):
        return c.call('settlements/statements/read', dict(context=view, month=MONTH, **{'legalEntityId': PARTIES['legalEntityId'],
                                                                                       'counterpartyId': PARTIES['counterpartyId'], **filters}))

    def scope(view=after):
        (only,) = statements(view)['scopes']
        assert (only['agreement']['code'], only['legalEntity']['id'], only['counterparty']['id']) == (
            AGREEMENT, PARTIES['legalEntityId'], PARTIES['counterpartyId']), only
        return only

    def missing(value):
        return sorted((e['tradeId'], e['code'], e['detail']) for e in value['exceptions'])

    # Reading statements and recording terms are separate, explicit authorities.
    officer = query("SELECT string_agg(p.permission,',' ORDER BY p.permission) FROM security.role_permissions p "
                    "JOIN security.roles r ON r.id=p.role_id WHERE r.code='settlement_officer';").strip()
    assert officer == 'ReadGasOwnedHoldings,ReadMarketData,ReadPhysical,ReadRecInventory,ReadSettlementStatements,ReadTradeParties,ReadTrades', officer
    assert c.call('settlements/statements/read', dict(context=after, month=MONTH, legalEntityId=None, counterpartyId=None), expected=403)
    granted = []
    for role, capability in (('trader', 'ReadSettlementStatements'), ('market_data_editor', 'ReadTrades'), ('market_data_editor', 'ManageAgreements')):
        if query(f"INSERT INTO security.role_permissions SELECT id,'{capability}' FROM security.roles WHERE code='{role}' "
                 f"ON CONFLICT DO NOTHING RETURNING permission;").strip():
            granted.append((role, capability))
    print('PASS settlement statement reads need their own permission; the settlement officer role is granted it with the trade-reader prerequisites', flush=True)

    a = book('receive', '100', [{'code': 'payment', 'role': 'consideration', 'direction': 'pay', 'price': '3', 'paymentAt': '2021-02-02T00:00:00Z'},
                                {'code': 'fee', 'role': 'fee', 'direction': 'receive', 'price': '0.1', 'paymentAt': '2021-02-03T00:00:00Z'}])
    b = book('deliver', '50', [{'code': 'payment', 'role': 'consideration', 'direction': 'receive', 'price': '4', 'paymentAt': '2021-02-02T12:00:00Z'}])

    unset = scope()
    assert (unset['state'], unset['refusal'], unset['terms'], unset['dueRows']) == ('refused', 'settlement_terms_required', None, []), unset
    assert missing(unset) == sorted([(a, 'trade_bill_missing', 'incomplete'), (b, 'trade_bill_missing', 'incomplete')]), unset['exceptions']
    assert c.call('settlements/statements/read', dict(context=after, month='2021-01-02', legalEntityId=None, counterpartyId=None),
                  expected=422)['code'] == 'settlement_statement_input'
    assert unset in statements(legalEntityId=None, counterpartyId=None)['scopes'] and unset in statements(counterpartyId=None)['scopes']
    print('PASS a month without terms is refused per statement, naming each trade whose monthly bill is not issued', flush=True)

    # Terms are recorded by a contracts officer against the agreement's current revision.
    directory = e.call('desk/settlement-terms/read', {'snapshotId': after['snapshotId']})
    assert (directory['terms'], directory['canEdit'], directory['products']) == ([], True, ['physical_gas']), directory
    agreement = next(row for row in e.call('desk/directory', {'snapshotId': after['snapshotId']})['agreements'] if row['code'] == AGREEMENT)
    # The editor offers each agreement's current revision that covers gas, the one terms are recorded against.
    assert {'id': agreement['id'], 'code': AGREEMENT, 'name': agreement['name'], 'revision': agreement['revision']} in directory['agreements'], directory['agreements']
    gross = dict(agreementId=agreement['id'], effectiveMonth='2021-01-01', procedure='gross_each_payee_invoices_v1', scopePolicy='agreement_delivery_month_v1',
                 products=['physical_gas'], dueGrouping='due_instant_v1', clock=None, taxTreatment='no_tax_lines_v1', expectedRevision=0)

    def save(record, operation=None, expected=200):
        return e.call('desk/settlement-terms', dict(operationId=operation or str(uuid4()), record=record), expected=expected)

    for change, code in [(dict(effectiveMonth='2021-01-02'), 'settlement_terms_input'), (dict(products=['financial_swap']), 'settlement_terms_product'),
                         (dict(procedure='net_whoever_v1'), 'settlement_terms_policy'), (dict(dueGrouping='due_date_in_zone_v1'), 'settlement_terms_clock'),
                         (dict(taxTreatment='inferred'), 'settlement_terms_policy'), (dict(procedure=None), 'settlement_terms_policy')]:
        assert save({**gross, **change}, expected=422)['code'] == code, change
    operation = str(uuid4())
    first = save(gross, operation)
    assert (first['agreementCode'], first['revision']) == (AGREEMENT, 1), first
    assert save(gross, operation) == first and save(gross) == first
    # The same terms written differently are the same fact.
    assert save({**gross, 'agreementId': agreement['id'].upper()}) == first
    assert save({**gross, 'procedure': 'net_we_issue_v1'}, operation, expected=409)['code'] == 'desk_request_conflict'
    assert save({**gross, 'procedure': 'net_we_issue_v1'}, expected=409)['code'] == 'desk_stale'
    assert c.call('desk/settlement-terms', dict(operationId=str(uuid4()), record=gross), expected=403)
    print('PASS terms are validated, idempotent and revisioned against the expected head; only an agreement manager records them', flush=True)

    waiting = scope()
    assert (waiting['state'], waiting['refusal'], waiting['terms']['revision'], waiting['terms']['nets']) == ('incomplete', None, 1, False), waiting
    assert missing(waiting) == sorted([(a, 'trade_bill_missing', 'incomplete'), (b, 'trade_bill_missing', 'incomplete')])

    quantities = {a: '100', b: '50'}
    allocations = {}

    def allocation(trade, obligation, day, value=None, previous=None):
        recorded = c.call('gas/quantities/record', dict(context=after, tradeId=trade, expectedRevision=1, operationId=str(uuid4()), obligationId=obligation,
                                                        day=day, quantity=value or quantities[trade], kind='allocated', status='final',
                                                        expectedPreviousId=previous, evidence='Synthetic final allocation'))
        allocations[trade, day] = recorded
        return recorded

    def obligation_of(trade):
        return c.call('gas/quantities/read', dict(context=after, tradeId=trade, selectionPolicy='operational_projection_v1'))['rows'][0]['obligationId']

    def bill(trade, slots):
        obligation = obligation_of(trade)
        for day in DAYS:
            allocation(trade, obligation, day)
            for slot in slots:
                determine(trade, slot, day)
        issue(trade)

    def determine(trade, slot, day, reason=None):
        p = dict(context=after, tradeId=trade, expectedRevision=1, cashSlot=slot, day=day, selectionPolicy='final_allocated_billing_v1',
                 profile='gas_final_daily_fixed_cash_v1', decimalPlaces=2, roundingPolicy='currency_minor_units_to_even_v1')
        value = c.call('gas/billing/preview', p)
        return c.call('gas/billing/determine', dict(preview=p, operationId=str(uuid4()), previewHash=value['previewHash'], sourceId=value['sourceId'],
                      expectedPreviousId=value['previousId'], correctionDueAt='2021-03-02T00:00:00Z' if reason else None, reason=reason,
                      evidence='Synthetic billing review'))

    def issue(trade):
        reviewed = dict(context=after, tradeId=trade, expectedRevision=1, month=MONTH, scopePolicy='gas_trade_month_gross_v1')
        value = c.call('gas/bills/preview', reviewed)
        return c.call('gas/bills/issue', dict(preview=reviewed, operationId=str(uuid4()), previewHash=value['previewHash'],
                      contentDigest=value['contentDigest'], expectedPreviousId=value['previousId'], evidence='Synthetic monthly bill review'))

    bill(a, (1, 2))
    partial = scope()
    assert (partial['state'], missing(partial)) == ('incomplete', [(b, 'trade_bill_missing', 'incomplete')]), partial
    assert sorted((l['tradeId'], l['direction'], l['dueAt'][:19], l['amount']) for l in partial['lines']) == sorted([
        (a, 'pay', '2021-02-02T00:00:00', '-600'), (a, 'receive', '2021-02-03T00:00:00', '20')]), partial['lines']
    bill(b, (1,))
    ready = scope()
    assert (ready['state'], ready['refusal'], ready['exceptions'], ready['notCovered']) == ('ready', None, [], []), ready
    rows = lambda value: [(r['currency'], r['dueGroup'], r['receive'], r['pay'], r['net']) for r in value['dueRows']]
    assert rows(ready) == [('usd', '2021-02-02T00:00:00.0000000Z', '0', '-600', None), ('usd', '2021-02-02T12:00:00.0000000Z', '400', '0', None),
                           ('usd', '2021-02-03T00:00:00.0000000Z', '20', '0', None)], rows(ready)
    retained = {**after, 'knowledgeMode': 'retained', 'contextId': statements()['context']['contextId']}
    print('PASS a gross statement totals issued trade bills by direction and due instant, with no net amount, '
          'under terms saved after the view\'s business time', flush=True)

    # A later revision for the same month elects netting by local due date under one exact published clock.
    clock = query("SELECT json_build_object('catalogId',c.catalog_id,'revisionId',c.revision_id,'code',c.clock_code,'kind',k.kind,'zone',k.iana_zone,"
                  "'offset',k.fixed_offset_seconds)::text FROM ref_data.clock_captures c JOIN ref_data.clock_rules k "
                  "ON(k.catalog_id,k.revision_id,k.code)=(c.catalog_id,c.revision_id,c.clock_code) ORDER BY c.clock_code LIMIT 1;").strip()
    clock = json.loads(clock)

    def local(instant):
        moment = datetime.fromisoformat(instant)
        return (moment.astimezone(ZoneInfo(clock['zone'])) if clock['kind'] == 'iana' else moment + timedelta(seconds=clock['offset'])).date().isoformat()

    net = save({**gross, 'procedure': 'net_we_issue_v1', 'dueGrouping': 'due_date_in_zone_v1', 'expectedRevision': 1,
                'clock': {key: clock[key] for key in ('catalogId', 'revisionId', 'code')}})
    assert net['revision'] == 2, net
    netted = scope()
    assert (netted['state'], netted['terms']['revision'], netted['terms']['nets']) == ('ready', 2, True), netted
    expected = {}
    for due, direction, amount in [('2021-02-02T00:00:00+00:00', 'pay', -600), ('2021-02-02T12:00:00+00:00', 'receive', 400),
                                   ('2021-02-03T00:00:00+00:00', 'receive', 20)]:
        receive, pay = expected.get(local(due), (0, 0))
        expected[local(due)] = (receive + (amount if direction == 'receive' else 0), pay + (amount if direction == 'pay' else 0))
    assert rows(netted) == [('usd', day, str(receive), str(pay), str(receive + pay)) for day, (receive, pay) in sorted(expected.items())], rows(netted)
    # A view whose knowledge precedes the second revision keeps the gross statement it saw.
    assert rows(scope(retained)) == rows(ready)
    print('PASS a later terms revision nets by local due date; an earlier knowledge cutoff keeps the statement it knew', flush=True)

    # A correction after the bill is named until its trade adjustment note carries it, then lands in its own due group.
    allocation(a, obligation_of(a), DAYS[0], '98', allocations[a, DAYS[0]]['revisionId'])
    assert determine(a, 1, DAYS[0], 'quantity_correction')['contribution'] == '6'
    pending = scope()
    assert (pending['state'], missing(pending)) == ('ready', [(a, 'trade_adjustment_pending', None)]), pending
    issue(a)
    adjusted = scope()
    assert adjusted['exceptions'] == [] and rows(adjusted)[-1] == ('usd', local('2021-03-02T00:00:00+00:00'), '0', '6', '6'), rows(adjusted)
    print('PASS a correction is named until its adjustment note is issued, then keeps its sign in its own due group', flush=True)
    # Only the grants this check added are withdrawn.
    for role, capability in granted:
        query(f"DELETE FROM security.role_permissions p USING security.roles r WHERE r.id=p.role_id AND r.code='{role}' AND p.permission='{capability}';")
