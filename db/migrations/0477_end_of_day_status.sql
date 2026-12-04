-- Current operational status for an explicit business day; only jobs the caller may inspect enter totals.
BEGIN;
SET LOCAL search_path=pg_catalog;
SELECT pg_advisory_xact_lock(730849102);
CREATE FUNCTION automation.end_of_day_authority(catalog uuid) RETURNS timestamptz
 LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE c security.request_contexts;until_at timestamptz;operator_until timestamptz;BEGIN
 c=automation.actor();
 IF NOT security.has_permission('ReadJobs') OR NOT security.market_access(catalog,'ReadMarketData') THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501';END IF;
 until_at=least(c.expires_at,security.authority_until('ReadJobs'),security.authority_until('ReadMarketData'));
 IF security.has_permission('ManageJobs') THEN until_at=least(until_at,security.authority_until('ManageJobs'));END IF;
 SELECT expires_at INTO operator_until FROM automation.installation_operators WHERE principal_id=c.actor_id AND capability='ManageAllJobs' AND expires_at>clock_timestamp();
 IF operator_until IS NOT NULL THEN until_at=least(until_at,operator_until);END IF;
 RETURN until_at;
END$$;
CREATE FUNCTION automation.require_end_of_day_authority(catalog uuid,original_deadline timestamptz) RETURNS void
 LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 IF original_deadline IS NULL OR original_deadline<=clock_timestamp() OR automation.end_of_day_authority(catalog)<=clock_timestamp()
 THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501';END IF;
