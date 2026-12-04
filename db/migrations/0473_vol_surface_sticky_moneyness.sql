-- D512 Increment 3 (D521): sticky_moneyness_model_v1 volatility dynamics, explicit nullable
-- transport_wing_rule on volatility surface definitions (zero synthetic backfill), worker-fenced
-- wing-rule & unfitted-expiry enforcement, and risk.jobs volatilityDynamics admission & summary echo.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT 1 FROM security.epoch WHERE id FOR UPDATE;
SELECT pg_advisory_xact_lock(730849102);

-- Guard every existing function replaced or patched by this migration.
DO $guard$ DECLARE spec record; p pg_proc; BEGIN
 FOR spec IN SELECT * FROM (VALUES
  ('market_data.vol_surface_binding_document(market_data.vol_surface_bindings,timestamp with time zone)'::regprocedure,
   '547cc22b7b795c984412f0b004b450567d52d9920d300a6c1b46885598194581',
   false, 's', '{openetrm_security_owner=X/openetrm_security_owner}', ARRAY['search_path=pg_catalog','TimeZone=UTC']::text[]),
  ('risk.axis_commands_pre_economic_lifecycle(jsonb)'::regprocedure,
   '8f6392e453e5c31e85dd4fdb7704588fd815929c2b9c76ddd7345ddb63489828',
   false, 'v', '{openetrm_security_owner=X/openetrm_security_owner}', ARRAY['search_path=pg_catalog']::text[]),
  ('risk.read_job_vol_surfaces(uuid,uuid)'::regprocedure,
   '2b816f655d9b088f863f321d26a5c6bbc4fd56c1ad861ea556f0444c04a194c0',
   true, 'v', '{openetrm_security_owner=X/openetrm_security_owner,openetrm_risk_worker=X/openetrm_security_owner}', ARRAY['search_path=pg_catalog','TimeZone=UTC']::text[]),
  ('risk.read_vol_surface_fit_definition(uuid,uuid)'::regprocedure,
   '9495dfba2c385758cbc6e18b4f4adcd1c3c91326d6ba3ab13f7078ee33f4b3ed',
   true, 'v', '{openetrm_security_owner=X/openetrm_security_owner,openetrm_risk_worker=X/openetrm_security_owner}', ARRAY['search_path=pg_catalog','TimeZone=UTC']::text[]),
  ('risk.retain_vol_surfaces()'::regprocedure,
   '0a78dde0896ba5a68514d5c549abb1ce58a82650c674787d2d45175f3088dde2',
   true, 'v', '{openetrm_security_owner=X/openetrm_security_owner}', ARRAY['search_path=pg_catalog','TimeZone=UTC']::text[]),
  ('risk.summary_inline_report(risk.jobs)'::regprocedure,
   '10569c816c9a3da3b5c03e428be680453b84abc54d84b3720dfae184a05df0f1',
   false, 'v', '{openetrm_security_owner=X/openetrm_security_owner}', ARRAY['search_path=pg_catalog']::text[]),
  ('security.read_bound_vol_surface(uuid,uuid,jsonb,date,uuid,timestamp with time zone,uuid[],uuid,integer)'::regprocedure,
   '80810052895dd6cbaaaa485325339f0cd2e8236fe210d66be0c1514c224046b1',
   true, 'v', '{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner}', ARRAY['search_path=pg_catalog','TimeZone=UTC']::text[]),
  ('security.read_vol_surface(uuid,uuid,jsonb,date,text,uuid,timestamp with time zone,uuid[],uuid,integer)'::regprocedure,
   '561837dc6268f053de9efd7dfbdba904b9849e0f98d9247033b2a15f899b54c6',
   true, 'v', '{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner}', ARRAY['search_path=pg_catalog']::text[]),
  ('security.read_vol_surface_definitions(uuid,uuid)'::regprocedure,
   'ea24a024490e5410c2aced5c08e92f5fcd882db59e10dca99b577f278fe0f586',
   true, 'v', '{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner}', ARRAY['search_path=pg_catalog','TimeZone=UTC']::text[]),
  ('security.record_vol_surface_binding(uuid,uuid,timestamp with time zone,jsonb)'::regprocedure,
   '6dfaf9fd5f86daa26a7007f0338d67bd37540072d65d89d8a8e0b3d54040da25',
   true, 'v', '{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner}', ARRAY['search_path=pg_catalog','TimeZone=UTC']::text[]),
  ('security.save_vol_surface_definition(uuid,jsonb)'::regprocedure,
   '2d54a7f7a5be75b0dcca8c9e66d4555a9ca9dbbf7785ddefae76369a2484bbf0',
   true, 'v', '{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner}', ARRAY['search_path=pg_catalog','TimeZone=UTC']::text[]),
  ('security.vol_surface_library(uuid,uuid,uuid,uuid,text,text,uuid,timestamp with time zone,uuid[],integer,integer,uuid,integer)'::regprocedure,
   'a877cfd263d561a27c0b904e923bc74e93edf578c1dfd4d24c9a00f8dfe7b3bc',
   true, 'v', '{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner}', ARRAY['search_path=pg_catalog']::text[])
 ) v(signature, expected_sha, expected_secdef, expected_volatile, expected_acl, expected_config) LOOP
  SELECT * INTO STRICT p FROM pg_proc WHERE oid=spec.signature;
  IF encode(sha256(convert_to(pg_get_functiondef(p.oid),'UTF8')),'hex')<>spec.expected_sha
   OR p.proowner<>'openetrm_security_owner'::regrole
   OR p.prosecdef IS DISTINCT FROM spec.expected_secdef
   OR p.provolatile::text IS DISTINCT FROM spec.expected_volatile
   OR p.proacl::text IS DISTINCT FROM spec.expected_acl
   OR p.proconfig IS DISTINCT FROM spec.expected_config
   OR p.proisstrict OR p.proleakproof OR p.proparallel<>'u'
  THEN RAISE EXCEPTION 'vol_surface_sticky_moneyness_upgrade: unexpected helper %', p.oid::regprocedure; END IF;
 END LOOP;
