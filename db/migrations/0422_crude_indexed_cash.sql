-- D472: immutable receipt determinations, documents and gross cash allocations.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);

-- Retained setup versions already bind both catalogs and the explicit unit
-- equivalence. Admit their owned-receipt consumer only for this new profile.
DO $guard$DECLARE helper pg_proc;source text;needle text='  RAISE EXCEPTION ''crude_mapped_lifecycle'';';BEGIN
 SELECT * INTO STRICT helper FROM pg_proc WHERE oid='security.require_crude_lifecycle(uuid,uuid,boolean)'::regprocedure;
 IF md5(helper.prosrc)<>'275c2ee219020e6c597ffae3cd16680d'
  OR pg_get_userbyid(helper.proowner)<>'openetrm_security_owner' OR NOT helper.prosecdef
  OR helper.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog']
  OR (SELECT array_agg(a::text ORDER BY a::text) FROM unnest(helper.proacl) a) IS DISTINCT FROM
   ARRAY['openetrm_runtime=X/openetrm_security_owner','openetrm_security_owner=X/openetrm_security_owner']
 THEN RAISE EXCEPTION 'crude_indexed_lifecycle_upgrade';END IF;
 source=pg_get_functiondef(helper.oid);
 IF (length(source)-length(replace(source,needle,'')))/length(needle)<>1 THEN RAISE EXCEPTION 'crude_indexed_lifecycle_upgrade';END IF;
 EXECUTE replace(source,needle,$replacement$
  IF EXISTS(SELECT 1 FROM trading.crude_trade_revisions r JOIN trading.crude_instruments i USING(catalog_id,instrument_id)
   WHERE(r.catalog_id,r.trade_id)=(catalog,trade) AND i.profile<>'physical_crude_monthly_assessment_v1')
  THEN RAISE EXCEPTION 'crude_mapped_lifecycle';END IF;$replacement$);
END$guard$;

ALTER TABLE trading.crude_trade_revisions ADD UNIQUE(catalog_id,trade_id,revision,instrument_id);
ALTER TABLE trading.crude_assessment_sides ADD UNIQUE(catalog_id,side_id,reference_catalog_id,reference_revision_id,quote_code);
ALTER TABLE trading.side_schedules ADD UNIQUE(catalog_id,id,side_id);
ALTER TABLE trading.crude_operational_events DROP CONSTRAINT crude_operational_events_kind_check;
ALTER TABLE trading.crude_operational_events ADD CONSTRAINT crude_operational_events_kind_check CHECK(kind IN(
 'receipt','allocation','dispatch','invoice','payment','payment_reversal','invoice_void','determination','document','indexed_payment','credit_application'));
ALTER TABLE trading.crude_operational_events DROP CONSTRAINT crude_operational_events_profile_check;
ALTER TABLE trading.crude_operational_events ADD CONSTRAINT crude_operational_events_profile_check CHECK(profile IN(
 'physical_crude_receipt_cash_v1','physical_crude_sale_cash_v1','crude_indexed_receipt_cash_v1'));
ALTER TABLE trading.crude_operational_events ADD UNIQUE(catalog_id,id,trade_id,kind);

