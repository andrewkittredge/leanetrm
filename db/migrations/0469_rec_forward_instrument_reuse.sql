-- D516: REC forward economic equivalence and unit-instrument reuse.
-- Forwards with identical canonical economic terms (excluding trade quantity, book,
-- tradeDate and parties) and identical retained Side memberships/schedules reuse
-- one instrument_id across trades while retaining per-trade binding_id, trade_facts
-- (D238) and trade-owned trading.rec_deliveries rows.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch WHERE id=true FOR UPDATE;

DO $guard$DECLARE target record;definition text;BEGIN
 FOR target IN SELECT * FROM(VALUES
  ('security.book_rec_forward(uuid,jsonb,jsonb,timestamp with time zone)','829af94fb3b61bfdbef9b1afe6df7ad73daea26a00ebffc824fc1451bb0f5684'),
  ('security.rec_forward_position_scope(uuid,uuid[],uuid[],uuid[])','b9c71c1e3115bfc008e98db370aada19887630ebb6d5c6947aedc45f20e21613'),
  ('security.read_rec_forward_positions(uuid,uuid[],uuid[],uuid[])','406486ba77745084f143b8402750caf12821bf1d56dd1fb9d95c4ec24749a16a')
 )v(signature,hash) LOOP
  definition=pg_get_functiondef(to_regprocedure(target.signature));
  IF definition IS NULL OR encode(sha256(convert_to(definition,'UTF8')),'hex')<>target.hash
  THEN RAISE EXCEPTION 'rec_forward_reuse_upgrade: unexpected %',target.signature USING ERRCODE='55000';END IF;
 END LOOP;
END$guard$;

-- Canonical instrument-level REC forward economics exclude trade quantity, book,
-- tradeDate and parties; direction signs stay on the instrument because certificate
-- count is unsigned positive and membership signs belong to RetainedRecForwardInstrument.
CREATE FUNCTION trading.rec_forward_economic_terms(value jsonb) RETURNS jsonb
 LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT jsonb_build_object('terms',(value->'terms')-'quantity'-'assignmentCode')
$$;

CREATE FUNCTION trading.rec_forward_economic_hash(value jsonb) RETURNS bytea
 LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT sha256(convert_to(trading.rec_forward_economic_terms(value)::text,'UTF8'))
$$;

DO $$DECLARE f regprocedure;BEGIN
 FOR f IN SELECT unnest(ARRAY[
  'trading.rec_forward_economic_terms(jsonb)'::regprocedure,
  'trading.rec_forward_economic_hash(jsonb)'::regprocedure
 ]) LOOP
  EXECUTE format('ALTER FUNCTION %s OWNER TO openetrm_security_owner',f);
  EXECUTE format('REVOKE ALL ON FUNCTION %s FROM PUBLIC',f);
 END LOOP;
END$$;

-- Additive columns preserve immutability triggers without rewriting historical rows.
ALTER TABLE trading.rec_forward_instruments
 ADD COLUMN economic_terms jsonb GENERATED ALWAYS AS (trading.rec_forward_economic_terms(terms)) STORED,
 ADD COLUMN economic_hash bytea GENERATED ALWAYS AS (trading.rec_forward_economic_hash(terms)) STORED;
CREATE INDEX rec_forward_instruments_economic_idx ON trading.rec_forward_instruments(catalog_id,economic_hash);

ALTER TABLE trading.rec_forward_trade_revisions
 ADD COLUMN binding_id uuid CHECK(binding_id IS NULL OR binding_id<>'00000000-0000-0000-0000-000000000000'::uuid),
 ADD COLUMN trade_facts jsonb CHECK(trade_facts IS NULL OR jsonb_typeof(trade_facts)='object'),
 ADD CONSTRAINT rec_forward_trade_revisions_binding_facts_check CHECK((binding_id IS NULL)=(trade_facts IS NULL));
CREATE UNIQUE INDEX rec_forward_trade_revisions_binding_key ON trading.rec_forward_trade_revisions(catalog_id,coalesce(binding_id,instrument_id));

