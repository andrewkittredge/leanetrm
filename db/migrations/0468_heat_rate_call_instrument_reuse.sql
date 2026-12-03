-- D516: Heat-rate call option economic equivalence and unit-instrument reuse.
-- Strips with identical canonical economic terms and retained exercises reuse one
-- instrument_id across books, parties and quantities while keeping per-trade binding_id
-- and exact trade-fact idempotency (D238). Legacy rows remain immutable with NULL
-- binding_id/trade_facts and fall back via coalesce(binding_id, instrument_id).
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch WHERE id=true FOR UPDATE;

DO $guard$DECLARE target record;definition text;BEGIN
 IF NOT EXISTS(SELECT 1 FROM pg_constraint WHERE conrelid='trading.heat_rate_call_trade_revisions'::regclass
   AND conname='heat_rate_call_trade_revisions_catalog_id_instrument_id_key'
   AND contype='u' AND pg_get_constraintdef(oid)='UNIQUE (catalog_id, instrument_id)')
 THEN RAISE EXCEPTION 'heat_rate_call_reuse_upgrade: unexpected instrument uniqueness constraint' USING ERRCODE='55000';END IF;
 FOR target IN SELECT * FROM(VALUES
  ('security.book_heat_rate_call(uuid,jsonb,jsonb,timestamp with time zone)','d8696973617716e177e151966b0bf095f4b28290a8e8ff2adba5eb624cb7add4'),
  ('security.heat_rate_call_position_scope(uuid,uuid[],uuid[],uuid[])','3f4a839fd8ee9d20de7c8b96c95713518e4949af35590029ac74c158fa457891'),
  ('security.read_heat_rate_call_positions(uuid,uuid[],uuid[],uuid[])','75025ce1068736a615ac2b61413b6d47a314d88014cf8a07052b97f578cc9309')
 )v(signature,hash) LOOP
  definition=pg_get_functiondef(to_regprocedure(target.signature));
  IF definition IS NULL OR encode(sha256(convert_to(definition,'UTF8')),'hex')<>target.hash
  THEN RAISE EXCEPTION 'heat_rate_call_reuse_upgrade: unexpected %',target.signature USING ERRCODE='55000';END IF;
 END LOOP;
END$guard$;

-- Canonical UTC-normalized exercise list so legacy rows and post-0468 rows compare
-- identically regardless of session TimeZone.
CREATE FUNCTION trading.heat_rate_call_canonical_exercises(exercises jsonb) RETURNS jsonb
 LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT coalesce(jsonb_agg(jsonb_build_object(
  'ordinal',(e->>'ordinal')::integer,
  'deliveryDay',e->>'deliveryDay',
  'exerciseAt',to_char((e->>'exerciseAt')::timestamptz AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),
  'paymentAt',to_char((e->>'paymentAt')::timestamptz AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),
  'energyPerUnit',e->>'energyPerUnit',
  'powerContractId',e->>'powerContractId',
  'fuelContractId',e->>'fuelContractId'
 ) ORDER BY (e->>'ordinal')::integer),'[]'::jsonb)
 FROM jsonb_array_elements(exercises) e
$$;

-- Canonical instrument-level economics exclude trade-level book, parties, signed
-- capacity quantity and optional thermal facility attribution.
CREATE FUNCTION trading.heat_rate_call_economic_terms(value jsonb) RETURNS jsonb
 LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT jsonb_build_object(
  'terms',(value->'terms')-'quantity'-'facilityProfileId',
  'exercises',trading.heat_rate_call_canonical_exercises(value->'exercises')
 )
$$;

CREATE FUNCTION trading.heat_rate_call_economic_hash(value jsonb) RETURNS bytea
 LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT sha256(convert_to(trading.heat_rate_call_economic_terms(value)::text,'UTF8'))
$$;

-- Canonical trade-level business fact preserves D238 exact trade-fact idempotency
-- across both legacy pre-0468 rows (stored in h.terms) and new rows (stored in r.trade_facts).
CREATE FUNCTION trading.heat_rate_call_trade_facts(value jsonb) RETURNS jsonb
 LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT value||jsonb_build_object('exercises',trading.heat_rate_call_canonical_exercises(value->'exercises'))
