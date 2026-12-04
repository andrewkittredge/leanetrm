"""The interactive preview runs the lifecycle scheduler with explicit synthetic demo policies."""
from datetime import datetime,timedelta,timezone
import time
from uuid import uuid4

from preview_client import PreviewClient

# The owner's 2026-11-29 choice for the synthetic demo, stated independently of the seed:
# listed-option expiry runs automatically; margin, swap determination and gas billing wait for review.
EXPECTED={
    'baseline':[('futures.margin','review'),('gas.bill_daily','review'),('swap.determine','review')],
    'exchange':[('futures.margin','review'),('option.expiry','automatic')],
}
WINDOW=('2020-01-01T00:00:00Z','2040-01-01T00:00:00Z')


def wait_for_close(client,query,catalog,day,expected):
    deadline=time.monotonic()+900
    while True:
        outcomes=query(f"SELECT coalesce(string_agg(DISTINCT p.action||'='||r.mode,','),'') FROM automation.lifecycle_results r JOIN automation.runs run ON run.id=r.run_id JOIN automation.jobs j ON j.id=run.job_id JOIN automation.lifecycle_profiles p ON p.id=j.lifecycle_profile_id WHERE p.catalog_id='{catalog}' AND r.mode<>'discovery';")
        actual=dict(part.split('=') for part in outcomes.split(',') if part)
        report=client.call('jobs/end-of-day',dict(businessDate=day,page=0))
        enrolled=next(row for row in report['rows'] if row['session']=='demo_eod')
        failures=query(f"SELECT coalesce(string_agg(j.name||':'||coalesce(r.error_code,j.state),','),'') FROM automation.jobs j JOIN automation.lifecycle_profiles p ON p.id=j.lifecycle_profile_id LEFT JOIN automation.runs r ON r.job_id=j.id WHERE p.catalog_id='{catalog}' AND j.state IN('blocked','expired','cancelled');")
        assert not failures,failures
        assert enrolled['issues']==len(enrolled['exceptions']),enrolled
        assert all(e['state']=='ready' and e['reason'] in ('owner_quota','dispatch_limit') for e in enrolled['exceptions']),enrolled
        if not enrolled['issues'] and expected.issubset(actual) and all(e['scanned'] for e in enrolled['enrollments']) and all(task['state']=='completed' for task in enrolled['tasks']):
            return actual
        assert time.monotonic()<deadline,f'End-of-day did not produce its required outcomes: {actual}; {enrolled}'
        time.sleep(2)


