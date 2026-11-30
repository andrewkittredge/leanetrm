-- One external cash fact with explicit conserved obligation allocations.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);

ALTER TABLE trading.crude_indexed_payments ALTER COLUMN determination_id DROP NOT NULL;
ALTER TABLE trading.crude_indexed_payments ADD UNIQUE(catalog_id,id,trade_id,slot);
CREATE TABLE trading.crude_indexed_payment_allocations (
 catalog_id uuid NOT NULL,payment_id uuid NOT NULL,trade_id uuid NOT NULL,slot integer NOT NULL CHECK(slot=1),
 determination_id uuid NOT NULL,amount ref_data.exact_number NOT NULL CHECK(amount<>0),
 PRIMARY KEY(catalog_id,payment_id,determination_id),
 FOREIGN KEY(catalog_id,payment_id,trade_id,slot) REFERENCES trading.crude_indexed_payments(catalog_id,id,trade_id,slot),
 FOREIGN KEY(catalog_id,determination_id,trade_id,slot) REFERENCES trading.crude_indexed_determinations(catalog_id,id,trade_id,slot)
);
ALTER TABLE trading.crude_indexed_payment_allocations ENABLE ROW LEVEL SECURITY;
ALTER TABLE trading.crude_indexed_payment_allocations FORCE ROW LEVEL SECURITY;
CREATE POLICY owner_access ON trading.crude_indexed_payment_allocations TO openetrm_security_owner USING(true) WITH CHECK(true);
GRANT SELECT,INSERT ON trading.crude_indexed_payment_allocations TO openetrm_security_owner;
CREATE TRIGGER immutable_record BEFORE UPDATE OR DELETE ON trading.crude_indexed_payment_allocations
 FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt();

CREATE FUNCTION trading.guard_crude_indexed_payment_allocations() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE payment trading.crude_indexed_payments;identity uuid;allocated numeric;counted integer;opposing boolean;BEGIN
 IF TG_TABLE_NAME='crude_indexed_payments' THEN identity=NEW.id;ELSE identity=NEW.payment_id;END IF;
 SELECT * INTO STRICT payment FROM trading.crude_indexed_payments p WHERE(p.catalog_id,p.id)=(NEW.catalog_id,identity);
 SELECT count(*),sum(a.amount),bool_or(sign(a.amount)<>sign(payment.amount)) INTO counted,allocated,opposing
 FROM trading.crude_indexed_payment_allocations a WHERE(a.catalog_id,a.payment_id)=(NEW.catalog_id,identity);
 IF (payment.determination_id IS NOT NULL AND counted<>0) OR
 (payment.determination_id IS NULL AND(counted NOT BETWEEN 1 AND 128 OR allocated IS DISTINCT FROM payment.amount OR opposing))
 OR NOT EXISTS(SELECT 1 FROM trading.crude_operational_events e JOIN trading.publications p USING(catalog_id,publication_order)
  WHERE(e.catalog_id,e.id)=(NEW.catalog_id,identity) AND p.publication_xid=pg_current_xact_id())
 THEN RAISE EXCEPTION 'crude_indexed_payment';END IF;
 RETURN NULL;
END$$;
ALTER FUNCTION trading.guard_crude_indexed_payment_allocations() OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION trading.guard_crude_indexed_payment_allocations() FROM PUBLIC;
CREATE CONSTRAINT TRIGGER conserved_allocations AFTER INSERT ON trading.crude_indexed_payments
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION trading.guard_crude_indexed_payment_allocations();
CREATE CONSTRAINT TRIGGER conserved_payment AFTER INSERT ON trading.crude_indexed_payment_allocations
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION trading.guard_crude_indexed_payment_allocations();

