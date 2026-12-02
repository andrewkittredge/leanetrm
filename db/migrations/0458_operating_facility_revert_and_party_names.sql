-- F-03: Reverting an operating-facility correction to earlier values must create a new latest version
-- rather than returning the historical version as an unchanged no-op.
-- F-04: Reject duplicate active party names within the same catalog and party kind.
BEGIN;
SET LOCAL lock_timeout='5s';
SET LOCAL statement_timeout='30s';
SET LOCAL search_path=pg_catalog;
SELECT pg_advisory_xact_lock(730849102);

CREATE OR REPLACE FUNCTION physical.save_power_operating_facility(catalog uuid,request uuid,expected_version integer,candidate jsonb) RETURNS jsonb
 LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE actor uuid;body jsonb;t jsonb;saved physical.power_operating_facility_versions;prior physical.power_operating_facility_requests;
 command jsonb;result jsonb;head integer;logical_id uuid;ordinal integer;BEGIN
 actor=physical.power_operating_scope(catalog,true);
 IF request IS NULL OR request='00000000-0000-0000-0000-000000000000' OR expected_version IS NULL OR expected_version<0 OR expected_version=2147483647 THEN RAISE EXCEPTION 'power_facility_request';END IF;
 body=physical.power_operating_command(candidate);t=body->'terms';command=jsonb_build_object('expectedVersion',expected_version,'facility',body);
 IF (t->>'definitionCatalogId')::uuid IS DISTINCT FROM catalog THEN RAISE EXCEPTION 'power_facility_reference';END IF;
 PERFORM pg_advisory_xact_lock(730849102);
 PERFORM physical.power_operating_scope(catalog,true);
 IF NOT security.reference_access((t->>'referenceCatalogId')::uuid,'ReadMarketData') THEN RAISE EXCEPTION 'power_facility_reference' USING ERRCODE='42501';END IF;
 SELECT * INTO prior FROM physical.power_operating_facility_requests r WHERE(r.catalog_id,r.actor_id,r.request_id)=(catalog,actor,request);
 IF FOUND THEN
  IF prior.command IS DISTINCT FROM command THEN RAISE EXCEPTION 'power_facility_request_conflict';END IF;
  PERFORM physical.power_operating_scope(catalog,true);
  RETURN prior.outcome;
 END IF;
 IF NOT security.reference_access((t->>'referenceCatalogId')::uuid,'ReadMarketData') OR NOT EXISTS(
  SELECT 1 FROM market_data.revisions r JOIN market_data.knowledge_events e ON(e.catalog_id,e.revision_id)=(r.catalog_id,r.id) AND e.observation_id IS NULL
  WHERE(r.catalog_id,r.id,r.reference_catalog_id,r.reference_revision_id)=(catalog,(t->>'definitionRevisionId')::uuid,(t->>'referenceCatalogId')::uuid,(t->>'referenceRevisionId')::uuid) AND r.state='sealed')
 THEN RAISE EXCEPTION 'power_facility_reference' USING ERRCODE='42501';END IF;
 -- Identity and unit semantics are resolved from the selected exact reference rows.
 IF NOT EXISTS(SELECT 1 FROM ref_data.locations l LEFT JOIN ref_data.quantity_specifications p ON(p.catalog_id,p.revision_id,p.code)=(l.catalog_id,l.revision_id,t->>'powerQuantityCode')
  JOIN ref_data.quantity_specifications e ON(e.catalog_id,e.revision_id,e.code)=(l.catalog_id,l.revision_id,t->>'energyQuantityCode')
  WHERE(l.catalog_id,l.revision_id,l.code)=((t->>'referenceCatalogId')::uuid,(t->>'referenceRevisionId')::uuid,t->>'facilityCode')
   AND(l.clock_code IS NULL OR l.clock_code=t->>'clockCode') AND e.unit_code='megawatt_hour' AND e.dimension_code='energy'
   AND(t->>'kind'='solar' OR(p.unit_code='megawatt' AND p.dimension_code='power' AND p.commodity_code=e.commodity_code))
   AND(t->>'kind'<>'thermal' OR EXISTS(SELECT 1 FROM ref_data.quantity_specifications f WHERE(f.catalog_id,f.revision_id,f.code)=(l.catalog_id,l.revision_id,t->>'fuelQuantityCode') AND f.dimension_code='energy' AND f.commodity_code<>e.commodity_code)))
 THEN RAISE EXCEPTION 'power_facility_reference';END IF;
 SELECT max(v.version),min(v.facility_id::text)::uuid INTO head,logical_id FROM physical.power_operating_facility_versions v
  WHERE v.catalog_id=catalog AND(v.reference_catalog_id,v.facility_code,v.kind)=((t->>'referenceCatalogId')::uuid,t->>'facilityCode',t->>'kind');
 -- When advancing from the current head (expected_version = head), treat the save as an unchanged no-op
 -- only if the latest version already holds these exact values, so reverting a correction appends a new version.
 -- For stale/idempotent replays against an older head (expected_version <> head), match any existing version.
 IF coalesce(head,0)=expected_version THEN
  SELECT * INTO saved FROM physical.power_operating_facility_versions v WHERE v.catalog_id=catalog
   AND(v.reference_catalog_id,v.facility_code,v.kind)=((t->>'referenceCatalogId')::uuid,t->>'facilityCode',t->>'kind')
   AND v.version=head AND physical.power_operating_envelope(v)-'id'-'version'=body-'id'-'version' LIMIT 1;
 ELSE
  SELECT * INTO saved FROM physical.power_operating_facility_versions v WHERE v.catalog_id=catalog
   AND(v.reference_catalog_id,v.facility_code,v.kind)=((t->>'referenceCatalogId')::uuid,t->>'facilityCode',t->>'kind')
   AND physical.power_operating_envelope(v)-'id'-'version'=body-'id'-'version' ORDER BY v.version ASC LIMIT 1;
 END IF;
 IF FOUND THEN
  result=jsonb_build_object('requestId',request,'changed',false,'facility',physical.power_operating_envelope(saved));
 ELSE
  IF coalesce(head,0)<>expected_version OR (body->>'version')::integer<>expected_version+1
   OR(head IS NOT NULL AND logical_id IS DISTINCT FROM (body->>'id')::uuid)
   OR EXISTS(SELECT 1 FROM physical.power_operating_facility_versions v WHERE(v.catalog_id,v.facility_id)=(catalog,(body->>'id')::uuid)
     AND(v.reference_catalog_id,v.facility_code,v.kind) IS DISTINCT FROM((t->>'referenceCatalogId')::uuid,t->>'facilityCode',t->>'kind'))
  THEN RAISE EXCEPTION 'power_facility_revision_conflict';END IF;
  SELECT coalesce(max(p.publication_order),0)+1 INTO ordinal FROM trading.publications p WHERE p.catalog_id=catalog;
  INSERT INTO trading.publications VALUES(catalog,ordinal,pg_current_xact_id());
  INSERT INTO physical.power_operating_facility_versions VALUES(catalog,(body->>'id')::uuid,(body->>'version')::integer,actor,
   (t->>'definitionRevisionId')::uuid,(t->>'referenceCatalogId')::uuid,(t->>'referenceRevisionId')::uuid,t->>'facilityCode',t->>'kind',t->>'clockCode',(t->>'intervalMinutes')::integer,
   t->>'powerQuantityCode',t->>'energyQuantityCode',t->>'fuelQuantityCode',(body->>'effectiveFrom')::timestamptz,(body->>'effectiveTo')::timestamptz,
   t->>'implementation',t->(t->>'kind'),ordinal) RETURNING * INTO saved;
  result=jsonb_build_object('requestId',request,'changed',true,'facility',physical.power_operating_envelope(saved));
 END IF;
 PERFORM physical.power_operating_scope(catalog,true);
 INSERT INTO physical.power_operating_facility_requests VALUES(catalog,actor,request,command,result);
 RETURN result;
