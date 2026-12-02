"""D220: a close that cannot value some positions reports each one and leaves it out of valuation totals and risk runs.

The fixture is the seeded standard example with the custom-curve closes through Dec 31, 2020. By then the
seeded January future has expired. The monthly swaps' January index fixes at Dec 31 noon, but this
fixture publishes no such fixing; these swaps must report index_fixing_missing. The closes after Dec 18
also pin neither the standard projection curves nor their discount rates. The daily swap bundle publishes
its prices and due fixings at Dec 31 only, so the daily swaps share their book totals with monthly swaps the close cannot value. One synthetic
future on the custom monthly NG curve, observed at every close, is booked here to do the same for futures.
Curve shapes state per contract what a curve at that close cannot price, where reading the curve fails.
A scheduled swap (D214) on the standard monthly curve is booked last, so the counts above stay the seeded example's.
"""

import json
from collections import defaultdict
from collections.abc import Callable
from fractions import Fraction
from typing import Any
from uuid import UUID, uuid4, uuid5

from tools.check_blotter_desk_fields import (
    DESK_SUMMARIES,
    MIXED_SUMMARIES,
    SEEDED_DIRECTION,
    SWAP_CONVENTION,
    check_held_targets,
    check_money_totals,
    exact,
    money_view,
    total,
    unvalued,
)
from tools.check_blotter_stream import run_valuation_status_checks as run_stream_checks
from tools.check_portfolio_risk import financial, reconcile
from tools.preview_client import PreviewClient, initial_frame
from tools.preview_fixture import futures_brokers, trade_booking
from tools.seed_preview_positions import BOOKS
from tools.synthetic_side_calendars import all_dates_policy

REASONS = ("source_expired", "missing_observation", "index_fixing_missing")
TRADES = {
    "mode": "trades",
    "bookIds": [],
    "portfolioIds": [],
    "groupBy": [],
    "measures": [],
    "pivotConvention": None,
}
BY_BOOK = {
    **TRADES,
    "mode": "pivot",
    "groupBy": ["book"],
    "measures": ["presentValue", "executionPnl", "tradeCount"],
    "pivotConvention": "trading_blotter_totals_v1",
}
BOOKED = (
    "instrumentType",
    "bookId",
    "curve",
    "contractId",
    "deliveryFrom",
    "deliveryTo",
    "lots",
    "quantity",
    "unit",
    "quantitySpecification",
    "currencyReference",
    "currency",
    "quoteMultiplier",
    "executionPrice",
    "fixedPrice",
    "revision",
)
OPERATIONS = UUID("e1000000-0000-0000-0000-000000000003")


def close_context(frame: dict[str, Any]):
    """The trading context of a close, with current knowledge.

    Args:
        frame: Workspace frame of the close.

    Returns:
        The trading-workspace context at the close's snapshot.
    """
    return {
        "snapshotId": frame["id"],
        "convention": "trading_workspace_v1",
        "knowledgeMode": "current",
    }


def blotter(c, frame, view: dict[str, Any] = TRADES):
    """A Blotter read at a close, and the retained context it was read under.

    Args:
        c: Client that reads the Blotter.
        frame: Workspace frame of the close.
        view: Blotter view to read; trade rows by default.

    Returns:
        The Blotter read and its retained context.
    """
    read = c.call("trading/blotter", {"context": close_context(frame), "view": view})
    return read, {
        **close_context(frame),
        "knowledgeMode": "retained",
        "contextId": read["context"]["contextId"],
    }


def book_key(item: dict[str, Any]):
    """What a book total keeps apart: book, instrument type, quantity specification and currency.

    Args:
        item: Blotter row or book total.

    Returns:
        The grouping key tuple.
    """
    return (
        item["bookId"],
        item["instrumentType"],
        json.dumps(item["quantitySpecification"], sort_keys=True),
        json.dumps(item["currencyReference"], sort_keys=True),
    )


def key(item: dict[str, Any]):
    """Identifies a position by its trade and binding.

    Args:
        item: Position row from a Blotter read or risk report.

    Returns:
        The (trade id, binding id) pair.
    """
    return item["tradeId"], item["bindingId"]


def unvalued_rows(rows: list):
    """The positions a Blotter read reports unvalued, as a risk run lists them: each with the book it is held in.

    Args:
        rows: Holdings of a Blotter read.

    Returns:
        The unvalued positions with their reasons, in position order.
    """
    return sorted(
        (
            {
                "tradeId": r["tradeId"],
                "bindingId": r["bindingId"],
                "bookId": r["bookId"],
                "tradeReference": r["tradeReference"],
                "instrumentType": r["instrumentType"],
                "reason": r["unavailableReason"],
            }
            for r in rows
            if r["unavailableReason"] is not None
        ),
        key=key,
    )


