-- Explicit synthetic zero-basis FX definitions and original release evidence.
-- Native observations and closes continue to own corrections, pins and knowledge.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);

CREATE TABLE market_data.fx_curves(
 catalog_id uuid NOT NULL,revision_id uuid NOT NULL,code ref_data.code NOT NULL,
 reference_catalog_id uuid NOT NULL,reference_revision_id uuid NOT NULL,
 base_currency_code ref_data.code NOT NULL,quote_currency_code ref_data.code NOT NULL,
 spot_series_id uuid NOT NULL,source_code ref_data.code NOT NULL,
 base_rate_curve_code ref_data.code NOT NULL,quote_rate_curve_code ref_data.code NOT NULL,
 publication_calendar_code ref_data.code NOT NULL,counting_calendar_code ref_data.code NOT NULL,value_calendar_code ref_data.code NOT NULL,
 source_clock_code ref_data.code NOT NULL,settlement_clock_code ref_data.code NOT NULL,
 anchor_time time NOT NULL,release_time time NOT NULL,settlement_time time NOT NULL,spot_lag integer NOT NULL CHECK(spot_lag IN(1,2)),
 basis_policy text NOT NULL CHECK(basis_policy='fx_zero_basis_covered_interest_parity_v1'),
 bundle_policy text NOT NULL CHECK(bundle_policy='fx_same_anchor_bundle_v1'),
 fixing_policy text NOT NULL CHECK(fixing_policy='fx_scheduled_final_mid_v1'),
 carry_policy text NOT NULL CHECK(carry_policy='fx_scheduled_gap_frozen_curves_v1'),
 settlement_policy text NOT NULL CHECK(settlement_policy='fx_local_days_usd_value_date_v1'),
 date_policy text NOT NULL CHECK(date_policy='fx_source_local_date_explicit_spot_time_v1'),
 PRIMARY KEY(catalog_id,revision_id,code),UNIQUE(catalog_id,revision_id,spot_series_id),
 CHECK(base_currency_code<>quote_currency_code AND base_rate_curve_code<>quote_rate_curve_code AND anchor_time<=release_time),
 FOREIGN KEY(catalog_id,revision_id,reference_catalog_id,reference_revision_id) REFERENCES market_data.revisions(catalog_id,id,reference_catalog_id,reference_revision_id),
 FOREIGN KEY(reference_catalog_id,reference_revision_id,base_currency_code) REFERENCES ref_data.currencies(catalog_id,revision_id,code),
 FOREIGN KEY(reference_catalog_id,reference_revision_id,quote_currency_code) REFERENCES ref_data.currencies(catalog_id,revision_id,code),
 FOREIGN KEY(reference_catalog_id,reference_revision_id,source_code) REFERENCES ref_data.sources(catalog_id,revision_id,code),
 FOREIGN KEY(reference_catalog_id,reference_revision_id,publication_calendar_code) REFERENCES ref_data.calendars(catalog_id,revision_id,code),
 FOREIGN KEY(reference_catalog_id,reference_revision_id,counting_calendar_code) REFERENCES ref_data.calendars(catalog_id,revision_id,code),
 FOREIGN KEY(reference_catalog_id,reference_revision_id,value_calendar_code) REFERENCES ref_data.calendars(catalog_id,revision_id,code),
 FOREIGN KEY(reference_catalog_id,reference_revision_id,source_clock_code) REFERENCES ref_data.clock_captures(catalog_id,revision_id,clock_code),
 FOREIGN KEY(reference_catalog_id,reference_revision_id,settlement_clock_code) REFERENCES ref_data.clock_captures(catalog_id,revision_id,clock_code),
 FOREIGN KEY(catalog_id,revision_id,spot_series_id) REFERENCES market_data.series(catalog_id,revision_id,id),
 FOREIGN KEY(catalog_id,revision_id,base_rate_curve_code) REFERENCES market_data.rate_curves(catalog_id,revision_id,code),
 FOREIGN KEY(catalog_id,revision_id,quote_rate_curve_code) REFERENCES market_data.rate_curves(catalog_id,revision_id,code)
);
CREATE TRIGGER guard_definition BEFORE INSERT OR UPDATE OR DELETE ON market_data.fx_curves FOR EACH ROW EXECUTE FUNCTION market_data.guard_definition();
ALTER TABLE market_data.fx_curves ENABLE ROW LEVEL SECURITY;
ALTER TABLE market_data.fx_curves FORCE ROW LEVEL SECURITY;
-- The definition has the same current authority and historical visibility as a rate curve.
DO $$DECLARE p record;r record;BEGIN
 FOR p IN SELECT * FROM pg_policies WHERE schemaname='market_data' AND tablename='rate_curves' LOOP
  EXECUTE format('CREATE POLICY %I ON market_data.fx_curves AS %s FOR %s TO %s%s%s',p.policyname,p.permissive,p.cmd,
   (SELECT string_agg(quote_ident(role),',') FROM unnest(p.roles) role),
   CASE WHEN p.qual IS NULL THEN '' ELSE ' USING('||p.qual||')' END,CASE WHEN p.with_check IS NULL THEN '' ELSE ' WITH CHECK('||p.with_check||')' END);
 END LOOP;
 FOR r IN SELECT grantee,privilege_type FROM information_schema.role_table_grants WHERE table_schema='market_data' AND table_name='rate_curves' LOOP
  EXECUTE format('GRANT %s ON market_data.fx_curves TO %I',r.privilege_type,r.grantee);
 END LOOP;
