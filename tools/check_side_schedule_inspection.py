"""Exact authorized schedule pages and retained calculation evidence."""

from __future__ import annotations

from collections.abc import Callable
from copy import deepcopy
from fractions import Fraction
from typing import Any
from uuid import uuid4

from tools.preview_client import PreviewClient, initial_frame


def check_ppa(client: PreviewClient, frame, trade, binding, native_rows: list):
    """Checks PPA schedule windows, pages, detail and totals match native rows.

    Args:
        client: Signed-in preview client.
        frame: Frame id of the position.
        trade: PPA trade id.
        binding: PPA binding id.
        native_rows: Native schedule rows the inspected pages must match.
    """
    position = {
        "context": {
            "snapshotId": frame,
            "convention": "trading_workspace_v1",
            "knowledgeMode": "current",
        },
        "tradeId": trade,
        "bindingId": binding,
        "revision": 1,
        "instrumentType": "ppa",
    }
    request = {
        "position": position,
        "sideSlot": None,
        "contribution": None,
        "offset": 0,
        "limit": 7,
    }
    directory = client.call("trading/side-schedules", request)
    assert len(directory["sides"]) == 2 and all(
        s["windows"] == [{"id": "2031-11-01", "label": "Nov 2031"}]
        for s in directory["sides"]
    )
    position["context"].update(
        knowledgeMode="retained", contextId=directory["contextId"]
    )
    side = directory["sides"][0]
    selected = {**request, "sideSlot": side["slot"], "window": "2031-11-01"}
    pages = [
        client.call("trading/side-schedules", {**selected, "offset": n})
        for n in (0, 7, 14, 21)
    ]
    assert all(
        p["contextId"] == directory["contextId"]
        and p["window"] == "2031-11-01"
        and p["page"]["total"] == 25
        for p in pages
    )
    inspected = [r for p in pages for r in p["page"]["rows"]]
    assert [r["start"] for r in inspected] == [
        r["interval"]["start"] for r in native_rows
    ]
    assert [Fraction(r["amount"]) for r in inspected] == [
        Fraction(fraction_text(r["amount"])) for r in native_rows
    ]
    check_pivot(client, position, side["slot"], inspected)
    detail = client.call(
        "trading/side-schedules",
        {**selected, "contribution": inspected[0]["key"], "limit": 128},
    )["page"]
    assert detail["valueBasis"] == "unit_side_v1" and any(
        r["operation"] == "price_component" for r in detail["rows"]
    )
    totalled = client.call(
        "trading/side-schedules", {**selected, "limit": 1, "totals": True}
    )["page"]
    assert len(totalled["rows"]) == 1 and "totals" not in pages[0]["page"]
    check_totals(totalled["totals"], inspected)
    client.call(
        "trading/side-schedules",
        {**selected, "contribution": inspected[0]["key"], "totals": True},
        expected=422,
    )
    client.call("trading/side-schedules", {**selected, "window": None}, expected=422)
    client.call(
        "trading/side-schedules", {**selected, "window": "2031-12-01"}, expected=422
    )
    client.call("profile", {"profile": "viewer"})
    client.call("trading/side-schedules", selected, expected=403)
    client.call(
        "trading/side-schedules/pivot",
        {
            "position": position,
            "sideSlot": side["slot"],
            "pivot": {
                "convention": "schedule_row_totals_v1",
                "groupBy": ["side"],
                "measures": ["rowCount"],
            },
        },
        expected=403,
    )
    client.call("profile", {"profile": "trader"})
    print(
        "PASS shared PPA inspection: native DST rows, bounded windows, exact retained context, calculation and current authority",
        flush=True,
    )


