-- The Blotter reads the retained programs and schedule content of a set of booked instruments in one call. Each instrument
-- is read through the unchanged read_instrument_side_programs, so its membership, temporal and source authority are
-- evaluated exactly as an instrument read evaluates them, once for each membership. The content of each schedule whose
-- every part fits one page of the typed part reads (1,024 rows) is the same projection those six reads and the header read
-- return, read once in the same call rather than reauthorized for every part; a larger schedule is left to the paged typed
-- reads. An instrument whose retained schedule is missing or unsupported is returned as that refusal, so it is excluded on
-- its own; every other error refuses the whole call. Nothing is stored. Only the Blotter's report admission, which runs as
-- the runtime, calls it; strict and worker reads keep reading each instrument on its own.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SET LOCAL statement_timeout='30s';
SELECT pg_advisory_xact_lock(730849102);

-- The batch reuses the instrument read and mirrors the typed part and header reads; any change to them refuses this upgrade.
DO $guard$ DECLARE p pg_proc;expected record;BEGIN
 FOR expected IN SELECT * FROM(VALUES
  ('security.read_instrument_side_programs(uuid,uuid,uuid,timestamptz)','10cc8fee5e7f09ab4604fa6c8ecf2b6f4c9c5218e34f73e72906df75e5f1e334','{search_path=pg_catalog}'),
  ('security.read_side_schedule_header(uuid,uuid,uuid,uuid,uuid,timestamptz)','ca25be046743835db2c17cba717c9b0df5f502024da546e62203f4d3ecc1de7f','{search_path=pg_catalog}'),
  ('security.read_side_schedule_rows(uuid,uuid,uuid,uuid,uuid,timestamptz,integer,integer)','0843593265372a60b412f7fcf2ffad63ea050154296dab1bb80da9232550612b','{search_path=pg_catalog}'),
  ('security.read_side_schedule_edges(uuid,uuid,uuid,uuid,uuid,timestamptz,integer,integer)','a88add086118b80613f88fc176b96d2487eb696cf5d4396777bed269a9d97d9e','{search_path=pg_catalog}'),
  ('security.read_side_schedule_bindings(uuid,uuid,uuid,uuid,uuid,timestamptz,integer,integer)','66678a78c8b307ae110ebaa36cbb0a6319920615b127d1bde14a0e155e7f0816','{search_path=pg_catalog,jit=off}'),
  ('security.read_side_schedule_roots(uuid,uuid,uuid,uuid,uuid,timestamptz,integer,integer)','33dbebf6306f1405b25d8d732c42ff456439b355c3ca4c0a610f6f1e3c59b14d','{search_path=pg_catalog}'),
  ('security.read_side_schedule_ports(uuid,uuid,uuid,uuid,uuid,timestamptz,integer,integer)','afc82451a1fd27a6d2eb843d00f97cfcaee972d05801434fcf283c270d5e5a83','{search_path=pg_catalog}'),
  ('security.read_side_schedule_grids(uuid,uuid,uuid,uuid,uuid,timestamptz,integer,integer)','e687f31104d9510b111e85c09c668787321ddf42c634e6ff6be7fd2b4edd237b','{search_path=pg_catalog}'))
  AS v(signature,digest,config) LOOP
  SELECT * INTO STRICT p FROM pg_proc WHERE oid=expected.signature::regprocedure;
  IF encode(sha256(convert_to(pg_get_functiondef(p.oid),'UTF8')),'hex')<>expected.digest
   OR p.proowner<>'openetrm_security_owner'::regrole
   OR p.proacl::text IS DISTINCT FROM '{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner,openetrm_risk_worker=X/openetrm_security_owner}'
   OR NOT p.prosecdef OR p.proconfig::text IS DISTINCT FROM expected.config
   OR p.proisstrict OR p.proleakproof OR p.provolatile<>'v' OR p.proparallel<>'u'
  THEN RAISE EXCEPTION 'blotter_retained_batch_upgrade: unexpected helper %',p.oid::regprocedure;END IF;
 END LOOP;
END$guard$;

