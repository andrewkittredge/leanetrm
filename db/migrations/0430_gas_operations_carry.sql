-- Delivery operations carried across a running gas amendment (D481). Operations and current plans dated before the
-- effective day stay with the binding that keeps their day; one dated on or after it refuses the amendment by name.
-- A service account continues: the amendment records, in its own transaction, that the account acts on the successor
-- binding's obligation from the effective day. Which obligation an account acts on for a day is the one of its
-- obligations whose binding of the head governs that day, so the retained binding holds it to the day before the
-- effective day and the successor from it, with no gap and no overlap.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

-- One row for each account an amendment carries: from the obligation that held the effective day to the successor's
-- obligation that states the same physical side again, under the binding of the revision the amendment made.
CREATE TABLE trading.gas_service_continuations(
 catalog_id uuid NOT NULL,account_id uuid NOT NULL,trade_id uuid NOT NULL,revision integer NOT NULL,instrument_id uuid NOT NULL,
 from_obligation_id uuid NOT NULL,obligation_id uuid NOT NULL,effective_day date NOT NULL CHECK(isfinite(effective_day)),
 publication_order integer NOT NULL,effective_at ref_data.instant NOT NULL,
 PRIMARY KEY(catalog_id,account_id,revision),UNIQUE(catalog_id,account_id,obligation_id),CHECK(from_obligation_id<>obligation_id),
 FOREIGN KEY(catalog_id,account_id,trade_id) REFERENCES trading.gas_service_accounts(catalog_id,id,trade_id),
 FOREIGN KEY(catalog_id,trade_id,revision,instrument_id) REFERENCES trading.gas_revision_bindings(catalog_id,trade_id,revision,instrument_id),
 FOREIGN KEY(catalog_id,from_obligation_id) REFERENCES trading.gas_delivery_obligations(catalog_id,id),
 FOREIGN KEY(catalog_id,obligation_id) REFERENCES trading.gas_delivery_obligations(catalog_id,id),
 FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order)
);
ALTER TABLE trading.gas_service_continuations OWNER TO openetrm_security_owner;
ALTER TABLE trading.gas_service_continuations ENABLE ROW LEVEL SECURITY;
ALTER TABLE trading.gas_service_continuations FORCE ROW LEVEL SECURITY;
CREATE POLICY owner_access ON trading.gas_service_continuations TO openetrm_security_owner USING(true) WITH CHECK(true);
GRANT SELECT,INSERT ON trading.gas_service_continuations TO openetrm_security_owner;
CREATE TRIGGER immutable_record BEFORE UPDATE OR DELETE ON trading.gas_service_continuations FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt();

-- An account and its continuations as the account's row security reads them: under the caller's authority over the
-- account, and only what the read's knowledge view knows. A writer sees its own transaction.
CREATE FUNCTION security.gas_service_account_known(a trading.gas_service_accounts) RETURNS boolean
LANGUAGE sql VOLATILE SET search_path=pg_catalog AS $$
 SELECT security.gas_service_visible(a.catalog_id,a.id) AND(security.current_write_context() OR security.trading_visible(a.catalog_id,a.publication_order,a.effective_at))$$;
CREATE FUNCTION security.gas_service_continuation_known(k trading.gas_service_continuations) RETURNS boolean
LANGUAGE sql VOLATILE SET search_path=pg_catalog AS $$
 SELECT security.current_write_context() OR security.trading_visible(k.catalog_id,k.publication_order,k.effective_at)$$;

