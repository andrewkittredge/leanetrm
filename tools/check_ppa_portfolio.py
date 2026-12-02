"""Whole-book consumers cannot publish a futures/swap subset of a PPA book.

The Blotter is a report, not a whole-book consumer (D246): it lists a PPA booked under other reference or
definition versions than the selected close as a position it cannot value, and leaves it out of valuation totals.
"""

from __future__ import annotations

import json
import subprocess
import time
from collections.abc import Callable
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from typing import Any
from uuid import uuid4

from tools.assistant_context import holding
from tools.preview_client import PreviewClient
from tools.preview_fixture import futures_brokers, trade_booking

TRADES = {
    "mode": "trades",
    "bookIds": [],
    "portfolioIds": [],
    "groupBy": [],
    "measures": [],
    "pivotConvention": None,
}
MONEY_BY_BOOK = {
    **TRADES,
    "mode": "pivot",
    "groupBy": ["book"],
    "measures": ["presentValue", "executionPnl", "tradeCount"],
    "pivotConvention": "trading_blotter_money_totals_v1",
}


def check(name: str, condition: bool, detail: dict | list | None = None):
    """Asserts `condition`, reporting `detail` on failure, and prints a pass.

    Args:
        name: Check name printed on success and reported on failure.
        condition: Whether the check passed.
        detail: Values reported with a failure.
    """
    assert condition, f"{name}: {detail}"
    print("PASS", name, flush=True)


def check_blotter(
    client: PreviewClient,
    query: Callable[..., Any],
    catalog: str,
    frame: dict[str, Any],
    book: str,
    future,
    ppa,
    bundle: dict[str, Any],
):
    """The Blotter lists the other-version PPA unvalued, values the rest, and leaves the PPA out of valuation totals.

    Args:
        client: Authenticated client that reads the trading workspace.
        query: Runs SQL on the preview database and returns its text result.
        catalog: Trading catalog id.
        frame: Workspace frame whose id selects the snapshot.
        book: Id of the book holding the future and the PPA.
        future: Trade id of the future.
        ppa: Trade id of the PPA.
        bundle: PPA bundle with its definition and reference revisions.

    Returns:
        The workspace context and the view scoped to `book`.
    """
    context = {
        "snapshotId": frame["id"],
        "convention": "trading_workspace_v1",
        "knowledgeMode": "current",
    }
    scoped = {**TRADES, "bookIds": [book]}
    read = client.call(
        "trading/workspace",
        {
            "context": context,
            "view": scoped,
            "bookingCatalog": "directory",
            "summaries": [{**MONEY_BY_BOOK, "bookIds": [book]}],
        },
    )
    rows = {r["tradeId"]: r for r in read["blotter"]["holdings"]}
    check(
        "a book holding a PPA booked under other versions than the close still reads",
        set(rows) == {future, ppa},
        sorted(rows),
    )
    held = json.loads(
        query(
            f"SELECT json_build_object('bindingId',binding_id,'quantity',quantity::text,'revision',revision::text) "
            f"FROM trading.ppa_revision_bindings WHERE catalog_id='{catalog}' AND trade_id='{ppa}';"
        )
    )
    row = rows[ppa]
    check(
        "the PPA is listed as not valued, with the reason, and no value",
        row["unavailableReason"] == "other_definition_versions"
        and row["presentValue"] is None
        and row["completePv"] is None
        and row["instrumentType"] == "ppa",
        row,
    )
    check(
        "the PPA keeps its booked facts under the versions it was booked with",
        (row["bindingId"], row["quantity"], row["revision"])
        == (held["bindingId"], held["quantity"], held["revision"])
        and row["definitionRevisionId"] == bundle["definitionRevisionId"]
        and all(
            r["revision"]
            == {
                "catalogId": bundle["referenceCatalogId"],
                "revisionId": bundle["referenceRevisionId"],
            }
            for r in (row["quantitySpecification"], row["currencyReference"])
        ),
        row,
    )
    check(
        "the PPA is its own market, named by its instrument, so no other position shares its group",
        row["marketKey"] == f"ppa_instrument:{row['instrumentId']}"
        and row["marketLabel"] == f"PPA · {row['instrumentReference']}",
        row,
    )
    check(
        "the future in the same book is still valued",
        rows[future]["unavailableReason"] is None
        and rows[future]["executionPnl"] is not None,
    )
    check(
        "the read counts the PPA among the positions it leaves out",
        read["blotter"]["unvaluedPositions"] == 1,
    )
    groups = {g["instrumentType"]: g for g in read["summaries"][0]["groups"]}
    check(
        "the money totals leave the PPA out and say so, and still count its trade",
        groups["ppa"]["presentValue"] is None
        and groups["ppa"]["tradeCount"] == 1
        and groups["ppa"]["unvaluedPositions"] == 1
        and groups["future"]["unvaluedPositions"] == 0
        and groups["future"]["executionPnl"] == rows[future]["executionPnl"],
        groups,
    )
    return context, scoped