END$guard$;

-- 1. Add nullable transport_wing_rule on immutable surface definition versions (zero synthetic backfill on pre-0473 rows).
ALTER TABLE market_data.vol_surface_definition_versions
 ADD COLUMN transport_wing_rule text
  CHECK(transport_wing_rule IN('model_continuation_v1','refuse'));

-- 2. Save optional transportWingRule while keeping pre-0473 D238 canonical command digests byte-identical when omitted/null.
CREATE OR REPLACE FUNCTION security.save_vol_surface_definition(catalog uuid,body jsonb) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE deadline timestamptz=security.vol_surface_definition_authority(catalog,'WriteMarketDefinitions',true);
 actor uuid=security.custom_curve_actor(catalog,'WriteMarketDefinitions');
 v_operation uuid;def jsonb;prod jsonb;v_code text;v_name text;v_model text;v_solver text;v_wing_rule text;
 ref_catalog uuid;ref_revision uuid;v_product_code text;p ref_data.futures_option_products;
 target_id uuid;target_version integer;target_generation integer;expected_state text;
 canonical_def jsonb;canonical jsonb;v_digest text;prior market_data.vol_surface_definition_requests;
 existing_def market_data.vol_surface_definitions;old market_data.vol_surface_definition_versions;
 def_id uuid;new_version integer;new_generation integer;v_outcome jsonb;
