-- Read-only active job scope under the existing exact-owner risk authority.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;
DO $guard$
DECLARE p pg_proc;BEGIN
 SELECT * INTO p FROM pg_proc WHERE oid=to_regprocedure('automation.pool_directory()');
 IF NOT FOUND OR md5(p.prosrc)<>'ce43d64565aa9ff61d419ffae0a28dd1' OR p.proargnames IS NOT NULL
 OR p.proowner<>'openetrm_security_owner'::regrole OR p.prorettype<>'jsonb'::regtype
 OR p.prokind<>'f' OR p.proretset OR p.proisstrict OR p.proleakproof OR p.provariadic<>0 OR p.pronargdefaults<>0
 OR p.proargmodes IS NOT NULL OR p.proallargtypes IS NOT NULL OR p.provolatile<>'v' OR p.proparallel<>'u' OR NOT p.prosecdef
 OR(SELECT lanname FROM pg_language WHERE oid=p.prolang)<>'plpgsql'
 OR p.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog']
 OR p.proacl::text IS DISTINCT FROM '{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner}'
 THEN RAISE EXCEPTION 'pool_workload_upgrade: unexpected helper automation.pool_directory()';END IF;
 IF to_regprocedure('automation.pool_directory_without_workloads()') IS NOT NULL
 THEN RAISE EXCEPTION 'pool_workload_upgrade: helper alias already exists';END IF;
END$guard$;

CREATE FUNCTION automation.pool_workload(cluster text,task text) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE c security.request_contexts;t automation.pool_tasks;p automation.risk_pools;j risk.jobs;
 summary jsonb;result jsonb;books jsonb;book_count integer;kind text;
