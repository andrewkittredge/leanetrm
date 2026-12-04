-- Counterparty document series, party billing details and numbered counterparty documents over the settlement
-- statement (D523, P46 Phase B). A document records which issued gas trade bills it covers; it creates no payable.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch WHERE id=true FOR UPDATE;
INSERT INTO security.permissions VALUES('IssueSettlementDocuments'),('ManageDocumentSeries'),('ManageBillingDetails');
INSERT INTO security.roles VALUES(gen_random_uuid(),'settlement_administrator','Settlement document setup');
INSERT INTO security.role_permissions SELECT id,'IssueSettlementDocuments' FROM security.roles WHERE code='settlement_officer';
-- Human trade readers retain the mixed-book read prerequisites selected by D444/D460.
INSERT INTO security.role_permissions SELECT id,p FROM security.roles
 CROSS JOIN unnest(ARRAY['ReadMarketData','ReadTrades','ReadTradeParties','ReadPhysical','ReadRecInventory','ReadGasOwnedHoldings','ReadSettlementStatements',
  'ManageDocumentSeries','ManageBillingDetails'])p
 WHERE code='settlement_administrator';
-- The role is opt-in; no existing principal receives it.

-- A series is one legal entity's immutable numbering format. Its documents are dated by one exact published clock.
CREATE TABLE settlement_data.document_series(
 catalog_id uuid NOT NULL,id uuid NOT NULL,code ref_data.code NOT NULL,legal_entity_id uuid NOT NULL,legal_entity_revision integer NOT NULL,
 prefix text NOT NULL CHECK(prefix~'^[A-Z0-9/-]{0,16}$'),width integer NOT NULL CHECK(width BETWEEN 1 AND 12),
 first_number bigint NOT NULL CHECK(first_number>=1),
 clock_catalog_id uuid NOT NULL,clock_revision_id uuid NOT NULL,clock_code ref_data.code NOT NULL,
 actor_id uuid NOT NULL REFERENCES security.principals(id),publication_order integer NOT NULL,fact_hash bytea NOT NULL,
 PRIMARY KEY(catalog_id,id),UNIQUE(catalog_id,code),UNIQUE(catalog_id,id,legal_entity_id),
 CHECK(first_number<10::numeric^width),
 FOREIGN KEY(catalog_id,legal_entity_id,legal_entity_revision) REFERENCES trading.legal_entities(catalog_id,id,revision),
 FOREIGN KEY(clock_catalog_id,clock_revision_id,clock_code) REFERENCES ref_data.clock_captures(catalog_id,revision_id,clock_code),
 FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order)
);

-- Billing details of one party, effective-dated and revisioned. A document pins the revision in force at its effective time.
CREATE FUNCTION desk.billing_address_valid(lines text[]) RETURNS boolean LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT cardinality(lines) BETWEEN 1 AND 6 AND NOT EXISTS(SELECT FROM unnest(lines) x WHERE x IS NULL OR x<>btrim(x) OR length(x) NOT BETWEEN 1 AND 100)
$$;
CREATE TABLE desk.legal_entity_billing_details(
 catalog_id uuid NOT NULL,id uuid NOT NULL,party_id uuid NOT NULL,party_revision integer NOT NULL,revision integer NOT NULL CHECK(revision BETWEEN 1 AND 1000),
 effective_at ref_data.instant NOT NULL,address_lines text[] NOT NULL CHECK(desk.billing_address_valid(address_lines)),
 country_code text NOT NULL CHECK(country_code~'^[A-Z]{2}$'),
 invoice_contact text NOT NULL CHECK(invoice_contact=btrim(invoice_contact) AND length(invoice_contact) BETWEEN 1 AND 200),
 tax_registration text CHECK(tax_registration=btrim(tax_registration) AND length(tax_registration) BETWEEN 1 AND 100),
 actor_id uuid NOT NULL REFERENCES security.principals(id),publication_order integer NOT NULL,fact_hash bytea NOT NULL,
 PRIMARY KEY(catalog_id,id),UNIQUE(catalog_id,party_id,revision),UNIQUE(catalog_id,id,party_id)
);
CREATE TABLE desk.counterparty_billing_details(LIKE desk.legal_entity_billing_details INCLUDING ALL);
ALTER TABLE desk.legal_entity_billing_details
 ADD FOREIGN KEY(catalog_id,party_id,party_revision) REFERENCES trading.legal_entities(catalog_id,id,revision),
 ADD FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order);
ALTER TABLE desk.counterparty_billing_details
 ADD FOREIGN KEY(actor_id) REFERENCES security.principals(id),
 ADD FOREIGN KEY(catalog_id,party_id,party_revision) REFERENCES trading.counterparties(catalog_id,id,revision),
 ADD FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order);

-- A document of one statement scope (agreement and delivery month), currency and kind. Ordinal one is the original; each
-- later ordinal is an adjustment that names its predecessor. Every value it prints is pinned by an exact reference.
ALTER TABLE desk.settlement_terms ADD UNIQUE(catalog_id,id,agreement_code);
CREATE TABLE settlement_data.counterparty_documents(
 catalog_id uuid NOT NULL,id uuid NOT NULL,agreement_code ref_data.code NOT NULL,agreement_id uuid NOT NULL,
 month date NOT NULL CHECK(isfinite(month) AND extract(day FROM month)=1),
 reference_catalog_id uuid NOT NULL,reference_revision_id uuid NOT NULL,currency_code ref_data.code NOT NULL,
 kind text NOT NULL CHECK(kind IN('invoice','net_statement')),ordinal integer NOT NULL CHECK(ordinal BETWEEN 1 AND 1000),previous_id uuid,
 terms_id uuid NOT NULL,series_id uuid NOT NULL,
 legal_entity_id uuid NOT NULL,legal_entity_revision integer NOT NULL,counterparty_id uuid NOT NULL,counterparty_revision integer NOT NULL,
 legal_entity_details_id uuid NOT NULL,counterparty_details_id uuid NOT NULL,
 number bigint NOT NULL CHECK(number>=1),display_number text NOT NULL,document_date date NOT NULL CHECK(isfinite(document_date)),
 label text NOT NULL CHECK(label IN('invoice','credit_note','nil_statement','net_statement')),
 receive_total ref_data.exact_number NOT NULL,pay_total ref_data.exact_number NOT NULL,net_total ref_data.exact_number,
 issued_after_due boolean NOT NULL,layout_version text NOT NULL CHECK(layout_version='counterparty_document_layout_v1'),
 content_digest text NOT NULL CHECK(content_digest~'^[0-9a-f]{64}$'),
 evidence text NOT NULL CHECK(evidence=btrim(evidence) AND length(evidence) BETWEEN 1 AND 500),
 actor_id uuid NOT NULL REFERENCES security.principals(id),publication_order integer NOT NULL,effective_at ref_data.instant NOT NULL,
 PRIMARY KEY(catalog_id,id),
 UNIQUE(catalog_id,agreement_code,month,reference_catalog_id,reference_revision_id,currency_code,kind,ordinal),
 UNIQUE(catalog_id,id,agreement_code,month,reference_catalog_id,reference_revision_id,currency_code,kind),
 UNIQUE(catalog_id,previous_id),UNIQUE(catalog_id,series_id,number),
 CHECK((ordinal=1)=(previous_id IS NULL)),CHECK((kind='net_statement')=(net_total IS NOT NULL)),
 FOREIGN KEY(catalog_id,previous_id,agreement_code,month,reference_catalog_id,reference_revision_id,currency_code,kind)
  REFERENCES settlement_data.counterparty_documents(catalog_id,id,agreement_code,month,reference_catalog_id,reference_revision_id,currency_code,kind),
 FOREIGN KEY(catalog_id,agreement_id,agreement_code) REFERENCES desk.agreements(catalog_id,id,code),
 FOREIGN KEY(reference_catalog_id,reference_revision_id,currency_code) REFERENCES ref_data.currencies(catalog_id,revision_id,code),
 FOREIGN KEY(catalog_id,terms_id,agreement_code) REFERENCES desk.settlement_terms(catalog_id,id,agreement_code),
 FOREIGN KEY(catalog_id,series_id,legal_entity_id) REFERENCES settlement_data.document_series(catalog_id,id,legal_entity_id),
 FOREIGN KEY(catalog_id,legal_entity_id,legal_entity_revision) REFERENCES trading.legal_entities(catalog_id,id,revision),
 FOREIGN KEY(catalog_id,counterparty_id,counterparty_revision) REFERENCES trading.counterparties(catalog_id,id,revision),
 FOREIGN KEY(catalog_id,legal_entity_details_id,legal_entity_id) REFERENCES desk.legal_entity_billing_details(catalog_id,id,party_id),
 FOREIGN KEY(catalog_id,counterparty_details_id,counterparty_id) REFERENCES desk.counterparty_billing_details(catalog_id,id,party_id),
 FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order)
);
-- A gas bill's direction is on at most one document, with all of its due instants.
CREATE TABLE settlement_data.counterparty_document_gas_bills(
 catalog_id uuid NOT NULL,document_id uuid NOT NULL,bill_id uuid NOT NULL,direction integer NOT NULL CHECK(direction IN(-1,1)),
 PRIMARY KEY(catalog_id,document_id,bill_id,direction),UNIQUE(catalog_id,bill_id,direction),
 FOREIGN KEY(catalog_id,document_id) REFERENCES settlement_data.counterparty_documents(catalog_id,id),
 FOREIGN KEY(catalog_id,bill_id) REFERENCES trading.gas_bills(catalog_id,id)
);
CREATE TABLE settlement_data.counterparty_document_due_rows(
 catalog_id uuid NOT NULL,document_id uuid NOT NULL,due_group text NOT NULL CHECK(length(due_group) BETWEEN 10 AND 40),
 receive ref_data.exact_number NOT NULL,pay ref_data.exact_number NOT NULL,net ref_data.exact_number,
 PRIMARY KEY(catalog_id,document_id,due_group),
 FOREIGN KEY(catalog_id,document_id) REFERENCES settlement_data.counterparty_documents(catalog_id,id)
);
-- One line is one covered bill's amount in one direction and native due instant.
CREATE TABLE settlement_data.counterparty_document_gas_lines(
 catalog_id uuid NOT NULL,document_id uuid NOT NULL,bill_id uuid NOT NULL,direction integer NOT NULL,due_at ref_data.instant NOT NULL,
 due_group text NOT NULL,amount ref_data.exact_number NOT NULL,
 PRIMARY KEY(catalog_id,document_id,bill_id,direction,due_at),
 FOREIGN KEY(catalog_id,document_id,bill_id,direction) REFERENCES settlement_data.counterparty_document_gas_bills(catalog_id,document_id,bill_id,direction),
 FOREIGN KEY(catalog_id,document_id,due_group) REFERENCES settlement_data.counterparty_document_due_rows(catalog_id,document_id,due_group)
);
-- Payments that monthly bills do not cover, listed on the document with their reason.
CREATE TABLE settlement_data.counterparty_document_exclusions(
 catalog_id uuid NOT NULL,document_id uuid NOT NULL,trade_id uuid NOT NULL,cash_slot integer NOT NULL,code text NOT NULL,
 reason text NOT NULL CHECK(reason IN('payment_kind','stage','rights','index_convention')),
 PRIMARY KEY(catalog_id,document_id,trade_id,cash_slot),
 FOREIGN KEY(catalog_id,document_id) REFERENCES settlement_data.counterparty_documents(catalog_id,id),
 FOREIGN KEY(catalog_id,trade_id) REFERENCES trading.trades(catalog_id,id)
);
CREATE TABLE settlement_data.counterparty_document_commands(
 catalog_id uuid NOT NULL,operation_id uuid NOT NULL,actor_id uuid NOT NULL REFERENCES security.principals(id),document_id uuid NOT NULL,
 request jsonb NOT NULL CHECK(pg_column_size(request)<=16384),outcome jsonb NOT NULL,
 PRIMARY KEY(catalog_id,operation_id),FOREIGN KEY(catalog_id,document_id) REFERENCES settlement_data.counterparty_documents(catalog_id,id)
);
DO $$DECLARE t text;BEGIN
 FOREACH t IN ARRAY ARRAY['settlement_data.document_series','desk.legal_entity_billing_details','desk.counterparty_billing_details',
  'settlement_data.counterparty_documents','settlement_data.counterparty_document_gas_bills','settlement_data.counterparty_document_due_rows',
  'settlement_data.counterparty_document_gas_lines','settlement_data.counterparty_document_exclusions','settlement_data.counterparty_document_commands'] LOOP
  EXECUTE format('ALTER TABLE %s OWNER TO openetrm_security_owner',t);
  EXECUTE format('ALTER TABLE %s ENABLE ROW LEVEL SECURITY',t);
  EXECUTE format('ALTER TABLE %s FORCE ROW LEVEL SECURITY',t);
  EXECUTE format('CREATE POLICY internal_content ON %s TO openetrm_security_owner USING(true) WITH CHECK(true)',t);
  EXECUTE format('CREATE TRIGGER immutable_record BEFORE UPDATE OR DELETE ON %s FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt()',t);
 END LOOP;
