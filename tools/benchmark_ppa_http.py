"""Full authorized PPA HTTP workloads; independent civil-time/Fraction oracle.

One unique five-side instrument, one durable binding, one book, base only. The
20-second browser/client contract remains active. A timeout or structured refusal
is a reported qualification miss, never a successful timing or an invitation to
change financial input policy.
"""

from __future__ import annotations

import hashlib
import json
import shlex
import subprocess
import threading
import time
from collections.abc import Callable
from copy import deepcopy
from datetime import UTC, datetime, timedelta
from fractions import Fraction
from pathlib import Path
from typing import Any
from uuid import uuid4
from zoneinfo import ZoneInfo

from tools.exact_values import fraction
from tools.preview_client import PreviewClient
from tools.preview_fixture import trade_booking


class ProcessRssSampler:
    """Sample only the launcher's owned process; retain errors as missing evidence.

    RSS samples are observations, not an OS high-water mark. The sampler thread
    belongs to the Python client and never changes the API process or its GC.
    """

    def __init__(self, pid: int | None, interval_seconds: float = 0.1, read=None):
        """Store the process, interval and reader and prepare the thread.

        Args:
            pid: Process id of the owned API to sample.
            interval_seconds: Seconds between background samples.
            read: Reads the resident bytes of `pid`; defaults to the API RSS reader.
        """
        from tools.benchmark_interval_series import api_resident_bytes

        self.pid, self.interval = pid, interval_seconds
        self.read = read or api_resident_bytes
        self.samples, self.errors = [], []
        self.stop = threading.Event()
        self.thread = threading.Thread(
            target=self._run, name="ppa-owned-api-rss", daemon=True
        )

    def _sample(self):
        try:
            self.samples.append((time.perf_counter(), self.read(self.pid)))
        except Exception as error:  # noqa: BLE001 - the harness records any failure and reports it
            self.errors.append(f"{type(error).__name__}: {error}")

    def _run(self):
        while not self.stop.wait(self.interval):
            self._sample()

    def __enter__(self):
        """Take a boundary sample and start background sampling.

        Returns:
            This sampler.
        """
        self.started = time.perf_counter()
        self._sample()
        self.thread.start()
        return self

    def __exit__(self, *_):
        """Stop sampling and take a final sample unless the thread is stuck.

        Args:
            *_: Exception type, value and traceback, which are ignored.
        """
        self.stop.set()
        # The production reader itself has a ten-second subprocess deadline.
        # A stuck sampler must not prevent the measured failure being reported.
        self.thread.join(timeout=11)
        if self.thread.is_alive():
            self.errors.append("RSS sampler did not stop within its reader deadline")
        else:
            self._sample()
        self.ended = time.perf_counter()

    def report(self):
        """Summarize sample count, gaps, peak and completion RSS and errors.

        Returns:
            The sampling status, interval, sample count, observation span, largest
                gap, sampled peak and completion RSS and recorded errors.
        """
        gaps = [b[0] - a[0] for a, b in zip(self.samples, self.samples[1:])]
        return {
            "status": "sampled" if self.samples and not self.errors else "incomplete",
            "intervalMilliseconds": self.interval * 1000,
            "targetFrequencyHz": 1 / self.interval,
            "sampleCount": len(self.samples),
            "observationSeconds": self.ended - self.started,
            "maximumSampleGapSeconds": max(gaps) if gaps else None,
            "sampledPeakResidentBytes": max(value for _, value in self.samples)
            if self.samples
            else None,
            "completionResidentBytes": self.samples[-1][1]
            if self.samples and not self.errors and not self.thread.is_alive()
            else None,
            "errors": self.errors,
        }


