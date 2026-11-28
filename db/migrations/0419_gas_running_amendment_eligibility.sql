-- The running amendment refusal answers a request without an effective day (D472). A ticket asks it so, to offer the
-- amendment only to a trade some day could amend. It probes the latest day any stated terms could start, the day after
-- the last retained day: every refusal that depends on the day is least restrictive there, except a charge whose period
-- holds it, which an earlier day could avoid. A stated day is judged as before.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

DO $patch$DECLARE target record;change record;definition text;BEGIN
 FOR target IN SELECT * FROM(VALUES
  ('security.gas_running_amendment_refusal(uuid,uuid,integer,uuid,timestamp with time zone,date)','08ad31a5882d887be8336ec687faf40863e269312b0c8f4286541cf7939064d3',jsonb_build_array(
    jsonb_build_array($b$DECLARE h trading.gas_trade_revisions;last_day date;BEGIN$b$,
     $a$DECLARE h trading.gas_trade_revisions;last_day date;asked boolean=effective IS NULL;BEGIN$a$),
    jsonb_build_array($b$ IF effective IS NULL OR NOT isfinite(effective) THEN RETURN 'gas_amendment_effective';END IF;$b$,
     $a$ IF NOT isfinite(effective) THEN RETURN 'gas_amendment_effective';END IF;
 -- Asked without a day: probe the day after the last retained day. A trade with no physical day has none to amend from.
 IF asked THEN
  SELECT max(least(m.delivery_to,coalesce(b.coverage_to,m.delivery_to))) INTO effective FROM trading.gas_bindings(catalog,trade,h.revision) b
   JOIN trading.gas_component_terms m ON(m.catalog_id,m.instrument_id,m.role)=(b.catalog_id,b.instrument_id,'physical')
   WHERE(b.coverage_to IS NULL OR m.delivery_from<b.coverage_to) AND(b.coverage_from IS NULL OR b.coverage_from<m.delivery_to);
  IF effective IS NULL THEN RETURN 'gas_amendment_ended';END IF;
 END IF;$a$),
    jsonb_build_array($b$*interval '24 hours'<=valuation))
 THEN RETURN 'gas_amendment_effective';END IF;$b$,$a$*interval '24 hours'<=valuation))
 THEN RETURN CASE WHEN asked THEN 'gas_amendment_ended' ELSE 'gas_amendment_effective' END;END IF;$a$),
    jsonb_build_array($b$AND(b.coverage_to IS NULL OR m.delivery_from<b.coverage_to))
 THEN RETURN 'gas_amendment_effective';END IF;$b$,$a$AND(b.coverage_to IS NULL OR m.delivery_from<b.coverage_to))
 THEN RETURN CASE WHEN asked THEN 'gas_amendment_ended' ELSE 'gas_amendment_effective' END;END IF;$a$),
    jsonb_build_array($b$WHERE m.role='charge' AND m.delivery_from<effective$b$,$a$WHERE NOT asked AND m.role='charge' AND m.delivery_from<effective$a$),
    -- Some day could amend the trade: the answer asks for it.
    jsonb_build_array($b$ RETURN NULL;$b$,$a$ RETURN CASE WHEN asked THEN 'gas_amendment_effective' END;$a$)))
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
