"""Page reads called without a session match their pages; driven by check_page_reads.py."""

from __future__ import annotations

import json
import subprocess
from collections.abc import Callable
from pathlib import Path
from typing import TYPE_CHECKING, Any

from tools.preview_client import initial_frame

if TYPE_CHECKING:
    from tools.preview_client import PreviewClient

# An author's pages also carry authoring rights, which differ between working and historical views.
PROFILE = "editor"
TRADER = "trader"


def page_view(c: PreviewClient, name: str, context: dict[str, Any] | None = None):
    """Record the selected view's page reads in an existing session, so no session is spent.

    A historical view refuses current-only TOU definitions; that refusal is its page read.

    Args:
        c: Signed-in client whose session issues the reads.
        name: Label of the recorded view, such as `working` or `historical`.
        context: Selected historical context, or None for the working view.

    Returns:
        The view's name, context, selected frame and each page read's response.
    """
    full = c.call("workspace")
    effective = context["effectiveOn"] if context else "2020-12-17"
    frame = initial_frame(full, effective)
    evaluations = {
        curve: c.call("evaluate", {"snapshotId": frame["id"], "curve": curve})
        for curve in ["local_power", "interest_rates"]
    }
    contract = evaluations["local_power"]["points"][0]["contractId"]
    shapes = c.call(
        "market/curve-shapes",
        {
            "snapshotId": frame["id"],
            "curves": ["future", "interest_rates", "local_power"],
        },
    )

    def current_only(path: str, body: dict[str, Any] | None = None):
        return (
            c.call(path, body)
            if context is None
            else c.call(path, body, expected=422)["code"]
        )

    return {
        "name": name,
        "context": context,
        "frames": full["frames"],
        "initialFrameIds": full["initialFrameIds"],
        "frameId": frame["id"],
        "workspace": full,
        "catalog": c.call("workspace/catalog"),
        "curveNames": c.call("curve-names"),
        "references": c.call("reference/catalog?table=quantity_specifications"),
        "evaluations": evaluations,
        "curveShapes": shapes,
        "history": {
            "curve": "local_power",
            "contractId": contract,
            "response": c.call(
                "history",
                {
                    "revisionPolicy": "exact_snapshot_pins_v1",
                    "snapshotId": frame["id"],
                    "curve": "local_power",
                    "contractId": contract,
                },
            ),
        },
        "schedules": c.call("date-schedules"),
        "touProducts": current_only("tou-products"),
        "powerCatalog": current_only("power/catalog", {"snapshotId": frame["id"]}),
        "parties": {
            kind: c.call("parties/catalog", {"snapshotId": frame["id"], "kind": kind})
            for kind in ("legal_entity", "counterparty")
        },
    }


def trade_view(c: PreviewClient):
    """Record trading pages as a trader, who may read trades.

    The workspace over working data captured now with two summaries, a re-read of that capture and a
    selected historical context, and the booking directory, a pivoted Blotter and trade detail under
    the re-read.

    Args:
        c: Signed-in client switched to the trader profile for the reads.

    Returns:
        The trading requests and responses, including the historical view.
    """
    c.call("profile", {"profile": TRADER})
    full = c.call("workspace")
    frame = initial_frame(full, "2020-12-18")
    report = {
        "mode": "trades",
        "bookIds": [],
        "portfolioIds": [],
        "groupBy": [],
        "measures": [],
        "pivotConvention": None,
    }
    pivot = {
        **report,
        "mode": "pivot",
        "groupBy": ["book", "market", "contract"],
        "measures": ["quantity"],
        "pivotConvention": "trading_blotter_totals_v1",
    }
    summaries = [
        pivot,
        {**pivot, "groupBy": ["market"], "measures": ["presentValue", "tradeCount"]},
    ]
    current = {
        "snapshotId": frame["id"],
        "convention": "trading_workspace_v1",
        "knowledgeMode": "current",
    }
    captured = c.call(
        "trading/workspace",
        {"context": current, "view": report, "summaries": summaries},
    )
    reread = {
        **current,
        "knowledgeMode": "retained",
        "contextId": captured["catalog"]["context"]["contextId"],
    }
    future = next(
        r
        for r in captured["blotter"]["holdings"]
        if r["instrumentType"] != "financial_swap"
    )
    trade = {
        "context": {**reread, "convention": full["futuresConvention"]},
        "tradeId": future["tradeId"],
        "revision": None,
    }
    recorded = {
        "profile": TRADER,
        "frames": full["frames"],
        "frameId": frame["id"],
        "report": report,
        "pivot": pivot,
        "summaries": summaries,
        "captured": captured,
        "reread": c.call("trading/workspace", {"context": reread, "view": report}),
        "directory": c.call(
            "trading/workspace",
            {"context": reread, "view": report, "bookingCatalog": "directory"},
        ),
        "pivoted": c.call("trading/blotter", {"context": reread, "view": pivot}),
        "trade": {"request": trade, "response": c.call("futures/editor", trade)},
    }
    selected = c.call(
        "market/context",
        {
            "effectiveOn": "2020-12-18",
            "mode": "current",
            "selection": "latest_correction",
        },
    )["context"]
    past = initial_frame(c.call("workspace"), "2020-12-18")
    retained = {
        **current,
        "snapshotId": past["id"],
        "knowledgeMode": "retained",
        "contextId": selected["contextId"],
    }
    recorded["historical"] = {
        "context": selected,
        "frame": past,
        "response": c.call("trading/workspace", {"context": retained, "view": report}),
    }
    c.call("market/current", {})
    return recorded