DO $guard$DECLARE helper pg_proc;source text;BEGIN
 SELECT * INTO STRICT helper FROM pg_proc WHERE oid='trading.crude_indexed_open(uuid,uuid)'::regprocedure;
 IF md5(helper.prosrc)<>'3df58b10411fc1d28336647119b9f765'
 OR pg_get_userbyid(helper.proowner)<>'openetrm_security_owner' OR helper.prosecdef IS DISTINCT FROM false
 OR helper.proisstrict OR helper.proleakproof OR helper.proparallel<>'u' OR helper.provolatile<>'s'
 OR helper.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog']
 OR (SELECT array_agg(a::text ORDER BY a::text) FROM unnest(helper.proacl) a) IS DISTINCT FROM ARRAY['openetrm_security_owner=X/openetrm_security_owner']
 THEN RAISE EXCEPTION 'crude_payment_allocation_upgrade: unexpected helper %','trading.crude_indexed_open(uuid,uuid)';END IF;
 source=pg_get_functiondef(helper.oid);
 source=replace(source,$old$ +coalesce((SELECT sum(a.amount) FROM trading.crude_indexed_credit_applications$old$,$new$ -coalesce((SELECT sum(a.amount) FROM trading.crude_indexed_payment_allocations a WHERE(a.catalog_id,a.determination_id)=(catalog,d.id)),0)
 +coalesce((SELECT sum(a.amount) FROM trading.crude_indexed_credit_applications$new$);
 EXECUTE source;
END$guard$;

DO $guard$DECLARE helper pg_proc;source text;BEGIN
 SELECT * INTO STRICT helper FROM pg_proc WHERE oid='trading.crude_indexed_fact(jsonb)'::regprocedure;
 IF md5(helper.prosrc)<>'162a99abd8ffaab6102f7d5272c32148'
 OR pg_get_userbyid(helper.proowner)<>'openetrm_security_owner' OR helper.prosecdef IS DISTINCT FROM false
 OR helper.proisstrict OR helper.proleakproof OR helper.proparallel<>'u' OR helper.provolatile<>'s'
 OR helper.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog']
 OR (SELECT array_agg(a::text ORDER BY a::text) FROM unnest(helper.proacl) a) IS DISTINCT FROM ARRAY['openetrm_security_owner=X/openetrm_security_owner']
 THEN RAISE EXCEPTION 'crude_payment_allocation_upgrade: unexpected helper %','trading.crude_indexed_fact(jsonb)';END IF;
 source=pg_get_functiondef(helper.oid);
 source=replace(source,$old$ RETURN result;$old$,$new$ IF body?'allocations' THEN
  IF jsonb_typeof(body->'allocations') IS DISTINCT FROM 'array' OR jsonb_array_length(body->'allocations') NOT BETWEEN 1 AND 128
  THEN RAISE EXCEPTION 'crude_indexed_payment';END IF;
  IF EXISTS(SELECT 1 FROM jsonb_array_elements(body->'allocations') a WHERE jsonb_typeof(a)<>'object'
   OR NOT(a?&ARRAY['determinationId','amount']) OR EXISTS(SELECT 1 FROM jsonb_object_keys(a) k WHERE k NOT IN('determinationId','amount')))
  THEN RAISE EXCEPTION 'crude_indexed_payment';END IF;
  result=result||jsonb_build_object('allocations',(SELECT jsonb_agg(jsonb_build_object('determinationId',(a->>'determinationId')::uuid,
   'amount',(a->>'amount')::numeric) ORDER BY(a->>'determinationId')::uuid) FROM jsonb_array_elements(body->'allocations') a));
 END IF;
 RETURN result;$new$);
 EXECUTE source;
END$guard$;

DO $guard$DECLARE helper pg_proc;source text;BEGIN
 SELECT * INTO STRICT helper FROM pg_proc WHERE oid='trading.crude_indexed_candidate(uuid,text,jsonb,timestamp with time zone,uuid)'::regprocedure;
 IF md5(helper.prosrc)<>'2dc4fae07c83bb378d2e525812436302'
 OR pg_get_userbyid(helper.proowner)<>'openetrm_security_owner' OR helper.prosecdef IS DISTINCT FROM false
 OR helper.proisstrict OR helper.proleakproof OR helper.proparallel<>'u' OR helper.provolatile<>'v'
 OR helper.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog','jit=off']
 OR (SELECT array_agg(a::text ORDER BY a::text) FROM unnest(helper.proacl) a) IS DISTINCT FROM ARRAY['openetrm_security_owner=X/openetrm_security_owner']
 THEN RAISE EXCEPTION 'crude_payment_allocation_upgrade: unexpected helper %','trading.crude_indexed_candidate(uuid,text,jsonb,timestamp with time zone,uuid)';END IF;
 source=pg_get_functiondef(helper.oid);
 source=replace(source,$old$amount numeric;open_amount$old$,$new$amount numeric;allocation jsonb;allocated numeric;part numeric;open_amount$new$);
 source=replace(source,$old$WHEN 'payment' THEN ARRAY['determinationId','amount']$old$,$new$WHEN 'payment' THEN CASE WHEN body?'allocations' THEN ARRAY['allocations','amount'] ELSE ARRAY['determinationId','amount'] END$new$);
 source=replace(source,$old$  IF command_kind='payment' THEN
   IF open_amount$old$,$new$  IF command_kind='payment' AND body?'allocations' THEN
   allocated=0;ids=ARRAY[]::uuid[];
   FOR allocation IN SELECT value FROM jsonb_array_elements(fact->'allocations') LOOP
    part=(allocation->>'amount')::numeric;
    SELECT trading.crude_indexed_open(catalog,x.determination_id) INTO open_amount FROM trading.crude_indexed_document_lines x
     WHERE(x.catalog_id,x.trade_id,x.slot,x.determination_id)=(catalog,trade,1,(allocation->>'determinationId')::uuid);
    IF part IS NULL OR part=0 OR scale(trim_scale(part))>places OR sign(part)<>sign(amount) OR open_amount IS NULL
     OR sign(part)<>sign(open_amount) OR abs(part)>abs(open_amount) OR (allocation->>'determinationId')::uuid=ANY(ids)
    THEN RAISE EXCEPTION 'crude_indexed_payment';END IF;
    ids=array_append(ids,(allocation->>'determinationId')::uuid);allocated=allocated+part;
   END LOOP;
   IF allocated<>amount THEN RAISE EXCEPTION 'crude_indexed_payment';END IF;
   data=jsonb_build_object('amount',trim_scale(amount)::text,'allocations',(SELECT jsonb_agg(jsonb_build_object(
    'determinationId',a->>'determinationId','amount',trim_scale((a->>'amount')::numeric)::text) ORDER BY a->>'determinationId') FROM jsonb_array_elements(fact->'allocations') a));
  ELSIF command_kind='payment' THEN
   IF open_amount$new$);
 EXECUTE source;
END$guard$;

DO $guard$DECLARE helper pg_proc;source text;BEGIN
 SELECT * INTO STRICT helper FROM pg_proc WHERE oid='security.record_crude_indexed_cash(uuid,text,jsonb,timestamp with time zone,uuid)'::regprocedure;
 IF md5(helper.prosrc)<>'b27c7c0212a141b4b7197407ff822843'
 OR pg_get_userbyid(helper.proowner)<>'openetrm_security_owner' OR helper.prosecdef IS DISTINCT FROM true
 OR helper.proisstrict OR helper.proleakproof OR helper.proparallel<>'u' OR helper.provolatile<>'v'
 OR helper.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog','jit=off']
 OR (SELECT array_agg(a::text ORDER BY a::text) FROM unnest(helper.proacl) a) IS DISTINCT FROM ARRAY['openetrm_runtime=X/openetrm_security_owner','openetrm_security_owner=X/openetrm_security_owner']
 THEN RAISE EXCEPTION 'crude_payment_allocation_upgrade: unexpected helper %','security.record_crude_indexed_cash(uuid,text,jsonb,timestamp with time zone,uuid)';END IF;
 source=pg_get_functiondef(helper.oid);
 source=replace(source,$old$   INSERT INTO trading.crude_indexed_payments VALUES(catalog,identity,trade,1,(data->>'determinationId')::uuid,(data->>'amount')::numeric);$old$,$new$   INSERT INTO trading.crude_indexed_payments VALUES(catalog,identity,trade,1,(data->>'determinationId')::uuid,(data->>'amount')::numeric);
   IF data?'allocations' THEN
    INSERT INTO trading.crude_indexed_payment_allocations SELECT catalog,identity,trade,1,(a->>'determinationId')::uuid,(a->>'amount')::numeric
     FROM jsonb_array_elements(data->'allocations') a;
   END IF;$new$);
 EXECUTE source;
END$guard$;

DO $guard$DECLARE helper pg_proc;source text;BEGIN
 SELECT * INTO STRICT helper FROM pg_proc WHERE oid='security.read_crude_indexed_cash(uuid,uuid)'::regprocedure;
 IF md5(helper.prosrc)<>'727b1cc528ac582c6c718a7b0abab385'
 OR pg_get_userbyid(helper.proowner)<>'openetrm_security_owner' OR helper.prosecdef IS DISTINCT FROM true
 OR helper.proisstrict OR helper.proleakproof OR helper.proparallel<>'u' OR helper.provolatile<>'v'
 OR helper.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog','jit=off']
 OR (SELECT array_agg(a::text ORDER BY a::text) FROM unnest(helper.proacl) a) IS DISTINCT FROM ARRAY['openetrm_runtime=X/openetrm_security_owner','openetrm_security_owner=X/openetrm_security_owner']
 THEN RAISE EXCEPTION 'crude_payment_allocation_upgrade: unexpected helper %','security.read_crude_indexed_cash(uuid,uuid)';END IF;
 source=pg_get_functiondef(helper.oid);
 source=replace(source,$old$'cashPayments',coalesce((SELECT jsonb_agg(to_jsonb(p)||jsonb_build_object$old$,$new$'cashPayments',coalesce((SELECT jsonb_agg(to_jsonb(p)||CASE WHEN p.determination_id IS NULL THEN jsonb_build_object('allocations',
   (SELECT jsonb_agg(jsonb_build_object('determinationId',a.determination_id,'amount',trim_scale(a.amount)::text) ORDER BY a.determination_id)
    FROM trading.crude_indexed_payment_allocations a WHERE(a.catalog_id,a.payment_id)=(p.catalog_id,p.id))) ELSE '{}'::jsonb END||jsonb_build_object$new$);
 EXECUTE source;
END$guard$;

COMMIT;
