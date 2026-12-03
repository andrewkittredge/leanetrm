-- D512 (Increment 1): versioned volatility surface definitions in market_data, published atomically with a required
-- absolute default volatility shock (D502 pattern) and dated shock-default revisions on the certified trading
-- publication chain. Every post-0465 surface fit pins its exact published definition version and active shock-default
-- revision; pre-0465 surface revisions remain immutable legacy history with null definition/default columns and zero
-- backfills. The risk worker verifies pinned fit definitions only through an attempt-fenced reader.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT 1 FROM security.epoch WHERE id FOR UPDATE;
SELECT pg_advisory_xact_lock(730849102);

-- Guard every existing function replaced or superseded by this migration.
DO $guard$ DECLARE spec record; p pg_proc; BEGIN
 FOR spec IN SELECT * FROM (VALUES
  ('trading.record_vol_surface_revision(uuid,uuid,uuid,jsonb,date,text,text,uuid,uuid,timestamptz,uuid[],jsonb,text)'::regprocedure,
   'b2f420e7b6fc3c7effda821ccc58856b7bb4bf0f0247e61397ffcb8134f931a3'),
  ('risk.submit_vol_surface_fit(uuid,uuid,uuid,uuid,timestamptz,jsonb,jsonb)'::regprocedure,
   '5448d76eed4610e297a6a9aa109151ee2e434744297cfe5ae843e50796ded711'),
  ('risk.finish_vol_surface_fit(uuid,uuid,uuid[],jsonb,text,jsonb)'::regprocedure,
   'c05df26eed12b55fdae0105d895747e0e70b6f9104604404a72ffa4ad62d1348'),
  ('security.read_vol_surface(uuid,uuid,jsonb,date,text,uuid,timestamptz,uuid[])'::regprocedure,
   '426400eeef3f17821d5ca78bc84461b51f7daaf1b50abc773c8b48318e2710a7'),
  ('security.vol_surface_library(uuid,uuid,uuid,uuid,text,text,uuid,timestamptz,uuid[],integer,integer)'::regprocedure,
   'ba631df3630e8d2e35bc9c90c4bfe93ca1d229507d7a9269de5a9107533d9425'),
  ('risk.vol_surface_fit_job(uuid,uuid,jsonb,date,text,uuid,timestamptz,uuid[])'::regprocedure,
   '949d7529dffa9ec2dc210dd646216e7e3a3fe2796e1ef20e9066a7d556b94b1e')
 ) v(signature, expected_sha) LOOP
  SELECT * INTO STRICT p FROM pg_proc WHERE oid=spec.signature;
  IF encode(sha256(convert_to(pg_get_functiondef(p.oid),'UTF8')),'hex')<>spec.expected_sha
   OR p.proowner<>'openetrm_security_owner'::regrole
   OR NOT p.prosecdef OR p.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog']
   OR p.proisstrict OR p.proleakproof OR p.provolatile<>'v' OR p.proparallel<>'u'
  THEN RAISE EXCEPTION 'vol_surface_definitions_upgrade: unexpected helper %', p.oid::regprocedure; END IF;
 END LOOP;
END$guard$;

-- 1. Versioned volatility surface definitions (market_data).
CREATE TABLE market_data.vol_surface_definitions(
 catalog_id uuid NOT NULL REFERENCES market_data.catalogs(id),
 id uuid NOT NULL,
 code text NOT NULL CHECK(code ~ '^[a-z][a-z0-9_.-]{0,63}$'),
 PRIMARY KEY(catalog_id,id),
 UNIQUE(catalog_id,code)
);

CREATE TABLE market_data.vol_surface_definition_versions(
 catalog_id uuid NOT NULL,
 definition_id uuid NOT NULL,
 version integer NOT NULL CHECK(version BETWEEN 1 AND 64),
 generation integer NOT NULL CHECK(generation>0),
 state text NOT NULL CHECK(state IN('draft','published')),
 name text NOT NULL CHECK(length(btrim(name)) BETWEEN 1 AND 80 AND name=btrim(name)),
 reference_catalog_id uuid NOT NULL,
 reference_revision_id uuid NOT NULL,
 product_code ref_data.code NOT NULL,
 model_id text NOT NULL CHECK(model_id='smile_quadratic_log_moneyness_v1'),
 solver_policy text NOT NULL CHECK(solver_policy IN('american_futures_option_crr_v1','european_futures_option_black76_v1')),
 publication_order integer,
 published_at timestamptz,
 publication_xid xid8,
 PRIMARY KEY(catalog_id,definition_id,version),
 UNIQUE(catalog_id,publication_order),
 FOREIGN KEY(catalog_id,definition_id) REFERENCES market_data.vol_surface_definitions(catalog_id,id),
 FOREIGN KEY(reference_catalog_id,reference_revision_id,product_code) REFERENCES ref_data.futures_option_products(catalog_id,revision_id,code),
 FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order),
 CHECK((state='published' AND publication_order IS NOT NULL AND publication_order>0 AND published_at IS NOT NULL AND publication_xid IS NOT NULL)
    OR(state='draft' AND publication_order IS NULL AND published_at IS NULL AND publication_xid IS NULL))
);
CREATE UNIQUE INDEX one_vol_surface_definition_draft
 ON market_data.vol_surface_definition_versions(catalog_id,definition_id) WHERE state='draft';

CREATE TABLE market_data.vol_surface_definition_requests(
 catalog_id uuid NOT NULL REFERENCES market_data.catalogs(id),
 actor_id uuid NOT NULL REFERENCES security.principals(id),
 request_id uuid NOT NULL,
 operation text NOT NULL CHECK(operation IN('save','publish')),
 payload_sha256 text NOT NULL CHECK(payload_sha256 ~ '^[0-9A-F]{64}$'),
 definition_id uuid NOT NULL,
 version integer NOT NULL,
 generation integer NOT NULL CHECK(generation>0),
 state text NOT NULL CHECK(state IN('draft','published')),
 outcome jsonb NOT NULL CHECK(jsonb_typeof(outcome)='object'),
 PRIMARY KEY(catalog_id,actor_id,request_id),
 FOREIGN KEY(catalog_id,definition_id,version) REFERENCES market_data.vol_surface_definition_versions(catalog_id,definition_id,version)
);

-- 2. Dated absolute default volatility shocks owned by exact published surface definition versions (D502/D512).
CREATE TABLE market_data.vol_surface_shock_defaults(
 catalog_id uuid NOT NULL REFERENCES market_data.catalogs(id),
 id uuid NOT NULL,
 definition_id uuid NOT NULL,
 definition_version integer NOT NULL,
 revision integer NOT NULL CHECK(revision>0),
 previous_id uuid,
 basis text NOT NULL CHECK(basis='absolute'),
 amount ref_data.exact_number NOT NULL,
 effective_at ref_data.instant,
 publication_order integer NOT NULL,
 actor_id uuid NOT NULL REFERENCES security.principals(id),
 request_id uuid NOT NULL,
 reason text NOT NULL CHECK(length(btrim(reason)) BETWEEN 1 AND 500),
 PRIMARY KEY(catalog_id,id),
 UNIQUE(catalog_id,definition_id,definition_version,revision),
 UNIQUE(catalog_id,id,definition_id,definition_version),
 UNIQUE(catalog_id,publication_order),
 FOREIGN KEY(catalog_id,definition_id,definition_version) REFERENCES market_data.vol_surface_definition_versions(catalog_id,definition_id,version),
 FOREIGN KEY(catalog_id,previous_id) REFERENCES market_data.vol_surface_shock_defaults(catalog_id,id),
 FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order),
 CHECK((revision=1)=(previous_id IS NULL)),
 -- Increment 1: absolute annualized volatility shock strictly inside (0, 1) with an exact half step.
 CHECK(amount>0 AND amount<1 AND mod(amount*1000000000000000000,2)=0)
);

CREATE TABLE market_data.vol_surface_shock_default_commands(
 catalog_id uuid NOT NULL REFERENCES market_data.catalogs(id),
 actor_id uuid NOT NULL REFERENCES security.principals(id),
 request_id uuid NOT NULL,
 command jsonb NOT NULL,
 default_id uuid NOT NULL,
 outcome jsonb NOT NULL,
 source_inputs jsonb NOT NULL,
 source_as_of ref_data.instant NOT NULL,
 authority_until timestamptz NOT NULL,
 PRIMARY KEY(catalog_id,actor_id,request_id),
 FOREIGN KEY(catalog_id,default_id) REFERENCES market_data.vol_surface_shock_defaults(catalog_id,id)
);

CREATE FUNCTION market_data.guard_vol_surface_definitions() RETURNS trigger
LANGUAGE plpgsql SET search_path=pg_catalog AS $$
DECLARE style text;
BEGIN
 IF TG_OP='DELETE' OR(TG_OP='UPDATE' AND OLD.state='published') THEN
  RAISE EXCEPTION 'Published volatility surface definitions are immutable' USING ERRCODE='55000';
 END IF;
 IF TG_OP='UPDATE' AND(NEW.catalog_id,NEW.definition_id,NEW.version) IS DISTINCT FROM(OLD.catalog_id,OLD.definition_id,OLD.version) THEN
  RAISE EXCEPTION 'Version identity is immutable' USING ERRCODE='55000';
 END IF;
 IF TG_OP='UPDATE' AND NEW.state='draft' AND NEW.generation<>OLD.generation+1 THEN
  RAISE EXCEPTION 'Stale generation' USING ERRCODE='40001';
 END IF;
 SELECT p.exercise_style INTO style FROM ref_data.futures_option_products p
  WHERE(p.catalog_id,p.revision_id,p.code)=(NEW.reference_catalog_id,NEW.reference_revision_id,NEW.product_code);
 IF style IS NULL OR NEW.solver_policy IS DISTINCT FROM(
   CASE style WHEN 'american' THEN 'american_futures_option_crr_v1'
              WHEN 'european' THEN 'european_futures_option_black76_v1' END) THEN
  RAISE EXCEPTION 'vol_surface_definition' USING ERRCODE='23514';
 END IF;
 IF NEW.version>1 AND EXISTS(
   SELECT 1 FROM market_data.vol_surface_definition_versions v
    WHERE(v.catalog_id,v.definition_id)=(NEW.catalog_id,NEW.definition_id)
      AND v.version<NEW.version
      AND(v.reference_catalog_id,v.product_code) IS DISTINCT FROM(NEW.reference_catalog_id,NEW.product_code)) THEN
  RAISE EXCEPTION 'vol_surface_definition' USING ERRCODE='23514';
 END IF;
 RETURN NEW;
END$$;

DO $$DECLARE t text; BEGIN
 FOREACH t IN ARRAY ARRAY[
  'vol_surface_definitions','vol_surface_definition_versions','vol_surface_definition_requests',
  'vol_surface_shock_defaults','vol_surface_shock_default_commands'
 ] LOOP
  EXECUTE format('ALTER TABLE market_data.%I OWNER TO openetrm_security_owner',t);
  EXECUTE format('ALTER TABLE market_data.%I ENABLE ROW LEVEL SECURITY',t);
  EXECUTE format('ALTER TABLE market_data.%I FORCE ROW LEVEL SECURITY',t);
  EXECUTE format('CREATE POLICY internal_content ON market_data.%I TO openetrm_security_owner USING(true) WITH CHECK(true)',t);
  IF t='vol_surface_definition_versions' THEN
   EXECUTE format('CREATE TRIGGER guard_vol_surface_definitions BEFORE INSERT OR UPDATE OR DELETE ON market_data.%I FOR EACH ROW EXECUTE FUNCTION market_data.guard_vol_surface_definitions()',t);
  ELSE
   EXECUTE format('CREATE TRIGGER immutable_record BEFORE UPDATE OR DELETE ON market_data.%I FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt()',t);
  END IF;
 END LOOP;
END$$;

-- 3. Pin published surface definition version and active shock default on post-0465 surface revisions.
-- Pre-0465 rows keep all three columns NULL as immutable legacy history without synthetic backfills.
ALTER TABLE trading.vol_surface_revisions
 ADD COLUMN surface_definition_id uuid,
 ADD COLUMN surface_definition_version integer,
 ADD COLUMN shock_default_id uuid,
 ADD CONSTRAINT vol_surface_revisions_definition_fk
  FOREIGN KEY(catalog_id,surface_definition_id,surface_definition_version)
  REFERENCES market_data.vol_surface_definition_versions(catalog_id,definition_id,version),
 ADD CONSTRAINT vol_surface_revisions_shock_default_fk
  FOREIGN KEY(catalog_id,shock_default_id,surface_definition_id,surface_definition_version)
  REFERENCES market_data.vol_surface_shock_defaults(catalog_id,id,definition_id,definition_version),
 ADD CONSTRAINT vol_surface_revisions_definition_complete_check
  CHECK((surface_definition_id IS NULL AND surface_definition_version IS NULL AND shock_default_id IS NULL)
     OR (surface_definition_id IS NOT NULL AND surface_definition_version IS NOT NULL AND shock_default_id IS NOT NULL));

-- 4. Pure formatting/identity helpers for surface shock defaults.
CREATE FUNCTION market_data.vol_surface_shock_owner(d market_data.vol_surface_shock_defaults) RETURNS jsonb
LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT jsonb_build_object('catalogId',d.catalog_id,'definitionId',d.definition_id,'version',d.definition_version)
$$;
CREATE FUNCTION market_data.vol_surface_shock_policy(d market_data.vol_surface_shock_defaults) RETURNS jsonb
LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT jsonb_build_object('basis',d.basis,'amount',trim_scale(d.amount)::text)
$$;
CREATE FUNCTION market_data.vol_surface_shock_document(d market_data.vol_surface_shock_defaults,known_at timestamptz) RETURNS jsonb
LANGUAGE sql STABLE SET search_path=pg_catalog SET TimeZone='UTC' AS $$
 SELECT jsonb_build_object('id',d.id,'owner',market_data.vol_surface_shock_owner(d),'revision',d.revision,'previousId',d.previous_id,
  'default',market_data.vol_surface_shock_policy(d),'effectiveAt',d.effective_at,'knownAt',known_at,'reason',d.reason)
$$;
CREATE FUNCTION market_data.vol_surface_shock_identity(catalog uuid,owner jsonb) RETURNS market_data.vol_surface_shock_defaults
LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog AS $$
DECLARE d market_data.vol_surface_shock_defaults;
BEGIN
 IF trading.rec_keys(owner,ARRAY['catalogId','definitionId','version']) IS NOT TRUE THEN
  RAISE EXCEPTION 'vol_surface_shock_owner';
 END IF;
 d.catalog_id=(owner->>'catalogId')::uuid;
 d.definition_id=(owner->>'definitionId')::uuid;
 d.definition_version=(owner->>'version')::integer;
 IF d.catalog_id IS DISTINCT FROM catalog OR d.definition_id IS NULL
  OR d.definition_version IS NULL OR d.definition_version NOT BETWEEN 1 AND 64
  OR market_data.vol_surface_shock_owner(d) IS DISTINCT FROM owner
 THEN RAISE EXCEPTION 'vol_surface_shock_owner'; END IF;
 RETURN d;
