-- The running amendment refusal answers a request without an effective day with the refusals that do not depend on one
-- (D472). A ticket asks it so, to offer the amendment only to a trade that a day could amend; a stated day is judged as
-- before.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

DO $patch$DECLARE target record;change record;definition text;BEGIN
 FOR target IN SELECT * FROM(VALUES
  ('security.gas_running_amendment_refusal(uuid,uuid,integer,uuid,timestamp with time zone,date)','08ad31a5882d887be8336ec687faf40863e269312b0c8f4286541cf7939064d3',jsonb_build_array(
    jsonb_build_array($b$ IF effective IS NULL OR NOT isfinite(effective) THEN RETURN 'gas_amendment_effective';END IF;$b$,
     $a$ -- No day: every refusal that depends on one is passed over, and the last answer asks for the day.
 IF NOT isfinite(effective) THEN RETURN 'gas_amendment_effective';END IF;$a$),
    jsonb_build_array($b$ IF EXISTS(SELECT 1 FROM trading.gas_bindings(catalog,trade,h.revision) b
  JOIN trading.gas_component_terms m ON(m.catalog_id,m.instrument_id,m.role)=(b.catalog_id,b.instrument_id,'physical')
  JOIN trading.instrument_side_schedules s$b$,
     $a$ IF effective IS NOT NULL AND EXISTS(SELECT 1 FROM trading.gas_bindings(catalog,trade,h.revision) b
  JOIN trading.gas_component_terms m ON(m.catalog_id,m.instrument_id,m.role)=(b.catalog_id,b.instrument_id,'physical')
  JOIN trading.instrument_side_schedules s$a$),
    jsonb_build_array($b$ IF last_day IS NULL OR effective>last_day OR NOT EXISTS($b$,$a$ IF effective IS NOT NULL AND(last_day IS NULL OR effective>last_day OR NOT EXISTS($a$),
    jsonb_build_array($b$AND(b.coverage_to IS NULL OR m.delivery_from<b.coverage_to))
 THEN RETURN 'gas_amendment_effective';END IF;$b$,$a$AND(b.coverage_to IS NULL OR m.delivery_from<b.coverage_to)))
 THEN RETURN 'gas_amendment_effective';END IF;$a$),
    jsonb_build_array($b$ RETURN NULL;$b$,$a$ RETURN CASE WHEN effective IS NULL THEN 'gas_amendment_effective' END;$a$)))
 )v(signature,hash,changes) LOOP
  definition=pg_get_functiondef(to_regprocedure(target.signature));
  IF definition IS NULL OR encode(sha256(convert_to(definition,'UTF8')),'hex')<>target.hash
  THEN RAISE EXCEPTION 'gas_running_eligibility_upgrade: unexpected %',target.signature USING ERRCODE='55000';END IF;
  FOR change IN SELECT c->>0 before_text,c->>1 after_text FROM jsonb_array_elements(target.changes) c LOOP
   IF(length(definition)-length(replace(definition,change.before_text,'')))/length(change.before_text)<>1
   THEN RAISE EXCEPTION 'gas_running_eligibility_upgrade: unexpected text in %',target.signature USING ERRCODE='55000';END IF;
   definition=replace(definition,change.before_text,change.after_text);
  END LOOP;
  EXECUTE definition;
 END LOOP;
END$patch$;
COMMIT;