-- One schedule's header and six content parts, each with the columns and order of its existing typed read. Instants are
-- written in UTC and parameters as their jsonb text, as the typed reads return them.
CREATE FUNCTION trading.side_schedule_content(catalog uuid,schedule uuid) RETURNS jsonb
 LANGUAGE sql STABLE SET search_path=pg_catalog SET timezone='UTC' AS $$
 SELECT jsonb_build_object(
  'header',(SELECT to_jsonb(h)||jsonb_build_object('family',s.family,'economic_identity',s.economic_identity,
    'pricing_binding_identity',s.pricing_binding_identity,'manifest',encode(h.content_hash,'hex'))
   FROM trading.side_schedules h JOIN trading.sides s ON(s.catalog_id,s.id)=(h.catalog_id,h.side_id) WHERE(h.catalog_id,h.id)=(catalog,schedule)),
  'rows',(SELECT coalesce(jsonb_agg(to_jsonb(x) ORDER BY x.ordinal),'[]') FROM(SELECT r.ordinal,r.local_key,r.role,r.operation,r.operation_version,
    r.output_kind,r.unit_catalog_id,r.unit_revision_id,r.unit_code::text unit_code,r.currency_catalog_id,
    r.currency_revision_id,r.currency_code::text currency_code,trim_scale(r.quote_multiplier)::text quote_multiplier,r.delivery_from,r.delivery_to,
    r.interval_from::timestamptz interval_from,r.interval_to::timestamptz interval_to,r.operating_date,r.hour_beginning,r.minute,
    r.occurrence,r.observation_from,r.observation_to,r.value_at::timestamptz value_at,r.payment_ordinal,
    r.occurrence_key,r.terms_digest,r.parameters::text parameters,r.grid_ordinal
    FROM trading.side_schedule_rows r WHERE(r.catalog_id,r.schedule_id)=(catalog,schedule) AND r.ordinal>=0)x),
  'edges',(SELECT coalesce(jsonb_agg(to_jsonb(x)-'sequence_ordinal' ORDER BY x.sequence_ordinal),'[]') FROM(SELECT r.sequence_ordinal,r.target,r.port,r.ordinal,r.source
    FROM trading.side_schedule_edges r WHERE(r.catalog_id,r.schedule_id)=(catalog,schedule) AND r.sequence_ordinal>=0)x),
  'bindings',(SELECT coalesce(jsonb_agg(to_jsonb(x)-'sequence_ordinal' ORDER BY x.sequence_ordinal),'[]') FROM(SELECT r.sequence_ordinal,
    r.row_ordinal,r.port,r.kind,r.reference_catalog_id,r.reference_revision_id,
    r.index_code::text index_code,r.quantity_code::text quantity_code,r.location_code::text location_code,r.quote_code::text quote_code,r.source_catalog_id,
    r.definition_revision_id,r.curve_code::text curve_code,r.contract_id,r.shaped_curve_code::text shaped_curve_code,r.quantity_source_code::text quantity_source_code,
    r.asset_code::text asset_code,r.series_id,r.custom_catalog_id,r.custom_curve_id,r.custom_version,
    r.output_node,r.position,r.coordinate,r.source_code::text source_code,r.fixing_index_code::text fixing_index_code,
    r.fixing_from,r.fixing_to,r.gas_assignment_code::text gas_assignment_code,r.gas_product_code::text gas_product_code,
    r.crude_assignment_code::text crude_assignment_code,r.crude_grade_code::text crude_grade_code,r.crude_product_code::text crude_product_code,
    r.lng_assignment_code::text lng_assignment_code,r.lng_product_code::text lng_product_code
    FROM trading.side_schedule_bindings r WHERE(r.catalog_id,r.schedule_id)=(catalog,schedule) AND r.sequence_ordinal>=0)x),
  'roots',(SELECT coalesce(jsonb_agg(to_jsonb(x)-'sequence_ordinal' ORDER BY x.sequence_ordinal),'[]') FROM(SELECT r.sequence_ordinal,r.name,r.row_ordinal,r.measure
    FROM trading.side_schedule_roots r WHERE(r.catalog_id,r.schedule_id)=(catalog,schedule) AND r.sequence_ordinal>=0)x),
  'ports',(SELECT coalesce(jsonb_agg(to_jsonb(x)-'sequence_ordinal' ORDER BY x.sequence_ordinal),'[]') FROM(SELECT r.sequence_ordinal,r.name,r.slot_role,r.slot_ordinal,r.kind,
    r.unit_catalog_id,r.unit_revision_id,r.unit_code::text unit_code,r.shape_identity
    FROM trading.side_schedule_ports r WHERE(r.catalog_id,r.schedule_id)=(catalog,schedule) AND r.sequence_ordinal>=0)x),
  'grids',(SELECT coalesce(jsonb_agg(to_jsonb(x) ORDER BY x.ordinal),'[]') FROM(SELECT g.ordinal,g.local_key,g.clock_catalog_id,g.clock_revision_id,g.clock_code::text clock_code,g.month,
    g.first_row_ordinal,g.origin::timestamptz origin,g.step_ticks,g.axis_count,g.selection,g.lengths,g.operating_days,g.local_minutes,g.occurrences
    FROM trading.side_schedule_grids g WHERE(g.catalog_id,g.schedule_id)=(catalog,schedule) AND g.ordinal>=0)x))
