-- Reads for recording gas payments through the API (D476): the payment occurrences of one binding, and the outcome of a
-- payment command whose reply was lost. Recording stays security.record_gas_cash_payment.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

-- The payment occurrences of one binding of the trade's head under a view: each payable slot's occurrences that share a
-- day with the binding's coverage, their delivery days and payment instant, and the currency and its minor units the
-- payment is recorded in. An imbalance cash-out is paid through its settlement, never recorded by hand, and is not listed.
-- Amounts owed come from valuation; this read needs no market data.
CREATE FUNCTION security.read_gas_payment_occurrences(catalog uuid,trade uuid,binding uuid,context uuid,as_of timestamptz) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE h trading.gas_trade_revisions;b trading.gas_revision_bindings;until_at timestamptz;occurrences jsonb;BEGIN
 until_at=settlement_data.futures_margin_preview_authority(catalog);
 IF context IS NULL OR as_of IS NULL OR NOT isfinite(as_of) THEN RAISE EXCEPTION 'gas_payment_input';END IF;
 SELECT * INTO h FROM trading.gas_trade_revisions r WHERE(r.catalog_id,r.trade_id)=(catalog,trade)
  AND security.ppa_visible_at(catalog,r.publication_order,r.effective_at,context,as_of) ORDER BY r.revision DESC LIMIT 1;
 IF h.trade_id IS NULL THEN RAISE EXCEPTION 'gas_payment_trade';END IF;
 SELECT * INTO b FROM trading.gas_revision_bindings x WHERE(x.catalog_id,x.trade_id,x.revision,x.instrument_id)=(catalog,trade,h.revision,binding);
 IF b.instrument_id IS NULL THEN RAISE EXCEPTION 'gas_payment_binding';END IF;
 PERFORM security.read_instrument_side_schedule_headers(catalog,binding,context,as_of);
 SELECT coalesce(jsonb_agg(jsonb_build_object('slot',m.slot,'code',m.code,'role',m.role,'occurrence',r.payment_ordinal,
   'delivery_from',r.delivery_from,'delivery_to',r.delivery_to,'payment_at',r.value_at,'currency',q.currency_code,'minor_units',cur.display_minor_units)
   ORDER BY m.slot,r.payment_ordinal),'[]'::jsonb) INTO occurrences
  FROM trading.gas_component_terms m
  JOIN trading.instrument_side_schedules s ON(s.catalog_id,s.instrument_id,s.slot)=(m.catalog_id,m.instrument_id,m.slot)
  JOIN trading.side_schedule_rows r ON(r.catalog_id,r.schedule_id)=(s.catalog_id,s.schedule_id)
  JOIN market_data.gas_valuation_assignments a ON(a.catalog_id,a.revision_id,a.code)=(m.catalog_id,m.definition_revision_id,m.assignment_code)
  JOIN market_data.curves c ON(c.catalog_id,c.revision_id,c.code)=(a.catalog_id,a.revision_id,a.curve_code)
  JOIN ref_data.quote_specifications q ON(q.catalog_id,q.revision_id,q.code)=(c.reference_catalog_id,c.reference_revision_id,c.quote_code)
  JOIN ref_data.currencies cur ON(cur.catalog_id,cur.revision_id,cur.code)=(q.catalog_id,q.revision_id,q.currency_code)
  WHERE(m.catalog_id,m.instrument_id)=(catalog,binding) AND m.role IN('consideration','fee','indexed_consideration','charge')
   AND r.operation='output_guard' AND r.grid_ordinal IS NULL AND r.local_key='payment/'||r.payment_ordinal||'/value'
   AND(b.coverage_to IS NULL OR r.delivery_from<b.coverage_to) AND(b.coverage_from IS NULL OR b.coverage_from<r.delivery_to);
 PERFORM lifecycle.require_read(catalog,until_at);
 RETURN jsonb_build_object('revision',h.revision,'bindings',(SELECT count(*) FROM trading.gas_revision_bindings x WHERE(x.catalog_id,x.trade_id,x.revision)=(catalog,trade,h.revision)),
  'coverageFrom',b.coverage_from,'coverageTo',b.coverage_to,'occurrences',occurrences);
END$$;

-- The outcome of a payment command of this actor, or null when none is recorded. A payload names the request the outcome
-- must answer; another request under the same operation conflicts.
CREATE FUNCTION security.gas_payment_status(catalog uuid,operation uuid,payload jsonb) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE prior trading.gas_cash_payment_commands;p trading.gas_cash_payments;actor uuid;BEGIN
 SELECT actor_id INTO actor FROM security.request_contexts WHERE backend_pid=pg_backend_pid() AND transaction_id=pg_current_xact_id_if_assigned() AND runtime_login=session_user;
 IF security.trading_access(catalog,'AmendTrade') IS NOT TRUE OR security.trading_access(catalog,'ReadTrades') IS NOT TRUE OR security.market_access(catalog,'ReadMarketData') IS NOT TRUE THEN RAISE EXCEPTION 'gas_payment_denied' USING ERRCODE='42501';END IF;
 SELECT * INTO prior FROM trading.gas_cash_payment_commands WHERE(catalog_id,operation_id)=(catalog,operation);
 IF prior.operation_id IS NULL THEN RETURN NULL;END IF;
 IF prior.actor_id IS DISTINCT FROM actor OR payload IS NOT NULL AND prior.request IS DISTINCT FROM payload THEN RAISE EXCEPTION 'gas_payment_conflict';END IF;
 SELECT * INTO STRICT p FROM trading.gas_cash_payments WHERE(catalog_id,id)=(catalog,prior.payment_id);
 PERFORM security.require_gas_quantity_trade(catalog,p.trade_id,false);
 IF security.trading_access(catalog,'AmendTrade') IS NOT TRUE OR security.trading_access(catalog,'ReadTrades') IS NOT TRUE OR security.market_access(catalog,'ReadMarketData') IS NOT TRUE THEN RAISE EXCEPTION 'gas_payment_denied' USING ERRCODE='42501';END IF;
 RETURN jsonb_build_object('operationId',operation,'tradeId',p.trade_id,'bindingId',p.instrument_id,'paymentId',p.id,'revision',p.revision,'previousId',p.previous_id);
END$$;

ALTER FUNCTION security.read_gas_payment_occurrences(uuid,uuid,uuid,uuid,timestamptz) OWNER TO openetrm_security_owner;
ALTER FUNCTION security.gas_payment_status(uuid,uuid,jsonb) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.read_gas_payment_occurrences(uuid,uuid,uuid,uuid,timestamptz),security.gas_payment_status(uuid,uuid,jsonb) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.read_gas_payment_occurrences(uuid,uuid,uuid,uuid,timestamptz),security.gas_payment_status(uuid,uuid,jsonb) TO openetrm_runtime;
COMMIT;
