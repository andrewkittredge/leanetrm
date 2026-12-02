-- D508 (Increment 2 / D510): certified revisioned per-product volatility surface bindings in market_data,
-- bound surface freshness reader, immutable retained risk-job surface pinning (risk.job_vol_surfaces),
-- and attempt-fenced worker surface reads. Adds zero xid8 columns (reuses trading.publications /
-- trading.knowledge_receipts) and fabricates zero synthetic bindings.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT 1 FROM security.epoch WHERE id FOR UPDATE;
SELECT pg_advisory_xact_lock(730849102);

-- 1. Certified revisioned per-product volatility surface bindings (market_data).
CREATE TABLE market_data.vol_surface_bindings(
 catalog_id uuid NOT NULL REFERENCES market_data.catalogs(id),
 id uuid NOT NULL,
 reference_catalog_id uuid NOT NULL,
 reference_revision_id uuid NOT NULL,
 product_code ref_data.code NOT NULL,
 revision integer NOT NULL CHECK(revision>0),
 previous_id uuid,
 definition_id uuid NOT NULL,
 definition_version integer NOT NULL CHECK(definition_version BETWEEN 1 AND 64),
 effective_at ref_data.instant,
 publication_order integer NOT NULL,
 actor_id uuid NOT NULL REFERENCES security.principals(id),
 request_id uuid NOT NULL,
 reason text NOT NULL CHECK(length(btrim(reason)) BETWEEN 1 AND 500),
 PRIMARY KEY(catalog_id,id),
 UNIQUE(catalog_id,reference_catalog_id,reference_revision_id,product_code,revision),
 UNIQUE(catalog_id,id,reference_catalog_id,reference_revision_id,product_code),
 UNIQUE(catalog_id,publication_order),
 FOREIGN KEY(reference_catalog_id,reference_revision_id,product_code) REFERENCES ref_data.futures_option_products(catalog_id,revision_id,code),
 FOREIGN KEY(catalog_id,previous_id) REFERENCES market_data.vol_surface_bindings(catalog_id,id),
 FOREIGN KEY(catalog_id,definition_id,definition_version) REFERENCES market_data.vol_surface_definition_versions(catalog_id,definition_id,version),
 FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order),
 CHECK((revision=1)=(previous_id IS NULL))
);

CREATE TABLE market_data.vol_surface_binding_commands(
 catalog_id uuid NOT NULL REFERENCES market_data.catalogs(id),
 actor_id uuid NOT NULL REFERENCES security.principals(id),
 request_id uuid NOT NULL,
 command jsonb NOT NULL,
 binding_id uuid NOT NULL,
 outcome jsonb NOT NULL,
 source_inputs jsonb NOT NULL,
 source_as_of ref_data.instant NOT NULL,
 authority_until timestamptz NOT NULL,
 PRIMARY KEY(catalog_id,actor_id,request_id),
 FOREIGN KEY(catalog_id,binding_id) REFERENCES market_data.vol_surface_bindings(catalog_id,id)
);

CREATE FUNCTION market_data.guard_vol_surface_bindings() RETURNS trigger
LANGUAGE plpgsql SET search_path=pg_catalog AS $$
DECLARE target market_data.vol_surface_definition_versions;prev market_data.vol_surface_bindings;
BEGIN
 IF TG_OP IN('UPDATE','DELETE') THEN RAISE EXCEPTION 'vol_surface_binding_immutable' USING ERRCODE='55000'; END IF;
 SELECT * INTO target FROM market_data.vol_surface_definition_versions v
  WHERE(v.catalog_id,v.definition_id,v.version)=(NEW.catalog_id,NEW.definition_id,NEW.definition_version);
 IF NOT FOUND OR target.state IS DISTINCT FROM 'published'
  OR(target.reference_catalog_id,target.reference_revision_id,target.product_code)
    IS DISTINCT FROM(NEW.reference_catalog_id,NEW.reference_revision_id,NEW.product_code)
 THEN RAISE EXCEPTION 'vol_surface_binding_source' USING ERRCODE='42501'; END IF;
 IF NEW.previous_id IS NOT NULL THEN
  SELECT * INTO prev FROM market_data.vol_surface_bindings b WHERE(b.catalog_id,b.id)=(NEW.catalog_id,NEW.previous_id);
  IF NOT FOUND OR(prev.reference_catalog_id,prev.reference_revision_id,prev.product_code)
    IS DISTINCT FROM(NEW.reference_catalog_id,NEW.reference_revision_id,NEW.product_code)
   OR prev.revision<>NEW.revision-1
  THEN RAISE EXCEPTION 'vol_surface_binding_stale'; END IF;
  IF prev.effective_at IS NOT NULL AND(NEW.effective_at IS NULL OR NEW.effective_at<prev.effective_at)
  THEN RAISE EXCEPTION 'vol_surface_binding_time'; END IF;
 END IF;
 RETURN NEW;
END$$;

CREATE TRIGGER guard_vol_surface_bindings BEFORE INSERT OR UPDATE OR DELETE
 ON market_data.vol_surface_bindings FOR EACH ROW EXECUTE FUNCTION market_data.guard_vol_surface_bindings();
CREATE TRIGGER immutable_vol_surface_binding_commands BEFORE UPDATE OR DELETE
 ON market_data.vol_surface_binding_commands FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt();

DO $$DECLARE t text; BEGIN
 FOREACH t IN ARRAY ARRAY['vol_surface_bindings','vol_surface_binding_commands'] LOOP
  EXECUTE format('ALTER TABLE market_data.%I OWNER TO openetrm_security_owner',t);
  EXECUTE format('ALTER TABLE market_data.%I ENABLE ROW LEVEL SECURITY',t);
  EXECUTE format('ALTER TABLE market_data.%I FORCE ROW LEVEL SECURITY',t);
  EXECUTE format('REVOKE ALL ON TABLE market_data.%I FROM PUBLIC,openetrm_runtime,openetrm_risk_worker',t);
  EXECUTE format('GRANT SELECT,INSERT ON TABLE market_data.%I TO openetrm_security_owner',t);
  EXECUTE format('CREATE POLICY internal_content ON market_data.%I FOR ALL TO openetrm_security_owner USING(true) WITH CHECK(true)',t);
 END LOOP;
END$$;

-- 2. Authority & helper functions for product bindings (ReadMarketData / SealMarketDefinitions; zero ReadTrades).
CREATE FUNCTION security.vol_surface_binding_authority(catalog uuid,writing boolean) RETURNS timestamptz
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE candidate timestamptz;deadline timestamptz;permission text;
BEGIN
 PERFORM 1 FROM security.epoch WHERE id=true FOR SHARE;
 IF writing IS NULL OR pg_has_role(session_user,'openetrm_risk_worker','MEMBER')
  OR writing AND security.current_write_context() IS NOT TRUE
  OR writing AND EXISTS(SELECT 1 FROM security.request_contexts c JOIN security.principals p ON p.id=c.actor_id
    WHERE c.backend_pid=pg_backend_pid() AND c.transaction_id=pg_current_xact_id_if_assigned()
      AND c.runtime_login=session_user AND c.expires_at>clock_timestamp() AND p.kind='agent')
 THEN RAISE EXCEPTION 'vol_surface_binding_denied' USING ERRCODE='42501'; END IF;
 FOREACH permission IN ARRAY CASE WHEN writing THEN ARRAY['ReadMarketData','SealMarketDefinitions'] ELSE ARRAY['ReadMarketData'] END LOOP
  candidate=security.authority_until(permission);
  IF candidate IS NULL OR NOT isfinite(candidate) OR clock_timestamp()>=candidate
   OR security.market_access(catalog,permission) IS NOT TRUE
  THEN RAISE EXCEPTION 'vol_surface_binding_denied' USING ERRCODE='42501'; END IF;
  deadline=least(deadline,candidate);
 END LOOP;
 RETURN deadline;
