-- D512 Increment 4 (D517): relative default volatility shocks (0, 0.5) with exact half step, fit sensitivity basis parity,
-- portfolio volatilityBumps (vega / relativeVega) and volatilityStress admission & surface pinning under vol_surface_bound_v1,
-- and relative multiplicative volatility shifts in joint named scenarios.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT 1 FROM security.epoch WHERE id FOR UPDATE;
SELECT pg_advisory_xact_lock(730849102);

-- Guard every existing function replaced or patched by this migration.
DO $guard$ DECLARE spec record; p pg_proc; BEGIN
 FOR spec IN SELECT * FROM (VALUES
  ('market_data.vol_surface_shock_stated(market_data.vol_surface_shock_defaults,jsonb)'::regprocedure,
   'd8a880578f8d5d9cd87d100e14740d5b7f2ab0695b4ebc5c1373a9c635c534f4',
   false, 'i', '{openetrm_security_owner=X/openetrm_security_owner}', ARRAY['search_path=pg_catalog']::text[]),
  ('risk.read_vol_surface_fit_definition(uuid,uuid)'::regprocedure,
   'e820a162cd0b9219a0bb5ba2fed6741f5451e93078673eb8e5fd87fcd31ea004',
   true, 'v', '{openetrm_security_owner=X/openetrm_security_owner,openetrm_risk_worker=X/openetrm_security_owner}', ARRAY['search_path=pg_catalog','TimeZone=UTC']::text[]),
  ('trading.record_vol_surface_revision(uuid,uuid,uuid,jsonb,date,text,text,uuid,uuid,timestamptz,uuid[],jsonb,text,uuid,integer,uuid)'::regprocedure,
   '74b8c972a491045f953d2cca148cc0bece989029480766302d57d46158cfca8b',
   true, 'v', '{openetrm_security_owner=X/openetrm_security_owner}', ARRAY['search_path=pg_catalog']::text[]),
  ('risk.submit_vol_surface_fit(uuid,uuid,uuid,uuid,timestamptz,jsonb,jsonb)'::regprocedure,
   'cd8eb6b5e0ea61fe8214d74fbbf89f0bbf4f5c19fce4a2d892c49915571e67be',
   true, 'v', '{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner}', ARRAY['search_path=pg_catalog']::text[]),
  ('risk.axis_commands_pre_economic_lifecycle(jsonb)'::regprocedure,
   '5f782a82778ec39e76b9126bc773f0947d91fbedd79ffdb899f42bee0261009f',
   false, 'v', '{openetrm_security_owner=X/openetrm_security_owner}', ARRAY['search_path=pg_catalog']::text[]),
  ('risk.retain_axes(risk.jobs,jsonb)'::regprocedure,
   '5547d71679643f47c00447e34fd760d7cf44b72e0607be30d15bba44ccbb31bb',
   true, 'v', '{openetrm_security_owner=X/openetrm_security_owner}', ARRAY['search_path=pg_catalog']::text[]),
  ('risk.retain_vol_surfaces()'::regprocedure,
   '9b308c54b4c7f024e4f07e65bc7e3345698f3cd5cbd032f97f9f1890c1e8ef84',
   true, 'v', '{openetrm_security_owner=X/openetrm_security_owner}', ARRAY['search_path=pg_catalog','TimeZone=UTC']::text[]),
  ('risk.summary_inline_report(risk.jobs)'::regprocedure,
   'fa6047e6757104206ef0d21528a948877b9bdfff2bd2cb81a426c7f6aee1ae35',
   false, 'v', '{openetrm_security_owner=X/openetrm_security_owner}', ARRAY['search_path=pg_catalog']::text[])
 ) v(signature, expected_sha, expected_secdef, expected_volatile, expected_acl, expected_config) LOOP
  SELECT * INTO STRICT p FROM pg_proc WHERE oid=spec.signature;
  IF encode(sha256(convert_to(pg_get_functiondef(p.oid),'UTF8')),'hex')<>spec.expected_sha
   OR p.proowner<>'openetrm_security_owner'::regrole
   OR p.prosecdef IS DISTINCT FROM spec.expected_secdef
   OR p.provolatile::text IS DISTINCT FROM spec.expected_volatile
   OR p.proacl::text IS DISTINCT FROM spec.expected_acl
   OR p.proconfig IS DISTINCT FROM spec.expected_config
   OR p.proisstrict OR p.proleakproof OR p.proparallel<>'u'
  THEN RAISE EXCEPTION 'vol_surface_shocks_upgrade: unexpected helper %', p.oid::regprocedure; END IF;
 END LOOP;
END$guard$;

-- 1. Admit relative default volatility shocks (0 < amount < 0.5, exact half step) alongside absolute (0 < amount < 1).
ALTER TABLE market_data.vol_surface_shock_defaults
 DROP CONSTRAINT vol_surface_shock_defaults_basis_check,
 DROP CONSTRAINT vol_surface_shock_defaults_amount_check,
 ADD CONSTRAINT vol_surface_shock_defaults_basis_check CHECK(basis IN('absolute','relative')),
 ADD CONSTRAINT vol_surface_shock_defaults_amount_check CHECK(
  amount>0 AND mod(amount*1000000000000000000,2)=0
  AND(basis='absolute' AND amount<1 OR basis='relative' AND amount<0.5));