BEGIN
 IF actor IS NULL OR pg_column_size(body)>16384
  OR trading.rec_keys(body,ARRAY['requestId','definition','id','version','generation','expectedState']) IS NOT TRUE
  OR jsonb_typeof(body->'requestId') IS DISTINCT FROM 'string'
  OR jsonb_typeof(body->'definition') IS DISTINCT FROM 'object'
  OR jsonb_typeof(body->'id') NOT IN('string','null')
  OR jsonb_typeof(body->'version') NOT IN('number','null')
  OR jsonb_typeof(body->'generation') NOT IN('number','null')
  OR jsonb_typeof(body->'expectedState') NOT IN('string','null')
 THEN RAISE EXCEPTION 'vol_surface_definition'; END IF;
 v_operation=(body->>'requestId')::uuid;
 IF v_operation='00000000-0000-0000-0000-000000000000'::uuid THEN RAISE EXCEPTION 'vol_surface_definition'; END IF;
 def=body->'definition';
 IF NOT(trading.rec_keys(def,ARRAY['code','name','product','model','solverPolicy']) IS TRUE
   OR trading.rec_keys(def,ARRAY['code','name','product','model','solverPolicy','transportWingRule']) IS TRUE)
  OR jsonb_typeof(def->'code') IS DISTINCT FROM 'string'
  OR jsonb_typeof(def->'name') IS DISTINCT FROM 'string'
  OR jsonb_typeof(def->'product') IS DISTINCT FROM 'object'
  OR jsonb_typeof(def->'model') IS DISTINCT FROM 'string'
  OR jsonb_typeof(def->'solverPolicy') IS DISTINCT FROM 'string'
  OR(def ? 'transportWingRule' AND jsonb_typeof(def->'transportWingRule') NOT IN('string','null'))
 THEN RAISE EXCEPTION 'vol_surface_definition'; END IF;
 v_wing_rule=CASE WHEN def ? 'transportWingRule' AND jsonb_typeof(def->'transportWingRule')='string' THEN def->>'transportWingRule' ELSE NULL END;
 IF v_wing_rule IS NOT NULL AND v_wing_rule NOT IN('model_continuation_v1','refuse')
 THEN RAISE EXCEPTION 'vol_surface_definition'; END IF;
 prod=def->'product';
 IF trading.rec_keys(prod,ARRAY['referenceCatalogId','referenceRevisionId','code']) IS NOT TRUE
  OR jsonb_typeof(prod->'referenceCatalogId') IS DISTINCT FROM 'string'
  OR jsonb_typeof(prod->'referenceRevisionId') IS DISTINCT FROM 'string'
  OR jsonb_typeof(prod->'code') IS DISTINCT FROM 'string'
 THEN RAISE EXCEPTION 'vol_surface_product'; END IF;
 v_code=btrim(def->>'code');v_name=btrim(def->>'name');v_model=def->>'model';v_solver=def->>'solverPolicy';
 ref_catalog=(prod->>'referenceCatalogId')::uuid;ref_revision=(prod->>'referenceRevisionId')::uuid;v_product_code=btrim(prod->>'code');
 IF v_model IS DISTINCT FROM 'smile_quadratic_log_moneyness_v1' THEN RAISE EXCEPTION 'vol_model_unknown'; END IF;
 IF v_code !~ '^[a-z][a-z0-9_.-]{0,63}$' OR length(v_name) NOT BETWEEN 1 AND 80
  OR v_solver NOT IN('american_futures_option_crr_v1','european_futures_option_black76_v1')
 THEN RAISE EXCEPTION 'vol_surface_definition'; END IF;
 IF NOT security.reference_access(ref_catalog,'ReadMarketData')
  OR NOT security.reference_version_visible(ref_catalog,ref_revision)
 THEN RAISE EXCEPTION 'vol_surface_product'; END IF;
 SELECT * INTO p FROM ref_data.futures_option_products x
  WHERE(x.catalog_id,x.revision_id,x.code)=(ref_catalog,ref_revision,v_product_code);
 IF NOT FOUND THEN RAISE EXCEPTION 'vol_surface_product'; END IF;
 IF v_solver IS DISTINCT FROM(CASE p.exercise_style WHEN 'american' THEN 'american_futures_option_crr_v1'
                                                    WHEN 'european' THEN 'european_futures_option_black76_v1' END)
 THEN RAISE EXCEPTION 'vol_surface_definition'; END IF;
 target_id=(body->>'id')::uuid;target_version=(body->>'version')::integer;
 target_generation=(body->>'generation')::integer;expected_state=body->>'expectedState';
 canonical_def=jsonb_build_object('code',v_code,'name',v_name,
  'product',jsonb_build_object('referenceCatalogId',ref_catalog,'referenceRevisionId',ref_revision,'code',v_product_code),
  'model',v_model,'solverPolicy',v_solver)
  ||CASE WHEN v_wing_rule IS NOT NULL THEN jsonb_build_object('transportWingRule',v_wing_rule) ELSE '{}'::jsonb END;
 canonical=jsonb_build_object('requestId',v_operation,'definition',canonical_def,
  'id',target_id,'version',target_version,'generation',target_generation,'expectedState',expected_state);
 v_digest=upper(encode(sha256(convert_to(canonical::text,'UTF8')),'hex'));
 PERFORM pg_advisory_xact_lock(730849102);
 PERFORM pg_advisory_xact_lock(730849154);
 SELECT * INTO prior FROM market_data.vol_surface_definition_requests r
  WHERE(r.catalog_id,r.actor_id,r.request_id)=(catalog,actor,v_operation);
 IF FOUND THEN
  IF prior.operation<>'save' OR prior.payload_sha256<>v_digest THEN RAISE EXCEPTION 'vol_surface_definition_conflict'; END IF;
  PERFORM security.vol_surface_definition_authority(catalog,'WriteMarketDefinitions',true);
  IF clock_timestamp()>=deadline THEN RAISE EXCEPTION 'vol_surface_definition_denied' USING ERRCODE='42501'; END IF;
  RETURN prior.outcome;
 END IF;
 IF target_id IS NULL THEN
  IF target_version IS NOT NULL OR target_generation IS NOT NULL OR expected_state IS NOT NULL
   OR EXISTS(SELECT 1 FROM market_data.vol_surface_definitions d WHERE(d.catalog_id,d.code)=(catalog,v_code))
  THEN RAISE EXCEPTION 'vol_surface_definition_conflict'; END IF;
  IF (SELECT count(*) FROM market_data.vol_surface_definitions d WHERE d.catalog_id=catalog)>=64
  THEN RAISE EXCEPTION 'vol_surface_definition'; END IF;
  def_id=gen_random_uuid();new_version=1;new_generation=1;
  INSERT INTO market_data.vol_surface_definitions(catalog_id,id,code) VALUES(catalog,def_id,v_code);
  INSERT INTO market_data.vol_surface_definition_versions(
   catalog_id,definition_id,version,generation,state,name,reference_catalog_id,reference_revision_id,product_code,model_id,solver_policy,transport_wing_rule)
  VALUES(catalog,def_id,new_version,new_generation,'draft',v_name,ref_catalog,ref_revision,v_product_code,v_model,v_solver,v_wing_rule);
 ELSE
  IF target_version IS NULL OR target_generation IS NULL OR expected_state NOT IN('draft','published')
  THEN RAISE EXCEPTION 'vol_surface_definition_conflict'; END IF;
  SELECT * INTO existing_def FROM market_data.vol_surface_definitions d WHERE(d.catalog_id,d.id)=(catalog,target_id);
  SELECT * INTO old FROM market_data.vol_surface_definition_versions v
   WHERE(v.catalog_id,v.definition_id,v.version)=(catalog,target_id,target_version) FOR UPDATE;
  IF NOT FOUND OR existing_def.code IS DISTINCT FROM v_code
   OR old.generation IS DISTINCT FROM target_generation OR old.state IS DISTINCT FROM expected_state
  THEN RAISE EXCEPTION 'vol_surface_definition_conflict'; END IF;
  def_id=target_id;
  IF old.state='published' THEN
   IF(old.reference_catalog_id,old.product_code) IS DISTINCT FROM(ref_catalog,v_product_code)
   THEN RAISE EXCEPTION 'vol_surface_definition'; END IF;
   IF EXISTS(SELECT 1 FROM market_data.vol_surface_definition_versions v
     WHERE(v.catalog_id,v.definition_id)=(catalog,def_id) AND v.state='draft')
   THEN RAISE EXCEPTION 'vol_surface_definition_conflict'; END IF;
   SELECT max(v.version)+1 INTO new_version FROM market_data.vol_surface_definition_versions v
    WHERE(v.catalog_id,v.definition_id)=(catalog,def_id);
   IF new_version>64 THEN RAISE EXCEPTION 'vol_surface_definition'; END IF;
   new_generation=1;
   INSERT INTO market_data.vol_surface_definition_versions(
    catalog_id,definition_id,version,generation,state,name,reference_catalog_id,reference_revision_id,product_code,model_id,solver_policy,transport_wing_rule)
   VALUES(catalog,def_id,new_version,new_generation,'draft',v_name,ref_catalog,ref_revision,v_product_code,v_model,v_solver,v_wing_rule);
  ELSE
   new_version=old.version;new_generation=old.generation+1;
   UPDATE market_data.vol_surface_definition_versions
    SET generation=new_generation,name=v_name,
        reference_catalog_id=ref_catalog,reference_revision_id=ref_revision,
        product_code=v_product_code,model_id=v_model,solver_policy=v_solver,transport_wing_rule=v_wing_rule
    WHERE(catalog_id,definition_id,version)=(catalog,def_id,new_version);
  END IF;
 END IF;
 v_outcome=jsonb_build_object('requestId',v_operation,'id',def_id,'version',new_version,'generation',new_generation,'state','draft');
 INSERT INTO market_data.vol_surface_definition_requests VALUES(catalog,actor,v_operation,'save',v_digest,def_id,new_version,new_generation,'draft',v_outcome);
 PERFORM security.vol_surface_definition_authority(catalog,'WriteMarketDefinitions',true);
 IF clock_timestamp()>=deadline THEN RAISE EXCEPTION 'vol_surface_definition_denied' USING ERRCODE='42501'; END IF;
 RETURN v_outcome;
