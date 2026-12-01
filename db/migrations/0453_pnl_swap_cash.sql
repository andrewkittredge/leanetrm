-- P&L keeps native swap allocation leaves, including retired original bindings.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
CREATE FUNCTION security.read_pnl_swap_cash(catalog uuid,context uuid,valuation timestamptz,books uuid[],trades uuid[])
 RETURNS SETOF jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE a record;counted integer=0;
BEGIN
 PERFORM security.require_cash_ledger_scope(catalog,context,valuation,books,trades);
 FOR a IN SELECT p.id payment_id,d.id contribution_id,p.trade_id,o.origin_binding_id binding_id,r.book_id,r.instrument_id,
  p.cash_at,p.amount payment_amount,p.publication_order,pk.known_from,p.reference_catalog_id,p.reference_revision_id,p.currency_code,
  x.amount,x.publication_order allocation_publication,d.publication_order determination_publication,
  o.publication_order occurrence_publication,r.publication_order origin_publication,
  o.reference_catalog_id occurrence_catalog,o.reference_revision_id occurrence_revision,o.currency_code occurrence_currency
  FROM settlement_data.swap_cash_payments p
  JOIN settlement_data.swap_payment_allocations x ON(x.catalog_id,x.payment_id,x.trade_id)=(p.catalog_id,p.id,p.trade_id)
  JOIN settlement_data.swap_determinations d ON(d.catalog_id,d.id,d.trade_id)=(x.catalog_id,x.determination_id,x.trade_id)
  JOIN settlement_data.swap_occurrences o ON(o.catalog_id,o.id,o.trade_id)=(d.catalog_id,d.occurrence_id,d.trade_id)
  JOIN trading.swap_trade_revisions r ON(r.catalog_id,r.trade_id,r.revision,r.binding_id)=(o.catalog_id,o.trade_id,o.origin_revision,o.origin_binding_id)
  JOIN trading.knowledge_receipts pk ON(pk.catalog_id,pk.publication_order)=(p.catalog_id,p.publication_order)
  JOIN LATERAL(
   SELECT sum(x2.amount) FILTER(WHERE security.trading_visible(catalog,x2.publication_order,TIMESTAMPTZ '0001-01-01 00:00:00+00')) visible_allocation_sum
   FROM settlement_data.swap_payment_allocations x2 WHERE(x2.catalog_id,x2.payment_id)=(p.catalog_id,p.id)
  ) totals ON true
  WHERE p.catalog_id=catalog AND r.book_id=ANY(books) AND(trades IS NULL OR p.trade_id=ANY(trades))
   AND security.trading_visible(catalog,p.publication_order,TIMESTAMPTZ '0001-01-01 00:00:00+00')
  ORDER BY p.id,d.id LIMIT 20001
 LOOP
  counted=counted+1;
  IF EXISTS(SELECT 1 FROM unnest(ARRAY[a.allocation_publication,a.determination_publication,a.occurrence_publication,a.origin_publication]) n
      WHERE security.trading_visible(catalog,n,TIMESTAMPTZ '0001-01-01 00:00:00+00') IS NOT TRUE)
   OR(a.reference_catalog_id,a.reference_revision_id,a.currency_code) IS DISTINCT FROM(a.occurrence_catalog,a.occurrence_revision,a.occurrence_currency)
   OR security.reference_access(a.reference_catalog_id,'ReadMarketData') IS NOT TRUE
   OR security.reference_version_visible(a.reference_catalog_id,a.reference_revision_id) IS NOT TRUE
   OR a.payment_amount IS DISTINCT FROM a.visible_allocation_sum
  THEN RAISE EXCEPTION 'pnl_swap_cash_evidence' USING ERRCODE='42501';END IF;
  PERFORM security.require_swap_metadata_references(catalog,a.instrument_id);
  RETURN NEXT jsonb_build_object('payment_id',a.payment_id,'contribution_id',a.contribution_id,'trade_id',a.trade_id,'binding_id',a.binding_id,'book_id',a.book_id,
   'paid_at',a.cash_at,'known_at',a.known_from,'publication_order',a.publication_order,'amount',trim_scale(a.amount)::text,
   'reference_catalog_id',a.reference_catalog_id,'reference_revision_id',a.reference_revision_id,'currency_code',a.currency_code);
 END LOOP;
 PERFORM security.require_cash_ledger_scope(catalog,context,valuation,books,trades);
END$$;
ALTER FUNCTION security.read_pnl_swap_cash(uuid,uuid,timestamptz,uuid[],uuid[]) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.read_pnl_swap_cash(uuid,uuid,timestamptz,uuid[],uuid[]) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.read_pnl_swap_cash(uuid,uuid,timestamptz,uuid[],uuid[]) TO openetrm_runtime;
COMMIT;