-- The obligation an account acts on for a gas day: of its own obligations, the one whose binding of the head governs the
-- day. A day none of them governs is its origin obligation's, whose binding then refuses it by name (D480). Only a caller
-- who may read the account in its knowledge view learns it; every operation writer may.
CREATE FUNCTION security.gas_service_obligation(catalog uuid,account uuid,day date) RETURNS uuid
LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT CASE WHEN EXISTS(SELECT 1 FROM trading.gas_service_accounts known WHERE(known.catalog_id,known.id)=(gas_service_obligation.catalog,gas_service_obligation.account)
   AND security.gas_service_account_known(known)) THEN
 coalesce((SELECT o.id FROM trading.gas_service_accounts a
   JOIN LATERAL(SELECT r.revision FROM trading.gas_trade_revisions r WHERE(r.catalog_id,r.trade_id)=(a.catalog_id,a.trade_id)
    AND(security.current_write_context() OR security.trading_visible(r.catalog_id,r.publication_order,r.effective_at)) ORDER BY r.revision DESC LIMIT 1)h ON true
   JOIN trading.gas_delivery_obligations o ON(o.catalog_id,o.trade_id)=(a.catalog_id,a.trade_id) AND(o.id=a.origin_obligation_id OR EXISTS(
    SELECT 1 FROM trading.gas_service_continuations k WHERE(k.catalog_id,k.account_id,k.obligation_id)=(a.catalog_id,a.id,o.id) AND security.gas_service_continuation_known(k)))
   JOIN trading.gas_revision_bindings b ON(b.catalog_id,b.trade_id,b.revision,b.instrument_id)=(o.catalog_id,o.trade_id,h.revision,o.instrument_id)
   WHERE(a.catalog_id,a.id)=(gas_service_obligation.catalog,gas_service_obligation.account) AND(b.coverage_from IS NULL OR b.coverage_from<=gas_service_obligation.day)
    AND(b.coverage_to IS NULL OR gas_service_obligation.day<b.coverage_to)),
  (SELECT a.origin_obligation_id FROM trading.gas_service_accounts a WHERE(a.catalog_id,a.id)=(gas_service_obligation.catalog,gas_service_obligation.account))) END$$;

-- Every obligation each account the caller may read in its knowledge view can act on: the one it was opened on and each
-- it was carried to that the view knows. A read joins its obligation-days to these first and asks gas_service_obligation
-- only of carried accounts; an account never carried acts on its origin obligation every day.
CREATE FUNCTION security.gas_service_obligations(catalog uuid) RETURNS TABLE(account_id uuid,obligation_id uuid,carried boolean)
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog AS $$
 WITH visible AS MATERIALIZED(SELECT a.catalog_id,a.id,a.origin_obligation_id FROM trading.gas_service_accounts a
   WHERE a.catalog_id=gas_service_obligations.catalog AND security.gas_service_account_known(a)),
 carried AS MATERIALIZED(SELECT k.account_id,k.obligation_id FROM trading.gas_service_continuations k JOIN visible v ON(v.catalog_id,v.id)=(k.catalog_id,k.account_id)
   WHERE security.gas_service_continuation_known(k))
 SELECT v.id,v.origin_obligation_id,EXISTS(SELECT 1 FROM carried k WHERE k.account_id=v.id) FROM visible v
 UNION ALL SELECT k.account_id,k.obligation_id,true FROM carried k$$;

-- An account's pool is its pipeline, zone, point, product and quantity unit. A side carries the account only when it states
-- that same pool. Its unit is the one booking gives its schedule: the quote of its curve at the valuation assignment's
-- reference version, which is the unit any operation source reads from that schedule. The day's source of any request
-- must also be the account's pool.
CREATE FUNCTION trading.gas_service_same_pool(a trading.gas_service_accounts,instrument uuid,slot integer) RETURNS boolean
LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 SELECT EXISTS(SELECT 1 FROM trading.gas_component_terms m
  JOIN market_data.gas_valuation_assignments v ON(v.catalog_id,v.revision_id,v.code)=(m.catalog_id,m.definition_revision_id,m.assignment_code)
  JOIN market_data.curves c ON(c.catalog_id,c.revision_id,c.code)=(v.catalog_id,v.revision_id,v.curve_code)
  JOIN ref_data.quote_specifications q ON(q.catalog_id,q.revision_id,q.code)=(v.reference_catalog_id,v.reference_revision_id,c.quote_code)
  WHERE(m.catalog_id,m.instrument_id,m.slot,m.role)=(a.catalog_id,gas_service_same_pool.instrument,gas_service_same_pool.slot,'physical')
   AND(m.pipeline_code,m.zone_code,m.point_code,m.product_code,v.reference_catalog_id,q.quantity_code)=(a.pipeline_code,a.zone_code,a.point_code,a.product_code,a.reference_catalog_id,a.quantity_code))$$;
CREATE FUNCTION trading.gas_service_source_pool(a trading.gas_service_accounts,source jsonb) RETURNS boolean
LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT(source->>'reference_catalog_id',source->>'pipeline_code',source->>'zone_code',source->>'point_code',source->>'product_code',source->>'quantity_code')
  IS NOT DISTINCT FROM(a.reference_catalog_id::text,a.pipeline_code::text,a.zone_code::text,a.point_code::text,a.product_code::text,a.quantity_code::text)$$;