END$$;

CREATE FUNCTION settlement_data.instant_text(value timestamptz) RETURNS text LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT to_char(value AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"')
$$;
-- The local date of an instant under one exact published clock capture, or null outside its captured coverage. The coverage
-- includes its end instant, as the statement read's clock and the published clock admission read it.
CREATE FUNCTION settlement_data.clock_local_date(catalog uuid,revision uuid,clock_name text,instant timestamptz) RETURNS date
 LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 SELECT ((instant AT TIME ZONE 'UTC')+make_interval(mins=>(r->>'Minutes')::integer))::date
 FROM ref_data.clock_captures c CROSS JOIN LATERAL jsonb_array_elements(c.payload::jsonb->'Runs') r
 WHERE(c.catalog_id,c.revision_id,c.clock_code)=(catalog,revision,clock_name) AND instant>=(c.payload::jsonb->>'From')::timestamptz
  AND instant<=(c.payload::jsonb->>'To')::timestamptz AND(r->>'From')::timestamptz<=instant
 ORDER BY(r->>'From')::timestamptz DESC LIMIT 1
$$;
-- A due instant's group under the governing terms, spelled as the statement read spells it.
CREATE FUNCTION settlement_data.counterparty_due_group(terms desk.settlement_terms,due timestamptz) RETURNS text
 LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 SELECT CASE terms.due_grouping
  WHEN 'due_instant_v1' THEN to_char(due AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US')||'0Z'
  WHEN 'due_date_in_zone_v1' THEN to_char(settlement_data.clock_local_date(terms.clock_catalog_id,terms.clock_revision_id,terms.clock_code,due),'YYYY-MM-DD') END
$$;
-- Two terms revisions elect the same documents when every field that applies to gas agrees.
CREATE FUNCTION settlement_data.same_election(a desk.settlement_terms,b desk.settlement_terms) RETURNS boolean
 LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT(a.procedure,a.scope_policy,a.products,a.due_grouping,a.clock_catalog_id,a.clock_revision_id,a.clock_code,a.tax_treatment)
  IS NOT DISTINCT FROM(b.procedure,b.scope_policy,b.products,b.due_grouping,b.clock_catalog_id,b.clock_revision_id,b.clock_code,b.tax_treatment)
$$;
-- What an issue must have reviewed: every input that appears on or governs the document. Covered bills are immutable, so
-- naming them binds their amounts; the due grouping is bound through the terms revision.
CREATE FUNCTION settlement_data.counterparty_document_digest(kind text,agreement uuid,month date,reference_catalog uuid,reference_revision uuid,currency text,
 terms uuid,series uuid,document_date date,entity uuid,entity_revision integer,entity_details uuid,party uuid,party_revision integer,party_details uuid,
 bills text[],exclusions text[]) RETURNS text LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT encode(sha256(convert_to(concat_ws(E'\n','counterparty_document_layout_v1','kind='||kind,'agreement='||agreement,'month='||to_char(month,'YYYY-MM-DD'),
  'currency='||reference_catalog||'/'||reference_revision||'/'||currency,'terms='||terms,'series='||series,'date='||to_char(document_date,'YYYY-MM-DD'),
  'entity='||entity||'/'||entity_revision||'/'||entity_details,'counterparty='||party||'/'||party_revision||'/'||party_details,
  (SELECT string_agg('bill='||x,E'\n' ORDER BY x) FROM unnest(bills)x),(SELECT string_agg('excluded='||x,E'\n' ORDER BY x) FROM unnest(exclusions)x)),'UTF8')),'hex')
$$;

-- The views a document prints, shared by the preview and the issued document so both read identically.
CREATE FUNCTION settlement_data.document_terms_view(t desk.settlement_terms) RETURNS jsonb LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT jsonb_build_object('id',t.id,'revision',t.revision,'effectiveMonth',to_char(t.effective_month,'YYYY-MM-DD'),'procedure',t.procedure,
  'scopePolicy',t.scope_policy,'products',to_jsonb(t.products),'dueGrouping',t.due_grouping,'taxTreatment',t.tax_treatment,
  'clock',CASE WHEN t.clock_code IS NULL THEN NULL ELSE jsonb_build_object('catalogId',t.clock_catalog_id,'revisionId',t.clock_revision_id,'code',t.clock_code) END)
$$;
CREATE FUNCTION settlement_data.document_party_view(catalog uuid,kind text,party uuid,party_revision integer,details uuid) RETURNS jsonb
 LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 SELECT jsonb_build_object('id',p.id,'code',p.code,'name',p.name,'revision',p.revision,'details',(SELECT jsonb_build_object('id',d.id,'revision',d.revision,
   'effectiveAt',settlement_data.instant_text(d.effective_at),'addressLines',to_jsonb(d.address_lines),'countryCode',d.country_code,
   'invoiceContact',d.invoice_contact,'taxRegistration',d.tax_registration) FROM(
    SELECT * FROM desk.legal_entity_billing_details WHERE kind='legal_entity' UNION ALL SELECT * FROM desk.counterparty_billing_details WHERE kind='counterparty')d
   WHERE(d.catalog_id,d.id,d.party_id)=(catalog,details,party)))
 FROM(SELECT e.id,e.code,e.name,e.revision FROM trading.legal_entities e WHERE kind='legal_entity' AND(e.catalog_id,e.id,e.revision)=(catalog,party,party_revision)
  UNION ALL SELECT e.id,e.code,e.name,e.revision FROM trading.counterparties e WHERE kind='counterparty' AND(e.catalog_id,e.id,e.revision)=(catalog,party,party_revision))p
$$;
-- lines: [{trade_id,bill_id,bill_ordinal,direction,due_at,due_group,amount}], due: [{due_group,receive,pay,net}], excluded: [{trade_id,cash_slot,code,reason}].
CREATE FUNCTION settlement_data.document_body_view(lines jsonb,due jsonb,excluded jsonb,receive numeric,pay numeric,net numeric) RETURNS jsonb
 LANGUAGE sql IMMUTABLE SET search_path=pg_catalog AS $$
 SELECT jsonb_build_object(
  'lines',(SELECT coalesce(jsonb_agg(jsonb_build_object('tradeId',l.trade_id,'billId',l.bill_id,'billOrdinal',l.bill_ordinal,
    'direction',CASE l.direction WHEN 1 THEN 'receive' ELSE 'pay' END,'dueAt',settlement_data.instant_text(l.due_at),'dueGroup',l.due_group,
    'amount',trim_scale(l.amount)::text) ORDER BY l.trade_id,l.bill_ordinal,l.direction DESC,l.due_at),'[]')
   FROM jsonb_to_recordset(lines) l(trade_id uuid,bill_id uuid,bill_ordinal integer,direction integer,due_at timestamptz,due_group text,amount numeric)),
  'dueRows',(SELECT coalesce(jsonb_agg(jsonb_build_object('dueGroup',r.due_group,'receive',trim_scale(r.receive)::text,'pay',trim_scale(r.pay)::text,
    'net',trim_scale(r.net)::text) ORDER BY r.due_group),'[]') FROM jsonb_to_recordset(due) r(due_group text,receive numeric,pay numeric,net numeric)),
  'totals',jsonb_build_object('receive',trim_scale(receive)::text,'pay',trim_scale(pay)::text,'net',trim_scale(net)::text),
  'notIncluded',(SELECT coalesce(jsonb_agg(jsonb_build_object('tradeId',x.trade_id,'cashSlot',x.cash_slot,'code',x.code,'reason',x.reason)
    ORDER BY x.trade_id,x.cash_slot),'[]') FROM jsonb_to_recordset(excluded) x(trade_id uuid,cash_slot integer,code text,reason text)))
$$;
-- An issued document as every read returns it.
CREATE FUNCTION settlement_data.counterparty_document_view(d settlement_data.counterparty_documents) RETURNS jsonb
 LANGUAGE sql STABLE SET search_path=pg_catalog AS $$
 SELECT jsonb_build_object('id',d.id,'number',d.display_number,'kind',d.kind,'label',d.label,'ordinal',d.ordinal,'previousId',d.previous_id,
  'month',to_char(d.month,'YYYY-MM-DD'),'documentDate',to_char(d.document_date,'YYYY-MM-DD'),'issuedAfterDue',d.issued_after_due,
  'layoutVersion',d.layout_version,'contentDigest',d.content_digest,'evidence',d.evidence,'effectiveAt',settlement_data.instant_text(d.effective_at),
  'agreement',(SELECT jsonb_build_object('id',a.id,'code',a.code,'name',a.name,'revision',a.revision) FROM desk.agreements a WHERE(a.catalog_id,a.id)=(d.catalog_id,d.agreement_id)),
  'currency',jsonb_build_object('catalogId',d.reference_catalog_id,'revisionId',d.reference_revision_id,'code',d.currency_code),
  'terms',(SELECT settlement_data.document_terms_view(t) FROM desk.settlement_terms t WHERE(t.catalog_id,t.id)=(d.catalog_id,d.terms_id)),
  'series',(SELECT jsonb_build_object('id',s.id,'code',s.code) FROM settlement_data.document_series s WHERE(s.catalog_id,s.id)=(d.catalog_id,d.series_id)),
  'legalEntity',settlement_data.document_party_view(d.catalog_id,'legal_entity',d.legal_entity_id,d.legal_entity_revision,d.legal_entity_details_id),
  'counterparty',settlement_data.document_party_view(d.catalog_id,'counterparty',d.counterparty_id,d.counterparty_revision,d.counterparty_details_id))
 ||settlement_data.document_body_view(
  (SELECT coalesce(jsonb_agg(jsonb_build_object('trade_id',b.trade_id,'bill_id',l.bill_id,'bill_ordinal',b.ordinal,'direction',l.direction,'due_at',l.due_at,
    'due_group',l.due_group,'amount',l.amount)),'[]') FROM settlement_data.counterparty_document_gas_lines l
    JOIN trading.gas_bills b ON(b.catalog_id,b.id)=(l.catalog_id,l.bill_id) WHERE(l.catalog_id,l.document_id)=(d.catalog_id,d.id)),
  (SELECT coalesce(jsonb_agg(to_jsonb(r)),'[]') FROM settlement_data.counterparty_document_due_rows r WHERE(r.catalog_id,r.document_id)=(d.catalog_id,d.id)),
  (SELECT coalesce(jsonb_agg(to_jsonb(x)),'[]') FROM settlement_data.counterparty_document_exclusions x WHERE(x.catalog_id,x.document_id)=(d.catalog_id,d.id)),
  d.receive_total,d.pay_total,d.net_total)
$$;

CREATE FUNCTION settlement_data.require_document_reader(catalog uuid) RETURNS void LANGUAGE plpgsql SET search_path=pg_catalog AS $$BEGIN
 IF security.trading_access(catalog,'ReadSettlementStatements') IS NOT TRUE OR security.trading_access(catalog,'ReadTradeParties') IS NOT TRUE
  THEN RAISE EXCEPTION 'settlement_denied' USING ERRCODE='42501';END IF;
END$$;
CREATE FUNCTION settlement_data.require_document_issuer(catalog uuid,until_at timestamptz) RETURNS void LANGUAGE plpgsql SET search_path=pg_catalog AS $$BEGIN
 PERFORM settlement_data.require_document_reader(catalog);
 IF security.trading_access(catalog,'IssueSettlementDocuments') IS NOT TRUE OR security.current_write_context() IS NOT TRUE
  OR until_at IS NULL OR until_at<=clock_timestamp() THEN RAISE EXCEPTION 'settlement_denied' USING ERRCODE='42501';END IF;
END$$;
CREATE FUNCTION settlement_data.document_authority(catalog uuid) RETURNS timestamptz LANGUAGE sql SET search_path=pg_catalog AS $$
 SELECT least(settlement_data.futures_margin_preview_authority(catalog),security.authority_until('ReadSettlementStatements'),
  security.authority_until('ReadTradeParties'),security.authority_until('IssueSettlementDocuments'))
$$;

-- Series: create once, by code. The same series stated again returns it; a changed format needs a new code.
CREATE FUNCTION desk.save_document_series(catalog uuid,operation uuid,body jsonb) RETURNS jsonb
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE actor uuid;original_until timestamptz;entity trading.legal_entities;series_width integer;series_first bigint;clock_ref jsonb;
 fact jsonb;fingerprint bytea;receipt desk.requests;existing settlement_data.document_series;identifier uuid;result jsonb;
BEGIN
 IF operation IS NULL OR operation='00000000-0000-0000-0000-000000000000' THEN RAISE EXCEPTION 'settlement_series_input';END IF;
 actor=desk.authority(catalog,'ManageDocumentSeries',true);original_until=security.authority_until('ManageDocumentSeries');
 IF NOT trading.rec_keys(body,ARRAY['code','legalEntityId','prefix','width','firstNumber','clock'])
  OR jsonb_typeof(body->'code') IS DISTINCT FROM 'string' OR jsonb_typeof(body->'legalEntityId') IS DISTINCT FROM 'string'
  OR jsonb_typeof(body->'prefix') IS DISTINCT FROM 'string' OR jsonb_typeof(body->'width') IS DISTINCT FROM 'number'
  OR jsonb_typeof(body->'firstNumber') IS DISTINCT FROM 'number' OR jsonb_typeof(body->'clock') IS DISTINCT FROM 'object'
  OR body->>'code'!~'^[a-z][a-z0-9_]{0,47}$' OR body->>'prefix'!~'^[A-Z0-9/-]{0,16}$' OR body->>'width'!~'^[0-9]{1,2}$'
  OR body->>'firstNumber'!~'^[1-9][0-9]{0,11}$' OR body->>'legalEntityId'!~'^[0-9a-fA-F-]{36}$'
  THEN RAISE EXCEPTION 'settlement_series_input';END IF;
 series_width=(body->>'width')::integer;series_first=(body->>'firstNumber')::bigint;
 IF series_width NOT BETWEEN 1 AND 12 OR series_first>=10::numeric^series_width THEN RAISE EXCEPTION 'settlement_series_input';END IF;
 clock_ref=body->'clock';
 IF NOT trading.rec_keys(clock_ref,ARRAY['catalogId','revisionId','code']) OR NOT EXISTS(SELECT FROM ref_data.clock_captures c
   JOIN ref_data.revisions r ON(r.catalog_id,r.id,r.state)=(c.catalog_id,c.revision_id,'sealed')
   WHERE(c.catalog_id::text,c.revision_id::text,c.clock_code::text)=(lower(clock_ref->>'catalogId'),lower(clock_ref->>'revisionId'),clock_ref->>'code'))
  OR NOT security.reference_access((clock_ref->>'catalogId')::uuid,'ReadMarketData')
  OR NOT security.reference_version_visible((clock_ref->>'catalogId')::uuid,(clock_ref->>'revisionId')::uuid) THEN RAISE EXCEPTION 'settlement_series_clock';END IF;
 fact=jsonb_build_object('operation','document_series_v1','code',body->>'code','legalEntityId',(body->>'legalEntityId')::uuid,'prefix',body->>'prefix','width',series_width,
  'firstNumber',series_first,'clock',jsonb_build_array((clock_ref->>'catalogId')::uuid,(clock_ref->>'revisionId')::uuid,clock_ref->>'code'));
 fingerprint=sha256(convert_to(fact::text,'UTF8'));
 PERFORM pg_advisory_xact_lock(730849102);
 PERFORM desk.authority(catalog,'ManageDocumentSeries',true);
 PERFORM desk.require_authority(catalog,'ManageDocumentSeries',original_until);
 SELECT * INTO receipt FROM desk.requests WHERE(catalog_id,actor_id,operation_id)=(catalog,actor,operation);
 IF FOUND THEN
  IF receipt.command_hash<>fingerprint THEN RAISE EXCEPTION 'desk_request_conflict';END IF;
  RETURN receipt.outcome;
 END IF;
 -- The entity's evidence is its current revision under the lock, so no revision published meanwhile is passed over.
 SELECT * INTO entity FROM trading.legal_entities e WHERE(e.catalog_id,e.id)=(catalog,(body->>'legalEntityId')::uuid)
  AND desk.visible(catalog,e.publication_order,e.effective_at) ORDER BY e.revision DESC LIMIT 1;
 IF entity.id IS NULL THEN RAISE EXCEPTION 'settlement_series_entity';END IF;
 SELECT * INTO existing FROM settlement_data.document_series s WHERE(s.catalog_id,s.code)=(catalog,body->>'code');
 IF existing.id IS NOT NULL THEN
  IF existing.fact_hash<>fingerprint THEN RAISE EXCEPTION 'settlement_series_conflict';END IF;
  identifier=existing.id;
 ELSE
  identifier=gen_random_uuid();
  INSERT INTO settlement_data.document_series VALUES(catalog,identifier,body->>'code',entity.id,entity.revision,body->>'prefix',series_width,series_first,
   (clock_ref->>'catalogId')::uuid,(clock_ref->>'revisionId')::uuid,clock_ref->>'code',actor,desk.publication(catalog),fingerprint);
 END IF;
 result=jsonb_build_object('id',identifier,'code',body->>'code');
 INSERT INTO desk.requests VALUES(catalog,actor,operation,fingerprint,result);
 PERFORM desk.require_authority(catalog,'ManageDocumentSeries',original_until);
 RETURN result;
END$$;

-- Series, with the entities and clocks a new one may name. Working data only, like the bilateral directory.
CREATE FUNCTION desk.document_series_directory(catalog uuid) RETURNS jsonb
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 PERFORM desk.authority(catalog,'ReadTradeParties',false);
 RETURN jsonb_build_object('working',security.current_write_context(),
  'canEdit',security.trading_access(catalog,'ManageDocumentSeries') AND security.current_write_context(),
  'series',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',s.id,'code',s.code,'prefix',s.prefix,'width',s.width,'firstNumber',s.first_number,
    'firstNumberText',s.prefix||lpad(s.first_number::text,s.width,'0'),
    'clock',jsonb_build_object('catalogId',s.clock_catalog_id,'revisionId',s.clock_revision_id,'code',s.clock_code),
    'legalEntity',(SELECT jsonb_build_object('id',e.id,'code',e.code,'name',e.name,'revision',e.revision) FROM trading.legal_entities e
     WHERE(e.catalog_id,e.id)=(s.catalog_id,s.legal_entity_id) AND desk.visible(catalog,e.publication_order,e.effective_at) ORDER BY e.revision DESC LIMIT 1))
    ORDER BY s.code),'[]') FROM settlement_data.document_series s WHERE s.catalog_id=catalog AND desk.visible(catalog,s.publication_order,'-infinity')),
  'entities',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',x.id,'code',x.code,'name',x.name,'revision',x.revision) ORDER BY x.name),'[]') FROM(
   SELECT DISTINCT ON(e.id) e.* FROM trading.legal_entities e WHERE e.catalog_id=catalog AND desk.visible(catalog,e.publication_order,e.effective_at)
   ORDER BY e.id,e.revision DESC)x),
  'clocks',(SELECT coalesce(jsonb_agg(jsonb_build_object('catalogId',c.catalog_id,'revisionId',c.revision_id,'code',c.clock_code) ORDER BY c.clock_code,c.revision_id),'[]')
   FROM ref_data.clock_captures c JOIN ref_data.revisions r ON(r.catalog_id,r.id,r.state)=(c.catalog_id,c.revision_id,'sealed')
   WHERE security.reference_access(c.catalog_id,'ReadMarketData') AND security.reference_version_visible(c.catalog_id,c.revision_id)));
