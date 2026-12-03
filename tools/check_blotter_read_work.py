"""A Blotter read's database work follows its holdings, not their schedule parts, in an owned synthetic preview.

The read is the ordinary trading workspace of PPA-only books. Every retained membership's current authority is
evaluated once by the read that returns it, once after its protected bytes are decoded and once by the read's final
publication recheck; its typed schedule parts do not repeat that evaluation. Booking facts and the book directory are
read once, and a product whose authorized position scope is empty reads no position facts. Counting wraps the existing
authority function in this disposable database only; the statement log is enabled for the measured read alone.

run_batch_checks compares the batched read with the same read made instrument by instrument, which a synthetic error in
the batch forces, with healthy, needs-rebooking, corrupt and unseen-source instruments and a schedule beyond one typed
page, and compares the batch's schedule content with the typed part reads of every retained schedule.
"""
import json
import re
from pathlib import Path

AUTHORITY = 'security.require_side_schedule_read(uuid,uuid,uuid,uuid,timestamp with time zone)'
# Position fact reads that only evaluate their product's authorized scope again; none may run when that scope is empty. The
# gas heads read is not one of them: it reads under row security and is the cross-check of its scope.
FACT_READS = ('security.read_operating_positions(', 'security.read_rec_forward_positions(', 'security.read_heat_rate_call_positions(',
              'security.read_gas_storage_positions(')
# A delivery long enough that one of the booking's schedule parts exceeds one typed page of 1,024 rows.
LARGE_DELIVERY_TO = '2042-11-01'
STATEMENT = re.compile(r'LOG:  duration: [\d.]+ ms  (?:execute [^:]*|statement): (.*)', re.DOTALL)


def counted(query):
    """Wrap the authority function with a non-transactional counter; returns a restore callback."""
    original = query(f"SELECT pg_get_functiondef('{AUTHORITY}'::regprocedure);")
    query(f"""BEGIN;
        CREATE SEQUENCE public.synthetic_side_schedule_reads;
        GRANT USAGE ON SEQUENCE public.synthetic_side_schedule_reads TO openetrm_security_owner;
        ALTER FUNCTION {AUTHORITY} RENAME TO synthetic_counted_side_schedule_read;
        CREATE FUNCTION security.require_side_schedule_read(catalog uuid,instrument uuid,schedule uuid,context uuid,as_of timestamptz) RETURNS void
         LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
        BEGIN PERFORM nextval('public.synthetic_side_schedule_reads');PERFORM security.synthetic_counted_side_schedule_read(catalog,instrument,schedule,context,as_of);END$$;
        ALTER FUNCTION {AUTHORITY} OWNER TO openetrm_security_owner;
        REVOKE ALL ON FUNCTION {AUTHORITY} FROM PUBLIC;
        COMMIT;""")

    def restore():
        query(f"""BEGIN;DROP FUNCTION {AUTHORITY};
            ALTER FUNCTION security.synthetic_counted_side_schedule_read(uuid,uuid,uuid,uuid,timestamptz) RENAME TO require_side_schedule_read;
            DROP SEQUENCE public.synthetic_side_schedule_reads;COMMIT;""")
        assert query(f"SELECT pg_get_functiondef('{AUTHORITY}'::regprocedure);") == original
    return restore


def logged(query, log, read):
    """The statements the cluster executed while the read ran."""
    query('ALTER SYSTEM SET log_min_duration_statement=0;')
    query('SELECT pg_reload_conf();')
    start = log.stat().st_size
    try:
        result = read()
    finally:
        query('ALTER SYSTEM RESET log_min_duration_statement;')
        query('SELECT pg_reload_conf();')
    entries = []
    with log.open(errors='replace') as source:
        source.seek(start)
        for line in source:
            # A multi-line statement continues on tab-indented lines; its bound parameters follow as a DETAIL line.
            if (line.startswith('\t') or 'DETAIL:  Parameters:' in line) and entries:entries[-1] += ' ' + line
            else:entries.append(line)
    return result, [' '.join(m[1].split()) for entry in entries if (m := STATEMENT.search(entry))]


