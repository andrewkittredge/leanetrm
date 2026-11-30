-- D498: service terms may hold a gas day that the side of their account's obligation does not deliver. A delivery
-- operations read states each visible account's balance for its day (D480); for such a day the account has no source,
-- and the read states its balance unassessed instead of refusing. Every operation still asks security.gas_service_source,
-- which refuses the day, and any other missing source still refuses the read.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

-- NULL only when the obligation's binding of the visible head governs the day and its published side schedule states no
-- quantity for it. Otherwise the obligation's source, refused as security.gas_service_source refuses it. Authority over
-- the obligation's trade is proved before the schedule is disclosed, as the source proves it.
CREATE FUNCTION security.gas_service_day_source(catalog uuid,obligation uuid,flow_day date,as_of timestamptz) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 PERFORM security.require_gas_operations(catalog,'read');
 PERFORM security.require_gas_quantity_trade(catalog,o.trade_id,false) FROM trading.gas_delivery_obligations o WHERE(o.catalog_id,o.id)=(catalog,obligation);
 IF flow_day IS NOT NULL AND EXISTS(SELECT 1 FROM trading.gas_delivery_obligations o
   JOIN LATERAL(SELECT r.revision,r.effective_at,r.publication_order FROM trading.gas_trade_revisions r WHERE(r.catalog_id,r.trade_id)=(o.catalog_id,o.trade_id)
    AND(security.current_write_context() OR security.trading_visible(r.catalog_id,r.publication_order,r.effective_at)) ORDER BY r.revision DESC LIMIT 1)h ON true
   JOIN trading.gas_revision_bindings b ON(b.catalog_id,b.trade_id,b.revision,b.instrument_id)=(o.catalog_id,o.trade_id,h.revision,o.instrument_id)
   JOIN trading.instrument_side_schedules s ON(s.catalog_id,s.instrument_id,s.slot)=(o.catalog_id,o.instrument_id,o.slot)
   JOIN trading.side_schedule_publications p ON(p.catalog_id,p.schedule_id)=(s.catalog_id,s.schedule_id)
   WHERE(o.catalog_id,o.id)=(catalog,obligation) AND h.effective_at<=as_of
    AND EXISTS(SELECT 1 FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(o.catalog_id,h.publication_order))
    AND(b.coverage_from IS NULL OR flow_day>=b.coverage_from) AND(b.coverage_to IS NULL OR flow_day<b.coverage_to)
    AND p.effective_at<=as_of AND(security.current_write_context() OR security.trading_visible(p.catalog_id,p.publication_order,p.effective_at))
    AND EXISTS(SELECT 1 FROM trading.knowledge_receipts k WHERE(k.catalog_id,k.publication_order)=(p.catalog_id,p.publication_order))
    AND NOT EXISTS(SELECT 1 FROM trading.side_schedule_roots root
     JOIN trading.side_schedule_rows q ON(q.catalog_id,q.schedule_id,q.ordinal)=(root.catalog_id,root.schedule_id,root.row_ordinal)
     JOIN trading.side_schedule_grids g ON(g.catalog_id,g.schedule_id,g.ordinal)=(q.catalog_id,q.schedule_id,q.grid_ordinal)
     WHERE(root.catalog_id,root.schedule_id,root.measure)=(s.catalog_id,s.schedule_id,'schedule_quantity') AND flow_day-date '0001-01-01'=ANY(g.operating_days)))
 THEN RETURN NULL;END IF;
 RETURN security.gas_service_source(catalog,obligation,flow_day,as_of);
END$$;
ALTER FUNCTION security.gas_service_day_source(uuid,uuid,date,timestamptz) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.gas_service_day_source(uuid,uuid,date,timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.gas_service_day_source(uuid,uuid,date,timestamptz) TO openetrm_security_owner,openetrm_runtime;
COMMIT;
