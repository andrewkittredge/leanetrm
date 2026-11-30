-- Explicit agreement-owned payment netting. Native trade cash remains allocation attribution.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch WHERE id=true FOR UPDATE;
INSERT INTO security.permissions VALUES('ManageNettingAgreements'),('RecordNetSettlements');
INSERT INTO security.roles VALUES(gen_random_uuid(),'netting_agreement_admin','Netting agreement setup'),(gen_random_uuid(),'netting_operator','Net settlement operations');
-- Human trade readers retain the mixed-book read prerequisites selected by D444/D460.
INSERT INTO security.role_permissions SELECT id,p FROM security.roles CROSS JOIN unnest(ARRAY['ReadMarketData','ReadTrades','AmendTrade','ReadPhysical','ReadRecInventory','ReadGasOwnedHoldings','ManageNettingAgreements'])p WHERE code='netting_agreement_admin';
INSERT INTO security.role_permissions SELECT id,p FROM security.roles CROSS JOIN unnest(ARRAY['ReadMarketData','ReadTrades','AmendTrade','ReadPhysical','ReadRecInventory','ReadGasOwnedHoldings','RecordNetSettlements'])p WHERE code='netting_operator';
-- Roles are opt-in; no existing principal receives these capabilities.
ALTER TABLE security.request_contexts ADD COLUMN netting_catalog_id uuid,ADD COLUMN netting_operation_id uuid,ADD COLUMN netting_permission text,ADD COLUMN netting_until timestamptz,ADD COLUMN netting_check_source boolean;
CREATE TABLE settlement_data.netting_sources(
 catalog_id uuid NOT NULL,id uuid NOT NULL,code text NOT NULL CHECK(length(btrim(code)) BETWEEN 1 AND 100),name text NOT NULL CHECK(length(btrim(name)) BETWEEN 1 AND 120),
 legal_entity_id uuid NOT NULL,legal_entity_revision integer NOT NULL,publication_order integer NOT NULL,
 PRIMARY KEY(catalog_id,id),UNIQUE(catalog_id,code),
 FOREIGN KEY(catalog_id,legal_entity_id,legal_entity_revision) REFERENCES trading.legal_entities(catalog_id,id,revision),
 FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order));
CREATE TABLE settlement_data.netting_agreements(
 catalog_id uuid NOT NULL,id uuid NOT NULL,revision integer NOT NULL CHECK(revision>0),
 source_id uuid NOT NULL,FOREIGN KEY(catalog_id,source_id) REFERENCES settlement_data.netting_sources,
 name text NOT NULL CHECK(length(btrim(name)) BETWEEN 1 AND 120),evidence text NOT NULL CHECK(length(btrim(evidence)) BETWEEN 1 AND 500),
 legal_entity_id uuid NOT NULL,legal_entity_revision integer NOT NULL,counterparty_id uuid NOT NULL,counterparty_revision integer NOT NULL,
 from_at ref_data.instant NOT NULL,until_at ref_data.instant NOT NULL,CHECK(from_at<until_at),active boolean NOT NULL,
 policy text NOT NULL CHECK(policy='explicit_cross_trade_swap_net_v1'),publication_order integer NOT NULL,
 PRIMARY KEY(catalog_id,id,revision),
 FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order));
CREATE TABLE settlement_data.netting_members(
 catalog_id uuid NOT NULL,agreement_id uuid NOT NULL,agreement_revision integer NOT NULL,trade_id uuid NOT NULL,trade_revision integer NOT NULL,
 PRIMARY KEY(catalog_id,agreement_id,agreement_revision,trade_id),
 FOREIGN KEY(catalog_id,agreement_id,agreement_revision) REFERENCES settlement_data.netting_agreements,
 FOREIGN KEY(catalog_id,trade_id,trade_revision) REFERENCES trading.swap_trade_revisions(catalog_id,trade_id,revision));
