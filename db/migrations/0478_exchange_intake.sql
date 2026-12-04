-- Persisted exchange settlement and clearing-statement intake, explicit contract
-- mappings, and reviewed promotion into native market_data.observations (D527).
-- Raw intake never activates products, books trades, or publishes closes by itself.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);

CREATE TABLE market_data.exchange_contract_mappings(
 catalog_id uuid NOT NULL,
 id uuid NOT NULL,
 provider_code text NOT NULL CHECK(provider_code ~ '^[A-Za-z0-9._:-]{1,64}$'),
 exchange_code text NOT NULL CHECK(exchange_code ~ '^[A-Za-z0-9._:-]{1,64}$'),
 product_code text NOT NULL CHECK(product_code ~ '^[A-Za-z0-9._:-]{1,64}$'),
 contract_code text NOT NULL CHECK(contract_code ~ '^[A-Za-z0-9._:-]{1,64}$'),
 maturity_period text NOT NULL CHECK(maturity_period ~ '^[0-9]{4}-[0-9]{2}(-[0-9]{2})?$'),
 instrument_kind text NOT NULL CHECK(instrument_kind IN('Future','FuturesOption','ClearedSwap')),
 option_right text CHECK(option_right IS NULL OR option_right IN('Call','Put')),
 strike_price ref_data.exact_number,
 revision integer NOT NULL CHECK(revision BETWEEN 1 AND 1000),
 definition_revision_id uuid NOT NULL,
 series_id uuid NOT NULL,
 reference_catalog_id uuid NOT NULL,
 reference_revision_id uuid NOT NULL,
 source_code ref_data.code NOT NULL,
 actor_id uuid NOT NULL REFERENCES security.principals(id),
 publication_order integer NOT NULL,
 fact_hash bytea NOT NULL,
 PRIMARY KEY(catalog_id,id),
 CHECK((instrument_kind='FuturesOption')=(option_right IS NOT NULL AND strike_price IS NOT NULL)),
 FOREIGN KEY(catalog_id,definition_revision_id,series_id) REFERENCES market_data.series(catalog_id,revision_id,id),
 FOREIGN KEY(catalog_id,definition_revision_id,reference_catalog_id,reference_revision_id) REFERENCES market_data.revisions(catalog_id,id,reference_catalog_id,reference_revision_id),
 FOREIGN KEY(reference_catalog_id,reference_revision_id,source_code) REFERENCES ref_data.sources(catalog_id,revision_id,code),
 FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order)
);
CREATE UNIQUE INDEX exchange_contract_mappings_key ON market_data.exchange_contract_mappings(
 catalog_id,provider_code,exchange_code,product_code,contract_code,maturity_period,instrument_kind,
 coalesce(option_right,''),coalesce(trim_scale(strike_price)::text,''),revision);

CREATE TABLE market_data.exchange_intake_batches(
 catalog_id uuid NOT NULL,
 id uuid NOT NULL,
 connector_id text NOT NULL CHECK(connector_id ~ '^[A-Za-z0-9._:-]{1,64}$'),
 provider_code text NOT NULL CHECK(provider_code ~ '^[A-Za-z0-9._:-]{1,64}$'),
 provenance_kind text NOT NULL CHECK(provenance_kind IN('OfficialExchangeApi','OperatorRetainedFile','SyntheticProxy')),
 intake_kind text NOT NULL CHECK(intake_kind IN('settlements','clearing_statements')),
 request_id uuid NOT NULL CHECK(request_id<>'00000000-0000-0000-0000-000000000000'),
 started_at ref_data.instant NOT NULL,
 completed_at ref_data.instant NOT NULL,
 input_sha256 text NOT NULL CHECK(input_sha256 ~ '^[0-9a-f]{64}$'),
 output_sha256 text NOT NULL CHECK(output_sha256 ~ '^[0-9a-f]{64}$'),
 evidence_documents jsonb NOT NULL CHECK(jsonb_typeof(evidence_documents)='array' AND pg_column_size(evidence_documents)<=262144),
 trading_enabled boolean NOT NULL CHECK(trading_enabled=false),
 record_count integer NOT NULL CHECK(record_count>=1),
 actor_id uuid NOT NULL REFERENCES security.principals(id),
 publication_order integer NOT NULL,
 PRIMARY KEY(catalog_id,id),
 UNIQUE(catalog_id,request_id),
 CHECK(started_at<=completed_at),
 FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order)
);
CREATE INDEX exchange_intake_batches_order ON market_data.exchange_intake_batches(catalog_id,publication_order DESC,id);

CREATE TABLE market_data.exchange_settlement_revisions(
 catalog_id uuid NOT NULL,
 id uuid NOT NULL,
 batch_id uuid NOT NULL,
 provider_code text NOT NULL CHECK(provider_code ~ '^[A-Za-z0-9._:-]{1,64}$'),
 exchange_code text NOT NULL CHECK(exchange_code ~ '^[A-Za-z0-9._:-]{1,64}$'),
 product_code text NOT NULL CHECK(product_code ~ '^[A-Za-z0-9._:-]{1,64}$'),
 contract_code text NOT NULL CHECK(contract_code ~ '^[A-Za-z0-9._:-]{1,64}$'),
 maturity_period text NOT NULL CHECK(maturity_period ~ '^[0-9]{4}-[0-9]{2}(-[0-9]{2})?$'),
 instrument_kind text NOT NULL CHECK(instrument_kind IN('Future','FuturesOption','ClearedSwap')),
 option_right text CHECK(option_right IS NULL OR option_right IN('Call','Put')),
 strike_price ref_data.exact_number,
 business_date date NOT NULL CHECK(isfinite(business_date) AND business_date>=DATE '1970-01-01' AND business_date<=DATE '2100-12-31'),
 observed_at ref_data.instant,
 role text NOT NULL CHECK(role IN('daily_settlement','final_contract_settlement','index_fixing')),
 publication_state text NOT NULL CHECK(publication_state IN('preliminary','final')),
 revision_number integer NOT NULL CHECK(revision_number BETWEEN 1 AND 10000),
 price ref_data.exact_number NOT NULL,
 currency_code text NOT NULL CHECK(currency_code ~ '^[A-Z]{3}$'),
 quote_unit_code text NOT NULL CHECK(quote_unit_code ~ '^[A-Za-z0-9._:-]{1,64}$'),
 volume ref_data.exact_number CHECK(volume IS NULL OR volume>=0),
 open_interest ref_data.exact_number CHECK(open_interest IS NULL OR open_interest>=0),
 document_sha256 text NOT NULL CHECK(document_sha256 ~ '^[0-9a-f]{64}$'),
 fact_hash bytea NOT NULL,
 publication_order integer NOT NULL,
 PRIMARY KEY(catalog_id,id),
 CHECK((instrument_kind='FuturesOption')=(option_right IS NOT NULL AND strike_price IS NOT NULL)),
 FOREIGN KEY(catalog_id,batch_id) REFERENCES market_data.exchange_intake_batches(catalog_id,id),
 FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order)
);
CREATE UNIQUE INDEX exchange_settlement_revisions_key ON market_data.exchange_settlement_revisions(
 catalog_id,provider_code,exchange_code,product_code,contract_code,maturity_period,instrument_kind,
 coalesce(option_right,''),coalesce(trim_scale(strike_price)::text,''),business_date,role,revision_number);
CREATE INDEX exchange_settlement_revisions_order ON market_data.exchange_settlement_revisions(catalog_id,business_date DESC,publication_order DESC,id);

CREATE TABLE market_data.exchange_settlement_promotions(
 catalog_id uuid NOT NULL,
 id uuid NOT NULL,
 staged_settlement_id uuid NOT NULL,
 mapping_id uuid NOT NULL,
 observation_id uuid NOT NULL,
 definition_revision_id uuid NOT NULL,
 observed_at ref_data.instant NOT NULL,
 corrects_observation_id uuid,
 actor_id uuid NOT NULL REFERENCES security.principals(id),
 publication_order integer NOT NULL,
 PRIMARY KEY(catalog_id,id),
 UNIQUE(catalog_id,staged_settlement_id),
 UNIQUE(catalog_id,observation_id),
 FOREIGN KEY(catalog_id,staged_settlement_id) REFERENCES market_data.exchange_settlement_revisions(catalog_id,id),
 FOREIGN KEY(catalog_id,mapping_id) REFERENCES market_data.exchange_contract_mappings(catalog_id,id),
 FOREIGN KEY(catalog_id,observation_id,definition_revision_id) REFERENCES market_data.observations(catalog_id,id,definition_revision_id),
 FOREIGN KEY(catalog_id,corrects_observation_id) REFERENCES market_data.observations(catalog_id,id),
 FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order)
);

