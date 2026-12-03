-- Scheduled close-triggered volatility surface fitting sweeps (D512 Phase B / D519).
-- An explicit per-session enrollment watches one close session within a bounded business-day
-- window and dispatches standard vol_surface_fit_v1 jobs into risk.jobs for each enrolled
-- published surface definition whenever a close in force is recorded or superseded by a
-- replacement close. Requires only RunJobs, ReadMarketData, ReadTrades and PublishMarketData
-- (no AmendTrade or BookTrade), and forbids agent principals and delegated contexts.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

-- 1. Guard every existing function and automation.jobs constraint wrapped or updated by this migration.
DO $guard$
DECLARE f record; p pg_proc; cloned text;
BEGIN
 FOR f IN SELECT * FROM (VALUES
  ('automation.admit_occurrence_inputs()',
   'd5b5cbd7c698923a9bd293572848e24010485356238aa97ae9620db6d879ff08',
   '{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner}',
   'v', 'admit_occurrence_inputs', 'admit_occurrence_inputs_pre_vol_surface_sweeps'),
  ('automation.authorized(automation.jobs)',
   '1a1c8debdc3e74a8a6855a71614dcdaa40f1a388b6c7603b0b91db423a2a8677',
   '{openetrm_security_owner=X/openetrm_security_owner}',
   'v', 'authorized', 'authorized_pre_vol_surface_sweeps'),
  ('automation.pilot_authorized(automation.jobs,uuid)',
   '0cc78c54efcf42ab22d9510b973b4a6893ff89b638870daac5df780e109e4da3',
   '{openetrm_security_owner=X/openetrm_security_owner}',
   'v', 'pilot_authorized', 'pilot_authorized_pre_vol_surface_sweeps'),
  ('automation.pilot_service_eligible(automation.jobs,automation.workers)',
   'c0031d60ebb357dedafca6131027a3a03699043954fe429cae2217f0260db2ca',
   '{openetrm_security_owner=X/openetrm_security_owner}',
   'v', 'pilot_service_eligible', 'pilot_service_eligible_pre_vol_surface_sweeps'),
  ('security.has_permission(text)',
   '80ff305a51acc9802130c6fc2deef76db22cee1673dbfefa7042dc77f82c331f',
   '{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner}',
   'v', 'has_permission', 'has_permission_pre_vol_surface_sweeps'),
  ('security.authority_until(text)',
   'a1e6cacf1156c4558030838b230e2a3c183a37b7343b10bdf992e054debe8704',
   '{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner,openetrm_risk_worker=X/openetrm_security_owner}',
   'v', 'authority_until', 'authority_until_pre_vol_surface_sweeps'),
  ('automation.edit_reason(automation.jobs)',
   '8630d86b7258bc610b2aca1f9eed875292f18338b2f5c2746b75ee5c329e8001',
   '{openetrm_security_owner=X/openetrm_security_owner}',
   'v', 'edit_reason', 'edit_reason_pre_vol_surface_sweeps'),
  ('automation.finish_run(uuid,bigint,uuid,boolean,text,timestamp with time zone)',
   'fd38bc87537c9646509c0654502ed62fde420b7508790bb3b7a1e85f59763a77',
   '{openetrm_security_owner=X/openetrm_security_owner,openetrm_scheduler=X/openetrm_security_owner}',
   'v', 'finish_run', 'finish_run_pre_vol_surface_sweeps'),
  ('risk.authorized(risk.jobs)',
   '97bd3a01bc323616a9afa1953be0d8b4b44afb42ac1a46ec775f60cb6edc8a9a',
   '{openetrm_security_owner=X/openetrm_security_owner}',
   'v', 'authorized', 'authorized_pre_vol_surface_sweeps')
 ) v(signature, digest, acl, volatility, old_name, new_name) LOOP
  SELECT * INTO STRICT p FROM pg_proc WHERE oid=f.signature::regprocedure;
  IF encode(sha256(convert_to(pg_get_functiondef(p.oid),'UTF8')),'hex')<>f.digest
   OR p.proowner<>'openetrm_security_owner'::regrole
   OR p.proacl::text IS DISTINCT FROM f.acl
   OR NOT p.prosecdef
   OR p.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog']
   OR p.proisstrict OR p.proleakproof OR p.provolatile<>f.volatility OR p.proparallel<>'u'
  THEN RAISE EXCEPTION 'vol_surface_sweep_upgrade: unexpected helper %', p.oid::regprocedure; END IF;
  cloned = pg_get_functiondef(p.oid);
  cloned = replace(cloned, 'FUNCTION ' || (SELECT nspname FROM pg_namespace WHERE oid=p.pronamespace) || '.' || f.old_name || '(',
                           'FUNCTION ' || (SELECT nspname FROM pg_namespace WHERE oid=p.pronamespace) || '.' || f.new_name || '(');
  cloned = replace(cloned, f.old_name || '.', f.new_name || '.');
  EXECUTE cloned;
  EXECUTE format('ALTER FUNCTION %s.%I(%s) OWNER TO openetrm_security_owner',
   (SELECT nspname FROM pg_namespace WHERE oid=p.pronamespace), f.new_name, pg_get_function_identity_arguments(p.oid));
  EXECUTE format('REVOKE ALL ON FUNCTION %s.%I(%s) FROM PUBLIC,openetrm_runtime,openetrm_risk_worker,openetrm_scheduler',
   (SELECT nspname FROM pg_namespace WHERE oid=p.pronamespace), f.new_name, pg_get_function_identity_arguments(p.oid));
 END LOOP;
END$guard$;

DO $guard$ BEGIN
 IF NOT EXISTS(SELECT 1 FROM pg_constraint WHERE conrelid='automation.jobs'::regclass AND conname='jobs_operation_check'
  AND encode(sha256(convert_to(pg_get_constraintdef(oid),'UTF8')),'hex')='d3c6c999bf5439314e6ec5fba83f150819e059d667bac6b0b38b311e37a37db3')
 THEN RAISE EXCEPTION 'vol_surface_sweep_upgrade: unexpected jobs_operation_check'; END IF;
 IF NOT EXISTS(SELECT 1 FROM pg_constraint WHERE conrelid='automation.jobs'::regclass AND conname='jobs_check'
  AND encode(sha256(convert_to(pg_get_constraintdef(oid),'UTF8')),'hex')='c609eb0b8f039e812673750c6a16611a4692d71254ee832a244f45bba00d3233')
 THEN RAISE EXCEPTION 'vol_surface_sweep_upgrade: unexpected jobs_check'; END IF;
END$guard$;

-- 2. Immutable profiles, exact-version targets, cursor progress, admissions, scan receipts, dispatches & child links.
CREATE TABLE automation.vol_surface_sweep_profiles(
 id uuid PRIMARY KEY,
 tenant_id uuid NOT NULL,
 workspace_id uuid NOT NULL,
 catalog_id uuid NOT NULL,
 session_code ref_data.code NOT NULL,
 from_day date NOT NULL,
 to_day date NOT NULL,
 CHECK(isfinite(from_day) AND isfinite(to_day) AND from_day<to_day AND to_day-from_day<=366),
 discovery_policy text NOT NULL CHECK(discovery_policy='vol_surface_close_sweep_v1'),
 knowledge_policy text NOT NULL CHECK(knowledge_policy='current_knowledge_at_execution_v1'),
 sensitivity_policy text NOT NULL CHECK(sensitivity_policy='option_sensitivities_layers_v1'),
 ticks integer NOT NULL CHECK(ticks BETWEEN 1 AND 1000),
 price_steps integer CHECK(price_steps IS NULL OR price_steps IN(2,4)),
 absolute_tolerance numeric NOT NULL CHECK(absolute_tolerance>=0 AND absolute_tolerance<1e24 AND absolute_tolerance*1e18=trunc(absolute_tolerance*1e18)),
 delta_relative_tolerance numeric NOT NULL CHECK(delta_relative_tolerance>=0 AND delta_relative_tolerance<=1 AND delta_relative_tolerance*1e18=trunc(delta_relative_tolerance*1e18)),
 gamma_relative_tolerance numeric NOT NULL CHECK(gamma_relative_tolerance>=0 AND gamma_relative_tolerance<=1 AND gamma_relative_tolerance*1e18=trunc(gamma_relative_tolerance*1e18)),
 page_limit integer NOT NULL CHECK(page_limit BETWEEN 1 AND 8),
 dispatch_limit integer NOT NULL CHECK(dispatch_limit BETWEEN 1 AND page_limit),
 UNIQUE(id,tenant_id,workspace_id),
 UNIQUE(id,catalog_id),
 FOREIGN KEY(tenant_id,workspace_id) REFERENCES security.workspaces(tenant_id,id),
 FOREIGN KEY(catalog_id,session_code) REFERENCES market_data.close_sessions(catalog_id,code)
);

CREATE TABLE automation.vol_surface_sweep_enrollments(
 id uuid NOT NULL,
 revision integer NOT NULL CHECK(revision>0),
 profile_id uuid NOT NULL UNIQUE,
 catalog_id uuid NOT NULL,
 job_id uuid NOT NULL,
 PRIMARY KEY(id,revision),
 UNIQUE(profile_id,catalog_id),
 FOREIGN KEY(profile_id,catalog_id) REFERENCES automation.vol_surface_sweep_profiles(id,catalog_id),
 FOREIGN KEY(job_id) REFERENCES automation.jobs(id) DEFERRABLE INITIALLY DEFERRED
);

CREATE TABLE automation.vol_surface_sweep_targets(
 profile_id uuid NOT NULL,
 catalog_id uuid NOT NULL,
 definition_id uuid NOT NULL,
 definition_version integer NOT NULL CHECK(definition_version BETWEEN 1 AND 64),
 PRIMARY KEY(profile_id,definition_id,definition_version),
 FOREIGN KEY(profile_id,catalog_id) REFERENCES automation.vol_surface_sweep_enrollments(profile_id,catalog_id),
 FOREIGN KEY(catalog_id,definition_id,definition_version) REFERENCES market_data.vol_surface_definition_versions(catalog_id,definition_id,version)
);

CREATE TABLE automation.vol_surface_sweep_progress(
 profile_id uuid PRIMARY KEY,
 catalog_id uuid NOT NULL,
 swept_order integer NOT NULL DEFAULT 0 CHECK(swept_order>=0),
 close_id uuid,
 after_definition_id uuid,
 after_definition_version integer,
 FOREIGN KEY(profile_id,catalog_id) REFERENCES automation.vol_surface_sweep_enrollments(profile_id,catalog_id),
 FOREIGN KEY(catalog_id,close_id) REFERENCES market_data.market_closes(catalog_id,id),
 CHECK(num_nonnulls(after_definition_id,after_definition_version) IN(0,2)
  AND(after_definition_id IS NULL OR close_id IS NOT NULL)
  AND(after_definition_version IS NULL OR after_definition_version BETWEEN 1 AND 64))
);

CREATE TABLE automation.vol_surface_sweep_admissions(
 context_id uuid PRIMARY KEY REFERENCES automation.pilot_run_contexts(context_id),
 security_generation bigint NOT NULL,
 authority_until ref_data.instant NOT NULL,
 checked_at ref_data.instant NOT NULL,
 CHECK(checked_at<authority_until)
);

CREATE TABLE automation.vol_surface_sweep_commands(
 tenant_id uuid NOT NULL,
 workspace_id uuid NOT NULL,
 actor_id uuid NOT NULL,
 request_id uuid NOT NULL,
 authority_until ref_data.instant NOT NULL,
 PRIMARY KEY(tenant_id,workspace_id,actor_id,request_id),
 FOREIGN KEY(tenant_id,workspace_id,actor_id,request_id) REFERENCES automation.commands(tenant_id,workspace_id,actor_id,request_id)
);

CREATE TABLE automation.vol_surface_sweep_scan_results(
 run_id uuid PRIMARY KEY REFERENCES automation.runs(id),
 profile_id uuid NOT NULL,
 catalog_id uuid NOT NULL,
 close_id uuid,
 items integer NOT NULL CHECK(items BETWEEN 0 AND 8),
 dispatched integer NOT NULL CHECK(dispatched BETWEEN 0 AND items),
 backpressure boolean NOT NULL,
 more boolean NOT NULL,
 recorded_at ref_data.instant NOT NULL,
 FOREIGN KEY(profile_id,catalog_id) REFERENCES automation.vol_surface_sweep_enrollments(profile_id,catalog_id),
 FOREIGN KEY(catalog_id,close_id) REFERENCES market_data.market_closes(catalog_id,id),
 CHECK(close_id IS NOT NULL OR(items=0 AND NOT backpressure))
);

CREATE TABLE automation.vol_surface_sweep_dispatches(
 run_id uuid NOT NULL REFERENCES automation.vol_surface_sweep_scan_results(run_id),
 profile_id uuid NOT NULL,
 catalog_id uuid NOT NULL,
 close_id uuid NOT NULL,
 definition_id uuid NOT NULL,
 definition_version integer NOT NULL,
 state text NOT NULL CHECK(state IN('queued','existing_job','deferred','refused')),
 reason text CHECK(length(reason) BETWEEN 1 AND 128),
 risk_job_id uuid REFERENCES risk.jobs(id),
 PRIMARY KEY(run_id,definition_id,definition_version),
 FOREIGN KEY(profile_id,catalog_id) REFERENCES automation.vol_surface_sweep_enrollments(profile_id,catalog_id),
 FOREIGN KEY(catalog_id,close_id) REFERENCES market_data.market_closes(catalog_id,id),
 FOREIGN KEY(catalog_id,definition_id,definition_version) REFERENCES market_data.vol_surface_definition_versions(catalog_id,definition_id,version),
 CHECK((state IN('queued','existing_job'))=(risk_job_id IS NOT NULL)),
 CHECK((state IN('deferred','refused'))=(reason IS NOT NULL))
);

