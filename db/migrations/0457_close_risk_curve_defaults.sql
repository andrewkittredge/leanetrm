-- D506: an existing-close risk job sizes each factor's symmetric bump by a number of trading ticks, or by the default shock its
-- curves give it at the close (D502), stated with no tick count. The managed operation resolves and pins each factor's size; a
-- factor without one refuses the job before anything is stored. Existing profiles keep their tick policies, and generated pilot
-- closes, which pin no sizes across their phases, keep trading ticks. A request that records first defaults for the curves a
-- risk read names stores its command and outcome, so its retry returns that outcome and another command under its identity is
-- refused.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;
DO $guard$ DECLARE p pg_proc;BEGIN
 SELECT * INTO STRICT p FROM pg_proc WHERE oid='automation.create_close_risk_job(jsonb,uuid,jsonb,bigint,bigint)'::regprocedure;
 IF encode(sha256(convert_to(pg_get_functiondef(p.oid),'UTF8')),'hex')<>'10b29f9b5177cffee203f5eb27173b205be73e90da965003799e895c1671208f'
  OR p.proowner<>'openetrm_security_owner'::regrole
  OR p.proacl::text IS DISTINCT FROM '{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner}'
  OR NOT p.prosecdef OR p.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog']
  OR p.proisstrict OR p.proleakproof OR p.provolatile<>'v' OR p.proparallel<>'u'
 THEN RAISE EXCEPTION 'close_risk_curve_default_upgrade: unexpected helper %',p.oid::regprocedure;END IF;
END$guard$;

-- An existing-close risk job admits either basis with exactly its own terms; the rest of the operation is unchanged.
CREATE OR REPLACE FUNCTION automation.create_close_risk_job(request jsonb, context uuid, factors jsonb, declared_rows bigint, declared_row_scenarios bigint)
 RETURNS jsonb
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'pg_catalog'
AS $function$
DECLARE c security.request_contexts;j automation.jobs;p automation.close_risk_profiles;anchor market_data.market_closes;
 schedule jsonb:=request->'schedule';definition jsonb:=request->'definition';previous automation.commands;response jsonb;n timestamptz;operation uuid;
