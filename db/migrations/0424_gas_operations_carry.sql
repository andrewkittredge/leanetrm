-- Delivery operations carried across a running gas amendment (D477). Operations and current plans dated before the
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

-- The obligation an account acts on for a gas day: of its own obligations, the one whose binding of the head governs the
-- day. A day none of them governs is its origin obligation's, whose binding then refuses it by name (D476).
CREATE FUNCTION security.gas_service_obligation(catalog uuid,account uuid,day date) RETURNS uuid
LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT coalesce((SELECT o.id FROM trading.gas_service_accounts a
   JOIN LATERAL(SELECT r.revision FROM trading.gas_trade_revisions r WHERE(r.catalog_id,r.trade_id)=(a.catalog_id,a.trade_id)
    AND(security.current_write_context() OR security.trading_visible(r.catalog_id,r.publication_order,r.effective_at)) ORDER BY r.revision DESC LIMIT 1)h ON true
   JOIN trading.gas_delivery_obligations o ON(o.catalog_id,o.trade_id)=(a.catalog_id,a.trade_id) AND(o.id=a.origin_obligation_id OR EXISTS(
    SELECT 1 FROM trading.gas_service_continuations k WHERE(k.catalog_id,k.account_id,k.obligation_id)=(a.catalog_id,a.id,o.id)))
   JOIN trading.gas_revision_bindings b ON(b.catalog_id,b.trade_id,b.revision,b.instrument_id)=(o.catalog_id,o.trade_id,h.revision,o.instrument_id)
   WHERE(a.catalog_id,a.id)=(gas_service_obligation.catalog,gas_service_obligation.account) AND(b.coverage_from IS NULL OR b.coverage_from<=gas_service_obligation.day)
    AND(b.coverage_to IS NULL OR gas_service_obligation.day<b.coverage_to)),
  (SELECT a.origin_obligation_id FROM trading.gas_service_accounts a WHERE(a.catalog_id,a.id)=(gas_service_obligation.catalog,gas_service_obligation.account)))$$;

-- An amendment carries each account of the trade whose obligation held the effective day in the earlier head to the
-- successor's obligation that states the same physical side again. A side the successor does not state carries nothing.
CREATE FUNCTION trading.continue_gas_services(catalog uuid,trade uuid,head integer,successor uuid,effective date,publication integer,valuation timestamptz) RETURNS void
LANGUAGE sql SET search_path=pg_catalog AS $$
 INSERT INTO trading.gas_service_continuations
 SELECT a.catalog_id,a.id,a.trade_id,continue_gas_services.head+1,continue_gas_services.successor,o.id,s.id,continue_gas_services.effective,continue_gas_services.publication,continue_gas_services.valuation
 FROM trading.gas_service_accounts a
 JOIN trading.gas_delivery_obligations o ON(o.catalog_id,o.trade_id)=(a.catalog_id,a.trade_id) AND(o.id=a.origin_obligation_id OR EXISTS(
  SELECT 1 FROM trading.gas_service_continuations k WHERE(k.catalog_id,k.account_id,k.obligation_id)=(a.catalog_id,a.id,o.id)))
 JOIN trading.gas_bindings(continue_gas_services.catalog,continue_gas_services.trade,continue_gas_services.head,continue_gas_services.effective) b ON b.instrument_id=o.instrument_id
 JOIN trading.gas_component_terms m ON(m.catalog_id,m.instrument_id,m.slot,m.role)=(o.catalog_id,o.instrument_id,o.slot,'physical')
 JOIN trading.gas_component_terms n ON(n.catalog_id,n.instrument_id,n.role,n.code)=(continue_gas_services.catalog,continue_gas_services.successor,'physical',m.code)
 JOIN trading.gas_delivery_obligations s ON(s.catalog_id,s.trade_id,s.instrument_id,s.slot)=(continue_gas_services.catalog,continue_gas_services.trade,continue_gas_services.successor,n.slot)
 WHERE(a.catalog_id,a.trade_id)=(continue_gas_services.catalog,continue_gas_services.trade)$$;

