-- D505: an access administrator confirms the workspace's current access. A review records exactly the accounts, their
-- workspace access and roles that the reviewer saw, with the reviewer, the instant and an optional note. A review is
-- refused when access changed since the reviewer read it, so a confirmation never covers access the reviewer did not
-- see. Each review carries the request identity that recorded it (D238): the same request returns its first review.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);

CREATE TABLE security.access_reviews(
 tenant_id uuid NOT NULL,workspace_id uuid NOT NULL,operation_id uuid NOT NULL,
 reviewer_id uuid NOT NULL REFERENCES security.principals(id),reviewed_at ref_data.instant NOT NULL,
 note text NOT NULL CHECK(length(note)<=500),request jsonb NOT NULL,members jsonb NOT NULL CHECK(jsonb_typeof(members)='array'),
 PRIMARY KEY(tenant_id,workspace_id,operation_id),FOREIGN KEY(tenant_id,workspace_id) REFERENCES security.workspaces(tenant_id,id)
);
CREATE INDEX access_reviews_recorded ON security.access_reviews(tenant_id,workspace_id,reviewed_at,operation_id);
ALTER TABLE security.access_reviews OWNER TO openetrm_security_owner;
ALTER TABLE security.access_reviews ENABLE ROW LEVEL SECURITY;
ALTER TABLE security.access_reviews FORCE ROW LEVEL SECURITY;
CREATE POLICY owner_access ON security.access_reviews TO openetrm_security_owner USING(true) WITH CHECK(true);
CREATE TRIGGER immutable BEFORE UPDATE OR DELETE ON security.access_reviews FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt();

-- The workspace's members as the administration directory lists them, in its order.
CREATE FUNCTION security.access_review_members(tenant uuid,workspace uuid) RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT coalesce(jsonb_agg(security.member_description(m.tenant_id,m.workspace_id,m.principal_id) ORDER BY m.display_name,m.principal_id),'[]'::jsonb)
 FROM security.workspace_memberships m WHERE(m.tenant_id,m.workspace_id)=(tenant,workspace);
$$;
ALTER FUNCTION security.access_review_members(uuid,uuid) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.access_review_members(uuid,uuid) FROM PUBLIC;

CREATE FUNCTION security.access_review_description(r security.access_reviews,full_members boolean) RETURNS jsonb LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog AS $$
 SELECT jsonb_build_object('id',r.operation_id,'at',r.reviewed_at,'note',r.note,'accounts',jsonb_array_length(r.members),
  'reviewer',(SELECT m.display_name FROM security.workspace_memberships m WHERE(m.tenant_id,m.workspace_id,m.principal_id)=(r.tenant_id,r.workspace_id,r.reviewer_id)),
  'reviewerLogin',(SELECT m.login_handle FROM security.workspace_memberships m WHERE(m.tenant_id,m.workspace_id,m.principal_id)=(r.tenant_id,r.workspace_id,r.reviewer_id)))
  ||CASE WHEN full_members THEN jsonb_build_object('members',r.members) ELSE '{}'::jsonb END;
$$;
ALTER FUNCTION security.access_review_description(security.access_reviews,boolean) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.access_review_description(security.access_reviews,boolean) FROM PUBLIC;

