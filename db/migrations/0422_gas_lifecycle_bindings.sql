-- Lifecycle billing reads the binding that governs each gas day (D475): the billing worklist and discovery read every
-- binding of an amended trade, a scheduled job follows the trade while its binding governs its day under terms in force
-- at its evaluation, and a dispatched action targets that binding. Facility and delivery targets are unchanged.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

-- An assessment names a binding of the revision it was made under; every existing one names that revision's own instrument.
DO $$BEGIN
 IF NOT EXISTS(SELECT 1 FROM pg_constraint WHERE conrelid='automation.gas_billing_assessments'::regclass
  AND conname='gas_billing_assessments_catalog_id_trade_id_trade_revision_fkey'
  AND pg_get_constraintdef(oid)='FOREIGN KEY (catalog_id, trade_id, trade_revision, instrument_id) REFERENCES trading.gas_trade_revisions(catalog_id, trade_id, revision, instrument_id)')
 THEN RAISE EXCEPTION 'gas_lifecycle_binding_upgrade: unexpected assessment reference' USING ERRCODE='55000';END IF;
END$$;
ALTER TABLE automation.gas_billing_assessments DROP CONSTRAINT gas_billing_assessments_catalog_id_trade_id_trade_revision_fkey,
 ADD CONSTRAINT gas_billing_assessments_binding FOREIGN KEY(catalog_id,trade_id,trade_revision,instrument_id)
  REFERENCES trading.gas_revision_bindings(catalog_id,trade_id,revision,instrument_id);

-- A dispatched child names the trade revision its day was assessed under. A later revision's assessment is another
-- occurrence: a child refused because the trade was revised does not hold back the one that bills under the new terms.
DO $$BEGIN
 IF NOT EXISTS(SELECT 1 FROM pg_constraint WHERE conrelid='automation.gas_billing_children'::regclass
  AND conname='gas_billing_children_profile_id_trade_id_cash_slot_day_manu_key'
  AND pg_get_constraintdef(oid)='UNIQUE NULLS NOT DISTINCT (profile_id, trade_id, cash_slot, day, manual_revision_id, facility_target_id, scheduled_revision_id)')
  OR EXISTS(SELECT 1 FROM automation.gas_billing_children child LEFT JOIN automation.jobs j ON j.id=child.job_id
   LEFT JOIN automation.lifecycle_profiles p ON p.id=j.lifecycle_profile_id WHERE p.gas_revision IS NULL)
 THEN RAISE EXCEPTION 'gas_lifecycle_binding_upgrade: unexpected child identity' USING ERRCODE='55000';END IF;
END$$;
ALTER TABLE automation.gas_billing_children ADD COLUMN trade_revision integer;
ALTER TABLE automation.gas_billing_children DISABLE TRIGGER immutable_record;
UPDATE automation.gas_billing_children child SET trade_revision=p.gas_revision
 FROM automation.jobs j JOIN automation.lifecycle_profiles p ON p.id=j.lifecycle_profile_id WHERE j.id=child.job_id;
ALTER TABLE automation.gas_billing_children ENABLE TRIGGER immutable_record;
ALTER TABLE automation.gas_billing_children ALTER COLUMN trade_revision SET NOT NULL,
 DROP CONSTRAINT gas_billing_children_profile_id_trade_id_cash_slot_day_manu_key,
 ADD CONSTRAINT gas_billing_children_occurrence UNIQUE NULLS NOT DISTINCT(profile_id,trade_id,trade_revision,cash_slot,day,manual_revision_id,facility_target_id,scheduled_revision_id);

