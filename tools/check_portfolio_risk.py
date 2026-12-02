"""Mixed portfolio risk checks in the caller's disposable synthetic preview."""

from __future__ import annotations

import json
import re
from collections import Counter, defaultdict
from collections.abc import Callable
from copy import deepcopy
from fractions import Fraction
from typing import TYPE_CHECKING, Any
from uuid import uuid4

from tools.preview_client import initial_frame
from tools.synthetic_side_calendars import all_dates_policy

if TYPE_CHECKING:
    from tools.preview_client import PreviewClient

AMOUNTS = ("base", "up", "down", "upPnl", "downPnl", "delta", "gamma")
VIEW = {
    "mode": "trades",
    "bookIds": [],
    "portfolioIds": [],
    "groupBy": [],
    "measures": [],
    "pivotConvention": None,
}
UI_CAPABILITIES = {
    "canRunDealRisk",
    "canBook",
    "canAmendTrades",
    "bookingUnavailableReason",
}


def financial(report: dict[str, Any]):
    """Returns the report without UI flags or cache-sensitive work counters.

    Args:
        report: Portfolio risk report to compare across runs.

    Returns:
        A deep copy without UI capability flags and physical curve-graph work counters.
    """
    result = deepcopy(
        {key: value for key, value in report.items() if key not in UI_CAPABILITIES}
    )

    # Numerical memoization changes physical work across process/cache histories.
    # Keep financial evidence, topology, scenarios and unit-pricer counts exact.
    def physical(work, fields: tuple[str, str, str, str]):
        for field in fields:
            value = work.pop(field)
            assert type(value) is int and value >= 0, (field, value)

    physical(
        result["work"],
        (
            "rebuiltCurveNodes",
            "reusedCurveNodes",
            "curveGraphEvaluatedNodes",
            "curveGraphReusedReads",
        ),
    )
    for scenario in result["connectedScenarios"]:
        physical(
            scenario["work"],
            (
                "evaluatedNodes",
                "reusedReads",
                "affectedNodes",
                "traversedAffectedEdges",
            ),
        )
    return result


def identity(row: dict[str, Any]):
    """Returns the row's trade and binding identity.

    Args:
        row: Holding or risk position row.

    Returns:
        The `(tradeId, bindingId)` pair.
    """
    return row["tradeId"], row["bindingId"]


def partition(row: dict[str, Any]):
    """Returns the row's measure, book, currency and unit partition key.

    Args:
        row: Risk position or total row.

    Returns:
        Tuple of measure, book id, canonical currency JSON, delta unit and gamma unit.
    """
    values = row["values"]
    return (
        row["measure"],
        row["bookId"],
        json.dumps(values["currencyReference"], sort_keys=True),
        values["deltaUnit"],
        values["gammaUnit"],
    )


def rounded(value: Fraction, places: int):
    """Independent exact nearest-even display oracle; no floating point.

    Args:
        value: Exact amount to round.
        places: Number of decimal places to keep.

    Returns:
        `value` rounded half to even at `places` decimals.
    """
    scale = 10**places
    whole, remainder = divmod(abs(value.numerator) * scale, value.denominator)
    if (
        remainder * 2 > value.denominator
        or remainder * 2 == value.denominator
        and whole % 2
    ):
        whole += 1
    return Fraction(-whole if value < 0 else whole, scale)


