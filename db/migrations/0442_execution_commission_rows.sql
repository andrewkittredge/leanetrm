-- D494: broker commission schedule rows. Each row is keyed by commission kind, broker and futures or futures-option product,
-- covers a half-open range of trade dates and selects its basis, rate, currency, rounding and due rule. A revision is an
-- immutable fact with its own knowledge time; the current heads of one key never overlap while active.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

CREATE TABLE trading.execution_commission_rows(
 catalog_id uuid NOT NULL,id uuid NOT NULL,revision integer NOT NULL CHECK(revision>0),
 kind text NOT NULL CHECK(kind IN('execution_commission','clearing_commission')),
 broker_id uuid NOT NULL,broker_revision integer NOT NULL,
 product text NOT NULL CHECK(product IN('futures','futures_option')),
 reference_catalog_id uuid NOT NULL,reference_revision_id uuid NOT NULL,product_code ref_data.code NOT NULL,
 futures_product_code ref_data.code GENERATED ALWAYS AS(CASE WHEN product='futures' THEN product_code END) STORED,
 option_product_code ref_data.code GENERATED ALWAYS AS(CASE WHEN product='futures_option' THEN product_code END) STORED,
 valid_from date NOT NULL CHECK(valid_from BETWEEN DATE '1901-01-01' AND DATE '2199-12-31'),
 -- A null end is the explicitly selected open end.
 valid_to date CHECK(valid_to IS NULL OR(valid_to>valid_from AND valid_to<=DATE '2199-12-31')),
 status text NOT NULL CHECK(status IN('active','withdrawn')),
 basis text NOT NULL CHECK(basis IN('per_lot_per_side_v1','flat_per_execution_v1','per_round_turn_open_v1','per_notional_v1')),
 rate ref_data.exact_number NOT NULL CHECK(rate>=0 AND rate<1e12),
 currency_code ref_data.code NOT NULL,
 decimal_places smallint NOT NULL CHECK(decimal_places BETWEEN 0 AND 12),
 rounding text NOT NULL CHECK(rounding='currency_minor_units_to_even_v1'),
 due_rule text NOT NULL,due_parameter integer,
 fact_hash bytea NOT NULL,actor_id uuid NOT NULL REFERENCES security.principals(id),
 publication_order integer NOT NULL,effective_at ref_data.instant NOT NULL,
 PRIMARY KEY(catalog_id,id,revision),
 CHECK((due_rule='trade_date_utc_v1' AND due_parameter IS NULL) OR(due_rule='next_month_day_utc_v1' AND due_parameter IS NOT NULL AND due_parameter BETWEEN 1 AND 28)
  OR(due_rule='trade_date_plus_days_utc_v1' AND due_parameter IS NOT NULL AND due_parameter BETWEEN 1 AND 366)),
 -- Only futures have a selected notional definition.
 CHECK(basis<>'per_notional_v1' OR product='futures'),
 FOREIGN KEY(catalog_id,broker_id,broker_revision) REFERENCES trading.counterparties(catalog_id,id,revision),
 FOREIGN KEY(reference_catalog_id,reference_revision_id,futures_product_code) REFERENCES ref_data.futures_products(catalog_id,revision_id,code),
 FOREIGN KEY(reference_catalog_id,reference_revision_id,option_product_code) REFERENCES ref_data.futures_option_products(catalog_id,revision_id,code),
 FOREIGN KEY(reference_catalog_id,reference_revision_id,currency_code) REFERENCES ref_data.currencies(catalog_id,revision_id,code),
 FOREIGN KEY(catalog_id,publication_order) REFERENCES trading.publications(catalog_id,publication_order)
);
CREATE INDEX execution_commission_row_key ON trading.execution_commission_rows(catalog_id,kind,broker_id,product,reference_catalog_id,product_code);
CREATE TABLE trading.execution_commission_requests(
 catalog_id uuid NOT NULL REFERENCES market_data.catalogs(id),actor_id uuid NOT NULL REFERENCES security.principals(id),operation_id uuid NOT NULL,
 command_hash bytea NOT NULL,outcome jsonb NOT NULL,PRIMARY KEY(catalog_id,actor_id,operation_id)
);
DO $tables$DECLARE t text;BEGIN
 FOREACH t IN ARRAY ARRAY['execution_commission_rows','execution_commission_requests'] LOOP
  EXECUTE format('ALTER TABLE trading.%I OWNER TO openetrm_security_owner',t);
  EXECUTE format('ALTER TABLE trading.%I ENABLE ROW LEVEL SECURITY',t);
  EXECUTE format('ALTER TABLE trading.%I FORCE ROW LEVEL SECURITY',t);
  EXECUTE format('CREATE POLICY owner_access ON trading.%I TO openetrm_security_owner USING(true) WITH CHECK(true)',t);
  EXECUTE format('GRANT SELECT,INSERT ON trading.%I TO openetrm_security_owner',t);
  EXECUTE format('CREATE TRIGGER immutable_record BEFORE UPDATE OR DELETE ON trading.%I FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt()',t);
 END LOOP;
