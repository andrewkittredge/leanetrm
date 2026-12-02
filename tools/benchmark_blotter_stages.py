"""Compare pricing stages and ticket entry on one owned synthetic portfolio.

The portfolio has the standard eight futures, sixteen financial swaps, eight
heat-rate swaps and five short PPAs, plus 26 distinct three-Side gas contracts.
Gas spans 31 days, with two physical Sides and one fixed fee; each contract has
a different fee. All measurements use one retained close and one base scenario.
Stage intervals are client-observed arrival times, including reads, preparation,
pricing and transport; they are not a CPU profile. No production inputs are used.
"""

from __future__ import annotations

import json
import shutil
import statistics
import time
from collections.abc import Callable
from datetime import UTC, datetime
from decimal import Decimal
from pathlib import Path
from typing import TYPE_CHECKING, Any
from uuid import uuid4

from tools.benchmark_blotter_stream import SAMPLES, measure, retained, seeded
from tools.benchmark_interval_series import environment
from tools.benchmark_ppa_http import ProcessRssSampler, api_artifacts
from tools.check_blotter_stream import STREAM, grammar, rows
from tools.preview_fixture import trade_booking
from tools.synthetic_side_calendars import side_calendar_policy

if TYPE_CHECKING:
    from tools.preview_client import PreviewClient


def seed_gas(c: PreviewClient, frame: dict[str, Any]):
    """Books 26 three-Side gas contracts; returns expected PV by trade id.

    Args:
        c: Authenticated client that reads the gas catalog and books the trades.
        frame: Workspace frame whose id selects the booking snapshot.

    Returns:
        Independently computed expected PV keyed by booked trade id.
    """
    context = {
        "snapshotId": frame["id"],
        "convention": "physical_gas_fixed_quantity_v4",
        "knowledgeMode": "current",
    }
    catalog = c.call("gas/catalog", context)
    reference = next(
        v["reference"]
        for v in catalog["sideCalendars"]
        if v["code"] == "test_utc_every_day"
    )

    def physical(
        code: str,
        point: str,
        direction: str,
        quantity: str | None,
        link: dict[str, str] | None,
    ):
        location = next(v for v in catalog["locations"] if v["deliveryPoint"] == point)
        return {
            "code": code,
            "pipeline": location["pipeline"],
            "zone": location["zone"],
            "deliveryPoint": point,
            "product": location["product"],
            "direction": direction,
            "deliveryFrom": "2021-01-01",
            "deliveryTo": "2021-02-01",
            "quantityBasis": "period_total_equal_days",
            "quantity": quantity,
            "link": link,
            "calendarPolicy": side_calendar_policy(
                reference, delivery=True, observation=False, payment=False
            ),
        }

    expected = {}
    for index in range(26):
        fee = Decimal("0.1") + index * Decimal("0.01")
        body = dict(
            **context,
            **trade_booking(),
            operationId=str(uuid4()),
            bookId=catalog["books"][0]["id"],
            definitionRevisionId=catalog["locations"][0]["definitionRevisionId"],
            gasSetupId=catalog["gasSetupId"],
            discounting=False,
            profile="fixed_gas_composition_v1",
            physicalSides=[
                physical("receipt", "synthetic_gas_point_a", "receive", "1000", None),
                physical(
                    "delivery",
                    "synthetic_gas_point_b",
                    "deliver",
                    None,
                    {
                        "source": "receipt",
                        "formula": "gross_less_fraction",
                        "fraction": "0.02",
                    },
                ),
            ],
            cashSides=[
                {
                    "code": "usage",
                    "role": "fee",
                    "share": "1",
                    "direction": "pay",
                    "source": "delivery",
                    "stage": "delivery",
                    "price": str(fee),
                    "tariffCode": None,
                    "paymentAt": "2021-02-02T00:00:00Z",
                    "calendarPolicy": side_calendar_policy(
                        reference, delivery=True, observation=False, payment=True
                    ),
                }
            ],
        )
        booked = c.call("gas/composition/book", body)
        # Independent cash arithmetic from the fixture's 3.2/3.1 gas marks.
        expected[booked["tradeId"]] = Decimal(1000) * Decimal("3.2") - Decimal(980) * (
            Decimal("3.1") + fee
        )
    return expected


def check_gas_values(rows, expected):
    """Asserts each seeded gas trade appears once with its expected PV.

    Args:
        rows: Workspace rows streamed for the measured portfolio.
        expected: Expected PV keyed by seeded gas trade id.
    """
    gas = [row for row in rows if row["instrumentType"] == "physical_gas"]
    identities = [row["tradeId"] for row in gas]
    assert len(identities) == len(set(identities)) == len(expected), (
        "Every seeded gas trade must appear exactly once"
    )
    assert set(identities) == set(expected), (
        "Gas holdings differ from the seeded workload"
    )
    for row in gas:
        assert Decimal(row["presentValue"]) == expected[row["tradeId"]]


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
):
    """Runs the benchmark, copying owned logs beside `output` on failure.

    Args:
        url: Loopback origin of the preview API.
        manifest: Preview fixture manifest used for seeding and catalog reads.
        query: Runs SQL on the preview database and returns its text result.
        dotnet: Path of the dotnet executable whose SDK version is reported.
        api_pid: Process id of the preview API whose memory is sampled.
        run_id: Identifier of the preview run that seeds the positions.
        owned_root: Directory of this run's owned app and database logs.
        output: Path of the JSON report; failure logs are copied beside it.

    Returns:
        The value `measured` returns; the report itself is written to `output`.

    Raises:
        Exception: Re-raises any benchmark failure after copying the logs.
    """
    try:
        return measured(
            url,
            manifest,
            query,
            dotnet=dotnet,
            api_pid=api_pid,
            run_id=run_id,
            owned_root=owned_root,
            output=output,
        )
    except Exception:
        # Only this disposable synthetic fixture's logs. Retain failure evidence
        # outside the repository before the launcher removes its owned database.
        for name in ("app.log", "postgres.log"):
            source = Path(owned_root) / name
            if source.is_file():
                shutil.copyfile(source, Path(output).with_suffix(".failure-" + name))
        raise


