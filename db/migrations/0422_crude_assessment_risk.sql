-- D473: qualify retained paired-source samples at the job's pinned context.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);

CREATE FUNCTION risk.crude_assessment_sample_matches(job risk.jobs,selected_revision uuid,sample jsonb) RETURNS boolean
LANGUAGE plpgsql SET search_path=pg_catalog SET jit=off AS $$
DECLARE candidate record;pin uuid=(sample#>>'{observations,0,id}')::uuid;series uuid=(sample#>>'{observations,0,seriesId}')::uuid;
 sample_at timestamptz=(sample->>'at')::timestamptz;
BEGIN
 IF sample#>>'{observations,0,use}' IS DISTINCT FROM 'Variable' THEN RETURN false;END IF;
 FOR candidate IN
  SELECT DISTINCT h.instrument_id,a.schedule_id FROM trading.crude_trade_revisions h
  JOIN risk.job_books book ON(book.catalog_id,book.job_id,book.book_id)=(h.catalog_id,job.id,h.book_id)
  JOIN trading.crude_instruments i ON(i.catalog_id,i.instrument_id,i.profile)=(h.catalog_id,h.instrument_id,'physical_crude_monthly_assessment_v1')
  JOIN trading.instrument_side_schedules a ON(a.catalog_id,a.instrument_id,a.slot)=(h.catalog_id,h.instrument_id,1)
  JOIN trading.side_schedule_rows r ON(r.catalog_id,r.schedule_id,r.operation)=(a.catalog_id,a.schedule_id,'assessment_price')
  CROSS JOIN LATERAL(SELECT CASE WHEN(r.parameters->>'sampleAt')::timestamptz<=job.valuation_at THEN '' ELSE 'forecast_' END prefix) chosen
  JOIN trading.side_schedule_bindings m ON(m.catalog_id,m.schedule_id,m.row_ordinal,m.port,m.kind)=(r.catalog_id,r.schedule_id,r.ordinal,chosen.prefix||'market','contract_price')
  JOIN trading.side_schedule_bindings s ON(s.catalog_id,s.schedule_id,s.row_ordinal,s.port,s.kind)=(r.catalog_id,r.schedule_id,r.ordinal,chosen.prefix||'settlement','settlement_source')
  JOIN market_data.observations o ON(o.catalog_id,o.definition_revision_id,o.id,o.series_id,o.source_code)=(s.source_catalog_id,s.definition_revision_id,pin,series,s.source_code)
  WHERE h.catalog_id=job.catalog_id AND security.ppa_visible_at(h.catalog_id,h.publication_order,h.effective_at,job.context_id,job.valuation_at)
   AND(m.source_catalog_id,m.definition_revision_id,m.curve_code,m.contract_id)=(job.catalog_id,selected_revision,sample->>'sourceCurve',(sample->>'contractId')::uuid)
   AND s.series_id=series AND sample_at=least((r.parameters->>'sampleAt')::timestamptz,job.valuation_at)
   AND(sample->>'freezeObservation')::boolean=((r.parameters->>'sampleAt')::timestamptz=job.valuation_at)
   AND(sample->>'freezeHistorical')::boolean=(sample_at<job.valuation_at)
   AND o.publication_state='final' AND o.role=CASE s.coordinate WHEN 'TraderMark' THEN 'trader_mark' WHEN 'DailySettlement' THEN 'daily_settlement' END
   AND o.observed_at<=sample_at AND security.market_fact_visible(o.catalog_id,o.definition_revision_id,o.id)
   AND CASE WHEN chosen.prefix='' THEN
    o.observed_at=sample_at AND NOT EXISTS(
     SELECT 1 FROM market_data.observations successor WHERE(successor.catalog_id,successor.corrects_id)=(o.catalog_id,o.id)
      AND security.market_fact_visible(successor.catalog_id,successor.definition_revision_id,successor.id)) AND
    1=(SELECT count(*) FROM market_data.observations head
     WHERE(head.catalog_id,head.definition_revision_id,head.series_id,head.source_code,head.role,head.observed_at)=
      (o.catalog_id,o.definition_revision_id,o.series_id,o.source_code,o.role,o.observed_at)
      AND security.market_fact_visible(head.catalog_id,head.definition_revision_id,head.id) AND NOT EXISTS(
       SELECT 1 FROM market_data.observations later WHERE(later.catalog_id,later.corrects_id)=(head.catalog_id,head.id)
        AND security.market_fact_visible(later.catalog_id,later.definition_revision_id,later.id)))
   ELSE
    selected_revision=job.revision_id AND EXISTS(SELECT 1 FROM risk.job_observations p WHERE(p.catalog_id,p.job_id,p.observation_id)=(job.catalog_id,job.id,pin)) OR
    EXISTS(SELECT 1 FROM risk.job_market_observations p WHERE(p.catalog_id,p.job_id,p.revision_id,p.observation_id)=(job.catalog_id,job.id,selected_revision,pin)) END
 LOOP
  PERFORM security.require_side_schedule_read(job.catalog_id,candidate.instrument_id,candidate.schedule_id,job.context_id,job.valuation_at);
  RETURN true;
 END LOOP;
 RETURN false;
END$$;
ALTER FUNCTION risk.crude_assessment_sample_matches(risk.jobs,uuid,jsonb) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION risk.crude_assessment_sample_matches(risk.jobs,uuid,jsonb) FROM PUBLIC;

DO $guard$DECLARE p pg_proc;source text;marker text=$old$ IF jsonb_array_length(sample->'observations')<>1 THEN RAISE EXCEPTION 'risk_graph_input';END IF;$old$;BEGIN
 SELECT * INTO p FROM pg_proc WHERE oid='risk.require_contract_observation_sample(risk.jobs,uuid,jsonb)'::regprocedure;
 IF md5(p.prosrc)<>'d47e03345ab5879652d4ff8ccc6c2623' OR pg_get_userbyid(p.proowner)<>'openetrm_security_owner' OR NOT p.prosecdef
  OR p.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog'] OR
  p.proacl::text[] IS DISTINCT FROM ARRAY['openetrm_security_owner=X/openetrm_security_owner']
 THEN RAISE EXCEPTION 'crude_assessment_upgrade: risk sample helper changed';END IF;
 source=pg_get_functiondef(p.oid);
 IF(length(source)-length(replace(source,marker,'')))/length(marker)<>1 THEN RAISE EXCEPTION 'crude_assessment_upgrade: risk sample guard';END IF;
 EXECUTE replace(source,marker,marker||E'\n IF risk.crude_assessment_sample_matches(job,selected_revision,sample) THEN RETURN;END IF;');
END$guard$;
COMMIT;