-- Records a review of the members the request names, which must be the workspace's current members exactly.
CREATE FUNCTION security.record_access_review(request jsonb) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE c security.request_contexts;previous security.access_reviews;recorded security.access_reviews;operation uuid;note text;current_members jsonb;
BEGIN
 IF NOT security.has_permission('ManageIdentities') OR NOT security.has_permission('ManageAccess') THEN
  RAISE EXCEPTION 'No administration access' USING ERRCODE='42501';
 END IF;
 SELECT * INTO c FROM security.request_contexts WHERE backend_pid=pg_backend_pid() AND transaction_id=pg_current_xact_id_if_assigned() AND runtime_login=session_user AND administration;
 IF NOT FOUND OR c.market_context_id IS NOT NULL THEN RAISE EXCEPTION 'Exclusive current administration context required' USING ERRCODE='42501';END IF;
 IF jsonb_typeof(request) IS DISTINCT FROM 'object' OR jsonb_typeof(request->'operationId') IS DISTINCT FROM 'string' THEN RAISE EXCEPTION 'access_review_input';END IF;
 BEGIN operation:=(request->>'operationId')::uuid;EXCEPTION WHEN invalid_text_representation THEN RAISE EXCEPTION 'access_review_input';END;
 SELECT * INTO previous FROM security.access_reviews WHERE(tenant_id,workspace_id,operation_id)=(c.tenant_id,c.workspace_id,operation);
 IF FOUND THEN
  IF previous.reviewer_id<>c.actor_id OR previous.request<>request THEN RAISE EXCEPTION 'access_review_conflict';END IF;
  RETURN security.access_review_description(previous,true);
 END IF;
 note:=request->>'note';
 IF operation='00000000-0000-0000-0000-000000000000'::uuid OR(SELECT count(*) FROM jsonb_object_keys(request))<>3
  OR jsonb_typeof(request->'note') IS DISTINCT FROM 'string' OR length(note)>500 OR NOT assistant.is_plain_text(note)
  OR jsonb_typeof(request->'members') IS DISTINCT FROM 'array' THEN
  RAISE EXCEPTION 'access_review_input';
 END IF;
 current_members:=security.access_review_members(c.tenant_id,c.workspace_id);
 IF request->'members'<>current_members THEN RAISE EXCEPTION 'access_review_stale';END IF;
 INSERT INTO security.access_reviews VALUES(c.tenant_id,c.workspace_id,operation,c.actor_id,clock_timestamp(),note,request,current_members)
 RETURNING * INTO recorded;
 IF NOT security.has_permission('ManageIdentities') OR NOT security.has_permission('ManageAccess') THEN
  RAISE EXCEPTION 'Administration access expired' USING ERRCODE='42501';
 END IF;
 RETURN security.access_review_description(recorded,true);
END$$;
ALTER FUNCTION security.record_access_review(jsonb) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.record_access_review(jsonb) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.record_access_review(jsonb) TO openetrm_runtime;

-- The workspace's reviews, latest first, or one review with the members it confirmed.
CREATE FUNCTION security.access_reviews(review uuid) RETURNS jsonb LANGUAGE plpgsql STABLE SECURITY DEFINER SET search_path=pg_catalog AS $$
DECLARE c security.request_contexts;result jsonb;
BEGIN
 IF NOT security.has_permission('ManageIdentities') OR NOT security.has_permission('ManageAccess') THEN
  RAISE EXCEPTION 'No administration access' USING ERRCODE='42501';
 END IF;
 SELECT * INTO c FROM security.request_contexts WHERE backend_pid=pg_backend_pid() AND transaction_id=pg_current_xact_id_if_assigned() AND runtime_login=session_user;
 IF review IS NULL THEN
  SELECT jsonb_build_object('reviews',coalesce(jsonb_agg(security.access_review_description(r,false) ORDER BY r.reviewed_at DESC,r.operation_id),'[]'::jsonb))
  INTO result FROM(SELECT * FROM security.access_reviews r WHERE(r.tenant_id,r.workspace_id)=(c.tenant_id,c.workspace_id)
   ORDER BY r.reviewed_at DESC,r.operation_id LIMIT 100)r;
 ELSE
  SELECT security.access_review_description(r,true) INTO result FROM security.access_reviews r
  WHERE(r.tenant_id,r.workspace_id,r.operation_id)=(c.tenant_id,c.workspace_id,review);
  IF result IS NULL THEN RAISE EXCEPTION 'access_review_not_found';END IF;
 END IF;
 IF NOT security.has_permission('ManageIdentities') OR NOT security.has_permission('ManageAccess') THEN
  RAISE EXCEPTION 'Administration access expired' USING ERRCODE='42501';
 END IF;
 RETURN result;
END$$;
ALTER FUNCTION security.access_reviews(uuid) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.access_reviews(uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.access_reviews(uuid) TO openetrm_runtime;
COMMIT;
