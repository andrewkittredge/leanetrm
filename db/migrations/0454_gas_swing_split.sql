-- D503: a running amendment may cut a swing period coupled by a total or a changed-day count when it states each binding's
-- own limits for that period. The kept binding's share is recorded with the amendment's revision; the successor states its
-- first period inside its restated right. A per-day total needs no statement: it covers the days each binding holds. Each
-- binding's elections and valuation use its own stated limits, and the kept binding's recorded elections stay feasible.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

-- A successor's own limits for its first period, as fractions of its reference quantity like the right's own totals.
ALTER TABLE trading.gas_swing_rights
 ADD COLUMN first_total_minimum trading.gas_swing_ratio,ADD COLUMN first_total_maximum trading.gas_swing_ratio,
 ADD COLUMN first_change_count integer CHECK(first_change_count>=0),
 ADD CHECK(limit_period='delivery_month' OR num_nonnulls(first_total_minimum,first_total_maximum,first_change_count)=0);

-- The limits a binding kept by an amendment states for its days of the period the effective day cut, recorded with that
-- amendment's revision. A later amendment that cuts the period again records the binding's next share.
CREATE TABLE trading.gas_swing_kept_limits(
 catalog_id uuid NOT NULL,trade_id uuid NOT NULL,revision integer NOT NULL,instrument_id uuid NOT NULL,ordinal integer NOT NULL,
 period_from date NOT NULL,total_minimum trading.gas_swing_ratio,total_maximum trading.gas_swing_ratio,
 change_count integer CHECK(change_count>=0),
 PRIMARY KEY(catalog_id,trade_id,revision,instrument_id,ordinal),
 FOREIGN KEY(catalog_id,trade_id,revision,instrument_id) REFERENCES trading.gas_revision_bindings(catalog_id,trade_id,revision,instrument_id),
 FOREIGN KEY(catalog_id,instrument_id,ordinal,period_from) REFERENCES trading.gas_swing_days(catalog_id,instrument_id,ordinal,day),
 CHECK(num_nonnulls(total_minimum,total_maximum,change_count)>0)
);
CREATE TRIGGER immutable_term BEFORE INSERT OR UPDATE OR DELETE ON trading.gas_swing_kept_limits FOR EACH ROW EXECUTE FUNCTION trading.guard_gas_component();
ALTER TABLE trading.gas_swing_kept_limits ENABLE ROW LEVEL SECURITY;
ALTER TABLE trading.gas_swing_kept_limits FORCE ROW LEVEL SECURITY;
CREATE POLICY owner_access ON trading.gas_swing_kept_limits TO openetrm_security_owner USING(true) WITH CHECK(true);
GRANT SELECT,INSERT ON trading.gas_swing_kept_limits TO openetrm_security_owner;

-- The limits stated for one period of a binding's right, named by the period's first retained day the binding holds: its
-- latest share of a period an amendment cut, else the right's own first period. No row: the right's own limits apply.
CREATE FUNCTION trading.gas_swing_stated_limits(catalog uuid,trade uuid,head integer,r trading.gas_swing_rights,period_from date,
 OUT stated boolean,OUT total_minimum trading.gas_swing_ratio,OUT total_maximum trading.gas_swing_ratio,OUT change_count integer)
RETURNS SETOF record LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 SELECT true,x.total_minimum,x.total_maximum,x.change_count FROM(
  SELECT k.revision AS priority,k.total_minimum,k.total_maximum,k.change_count FROM trading.gas_swing_kept_limits k
  WHERE(k.catalog_id,k.trade_id,k.instrument_id,k.ordinal,k.period_from)=(catalog,trade,r.instrument_id,r.ordinal,gas_swing_stated_limits.period_from)
   AND k.revision<=head
  UNION ALL
  SELECT 0,r.first_total_minimum,r.first_total_maximum,r.first_change_count
  WHERE num_nonnulls(r.first_total_minimum,r.first_total_maximum,r.first_change_count)>0 AND period_from=(SELECT min(d.day)
   FROM trading.gas_swing_days d WHERE(d.catalog_id,d.instrument_id,d.ordinal)=(catalog,r.instrument_id,r.ordinal)))x
 ORDER BY x.priority DESC LIMIT 1
$$;

