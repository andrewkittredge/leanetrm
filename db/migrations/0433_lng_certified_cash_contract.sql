-- A separately selected certified-cargo contract; legacy cargo rows stay original.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
DO $guard$DECLARE expected record;helper pg_proc;BEGIN
 FOR expected IN SELECT * FROM(VALUES
 ('security.book_physical_lng(uuid,jsonb,timestamp with time zone)','4058805b09a90db861b7d5b0a666919f',true,'v',ARRAY['search_path=pg_catalog','jit=off'],
  ARRAY['openetrm_runtime=X/openetrm_security_owner','openetrm_security_owner=X/openetrm_security_owner']),
 ('trading.require_lng_program_shape(uuid,uuid,integer,jsonb,market_data.lng_valuation_assignments)','87b8d8832bf054f6102ed6a043006886',true,'v',ARRAY['search_path=pg_catalog','jit=off'],
  ARRAY['openetrm_security_owner=X/openetrm_security_owner']),
 ('trading.request_side_calendar_policy(jsonb,integer)','a4a6ddfba4560a180773d305ac3fa015',false,'i',ARRAY['search_path=pg_catalog'],
  ARRAY['openetrm_security_owner=X/openetrm_security_owner'])
 )v(signature,hash,definer,volatility,configuration,privileges) LOOP
  SELECT * INTO STRICT helper FROM pg_proc WHERE oid=expected.signature::regprocedure;
  IF md5(helper.prosrc)<>expected.hash OR pg_get_userbyid(helper.proowner)<>'openetrm_security_owner'
   OR helper.prosecdef IS DISTINCT FROM expected.definer OR helper.proisstrict OR helper.proleakproof OR helper.proparallel<>'u'
   OR helper.provolatile::text<>expected.volatility OR helper.proconfig IS DISTINCT FROM expected.configuration
   OR (SELECT array_agg(a::text ORDER BY a::text) FROM unnest(helper.proacl) a) IS DISTINCT FROM expected.privileges
  THEN RAISE EXCEPTION 'lng_certified_contract_upgrade: unexpected helper %',expected.signature;END IF;
 END LOOP;
END$guard$;

ALTER TABLE trading.lng_memberships DROP CONSTRAINT lng_memberships_slot_check;
ALTER TABLE trading.lng_memberships ADD CONSTRAINT lng_memberships_slot_check CHECK(slot BETWEEN 0 AND 3);
CREATE TABLE trading.lng_cash_contracts(
 catalog_id uuid NOT NULL,instrument_id uuid NOT NULL,
 profile text NOT NULL CHECK(profile='fixed_certified_cargo_cash_v1'),
 billable_stage text NOT NULL CHECK(billable_stage IN('load','discharge')),
 quantity_policy text NOT NULL CHECK(quantity_policy='full_cargo_certified_energy_v1'),
 due_policy text NOT NULL CHECK(due_policy='explicit_due_instant_v1'),
 correction_due_policy text NOT NULL CHECK(correction_due_policy='explicit_per_determination_v1'),
 rounding_policy text NOT NULL CHECK(rounding_policy='currency_minor_units_to_even_v1'),
 title_clause text NOT NULL CHECK(title_clause IN('load','discharge')),
 risk_clause text NOT NULL CHECK(risk_clause IN('load','discharge')),
 forecast_energy ref_data.exact_number NOT NULL CHECK(forecast_energy>0),
 PRIMARY KEY(catalog_id,instrument_id),
 FOREIGN KEY(catalog_id,instrument_id) REFERENCES trading.lng_instruments(catalog_id,instrument_id)
);
CREATE TABLE trading.lng_fee_terms(
 catalog_id uuid NOT NULL,instrument_id uuid NOT NULL,slot integer NOT NULL CHECK(slot IN(2,3)),side_id uuid NOT NULL,
 role text NOT NULL,basis text NOT NULL,stage text NOT NULL CHECK(stage IN('load','discharge')),
 amount ref_data.exact_number NOT NULL CHECK(abs(amount)<1e12),
 direction integer NOT NULL CHECK(direction IN(-1,1)),payment_at ref_data.instant NOT NULL,
 PRIMARY KEY(catalog_id,instrument_id,slot),UNIQUE(catalog_id,instrument_id,role),
 CHECK((role,basis) IN(('freight','fixed_per_cargo'),('handling','certified_energy'))),
 FOREIGN KEY(catalog_id,instrument_id) REFERENCES trading.lng_cash_contracts(catalog_id,instrument_id),
 FOREIGN KEY(catalog_id,instrument_id,slot,side_id) REFERENCES trading.lng_memberships(catalog_id,instrument_id,slot,side_id)
);
DO $$DECLARE relation text;BEGIN
 FOREACH relation IN ARRAY ARRAY['lng_cash_contracts','lng_fee_terms'] LOOP
  EXECUTE format('ALTER TABLE trading.%I ENABLE ROW LEVEL SECURITY',relation);
  EXECUTE format('ALTER TABLE trading.%I FORCE ROW LEVEL SECURITY',relation);
  EXECUTE format('CREATE POLICY owner_access ON trading.%I TO openetrm_security_owner USING(true) WITH CHECK(true)',relation);
  EXECUTE format('GRANT SELECT,INSERT ON trading.%I TO openetrm_security_owner',relation);
  EXECUTE format('CREATE TRIGGER immutable_record BEFORE UPDATE OR DELETE ON trading.%I FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt()',relation);
 END LOOP;