CREATE TABLE trading.crude_assessment_prices (
 catalog_id uuid NOT NULL,id uuid NOT NULL,side_id uuid NOT NULL,
 reference_catalog_id uuid NOT NULL,reference_revision_id uuid NOT NULL,quote_code ref_data.code NOT NULL,
 stage integer NOT NULL CHECK(stage IN(1,2)),numerator numeric NOT NULL,denominator numeric NOT NULL,
 PRIMARY KEY(catalog_id,id),UNIQUE(catalog_id,id,side_id,stage),UNIQUE(catalog_id,id,side_id),
 FOREIGN KEY(catalog_id,side_id,reference_catalog_id,reference_revision_id,quote_code)
  REFERENCES trading.crude_assessment_sides(catalog_id,side_id,reference_catalog_id,reference_revision_id,quote_code),
 CHECK(scale(numerator)=0 AND scale(denominator)=0 AND denominator>0 AND gcd(abs(numerator),denominator)=1),
 CHECK(length(numerator::text)<=1235 AND length(denominator::text)<=1234)
);
CREATE TABLE trading.crude_assessment_price_observations (
 catalog_id uuid NOT NULL,price_id uuid NOT NULL,ordinal integer NOT NULL CHECK(ordinal BETWEEN 0 AND 30),
 side_id uuid NOT NULL,schedule_id uuid NOT NULL,row_ordinal integer NOT NULL,source_catalog_id uuid NOT NULL,observation_id uuid NOT NULL,
 PRIMARY KEY(catalog_id,price_id,ordinal),UNIQUE(catalog_id,price_id,schedule_id,row_ordinal),
 FOREIGN KEY(catalog_id,price_id,side_id) REFERENCES trading.crude_assessment_prices(catalog_id,id,side_id),
 FOREIGN KEY(catalog_id,schedule_id,side_id) REFERENCES trading.side_schedules(catalog_id,id,side_id),
 FOREIGN KEY(catalog_id,schedule_id,row_ordinal) REFERENCES trading.side_schedule_rows(catalog_id,schedule_id,ordinal),
 FOREIGN KEY(source_catalog_id,observation_id) REFERENCES market_data.observations(catalog_id,id)
);
CREATE TABLE trading.crude_indexed_determinations (
 catalog_id uuid NOT NULL,id uuid NOT NULL,trade_id uuid NOT NULL,trade_revision integer NOT NULL,
 instrument_id uuid NOT NULL,slot integer NOT NULL CHECK(slot=1),side_id uuid NOT NULL,receipt_id uuid NOT NULL,
 price_id uuid NOT NULL,stage integer NOT NULL CHECK(stage IN(1,2)),ordinal integer NOT NULL CHECK(ordinal BETWEEN 1 AND 10000),
 previous_receipt_id uuid,previous_total_id uuid,
 entitlement_numerator numeric NOT NULL,entitlement_denominator numeric NOT NULL,
 total_numerator numeric NOT NULL,total_denominator numeric NOT NULL,
 rounded_total ref_data.exact_number NOT NULL,contribution ref_data.exact_number NOT NULL,due_at ref_data.instant NOT NULL,
 PRIMARY KEY(catalog_id,id),UNIQUE(catalog_id,id,trade_id,slot),UNIQUE(catalog_id,id,trade_id,receipt_id,slot),
 UNIQUE(catalog_id,trade_id,slot,ordinal),UNIQUE(catalog_id,previous_total_id),UNIQUE(catalog_id,previous_receipt_id),
 FOREIGN KEY(catalog_id,id,trade_id) REFERENCES trading.crude_operational_events(catalog_id,id,trade_id),
 FOREIGN KEY(catalog_id,trade_id,trade_revision,instrument_id) REFERENCES trading.crude_trade_revisions(catalog_id,trade_id,revision,instrument_id),
 FOREIGN KEY(catalog_id,instrument_id,slot,side_id) REFERENCES trading.crude_memberships(catalog_id,instrument_id,slot,side_id),
 FOREIGN KEY(catalog_id,receipt_id,trade_id) REFERENCES trading.crude_receipts(catalog_id,id,trade_id),
 FOREIGN KEY(catalog_id,price_id,side_id,stage) REFERENCES trading.crude_assessment_prices(catalog_id,id,side_id,stage),
 FOREIGN KEY(catalog_id,previous_receipt_id,trade_id,receipt_id,slot) REFERENCES trading.crude_indexed_determinations(catalog_id,id,trade_id,receipt_id,slot),
 FOREIGN KEY(catalog_id,previous_total_id,trade_id,slot) REFERENCES trading.crude_indexed_determinations(catalog_id,id,trade_id,slot),
 CHECK((ordinal=1)=(previous_total_id IS NULL)),CHECK(previous_receipt_id IS NULL OR stage=2),
 CHECK(scale(entitlement_numerator)=0 AND scale(entitlement_denominator)=0 AND entitlement_denominator>0 AND gcd(abs(entitlement_numerator),entitlement_denominator)=1),
 CHECK(scale(total_numerator)=0 AND scale(total_denominator)=0 AND total_denominator>0 AND gcd(abs(total_numerator),total_denominator)=1),
 CHECK(length(entitlement_numerator::text)<=1235 AND length(entitlement_denominator::text)<=1234 AND length(total_numerator::text)<=1235 AND length(total_denominator::text)<=1234)
);
CREATE TABLE trading.crude_indexed_documents (
 catalog_id uuid NOT NULL,id uuid NOT NULL,trade_id uuid NOT NULL,slot integer NOT NULL CHECK(slot=1),
 PRIMARY KEY(catalog_id,id),UNIQUE(catalog_id,id,trade_id,slot),
 FOREIGN KEY(catalog_id,id,trade_id) REFERENCES trading.crude_operational_events(catalog_id,id,trade_id)
);
CREATE TABLE trading.crude_indexed_document_lines (
 catalog_id uuid NOT NULL,document_id uuid NOT NULL,trade_id uuid NOT NULL,slot integer NOT NULL,determination_id uuid NOT NULL,
 PRIMARY KEY(catalog_id,determination_id),
 FOREIGN KEY(catalog_id,document_id,trade_id,slot) REFERENCES trading.crude_indexed_documents(catalog_id,id,trade_id,slot),
 FOREIGN KEY(catalog_id,determination_id,trade_id,slot) REFERENCES trading.crude_indexed_determinations(catalog_id,id,trade_id,slot)
);
CREATE TABLE trading.crude_indexed_document_adjustments (
 catalog_id uuid NOT NULL,document_id uuid NOT NULL,trade_id uuid NOT NULL,slot integer NOT NULL,prior_document_id uuid NOT NULL,
 PRIMARY KEY(catalog_id,document_id,prior_document_id),CHECK(document_id<>prior_document_id),
 FOREIGN KEY(catalog_id,document_id,trade_id,slot) REFERENCES trading.crude_indexed_documents(catalog_id,id,trade_id,slot),
 FOREIGN KEY(catalog_id,prior_document_id,trade_id,slot) REFERENCES trading.crude_indexed_documents(catalog_id,id,trade_id,slot)
);
CREATE TABLE trading.crude_indexed_payments (
 catalog_id uuid NOT NULL,id uuid NOT NULL,trade_id uuid NOT NULL,slot integer NOT NULL,determination_id uuid NOT NULL,
 amount ref_data.exact_number NOT NULL CHECK(amount<>0),
 PRIMARY KEY(catalog_id,id),
 FOREIGN KEY(catalog_id,id,trade_id) REFERENCES trading.crude_operational_events(catalog_id,id,trade_id),
 FOREIGN KEY(catalog_id,determination_id,trade_id,slot) REFERENCES trading.crude_indexed_determinations(catalog_id,id,trade_id,slot)
);
CREATE TABLE trading.crude_indexed_credit_applications (
 catalog_id uuid NOT NULL,id uuid NOT NULL,trade_id uuid NOT NULL,slot integer NOT NULL CHECK(slot=1),
 payable_id uuid NOT NULL,receivable_id uuid NOT NULL,amount ref_data.exact_number NOT NULL CHECK(amount>0),
 PRIMARY KEY(catalog_id,id),CHECK(payable_id<>receivable_id),
 FOREIGN KEY(catalog_id,id,trade_id) REFERENCES trading.crude_operational_events(catalog_id,id,trade_id),
 FOREIGN KEY(catalog_id,payable_id,trade_id,slot) REFERENCES trading.crude_indexed_determinations(catalog_id,id,trade_id,slot),
 FOREIGN KEY(catalog_id,receivable_id,trade_id,slot) REFERENCES trading.crude_indexed_determinations(catalog_id,id,trade_id,slot)
);

