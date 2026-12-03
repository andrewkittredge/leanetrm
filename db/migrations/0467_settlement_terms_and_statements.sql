-- Settlement terms per agreement and the inputs of the counterparty settlement statement read (D515, P46 Phase A).
-- Terms are an election of their own, revisioned by agreement code; a statement creates no payable and records nothing.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch WHERE id=true FOR UPDATE;
INSERT INTO security.permissions VALUES('ReadSettlementStatements');
INSERT INTO security.roles VALUES(gen_random_uuid(),'settlement_officer','Settlement statements');
-- Human trade readers retain the mixed-book read prerequisites selected by D444/D460.
INSERT INTO security.role_permissions SELECT id,p FROM security.roles
 CROSS JOIN unnest(ARRAY['ReadMarketData','ReadTrades','ReadTradeParties','ReadPhysical','ReadRecInventory','ReadGasOwnedHoldings','ReadSettlementStatements'])p
 WHERE code='settlement_officer';
-- The role is opt-in; no existing principal receives it.

-- A terms revision names the agreement by code and pins, as evidence, the exact agreement revision it was recorded against.
-- Its business meaning is its effective delivery month, so reads select revisions by knowledge alone.
ALTER TABLE desk.agreements ADD UNIQUE(catalog_id,id,code);
CREATE TABLE desk.settlement_terms(
 catalog_id uuid NOT NULL,id uuid NOT NULL,agreement_code ref_data.code NOT NULL,revision integer NOT NULL CHECK(revision BETWEEN 1 AND 1000),
 agreement_id uuid NOT NULL,
 effective_month date NOT NULL CHECK(isfinite(effective_month) AND extract(day FROM effective_month)=1),
 procedure text NOT NULL CHECK(procedure IN('gross_each_payee_invoices_v1','net_we_issue_v1','net_counterparty_issues_v1')),
 scope_policy text NOT NULL CHECK(scope_policy='agreement_delivery_month_v1'),
 -- Only physical gas has a statement consumer.
 products text[] NOT NULL CHECK(cardinality(products)=1 AND products=ARRAY['physical_gas']::text[]),
 due_grouping text NOT NULL CHECK(due_grouping IN('due_instant_v1','due_date_in_zone_v1')),
 clock_catalog_id uuid,clock_revision_id uuid,clock_code ref_data.code,
 tax_treatment text NOT NULL CHECK(tax_treatment='no_tax_lines_v1'),
 actor_id uuid NOT NULL REFERENCES security.principals(id),publication_order integer NOT NULL,fact_hash bytea NOT NULL,
 PRIMARY KEY(catalog_id,id),UNIQUE(catalog_id,agreement_code,revision),
 CHECK((due_grouping='due_date_in_zone_v1')=(clock_code IS NOT NULL)
  AND (clock_catalog_id IS NULL)=(clock_code IS NULL) AND (clock_revision_id IS NULL)=(clock_code IS NULL)),
 FOREIGN KEY(catalog_id,agreement_id,agreement_code) REFERENCES desk.agreements(catalog_id,id,code),
 FOREIGN KEY(clock_catalog_id,clock_revision_id,clock_code) REFERENCES ref_data.clock_captures(catalog_id,revision_id,clock_code),
 FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order)
);
ALTER TABLE desk.settlement_terms OWNER TO openetrm_security_owner;
ALTER TABLE desk.settlement_terms ENABLE ROW LEVEL SECURITY;
ALTER TABLE desk.settlement_terms FORCE ROW LEVEL SECURITY;
CREATE POLICY internal_content ON desk.settlement_terms TO openetrm_security_owner USING(true) WITH CHECK(true);
CREATE TRIGGER immutable_record BEFORE UPDATE OR DELETE ON desk.settlement_terms FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt();

-- One terms revision for an agreement. Saving the same terms as the current head returns that head; anything else is a new
-- revision against the expected head, so terms that were superseded can govern again only by being stated again.
CREATE FUNCTION desk.save_settlement_terms(catalog uuid,operation uuid,body jsonb) RETURNS jsonb
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE actor uuid;original_until timestamptz;expected int;agreement desk.agreements;head desk.settlement_terms;month date;agreement_ref uuid;
 clock_ref jsonb;clock_catalog uuid;clock_revision uuid;clock_name text;products text[];terms jsonb;fingerprint bytea;request_hash bytea;
 receipt desk.requests;identifier uuid;rev int;result jsonb;