BEGIN
 PERFORM automation.require_interactive_job_context();
 c=automation.actor();IF NOT security.has_permission('RunJobs') THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501';END IF;
 IF jsonb_typeof(schedule) IS DISTINCT FROM 'object' OR jsonb_typeof(definition) IS DISTINCT FROM 'object'
 OR request-ARRAY['schedule','definition']<>'{}'::jsonb
 OR schedule-ARRAY['requestId','name','operation','dueAt','expiresAt','intervalSeconds','timeZone','misfire','overlap','timeoutSeconds','maximumAttempts','profileId','profileVersion']<>'{}'::jsonb
 OR NOT(schedule ?& ARRAY['requestId','name','operation','dueAt','expiresAt','intervalSeconds','timeZone','misfire','overlap','timeoutSeconds','maximumAttempts','profileId','profileVersion'])
 OR definition-ARRAY['closeId','bookIds','knownAtPolicy','pendingActuals','coveragePolicy','revisionPolicy','ppaImplementation','valuationPolicy']<>'{}'::jsonb
 OR NOT(definition ?& ARRAY['closeId','bookIds','knownAtPolicy','pendingActuals','coveragePolicy','revisionPolicy','ppaImplementation','valuationPolicy'])
 OR jsonb_typeof(definition->'bookIds') IS DISTINCT FROM 'array' OR jsonb_array_length(definition->'bookIds') NOT BETWEEN 1 AND 128
 OR jsonb_typeof(definition->'valuationPolicy') IS DISTINCT FROM 'object'
 OR NOT(definition->'valuationPolicy' ?& ARRAY['curveNumericalPolicy','riskNumericalPolicy','futuresConvention','swapConvention','rateNumericalPolicy','discountInterpolationPolicy','bumpConvention','bumpBasis','bumpTicks'])
 OR definition->'valuationPolicy'->>'curveNumericalPolicy' IS DISTINCT FROM 'exact_18_fractional_abs_lt_1e24_v1'
 OR definition->'valuationPolicy'->>'riskNumericalPolicy' IS DISTINCT FROM 'exact_rational_portfolio_repricing_v1'
 OR definition->'valuationPolicy'->>'futuresConvention' IS DISTINCT FROM 'unprocessed_futures_execution_pnl_risk_v2'
 OR definition->'valuationPolicy'->>'swapConvention' IS DISTINCT FROM 'independent_side_financial_swap_v2'
 OR definition->'valuationPolicy'->>'rateNumericalPolicy' IS DISTINCT FROM 'rate_curve_lattice30_to_even_18_v1'
 OR definition->'valuationPolicy'->>'discountInterpolationPolicy' IS DISTINCT FROM 'log_discount_geometric_root_to_even_18_v1'
 OR definition->'valuationPolicy'->>'bumpConvention' IS DISTINCT FROM 'absolute_quote_input_symmetric_v1'
 OR (definition->'valuationPolicy')-ARRAY['curveNumericalPolicy','riskNumericalPolicy','futuresConvention','swapConvention','rateNumericalPolicy','discountInterpolationPolicy','bumpConvention','bumpBasis','bumpTicks']<>'{}'::jsonb
 OR(CASE definition->'valuationPolicy'->>'bumpBasis'
     WHEN 'trading_tick' THEN jsonb_typeof(definition->'valuationPolicy'->'bumpTicks') IS DISTINCT FROM 'number'
      OR (definition->'valuationPolicy'->>'bumpTicks')::integer NOT BETWEEN 1 AND 100
     WHEN 'curve_default' THEN jsonb_typeof(definition->'valuationPolicy'->'bumpTicks') IS DISTINCT FROM 'null'
     ELSE true END)
 THEN RAISE EXCEPTION 'pilot_close_inputs';END IF;
 IF factors IS NULL OR jsonb_typeof(factors)<>'array' OR jsonb_array_length(factors)>4096 OR declared_rows IS NULL OR declared_rows<0 OR declared_row_scenarios IS NULL OR declared_row_scenarios<declared_rows OR declared_row_scenarios>2000000000 THEN RAISE EXCEPTION 'risk_size';END IF;
 operation=(schedule->>'requestId')::uuid;
 PERFORM 1 FROM security.principals WHERE id=c.actor_id FOR UPDATE;c=automation.actor();n=clock_timestamp();
 SELECT * INTO previous FROM automation.commands WHERE(tenant_id,workspace_id,actor_id,request_id)=(c.tenant_id,c.workspace_id,c.actor_id,operation);
 IF FOUND THEN
  SELECT * INTO j FROM automation.jobs WHERE id=previous.job_id;
  IF previous.request IS DISTINCT FROM request THEN RAISE EXCEPTION 'job_conflict';END IF;
  IF NOT automation.close_risk_authorized(j,NULL) THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501';END IF;
  RETURN previous.response;
 END IF;
 SELECT * INTO anchor FROM market_data.market_closes WHERE id=(definition->>'closeId')::uuid AND security.market_close_visible(catalog_id,id);
 IF anchor.id IS NULL THEN RAISE EXCEPTION 'pilot_close_inputs';END IF;
 PERFORM security.require_bound_market_context(anchor.catalog_id,context,anchor.at);
 IF(SELECT count(*) FROM automation.jobs WHERE owner_id=c.actor_id AND(state IN('active','paused','blocked') OR EXISTS(SELECT 1 FROM automation.runs r WHERE r.job_id=jobs.id AND r.state IN('running','cancellation_requested'))))>=64 THEN RAISE EXCEPTION 'job_limit';END IF;
 p.id=gen_random_uuid();p.tenant_id=c.tenant_id;p.workspace_id=c.workspace_id;p.catalog_id=anchor.catalog_id;p.close_id=anchor.id;
 p.definition_revision_id=anchor.definition_revision_id;p.reference_catalog_id=anchor.reference_catalog_id;p.reference_revision_id=anchor.reference_revision_id;
 p.context_id=context;SELECT known_through INTO p.trading_known_through FROM security.operation_trading WHERE(catalog_id,context_id)=(p.catalog_id,context);
 p.known_at=anchor.at;p.known_at_policy=definition->>'knownAtPolicy';p.pending_actuals=definition->>'pendingActuals';p.coverage_policy=definition->>'coveragePolicy';p.revision_policy=definition->>'revisionPolicy';p.ppa_implementation=definition->>'ppaImplementation';p.valuation_policy=definition->'valuationPolicy';p.declared_rows=create_close_risk_job.declared_rows;p.declared_row_scenarios=create_close_risk_job.declared_row_scenarios;
 INSERT INTO automation.close_risk_profiles SELECT(p).*;
 INSERT INTO automation.close_risk_books SELECT p.id,p.catalog_id,v::uuid FROM jsonb_array_elements_text(definition->'bookIds')v;
 INSERT INTO automation.close_risk_factors SELECT p.id,p.catalog_id,x."seriesId",x."observationId",x.quote,x.bump,p.definition_revision_id,p.reference_catalog_id,p.reference_revision_id FROM jsonb_to_recordset(factors)x("seriesId" uuid,"observationId" uuid,quote text,bump numeric);
 IF EXISTS(SELECT 1 FROM automation.close_risk_factors f WHERE f.profile_id=p.id AND NOT EXISTS(SELECT 1 FROM market_data.market_close_pins cp JOIN market_data.observations o ON(o.catalog_id,o.id)=(cp.catalog_id,cp.observation_id) WHERE(cp.catalog_id,cp.close_id,cp.observation_id,cp.input_use)=(p.catalog_id,p.close_id,f.observation_id,'variable') AND o.series_id=f.series_id)) THEN RAISE EXCEPTION 'pilot_close_inputs';END IF;
 j.id=gen_random_uuid();j.tenant_id=c.tenant_id;j.workspace_id=c.workspace_id;j.owner_id=c.actor_id;j.delegation_id=c.delegation_id;
 j.name=schedule->>'name';j.operation=schedule->>'operation';j.state='active';j.version=1;j.next_due_at=(schedule->>'dueAt')::timestamptz;j.expires_at=(schedule->>'expiresAt')::timestamptz;
 j.interval_seconds=(schedule->>'intervalSeconds')::integer;j.time_zone=schedule->>'timeZone';j.misfire=schedule->>'misfire';j.overlap_policy=schedule->>'overlap';
 j.timeout_seconds=(schedule->>'timeoutSeconds')::integer;j.maximum_attempts=(schedule->>'maximumAttempts')::integer;j.profile_id=(schedule->>'profileId')::uuid;j.profile_version=(schedule->>'profileVersion')::integer;
 j.close_risk_profile_id=p.id;j.created_at=n;j.last_reconciled_at='-infinity';
 IF operation IS NULL OR operation='00000000-0000-0000-0000-000000000000' OR j.operation IS DISTINCT FROM 'close_book_risk_v1' OR j.interval_seconds IS NOT NULL OR j.expires_at<=n OR j.expires_at<=j.next_due_at
 OR j.expires_at>n+interval '366 days' OR j.next_due_at<n-interval '1 day' OR NOT automation.close_risk_authorized(j,NULL) THEN RAISE EXCEPTION 'pilot_close_inputs';END IF;
 INSERT INTO automation.jobs SELECT(j).*;
 response=automation.description(j)||jsonb_build_object('requestId',operation,'admission',jsonb_build_object('closeId',p.close_id,'contextId',p.context_id,'knownAt',p.known_at,'tradingKnownThrough',p.trading_known_through,'factors',factors,'declaredRows',p.declared_rows,'declaredRowScenarios',p.declared_row_scenarios));
 INSERT INTO automation.commands VALUES(c.tenant_id,c.workspace_id,c.actor_id,operation,j.id,request,response,n);
 INSERT INTO automation.audit(job_id,actor_id,action,recorded_at) VALUES(j.id,c.actor_id,'created',n);
 PERFORM security.require_bound_market_context(anchor.catalog_id,context,anchor.at);
 RETURN response;
