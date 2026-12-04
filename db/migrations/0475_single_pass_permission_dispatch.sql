-- Consolidate stacked pilot/lifecycle/vol-surface wrappers on security.has_permission(text)
-- into one single-pass request-context lookup and dispatch. Preserves exact semantics,
-- owner, SECURITY DEFINER, VOLATILE, search_path=pg_catalog and runtime ACL of the 0056,
-- 0279 and 0472 permission rules without repeating four request_contexts lookups per call.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT 1 FROM security.epoch WHERE id=true FOR UPDATE;
SELECT pg_advisory_xact_lock(730849102);

DO $guard$
DECLARE f record; p pg_proc; expected_acl aclitem[];
BEGIN
 FOR f IN SELECT * FROM (VALUES
  ('security.has_permission(text)',
   '363f7f85009df773504ec6c2e529758fae9fe45c478053a14c5d1f87d0dce70e',
   '{openetrm_security_owner=X/openetrm_security_owner,openetrm_runtime=X/openetrm_security_owner}'),
  ('security.has_permission_pre_vol_surface_sweeps(text)',
   'ff8ff578a7c3474546a677e4efa83765106ac67824a7b888f9aba6f530654f0c',
   '{openetrm_security_owner=X/openetrm_security_owner}'),
  ('security.has_permission_pre_lifecycle_jobs(text)',
   '191b3d06a9e2580500c676275daf060906f9441cbfdb599e2f463c886d301175',
   '{openetrm_security_owner=X/openetrm_security_owner}'),
  ('security.has_pre_pilot_permission(text)',
   'ba2b9b5fbaaf8eadea6a60a149bc5b04d63774721cb8b788911cd29bd41cb436',
   '{openetrm_security_owner=X/openetrm_security_owner}'),
  ('security.principal_has_permission(uuid,uuid,uuid,text,timestamp with time zone)',
   '43e35b62e3ad9ea86286250b208edf56f3dd7ddce12801f4288d75b98d7506bb',
   '{openetrm_security_owner=X/openetrm_security_owner}')
 ) v(signature, digest, acl) LOOP
  SELECT * INTO p FROM pg_proc WHERE oid=to_regprocedure(f.signature);
  expected_acl := f.acl::aclitem[];
  IF NOT FOUND
   OR encode(sha256(convert_to(pg_get_functiondef(p.oid),'UTF8')),'hex')<>f.digest
   OR p.proowner<>'openetrm_security_owner'::regrole
   OR p.proacl IS NULL
   OR NOT (p.proacl @> expected_acl AND p.proacl <@ expected_acl)
   OR NOT p.prosecdef
   OR p.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog']
   OR p.proisstrict OR p.proleakproof OR p.provolatile<>'v' OR p.proparallel<>'u'
  THEN RAISE EXCEPTION 'permission_dispatch_upgrade: unexpected helper %', f.signature; END IF;
 END LOOP;
END$guard$;

CREATE OR REPLACE FUNCTION security.has_permission(permission text) RETURNS boolean
 LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE
 ctx record;
 op text;
 d security.agent_delegations;
 checked_at timestamptz;
BEGIN
 SELECT c.id, c.actor_id, c.tenant_id, c.workspace_id, c.delegation_id, c.expires_at, c.pilot_publication,
        p.kind AS actor_kind, b.run_id AS pilot_run_id
 INTO ctx
 FROM security.request_contexts c
 JOIN security.principals p ON p.id=c.actor_id
 LEFT JOIN automation.pilot_run_contexts b ON b.context_id=c.id
 WHERE c.backend_pid=pg_backend_pid() AND c.transaction_id=pg_current_xact_id_if_assigned() AND c.runtime_login=session_user;
 IF NOT FOUND THEN RETURN false; END IF;
 IF ctx.pilot_run_id IS NOT NULL THEN
  SELECT j.operation INTO op FROM automation.runs r JOIN automation.jobs j ON j.id=r.job_id WHERE r.id=ctx.pilot_run_id;
  IF op='vol_surface_close_sweep_v1' THEN
   RETURN (automation.vol_surface_sweep_context_until(ctx.id, permission) > clock_timestamp()) IS TRUE;
  ELSIF op='lifecycle_action_v1' THEN
   RETURN (automation.lifecycle_context_until(ctx.id, permission) > clock_timestamp()) IS TRUE;
  END IF;
 END IF;
 checked_at := clock_timestamp();
 IF (ctx.expires_at > checked_at) IS NOT TRUE
  OR security.principal_has_permission(ctx.actor_id, ctx.tenant_id, ctx.workspace_id, permission, checked_at) IS NOT TRUE
 THEN RETURN false; END IF;
 IF ctx.actor_kind='agent' THEN
  SELECT * INTO d FROM security.agent_delegations WHERE id=ctx.delegation_id;
  IF (d.id IS NOT NULL AND d.agent_id=ctx.actor_id AND d.tenant_id=ctx.tenant_id AND d.workspace_id=ctx.workspace_id
   AND NOT d.revoked AND d.granted_from <= checked_at AND checked_at < d.granted_to
   AND security.principal_has_permission(d.delegator_id, ctx.tenant_id, ctx.workspace_id, permission, checked_at)
   AND security.principal_has_permission(d.delegator_id, ctx.tenant_id, ctx.workspace_id, 'CreateDelegations', checked_at)
   AND EXISTS (SELECT 1 FROM security.delegation_permissions dp WHERE dp.delegation_id=d.id AND dp.permission=$1)) IS NOT TRUE
  THEN RETURN false; END IF;
 ELSIF ctx.delegation_id IS NOT NULL THEN
  RETURN false;
 END IF;
 IF ctx.pilot_run_id IS NOT NULL THEN
  RETURN (automation.pilot_context_live(ctx.id) AND (permission NOT IN ('ImportObservations', 'PublishMarketData') OR ctx.pilot_publication)) IS TRUE;
 END IF;
 RETURN true;
END$$;

COMMIT;