def run_checks(
    views,
    trades,
    dotnet,
    environment: dict[str, str],
    directory: Path,
    query: Callable[[str], Any],
):
    """Runs the managed direct-read and stream-fault checks on recorded pages.

    Args:
        views: Page reads recorded by `page_view`.
        trades: Trading page reads recorded by `trade_view`.
        dotnet: Path of the dotnet executable that runs the API checks.
        environment: Environment for the API check processes.
        directory: Owned preview directory holding `manifest.json`; receives the
            recorded fixture.
        query: Runs SQL on the preview database; injects and restores the read
            fault.
    """
    from tools.assistant_context import Contexts
    from tools.native_read_transport import select_context_inputs

    manifest = json.loads((Path(directory) / "manifest.json").read_text())
    contexts = {}

    def inputs(value: dict[str, Any]):
        if isinstance(value, dict):
            if all(
                value.get(k) is not None
                for k in ("contextId", "effectiveOn", "knownAt", "knownThrough")
            ):
                contexts[value["contextId"]] = value
            for child in value.values():
                inputs(child)
        elif isinstance(value, list):
            for child in value:
                inputs(child)

    inputs(views)
    inputs(trades)
    for context in contexts.values():
        Contexts(query, manifest).runtime(
            "trader", select_context_inputs(manifest["catalogId"], context)
        )
    fixture = Path(directory) / "direct-reads.json"
    fixture.write_text(
        json.dumps({"profile": PROFILE, "views": views, "trades": trades})
    )
    command = [str(dotnet), "run", "--project", "tests/OpenEtrm.Api.Checks", "--"]
    subprocess.run(
        [*command, "--direct-reads", str(fixture)],
        cwd=Path(__file__).resolve().parents[1],
        env=environment,
        check=True,
        timeout=120,
    )
    # Exact frame reads reject unknown SELECT policies. Inject the later read
    # failure at their native point-reader boundary without changing that policy
    # contract. The owned gate only raises, and the original body is restored.
    signature = "security.read_observation_pins(uuid,uuid,uuid[])"
    original = query(f"SELECT pg_get_functiondef('{signature}'::regprocedure);")
    marker = "\nBEGIN\n"
    assert original.count(marker) == 1
    injected = original.replace(
        marker,
        marker
        + """ IF nullif(current_setting('openetrm.synthetic_frame_read_fault',true),'')::uuid=ANY(requested_pins)
 THEN RAISE EXCEPTION 'synthetic_frame_read_fault' USING ERRCODE='P0001';END IF;
""",
        1,
    )
    try:
        query(injected)
        subprocess.run(
            [*command, "--stream-read-faults", str(fixture)],
            cwd=Path(__file__).resolve().parents[1],
            env=environment,
            check=True,
            timeout=120,
        )
    finally:
        query(original)
    assert query(f"SELECT pg_get_functiondef('{signature}'::regprocedure);") == original
