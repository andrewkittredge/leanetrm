BEGIN;
SET LOCAL search_path=pg_catalog;
SELECT pg_advisory_xact_lock(730849102);
ALTER TABLE settlement_data.netting_agreements
 ADD FOREIGN KEY(catalog_id,legal_entity_id,legal_entity_revision) REFERENCES trading.legal_entities(catalog_id,id,revision),
 ADD FOREIGN KEY(catalog_id,counterparty_id,counterparty_revision) REFERENCES trading.counterparties(catalog_id,id,revision);
CREATE FUNCTION settlement_data.record_cross_net(catalog uuid,body jsonb,as_of timestamptz,context uuid,until_at timestamptz) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE actor uuid;old jsonb;detail jsonb=body#>'{preview,details}';action_kind text=body#>>'{preview,kind}';
 operation uuid=(body->>'operationId')::uuid;agreement uuid=(detail->>'agreementId')::uuid;rev integer=(detail->>'agreementRevision')::integer;
 root uuid=(detail->>'paymentId')::uuid;event_revision integer;previous_revision integer;payment settlement_data.netting_payments;event settlement_data.netting_events;
 a settlement_data.netting_agreements;d settlement_data.swap_determinations;o settlement_data.swap_occurrences;h trading.swap_trade_revisions;origin trading.swap_trade_revisions;
 line record;member record;terms jsonb;common jsonb;result jsonb;lines jsonb;previous_lines jsonb='[]';deltas jsonb;capacity numeric;
 amount numeric;effective timestamptz;ref_catalog uuid;ref_revision uuid;currency text;publication integer;child uuid;child_operation uuid;sequence integer;sum_amount numeric;ack integer;
