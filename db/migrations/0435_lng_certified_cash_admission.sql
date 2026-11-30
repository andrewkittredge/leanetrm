-- Reviewed, temporal and idempotent admission of certificates and component cash.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);

CREATE FUNCTION trading.lng_cash_instant(value text) RETURNS timestamptz
LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog AS $$
DECLARE result timestamptz;BEGIN
 IF value IS NULL OR value !~ '^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.(\d{1,6}|\d{6}0))?(Z|\+00:00)$'
 THEN RAISE EXCEPTION 'lng_cash_time';END IF;
 result=value::timestamptz;
 IF result<'2000-01-01Z' OR result>='2100-01-01Z' THEN RAISE EXCEPTION 'lng_cash_time';END IF;
 RETURN result;
END$$;
CREATE FUNCTION trading.lng_cash_fact(body jsonb) RETURNS jsonb
LANGUAGE plpgsql STABLE SET search_path=pg_catalog AS $$
DECLARE result jsonb=body-ARRAY['context','expectedRevision','expectedVersion','operationId','previewHash','businessKey','evidence'];key text;BEGIN
 FOREACH key IN ARRAY ARRAY['tradeId','certificateId','previousCertificateId','payableId','receivableId'] LOOP
  IF body?key THEN result=result||jsonb_build_object(key,(body->>key)::uuid);END IF;
 END LOOP;
 FOREACH key IN ARRAY ARRAY['quantity','amount'] LOOP
  IF body?key THEN result=result||jsonb_build_object(key,trim_scale((body->>key)::numeric)::text);END IF;
 END LOOP;
 FOREACH key IN ARRAY ARRAY['effectiveAt','completedAt','dueAt'] LOOP
  IF body?key THEN result=result||jsonb_build_object(key,extract(epoch FROM trading.lng_cash_instant(body->>key)));END IF;
 END LOOP;
 FOREACH key IN ARRAY ARRAY['determinationIds','adjusts'] LOOP
  IF body?key THEN result=result||jsonb_build_object(key,coalesce((SELECT jsonb_agg(x::uuid ORDER BY x::uuid) FROM jsonb_array_elements_text(body->key) x),'[]'::jsonb));END IF;
 END LOOP;
 IF body?'allocations' THEN result=result||jsonb_build_object('allocations',(SELECT jsonb_agg(jsonb_build_object(
  'determinationId',(x->>'determinationId')::uuid,'amount',trim_scale((x->>'amount')::numeric)::text) ORDER BY(x->>'determinationId')::uuid)
  FROM jsonb_array_elements(body->'allocations') x));END IF;
 RETURN result;
END$$;

CREATE FUNCTION trading.lng_cash_candidate(catalog uuid,command_kind text,body jsonb,as_of timestamptz,context uuid) RETURNS jsonb
LANGUAGE plpgsql SET search_path=pg_catalog SET jit=off AS $$
DECLARE trade uuid;h trading.lng_trade_revisions;i trading.lng_instruments;prior trading.lng_operational_events;
 certificate trading.lng_cargo_certificates;previous trading.lng_cash_determinations;input ref_data.quantity_specifications;
 conversion ref_data.lng_mass_energy_conversions;component jsonb;data jsonb='{}';fact jsonb;old_calculation jsonb;fields text[];
 version integer;places integer;selected_slot integer;at_time timestamptz;completed timestamptz;due timestamptz;selected_stage text;
 qty numeric;energy numeric;exact numeric;rounded numeric;amount numeric;part numeric;total numeric;open_amount numeric;other_open numeric;
 ids uuid[];adjusts uuid[];expected_adjusts uuid[];allocation jsonb;