END$$;

CREATE OR REPLACE FUNCTION security.save_trade_party(catalog uuid,operation uuid,kind text,party uuid,expected integer,code text,name text,effective timestamptz) RETURNS jsonb
 LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE c security.request_contexts;prior trading.party_operations;request_value jsonb;table_name text;
 head record;party_id uuid;version integer;ordinal integer;result jsonb;duplicate_code boolean;duplicate_name boolean;
BEGIN
 IF NOT security.trading_access(catalog,'WriteTradeParties') THEN RAISE EXCEPTION 'No party write access' USING ERRCODE='42501'; END IF;
 SELECT * INTO c FROM security.request_contexts WHERE backend_pid=pg_backend_pid() AND transaction_id=pg_current_xact_id_if_assigned() AND runtime_login=session_user;
 IF c.market_context_id IS NOT NULL THEN RAISE EXCEPTION 'historical_read_only' USING ERRCODE='P0001'; END IF;
 PERFORM pg_advisory_xact_lock(730849102);
 IF NOT security.trading_access(catalog,'WriteTradeParties') THEN RAISE EXCEPTION 'Party write access expired' USING ERRCODE='42501'; END IF;
 IF operation IS NULL OR operation='00000000-0000-0000-0000-000000000000'::uuid OR kind IS NULL OR kind NOT IN('legal_entity','counterparty') OR
   (party IS NULL)<>(expected IS NULL) OR expected<1 OR party='00000000-0000-0000-0000-000000000000'::uuid OR
   code IS NULL OR code !~ '^[a-z][a-z0-9_]{0,47}$' OR name IS NULL OR name<>btrim(name) OR length(name) NOT BETWEEN 1 AND 80 OR name ~ '[[:cntrl:]]' OR
   effective IS NULL OR NOT isfinite(effective) OR effective<TIMESTAMPTZ '1901-01-01' OR effective>=TIMESTAMPTZ '2200-01-01'
 THEN RAISE EXCEPTION 'party_input' USING ERRCODE='P0001'; END IF;
 request_value=jsonb_build_object('kind',kind,'id',party,'expectedRevision',expected,'code',code,'name',name,'effectiveAt',effective AT TIME ZONE 'UTC');
 table_name=CASE kind WHEN 'legal_entity' THEN 'legal_entities' ELSE 'counterparties' END;
 SELECT * INTO prior FROM trading.party_operations WHERE catalog_id=catalog AND operation_id=operation;
 IF FOUND THEN
  IF prior.actor_id<>c.actor_id OR prior.request<>request_value THEN RAISE EXCEPTION 'party_conflict' USING ERRCODE='P0001'; END IF;
  party_id=coalesce(prior.legal_entity_id,prior.counterparty_id);version=coalesce(prior.legal_entity_revision,prior.counterparty_revision);
 ELSE
  party_id=coalesce(party,gen_random_uuid());version=1;
  IF party IS NOT NULL THEN
   EXECUTE format('SELECT * FROM trading.%I WHERE catalog_id=$1 AND id=$2 ORDER BY revision DESC LIMIT 1',table_name) INTO head USING catalog,party;
   IF head.id IS NULL OR head.revision<>expected OR head.code<>code THEN RAISE EXCEPTION 'party_conflict' USING ERRCODE='P0001'; END IF;
   IF effective<head.effective_at OR(head.name=name AND head.effective_at=effective) THEN RAISE EXCEPTION 'party_input' USING ERRCODE='P0001'; END IF;
   IF head.revision>=256 THEN RAISE EXCEPTION 'party_limit' USING ERRCODE='P0001'; END IF;
   version=head.revision+1;
  END IF;
  EXECUTE format('SELECT EXISTS(SELECT 1 FROM trading.%I WHERE catalog_id=$1 AND code=$2 AND id<>$3)',table_name) INTO duplicate_code USING catalog,code,party_id;
  IF duplicate_code THEN RAISE EXCEPTION 'party_conflict' USING ERRCODE='P0001'; END IF;
  EXECUTE format('SELECT EXISTS(SELECT 1 FROM (SELECT DISTINCT ON (id) id, name FROM trading.%I WHERE catalog_id=$1 ORDER BY id, revision DESC) latest WHERE latest.id<>$3 AND lower(btrim(latest.name))=lower(btrim($2)))',table_name)
   INTO duplicate_name USING catalog,name,party_id;
  IF duplicate_name THEN RAISE EXCEPTION 'party_duplicate_name' USING ERRCODE='P0001'; END IF;
  EXECUTE format('SELECT count(*) FROM trading.%I WHERE catalog_id=$1',table_name) INTO ordinal USING catalog;
  IF ordinal>=4096 THEN RAISE EXCEPTION 'party_limit' USING ERRCODE='P0001'; END IF;
  SELECT coalesce(max(publication_order),0)+1 INTO ordinal FROM trading.publications WHERE catalog_id=catalog;
  INSERT INTO trading.publications VALUES(catalog,ordinal,pg_current_xact_id());
  EXECUTE format('INSERT INTO trading.%I VALUES($1,$2,$3,$4,$5,$6,$7)',table_name) USING catalog,party_id,version,code,name,ordinal,effective;
  INSERT INTO trading.party_operations VALUES(catalog,operation,c.actor_id,request_value,ordinal,
   CASE WHEN kind='legal_entity' THEN party_id END,CASE WHEN kind='legal_entity' THEN version END,
   CASE WHEN kind='counterparty' THEN party_id END,CASE WHEN kind='counterparty' THEN version END);
 END IF;
 EXECUTE format('SELECT jsonb_build_object(''id'',id,''revision'',revision,''code'',code,''name'',name,''effectiveAt'',effective_at) FROM trading.%I WHERE catalog_id=$1 AND id=$2 AND revision=$3',table_name)
 INTO result USING catalog,party_id,version;
 IF NOT security.trading_access(catalog,'WriteTradeParties') THEN RAISE EXCEPTION 'Party write access expired' USING ERRCODE='42501'; END IF;
 RETURN result;
END $$;

COMMIT;
