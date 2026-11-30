-- Separate custody certificates and immutable, component-owned cash facts.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);

-- The existing decimal half-even primitive now has a commodity-neutral name.
-- Its old entry point preserves the original fixed-crude numerical contract.
DO $guard$DECLARE helper pg_proc;BEGIN
 SELECT * INTO STRICT helper FROM pg_proc WHERE oid='trading.crude_round_cash(numeric,integer)'::regprocedure;
 IF md5(helper.prosrc)<>'f2f9f9b2ad9cfc1703f6185c84a71c95' OR helper.proowner<>current_user::regrole
  OR helper.prosecdef OR helper.proisstrict OR helper.proleakproof OR helper.proparallel<>'u' OR helper.provolatile<>'i'
  OR helper.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog'] OR helper.proacl IS NOT NULL
 THEN RAISE EXCEPTION 'lng_cash_facts_upgrade: unexpected helper %','trading.crude_round_cash(numeric,integer)';END IF;
END$guard$;
ALTER FUNCTION trading.crude_round_cash(numeric,integer) RENAME TO round_currency_minor_units;
CREATE FUNCTION trading.crude_round_cash(value numeric,places integer) RETURNS numeric
LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$SELECT trading.round_currency_minor_units(value,places)$$;

ALTER TABLE trading.lng_trade_revisions ADD UNIQUE(catalog_id,trade_id,revision,instrument_id);
ALTER TABLE trading.instrument_side_schedules ADD UNIQUE(catalog_id,instrument_id,slot,schedule_id);
CREATE TABLE trading.lng_cash_commands(
 catalog_id uuid NOT NULL,operation_id uuid NOT NULL,trade_id uuid NOT NULL,actor_id uuid NOT NULL REFERENCES security.principals(id),
 request jsonb NOT NULL CHECK(pg_column_size(request)<=16384),outcome jsonb NOT NULL,
 PRIMARY KEY(catalog_id,operation_id),UNIQUE(catalog_id,operation_id,trade_id,actor_id),
 FOREIGN KEY(catalog_id,trade_id) REFERENCES trading.trades(catalog_id,id)
);
CREATE TABLE trading.lng_operational_events(
 catalog_id uuid NOT NULL,id uuid NOT NULL,trade_id uuid NOT NULL,trade_revision integer NOT NULL,instrument_id uuid NOT NULL,
 version integer NOT NULL CHECK(version BETWEEN 1 AND 10000),
 kind text NOT NULL CHECK(kind IN('certificate','determination','document','payment','credit_application')),
 business_key text NOT NULL CHECK(length(btrim(business_key)) BETWEEN 1 AND 128),
 effective_at ref_data.instant NOT NULL,evidence text NOT NULL CHECK(length(btrim(evidence)) BETWEEN 1 AND 500),
 context_id uuid NOT NULL,actor_id uuid NOT NULL REFERENCES security.principals(id),publication_order integer NOT NULL,
 input_business_on date NOT NULL,input_known_at ref_data.instant NOT NULL,input_system_id text NOT NULL,input_timeline integer NOT NULL,
 PRIMARY KEY(catalog_id,id),UNIQUE(catalog_id,trade_id,version),UNIQUE(catalog_id,id,trade_id,instrument_id),
 CHECK(input_timeline>0 AND context_id=security.workspace_context_id(catalog_id,input_business_on,input_known_at)),
 FOREIGN KEY(catalog_id,trade_id,trade_revision,instrument_id) REFERENCES trading.lng_trade_revisions(catalog_id,trade_id,revision,instrument_id),
 FOREIGN KEY(catalog_id,instrument_id) REFERENCES trading.lng_cash_contracts(catalog_id,instrument_id),
 FOREIGN KEY(catalog_id,id,trade_id,actor_id) REFERENCES trading.lng_cash_commands(catalog_id,operation_id,trade_id,actor_id) DEFERRABLE INITIALLY DEFERRED,
 FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order)
);
CREATE TRIGGER capture_inputs BEFORE INSERT ON trading.lng_operational_events FOR EACH ROW
 EXECUTE FUNCTION security.record_owner_read_inputs('catalog_id','context_id','input');