EXCEPTION WHEN invalid_text_representation OR numeric_value_out_of_range OR check_violation THEN
 RAISE EXCEPTION 'vol_surface_shock_owner';
END$$;
CREATE FUNCTION market_data.vol_surface_shock_stated(d market_data.vol_surface_shock_defaults,policy jsonb) RETURNS market_data.vol_surface_shock_defaults
LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog AS $$
BEGIN
 IF trading.rec_keys(policy,ARRAY['basis','amount']) IS NOT TRUE
  OR jsonb_typeof(policy->'basis') IS DISTINCT FROM 'string'
  OR jsonb_typeof(policy->'amount') IS DISTINCT FROM 'string'
  OR policy->>'amount' !~ '^(0|[1-9][0-9]{0,23})(\.[0-9]{1,18})?$'
 THEN RAISE EXCEPTION 'vol_surface_shock_default_input'; END IF;
 d.basis=policy->>'basis';
 d.amount=(policy->>'amount')::numeric;
 IF (d.basis='absolute' AND d.amount>0 AND d.amount<1 AND mod(d.amount*1000000000000000000,2)=0) IS NOT TRUE
 THEN RAISE EXCEPTION 'vol_surface_shock_default_input'; END IF;
 RETURN d;
EXCEPTION WHEN invalid_text_representation OR numeric_value_out_of_range THEN
 RAISE EXCEPTION 'vol_surface_shock_default_input';
END$$;

-- 5. Authority & visibility (ReadMarketData / WriteMarketDefinitions / SealMarketDefinitions — no ReadTrades).
CREATE FUNCTION security.vol_surface_definition_authority(catalog uuid,required_permission text,writing boolean) RETURNS timestamptz
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE candidate timestamptz;deadline timestamptz;permission text;required text[];
BEGIN
 IF writing IS NULL OR required_permission NOT IN('ReadMarketData','WriteMarketDefinitions','SealMarketDefinitions')
  OR pg_has_role(session_user,'openetrm_risk_worker','MEMBER')
  OR writing AND security.current_write_context() IS NOT TRUE
 THEN RAISE EXCEPTION 'vol_surface_definition_denied' USING ERRCODE='42501'; END IF;
 required=CASE WHEN required_permission='ReadMarketData' THEN ARRAY['ReadMarketData']
               ELSE ARRAY['ReadMarketData',required_permission] END;
 FOREACH permission IN ARRAY required LOOP
  candidate=security.authority_until(permission);
  IF candidate IS NULL OR NOT isfinite(candidate) OR clock_timestamp()>=candidate
   OR security.market_access(catalog,permission) IS NOT TRUE
  THEN RAISE EXCEPTION 'vol_surface_definition_denied' USING ERRCODE='42501'; END IF;
  deadline=least(deadline,candidate);
 END LOOP;
 RETURN deadline;
END$$;

CREATE FUNCTION security.vol_surface_shock_default_authority(catalog uuid,writing boolean) RETURNS timestamptz
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE candidate timestamptz;deadline timestamptz;permission text;
BEGIN
 IF writing IS NULL OR pg_has_role(session_user,'openetrm_risk_worker','MEMBER')
  OR writing AND security.current_write_context() IS NOT TRUE
 THEN RAISE EXCEPTION 'vol_surface_shock_default_denied' USING ERRCODE='42501'; END IF;
 FOREACH permission IN ARRAY CASE WHEN writing THEN ARRAY['ReadMarketData','SealMarketDefinitions'] ELSE ARRAY['ReadMarketData'] END LOOP
  candidate=security.authority_until(permission);
  IF candidate IS NULL OR NOT isfinite(candidate) OR clock_timestamp()>=candidate
   OR security.market_access(catalog,permission) IS NOT TRUE
  THEN RAISE EXCEPTION 'vol_surface_shock_default_denied' USING ERRCODE='42501'; END IF;
  deadline=least(deadline,candidate);
 END LOOP;
 RETURN deadline;
END$$;

CREATE FUNCTION security.vol_surface_definition_visible(catalog uuid,definition uuid,requested_version integer) RETURNS boolean
LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT security.market_access(catalog,'ReadMarketData') AND EXISTS(
  SELECT 1 FROM market_data.vol_surface_definition_versions v
   WHERE(v.catalog_id,v.definition_id,v.version)=(catalog,definition,requested_version)
    AND(v.state='published' OR security.current_write_context()
      AND(security.market_access(catalog,'WriteMarketDefinitions') OR security.market_access(catalog,'SealMarketDefinitions')))
    AND security.reference_access(v.reference_catalog_id,'ReadMarketData')
    AND security.reference_version_visible(v.reference_catalog_id,v.reference_revision_id)
    AND(NOT EXISTS(SELECT 1 FROM security.request_contexts c WHERE c.backend_pid=pg_backend_pid()
          AND c.transaction_id=pg_current_xact_id_if_assigned() AND c.runtime_login=session_user AND c.market_context_id IS NOT NULL)
      OR v.state='draft'
      OR EXISTS(SELECT 1 FROM security.request_contexts c
         JOIN security.operation_read_inputs i ON(i.catalog_id,i.id)=(c.market_catalog_id,c.market_context_id)
         JOIN trading.knowledge_receipts k ON(k.catalog_id,k.publication_order)=(v.catalog_id,v.publication_order)
         WHERE c.backend_pid=pg_backend_pid() AND c.transaction_id=pg_current_xact_id_if_assigned()
           AND c.runtime_login=session_user AND i.catalog_id=catalog
           AND v.publication_order<=i.trading_prefix AND k.known_from<=i.known_at)));
$$;

CREATE FUNCTION market_data.vol_surface_shock_target(catalog uuid,owner jsonb,context uuid,fresh boolean) RETURNS market_data.vol_surface_shock_defaults
LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog AS $$
DECLARE d market_data.vol_surface_shock_defaults;v market_data.vol_surface_definition_versions;i security.operation_read_coordinates;
BEGIN
 d=market_data.vol_surface_shock_identity(catalog,owner);
 IF NOT fresh THEN
  SELECT s.* INTO STRICT i FROM security.operation_read_inputs s WHERE(s.catalog_id,s.id)=(catalog,context);
 END IF;
 SELECT * INTO v FROM market_data.vol_surface_definition_versions n
  WHERE(n.catalog_id,n.definition_id,n.version)=(catalog,d.definition_id,d.definition_version);
 IF v.state IS DISTINCT FROM 'published'
  OR fresh AND v.publication_xid IS DISTINCT FROM pg_current_xact_id()
  OR NOT fresh AND(
   security.vol_surface_definition_visible(catalog,d.definition_id,d.definition_version) IS NOT TRUE
   OR NOT EXISTS(SELECT 1 FROM trading.knowledge_receipts k
     WHERE(k.catalog_id,k.publication_order)=(catalog,v.publication_order)
       AND v.publication_order<=i.trading_prefix AND k.known_from<=i.known_at))
 THEN RAISE EXCEPTION 'vol_surface_shock_default_source' USING ERRCODE='42501'; END IF;
 RETURN d;
EXCEPTION WHEN no_data_found THEN RAISE EXCEPTION 'vol_surface_shock_default_context';
END$$;

CREATE FUNCTION market_data.known_vol_surface_shock_defaults(catalog uuid,context uuid,target market_data.vol_surface_shock_defaults)
RETURNS TABLE(d market_data.vol_surface_shock_defaults,known_from timestamptz)
LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 SELECT v,k.known_from FROM market_data.vol_surface_shock_defaults v
 JOIN trading.knowledge_receipts k ON(k.catalog_id,k.publication_order)=(v.catalog_id,v.publication_order)
 JOIN security.operation_read_inputs i ON(i.catalog_id,i.id)=(catalog,context)
 WHERE(v.catalog_id,v.definition_id,v.definition_version)=(catalog,target.definition_id,target.definition_version)
  AND v.publication_order<=i.trading_prefix AND k.known_from<=i.known_at
$$;

CREATE FUNCTION market_data.append_vol_surface_shock_default(d market_data.vol_surface_shock_defaults,expected integer,actor uuid,request uuid,reason text)
RETURNS jsonb LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE head market_data.vol_surface_shock_defaults;matching market_data.vol_surface_shock_defaults;
BEGIN
 SELECT * INTO head FROM market_data.vol_surface_shock_defaults v
  WHERE(v.catalog_id,v.definition_id,v.definition_version)=(d.catalog_id,d.definition_id,d.definition_version)
  ORDER BY v.revision DESC LIMIT 1;
 SELECT * INTO matching FROM market_data.vol_surface_shock_defaults v
  WHERE(v.catalog_id,v.definition_id,v.definition_version)=(d.catalog_id,d.definition_id,d.definition_version)
   AND v.effective_at IS NOT DISTINCT FROM d.effective_at
  ORDER BY v.revision DESC LIMIT 1;
 IF matching.id IS NOT NULL AND market_data.vol_surface_shock_policy(matching)=market_data.vol_surface_shock_policy(d) THEN
  RETURN jsonb_build_object('id',matching.id,'owner',market_data.vol_surface_shock_owner(matching),'revision',matching.revision,
   'effectiveAt',matching.effective_at,'default',market_data.vol_surface_shock_policy(matching),'changed',false);
 END IF;
 IF coalesce(head.revision,0)<>expected THEN RAISE EXCEPTION 'vol_surface_shock_default_stale'; END IF;
 IF head.id IS NOT NULL AND head.effective_at IS NOT NULL AND(d.effective_at IS NULL OR d.effective_at<head.effective_at)
 THEN RAISE EXCEPTION 'vol_surface_shock_default_time'; END IF;
 d.id=gen_random_uuid();d.revision=coalesce(head.revision,0)+1;d.previous_id=head.id;
 d.actor_id=actor;d.request_id=request;d.reason=btrim(reason);
 SELECT coalesce(max(publication_order),0)+1 INTO d.publication_order FROM trading.publications WHERE catalog_id=d.catalog_id;
 INSERT INTO trading.publications VALUES(d.catalog_id,d.publication_order,pg_current_xact_id());
 INSERT INTO market_data.vol_surface_shock_defaults(
  catalog_id,id,definition_id,definition_version,revision,previous_id,basis,amount,effective_at,publication_order,actor_id,request_id,reason)
 VALUES(d.catalog_id,d.id,d.definition_id,d.definition_version,d.revision,d.previous_id,d.basis,d.amount,d.effective_at,
  d.publication_order,d.actor_id,d.request_id,d.reason);
 RETURN jsonb_build_object('id',d.id,'owner',market_data.vol_surface_shock_owner(d),'revision',d.revision,
  'effectiveAt',d.effective_at,'default',market_data.vol_surface_shock_policy(d),'changed',true);
END$$;

-- 6. Deferred constraint triggers: published definitions require a revision-1 start default; shock-default commits keep authority & chain.
CREATE FUNCTION market_data.require_published_vol_surface_shock_default() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 IF NOT EXISTS(SELECT 1 FROM market_data.vol_surface_shock_defaults d
   WHERE(d.catalog_id,d.definition_id,d.definition_version,d.revision)=(NEW.catalog_id,NEW.definition_id,NEW.version,1)
    AND d.effective_at IS NULL)
 THEN RAISE EXCEPTION 'vol_surface_shock_default_required' USING ERRCODE='23514'; END IF;
 RETURN NULL;
END$$;
CREATE CONSTRAINT TRIGGER published_vol_surface_shock_default AFTER INSERT OR UPDATE OF state ON market_data.vol_surface_definition_versions
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN(NEW.state='published')
 EXECUTE FUNCTION market_data.require_published_vol_surface_shock_default();

CREATE FUNCTION market_data.guard_vol_surface_shock_default_commit() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE d market_data.vol_surface_shock_defaults;
BEGIN
 PERFORM security.vol_surface_shock_default_authority(NEW.catalog_id,true);
 IF clock_timestamp()>=NEW.authority_until THEN RAISE EXCEPTION 'vol_surface_shock_default_denied' USING ERRCODE='42501'; END IF;
 SELECT * INTO STRICT d FROM market_data.vol_surface_shock_defaults v WHERE(v.catalog_id,v.id)=(NEW.catalog_id,NEW.default_id);
 IF d.previous_id IS NOT NULL AND NOT EXISTS(SELECT 1 FROM market_data.vol_surface_shock_defaults p
   WHERE(p.catalog_id,p.id)=(d.catalog_id,d.previous_id)
     AND p.revision=d.revision-1
     AND(p.definition_id,p.definition_version)=(d.definition_id,d.definition_version))
 THEN RAISE EXCEPTION 'vol_surface_shock_default_stale'; END IF;
 RETURN NULL;
END$$;
CREATE CONSTRAINT TRIGGER vol_surface_shock_default_commit AFTER INSERT ON market_data.vol_surface_shock_default_commands
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION market_data.guard_vol_surface_shock_default_commit();

-- 7. Surface definition read, save, and atomic publish operations.
CREATE FUNCTION security.read_vol_surface_definitions(catalog uuid,context uuid DEFAULT NULL) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE deadline timestamptz=security.vol_surface_definition_authority(catalog,'ReadMarketData',false);
 cut security.operation_read_coordinates;allow_drafts boolean;rows jsonb;
BEGIN
 IF context IS NOT NULL THEN
  SELECT s.* INTO cut FROM security.operation_read_inputs s WHERE(s.catalog_id,s.id)=(catalog,context);
  IF NOT FOUND THEN RAISE EXCEPTION 'vol_surface_definition_context'; END IF;
  allow_drafts=false;
 ELSE
  allow_drafts=security.current_write_context()
   AND(security.market_access(catalog,'WriteMarketDefinitions') OR security.market_access(catalog,'SealMarketDefinitions'));
 END IF;
 SELECT coalesce(jsonb_agg(jsonb_build_object(
   'id',v.definition_id,'version',v.version,'generation',v.generation,'state',v.state,
   'code',d.code,'name',v.name,
   'product',jsonb_build_object('referenceCatalogId',v.reference_catalog_id,'referenceRevisionId',v.reference_revision_id,
    'code',v.product_code,'name',p.name,'exerciseStyle',p.exercise_style),
   'model',v.model_id,'solverPolicy',v.solver_policy,
   'publicationOrder',v.publication_order,'publishedAt',v.published_at,'knownFrom',k.known_from)
  ORDER BY d.code,v.version),'[]') INTO rows
  FROM market_data.vol_surface_definition_versions v
  JOIN market_data.vol_surface_definitions d ON(d.catalog_id,d.id)=(v.catalog_id,v.definition_id)
  JOIN ref_data.futures_option_products p ON(p.catalog_id,p.revision_id,p.code)=(v.reference_catalog_id,v.reference_revision_id,v.product_code)
  LEFT JOIN trading.knowledge_receipts k ON(k.catalog_id,k.publication_order)=(v.catalog_id,v.publication_order)
  WHERE v.catalog_id=catalog
   AND security.reference_access(v.reference_catalog_id,'ReadMarketData')
   AND security.reference_version_visible(v.reference_catalog_id,v.reference_revision_id)
   AND(v.state='draft' AND allow_drafts
     OR v.state='published' AND(
       context IS NULL AND security.vol_surface_definition_visible(v.catalog_id,v.definition_id,v.version)
       OR context IS NOT NULL AND v.publication_order<=cut.trading_prefix AND k.known_from<=cut.known_at));
 IF clock_timestamp()>=deadline THEN RAISE EXCEPTION 'vol_surface_definition_denied' USING ERRCODE='42501'; END IF;
 RETURN rows;