def reconcile(
    report: dict[str, Any],
    holdings: dict[str, Any],
    check: Callable[..., None],
    label: str,
):
    """Checks the report retains every holding and reconciles exact factor totals.

    Args:
        report: Portfolio risk report under test.
        holdings: Blotter read whose holdings the report must cover.
        check: Asserts a named condition and prints its pass line.
        label: Prefix naming this report in check messages.
    """
    rows = {identity(row): row for row in holdings["holdings"]}
    check(
        label + " retains every selected binding and the shared financial context",
        report["context"] == holdings["context"]
        and report["work"]["positionCount"] == len(rows)
        and {identity(row) for row in report["inputs"]["positions"]} == set(rows)
        and len(report["inputs"]["positions"]) == len(rows),
    )
    check(
        label
        + " retains every main and supplemental market with its exact observation pins",
        len(report["inputs"]["markets"]) > 1
        and all(
            market["observations"] and market["snapshotId"] and market["definitions"]
            for market in report["inputs"]["markets"]
        ),
    )
    check(
        label + " declares a display-only rounding policy beside exact amounts",
        report["displayPolicy"]
        == {
            "implementation": "risk_decimal_display_v1",
            "decimalPlaces": 12,
            "tieRule": "to_even",
        },
    )
    for factor in report["factors"]:
        positions = factor["positions"]
        check(
            label + " contains exactly one row per holding under each common factor",
            len(positions) == len(rows)
            and {identity(row) for row in positions} == set(rows),
        )
        sums = defaultdict(lambda: {field: Fraction(0) for field in AMOUNTS})
        h = Fraction(factor["bump"])
        for position in positions:
            values = {field: Fraction(position["values"][field]) for field in AMOUNTS}
            for field in AMOUNTS:
                sums[partition(position)][field] += values[field]
            assert values["upPnl"] == values["up"] - values["base"], (
                label + " up change"
            )
            assert values["downPnl"] == values["down"] - values["base"], (
                label + " down change"
            )
            assert values["delta"] == (values["up"] - values["down"]) / (2 * h), (
                label + " delta"
            )
            assert values["gamma"] == (
                values["up"] + values["down"] - 2 * values["base"]
            ) / (h * h), label + " gamma"
        totals = factor["totals"]
        check(
            label
            + " exact book totals reconcile holdings without merging valuation measures or currencies",
            len({partition(row) for row in totals}) == len(totals)
            and {partition(row) for row in totals} == set(sums)
            and all(
                {field: Fraction(row["values"][field]) for field in AMOUNTS}
                == sums[partition(row)]
                for row in totals
            ),
        )
        for row in [*positions, *totals]:
            assert row["measureLabel"] and row["values"]["currency"], (
                label + " measure and currency labels"
            )
            for field in AMOUNTS:
                display = row["values"]["display"][field]
                assert isinstance(display, str) and re.fullmatch(
                    r"-?\d+(?:\.\d+)?", display
                ), label + " decimal display"
                assert Fraction(display) == rounded(
                    Fraction(row["values"][field]), 12
                ), label + " exact display rounding"
        check(
            label
            + " base/up/down and derivative values remain exact while display uses declared precision"
        )


