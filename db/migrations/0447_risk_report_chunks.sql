-- Large retained risk reports: private attempt staging, atomic publication and
-- bounded owner-authorized reads. PostgreSQL TOAST compresses the bytea chunks.
BEGIN;
SELECT pg_advisory_xact_lock(730849102);
SET LOCAL lock_timeout='5s';
SET LOCAL statement_timeout='30s';
SELECT 1 FROM security.epoch FOR UPDATE;
DO $guard$DECLARE p pg_proc;contract record;BEGIN
 FOR contract IN SELECT * FROM (VALUES
  ('risk.finish(uuid,uuid,jsonb,text)','bdf3900c913d601f07d8d334eb1f0ce3','text','plpgsql',true,ARRAY['job_id','token','payload','failure'],
   '{openetrm_security_owner=X/openetrm_security_owner,openetrm_risk_worker=X/openetrm_security_owner}'),
  ('risk.summary(risk.jobs)','02ce8589ec6be5f9b69e67d84ef2bdc5','jsonb','sql',false,ARRAY['job'],
   '{openetrm_security_owner=X/openetrm_security_owner}')) x(signature,body,result,language,definer,arguments,acl) LOOP
  SELECT * INTO p FROM pg_proc WHERE oid=to_regprocedure(contract.signature);
  IF NOT FOUND OR md5(p.prosrc)<>contract.body OR p.proargnames IS DISTINCT FROM contract.arguments
   OR p.proowner<>'openetrm_security_owner'::regrole OR p.prorettype<>contract.result::regtype
   OR p.prokind<>'f' OR p.proretset OR p.proisstrict OR p.proleakproof OR p.provariadic<>0 OR p.pronargdefaults<>0
   OR p.proargmodes IS NOT NULL OR p.proallargtypes IS NOT NULL OR p.provolatile<>'v' OR p.proparallel<>'u' OR p.prosecdef<>contract.definer
   OR(SELECT lanname FROM pg_language WHERE oid=p.prolang)<>contract.language
   OR p.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog'] OR p.proacl::text IS DISTINCT FROM contract.acl
  THEN RAISE EXCEPTION 'risk_report_upgrade: unexpected helper %',contract.signature;END IF;
 END LOOP;
 IF to_regprocedure('risk.finish_inline_report(uuid,uuid,jsonb,text)') IS NOT NULL OR to_regprocedure('risk.summary_inline_report(risk.jobs)') IS NOT NULL
 THEN RAISE EXCEPTION 'risk_report_upgrade: helper alias already exists';END IF;
END$guard$;

-- Clone the guarded bodies without moving the public OIDs or their callers.
DO $copy$DECLARE contract record;definition text;prefix text;BEGIN
 FOR contract IN SELECT * FROM(VALUES
  ('risk.finish(uuid,uuid,jsonb,text)','risk.finish','risk.finish_inline_report'),
  ('risk.summary(risk.jobs)','risk.summary','risk.summary_inline_report'))v(signature,source,target) LOOP
  definition=pg_get_functiondef(contract.signature::regprocedure);prefix='CREATE OR REPLACE FUNCTION '||contract.source||'(';
  IF left(definition,length(prefix))<>prefix THEN RAISE EXCEPTION 'risk_report_upgrade: unexpected helper header';END IF;
  EXECUTE 'CREATE FUNCTION '||contract.target||'('||substr(definition,length(prefix)+1);
 END LOOP;
END$copy$;
ALTER FUNCTION risk.finish_inline_report(uuid,uuid,jsonb,text) OWNER TO openetrm_security_owner;
ALTER FUNCTION risk.summary_inline_report(risk.jobs) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION risk.finish_inline_report(uuid,uuid,jsonb,text),risk.summary_inline_report(risk.jobs)
 FROM PUBLIC,openetrm_runtime,openetrm_risk_worker;

CREATE TABLE risk.report_chunks(
 job_id uuid NOT NULL REFERENCES risk.jobs(id) ON DELETE CASCADE,
 attempt integer NOT NULL CHECK(attempt>0),
 chunk_index integer NOT NULL CHECK(chunk_index BETWEEN 0 AND 255),
 payload bytea NOT NULL CHECK(octet_length(payload) BETWEEN 1 AND 1048576),
 digest text NOT NULL CHECK(digest~'^[0-9a-f]{64}$'),
 PRIMARY KEY(job_id,attempt,chunk_index));
