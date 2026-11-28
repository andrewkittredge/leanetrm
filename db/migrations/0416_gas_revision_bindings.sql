-- A gas trade revision holds one or more bindings: an instrument and the gas days it governs (D469).
-- A running trade is amended from an effective gas day forward. Its earlier instruments keep the days before it.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

-- The amendment's effective gas day. Null for a booking and for a replacement of a whole unstarted trade.
ALTER TABLE trading.gas_trade_revisions ADD COLUMN effective_day date,
 ADD CONSTRAINT gas_trade_revisions_effective_day CHECK(effective_day IS NULL OR(revision>1 AND isfinite(effective_day)));

-- Half-open gas days; a null bound is unbounded. Bindings of one revision never share a day, and the last is the
-- revision's own instrument.
CREATE TABLE trading.gas_revision_bindings(
 catalog_id uuid NOT NULL,trade_id uuid NOT NULL,revision integer NOT NULL,ordinal integer NOT NULL CHECK(ordinal BETWEEN 1 AND 256),
 instrument_id uuid NOT NULL,coverage_from date,coverage_to date,
 PRIMARY KEY(catalog_id,trade_id,revision,ordinal),UNIQUE(catalog_id,trade_id,revision,instrument_id),
 CHECK((coverage_from IS NULL OR isfinite(coverage_from)) AND(coverage_to IS NULL OR isfinite(coverage_to)) AND
  (coverage_from IS NULL OR coverage_to IS NULL OR coverage_from<coverage_to)),
 CHECK((ordinal=1)=(coverage_from IS NULL)),
 FOREIGN KEY(catalog_id,trade_id,revision) REFERENCES trading.gas_trade_revisions(catalog_id,trade_id,revision),
 FOREIGN KEY(catalog_id,instrument_id) REFERENCES trading.gas_instruments(catalog_id,instrument_id)
);
ALTER TABLE trading.gas_revision_bindings ENABLE ROW LEVEL SECURITY;
ALTER TABLE trading.gas_revision_bindings FORCE ROW LEVEL SECURITY;
CREATE POLICY owner_access ON trading.gas_revision_bindings TO openetrm_security_owner USING(true) WITH CHECK(true);
-- A binding is visible exactly when its revision is, under that revision's own policies for the reading role.
CREATE POLICY scoped_read ON trading.gas_revision_bindings FOR SELECT TO openetrm_runtime,openetrm_risk_worker USING(EXISTS(
 SELECT 1 FROM trading.gas_trade_revisions r WHERE(r.catalog_id,r.trade_id,r.revision)=
  (gas_revision_bindings.catalog_id,gas_revision_bindings.trade_id,gas_revision_bindings.revision)));
CREATE TRIGGER immutable_record BEFORE UPDATE OR DELETE ON trading.gas_revision_bindings FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt();
GRANT SELECT ON trading.gas_revision_bindings TO openetrm_runtime,openetrm_risk_worker;
GRANT SELECT,INSERT ON trading.gas_revision_bindings TO openetrm_security_owner;

-- Bindings follow from the revision row, as delivery obligations do. With no effective day the revision's instrument
-- governs every day. With one, each earlier binding keeps its days before it and the revision's instrument takes the rest.
CREATE FUNCTION trading.capture_gas_revision_bindings() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE kept integer;BEGIN
 IF NEW.effective_day IS NULL THEN
  INSERT INTO trading.gas_revision_bindings VALUES(NEW.catalog_id,NEW.trade_id,NEW.revision,1,NEW.instrument_id,NULL,NULL);
  RETURN NEW;
 END IF;
 INSERT INTO trading.gas_revision_bindings
  SELECT NEW.catalog_id,NEW.trade_id,NEW.revision,row_number() OVER(ORDER BY b.ordinal),b.instrument_id,b.coverage_from,
   least(coalesce(b.coverage_to,NEW.effective_day),NEW.effective_day)
  FROM trading.gas_revision_bindings b
  WHERE(b.catalog_id,b.trade_id,b.revision)=(NEW.catalog_id,NEW.trade_id,NEW.revision-1)
   AND(b.coverage_from IS NULL OR b.coverage_from<NEW.effective_day);
 GET DIAGNOSTICS kept=ROW_COUNT;
 INSERT INTO trading.gas_revision_bindings VALUES(NEW.catalog_id,NEW.trade_id,NEW.revision,kept+1,NEW.instrument_id,NEW.effective_day,NULL);
 RETURN NEW;