END;$function$
;

-- A first-defaults request (D506): the actor's command, with its curves as a set, and the outcome it returned. The curves'
-- defaults are their own revisions, recorded by their own commands in the same transaction.
CREATE TABLE market_data.curve_shock_first_default_requests(
 catalog_id uuid NOT NULL REFERENCES market_data.catalogs(id),actor_id uuid NOT NULL REFERENCES security.principals(id),
 request_id uuid NOT NULL,command jsonb NOT NULL,outcome jsonb NOT NULL,
 PRIMARY KEY(catalog_id,actor_id,request_id),
 CHECK(jsonb_typeof(command)='object' AND jsonb_typeof(outcome)='object')
);
ALTER TABLE market_data.curve_shock_first_default_requests OWNER TO openetrm_security_owner;
ALTER TABLE market_data.curve_shock_first_default_requests ENABLE ROW LEVEL SECURITY;
ALTER TABLE market_data.curve_shock_first_default_requests FORCE ROW LEVEL SECURITY;
CREATE POLICY internal_content ON market_data.curve_shock_first_default_requests TO openetrm_security_owner USING(true) WITH CHECK(true);
CREATE TRIGGER immutable_record BEFORE UPDATE OR DELETE ON market_data.curve_shock_first_default_requests
 FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt();

