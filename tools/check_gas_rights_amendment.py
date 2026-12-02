"""Exercise and daily quantity rights carry across a running gas amendment (D500).

Each binding keeps the swing days and exercise groups its coverage holds and records elections only for them. Its value
is that of a separately booked twin with the same terms over only its days.
"""

from __future__ import annotations

import json
from collections.abc import Callable
from copy import deepcopy
from decimal import Decimal
from fractions import Fraction
from typing import Any, ClassVar
from uuid import uuid4

from tools.check_gas_running_amendment import RUNNING
from tools.preview_client import PreviewClient


def restate(draft, day: str, price: str | None = None):
    """The booked terms from a gas day forward, optionally at another fixed price.

    Args:
        draft: Ticket draft to restate; it is copied, not changed.
        day: Gas day the restated sides start from.
        price: New fixed cash price, if given.

    Returns:
        The restated copy of `draft`.
    """
    draft = deepcopy(draft)
    for side in draft["sides"]:
        for name in ("delivery_from", "cash_start", "floating_start"):
            if name in side["values"]:
                side["values"][name] = day
        if price is not None and "cash_price" in side["values"]:
            side["values"]["cash_price"] = price
    return draft


class Trades:
    """A trader's gas booking, amendment and valuation calls in one context."""

    def __init__(self, client: PreviewClient, context: dict[str, Any]):
        """Stores the client, its trading context and the shared valuation context.

        Args:
            client: Signed-in trader client.
            context: Trading context of the calls.
        """
        self.c, self.context = client, context
        self.shared = {**context, "convention": "trading_workspace_v1"}

    def book(self, body: dict[str, Any]):
        """Books a gas composition under a new operation id.

        Args:
            body: Gas composition request to book.

        Returns:
            The booking receipt.
        """
        return self.c.call(
            "gas/composition/book", {**body, "operationId": str(uuid4())}
        )

    def ticket(self, trade, binding, revision: int):
        """The ticket of a trade's binding at a revision.

        Args:
            trade: Trade id.
            binding: Binding id.
            revision: Trade revision.

        Returns:
            The ticket with its draft and actions.
        """
        return self.c.call(
            "tickets/trade",
            {
                "context": self.context,
                "tradeId": trade,
                "bindingId": binding,
                "revision": revision,
            },
        )

    def amendment(
        self,
        saved: dict[str, Any],
        effective: str,
        price: str | None = None,
        reason: str = "Synthetic terms from a gas day forward",
    ):
        """The running amendment of revision 1 restating its terms from `effective`.

        Args:
            saved: Booking receipt of the trade to amend.
            effective: Gas day the restated terms take effect.
            price: New fixed cash price, if given.
            reason: Amendment reason.

        Returns:
            The amendment request against revision 1.
        """
        ticket = self.ticket(saved["tradeId"], saved["instrumentId"], 1)
        return {
            "context": self.context,
            "draft": restate(ticket["draft"], effective, price),
            "tradeId": saved["tradeId"],
            "bindingId": saved["instrumentId"],
            "expectedRevision": 1,
            "definitionRevisionId": ticket["definitionRevisionId"],
            "reason": reason,
            "policy": RUNNING,
            "effectiveDay": effective,
        }

    def amend(self, request: dict[str, Any], expected: int = 200):
        """Submits an amendment under a new operation id, expecting a status.

        Args:
            request: Amendment request.
            expected: Expected HTTP status.

        Returns:
            The response body.
        """
        return self.c.call(
            "tickets/amend", {**request, "operationId": str(uuid4())}, expected=expected
        )

    def refused(self, request: dict[str, int | str], code: str):
        """Asserts an amendment is refused with `code`.

        Args:
            request: Amendment request.
            code: Expected refusal code.
        """
        got = self.amend(request, expected=422)
        assert got["code"] == code, (code, got)

    def holding(self, trade, binding, revision: int):
        """A binding's physical gas holding at a revision, as its position reports it.

        Args:
            trade: Trade id.
            binding: Binding id.
            revision: Trade revision.

        Returns:
            The holding.
        """
        return self.c.call(
            "trading/position",
            {
                "context": self.shared,
                "tradeId": trade,
                "bindingId": binding,
                "revision": revision,
                "instrumentType": "physical_gas",
            },
        )["holding"]

    def value(self, trade, binding, revision: int):
        """The present value of a binding's physical gas holding at a revision.

        Args:
            trade: Trade id.
            binding: Binding id.
            revision: Trade revision.

        Returns:
            The holding's present value.
        """
        holding = self.holding(trade, binding, revision)
        assert holding["presentValue"] is not None, holding
        return Fraction(holding["presentValue"])

    def swing(self, trade, binding, revision: int):
        """The binding's valued swing right, as its position reports it.

        Args:
            trade: Trade id.
            binding: Binding id.
            revision: Trade revision.

        Returns:
            The swing right of the holding.
        """
        return self.holding(trade, binding, revision)["swingRights"][0]


def swing_body(base, first: str, last: str, price: str = "3", daily: bool = True):
    """The January swing terms over the given gas days, with daily limits only unless coupled terms are kept.

    Args:
        base: Base gas composition request the January terms are built from.
        first: First gas day of delivery.
        last: Gas day delivery ends.
        price: Fixed cash price.
        daily: Whether to drop the coupled total and changed-day terms.

    Returns:
        The swing composition request.
    """
    from tools.check_gas_swing_activation import january

    booked = january(base)
    booked["physicalSides"][0].update(deliveryFrom=first, deliveryTo=last)
    booked["cashSides"][0]["price"] = price
    if daily:
        for key in ("totalMaximum", "totalBasis", "changeCount", "countRule"):
            booked["swingRights"][0].pop(key)
    return booked


def coupled_january(
    base,
    first: str = "2021-01-01",
    last: str = "2021-02-01",
    price: str = "3",
    minimum: str = "29000",
    maximum: str = "32000",
    count: int = 10,
):
    """A swing right whose delivery months are coupled by per-period totals and a changed-day count.

    Args:
        base: Base gas composition request the January terms are built from.
        first: First gas day of delivery.
        last: Gas day delivery ends.
        price: Fixed cash price.
        minimum: Minimum total per period.
        maximum: Maximum total per period.
        count: Number of days whose quantity may change.

    Returns:
        The coupled swing composition request.
    """
    booked = swing_body(base, first, last, price, daily=False)
    booked["swingRights"][0].update(
        totalMinimum=minimum,
        totalMaximum=maximum,
        totalBasis="per_period_v1",
        changeCount=count,
    )
    return booked


def split_trade(url: str, context: dict[str, Any], base):
    """A coupled January with one recorded election, which the ticket offers to amend from a gas day (D503).

    Args:
        url: Base URL of the preview application.
        context: Trading context of the calls.
        base: Base gas composition request the January terms are built from.

    Returns:
        The trade and instrument ids with the trade reference.
    """
    c = PreviewClient(url)
    c.bootstrap()
    c.call("profile", {"profile": "trader"})
    saved = Trades(c, context).book(coupled_january(base))
    ids = {"tradeId": saved["tradeId"], "instrumentId": saved["instrumentId"]}
    heads = [
        {"day": h["day"], "revisionId": h["revisionId"]}
        for h in c.call("gas/swing/read", dict(context=context, **ids))["heads"]
    ]
    c.call(
        "gas/swing/record",
        dict(
            context=context,
            **ids,
            expectedRevision=1,
            operationId=str(uuid4()),
            right=0,
            expectedHeads=heads,
            elections=[
                {
                    "day": "2021-01-02",
                    "quantity": "1100",
                    "exercisingParty": "us",
                    "evidence": "Synthetic browser split election",
                    "submittedAt": "2020-12-17T16:00:00Z",
                    "effectiveAt": "2020-12-17T16:00:00Z",
                }
            ],
        ),
    )
    holding = c.call(
        "trading/position",
        {
            "context": {**context, "convention": "trading_workspace_v1"},
            "tradeId": ids["tradeId"],
            "bindingId": ids["instrumentId"],
            "revision": 1,
            "instrumentType": "physical_gas",
        },
    )["holding"]
    return {**ids, "tradeReference": holding["tradeReference"]}