def check_pivot(client: PreviewClient, position: dict[str, Any], slot: int, rows: list):
    """Checks Side pivot groups sum the inspected rows and refuse a price measure.

    Args:
        client: Signed-in preview client.
        position: Position whose Side schedule is pivoted.
        slot: Side slot to pivot.
        rows: Inspected schedule rows the groups must sum.
    """
    spec = {
        "convention": "schedule_row_totals_v1",
        "groupBy": ["side"],
        "measures": ["quantity", "amount", "presentValue", "rowCount"],
    }
    body = {"position": position, "sideSlot": slot, "pivot": spec}
    result = client.call("trading/side-schedules/pivot", body)
    pivot = result["pivot"]
    assert pivot["spec"] == spec and pivot["rows"] == len(rows)
    for group in pivot["groups"]:
        expected = [
            r
            for r in rows
            if r["kind"] == group["kind"]
            and r.get("quantitySpecification") == group["quantitySpecification"]
            and r.get("currency") == group["currency"]
        ]
        assert group["rows"] == len(expected) and Fraction(
            group["values"]["rowCount"]["value"]
        ) == len(expected)
        for field in ["quantity", "amount", "presentValue"]:
            values = group["values"][field]
            if any(r.get(field) is None for r in expected):
                assert values["value"] is None and values["reason"]
            else:
                assert (
                    Fraction(values["value"])
                    == sum(Fraction(r[field]) for r in expected)
                    and values["reason"] is None
                )
    client.call(
        "trading/side-schedules/pivot",
        {**body, "pivot": {**spec, "measures": ["price"]}},
        expected=422,
    )
    print(
        "PASS schedule pivot: complete native values, exact row counts, missing measures and retained context",
        flush=True,
    )


def check_totals(totals: dict[str, Any], rows: list):
    """A page's totals are the exact sums of every row of its Side or window, by row kind, and present value over all rows.

    Args:
        totals: Totals reported for a page.
        rows: Every row of its Side or window.
    """
    assert totals["rows"] == len(rows)
    assert (
        Fraction(totals["presentValue"])
        == sum(Fraction(r["presentValue"]) for r in rows)
        and totals["presentValueReason"] is None
        and totals["currencyLabel"]
    )
    kinds = list(dict.fromkeys(r["kind"] for r in rows))
    assert [k["kind"] for k in totals["kinds"]] == kinds
    for total in totals["kinds"]:
        mine = [r for r in rows if r["kind"] == total["kind"]]
        assert (
            total["rows"] == len(mine)
            and Fraction(total["amount"]) == sum(Fraction(r["amount"]) for r in mine)
            and total["currencyLabel"]
        )
        assert (
            Fraction(total["quantity"]) == sum(Fraction(r["quantity"]) for r in mine)
            and total["quantityLabel"]
        )


def fraction_text(value: dict[str, Any]):
    """Returns a fraction value as `numerator/denominator` text.

    Args:
        value: Fraction as text or as a numerator and denominator mapping.

    Returns:
        The fraction text; text input is returned unchanged.
    """
    return (
        str(value)
        if isinstance(value, str)
        else str(value["numerator"]) + "/" + str(value["denominator"])
    )


