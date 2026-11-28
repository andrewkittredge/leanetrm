-- Daily gas billing and monthly bills read every binding of an amended trade (D471).
-- A claim is still a payment slot and a gas day; the binding whose coverage holds the day resolves it.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

-- A determination records the revision it was made under and the instrument of the binding that holds its day. Every
-- existing row names a revision's own instrument, which is that revision's one binding.
DO $$BEGIN
 IF NOT EXISTS(SELECT 1 FROM pg_constraint WHERE conrelid='trading.gas_cash_determinations'::regclass
  AND conname='gas_cash_determinations_catalog_id_trade_id_trade_revision_fkey'
  AND pg_get_constraintdef(oid)='FOREIGN KEY (catalog_id, trade_id, trade_revision, instrument_id) REFERENCES trading.gas_trade_revisions(catalog_id, trade_id, revision, instrument_id)')
 THEN RAISE EXCEPTION 'gas_billing_binding_upgrade: unexpected determination reference' USING ERRCODE='55000';END IF;
END$$;
ALTER TABLE trading.gas_cash_determinations DROP CONSTRAINT gas_cash_determinations_catalog_id_trade_id_trade_revision_fkey,
 ADD CONSTRAINT gas_cash_determinations_binding FOREIGN KEY(catalog_id,trade_id,trade_revision,instrument_id)
  REFERENCES trading.gas_revision_bindings(catalog_id,trade_id,revision,instrument_id);

-- The quantity a binding holds: that of the latest revision up to the head that names its instrument, which is the
-- revision that booked it.
CREATE FUNCTION trading.gas_binding_quantity(catalog uuid,trade uuid,head integer,instrument uuid) RETURNS numeric
LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 SELECT r.quantity FROM trading.gas_trade_revisions r WHERE(r.catalog_id,r.trade_id,r.instrument_id)=(catalog,trade,instrument)
  AND r.revision<=head ORDER BY r.revision DESC LIMIT 1$$;
ALTER FUNCTION trading.gas_binding_quantity(uuid,uuid,integer,uuid) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION trading.gas_binding_quantity(uuid,uuid,integer,uuid) FROM PUBLIC;

-- The days a monthly bill expects: each binding's billable payment days inside its coverage.
CREATE FUNCTION security.gas_bill_binding_days(catalog uuid,trade uuid,head integer)
RETURNS TABLE(instrument_id uuid,slot integer,day date)
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT b.instrument_id,e.slot,e.day FROM trading.gas_revision_bindings b
 CROSS JOIN LATERAL security.gas_bill_expected_days(catalog,b.instrument_id) e(slot,day)
 WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,trade,head)
  AND(b.coverage_from IS NULL OR e.day>=b.coverage_from) AND(b.coverage_to IS NULL OR e.day<b.coverage_to)$$;
ALTER FUNCTION security.gas_bill_binding_days(uuid,uuid,integer) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.gas_bill_binding_days(uuid,uuid,integer) FROM PUBLIC;