$$;

DO $$DECLARE f regprocedure;BEGIN
 FOR f IN SELECT unnest(ARRAY[
  'trading.heat_rate_call_canonical_exercises(jsonb)'::regprocedure,
  'trading.heat_rate_call_economic_terms(jsonb)'::regprocedure,
  'trading.heat_rate_call_economic_hash(jsonb)'::regprocedure,
  'trading.heat_rate_call_trade_facts(jsonb)'::regprocedure
 ]) LOOP
  EXECUTE format('ALTER FUNCTION %s OWNER TO openetrm_security_owner',f);
  EXECUTE format('REVOKE ALL ON FUNCTION %s FROM PUBLIC',f);
 END LOOP;
END$$;

-- Additive columns preserve immutability triggers without rewriting historical rows.
ALTER TABLE trading.heat_rate_call_instruments
 ADD COLUMN economic_terms jsonb GENERATED ALWAYS AS (trading.heat_rate_call_economic_terms(terms)) STORED,
 ADD COLUMN economic_hash bytea GENERATED ALWAYS AS (trading.heat_rate_call_economic_hash(terms)) STORED;
CREATE INDEX heat_rate_call_instruments_economic_idx ON trading.heat_rate_call_instruments(catalog_id,economic_hash);

ALTER TABLE trading.heat_rate_call_trade_revisions
 DROP CONSTRAINT heat_rate_call_trade_revisions_catalog_id_instrument_id_key,
 ADD COLUMN binding_id uuid CHECK(binding_id IS NULL OR binding_id<>'00000000-0000-0000-0000-000000000000'::uuid),
 ADD COLUMN trade_facts jsonb CHECK(trade_facts IS NULL OR jsonb_typeof(trade_facts)='object'),
 ADD CONSTRAINT heat_rate_call_trade_revisions_binding_facts_check CHECK((binding_id IS NULL)=(trade_facts IS NULL));
CREATE UNIQUE INDEX heat_rate_call_trade_revisions_binding_key ON trading.heat_rate_call_trade_revisions(catalog_id,coalesce(binding_id,instrument_id));

CREATE OR REPLACE FUNCTION security.book_heat_rate_call(catalog uuid,body jsonb,prepared jsonb,valuation timestamptz) RETURNS jsonb
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE actor uuid;operation uuid;book uuid;definition uuid;rc uuid;rr uuid;t jsonb;hours jsonb;rule jsonb;payment jsonb;item jsonb;
 canonical_terms jsonb;facts jsonb;econ_terms jsonb;econ_hash bytea;outcome jsonb;
 prior trading.heat_rate_call_booking_requests;power_quote ref_data.quote_specifications;fuel_quote ref_data.quote_specifications;
 quantity numeric;heat numeric;strike_price numeric;first_day date;end_day date;day date;previous_day date;exercise timestamptz;previous_exercise timestamptz;
 paid timestamptz;month_paid timestamptz;energy numeric;power_contract uuid;fuel_contract uuid;curve text;contract uuid;
 ordinal integer=0;publication integer;trade uuid;binding uuid;instrument uuid;existing_instrument uuid;payment_rule uuid;rows jsonb='[]';
 inst_effective_at timestamptz;
