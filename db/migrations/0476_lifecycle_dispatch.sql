-- Reconcile bounded lifecycle queues independently of the permission to execute their financial work.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;
DO $guard$ DECLARE f record;p pg_proc;BEGIN
 FOR f IN SELECT * FROM(VALUES
 ('automation.claim_lifecycle_next(uuid,integer)','0962bfcc806ae71a786a59fd9bb7275046be8ec9c318908920b5b86e7e5fcf39','{openetrm_security_owner=X/openetrm_security_owner,openetrm_scheduler=X/openetrm_security_owner}'),
 ('automation.description(automation.jobs)','a88b982df8a3422bc2a264262f6469dc752ad494b8e94214534a01baec0adfc7','{openetrm_security_owner=X/openetrm_security_owner}')
 )x(signature,digest,acl) LOOP
 SELECT * INTO p FROM pg_proc WHERE oid=f.signature::regprocedure;
 IF encode(sha256(convert_to(p.prosrc,'UTF8')),'hex')<>f.digest OR p.proowner<>'openetrm_security_owner'::regrole
  OR NOT p.prosecdef OR p.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog'] OR p.provolatile<>'v'
  OR p.proisstrict OR p.proleakproof OR p.proparallel<>'u' OR p.proacl::text IS DISTINCT FROM f.acl
  OR p.prolang<>(SELECT oid FROM pg_language WHERE lanname=CASE WHEN p.proname='description' THEN 'sql' ELSE 'plpgsql' END)
 THEN RAISE EXCEPTION 'lifecycle_dispatch_upgrade: unexpected helper %',f.signature;END IF;
 END LOOP;
END$guard$;
CREATE TABLE automation.lifecycle_dispatch_observations(
 job_id uuid NOT NULL REFERENCES automation.jobs(id),worker_login name NOT NULL REFERENCES automation.workers(login),
 job_version integer NOT NULL,security_generation bigint NOT NULL,reason text CHECK(reason IN('owner_permission_missing','worker_permission_missing')),
 observed_at timestamptz NOT NULL,PRIMARY KEY(job_id,worker_login));
ALTER TABLE automation.lifecycle_dispatch_observations OWNER TO openetrm_security_owner;
ALTER TABLE automation.lifecycle_dispatch_observations ENABLE ROW LEVEL SECURITY;
ALTER TABLE automation.lifecycle_dispatch_observations FORCE ROW LEVEL SECURITY;
CREATE POLICY owner_access ON automation.lifecycle_dispatch_observations TO openetrm_security_owner USING(true) WITH CHECK(true);

CREATE OR REPLACE FUNCTION automation.claim_lifecycle_next(worker_id uuid,lease_seconds integer) RETURNS jsonb
 LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $function$
