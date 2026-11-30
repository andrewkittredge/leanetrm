-- D494: repair the published commission contract without rewriting 0441–0444.
-- Preserve accepted legacy receipts, explicit due parameters and exact-currency admission.
-- No determination, payment, command receipt or historical financial fact is rewritten.
BEGIN;
SET LOCAL lock_timeout='5s';
SET LOCAL statement_timeout='30s';
SET LOCAL search_path=pg_catalog;
SELECT pg_advisory_xact_lock(730849102);

-- Full definitions bind argument/result shapes, language, volatility, definer,
-- parallel/strict/leakproof flags and settings; ownership and complete ACLs are separate.
DO $guard$DECLARE target record;BEGIN
 FOR target IN SELECT * FROM(VALUES
  ('security.amend_futures_with_brokers(uuid,uuid,uuid,integer,uuid,uuid,text,uuid,timestamp with time zone,timestamp with time zone,timestamp with time zone,numeric,numeric,text,text,text,uuid,integer,text,jsonb,jsonb)','15d70c18e2807d719a53acd9152236dbe1af2c27239bceda430b2f1e3ffcf046',ARRAY['openetrm_runtime:EXECUTE:false','openetrm_security_owner:EXECUTE:false']::text[]),
  ('security.amend_futures_with_parties(uuid,uuid,uuid,integer,uuid,uuid,text,uuid,timestamp with time zone,timestamp with time zone,timestamp with time zone,numeric,numeric,text,text,text,uuid,integer,text,jsonb)','292fa9014a39662362a7188c2df6a336aaa729d22a68bd60dc6e5cff2207dcbf',ARRAY['openetrm_security_owner:EXECUTE:false']::text[]),
  ('security.book_futures_option(uuid,uuid,uuid,uuid,text,numeric,numeric,date,text,timestamp with time zone,timestamp with time zone,text,uuid,integer,text,jsonb)','d9d7c998ce892e38d65a316907b4b2e1d28b1292bfad77e7f71185156392d62e',ARRAY['openetrm_security_owner:EXECUTE:false']::text[]),
  ('security.book_futures_option_with_brokers(uuid,uuid,uuid,uuid,text,numeric,numeric,date,text,timestamp with time zone,timestamp with time zone,text,uuid,integer,text,jsonb,jsonb)','e50e05dafb050d8302a31a59595a6dcd1ddddb70b735cc9cf605cfea95f6fb42',ARRAY['openetrm_runtime:EXECUTE:false','openetrm_security_owner:EXECUTE:false']::text[]),
  ('security.book_futures_with_brokers(uuid,uuid,uuid,uuid,text,uuid,timestamp with time zone,timestamp with time zone,numeric,numeric,text,uuid,integer,text,jsonb,jsonb)','6bd61594998515253d19b8355137cd1489e69fbc2d254e131ca535a6a15d69ad',ARRAY['openetrm_runtime:EXECUTE:false','openetrm_security_owner:EXECUTE:false']::text[]),
  ('security.book_futures_with_parties(uuid,uuid,uuid,uuid,text,uuid,timestamp with time zone,timestamp with time zone,numeric,numeric,text,uuid,integer,text,jsonb)','792c1d33bad4f47969eaf0c951e0b43111c4b8dbd666aa57e2f1666018a2b336',ARRAY['openetrm_security_owner:EXECUTE:false']::text[]),
  ('security.determine_execution_commissions(uuid,uuid,uuid,text,jsonb)','344a99c0d77a7654dd94a7047783ae46572e8cb92247165fb42012b756c7a295',ARRAY['openetrm_runtime:EXECUTE:false','openetrm_security_owner:EXECUTE:false']::text[]),
  ('security.execution_commission_amount(trading.execution_commission_rows,numeric,text,numeric,numeric,numeric,text,date)','e34025e0a5a0121c158a7c45e2697ba7c28a8fd19a14a87a53c6f809a36e70b3',ARRAY['openetrm_security_owner:EXECUTE:false']::text[]),
  ('security.execution_commission_inputs(uuid,uuid)','3e337558460939152c7d8baef1908e72a61c987fc0cc1edf8f1b687c92f0b19a',ARRAY['openetrm_runtime:EXECUTE:false','openetrm_security_owner:EXECUTE:false']::text[]),
  ('security.execution_commission_settled(uuid,uuid,uuid,text)','ae210a75e894f9097ed793568e3c89fcf33f203fa3be8b532813d83b4b1a964f',ARRAY['openetrm_runtime:EXECUTE:false','openetrm_security_owner:EXECUTE:false']::text[]),
  ('security.execution_commission_state(uuid,uuid,integer)','fd7bf510eb6e15e128a561686e801e27e9833129b1945d387be5687683f3b575',ARRAY['openetrm_runtime:EXECUTE:false','openetrm_security_owner:EXECUTE:false']::text[]),
  ('security.execution_commission_writer(uuid,text)','ef54dcb0ba1aaafbad1bfe58566dd0f829be04c01e75f3a2a20b2b6eb5dd62b3',ARRAY['openetrm_security_owner:EXECUTE:false']::text[]),
  ('security.record_execution_brokers(uuid,uuid,text,jsonb)','a5bc0545e2ce0e95a48be3a6c6e0b56f98ccbf4505be100b59cbe963ded0fa49',ARRAY['openetrm_security_owner:EXECUTE:false']::text[]),
  ('security.require_execution_brokers(uuid,jsonb,timestamp with time zone)','12f71f31d5b797743f76b4fae68338888e6b7ee24c507cbb35e57acbd3dcad8b',ARRAY['openetrm_runtime:EXECUTE:false','openetrm_security_owner:EXECUTE:false']::text[]),
  ('security.save_execution_commission_row(uuid,uuid,jsonb)','e1977a31b05f6571ecc6fdadd2d2a4081a1330c63d16b48feea297a7a25eb134',ARRAY['openetrm_runtime:EXECUTE:false','openetrm_security_owner:EXECUTE:false']::text[])
 )v(signature,definition_hash,acl) LOOP
  IF NOT EXISTS(SELECT 1 FROM pg_proc p WHERE p.oid=to_regprocedure(target.signature)
   AND encode(sha256(convert_to(pg_get_functiondef(p.oid),'UTF8')),'hex')=target.definition_hash
   AND p.proowner='openetrm_security_owner'::regrole
   AND (SELECT array_agg(a.grantee::regrole::text||':'||a.privilege_type||':'||a.is_grantable::text ORDER BY a.grantee::regrole::text)
        FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner)))a)=target.acl
   AND NOT EXISTS(SELECT 1 FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner)))a WHERE a.grantor<>p.proowner))
  THEN RAISE EXCEPTION 'execution_commission_contract_upgrade: changed helper %',target.signature USING ERRCODE='55000';END IF;
 END LOOP;
 IF(SELECT count(*) FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace WHERE n.nspname='security'
  AND p.proname IN('book_futures_with_parties','amend_futures_with_parties','book_futures_option','book_futures_with_brokers',
   'amend_futures_with_brokers','book_futures_option_with_brokers','execution_commission_settled','determine_execution_commissions',
   'execution_commission_amount','execution_commission_writer','execution_commission_inputs','execution_commission_state',
   'require_execution_brokers','record_execution_brokers','save_execution_commission_row'))<>15
 THEN RAISE EXCEPTION 'execution_commission_contract_upgrade: changed helper inventory' USING ERRCODE='55000';END IF;
 IF EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
  WHERE n.nspname='security' AND p.proname IN('require_legacy_execution_replay','book_futures_before_execution_brokers',
   'amend_futures_before_execution_brokers','book_futures_option_before_execution_brokers'))
 THEN RAISE EXCEPTION 'execution_commission_contract_upgrade: replay name collision' USING ERRCODE='55000';END IF;
 IF NOT EXISTS(SELECT 1 FROM pg_class t JOIN pg_constraint c ON c.conrelid=t.oid
  WHERE t.oid='trading.execution_commission_rows'::regclass AND t.relowner='openetrm_security_owner'::regrole
   AND t.relrowsecurity AND t.relforcerowsecurity AND c.conname='execution_commission_rows_check1'
   AND c.contype='c' AND c.convalidated AND NOT c.connoinherit AND pg_get_constraintdef(c.oid,true)='CHECK (due_rule = ''trade_date_utc_v1''::text AND due_parameter IS NULL OR due_rule = ''next_month_day_utc_v1''::text AND due_parameter >= 1 AND due_parameter <= 28 OR due_rule = ''trade_date_plus_days_utc_v1''::text AND due_parameter >= 1 AND due_parameter <= 366)')
 THEN RAISE EXCEPTION 'execution_commission_contract_upgrade: changed due constraint' USING ERRCODE='55000';END IF;
