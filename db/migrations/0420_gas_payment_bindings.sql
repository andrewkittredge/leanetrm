-- A recorded gas payment names the binding whose schedule it settles (D473). A trade with one binding names it by itself.
-- The payment's lineage is keyed by that binding's instrument, so a later revision stays with it, and a running
-- amendment refuses only a payment whose kept days reach its effective day.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

DO $$BEGIN
 IF(SELECT count(*) FROM pg_constraint WHERE conrelid='trading.gas_cash_payments'::regclass AND pg_get_constraintdef(oid) IN(
   'UNIQUE (catalog_id, trade_id, slot, business_key, id)','UNIQUE (catalog_id, trade_id, slot, business_key, revision)',
   'FOREIGN KEY (catalog_id, trade_id, slot, business_key, previous_id) REFERENCES trading.gas_cash_payments(catalog_id, trade_id, slot, business_key, id)',
   'FOREIGN KEY (catalog_id, trade_id, trade_revision, instrument_id) REFERENCES trading.gas_trade_revisions(catalog_id, trade_id, revision, instrument_id)'))<>4
 THEN RAISE EXCEPTION 'gas_payment_binding_upgrade: unexpected payment keys' USING ERRCODE='55000';END IF;
 IF EXISTS(SELECT 1 FROM trading.gas_cash_payments p JOIN trading.gas_cash_payments q ON(q.catalog_id,q.id)=(p.catalog_id,p.previous_id)
  WHERE q.instrument_id<>p.instrument_id)
 THEN RAISE EXCEPTION 'gas_payment_binding_upgrade: a payment lineage names more than one instrument' USING ERRCODE='55000';END IF;
END$$;
-- Every existing payment names its revision's own instrument, which is that revision's one binding, and every existing
-- lineage holds one instrument, as checked above.
ALTER TABLE trading.gas_cash_payments
 DROP CONSTRAINT gas_cash_payments_catalog_id_trade_id_slot_business_key_pr_fkey,
 DROP CONSTRAINT gas_cash_payments_catalog_id_trade_id_slot_business_key_id_key,
 DROP CONSTRAINT gas_cash_payments_catalog_id_trade_id_slot_business_key_rev_key,
 DROP CONSTRAINT gas_cash_payments_catalog_id_trade_id_trade_revision_instr_fkey,
 ADD CONSTRAINT gas_cash_payments_lineage UNIQUE(catalog_id,trade_id,instrument_id,slot,business_key,id),
 ADD CONSTRAINT gas_cash_payments_lineage_revision UNIQUE(catalog_id,trade_id,instrument_id,slot,business_key,revision),
 ADD CONSTRAINT gas_cash_payments_previous FOREIGN KEY(catalog_id,trade_id,instrument_id,slot,business_key,previous_id)
  REFERENCES trading.gas_cash_payments(catalog_id,trade_id,instrument_id,slot,business_key,id),
 ADD CONSTRAINT gas_cash_payments_binding FOREIGN KEY(catalog_id,trade_id,trade_revision,instrument_id)
  REFERENCES trading.gas_revision_bindings(catalog_id,trade_id,revision,instrument_id);

-- The days of each allocated occurrence that a payment's binding keeps in a revision, for the latest revision of each
-- payment, as valuation reads it. A pinned read sees the revisions known at its cutoff; the writer sees every one.
CREATE FUNCTION security.gas_paid_days(catalog uuid,trade uuid,head integer) RETURNS TABLE(kept_from date,kept_to date)
LANGUAGE sql SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT greatest(r.delivery_from,coalesce(b.coverage_from,r.delivery_from)),least(r.delivery_to,coalesce(b.coverage_to,r.delivery_to))
 FROM(SELECT DISTINCT ON(p.instrument_id,p.slot,p.business_key) p.* FROM trading.gas_cash_payments p
  WHERE(p.catalog_id,p.trade_id)=(catalog,trade)
   AND(security.current_write_context() OR security.trading_visible(catalog,p.publication_order,timestamptz '0001-01-01 UTC'))
  ORDER BY p.instrument_id,p.slot,p.business_key,p.revision DESC)p
 JOIN trading.gas_cash_payment_allocations x ON(x.catalog_id,x.payment_id)=(p.catalog_id,p.id)
 JOIN trading.side_schedule_rows r ON(r.catalog_id,r.schedule_id,r.ordinal)=(x.catalog_id,x.schedule_id,x.row_ordinal)
 JOIN trading.gas_revision_bindings b ON(b.catalog_id,b.trade_id,b.revision,b.instrument_id)=(p.catalog_id,p.trade_id,head,p.instrument_id)$$;
ALTER FUNCTION security.gas_paid_days(uuid,uuid,integer) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.gas_paid_days(uuid,uuid,integer) FROM PUBLIC;