-- The swing period coupled by a total or a changed-day count that runs on into the effective day while a binding of the
-- head revision, kept or earlier, governs days of it before that day. A binding that holds days from the effective day
-- too is cut now and states its share (keptCut); otherwise the period was cut before and its bindings keep their shares,
-- and only a successor whose swing source starts inside it states its first period. Of the bindings that govern such a
-- period, the one cut now is named, else the one holding its latest day before the effective day. The answer gives that
-- binding, its first and last held days of the period and those before the effective day, the period's own first and
-- last days and day count, the right's last day, the limits the binding applies to the period, as exact native
-- quantities, whether they are a statement, and the parts of them the binding states if cut now. Over every such period it
-- also gives the latest last day (successorUntil), inside which a successor's swing source starting there states its first
-- period, and the latest last day of a term among them (termThrough), past which a successor's swing source may not run.
-- A per-day total couples nothing: it follows the days each binding holds. Null when there is no such period.
CREATE FUNCTION trading.gas_swing_cut(catalog uuid,trade uuid,head integer,effective date) RETURNS jsonb
LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 SELECT jsonb_build_object('bindingId',r.instrument_id,'right',r.ordinal,'periodFrom',c.period_from,'periodThrough',c.period_through,
  'keptDays',c.kept_days,'periodDays',c.period_days,'periodStart',c.period_start,'periodEnd',c.period_end,'calendarDays',c.calendar_days,
  'keptCut',c.cuts,'stated',coalesce(l.stated,false),'successorUntil',c.successor_until,'termThrough',c.term_through,
  'limitPeriod',r.limit_period,'totalBasis',r.total_basis,'countRule',r.count_rule,
  'totalMinimum',trim_scale(trading.gas_swing_absolute(CASE WHEN r.total_basis='per_period_v1' AND l.stated THEN l.total_minimum ELSE r.total_minimum END,q.independent_quantity))::text,
  'totalMaximum',trim_scale(trading.gas_swing_absolute(CASE WHEN r.total_basis='per_period_v1' AND l.stated THEN l.total_maximum ELSE r.total_maximum END,q.independent_quantity))::text,
  'changeCount',CASE WHEN l.stated THEN l.change_count ELSE r.change_count END,
  'planningStep',trim_scale(trading.gas_swing_absolute(r.planning_step,q.independent_quantity))::text,
  'kept',CASE WHEN c.cuts THEN to_jsonb(array_remove(ARRAY[CASE WHEN r.total_basis='per_period_v1' AND r.total_minimum IS NOT NULL THEN 'totalMinimum' END,
   CASE WHEN r.total_basis='per_period_v1' AND r.total_maximum IS NOT NULL THEN 'totalMaximum' END,
   CASE WHEN r.change_count IS NOT NULL THEN 'changeCount' END],NULL)) ELSE '[]' END)
 FROM(SELECT b.instrument_id,x.ordinal,min(d.day) FILTER(WHERE h.held) AS period_from,max(d.day) FILTER(WHERE h.held) AS period_through,
    count(*) FILTER(WHERE h.held AND d.day<effective) AS kept_days,count(*) FILTER(WHERE h.held) AS period_days,
    min(d.day) AS period_start,max(d.day) AS period_end,count(*) AS calendar_days,bool_or(h.held AND d.day>=effective) AS cuts,
    max(max(d.day)) OVER() AS successor_until,max(CASE WHEN bool_or(x.limit_period='term') THEN max(d.day) END) OVER() AS term_through
   FROM trading.gas_bindings(catalog,trade,head) b JOIN trading.gas_swing_rights x ON(x.catalog_id,x.instrument_id)=(b.catalog_id,b.instrument_id)
   JOIN trading.gas_swing_days d ON(d.catalog_id,d.instrument_id,d.ordinal)=(x.catalog_id,x.instrument_id,x.ordinal)
   CROSS JOIN LATERAL(SELECT(b.coverage_from IS NULL OR b.coverage_from<=d.day) AND(b.coverage_to IS NULL OR d.day<b.coverage_to) AS held)h
   WHERE x.total_basis='per_period_v1' OR x.change_count IS NOT NULL
   GROUP BY b.instrument_id,x.ordinal,CASE WHEN x.limit_period='delivery_month' THEN date_trunc('month',d.day) END
   HAVING bool_or(h.held AND d.day<effective) AND effective<=max(d.day)
   ORDER BY bool_or(h.held AND d.day>=effective) DESC,max(d.day) FILTER(WHERE h.held AND d.day<effective) DESC LIMIT 1)c
 JOIN trading.gas_swing_rights r ON(r.catalog_id,r.instrument_id,r.ordinal)=(catalog,c.instrument_id,c.ordinal)
 JOIN trading.gas_component_terms q ON(q.catalog_id,q.instrument_id,q.slot)=(catalog,r.instrument_id,r.physical_slot)
 LEFT JOIN LATERAL trading.gas_swing_stated_limits(catalog,trade,head,r,c.period_from) l ON true
$$;

