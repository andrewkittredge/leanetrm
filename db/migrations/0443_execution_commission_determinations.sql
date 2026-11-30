-- D494: commission determinations. A booking or amendment determines each applicable commission of the revision it wrote,
-- in the same transaction; Determine commissions determines a revision's fees later. The managed calculation supplies each
-- result and this writer selects the row and recomputes the amount independently. A determined nonzero fee owns ordinary
-- trade cash; earlier revisions' determined fees are reversed, in the book they were charged to, at their payment dates.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

CREATE TABLE settlement_data.execution_commission_determinations(
 catalog_id uuid NOT NULL,id uuid NOT NULL,trade_id uuid NOT NULL,revision integer NOT NULL CHECK(revision>0),
 product text NOT NULL CHECK(product IN('futures','futures_option')),
 kind text NOT NULL CHECK(kind IN('execution_commission','clearing_commission')),
 entry text NOT NULL CHECK(entry IN('determination','reversal')),
 status text NOT NULL CHECK(status IN('determined','unassessed')),
 reason text CHECK(reason IN('no_schedule_row','position_effect_missing','notional_unavailable')),
 row_id uuid,row_revision integer,reverses_id uuid,
 lots ref_data.exact_number,position_effect text CHECK(position_effect IN('open','close')),
 lot_quantity ref_data.exact_number,execution_price ref_data.exact_number,multiplier ref_data.exact_number,
 exact_amount ref_data.exact_number,amount ref_data.exact_number,payment_date date,cash_binding_id uuid,
 origin text NOT NULL CHECK(origin IN('booking','amendment','determination')),
 actor_id uuid NOT NULL REFERENCES security.principals(id),publication_order integer NOT NULL,effective_at ref_data.instant NOT NULL,
 PRIMARY KEY(catalog_id,id),UNIQUE(catalog_id,trade_id,id),
 CHECK((status='unassessed')=(reason IS NOT NULL)),
 CHECK(status='unassessed' OR(row_id IS NOT NULL AND row_revision IS NOT NULL AND exact_amount IS NOT NULL AND amount IS NOT NULL AND payment_date IS NOT NULL)),
 CHECK(status='determined' OR(row_id IS NULL AND exact_amount IS NULL AND amount IS NULL AND payment_date IS NULL)),
 CHECK((entry='reversal')=(reverses_id IS NOT NULL)),
 CHECK(entry='determination' OR status='determined'),
 CHECK((cash_binding_id IS NOT NULL)=(status='determined' AND amount<>0)),
 CHECK(entry='reversal' OR amount IS NULL OR amount<=0),
 -- Only a revision that recorded brokers is determined.
 FOREIGN KEY(catalog_id,trade_id,revision) REFERENCES trading.execution_brokers(catalog_id,trade_id,revision),
 FOREIGN KEY(catalog_id,row_id,row_revision) REFERENCES trading.execution_commission_rows(catalog_id,id,revision),
 FOREIGN KEY(catalog_id,trade_id,reverses_id) REFERENCES settlement_data.execution_commission_determinations(catalog_id,trade_id,id),
 FOREIGN KEY(catalog_id,trade_id,cash_binding_id) REFERENCES trading.cash_payment_memberships(catalog_id,trade_id,binding_id),
 FOREIGN KEY(catalog_id,trade_id) REFERENCES trading.trades(catalog_id,id),
 FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order)
);
-- One determined fee per revision and kind, and each determined fee reversed at most once.
CREATE UNIQUE INDEX execution_commission_determined ON settlement_data.execution_commission_determinations(catalog_id,trade_id,revision,kind)
 WHERE entry='determination' AND status='determined';
