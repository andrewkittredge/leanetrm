"""A running physical gas trade takes new terms from an effective gas day forward (D470)."""

from __future__ import annotations

import json
from collections.abc import Callable
from copy import deepcopy
from datetime import UTC, datetime, timedelta
from fractions import Fraction
from typing import Any
from uuid import uuid4

from tools.check_physical_operations import january_delivery_frame
from tools.preview_client import PreviewClient, initial_frame
from tools.preview_fixture import trade_booking
from tools.synthetic_side_calendars import side_calendar_policy

RUNNING = "running_gas_composition_forward_v1"


def run_checks(
    url: str, query: Callable[[str], Any], manifest: dict[str, Any], dotnet=None
):
    """Checks running gas amendments and their billing, payment and operations.

    Args:
        url: Base URL of the preview API.
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview manifest with the catalog, tenant and workspace ids.
        dotnet: Path of the dotnet executable that runs the lifecycle job checks,
            or None for the `DOTNET` environment default.

    Returns:
        The amended trade's id and its kept, middle and latest bindings.
    """
    c = PreviewClient(url)
    c.bootstrap()
    c.call("profile", {"profile": "trader"})
    workspace = c.call("workspace")
    before = {
        "snapshotId": initial_frame(workspace, "2020-12-18")["id"],
        "convention": "physical_gas_fixed_quantity_v4",
        "knowledgeMode": "current",
    }
    # Mid-January: the first fourteen gas days have been delivered.
    running = {**before, "snapshotId": january_delivery_frame(workspace)}
    catalog = c.call("gas/catalog", before)
    path = next(
        p for p in catalog["locations"] if p["deliveryPoint"] == "synthetic_gas_point_a"
    )
    reference = next(
        item["reference"]
        for item in catalog["sideCalendars"]
        if item["code"] == "test_utc_every_day"
    )

    def policy(payment: bool):
        return side_calendar_policy(
            reference, delivery=True, observation=False, payment=payment
        )

    # 100 a day is received through January and February and paid for at 3 on 2 March.
    terms = {
        **before,
        **trade_booking(),
        "bookId": catalog["books"][0]["id"],
        "definitionRevisionId": path["definitionRevisionId"],
        "gasSetupId": catalog["gasSetupId"],
        "discounting": False,
        "profile": "fixed_gas_composition_v1",
        "physicalSides": [
            {
                "code": "gas",
                "pipeline": path["pipeline"],
                "zone": path["zone"],
                "deliveryPoint": path["deliveryPoint"],
                "product": path["product"],
                "direction": "receive",
                "deliveryFrom": "2021-01-01",
                "deliveryTo": "2021-03-01",
                "quantityBasis": "per_operating_day",
                "quantity": "100",
                "link": None,
                "calendarPolicy": policy(False),
            }
        ],
        "cashSides": [
            {
                "code": "payment",
                "role": "consideration",
                "share": "1",
                "direction": "pay",
                "source": "gas",
                "stage": "delivery",
                "price": "3",
                "tariffCode": None,
                "paymentAt": "2021-03-02T00:00:00Z",
                "calendarPolicy": policy(True),
            }
        ],
    }

    def book(
        first: str = "2021-01-01",
        last: str = "2021-03-01",
        context: dict[str, str] = before,
    ):
        sides = [
            {**terms["physicalSides"][0], "deliveryFrom": first, "deliveryTo": last}
        ]
        return c.call(
            "gas/composition/book",
            {**terms, **context, "physicalSides": sides, "operationId": str(uuid4())},
        )

    def rows(trade, context: dict[str, str] = running, binding=None):
        return c.call(
            "gas/quantities/read",
            dict(
                context=context,
                tradeId=trade,
                selectionPolicy="operational_projection_v1",
                **({"bindingId": binding} if binding else {}),
            ),
        )

    def record(
        trade,
        revision: int,
        obligation,
        day: str,
        quantity: str,
        expected: int | tuple[int, int] = 200,
        kind: str = "scheduled",
        status: str = "provisional",
        previous=None,
    ):
        return c.call(
            "gas/quantities/record",
            {
                "context": running,
                "tradeId": trade,
                "expectedRevision": revision,
                "operationId": str(uuid4()),
                "obligationId": obligation,
                "kind": kind,
                "status": status,
                "day": day,
                "quantity": quantity,
                "evidence": "Synthetic schedule",
                "expectedPreviousId": previous,
            },
            expected=expected,
        )

    def billing(trade, revision: int, day: str):
        return {
            "context": running,
            "tradeId": trade,
            "expectedRevision": revision,
            "cashSlot": 1,
            "day": day,
            "selectionPolicy": "final_allocated_billing_v1",
            "profile": "gas_final_daily_fixed_cash_v1",
            "decimalPlaces": 2,
            "roundingPolicy": "currency_minor_units_to_even_v1",
        }

    def positions(trade, context: dict[str, str] = running):
        listed = c.call(
            "physical/operations/directory",
            {
                "context": {**context, "convention": "trading_workspace_v1"},
                "bookIds": [],
                "portfolioIds": [],
                "offset": 0,
                "limit": 64,
            },
        )["positions"]
        return sorted(
            (
                (p["bindingId"], p["revision"], p["deliveryFrom"], p["deliveryTo"])
                for p in listed
                if p["tradeId"] == trade
            ),
            key=lambda p: p[2],
        )

    def amendment(
        saved: dict[str, Any],
        draft,
        effective: str | None,
        reason: str = "Synthetic change from a gas day forward",
        revision: int = 1,
        binding=None,
        rule: str = RUNNING,
    ):
        return dict(
            context=running,
            draft=draft,
            tradeId=saved["tradeId"],
            bindingId=binding or saved["instrumentId"],
            expectedRevision=revision,
            definitionRevisionId=terms["definitionRevisionId"],
            reason=reason,
            policy=rule,
            **({"effectiveDay": effective} if effective else {}),
        )

    # The stated terms: delivery and its payment over the same days, paid on the second day after they end.
    def stated(first: str, last: str, price: str = "3", paid: str | None = None):
        draft = deepcopy(booked_draft)
        next(s for s in draft["sides"] if s["code"] == "gas")["values"].update(
            delivery_from=first, delivery_to=last
        )
        next(s for s in draft["sides"] if s["code"] == "payment")["values"].update(
            cash_start=first,
            cash_end=last,
            cash_price=price,
            cash_payment_at=paid or "2021-03-02T00:00:00Z",
        )
        return draft

    def amend(request: dict[str, Any]):
        return c.call("tickets/amend", {**request, "operationId": str(uuid4())})

    def determine(trade, revision: int, day: str, reason: str | None = None):
        claim = billing(trade, revision, day)
        reviewed = c.call("gas/billing/preview", claim)
        c.call(
            "gas/billing/determine",
            {
                "preview": claim,
                "operationId": str(uuid4()),
                "previewHash": reviewed["previewHash"],
                "sourceId": reviewed["sourceId"],
                "expectedPreviousId": reviewed["previousId"],
                "correctionDueAt": "2021-03-02T00:00:00Z" if reason else None,
                "reason": reason,
                "evidence": "Synthetic billing review",
            },
        )
        return reviewed

    def refused(request: dict[str, Any], code: str, status: int = 422):
        got = c.call(
            "tickets/amend", {**request, "operationId": str(uuid4())}, expected=status
        )
        assert got["code"] == code, (code, got)

    def bindings(trade, revision: int):
        return json.loads(
            query(
                f"SELECT jsonb_agg(jsonb_build_array(ordinal,instrument_id,coverage_from,coverage_to) ORDER BY ordinal)::text FROM trading.gas_revision_bindings WHERE trade_id='{trade}' AND revision={revision};"
            )
        )

    saved = book()
    trade = saved["tradeId"]
    old = saved["instrumentId"]

    # The amend action the ticket and the blotter offer for one binding.
    def offered(binding, revision: int, context: dict[str, str] = running):
        return c.call(
            "trading/gas",
            {
                "context": {**context, "convention": "trading_workspace_v1"},
                "tradeId": trade,
                "bindingId": binding,
                "revision": revision,
                "instrumentType": "physical_gas",
            },
        )["amend"]

    booked = c.call(
        "tickets/trade",
        {"context": before, "tradeId": trade, "bindingId": old, "revision": 1},
    )
    booked_draft = booked["draft"]
    assert booked["bindings"] == [
        {"instrumentId": old, "coverageFrom": None, "coverageTo": None}
    ], booked["bindings"]
    # Before delivery the whole term is replaced; once it runs, the ticket amends it from a stated gas day.
    assert booked["actions"]["amend"] == {
        "allowed": True,
        "reason": None,
        "policy": "future_gas_composition_replace_v1",
    }, booked["actions"]["amend"]
    assert offered(old, 1) == {"allowed": True, "reason": None, "policy": RUNNING}, (
        offered(old, 1)
    )
    obligation = rows(trade)["rows"][0]["obligationId"]
    record(trade, 1, obligation, "2021-01-05", "98")
    assert bindings(trade, 1) == [[1, old, None, None]]
    assert positions(trade) == [(old, 1, "2021-01-01", "2021-03-01")], positions(trade)

    # The trade is running: the whole replacement refuses, as it did.
    refused(
        amendment(
            saved,
            stated("2021-02-01", "2021-03-01", "3.1"),
            None,
            rule="future_gas_composition_replace_v1",
        ),
        "gas_amendment_started",
    )
    # The running policy states its effective day, and the other policy states none.
    refused(
        amendment(saved, stated("2021-02-01", "2021-03-01", "3.1"), None),
        "gas_amendment_input",
    )
    refused(
        amendment(
            saved,
            stated("2021-02-01", "2021-03-01", "3.1"),
            "2021-02-01",
            rule="future_gas_composition_replace_v1",
        ),
        "gas_amendment_input",
    )
    # A started day cannot be the effective day; nor can a day that is not the first of the stated terms, or one past the retained end.
    refused(
        amendment(saved, stated("2021-01-10", "2021-03-01", "3.1"), "2021-01-10"),
        "gas_amendment_effective",
    )
    refused(
        amendment(saved, stated("2021-02-01", "2021-03-01", "3.1"), "2021-02-02"),
        "gas_amendment_effective",
    )
    refused(
        amendment(
            saved,
            stated("2021-03-05", "2021-04-01", "3.1", "2021-04-02T00:00:00Z"),
            "2021-03-05",
        ),
        "gas_amendment_effective",
    )
    # Ending before the retained end is a termination.
    refused(
        amendment(saved, stated("2021-02-01", "2021-02-15", "3.1"), "2021-02-01"),
        "gas_amendment_term",
    )
    # A quantity recorded for a day the new terms would take over is never orphaned.
    blocked = book()
    blocked_obligation = rows(blocked["tradeId"])["rows"][0]["obligationId"]
    record(blocked["tradeId"], 1, blocked_obligation, "2021-02-10", "97")
    # A quantity bars only the days from its own, so the ticket still offers to amend; the day decides.
    refused(
        amendment(blocked, stated("2021-02-01", "2021-03-01", "3.1"), "2021-02-01"),
        "gas_amendment_recorded",
    )
    assert (
        amend(
            amendment(blocked, stated("2021-02-11", "2021-03-01", "3.1"), "2021-02-11")
        )["revision"]
        == 2
    )
    # A billed day stays with the terms it was billed under, so a billed trade may be amended from a later day.
    billed = book()
    billed_obligation = rows(billed["tradeId"])["rows"][0]["obligationId"]
    billed_final = record(
        billed["tradeId"],
        1,
        billed_obligation,
        "2021-01-01",
        "100",
        kind="allocated",
        status="final",
    )
    determine(billed["tradeId"], 1, "2021-01-01")
    assert (
        amend(
            amendment(billed, stated("2021-02-01", "2021-03-01", "3.1"), "2021-02-01")
        )["revision"]
        == 2
    )
    assert [
        (d["cash_slot"], d["day"], d["trade_revision"])
        for d in c.call(
            "gas/billing/read", {"context": running, "tradeId": billed["tradeId"]}
        )["determinations"]
    ] == [(1, "2021-01-01", 1)]
    # A late correction of the billed day, under the amended revision, continues its chain under the instrument it was billed under.
    record(
        billed["tradeId"],
        2,
        billed_obligation,
        "2021-01-01",
        "98",
        kind="allocated",
        status="final",
        previous=billed_final["revisionId"],
    )
    determine(billed["tradeId"], 2, "2021-01-01", "quantity_correction")
    chain = json.loads(
        query(
            f"SELECT jsonb_agg(jsonb_build_array(ordinal,trade_revision,instrument_id,trim_scale(contribution)::text) ORDER BY ordinal)::text FROM trading.gas_cash_determinations WHERE trade_id='{billed['tradeId']}';"
        )
    )
    assert chain == [
        [1, 1, billed["instrumentId"], "-300"],
        [2, 2, billed["instrumentId"], "6"],
    ], chain
    # Delivered days stay in the book and with the parties they were delivered under.
    moved = stated("2021-02-01", "2021-03-01", "3.1")
    moved["trade"]["book"] = next(
        b["id"] for b in catalog["books"] if b["id"] != terms["bookId"]
    )
    refused(amendment(saved, moved, "2021-02-01"), "gas_amendment_party")
    # A trade whose every gas day, and the day after its last, has started offers no amendment.
    ended = book(last="2021-01-06")
    got = c.call(
        "trading/gas",
        {
            "context": {**running, "convention": "trading_workspace_v1"},
            "tradeId": ended["tradeId"],
            "bindingId": ended["instrumentId"],
            "revision": 1,
            "instrumentType": "physical_gas",
        },
    )["amend"]
    assert not got["allowed"] and got["reason"].startswith(
        "Every gas day this trade could take new terms from has started"
    ), got
    # An impossible day is refused by name.
    refused(
        amendment(saved, stated("2021-02-01", "2021-03-01", "3.1"), "2021-02-30"),
        "gas_amendment_effective",
    )
    print(
        "PASS running gas amendment refusals: whole replacement, missing, impossible or started effective day, gap, earlier end, a quantity recorded on or after the effective day, a changed book and an ended trade; a billed trade is amended from a later day and its billed day corrected under its own instrument",
        flush=True,
    )

    # From 1 February the price is 3.1.
    request = amendment(saved, stated("2021-02-01", "2021-03-01", "3.1"), "2021-02-01")
    command = {**request, "operationId": str(uuid4())}
    amended = c.call("tickets/amend", command)
    new = amended["instrumentId"]
    assert (
        amended["tradeId"] == trade
        and amended["revision"] == 2
        and new != old
        and not amended.get("unchanged")
    ), amended
    assert (
        c.call("tickets/amend", command) == amended
        and c.call("tickets/status", {"operationId": command["operationId"]}) == amended
    )
    assert (
        c.call("tickets/amend", {**command, "reason": "Altered retry"}, expected=409)[
            "code"
        ]
        == "gas_conflict"
    )
    assert bindings(trade, 2) == [
        [1, old, None, "2021-02-01"],
        [2, new, "2021-02-01", None],
    ]
    assert (
        query(
            f"SELECT effective_day::text FROM trading.gas_trade_revisions WHERE trade_id='{trade}' AND revision=2;"
        )
        == "2021-02-01"
    )
    assert positions(trade) == [
        (old, 2, "2021-01-01", "2021-02-01"),
        (new, 2, "2021-02-01", "2021-03-01"),
    ], positions(trade)
    # Before the amendment took effect the trade is as it was booked.
    assert positions(trade, before) == [(old, 1, "2021-01-01", "2021-03-01")]
    # The amended trade is amended from its latest terms, never from a binding that keeps earlier days.
    assert offered(new, 2) == {"allowed": True, "reason": None, "policy": RUNNING}, (
        offered(new, 2)
    )
    kept = offered(old, 2)
    assert not kept["allowed"] and kept["reason"].startswith(
        "This binding keeps earlier terms"
    ), kept
    # A whole replacement would drop the retained days: a trade with retained terms is amended forward only.
    refused(
        amendment(
            saved,
            stated("2021-03-01", "2021-04-01", "3.2", "2021-04-02T00:00:00Z"),
            None,
            revision=2,
            binding=new,
            rule="future_gas_composition_replace_v1",
        ),
        "gas_amendment_retained",
    )
    # Reads that name the trade alone refuse by name rather than show part of it.
    assert (
        c.call(
            "gas/composition/editor",
            {"context": running, "tradeId": trade},
            expected=422,
        )["code"]
        == "gas_binding_required"
    )
    assert (
        c.call(
            "gas/quantities/read",
            {
                "context": running,
                "tradeId": trade,
                "selectionPolicy": "operational_projection_v1",
            },
            expected=422,
        )["code"]
        == "gas_quantity_binding"
    )
    # Billing reads every binding: each payment names its instrument and the gas days it covers.
    assert [
        (p["cashSlot"], p["instrumentId"], p["coverageFrom"], p["coverageTo"])
        for p in c.call("gas/bills/read", {"context": running, "tradeId": trade})[
            "payments"
        ]
    ] == [(1, old, None, "2021-02-01"), (1, new, "2021-02-01", None)]
    claims = c.call("gas/billing/read", {"context": running, "tradeId": trade})[
        "claims"
    ]
    assert {
        (c_["instrumentId"], c_["day"][:7], Fraction(c_["price"])) for c_ in claims
    } == {(old, "2021-01", 3), (new, "2021-02", Fraction("3.1"))}, claims[:2]
    assert (
        len(claims) == 59 and len({(c_["cashSlot"], c_["day"]) for c_ in claims}) == 59
    )
    operating = {
        "convention": "gas_processing_instant_utc_v1",
        "businessDate": "2021-01-15",
        "evaluationAt": "2021-01-15T08:00:00Z",
        "knowledgeMode": "current",
        "retained": None,
    }
    work = c.call(
        "gas/billing/worklist",
        dict(
            context=operating,
            bookIds=[terms["bookId"]],
            **{"from": "2021-01-01", "to": "2021-01-03"},
            selectionPolicy="final_allocated_billing_v1",
            profile="gas_final_daily_fixed_cash_v1",
            after=None,
            limit=8,
        ),
    )
    # Discovery reads every binding (D477): an amended trade is no longer left out.
    assert work["refusedTrades"] == [], work["refusedTrades"]
    print(
        "PASS running gas amendment: one trade, its booked instrument kept to the effective day and a successor from it on; exact retry and status; the earlier view unchanged; "
        "a whole replacement and trade-level reads refuse by name; billing reads each binding over its days; discovery leaves no trade out",
        flush=True,
    )

    # Quantities: the January fact is still the retained binding's, and each day is recorded under the binding that governs it.
    kept = rows(trade, binding=old)
    fresh = rows(trade, binding=new)
    assert {r["obligationId"] for r in kept["rows"]} == {obligation} and {
        r["day"] for r in kept["rows"]
    } == {f"2021-01-{d:02d}" for d in range(1, 32)}, kept["rows"][:2]
    assert next(r for r in kept["rows"] if r["day"] == "2021-01-05")["selected"] == {
        "numerator": "98",
        "denominator": "1",
    }
    successor_obligation = fresh["rows"][0]["obligationId"]
    assert successor_obligation != obligation and {r["day"] for r in fresh["rows"]} == {
        f"2021-02-{d:02d}" for d in range(1, 29)
    }
    record(trade, 2, obligation, "2021-01-20", "96")
    # A final allocation of a delivered day is recorded against the terms it was delivered under.
    record(trade, 2, obligation, "2021-01-10", "99", kind="allocated", status="final")
    assert (
        next(r for r in rows(trade, binding=old)["rows"] if r["day"] == "2021-01-10")[
            "kind"
        ]
        == "allocated"
    )
    assert (
        record(trade, 2, obligation, "2021-02-03", "95", expected=(409, 422))["code"]
        == "gas_quantity_obligation"
    )
    record(trade, 2, successor_obligation, "2021-02-03", "95")
    assert record(
        trade, 2, successor_obligation, "2021-01-20", "94", expected=(409, 422)
    )["code"] in ("gas_quantity_obligation", "gas_quantity_interval")
    assert (
        c.call(
            "gas/quantities/read",
            {
                "context": running,
                "tradeId": trade,
                "selectionPolicy": "operational_projection_v1",
                "bindingId": str(uuid4()),
            },
            expected=(409, 422),
        )["code"]
        == "gas_quantity_binding"
    )
    print(
        "PASS running gas amendment quantities: retained facts stay, and a day is recorded only under the binding that governs it",
        flush=True,
    )

    # A second amendment extends the trade from the day its last terms end: March at 3.2.
    extended = amend(
        amendment(
            saved,
            stated("2021-03-01", "2021-04-01", "3.2", "2021-04-02T00:00:00Z"),
            "2021-03-01",
            "Synthetic extension",
            revision=2,
            binding=new,
        )
    )
    last = extended["instrumentId"]
    assert extended["revision"] == 3 and bindings(trade, 3) == [
        [1, old, None, "2021-02-01"],
        [2, new, "2021-02-01", "2021-03-01"],
        [3, last, "2021-03-01", None],
    ]
    assert positions(trade) == [
        (old, 3, "2021-01-01", "2021-02-01"),
        (new, 3, "2021-02-01", "2021-03-01"),
        (last, 3, "2021-03-01", "2021-04-01"),
    ], positions(trade)
    print(
        "PASS running gas amendment extension: a second effective day at the retained end adds a third binding and leaves the first two as they were",
        flush=True,
    )
    # A side of a cut binding that still runs at a later effective day is stated again. A second side, gas2, delivers from
    # 1 to 20 February under the terms from 1 February; terms from 1 March need not state it, but terms from 15 February do.
    sided = book()
    two = stated("2021-02-01", "2021-03-01")
    second = deepcopy(next(s for s in two["sides"] if s["code"] == "gas"))
    second["code"] = "gas2"
    second["values"].update(delivery_from="2021-02-01", delivery_to="2021-02-20")
    two["sides"].append(second)
    first_cut = amend(amendment(sided, two, "2021-02-01", "Synthetic second side"))
    then = amend(
        amendment(
            sided,
            stated("2021-03-01", "2021-04-01", "3", "2021-04-02T00:00:00Z"),
            "2021-03-01",
            "Synthetic extension",
            revision=2,
            binding=first_cut["instrumentId"],
        )
    )
    refused(
        amendment(
            sided,
            stated("2021-02-15", "2021-04-01", "3", "2021-04-02T00:00:00Z"),
            "2021-02-15",
            revision=3,
            binding=then["instrumentId"],
        ),
        "gas_amendment_term",
    )
    # A later effective day inside earlier terms drops the bindings that start on or after it, and cuts the one that holds it.
    shortened = amend(
        amendment(
            saved,
            stated("2021-02-15", "2021-04-01", "3.3", "2021-04-02T00:00:00Z"),
            "2021-02-15",
            "Synthetic change from mid-February",
            revision=3,
            binding=last,
        )
    )
    newest = shortened["instrumentId"]
    assert shortened["revision"] == 4 and bindings(trade, 4) == [
        [1, old, None, "2021-02-01"],
        [2, new, "2021-02-01", "2021-02-15"],
        [3, newest, "2021-02-15", None],
    ], bindings(trade, 4)
    assert positions(trade) == [
        (old, 4, "2021-01-01", "2021-02-01"),
        (new, 4, "2021-02-01", "2021-02-15"),
        (newest, 4, "2021-02-15", "2021-04-01"),
    ], positions(trade)
    # The 3 February schedule is still the second binding's.
    assert next(
        r for r in rows(trade, binding=new)["rows"] if r["day"] == "2021-02-03"
    )["selected"] == {"numerator": "95", "denominator": "1"}
    print(
        "PASS running gas amendment from an earlier day: a later binding is dropped, the one holding the day is cut, and its recorded facts stay",
        flush=True,
    )
    billing_checks(
        c,
        query,
        manifest,
        book,
        rows,
        record,
        amendment,
        amend,
        stated,
        determine,
        before,
        running,
    )
    lifecycle_checks(
        c,
        query,
        manifest,
        dotnet,
        terms,
        rows,
        record,
        amendment,
        amend,
        stated,
        before,
        running,
    )
    payment_api_checks(c, url, trade, old, new, newest, running)
    crossing_payment_checks(c, book, amendment, amend, before, running)
    operation_checks(
        c, query, manifest, trade, old, newest, running, rows, path["deliveryPoint"]
    )
    carry_checks(
        c, query, manifest, book, rows, amendment, amend, stated, refused, running
    )
    gap_checks(
        c,
        query,
        manifest,
        terms,
        book,
        rows,
        amendment,
        amend,
        stated,
        refused,
        running,
        before,
    )
    charge_checks(c, terms, policy, amendment, amend, refused, before)
    return {"tradeId": trade, "bindings": [old, new, newest]}