-- An amendment carries each account of the trade that has an obligation on a binding of the earlier head reaching the
-- effective day, the one that holds the day or one the amendment drops, to the successor's obligation that states the same
-- physical side in the same pool. An account whose latest terms are active into the effective day and that cannot be
-- carried refuses the amendment; one whose terms end before it stays where it is.
CREATE FUNCTION trading.continue_gas_services(catalog uuid,trade uuid,head integer,successor uuid,effective date,publication integer,valuation timestamptz) RETURNS void
LANGUAGE plpgsql SET search_path=pg_catalog AS $$
DECLARE a trading.gas_service_accounts;held trading.gas_delivery_obligations;target uuid;BEGIN
 FOR a IN SELECT * FROM trading.gas_service_accounts x WHERE(x.catalog_id,x.trade_id)=(catalog,trade) ORDER BY x.id LOOP
  SELECT o.* INTO held FROM trading.gas_delivery_obligations o
   JOIN trading.gas_revision_bindings b ON(b.catalog_id,b.trade_id,b.revision,b.instrument_id)=(o.catalog_id,o.trade_id,head,o.instrument_id)
   WHERE(o.catalog_id,o.trade_id)=(catalog,trade) AND(b.coverage_to IS NULL OR b.coverage_to>effective) AND(o.id=a.origin_obligation_id OR EXISTS(
    SELECT 1 FROM trading.gas_service_continuations k WHERE(k.catalog_id,k.account_id,k.obligation_id)=(catalog,a.id,o.id)))
   ORDER BY b.ordinal LIMIT 1;
  CONTINUE WHEN held.id IS NULL;
  SELECT s.id INTO target FROM trading.gas_component_terms m
   JOIN trading.gas_component_terms n ON(n.catalog_id,n.instrument_id,n.role,n.code)=(catalog,successor,'physical',m.code)
   JOIN trading.gas_delivery_obligations s ON(s.catalog_id,s.trade_id,s.instrument_id,s.slot)=(catalog,trade,successor,n.slot)
   WHERE(m.catalog_id,m.instrument_id,m.slot,m.role)=(catalog,held.instrument_id,held.slot,'physical') AND trading.gas_service_same_pool(a,successor,n.slot);
  IF target IS NULL THEN
   IF EXISTS(SELECT 1 FROM(SELECT v.active,v.valid_to FROM trading.gas_service_versions v WHERE(v.catalog_id,v.account_id)=(catalog,a.id) ORDER BY v.revision DESC LIMIT 1)v
    WHERE v.active AND v.valid_to>effective) THEN RAISE EXCEPTION 'gas_amendment_service_pool';END IF;
   CONTINUE;
  END IF;
  INSERT INTO trading.gas_service_continuations VALUES(catalog,a.id,trade,head+1,successor,held.id,target,effective,publication,valuation);
 END LOOP;
END$$;

-- A service names one of its pool's own obligations on the trade: the one it was opened on or one it was carried to. Any
-- other names another pool. Recording and the review ask this one rule.
CREATE FUNCTION security.gas_service_pool_refusal(catalog uuid,source jsonb,holder text,reference text,obligation uuid) RETURNS text
LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 SELECT 'gas_operations_pool_continuity' FROM trading.gas_service_accounts a
  WHERE(a.catalog_id,a.reference_catalog_id,a.pipeline_code,a.holder_role,a.external_reference)=(catalog,(source->>'reference_catalog_id')::uuid,source->>'pipeline_code',holder,reference)
   AND CASE a.holder_role WHEN 'legal_entity' THEN a.legal_entity_id ELSE a.counterparty_id END=(source->>(CASE holder WHEN 'legal_entity' THEN 'legal_entity_id' ELSE 'counterparty_id' END))::uuid
   AND(a.trade_id<>(source->>'trade_id')::uuid OR obligation IS DISTINCT FROM a.origin_obligation_id AND NOT EXISTS(SELECT 1 FROM trading.gas_service_continuations k
    WHERE(k.catalog_id,k.account_id,k.obligation_id)=(catalog,a.id,obligation)))$$;