CREATE OR REPLACE FUNCTION security.book_rec_forward(catalog uuid,request jsonb,prepared jsonb,at_time timestamptz) RETURNS jsonb
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE actor uuid;operation uuid;trade uuid;binding uuid;instrument uuid;existing_instrument uuid;book uuid;
 t jsonb;price jsonb;policy jsonb;payment jsonb;canonical_terms jsonb;canonical jsonb;econ_terms jsonb;econ_hash bytea;
 prior trading.rec_forward_booking_requests;existing trading.rec_forward_trade_revisions;assignment market_data.rec_valuation_assignments;
 mark ref_data.quote_specifications;quote ref_data.quote_specifications;staged trading.side_schedule_requests;member record;
 sched0 uuid;side0 uuid;sched1 uuid;side1 uuid;
 from_at timestamptz;to_at timestamptz;vintage_first date;vintage_last date;count_value numeric;fixed numeric;physical integer;cash integer;
 publication integer;outcome jsonb;trade_number integer;instrument_number integer;booking jsonb;inst_effective_at timestamptz;
BEGIN
 actor=security.rec_forward_scope(catalog,true);
 IF trading.rec_keys(request,ARRAY['context','operationId','tradeId','ownerId','bookId','tradeDate','legalEntityId','legalEntityRevision','counterpartyId','counterpartyRevision','terms']) IS NOT TRUE
  OR EXISTS(SELECT 1 FROM jsonb_each(request)e WHERE jsonb_typeof(e.value) IS DISTINCT FROM CASE
   WHEN e.key IN('context','terms') THEN 'object' WHEN e.key IN('legalEntityRevision','counterpartyRevision') THEN 'number' ELSE 'string' END)
  OR jsonb_typeof(request->'context') IS DISTINCT FROM 'object' OR request#>>'{context,convention}' IS DISTINCT FROM 'rec_forward_v1'
  OR (request->'context')-ARRAY['snapshotId','convention','knowledgeMode','contextId']<>'{}'::jsonb
  OR NOT(request->'context' ?& ARRAY['snapshotId','convention','knowledgeMode'])
  OR EXISTS(SELECT 1 FROM jsonb_each(request->'context')e WHERE jsonb_typeof(e.value) IS DISTINCT FROM CASE WHEN e.key='contextId' THEN 'null' ELSE 'string' END)
  OR request#>>'{context,knowledgeMode}' IS DISTINCT FROM 'current' OR nullif(request#>>'{context,contextId}','') IS NOT NULL
  OR request->>'legalEntityRevision' !~ '^[1-9][0-9]{0,9}$' OR request->>'counterpartyRevision' !~ '^[1-9][0-9]{0,9}$'
  OR at_time IS NULL OR NOT isfinite(at_time) OR at_time>clock_timestamp()
  OR request->>'tradeDate' !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$'
  OR request->>'ownerId' IS DISTINCT FROM security.rec_trade_owner(catalog) OR pg_column_size(request)>32768
 THEN RAISE EXCEPTION 'rec_forward_input';END IF;
 IF(request#>>'{context,snapshotId}')::uuid='00000000-0000-0000-0000-000000000000' THEN RAISE EXCEPTION 'rec_forward_input';END IF;
 operation=(request->>'operationId')::uuid;trade=(request->>'tradeId')::uuid;book=(request->>'bookId')::uuid;
 IF operation IS NULL OR trade IS NULL OR book IS NULL OR operation='00000000-0000-0000-0000-000000000000' OR trade='00000000-0000-0000-0000-000000000000' OR book='00000000-0000-0000-0000-000000000000'
 THEN RAISE EXCEPTION 'rec_forward_input';END IF;
 PERFORM pg_advisory_xact_lock(730849102);PERFORM security.rec_forward_scope(catalog,true);
 SELECT * INTO prior FROM trading.rec_forward_booking_requests WHERE(catalog_id,actor_id,operation_id)=(catalog,actor,operation);
 IF FOUND THEN IF prior.command IS DISTINCT FROM request THEN RAISE EXCEPTION 'rec_forward_request_conflict';END IF;RETURN prior.outcome;END IF;
 IF EXISTS(SELECT 1 FROM trading.trades WHERE(catalog_id,operation_id)=(catalog,operation)) THEN RAISE EXCEPTION 'rec_forward_request_conflict';END IF;
 t=request->'terms';
 IF trading.rec_keys(t,ARRAY['definitionRevisionId','assignmentCode','productCode','vintageFrom','vintageTo','deliveryFrom','deliveryTo','quantity','physicalDirection','considerationDirection','consideration','paymentRule','calendarPolicy','discounting']) IS NOT TRUE
  OR EXISTS(SELECT 1 FROM jsonb_each(t)e WHERE jsonb_typeof(e.value) IS DISTINCT FROM CASE
   WHEN e.key IN('consideration','paymentRule','calendarPolicy') THEN 'object' WHEN e.key='discounting' THEN 'boolean' ELSE 'string' END)
  OR t->'discounting' IS DISTINCT FROM 'false'::jsonb OR t->>'quantity' !~ '^[0-9]+(\.0+)?$' OR length(t->>'quantity')>32
 THEN RAISE EXCEPTION 'rec_forward_input';END IF;
 count_value=(t->>'quantity')::numeric;
 IF count_value IS NULL OR count_value<=0 OR count_value>9223372036854775807 OR count_value<>trunc(count_value) THEN RAISE EXCEPTION 'rec_forward_quantity';END IF;
 IF t->>'deliveryFrom' !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}T00:00:00(\.0{1,7})?(Z|\+00:00)$'
  OR t->>'deliveryTo' !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}T00:00:00(\.0{1,7})?(Z|\+00:00)$'
  OR t->>'vintageFrom' !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$' OR t->>'vintageTo' !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$'
 THEN RAISE EXCEPTION 'rec_forward_input';END IF;
 from_at=(t->>'deliveryFrom')::timestamptz;to_at=(t->>'deliveryTo')::timestamptz;
 vintage_first=(t->>'vintageFrom')::date;vintage_last=(t->>'vintageTo')::date;
 IF from_at<=at_time OR to_at-from_at<>interval '1 day' OR NOT isfinite(from_at) OR NOT isfinite(to_at)
  OR vintage_first>=vintage_last THEN RAISE EXCEPTION 'rec_delivery_lifecycle';END IF;
 physical=CASE t->>'physicalDirection' WHEN 'receive' THEN 1 WHEN 'deliver' THEN -1 END;
 cash=CASE t->>'considerationDirection' WHEN 'receive' THEN 1 WHEN 'pay' THEN -1 END;
 IF physical IS NULL OR cash IS NULL OR cash<>-physical THEN RAISE EXCEPTION 'rec_forward_direction';END IF;
 payment=t->'paymentRule';policy=t->'calendarPolicy';price=t->'consideration';
 IF trading.rec_keys(payment,ARRAY['frequency','rule','days','dayOfMonth','dayBasis','shortMonth','adjustment','calendar','implementation']) IS NOT TRUE
  OR payment->>'frequency' IS DISTINCT FROM 'monthly' OR payment->>'rule' IS DISTINCT FROM 'days_after_period_end'
  OR payment->>'dayBasis' IS DISTINCT FROM 'calendar_days' OR payment->>'adjustment' IS DISTINCT FROM 'unadjusted'
  OR payment->>'implementation' IS DISTINCT FROM 'monthly_payment_date_rules_v1' OR jsonb_typeof(payment->'days') IS DISTINCT FROM 'number'
  OR payment->>'days' !~ '^(0|[1-9][0-9]{0,2})$' OR(payment->>'days')::integer NOT BETWEEN 0 AND 366
  OR payment->'dayOfMonth' IS DISTINCT FROM 'null'::jsonb OR payment->'shortMonth' IS DISTINCT FROM 'null'::jsonb OR payment->'calendar' IS DISTINCT FROM 'null'::jsonb
  OR policy IS DISTINCT FROM '{"implementation":"side_calendar_policy_v1","delivery":{"applicable":false,"calendar":null},"observation":{"applicable":false,"calendar":null},"payment":{"applicable":false,"calendar":null}}'::jsonb
  OR trading.rec_keys(price,ARRAY['mode','quoteCode','fixedPrice','curveCode','contractId']) IS NOT TRUE
  OR jsonb_typeof(price->'mode') IS DISTINCT FROM 'string' OR jsonb_typeof(price->'quoteCode') IS DISTINCT FROM 'string'
 THEN RAISE EXCEPTION 'rec_forward_policy';END IF;
 IF(date_trunc('month',from_at AT TIME ZONE 'UTC')+interval '1 month'-interval '1 day'+make_interval(days=>(payment->>'days')::integer)) AT TIME ZONE 'UTC'<to_at
 THEN RAISE EXCEPTION 'rec_forward_policy';END IF;
 SELECT * INTO assignment FROM market_data.rec_valuation_assignments a
  WHERE(a.catalog_id,a.revision_id,a.code,a.product_code,a.vintage_from,a.vintage_to)=
   (catalog,(t->>'definitionRevisionId')::uuid,t->>'assignmentCode',t->>'productCode',vintage_first,vintage_last);
 IF NOT FOUND OR security.market_fact_visible(catalog,assignment.revision_id,NULL) IS NOT TRUE
  OR security.reference_access(assignment.reference_catalog_id,'ReadMarketData') IS NOT TRUE
  OR security.reference_version_visible(assignment.reference_catalog_id,assignment.reference_revision_id) IS NOT TRUE
 THEN RAISE EXCEPTION 'rec_forward_source' USING ERRCODE='42501';END IF;
 IF NOT EXISTS(SELECT 1 FROM market_data.contracts k
  WHERE(k.catalog_id,k.revision_id,k.id)=(catalog,assignment.revision_id,assignment.contract_id)
   AND k.delivery_from<=(from_at AT TIME ZONE 'UTC')::date AND k.delivery_to>=(to_at AT TIME ZONE 'UTC')::date)
 THEN RAISE EXCEPTION 'rec_forward_price';END IF;
 SELECT q.* INTO STRICT mark FROM market_data.curves c JOIN ref_data.quote_specifications q
  ON(q.catalog_id,q.revision_id,q.code)=(c.reference_catalog_id,c.reference_revision_id,c.quote_code)
  WHERE(c.catalog_id,c.revision_id,c.code)=(catalog,assignment.revision_id,assignment.curve_code);
 SELECT q.* INTO quote FROM ref_data.quote_specifications q WHERE(q.catalog_id,q.revision_id,q.code,q.kind,q.quantity_code,q.currency_code)=
  (assignment.reference_catalog_id,assignment.reference_revision_id,price->>'quoteCode','outright',mark.quantity_code,mark.currency_code);
 IF NOT FOUND THEN RAISE EXCEPTION 'rec_forward_price';END IF;
 IF price->>'mode'='fixed' THEN
  IF jsonb_typeof(price->'fixedPrice') IS DISTINCT FROM 'string' OR price->>'fixedPrice' !~ '^-?[0-9]+(\.[0-9]+)?$' OR length(price->>'fixedPrice')>80 OR price->'curveCode' IS DISTINCT FROM 'null'::jsonb OR price->'contractId' IS DISTINCT FROM 'null'::jsonb
  THEN RAISE EXCEPTION 'rec_forward_price';END IF;
  fixed=(price->>'fixedPrice')::numeric;
  IF fixed IS NULL OR abs(fixed)>=1e12 THEN RAISE EXCEPTION 'rec_forward_price';END IF;
 ELSIF price->>'mode'='selected_contract_flat_v1' THEN
  IF jsonb_typeof(price->'curveCode') IS DISTINCT FROM 'string' OR jsonb_typeof(price->'contractId') IS DISTINCT FROM 'string'
  THEN RAISE EXCEPTION 'rec_forward_price';END IF;
  IF price->'fixedPrice' IS DISTINCT FROM 'null'::jsonb OR NOT EXISTS(
   SELECT 1 FROM market_data.curves c JOIN market_data.curve_members m ON(m.catalog_id,m.revision_id,m.curve_code)=(c.catalog_id,c.revision_id,c.code)
   JOIN market_data.contracts k ON(k.catalog_id,k.revision_id,k.id)=(m.catalog_id,m.revision_id,m.contract_id)
   WHERE(c.catalog_id,c.revision_id,c.code,c.quote_code,k.id)=(catalog,assignment.revision_id,price->>'curveCode',quote.code,(price->>'contractId')::uuid)
    AND k.delivery_from<=(from_at AT TIME ZONE 'UTC')::date AND k.delivery_to>=(to_at AT TIME ZONE 'UTC')::date)
  THEN RAISE EXCEPTION 'rec_forward_price';END IF;
 ELSE RAISE EXCEPTION 'rec_forward_price';END IF;
 -- Canonical business value excludes calculation coordinates, retries and owner
 -- presentation tokens. Stable trade identity prevents accidental second trades (D238).
 canonical_terms=trading.operating_canonical_value(t);
 canonical=jsonb_build_object('bookId',book,'tradeDate',(request->>'tradeDate')::date,'legalEntityId',(request->>'legalEntityId')::uuid,
  'legalEntityRevision',(request->>'legalEntityRevision')::integer,'counterpartyId',(request->>'counterpartyId')::uuid,
  'counterpartyRevision',(request->>'counterpartyRevision')::integer,'terms',canonical_terms);
 econ_terms=jsonb_build_object('terms',canonical_terms-'quantity'-'assignmentCode');
 econ_hash=sha256(convert_to(econ_terms::text,'UTF8'));
 SELECT * INTO existing FROM trading.rec_forward_trade_revisions WHERE(catalog_id,trade_id)=(catalog,trade);
 IF FOUND THEN
  IF existing.actor_id<>actor OR canonical IS DISTINCT FROM coalesce(existing.trade_facts,
   (SELECT h.terms FROM trading.rec_forward_instruments h WHERE(h.catalog_id,h.instrument_id)=(catalog,existing.instrument_id))) THEN RAISE EXCEPTION 'rec_forward_revision_conflict';END IF;
  SELECT tr.reference_number,ir.reference_number INTO STRICT trade_number,instrument_number FROM trading.trade_references tr
   JOIN trading.instrument_references ir ON(ir.catalog_id,ir.instrument_id)=(tr.catalog_id,existing.instrument_id) WHERE(tr.catalog_id,tr.trade_id)=(catalog,trade);
  outcome=jsonb_build_object('operationId',operation,'tradeId',trade,'revision',1,'instrumentId',existing.instrument_id,'bindingId',coalesce(existing.binding_id,existing.instrument_id),
   'tradeReference','TR-'||lpad(trade_number::text,greatest(6,length(trade_number::text)),'0'),'instrumentReference','IN-'||lpad(instrument_number::text,greatest(6,length(instrument_number::text)),'0'),'changed',false);
  INSERT INTO trading.rec_forward_booking_requests VALUES(catalog,actor,operation,request,outcome);
  PERFORM security.rec_forward_scope(catalog,true);RETURN outcome;
 END IF;
 IF EXISTS(SELECT 1 FROM trading.trades WHERE(catalog_id,id)=(catalog,trade)) THEN RAISE EXCEPTION 'rec_forward_revision_conflict';END IF;
 booking=request-ARRAY['context','operationId','tradeId','ownerId','bookId','terms'];
 PERFORM security.require_trade_parties(catalog,booking,at_time);
 IF NOT EXISTS(SELECT 1 FROM trading.books b JOIN trading.portfolios p ON(p.catalog_id,p.id)=(b.catalog_id,b.portfolio_id)
  WHERE(b.catalog_id,b.id)=(catalog,book) AND b.effective_at<=at_time AND p.effective_at<=at_time)
 THEN RAISE EXCEPTION 'rec_forward_book';END IF;
 SELECT * INTO staged FROM trading.side_schedule_requests WHERE(catalog_id,request_id)=(catalog,operation);
 IF NOT FOUND OR staged.actor_id<>actor OR staged.command_hash<>sha256(convert_to(request::text,'UTF8')) OR staged.permission<>'BookTrade'
  OR staged.trade_id IS NOT NULL OR staged.expected_revision IS NOT NULL THEN RAISE EXCEPTION 'rec_forward_schedule';END IF;
 PERFORM security.lock_side_schedule_request(catalog,operation);
 IF trading.rec_keys(prepared,ARRAY['instrumentId','members']) IS NOT TRUE OR prepared->'members' IS DISTINCT FROM
  '[{"slot":0,"name":"physical_delivery"},{"slot":1,"name":"consideration"}]'::jsonb
  OR(SELECT count(*) FROM trading.side_schedule_request_items WHERE(catalog_id,request_id)=(catalog,operation))<>2
 THEN RAISE EXCEPTION 'rec_forward_schedule';END IF;
 instrument=(prepared->>'instrumentId')::uuid;
 IF instrument IS NULL OR instrument='00000000-0000-0000-0000-000000000000' THEN RAISE EXCEPTION 'rec_forward_input';END IF;
 SELECT i.schedule_id,h.side_id INTO STRICT sched0,side0 FROM trading.side_schedule_request_items i JOIN trading.side_schedules h
  ON(h.catalog_id,h.id)=(i.catalog_id,i.schedule_id) WHERE(i.catalog_id,i.request_id,i.slot)=(catalog,operation,0);
 SELECT i.schedule_id,h.side_id INTO STRICT sched1,side1 FROM trading.side_schedule_request_items i JOIN trading.side_schedules h
  ON(h.catalog_id,h.id)=(i.catalog_id,i.schedule_id) WHERE(i.catalog_id,i.request_id,i.slot)=(catalog,operation,1);
 SELECT coalesce(max(publication_order),0)+1 INTO publication FROM trading.publications WHERE catalog_id=catalog;
 INSERT INTO trading.publications VALUES(catalog,publication,pg_current_xact_id());
 binding=gen_random_uuid();
 SELECT least(at_time,coalesce(min(effective_from::timestamp AT TIME ZONE 'UTC'),at_time)) INTO inst_effective_at
  FROM market_data.revision_periods WHERE(catalog_id,revision_id)=(catalog,assignment.revision_id);
 -- Equivalent certificate forwards with identical canonical terms, retained Sides and
 -- retained schedules reuse one instrument_id while keeping per-trade deliveries (D516),
 -- provided the existing instrument is already effective at at_time (D375).
 SELECT h.instrument_id INTO existing_instrument
  FROM trading.rec_forward_instruments h
  JOIN trading.instruments i ON(i.catalog_id,i.id)=(h.catalog_id,h.instrument_id)
  JOIN trading.rec_forward_memberships m0 ON(m0.catalog_id,m0.instrument_id,m0.slot)=(h.catalog_id,h.instrument_id,0)
  JOIN trading.rec_forward_memberships m1 ON(m1.catalog_id,m1.instrument_id,m1.slot)=(h.catalog_id,h.instrument_id,1)
  JOIN trading.instrument_side_schedules is0 ON(is0.catalog_id,is0.instrument_id,is0.slot)=(h.catalog_id,h.instrument_id,0)
  JOIN trading.instrument_side_schedules is1 ON(is1.catalog_id,is1.instrument_id,is1.slot)=(h.catalog_id,h.instrument_id,1)
  WHERE h.catalog_id=catalog AND h.economic_hash=econ_hash AND h.economic_terms=econ_terms AND i.effective_at<=at_time
   AND(m0.side_id,m0.coefficient)=(side0,physical) AND(m1.side_id,m1.coefficient)=(side1,cash)
   AND(is0.side_id,is0.schedule_id)=(side0,sched0) AND(is1.side_id,is1.schedule_id)=(side1,sched1)
  ORDER BY h.instrument_id ASC LIMIT 1;
 IF existing_instrument IS NOT NULL THEN
  instrument=existing_instrument;
  PERFORM trading.require_rec_forward_program_shape(catalog,sched0,0,instrument);
  PERFORM trading.require_rec_forward_program_shape(catalog,sched1,1,instrument);
 ELSE
  INSERT INTO trading.instruments VALUES(catalog,instrument,publication,inst_effective_at);
  INSERT INTO trading.rec_forward_instruments(catalog_id,instrument_id,definition_revision_id,reference_catalog_id,reference_revision_id,
   assignment_code,product_code,vintage_from,vintage_to,delivery_from,delivery_to,consideration_quote_code,consideration_mode,fixed_price,
   consideration_curve_code,consideration_contract_id,payment_rule,calendar_policy,discounting,terms)
  VALUES(catalog,instrument,assignment.revision_id,assignment.reference_catalog_id,assignment.reference_revision_id,
   assignment.code,assignment.product_code,vintage_first,vintage_last,from_at,to_at,quote.code,price->>'mode',fixed,price->>'curveCode',(price->>'contractId')::uuid,
   payment,policy,false,econ_terms);
  FOR member IN SELECT i.slot,i.schedule_id,h.side_id FROM trading.side_schedule_request_items i JOIN trading.side_schedules h
   ON(h.catalog_id,h.id)=(i.catalog_id,i.schedule_id) WHERE(i.catalog_id,i.request_id)=(catalog,operation) ORDER BY i.slot LOOP
   INSERT INTO trading.rec_forward_memberships VALUES(catalog,instrument,member.slot,member.side_id,CASE member.slot WHEN 0 THEN physical ELSE cash END);
   PERFORM trading.require_rec_forward_program_shape(catalog,member.schedule_id,member.slot,instrument);
  END LOOP;
 END IF;
 PERFORM security.stamp_trade_booking(catalog);
 INSERT INTO trading.trades VALUES(catalog,trade,book,operation,actor,request,publication,at_time);
 INSERT INTO trading.rec_forward_trade_revisions(catalog_id,trade_id,revision,instrument_id,book_id,operation_id,actor_id,quantity,
  physical_direction,cash_direction,trade_date,legal_entity_id,legal_entity_revision,counterparty_id,counterparty_revision,
  publication_order,effective_at,binding_id,trade_facts)
 VALUES(catalog,trade,1,instrument,book,operation,actor,count_value,physical,cash,
  (request->>'tradeDate')::date,(request->>'legalEntityId')::uuid,(request->>'legalEntityRevision')::integer,
  (request->>'counterpartyId')::uuid,(request->>'counterpartyRevision')::integer,publication,at_time,binding,canonical);
 INSERT INTO trading.rec_deliveries VALUES(catalog,gen_random_uuid(),trade,1,instrument,0,side0,sched0,
  assignment.reference_catalog_id,assignment.reference_revision_id,assignment.product_code,vintage_first,vintage_last,count_value,from_at,to_at,physical);
 SELECT tr.reference_number,ir.reference_number INTO STRICT trade_number,instrument_number FROM trading.trade_references tr
  JOIN trading.instrument_references ir ON(ir.catalog_id,ir.instrument_id)=(tr.catalog_id,instrument) WHERE(tr.catalog_id,tr.trade_id)=(catalog,trade);
 outcome=jsonb_build_object('operationId',operation,'tradeId',trade,'revision',1,'instrumentId',instrument,'bindingId',binding,
  'tradeReference','TR-'||lpad(trade_number::text,greatest(6,length(trade_number::text)),'0'),'instrumentReference','IN-'||lpad(instrument_number::text,greatest(6,length(instrument_number::text)),'0'),'changed',true);
 INSERT INTO trading.rec_forward_booking_requests VALUES(catalog,actor,operation,request,outcome);
 PERFORM security.rec_forward_scope(catalog,true);RETURN outcome;