CREATE TABLE trading.lng_cargo_certificates(
 catalog_id uuid NOT NULL,id uuid NOT NULL,trade_id uuid NOT NULL,instrument_id uuid NOT NULL,slot integer NOT NULL CHECK(slot=0),
 stage text NOT NULL CHECK(stage IN('load','discharge')),revision integer NOT NULL CHECK(revision>0),previous_id uuid,
 reference_catalog_id uuid NOT NULL,reference_revision_id uuid NOT NULL,product_code ref_data.code NOT NULL,
 quantity_code ref_data.code NOT NULL,energy_quantity_code ref_data.code NOT NULL,conversion_code ref_data.code,
 original_quantity ref_data.exact_number NOT NULL CHECK(original_quantity>0),gross_energy ref_data.exact_number NOT NULL CHECK(gross_energy>0),
 quality text NOT NULL CHECK(quality IN('conforming','off_specification','unassessed')),
 quality_evidence text NOT NULL CHECK(length(btrim(quality_evidence)) BETWEEN 1 AND 4096),completed_at ref_data.instant NOT NULL,
 PRIMARY KEY(catalog_id,id),UNIQUE(catalog_id,id,trade_id,instrument_id,stage),UNIQUE(catalog_id,trade_id,stage,revision),
 CHECK((revision=1)=(previous_id IS NULL)),
 CHECK((quantity_code=energy_quantity_code AND conversion_code IS NULL AND original_quantity=gross_energy)
  OR(stage='discharge' AND quantity_code<>energy_quantity_code AND conversion_code IS NOT NULL)),
 FOREIGN KEY(catalog_id,id,trade_id,instrument_id) REFERENCES trading.lng_operational_events(catalog_id,id,trade_id,instrument_id),
 FOREIGN KEY(catalog_id,previous_id,trade_id,instrument_id,stage) REFERENCES trading.lng_cargo_certificates(catalog_id,id,trade_id,instrument_id,stage),
 FOREIGN KEY(catalog_id,instrument_id,slot) REFERENCES trading.lng_memberships(catalog_id,instrument_id,slot),
 FOREIGN KEY(catalog_id,instrument_id,reference_catalog_id,reference_revision_id,product_code,energy_quantity_code)
  REFERENCES trading.lng_instruments(catalog_id,instrument_id,reference_catalog_id,reference_revision_id,product_code,energy_quantity_code),
 FOREIGN KEY(reference_catalog_id,reference_revision_id,quantity_code) REFERENCES ref_data.quantity_specifications(catalog_id,revision_id,code),
 FOREIGN KEY(reference_catalog_id,reference_revision_id,conversion_code,product_code,quantity_code,energy_quantity_code)
  REFERENCES ref_data.lng_mass_energy_conversions(catalog_id,revision_id,code,product_code,mass_quantity_code,energy_quantity_code)
);
CREATE TABLE trading.lng_cash_determinations(
 catalog_id uuid NOT NULL,id uuid NOT NULL,trade_id uuid NOT NULL,instrument_id uuid NOT NULL,slot integer NOT NULL CHECK(slot BETWEEN 1 AND 3),
 side_id uuid NOT NULL,schedule_id uuid NOT NULL,certificate_id uuid NOT NULL,stage text NOT NULL CHECK(stage IN('load','discharge')),
 ordinal integer NOT NULL CHECK(ordinal>0),previous_id uuid,
 exact_amount numeric NOT NULL CHECK(abs(exact_amount)<1e48 AND scale(exact_amount)<=36),
 rounded_total ref_data.exact_number NOT NULL,contribution ref_data.exact_number NOT NULL,due_at ref_data.instant NOT NULL,
 PRIMARY KEY(catalog_id,id),UNIQUE(catalog_id,id,trade_id,instrument_id,slot),UNIQUE(catalog_id,trade_id,slot,ordinal),
 UNIQUE(catalog_id,trade_id,slot,certificate_id),CHECK((ordinal=1)=(previous_id IS NULL)),
 FOREIGN KEY(catalog_id,id,trade_id,instrument_id) REFERENCES trading.lng_operational_events(catalog_id,id,trade_id,instrument_id),
 FOREIGN KEY(catalog_id,instrument_id,slot,side_id) REFERENCES trading.lng_memberships(catalog_id,instrument_id,slot,side_id),
 FOREIGN KEY(catalog_id,instrument_id,slot,schedule_id) REFERENCES trading.instrument_side_schedules(catalog_id,instrument_id,slot,schedule_id),
 FOREIGN KEY(catalog_id,certificate_id,trade_id,instrument_id,stage) REFERENCES trading.lng_cargo_certificates(catalog_id,id,trade_id,instrument_id,stage),
 FOREIGN KEY(catalog_id,previous_id,trade_id,instrument_id,slot) REFERENCES trading.lng_cash_determinations(catalog_id,id,trade_id,instrument_id,slot)
);
CREATE TABLE trading.lng_cash_documents(
 catalog_id uuid NOT NULL,id uuid NOT NULL,trade_id uuid NOT NULL,instrument_id uuid NOT NULL,slot integer NOT NULL CHECK(slot BETWEEN 1 AND 3),
 PRIMARY KEY(catalog_id,id),UNIQUE(catalog_id,id,trade_id,instrument_id,slot),
 FOREIGN KEY(catalog_id,id,trade_id,instrument_id) REFERENCES trading.lng_operational_events(catalog_id,id,trade_id,instrument_id),
 FOREIGN KEY(catalog_id,instrument_id,slot) REFERENCES trading.lng_memberships(catalog_id,instrument_id,slot)
);
CREATE TABLE trading.lng_cash_document_lines(
 catalog_id uuid NOT NULL,document_id uuid NOT NULL,trade_id uuid NOT NULL,instrument_id uuid NOT NULL,slot integer NOT NULL,determination_id uuid NOT NULL,
 PRIMARY KEY(catalog_id,document_id,determination_id),UNIQUE(catalog_id,determination_id),
 FOREIGN KEY(catalog_id,document_id,trade_id,instrument_id,slot) REFERENCES trading.lng_cash_documents(catalog_id,id,trade_id,instrument_id,slot),
 FOREIGN KEY(catalog_id,determination_id,trade_id,instrument_id,slot) REFERENCES trading.lng_cash_determinations(catalog_id,id,trade_id,instrument_id,slot)
);
CREATE TABLE trading.lng_cash_document_adjustments(
 catalog_id uuid NOT NULL,document_id uuid NOT NULL,trade_id uuid NOT NULL,instrument_id uuid NOT NULL,slot integer NOT NULL,prior_document_id uuid NOT NULL,
 PRIMARY KEY(catalog_id,document_id,prior_document_id),CHECK(document_id<>prior_document_id),
 FOREIGN KEY(catalog_id,document_id,trade_id,instrument_id,slot) REFERENCES trading.lng_cash_documents(catalog_id,id,trade_id,instrument_id,slot),
 FOREIGN KEY(catalog_id,prior_document_id,trade_id,instrument_id,slot) REFERENCES trading.lng_cash_documents(catalog_id,id,trade_id,instrument_id,slot)
);
CREATE TABLE trading.lng_cash_payments(
 catalog_id uuid NOT NULL,id uuid NOT NULL,trade_id uuid NOT NULL,instrument_id uuid NOT NULL,slot integer NOT NULL,
 amount ref_data.exact_number NOT NULL CHECK(amount<>0),
 PRIMARY KEY(catalog_id,id),UNIQUE(catalog_id,id,trade_id,instrument_id,slot),
 FOREIGN KEY(catalog_id,id,trade_id,instrument_id) REFERENCES trading.lng_operational_events(catalog_id,id,trade_id,instrument_id),
 FOREIGN KEY(catalog_id,instrument_id,slot) REFERENCES trading.lng_memberships(catalog_id,instrument_id,slot)
);
CREATE TABLE trading.lng_cash_payment_allocations(
 catalog_id uuid NOT NULL,payment_id uuid NOT NULL,trade_id uuid NOT NULL,instrument_id uuid NOT NULL,slot integer NOT NULL,
 determination_id uuid NOT NULL,amount ref_data.exact_number NOT NULL CHECK(amount<>0),
 PRIMARY KEY(catalog_id,payment_id,determination_id),
 FOREIGN KEY(catalog_id,payment_id,trade_id,instrument_id,slot) REFERENCES trading.lng_cash_payments(catalog_id,id,trade_id,instrument_id,slot),
 FOREIGN KEY(catalog_id,determination_id,trade_id,instrument_id,slot) REFERENCES trading.lng_cash_determinations(catalog_id,id,trade_id,instrument_id,slot)
);
CREATE TABLE trading.lng_cash_credit_applications(
 catalog_id uuid NOT NULL,id uuid NOT NULL,trade_id uuid NOT NULL,instrument_id uuid NOT NULL,slot integer NOT NULL,
 payable_id uuid NOT NULL,receivable_id uuid NOT NULL,amount ref_data.exact_number NOT NULL CHECK(amount>0),
 PRIMARY KEY(catalog_id,id),CHECK(payable_id<>receivable_id),
 FOREIGN KEY(catalog_id,id,trade_id,instrument_id) REFERENCES trading.lng_operational_events(catalog_id,id,trade_id,instrument_id),
 FOREIGN KEY(catalog_id,payable_id,trade_id,instrument_id,slot) REFERENCES trading.lng_cash_determinations(catalog_id,id,trade_id,instrument_id,slot),
 FOREIGN KEY(catalog_id,receivable_id,trade_id,instrument_id,slot) REFERENCES trading.lng_cash_determinations(catalog_id,id,trade_id,instrument_id,slot)
);
DO $$DECLARE relation text;BEGIN
 FOREACH relation IN ARRAY ARRAY['lng_cash_commands','lng_operational_events','lng_cargo_certificates','lng_cash_determinations','lng_cash_documents',
  'lng_cash_document_lines','lng_cash_document_adjustments','lng_cash_payments','lng_cash_payment_allocations','lng_cash_credit_applications'] LOOP
  EXECUTE format('ALTER TABLE trading.%I ENABLE ROW LEVEL SECURITY',relation);
  EXECUTE format('ALTER TABLE trading.%I FORCE ROW LEVEL SECURITY',relation);
  EXECUTE format('CREATE POLICY owner_access ON trading.%I TO openetrm_security_owner USING(true) WITH CHECK(true)',relation);
  EXECUTE format('GRANT SELECT,INSERT ON trading.%I TO openetrm_security_owner',relation);
  EXECUTE format('CREATE TRIGGER immutable_record BEFORE UPDATE OR DELETE ON trading.%I FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt()',relation);
 END LOOP;