-- The statements a split needs: the kept binding's per-period totals and count for the cut period, and the successor's
-- for its first period when its restated right limits delivery months and its swing source starts inside the cut period,
-- to the period's own last day, after the first day of a month. A successor limiting its whole term states its share through its own term limits.
CREATE FUNCTION trading.gas_swing_split_fields(cut jsonb,successor jsonb,source jsonb) RETURNS jsonb
LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT CASE WHEN cut IS NOT NULL THEN jsonb_build_object('kept',cut->'kept','successor',
  CASE WHEN jsonb_typeof(successor)='object' AND successor->>'limitPeriod'='delivery_month'
   AND (source->>'deliveryFrom')::date<=(cut->>'successorUntil')::date AND extract(day FROM (source->>'deliveryFrom')::date)<>1 THEN
   to_jsonb(array_remove(ARRAY[CASE WHEN successor->>'totalBasis'='per_period_v1' AND jsonb_typeof(successor->'totalMinimum')='string' THEN 'totalMinimum' END,
    CASE WHEN successor->>'totalBasis'='per_period_v1' AND jsonb_typeof(successor->'totalMaximum')='string' THEN 'totalMaximum' END,
    CASE WHEN jsonb_typeof(successor->'changeCount')='number' THEN 'changeCount' END],NULL))
  ELSE '[]' END) END
$$;

-- The first missing, unexpected or malformed statement of a split, or null. Paired totals span at least one planning step.
-- A term coupled before the effective day and running on from it is not divided when the successor's swing source runs
-- past the term's last day, whether the term is cut now or kept its share at an earlier cut: no statement yet names the
-- share of a longer term.
CREATE FUNCTION trading.gas_swing_split_refusal(cut jsonb,kept jsonb,successor jsonb,source jsonb) RETURNS jsonb
LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog AS $$
DECLARE fields jsonb=trading.gas_swing_split_fields(cut,successor,source);part record;statement jsonb;allowed text[];key text;
 quantity constant text='^(0|[1-9][0-9]{0,23})([.][0-9]{1,18})?$';
BEGIN
 IF jsonb_typeof(successor)='object' AND (source->>'deliveryTo')::date>(cut->>'termThrough')::date+1
 THEN RETURN jsonb_build_object('code','gas_amendment_swing_extension','field','swingRights','through',cut->>'termThrough');END IF;
 FOR part IN SELECT * FROM(VALUES('keptSwingPeriod',kept,ARRAY(SELECT jsonb_array_elements_text(coalesce(fields->'kept','[]'))),cut->>'planningStep'),
   ('firstPeriod',successor->'firstPeriod',ARRAY(SELECT jsonb_array_elements_text(coalesce(fields->'successor','[]'))),successor->>'planningStep'))v(name,given,required,step)
 LOOP
  statement=nullif(part.given,'null');
  IF cardinality(part.required)=0 THEN
   IF statement IS NOT NULL THEN RETURN jsonb_build_object('code','gas_amendment_swing_split','field',part.name);END IF;
   CONTINUE;
  END IF;
  allowed=part.required||CASE WHEN part.name='keptSwingPeriod' THEN ARRAY['periodFrom'] ELSE '{}'::text[] END;
  IF jsonb_typeof(statement) IS DISTINCT FROM 'object' OR statement-allowed<>'{}' THEN
   RETURN jsonb_build_object('code','gas_amendment_swing_split','field',part.name);END IF;
  FOREACH key IN ARRAY allowed LOOP
   IF NOT statement ? key OR key='periodFrom' AND statement->>key IS DISTINCT FROM cut->>'periodFrom'
    OR key IN('totalMinimum','totalMaximum') AND(jsonb_typeof(statement->key)<>'string' OR statement->>key !~ quantity)
    OR key='changeCount' AND(jsonb_typeof(statement->key)<>'number' OR statement->>key !~ '^[0-9]{1,10}$')
   THEN RETURN jsonb_build_object('code','gas_amendment_swing_split','field',part.name||'.'||key);END IF;
  END LOOP;
  IF part.step ~ quantity AND(statement->>'totalMaximum')::numeric-(statement->>'totalMinimum')::numeric<part.step::numeric
  THEN RETURN jsonb_build_object('code','gas_amendment_swing_split','field',part.name||'.totalMaximum');END IF;
 END LOOP;
 RETURN NULL;
END$$;