def run_checks(Client, check, run_worker, query=None):
    """Runs the mixed portfolio risk checks over the futures and swaps fixture.

    Args:
        Client: Preview client class; each instance is a separate session.
        check: Asserts a named condition and prints its pass line.
        run_worker: Runs the risk worker once to process queued jobs.
        query: Runs SQL on the preview database; None skips the hidden-trade checks.
    """
    risk = Client()
    risk.bootstrap()
    risk.call("profile", {"profile": "risk"})
    frame = initial_frame(risk.call("workspace"), "2020-12-18")
    context = {
        "snapshotId": frame["id"],
        "convention": "trading_workspace_v1",
        "knowledgeMode": "current",
    }
    holdings = risk.call("trading/blotter", {"context": context, "view": VIEW})
    check(
        "portfolio fixture contains all eight futures and sixteen monthly/daily swaps",
        Counter(row["instrumentType"] for row in holdings["holdings"])
        == {"future": 8, "financial_swap": 16}
        and len({row["definitionRevisionId"] for row in holdings["holdings"]}) > 1,
    )
    retained = {
        **context,
        "knowledgeMode": "retained",
        "contextId": holdings["context"]["contextId"],
    }
    catalog = risk.call(
        "portfolio/risk/catalog",
        {"context": retained, "bookIds": [], "portfolioIds": []},
    )
    check(
        "portfolio factor discovery uses the same retained trading context and explicit pricing policies",
        catalog["context"] == holdings["context"]
        and catalog["convention"] == "portfolio_instrument_repricing_v1"
        and catalog["numericalPolicy"] == "exact_rational_portfolio_repricing_v1"
        and catalog["pricingPolicy"],
    )
    factor = next(
        f
        for f in catalog["factors"]
        if "future" in f["curves"] and f["deliveryFrom"] == "2021-01-01"
    )
    daily_factor = next(
        f
        for f in catalog["factors"]
        if "daily_gas" in f["curves"] and f["deliveryFrom"] == "2021-01-01"
    )
    request = {
        "context": retained,
        "bookIds": [],
        "portfolioIds": [],
        "detail": "holdings",
        "convention": catalog["convention"],
        "numericalPolicy": catalog["numericalPolicy"],
        "pricingPolicy": catalog["pricingPolicy"],
        "stress": [],
        "bumps": [
            {
                "factor": factor["factor"],
                "size": "0.1",
                "convention": catalog["bumpConvention"],
            }
        ],
    }
    result = risk.call("portfolio/risk", request)
    reconcile(result, holdings, check, "Mixed portfolio risk")
    from tools.check_joint_risk import run_checks as check_joint

    check_joint(risk, request, result, run_worker, check)
    check_trade_selection(
        risk, retained, holdings, request, result, check, run_worker, query
    )
    rows = {identity(row): row for row in holdings["holdings"]}
    check(
        "portfolio risk keeps futures execution P&L separate from swap PV",
        {row["measure"] for row in result["factors"][0]["totals"]}
        == {"futures_execution_pnl", "swap_present_value"},
    )
    for position in result["factors"][0]["positions"]:
        holding = rows[identity(position)]
        expected = (
            holding["executionPnl"]
            if holding["instrumentType"] == "future"
            else holding["presentValue"]
        )
        assert Fraction(position["values"]["base"]) == Fraction(expected), (
            "Base risk must use normal holding valuation"
        )
        if holding["instrumentType"] == "future":
            assert Fraction(position["values"]["delta"]) == Fraction(
                holding["quantity"]
            ), "Independent futures quantity oracle"
    check(
        "unchanged risk bases reconcile normal futures P&L and swap PV without an alternate pricing formula"
    )
    declared = {f["seriesId"] for f in catalog["factors"]}
    unheld = next(
        f for f in catalog["availableFactors"] if f["seriesId"] not in declared
    )
    unheld_request = {
        **request,
        "bumps": [{**request["bumps"][0], "factor": unheld["factor"]}],
    }
    untouched = risk.call("portfolio/risk", unheld_request)
    check(
        "an available unheld factor returns explicit zero risk for every holding without extra unit valuations",
        untouched["work"]["unitPricerCalls"] == untouched["work"]["uniqueValuations"]
        and len(untouched["factors"][0]["positions"]) == len(rows)
        and all(
            row["values"]["base"] == row["values"]["up"] == row["values"]["down"]
            and all(
                Fraction(row["values"][field]) == 0
                for field in ("upPnl", "downPnl", "delta", "gamma")
            )
            for row in untouched["factors"][0]["positions"]
        ),
    )
    irrelevant_stress = {
        "factor": unheld["factor"],
        "size": "0.2",
        "convention": catalog["stressConvention"],
    }
    unheld_stress = risk.call(
        "portfolio/risk", {**request, "stress": [irrelevant_stress]}
    )
    check(
        "a temporary unheld-factor stress preserves the explicit scenario while leaving held financial values unchanged",
        unheld_stress["scenario"]["depth"] == 1
        and unheld_stress["factors"][0]["positions"]
        == result["factors"][0]["positions"]
        and unheld_stress["factors"][0]["totals"] == result["factors"][0]["totals"],
    )
    daily = risk.call(
        "portfolio/risk",
        {
            **request,
            "bumps": [{**request["bumps"][0], "factor": daily_factor["factor"]}],
        },
    )
    reconcile(daily, holdings, check, "Daily supplemental quote risk")
    affected = []
    for position in daily["factors"][0]["positions"]:
        holding = rows[identity(position)]
        values = position["values"]
        if holding["curve"] == "daily_gas":
            affected.append(position)
            expected = Fraction(holding["quantity"]) / 31
            assert Fraction(values["delta"]) == expected, (
                "One of 31 equally weighted daily observations"
            )
            assert (
                Fraction(values["upPnl"]) == expected / 10
                and Fraction(values["downPnl"]) == -expected / 10
            )
        else:
            assert all(
                Fraction(values[field]) == 0
                for field in ("upPnl", "downPnl", "delta", "gamma")
            ), "Unrelated holdings retain explicit zero risk"
            assert values["base"] == values["up"] == values["down"], (
                "Unrelated holding values stay unchanged"
            )
    check(
        "one daily quote shocks its four held swaps with exact quantity/31 risk and leaves other holdings unchanged",
        len(affected) == 4 and any("/" in row["values"]["delta"] for row in affected),
    )
    summary = risk.call("portfolio/risk", {**request, "detail": "books"})
    check(
        "mixed book-only results reconcile the complete holding report",
        summary["detail"] == "Books"
        and summary["factors"][0]["positions"] == []
        and summary["factors"][0]["totals"] == result["factors"][0]["totals"],
    )
    shift = {
        "factor": factor["factor"],
        "size": "0.2",
        "convention": catalog["stressConvention"],
    }
    parent_request = {**request, "stress": [shift]}
    parent = risk.call("portfolio/risk", parent_request)
    child = risk.call(
        "portfolio/risk", {**request, "stress": [shift, {**shift, "size": "-0.05"}]}
    )
    reconcile(child, holdings, check, "Nested mixed risk")
    check(
        "mixed nested contexts preserve distinct parents under the original financial pins",
        parent["scenario"]["depth"] == 1
        and child["scenario"]["depth"] == 2
        and child["scenario"]["parentId"] == parent["scenario"]["id"]
        and parent["context"] == child["context"] == result["context"],
    )
    originals = {identity(row): row for row in result["factors"][0]["positions"]}
    for position in child["factors"][0]["positions"]:
        holding = rows[identity(position)]
        if holding["instrumentType"] == "future":
            assert Fraction(position["values"]["base"]) == Fraction(
                originals[identity(position)]["values"]["base"]
            ) + Fraction(holding["quantity"]) * Fraction("0.15")
    check(
        "leaving nested stresses restores exact parent and original results without modifying normal valuations",
        financial(risk.call("portfolio/risk", parent_request)) == financial(parent)
        and financial(risk.call("portfolio/risk", request)) == financial(result)
        and risk.call("trading/blotter", {"context": retained, "view": VIEW})
        == holdings,
    )
    for field in ("pricingPolicy", "convention", "numericalPolicy"):
        invalid = deepcopy(request)
        del invalid[field]
        risk.call("portfolio/risk", invalid, expected=422)
    invalid_policy = deepcopy(request)
    del invalid_policy["pricingPolicy"]["swapConvention"]
    risk.call("portfolio/risk", invalid_policy, expected=422)
    risk.call(
        "portfolio/risk",
        {
            **request,
            "context": {**retained, "convention": "contract_lot_execution_pnl_v2"},
        },
        expected=422,
    )
    check(
        "generic risk rejects missing policies and a product-specific context instead of supplying financial defaults"
    )
    operation = {"requestId": str(uuid4()), "request": parent_request}
    job = risk.call("portfolio/risk/jobs", operation)
    check(
        "mixed queued risk captures all holdings under the same retained context",
        job["state"] == "queued" and job["context"] == parent["context"],
    )
    check(
        "mixed queue retries retain the original run identity",
        risk.call("portfolio/risk/jobs", operation)["id"] == job["id"],
    )
    risk.call("portfolio/risk/jobs", {**operation, "request": request}, expected=409)
    risk.call(
        "market/context",
        {
            "effectiveOn": "2020-12-17",
            "knownAt": None,
            "mode": "current",
            "selection": "latest_correction",
        },
    )
    run_worker()
    completed = risk.call("portfolio/risk/jobs/" + job["id"])
    check(
        "mixed worker completes despite a later UI date selection",
        completed["state"] == "completed" and completed["context"] == parent["context"],
    )
    report = completed["result"]
    check(
        "mixed immediate and worker results match exact holdings, totals, contexts, market receipts and unit pricing work",
        financial(report) == financial(parent),
    )
    recent = risk.call("portfolio/risk/jobs")
    check(
        "mixed queued receipts remain discoverable without embedding financial results",
        any(
            item["id"] == job["id"] and item["requestId"] == operation["requestId"]
            for item in recent
        )
        and all(item.get("result") is None for item in recent),
    )
    stopped = risk.call("portfolio/risk/jobs/" + job["id"] + "/cancel", {})
    check(
        "completed mixed risk remains readable after a later cancellation request",
        stopped["state"] == "completed" and stopped["result"] == report,
    )
    trader = Client()
    trader.bootstrap()
    trader.call("profile", {"profile": "trader"})
    trader.call("portfolio/risk/jobs/" + job["id"], expected=403)
    trader.call("portfolio/risk/jobs", expected=403)
    check("mixed risk receipts and history require the same current scenario authority")
    risk.call("market/current", {})
    invalid = deepcopy(request)
    invalid["convention"] = "shared_input_repricing_v1"
    failure = risk.call(
        "portfolio/risk/jobs",
        {"requestId": str(uuid4()), "request": invalid},
        expected=422,
    )
    check(
        "retired futures-only report conventions cannot enter the portfolio queue",
        failure["code"] == "risk_convention",
    )
    check(
        "job history exposes only the current portfolio operation contract",
        all(
            item["convention"] == catalog["convention"]
            for item in risk.call("portfolio/risk/jobs")
        ),
    )


