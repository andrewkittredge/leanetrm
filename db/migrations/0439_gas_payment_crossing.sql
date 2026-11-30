-- D489: a gas payment occurrence across the bindings that hold its days. Each occurrence of one binding carries the gas days
-- the binding holds of it and, from each other binding of the trade's head whose coverage overlaps the occurrence's retained
-- gas days, that binding's occurrences of the same payment code whose retained gas days overlap them, each with the gas days
-- that binding holds of its own occurrence. It reads each binding through the payments read, so its authorization and view
-- are that read's: a binding it must consult and cannot read refuses the read. It needs no market data: what is still owed
-- stays the valuation's. Without others, it reads the one binding only.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

-- The gas days of an occurrence a binding governs: its retained days inside the binding's coverage, open where unbounded.
CREATE FUNCTION security.gas_payment_held(occurrence jsonb,coverage_from date,coverage_to date) RETURNS jsonb
LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT occurrence||jsonb_build_object('held_from',f,'held_to',t,'held_days',t-f)
 FROM(SELECT greatest((occurrence->>'delivery_from')::date,coverage_from) f,least((occurrence->>'delivery_to')::date,coverage_to) t)x
$$;

CREATE FUNCTION security.read_gas_payment_crossing(catalog uuid,trade uuid,binding uuid,context uuid,as_of timestamptz,others boolean) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE own jsonb;peers jsonb='[]';other record;BEGIN
 own=security.read_gas_payment_occurrences(catalog,trade,binding,context,as_of);
 FOR other IN SELECT x.instrument_id FROM trading.gas_revision_bindings x
  WHERE others AND(x.catalog_id,x.trade_id,x.revision)=(catalog,trade,(own->>'revision')::integer) AND x.instrument_id<>binding
   AND EXISTS(SELECT 1 FROM jsonb_array_elements(own->'occurrences') o
    WHERE(x.coverage_to IS NULL OR(o.value->>'delivery_from')::date<x.coverage_to) AND(x.coverage_from IS NULL OR x.coverage_from<(o.value->>'delivery_to')::date))
  ORDER BY x.ordinal LOOP
  peers=peers||jsonb_build_array(security.read_gas_payment_occurrences(catalog,trade,other.instrument_id,context,as_of)||jsonb_build_object('binding',other.instrument_id));
 END LOOP;
 RETURN own||jsonb_build_object('occurrences',(SELECT coalesce(jsonb_agg(
   security.gas_payment_held(o.value,(own->>'coverageFrom')::date,(own->>'coverageTo')::date)||jsonb_build_object('crossing',(
    SELECT coalesce(jsonb_agg(security.gas_payment_held(p.value,(v.value->>'coverageFrom')::date,(v.value->>'coverageTo')::date)
      ||jsonb_build_object('binding',v.value->'binding','coverage_from',v.value->'coverageFrom','coverage_to',v.value->'coverageTo') ORDER BY v.ordinality,p.ordinality),'[]'::jsonb)
    FROM jsonb_array_elements(peers) WITH ORDINALITY v CROSS JOIN LATERAL jsonb_array_elements(v.value->'occurrences') WITH ORDINALITY p
    WHERE p.value->>'code'=o.value->>'code'
     AND(p.value->>'delivery_from')::date<(o.value->>'delivery_to')::date AND(o.value->>'delivery_from')::date<(p.value->>'delivery_to')::date
     AND(v.value->>'coverageTo' IS NULL OR(o.value->>'delivery_from')::date<(v.value->>'coverageTo')::date)
     AND(v.value->>'coverageFrom' IS NULL OR(v.value->>'coverageFrom')::date<(o.value->>'delivery_to')::date)))
   ORDER BY o.ordinality),'[]'::jsonb) FROM jsonb_array_elements(own->'occurrences') WITH ORDINALITY o));
END$$;

ALTER FUNCTION security.gas_payment_held(jsonb,date,date) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.read_gas_payment_crossing(uuid,uuid,uuid,uuid,timestamptz,boolean) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.gas_payment_held(jsonb,date,date),security.read_gas_payment_crossing(uuid,uuid,uuid,uuid,timestamptz,boolean) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.read_gas_payment_crossing(uuid,uuid,uuid,uuid,timestamptz,boolean) TO openetrm_runtime;
COMMIT;
