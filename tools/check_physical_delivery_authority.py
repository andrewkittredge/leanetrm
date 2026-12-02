"""Exact delivery-source authority must survive the later unit-label read."""

from __future__ import annotations

import time
from collections.abc import Callable
from concurrent.futures import ThreadPoolExecutor
from typing import TYPE_CHECKING, Any
from uuid import uuid4

if TYPE_CHECKING:
    from tools.preview_client import PreviewClient

# An authorized request locks the security epoch, then the tables it reads. A change that alters both takes them in
# that order too; taking units first deadlocks with any request in progress, such as an open page's.
EPOCH_FIRST = "BEGIN;SELECT 1 FROM security.epoch WHERE id=true FOR UPDATE;"


def change_beside_reader(query: Callable[..., Any], change: str):
    """Commits `change`, which alters reads of ref_data.units, while a reader is mid-request.

    Like every authorized request, the reader holds the security epoch; it reads units only once the change waits
    for it. The change must let that reader finish rather than deadlock with it.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        change: SQL that changes the unit reads and commits.

    Raises:
        AssertionError: When the reader finishes before the change runs.
    """
    application = "delivery_unit_reader_" + uuid4().hex
    changer = application + "_change"
    with ThreadPoolExecutor(max_workers=1) as pool:
        reader = pool.submit(
            query,
            f"SET application_name='{application}';BEGIN;SELECT 1 FROM security.epoch WHERE id=true FOR SHARE;"
            "DO $wait$DECLARE until_at timestamptz=clock_timestamp()+interval '10 seconds';BEGIN LOOP PERFORM pg_stat_clear_snapshot();"
            f"EXIT WHEN EXISTS(SELECT 1 FROM pg_stat_activity WHERE application_name='{changer}' AND pg_backend_pid()=ANY(pg_blocking_pids(pid)));"
            "IF clock_timestamp()>=until_at THEN RAISE EXCEPTION 'The change never waited for the reader';END IF;"
            "PERFORM pg_sleep(.01);END LOOP;END$wait$;SELECT count(*) FROM ref_data.units;COMMIT;",
        )
        until = time.monotonic() + 5
        while (
            query(
                f"SELECT count(*) FROM pg_stat_activity WHERE application_name='{application}' AND query LIKE '%$wait$%';"
            )
            != "1"
        ):
            if reader.done():
                reader.result()
                raise AssertionError("The reader finished before the change")
            assert time.monotonic() < until, "The reader did not start"
            time.sleep(0.02)
        query(f"SET application_name='{changer}';{change}")
        # Longer than the reader's own wait, so that its refusal is the failure reported.
        reader.result(timeout=15)


def check(
    client: PreviewClient,
    path: str,
    body: dict[str, Any],
    query: Callable[[Any], Any],
    manifest: dict[str, Any],
):
    """Checks that `ReadMarketData` expiring in the unit-label wait refuses.

    Args:
        client: Trader session whose request must be refused.
        path: API route of the request.
        body: Request body.
        query: Runs SQL on the preview database and returns its text output.
        manifest: Preview manifest naming the tenant and workspace of the
            expiring grant.
    """
    principal = query(
        "SELECT principal_id FROM security.identity_bindings WHERE issuer='https://preview.invalid' AND subject='trader';"
    )
    saved = query(
        f"SELECT jsonb_agg(to_jsonb(p)) FROM security.role_permissions p WHERE permission='ReadMarketData' AND role_id IN(SELECT role_id FROM security.role_grants WHERE principal_id='{principal}');"
    )
    role, grant = str(uuid4()), str(uuid4())
    key = 740822103
    try:
        change_beside_reader(
            query,
            f"""{EPOCH_FIRST}
        CREATE SEQUENCE security.delivery_unit_signal;
        CREATE FUNCTION security.delivery_unit_gate() RETURNS boolean LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $gate$
        BEGIN
          IF strpos(current_query(),'json_build_object(''code'',q.code,''unit'',u.symbol)')>0 THEN
            PERFORM nextval('security.delivery_unit_signal');
            PERFORM pg_advisory_xact_lock({key});
          END IF;
          RETURN true;
        END $gate$;
        CREATE POLICY delivery_unit_gate ON ref_data.units AS RESTRICTIVE FOR SELECT TO openetrm_runtime USING(security.delivery_unit_gate());
        INSERT INTO security.roles VALUES('{role}','delivery_expiry_{role}','Synthetic delivery source expiry');
        DELETE FROM security.role_permissions WHERE permission='ReadMarketData' AND role_id IN(SELECT role_id FROM security.role_grants WHERE principal_id='{principal}');
        INSERT INTO security.role_permissions VALUES('{role}','ReadMarketData');
        INSERT INTO security.role_grants VALUES('{grant}','{principal}','{role}','{manifest["tenantId"]}','{manifest["workspaceId"]}',clock_timestamp()-interval '1 day',clock_timestamp()+interval '2 seconds',false);
        COMMIT;""",
        )
        with ThreadPoolExecutor(max_workers=2) as pool:
            holder = pool.submit(
                query,
                f"BEGIN;SELECT pg_advisory_xact_lock({key});SELECT pg_sleep(3);COMMIT;",
            )
            until = time.monotonic() + 2
            while (
                query(
                    f"SELECT count(*) FROM pg_locks WHERE locktype='advisory' AND objid={key} AND granted;"
                )
                != "1"
            ):
                assert time.monotonic() < until
                time.sleep(0.02)
            waiter = pool.submit(client.call, path, body, expected=403)
            until = time.monotonic() + 2
            while (
                query(
                    f"SELECT count(*) FROM pg_locks l JOIN pg_stat_activity a USING(pid) WHERE l.locktype='advisory' AND l.objid={key} AND NOT l.granted AND strpos(a.query,'json_build_object(''code'',q.code,''unit'',u.symbol)')>0;"
                )
                != "1"
            ):
                assert time.monotonic() < until and not waiter.done(), (
                    "Did not observe the new unit-label query wait after program admission"
                )
                time.sleep(0.02)
            assert query("SELECT is_called FROM security.delivery_unit_signal;") == "t"
            assert (
                query(
                    f"SELECT granted_to>clock_timestamp() FROM security.role_grants WHERE id='{grant}';"
                )
                == "t"
            ), "Authority must still be valid when the exact wait is observed"
            holder.result(timeout=5)
            waiter.result(timeout=5)
    finally:
        encoded = saved.replace("'", "''")
        query(f"""{EPOCH_FIRST}
        DROP POLICY IF EXISTS delivery_unit_gate ON ref_data.units;
        DROP FUNCTION IF EXISTS security.delivery_unit_gate();DROP SEQUENCE IF EXISTS security.delivery_unit_signal;
        DELETE FROM security.role_grants WHERE id='{grant}';DELETE FROM security.role_permissions WHERE role_id='{role}';DELETE FROM security.roles WHERE id='{role}';
        INSERT INTO security.role_permissions SELECT * FROM jsonb_populate_recordset(NULL::security.role_permissions,'{encoded}'::jsonb) ON CONFLICT DO NOTHING;
        COMMIT;""")
    print(
        "PASS physical delivery authority: ReadMarketData expires during the observed post-program unit-label wait; exact source publication refused",
        flush=True,
    )