def run_checks(client, context, view, query, owned_root):
    log = Path(owned_root) / 'postgres.log'
    assert (Path(owned_root) / 'data/postmaster.pid').is_file() and log.is_file()
    body = dict(context=context, view=view, bookingCatalog='directory', summaries=[])
    expected = client.call('trading/workspace', body)['blotter']['holdings']
    assert expected and {row['instrumentType'] for row in expected} == {'ppa'}, 'The measured books hold PPAs only'
    instruments = sorted({row['contractId'] for row in expected})
    memberships = int(query("SELECT count(*) FROM trading.instrument_side_schedules WHERE instrument_id=ANY(ARRAY['"
                            + "','".join(instruments) + "']::uuid[]);"))
    restore = counted(query)
    try:
        before = int(query("SELECT nextval('public.synthetic_side_schedule_reads');"))
        read, statements = logged(query, log, lambda: client.call('trading/workspace', body))
        evaluations = int(query("SELECT nextval('public.synthetic_side_schedule_reads');")) - before - 1
    finally:
        restore()
    assert read['blotter']['holdings'] == expected, 'Counting must not change the read'
    # The batched read, the recheck after decoding and the final publication recheck: exactly three for each membership.
    assert evaluations == 3 * memberships, f'{evaluations} authority evaluations for {memberships} retained memberships'
    print(f'PASS Blotter work: {evaluations} retained authority evaluations for {memberships} memberships, three each', flush=True)
    facts = [s for s in statements if 'SELECT f.*,e.name AS legal_entity,p.name AS counterparty' in s]
    books = [s for s in statements if 'FROM trading.books b JOIN trading.portfolios p' in s]
    assert len(facts) == 1 and len(books) == 1, (len(facts), len(books))
    print('PASS Blotter work: one booking facts read for every PPA trade and one book directory read for every product', flush=True)
    unused = [s for s in statements for name in FACT_READS if name in s]
    assert not unused, unused
    print('PASS Blotter work: products with an empty authorized position scope read no position facts', flush=True)


BATCH = 'security.read_instruments_side_programs(uuid,uuid[],uuid,timestamp with time zone)'
PARTS = ('rows', 'edges', 'bindings', 'roots', 'ports', 'grids')


def unbatched(query):
    """Make the batched read fail with an error it has no refusal for; returns a restore callback. The report must then
    read each instrument on its own."""
    query(f"""BEGIN;ALTER FUNCTION {BATCH} RENAME TO synthetic_batched_side_programs;
        CREATE FUNCTION security.read_instruments_side_programs(catalog uuid,instruments uuid[],context uuid,as_of timestamptz)
         RETURNS TABLE(instrument_id uuid,refusal text,side_id uuid,schedule_id uuid,slot integer,version text,content bytea,content_digest text,
          schedule_manifest text,family text,economic_identity text,pricing_binding_identity text,schema_version text,generator_version text,schedule jsonb)
         LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
        BEGIN RAISE EXCEPTION 'synthetic batch limit' USING ERRCODE='54000';END$$;
        ALTER FUNCTION {BATCH} OWNER TO openetrm_security_owner;REVOKE ALL ON FUNCTION {BATCH} FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION {BATCH} TO openetrm_runtime;COMMIT;""")

    def restore():
        query(f"""BEGIN;DROP FUNCTION {BATCH};
            ALTER FUNCTION security.synthetic_batched_side_programs(uuid,uuid[],uuid,timestamptz) RENAME TO read_instruments_side_programs;COMMIT;""")
    return restore


def stubbed_authority():
    """Statements, for a transaction that is rolled back, that suspend retained schedule authority so its reads run as owner."""
    return """CREATE OR REPLACE FUNCTION security.require_side_schedule_read(catalog uuid,instrument uuid,schedule uuid,context uuid,as_of timestamptz)
         RETURNS void LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$BEGIN END$$;
        CREATE OR REPLACE FUNCTION security.require_side_schedule_read_scope(catalog uuid,context uuid,as_of timestamptz)
         RETURNS void LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$BEGIN END$$;
        CREATE OR REPLACE FUNCTION security.side_schedule_page_authority(catalog uuid,schedule uuid,request uuid,instrument uuid,context uuid,
         as_of timestamptz,first_row integer,maximum integer) RETURNS void LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$BEGIN END$$;"""