-- Dispatched risk job links per run and target. Keyed by (run_id, definition_id, definition_version)
-- with UNIQUE(profile_id, risk_job_id) so retries after failed/cancelled child fits and concurrent
-- workspace enrollments sharing one deduplicated vol_surface_fit_v1 job never collide.
CREATE TABLE automation.vol_surface_sweep_children(
 run_id uuid NOT NULL,
 definition_id uuid NOT NULL,
 definition_version integer NOT NULL,
 profile_id uuid NOT NULL,
 job_id uuid NOT NULL REFERENCES automation.jobs(id),
 catalog_id uuid NOT NULL,
 close_id uuid NOT NULL,
 risk_job_id uuid NOT NULL REFERENCES risk.jobs(id),
 PRIMARY KEY(run_id,definition_id,definition_version),
 UNIQUE(profile_id,risk_job_id),
 FOREIGN KEY(run_id,definition_id,definition_version) REFERENCES automation.vol_surface_sweep_dispatches(run_id,definition_id,definition_version),
 FOREIGN KEY(profile_id,catalog_id) REFERENCES automation.vol_surface_sweep_enrollments(profile_id,catalog_id),
 FOREIGN KEY(catalog_id,close_id) REFERENCES market_data.market_closes(catalog_id,id)
);
CREATE INDEX vol_surface_sweep_children_risk_job_idx ON automation.vol_surface_sweep_children(risk_job_id);

DO $rls$ DECLARE t text; BEGIN
 FOREACH t IN ARRAY ARRAY[
  'vol_surface_sweep_profiles','vol_surface_sweep_enrollments','vol_surface_sweep_targets',
  'vol_surface_sweep_progress','vol_surface_sweep_admissions','vol_surface_sweep_commands',
  'vol_surface_sweep_scan_results','vol_surface_sweep_dispatches','vol_surface_sweep_children'
 ] LOOP
  EXECUTE format('ALTER TABLE automation.%I OWNER TO openetrm_security_owner', t);
  EXECUTE format('REVOKE ALL ON TABLE automation.%I FROM PUBLIC,openetrm_runtime,openetrm_risk_worker,openetrm_scheduler', t);
  EXECUTE format('ALTER TABLE automation.%I ENABLE ROW LEVEL SECURITY', t);
  EXECUTE format('ALTER TABLE automation.%I FORCE ROW LEVEL SECURITY', t);
  EXECUTE format('CREATE POLICY owner_access ON automation.%I TO openetrm_security_owner USING(true) WITH CHECK(true)', t);
  IF t<>'vol_surface_sweep_progress' THEN
   EXECUTE format('CREATE TRIGGER immutable_record BEFORE UPDATE OR DELETE ON automation.%I FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt()', t);
  END IF;
 END LOOP;
END$rls$;

ALTER TABLE automation.jobs ADD COLUMN vol_surface_sweep_profile_id uuid;
ALTER TABLE automation.jobs ADD FOREIGN KEY(vol_surface_sweep_profile_id,tenant_id,workspace_id)
 REFERENCES automation.vol_surface_sweep_profiles(id,tenant_id,workspace_id);
ALTER TABLE automation.jobs DROP CONSTRAINT jobs_operation_check;
ALTER TABLE automation.jobs DROP CONSTRAINT jobs_check;
ALTER TABLE automation.jobs ADD CONSTRAINT jobs_operation_check
 CHECK(operation IN('worker_check','swarm_job','generated_pilot_close_v1','close_book_risk_v1','lifecycle_action_v1','vol_surface_close_sweep_v1'));
ALTER TABLE automation.jobs ADD CONSTRAINT jobs_check CHECK(
 (vol_surface_sweep_profile_id IS NULL AND (
  ((lifecycle_profile_id IS NULL) AND (
   ((operation = 'worker_check'::text) AND (profile_id IS NULL) AND (profile_version IS NULL) AND (pilot_profile_id IS NULL) AND (pilot_profile_version IS NULL) AND (close_risk_profile_id IS NULL))
   OR ((operation = 'swarm_job'::text) AND (profile_id IS NOT NULL) AND (profile_version IS NOT NULL) AND (pilot_profile_id IS NULL) AND (pilot_profile_version IS NULL) AND (close_risk_profile_id IS NULL))
   OR ((operation = 'generated_pilot_close_v1'::text) AND (profile_id IS NULL) AND (profile_version IS NULL) AND (pilot_profile_id IS NOT NULL) AND (pilot_profile_version IS NOT NULL) AND (close_risk_profile_id IS NULL) AND ((interval_seconds IS NULL) OR (interval_seconds = 86400)))
   OR ((operation = 'close_book_risk_v1'::text) AND (profile_id IS NULL) AND (profile_version IS NULL) AND (pilot_profile_id IS NULL) AND (pilot_profile_version IS NULL) AND (close_risk_profile_id IS NOT NULL) AND (interval_seconds IS NULL))))
  OR ((operation = 'lifecycle_action_v1'::text) AND (lifecycle_profile_id IS NOT NULL) AND (profile_id IS NULL) AND (profile_version IS NULL) AND (pilot_profile_id IS NULL) AND (pilot_profile_version IS NULL) AND (close_risk_profile_id IS NULL) AND (timeout_seconds <= 30))))
 OR (operation = 'vol_surface_close_sweep_v1'::text AND vol_surface_sweep_profile_id IS NOT NULL
  AND lifecycle_profile_id IS NULL AND profile_id IS NULL AND profile_version IS NULL
  AND pilot_profile_id IS NULL AND pilot_profile_version IS NULL AND close_risk_profile_id IS NULL
  AND interval_seconds BETWEEN 60 AND 3600 AND timeout_seconds <= 30));

-- 3. Minimal scoped authority & close cursor helpers.
CREATE FUNCTION automation.vol_surface_sweep_permissions() RETURNS text[]
 LANGUAGE sql IMMUTABLE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT ARRAY['RunJobs','ReadMarketData','ReadTrades','PublishMarketData']::text[];
$$;

CREATE FUNCTION automation.vol_surface_sweep_authorized(j automation.jobs, service uuid, checked_at timestamptz) RETURNS boolean
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE p automation.vol_surface_sweep_profiles; required_permission text;
BEGIN
 IF j.operation IS DISTINCT FROM 'vol_surface_close_sweep_v1' OR j.delegation_id IS NOT NULL THEN RETURN false; END IF;
 IF NOT EXISTS(SELECT 1 FROM security.principals pr WHERE pr.id=j.owner_id AND pr.enabled AND pr.kind<>'agent') THEN RETURN false; END IF;
 IF service IS NOT NULL AND NOT EXISTS(SELECT 1 FROM security.principals pr WHERE pr.id=service AND pr.enabled AND pr.kind='service') THEN RETURN false; END IF;
 IF NOT automation.authorized_pre_pilot(j) THEN RETURN false; END IF;
 SELECT * INTO p FROM automation.vol_surface_sweep_profiles WHERE(id,tenant_id,workspace_id)=(j.vol_surface_sweep_profile_id,j.tenant_id,j.workspace_id);
 IF p.id IS NULL
  OR NOT EXISTS(SELECT 1 FROM security.market_catalog_scopes s WHERE(s.catalog_id,s.tenant_id,s.workspace_id)=(p.catalog_id,j.tenant_id,j.workspace_id))
  OR NOT EXISTS(SELECT 1 FROM automation.vol_surface_sweep_targets t WHERE t.profile_id=p.id)
  OR EXISTS(SELECT 1 FROM automation.vol_surface_sweep_targets t
   JOIN market_data.vol_surface_definition_versions v ON(v.catalog_id,v.definition_id,v.version)=(t.catalog_id,t.definition_id,t.definition_version)
   WHERE t.profile_id=p.id AND(v.state<>'published' OR NOT EXISTS(
    SELECT 1 FROM security.reference_catalog_scopes rs WHERE(rs.catalog_id,rs.tenant_id,rs.workspace_id)=(v.reference_catalog_id,j.tenant_id,j.workspace_id))))
 THEN RETURN false; END IF;
 FOREACH required_permission IN ARRAY automation.vol_surface_sweep_permissions() LOOP
  IF NOT security.principal_has_permission(j.owner_id,j.tenant_id,j.workspace_id,required_permission,checked_at)
   OR(service IS NOT NULL AND NOT security.principal_has_permission(service,j.tenant_id,j.workspace_id,required_permission,checked_at))
  THEN RETURN false; END IF;
 END LOOP;
 RETURN true;
END$$;

CREATE FUNCTION automation.vol_surface_sweep_until(j automation.jobs, service uuid, checked_at timestamptz) RETURNS timestamptz
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE until_at timestamptz=j.expires_at; permission text;
BEGIN
 IF NOT automation.vol_surface_sweep_authorized(j,service,checked_at) THEN RETURN '-infinity'; END IF;
 FOREACH permission IN ARRAY automation.vol_surface_sweep_permissions() LOOP
  until_at=least(until_at,security.grant_until(j.owner_id,j.tenant_id,j.workspace_id,permission,checked_at));
  IF service IS NOT NULL THEN until_at=least(until_at,security.grant_until(service,j.tenant_id,j.workspace_id,permission,checked_at)); END IF;
 END LOOP;
 RETURN until_at;
END$$;

CREATE FUNCTION automation.vol_surface_sweep_context_until(token uuid, permission text) RETURNS timestamptz
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE q security.request_contexts; j automation.jobs; r automation.runs; w automation.workers;
 b automation.pilot_run_contexts; a automation.vol_surface_sweep_admissions; checked_at timestamptz=clock_timestamp();
BEGIN
 SELECT * INTO q FROM security.request_contexts WHERE id=token AND runtime_login=session_user AND backend_pid=pg_backend_pid() AND transaction_id=pg_current_xact_id_if_assigned();
 SELECT * INTO b FROM automation.pilot_run_contexts WHERE context_id=q.id;
 SELECT * INTO a FROM automation.vol_surface_sweep_admissions WHERE context_id=q.id;
 SELECT * INTO r FROM automation.runs WHERE id=b.run_id;
 SELECT * INTO j FROM automation.jobs WHERE id=r.job_id;
 SELECT * INTO w FROM automation.workers WHERE login=b.worker_login;
 IF permission IS NULL OR q.id IS NULL OR a.context_id IS NULL OR j.operation IS DISTINCT FROM 'vol_surface_close_sweep_v1'
  OR NOT(permission=ANY(automation.vol_surface_sweep_permissions()))
  OR(q.actor_id,q.tenant_id,q.workspace_id) IS DISTINCT FROM(w.principal_id,w.tenant_id,w.workspace_id)
  OR(b.fence,b.worker_id,b.worker_login) IS DISTINCT FROM(r.fence,r.worker_id,r.worker_login)
  OR a.security_generation IS DISTINCT FROM(SELECT generation FROM security.epoch)
  OR r.state<>'running' OR j.state NOT IN('active','paused') OR NOT automation.pilot_service_eligible(j,w)
  OR NOT EXISTS(SELECT 1 FROM automation.pilot_runtime_logins l WHERE(l.worker_login,l.runtime_login)=(w.login,session_user))
 THEN RETURN '-infinity'; END IF;
 RETURN least(q.expires_at,a.authority_until,r.lease_until,r.deadline_at,j.expires_at,automation.vol_surface_sweep_until(j,w.principal_id,checked_at));
END$$;

CREATE FUNCTION automation.vol_surface_sweep_source(profile uuid) RETURNS jsonb
 LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT jsonb_build_object(
  'session',p.session_code,
  'from',p.from_day,
  'to',p.to_day,
  'targets',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',t.definition_id,'version',t.definition_version)
   ORDER BY t.definition_id::text,t.definition_version),'[]'::jsonb) FROM automation.vol_surface_sweep_targets t WHERE t.profile_id=p.id),
  'sensitivities',jsonb_build_object(
   'policy',p.sensitivity_policy,
   'bump',jsonb_build_object(
    'ticks',p.ticks,
    'priceSteps',p.price_steps,
    'absoluteTolerance',trim_scale(p.absolute_tolerance)::text,
    'deltaRelativeTolerance',trim_scale(p.delta_relative_tolerance)::text,
    'gammaRelativeTolerance',trim_scale(p.gamma_relative_tolerance)::text)),
  'discoveryPolicy',p.discovery_policy,
  'knowledgePolicy',p.knowledge_policy,
  'pageLimit',p.page_limit,
  'dispatchLimit',p.dispatch_limit)
 FROM automation.vol_surface_sweep_profiles p WHERE p.id=profile
$$;

-- Active sweep run admission context for the current transaction (NULL outside a sweep run).
CREATE FUNCTION automation.vol_surface_sweep_context() RETURNS automation.vol_surface_sweep_admissions
 LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT a.* FROM security.request_contexts q
 JOIN automation.vol_surface_sweep_admissions a ON a.context_id=q.id
 WHERE q.runtime_login=session_user AND q.backend_pid=pg_backend_pid()
  AND q.transaction_id=pg_current_xact_id_if_assigned();
$$;

-- The close a sweep page works on: the close in progress while it is still in force, else the oldest
-- close in force for the configured session and business-day window after the last close fully swept.
-- Evaluates current committed in-force visibility without being blinded by a bound single-day market context.
-- Unconfigured sessions never match; replacement closes carry a higher publication_order and match again.
CREATE FUNCTION automation.vol_surface_sweep_close(profile uuid) RETURNS market_data.market_closes
 LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT c.* FROM automation.vol_surface_sweep_progress g
 JOIN automation.vol_surface_sweep_profiles p ON p.id=g.profile_id
 JOIN market_data.market_closes c ON c.catalog_id=p.catalog_id
 WHERE g.profile_id=profile
  AND c.session_code=p.session_code AND c.business_date>=p.from_day AND c.business_date<p.to_day
  AND(c.id=g.close_id OR c.publication_order>g.swept_order)
  AND c.id=(SELECT s.id FROM market_data.market_closes s
   WHERE(s.catalog_id,s.session_code,s.business_date)=(c.catalog_id,c.session_code,c.business_date)
   ORDER BY s.publication_order DESC LIMIT 1)
  AND security.market_fact_visible(c.catalog_id,c.definition_revision_id,NULL)
  AND security.reference_version_visible(c.reference_catalog_id,c.reference_revision_id)
 ORDER BY c.id=g.close_id DESC,c.publication_order LIMIT 1
