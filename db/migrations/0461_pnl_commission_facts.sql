-- Complete known fee determinations, including future-effective entries. Business-time
-- recognition belongs to the managed bridge, as it does for the native cash ledger.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);

CREATE FUNCTION security.read_pnl_commission_facts(catalog uuid,context uuid,valuation timestamptz,books uuid[],trades uuid[])
 RETURNS SETOF jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE facts jsonb;
BEGIN
 PERFORM security.require_cash_ledger_scope(catalog,context,valuation,books,trades);
 WITH owners AS(
  SELECT catalog_id,trade_id,revision,book_id,'futures' product FROM trading.trade_revisions
  UNION ALL SELECT catalog_id,trade_id,revision,book_id,'futures_option' FROM trading.futures_option_trade_revisions
 ), selected AS(
  SELECT d.*,o.book_id,r.reference_catalog_id,r.reference_revision_id,r.currency_code,k.known_from
  FROM settlement_data.execution_commission_determinations d
  LEFT JOIN settlement_data.execution_commission_determinations original ON(original.catalog_id,original.id)=(d.catalog_id,d.reverses_id)
  JOIN owners o ON(o.catalog_id,o.trade_id,o.revision,o.product)=(d.catalog_id,d.trade_id,coalesce(original.revision,d.revision),d.product)
  JOIN trading.execution_commission_rows r ON(r.catalog_id,r.id,r.revision)=(d.catalog_id,d.row_id,d.row_revision)
  JOIN trading.knowledge_receipts k ON(k.catalog_id,k.publication_order)=(d.catalog_id,d.publication_order)
  WHERE d.catalog_id=catalog AND d.status='determined' AND o.book_id=ANY(books) AND(trades IS NULL OR d.trade_id=ANY(trades))
   AND security.trading_visible(catalog,d.publication_order,TIMESTAMPTZ '0001-01-01 00:00:00+00')
  ORDER BY d.id LIMIT 20001
 ) SELECT coalesce(jsonb_agg(jsonb_build_object('id',id,'trade_id',trade_id,'book_id',book_id,'revision',revision,'kind',kind,
   'effective_at',effective_at,'known_at',known_from,'amount',trim_scale(amount)::text,'reverses_id',reverses_id,'binding_id',cash_binding_id,
   'reference_catalog_id',reference_catalog_id,'reference_revision_id',reference_revision_id,'currency_code',currency_code) ORDER BY id),'[]'::jsonb)
 INTO facts FROM selected;
 IF EXISTS(SELECT 1 FROM jsonb_array_elements(facts) f WHERE
  security.reference_access((f->>'reference_catalog_id')::uuid,'ReadMarketData') IS NOT TRUE OR
  security.reference_version_visible((f->>'reference_catalog_id')::uuid,(f->>'reference_revision_id')::uuid) IS NOT TRUE)
 THEN RAISE EXCEPTION 'commission_pnl_denied' USING ERRCODE='42501';END IF;
 RETURN QUERY SELECT value FROM jsonb_array_elements(facts);
 PERFORM security.require_cash_ledger_scope(catalog,context,valuation,books,trades);
END$$;
ALTER FUNCTION security.read_pnl_commission_facts(uuid,uuid,timestamptz,uuid[],uuid[]) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.read_pnl_commission_facts(uuid,uuid,timestamptz,uuid[],uuid[]) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.read_pnl_commission_facts(uuid,uuid,timestamptz,uuid[],uuid[]) TO openetrm_runtime;
COMMIT;
