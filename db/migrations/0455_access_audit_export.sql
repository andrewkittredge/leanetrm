-- D504: an access administrator reads the workspace's access log for an explicit period, a page at a time, to export it.
-- The log joins three records in one order: sign-in events of the workspace's members (hosted_auth_audit), administrative
-- account changes (administration_audit) and the log's own reads, each recorded when its first page is read. A sign-in
-- attempt that names no member (an unknown login) belongs to no workspace and is not in any workspace's log. Names are
-- the members' current names.
BEGIN;
SET LOCAL search_path=pg_catalog;
SET LOCAL lock_timeout='5s';
SELECT pg_advisory_xact_lock(730849102);

CREATE INDEX hosted_auth_audit_principal_at ON security.hosted_auth_audit(principal_id,at,id) WHERE principal_id IS NOT NULL;
CREATE INDEX administration_audit_recorded ON security.administration_audit(tenant_id,workspace_id,recorded_at,operation_id);
CREATE TABLE security.access_log_reads(
 id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
 tenant_id uuid NOT NULL,workspace_id uuid NOT NULL,actor_id uuid NOT NULL REFERENCES security.principals(id),
 read_at ref_data.instant NOT NULL,zone text NOT NULL,from_day date NOT NULL,to_day date NOT NULL,CHECK(from_day<to_day),
 FOREIGN KEY(tenant_id,workspace_id) REFERENCES security.workspaces(tenant_id,id)
);
CREATE INDEX access_log_reads_workspace ON security.access_log_reads(tenant_id,workspace_id,read_at,id);
ALTER TABLE security.access_log_reads OWNER TO openetrm_security_owner;
ALTER TABLE security.access_log_reads ENABLE ROW LEVEL SECURITY;
ALTER TABLE security.access_log_reads FORCE ROW LEVEL SECURITY;
CREATE POLICY owner_access ON security.access_log_reads TO openetrm_security_owner USING(true) WITH CHECK(true);
CREATE TRIGGER immutable BEFORE UPDATE OR DELETE ON security.access_log_reads FOR EACH ROW EXECUTE FUNCTION market_data.guard_knowledge_receipt();

