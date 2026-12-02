-- D508: a running amendment that cuts a swing period coupled by a total or a changed-day count chooses, explicitly, either
-- each binding's stated limits (D503) or one shared budget: the right's own limits for the period, kept across every
-- binding that governs its days. A shared budget is recorded with the amendment's revision and named by the binding that
-- first held the period (its root); elections on any of its bindings are proved feasible against it jointly.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

-- A successor that joins a shared budget holds its first period in it, under the right's own limits across the bindings,
-- not alone: its admission and booking work leave that period's totals to the budget, which the amendment proves.
ALTER TABLE trading.gas_swing_rights ADD COLUMN first_shared boolean NOT NULL DEFAULT false,
 ADD CHECK(NOT first_shared OR num_nonnulls(first_total_minimum,first_total_maximum,first_change_count)=0);
ALTER TABLE trading.gas_swing_rights ALTER COLUMN first_shared DROP DEFAULT;

-- From this revision on, the root binding's swing period from period_from is one budget across the bindings of the head
-- revision that govern its days: the root, and those booked by this revision or a later one. A later amendment that cuts
-- the period again keeps it shared and records that choice too.
CREATE TABLE trading.gas_swing_shared_periods(
 catalog_id uuid NOT NULL,trade_id uuid NOT NULL,revision integer NOT NULL,instrument_id uuid NOT NULL,ordinal integer NOT NULL,
 period_from date NOT NULL,
 PRIMARY KEY(catalog_id,trade_id,revision,instrument_id,ordinal),
 FOREIGN KEY(catalog_id,trade_id,revision,instrument_id) REFERENCES trading.gas_revision_bindings(catalog_id,trade_id,revision,instrument_id),
 FOREIGN KEY(catalog_id,instrument_id,ordinal,period_from) REFERENCES trading.gas_swing_days(catalog_id,instrument_id,ordinal,day)
);
CREATE TRIGGER immutable_term BEFORE INSERT OR UPDATE OR DELETE ON trading.gas_swing_shared_periods FOR EACH ROW EXECUTE FUNCTION trading.guard_gas_component();
ALTER TABLE trading.gas_swing_shared_periods ENABLE ROW LEVEL SECURITY;
ALTER TABLE trading.gas_swing_shared_periods FORCE ROW LEVEL SECURITY;
CREATE POLICY owner_access ON trading.gas_swing_shared_periods TO openetrm_security_owner USING(true) WITH CHECK(true);
GRANT SELECT,INSERT ON trading.gas_swing_shared_periods TO openetrm_security_owner;

-- Every swing day a shared budget holds under the head revision: the days of the root's period (its delivery month, or its
-- whole term) that the root and the bindings booked since the budget was first shared govern. A budget whose root governs
-- none of its days any more holds nothing.
CREATE FUNCTION trading.gas_swing_shared_days(catalog uuid,trade uuid,head integer)
RETURNS TABLE(root uuid,root_ordinal integer,period_from date,instrument_id uuid,ordinal integer,day date)
LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 WITH budgets AS(
  SELECT s.instrument_id,s.ordinal,s.period_from,min(s.revision) AS since,
   (SELECT max(d.day) FROM trading.gas_swing_days d WHERE(d.catalog_id,d.instrument_id,d.ordinal)=(catalog,s.instrument_id,s.ordinal)
     AND(r.limit_period='term' OR date_trunc('month',d.day)=date_trunc('month',s.period_from))) AS period_to
  FROM trading.gas_swing_shared_periods s JOIN trading.gas_swing_rights r ON(r.catalog_id,r.instrument_id,r.ordinal)=(s.catalog_id,s.instrument_id,s.ordinal)
  WHERE(s.catalog_id,s.trade_id)=(catalog,trade) AND s.revision<=head GROUP BY s.instrument_id,s.ordinal,s.period_from,r.limit_period
 ), held AS(
  SELECT g.instrument_id AS root,g.ordinal AS root_ordinal,g.period_from,b.instrument_id,x.ordinal,d.day
  FROM budgets g CROSS JOIN trading.gas_bindings(catalog,trade,head) b
  JOIN trading.gas_swing_rights x ON(x.catalog_id,x.instrument_id)=(catalog,b.instrument_id)
  JOIN trading.gas_swing_days d ON(d.catalog_id,d.instrument_id,d.ordinal)=(catalog,x.instrument_id,x.ordinal)
  WHERE d.day BETWEEN g.period_from AND g.period_to
   AND(b.coverage_from IS NULL OR b.coverage_from<=d.day) AND(b.coverage_to IS NULL OR d.day<b.coverage_to)
   AND(b.instrument_id=g.instrument_id OR(SELECT min(v.revision) FROM trading.gas_trade_revisions v
    WHERE(v.catalog_id,v.trade_id,v.instrument_id)=(catalog,trade,b.instrument_id))>=g.since)
 )
 SELECT h.* FROM held h WHERE EXISTS(SELECT 1 FROM held o WHERE(o.root,o.root_ordinal,o.period_from)=(h.root,h.root_ordinal,h.period_from)
  AND o.instrument_id=o.root)
