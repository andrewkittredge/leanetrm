-- D472: independently bound assessment and forecast inputs for crude cash.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
DO $guard$DECLARE expected jsonb;helper pg_proc;acl text[];BEGIN
 FOR expected IN SELECT value FROM jsonb_array_elements($helpers$[{"signature":"trading.retain_side_calendar_policy(uuid,uuid,jsonb,integer)","owner":"openetrm_security_owner","definer":false,"config":["search_path=pg_catalog"],"acl":["openetrm_security_owner=X/openetrm_security_owner"],"md5":"5e02b98ccc23615582cadf00bbad539e"},{"signature":"trading.side_schedule_parameters(text,jsonb)","owner":"@migration_owner","definer":false,"config":["search_path=pg_catalog"],"acl":[],"md5":"92ee5fb46c204ec934936db7c1dded62"},{"signature":"security.begin_side_schedule(uuid,uuid,integer,jsonb,text,uuid,integer,jsonb)","owner":"openetrm_security_owner","definer":true,"config":["search_path=pg_catalog","jit=off"],"acl":["openetrm_security_owner=X/openetrm_security_owner","openetrm_runtime=X/openetrm_security_owner"],"md5":"d2dfbe90b85081fc299f36dd84803896"},{"signature":"security.seal_side_schedule(uuid,uuid,uuid,text)","owner":"openetrm_security_owner","definer":true,"config":["search_path=pg_catalog","enable_nestloop=off","jit=off"],"acl":["openetrm_security_owner=X/openetrm_security_owner","openetrm_runtime=X/openetrm_security_owner"],"md5":"543ff0515631e7a73a72bdf0fabc6ff0"},{"signature":"trading.side_program_document(uuid,uuid)","owner":"openetrm_security_owner","definer":false,"config":["search_path=pg_catalog","enable_nestloop=off","jit=off"],"acl":["openetrm_security_owner=X/openetrm_security_owner"],"md5":"1493355d3fc787608cf23968b666aace"},{"signature":"trading.require_side_program_structure(uuid,uuid,jsonb)","owner":"openetrm_security_owner","definer":false,"config":["search_path=pg_catalog","enable_nestloop=off","jit=off"],"acl":["openetrm_security_owner=X/openetrm_security_owner"],"md5":"0f100cad1eaab39f3ffad094fd84aa4d"}]$helpers$::jsonb) LOOP
  SELECT * INTO helper FROM pg_proc WHERE oid=to_regprocedure(expected->>'signature');
  SELECT array_agg(replace(value,'@migration_owner',quote_ident(current_user)) ORDER BY replace(value,'@migration_owner',quote_ident(current_user))) INTO acl
   FROM jsonb_array_elements_text(expected->'acl');
  IF helper.oid IS NULL OR md5(helper.prosrc) IS DISTINCT FROM expected->>'md5'
   OR pg_get_userbyid(helper.proowner) IS DISTINCT FROM (CASE WHEN expected->>'owner'='@migration_owner' THEN current_user ELSE expected->>'owner' END)
   OR helper.prosecdef IS DISTINCT FROM (expected->>'definer')::boolean
   OR to_jsonb(helper.proconfig) IS DISTINCT FROM expected->'config'
   OR (SELECT array_agg(a::text ORDER BY a::text) FROM unnest(helper.proacl) a) IS DISTINCT FROM acl
  THEN RAISE EXCEPTION 'crude_assessment_upgrade: %',expected->>'signature';END IF;
 END LOOP;
END$guard$;
CREATE FUNCTION pg_temp.crude_assessment_patch(signature text,marker text,replacement text) RETURNS void
LANGUAGE plpgsql SET search_path=pg_catalog AS $patch$
DECLARE source text=pg_get_functiondef(signature::regprocedure);
BEGIN
 IF (length(source)-length(replace(source,marker,'')))/length(marker)<>1 THEN
  RAISE EXCEPTION 'crude_assessment_upgrade: unexpected patch coordinate %',signature;END IF;
 EXECUTE replace(source,marker,replacement);
END$patch$;

SELECT pg_temp.crude_assessment_patch('security.begin_side_schedule(uuid,uuid,integer,jsonb,text,uuid,integer,jsonb)',$old$'fixed','floating','power','certificate','capacity','gas','crude','lng','operating'$old$,$new$'fixed','floating','power','certificate','capacity','gas','crude','lng','operating','crude_assessment'$new$);

SELECT pg_temp.crude_assessment_patch('trading.retain_side_calendar_policy(uuid,uuid,jsonb,integer)',$old$family='floating'$old$,$new$family IN('floating','crude_assessment')$new$);

SELECT pg_temp.crude_assessment_patch('trading.side_schedule_parameters(text,jsonb)',$old$BEGIN
 keys=CASE operation$old$,$new$BEGIN
 IF operation='assessment_price' THEN
  RETURN parameters->>'implementation'='assessment_price_source_v1' AND parameters->>'expiryPolicy'='RequireLive'
   AND trading.side_schedule_parameters('contract_observation_price',jsonb_set(parameters,'{implementation}','"contract_observation_source_v1"'));
 END IF;
 keys=CASE operation$new$);