$$;

CREATE FUNCTION automation.vol_surface_sweep_scan_outcome(result automation.vol_surface_sweep_scan_results) RETURNS jsonb
 LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT jsonb_build_object(
  'runId',result.run_id,
  'closeId',result.close_id,
  'items',result.items,
  'dispatched',result.dispatched,
  'backpressure',result.backpressure,
  'more',result.more,
  'dispatches',(SELECT coalesce(jsonb_agg(jsonb_build_object(
    'definitionId',d.definition_id,
    'definitionVersion',d.definition_version,
    'code',def.code,
    'name',v.name,
    'product',v.product_code,
    'model',v.model_id,
    'state',d.state,
    'reason',d.reason,
    'riskJobId',d.risk_job_id,
    'riskJobState',rj.state,
    'riskJobError',rj.error_code,
    'surfaceRevisionId',(rj.result->>'revision')
   ) ORDER BY d.definition_id::text,d.definition_version),'[]'::jsonb)
   FROM automation.vol_surface_sweep_dispatches d
   JOIN market_data.vol_surface_definition_versions v ON(v.catalog_id,v.definition_id,v.version)=(d.catalog_id,d.definition_id,d.definition_version)
   JOIN market_data.vol_surface_definitions def ON(def.catalog_id,def.id)=(d.catalog_id,d.definition_id)
   LEFT JOIN risk.jobs rj ON rj.id=d.risk_job_id
   WHERE d.run_id=result.run_id AND security.vol_surface_definition_visible(d.catalog_id,d.definition_id,d.definition_version)))
$$;

CREATE FUNCTION automation.lock_vol_surface_sweep_owner() RETURNS void
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE token uuid; owner uuid; job uuid; until_at timestamptz;
BEGIN
 SELECT q.id,j.owner_id,j.id INTO token,owner,job
 FROM security.request_contexts q
 JOIN automation.pilot_run_contexts b ON b.context_id=q.id
 JOIN automation.runs r ON r.id=b.run_id
 JOIN automation.jobs j ON j.id=r.job_id
 WHERE q.runtime_login=session_user AND q.backend_pid=pg_backend_pid() AND q.transaction_id=pg_current_xact_id_if_assigned()
  AND j.operation='vol_surface_close_sweep_v1';
 IF token IS NULL THEN RAISE EXCEPTION 'job_fence' USING ERRCODE='42501'; END IF;
 until_at=automation.vol_surface_sweep_context_until(token,'RunJobs');
 IF until_at<=clock_timestamp() THEN RAISE EXCEPTION 'job_fence' USING ERRCODE='42501'; END IF;
 PERFORM 1 FROM security.epoch WHERE id=true FOR SHARE;
 PERFORM 1 FROM security.principals WHERE id=owner FOR UPDATE;
 PERFORM 1 FROM automation.jobs WHERE id=job FOR UPDATE;
 IF until_at<=clock_timestamp() OR automation.vol_surface_sweep_context_until(token,'RunJobs')<=clock_timestamp()
 THEN RAISE EXCEPTION 'job_fence' USING ERRCODE='42501'; END IF;
END$$;

CREATE FUNCTION automation.lock_vol_surface_sweep_run() RETURNS automation.runs
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE token uuid; until_at timestamptz; r automation.runs;
BEGIN
 SELECT q.id INTO token FROM security.request_contexts q
 WHERE q.runtime_login=session_user AND q.backend_pid=pg_backend_pid() AND q.transaction_id=pg_current_xact_id_if_assigned();
 until_at=automation.vol_surface_sweep_context_until(token,'RunJobs');
 IF until_at<=clock_timestamp() THEN RAISE EXCEPTION 'job_fence' USING ERRCODE='42501'; END IF;
 PERFORM 1 FROM security.epoch WHERE id=true FOR SHARE;
 SELECT runs.* INTO r FROM automation.runs runs JOIN automation.pilot_run_contexts b ON b.run_id=runs.id WHERE b.context_id=token FOR UPDATE OF runs;
 IF r.id IS NULL OR until_at<=clock_timestamp() OR automation.vol_surface_sweep_context_until(token,'RunJobs')<=clock_timestamp()
 THEN RAISE EXCEPTION 'job_fence' USING ERRCODE='42501'; END IF;
 RETURN r;
END$$;

-- 4. Wrap existing automation, security & risk dispatch functions cleanly.
CREATE OR REPLACE FUNCTION automation.authorized(j automation.jobs) RETURNS boolean
 LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT CASE WHEN j.operation='vol_surface_close_sweep_v1'
  THEN automation.vol_surface_sweep_authorized(j,NULL,clock_timestamp())
  ELSE automation.authorized_pre_vol_surface_sweeps(j) END;
$$;

CREATE OR REPLACE FUNCTION automation.pilot_authorized(j automation.jobs, service uuid) RETURNS boolean
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 IF j.operation='vol_surface_close_sweep_v1' THEN RETURN automation.vol_surface_sweep_authorized(j,service,clock_timestamp()); END IF;
 RETURN automation.pilot_authorized_pre_vol_surface_sweeps(j,service);
END$$;

CREATE OR REPLACE FUNCTION automation.pilot_service_eligible(j automation.jobs, w automation.workers) RETURNS boolean
 LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT CASE WHEN j.operation='vol_surface_close_sweep_v1' THEN
   w.kind='scheduler' AND(j.tenant_id,j.workspace_id)=(w.tenant_id,w.workspace_id)
   AND automation.vol_surface_sweep_authorized(j,w.principal_id,clock_timestamp())
   AND EXISTS(SELECT 1 FROM automation.pilot_runtime_logins l JOIN automation.vol_surface_sweep_profiles p
    ON p.id=j.vol_surface_sweep_profile_id WHERE l.worker_login=w.login AND l.catalog_id=p.catalog_id)
  ELSE automation.pilot_service_eligible_pre_vol_surface_sweeps(j,w) END;
$$;

CREATE OR REPLACE FUNCTION security.has_permission(permission text) RETURNS boolean
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE token uuid;
BEGIN
 SELECT q.id INTO token FROM security.request_contexts q
 JOIN automation.pilot_run_contexts b ON b.context_id=q.id
 JOIN automation.runs r ON r.id=b.run_id
 JOIN automation.jobs j ON j.id=r.job_id
 WHERE q.runtime_login=session_user AND q.backend_pid=pg_backend_pid() AND q.transaction_id=pg_current_xact_id_if_assigned()
  AND j.operation='vol_surface_close_sweep_v1';
 IF FOUND THEN RETURN automation.vol_surface_sweep_context_until(token,permission)>clock_timestamp(); END IF;
 RETURN security.has_permission_pre_vol_surface_sweeps(permission);
END$$;

CREATE OR REPLACE FUNCTION security.authority_until(permission text) RETURNS timestamptz
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE token uuid;
BEGIN
 SELECT q.id INTO token FROM security.request_contexts q
 JOIN automation.pilot_run_contexts b ON b.context_id=q.id
 JOIN automation.runs r ON r.id=b.run_id
 JOIN automation.jobs j ON j.id=r.job_id
 WHERE q.runtime_login=session_user AND q.backend_pid=pg_backend_pid() AND q.transaction_id=pg_current_xact_id_if_assigned()
  AND j.operation='vol_surface_close_sweep_v1';
 IF FOUND THEN RETURN automation.vol_surface_sweep_context_until(token,permission); END IF;
 RETURN security.authority_until_pre_vol_surface_sweeps(permission);
END$$;

CREATE OR REPLACE FUNCTION automation.edit_reason(j automation.jobs) RETURNS text
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 IF j.operation='vol_surface_close_sweep_v1' THEN
  RETURN 'Volatility surface close sweeps are updated through their sweep enrollment.';
 END IF;
 RETURN automation.edit_reason_pre_vol_surface_sweeps(j);
END$$;

-- Queued child vol_surface_fit_v1 jobs dispatched by a sweep stay bound to live human enrollment owner authority
-- (and non-cancelled sweep state) so revoking the human owner or cancelling the sweep stops queued fits before publication.
CREATE OR REPLACE FUNCTION risk.authorized(job risk.jobs) RETURNS boolean
 LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT risk.authorized_pre_vol_surface_sweeps(job)
  AND (NOT EXISTS(SELECT 1 FROM automation.vol_surface_sweep_children ch WHERE ch.risk_job_id=job.id)
       OR EXISTS(
        SELECT 1 FROM automation.vol_surface_sweep_children ch
        JOIN automation.jobs pj ON pj.id=ch.job_id
        WHERE ch.risk_job_id=job.id
         AND pj.state<>'cancelled'
         AND automation.vol_surface_sweep_authorized(pj,job.actor_id,clock_timestamp())
       ));
$$;

CREATE OR REPLACE FUNCTION automation.finish_run(run_id uuid, expected_fence bigint, worker_id uuid, succeeded boolean, error_code text, next_due_at timestamptz) RETURNS void
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE w automation.workers; j automation.jobs; r automation.runs; was_paused boolean=false;
BEGIN
 SELECT jobs.* INTO j FROM automation.jobs jobs JOIN automation.runs runs ON runs.job_id=jobs.id WHERE runs.id=finish_run.run_id;
 IF j.operation='vol_surface_close_sweep_v1' THEN
  IF succeeded THEN RAISE EXCEPTION 'vol_surface_sweep_result_required' USING ERRCODE='42501'; END IF;
  was_paused = (j.state='paused');
 END IF;
 PERFORM automation.finish_run_pre_vol_surface_sweeps(run_id,expected_fence,worker_id,succeeded,error_code,next_due_at);
 SELECT jobs.* INTO j FROM automation.jobs jobs JOIN automation.runs runs ON runs.job_id=jobs.id WHERE runs.id=finish_run.run_id;
 IF j.operation='vol_surface_close_sweep_v1' THEN
  w=automation.worker();
  SELECT * INTO r FROM automation.runs WHERE id=finish_run.run_id;
  IF r.id IS NULL OR r.worker_login<>session_user OR r.worker_id IS DISTINCT FROM finish_run.worker_id OR r.fence IS DISTINCT FROM expected_fence
   OR r.lease_until<=clock_timestamp() OR r.deadline_at<=clock_timestamp() OR j.expires_at<=clock_timestamp()
   OR NOT automation.pilot_service_eligible(j,w) OR NOT automation.pilot_authorized(j,w.principal_id)
  THEN RAISE EXCEPTION 'job_fence' USING ERRCODE='42501'; END IF;
  IF was_paused AND NOT succeeded AND error_code='job_paused' THEN
   UPDATE automation.jobs SET state='paused' WHERE id=j.id;
  END IF;
 END IF;
END$$;

CREATE OR REPLACE FUNCTION automation.admit_occurrence_inputs() RETURNS void
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE r automation.runs; j automation.jobs; p automation.vol_surface_sweep_profiles;
 day date; source security.operation_read_coordinates;
BEGIN
 SELECT jobs.* INTO j FROM security.request_contexts q
 JOIN automation.pilot_run_contexts b ON b.context_id=q.id
 JOIN automation.runs runs ON runs.id=b.run_id
 JOIN automation.jobs jobs ON jobs.id=runs.job_id
 WHERE q.runtime_login=session_user AND q.backend_pid=pg_backend_pid() AND q.transaction_id=pg_current_xact_id_if_assigned();
 IF j.operation IS DISTINCT FROM 'vol_surface_close_sweep_v1' THEN
  PERFORM automation.admit_occurrence_inputs_pre_vol_surface_sweeps();
  RETURN;
 END IF;
 r=automation.lock_vol_surface_sweep_run();
 SELECT * INTO STRICT p FROM automation.vol_surface_sweep_profiles WHERE id=j.vol_surface_sweep_profile_id;
 day=coalesce((automation.vol_surface_sweep_close(p.id)).business_date,(r.due_at AT TIME ZONE 'UTC')::date);
 IF r.input_catalog_id IS NULL THEN
  PERFORM security.resolve_operation_context(p.catalog_id,day,NULL);
  SELECT s.* INTO STRICT source FROM security.operation_read_inputs s WHERE(s.catalog_id,s.effective_on)=(p.catalog_id,day);
  UPDATE automation.runs SET input_catalog_id=p.catalog_id,input_business_on=day,input_known_at=source.known_at,
   input_system_id=source.system_id,input_timeline=source.timeline,input_policy=p.knowledge_policy WHERE id=r.id;
 ELSIF(r.input_catalog_id,r.input_policy) IS DISTINCT FROM(p.catalog_id,p.knowledge_policy)
 THEN RAISE EXCEPTION 'occurrence_inputs_conflict' USING ERRCODE='P0001'; END IF;
 PERFORM automation.lock_vol_surface_sweep_run();
END$$;