def charge_checks(
    c: PreviewClient,
    terms: dict[str, Any],
    policy: Callable[[bool], dict[str, dict[str, None] | str]],
    amendment: Callable[..., dict[str, Any]],
    amend: Callable[[dict[str, Any]], Any],
    refused: Callable[..., None],
    before: dict[str, str],
):
    """A charge's rows before the effective day stay with the kept binding; a charge it cuts at a row boundary is stated again.

    Args:
        c: Client signed in as the trader.
        terms: Booking terms of the running trade; charge sides are added.
        policy: Builds the side calendar policy, with payment dates when asked.
        amendment: Builds a running amendment request from an effective day.
        amend: Submits an amendment request and returns its outcome.
        refused: Submits an amendment and asserts its refusal code.
        before: Gas context before delivery starts.
    """
    # Capacity of 10 a day at 0.5 from 1 January to 1 March, one row a month paid on the 5th of the next; a lump sum of 40 for
    # 31 January, paid at the start of 1 February.
    capacity = dict(
        code="capacity",
        basis="capacity",
        direction="pay",
        price="0.5",
        clockSide="gas",
        dailyQuantity="10",
        paymentAt=None,
        paymentDay=5,
        **{"from": "2021-01-01", "to": "2021-03-01"},
        calendarPolicy=policy(True),
    )
    lump = dict(
        code="premium",
        basis="lump_sum",
        direction="pay",
        price="40",
        clockSide="gas",
        dailyQuantity=None,
        paymentAt="2021-02-01T00:00:00Z",
        paymentDay=None,
        **{"from": None, "to": None},
        calendarPolicy=policy(True),
    )

    def book(
        charges: list[dict[str, Any]] | None = None,
        physical: list[dict[str, str]] | None = None,
    ):
        return c.call(
            "gas/composition/book",
            {
                **terms,
                "chargeSides": charges or [capacity, lump],
                "operationId": str(uuid4()),
                **({"physicalSides": physical} if physical else {}),
            },
        )

    # Valued at booking, before delivery starts: the stated terms take effect from a day that has not started.
    def ticket(trade, binding, revision: int):
        return c.call(
            "tickets/trade",
            {
                "context": before,
                "tradeId": trade,
                "bindingId": binding,
                "revision": revision,
            },
        )

    def change(saved, draft, day: str, revision: int = 1):
        return {**amendment(saved, draft, day, revision=revision), "context": before}

    # The stated terms from a day: delivery, its payment and the capacity charge start on it; the lump sum's day is before it.
    def stated(draft, day: str, **changes):
        draft = deepcopy(draft)
        draft["sides"] = [s for s in draft["sides"] if s["code"] != "premium"]
        for side in draft["sides"]:
            for name in ("delivery_from", "cash_start", "charge_start"):
                if name in side["values"]:
                    side["values"][name] = day
        next(s for s in draft["sides"] if s["code"] == "capacity")["values"].update(
            changes
        )
        return draft

    def cash(trade, binding, revision: int):
        expected = {}
        for x in ticket(trade, binding, revision)["measures"]["expectedCash"]:
            expected[x["dueAt"][:10]] = expected.get(x["dueAt"][:10], 0) + Fraction(
                x["amount"]
            )
        return expected

    def occurrences(trade, binding):
        read = c.call(
            "gas/payments/read",
            {"context": before, "tradeId": trade, "bindingId": binding},
        )
        return [
            (o["code"], o["deliveryFrom"], o["deliveryTo"])
            for o in read["occurrences"]
            if o["code"] != "payment"
        ]

    saved = book()
    trade, old = saved["tradeId"], saved["instrumentId"]
    # A payment split across January's and February's capacity rows follows the 31 and 28 gas days the binding holds, in
    # whole cents, the remainder on the last (D489).
    months = [
        o
        for o in c.call(
            "gas/payments/read", {"context": before, "tradeId": trade, "bindingId": old}
        )["occurrences"]
        if o["code"] == "capacity"
    ]
    assert [(o["deliveryFrom"], o["heldDays"]) for o in months] == [
        ("2021-01-01", 31),
        ("2021-02-01", 28),
    ], months
    suggested = c.call(
        "gas/payments/split",
        {
            "context": before,
            "tradeId": trade,
            "bindingId": old,
            "expectedRevision": 1,
            "slot": months[0]["slot"],
            "amount": "-90",
            "occurrences": [o["occurrence"] for o in months],
        },
    )["allocations"]
    assert suggested == [
        {"occurrence": months[0]["occurrence"], "amount": "-47.28"},
        {"occurrence": months[1]["occurrence"], "amount": "-42.72"},
    ], suggested
    draft = ticket(trade, old, 1)["draft"]
    whole = cash(trade, old, 1)
    assert (
        whole["2021-02-05"] == -155
        and whole["2021-03-05"] == -140
        and whole["2021-02-01"] == -40
    ), whole
    # A day inside a monthly row would divide it: refused by name.
    refused(
        change(saved, stated(draft, "2021-02-10"), "2021-02-10"), "gas_amendment_charge"
    )
    # From 1 February, a row boundary, the cut charge is stated again from that day with the same terms to its end; dropping
    # it, changing its rate or ending it earlier refuses by name.
    omitted = stated(draft, "2021-02-01")
    omitted["sides"] = [s for s in omitted["sides"] if s["code"] != "capacity"]
    refused(change(saved, omitted, "2021-02-01"), "gas_amendment_charge_terms")
    refused(
        change(saved, stated(draft, "2021-02-01", charge_price="0.6"), "2021-02-01"),
        "gas_amendment_charge_terms",
    )
    refused(
        change(
            saved, stated(draft, "2021-02-01", charge_end="2021-02-15"), "2021-02-01"
        ),
        "gas_amendment_charge_terms",
    )
    # So does a changed direction, daily quantity or payment day, or a later end.
    for field, value in (
        ("charge_direction", "receive"),
        ("charge_daily_quantity", "11"),
        ("charge_payment_day", "6"),
        ("charge_end", "2021-03-15"),
    ):
        refused(
            change(saved, stated(draft, "2021-02-01", **{field: value}), "2021-02-01"),
            "gas_amendment_charge_terms",
        )
    new = amend(change(saved, stated(draft, "2021-02-01"), "2021-02-01"))[
        "instrumentId"
    ]
    # January's row and the lump sum stay with the kept binding, February's row is the successor's, and together they owe
    # what the uncut trade owed.
    kept, later = cash(trade, old, 2), cash(trade, new, 2)
    assert (
        kept["2021-02-05"] == -155
        and kept["2021-02-01"] == -40
        and "2021-03-05" not in kept
    ), kept
    assert (
        later["2021-03-05"] == -140
        and "2021-02-05" not in later
        and "2021-02-01" not in later
    ), later
    assert {d: kept.get(d, 0) + later.get(d, 0) for d in whole} == whole and set(
        kept
    ) | set(later) == set(whole), (kept, later, whole)
    assert occurrences(trade, old) == [
        ("capacity", "2021-01-01", "2021-02-01"),
        ("premium", "2021-01-31", "2021-02-01"),
    ], occurrences(trade, old)
    assert occurrences(trade, new) == [("capacity", "2021-02-01", "2021-03-01")], (
        occurrences(trade, new)
    )
    # A charge starting mid-January has a short first row, 15 to 31 January: a day inside it refuses, and the charge is cut at
    # 1 February or replaced from its own first day.
    late = {**capacity, "from": "2021-01-15"}

    def opened():
        booked = book([late])
        return booked, ticket(booked["tradeId"], booked["instrumentId"], 1)["draft"]

    short, short_draft = opened()
    refused(
        change(short, stated(short_draft, "2021-01-20"), "2021-01-20"),
        "gas_amendment_charge",
    )
    assert (
        amend(change(short, stated(short_draft, "2021-02-01"), "2021-02-01"))[
            "revision"
        ]
        == 2
    )
    first, first_draft = opened()
    assert (
        amend(change(first, stated(first_draft, "2021-01-15"), "2021-01-15"))[
            "revision"
        ]
        == 2
    )
    # A charge clocked on a side that ends with January cannot be stated again from 1 February, and is refused by its cause.
    ending = dict(terms["physicalSides"][0], code="gas2", deliveryTo="2021-02-01")
    clocked = book(
        [{**capacity, "clockSide": "gas2"}], [terms["physicalSides"][0], ending]
    )
    clocked_draft = ticket(clocked["tradeId"], clocked["instrumentId"], 1)["draft"]
    clocked_draft["sides"] = [s for s in clocked_draft["sides"] if s["code"] != "gas2"]
    refused(
        change(
            clocked,
            stated(clocked_draft, "2021-02-01", charge_clock_side="gas"),
            "2021-02-01",
        ),
        "gas_amendment_charge_clock",
    )
    print(
        "PASS charges across a running amendment: a day inside a monthly row refuses; from a row boundary the charge is stated again unchanged, "
        "its earlier row and an earlier lump sum stay with the kept binding, and the bindings owe together what the trade owed; a short first row, "
        "a changed direction, quantity, payment day or end, and a charge clocked on an ended side are refused by name",
        flush=True,
    )