$$;

-- The budgets a split may choose for the period in question: a shared period stays shared; one a binding cuts now under
-- the right's own limits may be shared or divided by statements; any other, already divided by statements, only by them.
CREATE FUNCTION trading.gas_swing_budgets(cut jsonb) RETURNS text[]
LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT CASE WHEN cut IS NULL THEN '{}'::text[] WHEN (cut->>'shared')::boolean THEN ARRAY['shared']
  WHEN (cut->>'keptCut')::boolean AND NOT (cut->>'stated')::boolean THEN ARRAY['stated','shared'] ELSE ARRAY['stated'] END
$$;

-- The first refusal of a split's budget choice, or null. A term extension refuses first (D503). An amendment that may share
-- the period chooses exactly one way; a statement of a shared period, or a shared budget of a period that cannot be
-- shared, refuses by the field that states it.
CREATE FUNCTION trading.gas_swing_budget_refusal(cut jsonb,kept jsonb,successor jsonb,source jsonb,shared jsonb) RETURNS jsonb
LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog AS $$
DECLARE split jsonb=trading.gas_swing_split_refusal(cut,kept,successor,source);budgets text[]=trading.gas_swing_budgets(cut);
 stated text=CASE WHEN nullif(kept,'null') IS NOT NULL THEN 'keptSwingPeriod'
  WHEN jsonb_typeof(successor)='object' AND nullif(successor->'firstPeriod','null') IS NOT NULL THEN 'firstPeriod' END;
BEGIN
 IF split->>'code'='gas_amendment_swing_extension' THEN RETURN split;END IF;
 IF nullif(shared,'null') IS NOT NULL THEN
  IF cut IS NULL THEN RETURN jsonb_build_object('code','gas_amendment_swing_split','field','sharedSwingPeriod');END IF;
  IF NOT 'shared'=ANY(budgets) THEN RETURN jsonb_build_object('code','gas_amendment_swing_shared','field','sharedSwingPeriod');END IF;
  IF stated IS NOT NULL THEN RETURN jsonb_build_object('code','gas_amendment_swing_budget','field','sharedSwingPeriod');END IF;
  IF jsonb_typeof(shared)<>'object' OR shared-'periodFrom'<>'{}' THEN
   RETURN jsonb_build_object('code','gas_amendment_swing_split','field','sharedSwingPeriod');END IF;
  IF shared->>'periodFrom' IS DISTINCT FROM cut->>'periodFrom' THEN
   RETURN jsonb_build_object('code','gas_amendment_swing_split','field','sharedSwingPeriod.periodFrom');END IF;
  RETURN NULL;
 END IF;
 IF 'shared'=ANY(budgets) AND stated IS NULL THEN RETURN jsonb_build_object('code','gas_amendment_swing_budget','field','swingBudget');END IF;
 IF budgets=ARRAY['shared'] THEN RETURN jsonb_build_object('code','gas_amendment_swing_budget','field',stated);END IF;
 RETURN split;
END$$;

-- The shared period an amendment would hold the cut period in, as its preview values it: its first and last days, and the
-- bindings that keep its days before the effective day with how many they keep. A period shared before keeps its members'
-- days; otherwise the binding cut now keeps its own.
CREATE FUNCTION trading.gas_swing_shared_proposal(catalog uuid,trade uuid,head integer,effective date,cut jsonb) RETURNS jsonb
LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 WITH named AS(SELECT (cut->>'bindingId')::uuid AS instrument_id,(cut->>'right')::integer AS ordinal,(cut->>'periodFrom')::date AS period_from,
   (cut->>'periodStart')::date AS period_start,(cut->>'periodEnd')::date AS period_end WHERE cut IS NOT NULL),
 shares AS MATERIALIZED(SELECT * FROM trading.gas_swing_shared_days(catalog,trade,head)),
 budget AS(SELECT DISTINCT s.root,s.root_ordinal,s.period_from FROM shares s JOIN named n
   ON(s.instrument_id,s.ordinal,s.day)=(n.instrument_id,n.ordinal,n.period_from)),
 kept AS(
  SELECT s.instrument_id,s.day FROM shares s JOIN budget USING(root,root_ordinal,period_from) WHERE s.day<effective
  UNION ALL
  SELECT n.instrument_id,d.day FROM named n JOIN trading.gas_swing_days d ON(d.catalog_id,d.instrument_id,d.ordinal)=(catalog,n.instrument_id,n.ordinal)
   JOIN trading.gas_bindings(catalog,trade,head) b ON b.instrument_id=n.instrument_id
   WHERE NOT EXISTS(SELECT FROM budget) AND d.day BETWEEN n.period_start AND n.period_end AND d.day<effective
    AND(b.coverage_from IS NULL OR b.coverage_from<=d.day) AND(b.coverage_to IS NULL OR d.day<b.coverage_to))
 SELECT jsonb_build_object('from',min(k.day),'through',(SELECT period_end FROM named),'keptDays',count(*),
  'bindings',jsonb_agg(DISTINCT k.instrument_id)) FROM kept k HAVING count(*)>0