-- Records the kept binding's statement with the amendment's revision and proves its recorded elections feasible within it at
-- every effective-time boundary, as an election command does (D457).
CREATE FUNCTION trading.save_gas_swing_kept(catalog uuid,trade uuid,head integer,effective date,kept jsonb) RETURNS void
LANGUAGE plpgsql SET search_path=pg_catalog AS $$
DECLARE cut jsonb=trading.gas_swing_cut(catalog,trade,head,effective);r trading.gas_swing_rights;ref numeric;
BEGIN
 IF cut IS NULL THEN RETURN;END IF;
 SELECT * INTO STRICT r FROM trading.gas_swing_rights WHERE(catalog_id,instrument_id,ordinal)=(catalog,(cut->>'bindingId')::uuid,(cut->>'right')::integer);
 SELECT independent_quantity INTO STRICT ref FROM trading.gas_component_terms WHERE(catalog_id,instrument_id,slot)=(catalog,r.instrument_id,r.physical_slot);
 IF nullif(kept,'null') IS NOT NULL THEN
  INSERT INTO trading.gas_swing_kept_limits VALUES(catalog,trade,head+1,r.instrument_id,r.ordinal,(cut->>'periodFrom')::date,
   trading.gas_swing_ratio_of((kept->>'totalMinimum')::numeric,ref),trading.gas_swing_ratio_of((kept->>'totalMaximum')::numeric,ref),
   (kept->>'changeCount')::integer);
 END IF;
 BEGIN
  PERFORM trading.require_gas_swing_completion(catalog,trade,r,ref);
 EXCEPTION WHEN raise_exception THEN
  IF SQLERRM='swing_feasibility' THEN RAISE EXCEPTION 'gas_amendment_swing_feasibility';END IF;
  RAISE;
 END;
END$$;

CREATE FUNCTION security.gas_swing_split(catalog uuid,trade uuid,expected integer,binding uuid,valuation timestamptz,effective date,
 successor jsonb,source jsonb,kept jsonb)
RETURNS jsonb LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog SET jit=off AS $$
DECLARE refusal text;cut jsonb;
BEGIN
 IF effective IS NULL THEN RAISE EXCEPTION 'gas_amendment_effective';END IF;
 refusal=security.gas_running_amendment_refusal(catalog,trade,expected,binding,valuation,effective);
 IF refusal IS NOT NULL THEN RAISE EXCEPTION '%',refusal;END IF;
 cut=trading.gas_swing_cut(catalog,trade,expected,effective);
 RETURN jsonb_build_object('cut',cut,'fields',trading.gas_swing_split_fields(cut,successor,source),
  'refusal',trading.gas_swing_split_refusal(cut,kept,successor,source));
END$$;

DO $access$BEGIN
 ALTER FUNCTION trading.gas_swing_stated_limits(uuid,uuid,integer,trading.gas_swing_rights,date) OWNER TO openetrm_security_owner;
 ALTER FUNCTION trading.gas_swing_cut(uuid,uuid,integer,date) OWNER TO openetrm_security_owner;
 ALTER FUNCTION trading.gas_swing_split_fields(jsonb,jsonb,jsonb) OWNER TO openetrm_security_owner;
 ALTER FUNCTION trading.gas_swing_split_refusal(jsonb,jsonb,jsonb,jsonb) OWNER TO openetrm_security_owner;
 ALTER FUNCTION trading.save_gas_swing_kept(uuid,uuid,integer,date,jsonb) OWNER TO openetrm_security_owner;
 ALTER FUNCTION security.gas_swing_split(uuid,uuid,integer,uuid,timestamptz,date,jsonb,jsonb,jsonb) OWNER TO openetrm_security_owner;
 REVOKE ALL ON FUNCTION trading.gas_swing_stated_limits(uuid,uuid,integer,trading.gas_swing_rights,date),trading.gas_swing_cut(uuid,uuid,integer,date),
  trading.gas_swing_split_fields(jsonb,jsonb,jsonb),trading.gas_swing_split_refusal(jsonb,jsonb,jsonb,jsonb),
  trading.save_gas_swing_kept(uuid,uuid,integer,date,jsonb),security.gas_swing_split(uuid,uuid,integer,uuid,timestamptz,date,jsonb,jsonb,jsonb) FROM PUBLIC;
 GRANT EXECUTE ON FUNCTION security.gas_swing_split(uuid,uuid,integer,uuid,timestamptz,date,jsonb,jsonb,jsonb) TO openetrm_runtime;
END$access$;