def excluded(report: dict[str, Any]):
    """Returns the positions a risk run excluded, in position order.

    Args:
        report: Risk run report.

    Returns:
        Its excluded positions sorted by trade and binding.
    """
    return sorted(report["excludedPositions"], key=key)


def values(report: dict[str, Any]):
    """Each position's values under a run's first factor.

    Args:
        report: Risk run report.

    Returns:
        The values keyed by (trade id, binding id).
    """
    return {key(p): p["values"] for p in report["factors"][0]["positions"]}


def risk_catalog(c, context: dict[str, Any]):
    """Reads the portfolio risk catalog for every book at `context`.

    Args:
        c: Client that reads the catalog.
        context: Retained trading context to read at.

    Returns:
        The risk catalog.
    """
    return c.call(
        "portfolio/risk/catalog",
        {"context": context, "bookIds": [], "portfolioIds": []},
    )


def ng_factor(choices: dict[str, Any]):
    """The factor of the February contract on the custom monthly NG curve, which every close observes.

    Args:
        choices: Risk catalog listing the factors.

    Returns:
        The factor of the 2021-02 `ng_monthly` contract.
    """
    return next(
        f["factor"]
        for f in choices["factors"]
        if f["curves"] == ["ng_monthly"] and f["deliveryFrom"] == "2021-02-01"
    )


def risk_request(
    choices: dict[str, Any], context: dict[str, Any], factor, books=(), size="0.1"
):
    """A run of one bump on one factor under the policies the catalog offers.

    Args:
        choices: Risk catalog whose convention and policies the run uses.
        context: Retained trading context of the run.
        factor: Factor to bump.
        books: Books to run over; none selects every authorized book.
        size: Bump size.

    Returns:
        The holdings-detail risk run request.
    """
    return {
        "context": context,
        "bookIds": list(books),
        "portfolioIds": [],
        "detail": "holdings",
        "stress": [],
        "convention": choices["convention"],
        "numericalPolicy": choices["numericalPolicy"],
        "pricingPolicy": choices["pricingPolicy"],
        "bumps": [
            {"factor": factor, "size": size, "convention": choices["bumpConvention"]}
        ],
    }