BEGIN
 c=automation.actor();
 SELECT rp.* INTO p FROM automation.risk_pools rp JOIN automation.clusters cl ON cl.id=rp.cluster_id
 JOIN risk.workers w ON w.login=rp.worker_login AND(w.tenant_id,w.workspace_id)=(cl.tenant_id,cl.workspace_id)
 WHERE cl.id=cluster AND cl.enabled AND(cl.tenant_id,cl.workspace_id)=(c.tenant_id,c.workspace_id);
 IF NOT FOUND THEN RETURN NULL;END IF;
 SELECT * INTO t FROM automation.pool_tasks WHERE cluster_id=cluster AND task_id=task;
 IF t.job_id IS NULL OR t.seen IS NULL OR t.fresh_until IS NULL OR t.fresh_until<=clock_timestamp() THEN RETURN NULL;END IF;
 j=risk.owner(t.job_id);
 IF j.request->>'convention' IS DISTINCT FROM 'portfolio_instrument_repricing_v1' THEN RETURN NULL;END IF;
 IF j.state NOT IN('running','cancellation_requested') OR j.attempt IS DISTINCT FROM t.attempt_number
 OR j.worker_login IS DISTINCT FROM p.worker_login OR j.lease_expires_at<=clock_timestamp() THEN RETURN NULL;END IF;
 summary=risk.summary(j);kind=coalesce(summary->>'kind','sensitivities');
 SELECT count(*) INTO book_count FROM risk.job_books WHERE job_id=j.id AND catalog_id=j.catalog_id;
 SELECT coalesce(jsonb_agg(jsonb_build_object('id',b.id,'name',b.name) ORDER BY b.name,b.id),'[]') INTO books
 FROM(SELECT b.id,b.name FROM risk.job_books jb JOIN trading.books b ON(b.catalog_id,b.id)=(jb.catalog_id,jb.book_id)
 WHERE jb.job_id=j.id AND jb.catalog_id=j.catalog_id ORDER BY b.name,b.id LIMIT 100)b;
 result=jsonb_build_object('jobId',j.id,'kind',kind,'attempt',j.attempt,'startedAt',j.started_at,
 'scenarioCount',CASE WHEN kind IN('monte_carlo','hybrid_monte_carlo','economic_lifecycle','scenarios') THEN summary->'scenarioCount' END,
 'shocks',CASE WHEN kind='sensitivities' THEN summary->'shocks' END,
 'run',CASE WHEN jsonb_typeof(summary->'run')='object' THEN jsonb_build_object('part',summary#>'{run,part}','parts',summary#>'{run,parts}') END,
 'selectedTradeCount',CASE WHEN jsonb_typeof(j.request->'tradeIds')='array' THEN jsonb_array_length(j.request->'tradeIds') END,
 'bookCount',book_count,'booksTruncated',book_count>100,'books',books);
 -- Do not disclose a finished, expired or reassigned attempt from an old task row.
 j=risk.owner(j.id);
 PERFORM automation.actor();
 IF j.state NOT IN('running','cancellation_requested') OR j.attempt IS DISTINCT FROM t.attempt_number
 OR j.worker_login IS DISTINCT FROM p.worker_login OR j.lease_expires_at<=clock_timestamp()
 OR NOT EXISTS(SELECT FROM automation.pool_tasks current_task
 JOIN risk.jobs current_job ON current_job.id=current_task.job_id AND current_job.attempt=current_task.attempt_number
 JOIN automation.risk_pools rp ON rp.cluster_id=current_task.cluster_id
 JOIN automation.clusters cl ON cl.id=rp.cluster_id
 JOIN risk.workers w ON w.login=rp.worker_login AND(w.tenant_id,w.workspace_id)=(cl.tenant_id,cl.workspace_id)
 WHERE(current_task.cluster_id,current_task.task_id,current_task.job_id,current_task.attempt_number)=(cluster,task,j.id,j.attempt)
 AND current_task.seen IS NOT NULL AND current_task.fresh_until>clock_timestamp() AND rp.worker_login=j.worker_login
 AND current_job.state IN('running','cancellation_requested') AND current_job.worker_login=rp.worker_login AND current_job.lease_expires_at>clock_timestamp()
 AND cl.enabled AND(cl.tenant_id,cl.workspace_id)=(c.tenant_id,c.workspace_id)) THEN RETURN NULL;END IF;
 RETURN result;
EXCEPTION WHEN insufficient_privilege THEN RETURN NULL;
END$$;

-- Keep the public OID so already parsed callers retain the upgraded boundary.
DO $copy$DECLARE definition text=pg_get_functiondef('automation.pool_directory()'::regprocedure);
 prefix text='CREATE OR REPLACE FUNCTION automation.pool_directory(';BEGIN
 IF left(definition,length(prefix))<>prefix THEN RAISE EXCEPTION 'pool_workload_upgrade: unexpected helper header';END IF;
 EXECUTE 'CREATE FUNCTION automation.pool_directory_without_workloads('||substr(definition,length(prefix)+1);
END$copy$;
ALTER FUNCTION automation.pool_directory_without_workloads() OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION automation.pool_directory_without_workloads() FROM PUBLIC,openetrm_runtime,openetrm_risk_worker;
CREATE OR REPLACE FUNCTION automation.pool_directory() RETURNS jsonb
LANGUAGE plpgsql VOLATILE CALLED ON NULL INPUT PARALLEL UNSAFE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE result jsonb;tasks jsonb;BEGIN
 result=automation.pool_directory_without_workloads();
 IF result='null'::jsonb THEN RETURN result;END IF;
 SELECT coalesce(jsonb_agg(t.value||jsonb_build_object('workload',automation.pool_workload(result->>'clusterId',t.value->>'id')) ORDER BY t.ordinality),'[]')
 INTO tasks FROM jsonb_array_elements(result->'tasks') WITH ORDINALITY t;
 PERFORM automation.actor();
 RETURN jsonb_set(result,'{tasks}',tasks);
END$$;
ALTER FUNCTION automation.pool_workload(text,text) OWNER TO openetrm_security_owner;
ALTER FUNCTION automation.pool_directory() OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION automation.pool_workload(text,text),automation.pool_directory() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION automation.pool_directory() TO openetrm_runtime;
COMMIT;