BEGIN
 IF operation IS NULL OR operation='00000000-0000-0000-0000-000000000000' THEN RAISE EXCEPTION 'settlement_terms_input';END IF;
 actor=desk.authority(catalog,'ManageAgreements',true);original_until=security.authority_until('ManageAgreements');
 IF NOT trading.rec_keys(body,ARRAY['agreementId','effectiveMonth','procedure','scopePolicy','products','dueGrouping','clock','taxTreatment','expectedRevision'])
  OR jsonb_typeof(body->'agreementId') IS DISTINCT FROM 'string' OR jsonb_typeof(body->'effectiveMonth') IS DISTINCT FROM 'string'
  OR jsonb_typeof(body->'expectedRevision') IS DISTINCT FROM 'number' OR jsonb_typeof(body->'products') IS DISTINCT FROM 'array'
  OR jsonb_typeof(body->'clock') NOT IN('object','null') THEN RAISE EXCEPTION 'settlement_terms_input';END IF;
 IF jsonb_typeof(body->'procedure') IS DISTINCT FROM 'string' OR jsonb_typeof(body->'scopePolicy') IS DISTINCT FROM 'string'
  OR jsonb_typeof(body->'dueGrouping') IS DISTINCT FROM 'string' OR jsonb_typeof(body->'taxTreatment') IS DISTINCT FROM 'string'
  THEN RAISE EXCEPTION 'settlement_terms_policy';END IF;
 expected=(body->>'expectedRevision')::int;month=(body->>'effectiveMonth')::date;agreement_ref=(body->>'agreementId')::uuid;
 IF expected<0 OR NOT isfinite(month) OR extract(day FROM month)<>1 THEN RAISE EXCEPTION 'settlement_terms_input';END IF;
 SELECT array_agg(DISTINCT x ORDER BY x) INTO products FROM jsonb_array_elements_text(body->'products')x;
 IF products IS DISTINCT FROM ARRAY['physical_gas']::text[] OR jsonb_array_length(body->'products')<>1 THEN RAISE EXCEPTION 'settlement_terms_product';END IF;
 IF body->>'procedure' NOT IN('gross_each_payee_invoices_v1','net_we_issue_v1','net_counterparty_issues_v1')
  OR body->>'scopePolicy' IS DISTINCT FROM 'agreement_delivery_month_v1' OR body->>'taxTreatment' IS DISTINCT FROM 'no_tax_lines_v1'
  OR body->>'dueGrouping' NOT IN('due_instant_v1','due_date_in_zone_v1') THEN RAISE EXCEPTION 'settlement_terms_policy';END IF;
 clock_ref=body->'clock';
 IF (body->>'dueGrouping'='due_date_in_zone_v1')<>(jsonb_typeof(clock_ref)='object') THEN RAISE EXCEPTION 'settlement_terms_clock';END IF;
 IF jsonb_typeof(clock_ref)='object' THEN
  IF NOT trading.rec_keys(clock_ref,ARRAY['catalogId','revisionId','code']) THEN RAISE EXCEPTION 'settlement_terms_clock';END IF;
  clock_catalog=(clock_ref->>'catalogId')::uuid;clock_revision=(clock_ref->>'revisionId')::uuid;clock_name=clock_ref->>'code';
  IF NOT EXISTS(SELECT FROM ref_data.clock_captures c JOIN ref_data.revisions r ON(r.catalog_id,r.id,r.state)=(c.catalog_id,c.revision_id,'sealed')
    WHERE(c.catalog_id,c.revision_id,c.clock_code)=(clock_catalog,clock_revision,clock_name))
   OR NOT security.reference_access(clock_catalog,'ReadMarketData') OR NOT security.reference_version_visible(clock_catalog,clock_revision)
   THEN RAISE EXCEPTION 'settlement_terms_clock';END IF;
 END IF;
 terms=jsonb_build_object('operation','settlement_terms_v1','agreementId',agreement_ref,'effectiveMonth',month,'procedure',body->>'procedure',
  'scopePolicy',body->>'scopePolicy','products',to_jsonb(products),'dueGrouping',body->>'dueGrouping','taxTreatment',body->>'taxTreatment',
  'clock',CASE WHEN clock_name IS NULL THEN NULL ELSE jsonb_build_array(clock_catalog,clock_revision,clock_name) END);
 fingerprint=sha256(convert_to(terms::text,'UTF8'));request_hash=sha256(fingerprint||int4send(expected));
 PERFORM pg_advisory_xact_lock(730849102);
 PERFORM desk.authority(catalog,'ManageAgreements',true);
 PERFORM desk.require_authority(catalog,'ManageAgreements',original_until);
 SELECT * INTO receipt FROM desk.requests WHERE(catalog_id,actor_id,operation_id)=(catalog,actor,operation);
 IF FOUND THEN
  IF receipt.command_hash<>request_hash THEN RAISE EXCEPTION 'desk_request_conflict';END IF;
  RETURN receipt.outcome;
 END IF;
 -- The evidence is the agreement's current revision: terms are never recorded against a superseded one.
 SELECT * INTO agreement FROM desk.agreements a WHERE(a.catalog_id,a.id)=(catalog,agreement_ref);
 IF agreement.id IS NULL OR NOT desk.visible(catalog,agreement.publication_order,agreement.effective_at)
  OR NOT 'physical_gas'=ANY(agreement.products) THEN RAISE EXCEPTION 'settlement_terms_agreement';END IF;
 IF EXISTS(SELECT FROM desk.agreements a WHERE(a.catalog_id,a.code)=(catalog,agreement.code) AND a.revision>agreement.revision) THEN RAISE EXCEPTION 'desk_stale';END IF;
 SELECT * INTO head FROM desk.settlement_terms t WHERE(t.catalog_id,t.agreement_code)=(catalog,agreement.code) ORDER BY t.revision DESC LIMIT 1;
 IF head.id IS NOT NULL AND head.fact_hash=fingerprint THEN identifier=head.id;rev=head.revision;
 ELSE
  IF expected<>coalesce(head.revision,0) THEN RAISE EXCEPTION 'desk_stale';END IF;
  identifier=gen_random_uuid();rev=expected+1;
  INSERT INTO desk.settlement_terms VALUES(catalog,identifier,agreement.code,rev,agreement.id,month,body->>'procedure',body->>'scopePolicy',products,
   body->>'dueGrouping',clock_catalog,clock_revision,clock_name,body->>'taxTreatment',actor,desk.publication(catalog),fingerprint);
 END IF;
 result=jsonb_build_object('id',identifier,'agreementCode',agreement.code,'revision',rev);
 INSERT INTO desk.requests VALUES(catalog,actor,operation,request_hash,result);
 PERFORM desk.require_authority(catalog,'ManageAgreements',original_until);
 RETURN result;
