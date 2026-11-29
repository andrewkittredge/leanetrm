"""Populate the predecessor through admitted booking/receipt operations, then upgrade."""
import json
from datetime import datetime
from uuid import uuid4
from preview_client import PreviewClient, initial_frame
from preview_fixture import trade_booking
from synthetic_side_calendars import side_calendar_policy
from check_booked_side_programs import runtime_query, capture_context


def check_lifecycle_guard(query, migration):
    signature = 'security.require_crude_lifecycle(uuid,uuid,boolean)'
    original = query(f"SELECT pg_get_functiondef('{signature}'::regprocedure)")
    guard = 'DO $guard$' + migration.read_text().split('DO $guard$', 1)[1].split('END$guard$;', 1)[0] + 'END$guard$;'
    changes = [original.replace('BEGIN', 'BEGIN\n PERFORM 1;', 1),
               f'ALTER FUNCTION {signature} OWNER TO CURRENT_USER',
               f'ALTER FUNCTION {signature} SET search_path=public',
               f'REVOKE EXECUTE ON FUNCTION {signature} FROM openetrm_runtime']
    for mutation in changes:
        query(f"""DO $test$ BEGIN
          BEGIN
            EXECUTE $mutation${mutation}$mutation$;
            EXECUTE $check${guard}$check$;
            RAISE EXCEPTION 'Expected indexed lifecycle upgrade refusal';
          EXCEPTION WHEN raise_exception THEN
            IF SQLERRM<>'crude_indexed_lifecycle_upgrade' THEN RAISE; END IF;
          END;
        END$test$;""")
    assert query(f"SELECT pg_get_functiondef('{signature}'::regprocedure)") == original
    print('PASS indexed lifecycle upgrade refuses changed helper body, owner, configuration and grants', flush=True)


def run_checks(url, query, manifest, migrations):
    assert migrations and query("SELECT to_regclass('trading.crude_assessment_sides') IS NULL") == 't'
    c = PreviewClient(url); c.bootstrap(); c.call('profile', {'profile': 'trader'})
    frame = initial_frame(c.call('workspace'), '2020-12-18')
    context = dict(snapshotId=frame['id'], convention='physical_crude_fixed_volume_v1', knowledgeMode='current')
    catalog = c.call('crude/catalog', context)
    book = str(uuid4())
    query(f"""INSERT INTO trading.books SELECT (jsonb_populate_record(NULL::trading.books,to_jsonb(b)||
      jsonb_build_object('id','{book}','code','z_synthetic_upgrade_book','name','Z synthetic upgrade book'))).* FROM trading.books b
      WHERE(b.catalog_id,b.id)=('{manifest['catalogId']}','{catalog['books'][0]['id']}');""")
    assignment = catalog['assignments'][0]
    calendar = dict(revision=dict(catalogId=manifest['referenceCatalogId'], revisionId=manifest['referenceRevisionId']), code='test_utc_every_day')
    body = dict(**context, **trade_booking(), operationId=str(uuid4()), bookId=book,
                definitionRevisionId=assignment['definitionRevisionId'], assignmentCode=assignment['code'],
                profile='physical_crude_standard_volume_v1', quantityBasis='standard_volume_total', tolerance='0', discounting=False,
                deliveryFrom='2021-01-01T00:00:00Z', deliveryTo='2021-02-01T00:00:00Z', paymentAt='2021-02-01T00:00:00Z',
                quantity='1000', direction='receive', considerationDirection='pay', fixedPrice='70', handlingFee=None, handlingFeeDirection=None,
                deliveryCalendarPolicy=side_calendar_policy(calendar, delivery=True, observation=False, payment=False),
                considerationCalendarPolicy=side_calendar_policy(calendar, delivery=True, observation=False, payment=True))
    booked = c.call('crude/book', body)
    trade, cat = booked['tradeId'], manifest['catalogId']
    requests = []
    def record(kind, **fields):
        request = dict(context=context, tradeId=trade, expectedRevision=1, expectedVersion=len(requests), operationId=str(uuid4()),
                       businessKey='synthetic_upgrade_'+kind, profile='physical_crude_receipt_cash_v1', effectiveAt='2021-01-05T12:00:00Z',
                       evidence='Synthetic predecessor upgrade evidence', **fields)
        cut = capture_context(query, manifest, '2021-01-15')
        sql = f"SELECT security.record_crude_lifecycle('{cat}','{kind}','{json.dumps(request)}','2021-01-15T23:00:00Z','{cut}')::text;"
        result = json.loads(runtime_query(query, manifest, sql)); requests.append((sql, result)); return result['eventId']
    receipt = record('receipt', quantity='1000', titleTransferred=True, disposition='owned_inventory', saleTradeId=None, saleRevision=None)
    invoice = record('invoice', receiptId=receipt, component='consideration', decimalPlaces=2, roundingPolicy='crude_cumulative_receipt_cash_v1', previewHash='synthetic_predecessor')
    record('payment', invoiceId=invoice, amount='60000', direction='pay')
    cut = capture_context(query, manifest, '2021-01-15')
    # Include original immutable payloads and exact executable bytes, not merely row counts.
    tables = ['trades', 'crude_trade_revisions', 'crude_instruments', 'crude_memberships', 'crude_operational_events', 'crude_receipts',
              'crude_invoices', 'crude_payments', 'crude_lifecycle_commands', 'sides', 'side_schedules', 'side_schedule_programs']
    def retained_rows():
        result = {}
        for table in tables:
            projection = "to_jsonb(t)-'profile'" if table == 'crude_instruments' else 'to_jsonb(t)'
            result[table] = query(f"SELECT coalesce(jsonb_agg({projection} ORDER BY {projection}::text),'[]'::jsonb)::text FROM trading.{table} t WHERE catalog_id='{cat}';")
        return result
    before = retained_rows()
    for migration in migrations:
        if migration.name.startswith('0422_'):
            check_lifecycle_guard(query, migration)
        query(migration.read_text())
    assert retained_rows() == before, 'Upgrade changed predecessor facts or retained executable bytes'
    for sql, outcome in requests:
        assert json.loads(runtime_query(query, manifest, sql)) == outcome, 'Upgrade changed the first command outcome'
    # The new API reads the original certified context and the original cash result.
    from native_read_transport import captured_context
    retained = captured_context(query, cut)
    selected = c.call('date-schedules/context', dict(effectiveOn=retained['effectiveOn'], knownAt=retained['knownAt'], mode='at'))['context']
    assert selected['contextId'] == retained['contextId'] and selected['knownThrough'] == retained['knownThrough']
    assert datetime.fromisoformat(selected['knownAt']) == datetime.fromisoformat(retained['knownAt'])
    retained = selected
    frame_after = next(f for f in c.call('workspace')['frames'] if f['at'].startswith('2021-01-15T'))
    old = c.call('crude/operations/read', dict(context=dict(snapshotId=frame_after['id'], convention=context['convention'], knowledgeMode='retained', contextId=retained['contextId']), tradeId=trade))
    assert old['balances']['cash'][0]['paid'] == '-60000' and old['balances']['cash'][0]['outstanding'] == '-10000', old['balances']
    print('PASS indexed crude populated upgrade: predecessor receipt/invoice/payment, exact programs, historical cash and command replay preserved', flush=True)
