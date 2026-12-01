-- D500: a running amendment carries exercise and daily quantity rights. Each binding keeps the exercise groups and swing
-- days its coverage holds and records elections only for them. The amendment refuses an exercise group, or a swing period
-- coupled by a total or a changed-day count, that holds days on both sides of the effective day, and an election that is
-- not withdrawn, with the withdrawal in force at the amendment's instant, for a day or group the new terms would take over.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

-- An election command names the binding it records for, which may be one an amendment kept for earlier days. Every existing
-- command names its revision's own instrument, which is that revision's one binding.
DO $keys$DECLARE t text;name text;BEGIN
 FOREACH t IN ARRAY ARRAY['gas_swing_commands','gas_exercise_commands'] LOOP
  SELECT c.conname INTO STRICT name FROM pg_constraint c WHERE c.conrelid=('trading.'||t)::regclass AND c.contype='f' AND pg_get_constraintdef(c.oid)=
   'FOREIGN KEY (catalog_id, trade_id, trade_revision, instrument_id) REFERENCES trading.gas_trade_revisions(catalog_id, trade_id, revision, instrument_id)';
  EXECUTE format('ALTER TABLE trading.%I DROP CONSTRAINT %I',t,name);
  EXECUTE format('ALTER TABLE trading.%I ADD CONSTRAINT %I FOREIGN KEY(catalog_id,trade_id,trade_revision,instrument_id)
   REFERENCES trading.gas_revision_bindings(catalog_id,trade_id,revision,instrument_id)',t,t||'_binding');
 END LOOP;
EXCEPTION WHEN no_data_found OR too_many_rows THEN RAISE EXCEPTION 'gas_rights_binding_upgrade: unexpected command keys' USING ERRCODE='55000';
END$keys$;

DO $patch$DECLARE target record;change record;definition text;BEGIN
 FOR target IN SELECT * FROM(VALUES
  ('security.gas_running_amendment_refusal(uuid,uuid,integer,uuid,timestamp with time zone,date)','073a68ba4b0a0667e80f86dc82291af8b0901bc363e6484327fedbe4e3b7c3a7',jsonb_build_array(
    jsonb_build_array($b$ IF EXISTS(SELECT 1 FROM trading.gas_bindings(catalog,trade,h.revision) b WHERE
   EXISTS(SELECT 1 FROM trading.gas_exercise_rights x WHERE(x.catalog_id,x.instrument_id)=(b.catalog_id,b.instrument_id)) OR
   EXISTS(SELECT 1 FROM trading.gas_swing_rights x WHERE(x.catalog_id,x.instrument_id)=(b.catalog_id,b.instrument_id)))
  OR EXISTS(SELECT 1 FROM trading.gas_exercise_elections e WHERE(e.catalog_id,e.trade_id)=(catalog,trade))
  OR EXISTS(SELECT 1 FROM trading.gas_swing_elections e WHERE(e.catalog_id,e.trade_id)=(catalog,trade))
 THEN RETURN 'gas_amendment_rights';END IF;
$b$,
     $a$ -- Rights carry across the effective day, each binding keeping the days it governs (D500). One exercise decision, and one
 -- swing total or changed-day count, binds every day of its period, so a period with days on both sides cannot be divided.
 IF EXISTS(SELECT 1 FROM trading.gas_bindings(catalog,trade,h.revision) b
   JOIN trading.gas_exercise_groups g ON(g.catalog_id,g.instrument_id)=(b.catalog_id,b.instrument_id)
   WHERE(b.coverage_from IS NULL OR b.coverage_from<g.period_to) AND(b.coverage_to IS NULL OR g.period_from<b.coverage_to)
    AND g.period_from<effective AND effective<g.period_to)
  OR EXISTS(SELECT 1 FROM trading.gas_bindings(catalog,trade,h.revision) b
   JOIN trading.gas_swing_rights r ON(r.catalog_id,r.instrument_id)=(b.catalog_id,b.instrument_id)
   JOIN trading.gas_swing_days d ON(d.catalog_id,d.instrument_id,d.ordinal)=(r.catalog_id,r.instrument_id,r.ordinal)
   WHERE(r.total_basis IS NOT NULL OR r.change_count IS NOT NULL)
    AND(b.coverage_from IS NULL OR b.coverage_from<=d.day) AND(b.coverage_to IS NULL OR d.day<b.coverage_to)
   GROUP BY b.instrument_id,r.ordinal,CASE WHEN r.limit_period='delivery_month' THEN date_trunc('month',d.day) END
   HAVING min(d.day)<effective AND effective<=max(d.day))
 THEN RETURN 'gas_amendment_rights';END IF;
 -- An election stays with the binding that keeps its day. One on an instrument the trade still holds, for a day or group
 -- the new terms would take over, refuses unless its latest revision is a withdrawal in force at the amendment's instant:
 -- an election or a withdrawal that takes effect later would act on a day the binding no longer governs. The writer reads
 -- every recorded fact; a pinned read its cutoff.
 IF EXISTS(SELECT 1 FROM(SELECT DISTINCT ON(e.instrument_id,e.ordinal,e.day) e.quantity,e.effective_at FROM trading.gas_swing_elections e
    JOIN trading.gas_bindings(catalog,trade,h.revision) b ON b.instrument_id=e.instrument_id
    WHERE(e.catalog_id,e.trade_id)=(catalog,trade) AND e.day>=effective
     AND(security.current_write_context() OR security.trading_visible(catalog,e.publication_order,timestamptz '0001-01-01 UTC'))
    ORDER BY e.instrument_id,e.ordinal,e.day,e.revision DESC)e WHERE e.quantity IS NOT NULL OR e.effective_at>valuation)
  OR EXISTS(SELECT 1 FROM(SELECT DISTINCT ON(e.instrument_id,e.ordinal,e.period_from) e.outcome,e.effective_at FROM trading.gas_exercise_elections e
    JOIN trading.gas_bindings(catalog,trade,h.revision) b ON b.instrument_id=e.instrument_id
    JOIN trading.gas_exercise_groups g ON(g.catalog_id,g.instrument_id,g.ordinal,g.period_from)=(e.catalog_id,e.instrument_id,e.ordinal,e.period_from)
    WHERE(e.catalog_id,e.trade_id)=(catalog,trade) AND g.period_to>effective
     AND(security.current_write_context() OR security.trading_visible(catalog,e.publication_order,timestamptz '0001-01-01 UTC'))
    ORDER BY e.instrument_id,e.ordinal,e.period_from,e.revision DESC)e WHERE e.outcome IS NOT NULL OR e.effective_at>valuation)
 THEN RETURN 'gas_amendment_elected';END IF;
$a$))),
  -- A binding of the head revision records swing elections for the days its coverage holds.
  ('security.record_gas_swing_elections(uuid,jsonb,timestamp with time zone)','b379385fdc1ea453aa7c84977ff3d5554b8a104a29cb3e482de65212a4f15c87',jsonb_build_array(
    jsonb_build_array($b$selected_binding uuid;$b$,$a$selected_binding uuid; governed_from date; governed_to date;$a$),
    jsonb_build_array($b$ SELECT h.instrument_id INTO selected_binding FROM trading.gas_trade_revisions h WHERE(h.catalog_id,h.trade_id)=(catalog,trade)
  AND security.trading_visible(catalog,h.publication_order,h.effective_at) ORDER BY h.revision DESC LIMIT 1;$b$,
     $a$ SELECT coalesce(b.instrument_id,h.instrument_id),b.coverage_from,b.coverage_to INTO selected_binding,governed_from,governed_to
  FROM trading.gas_trade_revisions h LEFT JOIN trading.gas_revision_bindings b ON(b.catalog_id,b.trade_id,b.revision,b.instrument_id)=(h.catalog_id,h.trade_id,h.revision,binding)
  WHERE(h.catalog_id,h.trade_id)=(catalog,trade) AND security.trading_visible(catalog,h.publication_order,h.effective_at) ORDER BY h.revision DESC LIMIT 1;$a$),
    jsonb_build_array($b$WHEN deadline IS NULL THEN 'day'$b$,$a$WHEN deadline IS NULL OR gas_day<governed_from OR gas_day>=governed_to THEN 'day'$a$))),
  -- A binding of the head revision records exercise instructions for the groups its coverage holds.
  ('security.record_gas_exercise_elections(uuid,jsonb,timestamp with time zone)','9f41377cccb125fd41ad31df4be2236b39cf7a30135f40cb186852c14496cf75',jsonb_build_array(
    jsonb_build_array($b$ command trading.gas_exercise_commands;$b$,$a$ command trading.gas_exercise_commands;bound trading.gas_revision_bindings;$a$),
    jsonb_build_array($b$  IF (head.revision,head.instrument_id) IS DISTINCT FROM((body->>'expectedRevision')::integer,binding)$b$,
     $a$  SELECT * INTO bound FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id,b.revision,b.instrument_id)=(catalog,trade,head.revision,binding);
  IF head.revision IS DISTINCT FROM(body->>'expectedRevision')::integer OR bound.instrument_id IS NULL$a$),
    jsonb_build_array($b$(catalog,binding,group_ordinal,group_from,'physical');$b$,
     $a$(catalog,binding,group_ordinal,group_from,'physical')
    AND(bound.coverage_from IS NULL OR bound.coverage_from<=g.period_from) AND(bound.coverage_to IS NULL OR g.period_to<=bound.coverage_to);$a$))),
  -- Any binding of the head revision reads its own instructions, as valuation does.
  ('security.read_gas_exercise_elections(uuid,uuid,uuid)','2fca351dcc3c0d38215e922c4d5d50d076dc26fde4e3c49af63dec7c4b45b675',jsonb_build_array(
    jsonb_build_array($b$head.instrument_id IS DISTINCT FROM instrument$b$,
     $a$NOT EXISTS(SELECT FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id,b.revision,b.instrument_id)=(catalog,trade,head.revision,instrument))$a$))),
  -- The ticket acts on the groups the named binding governs.
  ('security.gas_exercise_action_periods(uuid,uuid,uuid,integer)','db70f83ca28b5feca9a3fea9ce7f73e7ace9a308dcbe8006cd85e8967ce0e33c',jsonb_build_array(
    jsonb_build_array($b$WHERE(g.catalog_id,g.instrument_id,r.settlement)=(catalog,instrument,'physical');$b$,
     $a$WHERE(g.catalog_id,g.instrument_id,r.settlement)=(catalog,instrument,'physical')
  AND EXISTS(SELECT FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id,b.revision,b.instrument_id)=(catalog,trade,expected_revision,instrument)
   AND(b.coverage_from IS NULL OR b.coverage_from<=g.period_from) AND(b.coverage_to IS NULL OR g.period_to<=b.coverage_to));$a$))),
  -- A risk worker reads the rights of every binding of the head revision it values, not only of the head's own instrument.
  ('risk.gas_exercise_binding_visible(uuid,uuid)','d50831bc1020f3d084b4b2acda24c838f38e829a13f57eb7f2ce99e641289f34',jsonb_build_array(
    jsonb_build_array($b$  SELECT FROM trading.gas_trade_revisions r WHERE (r.catalog_id,r.instrument_id)=(catalog,binding)$b$,
     $a$  SELECT FROM trading.gas_revision_bindings b JOIN trading.gas_trade_revisions r ON(r.catalog_id,r.trade_id,r.revision)=(b.catalog_id,b.trade_id,b.revision)
   WHERE (b.catalog_id,b.instrument_id)=(catalog,binding)$a$)))
 )v(signature,hash,changes) LOOP
  definition=pg_get_functiondef(to_regprocedure(target.signature));
  IF definition IS NULL OR encode(sha256(convert_to(definition,'UTF8')),'hex')<>target.hash
  THEN RAISE EXCEPTION 'gas_rights_binding_upgrade: unexpected %',target.signature USING ERRCODE='55000';END IF;
  FOR change IN SELECT c->>0 before_text,c->>1 after_text FROM jsonb_array_elements(target.changes) c LOOP
   IF(length(definition)-length(replace(definition,change.before_text,'')))/length(change.before_text)<>1
   THEN RAISE EXCEPTION 'gas_rights_binding_upgrade: unexpected text in %',target.signature USING ERRCODE='55000';END IF;
   definition=replace(definition,change.before_text,change.after_text);
  END LOOP;
  EXECUTE definition;
 END LOOP;
END$patch$;
COMMIT;