END$tables$;
-- A reader sees the revisions its knowledge view knows, and a writer the current ones, of products whose reference catalog it
-- may read. A row has no business start of its own (its trade-date range is its validity), so only knowledge decides.
CREATE POLICY scoped_read ON trading.execution_commission_rows FOR SELECT TO openetrm_runtime USING(
 security.trading_access(catalog_id,'ReadTrades') AND security.reference_access(reference_catalog_id,'ReadMarketData')
 AND(security.current_write_context() OR security.trading_visible(catalog_id,publication_order,effective_at)));
GRANT SELECT ON trading.execution_commission_rows TO openetrm_runtime;

CREATE FUNCTION security.save_execution_commission_row(catalog uuid,operation uuid,body jsonb) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE actor uuid;original_until timestamptz;expected integer;row_id uuid;terms jsonb;fingerprint bytea;request_hash bytea;
 receipt trading.execution_commission_requests;head trading.execution_commission_rows;same trading.execution_commission_rows;
 candidate trading.execution_commission_rows;result jsonb;quote text;
BEGIN
 IF operation IS NULL OR operation='00000000-0000-0000-0000-000000000000' THEN RAISE EXCEPTION 'commission_terms' USING ERRCODE='P0001';END IF;
 actor=desk.authority(catalog,'ManageAgreements',true);original_until=security.authority_until('ManageAgreements');
 IF trading.rec_keys(body,ARRAY['rowId','expectedRevision','kind','brokerId','brokerRevision','product','referenceCatalogId','referenceRevisionId',
   'productCode','validFrom','validTo','status','basis','rate','currencyCode','decimalPlaces','rounding','dueRule','dueParameter']) IS NOT TRUE
  OR jsonb_typeof(body->'rate')<>'string' OR jsonb_typeof(body->'expectedRevision')<>'number'
 THEN RAISE EXCEPTION 'commission_terms' USING ERRCODE='P0001';END IF;
 BEGIN
  expected=(body->>'expectedRevision')::integer;row_id=(body->>'rowId')::uuid;
  candidate.kind=body->>'kind';candidate.broker_id=(body->>'brokerId')::uuid;candidate.broker_revision=(body->>'brokerRevision')::integer;
  candidate.product=body->>'product';candidate.reference_catalog_id=(body->>'referenceCatalogId')::uuid;
  candidate.reference_revision_id=(body->>'referenceRevisionId')::uuid;candidate.product_code=body->>'productCode';
  candidate.valid_from=(body->>'validFrom')::date;candidate.valid_to=(body->>'validTo')::date;candidate.status=body->>'status';
  candidate.basis=body->>'basis';candidate.rate=trim_scale((body->>'rate')::numeric);candidate.currency_code=body->>'currencyCode';
  candidate.decimal_places=(body->>'decimalPlaces')::smallint;candidate.rounding=body->>'rounding';
  candidate.due_rule=body->>'dueRule';candidate.due_parameter=(body->>'dueParameter')::integer;
 EXCEPTION WHEN data_exception OR check_violation THEN RAISE EXCEPTION 'commission_terms' USING ERRCODE='P0001';
 END;
 IF expected IS NULL OR expected<0 OR candidate.status IS NULL THEN RAISE EXCEPTION 'commission_terms' USING ERRCODE='P0001';END IF;
 terms=jsonb_set(body-'rowId'-'expectedRevision','{rate}',to_jsonb(candidate.rate::text));
 fingerprint=sha256(convert_to(terms::text,'UTF8'));
 request_hash=sha256(convert_to(jsonb_set(body,'{rate}',to_jsonb(candidate.rate::text))::text,'UTF8'));
 PERFORM pg_advisory_xact_lock(730849102);
 PERFORM desk.authority(catalog,'ManageAgreements',true);
 PERFORM desk.require_authority(catalog,'ManageAgreements',original_until);
 SELECT * INTO receipt FROM trading.execution_commission_requests r WHERE(r.catalog_id,r.actor_id,r.operation_id)=(catalog,actor,operation);
 IF FOUND THEN
  IF receipt.command_hash<>request_hash THEN RAISE EXCEPTION 'commission_request_conflict' USING ERRCODE='P0001';END IF;
  RETURN receipt.outcome;
 END IF;
 IF row_id IS NULL THEN
  -- Recording terms that a current head already holds is a no-op that returns that head.
  SELECT h.* INTO same FROM(SELECT DISTINCT ON(r.id) r.* FROM trading.execution_commission_rows r WHERE r.catalog_id=catalog ORDER BY r.id,r.revision DESC)h
   WHERE h.fact_hash=fingerprint;
  IF same.id IS NULL AND expected<>0 THEN RAISE EXCEPTION 'commission_stale' USING ERRCODE='P0001';END IF;
  candidate.id=gen_random_uuid();candidate.revision=1;
 ELSE
  SELECT r.* INTO head FROM trading.execution_commission_rows r WHERE(r.catalog_id,r.id)=(catalog,row_id) ORDER BY r.revision DESC LIMIT 1;
  IF head.id IS NULL THEN RAISE EXCEPTION 'commission_terms' USING ERRCODE='P0001';END IF;
  IF head.fact_hash=fingerprint THEN same=head;
  ELSIF expected<>head.revision THEN RAISE EXCEPTION 'commission_stale' USING ERRCODE='P0001';
  ELSIF(head.kind,head.broker_id,head.product,head.reference_catalog_id,head.product_code)
   IS DISTINCT FROM(candidate.kind,candidate.broker_id,candidate.product,candidate.reference_catalog_id,candidate.product_code)
  THEN RAISE EXCEPTION 'commission_terms' USING ERRCODE='P0001';END IF;
  candidate.id=row_id;candidate.revision=head.revision+1;
 END IF;
 IF same.id IS NOT NULL THEN
  result=jsonb_build_object('id',same.id,'revision',same.revision);
 ELSE
  -- The broker is a counterparty version the writer may see, and the product and currency come from a readable reference revision.
  IF NOT EXISTS(SELECT 1 FROM trading.counterparties p WHERE(p.catalog_id,p.id,p.revision)=(catalog,candidate.broker_id,candidate.broker_revision)
    AND p.effective_at<=clock_timestamp() AND(security.current_write_context() OR security.trading_visible(p.catalog_id,p.publication_order,p.effective_at)))
   OR security.reference_access(candidate.reference_catalog_id,'ReadMarketData') IS NOT TRUE
   OR security.reference_version_visible(candidate.reference_catalog_id,candidate.reference_revision_id) IS NOT TRUE
  THEN RAISE EXCEPTION 'commission_terms' USING ERRCODE='P0001';END IF;
  IF candidate.basis='per_notional_v1' AND candidate.product='futures' THEN
   SELECT f.quote_currency_code INTO quote FROM ref_data.futures_products f
    WHERE(f.catalog_id,f.revision_id,f.code)=(candidate.reference_catalog_id,candidate.reference_revision_id,candidate.product_code);
   IF quote IS DISTINCT FROM candidate.currency_code THEN RAISE EXCEPTION 'commission_terms' USING ERRCODE='P0001';END IF;
  END IF;
  BEGIN
   BEGIN
  INSERT INTO trading.execution_commission_rows(catalog_id,id,revision,kind,broker_id,broker_revision,product,reference_catalog_id,reference_revision_id,
    product_code,valid_from,valid_to,status,basis,rate,currency_code,decimal_places,rounding,due_rule,due_parameter,fact_hash,actor_id,publication_order,effective_at)
   VALUES(catalog,candidate.id,candidate.revision,candidate.kind,candidate.broker_id,candidate.broker_revision,candidate.product,candidate.reference_catalog_id,
    candidate.reference_revision_id,candidate.product_code,candidate.valid_from,candidate.valid_to,candidate.status,candidate.basis,candidate.rate,
    candidate.currency_code,candidate.decimal_places,candidate.rounding,candidate.due_rule,candidate.due_parameter,fingerprint,actor,
    desk.publication(catalog),TIMESTAMPTZ '0001-01-01 00:00:00+00');
  EXCEPTION WHEN not_null_violation OR check_violation OR foreign_key_violation THEN
   RAISE EXCEPTION 'commission_terms' USING ERRCODE='P0001';
  END;
  EXCEPTION WHEN check_violation OR foreign_key_violation OR not_null_violation OR data_exception THEN
   RAISE EXCEPTION 'commission_terms' USING ERRCODE='P0001';
  END;
  -- Inserted first so the table's own constraints judge the terms; an overlap then aborts the whole operation.
  IF candidate.status='active' AND EXISTS(SELECT 1 FROM(SELECT DISTINCT ON(r.id) r.* FROM trading.execution_commission_rows r
    WHERE(r.catalog_id,r.kind,r.broker_id,r.product,r.reference_catalog_id,r.product_code)
     =(catalog,candidate.kind,candidate.broker_id,candidate.product,candidate.reference_catalog_id,candidate.product_code)
    ORDER BY r.id,r.revision DESC)h
   WHERE h.id<>candidate.id AND h.status='active' AND daterange(h.valid_from,h.valid_to)&&daterange(candidate.valid_from,candidate.valid_to))
  THEN RAISE EXCEPTION 'commission_overlap' USING ERRCODE='P0001';END IF;
  result=jsonb_build_object('id',candidate.id,'revision',candidate.revision);
 END IF;
 INSERT INTO trading.execution_commission_requests VALUES(catalog,actor,operation,request_hash,result);
 PERFORM desk.require_authority(catalog,'ManageAgreements',original_until);
 RETURN result;