def api_artifacts(pid: int | None):
    """Hash the private DLLs named by the owned API command, not mutable build output.

    Args:
        pid: Process id of the owned preview API.

    Returns:
        SHA-256 and last-modified time keyed by API and market-data DLL name.

    Raises:
        RuntimeError: When the command does not name exactly one API DLL or the
            DLL is outside the marked disposable preview.
    """
    command = subprocess.run(
        ["ps", "-ww", "-o", "command=", "-p", str(pid)],
        capture_output=True,
        text=True,
        check=True,
        timeout=10,
    ).stdout.strip()
    dlls = [
        Path(arg) for arg in shlex.split(command) if arg.endswith("/OpenEtrm.Api.dll")
    ]
    if len(dlls) != 1:
        raise RuntimeError(
            "The owned API command must name exactly one OpenEtrm.Api.dll"
        )
    api = dlls[0].resolve()
    if (
        api.parent.name != "api"
        or not (api.parent.parent / ".openetrm-preview").is_file()
    ):
        raise RuntimeError(
            "The API artifact must be inside the marked disposable preview"
        )
    result = {}
    for name in ("OpenEtrm.Api.dll", "OpenEtrm.MarketData.dll"):
        path = api.parent / name
        result[name] = {
            "sha256": hashlib.sha256(path.read_bytes()).hexdigest(),
            "lastModifiedUtc": datetime.fromtimestamp(
                path.stat().st_mtime, UTC
            ).isoformat(),
        }
    return result


def instant(value: datetime):
    """Format a datetime as a UTC ISO instant with a `Z` suffix.

    Args:
        value: Aware datetime to format.

    Returns:
        The UTC ISO 8601 text ending in `Z`.
    """
    return value.astimezone(UTC).isoformat().replace("+00:00", "Z")


def midnight(day: str, zone: str):
    """Return local midnight of `day` in `zone` as a UTC datetime.

    Args:
        day: ISO calendar date.
        zone: IANA time zone whose midnight starts the day.

    Returns:
        The UTC instant of that local midnight.
    """
    return datetime.fromisoformat(day).replace(tzinfo=ZoneInfo(zone)).astimezone(UTC)


def expected_value(
    first: str,
    last: str,
    zone: str,
    minutes: int = 60,
    peak_start: int = 7,
    contract_mw: int = 80,
):
    """Integrate independent weekday civil-time membership; no HTTP output inputs.

    Args:
        first: First local delivery date, inclusive.
        last: Local end date, exclusive.
        zone: IANA time zone of the civil delivery clock.
        minutes: Native interval length in minutes.
        peak_start: Local hour the sixteen-hour weekday peak block starts.
        contract_mw: Contract capacity in MW.

    Returns:
        The exact expected value, interval count, elapsed hours and peak hours.
    """
    start, end = midnight(first, zone), midnight(last, zone)
    at = start
    step = timedelta(minutes=minutes)
    peak = 0
    cells = 0
    while at < end:
        local = at.astimezone(ZoneInfo(zone))
        peak += local.weekday() < 5 and peak_start <= local.hour < peak_start + 16
        cells += 1
        at += step
    hours = Fraction(cells * minutes, 60)
    peak_hours = Fraction(peak * minutes, 60)
    return contract_mw * (hours + 10 * peak_hours), cells, hours, peak_hours


def terms(
    manifest: dict[str, Any],
    minutes: int = 60,
    first: str = "2031-11-01",
    last: str = "2031-12-01",
    five: bool = True,
):
    """Build PPA profile terms for a workload, optionally with five Sides.

    Args:
        manifest: Preview fixture manifest with the PPA booking workloads.
        minutes: Interval length that selects the workload clock and series.
        first: First delivery date, inclusive.
        last: Delivery end date, exclusive.
        five: Whether to add fixed-charge, certificate delivery and certificate
            payment memberships to the two base Sides.

    Returns:
        The PPA terms for the selected workload.
    """
    from tools.check_ppa_bookings_http import profile_terms

    result = profile_terms(manifest)
    fixture = manifest["ppaBookings"]["workloads"][str(minutes)]
    result["delivery"].update(
        clock=fixture["clock"], intervalMinutes=minutes, **{"from": first, "to": last}
    )
    result["normalizationAssets"] = [fixture["asset"]]
    physical = result["memberships"][0]["side"]
    physical.update(
        location=fixture["location"],
        quantity={
            "kind": "volume",
            "sources": [fixture["asset"]],
            "stage": "generated",
            "capacity": None,
            "energy": None,
            "hours": None,
            "slots": [],
            "assets": [],
        },
    )
    if five:
        charge = deepcopy(result["memberships"][1])
        charge["role"] = "fixed_charge"
        charge["side"]["fixedPrice"]["price"] = "2"
        certificate = deepcopy(result["memberships"][0])
        certificate["role"] = "certificate_delivery"
        certificate["side"].update(
            kind="certificate",
            location=None,
            attribute={
                "quantity": "test_rec_quantity",
                "conversion": "1",
                "eligibility": "asset_generation_at_stage_v1",
                "holding": "held_at_current_vintage_mark_v1",
                "disposition": "none_recorded_v1",
                "rule": None,
            },
        )
        payment = deepcopy(result["memberships"][1])
        payment["role"] = "certificate_payment"
        payment["side"]["quantity"]["slots"] = [
            {"role": "certificate_delivery", "ordinal": 0}
        ]
        payment["side"]["fixedPrice"].update(quantity="test_rec_quantity", price="1")
        result["memberships"].extend([charge, certificate, payment])
    return result