-- Service terms lie within the gas days their pool's obligations govern under the trade's revision: the obligation it
-- was opened on and each it was carried to. A pool not yet opened is its named obligation's. Recording and the review
-- both ask this one rule.
CREATE FUNCTION security.gas_service_terms_outside(catalog uuid,source jsonb,holder text,reference text,obligation uuid,revision integer,valid_from date,valid_to date)
RETURNS boolean LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 WITH pool AS(SELECT a.id,a.origin_obligation_id FROM trading.gas_service_accounts a
   WHERE(a.catalog_id,a.reference_catalog_id,a.pipeline_code,a.holder_role,a.external_reference)=(catalog,(source->>'reference_catalog_id')::uuid,source->>'pipeline_code',holder,reference)
    AND CASE a.holder_role WHEN 'legal_entity' THEN a.legal_entity_id ELSE a.counterparty_id END=(source->>(CASE holder WHEN 'legal_entity' THEN 'legal_entity_id' ELSE 'counterparty_id' END))::uuid),
 covered AS(SELECT bool_or(gb.coverage_from IS NULL) open_from,min(gb.coverage_from) cover_from,bool_or(gb.coverage_to IS NULL) open_to,max(gb.coverage_to) cover_to
   FROM trading.gas_delivery_obligations ob
   JOIN trading.gas_revision_bindings gb ON(gb.catalog_id,gb.trade_id,gb.revision,gb.instrument_id)=(ob.catalog_id,ob.trade_id,gas_service_terms_outside.revision,ob.instrument_id)
   WHERE ob.catalog_id=catalog AND(ob.id=coalesce((SELECT p.origin_obligation_id FROM pool p),obligation)
    OR EXISTS(SELECT 1 FROM pool p JOIN trading.gas_service_continuations k ON(k.catalog_id,k.account_id)=(catalog,p.id) WHERE k.obligation_id=ob.id)))
 SELECT coalesce(NOT open_from AND valid_from<cover_from OR NOT open_to AND valid_to>cover_to,false) FROM covered$$;

-- The review's form of the rule: the obligation's source proves authority over its trade and that it holds the day.
CREATE FUNCTION security.gas_service_terms_covered(catalog uuid,obligation uuid,day date,as_of timestamptz,revision integer,holder text,reference text,valid_from date,valid_to date)
RETURNS boolean LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT NOT security.gas_service_terms_outside(catalog,security.gas_service_source(catalog,obligation,day,as_of),holder,reference,obligation,revision,valid_from,valid_to)$$;

ALTER FUNCTION security.gas_service_obligation(uuid,uuid,date) OWNER TO openetrm_security_owner;
ALTER FUNCTION trading.continue_gas_services(uuid,uuid,integer,uuid,date,integer,timestamptz) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.gas_service_terms_outside(uuid,jsonb,text,text,uuid,integer,date,date) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.gas_service_terms_covered(uuid,uuid,date,timestamptz,integer,text,text,date,date) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.gas_service_obligation(uuid,uuid,date),trading.continue_gas_services(uuid,uuid,integer,uuid,date,integer,timestamptz),
 security.gas_service_terms_outside(uuid,jsonb,text,text,uuid,integer,date,date),security.gas_service_terms_covered(uuid,uuid,date,timestamptz,integer,text,text,date,date) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.gas_service_obligation(uuid,uuid,date),security.gas_service_terms_covered(uuid,uuid,date,timestamptz,integer,text,text,date,date) TO openetrm_runtime;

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
     $a$   IF a.trade_id<>trade OR(d->>'obligationId')::uuid IS DISTINCT FROM a.origin_obligation_id AND NOT EXISTS(SELECT 1 FROM trading.gas_service_continuations k
    WHERE(k.catalog_id,k.account_id,k.obligation_id)=(catalog,a.id,(d->>'obligationId')::uuid)) THEN RAISE EXCEPTION 'gas_operations_pool_continuity';END IF;
  END IF;
  IF security.gas_service_terms_outside(catalog,source,d->>'holderRole',d->>'externalReference',(d->>'obligationId')::uuid,head.revision,(d->>'validFrom')::date,(d->>'validTo')::date)
  THEN RAISE EXCEPTION 'gas_operations_binding';END IF;$a$))),
  ('security.gas_operations_version(uuid,uuid,uuid,date,timestamp with time zone,uuid,boolean)','4e5e343f8f2b09cf72bd3e8eab27f418161f35967bbbbbc5372e7e30467dada2',jsonb_build_array(
    jsonb_build_array('security.gas_operations_anchor_context(catalog,a.origin_obligation_id,as_of,context)','security.gas_operations_anchor_context(catalog,security.gas_service_obligation(catalog,a.id,flow_day),as_of,context)'))),
  -- A batch request names the account that acts on its target obligation for the request's day.
  ('security.record_delivery_nomination_batch(uuid,uuid,jsonb,uuid[],uuid)','d78308b9eabd946b5f616e022f230c8751ba5cda235583a764c3958970bad504',jsonb_build_array(
    jsonb_build_array('(a.origin_obligation_id,a.trade_id,n.account_id,','(security.gas_service_obligation(catalog,a.id,n.day),a.trade_id,n.account_id,'))),
  -- A read states, for each account, the obligation it acts on for the day read.
  ('security.read_gas_operations(uuid,uuid,date)','7759060bd65e38a16be705b3305219152232292e39394920422bce8d8c3f5bae',jsonb_build_array(
    jsonb_build_array('SELECT a.*,v.id version_id,','SELECT a.*,security.gas_service_obligation(a.catalog_id,a.id,flow_day) obligation_id,v.id version_id,')))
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
