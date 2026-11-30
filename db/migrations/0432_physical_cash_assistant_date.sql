-- Physical cash questions use the explicitly read operating date, without a pricing frame.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);
DO $guard$DECLARE helper pg_proc;source text;BEGIN
 SELECT * INTO STRICT helper FROM pg_proc WHERE oid='assistant.pin_turn(uuid,bytea,date,jsonb)'::regprocedure;
 IF md5(helper.prosrc)<>'87e2130f74227328b986c436821c013b' OR pg_get_userbyid(helper.proowner)<>'openetrm_security_owner' OR NOT helper.prosecdef
 OR helper.proisstrict OR helper.proleakproof OR helper.proparallel<>'u' OR helper.provolatile<>'v'
 OR helper.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog']
 OR (SELECT array_agg(a::text ORDER BY a::text) FROM unnest(helper.proacl) a) IS DISTINCT FROM
 ARRAY['openetrm_runtime=X/openetrm_security_owner','openetrm_security_owner=X/openetrm_security_owner']
 THEN RAISE EXCEPTION 'physical_cash_assistant_upgrade: unexpected helper %','assistant.pin_turn(uuid,bytea,date,jsonb)';END IF;
 source=pg_get_functiondef(helper.oid);
 source=replace(source,$old$t.page_report->>'page' IS DISTINCT FROM 'facility_quantities'$old$,
 $new$coalesce(t.page_report->>'page','') NOT IN('facility_quantities','physical_operations')$new$);
 EXECUTE source;
END$guard$;
COMMIT;