END$$;

CREATE FUNCTION trading.guard_lng_cash_contract_publication() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 IF NOT EXISTS(SELECT 1 FROM trading.lng_instruments i JOIN trading.publications p USING(catalog_id,publication_order)
  WHERE(i.catalog_id,i.instrument_id)=(NEW.catalog_id,NEW.instrument_id) AND p.publication_xid=pg_current_xact_id())
 THEN RAISE EXCEPTION 'lng_cash_contract_publication';END IF;
 RETURN NULL;
END$$;
ALTER FUNCTION trading.guard_lng_cash_contract_publication() OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION trading.guard_lng_cash_contract_publication() FROM PUBLIC;
CREATE CONSTRAINT TRIGGER original_publication AFTER INSERT ON trading.lng_cash_contracts
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION trading.guard_lng_cash_contract_publication();
CREATE CONSTRAINT TRIGGER original_publication AFTER INSERT ON trading.lng_fee_terms
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION trading.guard_lng_cash_contract_publication();

CREATE FUNCTION trading.require_lng_certified_cash(body jsonb,assignment market_data.lng_valuation_assignments) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE cash jsonb=body->'certifiedCash';fee jsonb;roles text[]=ARRAY[]::text[];payment timestamptz;BEGIN
 IF jsonb_typeof(cash) IS DISTINCT FROM 'object' OR NOT cash?&ARRAY['billableStage','quantityPolicy','duePolicy','correctionDuePolicy','roundingPolicy','titleClause','riskClause','fees']
  OR cash-ARRAY['billableStage','quantityPolicy','duePolicy','correctionDuePolicy','roundingPolicy','titleClause','riskClause','fees']<>'{}'::jsonb
  OR coalesce(cash->>'billableStage','') NOT IN('load','discharge') OR coalesce(cash->>'titleClause','') NOT IN('load','discharge')
  OR coalesce(cash->>'riskClause','') NOT IN('load','discharge') OR cash->>'quantityPolicy' IS DISTINCT FROM 'full_cargo_certified_energy_v1'
  OR cash->>'duePolicy' IS DISTINCT FROM 'explicit_due_instant_v1' OR cash->>'correctionDuePolicy' IS DISTINCT FROM 'explicit_per_determination_v1'
  OR cash->>'roundingPolicy' IS DISTINCT FROM 'currency_minor_units_to_even_v1' OR jsonb_typeof(cash->'fees') IS DISTINCT FROM 'array'
 THEN RAISE EXCEPTION 'lng_cash_contract';END IF;
 IF jsonb_array_length(cash->'fees')>2 OR NOT EXISTS(
  SELECT 1 FROM market_data.curves c JOIN ref_data.quote_specifications q ON(q.catalog_id,q.revision_id,q.code)=(c.reference_catalog_id,c.reference_revision_id,c.quote_code)
  WHERE(c.catalog_id,c.revision_id,c.code)=(assignment.catalog_id,assignment.revision_id,assignment.curve_code) AND q.multiplier=1)
 THEN RAISE EXCEPTION 'lng_cash_contract';END IF;
 FOR fee IN SELECT value FROM jsonb_array_elements(cash->'fees') LOOP
  IF jsonb_typeof(fee) IS DISTINCT FROM 'object' OR NOT fee?&ARRAY['role','stage','basis','amount','direction','paymentAt','calendarPolicy']
   OR fee-ARRAY['role','stage','basis','amount','direction','paymentAt','calendarPolicy']<>'{}'::jsonb
   OR (coalesce(fee->>'role',''),coalesce(fee->>'basis','')) NOT IN(('freight','fixed_per_cargo'),('handling','certified_energy'))
   OR coalesce(fee->>'stage','') NOT IN('load','discharge') OR coalesce(fee->>'direction','') NOT IN('pay','receive')
   OR fee->>'role'=ANY(roles) OR jsonb_typeof(fee->'calendarPolicy') IS DISTINCT FROM 'object'
   OR coalesce(fee->>'amount','') !~ '^-?(0|[1-9][0-9]*)(\.[0-9]{1,18})?$' OR length(fee->>'amount')>45
   OR coalesce(fee->>'paymentAt','') !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]{1,6}|\.[0-9]{6}0)?(Z|\+00:00)$'
  THEN RAISE EXCEPTION 'lng_cash_contract';END IF;
  payment=(fee->>'paymentAt')::timestamptz;
  IF abs((fee->>'amount')::numeric)>=1e12 OR payment<'2000-01-01Z'::timestamptz OR payment>='2100-01-01Z'::timestamptz
   OR(payment AT TIME ZONE 'UTC')::date<((body->>'dischargeTo')::timestamptz AT TIME ZONE 'UTC')::date
  THEN RAISE EXCEPTION 'lng_cash_contract';END IF;
  roles=array_append(roles,fee->>'role');
 END LOOP;
