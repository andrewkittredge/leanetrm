-- D472: one retained monthly assessment Side, composed with owned crude delivery.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);

ALTER TABLE trading.crude_instruments ALTER COLUMN fixed_price DROP NOT NULL;
ALTER TABLE trading.crude_instruments ADD COLUMN profile text NOT NULL DEFAULT 'physical_crude_standard_volume_v1';
ALTER TABLE trading.crude_instruments ADD CONSTRAINT crude_price_profile CHECK(
 (profile='physical_crude_standard_volume_v1' AND fixed_price IS NOT NULL) OR
 (profile='physical_crude_monthly_assessment_v1' AND fixed_price IS NULL AND consideration_direction=-1));

CREATE TABLE trading.crude_assessment_sides (
 catalog_id uuid NOT NULL,side_id uuid NOT NULL,
 reference_catalog_id uuid NOT NULL,reference_revision_id uuid NOT NULL,quote_code ref_data.code NOT NULL,
 clock_code ref_data.code NOT NULL,publication_minute integer NOT NULL CHECK(publication_minute BETWEEN 0 AND 1439),
 pricing_month date NOT NULL CHECK(extract(day FROM pricing_month)=1),
 differential numeric NOT NULL CHECK(abs(differential)<1e12 AND scale(differential)<=18),
 provisional_price numeric NOT NULL CHECK(abs(provisional_price)<1e12 AND scale(provisional_price)<=18),
 provisional_due_at ref_data.instant NOT NULL,final_due_at ref_data.instant NOT NULL,
 delivery_from ref_data.instant NOT NULL,delivery_to ref_data.instant NOT NULL,
 PRIMARY KEY(catalog_id,side_id),
 FOREIGN KEY(catalog_id,side_id) REFERENCES trading.sides(catalog_id,id),
 FOREIGN KEY(reference_catalog_id,reference_revision_id,quote_code) REFERENCES ref_data.quote_specifications(catalog_id,revision_id,code),
 FOREIGN KEY(reference_catalog_id,reference_revision_id,clock_code) REFERENCES ref_data.clock_captures(catalog_id,revision_id,clock_code),
 CHECK(delivery_from<delivery_to AND (provisional_due_at AT TIME ZONE 'UTC')::date>=(delivery_to AT TIME ZONE 'UTC')::date
  AND (final_due_at AT TIME ZONE 'UTC')::date>=(delivery_to AT TIME ZONE 'UTC')::date)
);
ALTER TABLE trading.crude_assessment_sides ENABLE ROW LEVEL SECURITY;
ALTER TABLE trading.crude_assessment_sides FORCE ROW LEVEL SECURITY;
CREATE TRIGGER immutable_record BEFORE UPDATE OR DELETE ON trading.crude_assessment_sides
 FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt();
CREATE POLICY owner_access ON trading.crude_assessment_sides TO openetrm_security_owner USING(true) WITH CHECK(true);
CREATE POLICY scoped_read ON trading.crude_assessment_sides FOR SELECT TO openetrm_runtime USING(
 security.trading_access(catalog_id,'ReadTrades') AND security.side_calendar_visible(catalog_id,side_id) AND
 security.reference_access(reference_catalog_id,'ReadMarketData') AND security.reference_version_visible(reference_catalog_id,reference_revision_id));
GRANT SELECT ON trading.crude_assessment_sides TO openetrm_runtime;
GRANT SELECT,INSERT ON trading.crude_assessment_sides TO openetrm_security_owner;

-- Resolve a local publication minute only from the versioned, captured rules.
CREATE FUNCTION trading.assessment_publication_at(capture ref_data.clock_captures,day date,minute integer) RETURNS timestamptz
LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog AS $$
DECLARE result timestamptz;matches integer;
BEGIN
 IF day<capture.coverage_from OR day>=capture.coverage_to OR minute NOT BETWEEN 0 AND 1439 THEN RAISE EXCEPTION 'assessment_clock_coverage';END IF;
 SELECT count(*),min(candidate) INTO matches,result FROM(
  SELECT (day::timestamp AT TIME ZONE 'UTC')+make_interval(mins=>minute-(r->>'Minutes')::integer) candidate,
   (r->>'From')::timestamptz starts,lead((r->>'From')::timestamptz) OVER(ORDER BY n) ends
  FROM jsonb_array_elements(capture.payload::jsonb->'Runs') WITH ORDINALITY x(r,n)
 ) offsets WHERE candidate>=starts AND candidate>=(capture.payload::jsonb->>'From')::timestamptz AND
  candidate<(capture.payload::jsonb->>'To')::timestamptz AND(ends IS NULL OR candidate<ends);
 IF matches<>1 THEN RAISE EXCEPTION 'assessment_clock_ambiguous';END IF;
 RETURN result;