class HttpFixture:
    """Trader and editor preview clients for the PPA HTTP workloads."""

    def __init__(self, url: str, manifest: dict[str, Any], frame):
        """Open trader and editor sessions and select a non-PPA frame.

        Args:
            url: Loopback origin of the preview API.
            manifest: Preview fixture manifest with the PPA booking workloads.
            frame: Initial frame, replaced by the first workspace frame without a
                PPA bundle.
        """
        self.manifest, self.frame, self.heads = manifest, frame, {}
        self.client = PreviewClient(url)
        self.client.bootstrap()
        self.client.call("profile", {"profile": "trader"})
        self.client.bootstrap()
        self.frame = next(
            f for f in self.client.call("workspace")["frames"] if not f.get("ppaBundle")
        )["id"]
        self.editor = PreviewClient(url)
        self.editor.bootstrap()
        self.editor.call("profile", {"profile": "editor"})
        self.editor.bootstrap()

    def cutoff(self):
        """Return the current interval-series knowledge cutoff.

        Returns:
            The `knownAt` instant of the interval-series read.
        """
        return self.client.call("interval-series")["knownAt"]

    def revise(self, series, first: str, values: list[Any]):
        """Revise one interval-series segment and track its head revision.

        Args:
            series: Id of the interval series to revise.
            first: Instant at which the segment starts.
            values: Interval values of the segment.

        Returns:
            The revise response with the interval count and new revision.
        """
        body = {
            "requestId": str(uuid4()),
            "seriesId": series,
            "expectedRevision": self.heads.get(series, 0),
            "reason": "Synthetic durable PPA qualification inputs",
            "segments": [{"start": first, "values": values}],
        }
        result = self.editor.call("interval-series/revise", body)
        assert (
            result["intervals"] == len(values)
            and result["revision"] == body["expectedRevision"] + 1
        )
        self.heads[series] = result["revision"]
        return result

    def load(self, minutes: int, first: str, last: str):
        """Upload shape and forecast inputs in chunks; return the count.

        Args:
            minutes: Interval length that selects the workload series.
            first: First local date, inclusive.
            last: Local end date, exclusive.

        Returns:
            The number of intervals uploaded to each series.
        """
        fixture = self.manifest["ppaBookings"]["workloads"][str(minutes)]
        start, end = midnight(first, fixture["zone"]), midnight(last, fixture["zone"])
        step = timedelta(minutes=minutes)
        count = (end - start) // step
        for series, value in [(fixture["shape"], "0"), (fixture["forecast"], "0.5")]:
            for offset in range(0, count, 35_136):
                self.revise(
                    series,
                    instant(start + step * offset),
                    [value] * min(35_136, count - offset),
                )
        return count

    def preview(
        self,
        selected_terms: dict[str, Any],
        first: str | None = None,
        last: str | None = None,
        quantity: str = "80",
        scope: str = "draft",
        ids: list[str] | None = None,
        known=None,
        frame=None,
        detail: list[str] | None = None,
        expected: int = 200,
        **changes,
    ):
        """Request a PPA preview for draft terms, trades or books.

        Args:
            selected_terms: PPA terms with the definition and reference revisions.
            first: Draft coverage start.
            last: Draft coverage end.
            quantity: Draft contract quantity.
            scope: `draft`, `trades` or `books`.
            ids: Selected trade or book ids.
            known: Knowledge cutoff; defaults to the current interval-series cutoff.
            frame: Snapshot id; defaults to the fixture frame.
            detail: Months whose detail rows are requested.
            expected: Expected HTTP status.
            **changes: Request body fields that override the built ones.

        Returns:
            The PPA preview response.
        """
        body = {
            "snapshotId": frame or self.frame,
            "definitionRevisionId": selected_terms["definitionRevisionId"],
            "referenceCatalogId": selected_terms["referenceCatalogId"],
            "referenceRevisionId": selected_terms["referenceRevisionId"],
            "scope": scope,
            "selectedIds": ids or [],
            "explicitSubset": scope == "trades",
            "terms": selected_terms if scope == "draft" else None,
            "quantity": quantity if scope == "draft" else None,
            "coverageFrom": first if scope == "draft" else None,
            "coverageTo": last if scope == "draft" else None,
            "knownAt": known or self.cutoff(),
            "pendingActuals": "require_actuals_v1",
            "detailMonths": detail or [],
        }
        body.update(changes)
        return self.client.call("ppa/preview", body, expected=expected)

    def booking_request(
        self,
        selected_terms: dict[str, Any],
        first: str,
        last: str,
        book: str | None = None,
        quantity: str = "80",
    ):
        """Build a new PPA booking request body for the given coverage.

        Args:
            selected_terms: PPA terms to book.
            first: Coverage start.
            last: Coverage end.
            book: Book id; defaults to the second synthetic book.
            quantity: Contract quantity.

        Returns:
            The booking request with a fresh operation id.
        """
        if book is None:
            book = "d1000000-0000-0000-0000-000000000002"
        body = {
            "operationId": str(uuid4()),
            "snapshotId": self.frame,
            "tradeId": None,
            "expectedRevision": None,
            "bookId": book,
            "boundaryAt": None,
            "coverageFrom": first,
            "coverageTo": last,
            "quantity": quantity,
            "reason": "Synthetic durable PPA HTTP qualification",
            "memo": "",
            "booking": trade_booking(),
            "terms": selected_terms,
        }
        return body

    def book(
        self,
        selected_terms: dict[str, Any],
        first: str,
        last: str,
        book: str | None = None,
        quantity: str = "80",
    ):
        """Book PPA terms once; return the outcome and request body.

        Args:
            selected_terms: PPA terms to book.
            first: Coverage start.
            last: Coverage end.
            book: Book id; defaults to the second synthetic book.
            quantity: Contract quantity.

        Returns:
            The booking response and the request body sent.
        """
        body = self.booking_request(selected_terms, first, last, book, quantity)
        return self.client.call("ppa/book", body), body

    def book_resuming(
        self,
        selected_terms: dict[str, Any],
        first: str,
        last: str,
        book: str | None = None,
        quantity: str = "80",
    ):
        """Integration recovery check, distinct from the single-request benchmark.

        Each client attempt cancels before the server's unchanged20s deadline.
        Retry only transport timeout, with the exact original operation/terms.
        A structured refusal or any other server error remains a failed check.

        Args:
            selected_terms: PPA terms to book.
            first: Coverage start.
            last: Coverage end.
            book: Book id; defaults to the second synthetic book.
            quantity: Contract quantity.

        Returns:
            The booking response and the request body sent.

        Raises:
            TimeoutError: When the twelfth attempt also times out.
        """
        body = self.booking_request(selected_terms, first, last, book, quantity)
        for attempt in range(12):
            try:
                return self.client.call("ppa/book", body, timeout=15), body
            except TimeoutError:
                if attempt == 11:
                    raise
                print(
                    f"Resume immutable PPA booking after client cancellation: attempt {attempt + 2} of12",
                    flush=True,
                )