SELECT pg_temp.crude_assessment_patch('security.seal_side_schedule(uuid,uuid,uuid,text)',$old$'constant_price','price_lookup','curve_price_lookup','contract_observation_price','operating_contract_price','quantity_input'$old$,$new$'constant_price','price_lookup','curve_price_lookup','contract_observation_price','assessment_price','operating_contract_price','quantity_input'$new$);

SELECT pg_temp.crude_assessment_patch('trading.side_program_document(uuid,uuid)',$old$'price_lookup','curve_price_lookup','contract_observation_price','operating_contract_price','quantity_input'$old$,$new$'price_lookup','curve_price_lookup','contract_observation_price','assessment_price','operating_contract_price','quantity_input'$new$);

SELECT pg_temp.crude_assessment_patch('trading.require_side_program_structure(uuid,uuid,jsonb)',$old$'price_lookup','curve_price_lookup','contract_observation_price','operating_contract_price','quantity_input'$old$,$new$'price_lookup','curve_price_lookup','contract_observation_price','assessment_price','operating_contract_price','quantity_input'$new$);

SELECT pg_temp.crude_assessment_patch('security.seal_side_schedule(uuid,uuid,uuid,text)',$old$bool_and((port,kind) IN(('market','contract_price'),('quote','quote'),('settlement','settlement_source'))) sample_ports,$old$,$new$bool_and((port,kind) IN(('market','contract_price'),('quote','quote'),('settlement','settlement_source'))) sample_ports,
   bool_and((port,kind) IN(('market','contract_price'),('forecast_market','contract_price'),('quote','quote'),('settlement','settlement_source'),('forecast_settlement','settlement_source'))) assessment_ports,$new$);

SELECT pg_temp.crude_assessment_patch('security.seal_side_schedule(uuid,uuid,uuid,text)',$old$   WHEN 'contract_observation_price' THEN NOT$old$,$new$   WHEN 'assessment_price' THEN NOT(coalesce(s.n,0)=5 AND s.market_port AND s.quote_port AND s.assessment_ports)
   WHEN 'contract_observation_price' THEN NOT$new$);

SELECT pg_temp.crude_assessment_patch('security.seal_side_schedule(uuid,uuid,uuid,text)',$old$ INSERT INTO trading.side_schedule_seals(catalog_id,schedule_id,content_hash)$old$,$new$ PERFORM trading.require_assessment_sources(catalog,schedule);
 INSERT INTO trading.side_schedule_seals(catalog_id,schedule_id,content_hash)$new$);

ALTER TABLE trading.side_schedule_rows DROP CONSTRAINT side_schedule_source_output_kind;
ALTER TABLE trading.side_schedule_rows ADD CONSTRAINT side_schedule_source_output_kind CHECK ((output_kind =
CASE
    WHEN (operation = ANY (ARRAY['constant_price'::text, 'price_lookup'::text, 'curve_price_lookup'::text, 'contract_observation_price'::text, 'assessment_price'::text, 'operating_contract_price'::text, 'price_scale'::text, 'price_add'::text, 'weighted_price'::text, 'price_application'::text])) THEN 'price'::text
    WHEN (operation = ANY (ARRAY['quantity_input'::text, 'quantity_literal'::text, 'profile_quantity'::text, 'asset_capacity'::text, 'quantity_normalize'::text, 'quantity_add'::text, 'quantity_scale'::text, 'quantity_transform'::text, 'quantity_sum_cells'::text])) THEN 'quantity'::text
    WHEN (operation = 'discount'::text) THEN 'factor'::text
    WHEN (operation = ANY (ARRAY['amount'::text, 'pv'::text, 'sum'::text, 'sum_cells'::text, 'output_guard'::text])) THEN 'money'::text
    ELSE NULL::text
END));

-- Source ports already carry exact-version foreign keys. This guard binds those
-- independently valid objects to one qualified actual/forecast price pair.
CREATE FUNCTION trading.require_assessment_sources(catalog uuid,schedule uuid) RETURNS void
LANGUAGE plpgsql SET search_path=pg_catalog SET jit=off AS $$
DECLARE family text;count_rows integer;row trading.side_schedule_rows;market trading.side_schedule_bindings;
 source trading.side_schedule_bindings;quote_binding trading.side_schedule_bindings;
 contract market_data.contracts;curve market_data.curves;series market_data.series;quote ref_data.quote_specifications;
 prefix text;previous_day date;expected_ordinal integer=0;actual_key jsonb;selected_key jsonb;