END$$;

-- The schedule as the reader's knowledge view knows it: every revision with its broker version and recording time, and the
-- broker, product and currency choices of the selected reference revision. Row security decides what each part shows.
CREATE FUNCTION security.execution_commission_directory(catalog uuid,reference_catalog uuid,reference_revision uuid) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog AS $$
BEGIN
 IF security.trading_access(catalog,'ReadTrades') IS NOT TRUE THEN RAISE EXCEPTION 'desk_denied' USING ERRCODE='42501';END IF;
 RETURN jsonb_build_object(
  'canManage',security.trading_access(catalog,'ManageAgreements'),
  'rows',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',r.id,'revision',r.revision,'kind',r.kind,
    'broker',CASE WHEN p.id IS NULL THEN NULL ELSE jsonb_build_object('id',p.id,'revision',p.revision,'code',p.code,'name',p.name) END,'product',r.product,
    'referenceCatalogId',r.reference_catalog_id,'referenceRevisionId',r.reference_revision_id,'productCode',r.product_code,
    'validFrom',r.valid_from,'validTo',r.valid_to,'status',r.status,'basis',r.basis,'rate',r.rate::text,'currencyCode',r.currency_code,
    'decimalPlaces',r.decimal_places,'rounding',r.rounding,'dueRule',r.due_rule,'dueParameter',r.due_parameter,'recordedAt',k.known_from)
    ORDER BY r.id,r.revision),'[]'::jsonb)
   FROM trading.execution_commission_rows r
   LEFT JOIN trading.counterparties p ON(p.catalog_id,p.id,p.revision)=(r.catalog_id,r.broker_id,r.broker_revision)
   LEFT JOIN trading.knowledge_receipts k ON(k.catalog_id,k.publication_order)=(r.catalog_id,r.publication_order)
   WHERE r.catalog_id=catalog),
  'brokers',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',b.id,'revision',b.revision,'code',b.code,'name',b.name) ORDER BY b.code),'[]'::jsonb)
   FROM(SELECT DISTINCT ON(p.id) p.* FROM trading.counterparties p WHERE p.catalog_id=catalog ORDER BY p.id,p.revision DESC)b),
  'products',(SELECT coalesce(jsonb_agg(v ORDER BY v->>'product',v->>'code'),'[]'::jsonb) FROM(
    SELECT jsonb_build_object('product','futures','code',f.code,'name',f.name,'quoteCurrency',f.quote_currency_code) v
     FROM ref_data.futures_products f WHERE(f.catalog_id,f.revision_id)=(reference_catalog,reference_revision)
    UNION ALL
    SELECT jsonb_build_object('product','futures_option','code',o.code,'name',o.name,'quoteCurrency',NULL)
     FROM ref_data.futures_option_products o WHERE(o.catalog_id,o.revision_id)=(reference_catalog,reference_revision))x),
  'currencies',(SELECT coalesce(jsonb_agg(jsonb_build_object('code',c.code,'displayCode',c.display_code,'name',c.name) ORDER BY c.code),'[]'::jsonb)
   FROM ref_data.currencies c WHERE(c.catalog_id,c.revision_id)=(reference_catalog,reference_revision)),
  'referenceCatalogId',reference_catalog,'referenceRevisionId',reference_revision);
END$$;

ALTER FUNCTION security.save_execution_commission_row(uuid,uuid,jsonb) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.save_execution_commission_row(uuid,uuid,jsonb),security.execution_commission_directory(uuid,uuid,uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.save_execution_commission_row(uuid,uuid,jsonb),security.execution_commission_directory(uuid,uuid,uuid) TO openetrm_runtime;
COMMIT;
