-- D496: service terms may hold a gas day their account's obligation does not deliver. A delivery operations read states
-- each visible account's balance for its day (D480); for such a day the account has no source, and the read states its
-- balance unassessed instead of refusing. Every operation still asks security.gas_service_source, which refuses the day.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
SELECT 1 FROM security.epoch FOR UPDATE;

-- The obligation's source for the day, or NULL when the obligation's binding of the head delivers nothing that day.
-- Authority over the obligation's trade is proved first, as the source itself proves it.
CREATE FUNCTION security.gas_service_day_source(catalog uuid,obligation uuid,flow_day date,as_of timestamptz) RETURNS jsonb
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
BEGIN
 PERFORM security.require_gas_operations(catalog,'read');
 IF NOT EXISTS(SELECT 1 FROM security.facility_gas_target(catalog,obligation,flow_day,as_of)) THEN RETURN NULL;END IF;
 RETURN security.gas_service_source(catalog,obligation,flow_day,as_of);
END$$;
ALTER FUNCTION security.gas_service_day_source(uuid,uuid,date,timestamptz) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.gas_service_day_source(uuid,uuid,date,timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.gas_service_day_source(uuid,uuid,date,timestamptz) TO openetrm_security_owner,openetrm_runtime;
COMMIT;