END$$;

CREATE FUNCTION trading.guard_lng_cash_children() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE identity uuid;expected_kind text;total numeric;counted integer;opposing boolean;payment trading.lng_cash_payments;BEGIN
 IF TG_TABLE_NAME IN('lng_cash_document_lines','lng_cash_document_adjustments') THEN identity=NEW.document_id;
 ELSIF TG_TABLE_NAME='lng_cash_payment_allocations' THEN identity=NEW.payment_id;
 ELSE identity=NEW.id;END IF;
 expected_kind=CASE TG_TABLE_NAME WHEN 'lng_cargo_certificates' THEN 'certificate' WHEN 'lng_cash_determinations' THEN 'determination'
  WHEN 'lng_cash_documents' THEN 'document' WHEN 'lng_cash_document_lines' THEN 'document' WHEN 'lng_cash_document_adjustments' THEN 'document'
  WHEN 'lng_cash_payments' THEN 'payment' WHEN 'lng_cash_payment_allocations' THEN 'payment' ELSE 'credit_application' END;
 IF NOT EXISTS(SELECT 1 FROM trading.lng_operational_events e JOIN trading.publications p USING(catalog_id,publication_order)
  WHERE(e.catalog_id,e.id,e.kind)=(NEW.catalog_id,identity,expected_kind) AND p.publication_xid=pg_current_xact_id())
 THEN RAISE EXCEPTION 'lng_cash_publication';END IF;
 IF expected_kind='document' AND (SELECT count(*) FROM trading.lng_cash_document_lines l
  WHERE(l.catalog_id,l.document_id)=(NEW.catalog_id,identity)) NOT BETWEEN 1 AND 128 THEN RAISE EXCEPTION 'lng_cash_document';END IF;
 IF TG_TABLE_NAME IN('lng_cash_payments','lng_cash_payment_allocations') THEN
  SELECT * INTO STRICT payment FROM trading.lng_cash_payments p WHERE(p.catalog_id,p.id)=(NEW.catalog_id,identity);
  SELECT count(*),sum(a.amount),bool_or(sign(a.amount)<>sign(payment.amount)) INTO counted,total,opposing
   FROM trading.lng_cash_payment_allocations a WHERE(a.catalog_id,a.payment_id)=(NEW.catalog_id,identity);
  IF counted NOT BETWEEN 1 AND 128 OR total IS DISTINCT FROM payment.amount OR opposing THEN RAISE EXCEPTION 'lng_cash_payment';END IF;
 END IF;
 RETURN NULL;
