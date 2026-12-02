"""The streamed Blotter valuation against trading/workspace, timed in an owned synthetic preview.

Workloads: the standard example has eight futures across two books, sixteen financial swaps, eight heat-rate swaps
and five three-day PPAs, booked through ordinary operations. The standard API scope selects the mixed book with
four futures (33 positions); the long API scope adds a twenty-year hourly five-side PPA in a third book (34).
The many-contract API scope selects the first book's four futures and eight distinct two-year five-side PPAs plus
a repeated binding (13). The combined API scope reads all 47 positions. Browser samples read all authorized
books at each stage (37, 38, then 47 positions).
Each API workload is read at one retained context: one unmeasured warm-up, then SAMPLES alternating
trading/workspace and trading/workspace/stream requests on one client, each with fresh request-owned valuation. A
stream sample records the time to its first rows frame and to complete. A client daemon samples the API's RSS.
"""

from __future__ import annotations

import json
import statistics
import subprocess
import time
from collections.abc import Callable
from datetime import UTC, datetime
from pathlib import Path
from typing import Any

from tools.benchmark_interval_series import environment
from tools.benchmark_ppa_http import (
    HttpFixture,
    ProcessRssSampler,
    api_artifacts,
    expected_value,
    instant,
    midnight,
    terms,
)
from tools.check_blotter_stream import STREAM, Reader, grammar, rows
from tools.preview_client import PreviewClient
from tools.seed_demo_instruments import seed_heat_rates, seed_ppas
from tools.seed_preview_positions import BOOKS, seed_positions
from tools.seed_preview_ppa import seed_ppa
from tools.seed_preview_swaps import seed_swaps

SAMPLES = 5
LONG_BOOK = "d1000000-0000-0000-0000-000000000003"
LONG_FROM, LONG_TO = "2031-11-01", "2051-11-01"
MANY_FROM, MANY_TO, MANY_CONTRACTS = "2031-11-01", "2033-11-01", 8


def p50(values: list):
    """Returns the median of `values`.

    Args:
        values: Sample timings in milliseconds.

    Returns:
        Their median.
    """
    return statistics.median(values)


def seeded(url: str, manifest: dict[str, Any], run_id: str, owned_root: Path):
    """The standard example's mixed book, booked through ordinary operations.

    Args:
        url: Base URL of the owned preview API.
        manifest: Synthetic fixture manifest naming the seeded ids.
        run_id: Preview run id the owner marker must hold.
        owned_root: Root directory of the owned preview.

    Returns:
        The trader client that booked the PPAs and heat-rate swaps.
    """
    seed_ppa(url, manifest)
    c = PreviewClient(url)
    c.bootstrap()
    c.call("profile", {"profile": "trader"})
    assert len(seed_ppas(c, manifest)) == 5
    seed_positions(url, run_id, owned_root)
    seed_swaps(url, run_id, owned_root)
    assert len(seed_heat_rates(c)) == 8
    return c


def retained(c: PreviewClient, context: dict[str, str], view: dict[str, Any]):
    """A request at the retained context that names the current knowledge, and its workspace rows.

    Args:
        c: Client that reads the current workspace.
        context: Current-knowledge workspace context to retain.
        view: Blotter view the request selects.

    Returns:
        The workspace request body at the retained context.
    """
    current = c.call(
        "trading/workspace",
        {
            "context": context,
            "view": view,
            "bookingCatalog": "directory",
            "summaries": [],
        },
    )
    at = {
        **context,
        "knowledgeMode": "retained",
        "contextId": current["catalog"]["context"]["contextId"],
    }
    return {"context": at, "view": view, "bookingCatalog": "directory", "summaries": []}


def timed_stream(c: PreviewClient, body: dict[str, Any]):
    """Returns the stream frames with first-rows and completion times in ms.

    Args:
        c: Client that reads the stream.
        body: Workspace request body to stream.

    Returns:
        The frames, the time to the first rows frame and the time to complete.
    """
    started = time.perf_counter()
    frames, first = [], None
    for frame in c.stream(STREAM, body):
        if frame["type"] == "rows" and first is None:
            first = time.perf_counter() - started
        frames.append(frame)
    return frames, first * 1000, (time.perf_counter() - started) * 1000