DO $patch$DECLARE target record;change record;definition text;BEGIN
 FOR target IN SELECT * FROM(VALUES
  -- The writer resolves the binding that holds the day, and uses its instrument and the quantity it holds.
  ('security.record_gas_billing(uuid,jsonb,timestamp with time zone,uuid,jsonb)','7f7732dc73b0413012ee9d136f6a348a60a6d5993ee5ade82620806792dec911',jsonb_build_array(
    jsonb_build_array($b$ indexed boolean;fixing uuid;$b$,$a$ indexed boolean;fixing uuid;bound uuid;held numeric;$a$),
    -- The composition and quantity writers hold this lock: an amendment and a determination never pass each other
    -- between the head read and the insert.
    jsonb_build_array($b$ SELECT * INTO head FROM trading.gas_trade_revisions WHERE(catalog_id,trade_id)=(catalog,trade) ORDER BY revision DESC LIMIT 1;$b$,
     $a$ PERFORM pg_advisory_xact_lock(730849102);
 SELECT * INTO head FROM trading.gas_trade_revisions WHERE(catalog_id,trade_id)=(catalog,trade) ORDER BY revision DESC LIMIT 1;$a$),
    jsonb_build_array($b$ IF(SELECT count(*) FROM trading.gas_bindings(catalog,trade,head.revision))<>1 THEN RAISE EXCEPTION 'gas_billing_revision';END IF;$b$,
     $a$ SELECT b.instrument_id INTO bound FROM trading.gas_bindings(catalog,trade,head.revision,flow_day) b;
 IF bound IS NULL THEN RAISE EXCEPTION 'gas_billing_interval';END IF;
 held=trading.gas_binding_quantity(catalog,trade,head.revision,bound);$a$),
    jsonb_build_array($b$head.instrument_id$b$,$a$bound$a$,10),
    jsonb_build_array($b$head.quantity$b$,$a$held$a$,3))),
  ('security.read_gas_billing_components(uuid,uuid,uuid,timestamp with time zone)','8e42cff51b13c8e28164d744e764a8eddcd9273077bae189353783b8e9b9a3ae',jsonb_build_array(
    jsonb_build_array($b$ IF(SELECT count(*) FROM trading.gas_bindings(catalog,trade,h.revision))<>1 THEN RAISE EXCEPTION 'gas_billing_revision';END IF;
 PERFORM security.read_instrument_side_schedule_headers(catalog,h.instrument_id,context,as_of);$b$,
     $a$ PERFORM security.read_instrument_side_schedule_headers(catalog,b.instrument_id,context,as_of)
  FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,trade,h.revision);$a$),
    jsonb_build_array($b$ORDER BY x.slot)$b$,$a$ORDER BY x.binding_ordinal,x.slot)$a$),
    jsonb_build_array($b$SELECT h.revision,h.instrument_id,m.slot,$b$,$a$SELECT h.revision,b.instrument_id,b.ordinal binding_ordinal,b.coverage_from,b.coverage_to,
            (SELECT count(*) FROM trading.gas_revision_bindings x WHERE(x.catalog_id,x.trade_id,x.revision)=(b.catalog_id,b.trade_id,b.revision)) bindings,m.slot,$a$),
    jsonb_build_array($b$h.quantity::text held_base$b$,$a$trading.gas_binding_quantity(catalog,trade,h.revision,b.instrument_id)::text held_base$a$),
    jsonb_build_array($b$            FROM LATERAL(SELECT * FROM trading.gas_component_terms
                WHERE(catalog_id,instrument_id)=(catalog,h.instrument_id) AND role IN('consideration','fee','indexed_consideration') OFFSET 0)m$b$,
     $a$            FROM trading.gas_revision_bindings b CROSS JOIN LATERAL(SELECT * FROM trading.gas_component_terms
                WHERE(catalog_id,instrument_id)=(catalog,b.instrument_id) AND role IN('consideration','fee','indexed_consideration')
                 AND(b.coverage_to IS NULL OR delivery_from<b.coverage_to) AND(b.coverage_from IS NULL OR b.coverage_from<delivery_to) OFFSET 0)m$a$),
    jsonb_build_array($b$                WHERE(catalog_id,revision_id,code)=(q.catalog_id,q.revision_id,q.currency_code) OFFSET 0)cur
)x;$b$,$a$                WHERE(catalog_id,revision_id,code)=(q.catalog_id,q.revision_id,q.currency_code) OFFSET 0)cur
            WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,trade,h.revision)
)x;$a$))),
  -- Inputs and contracts carry the obligations of every binding; each obligation names its instrument.
  ('security.read_gas_billing_inputs(uuid,uuid,uuid,timestamp with time zone,date,date,text)','2265e0a6af8f4ec4e557f2414083947ad7b905d2f938e3d3dd613ee7ca22de80',jsonb_build_array(
    jsonb_build_array($b$ PERFORM security.read_instrument_side_schedule_headers(catalog,h.instrument_id,context,as_of);$b$,
     $a$ PERFORM security.read_instrument_side_schedule_headers(catalog,b.instrument_id,context,as_of)
  FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,trade,h.revision);$a$),
    jsonb_build_array($b$(o.catalog_id,o.trade_id,o.instrument_id)=(catalog,trade,h.instrument_id)$b$,
     $a$(o.catalog_id,o.trade_id)=(catalog,trade) AND o.instrument_id IN(SELECT b.instrument_id FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,trade,h.revision))$a$,3))),
  ('security.read_gas_billing_contracts(uuid,uuid,uuid,timestamp with time zone)','be11552a1b90d37cee636cc058a84b58ec00b15ab68a4291f99d47ab4f599ddf',jsonb_build_array(
    jsonb_build_array($b$ PERFORM security.read_instrument_side_schedule_headers(catalog,h.instrument_id,context,as_of);$b$,
     $a$ PERFORM security.read_instrument_side_schedule_headers(catalog,b.instrument_id,context,as_of)
  FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,trade,h.revision);$a$),
    jsonb_build_array($b$(o.catalog_id,o.trade_id,o.instrument_id)=(catalog,trade,h.instrument_id)$b$,
     $a$(o.catalog_id,o.trade_id)=(catalog,trade) AND o.instrument_id IN(SELECT b.instrument_id FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,trade,h.revision))$a$))),
  -- The fixing of the binding that holds the day.
  ('security.read_gas_billing_fixing(uuid,uuid,integer,date,uuid,timestamp with time zone)','8d44d1a8c343edb2095e1d7fd5188f387760dd87fd9eac7e2eba71452fc22e54',jsonb_build_array(
    jsonb_build_array($b$ IF h.trade_id IS NULL THEN RAISE EXCEPTION 'gas_billing_conflict';END IF;$b$,
     $a$ IF h.trade_id IS NULL THEN RAISE EXCEPTION 'gas_billing_conflict';END IF;
 IF flow_day IS NULL THEN RAISE EXCEPTION 'gas_billing_interval';END IF;
 SELECT b.instrument_id INTO bound FROM trading.gas_bindings(catalog,trade,h.revision,flow_day) b;
 IF bound IS NULL THEN RAISE EXCEPTION 'gas_billing_interval';END IF;$a$),
    jsonb_build_array($b$DECLARE h trading.gas_trade_revisions;$b$,$a$DECLARE h trading.gas_trade_revisions;bound uuid;$a$),
    jsonb_build_array($b$h.instrument_id$b$,$a$bound$a$,3))),
  -- A monthly bill expects each binding's days inside its coverage, and admits a determination of any binding.
  ('security.read_gas_bill_inputs(uuid,uuid,uuid,timestamp with time zone)','6eed129c689ce21e03e6da767422e6cc7cbe5ac3bd013ef54d89c55e9230d403',jsonb_build_array(
    jsonb_build_array($b$ IF(SELECT count(*) FROM trading.gas_bindings(catalog,trade,h.revision))<>1 THEN RAISE EXCEPTION 'gas_bill_revision';END IF;
 PERFORM security.read_instrument_side_schedule_headers(catalog,h.instrument_id,context,as_of);
 SELECT coalesce(jsonb_agg(to_jsonb(p) ORDER BY p.slot),'[]'::jsonb) INTO payments FROM security.gas_bill_payments(catalog,h.instrument_id)p;
 SELECT coalesce(jsonb_agg(to_jsonb(e) ORDER BY e.slot,e.day),'[]'::jsonb) INTO expected FROM security.gas_bill_expected_days(catalog,h.instrument_id)e;$b$,
     $a$ PERFORM security.read_instrument_side_schedule_headers(catalog,b.instrument_id,context,as_of)
  FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,trade,h.revision);
 SELECT coalesce(jsonb_agg(to_jsonb(p)||jsonb_build_object('instrument_id',b.instrument_id,'coverage_from',b.coverage_from,'coverage_to',b.coverage_to)
   ORDER BY b.ordinal,p.slot),'[]'::jsonb) INTO payments
  FROM trading.gas_revision_bindings b CROSS JOIN LATERAL security.gas_bill_payments(catalog,b.instrument_id)p
  JOIN trading.gas_component_terms m ON(m.catalog_id,m.instrument_id,m.slot)=(catalog,b.instrument_id,p.slot)
  WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,trade,h.revision)
   AND(b.coverage_to IS NULL OR m.delivery_from<b.coverage_to) AND(b.coverage_from IS NULL OR b.coverage_from<m.delivery_to);
 SELECT coalesce(jsonb_agg(to_jsonb(e) ORDER BY e.slot,e.day),'[]'::jsonb) INTO expected FROM security.gas_bill_binding_days(catalog,trade,h.revision)e;$a$),
    jsonb_build_array($b$ RETURN jsonb_build_object('header',jsonb_build_object('trade_id',h.trade_id,'revision',h.revision,'instrument_id',h.instrument_id),$b$,
     $a$ RETURN jsonb_build_object('header',jsonb_build_object('trade_id',h.trade_id,'revision',h.revision,'instrument_id',h.instrument_id,
   'bindings',(SELECT jsonb_agg(b.instrument_id ORDER BY b.ordinal) FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,trade,h.revision))),$a$))),
  ('security.issue_gas_bill(uuid,jsonb,timestamp with time zone,uuid,jsonb)','8f6436ad0e8f59769a4d93dcdc8c92b64682b4bca4950b302147371b2a233ba3',jsonb_build_array(
    jsonb_build_array($b$ IF(SELECT count(*) FROM trading.gas_bindings(catalog,trade,head.revision))<>1 THEN RAISE EXCEPTION 'gas_bill_revision';END IF;
$b$,''),
    jsonb_build_array($b$security.gas_bill_expected_days(catalog,head.instrument_id) e$b$,$a$security.gas_bill_binding_days(catalog,trade,head.revision) e$a$,2),
    jsonb_build_array($b$WHERE(d.catalog_id,d.trade_id,d.cash_slot,d.day)=(catalog,trade,e.slot,e.day)$b$,
     $a$WHERE(d.catalog_id,d.trade_id,d.instrument_id,d.cash_slot,d.day)=(catalog,trade,e.instrument_id,e.slot,e.day)$a$),
    jsonb_build_array($b$ -- Billing a month that holds determinations of an earlier instrument is separate work.$b$,
     $a$ -- Every determination of the month is a billable payment day of the binding that governs it.$a$),
    jsonb_build_array($b$AND d.instrument_id<>head.instrument_id) THEN RAISE EXCEPTION 'gas_bill_revision';END IF;$b$,
     $a$AND NOT EXISTS(SELECT 1 FROM security.gas_bill_binding_days(catalog,trade,head.revision) e
   WHERE(e.instrument_id,e.slot,e.day)=(d.instrument_id,d.cash_slot,d.day))) THEN RAISE EXCEPTION 'gas_bill_revision';END IF;$a$))),
  -- With billing reading bindings, a billed trade may be amended; nothing billed lies on or after the effective day.
  ('security.gas_running_amendment_refusal(uuid,uuid,integer,uuid,timestamp with time zone,date)','5270f631d8445951dff9a54b791e63a250c49e1ef88602d02bbea4c816f123d0',jsonb_build_array(
    jsonb_build_array($b$ -- Billing reads one instrument for each trade until it reads bindings; a billed trade keeps its one instrument until then.
 IF EXISTS(SELECT 1 FROM trading.gas_cash_determinations d WHERE(d.catalog_id,d.trade_id)=(catalog,trade)) OR
  EXISTS(SELECT 1 FROM trading.gas_bills d WHERE(d.catalog_id,d.trade_id)=(catalog,trade))
 THEN RETURN 'gas_amendment_billed';END IF;$b$,
     $a$ -- A determination stays with the binding that held its day, so none may lie on or after the effective day.
 -- A bill line names a determination, so this covers bills too. It precedes the quantity refusal: the determination
 -- is the more specific reason.
 IF EXISTS(SELECT 1 FROM trading.gas_cash_determinations d WHERE(d.catalog_id,d.trade_id)=(catalog,trade) AND d.day>=effective)
 THEN RETURN 'gas_amendment_billed';END IF;$a$)))
 )v(signature,hash,changes) LOOP
  definition=pg_get_functiondef(to_regprocedure(target.signature));
  IF definition IS NULL OR encode(sha256(convert_to(definition,'UTF8')),'hex')<>target.hash
  THEN RAISE EXCEPTION 'gas_billing_binding_upgrade: unexpected %',target.signature USING ERRCODE='55000';END IF;
  FOR change IN SELECT c->>0 before_text,c->>1 after_text,coalesce((c->>2)::integer,1) occurrences FROM jsonb_array_elements(target.changes) c LOOP
   IF(length(definition)-length(replace(definition,change.before_text,'')))/length(change.before_text)<>change.occurrences
   THEN RAISE EXCEPTION 'gas_billing_binding_upgrade: unexpected text in %',target.signature USING ERRCODE='55000';END IF;
   definition=replace(definition,change.before_text,change.after_text);
  END LOOP;
  EXECUTE definition;
 END LOOP;
END$patch$;
COMMIT;