CREATE TABLE market_data.exchange_clearing_statements(
 catalog_id uuid NOT NULL,
 id uuid NOT NULL,
 batch_id uuid NOT NULL,
 statement_id text NOT NULL CHECK(statement_id ~ '^[A-Za-z0-9._:-]{1,64}$'),
 revision_number integer NOT NULL CHECK(revision_number BETWEEN 1 AND 10000),
 predecessor_statement_id text CHECK(predecessor_statement_id IS NULL OR predecessor_statement_id ~ '^[A-Za-z0-9._:-]{1,64}$'),
 clearing_house_code text NOT NULL CHECK(clearing_house_code ~ '^[A-Za-z0-9._:-]{1,64}$'),
 clearing_firm_code text NOT NULL CHECK(clearing_firm_code ~ '^[A-Za-z0-9._:-]{1,64}$'),
 account_code text NOT NULL CHECK(account_code ~ '^[A-Za-z0-9._:-]{1,64}$'),
 account_class text NOT NULL CHECK(account_class IN('CustomerSegregated','HouseProprietary','Omnibus','ClearedSwapsCustomer')),
 business_date date NOT NULL CHECK(isfinite(business_date) AND business_date>=DATE '1970-01-01' AND business_date<=DATE '2100-12-31'),
 as_of_utc ref_data.instant NOT NULL,
 source_version text NOT NULL CHECK(source_version ~ '^[A-Za-z0-9._:-]{1,64}$'),
 document_sha256 text NOT NULL CHECK(document_sha256 ~ '^[0-9a-f]{64}$'),
 positions jsonb NOT NULL CHECK(jsonb_typeof(positions)='array' AND pg_column_size(positions)<=524288),
 requirements jsonb NOT NULL CHECK(jsonb_typeof(requirements)='array' AND pg_column_size(requirements)<=131072),
 fact_hash bytea NOT NULL,
 publication_order integer NOT NULL,
 PRIMARY KEY(catalog_id,id),
 CHECK((revision_number=1)=(predecessor_statement_id IS NULL)),
 UNIQUE(catalog_id,clearing_house_code,clearing_firm_code,account_code,statement_id,revision_number),
 FOREIGN KEY(catalog_id,batch_id) REFERENCES market_data.exchange_intake_batches(catalog_id,id),
 FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order)
);
CREATE INDEX exchange_clearing_statements_order ON market_data.exchange_clearing_statements(catalog_id,business_date DESC,publication_order DESC,id);

CREATE TABLE market_data.exchange_intake_requests(
 catalog_id uuid NOT NULL,
 actor_id uuid NOT NULL REFERENCES security.principals(id),
 request_id uuid NOT NULL CHECK(request_id<>'00000000-0000-0000-0000-000000000000'),
 kind text NOT NULL CHECK(kind IN('mapping','settlements','promote','clearing_statements')),
 command_hash bytea NOT NULL,
 outcome jsonb NOT NULL CHECK(pg_column_size(outcome)<=262144),
 PRIMARY KEY(catalog_id,actor_id,request_id)
);

DO $$DECLARE t text;BEGIN
 FOREACH t IN ARRAY ARRAY['exchange_contract_mappings','exchange_intake_batches','exchange_settlement_revisions','exchange_settlement_promotions','exchange_clearing_statements','exchange_intake_requests'] LOOP
  EXECUTE format('ALTER TABLE market_data.%I OWNER TO openetrm_security_owner',t);
  EXECUTE format('ALTER TABLE market_data.%I ENABLE ROW LEVEL SECURITY',t);
  EXECUTE format('ALTER TABLE market_data.%I FORCE ROW LEVEL SECURITY',t);
  EXECUTE format('CREATE POLICY private_storage ON market_data.%I FOR SELECT TO openetrm_runtime USING(false)',t);
  EXECUTE format('REVOKE ALL ON market_data.%I FROM PUBLIC',t);
  EXECUTE format('GRANT SELECT ON market_data.%I TO openetrm_runtime',t);
  EXECUTE format('CREATE TRIGGER immutable_record BEFORE UPDATE OR DELETE ON market_data.%I FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt()',t);
 END LOOP;
END$$;

CREATE FUNCTION market_data.exchange_intake_visible(catalog uuid,ordinal integer) RETURNS boolean
LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT security.market_access(catalog,'ReadMarketData') AND(
  NOT EXISTS(
   SELECT 1 FROM security.request_contexts c
   WHERE c.backend_pid=pg_backend_pid() AND c.transaction_id=pg_current_xact_id_if_assigned()
    AND c.runtime_login=session_user AND c.market_context_id IS NOT NULL)
  OR EXISTS(
   SELECT 1 FROM security.request_contexts c
   JOIN security.operation_trading x ON(x.catalog_id,x.context_id)=(c.market_catalog_id,c.market_context_id)
   JOIN security.operation_knowledge t ON(t.catalog_id,t.id)=(x.catalog_id,x.context_id)
   JOIN trading.knowledge_receipts k ON(k.catalog_id,k.publication_order)=(x.catalog_id,ordinal)
   WHERE c.backend_pid=pg_backend_pid() AND c.transaction_id=pg_current_xact_id_if_assigned()
    AND c.runtime_login=session_user AND x.catalog_id=catalog
    AND ordinal<=x.known_through AND k.known_from<=t.known_at));
$$;

CREATE FUNCTION market_data.read_exchange_intake(catalog uuid) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE working boolean;can_edit boolean;is_pinned boolean;pinned_through integer;pinned_known_at timestamptz;
 total_batches int;total_settlements int;total_promoted int;total_mappings int;total_statements int;
 result jsonb;