END$$;
ALTER FUNCTION trading.guard_lng_cash_children() OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION trading.guard_lng_cash_children() FROM PUBLIC;
DO $$DECLARE relation text;BEGIN
 FOREACH relation IN ARRAY ARRAY['lng_cargo_certificates','lng_cash_determinations','lng_cash_documents','lng_cash_document_lines',
  'lng_cash_document_adjustments','lng_cash_payments','lng_cash_payment_allocations','lng_cash_credit_applications'] LOOP
  EXECUTE format('CREATE CONSTRAINT TRIGGER original_publication AFTER INSERT ON trading.%I DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION trading.guard_lng_cash_children()',relation);
 END LOOP;
END$$;

CREATE FUNCTION trading.guard_lng_cash_event() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE present boolean;BEGIN
 present=CASE NEW.kind
  WHEN 'certificate' THEN EXISTS(SELECT 1 FROM trading.lng_cargo_certificates c WHERE(c.catalog_id,c.id)=(NEW.catalog_id,NEW.id))
  WHEN 'determination' THEN EXISTS(SELECT 1 FROM trading.lng_cash_determinations c WHERE(c.catalog_id,c.id)=(NEW.catalog_id,NEW.id))
  WHEN 'document' THEN EXISTS(SELECT 1 FROM trading.lng_cash_documents c WHERE(c.catalog_id,c.id)=(NEW.catalog_id,NEW.id))
  WHEN 'payment' THEN EXISTS(SELECT 1 FROM trading.lng_cash_payments c WHERE(c.catalog_id,c.id)=(NEW.catalog_id,NEW.id))
  WHEN 'credit_application' THEN EXISTS(SELECT 1 FROM trading.lng_cash_credit_applications c WHERE(c.catalog_id,c.id)=(NEW.catalog_id,NEW.id)) END;
 IF present IS DISTINCT FROM true THEN RAISE EXCEPTION 'lng_cash_event_shape';END IF;
 RETURN NULL;
