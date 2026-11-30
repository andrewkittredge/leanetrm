-- D485: a running amendment tests each row of a retained charge, not its whole term. An effective day that starts a row cuts
-- the charge between rows: its earlier rows stay with the kept binding, and the stated terms carry it again from that day,
-- economically unchanged, to its end. A day inside a row still refuses, and so does a cut charge clocked on a physical side
-- that has ended by the effective day.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

DO $patch$DECLARE target record;change record;definition text;BEGIN
 FOR target IN SELECT * FROM(VALUES
  ('security.gas_running_amendment_refusal(uuid,uuid,integer,uuid,timestamp with time zone,date)','98caab04be80fc51f89dbea23b1f7f321bdb64c56c50d003f1330695b40a0c74',jsonb_build_array(
    jsonb_build_array($b$WHERE NOT asked AND m.role='charge' AND m.delivery_from<effective AND effective<m.delivery_to AND(b.coverage_to IS NULL OR effective<b.coverage_to))$b$,
     $a$WHERE NOT asked AND m.role='charge' AND m.delivery_from<effective AND effective<m.delivery_to AND(b.coverage_to IS NULL OR effective<b.coverage_to)
   -- The charge is cut only between its rows: the effective day refuses when one of the charge's payment rows holds it.
   AND EXISTS(SELECT 1 FROM trading.instrument_side_schedules s JOIN trading.side_schedule_rows r ON(r.catalog_id,r.schedule_id)=(s.catalog_id,s.schedule_id)
    WHERE(s.catalog_id,s.instrument_id,s.slot)=(m.catalog_id,m.instrument_id,m.slot) AND r.operation='output_guard' AND r.grid_ordinal IS NULL
     AND r.local_key='payment/'||r.payment_ordinal||'/value' AND r.delivery_from<effective AND effective<r.delivery_to))$a$),
    jsonb_build_array($b$ THEN RETURN 'gas_amendment_charge';END IF;$b$,
     $a$ THEN RETURN 'gas_amendment_charge';END IF;
 -- A charge the effective day cuts is stated again with the physical side that clocks it. A side that has ended by that day
 -- is not stated again, so a charge it clocks cannot be.
 IF NOT asked AND EXISTS(SELECT 1 FROM trading.gas_bindings(catalog,trade,h.revision) b
  JOIN trading.gas_component_terms m ON(m.catalog_id,m.instrument_id,m.role)=(b.catalog_id,b.instrument_id,'charge')
  JOIN trading.gas_component_terms k ON(k.catalog_id,k.instrument_id,k.slot)=(m.catalog_id,m.instrument_id,m.clock_slot)
  WHERE m.delivery_from<effective AND effective<m.delivery_to AND(b.coverage_to IS NULL OR effective<b.coverage_to) AND k.delivery_to<=effective)
 THEN RETURN 'gas_amendment_charge_clock';END IF;$a$))),
  ('trading.require_gas_running_terms(uuid,uuid,integer,uuid,date)','a1908fd15d56deec4dd693d32bbc2ab303dd481d5a450ba8b1dbcc54c9975753',jsonb_build_array(
    jsonb_build_array($b$ THEN RAISE EXCEPTION 'gas_amendment_term';END IF;$b$,
     $a$ THEN RAISE EXCEPTION 'gas_amendment_term';END IF;
 -- A retained charge the effective day cuts between its rows is stated again under its code from that day, to the same
 -- end, with the same basis, direction, rate, daily quantity, payment terms, valuation assignment and clock side.
 IF EXISTS(SELECT 1 FROM trading.gas_bindings(catalog,trade,head) b
  JOIN trading.gas_component_terms r ON(r.catalog_id,r.instrument_id,r.role)=(b.catalog_id,b.instrument_id,'charge')
  JOIN trading.gas_component_terms rc ON(rc.catalog_id,rc.instrument_id,rc.slot)=(r.catalog_id,r.instrument_id,r.clock_slot)
  WHERE(b.coverage_to IS NULL OR b.coverage_to>effective) AND r.delivery_from<effective AND effective<r.delivery_to
   AND NOT EXISTS(SELECT 1 FROM trading.gas_component_terms n
    JOIN trading.gas_component_terms nc ON(nc.catalog_id,nc.instrument_id,nc.slot)=(n.catalog_id,n.instrument_id,n.clock_slot)
    WHERE(n.catalog_id,n.instrument_id,n.role,n.code)=(catalog,successor,'charge',r.code)
     AND(n.charge_basis,n.direction,n.price,n.charge_quantity_n,n.charge_quantity_d,n.payment_day,n.payment_convention,
      n.assignment_code,n.definition_revision_id,n.delivery_from,n.delivery_to,nc.code)
     IS NOT DISTINCT FROM(r.charge_basis,r.direction,r.price,r.charge_quantity_n,r.charge_quantity_d,r.payment_day,r.payment_convention,
      r.assignment_code,r.definition_revision_id,effective,r.delivery_to,rc.code)))
 THEN RAISE EXCEPTION 'gas_amendment_charge_terms';END IF;$a$)))
 )v(signature,hash,changes) LOOP
  definition=pg_get_functiondef(to_regprocedure(target.signature));
  IF definition IS NULL OR encode(sha256(convert_to(definition,'UTF8')),'hex')<>target.hash
  THEN RAISE EXCEPTION 'gas_charge_rows_upgrade: unexpected %',target.signature USING ERRCODE='55000';END IF;
  FOR change IN SELECT c->>0 before_text,c->>1 after_text FROM jsonb_array_elements(target.changes) c LOOP
   IF(length(definition)-length(replace(definition,change.before_text,'')))/length(change.before_text)<>1
   THEN RAISE EXCEPTION 'gas_charge_rows_upgrade: unexpected text in %',target.signature USING ERRCODE='55000';END IF;
   definition=replace(definition,change.before_text,change.after_text);
  END LOOP;
  EXECUTE definition;
 END LOOP;
END$patch$;
COMMIT;
