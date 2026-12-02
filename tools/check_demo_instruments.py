"""Independent mixed-instrument acceptance in an owned disposable preview."""

from collections.abc import Callable
from fractions import Fraction
from pathlib import Path
from typing import Any
from uuid import uuid4

from tools.preview_client import PreviewClient
from tools.seed_demo_instruments import seed_heat_rates, seed_ppas
from tools.seed_preview_positions import BOOKS
from tools.seed_preview_ppa import seed_ppa


def run_checks(
    url: str,
    manifest: dict[str, Any],
    query: Callable[[str], Any],
    *,
    run_worker: Callable[..., Any],
    owned_root: Path,
    run_id: str,
    psql: list[Path | str],
    environment: dict[str, str],
):
    """Checks mixed PPA and heat-rate bindings in blotter, risk and worker.

    Args:
        url: Base URL of the owned preview API.
        manifest: Synthetic fixture manifest naming the seeded ids.
        query: Runs SQL on the preview database and returns its text output.
        run_worker: Runs one risk worker pass over the queued jobs.
        owned_root: Root directory of the owned preview, holding its owner marker and API log.
        run_id: Preview run id the owner marker must hold.
        psql: psql command line for the owned database.
        environment: Process environment for the psql sessions.
    """
    seed_ppa(url, manifest)
    c = PreviewClient(url)
    c.bootstrap()
    c.call("profile", {"profile": "trader"})
    ppas = seed_ppas(c, manifest)
    assert len(ppas) == 5 and seed_ppas(c, manifest) == ppas
    frame = next(
        f
        for f in c.call("workspace")["frames"]
        if f["at"].startswith("2020-12-18T16:00:00")
    )
    context = {
        "snapshotId": frame["id"],
        "convention": "trading_workspace_v1",
        "knowledgeMode": "current",
    }
    view = {
        "mode": "trades",
        "bookIds": [BOOKS[1]],
        "portfolioIds": [],
        "groupBy": [],
        "measures": [],
        "pivotConvention": None,
        "priceNumericalPolicy": None,
    }
    only = c.call(
        "trading/workspace",
        {
            "context": context,
            "view": view,
            "bookingCatalog": "directory",
            "summaries": [],
        },
    )
    assert len(only["blotter"]["holdings"]) == 5 and all(
        r["instrumentType"] == "ppa" for r in only["blotter"]["holdings"]
    )
    print(
        "PASS PPA-only directory cannot take the empty futures/swap shortcut",
        flush=True,
    )
    original_context = {
        **context,
        "knowledgeMode": "retained",
        "contextId": only["catalog"]["context"]["contextId"],
    }
    from tools.seed_preview_positions import seed_positions
    from tools.seed_preview_swaps import seed_swaps

    seed_positions(url, run_id, owned_root)
    seed_swaps(url, run_id, owned_root)
    heat = seed_heat_rates(c)
    assert len(heat) == 8 and seed_heat_rates(c) == heat
    workspace = c.call(
        "trading/workspace",
        {
            "context": context,
            "view": view,
            "bookingCatalog": "directory",
            "summaries": [],
        },
    )
    rows = workspace["blotter"]["holdings"]
    assert len(rows) == 33 and {r["instrumentType"] for r in rows} == {
        "future",
        "financial_swap",
        "heat_rate",
        "ppa",
    }
    print(
        "PASS all eight heat-rate and five PPA bindings appear in the shared blotter",
        flush=True,
    )
    from tools.check_blotter_stream import run_checks as check_stream

    check_stream(
        c,
        context,
        view,
        rows,
        original_context,
        query,
        psql,
        environment,
        Path(owned_root) / "app.log",
    )
    from tools.check_position_facts import run_checks as check_facts

    check_facts(c, context, view, rows, query, psql, environment, owned_root)
    from tools.check_position_details import run_checks as check_details

    c.select_inputs(only["catalog"]["context"])
    check_details(c, context, view, rows, query, original_context, owned_root)
    assert all(
        (r["executionPnl"] if r["instrumentType"] == "future" else r["presentValue"])
        is not None
        for r in rows
    )
    ppa_rows = [r for r in rows if r["instrumentType"] == "ppa"]
    assert all(
        r["measure"] == "ppa_value_excluding_overdue"
        and r["pendingActuals"] == "estimate_until_actual_v1"
        and r["overdueKnown"] == "0"
        for r in ppa_rows
    )
    context.update(
        knowledgeMode="retained", contextId=workspace["catalog"]["context"]["contextId"]
    )
    c.call("profile", {"profile": "risk"})
    c.select_inputs(only["catalog"]["context"])
    c.select_inputs(workspace["catalog"]["context"])
    earlier = c.call(
        "portfolio/risk/catalog",
        {"context": original_context, "bookIds": [BOOKS[1]], "portfolioIds": []},
    )
    assert {m["measure"] for m in earlier["measures"]} == {
        "ppa_value_excluding_overdue"
    }
    print(
        "PASS retained PPA-only context excludes later futures, swaps and heat-rate bookings",
        flush=True,
    )
    catalog = c.call(
        "portfolio/risk/catalog",
        {"context": context, "bookIds": [BOOKS[1]], "portfolioIds": []},
    )
    factor = next(
        f
        for f in catalog["factors"]
        if "future" in f["curves"] and f["deliveryFrom"] == "2021-01-01"
    )
    request = {
        "context": context,
        "bookIds": [BOOKS[1]],
        "portfolioIds": [],
        "bumps": [
            {
                "factor": factor["factor"],
                "size": "0.1",
                "convention": catalog["bumpConvention"],
            }
        ],
        "convention": catalog["convention"],
        "numericalPolicy": catalog["numericalPolicy"],
        "pricingPolicy": catalog["pricingPolicy"],
        "stress": [],
    }
    report = c.call("portfolio/risk", request)
    positions = report["factors"][0]["positions"]
    assert len(positions) == 33 and not report["excludedPositions"]
    assert {p["bindingId"]: Fraction(p["values"]["base"]) for p in positions} == {
        r["bindingId"]: Fraction(
            r["executionPnl"] if r["instrumentType"] == "future" else r["presentValue"]
        )
        for r in rows
    }
    first = next(r for r in rows if r["tradeId"] == heat[0]["tradeId"])
    moved = next(p for p in positions if p["bindingId"] == first["bindingId"])
    assert (
        Fraction(moved["values"]["upPnl"]) == -700
        and Fraction(moved["values"]["gamma"]) == 0
    )
    assert all(
        Fraction(p["values"]["upPnl"]) == 0
        for p in positions
        if p["instrumentType"] == "ppa"
    )
    receipts = report["inputs"]["ppaReceipts"]
    assert (
        report["ppaMeasures"]
        and len(receipts) == 1
        and receipts[0]["pending"] == "estimate_until_actual_v1"
    )
    print(
        "PASS shared risk values every binding, preserves PPA measures and reprices the explicit heat rate",
        flush=True,
    )
    from tools.check_ppa_risk_custody import run_checks as custody

    custody(c, query, manifest, request, ppas[0]["tradeId"])
    from tools.check_trade_risk import selected_scope

    selected_scope(c, request, ppas[0]["tradeId"], report, run_worker=run_worker)
    selected_scope(c, request, heat[0]["tradeId"], report, run_worker=run_worker)
    job = c.call("portfolio/risk/jobs", {"requestId": str(uuid4()), "request": request})
    run_worker()
    completed = c.call("portfolio/risk/jobs/" + job["id"])
    assert completed["state"] == "completed", completed
    assert completed["result"]["factors"] == report["factors"]
    print(
        "PASS retained worker reproduces the mixed report with identical factors and exact values",
        flush=True,
    )