def run_checks(
    url: str,
    query: Callable[[str], Any],
    manifest: dict[str, Any],
    dotnet,
    owned_root: Path,
    environment: dict[str, str],
    psql: list[Path | str],
    database_environment: dict[str, str],
):
    """Checks whole-book consumers refuse a PPA book subset the Blotter reports.

    Args:
        url: Loopback origin of the preview API.
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview fixture manifest with the catalog, scope and PPA bundle.
        dotnet: Path of the dotnet executable that runs the check project.
        owned_root: Directory of this run's owned files, which receives the
            check input.
        environment: Environment of the check project process.
        psql: psql command for the lock-holding session.
        database_environment: Environment of the psql process.
    """
    catalog, tenant, workspace = [
        manifest[k] for k in ("catalogId", "tenantId", "workspaceId")
    ]
    book = str(uuid4())
    query(
        f"INSERT INTO trading.books VALUES('{catalog}','{book}','d0000000-0000-0000-0000-000000000001',"
        "'Synthetic complete-scope check',1,'2020-01-01T00:00:00Z');"
    )
    client = PreviewClient(url)
    client.bootstrap()
    client.call("profile", {"profile": "trader"})
    frame = next(
        f
        for f in client.call("workspace")["frames"]
        if f["at"].startswith("2020-12-15") and not f.get("ppaBundle")
    )
    context = {
        "snapshotId": frame["id"],
        "convention": "contract_lot_execution_pnl_v2",
        "knowledgeMode": "current",
    }
    contract = client.call("futures/catalog", context)["contracts"][0]
    future = client.call(
        "futures/book",
        {
            **context,
            **trade_booking(),
            **futures_brokers(trade_booking()),
            "operationId": str(uuid4()),
            "bookId": book,
            "curve": contract["curve"],
            "contractId": contract["id"],
            "definitionRevisionId": contract["definitionRevisionId"],
            "lots": "1",
            "executionPrice": "2.9",
        },
    )

    def runtime(sql: str):
        token = query(
            "SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
            f"'https://preview.invalid','trader','human_interactive','{tenant}','{workspace}',NULL,'preview_runtime',120);"
        )
        return (
            "BEGIN;SET LOCAL SESSION AUTHORIZATION preview_runtime;"
            + f"SELECT security.use_context('{token}');"
            + sql
            + "COMMIT;"
        )

    def capture():
        identity = query(
            runtime(
                f"SELECT security.resolve_operation_context('{catalog}','{frame['at'][:10]}',NULL);"
            )
        )
        from tools.native_read_transport import captured_context

        return captured_context(query, identity)

    before = capture()
    from tools.ppa_demo_terms import profile_terms

    bundle = manifest["ppaR3"]["bundle"]
    other = next(
        f
        for f in client.call("ppa/frames")
        if f.get("ppaBundle") == bundle and f["at"] == frame["at"]
    )
    terms = profile_terms(manifest)
    terms.update(bundle)
    terms["delivery"].update({"from": "2020-12-01", "to": "2021-01-01"})
    payload = {
        "operationId": str(uuid4()),
        "snapshotId": other["id"],
        "tradeId": None,
        "expectedRevision": None,
        "bookId": book,
        "boundaryAt": None,
        "coverageFrom": "2020-12-19T05:00:00Z",
        "coverageTo": "2020-12-19T06:00:00Z",
        "quantity": "80",
        "reason": "Synthetic whole-book refusal check",
        "memo": "",
        "booking": trade_booking(),
        "terms": terms,
    }
    ppa = client.call("ppa/book", payload)["tradeId"]
    fixture = Path(owned_root) / "ppa-portfolio.json"
    fixture.write_text(
        json.dumps(
            {
                "frame": frame,
                "bookId": book,
                "futureTradeId": future["tradeId"],
                "before": before,
                "after": capture(),
            }
        )
    )

    def managed(mode: str):
        subprocess.run(
            [
                str(dotnet),
                "run",
                "--project",
                "tests/OpenEtrm.Api.Checks",
                "--",
                mode,
                str(fixture),
            ],
            cwd=Path(__file__).resolve().parents[1],
            env=environment,
            check=True,
            timeout=90,
        )

    managed("--ppa-portfolio")
    context, scoped = check_blotter(
        client,
        query,
        catalog,
        frame,
        book,
        future["tradeId"],
        ppa,
        manifest["ppaR3"]["bundle"],
    )
    reference = manifest["ppaR3"]["bundle"]["referenceCatalogId"]
    where = f"catalog_id='{reference}' AND tenant_id='{tenant}' AND workspace_id='{workspace}'"
    saved = query(
        f"SELECT row_to_json(s) FROM security.reference_catalog_scopes s WHERE {where};"
    )
    assert saved
    try:
        query(f"DELETE FROM security.reference_catalog_scopes WHERE {where};")
        managed("--ppa-portfolio-denied")
        denied = client.call(
            "trading/workspace",
            {"context": context, "view": scoped, "bookingCatalog": "directory"},
            expected=403,
        )
        check(
            "without access to the PPA's reference catalog the Blotter read is refused, not shown without it",
            denied["code"] == "access_denied",
            denied,
        )
    finally:
        encoded_scope = saved.replace("'", "''")
        query(
            "INSERT INTO security.reference_catalog_scopes SELECT(json_populate_record(NULL::security.reference_catalog_scopes,"
            f"'{encoded_scope}'::json)).*;"
        )

    check_publication_reference(
        client, context, scoped, reference, manifest, query, psql, database_environment
    )