def check_swap(
    client: PreviewClient,
    frame: dict[str, Any],
    saved: dict[str, Any],
    instrument_type: str = "financial_swap",
):
    """Checks each swap Side's schedule PV matches the native valuation.

    Args:
        client: Signed-in preview client.
        frame: Frame of the position.
        saved: Booking receipt of the swap.
        instrument_type: Instrument type of the position.
    """
    position = {
        "context": {
            "snapshotId": frame["id"],
            "convention": "trading_workspace_v1",
            "knowledgeMode": "current",
        },
        "tradeId": saved["tradeId"],
        "bindingId": saved["bindingId"],
        "revision": saved["revision"],
        "instrumentType": instrument_type,
    }
    request = {
        "position": position,
        "sideSlot": None,
        "contribution": None,
        "offset": 0,
        "limit": 128,
    }
    directory = client.call("trading/side-schedules", request)
    position["context"].update(
        knowledgeMode="retained", contextId=directory["contextId"]
    )
    native = client.call(
        "swaps/editor",
        {
            "context": {
                **position["context"],
                "convention": "independent_side_financial_swap_v2",
            },
            "tradeId": saved["tradeId"],
            "revision": saved["revision"],
        },
    )["valuation"]
    assert len(directory["sides"]) == len(native["sides"]) == 2
    for side, valued in zip(directory["sides"], native["sides"]):
        selected = {**request, "sideSlot": side["slot"]}
        read = client.call("trading/side-schedules", selected)
        assert (
            read["contextId"] == directory["contextId"]
            and read["page"]["rows"]
            and not side["windows"]
        )
        assert all(
            r["priceUnit"] and r["priceUnitLabel"]
            for r in read["page"]["rows"]
            if r["price"] is not None
        )
        assert sum(Fraction(r["presentValue"]) for r in read["page"]["rows"]) == sum(
            Fraction(p["tradePresentValue"]) for p in valued["payments"]
        )
        assert read["page"]["total"] == len(read["page"]["rows"])
        check_totals(
            client.call("trading/side-schedules", {**selected, "totals": True})["page"][
                "totals"
            ],
            read["page"]["rows"],
        )
        detail = client.call(
            "trading/side-schedules",
            {**selected, "contribution": read["page"]["rows"][0]["key"]},
        )["page"]
        assert detail["valueBasis"] == "unit_side_v1" and any(
            r["operation"] == "pv" for r in detail["rows"]
        )
        assert all(
            r["unit"] and r["quoteMultiplier"] and r["valueUnitLabel"]
            for r in detail["rows"]
            if r["kind"] == "price"
        )
    client.call("profile", {"profile": "viewer"})
    client.call("trading/side-schedules", request, expected=403)
    client.call("profile", {"profile": "trader"})
    print(
        "PASS shared "
        + instrument_type
        + " inspection: native Side membership, signed holding PV, calculation evidence and current authority",
        flush=True,
    )


def check_swap_head(
    client, query, manifest: dict[str, Any], frame, saved, booking: dict[str, Any]
):
    """Checks a hidden amended head refuses reads while pinned knowledge still reads.

    Args:
        client: Signed-in preview client.
        query: Runs SQL on the owned preview database and returns its output.
        manifest: Preview manifest; not used here.
        frame: Frame of the position.
        saved: Booking receipt of the swap.
        booking: Original booking request the amendment changes.
    """
    position = {
        "context": {
            "snapshotId": frame["id"],
            "convention": "trading_workspace_v1",
            "knowledgeMode": "current",
        },
        "tradeId": saved["tradeId"],
        "bindingId": saved["bindingId"],
        "revision": saved["revision"],
        "instrumentType": "financial_swap",
    }
    request = {
        "position": position,
        "sideSlot": None,
        "contribution": None,
        "offset": 0,
        "limit": 8,
    }
    original = client.call("trading/side-schedules", request)
    pinned = deepcopy(request)
    pinned["position"]["context"].update(
        knowledgeMode="retained", contextId=original["contextId"]
    )
    change = deepcopy(booking)
    change.update(
        snapshotId=frame["id"],
        operationId=str(uuid4()),
        tradeId=saved["tradeId"],
        expectedRevision=1,
        effectiveAt=frame["at"],
        reason="Synthetic schedule head visibility",
    )
    change["fixed"]["price"] = "3.125"
    change["floating"]["spread"] = "0.0125"
    amended = client.call("swaps/amend", change)
    assert (
        client.call("trading/side-schedules", request, expected=422)["code"]
        == "position_unavailable"
    )
    new_instrument = amended["instrumentId"]
    query(
        f"CREATE POLICY synthetic_schedule_head_hidden ON trading.swap_instruments AS RESTRICTIVE FOR SELECT TO openetrm_runtime USING(instrument_id<>'{new_instrument}');"
    )
    try:
        client.call("trading/side-schedules", request, expected=403)
        assert (
            client.call("trading/side-schedules", pinned)["sides"] == original["sides"]
        )
    finally:
        query("DROP POLICY synthetic_schedule_head_hidden ON trading.swap_instruments;")
    print(
        "PASS shared swap inspection: hidden latest required child cannot resurrect an older head; exact prior knowledge still reads",
        flush=True,
    )


