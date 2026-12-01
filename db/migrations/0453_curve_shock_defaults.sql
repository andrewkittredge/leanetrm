-- D502: a curve owns the default size of the price shock risk applies to it. A curve-definition (future or forward) or
-- custom-curve version is published with its first default, from the version's start; later revisions are dated facts on
-- the certified trading publication chain, so a run reads the default known at its cutoff. A seeded curve has no
-- definition to publish and receives its first default by revision. Nothing is backfilled: an earlier version or seeded
-- curve has no default until one is recorded, and a coordinate without one keeps an explicitly entered size.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT 1 FROM security.epoch WHERE id FOR UPDATE;
SELECT pg_advisory_xact_lock(730849102);

-- One owner's identity as text, for an index over each owner's revisions.
CREATE FUNCTION market_data.curve_shock_key(kind text,revision uuid,code text,definition uuid,definition_version integer,curve uuid,curve_version integer)
RETURNS text LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT kind||'|'||coalesce(revision::text,'')||'|'||coalesce(code,'')||'|'||coalesce(definition::text,'')||'|'||coalesce(definition_version::text,'')
  ||'|'||coalesce(curve::text,'')||'|'||coalesce(curve_version::text,'')
$$;
CREATE TABLE market_data.curve_shock_defaults(
 catalog_id uuid NOT NULL REFERENCES market_data.catalogs(id),id uuid NOT NULL,
 owner_kind text NOT NULL CHECK(owner_kind IN('native_curve','defined_curve','custom_curve')),
 revision_id uuid,curve_code ref_data.code,definition_id uuid,definition_version integer,custom_curve_id uuid,custom_curve_version integer,
 revision integer NOT NULL CHECK(revision>0),previous_id uuid,
 basis text NOT NULL CHECK(basis IN('absolute','trading_ticks')),amount ref_data.exact_number,ticks integer,
 -- Null applies from the owner's start; a dated revision never precedes its predecessor's date.
 effective_at ref_data.instant,
 publication_order integer NOT NULL,
 actor_id uuid NOT NULL REFERENCES security.principals(id),request_id uuid NOT NULL,
 reason text NOT NULL CHECK(length(btrim(reason)) BETWEEN 1 AND 500),
 owner_key text NOT NULL GENERATED ALWAYS AS(market_data.curve_shock_key(owner_kind,revision_id,curve_code,definition_id,definition_version,custom_curve_id,custom_curve_version)) STORED,
 PRIMARY KEY(catalog_id,id),UNIQUE(catalog_id,owner_key,revision),
 FOREIGN KEY(catalog_id,revision_id,curve_code) REFERENCES market_data.curves(catalog_id,revision_id,code),
 FOREIGN KEY(catalog_id,definition_id,definition_version) REFERENCES market_data.curve_definition_versions(catalog_id,definition_id,version),
 FOREIGN KEY(catalog_id,custom_curve_id,custom_curve_version) REFERENCES market_data.custom_curve_versions(catalog_id,curve_id,version),
 FOREIGN KEY(catalog_id,previous_id) REFERENCES market_data.curve_shock_defaults(catalog_id,id),
 FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order),
 CHECK((revision=1)=(previous_id IS NULL)),
 CHECK((
  owner_kind='native_curve' AND num_nonnulls(revision_id,curve_code)=2 AND num_nonnulls(definition_id,definition_version,custom_curve_id,custom_curve_version)=0
  OR owner_kind='defined_curve' AND num_nonnulls(definition_id,definition_version)=2 AND num_nonnulls(revision_id,curve_code,custom_curve_id,custom_curve_version)=0
  OR owner_kind='custom_curve' AND num_nonnulls(custom_curve_id,custom_curve_version)=2 AND num_nonnulls(revision_id,curve_code,definition_id,definition_version)=0
 ) IS TRUE),
 -- Risk evaluates half, nominal and double steps exactly. A computed custom output has no trading tick.
 CHECK((
  basis='absolute' AND amount>0 AND mod(amount*1000000000000000000,2)=0 AND amount*2<1e24 AND ticks IS NULL
  OR basis='trading_ticks' AND amount IS NULL AND ticks BETWEEN 1 AND 1000 AND owner_kind<>'custom_curve'
 ) IS TRUE)
);
CREATE TABLE market_data.curve_shock_default_commands(
 catalog_id uuid NOT NULL REFERENCES market_data.catalogs(id),actor_id uuid NOT NULL REFERENCES security.principals(id),
 request_id uuid NOT NULL,command jsonb NOT NULL,default_id uuid NOT NULL,outcome jsonb NOT NULL,
 source_inputs jsonb NOT NULL,source_as_of ref_data.instant NOT NULL,authority_until timestamptz NOT NULL,
 PRIMARY KEY(catalog_id,actor_id,request_id),
 FOREIGN KEY(catalog_id,default_id) REFERENCES market_data.curve_shock_defaults(catalog_id,id)
);
DO $$DECLARE t text;BEGIN
 FOREACH t IN ARRAY ARRAY['curve_shock_defaults','curve_shock_default_commands'] LOOP
  EXECUTE format('ALTER TABLE market_data.%I OWNER TO openetrm_security_owner',t);
  EXECUTE format('ALTER TABLE market_data.%I ENABLE ROW LEVEL SECURITY',t);
  EXECUTE format('ALTER TABLE market_data.%I FORCE ROW LEVEL SECURITY',t);
  EXECUTE format('CREATE POLICY internal_content ON market_data.%I TO openetrm_security_owner USING(true) WITH CHECK(true)',t);
  EXECUTE format('CREATE TRIGGER immutable_record BEFORE UPDATE OR DELETE ON market_data.%I FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt()',t);
 END LOOP;
