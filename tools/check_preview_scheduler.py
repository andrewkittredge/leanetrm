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


def run_checks(url,query,manifests,seed):
    """`manifests` maps each preview example to its manifest; `seed(example)` repeats that example's policy seed."""
    assert set(manifests)==set(EXPECTED),manifests.keys()
    for example,manifest in manifests.items():
        catalog=manifest['catalogId']
        rows=query(f"SELECT coalesce(string_agg(action||'='||mode,',' ORDER BY action,mode),'') FROM lifecycle.action_policies WHERE catalog_id='{catalog}';")
        assert [tuple(r.split('=')) for r in rows.split(',') if r]==EXPECTED[example],f'{example} demo lifecycle policies: {rows}'
        outside=query(f"SELECT count(*) FROM lifecycle.action_policies WHERE catalog_id='{catalog}' AND(from_at,until_at)<>('{WINDOW[0]}','{WINDOW[1]}');")
        assert outside=='0',f'{example} has {outside} demo policies outside the stated window'
        facts=f"SELECT(SELECT count(*) FROM lifecycle.action_policies WHERE catalog_id='{catalog}')::text||'|'||(SELECT count(*) FROM lifecycle.commands WHERE catalog_id='{catalog}')::text;"
        before=query(facts)
        seed(example)
        assert query(facts)==before,f'Repeating the {example} policy seed recorded a new policy or command'
        scheduler=f'preview_{example}_scheduler'
        logins=query(f"SELECT string_agg(l.worker_login,',') FROM automation.pilot_runtime_logins l JOIN automation.workers w ON w.login=l.worker_login "
            f"WHERE l.catalog_id='{catalog}' AND w.kind='scheduler' AND(w.tenant_id,w.workspace_id)=('{manifest['tenantId']}','{manifest['workspaceId']}');")
        assert logins==scheduler,f'{example} needs exactly its own scheduler with a lifecycle runtime, found {logins}'
        client=PreviewClient(url,example);client.bootstrap();client.call('profile',{'profile':'trader'})
        day=manifest['frames'][0]['at'][:10]
        report=client.call('jobs/end-of-day',dict(businessDate=day,page=0))
        assert report['businessDate']==day and report['scope']=='Jobs visible to you' and report['registeredSchedulers']==1,report
        assert report['totals']['sessions']==len(report['rows']) and all(not row['enrollments'] for row in report['rows']),report
        print(f'PASS {example} HTTP end-of-day read shows the registered scheduler and explicit missing enrollments',flush=True)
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