def run_checks(
    url: str,
    query: Callable[[str], Any],
    manifest: dict[str, Any],
    saved: dict[str, Any],
):
    """Checks gas Side schedule pages, evidence, paging and authority refusals.

    Args:
        url: Base URL of the preview application.
        query: Runs SQL on the owned preview database and returns its output.
        manifest: Preview manifest; not used here.
        saved: Booking receipt of the gas trade.
    """
    c = PreviewClient(url)
    c.bootstrap()
    c.call("profile", {"profile": "trader"})
    frame = initial_frame(c.call("workspace"), "2020-12-18")
    position = {
        "context": {
            "snapshotId": frame["id"],
            "convention": "trading_workspace_v1",
            "knowledgeMode": "current",
        },
        "tradeId": saved["tradeId"],
        "bindingId": saved["instrumentId"],
        "revision": saved["revision"],
        "instrumentType": "physical_gas",
    }
    body = {
        "position": position,
        "sideSlot": None,
        "contribution": None,
        "offset": 0,
        "limit": 4,
    }
    ticket = c.call(
        "tickets/trade",
        {
            "context": {
                **position["context"],
                "convention": "physical_gas_fixed_quantity_v4",
            },
            "tradeId": position["tradeId"],
            "bindingId": position["bindingId"],
            "revision": position["revision"],
        },
    )
    assert len(ticket["sideSlots"]) == 2 and set(ticket["sideSlots"].values()) == {
        0,
        1,
    }, ticket["sideSlots"]
    directory = c.call("trading/side-schedules", body)
    assert [s["family"] for s in directory["sides"]] == ["gas", "floating"]
    position["context"].update(
        knowledgeMode="retained", contextId=directory["contextId"]
    )
    body["sideSlot"] = 1
    value = c.call("trading/side-schedules", body)
    page = value["page"]
    assert (
        value["contextId"] == directory["contextId"]
        and value["sideId"] == directory["sides"][1]["sideId"]
    )
    assert (
        page["total"] == 59
        and len(page["rows"]) == 4
        and page["manifest"] == directory["sides"][1]["manifest"]
    )
    first = page["rows"][0]
    assert (
        first["deliveryFrom"] == "2021-01-01"
        and first["deliveryTo"] == "2021-01-02"
        and first["paymentAt"].startswith("2021-02-11T00:00:00")
    )
    assert [
        Fraction(first[k])
        for k in ["quantity", "price", "amount", "discountFactor", "presentValue"]
    ] == [-100, Fraction("3.02"), -302, 1, -302]
    # A gas composition retains the started-delivery lifecycles: before delivery every day is unrealized.
    assert (
        first["lifecycle"]["due"] == "NotDue"
        and first["lifecycle"]["cash"] == "Remaining"
        and first["lifecycle"]["delivery"] == "NotStarted"
    )
    assert (
        first["lifecycle"]["coverage"] == "Unrealized"
        and first["quantityState"] == "contractual_quantity_v1"
        and first["paid"] == "0"
    )
    second = c.call("trading/side-schedules", {**body, "offset": 4})["page"]
    assert (
        second["rows"][0]["deliveryFrom"] == "2021-01-05"
        and second["manifest"] == page["manifest"]
    )
    every = c.call("trading/side-schedules", {**body, "limit": 128})["page"]
    assert every["total"] == len(every["rows"]) == 59
    check_totals(
        c.call("trading/side-schedules", {**body, "limit": 1, "totals": True})["page"][
            "totals"
        ],
        every["rows"],
    )
    check_pivot(c, position, body["sideSlot"], every["rows"])
    calculation = c.call(
        "trading/side-schedules", {**body, "contribution": first["key"], "limit": 128}
    )["page"]
    assert (
        calculation["valueBasis"] == "unit_side_v1"
        and calculation["contribution"] == first["key"]
    )
    steps = calculation["rows"]
    assert {
        "price_lookup",
        "weighted_price",
        "amount",
        "discount",
        "pv",
        "output_guard",
    } <= {r["operation"] for r in steps}
    source = next(r for r in steps if r["operation"] == "price_lookup")
    assert (
        source["contractFrom"] == "2021-01-01"
        and source["contractTo"] == "2021-01-02"
        and source["fixingAt"].startswith("2021-01-01T12:00:00")
        and source["lineage"]
    )
    assert Fraction(
        next(r["value"] for r in steps if r["operation"] == "amount")
    ) == Fraction("3.02")
    # An operational publication after the ticket read must not change a retained inline grid.
    quantity_context = {
        **position["context"],
        "convention": "physical_gas_fixed_quantity_v4",
        "knowledgeMode": "current",
    }
    quantity_context.pop("contextId", None)
    quantities = c.call(
        "gas/quantities/read",
        {
            "context": quantity_context,
            "tradeId": saved["tradeId"],
            "selectionPolicy": "operational_projection_v1",
        },
    )
    obligation = next(row for row in quantities["rows"] if row["day"] == "2021-01-01")
    c.call(
        "gas/quantities/record",
        {
            "context": quantity_context,
            "tradeId": saved["tradeId"],
            "expectedRevision": saved["revision"],
            "operationId": str(uuid4()),
            "obligationId": obligation["obligationId"],
            "kind": "nominated",
            "status": "provisional",
            "day": "2021-01-01",
            "quantity": "105",
            "evidence": "Synthetic inspection context check",
            "expectedPreviousId": None,
        },
    )
    pinned_context = {
        **quantity_context,
        "knowledgeMode": "retained",
        "contextId": ticket["context"]["contextId"],
    }
    pinned_ticket = c.call(
        "tickets/trade",
        {
            "context": pinned_context,
            "tradeId": saved["tradeId"],
            "bindingId": saved["instrumentId"],
            "revision": saved["revision"],
        },
    )
    fresh_ticket = c.call(
        "tickets/trade",
        {
            "context": quantity_context,
            "tradeId": saved["tradeId"],
            "bindingId": saved["instrumentId"],
            "revision": saved["revision"],
        },
    )
    side = next(
        side for side in ticket["draft"]["sides"] if side["kind"] == "physical"
    )["code"]

    def day_quantity(read: dict[str, Any]):
        return next(
            row for row in read["schedule"]["rows"] if row["key"] == "2021-01-01"
        )["cells"][side + ".quantity"]["value"]

    assert (
        day_quantity(ticket) == day_quantity(pinned_ticket) == "100"
        and day_quantity(fresh_ticket) == "105"
    )
    pinned_position = {
        **position,
        "context": {**pinned_context, "convention": "trading_workspace_v1"},
    }
    pinned_directory = c.call(
        "trading/side-schedules",
        dict(body, position=pinned_position, sideSlot=None, offset=0),
    )
    assert (
        pinned_directory["contextId"] == ticket["context"]["contextId"]
        and ticket["snapshotId"] == frame["id"]
    )
    later = next(
        f for f in c.call("workspace")["frames"] if f["at"].startswith("2021-01-15T08:")
    )
    in_term = deepcopy(body)
    in_term.update(sideSlot=0)
    in_term["position"]["context"] = {
        "snapshotId": later["id"],
        "convention": "trading_workspace_v1",
        "knowledgeMode": "current",
    }
    # Named daily cash keeps a labelled forecast until an index is published;
    # ended physical days leave value while the payment forecast remains unrealized.
    plan = c.call("trading/side-schedules", in_term)["page"]
    assert (
        plan["rows"][0]["lifecycle"]["delivery"] == "Ended"
        and Fraction(plan["rows"][0]["presentValue"]) == 0
    ), plan["rows"][0]
    assert all(r["lifecycle"]["unavailableReason"] is None for r in plan["rows"]), plan
    cash_plan = c.call("trading/side-schedules", {**in_term, "sideSlot": 1})["page"]
    assert all(
        "Projected" in r["priceStates"] and r["lifecycle"]["unavailableReason"] is None
        for r in cash_plan["rows"]
    ), cash_plan
    assert (
        Fraction(
            c.call("trading/side-schedules", body)["page"]["rows"][0]["presentValue"]
        )
        == -302
    )
    for bad in [
        {**body, "sideSlot": 99},
        {**body, "limit": 129},
        {**body, "contribution": "0:0"},
        {**body, "position": {**position, "revision": 1}},
        {**body, "position": {**position, "bindingId": str(uuid4())}},
    ]:
        c.call("trading/side-schedules", bad, expected=422)
    c.call("profile", {"profile": "viewer"})
    c.call("trading/side-schedules", body, expected=403)
    c.call("profile", {"profile": "trader"})
    # A current source denial cannot be bypassed by retaining a context or page key.
    c.select_inputs(c.observed_inputs[directory["contextId"]])
    query(
        "CREATE POLICY synthetic_inspection_hidden ON trading.gas_instruments AS RESTRICTIVE FOR SELECT TO openetrm_runtime USING(false);"
    )
    try:
        assert (
            c.call("trading/side-schedules", body, expected=422)["code"]
            == "position_facts"
        )
    finally:
        query("DROP POLICY synthetic_inspection_hidden ON trading.gas_instruments;")
    print(
        "PASS shared Side inspection: exact retained binding/context, daily dates, signed values, DF/PV, native calculation/source evidence, paging and authority refusals",
        flush=True,
    )
    check_due_swap(c, frame, later)