def operation_checks(
    c: PreviewClient,
    query: Callable[..., Any],
    manifest: dict[str, Any],
    trade,
    kept,
    latest,
    running: dict[str, str],
    rows: Callable[..., Any],
    point,
):
    """Delivery operations of an amended trade act on one binding at a time, through their obligation (D480).

    Args:
        c: Client signed in as the trader.
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview manifest with the catalog, tenant and workspace ids.
        trade: Amended trade at revision 4.
        kept: Binding kept before the first effective day.
        latest: Binding that governs from 15 February.
        running: Gas context in mid-January, once delivery has started.
        rows: Reads a trade's operational quantity rows, optionally for one binding.
        point: Delivery point of the trade, used as the facility.

    Raises:
        AssertionError: When malformed operations input is not refused as input.
    """
    principal = query(
        "SELECT principal_id FROM security.identity_bindings WHERE issuer='https://preview.invalid' AND subject='trader';"
    )
    for role in ["gas_operator", "gas_service_admin"]:
        query(
            f"INSERT INTO security.role_grants SELECT '{uuid4()}','{principal}',id,'{manifest['tenantId']}','{manifest['workspaceId']}',clock_timestamp()-interval '1 day',clock_timestamp()+interval '1 hour',false FROM security.roles WHERE code='{role}';"
        )

    def obligation(binding):
        return rows(trade, binding=binding)["rows"][0]["obligationId"]

    def request(kind: str, details: dict[str, Any], day: str, binding=None):
        return dict(
            context=running,
            tradeId=trade,
            expectedRevision=4,
            day=day,
            kind=kind,
            details=details,
            **({"bindingId": binding} if binding else {}),
        )

    def command(p: dict[str, int]):
        return {
            "preview": p,
            "operationId": str(uuid4()),
            "previewHash": c.call("gas/operations/preview", p)["previewHash"],
        }

    def write(p: dict[str, int]):
        return c.call(
            "gas/operations/configure"
            if p["kind"] == "service"
            else "gas/operations/record",
            command(p),
        )

    def service(anchor, ref: str, valid_from: str, valid_to: str, day: str, binding):
        return request(
            "service",
            {
                "obligationId": anchor,
                "holderRole": "legal_entity",
                "externalReference": ref,
                "expectedPreviousId": None,
                "validFrom": valid_from,
                "validTo": valid_to,
                "active": True,
                "statementPolicy": "final_statement_balance_v1",
                "termsReference": "Synthetic manual service agreement",
                "evidence": "Synthetic reviewed service scope",
            },
            day,
            binding,
        )

    def read(day: str, binding):
        return c.call(
            "gas/operations/read",
            {"context": running, "tradeId": trade, "day": day, "bindingId": binding},
        )

    def account(day: str, binding, ref: str):
        return next(
            a
            for a in read(day, binding)["state"]["accounts"]
            if a["external_reference"] == ref
        )

    early, late = obligation(kept), obligation(latest)
    # Each binding's obligation opens its own service account over the days the binding governs.
    write(
        service(
            early,
            "synthetic-kept-service",
            "2021-01-01",
            "2021-02-01",
            "2021-01-10",
            kept,
        )
    )
    write(
        service(
            late,
            "synthetic-latest-service",
            "2021-02-15",
            "2021-04-01",
            "2021-02-20",
            latest,
        )
    )
    kept_account, late_account = (
        account("2021-01-10", kept, "synthetic-kept-service"),
        account("2021-02-20", latest, "synthetic-latest-service"),
    )
    # Service terms beyond the binding, or a day the binding does not govern, are another binding's.
    too_long = service(
        early, "synthetic-too-long", "2021-01-01", "2021-03-01", "2021-01-10", kept
    )
    assert (
        c.call(
            "gas/operations/configure",
            {"preview": too_long, "operationId": str(uuid4()), "previewHash": "0" * 64},
            expected=422,
        )["code"]
        == "gas_operations_binding"
    )
    assert (
        c.call(
            "gas/operations/preview",
            service(
                early,
                "synthetic-other-day",
                "2021-01-01",
                "2021-02-01",
                "2021-02-20",
                None,
            ),
            expected=422,
        )["code"]
        == "gas_operations_binding"
    )

    def nomination(held: dict[str, Any], day: str, ref: str, binding):
        return request(
            "nomination",
            {
                "accountId": held["id"],
                "serviceVersionId": held["version_id"],
                "externalReference": ref,
                "expectedPreviousId": None,
                "quantity": "100",
                "submittedAt": "2021-01-09T12:00:00Z",
                "channel": "portal",
                "reason": "Synthetic scheduling request",
                "evidence": "Synthetic manual submission evidence",
            },
            day,
            binding,
        )

    # A nomination per binding, each for a day its binding governs; the nominated quantity lands on that binding's obligation.
    write(nomination(kept_account, "2021-01-12", "synthetic-kept-nomination", kept))
    write(nomination(late_account, "2021-02-20", "synthetic-latest-nomination", latest))
    assert (
        next(r for r in rows(trade, binding=kept)["rows"] if r["day"] == "2021-01-12")[
            "kind"
        ]
        == "nominated"
    )
    # A request that names another binding than its account's obligation is refused by name.
    assert (
        c.call(
            "gas/operations/preview",
            nomination(kept_account, "2021-01-10", "synthetic-misnamed", latest),
            expected=422,
        )["code"]
        == "gas_operations_binding"
    )
    # A read for one binding states the balances of its own accounts only.
    assert {b["accountId"] for b in read("2021-01-10", kept)["balances"]} == {
        kept_account["id"]
    }
    assert {b["accountId"] for b in read("2021-02-20", latest)["balances"]} == {
        late_account["id"]
    }
    # A read names one of this trade's bindings; an amended trade read without one is refused, never every binding at once.
    assert (
        c.call(
            "gas/operations/read",
            {
                "context": running,
                "tradeId": trade,
                "day": "2021-01-10",
                "bindingId": str(uuid4()),
            },
            expected=422,
        )["code"]
        == "gas_operations_binding"
    )
    assert (
        c.call(
            "gas/operations/read",
            {"context": running, "tradeId": trade, "day": "2021-01-10"},
            expected=422,
        )["code"]
        == "gas_operations_binding"
    )
    # The review refuses service terms beyond the binding before a hash is offered, as recording does.
    assert (
        c.call("gas/operations/preview", too_long, expected=422)["code"]
        == "gas_operations_binding"
    )
    # A retried fact that names another binding than its own is refused, not answered with the first outcome.
    misnamed = nomination(
        kept_account, "2021-01-12", "synthetic-kept-nomination", latest
    )
    assert (
        c.call(
            "gas/operations/record",
            {"preview": misnamed, "operationId": str(uuid4()), "previewHash": "0" * 64},
            expected=422,
        )["code"]
        == "gas_operations_binding"
    )
    # Malformed input to the shared ingress check is an input refusal, not an internal error.
    try:
        query(
            'SELECT security.validate_gas_operations(\'{"preview":5,"operationId":null,"previewHash":null}\'::jsonb);'
        )
    except Exception as error:  # noqa: BLE001 - the harness records any failure and reports it
        assert "gas_operations_input" in str(error), str(error)
    else:
        raise AssertionError("Expected gas_operations_input")
    facility_checks(c, query, manifest, trade, kept, early, late, point)
    print(
        "PASS gas delivery operations across bindings: a service account and a nomination per binding, terms and days outside a binding refused by name, "
        "a misnamed binding or its retry refused, and balances read per named binding",
        flush=True,
    )


def facility_checks(
    c: PreviewClient,
    query: Callable[[Any], Any],
    manifest: dict[str, Any],
    trade,
    kept,
    early,
    late,
    point,
):
    """Facility quantities of an amended trade: each binding's obligation is a target on the days it governs (D480).

    Args:
        c: Client switched to the trader profile for facility operations.
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview manifest with the catalog id.
        trade: Amended trade at revision 4.
        kept: Binding kept before the first effective day.
        early: Obligation of the kept binding.
        late: Obligation of the binding that governs from 15 February.
        point: Delivery point of the trade, used as the facility.
    """
    query(
        "INSERT INTO security.role_permissions SELECT id,p FROM security.roles CROSS JOIN "
        "unnest(ARRAY['ReadFacilityQuantities','RecordFacilityQuantities','ConfigureFacilityLimits'])p WHERE code='trader' ON CONFLICT DO NOTHING;"
    )
    c.bootstrap()
    c.call("profile", {"profile": "trader"})
    context = {
        "effectiveOn": "2021-01-31",
        "knowledgeMode": "current",
        "retained": None,
        "convention": "facility_business_date_end_utc_v1",
    }
    # The catalog's choices, with a kept binding among them, are offered rather than failing as a whole.
    directory = c.call("facilities/quantities/directory", {"context": context})
    offered = {
        (r["obligationId"], r["day"]): r
        for r in directory["choices"]
        if r["tradeId"] == trade
    }
    assert offered[(early, "2021-01-12")]["tradeRevision"] == 4, offered.get(
        (early, "2021-01-12")
    )
    assert not any(
        o == early and d >= "2021-02-01" or o == late and d < "2021-02-15"
        for o, d in offered
    ), sorted(offered)

    def save(body: dict[str, Any], at: str):
        return c.call(
            "facilities/quantities/record",
            {
                "context": context,
                "command": body,
                "effectiveAt": at,
                "ownerId": directory["ownerId"],
                "operationId": str(uuid4()),
            },
        )["outcome"]

    ledger = save(
        {
            "kind": "create",
            "obligationId": early,
            "day": "2021-01-12",
            "facility": point,
        },
        "2021-01-31T16:00:00Z",
    )["ledgerId"]
    source = save(
        {
            "kind": "source",
            "ledgerId": ledger,
            "expectedPreviousId": None,
            "quantity": "100",
            "evidence": "Synthetic facility statement",
        },
        "2021-01-31T16:01:00Z",
    )["revisionId"]
    save(
        {
            "kind": "limit",
            "ledgerId": ledger,
            "expectedPreviousId": None,
            "quantity": "90",
            "evidence": "Synthetic native-period maximum",
        },
        "2021-01-31T16:02:00Z",
    )
    choices = c.call(
        "facilities/quantities/read", {"context": context, "ledgerId": ledger}
    )["choices"]
    assert [
        (r["obligationId"], r["tradeRevision"])
        for r in choices
        if r["tradeId"] == trade
    ] == [(early, 4)], choices
    plan = {
        "kind": "allocate",
        "ledgerId": ledger,
        "expectedPreviousId": None,
        "sourceRevisionId": source,
        "evidence": "Synthetic allocation statement",
        "allocations": [{"obligationId": early, "tradeRevision": 4, "quantity": "95"}],
    }
    previewed = c.call(
        "facilities/quantities/preview",
        {
            "ownerId": directory["ownerId"],
            "context": context,
            "ledgerId": ledger,
            "sourceRevisionId": source,
            "expectedPreviousId": None,
            "allocations": plan["allocations"],
        },
    )
    assert (previewed["balance"]["allocated"], previewed["balance"]["constraint"]) == (
        "95",
        "breached",
    ), previewed["balance"]
    save(plan, "2021-01-31T16:03:00Z")
    # The saved line on the kept binding counts in the facility balance; it is not dropped from the ledger.
    view = c.call(
        "facilities/quantities/read", {"context": context, "ledgerId": ledger}
    )
    assert [
        (a["obligationId"], a["instrumentId"], a["tradeRevision"])
        for a in view["facts"]["allocations"]
    ] == [(early, kept, 4)], view["facts"]["allocations"]
    assert (
        view["balance"]["allocated"],
        view["balance"]["available"],
        view["balance"]["constraint"],
    ) == ("95", "5", "breached"), view["balance"]
    # The trade's facility allocations include the kept binding's line.
    from tools.check_booked_side_programs import runtime_query

    catalog = manifest["catalogId"]
    selected = runtime_query(
        query,
        manifest,
        f"SELECT security.resolve_operation_context('{catalog}','2021-01-31',NULL);",
        profile="trader",
    )
    allocations = json.loads(
        runtime_query(
            query,
            manifest,
            f"SELECT security.use_market_context('{catalog}','{selected}');"
            f"SELECT security.use_trading_context('{catalog}','2021-01-31T23:00:00Z');SELECT security.read_trade_facility_allocations('{catalog}','{trade}')::text;",
            profile="trader",
        )
    )
    assert [(a["obligationId"], a["day"], a["quantity"]) for a in allocations] == [
        (early, "2021-01-12", "95")
    ], allocations
    print(
        "PASS facility quantities across bindings: choices offer each binding on its own days, and a kept binding's allocation counts in the "
        "facility balance and the trade's allocations",
        flush=True,
    )


def lifecycle_checks(
    c: PreviewClient,
    query: Callable[..., Any],
    manifest: dict[str, Any],
    dotnet,
    terms: dict[str, Any],
    rows: Callable[..., Any],
    record: Callable[..., Any],
    amendment: Callable[..., dict[str, Any]],
    amend: Callable[[dict[str, Any]], Any],
    stated: Callable[..., Any],
    before: dict[str, str],
    running: dict[str, str],
):
    """Lifecycle billing reads the binding that governs each gas day (D477).

    Args:
        c: Client signed in as the trader.
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview manifest with the catalog id.
        dotnet: Path of the dotnet executable that runs the lifecycle job checks,
            or None for the `DOTNET` environment default.
        terms: Booking terms of the running trade.
        rows: Reads a trade's operational quantity rows, optionally for one binding.
        record: Records a gas quantity for an obligation on a day.
        amendment: Builds a running amendment request from an effective day.
        amend: Submits an amendment request and returns its outcome.
        stated: Builds the ticket draft whose delivery and payment run over the
            given days.
        before: Gas context before delivery starts.
        running: Gas context in mid-January, once delivery has started.
    """
    import hashlib
    from uuid import UUID

    from tools.check_booked_side_programs import runtime_query
    from tools.lifecycle_schedule_fixture import admit, process

    catalog_id = manifest["catalogId"]

    def call(sql: str):
        return runtime_query(query, manifest, sql)

    # Each trade is the only one in a book of its own, so its billing pages depend on nothing else.
    def fresh_book(name: str):
        book = str(uuid4())
        query(
            f"INSERT INTO trading.books SELECT catalog_id,'{book}',portfolio_id,'{name}',publication_order,effective_at FROM trading.books WHERE(catalog_id,id)=('{catalog_id}','{terms['bookId']}');"
        )
        return book

    def booked(book: str, last: str):
        sides = [
            {
                **terms["physicalSides"][0],
                "deliveryFrom": "2021-01-01",
                "deliveryTo": last,
            }
        ]
        return c.call(
            "gas/composition/book",
            {
                **terms,
                "bookId": book,
                "physicalSides": sides,
                "operationId": str(uuid4()),
            },
        )

    def amended(
        saved, book: str, first: str, last: str, price: str, context: dict[str, str]
    ):
        draft = stated(first, last, price)
        draft["trade"]["book"] = book
        return amend({**amendment(saved, draft, first), "context": context})[
            "instrumentId"
        ]

    def final(trade, revision: int, obligation, day: str):
        for kind, status in [("scheduled", "provisional"), ("allocated", "final")]:
            record(trade, revision, obligation, day, "100", kind=kind, status=status)

    def billed(trade):
        return json.loads(
            query(
                f"SELECT coalesce(jsonb_agg(jsonb_build_array(day::text,instrument_id,trade_revision,trim_scale(rounded_total)::text) ORDER BY day),'[]')::text FROM trading.gas_cash_determinations WHERE trade_id='{trade}';"
            )
        )

    def occurrence(key: str):
        return str(UUID(hashlib.sha256(key.encode()).hexdigest()[:32]))

    def unbound(trade, day: str):
        return occurrence(f"gas_daily_billing_v1/{catalog_id}/{trade}/1/{day}")

    def bound(trade, binding, day: str):
        return occurrence(
            f"gas_daily_billing_v2/{catalog_id}/{trade}/{binding}/1/{day}"
        )

    def policy(mode: str):
        selected = str(uuid4())
        c.call(
            "lifecycle/policies/save",
            {
                "operationId": str(uuid4()),
                "policyId": selected,
                "expectedRevision": 0,
                "action": "gas.bill_daily",
                "mode": mode,
                "fromAt": "2020-01-01T00:00:00Z",
                "untilAt": "2030-01-01T00:00:00Z",
                "implementation": "explicit_lifecycle_action_policy_v1",
            },
        )
        return selected

    automatic, reviewing = policy("automatic"), policy("review")
    operating = {
        "convention": "gas_processing_instant_utc_v1",
        "businessDate": "2021-01-15",
        "evaluationAt": "2021-01-15T08:00:00Z",
        "knowledgeMode": "current",
        "retained": None,
    }

    def job(
        trade,
        day: str,
        binding,
        revision: int,
        key: str,
        selected: str = automatic,
        refusal: str | None = None,
        evaluated: dict[str, str | None] = operating,
    ):
        source = {
            "cashSlot": 1,
            "day": day,
            "processingConvention": evaluated["convention"],
            "businessDate": evaluated["businessDate"],
            "evaluationAt": evaluated["evaluationAt"],
            "selectionPolicy": "final_allocated_billing_v1",
            "billingProfile": "gas_final_daily_entry_cash_v1",
            "decimalPlaces": 2,
            "roundingPolicy": "currency_minor_units_to_even_v1",
            "scheduledPolicy": "manual_scheduled_quantity_v1",
        }
        saved = admit(
            query,
            manifest,
            call,
            close_id=None,
            target={"handler": "gas_billing", "scopeId": trade, "bindingId": binding},
            action="gas.bill_daily",
            occurrence_id=key,
            policy_id=selected,
            policy_revision=1,
            settings={
                "tradeRevision": revision,
                "optionProfileRevision": None,
                "swapProfileId": None,
                "swapProfileRevision": None,
                "marginPolicyId": None,
                "marginPolicyRevision": None,
                "gasSource": source,
            },
            execution_permission="AmendTrade",
            extra_permissions=[],
            expected_admission_error=refusal,
        )
        return saved and saved["id"]

    def run(job_id, mode: str = "automatic", refusal: str | None = None):
        return process(
            query, manifest, call, job_id, mode=mode, refusal=refusal, dotnet=dotnet
        )

    replica = lambda sql: query(
        f"BEGIN;SET LOCAL session_replication_role=replica;{sql}COMMIT;"
    )

    # Booked for 1 to 10 January, with jobs saved under its first terms before an amendment from 6 January valued before
    # delivery: both bindings number their one payment slot 1.
    book_p = fresh_book("Synthetic amended billing pages")
    saved = booked(book_p, "2021-01-11")
    trade = saved["tradeId"]
    old = saved["instrumentId"]
    # A read certifies the booking's knowledge before jobs are saved against it.
    rows(trade)
    kept_job = job(trade, "2021-01-02", old, 1, bound(trade, old, "2021-01-02"))
    moved_job = job(trade, "2021-01-07", old, 1, bound(trade, old, "2021-01-07"))
    reviewed_job = job(
        trade, "2021-01-03", old, 1, bound(trade, old, "2021-01-03"), selected=reviewing
    )
    # A job saved before occurrences named their binding carries the unbound identity; it keeps it.
    replica(
        f"UPDATE automation.lifecycle_profiles SET occurrence_id='{unbound(trade, '2021-01-03')}' WHERE id=(SELECT lifecycle_profile_id FROM automation.jobs WHERE id='{reviewed_job}');"
    )
    new = amended(saved, book_p, "2021-01-06", "2021-01-11", "3.1", before)
    kept = rows(trade, binding=old)["rows"][0]["obligationId"]
    fresh = rows(trade, binding=new)["rows"][0]["obligationId"]
    for day, obligation in [
        ("2021-01-02", kept),
        ("2021-01-03", kept),
        ("2021-01-07", fresh),
    ]:
        final(trade, 2, obligation, day)
    # The worklist pages both bindings in gas-day order, each day under the binding that governs it, whether a page ends
    # inside a binding or on the last day of the first.
    expected = [
        (old if d < "2021-01-06" else new, d)
        for d in (f"2021-01-{n:02d}" for n in range(1, 11))
    ]
    for limit, pages in [(8, 2), (5, 2), (4, 3)]:
        listed = []
        after = None
        cursors = []
        while True:
            work = c.call(
                "gas/billing/worklist",
                dict(
                    context=operating,
                    bookIds=[book_p],
                    **{"from": "2021-01-01", "to": "2021-01-11"},
                    selectionPolicy="final_allocated_billing_v1",
                    profile="gas_final_daily_entry_cash_v1",
                    after=after,
                    limit=limit,
                ),
            )
            assert {i["selection"]["tradeId"] for i in work["items"]} == {trade}, work[
                "items"
            ][:1]
            listed += [
                (i["bindingId"], i["selection"]["day"], i["state"])
                for i in work["items"]
            ]
            if not work["hasMore"]:
                break
            after = work["next"]
            cursors.append(after["day"])
        assert [(b, d) for b, d, _ in listed] == expected and len(
            cursors
        ) == pages - 1, (limit, listed, cursors)
        states = {d: s for _, d, s in listed}
        assert (
            states["2021-01-02"]
            == states["2021-01-03"]
            == states["2021-01-07"]
            == "ready"
        ), (limit, states)
        # A first binding that runs out at the page's end leaves its own last day as the cursor.
        if limit == 5:
            assert cursors == ["2021-01-05"], cursors
    # Jobs saved under the first revision follow it where its terms are kept: one bills its kept day under the latest
    # revision, one refuses the day the amendment moved by name, and a review keeps the identity it was saved with.
    run(kept_job)
    run(moved_job, refusal="gas_billing_binding_moved")
    run(reviewed_job, mode="review")
    # A new job names the latest revision and the binding identity; the moved day is billed under the governing terms.
    job(
        trade,
        "2021-01-02",
        old,
        1,
        bound(trade, old, "2021-01-02"),
        refusal="lifecycle_schedule_settings",
    )
    job(
        trade,
        "2021-01-07",
        new,
        2,
        unbound(trade, "2021-01-07"),
        refusal="lifecycle_schedule_settings",
    )
    run(job(trade, "2021-01-07", new, 2, bound(trade, new, "2021-01-07")))
    assert billed(trade) == [
        ["2021-01-02", old, 2, "-300"],
        ["2021-01-07", new, 2, "-310"],
    ], billed(trade)
    print(
        "PASS running gas lifecycle billing: the worklist pages each binding over its own days at every page size; jobs saved before an amendment bill a kept "
        "day, refuse a moved day by name and review under their saved identity; new jobs name the latest revision and binding",
        flush=True,
    )

    # In live clock order an amendment is valued after jobs already saved: such a job cannot bill under terms not yet in
    # force at its evaluation and refuses by name, and the next scan bills the kept day once under the latest revision.
    book_l = fresh_book("Synthetic amended billing scan")
    saved = booked(book_l, "2021-03-01")
    trade = saved["tradeId"]
    old = saved["instrumentId"]
    final(trade, 1, rows(trade)["rows"][0]["obligationId"], "2021-01-02")
    earlier = dict(
        operating, businessDate="2021-01-14", evaluationAt="2021-01-14T08:00:00Z"
    )
    now = datetime.now(UTC)
    source = dict(
        bookIds=[book_l],
        **{"from": "2021-01-02", "to": "2021-01-03"},
        discoveryPolicy="gas_billing_scope_reassessment_v1",
        selectionPolicy="final_allocated_billing_v1",
        billingProfile="gas_final_daily_entry_cash_v1",
        roundingPolicy="currency_minor_units_to_even_v1",
        scheduledPolicy="manual_scheduled_quantity_v1",
        processingConvention="gas_processing_instant_utc_v1",
        knowledgePolicy="current_knowledge_at_execution_v1",
        policyId=automatic,
        policyRevision=1,
        mode="automatic",
        readinessDelaySeconds=0,
        pageLimit=2,
        dispatchLimit=2,
        childTimeoutSeconds=30,
        childMaximumAttempts=2,
    )
    scan = c.call(
        "gas/billing/enroll",
        {
            "enrollmentId": str(uuid4()),
            "expectedRevision": 0,
            "jobId": None,
            "expectedJobVersion": None,
            "source": source,
            "schedule": {
                "requestId": str(uuid4()),
                "name": "Synthetic amended billing scan",
                "operation": "lifecycle_action_v1",
                "dueAt": (now - timedelta(seconds=1)).isoformat(),
                "expiresAt": (now + timedelta(hours=1)).isoformat(),
                "intervalSeconds": None,
                "timeZone": "UTC",
                "misfire": "run_once",
                "overlap": "forbid",
                "timeoutSeconds": 30,
                "maximumAttempts": 2,
                "profileId": None,
                "profileVersion": None,
            },
        },
    )["job"]["id"]
    children = f"SELECT coalesce(jsonb_agg(jsonb_build_array(child.trade_revision,profile.binding_id) ORDER BY child.trade_revision),'[]')::text FROM automation.gas_billing_children child JOIN automation.jobs task ON task.id=child.job_id JOIN automation.lifecycle_profiles profile ON profile.id=task.lifecycle_profile_id WHERE child.profile_id=(SELECT lifecycle_profile_id FROM automation.jobs WHERE id='{scan}');"

    def rescan():
        c.call(
            "jobs/control",
            {
                "requestId": str(uuid4()),
                "id": scan,
                "action": "run_again",
                "expectedVersion": int(
                    query(f"SELECT version FROM automation.jobs WHERE id='{scan}';")
                ),
            },
        )
        run(scan, mode="discovery")

    run(scan, mode="discovery")
    first = query(
        f"SELECT child.job_id FROM automation.gas_billing_children child WHERE child.profile_id=(SELECT lifecycle_profile_id FROM automation.jobs WHERE id='{scan}');"
    )
    # The scan ran before the amendment was valued: its child is evaluated at the scan's instant, here an earlier one.
    replica(
        f"UPDATE automation.lifecycle_gas_sources SET evaluation_at='{earlier['evaluationAt']}',business_date='{earlier['businessDate']}' WHERE profile_id=(SELECT lifecycle_profile_id FROM automation.jobs WHERE id='{first}');"
    )
    early_job = job(
        trade, "2021-01-02", old, 1, bound(trade, old, "2021-01-02"), evaluated=earlier
    )
    # It falls due after the scan's child, so the two run in that order.
    query(
        f"UPDATE automation.jobs SET next_due_at=clock_timestamp() WHERE id='{early_job}';"
    )
    amended(saved, book_l, "2021-02-01", "2021-03-01", "3.1", running)
    run(first, refusal="gas_billing_revised")
    run(early_job, refusal="gas_billing_revised")
    rescan()
    second = query(
        f"SELECT child.job_id FROM automation.gas_billing_children child WHERE child.profile_id=(SELECT lifecycle_profile_id FROM automation.jobs WHERE id='{scan}') AND child.job_id<>'{first}';"
    )
    assert json.loads(query(children)) == [[1, old], [2, old]], query(children)
    run(second)
    rescan()
    assert json.loads(query(children)) == [[1, old], [2, old]] and billed(trade) == [
        ["2021-01-02", old, 2, "-300"]
    ], (query(children), billed(trade))
    print(
        "PASS running gas lifecycle billing in live clock order: a job evaluated before the amendment refuses by name, and the next scan dispatches the "
        "kept day under the latest revision to the binding that keeps it and bills it once",
        flush=True,
    )


