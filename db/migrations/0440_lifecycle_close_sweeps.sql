-- Close-triggered lifecycle sweeps (D493). An enrollment polls one close session and dispatches the due
-- futures margin, option expiry and swap determination occurrences of its books at each close in force as
-- one-off children under each trade's saved policy. Jobs and runs remain the execution owner.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;
DO $guard$ DECLARE f record;p pg_proc;BEGIN
 FOR f IN SELECT * FROM(VALUES
 ('automation.lifecycle_permissions(uuid)','12a929face40c515a2e54ba140d6b4a6996fe6d5e853d9c89596431692a5f979','{openetrm_security_owner=X/openetrm_security_owner}','s'),
 ('automation.require_gas_billing_job_family()','b1507e06b0627080aabab1491ebcfd11135fb1c45096920182ab728442c44626','{openetrm_security_owner=X/openetrm_security_owner}','v'),
 ('automation.gas_billing_discovery_context()','c220e15c41a5cb9d8bd8bfeaab931d7a980ac185fc159d8455c68eb1002e320d','{openetrm_security_owner=X/openetrm_security_owner}','v'),
 ('automation.lock_gas_billing_owner()','ad22bee722ea097010d01d0f69ef9af50cfb16d84db81ca4630a595bb69d6b25','{openetrm_security_owner=X/openetrm_security_owner}','v'),
 ('automation.require_lifecycle_settings(automation.lifecycle_profiles)','c7305d36129331421506ff1398e86fb568c6fe4c7e9b92d572de4e41db413245','{openetrm_security_owner=X/openetrm_security_owner}','v'),
 ('automation.lifecycle_definition(automation.lifecycle_profiles)','3ca1d97bd960f8d624ebf703ecc37826aa053751b07a822458eb21c2ba01305c','{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner}','s'),
 ('automation.admit_occurrence_inputs()','30201c6219d4130e423454395d3288595eb48446e1fc98e3c3baeadd54fdd82f','{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner}','v'),
 ('automation.capture_lifecycle_source()','745b2aef95678fa8b9aa601be2ab6195c082fd34a46b7831a4019b11e5be3740','{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner}','v'),
 ('automation.require_lifecycle_action_scope(uuid,text,jsonb,boolean)','ddafc12525b01c697a484a7607eef85bc9ce5222e9924c918b5a503bf91b6c82','{openetrm_security_owner=X/openetrm_security_owner}','v'),
 ('automation.publish_lifecycle_result(text,jsonb,jsonb)','5c6bc3ea24800167cf9f16478879cf3434f326b2fa98e9f24f9c2efaf7f37ab8','{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner}','v'),
 ('automation.finish_lifecycle_result()','23acff5b9fb5badcc164bcd30e699664c446c60f07772ae6481f1f31eda1db9b','{openetrm_security_owner=X/openetrm_security_owner}','v'),
 ('automation.create_lifecycle_job_scoped(uuid,jsonb,uuid)','0045433031ef15bbfdc0e35d7ac1139af2665e715cd4afc984f7e2db46e1699f','{openetrm_security_owner=X/openetrm_security_owner}','v'),
 ('security.trading_access(uuid,text)','20a95fcf56bc9470f579ae1ff19a7088695082ea3e557f40c9c505ee7b3a6d63','{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner,openetrm_risk_worker=X/openetrm_security_owner}','v'),
 ('automation.lifecycle_job_result(uuid)','2d121caca467cd32a895d7111f82d5328f71b29543a5858ead71457e350643d2','{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner}','v'))v(signature,digest,acl,volatility) LOOP
  SELECT * INTO STRICT p FROM pg_proc WHERE oid=f.signature::regprocedure;
  IF encode(sha256(convert_to(pg_get_functiondef(p.oid),'UTF8')),'hex')<>f.digest OR p.proowner<>'openetrm_security_owner'::regrole
   OR p.proacl::text IS DISTINCT FROM f.acl OR NOT p.prosecdef OR p.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog']
   OR p.proisstrict OR p.proleakproof OR p.provolatile<>f.volatility OR p.proparallel<>'u'
  THEN RAISE EXCEPTION 'close_sweep_upgrade: unexpected helper %',p.oid::regprocedure;END IF;
 END LOOP;
END$guard$;
DO $guard$ BEGIN IF NOT EXISTS(SELECT 1 FROM pg_constraint WHERE conrelid='automation.lifecycle_profiles'::regclass AND conname='lifecycle_profiles_check' AND encode(sha256(convert_to(pg_get_constraintdef(oid),'UTF8')),'hex')='e3a27bd9cd59958f1bb469390e9faf957efbc961ca8425980ffba1e996fb49d0') THEN RAISE EXCEPTION 'close_sweep_upgrade: unexpected lifecycle profile shape';END IF;END$guard$;

CREATE TABLE automation.close_sweep_enrollments(
 id uuid NOT NULL,revision integer NOT NULL CHECK(revision>0),profile_id uuid NOT NULL UNIQUE,catalog_id uuid NOT NULL,job_id uuid NOT NULL,
 session_code ref_data.code NOT NULL,from_day date NOT NULL,to_day date NOT NULL,
 CHECK(isfinite(from_day) AND isfinite(to_day) AND from_day<to_day AND to_day-from_day<=366),
 futures boolean NOT NULL,options boolean NOT NULL,swaps boolean NOT NULL,CHECK(futures OR options OR swaps),
 -- Whether children whose margin policy delivers physically may be dispatched; they need gas holdings authority.
 physical_delivery boolean NOT NULL,
 futures_policy_id uuid,futures_policy_revision integer,
 CHECK(futures=(futures_policy_id IS NOT NULL) AND(futures_policy_id IS NULL)=(futures_policy_revision IS NULL)),
 swap_due_policy text CHECK(swap_due_policy='swap_period_ended_by_close_business_day_v1'),CHECK(swaps=(swap_due_policy IS NOT NULL)),
 discovery_policy text NOT NULL CHECK(discovery_policy='lifecycle_close_sweep_v1'),
 page_limit integer NOT NULL CHECK(page_limit BETWEEN 1 AND 8),dispatch_limit integer NOT NULL CHECK(dispatch_limit BETWEEN 1 AND page_limit),
 child_timeout_seconds integer NOT NULL CHECK(child_timeout_seconds BETWEEN 1 AND 30),
 child_maximum_attempts integer NOT NULL CHECK(child_maximum_attempts BETWEEN 1 AND 3),
 PRIMARY KEY(id,revision),UNIQUE(profile_id,catalog_id),
 FOREIGN KEY(profile_id,catalog_id) REFERENCES automation.lifecycle_profiles(id,catalog_id),
 FOREIGN KEY(catalog_id,session_code) REFERENCES market_data.close_sessions(catalog_id,code),
 FOREIGN KEY(catalog_id,futures_policy_id,futures_policy_revision) REFERENCES lifecycle.action_policies(catalog_id,id,revision),
 FOREIGN KEY(job_id) REFERENCES automation.jobs(id) DEFERRABLE INITIALLY DEFERRED);
CREATE TABLE automation.close_sweep_books(
 profile_id uuid NOT NULL,catalog_id uuid NOT NULL,book_id uuid NOT NULL,PRIMARY KEY(profile_id,book_id),
 FOREIGN KEY(profile_id,catalog_id) REFERENCES automation.close_sweep_enrollments(profile_id,catalog_id),
 FOREIGN KEY(catalog_id,book_id) REFERENCES trading.books(catalog_id,id));
-- The publication order of the last close fully swept, the close in progress and the page cursor inside it.
CREATE TABLE automation.close_sweep_progress(
 profile_id uuid PRIMARY KEY,catalog_id uuid NOT NULL,swept_order integer NOT NULL DEFAULT 0 CHECK(swept_order>=0),close_id uuid,
 after_action text,after_trade_id uuid,after_binding_id uuid,after_occurrence_id uuid,
 FOREIGN KEY(profile_id,catalog_id) REFERENCES automation.close_sweep_enrollments(profile_id,catalog_id),
 FOREIGN KEY(catalog_id,close_id) REFERENCES market_data.market_closes(catalog_id,id),
 CHECK(num_nonnulls(after_action,after_trade_id,after_binding_id,after_occurrence_id) IN(0,4) AND(after_action IS NULL OR close_id IS NOT NULL)));
-- Every candidate a page considered, with the exact child definition SQL derived for a ready one.
CREATE TABLE automation.close_sweep_assessments(
 run_id uuid NOT NULL REFERENCES automation.runs(id),profile_id uuid NOT NULL,catalog_id uuid NOT NULL,close_id uuid NOT NULL,
 action text NOT NULL CHECK(action IN('futures.margin','option.expiry','swap.determine')),
 trade_id uuid NOT NULL,binding_id uuid NOT NULL,occurrence_id uuid NOT NULL,
 state text NOT NULL CHECK(state IN('ready','configuration_required','physical_delivery_excluded')),definition jsonb,
 CHECK((state='ready')=(jsonb_typeof(definition)='object')),
 PRIMARY KEY(run_id,action,trade_id,binding_id,occurrence_id),
 FOREIGN KEY(profile_id,catalog_id) REFERENCES automation.close_sweep_enrollments(profile_id,catalog_id),
 FOREIGN KEY(catalog_id,close_id) REFERENCES market_data.market_closes(catalog_id,id));
CREATE TABLE automation.close_sweep_dispatch_results(
 run_id uuid NOT NULL,action text NOT NULL,trade_id uuid NOT NULL,binding_id uuid NOT NULL,occurrence_id uuid NOT NULL,
 state text NOT NULL CHECK(state IN('queued','existing_job','deferred','refused')),reason text CHECK(length(reason) BETWEEN 1 AND 128),
 job_id uuid REFERENCES automation.jobs(id),PRIMARY KEY(run_id,action,trade_id,binding_id,occurrence_id),
 FOREIGN KEY(run_id,action,trade_id,binding_id,occurrence_id) REFERENCES automation.close_sweep_assessments(run_id,action,trade_id,binding_id,occurrence_id),
 CHECK((state IN('queued','existing_job'))=(job_id IS NOT NULL)),CHECK((state IN('deferred','refused'))=(reason IS NOT NULL)));
-- One child per enrollment, close and occurrence: a replacement close is a new close and may dispatch again.
CREATE TABLE automation.close_sweep_children(
 job_id uuid PRIMARY KEY REFERENCES automation.jobs(id),profile_id uuid NOT NULL,catalog_id uuid NOT NULL,close_id uuid NOT NULL,
 run_id uuid NOT NULL,action text NOT NULL,trade_id uuid NOT NULL,binding_id uuid NOT NULL,occurrence_id uuid NOT NULL,
 UNIQUE(profile_id,close_id,action,trade_id,binding_id,occurrence_id),
 FOREIGN KEY(run_id,action,trade_id,binding_id,occurrence_id) REFERENCES automation.close_sweep_assessments(run_id,action,trade_id,binding_id,occurrence_id),
 FOREIGN KEY(profile_id,catalog_id) REFERENCES automation.close_sweep_enrollments(profile_id,catalog_id),
 FOREIGN KEY(catalog_id,close_id) REFERENCES market_data.market_closes(catalog_id,id));
CREATE TABLE automation.close_sweep_scan_results(
 run_id uuid PRIMARY KEY REFERENCES automation.runs(id),profile_id uuid NOT NULL,catalog_id uuid NOT NULL,close_id uuid,
 items integer NOT NULL CHECK(items BETWEEN 0 AND 8),dispatched integer NOT NULL CHECK(dispatched BETWEEN 0 AND items),
 backpressure boolean NOT NULL,more boolean NOT NULL,recorded_at ref_data.instant NOT NULL,
 FOREIGN KEY(profile_id,catalog_id) REFERENCES automation.close_sweep_enrollments(profile_id,catalog_id),
 FOREIGN KEY(catalog_id,close_id) REFERENCES market_data.market_closes(catalog_id,id),
 CHECK(close_id IS NOT NULL OR(items=0 AND NOT backpressure)));
DO $$DECLARE t text;BEGIN
 FOREACH t IN ARRAY ARRAY['close_sweep_enrollments','close_sweep_books','close_sweep_progress','close_sweep_assessments',
  'close_sweep_dispatch_results','close_sweep_children','close_sweep_scan_results'] LOOP
  EXECUTE format('ALTER TABLE automation.%I OWNER TO openetrm_security_owner',t);
  EXECUTE format('ALTER TABLE automation.%I ENABLE ROW LEVEL SECURITY',t);
  EXECUTE format('ALTER TABLE automation.%I FORCE ROW LEVEL SECURITY',t);
  EXECUTE format('CREATE POLICY owner_access ON automation.%I TO openetrm_security_owner USING(true) WITH CHECK(true)',t);
  IF t<>'close_sweep_progress' THEN
   EXECUTE format('CREATE TRIGGER immutable_record BEFORE UPDATE OR DELETE ON automation.%I FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt()',t);
  END IF;
 END LOOP;
END$$;

CREATE FUNCTION automation.close_sweep_source(profile uuid) RETURNS jsonb
 LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT jsonb_build_object('session',e.session_code,'from',e.from_day,'to',e.to_day,
  'bookIds',(SELECT jsonb_agg(b.book_id ORDER BY b.book_id) FROM automation.close_sweep_books b WHERE b.profile_id=e.profile_id),
  'actions',to_jsonb(array_remove(ARRAY[CASE WHEN e.futures THEN 'futures.margin' END,CASE WHEN e.options THEN 'option.expiry' END,
   CASE WHEN e.swaps THEN 'swap.determine' END],NULL)),
  'futuresPolicyId',e.futures_policy_id,'futuresPolicyRevision',e.futures_policy_revision,'swapDuePolicy',e.swap_due_policy,'physicalDelivery',e.physical_delivery,
  'discoveryPolicy',e.discovery_policy,'knowledgePolicy',p.knowledge_policy,'pageLimit',e.page_limit,'dispatchLimit',e.dispatch_limit,
  'childTimeoutSeconds',e.child_timeout_seconds,'childMaximumAttempts',e.child_maximum_attempts)
 FROM automation.close_sweep_enrollments e JOIN automation.lifecycle_profiles p ON p.id=e.profile_id WHERE e.profile_id=profile
$$;
CREATE FUNCTION automation.require_close_sweep_enrollment(p automation.lifecycle_profiles) RETURNS void
 LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE e automation.close_sweep_enrollments;BEGIN
 SELECT * INTO e FROM automation.close_sweep_enrollments WHERE profile_id=p.id;
 IF e.profile_id IS NULL OR e.revision IS DISTINCT FROM(SELECT max(revision) FROM automation.close_sweep_enrollments old WHERE old.id=e.id)
  OR e.futures AND(e.futures_policy_revision IS DISTINCT FROM(SELECT max(revision) FROM lifecycle.action_policies a WHERE(a.catalog_id,a.id)=(p.catalog_id,e.futures_policy_id))
   OR NOT EXISTS(SELECT 1 FROM lifecycle.action_policies a WHERE(a.catalog_id,a.id,a.revision,a.action)=(p.catalog_id,e.futures_policy_id,e.futures_policy_revision,'futures.margin')))
 THEN RAISE EXCEPTION 'lifecycle_schedule_settings';END IF;
END$$;