END$$;
ALTER FUNCTION trading.guard_lng_cash_event() OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION trading.guard_lng_cash_event() FROM PUBLIC;
CREATE CONSTRAINT TRIGGER complete_event AFTER INSERT ON trading.lng_operational_events
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION trading.guard_lng_cash_event();

CREATE FUNCTION security.require_lng_cash(catalog uuid,trade uuid,writing boolean) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 IF security.trading_access(catalog,'ReadTrades') IS NOT TRUE OR security.market_access(catalog,'ReadMarketData') IS NOT TRUE
  OR(writing AND security.trading_access(catalog,'AmendTrade') IS NOT TRUE) THEN RAISE EXCEPTION 'lng_cash_denied' USING ERRCODE='42501';END IF;
 IF writing AND NOT security.current_write_context() THEN RAISE EXCEPTION 'historical_read_only';END IF;
 IF NOT EXISTS(SELECT 1 FROM trading.lng_trade_revisions r JOIN trading.lng_instruments i USING(catalog_id,instrument_id)
  WHERE(r.catalog_id,r.trade_id)=(catalog,trade) AND(security.current_write_context() OR security.trading_visible(r.catalog_id,r.publication_order,r.effective_at))
  AND security.market_fact_visible(catalog,i.definition_revision_id,NULL) AND security.reference_version_visible(i.reference_catalog_id,i.reference_revision_id)
  AND security.reference_access(i.reference_catalog_id,'ReadMarketData')
  AND EXISTS(SELECT 1 FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(r.catalog_id,r.publication_order)))
 THEN RAISE EXCEPTION 'lng_cash_trade';END IF;
 IF NOT EXISTS(SELECT 1 FROM trading.lng_trade_revisions r JOIN trading.lng_cash_contracts c USING(catalog_id,instrument_id)
  WHERE(r.catalog_id,r.trade_id)=(catalog,trade)) THEN RAISE EXCEPTION 'lng_cash_profile';END IF;
END$$;

