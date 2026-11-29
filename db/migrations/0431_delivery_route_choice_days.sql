-- A route's allocation choices consider only the obligation-days its claims can carry. A choice is compatible only when the
-- obligation-day's native interval equals a claim interval at the node, and a gas day's native interval starts within a
-- day of its date, so a day more than two days from every claim at the node cannot be offered. The choices are unchanged;
-- the read no longer resolves a facility target for every obligation-day at the node's point in the catalog.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

DO $patch$
DECLARE target record;change record;definition text;BEGIN
 FOR target IN SELECT * FROM(VALUES
  ('security.delivery_route_allocation_choices(uuid,uuid)','4bfb482960acd9cc4de79a7a41330426e5fc94e90733c004e5304a32adc6d5a3',jsonb_build_array(
    jsonb_build_array($b$ choices jsonb='[]';compatible boolean;BEGIN$b$,$a$ choices jsonb='[]';compatible boolean;first_claim timestamptz;last_claim timestamptz;BEGIN$a$),
    jsonb_build_array($b$ORDER BY n.node_key LOOP
$b$,$a$ORDER BY n.node_key LOOP
  -- The earliest and latest claim instants the route's plans in this read give this node.
  SELECT min(CASE node.role WHEN 'external_receipt_v1' THEN c.receipt_from ELSE c.delivery_from END),
   max(CASE node.role WHEN 'external_receipt_v1' THEN c.receipt_from ELSE c.delivery_from END) INTO first_claim,last_claim
  FROM trading.gas_transport_route_flows f JOIN trading.gas_transport_route_segments s ON(s.catalog_id,s.route_id,s.id)=(f.catalog_id,f.route_id,f.segment_id)
  JOIN trading.gas_transport_capacity_claims c ON(c.catalog_id,c.id)=(f.catalog_id,f.claim_id)
  WHERE(f.catalog_id,f.route_id)=(catalog,route)
   AND f.route_plan_id IN(SELECT(p->>'id')::uuid FROM jsonb_array_elements(facts->'plans')p WHERE p->>'kind'='plan')
   AND(node.role='external_receipt_v1' AND s.from_node_id=node.id OR node.role='external_delivery_v1' AND s.to_node_id=node.id);
$a$),
    jsonb_build_array($b$ AND cardinality(g.operating_days)=1
   ORDER BY o.id,operating_day LOOP$b$,$a$ AND cardinality(g.operating_days)=1
    AND(date '0001-01-01'+g.operating_days[1]) BETWEEN(first_claim AT TIME ZONE 'UTC')::date-2 AND(last_claim AT TIME ZONE 'UTC')::date+2
   ORDER BY o.id,operating_day LOOP$a$)))
 )v(signature,hash,changes) LOOP
  definition=pg_get_functiondef(to_regprocedure(target.signature));
  IF definition IS NULL OR encode(sha256(convert_to(definition,'UTF8')),'hex')<>target.hash
  THEN RAISE EXCEPTION 'delivery_route_choice_days_upgrade: unexpected %',target.signature USING ERRCODE='55000';END IF;
  FOR change IN SELECT c->>0 before_text,c->>1 after_text,coalesce((c->>2)::integer,1) occurrences FROM jsonb_array_elements(target.changes) c LOOP
   IF(length(definition)-length(replace(definition,change.before_text,'')))/length(change.before_text)<>change.occurrences
   THEN RAISE EXCEPTION 'delivery_route_choice_days_upgrade: unexpected text in %',target.signature USING ERRCODE='55000';END IF;
   definition=replace(definition,change.before_text,change.after_text);
  END LOOP;
  EXECUTE definition;
 END LOOP;
END$patch$;
COMMIT;