END$$;

-- One billing details revision of a legal entity or counterparty. Saving the current head again returns it; anything else is
-- a new revision against the expected head.
CREATE FUNCTION desk.save_billing_details(catalog uuid,operation uuid,body jsonb) RETURNS jsonb
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE actor uuid;original_until timestamptz;party_kind text;party uuid;party_revision integer;effective timestamptz;address text[];contact text;tax text;
 expected integer;fact jsonb;fingerprint bytea;request_hash bytea;receipt desk.requests;head_id uuid;head_revision integer;head_hash bytea;
 identifier uuid;next_revision integer;result jsonb;
BEGIN
 IF operation IS NULL OR operation='00000000-0000-0000-0000-000000000000' THEN RAISE EXCEPTION 'settlement_billing_details_input';END IF;
 actor=desk.authority(catalog,'ManageBillingDetails',true);original_until=security.authority_until('ManageBillingDetails');
 IF NOT trading.rec_keys(body,ARRAY['partyKind','partyId','effectiveAt','addressLines','countryCode','invoiceContact','taxRegistration','expectedRevision'])
  OR body->>'partyKind' NOT IN('legal_entity','counterparty') OR jsonb_typeof(body->'partyKind') IS DISTINCT FROM 'string'
  OR jsonb_typeof(body->'partyId') IS DISTINCT FROM 'string' OR body->>'partyId'!~'^[0-9a-fA-F-]{36}$'
  OR jsonb_typeof(body->'effectiveAt') IS DISTINCT FROM 'string'
  OR body->>'effectiveAt'!~'^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}(:[0-9]{2}([.][0-9]{1,6})?)?(Z|[+-][0-9]{2}:[0-9]{2})$'
  OR jsonb_typeof(body->'addressLines') IS DISTINCT FROM 'array' OR EXISTS(SELECT FROM jsonb_array_elements(body->'addressLines') x WHERE jsonb_typeof(x)<>'string')
  OR jsonb_typeof(body->'countryCode') IS DISTINCT FROM 'string' OR body->>'countryCode'!~'^[A-Z]{2}$'
  OR jsonb_typeof(body->'invoiceContact') IS DISTINCT FROM 'string' OR jsonb_typeof(body->'taxRegistration') NOT IN('string','null')
  OR jsonb_typeof(body->'expectedRevision') IS DISTINCT FROM 'number' OR body->>'expectedRevision'!~'^[0-9]{1,4}$'
  THEN RAISE EXCEPTION 'settlement_billing_details_input';END IF;
 party_kind=body->>'partyKind';party=(body->>'partyId')::uuid;effective=(body->>'effectiveAt')::timestamptz;expected=(body->>'expectedRevision')::integer;
 SELECT array_agg(btrim(x) ORDER BY n) INTO address FROM jsonb_array_elements_text(body->'addressLines') WITH ORDINALITY e(x,n);
 contact=btrim(body->>'invoiceContact');tax=btrim(body->>'taxRegistration');
 IF address IS NULL OR NOT desk.billing_address_valid(address) OR length(contact) NOT BETWEEN 1 AND 200 OR length(tax) NOT BETWEEN 1 AND 100
  OR NOT isfinite(effective) OR effective<'0001-01-01T00:00:00Z' OR effective>='9999-12-31T00:00:00Z' THEN RAISE EXCEPTION 'settlement_billing_details_input';END IF;
 fact=jsonb_build_object('operation','billing_details_v1','partyKind',party_kind,'partyId',party,'effectiveAt',settlement_data.instant_text(effective),
  'addressLines',to_jsonb(address),'countryCode',body->>'countryCode','invoiceContact',contact,'taxRegistration',tax);
 fingerprint=sha256(convert_to(fact::text,'UTF8'));request_hash=sha256(fingerprint||int4send(expected));
 PERFORM pg_advisory_xact_lock(730849102);
 PERFORM desk.authority(catalog,'ManageBillingDetails',true);
 PERFORM desk.require_authority(catalog,'ManageBillingDetails',original_until);
 SELECT * INTO receipt FROM desk.requests WHERE(catalog_id,actor_id,operation_id)=(catalog,actor,operation);
 IF FOUND THEN
  IF receipt.command_hash<>request_hash THEN RAISE EXCEPTION 'desk_request_conflict';END IF;
  RETURN receipt.outcome;
 END IF;
 -- The evidence is the party's current revision under the lock, so no revision published meanwhile is passed over.
 SELECT p.revision INTO party_revision FROM(
  SELECT e.id,e.revision,e.publication_order,e.effective_at FROM trading.legal_entities e WHERE party_kind='legal_entity' AND(e.catalog_id,e.id)=(catalog,party)
  UNION ALL SELECT e.id,e.revision,e.publication_order,e.effective_at FROM trading.counterparties e WHERE party_kind='counterparty' AND(e.catalog_id,e.id)=(catalog,party))p
 WHERE desk.visible(catalog,p.publication_order,p.effective_at) ORDER BY p.revision DESC LIMIT 1;
 IF party_revision IS NULL THEN RAISE EXCEPTION 'settlement_billing_details_party';END IF;
 SELECT d.id,d.revision,d.fact_hash INTO head_id,head_revision,head_hash FROM(
  SELECT * FROM desk.legal_entity_billing_details WHERE party_kind='legal_entity' UNION ALL SELECT * FROM desk.counterparty_billing_details WHERE party_kind='counterparty')d
 WHERE(d.catalog_id,d.party_id)=(catalog,party) ORDER BY d.revision DESC LIMIT 1;
 IF head_hash=fingerprint THEN identifier=head_id;next_revision=head_revision;
 ELSE
  IF expected<>coalesce(head_revision,0) THEN RAISE EXCEPTION 'desk_stale';END IF;
  identifier=gen_random_uuid();next_revision=expected+1;
  IF party_kind='legal_entity' THEN
   INSERT INTO desk.legal_entity_billing_details VALUES(catalog,identifier,party,party_revision,next_revision,effective,address,body->>'countryCode',contact,tax,
    actor,desk.publication(catalog),fingerprint);
  ELSE
   INSERT INTO desk.counterparty_billing_details VALUES(catalog,identifier,party,party_revision,next_revision,effective,address,body->>'countryCode',contact,tax,
    actor,desk.publication(catalog),fingerprint);
  END IF;
 END IF;
 result=jsonb_build_object('id',identifier,'partyKind',party_kind,'partyId',party,'revision',next_revision);
 INSERT INTO desk.requests VALUES(catalog,actor,operation,request_hash,result);
 PERFORM desk.require_authority(catalog,'ManageBillingDetails',original_until);
 RETURN result;