CREATE FUNCTION trading.lng_cash_component(catalog uuid,instrument uuid,component integer) RETURNS jsonb
LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 SELECT jsonb_build_object('slot',m.slot,'sideId',m.side_id,'scheduleId',s.schedule_id,
  'role',CASE WHEN component=1 THEN 'consideration' ELSE f.role END,
  'stage',CASE WHEN component=1 THEN c.billable_stage ELSE f.stage END,
  'basis',CASE WHEN component=1 THEN 'certified_energy' ELSE f.basis END,
  'amount',trim_scale(CASE WHEN component=1 THEN i.fixed_price ELSE f.amount END)::text,
  'direction',CASE WHEN component=1 THEN i.cash_direction ELSE f.direction END,
  'dueAt',CASE WHEN component=1 THEN i.payment_at ELSE f.payment_at END)
 FROM trading.lng_cash_contracts c JOIN trading.lng_instruments i USING(catalog_id,instrument_id)
 JOIN trading.lng_memberships m ON(m.catalog_id,m.instrument_id,m.slot)=(c.catalog_id,c.instrument_id,component)
 JOIN trading.instrument_side_schedules s ON(s.catalog_id,s.instrument_id,s.slot)=(m.catalog_id,m.instrument_id,m.slot)
 LEFT JOIN trading.lng_fee_terms f ON(f.catalog_id,f.instrument_id,f.slot)=(m.catalog_id,m.instrument_id,m.slot)
 WHERE(c.catalog_id,c.instrument_id)=(catalog,instrument) AND(component=1 OR f.slot IS NOT NULL)
$$;
CREATE FUNCTION trading.lng_cash_open(catalog uuid,determination uuid) RETURNS numeric
LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 SELECT d.contribution-coalesce((SELECT sum(p.amount) FROM trading.lng_cash_payment_allocations p WHERE(p.catalog_id,p.determination_id)=(catalog,d.id)),0)
 +coalesce((SELECT sum(c.amount) FROM trading.lng_cash_credit_applications c WHERE(c.catalog_id,c.payable_id)=(catalog,d.id)),0)
 -coalesce((SELECT sum(c.amount) FROM trading.lng_cash_credit_applications c WHERE(c.catalog_id,c.receivable_id)=(catalog,d.id)),0)
 FROM trading.lng_cash_determinations d WHERE(d.catalog_id,d.id)=(catalog,determination)
$$;

CREATE FUNCTION security.lng_cash_status(catalog uuid,operation uuid,payload jsonb) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE old trading.lng_cash_commands;actor uuid;BEGIN
 IF security.trading_access(catalog,'ReadTrades') IS NOT TRUE OR security.trading_access(catalog,'AmendTrade') IS NOT TRUE
 THEN RAISE EXCEPTION 'lng_cash_denied' USING ERRCODE='42501';END IF;
 SELECT actor_id INTO actor FROM security.request_contexts WHERE backend_pid=pg_backend_pid() AND transaction_id=pg_current_xact_id_if_assigned() AND runtime_login=session_user;
 SELECT * INTO old FROM trading.lng_cash_commands c WHERE(c.catalog_id,c.operation_id)=(catalog,operation);
 IF FOUND THEN
  IF old.actor_id IS DISTINCT FROM actor THEN
   IF payload IS NULL THEN RETURN jsonb_build_object('found',false);END IF;
   RAISE EXCEPTION 'lng_cash_conflict';
  END IF;
  IF payload IS NOT NULL AND old.request IS DISTINCT FROM payload THEN RAISE EXCEPTION 'lng_cash_conflict';END IF;
  PERFORM security.require_lng_cash(catalog,old.trade_id,false);RETURN old.outcome;
 END IF;
 RETURN jsonb_build_object('found',false);
END$$;