def run_checks(url: str, session=None):
    """Runs the valuation status checks against the preview API at `url`.

    Args:
        url: Base URL of the preview API.
        session: Client to reuse; a new one for `url` when None.

    Returns:
        The client, signed in, for the risk checks to reuse.
    """
    passed = 0

    def check(name: str, condition: bool):
        nonlocal passed
        assert condition, name
        passed += 1
        print("PASS valuation status: " + name, flush=True)

    c = session or PreviewClient(url)
    c.bootstrap()
    c.call("profile", {"profile": "trader"})
    workspace = c.call("workspace")
    dec18, dec31 = (
        initial_frame(workspace, "2020-12-18"),
        initial_frame(workspace, "2020-12-31"),
    )
    futures = {"convention": workspace["futuresConvention"], "knowledgeMode": "current"}
    catalog = c.call("futures/catalog", {**futures, "snapshotId": dec18["id"]})
    ng = next(
        k
        for k in catalog["contracts"]
        if k["curve"] == "ng_monthly" and k["deliveryFrom"] == "2021-02-01"
    )
    booked = c.call(
        "futures/book",
        {
            **futures,
            **trade_booking(),
            **futures_brokers(trade_booking()),
            "snapshotId": dec18["id"],
            "bookId": BOOKS[0],
            "curve": "ng_monthly",
            "contractId": ng["id"],
            "definitionRevisionId": ng["definitionRevisionId"],
            "lots": "3",
            "executionPrice": "3.05",
            "operationId": str(
                uuid5(OPERATIONS, "valuation_status_v1:ng_monthly:2021-02")
            ),
        },
    )

    def report(frame, view: dict[str, Any]):
        return blotter(c, frame, view)[0]

    def partitions(rows):
        groups = defaultdict(list)
        for r in rows:
            groups[book_key(r)].append(r)
        return groups

    def check_totals(name: str, rows, read: dict[str, Any]):
        expected = partitions(rows)
        actual = {book_key(g): g for g in read["groups"]}
        check(
            name + ": book totals keep instrument types, units and currencies apart",
            actual.keys() == expected.keys(),
        )
        check(
            name
            + ": PV and execution P&L add only valued positions; trades count every booked position",
            all(
                exact(g["presentValue"]) == total(expected[k], "presentValue")
                and exact(g["executionPnl"]) == total(expected[k], "executionPnl")
                and g["tradeCount"] == len({r["tradeId"] for r in expected[k]})
                and g["unvaluedPositions"] == unvalued(expected[k])
                for k, g in actual.items()
            ),
        )
        futures_rows = [r for r in rows if r["instrumentType"] == "future"]
        books = {(r["book"], r["currency"]) for r in futures_rows}
        check(
            name
            + ": futures book totals add valued execution P&L and count the positions they leave out",
            len(read["totals"]) == len(books)
            and all(
                exact(t["executionPnl"]) == total(selected, "executionPnl")
                and t["unvaluedPositions"] == unvalued(selected)
                for t in read["totals"]
                for selected in [
                    [
                        r
                        for r in futures_rows
                        if (r["book"], r["currency"]) == (t["book"], t["currency"])
                    ]
                ]
            ),
        )
        check(
            name + ": the report counts every position it leaves out",
            read["unvaluedPositions"] == unvalued(rows),
        )

    late = c.call(
        "trading/workspace",
        {
            "context": close_context(dec31),
            "view": TRADES,
            "bookingCatalog": "directory",
        },
    )["blotter"]
    rows = late["holdings"]
    check("the Blotter reads a close that cannot value every position", len(rows) == 25)
    check(
        "every position states whether the close values it, with a position-specific code",
        all(r["unavailableReason"] in (None, *REASONS) for r in rows),
    )
    check(
        "positions the close cannot value have blank mark, P&L and PV, never zero",
        all(
            r["mark"] is None
            and r["executionPnl"] is None
            and r["presentValue"] is None
            for r in rows
            if r["unavailableReason"]
        ),
    )
    run_stream_checks(c, dec31)
    left_out = [r for r in rows if r["unavailableReason"]]
    check(
        "positions the close cannot value still state their commodity and swap direction, and no mark minus price",
        len(left_out) == 16
        and all(
            r["markMinusPrice"] is None
            and r["commodity"]["code"] in ("test_gas", "test_power")
            and r["direction"]
            == (None if r["instrumentType"] == "future" else SEEDED_DIRECTION)
            for r in left_out
        ),
    )
    expired = [r for r in rows if r["curve"] == "future"]
    check(
        "the January future, expired on Dec 28, 2020, is reported expired rather than failing the read",
        len(expired) == 8
        and all(r["unavailableReason"] == "source_expired" for r in expired),
    )
    monthly = [r for r in rows if r["curve"] in ("base_forward", "hub_power")]
    check(
        "monthly swaps require their due Dec 31 noon index fixing, which this close does not publish",
        len(monthly) == 8
        and all(r["unavailableReason"] == "index_fixing_missing" for r in monthly),
    )
    daily = [r for r in rows if r["curve"] in ("daily_gas", "daily_power")]
    check(
        "daily swaps whose bundle publishes this close are valued",
        len(daily) == 8
        and all(
            r["unavailableReason"] is None and r["presentValue"] is not None
            for r in daily
        ),
    )
    held = next(r for r in rows if r["tradeId"] == booked["tradeId"])
    point = next(
        p
        for p in c.call("evaluate", {"snapshotId": dec31["id"], "curve": "ng_monthly"})[
            "points"
        ]
        if p["deliveryFrom"] == "2021-02-01"
    )
    check(
        "a valued future keeps the price its curve builds without the expired neighbour",
        held["unavailableReason"] is None
        and Fraction(held["mark"]) == Fraction(point["value"]),
    )
    check(
        "its mark minus price is exact against its executed price",
        Fraction(held["markMinusPrice"]) == Fraction(held["mark"]) - Fraction("3.05"),
    )
    check(
        "its execution P&L is exact against that price",
        Fraction(held["executionPnl"])
        == (Fraction(held["mark"]) - Fraction("3.05"))
        * Fraction(held["quoteMultiplier"])
        * Fraction(held["quantity"]),
    )
    check(
        "only the valued futures market counts as an evaluated price",
        late["evaluatedContracts"] == 1,
    )
    # The curves read for the desk's sparklines state what the close cannot price per contract, and which curves it cannot read.
    priced, unavailable = c.call(
        "market/curve-shapes",
        {"snapshotId": dec31["id"], "curves": ["ng_monthly", "future"]},
    )["curves"]
    # A recorded close freezes the final settlement the bridge needs (D334); the Dec 17 close records none.
    dec17 = initial_frame(workspace, "2020-12-17")
    (unpriced,) = c.call(
        "market/curve-shapes",
        {"snapshotId": dec17["id"], "curves": ["ng_fixed_bridge"]},
    )["curves"]
    check(
        "a curve the close prices is shaped exactly as /evaluate prices it",
        priced["curve"] == "ng_monthly"
        and priced["points"]
        and [
            (p["contractId"], p["price"], p["unavailableReason"])
            for p in priced["points"]
        ]
        == [
            (p["contractId"], p["value"], None)
            for p in c.call(
                "evaluate", {"snapshotId": dec31["id"], "curve": "ng_monthly"}
            )["points"]
        ],
    )
    front = min(
        (p for p in priced["points"] if p["price"] is not None),
        key=lambda p: (p["deliveryFrom"], p["deliveryTo"]),
    )
    check(
        "a priced curve states its contract count and its front, the first priced contract in delivery order, with no availability reason",
        priced["contractCount"] == len(priced["points"])
        and priced["availability"] is None
        and priced["front"]
        == {
            "contractId": front["contractId"],
            "deliveryFrom": front["deliveryFrom"],
            "deliveryTo": front["deliveryTo"],
            "price": front["price"],
        },
    )
    check(
        "a curve whose one contract the close cannot price states that reason for the contract, where /evaluate fails the curve",
        unpriced["curve"] == "ng_fixed_bridge"
        and [(p["price"], p["unavailableReason"]) for p in unpriced["points"]]
        == [(None, "missing_observation")]
        and unpriced["contractCount"] == 1
        and unpriced["front"] is None
        and unpriced["availability"] == "no_priced_contract"
        and c.call(
            "evaluate",
            {"snapshotId": dec17["id"], "curve": "ng_fixed_bridge"},
            expected=422,
        )["code"]
        == "missing_observation",
    )
    check(
        "a curve outside the close roots is unavailable with the same code as evaluation",
        unavailable
        == {
            "definitionRevisionId": "00000000-0000-0000-0000-000000000000",
            "curve": "future",
            "unit": None,
            "points": None,
            "unavailableReason": "curve_not_selected",
            "contractCount": None,
            "front": None,
            "availability": None,
        }
        and c.call(
            "evaluate", {"snapshotId": dec31["id"], "curve": "future"}, expected=422
        )["code"]
        == "curve_not_selected",
    )
    definition = workspace["definitions"]["revisions"][0]["id"]
    (inspected,) = c.call(
        "market/input-curve-shapes",
        {
            "snapshotId": dec31["id"],
            "curves": [{"curve": "future", "definitionRevisionId": definition}],
        },
    )["curves"]
    check(
        "exact input inspection states the missing contract view without expanding the signed roots",
        inspected
        == {
            **unavailable,
            "definitionRevisionId": definition,
            "unavailableReason": "missing_curve_view",
        },
    )
    early = {
        (r["tradeId"], r["bindingId"]): r for r in report(dec18, TRADES)["holdings"]
    }
    check(
        "positions keep their booked facts when the close cannot value them",
        early.keys() == {(r["tradeId"], r["bindingId"]) for r in rows}
        and all(
            all(r[f] == early[(r["tradeId"], r["bindingId"])][f] for f in BOOKED)
            for r in rows
        ),
    )
    states = [
        {r["unavailableReason"] is None for r in selected}
        for selected in partitions(rows).values()
    ]
    check(
        "three book totals at this close mix valued positions with positions they leave out, and one values none",
        states.count({True, False}) == 3 and states.count({False}) == 1,
    )
    check_totals(
        "Dec 31, 2020",
        rows,
        {
            **report(dec31, BY_BOOK),
            "totals": late["totals"],
            "unvaluedPositions": late["unvaluedPositions"],
        },
    )

    # Money totals (D223) add the positions the close values across quantity units, and say how many they leave out.
    check_money_totals(lambda view: report(dec31, view), check, rows, "Dec 31, 2020")
    money = {
        g["instrumentType"]: g
        for g in report(dec31, money_view("instrumentType"))["groups"]
    }
    check(
        "at this close the swap total adds the eight valued daily swaps and leaves out the eight monthly swaps, and the futures total is "
        "the one valued future's execution P&L, leaving out the eight expired",
        [
            (g["tradeCount"], g["unvaluedPositions"])
            for g in (money["financial_swap"], money["future"])
        ]
        == [(16, 8), (9, 8)]
        and exact(money["financial_swap"]["presentValue"])
        == sum(Fraction(r["presentValue"]) for r in daily)
        and exact(money["future"]["executionPnl"]) == exact(held["executionPnl"]),
    )

    # The desk's groupings, taken from the one valuation of its own read at this close, equal the same views read on their own,
    # while some positions are unvalued: the groups state what they leave out, and one values none.
    retained = {
        **close_context(dec31),
        "knowledgeMode": "retained",
        "contextId": late["context"]["contextId"],
    }
    desk = c.call(
        "trading/workspace",
        {
            "context": retained,
            "view": TRADES,
            "bookingCatalog": "directory",
            "summaries": DESK_SUMMARIES,
        },
    )
    on_their_own = [
        c.call("trading/blotter", {"context": retained, "view": view})
        for view in DESK_SUMMARIES
    ]
    check(
        "at this close the desk summaries equal the same views read on their own, over the same rows",
        desk["blotter"]["holdings"] == late["holdings"]
        and [s["view"] for s in desk["summaries"]] == [r["view"] for r in on_their_own]
        and [s["groups"] for s in desk["summaries"]]
        == [r["groups"] for r in on_their_own],
    )

    mixed = c.call(
        "trading/workspace",
        {
            "context": retained,
            "view": TRADES,
            "bookingCatalog": "directory",
            "summaries": MIXED_SUMMARIES,
        },
    )
    mixed_alone = [
        c.call("trading/blotter", {"context": retained, "view": view})
        for view in MIXED_SUMMARIES
    ]
    check(
        "at this close summaries of both pivot conventions equal the same views read on their own, over the same rows",
        mixed["blotter"]["holdings"] == late["holdings"]
        and [s["view"] for s in mixed["summaries"]] == [r["view"] for r in mixed_alone]
        and [s["groups"] for s in mixed["summaries"]]
        == [r["groups"] for r in mixed_alone],
    )

    def values_any(group: dict[str, Any]):
        return (
            group["executionPnl"]
            if group["instrumentType"] == "future"
            else group["presentValue"]
        ) is not None

    by_book = desk["summaries"][1]["groups"]
    check(
        "their book groups say what they leave out: three mix valued and unvalued positions and one values none, never zero",
        sum(1 for g in by_book if g["unvaluedPositions"] and values_any(g)) == 3
        and [
            (g["presentValue"], g["executionPnl"])
            for g in by_book
            if g["unvaluedPositions"] and not values_any(g)
        ]
        == [(None, None)]
        and sum(g["unvaluedPositions"] for g in by_book) == 16,
    )

    contract_view = {
        **TRADES,
        "mode": "pivot",
        "groupBy": ["book", "contract"],
        "measures": ["tradeCount", "lots", "quantity", "executionPnl"],
        "pivotConvention": "futures_blotter_totals_v1",
    }
    futures_report = c.call(
        "futures/blotter",
        {"context": {**futures, "snapshotId": dec31["id"]}, "view": contract_view},
    )

    def futures_group(g: dict[str, Any]):
        selected = [
            r
            for r in rows
            if r["instrumentType"] == "future"
            and (r["bookId"], r["contractId"]) == (g["bookId"], g["contractId"])
        ]
        return (
            g["tradeCount"] == len({r["tradeId"] for r in selected})
            and Fraction(g["lots"]) == sum(Fraction(r["lots"]) for r in selected)
            and Fraction(g["quantity"])
            == sum(Fraction(r["quantity"]) for r in selected)
            and exact(g["executionPnl"]) == total(selected, "executionPnl")
            and g["unvaluedPositions"] == unvalued(selected)
        )

    check(
        "the futures pivot counts lots and quantity of every position and execution P&L of valued ones",
        len(futures_report["groups"]) == 3
        and all(futures_group(g) for g in futures_report["groups"]),
    )

    valued = c.call(
        "trading/workspace",
        {
            "context": close_context(dec18),
            "view": TRADES,
            "bookingCatalog": "directory",
        },
    )["blotter"]
    check(
        "Dec 18, 2020 values every position",
        len(valued["holdings"]) == 25
        and all(r["unavailableReason"] is None for r in valued["holdings"]),
    )
    check_totals(
        "Dec 18, 2020",
        valued["holdings"],
        {
            **report(dec18, BY_BOOK),
            "totals": valued["totals"],
            "unvaluedPositions": valued["unvaluedPositions"],
        },
    )
    check_money_totals(
        lambda view: report(dec18, view), check, valued["holdings"], "Dec 18, 2020"
    )
    print(f"{passed} valuation status checks passed.", flush=True)
    return c