DO $patch$DECLARE target record;change record;definition text;BEGIN
 FOR target IN SELECT * FROM(VALUES
  ('security.read_gas_billing_days(uuid,uuid,uuid,integer,uuid,timestamp with time zone,date,date,date,integer)','f4133a358eeaa0b655aeeb0e077debed3adca2de8a996da5e729c421de0a5789',jsonb_build_array(
    jsonb_build_array($b$DECLARE m trading.gas_component_terms;until_at timestamptz;BEGIN$b$,$a$DECLARE m trading.gas_component_terms;until_at timestamptz;bound trading.gas_revision_bindings;BEGIN$a$,1),
    jsonb_build_array($b$ IF instrument IS DISTINCT FROM(SELECT r.instrument_id FROM trading.gas_trade_revisions r WHERE(r.catalog_id,r.trade_id)=(catalog,trade)
  AND security.ppa_visible_at(r.catalog_id,r.publication_order,r.effective_at,context,as_of) ORDER BY r.revision DESC LIMIT 1) THEN RAISE EXCEPTION 'gas_billing_conflict';END IF;$b$,$a$ -- The instrument is a binding of the visible head; only the gas days it governs are its to bill.
 SELECT b.* INTO bound FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id,b.instrument_id)=(catalog,trade,instrument)
  AND b.revision=(SELECT r.revision FROM trading.gas_trade_revisions r WHERE(r.catalog_id,r.trade_id)=(catalog,trade)
   AND security.ppa_visible_at(r.catalog_id,r.publication_order,r.effective_at,context,as_of) ORDER BY r.revision DESC LIMIT 1);
 IF bound.instrument_id IS NULL THEN RAISE EXCEPTION 'gas_billing_conflict';END IF;$a$,1),
    jsonb_build_array($b$   AND g.operating_days[1]+date '0001-01-01'<least(to_day,m.delivery_to)
$b$,$a$   AND g.operating_days[1]+date '0001-01-01'<least(to_day,m.delivery_to)
   AND(bound.coverage_from IS NULL OR g.operating_days[1]+date '0001-01-01'>=bound.coverage_from)
   AND(bound.coverage_to IS NULL OR g.operating_days[1]+date '0001-01-01'<bound.coverage_to)
$a$,1))),
  ('security.read_gas_billing_page(uuid,uuid[],uuid,timestamp with time zone,date,date,jsonb,integer)','77b08553d58e5429635aad6c59ea9cd62b2b2af14961704fb4c1b02bce7f5d51',jsonb_build_array(
    jsonb_build_array($b$ FOR r IN SELECT h.trade_id,h.instrument_id,h.revision,h.book_id,m.slot FROM
  (SELECT DISTINCT ON(trade_id) * FROM trading.gas_trade_revisions t WHERE t.catalog_id=catalog
   AND security.ppa_visible_at(t.catalog_id,t.publication_order,t.effective_at,context,as_of) ORDER BY trade_id,revision DESC)h
  JOIN trading.gas_component_terms m ON(m.catalog_id,m.instrument_id)=(h.catalog_id,h.instrument_id)
  WHERE h.book_id=ANY(books) AND m.role IN('consideration','fee','indexed_consideration')
   AND(SELECT count(*) FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,h.trade_id,h.revision))=1
   AND m.delivery_to>from_day AND m.delivery_from<to_day
   AND(after_trade IS NULL OR(h.trade_id,m.slot)>(after_trade,after_slot)
    OR(after_day<to_day-1 AND(h.trade_id,m.slot)=(after_trade,after_slot)))
  ORDER BY h.trade_id,m.slot LIMIT maximum+1 LOOP$b$,$a$ -- Each binding of the head is a member for each payment slot, over the gas days it governs. Coverages never share a day,
 -- so (trade, slot, day) stays unique across bindings and the cursor keeps its form.
 FOR r IN SELECT h.trade_id,b.instrument_id,h.revision,h.book_id,m.slot,least(to_day,m.delivery_to,coalesce(b.coverage_to,m.delivery_to)) last_day FROM
  (SELECT DISTINCT ON(trade_id) * FROM trading.gas_trade_revisions t WHERE t.catalog_id=catalog
   AND security.ppa_visible_at(t.catalog_id,t.publication_order,t.effective_at,context,as_of) ORDER BY trade_id,revision DESC)h
  JOIN trading.gas_revision_bindings b ON(b.catalog_id,b.trade_id,b.revision)=(h.catalog_id,h.trade_id,h.revision)
  JOIN trading.gas_component_terms m ON(m.catalog_id,m.instrument_id)=(b.catalog_id,b.instrument_id)
  WHERE h.book_id=ANY(books) AND m.role IN('consideration','fee','indexed_consideration')
   AND greatest(from_day,m.delivery_from,coalesce(b.coverage_from,m.delivery_from))<least(to_day,m.delivery_to,coalesce(b.coverage_to,m.delivery_to))
   AND(after_trade IS NULL OR(h.trade_id,m.slot)>(after_trade,after_slot)
    OR((h.trade_id,m.slot)=(after_trade,after_slot) AND least(to_day,m.delivery_to,coalesce(b.coverage_to,m.delivery_to))-1>after_day))
  ORDER BY h.trade_id,m.slot,b.coverage_from NULLS FIRST LIMIT maximum+1 LOOP$a$,1),
    jsonb_build_array($b$items=items||jsonb_build_array(to_jsonb(r)||to_jsonb(d));$b$,$a$items=items||jsonb_build_array((to_jsonb(r)-'last_day')||to_jsonb(d));$a$,1),
    jsonb_build_array($b$next_cursor=jsonb_build_object('tradeId',r.trade_id,'cashSlot',r.slot,'day',to_day-1);$b$,$a$next_cursor=jsonb_build_object('tradeId',r.trade_id,'cashSlot',r.slot,'day',r.last_day-1);$a$,1),
    jsonb_build_array($b$'refusedTrades',(SELECT coalesce(jsonb_agg(jsonb_build_object('tradeId',h.trade_id,'bookId',h.book_id,'reason','gas_billing_revision') ORDER BY h.trade_id),'[]'::jsonb)
   FROM(SELECT DISTINCT ON(trade_id) * FROM trading.gas_trade_revisions t WHERE t.catalog_id=catalog
    AND security.ppa_visible_at(t.catalog_id,t.publication_order,t.effective_at,context,as_of) ORDER BY trade_id,revision DESC)h
   WHERE h.book_id=ANY(books) AND(SELECT count(*) FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,h.trade_id,h.revision))<>1
    AND EXISTS(SELECT 1 FROM trading.gas_revision_bindings b JOIN trading.gas_component_terms m ON(m.catalog_id,m.instrument_id)=(b.catalog_id,b.instrument_id)
     WHERE(b.catalog_id,b.trade_id,b.revision)=(h.catalog_id,h.trade_id,h.revision) AND m.role IN('consideration','fee','indexed_consideration')
      AND m.delivery_to>from_day AND m.delivery_from<to_day)));$b$,$a$'refusedTrades','[]'::jsonb);$a$,1))),
  ('lifecycle.execute_gas_billing(uuid,jsonb,timestamp with time zone,jsonb)','32fe2dc08ca8dc30d29e8fbfd0e92502e9e0cfe686cf926b6adae746e5cdc5ab',jsonb_build_array(
    jsonb_build_array($b$ IF head.instrument_id IS DISTINCT FROM(body#>>'{target,bindingId}')::uuid THEN RAISE EXCEPTION 'gas_billing_conflict';END IF;$b$,$a$ IF(body#>>'{target,bindingId}')::uuid IS DISTINCT FROM(SELECT b.instrument_id FROM trading.gas_bindings(catalog,head.trade_id,head.revision,(body#>>'{selection,billing,day}')::date) b)
 THEN RAISE EXCEPTION 'gas_billing_conflict';END IF;$a$,1))),
  ('automation.require_lifecycle_gas_source(automation.lifecycle_profiles,automation.lifecycle_gas_sources)','eec893a85192a6e9bc6fe6ec879c5f2e58bd6766f25020b2a40b01bae163ba24',jsonb_build_array(
    jsonb_build_array($b$  OR p.gas_revision IS DISTINCT FROM(SELECT max(revision) FROM trading.gas_trade_revisions r WHERE(r.catalog_id,r.trade_id)=(p.catalog_id,p.trade_id))
  OR NOT EXISTS(SELECT 1 FROM trading.gas_trade_revisions r WHERE(r.catalog_id,r.trade_id,r.revision,r.instrument_id)=(p.catalog_id,p.trade_id,p.gas_revision,p.binding_id) AND r.effective_at<=g.evaluation_at)
  OR p.occurrence_id IS DISTINCT FROM(substr(encode(sha256(convert_to('gas_daily_billing_v1/'||p.catalog_id::text||'/'||p.trade_id::text||'/'||g.cash_slot::text||'/'||to_char(g.day,'YYYY-MM-DD'),'UTF8')),'hex'),1,32)::uuid)
 THEN RAISE EXCEPTION 'lifecycle_schedule_settings';END IF;$b$,$a$  OR NOT EXISTS(SELECT 1 FROM trading.gas_revision_bindings b JOIN trading.gas_trade_revisions r USING(catalog_id,trade_id,revision)
   WHERE(b.catalog_id,b.trade_id,b.revision,b.instrument_id)=(p.catalog_id,p.trade_id,p.gas_revision,p.binding_id) AND r.effective_at<=g.evaluation_at)
  OR p.occurrence_id IS NULL OR p.occurrence_id NOT IN(substr(encode(sha256(convert_to('gas_daily_billing_v1/'||p.catalog_id::text||'/'||p.trade_id::text||'/'||g.cash_slot::text||'/'||to_char(g.day,'YYYY-MM-DD'),'UTF8')),'hex'),1,32)::uuid,substr(encode(sha256(convert_to('gas_daily_billing_v2/'||p.catalog_id::text||'/'||p.trade_id::text||'/'||p.binding_id::text||'/'||g.cash_slot::text||'/'||to_char(g.day,'YYYY-MM-DD'),'UTF8')),'hex'),1,32)::uuid)
 THEN RAISE EXCEPTION 'lifecycle_schedule_settings';END IF;
 -- Billing is under the trade's latest terms. A job evaluated before they were in force cannot bill under them, and
 -- does not bill under the ones they replaced: it is refused by name and the next scan assesses the day again.
 IF(SELECT latest.effective_at FROM trading.gas_trade_revisions latest WHERE(latest.catalog_id,latest.trade_id)=(p.catalog_id,p.trade_id)
   ORDER BY latest.revision DESC LIMIT 1)>g.evaluation_at
 THEN RAISE EXCEPTION 'gas_billing_revised';END IF;
 -- A job made under an earlier revision keeps running while its binding governs its day in the latest one; a day an
 -- amendment moved to other terms is never billed under these.
 IF p.binding_id IS DISTINCT FROM(SELECT b.instrument_id FROM trading.gas_bindings(p.catalog_id,p.trade_id,(SELECT max(latest.revision) FROM trading.gas_trade_revisions latest WHERE(latest.catalog_id,latest.trade_id)=(p.catalog_id,p.trade_id)),g.day) b)
 THEN RAISE EXCEPTION 'gas_billing_binding_moved';END IF;$a$,1),
    jsonb_build_array($b$security.resolve_facility_gas_targets($b$,$a$security.resolve_gas_billing_targets($a$,1))),
  ('automation.require_lifecycle_action_scope(uuid,text,jsonb,boolean)','7fcae6d651dc0479154c191f4dda6bd384679959cd11f565649a8eec42a104f0',jsonb_build_array(
    jsonb_build_array($b$jsonb_build_object('tradeId',p.trade_id,'expectedRevision',p.gas_revision,'cashSlot',gas.cash_slot,$b$,$a$jsonb_build_object('tradeId',p.trade_id,'expectedRevision',(SELECT head.revision FROM trading.gas_trade_revisions head WHERE(head.catalog_id,head.trade_id)=(p.catalog_id,p.trade_id)
    AND security.ppa_visible_at(head.catalog_id,head.publication_order,head.effective_at,source.id,at) ORDER BY head.revision DESC LIMIT 1),'cashSlot',gas.cash_slot,$a$,1))),
  ('automation.publish_gas_billing_page(jsonb)','2553590a6308218a273e473011d69938ded48387d3b4e45a57f48df30e111c2f',jsonb_build_array(
    jsonb_build_array($b$substr(encode(sha256(convert_to('gas_daily_billing_v1/'||p.catalog_id::text||'/'||(candidate->>'trade_id')||'/'||(candidate->>'slot')||'/'||(candidate->>'native_day'),'UTF8')),$b$,$a$substr(encode(sha256(convert_to('gas_daily_billing_v2/'||p.catalog_id::text||'/'||(candidate->>'trade_id')||'/'||(candidate->>'instrument_id')||'/'||(candidate->>'slot')||'/'||(candidate->>'native_day'),'UTF8')),$a$,1),
    jsonb_build_array($b$WHERE(old.profile_id,old.trade_id,old.cash_slot,old.day)=(p.id,a.trade_id,a.cash_slot,a.day)$b$,
     $a$WHERE(old.profile_id,old.trade_id,old.trade_revision,old.cash_slot,old.day)=(p.id,a.trade_id,a.trade_revision,a.cash_slot,a.day)$a$,1),
    jsonb_build_array($b$'gas_billing_interval','gas_billing_source','gas_billing_already_determined') THEN RAISE;END IF;$b$,
     $a$'gas_billing_interval','gas_billing_source','gas_billing_already_determined','gas_billing_binding_moved') THEN RAISE;END IF;$a$,1))),
  ('automation.require_gas_billing_assessment(automation.gas_billing_enrollments,automation.gas_billing_assessments,security.operation_read_coordinates,timestamp with time zone)','ab1706feb1983da782bd287f3f4cf8073abb95336856d9c6add6dba0ab828b2e',jsonb_build_array(
    jsonb_build_array($b$ heads integer;any_final boolean;places integer;$b$,$a$ heads integer;any_final boolean;places integer;held numeric;$a$,1),
    jsonb_build_array($b$ SELECT * INTO STRICT h FROM trading.gas_trade_revisions WHERE(catalog_id,trade_id,revision,instrument_id)=(a.catalog_id,a.trade_id,a.trade_revision,a.instrument_id);$b$,$a$ SELECT r.* INTO STRICT h FROM trading.gas_trade_revisions r JOIN trading.gas_revision_bindings b USING(catalog_id,trade_id,revision)
  WHERE(b.catalog_id,b.trade_id,b.revision,b.instrument_id)=(a.catalog_id,a.trade_id,a.trade_revision,a.instrument_id);
 held=trading.gas_binding_quantity(a.catalog_id,a.trade_id,a.trade_revision,a.instrument_id);$a$,1),
    jsonb_build_array($b$h.quantity$b$,$a$held$a$,4),
    jsonb_build_array($b$    WHERE(d.catalog_id,d.trade_id,d.cash_slot,d.day)=(a.catalog_id,a.trade_id,a.cash_slot,a.day)
$b$,$a$    WHERE(d.catalog_id,d.trade_id,d.instrument_id,d.cash_slot,d.day)=(a.catalog_id,a.trade_id,a.instrument_id,a.cash_slot,a.day)
$a$,1))),
  ('security.resolve_facility_gas_targets(uuid,uuid[],date[],timestamp with time zone)','56f8af0d55695134008de673b3fce63ff3e2241293e8c3f9c8a4d6e776782a09',jsonb_build_array(
    jsonb_build_array($b$FUNCTION security.resolve_facility_gas_targets($b$,$a$FUNCTION security.resolve_gas_billing_targets($a$,1),
    jsonb_build_array($b$  SELECT d.id,d.day,d.slot,h.trade_id,h.revision,h.instrument_id,h.legal_entity_id,h.legal_entity_revision,h.quantity
  FROM requested d FULL JOIN heads h ON(h.trade_id,h.instrument_id)=(d.trade_id,d.instrument_id)),$b$,$a$  SELECT d.id,d.day,d.slot,h.trade_id,h.revision,h.instrument_id,h.legal_entity_id,h.legal_entity_revision,h.quantity,h.coverage_from,h.coverage_to
  FROM requested d FULL JOIN(SELECT h.trade_id,h.revision,b.instrument_id,h.legal_entity_id,h.legal_entity_revision,
    trading.gas_binding_quantity(catalog,h.trade_id,h.revision,b.instrument_id) quantity,b.coverage_from,b.coverage_to
   FROM heads h JOIN trading.gas_revision_bindings b ON(b.catalog_id,b.trade_id,b.revision)=(h.catalog_id,h.trade_id,h.revision))h
  ON(h.trade_id,h.instrument_id)=(d.trade_id,d.instrument_id)),$a$,1),
    jsonb_build_array($b$  WHERE d.id IS NOT NULL AND m.role='physical'),$b$,$a$  WHERE d.id IS NOT NULL AND m.role='physical'
   AND(d.coverage_from IS NULL OR d.day>=d.coverage_from) AND(d.coverage_to IS NULL OR d.day<d.coverage_to)),$a$,1))),
  ('lifecycle.require_gas_billing_original(uuid,jsonb,uuid)','80eefb332f298a6bb88321118fa9786902fa44405c5e535d5c3580c5a141339d',jsonb_build_array(
    jsonb_build_array($b$security.resolve_facility_gas_targets($b$,$a$security.resolve_gas_billing_targets($a$,1))),
  ('automation.create_lifecycle_job_scoped(uuid,jsonb,uuid)','8c405c3c6ed2cdae11b6624b586de99f61f8bc29c2092c6a77df0c6452ac286e',jsonb_build_array(
    jsonb_build_array($b$  SELECT m.definition_revision_id INTO p.definition_revision_id FROM trading.gas_component_terms m WHERE(m.catalog_id,m.instrument_id,m.slot)=(catalog,p.binding_id,gas.cash_slot);
$b$,$a$  SELECT m.definition_revision_id INTO p.definition_revision_id FROM trading.gas_component_terms m WHERE(m.catalog_id,m.instrument_id,m.slot)=(catalog,p.binding_id,gas.cash_slot);
  -- A new job names the latest revision and the occurrence of the binding it bills. A job saved under an earlier
  -- revision or the unbound identity keeps it; no new one is made that way.
  IF p.gas_revision IS DISTINCT FROM(SELECT max(latest.revision) FROM trading.gas_trade_revisions latest WHERE(latest.catalog_id,latest.trade_id)=(catalog,p.trade_id))
   OR p.occurrence_id IS DISTINCT FROM substr(encode(sha256(convert_to('gas_daily_billing_v2/'||catalog::text||'/'||p.trade_id::text||'/'||p.binding_id::text||'/'||gas.cash_slot::text||'/'||to_char(gas.day,'YYYY-MM-DD'),'UTF8')),'hex'),1,32)::uuid
  THEN RAISE EXCEPTION 'lifecycle_schedule_settings';END IF;
$a$,1),
    jsonb_build_array($b$assessment.manual_revision_id,assessment.facility_target_id,assessment.scheduled_revision_id);$b$,
     $a$assessment.manual_revision_id,assessment.facility_target_id,assessment.scheduled_revision_id,assessment.trade_revision);$a$,1)))
 )v(signature,hash,changes) LOOP
  definition=pg_get_functiondef(to_regprocedure(target.signature));
  IF definition IS NULL OR encode(sha256(convert_to(definition,'UTF8')),'hex')<>target.hash
  THEN RAISE EXCEPTION 'gas_lifecycle_binding_upgrade: unexpected %',target.signature USING ERRCODE='55000';END IF;
  FOR change IN SELECT c->>0 before_text,c->>1 after_text,(c->>2)::integer occurrences FROM jsonb_array_elements(target.changes) c LOOP
   IF(length(definition)-length(replace(definition,change.before_text,'')))/length(change.before_text)<>change.occurrences
   THEN RAISE EXCEPTION 'gas_lifecycle_binding_upgrade: unexpected text in %',target.signature USING ERRCODE='55000';END IF;
   definition=replace(definition,change.before_text,change.after_text);
  END LOOP;
  EXECUTE definition;
 END LOOP;
END$patch$;
-- Billing's resolver is owned and granted as the facility resolver it is derived from.
ALTER FUNCTION security.resolve_gas_billing_targets(uuid,uuid[],date[],timestamptz) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.resolve_gas_billing_targets(uuid,uuid[],date[],timestamptz) FROM PUBLIC;
COMMIT;