CREATE UNIQUE INDEX execution_commission_reversed ON settlement_data.execution_commission_determinations(catalog_id,reverses_id) WHERE entry='reversal';
CREATE TABLE settlement_data.execution_commission_requests(
 catalog_id uuid NOT NULL REFERENCES market_data.catalogs(id),actor_id uuid NOT NULL REFERENCES security.principals(id),operation_id uuid NOT NULL,
 command_hash bytea NOT NULL,outcome jsonb NOT NULL,PRIMARY KEY(catalog_id,actor_id,operation_id)
);
DO $tables$DECLARE t text;BEGIN
 FOREACH t IN ARRAY ARRAY['execution_commission_determinations','execution_commission_requests'] LOOP
  EXECUTE format('ALTER TABLE settlement_data.%I OWNER TO openetrm_security_owner',t);
  EXECUTE format('ALTER TABLE settlement_data.%I ENABLE ROW LEVEL SECURITY',t);
  EXECUTE format('ALTER TABLE settlement_data.%I FORCE ROW LEVEL SECURITY',t);
  EXECUTE format('CREATE POLICY owner_access ON settlement_data.%I TO openetrm_security_owner USING(true) WITH CHECK(true)',t);
  EXECUTE format('GRANT SELECT,INSERT ON settlement_data.%I TO openetrm_security_owner',t);
  EXECUTE format('CREATE TRIGGER immutable_record BEFORE UPDATE OR DELETE ON settlement_data.%I FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt()',t);
 END LOOP;
END$tables$;
CREATE POLICY scoped_read ON settlement_data.execution_commission_determinations FOR SELECT TO openetrm_runtime USING(
 security.trading_visible(catalog_id,publication_order,effective_at));
GRANT SELECT ON settlement_data.execution_commission_determinations TO openetrm_runtime;

-- Whether this transaction is a writer's: a request context over working data with booking or amendment authority. The
-- facts below are current facts, so no historical or anonymous reader receives them.
CREATE FUNCTION security.execution_commission_writer(catalog uuid,permission text) RETURNS boolean
LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT security.trading_access(catalog,'ReadTrades') AND security.trading_access(catalog,permission) AND EXISTS(
  SELECT 1 FROM security.request_contexts c WHERE c.backend_pid=pg_backend_pid() AND c.transaction_id=pg_current_xact_id_if_assigned()
   AND c.runtime_login=session_user AND c.market_context_id IS NULL)
$$;

-- The facts a determination reads for the trade's current head revision: its product, lots, trade date, book, brokers,
-- position effect, product key, whether an option event booked it and, for futures, the per-notional quantities execution
-- P&L uses.
CREATE FUNCTION security.execution_commission_inputs(catalog uuid,trade uuid) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE result jsonb;
BEGIN
 IF NOT(security.execution_commission_writer(catalog,'BookTrade') OR security.execution_commission_writer(catalog,'AmendTrade'))
 THEN RAISE EXCEPTION 'commission_denied' USING ERRCODE='42501';END IF;
 WITH head AS(
  SELECT 'futures' AS product,r.revision,r.lots,r.execution_price AS price,coalesce(r.trade_date,f.trade_date) AS trade_date,r.book_id,
   r.publication_order,r.effective_at,m.reference_catalog_id,m.reference_revision_id,s.product_code,
   CASE WHEN p.lot_basis='fixed_total' THEN p.contract_size ELSE l.amount END AS lot_quantity,p.quote_multiplier AS multiplier,p.quote_currency_code AS currency
  FROM trading.trade_revisions r
  LEFT JOIN trading.booking_facts f ON(f.catalog_id,f.trade_id)=(r.catalog_id,r.trade_id)
  JOIN trading.futures_revision_markets m ON(m.catalog_id,m.trade_id,m.revision)=(r.catalog_id,r.trade_id,r.revision)
  JOIN ref_data.futures_series s ON(s.catalog_id,s.revision_id,s.code)=(m.reference_catalog_id,m.reference_revision_id,m.series_code)
  JOIN ref_data.futures_products p ON(p.catalog_id,p.revision_id,p.code)=(s.catalog_id,s.revision_id,s.product_code)
  LEFT JOIN ref_data.futures_lot_resolutions l ON(l.catalog_id,l.revision_id,l.series_code)=(s.catalog_id,s.revision_id,s.code)
  WHERE(r.catalog_id,r.trade_id)=(catalog,trade)
  UNION ALL
  SELECT 'futures_option',o.revision,o.lots,o.premium,o.trade_date,o.book_id,o.publication_order,o.effective_at,
   x.reference_catalog_id,x.reference_revision_id,os.product_code,NULL,NULL,NULL
  FROM trading.futures_option_trade_revisions o
  JOIN trading.futures_option_references x ON(x.catalog_id,x.instrument_id)=(o.catalog_id,o.option_instrument_id)
  JOIN ref_data.futures_option_series os ON(os.catalog_id,os.revision_id,os.code)=(x.reference_catalog_id,x.reference_revision_id,x.series_code)
  WHERE(o.catalog_id,o.trade_id)=(catalog,trade)
  ORDER BY revision DESC LIMIT 1)
 SELECT jsonb_build_object('product',h.product,'revision',h.revision,'lots',h.lots::text,'executionPrice',h.price::text,'tradeDate',h.trade_date,
  'bookId',h.book_id,'referenceCatalogId',h.reference_catalog_id,'referenceRevisionId',h.reference_revision_id,'productCode',h.product_code,
  'lotQuantity',h.lot_quantity::text,'multiplier',h.multiplier::text,'currency',h.currency,'brokersRecorded',b.trade_id IS NOT NULL,
  'publicationOrder',h.publication_order,'effectiveAt',h.effective_at,'clearingBrokerId',b.clearing_broker_id,'executingBrokerId',b.executing_broker_id,
  'positionEffect',b.position_effect,
  'eventBooked',EXISTS(SELECT 1 FROM trading.futures_option_events e WHERE(e.catalog_id,e.futures_trade_id)=(catalog,trade)),
  'fresh',(SELECT p.publication_xid=pg_current_xact_id() FROM trading.publications p WHERE(p.catalog_id,p.publication_order)=(catalog,h.publication_order)))
 INTO result FROM head h LEFT JOIN trading.execution_brokers b ON(b.catalog_id,b.trade_id,b.revision)=(catalog,trade,h.revision);
 RETURN result;
