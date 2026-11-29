-- Display metadata for exact price indexes. Existing names remain unknown until
-- explicitly supplied; no identifier, financial term or prior receipt is rewritten.
BEGIN;
SET LOCAL lock_timeout='5s';
SET LOCAL statement_timeout='30s';
SET LOCAL search_path=pg_catalog;
SELECT pg_advisory_xact_lock(730849102);

DO $$BEGIN
 IF NOT EXISTS(SELECT 1 FROM pg_proc p WHERE p.oid='security.reference_display_editor_fields(text)'::regprocedure
  AND encode(sha256(convert_to(p.prosrc,'UTF8')),'hex')='834389fe223828a7eedd780b3d8a1878971fbd41ebbfec478f3c0663cf024f9a'
  AND p.proowner='openetrm_security_owner'::regrole AND p.proconfig=ARRAY['search_path=pg_catalog']
  AND p.provolatile='i' AND p.prosecdef=false AND NOT p.proisstrict AND NOT p.proleakproof
  AND p.proparallel='u'
  AND (SELECT array_agg(a.grantee::regrole::text||':'||a.privilege_type||':'||a.is_grantable::text ORDER BY a.grantee::regrole::text)
       FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a)
       =ARRAY['openetrm_runtime:EXECUTE:false','openetrm_security_owner:EXECUTE:false']
 ) THEN RAISE EXCEPTION 'index_display_predecessor';END IF;
 IF NOT EXISTS(SELECT 1 FROM pg_proc p WHERE p.oid='security.save_reference_display_edit(uuid,uuid,uuid,uuid,text,text,jsonb)'::regprocedure
  AND encode(sha256(convert_to(p.prosrc,'UTF8')),'hex')='fec9d9f75d0060bc2f57617cdf3ec1b28705f2d00f31c6b8f015f829a14fb4ee'
  AND p.proowner='openetrm_security_owner'::regrole AND p.proconfig=ARRAY['search_path=pg_catalog']
  AND p.provolatile='v' AND p.prosecdef=true AND NOT p.proisstrict AND NOT p.proleakproof
  AND p.proparallel='u'
  AND (SELECT array_agg(a.grantee::regrole::text||':'||a.privilege_type||':'||a.is_grantable::text ORDER BY a.grantee::regrole::text)
       FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a)
       =ARRAY['openetrm_runtime:EXECUTE:false','openetrm_security_owner:EXECUTE:false']
 ) THEN RAISE EXCEPTION 'index_display_predecessor';END IF;
END$$;

ALTER TABLE ref_data.price_index_definitions ADD COLUMN name text
 CHECK(name IS NULL OR(name=btrim(name) AND length(name) BETWEEN 1 AND 300 AND name !~ U&'[\0001-\001f\007f-\009f]'));
ALTER TABLE ref_data.display_edits ADD COLUMN price_index_code ref_data.code;
ALTER TABLE ref_data.display_edits ADD FOREIGN KEY(catalog_id,source_revision_id,price_index_code)
 REFERENCES ref_data.price_index_definitions(catalog_id,revision_id,code);
ALTER TABLE ref_data.display_edits ADD FOREIGN KEY(catalog_id,revision_id,price_index_code)
 REFERENCES ref_data.price_index_definitions(catalog_id,revision_id,code);
ALTER TABLE ref_data.display_edits ALTER COLUMN table_name SET EXPRESSION AS
 (CASE WHEN currency_code IS NOT NULL THEN 'currencies' WHEN commodity_code IS NOT NULL THEN 'commodities'
  WHEN location_code IS NOT NULL THEN 'locations' WHEN location_type_code IS NOT NULL THEN 'location_types' WHEN unit_code IS NOT NULL THEN 'units'
  WHEN exchange_code IS NOT NULL THEN 'exchanges' WHEN clearing_house_code IS NOT NULL THEN 'clearing_houses'
  WHEN futures_product_code IS NOT NULL THEN 'futures_products' WHEN futures_series_code IS NOT NULL THEN 'futures_series'
  WHEN price_index_code IS NOT NULL THEN 'price_index_definitions' END);