END$$;

-- Terms revisions and their supported choices, for the agreement editor. Working data only, like the bilateral directory.
CREATE FUNCTION desk.settlement_terms_directory(catalog uuid) RETURNS jsonb
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 PERFORM desk.authority(catalog,'ReadTradeParties',false);
 RETURN jsonb_build_object(
  'procedures',jsonb_build_array('gross_each_payee_invoices_v1','net_we_issue_v1','net_counterparty_issues_v1'),
  'dueGroupings',jsonb_build_array('due_instant_v1','due_date_in_zone_v1'),'products',jsonb_build_array('physical_gas'),
  'scopePolicy','agreement_delivery_month_v1','taxTreatment','no_tax_lines_v1','working',security.current_write_context(),
  'canEdit',security.trading_access(catalog,'ManageAgreements') AND security.current_write_context(),
  'terms',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',t.id,'agreementCode',t.agreement_code,'revision',t.revision,'agreementId',t.agreement_id,
    'effectiveMonth',t.effective_month,'procedure',t.procedure,'scopePolicy',t.scope_policy,'products',to_jsonb(t.products),'dueGrouping',t.due_grouping,
    'clock',CASE WHEN t.clock_code IS NULL THEN NULL ELSE jsonb_build_object('catalogId',t.clock_catalog_id,'revisionId',t.clock_revision_id,'code',t.clock_code) END,
    'taxTreatment',t.tax_treatment) ORDER BY t.agreement_code,t.revision DESC),'[]')
   FROM desk.settlement_terms t WHERE t.catalog_id=catalog AND desk.visible(catalog,t.publication_order,'-infinity')),
  -- The agreements terms may be recorded against: each agreement's current revision, where it covers physical gas.
  'agreements',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',a.id,'code',a.code,'name',a.name,'revision',a.revision) ORDER BY a.code),'[]') FROM(
   SELECT DISTINCT ON(a.code) a.* FROM desk.agreements a WHERE a.catalog_id=catalog AND desk.visible(catalog,a.publication_order,a.effective_at)
   ORDER BY a.code,a.revision DESC)a WHERE 'physical_gas'=ANY(a.products)),
  'clocks',(SELECT coalesce(jsonb_agg(jsonb_build_object('catalogId',c.catalog_id,'revisionId',c.revision_id,'code',c.clock_code) ORDER BY c.clock_code,c.revision_id),'[]')
   FROM ref_data.clock_captures c JOIN ref_data.revisions r ON(r.catalog_id,r.id,r.state)=(c.catalog_id,c.revision_id,'sealed')
   WHERE security.reference_access(c.catalog_id,'ReadMarketData') AND security.reference_version_visible(c.catalog_id,c.revision_id)));