END$$;

CREATE FUNCTION trading.require_crude_assessment(catalog uuid,schedule uuid,body jsonb) RETURNS void
LANGUAGE plpgsql SET search_path=pg_catalog SET jit=off AS $$
DECLARE terms jsonb=body->'assessment';side trading.sides;economic jsonb;binding trading.side_calendar_bindings;
 calendar ref_data.calendars;capture ref_data.clock_captures;quote ref_data.quote_specifications;
 month date=(terms->>'pricingMonth')::date;dates date[];days integer;minute integer;
 start_at timestamptz=(body->>'deliveryFrom')::timestamptz;end_at timestamptz=(body->>'deliveryTo')::timestamptz;
 payment timestamptz=(body->>'paymentAt')::timestamptz;provisional_due timestamptz=(terms->>'provisionalDueAt')::timestamptz;
 selected_differential numeric=(terms->>'differential')::numeric;provisional numeric=(terms->>'provisionalPrice')::numeric;
 first_day date;last_day date;row trading.side_schedule_rows;source trading.side_schedule_bindings;market trading.side_schedule_bindings;
 quote_identity jsonb;unit_identity jsonb;ref jsonb;input jsonb;selected jsonb;observation_ordinal integer;prefix text;observations jsonb='[]';
 contract market_data.contracts;definition_key jsonb;contract_key jsonb;lookup_identity jsonb;pair jsonb;stamp text;