-- 5. Scheduler claim, context issuance & reconciliation RPCs.
CREATE FUNCTION automation.claim_vol_surface_sweep_next(worker_id uuid, lease_seconds integer) RETURNS jsonb
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE w automation.workers; j automation.jobs; r automation.runs; n timestamptz;
BEGIN
 w=automation.worker(); n=clock_timestamp();
 IF worker_id IS NULL OR worker_id='00000000-0000-0000-0000-000000000000'::uuid OR lease_seconds IS NULL OR lease_seconds NOT BETWEEN 5 AND 120
 THEN RAISE EXCEPTION 'job_input'; END IF;
 IF w.kind<>'scheduler' THEN RETURN NULL; END IF;
 FOR j IN SELECT * FROM automation.jobs task WHERE(task.tenant_id,task.workspace_id)=(w.tenant_id,w.workspace_id)
  AND task.operation='vol_surface_close_sweep_v1' AND task.state='active' AND task.next_due_at<=n
  ORDER BY task.last_reconciled_at,task.next_due_at,task.id FOR UPDATE SKIP LOCKED LIMIT 32 LOOP
  n=clock_timestamp();
  IF NOT automation.pilot_service_eligible(j,w) THEN CONTINUE; END IF;
  IF j.expires_at<=n THEN
   UPDATE automation.runs SET state='failed',fence=fence+1,finished_at=n,error_code='job_expired' WHERE job_id=j.id AND state='running';
   UPDATE automation.jobs SET state='expired',version=version+1 WHERE id=j.id; CONTINUE;
  END IF;
  UPDATE automation.jobs SET last_reconciled_at=n WHERE id=j.id;
  SELECT * INTO r FROM automation.runs WHERE job_id=j.id AND due_at=j.next_due_at FOR UPDATE;
  n=clock_timestamp(); w=automation.worker();
  IF NOT automation.pilot_service_eligible(j,w) OR j.expires_at<=n THEN CONTINUE; END IF;
  IF r.id IS NOT NULL THEN
   IF r.state<>'running' OR r.lease_until>n THEN CONTINUE; END IF;
   IF r.attempt>=j.maximum_attempts OR r.deadline_at<=n THEN
    UPDATE automation.runs SET state='failed',finished_at=n,error_code='lease_expired',fence=fence+1 WHERE id=r.id;
    UPDATE automation.jobs SET state='blocked',version=version+1 WHERE id=j.id; CONTINUE;
   END IF;
   UPDATE automation.runs SET fence=fence+1,attempt=attempt+1,worker_id=claim_vol_surface_sweep_next.worker_id,worker_login=session_user,
    lease_until=least(n+make_interval(secs=>lease_seconds),deadline_at,j.expires_at) WHERE id=r.id RETURNING * INTO r;
  ELSE
   INSERT INTO automation.runs(id,job_id,tenant_id,workspace_id,due_at,job_version,state,fence,attempt,worker_id,worker_login,lease_until,started_at,deadline_at)
    VALUES(gen_random_uuid(),j.id,j.tenant_id,j.workspace_id,j.next_due_at,j.version,'running',1,1,worker_id,session_user,
     least(n+make_interval(secs=>lease_seconds),n+make_interval(secs=>j.timeout_seconds),j.expires_at),n,least(n+make_interval(secs=>j.timeout_seconds),j.expires_at))
    RETURNING * INTO r;
  END IF;
  INSERT INTO automation.audit(job_id,run_id,actor_id,action,recorded_at,fence) VALUES(j.id,r.id,w.principal_id,'claimed',n,r.fence);
  RETURN jsonb_build_object('id',r.id,'jobId',j.id,'operation',j.operation,'fence',r.fence,'workerId',r.worker_id,
   'leaseUntil',r.lease_until,'deadlineAt',r.deadline_at,'dueAt',r.due_at,'intervalSeconds',j.interval_seconds,'profile',NULL);
 END LOOP;
 RETURN NULL;
END$$;

CREATE FUNCTION automation.issue_vol_surface_sweep_context(run uuid, expected_fence bigint, worker uuid) RETURNS uuid
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE checked_at timestamptz=clock_timestamp(); generation bigint; until_at timestamptz;
 j automation.jobs; r automation.runs; w automation.workers; token uuid;
BEGIN
 SELECT e.generation INTO generation FROM security.epoch e;
 SELECT * INTO w FROM automation.workers WHERE login=session_user;
 SELECT * INTO r FROM automation.runs WHERE id=run;
 SELECT * INTO j FROM automation.jobs WHERE id=r.job_id;
 IF w.login IS NULL OR w.kind<>'scheduler' OR j.operation IS DISTINCT FROM 'vol_surface_close_sweep_v1'
  OR(r.worker_login,r.worker_id,r.fence) IS DISTINCT FROM(session_user,worker,expected_fence)
  OR r.state<>'running' OR j.state NOT IN('active','paused') OR(w.tenant_id,w.workspace_id) IS DISTINCT FROM(j.tenant_id,j.workspace_id)
 THEN RAISE EXCEPTION 'job_fence' USING ERRCODE='42501'; END IF;
 until_at=least(r.lease_until,r.deadline_at,j.expires_at,automation.vol_surface_sweep_until(j,w.principal_id,checked_at));
 IF until_at<=clock_timestamp() THEN RAISE EXCEPTION 'vol_surface_sweep_authority' USING ERRCODE='42501'; END IF;
 token=automation.issue_pilot_context(run,expected_fence,worker);
 IF generation IS DISTINCT FROM(SELECT e.generation FROM security.epoch e) OR until_at<=clock_timestamp()
 THEN RAISE EXCEPTION 'vol_surface_sweep_authority' USING ERRCODE='42501'; END IF;
 UPDATE security.request_contexts SET expires_at=least(expires_at,until_at) WHERE id=token;
 INSERT INTO automation.vol_surface_sweep_admissions VALUES(token,generation,until_at,checked_at);
 RETURN token;
END$$;

CREATE FUNCTION automation.vol_surface_sweep_completed(run uuid, expected_fence bigint, worker uuid) RETURNS boolean
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE w automation.workers;
BEGIN
 w=automation.worker();
 IF w.kind<>'scheduler' THEN RETURN false; END IF;
 RETURN EXISTS(SELECT 1 FROM automation.runs r JOIN automation.jobs j ON j.id=r.job_id
  JOIN automation.vol_surface_sweep_scan_results s ON s.run_id=r.id
  WHERE(r.id,r.fence,r.worker_id,r.worker_login,r.tenant_id,r.workspace_id)=(run,expected_fence,worker,session_user,w.tenant_id,w.workspace_id)
   AND r.state='succeeded' AND j.operation='vol_surface_close_sweep_v1');
END$$;

-- 6. Runtime execution RPCs: capture source page & publish sealed scan + dispatch receipts.
CREATE FUNCTION automation.capture_vol_surface_sweep_source() RETURNS jsonb
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE r automation.runs; j automation.jobs; p automation.vol_surface_sweep_profiles;
 e automation.vol_surface_sweep_enrollments; g automation.vol_surface_sweep_progress;
 anchor market_data.market_closes; after_def uuid; after_ver integer;
 rows jsonb; count_found integer; has_more boolean=false;
BEGIN
 PERFORM automation.lock_vol_surface_sweep_owner();
 r=automation.lock_vol_surface_sweep_run();
 SELECT * INTO j FROM automation.jobs WHERE id=r.job_id FOR UPDATE;
 SELECT * INTO p FROM automation.vol_surface_sweep_profiles WHERE id=j.vol_surface_sweep_profile_id;
 SELECT * INTO e FROM automation.vol_surface_sweep_enrollments WHERE profile_id=p.id;
 IF j.operation IS DISTINCT FROM 'vol_surface_close_sweep_v1'
  OR e.profile_id IS NULL OR e.revision IS DISTINCT FROM(SELECT max(revision) FROM automation.vol_surface_sweep_enrollments prior WHERE prior.id=e.id)
 THEN RAISE EXCEPTION 'vol_surface_sweep_scope' USING ERRCODE='42501'; END IF;
 IF j.state='paused' THEN RAISE EXCEPTION 'job_paused' USING ERRCODE='P0001'; END IF;
 IF j.state<>'active' THEN RAISE EXCEPTION 'vol_surface_sweep_scope' USING ERRCODE='42501'; END IF;
 SELECT * INTO g FROM automation.vol_surface_sweep_progress WHERE profile_id=p.id FOR UPDATE;
 anchor=automation.vol_surface_sweep_close(p.id);
 IF anchor.id IS NULL THEN
  RETURN jsonb_build_object(
   'enrollmentId',e.id,'enrollmentRevision',e.revision,'profileId',p.id,'catalogId',p.catalog_id,
   'source',automation.vol_surface_sweep_source(p.id),
   'close',NULL,'changedAnchor',false,'targets','[]'::jsonb,'hasMoreTargets',false);
 END IF;
 IF anchor.business_date IS DISTINCT FROM r.input_business_on THEN
  RETURN jsonb_build_object(
   'enrollmentId',e.id,'enrollmentRevision',e.revision,'profileId',p.id,'catalogId',p.catalog_id,
   'source',automation.vol_surface_sweep_source(p.id),
   'close',NULL,'changedAnchor',true,'targets','[]'::jsonb,'hasMoreTargets',false);
 END IF;
 IF g.close_id IS NOT DISTINCT FROM anchor.id THEN
  after_def=g.after_definition_id; after_ver=g.after_definition_version;
 END IF;
 WITH page_plus AS (
  SELECT t.definition_id, t.definition_version, def.code, v.name, v.reference_catalog_id, v.reference_revision_id,
   v.product_code, v.model_id, v.solver_policy, v.state,
   (SELECT x.risk_job_id FROM automation.vol_surface_sweep_children x
    JOIN automation.vol_surface_sweep_enrollments owner ON owner.profile_id=x.profile_id
    JOIN risk.jobs rj ON rj.id=x.risk_job_id
    WHERE owner.id=e.id AND x.close_id=anchor.id
     AND(x.definition_id,x.definition_version)=(t.definition_id,t.definition_version)
     AND rj.state IN('queued','running','completed')
    ORDER BY x.profile_id=e.profile_id DESC, rj.created_at DESC, rj.id DESC LIMIT 1) existing_job_id,
   (SELECT count(*)::integer FROM automation.vol_surface_sweep_children x
    JOIN automation.vol_surface_sweep_enrollments owner ON owner.profile_id=x.profile_id
    JOIN risk.jobs rj ON rj.id=x.risk_job_id
    WHERE owner.id=e.id AND x.close_id=anchor.id
     AND(x.definition_id,x.definition_version)=(t.definition_id,t.definition_version)
     AND rj.state IN('failed','cancelled')) prior_failed_attempts
  FROM automation.vol_surface_sweep_targets t
  JOIN market_data.vol_surface_definition_versions v ON(v.catalog_id,v.definition_id,v.version)=(t.catalog_id,t.definition_id,t.definition_version)
  JOIN market_data.vol_surface_definitions def ON(def.catalog_id,def.id)=(t.catalog_id,t.definition_id)
  WHERE t.profile_id=p.id
   AND(after_def IS NULL OR(t.definition_id::text,t.definition_version)>(after_def::text,after_ver))
  ORDER BY t.definition_id::text,t.definition_version
  LIMIT p.page_limit+1
 ),
 numbered AS (
  SELECT *, row_number() OVER(ORDER BY definition_id::text,definition_version) ord FROM page_plus
 )
 SELECT count(*), coalesce(jsonb_agg(jsonb_build_object(
   'definitionId',definition_id,'version',definition_version,'code',code,'name',name,
   'product',jsonb_build_object('referenceCatalogId',reference_catalog_id,'referenceRevisionId',reference_revision_id,'code',product_code),
   'model',model_id,'solverPolicy',solver_policy,'state',state,'existingJobId',existing_job_id,
   'priorFailedAttempts',prior_failed_attempts
  ) ORDER BY definition_id::text,definition_version) FILTER (WHERE ord<=p.page_limit),'[]'::jsonb)
 INTO count_found, rows FROM numbered;
 has_more = count_found > p.page_limit;
 RETURN jsonb_build_object(
  'enrollmentId',e.id,'enrollmentRevision',e.revision,'profileId',p.id,'catalogId',p.catalog_id,
  'source',automation.vol_surface_sweep_source(p.id),
  'close',jsonb_build_object('id',anchor.id,'businessDate',anchor.business_date,'at',anchor.at,
   'definitionRevisionId',anchor.definition_revision_id,'referenceCatalogId',anchor.reference_catalog_id,'referenceRevisionId',anchor.reference_revision_id),
  'changedAnchor',false,'targets',rows,'hasMoreTargets',has_more);
END$$;

CREATE FUNCTION automation.publish_vol_surface_sweep_result(selected_close_id uuid, dispatches jsonb, requested_backpressure boolean, requested_more boolean) RETURNS jsonb
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE r automation.runs; j automation.jobs; p automation.vol_surface_sweep_profiles;
 e automation.vol_surface_sweep_enrollments; g automation.vol_surface_sweep_progress;
 q security.request_contexts; anchor market_data.market_closes; result automation.vol_surface_sweep_scan_results;
 after_def uuid; after_ver integer; expected_targets jsonb; count_found integer; has_more_targets boolean=false;
 idx integer=0; item jsonb; expected_item jsonb; def_id uuid; def_ver integer;
 item_state text; item_reason text; rj_id uuid; rj risk.jobs; rj_sens jsonb; rj_bump jsonb;
 dispatched integer=0; blocked boolean=false; saw_deferred boolean=false; computed_more boolean=false;
 last_def uuid; last_ver integer;