CREATE TABLE settlement_data.netting_payments(
 catalog_id uuid NOT NULL,id uuid NOT NULL,agreement_id uuid NOT NULL,agreement_revision integer NOT NULL,
 source_id uuid NOT NULL,FOREIGN KEY(catalog_id,source_id) REFERENCES settlement_data.netting_sources,
 source_reference text NOT NULL CHECK(length(btrim(source_reference)) BETWEEN 1 AND 200),observed_at ref_data.instant NOT NULL,
 amount ref_data.exact_number NOT NULL,reference_catalog_id uuid NOT NULL,reference_revision_id uuid NOT NULL,currency_code ref_data.code NOT NULL,
 publication_order integer NOT NULL,PRIMARY KEY(catalog_id,id),UNIQUE(catalog_id,source_id,source_reference,observed_at),
 FOREIGN KEY(catalog_id,agreement_id,agreement_revision) REFERENCES settlement_data.netting_agreements,
 FOREIGN KEY(reference_catalog_id,reference_revision_id,currency_code) REFERENCES ref_data.currencies(catalog_id,revision_id,code),
 FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order));
CREATE TABLE settlement_data.netting_events(
 catalog_id uuid NOT NULL,payment_id uuid NOT NULL,revision integer NOT NULL CHECK(revision>0),kind text NOT NULL CHECK(kind IN('record','amend','reverse')),
 effective_at ref_data.instant NOT NULL,evidence text NOT NULL CHECK(length(btrim(evidence)) BETWEEN 1 AND 500),publication_order integer NOT NULL,
 PRIMARY KEY(catalog_id,payment_id,revision),FOREIGN KEY(catalog_id,payment_id) REFERENCES settlement_data.netting_payments,
 FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order));
CREATE TABLE settlement_data.netting_lines(
 catalog_id uuid NOT NULL,payment_id uuid NOT NULL,revision integer NOT NULL,trade_id uuid NOT NULL,determination_id uuid NOT NULL,
 amount ref_data.exact_number NOT NULL CHECK(amount<>0),PRIMARY KEY(catalog_id,payment_id,revision,determination_id),
 FOREIGN KEY(catalog_id,payment_id,revision) REFERENCES settlement_data.netting_events,
 FOREIGN KEY(catalog_id,determination_id,trade_id) REFERENCES settlement_data.swap_determinations(catalog_id,id,trade_id));
CREATE TABLE settlement_data.netting_attributions(
 catalog_id uuid NOT NULL,payment_id uuid NOT NULL,revision integer NOT NULL,trade_id uuid NOT NULL,child_id uuid NOT NULL,
 PRIMARY KEY(catalog_id,child_id),UNIQUE(catalog_id,payment_id,revision,trade_id),
 FOREIGN KEY(catalog_id,payment_id,revision) REFERENCES settlement_data.netting_events,
 FOREIGN KEY(catalog_id,child_id,trade_id) REFERENCES settlement_data.swap_cash_payments(catalog_id,id,trade_id));
CREATE TABLE settlement_data.netting_commands(
 catalog_id uuid NOT NULL,operation_id uuid NOT NULL,actor_id uuid NOT NULL REFERENCES security.principals(id),permission text NOT NULL REFERENCES security.permissions(code),
 agreement_id uuid NOT NULL,agreement_revision integer NOT NULL,request jsonb NOT NULL CHECK(pg_column_size(request)<=65536),outcome jsonb NOT NULL,
 PRIMARY KEY(catalog_id,operation_id),FOREIGN KEY(catalog_id,agreement_id,agreement_revision) REFERENCES settlement_data.netting_agreements);
DO $$DECLARE t text;BEGIN
 FOREACH t IN ARRAY ARRAY['netting_sources','netting_agreements','netting_members','netting_payments','netting_events','netting_lines','netting_attributions','netting_commands'] LOOP
  EXECUTE format('ALTER TABLE settlement_data.%I ENABLE ROW LEVEL SECURITY',t);
  EXECUTE format('ALTER TABLE settlement_data.%I FORCE ROW LEVEL SECURITY',t);
  EXECUTE format('CREATE POLICY owner_access ON settlement_data.%I TO openetrm_security_owner USING(true) WITH CHECK(true)',t);
  EXECUTE format('GRANT SELECT,INSERT ON settlement_data.%I TO openetrm_security_owner',t);
  EXECUTE format('CREATE TRIGGER immutable_record BEFORE UPDATE OR DELETE ON settlement_data.%I FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt()',t);
 END LOOP;