def run_risk_checks(session, run_worker: Callable[[], None]):
    """A risk run leaves out the positions its base close cannot value and lists them (D220).

    Each run shocks one exact contract. What it keeps must be the result of a run over exactly the positions
    the close values: their Blotter values at that close, the futures sensitivity, and the same numbers whichever
    other positions the selected books add or leave out. A queued run retains the same list.

    Args:
        session: Signed-in client returned by `run_checks`.
        run_worker: Runs one risk worker pass over the queued jobs.
    """
    passed = 0

    def check(name: str, condition=True):
        nonlocal passed
        assert condition, name
        passed += 1
        print("PASS valuation status risk: " + name, flush=True)

    c = session
    c.call("profile", {"profile": "risk"})
    workspace = c.call("workspace")
    dec18, dec31 = (
        initial_frame(workspace, "2020-12-18"),
        initial_frame(workspace, "2020-12-31"),
    )

    early, early_context = blotter(c, dec18)
    choices = risk_catalog(c, early_context)
    ng = ng_factor(choices)

    def request(context, factor, books=(), size="0.1"):
        return risk_request(choices, context, factor, books, size)

    late, late_context = blotter(c, dec31)
    rows = late["holdings"]
    valued = [r for r in rows if r["unavailableReason"] is None]
    held = {key(r): r for r in valued}
    report = c.call("portfolio/risk", request(late_context, ng))
    check(
        "a run at a close that cannot value every held position returns results for the nine it can value",
        len(rows) == 25 and len(valued) == 9 and report["work"]["positionCount"] == 9,
    )
    check(
        "it lists exactly the positions the Blotter reports unvalued at that close, each with the same reason and the book it is held in",
        len(report["excludedPositions"]) == 16
        and excluded(report) == unvalued_rows(rows)
        and {e["bookId"] for e in report["excludedPositions"]}
        == {r["bookId"] for r in rows if r["unavailableReason"] is not None},
    )
    listed = {e["tradeReference"] for e in report["excludedPositions"]}
    check(
        "no position it lists is among its inputs or factor rows",
        not listed & {p["tradeReference"] for p in report["inputs"]["positions"]}
        and not listed
        & {p["tradeReference"] for f in report["factors"] for p in f["positions"]},
    )
    # Rows and book totals hold exactly the valued positions, and each total adds only its book's rows.
    reconcile(
        report,
        {"context": late["context"], "holdings": valued},
        check,
        "Dec 31, 2020 risk",
    )

    def alone(position, value: dict[str, Any]):
        row = held[position]
        delta = (
            Fraction(row["quoteMultiplier"]) * Fraction(row["quantity"])
            if row["curve"] == "ng_monthly"
            else Fraction(0)
        )
        return (
            Fraction(value["base"])
            == Fraction(
                row["executionPnl"]
                if row["instrumentType"] == "future"
                else row["presentValue"]
            )
            and Fraction(value["delta"]) == delta
            and Fraction(value["gamma"]) == 0
            and Fraction(value["upPnl"]) == delta / 10
            and Fraction(value["downPnl"]) == -delta / 10
        )

    check(
        "each position it keeps has its Blotter value at that close and moves only with its own contract",
        sum(r["curve"] == "ng_monthly" for r in valued) == 1
        and all(alone(k, v) for k, v in values(report).items()),
    )

    late_choices = risk_catalog(c, late_context)
    check(
        "the risk catalog at that close lists the same positions and offers the valued future's contract",
        excluded(late_choices) == excluded(report)
        and ng in [f["factor"] for f in late_choices["factors"]],
    )
    # The presets shock what the valued positions are priced from: a contract that only positions the close cannot value are
    # priced from is no held target, as they are not valued.
    swap_context = {
        "snapshotId": dec31["id"],
        "convention": SWAP_CONVENTION,
        "knowledgeMode": "current",
    }
    late_held = check_held_targets(
        c, check, close_context(dec31), swap_context, rows, "Dec 31, 2020"
    )
    c.call("profile", {"profile": "risk"})
    c.select_inputs(late_choices["context"])
    targets = {t["id"]: t["factor"]["target"] for t in late_held["scenarioTargets"]}
    expired = {
        (r["definitionRevisionId"], r["curve"], r["contractId"])
        for r in rows
        if r["instrumentType"] == "future"
        and r["unavailableReason"] == "source_expired"
    }
    check(
        "the contract of the futures that close cannot value is no held target",
        expired
        and not expired
        & {
            (
                t["curve"]["revision"]["revisionId"],
                t["curve"]["code"],
                t["contract"]["id"],
            )
            for t in map(targets.get, late_held["heldContractTargets"])
        },
    )
    daily = next(
        f["factor"] for f in late_choices["factors"] if f["curves"] == ["daily_gas"]
    )
    for book, factor in ((BOOKS[0], ng), (BOOKS[1], daily)):
        whole = (
            report
            if factor == ng
            else c.call("portfolio/risk", request(late_context, factor))
        )
        part = c.call("portfolio/risk", request(late_context, factor, [book]))
        check(
            f"a run over book {book} alone lists that book's unvalued positions and gives its others the same results",
            excluded(part) == unvalued_rows([r for r in rows if r["bookId"] == book])
            and values(part)
            == {k: v for k, v in values(whole).items() if held[k]["bookId"] == book},
        )
    failure = c.call(
        "portfolio/risk", request(late_context, ng, size="2000"), expected=422
    )
    check(
        "a failure under a shock still fails the whole run rather than leaving a position out",
        failure["code"] == "price_domain",
    )

    job = c.call(
        "portfolio/risk/jobs",
        {"requestId": str(uuid4()), "request": request(late_context, ng)},
    )
    run_worker()
    completed = c.call("portfolio/risk/jobs/" + job["id"])
    check(
        "a queued run at that close retains the same list with the same results",
        completed["state"] == "completed"
        and completed["result"]["excludedPositions"] == report["excludedPositions"]
        and financial(completed["result"]) == financial(report),
    )

    check(
        "the risk catalog at a close that values every position lists none",
        choices["excludedPositions"] == [],
    )
    c.select_inputs(early["context"])
    full = c.call("portfolio/risk", request(early_context, ng))
    check(
        "a run at that close lists none and keeps all 25 positions",
        full["excludedPositions"] == []
        and full["work"]["positionCount"] == 25
        and len(early["holdings"]) == 25,
    )
    print(f"{passed} valuation status risk checks passed.", flush=True)