$$;

-- The first of a swing right's quantity terms that its writer does not admit, or null: the planning step and daily limits
-- always, and the totals when given, each a JSON string of a nonnegative decimal. The writer refuses by this field, and the
-- restatement check below leaves a malformed term to it (D508).
CREATE FUNCTION trading.gas_swing_malformed_quantity(term jsonb) RETURNS text
LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT k FROM unnest(ARRAY['planningStep','dailyMinimum','dailyMaximum','totalMinimum','totalMaximum']) WITH ORDINALITY u(k,n)
 WHERE NOT(k IN('totalMinimum','totalMaximum') AND term->>k IS NULL)
  AND(jsonb_typeof(term->k) IS DISTINCT FROM 'string' OR(term->>k ~ '^(0|[1-9][0-9]{0,23})([.][0-9]{1,18})?$') IS NOT TRUE)
 ORDER BY n LIMIT 1
$$;

-- Why the successor of an amendment that shares a cut period does not restate the cut right, or null (D508). It is read
-- from the amendment's own terms, so the preview and the write apply this one check:
--   swingRights: the right's holder, daily minimum and maximum, planning step, limit period, totals and basis, changed-day
--     count and rule, quantity policy, planning and deadline rules and lead, and pricing model, day count, numerical policy
--     and marks convention, with no first period of its own;
--   physicalSides: its swing source's direction, location, product, quantity basis and policy and daily quantity, with no
--     link (so the same ratio and receipt ratio), the trade quantity, and its days: from the effective day, holding every
--     remaining day of the period and no later day of the period's month;
--   definitionRevisionId and gasSetupId: the same definition, and so the same valuation assignment, and the same setup;
--   exerciseRights: no exercise right on either binding.
-- Its cash terms, such as a fixed price, and the right's covered entries are not compared: each day is priced by its own
-- binding's Sides.
CREATE FUNCTION trading.gas_swing_restatement_refusal(catalog uuid,trade uuid,effective date,cut jsonb,body jsonb) RETURNS jsonb
LANGUAGE plpgsql STABLE SET search_path=pg_catalog AS $$
DECLARE r trading.gas_swing_rights;p trading.gas_swing_pricing;
 a trading.gas_component_terms;setup uuid;kept_quantity numeric;term jsonb=body->'swingRights'->0;source jsonb;base numeric;
 period_end date;last_day date;