CREATE FUNCTION security.read_lng_cash(catalog uuid,trade uuid) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog SET jit=off AS $$
DECLARE context uuid;head jsonb;instrument uuid;result jsonb;BEGIN
 SELECT c.market_context_id INTO context FROM security.request_contexts c
 JOIN security.operation_knowledge k ON(k.catalog_id,k.id)=(c.market_catalog_id,c.market_context_id)
 JOIN security.operation_trading t ON(t.catalog_id,t.context_id)=(k.catalog_id,k.id)
 WHERE c.market_catalog_id=catalog AND c.backend_pid=pg_backend_pid() AND c.transaction_id=pg_current_xact_id_if_assigned()
  AND c.runtime_login=session_user AND c.trading_as_of IS NOT NULL;
 IF context IS NULL THEN RAISE EXCEPTION 'knowledge_coverage';END IF;
 PERFORM security.require_trading_history(catalog,context);PERFORM security.require_lng_cash(catalog,trade,false);
 SELECT to_jsonb(r)||to_jsonb(i)||jsonb_build_object('request',t.request,'currency_code',q.currency_code,'quote_code',q.code,
  'decimal_places',cu.display_minor_units,'quantity_unit',u.symbol,'currency_label',cu.display_code)
 INTO STRICT head FROM trading.lng_trade_revisions r JOIN trading.lng_instruments i USING(catalog_id,instrument_id)
 JOIN trading.trades t ON(t.catalog_id,t.id)=(r.catalog_id,r.trade_id)
 JOIN market_data.lng_valuation_assignments a ON(a.catalog_id,a.revision_id,a.code)=(i.catalog_id,i.definition_revision_id,i.assignment_code)
 JOIN market_data.curves c ON(c.catalog_id,c.revision_id,c.code)=(a.catalog_id,a.revision_id,a.curve_code)
 JOIN ref_data.quote_specifications q ON(q.catalog_id,q.revision_id,q.code)=(c.reference_catalog_id,c.reference_revision_id,c.quote_code)
 JOIN ref_data.currencies cu ON(cu.catalog_id,cu.revision_id,cu.code)=(q.catalog_id,q.revision_id,q.currency_code)
 JOIN ref_data.quantity_specifications qs ON(qs.catalog_id,qs.revision_id,qs.code)=(i.reference_catalog_id,i.reference_revision_id,i.energy_quantity_code)
 JOIN ref_data.units u ON(u.catalog_id,u.revision_id,u.code)=(qs.catalog_id,qs.revision_id,qs.unit_code)
 WHERE(r.catalog_id,r.trade_id)=(catalog,trade) AND security.trading_visible(r.catalog_id,r.publication_order,r.effective_at);
 instrument=(head->>'instrument_id')::uuid;
 PERFORM security.read_instrument_side_schedule_headers(catalog,instrument,context,(SELECT trading_as_of FROM security.request_contexts
  WHERE backend_pid=pg_backend_pid() AND transaction_id=pg_current_xact_id_if_assigned() AND runtime_login=session_user));
 result=jsonb_build_object('head',head,'contract',(SELECT to_jsonb(c) FROM trading.lng_cash_contracts c WHERE(c.catalog_id,c.instrument_id)=(catalog,instrument)),
  'components',(SELECT jsonb_agg(trading.lng_cash_component(catalog,instrument,m.slot) ORDER BY m.slot) FROM trading.lng_memberships m WHERE(m.catalog_id,m.instrument_id)=(catalog,instrument) AND m.slot>0),
  'version',(SELECT coalesce(max(e.version),0) FROM trading.lng_operational_events e WHERE(e.catalog_id,e.trade_id)=(catalog,trade) AND security.trading_visible(e.catalog_id,e.publication_order,e.effective_at)),
  'canWrite',security.trading_access(catalog,'AmendTrade'),
  'certificates',coalesce((SELECT jsonb_agg(to_jsonb(c)||jsonb_build_object('effective_at',e.effective_at,'version',e.version,'business_key',e.business_key,'evidence',e.evidence,
   'input_spec',to_jsonb(q),'energy_spec',to_jsonb(g),'conversion',to_jsonb(f)) ORDER BY e.version)
   FROM trading.lng_cargo_certificates c JOIN trading.lng_operational_events e ON(e.catalog_id,e.id)=(c.catalog_id,c.id)
   JOIN ref_data.quantity_specifications q ON(q.catalog_id,q.revision_id,q.code)=(c.reference_catalog_id,c.reference_revision_id,c.quantity_code)
   JOIN ref_data.quantity_specifications g ON(g.catalog_id,g.revision_id,g.code)=(c.reference_catalog_id,c.reference_revision_id,c.energy_quantity_code)
   LEFT JOIN ref_data.lng_mass_energy_conversions f ON(f.catalog_id,f.revision_id,f.code)=(c.reference_catalog_id,c.reference_revision_id,c.conversion_code)
   WHERE(c.catalog_id,c.trade_id)=(catalog,trade) AND security.trading_visible(e.catalog_id,e.publication_order,e.effective_at)),'[]'::jsonb),
  'determinations',coalesce((SELECT jsonb_agg(to_jsonb(d)||jsonb_build_object('effective_at',e.effective_at,'version',e.version,'business_key',e.business_key,'evidence',e.evidence) ORDER BY e.version)
   FROM trading.lng_cash_determinations d JOIN trading.lng_operational_events e ON(e.catalog_id,e.id)=(d.catalog_id,d.id)
   WHERE(d.catalog_id,d.trade_id)=(catalog,trade) AND security.trading_visible(e.catalog_id,e.publication_order,e.effective_at)),'[]'::jsonb),
  'documents',coalesce((SELECT jsonb_agg(to_jsonb(d)||jsonb_build_object('effective_at',e.effective_at,'version',e.version,'business_key',e.business_key,'evidence',e.evidence,
   'determinations',(SELECT jsonb_agg(l.determination_id ORDER BY l.determination_id) FROM trading.lng_cash_document_lines l WHERE(l.catalog_id,l.document_id)=(catalog,d.id)),
   'adjusts',coalesce((SELECT jsonb_agg(l.prior_document_id ORDER BY l.prior_document_id) FROM trading.lng_cash_document_adjustments l WHERE(l.catalog_id,l.document_id)=(catalog,d.id)),'[]'::jsonb)) ORDER BY e.version)
   FROM trading.lng_cash_documents d JOIN trading.lng_operational_events e ON(e.catalog_id,e.id)=(d.catalog_id,d.id)
   WHERE(d.catalog_id,d.trade_id)=(catalog,trade) AND security.trading_visible(e.catalog_id,e.publication_order,e.effective_at)),'[]'::jsonb),
  'cashPayments',coalesce((SELECT jsonb_agg(to_jsonb(p)||jsonb_build_object('effective_at',e.effective_at,'version',e.version,'business_key',e.business_key,'evidence',e.evidence,
   'allocations',(SELECT jsonb_agg(jsonb_build_object('determinationId',a.determination_id,'amount',trim_scale(a.amount)::text) ORDER BY a.determination_id)
    FROM trading.lng_cash_payment_allocations a WHERE(a.catalog_id,a.payment_id)=(catalog,p.id))) ORDER BY e.version)
   FROM trading.lng_cash_payments p JOIN trading.lng_operational_events e ON(e.catalog_id,e.id)=(p.catalog_id,p.id)
   WHERE(p.catalog_id,p.trade_id)=(catalog,trade) AND security.trading_visible(e.catalog_id,e.publication_order,e.effective_at)),'[]'::jsonb),
  'creditApplications',coalesce((SELECT jsonb_agg(to_jsonb(p)||jsonb_build_object('effective_at',e.effective_at,'version',e.version,'business_key',e.business_key,'evidence',e.evidence) ORDER BY e.version)
   FROM trading.lng_cash_credit_applications p JOIN trading.lng_operational_events e ON(e.catalog_id,e.id)=(p.catalog_id,p.id)
   WHERE(p.catalog_id,p.trade_id)=(catalog,trade) AND security.trading_visible(e.catalog_id,e.publication_order,e.effective_at)),'[]'::jsonb));
 PERFORM security.require_lng_cash(catalog,trade,false);RETURN result;
END$$;
DO $$DECLARE signature text;BEGIN
 FOREACH signature IN ARRAY ARRAY['security.require_lng_cash(uuid,uuid,boolean)','trading.lng_cash_component(uuid,uuid,integer)',
  'trading.lng_cash_open(uuid,uuid)','security.lng_cash_status(uuid,uuid,jsonb)','security.read_lng_cash(uuid,uuid)'] LOOP
  EXECUTE format('ALTER FUNCTION %s OWNER TO openetrm_security_owner',signature);
  EXECUTE format('REVOKE ALL ON FUNCTION %s FROM PUBLIC',signature);
 END LOOP;
END$$;
GRANT EXECUTE ON FUNCTION security.lng_cash_status(uuid,uuid,jsonb),security.read_lng_cash(uuid,uuid) TO openetrm_runtime;
COMMIT;