END$$;

-- The gas trades active in the month whose latest visible revision names the selected parties, at the selected business time
-- and knowledge cutoff, each with that revision's agreement, the agreement of every determination of the month, and the terms revisions of those agreements.
-- The statement read assesses each trade's month through the gas bill inputs it already reads.
CREATE FUNCTION security.read_settlement_gas_trades(catalog uuid,context uuid,as_of timestamptz,delivery_month date,entity uuid,party uuid) RETURNS jsonb
 LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE until_at timestamptz;month_end date;heads jsonb;trades jsonb;codes text[];result jsonb;BEGIN
 IF security.trading_access(catalog,'ReadSettlementStatements') IS NOT TRUE OR security.trading_access(catalog,'ReadTradeParties') IS NOT TRUE
  THEN RAISE EXCEPTION 'settlement_denied' USING ERRCODE='42501';END IF;
 IF delivery_month IS NULL OR NOT isfinite(delivery_month) OR extract(day FROM delivery_month)<>1 THEN RAISE EXCEPTION 'settlement_statement_input';END IF;
 month_end=(delivery_month+interval '1 month')::date;
 until_at=least(settlement_data.futures_margin_preview_authority(catalog),security.authority_until('ReadSettlementStatements'),
  security.authority_until('ReadTradeParties'));
 SELECT coalesce(jsonb_agg(jsonb_build_object('trade_id',h.trade_id,'revision',h.revision,'legal_entity_id',h.legal_entity_id,
   'counterparty_id',h.counterparty_id) ORDER BY h.trade_id),'[]') INTO heads FROM(
  SELECT DISTINCT ON(r.trade_id) r.* FROM trading.gas_trade_revisions r WHERE r.catalog_id=catalog
   AND security.ppa_visible_at(catalog,r.publication_order,r.effective_at,context,as_of) ORDER BY r.trade_id,r.revision DESC)h
 WHERE(entity IS NULL OR h.legal_entity_id=entity) AND(party IS NULL OR h.counterparty_id=party)
  AND(EXISTS(SELECT FROM trading.gas_component_terms m WHERE m.catalog_id=catalog AND m.delivery_from<month_end AND m.delivery_to>delivery_month
    AND m.instrument_id IN(SELECT b.instrument_id FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id)=(catalog,h.trade_id) UNION SELECT h.instrument_id))
   OR EXISTS(SELECT FROM trading.gas_cash_determinations d WHERE(d.catalog_id,d.trade_id)=(catalog,h.trade_id) AND d.day>=delivery_month AND d.day<month_end
    AND security.ppa_visible_at(catalog,d.publication_order,d.effective_at,context,as_of))
   OR EXISTS(SELECT FROM trading.gas_bills b WHERE(b.catalog_id,b.trade_id,b.month)=(catalog,h.trade_id,delivery_month)
    AND security.ppa_visible_at(catalog,b.publication_order,b.effective_at,context,as_of)));
 IF jsonb_array_length(heads)>256 THEN RAISE EXCEPTION 'settlement_statement_limit';END IF;
 SELECT coalesce(jsonb_agg(h||jsonb_build_object(
   'agreement_code',security.settlement_agreement_code(catalog,(h->>'trade_id')::uuid,(h->>'revision')::integer,context,as_of),
   'determinations',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',d.id,
     'agreement_code',security.settlement_agreement_code(catalog,d.trade_id,d.trade_revision,context,as_of)) ORDER BY d.id),'[]')
    FROM trading.gas_cash_determinations d WHERE(d.catalog_id,d.trade_id)=(catalog,(h->>'trade_id')::uuid)
     AND d.day>=delivery_month AND d.day<month_end AND security.ppa_visible_at(catalog,d.publication_order,d.effective_at,context,as_of)))
  ORDER BY h->>'trade_id'),'[]') INTO trades FROM jsonb_array_elements(heads)h;
 SELECT array_agg(DISTINCT c) INTO codes FROM(SELECT t->>'agreement_code' c FROM jsonb_array_elements(trades)t
  UNION ALL SELECT d->>'agreement_code' FROM jsonb_array_elements(trades)t,jsonb_array_elements(t->'determinations')d)x WHERE c IS NOT NULL;
 result=jsonb_build_object('trades',trades,
  'parties',jsonb_build_object(
   'entities',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',p.id,'code',p.code,'name',p.name,'revision',p.revision) ORDER BY p.name),'[]') FROM(
    SELECT DISTINCT ON(e.id) e.* FROM trading.legal_entities e WHERE e.catalog_id=catalog
     AND e.id IN(SELECT (t->>'legal_entity_id')::uuid FROM jsonb_array_elements(trades)t)
     AND security.ppa_visible_at(catalog,e.publication_order,e.effective_at,context,as_of) ORDER BY e.id,e.revision DESC)p),
   'counterparties',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',p.id,'code',p.code,'name',p.name,'revision',p.revision) ORDER BY p.name),'[]') FROM(
    SELECT DISTINCT ON(e.id) e.* FROM trading.counterparties e WHERE e.catalog_id=catalog
     AND e.id IN(SELECT (t->>'counterparty_id')::uuid FROM jsonb_array_elements(trades)t)
     AND security.ppa_visible_at(catalog,e.publication_order,e.effective_at,context,as_of) ORDER BY e.id,e.revision DESC)p)),
  'agreements',(SELECT coalesce(jsonb_agg(jsonb_build_object('code',a.code,'name',a.name,'revision',a.revision) ORDER BY a.code),'[]') FROM(
    SELECT DISTINCT ON(a.code) a.* FROM desk.agreements a WHERE a.catalog_id=catalog AND a.code=ANY(coalesce(codes,'{}'))
     AND security.ppa_visible_at(catalog,a.publication_order,a.effective_at,context,as_of) ORDER BY a.code,a.revision DESC)a),
  'terms',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',t.id,'agreement_code',t.agreement_code,'revision',t.revision,'effective_month',t.effective_month,
    'procedure',t.procedure,'due_grouping',t.due_grouping,'products',to_jsonb(t.products),'tax_treatment',t.tax_treatment,
    'clock_catalog_id',t.clock_catalog_id,'clock_revision_id',t.clock_revision_id,'clock_code',t.clock_code) ORDER BY t.agreement_code,t.revision),'[]')
   FROM desk.settlement_terms t WHERE t.catalog_id=catalog AND t.agreement_code=ANY(coalesce(codes,'{}'))
    AND security.ppa_visible_at(catalog,t.publication_order,as_of,context,as_of)));
 PERFORM lifecycle.require_read(catalog,until_at);
 IF security.trading_access(catalog,'ReadSettlementStatements') IS NOT TRUE OR security.trading_access(catalog,'ReadTradeParties') IS NOT TRUE
  THEN RAISE EXCEPTION 'settlement_denied' USING ERRCODE='42501';END IF;
 RETURN result;