END$$;

-- The owner and default in the shapes the API states them.
CREATE FUNCTION market_data.curve_shock_owner(d market_data.curve_shock_defaults) RETURNS jsonb
LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT jsonb_build_object('kind',d.owner_kind)||CASE d.owner_kind
 WHEN 'native_curve' THEN jsonb_build_object('curve',jsonb_build_object('revision',jsonb_build_object('catalogId',d.catalog_id,'revisionId',d.revision_id),'code',d.curve_code))
 WHEN 'defined_curve' THEN jsonb_build_object('catalogId',d.catalog_id,'definitionId',d.definition_id,'version',d.definition_version)
 WHEN 'custom_curve' THEN jsonb_build_object('catalogId',d.catalog_id,'curveId',d.custom_curve_id,'version',d.custom_curve_version) END
$$;
CREATE FUNCTION market_data.curve_shock_policy(d market_data.curve_shock_defaults) RETURNS jsonb
LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT jsonb_build_object('basis',d.basis,'amount',trim_scale(d.amount)::text,'ticks',d.ticks)
$$;
CREATE FUNCTION market_data.curve_shock_owner_key(d market_data.curve_shock_defaults) RETURNS text
LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT market_data.curve_shock_key(d.owner_kind,d.revision_id,d.curve_code,d.definition_id,d.definition_version,d.custom_curve_id,d.custom_curve_version)
$$;
-- Instants are stated in UTC whatever the session's time zone.
CREATE FUNCTION market_data.curve_shock_document(d market_data.curve_shock_defaults,known_at timestamptz) RETURNS jsonb
LANGUAGE sql STABLE SET search_path=pg_catalog SET TimeZone='UTC' AS $$
 SELECT jsonb_build_object('id',d.id,'owner',market_data.curve_shock_owner(d),'revision',d.revision,'previousId',d.previous_id,
  'default',market_data.curve_shock_policy(d),'effectiveAt',d.effective_at,'knownAt',known_at,'reason',d.reason)
$$;

-- Reading needs current market read authority; recording needs authority to publish market definitions. Risk workers
-- do not read these facts: a run carries the sizes its request states.
CREATE FUNCTION security.curve_shock_default_authority(catalog uuid,writing boolean) RETURNS timestamptz
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE candidate timestamptz;deadline timestamptz;permission text;
BEGIN
 IF writing IS NULL OR pg_has_role(session_user,'openetrm_risk_worker','MEMBER')
  OR writing AND security.current_write_context() IS NOT TRUE
 THEN RAISE EXCEPTION 'curve_shock_default_denied' USING ERRCODE='42501';END IF;
 FOREACH permission IN ARRAY CASE WHEN writing THEN ARRAY['ReadMarketData','SealMarketDefinitions'] ELSE ARRAY['ReadMarketData'] END LOOP
  candidate=security.authority_until(permission);
  IF candidate IS NULL OR NOT isfinite(candidate) OR clock_timestamp()>=candidate OR security.market_access(catalog,permission) IS NOT TRUE
  THEN RAISE EXCEPTION 'curve_shock_default_denied' USING ERRCODE='42501';END IF;
  deadline=least(deadline,candidate);
 END LOOP;
 RETURN deadline;
END$$;