END$$;

CREATE FUNCTION market_data.guard_vol_surface_binding_commit() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE b market_data.vol_surface_bindings;
BEGIN
 PERFORM security.vol_surface_binding_authority(NEW.catalog_id,true);
 IF NEW.authority_until IS NULL OR clock_timestamp()>=NEW.authority_until
 THEN RAISE EXCEPTION 'vol_surface_binding_denied' USING ERRCODE='42501'; END IF;
 SELECT * INTO STRICT b FROM market_data.vol_surface_bindings v WHERE(v.catalog_id,v.id)=(NEW.catalog_id,NEW.binding_id);
 IF b.previous_id IS NOT NULL AND NOT EXISTS(SELECT 1 FROM market_data.vol_surface_bindings p
   WHERE(p.catalog_id,p.id)=(b.catalog_id,b.previous_id)
     AND p.revision=b.revision-1
     AND(p.reference_catalog_id,p.reference_revision_id,p.product_code)=(b.reference_catalog_id,b.reference_revision_id,b.product_code))
 THEN RAISE EXCEPTION 'vol_surface_binding_stale'; END IF;
 RETURN NULL;
END$$;

CREATE CONSTRAINT TRIGGER vol_surface_binding_commit AFTER INSERT ON market_data.vol_surface_binding_commands
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION market_data.guard_vol_surface_binding_commit();

CREATE FUNCTION market_data.vol_surface_binding_product(catalog uuid,product jsonb) RETURNS ref_data.futures_option_products
LANGUAGE plpgsql STABLE SET search_path=pg_catalog AS $$
DECLARE p ref_data.futures_option_products;ref_cat uuid;ref_rev uuid;prod_code text;
BEGIN
 IF trading.rec_keys(product,ARRAY['referenceCatalogId','referenceRevisionId','code']) IS NOT TRUE
  OR jsonb_typeof(product->'referenceCatalogId') IS DISTINCT FROM 'string'
  OR jsonb_typeof(product->'referenceRevisionId') IS DISTINCT FROM 'string'
  OR jsonb_typeof(product->'code') IS DISTINCT FROM 'string'
 THEN RAISE EXCEPTION 'vol_surface_binding_product'; END IF;
 ref_cat=(product->>'referenceCatalogId')::uuid;
 ref_rev=(product->>'referenceRevisionId')::uuid;
 prod_code=product->>'code';
 SELECT * INTO p FROM ref_data.futures_option_products x WHERE(x.catalog_id,x.revision_id,x.code)=(ref_cat,ref_rev,prod_code);
 IF NOT FOUND OR NOT security.reference_access(p.catalog_id,'ReadMarketData') OR NOT security.reference_version_visible(p.catalog_id,p.revision_id)
 THEN RAISE EXCEPTION 'vol_surface_binding_product' USING ERRCODE='42501'; END IF;
 RETURN p;
EXCEPTION WHEN invalid_text_representation THEN RAISE EXCEPTION 'vol_surface_binding_product';
END$$;

CREATE FUNCTION market_data.vol_surface_binding_product_json(p ref_data.futures_option_products) RETURNS jsonb
LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT jsonb_build_object('referenceCatalogId',p.catalog_id,'referenceRevisionId',p.revision_id,'code',p.code);
$$;

CREATE FUNCTION market_data.vol_surface_binding_document(b market_data.vol_surface_bindings,known_from timestamptz) RETURNS jsonb
LANGUAGE sql STABLE SET search_path=pg_catalog SET TimeZone='UTC' AS $$
 SELECT jsonb_build_object(
  'id',b.id,
  'product',jsonb_build_object('referenceCatalogId',b.reference_catalog_id,'referenceRevisionId',b.reference_revision_id,'code',b.product_code),
  'revision',b.revision,
  'previousId',b.previous_id,
  'definition',(SELECT jsonb_build_object('id',v.definition_id,'version',v.version,'code',d.code,'name',v.name,'model',v.model_id,'solverPolicy',v.solver_policy)
    FROM market_data.vol_surface_definition_versions v JOIN market_data.vol_surface_definitions d ON(d.catalog_id,d.id)=(v.catalog_id,v.definition_id)
    WHERE(v.catalog_id,v.definition_id,v.version)=(b.catalog_id,b.definition_id,b.definition_version)),
  'effectiveAt',b.effective_at,
  'knownAt',known_from,
  'reason',b.reason);
$$;

CREATE FUNCTION market_data.known_vol_surface_bindings(catalog uuid,context uuid,p ref_data.futures_option_products)
RETURNS TABLE(b market_data.vol_surface_bindings,known_from timestamptz)
LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 SELECT v,k.known_from FROM market_data.vol_surface_bindings v
 JOIN trading.knowledge_receipts k ON(k.catalog_id,k.publication_order)=(v.catalog_id,v.publication_order)
 JOIN security.operation_read_inputs i ON(i.catalog_id,i.id)=(catalog,context)
 WHERE(v.catalog_id,v.reference_catalog_id,v.reference_revision_id,v.product_code)=(catalog,p.catalog_id,p.revision_id,p.code)
  AND v.publication_order<=i.trading_prefix AND k.known_from<=i.known_at
$$;

CREATE FUNCTION security.require_vol_surface_binding_commit(catalog uuid,context uuid,as_of timestamptz,product jsonb,writing boolean,until_at timestamptz)
RETURNS void LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE known_at timestamptz;
BEGIN
 IF until_at IS NULL OR clock_timestamp()>=until_at THEN RAISE EXCEPTION 'vol_surface_binding_denied' USING ERRCODE='42501'; END IF;
 PERFORM security.vol_surface_binding_authority(catalog,writing);
 SELECT i.known_at INTO STRICT known_at FROM security.operation_read_inputs i WHERE(i.catalog_id,i.id)=(catalog,context);
 IF as_of IS NULL OR NOT isfinite(as_of) OR as_of>known_at THEN RAISE EXCEPTION 'vol_surface_binding_context'; END IF;
 PERFORM market_data.vol_surface_binding_product(catalog,product);
 IF clock_timestamp()>=until_at THEN RAISE EXCEPTION 'vol_surface_binding_denied' USING ERRCODE='42501'; END IF;
EXCEPTION WHEN no_data_found THEN RAISE EXCEPTION 'vol_surface_binding_context';
END$$;

CREATE FUNCTION security.read_vol_surface_bindings(catalog uuid,context uuid,as_of timestamptz,products jsonb) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE deadline timestamptz=security.vol_surface_binding_authority(catalog,false);
 item jsonb;p ref_data.futures_option_products;result jsonb='[]';selected jsonb;head integer;known_at timestamptz;
