-- D494: each futures and futures-option revision booked or amended from now on names its clearing broker, and optionally
-- its executing broker and an explicit open/close position effect. The facts live beside the revision they describe;
-- earlier revisions keep none and are not backfilled. A future an option event books is written by the event, not here.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

-- Refuse drift in every predecessor before changing a definition, privilege or name.
DO $guard$ DECLARE f record;p pg_proc;BEGIN
 FOR f IN SELECT * FROM(VALUES
 ('security.book_futures_with_parties(uuid,uuid,uuid,uuid,text,uuid,timestamptz,timestamptz,numeric,numeric,text,uuid,integer,text,jsonb)','792c1d33bad4f47969eaf0c951e0b43111c4b8dbd666aa57e2f1666018a2b336','{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner}'),
 ('security.amend_futures_with_parties(uuid,uuid,uuid,integer,uuid,uuid,text,uuid,timestamptz,timestamptz,timestamptz,numeric,numeric,text,text,text,uuid,integer,text,jsonb)','6bd4cfb4dedeaf72aa708b1d63a4346e6a226d141e74b49a0dbab2784e60db31','{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner}'),
 ('security.book_futures_option(uuid,uuid,uuid,uuid,text,numeric,numeric,date,text,timestamptz,timestamptz,text,uuid,integer,text,jsonb)','d9d7c998ce892e38d65a316907b4b2e1d28b1292bfad77e7f71185156392d62e','{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner}'))v(signature,digest,acl) LOOP
  SELECT * INTO STRICT p FROM pg_proc WHERE oid=f.signature::regprocedure;
  IF encode(sha256(convert_to(pg_get_functiondef(p.oid),'UTF8')),'hex')<>f.digest
   OR p.proowner<>'openetrm_security_owner'::regrole OR p.proacl::text IS DISTINCT FROM f.acl
   OR NOT p.prosecdef OR p.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog']
   OR p.proisstrict OR p.proleakproof OR p.provolatile<>'v' OR p.proparallel<>'u'
  THEN RAISE EXCEPTION 'execution_brokers_upgrade: unexpected helper %',p.oid::regprocedure;END IF;
 END LOOP;
END$guard$;

-- The original writers remain private; new brokered operations and validated legacy retries share them.
ALTER FUNCTION security.book_futures_with_parties(uuid,uuid,uuid,uuid,text,uuid,timestamptz,timestamptz,numeric,numeric,text,uuid,integer,text,jsonb) RENAME TO book_futures_before_execution_brokers;
ALTER FUNCTION security.amend_futures_with_parties(uuid,uuid,uuid,integer,uuid,uuid,text,uuid,timestamptz,timestamptz,timestamptz,numeric,numeric,text,text,text,uuid,integer,text,jsonb) RENAME TO amend_futures_before_execution_brokers;
ALTER FUNCTION security.book_futures_option(uuid,uuid,uuid,uuid,text,numeric,numeric,date,text,timestamptz,timestamptz,text,uuid,integer,text,jsonb) RENAME TO book_futures_option_before_execution_brokers;
REVOKE ALL ON FUNCTION security.book_futures_before_execution_brokers(uuid,uuid,uuid,uuid,text,uuid,timestamptz,timestamptz,numeric,numeric,text,uuid,integer,text,jsonb),
 security.amend_futures_before_execution_brokers(uuid,uuid,uuid,integer,uuid,uuid,text,uuid,timestamptz,timestamptz,timestamptz,numeric,numeric,text,text,text,uuid,integer,text,jsonb),
 security.book_futures_option_before_execution_brokers(uuid,uuid,uuid,uuid,text,numeric,numeric,date,text,timestamptz,timestamptz,text,uuid,integer,text,jsonb) FROM PUBLIC,openetrm_runtime;