END$$;

CREATE FUNCTION desk.billing_details_directory(catalog uuid) RETURNS jsonb
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 PERFORM desk.authority(catalog,'ReadTradeParties',false);
 RETURN jsonb_build_object('working',security.current_write_context(),
  'canEdit',security.trading_access(catalog,'ManageBillingDetails') AND security.current_write_context(),
  'details',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',d.id,'partyKind',d.kind,'partyId',d.party_id,'revision',d.revision,
    'effectiveAt',settlement_data.instant_text(d.effective_at),'addressLines',to_jsonb(d.address_lines),'countryCode',d.country_code,
    'invoiceContact',d.invoice_contact,'taxRegistration',d.tax_registration) ORDER BY d.kind,d.party_id,d.revision DESC),'[]') FROM(
     SELECT 'legal_entity' kind,* FROM desk.legal_entity_billing_details UNION ALL SELECT 'counterparty',* FROM desk.counterparty_billing_details)d
    WHERE d.catalog_id=catalog AND desk.visible(catalog,d.publication_order,'-infinity')),
  'parties',(SELECT coalesce(jsonb_agg(jsonb_build_object('kind',x.kind,'id',x.id,'code',x.code,'name',x.name,'revision',x.revision) ORDER BY x.name),'[]') FROM(
   SELECT DISTINCT ON(e.id) 'legal_entity' kind,e.id,e.code,e.name,e.revision FROM trading.legal_entities e
    WHERE e.catalog_id=catalog AND desk.visible(catalog,e.publication_order,e.effective_at) ORDER BY e.id,e.revision DESC)x)
  ||(SELECT coalesce(jsonb_agg(jsonb_build_object('kind',x.kind,'id',x.id,'code',x.code,'name',x.name,'revision',x.revision) ORDER BY x.name),'[]') FROM(
   SELECT DISTINCT ON(e.id) 'counterparty' kind,e.id,e.code,e.name,e.revision FROM trading.counterparties e
    WHERE e.catalog_id=catalog AND desk.visible(catalog,e.publication_order,e.effective_at) ORDER BY e.id,e.revision DESC)x));