def swing_checks(url: str, context, base, run_worker: Callable[[], None], query):
    """A daily-only swing right is cut at 16 January; a coupled January is cut by the limits each binding states.

    Args:
        url: Base URL of the preview application.
        context: Trading context of the calls.
        base: Base gas composition request the January terms are built from.
        run_worker: Runs the risk worker once.
        query: Runs SQL on the preview database and returns its text output.
    """
    c = PreviewClient(url)
    c.bootstrap()
    c.call("profile", {"profile": "trader"})
    t = Trades(c, context)

    def body(first: str, last: str, price: str = "3", daily: bool = True):
        return swing_body(base, first, last, price, daily)

    def read(ids: dict[str, Any]):
        return c.call("gas/swing/read", dict(context=context, **ids))

    def command(
        ids: dict[str, Any],
        revision: int,
        *days,
        effective: str = "2020-12-17T16:00:00Z",
    ):
        heads = [
            {"day": h["day"], "revisionId": h["revisionId"]} for h in read(ids)["heads"]
        ]
        return dict(
            context=context,
            **ids,
            expectedRevision=revision,
            operationId=str(uuid4()),
            right=0,
            expectedHeads=heads,
            elections=[
                {
                    "day": day,
                    "quantity": quantity,
                    "exercisingParty": "us",
                    "evidence": "Synthetic swing election",
                    "submittedAt": "2020-12-17T16:00:00Z",
                    "effectiveAt": effective,
                }
                for day, quantity in days
            ],
        )

    def elect(
        ids: dict[str, Any],
        revision: int,
        *days,
        expected: int = 200,
        effective: str = "2020-12-17T16:00:00Z",
    ):
        return c.call(
            "gas/swing/record",
            command(ids, revision, *days, effective=effective),
            expected=expected,
        )

    def ids(saved: dict[str, Any], binding=None):
        return {
            "tradeId": saved["tradeId"],
            "instrumentId": binding or saved["instrumentId"],
        }

    # A monthly total couples every January day: the month is cut only by the limits each binding states for it (D503).
    monthly = t.book(body("2021-01-01", "2021-02-01", daily=False))
    t.refused(t.amendment(monthly, "2021-01-16"), "gas_amendment_swing_budget")
    split_checks(c, t, base, body, elect, ids, context, run_worker)
    shared_checks(c, t, base, command, elect, ids, context, run_worker, query)
    # A withdrawal that takes effect only after the amendment's instant leaves the election in force: it still refuses.
    pending = t.book(body("2021-01-01", "2021-02-01"))
    elect(ids(pending), 1, ("2021-01-20", "1050"))
    elect(ids(pending), 1, ("2021-01-20", None), effective="2020-12-19T00:00:00Z")
    t.refused(t.amendment(pending, "2021-01-16"), "gas_amendment_elected")
    # So does an election recorded now that takes effect only after the amendment's instant.
    future = t.book(body("2021-01-01", "2021-02-01"))
    elect(ids(future), 1, ("2021-01-20", "1050"), effective="2020-12-19T00:00:00Z")
    t.refused(t.amendment(future, "2021-01-16"), "gas_amendment_elected")

    saved = t.book(body("2021-01-01", "2021-02-01"))
    elect(ids(saved), 1, ("2021-01-02", "1050"), ("2021-01-20", "1050"))
    # A recorded election bars only the whole replacement: the ticket offers the amendment from a gas day.
    offered = c.call(
        "trading/gas",
        {
            "context": t.shared,
            "tradeId": saved["tradeId"],
            "bindingId": saved["instrumentId"],
            "revision": 1,
            "instrumentType": "physical_gas",
        },
    )["amend"]
    assert offered == {"allowed": True, "reason": None, "policy": RUNNING}, offered
    request = t.amendment(saved, "2021-01-16", "3.05")
    # An election for 20 January would be left on terms that no longer hold it; withdrawn, it no longer refuses.
    t.refused(request, "gas_amendment_elected")
    elect(ids(saved), 1, ("2021-01-20", None))
    amended = t.amend(request)
    kept, successor = saved["instrumentId"], amended["instrumentId"]
    assert amended["revision"] == 2 and successor != kept, amended
    assert [
        (b["instrumentId"], b["coverageFrom"], b["coverageTo"])
        for b in t.ticket(saved["tradeId"], kept, 2)["bindings"]
    ] == [(kept, None, "2021-01-16"), (successor, "2021-01-16", None)]
    # Each binding records elections for its own days only.
    elect(ids(saved, kept), 2, ("2021-01-03", "1100"))
    late = elect(ids(saved, kept), 2, ("2021-01-20", "1000"), expected=422)
    assert (late["code"], late["field"]) == ("swing_election", "day"), late
    successor_election = command(ids(saved, successor), 2, ("2021-01-21", "900"))
    first_outcome = c.call("gas/swing/record", successor_election)
    # The withdrawal of 20 January stays on the kept binding, which no longer governs that day.
    assert [(e["day"], e["quantity"]) for e in read(ids(saved, kept))["elections"]] == [
        ("2021-01-02", "1050"),
        ("2021-01-03", "1100"),
        ("2021-01-20", None),
    ]
    assert [
        (e["day"], e["quantity"]) for e in read(ids(saved, successor))["elections"]
    ] == [("2021-01-21", "900")]

    # Twins: the same terms booked over each binding's days alone, with the same elections.
    early = t.book(body("2021-01-01", "2021-01-16"))
    elect(ids(early), 1, ("2021-01-02", "1050"), ("2021-01-03", "1100"))
    later = t.book(body("2021-01-16", "2021-02-01", "3.05"))
    elect(ids(later), 1, ("2021-01-21", "900"))
    values = {
        kept: t.value(saved["tradeId"], kept, 2),
        successor: t.value(saved["tradeId"], successor, 2),
    }
    assert values[kept] == t.value(early["tradeId"], early["instrumentId"], 1), values
    assert values[successor] == t.value(later["tradeId"], later["instrumentId"], 1), (
        values
    )
    assert values[kept] != 0 and values[successor] != 0, values
    worker_values(
        c,
        context,
        run_worker,
        (saved["tradeId"], kept, early["tradeId"], early["instrumentId"]),
        (saved["tradeId"], successor, later["tradeId"], later["instrumentId"]),
    )

    # The kept binding's ticket acts on its own days and the budget of its own periods.
    action = t.ticket(saved["tradeId"], kept, 2)["actions"]["recordSwing"]
    assert [d["day"] for d in action["days"]] == [
        f"2021-01-{n:02d}" for n in range(1, 16)
    ], action["days"]
    assert [(p["from"], p["through"], p["days"]) for p in action["periods"]] == [
        ("2021-01-01", "2021-01-15", 15)
    ], action["periods"]
    choice = dict(
        context=context,
        readContextId=action["readContextId"],
        **ids(saved, kept),
        expectedRevision=2,
        operationId=str(uuid4()),
        right=0,
        firstDay="2021-01-20",
        lastDay="2021-01-20",
        decision="elect",
        quantity="1000",
        exercisingParty="us",
        submittedAt="2020-12-17T16:00:00Z",
        effectiveAt="2020-12-17T16:00:00Z",
        evidence="Synthetic ticket election",
    )
    outside = c.call("gas/swing/prepare", choice, expected=422)
    assert (outside["code"], outside["field"]) == ("swing_election", "firstDay"), (
        outside
    )
    prepared = c.call(
        "gas/swing/prepare",
        {**choice, "firstDay": "2021-01-04", "lastDay": "2021-01-04"},
    )["command"]
    c.call("gas/swing/record", prepared)
    assert ("2021-01-04", "1000") in [
        (e["day"], e["quantity"]) for e in read(ids(saved, kept))["elections"]
    ]

    # A later amendment from 10 January drops the successor. Its recorded command still returns its first outcome.
    elect(ids(saved, successor), 2, ("2021-01-21", None))
    ticket = t.ticket(saved["tradeId"], successor, 2)
    again = t.amend(
        {
            "context": context,
            "draft": restate(ticket["draft"], "2021-01-10", "3.05"),
            "tradeId": saved["tradeId"],
            "bindingId": successor,
            "expectedRevision": 2,
            "definitionRevisionId": ticket["definitionRevisionId"],
            "reason": "Synthetic terms from an earlier gas day",
            "policy": RUNNING,
            "effectiveDay": "2021-01-10",
        }
    )
    assert again["revision"] == 3, again
    assert c.call("gas/swing/record", successor_election) == first_outcome
    print(
        f"PASS swing right across a running amendment: a monthly total refuses a cut month; an election refuses until its withdrawal "
        f"is in force; each binding elects its own days, its ticket offers only them, and it is worth its twin ({values[kept]}, "
        f"{values[successor]}) in base, up and down risk; a command replays after its binding is dropped",
        flush=True,
    )
    unshared_source(c, t, context, base, body, run_worker)
    volatile_checks(c, t, base, context, run_worker)


def half_even(value: Fraction):
    """The exact decimal text of a fraction rounded half-even at 18 places.

    Args:
        value: Fraction to round.

    Returns:
        The decimal text without trailing fractional zeros.
    """
    scaled = value * 10**18
    whole, rest = divmod(scaled.numerator, scaled.denominator)
    if 2 * rest > scaled.denominator or 2 * rest == scaled.denominator and whole % 2:
        whole += 1
    digits = str(whole).rjust(19, "0")
    fraction = digits[-18:].rstrip("0")
    return digits[:-18] + ("." + fraction if fraction else "")


def split_checks(
    c: PreviewClient,
    t: Trades,
    base,
    body: Callable[..., Any],
    elect: Callable[..., Any],
    ids: Callable[..., dict[str, Any]],
    context,
    run_worker: Callable[[], None],
):
    """D503: a January coupled by per-period totals and a changed-day count is cut at 16 January.

    The amendment states each binding's own limits for it; each binding then elects and is valued under them, as its
    twin booked with those limits.

    Args:
        c: Signed-in trader client.
        t: Trade calls in the trading context.
        base: Base gas composition request the January terms are built from.
        body: Builds the swing request over given gas days.
        elect: Records swing elections on a binding at a revision.
        ids: Returns the trade id and a binding id of a booking receipt.
        context: Trading context of the calls.
        run_worker: Runs the risk worker once.
    """

    def coupled(first: str, last: str, price: str = "3", **limits):
        return coupled_january(base, first, last, price, **limits)

    def refused(request: dict[str, Any], code: str, field: str | None = None):
        got = t.amend(request, expected=422)
        assert (got["code"], got.get("field") if field else None) == (code, field), (
            code,
            field,
            got,
        )

    saved = t.book(coupled("2021-01-01", "2021-02-01"))
    elect(ids(saved), 1, ("2021-01-02", "1100"), ("2021-01-03", "1100"))
    request = t.amendment(saved, "2021-01-16", "3.05")
    # The amendment chooses stated shares or one shared budget for the cut January (D508); it names neither here.
    refused(request, "gas_amendment_swing_budget", "swingBudget")
    # The backend describes the cut January and suggests each binding's share of its totals by gas days; it records nothing.
    split = c.call("tickets/amend-split", request)
    cut = split["cut"]
    assert (
        cut["periodFrom"],
        cut["periodThrough"],
        cut["keptDays"],
        cut["periodDays"],
        cut["totalBasis"],
        cut["totalMinimum"],
        cut["totalMaximum"],
        cut["changeCount"],
    ) == ("2021-01-01", "2021-01-31", 15, 31, "per_period_v1", "29000", "32000", 10), (
        cut
    )
    assert (
        split["kept"]
        == split["successor"]
        == ["totalMinimum", "totalMaximum", "changeCount"]
    ), split
    expected = {}
    for key, total in (("totalMinimum", 29000), ("totalMaximum", 32000)):
        share = half_even(Fraction(total * 15, 31))
        expected[key] = (share, half_even(total - Fraction(Decimal(share))))
    assert {
        k: (split["suggestion"]["kept"][k], split["suggestion"]["successor"][k])
        for k in expected
    } == expected, split["suggestion"]
    assert expected["totalMaximum"] == (
        "15483.870967741935483871",
        "16516.129032258064516129",
    ), expected
    assert (
        split["budgets"] == ["stated", "shared"] and split["cut"]["shared"] is False
    ), split
    refused(request, "gas_amendment_swing_budget", "swingBudget")
    kept_share = {"totalMinimum": "14000", "totalMaximum": "16500", "changeCount": "3"}
    first_share = {"totalMinimum": "15000", "totalMaximum": "16000", "changeCount": "7"}

    def stated(
        kept: dict[str, str] = kept_share,
        first: dict[str, str] | None = first_share,
        period: str = "2021-01-01",
    ):
        return {
            **request,
            "swingSplit": {"periodFrom": period, "kept": kept, "successor": first},
        }

    refused(stated(first=None), "gas_amendment_swing_split", "firstPeriod")
    refused(
        stated(kept={**kept_share, "totalMaximum": "14050"}),
        "gas_amendment_swing_split",
        "keptSwingPeriod.totalMaximum",
    )
    refused(
        stated(first={k: v for k, v in first_share.items() if k != "changeCount"}),
        "gas_amendment_swing_split",
        "firstPeriod.changeCount",
    )
    refused(
        stated(period="2021-01-02"),
        "gas_amendment_swing_split",
        "keptSwingPeriod.periodFrom",
    )
    # Two changed days are already elected on the kept days: a stated count of one leaves them no feasible completion.
    refused(
        stated(kept={**kept_share, "changeCount": "1"}),
        "gas_amendment_swing_feasibility",
    )
    command = {**stated(), "operationId": str(uuid4())}
    amended = c.call("tickets/amend", command)
    assert c.call("tickets/amend", command) == amended and amended["revision"] == 2, (
        amended
    )
    kept, successor = saved["instrumentId"], amended["instrumentId"]

    def periods(binding):
        return [
            (
                p["from"],
                p["through"],
                p["appliedLower"],
                p["appliedUpper"],
                p["changeCount"],
                p["changesUsed"],
            )
            for p in t.ticket(saved["tradeId"], binding, 2)["actions"]["recordSwing"][
                "periods"
            ]
        ]

    assert periods(kept) == [("2021-01-01", "2021-01-15", "14000", "16500", 3, 2)], (
        periods(kept)
    )
    assert periods(successor) == [
        ("2021-01-16", "2021-01-31", "15000", "16000", 7, 0)
    ], periods(successor)
    # The kept binding elects within its own count of three.
    elect(ids(saved, kept), 2, ("2021-01-04", "1100"))
    over = elect(ids(saved, kept), 2, ("2021-01-05", "1100"), expected=422)
    assert over["code"] == "swing_feasibility", over
    elect(ids(saved, successor), 2, ("2021-01-20", "900"))
    early = t.book(
        coupled("2021-01-01", "2021-01-16", minimum="14000", maximum="16500", count=3)
    )
    elect(
        ids(early),
        1,
        ("2021-01-02", "1100"),
        ("2021-01-03", "1100"),
        ("2021-01-04", "1100"),
    )
    later = t.book(
        coupled(
            "2021-01-16",
            "2021-02-01",
            "3.05",
            minimum="15000",
            maximum="16000",
            count=7,
        )
    )
    elect(ids(later), 1, ("2021-01-20", "900"))
    values = {
        kept: t.value(saved["tradeId"], kept, 2),
        successor: t.value(saved["tradeId"], successor, 2),
    }
    assert values[kept] == t.value(early["tradeId"], early["instrumentId"], 1), values
    assert values[successor] == t.value(later["tradeId"], later["instrumentId"], 1), (
        values
    )
    worker_values(
        c,
        context,
        run_worker,
        (saved["tradeId"], kept, early["tradeId"], early["instrumentId"]),
        (saved["tradeId"], successor, later["tradeId"], later["instrumentId"]),
    )

    # A per-day total covers the days each binding holds and is never stated; a changed-day count always is.
    daily = t.book(body("2021-01-01", "2021-02-01", daily=False))
    counted = t.amendment(daily, "2021-01-16")
    split = c.call("tickets/amend-split", counted)
    assert (
        split["kept"] == split["successor"] == ["changeCount"]
        and split["suggestion"] is None
    ), split
    refused(
        {
            **counted,
            "swingSplit": {
                "periodFrom": "2021-01-01",
                "kept": {"totalMaximum": "15075", "changeCount": "1"},
                "successor": {"changeCount": "1"},
            },
        },
        "gas_amendment_swing_split",
        "keptSwingPeriod",
    )
    t.amend(
        {
            **counted,
            "swingSplit": {
                "periodFrom": "2021-01-01",
                "kept": {"changeCount": "1"},
                "successor": {"changeCount": "1"},
            },
        }
    )
    uncounted = body("2021-01-01", "2021-02-01", daily=False)
    for key in ("changeCount", "countRule"):
        uncounted["swingRights"][0].pop(key)
    plain = t.book(uncounted)
    request = t.amendment(plain, "2021-01-16")
    assert c.call("tickets/amend-split", request)["kept"] == [], request
    t.amend(request)
    split_review_checks(c, t, base)
    print(
        f"PASS split of a cut swing period (D503): a coupled January refuses without each binding's statement and with an incomplete, "
        f"unspaced or infeasible one; the suggestion is {split_text(expected)}; each binding elects and is valued under its own limits "
        f"as its twin ({values[kept]}, {values[successor]}) in base, up and down risk; a per-day total needs no statement",
        flush=True,
    )