BEGIN
 IF jsonb_typeof(products) IS DISTINCT FROM 'array' OR jsonb_array_length(products) NOT BETWEEN 1 AND 4096
 THEN RAISE EXCEPTION 'vol_surface_binding_input'; END IF;
 SELECT i.known_at INTO known_at FROM security.operation_read_inputs i WHERE(i.catalog_id,i.id)=(catalog,context);
 IF known_at IS NULL OR as_of IS NULL OR NOT isfinite(as_of) OR as_of>known_at THEN RAISE EXCEPTION 'vol_surface_binding_context'; END IF;
 FOR item IN SELECT value FROM jsonb_array_elements(products) LOOP
  p=market_data.vol_surface_binding_product(catalog,item);
  SELECT (array_agg(market_data.vol_surface_binding_document(k.b,k.known_from) ORDER BY (k.b).revision DESC)
    FILTER(WHERE (k.b).effective_at IS NULL OR (k.b).effective_at<=as_of))[1],coalesce(max((k.b).revision),0)
   INTO selected,head FROM market_data.known_vol_surface_bindings(catalog,context,p) k;
  result=result||jsonb_build_array(jsonb_build_object(
   'stated',item,
   'product',market_data.vol_surface_binding_product_json(p),
   'status',CASE WHEN selected IS NULL THEN 'unbound' ELSE 'bound' END,
   'selected',selected,
   'headRevision',head));
 END LOOP;
 IF clock_timestamp()>=deadline THEN RAISE EXCEPTION 'vol_surface_binding_denied' USING ERRCODE='42501'; END IF;
 RETURN result;
END$$;

CREATE FUNCTION security.vol_surface_binding_history(catalog uuid,context uuid,as_of timestamptz,product jsonb,page_offset integer,page_limit integer) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE deadline timestamptz=security.vol_surface_binding_authority(catalog,false);
 p ref_data.futures_option_products;result jsonb;
BEGIN
 IF page_offset IS NULL OR page_offset<0 OR page_limit IS NULL OR page_limit NOT BETWEEN 1 AND 100
 THEN RAISE EXCEPTION 'vol_surface_binding_input'; END IF;
 PERFORM security.require_vol_surface_binding_commit(catalog,context,as_of,product,false,deadline);
 p=market_data.vol_surface_binding_product(catalog,product);
 WITH page AS(
  SELECT market_data.vol_surface_binding_document(k.b,k.known_from) document,(k.b).revision revision
  FROM market_data.known_vol_surface_bindings(catalog,context,p) k
  ORDER BY (k.b).revision DESC OFFSET page_offset LIMIT page_limit+1
 ), numbered AS(SELECT *,row_number() OVER(ORDER BY revision DESC) n FROM page)
 SELECT jsonb_build_object('product',market_data.vol_surface_binding_product_json(p),
  'revisions',coalesce(jsonb_agg(document ORDER BY n) FILTER(WHERE n<=page_limit),'[]'),'hasMore',count(*)>page_limit)
 INTO result FROM numbered;
 IF clock_timestamp()>=deadline THEN RAISE EXCEPTION 'vol_surface_binding_denied' USING ERRCODE='42501'; END IF;
 RETURN result;
END$$;

CREATE FUNCTION security.record_vol_surface_binding(catalog uuid,context uuid,as_of timestamptz,body jsonb) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE deadline timestamptz=security.vol_surface_binding_authority(catalog,true);
 actor uuid=security.custom_curve_actor(catalog,'SealMarketDefinitions');
 p ref_data.futures_option_products;v market_data.vol_surface_definition_versions;d market_data.vol_surface_definitions;
 prior market_data.vol_surface_binding_commands;head market_data.vol_surface_bindings;
 cut security.operation_read_coordinates;operation uuid;def_id uuid;def_ver integer;eff_at timestamptz;
 expected integer;next_id uuid=gen_random_uuid();ordinal integer;outcome jsonb;def_doc jsonb;