-- The close a page works on: the one in progress while it is still in force, else the oldest close in force for
-- the session and window recorded after the last close fully swept. A replaced close is left; its replacement is later.
CREATE FUNCTION automation.close_sweep_close(profile uuid) RETURNS market_data.market_closes
 LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT c.* FROM automation.close_sweep_progress g JOIN automation.close_sweep_enrollments e ON e.profile_id=g.profile_id
 JOIN market_data.market_closes c ON c.catalog_id=e.catalog_id
 WHERE g.profile_id=profile AND security.market_close_visible(c.catalog_id,c.id)
  AND c.id=security.close_in_force(c.catalog_id,c.session_code,c.business_date)
  AND(c.id=g.close_id OR c.session_code=e.session_code AND c.business_date>=e.from_day AND c.business_date<e.to_day AND c.publication_order>g.swept_order)
 ORDER BY c.id=g.close_id DESC,c.publication_order LIMIT 1
$$;

-- Due occurrences of the enrolled books at a close that have no native outcome yet, in one fixed order, after an
-- optional cursor. Trades are read at the run's admitted context and the close instant. A ready candidate carries
-- the exact child definition; the child's own admission and execution recheck it.
CREATE FUNCTION automation.close_sweep_candidates(e automation.close_sweep_enrollments,books uuid[],anchor market_data.market_closes,context uuid,
 after_action text,after_trade uuid,after_binding uuid,after_occurrence uuid)
 RETURNS TABLE(action text,trade_id uuid,binding_id uuid,occurrence_id uuid,state text,definition jsonb)
 LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog AS $$
 WITH due AS(
  SELECT 'futures.margin'::text action,a.trade_id,a.binding_id,o.id occurrence_id,
   CASE WHEN NOT e.physical_delivery AND m.delivery_profile_id IS NOT NULL THEN 'physical_delivery_excluded' ELSE 'ready' END state,
   jsonb_build_object('target',jsonb_build_object('handler','futures','scopeId',a.trade_id,'bindingId',a.binding_id),'action','futures.margin',
    'occurrenceId',o.id,'policyId',e.futures_policy_id,'policyRevision',e.futures_policy_revision,
    'settings',jsonb_build_object('tradeRevision',head.revision,'optionProfileRevision',NULL,'swapProfileId',NULL,'swapProfileRevision',NULL,
     'marginPolicyId',a.policy_id,'marginPolicyRevision',a.policy_revision)) definition
  FROM settlement_data.futures_margin_adoptions a
  JOIN LATERAL(SELECT r.* FROM trading.trade_revisions r WHERE(r.catalog_id,r.trade_id)=(a.catalog_id,a.trade_id)
   AND security.ppa_visible_at(r.catalog_id,r.publication_order,r.effective_at,context,anchor.at) ORDER BY r.revision DESC LIMIT 1) head ON head.binding_id=a.binding_id
  JOIN settlement_data.futures_margin_policies m ON(m.catalog_id,m.id,m.revision)=(a.catalog_id,a.policy_id,a.policy_revision)
  JOIN trading.trade_revisions origin ON(origin.catalog_id,origin.trade_id,origin.revision)=(a.catalog_id,a.trade_id,a.origin_revision)
  -- The margin journal determines only occurrences after execution, or at it when the policy includes the opening.
  JOIN settlement_data.futures_margin_policy_occurrences o ON(o.catalog_id,o.policy_id,o.policy_revision)=(a.catalog_id,a.policy_id,a.policy_revision) AND o.at<=anchor.at
   AND(o.at>origin.execution_at OR o.at=origin.execution_at AND m.opening='include_opening_instant')
  WHERE e.futures AND a.catalog_id=e.catalog_id AND head.book_id=ANY(books)
   AND NOT EXISTS(SELECT 1 FROM settlement_data.futures_margin_determinations d
    WHERE(d.catalog_id,d.trade_id,d.binding_id,d.occurrence_id)=(a.catalog_id,a.trade_id,a.binding_id,o.id))
 UNION ALL
  SELECT 'option.expiry',r.trade_id,r.option_instrument_id,r.trade_id,
   CASE WHEN profile.revision IS NULL THEN 'configuration_required'
    WHEN NOT e.physical_delivery AND EXISTS(SELECT 1 FROM settlement_data.futures_margin_policies m
     WHERE(m.catalog_id,m.id,m.revision)=(profile.catalog_id,profile.margin_policy_id,profile.margin_policy_revision) AND m.delivery_profile_id IS NOT NULL)
     THEN 'physical_delivery_excluded' ELSE 'ready' END,
   CASE WHEN profile.revision IS NOT NULL THEN jsonb_build_object('target',jsonb_build_object('handler','listed_option','scopeId',r.trade_id,'bindingId',r.option_instrument_id),
    'action','option.expiry','occurrenceId',r.trade_id,'policyId',profile.policy_id,'policyRevision',profile.policy_revision,
    'settings',jsonb_build_object('tradeRevision',profile.option_revision,'optionProfileRevision',profile.revision,'swapProfileId',NULL,'swapProfileRevision',NULL,
     'marginPolicyId',profile.margin_policy_id,'marginPolicyRevision',profile.margin_policy_revision)) END
  FROM(SELECT DISTINCT ON(x.trade_id) x.* FROM trading.futures_option_trade_revisions x WHERE x.catalog_id=e.catalog_id
   AND security.ppa_visible_at(x.catalog_id,x.publication_order,x.effective_at,context,anchor.at) ORDER BY x.trade_id,x.revision DESC) r
  JOIN market_data.contracts c ON(c.catalog_id,c.revision_id,c.id)=(r.catalog_id,r.definition_revision_id,r.contract_id)
  LEFT JOIN LATERAL(SELECT s.* FROM lifecycle.option_profiles s WHERE(s.catalog_id,s.trade_id,s.action)=(r.catalog_id,r.trade_id,'option.expiry')
   ORDER BY s.revision DESC LIMIT 1) profile ON true
  WHERE e.options AND r.book_id=ANY(books) AND c.expiry_at<=anchor.at
   -- An expiry is recorded once; a holding whose lots are all exercised or assigned has none to expire.
   AND NOT EXISTS(SELECT 1 FROM trading.futures_option_events x WHERE(x.catalog_id,x.trade_id,x.kind)=(r.catalog_id,r.trade_id,'expiry'))
   AND(SELECT x.remaining_lots FROM trading.futures_option_events x WHERE(x.catalog_id,x.trade_id)=(r.catalog_id,r.trade_id) AND x.lots IS NOT NULL
    ORDER BY x.publication_order DESC,x.id DESC LIMIT 1) IS DISTINCT FROM 0
 UNION ALL
  SELECT 'swap.determine',s.trade_id,origin.binding_id,terms.child,
   'ready',
   jsonb_build_object('target',jsonb_build_object('handler','financial_swap','scopeId',s.trade_id,'bindingId',origin.binding_id),'action','swap.determine',
    'occurrenceId',terms.child,'policyId',s.policy_id,'policyRevision',s.policy_revision,
    'settings',jsonb_build_object('tradeRevision',s.origin_revision,'optionProfileRevision',NULL,'swapProfileId',s.id,'swapProfileRevision',s.revision,
     'marginPolicyId',NULL,'marginPolicyRevision',NULL))
  FROM lifecycle.swap_profiles s
  JOIN trading.swap_trade_revisions origin ON(origin.catalog_id,origin.trade_id,origin.revision)=(s.catalog_id,s.trade_id,s.origin_revision)
  JOIN LATERAL(SELECT r.* FROM trading.swap_trade_revisions r WHERE(r.catalog_id,r.trade_id)=(s.catalog_id,s.trade_id)
   AND security.ppa_visible_at(r.catalog_id,r.publication_order,r.effective_at,context,anchor.at) ORDER BY r.revision DESC LIMIT 1) head ON true
  CROSS JOIN LATERAL settlement_data.swap_payment_terms(s.catalog_id,origin.instrument_id,origin.quantity,s.membership_ordinal,s.delivery_from,s.delivery_to) terms
  WHERE e.swaps AND e.swap_due_policy='swap_period_ended_by_close_business_day_v1' AND s.catalog_id=e.catalog_id AND s.action='swap.determine'
   AND s.delivery_to<=anchor.business_date AND head.book_id=ANY(books) AND terms.child IS NOT NULL
   AND s.revision=(SELECT max(latest.revision) FROM lifecycle.swap_profiles latest WHERE(latest.catalog_id,latest.id)=(s.catalog_id,s.id))
   -- A determined period's native occurrence is keyed by trade, membership and period.
   AND NOT EXISTS(SELECT 1 FROM settlement_data.swap_occurrences so JOIN settlement_data.swap_determinations d ON(d.catalog_id,d.occurrence_id,d.trade_id)=(so.catalog_id,so.id,so.trade_id)
    WHERE(so.catalog_id,so.trade_id,so.membership_ordinal,so.delivery_from,so.delivery_to)=(s.catalog_id,s.trade_id,s.membership_ordinal,s.delivery_from,s.delivery_to)))
 SELECT due.action,due.trade_id,due.binding_id,due.occurrence_id,due.state,CASE WHEN due.state='ready' THEN due.definition END FROM due
 WHERE after_action IS NULL OR(due.action,due.trade_id::text,due.binding_id::text,due.occurrence_id::text)>(after_action,after_trade::text,after_binding::text,after_occurrence::text)
 ORDER BY due.action,due.trade_id::text,due.binding_id::text,due.occurrence_id::text
$$;

CREATE FUNCTION automation.close_sweep_scan_outcome(result automation.close_sweep_scan_results) RETURNS jsonb
 LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT jsonb_build_object('runId',result.run_id,'closeId',result.close_id,'items',result.items,'dispatched',result.dispatched,
  'backpressure',result.backpressure,'more',result.more,
  'dispatch',(SELECT coalesce(jsonb_agg(jsonb_build_object('action',a.action,'tradeId',a.trade_id,'bindingId',a.binding_id,'occurrenceId',a.occurrence_id,
    'assessment',a.state,'state',d.state,'reason',d.reason,'jobId',d.job_id) ORDER BY a.action,a.trade_id::text,a.binding_id::text,a.occurrence_id::text),'[]'::jsonb)
   FROM automation.close_sweep_assessments a LEFT JOIN automation.close_sweep_dispatch_results d USING(run_id,action,trade_id,binding_id,occurrence_id)
   WHERE a.run_id=result.run_id))
$$;
CREATE FUNCTION automation.require_close_sweep_scan_result(run uuid,outcome jsonb) RETURNS void
 LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE result automation.close_sweep_scan_results;BEGIN
 SELECT * INTO result FROM automation.close_sweep_scan_results WHERE run_id=run;
 IF result.run_id IS NULL OR outcome IS DISTINCT FROM automation.close_sweep_scan_outcome(result) THEN RAISE EXCEPTION 'lifecycle_schedule_result';END IF;
END$$;

-- A child admitted under a sweep run must be the exact ready assessment of that run's close.
CREATE FUNCTION automation.close_sweep_dispatch_parent(catalog uuid,requested jsonb,schedule jsonb) RETURNS automation.jobs
 LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE parent automation.jobs;r automation.runs;p automation.lifecycle_profiles;e automation.close_sweep_enrollments;a automation.close_sweep_assessments;
