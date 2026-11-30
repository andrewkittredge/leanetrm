-- D494: the trading P&L ledger states which recorded payments are on a commission's cash binding, so the report keeps them
-- apart from economic cash. A commission binding is one written in the same publication as the determination citing it, so
-- its kind is fixed when it becomes known: whether a payment is a commission depends on no business time, and both
-- endpoints of a report agree on it.
BEGIN;
SET LOCAL lock_timeout='5s';
SET LOCAL statement_timeout='30s';
SET LOCAL search_path=pg_catalog;
SELECT pg_advisory_xact_lock(730849102);

-- Replaces exactly the ledger 0250 wrote, with its owner, settings and grants.
DO $$BEGIN
 IF NOT EXISTS(SELECT 1 FROM pg_proc p WHERE p.oid='security.read_cash_payment_ledger(uuid,uuid,timestamptz,uuid[],uuid[])'::regprocedure
  AND encode(sha256(convert_to(p.prosrc,'UTF8')),'hex')='553e6a8a0d8f0bc6e865690dd2d7f0167da7b6ade2e64a47e30411b939da387a'
  AND p.proowner='openetrm_security_owner'::regrole AND p.proconfig=ARRAY['search_path=pg_catalog']
  AND p.provolatile='v' AND p.prosecdef=true AND NOT p.proisstrict AND NOT p.proleakproof
  AND p.proparallel='u'
  AND (SELECT array_agg(a.grantee::regrole::text||':'||a.privilege_type||':'||a.is_grantable::text ORDER BY a.grantee::regrole::text)
       FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a)
       =ARRAY['openetrm_runtime:EXECUTE:false','openetrm_security_owner:EXECUTE:false']
 ) THEN RAISE EXCEPTION 'commission_cash_ledger_predecessor';END IF;
END$$;

CREATE OR REPLACE FUNCTION security.read_cash_payment_ledger(catalog uuid,context uuid,valuation timestamptz,books uuid[],trades uuid[])
 RETURNS SETOF jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 PERFORM security.require_cash_ledger_scope(catalog,context,valuation,books,trades);
 RETURN QUERY SELECT jsonb_build_object('trade_id',m.trade_id,'binding_id',m.binding_id,'book_id',m.book_id,
  'reference_catalog_id',i.reference_catalog_id,'reference_revision_id',i.reference_revision_id,'currency_code',i.currency_code,
  'allocation_id',p.allocation_id,'revision',p.revision,'paid_at',p.paid_at,'known_at',k.known_from,'amount',trim_scale(p.amount)::text,
  'commission',EXISTS(SELECT 1 FROM settlement_data.execution_commission_determinations d
   WHERE(d.catalog_id,d.trade_id,d.cash_binding_id,d.publication_order)=(m.catalog_id,m.trade_id,m.binding_id,m.publication_order)))
 FROM trading.cash_payment_memberships m JOIN trading.cash_payment_instruments i ON(i.catalog_id,i.instrument_id)=(m.catalog_id,m.instrument_id)
 JOIN settlement_data.cash_payment_revisions p ON(p.catalog_id,p.trade_id,p.binding_id)=(m.catalog_id,m.trade_id,m.binding_id)
 JOIN trading.knowledge_receipts k ON(k.catalog_id,k.publication_order)=(p.catalog_id,p.publication_order)
 WHERE m.catalog_id=catalog AND m.book_id=ANY(books) AND(trades IS NULL OR m.trade_id=ANY(trades))
  AND security.trading_visible(catalog,m.publication_order,TIMESTAMPTZ '0001-01-01 00:00:00+00')
  AND security.trading_visible(catalog,p.publication_order,TIMESTAMPTZ '0001-01-01 00:00:00+00')
 ORDER BY p.allocation_id,p.revision LIMIT 20001;
 PERFORM security.require_cash_ledger_scope(catalog,context,valuation,books,trades);
END$$;
ALTER FUNCTION security.read_cash_payment_ledger(uuid,uuid,timestamptz,uuid[],uuid[]) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.read_cash_payment_ledger(uuid,uuid,timestamptz,uuid[],uuid[]) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.read_cash_payment_ledger(uuid,uuid,timestamptz,uuid[],uuid[]) TO openetrm_runtime;

COMMIT;