def measure(c: PreviewClient, body: dict[str, Any], api_pid: int):
    """Warm-up, then alternating workspace and stream samples; the stream's rows equal the workspace's in every sample.

    Args:
        c: Client that issues the samples.
        body: Workspace request body to measure.
        api_pid: Process id of the API whose RSS is sampled.

    Returns:
        Samples and medians, position, trade and contract counts, evaluated work, frames by product, API RSS and
        the workspace rows.
    """
    workspace = c.call("trading/workspace", body)
    frames, _, _ = timed_stream(c, body)
    grammar(frames)
    assert rows(frames) == workspace["blotter"]["holdings"], (
        "the stream rows differ from the workspace rows"
    )
    samples = {"workspaceMs": [], "streamFirstRowsMs": [], "streamCompleteMs": []}
    sampler = ProcessRssSampler(api_pid)
    with sampler:
        for _ in range(SAMPLES):
            started = time.perf_counter()
            assert (
                c.call("trading/workspace", body)["blotter"]["holdings"]
                == workspace["blotter"]["holdings"]
            )
            samples["workspaceMs"].append((time.perf_counter() - started) * 1000)
            sampled, first, complete = timed_stream(c, body)
            assert (
                rows(sampled) == workspace["blotter"]["holdings"]
                and sampled[-1]["type"] == "complete"
            )
            samples["streamFirstRowsMs"].append(first)
            samples["streamCompleteMs"].append(complete)
    assert sampler.report()["status"] == "sampled", sampler.report()
    held = workspace["blotter"]["holdings"]
    by_type = {}
    for row in held:
        by_type.setdefault(row["instrumentType"], set()).add(row["contractId"])
    blotter = workspace["blotter"]
    return {
        "samples": samples,
        "p50": {name: p50(values) for name, values in samples.items()},
        "positions": len(held),
        "trades": len({r["tradeId"] for r in held}),
        "unvalued": blotter["unvaluedPositions"],
        "uniqueContracts": {kind: len(ids) for kind, ids in sorted(by_type.items())},
        "evaluatedWork": {
            "futuresEvaluatedContracts": blotter["evaluatedContracts"],
            **blotter["work"],
            "ppaBindings": sum(r["instrumentType"] == "ppa" for r in held),
        },
        "framesByProduct": {
            kind: sum(
                any(r["instrumentType"] == kind for r in f["rows"])
                for f in frames
                if f["type"] == "rows"
            )
            for kind in sorted(by_type)
        },
        "rowsFrames": sum(f["type"] == "rows" for f in frames),
        "apiRss": sampler.report(),
        "rows": held,
    }


def check_incremental(c: PreviewClient, body: dict[str, Any], long_trade):
    """On the long-PPA scope, the first rows frame arrives before the long PPA's row and before complete.

    Args:
        c: Client that reads the stream.
        body: Workspace request body on the long-PPA scope.
        long_trade: Trade id of the long PPA.
    """
    reader = Reader(c, body)
    first = reader.until(lambda f: f["type"] == "rows")
    frames = reader.finish()
    complete = next(at for at, f in frames if f["type"] == "complete")
    holding = next(
        i
        for i, (_, f) in enumerate(frames)
        if any(r["tradeId"] == long_trade for r in f.get("rows", []))
    )
    assert first < holding and frames[first][0] < complete, (first, holding)
    print(
        f"PASS blotter stream incremental: the first rows frame (frame {first}) precedes the long PPA (frame {holding}) "
        f"by {(frames[holding][0] - frames[first][0]) * 1000:.0f} ms",
        flush=True,
    )


