"""Qualify Blotter close-out drafts against real isolated bookings and recorded settlement."""

import json
import subprocess
from collections.abc import Callable
from pathlib import Path
from typing import Any
from uuid import uuid4

from tools.lifecycle_swap_client import SYNTHETIC_SWAP_REVIEW, LifecycleSwapClient
from tools.preview_client import PreviewClient
from tools.preview_fixture import CAT, REV, R, futures_brokers, identity, trade_booking
from tools.synthetic_side_calendars import all_dates_policy

# A close after the January and February monthly index fixings, before March's: two periods can then be settled.
FEBRUARY = "2021-02-01T08:00:00Z"
SWAP_CONVENTION = "independent_side_financial_swap_v2"
PERIODS = [
    ("2021-01-01", "2021-02-01"),
    ("2021-02-01", "2021-03-01"),
    ("2021-03-01", "2021-04-01"),
    ("2021-04-01", "2021-05-01"),
]


def prepare(market: str, manifest: dict[str, Any]):
    """Publish February's synthetic monthly index fixing and a close that pins it with the January 31 prices.

    Args:
        market: Market seed SQL ending in COMMIT.
        manifest: Fixture manifest; gains a February frame pinning the new fixings.

    Returns:
        The market SQL with the fixing rows inserted before its final COMMIT.
    """
    base = next(f for f in manifest["frames"] if f["at"] == "2021-01-31T08:00:00Z")
    # The same series and identities as the fixture's own monthly fixings (preview_fixture.fixture), for the month it leaves out.
    fixings = [
        (identity("7", 5000000 + 10 + n), sid, value)
        for n, sid, value in [
            (0, identity("9", 9201), "3.6"),
            (1, identity("9", 107), "46"),
        ]
    ]
    rows = [
        f"INSERT INTO market_data.observations VALUES ('{CAT}','{oid}','{REV}','{sid}',{R},'fixture','synthetic_monthly_fixing_1_{n}','1','index_fixing','final','2021-01-31T12:00:00Z',clock_timestamp(),{value},NULL);"
        for n, (oid, sid, value) in enumerate(fixings)
    ]
    manifest["frames"].append(
        {
            **base,
            "at": FEBRUARY,
            "observationIds": [
                *base["observationIds"],
                *(oid for oid, _, _ in fixings),
            ],
        }
    )
    return market.rsplit("COMMIT;", 1)[0] + "\n" + "\n".join(rows) + "\nCOMMIT;\n"