BEGIN
 IF trading.rec_keys(body,ARRAY['requestId','product','expectedRevision','definition','effectiveAt','reason']) IS NOT TRUE
  OR jsonb_typeof(body->'requestId') IS DISTINCT FROM 'string' OR jsonb_typeof(body->'effectiveAt') NOT IN('string','null')
  OR jsonb_typeof(body->'reason') IS DISTINCT FROM 'string' OR length(btrim(body->>'reason')) NOT BETWEEN 1 AND 500
  OR jsonb_typeof(body->'expectedRevision') IS DISTINCT FROM 'number' OR body->>'expectedRevision' !~ '^(0|[1-9][0-9]{0,8})$'
  OR trading.rec_keys(body->'definition',ARRAY['id','version']) IS NOT TRUE
  OR jsonb_typeof(body->'definition'->'id') IS DISTINCT FROM 'string'
  OR jsonb_typeof(body->'definition'->'version') IS DISTINCT FROM 'number'
  OR pg_column_size(body)>16384 OR actor IS NULL
 THEN RAISE EXCEPTION 'vol_surface_binding_input'; END IF;
 operation=(body->>'requestId')::uuid;
 def_id=(body#>>'{definition,id}')::uuid;
 def_ver=(body#>>'{definition,version}')::integer;
 expected=(body->>'expectedRevision')::integer;
 eff_at=(body->>'effectiveAt')::timestamptz;
 IF operation='00000000-0000-0000-0000-000000000000'::uuid OR def_id='00000000-0000-0000-0000-000000000000'::uuid
  OR def_ver NOT BETWEEN 1 AND 64
  OR eff_at IS NOT NULL AND(NOT isfinite(eff_at) OR eff_at<TIMESTAMPTZ '1901-01-01Z' OR eff_at>=TIMESTAMPTZ '2200-01-01Z')
 THEN RAISE EXCEPTION 'vol_surface_binding_input'; END IF;
 PERFORM pg_advisory_xact_lock(730849102);
 PERFORM security.require_vol_surface_binding_commit(catalog,context,as_of,body->'product',true,deadline);
 SELECT * INTO STRICT cut FROM security.operation_read_inputs i WHERE(i.catalog_id,i.id)=(catalog,context);
 p=market_data.vol_surface_binding_product(catalog,body->'product');
 SELECT * INTO v FROM market_data.vol_surface_definition_versions x
  WHERE(x.catalog_id,x.definition_id,x.version)=(catalog,def_id,def_ver) AND x.state='published';
 IF NOT FOUND
  OR(v.reference_catalog_id,v.reference_revision_id,v.product_code) IS DISTINCT FROM(p.catalog_id,p.revision_id,p.code)
  OR security.vol_surface_definition_visible(catalog,def_id,def_ver) IS NOT TRUE
  OR NOT EXISTS(SELECT 1 FROM trading.knowledge_receipts k
    WHERE(k.catalog_id,k.publication_order)=(catalog,v.publication_order)
      AND v.publication_order<=cut.trading_prefix AND k.known_from<=cut.known_at)
 THEN RAISE EXCEPTION 'vol_surface_binding_source' USING ERRCODE='42501'; END IF;
 SELECT * INTO STRICT d FROM market_data.vol_surface_definitions x WHERE(x.catalog_id,x.id)=(catalog,def_id);
 def_doc=jsonb_build_object('id',v.definition_id,'version',v.version,'code',d.code,'name',v.name,'model',v.model_id,'solverPolicy',v.solver_policy);
 body=body||jsonb_build_object('requestId',operation,'expectedRevision',expected,
  'product',market_data.vol_surface_binding_product_json(p),
  'definition',jsonb_build_object('id',def_id,'version',def_ver),'effectiveAt',eff_at,'reason',btrim(body->>'reason'));
 SELECT * INTO prior FROM market_data.vol_surface_binding_commands r WHERE(r.catalog_id,r.actor_id,r.request_id)=(catalog,actor,operation);
 IF FOUND THEN
  IF prior.command<>body THEN RAISE EXCEPTION 'vol_surface_binding_request_conflict'; END IF;
  RETURN prior.outcome;
 END IF;
 SELECT * INTO head FROM market_data.vol_surface_bindings b
  WHERE(b.catalog_id,b.reference_catalog_id,b.reference_revision_id,b.product_code)=(catalog,p.catalog_id,p.revision_id,p.code)
  ORDER BY b.revision DESC LIMIT 1;
 IF head.id IS NOT NULL AND head.effective_at IS NOT DISTINCT FROM eff_at
  AND(head.definition_id,head.definition_version)=(def_id,def_ver) THEN
  outcome=jsonb_build_object('requestId',operation,'id',head.id,'product',market_data.vol_surface_binding_product_json(p),
   'revision',head.revision,'effectiveAt',head.effective_at,'definition',def_doc,'changed',false);
  INSERT INTO market_data.vol_surface_binding_commands VALUES(catalog,actor,operation,body,head.id,outcome,
   jsonb_build_object('businessOn',cut.effective_on,'knownAt',cut.known_at,'systemId',cut.system_id,'timeline',cut.timeline),as_of,deadline);
 ELSE
  IF coalesce(head.revision,0)<>expected THEN RAISE EXCEPTION 'vol_surface_binding_stale'; END IF;
  IF head.id IS NOT NULL AND head.effective_at IS NOT NULL AND(eff_at IS NULL OR eff_at<head.effective_at)
  THEN RAISE EXCEPTION 'vol_surface_binding_time'; END IF;
  SELECT coalesce(max(publication_order),0)+1 INTO ordinal FROM trading.publications WHERE catalog_id=catalog;
  INSERT INTO trading.publications VALUES(catalog,ordinal,pg_current_xact_id());
  INSERT INTO market_data.vol_surface_bindings VALUES(
   catalog,next_id,p.catalog_id,p.revision_id,p.code,coalesce(head.revision,0)+1,head.id,def_id,def_ver,eff_at,ordinal,actor,operation,body->>'reason');
  outcome=jsonb_build_object('requestId',operation,'id',next_id,'product',market_data.vol_surface_binding_product_json(p),
   'revision',coalesce(head.revision,0)+1,'effectiveAt',eff_at,'definition',def_doc,'changed',true);
  INSERT INTO market_data.vol_surface_binding_commands VALUES(catalog,actor,operation,body,next_id,outcome,
   jsonb_build_object('businessOn',cut.effective_on,'knownAt',cut.known_at,'systemId',cut.system_id,'timeline',cut.timeline),as_of,deadline);
 END IF;
 PERFORM security.require_vol_surface_binding_commit(catalog,context,as_of,body->'product',true,deadline);
 RETURN outcome;
EXCEPTION WHEN invalid_text_representation OR numeric_value_out_of_range OR invalid_datetime_format OR datetime_field_overflow THEN
 RAISE EXCEPTION 'vol_surface_binding_input';
END$$;

CREATE FUNCTION security.vol_surface_binding_status(catalog uuid,operation uuid) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE deadline timestamptz=security.vol_surface_binding_authority(catalog,true);
 actor uuid=security.custom_curve_actor(catalog,'SealMarketDefinitions');
 command market_data.vol_surface_binding_commands;
BEGIN
 SELECT * INTO command FROM market_data.vol_surface_binding_commands r WHERE(r.catalog_id,r.actor_id,r.request_id)=(catalog,actor,operation);
 IF NOT FOUND THEN RETURN jsonb_build_object('state','not_recorded','outcome',NULL); END IF;
 IF clock_timestamp()>=deadline THEN RAISE EXCEPTION 'vol_surface_binding_denied' USING ERRCODE='42501'; END IF;
 RETURN jsonb_build_object('state','recorded','outcome',command.outcome,'command',command.command,'sourceInputs',command.source_inputs,'asOf',command.source_as_of);
END$$;

-- 3. Bound surface reader for surface-backed valuation (distinguishes missing vs stale pin drift / revised inputs).
CREATE FUNCTION security.read_bound_vol_surface(
 catalog uuid,definition uuid,product jsonb,business_date date,close uuid,valuation_at timestamptz,pins uuid[],
 surface_definition uuid,surface_version integer
) RETURNS jsonb LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE p ref_data.futures_option_products;sdef market_data.vol_surface_definition_versions;
 context uuid;context_date date;head trading.vol_surface_revisions;pins_match boolean;revised boolean;result jsonb;
BEGIN
 IF security.market_access(catalog,'ReadMarketData') IS NOT TRUE OR security.trading_access(catalog,'ReadTrades') IS NOT TRUE
 THEN RAISE EXCEPTION 'No volatility surface read access' USING ERRCODE='42501'; END IF;
 IF surface_definition IS NULL OR surface_version IS NULL OR surface_version NOT BETWEEN 1 AND 64
 THEN RAISE EXCEPTION 'vol_surface_input' USING ERRCODE='P0001'; END IF;
 SELECT t.id,t.effective_on INTO context,context_date FROM security.request_contexts c
  JOIN security.operation_knowledge t ON(t.catalog_id,t.id)=(c.market_catalog_id,c.market_context_id)
  JOIN security.operation_trading h ON(h.catalog_id,h.context_id)=(t.catalog_id,t.id)
  WHERE c.market_catalog_id=catalog AND c.backend_pid=pg_backend_pid() AND c.transaction_id=pg_current_xact_id_if_assigned()
   AND c.runtime_login=session_user AND c.trading_as_of IS NOT NULL;
 IF context IS NULL THEN RAISE EXCEPTION 'knowledge_coverage' USING ERRCODE='P0001'; END IF;
 PERFORM security.require_trading_history(catalog,context);
 p=market_data.vol_surface_binding_product(catalog,product);
 IF business_date IS NULL OR business_date<>context_date OR read_bound_vol_surface.valuation_at IS NULL
  OR NOT isfinite(read_bound_vol_surface.valuation_at)
  OR security.vol_surface_location_visible(catalog,definition,close,read_bound_vol_surface.valuation_at,pins) IS NOT TRUE
 THEN RAISE EXCEPTION 'vol_surface_context' USING ERRCODE='P0001'; END IF;
 SELECT * INTO sdef FROM market_data.vol_surface_definition_versions v
  WHERE(v.catalog_id,v.definition_id,v.version)=(catalog,surface_definition,surface_version)
   AND v.state='published' AND(v.reference_catalog_id,v.reference_revision_id,v.product_code)=(p.catalog_id,p.revision_id,p.code)
   AND security.vol_surface_definition_visible(catalog,surface_definition,surface_version);
 IF NOT FOUND THEN RAISE EXCEPTION 'vol_surface_definition_source' USING ERRCODE='P0001'; END IF;
 IF security.vol_surface_source_visible(catalog,definition,p.catalog_id,p.revision_id) IS NOT TRUE
 THEN RAISE EXCEPTION 'vol_surface_context' USING ERRCODE='P0001'; END IF;
 SELECT r.* INTO head
  FROM trading.vol_surface_revisions r
  WHERE(r.catalog_id,r.definition_revision_id,r.reference_catalog_id,r.reference_revision_id,r.product_code,r.effective_on,r.model_id,r.valuation_at)
   =(catalog,definition,p.catalog_id,p.revision_id,p.code,business_date,sdef.model_id,read_bound_vol_surface.valuation_at)
   AND r.close_id IS NOT DISTINCT FROM close
   AND(r.surface_definition_id,r.surface_definition_version)=(surface_definition,surface_version)
   AND security.trading_visible(r.catalog_id,r.publication_order,r.effective_on::timestamp AT TIME ZONE 'UTC')
  ORDER BY(NOT EXISTS(SELECT 1 FROM trading.vol_surface_inputs i WHERE(i.catalog_id,i.revision_id)=(r.catalog_id,r.id) AND NOT(i.observation_id=ANY(pins)))) DESC,
   r.publication_order DESC LIMIT 1;
 IF FOUND THEN
  pins_match=NOT EXISTS(SELECT 1 FROM trading.vol_surface_inputs i WHERE(i.catalog_id,i.revision_id)=(head.catalog_id,head.id) AND NOT(i.observation_id=ANY(pins)));
  SELECT EXISTS(
   WITH pinned AS MATERIALIZED (
    SELECT obs_p.catalog_id,obs_p.id,obs_p.definition_revision_id,obs_p.series_id,obs_p.source_code,obs_p.source_event_id,obs_p.role,obs_p.observed_at,pe.event_order
    FROM trading.vol_surface_inputs i
    JOIN market_data.observations obs_p ON obs_p.catalog_id=i.catalog_id AND obs_p.id=i.observation_id
    JOIN market_data.knowledge_events pe ON pe.catalog_id=obs_p.catalog_id AND pe.observation_id=obs_p.id
    WHERE i.catalog_id=catalog AND i.revision_id=head.id
   ), candidates AS MATERIALIZED (
    SELECT obs_o.catalog_id,obs_o.id,obs_o.definition_revision_id,pin.event_order AS pinned_order
    FROM pinned pin
    JOIN market_data.observations obs_o ON obs_o.catalog_id=pin.catalog_id
     AND obs_o.series_id=pin.series_id AND obs_o.role=pin.role AND obs_o.observed_at=pin.observed_at
     AND obs_o.definition_revision_id=pin.definition_revision_id
     AND obs_o.source_code=pin.source_code AND obs_o.source_event_id=pin.source_event_id AND obs_o.id<>pin.id
   )
   SELECT 1 FROM candidates cand
   JOIN market_data.knowledge_events oe ON oe.catalog_id=cand.catalog_id AND oe.observation_id=cand.id
   WHERE oe.event_order>cand.pinned_order
    AND security.market_fact_visible(cand.catalog_id,cand.definition_revision_id,cand.id)) INTO revised;
  result=jsonb_build_object(
   'revision',head.id,'publicationOrder',head.publication_order,
   'knownFrom',(SELECT k.known_from FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(catalog,head.publication_order)),
   'actor',head.actor_id,'requestId',head.request_id,
   'definitionRevisionId',head.definition_revision_id,
   'product',jsonb_build_object('referenceCatalogId',head.reference_catalog_id,'referenceRevisionId',head.reference_revision_id,'code',head.product_code),
   'effectiveOn',head.effective_on,'model',head.model_id,'solverPolicy',head.solver_policy,'frameId',head.frame_id,'closeId',head.close_id,
   'valuationAt',head.valuation_at,
   'surfaceDefinition',(SELECT jsonb_build_object('id',v.definition_id,'version',v.version,'code',d.code,'name',v.name)
    FROM market_data.vol_surface_definition_versions v JOIN market_data.vol_surface_definitions d ON(d.catalog_id,d.id)=(v.catalog_id,v.definition_id)
    WHERE(v.catalog_id,v.definition_id,v.version)=(catalog,head.surface_definition_id,head.surface_definition_version)),
   'inputs',(SELECT jsonb_agg(i.observation_id ORDER BY i.observation_id) FROM trading.vol_surface_inputs i WHERE(i.catalog_id,i.revision_id)=(catalog,head.id)),
   'inputsRevised',revised,'pinsMatch',pins_match,
   'content',head.content,'contentSha256',head.content_sha256);
 END IF;
 IF NOT security.market_access(catalog,'ReadMarketData') OR NOT security.trading_access(catalog,'ReadTrades') OR NOT security.reference_access(p.catalog_id,'ReadMarketData')
 THEN RAISE EXCEPTION 'Volatility surface read authority expired' USING ERRCODE='42501'; END IF;
 RETURN result;
END$$;

-- 4. Retained portfolio risk job surface pinning (risk.job_vol_surfaces) & attempt-fenced worker reader.
CREATE TABLE risk.job_vol_surfaces(
 catalog_id uuid NOT NULL,
 job_id uuid NOT NULL,
 ordinal integer NOT NULL CHECK(ordinal>0),
 definition_revision_id uuid NOT NULL,
 reference_catalog_id uuid NOT NULL,
 reference_revision_id uuid NOT NULL,
 product_code ref_data.code NOT NULL,
 binding_id uuid NOT NULL,
 definition_id uuid NOT NULL,
 definition_version integer NOT NULL CHECK(definition_version BETWEEN 1 AND 64),
 surface_revision_id uuid NOT NULL,
 PRIMARY KEY(catalog_id,job_id,ordinal),
 UNIQUE(catalog_id,job_id,definition_revision_id,reference_catalog_id,reference_revision_id,product_code),
 FOREIGN KEY(catalog_id,job_id) REFERENCES risk.jobs(catalog_id,id),
 FOREIGN KEY(catalog_id,definition_revision_id) REFERENCES market_data.revisions(catalog_id,id),
 FOREIGN KEY(reference_catalog_id,reference_revision_id,product_code) REFERENCES ref_data.futures_option_products(catalog_id,revision_id,code),
 FOREIGN KEY(catalog_id,binding_id) REFERENCES market_data.vol_surface_bindings(catalog_id,id),
 FOREIGN KEY(catalog_id,definition_id,definition_version) REFERENCES market_data.vol_surface_definition_versions(catalog_id,definition_id,version),
 FOREIGN KEY(catalog_id,surface_revision_id) REFERENCES trading.vol_surface_revisions(catalog_id,id)
);

ALTER TABLE risk.job_vol_surfaces OWNER TO openetrm_security_owner;
ALTER TABLE risk.job_vol_surfaces ENABLE ROW LEVEL SECURITY;
ALTER TABLE risk.job_vol_surfaces FORCE ROW LEVEL SECURITY;
REVOKE ALL ON TABLE risk.job_vol_surfaces FROM PUBLIC,openetrm_runtime,openetrm_risk_worker;
GRANT SELECT,INSERT ON TABLE risk.job_vol_surfaces TO openetrm_security_owner;
CREATE POLICY internal_content ON risk.job_vol_surfaces FOR ALL TO openetrm_security_owner USING(true) WITH CHECK(true);
CREATE TRIGGER immutable_job_input BEFORE UPDATE OR DELETE ON risk.job_vol_surfaces
 FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt();

CREATE FUNCTION risk.retain_vol_surfaces() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE policy text;entries jsonb;entry jsonb;ordinal integer;req_solver text;
 def_rev uuid;p ref_data.futures_option_products;bind_id uuid;bind_rev integer;def_id uuid;def_ver integer;surf_id uuid;
 active_bind market_data.vol_surface_bindings;sdef market_data.vol_surface_definition_versions;surf trading.vol_surface_revisions;
 source_frame jsonb;cut security.operation_read_coordinates;
BEGIN
 IF NEW.request->>'convention' IS DISTINCT FROM 'portfolio_instrument_repricing_v1' THEN RETURN NEW; END IF;
 policy=NEW.request#>>'{pricingPolicy,futuresOptions,scenarioPolicy}';
 IF policy IS DISTINCT FROM 'vol_surface_bound_v1' THEN
  IF NEW.frame ? 'volSurfaceBindings' AND NEW.frame->'volSurfaceBindings'<>'null'::jsonb
  THEN RAISE EXCEPTION 'risk_job_input'; END IF;
  RETURN NEW;
 END IF;
 IF NULLIF(NEW.request->'economic','null'::jsonb) IS NOT NULL
  OR NULLIF(NEW.request#>'{pricingPolicy,futuresOptions,physical}','null'::jsonb) IS NOT NULL
  OR NULLIF(NEW.request#>'{pricingPolicy,futuresOptions,cashFunding}','null'::jsonb) IS NOT NULL
 THEN RAISE EXCEPTION 'option_policy'; END IF;
 entries=NEW.frame->'volSurfaceBindings';
 IF jsonb_typeof(entries) IS DISTINCT FROM 'array' OR jsonb_array_length(entries)>4096
  OR jsonb_typeof(NEW.frame->'optionCalibrations')='array' AND jsonb_array_length(NEW.frame->'optionCalibrations')>0 AND jsonb_array_length(entries)=0
 THEN RAISE EXCEPTION 'risk_job_input'; END IF;
 IF jsonb_array_length(entries)=0 THEN RETURN NEW; END IF;
 SELECT * INTO STRICT cut FROM security.operation_read_inputs i WHERE(i.catalog_id,i.id)=(NEW.catalog_id,NEW.context_id);
 FOR entry,ordinal IN SELECT value,position::integer FROM jsonb_array_elements(entries) WITH ORDINALITY e(value,position) LOOP
  IF trading.rec_keys(entry,ARRAY['definitionRevisionId','product','bindingId','bindingRevision','definitionId','definitionVersion','surfaceRevisionId','model','solverPolicy']) IS NOT TRUE
   OR jsonb_typeof(entry->'definitionRevisionId') IS DISTINCT FROM 'string'
   OR jsonb_typeof(entry->'bindingId') IS DISTINCT FROM 'string'
   OR jsonb_typeof(entry->'bindingRevision') IS DISTINCT FROM 'number'
   OR jsonb_typeof(entry->'definitionId') IS DISTINCT FROM 'string'
   OR jsonb_typeof(entry->'definitionVersion') IS DISTINCT FROM 'number'
   OR jsonb_typeof(entry->'surfaceRevisionId') IS DISTINCT FROM 'string'
   OR jsonb_typeof(entry->'model') IS DISTINCT FROM 'string'
   OR jsonb_typeof(entry->'solverPolicy') IS DISTINCT FROM 'string'
  THEN RAISE EXCEPTION 'risk_job_input'; END IF;
  def_rev=(entry->>'definitionRevisionId')::uuid;
  bind_id=(entry->>'bindingId')::uuid;
  bind_rev=(entry->>'bindingRevision')::integer;
  def_id=(entry->>'definitionId')::uuid;
  def_ver=(entry->>'definitionVersion')::integer;
  surf_id=(entry->>'surfaceRevisionId')::uuid;
  p=market_data.vol_surface_binding_product(NEW.catalog_id,entry->'product');
  source_frame=CASE WHEN def_rev=NEW.revision_id THEN NEW.frame ELSE NEW.frame->'supplementalMarkets'->def_rev::text END;
  IF source_frame IS NULL THEN RAISE EXCEPTION 'risk_job_input'; END IF;
  SELECT (k.b).* INTO active_bind FROM market_data.known_vol_surface_bindings(NEW.catalog_id,NEW.context_id,p) k
   WHERE (k.b).effective_at IS NULL OR (k.b).effective_at<=NEW.valuation_at
   ORDER BY (k.b).revision DESC LIMIT 1;
  IF active_bind.id IS NULL THEN RAISE EXCEPTION 'vol_surface_binding_missing'; END IF;
  IF active_bind.id IS DISTINCT FROM bind_id OR active_bind.revision IS DISTINCT FROM bind_rev
   OR active_bind.definition_id IS DISTINCT FROM def_id OR active_bind.definition_version IS DISTINCT FROM def_ver
  THEN RAISE EXCEPTION 'vol_surface_binding_stale'; END IF;
  SELECT * INTO sdef FROM market_data.vol_surface_definition_versions v
   WHERE(v.catalog_id,v.definition_id,v.version)=(NEW.catalog_id,def_id,def_ver) AND v.state='published';
  IF NOT FOUND OR(sdef.reference_catalog_id,sdef.reference_revision_id,sdef.product_code) IS DISTINCT FROM(p.catalog_id,p.revision_id,p.code)
   OR sdef.model_id IS DISTINCT FROM(entry->>'model') OR sdef.solver_policy IS DISTINCT FROM(entry->>'solverPolicy')
   OR security.vol_surface_definition_visible(NEW.catalog_id,def_id,def_ver) IS NOT TRUE
   OR NOT EXISTS(SELECT 1 FROM trading.knowledge_receipts kv WHERE(kv.catalog_id,kv.publication_order)=(NEW.catalog_id,sdef.publication_order)
     AND sdef.publication_order<=cut.trading_prefix AND kv.known_from<=cut.known_at)
  THEN RAISE EXCEPTION 'vol_surface_definition_source' USING ERRCODE='42501'; END IF;
  req_solver=CASE WHEN p.exercise_style='european' THEN NEW.request#>>'{pricingPolicy,futuresOptions,european,numericalPolicy}'
   ELSE NEW.request#>>'{pricingPolicy,futuresOptions,numericalPolicy}' END;
  IF req_solver IS DISTINCT FROM sdef.solver_policy THEN RAISE EXCEPTION 'vol_surface_solver_policy'; END IF;
  SELECT * INTO surf FROM trading.vol_surface_revisions r
   WHERE(r.catalog_id,r.id)=(NEW.catalog_id,surf_id)
    AND(r.definition_revision_id,r.reference_catalog_id,r.reference_revision_id,r.product_code,r.effective_on,r.model_id,r.solver_policy,r.valuation_at)
     =(def_rev,p.catalog_id,p.revision_id,p.code,cut.effective_on,sdef.model_id,sdef.solver_policy,NEW.valuation_at)
    AND r.close_id IS NOT DISTINCT FROM (source_frame->>'originCloseId')::uuid
    AND(r.surface_definition_id,r.surface_definition_version)=(def_id,def_ver)
    AND security.trading_visible(r.catalog_id,r.publication_order,r.effective_on::timestamp AT TIME ZONE 'UTC');
  IF NOT FOUND THEN RAISE EXCEPTION 'vol_surface_missing'; END IF;
  IF EXISTS(SELECT 1 FROM trading.vol_surface_inputs i WHERE(i.catalog_id,i.revision_id)=(NEW.catalog_id,surf.id)
     AND NOT(source_frame->'observationIds' @> jsonb_build_array(i.observation_id::text)))
   OR EXISTS(
     WITH pinned AS MATERIALIZED (
      SELECT obs_p.catalog_id,obs_p.id,obs_p.definition_revision_id,obs_p.series_id,obs_p.source_code,obs_p.source_event_id,obs_p.role,obs_p.observed_at,pe.event_order
      FROM trading.vol_surface_inputs i
      JOIN market_data.observations obs_p ON obs_p.catalog_id=i.catalog_id AND obs_p.id=i.observation_id
      JOIN market_data.knowledge_events pe ON pe.catalog_id=obs_p.catalog_id AND pe.observation_id=obs_p.id
      WHERE i.catalog_id=NEW.catalog_id AND i.revision_id=surf.id
     ), candidates AS MATERIALIZED (
      SELECT obs_o.catalog_id,obs_o.id,obs_o.definition_revision_id,pin.event_order AS pinned_order
      FROM pinned pin
      JOIN market_data.observations obs_o ON obs_o.catalog_id=pin.catalog_id
       AND obs_o.series_id=pin.series_id AND obs_o.role=pin.role AND obs_o.observed_at=pin.observed_at
       AND obs_o.definition_revision_id=pin.definition_revision_id
       AND obs_o.source_code=pin.source_code AND obs_o.source_event_id=pin.source_event_id AND obs_o.id<>pin.id
     )
     SELECT 1 FROM candidates cand
     JOIN market_data.knowledge_events oe ON oe.catalog_id=cand.catalog_id AND oe.observation_id=cand.id
     WHERE oe.event_order>cand.pinned_order
      AND security.market_fact_visible(cand.catalog_id,cand.definition_revision_id,cand.id))
  THEN RAISE EXCEPTION 'vol_surface_stale'; END IF;
  INSERT INTO risk.job_vol_surfaces VALUES(
   NEW.catalog_id,NEW.id,ordinal,def_rev,p.catalog_id,p.revision_id,p.code,bind_id,def_id,def_ver,surf_id);
 END LOOP;
 RETURN NEW;
EXCEPTION WHEN invalid_text_representation OR numeric_value_out_of_range OR unique_violation OR not_null_violation THEN
 RAISE EXCEPTION 'risk_job_input';
END$$;

CREATE TRIGGER retain_vol_surfaces AFTER INSERT ON risk.jobs
 FOR EACH ROW EXECUTE FUNCTION risk.retain_vol_surfaces();

-- Attempt-fenced worker reader: reads ONLY the exact pinned rows in risk.job_vol_surfaces (never latest).
CREATE FUNCTION risk.read_job_vol_surfaces(job_id uuid,token uuid) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE job risk.jobs;cut security.operation_read_coordinates;rec record;result jsonb='[]';source_frame jsonb;
 p ref_data.futures_option_products;req_solver text;
 b market_data.vol_surface_bindings;v market_data.vol_surface_definition_versions;d market_data.vol_surface_definitions;
 r trading.vol_surface_revisions;kb timestamptz;kv timestamptz;kr timestamptz;revised boolean;
BEGIN
 job=risk.owned_attempt(job_id,token,false,false);
 IF job.request->>'convention' IS DISTINCT FROM 'portfolio_instrument_repricing_v1'
  OR job.request#>>'{pricingPolicy,futuresOptions,scenarioPolicy}' IS DISTINCT FROM 'vol_surface_bound_v1'
 THEN RAISE EXCEPTION 'risk_job_input'; END IF;
 IF NOT security.principal_has_permission(job.actor_id,job.tenant_id,job.workspace_id,'RunScenario',clock_timestamp())
  OR NOT security.principal_has_permission(job.actor_id,job.tenant_id,job.workspace_id,'ReadMarketData',clock_timestamp())
  OR NOT security.principal_has_permission(job.actor_id,job.tenant_id,job.workspace_id,'ReadTrades',clock_timestamp())
 THEN RAISE EXCEPTION 'risk_job_authority_changed' USING ERRCODE='42501'; END IF;
 cut=security.coordinates_from_inputs(job.catalog_id,job.input_business_on,job.input_known_at,job.input_system_id,job.input_timeline);
 FOR rec IN SELECT * FROM risk.job_vol_surfaces s WHERE(s.catalog_id,s.job_id)=(job.catalog_id,job.id) ORDER BY s.ordinal LOOP
  SELECT * INTO p FROM ref_data.futures_option_products x
   WHERE(x.catalog_id,x.revision_id,x.code)=(rec.reference_catalog_id,rec.reference_revision_id,rec.product_code);
  SELECT * INTO b FROM market_data.vol_surface_bindings x WHERE(x.catalog_id,x.id)=(job.catalog_id,rec.binding_id);
  SELECT * INTO v FROM market_data.vol_surface_definition_versions x
   WHERE(x.catalog_id,x.definition_id,x.version)=(job.catalog_id,rec.definition_id,rec.definition_version) AND x.state='published';
  SELECT * INTO d FROM market_data.vol_surface_definitions x WHERE(x.catalog_id,x.id)=(job.catalog_id,rec.definition_id);
  SELECT * INTO r FROM trading.vol_surface_revisions x WHERE(x.catalog_id,x.id)=(job.catalog_id,rec.surface_revision_id);
  source_frame=CASE WHEN rec.definition_revision_id=job.revision_id THEN job.frame ELSE job.frame->'supplementalMarkets'->rec.definition_revision_id::text END;
  IF p.code IS NULL OR b.id IS NULL OR v.definition_id IS NULL OR d.id IS NULL OR r.id IS NULL OR source_frame IS NULL
   OR(b.reference_catalog_id,b.reference_revision_id,b.product_code) IS DISTINCT FROM(rec.reference_catalog_id,rec.reference_revision_id,rec.product_code)
   OR(v.reference_catalog_id,v.reference_revision_id,v.product_code) IS DISTINCT FROM(rec.reference_catalog_id,rec.reference_revision_id,rec.product_code)
   OR(r.reference_catalog_id,r.reference_revision_id,r.product_code) IS DISTINCT FROM(rec.reference_catalog_id,rec.reference_revision_id,rec.product_code)
   OR(b.definition_id,b.definition_version) IS DISTINCT FROM(rec.definition_id,rec.definition_version)
   OR(r.surface_definition_id,r.surface_definition_version) IS DISTINCT FROM(rec.definition_id,rec.definition_version)
   OR r.definition_revision_id IS DISTINCT FROM rec.definition_revision_id
   OR r.effective_on IS DISTINCT FROM cut.effective_on
   OR r.model_id IS DISTINCT FROM v.model_id OR r.solver_policy IS DISTINCT FROM v.solver_policy
   OR r.valuation_at IS DISTINCT FROM job.valuation_at OR r.close_id IS DISTINCT FROM (source_frame->>'originCloseId')::uuid
  THEN RAISE EXCEPTION 'risk_job_input'; END IF;
  req_solver=CASE WHEN p.exercise_style='european' THEN job.request#>>'{pricingPolicy,futuresOptions,european,numericalPolicy}'
   ELSE job.request#>>'{pricingPolicy,futuresOptions,numericalPolicy}' END;
  IF req_solver IS DISTINCT FROM v.solver_policy THEN RAISE EXCEPTION 'vol_surface_solver_policy'; END IF;
  SELECT k.known_from INTO kb FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(job.catalog_id,b.publication_order);
  SELECT k.known_from INTO kv FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(job.catalog_id,v.publication_order);
  SELECT k.known_from INTO kr FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(job.catalog_id,r.publication_order);
  IF kb IS NULL OR b.publication_order>cut.trading_prefix OR kb>cut.known_at
   OR kv IS NULL OR v.publication_order>cut.trading_prefix OR kv>cut.known_at
   OR kr IS NULL OR r.publication_order>cut.trading_prefix OR kr>cut.known_at
   OR b.effective_at IS NOT NULL AND b.effective_at>job.valuation_at
  THEN RAISE EXCEPTION 'vol_surface_binding_context'; END IF;
  IF EXISTS(SELECT 1 FROM market_data.vol_surface_bindings newer
    JOIN trading.knowledge_receipts kn ON(kn.catalog_id,kn.publication_order)=(newer.catalog_id,newer.publication_order)
    WHERE(newer.catalog_id,newer.reference_catalog_id,newer.reference_revision_id,newer.product_code)
     =(job.catalog_id,b.reference_catalog_id,b.reference_revision_id,b.product_code)
     AND newer.publication_order<=cut.trading_prefix AND kn.known_from<=cut.known_at
     AND(newer.effective_at IS NULL OR newer.effective_at<=job.valuation_at)
     AND newer.revision>b.revision)
  THEN RAISE EXCEPTION 'vol_surface_binding_stale'; END IF;
  SELECT EXISTS(
   WITH pinned AS MATERIALIZED (
    SELECT obs_p.catalog_id,obs_p.id,obs_p.definition_revision_id,obs_p.series_id,obs_p.source_code,obs_p.source_event_id,obs_p.role,obs_p.observed_at,pe.event_order
    FROM trading.vol_surface_inputs i
    JOIN market_data.observations obs_p ON obs_p.catalog_id=i.catalog_id AND obs_p.id=i.observation_id
    JOIN market_data.knowledge_events pe ON pe.catalog_id=obs_p.catalog_id AND pe.observation_id=obs_p.id
    WHERE i.catalog_id=job.catalog_id AND i.revision_id=r.id
   ), candidates AS MATERIALIZED (
    SELECT obs_o.catalog_id,obs_o.id,obs_o.definition_revision_id,obs_o.observed_at,pin.event_order AS pinned_order
    FROM pinned pin
    JOIN market_data.observations obs_o ON obs_o.catalog_id=pin.catalog_id
     AND obs_o.series_id=pin.series_id AND obs_o.role=pin.role AND obs_o.observed_at=pin.observed_at
     AND obs_o.definition_revision_id=pin.definition_revision_id
     AND obs_o.source_code=pin.source_code AND obs_o.source_event_id=pin.source_event_id AND obs_o.id<>pin.id
   )
   SELECT 1 FROM candidates cand
   JOIN market_data.knowledge_events oe ON oe.catalog_id=cand.catalog_id AND oe.observation_id=cand.id
   JOIN market_data.market_knowledge_receipts ok ON ok.catalog_id=oe.catalog_id AND ok.event_order=oe.event_order AND ok.publication_xid=oe.publication_xid
   JOIN market_data.revision_periods rp ON rp.catalog_id=cand.catalog_id AND rp.revision_id=cand.definition_revision_id
   WHERE oe.event_order>cand.pinned_order
    AND oe.event_order<=cut.market_prefix AND ok.known_from<=cut.known_at
    AND rp.effective_from<=cut.effective_on AND cut.effective_on<rp.effective_to
    AND cand.observed_at<((cut.effective_on+1)::timestamp AT TIME ZONE 'UTC')) INTO revised;
  result=result||jsonb_build_array(jsonb_build_object(
   'definitionRevisionId',r.definition_revision_id,
   'product',jsonb_build_object('referenceCatalogId',r.reference_catalog_id,'referenceRevisionId',r.reference_revision_id,'code',r.product_code),
   'bindingId',b.id,'bindingRevision',b.revision,
   'definitionId',v.definition_id,'definitionVersion',v.version,'definitionCode',d.code,'definitionName',v.name,
   'model',v.model_id,'solverPolicy',r.solver_policy,
   'surfaceRevisionId',r.id,'valuationAt',r.valuation_at,'closeId',r.close_id,
   'inputsRevised',revised,
   'inputs',(SELECT jsonb_agg(i.observation_id ORDER BY i.observation_id) FROM trading.vol_surface_inputs i WHERE(i.catalog_id,i.revision_id)=(job.catalog_id,r.id)),
   'content',r.content));
 END LOOP;
 RETURN result;
END$$;

-- Defense-in-depth SQL refusal of vol_surface_bound_v1 on generated pilot close profiles (M2).
CREATE FUNCTION automation.guard_pilot_close_vol_surface() RETURNS trigger
LANGUAGE plpgsql SET search_path=pg_catalog AS $$
BEGIN
 IF NEW.valuation_policy#>>'{futuresOptions,scenarioPolicy}'='vol_surface_bound_v1' THEN
  RAISE EXCEPTION 'option_policy';
 END IF;
 RETURN NEW;
END$$;
CREATE TRIGGER guard_pilot_close_vol_surface BEFORE INSERT OR UPDATE ON automation.pilot_close_profiles
 FOR EACH ROW EXECUTE FUNCTION automation.guard_pilot_close_vol_surface();

-- 5. Ownership and minimal EXECUTE grants.
DO $$DECLARE f regprocedure; BEGIN
 FOREACH f IN ARRAY ARRAY[
  'market_data.guard_vol_surface_bindings()'::regprocedure,
  'market_data.guard_vol_surface_binding_commit()'::regprocedure,
  'market_data.vol_surface_binding_product(uuid,jsonb)'::regprocedure,
  'market_data.vol_surface_binding_product_json(ref_data.futures_option_products)'::regprocedure,
  'market_data.vol_surface_binding_document(market_data.vol_surface_bindings,timestamp with time zone)'::regprocedure,
  'market_data.known_vol_surface_bindings(uuid,uuid,ref_data.futures_option_products)'::regprocedure,
  'security.vol_surface_binding_authority(uuid,boolean)'::regprocedure,
  'security.require_vol_surface_binding_commit(uuid,uuid,timestamp with time zone,jsonb,boolean,timestamp with time zone)'::regprocedure,
  'security.read_vol_surface_bindings(uuid,uuid,timestamp with time zone,jsonb)'::regprocedure,
  'security.vol_surface_binding_history(uuid,uuid,timestamp with time zone,jsonb,integer,integer)'::regprocedure,
  'security.record_vol_surface_binding(uuid,uuid,timestamp with time zone,jsonb)'::regprocedure,
  'security.vol_surface_binding_status(uuid,uuid)'::regprocedure,
  'security.read_bound_vol_surface(uuid,uuid,jsonb,date,uuid,timestamp with time zone,uuid[],uuid,integer)'::regprocedure,
  'risk.retain_vol_surfaces()'::regprocedure,
  'risk.read_job_vol_surfaces(uuid,uuid)'::regprocedure,
  'automation.guard_pilot_close_vol_surface()'::regprocedure
 ] LOOP
  EXECUTE format('ALTER FUNCTION %s OWNER TO openetrm_security_owner',f);
  EXECUTE format('REVOKE ALL ON FUNCTION %s FROM PUBLIC',f);
 END LOOP;
END$$;

GRANT EXECUTE ON FUNCTION
 security.vol_surface_binding_authority(uuid,boolean),
 security.require_vol_surface_binding_commit(uuid,uuid,timestamp with time zone,jsonb,boolean,timestamp with time zone),
 security.read_vol_surface_bindings(uuid,uuid,timestamp with time zone,jsonb),
 security.vol_surface_binding_history(uuid,uuid,timestamp with time zone,jsonb,integer,integer),
 security.record_vol_surface_binding(uuid,uuid,timestamp with time zone,jsonb),
 security.vol_surface_binding_status(uuid,uuid),
 security.read_bound_vol_surface(uuid,uuid,jsonb,date,uuid,timestamp with time zone,uuid[],uuid,integer)
 TO openetrm_runtime;

GRANT EXECUTE ON FUNCTION
 risk.read_job_vol_surfaces(uuid,uuid)
 TO openetrm_risk_worker;

COMMIT;