END$$;

-- The next document of one statement scope, currency and series, assembled by the database from the facts the operation's
-- context knows. Preview and issue both assemble through this function, so the reviewed digest is the issued one.
CREATE FUNCTION settlement_data.assemble_counterparty_document(catalog uuid,context uuid,as_of timestamptz,p jsonb) RETURNS jsonb
 LANGUAGE plpgsql SET search_path=pg_catalog AS $$
DECLARE scope_code text=p->>'agreementCode';scope_month date=(p->>'month')::date;
 entity_ref uuid=(p->>'legalEntityId')::uuid;party_ref uuid=(p->>'counterpartyId')::uuid;series_ref uuid=(p->>'seriesId')::uuid;
 ref_catalog uuid=(p#>>'{currency,catalogId}')::uuid;ref_revision uuid=(p#>>'{currency,revisionId}')::uuid;ref_code text=p#>>'{currency,code}';
 agreement desk.agreements;terms desk.settlement_terms;doc_kind text;prior settlement_data.counterparty_documents;series settlement_data.document_series;
 entity_revision integer;party_revision integer;entity_details uuid;party_details uuid;doc_date date;next_number bigint;
 heads jsonb;members jsonb;facts jsonb;lines jsonb;due jsonb;excluded jsonb;receive numeric;pay numeric;net numeric;doc_label text;late boolean;digest text;
BEGIN
 SELECT * INTO agreement FROM desk.agreements a WHERE(a.catalog_id,a.code)=(catalog,scope_code)
  AND security.ppa_visible_at(catalog,a.publication_order,a.effective_at,context,as_of) ORDER BY a.revision DESC LIMIT 1;
 IF agreement.id IS NULL OR(agreement.legal_entity_id,agreement.counterparty_id) IS DISTINCT FROM(entity_ref,party_ref) THEN RAISE EXCEPTION 'settlement_document_input';END IF;
 SELECT * INTO terms FROM desk.settlement_terms t WHERE(t.catalog_id,t.agreement_code)=(catalog,scope_code) AND t.effective_month<=scope_month
  AND security.ppa_visible_at(catalog,t.publication_order,as_of,context,as_of) ORDER BY t.effective_month DESC,t.revision DESC LIMIT 1;
 IF terms.id IS NULL OR NOT 'physical_gas'=ANY(terms.products) THEN RAISE EXCEPTION 'settlement_terms_required';END IF;
 doc_kind=CASE terms.procedure WHEN 'gross_each_payee_invoices_v1' THEN 'invoice' WHEN 'net_we_issue_v1' THEN 'net_statement' END;
 IF doc_kind IS NULL THEN RAISE EXCEPTION 'settlement_document_procedure';END IF;
 -- A view older than a document of the scope cannot document it, and a scope's documents keep one election.
 IF EXISTS(SELECT FROM settlement_data.counterparty_documents d WHERE(d.catalog_id,d.agreement_code,d.month)=(catalog,scope_code,scope_month) AND d.effective_at>as_of)
  THEN RAISE EXCEPTION 'settlement_statement_later_document';END IF;
 IF EXISTS(SELECT FROM settlement_data.counterparty_documents d JOIN desk.settlement_terms t ON(t.catalog_id,t.id)=(d.catalog_id,d.terms_id)
  WHERE(d.catalog_id,d.agreement_code,d.month)=(catalog,scope_code,scope_month) AND NOT settlement_data.same_election(t,terms))
  THEN RAISE EXCEPTION 'settlement_terms_changed_after_issue';END IF;
 SELECT * INTO prior FROM settlement_data.counterparty_documents d WHERE(d.catalog_id,d.agreement_code,d.month,d.reference_catalog_id,d.reference_revision_id,d.currency_code,d.kind)
  =(catalog,scope_code,scope_month,ref_catalog,ref_revision,ref_code,doc_kind) ORDER BY d.ordinal DESC LIMIT 1;

 -- The parties' gas trades of the month exactly as the statement read selects them: each latest visible revision, with the
 -- agreement it was admitted under and the instrument whose payments the document lists as not included.
 SELECT coalesce(jsonb_agg(jsonb_build_object('trade_id',r.trade_id,'instrument_id',r.instrument_id,'code',t->>'agreement_code')),'[]') INTO heads
 FROM jsonb_array_elements(security.read_settlement_gas_trades(catalog,context,as_of,scope_month,entity_ref,party_ref)->'trades') t
 JOIN trading.gas_trade_revisions r ON(r.catalog_id,r.trade_id,r.revision)=(catalog,(t->>'trade_id')::uuid,(t->>'revision')::integer);
 SELECT coalesce(jsonb_agg(h),'[]') INTO members FROM jsonb_array_elements(heads) h WHERE h->>'code'=scope_code;
 -- The original needs every trade's issued monthly bill.
 IF prior.id IS NULL AND EXISTS(SELECT FROM jsonb_to_recordset(members) h(trade_id uuid) WHERE NOT EXISTS(
   SELECT FROM trading.gas_bills b WHERE(b.catalog_id,b.trade_id,b.month)=(catalog,h.trade_id,scope_month)
    AND security.ppa_visible_at(catalog,b.publication_order,b.effective_at,context,as_of))) THEN RAISE EXCEPTION 'settlement_statement_incomplete';END IF;
 -- Every determination line of the parties' visible bills of the month, with the agreement its own trade revision was admitted under.
 SELECT coalesce(jsonb_agg(jsonb_build_object('bill_id',b.id,'trade_id',b.trade_id,'bill_ordinal',b.ordinal,'direction',m.direction,'due_at',d.due_at,
   'amount',l.amount,'reference_catalog_id',d.reference_catalog_id,'reference_revision_id',d.reference_revision_id,'currency_code',d.currency_code,
   'code',security.settlement_agreement_code(catalog,d.trade_id,d.trade_revision,context,as_of))),'[]') INTO facts
 FROM trading.gas_bills b JOIN trading.gas_bill_lines l ON(l.catalog_id,l.bill_id)=(b.catalog_id,b.id)
 JOIN trading.gas_cash_determinations d ON(d.catalog_id,d.id)=(l.catalog_id,l.determination_id)
 JOIN trading.gas_component_terms m ON(m.catalog_id,m.instrument_id,m.slot)=(d.catalog_id,d.instrument_id,d.cash_slot)
 WHERE b.catalog_id=catalog AND b.month=scope_month AND b.trade_id IN(SELECT h.trade_id FROM jsonb_to_recordset(heads) h(trade_id uuid))
  AND security.ppa_visible_at(catalog,b.publication_order,b.effective_at,context,as_of);
 -- Only an admitted revision places a trade or a determination under an agreement, and a trade's determinations stay under
 -- the agreement of its latest revision.
 IF EXISTS(SELECT FROM jsonb_to_recordset(heads) h(code text) WHERE h.code IS NULL) OR EXISTS(SELECT FROM jsonb_to_recordset(facts) f(code text) WHERE f.code IS NULL)
  THEN RAISE EXCEPTION 'agreement_unresolved';END IF;
 IF EXISTS(SELECT FROM jsonb_to_recordset(facts) f(trade_id uuid,code text) JOIN jsonb_to_recordset(heads) h(trade_id uuid,code text) USING(trade_id)
  WHERE scope_code IN(f.code,h.code) AND f.code<>h.code) THEN RAISE EXCEPTION 'bill_spans_agreements';END IF;
 IF EXISTS(SELECT FROM jsonb_to_recordset(facts) f(code text,reference_catalog_id uuid,reference_revision_id uuid,currency_code text)
  WHERE f.code=scope_code AND f.currency_code=ref_code AND(f.reference_catalog_id,f.reference_revision_id)<>(ref_catalog,ref_revision))
  THEN RAISE EXCEPTION 'currency_revision_mismatch';END IF;
 -- The lines no document covers yet: receive lines for our invoice, both directions for a net statement.
 SELECT coalesce(jsonb_agg(jsonb_build_object('trade_id',x.trade_id,'bill_id',x.bill_id,'bill_ordinal',x.bill_ordinal,'direction',x.direction,'due_at',x.due_at,
   'due_group',settlement_data.counterparty_due_group(terms,x.due_at),'amount',x.amount)),'[]') INTO lines FROM(
  SELECT f.trade_id,f.bill_id,f.bill_ordinal,f.direction,f.due_at,sum(f.amount) amount
  FROM jsonb_to_recordset(facts) f(bill_id uuid,trade_id uuid,bill_ordinal integer,direction integer,due_at timestamptz,amount numeric,
   reference_catalog_id uuid,reference_revision_id uuid,currency_code text,code text)
  WHERE f.code=scope_code AND(f.reference_catalog_id,f.reference_revision_id,f.currency_code)=(ref_catalog,ref_revision,ref_code)
   AND(doc_kind='net_statement' OR f.direction=1)
   AND NOT EXISTS(SELECT FROM settlement_data.counterparty_document_gas_bills g WHERE(g.catalog_id,g.bill_id,g.direction)=(catalog,f.bill_id,f.direction))
  GROUP BY f.trade_id,f.bill_id,f.bill_ordinal,f.direction,f.due_at)x;
 IF jsonb_array_length(lines)=0 THEN RAISE EXCEPTION 'settlement_document_empty';END IF;
 IF EXISTS(SELECT FROM jsonb_array_elements(lines) l WHERE l->>'due_group' IS NULL) THEN RAISE EXCEPTION 'settlement_clock_coverage';END IF;
 SELECT coalesce(jsonb_agg(jsonb_build_object('due_group',r.due_group,'receive',r.receive,'pay',r.pay,'net',CASE WHEN doc_kind='net_statement' THEN r.receive+r.pay END)),'[]'),
  coalesce(sum(r.receive),0),coalesce(sum(r.pay),0) INTO due,receive,pay FROM(
  SELECT l.due_group,coalesce(sum(l.amount) FILTER(WHERE l.direction=1),0) receive,coalesce(sum(l.amount) FILTER(WHERE l.direction=-1),0) pay
  FROM jsonb_to_recordset(lines) l(due_group text,direction integer,amount numeric) GROUP BY l.due_group)r;
 net=CASE WHEN doc_kind='net_statement' THEN receive+pay END;
 doc_label=CASE WHEN doc_kind='net_statement' THEN 'net_statement' WHEN receive>0 THEN 'invoice' WHEN receive<0 THEN 'credit_note' ELSE 'nil_statement' END;
 SELECT EXISTS(SELECT FROM jsonb_to_recordset(lines) l(due_at timestamptz) WHERE l.due_at<as_of) INTO late;
 SELECT coalesce(jsonb_agg(jsonb_build_object('trade_id',h.trade_id,'cash_slot',x.slot,'code',x.code,'reason',x.reason)),'[]') INTO excluded
 FROM jsonb_to_recordset(members) h(trade_id uuid,instrument_id uuid) CROSS JOIN LATERAL security.gas_bill_payments(catalog,h.instrument_id) x WHERE x.reason IS NOT NULL;

 -- The parties and billing details printed: the revisions in force at the document's effective time.
 SELECT e.revision INTO entity_revision FROM trading.legal_entities e WHERE(e.catalog_id,e.id)=(catalog,entity_ref)
  AND security.ppa_visible_at(catalog,e.publication_order,e.effective_at,context,as_of) ORDER BY e.revision DESC LIMIT 1;
 SELECT e.revision INTO party_revision FROM trading.counterparties e WHERE(e.catalog_id,e.id)=(catalog,party_ref)
  AND security.ppa_visible_at(catalog,e.publication_order,e.effective_at,context,as_of) ORDER BY e.revision DESC LIMIT 1;
 SELECT d.id INTO entity_details FROM desk.legal_entity_billing_details d WHERE(d.catalog_id,d.party_id)=(catalog,entity_ref)
  AND security.ppa_visible_at(catalog,d.publication_order,d.effective_at,context,as_of) ORDER BY d.effective_at DESC,d.revision DESC LIMIT 1;
 SELECT d.id INTO party_details FROM desk.counterparty_billing_details d WHERE(d.catalog_id,d.party_id)=(catalog,party_ref)
  AND security.ppa_visible_at(catalog,d.publication_order,d.effective_at,context,as_of) ORDER BY d.effective_at DESC,d.revision DESC LIMIT 1;
 IF entity_revision IS NULL OR party_revision IS NULL THEN RAISE EXCEPTION 'settlement_document_input';END IF;
 IF entity_details IS NULL OR party_details IS NULL THEN RAISE EXCEPTION 'settlement_billing_details_required';END IF;
 -- The series names its own legal entity, dates the document and allocates the next number of its gapless chronology.
 SELECT * INTO series FROM settlement_data.document_series s WHERE(s.catalog_id,s.id)=(catalog,series_ref)
  AND security.ppa_visible_at(catalog,s.publication_order,as_of,context,as_of);
 IF series.id IS NULL THEN RAISE EXCEPTION 'settlement_document_input';END IF;
 IF series.legal_entity_id<>entity_ref THEN RAISE EXCEPTION 'settlement_series_entity';END IF;
 doc_date=settlement_data.clock_local_date(series.clock_catalog_id,series.clock_revision_id,series.clock_code,as_of);
 IF doc_date IS NULL THEN RAISE EXCEPTION 'settlement_clock_coverage';END IF;
 IF EXISTS(SELECT FROM settlement_data.counterparty_documents d WHERE(d.catalog_id,d.series_id)=(catalog,series.id) AND d.document_date>doc_date)
  THEN RAISE EXCEPTION 'settlement_document_date_out_of_order';END IF;
 SELECT coalesce(max(d.number)+1,series.first_number) INTO next_number FROM settlement_data.counterparty_documents d WHERE(d.catalog_id,d.series_id)=(catalog,series.id);
 IF next_number>=10::numeric^series.width THEN RAISE EXCEPTION 'settlement_series_exhausted';END IF;
 digest=settlement_data.counterparty_document_digest(doc_kind,agreement.id,scope_month,ref_catalog,ref_revision,ref_code,terms.id,series.id,doc_date,
  entity_ref,entity_revision,entity_details,party_ref,party_revision,party_details,
  ARRAY(SELECT DISTINCT l.bill_id||'/'||l.direction FROM jsonb_to_recordset(lines) l(bill_id uuid,direction integer)),
  ARRAY(SELECT x.trade_id||'/'||x.cash_slot||'/'||x.reason||'/'||x.code FROM jsonb_to_recordset(excluded) x(trade_id uuid,cash_slot integer,reason text,code text)));
 RETURN jsonb_build_object('digest',digest,'number',next_number,'nextNumber',series.prefix||lpad(next_number::text,series.width,'0'),
  'model',jsonb_build_object('kind',doc_kind,'label',doc_label,'ordinal',coalesce(prior.ordinal,0)+1,'previousId',prior.id,
   'month',to_char(scope_month,'YYYY-MM-DD'),'documentDate',to_char(doc_date,'YYYY-MM-DD'),'issuedAfterDue',late,'layoutVersion','counterparty_document_layout_v1',
   'agreement',jsonb_build_object('id',agreement.id,'code',agreement.code,'name',agreement.name,'revision',agreement.revision),
   'currency',jsonb_build_object('catalogId',ref_catalog,'revisionId',ref_revision,'code',ref_code),
   'terms',settlement_data.document_terms_view(terms),'series',jsonb_build_object('id',series.id,'code',series.code),
   'legalEntity',settlement_data.document_party_view(catalog,'legal_entity',entity_ref,entity_revision,entity_details),
   'counterparty',settlement_data.document_party_view(catalog,'counterparty',party_ref,party_revision,party_details))
   ||settlement_data.document_body_view(lines,due,excluded,receive,pay,net),
  'record',jsonb_build_object('kind',doc_kind,'label',doc_label,'agreement_id',agreement.id,'terms_id',terms.id,'series_id',series.id,
   'prefix',series.prefix,'width',series.width,'prior_id',prior.id,'ordinal',coalesce(prior.ordinal,0)+1,'document_date',doc_date,
   'entity_revision',entity_revision,'party_revision',party_revision,'entity_details',entity_details,'party_details',party_details,
   'receive',receive,'pay',pay,'net',net,'late',late,'lines',lines,'due',due,'excluded',excluded));
END$$;

CREATE FUNCTION settlement_data.validate_document_preview(p jsonb) RETURNS void LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog AS $$
DECLARE c jsonb=p->'context';uuid_pattern constant text='^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$';key text;BEGIN
 IF NOT trading.rec_keys(p,ARRAY['context','month','legalEntityId','counterpartyId','agreementCode','currency','seriesId'])
  OR jsonb_typeof(c) IS DISTINCT FROM 'object' OR c->>'knowledgeMode' IS DISTINCT FROM 'current' OR c->>'contextId' IS NOT NULL
  OR jsonb_typeof(p->'month') IS DISTINCT FROM 'string' OR p->>'month'!~'^[0-9]{4}-[0-9]{2}-01$'
  OR jsonb_typeof(p->'agreementCode') IS DISTINCT FROM 'string' OR jsonb_typeof(p->'currency') IS DISTINCT FROM 'object'
  OR NOT trading.rec_keys(p->'currency',ARRAY['catalogId','revisionId','code']) OR jsonb_typeof(p#>'{currency,code}') IS DISTINCT FROM 'string'
  THEN RAISE EXCEPTION 'settlement_document_input';END IF;
 FOREACH key IN ARRAY ARRAY[p->>'legalEntityId',p->>'counterpartyId',p->>'seriesId',p#>>'{currency,catalogId}',p#>>'{currency,revisionId}'] LOOP
  IF key IS NULL OR key!~uuid_pattern THEN RAISE EXCEPTION 'settlement_document_input';END IF;
 END LOOP;
 IF to_char((p->>'month')::date,'YYYY-MM-DD') IS DISTINCT FROM p->>'month' THEN RAISE EXCEPTION 'settlement_document_input';END IF;
END$$;
CREATE FUNCTION settlement_data.validate_document_issue(body jsonb) RETURNS void LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog AS $$BEGIN
 IF NOT trading.rec_keys(body,ARRAY['preview','operationId','previewHash','contentDigest','expectedPreviousId','evidence'])
  OR jsonb_typeof(body->'operationId') IS DISTINCT FROM 'string' OR body->>'operationId'!~'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$'
  OR body->>'operationId'='00000000-0000-0000-0000-000000000000'
  OR jsonb_typeof(body->'previewHash') IS DISTINCT FROM 'string' OR body->>'previewHash'!~'^[0-9a-f]{64}$'
  OR jsonb_typeof(body->'contentDigest') IS DISTINCT FROM 'string' OR body->>'contentDigest'!~'^[0-9a-f]{64}$'
  OR jsonb_typeof(body->'expectedPreviousId') NOT IN('string','null')
  OR body->>'expectedPreviousId'!~'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$'
  OR jsonb_typeof(body->'evidence') IS DISTINCT FROM 'string' OR length(btrim(body->>'evidence')) NOT BETWEEN 1 AND 500
  THEN RAISE EXCEPTION 'settlement_document_input';END IF;
 PERFORM settlement_data.validate_document_preview(body->'preview');
END$$;

-- The next document's preview under the reader's working context. It records nothing.
CREATE FUNCTION security.preview_counterparty_document(catalog uuid,context uuid,as_of timestamptz,body jsonb) RETURNS jsonb
 LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE until_at timestamptz;draft jsonb;BEGIN
 PERFORM settlement_data.require_document_reader(catalog);
 until_at=least(settlement_data.futures_margin_preview_authority(catalog),security.authority_until('ReadSettlementStatements'),security.authority_until('ReadTradeParties'));
 PERFORM settlement_data.validate_document_preview(body);
 IF context IS NULL OR as_of IS NULL OR NOT isfinite(as_of) THEN RAISE EXCEPTION 'settlement_document_input';END IF;
 draft=settlement_data.assemble_counterparty_document(catalog,context,as_of,body);
 PERFORM lifecycle.require_read(catalog,until_at);
 PERFORM settlement_data.require_document_reader(catalog);
 RETURN draft-'record';
END$$;

-- A retried operation returns its first outcome. A fresh operation that reviewed the very document already following its
-- predecessor returns that document and allocates no number; a review of anything else under that ordinal conflicts.
CREATE FUNCTION security.replay_counterparty_document(catalog uuid,operation uuid,payload jsonb) RETURNS jsonb
 LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE until_at timestamptz;prior settlement_data.counterparty_document_commands;fact settlement_data.counterparty_documents;actor uuid;p jsonb=payload->'preview';old jsonb;BEGIN
 PERFORM settlement_data.validate_document_issue(payload);
 IF operation IS DISTINCT FROM(payload->>'operationId')::uuid THEN RAISE EXCEPTION 'settlement_document_input';END IF;
 -- Issuing is a reviewed operation. A scheduled run's context cannot issue a document.
 IF EXISTS(SELECT 1 FROM security.request_contexts q JOIN automation.pilot_run_contexts b ON b.context_id=q.id
  WHERE q.runtime_login=session_user AND q.backend_pid=pg_backend_pid() AND q.transaction_id=pg_current_xact_id_if_assigned())
  THEN RAISE EXCEPTION 'settlement_denied' USING ERRCODE='42501';END IF;
 until_at=settlement_data.document_authority(catalog);
 PERFORM settlement_data.require_document_issuer(catalog,until_at);
 -- The gas billing lock: issues serialize with each other, with gas bill issuance and with every desk publication.
 PERFORM pg_advisory_xact_lock(730849102);
 PERFORM settlement_data.require_document_issuer(catalog,until_at);
 SELECT q.actor_id INTO actor FROM security.request_contexts q WHERE q.backend_pid=pg_backend_pid() AND q.transaction_id=pg_current_xact_id_if_assigned()
  AND q.runtime_login=session_user;
 SELECT * INTO prior FROM settlement_data.counterparty_document_commands c WHERE(c.catalog_id,c.operation_id)=(catalog,operation);
 IF FOUND THEN
  IF prior.actor_id IS DISTINCT FROM actor OR prior.request IS DISTINCT FROM payload THEN RAISE EXCEPTION 'settlement_document_conflict';END IF;
  RETURN prior.outcome;
 END IF;
 SELECT * INTO prior FROM settlement_data.counterparty_document_commands c WHERE c.catalog_id=catalog AND c.actor_id=actor
  AND c.request-'operationId'=payload-'operationId' LIMIT 1;
 IF FOUND THEN
  old=prior.outcome||jsonb_build_object('operationId',operation);
 ELSE
  SELECT d.* INTO fact FROM settlement_data.counterparty_documents d WHERE(d.catalog_id,d.agreement_code,d.month,d.reference_catalog_id,d.reference_revision_id,d.currency_code)
   =(catalog,p->>'agreementCode',(p->>'month')::date,(p#>>'{currency,catalogId}')::uuid,(p#>>'{currency,revisionId}')::uuid,p#>>'{currency,code}')
   AND d.previous_id IS NOT DISTINCT FROM(payload->>'expectedPreviousId')::uuid;
  IF fact.id IS NULL THEN RETURN NULL;END IF;
  IF(fact.content_digest,fact.evidence,fact.series_id) IS DISTINCT FROM(payload->>'contentDigest',btrim(payload->>'evidence'),(p->>'seriesId')::uuid)
   THEN RAISE EXCEPTION 'settlement_document_conflict';END IF;
  old=jsonb_build_object('operationId',operation,'documentId',fact.id,'number',fact.display_number,'kind',fact.kind,'label',fact.label,
   'ordinal',fact.ordinal,'previousId',fact.previous_id);
  prior.document_id=fact.id;
 END IF;
 IF(SELECT count(*) FROM settlement_data.counterparty_document_commands c WHERE(c.catalog_id,c.document_id)=(catalog,prior.document_id))>=1000
  THEN RAISE EXCEPTION 'settlement_document_limit';END IF;
 INSERT INTO settlement_data.counterparty_document_commands VALUES(catalog,operation,actor,prior.document_id,payload,old);
 PERFORM settlement_data.require_document_issuer(catalog,until_at);
 RETURN old;
END$$;

-- The writer assembles the document itself under the operation's context and requires it to be the reviewed one.
CREATE FUNCTION security.issue_counterparty_document(catalog uuid,body jsonb,as_of timestamptz,context uuid) RETURNS jsonb
 LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE until_at timestamptz;p jsonb=body->'preview';operation uuid=(body->>'operationId')::uuid;old jsonb;draft jsonb;r jsonb;actor uuid;
 identity uuid=gen_random_uuid();result jsonb;BEGIN
 old=security.replay_counterparty_document(catalog,operation,body);IF old IS NOT NULL THEN RETURN old;END IF;
 IF as_of IS NULL OR NOT isfinite(as_of) OR context IS NULL THEN RAISE EXCEPTION 'settlement_document_input';END IF;
 until_at=settlement_data.document_authority(catalog);
 draft=settlement_data.assemble_counterparty_document(catalog,context,as_of,p);r=draft->'record';
 IF draft->>'digest' IS DISTINCT FROM body->>'contentDigest' THEN RAISE EXCEPTION 'settlement_document_stale_preview';END IF;
 IF(r->>'prior_id')::uuid IS DISTINCT FROM(body->>'expectedPreviousId')::uuid THEN RAISE EXCEPTION 'settlement_document_conflict';END IF;
 SELECT q.actor_id INTO actor FROM security.request_contexts q WHERE q.backend_pid=pg_backend_pid() AND q.transaction_id=pg_current_xact_id_if_assigned()
  AND q.runtime_login=session_user;
 INSERT INTO settlement_data.counterparty_documents VALUES(catalog,identity,p->>'agreementCode',(r->>'agreement_id')::uuid,(p->>'month')::date,
  (p#>>'{currency,catalogId}')::uuid,(p#>>'{currency,revisionId}')::uuid,p#>>'{currency,code}',r->>'kind',(r->>'ordinal')::integer,(r->>'prior_id')::uuid,
  (r->>'terms_id')::uuid,(r->>'series_id')::uuid,(p->>'legalEntityId')::uuid,(r->>'entity_revision')::integer,(p->>'counterpartyId')::uuid,
  (r->>'party_revision')::integer,(r->>'entity_details')::uuid,(r->>'party_details')::uuid,(draft->>'number')::bigint,draft->>'nextNumber',
  (r->>'document_date')::date,r->>'label',(r->>'receive')::numeric,(r->>'pay')::numeric,(r->>'net')::numeric,(r->>'late')::boolean,
  'counterparty_document_layout_v1',draft->>'digest',btrim(body->>'evidence'),actor,desk.publication(catalog),as_of);
 INSERT INTO settlement_data.counterparty_document_gas_bills SELECT DISTINCT catalog,identity,l.bill_id,l.direction
  FROM jsonb_to_recordset(r->'lines') l(bill_id uuid,direction integer);
 INSERT INTO settlement_data.counterparty_document_due_rows SELECT catalog,identity,x.due_group,x.receive,x.pay,x.net
  FROM jsonb_to_recordset(r->'due') x(due_group text,receive numeric,pay numeric,net numeric);
 INSERT INTO settlement_data.counterparty_document_gas_lines SELECT catalog,identity,l.bill_id,l.direction,l.due_at,l.due_group,l.amount
  FROM jsonb_to_recordset(r->'lines') l(bill_id uuid,direction integer,due_at timestamptz,due_group text,amount numeric);
 INSERT INTO settlement_data.counterparty_document_exclusions SELECT catalog,identity,x.trade_id,x.cash_slot,x.code,x.reason
  FROM jsonb_to_recordset(r->'excluded') x(trade_id uuid,cash_slot integer,code text,reason text);
 result=jsonb_build_object('operationId',operation,'documentId',identity,'number',draft->>'nextNumber','kind',r->>'kind','label',r->>'label',
  'ordinal',(r->>'ordinal')::integer,'previousId',(r->>'prior_id')::uuid);
 INSERT INTO settlement_data.counterparty_document_commands VALUES(catalog,operation,actor,identity,body,result);
 PERFORM settlement_data.require_document_issuer(catalog,until_at);
 RETURN result;
END$$;

-- Whatever inserted it, a committed document covers whole bill directions, carries exactly their amounts per native due
-- instant and due group, totals them without rounding, follows its predecessor and states the digest of what it prints.
CREATE FUNCTION settlement_data.require_conserved_counterparty_document() RETURNS trigger
 LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE terms desk.settlement_terms;series settlement_data.document_series;receive numeric;pay numeric;BEGIN
 SELECT * INTO STRICT terms FROM desk.settlement_terms t WHERE(t.catalog_id,t.id)=(NEW.catalog_id,NEW.terms_id);
 SELECT * INTO STRICT series FROM settlement_data.document_series s WHERE(s.catalog_id,s.id)=(NEW.catalog_id,NEW.series_id);
 SELECT coalesce(sum(r.receive),0),coalesce(sum(r.pay),0) INTO receive,pay FROM settlement_data.counterparty_document_due_rows r
  WHERE(r.catalog_id,r.document_id)=(NEW.catalog_id,NEW.id);
 IF NOT EXISTS(SELECT FROM settlement_data.counterparty_document_gas_bills g WHERE(g.catalog_id,g.document_id)=(NEW.catalog_id,NEW.id))
  OR NEW.kind='invoice' AND EXISTS(SELECT FROM settlement_data.counterparty_document_gas_bills g WHERE(g.catalog_id,g.document_id)=(NEW.catalog_id,NEW.id) AND g.direction<>1)
  -- each covered bill direction: its determination lines summed per due instant, nothing more or less
  OR EXISTS(SELECT FROM(
    SELECT g.bill_id,g.direction,d.due_at,sum(l.amount) amount FROM settlement_data.counterparty_document_gas_bills g
    JOIN trading.gas_bills b ON(b.catalog_id,b.id)=(g.catalog_id,g.bill_id)
    JOIN trading.gas_bill_lines l ON(l.catalog_id,l.bill_id)=(b.catalog_id,b.id)
    JOIN trading.gas_cash_determinations d ON(d.catalog_id,d.id)=(l.catalog_id,l.determination_id)
    JOIN trading.gas_component_terms m ON(m.catalog_id,m.instrument_id,m.slot)=(d.catalog_id,d.instrument_id,d.cash_slot) AND m.direction=g.direction
    WHERE(g.catalog_id,g.document_id)=(NEW.catalog_id,NEW.id) AND b.month=NEW.month
     AND(d.reference_catalog_id,d.reference_revision_id,d.currency_code)=(NEW.reference_catalog_id,NEW.reference_revision_id,NEW.currency_code)
    GROUP BY g.bill_id,g.direction,d.due_at)want
   FULL JOIN(SELECT l.bill_id,l.direction,l.due_at,l.amount FROM settlement_data.counterparty_document_gas_lines l
    WHERE(l.catalog_id,l.document_id)=(NEW.catalog_id,NEW.id))have USING(bill_id,direction,due_at)
   WHERE want.amount IS DISTINCT FROM have.amount)
  OR EXISTS(SELECT FROM settlement_data.counterparty_document_gas_bills g WHERE(g.catalog_id,g.document_id)=(NEW.catalog_id,NEW.id)
   AND NOT EXISTS(SELECT FROM settlement_data.counterparty_document_gas_lines l WHERE(l.catalog_id,l.document_id,l.bill_id,l.direction)=(g.catalog_id,g.document_id,g.bill_id,g.direction)))
  OR EXISTS(SELECT FROM settlement_data.counterparty_document_gas_lines l WHERE(l.catalog_id,l.document_id)=(NEW.catalog_id,NEW.id)
   AND l.due_group IS DISTINCT FROM settlement_data.counterparty_due_group(terms,l.due_at))
  -- due rows total their lines by direction; a net appears only on a net statement
  OR EXISTS(SELECT FROM(SELECT l.due_group,coalesce(sum(l.amount) FILTER(WHERE l.direction=1),0) receive,coalesce(sum(l.amount) FILTER(WHERE l.direction=-1),0) pay
    FROM settlement_data.counterparty_document_gas_lines l WHERE(l.catalog_id,l.document_id)=(NEW.catalog_id,NEW.id) GROUP BY l.due_group)want
   FULL JOIN(SELECT r.due_group,r.receive,r.pay,r.net FROM settlement_data.counterparty_document_due_rows r WHERE(r.catalog_id,r.document_id)=(NEW.catalog_id,NEW.id))have
    USING(due_group)
   WHERE(want.receive,want.pay) IS DISTINCT FROM(have.receive,have.pay) OR have.net IS DISTINCT FROM CASE WHEN NEW.kind='net_statement' THEN want.receive+want.pay END)
  OR(NEW.receive_total,NEW.pay_total,NEW.net_total) IS DISTINCT FROM(receive,pay,CASE WHEN NEW.kind='net_statement' THEN receive+pay END)
  OR NEW.label IS DISTINCT FROM(CASE WHEN NEW.kind='net_statement' THEN 'net_statement' WHEN receive>0 THEN 'invoice' WHEN receive<0 THEN 'credit_note' ELSE 'nil_statement' END)
  OR NEW.issued_after_due IS DISTINCT FROM EXISTS(SELECT FROM settlement_data.counterparty_document_gas_lines l
   WHERE(l.catalog_id,l.document_id)=(NEW.catalog_id,NEW.id) AND l.due_at<NEW.effective_at)
  OR NEW.kind IS DISTINCT FROM(CASE terms.procedure WHEN 'gross_each_payee_invoices_v1' THEN 'invoice' WHEN 'net_we_issue_v1' THEN 'net_statement' END)
  OR NEW.display_number IS DISTINCT FROM series.prefix||lpad(NEW.number::text,series.width,'0') OR NEW.number>=10::numeric^series.width
  OR NEW.document_date IS DISTINCT FROM settlement_data.clock_local_date(series.clock_catalog_id,series.clock_revision_id,series.clock_code,NEW.effective_at)
  OR NEW.previous_id IS NOT NULL AND NOT EXISTS(SELECT FROM settlement_data.counterparty_documents d WHERE(d.catalog_id,d.id)=(NEW.catalog_id,NEW.previous_id)
   AND d.ordinal=NEW.ordinal-1 AND d.effective_at<=NEW.effective_at)
  OR NEW.content_digest IS DISTINCT FROM settlement_data.counterparty_document_digest(NEW.kind,NEW.agreement_id,NEW.month,NEW.reference_catalog_id,
   NEW.reference_revision_id,NEW.currency_code,NEW.terms_id,NEW.series_id,NEW.document_date,NEW.legal_entity_id,NEW.legal_entity_revision,
   NEW.legal_entity_details_id,NEW.counterparty_id,NEW.counterparty_revision,NEW.counterparty_details_id,
   ARRAY(SELECT g.bill_id||'/'||g.direction FROM settlement_data.counterparty_document_gas_bills g WHERE(g.catalog_id,g.document_id)=(NEW.catalog_id,NEW.id)),
   ARRAY(SELECT x.trade_id||'/'||x.cash_slot||'/'||x.reason||'/'||x.code FROM settlement_data.counterparty_document_exclusions x
    WHERE(x.catalog_id,x.document_id)=(NEW.catalog_id,NEW.id)))
  THEN RAISE EXCEPTION 'settlement_document_integrity';END IF;
 RETURN NEW;
END$$;
CREATE CONSTRAINT TRIGGER conserved_counterparty_document AFTER INSERT ON settlement_data.counterparty_documents
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION settlement_data.require_conserved_counterparty_document();

-- The documents of one delivery month visible at the selected business time and knowledge cutoff, and the agreements whose
-- known documents take effect after that business time.
CREATE FUNCTION security.read_counterparty_documents(catalog uuid,context uuid,as_of timestamptz,delivery_month date,entity uuid,party uuid) RETURNS jsonb
 LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE until_at timestamptz;documents jsonb;later jsonb;BEGIN
 PERFORM settlement_data.require_document_reader(catalog);
 IF delivery_month IS NULL OR NOT isfinite(delivery_month) OR extract(day FROM delivery_month)<>1 OR context IS NULL OR as_of IS NULL
  THEN RAISE EXCEPTION 'settlement_statement_input';END IF;
 until_at=least(settlement_data.futures_margin_preview_authority(catalog),security.authority_until('ReadSettlementStatements'),security.authority_until('ReadTradeParties'));
 -- The bound counts what the view sees, so a later document never changes an earlier view's outcome.
 IF(SELECT count(*) FROM settlement_data.counterparty_documents d WHERE(d.catalog_id,d.month)=(catalog,delivery_month)
  AND(entity IS NULL OR d.legal_entity_id=entity) AND(party IS NULL OR d.counterparty_id=party)
  AND security.ppa_visible_at(catalog,d.publication_order,d.effective_at,context,as_of))>500 THEN RAISE EXCEPTION 'settlement_document_limit';END IF;
 SELECT coalesce(jsonb_agg(settlement_data.counterparty_document_view(d) ORDER BY d.agreement_code,d.currency_code,d.kind,d.ordinal),'[]') INTO documents
 FROM settlement_data.counterparty_documents d WHERE(d.catalog_id,d.month)=(catalog,delivery_month)
  AND(entity IS NULL OR d.legal_entity_id=entity) AND(party IS NULL OR d.counterparty_id=party)
  AND security.ppa_visible_at(catalog,d.publication_order,d.effective_at,context,as_of);
 SELECT coalesce(jsonb_agg(DISTINCT d.agreement_code),'[]') INTO later FROM settlement_data.counterparty_documents d WHERE(d.catalog_id,d.month)=(catalog,delivery_month)
  AND(entity IS NULL OR d.legal_entity_id=entity) AND(party IS NULL OR d.counterparty_id=party)
  AND d.effective_at>as_of AND security.ppa_visible_at(catalog,d.publication_order,as_of,context,as_of);
 PERFORM lifecycle.require_read(catalog,until_at);
 PERFORM settlement_data.require_document_reader(catalog);
 RETURN jsonb_build_object('documents',documents,'later',later);
END$$;

DO $$DECLARE f regprocedure;BEGIN
 FOREACH f IN ARRAY ARRAY['desk.billing_address_valid(text[])','settlement_data.instant_text(timestamptz)',
  'settlement_data.clock_local_date(uuid,uuid,text,timestamptz)','settlement_data.counterparty_due_group(desk.settlement_terms,timestamptz)',
  'settlement_data.same_election(desk.settlement_terms,desk.settlement_terms)',
  'settlement_data.counterparty_document_digest(text,uuid,date,uuid,uuid,text,uuid,uuid,date,uuid,integer,uuid,uuid,integer,uuid,text[],text[])',
  'settlement_data.document_terms_view(desk.settlement_terms)','settlement_data.document_party_view(uuid,text,uuid,integer,uuid)',
  'settlement_data.document_body_view(jsonb,jsonb,jsonb,numeric,numeric,numeric)','settlement_data.counterparty_document_view(settlement_data.counterparty_documents)',
  'settlement_data.require_document_reader(uuid)','settlement_data.require_document_issuer(uuid,timestamptz)','settlement_data.document_authority(uuid)',
  'desk.save_document_series(uuid,uuid,jsonb)','desk.document_series_directory(uuid)','desk.save_billing_details(uuid,uuid,jsonb)',
  'desk.billing_details_directory(uuid)','settlement_data.assemble_counterparty_document(uuid,uuid,timestamptz,jsonb)',
  'settlement_data.validate_document_preview(jsonb)','settlement_data.validate_document_issue(jsonb)',
  'security.preview_counterparty_document(uuid,uuid,timestamptz,jsonb)','security.replay_counterparty_document(uuid,uuid,jsonb)',
  'security.issue_counterparty_document(uuid,jsonb,timestamptz,uuid)','settlement_data.require_conserved_counterparty_document()',
  'security.read_counterparty_documents(uuid,uuid,timestamptz,date,uuid,uuid)']::regprocedure[] LOOP
  EXECUTE format('ALTER FUNCTION %s OWNER TO openetrm_security_owner',f);EXECUTE format('REVOKE ALL ON FUNCTION %s FROM PUBLIC',f);
 END LOOP;
END$$;
GRANT EXECUTE ON FUNCTION desk.save_document_series(uuid,uuid,jsonb),desk.document_series_directory(uuid),desk.save_billing_details(uuid,uuid,jsonb),
 desk.billing_details_directory(uuid),security.preview_counterparty_document(uuid,uuid,timestamptz,jsonb),
 security.replay_counterparty_document(uuid,uuid,jsonb),security.issue_counterparty_document(uuid,jsonb,timestamptz,uuid),
 security.read_counterparty_documents(uuid,uuid,timestamptz,date,uuid,uuid) TO openetrm_runtime;
-- A document's checks run as the security owner; the table constraint uses this immutable helper.
GRANT EXECUTE ON FUNCTION desk.billing_address_valid(text[]) TO openetrm_security_owner;
COMMIT;