def check_due_swap(
    client: PreviewClient, before: dict[str, Any], later: dict[str, Any]
):
    """Checks a due swap payment without recorded cash shows no value or paid state.

    Args:
        client: Signed-in preview client.
        before: Frame the swap is booked at.
        later: Later frame, after the payment is due, at which it is inspected.
    """
    from tools.preview_fixture import trade_booking

    context = {
        "snapshotId": before["id"],
        "convention": "independent_side_financial_swap_v2",
        "knowledgeMode": "current",
    }
    catalog = client.call("swaps/catalog", context)
    index = next(i for i in catalog["indices"] if i["curve"] == "base_forward")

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

    body = {
        **context,
        **trade_booking(),
        "operationId": str(uuid4()),
        "bookId": catalog["books"][0]["id"],
        "definitionRevisionId": index["definitionRevisionId"],
        "commodity": index["commodity"],
        "quantity": "10",
        "fixedCoefficient": "-1",
        "discounting": False,
        "fixed": {
            "currency": index["currencyCode"],
            "deliveryFrom": "2020-12-01",
            "deliveryTo": "2021-01-01",
            "price": "3",
            "paymentSchedule": payment(1),
        },
        "floating": {
            "currency": index["currencyCode"],
            "deliveryFrom": "2021-02-01",
            "deliveryTo": "2021-03-01",
            "curve": index["curve"],
            "index": index["index"],
            "resetFrequency": "monthly",
            "averagingMethod": "none",
            "spread": "0",
            "paymentSchedule": payment(18),
            "settlement": {
                "mode": "curve_target",
                "index": None,
                "projectionPolicy": None,
            },
        },
    }
    from tools.synthetic_side_calendars import side_calendar_policy

    calendar = next(
        row["reference"]
        for row in catalog["sideCalendars"]
        if row["code"] == "test_utc_every_day"
    )
    body["fixed"]["calendarPolicy"] = side_calendar_policy(
        calendar, delivery=True, observation=False, payment=True
    )
    body["floating"]["calendarPolicy"] = side_calendar_policy(
        calendar, delivery=True, observation=True, payment=True
    )
    saved = client.call("swaps/book", body)
    position = {
        "context": {
            "snapshotId": later["id"],
            "convention": "trading_workspace_v1",
            "knowledgeMode": "current",
        },
        "tradeId": saved["tradeId"],
        "bindingId": saved["bindingId"],
        "revision": 1,
        "instrumentType": "financial_swap",
    }
    read = client.call(
        "trading/side-schedules",
        {
            "position": position,
            "sideSlot": 0,
            "contribution": None,
            "offset": 0,
            "limit": 8,
        },
    )["page"]
    assert read["rows"] and all(
        r["lifecycle"]["unavailableReason"] == "side_payment_due"
        and r["presentValue"] is None
        and r["amount"] is None
        for r in read["rows"]
    )
    assert all(r["lifecycle"]["cash"] == "NotTracked" for r in read["rows"])
    print(
        "PASS shared swap inspection: due payment without recorded cash exposes its retained plan without inventing value or paid state",
        flush=True,
    )


