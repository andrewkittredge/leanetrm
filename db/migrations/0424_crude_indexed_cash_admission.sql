-- D473: the existing receipt/title ledger and command journal admit indexed cash.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);

CREATE FUNCTION trading.crude_indexed_open(catalog uuid,determination uuid) RETURNS numeric
LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 SELECT d.contribution-coalesce((SELECT sum(p.amount) FROM trading.crude_indexed_payments p WHERE(p.catalog_id,p.determination_id)=(catalog,d.id)),0)
 +coalesce((SELECT sum(a.amount) FROM trading.crude_indexed_credit_applications a WHERE(a.catalog_id,a.payable_id)=(catalog,d.id)),0)
 -coalesce((SELECT sum(a.amount) FROM trading.crude_indexed_credit_applications a WHERE(a.catalog_id,a.receivable_id)=(catalog,d.id)),0)
 FROM trading.crude_indexed_determinations d WHERE(d.catalog_id,d.id)=(catalog,determination)
$$;

CREATE FUNCTION trading.crude_indexed_fact(body jsonb) RETURNS jsonb
LANGUAGE plpgsql STABLE SET search_path=pg_catalog AS $$
DECLARE result jsonb=trading.crude_operational_fact(body)-'evidence';key text;BEGIN
 FOREACH key IN ARRAY ARRAY['determinationId','payableId','receivableId'] LOOP
  IF body?key THEN result=result||jsonb_build_object(key,(body->>key)::uuid);END IF;
 END LOOP;
 IF body?'dueAt' THEN
  IF body->>'dueAt' IS NULL OR body->>'dueAt' !~ '^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.(\d{1,6}|\d{6}0))?(Z|\+00:00)$'
  THEN RAISE EXCEPTION 'crude_indexed_due_date';END IF;
  result=result||jsonb_build_object('dueAt',extract(epoch FROM(body->>'dueAt')::timestamptz));
 END IF;
 FOREACH key IN ARRAY ARRAY['determinationIds','adjusts'] LOOP
  IF body?key THEN
   IF jsonb_typeof(body->key) IS DISTINCT FROM 'array' THEN RAISE EXCEPTION 'crude_indexed_document';END IF;
   result=result||jsonb_build_object(key,coalesce((SELECT jsonb_agg(x::uuid ORDER BY x::uuid) FROM jsonb_array_elements_text(body->key) x),'[]'::jsonb));
  END IF;
 END LOOP;
 RETURN result;
END$$;

CREATE FUNCTION trading.crude_indexed_candidate(catalog uuid,command_kind text,body jsonb,as_of timestamptz,context uuid) RETURNS jsonb
LANGUAGE plpgsql SET search_path=pg_catalog SET jit=off AS $$
DECLARE trade uuid;h trading.crude_trade_revisions;i trading.crude_instruments;terms trading.crude_assessment_sides;
 r trading.crude_receipts;previous trading.crude_indexed_determinations;total trading.crude_indexed_determinations;
 prior trading.crude_operational_events;last_fee trading.crude_invoices;fee trading.crude_invoices;
 data jsonb='{}';price jsonb;fact jsonb;old_fact jsonb;old_calculation jsonb;fields text[];version integer;places integer;
 at_time timestamptz;due timestamptz;stage integer;qty numeric;used numeric;n numeric;d numeric;divisor numeric;exact numeric[];
 rounded numeric;contribution numeric;amount numeric;open_amount numeric;other_open numeric;ids uuid[];adjusts uuid[];expected_adjusts uuid[];
