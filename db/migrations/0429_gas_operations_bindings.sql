-- Gas delivery operations on an amended trade, one binding at a time (D480). An operation's binding is the binding of
-- its obligation: the service's obligation, or the origin obligation of the accounts it names. A day that binding does
-- not govern refuses by name. Facility reads count lines on every binding of a revision. A trade with one binding
-- behaves exactly as before.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

-- A facility or route allocation names the trade revision it was made under and the binding's instrument. Every
-- existing row names a revision's own instrument, which is that revision's one binding.
DO $$BEGIN
 IF(SELECT count(*) FROM pg_constraint WHERE contype='f' AND(conrelid,conname) IN(
   ('trading.facility_gas_allocations'::regclass,'facility_gas_allocations_catalog_id_trade_id_trade_revisio_fkey'),
   ('trading.delivery_route_allocations'::regclass,'delivery_route_allocations_catalog_id_trade_id_trade_revis_fkey'))
  AND pg_get_constraintdef(oid)='FOREIGN KEY (catalog_id, trade_id, trade_revision, instrument_id) REFERENCES trading.gas_trade_revisions(catalog_id, trade_id, revision, instrument_id)')<>2
 THEN RAISE EXCEPTION 'gas_operations_binding_upgrade: unexpected allocation references' USING ERRCODE='55000';END IF;
END$$;
ALTER TABLE trading.facility_gas_allocations DROP CONSTRAINT facility_gas_allocations_catalog_id_trade_id_trade_revisio_fkey,
 ADD CONSTRAINT facility_gas_allocations_binding FOREIGN KEY(catalog_id,trade_id,trade_revision,instrument_id)
  REFERENCES trading.gas_revision_bindings(catalog_id,trade_id,revision,instrument_id);
ALTER TABLE trading.delivery_route_allocations DROP CONSTRAINT delivery_route_allocations_catalog_id_trade_id_trade_revis_fkey,
 ADD CONSTRAINT delivery_route_allocations_binding FOREIGN KEY(catalog_id,trade_id,trade_revision,instrument_id)
  REFERENCES trading.gas_revision_bindings(catalog_id,trade_id,revision,instrument_id);