END$guard$;

LOCK TABLE trading.execution_commission_rows IN ACCESS EXCLUSIVE MODE;
-- Unknown parameters, including retained/withdrawn revisions, require an explicit
-- correction outside this migration. Do not manufacture a date or repair a fact.
DO $rows$BEGIN
 IF EXISTS(SELECT 1 FROM trading.execution_commission_rows WHERE
  ((due_rule='trade_date_utc_v1' AND due_parameter IS NULL)
   OR(due_rule='next_month_day_utc_v1' AND due_parameter IS NOT NULL AND due_parameter BETWEEN 1 AND 28)
   OR(due_rule='trade_date_plus_days_utc_v1' AND due_parameter IS NOT NULL AND due_parameter BETWEEN 1 AND 366)) IS NOT TRUE)
 THEN RAISE EXCEPTION 'execution_commission_contract_upgrade: invalid retained due parameters' USING ERRCODE='55000';END IF;
END$rows$;

-- The writers were already patched and made private by 0441. Rename them once:
-- their original OIDs, bodies and owner-only privileges remain intact.
ALTER FUNCTION security.book_futures_with_parties(uuid,uuid,uuid,uuid,text,uuid,timestamp with time zone,timestamp with time zone,numeric,numeric,text,uuid,integer,text,jsonb) RENAME TO book_futures_before_execution_brokers;
ALTER FUNCTION security.amend_futures_with_parties(uuid,uuid,uuid,integer,uuid,uuid,text,uuid,timestamp with time zone,timestamp with time zone,timestamp with time zone,numeric,numeric,text,text,text,uuid,integer,text,jsonb) RENAME TO amend_futures_before_execution_brokers;
ALTER FUNCTION security.book_futures_option(uuid,uuid,uuid,uuid,text,numeric,numeric,date,text,timestamp with time zone,timestamp with time zone,text,uuid,integer,text,jsonb) RENAME TO book_futures_option_before_execution_brokers;