def run_benchmark(
    url: str,
    manifest: dict[str, Any],
    query: Callable[[str], Any],
    *,
    dotnet,
    api_pid: int,
    run_id: str,
    owned_root: Path,
    output,
    browser=None,
):
    """Measures each API scope and the browser load; writes and returns the report.

    Args:
        url: Base URL of the owned preview API.
        manifest: Synthetic fixture manifest naming the seeded ids.
        query: Runs SQL on the preview database and returns its text output.
        dotnet: Path of the .NET SDK executable whose version is reported.
        api_pid: Process id of the API whose RSS is sampled.
        run_id: Preview run id the owner marker must hold.
        owned_root: Root directory of the owned preview; also holds the browser targets and results.
        output: Path the JSON report is written to.
        browser: Chromium-compatible executable for the browser load, or None to skip it.

    Returns:
        The benchmark report.
    """
    c = seeded(url, manifest, run_id, owned_root)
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
    standard = measure(c, retained(c, context, view), api_pid)
    print(
        "BLOTTER_STREAM_STANDARD="
        + json.dumps(
            {**standard["p50"], "framesByProduct": standard["framesByProduct"]}
        ),
        flush=True,
    )
    assert standard["positions"] == 33 and standard["unvalued"] == 0, (
        standard["positions"],
        standard["unvalued"],
    )

    def browser_load(name: str):
        if browser is None:
            return None
        target = Path(owned_root) / f"blotter-browser-{name}.json"
        measured = Path(owned_root) / f"blotter-browser-{name}-result.json"
        all_books = c.call(
            "trading/workspace", retained(c, context, {**view, "bookIds": []})
        )["blotter"]
        assert all_books["unvaluedPositions"] == 0, (
            "Every browser benchmark position must be valued."
        )
        held = all_books["holdings"]
        target.write_text(
            json.dumps(
                {
                    "suite": "business_browser_v1",
                    "url": url,
                    "runId": run_id,
                    "snapshotAt": frame["at"],
                    "samples": SAMPLES,
                    "rowKeys": sorted(
                        row["tradeId"] + ":" + row["bindingId"] for row in held
                    ),
                }
            )
        )
        with ProcessRssSampler(api_pid) as memory:
            subprocess.run(
                [
                    "node",
                    str(Path(__file__).with_name("benchmark_blotter_browser.mjs")),
                    str(target),
                    str(browser),
                    str(measured),
                ],
                check=True,
                timeout=300,
            )
        return {
            **json.loads(measured.read_text()),
            "apiRssBytes": memory.report(),
            "positions": len(held),
            "trades": len({row["tradeId"] for row in held}),
            "uniqueContracts": {
                kind: len(
                    {row["contractId"] for row in held if row["instrumentType"] == kind}
                )
                for kind in sorted({row["instrumentType"] for row in held})
            },
        }

    standard_browser = browser_load("standard")

    fixture = HttpFixture(url, manifest, None)
    config = manifest["ppaBookings"]["workloads"]["60"]
    _, cells, _, _ = expected_value(LONG_FROM, LONG_TO, config["zone"])
    assert fixture.load(60, LONG_FROM, LONG_TO) == cells
    start, end = (
        instant(midnight(day, config["zone"])) for day in (LONG_FROM, LONG_TO)
    )
    # A twenty-year durable booking can outlast one client attempt; the same operation is resumed, never repeated.
    booked, _ = fixture.book_resuming(
        terms(manifest, 60, LONG_FROM, LONG_TO), start, end, book=LONG_BOOK
    )
    long_view = {**view, "bookIds": [BOOKS[1], LONG_BOOK]}
    body = retained(c, context, long_view)
    long = measure(c, body, api_pid)
    print(
        "BLOTTER_STREAM_LONG_PPA="
        + json.dumps({**long["p50"], "framesByProduct": long["framesByProduct"]}),
        flush=True,
    )
    row = next(r for r in long["rows"] if r["tradeId"] == booked["tradeId"])
    assert row["presentValue"] is not None and long["unvalued"] == 0, row[
        "unavailableReason"
    ]
    check_incremental(c, body, booked["tradeId"])
    long_browser = browser_load("long")

    many_start, many_end = (
        instant(midnight(day, config["zone"])) for day in (MANY_FROM, MANY_TO)
    )
    _, many_cells, _, _ = expected_value(MANY_FROM, MANY_TO, config["zone"])
    for index in range(MANY_CONTRACTS):
        selected = terms(manifest, 60, MANY_FROM, MANY_TO)
        selected["memberships"][1]["side"]["fixedPrice"]["price"] = str(40 + index)
        fixture.book_resuming(selected, many_start, many_end, book=BOOKS[0])
    # The last contract is booked again at another quantity: its unit price must be reused.
    fixture.book_resuming(selected, many_start, many_end, book=BOOKS[0], quantity="20")
    many = measure(c, retained(c, context, {**view, "bookIds": [BOOKS[0]]}), api_pid)
    assert (
        many["uniqueContracts"]["ppa"] == MANY_CONTRACTS
        and many["evaluatedWork"]["ppaBindings"] == MANY_CONTRACTS + 1
    )
    assert many["unvalued"] == 0
    print("BLOTTER_STREAM_MANY_PPA=" + json.dumps(many["p50"]), flush=True)
    many_browser = browser_load("many")
    combined = measure(c, retained(c, context, {**view, "bookIds": []}), api_pid)
    assert combined["unvalued"] == 0
    print("BLOTTER_STREAM_COMBINED=" + json.dumps(combined["p50"]), flush=True)

    limit = standard["p50"]["workspaceMs"] * 1.1 + 50
    runs = {
        "standard": standard,
        "longPpa": long,
        "manyPpa": many,
        "combined": combined,
    }
    described = environment(query, dotnet)
    described["apiArtifacts"] = api_artifacts(api_pid)
    report = {
        "measuredAtUtc": datetime.now(UTC).isoformat(),
        "workload": {
            "protocol": __doc__.strip(),
            "samples": SAMPLES,
            "clientTimeoutSeconds": 20,
            "context": "retained, 2020-12-18 close",
            "standard": {"books": 1, "trades": standard["trades"]},
            "longPpa": {
                "books": 2,
                "trades": long["trades"],
                "from": LONG_FROM,
                "to": LONG_TO,
                "years": int(LONG_TO[:4]) - int(LONG_FROM[:4]),
                "clock": config["clock"],
                "intervalMinutes": 60,
                "nativeIntervals": cells,
                "sides": 5,
                "rowEvaluations": 5 * cells,
                "quantityMw": "80",
            },
            "manyPpa": {
                "books": 1,
                "trades": many["trades"],
                "uniquePpaContracts": MANY_CONTRACTS,
                "ppaBindings": MANY_CONTRACTS + 1,
                "from": MANY_FROM,
                "to": MANY_TO,
                "intervalMinutes": 60,
                "sidesPerContract": 5,
                "nativeIntervalsPerContract": many_cells,
                "unitRowEvaluations": MANY_CONTRACTS * 5 * many_cells,
                "browserScope": "All books, including the standard and long PPA workloads",
            },
            "combined": {
                "books": 3,
                "trades": combined["trades"],
                "scope": "standard plus long and many PPA workloads",
                "longAndManyUnitRowEvaluations": 5 * cells
                + MANY_CONTRACTS * 5 * many_cells,
            },
        },
        "positions": {name: run["positions"] for name, run in runs.items()},
        "uniqueContracts": {name: run["uniqueContracts"] for name, run in runs.items()},
        "evaluatedWork": {
            name: {**run["evaluatedWork"], "scenarios": 1} for name, run in runs.items()
        },
        **{
            key: {
                name: {"samples": run["samples"][key], "p50": run["p50"][key]}
                for name, run in runs.items()
            }
            for key in ("workspaceMs", "streamFirstRowsMs", "streamCompleteMs")
        },
        "framesByProduct": {
            name: {**run["framesByProduct"], "rowsFrames": run["rowsFrames"]}
            for name, run in runs.items()
        },
        "apiRssBytes": {name: run["apiRss"] for name, run in runs.items()},
        "environment": described,
        "browser": {
            "standard": standard_browser,
            "longPpa": long_browser,
            "manyPpa": many_browser,
        }
        if browser is not None
        else None,
        "performance": {
            "standardStreamCompleteP50Ms": standard["p50"]["streamCompleteMs"],
            "limitMs": limit,
            "rule": "standard streamCompleteMs p50 <= workspaceMs p50 x 1.1 + 50",
        },
    }
    Path(output).write_text(json.dumps(report, indent=2))
    print(
        "BLOTTER_STREAM_BENCHMARK="
        + json.dumps(
            {
                k: report[k]
                for k in (
                    "positions",
                    "workspaceMs",
                    "streamFirstRowsMs",
                    "streamCompleteMs",
                    "framesByProduct",
                    "performance",
                )
            }
        ),
        flush=True,
    )
    assert standard["p50"]["streamCompleteMs"] <= limit, (
        f"stream p50 {standard['p50']['streamCompleteMs']:.0f} ms exceeds {limit:.0f} ms"
    )
    print(
        "PASS blotter stream performance: the standard stream completes within 1.1 x the workspace p50 + 50 ms",
        flush=True,
    )
    return report