-- Service terms lie within the gas days their pool's obligations govern under the trade's revision: the obligation it
-- was opened on and each it was carried to. A pool not yet opened on this trade is its named obligation's. Recording and
-- the review both ask this one rule.
CREATE FUNCTION security.gas_service_terms_outside(catalog uuid,source jsonb,holder text,reference text,obligation uuid,revision integer,valid_from date,valid_to date)
RETURNS boolean LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 WITH pool AS(SELECT a.id,a.origin_obligation_id FROM trading.gas_service_accounts a
   WHERE(a.catalog_id,a.reference_catalog_id,a.pipeline_code,a.holder_role,a.external_reference,a.trade_id)=(catalog,(source->>'reference_catalog_id')::uuid,source->>'pipeline_code',holder,reference,(source->>'trade_id')::uuid)
    AND CASE a.holder_role WHEN 'legal_entity' THEN a.legal_entity_id ELSE a.counterparty_id END=(source->>(CASE holder WHEN 'legal_entity' THEN 'legal_entity_id' ELSE 'counterparty_id' END))::uuid),
 covered AS(SELECT bool_or(gb.coverage_from IS NULL) open_from,min(gb.coverage_from) cover_from,bool_or(gb.coverage_to IS NULL) open_to,max(gb.coverage_to) cover_to
   FROM trading.gas_delivery_obligations ob
   JOIN trading.gas_revision_bindings gb ON(gb.catalog_id,gb.trade_id,gb.revision,gb.instrument_id)=(ob.catalog_id,ob.trade_id,gas_service_terms_outside.revision,ob.instrument_id)
   WHERE ob.catalog_id=catalog AND(ob.id=coalesce((SELECT p.origin_obligation_id FROM pool p),obligation)
    OR EXISTS(SELECT 1 FROM pool p JOIN trading.gas_service_continuations k ON(k.catalog_id,k.account_id)=(catalog,p.id) WHERE k.obligation_id=ob.id)))
 SELECT coalesce(NOT open_from AND valid_from<cover_from OR NOT open_to AND valid_to>cover_to,false) FROM covered$$;

-- The review's form of both rules, with recording's authority: the caller must be able to configure services, then the
-- obligation's source proves authority over its trade and that it holds the day, then the review refuses exactly what
-- recording would. The review reads in the request's view; only recording requires working data.
CREATE FUNCTION security.gas_service_terms_refusal(catalog uuid,obligation uuid,day date,as_of timestamptz,revision integer,holder text,reference text,valid_from date,valid_to date)
RETURNS text LANGUAGE plpgsql STABLE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE source jsonb;BEGIN
 IF security.trading_access(catalog,'ConfigureGasServices') IS NOT TRUE THEN RAISE EXCEPTION 'gas_operations_denied' USING ERRCODE='42501';END IF;
 source=security.gas_service_source(catalog,obligation,day,as_of);
 RETURN coalesce(security.gas_service_pool_refusal(catalog,source,holder,reference,obligation),
  CASE WHEN security.gas_service_terms_outside(catalog,source,holder,reference,obligation,revision,valid_from,valid_to) THEN 'gas_operations_binding' END);
END$$;

ALTER FUNCTION security.gas_service_account_known(trading.gas_service_accounts) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.gas_service_continuation_known(trading.gas_service_continuations) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.gas_service_obligation(uuid,uuid,date) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.gas_service_obligations(uuid) OWNER TO openetrm_security_owner;
ALTER FUNCTION trading.gas_service_same_pool(trading.gas_service_accounts,uuid,integer) OWNER TO openetrm_security_owner;
ALTER FUNCTION trading.gas_service_source_pool(trading.gas_service_accounts,jsonb) OWNER TO openetrm_security_owner;
ALTER FUNCTION trading.continue_gas_services(uuid,uuid,integer,uuid,date,integer,timestamptz) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.gas_service_pool_refusal(uuid,jsonb,text,text,uuid) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.gas_service_terms_outside(uuid,jsonb,text,text,uuid,integer,date,date) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.gas_service_terms_refusal(uuid,uuid,date,timestamptz,integer,text,text,date,date) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.gas_service_account_known(trading.gas_service_accounts),security.gas_service_continuation_known(trading.gas_service_continuations),
 security.gas_service_obligation(uuid,uuid,date),security.gas_service_obligations(uuid),
 trading.gas_service_same_pool(trading.gas_service_accounts,uuid,integer),trading.gas_service_source_pool(trading.gas_service_accounts,jsonb),
 trading.continue_gas_services(uuid,uuid,integer,uuid,date,integer,timestamptz),security.gas_service_pool_refusal(uuid,jsonb,text,text,uuid),
 security.gas_service_terms_outside(uuid,jsonb,text,text,uuid,integer,date,date),security.gas_service_terms_refusal(uuid,uuid,date,timestamptz,integer,text,text,date,date) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.gas_service_obligation(uuid,uuid,date),security.gas_service_obligations(uuid),
 security.gas_service_terms_refusal(uuid,uuid,date,timestamptz,integer,text,text,date,date) TO openetrm_runtime;