BEGIN
 until_at=least(until_at,lifecycle.capture_authority(catalog,'RecordNetSettlements'),lifecycle.capture_authority(catalog,'AmendTrade'));
 actor=lifecycle.require_authority(catalog,'RecordNetSettlements',until_at);PERFORM settlement_data.require_swap_authority(catalog,true);
 PERFORM pg_advisory_xact_lock(730849102);PERFORM lifecycle.require_authority(catalog,'RecordNetSettlements',until_at);
 old=settlement_data.cross_net_status(catalog,operation,body,until_at);IF old IS NOT NULL THEN PERFORM settlement_data.cross_net_commit(catalog,operation,'RecordNetSettlements',until_at,false);RETURN old;END IF;
 IF action_kind IS NULL OR action_kind NOT IN('record','amend','reverse') OR operation IS NULL OR operation='00000000-0000-0000-0000-000000000000'::uuid
 OR detail->>'policy' IS DISTINCT FROM 'explicit_cross_trade_swap_net_v1' OR jsonb_typeof(detail->'allocations') IS DISTINCT FROM 'array'
 OR jsonb_typeof(detail->'versions') IS DISTINCT FROM 'array' OR coalesce(length(btrim(detail->>'evidence')),0) NOT BETWEEN 1 AND 500
 THEN RAISE EXCEPTION 'netting_input';END IF;
 effective=settlement_data.futures_margin_utc_instant(detail->>'effectiveAt');
 IF effective>as_of OR NOT isfinite(effective) THEN RAISE EXCEPTION 'netting_effective_time';END IF;
 PERFORM settlement_data.cross_net_source(catalog,context,as_of);
 PERFORM settlement_data.cross_net_require(catalog,agreement,rev);
 SELECT * INTO a FROM settlement_data.netting_agreements n WHERE(n.catalog_id,n.id,n.revision)=(catalog,agreement,rev);
 IF NOT settlement_data.cross_net_source_covers(catalog,context,a.publication_order) THEN RAISE EXCEPTION 'netting_source';END IF;
 lines=detail->'allocations';
 IF jsonb_array_length(lines)>256 OR (SELECT count(DISTINCT x."determinationId") FROM jsonb_to_recordset(lines)x("determinationId" uuid))<>jsonb_array_length(lines)
 THEN RAISE EXCEPTION 'netting_allocation';END IF;
 IF action_kind='record' THEN
  IF root IS NOT NULL OR (detail->>'expectedPaymentRevision')::integer IS DISTINCT FROM 0 THEN RAISE EXCEPTION 'netting_payment_conflict';END IF;
  ref_catalog=(detail#>>'{currency,revision,catalogId}')::uuid;ref_revision=(detail#>>'{currency,revision,revisionId}')::uuid;currency=detail#>>'{currency,code}';amount=(detail->>'amount')::numeric;
  IF amount IS NULL OR coalesce(length(btrim(detail->>'reference')),0) NOT BETWEEN 1 AND 200 THEN RAISE EXCEPTION 'netting_input';END IF;
  SELECT * INTO payment FROM settlement_data.netting_payments p WHERE(p.catalog_id,p.source_id,p.source_reference,p.observed_at)=(catalog,a.source_id,btrim(detail->>'reference'),effective);
  IF payment.id IS NOT NULL THEN
   IF NOT settlement_data.cross_net_source_covers(catalog,context,payment.publication_order) OR NOT settlement_data.cross_net_source_covers(catalog,context,(SELECT e.publication_order FROM settlement_data.netting_events e WHERE(e.catalog_id,e.payment_id)=(catalog,payment.id) ORDER BY e.revision DESC LIMIT 1)) THEN RAISE EXCEPTION 'netting_source';END IF;
   IF payment.agreement_id<>agreement OR (SELECT e.evidence FROM settlement_data.netting_events e WHERE(e.catalog_id,e.payment_id,e.revision)=(catalog,payment.id,1)) IS DISTINCT FROM btrim(detail->>'evidence') THEN RAISE EXCEPTION 'netting_payment_evidence_conflict';END IF;
   IF(payment.amount,payment.reference_catalog_id,payment.reference_revision_id,payment.currency_code,payment.agreement_revision) IS DISTINCT FROM(amount,ref_catalog,ref_revision,currency,rev)
   OR EXISTS((SELECT l.trade_id,l.determination_id,l.amount FROM settlement_data.netting_lines l WHERE(l.catalog_id,l.payment_id,l.revision)=(catalog,payment.id,1)
    EXCEPT SELECT x."tradeId",x."determinationId",x.amount FROM jsonb_to_recordset(lines)x("tradeId" uuid,"determinationId" uuid,amount numeric)) UNION ALL
    (SELECT x."tradeId",x."determinationId",x.amount FROM jsonb_to_recordset(lines)x("tradeId" uuid,"determinationId" uuid,amount numeric)
    EXCEPT SELECT l.trade_id,l.determination_id,l.amount FROM settlement_data.netting_lines l WHERE(l.catalog_id,l.payment_id,l.revision)=(catalog,payment.id,1)))
   THEN RAISE EXCEPTION 'netting_payment_evidence_conflict';END IF;
   result=jsonb_build_object('operationId',operation,'paymentId',payment.id,'revision',1,'acknowledged',true,'currentRevision',(SELECT max(e.revision) FROM settlement_data.netting_events e WHERE(e.catalog_id,e.payment_id)=(catalog,payment.id)));
   INSERT INTO settlement_data.netting_commands VALUES(catalog,operation,actor,'RecordNetSettlements',agreement,rev,body,result);PERFORM settlement_data.cross_net_commit(catalog,operation,'RecordNetSettlements',until_at,true);RETURN result;
  END IF;
  root=gen_random_uuid();previous_revision=0;
 ELSE
  SELECT * INTO payment FROM settlement_data.netting_payments p WHERE(p.catalog_id,p.id,p.agreement_id,p.agreement_revision)=(catalog,root,agreement,rev);
  SELECT * INTO event FROM settlement_data.netting_events e WHERE(e.catalog_id,e.payment_id)=(catalog,root) ORDER BY e.revision DESC LIMIT 1;
  IF payment.id IS NULL THEN RAISE EXCEPTION 'netting_payment_conflict';END IF;
  IF NOT settlement_data.cross_net_source_covers(catalog,context,event.publication_order) OR NOT settlement_data.cross_net_source_covers(catalog,context,payment.publication_order) THEN RAISE EXCEPTION 'netting_source';END IF;
  IF payment.source_reference IS DISTINCT FROM btrim(detail->>'reference') OR (payment.reference_catalog_id,payment.reference_revision_id,payment.currency_code,payment.amount) IS DISTINCT FROM
  ((detail#>>'{currency,revision,catalogId}')::uuid,(detail#>>'{currency,revision,revisionId}')::uuid,detail#>>'{currency,code}',(detail->>'amount')::numeric) THEN RAISE EXCEPTION 'netting_cash_identity';END IF;
  SELECT e.revision INTO ack FROM settlement_data.netting_events e WHERE(e.catalog_id,e.payment_id,e.kind,e.effective_at,e.evidence)=(catalog,root,action_kind,effective,btrim(detail->>'evidence'))
  AND NOT EXISTS((SELECT l.trade_id,l.determination_id,l.amount FROM settlement_data.netting_lines l WHERE(l.catalog_id,l.payment_id,l.revision)=(catalog,root,e.revision)
  EXCEPT SELECT x."tradeId",x."determinationId",x.amount FROM jsonb_to_recordset(lines)x("tradeId" uuid,"determinationId" uuid,amount numeric)) UNION ALL
  (SELECT x."tradeId",x."determinationId",x.amount FROM jsonb_to_recordset(lines)x("tradeId" uuid,"determinationId" uuid,amount numeric)
  EXCEPT SELECT l.trade_id,l.determination_id,l.amount FROM settlement_data.netting_lines l WHERE(l.catalog_id,l.payment_id,l.revision)=(catalog,root,e.revision))) ORDER BY e.revision LIMIT 1;
  IF ack IS NOT NULL THEN
   result=jsonb_build_object('operationId',operation,'paymentId',root,'revision',ack,'acknowledged',true,'currentRevision',event.revision);
   INSERT INTO settlement_data.netting_commands VALUES(catalog,operation,actor,'RecordNetSettlements',agreement,rev,body,result);
   PERFORM settlement_data.cross_net_commit(catalog,operation,'RecordNetSettlements',until_at,true);RETURN result;
  END IF;
  IF event.kind='reverse' OR event.revision IS DISTINCT FROM(detail->>'expectedPaymentRevision')::integer OR effective<event.effective_at
  THEN RAISE EXCEPTION 'netting_payment_conflict';END IF;
  previous_revision=event.revision;ref_catalog=payment.reference_catalog_id;ref_revision=payment.reference_revision_id;currency=payment.currency_code;amount=payment.amount;
  SELECT coalesce(jsonb_agg(jsonb_build_object('tradeId',l.trade_id,'determinationId',l.determination_id,'amount',l.amount)),'[]'::jsonb) INTO previous_lines
  FROM settlement_data.netting_lines l WHERE(l.catalog_id,l.payment_id,l.revision)=(catalog,root,previous_revision);
  IF action_kind='reverse' AND lines<>'[]'::jsonb THEN RAISE EXCEPTION 'netting_reversal';END IF;
  IF action_kind='amend' AND (detail->>'amount')::numeric IS DISTINCT FROM amount THEN RAISE EXCEPTION 'netting_cash_identity';END IF;
 END IF;
 IF action_kind<>'reverse' AND (NOT a.active OR effective<a.from_at OR effective>=a.until_at OR rev<>(SELECT max(n.revision) FROM settlement_data.netting_agreements n WHERE(n.catalog_id,n.id)=(catalog,agreement)))
 THEN RAISE EXCEPTION 'netting_agreement_conflict';END IF;
 IF action_kind<>'reverse' AND (jsonb_array_length(lines) NOT BETWEEN 2 AND 256
 OR(SELECT count(DISTINCT x."tradeId") FROM jsonb_to_recordset(lines)x("tradeId" uuid))<2
 OR(SELECT count(DISTINCT x."determinationId") FROM jsonb_to_recordset(lines)x("determinationId" uuid))<>jsonb_array_length(lines)
 OR(SELECT sum(x.amount) FROM jsonb_to_recordset(lines)x(amount numeric)) IS DISTINCT FROM amount) THEN RAISE EXCEPTION 'netting_allocation';END IF;
 -- Exactly the union of old and new native owners is fenced, including a removed owner.
 IF EXISTS((SELECT x."tradeId" FROM jsonb_to_recordset(lines||previous_lines)x("tradeId" uuid) EXCEPT SELECT x."tradeId" FROM jsonb_to_recordset(detail->'versions')x("tradeId" uuid)) UNION ALL
 (SELECT x."tradeId" FROM jsonb_to_recordset(detail->'versions')x("tradeId" uuid) EXCEPT SELECT x."tradeId" FROM jsonb_to_recordset(lines||previous_lines)x("tradeId" uuid)))
 OR(SELECT count(DISTINCT x."tradeId") FROM jsonb_to_recordset(detail->'versions')x("tradeId" uuid))<>jsonb_array_length(detail->'versions') THEN RAISE EXCEPTION 'netting_scope';END IF;
 FOR member IN SELECT * FROM jsonb_to_recordset(detail->'versions')x("tradeId" uuid,revision integer,version integer) ORDER BY x."tradeId" LOOP
  PERFORM settlement_data.cross_net_trade(catalog,member."tradeId",member.revision);
  SELECT * INTO h FROM trading.swap_trade_revisions r WHERE(r.catalog_id,r.trade_id)=(catalog,member."tradeId") ORDER BY r.revision DESC LIMIT 1;
  IF NOT settlement_data.cross_net_source_covers(catalog,context,h.publication_order) OR EXISTS(SELECT 1 FROM settlement_data.swap_commands c WHERE(c.catalog_id,c.trade_id)=(catalog,member."tradeId") AND NOT settlement_data.cross_net_source_covers(catalog,context,c.publication_order)) OR h.revision IS DISTINCT FROM member.revision OR (action_kind<>'reverse' AND NOT EXISTS(SELECT 1 FROM settlement_data.netting_members m WHERE(m.catalog_id,m.agreement_id,m.agreement_revision,m.trade_id,m.trade_revision)=(catalog,agreement,rev,h.trade_id,h.revision)))
  OR(member.version IS DISTINCT FROM(SELECT coalesce(max(c.sequence),0) FROM settlement_data.swap_commands c WHERE(c.catalog_id,c.trade_id)=(catalog,h.trade_id)))
  THEN RAISE EXCEPTION 'netting_stale_preview';END IF;
  IF h.effective_at>effective OR EXISTS(SELECT 1 FROM settlement_data.swap_commands c WHERE(c.catalog_id,c.trade_id)=(catalog,h.trade_id) AND c.effective_at>effective)
  THEN RAISE EXCEPTION 'netting_backdated_unsupported';END IF;
 END LOOP;
 FOR line IN SELECT * FROM jsonb_to_recordset(lines)x("tradeId" uuid,"determinationId" uuid,amount numeric) LOOP
  SELECT * INTO d FROM settlement_data.swap_determinations n WHERE(n.catalog_id,n.id,n.trade_id)=(catalog,line."determinationId",line."tradeId");
  SELECT * INTO o FROM settlement_data.swap_occurrences n WHERE(n.catalog_id,n.id)=(catalog,d.occurrence_id);
  IF d.id IS NULL OR d.effective_at>effective OR d.due_at>effective OR NOT settlement_data.cross_net_source_covers(catalog,context,d.publication_order)
  OR(o.reference_catalog_id,o.reference_revision_id,o.currency_code) IS DISTINCT FROM(ref_catalog,ref_revision,currency)
  OR line.amount IS NULL OR line.amount=0 OR scale(trim_scale(line.amount))>o.decimal_places THEN RAISE EXCEPTION 'netting_allocation';END IF;
  SELECT * INTO origin FROM trading.swap_trade_revisions r WHERE(r.catalog_id,r.trade_id,r.revision)=(catalog,line."tradeId",o.origin_revision);
  IF(origin.legal_entity_id,origin.legal_entity_revision,origin.counterparty_id,origin.counterparty_revision) IS DISTINCT FROM(a.legal_entity_id,a.legal_entity_revision,a.counterparty_id,a.counterparty_revision)
  THEN RAISE EXCEPTION 'netting_parties';END IF;
  terms=jsonb_build_array(o.decimal_places,o.rounding_policy,o.due_policy,o.recognition_policy,o.correction_policy,d.due_at);
  IF common IS NOT NULL AND common<>terms THEN RAISE EXCEPTION 'netting_terms';END IF;common=terms;
  SELECT d.contribution-coalesce(sum(x.amount),0) INTO capacity FROM settlement_data.swap_payment_allocations x WHERE(x.catalog_id,x.determination_id)=(catalog,d.id);
  capacity=capacity+coalesce((SELECT x.amount FROM jsonb_to_recordset(previous_lines)x("determinationId" uuid,amount numeric) WHERE x."determinationId"=d.id),0);
  IF sign(line.amount)<>sign(capacity) OR abs(line.amount)>abs(capacity) THEN RAISE EXCEPTION 'netting_allocation';END IF;
 END LOOP;
 SELECT coalesce(jsonb_agg(jsonb_build_object('tradeId',x.trade,'determinationId',x.determination,'amount',x.amount)),'[]'::jsonb) INTO deltas FROM(
 SELECT t.trade,t.determination,sum(t.amount) amount FROM(
 SELECT x."tradeId" trade,x."determinationId" determination,x.amount FROM jsonb_to_recordset(lines)x("tradeId" uuid,"determinationId" uuid,amount numeric)
 UNION ALL SELECT x."tradeId",x."determinationId",-x.amount FROM jsonb_to_recordset(previous_lines)x("tradeId" uuid,"determinationId" uuid,amount numeric))t
 GROUP BY t.trade,t.determination HAVING sum(t.amount)<>0)x;
 SELECT coalesce(max(publication_order),0)+1 INTO publication FROM trading.publications WHERE catalog_id=catalog;
 INSERT INTO trading.publications VALUES(catalog,publication,pg_current_xact_id());event_revision=previous_revision+1;
 IF action_kind='record' THEN INSERT INTO settlement_data.netting_payments VALUES(catalog,root,agreement,rev,a.source_id,btrim(detail->>'reference'),effective,amount,ref_catalog,ref_revision,currency,publication);END IF;
 INSERT INTO settlement_data.netting_events VALUES(catalog,root,event_revision,action_kind,effective,btrim(detail->>'evidence'),publication);
 INSERT INTO settlement_data.netting_lines SELECT catalog,root,event_revision,x."tradeId",x."determinationId",x.amount FROM jsonb_to_recordset(lines)x("tradeId" uuid,"determinationId" uuid,amount numeric);
 FOR member IN SELECT DISTINCT x."tradeId" trade FROM jsonb_to_recordset(deltas)x("tradeId" uuid) ORDER BY trade LOOP
  child=gen_random_uuid();child_operation=gen_random_uuid();
  SELECT sum(x.amount) INTO sum_amount FROM jsonb_to_recordset(deltas)x("tradeId" uuid,amount numeric) WHERE x."tradeId"=member.trade;
  INSERT INTO settlement_data.swap_cash_payments(catalog_id,id,trade_id,amount,reference_catalog_id,reference_revision_id,currency_code,cash_at,reference,reverses_id,context_id,operation_id,actor_id,publication_order,effective_at,record_kind)
   VALUES(catalog,child,member.trade,sum_amount,ref_catalog,ref_revision,currency,effective,'Net allocation '||root::text||' revision '||event_revision,NULL,context,child_operation,actor,publication,effective,
   CASE WHEN sum_amount=0 THEN 'zero_net_discharge_v1' ELSE 'cash_movement_v1' END);
  INSERT INTO settlement_data.swap_payment_allocations SELECT catalog,child,member.trade,x."determinationId",x.amount,'explicit_cross_trade_swap_net_v1',publication,effective
   FROM jsonb_to_recordset(deltas)x("tradeId" uuid,"determinationId" uuid,amount numeric) WHERE x."tradeId"=member.trade;
  INSERT INTO settlement_data.netting_attributions VALUES(catalog,root,event_revision,member.trade,child);
  SELECT coalesce(max(c.sequence),0)+1 INTO sequence FROM settlement_data.swap_commands c WHERE(c.catalog_id,c.trade_id)=(catalog,member.trade);
  INSERT INTO settlement_data.swap_commands(catalog_id,operation_id,trade_id,sequence,actor_id,request,outcome,publication_order,effective_at)
   VALUES(catalog,child_operation,member.trade,sequence,actor,body,jsonb_build_object('operationId',child_operation,'paymentId',child,'groupSettlementId',root,'version',sequence),publication,effective);
 END LOOP;
 result=jsonb_build_object('operationId',operation,'paymentId',root,'revision',event_revision,'amount',trim_scale(CASE action_kind WHEN 'record' THEN amount WHEN 'reverse' THEN -amount ELSE 0 END)::text);
 INSERT INTO settlement_data.netting_commands VALUES(catalog,operation,actor,'RecordNetSettlements',agreement,rev,body,result);
 PERFORM lifecycle.require_authority(catalog,'RecordNetSettlements',until_at);PERFORM settlement_data.require_swap_authority(catalog,true);
 PERFORM settlement_data.cross_net_commit(catalog,operation,'RecordNetSettlements',until_at,true);RETURN result;
END$$;
-- The existing private single-trade writer cannot reverse one child of a group.
DO $$DECLARE f pg_proc;before text;after text;BEGIN
 SELECT * INTO STRICT f FROM pg_proc WHERE oid='settlement_data.apply_swap_cash(uuid,uuid,uuid,integer,integer,uuid,timestamptz,jsonb,numeric,uuid,uuid,text,timestamptz,text,uuid,jsonb,text)'::regprocedure;
 IF md5(pg_get_functiondef(f.oid)||f.proowner::regrole::text||coalesce(array_to_string(f.proacl,','),''))<>'e9801ea8a36f4bdd1d42b25096b76d24' OR f.proowner<>'openetrm_security_owner'::regrole OR NOT f.prosecdef OR f.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog']::text[] OR has_function_privilege('openetrm_runtime',f.oid,'EXECUTE') OR has_function_privilege('public',f.oid,'EXECUTE') THEN RAISE EXCEPTION 'cross_net_upgrade: unexpected helper settlement_data.apply_swap_cash(uuid,uuid,uuid,integer,integer,uuid,timestamptz,jsonb,numeric,uuid,uuid,text,timestamptz,text,uuid,jsonb,text)';END IF;
 before=' IF reverses IS NOT NULL THEN';after=' IF reverses IS NOT NULL AND EXISTS(SELECT 1 FROM settlement_data.netting_attributions n WHERE(n.catalog_id,n.child_id)=(catalog,reverses)) THEN RAISE EXCEPTION ''netting_group_reversal_required'';END IF;'||E'\n'||before;
 IF(length(f.prosrc)-length(replace(f.prosrc,before,'')))/length(before)<>1 THEN RAISE EXCEPTION 'cross_net_upgrade: unexpected helper settlement_data.apply_swap_cash(uuid,uuid,uuid,integer,integer,uuid,timestamptz,jsonb,numeric,uuid,uuid,text,timestamptz,text,uuid,jsonb,text)';END IF;
 EXECUTE replace(pg_get_functiondef(f.oid),before,after);
END$$;
DO $$DECLARE f pg_proc;before text;BEGIN
 SELECT * INTO STRICT f FROM pg_proc WHERE oid='settlement_data.swap_state(uuid,uuid)'::regprocedure;
 before='jsonb_build_object(''determination_id'',';
 IF md5(pg_get_functiondef(f.oid)||f.proowner::regrole::text||coalesce(array_to_string(f.proacl,','),''))<>'4016b111b59e6544d0527efd41ecf8f1' OR f.proowner<>'openetrm_security_owner'::regrole OR NOT f.prosecdef OR f.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog']::text[] OR (length(f.prosrc)-length(replace(f.prosrc,before,'')))/length(before)<>1 THEN RAISE EXCEPTION 'cross_net_upgrade: unexpected helper settlement_data.swap_state(uuid,uuid)';END IF;
 EXECUTE replace(pg_get_functiondef(f.oid),before,'jsonb_build_object(''group_settlement_id'',(SELECT n.payment_id FROM settlement_data.netting_attributions n WHERE(n.catalog_id,n.child_id)=(p.catalog_id,p.id)),''determination_id'',');
END$$;
CREATE FUNCTION settlement_data.cross_net_forward_guard() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 IF EXISTS(SELECT 1 FROM settlement_data.netting_attributions n JOIN settlement_data.netting_events e ON(e.catalog_id,e.payment_id,e.revision)=(n.catalog_id,n.payment_id,n.revision)
 WHERE(n.catalog_id,n.trade_id)=(NEW.catalog_id,NEW.trade_id) AND e.effective_at>NEW.effective_at)
 THEN RAISE EXCEPTION 'netting_backdated_unsupported';END IF;RETURN NEW;
END$$;
CREATE TRIGGER cross_net_forward_cash BEFORE INSERT ON settlement_data.swap_cash_payments FOR EACH ROW EXECUTE FUNCTION settlement_data.cross_net_forward_guard();
CREATE TRIGGER cross_net_forward_determination BEFORE INSERT ON settlement_data.swap_determinations FOR EACH ROW EXECUTE FUNCTION settlement_data.cross_net_forward_guard();
DO $$DECLARE f regprocedure;BEGIN
 FOREACH f IN ARRAY ARRAY['settlement_data.record_cross_net(uuid,jsonb,timestamptz,uuid,timestamptz)'::regprocedure,'settlement_data.cross_net_forward_guard()'::regprocedure] LOOP
 EXECUTE format('ALTER FUNCTION %s OWNER TO openetrm_security_owner',f);EXECUTE format('REVOKE ALL ON FUNCTION %s FROM PUBLIC',f);END LOOP;
END$$;
GRANT EXECUTE ON FUNCTION settlement_data.record_cross_net(uuid,jsonb,timestamptz,uuid,timestamptz) TO openetrm_runtime;
COMMIT;