def carry_checks(
    c: PreviewClient,
    query: Callable[..., Any],
    manifest: dict[str, Any],
    book: Callable[..., Any],
    rows: Callable[..., Any],
    amendment: Callable[..., dict[str, Any]],
    amend: Callable[[dict[str, Any]], Any],
    stated: Callable[..., Any],
    refused: Callable[..., None],
    running: dict[str, str],
):
    """Delivery operations carry across a running amendment (D481).

    Only operations and current plans dated on or after the effective day refuse it, and a service account continues on
    the successor binding from the effective day.

    Args:
        c: Client signed in as the trader.
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview manifest with the catalog, tenant and workspace ids.
        book: Books the running trade's terms over the given delivery days.
        rows: Reads a trade's operational quantity rows, optionally for one binding.
        amendment: Builds a running amendment request from an effective day.
        amend: Submits an amendment request and returns its outcome.
        stated: Builds the ticket draft whose delivery and payment run over the
            given days.
        refused: Submits an amendment and asserts its refusal code.
        running: Gas context in mid-January, once delivery has started.
    """
    from tools.check_booked_side_programs import capture_context, runtime_query

    catalog_id = manifest["catalogId"]

    def request(
        trade, revision: int, kind: str, details: dict[str, Any], day: str, binding=None
    ):
        return dict(
            context=running,
            tradeId=trade,
            expectedRevision=revision,
            day=day,
            kind=kind,
            details=details,
            **({"bindingId": binding} if binding else {}),
        )

    def command(p: dict[str, Any]):
        return {
            "preview": p,
            "operationId": str(uuid4()),
            "previewHash": c.call("gas/operations/preview", p)["previewHash"],
        }

    def write(p: dict[str, Any], expected: int = 200):
        return c.call(
            "gas/operations/configure"
            if p["kind"] == "service"
            else "gas/operations/record",
            command(p),
            expected=expected,
        )

    def service(
        trade,
        revision: int,
        anchor,
        ref: str,
        day: str,
        binding=None,
        previous=None,
        valid: tuple[str, str] = ("2021-01-01", "2021-04-01"),
    ):
        return request(
            trade,
            revision,
            "service",
            {
                "obligationId": anchor,
                "holderRole": "legal_entity",
                "externalReference": ref,
                "expectedPreviousId": previous,
                "validFrom": valid[0],
                "validTo": valid[1],
                "active": True,
                "statementPolicy": "final_statement_balance_v1",
                "termsReference": "Synthetic manual service agreement",
                "evidence": "Synthetic reviewed service scope",
            },
            day,
            binding,
        )

    def account(trade, day: str, ref: str, binding=None):
        state = c.call(
            "gas/operations/read",
            dict(
                context=running,
                tradeId=trade,
                day=day,
                **({"bindingId": binding} if binding else {}),
            ),
        )["state"]
        return next(a for a in state["accounts"] if a["external_reference"] == ref)

    def nomination(
        trade, revision: int, held: dict[str, Any], day: str, ref: str, binding=None
    ):
        return request(
            trade,
            revision,
            "nomination",
            {
                "accountId": held["id"],
                "serviceVersionId": held["version_id"],
                "externalReference": ref,
                "expectedPreviousId": None,
                "quantity": "90",
                "submittedAt": "2021-01-09T12:00:00Z",
                "channel": "portal",
                "reason": "Synthetic scheduling request",
                "evidence": "Synthetic manual submission evidence",
            },
            day,
            binding,
        )

    def kind(trade, binding, day: str):
        return next(r for r in rows(trade, binding=binding)["rows"] if r["day"] == day)[
            "kind"
        ]

    # A service account whose terms run past the effective day, with a request before it and one after it.
    saved = book()
    trade = saved["tradeId"]
    old = saved["instrumentId"]
    first = rows(trade)["rows"][0]["obligationId"]
    write(service(trade, 1, first, "synthetic-carry-service", "2021-01-10"))
    held = account(trade, "2021-01-10", "synthetic-carry-service")
    write(nomination(trade, 1, held, "2021-01-20", "synthetic-carry-early"))
    write(nomination(trade, 1, held, "2021-02-10", "synthetic-carry-late"))
    # A knowledge view captured now knows this account and none of what the amendment will add; an account opened after
    # it is unknown there.
    pinned = capture_context(query, manifest, "2021-01-15")
    write(service(trade, 1, first, "synthetic-carry-unknown", "2021-01-10"))
    unknown = account(trade, "2021-01-10", "synthetic-carry-unknown")
    # The review has recording's authority: without the configure permission it refuses before it says anything about a pool.
    unconfigured = (
        "DELETE FROM security.role_permissions WHERE permission='ConfigureGasServices';"
    )
    runtime_query(
        query,
        manifest,
        f"DO $$BEGIN PERFORM security.gas_service_terms_refusal('{catalog_id}','{first}','2021-01-10',clock_timestamp(),1,'legal_entity',"
        f"'synthetic-carry-service','2021-01-01','2021-04-01');RAISE EXCEPTION 'Expected the service review to be refused';EXCEPTION WHEN SQLSTATE '42501' THEN END$$;",
        prefix=unconfigured,
        commit=False,
    )
    # A request dated on or after the effective day would be left on the cut binding: it refuses that day by name.
    refused(
        amendment(saved, stated("2021-02-01", "2021-03-01", "3.1"), "2021-02-01"),
        "gas_amendment_operations",
    )
    # Requests dated before the effective day stay where they are and do not refuse it.
    amended = amend(
        amendment(saved, stated("2021-02-11", "2021-03-01", "3.1"), "2021-02-11")
    )
    new = amended["instrumentId"]
    successor = rows(trade, binding=new)["rows"][0]["obligationId"]
    assert successor != first
    # The same account continues: on the retained binding to the day before the effective day, on the successor from it.
    carried = json.loads(
        query(
            f"SELECT jsonb_agg(jsonb_build_array(account_id,from_obligation_id,obligation_id,revision,instrument_id,effective_day))::text FROM trading.gas_service_continuations WHERE account_id='{held['id']}';"
        )
    )
    assert carried == [[held["id"], first, successor, 2, new, "2021-02-11"]], carried
    assert (
        account(trade, "2021-02-10", "synthetic-carry-service", old)["obligation_id"]
        == first
    )
    assert (
        account(trade, "2021-02-11", "synthetic-carry-service", new)["obligation_id"]
        == successor
    )
    assert (
        account(trade, "2021-02-11", "synthetic-carry-service", new)["id"] == held["id"]
    )
    # A reader with the earlier knowledge view sees the account as it then was: never carried, acting on its origin obligation.
    bind = f"SELECT security.use_market_context('{catalog_id}','{pinned}');SELECT security.use_trading_context('{catalog_id}','2021-01-15T23:59:59.999999Z');"

    def obligations(view: str = ""):
        return json.loads(
            runtime_query(
                query,
                manifest,
                view
                + f"SELECT coalesce(jsonb_agg(jsonb_build_array(obligation_id,carried) ORDER BY obligation_id),'[]')::text "
                f"FROM security.gas_service_obligations('{catalog_id}') WHERE account_id='{held['id']}';",
            ).splitlines()[-1]
        )

    def acting(account_id, day: str, view: str = ""):
        return runtime_query(
            query,
            manifest,
            view
            + f"SELECT coalesce(security.gas_service_obligation('{catalog_id}','{account_id}','{day}')::text,'none');",
        ).splitlines()[-1]

    assert obligations() == sorted([[first, True], [successor, True]]) and obligations(
        bind
    ) == [[first, False]], (obligations(), obligations(bind))
    assert (
        acting(held["id"], "2021-02-20") == successor
        and acting(held["id"], "2021-02-20", bind) == first
    )
    # An account that view does not know acts on nothing there.
    assert (
        acting(unknown["id"], "2021-01-20") == first
        and acting(unknown["id"], "2021-01-20", bind) == "none"
    ), (acting(unknown["id"], "2021-01-20"), acting(unknown["id"], "2021-01-20", bind))
    # The account acts on the obligation that governs each day, with no new account.
    write(nomination(trade, 2, held, "2021-02-20", "synthetic-carry-successor", new))
    write(nomination(trade, 2, held, "2021-01-25", "synthetic-carry-retained", old))
    assert (
        kind(trade, new, "2021-02-20") == "nominated"
        and kind(trade, old, "2021-01-25") == "nominated"
        and kind(trade, old, "2021-02-10") == "nominated"
    )
    assert (
        c.call(
            "gas/operations/preview",
            nomination(trade, 2, held, "2021-02-21", "synthetic-carry-misnamed", old),
            expected=422,
        )["code"]
        == "gas_operations_binding"
    )
    # Its terms still span both bindings: revising them through the successor's obligation is the same account.
    revised = write(
        service(
            trade,
            2,
            successor,
            "synthetic-carry-service",
            "2021-02-20",
            new,
            previous=held["version_id"],
        )
    )
    assert revised["accountId"] == held["id"], revised
    # A genuine discontinuity still refuses: the same pipeline account on another trade's obligation. The review refuses it
    # as recording would, rather than offering terms that cannot be saved.
    other = book()
    other_obligation = rows(other["tradeId"])["rows"][0]["obligationId"]
    discontinuous = c.call(
        "gas/operations/preview",
        service(
            other["tradeId"],
            1,
            other_obligation,
            "synthetic-carry-service",
            "2021-01-10",
        ),
        expected=422,
    )
    assert discontinuous["code"] == "gas_operations_pool_continuity", discontinuous
    print(
        "PASS gas operations across an amendment: a request on or after the effective day refuses it by name, earlier requests stay, "
        "and the same account continues on the successor binding from the effective day; another trade cannot take it",
        flush=True,
    )

    # An account carries only onto the same pool: the successor stating the side at another point is another pipeline account.
    locations = c.call("gas/catalog", running)["locations"]
    here = next(p for p in locations if p["deliveryPoint"] == "synthetic_gas_point_a")
    there = next(
        p
        for p in locations
        if p["deliveryPoint"] == "synthetic_gas_point_b"
        and p["definitionRevisionId"] == here["definitionRevisionId"]
    )

    def elsewhere(first: str, last: str, price: str):
        draft = stated(first, last, price)
        next(s for s in draft["sides"] if s["code"] == "gas")["values"].update(
            pipeline=there["pipeline"],
            zone=there["zone"],
            delivery_point=there["deliveryPoint"],
            product=there["product"],
        )
        return draft

    moved = book()
    moved_trade = moved["tradeId"]
    moved_first = rows(moved_trade)["rows"][0]["obligationId"]
    write(service(moved_trade, 1, moved_first, "synthetic-carry-pool", "2021-01-10"))
    # Its terms run into the new terms, and it cannot act there: the amendment refuses by name and nothing is carried.
    refused(
        amendment(moved, elsewhere("2021-02-11", "2021-03-01", "3.1"), "2021-02-11"),
        "gas_amendment_service_pool",
    )
    # Terms that end before the effective day carry nothing and do not refuse it.
    ended = book()
    ended_trade = ended["tradeId"]
    ended_first = rows(ended_trade)["rows"][0]["obligationId"]
    write(
        service(
            ended_trade,
            1,
            ended_first,
            "synthetic-carry-ended",
            "2021-01-10",
            valid=("2021-01-01", "2021-02-11"),
        )
    )
    ended_held = account(ended_trade, "2021-01-10", "synthetic-carry-ended")
    moved_to = amend(
        amendment(ended, elsewhere("2021-02-11", "2021-03-01", "3.1"), "2021-02-11")
    )["instrumentId"]
    assert (
        query(
            f"SELECT count(*) FROM trading.gas_service_continuations WHERE trade_id='{ended_trade}';"
        )
        == "0"
    )
    # Were the account ever made to act on another pool's obligation, a request there refuses rather than mixing pools.
    there_obligation = rows(ended_trade, binding=moved_to)["rows"][0]["obligationId"]
    query(
        f"INSERT INTO trading.gas_service_continuations SELECT catalog_id,id,trade_id,2,'{moved_to}',origin_obligation_id,'{there_obligation}','2021-02-11',publication_order,effective_at "
        f"FROM trading.gas_service_accounts WHERE id='{ended_held['id']}';"
    )
    write(
        service(
            ended_trade,
            2,
            ended_first,
            "synthetic-carry-ended",
            "2021-01-10",
            previous=ended_held["version_id"],
        )
    )
    extended = account(ended_trade, "2021-02-20", "synthetic-carry-ended", moved_to)
    assert extended["obligation_id"] == there_obligation, extended
    mixed = c.call(
        "gas/operations/record",
        command(
            nomination(
                ended_trade,
                2,
                extended,
                "2021-02-20",
                "synthetic-carry-mixed",
                moved_to,
            )
        ),
        expected=422,
    )
    assert mixed["code"] == "gas_operations_scope", mixed
    print(
        "PASS gas operations across pools: an account carries only onto its own pool; one whose terms reach the effective day refuses an amendment that "
        "moves its side elsewhere, one whose terms end before it does not, and a request never acts on another pool",
        flush=True,
    )

    # An amendment from an earlier day carries an account opened on a binding it drops onto the successor that governs its days,
    # and a later amendment carries it again.
    twice = book()
    twice_trade = twice["tradeId"]
    later = amend(
        amendment(twice, stated("2021-02-15", "2021-03-01", "3.1"), "2021-02-15")
    )["instrumentId"]
    later_obligation = rows(twice_trade, binding=later)["rows"][0]["obligationId"]
    write(
        service(
            twice_trade,
            2,
            later_obligation,
            "synthetic-carry-dropped",
            "2021-02-16",
            later,
            valid=("2021-02-15", "2021-04-01"),
        )
    )
    dropped_held = account(twice_trade, "2021-02-16", "synthetic-carry-dropped", later)
    earlier = amend(
        amendment(
            twice,
            stated("2021-02-11", "2021-03-01", "3.2"),
            "2021-02-11",
            revision=2,
            binding=later,
        )
    )["instrumentId"]
    earlier_obligation = rows(twice_trade, binding=earlier)["rows"][0]["obligationId"]
    assert (
        account(twice_trade, "2021-02-16", "synthetic-carry-dropped", earlier)[
            "obligation_id"
        ]
        == earlier_obligation
    )
    write(
        nomination(
            twice_trade,
            3,
            dropped_held,
            "2021-02-20",
            "synthetic-carry-dropped-request",
            earlier,
        )
    )
    again = amend(
        amendment(
            twice,
            stated("2021-02-25", "2021-03-01", "3.3"),
            "2021-02-25",
            revision=3,
            binding=earlier,
        )
    )["instrumentId"]
    again_obligation = rows(twice_trade, binding=again)["rows"][0]["obligationId"]
    assert (
        account(twice_trade, "2021-02-26", "synthetic-carry-dropped", again)[
            "obligation_id"
        ]
        == again_obligation
    )
    assert (
        account(twice_trade, "2021-02-20", "synthetic-carry-dropped", earlier)[
            "obligation_id"
        ]
        == earlier_obligation
    )
    chained = json.loads(
        query(
            f"SELECT jsonb_agg(jsonb_build_array(from_obligation_id,obligation_id,revision) ORDER BY revision)::text FROM trading.gas_service_continuations WHERE trade_id='{twice_trade}';"
        )
    )
    assert chained == [
        [later_obligation, earlier_obligation, 3],
        [earlier_obligation, again_obligation, 4],
    ], chained
    # The pipeline outlook shows the carried account's terms on the days it acts on each obligation.
    outlook = c.call(
        "gas/pipeline-outlook",
        {
            "context": {
                "effectiveOn": "2021-01-31",
                "knowledgeMode": "current",
                "retained": None,
                "convention": "facility_business_date_end_utc_v1",
            },
            "from": "2021-02-15",
            "to": "2021-03-01",
            "period": "day",
        },
    )
    shown = sorted(
        b["day"] for b in outlook["balances"] if b["accountId"] == dropped_held["id"]
    )
    assert shown == [f"2021-02-{d:02d}" for d in range(15, 29)], shown

    # Only a caller who may read the account learns which obligation it acts on.
    def asked(profile: str):
        return runtime_query(
            query,
            manifest,
            f"SELECT coalesce(security.gas_service_obligation('{catalog_id}','{dropped_held['id']}','2021-02-26')::text,'none');",
            profile=profile,
        ).splitlines()[-1]

    # The risk analyst may not read gas operations, though it reads the current market as any caller does.
    assert asked("trader") == again_obligation and asked("risk") == "none", (
        asked("trader"),
        asked("risk"),
    )
    print(
        "PASS gas operations across later amendments: an amendment from an earlier day carries an account off a dropped binding, a later one carries it again, "
        "the outlook follows it, and only a reader of the account learns its obligation",
        flush=True,
    )

    # A current facility plan that allocates a day on or after the effective day refuses the amendment until it is re-planned.
    query(
        "INSERT INTO security.role_permissions SELECT id,p FROM security.roles CROSS JOIN unnest(ARRAY['ReadFacilityQuantities','RecordFacilityQuantities'])p "
        "WHERE code='trader' ON CONFLICT DO NOTHING;"
    )
    catalog = manifest["catalogId"]

    def facility(body: dict[str, Any], at: str = "2021-02-12T08:00:00Z"):
        payload = json.dumps(body).replace("'", "''")
        return json.loads(
            runtime_query(
                query,
                manifest,
                f"SELECT security.record_facility_quantity_command('{catalog}','{uuid4()}','{payload}'::jsonb,'{at}')::text;",
            )
        )

    planned = book()
    planned_trade = planned["tradeId"]
    planned_first = rows(planned_trade)["rows"][0]["obligationId"]
    ledger = facility(
        {
            "kind": "create",
            "obligationId": planned_first,
            "day": "2021-02-10",
            "facility": "synthetic_gas_point_a",
        }
    )["ledgerId"]
    source = facility(
        {
            "kind": "source",
            "ledgerId": ledger,
            "expectedPreviousId": None,
            "quantity": "100",
            "evidence": "Synthetic facility statement",
        }
    )["revisionId"]

    def plan(allocations: list[dict[str, int | str]], previous):
        return facility(
            {
                "kind": "allocate",
                "ledgerId": ledger,
                "expectedPreviousId": previous,
                "sourceRevisionId": source,
                "evidence": "Synthetic allocation statement",
                "allocations": allocations,
            }
        )["revisionId"]

    allocated = plan(
        [{"obligationId": planned_first, "tradeRevision": 1, "quantity": "100"}], None
    )
    refused(
        amendment(planned, stated("2021-02-01", "2021-03-01", "3.1"), "2021-02-01"),
        "gas_amendment_planned",
    )
    # Withdrawn, the day no longer holds the trade, and the amendment is made; the day is then planned on the successor.
    withdrawn = plan([], allocated)
    replanned = amend(
        amendment(planned, stated("2021-02-01", "2021-03-01", "3.1"), "2021-02-01")
    )
    planned_successor = rows(planned_trade, binding=replanned["instrumentId"])["rows"][
        0
    ]["obligationId"]
    plan(
        [{"obligationId": planned_successor, "tradeRevision": 2, "quantity": "100"}],
        withdrawn,
    )
    print(
        "PASS facility plans across an amendment: a current plan on or after the effective day refuses it by name, a withdrawn one does not, "
        "and the day is planned again on the successor binding",
        flush=True,
    )