DECLARE w automation.workers;j automation.jobs;r automation.runs;n timestamptz;BEGIN
 w=automation.worker();n=clock_timestamp();
 IF worker_id IS NULL OR worker_id='00000000-0000-0000-0000-000000000000'::uuid OR lease_seconds IS NULL OR lease_seconds NOT BETWEEN 5 AND 120 THEN RAISE EXCEPTION 'job_input';END IF;
 IF w.kind<>'scheduler' THEN RETURN NULL;END IF;
 FOR j IN SELECT * FROM automation.jobs task WHERE(task.tenant_id,task.workspace_id)=(w.tenant_id,w.workspace_id)
  AND task.operation='lifecycle_action_v1' AND task.state='active' AND task.next_due_at<=n
  AND(task.expires_at<=n OR EXISTS(SELECT 1 FROM automation.pilot_runtime_logins l JOIN automation.lifecycle_profiles p ON p.id=task.lifecycle_profile_id
   WHERE l.worker_login=w.login AND l.catalog_id=p.catalog_id))
  ORDER BY coalesce((SELECT o.observed_at FROM automation.lifecycle_dispatch_observations o
   WHERE o.job_id=task.id AND o.worker_login=w.login AND o.job_version=task.version),'-infinity'),task.next_due_at,task.id FOR UPDATE SKIP LOCKED LIMIT 32 LOOP
  n=clock_timestamp();
  -- Each worker advances its own traversal, even when it cannot execute the inspected task.
  INSERT INTO automation.lifecycle_dispatch_observations VALUES(j.id,w.login,j.version,(SELECT generation FROM security.epoch),NULL,n)
   ON CONFLICT(job_id,worker_login) DO UPDATE SET job_version=excluded.job_version,security_generation=excluded.security_generation,reason=NULL,observed_at=excluded.observed_at;
  -- A runtime locks its run before finishing its job. Never wait in the opposite order while holding the job.
  BEGIN
   PERFORM 1 FROM automation.runs WHERE job_id=j.id AND state='running' FOR UPDATE NOWAIT;
  EXCEPTION WHEN lock_not_available THEN CONTINUE;END;
  UPDATE automation.jobs SET last_reconciled_at=n WHERE id=j.id;
  IF j.expires_at<=n THEN
   UPDATE automation.runs SET state='failed',fence=fence+1,finished_at=n,error_code='job_expired' WHERE job_id=j.id AND state='running';
   UPDATE automation.jobs SET state='expired',version=version+1 WHERE id=j.id;CONTINUE;
  END IF;
  SELECT * INTO r FROM automation.runs WHERE job_id=j.id AND due_at=j.next_due_at FOR UPDATE;
  n=clock_timestamp();w=automation.worker();
  IF j.expires_at<=n THEN CONTINUE;END IF;
  IF r.id IS NOT NULL THEN
   IF r.state<>'running' OR r.lease_until>n THEN CONTINUE;END IF;
   IF r.attempt>=j.maximum_attempts OR r.deadline_at<=n THEN
    UPDATE automation.runs SET state='failed',finished_at=n,error_code='lease_expired',fence=fence+1 WHERE id=r.id;
    UPDATE automation.jobs SET state='blocked',version=version+1 WHERE id=j.id;CONTINUE;
   END IF;
  END IF;
  IF NOT automation.pilot_service_eligible(j,w) THEN
   UPDATE automation.lifecycle_dispatch_observations SET reason=CASE WHEN NOT automation.lifecycle_authorized(j,NULL,n)
    THEN 'owner_permission_missing' ELSE 'worker_permission_missing' END WHERE job_id=j.id AND worker_login=w.login;
   CONTINUE;
  END IF;
  UPDATE automation.lifecycle_dispatch_observations SET reason=NULL WHERE job_id=j.id;
  IF r.id IS NOT NULL THEN
   UPDATE automation.runs SET fence=fence+1,attempt=attempt+1,worker_id=claim_lifecycle_next.worker_id,worker_login=session_user,
    lease_until=least(n+make_interval(secs=>lease_seconds),deadline_at,j.expires_at) WHERE id=r.id RETURNING * INTO r;
  ELSE
   INSERT INTO automation.runs(id,job_id,tenant_id,workspace_id,due_at,job_version,state,fence,attempt,worker_id,worker_login,lease_until,started_at,deadline_at)
    VALUES(gen_random_uuid(),j.id,j.tenant_id,j.workspace_id,j.next_due_at,j.version,'running',1,1,worker_id,session_user,
     least(n+make_interval(secs=>lease_seconds),n+make_interval(secs=>j.timeout_seconds),j.expires_at),n,least(n+make_interval(secs=>j.timeout_seconds),j.expires_at)) RETURNING * INTO r;
  END IF;
  INSERT INTO automation.audit(job_id,run_id,actor_id,action,recorded_at,fence) VALUES(j.id,r.id,w.principal_id,'claimed',n,r.fence);
  RETURN jsonb_build_object('id',r.id,'jobId',j.id,'operation',j.operation,'fence',r.fence,'workerId',r.worker_id,'leaseUntil',r.lease_until,'deadlineAt',r.deadline_at,
   'dueAt',r.due_at,'intervalSeconds',j.interval_seconds,'profile',NULL);
 END LOOP;
 RETURN NULL;
END$function$;

ALTER FUNCTION automation.description(automation.jobs) RENAME TO description_pre_dispatch;
CREATE FUNCTION automation.description(j automation.jobs) RETURNS jsonb
 LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT automation.description_pre_dispatch(j)||jsonb_build_object('dispatch',
  (SELECT jsonb_build_object('reason',o.reason,'observedAt',o.observed_at,'worker',m.display_name) FROM automation.lifecycle_dispatch_observations o JOIN automation.workers w ON w.login=o.worker_login
   JOIN security.workspace_memberships m ON(m.tenant_id,m.workspace_id,m.principal_id)=(w.tenant_id,w.workspace_id,w.principal_id)
   WHERE o.job_id=j.id AND o.job_version=j.version AND j.state='active' AND o.reason IS NOT NULL
    AND o.security_generation=(SELECT generation FROM security.epoch)
    AND NOT EXISTS(SELECT 1 FROM automation.runs r WHERE r.job_id=j.id AND r.state='running' AND r.lease_until>clock_timestamp())
   ORDER BY o.observed_at DESC,o.worker_login LIMIT 1));
$$;
ALTER FUNCTION automation.description(automation.jobs) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION automation.description(automation.jobs) FROM PUBLIC;
COMMIT;