CREATE TABLE trading.execution_brokers(
 catalog_id uuid NOT NULL,trade_id uuid NOT NULL,revision integer NOT NULL CHECK(revision>0),
 product text NOT NULL CHECK(product IN('futures','futures_option')),
 clearing_broker_id uuid NOT NULL,clearing_broker_revision integer NOT NULL,
 executing_broker_id uuid,executing_broker_revision integer,
 position_effect text CHECK(position_effect IN('open','close')),
 publication_order integer NOT NULL,effective_at ref_data.instant NOT NULL,
 -- Exact revision keys: a null component leaves the other product's key unenforced.
 futures_revision integer GENERATED ALWAYS AS(CASE WHEN product='futures' THEN revision END) STORED,
 option_revision integer GENERATED ALWAYS AS(CASE WHEN product='futures_option' THEN revision END) STORED,
 PRIMARY KEY(catalog_id,trade_id,revision),
 CHECK((executing_broker_id IS NULL)=(executing_broker_revision IS NULL)),
 FOREIGN KEY(catalog_id,trade_id,futures_revision) REFERENCES trading.trade_revisions(catalog_id,trade_id,revision),
 FOREIGN KEY(catalog_id,trade_id,option_revision) REFERENCES trading.futures_option_trade_revisions(catalog_id,trade_id,revision),
 FOREIGN KEY(catalog_id,clearing_broker_id,clearing_broker_revision) REFERENCES trading.counterparties(catalog_id,id,revision),
 FOREIGN KEY(catalog_id,executing_broker_id,executing_broker_revision) REFERENCES trading.counterparties(catalog_id,id,revision),
 FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order)
);
ALTER TABLE trading.execution_brokers OWNER TO openetrm_security_owner;
ALTER TABLE trading.execution_brokers ENABLE ROW LEVEL SECURITY;
ALTER TABLE trading.execution_brokers FORCE ROW LEVEL SECURITY;
CREATE POLICY owner_access ON trading.execution_brokers TO openetrm_security_owner USING(true) WITH CHECK(true);
-- Readers of futures and option revisions, including risk workers that reprice them, read their brokers with them.
CREATE POLICY scoped_read ON trading.execution_brokers FOR SELECT TO openetrm_runtime,openetrm_risk_worker
 USING(security.trading_visible(catalog_id,publication_order,effective_at));
CREATE POLICY worker_service ON trading.execution_brokers AS RESTRICTIVE FOR SELECT TO openetrm_risk_worker USING(risk.worker_read());
GRANT SELECT,INSERT ON trading.execution_brokers TO openetrm_security_owner;
GRANT SELECT ON trading.execution_brokers TO openetrm_runtime,openetrm_risk_worker;
CREATE TRIGGER immutable_record BEFORE UPDATE OR DELETE ON trading.execution_brokers FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt();

-- The submitted brokers: exactly these keys, a clearing broker, an executing broker with or without its version as a
-- pair, and an explicit position effect or none. Each broker is a counterparty version effective by the booking instant
-- and visible to the writer, as trade parties are.
CREATE FUNCTION security.require_execution_brokers(catalog uuid,brokers jsonb,executed timestamptz) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE party record;
BEGIN
 -- As trade parties are: only a reader of trades, in a request context, learns whether a broker version exists.
 IF security.trading_access(catalog,'ReadTrades') IS NOT TRUE THEN RAISE EXCEPTION 'execution_brokers' USING ERRCODE='42501';END IF;
 IF brokers IS NULL OR jsonb_typeof(brokers)<>'object'
  OR(SELECT array_agg(k ORDER BY k) FROM jsonb_object_keys(brokers) k)
   IS DISTINCT FROM ARRAY['clearingBrokerId','clearingBrokerRevision','executingBrokerId','executingBrokerRevision','positionEffect']
  OR jsonb_typeof(brokers->'clearingBrokerId')<>'string' OR jsonb_typeof(brokers->'clearingBrokerRevision')<>'number'
  OR(jsonb_typeof(brokers->'executingBrokerId')='null')<>(jsonb_typeof(brokers->'executingBrokerRevision')='null')
  OR jsonb_typeof(brokers->'executingBrokerId') NOT IN('null','string') OR jsonb_typeof(brokers->'executingBrokerRevision') NOT IN('null','number')
  OR NOT(jsonb_typeof(brokers->'positionEffect')='null' OR brokers->>'positionEffect' IN('open','close'))
 THEN RAISE EXCEPTION 'execution_brokers' USING ERRCODE='P0001';END IF;
 FOR party IN SELECT * FROM(VALUES(brokers->>'clearingBrokerId',brokers->>'clearingBrokerRevision'),
   (brokers->>'executingBrokerId',brokers->>'executingBrokerRevision'))v(id,revision) WHERE v.id IS NOT NULL LOOP
  IF party.id !~ '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$' OR party.revision !~ '^[1-9][0-9]{0,8}$'
   OR NOT EXISTS(SELECT 1 FROM trading.counterparties p WHERE(p.catalog_id,p.id,p.revision)=(catalog,party.id::uuid,party.revision::integer)
    AND p.effective_at<=executed AND(security.current_write_context() OR security.trading_visible(p.catalog_id,p.publication_order,p.effective_at)))
  THEN RAISE EXCEPTION 'execution_brokers' USING ERRCODE='P0001';END IF;
 END LOOP;