BEGIN
 IF jsonb_typeof(terms) IS DISTINCT FROM 'object' OR (SELECT count(*) FROM jsonb_object_keys(terms))<>8 OR
  NOT(terms ?& ARRAY['pricingMonth','publicationClock','publicationTime','assessment','forecasts','differential','provisionalPrice','provisionalDueAt']) OR
  body->>'fixedPrice' IS NOT NULL OR body->>'direction' IS DISTINCT FROM 'receive' OR body->>'considerationDirection' IS DISTINCT FROM 'pay' OR
  month IS NULL OR extract(day FROM month)<>1 OR terms->>'pricingMonth'<>to_char(month,'YYYY-MM-DD') OR
  terms->>'publicationTime' IS NULL OR terms->>'publicationTime' !~ '^([01][0-9]|2[0-3]):[0-5][0-9]$' OR
  provisional_due IS NULL OR NOT isfinite(provisional_due) OR (provisional_due AT TIME ZONE 'UTC')::date<(end_at AT TIME ZONE 'UTC')::date OR selected_differential IS NULL OR provisional IS NULL OR
  abs(selected_differential)>=1e12 OR abs(provisional)>=1e12 OR scale(selected_differential)>18 OR scale(provisional)>18 OR
  terms->>'provisionalDueAt' !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]{1,6}|\.[0-9]{6}0)?(Z|\+00:00)$'
 THEN RAISE EXCEPTION 'crude_assessment_terms';END IF;
 minute=extract(hour FROM(terms->>'publicationTime')::time)::integer*60+extract(minute FROM(terms->>'publicationTime')::time)::integer;
 SELECT s.* INTO STRICT side FROM trading.side_schedules h JOIN trading.sides s ON(s.catalog_id,s.id)=(h.catalog_id,h.side_id) WHERE(h.catalog_id,h.id)=(catalog,schedule);
 IF side.family<>'crude_assessment' THEN RAISE EXCEPTION 'crude_assessment_terms';END IF;
 economic=side.economic_identity::jsonb;
 IF NOT EXISTS(SELECT 1 FROM trading.side_calendar_bindings b JOIN ref_data.calendars c
  ON(c.catalog_id,c.revision_id,c.code)=(b.reference_catalog_id,b.reference_revision_id,b.calendar_code)
  WHERE(b.catalog_id,b.side_id,b.purpose)=(catalog,side.id,'Payment') AND b.applicable AND
   (provisional_due AT TIME ZONE 'UTC')::date>=c.coverage_from AND(provisional_due AT TIME ZONE 'UTC')::date<c.coverage_to)
 THEN RAISE EXCEPTION 'calendar_coverage';END IF;
 SELECT * INTO STRICT binding FROM trading.side_calendar_bindings WHERE(catalog_id,side_id,purpose)=(catalog,side.id,'Observation') AND applicable;
 SELECT * INTO STRICT calendar FROM ref_data.calendars WHERE(catalog_id,revision_id,code)=(binding.reference_catalog_id,binding.reference_revision_id,binding.calendar_code);
 IF calendar.coverage_from>month OR calendar.coverage_to<month+INTERVAL '1 month' THEN RAISE EXCEPTION 'calendar_coverage';END IF;
 SELECT array_agg(day::date ORDER BY day) INTO dates FROM generate_series(month::timestamp,month+INTERVAL '1 month'-INTERVAL '1 day',INTERVAL '1 day') d(day)
  LEFT JOIN ref_data.calendar_days e ON(e.catalog_id,e.revision_id,e.calendar_code,e.business_date)=(calendar.catalog_id,calendar.revision_id,calendar.code,day::date)
  WHERE coalesce(e.is_business_day,(calendar.weekend_mask&(1<<(extract(isodow FROM day)::integer-1)))=0);
 days=cardinality(dates);
 IF days IS NULL OR days NOT BETWEEN 1 AND 31 OR jsonb_array_length(terms->'forecasts')<>days THEN RAISE EXCEPTION 'crude_assessment_dates';END IF;
 SELECT q.* INTO STRICT quote FROM trading.side_schedule_bindings b JOIN ref_data.quote_specifications q
  ON(q.catalog_id,q.revision_id,q.code)=(b.reference_catalog_id,b.reference_revision_id,b.quote_code)
  WHERE(b.catalog_id,b.schedule_id,b.port)=(catalog,schedule,'quote') ORDER BY b.row_ordinal LIMIT 1;
 SELECT * INTO STRICT capture FROM ref_data.clock_captures WHERE(catalog_id,revision_id,clock_code)=
  ((terms#>>'{publicationClock,revision,catalogId}')::uuid,(terms#>>'{publicationClock,revision,revisionId}')::uuid,terms#>>'{publicationClock,code}');
 IF(side.definition_revision_id,side.reference_catalog_id,side.reference_revision_id) IS DISTINCT FROM
   ((body->>'definitionRevisionId')::uuid,quote.catalog_id,quote.revision_id) OR
  (capture.catalog_id,capture.revision_id) IS DISTINCT FROM(quote.catalog_id,quote.revision_id) OR
  NOT security.reference_access(capture.catalog_id,'ReadMarketData') OR NOT security.reference_version_visible(capture.catalog_id,capture.revision_id)
 THEN RAISE EXCEPTION 'crude_assessment_reference';END IF;
 IF payment<trading.assessment_publication_at(capture,dates[days],minute) THEN RAISE EXCEPTION 'crude_assessment_terms';END IF;
 ref=trading.crude_reference_identity(quote.catalog_id,quote.revision_id,quote.code);
 unit_identity=jsonb_build_array('price_unit',trading.crude_reference_identity(quote.catalog_id,quote.revision_id,quote.currency_code),
  trading.crude_reference_identity(quote.catalog_id,quote.revision_id,quote.quantity_code),trim_scale(quote.multiplier)::text);
 quote_identity=jsonb_build_array('quote',ref,1,unit_identity->1,unit_identity->2,trim_scale(quote.multiplier)::text,
  trim_scale(quote.trading_tick)::text,trim_scale(quote.clearing_increment)::text,trim_scale(quote.minimum)::text,trim_scale(quote.maximum)::text);
 IF economic->>'contract' IS DISTINCT FROM 'crude_monthly_assessment_cash_v1' OR economic->'Quote' IS DISTINCT FROM quote_identity OR
  economic->>'PricingMonth' IS DISTINCT FROM terms->>'pricingMonth' OR
  (economic->>'DeliveryFrom')::timestamptz IS DISTINCT FROM start_at OR(economic->>'DeliveryTo')::timestamptz IS DISTINCT FROM end_at OR
  (economic->>'FinalDueAt')::timestamptz IS DISTINCT FROM payment OR(economic->>'ProvisionalDueAt')::timestamptz IS DISTINCT FROM provisional_due OR
  economic->'Differential' IS DISTINCT FROM jsonb_build_array('price',trim_scale(selected_differential)::text,unit_identity) OR
  economic->'ProvisionalPrice' IS DISTINCT FROM jsonb_build_array('price',trim_scale(provisional)::text,unit_identity) OR
  economic->'Publication' IS DISTINCT FROM jsonb_build_object('contract','assessment_publication_time_v1',
   'Clock',trading.crude_reference_identity(capture.catalog_id,capture.revision_id,capture.clock_code),'Rules',capture.payload,
   'Fingerprint',encode(capture.definition_digest,'hex'),'Minute',minute)
 THEN RAISE EXCEPTION 'crude_assessment_identity';END IF;
 PERFORM trading.require_assessment_sources(catalog,schedule);
 first_day=(start_at AT TIME ZONE 'UTC')::date;
 last_day=(end_at AT TIME ZONE 'UTC')::date+CASE WHEN(end_at AT TIME ZONE 'UTC')::time=time '00:00:00' THEN 0 ELSE 1 END;
 FOR row IN SELECT * FROM trading.side_schedule_rows WHERE(catalog_id,schedule_id,operation)=(catalog,schedule,'assessment_price') ORDER BY ordinal LOOP
  observation_ordinal=(row.parameters->>'observationOrdinal')::integer;
  IF row.observation_from IS DISTINCT FROM dates[observation_ordinal+1] OR
   (row.parameters->>'sampleAt')::timestamptz IS DISTINCT FROM trading.assessment_publication_at(capture,dates[observation_ordinal+1],minute) OR
   row.parameters->>'selectionAt' IS DISTINCT FROM row.parameters->>'sampleAt' OR
   terms#>>ARRAY['forecasts',observation_ordinal::text,'day'] IS DISTINCT FROM to_char(dates[observation_ordinal+1],'YYYY-MM-DD') THEN RAISE EXCEPTION 'crude_assessment_dates';END IF;
  pair=jsonb_build_object('contract','assessment_price_source_v1');
  stamp=to_char((row.parameters->>'sampleAt')::timestamptz AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US')||'0+00:00';
  FOREACH prefix IN ARRAY ARRAY['','forecast_'] LOOP
   SELECT * INTO STRICT market FROM trading.side_schedule_bindings WHERE(catalog_id,schedule_id,row_ordinal,port)=(catalog,schedule,row.ordinal,prefix||'market');
   SELECT * INTO STRICT source FROM trading.side_schedule_bindings WHERE(catalog_id,schedule_id,row_ordinal,port)=(catalog,schedule,row.ordinal,prefix||'settlement');
   input=CASE prefix WHEN '' THEN terms->'assessment' ELSE terms#>ARRAY['forecasts',observation_ordinal::text,'source'] END;
   IF input IS DISTINCT FROM jsonb_build_object('curve',market.curve_code,'contractId',market.contract_id,'seriesId',source.series_id) OR
    market.definition_revision_id IS DISTINCT FROM(body->>'definitionRevisionId')::uuid OR market.source_catalog_id<>catalog THEN RAISE EXCEPTION 'crude_assessment_source';END IF;
   SELECT * INTO STRICT contract FROM market_data.contracts WHERE(catalog_id,revision_id,id)=(market.source_catalog_id,market.definition_revision_id,market.contract_id);
   definition_key=jsonb_build_array('definition_revision',market.source_catalog_id,market.definition_revision_id);
   contract_key=jsonb_build_array('contract',definition_key,contract.id);
   lookup_identity=jsonb_build_object('contract','contract_observation_source_v1','Implementation','contract_observation_source_v1','ExpiryPolicy',1,
    'Contract',jsonb_build_array('market_contract',contract_key,2,contract.delivery_from,contract.delivery_to,
     to_char(contract.expiry_at AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US')||'0+00:00',NULL),
    'Market',jsonb_build_array('request',jsonb_build_array('curve',definition_key,market.curve_code),contract_key),
    'Quote',quote_identity,'Ordinal',observation_ordinal,'From',row.observation_from,'To',row.observation_to,'FixingAt',stamp,'SelectionAt',stamp,
    'Series',jsonb_build_array('series',definition_key,source.series_id),'Source',trading.crude_reference_identity(source.reference_catalog_id,source.reference_revision_id,source.source_code),
    'Role',CASE source.coordinate WHEN 'TraderMark' THEN 1 WHEN 'DailySettlement' THEN 2 END);
   pair=pair||jsonb_build_object(CASE prefix WHEN '' THEN 'Assessment' ELSE 'Forecast' END,lookup_identity);
  END LOOP;
  observations=observations||jsonb_build_array(pair);
 END LOOP;
 IF economic->'Observations' IS DISTINCT FROM observations OR side.pricing_binding_identity::jsonb IS DISTINCT FROM
   jsonb_build_object('contract','crude_assessment_bindings_v1','Observations',observations) OR
  economic-ARRAY['contract','Quote','PricingMonth','Publication','Observations','Differential','DeliveryFrom','DeliveryTo','ProvisionalPrice','ProvisionalDueAt','FinalDueAt','CalendarPolicy']<>'{}'::jsonb
 THEN RAISE EXCEPTION 'crude_assessment_identity';END IF;
 PERFORM trading.require_crude_assessment_graph(catalog,schedule,days,first_day,last_day,payment,selected_differential,quote);
 INSERT INTO trading.crude_assessment_sides VALUES(catalog,side.id,quote.catalog_id,quote.revision_id,quote.code,capture.clock_code,minute,
  month,selected_differential,provisional,provisional_due,payment,start_at,end_at) ON CONFLICT DO NOTHING;
 IF NOT EXISTS(SELECT 1 FROM trading.crude_assessment_sides t WHERE(t.catalog_id,t.side_id,t.reference_catalog_id,t.reference_revision_id,t.quote_code,
  t.clock_code,t.publication_minute,t.pricing_month,t.differential,t.provisional_price,t.provisional_due_at,t.final_due_at,t.delivery_from,t.delivery_to)=
  (catalog,side.id,quote.catalog_id,quote.revision_id,quote.code,capture.clock_code,minute,month,selected_differential,provisional,provisional_due,payment,start_at,end_at))
 THEN RAISE EXCEPTION 'crude_assessment_conflict';END IF;
END$$;

CREATE FUNCTION trading.require_crude_assessment_graph(catalog uuid,schedule uuid,days integer,first_day date,last_day date,payment timestamptz,selected_differential numeric,quote ref_data.quote_specifications) RETURNS void
LANGUAGE plpgsql SET search_path=pg_catalog SET jit=off AS $$
DECLARE row trading.side_schedule_rows;
BEGIN
 IF EXISTS(SELECT 1 FROM trading.side_schedule_grids WHERE(catalog_id,schedule_id)=(catalog,schedule)) OR
  EXISTS(SELECT 1 FROM trading.side_schedule_output_sets WHERE(catalog_id,schedule_id)=(catalog,schedule)) OR
  (SELECT count(*) FROM trading.side_schedule_bindings WHERE(catalog_id,schedule_id)=(catalog,schedule))<>days*5
 THEN RAISE EXCEPTION 'crude_assessment_graph';END IF;
 FOR row IN SELECT * FROM trading.side_schedule_rows WHERE(catalog_id,schedule_id)=(catalog,schedule) LOOP
  IF row.output_kind IN('price','quantity') AND(row.unit_catalog_id,row.unit_revision_id,row.unit_code) IS DISTINCT FROM(quote.catalog_id,quote.revision_id,quote.quantity_code) OR
   row.output_kind IN('price','money') AND(row.currency_catalog_id,row.currency_revision_id,row.currency_code) IS DISTINCT FROM(quote.catalog_id,quote.revision_id,quote.currency_code) OR
   row.output_kind='price' AND row.quote_multiplier IS DISTINCT FROM quote.multiplier THEN RAISE EXCEPTION 'crude_assessment_units';END IF;
  IF row.grid_ordinal IS NOT NULL OR row.interval_from IS NOT NULL THEN RAISE EXCEPTION 'crude_assessment_graph';END IF;
  IF row.local_key='side/pv' THEN
   IF row.value_at IS NOT NULL OR row.payment_ordinal IS NOT NULL OR row.delivery_from IS NOT NULL THEN RAISE EXCEPTION 'crude_assessment_graph';END IF;
   CONTINUE;
  END IF;
  IF(row.value_at,row.payment_ordinal,row.delivery_from,row.delivery_to) IS DISTINCT FROM(payment,0,first_day,last_day) THEN RAISE EXCEPTION 'crude_assessment_graph';END IF;
  IF row.operation='quantity_literal' AND row.parameters IS DISTINCT FROM '{"numerator":"1","denominator":"1"}'::jsonb OR
   row.operation='constant_price' AND(row.parameters->>'numerator')::numeric<>(row.parameters->>'denominator')::numeric*selected_differential OR
   row.operation='price_application' AND(row.parameters IS DISTINCT FROM jsonb_build_object('numerator','1','denominator',days::text,'mapping','crude_monthly_assessment_cash_v1') OR
    (row.observation_from,row.observation_to) IS DISTINCT FROM(first_day,last_day)) OR
   row.operation='weighted_price' AND row.parameters IS DISTINCT FROM jsonb_build_object('totalScaledWeight',(days::numeric*1000000000000000000)::text) OR
   row.operation='discount' AND row.parameters IS DISTINCT FROM '{"policy":"context_required_v1"}'::jsonb OR
   row.operation='output_guard' AND row.parameters IS DISTINCT FROM jsonb_build_object('lifecycle','undue_payment_v1','measure','present_value_v1',
    'pricePolicy','selected_context_v1','averaging','ObservationArithmetic','firstFixingAt','none','paymentRule','explicit_payment_date_v1','unadjustedPayment','none')
  THEN RAISE EXCEPTION 'crude_assessment_graph';END IF;
 END LOOP;
 IF EXISTS(WITH expected AS(
  SELECT 'side/pv' k,'sum' op,'root' role,'money' kind UNION ALL
  SELECT 'payment/0/'||v.k,v.op,v.role,v.kind FROM(VALUES
   ('quantity','quantity_literal','source','quantity'),('observation/0/adder','constant_price','source','price'),
   ('average','weighted_price','intermediate','price'),('amount','amount','contribution','money'),('discount','discount','source','factor'),
   ('discounted','pv','intermediate','money'),('value','output_guard','root','money'))v(k,op,role,kind) UNION ALL
  SELECT 'payment/0/observation/'||n,'assessment_price','source','price' FROM generate_series(0,days-1)n UNION ALL
  SELECT 'payment/0/observation/'||n||'/all-in','price_add','intermediate','price' FROM generate_series(0,days-1)n UNION ALL
  SELECT 'payment/0/application/'||n,'price_application','intermediate','price' FROM generate_series(0,days-1)n),
 actual AS(SELECT local_key k,operation op,role,output_kind kind FROM trading.side_schedule_rows WHERE(catalog_id,schedule_id)=(catalog,schedule))
 (SELECT * FROM expected EXCEPT ALL SELECT * FROM actual) UNION ALL(SELECT * FROM actual EXCEPT ALL SELECT * FROM expected)) THEN RAISE EXCEPTION 'crude_assessment_graph';END IF;
 IF EXISTS(WITH expected AS(
  SELECT 'payment/0/'||v.target target,v.port,v.ord ordinal,'payment/0/'||v.source source FROM(VALUES
   ('amount','quantity',0,'quantity'),('amount','price',0,'average'),('discounted','amount',0,'amount'),('discounted','discount',0,'discount'),
   ('value','amount',0,'amount'),('value','discounted',0,'discounted'))v(target,port,ord,source) UNION ALL
  SELECT 'side/pv','input',0,'payment/0/value' UNION ALL
  SELECT 'payment/0/observation/'||n||'/all-in','input',0,'payment/0/observation/'||n FROM generate_series(0,days-1)n UNION ALL
  SELECT 'payment/0/observation/'||n||'/all-in','input',1,'payment/0/observation/0/adder' FROM generate_series(0,days-1)n UNION ALL
  SELECT 'payment/0/application/'||n,'input',0,'payment/0/observation/'||n||'/all-in' FROM generate_series(0,days-1)n UNION ALL
  SELECT 'payment/0/average','input',n,'payment/0/application/'||n FROM generate_series(0,days-1)n),
 actual AS(SELECT t.local_key target,e.port,e.ordinal,s.local_key source FROM trading.side_schedule_edges e
 JOIN trading.side_schedule_rows t ON(t.catalog_id,t.schedule_id,t.ordinal)=(e.catalog_id,e.schedule_id,e.target)
 JOIN trading.side_schedule_rows s ON(s.catalog_id,s.schedule_id,s.ordinal)=(e.catalog_id,e.schedule_id,e.source) WHERE(e.catalog_id,e.schedule_id)=(catalog,schedule))
 (SELECT * FROM expected EXCEPT ALL SELECT * FROM actual) UNION ALL(SELECT * FROM actual EXCEPT ALL SELECT * FROM expected)) THEN RAISE EXCEPTION 'crude_assessment_graph';END IF;
 IF EXISTS(WITH expected(name,k,measure) AS(VALUES('pv','side/pv','pv'),('payment/0/cash','payment/0/amount','contractual_amount'),('payment/0/pv','payment/0/value','contribution_pv')),
 actual AS(SELECT o.name,r.local_key k,o.measure FROM trading.side_schedule_roots o JOIN trading.side_schedule_rows r ON(r.catalog_id,r.schedule_id,r.ordinal)=(o.catalog_id,o.schedule_id,o.row_ordinal) WHERE(o.catalog_id,o.schedule_id)=(catalog,schedule))
 (SELECT * FROM expected EXCEPT ALL SELECT * FROM actual) UNION ALL(SELECT * FROM actual EXCEPT ALL SELECT * FROM expected)) THEN RAISE EXCEPTION 'crude_assessment_graph';END IF;
END$$;

ALTER FUNCTION trading.assessment_publication_at(ref_data.clock_captures,date,integer) OWNER TO openetrm_security_owner;
ALTER FUNCTION trading.require_crude_assessment(uuid,uuid,jsonb) OWNER TO openetrm_security_owner;
ALTER FUNCTION trading.require_crude_assessment_graph(uuid,uuid,integer,date,date,timestamptz,numeric,ref_data.quote_specifications) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION trading.assessment_publication_at(ref_data.clock_captures,date,integer),trading.require_crude_assessment(uuid,uuid,jsonb),
 trading.require_crude_assessment_graph(uuid,uuid,integer,date,date,timestamptz,numeric,ref_data.quote_specifications) FROM PUBLIC;

DO $guard$DECLARE p pg_proc;BEGIN
 SELECT * INTO p FROM pg_proc WHERE oid='security.book_physical_crude(uuid,jsonb,timestamptz)'::regprocedure;
 IF md5(p.prosrc)<>'094f88e0ef4ea0f79366e7cf23e0f3bf' OR pg_get_userbyid(p.proowner)<>'openetrm_security_owner' OR NOT p.prosecdef
  OR p.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog','jit=off'] OR
  (SELECT array_agg(a::text ORDER BY a::text) FROM unnest(p.proacl)a) IS DISTINCT FROM ARRAY['openetrm_runtime=X/openetrm_security_owner','openetrm_security_owner=X/openetrm_security_owner']
 THEN RAISE EXCEPTION 'crude_assessment_upgrade: booking helper changed';END IF;
END$guard$;
CREATE FUNCTION pg_temp.crude_booking_patch(marker text,replacement text) RETURNS void
LANGUAGE plpgsql SET search_path=pg_catalog AS $patch$
DECLARE source text=pg_get_functiondef('security.book_physical_crude(uuid,jsonb,timestamptz)'::regprocedure);
BEGIN
 IF(length(source)-length(replace(source,marker,'')))/length(marker)<>1 THEN RAISE EXCEPTION 'crude_assessment_upgrade: booking patch coordinate';END IF;
 EXECUTE replace(source,marker,replacement);
END$patch$;

SELECT pg_temp.crude_booking_patch($old$'physical','crudeSetupId','snapshotId'$old$,$new$'assessment','physical','crudeSetupId','snapshotId'$new$);

SELECT pg_temp.crude_booking_patch($old$body->>'profile' IS DISTINCT FROM 'physical_crude_standard_volume_v1'$old$,$new$(body->>'profile' IS NULL OR body->>'profile' NOT IN('physical_crude_standard_volume_v1','physical_crude_monthly_assessment_v1'))$new$);

SELECT pg_temp.crude_booking_patch($old$OR price IS NULL OR abs(price)$old$,$new$OR(body->>'profile'='physical_crude_standard_volume_v1' AND(price IS NULL OR body ? 'assessment')) OR abs(price)$new$);

SELECT pg_temp.crude_booking_patch($old$CASE WHEN item.slot=0 THEN 'crude' ELSE 'fixed' END$old$,$new$CASE WHEN item.slot=0 THEN 'crude' WHEN item.slot=1 AND body->>'profile'='physical_crude_monthly_assessment_v1' THEN 'crude_assessment' ELSE 'fixed' END$new$);

SELECT pg_temp.crude_booking_patch($old$  PERFORM trading.require_crude_program_shape(catalog,item.schedule_id,item.slot,start_at,end_at,CASE WHEN item.slot=2 THEN fee_payment ELSE payment END,CASE WHEN item.slot=1 THEN price ELSE fee END,assignment);$old$,$new$  IF item.family='crude_assessment' THEN
   PERFORM trading.require_crude_assessment(catalog,item.schedule_id,body);
   IF NOT EXISTS(SELECT 1 FROM trading.side_schedule_bindings b
    JOIN ref_data.quote_specifications q ON(q.catalog_id,q.revision_id,q.code)=(b.reference_catalog_id,b.reference_revision_id,b.quote_code)
    JOIN market_data.curves physical_curve ON(physical_curve.catalog_id,physical_curve.revision_id,physical_curve.code)=(assignment.catalog_id,assignment.revision_id,assignment.curve_code)
    JOIN ref_data.quote_specifications physical_q ON(physical_q.catalog_id,physical_q.revision_id,physical_q.code)=(physical_curve.reference_catalog_id,physical_curve.reference_revision_id,physical_curve.quote_code)
    WHERE(b.catalog_id,b.schedule_id,b.port)=(catalog,item.schedule_id,'quote') AND
     (q.catalog_id,q.revision_id,q.quantity_code,q.currency_code,q.multiplier)=(physical_q.catalog_id,physical_q.revision_id,physical_q.quantity_code,physical_q.currency_code,physical_q.multiplier))
   THEN RAISE EXCEPTION 'crude_assessment_units';END IF;
  ELSE
   PERFORM trading.require_crude_program_shape(catalog,item.schedule_id,item.slot,start_at,end_at,CASE WHEN item.slot=2 THEN fee_payment ELSE payment END,CASE WHEN item.slot=1 THEN price ELSE fee END,assignment);
  END IF;$new$);

SELECT pg_temp.crude_booking_patch($old$publication,valuation,fee_payment);$old$,$new$publication,valuation,fee_payment,body->>'profile');$new$);

DO $guard$DECLARE p pg_proc;source text;BEGIN
 SELECT * INTO p FROM pg_proc WHERE oid='security.record_crude_lifecycle(uuid,text,jsonb,timestamptz,uuid)'::regprocedure;
 IF md5(p.prosrc)<>'8ac4d25d01e436d76b97ebc37e0b6555' OR pg_get_userbyid(p.proowner)<>'openetrm_security_owner' OR NOT p.prosecdef
  OR p.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog'] OR
  (SELECT array_agg(a::text ORDER BY a::text) FROM unnest(p.proacl)a) IS DISTINCT FROM ARRAY['openetrm_runtime=X/openetrm_security_owner','openetrm_security_owner=X/openetrm_security_owner']
 THEN RAISE EXCEPTION 'crude_assessment_upgrade: receipt helper changed';END IF;
 source=pg_get_functiondef(p.oid);
 IF(length(source)-length(replace(source,'OR i.fixed_price<=0','')))/length('OR i.fixed_price<=0')<>1 THEN RAISE EXCEPTION 'crude_assessment_upgrade: receipt guard';END IF;
 EXECUTE replace(source,'OR i.fixed_price<=0','OR i.fixed_price IS NULL OR i.fixed_price<=0');
END$guard$;

DO $guard$DECLARE p pg_proc;source text;marker text=$old$WHEN candidate.crude_side_id IS NOT NULL THEN CASE item.slot WHEN 0 THEN 'crude' ELSE 'fixed' END$old$;BEGIN
 SELECT * INTO p FROM pg_proc WHERE oid='security.publish_admitted_side_schedules(uuid,uuid,uuid)'::regprocedure;
 IF md5(p.prosrc)<>'822fce6db7290d0c4350bb994f79850c' OR pg_get_userbyid(p.proowner)<>'openetrm_security_owner' OR NOT p.prosecdef
  OR p.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog','jit=off'] OR
  p.proacl::text[] IS DISTINCT FROM ARRAY['openetrm_security_owner=X/openetrm_security_owner']
 THEN RAISE EXCEPTION 'crude_assessment_upgrade: publication helper changed';END IF;
 source=pg_get_functiondef(p.oid);
 IF(length(source)-length(replace(source,marker,'')))/length(marker)<>1 THEN RAISE EXCEPTION 'crude_assessment_upgrade: publication guard';END IF;
 EXECUTE replace(source,marker,$new$WHEN candidate.crude_side_id IS NOT NULL THEN CASE
     WHEN item.slot=0 THEN 'crude'
     WHEN item.slot=1 AND EXISTS(SELECT 1 FROM trading.crude_instruments ci WHERE(ci.catalog_id,ci.instrument_id,ci.profile)=(catalog,instrument,'physical_crude_monthly_assessment_v1')) THEN 'crude_assessment'
     ELSE 'fixed' END$new$);
END$guard$;

CREATE FUNCTION security.crude_assessment_forecast_curves(catalog uuid,instrument uuid) RETURNS text[]
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE terms trading.crude_instruments;schedule uuid;result text[];
BEGIN
 IF security.trading_access(catalog,'ReadTrades') IS NOT TRUE OR security.market_access(catalog,'ReadMarketData') IS NOT TRUE
 OR(pg_has_role(session_user,'openetrm_risk_worker','MEMBER') AND risk.worker_read() IS NOT TRUE)
 THEN RAISE EXCEPTION 'crude_assessment_denied' USING ERRCODE='42501';END IF;
 SELECT * INTO STRICT terms FROM trading.crude_instruments i WHERE(i.catalog_id,i.instrument_id)=(catalog,instrument)
  AND security.trading_visible(i.catalog_id,i.publication_order,i.effective_at);
 IF terms.profile='physical_crude_standard_volume_v1' THEN RETURN ARRAY[]::text[];END IF;
 SELECT h.schedule_id INTO STRICT schedule FROM trading.instrument_side_schedules h WHERE(h.catalog_id,h.instrument_id,h.slot)=(catalog,instrument,1);
 IF NOT security.side_schedule_visible(catalog,schedule) OR NOT security.market_fact_visible(catalog,terms.definition_revision_id,NULL)
 THEN RAISE EXCEPTION 'crude_assessment_reference';END IF;
 SELECT array_agg(DISTINCT b.curve_code::text ORDER BY b.curve_code::text) INTO result FROM trading.side_schedule_bindings b
  WHERE(b.catalog_id,b.schedule_id,b.port,b.kind)=(catalog,schedule,'forecast_market','contract_price');
 IF result IS NULL THEN RAISE EXCEPTION 'crude_assessment_reference';END IF;
 IF security.trading_access(catalog,'ReadTrades') IS NOT TRUE OR security.market_access(catalog,'ReadMarketData') IS NOT TRUE
 OR(pg_has_role(session_user,'openetrm_risk_worker','MEMBER') AND risk.worker_read() IS NOT TRUE)
 THEN RAISE EXCEPTION 'crude_assessment_denied' USING ERRCODE='42501';END IF;
 RETURN result;
END$$;
ALTER FUNCTION security.crude_assessment_forecast_curves(uuid,uuid) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.crude_assessment_forecast_curves(uuid,uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.crude_assessment_forecast_curves(uuid,uuid) TO openetrm_runtime,openetrm_risk_worker;
COMMIT;
