"""Counterparty settlement statements over issued gas trade bills, through the native operations (D515).

Two synthetic January 2021 gas trades between the fixture's second entity and second counterparty, both admitted under
their agreement entity_2_party_2 (other checks in the same preview book January gas with the first pair):

- A buys 100 a day on 1 and 2 January, pays 3.00 due 2 February 00:00 UTC and receives a 0.10 fee due 3 February:
  -300 and +10 a day.
- B sells 50 a day on the same days and receives 4.00 due 2 February 12:00 UTC: +200 a day.

Summed by hand: pay -600 (A), receive +400 (B) and +20 (A's fee). A later correction of A's 1 January quantity to
98 adds a pay-direction contribution of +6 due 2 March.

Documents (D523) are then issued in one series of the second entity: a net statement over all four lines (receive +420,
pay -594, net -174), and, after further corrections, its adjustments. A third trade C under the second entity's agreement
with the first counterparty sells 10 a day at 5.00: a gross invoice of +100, then a credit note of -10 after its 1 January
quantity is corrected to 8.
"""
import json
from concurrent.futures import ThreadPoolExecutor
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
# The same legal entity's agreement with the first counterparty: another statement in the same document series.
OTHER_AGREEMENT = 'entity_2_party_1'
OTHER = {**PARTIES, 'counterpartyId': 'd5000000-0000-0000-0000-000000000001'}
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

    def book(direction, quantity, cash, parties=PARTIES):
        terms = {**before, **parties, 'operationId': str(uuid4()), 'bookId': catalog['books'][0]['id'],
                 'definitionRevisionId': point['definitionRevisionId'], 'gasSetupId': catalog['gasSetupId'], 'discounting': False,
                 'profile': 'fixed_gas_composition_v1',
                 'physicalSides': [{'code': 'gas', 'pipeline': point['pipeline'], 'zone': point['zone'], 'deliveryPoint': point['deliveryPoint'],
                                    'product': point['product'], 'direction': direction, 'deliveryFrom': DAYS[0], 'deliveryTo': '2021-01-03',
                                    'quantityBasis': 'per_operating_day', 'quantity': quantity, 'link': None, 'calendarPolicy': policy(False)}],
                 'cashSides': [{'share': '1', 'source': 'gas', 'stage': 'delivery', 'tariffCode': None, 'calendarPolicy': policy(True), **side}
                               for side in cash]}
        return c.call('gas/composition/book', terms)['tradeId']

    def statements(view=after, parties=PARTIES, **filters):
        return c.call('settlements/statements/read', dict(context=view, month=MONTH, **{'legalEntityId': parties['legalEntityId'],
                                                                                       'counterpartyId': parties['counterpartyId'], **filters}))

    def scope(view=after, parties=PARTIES, agreement=AGREEMENT):
        (only,) = statements(view, parties)['scopes']
        assert (only['agreement']['code'], only['legalEntity']['id'], only['counterparty']['id']) == (
            agreement, parties['legalEntityId'], parties['counterpartyId']), only
        return only

    def missing(value):
        return sorted((e['tradeId'], e['code'], e['detail']) for e in value['exceptions'])

    # Reading statements and recording terms are separate, explicit authorities.
    officer = query("SELECT string_agg(p.permission,',' ORDER BY p.permission) FROM security.role_permissions p "
                    "JOIN security.roles r ON r.id=p.role_id WHERE r.code='settlement_officer';").strip()
    # D523 adds issuing to the officer, and keeps document setup with its own opt-in administrator.
    assert officer == ('IssueSettlementDocuments,ReadGasOwnedHoldings,ReadMarketData,ReadPhysical,ReadRecInventory,ReadSettlementStatements,'
                       'ReadTradeParties,ReadTrades'), officer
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

    def determine(trade, slot, day, reason=None, due='2021-03-02T00:00:00Z'):
        p = dict(context=after, tradeId=trade, expectedRevision=1, cashSlot=slot, day=day, selectionPolicy='final_allocated_billing_v1',
                 profile='gas_final_daily_fixed_cash_v1', decimalPlaces=2, roundingPolicy='currency_minor_units_to_even_v1')
        value = c.call('gas/billing/preview', p)
        return c.call('gas/billing/determine', dict(preview=p, operationId=str(uuid4()), previewHash=value['previewHash'], sourceId=value['sourceId'],
                      expectedPreviousId=value['previousId'], correctionDueAt=due if reason else None, reason=reason,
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
    clock_ref = {key: clock[key] for key in ('catalogId', 'revisionId', 'code')}
    granted += documents(url, query, c, e, workspace, before, after, retained, dict(
        scope=scope, save=save, gross=gross, clock=clock_ref, local=local, rows=rows, book=book, allocation=allocation, allocations=allocations,
        obligation_of=obligation_of, determine=determine, issue=issue, quantities=quantities, a=a, b=b))
    # Only the grants this check added are withdrawn.
    for role, capability in granted:
        query(f"DELETE FROM security.role_permissions p USING security.roles r WHERE r.id=p.role_id AND r.code='{role}' AND p.permission='{capability}';")


def documents(url, query, c, e, workspace, before, after, retained, f):
    """Document series, billing details and the counterparty documents issued over the statements above (D523)."""
    granted = []
    roles = {code: query(f"SELECT string_agg(p.permission,',' ORDER BY p.permission) FROM security.role_permissions p "
                         f"JOIN security.roles r ON r.id=p.role_id WHERE r.code='{code}';").strip() for code in ('settlement_administrator',)}
    assert roles['settlement_administrator'] == ('ManageBillingDetails,ManageDocumentSeries,ReadGasOwnedHoldings,ReadMarketData,ReadPhysical,'
                                                 'ReadRecInventory,ReadSettlementStatements,ReadTradeParties,ReadTrades'), roles
    assert query("SELECT count(*) FROM security.role_grants g JOIN security.roles r ON r.id=g.role_id "
                 "WHERE r.code IN('settlement_officer','settlement_administrator');").strip() == '0'
    source = {'snapshotId': after['snapshotId']}
    scope, local, rows = f['scope'], f['local'], f['rows']

    def series_command(record, operation=None, expected=200, client=e):
        return client.call('desk/document-series', dict(operationId=operation or str(uuid4()), record=record), expected=expected)

    def details_command(record, operation=None, expected=200, client=e):
        return client.call('desk/billing-details', dict(operationId=operation or str(uuid4()), record=record), expected=expected)

    def details(kind, party, **change):
        return {**dict(partyKind=kind, partyId=party, effectiveAt='2020-01-01T00:00:00Z', addressLines=['1 Synthetic Way', 'Example City'],
                       countryCode='US', invoiceContact='Synthetic settlements desk', taxRegistration=None, expectedRevision=0), **change}

    record = dict(code='syn_entity_2_gas', legalEntityId=PARTIES['legalEntityId'], prefix='SYN-', width=6, firstNumber=1, clock=f['clock'])
    assert series_command(record, expected=403) and details_command(details('legal_entity', PARTIES['legalEntityId']), expected=403)
    for role, capability in (('trader', 'IssueSettlementDocuments'), ('market_data_editor', 'ManageDocumentSeries'),
                             ('market_data_editor', 'ManageBillingDetails')):
        if query(f"INSERT INTO security.role_permissions SELECT id,'{capability}' FROM security.roles WHERE code='{role}' "
                 f"ON CONFLICT DO NOTHING RETURNING permission;").strip():
            granted.append((role, capability))
    assert series_command(record, client=c, expected=403) and details_command(details('legal_entity', PARTIES['legalEntityId']), client=c, expected=403)
    print('PASS issuing is the settlement officer\'s; series and billing details need the opt-in settlement administrator\'s permissions', flush=True)

    # A capture covers its end instant, as the statement reads the clock, and nothing after it: a due instant or document
    # time the statement places is one an issue can place.
    ends = query("SELECT settlement_data.clock_local_date(c.catalog_id,c.revision_id,c.clock_code,(c.payload::jsonb->>'To')::timestamptz) IS NOT NULL,"
                 "settlement_data.clock_local_date(c.catalog_id,c.revision_id,c.clock_code,(c.payload::jsonb->>'To')::timestamptz+interval '1 microsecond') IS NULL "
                 f"FROM ref_data.clock_captures c WHERE(c.catalog_id::text,c.revision_id::text,c.clock_code::text)="
                 f"('{f['clock']['catalogId']}','{f['clock']['revisionId']}','{f['clock']['code']}');")
    assert ends == 't|t', ends
    # A series is an immutable numbering format of one legal entity, dated by one exact published clock.
    for change, code in [(dict(width=0), 'settlement_series_input'), (dict(width=13), 'settlement_series_input'),
                         (dict(firstNumber=0), 'settlement_series_input'), (dict(width=2, firstNumber=100), 'settlement_series_input'),
                         (dict(prefix='syn '), 'settlement_series_input'), (dict(clock={**f['clock'], 'code': 'no_such_clock'}), 'settlement_series_clock'),
                         (dict(legalEntityId=PARTIES['counterpartyId']), 'settlement_series_entity'), (dict(prefix=None), 'settlement_series_input')]:
        assert series_command({**record, **change}, expected=422)['code'] == code, change
    operation = str(uuid4())
    series = series_command(record, operation)
    assert series_command(record, operation) == series and series_command(record) == series
    assert series_command({**record, 'prefix': 'SYX-'}, operation, expected=409)['code'] == 'desk_request_conflict'
    assert series_command({**record, 'prefix': 'SYX-'}, expected=409)['code'] == 'settlement_series_conflict'
    directory = e.call('desk/document-series/read', source)
    (listed,) = [row for row in directory['series'] if row['id'] == series['id']]
    assert (listed['code'], listed['prefix'], listed['width'], listed['firstNumber'], listed['firstNumberText'], listed['legalEntity']['id'], listed['clock'],
            directory['canEdit']) == ('syn_entity_2_gas', 'SYN-', 6, 1, 'SYN-000001', PARTIES['legalEntityId'], f['clock'], True), (listed, directory['canEdit'])
    assert c.call('desk/document-series/read', source)['canEdit'] is False
    print('PASS a document series is validated, idempotent and immutable; a changed format needs a new series code', flush=True)

    statement = scope()
    (upcoming,) = statement['next']
    assert (statement['canIssue'], upcoming['kind'], upcoming['ordinal'], upcoming['previousId'], upcoming['refusal'], upcoming['currency']['code']) == (
        True, 'net_statement', 1, None, None, 'usd'), (statement['canIssue'], upcoming)
    currency = upcoming['currency']

    def reviewed(view=after, parties=PARTIES, agreement=AGREEMENT):
        return dict(context=view, month=MONTH, legalEntityId=parties['legalEntityId'], counterpartyId=parties['counterpartyId'],
                    agreementCode=agreement, currency=currency, seriesId=series['id'])

    def preview(request, client=c, expected=200):
        return client.call('settlements/documents/preview', request, expected=expected)

    def issue(request, draft, client=c, operation=None, evidence='Synthetic statement review', expected=200, **change):
        return client.call('settlements/documents/issue', {**dict(preview=request, operationId=operation or str(uuid4()), previewHash=draft['previewHash'],
                           contentDigest=draft['contentDigest'], expectedPreviousId=draft['document']['previousId'], evidence=evidence), **change},
                           expected=expected, timeout=60)

    assert preview(reviewed(), expected=422)['code'] == 'settlement_billing_details_required'
    for change, code in [(dict(countryCode='usa'), 'settlement_billing_details_input'), (dict(addressLines=[]), 'settlement_billing_details_input'),
                         (dict(addressLines=['x'] * 7), 'settlement_billing_details_input'), (dict(partyKind='agreement'), 'settlement_billing_details_input'),
                         (dict(taxRegistration=''), 'settlement_billing_details_input'), (dict(invoiceContact=None), 'settlement_billing_details_input'),
                         (dict(partyId=PARTIES['counterpartyId']), 'settlement_billing_details_party')]:
        assert details_command(details('legal_entity', PARTIES['legalEntityId'], **change), expected=422)['code'] == code, change
    ours = details('legal_entity', PARTIES['legalEntityId'], taxRegistration='SYN-TAX-0001')
    operation = str(uuid4())
    entity_details = details_command(ours, operation)
    assert entity_details['revision'] == 1 and details_command(ours, operation) == entity_details and details_command(ours) == entity_details
    assert details_command({**ours, 'invoiceContact': 'Other desk'}, expected=409)['code'] == 'desk_stale'
    assert preview(reviewed(), expected=422)['code'] == 'settlement_billing_details_required'
    party_details = details_command(details('counterparty', PARTIES['counterpartyId'], addressLines=['9 Example Road']))
    other_details = details_command(details('counterparty', OTHER['counterpartyId'], addressLines=['7 Example Road']))
    known = e.call('desk/billing-details/read', source)
    assert {d['id'] for d in known['details']} >= {entity_details['id'], party_details['id'], other_details['id']} and known['canEdit'] is True
    # Each party that may be named is listed once, by kind, at its current revision.
    named = [(x['kind'], x['id']) for x in known['parties']]
    assert len(named) == len(set(named)) and {('legal_entity', PARTIES['legalEntityId']), ('counterparty', PARTIES['counterpartyId']),
        ('counterparty', OTHER['counterpartyId'])} <= set(named), known['parties']
    assert ('counterparty', PARTIES['legalEntityId']) not in set(named) and ('legal_entity', PARTIES['counterpartyId']) not in set(named)
    print('PASS billing details are validated, idempotent and revisioned; a document needs both parties\' details', flush=True)

    draft = preview(reviewed())
    document = draft['document']

    def lines(value):
        return sorted((l['tradeId'], l['billOrdinal'], l['direction'], l['dueAt'][:19], l['amount']) for l in value['lines'])

    def due_rows(value):
        return [('usd', r['dueGroup'], r['receive'], r['pay'], r['net']) for r in value['dueRows']]

    a, b = f['a'], f['b']
    assert (document['kind'], document['label'], document['ordinal'], document['previousId'], document['documentDate'], document['issuedAfterDue'],
            draft['nextNumber'], document['layoutVersion']) == ('net_statement', 'net_statement', 1, None, local('2021-01-15T08:00:00+00:00'), False,
                                                                'SYN-000001', 'counterparty_document_layout_v1'), (document, draft['nextNumber'])
    assert lines(document) == sorted([(a, 1, 'pay', '2021-02-02T00:00:00', '-600'), (a, 1, 'receive', '2021-02-03T00:00:00', '20'),
                                      (b, 1, 'receive', '2021-02-02T12:00:00', '400'), (a, 2, 'pay', '2021-03-02T00:00:00', '6')]), document['lines']
    assert due_rows(document) == rows(scope()) and document['totals'] == {'receive': '420', 'pay': '-594', 'net': '-174'}, document
    assert (document['notIncluded'], document['agreement']['code'], document['series']['id'], document['terms']['revision']) == ([], AGREEMENT, series['id'], 2)
    assert (document['legalEntity']['id'], document['legalEntity']['details']['id'], document['legalEntity']['details']['taxRegistration'],
            document['counterparty']['id'], document['counterparty']['details']['addressLines']) == (
        PARTIES['legalEntityId'], entity_details['id'], 'SYN-TAX-0001', PARTIES['counterpartyId'], ['9 Example Road']), document
    print('PASS the next net statement is previewed from the issued trade bills with its parties, billing details, series date and digest', flush=True)

    assert issue(reviewed(), draft, contentDigest='0' * 64, expected=409)['code'] == 'settlement_document_stale_preview'
    assert issue(reviewed(), draft, previewHash='0' * 64, expected=409)['code'] == 'settlement_document_stale_preview'
    assert issue(reviewed(), draft, expectedPreviousId=str(uuid4()), expected=409)['code'] == 'settlement_document_conflict'
    assert issue(reviewed(), draft, client=e, expected=403)
    assert issue({**reviewed(), 'context': retained}, draft, expected=422)['code'] == 'historical_read_only'
    unchanged = query("SELECT (SELECT count(*) FROM trading.gas_cash_determinations)||','||(SELECT count(*) FROM trading.gas_bills)||','||"
                      "(SELECT count(*) FROM trading.gas_bill_lines);").strip()
    operation = str(uuid4())
    first = issue(reviewed(), draft, operation=operation)
    assert (first['number'], first['ordinal'], first['previousId'], first['label']) == ('SYN-000001', 1, None, 'net_statement'), first
    assert issue(reviewed(), draft, operation=operation) == first
    again = issue(reviewed(), draft)
    assert (again['documentId'], again['number']) == (first['documentId'], first['number'])
    assert issue(reviewed(), draft, evidence='A different review', expected=409)['code'] == 'settlement_document_conflict'
    assert query("SELECT (SELECT count(*) FROM trading.gas_cash_determinations)||','||(SELECT count(*) FROM trading.gas_bills)||','||"
                 "(SELECT count(*) FROM trading.gas_bill_lines);").strip() == unchanged
    print('PASS issuing requires the reviewed digest and predecessor; a retry or identical review returns the one document and changes no ledger', flush=True)

    documented = scope()
    assert (documented['state'], documented['next'], [d['number'] for d in documented['documents']]) == ('documented', [], ['SYN-000001']), documented
    assert {l['documentNumber'] for l in documented['lines']} == {'SYN-000001'}

    def read_documents(view=after, parties=PARTIES, client=c, expected=200):
        return client.call('settlements/documents/read', dict(context=view, month=MONTH, legalEntityId=parties['legalEntityId'],
                                                               counterpartyId=parties['counterpartyId']), expected=expected)

    (issued,) = read_documents()['documents']
    assert {key: issued[key] for key in document} == document, issued
    assert (issued['id'], issued['number'], issued['contentDigest'], issued['evidence']) == (
        first['documentId'], 'SYN-000001', draft['contentDigest'], 'Synthetic statement review'), issued
    assert read_documents(client=e, expected=403)
    assert read_documents(retained)['documents'] == [] and scope(retained)['documents'] == []
    early = {**before, 'snapshotId': initial_frame(workspace, '2021-01-01')['id']}
    assert (scope(early)['state'], scope(early)['refusal']) == ('refused', 'settlement_statement_later_document')
    assert preview(reviewed(early), expected=422)['code'] == 'settlement_statement_later_document'
    print('PASS an issued document is read back exactly as reviewed; earlier knowledge does not see it and an earlier business time refuses', flush=True)

    # Terms that change the election for a documented month refuse it until the election is stated again.
    changed = f['save']({**f['gross'], 'expectedRevision': 2})
    assert changed['revision'] == 3 and (scope()['state'], scope()['refusal']) == ('refused', 'settlement_terms_changed_after_issue')
    restated = f['save']({**f['gross'], 'procedure': 'net_we_issue_v1', 'dueGrouping': 'due_date_in_zone_v1', 'clock': f['clock'], 'expectedRevision': 3})
    assert restated['revision'] == 4 and scope()['state'] == 'documented'
    print('PASS terms that change a documented month\'s election refuse its statement until the election is restated', flush=True)

    # A third trade under the entity's other agreement: a gross invoice in the same series.
    c_trade = f['book']('deliver', '10', [{'code': 'payment', 'role': 'consideration', 'direction': 'receive', 'price': '5',
                                          'paymentAt': '2021-02-02T00:00:00Z'}], parties=OTHER)
    f['quantities'][c_trade] = '10'
    agreement = next(row for row in e.call('desk/directory', source)['agreements'] if row['code'] == OTHER_AGREEMENT)
    assert f['save']({**f['gross'], 'agreementId': agreement['id'], 'expectedRevision': 0})['revision'] == 1
    obligation = f['obligation_of'](c_trade)
    for day in DAYS:
        f['allocation'](c_trade, obligation, day)
        f['determine'](c_trade, 1, day)
    assert scope(parties=OTHER, agreement=OTHER_AGREEMENT)['state'] == 'incomplete'
    assert preview(reviewed(parties=OTHER, agreement=OTHER_AGREEMENT), expected=422)['code'] == 'settlement_statement_incomplete'
    f['issue'](c_trade)
    assert scope(parties=OTHER, agreement=OTHER_AGREEMENT)['next'][0]['kind'] == 'invoice'

    # A correction of A lands on the first statement's adjustment.
    f['allocation'](a, f['obligation_of'](a), DAYS[1], '99', f['allocations'][a, DAYS[1]]['revisionId'])
    assert f['determine'](a, 1, DAYS[1], 'quantity_correction')['contribution'] == '3'
    f['issue'](a)
    pending = scope()
    assert (pending['state'], pending['next'][0]['ordinal'], pending['next'][0]['previousId']) == ('adjustment_due', 2, first['documentId']), pending

    # Two reviews of that adjustment and the other agreement's original are issued at once, each in its own session.
    def trader():
        client = PreviewClient(url); client.bootstrap(); client.call('profile', {'profile': 'trader'})
        return client
    work = []
    for client, parties, code in ((c, PARTIES, AGREEMENT), (trader(), PARTIES, AGREEMENT), (trader(), OTHER, OTHER_AGREEMENT)):
        request = reviewed({**after, 'snapshotId': january_delivery_frame(client.call('workspace'))}, parties, code)
        work.append((client, request, preview(request, client)))
    with ThreadPoolExecutor(max_workers=3) as pool:
        outcomes = list(pool.map(lambda item: issue(item[1], item[2], client=item[0], evidence='Synthetic concurrent review'), work))
    adjustment, duplicate, invoice = outcomes
    assert (duplicate['documentId'], duplicate['number']) == (adjustment['documentId'], adjustment['number']), outcomes
    assert sorted([adjustment['number'], invoice['number']]) == ['SYN-000002', 'SYN-000003'], outcomes
    assert (adjustment['ordinal'], adjustment['previousId'], invoice['ordinal'], invoice['label']) == (2, first['documentId'], 1, 'invoice'), outcomes
    (other_issued,) = read_documents(parties=OTHER)['documents']
    assert (other_issued['totals'], other_issued['dueRows'], [l['direction'] for l in other_issued['lines']]) == (
        {'receive': '100', 'pay': '0', 'net': None}, [{'dueGroup': '2021-02-02T00:00:00.0000000Z', 'receive': '100', 'pay': '0', 'net': None}],
        ['receive']), other_issued
    assert [l['amount'] for l in read_documents()['documents'][1]['lines']] == ['3'] and scope()['state'] == 'documented'
    print('PASS concurrent issues produce one adjustment for one statement and consecutive numbers in one series', flush=True)

    # C's corrected quantity is a credit note issued after its due instant, dated on the last January frame.
    f['allocation'](c_trade, obligation, DAYS[0], '8', f['allocations'][c_trade, DAYS[0]]['revisionId'])
    assert f['determine'](c_trade, 1, DAYS[0], 'quantity_correction', due='2021-01-20T00:00:00Z')['contribution'] == '-10'
    f['issue'](c_trade)
    late = {**before, 'snapshotId': initial_frame(workspace, '2021-01-31')['id']}
    draft = preview(reviewed(late, OTHER, OTHER_AGREEMENT))
    assert (draft['document']['label'], draft['document']['issuedAfterDue'], draft['document']['totals']['receive'], draft['document']['documentDate'],
            draft['nextNumber']) == ('credit_note', True, '-10', local('2021-01-31T08:00:00+00:00'), 'SYN-000004'), draft
    assert issue(reviewed(late, OTHER, OTHER_AGREEMENT), draft)['number'] == 'SYN-000004'

    # A's next correction cannot be dated before the series' latest document.
    f['allocation'](a, f['obligation_of'](a), DAYS[0], '97', f['allocations'][a, DAYS[0]]['revisionId'])
    assert f['determine'](a, 1, DAYS[0], 'quantity_correction')['contribution'] == '3'
    f['issue'](a)
    assert preview(reviewed(), expected=422)['code'] == 'settlement_document_date_out_of_order'
    # A backdated details revision prints on the next document and changes no issued one.
    revised = details_command({**ours, 'effectiveAt': '2020-06-01T00:00:00Z', 'addressLines': ['2 Synthetic Way', 'Example City'], 'expectedRevision': 1})
    draft = preview(reviewed(late))
    assert (draft['document']['legalEntity']['details']['id'], draft['document']['legalEntity']['details']['addressLines'], draft['nextNumber']) == (
        revised['id'], ['2 Synthetic Way', 'Example City'], 'SYN-000005'), draft
    fifth = issue(reviewed(late), draft)
    assert (fifth['number'], fifth['ordinal']) == ('SYN-000005', 3), fifth
    numbers = [(d['number'], d['legalEntity']['details']['addressLines'][0]) for d in read_documents(late)['documents']]
    assert numbers == [('SYN-000001', '1 Synthetic Way'), (adjustment['number'], '1 Synthetic Way'), ('SYN-000005', '2 Synthetic Way')], numbers
    print('PASS document dates follow the series; a late document is flagged and a backdated details revision changes no issued document', flush=True)
    return granted
