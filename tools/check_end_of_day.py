"""Operational end-of-day status uses session calendars, actual closes and authorized enrollments."""
import json
from uuid import uuid4
from check_reference_editing import main
from check_lifecycle_option_scheduling import fixture as option_fixture, prepare
from check_close_sweeps import enrollment, save, page, literal


def fixture(root):
    reference, market, security, manifest = option_fixture(root)
    marker = "UPDATE ref_data.revisions SET state='sealed'"
    assert market.count(marker) == 1
    market = market.replace(marker, f"INSERT INTO ref_data.calendar_days VALUES('{manifest['referenceCatalogId']}','{manifest['referenceRevisionId']}',"
        "'synthetic_option_task_days','2026-10-29',false,'Synthetic holiday');\n" + marker)
    return reference, market, security, manifest


def checks(query, manifest):
    setup = prepare(query, manifest)
    catalog, call = setup['catalog'], setup['call']
    def read(day, profile='trader'):
        return json.loads(call(f"SELECT automation.end_of_day_status('{catalog}','{day}',0)::text;", profile))
    def session(value):
        return next(row for row in value['rows'] if row['session'] == 'synthetic_option_task_close')
    recorded = session(read('2026-10-27'))
    assert recorded['closeState'] == 'recorded' and recorded['closeId'] == setup['close'], recorded
    assert recorded['processingState'] == 'not_enrolled', recorded
    assert session(read('2026-10-28'))['closeState'] == 'missing'
    holiday = session(read('2026-10-29'))
    assert holiday['closeState'] == 'calendar_closed' and holiday['dueAt'] is None, holiday
    request = enrollment(dict(session='synthetic_option_task_close', bookIds=[setup['book']],
        actions=['option.expiry'], futuresPolicyId=None, futuresPolicyRevision=None, physicalDelivery=True,
        swapDuePolicy=None, pageLimit=8, dispatchLimit=8, **{'from':'2026-10-01','to':'2026-11-01'}))
    saved = save(call, catalog, request)
    job = saved['id']
    enrolled = session(read('2026-10-27'))
    assert enrolled['processingState'] == 'pending' and enrolled['enrollments'][0]['jobId'] == job, enrolled
    # A viewer may see the session's close, but another user's private job must not enter their report or totals.
    viewer = session(read('2026-10-27', 'viewer'))
    assert viewer['enrollments'] == [] and viewer['processingState'] == 'not_enrolled', viewer
    assert read('2026-10-27')['totals']['recorded'] >= 1
    print('PASS actual closes, missing closes, holidays, absent enrollments and private job scope remain distinct', flush=True)
    from check_pilot_close import prepare as provision
    provision(query, manifest)
    query("INSERT INTO security.role_permissions SELECT role_id,p FROM security.role_permissions CROSS JOIN unnest(ARRAY['AmendTrade','BookTrade','ReadGasOwnedHoldings','RecordGasOwnedHoldings'])p WHERE permission='ImportObservations' ON CONFLICT DO NOTHING;")
    # A saved option profile still points to policy revision 1 after a new policy revision. Admission must refuse it.
    changed = {**setup['policy'], 'operationId':str(uuid4()), 'expectedRevision':1, 'mode':'review'}
    call(f"SELECT lifecycle.save_policy('{catalog}',{literal(changed)});")
    _, scanned = page(query, manifest, job)
    assert scanned['dispatched'] == 0 and scanned['dispatch'][0]['state'] == 'refused', scanned
    refused = session(read('2026-10-27'))
    assert refused['processingState'] == 'attention' and refused['exceptions'][0]['reason'], refused
    print('PASS a refused child dispatch cannot turn a swept close green and retains its reason', flush=True)
    # ReadJobs remains sufficient for operational reasons after trade-read authority is lost.
    query(f"DELETE FROM security.role_permissions WHERE permission='ReadTrades' AND role_id IN(SELECT role_id FROM security.role_grants WHERE principal_id=(SELECT owner_id FROM automation.jobs WHERE id='{job}'));")
    without_trades = session(read('2026-10-27'))
    assert without_trades['exceptions'] and all('tradeId' not in row for row in without_trades['exceptions']), without_trades
    print('PASS operational exceptions disclose no trade identifiers without trade-read authority', flush=True)
    try:
        call(f"SELECT automation.require_end_of_day_authority('{catalog}',clock_timestamp()-interval '1 second');")
    except RuntimeError as error:
        assert 'job_denied' in str(error), error
    else:
        raise AssertionError('An expired publication deadline was renewed')
    print('PASS the report publication check preserves its original authority deadline', flush=True)

    # A natural timed grant must not expand an already admitted scope. Delay only the two read phases
    # in this disposable fixture, so the grant is active at row selection and gone at publication.
    viewer = query(f"SELECT principal_id FROM security.identity_bindings WHERE issuer='{manifest['identityIssuer']}' AND subject='viewer';")
    role, grant = str(uuid4()), str(uuid4())
    query(f"INSERT INTO security.roles(id,code,name) VALUES('{role}','synthetic_timed_eod_manager','Synthetic timed end of day manager');INSERT INTO security.role_permissions VALUES('{role}','ManageJobs');")
    original = query("SELECT prosrc FROM pg_proc WHERE oid='automation.end_of_day_status(uuid,date,integer)'::regprocedure;")
    delayed = original.replace('FOR s IN SELECT * FROM market_data.close_sessions', 'PERFORM pg_sleep(2);FOR s IN SELECT * FROM market_data.close_sessions')
    delayed = delayed.replace('PERFORM automation.require_end_of_day_authority(catalog,deadline);', 'PERFORM pg_sleep(2);PERFORM automation.require_end_of_day_authority(catalog,deadline);')
    frozen = '(operates OR ((j.tenant_id,j.workspace_id)=(admitted.tenant_id,admitted.workspace_id) AND (j.owner_id=admitted.actor_id OR manages)))'
    assert delayed.count('pg_sleep(2)') == 2 and delayed.count(frozen) == 3
    def install(body):
        query("UPDATE pg_proc SET prosrc='"+body.replace("'", "''")+"' WHERE oid='automation.end_of_day_status(uuid,date,integer)'::regprocedure;")
    try:
        for freeze in (False, True):
            install(delayed if freeze else delayed.replace(frozen, 'true'))
            query(f"INSERT INTO security.role_grants VALUES('{grant}','{viewer}','{role}','{manifest['tenantId']}','{manifest['workspaceId']}',clock_timestamp()+interval '1 second',clock_timestamp()+interval '3 seconds',false) "
                "ON CONFLICT(id) DO UPDATE SET granted_from=excluded.granted_from,granted_to=excluded.granted_to;")
            value = session(read('2026-10-27', 'viewer'))
            assert bool(value['enrollments']) is not freeze, value
    finally:
        install(original)
        query(f"DELETE FROM security.role_grants WHERE id='{grant}';")
    print('PASS a timed management grant cannot widen an admitted report; removing the scope fence reproduces disclosure', flush=True)


if __name__ == '__main__':
    main(checks=checks, fixture_factory=fixture)