BEGIN
 IF cut IS NULL THEN RETURN NULL;END IF;
 SELECT * INTO STRICT r FROM trading.gas_swing_rights WHERE(catalog_id,instrument_id,ordinal)=(catalog,(cut->>'bindingId')::uuid,(cut->>'right')::integer);
 SELECT * INTO STRICT p FROM trading.gas_swing_pricing WHERE(catalog_id,instrument_id,ordinal)=(catalog,r.instrument_id,r.ordinal);
 SELECT * INTO STRICT a FROM trading.gas_component_terms WHERE(catalog_id,instrument_id,slot)=(catalog,r.instrument_id,r.physical_slot);
 SELECT i.gas_setup_id INTO STRICT setup FROM trading.gas_instruments i WHERE(i.catalog_id,i.instrument_id)=(catalog,r.instrument_id);
 SELECT v.quantity INTO STRICT kept_quantity FROM trading.gas_trade_revisions v WHERE(v.catalog_id,v.trade_id,v.instrument_id)=(catalog,trade,r.instrument_id);
 IF EXISTS(SELECT 1 FROM trading.gas_exercise_rights x WHERE(x.catalog_id,x.instrument_id)=(catalog,r.instrument_id))
  OR jsonb_typeof(body->'exerciseRights')='array' AND jsonb_array_length(body->'exerciseRights')>0
 THEN RETURN jsonb_build_object('code','gas_amendment_swing_shared','field','exerciseRights');END IF;
 IF jsonb_typeof(term) IS DISTINCT FROM 'object' THEN RETURN jsonb_build_object('code','gas_amendment_swing_shared','field','swingRights');END IF;
 -- A malformed quantity is the right's writer's to refuse, by its field, as without a shared budget; so is a physical
 -- quantity or day, or an identifier, that does not parse, which the composition's own validation refuses.
 IF trading.gas_swing_malformed_quantity(term) IS NOT NULL
  OR EXISTS(SELECT 1 FROM jsonb_array_elements(CASE jsonb_typeof(body->'physicalSides') WHEN 'array' THEN body->'physicalSides' ELSE '[]' END) x
   WHERE pg_input_is_valid(x->>'quantity','numeric') IS FALSE OR pg_input_is_valid(x->>'deliveryFrom','date') IS FALSE
    OR pg_input_is_valid(x->>'deliveryTo','date') IS FALSE)
  OR pg_input_is_valid(body->>'definitionRevisionId','uuid') IS FALSE OR pg_input_is_valid(body->>'gasSetupId','uuid') IS FALSE
 THEN RETURN NULL;END IF;
 IF nullif(term->'firstPeriod','null') IS NOT NULL
  OR(term->>'holder',term->>'limitPeriod',term->>'totalBasis',term->>'countRule',term->>'planRule',term->>'deadlineRule',term->>'leadHours')
   IS DISTINCT FROM(r.holder,r.limit_period,r.total_basis,r.count_rule,r.plan_rule,r.time_rule,r.lead_hours::text)
  OR term->>'changeCount' IS DISTINCT FROM r.change_count::text
  OR(term->>'dailyMinimum')::numeric IS DISTINCT FROM trading.gas_swing_absolute(r.daily_minimum,a.independent_quantity)
  OR(term->>'dailyMaximum')::numeric IS DISTINCT FROM trading.gas_swing_absolute(r.daily_maximum,a.independent_quantity)
  OR(term->>'planningStep')::numeric IS DISTINCT FROM trading.gas_swing_absolute(r.planning_step,a.independent_quantity)
  OR(term->>'totalMinimum')::numeric IS DISTINCT FROM trading.gas_swing_absolute(r.total_minimum,a.independent_quantity)
  OR(term->>'totalMaximum')::numeric IS DISTINCT FROM trading.gas_swing_absolute(r.total_maximum,a.independent_quantity)
  OR term->>'quantityPolicy' IS NOT NULL AND term->>'quantityPolicy'<>r.quantity_policy
  OR(term->'pricing'->>'model',term->'pricing'->>'dayCount',term->'pricing'->>'numericalPolicy',term->'pricing'->>'marksConvention')
   IS DISTINCT FROM(p.model,p.day_count,p.numerical_policy,p.marks_convention)
 THEN RETURN jsonb_build_object('code','gas_amendment_swing_shared','field','swingRights');END IF;
 SELECT x INTO source FROM jsonb_array_elements(body->'physicalSides') x WHERE x->>'code'=term->>'side';
 SELECT(x->>'quantity')::numeric INTO base FROM jsonb_array_elements(body->'physicalSides') x WHERE x->'link'='null'::jsonb LIMIT 1;
 period_end=(cut->>'periodEnd')::date;last_day=(source->>'deliveryTo')::date-1;
 IF source IS NULL OR source->'link' IS DISTINCT FROM 'null'::jsonb
  OR(CASE source->>'direction' WHEN 'receive' THEN 1 WHEN 'deliver' THEN -1 END)IS DISTINCT FROM a.direction
  OR(source->>'pipeline',source->>'zone',source->>'deliveryPoint',source->>'product',source->>'quantityBasis',source->>'quantityPolicy')
   IS DISTINCT FROM(a.pipeline_code::text,a.zone_code::text,a.point_code::text,a.product_code::text,a.quantity_basis,a.quantity_policy)
  OR(source->>'quantity')::numeric IS DISTINCT FROM a.independent_quantity OR base IS DISTINCT FROM kept_quantity
  OR(source->>'deliveryFrom')::date IS DISTINCT FROM effective OR last_day IS NULL OR last_day<period_end
  OR last_day>period_end AND(r.limit_period='term' OR date_trunc('month',period_end+1)=date_trunc('month',period_end))
 THEN RETURN jsonb_build_object('code','gas_amendment_swing_shared','field','physicalSides');END IF;
 IF(body->>'definitionRevisionId')::uuid IS DISTINCT FROM a.definition_revision_id
 THEN RETURN jsonb_build_object('code','gas_amendment_swing_shared','field','definitionRevisionId');END IF;
 IF(body->>'gasSetupId')::uuid IS DISTINCT FROM setup
 THEN RETURN jsonb_build_object('code','gas_amendment_swing_shared','field','gasSetupId');END IF;
 RETURN NULL;
END$$;

-- The first refusal of a running amendment's swing statements and budget choice for the period it cuts, read from its
-- terms, or null; with a shared budget chosen, also the restatement check. The preview and the write ask this of the
-- amendment's terms; the split read asks it of terms that choose no budget.
CREATE FUNCTION trading.gas_swing_amendment_refusal(catalog uuid,trade uuid,effective date,cut jsonb,body jsonb) RETURNS jsonb
LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 SELECT coalesce(trading.gas_swing_budget_refusal(cut,body->'keptSwingPeriod',body->'swingRights'->0,
   (SELECT p FROM jsonb_array_elements(body->'physicalSides') p WHERE p->>'code'=body->'swingRights'->0->>'side'),body->'sharedSwingPeriod'),
  CASE WHEN nullif(body->'sharedSwingPeriod','null') IS NOT NULL THEN trading.gas_swing_restatement_refusal(catalog,trade,effective,cut,body) END)