ALTER TABLE risk.report_chunks OWNER TO openetrm_security_owner;
REVOKE ALL ON risk.report_chunks FROM PUBLIC,openetrm_runtime,openetrm_risk_worker;
CREATE TABLE risk.report_publications(
 job_id uuid PRIMARY KEY REFERENCES risk.jobs(id) ON DELETE CASCADE,
 attempt integer NOT NULL CHECK(attempt>0),worker_login name NOT NULL,
 lease_sha256 bytea NOT NULL CHECK(octet_length(lease_sha256)=32),
 digest text NOT NULL CHECK(digest~'^[0-9a-f]{64}$'));
ALTER TABLE risk.report_publications OWNER TO openetrm_security_owner;
REVOKE ALL ON risk.report_publications FROM PUBLIC,openetrm_runtime,openetrm_risk_worker;

CREATE FUNCTION risk.stage_report_chunk(job_id uuid,token uuid,part integer,payload bytea,digest text)
RETURNS void LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE job risk.jobs;prior risk.report_chunks;
BEGIN
 job=risk.owned_attempt(job_id,token,false,true);
 IF part IS NULL OR part NOT BETWEEN 0 AND 255 OR payload IS NULL OR octet_length(payload) NOT BETWEEN 1 AND 1048576
  OR digest IS DISTINCT FROM encode(sha256(payload),'hex') THEN RAISE EXCEPTION 'risk_report_chunk';END IF;
 SELECT * INTO prior FROM risk.report_chunks c WHERE(c.job_id,c.attempt,c.chunk_index)=(job.id,job.attempt,part);
 IF FOUND THEN
  IF(prior.payload,prior.digest) IS DISTINCT FROM(payload,digest) THEN RAISE EXCEPTION 'risk_report_conflict';END IF;
 ELSE INSERT INTO risk.report_chunks VALUES(job.id,job.attempt,part,payload,digest);END IF;
 PERFORM risk.owned_attempt(job_id,token,false,false);
END$$;

-- Clear unpublished bytes on cancellation, failure or replacement attempt.
CREATE FUNCTION risk.clear_report_staging() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 IF NEW.state IN('failed','cancelled') OR NEW.attempt<>OLD.attempt THEN
  DELETE FROM risk.report_chunks c WHERE c.job_id=NEW.id;
 END IF;
 RETURN NEW;
END$$;
CREATE TRIGGER clear_report_staging AFTER UPDATE OF state,attempt ON risk.jobs
 FOR EACH ROW EXECUTE FUNCTION risk.clear_report_staging();