END$$;

-- Native recomputation of one commission under one row revision, independent of the managed calculation.
CREATE FUNCTION security.execution_commission_amount(r trading.execution_commission_rows,lots numeric,position_effect text,
 lot_quantity numeric,price numeric,multiplier numeric,reference_catalog uuid,reference_revision uuid,currency text,trade_date date) RETURNS jsonb
LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog AS $$
DECLARE charge numeric;exact numeric;scaled numeric;down numeric;rounded numeric;
BEGIN
 IF r.basis='per_round_turn_open_v1' AND position_effect IS NULL THEN RETURN jsonb_build_object('status','unassessed','reason','position_effect_missing');END IF;
 -- A per-notional fee needs a positive notional in the row's currency; no FX conversion or price sign is inferred.
 IF r.basis='per_notional_v1' AND((reference_catalog,reference_revision,currency) IS DISTINCT FROM(r.reference_catalog_id,r.reference_revision_id,r.currency_code) OR lot_quantity IS NULL OR lot_quantity<=0 OR multiplier IS NULL OR multiplier<=0
  OR price IS NULL OR price<=0) THEN RETURN jsonb_build_object('status','unassessed','reason','notional_unavailable');END IF;
 charge=CASE r.basis WHEN 'per_lot_per_side_v1' THEN r.rate*abs(lots) WHEN 'flat_per_execution_v1' THEN r.rate
  WHEN 'per_round_turn_open_v1' THEN CASE WHEN position_effect='open' THEN r.rate*abs(lots) ELSE 0 END
  ELSE r.rate*abs(lots)*lot_quantity*price*multiplier END;
 -- The same bound as the managed calculation: the value itself, not its declared scale, must fit 18 places.
 IF charge IS NULL OR scale(trim_scale(charge))>18 THEN RAISE EXCEPTION 'commission_determination' USING ERRCODE='P0001';END IF;
 exact=-charge;
 -- Once, to the row's minor units, ties to even.
 scaled=exact*power(10::numeric,r.decimal_places);down=floor(scaled);
 rounded=(CASE WHEN scaled-down>0.5 THEN down+1 WHEN scaled-down<0.5 THEN down WHEN mod(down,2)=0 THEN down ELSE down+1 END)/power(10::numeric,r.decimal_places);
 RETURN jsonb_build_object('status','determined','exactAmount',trim_scale(exact),'amount',trim_scale(round(rounded,r.decimal_places)),
  'paymentDate',CASE r.due_rule WHEN 'trade_date_utc_v1' THEN trade_date
   WHEN 'next_month_day_utc_v1' THEN(make_date(extract(year FROM trade_date)::integer,extract(month FROM trade_date)::integer,1)+interval '1 month')::date+r.due_parameter-1
   ELSE trade_date+r.due_parameter END);