-- A typed cash row cannot refer to a receipt, payment, or another event kind.
DO $$DECLARE pair record;BEGIN
 FOR pair IN SELECT * FROM(VALUES('crude_indexed_determinations','determination'),('crude_indexed_documents','document'),
  ('crude_indexed_payments','indexed_payment'),('crude_indexed_credit_applications','credit_application')) AS kinds(table_name,event_kind) LOOP
  EXECUTE format('ALTER TABLE trading.%I ADD COLUMN event_kind text GENERATED ALWAYS AS(%L::text) STORED',pair.table_name,pair.event_kind);
  EXECUTE format('ALTER TABLE trading.%I ADD FOREIGN KEY(catalog_id,id,trade_id,event_kind) REFERENCES trading.crude_operational_events(catalog_id,id,trade_id,kind)',pair.table_name);
 END LOOP;
END$$;

DO $$DECLARE table_name text;BEGIN
 FOREACH table_name IN ARRAY ARRAY['crude_assessment_prices','crude_assessment_price_observations','crude_indexed_determinations',
  'crude_indexed_documents','crude_indexed_document_lines','crude_indexed_document_adjustments','crude_indexed_payments','crude_indexed_credit_applications'] LOOP
  EXECUTE format('ALTER TABLE trading.%I ENABLE ROW LEVEL SECURITY',table_name);
  EXECUTE format('ALTER TABLE trading.%I FORCE ROW LEVEL SECURITY',table_name);
  EXECUTE format('CREATE POLICY owner_access ON trading.%I TO openetrm_security_owner USING(true) WITH CHECK(true)',table_name);
  EXECUTE format('GRANT SELECT,INSERT ON trading.%I TO openetrm_security_owner',table_name);
  EXECUTE format('CREATE TRIGGER immutable_record BEFORE UPDATE OR DELETE ON trading.%I FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt()',table_name);
 END LOOP;