END$$;

CREATE FUNCTION security.save_vol_surface_definition(catalog uuid,body jsonb) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE deadline timestamptz=security.vol_surface_definition_authority(catalog,'WriteMarketDefinitions',true);
 actor uuid=security.custom_curve_actor(catalog,'WriteMarketDefinitions');
 v_operation uuid;def jsonb;prod jsonb;v_code text;v_name text;v_model text;v_solver text;
 ref_catalog uuid;ref_revision uuid;v_product_code text;p ref_data.futures_option_products;
 target_id uuid;target_version integer;target_generation integer;expected_state text;
 canonical jsonb;v_digest text;prior market_data.vol_surface_definition_requests;
 existing_def market_data.vol_surface_definitions;old market_data.vol_surface_definition_versions;
 def_id uuid;new_version integer;new_generation integer;v_outcome jsonb;
BEGIN
 IF actor IS NULL OR pg_column_size(body)>16384
  OR trading.rec_keys(body,ARRAY['requestId','definition','id','version','generation','expectedState']) IS NOT TRUE
  OR jsonb_typeof(body->'requestId') IS DISTINCT FROM 'string'
  OR jsonb_typeof(body->'definition') IS DISTINCT FROM 'object'
  OR jsonb_typeof(body->'id') NOT IN('string','null')
  OR jsonb_typeof(body->'version') NOT IN('number','null')
  OR jsonb_typeof(body->'generation') NOT IN('number','null')
  OR jsonb_typeof(body->'expectedState') NOT IN('string','null')
 THEN RAISE EXCEPTION 'vol_surface_definition'; END IF;
 v_operation=(body->>'requestId')::uuid;
 IF v_operation='00000000-0000-0000-0000-000000000000'::uuid THEN RAISE EXCEPTION 'vol_surface_definition'; END IF;
 def=body->'definition';
 IF trading.rec_keys(def,ARRAY['code','name','product','model','solverPolicy']) IS NOT TRUE
  OR jsonb_typeof(def->'code') IS DISTINCT FROM 'string'
  OR jsonb_typeof(def->'name') IS DISTINCT FROM 'string'
  OR jsonb_typeof(def->'product') IS DISTINCT FROM 'object'
  OR jsonb_typeof(def->'model') IS DISTINCT FROM 'string'
  OR jsonb_typeof(def->'solverPolicy') IS DISTINCT FROM 'string'
 THEN RAISE EXCEPTION 'vol_surface_definition'; END IF;
 prod=def->'product';
 IF trading.rec_keys(prod,ARRAY['referenceCatalogId','referenceRevisionId','code']) IS NOT TRUE
  OR jsonb_typeof(prod->'referenceCatalogId') IS DISTINCT FROM 'string'
  OR jsonb_typeof(prod->'referenceRevisionId') IS DISTINCT FROM 'string'
  OR jsonb_typeof(prod->'code') IS DISTINCT FROM 'string'
 THEN RAISE EXCEPTION 'vol_surface_product'; END IF;
 v_code=btrim(def->>'code');v_name=btrim(def->>'name');v_model=def->>'model';v_solver=def->>'solverPolicy';
 ref_catalog=(prod->>'referenceCatalogId')::uuid;ref_revision=(prod->>'referenceRevisionId')::uuid;v_product_code=btrim(prod->>'code');
 IF v_model IS DISTINCT FROM 'smile_quadratic_log_moneyness_v1' THEN RAISE EXCEPTION 'vol_model_unknown'; END IF;
 IF v_code !~ '^[a-z][a-z0-9_.-]{0,63}$' OR length(v_name) NOT BETWEEN 1 AND 80
  OR v_solver NOT IN('american_futures_option_crr_v1','european_futures_option_black76_v1')
 THEN RAISE EXCEPTION 'vol_surface_definition'; END IF;
 IF NOT security.reference_access(ref_catalog,'ReadMarketData')
  OR NOT security.reference_version_visible(ref_catalog,ref_revision)
 THEN RAISE EXCEPTION 'vol_surface_product'; END IF;
 SELECT * INTO p FROM ref_data.futures_option_products x
  WHERE(x.catalog_id,x.revision_id,x.code)=(ref_catalog,ref_revision,v_product_code);
 IF NOT FOUND THEN RAISE EXCEPTION 'vol_surface_product'; END IF;
 IF v_solver IS DISTINCT FROM(CASE p.exercise_style WHEN 'american' THEN 'american_futures_option_crr_v1'
                                                    WHEN 'european' THEN 'european_futures_option_black76_v1' END)
 THEN RAISE EXCEPTION 'vol_surface_definition'; END IF;
 target_id=(body->>'id')::uuid;target_version=(body->>'version')::integer;
 target_generation=(body->>'generation')::integer;expected_state=body->>'expectedState';
 canonical=jsonb_build_object('requestId',v_operation,'definition',jsonb_build_object('code',v_code,'name',v_name,
  'product',jsonb_build_object('referenceCatalogId',ref_catalog,'referenceRevisionId',ref_revision,'code',v_product_code),
  'model',v_model,'solverPolicy',v_solver),'id',target_id,'version',target_version,'generation',target_generation,'expectedState',expected_state);
 v_digest=upper(encode(sha256(convert_to(canonical::text,'UTF8')),'hex'));
 PERFORM pg_advisory_xact_lock(730849102);
 PERFORM pg_advisory_xact_lock(730849154);
 SELECT * INTO prior FROM market_data.vol_surface_definition_requests r
  WHERE(r.catalog_id,r.actor_id,r.request_id)=(catalog,actor,v_operation);
 IF FOUND THEN
  IF prior.operation<>'save' OR prior.payload_sha256<>v_digest THEN RAISE EXCEPTION 'vol_surface_definition_conflict'; END IF;
  PERFORM security.vol_surface_definition_authority(catalog,'WriteMarketDefinitions',true);
  IF clock_timestamp()>=deadline THEN RAISE EXCEPTION 'vol_surface_definition_denied' USING ERRCODE='42501'; END IF;
  RETURN prior.outcome;
 END IF;
 IF target_id IS NULL THEN
  IF target_version IS NOT NULL OR target_generation IS NOT NULL OR expected_state IS NOT NULL
   OR EXISTS(SELECT 1 FROM market_data.vol_surface_definitions d WHERE(d.catalog_id,d.code)=(catalog,v_code))
  THEN RAISE EXCEPTION 'vol_surface_definition_conflict'; END IF;
  IF (SELECT count(*) FROM market_data.vol_surface_definitions d WHERE d.catalog_id=catalog)>=64
  THEN RAISE EXCEPTION 'vol_surface_definition'; END IF;
  def_id=gen_random_uuid();new_version=1;new_generation=1;
  INSERT INTO market_data.vol_surface_definitions(catalog_id,id,code) VALUES(catalog,def_id,v_code);
  INSERT INTO market_data.vol_surface_definition_versions(
   catalog_id,definition_id,version,generation,state,name,reference_catalog_id,reference_revision_id,product_code,model_id,solver_policy)
  VALUES(catalog,def_id,new_version,new_generation,'draft',v_name,ref_catalog,ref_revision,v_product_code,v_model,v_solver);
 ELSE
  IF target_version IS NULL OR target_generation IS NULL OR expected_state NOT IN('draft','published')
  THEN RAISE EXCEPTION 'vol_surface_definition_conflict'; END IF;
  SELECT * INTO existing_def FROM market_data.vol_surface_definitions d WHERE(d.catalog_id,d.id)=(catalog,target_id);
  SELECT * INTO old FROM market_data.vol_surface_definition_versions v
   WHERE(v.catalog_id,v.definition_id,v.version)=(catalog,target_id,target_version) FOR UPDATE;
  IF NOT FOUND OR existing_def.code IS DISTINCT FROM v_code
   OR old.generation IS DISTINCT FROM target_generation OR old.state IS DISTINCT FROM expected_state
  THEN RAISE EXCEPTION 'vol_surface_definition_conflict'; END IF;
  def_id=target_id;
  IF old.state='published' THEN
   IF(old.reference_catalog_id,old.product_code) IS DISTINCT FROM(ref_catalog,v_product_code)
   THEN RAISE EXCEPTION 'vol_surface_definition'; END IF;
   IF EXISTS(SELECT 1 FROM market_data.vol_surface_definition_versions v
     WHERE(v.catalog_id,v.definition_id)=(catalog,def_id) AND v.state='draft')
   THEN RAISE EXCEPTION 'vol_surface_definition_conflict'; END IF;
   SELECT max(v.version)+1 INTO new_version FROM market_data.vol_surface_definition_versions v
    WHERE(v.catalog_id,v.definition_id)=(catalog,def_id);
   IF new_version>64 THEN RAISE EXCEPTION 'vol_surface_definition'; END IF;
   new_generation=1;
   INSERT INTO market_data.vol_surface_definition_versions(
    catalog_id,definition_id,version,generation,state,name,reference_catalog_id,reference_revision_id,product_code,model_id,solver_policy)
   VALUES(catalog,def_id,new_version,new_generation,'draft',v_name,ref_catalog,ref_revision,v_product_code,v_model,v_solver);
  ELSE
   new_version=old.version;new_generation=old.generation+1;
   UPDATE market_data.vol_surface_definition_versions
    SET generation=new_generation,name=v_name,
        reference_catalog_id=ref_catalog,reference_revision_id=ref_revision,
        product_code=v_product_code,model_id=v_model,solver_policy=v_solver
    WHERE(catalog_id,definition_id,version)=(catalog,def_id,new_version);
  END IF;
 END IF;
 v_outcome=jsonb_build_object('requestId',v_operation,'id',def_id,'version',new_version,'generation',new_generation,'state','draft');
 INSERT INTO market_data.vol_surface_definition_requests VALUES(catalog,actor,v_operation,'save',v_digest,def_id,new_version,new_generation,'draft',v_outcome);
 PERFORM security.vol_surface_definition_authority(catalog,'WriteMarketDefinitions',true);
 IF clock_timestamp()>=deadline THEN RAISE EXCEPTION 'vol_surface_definition_denied' USING ERRCODE='42501'; END IF;
 RETURN v_outcome;
EXCEPTION WHEN invalid_text_representation OR numeric_value_out_of_range THEN
 RAISE EXCEPTION 'vol_surface_definition';
END$$;

CREATE FUNCTION security.publish_vol_surface_definition(catalog uuid,body jsonb) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE deadline timestamptz=security.vol_surface_definition_authority(catalog,'SealMarketDefinitions',true);
 actor uuid=security.custom_curve_actor(catalog,'SealMarketDefinitions');
 v_operation uuid;def_id uuid;ver integer;gen integer;
 stated market_data.vol_surface_shock_defaults;canonical jsonb;v_digest text;
 prior market_data.vol_surface_definition_requests;
 row market_data.vol_surface_definition_versions;first market_data.vol_surface_shock_defaults;
 ordinal integer;shock_outcome jsonb;v_outcome jsonb;
BEGIN
 IF actor IS NULL OR pg_column_size(body)>16384
  OR trading.rec_keys(body,ARRAY['requestId','id','version','generation','shockDefault']) IS NOT TRUE
  OR jsonb_typeof(body->'requestId') IS DISTINCT FROM 'string'
  OR jsonb_typeof(body->'id') IS DISTINCT FROM 'string'
  OR jsonb_typeof(body->'version') IS DISTINCT FROM 'number'
  OR jsonb_typeof(body->'generation') IS DISTINCT FROM 'number'
 THEN RAISE EXCEPTION 'vol_surface_definition'; END IF;
 IF body->'shockDefault' IS NULL OR jsonb_typeof(body->'shockDefault')='null' THEN
  RAISE EXCEPTION 'vol_surface_shock_default_required' USING ERRCODE='23514';
 END IF;
 v_operation=(body->>'requestId')::uuid;def_id=(body->>'id')::uuid;
 ver=(body->>'version')::integer;gen=(body->>'generation')::integer;
 IF v_operation='00000000-0000-0000-0000-000000000000'::uuid OR ver NOT BETWEEN 1 AND 64 OR gen<=0
 THEN RAISE EXCEPTION 'vol_surface_definition'; END IF;
 stated.catalog_id=catalog;stated.definition_id=def_id;stated.definition_version=ver;
 stated=market_data.vol_surface_shock_stated(stated,body->'shockDefault');
 canonical=jsonb_build_object('requestId',v_operation,'id',def_id,'version',ver,'generation',gen,
  'shockDefault',market_data.vol_surface_shock_policy(stated));
 v_digest=upper(encode(sha256(convert_to(canonical::text,'UTF8')),'hex'));
 PERFORM pg_advisory_xact_lock(730849102);
 PERFORM pg_advisory_xact_lock(730849154);
 SELECT * INTO prior FROM market_data.vol_surface_definition_requests r
  WHERE(r.catalog_id,r.actor_id,r.request_id)=(catalog,actor,v_operation);
 IF FOUND THEN
  IF prior.operation<>'publish' OR prior.payload_sha256<>v_digest THEN RAISE EXCEPTION 'vol_surface_definition_conflict'; END IF;
  PERFORM security.vol_surface_definition_authority(catalog,'SealMarketDefinitions',true);
  IF clock_timestamp()>=deadline THEN RAISE EXCEPTION 'vol_surface_definition_denied' USING ERRCODE='42501'; END IF;
  RETURN prior.outcome;
 END IF;
 SELECT * INTO row FROM market_data.vol_surface_definition_versions v
  WHERE(v.catalog_id,v.definition_id,v.version)=(catalog,def_id,ver) FOR UPDATE;
 IF NOT FOUND OR row.generation IS DISTINCT FROM gen THEN RAISE EXCEPTION 'vol_surface_definition_conflict'; END IF;
 IF security.vol_surface_definition_visible(catalog,def_id,ver) IS NOT TRUE
 THEN RAISE EXCEPTION 'vol_surface_definition_denied' USING ERRCODE='42501'; END IF;
 IF row.state='published' THEN
  SELECT * INTO first FROM market_data.vol_surface_shock_defaults s
   WHERE(s.catalog_id,s.definition_id,s.definition_version,s.revision)=(catalog,def_id,ver,1);
  IF first.id IS NULL OR first.effective_at IS NOT NULL OR market_data.vol_surface_shock_policy(first)<>market_data.vol_surface_shock_policy(stated)
  THEN RAISE EXCEPTION 'vol_surface_shock_default_publication'; END IF;
  ordinal=row.publication_order;
  shock_outcome=jsonb_build_object('id',first.id,'owner',market_data.vol_surface_shock_owner(first),'revision',1,
   'effectiveAt',NULL,'default',market_data.vol_surface_shock_policy(first),'changed',false);
 ELSE
  SELECT coalesce(max(publication_order),0)+1 INTO ordinal FROM trading.publications WHERE catalog_id=catalog;
  INSERT INTO trading.publications VALUES(catalog,ordinal,pg_current_xact_id());
  UPDATE market_data.vol_surface_definition_versions
   SET state='published',publication_order=ordinal,published_at=clock_timestamp(),publication_xid=pg_current_xact_id()
   WHERE(catalog_id,definition_id,version)=(catalog,def_id,ver);
  shock_outcome=market_data.append_vol_surface_shock_default(stated,0,actor,v_operation,'Published with the volatility surface definition.');
 END IF;
 v_outcome=jsonb_build_object('requestId',v_operation,'id',def_id,'version',ver,'generation',row.generation,'state','published',
  'publicationOrder',ordinal,'shockDefault',shock_outcome);
 INSERT INTO market_data.vol_surface_definition_requests VALUES(catalog,actor,v_operation,'publish',v_digest,def_id,ver,row.generation,'published',v_outcome);
 PERFORM security.vol_surface_definition_authority(catalog,'SealMarketDefinitions',true);
 IF clock_timestamp()>=deadline THEN RAISE EXCEPTION 'vol_surface_definition_denied' USING ERRCODE='42501'; END IF;
 RETURN v_outcome;