END$$;
ALTER FUNCTION trading.capture_gas_revision_bindings() OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION trading.capture_gas_revision_bindings() FROM PUBLIC;
CREATE TRIGGER capture_gas_revision_bindings AFTER INSERT ON trading.gas_trade_revisions FOR EACH ROW EXECUTE FUNCTION trading.capture_gas_revision_bindings();

-- Every revision that exists has no effective day: its instrument governs every day.
INSERT INTO trading.gas_revision_bindings SELECT r.catalog_id,r.trade_id,r.revision,1,r.instrument_id,NULL,NULL FROM trading.gas_trade_revisions r;

-- The bindings of one revision that govern a gas day. A null day asks for every binding.
CREATE FUNCTION trading.gas_bindings(catalog uuid,trade uuid,head integer,day date DEFAULT NULL)
RETURNS SETOF trading.gas_revision_bindings LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 SELECT b.* FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,trade,head)
  AND(day IS NULL OR(b.coverage_from IS NULL OR b.coverage_from<=day) AND(b.coverage_to IS NULL OR day<b.coverage_to))$$;
ALTER FUNCTION trading.gas_bindings(uuid,uuid,integer,date) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION trading.gas_bindings(uuid,uuid,integer,date) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION trading.gas_bindings(uuid,uuid,integer,date) TO openetrm_runtime,openetrm_risk_worker;
-- A stated effective day as a date, or null when it is not one.
CREATE FUNCTION trading.gas_effective_day(stated text) RETURNS date LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog AS $$
DECLARE day date;BEGIN
 IF stated IS NULL OR stated!~'^[0-9]{4}-[0-9]{2}-[0-9]{2}$' THEN RETURN NULL;END IF;
 BEGIN day=stated::date;EXCEPTION WHEN datetime_field_overflow OR invalid_datetime_format THEN RETURN NULL;END;
 RETURN CASE WHEN isfinite(day) THEN day END;
END$$;
ALTER FUNCTION trading.gas_effective_day(text) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION trading.gas_effective_day(text) FROM PUBLIC;