END$$;
REVOKE ALL ON market_data.fx_curves FROM PUBLIC;

CREATE FUNCTION market_data.guard_fx_revision() RETURNS trigger LANGUAGE plpgsql SET search_path=pg_catalog AS $$
BEGIN
 IF NEW.state='sealed' AND OLD.state='draft' AND EXISTS(
  SELECT 1 FROM market_data.fx_curves f
  JOIN market_data.series s ON(s.catalog_id,s.revision_id,s.id)=(f.catalog_id,f.revision_id,f.spot_series_id)
  LEFT JOIN ref_data.value_specifications v ON(v.catalog_id,v.revision_id,v.code)=(s.reference_catalog_id,s.reference_revision_id,s.value_specification_code)
  JOIN market_data.rate_curves b ON(b.catalog_id,b.revision_id,b.code)=(f.catalog_id,f.revision_id,f.base_rate_curve_code)
  JOIN market_data.rate_curves q ON(q.catalog_id,q.revision_id,q.code)=(f.catalog_id,f.revision_id,f.quote_rate_curve_code)
  WHERE(f.catalog_id,f.revision_id)=(NEW.catalog_id,NEW.id) AND
   (s.contract_id IS NOT NULL OR s.quote_code IS NOT NULL OR v.kind IS DISTINCT FROM 'dimensionless' OR v.minimum<=0 OR
    b.currency_code IS DISTINCT FROM f.base_currency_code OR q.currency_code IS DISTINCT FROM f.quote_currency_code OR
    EXISTS(SELECT 1 FROM market_data.curves c WHERE(c.catalog_id,c.revision_id,c.code)=(f.catalog_id,f.revision_id,f.code)) OR
    EXISTS(SELECT 1 FROM market_data.rate_curves c WHERE(c.catalog_id,c.revision_id,c.code)=(f.catalog_id,f.revision_id,f.code))))
 THEN RAISE EXCEPTION 'fx_definition' USING ERRCODE='23514';END IF;
 RETURN NEW;
END$$;
REVOKE ALL ON FUNCTION market_data.guard_fx_revision() FROM PUBLIC;
CREATE TRIGGER guard_fx_revision BEFORE UPDATE ON market_data.revisions FOR EACH ROW EXECUTE FUNCTION market_data.guard_fx_revision();