-- The outcome this actor's request returned, when its command is the stated one; another command under its identity is refused.
CREATE FUNCTION security.curve_shock_first_defaults_status(catalog uuid,request uuid,command jsonb) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE deadline timestamptz=security.curve_shock_default_authority(catalog,true);actor uuid=security.custom_curve_actor(catalog,'SealMarketDefinitions');
 prior market_data.curve_shock_first_default_requests;
BEGIN
 IF actor IS NULL OR request IS NULL OR jsonb_typeof(command) IS DISTINCT FROM 'object' THEN RAISE EXCEPTION 'curve_shock_default_input';END IF;
 SELECT * INTO prior FROM market_data.curve_shock_first_default_requests r WHERE(r.catalog_id,r.actor_id,r.request_id)=(catalog,actor,request);
 IF NOT FOUND THEN RETURN jsonb_build_object('state','not_recorded');END IF;
 IF clock_timestamp()>=deadline THEN RAISE EXCEPTION 'curve_shock_default_denied' USING ERRCODE='42501';END IF;
 IF prior.command<>command THEN RAISE EXCEPTION 'curve_shock_default_request_conflict';END IF;
 RETURN jsonb_build_object('state','recorded','outcome',prior.outcome);
END$$;

-- Stores the request's command and outcome once, after its curves' commands in the same transaction. A concurrent request under
-- the same identity waits for it: the same command returns the stored outcome, and another is refused, undoing its curves.
CREATE FUNCTION security.record_curve_shock_first_defaults(catalog uuid,request uuid,command jsonb,outcome jsonb) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE deadline timestamptz=security.curve_shock_default_authority(catalog,true);actor uuid=security.custom_curve_actor(catalog,'SealMarketDefinitions');
 prior market_data.curve_shock_first_default_requests;
BEGIN
 IF actor IS NULL OR request IS NULL OR request='00000000-0000-0000-0000-000000000000'::uuid
  OR jsonb_typeof(command) IS DISTINCT FROM 'object' OR jsonb_typeof(outcome) IS DISTINCT FROM 'object'
  OR outcome->>'requestId' IS DISTINCT FROM request::text THEN RAISE EXCEPTION 'curve_shock_default_input';END IF;
 PERFORM pg_advisory_xact_lock(730849102);
 SELECT * INTO prior FROM market_data.curve_shock_first_default_requests r WHERE(r.catalog_id,r.actor_id,r.request_id)=(catalog,actor,request);
 IF FOUND THEN
  IF prior.command<>command THEN RAISE EXCEPTION 'curve_shock_default_request_conflict';END IF;
  RETURN prior.outcome;
 END IF;
 IF clock_timestamp()>=deadline THEN RAISE EXCEPTION 'curve_shock_default_denied' USING ERRCODE='42501';END IF;
 INSERT INTO market_data.curve_shock_first_default_requests VALUES(catalog,actor,request,command,outcome);
 RETURN outcome;
END$$;

DO $$DECLARE f regprocedure;BEGIN
 FOREACH f IN ARRAY ARRAY[
  'security.curve_shock_first_defaults_status(uuid,uuid,jsonb)'::regprocedure,
  'security.record_curve_shock_first_defaults(uuid,uuid,jsonb,jsonb)'::regprocedure
 ] LOOP
  EXECUTE format('ALTER FUNCTION %s OWNER TO openetrm_security_owner',f);
  EXECUTE format('REVOKE ALL ON FUNCTION %s FROM PUBLIC',f);
 END LOOP;
END$$;
GRANT EXECUTE ON FUNCTION security.curve_shock_first_defaults_status(uuid,uuid,jsonb),
 security.record_curve_shock_first_defaults(uuid,uuid,jsonb,jsonb) TO openetrm_runtime;
COMMIT;