BEGIN
 PERFORM automation.lock_vol_surface_sweep_owner();
 r=automation.lock_vol_surface_sweep_run();
 SELECT * INTO q FROM security.request_contexts WHERE runtime_login=session_user AND backend_pid=pg_backend_pid() AND transaction_id=pg_current_xact_id_if_assigned();
 SELECT * INTO j FROM automation.jobs WHERE id=r.job_id FOR UPDATE;
 SELECT * INTO p FROM automation.vol_surface_sweep_profiles WHERE id=j.vol_surface_sweep_profile_id;
 SELECT * INTO e FROM automation.vol_surface_sweep_enrollments WHERE profile_id=p.id;
 IF j.operation IS DISTINCT FROM 'vol_surface_close_sweep_v1'
  OR e.profile_id IS NULL OR e.revision IS DISTINCT FROM(SELECT max(revision) FROM automation.vol_surface_sweep_enrollments prior WHERE prior.id=e.id)
  OR EXISTS(SELECT 1 FROM automation.vol_surface_sweep_scan_results s WHERE s.run_id=r.id)
  OR jsonb_typeof(dispatches) IS DISTINCT FROM 'array' OR requested_backpressure IS NULL OR requested_more IS NULL
 THEN RAISE EXCEPTION 'vol_surface_sweep_result'; END IF;
 IF j.state='paused' THEN RAISE EXCEPTION 'job_paused' USING ERRCODE='P0001'; END IF;
 IF j.state<>'active' THEN RAISE EXCEPTION 'vol_surface_sweep_result'; END IF;
 SELECT * INTO g FROM automation.vol_surface_sweep_progress WHERE profile_id=p.id FOR UPDATE;
 anchor=automation.vol_surface_sweep_close(p.id);
 result.run_id=r.id; result.profile_id=p.id; result.catalog_id=p.catalog_id; result.recorded_at=clock_timestamp();

 IF selected_close_id IS NULL THEN
  IF jsonb_array_length(dispatches)<>0 OR requested_backpressure THEN RAISE EXCEPTION 'vol_surface_sweep_result'; END IF;
  IF anchor.id IS NULL THEN
   IF requested_more THEN RAISE EXCEPTION 'vol_surface_sweep_result'; END IF;
   computed_more=false;
  ELSE
   -- Changed anchor day or explicit transient race retry page (more=true, no cursor advance).
   IF NOT requested_more THEN RAISE EXCEPTION 'vol_surface_sweep_result'; END IF;
   computed_more=true;
  END IF;
  result.close_id=NULL; result.items=0; result.dispatched=0; result.backpressure=false; result.more=computed_more;
  INSERT INTO automation.vol_surface_sweep_scan_results SELECT (result).*;
  RETURN automation.vol_surface_sweep_scan_outcome(result);
 END IF;

 IF anchor.id IS NULL OR selected_close_id IS DISTINCT FROM anchor.id OR anchor.business_date IS DISTINCT FROM r.input_business_on THEN
  RAISE EXCEPTION 'vol_surface_sweep_result';
 END IF;
 IF g.close_id IS NOT DISTINCT FROM anchor.id THEN
  after_def=g.after_definition_id; after_ver=g.after_definition_version;
 END IF;
 WITH page_plus AS (
  SELECT t.definition_id, t.definition_version FROM automation.vol_surface_sweep_targets t
  WHERE t.profile_id=p.id
   AND(after_def IS NULL OR(t.definition_id::text,t.definition_version)>(after_def::text,after_ver))
  ORDER BY t.definition_id::text,t.definition_version
  LIMIT p.page_limit+1
 ),
 numbered AS (
  SELECT definition_id, definition_version, row_number() OVER(ORDER BY definition_id::text,definition_version) ord FROM page_plus
 )
 SELECT count(*), coalesce(jsonb_agg(jsonb_build_object('definitionId',definition_id,'definitionVersion',definition_version)
  ORDER BY definition_id::text,definition_version) FILTER (WHERE ord<=p.page_limit),'[]'::jsonb)
 INTO count_found, expected_targets FROM numbered;
 has_more_targets = count_found > p.page_limit;

 IF jsonb_array_length(dispatches) IS DISTINCT FROM jsonb_array_length(expected_targets)
  OR requested_more IS DISTINCT FROM has_more_targets
 THEN RAISE EXCEPTION 'vol_surface_sweep_result'; END IF;

 -- Validate every target dispatch before inserting scan & dispatch rows.
 FOR idx IN 0..jsonb_array_length(dispatches)-1 LOOP
  item = dispatches->idx; expected_item = expected_targets->idx;
  IF jsonb_typeof(item) IS DISTINCT FROM 'object'
   OR item-ARRAY['definitionId','definitionVersion','state','reason','riskJobId']<>'{}'::jsonb
   OR NOT(item?&ARRAY['definitionId','definitionVersion','state','reason','riskJobId'])
   OR jsonb_typeof(item->'definitionId') IS DISTINCT FROM 'string'
   OR jsonb_typeof(item->'definitionVersion') IS DISTINCT FROM 'number'
   OR jsonb_typeof(item->'state') IS DISTINCT FROM 'string'
  THEN RAISE EXCEPTION 'vol_surface_sweep_result'; END IF;
  BEGIN
   def_id = (item->>'definitionId')::uuid;
   def_ver = (item->>'definitionVersion')::integer;
   rj_id = (item->>'riskJobId')::uuid;
  EXCEPTION WHEN invalid_text_representation OR numeric_value_out_of_range THEN
   RAISE EXCEPTION 'vol_surface_sweep_result';
  END;
  IF def_id IS DISTINCT FROM (expected_item->>'definitionId')::uuid
   OR def_ver IS DISTINCT FROM (expected_item->>'definitionVersion')::integer
  THEN RAISE EXCEPTION 'vol_surface_sweep_result'; END IF;
  item_state = item->>'state';
  item_reason = item->>'reason';
  IF item_state NOT IN('queued','existing_job','deferred','refused') THEN RAISE EXCEPTION 'vol_surface_sweep_result'; END IF;
  IF item_state IN('queued','existing_job') THEN
   IF rj_id IS NULL OR item_reason IS NOT NULL THEN RAISE EXCEPTION 'vol_surface_sweep_result'; END IF;
   SELECT * INTO rj FROM risk.jobs x WHERE x.id=rj_id;
   IF rj.id IS NULL OR(rj.tenant_id,rj.workspace_id,rj.catalog_id) IS DISTINCT FROM(j.tenant_id,j.workspace_id,p.catalog_id)
    OR rj.actor_id IS DISTINCT FROM q.actor_id OR rj.delegation_id IS NOT NULL
    OR rj.state NOT IN('queued','running','completed')
    OR rj.request->>'convention' IS DISTINCT FROM 'vol_surface_fit_v1'
    OR(rj.request#>>'{surfaceDefinition,id}')::uuid IS DISTINCT FROM def_id
    OR(rj.request#>>'{surfaceDefinition,version}')::integer IS DISTINCT FROM def_ver
    OR(rj.frame->>'originCloseId')::uuid IS DISTINCT FROM anchor.id
    OR rj.valuation_at IS DISTINCT FROM anchor.at
    OR rj.revision_id IS DISTINCT FROM anchor.definition_revision_id
    OR rj.request->>'businessDate' IS DISTINCT FROM anchor.business_date::text
   THEN RAISE EXCEPTION 'vol_surface_sweep_result'; END IF;
   rj_sens = rj.request->'sensitivities'; rj_bump = rj_sens->'bump';
   IF item_state='queued' THEN
    IF saw_deferred THEN RAISE EXCEPTION 'vol_surface_sweep_result'; END IF;
    IF rj_sens->>'policy' IS DISTINCT FROM p.sensitivity_policy
     OR (rj_bump->>'ticks')::integer IS DISTINCT FROM p.ticks
     OR (rj_bump->>'priceSteps')::integer IS DISTINCT FROM p.price_steps
     OR (rj_bump->>'absoluteTolerance')::numeric IS DISTINCT FROM p.absolute_tolerance
     OR (rj_bump->>'deltaRelativeTolerance')::numeric IS DISTINCT FROM p.delta_relative_tolerance
     OR (rj_bump->>'gammaRelativeTolerance')::numeric IS DISTINCT FROM p.gamma_relative_tolerance
    THEN RAISE EXCEPTION 'vol_surface_sweep_result'; END IF;
    dispatched = dispatched + 1;
    IF dispatched > p.dispatch_limit THEN RAISE EXCEPTION 'vol_surface_sweep_result'; END IF;
   ELSE
    IF NOT EXISTS(SELECT 1 FROM automation.vol_surface_sweep_children c
      JOIN automation.vol_surface_sweep_enrollments owner ON owner.profile_id=c.profile_id
      WHERE c.risk_job_id=rj_id AND owner.id=e.id AND c.close_id=anchor.id
       AND(c.definition_id,c.definition_version)=(def_id,def_ver))
    THEN RAISE EXCEPTION 'vol_surface_sweep_result'; END IF;
   END IF;
  ELSIF item_state='deferred' THEN
   IF rj_id IS NOT NULL OR item_reason IS DISTINCT FROM 'dispatch_limit' OR dispatched <> p.dispatch_limit THEN
    RAISE EXCEPTION 'vol_surface_sweep_result';
   END IF;
   saw_deferred = true; blocked = true;
  ELSE
   IF rj_id IS NOT NULL OR item_reason IS NULL OR item_reason <> ALL(ARRAY[
     'vol_surface_shock_default_required','vol_surface_shock_default_stale','vol_surface_shock_default_mismatch',
     'vol_surface_shock_default_source','vol_surface_definition_required','vol_surface_definition_source',
     'vol_surface_definition_mismatch','vol_surface_product','vol_surface_context','vol_surface_input',
     'option_sensitivity_policy','option_terms','market_inputs_missing','pnl_factor_bump'])
   THEN RAISE EXCEPTION 'vol_surface_sweep_result'; END IF;
  END IF;
  last_def = def_id; last_ver = def_ver;
 END LOOP;

 IF requested_backpressure IS DISTINCT FROM blocked THEN RAISE EXCEPTION 'vol_surface_sweep_result'; END IF;

 IF blocked THEN
  UPDATE automation.vol_surface_sweep_progress SET close_id=anchor.id, after_definition_id=after_def, after_definition_version=after_ver
  WHERE profile_id=p.id;
  computed_more = has_more_targets;
 ELSIF has_more_targets THEN
  UPDATE automation.vol_surface_sweep_progress SET close_id=anchor.id, after_definition_id=last_def, after_definition_version=last_ver
  WHERE profile_id=p.id;
  computed_more = true;
 ELSE
  UPDATE automation.vol_surface_sweep_progress SET swept_order=greatest(swept_order,anchor.publication_order),
   close_id=NULL, after_definition_id=NULL, after_definition_version=NULL
  WHERE profile_id=p.id;
  computed_more = (automation.vol_surface_sweep_close(p.id)).id IS NOT NULL;
 END IF;

 result.close_id=anchor.id; result.items=jsonb_array_length(dispatches);
 result.dispatched=dispatched; result.backpressure=blocked; result.more=computed_more;
 INSERT INTO automation.vol_surface_sweep_scan_results SELECT (result).*;

 FOR idx IN 0..jsonb_array_length(dispatches)-1 LOOP
  item = dispatches->idx;
  def_id = (item->>'definitionId')::uuid;
  def_ver = (item->>'definitionVersion')::integer;
  item_state = item->>'state';
  item_reason = item->>'reason';
  rj_id = (item->>'riskJobId')::uuid;
  INSERT INTO automation.vol_surface_sweep_dispatches VALUES(r.id,p.id,p.catalog_id,anchor.id,def_id,def_ver,item_state,item_reason,rj_id);
  IF item_state='queued' THEN
   INSERT INTO automation.vol_surface_sweep_children(run_id,definition_id,definition_version,profile_id,job_id,catalog_id,close_id,risk_job_id)
   VALUES(r.id,def_id,def_ver,p.id,j.id,p.catalog_id,anchor.id,rj_id);
  END IF;
 END LOOP;

 RETURN automation.vol_surface_sweep_scan_outcome(result);
END$$;

-- 7. Scope-enforcement & deferred commit triggers: block non-fit PublishMarketData writes in sweep contexts,
-- restrict and seal risk.jobs fits to the enrolled sweep targets, and atomically complete runs and commands.
CREATE FUNCTION automation.guard_vol_surface_sweep_non_fit() RETURNS trigger
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 IF (automation.vol_surface_sweep_context()).context_id IS NOT NULL THEN
  RAISE EXCEPTION 'vol_surface_sweep_scope' USING ERRCODE='42501';
 END IF;
 RETURN NULL;
END$$;

CREATE TRIGGER vol_surface_sweep_forbid_close_writes BEFORE INSERT ON market_data.market_closes
 FOR EACH STATEMENT EXECUTE FUNCTION automation.guard_vol_surface_sweep_non_fit();
CREATE TRIGGER vol_surface_sweep_forbid_obs_writes BEFORE INSERT ON market_data.observations
 FOR EACH STATEMENT EXECUTE FUNCTION automation.guard_vol_surface_sweep_non_fit();
CREATE TRIGGER vol_surface_sweep_forbid_surface_writes BEFORE INSERT ON trading.vol_surface_revisions
 FOR EACH STATEMENT EXECUTE FUNCTION automation.guard_vol_surface_sweep_non_fit();

CREATE FUNCTION automation.guard_vol_surface_sweep_fit_insert() RETURNS trigger
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE a automation.vol_surface_sweep_admissions; q security.request_contexts;
 b automation.pilot_run_contexts; r automation.runs; j automation.jobs; p automation.vol_surface_sweep_profiles;
 anchor market_data.market_closes; def_id uuid; def_ver integer; sens jsonb; bump jsonb;
BEGIN
 a = automation.vol_surface_sweep_context();
 IF a.context_id IS NULL THEN RETURN NEW; END IF;
 SELECT * INTO q FROM security.request_contexts WHERE id=a.context_id;
 SELECT * INTO b FROM automation.pilot_run_contexts WHERE context_id=a.context_id;
 SELECT * INTO r FROM automation.runs WHERE id=b.run_id;
 SELECT * INTO j FROM automation.jobs WHERE id=r.job_id;
 SELECT * INTO p FROM automation.vol_surface_sweep_profiles WHERE id=j.vol_surface_sweep_profile_id;
 IF j.operation IS DISTINCT FROM 'vol_surface_close_sweep_v1' OR j.state<>'active' OR p.id IS NULL THEN
  RAISE EXCEPTION 'vol_surface_sweep_scope' USING ERRCODE='42501';
 END IF;
 anchor = automation.vol_surface_sweep_close(p.id);
 BEGIN
  def_id = (NEW.request#>>'{surfaceDefinition,id}')::uuid;
  def_ver = (NEW.request#>>'{surfaceDefinition,version}')::integer;
 EXCEPTION WHEN invalid_text_representation OR numeric_value_out_of_range THEN
  RAISE EXCEPTION 'vol_surface_sweep_scope' USING ERRCODE='42501';
 END;
 sens = NEW.request->'sensitivities'; bump = sens->'bump';
 IF anchor.id IS NULL OR NEW.delegation_id IS NOT NULL OR NEW.actor_id IS DISTINCT FROM q.actor_id
  OR (NEW.tenant_id,NEW.workspace_id,NEW.catalog_id) IS DISTINCT FROM (j.tenant_id,j.workspace_id,p.catalog_id)
  OR NEW.request->>'convention' IS DISTINCT FROM 'vol_surface_fit_v1'
  OR (NEW.frame->>'originCloseId')::uuid IS DISTINCT FROM anchor.id
  OR NEW.valuation_at IS DISTINCT FROM anchor.at
  OR NEW.revision_id IS DISTINCT FROM anchor.definition_revision_id
  OR NEW.request->>'businessDate' IS DISTINCT FROM anchor.business_date::text
  OR NOT EXISTS(SELECT 1 FROM automation.vol_surface_sweep_targets t
   WHERE(t.profile_id,t.definition_id,t.definition_version)=(p.id,def_id,def_ver))
  OR sens->>'policy' IS DISTINCT FROM p.sensitivity_policy
  OR (bump->>'ticks')::integer IS DISTINCT FROM p.ticks
  OR (bump->>'priceSteps')::integer IS DISTINCT FROM p.price_steps
  OR (bump->>'absoluteTolerance')::numeric IS DISTINCT FROM p.absolute_tolerance
  OR (bump->>'deltaRelativeTolerance')::numeric IS DISTINCT FROM p.delta_relative_tolerance
  OR (bump->>'gammaRelativeTolerance')::numeric IS DISTINCT FROM p.gamma_relative_tolerance
 THEN RAISE EXCEPTION 'vol_surface_sweep_scope' USING ERRCODE='42501'; END IF;
 RETURN NEW;
END$$;

CREATE TRIGGER vol_surface_sweep_fit_guard BEFORE INSERT ON risk.jobs
 FOR EACH ROW EXECUTE FUNCTION automation.guard_vol_surface_sweep_fit_insert();

CREATE FUNCTION automation.seal_vol_surface_sweep_fit_job() RETURNS trigger
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE a automation.vol_surface_sweep_admissions; b automation.pilot_run_contexts;
BEGIN
 a = automation.vol_surface_sweep_context();
 IF a.context_id IS NULL THEN RETURN NEW; END IF;
 SELECT * INTO b FROM automation.pilot_run_contexts WHERE context_id=a.context_id;
 IF b.run_id IS NULL OR NOT EXISTS(
  SELECT 1 FROM automation.vol_surface_sweep_children ch
  JOIN automation.vol_surface_sweep_scan_results s ON s.run_id=ch.run_id
  WHERE ch.run_id=b.run_id AND ch.risk_job_id=NEW.id)
 THEN RAISE EXCEPTION 'vol_surface_sweep_result'; END IF;
 RETURN NEW;
END$$;

CREATE CONSTRAINT TRIGGER vol_surface_sweep_fit_sealed AFTER INSERT ON risk.jobs
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION automation.seal_vol_surface_sweep_fit_job();

CREATE FUNCTION automation.finish_vol_surface_sweep_result() RETURNS trigger
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE r automation.runs; j automation.jobs; e automation.vol_surface_sweep_enrollments; token uuid;
BEGIN
 PERFORM automation.lock_vol_surface_sweep_owner();
 r=automation.lock_vol_surface_sweep_run();
 SELECT * INTO j FROM automation.jobs WHERE id=r.job_id FOR UPDATE;
 SELECT * INTO e FROM automation.vol_surface_sweep_enrollments WHERE profile_id=j.vol_surface_sweep_profile_id;
 SELECT q.id INTO token FROM security.request_contexts q
 WHERE q.runtime_login=session_user AND q.backend_pid=pg_backend_pid() AND q.transaction_id=pg_current_xact_id_if_assigned();
 IF j.operation IS DISTINCT FROM 'vol_surface_close_sweep_v1'
  OR(r.id,j.vol_surface_sweep_profile_id) IS DISTINCT FROM(NEW.run_id,NEW.profile_id)
  OR e.profile_id IS NULL OR e.revision IS DISTINCT FROM(SELECT max(revision) FROM automation.vol_surface_sweep_enrollments prior WHERE prior.id=e.id)
  OR(SELECT count(*) FROM automation.vol_surface_sweep_dispatches d WHERE d.run_id=NEW.run_id) IS DISTINCT FROM NEW.items
  OR(SELECT count(*) FROM automation.vol_surface_sweep_dispatches d WHERE d.run_id=NEW.run_id AND d.state='queued') IS DISTINCT FROM NEW.dispatched
 THEN RAISE EXCEPTION 'vol_surface_sweep_result'; END IF;
 IF j.state='paused' THEN RAISE EXCEPTION 'job_paused' USING ERRCODE='P0001'; END IF;
 IF j.state<>'active' THEN RAISE EXCEPTION 'vol_surface_sweep_result'; END IF;
 UPDATE automation.runs SET state='succeeded',finished_at=clock_timestamp(),error_code=NULL WHERE id=r.id;
 UPDATE automation.jobs SET state='active',version=version+1,
  next_due_at=CASE
   WHEN NEW.backpressure THEN clock_timestamp()+interval '60 seconds'
   WHEN NEW.more THEN clock_timestamp()+interval '1 second'
   ELSE r.due_at+(greatest(0,floor(extract(epoch FROM(clock_timestamp()-r.due_at))/j.interval_seconds))+1)*j.interval_seconds*interval '1 second'
  END
 WHERE id=j.id;
 INSERT INTO automation.audit(job_id,run_id,actor_id,action,recorded_at,fence)
 VALUES(j.id,r.id,(SELECT actor_id FROM security.request_contexts WHERE id=token),'completed',clock_timestamp(),r.fence);
 RETURN NEW;
END$$;

CREATE CONSTRAINT TRIGGER vol_surface_sweep_run_complete AFTER INSERT ON automation.vol_surface_sweep_scan_results
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION automation.finish_vol_surface_sweep_result();

CREATE FUNCTION automation.seal_vol_surface_sweep_child() RETURNS trigger
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 IF NOT EXISTS(SELECT 1 FROM automation.vol_surface_sweep_scan_results s WHERE s.run_id=NEW.run_id) THEN
  RAISE EXCEPTION 'vol_surface_sweep_result';
 END IF;
 RETURN NEW;
END$$;

CREATE CONSTRAINT TRIGGER vol_surface_sweep_child_sealed AFTER INSERT ON automation.vol_surface_sweep_children
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION automation.seal_vol_surface_sweep_child();

CREATE FUNCTION automation.require_vol_surface_sweep_enrollment_link() RETURNS trigger
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 IF NOT EXISTS(SELECT 1 FROM automation.vol_surface_sweep_enrollments e WHERE(e.profile_id,e.job_id)=(NEW.vol_surface_sweep_profile_id,NEW.id)) THEN
  RAISE EXCEPTION 'vol_surface_sweep_enrollment';
 END IF;
 RETURN NEW;
END$$;

CREATE CONSTRAINT TRIGGER vol_surface_sweep_job_linked AFTER INSERT OR UPDATE ON automation.jobs
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN(NEW.operation='vol_surface_close_sweep_v1')
 EXECUTE FUNCTION automation.require_vol_surface_sweep_enrollment_link();

CREATE FUNCTION automation.require_vol_surface_sweep_command(catalog uuid, request jsonb, until_at timestamptz) RETURNS void
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE c security.request_contexts; command automation.commands; j automation.jobs; permission text;
BEGIN
 IF until_at IS NULL OR NOT isfinite(until_at) OR clock_timestamp()>=until_at OR NOT security.current_write_context()
 THEN RAISE EXCEPTION 'vol_surface_sweep_authority' USING ERRCODE='42501'; END IF;
 c=automation.actor();
 IF c.delegation_id IS NOT NULL OR EXISTS(SELECT 1 FROM security.principals pr WHERE pr.id=c.actor_id AND pr.kind='agent')
 THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501'; END IF;
 SELECT * INTO command FROM automation.commands x WHERE(x.tenant_id,x.workspace_id,x.actor_id,x.request_id)=
  (c.tenant_id,c.workspace_id,c.actor_id,(require_vol_surface_sweep_command.request#>>'{schedule,requestId}')::uuid);
 SELECT * INTO j FROM automation.jobs WHERE id=command.job_id;
 IF command.request IS DISTINCT FROM request OR NOT automation.authorized(j)
  OR NOT EXISTS(SELECT 1 FROM automation.vol_surface_sweep_profiles p WHERE(p.id,p.catalog_id)=(j.vol_surface_sweep_profile_id,catalog))
 THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501'; END IF;
 FOREACH permission IN ARRAY automation.vol_surface_sweep_permissions() LOOP
  IF NOT security.has_permission(permission) OR security.authority_until(permission)<=clock_timestamp()
  THEN RAISE EXCEPTION 'vol_surface_sweep_authority' USING ERRCODE='42501'; END IF;
 END LOOP;
 IF clock_timestamp()>=until_at THEN RAISE EXCEPTION 'vol_surface_sweep_authority' USING ERRCODE='42501'; END IF;
END$$;

CREATE FUNCTION automation.seal_vol_surface_sweep_command() RETURNS trigger
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE command automation.commands; catalog uuid;
BEGIN
 SELECT * INTO command FROM automation.commands x
 WHERE(x.tenant_id,x.workspace_id,x.actor_id,x.request_id)=(NEW.tenant_id,NEW.workspace_id,NEW.actor_id,NEW.request_id);
 SELECT p.catalog_id INTO catalog FROM automation.jobs j
 JOIN automation.vol_surface_sweep_profiles p ON p.id=j.vol_surface_sweep_profile_id WHERE j.id=command.job_id;
 PERFORM automation.require_vol_surface_sweep_command(catalog,command.request,NEW.authority_until);
 RETURN NEW;
END$$;

CREATE CONSTRAINT TRIGGER vol_surface_sweep_command_complete AFTER INSERT ON automation.vol_surface_sweep_commands
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION automation.seal_vol_surface_sweep_command();

-- 8. Interactive choices, enrollment save (with D238 replay) & job result read RPCs.
CREATE FUNCTION automation.vol_surface_sweep_choices(catalog uuid) RETURNS jsonb
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE c security.request_contexts;
BEGIN
 IF NOT security.market_access(catalog,'ReadMarketData') OR NOT security.trading_access(catalog,'ReadTrades')
 THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501'; END IF;
 c=automation.actor();
 RETURN jsonb_build_object(
  'sessions',(SELECT coalesce(jsonb_agg(jsonb_build_object('code',s.code,'name',s.name) ORDER BY s.name,s.code),'[]'::jsonb)
   FROM market_data.close_sessions s WHERE s.catalog_id=catalog),
  'definitions',(SELECT coalesce(jsonb_agg(jsonb_build_object(
    'id',v.definition_id,'version',v.version,'code',d.code,'name',v.name,
    'product',jsonb_build_object('referenceCatalogId',v.reference_catalog_id,'referenceRevisionId',v.reference_revision_id,
     'code',v.product_code,'name',p.name,'exerciseStyle',p.exercise_style),
    'model',v.model_id,'solverPolicy',v.solver_policy
   ) ORDER BY d.code,v.version),'[]'::jsonb)
   FROM market_data.vol_surface_definition_versions v
   JOIN market_data.vol_surface_definitions d ON(d.catalog_id,d.id)=(v.catalog_id,v.definition_id)
   JOIN ref_data.futures_option_products p ON(p.catalog_id,p.revision_id,p.code)=(v.reference_catalog_id,v.reference_revision_id,v.product_code)
   WHERE v.catalog_id=catalog AND v.state='published' AND security.vol_surface_definition_visible(catalog,v.definition_id,v.version)),
  'canEnroll',security.has_permission('RunJobs') AND security.has_permission('PublishMarketData')
   AND c.delegation_id IS NULL AND NOT EXISTS(SELECT 1 FROM security.principals pr WHERE pr.id=c.actor_id AND pr.kind='agent'));
END$$;

CREATE FUNCTION automation.save_vol_surface_sweep_enrollment(catalog uuid, request jsonb) RETURNS jsonb
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE c security.request_contexts; j automation.jobs; p automation.vol_surface_sweep_profiles;
 e automation.vol_surface_sweep_enrollments; prior automation.vol_surface_sweep_enrollments;
 old_profile automation.vol_surface_sweep_profiles; previous automation.commands;
 source jsonb=request->'source'; schedule jsonb=request->'schedule'; sens jsonb; bump jsonb;
 operation uuid; permission text; until_at timestamptz; generation bigint; response jsonb;
 bounds jsonb='{}'; item jsonb; def_id uuid; def_ver integer;
 req_job_id uuid; req_job_ver integer;
BEGIN
 SELECT x.generation INTO generation FROM security.epoch x;
 FOREACH permission IN ARRAY automation.vol_surface_sweep_permissions() LOOP
  bounds=bounds||jsonb_build_object(permission,CASE WHEN security.has_permission(permission) THEN security.authority_until(permission) ELSE '-infinity'::timestamptz END);
 END LOOP;
 IF jsonb_typeof(request) IS DISTINCT FROM 'object'
  OR request-ARRAY['schedule','enrollmentId','expectedRevision','jobId','expectedJobVersion','source']<>'{}'::jsonb
  OR NOT(request?&ARRAY['schedule','enrollmentId','expectedRevision','jobId','expectedJobVersion','source'])
  OR jsonb_typeof(request->'enrollmentId') IS DISTINCT FROM 'string'
  OR jsonb_typeof(request->'expectedRevision') IS DISTINCT FROM 'number' OR(request->>'expectedRevision')!~'^[0-9]+$'
  OR jsonb_typeof(request->'jobId') NOT IN('null','string')
  OR(jsonb_typeof(request->'expectedJobVersion') NOT IN('null','number') OR(jsonb_typeof(request->'expectedJobVersion')='number' AND(request->>'expectedJobVersion')!~'^[0-9]+$'))
  OR jsonb_typeof(schedule) IS DISTINCT FROM 'object'
  OR schedule-ARRAY['requestId','name','operation','dueAt','expiresAt','intervalSeconds','timeZone','misfire','overlap','timeoutSeconds','maximumAttempts','profileId','profileVersion']<>'{}'::jsonb
  OR NOT(schedule?&ARRAY['requestId','name','operation','dueAt','expiresAt','intervalSeconds','timeZone','misfire','overlap','timeoutSeconds','maximumAttempts','profileId','profileVersion'])
  OR schedule->>'operation' IS DISTINCT FROM 'vol_surface_close_sweep_v1'
  OR schedule->'profileId' IS DISTINCT FROM 'null'::jsonb OR schedule->'profileVersion' IS DISTINCT FROM 'null'::jsonb
  OR jsonb_typeof(schedule->'intervalSeconds') IS DISTINCT FROM 'number' OR(schedule->>'intervalSeconds')!~'^[0-9]+$'
  OR(schedule->>'intervalSeconds')::integer NOT BETWEEN 60 AND 3600
  OR jsonb_typeof(schedule->'timeoutSeconds') IS DISTINCT FROM 'number' OR(schedule->>'timeoutSeconds')!~'^[0-9]+$'
  OR(schedule->>'timeoutSeconds')::integer NOT BETWEEN 1 AND 30
  OR jsonb_typeof(schedule->'maximumAttempts') IS DISTINCT FROM 'number' OR(schedule->>'maximumAttempts')!~'^[0-9]+$'
  OR(schedule->>'maximumAttempts')::integer NOT BETWEEN 1 AND 3
 THEN RAISE EXCEPTION 'vol_surface_sweep_enrollment'; END IF;
 BEGIN
  operation=(schedule->>'requestId')::uuid;
 EXCEPTION WHEN invalid_text_representation THEN RAISE EXCEPTION 'vol_surface_sweep_enrollment'; END;
 c=automation.actor();
 IF EXISTS(SELECT 1 FROM security.request_contexts q JOIN automation.pilot_run_contexts b ON b.context_id=q.id
  WHERE q.runtime_login=session_user AND q.backend_pid=pg_backend_pid() AND q.transaction_id=pg_current_xact_id_if_assigned())
 THEN RAISE EXCEPTION 'vol_surface_sweep_enrollment_scope' USING ERRCODE='42501'; END IF;
 IF operation IS NULL OR operation='00000000-0000-0000-0000-000000000000'::uuid OR NOT security.current_write_context()
  OR c.delegation_id IS NOT NULL OR EXISTS(SELECT 1 FROM security.principals pr WHERE pr.id=c.actor_id AND pr.kind='agent')
  OR NOT security.market_access(catalog,'ReadMarketData') OR NOT security.trading_access(catalog,'ReadTrades')
  OR NOT security.has_permission('RunJobs') OR NOT security.has_permission('PublishMarketData')
 THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501'; END IF;
 PERFORM 1 FROM security.epoch WHERE id=true FOR SHARE;
 PERFORM 1 FROM security.principals WHERE id=c.actor_id FOR UPDATE;
 IF generation IS DISTINCT FROM(SELECT x.generation FROM security.epoch x) THEN RAISE EXCEPTION 'vol_surface_sweep_authority' USING ERRCODE='42501'; END IF;
 SELECT * INTO previous FROM automation.commands x WHERE(x.tenant_id,x.workspace_id,x.actor_id,x.request_id)=(c.tenant_id,c.workspace_id,c.actor_id,operation);
 IF FOUND THEN
  IF previous.request IS DISTINCT FROM request THEN RAISE EXCEPTION 'job_conflict'; END IF;
 ELSE
  SELECT x.* INTO previous FROM automation.commands x
  JOIN automation.jobs prev_j ON prev_j.id=x.job_id
  JOIN automation.vol_surface_sweep_profiles prev_p ON prev_p.id=prev_j.vol_surface_sweep_profile_id
  WHERE(x.tenant_id,x.workspace_id,x.actor_id)=(c.tenant_id,c.workspace_id,c.actor_id)
   AND prev_p.catalog_id=catalog
   AND x.request-'schedule'=save_vol_surface_sweep_enrollment.request-'schedule' AND(x.request->'schedule')-'requestId'=schedule-'requestId'
  ORDER BY x.committed_at,x.request_id LIMIT 1;
 END IF;
 IF previous.job_id IS NOT NULL THEN
  SELECT * INTO j FROM automation.jobs WHERE id=previous.job_id;
  until_at=least(c.expires_at,j.expires_at);
  FOREACH permission IN ARRAY automation.vol_surface_sweep_permissions() LOOP
   until_at=least(until_at,(bounds->>permission)::timestamptz);
  END LOOP;
  IF previous.request_id<>operation THEN
   INSERT INTO automation.commands VALUES(c.tenant_id,c.workspace_id,c.actor_id,operation,j.id,request,previous.response,clock_timestamp());
   INSERT INTO automation.vol_surface_sweep_commands VALUES(c.tenant_id,c.workspace_id,c.actor_id,operation,until_at);
  END IF;
  PERFORM automation.require_vol_surface_sweep_command(catalog,request,until_at);
  RETURN jsonb_build_object('outcome',previous.response,'authorityUntil',until_at);
 END IF;

 IF jsonb_typeof(source) IS DISTINCT FROM 'object'
  OR source-ARRAY['session','from','to','targets','sensitivities','discoveryPolicy','knowledgePolicy','pageLimit','dispatchLimit']<>'{}'::jsonb
  OR NOT(source?&ARRAY['session','from','to','targets','sensitivities','discoveryPolicy','knowledgePolicy','pageLimit','dispatchLimit'])
  OR jsonb_typeof(source->'session') IS DISTINCT FROM 'string'
  OR source->>'from'!~'^[0-9]{4}-[0-9]{2}-[0-9]{2}$' OR source->>'to'!~'^[0-9]{4}-[0-9]{2}-[0-9]{2}$'
  OR jsonb_typeof(source->'targets') IS DISTINCT FROM 'array' OR jsonb_array_length(source->'targets') NOT BETWEEN 1 AND 64
  OR source->>'discoveryPolicy' IS DISTINCT FROM 'vol_surface_close_sweep_v1'
  OR source->>'knowledgePolicy' IS DISTINCT FROM 'current_knowledge_at_execution_v1'
  OR jsonb_typeof(source->'pageLimit') IS DISTINCT FROM 'number' OR(source->>'pageLimit')!~'^[0-9]+$'
  OR jsonb_typeof(source->'dispatchLimit') IS DISTINCT FROM 'number' OR(source->>'dispatchLimit')!~'^[0-9]+$'
 THEN RAISE EXCEPTION 'vol_surface_sweep_enrollment'; END IF;

 sens=source->'sensitivities'; bump=sens->'bump';
 IF jsonb_typeof(sens) IS DISTINCT FROM 'object' OR sens-ARRAY['policy','bump']<>'{}'::jsonb OR NOT(sens?&ARRAY['policy','bump'])
  OR sens->>'policy' IS DISTINCT FROM 'option_sensitivities_layers_v1'
  OR jsonb_typeof(bump) IS DISTINCT FROM 'object'
  OR bump-ARRAY['ticks','priceSteps','absoluteTolerance','deltaRelativeTolerance','gammaRelativeTolerance']<>'{}'::jsonb
  OR NOT(bump?&ARRAY['ticks','priceSteps','absoluteTolerance','deltaRelativeTolerance','gammaRelativeTolerance'])
  OR jsonb_typeof(bump->'ticks') IS DISTINCT FROM 'number' OR(bump->>'ticks')!~'^[0-9]+$'
  OR(jsonb_typeof(bump->'priceSteps') NOT IN('null','number') OR(jsonb_typeof(bump->'priceSteps')='number' AND(bump->>'priceSteps')!~'^[0-9]+$'))
  OR jsonb_typeof(bump->'absoluteTolerance') IS DISTINCT FROM 'string' OR(bump->>'absoluteTolerance')!~'^(0|[1-9][0-9]{0,23})(\.[0-9]{1,18})?$'
  OR jsonb_typeof(bump->'deltaRelativeTolerance') IS DISTINCT FROM 'string' OR(bump->>'deltaRelativeTolerance')!~'^(0|[1-9][0-9]{0,23})(\.[0-9]{1,18})?$'
  OR jsonb_typeof(bump->'gammaRelativeTolerance') IS DISTINCT FROM 'string' OR(bump->>'gammaRelativeTolerance')!~'^(0|[1-9][0-9]{0,23})(\.[0-9]{1,18})?$'
 THEN RAISE EXCEPTION 'vol_surface_sweep_enrollment'; END IF;

 BEGIN
  p.from_day=(source->>'from')::date; p.to_day=(source->>'to')::date;
  p.ticks=(bump->>'ticks')::integer; p.price_steps=(bump->>'priceSteps')::integer;
  p.absolute_tolerance=(bump->>'absoluteTolerance')::numeric;
  p.delta_relative_tolerance=(bump->>'deltaRelativeTolerance')::numeric;
  p.gamma_relative_tolerance=(bump->>'gammaRelativeTolerance')::numeric;
  p.page_limit=(source->>'pageLimit')::integer; p.dispatch_limit=(source->>'dispatchLimit')::integer;
  e.id=(request->>'enrollmentId')::uuid; e.revision=(request->>'expectedRevision')::integer+1;
  req_job_id=(request->>'jobId')::uuid; req_job_ver=(request->>'expectedJobVersion')::integer;
 EXCEPTION WHEN invalid_text_representation OR numeric_value_out_of_range OR datetime_field_overflow THEN
  RAISE EXCEPTION 'vol_surface_sweep_enrollment';
 END;

 IF NOT(isfinite(p.from_day) AND isfinite(p.to_day) AND p.from_day<p.to_day AND p.to_day-p.from_day<=366)
  OR p.ticks NOT BETWEEN 1 AND 1000
  OR(p.price_steps IS NOT NULL AND p.price_steps NOT IN(2,4))
  OR p.absolute_tolerance<0 OR p.absolute_tolerance>=1e24
  OR p.delta_relative_tolerance<0 OR p.delta_relative_tolerance>1
  OR p.gamma_relative_tolerance<0 OR p.gamma_relative_tolerance>1
  OR p.page_limit NOT BETWEEN 1 AND 8 OR p.dispatch_limit NOT BETWEEN 1 AND p.page_limit
  OR e.id IS NULL OR e.id='00000000-0000-0000-0000-000000000000'::uuid OR e.revision IS NULL OR e.revision<1
 THEN RAISE EXCEPTION 'vol_surface_sweep_enrollment'; END IF;

 IF NOT EXISTS(SELECT 1 FROM market_data.close_sessions s WHERE(s.catalog_id,s.code)=(catalog,source->>'session')) THEN
  RAISE EXCEPTION 'close_session';
 END IF;

 -- Validate every target is a distinct, published, visible exact-version surface definition.
 IF (SELECT count(*)<>count(DISTINCT (lower(x->>'id'),x->>'version')) FROM jsonb_array_elements(source->'targets') x) THEN
  RAISE EXCEPTION 'vol_surface_sweep_enrollment';
 END IF;
 FOR item IN SELECT value FROM jsonb_array_elements(source->'targets') LOOP
  IF jsonb_typeof(item) IS DISTINCT FROM 'object' OR item-ARRAY['id','version']<>'{}'::jsonb OR NOT(item?&ARRAY['id','version'])
   OR jsonb_typeof(item->'id') IS DISTINCT FROM 'string' OR jsonb_typeof(item->'version') IS DISTINCT FROM 'number' OR(item->>'version')!~'^[0-9]+$'
  THEN RAISE EXCEPTION 'vol_surface_sweep_enrollment'; END IF;
  BEGIN
   def_id=(item->>'id')::uuid; def_ver=(item->>'version')::integer;
  EXCEPTION WHEN invalid_text_representation OR numeric_value_out_of_range THEN
   RAISE EXCEPTION 'vol_surface_sweep_enrollment';
  END;
  IF def_id IS NULL OR def_id='00000000-0000-0000-0000-000000000000'::uuid OR def_ver NOT BETWEEN 1 AND 64 THEN
   RAISE EXCEPTION 'vol_surface_sweep_enrollment';
  END IF;
  IF NOT EXISTS(SELECT 1 FROM market_data.vol_surface_definition_versions v
   WHERE(v.catalog_id,v.definition_id,v.version)=(catalog,def_id,def_ver) AND v.state='published'
    AND security.vol_surface_definition_visible(catalog,def_id,def_ver))
  THEN RAISE EXCEPTION 'vol_surface_sweep_target'; END IF;
 END LOOP;
 IF (SELECT count(*)<>count(DISTINCT ((x->>'id')::uuid,(x->>'version')::integer)) FROM jsonb_array_elements(source->'targets') x) THEN
  RAISE EXCEPTION 'vol_surface_sweep_enrollment';
 END IF;

 IF e.revision=1 THEN
  IF req_job_id IS NOT NULL OR req_job_ver IS NOT NULL THEN RAISE EXCEPTION 'vol_surface_sweep_enrollment'; END IF;
  IF EXISTS(SELECT 1 FROM automation.vol_surface_sweep_enrollments existing WHERE existing.id=e.id) THEN
   RAISE EXCEPTION 'vol_surface_sweep_enrollment_changed';
  END IF;
  j.id=gen_random_uuid(); j.tenant_id=c.tenant_id; j.workspace_id=c.workspace_id;
  j.owner_id=c.actor_id; j.delegation_id=NULL; j.version=0; j.created_at=clock_timestamp();
 ELSE
  IF req_job_id IS NULL OR req_job_id='00000000-0000-0000-0000-000000000000'::uuid OR req_job_ver IS NULL OR req_job_ver<1 THEN
   RAISE EXCEPTION 'vol_surface_sweep_enrollment';
  END IF;
  SELECT existing.* INTO prior
  FROM automation.vol_surface_sweep_enrollments existing
  JOIN automation.jobs ej ON ej.id=existing.job_id
  WHERE existing.id=e.id AND existing.catalog_id=catalog
   AND(ej.tenant_id,ej.workspace_id,ej.owner_id)=(c.tenant_id,c.workspace_id,c.actor_id)
  ORDER BY existing.revision DESC LIMIT 1;
  IF prior.id IS NULL OR prior.revision<>e.revision-1 THEN
   RAISE EXCEPTION 'vol_surface_sweep_enrollment_changed';
  END IF;
  SELECT * INTO old_profile FROM automation.vol_surface_sweep_profiles WHERE id=prior.profile_id;
  SELECT * INTO j FROM automation.jobs WHERE id=prior.job_id FOR UPDATE;
  IF j.id IS DISTINCT FROM req_job_id OR j.version IS DISTINCT FROM req_job_ver
   OR(j.tenant_id,j.workspace_id,j.owner_id) IS DISTINCT FROM(c.tenant_id,c.workspace_id,c.actor_id)
   OR j.operation IS DISTINCT FROM 'vol_surface_close_sweep_v1'
   OR j.state NOT IN('active','paused','blocked','completed')
  THEN RAISE EXCEPTION 'job_conflict'; END IF;
  IF EXISTS(SELECT 1 FROM automation.runs r WHERE r.job_id=j.id AND r.state IN('running','cancellation_requested'))
  THEN RAISE EXCEPTION 'vol_surface_sweep_running'; END IF;
 END IF;

 IF(SELECT count(*) FROM automation.jobs WHERE owner_id=c.actor_id AND id<>j.id
  AND(state IN('active','paused','blocked') OR EXISTS(SELECT 1 FROM automation.runs r WHERE r.job_id=jobs.id AND r.state IN('running','cancellation_requested'))))>=64
 THEN RAISE EXCEPTION 'job_limit'; END IF;

 j.name=schedule->>'name'; j.operation='vol_surface_close_sweep_v1'; j.state='active'; j.version=j.version+1;
 j.next_due_at=settlement_data.futures_margin_utc_instant(schedule->>'dueAt');
 j.expires_at=settlement_data.futures_margin_utc_instant(schedule->>'expiresAt');
 j.interval_seconds=(schedule->>'intervalSeconds')::integer;
 j.time_zone=schedule->>'timeZone'; j.misfire=schedule->>'misfire'; j.overlap_policy=schedule->>'overlap';
 j.timeout_seconds=(schedule->>'timeoutSeconds')::integer; j.maximum_attempts=(schedule->>'maximumAttempts')::integer;
 j.last_reconciled_at='-infinity';
 IF j.name IS NULL OR length(btrim(j.name)) NOT BETWEEN 1 AND 80 OR j.time_zone IS DISTINCT FROM 'UTC'
  OR j.misfire IS DISTINCT FROM 'run_once' OR j.overlap_policy IS DISTINCT FROM 'forbid'
  OR j.expires_at<=clock_timestamp() OR j.expires_at<=j.next_due_at
  OR j.expires_at>clock_timestamp()+interval '366 days' OR j.next_due_at<clock_timestamp()-interval '1 day'
 THEN RAISE EXCEPTION 'job_input'; END IF;

 p.id=gen_random_uuid(); p.tenant_id=j.tenant_id; p.workspace_id=j.workspace_id; p.catalog_id=catalog;
 p.session_code=source->>'session'; p.discovery_policy=source->>'discoveryPolicy';
 p.knowledge_policy=source->>'knowledgePolicy'; p.sensitivity_policy=sens->>'policy';
 e.profile_id=p.id; e.catalog_id=catalog; e.job_id=j.id;

 INSERT INTO automation.vol_surface_sweep_profiles SELECT (p).*;
 INSERT INTO automation.vol_surface_sweep_enrollments SELECT (e).*;
 INSERT INTO automation.vol_surface_sweep_targets(profile_id,catalog_id,definition_id,definition_version)
  SELECT p.id, catalog, (x->>'id')::uuid, (x->>'version')::integer FROM jsonb_array_elements(source->'targets') x;
 -- Revising an enrollment on the same session continues after closes already swept; changing session starts fresh.
 INSERT INTO automation.vol_surface_sweep_progress(profile_id,catalog_id,swept_order) VALUES(p.id,catalog,
  coalesce((SELECT g.swept_order FROM automation.vol_surface_sweep_progress g
   WHERE g.profile_id=prior.profile_id AND old_profile.session_code=p.session_code),0));

 j.vol_surface_sweep_profile_id=p.id;
 IF NOT automation.authorized(j) THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501'; END IF;
 IF prior.id IS NULL THEN
  INSERT INTO automation.jobs SELECT (j).*;
 ELSE
  UPDATE automation.jobs SET name=j.name,state=j.state,version=j.version,next_due_at=j.next_due_at,expires_at=j.expires_at,
   interval_seconds=j.interval_seconds,time_zone=j.time_zone,misfire=j.misfire,overlap_policy=j.overlap_policy,
   timeout_seconds=j.timeout_seconds,maximum_attempts=j.maximum_attempts,vol_surface_sweep_profile_id=p.id,
   last_reconciled_at=j.last_reconciled_at WHERE id=j.id;
 END IF;

 until_at=least(c.expires_at,j.expires_at);
 FOREACH permission IN ARRAY automation.vol_surface_sweep_permissions() LOOP
  until_at=least(until_at,(bounds->>permission)::timestamptz);
 END LOOP;
 response=automation.description(j)||jsonb_build_object('enrollmentId',e.id,'enrollmentRevision',e.revision,'source',automation.vol_surface_sweep_source(p.id));
 INSERT INTO automation.commands VALUES(c.tenant_id,c.workspace_id,c.actor_id,operation,j.id,request,response,clock_timestamp());
 INSERT INTO automation.vol_surface_sweep_commands VALUES(c.tenant_id,c.workspace_id,c.actor_id,operation,until_at);
 INSERT INTO automation.audit(job_id,actor_id,action,recorded_at)
 VALUES(j.id,c.actor_id,CASE WHEN prior.id IS NULL THEN 'created' ELSE 'updated' END,clock_timestamp());
 PERFORM automation.require_vol_surface_sweep_command(catalog,request,until_at);
 RETURN jsonb_build_object('outcome',response,'authorityUntil',until_at);
END$$;

CREATE FUNCTION automation.require_vol_surface_sweep_result(job uuid, until_at timestamptz) RETURNS void
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE c security.request_contexts; j automation.jobs; p automation.vol_surface_sweep_profiles;
BEGIN
 IF until_at IS NULL OR NOT isfinite(until_at) OR until_at<=clock_timestamp() THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501'; END IF;
 c=automation.actor();
 IF c.delegation_id IS NOT NULL OR EXISTS(SELECT 1 FROM security.principals pr WHERE pr.id=c.actor_id AND pr.kind='agent')
 THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501'; END IF;
 SELECT * INTO j FROM automation.jobs WHERE id=job;
 SELECT * INTO p FROM automation.vol_surface_sweep_profiles WHERE id=j.vol_surface_sweep_profile_id;
 IF j.operation IS DISTINCT FROM 'vol_surface_close_sweep_v1' OR p.id IS NULL
  OR NOT automation.can_view(j.tenant_id,j.workspace_id,j.owner_id) OR NOT automation.authorized(j)
  OR NOT security.trading_access(p.catalog_id,'ReadTrades') OR NOT security.market_access(p.catalog_id,'ReadMarketData')
 THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501'; END IF;
 IF until_at<=clock_timestamp() THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501'; END IF;
END$$;

CREATE FUNCTION automation.vol_surface_sweep_job_result(job uuid) RETURNS jsonb
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE c security.request_contexts; j automation.jobs; p automation.vol_surface_sweep_profiles; e automation.vol_surface_sweep_enrollments;
 g automation.vol_surface_sweep_progress; until_at timestamptz; view_until timestamptz; result jsonb;
BEGIN
 c=automation.actor();
 SELECT * INTO j FROM automation.jobs WHERE id=job;
 view_until=greatest(
  CASE WHEN j.owner_id=c.actor_id THEN security.authority_until('RunJobs') ELSE '-infinity'::timestamptz END,
  security.authority_until('ManageJobs'));
 until_at=least(c.expires_at,view_until,security.authority_until('ReadMarketData'),security.authority_until('ReadTrades'));
 PERFORM automation.require_vol_surface_sweep_result(job,until_at);
 SELECT * INTO STRICT p FROM automation.vol_surface_sweep_profiles WHERE id=j.vol_surface_sweep_profile_id;
 SELECT * INTO STRICT e FROM automation.vol_surface_sweep_enrollments WHERE profile_id=p.id;
 SELECT * INTO STRICT g FROM automation.vol_surface_sweep_progress WHERE profile_id=p.id;
 result=jsonb_build_object(
  'job',automation.description(j),
  'enrollmentId',e.id,
  'enrollmentRevision',e.revision,
  'source',automation.vol_surface_sweep_source(p.id),
  'targets',(SELECT coalesce(jsonb_agg(jsonb_build_object(
    'id',t.definition_id,'version',t.definition_version,'code',d.code,'name',v.name,
    'product',v.product_code,'model',v.model_id,'solverPolicy',v.solver_policy
   ) ORDER BY t.definition_id::text,t.definition_version),'[]'::jsonb)
   FROM automation.vol_surface_sweep_targets t
   JOIN market_data.vol_surface_definition_versions v ON(v.catalog_id,v.definition_id,v.version)=(t.catalog_id,t.definition_id,t.definition_version)
   JOIN market_data.vol_surface_definitions d ON(d.catalog_id,d.id)=(t.catalog_id,t.definition_id)
   WHERE t.profile_id=p.id),
  'sweptThrough',(SELECT jsonb_build_object('id',mc.id,'businessDate',mc.business_date,'at',mc.at)
   FROM market_data.market_closes mc WHERE mc.catalog_id=p.catalog_id AND mc.publication_order=g.swept_order),
  'inProgress',g.close_id,
  'scans',(SELECT coalesce(jsonb_agg(automation.vol_surface_sweep_scan_outcome(s)||jsonb_build_object(
    'recordedAt',s.recorded_at,
    'businessDate',(SELECT mc.business_date FROM market_data.market_closes mc WHERE(mc.catalog_id,mc.id)=(s.catalog_id,s.close_id))
   ) ORDER BY s.recorded_at DESC,s.run_id),'[]'::jsonb)
   FROM(SELECT * FROM automation.vol_surface_sweep_scan_results x
    WHERE x.profile_id IN(SELECT older.profile_id FROM automation.vol_surface_sweep_enrollments older WHERE older.id=e.id)
    ORDER BY x.recorded_at DESC,x.run_id LIMIT 50) s));
 PERFORM automation.require_vol_surface_sweep_result(job,until_at);
 RETURN jsonb_build_object('outcome',result,'authorityUntil',until_at);
END$$;

-- 9. Strict ownership and minimal EXECUTE grants.
DO $grants$ DECLARE f record; BEGIN
 FOR f IN SELECT p.oid::regprocedure signature, p.proname FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
  WHERE n.nspname='automation' AND p.proname IN(
   'vol_surface_sweep_permissions','vol_surface_sweep_authorized','vol_surface_sweep_until',
   'vol_surface_sweep_context_until','vol_surface_sweep_context','vol_surface_sweep_source',
   'vol_surface_sweep_close','vol_surface_sweep_scan_outcome','lock_vol_surface_sweep_owner',
   'lock_vol_surface_sweep_run','claim_vol_surface_sweep_next','issue_vol_surface_sweep_context',
   'vol_surface_sweep_completed','capture_vol_surface_sweep_source','publish_vol_surface_sweep_result',
   'guard_vol_surface_sweep_non_fit','guard_vol_surface_sweep_fit_insert','seal_vol_surface_sweep_fit_job',
   'finish_vol_surface_sweep_result','seal_vol_surface_sweep_child','require_vol_surface_sweep_enrollment_link',
   'require_vol_surface_sweep_command','seal_vol_surface_sweep_command',
   'vol_surface_sweep_choices','save_vol_surface_sweep_enrollment',
   'require_vol_surface_sweep_result','vol_surface_sweep_job_result') LOOP
  EXECUTE format('ALTER FUNCTION %s OWNER TO openetrm_security_owner', f.signature);
  EXECUTE format('REVOKE ALL ON FUNCTION %s FROM PUBLIC,openetrm_runtime,openetrm_risk_worker,openetrm_scheduler', f.signature);
  IF f.proname IN('capture_vol_surface_sweep_source','publish_vol_surface_sweep_result',
                  'vol_surface_sweep_choices','save_vol_surface_sweep_enrollment',
                  'require_vol_surface_sweep_command','vol_surface_sweep_job_result','require_vol_surface_sweep_result') THEN
   EXECUTE format('GRANT EXECUTE ON FUNCTION %s TO openetrm_runtime', f.signature);
  END IF;
  IF f.proname IN('claim_vol_surface_sweep_next','issue_vol_surface_sweep_context','vol_surface_sweep_completed') THEN
   EXECUTE format('GRANT EXECUTE ON FUNCTION %s TO openetrm_scheduler', f.signature);
  END IF;
 END LOOP;
END$grants$;

COMMIT;