def shared(request: dict[str, Any], period: str = "2021-01-01", **statements):
    """The amendment keeps the cut period's own limits as one budget across the bindings (D508).

    Args:
        request: Amendment request.
        period: First day of the shared period.
        **statements: Stated shares added to the split, which a shared budget refuses.

    Returns:
        The request with the period shared.
    """
    return {**request, "swingSplit": dict(periodFrom=period, shared=True, **statements)}


def shared_checks(
    c: PreviewClient,
    t: Trades,
    base,
    command: Callable[..., Any],
    elect: Callable[..., Any],
    ids: Callable[..., Any],
    context,
    run_worker: Callable[[], None],
    query,
):
    """D508: a coupled January cut at 16 January is kept as one budget across both bindings.

    The January is coupled by per-period totals and a changed-day count. The shared right is valued once over every
    January day, as an uncut twin is, and each binding is attributed the share of that value its gas days bear to
    January's 31, in base, up and down risk alike. Elections on either binding draw on the one budget.

    Args:
        c: Signed-in trader client.
        t: Trade calls in the trading context.
        base: Base gas composition request the January terms are built from.
        command: Builds the swing election command of a binding at a revision.
        elect: Records swing elections on a binding at a revision.
        ids: Returns the trade id and a binding id of a booking receipt.
        context: Trading context of the calls.
        run_worker: Runs the risk worker once.
        query: Runs SQL on the preview database and returns its text output.
    """

    def refused(request: dict[str, Any], code: str, field: str | None = None):
        got = t.amend(request, expected=422)
        assert (got["code"], got.get("field") if field else None) == (code, field), (
            code,
            field,
            got,
        )

    def read(saved: dict[str, Any], binding, at=context):
        return c.call(
            "gas/swing/read",
            {"context": at, "tradeId": saved["tradeId"], "instrumentId": binding},
        )

    def periods(saved: dict[str, Any], binding, revision: int = 2):
        return [
            (
                p["from"],
                p["through"],
                p["appliedLower"],
                p["appliedUpper"],
                p["changeCount"],
                p["changesUsed"],
            )
            for p in t.ticket(saved["tradeId"], binding, revision)["actions"][
                "recordSwing"
            ]["periods"]
        ]

    def right(saved: dict[str, Any], binding, revision: int = 2):
        return t.swing(saved["tradeId"], binding, revision)

    saved = t.book(coupled_january(base))
    elect(ids(saved), 1, ("2021-01-02", "1100"), ("2021-01-03", "1100"))
    pinned = {
        **context,
        "knowledgeMode": "retained",
        "contextId": read(saved, saved["instrumentId"])["context"]["contextId"],
    }
    # The new terms restate the January terms from 16 January unchanged, so one uncut twin holds every day of both.
    request = t.amendment(saved, "2021-01-16")
    refused(request, "gas_amendment_swing_budget", "swingBudget")
    refused(
        shared(request, kept={"changeCount": "3"}, successor={"changeCount": "7"}),
        "gas_amendment_swing_budget",
        "sharedSwingPeriod",
    )
    refused(
        shared(request, "2021-01-02"),
        "gas_amendment_swing_split",
        "sharedSwingPeriod.periodFrom",
    )
    assert c.call("tickets/amend-split", request)["budgets"] == ["stated", "shared"]
    # The preview values the amendment as it would be booked: the successor's share of the one January, valued with the kept
    # binding's days and elections, is 16/31 of an uncut twin's January with the same elections.
    before = t.book(coupled_january(base))
    elect(ids(before), 1, ("2021-01-02", "1100"), ("2021-01-03", "1100"))
    whole_before = Fraction(right(before, before["instrumentId"], 1)["counted"])
    (previewed,) = c.call("tickets/amend-preview", shared(request))["swingRights"]
    assert [
        (s["days"], s["periodDays"], Fraction(s["counted"]))
        for s in previewed["shared"]
    ] == [(16, 31, whole_before)], previewed["shared"]
    assert Fraction(previewed["counted"]) == whole_before * Fraction(16, 31), (
        previewed["counted"],
        whole_before,
    )
    amendment = {**shared(request), "operationId": str(uuid4())}
    amended = c.call("tickets/amend", amendment)
    assert c.call("tickets/amend", amendment) == amended and amended["revision"] == 2, (
        amended
    )
    kept, successor = saved["instrumentId"], amended["instrumentId"]
    # Both bindings apply the right's own January limits to every January day, with the elections of both.
    assert (
        periods(saved, kept)
        == periods(saved, successor)
        == [("2021-01-01", "2021-01-31", "29000", "32000", 10, 2)]
    ), (periods(saved, kept), periods(saved, successor))
    assert [
        (s["right"], s["from"], s["through"], s["days"], sorted(s["bindings"]))
        for s in read(saved, successor)["shared"]
    ] == [(0, "2021-01-01", "2021-01-31", 31, sorted([kept, successor]))], read(
        saved, successor
    )["shared"]
    # A read pinned before the amendment sees the uncut revision: one binding over January, no shared budget.
    assert read(saved, kept, pinned)["shared"] == []
    elect(ids(saved, successor), 2, ("2021-01-20", "900"))
    twin = t.book(coupled_january(base))
    elect(
        ids(twin),
        1,
        ("2021-01-02", "1100"),
        ("2021-01-03", "1100"),
        ("2021-01-20", "900"),
    )
    whole = Fraction(right(twin, twin["instrumentId"], 1)["counted"])
    reports = {kept: right(saved, kept), successor: right(saved, successor)}
    for binding, days in ((kept, 15), (successor, 16)):
        assert [
            (
                s["from"],
                s["through"],
                s["days"],
                s["periodDays"],
                Fraction(s["counted"]),
            )
            for s in reports[binding]["shared"]
        ] == [("2021-01-01", "2021-01-31", days, 31, whole)], reports[binding]["shared"]
        assert Fraction(reports[binding]["counted"]) == whole * Fraction(days, 31), (
            binding,
            reports[binding]["counted"],
            whole,
        )
    assert (
        Fraction(reports[kept]["counted"]) + Fraction(reports[successor]["counted"])
        == whole
        != 0
    )
    values = {
        kept: t.value(saved["tradeId"], kept, 2),
        successor: t.value(saved["tradeId"], successor, 2),
    }
    assert values[kept] + values[successor] == t.value(
        twin["tradeId"], twin["instrumentId"], 1
    ), values
    held = c.call(
        "trading/position",
        {
            "context": {**pinned, "convention": "trading_workspace_v1"},
            "tradeId": saved["tradeId"],
            "bindingId": kept,
            "revision": 1,
            "instrumentType": "physical_gas",
        },
    )["holding"]
    early_twin = t.book(coupled_january(base))
    elect(ids(early_twin), 1, ("2021-01-02", "1100"), ("2021-01-03", "1100"))
    assert (
        Fraction(held["presentValue"])
        == t.value(early_twin["tradeId"], early_twin["instrumentId"], 1)
        != values[kept]
    ), held
    rows = worker_rows(c, context, run_worker, saved["tradeId"], twin["tradeId"])
    for scenario in range(3):
        assert (
            rows[(saved["tradeId"], kept)][scenario]
            + rows[(saved["tradeId"], successor)][scenario]
            == rows[(twin["tradeId"], twin["instrumentId"])][scenario]
        ), rows
    # Without elections each binding is worth exactly its share by days of the one valuation, base, up and down.
    bare = t.book(coupled_january(base))
    split = t.amend(shared(t.amendment(bare, "2021-01-16")))
    bare_twin = t.book(coupled_january(base))
    rows = worker_rows(c, context, run_worker, bare["tradeId"], bare_twin["tradeId"])
    whole_rows = rows[(bare_twin["tradeId"], bare_twin["instrumentId"])]
    assert whole_rows[1] != whole_rows[2], whole_rows
    assert rows[(bare["tradeId"], bare["instrumentId"])] == tuple(
        v * Fraction(15, 31) for v in whole_rows
    ), rows
    assert rows[(bare["tradeId"], split["instrumentId"])] == tuple(
        v * Fraction(16, 31) for v in whole_rows
    ), rows

    # Elections on either binding draw on the one count of ten: three changed days are elected, seven more fill it.
    elect(
        ids(saved, kept),
        2,
        ("2021-01-04", "1100"),
        ("2021-01-05", "1100"),
        ("2021-01-06", "1100"),
        ("2021-01-07", "1100"),
    )
    filled = command(
        ids(saved, successor),
        2,
        ("2021-01-21", "900"),
        ("2021-01-22", "900"),
        ("2021-01-23", "900"),
    )
    first_outcome = c.call("gas/swing/record", filled)
    assert c.call("gas/swing/record", filled) == first_outcome
    for binding, day in ((kept, "2021-01-08"), (successor, "2021-01-24")):
        over = elect(ids(saved, binding), 2, (day, "1100"), expected=422)
        assert over["code"] == "swing_feasibility", over
    assert periods(saved, kept)[0][5] == periods(saved, successor)[0][5] == 10
    blocked_checks(c, t, base, elect, ids, run_worker)
    shared_review_checks(c, t, base, query)
    print(
        f"PASS shared swing budget (D508): a cut January refuses without a choice and with both; kept as one budget it is valued "
        f"once over 31 days as its uncut twin ({whole}), each binding attributed exactly its 15 or 16 of 31 days in base, up and "
        f"down risk; elections on either binding draw on the one count; a read pinned before the amendment has no shared budget",
        flush=True,
    )