def run_checks(
    url: str,
    query: Callable[[str], Any],
    dotnet,
    owned_root: Path,
    environment: dict[str, str],
):
    """Run the close-out draft checks and return the fixture they booked, which the browser scenario reads.

    Args:
        url: Base URL of the preview API.
        query: Runs SQL on the preview database and returns its text output.
        dotnet: dotnet executable that runs the API checks project.
        owned_root: Owned temporary folder where the booked fixture is written as JSON.
        environment: Process environment for the API checks run.

    Returns:
        Booked positions and working selections, saved as `close-out-drafts.json`.
    """
    client = PreviewClient(url)
    client.bootstrap()
    client.call("profile", {"profile": "trader"})
    client = LifecycleSwapClient(client, **SYNTHETIC_SWAP_REVIEW)
    frames = client.call("workspace")["frames"]
    booking = next(f for f in frames if f["at"].startswith("2020-12-18"))
    february = next(f for f in frames if f["at"].startswith(FEBRUARY[:19]))
    futures_context = {
        "snapshotId": booking["id"],
        "convention": "contract_lot_execution_pnl_v2",
        "knowledgeMode": "current",
    }
    swap_context = {**futures_context, "convention": SWAP_CONVENTION}

    def blotter(frame: dict[str, Any]):
        view = {
            "mode": "trades",
            "bookIds": [],
            "portfolioIds": [],
            "groupBy": [],
            "measures": [],
            "pivotConvention": None,
        }
        return {
            (h["tradeId"]): h
            for h in client.call(
                "trading/blotter",
                {
                    "context": {
                        **futures_context,
                        "snapshotId": frame["id"],
                        "convention": "trading_workspace_v1",
                    },
                    "view": view,
                },
            )["holdings"]
        }

    catalog = client.call("futures/catalog", futures_context)
    contract = next(
        k for k in catalog["contracts"] if k["deliveryFrom"] == "2021-01-01"
    )
    book = catalog["books"][0]["id"]

    def book_future(lots: str):
        return client.call(
            "futures/book",
            {
                **futures_context,
                **trade_booking(),
                **futures_brokers(trade_booking()),
                "operationId": str(uuid4()),
                "bookId": book,
                "curve": contract["curve"],
                "contractId": contract["id"],
                "definitionRevisionId": contract["definitionRevisionId"],
                "lots": lots,
                "executionPrice": "2.9",
            },
        )["tradeId"]

    future = book_future("40")
    short = book_future("-15")
    amended = book_future("5")
    earlier = client.call(
        "futures/editor",
        {"context": futures_context, "tradeId": amended, "revision": None},
    )["context"]
    client.call(
        "futures/amend",
        {
            **futures_context,
            **trade_booking(),
            **futures_brokers(trade_booking()),
            "operationId": str(uuid4()),
            "tradeId": amended,
            "expectedRevision": 1,
            "bookId": book,
            "curve": contract["curve"],
            "contractId": contract["id"],
            "definitionRevisionId": contract["definitionRevisionId"],
            "lots": "6",
            "executionPrice": "2.9",
            "effectiveAt": booking["at"],
            "reason": "Synthetic close-out revision",
            "amendmentConvention": "unprocessed_futures_booking_amendment_v1",
        },
    )

    swaps = client.call("swaps/catalog", swap_context)
    index = next(i for i in swaps["indices"] if i["curve"] == "base_forward")
    payment = {
        "frequency": "monthly",
        "rule": "days_after_period_end",
        "days": 18,
        "dayOfMonth": None,
        "dayBasis": "calendar_days",
        "shortMonth": None,
        "adjustment": "unadjusted",
        "calendar": None,
        "implementation": "monthly_payment_date_rules_v1",
    }

    def floating(start: str, end: str, *, side: bool = True):
        return {
            **({"calendarPolicy": all_dates_policy(observation=True)} if side else {}),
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
            "paymentSchedule": payment,
            "resetFrequency": "monthly",
            "averagingMethod": "none",
            "spread": "0",
        }

    def fixed(start: str, end: str, *, side: bool = True):
        return {
            **({"calendarPolicy": all_dates_policy(observation=False)} if side else {}),
            "price": "3",
            "currency": index["currencyCode"],
            "deliveryFrom": start,
            "deliveryTo": end,
            "paymentSchedule": payment,
        }

    common = {
        **swap_context,
        **trade_booking(),
        "bookId": book,
        "executedAt": None,
        "discounting": False,
        "definitionRevisionId": index["definitionRevisionId"],
        "commodity": index["commodity"],
    }
    swap = client.call(
        "swaps/book",
        {
            **common,
            "operationId": str(uuid4()),
            "quantity": "100",
            "fixedCoefficient": "-1",
            "fixed": fixed("2021-03-01", "2021-04-01"),
            "floating": floating("2021-03-01", "2021-04-01"),
        },
    )["tradeId"]
    # Two floating sides, the same index apart by a spread; a daily-averaged index in the separate daily bundle.
    float_float = client.call(
        "swaps/book",
        {
            **common,
            "operationId": str(uuid4()),
            "quantity": "100",
            "fixed": None,
            "fixedCoefficient": None,
            "swapType": "financial_floating_floating",
            "firstCoefficient": "-1",
            "firstFloating": floating("2021-03-01", "2021-04-01"),
            "floating": {**floating("2021-03-01", "2021-04-01"), "spread": "0.2"},
        },
    )["tradeId"]
    daily = next(i for i in swaps["indices"] if i["curve"] == "daily_gas")
    # In a book of its own: the February close cannot value this daily swap, so the browser reads only the first book's Blotter there.
    averaged = client.call(
        "swaps/book",
        {
            **common,
            "bookId": catalog["books"][1]["id"],
            "operationId": str(uuid4()),
            "definitionRevisionId": daily["definitionRevisionId"],
            "commodity": daily["commodity"],
            "quantity": "100",
            "fixedCoefficient": "-1",
            "fixed": {
                **fixed("2021-01-01", "2021-02-01"),
                "currency": daily["currencyCode"],
            },
            "floating": {
                **floating("2021-01-01", "2021-02-01"),
                "curve": daily["curve"],
                "index": daily["index"],
                "currency": daily["currencyCode"],
                "resetFrequency": "daily",
                "averagingMethod": "arithmetic",
            },
        },
    )["tradeId"]
    amounts = ["100", "200", "300", "400"]

    def side(fixed_side: bool, total: str | None = None):
        return {
            "calendarPolicy": all_dates_policy(observation=not fixed_side),
            "basis": "contract_total" if total else "period_total",
            "quantity": index["quantityChoices"][0]["specification"],
            "amount": total,
            "allocation": "equal_periods" if total else None,
            "priceApplication": "period_average_times_quantity_v1",
            "power": None,
            "periods": [
                {
                    "amount": None if total else amount,
                    "fixed": fixed(*period, side=False) if fixed_side else None,
                    "floating": None if fixed_side else floating(*period, side=False),
                }
                for period, amount in zip(PERIODS, amounts)
            ],
        }

    def scheduled_terms(total: str | None = None):
        return {
            **common,
            "operationId": str(uuid4()),
            "quantity": None,
            "fixedCoefficient": None,
            "fixed": None,
            "floating": None,
            "swapType": "scheduled_financial_swap",
            "firstCoefficient": "-1",
            "scheduled": {
                "implementation": "whole_term_scheduled_financial_swap_v1",
                "first": side(True, total),
                "second": side(False, total),
            },
        }

    scheduled, settled, partly = (
        client.call("swaps/book", scheduled_terms())["tradeId"] for _ in range(3)
    )
    contract_total = client.call("swaps/book", scheduled_terms("1000"))["tradeId"]

    # Settle January and February on both sides of two swaps, and only January's fixed side of another, at the February close.
    settlement_context = {**swap_context, "snapshotId": february["id"]}
    # The knowledge the February close had before any of it was settled.
    unsettled = client.call(
        "swaps/editor",
        {"context": settlement_context, "tradeId": settled, "revision": None},
    )["context"]
    currency = client.call(
        "swaps/editor",
        {"context": swap_context, "tradeId": scheduled, "revision": None},
    )["valuation"]["currency"]

    def determine(
        trade,
        membership: int,
        period: int,
        context: dict[str, str] = settlement_context,
        revision: int = 1,
    ):
        version = client.call(
            "swaps/settlement/inspect",
            {
                "context": context,
                "tradeId": trade,
                "revision": None,
                "duePolicy": "swap_due_nominal_v1",
                "recognitionPolicy": "swap_completed_period_trading_pnl_v1",
            },
        )["settlement"]["version"]
        request = {
            "context": context,
            "tradeId": trade,
            "expectedRevision": revision,
            "membershipOrdinal": membership,
            "paymentOrdinal": period,
            "currency": currency,
            "decimalPlaces": 2,
            "roundingPolicy": "currency_minor_units_to_even_v1",
        }
        calculation = client.call("swaps/settlement/preview", request)
        client.call(
            "swaps/settlement/determine",
            {
                "preview": request,
                "operationId": str(uuid4()),
                "expectedVersion": version,
                "previewHash": calculation["previewHash"],
                "duePolicy": "swap_due_nominal_v1",
                "recognitionPolicy": "swap_completed_period_trading_pnl_v1",
                "correctionPolicy": "swap_explicit_correction_due_v1",
                "correctionDueAt": None,
            },
        )

    for period in (0, 1):
        for membership in (0, 1):
            for trade in (settled, contract_total):
                determine(trade, membership, period)
    determine(partly, 0, 0)
    # Settlement across an amendment (a supported lifecycle): January's and February's fixed sides settle at revision 1, before
    # any fixing; March's amounts are then amended, which an amendment allows only before fixings; the floating sides settle at
    # the February close under revision 2. Its occurrences come from both revisions, and the amendment gives it a new binding.
    amended_settled_terms = scheduled_terms()
    amended_settled = client.call("swaps/book", amended_settled_terms)["tradeId"]
    for period in (0, 1):
        determine(amended_settled, 0, period, context=swap_context)
    amendment = {
        **amended_settled_terms,
        "operationId": str(uuid4()),
        "tradeId": amended_settled,
        "expectedRevision": 1,
        "effectiveAt": booking["at"],
        "reason": "Synthetic March quantity correction",
    }
    for name in ("first", "second"):
        amendment["scheduled"][name]["periods"][2]["amount"] = "350"
    assert client.call("swaps/amend", amendment)["revision"] == 2
    for period in (0, 1):
        determine(amended_settled, 1, period, revision=2)

    # The oracle marks: each period's one projected reset price in the swap editor's own valuation of the unsettled swap.
    def marks(frame: dict[str, Any]):
        value = client.call(
            "swaps/editor",
            {
                "context": {**swap_context, "snapshotId": frame["id"]},
                "tradeId": scheduled,
                "revision": None,
            },
        )["valuation"]
        return {
            p["deliveryFrom"]: p["resets"][0]["price"]
            for p in value["sides"][1]["payments"]
            if p["resets"][0]["fixingState"] == "Projected"
        }

    booking_marks, february_marks = marks(booking), marks(february)
    rows = blotter(booking)

    def position(trade, **extra):
        row = rows[trade]
        return {
            "tradeId": trade,
            "bindingId": row["bindingId"],
            "revision": int(row["revision"]),
            "instrumentType": row["instrumentType"],
            "bookId": row["bookId"],
            **extra,
        }

    future_row = rows[future]
    pins = ",".join(f"'{oid}'" for oid in booking["observationIds"])

    def without(contracts: str, what: str):
        """An explicit working selection without prices of the given contracts.

        Args:
            contracts: Quoted, comma-separated contract ids for an SQL `IN` list.
            what: Name of the contracts used in the failure message.

        Returns:
            The booking frame as an unpinned selection without those contracts' prices.
        """
        removed = set(
            query(
                f"SELECT o.id FROM market_data.observations o JOIN market_data.series s ON(s.catalog_id,s.revision_id,s.id)=(o.catalog_id,o.definition_revision_id,o.series_id) "
                f"WHERE s.contract_id IN ({contracts}) AND o.id IN ({pins});"
            ).split()
        )
        assert removed, "The booking close pins no price of " + what
        return {
            **booking,
            "id": str(uuid4()),
            "originCloseId": None,
            "close": None,
            "observationIds": [
                o for o in booking["observationIds"] if o not in removed
            ],
        }

    # March of the forward curve and of each curve it is built from.
    march = (
        "SELECT m.contract_id FROM market_data.curve_members m JOIN market_data.contracts k ON(k.catalog_id,k.revision_id,k.id)=(m.catalog_id,m.revision_id,m.contract_id) "
        "WHERE m.curve_code IN ('base_forward','future','bridge_basis') AND k.delivery_from='2021-03-01'"
    )
    fixture = {
        "workingOrigins": {"unpriced": "booking", "swapUnpriced": "booking"},
        "frames": {
            "booking": booking,
            "february": february,
            "unpriced": without(f"'{contract['id']}'", "the future contract"),
            "swapUnpriced": without(march, "the March forward"),
        },
        "earlierContext": earlier,
        "unsettledContext": unsettled,
        "positions": {
            "future": position(
                future,
                definitionRevisionId=contract["definitionRevisionId"],
                contractId=contract["id"],
                curve=contract["curve"],
                mark=future_row["mark"],
                priceUnit=f"{contract['currency']}/{contract['unit']}"
                + (
                    ""
                    if contract["quoteMultiplier"] == "1"
                    else " × " + contract["quoteMultiplier"]
                ),
                legalEntityId=trade_booking()["legalEntityId"],
                counterpartyId=trade_booking()["counterpartyId"],
            ),
            "amendedFuture": position(amended),
            "swap": position(swap, quantity="100", mark=rows[swap]["mark"]),
            "scheduled": position(
                scheduled,
                periods=[
                    {
                        "from": start,
                        "quantity": amount,
                        "bookingMark": booking_marks[start],
                        "februaryMark": february_marks.get(start),
                    }
                    for (start, _), amount in zip(PERIODS, amounts)
                ],
            ),
            "settled": position(settled),
            "partlySettled": position(partly),
            "contractTotal": position(contract_total),
            "amendedSettled": position(amended_settled),
            "shortFuture": position(short),
            "floatFloat": position(float_float),
            "averaged": position(averaged),
        },
    }
    path = Path(owned_root) / "close-out-drafts.json"
    path.write_text(json.dumps(fixture))
    repository = Path(__file__).resolve().parents[1]
    subprocess.run(
        [
            str(dotnet),
            "run",
            "--project",
            "tests/OpenEtrm.Api.Checks",
            "--",
            "--close-out-drafts",
            str(path),
        ],
        cwd=repository,
        env=environment,
        check=True,
        timeout=180,
    )
    # The page's route answers through the shared trading read. Current knowledge is captured afresh by each read, so the
    # same request twice is alike under the context the first one pinned.
    request = {
        "context": {**futures_context, "convention": "trading_workspace_v1"},
        "tradeId": future,
        "bindingId": future_row["bindingId"],
        "revision": int(future_row["revision"]),
        "instrumentType": "future",
    }
    first = client.call("trading/close-out-draft", request)
    assert first["terms"]["lots"] == "-40" and first["canBook"], first
    pinned = {
        **request,
        "context": {
            **request["context"],
            "knowledgeMode": "retained",
            "contextId": first["context"]["contextId"],
        },
    }
    repeated = client.call("trading/close-out-draft", pinned)
    assert (
        repeated == client.call("trading/close-out-draft", pinned)
        and repeated["terms"] == {**first["terms"], "knowledgeMode": "retained"}
        and repeated["price"] == first["price"]
    ), repeated
    assert (
        client.call(
            "trading/close-out-draft",
            {**request, "instrumentType": "ppa"},
            expected=422,
        )["code"]
        == "close_out"
    )
    # An adjustment answers through the same read: the stated lots on the position's own side, echoed as stated, and bookable.
    more = client.call(
        "trading/position-adjustment-draft",
        {**request, "direction": "increase", "quantity": "10"},
    )
    assert (
        more["terms"]["lots"] == "10"
        and more["adjustment"] == {"direction": "increase", "quantity": "10"}
        and more["canBook"]
        and more["price"] == first["price"]
    ), more
    assert (
        client.call(
            "trading/position-adjustment-draft",
            {**request, "direction": "reduce", "quantity": "41"},
            expected=422,
        )["code"]
        == "close_out"
    )
    # Current trading authority is required before any position is selected, whatever the instrument type: also in a retained context,
    # whose own knowledge would otherwise only hide the position.
    client.call("profile", {"profile": "admin"})
    try:
        for body in (request, pinned):
            for instrument in ("future", "ppa"):
                assert (
                    client.call(
                        "trading/close-out-draft",
                        {**body, "instrumentType": instrument},
                        expected=403,
                    )["code"]
                    == "access_denied"
                )
                assert (
                    client.call(
                        "trading/position-adjustment-draft",
                        {
                            **body,
                            "instrumentType": instrument,
                            "direction": "increase",
                            "quantity": "10",
                        },
                        expected=403,
                    )["code"]
                    == "access_denied"
                )
    finally:
        client.call("profile", {"profile": "trader"})
    # The daily swap's separate bundle has no frame at the February close: the whole Blotter read there refuses, naming the missing frame.
    view = {
        "mode": "trades",
        "bookIds": [],
        "portfolioIds": [],
        "groupBy": [],
        "measures": [],
        "pivotConvention": None,
    }
    missing = client.call(
        "trading/blotter",
        {
            "context": {
                **futures_context,
                "snapshotId": february["id"],
                "convention": "trading_workspace_v1",
            },
            "view": view,
        },
        expected=422,
    )
    assert (missing["code"], missing["message"]) == (
        "market_inputs",
        "A required source is absent from the exact input matrix.",
    ), missing
    print(
        "PASS close-out draft HTTP: the trading read route returns the same reviewed terms twice, refuses with its structured reason and requires current trading authority first",
        flush=True,
    )
    print(
        "PASS a Blotter read at a close with no frame for a required retained bundle refuses, naming the missing frame",
        flush=True,
    )
    return fixture
