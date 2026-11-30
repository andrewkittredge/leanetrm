-- D484: a route's allocation choices are the obligation-days whose trades its read can see. Whether a candidate trade is
-- offered is decided once per trade by the gas quantity trade check, as facility quantity choices do; a trade it refuses
-- with gas_quantity_trade (no revision in the read's knowledge, valuation inputs the reader cannot see or not in effect on
-- the read's date) is not a choice and no longer refuses the whole read. A reader without trade or market access is
-- refused as before.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

DO $patch$
DECLARE target record;change record;definition text;BEGIN
 FOR target IN SELECT * FROM(VALUES
  ('security.delivery_route_allocation_choices(uuid,uuid)','cdfe1e100bc3600cfc07803ff286656d3ac330806fe928d6b3affc027e7d0293',jsonb_build_array(
    jsonb_build_array($b$first_claim timestamptz;last_claim timestamptz;BEGIN$b$,$a$first_claim timestamptz;last_claim timestamptz;allowed uuid[]='{}';refused uuid[]='{}';BEGIN$a$),
    jsonb_build_array($b$FOR candidate IN SELECT DISTINCT o.id obligation_id,(date '0001-01-01'+g.operating_days[1]) AS operating_day$b$,
     $a$FOR candidate IN SELECT DISTINCT o.id obligation_id,(date '0001-01-01'+g.operating_days[1]) AS operating_day,o.trade_id$a$),
    jsonb_build_array($b$   BEGIN SELECT * INTO STRICT t FROM security.facility_gas_target(catalog,candidate.obligation_id,candidate.operating_day,(facts->>'asOf')::timestamptz);$b$,
     $a$   -- A trade the read cannot see is no choice; that is decided once, however many of its days the node offers.
   IF candidate.trade_id=ANY(refused) THEN CONTINUE;END IF;
   IF NOT candidate.trade_id=ANY(allowed) THEN
    BEGIN PERFORM security.require_gas_quantity_trade(catalog,candidate.trade_id,false);allowed=allowed||candidate.trade_id;
    EXCEPTION WHEN raise_exception THEN IF SQLERRM='gas_quantity_trade' THEN refused=refused||candidate.trade_id;CONTINUE;ELSE RAISE;END IF;
    END;
   END IF;
   BEGIN SELECT * INTO STRICT t FROM security.facility_gas_target(catalog,candidate.obligation_id,candidate.operating_day,(facts->>'asOf')::timestamptz);$a$)))
 )v(signature,hash,changes) LOOP
  definition=pg_get_functiondef(to_regprocedure(target.signature));
  IF definition IS NULL OR encode(sha256(convert_to(definition,'UTF8')),'hex')<>target.hash
  THEN RAISE EXCEPTION 'delivery_route_choice_visibility_upgrade: unexpected %',target.signature USING ERRCODE='55000';END IF;
  FOR change IN SELECT c->>0 before_text,c->>1 after_text,coalesce((c->>2)::integer,1) occurrences FROM jsonb_array_elements(target.changes) c LOOP
   IF(length(definition)-length(replace(definition,change.before_text,'')))/length(change.before_text)<>change.occurrences
   THEN RAISE EXCEPTION 'delivery_route_choice_visibility_upgrade: unexpected text in %',target.signature USING ERRCODE='55000';END IF;
   definition=replace(definition,change.before_text,change.after_text);
  END LOOP;
  EXECUTE definition;
 END LOOP;
END$patch$;
COMMIT;