def check_publication_reference(
    client: PreviewClient,
    context,
    view,
    reference: str,
    manifest: dict[str, Any],
    query: Callable[..., Any],
    psql: list[Path | str],
    environment: dict[str, str],
):
    """A listed, unvalued PPA still owns its exact non-root reference authority.

    Args:
        client: Authenticated client that reads and streams the workspace.
        context: Workspace context of the reads.
        view: Blotter view scoped to the PPA book.
        reference: Non-root reference catalog id of the PPA bundle.
        manifest: Preview fixture manifest with the root catalog and scope.
        query: Runs SQL on the preview database and returns its text result.
        psql: psql command for the lock-holding session.
        environment: Environment of the psql process.

    Raises:
        AssertionError: When a gated read does not reach its expected wait in
            time.
    """
    assert reference != manifest["referenceCatalogId"]
    where = f"catalog_id='{reference}' AND tenant_id='{manifest['tenantId']}' AND workspace_id='{manifest['workspaceId']}'"
    saved = query(
        f"SELECT row_to_json(s) FROM security.reference_catalog_scopes s WHERE {where};"
    )
    assert saved
    request = {
        "context": context,
        "view": view,
        "bookingCatalog": "directory",
        "summaries": [],
        "progressive": True,
    }

    def until(predicate: Callable[..., Any], message: str):
        end = time.monotonic() + 10
        while time.monotonic() < end:
            if predicate():
                return
            time.sleep(0.02)
        raise AssertionError(message)

    def waiting(table: str):
        return query(
            f"SELECT a.pid FROM pg_locks l JOIN pg_stat_activity a USING(pid) WHERE a.usename='preview_runtime' AND l.relation='{table}'::regclass AND NOT l.granted;"
        )

    for streamed in (False, True):
        try:
            with ThreadPoolExecutor(max_workers=3) as pool:
                tasks = {}

                def gated():
                    def pricing():
                        if streamed:
                            tasks["read"] = pool.submit(
                                lambda: list(
                                    client.stream(
                                        "trading/workspace/stream",
                                        {
                                            k: v
                                            for k, v in request.items()
                                            if k != "progressive"
                                        },
                                    )
                                )
                            )
                        else:
                            tasks["read"] = pool.submit(
                                client.call, "trading/workspace", request, expected=403
                            )
                        until(
                            lambda: bool(waiting("trading.trade_revisions")),
                            "The owned read did not reach pricing",
                        )
                        pid = waiting("trading.trade_revisions")
                        assert pid and "\n" not in pid
                        tasks["gate"] = pool.submit(client.call, "table-views/blotter")
                        until(
                            lambda: bool(waiting("presentation.table_views")),
                            "The preferences read did not take the same session gate",
                        )
                        return int(pid)

                    pid = holding(
                        psql,
                        environment,
                        "LOCK TABLE trading.trade_revisions IN ACCESS EXCLUSIVE MODE",
                        pricing,
                    )
                    until(
                        lambda: (
                            query(
                                f"SELECT count(*) FROM pg_stat_activity WHERE pid={pid} AND xact_start IS NOT NULL;"
                            )
                            == "0"
                        ),
                        "Calculation did not commit before the publication gate wait",
                    )
                    assert not tasks["read"].done(), (
                        "The result escaped before the controlled publication wait"
                    )
                    marker = "synthetic_publication_revoke_" + uuid4().hex
                    tasks["revoke"] = pool.submit(
                        query,
                        f"/* {marker} */ DELETE FROM security.reference_catalog_scopes WHERE {where};",
                    )
                    # The preferences transaction holds the epoch. Queue the
                    # withdrawal before releasing it, ahead of the publisher.
                    until(
                        lambda: (
                            query(
                                f"SELECT count(*) FROM pg_stat_activity WHERE pid<>pg_backend_pid() AND query LIKE '/* {marker} */%' AND wait_event_type='Lock';"
                            )
                            == "1"
                        ),
                        "Reference withdrawal did not wait behind the owned gate transaction",
                    )

                holding(
                    psql,
                    environment,
                    "LOCK TABLE presentation.table_views IN ACCESS EXCLUSIVE MODE",
                    gated,
                )
                tasks["revoke"].result(timeout=10)
                tasks["gate"].result(timeout=10)
                refused = tasks["read"].result(timeout=10)
                assert (
                    query(
                        f"SELECT count(*) FROM security.reference_catalog_scopes WHERE {where};"
                    )
                    == "0"
                )
                assert (
                    query(
                        f"SELECT count(*) FROM security.reference_catalog_scopes WHERE catalog_id='{manifest['referenceCatalogId']}';"
                    )
                    != "0"
                )
                if streamed:
                    assert refused[0]["type"] == "start" and any(
                        frame["type"] == "rows" for frame in refused
                    )
                    assert (
                        refused[-1]["type"] == "error"
                        and refused[-1]["code"] == "access_denied"
                        and all(frame["type"] != "complete" for frame in refused)
                    ), refused
                else:
                    assert refused["code"] == "access_denied" and set(refused) == {
                        "code",
                        "message",
                    }, refused
        finally:
            if (
                query(
                    f"SELECT count(*) FROM security.reference_catalog_scopes WHERE {where};"
                )
                == "0"
            ):
                encoded = saved.replace("'", "''")
                query(
                    "INSERT INTO security.reference_catalog_scopes SELECT(json_populate_record(NULL::security.reference_catalog_scopes,"
                    + f"'{encoded}'::json)).*;"
                )
    check(
        "stream and progressive publication recheck the unvalued PPA reference after the final gate wait",
        True,
    )