DO $patch$DECLARE target record;change record;definition text;BEGIN
 FOR target IN SELECT * FROM(VALUES
  -- A swing period cut by the effective day no longer refuses: the amendment states the split (D503).
  ('security.gas_running_amendment_refusal(uuid,uuid,integer,uuid,timestamp with time zone,date)','48746c509c92c33c4b4021486cfcca92e97f23bdda3ec2a0b4ee70f89100570b',jsonb_build_array(
    jsonb_build_array($b$ -- Rights carry across the effective day, each binding keeping the days it governs (D500). One exercise decision, and one
 -- swing total or changed-day count, binds every day of its period, so a period with days on both sides cannot be divided.$b$,
     $a$ -- Rights carry across the effective day, each binding keeping the days it governs (D500). One exercise decision binds
 -- every day of its group, so a group with days on both sides cannot be divided. A swing period cut by the day is divided
 -- by the limits the amendment states for each binding (D503).$a$),
    jsonb_build_array($b$    AND g.period_from<effective AND effective<g.period_to)
  OR EXISTS(SELECT 1 FROM trading.gas_bindings(catalog,trade,h.revision) b
   JOIN trading.gas_swing_rights r ON(r.catalog_id,r.instrument_id)=(b.catalog_id,b.instrument_id)
   JOIN trading.gas_swing_days d ON(d.catalog_id,d.instrument_id,d.ordinal)=(r.catalog_id,r.instrument_id,r.ordinal)
   WHERE(r.total_basis IS NOT NULL OR r.change_count IS NOT NULL)
    AND(b.coverage_from IS NULL OR b.coverage_from<=d.day) AND(b.coverage_to IS NULL OR d.day<b.coverage_to)
   GROUP BY b.instrument_id,r.ordinal,CASE WHEN r.limit_period='delivery_month' THEN date_trunc('month',d.day) END
   HAVING min(d.day)<effective AND effective<=max(d.day))
 THEN RETURN 'gas_amendment_rights';END IF;$b$,
     $a$    AND g.period_from<effective AND effective<g.period_to)
 THEN RETURN 'gas_amendment_rights';END IF;$a$))),
  -- The amendment states the split of a cut swing period, records the kept binding's share and proves it feasible.
  ('security.write_gas_composition(uuid,jsonb,timestamp with time zone,boolean)','19364eb2009f23a9e8e123506167a610ef121b909f5673ab054252d51aa855f9',jsonb_build_array(
    jsonb_build_array($b$level numeric;unit_den numeric;balance_terms jsonb;$b$,$a$level numeric;unit_den numeric;balance_terms jsonb;split jsonb;$a$),
    jsonb_build_array($b$'imbalanceCashouts','swingRights')) THEN RAISE EXCEPTION 'gas_composition_input';END IF;$b$,
     $a$'imbalanceCashouts','swingRights','keptSwingPeriod')) THEN RAISE EXCEPTION 'gas_composition_input';END IF;$a$),
    jsonb_build_array($b$(catalog,amend_head.instrument_id,definition)) THEN RAISE EXCEPTION 'gas_amendment_binding';END IF;
 END IF;$b$,
     $a$(catalog,amend_head.instrument_id,definition)) THEN RAISE EXCEPTION 'gas_amendment_binding';END IF;
 END IF;
 -- A swing period the effective day cuts is divided only by the limits each binding states for it (D503); nothing else
 -- states them.
 split=trading.gas_swing_split_refusal(trading.gas_swing_cut(catalog,amend_head.trade_id,amend_head.revision,(body->>'effectiveDay')::date),
  body->'keptSwingPeriod',body->'swingRights'->0,(SELECT p FROM jsonb_array_elements(body->'physicalSides') p WHERE p->>'code'=body->'swingRights'->0->>'side'));
 IF split IS NOT NULL THEN RAISE EXCEPTION '%',split->>'code' USING DETAIL=jsonb_build_object('field',split->>'field')::text;END IF;$a$),
    jsonb_build_array($b$  PERFORM trading.continue_gas_services(catalog,trade,amend_head.revision,instrument,(body->>'effectiveDay')::date,publication,valuation);$b$,
     $a$  PERFORM trading.continue_gas_services(catalog,trade,amend_head.revision,instrument,(body->>'effectiveDay')::date,publication,valuation);
  PERFORM trading.save_gas_swing_kept(catalog,trade,amend_head.revision,(body->>'effectiveDay')::date,body->'keptSwingPeriod');$a$))),
  -- A restated right states its first period's own limits; its admission and booking work apply them to that period.
  ('trading.save_gas_swing(uuid,uuid,uuid,jsonb,timestamp with time zone)','06c169158b5aa770ade935c771975ac4f55cd55d558d3330a6e403fcac2af30f',jsonb_build_array(
    jsonb_build_array($b$work jsonb;length integer;$b$,$a$work jsonb;first_period jsonb;first_lower numeric;first_upper numeric;first_change integer;first_group boolean;length integer;$a$),
    jsonb_build_array($b$'countRule','quantityPolicy'];$b$,$a$'countRule','quantityPolicy','firstPeriod'];$a$),
    jsonb_build_array($b$ IF key IS NOT NULL THEN RAISE EXCEPTION 'swing_right' USING DETAIL=jsonb_build_object('field',key)::text;END IF;
 SELECT array_agg($b$,
     $a$ IF key IS NOT NULL THEN RAISE EXCEPTION 'swing_right' USING DETAIL=jsonb_build_object('field',key)::text;END IF;
 -- The first period's own limits state exactly the per-period totals and count the right limits a delivery month with (D503).
 first_period=nullif(term->'firstPeriod','null');
 IF first_period IS NOT NULL THEN
  IF jsonb_typeof(first_period)<>'object' OR first_period-ARRAY['totalMinimum','totalMaximum','changeCount']<>'{}' OR period<>'delivery_month'
   OR(first_period ? 'totalMinimum')<>coalesce(basis='per_period_v1' AND lower_limit IS NOT NULL,false)
   OR(first_period ? 'totalMaximum')<>coalesce(basis='per_period_v1' AND upper_limit IS NOT NULL,false)
   OR(first_period ? 'changeCount')<>(change_limit IS NOT NULL) OR first_period='{}'
  THEN RAISE EXCEPTION 'swing_right' USING DETAIL='{"field":"firstPeriod"}';END IF;
  FOREACH key IN ARRAY ARRAY['totalMinimum','totalMaximum'] LOOP
   IF first_period ? key AND(jsonb_typeof(first_period->key)<>'string' OR(first_period->>key ~ '^(0|[1-9][0-9]{0,23})([.][0-9]{1,18})?$') IS NOT TRUE)
   THEN RAISE EXCEPTION 'swing_right' USING DETAIL=jsonb_build_object('field','firstPeriod.'||key)::text;END IF;
  END LOOP;
  IF first_period ? 'changeCount' AND(jsonb_typeof(first_period->'changeCount')<>'number' OR first_period->>'changeCount' !~ '^[0-9]{1,10}$')
  THEN RAISE EXCEPTION 'swing_right' USING DETAIL='{"field":"firstPeriod.changeCount"}';END IF;
  first_lower=(first_period->>'totalMinimum')::numeric;first_upper=(first_period->>'totalMaximum')::numeric;first_change=(first_period->>'changeCount')::integer;
  IF first_upper-first_lower<step THEN RAISE EXCEPTION 'swing_right' USING DETAIL='{"field":"firstPeriod.totalMaximum"}';END IF;
 END IF;
 SELECT array_agg($a$),
    jsonb_build_array($b$ FOR length IN SELECT count(*) FROM unnest(calendar) d GROUP BY
   CASE WHEN period='delivery_month' THEN date_trunc('month',d::timestamp)::date ELSE calendar[1] END
 LOOP
  allowance=least(length,change_limit);multiplier=CASE WHEN basis='per_day_v1' THEN length ELSE 1 END;
  key=CASE
   WHEN length*ref-allowance*(ref-minimum)>upper_limit*multiplier THEN 'totalMaximum'
   WHEN length*ref+allowance*(maximum-ref)<lower_limit*multiplier THEN 'totalMinimum'
  END;$b$,
     $a$ FOR length,first_group IN SELECT count(*),min(d)=calendar[1] FROM unnest(calendar) d GROUP BY
   CASE WHEN period='delivery_month' THEN date_trunc('month',d::timestamp)::date ELSE calendar[1] END
 LOOP
  first_group=first_group AND first_period IS NOT NULL;
  allowance=least(length,CASE WHEN first_group THEN first_change ELSE change_limit END);multiplier=CASE WHEN basis='per_day_v1' THEN length ELSE 1 END;
  key=CASE
   WHEN length*ref-allowance*(ref-minimum)>CASE WHEN first_group AND basis='per_period_v1' THEN first_upper ELSE upper_limit*multiplier END
    THEN CASE WHEN first_group THEN 'firstPeriod.totalMaximum' ELSE 'totalMaximum' END
   WHEN length*ref+allowance*(maximum-ref)<CASE WHEN first_group AND basis='per_period_v1' THEN first_lower ELSE lower_limit*multiplier END
    THEN CASE WHEN first_group THEN 'firstPeriod.totalMinimum' ELSE 'totalMinimum' END
  END;$a$),
    jsonb_build_array($b$upper_limit,basis,change_limit);$b$,$a$upper_limit,basis,change_limit,
  first_period IS NOT NULL,first_lower,first_upper,first_change);$a$),
    jsonb_build_array($b$  selection,term->>'planRule',term->>'deadlineRule',lead);$b$,
     $a$  selection,term->>'planRule',term->>'deadlineRule',lead,
  trading.gas_swing_ratio_of(first_lower,ref),trading.gas_swing_ratio_of(first_upper,ref),first_change);$a$))),
  -- The booking work bounds a stated first period under its own limits.
  ('trading.gas_swing_booking_work(date[],timestamp with time zone[],timestamp with time zone,numeric,numeric,numeric,numeric,text,numeric,numeric,text,integer)','18bd930bf40ba800188fec89a5c4b49cec4e862ff608cc716214ca74649d9467',jsonb_build_array(
    jsonb_build_array($b$basis text, change_limit integer)$b$,$a$basis text, change_limit integer, first_stated boolean, first_lower numeric, first_upper numeric, first_change integer)$a$),
    jsonb_build_array($b$DECLARE p record;$b$,$a$DECLARE p record;stated boolean;limit_count integer;period_no integer=0;$a$),
    jsonb_build_array($b$  n=coalesce(cardinality(p.future),0);$b$,$a$  period_no=period_no+1;stated=period_no=1 AND first_stated;
  limit_count=CASE WHEN stated THEN first_change ELSE change_limit END;
  n=coalesce(cardinality(p.future),0);$a$),
    jsonb_build_array($b$  lo=lower_limit*CASE WHEN basis='per_day_v1' THEN p.size ELSE 1 END;
  hi=upper_limit*CASE WHEN basis='per_day_v1' THEN p.size ELSE 1 END;$b$,
     $a$  lo=CASE WHEN stated AND basis='per_period_v1' THEN first_lower ELSE lower_limit*CASE WHEN basis='per_day_v1' THEN p.size ELSE 1 END END;
  hi=CASE WHEN stated AND basis='per_period_v1' THEN first_upper ELSE upper_limit*CASE WHEN basis='per_day_v1' THEN p.size ELSE 1 END END;$a$),
    jsonb_build_array($b$flexible=minimum<>maximum AND change_limit IS DISTINCT FROM 0;$b$,$a$flexible=minimum<>maximum AND limit_count IS DISTINCT FROM 0;$a$),
    jsonb_build_array($b$k=least(n-1,coalesce(change_limit,n)-1);$b$,$a$k=least(n-1,coalesce(limit_count,n)-1);$a$),
    jsonb_build_array($b$k=least(n-1,coalesce(change_limit,n));$b$,$a$k=least(n-1,coalesce(limit_count,n));$a$),
    jsonb_build_array($b$   SELECT * INTO before_layer FROM trading.gas_swing_layer(d-1,n,last_index,base_index,has_total,lower_index,upper_index,change_limit);
   SELECT * INTO after_layer FROM trading.gas_swing_layer(d,n,last_index,base_index,has_total,lower_index,upper_index,change_limit);$b$,
     $a$   SELECT * INTO before_layer FROM trading.gas_swing_layer(d-1,n,last_index,base_index,has_total,lower_index,upper_index,limit_count);
   SELECT * INTO after_layer FROM trading.gas_swing_layer(d,n,last_index,base_index,has_total,lower_index,upper_index,limit_count);$a$))),
  -- Election feasibility covers the days the binding holds under the limits it states for each period (D503).
  ('trading.require_gas_swing_completion(uuid,uuid,trading.gas_swing_rights,numeric)','05bf301dd76c257c8339f370714c83b2713a5ff8dbb7da5599d1f9b2dd702943',jsonb_build_array(
    jsonb_build_array($b$  WITH calendar AS (
   SELECT d.day,CASE WHEN r.limit_period='delivery_month' THEN date_trunc('month',d.day::timestamp)::date ELSE date '0001-01-01' END AS period
   FROM trading.gas_swing_days d WHERE(d.catalog_id,d.instrument_id,d.ordinal)=(catalog,r.instrument_id,r.ordinal)
  ), periods AS (SELECT period,count(*) AS size FROM calendar GROUP BY period),$b$,
     $a$  WITH head AS(SELECT max(h.revision) AS revision FROM trading.gas_trade_revisions h WHERE(h.catalog_id,h.trade_id)=(catalog,trade)),
  calendar AS (
   SELECT d.day,CASE WHEN r.limit_period='delivery_month' THEN date_trunc('month',d.day::timestamp)::date ELSE date '0001-01-01' END AS period
   FROM trading.gas_swing_days d WHERE(d.catalog_id,d.instrument_id,d.ordinal)=(catalog,r.instrument_id,r.ordinal)
    AND EXISTS(SELECT FROM head,trading.gas_bindings(catalog,trade,head.revision,d.day) b WHERE b.instrument_id=r.instrument_id)
  ), spans AS (SELECT period,count(*) AS size,min(day) AS first_day FROM calendar GROUP BY period),
  periods AS (
   SELECT s.period,s.size,
    CASE WHEN r.total_basis='per_day_v1' THEN lower_limit*s.size WHEN l.stated THEN trading.gas_swing_absolute(l.total_minimum,reference_quantity) ELSE lower_limit END AS lower_bound,
    CASE WHEN r.total_basis='per_day_v1' THEN upper_limit*s.size WHEN l.stated THEN trading.gas_swing_absolute(l.total_maximum,reference_quantity) ELSE upper_limit END AS upper_bound,
    CASE WHEN l.stated THEN l.change_count ELSE r.change_count END AS change_limit
   FROM spans s LEFT JOIN LATERAL trading.gas_swing_stated_limits(catalog,trade,(SELECT revision FROM head),r,s.first_day) l ON true
  ),$a$),
    jsonb_build_array($b$   FROM changes GROUP BY period,effective_at
  ), budgets AS ($b$,
     $a$   FROM changes GROUP BY period,effective_at
   -- Each period is proved before its first election too (D503), so a stated share admits a completion on its own.
   UNION ALL SELECT period,timestamptz '-infinity',0,0,0 FROM periods
  ), budgets AS ($a$),
    jsonb_build_array($b$   SELECT period,size,sum(amount) OVER timeline AS elected,size-sum(occupied) OVER timeline AS open_days,
    r.change_count-sum(changed) OVER timeline AS available$b$,
     $a$   SELECT period,size,lower_bound,upper_bound,sum(amount) OVER timeline AS elected,size-sum(occupied) OVER timeline AS open_days,
    change_limit-sum(changed) OVER timeline AS available$a$),
    jsonb_build_array($b$   elected+open_days*reference_quantity-least(open_days,available)*(reference_quantity-minimum)>
      upper_limit*CASE WHEN r.total_basis='per_day_v1' THEN size ELSE 1 END OR
   elected+open_days*reference_quantity+least(open_days,available)*(maximum-reference_quantity)<
      lower_limit*CASE WHEN r.total_basis='per_day_v1' THEN size ELSE 1 END$b$,
     $a$   elected+open_days*reference_quantity-least(open_days,available)*(reference_quantity-minimum)>upper_bound OR
   elected+open_days*reference_quantity+least(open_days,available)*(maximum-reference_quantity)<lower_bound$a$))),
  -- A binding's read states its latest share of each period an amendment cut, with its elections (D503).
  ('security.read_gas_swing_elections(uuid,uuid,uuid)','7752bdcef5746f76c9246a9925625b084604d92290afd29a9015eefced870da4',jsonb_build_array(
    jsonb_build_array($b$DECLARE as_of timestamptz;result jsonb;$b$,$a$DECLARE as_of timestamptz;result jsonb;head trading.gas_trade_revisions;$a$),
    jsonb_build_array($b$ PERFORM security.require_gas_swing_binding(catalog,trade,binding);
 SELECT q.trading_as_of$b$,$a$ head=security.require_gas_swing_binding(catalog,trade,binding);
 SELECT q.trading_as_of$a$),
    jsonb_build_array($b$  'nextElectionEffectiveAt',(SELECT min(effective_at) FROM known WHERE effective_at>as_of)) INTO result;$b$,
     $a$  'nextElectionEffectiveAt',(SELECT min(effective_at) FROM known WHERE effective_at>as_of),
  'periods',coalesce((SELECT jsonb_agg(jsonb_build_object('right',k.ordinal,'from',k.period_from,'totalMinimum',k.total_minimum,
    'totalMaximum',k.total_maximum,'changeCount',k.change_count) ORDER BY k.ordinal,k.period_from)
   FROM(SELECT DISTINCT ON(k.ordinal,k.period_from) k.* FROM trading.gas_swing_kept_limits k
    WHERE(k.catalog_id,k.trade_id,k.instrument_id)=(catalog,trade,binding) AND k.revision<=head.revision
    ORDER BY k.ordinal,k.period_from,k.revision DESC)k),'[]')) INTO result;$a$)))
 )v(signature,hash,changes) LOOP
  definition=pg_get_functiondef(to_regprocedure(target.signature));
  IF definition IS NULL OR encode(sha256(convert_to(definition,'UTF8')),'hex')<>target.hash
  THEN RAISE EXCEPTION 'gas_swing_split_upgrade: unexpected %',target.signature USING ERRCODE='55000';END IF;
  FOR change IN SELECT c->>0 before_text,c->>1 after_text FROM jsonb_array_elements(target.changes) c LOOP
   IF(length(definition)-length(replace(definition,change.before_text,'')))/length(change.before_text)<>1
   THEN RAISE EXCEPTION 'gas_swing_split_upgrade: unexpected text in %',target.signature USING ERRCODE='55000';END IF;
   definition=replace(definition,change.before_text,change.after_text);
  END LOOP;
  EXECUTE definition;
 END LOOP;
END$patch$;

-- The booking work's new signature replaces the old one, with its owner and privileges.
DROP FUNCTION trading.gas_swing_booking_work(date[],timestamptz[],timestamptz,numeric,numeric,numeric,numeric,text,numeric,numeric,text,integer);
ALTER FUNCTION trading.gas_swing_booking_work(date[],timestamptz[],timestamptz,numeric,numeric,numeric,numeric,text,numeric,numeric,text,integer,boolean,numeric,numeric,integer)
 OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION trading.gas_swing_booking_work(date[],timestamptz[],timestamptz,numeric,numeric,numeric,numeric,text,numeric,numeric,text,integer,boolean,numeric,numeric,integer) FROM PUBLIC;
COMMIT;