ALTER TABLE ref_data.display_edits ALTER COLUMN item_code SET EXPRESSION AS
 (coalesce(currency_code,commodity_code,location_code,location_type_code,unit_code,exchange_code,clearing_house_code,futures_product_code,futures_series_code,price_index_code));
ALTER TABLE ref_data.display_edits DROP CONSTRAINT display_edits_check;
ALTER TABLE ref_data.display_edits ADD CONSTRAINT display_edits_single_item
 CHECK(num_nonnulls(currency_code,commodity_code,location_code,location_type_code,unit_code,exchange_code,clearing_house_code,futures_product_code,futures_series_code,price_index_code)=1);

CREATE OR REPLACE FUNCTION security.reference_display_editor_fields(table_name text) RETURNS jsonb
LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT coalesce(jsonb_agg(jsonb_build_object('key',field_key,'label',field_label,'kind',field_kind,'nullable',optional,'maxLength',maximum) ORDER BY position),'[]'::jsonb)
 FROM(VALUES
  ('currencies',1,'name','Name','text',false,300),('commodities',1,'name','Name','text',false,300),
  ('locations',1,'name','Name','text',false,300),('locations',2,'latitude','Latitude','decimal',true,48),('locations',3,'longitude','Longitude','decimal',true,48),
  ('location_types',1,'description','Description','text',false,300),('units',1,'symbol','Display symbol','text',false,80),
  ('exchanges',1,'name','Name','text',false,300),('clearing_houses',1,'name','Name','text',false,300),
  ('price_index_definitions',1,'name','Name','text',false,300),
  ('futures_products',1,'name','Name','text',false,300),('futures_series',1,'series_label','Contract label','text',false,300)
 )d(category,position,field_key,field_label,field_kind,optional,maximum) WHERE category=table_name;
$$;