DO $patch$DECLARE target record;change record;definition text;BEGIN
 FOR target IN SELECT * FROM(VALUES
  -- Only operations and current plans dated on or after the effective day refuse; the rest stay where they are.
  ('security.gas_running_amendment_refusal(uuid,uuid,integer,uuid,timestamp with time zone,date)','0f4d873614c04b77105463ab783683c479ee92d4e9c55dad95d342eacc977fa1',jsonb_build_array(
    jsonb_build_array($b$ IF EXISTS(SELECT 1 FROM trading.gas_service_accounts WHERE(catalog_id,trade_id)=(catalog,trade)) OR
  EXISTS(SELECT 1 FROM trading.gas_operation_commands WHERE(catalog_id,trade_id)=(catalog,trade)) OR
  EXISTS(SELECT 1 FROM trading.gas_delivery_obligations o WHERE(o.catalog_id,o.trade_id)=(catalog,trade) AND(
   EXISTS(SELECT 1 FROM trading.facility_gas_delivery_scopes l WHERE(l.catalog_id,l.origin_obligation_id)=(o.catalog_id,o.id)) OR
   EXISTS(SELECT 1 FROM trading.facility_gas_targets t WHERE(t.catalog_id,t.obligation_id)=(o.catalog_id,o.id)) OR
   EXISTS(SELECT 1 FROM trading.facility_quantity_commands c WHERE(c.catalog_id,c.create_obligation_id)=(o.catalog_id,o.id)) OR
   EXISTS(SELECT 1 FROM trading.delivery_route_allocations a WHERE(a.catalog_id,a.obligation_id)=(o.catalog_id,o.id)) OR
   EXISTS(SELECT 1 FROM trading.delivery_nomination_batch_members n WHERE(n.catalog_id,n.obligation_id)=(o.catalog_id,o.id))))
 THEN RETURN 'gas_amendment_operational';END IF;$b$,
     $a$ -- A request, statement or imbalance agreement of the trade's accounts dated on or after the effective day would be left on a
 -- binding that no longer governs its day. Earlier ones stay with the binding that keeps their day.
 IF EXISTS(SELECT 1 FROM trading.gas_service_accounts a WHERE(a.catalog_id,a.trade_id)=(catalog,trade) AND(
   EXISTS(SELECT 1 FROM trading.gas_nomination_requests n WHERE(n.catalog_id,n.account_id)=(a.catalog_id,a.id) AND n.day>=effective
    AND(security.current_write_context() OR security.trading_visible(catalog,n.publication_order,timestamptz '0001-01-01 UTC'))) OR
   EXISTS(SELECT 1 FROM trading.gas_balance_statements s WHERE(s.catalog_id,s.account_id)=(a.catalog_id,a.id) AND s.day>=effective
    AND(security.current_write_context() OR security.trading_visible(catalog,s.publication_order,timestamptz '0001-01-01 UTC'))) OR
   EXISTS(SELECT 1 FROM trading.gas_imbalance_agreements t WHERE t.catalog_id=a.catalog_id AND a.id IN(t.buyer_account_id,t.seller_account_id) AND t.day>=effective
    AND(security.current_write_context() OR security.trading_visible(catalog,t.publication_order,timestamptz '0001-01-01 UTC')))))
 THEN RETURN 'gas_amendment_operations';END IF;
 -- A current facility plan, adopted plan or route allocation plan that allocates the trade a day on or after the effective day
 -- must be re-planned first: withdrawn now, and stated on the successor binding once the amendment is made.
 IF EXISTS(SELECT 1 FROM trading.facility_gas_allocations x JOIN trading.facility_gas_targets g ON(g.catalog_id,g.ledger_id,g.obligation_id)=(x.catalog_id,x.ledger_id,x.obligation_id)
   WHERE(x.catalog_id,x.trade_id)=(catalog,trade) AND g.day>=effective AND(
    x.plan_id=(SELECT p.id FROM trading.facility_quantity_plans p WHERE(p.catalog_id,p.ledger_id)=(x.catalog_id,x.ledger_id)
     AND(security.current_write_context() OR security.trading_visible(catalog,p.publication_order,timestamptz '0001-01-01 UTC')) ORDER BY p.revision DESC LIMIT 1) OR
    EXISTS(SELECT 1 FROM(SELECT j.plan_id,j.state FROM trading.facility_quantity_adoptions j WHERE(j.catalog_id,j.ledger_id)=(x.catalog_id,x.ledger_id)
     AND(security.current_write_context() OR security.trading_visible(catalog,j.publication_order,timestamptz '0001-01-01 UTC')) ORDER BY j.revision DESC LIMIT 1)j
     WHERE j.plan_id=x.plan_id AND j.state='adopted')))
  OR EXISTS(SELECT 1 FROM trading.delivery_route_allocations x JOIN trading.delivery_route_allocation_plans p ON(p.catalog_id,p.id)=(x.catalog_id,x.plan_id)
   WHERE(x.catalog_id,x.trade_id)=(catalog,trade) AND x.day>=effective AND p.id=(SELECT rp.id FROM trading.delivery_route_allocation_plans rp
    WHERE(rp.catalog_id,rp.route_id,rp.route_stream_id)=(p.catalog_id,p.route_id,p.route_stream_id)
     AND(security.current_write_context() OR security.trading_visible(catalog,rp.publication_order,timestamptz '0001-01-01 UTC')) ORDER BY rp.revision DESC LIMIT 1))
 THEN RETURN 'gas_amendment_planned';END IF;$a$))),
  -- The amendment carries the trade's service accounts in its own transaction, once its revision has its bindings and obligations.
  ('security.write_gas_composition(uuid,jsonb,timestamp with time zone,boolean)','fae8385f8137e606d4c30a72ae4a971b2d4d9533b86fa98c0f7a2ea815131bd2',jsonb_build_array(
    jsonb_build_array($b$,publication,valuation,(body->>'effectiveDay')::date);
 EXCEPTION WHEN SQLSTATE 'P0300' THEN$b$,
     $a$,publication,valuation,(body->>'effectiveDay')::date);
 IF body->>'effectiveDay' IS NOT NULL THEN
  PERFORM trading.continue_gas_services(catalog,trade,amend_head.revision,instrument,(body->>'effectiveDay')::date,publication,valuation);
 END IF;
 EXCEPTION WHEN SQLSTATE 'P0300' THEN$a$))),
  -- A service names one of its account's own obligations, and its terms lie within the days their bindings govern. An
  -- account carried by an amendment is the same account on its successor obligation; any other obligation is another pool.
  ('security.record_gas_operations(uuid,jsonb,timestamp with time zone,uuid,jsonb)','416d7f66ff2814af8c62d8fa9bce94d7d6efe4ed7455eea3e6a46ab94fd7ec97',jsonb_build_array(
    jsonb_build_array($b$  IF EXISTS(SELECT 1 FROM trading.gas_delivery_obligations ob
   JOIN trading.gas_revision_bindings gb ON(gb.catalog_id,gb.trade_id,gb.revision,gb.instrument_id)=(ob.catalog_id,ob.trade_id,head.revision,ob.instrument_id)
   WHERE(ob.catalog_id,ob.id)=(catalog,(d->>'obligationId')::uuid)
    AND(gb.coverage_from IS NOT NULL AND(d->>'validFrom')::date<gb.coverage_from OR gb.coverage_to IS NOT NULL AND(d->>'validTo')::date>gb.coverage_to))
  THEN RAISE EXCEPTION 'gas_operations_binding';END IF;
$b$,''),
    -- Every other use acts on the obligation the account holds for the operation's day.
    jsonb_build_array('a.origin_obligation_id','security.gas_service_obligation(catalog,a.id,flow_day)',14),
    jsonb_build_array('b.origin_obligation_id','security.gas_service_obligation(catalog,b.id,flow_day)',2),
    jsonb_build_array($b$   IF(security.gas_service_obligation(catalog,a.id,flow_day),a.trade_id) IS DISTINCT FROM((d->>'obligationId')::uuid,trade) THEN RAISE EXCEPTION 'gas_operations_pool_continuity';END IF;
  END IF;$b$,
     $a$   IF security.gas_service_pool_refusal(catalog,source,d->>'holderRole',d->>'externalReference',(d->>'obligationId')::uuid) IS NOT NULL THEN RAISE EXCEPTION 'gas_operations_pool_continuity';END IF;
  END IF;
  IF security.gas_service_terms_outside(catalog,source,d->>'holderRole',d->>'externalReference',(d->>'obligationId')::uuid,head.revision,(d->>'validFrom')::date,(d->>'validTo')::date)
  THEN RAISE EXCEPTION 'gas_operations_binding';END IF;$a$),
    -- A request acts only on its own pool's obligation for the day.
    jsonb_build_array($b$  source=security.gas_service_source(catalog,security.gas_service_obligation(catalog,a.id,flow_day),flow_day,as_of);
  IF kind='nomination' THEN$b$,
     $a$  source=security.gas_service_source(catalog,security.gas_service_obligation(catalog,a.id,flow_day),flow_day,as_of);
  IF NOT trading.gas_service_source_pool(a,source) THEN RAISE EXCEPTION 'gas_operations_scope';END IF;
  IF kind='nomination' THEN$a$),
    jsonb_build_array($b$other_source=security.gas_service_source(catalog,security.gas_service_obligation(catalog,b.id,flow_day),flow_day,as_of);$b$,
     $a$other_source=security.gas_service_source(catalog,security.gas_service_obligation(catalog,b.id,flow_day),flow_day,as_of);
  IF NOT trading.gas_service_source_pool(a,source) OR NOT trading.gas_service_source_pool(b,other_source) THEN RAISE EXCEPTION 'gas_operations_scope';END IF;$a$))),
  ('security.gas_operations_version(uuid,uuid,uuid,date,timestamp with time zone,uuid,boolean)','4e5e343f8f2b09cf72bd3e8eab27f418161f35967bbbbbc5372e7e30467dada2',jsonb_build_array(
    jsonb_build_array('security.gas_operations_anchor_context(catalog,a.origin_obligation_id,as_of,context)','security.gas_operations_anchor_context(catalog,security.gas_service_obligation(catalog,a.id,flow_day),as_of,context)'))),
  -- A batch request names the account that acts on its target obligation for the request's day.
  ('security.record_delivery_nomination_batch(uuid,uuid,jsonb,uuid[],uuid)','d78308b9eabd946b5f616e022f230c8751ba5cda235583a764c3958970bad504',jsonb_build_array(
    jsonb_build_array('(a.origin_obligation_id,a.trade_id,n.account_id,','(security.gas_service_obligation(catalog,a.id,n.day),a.trade_id,n.account_id,'))),
  -- A read states, for each account, the obligation it acts on for the day read.
  ('security.read_gas_operations(uuid,uuid,date)','7759060bd65e38a16be705b3305219152232292e39394920422bce8d8c3f5bae',jsonb_build_array(
    jsonb_build_array('SELECT a.*,v.id version_id,','SELECT a.*,CASE WHEN carried.account_id IS NULL THEN a.origin_obligation_id ELSE security.gas_service_obligation(a.catalog_id,a.id,flow_day) END obligation_id,v.id version_id,'),
    jsonb_build_array('FROM trading.gas_service_accounts a JOIN LATERAL(SELECT * FROM trading.gas_service_versions v',
     'FROM trading.gas_service_accounts a LEFT JOIN(SELECT DISTINCT k.account_id FROM security.gas_service_obligations(catalog) k WHERE k.carried) carried ON carried.account_id=a.id '
     'JOIN LATERAL(SELECT * FROM trading.gas_service_versions v')))
 )v(signature,hash,changes) LOOP
  definition=pg_get_functiondef(to_regprocedure(target.signature));
  IF definition IS NULL OR encode(sha256(convert_to(definition,'UTF8')),'hex')<>target.hash
  THEN RAISE EXCEPTION 'gas_operations_carry_upgrade: unexpected %',target.signature USING ERRCODE='55000';END IF;
  FOR change IN SELECT c->>0 before_text,c->>1 after_text,coalesce((c->>2)::integer,1) occurrences FROM jsonb_array_elements(target.changes) c LOOP
   IF(length(definition)-length(replace(definition,change.before_text,'')))/length(change.before_text)<>change.occurrences
   THEN RAISE EXCEPTION 'gas_operations_carry_upgrade: unexpected text in %',target.signature USING ERRCODE='55000';END IF;
   definition=replace(definition,change.before_text,change.after_text);
  END LOOP;
  EXECUTE definition;
 END LOOP;
END$patch$;
COMMIT;