-- Broker-aware entry points keep their OIDs and call the private writers directly.
CREATE OR REPLACE FUNCTION security.book_futures_with_brokers(catalog uuid, operation uuid, book uuid, revision uuid, curve text, contract uuid, valuation timestamp with time zone, executed timestamp with time zone, lots numeric, execution numeric, implementation text, trader uuid, trader_revision integer, memo text, booking jsonb, brokers jsonb)
 RETURNS jsonb
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'pg_catalog'
AS $function$
DECLARE outcome jsonb;
BEGIN
 PERFORM security.require_execution_brokers(catalog,brokers,valuation);
 outcome=security.book_futures_before_execution_brokers(catalog,operation,book,revision,curve,contract,valuation,executed,lots,execution,implementation,trader,trader_revision,memo,booking);
 PERFORM security.record_execution_brokers(catalog,operation,'futures',brokers);
 RETURN outcome;
END$function$;
CREATE OR REPLACE FUNCTION security.amend_futures_with_brokers(catalog uuid, operation uuid, trade uuid, expected integer, book uuid, definition uuid, curve text, contract uuid, valuation timestamp with time zone, effective timestamp with time zone, executed timestamp with time zone, lots numeric, execution numeric, reason text, implementation text, convention text, trader uuid, trader_revision integer, memo text, booking jsonb, brokers jsonb)
 RETURNS jsonb
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'pg_catalog'
AS $function$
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
END$function$;
CREATE OR REPLACE FUNCTION security.book_futures_option_with_brokers(catalog uuid, operation uuid, book uuid, revision uuid, series text, lots numeric, premium numeric, payment date, style text, valuation timestamp with time zone, executed timestamp with time zone, convention text, trader uuid, trader_revision integer, memo text, booking jsonb, brokers jsonb)
 RETURNS jsonb
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'pg_catalog'
AS $function$
DECLARE outcome jsonb;
BEGIN
 PERFORM security.require_execution_brokers(catalog,brokers,valuation);
 outcome=security.book_futures_option_before_execution_brokers(catalog,operation,book,revision,series,lots,premium,payment,style,valuation,executed,convention,trader,trader_revision,memo,booking);
 PERFORM security.record_execution_brokers(catalog,operation,'futures_option',brokers);
 RETURN outcome;