def book_supplemental_swap(
    client: PreviewClient, frame: dict[str, Any], book_id: str, manifest: dict[str, Any]
):
    """Books a daily gas swap on a supplemental market; returns its index and trade.

    Args:
        client: Preview API client with trading authority.
        frame: Workspace frame whose snapshot the booking uses.
        book_id: Book that receives the swap.
        manifest: Preview manifest; the index must not be on its main revision.

    Returns:
        The selected `daily_gas` swap index and the booking response.
    """
    from tools.preview_fixture import trade_booking

    swap_context = {
        "snapshotId": frame["id"],
        "convention": "independent_side_financial_swap_v2",
        "knowledgeMode": "current",
    }
    swap_catalog = client.call("swaps/catalog", swap_context)
    index = next(i for i in swap_catalog["indices"] if i["curve"] == "daily_gas")
    assert index["definitionRevisionId"] != manifest["revisionId"]
    assert any(b["id"] == book_id for b in swap_catalog["books"])
    payment = {
        "frequency": "monthly",
        "rule": "days_after_period_end",
        "days": 1,
        "dayOfMonth": None,
        "dayBasis": "calendar_days",
        "shortMonth": None,
        "adjustment": "unadjusted",
        "calendar": None,
        "implementation": "monthly_payment_date_rules_v1",
    }
    delivery = {"deliveryFrom": "2021-01-01", "deliveryTo": "2021-02-01"}
    terms = {
        **swap_context,
        **trade_booking(),
        "operationId": str(uuid4()),
        "bookId": book_id,
        "definitionRevisionId": index["definitionRevisionId"],
        "commodity": index["commodity"],
        "quantity": "100",
        "fixedCoefficient": "-1",
        "discounting": False,
        "fixed": {
            "calendarPolicy": all_dates_policy(observation=False),
            "price": "3",
            "currency": index["currencyCode"],
            **delivery,
            "paymentSchedule": payment,
        },
        "floating": {
            "calendarPolicy": all_dates_policy(observation=True),
            "spread": "0",
            "settlement": {
                "mode": "curve_target",
                "index": None,
                "projectionPolicy": None,
            },
            "curve": index["curve"],
            "index": index["index"],
            "currency": index["currencyCode"],
            **delivery,
            "paymentSchedule": payment,
            "resetFrequency": "daily",
            "averagingMethod": "arithmetic",
        },
    }
    booked = client.call("swaps/book", terms)
    return index, booked