END$$;

-- A revision's commissions as a read shows them. A future an option event booked is unassessed for every revision. A
-- revision without brokers is unassessed because no broker was recorded. Otherwise each applicable kind shows its latest
-- determination, or that it is not yet determined.
CREATE FUNCTION security.execution_commission_state(catalog uuid,trade uuid,selected_revision integer) RETURNS jsonb
LANGUAGE sql VOLATILE SET search_path=pg_catalog AS $$
 WITH brokers AS(SELECT * FROM trading.execution_brokers b WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,trade,selected_revision)),
 applicable AS(SELECT k FROM unnest(ARRAY['clearing_commission','execution_commission'])k
   WHERE k='clearing_commission' OR EXISTS(SELECT 1 FROM brokers WHERE executing_broker_id IS NOT NULL)),
 latest AS(SELECT DISTINCT ON(d.kind) d.* FROM settlement_data.execution_commission_determinations d
   WHERE(d.catalog_id,d.trade_id,d.revision,d.entry)=(catalog,trade,selected_revision,'determination') ORDER BY d.kind,d.publication_order DESC),
 unassessed AS(SELECT CASE WHEN EXISTS(SELECT 1 FROM trading.futures_option_events e WHERE(e.catalog_id,e.futures_trade_id)=(catalog,trade))
   THEN 'event_booked_future' WHEN NOT EXISTS(SELECT 1 FROM brokers) THEN 'no_broker_recorded' END AS reason)
 SELECT jsonb_build_object('revision',selected_revision,'commissions',CASE
  WHEN(SELECT reason FROM unassessed) IS NOT NULL THEN
   (SELECT jsonb_agg(jsonb_build_object('kind',k,'status','unassessed','reason',(SELECT reason FROM unassessed),
     'exactAmount',NULL,'amount',NULL,'currency',NULL,'currencyDisplay',NULL,'paymentDate',NULL,'row',NULL,'cash',NULL,'recordedAt',NULL) ORDER BY k)
    FROM unnest(ARRAY['clearing_commission','execution_commission'])k)
  ELSE coalesce((SELECT jsonb_agg(CASE WHEN l.id IS NULL THEN jsonb_build_object('kind',a.k,'status','undetermined','reason',NULL,
     'exactAmount',NULL,'amount',NULL,'currency',NULL,'currencyDisplay',NULL,'paymentDate',NULL,'row',NULL,'cash',NULL,'recordedAt',NULL)
    ELSE jsonb_build_object('kind',l.kind,'status',l.status,'reason',l.reason,'exactAmount',l.exact_amount::text,
     'amount',l.amount::text,'currency',r.currency_code,'currencyDisplay',cur.display_code,'paymentDate',l.payment_date,
     'row',CASE WHEN r.id IS NULL THEN NULL ELSE jsonb_build_object('id',r.id,'revision',r.revision,'basis',r.basis,'rate',r.rate::text) END,
     'cash',l.cash_binding_id,'recordedAt',k.known_from) END ORDER BY a.k)
    FROM applicable a LEFT JOIN latest l ON l.kind=a.k
    LEFT JOIN trading.execution_commission_rows r ON(r.catalog_id,r.id,r.revision)=(l.catalog_id,l.row_id,l.row_revision)
    LEFT JOIN ref_data.currencies cur ON(cur.catalog_id,cur.revision_id,cur.code)=(r.reference_catalog_id,r.reference_revision_id,r.currency_code)
    LEFT JOIN trading.knowledge_receipts k ON(k.catalog_id,k.publication_order)=(l.catalog_id,l.publication_order)),'[]'::jsonb) END)
$$;