EXCEPTION WHEN invalid_text_representation OR numeric_value_out_of_range THEN
 RAISE EXCEPTION 'vol_surface_definition';
END$$;

-- 8. Dated shock default read, history, record, status, and commit-admission checks (mirroring 0453).
CREATE FUNCTION security.require_vol_surface_shock_default_commit(catalog uuid,context uuid,as_of timestamptz,owner jsonb,writing boolean,until_at timestamptz)
RETURNS void LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE known_at timestamptz;
BEGIN
 IF until_at IS NULL OR clock_timestamp()>=until_at THEN RAISE EXCEPTION 'vol_surface_shock_default_denied' USING ERRCODE='42501'; END IF;
 PERFORM security.vol_surface_shock_default_authority(catalog,writing);
 SELECT i.known_at INTO STRICT known_at FROM security.operation_read_inputs i WHERE(i.catalog_id,i.id)=(catalog,context);
 IF as_of IS NULL OR NOT isfinite(as_of) OR as_of>known_at THEN RAISE EXCEPTION 'vol_surface_shock_default_context'; END IF;
 PERFORM market_data.vol_surface_shock_target(catalog,owner,context,false);
 IF clock_timestamp()>=until_at THEN RAISE EXCEPTION 'vol_surface_shock_default_denied' USING ERRCODE='42501'; END IF;
EXCEPTION WHEN no_data_found THEN RAISE EXCEPTION 'vol_surface_shock_default_context';
END$$;

CREATE FUNCTION security.read_vol_surface_shock_defaults(catalog uuid,context uuid,as_of timestamptz,owners jsonb) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE deadline timestamptz=security.vol_surface_shock_default_authority(catalog,false);
 owner jsonb;target market_data.vol_surface_shock_defaults;result jsonb='[]';selected jsonb;head integer;known_at timestamptz;
BEGIN
 IF jsonb_typeof(owners) IS DISTINCT FROM 'array' OR jsonb_array_length(owners) NOT BETWEEN 1 AND 4096
 THEN RAISE EXCEPTION 'vol_surface_shock_default_input'; END IF;
 SELECT i.known_at INTO known_at FROM security.operation_read_inputs i WHERE(i.catalog_id,i.id)=(catalog,context);
 IF known_at IS NULL OR as_of IS NULL OR NOT isfinite(as_of) OR as_of>known_at THEN RAISE EXCEPTION 'vol_surface_shock_default_context'; END IF;
 FOR owner IN SELECT value FROM jsonb_array_elements(owners) LOOP
  target=market_data.vol_surface_shock_target(catalog,owner,context,false);
  SELECT (array_agg(market_data.vol_surface_shock_document(k.d,k.known_from) ORDER BY (k.d).revision DESC)
    FILTER(WHERE (k.d).effective_at IS NULL OR (k.d).effective_at<=as_of))[1],coalesce(max((k.d).revision),0)
   INTO selected,head FROM market_data.known_vol_surface_shock_defaults(catalog,context,target) k;
  result=result||jsonb_build_array(jsonb_build_object('stated',owner,'owner',market_data.vol_surface_shock_owner(target),
   'status',CASE WHEN selected IS NULL THEN 'missing' ELSE 'configured' END,'selected',selected,'headRevision',head));
 END LOOP;
 IF clock_timestamp()>=deadline THEN RAISE EXCEPTION 'vol_surface_shock_default_denied' USING ERRCODE='42501'; END IF;
 RETURN result;
END$$;

CREATE FUNCTION security.vol_surface_shock_default_history(catalog uuid,context uuid,as_of timestamptz,owner jsonb,page_offset integer,page_limit integer) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE deadline timestamptz=security.vol_surface_shock_default_authority(catalog,false);
 target market_data.vol_surface_shock_defaults;result jsonb;
BEGIN
 IF page_offset IS NULL OR page_offset<0 OR page_limit IS NULL OR page_limit NOT BETWEEN 1 AND 100
 THEN RAISE EXCEPTION 'vol_surface_shock_default_input'; END IF;
 PERFORM security.require_vol_surface_shock_default_commit(catalog,context,as_of,owner,false,deadline);
 target=market_data.vol_surface_shock_target(catalog,owner,context,false);
 WITH page AS(
  SELECT market_data.vol_surface_shock_document(k.d,k.known_from) document,(k.d).revision revision
  FROM market_data.known_vol_surface_shock_defaults(catalog,context,target) k
  ORDER BY (k.d).revision DESC OFFSET page_offset LIMIT page_limit+1
 ), numbered AS(SELECT *,row_number() OVER(ORDER BY revision DESC) n FROM page)
 SELECT jsonb_build_object('owner',market_data.vol_surface_shock_owner(target),
  'revisions',coalesce(jsonb_agg(document ORDER BY n) FILTER(WHERE n<=page_limit),'[]'),'hasMore',count(*)>page_limit)
 INTO result FROM numbered;
 IF clock_timestamp()>=deadline THEN RAISE EXCEPTION 'vol_surface_shock_default_denied' USING ERRCODE='42501'; END IF;
 RETURN result;
END$$;

CREATE FUNCTION security.record_vol_surface_shock_default(catalog uuid,context uuid,as_of timestamptz,body jsonb) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE deadline timestamptz=security.vol_surface_shock_default_authority(catalog,true);
 actor uuid=security.custom_curve_actor(catalog,'SealMarketDefinitions');
 d market_data.vol_surface_shock_defaults;prior market_data.vol_surface_shock_default_commands;
 cut security.operation_read_coordinates;operation uuid;outcome jsonb;
BEGIN
 IF trading.rec_keys(body,ARRAY['requestId','owner','expectedRevision','default','effectiveAt','reason']) IS NOT TRUE
  OR jsonb_typeof(body->'requestId') IS DISTINCT FROM 'string' OR jsonb_typeof(body->'effectiveAt') NOT IN('string','null')
  OR jsonb_typeof(body->'reason') IS DISTINCT FROM 'string' OR length(btrim(body->>'reason')) NOT BETWEEN 1 AND 500
  OR jsonb_typeof(body->'expectedRevision') IS DISTINCT FROM 'number' OR body->>'expectedRevision' !~ '^(0|[1-9][0-9]{0,8})$'
  OR pg_column_size(body)>16384 OR actor IS NULL
 THEN RAISE EXCEPTION 'vol_surface_shock_default_input'; END IF;
 operation=(body->>'requestId')::uuid;
 IF operation='00000000-0000-0000-0000-000000000000'::uuid THEN RAISE EXCEPTION 'vol_surface_shock_default_input'; END IF;
 PERFORM pg_advisory_xact_lock(730849102);
 PERFORM security.require_vol_surface_shock_default_commit(catalog,context,as_of,body->'owner',true,deadline);
 SELECT * INTO STRICT cut FROM security.operation_read_inputs i WHERE(i.catalog_id,i.id)=(catalog,context);
 d=market_data.vol_surface_shock_stated(market_data.vol_surface_shock_target(catalog,body->'owner',context,false),body->'default');
 d.effective_at=(body->>'effectiveAt')::timestamptz;
 IF d.effective_at IS NOT NULL AND(NOT isfinite(d.effective_at) OR d.effective_at<TIMESTAMPTZ '1901-01-01Z' OR d.effective_at>=TIMESTAMPTZ '2200-01-01Z')
 THEN RAISE EXCEPTION 'vol_surface_shock_default_input'; END IF;
 body=body||jsonb_build_object('owner',market_data.vol_surface_shock_owner(d),'default',market_data.vol_surface_shock_policy(d),
  'effectiveAt',d.effective_at,'reason',btrim(body->>'reason'));
 SELECT * INTO prior FROM market_data.vol_surface_shock_default_commands r WHERE(r.catalog_id,r.actor_id,r.request_id)=(catalog,actor,operation);
 IF FOUND THEN
  IF prior.command<>body THEN RAISE EXCEPTION 'vol_surface_shock_default_request_conflict'; END IF;
  RETURN prior.outcome;
 END IF;
 outcome=market_data.append_vol_surface_shock_default(d,(body->>'expectedRevision')::integer,actor,operation,body->>'reason')||jsonb_build_object('requestId',operation);
 INSERT INTO market_data.vol_surface_shock_default_commands VALUES(catalog,actor,operation,body,(outcome->>'id')::uuid,outcome,
  jsonb_build_object('businessOn',cut.effective_on,'knownAt',cut.known_at,'systemId',cut.system_id,'timeline',cut.timeline),as_of,deadline);
 PERFORM security.require_vol_surface_shock_default_commit(catalog,context,as_of,body->'owner',true,deadline);
 RETURN outcome;
EXCEPTION WHEN invalid_text_representation OR numeric_value_out_of_range OR invalid_datetime_format OR datetime_field_overflow THEN
 RAISE EXCEPTION 'vol_surface_shock_default_input';
END$$;

CREATE FUNCTION security.vol_surface_shock_default_status(catalog uuid,operation uuid) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE deadline timestamptz=security.vol_surface_shock_default_authority(catalog,true);
 actor uuid=security.custom_curve_actor(catalog,'SealMarketDefinitions');
 command market_data.vol_surface_shock_default_commands;
BEGIN
 SELECT * INTO command FROM market_data.vol_surface_shock_default_commands r WHERE(r.catalog_id,r.actor_id,r.request_id)=(catalog,actor,operation);
 IF NOT FOUND THEN RETURN jsonb_build_object('state','not_recorded','outcome',NULL); END IF;
 IF clock_timestamp()>=deadline THEN RAISE EXCEPTION 'vol_surface_shock_default_denied' USING ERRCODE='42501'; END IF;
 RETURN jsonb_build_object('state','recorded','outcome',command.outcome,'command',command.command,'sourceInputs',command.source_inputs,'asOf',command.source_as_of);
END$$;

-- 9. Attempt-fenced worker reader for vol_surface_fit_v1 jobs (only granted to openetrm_risk_worker).
CREATE FUNCTION risk.read_vol_surface_fit_definition(job_id uuid,token uuid) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE job risk.jobs;def_id uuid;def_version integer;shock_id uuid;
 v market_data.vol_surface_definition_versions;def_row market_data.vol_surface_definitions;
 d market_data.vol_surface_shock_defaults;k_def timestamptz;k_shock timestamptz;