END$$;

CREATE FUNCTION trading.crude_exact_sum(left_n numeric,left_d numeric,right_n numeric,right_d numeric) RETURNS numeric[]
LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog AS $$
DECLARE n numeric;d numeric;divisor numeric;
BEGIN
 IF left_d<=0 OR right_d<=0 OR scale(left_n)<>0 OR scale(left_d)<>0 OR scale(right_n)<>0 OR scale(right_d)<>0
 THEN RAISE EXCEPTION 'crude_indexed_numeric';END IF;
 n=left_n*right_d+right_n*left_d;d=left_d*right_d;divisor=gcd(abs(n),d);
 RETURN ARRAY[div(n,divisor),div(d,divisor)];
END$$;
CREATE FUNCTION trading.crude_round_exact_cash(n numeric,d numeric,places integer) RETURNS numeric
LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog AS $$
DECLARE scaled numeric;whole numeric;remainder numeric;
BEGIN
 IF n IS NULL OR d IS NULL OR places IS NULL OR places NOT BETWEEN 0 AND 12 OR d<=0 OR scale(n)<>0 OR scale(d)<>0
 THEN RAISE EXCEPTION 'crude_indexed_numeric';END IF;
 scaled=abs(n)*power(10::numeric,places);whole=div(scaled,d);remainder=mod(scaled,d);
 IF remainder*2>d OR remainder*2=d AND mod(whole,2)=1 THEN whole=whole+1;END IF;
 RETURN sign(n)*whole/power(10::numeric,places);
END$$;
ALTER FUNCTION trading.crude_exact_sum(numeric,numeric,numeric,numeric) OWNER TO openetrm_security_owner;
ALTER FUNCTION trading.crude_round_exact_cash(numeric,numeric,integer) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION trading.crude_exact_sum(numeric,numeric,numeric,numeric),trading.crude_round_exact_cash(numeric,numeric,integer) FROM PUBLIC;