BEGIN
 IF security.market_access(catalog,'ReadMarketData') IS NOT TRUE THEN
  RAISE EXCEPTION 'exchange_denied' USING ERRCODE='42501';
 END IF;
 working=security.current_write_context();
 can_edit=working AND security.market_access(catalog,'ImportObservations') IS TRUE;
 SELECT EXISTS(
   SELECT 1 FROM security.request_contexts c
   WHERE c.backend_pid=pg_backend_pid() AND c.transaction_id=pg_current_xact_id_if_assigned()
    AND c.runtime_login=session_user AND c.market_context_id IS NOT NULL) INTO is_pinned;
 IF is_pinned THEN
  SELECT x.known_through,t.known_at INTO pinned_through,pinned_known_at
  FROM security.request_contexts c
  JOIN security.operation_trading x ON(x.catalog_id,x.context_id)=(c.market_catalog_id,c.market_context_id)
  JOIN security.operation_knowledge t ON(t.catalog_id,t.id)=(x.catalog_id,x.context_id)
  WHERE c.backend_pid=pg_backend_pid() AND c.transaction_id=pg_current_xact_id_if_assigned()
   AND c.runtime_login=session_user AND x.catalog_id=catalog;
  IF pinned_through IS NULL THEN pinned_through=-1; END IF;
 END IF;

 SELECT count(*) INTO total_batches FROM market_data.exchange_intake_batches b
  WHERE b.catalog_id=catalog AND (NOT is_pinned OR (b.publication_order<=pinned_through AND EXISTS(
   SELECT 1 FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(catalog,b.publication_order) AND k.known_from<=pinned_known_at)));
 SELECT count(*) INTO total_mappings FROM market_data.exchange_contract_mappings m
  WHERE m.catalog_id=catalog AND (NOT is_pinned OR (m.publication_order<=pinned_through AND EXISTS(
   SELECT 1 FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(catalog,m.publication_order) AND k.known_from<=pinned_known_at)));
 SELECT count(*) INTO total_settlements FROM market_data.exchange_settlement_revisions s
  WHERE s.catalog_id=catalog AND (NOT is_pinned OR (s.publication_order<=pinned_through AND EXISTS(
   SELECT 1 FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(catalog,s.publication_order) AND k.known_from<=pinned_known_at)));
 SELECT count(*) INTO total_promoted FROM market_data.exchange_settlement_promotions p
  WHERE p.catalog_id=catalog AND (NOT is_pinned OR (p.publication_order<=pinned_through AND EXISTS(
   SELECT 1 FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(catalog,p.publication_order) AND k.known_from<=pinned_known_at)));
 SELECT count(*) INTO total_statements FROM market_data.exchange_clearing_statements cs
  WHERE cs.catalog_id=catalog AND (NOT is_pinned OR (cs.publication_order<=pinned_through AND EXISTS(
   SELECT 1 FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(catalog,cs.publication_order) AND k.known_from<=pinned_known_at)));

 result=jsonb_build_object(
  'working',working,
  'canEdit',can_edit,
  'counts',jsonb_build_object(
   'batchCount',total_batches,'settlementCount',total_settlements,'promotedCount',total_promoted,
   'mappingCount',total_mappings,'clearingStatementCount',total_statements),
  'mappings',(
   SELECT coalesce(jsonb_agg(row_json ORDER BY provider_code,exchange_code,contract_code,maturity_period,revision DESC),'[]')
   FROM (
    SELECT m.provider_code,m.exchange_code,m.contract_code,m.maturity_period,m.revision,
     jsonb_build_object(
      'id',m.id,'providerCode',m.provider_code,'exchangeCode',m.exchange_code,'productCode',m.product_code,
      'contractCode',m.contract_code,'maturityPeriod',m.maturity_period,'instrumentKind',m.instrument_kind,
      'optionRight',m.option_right,'strikePrice',trim_scale(m.strike_price)::text,'revision',m.revision,
      'definitionRevisionId',m.definition_revision_id,'seriesId',m.series_id,
      'referenceCatalogId',m.reference_catalog_id,'referenceRevisionId',m.reference_revision_id,
      'sourceCode',m.source_code,'publicationOrder',m.publication_order) AS row_json
    FROM market_data.exchange_contract_mappings m
    WHERE m.catalog_id=catalog AND (NOT is_pinned OR (m.publication_order<=pinned_through AND EXISTS(
     SELECT 1 FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(catalog,m.publication_order) AND k.known_from<=pinned_known_at)))
    ORDER BY m.provider_code,m.exchange_code,m.contract_code,m.maturity_period,m.revision DESC LIMIT 500) sub),
  'batches',(
   SELECT coalesce(jsonb_agg(row_json ORDER BY publication_order DESC,id),'[]')
   FROM (
    SELECT b.publication_order,b.id,
     jsonb_build_object(
      'id',b.id,'connectorId',b.connector_id,'providerCode',b.provider_code,'provenanceKind',b.provenance_kind,
      'intakeKind',b.intake_kind,'requestId',b.request_id,
      'startedAtUtc',to_char(b.started_at,'YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),
      'completedAtUtc',to_char(b.completed_at,'YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),
      'inputSha256',b.input_sha256,'outputSha256',b.output_sha256,'documents',b.evidence_documents,
      'tradingEnabled',b.trading_enabled,'recordCount',b.record_count,'publicationOrder',b.publication_order) AS row_json
    FROM market_data.exchange_intake_batches b
    WHERE b.catalog_id=catalog AND (NOT is_pinned OR (b.publication_order<=pinned_through AND EXISTS(
     SELECT 1 FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(catalog,b.publication_order) AND k.known_from<=pinned_known_at)))
    ORDER BY b.publication_order DESC,b.id LIMIT 500) sub),
  'settlements',(
   SELECT coalesce(jsonb_agg(row_json ORDER BY business_date DESC,provider_code,exchange_code,contract_code,revision_number DESC,id),'[]')
   FROM (
    SELECT s.business_date,s.provider_code,s.exchange_code,s.contract_code,s.revision_number,s.id,
     jsonb_build_object(
      'id',s.id,'batchId',s.batch_id,'provenanceKind',b.provenance_kind,'connectorId',b.connector_id,
      'providerCode',s.provider_code,'exchangeCode',s.exchange_code,'productCode',s.product_code,
      'contractCode',s.contract_code,'maturityPeriod',s.maturity_period,'instrumentKind',s.instrument_kind,
      'optionRight',s.option_right,'strikePrice',trim_scale(s.strike_price)::text,
      'businessDate',to_char(s.business_date,'YYYY-MM-DD'),
      'observedAtUtc',CASE WHEN s.observed_at IS NULL THEN NULL ELSE to_char(s.observed_at,'YYYY-MM-DD"T"HH24:MI:SS.US"Z"') END,
      'role',s.role,'publicationState',s.publication_state,'revisionNumber',s.revision_number,
      'price',trim_scale(s.price)::text,'currencyCode',s.currency_code,'quoteUnitCode',s.quote_unit_code,
      'volume',trim_scale(s.volume)::text,'openInterest',trim_scale(s.open_interest)::text,'documentSha256',s.document_sha256,
      'publicationOrder',s.publication_order,
      'promotion',(
       SELECT jsonb_build_object(
        'id',p.id,'mappingId',p.mapping_id,'observationId',p.observation_id,
        'definitionRevisionId',p.definition_revision_id,'seriesId',mp.series_id,'sourceCode',mp.source_code,
        'observedAtUtc',to_char(p.observed_at,'YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),
        'correctsObservationId',p.corrects_observation_id,'publicationOrder',p.publication_order)
       FROM market_data.exchange_settlement_promotions p
       JOIN market_data.exchange_contract_mappings mp ON(mp.catalog_id,mp.id)=(p.catalog_id,p.mapping_id)
       WHERE(p.catalog_id,p.staged_settlement_id)=(s.catalog_id,s.id)
        AND (NOT is_pinned OR (p.publication_order<=pinned_through AND EXISTS(
         SELECT 1 FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(catalog,p.publication_order) AND k.known_from<=pinned_known_at))))) AS row_json
    FROM market_data.exchange_settlement_revisions s
    JOIN market_data.exchange_intake_batches b ON(b.catalog_id,b.id)=(s.catalog_id,s.batch_id)
    WHERE s.catalog_id=catalog AND (NOT is_pinned OR (s.publication_order<=pinned_through AND EXISTS(
     SELECT 1 FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(catalog,s.publication_order) AND k.known_from<=pinned_known_at)))
    ORDER BY s.business_date DESC,s.provider_code,s.exchange_code,s.contract_code,s.revision_number DESC,s.id LIMIT 500) sub),
  'clearingStatements',(
   SELECT coalesce(jsonb_agg(row_json ORDER BY business_date DESC,clearing_house_code,account_code,statement_id,revision_number DESC),'[]')
   FROM (
    SELECT cs.business_date,cs.clearing_house_code,cs.account_code,cs.statement_id,cs.revision_number,
     jsonb_build_object(
      'id',cs.id,'batchId',cs.batch_id,'provenanceKind',b.provenance_kind,'connectorId',b.connector_id,
      'statementId',cs.statement_id,'revisionNumber',cs.revision_number,'predecessorStatementId',cs.predecessor_statement_id,
      'clearingHouseCode',cs.clearing_house_code,'clearingFirmCode',cs.clearing_firm_code,'accountCode',cs.account_code,
      'accountClass',cs.account_class,'businessDate',to_char(cs.business_date,'YYYY-MM-DD'),
      'asOfUtc',to_char(cs.as_of_utc,'YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),
      'sourceVersion',cs.source_version,'documentSha256',cs.document_sha256,
      'positions',cs.positions,'requirements',cs.requirements,'publicationOrder',cs.publication_order) AS row_json
    FROM market_data.exchange_clearing_statements cs
    JOIN market_data.exchange_intake_batches b ON(b.catalog_id,b.id)=(cs.catalog_id,cs.batch_id)
    WHERE cs.catalog_id=catalog AND (NOT is_pinned OR (cs.publication_order<=pinned_through AND EXISTS(
     SELECT 1 FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(catalog,cs.publication_order) AND k.known_from<=pinned_known_at)))
    ORDER BY cs.business_date DESC,cs.clearing_house_code,cs.account_code,cs.statement_id,cs.revision_number DESC LIMIT 200) sub));
 IF security.market_access(catalog,'ReadMarketData') IS NOT TRUE THEN
  RAISE EXCEPTION 'exchange_denied' USING ERRCODE='42501';
 END IF;
 RETURN result;
END$$;

CREATE FUNCTION market_data.read_exchange_clearing_statement(catalog uuid,statement_record_id uuid) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE result jsonb;
BEGIN
 IF security.market_access(catalog,'ReadMarketData') IS NOT TRUE THEN
  RAISE EXCEPTION 'exchange_denied' USING ERRCODE='42501';
 END IF;
 IF statement_record_id IS NULL THEN RETURN NULL; END IF;
 SELECT jsonb_build_object(
  'id',cs.id,'batchId',cs.batch_id,'provenanceKind',b.provenance_kind,'connectorId',b.connector_id,
  'statementId',cs.statement_id,'revisionNumber',cs.revision_number,'predecessorStatementId',cs.predecessor_statement_id,
  'clearingHouseCode',cs.clearing_house_code,'clearingFirmCode',cs.clearing_firm_code,'accountCode',cs.account_code,
  'accountClass',cs.account_class,'businessDate',to_char(cs.business_date,'YYYY-MM-DD'),
  'asOfUtc',to_char(cs.as_of_utc,'YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),
  'sourceVersion',cs.source_version,'documentSha256',cs.document_sha256,
  'positions',cs.positions,'requirements',cs.requirements,'publicationOrder',cs.publication_order)
 INTO result
 FROM market_data.exchange_clearing_statements cs
 JOIN market_data.exchange_intake_batches b ON(b.catalog_id,b.id)=(cs.catalog_id,cs.batch_id)
 WHERE(cs.catalog_id,cs.id)=(catalog,statement_record_id)
  AND market_data.exchange_intake_visible(catalog,cs.publication_order);
 IF security.market_access(catalog,'ReadMarketData') IS NOT TRUE THEN
  RAISE EXCEPTION 'exchange_denied' USING ERRCODE='42501';
 END IF;
 RETURN result;
END$$;

CREATE FUNCTION market_data.save_exchange_contract_mapping(catalog uuid,request uuid,body jsonb) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE actor uuid;prior market_data.exchange_intake_requests;head market_data.exchange_contract_mappings;
 expected int;def_rev uuid;s_id uuid;ref_cat uuid;ref_rev uuid;src ref_data.code;
 opt_right text;strike ref_data.exact_number;
 canonical jsonb;f_hash bytea;cmd_hash bytea;ordinal int;new_id uuid;new_rev int;result jsonb;
BEGIN
 PERFORM 1 FROM security.epoch FOR SHARE;
 PERFORM pg_advisory_xact_lock(730849102);
 actor=security.custom_curve_actor(catalog,'ImportObservations');
 IF actor IS NULL OR NOT security.current_write_context() THEN
  RAISE EXCEPTION 'exchange_denied' USING ERRCODE='42501';
 END IF;
 IF request IS NULL OR request='00000000-0000-0000-0000-000000000000' OR body IS NULL OR jsonb_typeof(body)<>'object' OR pg_column_size(body)>32768 THEN
  RAISE EXCEPTION 'exchange_mapping_input' USING ERRCODE='22023';
 END IF;
 expected=(body->>'expectedRevision')::int;
 def_rev=(body->>'definitionRevisionId')::uuid;
 s_id=(body->>'seriesId')::uuid;
 src=body->>'sourceCode';
 opt_right=NULLIF(body->>'optionRight','');
 strike=CASE WHEN NULLIF(body->>'strikePrice','') IS NULL THEN NULL ELSE trim_scale((body->>'strikePrice')::numeric) END;
 IF expected IS NULL OR expected<0 OR def_rev IS NULL OR s_id IS NULL OR src IS NULL THEN
  RAISE EXCEPTION 'exchange_mapping_input' USING ERRCODE='22023';
 END IF;
 SELECT r.reference_catalog_id,r.reference_revision_id INTO ref_cat,ref_rev
 FROM market_data.revisions r
 JOIN market_data.series s ON(s.catalog_id,s.revision_id,s.id)=(r.catalog_id,r.id,s_id)
 WHERE(r.catalog_id,r.id)=(catalog,def_rev) AND r.state='sealed' AND s.quote_code IS NOT NULL;
 IF ref_cat IS NULL OR NOT security.custom_curve_source_visible(catalog,def_rev)
  OR NOT security.reference_access(ref_cat,'ReadMarketData')
  OR NOT EXISTS(SELECT 1 FROM ref_data.sources rs WHERE(rs.catalog_id,rs.revision_id,rs.code)=(ref_cat,ref_rev,src)) THEN
  RAISE EXCEPTION 'exchange_mapping_target' USING ERRCODE='22023';
 END IF;
 canonical=jsonb_build_object(
  'providerCode',body->>'providerCode','exchangeCode',body->>'exchangeCode','productCode',body->>'productCode',
  'contractCode',body->>'contractCode','maturityPeriod',body->>'maturityPeriod','instrumentKind',body->>'instrumentKind',
  'optionRight',opt_right,'strikePrice',trim_scale(strike)::text,
  'definitionRevisionId',def_rev,'seriesId',s_id,'referenceCatalogId',ref_cat,'referenceRevisionId',ref_rev,'sourceCode',src);
 f_hash=sha256(convert_to(canonical::text,'UTF8'));
 cmd_hash=sha256(f_hash||int4send(expected));
 SELECT * INTO prior FROM market_data.exchange_intake_requests r WHERE(r.catalog_id,r.actor_id,r.request_id)=(catalog,actor,request);
 IF FOUND THEN
  IF prior.kind<>'mapping' OR prior.command_hash<>cmd_hash THEN RAISE EXCEPTION 'exchange_request_conflict' USING ERRCODE='40001'; END IF;
  RETURN prior.outcome;
 END IF;
 SELECT * INTO head FROM market_data.exchange_contract_mappings m
 WHERE m.catalog_id=catalog
  AND(m.provider_code,m.exchange_code,m.product_code,m.contract_code,m.maturity_period,m.instrument_kind,coalesce(m.option_right,''),coalesce(trim_scale(m.strike_price)::text,''))=
   (body->>'providerCode',body->>'exchangeCode',body->>'productCode',body->>'contractCode',body->>'maturityPeriod',body->>'instrumentKind',coalesce(opt_right,''),coalesce(trim_scale(strike)::text,''))
 ORDER BY m.revision DESC LIMIT 1;
 IF head.id IS NOT NULL AND head.fact_hash=f_hash THEN
  new_id=head.id;new_rev=head.revision;
 ELSE
  IF expected<>coalesce(head.revision,0) THEN RAISE EXCEPTION 'exchange_mapping_stale' USING ERRCODE='40001'; END IF;
  SELECT coalesce(max(publication_order),0)+1 INTO ordinal FROM trading.publications WHERE catalog_id=catalog;
  INSERT INTO trading.publications VALUES(catalog,ordinal,pg_current_xact_id());
  new_id=gen_random_uuid();new_rev=expected+1;
  INSERT INTO market_data.exchange_contract_mappings VALUES(
   catalog,new_id,body->>'providerCode',body->>'exchangeCode',body->>'productCode',body->>'contractCode',
   body->>'maturityPeriod',body->>'instrumentKind',opt_right,strike,new_rev,
   def_rev,s_id,ref_cat,ref_rev,src,actor,ordinal,f_hash);
 END IF;
 IF security.custom_curve_actor(catalog,'ImportObservations') IS DISTINCT FROM actor THEN
  RAISE EXCEPTION 'exchange_denied' USING ERRCODE='42501';
 END IF;
 result=jsonb_build_object('id',new_id,'revision',new_rev,'definitionRevisionId',def_rev,'seriesId',s_id,'sourceCode',src);
 INSERT INTO market_data.exchange_intake_requests VALUES(catalog,actor,request,'mapping',cmd_hash,result);
 RETURN result;
END$$;

CREATE FUNCTION market_data.record_exchange_settlement_batch(catalog uuid,request uuid,body jsonb) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE actor uuid;prior market_data.exchange_intake_requests;existing_batch market_data.exchange_intake_batches;
 existing_row market_data.exchange_settlement_revisions;
 receipt jsonb;prices jsonb;item jsonb;cmd_hash bytea;f_hash bytea;
 ordinal int;b_id uuid;first_existing_batch uuid;s_id uuid;
 inserted_count int:=0;duplicate_count int:=0;new_needed int:=0;ids jsonb:='[]'::jsonb;
 opt_right text;strike ref_data.exact_number;vol ref_data.exact_number;oi ref_data.exact_number;obs timestamptz;rev_num int;
 price_val ref_data.exact_number;item_key text;seen_keys text[]:=ARRAY[]::text[];result jsonb;
BEGIN
 PERFORM 1 FROM security.epoch FOR SHARE;
 PERFORM pg_advisory_xact_lock(730849102);
 actor=security.custom_curve_actor(catalog,'ImportObservations');
 IF actor IS NULL OR NOT security.current_write_context() THEN
  RAISE EXCEPTION 'exchange_denied' USING ERRCODE='42501';
 END IF;
 IF request IS NULL OR request='00000000-0000-0000-0000-000000000000' OR body IS NULL OR jsonb_typeof(body)<>'object' OR pg_column_size(body)>1048576 THEN
  RAISE EXCEPTION 'exchange_intake_input' USING ERRCODE='22023';
 END IF;
 receipt=body->'receipt';prices=body->'prices';
 IF jsonb_typeof(receipt)<>'object' OR jsonb_typeof(prices)<>'array' OR jsonb_array_length(prices)<1 OR jsonb_array_length(prices)>500
  OR (receipt->>'requestId')::uuid IS DISTINCT FROM request THEN
  RAISE EXCEPTION 'exchange_intake_input' USING ERRCODE='22023';
 END IF;
 cmd_hash=sha256(convert_to(jsonb_build_object(
  'connectorId',receipt->>'connectorId','providerCode',receipt->>'providerCode','provenanceKind',receipt->>'provenanceKind',
  'inputSha256',receipt->>'inputSha256','outputSha256',receipt->>'outputSha256','prices',prices)::text,'UTF8'));
 SELECT * INTO prior FROM market_data.exchange_intake_requests r WHERE(r.catalog_id,r.actor_id,r.request_id)=(catalog,actor,request);
 IF FOUND THEN
  IF prior.kind<>'settlements' OR prior.command_hash<>cmd_hash THEN RAISE EXCEPTION 'exchange_request_conflict' USING ERRCODE='40001'; END IF;
  RETURN prior.outcome||jsonb_build_object('replayed',true);
 END IF;
 SELECT * INTO existing_batch FROM market_data.exchange_intake_batches b WHERE(b.catalog_id,b.request_id)=(catalog,request);
 IF FOUND THEN
  RAISE EXCEPTION 'exchange_request_conflict' USING ERRCODE='40001';
 END IF;

 -- Pass 1: validate intra-batch uniqueness and detect whether any new row must be written (D238 no-op guard).
 FOR item IN SELECT t.value FROM jsonb_array_elements(prices) WITH ORDINALITY AS t(value,ord) ORDER BY (t.value->>'revisionNumber')::int ASC,t.ord ASC LOOP
  opt_right=NULLIF(item->>'optionRight','');
  strike=CASE WHEN NULLIF(item->>'strikePrice','') IS NULL THEN NULL ELSE trim_scale((item->>'strikePrice')::numeric) END;
  rev_num=(item->>'revisionNumber')::int;
  item_key=coalesce(item->>'providerCode','')||'|'||coalesce(item->>'exchangeCode','')||'|'||coalesce(item->>'productCode','')||'|'||
   coalesce(item->>'contractCode','')||'|'||coalesce(item->>'maturityPeriod','')||'|'||coalesce(item->>'instrumentKind','')||'|'||
   coalesce(opt_right,'')||'|'||coalesce(trim_scale(strike)::text,'')||'|'||coalesce(item->>'businessDate','')||'|'||coalesce(item->>'role','')||'|'||coalesce(rev_num::text,'');
  IF item_key = ANY(seen_keys) THEN
   RAISE EXCEPTION 'exchange_intake_input' USING ERRCODE='22023';
  END IF;
  seen_keys=array_append(seen_keys,item_key);
  SELECT * INTO existing_row FROM market_data.exchange_settlement_revisions s
  WHERE s.catalog_id=catalog
   AND(s.provider_code,s.exchange_code,s.product_code,s.contract_code,s.maturity_period,s.instrument_kind,coalesce(s.option_right,''),coalesce(trim_scale(s.strike_price)::text,''),s.business_date,s.role,s.revision_number)=
    (item->>'providerCode',item->>'exchangeCode',item->>'productCode',item->>'contractCode',item->>'maturityPeriod',item->>'instrumentKind',coalesce(opt_right,''),coalesce(trim_scale(strike)::text,''),(item->>'businessDate')::date,item->>'role',rev_num);
  IF NOT FOUND THEN
   new_needed=new_needed+1;
  ELSIF first_existing_batch IS NULL THEN
   first_existing_batch=existing_row.batch_id;
  END IF;
 END LOOP;

 IF new_needed>0 THEN
  SELECT coalesce(max(publication_order),0)+1 INTO ordinal FROM trading.publications WHERE catalog_id=catalog;
  INSERT INTO trading.publications VALUES(catalog,ordinal,pg_current_xact_id());
  b_id=gen_random_uuid();
  INSERT INTO market_data.exchange_intake_batches VALUES(
   catalog,b_id,receipt->>'connectorId',receipt->>'providerCode',receipt->>'provenanceKind','settlements',
   request,(receipt->>'startedAtUtc')::timestamptz,(receipt->>'completedAtUtc')::timestamptz,
   receipt->>'inputSha256',receipt->>'outputSha256',receipt->'documents',false,new_needed,actor,ordinal);
 ELSE
  b_id=first_existing_batch;
 END IF;

 FOR item IN SELECT t.value FROM jsonb_array_elements(prices) WITH ORDINALITY AS t(value,ord) ORDER BY (t.value->>'revisionNumber')::int ASC,t.ord ASC LOOP
  opt_right=NULLIF(item->>'optionRight','');
  strike=CASE WHEN NULLIF(item->>'strikePrice','') IS NULL THEN NULL ELSE trim_scale((item->>'strikePrice')::numeric) END;
  vol=CASE WHEN NULLIF(item->>'volume','') IS NULL THEN NULL ELSE trim_scale((item->>'volume')::numeric) END;
  oi=CASE WHEN NULLIF(item->>'openInterest','') IS NULL THEN NULL ELSE trim_scale((item->>'openInterest')::numeric) END;
  obs=CASE WHEN NULLIF(item->>'observedAtUtc','') IS NULL THEN NULL ELSE (item->>'observedAtUtc')::timestamptz END;
  rev_num=(item->>'revisionNumber')::int;
  price_val=trim_scale((item->>'price')::numeric);
  f_hash=sha256(convert_to(jsonb_build_object(
   'providerCode',item->>'providerCode','exchangeCode',item->>'exchangeCode','productCode',item->>'productCode',
   'contractCode',item->>'contractCode','maturityPeriod',item->>'maturityPeriod','instrumentKind',item->>'instrumentKind',
   'optionRight',opt_right,'strikePrice',trim_scale(strike)::text,'businessDate',item->>'businessDate','observedAtUtc',obs,
   'role',item->>'role','publicationState',item->>'publicationState','revisionNumber',rev_num,
   'price',price_val::text,'currencyCode',item->>'currencyCode','quoteUnitCode',item->>'quoteUnitCode',
   'volume',vol::text,'openInterest',oi::text)::text,'UTF8'));
  SELECT * INTO existing_row FROM market_data.exchange_settlement_revisions s
  WHERE s.catalog_id=catalog
   AND(s.provider_code,s.exchange_code,s.product_code,s.contract_code,s.maturity_period,s.instrument_kind,coalesce(s.option_right,''),coalesce(trim_scale(s.strike_price)::text,''),s.business_date,s.role,s.revision_number)=
    (item->>'providerCode',item->>'exchangeCode',item->>'productCode',item->>'contractCode',item->>'maturityPeriod',item->>'instrumentKind',coalesce(opt_right,''),coalesce(trim_scale(strike)::text,''),(item->>'businessDate')::date,item->>'role',rev_num);
  IF FOUND THEN
   IF existing_row.fact_hash<>f_hash THEN RAISE EXCEPTION 'exchange_settlement_conflict' USING ERRCODE='40001'; END IF;
   duplicate_count=duplicate_count+1;
   ids=ids||jsonb_build_array(existing_row.id);
  ELSE
   IF rev_num>1 AND NOT EXISTS(
    SELECT 1 FROM market_data.exchange_settlement_revisions p
    WHERE p.catalog_id=catalog
     AND(p.provider_code,p.exchange_code,p.product_code,p.contract_code,p.maturity_period,p.instrument_kind,coalesce(p.option_right,''),coalesce(trim_scale(p.strike_price)::text,''),p.business_date,p.role,p.revision_number)=
      (item->>'providerCode',item->>'exchangeCode',item->>'productCode',item->>'contractCode',item->>'maturityPeriod',item->>'instrumentKind',coalesce(opt_right,''),coalesce(trim_scale(strike)::text,''),(item->>'businessDate')::date,item->>'role',rev_num-1)) THEN
    RAISE EXCEPTION 'exchange_settlement_predecessor' USING ERRCODE='40001';
   END IF;
   s_id=gen_random_uuid();
   INSERT INTO market_data.exchange_settlement_revisions VALUES(
    catalog,s_id,b_id,item->>'providerCode',item->>'exchangeCode',item->>'productCode',item->>'contractCode',
    item->>'maturityPeriod',item->>'instrumentKind',opt_right,strike,(item->>'businessDate')::date,obs,
    item->>'role',item->>'publicationState',rev_num,price_val,item->>'currencyCode',item->>'quoteUnitCode',
    vol,oi,item->>'documentSha256',f_hash,ordinal);
   inserted_count=inserted_count+1;
   ids=ids||jsonb_build_array(s_id);
  END IF;
 END LOOP;
 IF security.custom_curve_actor(catalog,'ImportObservations') IS DISTINCT FROM actor THEN
  RAISE EXCEPTION 'exchange_denied' USING ERRCODE='42501';
 END IF;
 result=jsonb_build_object('batchId',b_id,'insertedCount',inserted_count,'duplicateCount',duplicate_count,'settlementIds',ids,'replayed',false);
 INSERT INTO market_data.exchange_intake_requests VALUES(catalog,actor,request,'settlements',cmd_hash,result);
 RETURN result;
END$$;

CREATE FUNCTION market_data.promote_exchange_settlement(catalog uuid,request uuid,body jsonb) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE actor uuid;prior market_data.exchange_intake_requests;
 staged market_data.exchange_settlement_revisions;mapping market_data.exchange_contract_mappings;
 existing market_data.exchange_settlement_promotions;
 prev_staged market_data.exchange_settlement_revisions;prev_promo market_data.exchange_settlement_promotions;prev_obs market_data.observations;
 staged_id uuid;mapping_id uuid;obs_text text;obs_at timestamptz;received timestamptz;
 q_curr_code text;q_curr_display text;q_multiplier ref_data.exact_number;u_code text;u_symbol text;
 cmd_hash bytea;event_id text;rev_id text;obs_id uuid;promo_id uuid;ordinal int;result jsonb;
BEGIN
 PERFORM 1 FROM security.epoch FOR SHARE;
 PERFORM pg_advisory_xact_lock(730849102);
 actor=security.custom_curve_actor(catalog,'ImportObservations');
 IF actor IS NULL OR NOT security.current_write_context() THEN
  RAISE EXCEPTION 'exchange_denied' USING ERRCODE='42501';
 END IF;
 IF request IS NULL OR request='00000000-0000-0000-0000-000000000000' OR body IS NULL OR jsonb_typeof(body)<>'object' OR pg_column_size(body)>16384 THEN
  RAISE EXCEPTION 'exchange_promote_input' USING ERRCODE='22023';
 END IF;
 staged_id=(body->>'stagedSettlementId')::uuid;
 mapping_id=(body->>'mappingId')::uuid;
 obs_text=body->>'observedAtUtc';
 IF staged_id IS NULL OR mapping_id IS NULL OR NOT market_data.price_publication_utc_text(obs_text) THEN
  RAISE EXCEPTION 'exchange_promote_input' USING ERRCODE='22023';
 END IF;
 obs_at=obs_text::timestamptz;
 cmd_hash=sha256(convert_to(jsonb_build_object('stagedSettlementId',staged_id,'mappingId',mapping_id,'observedAtUtc',obs_at)::text,'UTF8'));
 SELECT * INTO prior FROM market_data.exchange_intake_requests r WHERE(r.catalog_id,r.actor_id,r.request_id)=(catalog,actor,request);
 IF FOUND THEN
  IF prior.kind<>'promote' OR prior.command_hash<>cmd_hash THEN RAISE EXCEPTION 'exchange_request_conflict' USING ERRCODE='40001'; END IF;
  RETURN prior.outcome;
 END IF;
 received=clock_timestamp();
 IF obs_at>received THEN RAISE EXCEPTION 'exchange_promote_time' USING ERRCODE='22023'; END IF;
 SELECT * INTO staged FROM market_data.exchange_settlement_revisions s WHERE(s.catalog_id,s.id)=(catalog,staged_id);
 IF staged.id IS NULL OR NOT market_data.exchange_intake_visible(catalog,staged.publication_order) THEN
  RAISE EXCEPTION 'exchange_settlement_missing' USING ERRCODE='22023';
 END IF;
 IF staged.observed_at IS NOT NULL AND staged.observed_at<>obs_at THEN
  RAISE EXCEPTION 'exchange_promote_time' USING ERRCODE='22023';
 END IF;
 IF abs(((obs_at AT TIME ZONE 'UTC')::date) - staged.business_date) > 1 THEN
  RAISE EXCEPTION 'exchange_promote_time' USING ERRCODE='22023';
 END IF;
 SELECT * INTO mapping FROM market_data.exchange_contract_mappings m WHERE(m.catalog_id,m.id)=(catalog,mapping_id);
 IF mapping.id IS NULL OR NOT market_data.exchange_intake_visible(catalog,mapping.publication_order)
  OR (mapping.provider_code,mapping.exchange_code,mapping.product_code,mapping.contract_code,mapping.maturity_period,mapping.instrument_kind,coalesce(mapping.option_right,''),coalesce(trim_scale(mapping.strike_price)::text,''))
   IS DISTINCT FROM (staged.provider_code,staged.exchange_code,staged.product_code,staged.contract_code,staged.maturity_period,staged.instrument_kind,coalesce(staged.option_right,''),coalesce(trim_scale(staged.strike_price)::text,'')) THEN
  RAISE EXCEPTION 'exchange_mapping_mismatch' USING ERRCODE='22023';
 END IF;
 IF NOT security.custom_curve_source_visible(catalog,mapping.definition_revision_id) THEN
  RAISE EXCEPTION 'exchange_denied' USING ERRCODE='42501';
 END IF;
 SELECT c.code,c.display_code,q.multiplier,u.code,u.symbol INTO q_curr_code,q_curr_display,q_multiplier,u_code,u_symbol
 FROM market_data.series s
 JOIN ref_data.quote_specifications q ON(q.catalog_id,q.revision_id,q.code)=(s.reference_catalog_id,s.reference_revision_id,s.quote_code)
 JOIN ref_data.currencies c ON(c.catalog_id,c.revision_id,c.code)=(q.catalog_id,q.revision_id,q.currency_code)
 JOIN ref_data.quantity_specifications qs ON(qs.catalog_id,qs.revision_id,qs.code)=(q.catalog_id,q.revision_id,q.quantity_code)
 JOIN ref_data.units u ON(u.catalog_id,u.revision_id,u.code)=(qs.catalog_id,qs.revision_id,qs.unit_code)
 WHERE(s.catalog_id,s.revision_id,s.id)=(catalog,mapping.definition_revision_id,mapping.series_id);
 IF q_curr_code IS NULL OR (upper(q_curr_code) IS DISTINCT FROM staged.currency_code AND upper(q_curr_display) IS DISTINCT FROM staged.currency_code) THEN
  RAISE EXCEPTION 'exchange_promote_currency' USING ERRCODE='22023';
 END IF;
 IF q_multiplier IS DISTINCT FROM 1
  OR NOT (
   lower(staged.quote_unit_code)=lower(u_code)
   OR lower(staged.quote_unit_code)=lower(u_symbol)
   OR (u_code='mmbtu_it' AND lower(staged.quote_unit_code)='mmbtu')
   OR (u_code='petroleum_barrel' AND lower(staged.quote_unit_code)='bbl')
   OR (u_code='megawatt_hour' AND lower(staged.quote_unit_code)='mwh')
  ) THEN
  RAISE EXCEPTION 'exchange_promote_unit' USING ERRCODE='22023';
 END IF;
 SELECT * INTO existing FROM market_data.exchange_settlement_promotions p WHERE(p.catalog_id,p.staged_settlement_id)=(catalog,staged_id);
 IF FOUND THEN
  IF existing.mapping_id<>mapping_id OR existing.observed_at<>obs_at THEN
   RAISE EXCEPTION 'exchange_promotion_conflict' USING ERRCODE='40001';
  END IF;
  IF security.custom_curve_actor(catalog,'ImportObservations') IS DISTINCT FROM actor THEN
   RAISE EXCEPTION 'exchange_denied' USING ERRCODE='42501';
  END IF;
  result=jsonb_build_object('promotionId',existing.id,'stagedSettlementId',staged_id,'mappingId',mapping_id,
   'observationId',existing.observation_id,'correctsObservationId',existing.corrects_observation_id,
   'definitionRevisionId',existing.definition_revision_id,'seriesId',mapping.series_id,'sourceCode',mapping.source_code,
   'observedAtUtc',to_char(existing.observed_at,'YYYY-MM-DD"T"HH24:MI:SS.US"Z"'));
  INSERT INTO market_data.exchange_intake_requests VALUES(catalog,actor,request,'promote',cmd_hash,result);
  RETURN result;
 END IF;
 IF staged.revision_number>1 THEN
  SELECT * INTO prev_staged FROM market_data.exchange_settlement_revisions p
  WHERE p.catalog_id=catalog
   AND(p.provider_code,p.exchange_code,p.product_code,p.contract_code,p.maturity_period,p.instrument_kind,coalesce(p.option_right,''),coalesce(trim_scale(p.strike_price)::text,''),p.business_date,p.role,p.revision_number)=
    (staged.provider_code,staged.exchange_code,staged.product_code,staged.contract_code,staged.maturity_period,staged.instrument_kind,coalesce(staged.option_right,''),coalesce(trim_scale(staged.strike_price)::text,''),staged.business_date,staged.role,staged.revision_number-1);
  IF prev_staged.id IS NULL THEN RAISE EXCEPTION 'exchange_settlement_predecessor' USING ERRCODE='40001'; END IF;
  SELECT * INTO prev_promo FROM market_data.exchange_settlement_promotions pp WHERE(pp.catalog_id,pp.staged_settlement_id)=(catalog,prev_staged.id);
  IF prev_promo.id IS NULL THEN RAISE EXCEPTION 'exchange_promotion_predecessor' USING ERRCODE='40001'; END IF;
  SELECT * INTO STRICT prev_obs FROM market_data.observations o WHERE(o.catalog_id,o.id)=(catalog,prev_promo.observation_id);
  IF (prev_obs.definition_revision_id,prev_obs.series_id,prev_obs.source_code,prev_obs.observed_at)
   IS DISTINCT FROM (mapping.definition_revision_id,mapping.series_id,mapping.source_code,obs_at) THEN
   RAISE EXCEPTION 'exchange_promotion_mismatch' USING ERRCODE='40001';
  END IF;
  IF received<prev_obs.received_at THEN received=prev_obs.received_at; END IF;
 END IF;
 event_id='exchange-settlement|'||staged.provider_code||'|'||staged.exchange_code||'|'||staged.product_code||'|'||staged.contract_code||'|'||
  staged.maturity_period||'|'||staged.instrument_kind||'|'||coalesce(staged.option_right,'')||'|'||coalesce(trim_scale(staged.strike_price)::text,'')||'|'||
  to_char(staged.business_date,'YYYY-MM-DD')||'|'||staged.role;
 rev_id='rev-'||staged.revision_number::text;
 obs_id=gen_random_uuid();
 INSERT INTO market_data.observations(
  catalog_id,id,definition_revision_id,series_id,reference_catalog_id,reference_revision_id,
  source_code,source_event_id,source_revision_id,role,publication_state,observed_at,received_at,value,corrects_id)
 VALUES(
  catalog,obs_id,mapping.definition_revision_id,mapping.series_id,mapping.reference_catalog_id,mapping.reference_revision_id,
  mapping.source_code,event_id,rev_id,staged.role,staged.publication_state,obs_at,received,staged.price,prev_promo.observation_id);
 SELECT coalesce(max(publication_order),0)+1 INTO ordinal FROM trading.publications WHERE catalog_id=catalog;
 INSERT INTO trading.publications VALUES(catalog,ordinal,pg_current_xact_id());
 promo_id=gen_random_uuid();
 INSERT INTO market_data.exchange_settlement_promotions VALUES(
  catalog,promo_id,staged_id,mapping_id,obs_id,mapping.definition_revision_id,obs_at,prev_promo.observation_id,actor,ordinal);
 IF security.custom_curve_actor(catalog,'ImportObservations') IS DISTINCT FROM actor THEN
  RAISE EXCEPTION 'exchange_denied' USING ERRCODE='42501';
 END IF;
 result=jsonb_build_object('promotionId',promo_id,'stagedSettlementId',staged_id,'mappingId',mapping_id,
  'observationId',obs_id,'correctsObservationId',prev_promo.observation_id,
  'definitionRevisionId',mapping.definition_revision_id,'seriesId',mapping.series_id,'sourceCode',mapping.source_code,
  'observedAtUtc',to_char(obs_at,'YYYY-MM-DD"T"HH24:MI:SS.US"Z"'));
 INSERT INTO market_data.exchange_intake_requests VALUES(catalog,actor,request,'promote',cmd_hash,result);
 RETURN result;
END$$;

CREATE FUNCTION market_data.record_exchange_clearing_statement_batch(catalog uuid,request uuid,body jsonb) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE actor uuid;prior market_data.exchange_intake_requests;existing_batch market_data.exchange_intake_batches;
 existing_stmt market_data.exchange_clearing_statements;
 receipt jsonb;statements jsonb;item jsonb;cmd_hash bytea;f_hash bytea;
 ordinal int;b_id uuid;first_existing_batch uuid;st_id uuid;
 inserted_count int:=0;duplicate_count int:=0;new_needed int:=0;ids jsonb:='[]'::jsonb;
 rev_num int;pred_id text;item_key text;seen_keys text[]:=ARRAY[]::text[];
 norm_positions jsonb;norm_requirements jsonb;result jsonb;
BEGIN
 PERFORM 1 FROM security.epoch FOR SHARE;
 PERFORM pg_advisory_xact_lock(730849102);
 actor=security.custom_curve_actor(catalog,'ImportObservations');
 IF actor IS NULL OR NOT security.current_write_context() THEN
  RAISE EXCEPTION 'exchange_denied' USING ERRCODE='42501';
 END IF;
 IF request IS NULL OR request='00000000-0000-0000-0000-000000000000' OR body IS NULL OR jsonb_typeof(body)<>'object' OR pg_column_size(body)>1048576 THEN
  RAISE EXCEPTION 'exchange_intake_input' USING ERRCODE='22023';
 END IF;
 receipt=body->'receipt';statements=body->'statements';
 IF jsonb_typeof(receipt)<>'object' OR jsonb_typeof(statements)<>'array' OR jsonb_array_length(statements)<1 OR jsonb_array_length(statements)>50
  OR (receipt->>'requestId')::uuid IS DISTINCT FROM request THEN
  RAISE EXCEPTION 'exchange_intake_input' USING ERRCODE='22023';
 END IF;
 cmd_hash=sha256(convert_to(jsonb_build_object(
  'connectorId',receipt->>'connectorId','providerCode',receipt->>'providerCode','provenanceKind',receipt->>'provenanceKind',
  'inputSha256',receipt->>'inputSha256','outputSha256',receipt->>'outputSha256','statements',statements)::text,'UTF8'));
 SELECT * INTO prior FROM market_data.exchange_intake_requests r WHERE(r.catalog_id,r.actor_id,r.request_id)=(catalog,actor,request);
 IF FOUND THEN
  IF prior.kind<>'clearing_statements' OR prior.command_hash<>cmd_hash THEN RAISE EXCEPTION 'exchange_request_conflict' USING ERRCODE='40001'; END IF;
  RETURN prior.outcome||jsonb_build_object('replayed',true);
 END IF;
 SELECT * INTO existing_batch FROM market_data.exchange_intake_batches b WHERE(b.catalog_id,b.request_id)=(catalog,request);
 IF FOUND THEN
  RAISE EXCEPTION 'exchange_request_conflict' USING ERRCODE='40001';
 END IF;

 -- Pass 1: validate intra-batch uniqueness and detect whether any new row must be written (D238 no-op guard).
 FOR item IN SELECT t.value FROM jsonb_array_elements(statements) WITH ORDINALITY AS t(value,ord) ORDER BY (t.value->>'revisionNumber')::int ASC,t.ord ASC LOOP
  rev_num=(item->>'revisionNumber')::int;
  pred_id=NULLIF(item->>'predecessorStatementId','');
  IF (rev_num=1 AND pred_id IS NOT NULL) OR (rev_num>1 AND pred_id IS NULL) THEN
   RAISE EXCEPTION 'exchange_intake_input' USING ERRCODE='22023';
  END IF;
  item_key=coalesce(item->>'clearingHouseCode','')||'|'||coalesce(item->>'clearingFirmCode','')||'|'||
   coalesce(item->>'accountCode','')||'|'||coalesce(item->>'statementId','')||'|'||coalesce(rev_num::text,'');
  IF item_key = ANY(seen_keys) THEN
   RAISE EXCEPTION 'exchange_intake_input' USING ERRCODE='22023';
  END IF;
  seen_keys=array_append(seen_keys,item_key);
  SELECT * INTO existing_stmt FROM market_data.exchange_clearing_statements cs
  WHERE(cs.catalog_id,cs.clearing_house_code,cs.clearing_firm_code,cs.account_code,cs.statement_id,cs.revision_number)=
   (catalog,item->>'clearingHouseCode',item->>'clearingFirmCode',item->>'accountCode',item->>'statementId',rev_num);
  IF NOT FOUND THEN
   new_needed=new_needed+1;
  ELSIF first_existing_batch IS NULL THEN
   first_existing_batch=existing_stmt.batch_id;
  END IF;
 END LOOP;

 IF new_needed>0 THEN
  SELECT coalesce(max(publication_order),0)+1 INTO ordinal FROM trading.publications WHERE catalog_id=catalog;
  INSERT INTO trading.publications VALUES(catalog,ordinal,pg_current_xact_id());
  b_id=gen_random_uuid();
  INSERT INTO market_data.exchange_intake_batches VALUES(
   catalog,b_id,receipt->>'connectorId',receipt->>'providerCode',receipt->>'provenanceKind','clearing_statements',
   request,(receipt->>'startedAtUtc')::timestamptz,(receipt->>'completedAtUtc')::timestamptz,
   receipt->>'inputSha256',receipt->>'outputSha256',receipt->'documents',false,new_needed,actor,ordinal);
 ELSE
  b_id=first_existing_batch;
 END IF;

 FOR item IN SELECT t.value FROM jsonb_array_elements(statements) WITH ORDINALITY AS t(value,ord) ORDER BY (t.value->>'revisionNumber')::int ASC,t.ord ASC LOOP
  rev_num=(item->>'revisionNumber')::int;
  pred_id=NULLIF(item->>'predecessorStatementId','');
  IF jsonb_typeof(item->'positions')<>'array' OR jsonb_typeof(item->'requirements')<>'array' THEN
   RAISE EXCEPTION 'exchange_intake_input' USING ERRCODE='22023';
  END IF;
  SELECT coalesce(jsonb_agg(jsonb_build_object(
   'exchangeCode',p->>'exchangeCode','productCode',p->>'productCode','contractCode',p->>'contractCode',
   'maturityPeriod',p->>'maturityPeriod','instrumentKind',p->>'instrumentKind',
   'optionRight',NULLIF(p->>'optionRight',''),
   'strikePrice',CASE WHEN NULLIF(p->>'strikePrice','') IS NULL THEN NULL ELSE trim_scale((p->>'strikePrice')::numeric)::text END,
   'longLots',trim_scale((p->>'longLots')::numeric)::text,
   'shortLots',trim_scale((p->>'shortLots')::numeric)::text,
   'settlementPrice',trim_scale((p->>'settlementPrice')::numeric)::text,
   'currencyCode',p->>'currencyCode',
   'variationMarginAmount',CASE WHEN NULLIF(p->>'variationMarginAmount','') IS NULL THEN NULL ELSE trim_scale((p->>'variationMarginAmount')::numeric)::text END)
   ORDER BY p->>'exchangeCode',p->>'productCode',p->>'contractCode',p->>'maturityPeriod',p->>'instrumentKind',coalesce(p->>'optionRight',''),CASE WHEN NULLIF(p->>'strikePrice','') IS NULL THEN NULL ELSE trim_scale((p->>'strikePrice')::numeric) END NULLS FIRST),'[]')
  INTO norm_positions FROM jsonb_array_elements(item->'positions') p;
  SELECT coalesce(jsonb_agg(jsonb_build_object(
   'component',r->>'component','currencyCode',r->>'currencyCode',
   'amount',trim_scale((r->>'amount')::numeric)::text,
   'methodCode',r->>'methodCode','programCode',NULLIF(r->>'programCode',''))
   ORDER BY r->>'component',r->>'currencyCode',r->>'methodCode',coalesce(NULLIF(r->>'programCode',''),'')),'[]')
  INTO norm_requirements FROM jsonb_array_elements(item->'requirements') r;
  f_hash=sha256(convert_to(jsonb_build_object(
   'statementId',item->>'statementId','revisionNumber',rev_num,'predecessorStatementId',pred_id,
   'clearingHouseCode',item->>'clearingHouseCode','clearingFirmCode',item->>'clearingFirmCode','accountCode',item->>'accountCode',
   'accountClass',item->>'accountClass','businessDate',item->>'businessDate','asOfUtc',(item->>'asOfUtc')::timestamptz,
   'sourceVersion',item->>'sourceVersion','positions',norm_positions,'requirements',norm_requirements)::text,'UTF8'));
  SELECT * INTO existing_stmt FROM market_data.exchange_clearing_statements cs
  WHERE(cs.catalog_id,cs.clearing_house_code,cs.clearing_firm_code,cs.account_code,cs.statement_id,cs.revision_number)=
   (catalog,item->>'clearingHouseCode',item->>'clearingFirmCode',item->>'accountCode',item->>'statementId',rev_num);
  IF FOUND THEN
   IF existing_stmt.fact_hash<>f_hash THEN RAISE EXCEPTION 'exchange_statement_conflict' USING ERRCODE='40001'; END IF;
   duplicate_count=duplicate_count+1;
   ids=ids||jsonb_build_array(existing_stmt.id);
  ELSE
   IF rev_num>1 AND NOT EXISTS(
    SELECT 1 FROM market_data.exchange_clearing_statements p
    WHERE(p.catalog_id,p.clearing_house_code,p.clearing_firm_code,p.account_code,p.statement_id,p.revision_number)=
     (catalog,item->>'clearingHouseCode',item->>'clearingFirmCode',item->>'accountCode',pred_id,rev_num-1)) THEN
    RAISE EXCEPTION 'exchange_statement_predecessor' USING ERRCODE='40001';
   END IF;
   st_id=gen_random_uuid();
   INSERT INTO market_data.exchange_clearing_statements VALUES(
    catalog,st_id,b_id,item->>'statementId',rev_num,pred_id,
    item->>'clearingHouseCode',item->>'clearingFirmCode',item->>'accountCode',item->>'accountClass',
    (item->>'businessDate')::date,(item->>'asOfUtc')::timestamptz,item->>'sourceVersion',
    item->>'documentSha256',norm_positions,norm_requirements,f_hash,ordinal);
   inserted_count=inserted_count+1;
   ids=ids||jsonb_build_array(st_id);
  END IF;
 END LOOP;
 IF security.custom_curve_actor(catalog,'ImportObservations') IS DISTINCT FROM actor THEN
  RAISE EXCEPTION 'exchange_denied' USING ERRCODE='42501';
 END IF;
 result=jsonb_build_object('batchId',b_id,'insertedCount',inserted_count,'duplicateCount',duplicate_count,'statementIds',ids,'replayed',false);
 INSERT INTO market_data.exchange_intake_requests VALUES(catalog,actor,request,'clearing_statements',cmd_hash,result);
 RETURN result;
END$$;

DO $$DECLARE f record;BEGIN
 FOR f IN SELECT p.oid::regprocedure signature,p.proname FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
 WHERE n.nspname='market_data' AND p.proname IN(
  'exchange_intake_visible','read_exchange_intake','read_exchange_clearing_statement','save_exchange_contract_mapping',
  'record_exchange_settlement_batch','promote_exchange_settlement','record_exchange_clearing_statement_batch') LOOP
  EXECUTE format('ALTER FUNCTION %s OWNER TO openetrm_security_owner',f.signature);
  EXECUTE format('REVOKE ALL ON FUNCTION %s FROM PUBLIC',f.signature);
  IF f.proname<>'exchange_intake_visible' THEN
   EXECUTE format('GRANT EXECUTE ON FUNCTION %s TO openetrm_runtime',f.signature);
  END IF;
 END LOOP;
END$$;
COMMIT;