$$;

-- Records the shared budget of the period the effective day cuts with the amendment's revision, once the amendment's terms
-- have passed its refusal. A period shared before keeps its root; otherwise the binding cut now holds it first.
CREATE FUNCTION trading.save_gas_swing_shared(catalog uuid,trade uuid,head integer,effective date,shared jsonb) RETURNS void
LANGUAGE plpgsql SET search_path=pg_catalog AS $$
DECLARE cut jsonb;r trading.gas_swing_rights;root record;
BEGIN
 IF nullif(shared,'null') IS NULL THEN RETURN;END IF;
 cut=trading.gas_swing_cut(catalog,trade,head,effective);
 SELECT * INTO STRICT r FROM trading.gas_swing_rights WHERE(catalog_id,instrument_id,ordinal)=(catalog,(cut->>'bindingId')::uuid,(cut->>'right')::integer);
 SELECT DISTINCT x.root,x.root_ordinal,x.period_from INTO root FROM trading.gas_swing_shared_days(catalog,trade,head) x
  WHERE(x.instrument_id,x.ordinal,x.day)=(r.instrument_id,r.ordinal,(cut->>'periodFrom')::date);
 INSERT INTO trading.gas_swing_shared_periods VALUES(catalog,trade,head+1,coalesce(root.root,r.instrument_id),coalesce(root.root_ordinal,r.ordinal),
  coalesce(root.period_from,(cut->>'periodStart')::date));
END$$;

-- The split read also names the budgets the period's structure allows the amendment to choose, not whether its terms restate
-- the right, refuses the terms' statements as the amendment would and, where the period may be shared, gives the shared
-- period the preview values.
DROP FUNCTION security.gas_swing_split(uuid,uuid,integer,uuid,timestamptz,date,jsonb,jsonb,jsonb);
CREATE FUNCTION security.gas_swing_split(catalog uuid,trade uuid,expected integer,binding uuid,valuation timestamptz,effective date,body jsonb)
RETURNS jsonb LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog SET jit=off AS $$
DECLARE refusal text;cut jsonb;
BEGIN
 IF effective IS NULL THEN RAISE EXCEPTION 'gas_amendment_effective';END IF;
 refusal=security.gas_running_amendment_refusal(catalog,trade,expected,binding,valuation,effective);
 IF refusal IS NOT NULL THEN RAISE EXCEPTION '%',refusal;END IF;
 cut=trading.gas_swing_cut(catalog,trade,expected,effective);
 RETURN jsonb_build_object('cut',cut,'fields',trading.gas_swing_split_fields(cut,body->'swingRights'->0,
   (SELECT p FROM jsonb_array_elements(body->'physicalSides') p WHERE p->>'code'=body->'swingRights'->0->>'side')),
  'budgets',to_jsonb(trading.gas_swing_budgets(cut)),'refusal',trading.gas_swing_amendment_refusal(catalog,trade,effective,cut,body),
  'proposal',CASE WHEN 'shared'=ANY(trading.gas_swing_budgets(cut)) THEN trading.gas_swing_shared_proposal(catalog,trade,expected,effective,cut) END);
END$$;

DO $access$BEGIN
 ALTER FUNCTION trading.gas_swing_shared_days(uuid,uuid,integer) OWNER TO openetrm_security_owner;
 ALTER FUNCTION trading.gas_swing_budgets(jsonb) OWNER TO openetrm_security_owner;
 ALTER FUNCTION trading.gas_swing_budget_refusal(jsonb,jsonb,jsonb,jsonb,jsonb) OWNER TO openetrm_security_owner;
 ALTER FUNCTION trading.gas_swing_malformed_quantity(jsonb) OWNER TO openetrm_security_owner;
 ALTER FUNCTION trading.gas_swing_restatement_refusal(uuid,uuid,date,jsonb,jsonb) OWNER TO openetrm_security_owner;
 ALTER FUNCTION trading.gas_swing_amendment_refusal(uuid,uuid,date,jsonb,jsonb) OWNER TO openetrm_security_owner;
 ALTER FUNCTION trading.save_gas_swing_shared(uuid,uuid,integer,date,jsonb) OWNER TO openetrm_security_owner;
 ALTER FUNCTION trading.gas_swing_shared_proposal(uuid,uuid,integer,date,jsonb) OWNER TO openetrm_security_owner;
 ALTER FUNCTION security.gas_swing_split(uuid,uuid,integer,uuid,timestamptz,date,jsonb) OWNER TO openetrm_security_owner;
 REVOKE ALL ON FUNCTION trading.gas_swing_shared_days(uuid,uuid,integer),trading.gas_swing_budgets(jsonb),
  trading.gas_swing_budget_refusal(jsonb,jsonb,jsonb,jsonb,jsonb),trading.save_gas_swing_shared(uuid,uuid,integer,date,jsonb),
  trading.gas_swing_malformed_quantity(jsonb),trading.gas_swing_restatement_refusal(uuid,uuid,date,jsonb,jsonb),
  trading.gas_swing_amendment_refusal(uuid,uuid,date,jsonb,jsonb),
  trading.gas_swing_shared_proposal(uuid,uuid,integer,date,jsonb),
  security.gas_swing_split(uuid,uuid,integer,uuid,timestamptz,date,jsonb) FROM PUBLIC;
 GRANT EXECUTE ON FUNCTION security.gas_swing_split(uuid,uuid,integer,uuid,timestamptz,date,jsonb) TO openetrm_runtime;