CREATE FUNCTION security.read_crude_indexed_cash(catalog uuid,trade uuid) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog SET jit=off AS $$
DECLARE result jsonb;instrument uuid;schedule uuid;terms trading.crude_assessment_sides;delivery jsonb;
BEGIN
 IF security.market_access(catalog,'ReadMarketData') IS NOT TRUE THEN RAISE EXCEPTION 'crude_indexed_denied' USING ERRCODE='42501';END IF;
 result=security.read_crude_lifecycle(catalog,trade);
 IF result#>>'{head,profile}' IS DISTINCT FROM 'physical_crude_monthly_assessment_v1' THEN RAISE EXCEPTION 'crude_indexed_profile';END IF;
 instrument=(result#>>'{head,instrument_id}')::uuid;
 SELECT jsonb_build_object('setup_id',a.setup_id,'delivery_catalog_id',a.delivery_catalog_id,'delivery_revision_id',a.delivery_revision_id,
  'grade_code',a.grade_code,'facility_code',a.facility_code,'custody_point_code',a.custody_point_code,
  'quantity_code',g.quantity_code,'quantity_policy',a.quantity_policy,
  'delivery_dimensions',jsonb_build_array(dd.mass_power,dd.length_power,dd.time_power,dd.temperature_power,dd.amount_power,dd.current_power,dd.luminous_power),
  'pricing_dimensions',jsonb_build_array(pd.mass_power,pd.length_power,pd.time_power,pd.temperature_power,pd.amount_power,pd.current_power,pd.luminous_power))
 INTO STRICT delivery FROM trading.crude_instruments i
 JOIN market_data.crude_valuation_assignments a ON(a.catalog_id,a.revision_id,a.code)=(i.catalog_id,i.definition_revision_id,i.assignment_code)
 JOIN ref_data.crude_grades g ON(g.catalog_id,g.revision_id,g.code)=(a.delivery_catalog_id,a.delivery_revision_id,a.grade_code)
 JOIN ref_data.quantity_specifications dq ON(dq.catalog_id,dq.revision_id,dq.code)=(g.catalog_id,g.revision_id,g.quantity_code)
 JOIN ref_data.dimensions dd ON(dd.catalog_id,dd.revision_id,dd.code)=(dq.catalog_id,dq.revision_id,dq.dimension_code)
 JOIN ref_data.quantity_specifications pq ON(pq.catalog_id,pq.revision_id,pq.code)=(a.reference_catalog_id,a.reference_revision_id,result#>>'{head,quantity_code}')
 JOIN ref_data.dimensions pd ON(pd.catalog_id,pd.revision_id,pd.code)=(pq.catalog_id,pq.revision_id,pq.dimension_code)
 WHERE(i.catalog_id,i.instrument_id)=(catalog,instrument);
 SELECT a.* INTO STRICT terms FROM trading.crude_memberships m JOIN trading.crude_assessment_sides a ON(a.catalog_id,a.side_id)=(m.catalog_id,m.side_id)
  WHERE(m.catalog_id,m.instrument_id,m.slot)=(catalog,instrument,1);
 SELECT h.schedule_id INTO STRICT schedule FROM trading.instrument_side_schedules h WHERE(h.catalog_id,h.instrument_id,h.slot)=(catalog,instrument,1);
 IF NOT security.side_schedule_visible(catalog,schedule) OR NOT security.reference_access(terms.reference_catalog_id,'ReadMarketData') OR
  NOT security.reference_version_visible(terms.reference_catalog_id,terms.reference_revision_id) THEN RAISE EXCEPTION 'crude_indexed_reference';END IF;
 result=result||jsonb_build_object('profile','crude_indexed_receipt_cash_v1','assessment',to_jsonb(terms),'delivery',delivery,'scheduleId',schedule,
  'determinations',coalesce((SELECT jsonb_agg(to_jsonb(d)||jsonb_build_object('effective_at',e.effective_at,'version',e.version,'business_key',e.business_key,'evidence',e.evidence,
   'price',to_jsonb(p),'observations',coalesce((SELECT jsonb_agg(to_jsonb(o)||jsonb_build_object('observedAt',v.observed_at,'value',trim_scale(v.value)::text,'correctsId',v.corrects_id,'publicationState',v.publication_state) ORDER BY o.ordinal)
    FROM trading.crude_assessment_price_observations o JOIN market_data.observations v ON(v.catalog_id,v.id)=(o.source_catalog_id,o.observation_id)
    WHERE(o.catalog_id,o.price_id)=(p.catalog_id,p.id)),'[]'::jsonb)) ORDER BY d.ordinal)
   FROM trading.crude_indexed_determinations d JOIN trading.crude_operational_events e ON(e.catalog_id,e.id,e.trade_id)=(d.catalog_id,d.id,d.trade_id)
   JOIN trading.crude_assessment_prices p ON(p.catalog_id,p.id)=(d.catalog_id,d.price_id)
   WHERE(d.catalog_id,d.trade_id)=(catalog,trade) AND security.trading_visible(e.catalog_id,e.publication_order,e.effective_at)),'[]'::jsonb),
  'documents',coalesce((SELECT jsonb_agg(to_jsonb(d)||jsonb_build_object('effective_at',e.effective_at,'version',e.version,'business_key',e.business_key,'evidence',e.evidence,
   'determinations',(SELECT jsonb_agg(l.determination_id ORDER BY l.determination_id) FROM trading.crude_indexed_document_lines l WHERE(l.catalog_id,l.document_id)=(d.catalog_id,d.id)),
   'adjusts',coalesce((SELECT jsonb_agg(a.prior_document_id ORDER BY a.prior_document_id) FROM trading.crude_indexed_document_adjustments a WHERE(a.catalog_id,a.document_id)=(d.catalog_id,d.id)),'[]'::jsonb)) ORDER BY e.version)
   FROM trading.crude_indexed_documents d JOIN trading.crude_operational_events e ON(e.catalog_id,e.id,e.trade_id)=(d.catalog_id,d.id,d.trade_id)
   WHERE(d.catalog_id,d.trade_id)=(catalog,trade) AND security.trading_visible(e.catalog_id,e.publication_order,e.effective_at)),'[]'::jsonb),
  'cashPayments',coalesce((SELECT jsonb_agg(to_jsonb(p)||jsonb_build_object('effective_at',e.effective_at,'version',e.version,'business_key',e.business_key,'evidence',e.evidence) ORDER BY e.version)
   FROM trading.crude_indexed_payments p JOIN trading.crude_operational_events e ON(e.catalog_id,e.id,e.trade_id)=(p.catalog_id,p.id,p.trade_id)
   WHERE(p.catalog_id,p.trade_id)=(catalog,trade) AND security.trading_visible(e.catalog_id,e.publication_order,e.effective_at)),'[]'::jsonb),
  'creditApplications',coalesce((SELECT jsonb_agg(to_jsonb(a)||jsonb_build_object('effective_at',e.effective_at,'version',e.version,'business_key',e.business_key,'evidence',e.evidence) ORDER BY e.version)
   FROM trading.crude_indexed_credit_applications a JOIN trading.crude_operational_events e ON(e.catalog_id,e.id,e.trade_id)=(a.catalog_id,a.id,a.trade_id)
   WHERE(a.catalog_id,a.trade_id)=(catalog,trade) AND security.trading_visible(e.catalog_id,e.publication_order,e.effective_at)),'[]'::jsonb));
 PERFORM security.require_crude_lifecycle(catalog,trade,false);
 IF security.market_access(catalog,'ReadMarketData') IS NOT TRUE THEN RAISE EXCEPTION 'crude_indexed_denied' USING ERRCODE='42501';END IF;
 RETURN result;
END$$;

-- This admission reader requires current authority and the caller's pinned
-- context. Historic accepted prices are read from their evidence rows above.
CREATE FUNCTION trading.crude_assessment_final_price(catalog uuid,instrument uuid,effective_at timestamptz,context uuid,as_of timestamptz) RETURNS jsonb
LANGUAGE plpgsql SET search_path=pg_catalog SET jit=off AS $$
DECLARE terms trading.crude_assessment_sides;schedule uuid;row record;heads uuid[];observation market_data.observations;
 numerator numeric=0;denominator numeric;divisor numeric;count_rows integer=0;pins jsonb='[]';market_prefix integer;cut timestamptz;
BEGIN
 SELECT a.* INTO STRICT terms FROM trading.crude_memberships m JOIN trading.crude_assessment_sides a ON(a.catalog_id,a.side_id)=(m.catalog_id,m.side_id)
  WHERE(m.catalog_id,m.instrument_id,m.slot)=(catalog,instrument,1);
 SELECT h.schedule_id INTO STRICT schedule FROM trading.instrument_side_schedules h WHERE(h.catalog_id,h.instrument_id,h.slot)=(catalog,instrument,1);
 PERFORM security.read_instrument_side_schedule_headers(catalog,instrument,context,as_of);
 SELECT m.known_through,t.known_at INTO market_prefix,cut FROM security.operation_knowledge t
  JOIN security.operation_markets m ON(m.catalog_id,m.context_id)=(t.catalog_id,t.id)
  WHERE(t.catalog_id,t.id,t.effective_on)=(catalog,context,(as_of AT TIME ZONE 'UTC')::date);
 IF market_prefix IS NULL OR cut IS NULL OR security.market_access(catalog,'ReadMarketData') IS NOT TRUE
 THEN RAISE EXCEPTION 'crude_indexed_context';END IF;
 FOR row IN SELECT (r.parameters->>'observationOrdinal')::integer observation_ordinal,
   (r.parameters->>'sampleAt')::timestamptz sample_at,s.* FROM trading.side_schedule_rows r
  JOIN trading.side_schedule_bindings s ON(s.catalog_id,s.schedule_id,s.row_ordinal,s.port,s.kind)=(r.catalog_id,r.schedule_id,r.ordinal,'settlement','settlement_source')
  WHERE(r.catalog_id,r.schedule_id,r.operation)=(catalog,schedule,'assessment_price') ORDER BY r.ordinal LOOP
  IF row.sample_at>effective_at THEN RAISE EXCEPTION 'crude_assessment_unfixed';END IF;
  IF row.source_catalog_id<>catalog THEN RAISE EXCEPTION 'crude_indexed_reference';END IF;
  SELECT array_agg(o.id ORDER BY o.id) INTO heads FROM market_data.observations o
   JOIN market_data.knowledge_events e ON(e.catalog_id,e.observation_id)=(o.catalog_id,o.id)
   JOIN market_data.market_knowledge_receipts k ON(k.catalog_id,k.event_order,k.publication_xid)=(e.catalog_id,e.event_order,e.publication_xid)
   WHERE(o.catalog_id,o.definition_revision_id,o.series_id,o.source_code,o.role,o.observed_at)=
    (row.source_catalog_id,row.definition_revision_id,row.series_id,row.source_code,
     CASE row.coordinate WHEN 'TraderMark' THEN 'trader_mark' WHEN 'DailySettlement' THEN 'daily_settlement' END,row.sample_at)
    AND e.event_order<=market_prefix AND k.known_from<=cut AND NOT EXISTS(
     SELECT 1 FROM market_data.observations later
     JOIN market_data.knowledge_events le ON(le.catalog_id,le.observation_id)=(later.catalog_id,later.id)
     JOIN market_data.market_knowledge_receipts lk ON(lk.catalog_id,lk.event_order,lk.publication_xid)=(le.catalog_id,le.event_order,le.publication_xid)
     WHERE(later.catalog_id,later.corrects_id)=(o.catalog_id,o.id) AND le.event_order<=market_prefix AND lk.known_from<=cut);
  IF heads IS NULL THEN RAISE EXCEPTION 'crude_assessment_missing_final';END IF;
  IF cardinality(heads)<>1 THEN RAISE EXCEPTION 'crude_assessment_conflicting_heads';END IF;
  SELECT * INTO STRICT observation FROM market_data.observations o WHERE(o.catalog_id,o.id)=(row.source_catalog_id,heads[1]);
  IF observation.publication_state<>'final' THEN RAISE EXCEPTION 'crude_assessment_missing_final';END IF;
  numerator=numerator+observation.value*1000000000000000000;count_rows=count_rows+1;
  pins=pins||jsonb_build_array(jsonb_build_object('ordinal',row.observation_ordinal,'scheduleId',schedule,'rowOrdinal',row.row_ordinal,
   'sourceCatalogId',observation.catalog_id,'observationId',observation.id,'observedAt',observation.observed_at,'value',trim_scale(observation.value)::text));
 END LOOP;
 IF count_rows NOT BETWEEN 1 AND 31 THEN RAISE EXCEPTION 'crude_assessment_evidence';END IF;
 numerator=numerator+terms.differential*count_rows*1000000000000000000;
 denominator=count_rows::numeric*1000000000000000000;divisor=gcd(abs(numerator),denominator);
 RETURN jsonb_build_object('numerator',div(numerator,divisor)::text,'denominator',div(denominator,divisor)::text,'observations',pins);
END$$;

ALTER FUNCTION security.read_crude_indexed_cash(uuid,uuid) OWNER TO openetrm_security_owner;
ALTER FUNCTION trading.crude_assessment_final_price(uuid,uuid,timestamptz,uuid,timestamptz) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.read_crude_indexed_cash(uuid,uuid),trading.crude_assessment_final_price(uuid,uuid,timestamptz,uuid,timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.read_crude_indexed_cash(uuid,uuid) TO openetrm_runtime;
COMMIT;