$$;

-- At most 64 distinct instruments, in the order given. Each instrument's rows are its programs in slot order. The first row
-- in this call to return a schedule that fits one typed page carries its content; an instrument the read refuses for
-- rebooking has one row naming that refusal and no programs.
CREATE FUNCTION security.read_instruments_side_programs(catalog uuid,instruments uuid[],context uuid,as_of timestamptz)
 RETURNS TABLE(instrument_id uuid,refusal text,side_id uuid,schedule_id uuid,slot integer,version text,content bytea,content_digest text,
  schedule_manifest text,family text,economic_identity text,pricing_binding_identity text,schema_version text,generator_version text,schedule jsonb)
 LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE selected uuid;emitted uuid[]=ARRAY[]::uuid[];sides uuid[];schedules uuid[];slots integer[];versions text[];contents bytea[];
 digests text[];manifests text[];families text[];economics text[];pricings text[];schemas text[];generators text[];
BEGIN
 PERFORM security.require_side_schedule_read_scope(catalog,context,as_of);
 IF instruments IS NULL OR cardinality(instruments) NOT BETWEEN 1 AND 64 OR array_position(instruments,NULL) IS NOT NULL
  OR(SELECT count(DISTINCT i) FROM unnest(instruments) i)<>cardinality(instruments)
 THEN RAISE EXCEPTION 'side_schedule_batch';END IF;
 FOREACH selected IN ARRAY instruments LOOP
  BEGIN
   -- The rows are kept only once the instrument's whole read succeeds.
   SELECT array_agg(p.side_id ORDER BY p.ordinality),array_agg(p.schedule_id ORDER BY p.ordinality),array_agg(p.slot ORDER BY p.ordinality),
     array_agg(p.version ORDER BY p.ordinality),array_agg(p.content ORDER BY p.ordinality),array_agg(p.content_digest ORDER BY p.ordinality),
     array_agg(p.schedule_manifest ORDER BY p.ordinality),array_agg(p.family ORDER BY p.ordinality),array_agg(p.economic_identity ORDER BY p.ordinality),
     array_agg(p.pricing_binding_identity ORDER BY p.ordinality),array_agg(p.schema_version ORDER BY p.ordinality),array_agg(p.generator_version ORDER BY p.ordinality)
    INTO sides,schedules,slots,versions,contents,digests,manifests,families,economics,pricings,schemas,generators
    FROM security.read_instrument_side_programs(catalog,selected,context,as_of) WITH ORDINALITY p;
  EXCEPTION WHEN raise_exception THEN
   IF SQLERRM NOT IN('side_schedule_missing','side_schedule_unsupported') THEN RAISE;END IF;
   RETURN QUERY SELECT selected,SQLERRM,NULL::uuid,NULL::uuid,NULL::integer,NULL::text,NULL::bytea,NULL::text,NULL::text,
    NULL::text,NULL::text,NULL::text,NULL::text,NULL::text,NULL::jsonb;
   CONTINUE;
  END;
  RETURN QUERY SELECT selected,NULL::text,p.side,p.schedule,p.slot,p.version,p.content,p.digest,p.manifest,p.family,p.economic,p.pricing,p.schema,p.generator,
    CASE WHEN p.schedule=ANY(emitted) OR EXISTS(SELECT 1 FROM trading.side_schedules h WHERE(h.catalog_id,h.id)=(catalog,p.schedule)
      AND greatest(h.row_count,h.edge_count,h.binding_count,h.root_count,h.port_count,h.grid_count)>1024)
     THEN NULL ELSE trading.side_schedule_content(catalog,p.schedule) END
   FROM unnest(sides,schedules,slots,versions,contents,digests,manifests,families,economics,pricings,schemas,generators)
    WITH ORDINALITY p(side,schedule,slot,version,content,digest,manifest,family,economic,pricing,schema,generator,n) ORDER BY p.n;
  emitted=emitted||coalesce(schedules,ARRAY[]::uuid[]);
 END LOOP;
END$$;

ALTER FUNCTION trading.side_schedule_content(uuid,uuid) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.read_instruments_side_programs(uuid,uuid[],uuid,timestamptz) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION trading.side_schedule_content(uuid,uuid),security.read_instruments_side_programs(uuid,uuid[],uuid,timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.read_instruments_side_programs(uuid,uuid[],uuid,timestamptz) TO openetrm_runtime;
COMMIT;