BEGIN
 fields=CASE command_kind WHEN 'certificate' THEN ARRAY['stage','quantity','quantityCode','quantityUnit','conversionCode','previousCertificateId','quality','qualityEvidence','completedAt']
 WHEN 'determination' THEN ARRAY['slot','certificateId','dueAt'] WHEN 'document' THEN ARRAY['slot','determinationIds','adjusts']
 WHEN 'payment' THEN ARRAY['slot','amount','allocations'] WHEN 'credit_application' THEN ARRAY['slot','payableId','receivableId','amount'] END;
 IF fields IS NULL OR pg_column_size(body||jsonb_build_object('commandKind',command_kind,'previewHash',repeat('0',64)))>16384
 OR jsonb_typeof(body) IS DISTINCT FROM 'object' OR NOT(body?&fields)
 OR NOT(body?&ARRAY['context','tradeId','expectedRevision','expectedVersion','operationId','businessKey','profile','effectiveAt','evidence'])
 OR EXISTS(SELECT 1 FROM jsonb_object_keys(body) k WHERE NOT k=ANY(fields||ARRAY['context','tradeId','expectedRevision','expectedVersion','operationId','businessKey','profile','effectiveAt','evidence','previewHash']))
 OR(body?'previewHash' AND(jsonb_typeof(body->'previewHash') IS DISTINCT FROM 'string' OR body->>'previewHash' !~ '^[0-9a-f]{64}$'))
 OR body->>'profile' IS DISTINCT FROM 'fixed_certified_cargo_cash_v1'
 OR jsonb_typeof(body->'context') IS DISTINCT FROM 'object' OR NOT(body->'context'?&ARRAY['convention','effectiveOn','knowledgeMode','retained'])
 OR EXISTS(SELECT 1 FROM jsonb_object_keys(body->'context') k WHERE k NOT IN('convention','effectiveOn','knowledgeMode','retained'))
 OR body#>>'{context,convention}' IS DISTINCT FROM 'facility_business_date_end_utc_v1'
 OR body#>>'{context,knowledgeMode}' IS DISTINCT FROM 'current' OR body#>'{context,retained}' IS DISTINCT FROM 'null'::jsonb
 OR(body#>>'{context,effectiveOn}')::date IS DISTINCT FROM(as_of AT TIME ZONE 'UTC')::date
 OR jsonb_typeof(body->'expectedRevision') IS DISTINCT FROM 'number' OR jsonb_typeof(body->'expectedVersion') IS DISTINCT FROM 'number'
 OR coalesce(length(btrim(body->>'businessKey')),0) NOT BETWEEN 1 AND 128 OR coalesce(length(btrim(body->>'evidence')),0) NOT BETWEEN 1 AND 500
 OR(body->>'operationId')::uuid IS NULL OR(body->>'operationId')::uuid='00000000-0000-0000-0000-000000000000'::uuid
 THEN RAISE EXCEPTION 'lng_cash_input';END IF;
 trade=(body->>'tradeId')::uuid;at_time=trading.lng_cash_instant(body->>'effectiveAt');
 IF as_of IS NULL OR NOT isfinite(as_of) OR at_time>as_of OR NOT EXISTS(
  SELECT 1 FROM security.operation_knowledge k JOIN security.operation_trading t ON(t.catalog_id,t.context_id)=(k.catalog_id,k.id)
  WHERE(k.catalog_id,k.id,k.effective_on)=(catalog,context,(as_of AT TIME ZONE 'UTC')::date)) THEN RAISE EXCEPTION 'lng_cash_context';END IF;
 PERFORM security.require_lng_cash(catalog,trade,false);
 SELECT * INTO STRICT h FROM trading.lng_trade_revisions r WHERE(r.catalog_id,r.trade_id)=(catalog,trade);
 SELECT * INTO STRICT i FROM trading.lng_instruments r WHERE(r.catalog_id,r.instrument_id)=(catalog,h.instrument_id);
 IF h.revision IS DISTINCT FROM(body->>'expectedRevision')::integer OR h.effective_at>at_time THEN RAISE EXCEPTION 'lng_cash_conflict';END IF;
 -- A selected knowledge prefix must contain the booked trade and every current
 -- operational fact. A concurrent certificate cannot be hidden by an older cut.
 IF EXISTS(SELECT publication_order FROM trading.lng_operational_events e WHERE(e.catalog_id,e.trade_id)=(catalog,trade)
  UNION ALL SELECT h.publication_order UNION ALL SELECT i.publication_order EXCEPT
  SELECT r.publication_order FROM trading.knowledge_receipts r JOIN security.operation_trading t ON t.catalog_id=r.catalog_id
  JOIN security.operation_knowledge k ON(k.catalog_id,k.id)=(t.catalog_id,t.context_id)
  WHERE(k.catalog_id,k.id)=(catalog,context) AND r.publication_order<=t.known_through AND r.known_from<=k.known_at)
 THEN RAISE EXCEPTION 'lng_cash_context';END IF;
 PERFORM security.read_instrument_side_schedule_headers(catalog,h.instrument_id,context,as_of);
 SELECT cu.display_minor_units INTO STRICT places FROM market_data.lng_valuation_assignments a
 JOIN market_data.curves c ON(c.catalog_id,c.revision_id,c.code)=(a.catalog_id,a.revision_id,a.curve_code)
 JOIN ref_data.quote_specifications q ON(q.catalog_id,q.revision_id,q.code)=(c.reference_catalog_id,c.reference_revision_id,c.quote_code)
 JOIN ref_data.currencies cu ON(cu.catalog_id,cu.revision_id,cu.code)=(q.catalog_id,q.revision_id,q.currency_code)
 WHERE(a.catalog_id,a.revision_id,a.code)=(i.catalog_id,i.definition_revision_id,i.assignment_code);
 IF command_kind<>'certificate' THEN
  selected_slot=(body->>'slot')::integer;component=trading.lng_cash_component(catalog,h.instrument_id,selected_slot);
  IF jsonb_typeof(body->'slot') IS DISTINCT FROM 'number' OR selected_slot NOT BETWEEN 1 AND 3 OR component IS NULL THEN RAISE EXCEPTION 'lng_cash_component';END IF;
 END IF;
 SELECT coalesce(max(e.version),0) INTO version FROM trading.lng_operational_events e WHERE(e.catalog_id,e.trade_id)=(catalog,trade);
 fact=trading.lng_cash_fact(body);
 SELECT * INTO prior FROM trading.lng_operational_events e WHERE(e.catalog_id,e.trade_id,e.kind,e.business_key)=
 (catalog,trade,command_kind,btrim(body->>'businessKey')) ORDER BY e.version DESC LIMIT 1;
 IF prior.id IS NOT NULL THEN
  SELECT c.outcome->'calculation' INTO STRICT old_calculation FROM trading.lng_cash_commands c WHERE(c.catalog_id,c.operation_id)=(catalog,prior.id);
  IF fact=old_calculation->'fact' THEN RETURN old_calculation||jsonb_build_object('unchanged',true);END IF;
  IF command_kind NOT IN('certificate','determination') THEN RAISE EXCEPTION 'lng_cash_correction_requires_credit';END IF;
 END IF;
 IF version IS DISTINCT FROM(body->>'expectedVersion')::integer THEN RAISE EXCEPTION 'lng_cash_conflict';END IF;
 IF version>=10000 THEN RAISE EXCEPTION 'lng_cash_limit';END IF;
 IF EXISTS(SELECT 1 FROM trading.lng_operational_events e WHERE(e.catalog_id,e.trade_id)=(catalog,trade) AND e.effective_at>at_time)
 THEN RAISE EXCEPTION 'lng_cash_backdated_unsupported';END IF;
 IF command_kind='certificate' THEN
  selected_stage=body->>'stage';qty=(body->>'quantity')::numeric;completed=trading.lng_cash_instant(body->>'completedAt');
  IF selected_stage IS NULL OR selected_stage NOT IN('load','discharge') OR qty IS NULL OR qty<=0 OR qty>=1e24 OR scale(trim_scale(qty))>18
  OR body->>'quality' IS NULL OR body->>'quality' NOT IN('conforming','off_specification','unassessed')
  OR coalesce(length(btrim(body->>'qualityEvidence')),0) NOT BETWEEN 1 AND 4096 OR completed>at_time
  THEN RAISE EXCEPTION 'lng_certificate_input';END IF;
  SELECT * INTO certificate FROM trading.lng_cargo_certificates c WHERE(c.catalog_id,c.trade_id,c.stage)=(catalog,trade,selected_stage) ORDER BY c.revision DESC LIMIT 1;
  IF certificate.id IS DISTINCT FROM(body->>'previousCertificateId')::uuid THEN RAISE EXCEPTION 'lng_cash_conflict';END IF;
  IF prior.id IS NOT NULL AND NOT EXISTS(SELECT 1 FROM trading.lng_cargo_certificates c WHERE(c.catalog_id,c.id,c.stage)=(catalog,prior.id,selected_stage))
  THEN RAISE EXCEPTION 'lng_certificate_history';END IF;
  SELECT * INTO input FROM ref_data.quantity_specifications q WHERE(q.catalog_id,q.revision_id,q.code,q.unit_code)=
   (i.reference_catalog_id,i.reference_revision_id,body->>'quantityCode',body->>'quantityUnit');
  IF NOT FOUND THEN RAISE EXCEPTION 'lng_quantity';END IF;
  IF input.code=i.energy_quantity_code THEN
   IF body->'conversionCode' IS DISTINCT FROM 'null'::jsonb THEN RAISE EXCEPTION 'lng_quantity_conversion';END IF;
   energy=qty;
  ELSE
   IF selected_stage<>'discharge' THEN RAISE EXCEPTION 'lng_certificate_stage';END IF;
   SELECT * INTO conversion FROM ref_data.lng_mass_energy_conversions f WHERE(f.catalog_id,f.revision_id,f.code,f.product_code,f.mass_quantity_code,f.energy_quantity_code)=
    (i.reference_catalog_id,i.reference_revision_id,body->>'conversionCode',i.product_code,input.code,i.energy_quantity_code);
   IF NOT FOUND OR input.basis_code<>'discharge_mass' OR input.dimension_code<>'mass' THEN RAISE EXCEPTION 'lng_quantity_conversion';END IF;
   energy=qty*conversion.energy_per_mass;
  END IF;
  IF energy<=0 OR energy>=1e24 OR scale(trim_scale(energy))>18 THEN RAISE EXCEPTION 'lng_quantity_precision';END IF;
  data=jsonb_build_object('stage',selected_stage,'revision',coalesce(certificate.revision,0)+1,'previousId',certificate.id,
   'quantityCode',input.code,'conversionCode',conversion.code,'originalQuantity',trim_scale(qty)::text,'grossEnergy',trim_scale(energy)::text,
   'quality',body->>'quality','qualityEvidence',btrim(body->>'qualityEvidence'),'completedAt',completed);
 ELSIF command_kind='determination' THEN
  SELECT * INTO certificate FROM trading.lng_cargo_certificates c WHERE(c.catalog_id,c.id,c.trade_id)=(catalog,(body->>'certificateId')::uuid,trade);
  IF certificate.id IS NULL THEN RAISE EXCEPTION 'lng_certificate_history';END IF;
  IF certificate.stage<>component->>'stage' THEN RAISE EXCEPTION 'lng_cash_stage';END IF;
  IF EXISTS(SELECT 1 FROM trading.lng_cargo_certificates c WHERE(c.catalog_id,c.previous_id)=(catalog,certificate.id)) THEN RAISE EXCEPTION 'lng_cash_conflict';END IF;
  IF certificate.quality<>'conforming' THEN RAISE EXCEPTION 'lng_cash_quality';END IF;
  SELECT * INTO previous FROM trading.lng_cash_determinations d WHERE(d.catalog_id,d.trade_id,d.slot)=(catalog,trade,selected_slot) ORDER BY d.ordinal DESC LIMIT 1;
  IF previous.id IS NOT NULL AND certificate.revision<=(SELECT c.revision FROM trading.lng_cargo_certificates c WHERE(c.catalog_id,c.id)=(catalog,previous.certificate_id))
  THEN RAISE EXCEPTION 'lng_cash_history';END IF;
  due=trading.lng_cash_instant(body->>'dueAt');
  IF previous.id IS NULL AND due<>(component->>'dueAt')::timestamptz THEN RAISE EXCEPTION 'lng_cash_due';END IF;
  exact=(component->>'amount')::numeric*(component->>'direction')::integer;
  IF component->>'basis'='certified_energy' THEN exact=exact*certificate.gross_energy;END IF;
  rounded=trading.round_currency_minor_units(exact,places);
  IF abs(rounded)>=1e24 OR abs(rounded-coalesce(previous.rounded_total,0))>=1e24 THEN RAISE EXCEPTION 'lng_cash_amount';END IF;
  data=jsonb_build_object('slot',selected_slot,'sideId',component->'sideId','scheduleId',component->'scheduleId','stage',certificate.stage,'certificateId',certificate.id,
   'ordinal',coalesce(previous.ordinal,0)+1,'previousId',previous.id,'exactAmount',trim_scale(exact)::text,'roundedTotal',trim_scale(rounded)::text,
   'contribution',trim_scale(rounded-coalesce(previous.rounded_total,0))::text,'dueAt',due);
 ELSIF command_kind='document' THEN
  IF jsonb_typeof(body->'determinationIds') IS DISTINCT FROM 'array' OR jsonb_typeof(body->'adjusts') IS DISTINCT FROM 'array'
  OR jsonb_array_length(body->'determinationIds') NOT BETWEEN 1 AND 128 THEN RAISE EXCEPTION 'lng_cash_document';END IF;
  SELECT array_agg(x::uuid ORDER BY x::uuid) INTO ids FROM jsonb_array_elements_text(body->'determinationIds') x;
  SELECT coalesce(array_agg(x::uuid ORDER BY x::uuid),ARRAY[]::uuid[]) INTO adjusts FROM jsonb_array_elements_text(body->'adjusts') x;
  IF cardinality(ids)<>(SELECT count(DISTINCT x) FROM unnest(ids) x) OR cardinality(adjusts)<>(SELECT count(DISTINCT x) FROM unnest(adjusts) x)
  OR(SELECT count(*) FROM trading.lng_cash_determinations d WHERE(d.catalog_id,d.trade_id,d.slot)=(catalog,trade,selected_slot) AND d.id=ANY(ids))<>cardinality(ids)
  OR EXISTS(SELECT 1 FROM trading.lng_cash_document_lines l WHERE l.catalog_id=catalog AND l.determination_id=ANY(ids))
  OR EXISTS(SELECT 1 FROM trading.lng_cash_determinations d WHERE d.catalog_id=catalog AND d.id=ANY(ids) AND d.previous_id IS NOT NULL AND NOT d.previous_id=ANY(ids)
   AND NOT EXISTS(SELECT 1 FROM trading.lng_cash_document_lines l WHERE(l.catalog_id,l.determination_id)=(catalog,d.previous_id)))
  THEN RAISE EXCEPTION 'lng_cash_document';END IF;
  SELECT coalesce(array_agg(DISTINCT l.document_id ORDER BY l.document_id),ARRAY[]::uuid[]) INTO expected_adjusts FROM trading.lng_cash_determinations d
   JOIN trading.lng_cash_document_lines l ON(l.catalog_id,l.determination_id)=(d.catalog_id,d.previous_id)
   WHERE d.catalog_id=catalog AND d.id=ANY(ids) AND NOT d.previous_id=ANY(ids);
  IF adjusts IS DISTINCT FROM expected_adjusts THEN RAISE EXCEPTION 'lng_cash_document';END IF;
  data=jsonb_build_object('slot',selected_slot,'determinationIds',to_jsonb(ids),'adjusts',to_jsonb(adjusts));
 ELSE
  amount=(body->>'amount')::numeric;
  IF amount IS NULL OR amount=0 OR abs(amount)>=1e24 OR scale(trim_scale(amount))>places THEN RAISE EXCEPTION 'lng_cash_payment';END IF;
  IF command_kind='payment' THEN
   IF jsonb_typeof(body->'allocations') IS DISTINCT FROM 'array' OR jsonb_array_length(body->'allocations') NOT BETWEEN 1 AND 128
   THEN RAISE EXCEPTION 'lng_cash_payment';END IF;
   ids=ARRAY[]::uuid[];total=0;
   FOR allocation IN SELECT value FROM jsonb_array_elements(body->'allocations') LOOP
    IF jsonb_typeof(allocation) IS DISTINCT FROM 'object' OR NOT(allocation?&ARRAY['determinationId','amount'])
     OR allocation-ARRAY['determinationId','amount']<>'{}'::jsonb OR(allocation->>'determinationId')::uuid=ANY(ids)
    THEN RAISE EXCEPTION 'lng_cash_payment';END IF;
    part=(allocation->>'amount')::numeric;
    SELECT trading.lng_cash_open(catalog,l.determination_id) INTO open_amount FROM trading.lng_cash_document_lines l
     WHERE(l.catalog_id,l.trade_id,l.slot,l.determination_id)=(catalog,trade,selected_slot,(allocation->>'determinationId')::uuid);
    IF part IS NULL OR part=0 OR scale(trim_scale(part))>places OR sign(part)<>sign(amount) OR open_amount IS NULL
     OR sign(part)<>sign(open_amount) OR abs(part)>abs(open_amount) THEN RAISE EXCEPTION 'lng_cash_payment';END IF;
    ids=array_append(ids,(allocation->>'determinationId')::uuid);total=total+part;
   END LOOP;
   IF total<>amount THEN RAISE EXCEPTION 'lng_cash_payment';END IF;
   data=jsonb_build_object('slot',selected_slot,'amount',trim_scale(amount)::text,'allocations',fact->'allocations');
  ELSE
   SELECT trading.lng_cash_open(catalog,l.determination_id) INTO open_amount FROM trading.lng_cash_document_lines l
    WHERE(l.catalog_id,l.trade_id,l.slot,l.determination_id)=(catalog,trade,selected_slot,(body->>'payableId')::uuid);
   SELECT trading.lng_cash_open(catalog,l.determination_id) INTO other_open FROM trading.lng_cash_document_lines l
    WHERE(l.catalog_id,l.trade_id,l.slot,l.determination_id)=(catalog,trade,selected_slot,(body->>'receivableId')::uuid);
   IF amount<=0 OR open_amount IS NULL OR other_open IS NULL OR open_amount>=0 OR other_open<=0 OR amount> -open_amount OR amount>other_open
   THEN RAISE EXCEPTION 'lng_cash_credit';END IF;
   data=jsonb_build_object('slot',selected_slot,'payableId',(body->>'payableId')::uuid,'receivableId',(body->>'receivableId')::uuid,'amount',trim_scale(amount)::text);
  END IF;
 END IF;
 PERFORM security.require_lng_cash(catalog,trade,false);
 RETURN jsonb_build_object('id',(body->>'operationId')::uuid,'tradeId',trade,'tradeRevision',h.revision,'instrumentId',h.instrument_id,
  'referenceCatalogId',i.reference_catalog_id,'referenceRevisionId',i.reference_revision_id,'productCode',i.product_code,'energyQuantityCode',i.energy_quantity_code,
  'version',version+1,'kind',command_kind,'effectiveAt',at_time,'unchanged',false,'fact',fact,'data',data);
END$$;
CREATE FUNCTION security.preview_lng_cash(catalog uuid,command_kind text,body jsonb,as_of timestamptz,context uuid) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog SET jit=off AS $$
DECLARE result jsonb;BEGIN
 result=trading.lng_cash_candidate(catalog,command_kind,body,as_of,context);
 RETURN jsonb_build_object('calculation',result,'previewHash',encode(sha256(convert_to(result::text,'UTF8')),'hex'));
END$$;
CREATE FUNCTION security.record_lng_cash(catalog uuid,command_kind text,body jsonb,as_of timestamptz,context uuid) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog SET jit=off AS $$
DECLARE calculation jsonb;data jsonb;old jsonb;result jsonb;trade uuid=(body->>'tradeId')::uuid;operation uuid=(body->>'operationId')::uuid;
 identity uuid;actor uuid;publication integer;instrument uuid;slot integer;
BEGIN
 PERFORM security.require_lng_cash(catalog,trade,true);PERFORM pg_advisory_xact_lock(730849102);PERFORM security.require_lng_cash(catalog,trade,true);
 old=security.lng_cash_status(catalog,operation,body||jsonb_build_object('commandKind',command_kind));
 IF old?'eventId' THEN RETURN old;END IF;
 calculation=trading.lng_cash_candidate(catalog,command_kind,body,as_of,context);data=calculation->'data';identity=(calculation->>'id')::uuid;
 SELECT actor_id INTO actor FROM security.request_contexts WHERE backend_pid=pg_backend_pid() AND transaction_id=pg_current_xact_id_if_assigned() AND runtime_login=session_user;
 IF calculation->>'unchanged'='false' THEN
  IF body->>'previewHash' IS DISTINCT FROM encode(sha256(convert_to(calculation::text,'UTF8')),'hex') THEN RAISE EXCEPTION 'lng_cash_preview_changed';END IF;
  instrument=(calculation->>'instrumentId')::uuid;slot=(data->>'slot')::integer;
  SELECT coalesce(max(publication_order),0)+1 INTO publication FROM trading.publications WHERE catalog_id=catalog;
  INSERT INTO trading.publications VALUES(catalog,publication,pg_current_xact_id());
  INSERT INTO trading.lng_operational_events(catalog_id,id,trade_id,trade_revision,instrument_id,version,kind,business_key,effective_at,evidence,context_id,actor_id,publication_order)
   VALUES(catalog,identity,trade,(calculation->>'tradeRevision')::integer,instrument,(calculation->>'version')::integer,command_kind,
   btrim(body->>'businessKey'),(calculation->>'effectiveAt')::timestamptz,btrim(body->>'evidence'),context,actor,publication);
  IF command_kind='certificate' THEN
   INSERT INTO trading.lng_cargo_certificates VALUES(catalog,identity,trade,instrument,0,data->>'stage',(data->>'revision')::integer,(data->>'previousId')::uuid,
    (calculation->>'referenceCatalogId')::uuid,(calculation->>'referenceRevisionId')::uuid,calculation->>'productCode',data->>'quantityCode',calculation->>'energyQuantityCode',
    data->>'conversionCode',(data->>'originalQuantity')::numeric,(data->>'grossEnergy')::numeric,data->>'quality',data->>'qualityEvidence',(data->>'completedAt')::timestamptz);
  ELSIF command_kind='determination' THEN
   INSERT INTO trading.lng_cash_determinations VALUES(catalog,identity,trade,instrument,slot,(data->>'sideId')::uuid,(data->>'scheduleId')::uuid,
    (data->>'certificateId')::uuid,data->>'stage',(data->>'ordinal')::integer,(data->>'previousId')::uuid,(data->>'exactAmount')::numeric,
    (data->>'roundedTotal')::numeric,(data->>'contribution')::numeric,(data->>'dueAt')::timestamptz);
  ELSIF command_kind='document' THEN
   INSERT INTO trading.lng_cash_documents VALUES(catalog,identity,trade,instrument,slot);
   INSERT INTO trading.lng_cash_document_lines SELECT catalog,identity,trade,instrument,slot,x::uuid FROM jsonb_array_elements_text(data->'determinationIds') x;
   INSERT INTO trading.lng_cash_document_adjustments SELECT catalog,identity,trade,instrument,slot,x::uuid FROM jsonb_array_elements_text(data->'adjusts') x;
  ELSIF command_kind='payment' THEN
   INSERT INTO trading.lng_cash_payments VALUES(catalog,identity,trade,instrument,slot,(data->>'amount')::numeric);
   INSERT INTO trading.lng_cash_payment_allocations SELECT catalog,identity,trade,instrument,slot,(x->>'determinationId')::uuid,(x->>'amount')::numeric FROM jsonb_array_elements(data->'allocations') x;
  ELSE
   INSERT INTO trading.lng_cash_credit_applications VALUES(catalog,identity,trade,instrument,slot,(data->>'payableId')::uuid,(data->>'receivableId')::uuid,(data->>'amount')::numeric);
  END IF;
 END IF;
 result=jsonb_build_object('operationId',operation,'tradeId',trade,'eventId',identity,'version',(calculation->>'version')::integer,
  'unchanged',(calculation->>'unchanged')::boolean,'calculation',calculation);
 INSERT INTO trading.lng_cash_commands VALUES(catalog,operation,trade,actor,body||jsonb_build_object('commandKind',command_kind),result);
 PERFORM security.require_lng_cash(catalog,trade,true);RETURN result;
END$$;
DO $$DECLARE signature text;BEGIN
 FOREACH signature IN ARRAY ARRAY['trading.lng_cash_instant(text)','trading.lng_cash_fact(jsonb)','trading.lng_cash_candidate(uuid,text,jsonb,timestamptz,uuid)',
  'security.preview_lng_cash(uuid,text,jsonb,timestamptz,uuid)','security.record_lng_cash(uuid,text,jsonb,timestamptz,uuid)'] LOOP
  EXECUTE format('ALTER FUNCTION %s OWNER TO openetrm_security_owner',signature);
  EXECUTE format('REVOKE ALL ON FUNCTION %s FROM PUBLIC',signature);
 END LOOP;
END$$;
GRANT EXECUTE ON FUNCTION security.preview_lng_cash(uuid,text,jsonb,timestamptz,uuid),security.record_lng_cash(uuid,text,jsonb,timestamptz,uuid) TO openetrm_runtime;
COMMIT;