END$$;
ALTER TABLE settlement_data.swap_payment_allocations DROP CONSTRAINT swap_payment_allocations_allocation_policy_check;
ALTER TABLE settlement_data.swap_payment_allocations ADD CHECK(allocation_policy IN('explicit_swap_contribution_allocation_v1','explicit_same_due_swap_net_v1','explicit_cross_trade_swap_net_v1'));

CREATE FUNCTION settlement_data.cross_net_trade(catalog uuid,trade uuid,revision integer) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE h trading.swap_trade_revisions;BEGIN
 PERFORM settlement_data.require_swap_authority(catalog,false);
 SELECT * INTO h FROM trading.swap_trade_revisions r WHERE(r.catalog_id,r.trade_id,r.revision)=(catalog,trade,cross_net_trade.revision);
 IF h.trade_id IS NULL OR (NOT security.current_write_context() AND NOT security.trading_visible(catalog,h.publication_order,h.effective_at))
 THEN RAISE EXCEPTION 'netting_unavailable' USING ERRCODE='42501';END IF;
 PERFORM settlement_data.require_swap_reference(catalog,trade);
 PERFORM security.require_swap_metadata_references(catalog,h.instrument_id);
 IF h.legal_entity_id IS NULL OR h.counterparty_id IS NULL THEN RAISE EXCEPTION 'netting_parties_required';END IF;
 RETURN to_jsonb(h);
END$$;
CREATE FUNCTION settlement_data.cross_net_require(catalog uuid,agreement uuid,revision integer) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE m record;BEGIN
 PERFORM settlement_data.require_swap_authority(catalog,false);
 IF NOT EXISTS(SELECT 1 FROM settlement_data.netting_agreements a WHERE(a.catalog_id,a.id,a.revision)=(catalog,agreement,cross_net_require.revision))
 THEN RAISE EXCEPTION 'netting_unavailable' USING ERRCODE='42501';END IF;
 FOR m IN SELECT * FROM settlement_data.netting_members n WHERE(n.catalog_id,n.agreement_id,n.agreement_revision)=(catalog,agreement,cross_net_require.revision) LOOP
  PERFORM settlement_data.cross_net_trade(catalog,m.trade_id,m.trade_revision);
 END LOOP;
END$$;
CREATE FUNCTION settlement_data.cross_net_status(catalog uuid,operation uuid,body jsonb,until_at timestamptz) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE c settlement_data.netting_commands;actor uuid;BEGIN
 PERFORM lifecycle.require_read(catalog,until_at);PERFORM pg_advisory_xact_lock(730849102);
 SELECT * INTO c FROM settlement_data.netting_commands r WHERE(r.catalog_id,r.operation_id)=(catalog,operation);
 IF c.operation_id IS NULL THEN PERFORM lifecycle.require_read(catalog,until_at);RETURN NULL;END IF;
 actor=lifecycle.require_authority(catalog,c.permission,until_at);
 IF c.actor_id<>actor THEN RAISE EXCEPTION 'netting_unavailable' USING ERRCODE='42501';END IF;
 IF body IS NOT NULL AND body<>c.request THEN RAISE EXCEPTION 'netting_request_conflict';END IF;
 PERFORM settlement_data.cross_net_require(catalog,c.agreement_id,c.agreement_revision);
 RETURN c.outcome;
END$$;
CREATE FUNCTION settlement_data.cross_net_finish(catalog uuid,operation uuid,body jsonb,permission text,until_at timestamptz) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 PERFORM lifecycle.require_authority(catalog,permission,until_at);PERFORM lifecycle.require_authority(catalog,'AmendTrade',until_at);
 IF settlement_data.cross_net_status(catalog,operation,body,until_at) IS NULL THEN RAISE EXCEPTION 'netting_missing_outcome';END IF;