-- The outcome a determination returns without reading anything managed: a retried Determine's first outcome, or, for a
-- booking or amendment, what a retry, an option-event future or a revision without brokers already states. Null means
-- the determination proceeds.
CREATE FUNCTION security.execution_commission_settled(catalog uuid,operation uuid,trade uuid,origin text) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE c security.request_contexts;receipt settlement_data.execution_commission_requests;facts jsonb;result jsonb;
BEGIN
 IF origin NOT IN('booking','amendment','determination') OR operation IS NULL THEN RAISE EXCEPTION 'commission_determination' USING ERRCODE='P0001';END IF;
 IF origin='determination' THEN
  IF security.execution_commission_writer(catalog,'AmendTrade') IS NOT TRUE THEN RAISE EXCEPTION 'commission_denied' USING ERRCODE='42501';END IF;
  PERFORM pg_advisory_xact_lock(730849102);
  IF security.execution_commission_writer(catalog,'AmendTrade') IS NOT TRUE THEN RAISE EXCEPTION 'commission_denied' USING ERRCODE='42501';END IF;
  SELECT * INTO c FROM security.request_contexts WHERE backend_pid=pg_backend_pid() AND transaction_id=pg_current_xact_id_if_assigned() AND runtime_login=session_user;
  SELECT * INTO receipt FROM settlement_data.execution_commission_requests r WHERE(r.catalog_id,r.actor_id,r.operation_id)=(catalog,c.actor_id,operation);
  IF FOUND THEN
   IF receipt.command_hash<>sha256(convert_to(jsonb_build_object('trade',trade,'origin',origin)::text,'UTF8'))
   THEN RAISE EXCEPTION 'commission_request_conflict' USING ERRCODE='P0001';END IF;
   RETURN receipt.outcome;
  END IF;
 END IF;
 facts=security.execution_commission_inputs(catalog,trade);
 IF facts IS NULL THEN RAISE EXCEPTION 'commission_determination' USING ERRCODE='P0001';END IF;
 IF origin<>'determination' AND(facts->>'fresh')::boolean IS NOT TRUE THEN
  RETURN security.execution_commission_state(catalog,trade,(facts->>'revision')::integer);
 END IF;
 IF(facts->>'eventBooked')::boolean OR NOT(facts->>'brokersRecorded')::boolean THEN
  result=security.execution_commission_state(catalog,trade,(facts->>'revision')::integer);
  IF origin='determination' THEN
   INSERT INTO settlement_data.execution_commission_requests VALUES(catalog,c.actor_id,operation,
    sha256(convert_to(jsonb_build_object('trade',trade,'origin',origin)::text,'UTF8')),result);
   IF security.execution_commission_writer(catalog,'AmendTrade') IS NOT TRUE THEN RAISE EXCEPTION 'commission_denied' USING ERRCODE='42501';END IF;
  END IF;
  RETURN result;
 END IF;
 RETURN NULL;
END$$;

CREATE FUNCTION security.determine_execution_commissions(catalog uuid,operation uuid,trade uuid,origin text,managed jsonb) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE c security.request_contexts;request_hash bytea;settled jsonb;facts jsonb;applied text;publication integer;commission text;
 broker uuid;chosen trading.execution_commission_rows;covering integer;native jsonb;supplied jsonb;
 prior settlement_data.execution_commission_determinations;latest settlement_data.execution_commission_determinations;
 cash_binding uuid;cash_instrument uuid;cash_book uuid;lots numeric;effective timestamptz;result jsonb;retained boolean;