END$$;

-- Records the brokers of the revision an operation just wrote. A retry finds the revision written by an earlier transaction:
-- it returns the first outcome when the brokers are the same, and conflicts when they differ or were never recorded.
CREATE FUNCTION security.record_execution_brokers(catalog uuid,operation uuid,product text,brokers jsonb) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE target record;prior trading.execution_brokers;fresh boolean;
BEGIN
 IF product='futures' THEN
  SELECT r.trade_id,r.revision,r.publication_order,r.effective_at INTO target FROM trading.trade_revisions r WHERE(r.catalog_id,r.operation_id)=(catalog,operation);
 ELSE
  SELECT r.trade_id,r.revision,r.publication_order,r.effective_at INTO target FROM trading.futures_option_trade_revisions r WHERE(r.catalog_id,r.operation_id)=(catalog,operation);
 END IF;
 IF target.trade_id IS NULL THEN RAISE EXCEPTION 'execution_brokers' USING ERRCODE='P0001';END IF;
 SELECT * INTO prior FROM trading.execution_brokers b WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,target.trade_id,target.revision);
 IF FOUND THEN
  IF(prior.clearing_broker_id,prior.clearing_broker_revision,prior.executing_broker_id,prior.executing_broker_revision,prior.position_effect)
   IS DISTINCT FROM((brokers->>'clearingBrokerId')::uuid,(brokers->>'clearingBrokerRevision')::integer,(brokers->>'executingBrokerId')::uuid,
    (brokers->>'executingBrokerRevision')::integer,brokers->>'positionEffect')
  THEN RAISE EXCEPTION 'futures_conflict' USING ERRCODE='P0001';END IF;
  RETURN;
 END IF;
 SELECT p.publication_xid=pg_current_xact_id() INTO fresh FROM trading.publications p WHERE(p.catalog_id,p.publication_order)=(catalog,target.publication_order);
 IF fresh IS NOT TRUE THEN RAISE EXCEPTION 'futures_conflict' USING ERRCODE='P0001';END IF;
 INSERT INTO trading.execution_brokers(catalog_id,trade_id,revision,product,clearing_broker_id,clearing_broker_revision,
  executing_broker_id,executing_broker_revision,position_effect,publication_order,effective_at)
 VALUES(catalog,target.trade_id,target.revision,product,(brokers->>'clearingBrokerId')::uuid,(brokers->>'clearingBrokerRevision')::integer,
  (brokers->>'executingBrokerId')::uuid,(brokers->>'executingBrokerRevision')::integer,brokers->>'positionEffect',target.publication_order,target.effective_at);
END$$;

CREATE FUNCTION security.book_futures_with_brokers(catalog uuid,operation uuid,book uuid,revision uuid,curve text,contract uuid,
 valuation timestamptz,executed timestamptz,lots numeric,execution numeric,implementation text,trader uuid,trader_revision integer,memo text,booking jsonb,brokers jsonb)
RETURNS jsonb LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE outcome jsonb;
BEGIN
 PERFORM security.require_execution_brokers(catalog,brokers,valuation);
 outcome=security.book_futures_before_execution_brokers(catalog,operation,book,revision,curve,contract,valuation,executed,lots,execution,implementation,trader,trader_revision,memo,booking);
 PERFORM security.record_execution_brokers(catalog,operation,'futures',brokers);
 RETURN outcome;
END$$;