END$$;
CREATE FUNCTION settlement_data.cross_net_directory(catalog uuid) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE result jsonb='[]';a record;BEGIN
 PERFORM settlement_data.require_swap_authority(catalog,false);
 FOR a IN SELECT DISTINCT ON(n.id)n.* FROM settlement_data.netting_agreements n
 WHERE n.catalog_id=catalog AND security.trading_visible(catalog,n.publication_order,n.from_at) ORDER BY n.id,n.revision DESC LOOP
  PERFORM settlement_data.cross_net_require(catalog,a.id,a.revision);result=result||jsonb_build_array(to_jsonb(a));
 END LOOP;
 RETURN jsonb_build_object('sources',coalesce((SELECT jsonb_agg(to_jsonb(s)) FROM settlement_data.netting_sources s WHERE s.catalog_id=catalog AND security.trading_visible(catalog,s.publication_order,TIMESTAMPTZ '0001-01-01Z')),'[]'::jsonb),'agreements',result,'trades',coalesce((SELECT jsonb_agg(to_jsonb(t)) FROM(
 SELECT DISTINCT ON(r.trade_id) r.trade_id,r.revision,r.book_id,r.legal_entity_id,r.legal_entity_revision,r.counterparty_id,r.counterparty_revision,
 tr.reference_number,b.name book_name FROM trading.swap_trade_revisions r JOIN trading.trade_references tr ON(tr.catalog_id,tr.trade_id)=(r.catalog_id,r.trade_id)
 JOIN trading.books b ON(b.catalog_id,b.id)=(r.catalog_id,r.book_id)
 WHERE r.catalog_id=catalog AND security.trading_visible(catalog,r.publication_order,r.effective_at) ORDER BY r.trade_id,r.revision DESC)t),'[]'::jsonb));
END$$;
CREATE FUNCTION settlement_data.cross_net_read(catalog uuid,agreement uuid,revision integer) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE a settlement_data.netting_agreements;members jsonb='[]';m record;BEGIN
 PERFORM settlement_data.cross_net_require(catalog,agreement,cross_net_read.revision);
 SELECT * INTO a FROM settlement_data.netting_agreements n WHERE(n.catalog_id,n.id,n.revision)=(catalog,agreement,cross_net_read.revision);
 IF NOT security.trading_visible(catalog,a.publication_order,a.from_at) THEN RAISE EXCEPTION 'netting_unavailable';END IF;
 FOR m IN SELECT DISTINCT p.agreement_revision FROM settlement_data.netting_payments p WHERE(p.catalog_id,p.agreement_id)=(catalog,agreement) AND security.trading_visible(catalog,p.publication_order,p.observed_at) LOOP
 PERFORM settlement_data.cross_net_require(catalog,agreement,m.agreement_revision);END LOOP;
 FOR m IN SELECT * FROM settlement_data.netting_members n WHERE(n.catalog_id,n.agreement_id,n.agreement_revision)=(catalog,agreement,cross_net_read.revision) ORDER BY n.trade_id LOOP
  members=members||jsonb_build_array(jsonb_build_object('tradeId',m.trade_id,'tradeRevision',m.trade_revision,'head',settlement_data.cross_net_trade(catalog,m.trade_id,(SELECT max(r.revision) FROM trading.swap_trade_revisions r WHERE(r.catalog_id,r.trade_id)=(catalog,m.trade_id) AND security.trading_visible(catalog,r.publication_order,r.effective_at))),'origins',(SELECT jsonb_agg(to_jsonb(r) ORDER BY r.revision) FROM trading.swap_trade_revisions r WHERE(r.catalog_id,r.trade_id)=(catalog,m.trade_id) AND security.trading_visible(catalog,r.publication_order,r.effective_at)),'state',settlement_data.swap_state(catalog,m.trade_id)));
 END LOOP;
 RETURN jsonb_build_object('agreement',to_jsonb(a),'members',members,'payments',coalesce((SELECT jsonb_agg(to_jsonb(p)||jsonb_build_object(
 'events',coalesce((SELECT jsonb_agg(to_jsonb(e)||jsonb_build_object('lines',coalesce((SELECT jsonb_agg(to_jsonb(l) ORDER BY l.trade_id,l.determination_id) FROM settlement_data.netting_lines l WHERE(l.catalog_id,l.payment_id,l.revision)=(catalog,e.payment_id,e.revision)),'[]'::jsonb)) ORDER BY e.revision)
 FROM settlement_data.netting_events e WHERE(e.catalog_id,e.payment_id)=(catalog,p.id) AND security.trading_visible(catalog,e.publication_order,e.effective_at)),'[]'::jsonb)) ORDER BY p.observed_at,p.id)
 FROM settlement_data.netting_payments p WHERE(p.catalog_id,p.agreement_id)=(catalog,agreement) AND security.trading_visible(catalog,p.publication_order,p.observed_at)),'[]'::jsonb));