END$access$;

DO $patch$DECLARE target record;change record;definition text;BEGIN
 FOR target IN SELECT * FROM(VALUES
  -- The period in question says whether it is already one shared budget.
  ('trading.gas_swing_cut(uuid,uuid,integer,date)','4fbfe0706a36083f38d3dadd04ac9feb01e156bd176f9c745d5a027c19c20b9f',jsonb_build_array(
    jsonb_build_array($b$'keptCut',c.cuts,'stated',coalesce(l.stated,false),$b$,
     $a$'keptCut',c.cuts,'stated',coalesce(l.stated,false),'shared',EXISTS(SELECT 1 FROM trading.gas_swing_shared_days(catalog,trade,head) s
   WHERE(s.instrument_id,s.ordinal,s.day)=(r.instrument_id,r.ordinal,c.period_from)),$a$))),
  -- The amendment chooses the cut period's budget, records a shared one and proves it feasible with the kept share (D508).
  ('security.write_gas_composition(uuid,jsonb,timestamp with time zone,boolean)','0870d8f4b4477e05e8c01de2d052a9bfbd573aff8bc4b98f6b9a453c15a5b9b9',jsonb_build_array(
    jsonb_build_array($b$'imbalanceCashouts','swingRights','keptSwingPeriod')) THEN RAISE EXCEPTION 'gas_composition_input';END IF;$b$,
     $a$'imbalanceCashouts','swingRights','keptSwingPeriod','sharedSwingPeriod')) THEN RAISE EXCEPTION 'gas_composition_input';END IF;$a$),
    jsonb_build_array($b$ -- A swing period the effective day cuts is divided only by the limits each binding states for it (D503); nothing else
 -- states them.
 split=trading.gas_swing_split_refusal(trading.gas_swing_cut(catalog,amend_head.trade_id,amend_head.revision,(body->>'effectiveDay')::date),
  body->'keptSwingPeriod',body->'swingRights'->0,(SELECT p FROM jsonb_array_elements(body->'physicalSides') p WHERE p->>'code'=body->'swingRights'->0->>'side'));$b$,
     $a$ -- A swing period the effective day cuts is divided by the limits each binding states for it (D503) or kept as one shared
 -- budget whose successor restates the cut right (D508), as the amendment chooses; nothing else states either.
 split=trading.gas_swing_amendment_refusal(catalog,amend_head.trade_id,(body->>'effectiveDay')::date,
  trading.gas_swing_cut(catalog,amend_head.trade_id,amend_head.revision,(body->>'effectiveDay')::date),body);$a$),
    jsonb_build_array($b$ PERFORM trading.save_gas_swing(catalog,instrument,operation,body->'swingRights',valuation);$b$,
     $a$ -- A successor that joins a shared budget holds its first period in it (D508); only the amendment's choice says so.
 IF body->'swingRights'->0 ? 'firstShared' THEN RAISE EXCEPTION 'gas_composition_input';END IF;
 PERFORM trading.save_gas_swing(catalog,instrument,operation,CASE WHEN nullif(body->'sharedSwingPeriod','null') IS NOT NULL
  AND jsonb_typeof(body->'swingRights'->0)='object' THEN jsonb_set(body->'swingRights','{0,firstShared}','true') ELSE body->'swingRights' END,valuation);$a$),
    jsonb_build_array($b$  PERFORM trading.save_gas_swing_kept(catalog,trade,amend_head.revision,(body->>'effectiveDay')::date,body->'keptSwingPeriod');$b$,
     $a$  PERFORM trading.save_gas_swing_shared(catalog,trade,amend_head.revision,(body->>'effectiveDay')::date,body->'sharedSwingPeriod');
  PERFORM trading.save_gas_swing_kept(catalog,trade,amend_head.revision,(body->>'effectiveDay')::date,body->'keptSwingPeriod');$a$))),
  -- Election feasibility proves a shared period over every day its bindings govern, with all their elections, under the
  -- right's own limits (D508).
  ('trading.require_gas_swing_completion(uuid,uuid,trading.gas_swing_rights,numeric)','5a07c23daf3c72877d34226c30aad730c7893f23c45675832bc21f89a1e4a5ce',jsonb_build_array(
    jsonb_build_array($b$  calendar AS (
   SELECT d.day,CASE WHEN r.limit_period='delivery_month' THEN date_trunc('month',d.day::timestamp)::date ELSE date '0001-01-01' END AS period
   FROM trading.gas_swing_days d WHERE(d.catalog_id,d.instrument_id,d.ordinal)=(catalog,r.instrument_id,r.ordinal)
    AND EXISTS(SELECT FROM head,trading.gas_bindings(catalog,trade,head.revision,d.day) b WHERE b.instrument_id=r.instrument_id)
  ), spans AS (SELECT period,count(*) AS size,min(day) AS first_day FROM calendar GROUP BY period),$b$,
     $a$  joint AS MATERIALIZED(SELECT * FROM trading.gas_swing_shared_days(catalog,trade,(SELECT revision FROM head))),
  shared AS(SELECT g.instrument_id,g.ordinal,g.day FROM joint g WHERE(g.root,g.root_ordinal,g.period_from) IN(
   SELECT o.root,o.root_ordinal,o.period_from FROM joint o WHERE(o.instrument_id,o.ordinal)=(r.instrument_id,r.ordinal))),
  calendar AS (
   SELECT r.instrument_id,r.ordinal,d.day,CASE WHEN r.limit_period='delivery_month' THEN date_trunc('month',d.day::timestamp)::date ELSE date '0001-01-01' END AS period,
    false AS joint
   FROM trading.gas_swing_days d WHERE(d.catalog_id,d.instrument_id,d.ordinal)=(catalog,r.instrument_id,r.ordinal)
    AND EXISTS(SELECT FROM head,trading.gas_bindings(catalog,trade,head.revision,d.day) b WHERE b.instrument_id=r.instrument_id)
    AND NOT EXISTS(SELECT FROM shared s WHERE(s.instrument_id,s.day)=(r.instrument_id,d.day))
   UNION ALL
   SELECT s.instrument_id,s.ordinal,s.day,CASE WHEN r.limit_period='delivery_month' THEN date_trunc('month',s.day::timestamp)::date ELSE date '0001-01-01' END,
    true FROM shared s
  ), spans AS (SELECT period,count(*) AS size,min(day) AS first_day,bool_or(joint) AS joint FROM calendar GROUP BY period),$a$),
    jsonb_build_array($b$WHEN l.stated THEN trading.gas_swing_absolute(l.total_minimum,reference_quantity) ELSE lower_limit END AS lower_bound,$b$,
     $a$WHEN l.stated AND NOT s.joint THEN trading.gas_swing_absolute(l.total_minimum,reference_quantity) ELSE lower_limit END AS lower_bound,$a$),
    jsonb_build_array($b$WHEN l.stated THEN trading.gas_swing_absolute(l.total_maximum,reference_quantity) ELSE upper_limit END AS upper_bound,$b$,
     $a$WHEN l.stated AND NOT s.joint THEN trading.gas_swing_absolute(l.total_maximum,reference_quantity) ELSE upper_limit END AS upper_bound,$a$),
    jsonb_build_array($b$    CASE WHEN l.stated THEN l.change_count ELSE r.change_count END AS change_limit$b$,
     $a$    CASE WHEN l.stated AND NOT s.joint THEN l.change_count ELSE r.change_count END AS change_limit$a$),
    jsonb_build_array($b$   FROM trading.gas_swing_elections e JOIN calendar d USING(day)
   WHERE(e.catalog_id,e.trade_id,e.instrument_id,e.ordinal)=(catalog,trade,r.instrument_id,r.ordinal)
   WINDOW chain AS (PARTITION BY day ORDER BY revision)$b$,
     $a$   FROM trading.gas_swing_elections e JOIN calendar d ON(d.instrument_id,d.ordinal,d.day)=(e.instrument_id,e.ordinal,e.day)
   WHERE(e.catalog_id,e.trade_id)=(catalog,trade)
   WINDOW chain AS (PARTITION BY e.instrument_id,e.day ORDER BY e.revision)$a$))),
  -- A successor's first period held in a shared budget takes no standalone totals at admission; its booking work counts the
  -- right's changed days there and leaves totals to the budget (D508). Its quantity terms are admitted by the one definition
  -- the restatement check also asks.
  ('trading.save_gas_swing(uuid,uuid,uuid,jsonb,timestamp with time zone)','624fc0bedab37ce55f171e91a5209d65b91b146ef7fa93abcd193e760a8e9618',jsonb_build_array(
    jsonb_build_array($b$ FOREACH key IN ARRAY ARRAY['planningStep','dailyMinimum','dailyMaximum','totalMinimum','totalMaximum'] LOOP
  IF key IN('totalMinimum','totalMaximum') AND term->>key IS NULL THEN CONTINUE;END IF;
  IF jsonb_typeof(term->key) IS DISTINCT FROM 'string' OR (term->>key ~ '^(0|[1-9][0-9]{0,23})([.][0-9]{1,18})?$') IS NOT TRUE
  THEN RAISE EXCEPTION 'swing_right' USING DETAIL=jsonb_build_object('field',key)::text;END IF;
 END LOOP;$b$,
     $a$ key=trading.gas_swing_malformed_quantity(term);
 IF key IS NOT NULL THEN RAISE EXCEPTION 'swing_right' USING DETAIL=jsonb_build_object('field',key)::text;END IF;$a$),
    jsonb_build_array($b$first_group boolean;length integer;$b$,$a$first_group boolean;first_shared boolean;length integer;$a$),
    jsonb_build_array($b$'countRule','quantityPolicy','firstPeriod'];$b$,$a$'countRule','quantityPolicy','firstPeriod','firstShared'];$a$),
    jsonb_build_array($b$ first_period=nullif(term->'firstPeriod','null');$b$,
     $a$ IF term ? 'firstShared' AND(term->'firstShared'<>'true' OR term ? 'firstPeriod') THEN RAISE EXCEPTION 'swing_right' USING DETAIL='{"field":"firstPeriod"}';END IF;
 first_shared=term ? 'firstShared';
 first_period=nullif(term->'firstPeriod','null');$a$),
    jsonb_build_array($b$  first_group=first_group AND first_period IS NOT NULL;$b$,
     $a$  IF first_group AND first_shared THEN CONTINUE;END IF;
  first_group=first_group AND first_period IS NOT NULL;$a$),
    jsonb_build_array($b$  first_period IS NOT NULL,first_lower,first_upper,first_change);$b$,
     $a$  first_period IS NOT NULL OR first_shared,first_lower,first_upper,CASE WHEN first_shared THEN change_limit ELSE first_change END);$a$),
    jsonb_build_array($b$  trading.gas_swing_ratio_of(first_lower,ref),trading.gas_swing_ratio_of(first_upper,ref),first_change);$b$,
     $a$  trading.gas_swing_ratio_of(first_lower,ref),trading.gas_swing_ratio_of(first_upper,ref),first_change,first_shared);$a$))),
  -- A binding's read names each shared budget it belongs to: its days and every binding that governs them (D508).
  ('security.read_gas_swing_elections(uuid,uuid,uuid)','19fbeeade74f0cd3fa5d1206f22645d3288494abdaf4e074bb8a587e76f539e7',jsonb_build_array(
    jsonb_build_array($b$    ORDER BY k.ordinal,k.period_from,k.revision DESC)k),'[]')) INTO result;$b$,
     $a$    ORDER BY k.ordinal,k.period_from,k.revision DESC)k),'[]'),
  'shared',coalesce((SELECT jsonb_agg(jsonb_build_object('right',m.ordinal,'from',x.first_day,'through',x.last_day,'days',x.days,'bindings',x.bindings)
    ORDER BY m.ordinal,x.first_day)
   FROM(SELECT s.root,s.root_ordinal,s.period_from,min(s.day) AS first_day,max(s.day) AS last_day,count(*) AS days,
     jsonb_agg(DISTINCT s.instrument_id) AS bindings FROM trading.gas_swing_shared_days(catalog,trade,head.revision) s GROUP BY 1,2,3)x
   JOIN(SELECT DISTINCT s.root,s.root_ordinal,s.period_from,s.ordinal FROM trading.gas_swing_shared_days(catalog,trade,head.revision) s
    WHERE s.instrument_id=binding)m USING(root,root_ordinal,period_from)),'[]')) INTO result;$a$)))
 )v(signature,hash,changes) LOOP
  definition=pg_get_functiondef(to_regprocedure(target.signature));
  IF definition IS NULL OR encode(sha256(convert_to(definition,'UTF8')),'hex')<>target.hash
  THEN RAISE EXCEPTION 'gas_swing_shared_upgrade: unexpected %',target.signature USING ERRCODE='55000';END IF;
  FOR change IN SELECT c->>0 before_text,c->>1 after_text FROM jsonb_array_elements(target.changes) c LOOP
   IF(length(definition)-length(replace(definition,change.before_text,'')))/length(change.before_text)<>1
   THEN RAISE EXCEPTION 'gas_swing_shared_upgrade: unexpected text in %',target.signature USING ERRCODE='55000';END IF;
   definition=replace(definition,change.before_text,change.after_text);
  END LOOP;
  EXECUTE definition;
 END LOOP;
END$patch$;
COMMIT;