BEGIN
 IF origin NOT IN('booking','amendment','determination') OR operation IS NULL OR managed IS NULL OR jsonb_typeof(managed)<>'array'
 THEN RAISE EXCEPTION 'commission_determination' USING ERRCODE='P0001';END IF;
 SELECT * INTO c FROM security.request_contexts WHERE backend_pid=pg_backend_pid() AND transaction_id=pg_current_xact_id_if_assigned() AND runtime_login=session_user;
 IF c.actor_id IS NULL THEN RAISE EXCEPTION 'commission_denied' USING ERRCODE='42501';END IF;
 IF c.market_context_id IS NOT NULL THEN RAISE EXCEPTION 'historical_read_only' USING ERRCODE='P0001';END IF;
 PERFORM pg_advisory_xact_lock(730849102);
 retained=origin='determination' AND EXISTS(SELECT 1 FROM settlement_data.execution_commission_requests r
  WHERE(r.catalog_id,r.actor_id,r.operation_id)=(catalog,c.actor_id,operation));
 -- A retry keeps its first outcome; a new no-op accepts no invented managed fee.
 settled=security.execution_commission_settled(catalog,operation,trade,origin);
 IF settled IS NOT NULL THEN
  IF NOT retained AND jsonb_array_length(managed)<>0 AND(SELECT bool_or(x->>'reason' IN('event_booked_future','no_broker_recorded'))
   FROM jsonb_array_elements(settled->'commissions')x) THEN RAISE EXCEPTION 'commission_determination' USING ERRCODE='P0001';END IF;
  RETURN settled;
 END IF;
 facts=security.execution_commission_inputs(catalog,trade);
 -- What the operation is follows from the revision, not from the caller: revision one is a booking, a later one an
 -- amendment, and a Determine determines the current head.
 applied=CASE WHEN origin='determination' THEN 'determination' WHEN(facts->>'revision')::integer=1 THEN 'booking' ELSE 'amendment' END;
 IF NOT security.execution_commission_writer(catalog,CASE applied WHEN 'booking' THEN 'BookTrade' ELSE 'AmendTrade' END)
 THEN RAISE EXCEPTION 'commission_denied' USING ERRCODE='42501';END IF;
 request_hash=sha256(convert_to(jsonb_build_object('trade',trade,'origin',origin)::text,'UTF8'));
 effective=(facts->>'effectiveAt')::timestamptz;lots=(facts->>'lots')::numeric;
 IF applied<>'determination' THEN publication=(facts->>'publicationOrder')::integer;END IF;
 -- Every earlier revision's determined fee that is not yet reversed is reversed, in its own book, at its own payment date.
 FOR prior IN SELECT d.* FROM settlement_data.execution_commission_determinations d
  WHERE(d.catalog_id,d.trade_id,d.entry,d.status)=(catalog,trade,'determination','determined') AND d.revision<(facts->>'revision')::integer
   AND NOT EXISTS(SELECT 1 FROM settlement_data.execution_commission_determinations x WHERE(x.catalog_id,x.reverses_id)=(catalog,d.id))
  ORDER BY d.publication_order
 LOOP
  IF publication IS NULL THEN publication=desk.publication(catalog);END IF;
  cash_binding=NULL;
  IF prior.amount<>0 THEN
   SELECT m.instrument_id,m.book_id INTO cash_instrument,cash_book FROM trading.cash_payment_memberships m
    WHERE(m.catalog_id,m.trade_id,m.binding_id)=(catalog,trade,prior.cash_binding_id);
   cash_binding=gen_random_uuid();
   INSERT INTO trading.cash_payment_memberships VALUES(catalog,trade,cash_binding,cash_instrument,cash_book,publication,effective);
  END IF;
  INSERT INTO settlement_data.execution_commission_determinations(catalog_id,id,trade_id,revision,product,kind,entry,status,row_id,row_revision,reverses_id,
   exact_amount,amount,payment_date,cash_binding_id,origin,actor_id,publication_order,effective_at)
  VALUES(catalog,gen_random_uuid(),trade,(facts->>'revision')::integer,prior.product,prior.kind,'reversal','determined',prior.row_id,prior.row_revision,prior.id,
   -prior.exact_amount,-prior.amount,prior.payment_date,cash_binding,applied,c.actor_id,publication,effective);
 END LOOP;
 FOREACH commission IN ARRAY ARRAY['clearing_commission','execution_commission'] LOOP
  broker=CASE commission WHEN 'clearing_commission' THEN(facts->>'clearingBrokerId')::uuid ELSE(facts->>'executingBrokerId')::uuid END;
  supplied=(SELECT m FROM jsonb_array_elements(managed)m WHERE m->>'kind'=commission);
  IF broker IS NULL THEN
   IF supplied IS NOT NULL THEN RAISE EXCEPTION 'commission_determination' USING ERRCODE='P0001';END IF;
   CONTINUE;
  END IF;
  latest=NULL;
  SELECT d.* INTO latest FROM settlement_data.execution_commission_determinations d
   WHERE(d.catalog_id,d.trade_id,d.revision,d.kind,d.entry)=(catalog,trade,(facts->>'revision')::integer,commission,'determination')
   ORDER BY d.publication_order DESC LIMIT 1;
  -- A determined fee stays as it is.
  IF latest.status='determined' THEN CONTINUE;END IF;
  SELECT count(*) INTO covering FROM(SELECT DISTINCT ON(r.id) r.* FROM trading.execution_commission_rows r
   WHERE(r.catalog_id,r.kind,r.broker_id,r.product,r.reference_catalog_id,r.product_code)
    =(catalog,commission,broker,facts->>'product',(facts->>'referenceCatalogId')::uuid,facts->>'productCode')
   ORDER BY r.id,r.revision DESC)h WHERE h.status='active' AND h.valid_from<=(facts->>'tradeDate')::date AND(h.valid_to IS NULL OR(facts->>'tradeDate')::date<h.valid_to);
  IF covering>1 THEN RAISE EXCEPTION 'commission_schedule_ambiguous' USING ERRCODE='P0001';END IF;
  chosen=NULL;
  SELECT h.* INTO chosen FROM(SELECT DISTINCT ON(r.id) r.* FROM trading.execution_commission_rows r
   WHERE(r.catalog_id,r.kind,r.broker_id,r.product,r.reference_catalog_id,r.product_code)
    =(catalog,commission,broker,facts->>'product',(facts->>'referenceCatalogId')::uuid,facts->>'productCode')
   ORDER BY r.id,r.revision DESC)h WHERE h.status='active' AND h.valid_from<=(facts->>'tradeDate')::date AND(h.valid_to IS NULL OR(facts->>'tradeDate')::date<h.valid_to);
  native=CASE WHEN chosen.id IS NULL THEN jsonb_build_object('status','unassessed','reason','no_schedule_row')
   ELSE security.execution_commission_amount(chosen,lots,facts->>'positionEffect',(facts->>'lotQuantity')::numeric,(facts->>'executionPrice')::numeric,
    (facts->>'multiplier')::numeric,(facts->>'referenceCatalogId')::uuid,(facts->>'referenceRevisionId')::uuid,facts->>'currency',(facts->>'tradeDate')::date) END;
  -- Only a determined fee cites the row it was determined under.
  IF native->>'status'='determined' THEN native=native||jsonb_build_object('rowId',chosen.id,'rowRevision',chosen.revision);END IF;
  -- The managed result must be this result exactly.
  IF supplied IS NULL OR supplied->>'status' IS DISTINCT FROM native->>'status' OR supplied->>'reason' IS DISTINCT FROM native->>'reason'
   OR(supplied->>'rowId')::uuid IS DISTINCT FROM(native->>'rowId')::uuid OR(supplied->>'rowRevision')::integer IS DISTINCT FROM(native->>'rowRevision')::integer
   OR(supplied->>'exactAmount')::numeric IS DISTINCT FROM(native->>'exactAmount')::numeric OR(supplied->>'amount')::numeric IS DISTINCT FROM(native->>'amount')::numeric
   OR(supplied->>'paymentDate')::date IS DISTINCT FROM(native->>'paymentDate')::date
  THEN RAISE EXCEPTION 'commission_determination' USING ERRCODE='P0001';END IF;
  -- Determining again while still unassessed for the same reason records nothing new.
  IF native->>'status'='unassessed' AND latest.status='unassessed' AND latest.reason=native->>'reason' THEN CONTINUE;END IF;
  IF publication IS NULL THEN publication=desk.publication(catalog);END IF;
  cash_binding=NULL;
  IF native->>'status'='determined' AND(native->>'amount')::numeric<>0 THEN
   cash_instrument=security.cash_payment_instrument_id(chosen.reference_catalog_id,chosen.reference_revision_id,chosen.currency_code,(native->>'paymentDate')::date);
   IF NOT EXISTS(SELECT 1 FROM trading.cash_payment_instruments i WHERE(i.catalog_id,i.instrument_id)=(catalog,cash_instrument)) THEN
    -- A currency and payment date identify a reusable cash definition with no business start, as margin cash does.
    INSERT INTO trading.instruments VALUES(catalog,cash_instrument,publication,TIMESTAMPTZ '0001-01-01 00:00:00+00');
    INSERT INTO trading.cash_payment_instruments(catalog_id,instrument_id,reference_catalog_id,reference_revision_id,currency_code,payment_date,payment_at,publication_order,effective_at)
    VALUES(catalog,cash_instrument,chosen.reference_catalog_id,chosen.reference_revision_id,chosen.currency_code,(native->>'paymentDate')::date,NULL,publication,TIMESTAMPTZ '0001-01-01 00:00:00+00');
   END IF;
   cash_binding=gen_random_uuid();
   INSERT INTO trading.cash_payment_memberships VALUES(catalog,trade,cash_binding,cash_instrument,(facts->>'bookId')::uuid,publication,effective);
  END IF;
  INSERT INTO settlement_data.execution_commission_determinations(catalog_id,id,trade_id,revision,product,kind,entry,status,reason,row_id,row_revision,
   lots,position_effect,lot_quantity,execution_price,multiplier,exact_amount,amount,payment_date,cash_binding_id,origin,actor_id,publication_order,effective_at)
  VALUES(catalog,gen_random_uuid(),trade,(facts->>'revision')::integer,facts->>'product',commission,'determination',native->>'status',native->>'reason',
   (native->>'rowId')::uuid,(native->>'rowRevision')::integer,lots,facts->>'positionEffect',
   CASE WHEN chosen.basis='per_notional_v1' THEN(facts->>'lotQuantity')::numeric END,CASE WHEN chosen.basis='per_notional_v1' THEN(facts->>'executionPrice')::numeric END,
   CASE WHEN chosen.basis='per_notional_v1' THEN(facts->>'multiplier')::numeric END,
   (native->>'exactAmount')::numeric,(native->>'amount')::numeric,(native->>'paymentDate')::date,cash_binding,applied,c.actor_id,publication,effective);
 END LOOP;
 IF EXISTS(SELECT 1 FROM jsonb_array_elements(managed)m WHERE m->>'kind' NOT IN('clearing_commission','execution_commission'))
 THEN RAISE EXCEPTION 'commission_determination' USING ERRCODE='P0001';END IF;
 result=security.execution_commission_state(catalog,trade,(facts->>'revision')::integer);
 IF origin='determination' THEN INSERT INTO settlement_data.execution_commission_requests VALUES(catalog,c.actor_id,operation,request_hash,result);END IF;
 IF NOT security.execution_commission_writer(catalog,CASE applied WHEN 'booking' THEN 'BookTrade' ELSE 'AmendTrade' END)
 THEN RAISE EXCEPTION 'commission_denied' USING ERRCODE='42501';END IF;
 RETURN result;
END$$;

ALTER FUNCTION security.execution_commission_writer(uuid,text) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.execution_commission_inputs(uuid,uuid) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.execution_commission_amount(trading.execution_commission_rows,numeric,text,numeric,numeric,numeric,uuid,uuid,text,date) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.execution_commission_state(uuid,uuid,integer) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.execution_commission_settled(uuid,uuid,uuid,text) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.determine_execution_commissions(uuid,uuid,uuid,text,jsonb) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.execution_commission_writer(uuid,text),security.execution_commission_inputs(uuid,uuid),
 security.execution_commission_amount(trading.execution_commission_rows,numeric,text,numeric,numeric,numeric,uuid,uuid,text,date),
 security.execution_commission_state(uuid,uuid,integer),security.execution_commission_settled(uuid,uuid,uuid,text),
 security.determine_execution_commissions(uuid,uuid,uuid,text,jsonb) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.execution_commission_inputs(uuid,uuid),security.execution_commission_state(uuid,uuid,integer),
 security.execution_commission_settled(uuid,uuid,uuid,text),security.determine_execution_commissions(uuid,uuid,uuid,text,jsonb) TO openetrm_runtime;
COMMIT;