-- The owner columns of a stated owner; the stated shape must be exactly the canonical one.
CREATE FUNCTION market_data.curve_shock_identity(catalog uuid,owner jsonb) RETURNS market_data.curve_shock_defaults
LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog AS $$
DECLARE d market_data.curve_shock_defaults;
BEGIN
 d.catalog_id=catalog;d.owner_kind=owner->>'kind';
 IF d.owner_kind='native_curve' THEN
  d.revision_id=(owner#>>'{curve,revision,revisionId}')::uuid;d.curve_code=owner#>>'{curve,code}';
 ELSIF d.owner_kind='defined_curve' THEN
  d.definition_id=(owner->>'definitionId')::uuid;d.definition_version=(owner->>'version')::integer;
 ELSIF d.owner_kind='custom_curve' THEN
  d.custom_curve_id=(owner->>'curveId')::uuid;d.custom_curve_version=(owner->>'version')::integer;
 ELSE RAISE EXCEPTION 'curve_shock_owner';END IF;
 IF market_data.curve_shock_owner(d) IS DISTINCT FROM owner THEN RAISE EXCEPTION 'curve_shock_owner';END IF;
 RETURN d;
EXCEPTION WHEN invalid_text_representation OR numeric_value_out_of_range OR check_violation THEN RAISE EXCEPTION 'curve_shock_owner';
END$$;

-- The canonical owner of a stated one, visible and known at the selected context. A seeded curve materialized from a
-- definition is owned by that exact definition version. `fresh` admits a version published by this very transaction,
-- which has no knowledge receipt yet.
CREATE FUNCTION market_data.curve_shock_target(catalog uuid,owner jsonb,context uuid,fresh boolean) RETURNS market_data.curve_shock_defaults
LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog AS $$
DECLARE d market_data.curve_shock_defaults;c market_data.curves;v market_data.curve_definition_versions;
 u market_data.custom_curve_versions;known_at timestamptz;
BEGIN
 d=market_data.curve_shock_identity(catalog,owner);
 IF NOT fresh THEN
  SELECT i.known_at INTO STRICT known_at FROM security.operation_read_inputs i WHERE(i.catalog_id,i.id)=(catalog,context);
 END IF;
 IF d.owner_kind='native_curve' THEN
  SELECT * INTO c FROM market_data.curves n WHERE(n.catalog_id,n.revision_id,n.code)=(catalog,d.revision_id,d.curve_code);
  IF c.code IS NULL OR fresh OR security.custom_curve_source_visible(catalog,d.revision_id) IS NOT TRUE
   OR market_data.point_trader_mark_known(catalog,d.revision_id,NULL,context) IS NOT TRUE
  THEN RAISE EXCEPTION 'curve_shock_default_source' USING ERRCODE='42501';END IF;
  IF c.definition_id IS NOT NULL THEN
   d.owner_kind='defined_curve';d.definition_id=c.definition_id;d.definition_version=c.definition_version;
   d.revision_id=NULL;d.curve_code=NULL;
  END IF;
 END IF;
 -- A version this transaction published was visible to its publisher, who still holds publishing authority.
 IF d.owner_kind='defined_curve' THEN
  SELECT * INTO v FROM market_data.curve_definition_versions n WHERE(n.catalog_id,n.definition_id,n.version)=(catalog,d.definition_id,d.definition_version);
  IF v.state IS DISTINCT FROM 'published' OR v.kind NOT IN('future','forward')
   OR fresh AND v.publication_xid IS DISTINCT FROM pg_current_xact_id()
   OR NOT fresh AND(security.curve_definition_visible(catalog,d.definition_id,d.definition_version) IS NOT TRUE
    OR NOT EXISTS(SELECT 1 FROM market_data.curve_definition_knowledge_receipts k
     WHERE(k.catalog_id,k.publication_order,k.publication_xid)=(catalog,v.publication_order,v.publication_xid) AND k.known_from<=known_at))
  THEN RAISE EXCEPTION 'curve_shock_default_source' USING ERRCODE='42501';END IF;
 ELSIF d.owner_kind='custom_curve' THEN
  SELECT * INTO u FROM market_data.custom_curve_versions n WHERE(n.catalog_id,n.curve_id,n.version)=(catalog,d.custom_curve_id,d.custom_curve_version);
  IF u.state IS DISTINCT FROM 'published'
   OR fresh AND u.publication_xid IS DISTINCT FROM pg_current_xact_id()
   OR NOT fresh AND(security.custom_curve_visible(catalog,d.custom_curve_id,d.custom_curve_version) IS NOT TRUE
    OR NOT EXISTS(SELECT 1 FROM market_data.custom_curve_knowledge_receipts k
     WHERE(k.catalog_id,k.publication_order,k.publication_xid)=(catalog,u.publication_order,u.publication_xid) AND k.known_from<=known_at))
  THEN RAISE EXCEPTION 'curve_shock_default_source' USING ERRCODE='42501';END IF;
 END IF;
 RETURN d;
EXCEPTION WHEN no_data_found THEN RAISE EXCEPTION 'curve_shock_default_context';
END$$;

-- Authority, context and owner hold when called, and again before commit.
CREATE FUNCTION security.require_curve_shock_default_commit(catalog uuid,context uuid,as_of timestamptz,owner jsonb,writing boolean,until_at timestamptz)
RETURNS void LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE known_at timestamptz;
BEGIN
 IF until_at IS NULL OR clock_timestamp()>=until_at THEN RAISE EXCEPTION 'curve_shock_default_denied' USING ERRCODE='42501';END IF;
 PERFORM security.curve_shock_default_authority(catalog,writing);
 SELECT i.known_at INTO STRICT known_at FROM security.operation_read_inputs i WHERE(i.catalog_id,i.id)=(catalog,context);
 IF as_of IS NULL OR NOT isfinite(as_of) OR as_of>known_at THEN RAISE EXCEPTION 'curve_shock_default_context';END IF;
 PERFORM market_data.curve_shock_target(catalog,owner,context,false);
 IF clock_timestamp()>=until_at THEN RAISE EXCEPTION 'curve_shock_default_denied' USING ERRCODE='42501';END IF;
EXCEPTION WHEN no_data_found THEN RAISE EXCEPTION 'curve_shock_default_context';
END$$;

-- Revisions of one owner known at the context: certified, inside its trading prefix.
CREATE FUNCTION market_data.known_curve_shock_defaults(catalog uuid,context uuid,target market_data.curve_shock_defaults)
RETURNS TABLE(d market_data.curve_shock_defaults,known_from timestamptz)
LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 SELECT v,k.known_from FROM market_data.curve_shock_defaults v
 JOIN trading.knowledge_receipts k ON(k.catalog_id,k.publication_order)=(v.catalog_id,v.publication_order)
 JOIN security.operation_read_inputs i ON(i.catalog_id,i.id)=(catalog,context)
 WHERE v.catalog_id=catalog AND v.owner_key=market_data.curve_shock_owner_key(target)
  AND v.publication_order<=i.trading_prefix AND k.known_from<=i.known_at
$$;

-- Each owner's default in force at `as_of`, as known at the context: the latest known revision whose date has arrived.
CREATE FUNCTION security.read_curve_shock_defaults(catalog uuid,context uuid,as_of timestamptz,owners jsonb) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE deadline timestamptz=security.curve_shock_default_authority(catalog,false);owner jsonb;target market_data.curve_shock_defaults;
 result jsonb='[]';selected jsonb;head integer;known_at timestamptz;
BEGIN
 IF jsonb_typeof(owners) IS DISTINCT FROM 'array' OR jsonb_array_length(owners) NOT BETWEEN 1 AND 4096
 THEN RAISE EXCEPTION 'curve_shock_default_input';END IF;
 SELECT i.known_at INTO known_at FROM security.operation_read_inputs i WHERE(i.catalog_id,i.id)=(catalog,context);
 IF known_at IS NULL OR as_of IS NULL OR NOT isfinite(as_of) OR as_of>known_at THEN RAISE EXCEPTION 'curve_shock_default_context';END IF;
 FOR owner IN SELECT value FROM jsonb_array_elements(owners) LOOP
  target=market_data.curve_shock_target(catalog,owner,context,false);
  SELECT (array_agg(market_data.curve_shock_document(k.d,k.known_from) ORDER BY (k.d).revision DESC)
    FILTER(WHERE (k.d).effective_at IS NULL OR (k.d).effective_at<=as_of))[1],coalesce(max((k.d).revision),0)
   INTO selected,head FROM market_data.known_curve_shock_defaults(catalog,context,target) k;
  result=result||jsonb_build_array(jsonb_build_object('stated',owner,'owner',market_data.curve_shock_owner(target),
   'status',CASE WHEN selected IS NULL THEN 'missing' ELSE 'configured' END,'selected',selected,'headRevision',head));
 END LOOP;
 IF clock_timestamp()>=deadline THEN RAISE EXCEPTION 'curve_shock_default_denied' USING ERRCODE='42501';END IF;
 RETURN result;
END$$;

-- One owner's known revisions, newest first, a page at a time.
CREATE FUNCTION security.curve_shock_default_history(catalog uuid,context uuid,as_of timestamptz,owner jsonb,page_offset integer,page_limit integer) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE deadline timestamptz=security.curve_shock_default_authority(catalog,false);target market_data.curve_shock_defaults;result jsonb;
BEGIN
 IF page_offset IS NULL OR page_offset<0 OR page_limit IS NULL OR page_limit NOT BETWEEN 1 AND 100 THEN RAISE EXCEPTION 'curve_shock_default_input';END IF;
 PERFORM security.require_curve_shock_default_commit(catalog,context,as_of,owner,false,deadline);
 target=market_data.curve_shock_target(catalog,owner,context,false);
 WITH page AS(
  SELECT market_data.curve_shock_document(k.d,k.known_from) document,(k.d).revision revision
  FROM market_data.known_curve_shock_defaults(catalog,context,target) k ORDER BY (k.d).revision DESC OFFSET page_offset LIMIT page_limit+1
 ), numbered AS(SELECT *,row_number() OVER(ORDER BY revision DESC) n FROM page)
 SELECT jsonb_build_object('owner',market_data.curve_shock_owner(target),
  'revisions',coalesce(jsonb_agg(document ORDER BY n) FILTER(WHERE n<=page_limit),'[]'),'hasMore',count(*)>page_limit) INTO result FROM numbered;
 IF clock_timestamp()>=deadline THEN RAISE EXCEPTION 'curve_shock_default_denied' USING ERRCODE='42501';END IF;
 RETURN result;
END$$;

-- The exact stored default a command states, or an input error.
CREATE FUNCTION market_data.curve_shock_stated(d market_data.curve_shock_defaults,policy jsonb) RETURNS market_data.curve_shock_defaults
LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog AS $$
BEGIN
 IF trading.rec_keys(policy,ARRAY['basis','amount','ticks']) IS NOT TRUE OR jsonb_typeof(policy->'basis') IS DISTINCT FROM 'string'
  OR jsonb_typeof(policy->'amount') NOT IN('string','null') OR jsonb_typeof(policy->'ticks') NOT IN('number','null')
  OR policy->>'amount' IS NOT NULL AND policy->>'amount' !~ '^(0|[1-9][0-9]{0,23})(\.[0-9]{1,18})?$'
  OR policy->>'ticks' IS NOT NULL AND policy->>'ticks' !~ '^[1-9][0-9]{0,3}$'
 THEN RAISE EXCEPTION 'curve_shock_default_input';END IF;
 d.basis=policy->>'basis';d.amount=(policy->>'amount')::numeric;d.ticks=(policy->>'ticks')::integer;
 IF (d.basis='absolute' AND d.amount>0 AND mod(d.amount*1000000000000000000,2)=0 AND d.amount*2<1e24 AND d.ticks IS NULL
   OR d.basis='trading_ticks' AND d.amount IS NULL AND d.ticks BETWEEN 1 AND 1000 AND d.owner_kind<>'custom_curve') IS NOT TRUE
 THEN RAISE EXCEPTION 'curve_shock_default_input';END IF;
 RETURN d;
EXCEPTION WHEN invalid_text_representation OR numeric_value_out_of_range THEN RAISE EXCEPTION 'curve_shock_default_input';
END$$;

-- Appends the next revision of an owner's default. The default in force from the same instant, its latest revision there,
-- being the same is the existing fact (D238); an earlier, superseded revision at that instant is not.
CREATE FUNCTION market_data.append_curve_shock_default(d market_data.curve_shock_defaults,expected integer,actor uuid,request uuid,reason text)
RETURNS jsonb LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE head market_data.curve_shock_defaults;matching market_data.curve_shock_defaults;
BEGIN
 SELECT * INTO head FROM market_data.curve_shock_defaults v WHERE v.catalog_id=d.catalog_id
  AND v.owner_key=market_data.curve_shock_owner_key(d) ORDER BY v.revision DESC LIMIT 1;
 SELECT * INTO matching FROM market_data.curve_shock_defaults v WHERE v.catalog_id=d.catalog_id
  AND v.owner_key=market_data.curve_shock_owner_key(d) AND v.effective_at IS NOT DISTINCT FROM d.effective_at
  ORDER BY v.revision DESC LIMIT 1;
 IF matching.id IS NOT NULL AND market_data.curve_shock_policy(matching)=market_data.curve_shock_policy(d) THEN
  RETURN jsonb_build_object('id',matching.id,'owner',market_data.curve_shock_owner(matching),'revision',matching.revision,
   'effectiveAt',matching.effective_at,'default',market_data.curve_shock_policy(matching),'changed',false);
 END IF;
 IF coalesce(head.revision,0)<>expected THEN RAISE EXCEPTION 'curve_shock_default_stale';END IF;
 IF head.id IS NOT NULL AND head.effective_at IS NOT NULL AND(d.effective_at IS NULL OR d.effective_at<head.effective_at)
 THEN RAISE EXCEPTION 'curve_shock_default_time';END IF;
 d.id=gen_random_uuid();d.revision=coalesce(head.revision,0)+1;d.previous_id=head.id;d.actor_id=actor;d.request_id=request;d.reason=btrim(reason);
 SELECT coalesce(max(publication_order),0)+1 INTO d.publication_order FROM trading.publications WHERE catalog_id=d.catalog_id;
 INSERT INTO trading.publications VALUES(d.catalog_id,d.publication_order,pg_current_xact_id());
 INSERT INTO market_data.curve_shock_defaults(catalog_id,id,owner_kind,revision_id,curve_code,definition_id,definition_version,custom_curve_id,
  custom_curve_version,revision,previous_id,basis,amount,ticks,effective_at,publication_order,actor_id,request_id,reason)
 VALUES(d.catalog_id,d.id,d.owner_kind,d.revision_id,d.curve_code,d.definition_id,d.definition_version,d.custom_curve_id,
  d.custom_curve_version,d.revision,d.previous_id,d.basis,d.amount,d.ticks,d.effective_at,d.publication_order,d.actor_id,d.request_id,d.reason);
 RETURN jsonb_build_object('id',d.id,'owner',market_data.curve_shock_owner(d),'revision',d.revision,
  'effectiveAt',d.effective_at,'default',market_data.curve_shock_policy(d),'changed',true);
END$$;

-- A revision recorded by a person or the assistant, idempotent by request identity.
CREATE FUNCTION security.record_curve_shock_default(catalog uuid,context uuid,as_of timestamptz,body jsonb) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE deadline timestamptz=security.curve_shock_default_authority(catalog,true);actor uuid=security.custom_curve_actor(catalog,'SealMarketDefinitions');
 d market_data.curve_shock_defaults;prior market_data.curve_shock_default_commands;cut security.operation_read_coordinates;
 operation uuid;outcome jsonb;
BEGIN
 IF trading.rec_keys(body,ARRAY['requestId','owner','expectedRevision','default','effectiveAt','reason']) IS NOT TRUE
  OR jsonb_typeof(body->'requestId') IS DISTINCT FROM 'string' OR jsonb_typeof(body->'effectiveAt') NOT IN('string','null')
  OR jsonb_typeof(body->'reason') IS DISTINCT FROM 'string' OR length(btrim(body->>'reason')) NOT BETWEEN 1 AND 500
  OR jsonb_typeof(body->'expectedRevision') IS DISTINCT FROM 'number' OR body->>'expectedRevision' !~ '^(0|[1-9][0-9]{0,8})$'
  OR pg_column_size(body)>16384 OR actor IS NULL THEN RAISE EXCEPTION 'curve_shock_default_input';END IF;
 operation=(body->>'requestId')::uuid;
 IF operation='00000000-0000-0000-0000-000000000000'::uuid THEN RAISE EXCEPTION 'curve_shock_default_input';END IF;
 PERFORM pg_advisory_xact_lock(730849102);
 PERFORM security.require_curve_shock_default_commit(catalog,context,as_of,body->'owner',true,deadline);
 SELECT * INTO STRICT cut FROM security.operation_read_inputs i WHERE(i.catalog_id,i.id)=(catalog,context);
 d=market_data.curve_shock_stated(market_data.curve_shock_target(catalog,body->'owner',context,false),body->'default');
 d.effective_at=(body->>'effectiveAt')::timestamptz;
 IF d.effective_at IS NOT NULL AND(NOT isfinite(d.effective_at) OR d.effective_at<TIMESTAMPTZ '1901-01-01Z' OR d.effective_at>=TIMESTAMPTZ '2200-01-01Z')
 THEN RAISE EXCEPTION 'curve_shock_default_input';END IF;
 body=body||jsonb_build_object('owner',market_data.curve_shock_owner(d),'default',market_data.curve_shock_policy(d),'effectiveAt',d.effective_at,'reason',btrim(body->>'reason'));
 SELECT * INTO prior FROM market_data.curve_shock_default_commands r WHERE(r.catalog_id,r.actor_id,r.request_id)=(catalog,actor,operation);
 IF FOUND THEN
  IF prior.command<>body THEN RAISE EXCEPTION 'curve_shock_default_request_conflict';END IF;
  RETURN prior.outcome;
 END IF;
 outcome=market_data.append_curve_shock_default(d,(body->>'expectedRevision')::integer,actor,operation,body->>'reason')||jsonb_build_object('requestId',operation);
 INSERT INTO market_data.curve_shock_default_commands VALUES(catalog,actor,operation,body,(outcome->>'id')::uuid,outcome,
  jsonb_build_object('businessOn',cut.effective_on,'knownAt',cut.known_at,'systemId',cut.system_id,'timeline',cut.timeline),as_of,deadline);
 PERFORM security.require_curve_shock_default_commit(catalog,context,as_of,body->'owner',true,deadline);
 RETURN outcome;
EXCEPTION WHEN invalid_text_representation OR numeric_value_out_of_range OR invalid_datetime_format OR datetime_field_overflow
 THEN RAISE EXCEPTION 'curve_shock_default_input';
END$$;

-- A command's first outcome and certified inputs, so a retry after the page's read expired re-resolves them.
CREATE FUNCTION security.curve_shock_default_status(catalog uuid,operation uuid) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE deadline timestamptz=security.curve_shock_default_authority(catalog,true);actor uuid=security.custom_curve_actor(catalog,'SealMarketDefinitions');
 command market_data.curve_shock_default_commands;
BEGIN
 SELECT * INTO command FROM market_data.curve_shock_default_commands r WHERE(r.catalog_id,r.actor_id,r.request_id)=(catalog,actor,operation);
 IF NOT FOUND THEN RETURN jsonb_build_object('state','not_recorded','outcome',NULL);END IF;
 IF clock_timestamp()>=deadline THEN RAISE EXCEPTION 'curve_shock_default_denied' USING ERRCODE='42501';END IF;
 RETURN jsonb_build_object('state','recorded','outcome',command.outcome,'command',command.command,'sourceInputs',command.source_inputs,'asOf',command.source_as_of);
END$$;

-- The first default of a version this transaction publishes, from the version's start. Publishing a visible version again
-- with the default it was published with is the existing fact. A version published by an earlier transaction, without a
-- default or with another one, takes a revision instead.
CREATE FUNCTION security.publish_curve_shock_default(catalog uuid,owner jsonb,policy jsonb,request uuid) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE actor uuid=security.custom_curve_actor(catalog,'SealMarketDefinitions');d market_data.curve_shock_defaults;
 first market_data.curve_shock_defaults;published xid8;visible boolean;
BEGIN
 PERFORM security.curve_shock_default_authority(catalog,true);
 IF actor IS NULL OR request IS NULL OR owner->>'kind' NOT IN('defined_curve','custom_curve') THEN RAISE EXCEPTION 'curve_shock_default_input';END IF;
 PERFORM pg_advisory_xact_lock(730849102);
 d=market_data.curve_shock_stated(market_data.curve_shock_identity(catalog,owner),policy);
 IF d.owner_kind='defined_curve' THEN
  SELECT v.publication_xid INTO published FROM market_data.curve_definition_versions v
   WHERE(v.catalog_id,v.definition_id,v.version)=(catalog,d.definition_id,d.definition_version) AND v.state='published';
  visible=security.curve_definition_visible(catalog,d.definition_id,d.definition_version);
 ELSE
  SELECT v.publication_xid INTO published FROM market_data.custom_curve_versions v
   WHERE(v.catalog_id,v.curve_id,v.version)=(catalog,d.custom_curve_id,d.custom_curve_version) AND v.state='published';
  visible=security.custom_curve_visible(catalog,d.custom_curve_id,d.custom_curve_version);
 END IF;
 IF published IS DISTINCT FROM pg_current_xact_id() THEN
  IF published IS NULL OR visible IS NOT TRUE THEN RAISE EXCEPTION 'curve_shock_default_source' USING ERRCODE='42501';END IF;
  SELECT * INTO first FROM market_data.curve_shock_defaults v
   WHERE v.catalog_id=catalog AND v.owner_key=market_data.curve_shock_owner_key(d) AND v.revision=1;
  IF first.id IS NULL OR first.effective_at IS NOT NULL OR market_data.curve_shock_policy(first)<>market_data.curve_shock_policy(d)
  THEN RAISE EXCEPTION 'curve_shock_default_publication';END IF;
  RETURN jsonb_build_object('id',first.id,'owner',market_data.curve_shock_owner(first),'revision',1,
   'effectiveAt',NULL,'default',market_data.curve_shock_policy(first),'changed',false);
 END IF;
 d=market_data.curve_shock_stated(market_data.curve_shock_target(catalog,owner,NULL,true),policy);
 RETURN market_data.append_curve_shock_default(d,0,actor,request,'Published with the curve version.');
END$$;

-- A contract curve-definition or custom-curve version is published with its default; earlier versions are left as they are.
CREATE FUNCTION market_data.require_published_curve_shock_default() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 -- Each table's row is read in its own statement: PL/pgSQL resolves every field an expression names.
 IF TG_TABLE_NAME='curve_definition_versions' THEN
  IF NEW.kind IN('future','forward') AND NOT EXISTS(SELECT 1 FROM market_data.curve_shock_defaults d
    WHERE(d.catalog_id,d.owner_kind,d.definition_id,d.definition_version,d.revision)=(NEW.catalog_id,'defined_curve',NEW.definition_id,NEW.version,1)
     AND d.effective_at IS NULL)
  THEN RAISE EXCEPTION 'curve_shock_default_required' USING ERRCODE='23514';END IF;
 ELSIF NOT EXISTS(SELECT 1 FROM market_data.curve_shock_defaults d
   WHERE(d.catalog_id,d.owner_kind,d.custom_curve_id,d.custom_curve_version,d.revision)=(NEW.catalog_id,'custom_curve',NEW.curve_id,NEW.version,1)
    AND d.effective_at IS NULL)
 THEN RAISE EXCEPTION 'curve_shock_default_required' USING ERRCODE='23514';END IF;
 RETURN NULL;
END$$;
CREATE CONSTRAINT TRIGGER published_curve_shock_default AFTER UPDATE OF state ON market_data.curve_definition_versions
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN(OLD.state='draft' AND NEW.state='published')
 EXECUTE FUNCTION market_data.require_published_curve_shock_default();
CREATE CONSTRAINT TRIGGER published_curve_shock_default AFTER UPDATE OF state ON market_data.custom_curve_versions
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN(OLD.state='draft' AND NEW.state='published')
 EXECUTE FUNCTION market_data.require_published_curve_shock_default();

-- Before commit, a recorded command still has authority and its revision still follows its predecessor of the same owner.
CREATE FUNCTION market_data.guard_curve_shock_default_commit() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE d market_data.curve_shock_defaults;
BEGIN
 PERFORM security.curve_shock_default_authority(NEW.catalog_id,true);
 IF clock_timestamp()>=NEW.authority_until THEN RAISE EXCEPTION 'curve_shock_default_denied' USING ERRCODE='42501';END IF;
 SELECT * INTO STRICT d FROM market_data.curve_shock_defaults v WHERE(v.catalog_id,v.id)=(NEW.catalog_id,NEW.default_id);
 IF d.previous_id IS NOT NULL AND NOT EXISTS(SELECT 1 FROM market_data.curve_shock_defaults p
  WHERE(p.catalog_id,p.id)=(d.catalog_id,d.previous_id) AND p.revision=d.revision-1 AND p.owner_key=d.owner_key)
 THEN RAISE EXCEPTION 'curve_shock_default_stale';END IF;
 RETURN NULL;
END$$;
CREATE CONSTRAINT TRIGGER curve_shock_default_commit AFTER INSERT ON market_data.curve_shock_default_commands
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION market_data.guard_curve_shock_default_commit();

DO $$DECLARE f regprocedure;BEGIN
 FOREACH f IN ARRAY ARRAY[
  'market_data.curve_shock_key(text,uuid,text,uuid,integer,uuid,integer)'::regprocedure,
  'market_data.curve_shock_owner_key(market_data.curve_shock_defaults)'::regprocedure,
  'market_data.curve_shock_owner(market_data.curve_shock_defaults)'::regprocedure,
  'market_data.curve_shock_policy(market_data.curve_shock_defaults)'::regprocedure,
  'market_data.curve_shock_document(market_data.curve_shock_defaults,timestamp with time zone)'::regprocedure,
  'security.curve_shock_default_authority(uuid,boolean)'::regprocedure,
  'market_data.curve_shock_identity(uuid,jsonb)'::regprocedure,
  'market_data.curve_shock_target(uuid,jsonb,uuid,boolean)'::regprocedure,
  'security.require_curve_shock_default_commit(uuid,uuid,timestamp with time zone,jsonb,boolean,timestamp with time zone)'::regprocedure,
  'market_data.known_curve_shock_defaults(uuid,uuid,market_data.curve_shock_defaults)'::regprocedure,
  'security.read_curve_shock_defaults(uuid,uuid,timestamp with time zone,jsonb)'::regprocedure,
  'security.curve_shock_default_history(uuid,uuid,timestamp with time zone,jsonb,integer,integer)'::regprocedure,
  'market_data.curve_shock_stated(market_data.curve_shock_defaults,jsonb)'::regprocedure,
  'market_data.append_curve_shock_default(market_data.curve_shock_defaults,integer,uuid,uuid,text)'::regprocedure,
  'security.record_curve_shock_default(uuid,uuid,timestamp with time zone,jsonb)'::regprocedure,
  'security.curve_shock_default_status(uuid,uuid)'::regprocedure,
  'security.publish_curve_shock_default(uuid,jsonb,jsonb,uuid)'::regprocedure,
  'market_data.require_published_curve_shock_default()'::regprocedure,
  'market_data.guard_curve_shock_default_commit()'::regprocedure
 ] LOOP
  EXECUTE format('ALTER FUNCTION %s OWNER TO openetrm_security_owner',f);
  EXECUTE format('REVOKE ALL ON FUNCTION %s FROM PUBLIC',f);
 END LOOP;
END$$;
GRANT EXECUTE ON FUNCTION security.curve_shock_default_authority(uuid,boolean),
 security.require_curve_shock_default_commit(uuid,uuid,timestamp with time zone,jsonb,boolean,timestamp with time zone),
 security.read_curve_shock_defaults(uuid,uuid,timestamp with time zone,jsonb),
 security.curve_shock_default_history(uuid,uuid,timestamp with time zone,jsonb,integer,integer),
 security.record_curve_shock_default(uuid,uuid,timestamp with time zone,jsonb),
 security.curve_shock_default_status(uuid,uuid),
 security.publish_curve_shock_default(uuid,jsonb,jsonb,uuid)
 TO openetrm_runtime;
COMMIT;