def run_scheduled_checks(session):
    """A scheduled swap (D214) a close cannot value is reported, totalled and left out of risk runs like any other position (D220).

    It is booked at Dec 18, 2020 on the standard monthly curve with discounting, as the seeded monthly swaps are, so Dec 18
    values it and Dec 31 cannot, for the reason it cannot value them. Its two sides state a quantity for each month and so
    no single quantity, and one fixed price that both fixed months share.

    Args:
        session: Signed-in client that books and reads the swap.
    """
    passed = 0

    def check(name: str, condition: bool = True):
        nonlocal passed
        assert condition, name
        passed += 1
        print("PASS valuation status scheduled swap: " + name, flush=True)

    c = session
    c.call("profile", {"profile": "trader"})
    workspace = c.call("workspace")
    dec18, dec31 = (
        initial_frame(workspace, "2020-12-18"),
        initial_frame(workspace, "2020-12-31"),
    )
    context = {
        "snapshotId": dec18["id"],
        "convention": SWAP_CONVENTION,
        "knowledgeMode": "current",
    }
    index = next(
        i
        for i in c.call("swaps/catalog", context)["indices"]
        if i["curve"] == "base_forward"
    )

    def payment(days: int):
        return {
            "frequency": "monthly",
            "rule": "days_after_period_end",
            "days": days,
            "dayOfMonth": None,
            "dayBasis": "calendar_days",
            "shortMonth": None,
            "adjustment": "unadjusted",
            "calendar": None,
            "implementation": "monthly_payment_date_rules_v1",
        }

    def side(amounts: tuple[str, str], terms: Callable[..., Any]):
        return {
            "calendarPolicy": all_dates_policy(observation=terms is floating),
            "basis": "period_total",
            "quantity": index["quantityChoices"][0]["specification"],
            "amount": None,
            "allocation": None,
            "priceApplication": "period_average_times_quantity_v1",
            "power": None,
            "periods": [
                {"amount": amount, **terms(start, end)}
                for (start, end), amount in zip(
                    (("2021-01-01", "2021-02-01"), ("2021-02-01", "2021-03-01")),
                    amounts,
                )
            ],
        }

    def fixed(start, end):
        return {
            "fixed": {
                "price": "3",
                "currency": index["currencyCode"],
                "deliveryFrom": start,
                "deliveryTo": end,
                "paymentSchedule": payment(18),
            },
            "floating": None,
        }

    def floating(start, end):
        return {
            "fixed": None,
            "floating": {
                "settlement": {
                    "mode": "curve_target",
                    "index": None,
                    "projectionPolicy": None,
                },
                "curve": index["curve"],
                "index": index["index"],
                "currency": index["currencyCode"],
                "deliveryFrom": start,
                "deliveryTo": end,
                "paymentSchedule": payment(46),
                "resetFrequency": "monthly",
                "averagingMethod": "none",
                "spread": "0",
            },
        }

    booked = c.call(
        "swaps/book",
        {
            **context,
            **trade_booking(),
            "operationId": str(
                uuid5(OPERATIONS, "valuation_status_v1:scheduled:base_forward")
            ),
            "bookId": BOOKS[1],
            "executedAt": None,
            "definitionRevisionId": index["definitionRevisionId"],
            "commodity": index["commodity"],
            "swapType": "scheduled_financial_swap",
            "firstCoefficient": "-1",
            "discounting": True,
            "quantity": None,
            "fixedCoefficient": None,
            "fixed": None,
            "floating": None,
            "scheduled": {
                "implementation": "whole_term_scheduled_financial_swap_v1",
                "first": side(("100", "200"), fixed),
                "second": side(("150", "100"), floating),
            },
        },
    )
    early, early_context = blotter(c, dec18)
    late, late_context = blotter(c, dec31)
    before, after = (
        next(r for r in read["holdings"] if r["tradeId"] == booked["tradeId"])
        for read in (early, late)
    )
    # Its periods' contracts are held contracts at a close that values it, each on the coordinate its curve prices it from.
    early_held = check_held_targets(
        c,
        check,
        close_context(dec18),
        context,
        early["holdings"],
        "Dec 18, 2020 with a scheduled swap",
    )
    offered = {t["id"]: t["factor"]["target"] for t in early_held["scenarioTargets"]}
    february = next(
        p["contractId"]
        for p in c.call(
            "evaluate", {"snapshotId": dec18["id"], "curve": "base_forward"}
        )["points"]
        if p["deliveryFrom"] == "2021-02-01"
    )
    check(
        "the February contract of its curve, which only its second period is priced from, is among them",
        any(
            t["curve"]["code"] == "base_forward" and t["contract"]["id"] == february
            for t in map(offered.get, early_held["heldContractTargets"])
        ),
    )
    own = c.call(
        "swaps/editor",
        {"context": context, "tradeId": booked["tradeId"], "revision": None},
    )["valuation"]
    check(
        "Dec 18, 2020 values it as its own valuation does, with no single quantity, mark or mark minus price",
        before["unavailableReason"] is None
        and Fraction(before["presentValue"]) == Fraction(own["presentValue"])
        and before["contractIdentityKind"] == "scheduled_swap_instrument"
        and before["quantity"] is None
        and before["mark"] is None
        and before["markMinusPrice"] is None,
    )
    seeded = {
        r["unavailableReason"]
        for r in late["holdings"]
        if r["curve"] == "base_forward" and r["tradeId"] != booked["tradeId"]
    }
    check(
        "at Dec 31, the scheduled February projection is missing, while seeded January-only swaps lack their due index fixing",
        seeded == {"index_fixing_missing"}
        and after["unavailableReason"] == "missing_observation",
    )
    check(
        "it then has blank mark, mark minus price, P&L and PV, never zero",
        all(
            after[f] is None
            for f in ("mark", "markMinusPrice", "executionPnl", "presentValue")
        ),
    )
    check(
        "it keeps the facts it was booked with: its direction, its months' envelope, their shared fixed price and no single quantity",
        all(
            after[f] == before[f]
            for f in (*BOOKED, "direction", "commodity", "contractIdentityKind")
        )
        and (
            after["direction"],
            after["deliveryFrom"],
            after["deliveryTo"],
            after["fixedPrice"],
            after["quantity"],
        )
        == ("pay_fixed", "2021-01-01", "2021-03-01", "3", None),
    )

    rows = late["holdings"]
    group = next(
        g
        for g in blotter(c, dec31, DESK_SUMMARIES[1])[0]["groups"]
        if book_key(g) == book_key(after)
    )
    held = [r for r in rows if book_key(r) == book_key(after)]
    check(
        "its book total states no quantity, as it has none, adds the PV of the valued swaps beside it and counts it as left out",
        len(held) > 1
        and group["quantity"] is None
        and exact(group["presentValue"]) == total(held, "presentValue")
        and group["tradeCount"] == len({r["tradeId"] for r in held})
        and group["unvaluedPositions"] == unvalued(held),
    )
    check_money_totals(
        lambda view: blotter(c, dec31, view)[0],
        check,
        rows,
        "Dec 31, 2020 with a scheduled swap",
    )

    c.call("profile", {"profile": "risk"})
    c.select_inputs(early["context"])
    choices = risk_catalog(c, early_context)
    full = c.call(
        "portfolio/risk", risk_request(choices, early_context, ng_factor(choices))
    )
    check(
        "a risk run at Dec 18, 2020 keeps it at its Blotter value, unmoved by a contract it does not price from",
        full["excludedPositions"] == []
        and full["work"]["positionCount"] == len(early["holdings"])
        and Fraction(values(full)[key(before)]["base"])
        == Fraction(before["presentValue"])
        and Fraction(values(full)[key(before)]["delta"]) == 0,
    )
    c.select_inputs(late["context"])
    report = c.call(
        "portfolio/risk", risk_request(choices, late_context, ng_factor(choices))
    )
    check(
        "a risk run at Dec 31, 2020 lists it with the Blotter's reason among the positions that close cannot value, and runs the rest",
        key(after) in {key(e) for e in report["excludedPositions"]}
        and excluded(report) == unvalued_rows(rows)
        and report["work"]["positionCount"]
        == sum(r["unavailableReason"] is None for r in rows)
        and key(after) not in values(report),
    )
    print(f"{passed} valuation status scheduled swap checks passed.", flush=True)