def payment_api_checks(
    c: PreviewClient, url: str, trade, kept, middle, latest, running: dict[str, str]
):
    """Recording a payment through the API names its binding and receives its first outcome when retried (D476).

    Args:
        c: Client signed in as the trader.
        url: Base URL of the preview API, for the viewer's own session.
        trade: Amended trade at revision 4.
        kept: Binding that governs January.
        middle: Binding that governs 1 to 15 February.
        latest: Binding that governs from 15 February.
        running: Gas context in mid-January, once delivery has started.
    """

    def read(binding, context: dict[str, str] = running):
        return c.call(
            "gas/payments/read",
            {"context": context, "tradeId": trade, "bindingId": binding},
        )

    shown = read(kept)
    # The kept binding governs January; its one payment occurrence runs from 1 January to 1 March, paid on 2 March.
    assert (
        shown["expectedRevision"],
        shown["bindings"],
        shown["coverageFrom"],
        shown["coverageTo"],
        shown["canWrite"],
    ) == (4, 3, None, "2021-02-01", True), shown
    assert [
        (
            o["slot"],
            o["code"],
            o["occurrence"],
            o["deliveryFrom"],
            o["deliveryTo"],
            o["currency"],
            o["minorUnits"],
            o["recorded"],
        )
        for o in shown["occurrences"]
    ] == [(1, "payment", 0, "2021-01-01", "2021-03-01", "usd", 2, None)], shown[
        "occurrences"
    ]
    assert shown["payments"] == []
    # The occurrence crosses the binding's edge: the kept binding holds its January days, and each later binding whose
    # coverage overlaps the occurrence lists its occurrences of the same payment over overlapping gas days (D489), with the
    # gas days that binding holds of its own occurrence, in its currency, and what its payments allocate.
    held = lambda o: (o["heldFrom"], o["heldTo"], o["heldDays"])
    assert held(shown["occurrences"][0]) == ("2021-01-01", "2021-02-01", 31), shown[
        "occurrences"
    ][0]
    crossing = lambda o: [
        (
            x["bindingId"],
            x["coverageFrom"],
            x["coverageTo"],
            x["slot"],
            x["occurrence"],
            x["deliveryFrom"],
            x["deliveryTo"],
            held(x),
            x["currency"],
            x["minorUnits"],
            x["recorded"],
        )
        for x in o["crossing"]
    ]
    assert crossing(shown["occurrences"][0]) == [
        (
            middle,
            "2021-02-01",
            "2021-02-15",
            1,
            0,
            "2021-02-01",
            "2021-03-01",
            ("2021-02-01", "2021-02-15", 14),
            "usd",
            2,
            None,
        ),
        (
            latest,
            "2021-02-15",
            None,
            1,
            0,
            "2021-02-15",
            "2021-04-01",
            ("2021-02-15", "2021-04-01", 45),
            "usd",
            2,
            None,
        ),
    ], shown["occurrences"][0]
    # Pairing is symmetric: each later binding lists the kept binding's occurrence, whose retained gas days overlap its own.
    kept_entry = (
        kept,
        None,
        "2021-02-01",
        1,
        0,
        "2021-01-01",
        "2021-03-01",
        ("2021-01-01", "2021-02-01", 31),
        "usd",
        2,
        None,
    )
    assert crossing(read(middle)["occurrences"][0]) == [
        kept_entry,
        (
            latest,
            "2021-02-15",
            None,
            1,
            0,
            "2021-02-15",
            "2021-04-01",
            ("2021-02-15", "2021-04-01", 45),
            "usd",
            2,
            None,
        ),
    ]
    assert crossing(read(latest)["occurrences"][0]) == [
        kept_entry,
        (
            middle,
            "2021-02-01",
            "2021-02-15",
            1,
            0,
            "2021-02-01",
            "2021-03-01",
            ("2021-02-01", "2021-02-15", 14),
            "usd",
            2,
            None,
        ),
    ]

    def split(amount: str, occurrences: list[int], revision: int = 4):
        return c.call(
            "gas/payments/split",
            {
                "context": running,
                "tradeId": trade,
                "bindingId": kept,
                "expectedRevision": revision,
                "slot": 1,
                "amount": amount,
                "occurrences": occurrences,
            },
            expected=(200, 409, 422),
        )

    assert split("-1000", [0])["allocations"] == [{"occurrence": 0, "amount": "-1000"}]
    # A suggestion the backend cannot divide exactly or for no occurrence, for an occurrence this binding does not hold, or
    # read under another head revision is refused by name.
    assert (
        split("-10.005", [0])["code"] == "gas_payment_split"
        and split("-1000", [])["code"] == "gas_payment_split"
    )
    assert (
        split("-1000\n", [0])["code"] == "gas_payment_split"
        and split("-1000", [7])["code"] == "gas_payment_occurrence"
    )
    assert split("-1000", [0], revision=3)["code"] == "gas_payment_conflict"

    def review(amount: str, allocations: list[dict[str, int | str]], revision: int = 4):
        return c.call(
            "gas/payments/review",
            {
                "context": running,
                "tradeId": trade,
                "bindingId": kept,
                "expectedRevision": revision,
                "slot": 1,
                "amount": amount,
                "allocations": allocations,
            },
            expected=(200, 409, 422),
        )

    total = lambda r: (r["currency"], r["amount"], r["allocated"], r["balanced"])
    assert total(review("-1000", [{"occurrence": 0, "amount": "-900"}])) == (
        "usd",
        "-1000",
        "-900",
        False,
    )
    assert total(review("-1000", [{"occurrence": 0, "amount": "-1000"}])) == (
        "usd",
        "-1000",
        "-1000",
        True,
    )
    assert (
        review("-1000", [{"occurrence": 0, "amount": "-999.995"}])["code"]
        == "gas_payment_amount"
    )
    assert (
        review("-1000", [])["code"] == "gas_payment_input"
        and review("-1000", [{"occurrence": 7, "amount": "-1000"}])["code"]
        == "gas_payment_occurrence"
    )
    assert (
        review("-1000", [{"occurrence": 0, "amount": "-1000"}], revision=3)["code"]
        == "gas_payment_conflict"
    )
    command = {
        "context": running,
        "operationId": str(uuid4()),
        "tradeId": trade,
        "bindingId": kept,
        "expectedRevision": 4,
        "slot": 1,
        "businessKey": "synthetic-api-remittance",
        "paidAt": "2021-01-14T12:00:00Z",
        "currency": "usd",
        "amount": "-1000",
        "allocations": [{"occurrence": 0, "amount": "-1000"}],
    }
    receipt = c.call("gas/payments/record", command)
    assert (
        receipt["tradeId"],
        receipt["bindingId"],
        receipt["revision"],
        receipt["previousId"],
    ) == (trade, kept, 1, None), receipt
    # A retry receives its first outcome; another payment under the same operation conflicts.
    assert (
        c.call("gas/payments/record", command) == receipt
        and c.call("gas/payments/status", {"operationId": command["operationId"]})
        == receipt
    )
    assert (
        c.call(
            "gas/payments/record",
            {
                **command,
                "amount": "-900",
                "allocations": [{"occurrence": 0, "amount": "-900"}],
            },
            expected=409,
        )["code"]
        == "gas_payment_conflict"
    )
    assert c.call("gas/payments/status", {"operationId": str(uuid4())}) == {
        "found": False
    }
    # A later revision of the same payment is a new operation; the first operation still receives its first outcome.
    revised = c.call(
        "gas/payments/record",
        {
            **command,
            "operationId": str(uuid4()),
            "amount": "-1100",
            "allocations": [{"occurrence": 0, "amount": "-1100"}],
        },
    )
    assert (revised["revision"], revised["previousId"]) == (
        2,
        receipt["paymentId"],
    ) and c.call("gas/payments/record", command) == receipt, revised
    # A payment cannot be recorded at a working As of before its paid instant.
    assert (
        c.call(
            "gas/payments/record",
            {**command, "operationId": str(uuid4()), "paidAt": "2021-01-16T00:00:00Z"},
            expected=422,
        )["code"]
        == "gas_payment_later"
    )
    shown = read(kept)
    # The later bindings' views of their own occurrences show what the kept binding's payments allocate to the occurrence
    # their gas days overlap.
    assert [
        (x["bindingId"], x["recorded"])
        for x in read(middle)["occurrences"][0]["crossing"]
    ] == [(kept, "-1100"), (latest, None)], read(middle)
    assert [
        (x["bindingId"], x["recorded"])
        for x in read(latest)["occurrences"][0]["crossing"]
    ] == [(kept, "-1100"), (middle, None)], read(latest)
    assert shown["occurrences"][0]["recorded"] == "-1100" and [
        (p["businessKey"], p["revision"], p["amount"], p["allocations"])
        for p in shown["payments"]
    ] == [
        ("synthetic-api-remittance", 2, "-1100", [{"occurrence": 0, "amount": "-1100"}])
    ], shown
    # The latest binding's occurrence starts on 15 February: nothing of it has been delivered to pay for.
    later = read(latest)
    assert later["coverageFrom"] == "2021-02-15" and later["payments"] == [], later
    assert (
        c.call(
            "gas/payments/record",
            {**command, "operationId": str(uuid4()), "bindingId": latest},
            expected=422,
        )["code"]
        == "gas_payment_occurrence"
    )
    # A binding that is not one of the trade's current bindings is refused by name.
    assert (
        c.call(
            "gas/payments/read",
            {"context": running, "tradeId": trade, "bindingId": str(uuid4())},
            expected=422,
        )["code"]
        == "gas_payment_binding"
    )
    assert (
        c.call(
            "gas/payments/read",
            {"context": running, "tradeId": str(uuid4()), "bindingId": kept},
            expected=422,
        )["code"]
        == "gas_payment_trade"
    )
    # A retained view reads, and cannot write; a reader without Amend Trade cannot record.
    retained = {
        **running,
        "knowledgeMode": "retained",
        "contextId": shown["context"]["contextId"],
    }
    assert read(kept, retained)["canWrite"] is False
    assert (
        c.call(
            "gas/payments/record",
            {**command, "operationId": str(uuid4()), "context": retained},
            expected=422,
        )["code"]
        == "historical_read_only"
    )
    viewer = PreviewClient(url)
    viewer.bootstrap()
    viewer.call("profile", {"profile": "viewer"})
    watching = {
        **running,
        "snapshotId": january_delivery_frame(viewer.call("workspace")),
    }
    assert (
        viewer.call(
            "gas/payments/record",
            {**command, "operationId": str(uuid4()), "context": watching},
            expected=403,
        )["code"]
        == "access_denied"
    )
    print(
        "PASS gas payments API: a binding's occurrences and recorded payments, a payment recorded against its binding, an exact retry and status, "
        "a conflicting retry, another binding's undelivered occurrence, a retained view and a reader refused",
        flush=True,
    )
    print(
        "PASS gas payment across bindings: a crossing occurrence shows the overlapping bindings' held days and currency, symmetrically, and "
        "the backend suggests the split and totals the allocation under the read head revision",
        flush=True,
    )