BEGIN
 actor=security.heat_rate_call_scope(catalog,true);
 IF valuation IS NULL OR NOT isfinite(valuation) OR valuation>clock_timestamp() OR pg_column_size(body)>32768 OR pg_column_size(prepared)>1048576
  OR trading.rec_keys(body,ARRAY['operationId','convention','bookId','legalEntityId','legalEntityRevision','counterpartyId','counterpartyRevision','reason','terms']) IS NOT TRUE
  OR EXISTS(SELECT 1 FROM jsonb_each(body)e WHERE jsonb_typeof(e.value) IS DISTINCT FROM CASE
   WHEN e.key='terms' THEN 'object' WHEN e.key IN('legalEntityRevision','counterpartyRevision') THEN 'number' ELSE 'string' END)
  OR body->>'convention' IS DISTINCT FROM 'heat_rate_call_trade_v1'
  OR body->>'legalEntityRevision' !~ '^[1-9][0-9]{0,9}$' OR body->>'counterpartyRevision' !~ '^[1-9][0-9]{0,9}$'
  OR nullif(btrim(body->>'reason'),'') IS NULL OR length(body->>'reason')>500
  OR trading.rec_keys(prepared,ARRAY['instrumentId','exercises']) IS NOT TRUE OR jsonb_typeof(prepared->'instrumentId') IS DISTINCT FROM 'string'
  OR jsonb_typeof(prepared->'exercises') IS DISTINCT FROM 'array' OR jsonb_array_length(prepared->'exercises') NOT BETWEEN 1 AND 3660
 THEN RAISE EXCEPTION 'heat_rate_call_input';END IF;
 operation=(body->>'operationId')::uuid;book=(body->>'bookId')::uuid;instrument=(prepared->>'instrumentId')::uuid;
 IF '00000000-0000-0000-0000-000000000000'::uuid IN(operation,book,instrument) THEN RAISE EXCEPTION 'heat_rate_call_input';END IF;
 PERFORM pg_advisory_xact_lock(730849102);PERFORM security.heat_rate_call_scope(catalog,true);
 SELECT * INTO prior FROM trading.heat_rate_call_booking_requests WHERE(catalog_id,actor_id,operation_id)=(catalog,actor,operation);
 IF FOUND THEN IF prior.command IS DISTINCT FROM body THEN RAISE EXCEPTION 'heat_rate_call_request_conflict';END IF;RETURN prior.outcome;END IF;
 IF EXISTS(SELECT 1 FROM trading.trades WHERE(catalog_id,operation_id)=(catalog,operation)) THEN RAISE EXCEPTION 'heat_rate_call_request_conflict';END IF;

 t=body->'terms';hours=t->'hours';rule=t->'exerciseRule';payment=t->'paymentRule';
 IF trading.rec_keys(t-'facilityProfileId',ARRAY['definitionRevisionId','referenceCatalogId','referenceRevisionId','quantity','capacityQuantity','powerCurve','fuelCurve','heatRate','strike',
   'exerciseStyle','model','dayCount','deliveryFrom','deliveryTo','clock','intervalMinutes','hours','exerciseRule','paymentRule']) IS NOT TRUE
  OR EXISTS(SELECT 1 FROM jsonb_each(t)e WHERE jsonb_typeof(e.value) IS DISTINCT FROM CASE
   WHEN e.key IN('hours','exerciseRule','paymentRule') THEN 'object' WHEN e.key='intervalMinutes' THEN 'number' ELSE 'string' END)
  OR trading.rec_keys(hours,ARRAY['membership','touProduct','touVersion','calendar']) IS NOT TRUE
  OR jsonb_typeof(hours->'membership') IS DISTINCT FROM 'string' OR jsonb_typeof(hours->'calendar') IS DISTINCT FROM 'string'
  OR jsonb_typeof(hours->'touProduct') NOT IN('string','null') OR jsonb_typeof(hours->'touVersion') NOT IN('number','null')
  OR trading.rec_keys(rule,ARRAY['implementation','leadBusinessDays','localCutoff','calendar']) IS NOT TRUE
  OR jsonb_typeof(rule->'leadBusinessDays') IS DISTINCT FROM 'number' OR rule->>'leadBusinessDays' !~ '^([1-9]|10)$'
  OR jsonb_typeof(rule->'localCutoff') IS DISTINCT FROM 'string' OR rule->>'localCutoff' !~ '^([01][0-9]|2[0-3]):[0-5][0-9]$'
  OR jsonb_typeof(rule->'calendar') IS DISTINCT FROM 'string'
  OR trading.rec_keys(payment,ARRAY['frequency','rule','days','dayOfMonth','dayBasis','shortMonth','adjustment','calendar','implementation']) IS NOT TRUE
  OR t->>'deliveryFrom' !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$' OR t->>'deliveryTo' !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$'
  OR t->>'intervalMinutes' NOT IN('15','60')
 THEN RAISE EXCEPTION 'heat_rate_call_input';END IF;
 IF t->>'exerciseStyle' IS DISTINCT FROM 'daily_automatic_cash_exercise_v1' OR t->>'model' IS DISTINCT FROM 'spread_call_kirk_lognormal_v1'
  OR t->>'dayCount' IS DISTINCT FROM 'act_365_fixed_instant_v1' OR rule->>'implementation' IS DISTINCT FROM 'business_day_lead_local_cutoff_v1'
  OR hours->>'membership' NOT IN('all','peak','off') OR(hours->>'membership'='all')<>(hours->'touProduct'='null'::jsonb)
  OR(hours->'touProduct'='null'::jsonb)<>(hours->'touVersion'='null'::jsonb)
 THEN RAISE EXCEPTION 'heat_rate_call_policy';END IF;
 quantity=trading.heat_rate_call_number(t->>'quantity');
 heat=trading.heat_rate_call_number(t->>'heatRate');
 strike_price=trading.heat_rate_call_number(t->>'strike');
 IF quantity=0 OR abs(quantity)>=1e12 OR heat<=0 OR heat>=1e12 OR strike_price<0 OR strike_price>=1e12 THEN RAISE EXCEPTION 'heat_rate_call_terms';END IF;
 first_day=(t->>'deliveryFrom')::date;end_day=(t->>'deliveryTo')::date;
 IF first_day>=end_day OR end_day-first_day>3660 OR first_day<DATE '1901-01-01' OR end_day>=DATE '2200-01-01' THEN RAISE EXCEPTION 'heat_rate_call_terms';END IF;

 definition=(t->>'definitionRevisionId')::uuid;rc=(t->>'referenceCatalogId')::uuid;rr=(t->>'referenceRevisionId')::uuid;
 IF NOT EXISTS(SELECT 1 FROM market_data.revisions r WHERE(r.catalog_id,r.id,r.reference_catalog_id,r.reference_revision_id)=(catalog,definition,rc,rr))
  OR security.market_fact_visible(catalog,definition,NULL) IS NOT TRUE OR security.reference_access(rc,'ReadMarketData') IS NOT TRUE
  OR security.reference_version_visible(rc,rr) IS NOT TRUE
 THEN RAISE EXCEPTION 'heat_rate_call_source' USING ERRCODE='42501';END IF;
 SELECT q.* INTO power_quote FROM market_data.curves c JOIN ref_data.quote_specifications q ON(q.catalog_id,q.revision_id,q.code)=(c.reference_catalog_id,c.reference_revision_id,c.quote_code)
  WHERE(c.catalog_id,c.revision_id,c.code,c.reference_catalog_id,c.reference_revision_id)=(catalog,definition,t->>'powerCurve',rc,rr);
 SELECT q.* INTO fuel_quote FROM market_data.curves c JOIN ref_data.quote_specifications q ON(q.catalog_id,q.revision_id,q.code)=(c.reference_catalog_id,c.reference_revision_id,c.quote_code)
  WHERE(c.catalog_id,c.revision_id,c.code,c.reference_catalog_id,c.reference_revision_id)=(catalog,definition,t->>'fuelCurve',rc,rr);
 -- Both prices are outright per unit in one currency, and the two commodities differ: the heat rate is a contractual ratio between them.
 IF power_quote.code IS NULL OR fuel_quote.code IS NULL OR t->>'powerCurve'=t->>'fuelCurve'
  OR(power_quote.kind,power_quote.multiplier,fuel_quote.kind,fuel_quote.multiplier) IS DISTINCT FROM('outright',1::numeric,'outright',1::numeric)
  OR power_quote.currency_code<>fuel_quote.currency_code OR power_quote.commodity_code=fuel_quote.commodity_code
  OR NOT EXISTS(SELECT 1 FROM ref_data.quantity_specifications q WHERE(q.catalog_id,q.revision_id,q.code,q.commodity_code)=(rc,rr,t->>'capacityQuantity',power_quote.commodity_code))
  OR NOT EXISTS(SELECT 1 FROM ref_data.clock_rules c WHERE(c.catalog_id,c.revision_id,c.code)=(rc,rr,t->>'clock'))
  OR NOT EXISTS(SELECT 1 FROM ref_data.calendars c WHERE(c.catalog_id,c.revision_id,c.code)=(rc,rr,hours->>'calendar'))
  OR NOT EXISTS(SELECT 1 FROM ref_data.calendars c WHERE(c.catalog_id,c.revision_id,c.code)=(rc,rr,rule->>'calendar'))
  OR hours->'touProduct'<>'null'::jsonb AND NOT EXISTS(SELECT 1 FROM market_data.tou_product_versions v
   WHERE(v.catalog_id,v.product_id,v.version,v.state)=(catalog,(hours->>'touProduct')::uuid,(hours->>'touVersion')::integer,'published'))
 THEN RAISE EXCEPTION 'heat_rate_call_terms';END IF;

 -- Every operating day keeps the one contract that delivers it on each curve and is exercised ahead of the booking instant.
 FOR item IN SELECT value FROM jsonb_array_elements(prepared->'exercises') LOOP
  IF trading.rec_keys(item,ARRAY['deliveryDay','exerciseAt','paymentAt','energyPerUnit','powerContractId','fuelContractId']) IS NOT TRUE
   OR EXISTS(SELECT 1 FROM jsonb_each(item)e WHERE jsonb_typeof(e.value) IS DISTINCT FROM 'string')
   OR item->>'deliveryDay' !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$' THEN RAISE EXCEPTION 'heat_rate_call_input';END IF;
  day=(item->>'deliveryDay')::date;exercise=trading.operating_instant(item->>'exerciseAt');paid=trading.operating_instant(item->>'paymentAt');
  energy=trading.heat_rate_call_number(item->>'energyPerUnit');
  power_contract=(item->>'powerContractId')::uuid;fuel_contract=(item->>'fuelContractId')::uuid;
  IF day<first_day OR day>=end_day OR day<=previous_day OR exercise<=valuation OR exercise<previous_exercise OR paid<exercise
   OR exercise>=((day+1)::timestamp AT TIME ZONE 'UTC') OR energy<=0 OR energy>=1e6
   OR date_trunc('month',day)=date_trunc('month',previous_day) AND paid<>month_paid
  THEN RAISE EXCEPTION 'heat_rate_call_exercise';END IF;
  FOR curve,contract IN SELECT * FROM(VALUES(t->>'powerCurve',power_contract),(t->>'fuelCurve',fuel_contract))x LOOP
   IF(SELECT array_agg(k.id) FROM market_data.curve_members m JOIN market_data.contracts k ON(k.catalog_id,k.revision_id,k.id)=(m.catalog_id,m.revision_id,m.contract_id)
    WHERE(m.catalog_id,m.revision_id,m.curve_code)=(catalog,definition,curve) AND k.delivery_from<=day AND day<k.delivery_to) IS DISTINCT FROM ARRAY[contract]
   THEN RAISE EXCEPTION 'heat_rate_call_contract';END IF;
  END LOOP;
  rows=rows||jsonb_build_array(jsonb_build_object('ordinal',ordinal,'deliveryDay',day,
   'exerciseAt',to_char(exercise AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),
   'paymentAt',to_char(paid AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),
   'energyPerUnit',trim_scale(energy)::text,'powerContractId',power_contract,'fuelContractId',fuel_contract));
  previous_day=day;previous_exercise=exercise;month_paid=paid;ordinal=ordinal+1;
 END LOOP;

 -- The business fact excludes the request identity and reason: the same terms in the same book for the same parties are one trade (D238).
 canonical_terms=trading.operating_canonical_value(t);
 facts=jsonb_build_object('bookId',book,'legalEntityId',(body->>'legalEntityId')::uuid,'legalEntityRevision',(body->>'legalEntityRevision')::integer,
  'counterpartyId',(body->>'counterpartyId')::uuid,'counterpartyRevision',(body->>'counterpartyRevision')::integer,
  'terms',canonical_terms,'exercises',rows);
 econ_terms=jsonb_build_object('terms',canonical_terms-'quantity'-'facilityProfileId','exercises',rows);
 econ_hash=sha256(convert_to(econ_terms::text,'UTF8'));
 SELECT jsonb_build_object('operationId',operation,'tradeId',r.trade_id,'revision',r.revision,'instrumentId',r.instrument_id,'bindingId',coalesce(r.binding_id,r.instrument_id),'changed',false)
  INTO outcome FROM trading.heat_rate_call_trade_revisions r JOIN trading.heat_rate_call_instruments h USING(catalog_id,instrument_id)
  WHERE r.catalog_id=catalog AND trading.heat_rate_call_trade_facts(coalesce(r.trade_facts,h.terms))=facts
  ORDER BY r.publication_order ASC,r.trade_id ASC LIMIT 1;
 IF FOUND THEN
  INSERT INTO trading.heat_rate_call_booking_requests VALUES(catalog,actor,operation,body,outcome);
  PERFORM security.heat_rate_call_scope(catalog,true);RETURN outcome;
 END IF;
 PERFORM security.require_trade_parties(catalog,jsonb_build_object('tradeDate',(security.stamp_trade_booking(catalog) AT TIME ZONE 'UTC')::date,
  'legalEntityId',body->'legalEntityId','legalEntityRevision',body->'legalEntityRevision','counterpartyId',body->'counterpartyId','counterpartyRevision',body->'counterpartyRevision'),valuation);
 IF NOT EXISTS(SELECT 1 FROM trading.books b JOIN trading.portfolios p ON(p.catalog_id,p.id)=(b.catalog_id,b.portfolio_id)
  WHERE(b.catalog_id,b.id)=(catalog,book) AND b.effective_at<=valuation AND p.effective_at<=valuation)
 THEN RAISE EXCEPTION 'heat_rate_call_book';END IF;
 SELECT coalesce(max(publication_order),0)+1 INTO publication FROM trading.publications WHERE catalog_id=catalog;
 INSERT INTO trading.publications VALUES(catalog,publication,pg_current_xact_id());trade=gen_random_uuid();binding=gen_random_uuid();
 SELECT least(valuation,coalesce(min(effective_from::timestamp AT TIME ZONE 'UTC'),valuation)) INTO inst_effective_at
  FROM market_data.revision_periods WHERE(catalog_id,revision_id)=(catalog,definition);
 payment_rule=security.retain_swap_payment_rule(catalog,rc,rr,payment,publication,inst_effective_at);
 -- Equivalent strips across books, parties and quantities share one retained instrument_id (D516),
 -- provided the existing instrument is already effective at valuation (D375).
 SELECT h.instrument_id INTO existing_instrument FROM trading.heat_rate_call_instruments h
  JOIN trading.instruments i ON(i.catalog_id,i.id)=(h.catalog_id,h.instrument_id)
  WHERE h.catalog_id=catalog AND h.economic_hash=econ_hash AND h.economic_terms=econ_terms AND h.payment_rule_id=payment_rule
   AND i.effective_at<=valuation
  ORDER BY h.publication_order ASC,h.instrument_id ASC LIMIT 1;
 IF existing_instrument IS NOT NULL THEN
  instrument=existing_instrument;
 ELSE
  INSERT INTO trading.instruments VALUES(catalog,instrument,publication,inst_effective_at);
  INSERT INTO trading.heat_rate_call_instruments(catalog_id,instrument_id,definition_revision_id,reference_catalog_id,reference_revision_id,
   capacity_quantity_code,currency_code,power_curve_code,fuel_curve_code,power_quote_code,fuel_quote_code,heat_rate,strike,
   exercise_style,model,day_count,delivery_from,delivery_to,clock_code,interval_minutes,hours_membership,tou_product_id,tou_version,
   holiday_calendar_code,exercise_rule,exercise_lead_business_days,exercise_local_cutoff,exercise_calendar_code,payment_rule_id,
   terms,publication_order,effective_at)
  VALUES(catalog,instrument,definition,rc,rr,t->>'capacityQuantity',power_quote.currency_code,
   t->>'powerCurve',t->>'fuelCurve',power_quote.code,fuel_quote.code,heat,strike_price,t->>'exerciseStyle',t->>'model',t->>'dayCount',first_day,end_day,
   t->>'clock',(t->>'intervalMinutes')::integer,hours->>'membership',(hours->>'touProduct')::uuid,(hours->>'touVersion')::integer,hours->>'calendar',
   rule->>'implementation',(rule->>'leadBusinessDays')::integer,(rule->>'localCutoff')::time,rule->>'calendar',payment_rule,
   econ_terms,publication,inst_effective_at);
  INSERT INTO trading.heat_rate_call_exercises SELECT catalog,instrument,(x->>'ordinal')::integer,(x->>'deliveryDay')::date,(x->>'exerciseAt')::timestamptz,
   (x->>'paymentAt')::timestamptz,(x->>'energyPerUnit')::numeric,definition,t->>'powerCurve',(x->>'powerContractId')::uuid,t->>'fuelCurve',(x->>'fuelContractId')::uuid
   FROM jsonb_array_elements(rows)x;
 END IF;
 INSERT INTO trading.trades VALUES(catalog,trade,book,operation,actor,body,publication,valuation);
 INSERT INTO trading.heat_rate_call_trade_revisions(catalog_id,trade_id,revision,instrument_id,book_id,operation_id,actor_id,quantity,
  legal_entity_id,legal_entity_revision,counterparty_id,counterparty_revision,publication_order,effective_at,binding_id,trade_facts)
 VALUES(catalog,trade,1,instrument,book,operation,actor,quantity,
  (body->>'legalEntityId')::uuid,(body->>'legalEntityRevision')::integer,(body->>'counterpartyId')::uuid,(body->>'counterpartyRevision')::integer,
  publication,valuation,binding,facts);
 outcome=jsonb_build_object('operationId',operation,'tradeId',trade,'revision',1,'instrumentId',instrument,'bindingId',binding,'changed',true);
 INSERT INTO trading.heat_rate_call_booking_requests VALUES(catalog,actor,operation,body,outcome);
 PERFORM security.heat_rate_call_scope(catalog,true);
 IF security.market_fact_visible(catalog,definition,NULL) IS NOT TRUE OR security.reference_access(rc,'ReadMarketData') IS NOT TRUE
  OR security.reference_version_visible(rc,rr) IS NOT TRUE THEN RAISE EXCEPTION 'heat_rate_call_denied' USING ERRCODE='42501';END IF;
 RETURN outcome;