-- Entries recorded from the start of from_day up to the start of to_day in the named time zone, at most 366 days apart,
-- after the keyset (at,source,entry) a previous page ended with, at most page_size of them. Each entry's key is unique
-- within its source, so pages neither repeat nor skip. A day starts as the usage report's days do (0075): at the earlier
-- of its midnight and the instant after the previous day's last microsecond, so a midnight that occurs twice starts the
-- day at its first occurrence.
CREATE FUNCTION security.access_audit(zone text,from_day date,to_day date,after_at timestamptz,after_source text,after_entry text,page_size integer)
RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog SET TimeZone='UTC' AS $$
DECLARE c security.request_contexts;result jsonb;from_at timestamptz;until_at timestamptz;
BEGIN
 IF NOT security.has_permission('ManageIdentities') OR NOT security.has_permission('ManageAccess') THEN
  RAISE EXCEPTION 'No administration access' USING ERRCODE='42501';
 END IF;
 IF zone IS NULL OR zone IN('localtime','posixrules','Factory') OR starts_with(zone,'posix/') OR starts_with(zone,'right/')
  OR NOT EXISTS(SELECT 1 FROM pg_timezone_names z WHERE z.name=zone) THEN RAISE EXCEPTION 'access_log_zone';END IF;
 IF from_day IS NULL OR to_day IS NULL OR NOT isfinite(from_day) OR NOT isfinite(to_day) OR from_day>=to_day OR to_day-from_day>366 THEN
  RAISE EXCEPTION 'access_log_range';
 END IF;
 IF page_size IS NULL OR page_size NOT BETWEEN 1 AND 1000
  OR(after_at IS NULL)<>(after_source IS NULL) OR(after_at IS NULL)<>(after_entry IS NULL)
  OR after_source NOT IN('access_change','log_read','sign_in') THEN
  RAISE EXCEPTION 'access_log_cursor';
 END IF;
 -- The function's SET clause restores UTC on exit; every instant it renders is UTC.
 PERFORM set_config('TimeZone',zone,true);
 from_at:=least(from_day::timestamptz,(from_day::timestamp-interval '1 microsecond')::timestamptz+interval '1 microsecond');
 until_at:=least(to_day::timestamptz,(to_day::timestamp-interval '1 microsecond')::timestamptz+interval '1 microsecond');
 PERFORM set_config('TimeZone','UTC',true);
 SELECT * INTO c FROM security.request_contexts WHERE backend_pid=pg_backend_pid() AND transaction_id=pg_current_xact_id_if_assigned() AND runtime_login=session_user;
 -- Reading the log is itself recorded, once for each period read from its start.
 IF after_at IS NULL THEN
  INSERT INTO security.access_log_reads(tenant_id,workspace_id,actor_id,read_at,zone,from_day,to_day)
  VALUES(c.tenant_id,c.workspace_id,c.actor_id,clock_timestamp(),zone,from_day,to_day);
 END IF;
 WITH entries AS(
  -- A hosted account belongs to one workspace, whatever other memberships its principal holds. A suspension's sessions
  -- end by an administrator's change, which the account changes name; the sign-in event names no one who made it.
  SELECT h.at,'sign_in'::text source,lpad(h.id::text,20,'0') entry,h.event action,h.accepted,
   m.display_name person,m.login_handle login,CASE WHEN h.event='disabled' THEN NULL ELSE m.display_name END actor,
   NULL::jsonb before_state,NULL::jsonb after_state,NULL::jsonb period
  FROM security.hosted_auth_audit h
  JOIN security.hosted_accounts ha ON ha.principal_id=h.principal_id AND(ha.tenant_id,ha.workspace_id)=(c.tenant_id,c.workspace_id)
  JOIN security.workspace_memberships m ON(m.tenant_id,m.workspace_id,m.principal_id)=(ha.tenant_id,ha.workspace_id,ha.principal_id)
  WHERE h.at>=from_at AND h.at<until_at
  UNION ALL
  SELECT a.recorded_at,'access_change',a.operation_id::text,a.request->>'action',true,
   t.display_name,t.login_handle,actor.display_name,a.before_state,a.after_state,NULL
  FROM security.administration_audit a
  JOIN security.workspace_memberships t ON(t.tenant_id,t.workspace_id,t.principal_id)=(a.tenant_id,a.workspace_id,a.target_id)
  JOIN security.workspace_memberships actor ON(actor.tenant_id,actor.workspace_id,actor.principal_id)=(a.tenant_id,a.workspace_id,a.actor_id)
  WHERE(a.tenant_id,a.workspace_id)=(c.tenant_id,c.workspace_id) AND a.recorded_at>=from_at AND a.recorded_at<until_at
  UNION ALL
  SELECT r.read_at,'log_read',lpad(r.id::text,20,'0'),'read',true,m.display_name,m.login_handle,m.display_name,NULL,NULL,
   jsonb_build_object('zone',r.zone,'from',r.from_day,'to',r.to_day)
  FROM security.access_log_reads r JOIN security.workspace_memberships m ON(m.tenant_id,m.workspace_id,m.principal_id)=(r.tenant_id,r.workspace_id,r.actor_id)
  WHERE(r.tenant_id,r.workspace_id)=(c.tenant_id,c.workspace_id) AND r.read_at>=from_at AND r.read_at<until_at
 ),page AS(
  SELECT * FROM entries e WHERE after_at IS NULL OR(e.at,e.source,e.entry)>(after_at,after_source,after_entry)
  ORDER BY e.at,e.source,e.entry LIMIT page_size+1
 ),numbered AS(SELECT p.*,row_number() OVER(ORDER BY p.at,p.source,p.entry) ordinal FROM page p)
 SELECT jsonb_build_object('zone',zone,'from',from_day,'to',to_day,'utcFrom',from_at,'utcTo',until_at,
  'entries',coalesce(jsonb_agg(jsonb_build_object('at',n.at,'source',n.source,'entry',n.entry,'action',n.action,'accepted',n.accepted,
   'person',n.person,'login',n.login,'actor',n.actor,'before',n.before_state,'after',n.after_state,'period',n.period) ORDER BY n.ordinal)
   FILTER(WHERE n.ordinal<=page_size),'[]'::jsonb),
  'next',(SELECT jsonb_build_object('at',l.at,'source',l.source,'entry',l.entry) FROM numbered l WHERE l.ordinal=page_size
   AND EXISTS(SELECT 1 FROM numbered x WHERE x.ordinal>page_size)))
 INTO result FROM numbered n;
 IF NOT security.has_permission('ManageIdentities') OR NOT security.has_permission('ManageAccess') THEN
  RAISE EXCEPTION 'Administration access expired' USING ERRCODE='42501';
 END IF;
 RETURN result;
END$$;
ALTER FUNCTION security.access_audit(text,date,date,timestamptz,text,text,integer) OWNER TO openetrm_security_owner;
REVOKE ALL ON FUNCTION security.access_audit(text,date,date,timestamptz,text,text,integer) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION security.access_audit(text,date,date,timestamptz,text,text,integer) TO openetrm_runtime;
COMMIT;