def crossing_payment_checks(
    c: PreviewClient,
    book: Callable[..., Any],
    amendment: Callable[..., dict[str, Any]],
    amend: Callable[[dict[str, Any]], Any],
    before: dict[str, str],
    running: dict[str, str],
):
    """A payment occurrence cut mid-month: each binding's view lists the other's occurrence with its allocation (D489).

    Args:
        c: Client signed in as the trader.
        book: Books the running trade's terms over the given delivery days.
        amendment: Builds a running amendment request from an effective day.
        amend: Submits an amendment request and returns its outcome.
        before: Gas context before delivery starts.
        running: Gas context in mid-January, once delivery has started.
    """
    saved = book()
    trade, kept = saved["tradeId"], saved["instrumentId"]
    # Amended before delivery from 10 January: the kept binding holds 1 to 10 January of its occurrence over 1 January to
    # 1 March, and the successor holds its own occurrence over 10 January to 1 March.
    draft = deepcopy(
        c.call(
            "tickets/trade",
            {"context": before, "tradeId": trade, "bindingId": kept, "revision": 1},
        )["draft"]
    )
    next(s for s in draft["sides"] if s["code"] == "gas")["values"].update(
        delivery_from="2021-01-10"
    )
    next(s for s in draft["sides"] if s["code"] == "payment")["values"].update(
        cash_start="2021-01-10"
    )
    later = amend({**amendment(saved, draft, "2021-01-10"), "context": before})[
        "instrumentId"
    ]

    def view(binding):
        return c.call(
            "gas/payments/read",
            {"context": running, "tradeId": trade, "bindingId": binding},
        )

    # A working read certifies the amended revision's knowledge before a payment is recorded against it.
    view(kept)

    def pay(binding, amount: str):
        c.call(
            "gas/payments/record",
            {
                "context": running,
                "operationId": str(uuid4()),
                "tradeId": trade,
                "bindingId": binding,
                "expectedRevision": 2,
                "slot": 1,
                "businessKey": "synthetic-crossing-" + amount,
                "paidAt": "2021-01-14T12:00:00Z",
                "currency": "usd",
                "amount": amount,
                "allocations": [{"occurrence": 0, "amount": amount}],
            },
        )

    pay(kept, "-100")
    pay(later, "-200")

    def listed(binding):
        o = view(binding)["occurrences"][0]
        return (o["heldFrom"], o["heldTo"], o["heldDays"], o["recorded"]), [
            (
                x["bindingId"],
                x["deliveryFrom"],
                x["deliveryTo"],
                x["heldFrom"],
                x["heldTo"],
                x["heldDays"],
                x["currency"],
                x["recorded"],
            )
            for x in o["crossing"]
        ]

    assert listed(kept) == (
        ("2021-01-01", "2021-01-10", 9, "-100"),
        [
            (
                later,
                "2021-01-10",
                "2021-03-01",
                "2021-01-10",
                "2021-03-01",
                50,
                "usd",
                "-200",
            )
        ],
    ), listed(kept)
    assert listed(later) == (
        ("2021-01-10", "2021-03-01", 50, "-200"),
        [
            (
                kept,
                "2021-01-01",
                "2021-03-01",
                "2021-01-01",
                "2021-01-10",
                9,
                "usd",
                "-100",
            )
        ],
    ), listed(later)
    print(
        "PASS gas payment cut mid-month: each binding lists the other binding's occurrence of the same payment with its held days, "
        "currency and allocation",
        flush=True,
    )


def billing_checks(
    c: PreviewClient,
    query: Callable[..., Any],
    manifest: dict[str, Any],
    book: Callable[..., Any],
    rows: Callable[..., Any],
    record: Callable[..., Any],
    amendment: Callable[..., dict[str, Any]],
    amend: Callable[[dict[str, Any]], Any],
    stated: Callable[..., Any],
    determine: Callable[..., Any],
    before: dict[str, str],
    running: dict[str, str],
):
    """Days before the effective day bill under the booked terms and days from it under the new ones; one bill holds both.

    Args:
        c: Client signed in as the trader.
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview manifest with the catalog id.
        book: Books the running trade's terms over the given delivery days.
        rows: Reads a trade's operational quantity rows, optionally for one binding.
        record: Records a gas quantity for an obligation on a day.
        amendment: Builds a running amendment request from an effective day.
        amend: Submits an amendment request and returns its outcome.
        stated: Builds the ticket draft whose delivery and payment run over the
            given days.
        determine: Determines a day's final billing and returns its reviewed
            preview.
        before: Gas context before delivery starts.
        running: Gas context in mid-January, once delivery has started.
    """
    # Booked for 1 to 10 January, 100 a day at 3; before delivery starts, amended from 6 January to 120 a day at 3.1.
    saved = book(first="2021-01-01", last="2021-01-11")
    trade = saved["tradeId"]
    old = saved["instrumentId"]
    terms = stated("2021-01-06", "2021-01-11", "3.1")
    next(s for s in terms["sides"] if s["code"] == "gas")["values"]["quantity"] = "120"
    amended = amend({**amendment(saved, terms, "2021-01-06"), "context": before})
    new = amended["instrumentId"]
    kept = rows(trade, binding=old)["rows"][0]["obligationId"]
    fresh = rows(trade, binding=new)["rows"][0]["obligationId"]
    days = [f"2021-01-{d:02d}" for d in range(1, 11)]
    held = {d: 100 if d < "2021-01-06" else 120 for d in days}
    # Each binding expects its own days, and both number their payment slot 1.
    expected = json.loads(
        query(
            f"SELECT jsonb_agg(jsonb_build_array(instrument_id,slot,day::text) ORDER BY day)::text FROM security.gas_bill_binding_days('{manifest['catalogId']}','{trade}',2);"
        )
    )
    assert expected == [[old if d < "2021-01-06" else new, 1, d] for d in days], (
        expected
    )
    for day in days:
        record(
            trade,
            2,
            kept if day < "2021-01-06" else fresh,
            day,
            str(held[day]),
            kind="allocated",
            status="final",
        )
    # A day is billed under the binding that governs it: its instrument's price and the quantity of the revision that booked it.
    reviewed = {day: determine(trade, 2, day) for day in days}
    assert {
        d: Fraction(r["reconciliation"]["contractual"]) for d, r in reviewed.items()
    } == {d: held[d] for d in days}, reviewed[days[0]]["reconciliation"]
    amounts = {d: Fraction(r["amount"]) for d, r in reviewed.items()}
    assert amounts == {**{d: -300 for d in days[:5]}, **{d: -372 for d in days[5:]}}, (
        amounts
    )
    recorded = json.loads(
        query(
            f"SELECT jsonb_agg(jsonb_build_array(day::text,instrument_id,trade_revision) ORDER BY day)::text FROM trading.gas_cash_determinations WHERE trade_id='{trade}';"
        )
    )
    assert recorded == [[d, old if d < "2021-01-06" else new, 2] for d in days], (
        recorded
    )
    # A day after the last terms end is no claim of any binding.
    assert (
        c.call(
            "gas/billing/preview",
            billing_claim(running, trade, "2021-01-12"),
            expected=422,
        )["code"]
        == "gas_billing_interval"
    )
    # One January bill holds the determinations of both bindings.
    read = c.call("gas/bills/read", {"context": running, "tradeId": trade})
    (month,) = read["months"]
    assert (month["month"], month["state"], month["missing"]) == (
        "2021-01-01",
        "ready",
        [],
    ), month
    reviewed = {
        "context": running,
        "tradeId": trade,
        "expectedRevision": 2,
        "month": "2021-01-01",
        "scopePolicy": "gas_trade_month_gross_v1",
    }
    value = c.call("gas/bills/preview", reviewed)
    assert [
        (l["cashSlot"], l["day"], Fraction(l["amount"]))
        for l in value["document"]["lines"]
    ] == [(1, d, amounts[d]) for d in days], value["document"]
    assert Fraction(value["document"]["payTotal"]) == -3360, value["document"]
    bill = c.call(
        "gas/bills/issue",
        {
            "preview": reviewed,
            "operationId": str(uuid4()),
            "previewHash": value["previewHash"],
            "contentDigest": value["contentDigest"],
            "expectedPreviousId": None,
            "evidence": "Synthetic bill across two bindings",
        },
    )
    assert (bill["ordinal"], Fraction(bill["payTotal"])) == (1, -3360), bill
    # A determination of a day on or after an effective day would leave that day's chain with another binding: the
    # amendment names it, ahead of the quantity it was made from.
    early = book(first="2021-01-01", last="2021-01-11")
    early_obligation = rows(early["tradeId"])["rows"][0]["obligationId"]
    record(
        early["tradeId"],
        1,
        early_obligation,
        "2021-01-05",
        "100",
        kind="allocated",
        status="final",
    )
    determine(early["tradeId"], 1, "2021-01-05")
    got = c.call(
        "tickets/amend",
        {
            **amendment(early, stated("2021-01-03", "2021-01-11", "3.1"), "2021-01-03"),
            "context": before,
            "operationId": str(uuid4()),
        },
        expected=422,
    )
    assert got["code"] == "gas_amendment_billed", got
    print(
        "PASS running gas billing across bindings: each day billed under the binding that governs it, at its own price and booked quantity; "
        "one bill over both; a determination on or after an effective day refuses the amendment",
        flush=True,
    )


def billing_claim(context: dict[str, str], trade, day: str):
    """Returns a final daily fixed-cash billing claim for `trade` on `day`.

    Args:
        context: Gas context the claim is read in.
        trade: Trade billed at revision 2.
        day: Gas day billed.

    Returns:
        The billing preview request for cash slot 1, rounded to whole cents.
    """
    return {
        "context": context,
        "tradeId": trade,
        "expectedRevision": 2,
        "cashSlot": 1,
        "day": day,
        "selectionPolicy": "final_allocated_billing_v1",
        "profile": "gas_final_daily_fixed_cash_v1",
        "decimalPlaces": 2,
        "roundingPolicy": "currency_minor_units_to_even_v1",
    }