def check_http_reuse(fixture: HttpFixture):
    """Two durable trade bindings share one covered unit calculation in one request.

    Args:
        fixture: Preview sessions that load inputs, book and preview.

    Returns:
        The reuse report, with work counts on success or the error on a
            qualification miss.
    """
    report = {
        "instruments": 1,
        "bindings": 2,
        "sides": 5,
        "scenarios": 1,
        "scope": "explicit_trade_subset",
    }
    try:
        fixture.load(60, "2031-11-01", "2031-12-01")
        selected = terms(fixture.manifest)
        first, last = "2031-11-02T04:00:00Z", "2031-11-03T05:00:00Z"
        trades = [
            fixture.book(selected, first, last, quantity=mw)[0]["tradeId"]
            for mw in ("80", "20")
        ]
        result = fixture.preview(
            selected, scope="trades", ids=trades, known=fixture.cutoff()
        )
        oracle, cells, _, _ = expected_value(
            "2031-11-02", "2031-11-03", "America/New_York", contract_mw=100
        )
        assert (
            fraction(result["valueExcludingOverdue"]) == oracle
            and fraction(result["completePv"]) == oracle
        )
        assert (
            len(result["bindings"]) == 2
            and len({b["instrumentId"] for b in result["bindings"]}) == 1
        )
        assert (
            result["scope"]["scope"] == "trades" and result["scope"]["explicitSubset"]
        )
        assert set(result["scope"]["selectedIds"]) == set(trades)
        assert (
            result["work"]["unitValuations"] == 1
            and result["work"]["reusedUnitValues"] == 1
        )
        assert (
            result["work"]["uniqueSideCalculations"] == 5
            and result["work"]["rowEvaluations"] == 5 * cells
        )
        report.update(
            status="passed",
            work=result["work"],
            expectedValue={
                "numerator": str(oracle.numerator),
                "denominator": str(oracle.denominator),
            },
        )
    except Exception as error:  # noqa: BLE001 - the harness records any failure and reports it
        report.update(
            status="qualification_miss", error=f"{type(error).__name__}: {error}"
        )
    print("PPA_HTTP_REUSE=" + json.dumps(report, sort_keys=True), flush=True)
    return report