def volatile_checks(
    c: PreviewClient, t: Trades, base, context, run_worker: Callable[[], None]
):
    """D508 with a nonzero January volatility, so the joint lattice prices every binding's open days.

    Each binding is worth exactly its days' share of an uncut twin, and the two add up to the twin in base, up and
    down.

    Args:
        c: Signed-in trader client.
        t: Trade calls in the trading context.
        base: Base gas composition request the January terms are built from.
        context: Trading context of the calls.
        run_worker: Runs the risk worker once.
    """
    writer = PreviewClient(c.url)
    writer.bootstrap()
    writer.call("profile", {"profile": "editor"})
    writer.call(
        "volatility-marks/record",
        {
            "context": context,
            "definitionRevisionId": base["definitionRevisionId"],
            "operationId": str(uuid4()),
            "reason": "Synthetic January swing volatility",
            "curve": "synthetic_swing_location",
            "marks": [{"month": "2021-01", "volatility": "0.6", "expectedRevision": 1}],
        },
    )
    held, twin = (
        t.book(coupled_january(base, count=4)),
        t.book(coupled_january(base, count=4)),
    )
    successor = t.amend(shared(t.amendment(held, "2021-01-16")))["instrumentId"]
    report = t.swing(twin["tradeId"], twin["instrumentId"], 1)
    whole = Fraction(report["counted"])
    assert [Fraction(m["volatility"]) for m in report["marks"]] == [
        Fraction(6, 10)
    ] and report["work"]["branches"] > 0, report
    for binding, days in ((held["instrumentId"], 15), (successor, 16)):
        shared_right = t.swing(held["tradeId"], binding, 2)
        assert [Fraction(s["counted"]) for s in shared_right["shared"]] == [
            whole
        ] and Fraction(shared_right["counted"]) == whole * Fraction(days, 31), (
            binding,
            shared_right["counted"],
            whole,
        )
    rows = worker_rows(c, context, run_worker, held["tradeId"], twin["tradeId"])
    uncut = rows[(twin["tradeId"], twin["instrumentId"])]
    assert uncut[1] != uncut[2], uncut
    for binding, days in ((held["instrumentId"], 15), (successor, 16)):
        assert rows[(held["tradeId"], binding)] == tuple(
            v * Fraction(days, 31) for v in uncut
        ), rows
    # A successor at another fixed price prices its own open days with its own Sides, and the kept binding prices them so
    # too: both value the one January alike, strictly between twins of January at either price, and each counts its share.
    priced = t.book(coupled_january(base, count=4))
    repriced = t.amend(shared(t.amendment(priced, "2021-01-16", "3.05")))[
        "instrumentId"
    ]
    dearer = t.swing(
        (other := t.book(coupled_january(base, price="3.05", count=4)))["tradeId"],
        other["instrumentId"],
        1,
    )
    mixed = {
        binding: t.swing(priced["tradeId"], binding, 2)
        for binding in (priced["instrumentId"], repriced)
    }
    joint = {Fraction(r["shared"][0]["counted"]) for r in mixed.values()}
    assert len(joint) == 1 and min(whole, Fraction(dearer["counted"])) < min(
        joint
    ) < max(whole, Fraction(dearer["counted"])), (joint, whole, dearer["counted"])
    for binding, days in ((priced["instrumentId"], 15), (repriced, 16)):
        assert Fraction(mixed[binding]["counted"]) == min(joint) * Fraction(days, 31), (
            binding,
            mixed[binding]["counted"],
        )
    print(
        f"PASS shared swing budget with January volatility 0.6 (D508): the joint lattice values the January once at {whole}, as an "
        f"uncut twin, and each binding is exactly its 15 or 16 of 31 days in base, up and down risk; with the successor at 3.05 "
        f"both bindings value it at {min(joint)}, between twins at 3 and 3.05",
        flush=True,
    )


def blocked_checks(
    c: PreviewClient,
    t: Trades,
    base,
    elect: Callable[..., Any],
    ids: Callable[..., Any],
    run_worker: Callable[[], None],
):
    """A shared January is unassessed on every binding once one of its days misses its deadline, as an uncut one is.

    At the 31 January frame the kept binding, whose own days are all elected, counts no value and reports unassessed
    days.

    Args:
        c: Signed-in trader client.
        t: Trade calls in the trading context.
        base: Base gas composition request the January terms are built from.
        elect: Records swing elections on a binding at a revision.
        ids: Returns the trade id and a binding id of a booking receipt.
        run_worker: Runs the risk worker once.
    """
    from tools.preview_client import initial_frame

    late = {
        **t.shared,
        "snapshotId": initial_frame(c.call("workspace"), "2021-01-31")["id"],
    }

    def holding(saved: dict[str, Any], binding, revision: int):
        return c.call(
            "trading/position",
            {
                "context": late,
                "tradeId": saved["tradeId"],
                "bindingId": binding,
                "revision": revision,
                "instrumentType": "physical_gas",
            },
        )["holding"]

    held, twin = t.book(coupled_january(base)), t.book(coupled_january(base))
    for saved in (held, twin):
        elect(ids(saved), 1, *[(f"2021-01-{n:02d}", "1000") for n in range(1, 16)])
    successor = t.amend(shared(t.amendment(held, "2021-01-16")))["instrumentId"]
    uncut = holding(twin, twin["instrumentId"], 1)
    assert (
        uncut["swingRights"][0]["counted"] is None
        and uncut["unassessedDays"] == 16
        and uncut["incomplete"]
    ), uncut
    for binding, days in ((held["instrumentId"], 15), (successor, 16)):
        bound = holding(held, binding, 2)
        (right,) = bound["swingRights"]
        assert (
            right["counted"] is None
            and [(s["counted"], s["attributed"], s["state"]) for s in right["shared"]]
            == [(None, None, "period_unassessed")]
            and bound["unassessedDays"] == days
            and bound["incomplete"]
        ), (binding, bound)
    # Each unassessed day is named, with its reason: the kept binding's elected days by the shared period they belong to.
    rows = risk_positions(c, late, run_worker, held["tradeId"])
    for binding, reason in (
        (held["instrumentId"], "shared_period_unassessed"),
        (successor, "missing_election"),
    ):
        row = rows[(held["tradeId"], binding)]
        named = {
            (d["sourceSlot"], d["day"]): (d["owner"], d["reason"])
            for e in row["entries"]
            for d in e["missingAssessments"]
        }
        assert len(named) == row["unassessedDays"] and reason in {
            r for _, r in named.values()
        }, (binding, row["unassessedDays"], named)
    # A shared period every binding has decided is assessed, even when the binding is not: here the successor's own
    # February day, due 72 hours ahead, has missed its deadline unelected.
    into_february = coupled_january(base, last="2021-02-02")
    for key in ("totalMinimum", "totalMaximum", "totalBasis"):
        into_february["swingRights"][0].pop(key)
    into_february["swingRights"][0]["leadHours"] = 72
    decided = t.book(into_february)
    elect(ids(decided), 1, *[(f"2021-01-{n:02d}", "1000") for n in range(1, 16)])
    later = t.amend(shared(t.amendment(decided, "2021-01-16")))["instrumentId"]
    elect(
        ids(decided, later), 2, *[(f"2021-01-{n:02d}", "1000") for n in range(16, 32)]
    )
    on = holding(decided, later, 2)
    (right,) = on["swingRights"]
    assert (
        right["counted"] is None
        and on["unassessedDays"] == 1
        and [
            (s["state"], s["counted"], s["attributed"], s["unassessedDays"])
            for s in right["shared"]
        ]
        == [("assessed", "0", "0", 0)]
    ), on


def shared_review_checks(c: PreviewClient, t: Trades, base, query):
    """D508 edges: later cuts, earlier statements, the successor's restatement and refusals shared with a split.

    A shared January cut again stays shared across three bindings; a period divided by statements is not shared
    later; a successor sharing the budget restates the right over the rest of the period; a new booking and a term
    extension refuse as for a split.

    Args:
        c: Signed-in trader client.
        t: Trade calls in the trading context.
        base: Base gas composition request the January terms are built from.
        query: Runs SQL on the preview database and returns its text output.
    """

    def refused(request: dict[str, Any], code: str, field: str | None = None):
        got = t.amend(request, expected=422)
        assert (got["code"], got.get("field") if field else None) == (code, field), (
            code,
            field,
            got,
        )

    def again(saved: dict[str, Any], binding, revision: int, day: str):
        ticket = t.ticket(saved["tradeId"], binding, revision)
        return {
            "context": t.context,
            "draft": restate(ticket["draft"], day),
            "tradeId": saved["tradeId"],
            "bindingId": binding,
            "expectedRevision": revision,
            "definitionRevisionId": ticket["definitionRevisionId"],
            "reason": "Synthetic later terms",
            "policy": RUNNING,
            "effectiveDay": day,
        }

    def counted(saved: dict[str, Any], binding, revision: int):
        return Fraction(t.swing(saved["tradeId"], binding, revision)["counted"])

    kept_share = {"totalMinimum": "14000", "totalMaximum": "16500", "changeCount": "3"}
    first_share = {"totalMinimum": "15000", "totalMaximum": "16000", "changeCount": "7"}
    # Cut again from 20 January, the shared January stays one budget: stated shares refuse, and so does no choice.
    saved = t.book(coupled_january(base))
    first = t.amend(shared(t.amendment(saved, "2021-01-16")))
    request = again(saved, first["instrumentId"], 2, "2021-01-20")
    described = t.c.call("tickets/amend-split", request)
    assert described["budgets"] == ["shared"] and described["cut"]["shared"] is True, (
        described
    )
    refused(request, "gas_amendment_swing_budget", "swingBudget")
    refused(
        Chain.split(
            request,
            {"totalMinimum": "3800", "totalMaximum": "4200", "changeCount": "2"},
            first_share,
            "2021-01-16",
        ),
        "gas_amendment_swing_budget",
        "keptSwingPeriod",
    )
    third = t.amend(shared(request, "2021-01-16"))
    whole = counted(twin := t.book(coupled_january(base)), twin["instrumentId"], 1)
    parts = [
        counted(saved, binding, 3)
        for binding in (
            saved["instrumentId"],
            first["instrumentId"],
            third["instrumentId"],
        )
    ]
    assert (
        parts == [whole * Fraction(days, 31) for days in (15, 4, 12)]
        and sum(parts) == whole
    ), (parts, whole)
    # A successor running on into February solves its own February apart: it counts its share of the shared January and
    # the whole of its February, as twins of January and of February alone have them.
    longer = t.book(coupled_january(base, last="2021-02-16", minimum="14000"))
    on = t.amend(shared(t.amendment(longer, "2021-01-16")))
    january = counted(
        twin := t.book(coupled_january(base, minimum="14000")), twin["instrumentId"], 1
    )
    february = counted(
        twin := t.book(
            coupled_january(base, "2021-02-01", "2021-02-16", minimum="14000")
        ),
        twin["instrumentId"],
        1,
    )
    assert (
        counted(longer, on["instrumentId"], 2) == january * Fraction(16, 31) + february
    ), (january, february)
    assert counted(longer, longer["instrumentId"], 2) == january * Fraction(15, 31)

    # A successor at another fixed price prices its own days with its own Sides. With no changed day allowed, January is
    # forced at the reference quantity, so its one valuation is the sum of twins of each binding's days at its own price.
    def forced(first: str, last: str, price: str, alone: bool = False):
        booked = coupled_january(base, first, last, price, count=0)
        if alone:
            for key in ("totalMinimum", "totalMaximum", "totalBasis"):
                booked["swingRights"][0].pop(key)
        return booked

    priced = t.book(forced("2021-01-01", "2021-02-01", "3"))
    repriced = t.amend(shared(t.amendment(priced, "2021-01-16", "3.05")))

    def alone(first: str, last: str, price: str):
        booked = t.book(forced(first, last, price, alone=True))
        return counted(booked, booked["instrumentId"], 1)

    whole = alone("2021-01-01", "2021-01-16", "3") + alone(
        "2021-01-16", "2021-02-01", "3.05"
    )
    assert whole != alone("2021-01-01", "2021-02-01", "3"), whole
    for binding, days in ((priced["instrumentId"], 15), (repriced["instrumentId"], 16)):
        report = t.swing(priced["tradeId"], binding, 2)
        assert [Fraction(s["counted"]) for s in report["shared"]] == [
            whole
        ] and Fraction(report["counted"]) == whole * Fraction(days, 31), report
    # A January an earlier amendment divided by statements is not shared later.
    stated = t.book(coupled_january(base))
    divided = t.amend(
        Chain.split(t.amendment(stated, "2021-01-16"), kept_share, first_share)
    )
    request = again(stated, divided["instrumentId"], 2, "2021-01-20")
    assert t.c.call("tickets/amend-split", request)["budgets"] == ["stated"]
    refused(
        shared(request, "2021-01-16"), "gas_amendment_swing_shared", "sharedSwingPeriod"
    )
    # A successor shares the budget only by restating the right unchanged over every remaining January day.
    held = t.book(coupled_january(base))
    reshaped = t.amendment(held, "2021-01-16")
    reshaped["draft"]["swingRights"][0].update(swing_total_max="31000")
    refused(shared(reshaped), "gas_amendment_swing_shared", "swingRights")
    dropped = t.amendment(held, "2021-01-16")
    dropped["draft"].pop("swingRights")
    refused(shared(dropped), "gas_amendment_swing_shared", "swingRights")
    short = t.amendment(held, "2021-01-16")
    Chain.side_from(short["draft"], "short", "2021-01-16", "2021-01-25")
    refused(shared(short), "gas_amendment_swing_shared", "physicalSides")
    # A successor that takes the other side of the gas on the same location does not share the budget.
    turned = t.amendment(held, "2021-01-16")
    for side in turned["draft"]["sides"]:
        if "direction" in side["values"]:
            side["values"]["direction"] = "deliver"
        if "cash_direction" in side["values"]:
            side["values"]["cash_direction"] = "receive"
    refused(shared(turned), "gas_amendment_swing_shared", "physicalSides")
    # Its preview refuses alike, before anything is offered for booking.
    previewed = t.c.call("tickets/amend-preview", shared(turned), expected=422)
    assert (previewed["code"], previewed.get("field")) == (
        "gas_amendment_swing_shared",
        "physicalSides",
    ), previewed
    restatement_input_checks(t, base, held, query)
    # A per-day total alone couples nothing, so nothing is shared.
    daily = swing_body(base, "2021-01-01", "2021-02-01", daily=False)
    for key in ("changeCount", "countRule"):
        daily["swingRights"][0].pop(key)
    refused(
        shared(t.amendment(t.book(daily), "2021-01-16")),
        "gas_amendment_swing_split",
        "sharedSwingPeriod",
    )
    # A term the new terms extend refuses before any choice.
    term = coupled_january(base)
    term["swingRights"][0]["limitPeriod"] = "term"
    extended = t.amendment(t.book(term), "2021-01-16")
    Chain.past_january(extended["draft"])
    refused(shared(extended), "gas_amendment_swing_extension")
    # A shared budget belongs to a running amendment that cuts a period: a new booking and its preview refuse it.
    booking = {
        **coupled_january(base),
        "sharedSwingPeriod": {"periodFrom": "2021-01-01"},
    }
    for route in ("gas/composition/book", "gas/composition/preview"):
        assert (
            t.c.call(route, {**booking, "operationId": str(uuid4())}, expected=422)[
                "code"
            ]
            == "gas_amendment_swing_split"
        ), route