def measured(
    url: str,
    manifest: dict[str, Any],
    query: Callable[..., Any],
    *,
    dotnet,
    api_pid: int,
    run_id: str,
    owned_root: Path,
    output,
):
    """Seeds the portfolio, samples stream stage arrivals and writes the report.

    Args:
        url: Loopback origin of the preview API.
        manifest: Preview fixture manifest used for seeding and catalog reads.
        query: Runs SQL on the preview database and returns its text result.
        dotnet: Path of the dotnet executable whose SDK version is reported.
        api_pid: Process id of the preview API whose memory is sampled.
        run_id: Identifier of the preview run that seeds the positions.
        owned_root: Directory of this run's owned logs used while seeding.
        output: Path the JSON report is written to.
    """
    c = seeded(url, manifest, run_id, owned_root)
    frame = next(
        f
        for f in c.call("workspace")["frames"]
        if f["at"].startswith("2020-12-18T16:00:00")
    )
    expected = seed_gas(c, frame)
    print("BLOTTER_STAGE seeded 63 synthetic positions", flush=True)
    context = {
        "snapshotId": frame["id"],
        "convention": "trading_workspace_v1",
        "knowledgeMode": "current",
    }
    view = {
        "mode": "trades",
        "bookIds": [],
        "portfolioIds": [],
        "groupBy": [],
        "measures": [],
        "pivotConvention": None,
        "priceNumericalPolicy": None,
    }
    body = retained(c, context, view)
    result = measure(c, body, api_pid)
    print(
        "BLOTTER_STAGE workspace/stream parity and samples complete: "
        + json.dumps(result["p50"]),
        flush=True,
    )
    assert result["positions"] == 63 and result["unvalued"] == 0, result["positions"]
    check_gas_values(result["rows"], expected)
    stages, catalog_ms = [], []
    with ProcessRssSampler(api_pid) as memory:
        for _ in range(SAMPLES):
            started = previous = time.perf_counter()
            arrivals, frames = {}, []
            for event in c.stream(STREAM, body):
                now = time.perf_counter()
                if event["type"] == "rows":
                    kinds = {row["instrumentType"] for row in event["rows"]}
                    key = "+".join(sorted(kinds))
                    arrivals[key] = arrivals.get(key, 0) + (now - previous) * 1000
                    previous = now
                elif event["type"] == "start":
                    arrivals["preparation"] = (now - started) * 1000
                    previous = now
                elif event["type"] == "complete":
                    arrivals["completion"] = (now - previous) * 1000
                frames.append(event)
            grammar(frames)
            assert rows(frames) == result["rows"]
            stages.append(arrivals)
            print(
                "BLOTTER_STAGE arrival intervals: " + json.dumps(arrivals), flush=True
            )
            started = time.perf_counter()
            catalog = c.call(
                "futures/catalog",
                {**body["context"], "convention": manifest["futuresConvention"]},
            )
            catalog_ms.append((time.perf_counter() - started) * 1000)
            assert catalog["kind"] == "priced_contracts" and catalog["contracts"]
            assert catalog["context"] == frames[-1]["catalog"]["context"]
    report = dict(
        measuredAtUtc=datetime.now(UTC).isoformat(),
        protocol=__doc__.strip(),
        sampleCount=SAMPLES,
        scenarios=1,
        context="retained 2020-12-18 close",
        gas={
            "uniqueContracts": 26,
            "physicalDaysPerContract": 62,
            "fixedPaymentsPerContract": 1,
        },
        **{k: v for k, v in result.items() if k != "rows"},
        stageSamplesMs=stages,
        stageP50Ms={
            key: statistics.median(sample.get(key, 0) for sample in stages)
            for key in sorted({key for sample in stages for key in sample})
        },
        futuresCatalog={
            "samplesMs": catalog_ms,
            "p50Ms": statistics.median(catalog_ms),
        },
        stageApiRss=memory.report(),
        environment=environment(query, dotnet),
        apiArtifacts=api_artifacts(api_pid),
    )
    Path(output).write_text(json.dumps(report, indent=2))
    print(
        "BLOTTER_STAGE_BENCHMARK="
        + json.dumps(
            {
                key: report[key]
                for key in (
                    "positions",
                    "uniqueContracts",
                    "evaluatedWork",
                    "p50",
                    "stageP50Ms",
                    "futuresCatalog",
                    "apiRss",
                )
            }
        ),
        flush=True,
    )