def retained_storage(query: Callable[[Any], Any]):
    """Application-visible content counts and allocated bytes, including TOAST/indexes.

    Args:
        query: Runs SQL on the preview database and returns its text result.

    Returns:
        Row count, table-and-TOAST bytes and index bytes keyed by schedule table.
    """
    tables = (
        "side_schedules",
        "side_schedule_rows",
        "side_schedule_edges",
        "side_schedule_bindings",
        "side_schedule_roots",
        "side_schedule_grids",
    )
    result = {}
    for table in tables:
        count, table_bytes, index_bytes = query(f"""SELECT count(*),
            pg_table_size('trading.{table}'::regclass),
            pg_indexes_size('trading.{table}'::regclass) FROM trading.{table};""").split(
            "|"
        )
        result[table] = {
            "rows": int(count),
            "tableAndToastBytes": int(table_bytes),
            "indexBytes": int(index_bytes),
        }
    return result


def storage_delta(before: dict[str, dict[str, int]], after: dict[str, dict[str, int]]):
    """Return per-table metric differences between two storage readings.

    Args:
        before: Storage reading taken before booking.
        after: Storage reading taken after booking.

    Returns:
        Each table's metrics in `after` minus those in `before`.
    """
    return {
        table: {metric: values[metric] - before[table][metric] for metric in values}
        for table, values in after.items()
    }