END$function$;

-- Old public signatures now reconcile only accepted pre-broker commands.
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
ALTER FUNCTION security.book_futures_with_parties(uuid,uuid,uuid,uuid,text,uuid,timestamp with time zone,timestamp with time zone,numeric,numeric,text,uuid,integer,text,jsonb) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.amend_futures_with_parties(uuid,uuid,uuid,integer,uuid,uuid,text,uuid,timestamp with time zone,timestamp with time zone,timestamp with time zone,numeric,numeric,text,text,text,uuid,integer,text,jsonb) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.book_futures_option(uuid,uuid,uuid,uuid,text,numeric,numeric,date,text,timestamp with time zone,timestamp with time zone,text,uuid,integer,text,jsonb) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.require_legacy_execution_replay(uuid,uuid,text,boolean),
 security.book_futures_with_parties(uuid,uuid,uuid,uuid,text,uuid,timestamp with time zone,timestamp with time zone,numeric,numeric,text,uuid,integer,text,jsonb),
 security.amend_futures_with_parties(uuid,uuid,uuid,integer,uuid,uuid,text,uuid,timestamp with time zone,timestamp with time zone,timestamp with time zone,numeric,numeric,text,text,text,uuid,integer,text,jsonb),
 security.book_futures_option(uuid,uuid,uuid,uuid,text,numeric,numeric,date,text,timestamp with time zone,timestamp with time zone,text,uuid,integer,text,jsonb) FROM PUBLIC,openetrm_runtime;
GRANT EXECUTE ON FUNCTION security.book_futures_with_parties(uuid,uuid,uuid,uuid,text,uuid,timestamp with time zone,timestamp with time zone,numeric,numeric,text,uuid,integer,text,jsonb),
 security.amend_futures_with_parties(uuid,uuid,uuid,integer,uuid,uuid,text,uuid,timestamp with time zone,timestamp with time zone,timestamp with time zone,numeric,numeric,text,text,text,uuid,integer,text,jsonb),
 security.book_futures_option(uuid,uuid,uuid,uuid,text,numeric,numeric,date,text,timestamp with time zone,timestamp with time zone,text,uuid,integer,text,jsonb) TO openetrm_runtime;