CREATE FUNCTION security.amend_futures_with_brokers(catalog uuid,operation uuid,trade uuid,expected integer,book uuid,definition uuid,curve text,contract uuid,
 valuation timestamptz,effective timestamptz,executed timestamptz,lots numeric,execution numeric,reason text,implementation text,convention text,
 trader uuid,trader_revision integer,memo text,booking jsonb,brokers jsonb)
RETURNS jsonb LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE outcome jsonb;head trading.execution_brokers;executed_at timestamptz;changed boolean;
BEGIN
 -- The same lock the amendment takes, so the head compared here is the head it amends.
 PERFORM pg_advisory_xact_lock(730849102);
 SELECT r.execution_at INTO executed_at FROM trading.trade_revisions r WHERE(r.catalog_id,r.trade_id)=(catalog,trade) ORDER BY r.revision DESC LIMIT 1;
 SELECT b.* INTO head FROM trading.trade_revisions r LEFT JOIN trading.execution_brokers b ON(b.catalog_id,b.trade_id,b.revision)=(r.catalog_id,r.trade_id,r.revision)
  WHERE(r.catalog_id,r.trade_id)=(catalog,trade) ORDER BY r.revision DESC LIMIT 1;
 -- Brokers are validated at the execution instant the amendment keeps, as its trade parties are.
 PERFORM security.require_execution_brokers(catalog,brokers,coalesce(executed_at,valuation));
 changed=head.trade_id IS NULL OR(head.clearing_broker_id,head.clearing_broker_revision,head.executing_broker_id,head.executing_broker_revision,head.position_effect)
  IS DISTINCT FROM((brokers->>'clearingBrokerId')::uuid,(brokers->>'clearingBrokerRevision')::integer,(brokers->>'executingBrokerId')::uuid,
   (brokers->>'executingBrokerRevision')::integer,brokers->>'positionEffect');
 -- A change of brokers alone is a change the amendment records; the amendment reads this only inside this call.
 PERFORM set_config('openetrm.execution_brokers_changed',changed::text,true);
 outcome=security.amend_futures_before_execution_brokers(catalog,operation,trade,expected,book,definition,curve,contract,valuation,effective,executed,lots,execution,
  reason,implementation,convention,trader,trader_revision,memo,booking);
 PERFORM set_config('openetrm.execution_brokers_changed','false',true);
 PERFORM security.record_execution_brokers(catalog,operation,'futures',brokers);
 RETURN outcome;
END$$;

CREATE FUNCTION security.book_futures_option_with_brokers(catalog uuid,operation uuid,book uuid,revision uuid,series text,lots numeric,premium numeric,
 payment date,style text,valuation timestamptz,executed timestamptz,convention text,trader uuid,trader_revision integer,memo text,booking jsonb,brokers jsonb)
RETURNS jsonb LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE outcome jsonb;
BEGIN
 PERFORM security.require_execution_brokers(catalog,brokers,valuation);
 outcome=security.book_futures_option_before_execution_brokers(catalog,operation,book,revision,series,lots,premium,payment,style,valuation,executed,convention,trader,trader_revision,memo,booking);
 PERFORM security.record_execution_brokers(catalog,operation,'futures_option',brokers);
 RETURN outcome;
END$$;