def run_benchmark(
    fixture: HttpFixture, query: Callable[..., Any], api_pid: int | None, dotnet
):
    """Run the reuse check and timed hourly and quarter-hour PPA workloads.

    Args:
        fixture: Preview sessions that load inputs, book and preview.
        query: Runs SQL on the preview database and returns its text result.
        api_pid: Process id of the owned API that is sampled and hashed.
        dotnet: Path of the dotnet executable whose SDK version is reported.

    Returns:
        The benchmark report with environment, reuse check and workload results.
    """
    from tools.benchmark_interval_series import environment

    metadata = environment(query, dotnet)
    metadata["apiArtifacts"] = api_artifacts(api_pid)
    report = {
        "schema": "ppa_full_http_base_v2",
        "environment": metadata,
        "measuredAtUtc": datetime.now(UTC).isoformat(),
        "requestTimeoutSeconds": 20,
        "protocol": "One measured full HTTP book preview per workload after the short qualification suite, audited input upload and durable booking. The service/JIT is therefore warm; each preview has fresh request-owned economic preparation. Includes current authorization, exact context admission, database reads, preparation, valuation, serialization, transfer and JSON parsing. No cross-request economic reuse.",
        "memory": "Server allocation delta is process-wide. A client daemon samples the owned API RSS every 100 ms during the preview, including boundary samples; its maximum is a sampled peak, not an OS high-water mark. The report includes target frequency, sample count and maximum observed gap. Completion RSS is a sample. A positive .NET peak working set is a process-lifetime high-water mark; zero is reported as unavailable.",
        "comparability": "Hourly uses the managed Eastern weekday 07-23 baseline. Quarter-hour uses explicitly pinned Central weekday 06-22 and an ERCOT 15-minute source, required by unchanged collected-source compatibility. Both are independently counted with their declared native clocks; no provider actuals are present in these future workloads.",
        "reuseCheck": check_http_reuse(fixture),
        "results": [],
    }
    for minutes, years in [(60, 20), (15, 10)]:
        first = "2031-11-01"
        last = f"{2031 + years}-11-01"
        config = fixture.manifest["ppaBookings"]["workloads"][str(minutes)]
        oracle, cells, hours, peak = expected_value(
            first, last, config["zone"], minutes, config["peakStart"]
        )
        result = {
            "name": f"{years}y_{minutes}m",
            "from": first,
            "to": last,
            "clock": config["clock"],
            "peakStartHour": config["peakStart"],
            "years": years,
            "months": 12 * years,
            "instruments": 1,
            "bindings": 1,
            "books": 1,
            "sides": 5,
            "scenarios": 1,
            "nativeIntervals": cells,
            "rowEvaluationsExpected": 5 * cells,
            "uniqueEnergyBlockContracts": 24 * years,
            "certificateVintageContracts": 12 * years,
            "elapsedHours": str(hours),
            "peakHours": str(peak),
            "expectedValue": {
                "numerator": str(oracle.numerator),
                "denominator": str(oracle.denominator),
            },
        }
        try:
            result["stage"] = "audited_input_upload"
            uploaded = fixture.load(minutes, first, last)
            assert uploaded == cells
            selected = terms(fixture.manifest, minutes, first, last)
            start, end = (
                instant(midnight(day, config["zone"])) for day in (first, last)
            )
            result["stage"] = "durable_booking"
            before_storage = retained_storage(query)
            booking_started = time.perf_counter()
            try:
                _booked, body = fixture.book(
                    selected,
                    start,
                    end,
                    book=f"d1000000-0000-0000-0000-{3 if minutes == 60 else 4:012}",
                )
            finally:
                result["durableBookingSeconds"] = time.perf_counter() - booking_started
            after_storage = retained_storage(query)
            result["retainedStorageDelta"] = storage_delta(
                before_storage, after_storage
            )
            result["retainedStorageScope"] = (
                "Changes in shared schedule content tables during this booking, including TOAST and indexes; excludes source series, trade/publication protocol tables and other process memory"
            )
            known = fixture.cutoff()
            result["stage"] = "full_http_preview"
            sampler = ProcessRssSampler(api_pid)
            try:
                with sampler:
                    started = time.perf_counter()
                    try:
                        value = fixture.preview(
                            selected, scope="books", ids=[body["bookId"]], known=known
                        )
                    finally:
                        result["fullHttpSeconds"] = time.perf_counter() - started
            finally:
                result["rssSampling"] = sampler.report()
                result["sampledPeakResidentBytes"] = result["rssSampling"][
                    "sampledPeakResidentBytes"
                ]
                result["completionResidentBytes"] = result["rssSampling"][
                    "completionResidentBytes"
                ]
            assert fraction(value["valueExcludingOverdue"]) == oracle
            assert result["fullHttpSeconds"] < 20, (
                "Full HTTP wall time exceeds the 20-second request contract"
            )
            assert fraction(value["completePv"]) == oracle
            assert (
                len(value["bindings"]) == 1
                and value["work"]["unitValuations"] == 1
                and value["work"]["uniqueSideCalculations"] == 5
            )
            assert value["work"]["rowEvaluations"] == 5 * cells
            assert all(not s["measures"]["rows"] for s in value["bindings"][0]["sides"])
            assert result["rssSampling"]["status"] == "sampled", (
                "RSS observation was incomplete"
            )
            measurement = dict(value["measurement"])
            dotnet_peak = measurement.pop("peakWorkingSetBytes")
            measurement["dotnetProcessLifetimePeakWorkingSetBytes"] = (
                dotnet_peak if dotnet_peak > 0 else None
            )
            measurement["dotnetPeakWorkingSetStatus"] = (
                "available" if dotnet_peak > 0 else "unavailable"
            )
            result.update(
                status="passed",
                stage="complete",
                work=value["work"],
                measurement=measurement,
                receiptSnapshot=value["receipt"]["snapshot"],
            )
        except Exception as error:  # noqa: BLE001 - the harness records any failure and reports it
            result.update(
                status="qualification_miss", error=f"{type(error).__name__}: {error}"
            )
        report["results"].append(result)
        print("PPA_HTTP_WORKLOAD=" + json.dumps(result, sort_keys=True), flush=True)
    print("PPA_HTTP_BENCHMARK=" + json.dumps(report, sort_keys=True), flush=True)
    return report