BEGIN
 SELECT s.family INTO STRICT family FROM trading.side_schedules h JOIN trading.sides s ON(s.catalog_id,s.id)=(h.catalog_id,h.side_id)
  WHERE(h.catalog_id,h.id)=(catalog,schedule);
 SELECT count(*) INTO count_rows FROM trading.side_schedule_rows WHERE(catalog_id,schedule_id,operation)=(catalog,schedule,'assessment_price');
 IF count_rows=0 AND family<>'crude_assessment' THEN RETURN;END IF;
 IF family<>'crude_assessment' OR count_rows NOT BETWEEN 1 AND 31 OR EXISTS(SELECT 1 FROM trading.side_schedule_ports WHERE(catalog_id,schedule_id)=(catalog,schedule))
 THEN RAISE EXCEPTION 'assessment_price_source';END IF;
 FOR row IN SELECT * FROM trading.side_schedule_rows WHERE(catalog_id,schedule_id,operation)=(catalog,schedule,'assessment_price') ORDER BY ordinal LOOP
  IF row.observation_to<>row.observation_from+1 OR row.observation_from IS NULL OR row.grid_ordinal IS NOT NULL OR
   (row.parameters->>'observationOrdinal')::integer<>expected_ordinal OR previous_day>=row.observation_from
  THEN RAISE EXCEPTION 'assessment_price_source';END IF;
  expected_ordinal=expected_ordinal+1;previous_day=row.observation_from;
  SELECT * INTO STRICT quote_binding FROM trading.side_schedule_bindings WHERE(catalog_id,schedule_id,row_ordinal,port,kind)=(catalog,schedule,row.ordinal,'quote','quote');
  SELECT * INTO STRICT quote FROM ref_data.quote_specifications WHERE(catalog_id,revision_id,code)=(quote_binding.reference_catalog_id,quote_binding.reference_revision_id,quote_binding.quote_code);
  IF quote.kind<>'outright' OR quote.multiplier<>1 OR
   (row.unit_catalog_id,row.unit_revision_id,row.unit_code,row.currency_catalog_id,row.currency_revision_id,row.currency_code,row.quote_multiplier)
    IS DISTINCT FROM(quote.catalog_id,quote.revision_id,quote.quantity_code,quote.catalog_id,quote.revision_id,quote.currency_code,quote.multiplier)
  THEN RAISE EXCEPTION 'assessment_price_source';END IF;
  FOREACH prefix IN ARRAY ARRAY['','forecast_'] LOOP
   SELECT * INTO STRICT market FROM trading.side_schedule_bindings WHERE(catalog_id,schedule_id,row_ordinal,port,kind)=(catalog,schedule,row.ordinal,prefix||'market','contract_price');
   SELECT * INTO STRICT source FROM trading.side_schedule_bindings WHERE(catalog_id,schedule_id,row_ordinal,port,kind)=(catalog,schedule,row.ordinal,prefix||'settlement','settlement_source');
   SELECT * INTO STRICT contract FROM market_data.contracts WHERE(catalog_id,revision_id,id)=(market.source_catalog_id,market.definition_revision_id,market.contract_id);
   SELECT * INTO STRICT curve FROM market_data.curves WHERE(catalog_id,revision_id,code)=(market.source_catalog_id,market.definition_revision_id,market.curve_code);
   SELECT * INTO STRICT series FROM market_data.series WHERE(catalog_id,revision_id,id)=(source.source_catalog_id,source.definition_revision_id,source.series_id);
   IF contract.kind<>'forward' OR EXISTS(SELECT 1 FROM market_data.contract_intervals ci WHERE(ci.catalog_id,ci.revision_id,ci.contract_id)=(contract.catalog_id,contract.revision_id,contract.id)) OR
    (row.parameters->>'sampleAt')::timestamptz>=contract.expiry_at OR
    (series.catalog_id,series.revision_id,series.contract_id,series.quote_code) IS DISTINCT FROM(market.source_catalog_id,market.definition_revision_id,market.contract_id,quote.code) OR
    (source.reference_catalog_id,source.reference_revision_id) IS DISTINCT FROM(quote.catalog_id,quote.revision_id) OR
    (curve.reference_catalog_id,curve.reference_revision_id,curve.quote_code,curve.rule,curve.direct_source_code)
      IS DISTINCT FROM(quote.catalog_id,quote.revision_id,quote.code,'direct',source.source_code) OR
    source.coordinate NOT IN('TraderMark','DailySettlement') OR
    curve.direct_role IS DISTINCT FROM (CASE source.coordinate WHEN 'TraderMark' THEN 'trader_mark' WHEN 'DailySettlement' THEN 'daily_settlement' END)
   THEN RAISE EXCEPTION 'assessment_price_source';END IF;
   IF prefix='' THEN
    selected_key=jsonb_build_array(market.source_catalog_id,market.definition_revision_id,market.curve_code,market.contract_id,
      source.source_catalog_id,source.definition_revision_id,source.series_id,source.reference_catalog_id,source.reference_revision_id,source.source_code,source.coordinate,
      quote.catalog_id,quote.revision_id,quote.code);
    IF actual_key IS NOT NULL AND actual_key<>selected_key THEN RAISE EXCEPTION 'assessment_price_source';END IF;
    actual_key=selected_key;
   END IF;
  END LOOP;
 END LOOP;
END$$;
ALTER FUNCTION trading.require_assessment_sources(uuid,uuid) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION trading.require_assessment_sources(uuid,uuid) FROM PUBLIC;
COMMIT;