END$$;

-- The agreement a visible trade revision was admitted under, or null when no admission is visible.
CREATE FUNCTION security.settlement_agreement_code(catalog uuid,trade uuid,trade_revision integer,context uuid,as_of timestamptz) RETURNS text
 LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT g.code FROM desk.admissions a JOIN desk.agreements g ON(g.catalog_id,g.id)=(a.catalog_id,a.agreement_id)
 WHERE(a.catalog_id,a.trade_id,a.revision)=(catalog,trade,trade_revision) AND security.ppa_visible_at(catalog,a.publication_order,a.effective_at,context,as_of)
$$;

DO $$DECLARE f regprocedure;BEGIN
 FOREACH f IN ARRAY ARRAY['desk.save_settlement_terms(uuid,uuid,jsonb)','desk.settlement_terms_directory(uuid)',
  'security.read_settlement_gas_trades(uuid,uuid,timestamptz,date,uuid,uuid)','security.settlement_agreement_code(uuid,uuid,integer,uuid,timestamptz)']::regprocedure[] LOOP
  EXECUTE format('ALTER FUNCTION %s OWNER TO openetrm_security_owner',f);EXECUTE format('REVOKE ALL ON FUNCTION %s FROM PUBLIC',f);
 END LOOP;
END$$;
GRANT EXECUTE ON FUNCTION desk.save_settlement_terms(uuid,uuid,jsonb),desk.settlement_terms_directory(uuid),
 security.read_settlement_gas_trades(uuid,uuid,timestamptz,date,uuid,uuid) TO openetrm_runtime;
COMMIT;