def native_amendment(
    booked: dict[str, Any], saved: dict[str, Any], effective: str = "2021-01-16"
):
    """The terms of a running amendment of a booked coupled January, as the native gas preview reads them.

    The amendment runs from the effective day and shares the cut January.

    Args:
        booked: Gas composition request the trade was booked from.
        saved: Booking receipt of the trade to amend.
        effective: Gas day the restated terms take effect.

    Returns:
        The native amendment request.
    """
    return {
        **booked,
        "operationId": str(uuid4()),
        "tradeId": saved["tradeId"],
        "bindingId": saved["instrumentId"],
        "expectedRevision": 1,
        "reason": "Synthetic native amendment",
        "amendmentPolicy": RUNNING,
        "effectiveDay": effective,
        "sharedSwingPeriod": {"periodFrom": "2021-01-01"},
        "swingRights": [dict(booked["swingRights"][0])],
        "physicalSides": [
            {**p, "deliveryFrom": effective} for p in booked["physicalSides"]
        ],
    }


def restatement_input_checks(t: Trades, base, held: dict[str, Any], query):
    """D508: the restatement check refuses by the field that differs.

    It leaves a malformed swing quantity to the right's own refusal, which an amendment gets alike with or without a
    shared budget.

    Args:
        t: Trade calls in the trading context.
        base: Base gas composition request the January terms are built from.
        held: Booking receipt of the coupled January trade the checks amend.
        query: Runs SQL on the preview database and returns its text output.
    """

    def code(route: str, body: dict[str, Any]):
        got = t.c.call(route, {**body, "operationId": str(uuid4())}, expected=422)
        return got["code"], got.get("field")

    def native_refusal(body: dict[str, Any]):
        """The refusal the native writer takes from the amendment's terms before it admits them, or None.

        Args:
            body: Native amendment request.

        Returns:
            The refusal, or None when the writer has none.
        """
        terms = json.dumps(body).replace("'", "''")
        found = query(f"""SELECT trading.gas_swing_amendment_refusal(r.catalog_id,'{held["tradeId"]}','2021-01-16',
          trading.gas_swing_cut(r.catalog_id,'{held["tradeId"]}',1,'2021-01-16'),'{terms}'::jsonb)
          FROM trading.gas_swing_rights r WHERE r.instrument_id='{held["instrumentId"]}';""")
        return json.loads(found) if found else None

    booked = coupled_january(base)
    # A malformed daily minimum is the right's own refusal by its field, as with stated shares: the native preview names
    # it, the ticket's preview and amendment name its ticket field, and the native writer's restatement check leaves it to
    # the right's writer.
    malformed, stated = native_amendment(booked, held), native_amendment(booked, held)
    for terms in (malformed, stated):
        terms["swingRights"][0]["dailyMinimum"] = "1,000"
    stated.pop("sharedSwingPeriod")
    stated["keptSwingPeriod"] = {
        "periodFrom": "2021-01-01",
        "totalMinimum": "14000",
        "totalMaximum": "16500",
        "changeCount": 3,
    }
    stated["swingRights"][0]["firstPeriod"] = {
        "totalMinimum": "15000",
        "totalMaximum": "16000",
        "changeCount": 7,
    }
    assert (
        code("gas/composition/preview", malformed)
        == code("gas/composition/preview", stated)
        == ("swing_right", "dailyMinimum")
    )
    assert native_refusal(malformed) is None
    ticket = t.amendment(held, "2021-01-16")
    ticket["draft"]["swingRights"][0]["swing_daily_min"] = "1,000"
    for route in ("tickets/amend-preview", "tickets/amend"):
        assert (
            code(route, shared(ticket))
            == code(route, ticket)
            == ("swing_right", "swing_daily_min")
        ), route
    # A physical quantity or day, or an identifier, that does not parse is likewise the composition's own refusal: a
    # quantity as with stated shares, a first day of a term right as for an amendment with no budget to choose, and an
    # identifier the native writer's restatement check leaves to it as it does with stated shares.
    priced, stated = native_amendment(booked, held), native_amendment(booked, held)
    for terms in (priced, stated):
        terms["physicalSides"][0]["quantity"] = "1,000"
    stated.pop("sharedSwingPeriod")
    stated["keptSwingPeriod"] = {
        "periodFrom": "2021-01-01",
        "totalMinimum": "14000",
        "totalMaximum": "16500",
        "changeCount": 3,
    }
    stated["swingRights"][0]["firstPeriod"] = {
        "totalMinimum": "15000",
        "totalMaximum": "16000",
        "changeCount": 7,
    }
    assert (
        code("gas/composition/preview", priced)
        == code("gas/composition/preview", stated)
        == ("numeric_format", None)
    )
    assert native_refusal(priced) is None
    term = coupled_january(base)
    term["swingRights"][0]["limitPeriod"] = "term"
    undated = native_amendment(term, t.book(term))
    daily = swing_body(base, "2021-01-01", "2021-02-01")
    unchosen = {
        k: v
        for k, v in native_amendment(daily, t.book(daily)).items()
        if k != "sharedSwingPeriod"
    }
    for terms in (undated, unchosen):
        terms["physicalSides"][0]["deliveryFrom"] = "2021-01-xx"
    assert (
        code("gas/composition/preview", undated)
        == code("gas/composition/preview", unchosen)
        == ("calendar_definition", None)
    )
    for key in ("definitionRevisionId", "gasSetupId"):
        assert (
            native_refusal({**native_amendment(booked, held), key: "synthetic"}) is None
        ), key
    # A source with no last day holds no remaining day of the period. The preview and the ticket refuse it first as an
    # incomplete term; the native writer's restatement check refuses it too.
    open_ended = native_amendment(booked, held)
    open_ended["physicalSides"][0]["deliveryTo"] = None
    assert native_refusal(open_ended) == {
        "code": "gas_amendment_swing_shared",
        "field": "physicalSides",
    }
    # Another definition revision, another gas setup, or an exercise right on the successor.
    for key, value in (
        ("definitionRevisionId", str(uuid4())),
        ("gasSetupId", str(uuid4())),
        (
            "exerciseRights",
            [
                {
                    "entries": ["gas"],
                    "period": "delivery_day",
                    "holder": "us",
                    "settlement": "physical",
                    "leadHours": 6,
                }
            ],
        ),
    ):
        assert code(
            "gas/composition/preview", {**native_amendment(booked, held), key: value}
        ) == ("gas_amendment_swing_shared", key), key
    request = shared(t.amendment(held, "2021-01-16"))
    assert code("tickets/amend", {**request, "definitionRevisionId": str(uuid4())}) == (
        "gas_amendment_swing_shared",
        "definitionRevisionId",
    )


def worker_rows(c: PreviewClient, context, run_worker: Callable[[], None], *trades):
    """The risk worker's base, up and down values of every binding of the given trades.

    Args:
        c: Signed-in client whose URL the risk client uses.
        context: Trading context of the valuation.
        run_worker: Runs the risk worker once.
        *trades: Trade ids to value.

    Returns:
        The base, up and down values by trade id and binding id.
    """
    return {
        key: tuple(Fraction(p["values"][k]) for k in ("base", "up", "down"))
        for key, p in risk_positions(c, context, run_worker, *trades).items()
    }


def risk_positions(c: PreviewClient, context, run_worker: Callable[[], None], *trades):
    """The risk worker's holdings rows of every binding of the given trades.

    Args:
        c: Signed-in client whose URL the risk client uses.
        context: Trading context of the valuation.
        run_worker: Runs the risk worker once.
        *trades: Trade ids to value.

    Returns:
        The holdings rows by trade id and binding id.
    """
    risk = PreviewClient(c.url)
    risk.bootstrap()
    risk.call("profile", {"profile": "risk"})
    scope = {
        "context": {**context, "convention": "trading_workspace_v1"},
        "bookIds": [],
        "portfolioIds": [],
        "tradeIds": sorted(trades),
    }
    catalog = risk.call("portfolio/risk/catalog", scope)
    assert not catalog["excludedPositions"], catalog["excludedPositions"]
    request = {
        **scope,
        "context": {
            **scope["context"],
            "knowledgeMode": "retained",
            "contextId": catalog["context"]["contextId"],
        },
        "detail": "holdings",
        "convention": catalog["convention"],
        "numericalPolicy": catalog["numericalPolicy"],
        "pricingPolicy": catalog["pricingPolicy"],
        "stress": [],
        "bumps": [
            {
                "factor": catalog["factors"][0]["factor"],
                "size": "0.1",
                "convention": catalog["bumpConvention"],
            }
        ],
    }
    job = risk.call(
        "portfolio/risk/jobs", {"requestId": str(uuid4()), "request": request}
    )
    run_worker()
    done = risk.call("portfolio/risk/jobs/" + job["id"])
    assert done["state"] == "completed", done
    return {
        (p["tradeId"], p["bindingId"]): p
        for p in done["result"]["factors"][0]["positions"]
    }