def check_physical(
    url: str,
    query: Callable[..., Any],
    manifest: dict[str, Any],
    saved: dict[str, Any],
    instrument_type: str,
    expected: list[int],
):
    """Checks each physical Side's schedule PV sums to its `expected` total.

    Args:
        url: Base URL of the preview application.
        query: Runs SQL on the owned preview database; not used here.
        manifest: Preview manifest; not used here.
        saved: Booking receipt of the physical trade.
        instrument_type: `physical_crude` or `physical_lng`.
        expected: Expected schedule PV total of each Side, in order.
    """
    c = PreviewClient(url)
    c.bootstrap()
    c.call("profile", {"profile": "trader"})
    workspace = c.call("workspace")
    frame = initial_frame(workspace, "2020-12-18")
    position = {
        "context": {
            "snapshotId": frame["id"],
            "convention": "trading_workspace_v1",
            "knowledgeMode": "current",
        },
        "tradeId": saved["tradeId"],
        "bindingId": saved["instrumentId"],
        "revision": saved["revision"],
        "instrumentType": instrument_type,
    }
    request = {
        "position": position,
        "sideSlot": None,
        "contribution": None,
        "offset": 0,
        "limit": 128,
    }
    directory = c.call("trading/side-schedules", request)
    assert len(directory["sides"]) == len(expected)
    position["context"].update(
        knowledgeMode="retained", contextId=directory["contextId"]
    )
    for side, total in zip(directory["sides"], expected):
        selected = {**request, "sideSlot": side["slot"]}
        page = c.call("trading/side-schedules", selected)["page"]
        assert page["manifest"] == side["manifest"] and page["rows"]
        assert page["total"] == len(page["rows"])
        assert sum(Fraction(row["presentValue"]) for row in page["rows"]) == total
        totalled = c.call("trading/side-schedules", {**selected, "totals": True})
        assert totalled["contextId"] == directory["contextId"]
        check_totals(totalled["page"]["totals"], page["rows"])
        assert all(
            row["start"] < row["end"] and row["lifecycle"]["delivery"] == "Scheduled"
            for row in page["rows"]
        )
        row = page["rows"][0]
        detail = c.call(
            "trading/side-schedules", {**selected, "contribution": row["key"]}
        )["page"]
        assert detail["valueBasis"] == "unit_side_v1" and detail["rows"]
        if side["slot"] == 0:
            source = next(
                step for step in detail["rows"] if step["operation"] == "price_lookup"
            )
            assert (
                source["contractFrom"] == "2021-01-01"
                and source["contractTo"] == "2021-02-01"
                and source["lineage"]
            )
            assert source["fixingAt"] is not None
        else:
            assert (
                row["paymentAt"]
                and row["lifecycle"]["cash"] == "NotTracked"
                and row["lifecycle"]["due"] == "NotDue"
            )
    later = next(
        frame
        for frame in workspace["frames"]
        if frame["at"].startswith("2021-01-15T08:")
    )
    started = deepcopy(request)
    started["sideSlot"] = 0
    started["position"]["context"] = {
        "snapshotId": later["id"],
        "convention": "trading_workspace_v1",
        "knowledgeMode": "current",
    }
    plan = c.call("trading/side-schedules", started)["page"]
    reason = (
        "crude_lifecycle"
        if instrument_type == "physical_crude"
        else "lng_delivery_lifecycle"
    )
    assert all(
        row["lifecycle"]["unavailableReason"] == reason
        and row["presentValue"] is None
        and row["amount"] is None
        for row in plan["rows"]
    )
    assert any(
        row["lifecycle"]["delivery"] in ("Elapsed", "InProgress")
        for row in plan["rows"]
    )
    c.call("profile", {"profile": "viewer"})
    c.call("trading/side-schedules", request, expected=403)
    c.call("profile", {"profile": "trader"})
    print(
        f"PASS shared {instrument_type} Side inspection: signed values, native intervals and source evidence, exact retained context, started-plan refusal and current authority",
        flush=True,
    )
