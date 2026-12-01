-- D497: a running amendment carries an imbalance cash-out. Each binding values and settles its own gas days of a month the
-- effective day cuts: its statements come from the service accounts of its own obligations and those carried onto them
-- (D481), and a successor's month-to-date balance continues from the account's balance on the day before its first day.
-- A settlement names the binding whose days it settles; cash recorded for a day on or after the effective day refuses the
-- amendment as every recorded payment does (D475).
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

DO $$BEGIN
 IF(SELECT count(*) FROM pg_constraint WHERE conrelid='trading.gas_cash_settlements'::regclass AND contype='f' AND pg_get_constraintdef(oid)=
   'FOREIGN KEY (catalog_id, trade_id, trade_revision, instrument_id) REFERENCES trading.gas_trade_revisions(catalog_id, trade_id, revision, instrument_id)')<>1
 THEN RAISE EXCEPTION 'gas_cashout_binding_upgrade: unexpected settlement keys' USING ERRCODE='55000';END IF;
END$$;
-- Every existing settlement names its revision's own instrument, which is that revision's one binding.
DO $$DECLARE name text;BEGIN
 SELECT conname INTO STRICT name FROM pg_constraint WHERE conrelid='trading.gas_cash_settlements'::regclass AND contype='f' AND pg_get_constraintdef(oid)=
  'FOREIGN KEY (catalog_id, trade_id, trade_revision, instrument_id) REFERENCES trading.gas_trade_revisions(catalog_id, trade_id, revision, instrument_id)';
 EXECUTE format('ALTER TABLE trading.gas_cash_settlements DROP CONSTRAINT %I',name);
END$$;
ALTER TABLE trading.gas_cash_settlements ADD CONSTRAINT gas_cash_settlements_binding FOREIGN KEY(catalog_id,trade_id,trade_revision,instrument_id)
 REFERENCES trading.gas_revision_bindings(catalog_id,trade_id,revision,instrument_id);