DO $patch$DECLARE target record;change record;definition text;BEGIN
 FOR target IN SELECT * FROM(VALUES
  ('security.record_gas_cash_payment(uuid,jsonb,timestamp with time zone)','9cff531f53a68226dd6e652f9ea5357d2fa7d4f071a97fbabcceddd03c1db9d2',jsonb_build_array(
    jsonb_build_array($b$ prior trading.gas_cash_payments;command$b$,$a$ prior trading.gas_cash_payments;bound trading.gas_revision_bindings;command$a$,1),
    jsonb_build_array($b$ EXISTS(SELECT 1 FROM jsonb_object_keys(body) k WHERE k NOT IN('operationId','tradeId','expectedRevision','slot','businessKey','paidAt','currency','amount','allocations')) OR$b$,
     $a$ EXISTS(SELECT 1 FROM jsonb_object_keys(body) k WHERE k NOT IN('operationId','tradeId','bindingId','expectedRevision','slot','businessKey','paidAt','currency','amount','allocations')) OR
 (body?'bindingId' AND(jsonb_typeof(body->'bindingId') IS DISTINCT FROM 'string' OR
  body->>'bindingId'!~'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$')) OR$a$,1),
    jsonb_build_array($b$ IF(SELECT count(*) FROM trading.gas_bindings(catalog,trade,head.revision))<>1 THEN RAISE EXCEPTION 'gas_payment_revision';END IF;$b$,
     $a$ -- The binding whose schedule the payment settles. A trade with one binding names it by itself; one with several requires it.
 SELECT * INTO bound FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,trade,head.revision)
  AND(b.instrument_id=(body->>'bindingId')::uuid OR body->>'bindingId' IS NULL AND(SELECT count(*) FROM trading.gas_bindings(catalog,trade,head.revision))=1);
 IF bound.instrument_id IS NULL THEN RAISE EXCEPTION 'gas_payment_binding';END IF;$a$,1),
    jsonb_build_array($b$head.instrument_id$b$,$a$bound.instrument_id$a$,6),
    -- An occurrence is the binding's only while some of its days are; one wholly outside its coverage is another binding's.
    jsonb_build_array($b$  IF guard.ordinal IS NULL OR day_end IS NULL OR day_end>paid THEN RAISE EXCEPTION 'gas_payment_occurrence';END IF;$b$,
     $a$  IF guard.ordinal IS NULL OR day_end IS NULL OR day_end>paid OR bound.coverage_to<=guard.delivery_from OR guard.delivery_to<=bound.coverage_from
  THEN RAISE EXCEPTION 'gas_payment_occurrence';END IF;$a$,1),
    jsonb_build_array($b$ SELECT * INTO prior FROM trading.gas_cash_payments WHERE(catalog_id,trade_id,slot,business_key)=(catalog,trade,slot_number,key) ORDER BY revision DESC LIMIT 1;$b$,
     $a$ SELECT * INTO prior FROM trading.gas_cash_payments WHERE(catalog_id,trade_id,instrument_id,slot,business_key)=(catalog,trade,bound.instrument_id,slot_number,key) ORDER BY revision DESC LIMIT 1;$a$,1),
    -- The same fact is the same payment whichever trade revision is current: an amendment keeps the binding's payments.
    jsonb_build_array($b$ IF prior.id IS NOT NULL AND(prior.trade_revision,prior.paid_at,prior.amount)=(head.revision,paid,total) AND NOT EXISTS($b$,
     $a$ IF prior.id IS NOT NULL AND(prior.paid_at,prior.amount)=(paid,total) AND NOT EXISTS($a$,1))),
  -- A recorded payment keeps the days it settles. One allocated to an occurrence whose kept days all fall on or after the
  -- effective day would settle nothing the trade still holds, and refuses for everyone. One whose kept days straddle the
  -- effective day refuses (gas_amendment_payment_period) unless the role may amend behind settlement (D442); its binding then keeps the share before the
  -- day, and cash beyond it shows overpaid. Every recorded revision counts.
  ('security.gas_running_amendment_refusal(uuid,uuid,integer,uuid,timestamp with time zone,date)','05d55692b3db548b118bd1c7249ecb0f64ce237869ed345c8c82fe5daac6cda5',jsonb_build_array(
    jsonb_build_array($b$ IF EXISTS(SELECT 1 FROM trading.gas_cash_payments p WHERE(p.catalog_id,p.trade_id)=(catalog,trade)
   AND(security.current_write_context() OR security.trading_visible(catalog,p.publication_order,timestamptz '0001-01-01 UTC')))
 THEN RETURN 'gas_amendment_payment';END IF;$b$,
     $a$ IF EXISTS(SELECT 1 FROM security.gas_paid_days(catalog,trade,h.revision) d WHERE d.kept_from>=effective)
 THEN RETURN 'gas_amendment_paid';END IF;
 IF EXISTS(SELECT 1 FROM security.gas_paid_days(catalog,trade,h.revision) d WHERE d.kept_to>effective)
  AND security.trading_access(catalog,'AmendBehindSettlement') IS NOT TRUE
 THEN RETURN 'gas_amendment_payment_period';END IF;$a$,1)))
 )v(signature,hash,changes) LOOP
  definition=pg_get_functiondef(to_regprocedure(target.signature));
  IF definition IS NULL OR encode(sha256(convert_to(definition,'UTF8')),'hex')<>target.hash
  THEN RAISE EXCEPTION 'gas_payment_binding_upgrade: unexpected %',target.signature USING ERRCODE='55000';END IF;
  FOR change IN SELECT c->>0 before_text,c->>1 after_text,(c->>2)::integer occurrences FROM jsonb_array_elements(target.changes) c LOOP
   IF(length(definition)-length(replace(definition,change.before_text,'')))/length(change.before_text)<>change.occurrences
   THEN RAISE EXCEPTION 'gas_payment_binding_upgrade: unexpected text in %',target.signature USING ERRCODE='55000';END IF;
   definition=replace(definition,change.before_text,change.after_text);
  END LOOP;
  EXECUTE definition;
 END LOOP;
END$patch$;
COMMIT;