END$$;
ALTER FUNCTION automation.end_of_day_authority(uuid) OWNER TO openetrm_security_owner;
ALTER FUNCTION automation.require_end_of_day_authority(uuid,timestamptz) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION automation.end_of_day_authority(uuid),automation.require_end_of_day_authority(uuid,timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION automation.require_end_of_day_authority(uuid,timestamptz) TO openetrm_runtime;
CREATE FUNCTION automation.end_of_day_status(catalog uuid,business_day date,page integer) RETURNS jsonb
 LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE s record;v market_data.close_session_versions;cal ref_data.calendars;close market_data.market_closes;
 admitted security.request_contexts;manages boolean;operates boolean;manage_until timestamptz;operator_until timestamptz;
 rows jsonb='[]';enrollments jsonb;tasks jsonb;exceptions jsonb;issues integer;deadline timestamptz;due timestamptz;open boolean;close_state text;configuration_state text;processing text;
 observed timestamptz=clock_timestamp();total integer;BEGIN
 -- Freeze management scope before reading rows. A grant activating mid-read cannot widen this report.
 admitted=automation.actor();manages=security.has_permission('ManageJobs');operates=automation.operator('ManageAllJobs');
 IF manages THEN
  manage_until=security.authority_until('ManageJobs');
  IF manage_until IS NULL OR manage_until<=clock_timestamp() THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501';END IF;
 END IF;
 IF operates THEN
  SELECT expires_at INTO operator_until FROM automation.installation_operators WHERE principal_id=admitted.actor_id AND capability='ManageAllJobs';
  IF operator_until IS NULL OR operator_until<=clock_timestamp() THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501';END IF;
 END IF;
 deadline=least(automation.end_of_day_authority(catalog),manage_until,operator_until);
 IF NOT security.has_permission('ReadJobs') OR NOT security.market_access(catalog,'ReadMarketData')
 THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501';END IF;
 IF business_day IS NULL OR NOT isfinite(business_day) OR business_day<'0001-01-01' OR business_day>='9999-12-31'
  OR page IS NULL OR page NOT BETWEEN 0 AND 10000 THEN RAISE EXCEPTION 'job_input';END IF;
 -- This endpoint reports current operations, regardless of the financial header selection.
 IF EXISTS(SELECT 1 FROM security.request_contexts q WHERE q.runtime_login=session_user AND q.backend_pid=pg_backend_pid()
  AND q.transaction_id=pg_current_xact_id_if_assigned() AND q.market_context_id IS NOT NULL)
 THEN RAISE EXCEPTION 'historical_read_only';END IF;
 SELECT count(*) INTO total FROM market_data.close_sessions WHERE catalog_id=catalog;
 FOR s IN SELECT * FROM market_data.close_sessions WHERE catalog_id=catalog ORDER BY code LIMIT 50 OFFSET page*50 LOOP
  v=NULL;cal=NULL;close=NULL;due=NULL;open=NULL;
  SELECT * INTO v FROM market_data.close_session_versions x WHERE(x.catalog_id,x.code,x.state)=(catalog,s.code,'published')
   AND x.effective_from<=business_day AND business_day<x.effective_to ORDER BY x.effective_from DESC LIMIT 1;
  close_state='configuration_missing';
  IF v.version IS NOT NULL THEN
   SELECT * INTO cal FROM ref_data.calendars c WHERE(c.catalog_id,c.revision_id,c.code)=(v.reference_catalog_id,v.reference_revision_id,v.calendar_code);
   IF security.reference_access(v.reference_catalog_id,'ReadMarketData') AND cal.coverage_from<=business_day AND business_day<cal.coverage_to THEN
    SELECT d.is_business_day INTO open FROM ref_data.calendar_days d
     WHERE(d.catalog_id,d.revision_id,d.calendar_code,d.business_date)=(cal.catalog_id,cal.revision_id,cal.code,business_day);
    open=coalesce(open,(cal.weekend_mask&(1<<(extract(isodow FROM business_day)::integer-1)))=0);
    IF NOT open THEN close_state='calendar_closed';
    ELSE
     BEGIN due=security.close_session_instant(catalog,s.code,v.version,business_day);
      close_state=CASE WHEN due<=observed THEN 'missing' ELSE 'upcoming' END;
     EXCEPTION WHEN SQLSTATE 'P0001' THEN close_state='clock_unavailable';END;

    END IF;
   END IF;
  END IF;
  configuration_state=CASE WHEN close_state IN('missing','upcoming') THEN 'scheduled' ELSE close_state END;
  -- A recorded fact is independent of later configuration. A hidden head never revives an older close.
  SELECT * INTO close FROM market_data.market_closes c WHERE(c.catalog_id,c.id)=(catalog,security.close_in_force(catalog,s.code,business_day));
  IF close.id IS NOT NULL THEN
   IF security.market_close_visible(catalog,close.id) THEN close_state='recorded';due=close.at;
   ELSE close_state='close_unavailable';close=NULL;END IF;
  END IF;
  SELECT coalesce(jsonb_agg(jsonb_build_object('jobId',j.id,'name',j.name,'state',j.state,'actions',automation.close_sweep_source(e.profile_id)->'actions',
    'scanned',close.id IS NOT NULL AND EXISTS(SELECT 1 FROM automation.close_sweep_scan_results proof
      JOIN automation.runs scanned_run ON scanned_run.id=proof.run_id WHERE proof.profile_id=e.profile_id AND proof.close_id=close.id
       AND scanned_run.state='succeeded') AND g.swept_order>=close.publication_order,'dispatch',automation.description(j)->'dispatch') ORDER BY j.name,j.id),'[]')
   INTO enrollments FROM automation.close_sweep_enrollments e JOIN automation.jobs j ON(j.id,j.lifecycle_profile_id)=(e.job_id,e.profile_id)
    JOIN automation.close_sweep_progress g ON g.profile_id=e.profile_id
   WHERE e.catalog_id=catalog AND e.session_code=s.code AND e.from_day<=business_day AND business_day<e.to_day
    AND (operates OR ((j.tenant_id,j.workspace_id)=(admitted.tenant_id,admitted.workspace_id) AND (j.owner_id=admitted.actor_id OR manages)))
    AND automation.can_view(j.tenant_id,j.workspace_id,j.owner_id);
  SELECT coalesce(jsonb_agg(jsonb_build_object('jobId',j.id,'name',j.name,'state',j.state,'action',(SELECT p.action FROM automation.lifecycle_profiles p WHERE p.id=j.lifecycle_profile_id),
    'outcome',CASE WHEN j.state='completed' THEN latest.mode END,'error',attempt.error_code,'dispatch',automation.description(j)->'dispatch') ORDER BY j.name,j.id),'[]')
   INTO tasks FROM automation.jobs j
    LEFT JOIN LATERAL(SELECT r.error_code FROM automation.runs r WHERE r.job_id=j.id ORDER BY r.started_at DESC,r.id LIMIT 1)attempt ON true
    LEFT JOIN LATERAL(SELECT result.mode FROM automation.lifecycle_results result JOIN automation.runs r ON r.id=result.run_id
     WHERE r.job_id=j.id ORDER BY result.recorded_at DESC,r.id LIMIT 1)latest ON true
   WHERE (operates OR ((j.tenant_id,j.workspace_id)=(admitted.tenant_id,admitted.workspace_id) AND (j.owner_id=admitted.actor_id OR manages)))
    AND automation.can_view(j.tenant_id,j.workspace_id,j.owner_id) AND j.id IN(
    SELECT x.job_id FROM automation.close_sweep_children x WHERE x.catalog_id=catalog AND x.close_id=close.id
    UNION
    SELECT d.job_id FROM automation.close_sweep_dispatch_results d JOIN automation.close_sweep_assessments a
     ON(a.run_id,a.action,a.trade_id,a.binding_id,a.occurrence_id)=(d.run_id,d.action,d.trade_id,d.binding_id,d.occurrence_id)
     WHERE a.catalog_id=catalog AND a.close_id=close.id AND d.job_id IS NOT NULL);
  -- Count only the latest assessment of each occurrence across visible enrollments; repeated pages do not multiply issues.
  SELECT coalesce(jsonb_agg(jsonb_build_object('action',x.action,'state',x.state,'reason',x.reason)),'[]') INTO exceptions
   FROM(SELECT DISTINCT ON(a.trade_id,a.binding_id,a.action,a.occurrence_id) a.action,a.trade_id,a.state,d.reason,d.state dispatch_state
    FROM automation.close_sweep_assessments a JOIN automation.close_sweep_enrollments e ON e.profile_id=a.profile_id
     JOIN automation.jobs j ON(j.id,j.lifecycle_profile_id)=(e.job_id,e.profile_id) JOIN automation.runs r ON r.id=a.run_id
     LEFT JOIN automation.close_sweep_dispatch_results d ON(d.run_id,d.action,d.trade_id,d.binding_id,d.occurrence_id)=
      (a.run_id,a.action,a.trade_id,a.binding_id,a.occurrence_id)
    WHERE a.catalog_id=catalog AND a.close_id=close.id
     AND (operates OR ((j.tenant_id,j.workspace_id)=(admitted.tenant_id,admitted.workspace_id) AND (j.owner_id=admitted.actor_id OR manages)))
     AND automation.can_view(j.tenant_id,j.workspace_id,j.owner_id)
    ORDER BY a.trade_id,a.binding_id,a.action,a.occurrence_id,r.started_at DESC,r.id DESC)x
   WHERE x.state<>'ready' OR x.dispatch_state IN('refused','deferred');
  issues=jsonb_array_length(exceptions);
  processing=CASE WHEN close_state='calendar_closed' THEN 'calendar_closed'
   WHEN jsonb_array_length(enrollments)=0 THEN 'not_enrolled'
   WHEN close_state<>'recorded' THEN 'awaiting_close'
   WHEN issues>0 OR EXISTS(SELECT 1 FROM jsonb_array_elements(tasks||enrollments)x WHERE x->>'state' IN('blocked','expired','cancelled','paused') OR x->'dispatch'<>'null'::jsonb) THEN 'attention'
   WHEN EXISTS(SELECT 1 FROM jsonb_array_elements(tasks)x WHERE x->>'outcome' IN('review','manual')) THEN 'review_required'
   WHEN EXISTS(SELECT 1 FROM jsonb_array_elements(enrollments)x WHERE x->>'scanned'='false')
     OR EXISTS(SELECT 1 FROM jsonb_array_elements(tasks)x WHERE x->>'state' NOT IN('completed')) THEN 'pending'
   ELSE 'assessed' END;
  rows=rows||jsonb_build_array(jsonb_build_object('session',s.code,'name',s.name,'businessDate',business_day,'dueAt',due,'closeId',close.id,
   'closeState',close_state,'configurationState',configuration_state,'processingState',processing,'issues',issues,'exceptions',exceptions,'enrollments',enrollments,'tasks',tasks));
 END LOOP;
 PERFORM automation.require_end_of_day_authority(catalog,deadline);
 RETURN jsonb_build_object('authorityUntil',deadline,'observedAt',observed,'businessDate',business_day,'scope','Jobs visible to you','page',page,'pageSize',50,'total',total,'rows',rows,
  'registeredSchedulers',(SELECT count(*) FROM automation.pilot_runtime_logins l JOIN automation.workers w ON w.login=l.worker_login
   WHERE l.catalog_id=catalog AND(w.tenant_id,w.workspace_id)=((automation.actor()).tenant_id,(automation.actor()).workspace_id)),
  'totals',jsonb_build_object('sessions',jsonb_array_length(rows),
   'recorded',(SELECT count(*) FROM jsonb_array_elements(rows)x WHERE x->>'closeState'='recorded'),
   'missing',(SELECT count(*) FROM jsonb_array_elements(rows)x WHERE x->>'closeState'='missing'),
   'attention',(SELECT count(*) FROM jsonb_array_elements(rows)x WHERE x->>'processingState'='attention'),
   'review',(SELECT count(*) FROM jsonb_array_elements(rows)x WHERE x->>'processingState'='review_required'),
   'notEnrolled',(SELECT count(*) FROM jsonb_array_elements(rows)x WHERE x->>'processingState'='not_enrolled')));
END$$;
ALTER FUNCTION automation.end_of_day_status(uuid,date,integer) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION automation.end_of_day_status(uuid,date,integer) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION automation.end_of_day_status(uuid,date,integer) TO openetrm_runtime;
COMMIT;