DO $patch$DECLARE target record;change record;definition text;BEGIN
 FOR target IN SELECT * FROM(VALUES
  -- A cash-out no longer refuses a running amendment. Cash already recorded for its days keeps the payment rules (D475).
  ('security.gas_running_amendment_refusal(uuid,uuid,integer,uuid,timestamp with time zone,date)','f0db80a0d1e7145dec7815c54bc695c46932f9725e5ef4d9510015fd58934309',jsonb_build_array(
    jsonb_build_array($b$ IF EXISTS(SELECT 1 FROM trading.gas_bindings(catalog,trade,h.revision) b JOIN trading.gas_component_terms m ON(m.catalog_id,m.instrument_id)=(b.catalog_id,b.instrument_id)
  WHERE m.role='imbalance_cashout') OR EXISTS(SELECT 1 FROM trading.gas_cash_settlements c WHERE(c.catalog_id,c.trade_id)=(catalog,trade))
 THEN RETURN 'gas_amendment_cashout';END IF;
$b$,
     $a$ -- An imbalance cash-out is valued and settled by each binding over its own days (D497); its settled cash is a payment.
$a$))),
  -- A binding of the head revision reads its own balance evidence, not only the head's latest instrument.
  ('security.require_gas_cashout_binding(uuid,uuid,uuid)','a583939d101832afcec6a06b5a4175a62c0c633cbecb75fa834c038be5acc138',jsonb_build_array(
    jsonb_build_array($b$ IF head.trade_id IS NULL OR head.instrument_id IS DISTINCT FROM binding$b$,
     $a$ IF head.trade_id IS NULL OR NOT EXISTS(SELECT 1 FROM trading.gas_revision_bindings b
   WHERE(b.catalog_id,b.trade_id,b.revision,b.instrument_id)=(catalog,trade,head.revision,binding))$a$))),
  ('security.read_gas_valuation_balances(uuid,uuid,uuid)','b9dd0e4c01368a847fbdfaf2233c22bf4f2e3c1209fb93fa73501eb08888f257',jsonb_build_array(
    jsonb_build_array($b$DECLARE q security.request_contexts;head trading.gas_trade_revisions;result jsonb;$b$,
     $a$DECLARE q security.request_contexts;head trading.gas_trade_revisions;bound trading.gas_revision_bindings;result jsonb;$a$),
    jsonb_build_array($b$ head=security.require_gas_cashout_binding(catalog,trade,binding);
$b$,
     $a$ head=security.require_gas_cashout_binding(catalog,trade,binding);
 SELECT * INTO STRICT bound FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id,b.revision,b.instrument_id)=(catalog,trade,head.revision,binding);
$a$),
    -- A source continues the trade's earlier binding when a running amendment carried onto it, from its first day (D481),
    -- an account the cash-out reads (the head's legal entity's), whose terms hold both that day and the day before, from a
    -- source that delivered the day before with a month-to-date cash-out. Only then does a month-to-date balance continue;
    -- a cash-out or side that starts on that day is a start, as for a term that starts mid-month (D454).
    jsonb_build_array($b$  SELECT DISTINCT o.slot,o.id obligation_id,m.delivery_from,m.delivery_to
$b$,
     $a$  SELECT DISTINCT o.slot,o.id obligation_id,m.delivery_from,m.delivery_to,EXISTS(SELECT 1 FROM trading.gas_service_continuations k
   JOIN trading.gas_service_accounts a ON(a.catalog_id,a.id)=(k.catalog_id,k.account_id)
   JOIN LATERAL(SELECT v.* FROM trading.gas_service_versions v WHERE(v.catalog_id,v.account_id)=(k.catalog_id,k.account_id)
    AND security.trading_visible(v.catalog_id,v.publication_order,v.effective_at) ORDER BY v.revision DESC LIMIT 1)v ON true
   JOIN trading.gas_delivery_obligations f ON(f.catalog_id,f.id)=(k.catalog_id,k.from_obligation_id)
   JOIN trading.gas_component_terms fp ON(fp.catalog_id,fp.instrument_id,fp.slot)=(f.catalog_id,f.instrument_id,f.slot)
   WHERE(k.catalog_id,k.obligation_id,k.effective_day)=(catalog,o.id,m.delivery_from) AND security.trading_visible(k.catalog_id,k.publication_order,k.effective_at)
    AND a.holder_role='legal_entity' AND(a.legal_entity_id,a.legal_entity_revision)=(head.legal_entity_id,head.legal_entity_revision)
    AND security.trading_visible(a.catalog_id,a.publication_order,a.effective_at)
    AND v.active AND v.valid_from<m.delivery_from AND m.delivery_from<v.valid_to
    AND fp.delivery_from<m.delivery_from AND m.delivery_from<=fp.delivery_to
    AND EXISTS(SELECT 1 FROM trading.gas_component_terms fc WHERE(fc.catalog_id,fc.instrument_id,fc.source_slot,fc.role)=(f.catalog_id,f.instrument_id,f.slot,'imbalance_cashout')
     AND fc.statement_basis='month_to_date_balance_v1')) continued
$a$),
    jsonb_build_array($b$  SELECT a.*,v.id service_version_id,v.valid_from,v.valid_to,v.active,v.evidence service_evidence
  FROM sources o JOIN trading.gas_service_accounts a ON(a.catalog_id,a.origin_obligation_id,a.trade_id)=(catalog,o.obligation_id,trade)
$b$,
     $a$  SELECT a.*,o.obligation_id linked_obligation_id,a.origin_obligation_id<>o.obligation_id carried,v.id service_version_id,v.valid_from,v.valid_to,v.active,v.evidence service_evidence
  FROM sources o JOIN trading.gas_service_accounts a ON(a.catalog_id,a.trade_id)=(catalog,trade) AND(a.origin_obligation_id=o.obligation_id OR EXISTS(
   -- An account a running amendment carried onto this binding's obligation (D481) reports this binding's days too.
   SELECT 1 FROM trading.gas_service_continuations k WHERE(k.catalog_id,k.account_id,k.obligation_id)=(catalog,a.id,o.obligation_id)
    AND security.trading_visible(k.catalog_id,k.publication_order,k.effective_at)))
$a$),
    -- The binding's own days, as valuation reads them. A continued source also reads the day before its first, which a
    -- month-to-date balance continues from.
    jsonb_build_array($b$  SELECT o.slot,o.obligation_id,o.delivery_from+n AS day FROM sources o CROSS JOIN LATERAL generate_series(0,o.delivery_to-o.delivery_from-1)n$b$,
     $a$  SELECT o.slot,o.obligation_id,o.delivery_from+n AS day,n<0 preceding FROM sources o
   CROSS JOIN LATERAL generate_series(CASE WHEN o.continued THEN -1 ELSE 0 END,o.delivery_to-o.delivery_from-1)n
  WHERE n<0 OR(bound.coverage_from IS NULL OR o.delivery_from+n>=bound.coverage_from) AND(bound.coverage_to IS NULL OR o.delivery_from+n<bound.coverage_to)$a$),
    jsonb_build_array($b$  SELECT d.slot,d.day,coalesce(jsonb_agg($b$,$a$  SELECT d.slot,d.day,d.preceding,coalesce(jsonb_agg($a$),
    -- The day before a continued source's first reads only the accounts carried onto it.
    jsonb_build_array($b$LEFT JOIN accounts a ON a.origin_obligation_id=d.obligation_id AND$b$,$a$LEFT JOIN accounts a ON a.linked_obligation_id=d.obligation_id AND(NOT d.preceding OR a.carried) AND$a$),
    jsonb_build_array($b$GROUP BY d.slot,d.day$b$,$a$GROUP BY d.slot,d.day,d.preceding$a$),
    jsonb_build_array($b$ ), slots AS(SELECT slot,jsonb_agg(jsonb_build_object('day',day,'accounts',accounts) ORDER BY day) days FROM day_accounts GROUP BY slot)
 SELECT coalesce(jsonb_agg(jsonb_build_object('slot',slot,'days',days) ORDER BY slot),'[]') INTO result FROM slots;$b$,
     $a$ ), slots AS(SELECT slot,jsonb_agg(jsonb_build_object('day',day,'accounts',accounts) ORDER BY day) FILTER(WHERE NOT preceding) days,
  (array_agg(jsonb_build_object('day',day,'accounts',accounts)) FILTER(WHERE preceding))[1] preceding FROM day_accounts GROUP BY slot
 ), transfer_months AS(
  -- A month with an accepted transfer on any of the binding's accounts, on any day of it, whichever binding governs that
  -- day: an account carried across an amendment reports one month-to-date balance for the whole month (D497).
  SELECT o.slot,jsonb_agg(DISTINCT date_trunc('month',m.day)::date) months FROM sources o
  JOIN accounts a ON a.linked_obligation_id=o.obligation_id
  JOIN trading.gas_account_movements m ON(m.catalog_id,m.account_id)=(catalog,a.id)
  JOIN trading.gas_imbalance_applications app ON(app.catalog_id,app.id)=(m.catalog_id,m.application_id)
  WHERE security.trading_visible(app.catalog_id,app.publication_order,app.effective_at) AND m.external_effective_at<=q.trading_as_of
   AND date_trunc('month',m.day) IN(SELECT date_trunc('month',d.day) FROM days d WHERE d.slot=o.slot AND NOT d.preceding)
  GROUP BY o.slot)
 SELECT coalesce(jsonb_agg(jsonb_build_object('slot',s.slot,'days',s.days,'transferMonths',coalesce(t.months,'[]'))
  ||CASE WHEN s.preceding IS NULL THEN '{}' ELSE jsonb_build_object('preceding',s.preceding) END ORDER BY s.slot),'[]') INTO result
 FROM slots s LEFT JOIN transfer_months t ON t.slot=s.slot;$a$))),
  -- A pipeline account carried across the amendment keeps the cash-out basis it reports on.
  ('trading.require_gas_running_terms(uuid,uuid,integer,uuid,date)','8ed4de4408a630fd36bce093e793af81c5b70e4ffb898297275217adc08b8292',jsonb_build_array(
    jsonb_build_array($b$ THEN RAISE EXCEPTION 'gas_amendment_charge_terms';END IF;$b$,
     $a$ THEN RAISE EXCEPTION 'gas_amendment_charge_terms';END IF;
 -- A cash-out on a physical side still running at the effective day keeps its statement basis when the stated terms carry
 -- one on that side again: the account's month-to-date balance continues across the day (D497).
 IF EXISTS(SELECT 1 FROM trading.gas_bindings(catalog,trade,head) b
  JOIN trading.gas_component_terms r ON(r.catalog_id,r.instrument_id,r.role)=(b.catalog_id,b.instrument_id,'imbalance_cashout')
  JOIN trading.gas_component_terms rp ON(rp.catalog_id,rp.instrument_id,rp.slot)=(r.catalog_id,r.instrument_id,r.source_slot)
  JOIN trading.gas_component_terms n ON(n.catalog_id,n.instrument_id,n.role,n.balance_side)=(catalog,successor,'imbalance_cashout',r.balance_side)
  JOIN trading.gas_component_terms np ON(np.catalog_id,np.instrument_id,np.slot,np.code)=(n.catalog_id,n.instrument_id,n.source_slot,rp.code)
  WHERE(b.coverage_to IS NULL OR b.coverage_to>effective) AND rp.delivery_from<effective AND effective<rp.delivery_to
   AND n.statement_basis IS DISTINCT FROM r.statement_basis)
 THEN RAISE EXCEPTION 'gas_amendment_cashout_basis';END IF;$a$))),
  -- A settlement settles one binding's days of a month. A trade with one binding names it by itself; one with several requires it.
  ('security.record_gas_cash_settlement(uuid,jsonb,timestamp with time zone)','f5b543ddf5a26e5c5fcf6112424cdaa4332adb49e60c4bc683e0c8f86936a16a',jsonb_build_array(
    jsonb_build_array($b$k NOT IN('operationId','tradeId','expectedRevision','sourceSlot','month','paidAt','currency','amount','toUs','byUs')) OR$b$,
     $a$k NOT IN('operationId','tradeId','bindingId','expectedRevision','sourceSlot','month','paidAt','currency','amount','toUs','byUs')) OR
  (body?'bindingId' AND(jsonb_typeof(body->'bindingId') IS DISTINCT FROM 'string' OR
   body->>'bindingId'!~'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$')) OR$a$),
    jsonb_build_array($b$old_allocations jsonb;same_fact boolean=true;$b$,$a$old_allocations jsonb;same_fact boolean=true;bound trading.gas_revision_bindings;$a$),
    jsonb_build_array($b$ IF head.revision IS DISTINCT FROM(body->>'expectedRevision')::integer OR head.effective_at>as_of THEN RAISE EXCEPTION 'gas_settlement_conflict';END IF;$b$,
     $a$ IF head.revision IS DISTINCT FROM(body->>'expectedRevision')::integer OR head.effective_at>as_of THEN RAISE EXCEPTION 'gas_settlement_conflict';END IF;
 SELECT * INTO bound FROM trading.gas_revision_bindings b WHERE(b.catalog_id,b.trade_id,b.revision)=(catalog,trade,head.revision)
  AND(b.instrument_id=(body->>'bindingId')::uuid OR body->>'bindingId' IS NULL AND(SELECT count(*) FROM trading.gas_bindings(catalog,trade,head.revision))=1);
 IF bound.instrument_id IS NULL THEN RAISE EXCEPTION 'gas_settlement_binding';END IF;$a$),
    jsonb_build_array($b$head.instrument_id$b$,$a$bound.instrument_id$a$,3),
    -- The month must hold some of the binding's own days; their occurrences are the binding's (D475).
    jsonb_build_array($b$IF entry.slot IS NULL OR month_start>=entry.delivery_to OR(month_start+interval '1 month')::date<=entry.delivery_from THEN$b$,
     $a$IF entry.slot IS NULL OR month_start>=entry.delivery_to OR(month_start+interval '1 month')::date<=entry.delivery_from
   OR month_start>=bound.coverage_to OR(month_start+interval '1 month')::date<=bound.coverage_from THEN$a$),
    jsonb_build_array($b$'tradeId',trade,'expectedRevision',head.revision,$b$,$a$'tradeId',trade,'bindingId',bound.instrument_id,'expectedRevision',head.revision,$a$)))
 )v(signature,hash,changes) LOOP
  definition=pg_get_functiondef(to_regprocedure(target.signature));
  IF definition IS NULL OR encode(sha256(convert_to(definition,'UTF8')),'hex')<>target.hash
  THEN RAISE EXCEPTION 'gas_cashout_binding_upgrade: unexpected %',target.signature USING ERRCODE='55000';END IF;
  FOR change IN SELECT c->>0 before_text,c->>1 after_text,coalesce((c->>2)::integer,1) occurrences FROM jsonb_array_elements(target.changes) c LOOP
   IF(length(definition)-length(replace(definition,change.before_text,'')))/length(change.before_text)<>change.occurrences
   THEN RAISE EXCEPTION 'gas_cashout_binding_upgrade: unexpected text in %',target.signature USING ERRCODE='55000';END IF;
   definition=replace(definition,change.before_text,change.after_text);
  END LOOP;
  EXECUTE definition;
 END LOOP;
END$patch$;
COMMIT;