EXCEPTION WHEN invalid_text_representation OR numeric_value_out_of_range THEN
 RAISE EXCEPTION 'vol_surface_definition';
END$$;

-- 3. Echo transportWingRule in definition, binding, bound-surface, fit-definition, library, and worker readers.
DO $patch_readers$
DECLARE body text; needle text; replacement text;
BEGIN
 -- security.read_vol_surface_definitions
 body=pg_get_functiondef('security.read_vol_surface_definitions(uuid,uuid)'::regprocedure);
 needle=$old$'model',v.model_id,'solverPolicy',v.solver_policy,$old$;
 replacement=$new$'model',v.model_id,'solverPolicy',v.solver_policy,'transportWingRule',v.transport_wing_rule,$new$;
 IF position(needle IN body)=0 THEN RAISE EXCEPTION 'vol_surface_sticky_moneyness_upgrade: missing clause in read_vol_surface_definitions'; END IF;
 EXECUTE replace(body,needle,replacement);

 -- market_data.vol_surface_binding_document
 body=pg_get_functiondef('market_data.vol_surface_binding_document(market_data.vol_surface_bindings,timestamp with time zone)'::regprocedure);
 needle=$old$'model',v.model_id,'solverPolicy',v.solver_policy)$old$;
 replacement=$new$'model',v.model_id,'solverPolicy',v.solver_policy,'transportWingRule',v.transport_wing_rule)$new$;
 IF position(needle IN body)=0 THEN RAISE EXCEPTION 'vol_surface_sticky_moneyness_upgrade: missing clause in vol_surface_binding_document'; END IF;
 EXECUTE replace(body,needle,replacement);

 -- security.record_vol_surface_binding
 body=pg_get_functiondef('security.record_vol_surface_binding(uuid,uuid,timestamp with time zone,jsonb)'::regprocedure);
 needle=$old$'model',v.model_id,'solverPolicy',v.solver_policy);$old$;
 replacement=$new$'model',v.model_id,'solverPolicy',v.solver_policy,'transportWingRule',v.transport_wing_rule);$new$;
 IF position(needle IN body)=0 THEN RAISE EXCEPTION 'vol_surface_sticky_moneyness_upgrade: missing clause in record_vol_surface_binding'; END IF;
 EXECUTE replace(body,needle,replacement);

 -- security.read_bound_vol_surface
 body=pg_get_functiondef('security.read_bound_vol_surface(uuid,uuid,jsonb,date,uuid,timestamp with time zone,uuid[],uuid,integer)'::regprocedure);
 needle=$old$'surfaceDefinition',(SELECT jsonb_build_object('id',v.definition_id,'version',v.version,'code',d.code,'name',v.name)$old$;
 replacement=$new$'transportWingRule',sdef.transport_wing_rule,
   'surfaceDefinition',(SELECT jsonb_build_object('id',v.definition_id,'version',v.version,'code',d.code,'name',v.name,'transportWingRule',v.transport_wing_rule)$new$;
 IF position(needle IN body)=0 THEN RAISE EXCEPTION 'vol_surface_sticky_moneyness_upgrade: missing clause in read_bound_vol_surface'; END IF;
 EXECUTE replace(body,needle,replacement);

 -- risk.read_vol_surface_fit_definition
 body=pg_get_functiondef('risk.read_vol_surface_fit_definition(uuid,uuid)'::regprocedure);
 needle=$old$'model',v.model_id,'solverPolicy',v.solver_policy,$old$;
 replacement=$new$'model',v.model_id,'solverPolicy',v.solver_policy,'transportWingRule',v.transport_wing_rule,$new$;
 IF position(needle IN body)=0 THEN RAISE EXCEPTION 'vol_surface_sticky_moneyness_upgrade: missing clause in read_vol_surface_fit_definition'; END IF;
 EXECUTE replace(body,needle,replacement);

 -- security.read_vol_surface
 body=pg_get_functiondef('security.read_vol_surface(uuid,uuid,jsonb,date,text,uuid,timestamp with time zone,uuid[],uuid,integer)'::regprocedure);
 needle=$old$(SELECT jsonb_build_object('id',v.definition_id,'version',v.version,'code',d.code,'name',v.name)$old$;
 replacement=$new$(SELECT jsonb_build_object('id',v.definition_id,'version',v.version,'code',d.code,'name',v.name,'transportWingRule',v.transport_wing_rule)$new$;
 IF position(needle IN body)=0 THEN RAISE EXCEPTION 'vol_surface_sticky_moneyness_upgrade: missing clause in read_vol_surface'; END IF;
 EXECUTE replace(body,needle,replacement);

 -- security.vol_surface_library
 body=pg_get_functiondef('security.vol_surface_library(uuid,uuid,uuid,uuid,text,text,uuid,timestamp with time zone,uuid[],integer,integer,uuid,integer)'::regprocedure);
 needle=$old$(SELECT jsonb_build_object('id',v.definition_id,'version',v.version,'code',d.code,'name',v.name)$old$;
 replacement=$new$(SELECT jsonb_build_object('id',v.definition_id,'version',v.version,'code',d.code,'name',v.name,'transportWingRule',v.transport_wing_rule)$new$;
 IF position(needle IN body)=0 THEN RAISE EXCEPTION 'vol_surface_sticky_moneyness_upgrade: missing clause in vol_surface_library'; END IF;
 EXECUTE replace(body,needle,replacement);

 -- risk.read_job_vol_surfaces: echo transportWingRule and enforce wing-rule presence + fitted expiry for sticky_moneyness_model_v1.
 body=pg_get_functiondef('risk.read_job_vol_surfaces(uuid,uuid)'::regprocedure);
 needle=$old$IF req_solver IS DISTINCT FROM v.solver_policy THEN RAISE EXCEPTION 'vol_surface_solver_policy'; END IF;$old$;
 replacement=$new$IF req_solver IS DISTINCT FROM v.solver_policy THEN RAISE EXCEPTION 'vol_surface_solver_policy'; END IF;
  BEGIN
   IF jsonb_typeof(job.frame->'optionCalibrations') IS DISTINCT FROM 'array'
    OR EXISTS(
     SELECT 1 FROM jsonb_array_elements(job.frame->'optionCalibrations') cal
     WHERE cal->>'mode'='solved'
      AND (jsonb_typeof(cal) IS DISTINCT FROM 'object'
       OR NULLIF(cal#>>'{surface,surfaceRevisionId}','') IS NULL
       OR NOT EXISTS(SELECT 1 FROM risk.job_vol_surfaces jvs
        WHERE(jvs.catalog_id,jvs.job_id,jvs.surface_revision_id)=(job.catalog_id,job.id,(cal#>>'{surface,surfaceRevisionId}')::uuid))))
   THEN RAISE EXCEPTION 'risk_job_input'; END IF;
  EXCEPTION WHEN invalid_text_representation THEN
   RAISE EXCEPTION 'risk_job_input';
  END;
  IF job.request->>'volatilityDynamics'='sticky_moneyness_model_v1' THEN
   IF v.transport_wing_rule IS NULL THEN RAISE EXCEPTION 'vol_dynamics_wing_rule_missing'; END IF;
   IF EXISTS(
     SELECT 1 FROM jsonb_array_elements(job.frame->'optionCalibrations') cal
     WHERE cal->>'mode'='solved' AND (cal#>>'{surface,surfaceRevisionId}')::uuid=r.id
      AND NOT EXISTS(
       SELECT 1 FROM jsonb_array_elements(r.content->'series') ss
       JOIN jsonb_array_elements(r.content->'expiries') se
        ON se->>'expiryAt'=ss#>>'{series,expiryAt}' AND se->>'underlyingCode'=ss#>>'{series,underlyingCode}'
       WHERE ss#>>'{series,code}'=cal#>>'{series,code}' AND se->>'status'='fitted'))
   THEN RAISE EXCEPTION 'vol_dynamics_unfitted'; END IF;
  END IF;$new$;
 IF position(needle IN body)=0 THEN RAISE EXCEPTION 'vol_surface_sticky_moneyness_upgrade: missing solver clause in read_job_vol_surfaces'; END IF;
 body=replace(body,needle,replacement);
 needle=$old$'model',v.model_id,'solverPolicy',r.solver_policy,$old$;
 replacement=$new$'model',v.model_id,'solverPolicy',r.solver_policy,'transportWingRule',v.transport_wing_rule,$new$;
 IF position(needle IN body)=0 THEN RAISE EXCEPTION 'vol_surface_sticky_moneyness_upgrade: missing output clause in read_job_vol_surfaces'; END IF;
 EXECUTE replace(body,needle,replacement);
END$patch_readers$;

-- 4. Validate request->'volatilityDynamics' in risk.axis_commands_pre_economic_lifecycle (refuse on statistical methods).
DO $patch_axis_commands$
DECLARE body text; needle text; replacement text;
BEGIN
 body=pg_get_functiondef('risk.axis_commands_pre_economic_lifecycle(jsonb)'::regprocedure);
 needle=$old$ vol_stress jsonb=coalesce(NULLIF(request->'volatilityStress','null'::jsonb),'[]'::jsonb);$old$;
 replacement=$new$ vol_stress jsonb=coalesce(NULLIF(request->'volatilityStress','null'::jsonb),'[]'::jsonb);
 vol_dynamics jsonb=NULLIF(request->'volatilityDynamics','null'::jsonb);$new$;
 IF position(needle IN body)=0 THEN RAISE EXCEPTION 'vol_surface_sticky_moneyness_upgrade: missing decl in axis_commands_pre_economic_lifecycle'; END IF;
 body=replace(body,needle,replacement);

 needle=$old$ IF jsonb_typeof(vol_bumps) IS DISTINCT FROM 'array' OR jsonb_typeof(vol_stress) IS DISTINCT FROM 'array' THEN
  RAISE EXCEPTION 'risk_axis_input';
 END IF;$old$;
 replacement=$new$ IF jsonb_typeof(vol_bumps) IS DISTINCT FROM 'array' OR jsonb_typeof(vol_stress) IS DISTINCT FROM 'array' THEN
  RAISE EXCEPTION 'risk_axis_input';
 END IF;
 IF vol_dynamics IS NOT NULL THEN
  IF jsonb_typeof(vol_dynamics) IS DISTINCT FROM 'string'
   OR request->>'volatilityDynamics' NOT IN('sticky_strike_v1','sticky_moneyness_model_v1')
  THEN RAISE EXCEPTION 'vol_dynamics'; END IF;
  IF NULLIF(request->'monteCarlo','null'::jsonb) IS NOT NULL
   OR NULLIF(request->'historical','null'::jsonb) IS NOT NULL
   OR NULLIF(request->'parametric','null'::jsonb) IS NOT NULL
  THEN RAISE EXCEPTION 'vol_dynamics_policy'; END IF;
 END IF;$new$;
 IF position(needle IN body)=0 THEN RAISE EXCEPTION 'vol_surface_sticky_moneyness_upgrade: missing check in axis_commands_pre_economic_lifecycle'; END IF;
 EXECUTE replace(body,needle,replacement);
END$patch_axis_commands$;

-- 5. Enforce volatilityDynamics policy, wing rule presence, and fitted expiry status in risk.retain_vol_surfaces().
CREATE OR REPLACE FUNCTION risk.retain_vol_surfaces() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE policy text;entries jsonb;entry jsonb;ordinal integer;req_solver text;
 def_rev uuid;p ref_data.futures_option_products;bind_id uuid;bind_rev integer;def_id uuid;def_ver integer;surf_id uuid;
 active_bind market_data.vol_surface_bindings;sdef market_data.vol_surface_definition_versions;surf trading.vol_surface_revisions;
 source_frame jsonb;cut security.operation_read_coordinates;
 vol_bumps jsonb;vol_stress jsonb;has_vol_shocks boolean;shock_item jsonb;
 vol_dynamics_raw jsonb;vol_dynamics text;
BEGIN
 IF NEW.request->>'convention' IS DISTINCT FROM 'portfolio_instrument_repricing_v1' THEN RETURN NEW; END IF;
 vol_bumps=NULLIF(NEW.request->'volatilityBumps','null'::jsonb);
 vol_stress=NULLIF(NEW.request->'volatilityStress','null'::jsonb);
 vol_dynamics_raw=NULLIF(NEW.request->'volatilityDynamics','null'::jsonb);
 IF vol_bumps IS NOT NULL AND jsonb_typeof(vol_bumps) IS DISTINCT FROM 'array'
  OR vol_stress IS NOT NULL AND jsonb_typeof(vol_stress) IS DISTINCT FROM 'array'
 THEN RAISE EXCEPTION 'risk_axis_input'; END IF;
 IF vol_dynamics_raw IS NOT NULL THEN
  IF jsonb_typeof(vol_dynamics_raw) IS DISTINCT FROM 'string'
   OR NEW.request->>'volatilityDynamics' NOT IN('sticky_strike_v1','sticky_moneyness_model_v1')
  THEN RAISE EXCEPTION 'vol_dynamics'; END IF;
  vol_dynamics=NEW.request->>'volatilityDynamics';
 END IF;
 has_vol_shocks=coalesce(jsonb_array_length(vol_bumps),0)>0 OR coalesce(jsonb_array_length(vol_stress),0)>0;
 policy=NEW.request#>>'{pricingPolicy,futuresOptions,scenarioPolicy}';
 IF policy IS DISTINCT FROM 'vol_surface_bound_v1' THEN
  IF vol_dynamics IS NOT NULL THEN RAISE EXCEPTION 'vol_dynamics_policy'; END IF;
  IF has_vol_shocks THEN RAISE EXCEPTION 'vol_surface_shock_policy'; END IF;
  IF NEW.frame ? 'volSurfaceBindings' AND NEW.frame->'volSurfaceBindings'<>'null'::jsonb
  THEN RAISE EXCEPTION 'risk_job_input'; END IF;
  RETURN NEW;
 END IF;
 IF vol_dynamics IS NOT NULL AND(
   NULLIF(NEW.request->'economic','null'::jsonb) IS NOT NULL
   OR NULLIF(NEW.request->'parametric','null'::jsonb) IS NOT NULL
   OR NULLIF(NEW.request->'historical','null'::jsonb) IS NOT NULL
   OR NULLIF(NEW.request->'monteCarlo','null'::jsonb) IS NOT NULL)
 THEN RAISE EXCEPTION 'vol_dynamics_policy'; END IF;
 IF NULLIF(NEW.request->'economic','null'::jsonb) IS NOT NULL
  OR NULLIF(NEW.request#>'{pricingPolicy,futuresOptions,physical}','null'::jsonb) IS NOT NULL
  OR NULLIF(NEW.request#>'{pricingPolicy,futuresOptions,cashFunding}','null'::jsonb) IS NOT NULL
 THEN RAISE EXCEPTION 'option_policy'; END IF;
 entries=NEW.frame->'volSurfaceBindings';
 IF jsonb_typeof(entries) IS DISTINCT FROM 'array' OR jsonb_array_length(entries)>4096
  OR jsonb_typeof(NEW.frame->'optionCalibrations')='array' AND jsonb_array_length(NEW.frame->'optionCalibrations')>0 AND jsonb_array_length(entries)=0
 THEN RAISE EXCEPTION 'risk_job_input'; END IF;
 IF jsonb_array_length(entries)=0 THEN
  IF has_vol_shocks THEN RAISE EXCEPTION 'risk_job_input'; END IF;
  RETURN NEW;
 END IF;
 SELECT * INTO STRICT cut FROM security.operation_read_inputs i WHERE(i.catalog_id,i.id)=(NEW.catalog_id,NEW.context_id);
 FOR entry,ordinal IN SELECT value,position::integer FROM jsonb_array_elements(entries) WITH ORDINALITY e(value,position) LOOP
  IF trading.rec_keys(entry,ARRAY['definitionRevisionId','product','bindingId','bindingRevision','definitionId','definitionVersion','surfaceRevisionId','model','solverPolicy']) IS NOT TRUE
   OR jsonb_typeof(entry->'definitionRevisionId') IS DISTINCT FROM 'string'
   OR jsonb_typeof(entry->'bindingId') IS DISTINCT FROM 'string'
   OR jsonb_typeof(entry->'bindingRevision') IS DISTINCT FROM 'number'
   OR jsonb_typeof(entry->'definitionId') IS DISTINCT FROM 'string'
   OR jsonb_typeof(entry->'definitionVersion') IS DISTINCT FROM 'number'
   OR jsonb_typeof(entry->'surfaceRevisionId') IS DISTINCT FROM 'string'
   OR jsonb_typeof(entry->'model') IS DISTINCT FROM 'string'
   OR jsonb_typeof(entry->'solverPolicy') IS DISTINCT FROM 'string'
  THEN RAISE EXCEPTION 'risk_job_input'; END IF;
  def_rev=(entry->>'definitionRevisionId')::uuid;
  bind_id=(entry->>'bindingId')::uuid;
  bind_rev=(entry->>'bindingRevision')::integer;
  def_id=(entry->>'definitionId')::uuid;
  def_ver=(entry->>'definitionVersion')::integer;
  surf_id=(entry->>'surfaceRevisionId')::uuid;
  p=market_data.vol_surface_binding_product(NEW.catalog_id,entry->'product');
  source_frame=CASE WHEN def_rev=NEW.revision_id THEN NEW.frame ELSE NEW.frame->'supplementalMarkets'->def_rev::text END;
  IF source_frame IS NULL THEN RAISE EXCEPTION 'risk_job_input'; END IF;
  SELECT (k.b).* INTO active_bind FROM market_data.known_vol_surface_bindings(NEW.catalog_id,NEW.context_id,p) k
   WHERE (k.b).effective_at IS NULL OR (k.b).effective_at<=NEW.valuation_at
   ORDER BY (k.b).revision DESC LIMIT 1;
  IF active_bind.id IS NULL THEN RAISE EXCEPTION 'vol_surface_binding_missing'; END IF;
  IF active_bind.id IS DISTINCT FROM bind_id OR active_bind.revision IS DISTINCT FROM bind_rev
   OR active_bind.definition_id IS DISTINCT FROM def_id OR active_bind.definition_version IS DISTINCT FROM def_ver
  THEN RAISE EXCEPTION 'vol_surface_binding_stale'; END IF;
  SELECT * INTO sdef FROM market_data.vol_surface_definition_versions v
   WHERE(v.catalog_id,v.definition_id,v.version)=(NEW.catalog_id,def_id,def_ver) AND v.state='published';
  IF NOT FOUND OR(sdef.reference_catalog_id,sdef.reference_revision_id,sdef.product_code) IS DISTINCT FROM(p.catalog_id,p.revision_id,p.code)
   OR sdef.model_id IS DISTINCT FROM(entry->>'model') OR sdef.solver_policy IS DISTINCT FROM(entry->>'solverPolicy')
   OR security.vol_surface_definition_visible(NEW.catalog_id,def_id,def_ver) IS NOT TRUE
   OR NOT EXISTS(SELECT 1 FROM trading.knowledge_receipts kv WHERE(kv.catalog_id,kv.publication_order)=(NEW.catalog_id,sdef.publication_order)
     AND sdef.publication_order<=cut.trading_prefix AND kv.known_from<=cut.known_at)
  THEN RAISE EXCEPTION 'vol_surface_definition_source' USING ERRCODE='42501'; END IF;
  req_solver=CASE WHEN p.exercise_style='european' THEN NEW.request#>>'{pricingPolicy,futuresOptions,european,numericalPolicy}'
   ELSE NEW.request#>>'{pricingPolicy,futuresOptions,numericalPolicy}' END;
  IF req_solver IS DISTINCT FROM sdef.solver_policy THEN RAISE EXCEPTION 'vol_surface_solver_policy'; END IF;
  IF vol_dynamics='sticky_moneyness_model_v1' AND sdef.transport_wing_rule IS NULL THEN
   RAISE EXCEPTION 'vol_dynamics_wing_rule_missing';
  END IF;
  SELECT * INTO surf FROM trading.vol_surface_revisions r
   WHERE(r.catalog_id,r.id)=(NEW.catalog_id,surf_id)
    AND(r.definition_revision_id,r.reference_catalog_id,r.reference_revision_id,r.product_code,r.effective_on,r.model_id,r.solver_policy,r.valuation_at)
     =(def_rev,p.catalog_id,p.revision_id,p.code,cut.effective_on,sdef.model_id,sdef.solver_policy,NEW.valuation_at)
    AND r.close_id IS NOT DISTINCT FROM (source_frame->>'originCloseId')::uuid
    AND(r.surface_definition_id,r.surface_definition_version)=(def_id,def_ver)
    AND security.trading_visible(r.catalog_id,r.publication_order,r.effective_on::timestamp AT TIME ZONE 'UTC');
  IF NOT FOUND THEN RAISE EXCEPTION 'vol_surface_missing'; END IF;
  IF vol_dynamics='sticky_moneyness_model_v1' THEN
   IF jsonb_typeof(NEW.frame->'optionCalibrations') IS DISTINCT FROM 'array' THEN RAISE EXCEPTION 'risk_job_input'; END IF;
   IF EXISTS(
     SELECT 1 FROM jsonb_array_elements(NEW.frame->'optionCalibrations') cal
     WHERE jsonb_typeof(cal)='object' AND cal->>'mode'='solved' AND (cal#>>'{surface,surfaceRevisionId}')::uuid=surf.id
      AND NOT EXISTS(
       SELECT 1 FROM jsonb_array_elements(surf.content->'series') ss
       JOIN jsonb_array_elements(surf.content->'expiries') se
        ON se->>'expiryAt'=ss#>>'{series,expiryAt}' AND se->>'underlyingCode'=ss#>>'{series,underlyingCode}'
       WHERE ss#>>'{series,code}'=cal#>>'{series,code}' AND se->>'status'='fitted'))
   THEN RAISE EXCEPTION 'vol_dynamics_unfitted'; END IF;
  END IF;
  IF EXISTS(SELECT 1 FROM trading.vol_surface_inputs i WHERE(i.catalog_id,i.revision_id)=(NEW.catalog_id,surf.id)
     AND NOT(source_frame->'observationIds' @> jsonb_build_array(i.observation_id::text)))
   OR EXISTS(
     WITH pinned AS MATERIALIZED (
      SELECT obs_p.catalog_id,obs_p.id,obs_p.definition_revision_id,obs_p.series_id,obs_p.source_code,obs_p.source_event_id,obs_p.role,obs_p.observed_at,pe.event_order
      FROM trading.vol_surface_inputs i
      JOIN market_data.observations obs_p ON obs_p.catalog_id=i.catalog_id AND obs_p.id=i.observation_id
      JOIN market_data.knowledge_events pe ON pe.catalog_id=obs_p.catalog_id AND pe.observation_id=obs_p.id
      WHERE i.catalog_id=NEW.catalog_id AND i.revision_id=surf.id
     ), candidates AS MATERIALIZED (
      SELECT obs_o.catalog_id,obs_o.id,obs_o.definition_revision_id,pin.event_order AS pinned_order
      FROM pinned pin
      JOIN market_data.observations obs_o ON obs_o.catalog_id=pin.catalog_id
       AND obs_o.series_id=pin.series_id AND obs_o.role=pin.role AND obs_o.observed_at=pin.observed_at
       AND obs_o.definition_revision_id=pin.definition_revision_id
       AND obs_o.source_code=pin.source_code AND obs_o.source_event_id=pin.source_event_id AND obs_o.id<>pin.id
     )
     SELECT 1 FROM candidates cand
     JOIN market_data.knowledge_events oe ON oe.catalog_id=cand.catalog_id AND oe.observation_id=cand.id
     WHERE oe.event_order>cand.pinned_order
      AND security.market_fact_visible(cand.catalog_id,cand.definition_revision_id,cand.id))
  THEN RAISE EXCEPTION 'vol_surface_stale'; END IF;
  INSERT INTO risk.job_vol_surfaces VALUES(
   NEW.catalog_id,NEW.id,ordinal,def_rev,p.catalog_id,p.revision_id,p.code,bind_id,def_id,def_ver,surf_id);
 END LOOP;
 IF jsonb_typeof(NEW.frame->'optionCalibrations') IS DISTINCT FROM 'array'
  OR EXISTS(
   SELECT 1 FROM jsonb_array_elements(NEW.frame->'optionCalibrations') cal
   WHERE cal->>'mode'='solved'
    AND (jsonb_typeof(cal) IS DISTINCT FROM 'object'
     OR NULLIF(cal#>>'{surface,surfaceRevisionId}','') IS NULL
     OR NOT EXISTS(SELECT 1 FROM risk.job_vol_surfaces jvs
      WHERE(jvs.catalog_id,jvs.job_id,jvs.surface_revision_id)=(NEW.catalog_id,NEW.id,(cal#>>'{surface,surfaceRevisionId}')::uuid))))
 THEN RAISE EXCEPTION 'risk_job_input'; END IF;
 IF has_vol_shocks THEN
  FOR shock_item IN SELECT value FROM jsonb_array_elements(coalesce(vol_bumps,'[]'::jsonb)||coalesce(vol_stress,'[]'::jsonb)) LOOP
   IF jsonb_typeof(shock_item->'target') IS DISTINCT FROM 'object'
    OR jsonb_typeof(shock_item#>'{target,product}') IS DISTINCT FROM 'object'
    OR NOT EXISTS(SELECT 1 FROM risk.job_vol_surfaces jvs
     WHERE(jvs.catalog_id,jvs.job_id,jvs.definition_revision_id,jvs.reference_catalog_id,jvs.reference_revision_id,jvs.product_code)
      =(NEW.catalog_id,NEW.id,(shock_item#>>'{target,definitionRevisionId}')::uuid,
        (shock_item#>>'{target,product,referenceCatalogId}')::uuid,(shock_item#>>'{target,product,referenceRevisionId}')::uuid,
        shock_item#>>'{target,product,code}'))
   THEN RAISE EXCEPTION 'risk_job_input'; END IF;
  END LOOP;
 END IF;
 RETURN NEW;
EXCEPTION WHEN invalid_text_representation OR numeric_value_out_of_range OR unique_violation OR not_null_violation THEN
 RAISE EXCEPTION 'risk_job_input';
END$$;

-- 6. Echo volatilityDynamics in risk.summary_inline_report when stated on the job request.
CREATE OR REPLACE FUNCTION risk.summary_inline_report(job risk.jobs)
 RETURNS jsonb
 LANGUAGE sql
 SET search_path TO 'pg_catalog'
AS $function$
 SELECT risk.summary_pre_economic_lifecycle(job)
 ||CASE WHEN jsonb_typeof(job.request->'volatilityBumps')='array' AND jsonb_array_length(job.request->'volatilityBumps')>0
  THEN jsonb_build_object('shocks',jsonb_array_length(job.request->'bumps')+jsonb_array_length(job.request->'volatilityBumps'))
  ELSE '{}'::jsonb END
 ||CASE WHEN jsonb_typeof(job.request->'volatilityDynamics')='string'
  THEN jsonb_build_object('volatilityDynamics',job.request->'volatilityDynamics')
  ELSE '{}'::jsonb END
 ||CASE WHEN jsonb_typeof(job.request->'economic')='object'
 THEN jsonb_build_object('kind','economic_lifecycle','historyId',job.frame#>'{factorHistory,expectedManifestId}',
  'confidence',job.request#>'{economic,policy,confidence}','economicMethod',job.request#>'{economic,policy,implementation}',
  'scenarioCount',job.request#>'{economic,simulation,paths}') ELSE '{}'::jsonb END;
$function$;

COMMIT;