BEGIN
 job=risk.owned_attempt(job_id,token,false,false);
 IF job.request->>'convention' IS DISTINCT FROM 'vol_surface_fit_v1' THEN RAISE EXCEPTION 'risk_job_input'; END IF;
 IF NOT security.principal_has_permission(job.actor_id,job.tenant_id,job.workspace_id,'PublishMarketData',clock_timestamp())
  OR NOT security.principal_has_permission(job.actor_id,job.tenant_id,job.workspace_id,'ReadMarketData',clock_timestamp())
  OR NOT security.principal_has_permission(job.actor_id,job.tenant_id,job.workspace_id,'ReadTrades',clock_timestamp())
 THEN RAISE EXCEPTION 'risk_job_authority_changed' USING ERRCODE='42501'; END IF;
 def_id=(job.request#>>'{surfaceDefinition,id}')::uuid;
 def_version=(job.request#>>'{surfaceDefinition,version}')::integer;
 shock_id=(job.request#>>'{shockDefault,id}')::uuid;
 SELECT * INTO v FROM market_data.vol_surface_definition_versions x
  WHERE(x.catalog_id,x.definition_id,x.version)=(job.catalog_id,def_id,def_version) AND x.state='published';
 IF NOT FOUND THEN RAISE EXCEPTION 'vol_surface_definition_denied' USING ERRCODE='42501'; END IF;
 SELECT * INTO def_row FROM market_data.vol_surface_definitions x WHERE(x.catalog_id,x.id)=(job.catalog_id,def_id);
 SELECT * INTO d FROM market_data.vol_surface_shock_defaults x
  WHERE(x.catalog_id,x.id,x.definition_id,x.definition_version)=(job.catalog_id,shock_id,def_id,def_version);
 IF NOT FOUND THEN RAISE EXCEPTION 'vol_surface_shock_default_source' USING ERRCODE='42501'; END IF;
 SELECT k.known_from INTO k_def FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(job.catalog_id,v.publication_order);
 SELECT k.known_from INTO k_shock FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(job.catalog_id,d.publication_order);
 IF k_def IS NULL OR k_def>job.input_known_at OR k_shock IS NULL OR k_shock>job.input_known_at
  OR d.effective_at IS NOT NULL AND d.effective_at>job.valuation_at
 THEN RAISE EXCEPTION 'vol_surface_shock_default_context'; END IF;
 IF EXISTS(SELECT 1 FROM market_data.vol_surface_shock_defaults newer
   JOIN trading.knowledge_receipts kn ON(kn.catalog_id,kn.publication_order)=(newer.catalog_id,newer.publication_order)
   WHERE(newer.catalog_id,newer.definition_id,newer.definition_version)=(job.catalog_id,def_id,def_version)
    AND kn.known_from<=job.input_known_at AND(newer.effective_at IS NULL OR newer.effective_at<=job.valuation_at)
    AND newer.revision>d.revision)
 THEN RAISE EXCEPTION 'vol_surface_shock_default_stale'; END IF;
 IF(v.reference_catalog_id,v.reference_revision_id,v.product_code)
   IS DISTINCT FROM((job.request#>>'{product,referenceCatalogId}')::uuid,(job.request#>>'{product,referenceRevisionId}')::uuid,job.request#>>'{product,code}')
  OR v.model_id IS DISTINCT FROM(job.request->>'model')
  OR v.solver_policy IS DISTINCT FROM(job.request->>'solverPolicy')
  OR d.revision IS DISTINCT FROM(job.request#>>'{shockDefault,revision}')::integer
  OR d.basis IS DISTINCT FROM(job.request#>>'{shockDefault,basis}')
  OR trim_scale(d.amount)::text IS DISTINCT FROM(job.request#>>'{shockDefault,amount}')
  OR job.request->'sensitivities'->>'volatilityBump' IS DISTINCT FROM trim_scale(d.amount)::text
 THEN RAISE EXCEPTION 'risk_job_input'; END IF;
 RETURN jsonb_build_object(
  'definition',jsonb_build_object('id',v.definition_id,'version',v.version,'code',def_row.code,'name',v.name,
   'model',v.model_id,'solverPolicy',v.solver_policy,
   'product',jsonb_build_object('referenceCatalogId',v.reference_catalog_id,'referenceRevisionId',v.reference_revision_id,'code',v.product_code)),
  'shockDefault',jsonb_build_object('revisionId',d.id,'revision',d.revision,'basis',d.basis,'amount',trim_scale(d.amount)::text,'effectiveAt',d.effective_at));
EXCEPTION WHEN invalid_text_representation OR numeric_value_out_of_range THEN
 RAISE EXCEPTION 'risk_job_input';
END$$;

-- 10. Updated fit admission, worker finish, revision recording, surface read, library, and job lookup.
DROP FUNCTION trading.record_vol_surface_revision(uuid,uuid,uuid,jsonb,date,text,text,uuid,uuid,timestamptz,uuid[],jsonb,text);
CREATE FUNCTION trading.record_vol_surface_revision(
 catalog uuid,actor uuid,request uuid,product jsonb,business_date date,model text,policy text,frame uuid,close uuid,
 valuation_at timestamptz,inputs uuid[],surface jsonb,digest text,
 surface_definition uuid,surface_version integer,shock_default uuid
) RETURNS jsonb LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE p ref_data.futures_option_products;pinned uuid[];prior trading.vol_surface_revisions;command trading.vol_surface_commands;
 publication integer;revision uuid=gen_random_uuid();outcome jsonb;definition uuid;
 sdef market_data.vol_surface_definition_versions;sdefault market_data.vol_surface_shock_defaults;
BEGIN
 IF NOT security.current_write_context() THEN RAISE EXCEPTION 'historical_read_only' USING ERRCODE='P0001'; END IF;
 p=trading.vol_surface_key(product,business_date,model);
 SELECT array_agg(o ORDER BY o) INTO pinned FROM unnest(inputs) o;
 SELECT o.definition_revision_id INTO definition FROM market_data.observations o WHERE(o.catalog_id,o.id)=(catalog,pinned[1]);
 IF request IS NULL OR request='00000000-0000-0000-0000-000000000000'::uuid OR frame IS NULL
  OR record_vol_surface_revision.valuation_at IS NULL OR NOT isfinite(record_vol_surface_revision.valuation_at)
  OR surface_definition IS NULL OR surface_version IS NULL OR shock_default IS NULL
  OR close IS NOT NULL AND(NOT EXISTS(SELECT 1 FROM market_data.market_closes s WHERE(s.catalog_id,s.id)=(catalog,close) AND s.at=record_vol_surface_revision.valuation_at)
   OR EXISTS(SELECT 1 FROM unnest(inputs) o WHERE NOT EXISTS(SELECT 1 FROM market_data.market_close_pins x WHERE(x.catalog_id,x.close_id,x.observation_id)=(catalog,close,o))))
  OR NOT EXISTS(SELECT 1 FROM market_data.catalogs c WHERE c.id=catalog) OR NOT EXISTS(SELECT 1 FROM security.principals x WHERE x.id=actor)
  OR policy IS DISTINCT FROM(CASE p.exercise_style WHEN 'american' THEN 'american_futures_option_crr_v1' WHEN 'european' THEN 'european_futures_option_black76_v1' END)
  OR inputs IS NULL OR cardinality(inputs) NOT BETWEEN 1 AND 100000 OR array_position(inputs,NULL) IS NOT NULL
  OR(SELECT count(DISTINCT o) FROM unnest(inputs) o)<>cardinality(inputs)
  OR(SELECT count(*) FROM market_data.observations o WHERE o.catalog_id=catalog AND o.id=ANY(inputs) AND(o.definition_revision_id,o.reference_catalog_id,o.reference_revision_id)=(definition,p.catalog_id,p.revision_id))<>cardinality(inputs)
  OR jsonb_typeof(surface) IS DISTINCT FROM 'object' OR pg_column_size(surface)>8000000 OR jsonb_typeof(surface->'sensitivities') IS DISTINCT FROM 'object' OR digest IS NULL OR digest !~ '^[0-9a-f]{64}$'
 THEN RAISE EXCEPTION 'vol_surface_input' USING ERRCODE='P0001'; END IF;
 SELECT * INTO sdef FROM market_data.vol_surface_definition_versions v
  WHERE(v.catalog_id,v.definition_id,v.version)=(catalog,surface_definition,surface_version) AND v.state='published';
 SELECT * INTO sdefault FROM market_data.vol_surface_shock_defaults s
  WHERE(s.catalog_id,s.id,s.definition_id,s.definition_version)=(catalog,shock_default,surface_definition,surface_version);
 IF sdef.definition_id IS NULL OR sdefault.id IS NULL
  OR(sdef.reference_catalog_id,sdef.reference_revision_id,sdef.product_code)<>(p.catalog_id,p.revision_id,p.code)
  OR sdef.model_id<>model OR sdef.solver_policy<>policy
  OR sdefault.effective_at IS NOT NULL AND sdefault.effective_at>record_vol_surface_revision.valuation_at
  OR surface->'sensitivities'->>'volatilityBump' IS DISTINCT FROM trim_scale(sdefault.amount)::text
  OR(surface ? 'surfaceDefinition' AND surface->'surfaceDefinition'<>'null'::jsonb
   AND(surface#>>'{surfaceDefinition,id}' IS DISTINCT FROM sdef.definition_id::text OR surface#>>'{surfaceDefinition,version}' IS DISTINCT FROM sdef.version::text))
  OR(surface ? 'shockDefault' AND surface->'shockDefault'<>'null'::jsonb
   AND(surface#>>'{shockDefault,revisionId}' IS DISTINCT FROM sdefault.id::text OR surface#>>'{shockDefault,amount}' IS DISTINCT FROM trim_scale(sdefault.amount)::text))
 THEN RAISE EXCEPTION 'vol_surface_input' USING ERRCODE='P0001'; END IF;
 PERFORM pg_advisory_xact_lock(730849102);
 SELECT * INTO command FROM trading.vol_surface_commands c WHERE(c.catalog_id,c.request_id)=(catalog,request);
 IF FOUND THEN
  SELECT * INTO prior FROM trading.vol_surface_revisions r WHERE(r.catalog_id,r.id)=(catalog,command.revision_id);
  IF(command.actor_id,command.frame_id)<>(actor,frame) OR prior.close_id IS DISTINCT FROM close
   OR(prior.reference_catalog_id,prior.reference_revision_id,prior.product_code,prior.effective_on,prior.model_id,prior.solver_policy,prior.valuation_at,prior.content_sha256)
    <>(p.catalog_id,p.revision_id,p.code,business_date,model,policy,record_vol_surface_revision.valuation_at,digest)
   OR(prior.surface_definition_id,prior.surface_definition_version,prior.shock_default_id)
    IS DISTINCT FROM(surface_definition,surface_version,shock_default)
   OR prior.content<>surface
   OR(SELECT array_agg(i.observation_id ORDER BY i.observation_id) FROM trading.vol_surface_inputs i WHERE(i.catalog_id,i.revision_id)=(catalog,prior.id))<>pinned
  THEN RAISE EXCEPTION 'vol_surface_input' USING ERRCODE='P0001'; END IF;
  RETURN command.outcome;
 END IF;
 SELECT * INTO prior FROM trading.vol_surface_revisions r
  WHERE(r.catalog_id,r.reference_catalog_id,r.reference_revision_id,r.product_code,r.effective_on,r.model_id)=(catalog,p.catalog_id,p.revision_id,p.code,business_date,model)
   AND r.close_id IS NOT DISTINCT FROM close AND r.valuation_at=record_vol_surface_revision.valuation_at AND r.definition_revision_id=definition
   AND r.surface_definition_id=surface_definition AND r.surface_definition_version=surface_version AND r.shock_default_id=shock_default
   AND r.content->'sensitivities'=surface->'sensitivities' AND r.content->'plotInputs' IS NOT DISTINCT FROM surface->'plotInputs'
  ORDER BY r.publication_order DESC LIMIT 1;
 IF FOUND
  AND(SELECT array_agg(i.observation_id ORDER BY i.observation_id) FROM trading.vol_surface_inputs i WHERE(i.catalog_id,i.revision_id)=(catalog,prior.id))=pinned THEN
  IF prior.content_sha256<>digest OR prior.content<>surface THEN RAISE EXCEPTION 'vol_surface_nondeterministic' USING ERRCODE='P0001'; END IF;
  outcome=jsonb_build_object('revision',prior.id,'publicationOrder',prior.publication_order,'created',false,
   'knownFrom',(SELECT k.known_from FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(catalog,prior.publication_order)));
  revision=prior.id;
 ELSE
  SELECT coalesce(max(x.publication_order),0)+1 INTO publication FROM trading.publications x WHERE x.catalog_id=catalog;
  INSERT INTO trading.publications VALUES(catalog,publication,pg_current_xact_id());
  INSERT INTO trading.vol_surface_revisions(
   catalog_id,id,reference_catalog_id,reference_revision_id,product_code,effective_on,model_id,solver_policy,frame_id,
   valuation_at,publication_order,actor_id,request_id,content,content_sha256,close_id,definition_revision_id,
   surface_definition_id,surface_definition_version,shock_default_id)
  VALUES(catalog,revision,p.catalog_id,p.revision_id,p.code,business_date,model,policy,frame,
   record_vol_surface_revision.valuation_at,publication,actor,request,surface,digest,close,definition,
   surface_definition,surface_version,shock_default);
  INSERT INTO trading.vol_surface_inputs SELECT catalog,revision,o FROM unnest(pinned) o;
  outcome=jsonb_build_object('revision',revision,'publicationOrder',publication,'created',true,'knownFrom',NULL);
 END IF;
 INSERT INTO trading.vol_surface_commands VALUES(catalog,request,actor,frame,revision,outcome);
 RETURN outcome;
END$$;

CREATE FUNCTION risk.vol_surface_fit_replay(catalog uuid,operation uuid)
RETURNS jsonb LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE c security.request_contexts;job risk.jobs;
BEGIN
 PERFORM 1 FROM security.epoch FOR SHARE;
 SELECT * INTO c FROM security.request_contexts WHERE backend_pid=pg_backend_pid() AND transaction_id=pg_current_xact_id_if_assigned()
  AND runtime_login=session_user AND expires_at>clock_timestamp();
 IF c.id IS NULL OR NOT security.has_permission('PublishMarketData') OR NOT security.trading_access(catalog,'ReadTrades')
  OR NOT security.market_access(catalog,'ReadMarketData') OR EXISTS(SELECT 1 FROM security.principals x WHERE x.id=c.actor_id AND x.kind='agent')
 THEN RAISE EXCEPTION 'risk_job_denied' USING ERRCODE='42501'; END IF;
 IF operation IS NULL OR operation='00000000-0000-0000-0000-000000000000'::uuid THEN RAISE EXCEPTION 'risk_job_input'; END IF;
 SELECT j.* INTO job FROM risk.jobs j
  WHERE(j.tenant_id,j.workspace_id,j.actor_id,j.request_id)=(c.tenant_id,c.workspace_id,c.actor_id,operation);
 IF NOT FOUND THEN
  SELECT j.* INTO job FROM risk.vol_surface_fit_requests q JOIN risk.jobs j ON j.id=q.job_id
   WHERE(q.tenant_id,q.workspace_id,q.actor_id,q.request_id)=(c.tenant_id,c.workspace_id,c.actor_id,operation);
 END IF;
 IF job.id IS NULL THEN RETURN NULL; END IF;
 IF job.catalog_id IS DISTINCT FROM catalog OR job.request->>'convention' IS DISTINCT FROM 'vol_surface_fit_v1' THEN
  RAISE EXCEPTION 'risk_job_conflict';
 END IF;
 RETURN jsonb_build_object('summary',risk.summary(job),'request',job.request);
END$$;

CREATE OR REPLACE FUNCTION risk.submit_vol_surface_fit(catalog uuid,operation uuid,context uuid,revision uuid,valuation_at timestamptz,request jsonb,frame jsonb)
RETURNS jsonb LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $function$
DECLARE c security.request_contexts;job risk.jobs;p ref_data.futures_option_products;business_date date;pin uuid;entry record;
 new_id uuid=gen_random_uuid();
 def_id uuid;def_version integer;sdef market_data.vol_surface_definition_versions;
 shock_owner market_data.vol_surface_shock_defaults;active_shock market_data.vol_surface_shock_defaults;
 shock_id uuid;shock_rev integer;shock_basis text;shock_amount text;
BEGIN
 PERFORM security.require_frame_inputs(catalog,revision,frame);
 PERFORM 1 FROM security.epoch FOR SHARE;
 SELECT * INTO c FROM security.request_contexts WHERE backend_pid=pg_backend_pid() AND transaction_id=pg_current_xact_id_if_assigned()
  AND runtime_login=session_user AND expires_at>clock_timestamp();
 IF c.id IS NULL OR NOT security.has_permission('PublishMarketData') OR NOT security.trading_access(catalog,'ReadTrades')
  OR NOT security.market_access(catalog,'ReadMarketData') OR EXISTS(SELECT 1 FROM security.principals x WHERE x.id=c.actor_id AND x.kind='agent')
  OR(c.market_catalog_id,c.market_context_id,c.trading_as_of) IS DISTINCT FROM(catalog,context,valuation_at)
 THEN RAISE EXCEPTION 'risk_job_denied' USING ERRCODE='42501'; END IF;
 IF NOT EXISTS(SELECT 1 FROM security.operation_knowledge t JOIN market_data.knowledge_clocks k ON k.catalog_id=t.catalog_id
  WHERE(t.catalog_id,t.id)=(catalog,context) AND t.known_at=k.certified_through AND t.certified_through=k.certified_through FOR SHARE OF k)
 THEN RAISE EXCEPTION 'historical_read_only' USING ERRCODE='P0001'; END IF;
 IF operation IS NULL OR operation='00000000-0000-0000-0000-000000000000'::uuid OR context IS NULL OR revision IS NULL OR valuation_at IS NULL
  OR jsonb_typeof(request) IS DISTINCT FROM 'object' OR jsonb_typeof(frame) IS DISTINCT FROM 'object' OR pg_column_size(frame)>8000000
  OR(SELECT array_agg(key ORDER BY key) FROM jsonb_object_keys(request) key)
   IS DISTINCT FROM ARRAY['businessDate','convention','engineVersion','futuresConvention','model','product','sensitivities','shockDefault','solverPolicy','surfaceDefinition']
  OR jsonb_typeof(request->'sensitivities') IS DISTINCT FROM 'object'
  OR trading.rec_keys(request->'surfaceDefinition',ARRAY['id','version']) IS NOT TRUE
  OR jsonb_typeof(request->'surfaceDefinition'->'id') IS DISTINCT FROM 'string'
  OR jsonb_typeof(request->'surfaceDefinition'->'version') IS DISTINCT FROM 'number'
  OR trading.rec_keys(request->'shockDefault',ARRAY['amount','basis','id','revision']) IS NOT TRUE
  OR jsonb_typeof(request->'shockDefault'->'id') IS DISTINCT FROM 'string'
  OR jsonb_typeof(request->'shockDefault'->'revision') IS DISTINCT FROM 'number'
  OR jsonb_typeof(request->'shockDefault'->'basis') IS DISTINCT FROM 'string'
  OR jsonb_typeof(request->'shockDefault'->'amount') IS DISTINCT FROM 'string'
  OR request->>'convention' IS DISTINCT FROM 'vol_surface_fit_v1' OR request->>'solverPolicy' IS NULL OR request->>'solverPolicy' NOT IN('american_futures_option_crr_v1','european_futures_option_black76_v1')
  OR jsonb_typeof(request->'engineVersion') IS DISTINCT FROM 'string' OR length(request->>'engineVersion') NOT BETWEEN 1 AND 256
  OR jsonb_typeof(request->'futuresConvention') IS DISTINCT FROM 'string' OR length(request->>'futuresConvention') NOT BETWEEN 1 AND 128
  OR jsonb_typeof(request->'businessDate') IS DISTINCT FROM 'string' OR request->>'businessDate' !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$'
  OR jsonb_typeof(request->'model') IS DISTINCT FROM 'string'
  OR(frame->>'contextId')::uuid IS DISTINCT FROM context OR(frame->>'id')::uuid IS NULL OR(frame->>'at')::timestamptz IS DISTINCT FROM valuation_at
  OR jsonb_typeof(frame->'observationIds') IS DISTINCT FROM 'array' OR jsonb_array_length(frame->'observationIds') NOT BETWEEN 1 AND 100000
  OR jsonb_typeof(frame->'curveContracts') IS DISTINCT FROM 'object' OR jsonb_typeof(frame->'frozenObservationIds') IS DISTINCT FROM 'array'
  OR frame ? 'swapMarketSelections' AND frame->'swapMarketSelections'<>'null'::jsonb OR frame ? 'supplementalMarkets' OR frame ? 'run'
 THEN RAISE EXCEPTION 'risk_job_input'; END IF;
 IF EXISTS(SELECT 1 FROM jsonb_array_elements_text(frame->'frozenObservationIds') frozen(value) WHERE NOT(frame->'observationIds' @> jsonb_build_array(frozen.value)))
  OR(SELECT count(*)<>count(DISTINCT value) FROM jsonb_array_elements_text(frame->'frozenObservationIds'))
 THEN RAISE EXCEPTION 'risk_job_input'; END IF;
 BEGIN
  def_id=(request#>>'{surfaceDefinition,id}')::uuid;
  def_version=(request#>>'{surfaceDefinition,version}')::integer;
  shock_id=(request#>>'{shockDefault,id}')::uuid;
  shock_rev=(request#>>'{shockDefault,revision}')::integer;
  shock_basis=request#>>'{shockDefault,basis}';
  shock_amount=request#>>'{shockDefault,amount}';
 EXCEPTION WHEN invalid_text_representation OR numeric_value_out_of_range THEN
  RAISE EXCEPTION 'risk_job_input';
 END;
 IF def_version NOT BETWEEN 1 AND 64 OR shock_rev<=0 THEN RAISE EXCEPTION 'risk_job_input'; END IF;
 business_date=(request->>'businessDate')::date;
 p=trading.vol_surface_key(request->'product',business_date,request->>'model');
 IF NOT security.market_fact_visible(catalog,revision,NULL) OR NOT security.reference_access(p.catalog_id,'ReadMarketData')
  OR NOT security.reference_version_visible(p.catalog_id,p.revision_id)
 THEN RAISE EXCEPTION 'risk_job_denied' USING ERRCODE='42501'; END IF;
 IF NOT EXISTS(SELECT 1 FROM market_data.revisions r WHERE(r.catalog_id,r.id,r.reference_catalog_id,r.reference_revision_id)=(catalog,revision,p.catalog_id,p.revision_id)
  AND r.state='sealed') THEN RAISE EXCEPTION 'vol_surface_product'; END IF;
 IF business_date IS DISTINCT FROM(SELECT t.effective_on FROM security.operation_knowledge t WHERE(t.catalog_id,t.id)=(catalog,context))
 THEN RAISE EXCEPTION 'vol_surface_context'; END IF;
 IF request->>'solverPolicy' IS DISTINCT FROM(CASE p.exercise_style WHEN 'american' THEN 'american_futures_option_crr_v1' WHEN 'european' THEN 'european_futures_option_black76_v1' END)
 THEN RAISE EXCEPTION 'risk_job_input'; END IF;
 -- Verify exact published surface definition version is visible and known at this context and matches product/model/solver.
 SELECT * INTO sdef FROM market_data.vol_surface_definition_versions v
  WHERE(v.catalog_id,v.definition_id,v.version)=(catalog,def_id,def_version) AND v.state='published';
 IF sdef.definition_id IS NULL OR security.vol_surface_definition_visible(catalog,def_id,def_version) IS NOT TRUE
  OR NOT EXISTS(SELECT 1 FROM security.operation_read_inputs i
    JOIN trading.knowledge_receipts k ON(k.catalog_id,k.publication_order)=(catalog,sdef.publication_order)
    WHERE(i.catalog_id,i.id)=(catalog,context) AND sdef.publication_order<=i.trading_prefix AND k.known_from<=i.known_at)
 THEN RAISE EXCEPTION 'risk_job_denied' USING ERRCODE='42501'; END IF;
 IF(sdef.reference_catalog_id,sdef.reference_revision_id,sdef.product_code)<>(p.catalog_id,p.revision_id,p.code)
  OR sdef.model_id<>request->>'model' OR sdef.solver_policy<>request->>'solverPolicy'
 THEN RAISE EXCEPTION 'risk_job_input'; END IF;
 -- D238: check exact replay for this request identity BEFORE checking current active shock freshness so retries
 -- survive subsequent shock-default revisions.
 PERFORM pg_advisory_xact_lock(hashtextextended(c.tenant_id::text||c.workspace_id::text||c.actor_id::text||operation::text,730849136));
 SELECT j.* INTO job FROM risk.jobs j WHERE(j.tenant_id,j.workspace_id,j.actor_id,j.request_id)=(c.tenant_id,c.workspace_id,c.actor_id,operation);
 IF NOT FOUND THEN
  SELECT j.* INTO job FROM risk.vol_surface_fit_requests q JOIN risk.jobs j ON j.id=q.job_id
   WHERE(q.tenant_id,q.workspace_id,q.actor_id,q.request_id)=(c.tenant_id,c.workspace_id,c.actor_id,operation);
 END IF;
 IF job.id IS NOT NULL THEN
  IF(job.catalog_id,job.revision_id,job.valuation_at,job.request,job.frame-'contextId',job.delegation_id)
   IS DISTINCT FROM(catalog,revision,valuation_at,request,frame-'contextId',c.delegation_id) THEN RAISE EXCEPTION 'risk_job_conflict'; END IF;
  IF security.has_permission('PublishMarketData') IS NOT TRUE
   OR security.trading_access(catalog,'ReadTrades') IS NOT TRUE
   OR security.market_access(catalog,'ReadMarketData') IS NOT TRUE
  THEN RAISE EXCEPTION 'risk_job_denied' USING ERRCODE='42501'; END IF;
  RETURN risk.summary(job);
 END IF;
 -- Fresh admission: verify the pinned shock default is the active revision for this definition at (valuation_at, context).
 shock_owner.catalog_id=catalog;shock_owner.definition_id=def_id;shock_owner.definition_version=def_version;
 SELECT (k.d).* INTO active_shock FROM market_data.known_vol_surface_shock_defaults(catalog,context,shock_owner) k
  WHERE(k.d).effective_at IS NULL OR(k.d).effective_at<=valuation_at
  ORDER BY(k.d).revision DESC LIMIT 1;
 IF active_shock.id IS NULL THEN RAISE EXCEPTION 'vol_surface_shock_default_source' USING ERRCODE='42501'; END IF;
 IF active_shock.id IS DISTINCT FROM shock_id OR active_shock.revision IS DISTINCT FROM shock_rev
  OR active_shock.basis IS DISTINCT FROM shock_basis OR trim_scale(active_shock.amount)::text IS DISTINCT FROM shock_amount
 THEN RAISE EXCEPTION 'vol_surface_shock_default_stale'; END IF;
 IF request->'sensitivities'->>'volatilityBump' IS DISTINCT FROM trim_scale(active_shock.amount)::text
 THEN RAISE EXCEPTION 'vol_surface_shock_default_mismatch'; END IF;
 -- One admission at a time per key and caller, so two requests sent at once share one job.
 PERFORM pg_advisory_xact_lock(hashtextextended(c.tenant_id::text||c.workspace_id::text||c.actor_id::text||catalog::text||p.catalog_id::text||p.revision_id::text
  ||p.code||'|'||(request->>'businessDate')||'|'||(request->>'model'),730849138));
 SELECT j.* INTO job FROM risk.jobs j WHERE j.catalog_id=catalog AND(j.tenant_id,j.workspace_id,j.actor_id)=(c.tenant_id,c.workspace_id,c.actor_id)
  AND j.state IN('queued','running') AND j.request=submit_vol_surface_fit.request AND j.revision_id=revision
  AND j.valuation_at=submit_vol_surface_fit.valuation_at AND j.frame-'contextId'=submit_vol_surface_fit.frame-'contextId'
  AND j.delegation_id IS NOT DISTINCT FROM c.delegation_id
  ORDER BY j.created_at,j.id LIMIT 1;
 IF FOUND THEN
  INSERT INTO risk.vol_surface_fit_requests VALUES(c.tenant_id,c.workspace_id,c.actor_id,operation,job.id);
  IF security.has_permission('PublishMarketData') IS NOT TRUE
   OR security.trading_access(catalog,'ReadTrades') IS NOT TRUE
   OR security.market_access(catalog,'ReadMarketData') IS NOT TRUE
  THEN RAISE EXCEPTION 'risk_job_denied' USING ERRCODE='42501'; END IF;
  RETURN risk.summary(job);
 END IF;
 INSERT INTO risk.jobs(id,catalog_id,request_id,actor_id,tenant_id,workspace_id,delegation_id,context_id,revision_id,valuation_at,request,frame,security_generation,created_at,state,attempt)
 VALUES(new_id,catalog,operation,c.actor_id,c.tenant_id,c.workspace_id,c.delegation_id,context,revision,valuation_at,request,frame,(SELECT generation FROM security.epoch),clock_timestamp(),'queued',0)
 RETURNING * INTO job;
 FOR pin IN SELECT value::uuid FROM jsonb_array_elements_text(frame->'observationIds') LOOP
  IF NOT EXISTS(SELECT 1 FROM market_data.observations o WHERE(o.catalog_id,o.id,o.definition_revision_id)=(catalog,pin,revision)
   AND o.observed_at<=valuation_at AND security.market_fact_visible(catalog,revision,pin)) THEN RAISE EXCEPTION 'risk_job_denied' USING ERRCODE='42501'; END IF;
  INSERT INTO risk.job_observations VALUES(catalog,new_id,pin);
 END LOOP;
 FOR entry IN SELECT key,value FROM jsonb_each(frame->'curveContracts') LOOP
  IF jsonb_typeof(entry.value)<>'array' OR jsonb_array_length(entry.value)>100000 THEN RAISE EXCEPTION 'risk_job_input'; END IF;
  FOR pin IN SELECT value::uuid FROM jsonb_array_elements_text(entry.value) LOOP
   INSERT INTO risk.job_contracts VALUES(catalog,new_id,revision,entry.key,pin);
  END LOOP;
 END LOOP;
 IF NOT risk.authorized(job) OR NOT security.has_permission('PublishMarketData') OR NOT security.trading_access(catalog,'ReadTrades')
  OR security.market_access(catalog,'ReadMarketData') IS NOT TRUE
 THEN RAISE EXCEPTION 'risk_job_denied' USING ERRCODE='42501'; END IF;
 RETURN risk.summary(job);
END$function$;

CREATE OR REPLACE FUNCTION risk.finish_vol_surface_fit(job_id uuid,token uuid,inputs uuid[],surface jsonb,digest text,measures jsonb)
RETURNS text LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $function$
DECLARE job risk.jobs;outcome jsonb;
BEGIN
 job=risk.owned_attempt(job_id,token,true,true);
 IF job.state='cancellation_requested' THEN RETURN job.state; END IF;
 IF job.request->>'convention' IS DISTINCT FROM 'vol_surface_fit_v1' OR jsonb_typeof(measures) IS DISTINCT FROM 'object'
  OR(SELECT array_agg(key ORDER BY key) FROM jsonb_object_keys(measures) key) IS DISTINCT FROM ARRAY['analyticsMs','analyticsTreePrices','elapsedMs','series','solves']
  OR EXISTS(SELECT 1 FROM jsonb_each(measures) m WHERE jsonb_typeof(m.value)<>'number' OR m.value::text!~'^[0-9]{1,12}$')
  OR inputs IS NULL OR EXISTS(SELECT 1 FROM unnest(inputs) i(id) WHERE NOT EXISTS(SELECT 1 FROM risk.job_observations o WHERE(o.job_id,o.observation_id)=(job.id,i.id)))
 THEN RAISE EXCEPTION 'risk_job_input'; END IF;
 PERFORM risk.read_vol_surface_fit_definition(job_id,token);
 outcome=trading.record_vol_surface_revision(
  job.catalog_id,job.actor_id,job.id,job.request->'product',(job.request->>'businessDate')::date,
  job.request->>'model',job.request->>'solverPolicy',(job.frame->>'id')::uuid,(job.frame->>'originCloseId')::uuid,
  job.valuation_at,inputs,surface,digest,
  (job.request#>>'{surfaceDefinition,id}')::uuid,
  (job.request#>>'{surfaceDefinition,version}')::integer,
  (job.request#>>'{shockDefault,id}')::uuid);
 RETURN risk.finish(job_id,token,jsonb_build_object('revision',outcome->'revision','created',outcome->'created')||measures,NULL);
END$function$;

DROP FUNCTION security.read_vol_surface(uuid,uuid,jsonb,date,text,uuid,timestamptz,uuid[]);
CREATE FUNCTION security.read_vol_surface(
 catalog uuid,definition uuid,product jsonb,business_date date,model text,close uuid,valuation_at timestamptz,pins uuid[],
 surface_definition uuid DEFAULT NULL,surface_version integer DEFAULT NULL
) RETURNS jsonb LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $function$
DECLARE p ref_data.futures_option_products;context uuid;context_date date;head trading.vol_surface_revisions;result jsonb;
BEGIN
 IF security.market_access(catalog,'ReadMarketData') IS NOT TRUE OR security.trading_access(catalog,'ReadTrades') IS NOT TRUE
 THEN RAISE EXCEPTION 'No volatility surface read access' USING ERRCODE='42501'; END IF;
 IF(surface_definition IS NULL)<>(surface_version IS NULL) THEN RAISE EXCEPTION 'vol_surface_input' USING ERRCODE='P0001'; END IF;
 SELECT t.id,t.effective_on INTO context,context_date FROM security.request_contexts c
  JOIN security.operation_knowledge t ON(t.catalog_id,t.id)=(c.market_catalog_id,c.market_context_id)
  JOIN security.operation_trading h ON(h.catalog_id,h.context_id)=(t.catalog_id,t.id)
  WHERE c.market_catalog_id=catalog AND c.backend_pid=pg_backend_pid() AND c.transaction_id=pg_current_xact_id_if_assigned()
   AND c.runtime_login=session_user AND c.trading_as_of IS NOT NULL;
 IF context IS NULL THEN RAISE EXCEPTION 'knowledge_coverage' USING ERRCODE='P0001'; END IF;
 PERFORM security.require_trading_history(catalog,context);
 p=trading.vol_surface_key(product,business_date,model);
 IF NOT security.reference_access(p.catalog_id,'ReadMarketData') OR NOT security.reference_version_visible(p.catalog_id,p.revision_id)
 THEN RAISE EXCEPTION 'vol_surface_product' USING ERRCODE='P0001'; END IF;
 IF business_date<>context_date OR read_vol_surface.valuation_at IS NULL OR NOT isfinite(read_vol_surface.valuation_at) OR pins IS NULL
 THEN RAISE EXCEPTION 'vol_surface_context' USING ERRCODE='P0001'; END IF;
 IF surface_definition IS NOT NULL THEN
  IF NOT EXISTS(SELECT 1 FROM market_data.vol_surface_definition_versions v
    WHERE(v.catalog_id,v.definition_id,v.version)=(catalog,surface_definition,surface_version)
     AND v.state='published' AND(v.reference_catalog_id,v.reference_revision_id,v.product_code)=(p.catalog_id,p.revision_id,p.code)
     AND v.model_id=model AND security.vol_surface_definition_visible(catalog,surface_definition,surface_version))
  THEN RAISE EXCEPTION 'vol_surface_definition_source' USING ERRCODE='P0001'; END IF;
 ELSIF(SELECT count(*) FROM(
   SELECT 1 FROM trading.vol_surface_revisions r
   WHERE(r.catalog_id,r.reference_catalog_id,r.reference_revision_id,r.product_code,r.effective_on,r.model_id,r.valuation_at)
    =(catalog,p.catalog_id,p.revision_id,p.code,business_date,model,read_vol_surface.valuation_at)
    AND r.definition_revision_id=definition
    AND security.vol_surface_source_visible(catalog,definition,p.catalog_id,p.revision_id)
    AND security.vol_surface_location_visible(catalog,definition,close,read_vol_surface.valuation_at,pins)
    AND r.close_id IS NOT DISTINCT FROM close
    AND NOT EXISTS(SELECT 1 FROM trading.vol_surface_inputs i WHERE(i.catalog_id,i.revision_id)=(r.catalog_id,r.id) AND i.observation_id<>ALL(pins))
    AND security.trading_visible(r.catalog_id,r.publication_order,r.effective_on::timestamp AT TIME ZONE 'UTC')
   GROUP BY r.surface_definition_id,r.surface_definition_version) d)>1 THEN
  RAISE EXCEPTION 'vol_surface_definition_ambiguous' USING ERRCODE='P0001';
 END IF;
 SELECT * INTO head FROM trading.vol_surface_revisions r
  WHERE(r.catalog_id,r.reference_catalog_id,r.reference_revision_id,r.product_code,r.effective_on,r.model_id,r.valuation_at)
   =(catalog,p.catalog_id,p.revision_id,p.code,business_date,model,read_vol_surface.valuation_at)
   AND r.definition_revision_id=definition
   AND(surface_definition IS NULL OR(r.surface_definition_id,r.surface_definition_version)=(surface_definition,surface_version))
   AND security.vol_surface_source_visible(catalog,definition,p.catalog_id,p.revision_id)
   AND security.vol_surface_location_visible(catalog,definition,close,read_vol_surface.valuation_at,pins)
   AND r.close_id IS NOT DISTINCT FROM close
   AND NOT EXISTS(SELECT 1 FROM trading.vol_surface_inputs i WHERE(i.catalog_id,i.revision_id)=(r.catalog_id,r.id) AND i.observation_id<>ALL(pins))
   AND security.trading_visible(r.catalog_id,r.publication_order,r.effective_on::timestamp AT TIME ZONE 'UTC')
  ORDER BY r.publication_order DESC LIMIT 1;
 IF FOUND THEN
  result=jsonb_build_object('revision',head.id,'publicationOrder',head.publication_order,
   'knownFrom',(SELECT k.known_from FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(catalog,head.publication_order)),
   'actor',head.actor_id,'requestId',head.request_id,
   'product',jsonb_build_object('referenceCatalogId',head.reference_catalog_id,'referenceRevisionId',head.reference_revision_id,'code',head.product_code),
   'effectiveOn',head.effective_on,'model',head.model_id,'solverPolicy',head.solver_policy,'frameId',head.frame_id,'closeId',head.close_id,
   'valuationAt',head.valuation_at,'legacy',head.surface_definition_id IS NULL,
   'surfaceDefinition',CASE WHEN head.surface_definition_id IS NULL THEN NULL ELSE
    (SELECT jsonb_build_object('id',v.definition_id,'version',v.version,'code',d.code,'name',v.name)
     FROM market_data.vol_surface_definition_versions v JOIN market_data.vol_surface_definitions d ON(d.catalog_id,d.id)=(v.catalog_id,v.definition_id)
     WHERE(v.catalog_id,v.definition_id,v.version)=(catalog,head.surface_definition_id,head.surface_definition_version)) END,
   'shockDefault',CASE WHEN head.shock_default_id IS NULL THEN NULL ELSE
    (SELECT jsonb_build_object('revisionId',s.id,'revision',s.revision,'basis',s.basis,'amount',trim_scale(s.amount)::text,'effectiveAt',s.effective_at)
     FROM market_data.vol_surface_shock_defaults s WHERE(s.catalog_id,s.id)=(catalog,head.shock_default_id)) END,
   'inputs',(SELECT jsonb_agg(i.observation_id ORDER BY i.observation_id) FROM trading.vol_surface_inputs i WHERE(i.catalog_id,i.revision_id)=(catalog,head.id)),
   'content',head.content,'contentSha256',head.content_sha256);
 END IF;
 IF NOT security.market_access(catalog,'ReadMarketData') OR NOT security.trading_access(catalog,'ReadTrades') OR NOT security.reference_access(p.catalog_id,'ReadMarketData')
 THEN RAISE EXCEPTION 'Volatility surface read authority expired' USING ERRCODE='42501'; END IF;
 RETURN result;
END$function$;

DROP FUNCTION security.vol_surface_library(uuid,uuid,uuid,uuid,text,text,uuid,timestamptz,uuid[],integer,integer);
CREATE FUNCTION security.vol_surface_library(
 catalog uuid,definition uuid,reference_catalog uuid,reference_revision uuid,product text,model text,
 close uuid,valuation_at timestamptz,pins uuid[],skip integer,take integer,
 surface_definition uuid DEFAULT NULL,surface_version integer DEFAULT NULL
) RETURNS jsonb LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $function$
DECLARE context uuid;context_date date;page jsonb;location_visible boolean;
BEGIN
 IF security.market_access(catalog,'ReadMarketData') IS NOT TRUE OR security.trading_access(catalog,'ReadTrades') IS NOT TRUE
 THEN RAISE EXCEPTION 'No volatility surface read access' USING ERRCODE='42501'; END IF;
 IF(surface_definition IS NULL)<>(surface_version IS NULL) THEN RAISE EXCEPTION 'vol_surface_input' USING ERRCODE='P0001'; END IF;
 SELECT t.id,t.effective_on INTO context,context_date FROM security.request_contexts c
  JOIN security.operation_knowledge t ON(t.catalog_id,t.id)=(c.market_catalog_id,c.market_context_id)
  JOIN security.operation_trading h ON(h.catalog_id,h.context_id)=(t.catalog_id,t.id)
  WHERE c.market_catalog_id=catalog AND c.backend_pid=pg_backend_pid() AND c.transaction_id=pg_current_xact_id_if_assigned()
   AND c.runtime_login=session_user AND c.trading_as_of IS NOT NULL;
 IF context IS NULL THEN RAISE EXCEPTION 'knowledge_coverage' USING ERRCODE='P0001'; END IF;
 PERFORM security.require_trading_history(catalog,context);
 IF model IS DISTINCT FROM 'smile_quadratic_log_moneyness_v1' THEN RAISE EXCEPTION 'vol_model_unknown' USING ERRCODE='P0001'; END IF;
 IF skip IS NULL OR take IS NULL OR skip NOT BETWEEN 0 AND 100000 OR take NOT BETWEEN 1 AND 100 THEN RAISE EXCEPTION 'vol_surface_input' USING ERRCODE='P0001'; END IF;
 IF vol_surface_library.valuation_at IS NULL OR NOT isfinite(vol_surface_library.valuation_at) OR pins IS NULL THEN RAISE EXCEPTION 'vol_surface_context' USING ERRCODE='P0001'; END IF;
 IF reference_catalog IS NULL OR reference_revision IS NULL OR NOT security.reference_access(reference_catalog,'ReadMarketData')
  OR NOT security.reference_version_visible(reference_catalog,reference_revision)
 THEN RAISE EXCEPTION 'vol_surface_product' USING ERRCODE='P0001'; END IF;
 IF security.vol_surface_source_visible(catalog,definition,reference_catalog,reference_revision) IS NOT TRUE
 THEN RAISE EXCEPTION 'vol_surface_product' USING ERRCODE='P0001'; END IF;
 location_visible=security.vol_surface_location_visible(catalog,definition,vol_surface_library.close,vol_surface_library.valuation_at,pins);
 WITH heads AS(
  SELECT DISTINCT ON(r.product_code,r.surface_definition_id,r.surface_definition_version,r.close_id,r.valuation_at) r.*,
   r.close_id IS NOT DISTINCT FROM vol_surface_library.close AND r.valuation_at=vol_surface_library.valuation_at
   AND location_visible AND NOT EXISTS(SELECT 1 FROM trading.vol_surface_inputs i WHERE(i.catalog_id,i.revision_id)=(r.catalog_id,r.id) AND i.observation_id<>ALL(pins)) here
  FROM trading.vol_surface_revisions r
  WHERE(r.catalog_id,r.reference_catalog_id,r.reference_revision_id,r.model_id)=(catalog,reference_catalog,reference_revision,model)
   AND r.definition_revision_id=definition
   AND(product IS NULL OR r.product_code=product) AND r.effective_on<=context_date
   AND(surface_definition IS NULL OR(r.surface_definition_id,r.surface_definition_version)=(surface_definition,surface_version))
   AND security.trading_visible(r.catalog_id,r.publication_order,r.effective_on::timestamp AT TIME ZONE 'UTC')
  ORDER BY r.product_code,r.surface_definition_id,r.surface_definition_version,r.close_id,r.valuation_at,here DESC,r.publication_order DESC),
 listed AS(
  SELECT h.*,p.name,s.session_code,s.business_date close_date,
   CASE WHEN s.id IS NOT NULL THEN security.close_in_force(s.catalog_id,s.session_code,s.business_date)=s.id END in_force
  FROM heads h JOIN ref_data.futures_option_products p ON(p.catalog_id,p.revision_id,p.code)=(h.reference_catalog_id,h.reference_revision_id,h.product_code)
  LEFT JOIN market_data.market_closes s ON(s.catalog_id,s.id)=(h.catalog_id,h.close_id)
  WHERE h.close_id IS NULL OR security.market_close_visible(s.catalog_id,s.id)
  ORDER BY h.here DESC,h.effective_on DESC,h.valuation_at DESC,h.product_code,h.surface_definition_id NULLS LAST,h.surface_definition_version NULLS LAST,h.close_id NULLS LAST
  OFFSET skip LIMIT take+1)
 SELECT coalesce(jsonb_agg(jsonb_build_object('revision',l.id,'product',l.product_code,'productName',l.name,'closeId',l.close_id,
   'businessDate',l.effective_on,'valuationAt',l.valuation_at,'here',l.here,'legacy',l.surface_definition_id IS NULL,
   'surfaceDefinition',CASE WHEN l.surface_definition_id IS NULL THEN NULL ELSE
    (SELECT jsonb_build_object('id',v.definition_id,'version',v.version,'code',d.code,'name',v.name)
     FROM market_data.vol_surface_definition_versions v JOIN market_data.vol_surface_definitions d ON(d.catalog_id,d.id)=(v.catalog_id,v.definition_id)
     WHERE(v.catalog_id,v.definition_id,v.version)=(catalog,l.surface_definition_id,l.surface_definition_version)) END,
   'shockDefault',CASE WHEN l.shock_default_id IS NULL THEN NULL ELSE
    (SELECT jsonb_build_object('revisionId',sd.id,'revision',sd.revision,'basis',sd.basis,'amount',trim_scale(sd.amount)::text,'effectiveAt',sd.effective_at)
     FROM market_data.vol_surface_shock_defaults sd WHERE(sd.catalog_id,sd.id)=(catalog,l.shock_default_id)) END,
   'knownFrom',(SELECT k.known_from FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(catalog,l.publication_order)),
   'close',CASE WHEN l.close_id IS NULL THEN NULL ELSE jsonb_build_object('session',l.session_code,'businessDate',l.close_date,'inForce',l.in_force) END,
   'expiries',jsonb_array_length(l.content->'expiries'),
   'fittedExpiries',(SELECT count(*) FROM jsonb_array_elements(l.content->'expiries') e WHERE e->>'status'='fitted'),
   'series',jsonb_array_length(l.content->'series'))
   ORDER BY l.here DESC,l.effective_on DESC,l.valuation_at DESC,l.product_code,l.surface_definition_id NULLS LAST,l.surface_definition_version NULLS LAST,l.close_id NULLS LAST),'[]') INTO page FROM listed l;
 IF NOT security.market_access(catalog,'ReadMarketData') OR NOT security.trading_access(catalog,'ReadTrades') OR NOT security.reference_access(reference_catalog,'ReadMarketData')
 THEN RAISE EXCEPTION 'Volatility surface read authority expired' USING ERRCODE='42501'; END IF;
 RETURN jsonb_build_object('surfaces',(SELECT coalesce(jsonb_agg(e ORDER BY n),'[]') FROM jsonb_array_elements(page) WITH ORDINALITY x(e,n) WHERE n<=take),
  'hasMore',jsonb_array_length(page)>take);
END$function$;

DROP FUNCTION risk.vol_surface_fit_job(uuid,uuid,jsonb,date,text,uuid,timestamptz,uuid[]);
CREATE FUNCTION risk.vol_surface_fit_job(
 catalog uuid,definition uuid,product jsonb,business_date date,model text,close uuid,valuation_at timestamptz,pins uuid[],
 surface_definition uuid DEFAULT NULL,surface_version integer DEFAULT NULL
) RETURNS jsonb LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $function$
DECLARE c security.request_contexts;result jsonb;product_key ref_data.futures_option_products;
BEGIN
 PERFORM 1 FROM security.epoch FOR SHARE;
 SELECT * INTO c FROM security.request_contexts WHERE backend_pid=pg_backend_pid() AND transaction_id=pg_current_xact_id_if_assigned()
  AND runtime_login=session_user AND expires_at>clock_timestamp();
 IF c.id IS NULL OR security.market_access(catalog,'ReadMarketData') IS NOT TRUE OR security.trading_access(catalog,'ReadTrades') IS NOT TRUE
 THEN RAISE EXCEPTION 'risk_job_denied' USING ERRCODE='42501'; END IF;
 IF(surface_definition IS NULL)<>(surface_version IS NULL) THEN RAISE EXCEPTION 'risk_job_input'; END IF;
 product_key=trading.vol_surface_key(product,business_date,model);
 IF security.vol_surface_source_visible(catalog,definition,product_key.catalog_id,product_key.revision_id) IS NOT TRUE
  OR security.vol_surface_location_visible(catalog,definition,close,vol_surface_fit_job.valuation_at,pins) IS NOT TRUE
 THEN RETURN NULL; END IF;
 IF surface_definition IS NULL AND(SELECT count(*) FROM(
   SELECT 1 FROM risk.jobs j
   WHERE j.catalog_id=catalog AND(j.tenant_id,j.workspace_id,j.actor_id)=(c.tenant_id,c.workspace_id,c.actor_id)
    AND j.revision_id=definition
    AND j.request->>'convention'='vol_surface_fit_v1' AND j.request->'product'=product
    AND j.request->>'businessDate'=to_char(business_date,'YYYY-MM-DD') AND j.request->>'model'=model
    AND j.valuation_at=vol_surface_fit_job.valuation_at AND(j.frame->>'originCloseId')::uuid IS NOT DISTINCT FROM close
    AND(SELECT array_agg(x::uuid ORDER BY x::uuid) FROM jsonb_array_elements_text(j.frame->'observationIds') x)=(SELECT array_agg(p ORDER BY p) FROM unnest(pins) p)
   GROUP BY j.request#>>'{surfaceDefinition,id}',j.request#>>'{surfaceDefinition,version}') d)>1 THEN
  RAISE EXCEPTION 'vol_surface_definition_ambiguous' USING ERRCODE='P0001';
 END IF;
 SELECT jsonb_build_object('id',j.id,'state',j.state,'errorCode',j.error_code) INTO result FROM risk.jobs j
  WHERE j.catalog_id=catalog AND(j.tenant_id,j.workspace_id,j.actor_id)=(c.tenant_id,c.workspace_id,c.actor_id)
   AND j.revision_id=definition
   AND j.request->>'convention'='vol_surface_fit_v1' AND j.request->'product'=product
   AND j.request->>'businessDate'=to_char(business_date,'YYYY-MM-DD') AND j.request->>'model'=model
   AND(surface_definition IS NULL OR((j.request#>>'{surfaceDefinition,id}')::uuid=surface_definition AND(j.request#>>'{surfaceDefinition,version}')::integer=surface_version))
   AND j.valuation_at=vol_surface_fit_job.valuation_at AND(j.frame->>'originCloseId')::uuid IS NOT DISTINCT FROM close
   AND(SELECT array_agg(x::uuid ORDER BY x::uuid) FROM jsonb_array_elements_text(j.frame->'observationIds') x)=(SELECT array_agg(p ORDER BY p) FROM unnest(pins) p)
  ORDER BY j.created_at DESC,j.id DESC LIMIT 1;
 IF c.expires_at<=clock_timestamp() OR security.trading_access(catalog,'ReadTrades') IS NOT TRUE
  OR security.vol_surface_source_visible(catalog,definition,product_key.catalog_id,product_key.revision_id) IS NOT TRUE
  OR(close IS NOT NULL AND security.market_close_visible(catalog,close) IS NOT TRUE)
 THEN RAISE EXCEPTION 'risk_job_denied' USING ERRCODE='42501'; END IF;
 RETURN result;
END$function$;

-- 11. Ownership and minimal EXECUTE grants.
DO $$DECLARE f regprocedure; BEGIN
 FOREACH f IN ARRAY ARRAY[
  'market_data.guard_vol_surface_definitions()'::regprocedure,
  'market_data.vol_surface_shock_owner(market_data.vol_surface_shock_defaults)'::regprocedure,
  'market_data.vol_surface_shock_policy(market_data.vol_surface_shock_defaults)'::regprocedure,
  'market_data.vol_surface_shock_document(market_data.vol_surface_shock_defaults,timestamp with time zone)'::regprocedure,
  'market_data.vol_surface_shock_identity(uuid,jsonb)'::regprocedure,
  'market_data.vol_surface_shock_stated(market_data.vol_surface_shock_defaults,jsonb)'::regprocedure,
  'market_data.vol_surface_shock_target(uuid,jsonb,uuid,boolean)'::regprocedure,
  'market_data.known_vol_surface_shock_defaults(uuid,uuid,market_data.vol_surface_shock_defaults)'::regprocedure,
  'market_data.append_vol_surface_shock_default(market_data.vol_surface_shock_defaults,integer,uuid,uuid,text)'::regprocedure,
  'market_data.require_published_vol_surface_shock_default()'::regprocedure,
  'market_data.guard_vol_surface_shock_default_commit()'::regprocedure,
  'security.vol_surface_definition_authority(uuid,text,boolean)'::regprocedure,
  'security.vol_surface_shock_default_authority(uuid,boolean)'::regprocedure,
  'security.vol_surface_definition_visible(uuid,uuid,integer)'::regprocedure,
  'security.read_vol_surface_definitions(uuid,uuid)'::regprocedure,
  'security.save_vol_surface_definition(uuid,jsonb)'::regprocedure,
  'security.publish_vol_surface_definition(uuid,jsonb)'::regprocedure,
  'security.require_vol_surface_shock_default_commit(uuid,uuid,timestamp with time zone,jsonb,boolean,timestamp with time zone)'::regprocedure,
  'security.read_vol_surface_shock_defaults(uuid,uuid,timestamp with time zone,jsonb)'::regprocedure,
  'security.vol_surface_shock_default_history(uuid,uuid,timestamp with time zone,jsonb,integer,integer)'::regprocedure,
  'security.record_vol_surface_shock_default(uuid,uuid,timestamp with time zone,jsonb)'::regprocedure,
  'security.vol_surface_shock_default_status(uuid,uuid)'::regprocedure,
  'risk.read_vol_surface_fit_definition(uuid,uuid)'::regprocedure,
  'trading.record_vol_surface_revision(uuid,uuid,uuid,jsonb,date,text,text,uuid,uuid,timestamp with time zone,uuid[],jsonb,text,uuid,integer,uuid)'::regprocedure,
  'risk.vol_surface_fit_replay(uuid,uuid)'::regprocedure,
  'risk.submit_vol_surface_fit(uuid,uuid,uuid,uuid,timestamp with time zone,jsonb,jsonb)'::regprocedure,
  'risk.finish_vol_surface_fit(uuid,uuid,uuid[],jsonb,text,jsonb)'::regprocedure,
  'security.read_vol_surface(uuid,uuid,jsonb,date,text,uuid,timestamp with time zone,uuid[],uuid,integer)'::regprocedure,
  'security.vol_surface_library(uuid,uuid,uuid,uuid,text,text,uuid,timestamp with time zone,uuid[],integer,integer,uuid,integer)'::regprocedure,
  'risk.vol_surface_fit_job(uuid,uuid,jsonb,date,text,uuid,timestamp with time zone,uuid[],uuid,integer)'::regprocedure
 ] LOOP
  EXECUTE format('ALTER FUNCTION %s OWNER TO openetrm_security_owner',f);
  EXECUTE format('REVOKE ALL ON FUNCTION %s FROM PUBLIC',f);
 END LOOP;
END$$;

GRANT EXECUTE ON FUNCTION
 security.vol_surface_definition_authority(uuid,text,boolean),
 security.vol_surface_shock_default_authority(uuid,boolean),
 security.vol_surface_definition_visible(uuid,uuid,integer),
 security.read_vol_surface_definitions(uuid,uuid),
 security.save_vol_surface_definition(uuid,jsonb),
 security.publish_vol_surface_definition(uuid,jsonb),
 security.require_vol_surface_shock_default_commit(uuid,uuid,timestamp with time zone,jsonb,boolean,timestamp with time zone),
 security.read_vol_surface_shock_defaults(uuid,uuid,timestamp with time zone,jsonb),
 security.vol_surface_shock_default_history(uuid,uuid,timestamp with time zone,jsonb,integer,integer),
 security.record_vol_surface_shock_default(uuid,uuid,timestamp with time zone,jsonb),
 security.vol_surface_shock_default_status(uuid,uuid),
 risk.vol_surface_fit_replay(uuid,uuid),
 risk.submit_vol_surface_fit(uuid,uuid,uuid,uuid,timestamp with time zone,jsonb,jsonb),
 security.read_vol_surface(uuid,uuid,jsonb,date,text,uuid,timestamp with time zone,uuid[],uuid,integer),
 security.vol_surface_library(uuid,uuid,uuid,uuid,text,text,uuid,timestamp with time zone,uuid[],integer,integer,uuid,integer),
 risk.vol_surface_fit_job(uuid,uuid,jsonb,date,text,uuid,timestamp with time zone,uuid[],uuid,integer)
 TO openetrm_runtime;

GRANT EXECUTE ON FUNCTION
 risk.read_vol_surface_fit_definition(uuid,uuid),
 risk.finish_vol_surface_fit(uuid,uuid,uuid[],jsonb,text,jsonb)
 TO openetrm_risk_worker;

-- Register market_data.vol_surface_definition_versions.publication_xid in the
-- PostgreSQL 18-to-19 commit-time continuity inventory (D469).
DO $migration$
DECLARE
 fn pg_proc;
 definition text;
 old_body text := $before$'trading.knowledge_receipts.publication_xid','trading.publications.publication_xid','trading.rec_inventory_facts.publication_xid']) THEN$before$;
 new_body text := $after$'market_data.vol_surface_definition_versions.publication_xid','trading.knowledge_receipts.publication_xid','trading.publications.publication_xid','trading.rec_inventory_facts.publication_xid']) THEN$after$;
BEGIN
 SELECT * INTO STRICT fn FROM pg_proc WHERE oid='security.prepare_postgresql_upgrade(uuid,text,text)'::regprocedure;
 IF md5(fn.prosrc)<>'71d8a1e006a33589c5eb2c25a2bf5292'
  OR fn.prosecdef OR fn.provolatile<>'v' OR fn.proisstrict OR fn.proleakproof OR fn.proparallel<>'u'
 THEN RAISE EXCEPTION 'vol_surface_upgrade_inventory_predecessor';END IF;
 definition=pg_get_functiondef(fn.oid);
 IF (length(definition)-length(replace(definition,old_body,'')))<>length(old_body)
 THEN RAISE EXCEPTION 'vol_surface_upgrade_inventory_body';END IF;
 EXECUTE replace(definition,old_body,new_body);
END$migration$;

-- Register vol_surface_definitions in assistant prompt-page admission (matching 0415).
-- Prompt admission only: no business reader, navigation target or new grant.
DO $pages$
DECLARE definition text;marker text:='''curve_definitions''';
BEGIN
 SELECT pg_get_functiondef(p.oid) INTO STRICT definition FROM pg_proc p WHERE p.oid='assistant.is_prompt_page(text)'::regprocedure
  AND md5(p.prosrc)='ae549e825318a198b971daef36f871c1' AND pg_get_userbyid(p.proowner)='openetrm_security_owner'
  AND NOT p.prosecdef AND p.provolatile='i' AND p.prokind='f' AND p.proparallel='u' AND NOT p.proisstrict AND NOT p.proleakproof AND NOT p.proretset
  AND p.provariadic=0 AND p.proargmodes IS NULL AND p.proargnames=ARRAY['page'] AND p.prorettype='boolean'::regtype
  AND p.prolang=(SELECT oid FROM pg_language WHERE lanname='sql') AND p.proconfig=ARRAY['search_path=pg_catalog']
  AND p.proacl='{openetrm_security_owner=X/openetrm_security_owner}'::aclitem[];
 IF(length(definition)-length(replace(definition,marker,'')))/length(marker)<>1
 THEN RAISE EXCEPTION 'vol_surface_page_identity_upgrade: unexpected helper assistant.is_prompt_page(text)';END IF;
 EXECUTE replace(definition,marker,marker||',''vol_surface_definitions''');
EXCEPTION WHEN no_data_found THEN RAISE EXCEPTION 'vol_surface_page_identity_upgrade: unexpected helper assistant.is_prompt_page(text)';
END$pages$;

COMMIT;