EXCEPTION WHEN invalid_text_representation OR invalid_datetime_format OR datetime_field_overflow OR numeric_value_out_of_range OR null_value_not_allowed
 THEN RAISE EXCEPTION 'rec_forward_input';
END$$;
ALTER FUNCTION security.book_rec_forward(uuid,jsonb,jsonb,timestamptz) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.book_rec_forward(uuid,jsonb,jsonb,timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.book_rec_forward(uuid,jsonb,jsonb,timestamptz) TO openetrm_runtime;

-- Patch position scope and position read surgically so ephemeral runtime-context bindings (0374/0376) stay exact
-- and read_rec_forward_positions projects explicit columns without duplicating binding_id.
DO $patch$DECLARE target record;definition text;BEGIN
 FOR target IN SELECT * FROM(VALUES
  ('security.rec_forward_position_scope(uuid,uuid[],uuid[],uuid[])',
   $b$'binding_id',r.instrument_id,'instrument_id',r.instrument_id,$b$,
   $a$'binding_id',coalesce(r.binding_id,r.instrument_id),'instrument_id',r.instrument_id,$a$),
  ('security.read_rec_forward_positions(uuid,uuid[],uuid[],uuid[])',
   $b$SELECT r.*,r.instrument_id binding_id,$b$,
   $a$SELECT r.catalog_id,r.trade_id,r.revision,r.instrument_id,r.book_id,r.operation_id,r.actor_id,r.quantity,r.physical_direction,r.cash_direction,r.trade_date,r.legal_entity_id,r.legal_entity_revision,r.counterparty_id,r.counterparty_revision,r.publication_order,r.effective_at,coalesce(r.binding_id,r.instrument_id) binding_id,$a$)
 )v(signature,before_text,after_text) LOOP
  definition=pg_get_functiondef(to_regprocedure(target.signature));
  IF(length(definition)-length(replace(definition,target.before_text,'')))/length(target.before_text)<>1
  THEN RAISE EXCEPTION 'rec_forward_reuse_upgrade: unexpected text in %',target.signature USING ERRCODE='55000';END IF;
  EXECUTE replace(definition,target.before_text,target.after_text);
 END LOOP;
END$patch$;
COMMIT;