-- Recorded outcomes precede current-head reads; every retry rechecks current authority.
CREATE OR REPLACE FUNCTION security.execution_commission_settled(catalog uuid,operation uuid,trade uuid,origin text) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE c security.request_contexts;receipt settlement_data.execution_commission_requests;facts jsonb;result jsonb;
BEGIN
 IF origin NOT IN('booking','amendment','determination') OR operation IS NULL THEN RAISE EXCEPTION 'commission_determination' USING ERRCODE='P0001';END IF;
 IF origin='determination' THEN
  IF security.execution_commission_writer(catalog,'AmendTrade') IS NOT TRUE THEN RAISE EXCEPTION 'commission_denied' USING ERRCODE='42501';END IF;
  PERFORM pg_advisory_xact_lock(730849102);
  IF security.execution_commission_writer(catalog,'AmendTrade') IS NOT TRUE THEN RAISE EXCEPTION 'commission_denied' USING ERRCODE='42501';END IF;
  SELECT * INTO c FROM security.request_contexts WHERE backend_pid=pg_backend_pid() AND transaction_id=pg_current_xact_id_if_assigned() AND runtime_login=session_user;
  SELECT * INTO receipt FROM settlement_data.execution_commission_requests r WHERE(r.catalog_id,r.actor_id,r.operation_id)=(catalog,c.actor_id,operation);
  IF FOUND THEN
   IF receipt.command_hash<>sha256(convert_to(jsonb_build_object('trade',trade,'origin',origin)::text,'UTF8'))
   THEN RAISE EXCEPTION 'commission_request_conflict' USING ERRCODE='P0001';END IF;
   RETURN receipt.outcome;
  END IF;
 END IF;
 facts=security.execution_commission_inputs(catalog,trade);
 IF facts IS NULL THEN RAISE EXCEPTION 'commission_determination' USING ERRCODE='P0001';END IF;
 IF origin<>'determination' AND(facts->>'fresh')::boolean IS NOT TRUE THEN
  RETURN security.execution_commission_state(catalog,trade,(facts->>'revision')::integer);
 END IF;
 IF(facts->>'eventBooked')::boolean OR NOT(facts->>'brokersRecorded')::boolean THEN
  result=security.execution_commission_state(catalog,trade,(facts->>'revision')::integer);
  IF origin='determination' THEN
   INSERT INTO settlement_data.execution_commission_requests VALUES(catalog,c.actor_id,operation,
    sha256(convert_to(jsonb_build_object('trade',trade,'origin',origin)::text,'UTF8')),result);
   IF security.execution_commission_writer(catalog,'AmendTrade') IS NOT TRUE THEN RAISE EXCEPTION 'commission_denied' USING ERRCODE='42501';END IF;
  END IF;
  RETURN result;
 END IF;
 RETURN NULL;
END$$;

CREATE OR REPLACE FUNCTION security.determine_execution_commissions(catalog uuid,operation uuid,trade uuid,origin text,managed jsonb) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE c security.request_contexts;request_hash bytea;settled jsonb;facts jsonb;applied text;publication integer;commission text;
 broker uuid;chosen trading.execution_commission_rows;covering integer;native jsonb;supplied jsonb;
 prior settlement_data.execution_commission_determinations;latest settlement_data.execution_commission_determinations;
 cash_binding uuid;cash_instrument uuid;cash_book uuid;lots numeric;effective timestamptz;result jsonb;retained boolean;