-- Extend only the numeric-role branch; commodity prices and correction identity keep their native checks.
DO $$DECLARE p pg_proc;body text;old text=$old$IF NEW.role <> 'parameter' OR NEW.value < v.minimum OR NEW.value > v.maximum THEN$old$;
 replacement text=$new$IF NEW.value < v.minimum OR NEW.value > v.maximum OR
      (CASE WHEN EXISTS(SELECT 1 FROM market_data.fx_curves f WHERE(f.catalog_id,f.revision_id,f.spot_series_id)=(NEW.catalog_id,NEW.definition_revision_id,NEW.series_id))
       THEN NEW.role<>'index_fixing' OR NEW.publication_state<>'final' OR NEW.value<=0 OR NOT EXISTS(
        SELECT 1 FROM market_data.fx_curves f WHERE(f.catalog_id,f.revision_id,f.spot_series_id,f.source_code)=(NEW.catalog_id,NEW.definition_revision_id,NEW.series_id,NEW.source_code))
       ELSE NEW.role<>'parameter' END) THEN$new$;
BEGIN
 SELECT * INTO STRICT p FROM pg_proc WHERE oid='market_data.guard_observation()'::regprocedure;
 IF md5(p.prosrc)<>'1dd679437d1f70c294353ef736220f19' OR p.prosecdef OR p.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog']
  OR p.proowner<>(SELECT relowner FROM pg_class WHERE oid='market_data.observations'::regclass)
  OR(SELECT count(*) FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))))<>1
  OR EXISTS(SELECT 1 FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner)))a WHERE a.grantee<>p.proowner OR a.privilege_type<>'EXECUTE')
  OR position(old IN p.prosrc)=0 THEN RAISE EXCEPTION 'fx_observation_predecessor';END IF;
 body=pg_get_functiondef(p.oid);EXECUTE replace(body,old,replacement);
END$$;