BEGIN
 r=automation.lock_lifecycle_run();SELECT * INTO parent FROM automation.jobs WHERE id=r.job_id;
 SELECT * INTO p FROM automation.lifecycle_profiles WHERE id=parent.lifecycle_profile_id;
 IF p.handler IS DISTINCT FROM 'lifecycle_close_sweep' OR parent.state<>'active' THEN RAISE EXCEPTION 'lifecycle_close_sweep_dispatch' USING ERRCODE='42501';END IF;
 PERFORM automation.require_lifecycle_settings(p);
 SELECT * INTO e FROM automation.close_sweep_enrollments WHERE profile_id=p.id;
 SELECT * INTO a FROM automation.close_sweep_assessments x WHERE x.run_id=r.id AND x.state='ready'
  AND(x.action,x.trade_id,x.binding_id,x.occurrence_id)=(requested->>'action',(requested#>>'{target,scopeId}')::uuid,(requested#>>'{target,bindingId}')::uuid,(requested->>'occurrenceId')::uuid);
 IF catalog IS DISTINCT FROM p.catalog_id OR a.run_id IS NULL
  OR requested IS DISTINCT FROM a.definition||jsonb_build_object('closeId',a.close_id,'knowledgePolicy',p.knowledge_policy,'settingsPolicy',p.settings_policy,'inputPolicy',p.input_policy)
  OR(schedule->>'timeoutSeconds')::integer IS DISTINCT FROM e.child_timeout_seconds OR(schedule->>'maximumAttempts')::integer IS DISTINCT FROM e.child_maximum_attempts
  OR(schedule->>'expiresAt')::timestamptz IS DISTINCT FROM parent.expires_at OR(schedule->>'dueAt')::timestamptz>clock_timestamp()
  OR(SELECT count(*) FROM automation.close_sweep_children c WHERE c.run_id=r.id)>=e.dispatch_limit
 THEN RAISE EXCEPTION 'lifecycle_close_sweep_dispatch' USING ERRCODE='42501';END IF;
 RETURN parent;
END$$;

CREATE FUNCTION automation.run_close_sweep_page() RETURNS jsonb
 LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE r automation.runs;j automation.jobs;p automation.lifecycle_profiles;e automation.close_sweep_enrollments;g automation.close_sweep_progress;
 anchor market_data.market_closes;result automation.close_sweep_scan_results;books uuid[];c record;last record;a automation.close_sweep_assessments;
 existing uuid;available integer;items integer=0;dispatched integer=0;blocked boolean=false;more boolean=false;admitted jsonb;child jsonb;
BEGIN
 PERFORM automation.lock_gas_billing_owner();
 r=automation.lock_lifecycle_run();SELECT * INTO j FROM automation.jobs WHERE id=r.job_id FOR UPDATE;
 SELECT * INTO p FROM automation.lifecycle_profiles WHERE id=j.lifecycle_profile_id;
 IF p.handler IS DISTINCT FROM 'lifecycle_close_sweep' OR j.state<>'active' THEN RAISE EXCEPTION 'lifecycle_schedule_scope' USING ERRCODE='42501';END IF;
 PERFORM automation.require_lifecycle_settings(p);
 SELECT * INTO e FROM automation.close_sweep_enrollments WHERE profile_id=p.id;
 SELECT * INTO g FROM automation.close_sweep_progress WHERE profile_id=p.id FOR UPDATE;
 anchor=automation.close_sweep_close(p.id);
 result.run_id=r.id;result.profile_id=p.id;result.catalog_id=p.catalog_id;result.close_id=anchor.id;result.recorded_at=clock_timestamp();
 IF anchor.id IS NULL THEN
  result.items=0;result.dispatched=0;result.backpressure=false;result.more=false;
  INSERT INTO automation.close_sweep_scan_results SELECT(result).*;RETURN automation.close_sweep_scan_outcome(result);
 END IF;
 -- Another close became the next one after this run's inputs were admitted for its day: record an empty page
 -- and let the next run admit that close's day.
 IF anchor.business_date IS DISTINCT FROM r.input_business_on THEN
  result.close_id=NULL;result.items=0;result.dispatched=0;result.backpressure=false;result.more=true;
  INSERT INTO automation.close_sweep_scan_results SELECT(result).*;RETURN automation.close_sweep_scan_outcome(result);
 END IF;
 -- The page cursor belongs to the close in progress; a replaced close in progress starts its replacement afresh.
 IF g.close_id IS DISTINCT FROM anchor.id THEN g.after_action=NULL;g.after_trade_id=NULL;g.after_binding_id=NULL;g.after_occurrence_id=NULL;END IF;
 SELECT array_agg(book_id ORDER BY book_id) INTO books FROM automation.close_sweep_books WHERE profile_id=p.id;
 PERFORM 1 FROM security.principals WHERE id=j.owner_id FOR UPDATE;
 SELECT greatest(0,64-count(*)) INTO available FROM automation.jobs task WHERE task.owner_id=j.owner_id AND(task.state IN('active','paused','blocked')
  OR EXISTS(SELECT 1 FROM automation.runs active WHERE active.job_id=task.id AND active.state IN('running','cancellation_requested')));
 FOR c IN SELECT * FROM automation.close_sweep_candidates(e,books,anchor,(automation.occurrence_read_inputs()).id,g.after_action,g.after_trade_id,g.after_binding_id,g.after_occurrence_id) LIMIT e.page_limit+1 LOOP
  IF items=e.page_limit THEN more=true;EXIT;END IF;
  items=items+1;last=c;
  a.run_id=r.id;a.profile_id=p.id;a.catalog_id=p.catalog_id;a.close_id=anchor.id;a.action=c.action;a.trade_id=c.trade_id;a.binding_id=c.binding_id;
  a.occurrence_id=c.occurrence_id;a.state=c.state;a.definition=c.definition;
  INSERT INTO automation.close_sweep_assessments SELECT(a).*;
  IF a.state<>'ready' THEN CONTINUE;END IF;
  -- One child per enrollment revision and close; across revisions or closes, a child still waiting or awaiting a person's action stands for the
  -- occurrence. A failed child does not, so the next close retries the occurrence.
  existing=NULL;
  SELECT x.job_id INTO existing FROM automation.close_sweep_children x JOIN automation.close_sweep_enrollments owner ON owner.profile_id=x.profile_id
   JOIN automation.jobs child ON child.id=x.job_id
   WHERE owner.id=e.id AND(x.action,x.trade_id,x.binding_id,x.occurrence_id)=(a.action,a.trade_id,a.binding_id,a.occurrence_id)
    AND(x.close_id=anchor.id AND x.profile_id=e.profile_id OR child.state IN('active','paused') OR child.state='completed' AND EXISTS(SELECT 1 FROM automation.lifecycle_results done
     JOIN automation.runs run ON run.id=done.run_id WHERE run.job_id=child.id AND done.mode IN('manual','review')))
   ORDER BY x.close_id=anchor.id DESC,child.created_at DESC LIMIT 1;
  IF existing IS NOT NULL THEN
   INSERT INTO automation.close_sweep_dispatch_results VALUES(r.id,a.action,a.trade_id,a.binding_id,a.occurrence_id,'existing_job',NULL,existing);CONTINUE;
  END IF;
  IF dispatched>=e.dispatch_limit OR dispatched>=available THEN
   INSERT INTO automation.close_sweep_dispatch_results VALUES(r.id,a.action,a.trade_id,a.binding_id,a.occurrence_id,'deferred',
    CASE WHEN dispatched>=available THEN 'owner_quota' ELSE 'dispatch_limit' END,NULL);
   blocked=true;CONTINUE;
  END IF;
  child=a.definition||jsonb_build_object('closeId',anchor.id,'knowledgePolicy',p.knowledge_policy,'settingsPolicy',p.settings_policy,'inputPolicy',p.input_policy);
  -- A product refusal affects this occurrence only. Permission and fence failures abort the page and keep its cursor.
  BEGIN
   admitted=automation.create_lifecycle_job_scoped(p.catalog_id,jsonb_build_object('definition',child,'schedule',jsonb_build_object(
    'requestId',gen_random_uuid(),'name','Close sweep '||a.action,'operation','lifecycle_action_v1',
    'dueAt',to_char(clock_timestamp() AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),
    'expiresAt',to_char(j.expires_at AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),'intervalSeconds',NULL,'timeZone','UTC',
    'misfire','run_once','overlap','forbid','timeoutSeconds',e.child_timeout_seconds,'maximumAttempts',e.child_maximum_attempts,
    'profileId',NULL,'profileVersion',NULL)),r.id);
   INSERT INTO automation.close_sweep_dispatch_results VALUES(r.id,a.action,a.trade_id,a.binding_id,a.occurrence_id,'queued',NULL,(admitted#>>'{outcome,id}')::uuid);
   dispatched=dispatched+1;
  EXCEPTION WHEN raise_exception THEN
   IF SQLERRM NOT IN('lifecycle_schedule_settings','lifecycle_schedule_source','lifecycle_profile_revision','lifecycle_swap_occurrence') THEN RAISE;END IF;
   INSERT INTO automation.close_sweep_dispatch_results VALUES(r.id,a.action,a.trade_id,a.binding_id,a.occurrence_id,'refused',SQLERRM,NULL);
  END;
 END LOOP;
 IF blocked THEN
  UPDATE automation.close_sweep_progress SET close_id=anchor.id,after_action=g.after_action,after_trade_id=g.after_trade_id,
   after_binding_id=g.after_binding_id,after_occurrence_id=g.after_occurrence_id WHERE profile_id=p.id;
 ELSIF more THEN
  UPDATE automation.close_sweep_progress SET close_id=anchor.id,after_action=last.action,after_trade_id=last.trade_id,
   after_binding_id=last.binding_id,after_occurrence_id=last.occurrence_id WHERE profile_id=p.id;
 ELSE
  UPDATE automation.close_sweep_progress SET swept_order=greatest(swept_order,anchor.publication_order),close_id=NULL,
   after_action=NULL,after_trade_id=NULL,after_binding_id=NULL,after_occurrence_id=NULL WHERE profile_id=p.id;
  more=(automation.close_sweep_close(p.id)).id IS NOT NULL;
 END IF;
 result.items=items;result.dispatched=dispatched;result.backpressure=blocked;result.more=more;
 INSERT INTO automation.close_sweep_scan_results SELECT(result).*;
 RETURN automation.close_sweep_scan_outcome(result);
END$$;

CREATE FUNCTION automation.close_sweep_report(job uuid) RETURNS jsonb
 LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT jsonb_build_object('source',automation.close_sweep_source(e.profile_id),'enrollmentId',e.id,'enrollmentRevision',e.revision,
  'sweptThrough',(SELECT jsonb_build_object('id',c.id,'businessDate',c.business_date,'at',c.at) FROM market_data.market_closes c
   WHERE c.catalog_id=e.catalog_id AND c.publication_order=g.swept_order),
  'inProgress',g.close_id,
  'scans',(SELECT coalesce(jsonb_agg(automation.close_sweep_scan_outcome(s)||jsonb_build_object('recordedAt',s.recorded_at,
    'businessDate',(SELECT c.business_date FROM market_data.market_closes c WHERE(c.catalog_id,c.id)=(s.catalog_id,s.close_id))) ORDER BY s.recorded_at DESC,s.run_id),'[]'::jsonb)
   FROM(SELECT * FROM automation.close_sweep_scan_results x WHERE x.profile_id=e.profile_id ORDER BY x.recorded_at DESC,x.run_id LIMIT 50) s))
 FROM automation.jobs j JOIN automation.close_sweep_enrollments e ON e.job_id=j.id
 JOIN automation.close_sweep_progress g ON g.profile_id=e.profile_id
 WHERE j.id=job AND e.revision=(SELECT max(revision) FROM automation.close_sweep_enrollments x WHERE x.id=e.id)
$$;

-- A scan result commits only with its discovery result, and a child only with its scan result.
CREATE FUNCTION automation.seal_close_sweep_scan() RETURNS trigger
 LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 IF NOT EXISTS(SELECT 1 FROM automation.lifecycle_results x WHERE x.run_id=NEW.run_id AND x.mode='discovery') THEN RAISE EXCEPTION 'lifecycle_schedule_result';END IF;
 RETURN NEW;
END$$;
CREATE CONSTRAINT TRIGGER close_sweep_scan_sealed AFTER INSERT ON automation.close_sweep_scan_results
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION automation.seal_close_sweep_scan();
CREATE FUNCTION automation.seal_close_sweep_child() RETURNS trigger
 LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 IF NOT EXISTS(SELECT 1 FROM automation.close_sweep_scan_results x WHERE x.run_id=NEW.run_id) THEN RAISE EXCEPTION 'lifecycle_schedule_result';END IF;
 RETURN NEW;
END$$;
CREATE CONSTRAINT TRIGGER close_sweep_child_sealed AFTER INSERT ON automation.close_sweep_children
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION automation.seal_close_sweep_child();

CREATE FUNCTION automation.save_close_sweep_enrollment(catalog uuid,request jsonb) RETURNS jsonb
 LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE c security.request_contexts;j automation.jobs;p automation.lifecycle_profiles;e automation.close_sweep_enrollments;
 previous automation.commands;old automation.close_sweep_enrollments;source jsonb=request->'source';schedule jsonb=request->'schedule';
 operation uuid;books uuid[];book uuid;actions text[];permission text;permissions text[];until_at timestamptz;generation bigint;response jsonb;
 bounds jsonb='{}';at timestamptz;context uuid;
BEGIN
 SELECT x.generation INTO generation FROM security.epoch x;
 FOREACH permission IN ARRAY ARRAY['RunJobs','ReadMarketData','ReadTrades','AmendTrade','BookTrade','ReadGasOwnedHoldings','RecordGasOwnedHoldings'] LOOP
  bounds=bounds||jsonb_build_object(permission,CASE WHEN security.has_permission(permission) THEN security.authority_until(permission) ELSE '-infinity'::timestamptz END);
 END LOOP;
 IF jsonb_typeof(request) IS DISTINCT FROM 'object' OR request-ARRAY['schedule','enrollmentId','expectedRevision','jobId','expectedJobVersion','source']<>'{}'::jsonb
  OR NOT(request?&ARRAY['schedule','enrollmentId','expectedRevision','jobId','expectedJobVersion','source'])
  OR jsonb_typeof(schedule) IS DISTINCT FROM 'object'
  OR schedule-ARRAY['requestId','name','operation','dueAt','expiresAt','intervalSeconds','timeZone','misfire','overlap','timeoutSeconds','maximumAttempts','profileId','profileVersion']<>'{}'::jsonb
  OR NOT(schedule?&ARRAY['requestId','name','operation','dueAt','expiresAt','intervalSeconds','timeZone','misfire','overlap','timeoutSeconds','maximumAttempts','profileId','profileVersion'])
  OR schedule->>'operation' IS DISTINCT FROM 'lifecycle_action_v1' OR schedule->'profileId' IS DISTINCT FROM 'null'::jsonb OR schedule->'profileVersion' IS DISTINCT FROM 'null'::jsonb
  OR jsonb_typeof(schedule->'intervalSeconds') IS DISTINCT FROM 'number' OR(schedule->>'intervalSeconds')!~'^[0-9]+$'
  OR(schedule->>'intervalSeconds')::integer NOT BETWEEN 60 AND 3600
 THEN RAISE EXCEPTION 'close_sweep_enrollment';END IF;
 operation=(schedule->>'requestId')::uuid;c=automation.actor();
 IF EXISTS(SELECT 1 FROM security.request_contexts q JOIN automation.pilot_run_contexts b ON b.context_id=q.id
  WHERE q.runtime_login=session_user AND q.backend_pid=pg_backend_pid() AND q.transaction_id=pg_current_xact_id_if_assigned())
 THEN RAISE EXCEPTION 'close_sweep_enrollment_scope' USING ERRCODE='42501';END IF;
 IF operation IS NULL OR operation='00000000-0000-0000-0000-000000000000'::uuid OR NOT security.current_write_context()
  OR NOT security.market_access(catalog,'ReadMarketData') OR NOT security.trading_access(catalog,'ReadTrades')
  OR NOT security.has_permission('RunJobs') OR NOT security.has_permission('AmendTrade')
 THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501';END IF;
 PERFORM 1 FROM security.epoch WHERE id=true FOR SHARE;
 PERFORM 1 FROM security.principals WHERE id=c.actor_id FOR UPDATE;
 IF generation IS DISTINCT FROM(SELECT x.generation FROM security.epoch x) THEN RAISE EXCEPTION 'lifecycle_schedule_authority' USING ERRCODE='42501';END IF;
 SELECT * INTO previous FROM automation.commands x WHERE(x.tenant_id,x.workspace_id,x.actor_id,x.request_id)=(c.tenant_id,c.workspace_id,c.actor_id,operation);
 IF FOUND THEN
  IF previous.request IS DISTINCT FROM request THEN RAISE EXCEPTION 'job_conflict';END IF;
 ELSE
  SELECT * INTO previous FROM automation.commands x WHERE(x.tenant_id,x.workspace_id,x.actor_id)=(c.tenant_id,c.workspace_id,c.actor_id)
   AND x.request-'schedule'=save_close_sweep_enrollment.request-'schedule' AND(x.request->'schedule')-'requestId'=schedule-'requestId'
   ORDER BY x.committed_at,x.request_id LIMIT 1;
 END IF;
 IF previous.job_id IS NOT NULL THEN
  SELECT * INTO j FROM automation.jobs WHERE id=previous.job_id;
  until_at=least(c.expires_at,j.expires_at);
  FOR permission IN SELECT unnest(automation.lifecycle_permissions(j.lifecycle_profile_id)) LOOP until_at=least(until_at,(bounds->>permission)::timestamptz);END LOOP;
  IF previous.request_id<>operation THEN
   INSERT INTO automation.commands VALUES(c.tenant_id,c.workspace_id,c.actor_id,operation,j.id,request,previous.response,clock_timestamp());
   INSERT INTO automation.lifecycle_commands VALUES(c.tenant_id,c.workspace_id,c.actor_id,operation,until_at);
  END IF;
  PERFORM automation.require_lifecycle_job_command(catalog,request,until_at);
  RETURN jsonb_build_object('outcome',previous.response,'authorityUntil',until_at);
 END IF;
 IF jsonb_typeof(source) IS DISTINCT FROM 'object'
  OR source-ARRAY['session','from','to','bookIds','actions','futuresPolicyId','futuresPolicyRevision','swapDuePolicy','discoveryPolicy','knowledgePolicy',
   'physicalDelivery','pageLimit','dispatchLimit','childTimeoutSeconds','childMaximumAttempts']<>'{}'::jsonb
  OR NOT(source?&ARRAY['session','from','to','bookIds','actions','futuresPolicyId','futuresPolicyRevision','swapDuePolicy','discoveryPolicy','knowledgePolicy',
   'physicalDelivery','pageLimit','dispatchLimit','childTimeoutSeconds','childMaximumAttempts'])
  OR jsonb_typeof(source->'session') IS DISTINCT FROM 'string' OR jsonb_typeof(source->'physicalDelivery') IS DISTINCT FROM 'boolean'
  OR jsonb_typeof(source->'bookIds') IS DISTINCT FROM 'array' OR jsonb_array_length(source->'bookIds') NOT BETWEEN 1 AND 64
  OR jsonb_typeof(source->'actions') IS DISTINCT FROM 'array' OR jsonb_array_length(source->'actions') NOT BETWEEN 1 AND 3
  OR source->>'from'!~'^[0-9]{4}-[0-9]{2}-[0-9]{2}$' OR source->>'to'!~'^[0-9]{4}-[0-9]{2}-[0-9]{2}$'
 THEN RAISE EXCEPTION 'close_sweep_enrollment';END IF;
 FOREACH permission IN ARRAY ARRAY['pageLimit','dispatchLimit','childTimeoutSeconds','childMaximumAttempts'] LOOP
  IF jsonb_typeof(source->permission) IS DISTINCT FROM 'number' OR(source->>permission)!~'^[0-9]+$' THEN RAISE EXCEPTION 'close_sweep_enrollment';END IF;
 END LOOP;
 SELECT array_agg(value ORDER BY value) INTO actions FROM jsonb_array_elements_text(source->'actions');
 IF cardinality(actions)<>(SELECT count(DISTINCT x) FROM unnest(actions)x) OR NOT actions<@ARRAY['futures.margin','option.expiry','swap.determine']
  OR('futures.margin'=ANY(actions))<>(jsonb_typeof(source->'futuresPolicyId')='string' AND jsonb_typeof(source->'futuresPolicyRevision')='number')
  OR NOT('futures.margin'=ANY(actions)) AND(source->'futuresPolicyId' IS DISTINCT FROM 'null'::jsonb OR source->'futuresPolicyRevision' IS DISTINCT FROM 'null'::jsonb)
  OR('swap.determine'=ANY(actions))<>(source->>'swapDuePolicy' IS NOT DISTINCT FROM 'swap_period_ended_by_close_business_day_v1')
  OR NOT('swap.determine'=ANY(actions)) AND source->'swapDuePolicy' IS DISTINCT FROM 'null'::jsonb
  OR(source->>'physicalDelivery')::boolean AND NOT actions&&ARRAY['futures.margin','option.expiry']
 THEN RAISE EXCEPTION 'close_sweep_enrollment';END IF;
 IF 'option.expiry'=ANY(actions) AND NOT security.has_permission('BookTrade')
  OR(source->>'physicalDelivery')::boolean AND NOT(security.has_permission('ReadGasOwnedHoldings') AND security.has_permission('RecordGasOwnedHoldings'))
 THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501';END IF;
 SELECT array_agg(value::uuid ORDER BY value::uuid) INTO books FROM jsonb_array_elements_text(source->'bookIds');
 IF array_position(books,NULL) IS NOT NULL OR cardinality(books)<>(SELECT count(DISTINCT b) FROM unnest(books)b) THEN RAISE EXCEPTION 'close_sweep_enrollment';END IF;
 e.id=(request->>'enrollmentId')::uuid;e.revision=(request->>'expectedRevision')::integer+1;e.catalog_id=catalog;
 IF e.id IS NULL OR e.id='00000000-0000-0000-0000-000000000000'::uuid OR e.revision IS NULL OR e.revision<1 THEN RAISE EXCEPTION 'close_sweep_enrollment';END IF;
 SELECT * INTO old FROM automation.close_sweep_enrollments prior WHERE prior.id=e.id ORDER BY revision DESC LIMIT 1;
 IF(old.id IS NULL)<>(e.revision=1) OR old.id IS NOT NULL AND(old.catalog_id<>catalog OR old.revision<>e.revision-1)
 THEN RAISE EXCEPTION 'close_sweep_enrollment_changed';END IF;
 IF old.id IS NOT NULL THEN
  SELECT * INTO j FROM automation.jobs WHERE id=old.job_id FOR UPDATE;
  IF j.id IS DISTINCT FROM(request->>'jobId')::uuid OR j.version IS DISTINCT FROM(request->>'expectedJobVersion')::integer
   OR j.owner_id<>c.actor_id OR j.state NOT IN('active','paused','blocked','completed') OR NOT automation.authorized(j)
  THEN RAISE EXCEPTION 'job_conflict';END IF;
  PERFORM 1 FROM automation.jobs child JOIN automation.close_sweep_children link ON link.job_id=child.id
   WHERE link.profile_id=j.lifecycle_profile_id ORDER BY child.id FOR UPDATE OF child;
  IF EXISTS(SELECT 1 FROM automation.runs r WHERE(r.job_id=j.id OR r.job_id IN(SELECT job_id FROM automation.close_sweep_children WHERE profile_id=j.lifecycle_profile_id))
   AND r.state IN('running','cancellation_requested')) THEN RAISE EXCEPTION 'close_sweep_enrollment_running';END IF;
  UPDATE automation.jobs child SET state='cancelled',version=version+1 WHERE child.id IN(SELECT job_id FROM automation.close_sweep_children WHERE profile_id=j.lifecycle_profile_id)
   AND child.state IN('active','paused','blocked');
 ELSE
  IF request->'jobId' IS DISTINCT FROM 'null'::jsonb OR request->'expectedJobVersion' IS DISTINCT FROM 'null'::jsonb THEN RAISE EXCEPTION 'close_sweep_enrollment';END IF;
  j.id=gen_random_uuid();j.tenant_id=c.tenant_id;j.workspace_id=c.workspace_id;j.owner_id=c.actor_id;j.delegation_id=c.delegation_id;j.version=0;j.created_at=clock_timestamp();
 END IF;
 IF(SELECT count(*) FROM automation.jobs WHERE owner_id=c.actor_id AND id<>j.id AND(state IN('active','paused','blocked') OR EXISTS(SELECT 1 FROM automation.runs r WHERE r.job_id=jobs.id AND r.state IN('running','cancellation_requested'))))>=64
 THEN RAISE EXCEPTION 'job_limit';END IF;
 j.name=schedule->>'name';j.operation='lifecycle_action_v1';j.state='active';j.version=j.version+1;
 j.next_due_at=settlement_data.futures_margin_utc_instant(schedule->>'dueAt');j.expires_at=settlement_data.futures_margin_utc_instant(schedule->>'expiresAt');
 j.interval_seconds=(schedule->>'intervalSeconds')::integer;j.time_zone=schedule->>'timeZone';j.misfire=schedule->>'misfire';j.overlap_policy=schedule->>'overlap';
 j.timeout_seconds=(schedule->>'timeoutSeconds')::integer;j.maximum_attempts=(schedule->>'maximumAttempts')::integer;j.last_reconciled_at='-infinity';
 IF j.expires_at<=clock_timestamp() OR j.expires_at>clock_timestamp()+interval '366 days' OR j.next_due_at<clock_timestamp()-interval '1 day' THEN RAISE EXCEPTION 'job_input';END IF;
 p.id=gen_random_uuid();p.tenant_id=j.tenant_id;p.workspace_id=j.workspace_id;p.catalog_id=catalog;p.handler='lifecycle_close_sweep';p.action='lifecycle.close_sweep';
 p.knowledge_policy=source->>'knowledgePolicy';p.settings_policy='source_known_exact_action_settings_v1';p.input_policy='source_derived_only_no_cash_corrections_v1';
 e.profile_id=p.id;e.job_id=j.id;e.session_code=source->>'session';e.from_day=(source->>'from')::date;e.to_day=(source->>'to')::date;
 e.futures='futures.margin'=ANY(actions);e.options='option.expiry'=ANY(actions);e.swaps='swap.determine'=ANY(actions);
 e.futures_policy_id=(source->>'futuresPolicyId')::uuid;e.futures_policy_revision=(source->>'futuresPolicyRevision')::integer;
 e.swap_due_policy=source->>'swapDuePolicy';e.discovery_policy=source->>'discoveryPolicy';e.physical_delivery=(source->>'physicalDelivery')::boolean;
 e.page_limit=(source->>'pageLimit')::integer;e.dispatch_limit=(source->>'dispatchLimit')::integer;
 e.child_timeout_seconds=(source->>'childTimeoutSeconds')::integer;e.child_maximum_attempts=(source->>'childMaximumAttempts')::integer;
 IF NOT(e.from_day<e.to_day AND e.to_day-e.from_day<=366) THEN RAISE EXCEPTION 'close_sweep_enrollment';END IF;
 IF NOT EXISTS(SELECT 1 FROM market_data.close_sessions s WHERE(s.catalog_id,s.code)=(catalog,e.session_code)) THEN RAISE EXCEPTION 'close_session';END IF;
 IF e.futures AND(e.futures_policy_revision IS DISTINCT FROM(SELECT max(revision) FROM lifecycle.action_policies a WHERE(a.catalog_id,a.id)=(catalog,e.futures_policy_id))
  OR NOT EXISTS(SELECT 1 FROM lifecycle.action_policies a WHERE(a.catalog_id,a.id,a.revision,a.action)=(catalog,e.futures_policy_id,e.futures_policy_revision,'futures.margin')))
 THEN RAISE EXCEPTION 'lifecycle_schedule_settings';END IF;
 at=j.next_due_at;context=security.resolve_operation_context(catalog,(at AT TIME ZONE 'UTC')::date,NULL);
 FOREACH book IN ARRAY books LOOP
  IF NOT EXISTS(SELECT 1 FROM trading.books b WHERE(b.catalog_id,b.id)=(catalog,book) AND security.ppa_visible_at(catalog,b.publication_order,b.effective_at,context,at))
  THEN RAISE EXCEPTION 'close_sweep_scope_denied' USING ERRCODE='42501';END IF;
 END LOOP;
 INSERT INTO automation.lifecycle_profiles SELECT(p).*;
 INSERT INTO automation.close_sweep_enrollments SELECT(e).*;
 INSERT INTO automation.close_sweep_books SELECT p.id,catalog,b FROM unnest(books)b;
 -- A revision of the same session continues after the closes already swept; outstanding occurrences stay due.
 INSERT INTO automation.close_sweep_progress(profile_id,catalog_id,swept_order) VALUES(p.id,catalog,
  coalesce((SELECT g.swept_order FROM automation.close_sweep_progress g WHERE g.profile_id=old.profile_id AND old.session_code=e.session_code),0));
 j.lifecycle_profile_id=p.id;
 IF NOT automation.authorized(j) THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501';END IF;
 IF old.id IS NULL THEN INSERT INTO automation.jobs SELECT(j).*;
 ELSE UPDATE automation.jobs SET name=j.name,state=j.state,version=j.version,next_due_at=j.next_due_at,expires_at=j.expires_at,
  interval_seconds=j.interval_seconds,time_zone=j.time_zone,misfire=j.misfire,overlap_policy=j.overlap_policy,timeout_seconds=j.timeout_seconds,
  maximum_attempts=j.maximum_attempts,lifecycle_profile_id=p.id,last_reconciled_at=j.last_reconciled_at WHERE id=j.id;END IF;
 until_at=least(c.expires_at,j.expires_at);
 permissions=automation.lifecycle_permissions(p.id);
 FOREACH permission IN ARRAY permissions LOOP until_at=least(until_at,(bounds->>permission)::timestamptz);END LOOP;
 response=automation.description(j)||jsonb_build_object('enrollmentId',e.id,'enrollmentRevision',e.revision,'source',automation.close_sweep_source(p.id));
 INSERT INTO automation.commands VALUES(c.tenant_id,c.workspace_id,c.actor_id,operation,j.id,request,response,clock_timestamp());
 INSERT INTO automation.lifecycle_commands VALUES(c.tenant_id,c.workspace_id,c.actor_id,operation,until_at);
 INSERT INTO automation.audit(job_id,actor_id,action,recorded_at) VALUES(j.id,c.actor_id,CASE WHEN old.id IS NULL THEN 'created' ELSE 'updated' END,clock_timestamp());
 PERFORM automation.require_lifecycle_job_command(catalog,request,until_at);
 RETURN jsonb_build_object('outcome',response,'authorityUntil',until_at);
END$$;

-- What the enrollment form may choose from: the catalog's close sessions, books visible now, the latest revision of
-- each futures margin policy and the caller's enrollment permissions. Saving checks every choice again.
CREATE FUNCTION automation.close_sweep_choices(catalog uuid) RETURNS jsonb
 LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE at timestamptz=clock_timestamp();context uuid;BEGIN
 IF NOT security.market_access(catalog,'ReadMarketData') OR NOT security.trading_access(catalog,'ReadTrades') THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501';END IF;
 context=security.resolve_operation_context(catalog,(at AT TIME ZONE 'UTC')::date,NULL);
 RETURN jsonb_build_object(
  'sessions',(SELECT coalesce(jsonb_agg(jsonb_build_object('code',s.code,'name',s.name) ORDER BY s.name,s.code),'[]'::jsonb) FROM market_data.close_sessions s WHERE s.catalog_id=catalog),
  'books',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',b.id,'name',b.name) ORDER BY b.name,b.id),'[]'::jsonb) FROM trading.books b
   WHERE b.catalog_id=catalog AND security.ppa_visible_at(catalog,b.publication_order,b.effective_at,context,at)),
  'futuresPolicies',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',p.id,'revision',p.revision,'mode',p.mode,'fromAt',p.from_at,'untilAt',p.until_at) ORDER BY p.mode,p.id),'[]'::jsonb)
   FROM(SELECT DISTINCT ON(a.id) a.* FROM lifecycle.action_policies a WHERE a.catalog_id=catalog AND a.action='futures.margin' ORDER BY a.id,a.revision DESC)p),
  'canEnroll',security.has_permission('RunJobs') AND security.has_permission('AmendTrade'),
  'canSweepOptions',security.has_permission('BookTrade'),
  'canDeliverPhysically',security.has_permission('ReadGasOwnedHoldings') AND security.has_permission('RecordGasOwnedHoldings'));
END$$;

ALTER TABLE automation.lifecycle_profiles DROP CONSTRAINT lifecycle_profiles_check;
ALTER TABLE automation.lifecycle_profiles ALTER COLUMN policy_id DROP NOT NULL;
ALTER TABLE automation.lifecycle_profiles ALTER COLUMN policy_revision DROP NOT NULL;
-- A close sweep's profile names no single action policy: each child uses its trade's own (futures: the enrollment's).
ALTER TABLE automation.lifecycle_profiles ADD CONSTRAINT lifecycle_profiles_check CHECK((handler='lifecycle_close_sweep' AND action='lifecycle.close_sweep'
 AND policy_id IS NULL AND policy_revision IS NULL AND definition_revision_id IS NULL AND close_id IS NULL AND trade_id IS NULL AND binding_id IS NULL
 AND occurrence_id IS NULL AND gas_revision IS NULL AND future_revision IS NULL AND option_revision IS NULL AND swap_revision IS NULL
 AND option_profile_revision IS NULL AND swap_profile_id IS NULL AND swap_profile_revision IS NULL AND margin_policy_id IS NULL AND margin_policy_revision IS NULL)
 OR(policy_id IS NOT NULL AND policy_revision IS NOT NULL AND ((((definition_revision_id IS NOT NULL) AND (trade_id IS NOT NULL) AND (binding_id IS NOT NULL) AND (occurrence_id IS NOT NULL) AND (((gas_revision IS NULL) AND (close_id IS NOT NULL) AND (((handler = 'futures'::text) AND (action = 'futures.margin'::text) AND (future_revision IS NOT NULL) AND (margin_policy_id IS NOT NULL) AND (margin_policy_revision IS NOT NULL) AND (option_revision IS NULL) AND (swap_revision IS NULL) AND (option_profile_revision IS NULL) AND (swap_profile_id IS NULL) AND (swap_profile_revision IS NULL)) OR ((handler = 'listed_option'::text) AND (action = 'option.expiry'::text) AND (option_revision IS NOT NULL) AND (option_profile_revision IS NOT NULL) AND (margin_policy_id IS NOT NULL) AND (margin_policy_revision IS NOT NULL) AND (future_revision IS NULL) AND (swap_revision IS NULL) AND (swap_profile_id IS NULL) AND (swap_profile_revision IS NULL)) OR ((handler = 'financial_swap'::text) AND (action = 'swap.determine'::text) AND (swap_revision IS NOT NULL) AND (swap_profile_id IS NOT NULL) AND (swap_profile_revision IS NOT NULL) AND (future_revision IS NULL) AND (option_revision IS NULL) AND (option_profile_revision IS NULL) AND (margin_policy_id IS NULL) AND (margin_policy_revision IS NULL)))) OR ((handler = 'gas_billing'::text) AND (action = 'gas.bill_daily'::text) AND (gas_revision IS NOT NULL) AND (close_id IS NULL) AND (future_revision IS NULL) AND (option_revision IS NULL) AND (swap_revision IS NULL) AND (option_profile_revision IS NULL) AND (swap_profile_id IS NULL) AND (swap_profile_revision IS NULL) AND (margin_policy_id IS NULL) AND (margin_policy_revision IS NULL)))) OR ((handler = 'gas_billing_scope'::text) AND (action = 'gas.bill_daily'::text) AND (definition_revision_id IS NULL) AND (close_id IS NULL) AND (trade_id IS NULL) AND (binding_id IS NULL) AND (occurrence_id IS NULL) AND (gas_revision IS NULL) AND (future_revision IS NULL) AND (option_revision IS NULL) AND (swap_revision IS NULL) AND (option_profile_revision IS NULL) AND (swap_profile_id IS NULL) AND (swap_profile_revision IS NULL) AND (margin_policy_id IS NULL) AND (margin_policy_revision IS NULL))))));

CREATE OR REPLACE FUNCTION automation.lifecycle_permissions(profile uuid)
 RETURNS text[]
 LANGUAGE plpgsql
 STABLE SECURITY DEFINER
 SET search_path TO 'pg_catalog'
AS $function$
DECLARE p automation.lifecycle_profiles;permissions text[];physical boolean;BEGIN
 SELECT * INTO p FROM automation.lifecycle_profiles WHERE id=profile;
 IF p.id IS NULL THEN RETURN ARRAY[]::text[];END IF;
 permissions=ARRAY['RunJobs','ReadMarketData','ReadTrades',CASE WHEN p.handler='listed_option' THEN 'BookTrade' ELSE 'AmendTrade' END];
 -- A close sweep carries what its selected children need: option bookings and, if enrolled, physical delivery (D493).
 IF p.handler='lifecycle_close_sweep' THEN
  RETURN permissions||(SELECT CASE WHEN e.options THEN ARRAY['BookTrade'] ELSE ARRAY[]::text[] END
   ||CASE WHEN e.physical_delivery THEN ARRAY['ReadGasOwnedHoldings','RecordGasOwnedHoldings'] ELSE ARRAY[]::text[] END
   FROM automation.close_sweep_enrollments e WHERE e.profile_id=p.id);
 END IF;
 SELECT delivery_profile_id IS NOT NULL INTO physical FROM settlement_data.futures_margin_policies m
  WHERE(m.catalog_id,m.id,m.revision)=(p.catalog_id,p.margin_policy_id,p.margin_policy_revision);
 IF physical THEN permissions=permissions||ARRAY['ReadGasOwnedHoldings']||CASE WHEN p.handler='futures' THEN ARRAY['RecordGasOwnedHoldings'] ELSE ARRAY[]::text[] END;END IF;
 RETURN permissions;
END$function$;

CREATE OR REPLACE FUNCTION automation.require_gas_billing_job_family()
 RETURNS trigger
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'pg_catalog'
AS $function$
DECLARE p automation.lifecycle_profiles;BEGIN
 IF NEW.operation<>'lifecycle_action_v1' THEN RETURN NEW;END IF;
 SELECT * INTO p FROM automation.lifecycle_profiles WHERE id=NEW.lifecycle_profile_id;
 IF p.handler='gas_billing_scope' THEN
  IF NOT EXISTS(SELECT 1 FROM automation.gas_billing_enrollments e WHERE(e.profile_id,e.job_id)=(p.id,NEW.id)) THEN RAISE EXCEPTION 'gas_billing_enrollment';END IF;
 ELSIF p.handler='lifecycle_close_sweep' THEN
  -- Close sweeps (D493) are the other recurring scope family.
  IF NOT EXISTS(SELECT 1 FROM automation.close_sweep_enrollments e WHERE(e.profile_id,e.job_id)=(p.id,NEW.id)) THEN RAISE EXCEPTION 'close_sweep_enrollment';END IF;
 ELSIF NEW.interval_seconds IS NOT NULL THEN RAISE EXCEPTION 'lifecycle_schedule_source';END IF;
 RETURN NEW;
END$function$;

CREATE OR REPLACE FUNCTION automation.gas_billing_discovery_context()
 RETURNS boolean
 LANGUAGE sql
 SECURITY DEFINER
 SET search_path TO 'pg_catalog'
AS $function$
 SELECT EXISTS(SELECT 1 FROM security.request_contexts q JOIN automation.pilot_run_contexts b ON b.context_id=q.id
  JOIN automation.runs r ON r.id=b.run_id JOIN automation.jobs j ON j.id=r.job_id
  JOIN automation.lifecycle_profiles p ON p.id=j.lifecycle_profile_id
  WHERE q.runtime_login=session_user AND q.backend_pid=pg_backend_pid() AND q.transaction_id=pg_current_xact_id_if_assigned()
   AND p.handler IN('gas_billing_scope','lifecycle_close_sweep'))
$function$;

CREATE OR REPLACE FUNCTION automation.lock_gas_billing_owner()
 RETURNS void
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'pg_catalog'
AS $function$
DECLARE token uuid;owner uuid;job uuid;until_at timestamptz;BEGIN
 SELECT q.id,j.owner_id,j.id INTO token,owner,job FROM security.request_contexts q JOIN automation.pilot_run_contexts b ON b.context_id=q.id
  JOIN automation.runs r ON r.id=b.run_id JOIN automation.jobs j ON j.id=r.job_id JOIN automation.lifecycle_profiles p ON p.id=j.lifecycle_profile_id
  WHERE q.runtime_login=session_user AND q.backend_pid=pg_backend_pid() AND q.transaction_id=pg_current_xact_id_if_assigned() AND p.handler IN('gas_billing_scope','gas_billing','lifecycle_close_sweep');
 IF token IS NULL THEN RETURN;END IF;
 until_at=automation.lifecycle_context_until(token,'RunJobs');
 IF until_at<=clock_timestamp() THEN RAISE EXCEPTION 'job_fence' USING ERRCODE='42501';END IF;
 -- Match authority changes and interactive controls: epoch, owner, job, run.
 -- The original issuer's deadline remains fixed throughout every wait.
 PERFORM 1 FROM security.epoch WHERE id=true FOR SHARE;
 PERFORM 1 FROM security.principals WHERE id=owner FOR UPDATE;
 PERFORM 1 FROM automation.jobs WHERE id=job FOR UPDATE;
 IF until_at<=clock_timestamp() OR automation.lifecycle_context_until(token,'RunJobs')<=clock_timestamp()
 THEN RAISE EXCEPTION 'job_fence' USING ERRCODE='42501';END IF;
END$function$;

CREATE OR REPLACE FUNCTION automation.require_lifecycle_settings(p automation.lifecycle_profiles)
 RETURNS void
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'pg_catalog'
AS $function$
DECLARE gas automation.lifecycle_gas_sources;BEGIN
 IF p.handler='lifecycle_close_sweep' THEN PERFORM automation.require_close_sweep_enrollment(p);RETURN;END IF;
 IF p.policy_revision IS DISTINCT FROM(SELECT max(revision) FROM lifecycle.action_policies a WHERE(a.catalog_id,a.id)=(p.catalog_id,p.policy_id))
  OR NOT EXISTS(SELECT 1 FROM lifecycle.action_policies a WHERE(a.catalog_id,a.id,a.revision,a.action)=(p.catalog_id,p.policy_id,p.policy_revision,p.action))
 THEN RAISE EXCEPTION 'lifecycle_schedule_settings';END IF;
 IF p.handler='gas_billing_scope' THEN PERFORM automation.require_gas_billing_enrollment(p);RETURN;
 ELSIF p.handler='futures' THEN
  IF p.future_revision IS DISTINCT FROM(SELECT max(revision) FROM trading.trade_revisions r WHERE(r.catalog_id,r.trade_id)=(p.catalog_id,p.trade_id))
   OR NOT EXISTS(SELECT 1 FROM trading.trade_revisions r WHERE(r.catalog_id,r.trade_id,r.revision,r.binding_id)=(p.catalog_id,p.trade_id,p.future_revision,p.binding_id))
   OR NOT EXISTS(SELECT 1 FROM settlement_data.futures_margin_adoptions a WHERE(a.catalog_id,a.trade_id,a.binding_id,a.policy_id,a.policy_revision)=
     (p.catalog_id,p.trade_id,p.binding_id,p.margin_policy_id,p.margin_policy_revision))
  THEN RAISE EXCEPTION 'lifecycle_schedule_settings';END IF;
 ELSIF p.handler='listed_option' THEN
  IF p.option_revision IS DISTINCT FROM(SELECT max(revision) FROM trading.futures_option_trade_revisions r WHERE(r.catalog_id,r.trade_id)=(p.catalog_id,p.trade_id))
   OR p.option_profile_revision IS DISTINCT FROM(SELECT max(revision) FROM lifecycle.option_profiles s WHERE(s.catalog_id,s.trade_id,s.action)=(p.catalog_id,p.trade_id,p.action))
   OR p.occurrence_id IS DISTINCT FROM p.trade_id
   OR NOT EXISTS(SELECT 1 FROM lifecycle.option_profiles s JOIN trading.futures_option_trade_revisions r ON(r.catalog_id,r.trade_id,r.revision)=(s.catalog_id,s.trade_id,s.option_revision)
    WHERE(s.catalog_id,s.trade_id,s.action,s.revision,s.policy_id,s.policy_revision,s.margin_policy_id,s.margin_policy_revision,r.option_instrument_id)=
     (p.catalog_id,p.trade_id,p.action,p.option_profile_revision,p.policy_id,p.policy_revision,p.margin_policy_id,p.margin_policy_revision,p.binding_id))
  THEN RAISE EXCEPTION 'lifecycle_schedule_settings';END IF;
 ELSIF p.handler='financial_swap' THEN
  IF p.swap_revision IS DISTINCT FROM(SELECT max(revision) FROM trading.swap_trade_revisions r WHERE(r.catalog_id,r.trade_id)=(p.catalog_id,p.trade_id))
   OR p.swap_profile_revision IS DISTINCT FROM(SELECT max(revision) FROM lifecycle.swap_profiles s WHERE(s.catalog_id,s.id)=(p.catalog_id,p.swap_profile_id))
   OR p.occurrence_id IS DISTINCT FROM automation.lifecycle_swap_occurrence(p)
   OR NOT EXISTS(SELECT 1 FROM lifecycle.swap_profiles s JOIN trading.swap_trade_revisions r ON(r.catalog_id,r.trade_id,r.revision)=(s.catalog_id,s.trade_id,s.origin_revision)
    WHERE(s.catalog_id,s.id,s.revision,s.trade_id,s.origin_revision,s.policy_id,s.policy_revision,r.binding_id)=
     (p.catalog_id,p.swap_profile_id,p.swap_profile_revision,p.trade_id,p.swap_revision,p.policy_id,p.policy_revision,p.binding_id))
  THEN RAISE EXCEPTION 'lifecycle_schedule_settings';END IF;
 ELSIF p.handler='gas_billing' THEN
  SELECT * INTO gas FROM automation.lifecycle_gas_sources WHERE profile_id=p.id;
  PERFORM automation.require_lifecycle_gas_source(p,gas);
 ELSE RAISE EXCEPTION 'lifecycle_schedule_source';END IF;
 IF p.handler='financial_swap' THEN PERFORM automation.require_lifecycle_swap_sources(p);END IF;
END$function$;

CREATE OR REPLACE FUNCTION automation.lifecycle_definition(p automation.lifecycle_profiles)
 RETURNS jsonb
 LANGUAGE sql
 STABLE SECURITY DEFINER
 SET search_path TO 'pg_catalog'
AS $function$
 SELECT CASE WHEN p.handler='gas_billing_scope' THEN jsonb_build_object('kind',p.handler,'source',automation.gas_billing_enrollment_source(p.id))
  WHEN p.handler='lifecycle_close_sweep' THEN jsonb_build_object('kind',p.handler,'source',automation.close_sweep_source(p.id)) ELSE jsonb_build_object('closeId',p.close_id,'target',jsonb_build_object('handler',p.handler,'scopeId',p.trade_id,'bindingId',p.binding_id),
  'action',p.action,'occurrenceId',p.occurrence_id,'policyId',p.policy_id,'policyRevision',p.policy_revision,'knowledgePolicy',p.knowledge_policy,'settingsPolicy',p.settings_policy,'inputPolicy',p.input_policy,
  'settings',jsonb_build_object('tradeRevision',CASE p.handler WHEN 'futures' THEN p.future_revision WHEN 'listed_option' THEN p.option_revision WHEN 'financial_swap' THEN p.swap_revision WHEN 'gas_billing' THEN p.gas_revision END,
   'optionProfileRevision',p.option_profile_revision,'swapProfileId',p.swap_profile_id,'swapProfileRevision',p.swap_profile_revision,'marginPolicyId',p.margin_policy_id,'marginPolicyRevision',p.margin_policy_revision)||CASE WHEN p.handler='gas_billing' THEN jsonb_build_object('gasSource',automation.gas_billing_source(p.id)) ELSE '{}'::jsonb END) END;
$function$;

CREATE OR REPLACE FUNCTION automation.admit_occurrence_inputs()
 RETURNS void
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'pg_catalog'
AS $function$
DECLARE r automation.runs;j automation.jobs;catalog uuid;day date;policy text;source security.operation_read_coordinates;root automation.runs;
BEGIN
 r=automation.lock_pilot_run();SELECT * INTO STRICT j FROM automation.jobs WHERE id=r.job_id;
 IF j.operation='generated_pilot_close_v1' THEN
  SELECT p.catalog_id INTO STRICT catalog FROM automation.pilot_close_profiles p WHERE(p.id,p.version)=(j.pilot_profile_id,j.pilot_profile_version);
  day=(r.due_at AT TIME ZONE 'UTC')::date;policy='current_at_first_admission_v1';
 ELSIF j.operation='lifecycle_action_v1' THEN
  r=automation.lock_lifecycle_run();
  SELECT p.catalog_id,CASE WHEN p.handler='gas_billing' THEN g.business_date ELSE m.business_date END,p.knowledge_policy INTO STRICT catalog,day,policy FROM automation.lifecycle_profiles p
   LEFT JOIN market_data.market_closes m ON(m.catalog_id,m.id)=(p.catalog_id,p.close_id)
   LEFT JOIN automation.lifecycle_gas_sources g ON g.profile_id=p.id WHERE p.id=j.lifecycle_profile_id;
  SELECT * INTO root FROM automation.runs WHERE id=automation.gas_billing_scan_source(r.id);
  IF root.id IS NOT NULL THEN day=coalesce(root.input_business_on,(root.due_at AT TIME ZONE 'UTC')::date);END IF;
  -- A close sweep page reads at the business day of the close it works on, or the due day when none is waiting.
  IF(SELECT handler FROM automation.lifecycle_profiles WHERE id=j.lifecycle_profile_id)='lifecycle_close_sweep' THEN
   day=coalesce((automation.close_sweep_close(j.lifecycle_profile_id)).business_date,(r.due_at AT TIME ZONE 'UTC')::date);
  END IF;
  IF day IS NULL THEN RAISE EXCEPTION 'occurrence_inputs_required';END IF;
 ELSE RAISE EXCEPTION 'occurrence_inputs_required' USING ERRCODE='P0001';END IF;
 IF r.input_catalog_id IS NULL THEN
  IF root.id IS NOT NULL AND root.id<>r.id THEN
   IF root.input_catalog_id IS DISTINCT FROM catalog OR root.input_known_at IS NULL THEN RAISE EXCEPTION 'occurrence_inputs_required';END IF;
   PERFORM security.resolve_operation_context(catalog,day,root.input_known_at);
   IF NOT EXISTS(SELECT 1 FROM security.operation_read_inputs i WHERE(i.catalog_id,i.effective_on,i.known_at,i.system_id,i.timeline)=(catalog,day,root.input_known_at,root.input_system_id,root.input_timeline)) THEN RAISE EXCEPTION 'occurrence_inputs_conflict';END IF;
  ELSE PERFORM security.resolve_operation_context(catalog,day,NULL);END IF;
  SELECT s.* INTO STRICT source FROM security.operation_read_inputs s WHERE(s.catalog_id,s.effective_on)=(catalog,day);
  UPDATE automation.runs SET input_catalog_id=catalog,input_business_on=day,input_known_at=source.known_at,
   input_system_id=source.system_id,input_timeline=source.timeline,input_policy=policy WHERE id=r.id;
 ELSIF(r.input_catalog_id,r.input_business_on,r.input_policy) IS DISTINCT FROM(catalog,day,policy)
 THEN RAISE EXCEPTION 'occurrence_inputs_conflict' USING ERRCODE='P0001';END IF;
 PERFORM automation.lock_pilot_run();
END$function$;

CREATE OR REPLACE FUNCTION automation.capture_lifecycle_source()
 RETURNS jsonb
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'pg_catalog'
AS $function$
DECLARE r automation.runs;j automation.jobs;p automation.lifecycle_profiles;anchor market_data.market_closes;gas automation.lifecycle_gas_sources;token uuid;source uuid;mode text;root automation.runs;progress automation.gas_billing_scan_progress;BEGIN
 PERFORM automation.lock_gas_billing_owner();
 r=automation.lock_lifecycle_run();SELECT * INTO j FROM automation.jobs WHERE id=r.job_id;SELECT * INTO p FROM automation.lifecycle_profiles WHERE id=j.lifecycle_profile_id;
 PERFORM automation.require_lifecycle_settings(p);
 SELECT q.id INTO token FROM security.request_contexts q WHERE q.runtime_login=session_user AND q.backend_pid=pg_backend_pid() AND q.transaction_id=pg_current_xact_id_if_assigned();
 SELECT * INTO anchor FROM market_data.market_closes WHERE(catalog_id,id)=(p.catalog_id,p.close_id);
 SELECT * INTO gas FROM automation.lifecycle_gas_sources WHERE profile_id=p.id;
 source=(automation.occurrence_read_inputs()).id;
 SELECT a.mode INTO mode FROM lifecycle.action_policies a WHERE(a.catalog_id,a.id,a.revision)=(p.catalog_id,p.policy_id,p.policy_revision);
 PERFORM automation.lock_lifecycle_run();
 IF p.handler='lifecycle_close_sweep' THEN
  anchor=automation.close_sweep_close(p.id);
  RETURN jsonb_build_object('sweep',automation.close_sweep_source(p.id),
   'close',CASE WHEN anchor.id IS NOT NULL THEN jsonb_build_object('id',anchor.id,'at',anchor.at,'businessDate',anchor.business_date) END,
   'context',jsonb_build_object('contextId',source,'asOf',coalesce(anchor.at,r.due_at),'businessDate',r.input_business_on,'snapshotId',NULL));
 END IF;
 IF p.handler='gas_billing_scope' THEN
  SELECT * INTO root FROM automation.runs WHERE id=automation.gas_billing_scan_source(r.id);
  SELECT * INTO progress FROM automation.gas_billing_scan_progress WHERE profile_id=p.id;
  RETURN jsonb_build_object('discovery',automation.gas_billing_enrollment_source(p.id),'sourceRunId',root.id,
   'context',jsonb_build_object('contextId',source,'asOf',root.due_at,'businessDate',root.input_business_on,'snapshotId',NULL),
   'after',CASE WHEN progress.after_trade_id IS NOT NULL THEN jsonb_build_object('tradeId',progress.after_trade_id,'cashSlot',progress.after_cash_slot,'day',progress.after_day) END);
 END IF;
 RETURN jsonb_build_object('definition',automation.lifecycle_definition(p),
  'context',jsonb_build_object('contextId',source,'asOf',CASE WHEN p.handler='gas_billing' THEN gas.evaluation_at ELSE anchor.at END,'businessDate',CASE WHEN p.handler='gas_billing' THEN gas.business_date ELSE anchor.business_date END,'snapshotId',p.close_id),'mode',mode);
END$function$;

CREATE OR REPLACE FUNCTION automation.require_lifecycle_action_scope(catalog uuid, kind text, body jsonb, writing boolean)
 RETURNS void
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'pg_catalog'
AS $function$
DECLARE token uuid;r automation.runs;j automation.jobs;p automation.lifecycle_profiles;source security.operation_read_coordinates;anchor market_data.market_closes;gas automation.lifecycle_gas_sources;at timestamptz;business_date date;mode text;BEGIN
 SELECT q.id INTO token FROM security.request_contexts q JOIN automation.pilot_run_contexts b ON b.context_id=q.id
  JOIN automation.runs occurrence ON occurrence.id=b.run_id JOIN automation.jobs task ON task.id=occurrence.job_id
  WHERE q.runtime_login=session_user AND q.backend_pid=pg_backend_pid() AND q.transaction_id=pg_current_xact_id_if_assigned() AND task.operation='lifecycle_action_v1';
 IF NOT FOUND THEN RETURN;END IF;
 r=automation.lock_lifecycle_run();SELECT * INTO j FROM automation.jobs WHERE id=r.job_id;SELECT * INTO p FROM automation.lifecycle_profiles WHERE id=j.lifecycle_profile_id;
 IF p.handler IN('gas_billing_scope','lifecycle_close_sweep') THEN RAISE EXCEPTION 'lifecycle_schedule_scope' USING ERRCODE='42501';END IF;
 source=automation.occurrence_read_inputs();
 IF p.handler='gas_billing' THEN
  SELECT * INTO gas FROM automation.lifecycle_gas_sources WHERE profile_id=p.id;at=gas.evaluation_at;business_date=gas.business_date;
 ELSE
  SELECT * INTO anchor FROM market_data.market_closes WHERE(catalog_id,id)=(p.catalog_id,p.close_id);at=anchor.at;business_date=anchor.business_date;
 END IF;
 SELECT policy.mode INTO mode FROM lifecycle.action_policies policy WHERE(policy.catalog_id,policy.id,policy.revision)=(p.catalog_id,p.policy_id,p.policy_revision);
 PERFORM automation.require_lifecycle_settings(p);
 IF source.id IS NULL OR catalog IS DISTINCT FROM p.catalog_id OR kind IS DISTINCT FROM p.action OR body->>'action' IS DISTINCT FROM p.action
  OR(body->>'operationId')::uuid IS DISTINCT FROM r.id OR(body->>'policyId')::uuid IS DISTINCT FROM p.policy_id OR(body->>'policyRevision')::integer IS DISTINCT FROM p.policy_revision
  OR(body#>>'{target,handler}') IS DISTINCT FROM p.handler OR(body#>>'{target,scopeId}')::uuid IS DISTINCT FROM p.trade_id OR(body#>>'{target,bindingId}')::uuid IS DISTINCT FROM p.binding_id
  OR(body#>>'{context,contextId}')::uuid IS DISTINCT FROM source.id OR(body#>>'{context,asOf}')::timestamptz IS DISTINCT FROM at
  OR(body#>>'{context,businessDate}')::date IS DISTINCT FROM business_date OR mode NOT IN('review','automatic') OR mode IS NULL
  OR(body->>'automatic')::boolean IS DISTINCT FROM(mode='automatic') OR(writing AND mode<>'automatic')
 THEN RAISE EXCEPTION 'lifecycle_schedule_scope' USING ERRCODE='42501';END IF;
 IF p.handler='futures' THEN
  IF(body#>>'{selection,expectedRevision}')::integer IS DISTINCT FROM p.future_revision OR(body#>>'{selection,throughOccurrence}')::uuid IS DISTINCT FROM p.occurrence_id
   OR body#>'{selection,correctionDue}' IS DISTINCT FROM '[]'::jsonb THEN RAISE EXCEPTION 'lifecycle_schedule_scope' USING ERRCODE='42501';END IF;
 ELSIF p.handler='listed_option' THEN
  IF(body#>>'{selection,profileRevision}')::integer IS DISTINCT FROM p.option_profile_revision OR(body#>>'{selection,evidenceId}')::uuid IS DISTINCT FROM p.trade_id
   OR body#>'{selection,lots}' IS DISTINCT FROM 'null'::jsonb THEN RAISE EXCEPTION 'lifecycle_schedule_scope' USING ERRCODE='42501';END IF;
 ELSIF p.handler='financial_swap' THEN
  IF(body#>>'{selection,profileId}')::uuid IS DISTINCT FROM p.swap_profile_id OR(body#>>'{selection,profileRevision}')::integer IS DISTINCT FROM p.swap_profile_revision
   OR(body#>>'{selection,snapshotId}')::uuid IS DISTINCT FROM p.close_id OR(body#>>'{selection,determination,preview,expectedRevision}')::integer IS DISTINCT FROM p.swap_revision
   OR body#>'{selection,determination,correctionDueAt}' IS DISTINCT FROM 'null'::jsonb OR body#>'{selection,payment}' IS DISTINCT FROM 'null'::jsonb
  THEN RAISE EXCEPTION 'lifecycle_schedule_scope' USING ERRCODE='42501';END IF;
 ELSIF p.handler='gas_billing' THEN
  IF body#>'{selection,billing}' IS DISTINCT FROM jsonb_build_object('tradeId',p.trade_id,'expectedRevision',(SELECT head.revision FROM trading.gas_trade_revisions head WHERE(head.catalog_id,head.trade_id)=(p.catalog_id,p.trade_id)
    AND security.ppa_visible_at(head.catalog_id,head.publication_order,head.effective_at,source.id,at) ORDER BY head.revision DESC LIMIT 1),'cashSlot',gas.cash_slot,'day',gas.day,
    'selectionPolicy',gas.selection_policy,'profile',gas.billing_profile,'decimalPlaces',gas.decimal_places,'roundingPolicy',gas.rounding_policy)
   OR body#>>'{selection,processingConvention}' IS DISTINCT FROM gas.processing_convention OR body#>>'{selection,scheduledPolicy}' IS DISTINCT FROM gas.scheduled_policy
   OR body#>'{selection,expectedPreviousId}' IS DISTINCT FROM 'null'::jsonb OR body#>'{selection,correctionDueAt}' IS DISTINCT FROM 'null'::jsonb
   OR body#>'{selection,reason}' IS DISTINCT FROM 'null'::jsonb
  THEN RAISE EXCEPTION 'lifecycle_schedule_scope' USING ERRCODE='42501';END IF;
 ELSE RAISE EXCEPTION 'lifecycle_schedule_scope' USING ERRCODE='42501';END IF;
END$function$;

CREATE OR REPLACE FUNCTION automation.publish_lifecycle_result(mode text, proposal jsonb, outcome jsonb)
 RETURNS jsonb
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'pg_catalog'
AS $function$
DECLARE r automation.runs;j automation.jobs;p automation.lifecycle_profiles;token uuid;source security.operation_read_coordinates;saved_mode text;BEGIN
 r=automation.lock_lifecycle_run();SELECT * INTO j FROM automation.jobs WHERE id=r.job_id;SELECT * INTO p FROM automation.lifecycle_profiles WHERE id=j.lifecycle_profile_id;
 PERFORM automation.require_lifecycle_settings(p);
 SELECT q.id INTO token FROM security.request_contexts q WHERE q.runtime_login=session_user AND q.backend_pid=pg_backend_pid() AND q.transaction_id=pg_current_xact_id_if_assigned();
 source=automation.occurrence_read_inputs();
 SELECT a.mode INTO saved_mode FROM lifecycle.action_policies a WHERE(a.catalog_id,a.id,a.revision)=(p.catalog_id,p.policy_id,p.policy_revision);
 IF p.handler IN('gas_billing_scope','lifecycle_close_sweep') THEN saved_mode='discovery';END IF;
 IF source.id IS NULL OR saved_mode IS DISTINCT FROM mode OR source.catalog_id IS DISTINCT FROM p.catalog_id OR EXISTS(SELECT 1 FROM automation.lifecycle_results WHERE run_id=r.id)
 THEN RAISE EXCEPTION 'lifecycle_schedule_result';END IF;
 IF mode='discovery' AND p.handler='lifecycle_close_sweep' THEN PERFORM automation.require_close_sweep_scan_result(r.id,outcome);
 ELSIF mode='discovery' THEN PERFORM automation.require_gas_billing_scan_result(r.id,outcome);END IF;
 IF mode='review' THEN PERFORM automation.require_lifecycle_review(p,r,source,proposal);END IF;
 INSERT INTO automation.lifecycle_results VALUES(r.id,token,p.catalog_id,source.id,mode,proposal,outcome,CASE WHEN mode='automatic' THEN r.id END,clock_timestamp());
 RETURN jsonb_build_object('runId',r.id,'mode',mode,'sourceContextId',source.id,'state',CASE mode WHEN 'manual' THEN 'manual_required' WHEN 'review' THEN 'review_required' ELSE 'executed' END);
END$function$;

CREATE OR REPLACE FUNCTION automation.finish_lifecycle_result()
 RETURNS trigger
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'pg_catalog'
AS $function$
DECLARE r automation.runs;j automation.jobs;p automation.lifecycle_profiles;token uuid;source security.operation_read_coordinates;command lifecycle.commands;body jsonb;cycle_at timestamptz;sweep_scan automation.close_sweep_scan_results;BEGIN
 -- Product writers queue their native financial seals before the shared
 -- command. This result is inserted last and transitions the occurrence only
 -- after those seals and the required-result link have passed at commit.
 r=automation.lock_lifecycle_run();SELECT * INTO j FROM automation.jobs WHERE id=r.job_id;SELECT * INTO p FROM automation.lifecycle_profiles WHERE id=j.lifecycle_profile_id;
 SELECT q.id INTO token FROM security.request_contexts q WHERE q.runtime_login=session_user AND q.backend_pid=pg_backend_pid() AND q.transaction_id=pg_current_xact_id_if_assigned();
 source=automation.occurrence_read_inputs();
 PERFORM automation.require_lifecycle_settings(p);
 IF(r.id,token,p.catalog_id,source.id) IS DISTINCT FROM(NEW.run_id,NEW.execution_context_id,NEW.catalog_id,NEW.source_context_id)
  OR NEW.mode IS DISTINCT FROM(CASE WHEN p.handler IN('gas_billing_scope','lifecycle_close_sweep') THEN 'discovery' ELSE (SELECT a.mode FROM lifecycle.action_policies a WHERE(a.catalog_id,a.id,a.revision)=(p.catalog_id,p.policy_id,p.policy_revision)) END)
 THEN RAISE EXCEPTION 'lifecycle_schedule_result';END IF;
 IF NEW.mode='discovery' AND p.handler='lifecycle_close_sweep' THEN PERFORM automation.require_close_sweep_scan_result(r.id,NEW.outcome);
 ELSIF NEW.mode='discovery' THEN PERFORM automation.require_gas_billing_scan_result(r.id,NEW.outcome);END IF;
 IF NEW.mode='review' THEN PERFORM automation.require_lifecycle_review(p,r,source,NEW.proposal);END IF;
 IF NEW.mode<>'automatic' AND EXISTS(SELECT 1 FROM lifecycle.commands c WHERE(c.catalog_id,c.operation_id)=(NEW.catalog_id,r.id))
 THEN RAISE EXCEPTION 'lifecycle_schedule_result';END IF;
 IF NEW.mode='automatic' THEN
  SELECT * INTO command FROM lifecycle.commands c WHERE(c.catalog_id,c.operation_id)=(NEW.catalog_id,NEW.command_id);body=command.request;
  IF command.operation_id IS NULL OR(command.kind,command.policy_id,command.policy_revision) IS DISTINCT FROM(p.action,p.policy_id,p.policy_revision)
   OR command.actor_id IS DISTINCT FROM(SELECT actor_id FROM security.request_contexts WHERE id=token)
   OR command.outcome IS DISTINCT FROM NEW.outcome OR(body#>>'{operationId}')::uuid IS DISTINCT FROM r.id
   OR(body#>>'{context,contextId}')::uuid IS DISTINCT FROM source.id
   OR(body#>>'{target,scopeId}')::uuid IS DISTINCT FROM p.trade_id OR(body#>>'{target,bindingId}')::uuid IS DISTINCT FROM p.binding_id OR body#>>'{target,handler}' IS DISTINCT FROM p.handler
  THEN RAISE EXCEPTION 'lifecycle_schedule_result';END IF;
 END IF;
 UPDATE automation.runs SET state='succeeded',finished_at=clock_timestamp(),error_code=NULL WHERE id=r.id;
 IF p.handler='lifecycle_close_sweep' THEN
  -- More of this close, or another close, follows in a second; a deferred page retries in a minute.
  SELECT * INTO STRICT sweep_scan FROM automation.close_sweep_scan_results WHERE run_id=r.id;
  UPDATE automation.jobs SET state='active',version=version+1,next_due_at=CASE WHEN sweep_scan.backpressure THEN clock_timestamp()+interval '60 seconds'
   WHEN sweep_scan.more THEN clock_timestamp()+interval '1 second'
   ELSE r.due_at+(floor(extract(epoch FROM(clock_timestamp()-r.due_at))/j.interval_seconds)+1)*j.interval_seconds*interval '1 second' END WHERE id=j.id;
 ELSIF p.handler='gas_billing_scope' AND EXISTS(SELECT 1 FROM automation.gas_billing_scan_progress WHERE profile_id=p.id AND source_run_id IS NOT NULL) THEN
  UPDATE automation.jobs SET state='active',version=version+1,next_due_at=clock_timestamp()+
   CASE WHEN(SELECT backpressure FROM automation.gas_billing_scan_results WHERE run_id=r.id) THEN interval '60 seconds' ELSE interval '1 second' END WHERE id=j.id;
 ELSIF p.handler='gas_billing_scope' AND j.interval_seconds IS NOT NULL THEN
  SELECT root.due_at INTO STRICT cycle_at FROM automation.gas_billing_scan_results scan JOIN automation.runs root ON root.id=scan.source_run_id WHERE scan.run_id=r.id;
  UPDATE automation.jobs SET state='active',version=version+1,
   next_due_at=cycle_at+(floor(extract(epoch FROM(clock_timestamp()-cycle_at))/j.interval_seconds)+1)*j.interval_seconds*interval '1 second' WHERE id=j.id;
 ELSE UPDATE automation.jobs SET state='completed',version=version+1 WHERE id=j.id;END IF;
 INSERT INTO automation.audit(job_id,run_id,actor_id,action,recorded_at,fence) VALUES(j.id,r.id,(SELECT actor_id FROM security.request_contexts WHERE id=token),'completed',clock_timestamp(),r.fence);
 RETURN NEW;
END$function$;

CREATE OR REPLACE FUNCTION automation.create_lifecycle_job_scoped(catalog uuid, request jsonb, parent_run uuid)
 RETURNS jsonb
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'pg_catalog'
AS $function$
DECLARE gas automation.lifecycle_gas_sources;g jsonb=request#>'{definition,settings,gasSource}';processing_at timestamptz;c security.request_contexts;p automation.lifecycle_profiles;j automation.jobs;anchor market_data.market_closes;
 schedule jsonb=request->'schedule';definition jsonb=request->'definition';target jsonb=definition->'target';settings jsonb=definition->'settings';previous automation.commands;
 candidate jsonb;permission text;bounds jsonb='{}';until_at timestamptz;response jsonb;operation uuid;checked_at timestamptz=clock_timestamp();generation bigint;parent automation.jobs;enrollment automation.gas_billing_enrollments;assessment automation.gas_billing_assessments;
BEGIN
 -- Candidates are captured before the first epoch/publication/principal wait.
 SELECT e.generation INTO generation FROM security.epoch e;
 FOREACH permission IN ARRAY ARRAY['RunJobs','ReadMarketData','ReadTrades','BookTrade','AmendTrade','ReadGasOwnedHoldings','RecordGasOwnedHoldings'] LOOP
  bounds=bounds||jsonb_build_object(permission,CASE WHEN security.has_permission(permission) THEN security.authority_until(permission) ELSE '-infinity'::timestamptz END);
 END LOOP;
 IF jsonb_typeof(request) IS DISTINCT FROM 'object' OR request-ARRAY['schedule','definition']<>'{}'::jsonb
  OR jsonb_typeof(schedule) IS DISTINCT FROM 'object' OR schedule-ARRAY['requestId','name','operation','dueAt','expiresAt','intervalSeconds','timeZone','misfire','overlap','timeoutSeconds','maximumAttempts','profileId','profileVersion']<>'{}'::jsonb
  OR NOT(schedule ?& ARRAY['requestId','name','operation','dueAt','expiresAt','intervalSeconds','timeZone','misfire','overlap','timeoutSeconds','maximumAttempts','profileId','profileVersion'])
  OR jsonb_typeof(definition) IS DISTINCT FROM 'object' OR definition-ARRAY['closeId','target','action','occurrenceId','policyId','policyRevision','knowledgePolicy','settingsPolicy','inputPolicy','settings']<>'{}'::jsonb
  OR NOT(definition ?& ARRAY['closeId','target','action','occurrenceId','policyId','policyRevision','knowledgePolicy','settingsPolicy','inputPolicy','settings'])
  OR jsonb_typeof(target) IS DISTINCT FROM 'object' OR target-ARRAY['handler','scopeId','bindingId']<>'{}'::jsonb OR NOT(target ?& ARRAY['handler','scopeId','bindingId'])
  OR jsonb_typeof(settings) IS DISTINCT FROM 'object' OR settings-ARRAY['tradeRevision','optionProfileRevision','swapProfileId','swapProfileRevision','marginPolicyId','marginPolicyRevision','gasSource']<>'{}'::jsonb
  OR NOT(settings ?& ARRAY['tradeRevision','optionProfileRevision','swapProfileId','swapProfileRevision','marginPolicyId','marginPolicyRevision'])
  OR schedule->>'operation' IS DISTINCT FROM 'lifecycle_action_v1' OR schedule->'intervalSeconds' IS DISTINCT FROM 'null'::jsonb
  OR schedule->'profileId' IS DISTINCT FROM 'null'::jsonb OR schedule->'profileVersion' IS DISTINCT FROM 'null'::jsonb
  OR definition->>'knowledgePolicy' IS DISTINCT FROM 'current_knowledge_at_execution_v1'
  OR definition->>'settingsPolicy' IS DISTINCT FROM 'source_known_exact_action_settings_v1'
  OR definition->>'inputPolicy' IS DISTINCT FROM 'source_derived_only_no_cash_corrections_v1'
  OR(schedule->>'timeoutSeconds')::integer NOT BETWEEN 1 AND 30 THEN RAISE EXCEPTION 'lifecycle_schedule_source';END IF;
 IF target->>'handler'='gas_billing' THEN
  IF jsonb_typeof(g) IS DISTINCT FROM 'object' OR NOT(g?&ARRAY['cashSlot','day','processingConvention','businessDate','evaluationAt','selectionPolicy','billingProfile','decimalPlaces','roundingPolicy','scheduledPolicy'])
   OR g-ARRAY['cashSlot','day','processingConvention','businessDate','evaluationAt','selectionPolicy','billingProfile','decimalPlaces','roundingPolicy','scheduledPolicy']<>'{}'::jsonb
   OR definition->'closeId' IS DISTINCT FROM 'null'::jsonb
   OR g->>'day'!~'^[0-9]{4}-[0-9]{2}-[0-9]{2}$' OR(g->>'day')::date::text IS DISTINCT FROM g->>'day'
   OR g->>'businessDate'!~'^[0-9]{4}-[0-9]{2}-[0-9]{2}$' OR(g->>'businessDate')::date::text IS DISTINCT FROM g->>'businessDate'
   OR jsonb_typeof(g->'cashSlot') IS DISTINCT FROM 'number' OR jsonb_typeof(g->'decimalPlaces') IS DISTINCT FROM 'number'
  THEN RAISE EXCEPTION 'lifecycle_schedule_source';END IF;
 ELSIF settings?'gasSource' THEN RAISE EXCEPTION 'lifecycle_schedule_source';END IF;
 operation=(schedule->>'requestId')::uuid;
 IF operation IS NULL OR operation='00000000-0000-0000-0000-000000000000'::uuid THEN RAISE EXCEPTION 'lifecycle_schedule_source';END IF;
 c=automation.actor();
 IF parent_run IS NOT NULL AND (automation.lock_lifecycle_run()).id IS DISTINCT FROM parent_run THEN RAISE EXCEPTION 'gas_billing_dispatch_scope' USING ERRCODE='42501';END IF;
 IF NOT security.current_write_context() OR NOT security.market_access(catalog,'ReadMarketData') OR NOT security.has_permission('RunJobs') THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501';END IF;
 PERFORM 1 FROM security.epoch WHERE id=true FOR SHARE;
 PERFORM 1 FROM security.principals WHERE id=CASE WHEN parent_run IS NULL THEN c.actor_id ELSE(SELECT job.owner_id FROM automation.runs run JOIN automation.jobs job ON job.id=run.job_id WHERE run.id=parent_run) END FOR UPDATE;
 IF generation IS DISTINCT FROM(SELECT e.generation FROM security.epoch e) THEN RAISE EXCEPTION 'lifecycle_schedule_authority' USING ERRCODE='42501';END IF;
 c=automation.actor();
 SELECT * INTO previous FROM automation.commands x WHERE(x.tenant_id,x.workspace_id,x.actor_id,x.request_id)=(c.tenant_id,c.workspace_id,c.actor_id,operation);
 IF FOUND THEN
  IF previous.request IS DISTINCT FROM request THEN RAISE EXCEPTION 'job_conflict';END IF;
 ELSE
  SELECT * INTO previous FROM automation.commands x WHERE(x.tenant_id,x.workspace_id,x.actor_id)=(c.tenant_id,c.workspace_id,c.actor_id)
   AND x.request-'schedule'=create_lifecycle_job_scoped.request-'schedule' AND(x.request->'schedule')-'requestId'=schedule-'requestId' ORDER BY x.committed_at,x.request_id LIMIT 1;
 END IF;
 IF previous.job_id IS NOT NULL THEN
  -- Acknowledgement precedes every mutable source/settings lookup. It never
  -- re-enrolls old settings or rewinds the current financial state.
  SELECT * INTO j FROM automation.jobs WHERE id=previous.job_id;
  IF NOT automation.authorized(j) THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501';END IF;
  until_at=least(c.expires_at,j.expires_at);
  FOR permission IN SELECT unnest(automation.lifecycle_permissions(j.lifecycle_profile_id)) LOOP
   until_at=least(until_at,(bounds->>permission)::timestamptz);
  END LOOP;
  IF until_at<=clock_timestamp() THEN RAISE EXCEPTION 'lifecycle_schedule_authority' USING ERRCODE='42501';END IF;
  IF previous.request_id<>operation THEN
   INSERT INTO automation.commands VALUES(c.tenant_id,c.workspace_id,c.actor_id,operation,j.id,request,previous.response,clock_timestamp());
   INSERT INTO automation.lifecycle_commands VALUES(c.tenant_id,c.workspace_id,c.actor_id,operation,until_at);
  END IF;
  RETURN jsonb_build_object('outcome',previous.response,'authorityUntil',until_at);
 END IF;
 IF target->>'handler'<>'gas_billing' THEN
  SELECT * INTO anchor FROM market_data.market_closes a WHERE(a.catalog_id,a.id)=(catalog,(definition->>'closeId')::uuid) AND security.market_close_visible(a.catalog_id,a.id);
  IF anchor.id IS NULL THEN RAISE EXCEPTION 'lifecycle_schedule_source';END IF;
  processing_at=anchor.at;
 END IF;
 p.id=gen_random_uuid();p.catalog_id=catalog;p.tenant_id=c.tenant_id;p.workspace_id=c.workspace_id;p.close_id=anchor.id;
 p.handler=target->>'handler';p.action=definition->>'action';p.trade_id=(target->>'scopeId')::uuid;p.binding_id=(target->>'bindingId')::uuid;
 p.occurrence_id=(definition->>'occurrenceId')::uuid;p.policy_id=(definition->>'policyId')::uuid;p.policy_revision=(definition->>'policyRevision')::integer;
 p.knowledge_policy=definition->>'knowledgePolicy';p.settings_policy=definition->>'settingsPolicy';p.input_policy=definition->>'inputPolicy';
 p.option_profile_revision=(settings->>'optionProfileRevision')::integer;p.swap_profile_id=(settings->>'swapProfileId')::uuid;p.swap_profile_revision=(settings->>'swapProfileRevision')::integer;
 p.margin_policy_id=(settings->>'marginPolicyId')::uuid;p.margin_policy_revision=(settings->>'marginPolicyRevision')::integer;
 IF(p.handler,p.action)=('futures','futures.margin') THEN
  p.future_revision=(settings->>'tradeRevision')::integer;
  SELECT m.definition_revision_id INTO p.definition_revision_id FROM settlement_data.futures_margin_adoptions a
   JOIN trading.trade_revisions r ON(r.catalog_id,r.trade_id,r.revision,r.binding_id)=(a.catalog_id,a.trade_id,p.future_revision,a.binding_id)
   JOIN settlement_data.futures_margin_policies m ON(m.catalog_id,m.id,m.revision)=(a.catalog_id,a.policy_id,a.policy_revision)
   WHERE(a.catalog_id,a.trade_id,a.binding_id,a.policy_id,a.policy_revision)=(catalog,p.trade_id,p.binding_id,p.margin_policy_id,p.margin_policy_revision)
    AND EXISTS(SELECT 1 FROM settlement_data.futures_margin_policy_occurrences o WHERE(o.catalog_id,o.policy_id,o.policy_revision,o.id)=(a.catalog_id,a.policy_id,a.policy_revision,p.occurrence_id) AND o.at<=anchor.at);
 ELSIF(p.handler,p.action)=('listed_option','option.expiry') THEN
  p.option_revision=(settings->>'tradeRevision')::integer;
  SELECT selected.definition_revision_id INTO p.definition_revision_id FROM lifecycle.option_profiles selected
   JOIN trading.futures_option_trade_revisions r ON(r.catalog_id,r.trade_id,r.revision)=(selected.catalog_id,selected.trade_id,selected.option_revision)
   JOIN market_data.contracts contract ON(contract.catalog_id,contract.revision_id,contract.id)=(r.catalog_id,r.definition_revision_id,r.contract_id)
   WHERE(selected.catalog_id,selected.trade_id,selected.action,selected.revision,selected.option_revision,selected.policy_id,selected.policy_revision,selected.margin_policy_id,selected.margin_policy_revision,r.option_instrument_id)=
    (catalog,p.trade_id,p.action,p.option_profile_revision,p.option_revision,p.policy_id,p.policy_revision,p.margin_policy_id,p.margin_policy_revision,p.binding_id)
    AND contract.expiry_at<=anchor.at;
 ELSIF(p.handler,p.action)=('financial_swap','swap.determine') THEN
  p.swap_revision=(settings->>'tradeRevision')::integer;
  SELECT anchor.definition_revision_id INTO p.definition_revision_id FROM lifecycle.swap_profiles selected
   JOIN trading.swap_trade_revisions r ON(r.catalog_id,r.trade_id,r.revision)=(selected.catalog_id,selected.trade_id,selected.origin_revision)
   WHERE(selected.catalog_id,selected.id,selected.revision,selected.trade_id,selected.origin_revision,selected.action,selected.policy_id,selected.policy_revision,r.binding_id)=
    (catalog,p.swap_profile_id,p.swap_profile_revision,p.trade_id,p.swap_revision,p.action,p.policy_id,p.policy_revision,p.binding_id)
    AND automation.lifecycle_swap_occurrence(p)=p.occurrence_id;
 ELSIF(p.handler,p.action)=('gas_billing','gas.bill_daily') THEN
  p.gas_revision=(settings->>'tradeRevision')::integer;
  gas.profile_id=p.id;gas.catalog_id=catalog;gas.trade_id=p.trade_id;gas.instrument_id=p.binding_id;gas.trade_revision=p.gas_revision;
  gas.cash_slot=(g->>'cashSlot')::integer;gas.day=(g->>'day')::date;gas.processing_convention=g->>'processingConvention';
  gas.business_date=(g->>'businessDate')::date;gas.evaluation_at=settlement_data.futures_margin_utc_instant(g->>'evaluationAt');
  gas.selection_policy=g->>'selectionPolicy';gas.billing_profile=g->>'billingProfile';gas.decimal_places=(g->>'decimalPlaces')::integer;
  gas.rounding_policy=g->>'roundingPolicy';gas.scheduled_policy=g->>'scheduledPolicy';processing_at=gas.evaluation_at;
  SELECT m.definition_revision_id INTO p.definition_revision_id FROM trading.gas_component_terms m WHERE(m.catalog_id,m.instrument_id,m.slot)=(catalog,p.binding_id,gas.cash_slot);
  -- A new job names the latest revision and the occurrence of the binding it bills. A job saved under an earlier
  -- revision or the unbound identity keeps it; no new one is made that way.
  IF p.gas_revision IS DISTINCT FROM(SELECT max(latest.revision) FROM trading.gas_trade_revisions latest WHERE(latest.catalog_id,latest.trade_id)=(catalog,p.trade_id))
   OR p.occurrence_id IS DISTINCT FROM substr(encode(sha256(convert_to('gas_daily_billing_v2/'||catalog::text||'/'||p.trade_id::text||'/'||p.binding_id::text||'/'||gas.cash_slot::text||'/'||to_char(gas.day,'YYYY-MM-DD'),'UTF8')),'hex'),1,32)::uuid
  THEN RAISE EXCEPTION 'lifecycle_schedule_settings';END IF;
 ELSE RAISE EXCEPTION 'lifecycle_schedule_source';END IF;
 IF p.definition_revision_id IS NULL OR(p.handler<>'gas_billing' AND p.definition_revision_id<>anchor.definition_revision_id) THEN RAISE EXCEPTION 'lifecycle_schedule_source';END IF;
 IF p.handler<>'gas_billing' THEN PERFORM automation.require_lifecycle_settings(p);END IF;
 IF NOT EXISTS(SELECT 1 FROM lifecycle.action_policies a WHERE(a.catalog_id,a.id,a.revision,a.action)=(catalog,p.policy_id,p.policy_revision,p.action)
   AND a.from_at<=processing_at AND processing_at<a.until_at) THEN RAISE EXCEPTION 'lifecycle_schedule_settings';END IF;
  IF parent_run IS NOT NULL AND(SELECT scope.handler FROM automation.runs run JOIN automation.jobs job ON job.id=run.job_id
   JOIN automation.lifecycle_profiles scope ON scope.id=job.lifecycle_profile_id WHERE run.id=parent_run)='lifecycle_close_sweep' THEN
   -- A close sweep's child is the exact ready assessment of its run (D493).
   parent=automation.close_sweep_dispatch_parent(catalog,definition,schedule);
  ELSIF parent_run IS NOT NULL THEN
   parent=automation.gas_billing_dispatch_parent(catalog,definition);
   SELECT * INTO enrollment FROM automation.gas_billing_enrollments WHERE profile_id=parent.lifecycle_profile_id;
   SELECT * INTO assessment FROM automation.gas_billing_assessments WHERE run_id=parent_run AND(trade_id,cash_slot,day)=(p.trade_id,gas.cash_slot,gas.day);
   IF parent.id IS NULL OR enrollment.profile_id IS NULL OR assessment.run_id IS NULL
    OR(schedule->>'timeoutSeconds')::integer IS DISTINCT FROM enrollment.child_timeout_seconds
    OR(schedule->>'maximumAttempts')::integer IS DISTINCT FROM enrollment.child_maximum_attempts
    OR(schedule->>'expiresAt')::timestamptz IS DISTINCT FROM parent.expires_at
    OR(schedule->>'dueAt')::timestamptz>clock_timestamp()
    OR(SELECT count(*) FROM automation.gas_billing_children WHERE assessment_run_id=parent_run)>=enrollment.dispatch_limit
   THEN RAISE EXCEPTION 'gas_billing_dispatch_scope' USING ERRCODE='42501';END IF;
  END IF;
  IF parent.id IS NOT NULL THEN PERFORM 1 FROM security.principals WHERE id=parent.owner_id FOR UPDATE;END IF;
  IF(SELECT count(*) FROM automation.jobs WHERE owner_id=coalesce(parent.owner_id,c.actor_id) AND(state IN('active','paused','blocked') OR EXISTS(SELECT 1 FROM automation.runs r WHERE r.job_id=jobs.id AND r.state IN('running','cancellation_requested'))))>=64 THEN RAISE EXCEPTION 'job_limit';END IF;
  INSERT INTO automation.lifecycle_profiles SELECT(p).*;
  IF p.handler='gas_billing' THEN
   INSERT INTO automation.lifecycle_gas_sources SELECT(gas).*;
   PERFORM automation.require_lifecycle_settings(p);
  END IF;
  IF p.handler='futures' THEN INSERT INTO automation.lifecycle_future_targets VALUES(p.id,catalog,p.trade_id,p.binding_id,p.margin_policy_id,p.margin_policy_revision,p.occurrence_id);END IF;
  j.id=gen_random_uuid();j.tenant_id=c.tenant_id;j.workspace_id=c.workspace_id;j.owner_id=c.actor_id;j.delegation_id=c.delegation_id;
  IF parent.id IS NOT NULL THEN j.owner_id=parent.owner_id;j.delegation_id=parent.delegation_id;END IF;
  j.name=schedule->>'name';j.operation=schedule->>'operation';j.state='active';j.version=1;j.next_due_at=settlement_data.futures_margin_utc_instant(schedule->>'dueAt');j.expires_at=settlement_data.futures_margin_utc_instant(schedule->>'expiresAt');
  j.interval_seconds=NULL;j.time_zone=schedule->>'timeZone';j.misfire=schedule->>'misfire';j.overlap_policy=schedule->>'overlap';j.timeout_seconds=(schedule->>'timeoutSeconds')::integer;j.maximum_attempts=(schedule->>'maximumAttempts')::integer;
  j.lifecycle_profile_id=p.id;j.created_at=clock_timestamp();j.last_reconciled_at='-infinity';
  IF j.expires_at<=clock_timestamp() OR j.expires_at<=j.next_due_at OR j.expires_at>clock_timestamp()+interval '366 days' OR j.next_due_at<clock_timestamp()-interval '1 day'
   OR NOT automation.authorized(j) THEN RAISE EXCEPTION 'lifecycle_schedule_source';END IF;
  INSERT INTO automation.jobs SELECT(j).*;
  IF parent_run IS NOT NULL AND EXISTS(SELECT 1 FROM automation.close_sweep_assessments a WHERE a.run_id=parent_run) THEN
   INSERT INTO automation.close_sweep_children SELECT j.id,a.profile_id,a.catalog_id,a.close_id,a.run_id,a.action,a.trade_id,a.binding_id,a.occurrence_id
    FROM automation.close_sweep_assessments a WHERE a.run_id=parent_run AND(a.action,a.trade_id,a.binding_id,a.occurrence_id)=(p.action,p.trade_id,p.binding_id,p.occurrence_id);
  ELSIF parent_run IS NOT NULL THEN
   INSERT INTO automation.gas_billing_children VALUES(j.id,enrollment.profile_id,catalog,parent_run,automation.gas_billing_scan_source(parent_run),
    assessment.trade_id,assessment.cash_slot,assessment.day,assessment.manual_revision_id,assessment.facility_target_id,assessment.scheduled_revision_id,assessment.trade_revision);
  END IF;
 until_at=least(c.expires_at,j.expires_at);
 FOR permission IN SELECT unnest(automation.lifecycle_permissions(j.lifecycle_profile_id)) LOOP
  until_at=least(until_at,(bounds->>permission)::timestamptz);
 END LOOP;
 IF until_at<=clock_timestamp() OR NOT automation.authorized(j) THEN RAISE EXCEPTION 'lifecycle_schedule_authority' USING ERRCODE='42501';END IF;
 response=automation.description(j)||jsonb_build_object('lifecycle',definition);
 INSERT INTO automation.commands VALUES(c.tenant_id,c.workspace_id,c.actor_id,operation,j.id,request,response,clock_timestamp());
 INSERT INTO automation.audit(job_id,actor_id,action,recorded_at) VALUES(j.id,c.actor_id,'created',clock_timestamp());
 INSERT INTO automation.lifecycle_commands VALUES(c.tenant_id,c.workspace_id,c.actor_id,operation,until_at);
 RETURN jsonb_build_object('outcome',response,'authorityUntil',until_at);
END$function$;

CREATE OR REPLACE FUNCTION security.trading_access(catalog uuid, permission text)
 RETURNS boolean
 LANGUAGE sql
 SECURITY DEFINER
 SET search_path TO 'pg_catalog'
AS $function$
 SELECT security.has_permission(permission) AND security.market_access(catalog,'ReadMarketData') AND (permission NOT IN('AmendTrade','BookTrade','RecordGasOwnedHoldings','ConfigureGasOwnedHoldings') OR NOT automation.gas_billing_discovery_context());
$function$;

CREATE OR REPLACE FUNCTION automation.lifecycle_job_result(job uuid)
 RETURNS jsonb
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'pg_catalog'
AS $function$
DECLARE j automation.jobs;p automation.lifecycle_profiles;result jsonb;until_at timestamptz;gas_until timestamptz;BEGIN
 until_at=least(security.authority_until('ReadMarketData'),security.authority_until('ReadTrades'));
 gas_until=CASE WHEN security.has_permission('ReadGasOwnedHoldings') THEN security.authority_until('ReadGasOwnedHoldings') ELSE '-infinity'::timestamptz END;
 PERFORM automation.require_lifecycle_job_result(job,until_at);
 SELECT * INTO j FROM automation.jobs WHERE id=job;
 IF j.operation IS DISTINCT FROM 'lifecycle_action_v1' OR NOT automation.can_view(j.tenant_id,j.workspace_id,j.owner_id) OR NOT automation.authorized(j)
 THEN RAISE EXCEPTION 'job_denied' USING ERRCODE='42501';END IF;
 SELECT * INTO p FROM automation.lifecycle_profiles WHERE id=j.lifecycle_profile_id;
 IF 'ReadGasOwnedHoldings'=ANY(automation.lifecycle_permissions(p.id)) THEN until_at=least(until_at,gas_until);END IF;
 PERFORM automation.require_lifecycle_job_result(job,until_at);
 SELECT jsonb_build_object('job',automation.description(j),'close',(SELECT jsonb_build_object('id',c.id,'name',c.name,'at',c.at,'businessDate',c.business_date) FROM market_data.market_closes c WHERE(c.catalog_id,c.id)=(p.catalog_id,p.close_id)),'definition',automation.lifecycle_definition(p),
  'results',coalesce((SELECT jsonb_agg(jsonb_build_object('runId',r.run_id,'sourceContextId',r.source_context_id,'knownAt',(SELECT t.known_at FROM LATERAL security.knowledge_from_inputs(r.catalog_id,r.source_business_on,r.source_known_at,r.source_system_id,r.source_timeline) t WHERE(t.catalog_id,t.id)=(r.catalog_id,r.source_context_id)),'mode',r.mode,'proposal',r.proposal,'outcome',r.outcome,'recordedAt',r.recorded_at) ORDER BY r.recorded_at,r.run_id)
   FROM (SELECT saved.* FROM automation.lifecycle_results saved JOIN automation.runs occurrence ON occurrence.id=saved.run_id WHERE occurrence.job_id=j.id ORDER BY saved.recorded_at DESC,saved.run_id LIMIT 100) r),'[]'::jsonb)) INTO result;
 IF p.handler='gas_billing_scope' THEN result=result||jsonb_build_object('scope',automation.gas_billing_scope_report(j.id));END IF;
 IF p.handler='lifecycle_close_sweep' THEN result=result||jsonb_build_object('sweep',automation.close_sweep_report(j.id));END IF;
 PERFORM automation.require_lifecycle_job_result(job,until_at);
 RETURN jsonb_build_object('outcome',result,'authorityUntil',until_at);
END$function$;

DO $$DECLARE f record;BEGIN
 FOR f IN SELECT p.oid::regprocedure signature,p.proname FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
  WHERE n.nspname='automation' AND p.proname IN('close_sweep_source','require_close_sweep_enrollment','close_sweep_close','close_sweep_candidates','close_sweep_scan_outcome','require_close_sweep_scan_result','close_sweep_dispatch_parent','run_close_sweep_page','close_sweep_report','seal_close_sweep_scan','seal_close_sweep_child','save_close_sweep_enrollment','close_sweep_choices') LOOP
  EXECUTE format('ALTER FUNCTION %s OWNER TO openetrm_security_owner',f.signature);
  EXECUTE format('REVOKE ALL ON FUNCTION %s FROM PUBLIC,openetrm_runtime,openetrm_risk_worker,openetrm_scheduler',f.signature);
  IF f.proname IN('save_close_sweep_enrollment','run_close_sweep_page','close_sweep_choices') THEN
   EXECUTE format('GRANT EXECUTE ON FUNCTION %s TO openetrm_runtime',f.signature);
  END IF;
 END LOOP;
END$$;
COMMIT;