def split_review_checks(c: PreviewClient, t: Trades, base):
    """D503 edges: re-amendments and the chain of periods in question.

    The edges also cover a share no completion can meet and statements on a new booking.

    Args:
        c: Signed-in trader client; not used here.
        t: Trade calls in the trading context.
        base: Base gas composition request the January terms are built from.
    """

    def refused(
        request: dict[str, dict[str, str | None]], code: str, field: str | None = None
    ):
        got = t.amend(request, expected=422)
        assert (got["code"], got.get("field") if field else None) == (code, field), (
            code,
            field,
            got,
        )

    def split(
        request: dict[str, int | str],
        kept: dict[str, str] | None = None,
        first: dict[str, str] | None = None,
    ):
        return {
            **request,
            "swingSplit": {
                "periodFrom": "2021-01-01",
                "kept": kept,
                "successor": first,
            },
        }

    first_share = {"totalMinimum": "15000", "totalMaximum": "16000", "changeCount": "7"}
    reamendment_checks(t, base, split, first_share)
    Chain(t, base).run()
    # With no election recorded, fifteen kept days at most 1 100 cannot reach a stated minimum of 20 000.
    idle = t.book(coupled_january(base))
    refused(
        split(
            t.amendment(idle, "2021-01-16"),
            {"totalMinimum": "20000", "totalMaximum": "20100", "changeCount": "3"},
            first_share,
        ),
        "gas_amendment_swing_feasibility",
    )
    # A statement of a cut period belongs to a running amendment that cuts one: a new booking refuses either.
    stated = coupled_january(base)
    stated["swingRights"][0]["firstPeriod"] = {
        "totalMinimum": "15000",
        "totalMaximum": "16000",
        "changeCount": 7,
    }
    assert (
        t.c.call(
            "gas/composition/book",
            {**stated, "operationId": str(uuid4())},
            expected=422,
        )["code"]
        == "gas_amendment_swing_split"
    )
    kept = {
        **coupled_january(base),
        "keptSwingPeriod": {"periodFrom": "2021-01-01", "changeCount": 3},
    }
    assert (
        t.c.call(
            "gas/composition/book", {**kept, "operationId": str(uuid4())}, expected=422
        )["code"]
        == "gas_amendment_swing_split"
    )
    # A preview of a new trade refuses them alike.
    assert (
        t.c.call(
            "gas/composition/preview",
            {**stated, "operationId": str(uuid4())},
            expected=422,
        )["code"]
        == "gas_amendment_swing_split"
    )
    assert (
        t.c.call(
            "gas/composition/preview",
            {**kept, "operationId": str(uuid4())},
            expected=422,
        )["code"]
        == "gas_amendment_swing_split"
    )


def reamendment_checks(
    t: Trades,
    base,
    split: Callable[..., dict[str, dict[str, str | None]]],
    first_share: dict[str, str],
):
    """A second amendment from the same 16 January drops the first successor before it starts.

    The kept binding keeps its share; the new successor starts inside the cut January and states its own first period.
    One from 20 January cuts the first successor's January, whose own stated limits it divides.

    Args:
        t: Trade calls in the trading context.
        base: Base gas composition request the January terms are built from.
        split: Adds an explicit swing split with kept and successor shares to a
            request.
        first_share: Successor share of each limit for the first period.
    """

    def refused(request: dict[str, Any], code: str, field: str | None = None):
        got = t.amend(request, expected=422)
        assert (got["code"], got.get("field") if field else None) == (code, field), (
            code,
            field,
            got,
        )

    saved = t.book(coupled_january(base))
    first = t.amend(
        split(
            t.amendment(saved, "2021-01-16"),
            {"totalMinimum": "14000", "totalMaximum": "16500", "changeCount": "3"},
            first_share,
        )
    )

    def again(day: str, revision: int = 2, binding=first["instrumentId"]):
        ticket = t.ticket(saved["tradeId"], binding, revision)
        return {
            "context": t.context,
            "draft": restate(ticket["draft"], day, "3.1"),
            "tradeId": saved["tradeId"],
            "bindingId": binding,
            "expectedRevision": revision,
            "definitionRevisionId": ticket["definitionRevisionId"],
            "reason": "Synthetic terms from the same gas day",
            "policy": RUNNING,
            "effectiveDay": day,
        }

    same = again("2021-01-16")
    described = t.c.call("tickets/amend-split", same)
    assert (
        described["kept"] == []
        and described["successor"] == ["totalMinimum", "totalMaximum", "changeCount"]
        and described["suggestion"] is None
        and described["cut"]["periodThrough"] == "2021-01-15"
    ), described
    refused(same, "gas_amendment_swing_split", "firstPeriod")
    refused(
        split(same, {"changeCount": "3"}, first_share),
        "gas_amendment_swing_split",
        "keptSwingPeriod",
    )
    later = {"totalMinimum": "15500", "totalMaximum": "16200", "changeCount": "6"}
    third = t.amend(split(same, None, later))
    assert third["revision"] == 3, third

    def periods(binding):
        return [
            (
                p["from"],
                p["through"],
                p["appliedLower"],
                p["appliedUpper"],
                p["changeCount"],
            )
            for p in t.ticket(saved["tradeId"], binding, 3)["actions"]["recordSwing"][
                "periods"
            ]
        ]

    assert periods(saved["instrumentId"]) == [
        ("2021-01-01", "2021-01-15", "14000", "16500", 3)
    ], periods(saved["instrumentId"])
    assert periods(third["instrumentId"]) == [
        ("2021-01-16", "2021-01-31", "15500", "16200", 6)
    ], periods(third["instrumentId"])
    cut = t.c.call("tickets/amend-split", again("2021-01-20", 3, third["instrumentId"]))
    assert cut["kept"] == ["totalMinimum", "totalMaximum", "changeCount"] and (
        cut["cut"]["periodFrom"],
        cut["cut"]["keptDays"],
        cut["cut"]["periodDays"],
        cut["cut"]["totalMinimum"],
        cut["cut"]["totalMaximum"],
        cut["cut"]["changeCount"],
    ) == ("2021-01-16", 4, 16, "15500", "16200", 6), cut
    # Totals one planning step apart cannot be shared pro rata within a step on either side: the backend says so instead.
    narrow = t.book(coupled_january(base, minimum="31000", maximum="31100"))
    suggested = t.c.call("tickets/amend-split", t.amendment(narrow, "2021-01-16"))[
        "suggestion"
    ]
    assert (
        suggested["kept"] is None
        and suggested["successor"] is None
        and suggested["belowStep"] == ["kept", "successor"]
    ), suggested