CREATE OR REPLACE FUNCTION market_data.vol_surface_shock_stated(d market_data.vol_surface_shock_defaults,policy jsonb)
RETURNS market_data.vol_surface_shock_defaults
LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog AS $$
BEGIN
 IF trading.rec_keys(policy,ARRAY['basis','amount']) IS NOT TRUE
  OR jsonb_typeof(policy->'basis') IS DISTINCT FROM 'string'
  OR jsonb_typeof(policy->'amount') IS DISTINCT FROM 'string'
  OR policy->>'amount' !~ '^(0|[1-9][0-9]{0,23})(\.[0-9]{1,18})?$'
 THEN RAISE EXCEPTION 'vol_surface_shock_default_input'; END IF;
 d.basis=policy->>'basis';
 d.amount=(policy->>'amount')::numeric;
 IF ((d.basis='absolute' AND d.amount>0 AND d.amount<1 OR d.basis='relative' AND d.amount>0 AND d.amount<0.5)
  AND mod(d.amount*1000000000000000000,2)=0) IS NOT TRUE
 THEN RAISE EXCEPTION 'vol_surface_shock_default_input'; END IF;
 RETURN d;
EXCEPTION WHEN invalid_text_representation OR numeric_value_out_of_range THEN
 RAISE EXCEPTION 'vol_surface_shock_default_input';
END$$;