END$$;
-- Read-side semantic acknowledgement before current-head eligibility checks.
CREATE FUNCTION settlement_data.cross_net_agreement_ack(catalog uuid,detail jsonb) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE a settlement_data.netting_agreements;BEGIN
 PERFORM settlement_data.require_swap_authority(catalog,false);
 SELECT n.* INTO a FROM settlement_data.netting_agreements n JOIN settlement_data.netting_sources s ON(s.catalog_id,s.id)=(n.catalog_id,n.source_id)
 WHERE(n.catalog_id,n.id)=(catalog,(detail->>'agreementId')::uuid) AND security.trading_visible(catalog,n.publication_order,n.from_at)
 AND(n.source_id,n.name,n.evidence,n.from_at,n.until_at,n.active,n.policy,s.code,s.name) IS NOT DISTINCT FROM
 ((detail->>'sourceId')::uuid,btrim(detail->>'name'),btrim(detail->>'evidence'),settlement_data.futures_margin_utc_instant(detail->>'fromAt'),settlement_data.futures_margin_utc_instant(detail->>'untilAt'),(detail->>'active')::boolean,detail->>'policy',btrim(detail->>'sourceCode'),btrim(detail->>'sourceName'))
 AND NOT EXISTS((SELECT m.trade_id,m.trade_revision FROM settlement_data.netting_members m WHERE(m.catalog_id,m.agreement_id,m.agreement_revision)=(catalog,n.id,n.revision)
 EXCEPT SELECT x."tradeId",x.revision FROM jsonb_to_recordset(detail->'members')x("tradeId" uuid,revision integer)) UNION ALL
 (SELECT x."tradeId",x.revision FROM jsonb_to_recordset(detail->'members')x("tradeId" uuid,revision integer)
 EXCEPT SELECT m.trade_id,m.trade_revision FROM settlement_data.netting_members m WHERE(m.catalog_id,m.agreement_id,m.agreement_revision)=(catalog,n.id,n.revision))) ORDER BY n.revision LIMIT 1;
 IF a.id IS NULL THEN RETURN NULL;END IF;
 PERFORM settlement_data.cross_net_require(catalog,a.id,a.revision);RETURN to_jsonb(a);
END$$;
CREATE FUNCTION settlement_data.cross_net_source(catalog uuid,context uuid,as_of timestamptz) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE source_until timestamptz;business_date date;BEGIN
 SELECT q.business_source_until,q.business_source_on INTO source_until,business_date FROM security.request_contexts q
 WHERE q.backend_pid=pg_backend_pid() AND q.transaction_id=pg_current_xact_id_if_assigned() AND q.runtime_login=session_user
 AND(q.business_source_catalog_id,q.business_source_context_id,q.business_source_as_of)=(catalog,context,as_of);
 IF source_until IS NULL THEN RAISE EXCEPTION 'trading_source_denied' USING ERRCODE='42501';END IF;
 PERFORM security.require_admitted_business_source(catalog,context,as_of,business_date,source_until);
END$$;
CREATE FUNCTION settlement_data.cross_net_source_covers(catalog uuid,context uuid,publication integer) RETURNS boolean
LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 SELECT EXISTS(SELECT 1 FROM security.operation_knowledge k JOIN security.operation_trading t ON(t.catalog_id,t.context_id)=(k.catalog_id,k.id)
 JOIN trading.knowledge_receipts r ON(r.catalog_id,r.publication_order)=(catalog,publication)
 WHERE(k.catalog_id,k.id)=(catalog,context) AND publication<=t.known_through AND r.known_from<=k.known_at)
$$;
CREATE FUNCTION settlement_data.cross_net_commit(catalog uuid,operation uuid,permission text,until_at timestamptz,source_check boolean) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 SET CONSTRAINTS security.cross_net_commit_authority DEFERRED;
 UPDATE security.request_contexts q SET netting_catalog_id=catalog,netting_operation_id=operation,netting_permission=permission,netting_until=until_at,netting_check_source=source_check
 WHERE q.backend_pid=pg_backend_pid() AND q.transaction_id=pg_current_xact_id_if_assigned() AND q.runtime_login=session_user;
 IF NOT FOUND THEN RAISE EXCEPTION 'netting_unavailable' USING ERRCODE='42501';END IF;