class Chain:
    """D503 across a chain of amendments.

    Wherever the right already governs days of a coupled January before the effective day, on any binding of the head
    revision, a successor whose swing source starts inside January states its own first period. Only a binding cut now
    states a share, and no pro rata total is suggested from a share already stated.
    """

    kept_share: ClassVar[dict] = {
        "totalMinimum": "14000",
        "totalMaximum": "16500",
        "changeCount": "3",
    }
    first_share: ClassVar[dict] = {
        "totalMinimum": "15000",
        "totalMaximum": "16000",
        "changeCount": "7",
    }

    def __init__(self, t: Trades, base):
        """Stores the trade calls and the base terms each check books from.

        Args:
            t: Trade calls in the trading context.
            base: Base gas composition request the January terms are built from.
        """
        self.t, self.base = t, base

    @staticmethod
    def split(
        request: dict[str, Any],
        kept: dict[str, Any] | None = None,
        first: dict[str, Any] | None = None,
        period: str = "2021-01-01",
    ):
        """The request with an explicit swing split into kept and successor shares.

        Args:
            request: Amendment request.
            kept: Kept binding's share of each limit.
            first: Successor's share of each limit.
            period: First day of the split period.

        Returns:
            A copy of `request` with the swing split.
        """
        return {
            **request,
            "swingSplit": {"periodFrom": period, "kept": kept, "successor": first},
        }

    def refused(self, request: dict[str, Any], code: str, field: str | None = None):
        """Asserts an amendment is refused with `code` and, if given, `field`.

        Args:
            request: Amendment request.
            code: Expected refusal code.
            field: Expected refused field, if any.
        """
        got = self.t.amend(request, expected=422)
        assert (got["code"], got.get("field") if field else None) == (code, field), (
            code,
            field,
            got,
        )

    def again(self, saved: dict[str, Any], binding, revision: int, day: str):
        """A later running amendment of a binding's revision from `day` at 3.1.

        Args:
            saved: Booking receipt of the trade.
            binding: Binding to amend.
            revision: Revision the amendment expects.
            day: Gas day the restated terms take effect.

        Returns:
            The amendment request.
        """
        ticket = self.t.ticket(saved["tradeId"], binding, revision)
        return {
            "context": self.t.context,
            "draft": restate(ticket["draft"], day, "3.1"),
            "tradeId": saved["tradeId"],
            "bindingId": binding,
            "expectedRevision": revision,
            "definitionRevisionId": ticket["definitionRevisionId"],
            "reason": "Synthetic later terms",
            "policy": RUNNING,
            "effectiveDay": day,
        }

    def periods(self, saved: dict[str, Any], binding, revision: int):
        """A binding revision's swing periods with their applied limits and counts.

        Args:
            saved: Booking receipt of the trade.
            binding: Binding id.
            revision: Trade revision.

        Returns:
            Each period's start, end, applied lower and upper limits and changed-day
            count.
        """
        return [
            (
                p["from"],
                p["through"],
                p["appliedLower"],
                p["appliedUpper"],
                p["changeCount"],
            )
            for p in self.t.ticket(saved["tradeId"], binding, revision)["actions"][
                "recordSwing"
            ]["periods"]
        ]

    def restated_from_20th(
        self, saved: dict[str, Any], first: dict[str, Any], label: str
    ):
        """A second amendment from 20 January restates the right on the gas side: only its first period is stated.

        Args:
            saved: Booking receipt of the trade.
            first: Receipt of the first amendment, naming the first successor.
            label: Case label reported by failed assertions.
        """
        t = self.t
        request = self.again(saved, first["instrumentId"], 2, "2021-01-20")
        request["draft"]["swingRights"] = t.ticket(
            saved["tradeId"], saved["instrumentId"], 2
        )["draft"]["swingRights"]
        described = t.c.call("tickets/amend-split", request)
        assert (
            described["kept"] == []
            and described["successor"]
            == ["totalMinimum", "totalMaximum", "changeCount"]
            and described["suggestion"] is None
            and described["withheld"] == "period_already_cut"
        ), (label, described)
        self.refused(request, "gas_amendment_swing_split", "firstPeriod")
        third = t.amend(
            self.split(
                request,
                None,
                {"totalMinimum": "11500", "totalMaximum": "12500", "changeCount": "5"},
            )
        )
        assert self.periods(saved, third["instrumentId"], 3) == [
            ("2021-01-20", "2021-01-31", "11500", "12500", 5)
        ], label
        assert self.periods(saved, saved["instrumentId"], 3) == [
            ("2021-01-01", "2021-01-15", "14000", "16500", 3)
        ], label

    def dropped_right(self):
        """The first successor drops the right; a second amendment from 20 January restates it."""
        saved = self.t.book(coupled_january(self.base))
        request = self.t.amendment(saved, "2021-01-16")
        request["draft"].pop("swingRights", None)
        self.restated_from_20th(
            saved, self.t.amend(self.split(request, self.kept_share)), "dropped right"
        )

    def late_source(self):
        """The first successor's swing source starts on 25 January, after the second amendment's day."""
        saved = self.t.book(coupled_january(self.base))
        request = self.t.amendment(saved, "2021-01-16")
        self.side_from(request["draft"], "late", "2021-01-25")
        first = self.t.amend(
            self.split(
                request,
                self.kept_share,
                {"totalMinimum": "6800", "totalMaximum": "7200", "changeCount": "3"},
            )
        )
        self.restated_from_20th(saved, first, "late source")

    def before_first_cut(self):
        """From 10 January the kept share is cut now, measured against the whole January.

        It is divided by statement alone: a stated share has no pro rata base.
        """
        t = self.t
        saved = t.book(coupled_january(self.base))
        first = t.amend(
            self.split(
                t.amendment(saved, "2021-01-16"), self.kept_share, self.first_share
            )
        )
        request = self.again(saved, first["instrumentId"], 2, "2021-01-10")
        described = t.c.call("tickets/amend-split", request)
        cut = described["cut"]
        assert (
            cut["periodFrom"],
            cut["keptDays"],
            cut["periodStart"],
            cut["periodEnd"],
            cut["calendarDays"],
            cut["totalMinimum"],
            described["kept"],
            described["successor"],
            described["suggestion"],
            described["withheld"],
        ) == (
            "2021-01-01",
            9,
            "2021-01-01",
            "2021-01-31",
            31,
            "14000",
            ["totalMinimum", "totalMaximum", "changeCount"],
            ["totalMinimum", "totalMaximum", "changeCount"],
            None,
            "stated_share",
        ), described
        kept = {"totalMinimum": "8800", "totalMaximum": "9300", "changeCount": "3"}
        self.refused(
            self.split(request, kept), "gas_amendment_swing_split", "firstPeriod"
        )
        third = t.amend(
            self.split(
                request,
                kept,
                {"totalMinimum": "21500", "totalMaximum": "22500", "changeCount": "7"},
            )
        )
        assert self.periods(saved, saved["instrumentId"], 3) == [
            ("2021-01-01", "2021-01-09", "8800", "9300", 3)
        ]
        assert self.periods(saved, third["instrumentId"], 3) == [
            ("2021-01-10", "2021-01-31", "21500", "22500", 7)
        ]

    def inside_first_successor(self):
        """From 20 January, inside the first successor's stated first period, booked: it states its share of it."""
        t = self.t
        saved = t.book(coupled_january(self.base))
        first = t.amend(
            self.split(
                t.amendment(saved, "2021-01-16"), self.kept_share, self.first_share
            )
        )
        request = self.again(saved, first["instrumentId"], 2, "2021-01-20")
        described = t.c.call("tickets/amend-split", request)
        assert (
            described["cut"]["periodFrom"],
            described["cut"]["keptDays"],
            described["withheld"],
        ) == ("2021-01-16", 4, "stated_share"), described
        # The first successor's share is named by the first day it holds of January.
        third = t.amend(
            self.split(
                request,
                {"totalMinimum": "3800", "totalMaximum": "4200", "changeCount": "2"},
                {"totalMinimum": "11500", "totalMaximum": "12500", "changeCount": "5"},
                "2021-01-16",
            )
        )
        assert self.periods(saved, first["instrumentId"], 3) == [
            ("2021-01-16", "2021-01-19", "3800", "4200", 2)
        ]
        assert self.periods(saved, third["instrumentId"], 3) == [
            ("2021-01-20", "2021-01-31", "11500", "12500", 5)
        ]

    def replacement_preview(self):
        """A whole replacement states no split: its preview refuses one."""
        t = self.t
        whole = t.book(coupled_january(self.base))
        ticket = t.ticket(whole["tradeId"], whole["instrumentId"], 1)
        replacement = {
            "context": t.context,
            "draft": ticket["draft"],
            "tradeId": whole["tradeId"],
            "bindingId": whole["instrumentId"],
            "expectedRevision": 1,
            "definitionRevisionId": ticket["definitionRevisionId"],
            "reason": "Synthetic replacement",
            "policy": "future_gas_composition_replace_v1",
            "swingSplit": {
                "periodFrom": "2021-01-01",
                "kept": {"changeCount": "3"},
                "successor": None,
            },
        }
        assert (
            t.c.call("tickets/amend-preview", replacement, expected=422)["code"]
            == "gas_amendment_swing_split"
        )

    @staticmethod
    def side_from(draft: dict[str, Any], code, day: str, until: str | None = None):
        """A swing source and its fixed payment, copied from the gas side and its strike, from a gas day.

        Args:
            draft: Ticket draft that receives the source and its strike.
            code: Code of the new source; its strike is coded with `_strike` added.
            day: First gas day of the source.
            until: Gas day the source ends, if given.
        """
        sides = {side["code"]: side for side in draft["sides"]}
        source, strike = deepcopy(sides["gas"]), deepcopy(sides["strike"])
        source["code"], strike["code"] = code, code + "_strike"
        source["values"]["delivery_from"] = strike["values"]["cash_start"] = day
        if until:
            source["values"]["delivery_to"] = strike["values"]["cash_end"] = until
        strike["values"]["cash_source"] = code
        draft["sides"] += [source, strike]
        draft["swingRights"][0].update(
            swing_side=code, swing_entries=[code, code + "_strike"]
        )

    def after_named_period(self):
        """A January term is cut at 10 January; its successor's monthly right is on a source from 10 to 24 January.

        From 20 January that successor's January is cut now and named, but the term runs on to 31 January: a new
        successor whose source starts on 27 January, after the named period, still states its own first period.
        """
        t = self.t
        term = coupled_january(self.base)
        term["swingRights"][0]["limitPeriod"] = "term"
        saved = t.book(term)
        request = t.amendment(saved, "2021-01-10")
        self.side_from(request["draft"], "late", "2021-01-10", "2021-01-25")
        request["draft"]["swingRights"][0]["swing_limit_period"] = "delivery_month"
        first = t.amend(
            self.split(
                request,
                {"totalMinimum": "8800", "totalMaximum": "9300", "changeCount": "3"},
                {"totalMinimum": "14800", "totalMaximum": "15200", "changeCount": "3"},
            )
        )
        request = self.again(saved, first["instrumentId"], 2, "2021-01-20")
        self.side_from(request["draft"], "later", "2021-01-27")
        described = t.c.call("tickets/amend-split", request)
        assert described["successor"] == [
            "totalMinimum",
            "totalMaximum",
            "changeCount",
        ], described
        assert (
            described["cut"]["periodFrom"],
            described["cut"]["periodEnd"],
            described["kept"],
            described["cut"]["successorUntil"],
            described["withheld"],
        ) == (
            "2021-01-10",
            "2021-01-24",
            ["totalMinimum", "totalMaximum", "changeCount"],
            "2021-01-31",
            "stated_share",
        ), described
        kept = {"totalMinimum": "9800", "totalMaximum": "10200", "changeCount": "2"}
        self.refused(
            self.split(request, kept, None, "2021-01-10"),
            "gas_amendment_swing_split",
            "firstPeriod",
        )
        third = t.amend(
            self.split(
                request,
                kept,
                {"totalMinimum": "4800", "totalMaximum": "5200", "changeCount": "2"},
                "2021-01-10",
            )
        )
        assert self.periods(saved, third["instrumentId"], 3) == [
            ("2021-01-27", "2021-01-31", "4800", "5200", 2)
        ]
        assert self.periods(saved, first["instrumentId"], 3) == [
            ("2021-01-10", "2021-01-19", "9800", "10200", 2)
        ]

    @staticmethod
    def past_january(draft: dict[str, Any]):
        """The new terms' sides run on to 15 February.

        Args:
            draft: Ticket draft whose sides are extended in place.
        """
        for side in draft["sides"]:
            for name in ("delivery_to", "cash_end"):
                if name in side["values"]:
                    side["values"][name] = "2021-02-15"

    def term(self):
        """Books the coupled January with its limits over the whole term.

        Returns:
            The booking receipt.
        """
        term = coupled_january(self.base)
        term["swingRights"][0]["limitPeriod"] = "term"
        return self.t.book(term)

    def other_days(self):
        """A successor whose swing source holds 16 to 24 January states its own first period.

        The January is cut at 16 January, and the successor's first period is not the rest of January. Only the kept
        share is suggested, and the answer says why.
        """
        request = self.t.amendment(
            self.t.book(coupled_january(self.base)), "2021-01-16"
        )
        self.side_from(request["draft"], "short", "2021-01-16", "2021-01-25")
        described = self.t.c.call("tickets/amend-split", request)
        suggestion = described["suggestion"]
        got = (
            suggestion["successorWithheld"],
            suggestion["successor"],
            described["successor"],
            bool(suggestion["kept"]),
        )
        assert got == (
            "other_days",
            None,
            ["totalMinimum", "totalMaximum", "changeCount"],
            True,
        ), (got, described)

    def other_shape(self):
        """A successor's monthly right that counts no changed days limits January another way: no successor share."""
        request = self.t.amendment(
            self.t.book(coupled_january(self.base)), "2021-01-16"
        )
        request["draft"]["swingRights"][0].update(
            swing_change_count=None, swing_count_rule=None
        )
        described = self.t.c.call("tickets/amend-split", request)
        suggestion = described["suggestion"]
        got = (
            suggestion["successorWithheld"],
            suggestion["successor"],
            described["successor"],
            bool(suggestion["kept"]),
        )
        assert got == ("other_shape", None, ["totalMinimum", "totalMaximum"], True), (
            got,
            described,
        )

    def reshaped(self):
        """A successor restating the right for its whole term has no first period to fill.

        It states its share in its own term limits. Only the kept share is suggested, and nothing is said of a successor
        share.
        """
        request = self.t.amendment(
            self.t.book(coupled_january(self.base)), "2021-01-16"
        )
        request["draft"]["swingRights"][0].update(
            swing_limit_period="term",
            swing_total_min="15000",
            swing_total_max="16000",
            swing_change_count="7",
        )
        described = self.t.c.call("tickets/amend-split", request)
        suggestion = described["suggestion"]
        got = (
            described["successor"],
            suggestion["successor"],
            suggestion["successorWithheld"],
            bool(suggestion["kept"]),
        )
        assert got == ([], None, None, True), (got, described)

    def term_cut(self):
        """A term right cut at 16 January.

        The successor's term limits state its share, so it has no first period to fill and no successor share is
        suggested. Extending past the term's last day refuses.
        """
        t = self.t
        held = self.term()
        request = t.amendment(held, "2021-01-16")
        request["draft"]["swingRights"][0].update(
            swing_total_min="15000", swing_total_max="16000", swing_change_count="7"
        )
        extended = deepcopy(request)
        self.past_january(extended["draft"])
        self.refused(
            self.split(extended, self.kept_share), "gas_amendment_swing_extension"
        )
        described = t.c.call("tickets/amend-split", request)
        suggestion = described["suggestion"]
        got = (
            described["successor"],
            suggestion["successor"],
            suggestion["successorWithheld"],
            bool(suggestion["kept"]),
        )
        assert got == ([], None, None, True), (got, described)
        self.refused(
            self.split(request, self.kept_share, self.first_share),
            "gas_amendment_swing_split",
            "firstPeriod",
        )
        amended = t.amend(self.split(request, self.kept_share))
        periods = [
            period
            for binding in (held, amended)
            for period in self.periods(held, binding["instrumentId"], 2)
        ]
        assert periods == [
            ("2021-01-01", "2021-01-15", "14000", "16500", 3),
            ("2021-01-16", "2021-01-31", "15000", "16000", 7),
        ], periods

    def extension_after_earlier_cut(self):
        """A term an earlier amendment already cut at 16 January keeps its share.

        A second amendment from that day, whose swing source runs past 31 January, refuses in the read and the
        amendment, naming the term's last day.
        """
        t = self.t
        saved = self.term()
        request = t.amendment(saved, "2021-01-16")
        request["draft"]["swingRights"][0].update(
            swing_total_min="15000", swing_total_max="16000", swing_change_count="7"
        )
        first = t.amend(self.split(request, self.kept_share))
        again = self.again(saved, first["instrumentId"], 2, "2021-01-16")
        self.past_january(again["draft"])
        read = t.c.call("tickets/amend-split", again)
        assert (
            read["cut"]["keptCut"] is False
            and read["refusal"]["code"] == "gas_amendment_swing_extension"
            and "2021-01-31" in read["refusal"]["message"]
        ), (read["refusal"], read["cut"])
        got = t.amend(again, expected=422)
        assert (
            got["code"] == "gas_amendment_swing_extension"
            and "2021-01-31" in got["message"]
        ), got

    def month_end_in_question(self):
        """A monthly right whose swing source ends on 24 January is cut at 20 January.

        Its January in question ends on the 24th, the binding's last swing day of that month. A successor's monthly
        right on a new side from 27 January governs days the original never did and holds its own January limits, with
        no statement.
        """
        t = self.t
        saved = t.book(
            coupled_january(
                self.base, last="2021-01-25", minimum="22000", maximum="25000"
            )
        )
        request = t.amendment(saved, "2021-01-20")
        self.side_from(request["draft"], "after", "2021-01-27", "2021-02-01")
        request["draft"]["swingRights"][0].update(
            swing_total_min="4600", swing_total_max="5400", swing_change_count="3"
        )
        described = t.c.call("tickets/amend-split", request)
        cut = described["cut"]
        got = (
            cut["periodEnd"],
            cut["successorUntil"],
            cut["keptDays"],
            cut["periodDays"],
            described["kept"],
            described["successor"],
        )
        assert got == (
            "2021-01-24",
            "2021-01-24",
            19,
            24,
            ["totalMinimum", "totalMaximum", "changeCount"],
            [],
        ), (got, described)
        amended = t.amend(
            self.split(
                request,
                {"totalMinimum": "17500", "totalMaximum": "20000", "changeCount": "3"},
            )
        )
        assert self.periods(saved, saved["instrumentId"], 2) == [
            ("2021-01-01", "2021-01-19", "17500", "20000", 3)
        ]
        assert self.periods(saved, amended["instrumentId"], 2) == [
            ("2021-01-27", "2021-01-31", "4600", "5400", 3)
        ]

    def per_day_term(self):
        """A term limited per day alone couples nothing: extending it past its end needs no statement and is not refused."""
        t = self.t
        daily = swing_body(self.base, "2021-01-01", "2021-02-01", daily=False)
        daily["swingRights"][0]["limitPeriod"] = "term"
        for key in ("changeCount", "countRule"):
            daily["swingRights"][0].pop(key)
        saved = t.book(daily)
        request = t.amendment(saved, "2021-01-16")
        self.past_january(request["draft"])
        assert t.c.call("tickets/amend-split", request)["cut"] is None
        assert t.amend(request)["revision"] == 2

    def extension_in_read(self):
        """The split read names a refused extension of a cut term, which no statement can mend, and the term's last day."""
        request = self.t.amendment(self.term(), "2021-01-16")
        self.past_january(request["draft"])
        refusal = self.t.c.call("tickets/amend-split", request)["refusal"]
        assert (
            refusal["code"] == "gas_amendment_swing_extension"
            and "2021-01-31" in refusal["message"]
        ), refusal

    def run(self):
        """Runs each chain check in turn."""
        for check in (
            self.dropped_right,
            self.late_source,
            self.before_first_cut,
            self.inside_first_successor,
            self.replacement_preview,
            self.after_named_period,
            self.other_days,
            self.other_shape,
            self.reshaped,
            self.term_cut,
            self.extension_after_earlier_cut,
            self.month_end_in_question,
            self.per_day_term,
            self.extension_in_read,
        ):
            check()