DO $patch$DECLARE target record;change record;definition text;BEGIN
 FOR target IN SELECT * FROM(VALUES
  -- A target is the obligation's binding of the head: the binding whose coverage holds the day, with the quantity of the
  -- revision that booked its instrument. The head's own instrument, unbounded, is the one binding of an unamended trade.
  ('security.resolve_facility_gas_targets(uuid,uuid[],date[],timestamp with time zone)','56f8af0d55695134008de673b3fce63ff3e2241293e8c3f9c8a4d6e776782a09',jsonb_build_array(
    jsonb_build_array($b$  SELECT d.id,d.day,d.slot,h.trade_id,h.revision,h.instrument_id,h.legal_entity_id,h.legal_entity_revision,h.quantity
  FROM requested d FULL JOIN heads h ON(h.trade_id,h.instrument_id)=(d.trade_id,d.instrument_id)),$b$,
     $a$  SELECT d.id,d.day,d.slot,h.trade_id,h.revision,h.instrument_id,h.legal_entity_id,h.legal_entity_revision,h.quantity,h.coverage_from,h.coverage_to
  FROM requested d FULL JOIN(SELECT h.trade_id,h.revision,b.instrument_id,h.legal_entity_id,h.legal_entity_revision,
    trading.gas_binding_quantity(catalog,h.trade_id,h.revision,b.instrument_id) quantity,b.coverage_from,b.coverage_to
   FROM heads h JOIN trading.gas_revision_bindings b ON(b.catalog_id,b.trade_id,b.revision)=(h.catalog_id,h.trade_id,h.revision))h
  ON(h.trade_id,h.instrument_id)=(d.trade_id,d.instrument_id)),$a$),
    jsonb_build_array($b$  WHERE d.id IS NOT NULL AND m.role='physical'),$b$,
     $a$  WHERE d.id IS NOT NULL AND m.role='physical' AND(d.coverage_from IS NULL OR d.day>=d.coverage_from) AND(d.coverage_to IS NULL OR d.day<d.coverage_to)),$a$))),
  -- A day the obligation's binding does not govern is another binding's, and is refused as such.
  ('security.gas_service_source(uuid,uuid,date,timestamp with time zone)','4cf619405ea35da844cd6b862cf819d1c648c34984dd4946934289a8455576f4',jsonb_build_array(
    jsonb_build_array($b$ IF result IS NULL THEN RAISE EXCEPTION 'gas_operations_scope';END IF;$b$,
     $a$ IF result IS NULL THEN
  -- Authority over the obligation's trade is proved before its coverage is disclosed; the head is the resolver's.
  PERFORM security.require_gas_quantity_trade(catalog,o.trade_id,false) FROM trading.gas_delivery_obligations o WHERE(o.catalog_id,o.id)=(catalog,obligation);
  IF EXISTS(SELECT 1 FROM trading.gas_delivery_obligations o
   JOIN LATERAL(SELECT r.revision,r.effective_at,r.publication_order FROM trading.gas_trade_revisions r WHERE(r.catalog_id,r.trade_id)=(o.catalog_id,o.trade_id)
    AND(security.current_write_context() OR security.trading_visible(r.catalog_id,r.publication_order,r.effective_at)) ORDER BY r.revision DESC LIMIT 1)h ON true
   JOIN trading.gas_revision_bindings b ON(b.catalog_id,b.trade_id,b.revision,b.instrument_id)=(o.catalog_id,o.trade_id,h.revision,o.instrument_id)
   WHERE(o.catalog_id,o.id)=(catalog,obligation) AND h.effective_at<=as_of
    AND EXISTS(SELECT 1 FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(o.catalog_id,h.publication_order))
    AND NOT((b.coverage_from IS NULL OR flow_day>=b.coverage_from) AND(b.coverage_to IS NULL OR flow_day<b.coverage_to)))
  THEN RAISE EXCEPTION 'gas_operations_binding';END IF;
 END IF;
 IF result IS NULL THEN RAISE EXCEPTION 'gas_operations_scope';END IF;$a$))),
  -- A previewed operation may name its binding.
  ('security.validate_gas_operations(jsonb)','1536813735e14e87da3053700dd18e6b3ed876fa5fcb44e3bf9c81de55eb9597',jsonb_build_array(
    jsonb_build_array($b$ PERFORM security.gas_operations_keys(p,ARRAY['context','tradeId','expectedRevision','day','kind','details']);$b$,
     $a$ IF jsonb_typeof(p) IS DISTINCT FROM 'object' THEN RAISE EXCEPTION 'gas_operations_input';END IF;
 PERFORM security.gas_operations_keys(p-'bindingId',ARRAY['context','tradeId','expectedRevision','day','kind','details']);
 IF p?'bindingId' AND(jsonb_typeof(p->'bindingId') IS DISTINCT FROM 'string' OR
  p->>'bindingId'!~'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$') THEN RAISE EXCEPTION 'gas_operations_input';END IF;$a$))),
  -- A retried fact names its own binding or none; one that names another is refused, never answered with the first outcome.
  ('security.replay_gas_operations(uuid,jsonb,timestamp with time zone)','79e63a0cf8208000bac7742289ef7f055d7b1844169001488f7334fa7da99136',jsonb_build_array(
    jsonb_build_array($b$ IF NOT FOUND THEN RETURN NULL;END IF;$b$,
     $a$ IF NOT FOUND THEN RETURN NULL;END IF;
 IF p?'bindingId' AND NOT EXISTS(SELECT 1 FROM trading.gas_bindings(catalog,(p->>'tradeId')::uuid,(SELECT r.revision FROM trading.gas_trade_revisions r
   WHERE(r.catalog_id,r.trade_id)=(catalog,(p->>'tradeId')::uuid) ORDER BY r.revision DESC LIMIT 1),(p->>'day')::date)gb WHERE gb.instrument_id=(p->>'bindingId')::uuid)
 THEN RAISE EXCEPTION 'gas_operations_binding';END IF;$a$))),
  -- A target's labels are its trade revision's; a binding's instrument need not be the one that revision booked.
  ('security.facility_quantity_choices(uuid,uuid,timestamp with time zone)','bcb9d33541362eafa03da438afd92aac054fb513a372b0a30504a3999ea9ca14',jsonb_build_array(
    jsonb_build_array($b$JOIN trading.gas_trade_revisions r ON(r.catalog_id,r.trade_id,r.revision,r.instrument_id)=(catalog,t.trade_id,t.trade_revision,t.instrument_id)$b$,
     $a$JOIN trading.gas_trade_revisions r ON(r.catalog_id,r.trade_id,r.revision)=(catalog,t.trade_id,t.trade_revision)$a$))),
  -- An allocation line on any binding of its revision counts in the ledger.
  ('security.read_facility_quantity_plan_ledger(uuid,uuid)','1f337c1e16e7cf0f32ac761cca5cc54eec87ac0459772c8806d01da972946fca',jsonb_build_array(
    jsonb_build_array($b$JOIN trading.gas_trade_revisions r ON(r.catalog_id,r.trade_id,r.revision,r.instrument_id)=(a.catalog_id,a.trade_id,a.trade_revision,a.instrument_id)$b$,
     $a$JOIN trading.gas_trade_revisions r ON(r.catalog_id,r.trade_id,r.revision)=(a.catalog_id,a.trade_id,a.trade_revision)$a$))),
  -- A trade's facility allocations are those of every binding of its head, each on the days it governs.
  ('security.read_trade_facility_plans(uuid,uuid)','e711f22e8344d3b7aa637662aaf773b112dbf480c2f216430290eee70e1488f2',jsonb_build_array(
    jsonb_build_array($b$ SELECT t.*,m.code FROM head r JOIN trading.gas_delivery_obligations o ON(o.catalog_id,o.trade_id,o.instrument_id)=(r.catalog_id,r.trade_id,r.instrument_id)$b$,
     $a$ SELECT t.*,m.code FROM head r JOIN trading.gas_revision_bindings gb ON(gb.catalog_id,gb.trade_id,gb.revision)=(r.catalog_id,r.trade_id,r.revision)
  JOIN trading.gas_delivery_obligations o ON(o.catalog_id,o.trade_id,o.instrument_id)=(gb.catalog_id,gb.trade_id,gb.instrument_id)$a$),
    jsonb_build_array($b$JOIN trading.facility_gas_targets t ON(t.catalog_id,t.obligation_id)=(o.catalog_id,o.id)$b$,
     $a$JOIN trading.facility_gas_targets t ON(t.catalog_id,t.obligation_id)=(o.catalog_id,o.id)
   AND(gb.coverage_from IS NULL OR t.day>=gb.coverage_from) AND(gb.coverage_to IS NULL OR t.day<gb.coverage_to)$a$),
    jsonb_build_array($b$(catalog,o.id,trade,r.instrument_id)$b$,$a$(catalog,o.id,trade,gb.instrument_id)$a$))),
  -- The named binding governs the day; a service's terms lie inside its obligation's binding.
  ('security.record_gas_operations(uuid,jsonb,timestamp with time zone,uuid,jsonb)','66e36e2f67777fbe9007d16a3d871fe05f5e441693c0b253cca1bb154b44066c',jsonb_build_array(
    jsonb_build_array($b$ IF head.revision IS DISTINCT FROM(p->>'expectedRevision')::integer THEN RAISE EXCEPTION 'gas_operations_conflict';END IF;$b$,
     $a$ IF head.revision IS DISTINCT FROM(p->>'expectedRevision')::integer THEN RAISE EXCEPTION 'gas_operations_conflict';END IF;
 IF p?'bindingId' AND NOT EXISTS(SELECT 1 FROM trading.gas_bindings(catalog,trade,head.revision,flow_day) gb WHERE gb.instrument_id=(p->>'bindingId')::uuid)
 THEN RAISE EXCEPTION 'gas_operations_binding';END IF;$a$),
    jsonb_build_array($b$  source=security.gas_service_source(catalog,(d->>'obligationId')::uuid,flow_day,as_of);$b$,
     $a$  source=security.gas_service_source(catalog,(d->>'obligationId')::uuid,flow_day,as_of);
  IF EXISTS(SELECT 1 FROM trading.gas_delivery_obligations ob
   JOIN trading.gas_revision_bindings gb ON(gb.catalog_id,gb.trade_id,gb.revision,gb.instrument_id)=(ob.catalog_id,ob.trade_id,head.revision,ob.instrument_id)
   WHERE(ob.catalog_id,ob.id)=(catalog,(d->>'obligationId')::uuid)
    AND(gb.coverage_from IS NOT NULL AND(d->>'validFrom')::date<gb.coverage_from OR gb.coverage_to IS NOT NULL AND(d->>'validTo')::date>gb.coverage_to))
  THEN RAISE EXCEPTION 'gas_operations_binding';END IF;$a$)))
 )v(signature,hash,changes) LOOP
  definition=pg_get_functiondef(to_regprocedure(target.signature));
  IF definition IS NULL OR encode(sha256(convert_to(definition,'UTF8')),'hex')<>target.hash
  THEN RAISE EXCEPTION 'gas_operations_binding_upgrade: unexpected %',target.signature USING ERRCODE='55000';END IF;
  FOR change IN SELECT c->>0 before_text,c->>1 after_text FROM jsonb_array_elements(target.changes) c LOOP
   IF(length(definition)-length(replace(definition,change.before_text,'')))/length(change.before_text)<>1
   THEN RAISE EXCEPTION 'gas_operations_binding_upgrade: unexpected text in %',target.signature USING ERRCODE='55000';END IF;
   definition=replace(definition,change.before_text,change.after_text);
  END LOOP;
  EXECUTE definition;
 END LOOP;
END$patch$;
COMMIT;