def run_supplemental_scope(
    Client: type,
    check: Callable[..., None],
    query: Callable[[str], Any],
    manifest: dict[str, Any],
    run_worker: Callable[[], None],
):
    """One held supplemental partition must not require an unheld primary graph.

    Args:
        Client: Preview client class; each instance is a separate session.
        check: Asserts a named condition and prints its pass line.
        query: Runs SQL on the preview database to publish the new book.
        manifest: Preview manifest naming the catalog and main revision.
        run_worker: Runs the risk worker once to process queued jobs.
    """
    book_id = str(uuid4())
    catalog_id = manifest["catalogId"]
    query(f"""BEGIN;
        SELECT 1 FROM security.epoch FOR UPDATE;
        WITH publication AS (
          INSERT INTO trading.publications
          SELECT '{catalog_id}',coalesce(max(publication_order),0)+1,pg_current_xact_id()
          FROM trading.publications WHERE catalog_id='{catalog_id}'
          RETURNING publication_order
        )
        INSERT INTO trading.books
          SELECT '{catalog_id}','{book_id}','d0000000-0000-0000-0000-000000000001',
            'Supplemental scope',publication_order,'2020-01-01T00:00:00Z' FROM publication;
        COMMIT;""")
    client = Client()
    client.bootstrap()
    client.call("profile", {"profile": "trader"})
    frame = initial_frame(client.call("workspace"), "2020-12-18")
    index, booked = book_supplemental_swap(client, frame, book_id, manifest)
    client.call("profile", {"profile": "risk"})
    context = {
        "snapshotId": frame["id"],
        "convention": "trading_workspace_v1",
        "knowledgeMode": "current",
    }
    holdings = client.call(
        "trading/blotter", {"context": context, "view": {**VIEW, "bookIds": [book_id]}}
    )
    assert (
        len(holdings["holdings"]) == 1
        and holdings["holdings"][0]["tradeId"] == booked["tradeId"]
    )
    retained = {
        **context,
        "knowledgeMode": "retained",
        "contextId": holdings["context"]["contextId"],
    }
    catalog = client.call(
        "portfolio/risk/catalog",
        {"context": retained, "bookIds": [book_id], "portfolioIds": []},
    )
    factor = next(
        f
        for f in catalog["factors"]
        if "daily_gas" in f["curves"] and f["deliveryFrom"] == "2021-01-01"
    )
    request = {
        "context": retained,
        "bookIds": [book_id],
        "portfolioIds": [],
        "detail": "holdings",
        "stress": [],
        "convention": catalog["convention"],
        "numericalPolicy": catalog["numericalPolicy"],
        "pricingPolicy": catalog["pricingPolicy"],
        "bumps": [
            {
                "factor": factor["factor"],
                "size": "0.1",
                "convention": catalog["bumpConvention"],
            }
        ],
    }
    report = client.call("portfolio/risk", request)
    check(
        "supplemental-only book retains its held graph without inventing a primary valuation partition",
        report["snapshotId"] == frame["id"]
        and report["context"] == holdings["context"]
        and report["work"]["positionCount"] == 1
        and {m["definitions"]["revisionId"] for m in report["inputs"]["markets"]}
        == {index["definitionRevisionId"]}
        and {m["revisionId"] for m in report["inputs"]["connectedMarkets"]}
        == {index["definitionRevisionId"]},
    )
    position = report["factors"][0]["positions"][0]
    values = position["values"]
    check(
        "supplemental-only daily risk uses normal PV and an independent quantity/31 sensitivity",
        position["tradeId"] == booked["tradeId"]
        and position["measure"] == "swap_present_value"
        and Fraction(values["base"])
        == Fraction(holdings["holdings"][0]["presentValue"])
        and Fraction(values["delta"]) == Fraction(100, 31)
        and Fraction(values["gamma"]) == 0
        and Fraction(values["upPnl"]) == Fraction(10, 31)
        and Fraction(values["downPnl"]) == -Fraction(10, 31),
    )
    operation = {"requestId": str(uuid4()), "request": request}
    job = client.call("portfolio/risk/jobs", operation)
    assert client.call("portfolio/risk/jobs", operation)["id"] == job["id"]
    run_worker()
    completed = client.call("portfolio/risk/jobs/" + job["id"])
    check(
        "supplemental-only immediate and queued results preserve the same complete financial manifest",
        completed["state"] == "completed"
        and financial(completed["result"]) == financial(report),
    )
    from tools.check_joint_risk import run_partition_checks

    run_partition_checks(client, request, manifest["revisionId"], run_worker, check)