CREATE TABLE market_data.fx_fixing_releases(
 catalog_id uuid NOT NULL,observation_id uuid NOT NULL,definition_revision_id uuid NOT NULL,curve_code ref_data.code NOT NULL,
 first_observation_id uuid NOT NULL,anchor_at ref_data.instant NOT NULL,published_at ref_data.instant NOT NULL,
 PRIMARY KEY(catalog_id,observation_id),CHECK(published_at>=anchor_at),
 FOREIGN KEY(catalog_id,observation_id,definition_revision_id) REFERENCES market_data.observations(catalog_id,id,definition_revision_id),
 FOREIGN KEY(catalog_id,definition_revision_id,curve_code) REFERENCES market_data.fx_curves(catalog_id,revision_id,code),
 FOREIGN KEY(catalog_id,first_observation_id) REFERENCES market_data.fx_fixing_releases(catalog_id,observation_id)
);
ALTER TABLE market_data.fx_fixing_releases ENABLE ROW LEVEL SECURITY;
ALTER TABLE market_data.fx_fixing_releases FORCE ROW LEVEL SECURITY;
CREATE POLICY scoped_read ON market_data.fx_fixing_releases FOR SELECT TO openetrm_runtime USING(security.market_access(catalog_id,'ReadMarketData'));
CREATE POLICY temporal_read ON market_data.fx_fixing_releases AS RESTRICTIVE FOR SELECT TO openetrm_runtime USING(security.market_fact_visible(catalog_id,definition_revision_id,observation_id));
CREATE POLICY scoped_insert ON market_data.fx_fixing_releases FOR INSERT TO openetrm_runtime WITH CHECK(security.market_access(catalog_id,'ImportObservations'));
CREATE POLICY current_insert ON market_data.fx_fixing_releases AS RESTRICTIVE FOR INSERT TO openetrm_runtime WITH CHECK(security.current_write_context());
GRANT SELECT,INSERT ON market_data.fx_fixing_releases TO openetrm_runtime;
GRANT SELECT ON market_data.fx_fixing_releases TO openetrm_security_owner;
REVOKE ALL ON market_data.fx_fixing_releases FROM PUBLIC;
CREATE FUNCTION market_data.guard_fx_release() RETURNS trigger LANGUAGE plpgsql SET search_path=pg_catalog AS $$
DECLARE observation market_data.observations;prior market_data.fx_fixing_releases;
BEGIN
 SELECT * INTO STRICT observation FROM market_data.observations WHERE(catalog_id,id)=(NEW.catalog_id,NEW.observation_id);
 IF NOT EXISTS(SELECT 1 FROM market_data.knowledge_events e WHERE(e.catalog_id,e.observation_id,e.publication_xid)=(NEW.catalog_id,NEW.observation_id,pg_current_xact_id()))
  OR NEW.published_at>clock_timestamp() OR observation.observed_at<>NEW.anchor_at OR observation.role<>'index_fixing' OR observation.publication_state<>'final'
  OR NOT EXISTS(SELECT 1 FROM market_data.fx_curves f WHERE(f.catalog_id,f.revision_id,f.code,f.spot_series_id,f.source_code)=
    (NEW.catalog_id,NEW.definition_revision_id,NEW.curve_code,observation.series_id,observation.source_code))
 THEN RAISE EXCEPTION 'fx_release_source' USING ERRCODE='23514';END IF;
 IF observation.corrects_id IS NULL THEN
  IF NEW.first_observation_id<>NEW.observation_id THEN RAISE EXCEPTION 'fx_release_lineage' USING ERRCODE='23514';END IF;
 ELSE
  SELECT * INTO STRICT prior FROM market_data.fx_fixing_releases WHERE(catalog_id,observation_id)=(NEW.catalog_id,observation.corrects_id);
  IF(NEW.first_observation_id,NEW.definition_revision_id,NEW.curve_code,NEW.anchor_at,NEW.published_at) IS DISTINCT FROM
    (prior.first_observation_id,prior.definition_revision_id,prior.curve_code,prior.anchor_at,prior.published_at)
  THEN RAISE EXCEPTION 'fx_release_lineage' USING ERRCODE='23514';END IF;
 END IF;
 RETURN NEW;
END$$;
REVOKE ALL ON FUNCTION market_data.guard_fx_release() FROM PUBLIC;
CREATE TRIGGER guard_fx_release BEFORE INSERT ON market_data.fx_fixing_releases FOR EACH ROW EXECUTE FUNCTION market_data.guard_fx_release();
CREATE TRIGGER immutable_record BEFORE UPDATE OR DELETE ON market_data.fx_fixing_releases FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt();
-- A published FX observation and its release evidence are one atomic fact.
-- Otherwise an older importer could commit a permanently unrepairable lineage.
CREATE FUNCTION market_data.require_fx_release() RETURNS trigger LANGUAGE plpgsql SET search_path=pg_catalog AS $$
BEGIN
 IF EXISTS(SELECT 1 FROM market_data.fx_curves f WHERE(f.catalog_id,f.revision_id,f.spot_series_id)=(NEW.catalog_id,NEW.definition_revision_id,NEW.series_id))
  AND NOT EXISTS(SELECT 1 FROM market_data.fx_fixing_releases r WHERE(r.catalog_id,r.observation_id)=(NEW.catalog_id,NEW.id))
 THEN RAISE EXCEPTION 'fx_release_required' USING ERRCODE='23514';END IF;
 RETURN NULL;
END$$;
REVOKE ALL ON FUNCTION market_data.require_fx_release() FROM PUBLIC;
CREATE CONSTRAINT TRIGGER require_fx_release AFTER INSERT ON market_data.observations DEFERRABLE INITIALLY DEFERRED
 FOR EACH ROW EXECUTE FUNCTION market_data.require_fx_release();
COMMIT;