BEGIN
 IF origin NOT IN('booking','amendment','determination') OR operation IS NULL OR managed IS NULL OR jsonb_typeof(managed)<>'array'
 THEN RAISE EXCEPTION 'commission_determination' USING ERRCODE='P0001';END IF;
 SELECT * INTO c FROM security.request_contexts WHERE backend_pid=pg_backend_pid() AND transaction_id=pg_current_xact_id_if_assigned() AND runtime_login=session_user;
 IF c.actor_id IS NULL THEN RAISE EXCEPTION 'commission_denied' USING ERRCODE='42501';END IF;
 IF c.market_context_id IS NOT NULL THEN RAISE EXCEPTION 'historical_read_only' USING ERRCODE='P0001';END IF;
 PERFORM pg_advisory_xact_lock(730849102);
 retained=origin='determination' AND EXISTS(SELECT 1 FROM settlement_data.execution_commission_requests r
  WHERE(r.catalog_id,r.actor_id,r.operation_id)=(catalog,c.actor_id,operation));
 -- A retry keeps its first outcome; a new no-op accepts no invented managed fee.
 settled=security.execution_commission_settled(catalog,operation,trade,origin);
 IF settled IS NOT NULL THEN
  IF NOT retained AND jsonb_array_length(managed)<>0 AND(SELECT bool_or(x->>'reason' IN('event_booked_future','no_broker_recorded'))
   FROM jsonb_array_elements(settled->'commissions')x) THEN RAISE EXCEPTION 'commission_determination' USING ERRCODE='P0001';END IF;
  RETURN settled;
 END IF;
 facts=security.execution_commission_inputs(catalog,trade);
 -- What the operation is follows from the revision, not from the caller: revision one is a booking, a later one an
 -- amendment, and a Determine determines the current head.
 applied=CASE WHEN origin='determination' THEN 'determination' WHEN(facts->>'revision')::integer=1 THEN 'booking' ELSE 'amendment' END;
 IF NOT security.execution_commission_writer(catalog,CASE applied WHEN 'booking' THEN 'BookTrade' ELSE 'AmendTrade' END)
 THEN RAISE EXCEPTION 'commission_denied' USING ERRCODE='42501';END IF;
 request_hash=sha256(convert_to(jsonb_build_object('trade',trade,'origin',origin)::text,'UTF8'));
 effective=(facts->>'effectiveAt')::timestamptz;lots=(facts->>'lots')::numeric;
 IF applied<>'determination' THEN publication=(facts->>'publicationOrder')::integer;END IF;
 -- Every earlier revision's determined fee that is not yet reversed is reversed, in its own book, at its own payment date.
 FOR prior IN SELECT d.* FROM settlement_data.execution_commission_determinations d
  WHERE(d.catalog_id,d.trade_id,d.entry,d.status)=(catalog,trade,'determination','determined') AND d.revision<(facts->>'revision')::integer
   AND NOT EXISTS(SELECT 1 FROM settlement_data.execution_commission_determinations x WHERE(x.catalog_id,x.reverses_id)=(catalog,d.id))
  ORDER BY d.publication_order
 LOOP
  IF publication IS NULL THEN publication=desk.publication(catalog);END IF;
  cash_binding=NULL;
  IF prior.amount<>0 THEN
   SELECT m.instrument_id,m.book_id INTO cash_instrument,cash_book FROM trading.cash_payment_memberships m
    WHERE(m.catalog_id,m.trade_id,m.binding_id)=(catalog,trade,prior.cash_binding_id);
   cash_binding=gen_random_uuid();
   INSERT INTO trading.cash_payment_memberships VALUES(catalog,trade,cash_binding,cash_instrument,cash_book,publication,effective);
  END IF;
  INSERT INTO settlement_data.execution_commission_determinations(catalog_id,id,trade_id,revision,product,kind,entry,status,row_id,row_revision,reverses_id,
   exact_amount,amount,payment_date,cash_binding_id,origin,actor_id,publication_order,effective_at)
  VALUES(catalog,gen_random_uuid(),trade,(facts->>'revision')::integer,prior.product,prior.kind,'reversal','determined',prior.row_id,prior.row_revision,prior.id,
   -prior.exact_amount,-prior.amount,prior.payment_date,cash_binding,applied,c.actor_id,publication,effective);
 END LOOP;
 FOREACH commission IN ARRAY ARRAY['clearing_commission','execution_commission'] LOOP
  broker=CASE commission WHEN 'clearing_commission' THEN(facts->>'clearingBrokerId')::uuid ELSE(facts->>'executingBrokerId')::uuid END;
  supplied=(SELECT m FROM jsonb_array_elements(managed)m WHERE m->>'kind'=commission);
  IF broker IS NULL THEN
   IF supplied IS NOT NULL THEN RAISE EXCEPTION 'commission_determination' USING ERRCODE='P0001';END IF;
   CONTINUE;
  END IF;
  latest=NULL;
  SELECT d.* INTO latest FROM settlement_data.execution_commission_determinations d
   WHERE(d.catalog_id,d.trade_id,d.revision,d.kind,d.entry)=(catalog,trade,(facts->>'revision')::integer,commission,'determination')
   ORDER BY d.publication_order DESC LIMIT 1;
  -- A determined fee stays as it is.
  IF latest.status='determined' THEN CONTINUE;END IF;
  SELECT count(*) INTO covering FROM(SELECT DISTINCT ON(r.id) r.* FROM trading.execution_commission_rows r
   WHERE(r.catalog_id,r.kind,r.broker_id,r.product,r.reference_catalog_id,r.product_code)
    =(catalog,commission,broker,facts->>'product',(facts->>'referenceCatalogId')::uuid,facts->>'productCode')
   ORDER BY r.id,r.revision DESC)h WHERE h.status='active' AND h.valid_from<=(facts->>'tradeDate')::date AND(h.valid_to IS NULL OR(facts->>'tradeDate')::date<h.valid_to);
  IF covering>1 THEN RAISE EXCEPTION 'commission_schedule_ambiguous' USING ERRCODE='P0001';END IF;
  chosen=NULL;
  SELECT h.* INTO chosen FROM(SELECT DISTINCT ON(r.id) r.* FROM trading.execution_commission_rows r
   WHERE(r.catalog_id,r.kind,r.broker_id,r.product,r.reference_catalog_id,r.product_code)
    =(catalog,commission,broker,facts->>'product',(facts->>'referenceCatalogId')::uuid,facts->>'productCode')
   ORDER BY r.id,r.revision DESC)h WHERE h.status='active' AND h.valid_from<=(facts->>'tradeDate')::date AND(h.valid_to IS NULL OR(facts->>'tradeDate')::date<h.valid_to);
  native=CASE WHEN chosen.id IS NULL THEN jsonb_build_object('status','unassessed','reason','no_schedule_row')
    WHEN chosen.basis='per_notional_v1' AND((facts->>'referenceCatalogId')::uuid,(facts->>'referenceRevisionId')::uuid,facts->>'currency')
     IS DISTINCT FROM(chosen.reference_catalog_id,chosen.reference_revision_id,chosen.currency_code)
    THEN jsonb_build_object('status','unassessed','reason','notional_unavailable')
   ELSE security.execution_commission_amount(chosen,lots,facts->>'positionEffect',(facts->>'lotQuantity')::numeric,(facts->>'executionPrice')::numeric,
    (facts->>'multiplier')::numeric,facts->>'currency',(facts->>'tradeDate')::date) END;
  -- Only a determined fee cites the row it was determined under.
  IF native->>'status'='determined' THEN native=native||jsonb_build_object('rowId',chosen.id,'rowRevision',chosen.revision);END IF;
  -- The managed result must be this result exactly.
  IF supplied IS NULL OR supplied->>'status' IS DISTINCT FROM native->>'status' OR supplied->>'reason' IS DISTINCT FROM native->>'reason'
   OR(supplied->>'rowId')::uuid IS DISTINCT FROM(native->>'rowId')::uuid OR(supplied->>'rowRevision')::integer IS DISTINCT FROM(native->>'rowRevision')::integer
   OR(supplied->>'exactAmount')::numeric IS DISTINCT FROM(native->>'exactAmount')::numeric OR(supplied->>'amount')::numeric IS DISTINCT FROM(native->>'amount')::numeric
   OR(supplied->>'paymentDate')::date IS DISTINCT FROM(native->>'paymentDate')::date
  THEN RAISE EXCEPTION 'commission_determination' USING ERRCODE='P0001';END IF;
  -- Determining again while still unassessed for the same reason records nothing new.
  IF native->>'status'='unassessed' AND latest.status='unassessed' AND latest.reason=native->>'reason' THEN CONTINUE;END IF;
  IF publication IS NULL THEN publication=desk.publication(catalog);END IF;
  cash_binding=NULL;
  IF native->>'status'='determined' AND(native->>'amount')::numeric<>0 THEN
   cash_instrument=security.cash_payment_instrument_id(chosen.reference_catalog_id,chosen.reference_revision_id,chosen.currency_code,(native->>'paymentDate')::date);
   IF NOT EXISTS(SELECT 1 FROM trading.cash_payment_instruments i WHERE(i.catalog_id,i.instrument_id)=(catalog,cash_instrument)) THEN
    -- A currency and payment date identify a reusable cash definition with no business start, as margin cash does.
    INSERT INTO trading.instruments VALUES(catalog,cash_instrument,publication,TIMESTAMPTZ '0001-01-01 00:00:00+00');
    INSERT INTO trading.cash_payment_instruments(catalog_id,instrument_id,reference_catalog_id,reference_revision_id,currency_code,payment_date,payment_at,publication_order,effective_at)
    VALUES(catalog,cash_instrument,chosen.reference_catalog_id,chosen.reference_revision_id,chosen.currency_code,(native->>'paymentDate')::date,NULL,publication,TIMESTAMPTZ '0001-01-01 00:00:00+00');
   END IF;
   cash_binding=gen_random_uuid();
   INSERT INTO trading.cash_payment_memberships VALUES(catalog,trade,cash_binding,cash_instrument,(facts->>'bookId')::uuid,publication,effective);
  END IF;
  INSERT INTO settlement_data.execution_commission_determinations(catalog_id,id,trade_id,revision,product,kind,entry,status,reason,row_id,row_revision,
   lots,position_effect,lot_quantity,execution_price,multiplier,exact_amount,amount,payment_date,cash_binding_id,origin,actor_id,publication_order,effective_at)
  VALUES(catalog,gen_random_uuid(),trade,(facts->>'revision')::integer,facts->>'product',commission,'determination',native->>'status',native->>'reason',
   (native->>'rowId')::uuid,(native->>'rowRevision')::integer,lots,facts->>'positionEffect',
   CASE WHEN chosen.basis='per_notional_v1' THEN(facts->>'lotQuantity')::numeric END,CASE WHEN chosen.basis='per_notional_v1' THEN(facts->>'executionPrice')::numeric END,
   CASE WHEN chosen.basis='per_notional_v1' THEN(facts->>'multiplier')::numeric END,
   (native->>'exactAmount')::numeric,(native->>'amount')::numeric,(native->>'paymentDate')::date,cash_binding,applied,c.actor_id,publication,effective);
 END LOOP;
 IF EXISTS(SELECT 1 FROM jsonb_array_elements(managed)m WHERE m->>'kind' NOT IN('clearing_commission','execution_commission'))
 THEN RAISE EXCEPTION 'commission_determination' USING ERRCODE='P0001';END IF;
 result=security.execution_commission_state(catalog,trade,(facts->>'revision')::integer);
 IF origin='determination' THEN INSERT INTO settlement_data.execution_commission_requests VALUES(catalog,c.actor_id,operation,request_hash,result);END IF;
 IF NOT security.execution_commission_writer(catalog,CASE applied WHEN 'booking' THEN 'BookTrade' ELSE 'AmendTrade' END)
 THEN RAISE EXCEPTION 'commission_denied' USING ERRCODE='42501';END IF;
 RETURN result;