-- 2. Enforce sensitivity volatilityBumpBasis parity across fit admission, worker definition verification, and surface revision recording.
DO $patch_fits$
DECLARE body text; needle text; replacement text;
BEGIN
 -- risk.read_vol_surface_fit_definition
 body=pg_get_functiondef('risk.read_vol_surface_fit_definition(uuid,uuid)'::regprocedure);
 needle=$old$OR job.request->'sensitivities'->>'volatilityBump' IS DISTINCT FROM trim_scale(d.amount)::text$old$;
 replacement=$new$OR job.request->'sensitivities'->>'volatilityBump' IS DISTINCT FROM trim_scale(d.amount)::text
  OR job.request->'sensitivities' ? 'volatilityBumpBasis'
   AND (jsonb_typeof(job.request->'sensitivities'->'volatilityBumpBasis') IS DISTINCT FROM 'string'
    OR job.request->'sensitivities'->>'volatilityBumpBasis' NOT IN('absolute','relative'))
  OR coalesce(job.request->'sensitivities'->>'volatilityBumpBasis','absolute') IS DISTINCT FROM d.basis$new$;
 IF position(needle IN body)=0 THEN RAISE EXCEPTION 'vol_surface_shocks_upgrade: missing clause in read_vol_surface_fit_definition'; END IF;
 EXECUTE replace(body,needle,replacement);

 -- trading.record_vol_surface_revision
 body=pg_get_functiondef('trading.record_vol_surface_revision(uuid,uuid,uuid,jsonb,date,text,text,uuid,uuid,timestamptz,uuid[],jsonb,text,uuid,integer,uuid)'::regprocedure);
 needle=$old$OR surface->'sensitivities'->>'volatilityBump' IS DISTINCT FROM trim_scale(sdefault.amount)::text$old$;
 replacement=$new$OR surface->'sensitivities'->>'volatilityBump' IS DISTINCT FROM trim_scale(sdefault.amount)::text
  OR surface->'sensitivities' ? 'volatilityBumpBasis'
   AND (jsonb_typeof(surface->'sensitivities'->'volatilityBumpBasis') IS DISTINCT FROM 'string'
    OR surface->'sensitivities'->>'volatilityBumpBasis' NOT IN('absolute','relative'))
  OR coalesce(surface->'sensitivities'->>'volatilityBumpBasis','absolute') IS DISTINCT FROM sdefault.basis$new$;
 IF position(needle IN body)=0 THEN RAISE EXCEPTION 'vol_surface_shocks_upgrade: missing sensitivity clause in record_vol_surface_revision'; END IF;
 body=replace(body,needle,replacement);
 needle=$old$AND(surface#>>'{shockDefault,revisionId}' IS DISTINCT FROM sdefault.id::text OR surface#>>'{shockDefault,amount}' IS DISTINCT FROM trim_scale(sdefault.amount)::text))$old$;
 replacement=$new$AND(surface#>>'{shockDefault,revisionId}' IS DISTINCT FROM sdefault.id::text
   OR surface#>>'{shockDefault,basis}' IS DISTINCT FROM sdefault.basis
   OR surface#>>'{shockDefault,amount}' IS DISTINCT FROM trim_scale(sdefault.amount)::text))$new$;
 IF position(needle IN body)=0 THEN RAISE EXCEPTION 'vol_surface_shocks_upgrade: missing shockDefault clause in record_vol_surface_revision'; END IF;
 EXECUTE replace(body,needle,replacement);

 -- risk.submit_vol_surface_fit
 body=pg_get_functiondef('risk.submit_vol_surface_fit(uuid,uuid,uuid,uuid,timestamptz,jsonb,jsonb)'::regprocedure);
 needle=$old$IF request->'sensitivities'->>'volatilityBump' IS DISTINCT FROM trim_scale(active_shock.amount)::text
 THEN RAISE EXCEPTION 'vol_surface_shock_default_mismatch'; END IF;$old$;
 replacement=$new$IF request->'sensitivities'->>'volatilityBump' IS DISTINCT FROM trim_scale(active_shock.amount)::text
  OR request->'sensitivities' ? 'volatilityBumpBasis'
   AND (jsonb_typeof(request->'sensitivities'->'volatilityBumpBasis') IS DISTINCT FROM 'string'
    OR request->'sensitivities'->>'volatilityBumpBasis' NOT IN('absolute','relative'))
  OR coalesce(request->'sensitivities'->>'volatilityBumpBasis','absolute') IS DISTINCT FROM active_shock.basis
 THEN RAISE EXCEPTION 'vol_surface_shock_default_mismatch'; END IF;$new$;
 IF position(needle IN body)=0 THEN RAISE EXCEPTION 'vol_surface_shocks_upgrade: missing clause in submit_vol_surface_fit'; END IF;
 EXECUTE replace(body,needle,replacement);
END$patch_fits$;

-- 3. Admit portfolio volatilityBumps, volatilityStress, and relative joint scenario volatility shifts.
CREATE OR REPLACE FUNCTION risk.axis_commands_pre_economic_lifecycle(request jsonb)
RETURNS jsonb LANGUAGE plpgsql SET search_path=pg_catalog AS $function$
DECLARE joint jsonb=NULLIF(request->'joint','null'::jsonb);named jsonb;derivatives jsonb;sample jsonb;axis jsonb;pair jsonb;tolerance jsonb;field text;amount numeric;bumps jsonb;shifts jsonb;
 vol_bumps jsonb=coalesce(NULLIF(request->'volatilityBumps','null'::jsonb),'[]'::jsonb);
 vol_stress jsonb=coalesce(NULLIF(request->'volatilityStress','null'::jsonb),'[]'::jsonb);
 vitem jsonb;vtarget jsonb;vprod jsonb;
BEGIN
 IF jsonb_typeof(vol_bumps) IS DISTINCT FROM 'array' OR jsonb_typeof(vol_stress) IS DISTINCT FROM 'array' THEN
  RAISE EXCEPTION 'risk_axis_input';
 END IF;
 IF NULLIF(request->'monteCarlo','null'::jsonb) IS NOT NULL THEN
  IF jsonb_typeof(request->'monteCarlo') IS DISTINCT FROM 'object' OR NULLIF(request->'historical','null'::jsonb) IS NOT NULL
   OR NULLIF(request->'parametric','null'::jsonb) IS NOT NULL OR joint IS NOT NULL
   OR request->'bumps' IS DISTINCT FROM '[]'::jsonb OR request->'stress' IS DISTINCT FROM '[]'::jsonb
   OR vol_bumps<>'[]'::jsonb OR vol_stress<>'[]'::jsonb
   OR jsonb_typeof(request#>'{monteCarlo,factors}') IS DISTINCT FROM 'array'
   OR jsonb_array_length(request#>'{monteCarlo,factors}') NOT BETWEEN 1 AND 128
   OR EXISTS(SELECT 1 FROM jsonb_array_elements(request#>'{monteCarlo,factors}')f WHERE jsonb_typeof(f) IS DISTINCT FROM 'object'
    OR f->>'coordinate' IS DISTINCT FROM 'market_quote' OR f#>>'{target,kind}' IS NULL OR f#>>'{target,kind}' NOT IN('contract','points'))
   OR(SELECT count(*)<>count(DISTINCT jsonb_strip_nulls(f)) FROM jsonb_array_elements(request#>'{monteCarlo,factors}')f)
  THEN RAISE EXCEPTION 'risk_monte_carlo_input';END IF;
  SELECT jsonb_agg(jsonb_build_object('factor',f)) INTO shifts FROM jsonb_array_elements(request#>'{monteCarlo,factors}')f;
  RETURN jsonb_build_object('bumps','[]'::jsonb,'stress','[]'::jsonb,'factors',shifts,'volatilityBumps','[]'::jsonb,'volatilityStress','[]'::jsonb);
 END IF;
 IF NULLIF(request->'historical','null'::jsonb) IS NOT NULL THEN
  IF jsonb_typeof(request->'historical') IS DISTINCT FROM 'object' OR NULLIF(request->'parametric','null'::jsonb) IS NOT NULL OR joint IS NOT NULL
   OR request->'bumps' IS DISTINCT FROM '[]'::jsonb OR request->'stress' IS DISTINCT FROM '[]'::jsonb
   OR vol_bumps<>'[]'::jsonb OR vol_stress<>'[]'::jsonb
   OR jsonb_typeof(request#>'{historical,factors}') IS DISTINCT FROM 'array'
   OR jsonb_array_length(request#>'{historical,factors}') NOT BETWEEN 1 AND 128
   OR EXISTS(SELECT 1 FROM jsonb_array_elements(request#>'{historical,factors}')f WHERE jsonb_typeof(f) IS DISTINCT FROM 'object'
    OR f->>'coordinate' IS DISTINCT FROM 'market_quote' OR f#>>'{target,kind}' IS NULL OR f#>>'{target,kind}' NOT IN('contract','points'))
   OR(SELECT count(*)<>count(DISTINCT jsonb_strip_nulls(f)) FROM jsonb_array_elements(request#>'{historical,factors}')f)
  THEN RAISE EXCEPTION 'risk_historical_input';END IF;
  SELECT jsonb_agg(jsonb_build_object('factor',f)) INTO shifts FROM jsonb_array_elements(request#>'{historical,factors}')f;
  RETURN jsonb_build_object('bumps','[]'::jsonb,'stress','[]'::jsonb,'factors',shifts,'volatilityBumps','[]'::jsonb,'volatilityStress','[]'::jsonb);
 END IF;
 IF NULLIF(request->'parametric','null'::jsonb) IS NOT NULL AND(vol_bumps<>'[]'::jsonb OR vol_stress<>'[]'::jsonb) THEN
  RAISE EXCEPTION 'risk_axis_input';
 END IF;
 -- Validate volatilityStress entries (allowed on sensitivity and joint runs, combined stress layers <= 16).
 IF vol_stress<>'[]'::jsonb THEN
  IF jsonb_typeof(request->'stress') IS DISTINCT FROM 'array' OR jsonb_array_length(request->'stress')+jsonb_array_length(vol_stress)>16 THEN
   RAISE EXCEPTION 'risk_axis_input';
  END IF;
  FOR vitem IN SELECT value FROM jsonb_array_elements(vol_stress) LOOP
   IF jsonb_typeof(vitem) IS DISTINCT FROM 'object' OR vitem-ARRAY['target','size','convention']<>'{}'::jsonb
    OR jsonb_typeof(vitem->'target') IS DISTINCT FROM 'object' OR jsonb_typeof(vitem->'size') IS DISTINCT FROM 'string'
    OR jsonb_typeof(vitem->'convention') IS DISTINCT FROM 'string'
    OR vitem->>'convention' NOT IN('absolute_annualized_volatility_parent_additive_v1','relative_annualized_volatility_parent_multiplicative_v1')
    OR vitem->>'size' !~ '^-?(0|[1-9][0-9]{0,23})(\.[0-9]{1,18})?$'
   THEN RAISE EXCEPTION 'risk_axis_input'; END IF;
   amount=(vitem->>'size')::numeric;
   IF amount=0 OR abs(amount)>=1e24 OR(vitem->>'convention'='relative_annualized_volatility_parent_multiplicative_v1' AND amount<=-1)
   THEN RAISE EXCEPTION 'risk_axis_input'; END IF;
   vtarget=vitem->'target';vprod=vtarget->'product';
   IF vtarget-ARRAY['definitionRevisionId','product']<>'{}'::jsonb
    OR jsonb_typeof(vtarget->'definitionRevisionId') IS DISTINCT FROM 'string'
    OR vtarget->>'definitionRevisionId' !~* '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$'
    OR (vtarget->>'definitionRevisionId')::uuid='00000000-0000-0000-0000-000000000000'::uuid
    OR jsonb_typeof(vprod) IS DISTINCT FROM 'object' OR vprod-ARRAY['referenceCatalogId','referenceRevisionId','code']<>'{}'::jsonb
    OR jsonb_typeof(vprod->'referenceCatalogId') IS DISTINCT FROM 'string' OR vprod->>'referenceCatalogId' !~* '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$'
    OR (vprod->>'referenceCatalogId')::uuid='00000000-0000-0000-0000-000000000000'::uuid
    OR jsonb_typeof(vprod->'referenceRevisionId') IS DISTINCT FROM 'string' OR vprod->>'referenceRevisionId' !~* '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$'
    OR (vprod->>'referenceRevisionId')::uuid='00000000-0000-0000-0000-000000000000'::uuid
    OR jsonb_typeof(vprod->'code') IS DISTINCT FROM 'string' OR length(btrim(vprod->>'code')) NOT BETWEEN 1 AND 64 OR vprod->>'code'<>btrim(vprod->>'code')
   THEN RAISE EXCEPTION 'risk_axis_input'; END IF;
  END LOOP;
 END IF;
 IF joint IS NULL THEN
  -- Validate volatilityBumps on sensitivity runs.
  IF vol_bumps<>'[]'::jsonb THEN
   IF jsonb_array_length(vol_bumps)>4096 THEN RAISE EXCEPTION 'risk_axis_input'; END IF;
   FOR vitem IN SELECT value FROM jsonb_array_elements(vol_bumps) LOOP
    IF jsonb_typeof(vitem) IS DISTINCT FROM 'object' OR vitem-ARRAY['target','basis','size','convention']<>'{}'::jsonb
     OR jsonb_typeof(vitem->'target') IS DISTINCT FROM 'object' OR jsonb_typeof(vitem->'basis') IS DISTINCT FROM 'string'
     OR jsonb_typeof(vitem->'size') IS DISTINCT FROM 'string' OR jsonb_typeof(vitem->'convention') IS DISTINCT FROM 'string'
     OR NOT(vitem->>'basis'='absolute' AND vitem->>'convention'='absolute_annualized_volatility_symmetric_v1'
         OR vitem->>'basis'='relative' AND vitem->>'convention'='relative_annualized_volatility_symmetric_v1')
     OR vitem->>'size' !~ '^(0|[1-9][0-9]{0,23})(\.[0-9]{1,18})?$'
    THEN RAISE EXCEPTION 'risk_axis_input'; END IF;
    amount=(vitem->>'size')::numeric;
    IF amount<=0 OR amount>=1 THEN RAISE EXCEPTION 'risk_axis_input'; END IF;
    vtarget=vitem->'target';vprod=vtarget->'product';
    IF vtarget-ARRAY['definitionRevisionId','product']<>'{}'::jsonb
     OR jsonb_typeof(vtarget->'definitionRevisionId') IS DISTINCT FROM 'string'
     OR vtarget->>'definitionRevisionId' !~* '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$'
     OR (vtarget->>'definitionRevisionId')::uuid='00000000-0000-0000-0000-000000000000'::uuid
     OR jsonb_typeof(vprod) IS DISTINCT FROM 'object' OR vprod-ARRAY['referenceCatalogId','referenceRevisionId','code']<>'{}'::jsonb
     OR jsonb_typeof(vprod->'referenceCatalogId') IS DISTINCT FROM 'string' OR vprod->>'referenceCatalogId' !~* '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$'
     OR (vprod->>'referenceCatalogId')::uuid='00000000-0000-0000-0000-000000000000'::uuid
     OR jsonb_typeof(vprod->'referenceRevisionId') IS DISTINCT FROM 'string' OR vprod->>'referenceRevisionId' !~* '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$'
     OR (vprod->>'referenceRevisionId')::uuid='00000000-0000-0000-0000-000000000000'::uuid
     OR jsonb_typeof(vprod->'code') IS DISTINCT FROM 'string' OR length(btrim(vprod->>'code')) NOT BETWEEN 1 AND 64 OR vprod->>'code'<>btrim(vprod->>'code')
    THEN RAISE EXCEPTION 'risk_axis_input'; END IF;
   END LOOP;
   IF (SELECT count(*)<>count(DISTINCT (
       (v#>>'{target,definitionRevisionId}')::uuid,
       (v#>>'{target,product,referenceCatalogId}')::uuid,
       (v#>>'{target,product,referenceRevisionId}')::uuid,
       v#>>'{target,product,code}',
       v->>'basis'))
      FROM jsonb_array_elements(vol_bumps) v)
   THEN RAISE EXCEPTION 'risk_axis_input'; END IF;
  END IF;
  RETURN jsonb_build_object('bumps',request->'bumps','stress',request->'stress','volatilityBumps',vol_bumps,'volatilityStress',vol_stress);
 END IF;
 IF vol_bumps<>'[]'::jsonb THEN RAISE EXCEPTION 'risk_joint_input'; END IF;
 IF jsonb_typeof(joint) IS DISTINCT FROM 'object' OR joint-ARRAY['convention','scenarios','derivatives']<>'{}'::jsonb
  OR joint->>'convention' IS DISTINCT FROM 'portfolio_joint_risk_v1' OR request->'bumps' IS DISTINCT FROM '[]'::jsonb
  OR jsonb_typeof(request->'stress') IS DISTINCT FROM 'array' OR jsonb_array_length(request->'stress')>16
 THEN RAISE EXCEPTION 'risk_joint_input';END IF;
 named=NULLIF(joint->'scenarios','null'::jsonb);derivatives=NULLIF(joint->'derivatives','null'::jsonb);
 IF(named IS NULL)=(derivatives IS NULL) THEN RAISE EXCEPTION 'risk_joint_input';END IF;
 IF named IS NOT NULL THEN
  IF jsonb_typeof(named) IS DISTINCT FROM 'object' OR named-ARRAY['id','version','convention','scenarios']<>'{}'::jsonb
   OR jsonb_typeof(named->'id') IS DISTINCT FROM 'string' OR length(btrim(named->>'id')) NOT BETWEEN 1 AND 128
   OR jsonb_typeof(named->'version') IS DISTINCT FROM 'string' OR length(btrim(named->>'version')) NOT BETWEEN 1 AND 128
   OR named->>'convention' IS DISTINCT FROM 'independent_joint_absolute_curve_scenarios_v1'
   OR jsonb_typeof(named->'scenarios') IS DISTINCT FROM 'array' OR jsonb_array_length(named->'scenarios') NOT BETWEEN 1 AND 32
  THEN RAISE EXCEPTION 'risk_joint_input';END IF;
  FOR sample IN SELECT value FROM jsonb_array_elements(named->'scenarios') LOOP
   IF sample ? 'volatility' THEN
    IF jsonb_typeof(sample->'volatility') IS DISTINCT FROM 'array' THEN RAISE EXCEPTION 'risk_joint_input';END IF;
    IF jsonb_array_length(sample->'volatility')>16
     OR EXISTS(SELECT 1 FROM jsonb_array_elements(sample->'volatility') v WHERE jsonb_typeof(v)<>'object')
    THEN RAISE EXCEPTION 'risk_joint_input';END IF;
    IF EXISTS(SELECT 1 FROM jsonb_array_elements(sample->'volatility') v WHERE v-ARRAY['inputId','size','convention']<>'{}'::jsonb
      OR jsonb_typeof(v->'inputId') IS DISTINCT FROM 'string'
      OR v->>'inputId' !~* '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$'
      OR (v->>'inputId')::uuid='00000000-0000-0000-0000-000000000000'::uuid
      OR jsonb_typeof(v->'convention') IS DISTINCT FROM 'string'
      OR v->>'convention' NOT IN('absolute_annualized_volatility_parent_additive_v1','relative_annualized_volatility_parent_multiplicative_v1')
      OR jsonb_typeof(v->'size') IS DISTINCT FROM 'string'
      OR v->>'size' !~ '^-?(0|[1-9][0-9]{0,23})(\.[0-9]{1,18})?$' OR (v->>'size')::numeric=0
      OR v->>'convention'='relative_annualized_volatility_parent_multiplicative_v1' AND (v->>'size')::numeric<=-1)
     OR (SELECT count(*)<>count(DISTINCT (v->>'inputId')::uuid) FROM jsonb_array_elements(sample->'volatility') v)
    THEN RAISE EXCEPTION 'risk_joint_input';END IF;
   END IF;
   IF jsonb_typeof(sample) IS DISTINCT FROM 'object' OR sample-ARRAY['id','label','shifts','volatility']<>'{}'::jsonb
    OR jsonb_typeof(sample->'id') IS DISTINCT FROM 'string' OR length(btrim(sample->>'id')) NOT BETWEEN 1 AND 128
    OR jsonb_typeof(sample->'label') IS DISTINCT FROM 'string' OR length(btrim(sample->>'label')) NOT BETWEEN 1 AND 160
    OR jsonb_typeof(sample->'shifts') IS DISTINCT FROM 'array' OR jsonb_array_length(sample->'shifts')+coalesce(jsonb_array_length(sample->'volatility'),0) NOT BETWEEN 1 AND 16
    OR(SELECT count(*)<>count(DISTINCT jsonb_strip_nulls(value->'factor')) FROM jsonb_array_elements(sample->'shifts'))
   THEN RAISE EXCEPTION 'risk_joint_input';END IF;
  END LOOP;
  IF(SELECT count(*)<>count(DISTINCT value->>'id') FROM jsonb_array_elements(named->'scenarios')) THEN RAISE EXCEPTION 'risk_joint_input';END IF;
  SELECT coalesce(jsonb_agg(shift),'[]'::jsonb) INTO shifts FROM jsonb_array_elements(named->'scenarios') s CROSS JOIN LATERAL jsonb_array_elements(s->'shifts') shift;
  RETURN jsonb_build_object('bumps','[]'::jsonb,'stress',shifts||(request->'stress'),'volatilityBumps','[]'::jsonb,'volatilityStress',vol_stress);
 END IF;
 IF jsonb_typeof(derivatives) IS DISTINCT FROM 'object' OR derivatives-ARRAY['convention','axes','mixed']<>'{}'::jsonb
  OR derivatives->>'convention' IS DISTINCT FROM 'exact_central_half_nominal_double_v1'
  OR jsonb_typeof(derivatives->'axes') IS DISTINCT FROM 'array' OR jsonb_array_length(derivatives->'axes') NOT BETWEEN 1 AND 16
  OR jsonb_typeof(derivatives->'mixed') IS DISTINCT FROM 'array' OR jsonb_array_length(derivatives->'mixed')>16
 THEN RAISE EXCEPTION 'risk_joint_input';END IF;
 FOR axis IN SELECT value FROM jsonb_array_elements(derivatives->'axes') LOOP
  IF jsonb_typeof(axis) IS DISTINCT FROM 'object' OR axis-ARRAY['id','bump','deltaTolerance','gammaTolerance']<>'{}'::jsonb
   OR jsonb_typeof(axis->'id') IS DISTINCT FROM 'string' OR length(btrim(axis->>'id')) NOT BETWEEN 1 AND 128
   OR jsonb_typeof(axis->'bump') IS DISTINCT FROM 'object'
  THEN RAISE EXCEPTION 'risk_joint_input';END IF;
  IF jsonb_typeof(axis#>'{bump,size}') IS DISTINCT FROM 'string' THEN RAISE EXCEPTION 'risk_joint_input';END IF;
  amount=(axis#>>'{bump,size}')::numeric;
  IF amount IN('NaN'::numeric,'Infinity'::numeric,'-Infinity'::numeric) OR amount<=0 OR amount*2>=1e24
   OR amount*1e18<>trunc(amount*1e18) OR mod(amount*1e18,2)<>0 THEN RAISE EXCEPTION 'risk_joint_input';END IF;
 END LOOP;
 IF(SELECT count(*)<>count(DISTINCT value->>'id') FROM jsonb_array_elements(derivatives->'axes')) THEN RAISE EXCEPTION 'risk_joint_input';END IF;
 FOR pair IN SELECT value FROM jsonb_array_elements(derivatives->'mixed') LOOP
  IF jsonb_typeof(pair) IS DISTINCT FROM 'object' OR pair-ARRAY['id','firstAxis','secondAxis','tolerance']<>'{}'::jsonb
   OR jsonb_typeof(pair->'id') IS DISTINCT FROM 'string' OR length(btrim(pair->>'id')) NOT BETWEEN 1 AND 128
   OR pair->>'firstAxis' IS NOT DISTINCT FROM pair->>'secondAxis'
   OR(SELECT count(*) FROM jsonb_array_elements(derivatives->'axes') a WHERE a->>'id'=pair->>'firstAxis')<>1
   OR(SELECT count(*) FROM jsonb_array_elements(derivatives->'axes') a WHERE a->>'id'=pair->>'secondAxis')<>1
  THEN RAISE EXCEPTION 'risk_joint_input';END IF;
 END LOOP;
 IF(SELECT count(*)<>count(DISTINCT value->>'id') FROM jsonb_array_elements(derivatives->'mixed')) OR EXISTS(
  SELECT 1 FROM jsonb_array_elements(derivatives->'mixed') p GROUP BY least(p->>'firstAxis',p->>'secondAxis'),greatest(p->>'firstAxis',p->>'secondAxis') HAVING count(*)>1)
 THEN RAISE EXCEPTION 'risk_joint_input';END IF;
 FOR tolerance IN
  SELECT a->'deltaTolerance' FROM jsonb_array_elements(derivatives->'axes') a
  UNION ALL SELECT a->'gammaTolerance' FROM jsonb_array_elements(derivatives->'axes') a
  UNION ALL SELECT p->'tolerance' FROM jsonb_array_elements(derivatives->'mixed') p
 LOOP
  IF jsonb_typeof(tolerance) IS DISTINCT FROM 'object' OR tolerance-ARRAY['absolute','relative']<>'{}'::jsonb THEN RAISE EXCEPTION 'risk_joint_input';END IF;
  FOREACH field IN ARRAY ARRAY['absolute','relative'] LOOP
   IF jsonb_typeof(tolerance->field) IS DISTINCT FROM 'string' THEN RAISE EXCEPTION 'risk_joint_input';END IF;
   amount=(tolerance->>field)::numeric;
   IF amount IN('NaN'::numeric,'Infinity'::numeric,'-Infinity'::numeric) OR amount<0 OR amount>=1e24 OR scale(amount)>18 THEN RAISE EXCEPTION 'risk_joint_input';END IF;
  END LOOP;
 END LOOP;
 SELECT jsonb_agg(a->'bump') INTO bumps FROM jsonb_array_elements(derivatives->'axes') a;
 RETURN jsonb_build_object('bumps',bumps,'stress',request->'stress','volatilityBumps','[]'::jsonb,'volatilityStress',vol_stress);
EXCEPTION WHEN invalid_text_representation OR numeric_value_out_of_range THEN
 RAISE EXCEPTION 'risk_axis_input';
END$function$;

-- 4. Update risk.retain_axes to allow volatility-only sensitivity runs (empty curve bumps & scenarioAxes when volatilityBumps is nonempty).
DO $patch_retain_axes$
DECLARE body text; needle text; replacement text;
BEGIN
 body=pg_get_functiondef('risk.retain_axes(risk.jobs,jsonb)'::regprocedure);
 needle=$old$ IF jsonb_typeof(axes) IS DISTINCT FROM 'array' OR jsonb_array_length(axes) NOT BETWEEN (CASE WHEN job.request#>>'{economic,policy,implementation}'='economic_lifecycle_no_variable_factors_v1'
     OR jsonb_typeof(job.request#>'{joint,scenarios}')='object'
      AND commands->'bumps'='[]'::jsonb AND commands->'stress'='[]'::jsonb THEN 0 ELSE 1 END) AND 4112
  OR jsonb_typeof(commands->'bumps') IS DISTINCT FROM 'array' OR jsonb_array_length(commands->'bumps') NOT BETWEEN (CASE WHEN jsonb_typeof(job.request->'economic')='object' OR jsonb_typeof(job.request->'joint')='object' OR jsonb_typeof(job.request->'historical')='object' OR jsonb_typeof(job.request->'monteCarlo')='object' THEN 0 ELSE 1 END) AND 4096
  OR jsonb_typeof(commands->'stress') IS DISTINCT FROM 'array' OR jsonb_array_length(commands->'stress')>(CASE WHEN jsonb_typeof(job.request->'joint')='object' THEN 528 ELSE 16 END)
 THEN RAISE EXCEPTION 'risk_axis_input';END IF;$old$;
 replacement=$new$ IF jsonb_typeof(axes) IS DISTINCT FROM 'array' OR jsonb_array_length(axes) NOT BETWEEN (CASE WHEN job.request#>>'{economic,policy,implementation}'='economic_lifecycle_no_variable_factors_v1'
     OR (jsonb_typeof(job.request#>'{joint,scenarios}')='object' OR jsonb_array_length(coalesce(commands->'volatilityBumps','[]'::jsonb))>0)
      AND commands->'bumps'='[]'::jsonb AND commands->'stress'='[]'::jsonb THEN 0 ELSE 1 END) AND 4112
  OR jsonb_typeof(commands->'bumps') IS DISTINCT FROM 'array'
  OR jsonb_array_length(commands->'bumps') NOT BETWEEN (CASE WHEN jsonb_typeof(job.request->'economic')='object' OR jsonb_typeof(job.request->'joint')='object' OR jsonb_typeof(job.request->'historical')='object' OR jsonb_typeof(job.request->'monteCarlo')='object' OR jsonb_array_length(coalesce(commands->'volatilityBumps','[]'::jsonb))>0 THEN 0 ELSE 1 END) AND 4096
  OR jsonb_array_length(commands->'bumps')+jsonb_array_length(coalesce(commands->'volatilityBumps','[]'::jsonb))>4096
  OR jsonb_typeof(commands->'stress') IS DISTINCT FROM 'array' OR jsonb_array_length(commands->'stress')>(CASE WHEN jsonb_typeof(job.request->'joint')='object' THEN 528 ELSE 16 END)
 THEN RAISE EXCEPTION 'risk_axis_input';END IF;$new$;
 IF position(needle IN body)=0 THEN RAISE EXCEPTION 'vol_surface_shocks_upgrade: missing clause in retain_axes'; END IF;
 EXECUTE replace(body,needle,replacement);
END$patch_retain_axes$;

-- 5. Update risk.retain_vol_surfaces() trigger to refuse surface shocks outside vol_surface_bound_v1
-- and enforce that every volatilityBump / volatilityStress target matches a pinned row in risk.job_vol_surfaces.
CREATE OR REPLACE FUNCTION risk.retain_vol_surfaces() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE policy text;entries jsonb;entry jsonb;ordinal integer;req_solver text;
 def_rev uuid;p ref_data.futures_option_products;bind_id uuid;bind_rev integer;def_id uuid;def_ver integer;surf_id uuid;
 active_bind market_data.vol_surface_bindings;sdef market_data.vol_surface_definition_versions;surf trading.vol_surface_revisions;
 source_frame jsonb;cut security.operation_read_coordinates;
 vol_bumps jsonb;vol_stress jsonb;has_vol_shocks boolean;shock_item jsonb;
BEGIN
 IF NEW.request->>'convention' IS DISTINCT FROM 'portfolio_instrument_repricing_v1' THEN RETURN NEW; END IF;
 vol_bumps=NULLIF(NEW.request->'volatilityBumps','null'::jsonb);
 vol_stress=NULLIF(NEW.request->'volatilityStress','null'::jsonb);
 IF vol_bumps IS NOT NULL AND jsonb_typeof(vol_bumps) IS DISTINCT FROM 'array'
  OR vol_stress IS NOT NULL AND jsonb_typeof(vol_stress) IS DISTINCT FROM 'array'
 THEN RAISE EXCEPTION 'risk_axis_input'; END IF;
 has_vol_shocks=coalesce(jsonb_array_length(vol_bumps),0)>0 OR coalesce(jsonb_array_length(vol_stress),0)>0;
 policy=NEW.request#>>'{pricingPolicy,futuresOptions,scenarioPolicy}';
 IF policy IS DISTINCT FROM 'vol_surface_bound_v1' THEN
  IF has_vol_shocks THEN RAISE EXCEPTION 'vol_surface_shock_policy'; END IF;
  IF NEW.frame ? 'volSurfaceBindings' AND NEW.frame->'volSurfaceBindings'<>'null'::jsonb
  THEN RAISE EXCEPTION 'risk_job_input'; END IF;
  RETURN NEW;
 END IF;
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
  SELECT * INTO surf FROM trading.vol_surface_revisions r
   WHERE(r.catalog_id,r.id)=(NEW.catalog_id,surf_id)
    AND(r.definition_revision_id,r.reference_catalog_id,r.reference_revision_id,r.product_code,r.effective_on,r.model_id,r.solver_policy,r.valuation_at)
     =(def_rev,p.catalog_id,p.revision_id,p.code,cut.effective_on,sdef.model_id,sdef.solver_policy,NEW.valuation_at)
    AND r.close_id IS NOT DISTINCT FROM (source_frame->>'originCloseId')::uuid
    AND(r.surface_definition_id,r.surface_definition_version)=(def_id,def_ver)
    AND security.trading_visible(r.catalog_id,r.publication_order,r.effective_on::timestamp AT TIME ZONE 'UTC');
  IF NOT FOUND THEN RAISE EXCEPTION 'vol_surface_missing'; END IF;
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

-- 6. Count volatilityBumps alongside curve bumps in risk.summary_inline_report so vol-only and mixed jobs report accurate shock counts.
CREATE OR REPLACE FUNCTION risk.summary_inline_report(job risk.jobs)
 RETURNS jsonb
 LANGUAGE sql
 SET search_path TO 'pg_catalog'
AS $function$
 SELECT risk.summary_pre_economic_lifecycle(job)
 ||CASE WHEN jsonb_typeof(job.request->'volatilityBumps')='array' AND jsonb_array_length(job.request->'volatilityBumps')>0
  THEN jsonb_build_object('shocks',jsonb_array_length(job.request->'bumps')+jsonb_array_length(job.request->'volatilityBumps'))
  ELSE '{}'::jsonb END
 ||CASE WHEN jsonb_typeof(job.request->'economic')='object'
 THEN jsonb_build_object('kind','economic_lifecycle','historyId',job.frame#>'{factorHistory,expectedManifestId}',
  'confidence',job.request#>'{economic,policy,confidence}','economicMethod',job.request#>'{economic,policy,implementation}',
  'scenarioCount',job.request#>'{economic,simulation,paths}') ELSE '{}'::jsonb END;
$function$;

COMMIT;