END$$;
ALTER FUNCTION trading.require_lng_certified_cash(jsonb,market_data.lng_valuation_assignments) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION trading.require_lng_certified_cash(jsonb,market_data.lng_valuation_assignments) FROM PUBLIC;

DO $change$DECLARE source text;BEGIN
 source=pg_get_functiondef('trading.request_side_calendar_policy(jsonb,integer)'::regprocedure);
 source=replace(source,$old$  selected=command->(CASE slot_number WHEN 0 THEN 'deliveryCalendarPolicy' WHEN 1 THEN 'considerationCalendarPolicy' WHEN 2 THEN 'feeCalendarPolicy' END);$old$,
 $new$  IF command->>'profile'='fixed_certified_cargo_cash_v1' AND slot_number>=2 THEN
   selected=command#>ARRAY['certifiedCash','fees',(slot_number-2)::text,'calendarPolicy'];
  ELSE selected=command->(CASE slot_number WHEN 0 THEN 'deliveryCalendarPolicy' WHEN 1 THEN 'considerationCalendarPolicy' WHEN 2 THEN 'feeCalendarPolicy' END);END IF;$new$);
 EXECUTE source;
 source=pg_get_functiondef('security.book_physical_lng(uuid,jsonb,timestamptz)'::regprocedure);
 source=replace(source,$old$original numeric; energy numeric;$old$,$new$fee jsonb;cash jsonb;original numeric; energy numeric;$new$);
 source=replace(source,$old$ body-ARRAY['snapshotId'$old$,$new$ body-ARRAY['certifiedCash','snapshotId'$new$);
 source=replace(source,$old$body->>'profile' IS DISTINCT FROM 'fixed_gross_discharge_energy_v1'$old$,
  $new$coalesce(body->>'profile','') NOT IN('fixed_gross_discharge_energy_v1','fixed_certified_cargo_cash_v1')$new$);
 source=replace(source,$old$ IF energy<=0 OR energy>=1e24 THEN RAISE EXCEPTION 'lng_quantity'; END IF;$old$,
 $new$ IF energy<=0 OR energy>=1e24 THEN RAISE EXCEPTION 'lng_quantity'; END IF;
 IF body->>'profile'='fixed_certified_cargo_cash_v1' THEN
  PERFORM trading.require_lng_certified_cash(body,assignment);cash=body->'certifiedCash';
 ELSIF body?'certifiedCash' THEN RAISE EXCEPTION 'lng_cash_contract';END IF;$new$);
 source=replace(source,$old$=(catalog,operation))<>2 OR$old$,
  $new$=(catalog,operation))<>(2+CASE WHEN cash IS NULL THEN 0 ELSE jsonb_array_length(cash->'fees') END) OR$new$);
 source=replace(source,$old$  PERFORM trading.require_lng_program_shape(catalog,item.schedule_id,item.slot,body,assignment);$old$,
 $new$  IF item.slot>=2 THEN
   fee=cash->'fees'->(item.slot-2);
   PERFORM trading.require_lng_program_shape(catalog,item.schedule_id,1,body||jsonb_build_object('fixedPrice',fee->'amount','paymentAt',fee->'paymentAt',
    'considerationCalendarPolicy',fee->'calendarPolicy'),assignment);
  ELSE PERFORM trading.require_lng_program_shape(catalog,item.schedule_id,item.slot,body,assignment);END IF;$new$);
 source=replace(source,$old$ PERFORM security.stamp_trade_booking(catalog);$old$,
 $new$ IF cash IS NOT NULL THEN
  INSERT INTO trading.lng_cash_contracts VALUES(catalog,instrument,body->>'profile',cash->>'billableStage',cash->>'quantityPolicy',
   cash->>'duePolicy',cash->>'correctionDuePolicy',cash->>'roundingPolicy',cash->>'titleClause',cash->>'riskClause',energy);
  INSERT INTO trading.lng_fee_terms SELECT catalog,instrument,m.slot,m.side_id,f.value->>'role',f.value->>'basis',f.value->>'stage',
   (f.value->>'amount')::numeric,CASE f.value->>'direction' WHEN 'pay' THEN -1 ELSE 1 END,(f.value->>'paymentAt')::timestamptz
   FROM jsonb_array_elements(cash->'fees') WITH ORDINALITY f(value,n) JOIN trading.lng_memberships m
   ON(m.catalog_id,m.instrument_id,m.slot)=(catalog,instrument,f.n+1);
 END IF;
 PERFORM security.stamp_trade_booking(catalog);$new$);
 EXECUTE source;
END$change$;
COMMIT;
