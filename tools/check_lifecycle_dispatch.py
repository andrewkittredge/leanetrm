"""Fair polling and visible waiting reasons on a disposable stock PostgreSQL database."""
import json
import os
import select
import subprocess
import sys
from pathlib import Path
from uuid import uuid4
from check_reference_editing import main
from check_lifecycle_option_scheduling import fixture, prepare
from check_close_sweeps import enrollment, save, literal
from check_pilot_close import prepare as provision


def upgrade_checks(query, migration):
    if migration.name != '0476_lifecycle_dispatch.sql': return
    from assistant_context import check_guard
    signatures = ('automation.claim_lifecycle_next(uuid,integer)', 'automation.description(automation.jobs)')
    changes = [(sql, signature) for signature in signatures for sql in (
        f"ALTER FUNCTION {signature} SET work_mem='64kB';",
        f"ALTER FUNCTION {signature} SECURITY INVOKER;",
        f"GRANT EXECUTE ON FUNCTION {signature} TO PUBLIC;",
        f"ALTER FUNCTION {signature} OWNER TO CURRENT_USER;",
        f"UPDATE pg_proc SET prosrc=prosrc||' ' WHERE oid='{signature}'::regprocedure;")]
    check_guard(query, migration.read_text(), '0476', 'lifecycle_dispatch_upgrade', changes)