-- Whether a running trade may take new terms from an effective gas day. One rule serves the ticket and the writer.
-- Whatever this increment cannot carry across an amendment refuses by name; nothing is dropped.
CREATE FUNCTION security.gas_running_amendment_refusal(catalog uuid,trade uuid,expected integer,binding uuid,valuation timestamptz,effective date) RETURNS text
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog SET jit=off AS $$
DECLARE h trading.gas_trade_revisions;last_day date;BEGIN
 IF security.trading_access(catalog,'ReadTrades') IS NOT TRUE OR security.market_access(catalog,'ReadMarketData') IS NOT TRUE THEN RAISE EXCEPTION 'No gas read authority' USING ERRCODE='42501';END IF;
 IF security.trading_access(catalog,'AmendTrade') IS NOT TRUE THEN RETURN 'gas_amendment_denied';END IF;
 SELECT * INTO h FROM trading.gas_trade_revisions WHERE(catalog_id,trade_id)=(catalog,trade) ORDER BY revision DESC LIMIT 1;
 IF h.trade_id IS NULL THEN RETURN 'gas_revision_conflict';END IF;
 IF EXISTS(SELECT 1 FROM trading.gas_bindings(catalog,trade,h.revision) b JOIN trading.gas_instruments i ON(i.catalog_id,i.instrument_id)=(b.catalog_id,b.instrument_id) WHERE NOT i.composition)
 THEN RETURN 'gas_amendment_legacy';END IF;
 IF EXISTS(SELECT 1 FROM trading.gas_bindings(catalog,trade,h.revision) b JOIN trading.gas_component_terms m ON(m.catalog_id,m.instrument_id)=(b.catalog_id,b.instrument_id) WHERE NOT EXISTS(
  SELECT 1 FROM market_data.gas_valuation_assignments a WHERE(a.catalog_id,a.revision_id,a.code)=(catalog,m.definition_revision_id,m.assignment_code)
  AND security.market_fact_visible(a.catalog_id,a.revision_id,NULL) AND security.reference_access(a.reference_catalog_id,'ReadMarketData')
  AND security.reference_version_visible(a.reference_catalog_id,a.reference_revision_id) AND security.gas_setup_visible(a.catalog_id,a.setup_id)))
 THEN RAISE EXCEPTION 'No current gas source authority' USING ERRCODE='42501';END IF;
 IF(h.revision,h.instrument_id) IS DISTINCT FROM(expected,binding) OR valuation IS NULL OR NOT isfinite(valuation) OR valuation<h.effective_at THEN RETURN 'gas_revision_conflict';END IF;
 IF effective IS NULL OR NOT isfinite(effective) THEN RETURN 'gas_amendment_effective';END IF;
 -- A retained side's gas days start a fixed 24 hours apart, so any one of them states when the effective day starts on
 -- that side's own clock. A side that cannot state it cannot prove the day unstarted.
 IF EXISTS(SELECT 1 FROM trading.gas_bindings(catalog,trade,h.revision) b
  JOIN trading.gas_component_terms m ON(m.catalog_id,m.instrument_id,m.role)=(b.catalog_id,b.instrument_id,'physical')
  JOIN trading.instrument_side_schedules s ON(s.catalog_id,s.instrument_id,s.slot)=(m.catalog_id,m.instrument_id,m.slot)
  WHERE NOT EXISTS(SELECT 1 FROM trading.side_schedule_grids g WHERE(g.catalog_id,g.schedule_id)=(s.catalog_id,s.schedule_id) AND cardinality(g.operating_days)=1)
   OR EXISTS(SELECT 1 FROM trading.side_schedule_grids g WHERE(g.catalog_id,g.schedule_id)=(s.catalog_id,s.schedule_id) AND cardinality(g.operating_days)=1
    AND g.origin+(effective-(date '0001-01-01'+g.operating_days[1]))*interval '24 hours'<=valuation))
 THEN RETURN 'gas_amendment_effective';END IF;
 -- A day before the effective day is retained, and the effective day leaves no gap after the last retained day.
 SELECT max(least(m.delivery_to,coalesce(b.coverage_to,m.delivery_to))) INTO last_day FROM trading.gas_bindings(catalog,trade,h.revision) b
  JOIN trading.gas_component_terms m ON(m.catalog_id,m.instrument_id,m.role)=(b.catalog_id,b.instrument_id,'physical')
  WHERE(b.coverage_to IS NULL OR m.delivery_from<b.coverage_to) AND(b.coverage_from IS NULL OR b.coverage_from<m.delivery_to);
 IF last_day IS NULL OR effective>last_day OR NOT EXISTS(SELECT 1 FROM trading.gas_bindings(catalog,trade,h.revision) b
  JOIN trading.gas_component_terms m ON(m.catalog_id,m.instrument_id,m.role)=(b.catalog_id,b.instrument_id,'physical')
  WHERE greatest(m.delivery_from,coalesce(b.coverage_from,m.delivery_from))<effective AND(b.coverage_to IS NULL OR m.delivery_from<b.coverage_to))
 THEN RETURN 'gas_amendment_effective';END IF;
 IF EXISTS(SELECT 1 FROM trading.gas_bindings(catalog,trade,h.revision) b WHERE
   EXISTS(SELECT 1 FROM trading.gas_exercise_rights x WHERE(x.catalog_id,x.instrument_id)=(b.catalog_id,b.instrument_id)) OR
   EXISTS(SELECT 1 FROM trading.gas_swing_rights x WHERE(x.catalog_id,x.instrument_id)=(b.catalog_id,b.instrument_id)))
  OR EXISTS(SELECT 1 FROM trading.gas_exercise_elections e WHERE(e.catalog_id,e.trade_id)=(catalog,trade))
  OR EXISTS(SELECT 1 FROM trading.gas_swing_elections e WHERE(e.catalog_id,e.trade_id)=(catalog,trade))
 THEN RETURN 'gas_amendment_rights';END IF;
 IF EXISTS(SELECT 1 FROM trading.gas_bindings(catalog,trade,h.revision) b JOIN trading.gas_component_terms m ON(m.catalog_id,m.instrument_id)=(b.catalog_id,b.instrument_id)
  WHERE m.role='imbalance_cashout') OR EXISTS(SELECT 1 FROM trading.gas_cash_settlements c WHERE(c.catalog_id,c.trade_id)=(catalog,trade))
 THEN RETURN 'gas_amendment_cashout';END IF;
 IF EXISTS(SELECT 1 FROM trading.gas_bindings(catalog,trade,h.revision) b JOIN trading.gas_component_terms m ON(m.catalog_id,m.instrument_id)=(b.catalog_id,b.instrument_id)
  WHERE m.role='charge' AND m.delivery_from<effective AND effective<m.delivery_to AND(b.coverage_to IS NULL OR effective<b.coverage_to))
 THEN RETURN 'gas_amendment_charge';END IF;
 -- A receipt can be known before its paid instant. The writer sees every recorded fact; a pinned read its knowledge cutoff.
 IF EXISTS(SELECT 1 FROM trading.gas_cash_payments p WHERE(p.catalog_id,p.trade_id)=(catalog,trade)
   AND(security.current_write_context() OR security.trading_visible(catalog,p.publication_order,timestamptz '0001-01-01 UTC')))
 THEN RETURN 'gas_amendment_payment';END IF;
 IF EXISTS(SELECT 1 FROM trading.gas_service_accounts WHERE(catalog_id,trade_id)=(catalog,trade)) OR
  EXISTS(SELECT 1 FROM trading.gas_operation_commands WHERE(catalog_id,trade_id)=(catalog,trade)) OR
  EXISTS(SELECT 1 FROM trading.gas_delivery_obligations o WHERE(o.catalog_id,o.trade_id)=(catalog,trade) AND(
   EXISTS(SELECT 1 FROM trading.facility_gas_delivery_scopes l WHERE(l.catalog_id,l.origin_obligation_id)=(o.catalog_id,o.id)) OR
   EXISTS(SELECT 1 FROM trading.facility_gas_targets t WHERE(t.catalog_id,t.obligation_id)=(o.catalog_id,o.id)) OR
   EXISTS(SELECT 1 FROM trading.facility_quantity_commands c WHERE(c.catalog_id,c.create_obligation_id)=(o.catalog_id,o.id)) OR
   EXISTS(SELECT 1 FROM trading.delivery_route_allocations a WHERE(a.catalog_id,a.obligation_id)=(o.catalog_id,o.id)) OR
   EXISTS(SELECT 1 FROM trading.delivery_nomination_batch_members n WHERE(n.catalog_id,n.obligation_id)=(o.catalog_id,o.id))))
 THEN RETURN 'gas_amendment_operational';END IF;
 -- Billing reads one instrument for each trade until it reads bindings; a billed trade keeps its one instrument until then.
 IF EXISTS(SELECT 1 FROM trading.gas_cash_determinations d WHERE(d.catalog_id,d.trade_id)=(catalog,trade)) OR
  EXISTS(SELECT 1 FROM trading.gas_bills d WHERE(d.catalog_id,d.trade_id)=(catalog,trade))
 THEN RETURN 'gas_amendment_billed';END IF;
 IF EXISTS(SELECT 1 FROM trading.gas_delivery_obligations o JOIN trading.gas_quantity_series s ON(s.catalog_id,s.obligation_id)=(o.catalog_id,o.id)
  JOIN trading.gas_quantity_revisions r ON(r.catalog_id,r.series_id)=(s.catalog_id,s.id) WHERE(o.catalog_id,o.trade_id)=(catalog,trade) AND r.day>=effective)
 THEN RETURN 'gas_amendment_recorded';END IF;
 RETURN NULL;