CREATE OR REPLACE FUNCTION security.save_reference_display_edit(catalog uuid,source uuid,base uuid,operation uuid,table_name text,item text,changes jsonb)
RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE c security.request_contexts;t text;fields text[];existing ref_data.display_edits;request jsonb;found_item boolean;rows bigint:=0;part bigint;key text;value text;
BEGIN
 c=security.reference_display_actor(catalog,source,'WriteReferenceData',true);
 fields=security.reference_display_fields(table_name);
 IF operation IS NULL OR operation='00000000-0000-0000-0000-000000000000' OR base IS NULL OR item IS NULL OR item!~'^[a-z][a-z0-9_.-]{0,63}$'
 OR cardinality(fields)=0 OR jsonb_typeof(changes) IS DISTINCT FROM 'object' OR changes='{}'::jsonb
 OR EXISTS(SELECT 1 FROM jsonb_object_keys(changes)k WHERE NOT k=ANY(fields)) THEN RAISE EXCEPTION 'reference_edit';END IF;
 FOR key,value IN SELECT k,v#>>'{}' FROM jsonb_each(changes)e(k,v) LOOP
  IF key IN('latitude','longitude') THEN
   IF value IS NOT NULL AND(value!~'^-?(0|[1-9][0-9]*)([.][0-9]+)?$' OR length(value)>48) THEN RAISE EXCEPTION 'reference_edit';END IF;
  ELSIF jsonb_typeof(changes->key) IS DISTINCT FROM 'string' OR value IS NULL OR value<>btrim(value) OR length(value) NOT BETWEEN 1 AND 300 OR value~'[[:cntrl:]]' THEN RAISE EXCEPTION 'reference_edit';END IF;
 END LOOP;
 PERFORM 1 FROM security.principals WHERE id=c.actor_id FOR UPDATE;
 PERFORM pg_advisory_xact_lock(hashtextextended(catalog::text||source::text||c.tenant_id::text||c.workspace_id::text,730849147));
 c=security.reference_display_actor(catalog,source,'WriteReferenceData',true);
 request=jsonb_build_object('source',source,'base',base,'table',table_name,'code',item,'values',changes);
 SELECT * INTO existing FROM ref_data.display_edits WHERE catalog_id=catalog AND revision_id=operation;
 IF FOUND THEN
  IF(existing.tenant_id,existing.workspace_id,existing.actor_id) IS DISTINCT FROM(c.tenant_id,c.workspace_id,c.actor_id) THEN RAISE EXCEPTION 'reference_denied' USING ERRCODE='42501';END IF;
  IF existing.request<>request THEN RAISE EXCEPTION 'reference_conflict';END IF;
  RETURN jsonb_build_object('revisionId',operation,'state','draft');
 END IF;
 -- Each review is a single edit from the currently applied labels. A chain
 -- of unpublished drafts must not smuggle unreviewed ancestor changes.
 IF base IS DISTINCT FROM coalesce((SELECT v.display_revision_id FROM presentation.reference_display_versions v
 WHERE(v.tenant_id,v.workspace_id,v.catalog_id,v.source_revision_id)=(c.tenant_id,c.workspace_id,catalog,source)
 ORDER BY v.version DESC LIMIT 1),source) THEN RAISE EXCEPTION 'reference_conflict';END IF;
 IF(SELECT count(*) FROM ref_data.display_edits WHERE catalog_id=catalog AND source_revision_id=source AND(tenant_id,workspace_id)=(c.tenant_id,c.workspace_id))>=64 THEN RAISE EXCEPTION 'reference_limit';END IF;
 EXECUTE format('SELECT EXISTS(SELECT 1 FROM ref_data.%I WHERE catalog_id=$1 AND revision_id=$2 AND code=$3)',table_name) INTO found_item USING catalog,base,item;
 IF NOT found_item THEN RAISE EXCEPTION 'reference_edit';END IF;
 FOREACH t IN ARRAY security.reference_display_tables() LOOP
  EXECUTE format('SELECT count(*) FROM ref_data.%I WHERE catalog_id=$1 AND revision_id=$2',t) INTO part USING catalog,base;rows=rows+part;
 END LOOP;
 IF rows>100000 THEN RAISE EXCEPTION 'reference_limit';END IF;
 INSERT INTO ref_data.revisions(catalog_id,id,revision_key) VALUES(catalog,operation,'display_'||replace(operation::text,'-',''));
 FOREACH t IN ARRAY security.reference_display_tables() LOOP
  EXECUTE format('INSERT INTO ref_data.%1$I SELECT(jsonb_populate_record(NULL::ref_data.%1$I,to_jsonb(r)||jsonb_build_object(''revision_id'',$3)||CASE WHEN $4 AND to_jsonb(r)->>''code''=$5 THEN $6 ELSE ''{}''::jsonb END)).* FROM ref_data.%1$I r WHERE catalog_id=$1 AND revision_id=$2',t)
   USING catalog,base,operation,t=table_name,item,changes;
 END LOOP;
 INSERT INTO ref_data.display_edits(catalog_id,revision_id,source_revision_id,base_revision_id,tenant_id,workspace_id,actor_id,
  currency_code,commodity_code,location_code,location_type_code,unit_code,exchange_code,clearing_house_code,futures_product_code,futures_series_code,price_index_code,request,recorded_at)
 VALUES(catalog,operation,source,base,c.tenant_id,c.workspace_id,c.actor_id,
  CASE WHEN table_name='currencies' THEN item END,CASE WHEN table_name='commodities' THEN item END,
  CASE WHEN table_name='locations' THEN item END,CASE WHEN table_name='location_types' THEN item END,CASE WHEN table_name='units' THEN item END,
  CASE WHEN table_name='exchanges' THEN item END,CASE WHEN table_name='clearing_houses' THEN item END,
  CASE WHEN table_name='futures_products' THEN item END,CASE WHEN table_name='futures_series' THEN item END,CASE WHEN table_name='price_index_definitions' THEN item END,request,clock_timestamp());
 PERFORM security.reference_display_actor(catalog,source,'WriteReferenceData',true);
 RETURN jsonb_build_object('revisionId',operation,'state','draft');
END $$;

COMMIT;