def checks(query, manifest):
    setup = prepare(query, manifest)
    catalog, call = setup['catalog'], setup['call']
    margin_policy = {**setup['policy'], 'operationId':str(uuid4()), 'policyId':str(uuid4()), 'action':'futures.margin', 'mode':'review'}
    call(f"SELECT lifecycle.save_policy('{catalog}',{literal(margin_policy)});")
    service = provision(query, manifest)
    query("INSERT INTO security.role_permissions SELECT role_id,p FROM security.role_permissions CROSS JOIN unnest(ARRAY['AmendTrade','ReadGasOwnedHoldings','RecordGasOwnedHoldings'])p WHERE permission='ImportObservations' ON CONFLICT DO NOTHING;")
    def create(actions, name):
        return save(call, catalog, enrollment(dict(session='synthetic_option_task_close', bookIds=[setup['book']],
            actions=actions, futuresPolicyId=margin_policy['policyId'] if 'futures.margin' in actions else None, futuresPolicyRevision=1 if 'futures.margin' in actions else None, physicalDelivery='futures.margin' in actions,
            swapDuePolicy='swap_period_ended_by_close_business_day_v1' if 'swap.determine' in actions else None,
            pageLimit=8, dispatchLimit=8, **{'from':'2026-10-01','to':'2026-11-01'}), name=name))['id']
    denied = [create(['option.expiry'], f'Synthetic permission wait {i}') for i in range(32)]
    eligible = [create(['futures.margin'], f'Synthetic eligible sweep {i}') for i in range(32)]
    claim = lambda: query(f"SET SESSION AUTHORIZATION pilot_fixture_scheduler;SELECT automation.claim_lifecycle_next('{uuid4()}',120)::text;")
    assert claim() == '', 'The first bounded poll inspects the 32 tasks this worker cannot execute'
    from scheduler_fixture import provision as provision_other
    other, _ = provision_other(query, manifest, 'synthetic_other')
    query("DELETE FROM security.role_permissions WHERE role_id=(SELECT id FROM security.roles WHERE code='synthetic_other_lifecycle_service') AND permission='ReadGasOwnedHoldings';")
    other_claim = json.loads(query(f"SET SESSION AUTHORIZATION {other};SELECT automation.claim_lifecycle_next('{uuid4()}',120)::text;") or '{}')
    assert other_claim.get('jobId') in denied, f'The second worker must traverse independently: {other_claim}'
    next_run = json.loads(claim() or '{}')
    assert next_run.get('jobId') in eligible, 'Unauthorized tasks starved an eligible task on the second poll'
    print('PASS 32 permission waits cannot starve eligible lifecycle work', flush=True)
    listing = json.loads(call("SELECT automation.job_list(0)::text;"))
    waiting_id = next(j for j in denied if j != other_claim['jobId'])
    waiting = next(j for j in listing['jobs'] if j['id'] == waiting_id)
    assert waiting['dispatch'] is None, 'A configuration/authority change invalidates the old diagnosis'
    query(f"DELETE FROM automation.lifecycle_dispatch_observations WHERE job_id='{waiting_id}' AND worker_login='pilot_fixture_scheduler';")
    claim()
    listing = json.loads(call("SELECT automation.job_list(0)::text;"))
    waiting = next(j for j in listing['jobs'] if j['id'] == waiting_id)
    assert waiting['dispatch']['reason'] == 'worker_permission_missing', waiting
    assert query(f"SELECT count(*) FROM automation.runs WHERE job_id=ANY(ARRAY[{','.join(repr(j)+'::uuid' for j in denied)}]);") == '1'
    print('PASS waiting reason is visible without creating a run or disabling another worker', flush=True)
    # Expiry is housekeeping: even the worker that cannot execute the task must reconcile it.
    query(f"UPDATE automation.jobs SET expires_at=clock_timestamp()-interval '1 second',last_reconciled_at='-infinity' WHERE id='{waiting_id}';")
    query(f"DELETE FROM automation.lifecycle_dispatch_observations WHERE job_id='{waiting_id}' AND worker_login='pilot_fixture_scheduler';")
    claim()
    assert query(f"SELECT state FROM automation.jobs WHERE id='{waiting_id}';") == 'expired'
    # Restored current authority takes effect without recreating the task.
    query("INSERT INTO security.role_permissions SELECT role_id,'BookTrade' FROM security.role_permissions WHERE permission='ImportObservations' ON CONFLICT DO NOTHING;")
    query("UPDATE automation.jobs SET state='paused' WHERE id IN("+','.join(repr(j) for j in eligible)+");")
    recovered = json.loads(claim() or '{}')
    assert recovered.get('jobId') in denied and recovered.get('jobId') != waiting_id, recovered
    print('PASS ineligible jobs expire and restored authority permits ordinary recovery', flush=True)
    # A poller must skip a live row lock, rather than holding the job while waiting for its runtime's run.
    pending = next(j for j in denied if j not in (waiting_id, other_claim['jobId'], recovered['jobId']))
    query("UPDATE automation.jobs SET state='paused' WHERE operation='lifecycle_action_v1';")
    query(f"UPDATE automation.jobs SET state='active' WHERE id IN('{next_run['jobId']}','{pending}');")
    psql = Path(sys.argv[sys.argv.index('--pg-bin')+1])/'psql'
    env = {**os.environ, 'PGHOST':query('SHOW unix_socket_directories;'), 'PGPORT':'55439', 'PGDATABASE':'postgres', 'PGUSER':'preview_owner'}
    locker = subprocess.Popen([str(psql),'-X','-qAt','-v','ON_ERROR_STOP=1'],env=env,stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=subprocess.PIPE,text=True)
    try:
        locker.stdin.write(f"BEGIN;SELECT 1 FROM automation.runs WHERE id='{next_run['id']}' FOR UPDATE;SELECT 'READY';\n");locker.stdin.flush()
        assert select.select([locker.stdout], [], [], 5)[0], 'The owned run lock was not acquired'
        assert locker.stdout.readline().strip() == '1'
        assert locker.stdout.readline().strip() == 'READY'
        raw = query(f"SET SESSION AUTHORIZATION {other};SET statement_timeout='1000ms';SELECT automation.claim_lifecycle_next('{uuid4()}',120)::text;")
        assert json.loads(raw)['jobId'] == pending
    finally:
        locker.communicate('ROLLBACK;\n',timeout=10)
    print('PASS a busy run cannot deadlock polling or prevent another task being claimed', flush=True)
    query(f"UPDATE automation.jobs SET expires_at=clock_timestamp()-interval '1 second' WHERE id='{next_run['jobId']}';")
    query(f"DELETE FROM automation.lifecycle_dispatch_observations WHERE job_id='{next_run['jobId']}' AND worker_login='{other}';")
    query(f"DELETE FROM automation.pilot_runtime_logins WHERE worker_login='{other}';")
    query(f"SET SESSION AUTHORIZATION {other};SELECT automation.claim_lifecycle_next('{uuid4()}',120);")
    assert query(f"SELECT state||'|'||error_code||'|'||(fence={next_run['fence']}+1)::text FROM automation.runs WHERE id='{next_run['id']}';") == 'failed|job_expired|true'
    print('PASS a worker fences an expired attempt after its market mapping is removed without executing financial work', flush=True)



if __name__ == '__main__':
    main(checks=checks, fixture_factory=fixture, before_migration=upgrade_checks)