ALTER FUNCTION security.require_execution_brokers(uuid,jsonb,timestamptz) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.record_execution_brokers(uuid,uuid,text,jsonb) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.book_futures_with_brokers(uuid,uuid,uuid,uuid,text,uuid,timestamptz,timestamptz,numeric,numeric,text,uuid,integer,text,jsonb,jsonb) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.amend_futures_with_brokers(uuid,uuid,uuid,integer,uuid,uuid,text,uuid,timestamptz,timestamptz,timestamptz,numeric,numeric,text,text,text,uuid,integer,text,jsonb,jsonb) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.book_futures_option_with_brokers(uuid,uuid,uuid,uuid,text,numeric,numeric,date,text,timestamptz,timestamptz,text,uuid,integer,text,jsonb,jsonb) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.require_execution_brokers(uuid,jsonb,timestamptz),security.record_execution_brokers(uuid,uuid,text,jsonb),
 security.book_futures_with_brokers(uuid,uuid,uuid,uuid,text,uuid,timestamptz,timestamptz,numeric,numeric,text,uuid,integer,text,jsonb,jsonb),
 security.amend_futures_with_brokers(uuid,uuid,uuid,integer,uuid,uuid,text,uuid,timestamptz,timestamptz,timestamptz,numeric,numeric,text,text,text,uuid,integer,text,jsonb,jsonb),
 security.book_futures_option_with_brokers(uuid,uuid,uuid,uuid,text,numeric,numeric,date,text,timestamptz,timestamptz,text,uuid,integer,text,jsonb,jsonb) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.require_execution_brokers(uuid,jsonb,timestamptz),
 security.book_futures_with_brokers(uuid,uuid,uuid,uuid,text,uuid,timestamptz,timestamptz,numeric,numeric,text,uuid,integer,text,jsonb,jsonb),
 security.amend_futures_with_brokers(uuid,uuid,uuid,integer,uuid,uuid,text,uuid,timestamptz,timestamptz,timestamptz,numeric,numeric,text,text,text,uuid,integer,text,jsonb,jsonb),
 security.book_futures_option_with_brokers(uuid,uuid,uuid,uuid,text,numeric,numeric,date,text,timestamptz,timestamptz,text,uuid,integer,text,jsonb,jsonb) TO openetrm_runtime;

-- An amendment that changes only its brokers is not a refused no-change amendment.
DO $patch$DECLARE signature regprocedure;definition text;before text;after text;BEGIN
 signature='security.amend_futures_before_execution_brokers(uuid,uuid,uuid,integer,uuid,uuid,text,uuid,timestamptz,timestamptz,timestamptz,numeric,numeric,text,text,text,uuid,integer,text,jsonb)'::regprocedure;
 definition=pg_get_functiondef(signature);before=E'\n THEN RAISE EXCEPTION \'futures_no_change\'';
 after=E'\n AND current_setting(\'openetrm.execution_brokers_changed\',true) IS DISTINCT FROM \'true\''||before;
 IF length(definition)-length(replace(definition,before,''))<>length(before) THEN RAISE EXCEPTION 'execution_brokers_upgrade: unexpected amendment text' USING ERRCODE='55000';END IF;
 EXECUTE replace(definition,before,after);
END$patch$;

-- Legacy entry points reconcile accepted pre-broker commands only. Admission happens before the
-- operation lookup; the private original still validates the retained actor and complete request.
CREATE FUNCTION security.require_legacy_execution_replay(catalog uuid,operation uuid,product text,is_amendment boolean) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE target record;permission text=CASE WHEN is_amendment THEN 'AmendTrade' ELSE 'BookTrade' END;
BEGIN
 IF security.trading_access(catalog,'ReadTrades') IS NOT TRUE OR security.trading_access(catalog,permission) IS NOT TRUE
 THEN RAISE EXCEPTION 'No execution replay access' USING ERRCODE='42501';END IF;
 IF security.current_write_context() IS NOT TRUE THEN RAISE EXCEPTION 'historical_read_only' USING ERRCODE='P0001';END IF;
 PERFORM pg_advisory_xact_lock(730849102);
 IF security.trading_access(catalog,'ReadTrades') IS NOT TRUE OR security.trading_access(catalog,permission) IS NOT TRUE
 THEN RAISE EXCEPTION 'Execution replay access expired' USING ERRCODE='42501';END IF;
 IF product='futures' THEN
  SELECT r.trade_id,r.revision INTO target FROM trading.trade_revisions r WHERE(r.catalog_id,r.operation_id)=(catalog,operation);
 ELSIF product='futures_option' AND NOT is_amendment THEN
  SELECT r.trade_id,r.revision INTO target FROM trading.futures_option_trade_revisions r WHERE(r.catalog_id,r.operation_id)=(catalog,operation);
 ELSE RAISE EXCEPTION 'execution_brokers' USING ERRCODE='P0001';END IF;
 IF target.trade_id IS NULL OR(is_amendment AND target.revision=1) OR(NOT is_amendment AND target.revision<>1)
 THEN RAISE EXCEPTION 'execution_brokers' USING ERRCODE='P0001';END IF;
 IF EXISTS(SELECT 1 FROM trading.execution_brokers b WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,target.trade_id,target.revision))
 THEN RAISE EXCEPTION '%',CASE product WHEN 'futures_option' THEN 'option_conflict' ELSE 'futures_conflict' END USING ERRCODE='P0001';END IF;