def run_checks(url,query,manifests,seed):
    """`manifests` maps each preview example to its manifest; `seed(example)` repeats that example's policy seed."""
    assert set(manifests)==set(EXPECTED),manifests.keys()
    for example,manifest in manifests.items():
        catalog=manifest['catalogId']
        rows=query(f"SELECT coalesce(string_agg(action||'='||mode,',' ORDER BY action,mode),'') FROM lifecycle.action_policies WHERE catalog_id='{catalog}' AND action<>'gas.futures.delivery';")
        assert [tuple(r.split('=')) for r in rows.split(',') if r]==EXPECTED[example],f'{example} demo lifecycle policies: {rows}'
        outside=query(f"SELECT count(*) FROM lifecycle.action_policies WHERE catalog_id='{catalog}' AND(from_at,until_at)<>('{WINDOW[0]}','{WINDOW[1]}');")
        assert outside=='0',f'{example} has {outside} demo policies outside the stated window'
        tables=('lifecycle.action_policies','lifecycle.commands','lifecycle.option_profiles','lifecycle.swap_profiles',
            'settlement_data.futures_margin_policies','settlement_data.futures_margin_adoptions','settlement_data.futures_margin_commands',
            'trading.trades','trading.gas_owned_accounts','trading.gas_quantity_revisions','trading.futures_option_events',
            'automation.close_sweep_enrollments','automation.gas_billing_enrollments')
        facts="SELECT concat_ws('|',"+','.join(f"(SELECT count(*) FROM {table} WHERE catalog_id='{catalog}')" for table in tables)+f",(SELECT count(*) FROM automation.jobs j JOIN automation.lifecycle_profiles p ON p.id=j.lifecycle_profile_id WHERE p.catalog_id='{catalog}'));"
        scheduler=f'preview_{example}_scheduler'
        logins=query(f"SELECT string_agg(l.worker_login,',') FROM automation.pilot_runtime_logins l JOIN automation.workers w ON w.login=l.worker_login "
            f"WHERE l.catalog_id='{catalog}' AND w.kind='scheduler' AND(w.tenant_id,w.workspace_id)=('{manifest['tenantId']}','{manifest['workspaceId']}');")
        assert logins==scheduler,f'{example} needs exactly its own scheduler with a lifecycle runtime, found {logins}'
        client=PreviewClient(url,example);client.bootstrap();client.call('profile',{'profile':'trader'})
        day={'baseline':'2021-02-01','exchange':'2026-12-01'}[example]
        report=client.call('jobs/end-of-day',dict(businessDate=day,page=0))
        assert report['businessDate']==day and report['scope']=='Jobs visible to you' and report['registeredSchedulers']==1,report
        assert report['totals']['sessions']==len(report['rows']),report
        enrolled=next((row for row in report['rows'] if row['session']=='demo_eod'),None)
        assert enrolled and enrolled['enrollments'],f'{example} has no executable end-of-day enrollment: {report}'
        expected={'futures.margin','swap.determine','gas.bill_daily'} if example=='baseline' else {'futures.margin','option.expiry'}
        actual=wait_for_close(client,query,catalog,day,expected)
        assert actual==dict(EXPECTED[example]),actual
        report=client.call('jobs/end-of-day',dict(businessDate=day,page=0))
        enrolled=next(row for row in report['rows'] if row['session']=='demo_eod')
        assert enrolled['processingState']=='review_required',enrolled
        assert query(f"SELECT count(*) FROM settlement_data.futures_margin_determinations WHERE catalog_id='{catalog}';")=='0','Review mode must not apply margin'
        if example=='baseline':
            assert query(f"SELECT count(*) FROM settlement_data.futures_margin_adoptions WHERE catalog_id='{catalog}';")=='8','Every seeded baseline future needs margin adoption'
            assert query(f"SELECT count(DISTINCT id) FROM lifecycle.swap_profiles WHERE catalog_id='{catalog}';")=='48','Both payment memberships of all 24 seeded swaps need profiles'
            assert query(f"SELECT count(*) FROM settlement_data.swap_determinations WHERE catalog_id='{catalog}';")=='0','Review mode must not determine swap cash'
            assert query(f"SELECT count(*) FROM trading.gas_cash_determinations WHERE catalog_id='{catalog}';")=='0','Review mode must not issue gas cash'
        else:
            assert query(f"SELECT count(*) FROM settlement_data.futures_margin_adoptions WHERE catalog_id='{catalog}';")=='13','Twelve supported seeded futures and the exercise-created future need adoption'
            outcomes=query(f"SELECT string_agg(outcome,',' ORDER BY outcome) FROM trading.futures_option_events WHERE catalog_id='{catalog}' AND kind='expiry';")
            assert outcomes=='abandoned,exercised',f'Expected one exercised right and one unexercised expiry: {outcomes}'
            assert query(f"SELECT count(*) FROM trading.futures_option_events e JOIN market_data.observations o ON(o.catalog_id,o.id)=(e.catalog_id,e.settlement_observation_id) WHERE e.catalog_id='{catalog}' AND e.kind='expiry' AND(e.settlement_price<>3.25 OR o.observed_at<>'2026-11-24T19:30:00Z');")=='0','Expiry must use the independently supplied dated settlement'
            assert query(f"SELECT count(*) FROM trading.futures_option_events e JOIN trading.trade_revisions r ON(r.catalog_id,r.trade_id,r.revision)=(e.catalog_id,e.futures_trade_id,1) JOIN settlement_data.futures_margin_adoptions a ON(a.catalog_id,a.trade_id,a.binding_id)=(r.catalog_id,r.trade_id,r.binding_id) WHERE e.catalog_id='{catalog}' AND e.outcome='exercised' AND r.lots=1 AND r.execution_price=3.15;")=='1','Exercise must create its strike-basis future with exact margin adoption'
            assert query(f"SELECT count(DISTINCT child.job_id) FROM automation.close_sweep_children child JOIN trading.futures_option_events e ON(e.catalog_id,e.futures_trade_id)=(child.catalog_id,child.trade_id) JOIN market_data.market_closes close ON(close.catalog_id,close.id)=(child.catalog_id,child.close_id) JOIN automation.runs run ON run.job_id=child.job_id JOIN automation.lifecycle_results result ON result.run_id=run.id WHERE child.catalog_id='{catalog}' AND child.action='futures.margin' AND e.kind='expiry' AND e.outcome='exercised' AND close.session_code='demo_eod' AND close.business_date='2026-12-01' AND run.state='succeeded' AND result.mode='review';")=='1','The later close must complete margin review for the exercise-created future'
            assert query(f"SELECT count(*) FROM trading.gas_owned_lots WHERE catalog_id='{catalog}';")=='0','Option exercise must not invent physical title'
        print(f'PASS {example} recorded close, enrolled jobs and real worker reach EOD under exactly the agreed policies',flush=True)
        before=query(facts)
        seed(example)
        assert query(facts)==before,f'Repeating the {example} seed recorded another policy or command'
        now=datetime.now(timezone.utc)
        job=client.call('jobs/create',dict(requestId=str(uuid4()),name='Synthetic scheduler readiness',operation='worker_check',
            dueAt=(now+timedelta(seconds=2)).isoformat(),expiresAt=(now+timedelta(minutes=10)).isoformat(),intervalSeconds=None,timeZone='UTC',
            misfire='run_once',overlap='forbid',timeoutSeconds=30,maximumAttempts=1,profileId=None,profileVersion=None))
        deadline=time.monotonic()+60
        while (state:=next(j['state'] for j in client.call('jobs')['jobs'] if j['id']==job['id']))!='completed':
            assert state=='active' and time.monotonic()<deadline,f'The {example} scheduler did not complete a readiness job: {state}'
            time.sleep(.5)
        run=query(f"SELECT state||'|'||worker_login FROM automation.runs WHERE job_id='{job['id']}';")
        assert run==f'succeeded|{scheduler}',run
        print(f'PASS {example} preview: explicit demo lifecycle policies seed idempotently and its own running scheduler completes a readiness job',flush=True)
    logins="'preview_baseline_scheduler','preview_exchange_scheduler'"
    assert query(f"SELECT min(started_at)>=(SELECT max(granted_from) FROM security.role_grants WHERE principal_id IN(SELECT principal_id FROM automation.workers WHERE login IN({logins}))) FROM automation.runs WHERE worker_login IN({logins});")=='t','Both service registrations must commit before either scheduler starts work'
    print('PASS both markets finish service provisioning before the first scheduler run',flush=True)