EXCEPTION WHEN invalid_text_representation OR invalid_datetime_format OR datetime_field_overflow OR numeric_value_out_of_range OR null_value_not_allowed
  OR check_violation OR foreign_key_violation THEN RAISE EXCEPTION 'heat_rate_call_input';
END$$;
ALTER FUNCTION security.book_heat_rate_call(uuid,jsonb,jsonb,timestamptz) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.book_heat_rate_call(uuid,jsonb,jsonb,timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.book_heat_rate_call(uuid,jsonb,jsonb,timestamptz) TO openetrm_runtime;

-- Patch position scope and position read surgically so ephemeral runtime-context bindings (0374/0376) stay exact.
DO $patch$DECLARE target record;definition text;BEGIN
 FOR target IN SELECT * FROM(VALUES
  ('security.heat_rate_call_position_scope(uuid,uuid[],uuid[],uuid[])',
   $b$'binding_id',r.instrument_id,'instrument_id',r.instrument_id,$b$,
   $a$'binding_id',coalesce(r.binding_id,r.instrument_id),'instrument_id',r.instrument_id,$a$),
  ('security.read_heat_rate_call_positions(uuid,uuid[],uuid[],uuid[])',
   $b$'instrument_id',r.instrument_id,'binding_id',r.instrument_id,$b$,
   $a$'instrument_id',r.instrument_id,'binding_id',coalesce(r.binding_id,r.instrument_id),$a$)
 )v(signature,before_text,after_text) LOOP
  definition=pg_get_functiondef(to_regprocedure(target.signature));
  IF(length(definition)-length(replace(definition,target.before_text,'')))/length(target.before_text)<>1
  THEN RAISE EXCEPTION 'heat_rate_call_reuse_upgrade: unexpected text in %',target.signature USING ERRCODE='55000';END IF;
  EXECUTE replace(definition,target.before_text,target.after_text);
 END LOOP;
END$patch$;
COMMIT;