END$$;

-- Keep the existing amount helper and its OID; its sole caller now checks the
-- complete currency reference before invoking the unchanged scalar calculation.
ALTER TABLE trading.execution_commission_rows DROP CONSTRAINT execution_commission_rows_check1,
 ADD CONSTRAINT execution_commission_rows_check1 CHECK(
  (due_rule='trade_date_utc_v1' AND due_parameter IS NULL)
  OR(due_rule='next_month_day_utc_v1' AND due_parameter IS NOT NULL AND due_parameter BETWEEN 1 AND 28)
  OR(due_rule='trade_date_plus_days_utc_v1' AND due_parameter IS NOT NULL AND due_parameter BETWEEN 1 AND 366));

-- New replay entry points expose no privilege beyond their declared runtime use.
DO $acl$DECLARE target record;BEGIN
 FOR target IN SELECT p.* FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
  WHERE n.nspname='security' AND p.proname IN('require_legacy_execution_replay','book_futures_with_parties',
   'amend_futures_with_parties','book_futures_option') LOOP
  IF target.proowner<>'openetrm_security_owner'::regrole OR
   (SELECT array_agg(a.grantee::regrole::text||':'||a.privilege_type||':'||a.is_grantable::text ORDER BY a.grantee::regrole::text)
    FROM aclexplode(coalesce(target.proacl,acldefault('f',target.proowner)))a)
    IS DISTINCT FROM (CASE WHEN target.proname='require_legacy_execution_replay' THEN ARRAY['openetrm_security_owner:EXECUTE:false']
      ELSE ARRAY['openetrm_runtime:EXECUTE:false','openetrm_security_owner:EXECUTE:false'] END)
  THEN RAISE EXCEPTION 'execution_commission_contract_upgrade: unexpected replay privileges' USING ERRCODE='55000';END IF;
 END LOOP;
END$acl$;
COMMIT;