END$$;
CREATE FUNCTION settlement_data.cross_net_commit_guard() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 PERFORM settlement_data.cross_net_finish(NEW.netting_catalog_id,NEW.netting_operation_id,NULL,NEW.netting_permission,NEW.netting_until);
 IF NEW.netting_check_source THEN
 IF NEW.business_source_catalog_id IS DISTINCT FROM NEW.netting_catalog_id THEN RAISE EXCEPTION 'netting_source';END IF;
 PERFORM security.require_admitted_business_source(NEW.netting_catalog_id,NEW.business_source_context_id,NEW.business_source_as_of,NEW.business_source_on,NEW.business_source_until);END IF;
 RETURN NEW;
END$$;
CREATE CONSTRAINT TRIGGER cross_net_commit_authority AFTER UPDATE OF netting_operation_id ON security.request_contexts
DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION settlement_data.cross_net_commit_guard();
CREATE FUNCTION settlement_data.save_netting_agreement(catalog uuid,body jsonb,as_of timestamptz,context uuid,until_at timestamptz) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE actor uuid;old jsonb;detail jsonb=body#>'{preview,details}';a settlement_data.netting_agreements;head integer;publication integer;
 agreement uuid=(detail->>'agreementId')::uuid;operation uuid=(body->>'operationId')::uuid;member record;h jsonb;parties jsonb;common jsonb;result jsonb;source settlement_data.netting_sources;ack integer;BEGIN
 until_at=least(until_at,lifecycle.capture_authority(catalog,'ManageNettingAgreements'),lifecycle.capture_authority(catalog,'AmendTrade'));
 actor=lifecycle.require_authority(catalog,'ManageNettingAgreements',until_at);PERFORM settlement_data.require_swap_authority(catalog,true);
 PERFORM pg_advisory_xact_lock(730849102);PERFORM lifecycle.require_authority(catalog,'ManageNettingAgreements',until_at);
 old=settlement_data.cross_net_status(catalog,operation,body,until_at);IF old IS NOT NULL THEN PERFORM settlement_data.cross_net_commit(catalog,operation,'ManageNettingAgreements',until_at,false);RETURN old;END IF;
 IF body#>>'{preview,kind}' IS DISTINCT FROM 'agreement' OR operation IS NULL OR operation='00000000-0000-0000-0000-000000000000'::uuid OR agreement IS NULL OR agreement='00000000-0000-0000-0000-000000000000'::uuid
 OR coalesce(length(btrim(detail->>'name')),0) NOT BETWEEN 1 AND 120 OR coalesce(length(btrim(detail->>'evidence')),0) NOT BETWEEN 1 AND 500 OR coalesce(length(btrim(detail->>'sourceCode')),0) NOT BETWEEN 1 AND 100 OR coalesce(length(btrim(detail->>'sourceName')),0) NOT BETWEEN 1 AND 120
 OR (detail->>'sourceId')::uuid IS NULL OR (detail->>'sourceId')::uuid='00000000-0000-0000-0000-000000000000'::uuid OR detail->>'policy' IS DISTINCT FROM 'explicit_cross_trade_swap_net_v1' OR jsonb_typeof(detail->'active') IS DISTINCT FROM 'boolean'
 OR jsonb_typeof(detail->'members') IS DISTINCT FROM 'array' OR jsonb_array_length(detail->'members') NOT BETWEEN 2 AND 256
 OR (SELECT count(DISTINCT x->>'tradeId') FROM jsonb_array_elements(detail->'members')x)<>jsonb_array_length(detail->'members')
 THEN RAISE EXCEPTION 'netting_input';END IF;
 PERFORM settlement_data.cross_net_source(catalog,context,as_of);
 SELECT * INTO a FROM settlement_data.netting_agreements n WHERE(n.catalog_id,n.id)=(catalog,agreement) ORDER BY n.revision DESC LIMIT 1;head=coalesce(a.revision,0);
 IF head>0 THEN PERFORM settlement_data.cross_net_require(catalog,agreement,head);IF NOT settlement_data.cross_net_source_covers(catalog,context,a.publication_order) THEN RAISE EXCEPTION 'netting_source';END IF;END IF;
 FOR member IN SELECT * FROM jsonb_to_recordset(detail->'members')x("tradeId" uuid,revision integer) LOOP
  h=settlement_data.cross_net_trade(catalog,member."tradeId",member.revision);
  IF NOT settlement_data.cross_net_source_covers(catalog,context,(h->>'publication_order')::integer) THEN RAISE EXCEPTION 'netting_trade_revision';END IF;
  parties=jsonb_build_array(h->'legal_entity_id',h->'legal_entity_revision',h->'counterparty_id',h->'counterparty_revision');
  IF common IS NOT NULL AND parties<>common THEN RAISE EXCEPTION 'netting_parties';END IF;common=parties;
 END LOOP;
 IF EXISTS(SELECT 1 FROM settlement_data.netting_sources n WHERE(n.catalog_id,n.code)=(catalog,btrim(detail->>'sourceCode')) AND n.id<>(detail->>'sourceId')::uuid) THEN RAISE EXCEPTION 'netting_source_identity';END IF;
 SELECT * INTO source FROM settlement_data.netting_sources n WHERE(n.catalog_id,n.id)=(catalog,(detail->>'sourceId')::uuid);
 IF source.id IS NOT NULL AND NOT settlement_data.cross_net_source_covers(catalog,context,source.publication_order) THEN RAISE EXCEPTION 'netting_source';END IF;
 IF source.id IS NOT NULL AND(source.code,source.name,source.legal_entity_id,source.legal_entity_revision) IS DISTINCT FROM(btrim(detail->>'sourceCode'),btrim(detail->>'sourceName'),(common->>0)::uuid,(common->>1)::integer)
 THEN RAISE EXCEPTION 'netting_source_identity';END IF;
 SELECT n.revision INTO ack FROM settlement_data.netting_agreements n WHERE(n.catalog_id,n.id)=(catalog,agreement)
 AND(n.source_id,n.name,n.evidence,n.from_at,n.until_at,n.active,n.policy) IS NOT DISTINCT FROM
 ((detail->>'sourceId')::uuid,btrim(detail->>'name'),btrim(detail->>'evidence'),settlement_data.futures_margin_utc_instant(detail->>'fromAt'),settlement_data.futures_margin_utc_instant(detail->>'untilAt'),(detail->>'active')::boolean,detail->>'policy')
 AND NOT EXISTS((SELECT m.trade_id,m.trade_revision FROM settlement_data.netting_members m WHERE(m.catalog_id,m.agreement_id,m.agreement_revision)=(catalog,agreement,n.revision)
 EXCEPT SELECT x."tradeId",x.revision FROM jsonb_to_recordset(detail->'members')x("tradeId" uuid,revision integer)) UNION ALL
 (SELECT x."tradeId",x.revision FROM jsonb_to_recordset(detail->'members')x("tradeId" uuid,revision integer)
 EXCEPT SELECT m.trade_id,m.trade_revision FROM settlement_data.netting_members m WHERE(m.catalog_id,m.agreement_id,m.agreement_revision)=(catalog,agreement,n.revision))) ORDER BY n.revision LIMIT 1;
 IF ack IS NOT NULL THEN
 IF NOT settlement_data.cross_net_source_covers(catalog,context,(SELECT n.publication_order FROM settlement_data.netting_agreements n WHERE(n.catalog_id,n.id,n.revision)=(catalog,agreement,ack))) THEN RAISE EXCEPTION 'netting_source';END IF;
 result=jsonb_build_object('operationId',operation,'agreementId',agreement,'revision',ack,'acknowledged',true,'currentRevision',head);
 INSERT INTO settlement_data.netting_commands VALUES(catalog,operation,actor,'ManageNettingAgreements',agreement,ack,body,result);PERFORM settlement_data.cross_net_commit(catalog,operation,'ManageNettingAgreements',until_at,true);RETURN result;END IF;
 IF head IS DISTINCT FROM(detail->>'expectedRevision')::integer THEN RAISE EXCEPTION 'netting_agreement_conflict';END IF;
 IF settlement_data.futures_margin_utc_instant(detail->>'fromAt')>as_of OR settlement_data.futures_margin_utc_instant(detail->>'fromAt')<(SELECT max(e.effective_at) FROM settlement_data.netting_events e JOIN settlement_data.netting_payments p ON(p.catalog_id,p.id)=(e.catalog_id,e.payment_id) WHERE(p.catalog_id,p.agreement_id)=(catalog,agreement))
 OR(head>0 AND settlement_data.futures_margin_utc_instant(detail->>'fromAt')<a.from_at) THEN RAISE EXCEPTION 'netting_backdated_unsupported';END IF;
 FOR member IN SELECT * FROM jsonb_to_recordset(detail->'members')x("tradeId" uuid,revision integer) LOOP
 IF member.revision<>(SELECT max(r.revision) FROM trading.swap_trade_revisions r WHERE(r.catalog_id,r.trade_id)=(catalog,member."tradeId")) OR EXISTS(SELECT 1 FROM trading.swap_trade_revisions r WHERE(r.catalog_id,r.trade_id,r.revision)=(catalog,member."tradeId",member.revision) AND r.effective_at>settlement_data.futures_margin_utc_instant(detail->>'fromAt')) THEN RAISE EXCEPTION 'netting_trade_revision';END IF;END LOOP;
 SELECT coalesce(max(publication_order),0)+1 INTO publication FROM trading.publications WHERE catalog_id=catalog;
 INSERT INTO trading.publications VALUES(catalog,publication,pg_current_xact_id());
 IF source.id IS NULL THEN INSERT INTO settlement_data.netting_sources VALUES(catalog,(detail->>'sourceId')::uuid,btrim(detail->>'sourceCode'),btrim(detail->>'sourceName'),(common->>0)::uuid,(common->>1)::integer,publication);END IF;
 INSERT INTO settlement_data.netting_agreements VALUES(catalog,agreement,head+1,(detail->>'sourceId')::uuid,btrim(detail->>'name'),btrim(detail->>'evidence'),
 (common->>0)::uuid,(common->>1)::integer,(common->>2)::uuid,(common->>3)::integer,settlement_data.futures_margin_utc_instant(detail->>'fromAt'),settlement_data.futures_margin_utc_instant(detail->>'untilAt'),(detail->>'active')::boolean,detail->>'policy',publication);
 INSERT INTO settlement_data.netting_members SELECT catalog,agreement,head+1,x."tradeId",x.revision FROM jsonb_to_recordset(detail->'members')x("tradeId" uuid,revision integer);
 result=jsonb_build_object('operationId',operation,'agreementId',agreement,'revision',head+1);
 INSERT INTO settlement_data.netting_commands VALUES(catalog,operation,actor,'ManageNettingAgreements',agreement,head+1,body,result);
 PERFORM lifecycle.require_authority(catalog,'ManageNettingAgreements',until_at);PERFORM settlement_data.cross_net_commit(catalog,operation,'ManageNettingAgreements',until_at,true);RETURN result;
END$$;
DO $$DECLARE f regprocedure;BEGIN
 FOR f IN SELECT p.oid::regprocedure FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
 WHERE n.nspname='settlement_data' AND(p.proname LIKE 'cross_net_%' OR p.proname='save_netting_agreement') LOOP
  EXECUTE format('ALTER FUNCTION %s OWNER TO openetrm_security_owner',f);EXECUTE format('REVOKE ALL ON FUNCTION %s FROM PUBLIC',f);
 END LOOP;
END$$;
GRANT EXECUTE ON FUNCTION settlement_data.cross_net_agreement_ack(uuid,jsonb),settlement_data.cross_net_directory(uuid),settlement_data.cross_net_read(uuid,uuid,integer),
 settlement_data.cross_net_status(uuid,uuid,jsonb,timestamptz),settlement_data.cross_net_finish(uuid,uuid,jsonb,text,timestamptz),
 settlement_data.save_netting_agreement(uuid,jsonb,timestamptz,uuid,timestamptz) TO openetrm_runtime;
COMMIT;