def valuation_checks(
    c: PreviewClient,
    query: Callable[..., Any],
    manifest: dict[str, Any],
    frame: dict[str, Any],
    context: dict[str, str],
    body: dict[str, Any],
    load: Callable[[dict[str, Any]], Any],
    refresh: Callable[[], Any],
):
    """The in-term demo trade, cut at 20 November and restated on the same terms, at the 6 November close.

    100 a day from September to December is paid at each day's index on the 10th of the next month. Nothing is paid.
    At the close September, October and 1 to 5 November have ended: 8,700 + 9,300 + 1,555 = 19,555 is owed.
    6 to 19 November is 318 + 3*322 + 10*324 = 4,524, and 20 to 30 November is 10*324 + 329 = 3,569.

    Args:
        c: Client signed in to read the trade's ticket and blotter.
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview manifest with the catalog id.
        frame: The 6 November close frame.
        context: Gas context at that frame.
        body: Booking body of the in-term demo trade.
        load: Loads a composition through the administrator and returns its
            trade and instrument ids.
        refresh: Captures a new operating context after the load.

    Raises:
        AssertionError: When a valuation, payment or holding check fails.
    """
    working = {
        "snapshotId": frame["id"],
        "convention": context["convention"],
        "knowledgeMode": "current",
    }
    # A recorded payment, through the native operation, at a business instant.
    from tools.check_booked_side_programs import runtime_query

    def pay(
        body: dict[str, Any],
        refusal: str | None = None,
        at: str = "2026-11-06T21:00:00Z",
    ):
        statement = f"SELECT security.record_gas_cash_payment('{manifest['catalogId']}','{json.dumps({**body, 'operationId': str(uuid4())})}'::jsonb,'{at}');"
        if refusal is None:
            return json.loads(
                runtime_query(query, manifest, statement).splitlines()[-1]
            )
        try:
            runtime_query(query, manifest, statement)
            raise AssertionError("Expected " + refusal)
        except RuntimeError as error:
            assert refusal in str(error), error

    # Each day of the in-term trade is paid as its own occurrence of slot 1, counted from 1 September: 25 November is 85.
    late = {
        "slot": 1,
        "businessKey": "synthetic-late-remittance",
        "paidAt": "2026-11-27T00:00:00Z",
        "currency": "usd",
        "amount": "-290",
        "allocations": [{"occurrence": 85, "amount": "-290"}],
    }

    def restate(draft, day: str):
        draft = deepcopy(draft)
        for side in draft["sides"]:
            for name in ("delivery_from", "cash_start", "floating_start"):
                if name in side["values"]:
                    side["values"][name] = day
        return draft

    loaded = load({**deepcopy(body), "operationId": str(uuid4())})
    trade = loaded["tradeId"]
    old = loaded["instrumentId"]
    refresh()

    def held():
        view = {
            "mode": "trades",
            "bookIds": [],
            "portfolioIds": [],
            "groupBy": [],
            "measures": [],
            "pivotConvention": None,
        }
        found = [
            h
            for h in c.call(
                "trading/blotter",
                {
                    "context": {**working, "convention": "trading_workspace_v1"},
                    "view": view,
                },
            )["holdings"]
            if h["tradeId"] == trade
        ]
        assert all(
            h["measure"] == "gas_lifecycle_value_v1" and h["unavailableReason"] is None
            for h in found
        ), found
        return {
            h["bindingId"]: tuple(
                Fraction(h[name])
                for name in ("presentValue", "unrealized", "realizedUnsettled")
            )
            for h in found
        }

    def cash(binding, revision: int):
        read = c.call(
            "tickets/trade",
            {
                "context": working,
                "tradeId": trade,
                "bindingId": binding,
                "revision": revision,
            },
        )
        assert (
            tuple(
                Fraction(read["measures"][name])
                for name in ("total", "unrealized", "realizedUnsettled")
            )
            == held()[binding]
        ), read["measures"]
        return {
            x["dueAt"][:10]: Fraction(x["amount"])
            for x in read["measures"]["expectedCash"]
        }, read["draft"]

    assert held() == {old: (-19555, 0, -19555)}, held()
    expected, draft = cash(old, 1)
    assert expected == {
        "2026-10-10": -8700,
        "2026-11-10": -9300,
        "2026-12-10": -9648,
        "2027-01-10": -10912,
    }, expected
    # The same terms from 20 November: only the first day of the delivery and of its payment moves.
    restated = deepcopy(draft)
    for side in restated["sides"]:
        for name in ("delivery_from", "cash_start", "floating_start"):
            if name in side["values"]:
                side["values"][name] = "2026-11-20"
    request = {
        "context": working,
        "draft": restated,
        "tradeId": trade,
        "bindingId": old,
        "expectedRevision": 1,
        "definitionRevisionId": body["definitionRevisionId"],
        "reason": "Synthetic restatement from 20 November",
        "policy": RUNNING,
        "effectiveDay": "2026-11-20",
        "operationId": str(uuid4()),
    }
    amended = c.call("tickets/amend", request)
    new = amended["instrumentId"]
    assert amended["revision"] == 2 and new != old, amended
    refresh()
    # Everything owed is the retained binding's; the successor has nothing accrued. Together they are worth what the trade was.
    assert held() == {old: (-19555, 0, -19555), new: (0, 0, 0)}, held()
    assert cash(old, 2)[0] == {
        "2026-10-10": -8700,
        "2026-11-10": -9300,
        "2026-12-10": -1555 - 4524,
    }, cash(old, 2)[0]
    assert cash(new, 2)[0] == {"2026-12-10": -3569, "2027-01-10": -10912}, cash(new, 2)[
        0
    ]
    # The trade named alone is not read as one of its bindings.
    assert (
        c.call(
            "gas/composition/editor",
            {"context": working, "tradeId": trade},
            expected=422,
        )["code"]
        == "gas_binding_required"
    )

    # Each day is paid at its own index, so each binding's schedule shows its own days, delivered ones included.
    def days(binding, revision: int = 2):
        read = c.call(
            "tickets/trade",
            {
                "context": working,
                "tradeId": trade,
                "bindingId": binding,
                "revision": revision,
            },
        )
        assert read["scheduleRefusal"] is None, read["scheduleRefusal"]
        return read, [r["key"] for r in read["schedule"]["rows"] if r["level"] == "day"]

    retained, kept = days(old)
    assert retained["bindings"] == [
        {"instrumentId": old, "coverageFrom": None, "coverageTo": "2026-11-20"},
        {"instrumentId": new, "coverageFrom": "2026-11-20", "coverageTo": None},
    ], retained["bindings"]
    assert (
        kept[0] == body["physicalSides"][0]["deliveryFrom"]
        and kept[-1] == "2026-11-19"
        and retained["schedule"]["deliveredLeaves"] > 0
    ), (kept[0], kept[-1])
    assert abs(
        Fraction(retained["schedule"]["totals"]["gas.quantity"]["value"])
    ) == 100 * len(kept), retained["schedule"]["totals"]["gas.quantity"]
    later = days(new)[1]
    assert later[0] == "2026-11-20" and not set(kept) & set(later), later[0]
    # 25 November is the successor's: even once it has been delivered, the retained binding has no such day to settle.
    pay(
        {**late, "tradeId": trade, "expectedRevision": 2, "bindingId": old},
        "gas_payment_occurrence",
        at="2026-11-27T00:00:00Z",
    )
    assert not retained["actions"]["amend"]["allowed"] and retained["actions"]["amend"][
        "reason"
    ].startswith("This binding keeps earlier terms")
    print(
        "PASS running gas amendment value: the retained binding keeps 19,555 owed and 6,079 of December cash, the successor takes 3,569 and January, and together they are worth what the trade was; "
        "each binding's schedule shows its own days",
        flush=True,
    )

    # One fixed payment of 3.1 for 100 a day from 2 to 11 November, due 10 December, cut at 9 November. At the close
    # 2 to 5 November have ended: 4 x 310 = 1,240 is owed. The retained days are 2 to 8 November, the successor's 9 to 11.
    calendar = body["physicalSides"][0]["calendarPolicy"]["delivery"]["calendar"]
    single = deepcopy(body)
    single.update(profile="fixed_gas_composition_v1", operationId=str(uuid4()))
    single["physicalSides"][0].update(
        deliveryFrom="2026-11-02", deliveryTo="2026-11-12"
    )
    single["cashSides"] = [
        {
            "code": "payment",
            "role": "consideration",
            "share": "1",
            "direction": "pay",
            "source": "gas",
            "stage": "delivery",
            "price": "3.1",
            "tariffCode": None,
            "paymentAt": "2026-12-10T00:00:00Z",
            "calendarPolicy": side_calendar_policy(
                calendar, delivery=True, observation=False, payment=True
            ),
        }
    ]
    loaded = load(single)
    trade = loaded["tradeId"]
    old = loaded["instrumentId"]
    refresh()
    whole = held()[old]
    expected, draft = cash(old, 1)
    assert whole[2] == -1240 and expected == {"2026-12-10": -3100}, (whole, expected)
    restated = deepcopy(draft)
    for side in restated["sides"]:
        for name in ("delivery_from", "cash_start"):
            if name in side["values"]:
                side["values"][name] = "2026-11-09"
    split = c.call(
        "tickets/amend",
        {
            "context": working,
            "draft": restated,
            "tradeId": trade,
            "bindingId": old,
            "expectedRevision": 1,
            "definitionRevisionId": body["definitionRevisionId"],
            "reason": "Synthetic restatement from 9 November",
            "policy": RUNNING,
            "effectiveDay": "2026-11-09",
            "operationId": str(uuid4()),
        },
    )
    refresh()
    parts = held()
    new = split["instrumentId"]
    assert (
        parts[old][2] == -1240
        and parts[new][2] == 0
        and tuple(a + b for a, b in zip(parts[old], parts[new])) == whole
    ), (whole, parts)
    assert cash(old, 2)[0] == {"2026-12-10": -2170} and cash(new, 2)[0] == {
        "2026-12-10": -930
    }, (cash(old, 2)[0], cash(new, 2)[0])
    # The one payment runs from 2 to 11 November, across the cut: its schedule is refused rather than split.
    across = c.call(
        "tickets/trade",
        {"context": working, "tradeId": trade, "bindingId": old, "revision": 2},
    )["scheduleRefusal"]
    assert across["code"] == "schedule_view" and "crosses" in across["message"], across
    # A payment names the binding whose schedule it settles (D475). The successor's occurrence starts on 9 November, so
    # nothing of it has been delivered to pay for; the retained occurrence's 1,240 is owed.
    remittance = {
        "tradeId": trade,
        "expectedRevision": 2,
        "slot": 1,
        "businessKey": "synthetic-running-remittance",
        "paidAt": "2026-11-06T00:00:00Z",
        "currency": "usd",
        "amount": "-1240",
        "allocations": [{"occurrence": 0, "amount": "-1240"}],
    }
    pay(remittance, "gas_payment_binding")
    pay({**remittance, "bindingId": new}, "gas_payment_occurrence")
    recorded = pay({**remittance, "bindingId": old})
    assert (
        recorded["revision"] == 1
        and query(
            f"SELECT instrument_id FROM trading.gas_cash_payments WHERE id='{recorded['paymentId']}';"
        )
        == old
    ), recorded
    refresh()
    settled = held()
    assert settled[old][2] == 0 and settled[new] == parts[new], settled
    print(
        "PASS running gas amendment value of a payment over the cut: the retained days keep 1,240 owed and 2,170 due, the successor 930, and their sum is the whole; its schedule is refused rather than split; a payment names its binding and settles the retained 1,240",
        flush=True,
    )

    # The whole 3,100 is paid. An amendment from 9 November would cut that paid period: it refuses, unless the role may
    # amend behind settlement (D442). The payment then stays with the days its terms keep: the retained binding is
    # overpaid by 930, the successor still owes its 930, and together the trade is worth what it was.
    loaded = load({**single, "operationId": str(uuid4())})
    trade = loaded["tradeId"]
    old = loaded["instrumentId"]
    refresh()
    paid = pay(
        dict(
            remittance,
            tradeId=trade,
            expectedRevision=1,
            businessKey="synthetic-paid-period",
            amount="-3100",
            allocations=[{"occurrence": 0, "amount": "-3100"}],
        )
    )
    whole = held()[old]
    request = {
        "context": working,
        "draft": restate(cash(old, 1)[1], "2026-11-09"),
        "tradeId": trade,
        "bindingId": old,
        "expectedRevision": 1,
        "definitionRevisionId": body["definitionRevisionId"],
        "reason": "Synthetic restatement over a paid period",
        "policy": RUNNING,
        "effectiveDay": "2026-11-09",
    }
    grant = "INSERT INTO security.role_permissions SELECT id,'AmendBehindSettlement' FROM security.roles WHERE code='trader' ON CONFLICT DO NOTHING;"
    revoke = "DELETE FROM security.role_permissions WHERE permission='AmendBehindSettlement' AND role_id=(SELECT id FROM security.roles WHERE code='trader');"
    assert (
        c.call("tickets/amend", {**request, "operationId": str(uuid4())}, expected=422)[
            "code"
        ]
        == "gas_amendment_payment_period"
    )
    query(grant)
    try:
        amended = c.call("tickets/amend", {**request, "operationId": str(uuid4())})
    finally:
        query(revoke)
    refresh()
    parts = held()
    new = amended["instrumentId"]
    assert (
        amended["revision"] == 2
        and tuple(a + b for a, b in zip(parts[old], parts[new])) == whole
    ), (whole, parts)
    assert cash(new, 2)[0] == {"2026-12-10": -930}, cash(new, 2)[0]
    assert (
        query(
            f"SELECT trade_revision||':'||instrument_id FROM trading.gas_cash_payments WHERE id='{paid['paymentId']}';"
        )
        == f"1:{old}"
    )
    # Recorded again under the amended revision, the same payment is the same fact.
    again = pay(
        dict(
            remittance,
            tradeId=trade,
            expectedRevision=2,
            bindingId=old,
            businessKey="synthetic-paid-period",
            amount="-3100",
            allocations=[{"occurrence": 0, "amount": "-3100"}],
        )
    )
    assert (again["paymentId"], again["revision"]) == (paid["paymentId"], 1), again

    # A payment that settles only days on or after the effective day would settle nothing the trade still holds: the
    # amendment refuses for everyone. Here 25 November is paid, recorded at a later business time than the amendment.
    loaded = load({**deepcopy(body), "operationId": str(uuid4())})
    trade = loaded["tradeId"]
    old = loaded["instrumentId"]
    refresh()
    pay({**late, "tradeId": trade, "expectedRevision": 1}, at="2026-11-27T00:00:00Z")
    query(grant)
    try:
        refused = c.call(
            "tickets/amend",
            {
                "context": working,
                "draft": restate(cash(old, 1)[1], "2026-11-20"),
                "tradeId": trade,
                "bindingId": old,
                "expectedRevision": 1,
                "definitionRevisionId": body["definitionRevisionId"],
                "reason": "Synthetic restatement before a paid day",
                "policy": RUNNING,
                "effectiveDay": "2026-11-20",
                "operationId": str(uuid4()),
            },
            expected=422,
        )
    finally:
        query(revoke)
    assert refused["code"] == "gas_amendment_paid", refused
    print(
        "PASS running gas amendment over a recorded payment: a paid period refuses by name unless behind settlement, the payment stays with its days "
        "and the cash beyond them is never moved; a payment of only later days refuses for everyone",
        flush=True,
    )