END$$;
ALTER FUNCTION security.gas_running_amendment_refusal(uuid,uuid,integer,uuid,timestamptz,date) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.gas_running_amendment_refusal(uuid,uuid,integer,uuid,timestamptz,date) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.gas_running_amendment_refusal(uuid,uuid,integer,uuid,timestamptz,date) TO openetrm_runtime;

-- The stated terms, once built: they start on the effective day and carry every running physical side to its end.
CREATE FUNCTION trading.require_gas_running_terms(catalog uuid,trade uuid,head integer,successor uuid,effective date) RETURNS void
LANGUAGE plpgsql SET search_path=pg_catalog AS $$
DECLARE first_day date;BEGIN
 SELECT min(m.delivery_from) INTO first_day FROM trading.gas_component_terms m WHERE(m.catalog_id,m.instrument_id,m.role)=(catalog,successor,'physical');
 IF first_day IS DISTINCT FROM effective OR EXISTS(SELECT 1 FROM trading.gas_component_terms m WHERE(m.catalog_id,m.instrument_id)=(catalog,successor) AND m.delivery_from<effective)
 THEN RAISE EXCEPTION 'gas_amendment_effective';END IF;
 -- Each physical side still running at the effective day is stated again, under its code, to at least its own end.
 -- Dropping one or ending it earlier is a termination of that side.
 IF EXISTS(SELECT 1 FROM trading.gas_bindings(catalog,trade,head) b
  JOIN trading.gas_component_terms r ON(r.catalog_id,r.instrument_id,r.role)=(b.catalog_id,b.instrument_id,'physical')
  WHERE(b.coverage_to IS NULL OR b.coverage_to>effective) AND least(r.delivery_to,coalesce(b.coverage_to,r.delivery_to))>effective
   AND NOT EXISTS(SELECT 1 FROM trading.gas_component_terms n
   WHERE(n.catalog_id,n.instrument_id,n.role,n.code)=(catalog,successor,'physical',r.code) AND n.delivery_to>=least(r.delivery_to,coalesce(b.coverage_to,r.delivery_to))))
 THEN RAISE EXCEPTION 'gas_amendment_term';END IF;