def check_trade_selection(
    risk, context, holdings, request, whole, check, run_worker, query
):
    """Exact selected trades, before pricing, with the same bindings and retained scope.

    Args:
        risk: Preview client signed in with the risk profile.
        context: Retained trading context for scope and catalog reads.
        holdings: Blotter read of every holding in that context.
        request: Whole-book portfolio risk request to narrow by trade.
        whole: Whole-book risk report the subset must match.
        check: Asserts a named condition and prints its pass line.
        run_worker: Runs the risk worker once to process queued jobs.
        query: Runs SQL on the preview database; None skips the hidden-trade checks.
    """
    choices = risk.call(
        "portfolio/risk/scope",
        {
            "context": context,
            "bookIds": [],
            "portfolioIds": [],
            "tradeIds": None,
            "offset": 0,
            "limit": 2,
        },
    )
    held = {row["tradeId"]: row for row in holdings["holdings"]}
    check(
        "Risk trade directory pages trade identities under the same retained context without pricing",
        choices["contextId"] == context["contextId"]
        and choices["snapshotId"] == context["snapshotId"]
        and choices["total"] == len(held)
        and len(choices["trades"]) == 2
        and choices["nextOffset"] == 2,
    )
    positions = whole["factors"][0]["positions"]
    future = next(
        row
        for row in positions
        if held[row["tradeId"]]["instrumentType"] == "future"
        and Fraction(row["values"]["delta"]) != 0
    )
    swap = next(
        row
        for row in positions
        if held[row["tradeId"]]["instrumentType"] == "financial_swap"
    )
    chosen = [future["tradeId"], swap["tradeId"]]
    selected = {**request, "tradeIds": chosen}
    catalog = risk.call(
        "portfolio/risk/catalog",
        {k: selected[k] for k in ("context", "bookIds", "portfolioIds", "tradeIds")},
    )
    assert catalog["context"] == whole["context"]
    subset = risk.call("portfolio/risk", selected)
    check(
        "individual trade risk retains exactly the selected trades and every instrument binding",
        subset["tradeIds"] == chosen
        and {p["tradeId"] for p in subset["inputs"]["positions"]} == set(chosen)
        and sorted(subset["factors"][0]["positions"], key=identity)
        == sorted((p for p in positions if p["tradeId"] in chosen), key=identity),
    )
    page = risk.call(
        "portfolio/risk/scope",
        {
            "context": context,
            "bookIds": [],
            "portfolioIds": [],
            "tradeIds": chosen,
            "offset": 0,
            "limit": 1,
        },
    )
    check(
        "selected trades remain identified independently of the current directory page",
        len(page["trades"]) == 1
        and {t["tradeId"] for t in page["selectedTrades"]} == set(chosen),
    )
    for ids in ([], [chosen[0], chosen[0]], [str(uuid4())]):
        failure = risk.call(
            "portfolio/risk/catalog",
            {k: selected[k] for k in ("context", "bookIds", "portfolioIds")}
            | {"tradeIds": ids},
            expected=422,
        )
        assert failure["code"] == "risk_trade_scope", failure
    other_book = next(
        row["bookId"]
        for row in holdings["holdings"]
        if row["bookId"] != future["bookId"]
    )
    failure = risk.call(
        "portfolio/risk/catalog",
        {
            "context": context,
            "bookIds": [other_book],
            "portfolioIds": [],
            "tradeIds": [chosen[0]],
        },
        expected=422,
    )
    check(
        "empty, duplicate, unknown and out-of-book selections refuse instead of becoming whole-book risk",
        failure["code"] == "risk_trade_scope",
    )
    operation = str(uuid4())
    job = risk.call(
        "portfolio/risk/jobs", {"requestId": operation, "request": selected}
    )
    check(
        "queued subset jobs retain the exact requested trade scope",
        job["scope"]["tradeIds"] == chosen,
    )
    assert (
        risk.call("portfolio/risk/jobs", {"requestId": operation, "request": selected})[
            "id"
        ]
        == job["id"]
    )
    run_worker()
    done = risk.call("portfolio/risk/jobs/" + job["id"])
    check(
        "selected trade risk replays through the worker with identical financial results",
        done["state"] == "completed"
        and done["scope"]["tradeIds"] == chosen
        and financial(done["result"]) == financial(subset),
    )
    run = str(uuid4())
    first = risk.call(
        "portfolio/risk/jobs",
        {
            "requestId": str(uuid4()),
            "request": request,
            "run": {"id": run, "part": 1, "parts": 2},
        },
    )
    later = risk.call(
        "portfolio/risk/jobs",
        {
            "requestId": str(uuid4()),
            "request": {**request, "tradeIds": None},
            "run": {"id": run, "part": 2, "parts": 2},
        },
    )
    check(
        "a legacy whole-book run prefix admits a later ordinal without changing its retained scope shape",
        "tradeIds" not in first["scope"] and later["scope"] == first["scope"],
    )
    risk.call("portfolio/risk/jobs/" + first["id"] + "/cancel", {})
    risk.call("portfolio/risk/jobs/" + later["id"] + "/cancel", {})
    if query is not None:
        hidden = next(trade for trade in held if trade not in chosen)
        query(
            f"CREATE POLICY synthetic_risk_trade_reference ON trading.trade_references AS RESTRICTIVE FOR SELECT TO openetrm_runtime,openetrm_risk_worker USING(trade_id<>'{hidden}'::uuid);"
        )
        try:
            narrowed = risk.call("portfolio/risk", selected)
            check(
                "an unselected unreadable trade reference cannot block or enter selected trade risk",
                narrowed["factors"][0]["positions"]
                == subset["factors"][0]["positions"],
            )
            unavailable = risk.call(
                "portfolio/risk/scope",
                {
                    "context": context,
                    "bookIds": [],
                    "portfolioIds": [],
                    "tradeIds": None,
                    "offset": 0,
                    "limit": 100,
                },
            )
            check(
                "an unavailable directory identity is visible as unavailable, not erased or assigned zero exposure",
                not unavailable["allAvailable"]
                and any(
                    t["tradeId"] == hidden and not t["available"]
                    for t in unavailable["trades"]
                ),
            )
            rejected = risk.call(
                "portfolio/risk/catalog",
                {
                    "context": context,
                    "bookIds": [],
                    "portfolioIds": [],
                    "tradeIds": [hidden],
                },
                expected=422,
            )
            assert rejected["code"] == "risk_trade_scope"
            rejected = risk.call(
                "portfolio/risk/catalog",
                {"context": context, "bookIds": [], "portfolioIds": []},
                expected=422,
            )
            check(
                "an unreadable selected identity or whole-book scope refuses rather than losing that trade",
                rejected["code"] == "risk_trade_scope",
            )
        finally:
            query(
                "DROP POLICY synthetic_risk_trade_reference ON trading.trade_references;"
            )