END$$;

CREATE FUNCTION security.book_futures_with_parties(catalog uuid, operation uuid, book uuid, revision uuid, curve text, contract uuid, valuation timestamp with time zone, executed timestamp with time zone, lots numeric, execution numeric, implementation text, trader uuid, trader_revision integer, memo text, booking jsonb)
RETURNS jsonb LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 PERFORM security.require_legacy_execution_replay(catalog,operation,'futures',false);
 RETURN security.book_futures_before_execution_brokers(catalog,operation,book,revision,curve,contract,valuation,executed,lots,execution,implementation,trader,trader_revision,memo,booking);
END$$;

CREATE FUNCTION security.amend_futures_with_parties(catalog uuid, operation uuid, trade uuid, expected integer, book uuid, definition uuid, curve text, contract uuid, valuation timestamp with time zone, effective timestamp with time zone, executed timestamp with time zone, lots numeric, execution numeric, reason text, implementation text, convention text, trader uuid, trader_revision integer, memo text, booking jsonb)
RETURNS jsonb LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 PERFORM security.require_legacy_execution_replay(catalog,operation,'futures',true);
 RETURN security.amend_futures_before_execution_brokers(catalog,operation,trade,expected,book,definition,curve,contract,valuation,effective,executed,lots,execution,reason,implementation,convention,trader,trader_revision,memo,booking);
END$$;

CREATE FUNCTION security.book_futures_option(catalog uuid, operation uuid, book uuid, revision uuid, series text, lots numeric, premium numeric, premium_payment_date date, premium_style text, valuation timestamp with time zone, executed timestamp with time zone, implementation text, trader uuid, trader_revision integer, memo text, booking jsonb)
RETURNS jsonb LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 PERFORM security.require_legacy_execution_replay(catalog,operation,'futures_option',false);
 RETURN security.book_futures_option_before_execution_brokers(catalog,operation,book,revision,series,lots,premium,premium_payment_date,premium_style,valuation,executed,implementation,trader,trader_revision,memo,booking);
END$$;

ALTER FUNCTION security.require_legacy_execution_replay(uuid,uuid,text,boolean) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.book_futures_with_parties(uuid,uuid,uuid,uuid,text,uuid,timestamptz,timestamptz,numeric,numeric,text,uuid,integer,text,jsonb) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.amend_futures_with_parties(uuid,uuid,uuid,integer,uuid,uuid,text,uuid,timestamptz,timestamptz,timestamptz,numeric,numeric,text,text,text,uuid,integer,text,jsonb) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.book_futures_option(uuid,uuid,uuid,uuid,text,numeric,numeric,date,text,timestamptz,timestamptz,text,uuid,integer,text,jsonb) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.require_legacy_execution_replay(uuid,uuid,text,boolean),
 security.book_futures_with_parties(uuid,uuid,uuid,uuid,text,uuid,timestamptz,timestamptz,numeric,numeric,text,uuid,integer,text,jsonb),
 security.amend_futures_with_parties(uuid,uuid,uuid,integer,uuid,uuid,text,uuid,timestamptz,timestamptz,timestamptz,numeric,numeric,text,text,text,uuid,integer,text,jsonb),
 security.book_futures_option(uuid,uuid,uuid,uuid,text,numeric,numeric,date,text,timestamptz,timestamptz,text,uuid,integer,text,jsonb) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.book_futures_with_parties(uuid,uuid,uuid,uuid,text,uuid,timestamptz,timestamptz,numeric,numeric,text,uuid,integer,text,jsonb),
 security.amend_futures_with_parties(uuid,uuid,uuid,integer,uuid,uuid,text,uuid,timestamptz,timestamptz,timestamptz,numeric,numeric,text,text,text,uuid,integer,text,jsonb),
 security.book_futures_option(uuid,uuid,uuid,uuid,text,numeric,numeric,date,text,timestamptz,timestamptz,text,uuid,integer,text,jsonb) TO openetrm_runtime;
COMMIT;