END$$;
ALTER FUNCTION trading.require_gas_running_terms(uuid,uuid,integer,uuid,date) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION trading.require_gas_running_terms(uuid,uuid,integer,uuid,date) FROM PUBLIC;

-- Each change below replaces exact text of a verified predecessor. A reader that took the head's one instrument takes
-- any binding of the head revision; the writer admits the second amendment policy.
DO $patch$DECLARE target record;change record;definition text;BEGIN
 FOR target IN SELECT * FROM(VALUES
  ('security.gas_position_scope(uuid,uuid[],uuid[],uuid[])','d8d5687e69fa6dad4152120e4d22a0e9757e2ab733609c05edda943641bf3765',jsonb_build_array(
    jsonb_build_array($b$  SELECT r.* FROM heads r
  JOIN trading.books b ON$b$,$a$  SELECT r.catalog_id,r.trade_id,r.book_id,g.instrument_id FROM heads r
  LEFT JOIN trading.gas_revision_bindings g ON(g.catalog_id,g.trade_id,g.revision)=(r.catalog_id,r.trade_id,r.revision)
  JOIN trading.books b ON$a$))),
  ('security.require_gas_quantity_trade(uuid,uuid,boolean)','e6451f77763f963995449650a0a59e8bf1a0d3da72eca423173470a4f1fcfa4e',jsonb_build_array(
    -- This check runs for every target of a facility read, so the head's own instrument keeps its index lookup and only
    -- a revision that retains earlier instruments, which always names an effective day, also checks theirs.
    jsonb_build_array($b$ THEN RAISE EXCEPTION 'gas_quantity_trade';END IF;$b$,
     $a$ OR h.effective_day IS NOT NULL AND EXISTS(SELECT 1 FROM trading.gas_revision_bindings b
  JOIN trading.gas_component_terms m ON(m.catalog_id,m.instrument_id)=(b.catalog_id,b.instrument_id)
  WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,trade,h.revision) AND b.instrument_id<>h.instrument_id AND NOT EXISTS(
  SELECT 1 FROM market_data.gas_valuation_assignments a WHERE(a.catalog_id,a.revision_id,a.code)=(catalog,m.definition_revision_id,m.assignment_code)
  AND security.market_fact_visible(a.catalog_id,a.revision_id,NULL) AND security.reference_access(a.reference_catalog_id,'ReadMarketData') AND security.reference_version_visible(a.reference_catalog_id,a.reference_revision_id) AND security.gas_setup_visible(a.catalog_id,a.setup_id)))
 THEN RAISE EXCEPTION 'gas_quantity_trade';END IF;$a$))),
  ('security.read_gas_valuation_quantities(uuid,uuid,uuid)','1f508d93eb712f60317dbe37094bc932c2c66e5c7998894ca7ddf2dc0888a75f',jsonb_build_array(
    jsonb_build_array($b$ IF head.trade_id IS NULL OR head.instrument_id IS DISTINCT FROM binding$b$,
     $a$ IF head.trade_id IS NULL OR NOT EXISTS(SELECT 1 FROM trading.gas_bindings(catalog,trade,head.revision) b WHERE b.instrument_id=binding)$a$))),
  ('security.read_gas_quantity_rows(uuid,uuid,text)','95e06eeb264a16d3c5d1cfcce1bd24d122e9f671bf153cfd8cc7167d35c80683',jsonb_build_array(
    jsonb_build_array($b$head integer;instrument uuid;result jsonb;$b$,$a$head integer;bound integer;result jsonb;$a$),
    jsonb_build_array($b$ SELECT r.instrument_id INTO STRICT instrument FROM trading.gas_trade_revisions r$b$,$a$ SELECT r.revision INTO STRICT bound FROM trading.gas_trade_revisions r$a$),
    jsonb_build_array($b$   WHERE(o.catalog_id,o.trade_id,o.instrument_id)=(catalog,trade,instrument)$b$,
     $a$   WHERE(o.catalog_id,o.trade_id)=(catalog,trade) AND o.instrument_id IN(SELECT b.instrument_id FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,trade,bound))$a$,2))),
  ('security.record_gas_daily_quantity(uuid,jsonb,timestamp with time zone,uuid)','c8b1553ab5f9cdd447a7425dbbfb9dc92403049b70d72c52cc3638cf605ffeed',jsonb_build_array(
    jsonb_build_array($b$ SELECT * INTO o FROM trading.gas_delivery_obligations WHERE(catalog_id,id,trade_id,instrument_id)=(catalog,obligation,trade,head.instrument_id);$b$,
     $a$ SELECT * INTO o FROM trading.gas_delivery_obligations WHERE(catalog_id,id,trade_id)=(catalog,obligation,trade)
  AND instrument_id IN(SELECT b.instrument_id FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,trade,head.revision)
   AND(b.coverage_from IS NULL OR b.coverage_from<=flow_day) AND(b.coverage_to IS NULL OR flow_day<b.coverage_to));$a$))),
  ('security.read_gas_bill_inputs(uuid,uuid,uuid,timestamp with time zone)','60683bf54280fa5825840abd469b82efb82dec0483c4dfbf9cc370fbfa6d8232',jsonb_build_array(
    jsonb_build_array($b$ IF h.trade_id IS NULL THEN RAISE EXCEPTION 'gas_bill_conflict';END IF;$b$,
     $a$ IF h.trade_id IS NULL THEN RAISE EXCEPTION 'gas_bill_conflict';END IF;
 IF(SELECT count(*) FROM trading.gas_bindings(catalog,trade,h.revision))<>1 THEN RAISE EXCEPTION 'gas_bill_revision';END IF;$a$))),
  ('security.issue_gas_bill(uuid,jsonb,timestamp with time zone,uuid,jsonb)','620daa05f2b06705ab40ac7d41bee13fa85bd292b0deef06f5fb60bb0dba2d99',jsonb_build_array(
    jsonb_build_array($b$ IF head.revision IS DISTINCT FROM(p->>'expectedRevision')::integer OR head.effective_at>as_of THEN RAISE EXCEPTION 'gas_bill_conflict';END IF;$b$,
     $a$ IF head.revision IS DISTINCT FROM(p->>'expectedRevision')::integer OR head.effective_at>as_of THEN RAISE EXCEPTION 'gas_bill_conflict';END IF;
 IF(SELECT count(*) FROM trading.gas_bindings(catalog,trade,head.revision))<>1 THEN RAISE EXCEPTION 'gas_bill_revision';END IF;$a$))),
  -- A whole replacement replaces every day of one instrument. A head that retains earlier terms is amended forward.
  ('security.gas_amendment_refusal(uuid,uuid,integer,uuid,timestamp with time zone)','d7b5b3ce55c9ec4fe2fb84933b3056886cf2c524b3d00d7ac29f1ab4451f382b',jsonb_build_array(
    jsonb_build_array($b$ IF h.trade_id IS NULL THEN RETURN 'gas_revision_conflict';END IF;$b$,
     $a$ IF h.trade_id IS NULL THEN RETURN 'gas_revision_conflict';END IF;
 IF(SELECT count(*) FROM trading.gas_bindings(catalog,trade,h.revision))<>1 THEN RETURN 'gas_amendment_retained';END IF;$a$))),
  -- Daily billing, its discovery and recorded payments read one instrument for each trade until they read bindings.
  -- A trade with several refuses by name rather than leave days out.
  ('security.record_gas_billing(uuid,jsonb,timestamp with time zone,uuid,jsonb)','7adeeca5b5ff55ec10fe336defca0e558475047d1815d9d535c984134b3f917f',jsonb_build_array(
    jsonb_build_array($b$ IF head.revision IS DISTINCT FROM(p->>'expectedRevision')::integer OR head.effective_at>as_of THEN RAISE EXCEPTION 'gas_billing_conflict';END IF;$b$,
     $a$ IF head.revision IS DISTINCT FROM(p->>'expectedRevision')::integer OR head.effective_at>as_of THEN RAISE EXCEPTION 'gas_billing_conflict';END IF;
 IF(SELECT count(*) FROM trading.gas_bindings(catalog,trade,head.revision))<>1 THEN RAISE EXCEPTION 'gas_billing_revision';END IF;$a$))),
  ('security.read_gas_billing_components(uuid,uuid,uuid,timestamp with time zone)','d5c0df4cfb3a1e52f0ed9e136aee3e8d0cfe809a21a398ebf039597c7ee6e0ef',jsonb_build_array(
    jsonb_build_array($b$ IF h.trade_id IS NULL THEN RAISE EXCEPTION 'gas_billing_conflict';END IF;$b$,
     $a$ IF h.trade_id IS NULL THEN RAISE EXCEPTION 'gas_billing_conflict';END IF;
 IF(SELECT count(*) FROM trading.gas_bindings(catalog,trade,h.revision))<>1 THEN RAISE EXCEPTION 'gas_billing_revision';END IF;$a$))),
  ('security.read_gas_billing_page(uuid,uuid[],uuid,timestamp with time zone,date,date,jsonb,integer)','a60498bd7f3da4b1e46f742647352c0255bed9c65ccb41cd95ce31be3714663d',jsonb_build_array(
    -- A trade with several bindings is left out of the page and named beside it, so the rest of its books still bill.
    jsonb_build_array($b$  WHERE h.book_id=ANY(books) AND m.role IN('consideration','fee','indexed_consideration')$b$,
     $a$  WHERE h.book_id=ANY(books) AND m.role IN('consideration','fee','indexed_consideration')
   AND(SELECT count(*) FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,h.trade_id,h.revision))=1$a$),
    jsonb_build_array($b$ RETURN jsonb_build_object('rows',items,'hasMore',has_more,'next',CASE WHEN has_more THEN next_cursor END);$b$,
     $a$ RETURN jsonb_build_object('rows',items,'hasMore',has_more,'next',CASE WHEN has_more THEN next_cursor END,
  'refusedTrades',(SELECT coalesce(jsonb_agg(jsonb_build_object('tradeId',h.trade_id,'bookId',h.book_id,'reason','gas_billing_revision') ORDER BY h.trade_id),'[]'::jsonb)
   FROM(SELECT DISTINCT ON(trade_id) * FROM trading.gas_trade_revisions t WHERE t.catalog_id=catalog
    AND security.ppa_visible_at(t.catalog_id,t.publication_order,t.effective_at,context,as_of) ORDER BY trade_id,revision DESC)h
   WHERE h.book_id=ANY(books) AND(SELECT count(*) FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,h.trade_id,h.revision))<>1
    AND EXISTS(SELECT 1 FROM trading.gas_revision_bindings b JOIN trading.gas_component_terms m ON(m.catalog_id,m.instrument_id)=(b.catalog_id,b.instrument_id)
     WHERE(b.catalog_id,b.trade_id,b.revision)=(h.catalog_id,h.trade_id,h.revision) AND m.role IN('consideration','fee','indexed_consideration')
      AND m.delivery_to>from_day AND m.delivery_from<to_day)));$a$))),
  ('security.record_gas_cash_payment(uuid,jsonb,timestamp with time zone)','25f2be71b6fcb2e43d2ea3a3240598b1b62a82e098fbc94d665f14ba513a13e1',jsonb_build_array(
    jsonb_build_array($b$ IF head.revision IS DISTINCT FROM(body->>'expectedRevision')::integer OR head.effective_at>as_of THEN RAISE EXCEPTION 'gas_payment_conflict';END IF;$b$,
     $a$ IF head.revision IS DISTINCT FROM(body->>'expectedRevision')::integer OR head.effective_at>as_of THEN RAISE EXCEPTION 'gas_payment_conflict';END IF;
 IF(SELECT count(*) FROM trading.gas_bindings(catalog,trade,head.revision))<>1 THEN RAISE EXCEPTION 'gas_payment_revision';END IF;$a$))),
  ('security.write_gas_composition(uuid,jsonb,timestamp with time zone,boolean)','33709838739024ff2f7ec2373fab38511142e8a908fd16a8ccc81543d47aad15',jsonb_build_array(
    jsonb_build_array($b$'reason','amendmentPolicy','exerciseRights'$b$,$a$'reason','amendmentPolicy','effectiveDay','exerciseRights'$a$),
    jsonb_build_array($b$  IF body->>'amendmentPolicy' IS DISTINCT FROM 'future_gas_composition_replace_v1' OR body->>'expectedRevision' IS NULL$b$,
     $a$  IF body->>'amendmentPolicy' IS NULL OR body->>'amendmentPolicy' NOT IN('future_gas_composition_replace_v1','running_gas_composition_forward_v1')
   OR(body->>'amendmentPolicy'='running_gas_composition_forward_v1')<>(body->>'effectiveDay' IS NOT NULL)
   OR body->>'effectiveDay' IS NOT NULL AND trading.gas_effective_day(body->>'effectiveDay') IS NULL OR body->>'expectedRevision' IS NULL$a$),
    jsonb_build_array($b$  refusal=security.gas_amendment_refusal(catalog,(body->>'tradeId')::uuid,(body->>'expectedRevision')::integer,(body->>'bindingId')::uuid,valuation);$b$,
     $a$  refusal=CASE WHEN body->>'effectiveDay' IS NULL THEN security.gas_amendment_refusal(catalog,(body->>'tradeId')::uuid,(body->>'expectedRevision')::integer,(body->>'bindingId')::uuid,valuation)
   ELSE security.gas_running_amendment_refusal(catalog,(body->>'tradeId')::uuid,(body->>'expectedRevision')::integer,(body->>'bindingId')::uuid,valuation,(body->>'effectiveDay')::date) END;$a$),
    jsonb_build_array($b$ INSERT INTO trading.gas_trade_revisions VALUES(catalog,trade,CASE WHEN amending THEN amend_head.revision+1 ELSE 1 END,instrument,book,operation,q.actor_id,base,NULL,(body->>'legalEntityId')::uuid,(body->>'legalEntityRevision')::integer,(body->>'counterpartyId')::uuid,(body->>'counterpartyRevision')::integer,publication,valuation);$b$,
     $a$ IF NOT amending AND body ? 'effectiveDay' THEN RAISE EXCEPTION 'gas_composition_input';END IF;
 IF body->>'effectiveDay' IS NOT NULL THEN
  -- Retained days stay under the book and parties they were delivered under, so a running amendment keeps them.
  IF(amend_head.book_id,amend_head.legal_entity_id,amend_head.legal_entity_revision,amend_head.counterparty_id,amend_head.counterparty_revision) IS DISTINCT FROM
   (book,(body->>'legalEntityId')::uuid,(body->>'legalEntityRevision')::integer,(body->>'counterpartyId')::uuid,(body->>'counterpartyRevision')::integer)
  THEN RAISE EXCEPTION 'gas_amendment_party';END IF;
  PERFORM trading.require_gas_running_terms(catalog,trade,amend_head.revision,instrument,(body->>'effectiveDay')::date);
 END IF;
 INSERT INTO trading.gas_trade_revisions VALUES(catalog,trade,CASE WHEN amending THEN amend_head.revision+1 ELSE 1 END,instrument,book,operation,q.actor_id,base,NULL,(body->>'legalEntityId')::uuid,(body->>'legalEntityRevision')::integer,(body->>'counterpartyId')::uuid,(body->>'counterpartyRevision')::integer,publication,valuation,(body->>'effectiveDay')::date);$a$)))
 )v(signature,hash,changes) LOOP
  definition=pg_get_functiondef(to_regprocedure(target.signature));
  IF definition IS NULL OR encode(sha256(convert_to(definition,'UTF8')),'hex')<>target.hash
  THEN RAISE EXCEPTION 'gas_binding_upgrade: unexpected %',target.signature USING ERRCODE='55000';END IF;
  FOR change IN SELECT c->>0 before_text,c->>1 after_text,coalesce((c->>2)::integer,1) occurrences FROM jsonb_array_elements(target.changes) c LOOP
   IF(length(definition)-length(replace(definition,change.before_text,'')))/length(change.before_text)<>change.occurrences
   THEN RAISE EXCEPTION 'gas_binding_upgrade: unexpected text in %',target.signature USING ERRCODE='55000';END IF;
   definition=replace(definition,change.before_text,change.after_text);
  END LOOP;
  EXECUTE definition;
 END LOOP;
END$patch$;
COMMIT;