CREATE OR REPLACE FUNCTION risk.finish(job_id uuid,token uuid,payload jsonb,failure text) RETURNS text
LANGUAGE plpgsql VOLATILE CALLED ON NULL INPUT PARALLEL UNSAFE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE job risk.jobs;actor risk.workers;parts jsonb;total bigint;digest text;manifest jsonb;count integer;state text;
BEGIN
 -- A lost commit acknowledgement can repeat the exact already committed
 -- artifact command. Current service authority still applies, without a lease
 -- that successful publication has intentionally released.
 IF payload ? 'reportStorage' THEN
  actor=risk.worker();SELECT * INTO job FROM risk.jobs WHERE id=job_id FOR NO KEY UPDATE;
  IF job.state='completed' THEN
   IF(job.catalog_id,job.tenant_id,job.workspace_id) IS DISTINCT FROM(actor.catalog_id,actor.tenant_id,actor.workspace_id)
    OR failure IS NOT NULL OR payload IS DISTINCT FROM job.result
    OR NOT EXISTS(SELECT FROM risk.report_publications r WHERE(r.job_id,r.attempt,r.worker_login,r.lease_sha256,r.digest)=
     (job.id,job.attempt,session_user,sha256(convert_to(token::text,'UTF8')),payload#>>'{reportStorage,digest}'))
   THEN RAISE EXCEPTION 'risk_job_fence' USING ERRCODE='42501';END IF;
   actor=risk.worker();
   IF NOT risk.authorized(job)
    OR risk.needs_gas(job) AND NOT security.principal_has_permission(actor.principal_id,actor.tenant_id,actor.workspace_id,'ReadGasOwnedHoldings',clock_timestamp())
    OR risk.needs_gas_park_custody(job,false) AND NOT security.principal_has_permission(actor.principal_id,actor.tenant_id,actor.workspace_id,'ReadGasOperations',clock_timestamp())
   THEN RAISE EXCEPTION 'risk_job_authority_changed' USING ERRCODE='42501';END IF;
   RETURN 'completed';
  END IF;
 END IF;
 job=risk.owned_attempt(job_id,token,true,true);
 IF job.state='cancellation_requested' THEN RETURN job.state;END IF;
 IF payload ? 'reportStorage' THEN
  manifest=payload->'reportStorage';
  SELECT jsonb_agg(jsonb_build_object('index',c.chunk_index,'bytes',octet_length(c.payload),'sha256',c.digest) ORDER BY c.chunk_index),
   sum(octet_length(c.payload)),count(*),
   encode(sha256(convert_to('risk_report_utf8_chunks_v1'||E'\n'||
    string_agg(c.chunk_index::text||':'||octet_length(c.payload)::text||':'||c.digest||E'\n','' ORDER BY c.chunk_index),'UTF8')),'hex')
   INTO parts,total,count,digest FROM risk.report_chunks c WHERE(c.job_id,c.attempt)=(job.id,job.attempt);
  IF failure IS NOT NULL OR count NOT BETWEEN 1 AND 256 OR total NOT BETWEEN 8388609 AND 268435456
   OR manifest IS DISTINCT FROM jsonb_build_object('protocol','risk_report_utf8_chunks_v1','digest',digest,'bytes',total,'chunks',parts)
   OR (SELECT min(c.chunk_index)<>0 OR max(c.chunk_index)<>count-1 FROM risk.report_chunks c WHERE(c.job_id,c.attempt)=(job.id,job.attempt))
   OR EXISTS(SELECT FROM risk.report_chunks c WHERE(c.job_id,c.attempt)=(job.id,job.attempt) AND c.chunk_index<count-1 AND octet_length(c.payload)<>1048576)
   OR jsonb_typeof(payload->'summary') IS DISTINCT FROM 'object' OR pg_column_size(payload)>65536
   OR (SELECT count(*) FROM jsonb_object_keys(payload))<>2
  THEN RAISE EXCEPTION 'risk_report_manifest';END IF;
 END IF;
 state=risk.finish_inline_report(job_id,token,payload,failure);
 IF payload ? 'reportStorage' AND state='completed' THEN
  INSERT INTO risk.report_publications VALUES(job.id,job.attempt,session_user,sha256(convert_to(token::text,'UTF8')),digest);
 END IF;
 RETURN state;
END$$;

CREATE OR REPLACE FUNCTION risk.summary(job risk.jobs) RETURNS jsonb
LANGUAGE plpgsql VOLATILE CALLED ON NULL INPUT PARALLEL UNSAFE SECURITY INVOKER SET search_path=pg_catalog AS $$
BEGIN
 IF job.result ? 'reportStorage' THEN job.result=job.result->'summary';END IF;
 RETURN risk.summary_inline_report(job);
END$$;

CREATE FUNCTION risk.read_report_chunk(job_id uuid,manifest_digest text,part integer) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE job risk.jobs;chunk risk.report_chunks;result jsonb;
BEGIN
 job=risk.owner(job_id);
 IF job.state<>'completed' OR manifest_digest IS NULL OR manifest_digest IS DISTINCT FROM job.result#>>'{reportStorage,digest}'
  OR part IS NULL OR part NOT BETWEEN 0 AND 255 THEN RAISE EXCEPTION 'risk_report_manifest';END IF;
 SELECT * INTO chunk FROM risk.report_chunks c WHERE(c.job_id,c.attempt,c.chunk_index)=(job.id,job.attempt,part);
 IF NOT FOUND THEN RAISE EXCEPTION 'risk_report_chunk';END IF;
 result=jsonb_build_object('id',job.id,'attempt',job.attempt,'digest',manifest_digest,'index',part,
  'bytes',octet_length(chunk.payload),'sha256',chunk.digest,'data',replace(encode(chunk.payload,'base64'),E'\n',''));
 PERFORM risk.owner(job_id);RETURN result;
END$$;

DO $$DECLARE signature regprocedure;BEGIN
 FOREACH signature IN ARRAY ARRAY['risk.stage_report_chunk(uuid,uuid,integer,bytea,text)'::regprocedure,
  'risk.clear_report_staging()'::regprocedure,'risk.finish(uuid,uuid,jsonb,text)'::regprocedure,
  'risk.summary(risk.jobs)'::regprocedure,'risk.read_report_chunk(uuid,text,integer)'::regprocedure] LOOP
  EXECUTE format('ALTER FUNCTION %s OWNER TO openetrm_security_owner',signature);
  EXECUTE format('REVOKE ALL ON FUNCTION %s FROM PUBLIC',signature);
 END LOOP;
END$$;
REVOKE ALL ON FUNCTION risk.finish_inline_report(uuid,uuid,jsonb,text) FROM PUBLIC,openetrm_risk_worker;
REVOKE ALL ON FUNCTION risk.summary_inline_report(risk.jobs) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION risk.stage_report_chunk(uuid,uuid,integer,bytea,text),risk.finish(uuid,uuid,jsonb,text) TO openetrm_risk_worker;
GRANT EXECUTE ON FUNCTION risk.read_report_chunk(uuid,text,integer) TO openetrm_runtime;
COMMIT;