def gap_checks(
    c: PreviewClient,
    query: Callable[..., Any],
    manifest: dict[str, Any],
    terms: dict[str, Any],
    book: Callable[..., Any],
    rows: Callable[..., Any],
    amendment: Callable[..., dict[str, Any]],
    amend: Callable[[dict[str, Any]], Any],
    stated: Callable[..., Any],
    refused: Callable[..., None],
    running: dict[str, str],
    before: dict[str, str],
):
    """The remaining paths of operations across a running amendment (D481).

    A statement on or after the effective day, facility adoptions and route allocation plans, a route allocation on a
    kept binding, and a nomination batch for a carried account.

    Args:
        c: Client signed in as the trader.
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview manifest with the catalog, tenant and workspace ids.
        terms: Booking terms of the running trade.
        book: Books the running trade's terms over the given delivery days.
        rows: Reads a trade's operational quantity rows, optionally for one binding.
        amendment: Builds a running amendment request from an effective day.
        amend: Submits an amendment request and returns its outcome.
        stated: Builds the ticket draft whose delivery and payment run over the
            given days.
        refused: Submits an amendment and asserts its refusal code.
        running: Gas context in mid-January, once delivery has started.
        before: Gas context before delivery starts.
    """
    from tools.check_booked_side_programs import runtime_query

    catalog_id = manifest["catalogId"]
    # The trader operates gas deliveries and services for this hour, as in the operations checks.
    principal = query(
        "SELECT principal_id FROM security.identity_bindings WHERE issuer='https://preview.invalid' AND subject='trader';"
    )
    for role in ["gas_operator", "gas_service_admin"]:
        query(
            f"INSERT INTO security.role_grants SELECT '{uuid4()}','{principal}',r.id,'{manifest['tenantId']}','{manifest['workspaceId']}',clock_timestamp()-interval '1 day',clock_timestamp()+interval '1 hour',false "
            f"FROM security.roles r WHERE r.code='{role}' AND NOT EXISTS(SELECT 1 FROM security.role_grants g WHERE(g.principal_id,g.role_id)=('{principal}',r.id) AND NOT g.revoked AND g.granted_to>clock_timestamp()+interval '30 minutes');"
        )

    def request(
        trade, revision: int, kind: str, details: dict[str, Any], day: str, binding=None
    ):
        return dict(
            context=running,
            tradeId=trade,
            expectedRevision=revision,
            day=day,
            kind=kind,
            details=details,
            **({"bindingId": binding} if binding else {}),
        )

    def command(p: dict[str, Any]):
        return {
            "preview": p,
            "operationId": str(uuid4()),
            "previewHash": c.call("gas/operations/preview", p)["previewHash"],
        }

    def write(p: dict[str, Any]):
        return c.call(
            "gas/operations/configure"
            if p["kind"] == "service"
            else "gas/operations/record",
            command(p),
        )

    def service(
        trade,
        revision: int,
        anchor,
        ref: str,
        day: str,
        binding=None,
        valid: tuple[str, str] = ("2021-01-01", "2021-04-01"),
    ):
        return request(
            trade,
            revision,
            "service",
            {
                "obligationId": anchor,
                "holderRole": "legal_entity",
                "externalReference": ref,
                "expectedPreviousId": None,
                "validFrom": valid[0],
                "validTo": valid[1],
                "active": True,
                "statementPolicy": "final_statement_balance_v1",
                "termsReference": "Synthetic manual service agreement",
                "evidence": "Synthetic reviewed service scope",
            },
            day,
            binding,
        )

    def account(trade, day: str, ref: str, binding=None):
        state = c.call(
            "gas/operations/read",
            dict(
                context=running,
                tradeId=trade,
                day=day,
                **({"bindingId": binding} if binding else {}),
            ),
        )["state"]
        return next(a for a in state["accounts"] if a["external_reference"] == ref)

    # A balance statement is for a gas day that has ended when it is recorded, and an amendment takes effect from a day that
    # has not started at its valuation. Both meet only when the amendment is valued before the statement was recorded: here
    # at the booking frame, with a statement recorded in January.
    saved = book()
    trade = saved["tradeId"]
    old = saved["instrumentId"]
    first = rows(trade)["rows"][0]["obligationId"]
    write(service(trade, 1, first, "synthetic-gap-statement", "2021-01-10"))
    held = account(trade, "2021-01-10", "synthetic-gap-statement")
    write(
        request(
            trade,
            1,
            "statement",
            {
                "accountId": held["id"],
                "serviceVersionId": held["version_id"],
                "externalReference": "synthetic-gap-statement-day",
                "expectedPreviousId": None,
                "balance": "-20",
                "status": "final",
                "reportedAt": "2021-01-12T00:00:00Z",
                "includedMovementId": None,
                "evidence": "Synthetic signed operator statement",
            },
            "2021-01-10",
        )
    )

    def backdated(effective: str):
        return {
            **amendment(saved, stated(effective, "2021-03-01", "3.1"), effective),
            "context": before,
        }

    refused(backdated("2021-01-10"), "gas_amendment_operations")
    # A statement before the effective day stays with the binding that keeps its day.
    kept = amend(backdated("2021-01-11"))
    assert (
        kept["revision"] == 2
        and account(trade, "2021-01-10", "synthetic-gap-statement", old)[
            "obligation_id"
        ]
        == first
    )
    print(
        "PASS a statement across an amendment: one on or after the effective day refuses an amendment valued before it was recorded, by name; "
        "one before it stays with the kept binding",
        flush=True,
    )

    # An adopted facility plan that allocates a day on or after the effective day refuses the amendment, even once a later
    # plan has withdrawn the trade; retracting the adoption lifts it. An adopted plan on an earlier day does not refuse it.
    # A facility ledger is one facility's gas day, shared by every trade, so each case takes a day of its own.
    query(
        "INSERT INTO security.role_permissions SELECT id,p FROM security.roles CROSS JOIN unnest(ARRAY['ReadFacilityQuantities','RecordFacilityQuantities'])p "
        "WHERE code='trader' ON CONFLICT DO NOTHING;"
    )

    def facility(body: dict[str, Any], at: str = "2021-02-12T08:00:00Z"):
        payload = json.dumps(body).replace("'", "''")
        return json.loads(
            runtime_query(
                query,
                manifest,
                f"SELECT security.resolve_operation_context('{catalog_id}','{at[:10]}',NULL);"
                f"SELECT security.record_facility_quantity_command('{catalog_id}','{uuid4()}','{payload}'::jsonb,'{at}')::text;",
            ).splitlines()[-1]
        )

    def adopted_plan(trade, obligation, day: str):
        ledger = facility(
            {
                "kind": "create",
                "obligationId": obligation,
                "day": day,
                "facility": "synthetic_gas_point_a",
            }
        )["ledgerId"]
        source = facility(
            {
                "kind": "source",
                "ledgerId": ledger,
                "expectedPreviousId": None,
                "quantity": "100",
                "evidence": "Synthetic facility statement",
            }
        )["revisionId"]
        plan = facility(
            {
                "kind": "allocate",
                "ledgerId": ledger,
                "expectedPreviousId": None,
                "sourceRevisionId": source,
                "evidence": "Synthetic allocation statement",
                "allocations": [
                    {"obligationId": obligation, "tradeRevision": 1, "quantity": "100"}
                ],
            }
        )["revisionId"]
        adoption = facility(
            {
                "kind": "adopt",
                "ledgerId": ledger,
                "expectedPreviousId": None,
                "planRevisionId": plan,
                "sourceRevisionId": source,
                "evidence": "Synthetic accepted final allocation",
            }
        )["adoptionId"]
        return ledger, source, plan, adoption

    adopting = book()
    adopting_trade = adopting["tradeId"]
    adopting_first = rows(adopting_trade)["rows"][0]["obligationId"]
    ledger, source, plan, adoption = adopted_plan(
        adopting_trade, adopting_first, "2021-02-08"
    )
    facility(
        {
            "kind": "allocate",
            "ledgerId": ledger,
            "expectedPreviousId": plan,
            "sourceRevisionId": source,
            "evidence": "Synthetic withdrawn allocation statement",
            "allocations": [],
        }
    )["revisionId"]
    refused(
        amendment(adopting, stated("2021-02-01", "2021-03-01", "3.1"), "2021-02-01"),
        "gas_amendment_planned",
    )
    facility(
        {
            "kind": "retract_adoption",
            "ledgerId": ledger,
            "expectedPreviousId": adoption,
            "planRevisionId": plan,
            "sourceRevisionId": source,
            "evidence": "Synthetic retracted final allocation",
        }
    )
    assert (
        amend(
            amendment(adopting, stated("2021-02-01", "2021-03-01", "3.1"), "2021-02-01")
        )["revision"]
        == 2
    )
    earlier = book()
    earlier_trade = earlier["tradeId"]
    earlier_first = rows(earlier_trade)["rows"][0]["obligationId"]
    adopted_plan(earlier_trade, earlier_first, "2021-02-07")
    assert (
        amend(
            amendment(earlier, stated("2021-02-08", "2021-03-01", "3.1"), "2021-02-08")
        )["revision"]
        == 2
    )
    print(
        "PASS facility adoptions across an amendment: an adopted plan on or after the effective day refuses it by name though a later plan withdrew the trade, "
        "a retracted adoption does not, and one on an earlier day stays",
        flush=True,
    )

    # Route allocations: a whole-day native route over synthetic capacity for each day used, as the delivery workbench checks
    # build it, and the workbench API to allocate a trade's obligation-day to its receipt node.
    from tools.gas_transport_route_fixture import RouteFixture, identity

    f = RouteFixture.__new__(RouteFixture)
    f.query, f.manifest, f.catalog, f.book = (
        query,
        manifest,
        catalog_id,
        terms["bookId"],
    )
    f.context_operation = "security.resolve_operation_context"
    f.at, f.effective = "2020-12-19T23:59:59.999999Z", "2020-12-19T16:00:00Z"

    def route_on(day: str):
        start = f"{day}T00:00:00Z"
        end = (datetime.fromisoformat(day) + timedelta(days=1)).strftime(
            "%Y-%m-%dT00:00:00Z"
        )
        definition = f.definition("synthetic_gap_capacity_" + day)
        limit = dict(**{"from": start}, through=end, maximumPerHour="100")
        path = next(
            p
            for p in definition["paths"]
            if p["receiptPoint"] == "synthetic_gas_point_a"
        )
        path["limits"] = [dict(limit)]
        definition.update(
            **{"from": start},
            through=end,
            agreement=[dict(limit)],
            paths=[path],
            receipts=[{"point": "synthetic_gas_point_a", "limits": [dict(limit)]}],
            deliveries=[{"point": "synthetic_gas_point_b", "limits": [dict(limit)]}],
        )
        f.record(definition)
        facts = f.read(definition["entitlementId"])
        operation = str(uuid4())
        claim = {
            "claimId": identity("gas_transport_claim_v1", operation),
            "pathId": path["pathId"],
            "receiptFrom": start,
            "receiptTo": end,
            "receiptQuantity": "100",
            "deliveryFrom": start,
            "deliveryTo": end,
            "deliveryQuantity": "100",
        }
        f.record(
            {
                "kind": "plan",
                "entitlementId": definition["entitlementId"],
                "expectedStateVersion": facts["stateVersion"],
                "expectedPreviousId": None,
                "businessKey": "synthetic_complete_daily_source",
                "versionId": facts["version"]["id"],
                "admissionPolicy": "complete_feasible_replacement_v1",
                "evidence": "Synthetic daily native capacity claim",
                "claims": [claim],
            },
            f.capacity_witness(facts, [claim]),
            operation=operation,
        )
        route = identity("gas_transport_route_v1:synthetic_gap_route_" + day, f.book)
        nodes = [
            {
                "nodeKey": key,
                "nodeId": identity("gas_transport_route_node_v1:" + key, route),
                "role": role,
                "pipeline": "test_pipeline_a",
                "zone": "synthetic_gas_zone_" + key,
                "point": "synthetic_gas_point_" + key,
            }
            for key, role in [
                ("a", "external_receipt_v1"),
                ("b", "external_delivery_v1"),
            ]
        ]
        f.route_record(
            dict(
                kind="define",
                routeId=route,
                expectedStateVersion=0,
                expectedPreviousId=None,
                businessKey="synthetic_gap_route_" + day,
                bookId=f.book,
                **{
                    k: v
                    for k, v in trade_booking().items()
                    if k.startswith("legalEntity")
                },
                referenceCatalogId=manifest["referenceCatalogId"],
                referenceRevisionId=manifest["referenceRevisionId"],
                product="test_gas",
                quantity="test_gas_quantity",
                implementation="gas_transport_chosen_uniform_route_v1",
                fractionBasis="fuel_and_loss_each_fraction_of_gross_receipt_v1",
                flowShape="one_explicit_uniform_receipt_and_delivery_per_segment_v1",
                transitLaw="fixed_nonnegative_elapsed_microseconds_v1",
                nodeBalanceLaw="simultaneous_inflow_equals_outflow_no_storage_v1",
                junctionPolicy="same_exact_pipeline_point_handoff_v1",
                membershipPolicy="whole_capacity_plan_stream_exclusive_v1",
                nodes=sorted(nodes, key=lambda n: n["nodeId"]),
                segments=[
                    {
                        "segmentKey": "ab",
                        "segmentId": identity(
                            "gas_transport_route_segment_v1:ab", route
                        ),
                        "entitlementId": definition["entitlementId"],
                        "pathId": path["pathId"],
                        "fromNodeKey": "a",
                        "toNodeKey": "b",
                        "fromNodeId": nodes[0]["nodeId"],
                        "toNodeId": nodes[1]["nodeId"],
                        "fuelFraction": {"n": "0", "d": "1"},
                        "lossFraction": {"n": "0", "d": "1"},
                        "transitMicroseconds": "0",
                    }
                ],
                evidence="Synthetic direct daily route",
            )
        )
        facts = f.route_read(route)
        selection = f.route_plan(facts)
        operation = str(uuid4())
        f.route_record(
            selection, f.route_witness(facts, selection, operation), operation=operation
        )
        facts = f.route_read(route)
        return {
            "routeId": route,
            "routePlanId": facts["plans"][0]["id"],
            "routeStateVersion": facts["stateVersion"],
            "receiptNode": nodes[0]["nodeId"],
            "allocationPlanId": None,
        }

    gas = "delivery/workbench/gas-transport"
    business = {
        "effectiveOn": "2021-01-15",
        "knowledgeMode": "current",
        "retained": None,
        "convention": "facility_business_date_end_utc_v1",
    }

    def allocate(
        route: dict[str, str | None],
        targets: list[tuple],
        kind: str = "allocate",
        expected: int | tuple[int, int] = 200,
        on: str = "2021-01-15",
    ):
        context = {**business, "effectiveOn": on}
        owner = c.call(
            gas + "/read", {"context": context, "scopeId": route["routeId"]}
        )["ownerId"]
        body = {
            "context": context,
            "ownerId": owner,
            "operationId": str(uuid4()),
            "effectiveAt": on + "T08:00:00Z",
            "command": {
                "kind": kind,
                "scopeId": route["routeId"],
                "routePlanId": route["routePlanId"],
                "expectedPreviousId": route["allocationPlanId"],
                "expectedRouteStateVersion": route["routeStateVersion"],
                "policy": "exact_terminal_native_interval_v1",
                "allocations": []
                if kind == "release"
                else [
                    {
                        "nodeId": route["receiptNode"],
                        "obligationId": o,
                        "tradeRevision": r,
                        "day": d,
                        "quantity": "100",
                    }
                    for o, r, d in targets
                ],
                "evidence": "Synthetic exact whole-day terminal allocation",
            },
        }
        if expected != 200:
            # A refused review is refused alike when it is recorded.
            reviewed = c.call(gas + "/preview", body, expected=expected)
            assert (
                c.call(gas + "/record", body, expected=expected)["code"]
                == reviewed["code"]
            ), reviewed
            return reviewed
        c.call(gas + "/preview", body)
        recorded = c.call(gas + "/record", body)
        route["allocationPlanId"] = recorded["outcome"]["allocationPlanId"]
        return recorded

    routed = book()
    routed_trade = routed["tradeId"]
    routed_old = routed["instrumentId"]
    routed_first = rows(routed_trade)["rows"][0]["obligationId"]
    # Its service account runs past the effective day, so the amendment carries it.
    write(
        service(
            routed_trade, 1, routed_first, "synthetic-gap-route-service", "2021-01-20"
        )
    )
    january, february = route_on("2021-01-20"), route_on("2021-02-05")
    # A route allocation plan on or after the effective day refuses the amendment until it is released; one before it stays.
    allocate(january, [(routed_first, 1, "2021-01-20")])
    allocate(february, [(routed_first, 1, "2021-02-05")])
    refused(
        amendment(routed, stated("2021-02-01", "2021-03-01", "3.1"), "2021-02-01"),
        "gas_amendment_planned",
    )
    allocate(february, [], kind="release")
    routed_new = amend(
        amendment(routed, stated("2021-02-01", "2021-03-01", "3.1"), "2021-02-01")
    )["instrumentId"]
    routed_successor = rows(routed_trade, binding=routed_new)["rows"][0]["obligationId"]
    print(
        "PASS route allocation plans across an amendment: a current plan on or after the effective day refuses it by name, a released one does not, "
        "and one on an earlier day stays",
        flush=True,
    )

    # A kept binding's day is allocated through the route under the latest revision, on the kept obligation; the day the
    # kept binding no longer governs is allocated only to the successor's obligation.
    allocate(january, [(routed_first, 2, "2021-01-20")])
    misplaced = allocate(
        february, [(routed_first, 2, "2021-02-05")], expected=(409, 422)
    )
    assert misplaced["code"] == "delivery_workbench_target", misplaced
    allocate(february, [(routed_successor, 2, "2021-02-05")])

    def offered(route: dict[str, str | None]):
        return c.call(
            gas + "/read", {"context": business, "scopeId": route["routeId"]}
        )["nominationBatch"]

    held = account(
        routed_trade, "2021-01-20", "synthetic-gap-route-service", routed_old
    )
    for route, obligation, day in [
        (january, routed_first, "2021-01-20"),
        (february, routed_successor, "2021-02-05"),
    ]:
        entries = offered(route)["entries"]
        assert [
            (
                e["obligationId"],
                e["day"],
                e["expectedRevision"],
                [a["id"] for a in e["accounts"]],
            )
            for e in entries
        ] == [(obligation, day, 2, [held["id"]])], entries
    print(
        "PASS a route allocation on a kept binding: its day is allocated under the latest revision to the kept obligation, the day it no longer governs "
        "refuses by name, and each allocation offers the carried account for its nominations",
        flush=True,
    )

    # A nomination batch names, for each allocated day, the account that acts on that day's obligation: the carried account
    # on the kept obligation before the effective day and on the successor's from it. An account opened on the kept binding
    # after the amendment does not act on the successor's day.
    write(
        service(
            routed_trade,
            2,
            routed_first,
            "synthetic-gap-route-kept",
            "2021-01-20",
            routed_old,
            valid=("2021-01-01", "2021-02-01"),
        )
    )
    kept_only = account(
        routed_trade, "2021-01-20", "synthetic-gap-route-kept", routed_old
    )

    def batch(
        route: dict[str, str | None],
        obligation,
        day: str,
        chosen: dict[str, Any],
        ref: str,
        expected: int | tuple[int, int] = 200,
    ):
        owner = c.call(
            gas + "/read", {"context": business, "scopeId": route["routeId"]}
        )["ownerId"]
        body = {
            "operationId": str(uuid4()),
            "ownerId": owner,
            "input": {
                "context": running,
                "allocationPlanId": route["allocationPlanId"],
                "profile": "complete_allocation_nomination_batch_v1",
                "entries": [
                    {
                        "obligationId": obligation,
                        "tradeId": routed_trade,
                        "expectedRevision": 2,
                        "day": day,
                        "details": {
                            "accountId": chosen["id"],
                            "serviceVersionId": chosen["version_id"],
                            "externalReference": ref,
                            "expectedPreviousId": None,
                            "quantity": "100",
                            "submittedAt": "2020-12-31T12:00:00Z",
                            "channel": "portal",
                            "reason": "Synthetic manually submitted request",
                            "evidence": "Synthetic reviewed operator submission",
                        },
                    }
                ],
            },
        }
        reviewed = c.call(gas + "/nominations/preview", body, expected=expected)
        if expected != 200:
            return reviewed
        return c.call(
            gas + "/nominations/record",
            {**body, "previewHash": reviewed["previewHash"]},
        )

    # Its terms end with the kept binding, so it has no terms for the successor's day.
    mixed = batch(
        february,
        routed_successor,
        "2021-02-05",
        kept_only,
        "synthetic-gap-batch-mixed",
        expected=(409, 422),
    )
    assert mixed["code"] == "gas_operations_service", mixed
    # An account whose terms cover the day but that acts on another trade's obligation is not the allocated day's account.
    elsewhere = book()
    elsewhere_first = rows(elsewhere["tradeId"])["rows"][0]["obligationId"]
    write(
        service(
            elsewhere["tradeId"],
            1,
            elsewhere_first,
            "synthetic-gap-route-elsewhere",
            "2021-02-05",
        )
    )
    foreign = account(
        elsewhere["tradeId"], "2021-02-05", "synthetic-gap-route-elsewhere"
    )
    crossed = batch(
        february,
        routed_successor,
        "2021-02-05",
        foreign,
        "synthetic-gap-batch-crossed",
        expected=(409, 422),
    )
    assert crossed["code"] == "gas_quantity_binding", crossed
    batch(january, routed_first, "2021-01-20", held, "synthetic-gap-batch-kept")
    batch(
        february, routed_successor, "2021-02-05", held, "synthetic-gap-batch-successor"
    )

    def kind(binding, day: str):
        return next(
            r for r in rows(routed_trade, binding=binding)["rows"] if r["day"] == day
        )["kind"]

    assert (
        kind(routed_old, "2021-01-20") == "nominated"
        and kind(routed_new, "2021-02-05") == "nominated"
    )
    requested = json.loads(
        query(
            "SELECT jsonb_agg(jsonb_build_array(n.external_reference,m.obligation_id::text,n.account_id::text) ORDER BY n.external_reference)::text "
            "FROM trading.delivery_nomination_batch_members m JOIN trading.gas_nomination_requests n ON(n.catalog_id,n.id)=(m.catalog_id,m.nomination_id) "
            "WHERE n.external_reference LIKE 'synthetic-gap-batch-%';"
        )
    )
    assert requested == [
        ["synthetic-gap-batch-kept", routed_first, held["id"]],
        ["synthetic-gap-batch-successor", routed_successor, held["id"]],
    ], requested
    print(
        "PASS a nomination batch for a carried account: the same account nominates the kept obligation before the effective day and the successor from it, "
        "and an account with no terms for the day, or acting on another trade, refuses by name",
        flush=True,
    )

    # A route's allocation choices are those its read can see. A trade booked after a knowledge view, at the route's point on
    # a day its claims carry, is offered in the current view and is unknown to the earlier one, whose choices are unchanged.
    from tools.check_booked_side_programs import capture_context

    def knowing(day: str = "2021-01-15"):
        return (
            f"SELECT security.use_market_context('{catalog_id}','{capture_context(query, manifest, day)}');"
            f"SELECT security.use_trading_context('{catalog_id}','{day}T23:59:59.999999Z');"
        )

    view = knowing()

    def choices(view: str, route: dict[str, str | None] = january):
        return json.loads(
            runtime_query(
                query,
                manifest,
                view
                + f"SELECT security.delivery_route_allocation_choices('{catalog_id}','{route['routeId']}')::text;",
            ).splitlines()[-1]
        )

    known = choices(view)
    assert any(r["obligationId"] == routed_first for r in known), known
    unseen = book()["tradeId"]
    assert any(
        r["tradeId"] == unseen and r["day"] == "2021-01-20" for r in choices(knowing())
    )
    assert choices(view) == known
    print(
        "PASS route allocation choices follow their read's knowledge: a trade booked after a view is offered in the current view, and the earlier "
        "view offers what it offered before",
        flush=True,
    )

    # A trade valued after a business day is in neither that day's read nor an allocation recorded on it, though its booking
    # is known. A route day in February is read and allocated on 1 January, with one trade booked at the December frame and
    # one at the 15 January frame at its receipt point. A valuation input the reader cannot see, or a definition not in effect
    # on the day, cannot be produced for one trade alone here: every gas trade is booked on the one declared gas bundle, whose
    # inputs are known before any trade on it, and the route's own source is refused on a day the bundle does not cover.
    late_route = route_on("2021-02-10")

    def obligation(trade: str):
        return next(
            r["obligationId"] for r in rows(trade)["rows"] if r["day"] == "2021-02-10"
        )

    def shown(on: str):
        return json.dumps(
            c.call(
                gas + "/read",
                {
                    "context": {**business, "effectiveOn": on},
                    "scopeId": late_route["routeId"],
                },
            )
        )

    seen = book("2021-02-09", "2021-02-12")["tradeId"]
    seen_obligation = obligation(seen)
    offered = choices(knowing("2021-01-01"), late_route)
    assert [r["obligationId"] for r in offered if r["tradeId"] == seen] == [
        seen_obligation
    ], offered
    late = book("2021-02-09", "2021-02-12", running)["tradeId"]
    late_obligation = obligation(late)
    current = [r for r in choices(knowing(), late_route) if r["tradeId"] == late]
    assert [r["obligationId"] for r in current] == [late_obligation], current
    assert choices(knowing("2021-01-01"), late_route) == offered
    # The workbench read names the trade from the day it is valued and not before.
    assert current[0]["tradeReference"] in shown("2021-01-15")
    assert not any(
        value in shown("2021-01-01")
        for value in (late, late_obligation, current[0]["tradeReference"])
    ) and seen_obligation in shown("2021-01-01")
    print(
        "PASS route allocation choices follow their read's business day: a trade valued after it is not offered or named, and the trades valued "
        "before are offered as they were",
        flush=True,
    )

    # Naming that trade's obligation in an allocation on 1 January refuses by name. Allocating a trade valued before is
    # recorded with it at the node, and the choices the service reads again after the write do not roll it back.
    named = allocate(
        late_route,
        [(late_obligation, 1, "2021-02-10")],
        on="2021-01-01",
        expected=(409, 422),
    )
    assert named["code"] == "gas_quantity_trade", named
    recorded = allocate(
        late_route, [(seen_obligation, 1, "2021-02-10")], on="2021-01-01"
    )
    assert recorded["outcome"]["changed"] and not recorded["acknowledgement"], recorded
    after = json.loads(shown("2021-01-01"))
    assert [p["id"] for p in after["facts"]["plans"]] == [
        late_route["allocationPlanId"]
    ], after["facts"]["plans"]
    assert late_obligation not in json.dumps(after)
    print(
        "PASS route allocations by business day: naming a trade valued after the day refuses by name, and an allocation of a trade valued before "
        "is recorded beside it",
        flush=True,
    )