def run_batch_checks(url, manifest, query, owned_root):
    """The batched and per-instrument reads give the same responses: values, refusals and their codes, and the
    instrument and bindings of a hard failure. A schedule beyond one typed page is read by its typed parts and no other
    is. The batch carries content exactly up to one full page, and that content equals the typed part reads of every
    retained schedule. The check books a long PPA in its own book, so it runs after every other check of its preview."""
    from uuid import uuid4
    from preview_client import PreviewClient
    from ppa_demo_terms import profile_terms
    from preview_fixture import trade_booking
    from seed_preview_positions import BOOKS
    log = Path(owned_root) / 'postgres.log'
    catalog = manifest['catalogId']
    client = PreviewClient(url)
    client.bootstrap()
    client.call('profile', {'profile': 'trader'})
    frame = next(f for f in client.call('workspace')['frames'] if f['at'].startswith('2020-12-18T16:00:00'))
    context = dict(snapshotId=frame['id'], convention='trading_workspace_v1', knowledgeMode='current')
    large = str(uuid4())
    query(f"INSERT INTO trading.books VALUES('{catalog}','{large}','d0000000-0000-0000-0000-000000000001','Synthetic large retained schedule',1,'2020-01-01T00:00:00Z');")
    terms = profile_terms(manifest)
    terms['delivery'].update({'from': '2031-11-01', 'to': LARGE_DELIVERY_TO})
    client.call('ppa/book', dict(operationId=str(uuid4()), snapshotId=frame['id'], tradeId=None, expectedRevision=None, bookId=large,
                boundaryAt=None, coverageFrom='2031-11-01T04:00:00Z', coverageTo='2031-11-04T05:00:00Z', quantity='7',
                reason='Synthetic large retained schedule', memo='', booking=trade_booking(), terms=terms), timeout=60)
    view = dict(mode='trades', bookIds=[BOOKS[1], large], portfolioIds=[], groupBy=[], measures=[], pivotConvention=None, priceNumericalPolicy=None)
    first = client.call('trading/workspace', dict(context=context, view=view, bookingCatalog='directory', summaries=[]))
    client.select_inputs(first['catalog']['context'])
    pinned = {**context, 'knowledgeMode': 'retained', 'contextId': first['catalog']['context']['contextId']}
    summary = dict(mode='pivot', bookIds=view['bookIds'], portfolioIds=[], groupBy=['instrumentType'], measures=['presentValue', 'executionPnl', 'tradeCount'],
                   pivotConvention='trading_blotter_money_totals_v1', priceNumericalPolicy=None)
    body = dict(context=pinned, view=view, bookingCatalog='directory', summaries=[summary])
    ppa = [row for row in first['blotter']['holdings'] if row['instrumentType'] == 'ppa']
    order = list(dict.fromkeys(row['contractId'] for row in ppa))
    sizes = json.loads(query("SELECT coalesce(jsonb_object_agg(m.schedule_id,greatest(h.row_count,h.edge_count,h.binding_count,h.root_count,h.port_count,h.grid_count)),'{}') "
        "FROM trading.instrument_side_schedules m JOIN trading.side_schedules h ON(h.catalog_id,h.id)=(m.catalog_id,m.schedule_id) "
        "WHERE m.instrument_id=ANY(ARRAY['" + "','".join(order) + "']::uuid[]);"))
    paged = {schedule for schedule, size in sizes.items() if size > 1024}
    assert paged and len(paged) < len(sizes), 'The read needs schedules both within and beyond one typed page'
    holders = {}
    for instrument, schedule in json.loads(query("SELECT jsonb_agg(jsonb_build_array(instrument_id,schedule_id)) FROM trading.instrument_side_schedules "
            "WHERE instrument_id=ANY(ARRAY['" + "','".join(order) + "']::uuid[]);")):
        holders.setdefault(schedule, []).append(instrument)
    def first_holder(schedule, skip=()):
        # The report reads instruments in its order, so the first holder of a schedule is the one a failure names.
        return next(i for i in order if i in holders[schedule] and i not in skip)
    long = {first_holder(schedule) for schedule in paged}

    def compare(label, expected=200):
        """The batched response, then the same request read instrument by instrument."""
        batched = client.call('trading/workspace', body, expected=expected, timeout=120)
        restore = unbatched(query)
        try:
            single = client.call('trading/workspace', body, expected=expected, timeout=120)
        finally:
            restore()
        assert batched == single, label
        return batched

    read, statements = logged(query, log, lambda: client.call('trading/workspace', body, timeout=120))
    assert compare('healthy') == read
    assert [row for row in read['blotter']['holdings'] if row['contractId'] in long and row['unavailableReason'] is None], read['blotter']['holdings']
    # Other products still read their retained schedules by typed parts; of the PPA schedules, only those beyond a page are.
    parts = {re.search(r"\$2 = '([0-9a-f-]{36})'", s)[1] for s in statements if 'security.read_side_schedule_rows(' in s}
    assert parts & sizes.keys() == paged, (parts, paged)
    print('PASS Blotter batch: batched and per-instrument reads are identical; only schedules beyond one typed page are read by their parts', flush=True)

    # The batch carries a schedule's content exactly while its largest part fits one page of 1,024 rows.
    schedule = next(s for s in sizes if s not in paged)
    instrument = first_holder(schedule)
    def carried(edges):
        return query(f"""BEGIN;{stubbed_authority()}
            ALTER TABLE trading.side_schedules DISABLE TRIGGER USER;
            UPDATE trading.side_schedules SET edge_count={edges} WHERE id='{schedule}';
            SELECT bool_or(b.schedule IS NOT NULL) FROM security.read_instruments_side_programs('{catalog}',ARRAY['{instrument}']::uuid[],NULL,NULL) b
             WHERE b.schedule_id='{schedule}';
            ROLLBACK;""").splitlines()[-1]
    assert (carried(1024), carried(1025)) == ('t', 'f')
    print('PASS Blotter batch: content is carried for a schedule of 1,024 rows in a part and read by parts at 1,025', flush=True)

    # The content the batch carries equals what the typed part and header reads return, for every retained schedule in this
    # database, read as owner with their authority suspended in a transaction that is rolled back; both sides in UTC.
    typed = ','.join(f"'{part}',(SELECT coalesce(jsonb_agg(to_jsonb(x)-'ordinality' ORDER BY x.ordinality),'[]') "
                     f"FROM security.read_side_schedule_{part}(h.catalog_id,h.id,NULL,NULL,NULL,NULL,0,2048) WITH ORDINALITY x)" for part in PARTS)
    pairs = json.loads(query(f"""BEGIN;SET LOCAL TimeZone='UTC';{stubbed_authority()}
        SELECT coalesce(jsonb_agg(jsonb_build_array(trading.side_schedule_content(h.catalog_id,h.id),jsonb_build_object(
          'header',(SELECT r FROM security.read_side_schedule_header(h.catalog_id,h.id,NULL,NULL,NULL,NULL) r),{typed}))),'[]')::text
         FROM trading.side_schedules h WHERE h.catalog_id='{catalog}'
          AND greatest(h.row_count,h.edge_count,h.binding_count,h.root_count,h.port_count,h.grid_count)<=2048;
        ROLLBACK;""").splitlines()[-1])
    for content, expected in pairs:
        for row in content['rows']:row['parameters'] = json.loads(row['parameters'])
        assert content == expected, expected['header']
    assert pairs and 'require_side_schedule_read' in query("SELECT pg_get_functiondef('security.side_schedule_page_authority(uuid,uuid,uuid,uuid,uuid,timestamptz,integer,integer)'::regprocedure);")
    print(f'PASS Blotter batch: the batch content of all {len(pairs)} retained schedules equals their typed part and header reads', flush=True)

    # Refusals and hard failures: the same rows, codes, instrument and bindings as instrument by instrument. A corrupt
    # program refuses at decode; corrupt content of a carried or a paged schedule refuses when the schedule is read.
    def change(table, sql):
        query(f'ALTER TABLE trading.{table} DISABLE TRIGGER USER;{sql}ALTER TABLE trading.{table} ENABLE TRIGGER USER;')
    def refused(failed, instrument, reason):
        assert failed['code'] == 'pilot_close_inputs' and {b['reason'] for b in failed['affectedBindings']} == {reason}, failed
        assert {b['bindingId'] for b in failed['affectedBindings']} == {row['bindingId'] for row in ppa if row['contractId'] == instrument}, failed
    corrupt = order[0]
    rebook = next(i for i in order[1:] if i not in long)
    mappings = query(f"SELECT coalesce(jsonb_agg(to_jsonb(m)),'[]') FROM trading.instrument_side_schedules m WHERE instrument_id='{rebook}';")
    corrupt_schedule = query(f"SELECT schedule_id FROM trading.instrument_side_schedules WHERE instrument_id='{corrupt}' ORDER BY slot DESC LIMIT 1;")
    digest = query(f"SELECT encode(content_hash,'hex') FROM trading.side_schedules WHERE id='{corrupt_schedule}';")
    unseen_schedule = query(f"SELECT schedule_id FROM trading.instrument_side_schedules WHERE instrument_id='{order[-2]}' ORDER BY slot LIMIT 1;")
    hidden = query("SELECT c.id FROM ref_data.catalogs c WHERE NOT EXISTS(SELECT 1 FROM security.reference_catalog_scopes s WHERE s.catalog_id=c.id) ORDER BY c.id LIMIT 1;")
    assert hidden, 'The check needs a reference catalog no scope grants'
    try:
        change('instrument_side_schedules', f"DELETE FROM trading.instrument_side_schedules WHERE instrument_id='{rebook}';")
        rows = [row for row in compare('needs rebooking')['blotter']['holdings'] if row['contractId'] == rebook]
        assert rows and all(row['unavailableReason'] == 'needs_rebooking' and row['unavailableCodes'] == ['side_schedule_missing'] for row in rows)
        change('side_schedules', f"UPDATE trading.side_schedules SET content_hash=decode(repeat('ab',32),'hex') WHERE id='{corrupt_schedule}';")
        refused(compare('needs rebooking and a corrupt program', 422), corrupt, 'side_schedule_program')
        change('side_schedules', f"UPDATE trading.side_schedules SET content_hash=decode('{digest}','hex') WHERE id='{corrupt_schedule}';")
        for target in (next(s for s in sizes if s not in paged and rebook not in holders[s]), next(iter(paged))):
            owner = first_holder(target, skip=(rebook,))
            key = query(f"SELECT local_key FROM trading.side_schedule_rows WHERE schedule_id='{target}' AND ordinal=0;")
            change('side_schedule_rows', f"UPDATE trading.side_schedule_rows SET local_key=local_key||'_synthetic' WHERE schedule_id='{target}' AND ordinal=0;")
            try:
                refused(compare('needs rebooking and corrupt content', 422), owner, 'side_schedule_definition')
            finally:
                change('side_schedule_rows', f"UPDATE trading.side_schedule_rows SET local_key='{key}' WHERE schedule_id='{target}' AND ordinal=0;")
        # An unseen source refuses the batch itself, which hands the read to the instrument reads: the denial is theirs.
        change('side_schedule_authorities', f"INSERT INTO trading.side_schedule_authorities SELECT catalog_id,id,'reference','{hidden}',NULL,'{hidden}' FROM trading.side_schedules WHERE id='{unseen_schedule}';")
        assert client.call('trading/workspace', body, expected=403)['code'] == 'access_denied'
    finally:
        change('side_schedule_authorities', f"DELETE FROM trading.side_schedule_authorities WHERE schedule_id='{unseen_schedule}' AND authority_catalog_id='{hidden}';")
        change('side_schedules', f"UPDATE trading.side_schedules SET content_hash=decode('{digest}','hex') WHERE id='{corrupt_schedule}';")
        literal = mappings.replace("'", "''")
        change('instrument_side_schedules', f"INSERT INTO trading.instrument_side_schedules SELECT * FROM jsonb_populate_recordset(NULL::trading.instrument_side_schedules,'{literal}'::jsonb) ON CONFLICT DO NOTHING;")
    assert client.call('trading/workspace', body) == read
    print('PASS Blotter batch: needs-rebooking rows, a corrupt program and corrupt carried and paged content refuse as instrument by instrument, with the same codes and bindings', flush=True)
