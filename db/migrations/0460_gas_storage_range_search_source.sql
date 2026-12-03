-- Admit the explicit gas_storage_inventory_range_search_v2 proposal source on
-- saved gas storage plans alongside supplied and the original lattice search.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT 1 FROM security.epoch WHERE id=true FOR UPDATE;
SELECT pg_advisory_xact_lock(730849102);

ALTER TABLE trading.gas_storage_plans
 DROP CONSTRAINT gas_storage_plans_source_check,
 ADD CONSTRAINT gas_storage_plans_source_check
  CHECK(source IN('supplied','gas_storage_inventory_lattice_search_v1','gas_storage_inventory_range_search_v2'));

DO $migration$
DECLARE
 writer pg_proc;
 definition text;
 old_body text := $before$  OR source->>'kind' NOT IN('supplied','gas_storage_inventory_lattice_search_v1')$before$;
 new_body text := $after$  OR source->>'kind' NOT IN('supplied','gas_storage_inventory_lattice_search_v1','gas_storage_inventory_range_search_v2')$after$;
BEGIN
 SELECT * INTO STRICT writer FROM pg_proc WHERE oid='security.record_gas_storage_plan(uuid,jsonb,timestamptz)'::regprocedure;
 IF md5(writer.prosrc)<>'28de8ec50c65613ccdb774a69aea166b' OR writer.proowner<>'openetrm_security_owner'::regrole
  OR NOT writer.prosecdef OR writer.provolatile<>'v' OR writer.proisstrict OR writer.proleakproof
  OR writer.proparallel<>'u' OR writer.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog']
  OR (SELECT array_agg(a::text ORDER BY a::text) FROM unnest(coalesce(writer.proacl,acldefault('f',writer.proowner))) a)
     IS DISTINCT FROM ARRAY['openetrm_runtime=X/openetrm_security_owner','openetrm_security_owner=X/openetrm_security_owner']
 THEN RAISE EXCEPTION 'gas_storage_plan_writer_predecessor';END IF;
 definition=pg_get_functiondef(writer.oid);
 IF (length(definition)-length(replace(definition,old_body,'')))<>length(old_body)
 THEN RAISE EXCEPTION 'gas_storage_plan_writer_body';END IF;
 EXECUTE replace(definition,old_body,new_body);
END$migration$;
COMMIT;
