-- D503: the split of a cut swing period read the swing source's first and last days with a bare date cast before the
-- composition validated them. A running amendment whose source day was not a date, such as "2021-02-31" or "soon", failed
-- with a server error, and one PostgreSQL reads but the composition does not, such as "infinity", was refused as a split.
-- The split now reads a source day only as the composition does, an exact year-month-day date; any other day is left to
-- the composition's own refusal, so the amendment is refused as a new trade with the same terms is. The swing budget and
-- restatement checks of a shared period (D508) read the same days before the composition, so an amendment that states a
-- day the composition does not read is left to the composition before either check runs.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

-- A gas side's day as the composition reads it: an exact year-month-day date, else null. The form is ISO, so the reading
-- does not depend on the session's date style.
CREATE FUNCTION trading.gas_source_day(day text) RETURNS date
LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT CASE WHEN day ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$' AND pg_input_is_valid(day,'date') THEN day::date END
$$;
ALTER FUNCTION trading.gas_source_day(text) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION trading.gas_source_day(text) FROM PUBLIC;

DO $patch$DECLARE target record;change record;definition text;BEGIN
 FOR target IN SELECT * FROM(VALUES
  -- A successor's first day that the composition does not read names no first-period statement; the composition refuses it.
  ('trading.gas_swing_split_fields(jsonb,jsonb,jsonb)','b50d7927ee1f9bae0f7787a82c4e7eadea1d40d68a1f329cbe5c4e5225a694d5',jsonb_build_array(
    jsonb_build_array($b$   AND (source->>'deliveryFrom')::date<=(cut->>'successorUntil')::date AND extract(day FROM (source->>'deliveryFrom')::date)<>1 THEN$b$,
     $a$   AND trading.gas_source_day(source->>'deliveryFrom')<=(cut->>'successorUntil')::date
   AND extract(day FROM trading.gas_source_day(source->>'deliveryFrom'))<>1 THEN$a$))),
  -- A source day the composition does not read is its refusal, not the split's.
  ('trading.gas_swing_split_refusal(jsonb,jsonb,jsonb,jsonb)','c13c30e4cd4cab9a41050a815ba3686174d65e9a9775dbbc6af1869088c4a758',jsonb_build_array(
    jsonb_build_array($b$BEGIN
 IF jsonb_typeof(successor)='object' AND (source->>'deliveryTo')::date>(cut->>'termThrough')::date+1$b$,
     $a$BEGIN
 -- A swing source's day that the composition does not read is the composition's own refusal, as for a new trade.
 IF source->>'deliveryFrom' IS NOT NULL AND trading.gas_source_day(source->>'deliveryFrom') IS NULL
  OR source->>'deliveryTo' IS NOT NULL AND trading.gas_source_day(source->>'deliveryTo') IS NULL THEN RETURN NULL;END IF;
 IF jsonb_typeof(successor)='object' AND trading.gas_source_day(source->>'deliveryTo')>(cut->>'termThrough')::date+1$a$))),
  -- Any physical side's day the composition does not read is its refusal, before the budget choice or the restatement of a
  -- shared period reads it.
  ('trading.gas_swing_amendment_refusal(uuid,uuid,date,jsonb,jsonb)','460fcf0bd869774007df5087c8b832701da7fa50c1926404c1a0991aacde865b',jsonb_build_array(
    jsonb_build_array($b$ SELECT coalesce(trading.gas_swing_budget_refusal(cut,body->'keptSwingPeriod',body->'swingRights'->0,$b$,
     $a$ SELECT CASE WHEN EXISTS(SELECT FROM jsonb_array_elements(body->'physicalSides') p
   WHERE p->>'deliveryFrom' IS NOT NULL AND trading.gas_source_day(p->>'deliveryFrom') IS NULL
    OR p->>'deliveryTo' IS NOT NULL AND trading.gas_source_day(p->>'deliveryTo') IS NULL) THEN NULL
 ELSE coalesce(trading.gas_swing_budget_refusal(cut,body->'keptSwingPeriod',body->'swingRights'->0,$a$),
    jsonb_build_array($b$trading.gas_swing_restatement_refusal(catalog,trade,effective,cut,body) END)$b$,
     $a$trading.gas_swing_restatement_refusal(catalog,trade,effective,cut,body) END) END$a$)))
 )v(signature,hash,changes) LOOP
  definition=pg_get_functiondef(to_regprocedure(target.signature));
  IF definition IS NULL OR encode(sha256(convert_to(definition,'UTF8')),'hex')<>target.hash
  THEN RAISE EXCEPTION 'gas_swing_source_day_upgrade: unexpected %',target.signature USING ERRCODE='55000';END IF;
  FOR change IN SELECT c->>0 before_text,c->>1 after_text FROM jsonb_array_elements(target.changes) c LOOP
   IF(length(definition)-length(replace(definition,change.before_text,'')))/length(change.before_text)<>1
   THEN RAISE EXCEPTION 'gas_swing_source_day_upgrade: unexpected text in %',target.signature USING ERRCODE='55000';END IF;
   definition=replace(definition,change.before_text,change.after_text);
  END LOOP;
  EXECUTE definition;
 END LOOP;
END$patch$;
COMMIT;