def split_text(expected: dict[str, tuple]):
    """The expected kept and successor shares of each limit, as prose.

    Args:
        expected: Kept and successor share of each limit, by limit.

    Returns:
        The shares as one comma-separated sentence fragment.
    """
    return ", ".join(
        f"{key} {kept} kept and {successor} successor"
        for key, (kept, successor) in expected.items()
    )


def unshared_source(
    c: PreviewClient,
    t: Trades,
    context,
    base,
    body: Callable[..., Any],
    run_worker: Callable[[], None],
):
    """The swing right is on a second source that starts on the effective day: the kept binding governs none of its days.

    Args:
        c: Signed-in trader client.
        t: Trade calls in the trading context.
        context: Trading context of the calls.
        base: Base gas composition request; not used here.
        body: Builds the swing request over given gas days.
        run_worker: Runs the risk worker once.
    """
    two = body("2021-01-01", "2021-02-01")
    gas, strike = two["physicalSides"][0], two["cashSides"][0]
    two["physicalSides"].append({**gas, "code": "late", "deliveryFrom": "2021-01-16"})
    two["cashSides"].append({**strike, "code": "late_strike", "source": "late"})
    two["swingRights"][0].update(side="late", entries=["late", "late_strike"])
    saved = t.book(two)
    amended = t.amend(t.amendment(saved, "2021-01-16"))
    kept = saved["instrumentId"]
    assert t.ticket(saved["tradeId"], kept, 2)["actions"].get("recordSwing") is None
    plain = {
        k: v for k, v in body("2021-01-01", "2021-01-16").items() if k != "swingRights"
    }
    twin = t.book(plain)
    value = t.value(saved["tradeId"], kept, 2)
    assert value == t.value(twin["tradeId"], twin["instrumentId"], 1) and value != 0, (
        value
    )
    worker_values(
        c,
        context,
        run_worker,
        (saved["tradeId"], kept, twin["tradeId"], twin["instrumentId"]),
    )
    print(
        f"PASS a kept binding that governs none of the swing right's days takes nothing of it: worth its plain twin {value}, "
        f"in base, up and down risk, with no swing action; the successor {amended['instrumentId']} keeps the right",
        flush=True,
    )


def worker_values(
    c: PreviewClient, context: dict[str, Any], run_worker: Callable[..., Any], *pairs
):
    """The risk worker values each binding of an amended trade, base, up and down, as it values the binding's twin.

    Args:
        c: Signed-in client whose URL the risk client uses.
        context: Trading context of the valuation.
        run_worker: Runs the risk worker once.
        *pairs: Trade id, binding id, twin trade id and twin binding id of each
            binding to compare.
    """
    rows = worker_rows(
        c, context, run_worker, *({p[0] for p in pairs} | {p[2] for p in pairs})
    )
    for trade, binding, twin_trade, twin_binding in pairs:
        assert rows[(trade, binding)] == rows[(twin_trade, twin_binding)], (
            rows[(trade, binding)],
            rows[(twin_trade, twin_binding)],
        )
        assert rows[(trade, binding)][1] != rows[(trade, binding)][2], rows[
            (trade, binding)
        ]


def exercise_checks(c: PreviewClient, context, fixed, cash, cross):
    """A daily physical right is cut at 14 January; a monthly group refuses inside it and carries at a month boundary.

    Args:
        c: Signed-in trader client.
        context: Trading context of the calls.
        fixed: Fixed-price gas composition request the daily right is built from.
        cash: Booking receipt of a trade whose monthly cash exercise group holds
            14 January.
        cross: Booking receipt of a trade whose monthly exercise groups straddle the
            January month end.
    """
    t = Trades(c, context)
    path = next(
        p
        for p in c.call("gas/catalog", context)["locations"]
        if p["deliveryPoint"] == "synthetic_exercise_point"
    )

    def body(first: str, last: str, price: str = "3"):
        booked = deepcopy(fixed)
        booked["physicalSides"][0].update(
            {k: path[k] for k in ("pipeline", "zone", "deliveryPoint", "product")},
            deliveryFrom=first,
            deliveryTo=last,
        )
        booked["cashSides"][0]["price"] = price
        booked["exerciseRights"] = [
            {
                "entries": ["gas", "fixed"],
                "period": "delivery_day",
                "holder": "us",
                "settlement": "physical",
                "leadHours": 8,
            }
        ]
        return booked

    def ids(saved: dict[str, Any], binding=None):
        return {
            "tradeId": saved["tradeId"],
            "instrumentId": binding or saved["instrumentId"],
        }

    def read(ids: dict[str, Any]):
        return c.call("gas/exercise/read", dict(context=context, **ids))

    def elect(
        ids: dict[str, Any],
        revision: int,
        *groups,
        expected: int = 200,
        effective: str = "2020-12-18T16:00:00Z",
    ):
        heads = {e["fromDate"]: e["revisionId"] for e in read(ids)["elections"]}
        return c.call(
            "gas/exercise/record",
            dict(
                context=context,
                **ids,
                expectedRevision=revision,
                operationId=str(uuid4()),
                elections=[
                    {
                        "right": 0,
                        "fromDate": day,
                        "outcome": outcome,
                        "expectedPreviousId": heads.get(day),
                        "effectiveAt": effective,
                        "evidence": "Synthetic exercise instruction",
                    }
                    for day, outcome in groups
                ],
            ),
            expected=expected,
        )

    # One delivery-month group holds 14 January: it cannot be cut. At 1 February each month's group stays whole.
    t.refused(t.amendment(cash, "2021-01-14"), "gas_amendment_rights")
    crossed = t.amend(t.amendment(cross, "2021-02-01"))
    assert crossed["revision"] == 2, crossed

    # An instruction that takes effect only after the amendment's instant, and a withdrawal not yet in force, both refuse.
    future = t.book(body("2021-01-13", "2021-01-16"))
    elect(ids(future), 1, ("2021-01-15", "exercised"), effective="2020-12-19T00:00:00Z")
    t.refused(t.amendment(future, "2021-01-14"), "gas_amendment_elected")
    pending = t.book(body("2021-01-13", "2021-01-16"))
    elect(ids(pending), 1, ("2021-01-15", "exercised"))
    elect(ids(pending), 1, ("2021-01-15", None), effective="2020-12-19T00:00:00Z")
    t.refused(t.amendment(pending, "2021-01-14"), "gas_amendment_elected")

    saved = t.book(body("2021-01-13", "2021-01-16"))
    elect(ids(saved), 1, ("2021-01-15", "exercised"))
    request = t.amendment(saved, "2021-01-14", "3.1")
    t.refused(request, "gas_amendment_elected")
    elect(ids(saved), 1, ("2021-01-15", None))
    amended = t.amend(request)
    kept, successor = saved["instrumentId"], amended["instrumentId"]
    # The kept binding instructs the group it keeps and refuses one it no longer governs.
    elect(ids(saved, kept), 2, ("2021-01-13", "exercised"))
    late = elect(ids(saved, kept), 2, ("2021-01-14", "abandoned"), expected=422)
    assert late["code"] == "exercise_election", late
    elect(
        ids(saved, successor),
        2,
        ("2021-01-14", "abandoned"),
        ("2021-01-15", "exercised"),
    )
    # The withdrawn instruction for 15 January stays on the kept binding, which no longer governs that day.
    assert [
        (e["fromDate"], e["outcome"]) for e in read(ids(saved, kept))["elections"]
    ] == [("2021-01-13", "exercised"), ("2021-01-15", None)]
    assert [
        (e["fromDate"], e["outcome"]) for e in read(ids(saved, successor))["elections"]
    ] == [("2021-01-14", "abandoned"), ("2021-01-15", "exercised")]
    periods = t.ticket(saved["tradeId"], kept, 2)["actions"]["recordExercise"][
        "periods"
    ]
    assert [p["from"] for p in periods] == ["2021-01-13"], periods

    early = t.book(body("2021-01-13", "2021-01-14"))
    elect(ids(early), 1, ("2021-01-13", "exercised"))
    later = t.book(body("2021-01-14", "2021-01-16", "3.1"))
    elect(ids(later), 1, ("2021-01-14", "abandoned"), ("2021-01-15", "exercised"))
    values = (
        t.value(saved["tradeId"], kept, 2),
        t.value(saved["tradeId"], successor, 2),
    )
    assert values == (
        t.value(early["tradeId"], early["instrumentId"], 1),
        t.value(later["tradeId"], later["instrumentId"], 1),
    ), values
    # A whole replacement leaves an instruction on the instrument it retires. That instrument governs no day of the trade, so
    # the instruction no longer refuses an amendment.
    retired = t.book(body("2021-01-13", "2021-01-16"))
    elect(ids(retired), 1, ("2021-01-15", "exercised"))

    def change(
        saved: dict[str, Any],
        binding,
        revision: int,
        day: str,
        price: str,
        policy: str,
        effective: str | None = None,
    ):
        ticket = t.ticket(saved["tradeId"], binding, revision)
        return dict(
            context=context,
            draft=restate(ticket["draft"], day, price),
            tradeId=saved["tradeId"],
            bindingId=binding,
            expectedRevision=revision,
            definitionRevisionId=ticket["definitionRevisionId"],
            reason="Synthetic exercise terms",
            policy=policy,
            **({"effectiveDay": effective} if effective else {}),
        )

    replaced = t.amend(
        change(
            retired,
            retired["instrumentId"],
            1,
            "2021-01-13",
            "3.2",
            "future_gas_composition_replace_v1",
        )
    )
    assert (
        replaced["revision"] == 2
        and replaced["instrumentId"] != retired["instrumentId"]
    ), replaced
    carried = t.amend(
        change(
            retired,
            replaced["instrumentId"],
            2,
            "2021-01-14",
            "3.2",
            RUNNING,
            "2021-01-14",
        )
    )
    assert carried["revision"] == 3, carried
    print(
        f"PASS exercise right across a running amendment: a monthly group refuses a cut and carries at a month boundary; an unwithdrawn "
        f"later instruction refuses until withdrawn; each binding instructs its own groups and is worth its twin ({values[0]}, {values[1]}); "
        f"an instruction on a retired instrument does not refuse",
        flush=True,
    )