BEGIN
 fields=CASE command_kind WHEN 'receipt' THEN ARRAY['quantity','titleTransferred']
  WHEN 'determination' THEN ARRAY['receiptId','stage','dueAt'] WHEN 'document' THEN ARRAY['determinationIds','adjusts']
  WHEN 'payment' THEN ARRAY['determinationId','amount'] WHEN 'credit_application' THEN ARRAY['payableId','receivableId','amount']
  WHEN 'fee_invoice' THEN ARRAY['receiptId'] WHEN 'fee_payment' THEN ARRAY['invoiceId','amount'] END;
 IF fields IS NULL OR pg_column_size(body||jsonb_build_object('commandKind','indexed_'||command_kind,'previewHash',repeat('0',64)))>16384 OR jsonb_typeof(body) IS DISTINCT FROM 'object'
 OR NOT(body?&ARRAY['context','tradeId','expectedRevision','expectedVersion','operationId','businessKey','profile','effectiveAt','evidence'])
 OR NOT(body?&fields) OR EXISTS(SELECT 1 FROM jsonb_object_keys(body) k WHERE NOT k=ANY(fields||ARRAY[
 'context','tradeId','expectedRevision','expectedVersion','operationId','businessKey','profile','effectiveAt','evidence','previewHash']))
 OR(body?'previewHash' AND(jsonb_typeof(body->'previewHash') IS DISTINCT FROM 'string' OR body->>'previewHash' !~ '^[0-9a-f]{64}$'))
 OR body->>'profile' IS DISTINCT FROM 'crude_indexed_receipt_cash_v1'
 OR jsonb_typeof(body->'context') IS DISTINCT FROM 'object' OR NOT(body->'context'?&ARRAY['convention','effectiveOn','knowledgeMode','retained'])
 OR EXISTS(SELECT 1 FROM jsonb_object_keys(body->'context') k WHERE k NOT IN('convention','effectiveOn','knowledgeMode','retained'))
 OR body#>>'{context,convention}' IS DISTINCT FROM 'facility_business_date_end_utc_v1'
 OR body#>>'{context,knowledgeMode}' IS DISTINCT FROM 'current' OR body#>'{context,retained}' IS DISTINCT FROM 'null'::jsonb
 OR(body#>>'{context,effectiveOn}')::date IS DISTINCT FROM(as_of AT TIME ZONE 'UTC')::date
 OR jsonb_typeof(body->'expectedRevision') IS DISTINCT FROM 'number' OR jsonb_typeof(body->'expectedVersion') IS DISTINCT FROM 'number'
 OR coalesce(length(btrim(body->>'businessKey')),0) NOT BETWEEN 1 AND 128 OR coalesce(length(btrim(body->>'evidence')),0) NOT BETWEEN 1 AND 500
 OR body->>'effectiveAt' IS NULL OR body->>'effectiveAt' !~ '^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.(\d{1,6}|\d{6}0))?(Z|\+00:00)$'
 OR(body->>'operationId')::uuid IS NULL OR(body->>'operationId')::uuid='00000000-0000-0000-0000-000000000000'::uuid
 THEN RAISE EXCEPTION 'crude_indexed_input';END IF;
 trade=(body->>'tradeId')::uuid;at_time=(body->>'effectiveAt')::timestamptz;
 IF as_of IS NULL OR NOT isfinite(as_of) OR at_time>as_of OR at_time<'2000-01-01Z' OR at_time>='2100-01-01Z'
 OR NOT EXISTS(SELECT 1 FROM security.operation_knowledge t JOIN security.operation_trading x ON(x.catalog_id,x.context_id)=(t.catalog_id,t.id)
 WHERE(t.catalog_id,t.id,t.effective_on)=(catalog,context,(as_of AT TIME ZONE 'UTC')::date)) THEN RAISE EXCEPTION 'crude_indexed_context';END IF;
 PERFORM security.require_crude_lifecycle(catalog,trade,false);
 SELECT * INTO h FROM trading.crude_trade_revisions t WHERE(t.catalog_id,t.trade_id)=(catalog,trade) ORDER BY t.revision DESC LIMIT 1;
 SELECT * INTO i FROM trading.crude_instruments t WHERE(t.catalog_id,t.instrument_id)=(catalog,h.instrument_id);
 IF i.profile IS DISTINCT FROM 'physical_crude_monthly_assessment_v1' OR h.direction<>1 THEN RAISE EXCEPTION 'crude_indexed_profile';END IF;
 IF h.revision IS DISTINCT FROM(body->>'expectedRevision')::integer OR h.effective_at>at_time THEN RAISE EXCEPTION 'crude_conflict';END IF;
 PERFORM security.require_crude_trade_context(catalog,trade,h.revision,context,at_time);
 PERFORM security.read_instrument_side_schedule_headers(catalog,h.instrument_id,context,as_of);
 SELECT a.* INTO STRICT terms FROM trading.crude_memberships m JOIN trading.crude_assessment_sides a ON(a.catalog_id,a.side_id)=(m.catalog_id,m.side_id)
 WHERE(m.catalog_id,m.instrument_id,m.slot)=(catalog,h.instrument_id,1);
 SELECT c.display_minor_units INTO STRICT places FROM ref_data.quote_specifications q JOIN ref_data.currencies c
 ON(c.catalog_id,c.revision_id,c.code)=(q.catalog_id,q.revision_id,q.currency_code)
 WHERE(q.catalog_id,q.revision_id,q.code)=(terms.reference_catalog_id,terms.reference_revision_id,terms.quote_code);
 SELECT coalesce(max(e.version),0) INTO version FROM trading.crude_operational_events e WHERE(e.catalog_id,e.trade_id)=(catalog,trade);
 -- Every current receipt/cash fact must be certified within the selected cutoff.
 IF EXISTS(SELECT 1 FROM trading.crude_operational_events e WHERE(e.catalog_id,e.trade_id)=(catalog,trade) AND NOT EXISTS(
  SELECT 1 FROM security.operation_knowledge k JOIN security.operation_trading t ON(t.catalog_id,t.context_id)=(k.catalog_id,k.id)
  JOIN trading.knowledge_receipts receipt ON(receipt.catalog_id,receipt.publication_order)=(catalog,e.publication_order)
  WHERE(k.catalog_id,k.id)=(catalog,context) AND e.publication_order<=t.known_through AND receipt.known_from<=k.known_at))
 THEN RAISE EXCEPTION 'crude_indexed_context';END IF;
 SELECT * INTO prior FROM trading.crude_operational_events e WHERE(e.catalog_id,e.trade_id,e.kind,e.business_key)=
 (catalog,trade,CASE command_kind WHEN 'payment' THEN 'indexed_payment' WHEN 'fee_invoice' THEN 'invoice' WHEN 'fee_payment' THEN 'payment' ELSE command_kind END,btrim(body->>'businessKey')) ORDER BY e.version DESC LIMIT 1;
 fact=trading.crude_indexed_fact(body);
 IF command_kind='determination' THEN
  stage=CASE body->>'stage' WHEN 'provisional' THEN 1 WHEN 'final' THEN 2 END;
  IF stage IS NULL THEN RAISE EXCEPTION 'crude_indexed_stage';END IF;
  IF stage=1 THEN
   n=terms.provisional_price*1000000000000000000;d=1000000000000000000;divisor=gcd(abs(n),d);
   price=jsonb_build_object('numerator',div(n,divisor)::text,'denominator',div(d,divisor)::text,'observations','[]'::jsonb);
  ELSE price=trading.crude_assessment_final_price(catalog,h.instrument_id,at_time,context,as_of);END IF;
  fact=fact||jsonb_build_object('price',price);
 END IF;
 IF prior.id IS NOT NULL THEN
  SELECT c.outcome->'calculation' INTO old_calculation FROM trading.crude_lifecycle_commands c
   WHERE(c.catalog_id,c.outcome->>'eventId')=(catalog,prior.id::text) AND c.outcome?'calculation' LIMIT 1;
  old_fact=old_calculation->'fact';
  IF fact=old_fact THEN RETURN old_calculation||jsonb_build_object('unchanged',true);END IF;
  IF command_kind NOT IN('receipt','determination') THEN RAISE EXCEPTION 'crude_correction_requires_reversal';END IF;
 END IF;
 IF version IS DISTINCT FROM(body->>'expectedVersion')::integer THEN RAISE EXCEPTION 'crude_conflict';END IF;
 IF version>=10000 THEN RAISE EXCEPTION 'crude_lifecycle_limit';END IF;
 IF EXISTS(SELECT 1 FROM trading.crude_operational_events e WHERE(e.catalog_id,e.trade_id)=(catalog,trade) AND e.effective_at>at_time)
 THEN RAISE EXCEPTION 'crude_backdated_unsupported';END IF;
 IF command_kind='receipt' THEN
  qty=(body->>'quantity')::numeric;
  IF qty IS NULL OR qty<=0 OR qty>=1e24 OR scale(trim_scale(qty))>18 OR body->'titleTransferred' IS DISTINCT FROM 'true'::jsonb
  OR at_time<i.delivery_from OR at_time>=i.delivery_to THEN RAISE EXCEPTION 'crude_receipt_input';END IF;
  IF prior.id IS NOT NULL AND(EXISTS(SELECT 1 FROM trading.crude_indexed_determinations x WHERE(x.catalog_id,x.receipt_id)=(catalog,prior.id))
   OR EXISTS(SELECT 1 FROM trading.crude_invoices x WHERE(x.catalog_id,x.receipt_id)=(catalog,prior.id))
   OR EXISTS(SELECT 1 FROM trading.crude_inventory_allocations x WHERE(x.catalog_id,x.receipt_id)=(catalog,prior.id)))
  THEN RAISE EXCEPTION 'crude_correction_requires_reversal';END IF;
  SELECT coalesce(sum(x.quantity),0) INTO used FROM trading.crude_receipts x WHERE(x.catalog_id,x.trade_id)=(catalog,trade)
   AND x.id IS DISTINCT FROM prior.id AND NOT EXISTS(SELECT 1 FROM trading.crude_receipts y WHERE(y.catalog_id,y.previous_id)=(catalog,x.id));
  IF used+qty>h.quantity THEN RAISE EXCEPTION 'crude_receipt_capacity';END IF;
  data=jsonb_build_object('quantity',trim_scale(qty)::text,'receiptRevision',coalesce((SELECT revision FROM trading.crude_receipts x WHERE(x.catalog_id,x.id)=(catalog,prior.id)),0)+1);
 ELSIF command_kind IN('determination','fee_invoice') THEN
  SELECT * INTO r FROM trading.crude_receipts x WHERE(x.catalog_id,x.id,x.trade_id)=(catalog,(body->>'receiptId')::uuid,trade);
  IF r.id IS NULL OR r.disposition<>'owned_inventory' OR EXISTS(SELECT 1 FROM trading.crude_receipts y WHERE(y.catalog_id,y.previous_id)=(catalog,r.id))
  THEN RAISE EXCEPTION 'crude_receipt_revision';END IF;
  PERFORM security.require_crude_event_context(catalog,r.id,context,at_time);
  IF command_kind='determination' THEN
   SELECT * INTO previous FROM trading.crude_indexed_determinations x WHERE(x.catalog_id,x.trade_id,x.receipt_id)=(catalog,trade,r.id) ORDER BY x.ordinal DESC LIMIT 1;
   SELECT * INTO total FROM trading.crude_indexed_determinations x WHERE(x.catalog_id,x.trade_id)=(catalog,trade) ORDER BY x.ordinal DESC LIMIT 1;
   IF stage=1 AND previous.id IS NOT NULL THEN RAISE EXCEPTION 'crude_indexed_stage';END IF;
   n=-(price->>'numerator')::numeric*r.quantity*1000000000000000000;d=(price->>'denominator')::numeric*1000000000000000000;
   divisor=gcd(abs(n),d);n=div(n,divisor);d=div(d,divisor);
   exact=trading.crude_exact_sum(coalesce(total.total_numerator,0),coalesce(total.total_denominator,1),n,d);
   exact=trading.crude_exact_sum(exact[1],exact[2],-coalesce(previous.entitlement_numerator,0),coalesce(previous.entitlement_denominator,1));
   rounded=trading.crude_round_exact_cash(exact[1],exact[2],places);contribution=rounded-coalesce(total.rounded_total,0);
   due=(body->>'dueAt')::timestamptz;
   IF due IS NULL OR due<'2000-01-01Z' OR due>='2100-01-01Z'
   OR(stage=1 AND due<>terms.provisional_due_at)
   OR(stage=2 AND coalesce(previous.stage,0)<>2 AND contribution<=0 AND(at_time AT TIME ZONE 'UTC')::date<=(terms.final_due_at AT TIME ZONE 'UTC')::date AND due<>terms.final_due_at)
   THEN RAISE EXCEPTION 'crude_indexed_due_date';END IF;
   data=jsonb_build_object('receiptId',r.id,'stage',stage,'price',price,'ordinal',coalesce(total.ordinal,0)+1,
    'previousReceiptId',previous.id,'previousTotalId',total.id,'entitlementNumerator',n::text,'entitlementDenominator',d::text,
    'totalNumerator',exact[1]::text,'totalDenominator',exact[2]::text,'roundedTotal',trim_scale(rounded)::text,
    'contribution',trim_scale(contribution)::text,'dueAt',due);
  ELSE
   IF i.handling_fee IS NULL OR i.handling_fee<0 OR i.handling_fee_direction NOT IN(-1,1) THEN RAISE EXCEPTION 'crude_indexed_fee';END IF;
   IF EXISTS(SELECT 1 FROM trading.crude_invoices x WHERE(x.catalog_id,x.receipt_id,x.slot)=(catalog,r.id,2)) THEN RAISE EXCEPTION 'crude_invoice_exists';END IF;
   SELECT * INTO last_fee FROM trading.crude_invoices x WHERE(x.catalog_id,x.trade_id,x.slot)=(catalog,trade,2) ORDER BY x.ordinal DESC LIMIT 1;
   used=coalesce(last_fee.cumulative_quantity,0);rounded=trading.crude_round_cash((used+r.quantity)*i.handling_fee,places)-trading.crude_round_cash(used*i.handling_fee,places);
   data=jsonb_build_object('receiptId',r.id,'ordinal',coalesce(last_fee.ordinal,0)+1,'previousId',last_fee.id,
    'quantity',trim_scale(r.quantity)::text,'cumulativeQuantity',trim_scale(used+r.quantity)::text,
    'exactAmount',trim_scale(r.quantity*i.handling_fee)::text,'amount',trim_scale(rounded)::text,'direction',i.handling_fee_direction,'dueAt',i.handling_fee_payment_at);
  END IF;
 ELSIF command_kind='document' THEN
  IF jsonb_typeof(body->'determinationIds') IS DISTINCT FROM 'array' OR jsonb_typeof(body->'adjusts') IS DISTINCT FROM 'array'
  OR jsonb_array_length(body->'determinationIds') NOT BETWEEN 1 AND 10000 THEN RAISE EXCEPTION 'crude_indexed_document';END IF;
  SELECT array_agg(x::uuid ORDER BY x::uuid) INTO ids FROM jsonb_array_elements_text(body->'determinationIds') x;
  SELECT coalesce(array_agg(x::uuid ORDER BY x::uuid),ARRAY[]::uuid[]) INTO adjusts FROM jsonb_array_elements_text(body->'adjusts') x;
  IF cardinality(ids)<>(SELECT count(DISTINCT x) FROM unnest(ids) x) OR cardinality(adjusts)<>(SELECT count(DISTINCT x) FROM unnest(adjusts) x)
  OR(SELECT count(*) FROM trading.crude_indexed_determinations x WHERE(x.catalog_id,x.trade_id)=(catalog,trade) AND x.id=ANY(ids))<>cardinality(ids)
  OR EXISTS(SELECT 1 FROM trading.crude_indexed_document_lines x WHERE x.catalog_id=catalog AND x.determination_id=ANY(ids))
  OR EXISTS(SELECT 1 FROM trading.crude_indexed_determinations x WHERE x.catalog_id=catalog AND x.id=ANY(ids) AND x.previous_receipt_id IS NOT NULL
   AND NOT x.previous_receipt_id=ANY(ids) AND NOT EXISTS(SELECT 1 FROM trading.crude_indexed_document_lines l WHERE(l.catalog_id,l.determination_id)=(catalog,x.previous_receipt_id)))
  THEN RAISE EXCEPTION 'crude_indexed_document';END IF;
  SELECT coalesce(array_agg(DISTINCT l.document_id ORDER BY l.document_id),ARRAY[]::uuid[]) INTO expected_adjusts FROM trading.crude_indexed_determinations x
   JOIN trading.crude_indexed_document_lines l ON(l.catalog_id,l.determination_id)=(x.catalog_id,x.previous_receipt_id)
   WHERE x.catalog_id=catalog AND x.id=ANY(ids) AND NOT x.previous_receipt_id=ANY(ids);
  IF adjusts IS DISTINCT FROM expected_adjusts THEN RAISE EXCEPTION 'crude_indexed_document';END IF;
  data=jsonb_build_object('determinationIds',to_jsonb(ids),'adjusts',to_jsonb(adjusts));
 ELSIF command_kind IN('payment','credit_application') THEN
  amount=(body->>'amount')::numeric;
  IF amount IS NULL OR amount=0 OR abs(amount)>=1e24 OR scale(trim_scale(amount))>places THEN RAISE EXCEPTION 'crude_indexed_payment';END IF;
  SELECT trading.crude_indexed_open(catalog,x.determination_id) INTO open_amount FROM trading.crude_indexed_document_lines x
   WHERE(x.catalog_id,x.trade_id,x.determination_id)=(catalog,trade,(body->>CASE command_kind WHEN 'payment' THEN 'determinationId' ELSE 'payableId' END)::uuid);
  IF command_kind='payment' THEN
   IF open_amount IS NULL OR sign(amount)<>sign(open_amount) OR abs(amount)>abs(open_amount) THEN RAISE EXCEPTION 'crude_indexed_payment';END IF;
   data=jsonb_build_object('determinationId',(body->>'determinationId')::uuid,'amount',trim_scale(amount)::text);
  ELSE
   SELECT trading.crude_indexed_open(catalog,x.determination_id) INTO other_open FROM trading.crude_indexed_document_lines x
    WHERE(x.catalog_id,x.trade_id,x.determination_id)=(catalog,trade,(body->>'receivableId')::uuid);
   IF amount<=0 OR open_amount IS NULL OR other_open IS NULL OR open_amount>=0 OR other_open<=0 OR amount> -open_amount OR amount>other_open
   THEN RAISE EXCEPTION 'crude_indexed_credit';END IF;
   data=jsonb_build_object('payableId',(body->>'payableId')::uuid,'receivableId',(body->>'receivableId')::uuid,'amount',trim_scale(amount)::text);
  END IF;
 ELSE
  SELECT * INTO fee FROM trading.crude_invoices x WHERE(x.catalog_id,x.id,x.trade_id,x.slot)=(catalog,(body->>'invoiceId')::uuid,trade,2);
  amount=(body->>'amount')::numeric;
  SELECT coalesce(sum(p.amount),0) INTO used FROM trading.crude_payments p WHERE(p.catalog_id,p.invoice_id)=(catalog,fee.id);
  IF fee.id IS NULL OR amount IS NULL OR amount=0 OR sign(amount)<>fee.direction OR scale(trim_scale(amount))>places OR abs(amount)>fee.amount-used
  THEN RAISE EXCEPTION 'crude_indexed_payment';END IF;
  data=jsonb_build_object('invoiceId',fee.id,'amount',trim_scale(abs(amount))::text,'direction',fee.direction);
 END IF;
 PERFORM security.require_crude_lifecycle(catalog,trade,false);
 RETURN jsonb_build_object('id',(body->>'operationId')::uuid,'tradeId',trade,'tradeRevision',h.revision,'instrumentId',h.instrument_id,
  'sideId',terms.side_id,'referenceCatalogId',terms.reference_catalog_id,'referenceRevisionId',terms.reference_revision_id,'quoteCode',terms.quote_code,
  'decimalPlaces',places,'version',version+1,'previousEventId',prior.id,'kind',command_kind,'effectiveAt',at_time,'unchanged',false,'fact',fact,'data',data);
END$$;

CREATE FUNCTION security.preview_crude_indexed_cash(catalog uuid,command_kind text,body jsonb,as_of timestamptz,context uuid) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog SET jit=off AS $$
DECLARE result jsonb;BEGIN
 result=trading.crude_indexed_candidate(catalog,command_kind,body,as_of,context);
 RETURN jsonb_build_object('calculation',result,'previewHash',encode(sha256(convert_to(result::text,'UTF8')),'hex'));
END$$;

CREATE FUNCTION security.record_crude_indexed_cash(catalog uuid,command_kind text,body jsonb,as_of timestamptz,context uuid) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog SET jit=off AS $$
DECLARE calculation jsonb;data jsonb;old jsonb;result jsonb;trade uuid=(body->>'tradeId')::uuid;operation uuid=(body->>'operationId')::uuid;
 identity uuid;actor uuid;publication integer;pin jsonb;event_kind text;currency text;
BEGIN
 PERFORM security.require_crude_lifecycle(catalog,trade,true);PERFORM pg_advisory_xact_lock(730849102);PERFORM security.require_crude_lifecycle(catalog,trade,true);
 old=security.crude_lifecycle_status(catalog,operation,body||jsonb_build_object('commandKind','indexed_'||command_kind));
 IF old?'eventId' THEN RETURN old;END IF;
 calculation=trading.crude_indexed_candidate(catalog,command_kind,body,as_of,context);data=calculation->'data';identity=(calculation->>'id')::uuid;
 IF calculation->>'unchanged'='false' THEN
  IF body->>'previewHash' IS DISTINCT FROM encode(sha256(convert_to(calculation::text,'UTF8')),'hex') THEN RAISE EXCEPTION 'crude_indexed_preview_changed';END IF;
  -- Do not admit a stale actual after a concurrent certified correction or an
  -- independent head was published outside the preview's knowledge prefix.
  IF command_kind='determination' AND data->>'stage'='2' AND EXISTS(
   SELECT 1 FROM jsonb_array_elements(data#>'{price,observations}') p JOIN market_data.observations o ON(o.catalog_id,o.id)=((p->>'sourceCatalogId')::uuid,(p->>'observationId')::uuid)
   JOIN market_data.observations n ON(n.catalog_id,n.definition_revision_id,n.series_id,n.source_code,n.role,n.observed_at)=
    (o.catalog_id,o.definition_revision_id,o.series_id,o.source_code,o.role,o.observed_at)
   WHERE n.id<>o.id AND NOT EXISTS(SELECT 1 FROM market_data.observations later WHERE(later.catalog_id,later.corrects_id)=(n.catalog_id,n.id)))
  THEN RAISE EXCEPTION 'crude_indexed_context';END IF;
  SELECT coalesce(max(publication_order),0)+1 INTO publication FROM trading.publications WHERE catalog_id=catalog;
  INSERT INTO trading.publications VALUES(catalog,publication,pg_current_xact_id());
  SELECT actor_id INTO actor FROM security.request_contexts WHERE backend_pid=pg_backend_pid() AND transaction_id=pg_current_xact_id_if_assigned() AND runtime_login=session_user;
  event_kind=CASE command_kind WHEN 'payment' THEN 'indexed_payment' WHEN 'fee_invoice' THEN 'invoice' WHEN 'fee_payment' THEN 'payment' ELSE command_kind END;
  INSERT INTO trading.crude_operational_events VALUES(catalog,identity,trade,(calculation->>'tradeRevision')::integer,(calculation->>'version')::integer,event_kind,
   btrim(body->>'businessKey'),'crude_indexed_receipt_cash_v1',(body->>'effectiveAt')::timestamptz,btrim(body->>'evidence'),context,actor,publication,(calculation->>'previousEventId')::uuid);
  IF command_kind='receipt' THEN
   INSERT INTO trading.crude_receipts VALUES(catalog,identity,trade,(data->>'receiptRevision')::integer,(calculation->>'previousEventId')::uuid,(data->>'quantity')::numeric,true,'owned_inventory',NULL,NULL);
  ELSIF command_kind='determination' THEN
   INSERT INTO trading.crude_assessment_prices VALUES(catalog,identity,(calculation->>'sideId')::uuid,(calculation->>'referenceCatalogId')::uuid,
    (calculation->>'referenceRevisionId')::uuid,calculation->>'quoteCode',(data->>'stage')::integer,(data#>>'{price,numerator}')::numeric,(data#>>'{price,denominator}')::numeric);
   FOR pin IN SELECT value FROM jsonb_array_elements(data#>'{price,observations}') LOOP
    INSERT INTO trading.crude_assessment_price_observations VALUES(catalog,identity,(pin->>'ordinal')::integer,(calculation->>'sideId')::uuid,
     (pin->>'scheduleId')::uuid,(pin->>'rowOrdinal')::integer,(pin->>'sourceCatalogId')::uuid,(pin->>'observationId')::uuid);
   END LOOP;
   INSERT INTO trading.crude_indexed_determinations VALUES(catalog,identity,trade,(calculation->>'tradeRevision')::integer,(calculation->>'instrumentId')::uuid,1,
    (calculation->>'sideId')::uuid,(data->>'receiptId')::uuid,identity,(data->>'stage')::integer,(data->>'ordinal')::integer,(data->>'previousReceiptId')::uuid,(data->>'previousTotalId')::uuid,
    (data->>'entitlementNumerator')::numeric,(data->>'entitlementDenominator')::numeric,(data->>'totalNumerator')::numeric,(data->>'totalDenominator')::numeric,
    (data->>'roundedTotal')::numeric,(data->>'contribution')::numeric,(data->>'dueAt')::timestamptz);
  ELSIF command_kind='document' THEN
   INSERT INTO trading.crude_indexed_documents VALUES(catalog,identity,trade,1);
   INSERT INTO trading.crude_indexed_document_lines SELECT catalog,identity,trade,1,x::uuid FROM jsonb_array_elements_text(data->'determinationIds') x;
   INSERT INTO trading.crude_indexed_document_adjustments SELECT catalog,identity,trade,1,x::uuid FROM jsonb_array_elements_text(data->'adjusts') x;
  ELSIF command_kind='payment' THEN
   INSERT INTO trading.crude_indexed_payments VALUES(catalog,identity,trade,1,(data->>'determinationId')::uuid,(data->>'amount')::numeric);
  ELSIF command_kind='credit_application' THEN
   INSERT INTO trading.crude_indexed_credit_applications VALUES(catalog,identity,trade,1,(data->>'payableId')::uuid,(data->>'receivableId')::uuid,(data->>'amount')::numeric);
  ELSIF command_kind='fee_invoice' THEN
   SELECT currency_code INTO STRICT currency FROM ref_data.quote_specifications q WHERE(q.catalog_id,q.revision_id,q.code)=
    ((calculation->>'referenceCatalogId')::uuid,(calculation->>'referenceRevisionId')::uuid,calculation->>'quoteCode');
   INSERT INTO trading.crude_invoices VALUES(catalog,identity,trade,(data->>'receiptId')::uuid,(calculation->>'instrumentId')::uuid,2,
    (data->>'ordinal')::integer,(data->>'previousId')::uuid,(data->>'quantity')::numeric,(data->>'cumulativeQuantity')::numeric,(data->>'exactAmount')::numeric,
    (data->>'amount')::numeric,(data->>'direction')::integer,(calculation->>'referenceCatalogId')::uuid,(calculation->>'referenceRevisionId')::uuid,currency,
    (calculation->>'decimalPlaces')::integer,'crude_cumulative_receipt_cash_v1',(data->>'dueAt')::timestamptz,NULL,NULL);
  ELSE INSERT INTO trading.crude_payments VALUES(catalog,identity,trade,(data->>'invoiceId')::uuid,(data->>'amount')::numeric,(data->>'direction')::integer);END IF;
 END IF;
 result=jsonb_build_object('operationId',operation,'tradeId',trade,'eventId',identity,'version',(calculation->>'version')::integer,
  'unchanged',(calculation->>'unchanged')::boolean,'calculation',calculation);
 SELECT actor_id INTO actor FROM security.request_contexts WHERE backend_pid=pg_backend_pid() AND transaction_id=pg_current_xact_id_if_assigned() AND runtime_login=session_user;
 INSERT INTO trading.crude_lifecycle_commands VALUES(catalog,operation,trade,actor,body||jsonb_build_object('commandKind','indexed_'||command_kind),result);
 PERFORM security.require_crude_lifecycle(catalog,trade,true);RETURN result;
END$$;

ALTER FUNCTION trading.crude_indexed_open(uuid,uuid) OWNER TO openetrm_security_owner;
ALTER FUNCTION trading.crude_indexed_fact(jsonb) OWNER TO openetrm_security_owner;
ALTER FUNCTION trading.crude_indexed_candidate(uuid,text,jsonb,timestamptz,uuid) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.preview_crude_indexed_cash(uuid,text,jsonb,timestamptz,uuid) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.record_crude_indexed_cash(uuid,text,jsonb,timestamptz,uuid) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION trading.crude_indexed_open(uuid,uuid),trading.crude_indexed_fact(jsonb),trading.crude_indexed_candidate(uuid,text,jsonb,timestamptz,uuid),
 security.preview_crude_indexed_cash(uuid,text,jsonb,timestamptz,uuid),security.record_crude_indexed_cash(uuid,text,jsonb,timestamptz,uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.preview_crude_indexed_cash(uuid,text,jsonb,timestamptz,uuid),security.record_crude_indexed_cash(uuid,text,jsonb,timestamptz,uuid) TO openetrm_runtime;
COMMIT;
