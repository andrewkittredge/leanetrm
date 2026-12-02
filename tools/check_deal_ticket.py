"""Deal ticket schedule oracles for a composed gas trade in an owned synthetic database.

January 2021 is the first synthetic gas forward month after the 2020-12-18 frame: 31 gas days.
"""

from __future__ import annotations

import json
from collections.abc import Callable
from datetime import datetime
from fractions import Fraction
from typing import Any
from uuid import uuid4

from tools.preview_client import PreviewClient, initial_frame
from tools.preview_fixture import (
    RCAT,
    RREV,
    gas_purchase,
    held_gas_measures,
    trade_booking,
)
from tools.synthetic_side_calendars import side_calendar_policy

# The side kind each booked composition role is drawn as (GasTicket's role map).
ROLE_KIND = {"physical": "physical", "consideration": "cash", "fee": "fee"}


def independent_choice_reads(
    c: PreviewClient,
    query: Callable[..., Any],
    context: dict[str, str],
    draft: dict[str, Any],
):
    """Static, draft and party discovery do not acquire unrelated pricing assignments.

    Args:
        c: Trader client that reads the choices and lookups.
        query: Runs SQL on the preview database and returns its text output.
        context: Current gas trading context of the draft.
        draft: Ticket draft whose choices and lookups are read.
    """
    retained = {
        **context,
        "knowledgeMode": "retained",
        "contextId": c.call("gas/catalog", context)["context"]["contextId"],
    }
    cases = [
        ("physical", "direction"),
        ("physical", "quantity_basis"),
        ("cash", "cash_source"),
        ("cash", "cash_stage"),
        (None, "book"),
        (None, "legal_entity"),
        (None, "counterparty"),
        (None, "gas_setup"),
    ]
    request = lambda at, side, field: {
        "context": at,
        "draft": draft,
        "side": side,
        "field": field,
    }
    answer = lambda response: {
        key: response.get(key) for key in ["choices", "startingValue"]
    }
    expected = {
        (side, field): answer(c.call("tickets/choices", request(context, side, field)))
        for side, field in cases
    }
    lookup_fields = ["delivery_from", "delivery_to", "quantity"]
    expected_lookups = {
        field: c.call("tickets/lookup", request(context, "physical", field))
        for field in lookup_fields
    }
    linked = {
        **draft,
        "sides": [
            {
                **draft["sides"][0],
                "values": {**draft["sides"][0]["values"], "link_source": "other"},
            },
            *draft["sides"][1:],
            {**draft["sides"][0], "code": "other"},
        ],
    }
    indexed = {
        **draft,
        "sides": [
            *draft["sides"],
            {
                "kind": "floating",
                "code": "index",
                "values": {
                    "floating_direction": "pay",
                    "floating_source": "physical",
                    "floating_stage": "delivery",
                },
            },
        ],
    }
    index_request = {**request(retained, "index", "floating_index"), "draft": indexed}
    c.call("tickets/choices", index_request)
    assert [x["value"] for x in expected["cash", "cash_source"]["choices"]] == [
        "physical"
    ]
    assert all(
        expected[None, field]["choices"]
        for field in ["book", "legal_entity", "counterparty"]
    )
    assert (
        query(
            "SELECT has_table_privilege('openetrm_runtime','market_data.gas_valuation_assignments','SELECT');"
        )
        == "t"
    )
    query(
        "REVOKE SELECT ON market_data.gas_valuation_assignments FROM openetrm_runtime;"
    )
    try:
        assert (
            query(
                "SELECT has_table_privilege('openetrm_runtime','market_data.gas_valuation_assignments','SELECT');"
            )
            == "f"
        )
        failures = []
        for at in [context, retained]:
            for side, field in cases:
                try:
                    assert (
                        answer(c.call("tickets/choices", request(at, side, field)))
                        == expected[side, field]
                    ), (side, field)
                except AssertionError as error:
                    failures.append(str((side, field, error)))
            for field in lookup_fields:
                try:
                    actual = c.call("tickets/lookup", request(at, "physical", field))
                    assert {key: actual[key] for key in ["value", "source"]} == {
                        key: expected_lookups[field][key] for key in ["value", "source"]
                    }, field
                except AssertionError as error:
                    failures.append(str((field, error)))
            for field in lookup_fields:
                blank = {
                    **draft,
                    "sides": [
                        {
                            **draft["sides"][0],
                            "values": {
                                k: v
                                for k, v in draft["sides"][0]["values"].items()
                                if k != field
                            },
                        },
                        *draft["sides"][1:],
                    ],
                }
                c.call(
                    "tickets/lookup",
                    {**request(at, "physical", field), "draft": blank},
                    expected=403,
                )
            try:
                assert (
                    c.call(
                        "tickets/lookup",
                        {**request(at, "physical", "quantity"), "draft": linked},
                        expected=422,
                    )["code"]
                    == "ticket_lookup"
                )
            except AssertionError as error:
                failures.append(str(("linked quantity", error)))
            try:
                assert (
                    c.call(
                        "tickets/lookup",
                        request(at, "physical", "invented"),
                        expected=422,
                    )["code"]
                    == "ticket_input"
                )
            except AssertionError as error:
                failures.append(str(("malformed lookup", error)))
            for side, field in [
                ("physical", "book"),
                ("unknown", "direction"),
                ("physical", "invented"),
            ]:
                assert (
                    c.call("tickets/choices", request(at, side, field), expected=422)[
                        "code"
                    ]
                    == "ticket_input"
                )
        # These branches still consume the selected setup's genuine valuation metadata.
        c.call(
            "tickets/lookup",
            request(retained, "physical", "gas_day_start"),
            expected=403,
        )
        c.call("tickets/lookup", request(retained, "physical", "price"), expected=403)
        c.call(
            "tickets/choices",
            request(retained, "physical", "forecast_curve"),
            expected=403,
        )
        c.call("tickets/choices", request(retained, "fee", "fee_tariff"), expected=403)
        c.call("tickets/choices", index_request, expected=403)
        assert not failures, "\n".join(failures)
    finally:
        query(
            "GRANT SELECT ON market_data.gas_valuation_assignments TO openetrm_runtime;"
        )
        assert (
            query(
                "SELECT has_table_privilege('openetrm_runtime','market_data.gas_valuation_assignments','SELECT');"
            )
            == "t"
        )
    print(
        "PASS gas ticket source demand: exact working/retained choices and entered values survive denied unrelated assignments; blank suggestions, clock, price, index, forecast and tariff still require their source",
        flush=True,
    )


def assert_declared(
    view: dict[str, Any], body: dict[str, Any], description: dict[str, Any]
):
    """Every cell key is a column the served description declares or a trade column.

    The description declares it for the kind of the cell's side, and this holds on every row and the totals. A
    coming-soon column reads nothing.

    Args:
        view: Ticket schedule view whose rows and totals are checked.
        body: Gas composition request naming the physical and cash sides.
        description: Served ticket description declaring each side kind's columns.
    """
    columns = {
        k["kind"]: {c["id"] for c in k["columns"] if c["soon"] is None}
        for k in description["sides"]
    }
    roles = {
        **{s["code"]: "physical" for s in body["physicalSides"]},
        **{s["code"]: s["role"] for s in body["cashSides"]},
    }
    expected = {
        f"{code}.{column}"
        for code, role in roles.items()
        for column in columns[ROLE_KIND[role]]
    } | {f"trade.{c['id']}" for c in description["tradeColumns"]}
    for cells in [view["totals"], *(r["cells"] for r in view["rows"])]:
        assert set(cells) == expected, sorted(set(cells) ^ expected)


def stored_single_point(
    query: Callable[..., Any], catalog: str, composed, request: dict[str, Any]
):
    """A stored single-point gas booking, as its retired booking entry wrote one: no route books these any more, so the check writes it.

    The retained programs of `composed` are published again, unchanged, as the programs of a single-point instrument and
    trade of their own, through the owner connection.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        catalog: Catalog id of the trades.
        composed: Trade id of a booked composition of the single-point shape: one physical side, then its payment and its fee,
            each a whole membership charged on the side's delivered quantity and paid at one instant.
        request: Retained booking body.

    Returns:
        The new single-point trade id.
    """
    trade, operation = str(uuid4()), request["operationId"]
    query(f"""BEGIN;
DO $fixture$
DECLARE catalog uuid='{catalog}';single uuid=gen_random_uuid();publication integer;r trading.gas_trade_revisions;
 gas trading.gas_component_terms;payment trading.gas_component_terms;fee trading.gas_component_terms;
BEGIN
 SELECT * INTO STRICT r FROM trading.gas_trade_revisions WHERE(catalog_id,trade_id)=(catalog,'{composed}');
 SELECT * INTO STRICT gas FROM trading.gas_component_terms WHERE(catalog_id,instrument_id,slot,role)=(catalog,r.instrument_id,0,'physical');
 SELECT * INTO STRICT payment FROM trading.gas_component_terms WHERE(catalog_id,instrument_id,slot,role)=(catalog,r.instrument_id,1,'consideration');
 SELECT * INTO STRICT fee FROM trading.gas_component_terms WHERE(catalog_id,instrument_id,slot,role)=(catalog,r.instrument_id,2,'fee');
 IF EXISTS(SELECT 1 FROM trading.gas_component_terms WHERE(catalog_id,instrument_id)=(catalog,r.instrument_id) AND(slot>2 OR(ratio_n,ratio_d)<>(1,1)
  OR(role<>'physical' AND(source_slot<>0 OR stage<>'delivery' OR payment_at<>payment.payment_at))))
  OR gas.independent_quantity<>r.quantity OR payment.direction<>-gas.direction OR payment.tariff_code IS NOT NULL OR fee.tariff_code IS NOT NULL
 THEN RAISE EXCEPTION 'The composition is not of the single-point shape';END IF;
 SELECT max(publication_order)+1 INTO STRICT publication FROM trading.publications WHERE catalog_id=catalog;
 INSERT INTO trading.publications VALUES(catalog,publication,pg_current_xact_id());
 INSERT INTO trading.instruments SELECT catalog,single,publication,effective_at FROM trading.instruments WHERE(catalog_id,id)=(catalog,r.instrument_id);
 INSERT INTO trading.gas_instruments SELECT(jsonb_populate_record(i,jsonb_build_object('instrument_id',single,'composition',false,'publication_order',publication,
  'assignment_code',gas.assignment_code,'delivery_from',gas.delivery_from,'delivery_to',gas.delivery_to,'quantity_basis',gas.quantity_basis,
  'fixed_price',payment.price,'usage_fee',fee.price,'usage_fee_direction',fee.direction,'payment_at',payment.payment_at))).*
  FROM trading.gas_instruments i WHERE(catalog_id,instrument_id)=(catalog,r.instrument_id);
 INSERT INTO trading.gas_memberships SELECT(jsonb_populate_record(m,jsonb_build_object('instrument_id',single))).* FROM trading.gas_memberships m WHERE(catalog_id,instrument_id)=(catalog,r.instrument_id);
 INSERT INTO trading.instrument_side_schedules SELECT(jsonb_populate_record(s,jsonb_build_object('instrument_id',single))).* FROM trading.instrument_side_schedules s WHERE(catalog_id,instrument_id)=(catalog,r.instrument_id);
 INSERT INTO trading.instrument_schedule_compositions SELECT(jsonb_populate_record(s,jsonb_build_object('instrument_id',single))).* FROM trading.instrument_schedule_compositions s WHERE(catalog_id,instrument_id)=(catalog,r.instrument_id);
 INSERT INTO trading.trades SELECT(jsonb_populate_record(t,jsonb_build_object('id','{trade}','operation_id','{operation}','publication_order',publication,'request',$request${json.dumps(request)}$request$::jsonb))).*
  FROM trading.trades t WHERE(catalog_id,id)=(catalog,'{composed}');
 INSERT INTO trading.gas_trade_revisions SELECT(jsonb_populate_record(r,jsonb_build_object('trade_id','{trade}','instrument_id',single,'operation_id','{operation}','publication_order',publication,'direction',gas.direction))).*;
END $fixture$;
COMMIT;""")
    return trade


def run_checks(url: str, query: Callable[[str], Any], manifest: dict[str, Any]):
    """Checks gas ticket schedules, totals, clock refusals and fuel balance.

    Args:
        url: Base URL of the preview API.
        query: Runs SQL on the preview database and returns its text output.
        manifest: Synthetic fixture manifest naming the seeded ids.
    """
    c = PreviewClient(url)
    c.bootstrap()
    c.call("profile", {"profile": "trader"})
    frame = initial_frame(c.call("workspace"), "2020-12-18")
    context = {
        "snapshotId": frame["id"],
        "convention": "physical_gas_fixed_quantity_v4",
        "knowledgeMode": "current",
    }
    cat = c.call("gas/catalog", context)
    description = c.call(
        "tickets/description", {"context": context, "product": "physical_gas"}
    )
    assert description["product"] == "physical_gas" and description["version"] == 1, (
        description["product"]
    )
    c.call(
        "tickets/description", {"context": context, "product": "power"}, expected=422
    )
    p = next(
        p for p in cat["locations"] if p["deliveryPoint"] == "synthetic_gas_point_a"
    )
    reference = {
        "revision": {"catalogId": RCAT, "revisionId": RREV},
        "code": "test_utc_every_day",
    }
    cash = lambda code, role, direction, price: {
        "code": code,
        "role": role,
        "share": "1",
        "direction": direction,
        "source": "physical",
        "stage": "delivery",
        "price": price,
        "tariffCode": None,
        "paymentAt": "2021-02-05T00:00:00Z",
        "calendarPolicy": side_calendar_policy(
            reference, delivery=True, observation=False, payment=True
        ),
    }
    body = {
        **context,
        **trade_booking(),
        "operationId": str(uuid4()),
        "bookId": cat["books"][0]["id"],
        "definitionRevisionId": p["definitionRevisionId"],
        "gasSetupId": cat["gasSetupId"],
        "discounting": False,
        "profile": "fixed_gas_composition_v1",
        "physicalSides": [
            {
                "code": "physical",
                "pipeline": p["pipeline"],
                "zone": p["zone"],
                "deliveryPoint": p["deliveryPoint"],
                "product": p["product"],
                "direction": "deliver",
                "deliveryFrom": "2021-01-01",
                "deliveryTo": "2021-02-01",
                "quantityBasis": "per_operating_day",
                "quantity": "10000",
                "link": None,
                "calendarPolicy": side_calendar_policy(
                    reference, delivery=True, observation=False, payment=False
                ),
            }
        ],
        "cashSides": [
            cash("cash", "consideration", "receive", "3.412"),
            cash("fee", "fee", "pay", "0.045"),
        ],
    }
    value = c.call("gas/composition/preview", body)
    view = value["schedule"]
    assert value["scheduleRefusal"] is None
    assert view["levels"] == ["month", "day"], view["levels"]
    months = [r for r in view["rows"] if r["level"] == "month"]
    days = [r for r in view["rows"] if r["level"] == "day"]
    assert (
        len(months) == 1
        and len(days) == 31
        and all(d["parent"] == months[0]["key"] for d in days)
    ), [r["key"] for r in view["rows"]]
    month = months[0]["cells"]
    number = lambda cell: Fraction(cell["value"])
    delivered = sum(
        Fraction(int(r["quantity"]["numerator"]), int(r["quantity"]["denominator"]))
        for r in value["sides"][0]["deliveryRows"]
    )
    # Quantities and amounts carry the side's signed membership, as its present value does: delivering gas is negative.
    assert delivered == 310000 and number(month["physical.quantity"]) == -delivered, (
        month["physical.quantity"],
        delivered,
    )
    assert all(number(d["cells"]["physical.quantity"]) == -10000 for d in days)
    assert number(month["cash.quantity"]) == 310000 and number(
        month["cash.amount"]
    ) == number(month["cash.quantity"]) * Fraction("3.412"), month["cash.amount"]
    assert number(month["fee.amount"]) == -number(month["cash.quantity"]) * Fraction(
        "0.045"
    ), month["fee.amount"]
    assert (
        number(month["trade.net_cash"])
        == number(month["cash.amount"]) + number(month["fee.amount"])
        == 1043770
    ), month["trade.net_cash"]
    assert month["trade.payment_at"] is not None and all(
        d["cells"]["cash.amount"]["value"] is None for d in days
    )
    assert view["totals"] == month, (view["totals"], month)
    assert_declared(view, body, description)
    for side in value["sides"]:
        assert number(view["totals"][side["code"] + ".amount"]) == Fraction(
            side["presentValue"]
        ), (side["code"], side["presentValue"])
    assert value["summaries"] == [
        {
            "side": code,
            "billedQuantity": view["totals"][code + ".quantity"]["value"],
            "amount": view["totals"][code + ".amount"]["value"],
            "againstMarket": None,
        }
        for code in ["physical", "cash", "fee"]
    ], value["summaries"]
    booked = c.call("gas/composition/book", body)
    assert c.call("gas/composition/book", body) == booked
    reopened = c.call(
        "gas/composition/editor", {"context": context, "tradeId": booked["tradeId"]}
    )["valuation"]
    assert reopened["schedule"] == view and reopened["summaries"] == value["summaries"]
    # Independent physical sides may keep their own gas-day clocks (point C starts at 01:00). The view cannot place both
    # on one day grid, so it refuses while the preview and the booked read keep their terms and valuation.
    c_point = next(
        p for p in cat["locations"] if p["deliveryPoint"] == "synthetic_gas_point_c"
    )
    clocks = {
        **body,
        "operationId": str(uuid4()),
        "cashSides": [cash("fee", "fee", "pay", "0.045")],
        "physicalSides": [
            body["physicalSides"][0],
            {
                **body["physicalSides"][0],
                "code": "other",
                "pipeline": c_point["pipeline"],
                "zone": c_point["zone"],
                "deliveryPoint": c_point["deliveryPoint"],
                "product": c_point["product"],
                "direction": "receive",
                "quantity": "5000",
            },
        ],
    }
    mixed = c.call("gas/composition/preview", clocks)
    assert (
        mixed["schedule"] is None
        and mixed["summaries"] is None
        and mixed["scheduleRefusal"]["code"] == "schedule_view"
    ), mixed.get("scheduleRefusal")
    assert len(mixed["sides"]) == 3 and Fraction(mixed["presentValue"]) == sum(
        Fraction(s["presentValue"]) for s in mixed["sides"]
    )
    mixed_booked = c.call("gas/composition/book", clocks)
    mixed_loaded = c.call(
        "gas/composition/editor",
        {"context": context, "tradeId": mixed_booked["tradeId"]},
    )
    assert mixed_loaded["terms"]["physicalSides"] == clocks["physicalSides"], (
        mixed_loaded["terms"]["physicalSides"],
        clocks["physicalSides"],
    )
    # The route adds its read context to the preview; the booked valuation carries every valuation field.
    mixed_loaded["valuation"] = held_gas_measures(mixed_loaded["valuation"], mixed)
    assert (
        mixed_loaded["valuation"] == {k: mixed[k] for k in mixed_loaded["valuation"]}
        and "scheduleRefusal" in mixed_loaded["valuation"]
    )
    # A linked receipt and delivery on one gas-day clock: the delivery follows the receipt through a fuel rule, so its
    # daily quantity is 1000/1.02 = 50000/51 and its quantities and amounts are exact a/b ratios.
    b_point = next(
        p for p in cat["locations"] if p["deliveryPoint"] == "synthetic_gas_point_b"
    )
    linked = {
        **body,
        "operationId": str(uuid4()),
        "cashSides": [{**cash("fee", "fee", "pay", "0.1"), "source": "delivery"}],
        "physicalSides": [
            {
                **body["physicalSides"][0],
                "code": "receipt",
                "direction": "receive",
                "quantity": "1000",
            },
            {
                **body["physicalSides"][0],
                "code": "delivery",
                "pipeline": b_point["pipeline"],
                "zone": b_point["zone"],
                "deliveryPoint": b_point["deliveryPoint"],
                "product": b_point["product"],
                "quantity": None,
                "link": {
                    "source": "receipt",
                    "formula": "gross_divided_by_one_plus_fraction",
                    "fraction": "0.02",
                },
            },
        ],
    }

    def assert_linked(value: dict[str, Any]):
        view = value["schedule"]
        assert value["scheduleRefusal"] is None and view is not None, value[
            "scheduleRefusal"
        ]
        assert_declared(view, linked, description)
        totals = view["totals"]
        for side in value["sides"]:
            assert number(totals[side["code"] + ".amount"]) == Fraction(
                side["presentValue"]
            ), (side["code"], totals[side["code"] + ".amount"], side["presentValue"])
        assert totals["delivery.quantity"]["value"] == "-1550000/51", totals[
            "delivery.quantity"
        ]
        fuel = value["links"][0]["fuel"]
        # Quantities carry the side's direction: the receipt is positive and the delivery negative.
        assert number(totals["receipt.quantity"]) - (
            -number(totals["delivery.quantity"])
        ) == Fraction(fuel), (totals, fuel)
        return view

    linked_view = assert_linked(c.call("gas/composition/preview", linked))
    # Booked at the earlier 2020-12-17 frame, the trade reads at the current frame and at that earlier As of frame;
    # each view takes its valuation instant from the read's pinned context.
    earlier_frame = initial_frame(c.call("workspace"), "2020-12-17")
    earlier = {**context, "snapshotId": earlier_frame["id"]}
    early = {**linked, **earlier, "operationId": str(uuid4())}
    early_view = assert_linked(c.call("gas/composition/preview", early))
    early_booked = c.call("gas/composition/book", early)
    read = lambda at: c.call(
        "gas/composition/editor", {"context": at, "tradeId": early_booked["tradeId"]}
    )["valuation"]
    assert read(context)["schedule"] == linked_view
    past = read(earlier)
    assert_linked(past)
    assert past["schedule"] == early_view and datetime.fromisoformat(
        early_view["valuationAt"]
    ) == datetime.fromisoformat(earlier_frame["at"]) < datetime.fromisoformat(
        linked_view["valuationAt"]
    ), (early_view["valuationAt"], linked_view["valuationAt"])
    check_ticket_operations(c, context, cat, description, body, view, query, manifest)
    print(
        "PASS deal ticket: gas preview and booked terms return one exact month/day schedule whose totals and amounts agree with side values; mixed gas-day clocks keep their valuation with a schedule refusal; linked receipt and delivery conserve fuel exactly at the current and an earlier As of frame",
        flush=True,
    )


def check_ticket_operations(c, context, cat, description, body, view, query, manifest):
    """The ticket routes run the gas operations from a ticket draft, under the read's context.

    Args:
        c: Trader client that calls the ticket routes.
        context: Current gas trading context.
        cat: Gas catalog read at `context`.
        description: Served physical gas ticket description.
        body: Gas composition request the ticket draft mirrors.
        view: Schedule view of that request's preview.
        query: Runs SQL on the preview database and returns its text output.
        manifest: Synthetic fixture manifest naming the seeded ids.
    """

    def refused(path: str, request: dict[str, Any], code: str):
        error = c.call(path, request, expected=422)
        assert error["code"] == code, (path, error)

    def choices(at: dict[str, Any], draft: dict[str, Any], side: str | None, field):
        return [
            x["value"]
            for x in c.call(
                "tickets/choices",
                {"context": at, "draft": draft, "side": side, "field": field},
            )["choices"]
        ]

    def lookup(at: dict[str, str], draft: dict[str, Any], side: str, field: str):
        return c.call(
            "tickets/lookup",
            {"context": at, "draft": draft, "side": side, "field": field},
        )

    p = next(
        p for p in cat["locations"] if p["deliveryPoint"] == "synthetic_gas_point_a"
    )
    # Party choices are exact '<id>@<revision>' references, the shape the booking takes.
    party = lambda field, id: next(
        v
        for v in choices(
            context,
            {"product": "physical_gas", "version": 1, "trade": {}, "sides": []},
            None,
            field,
        )
        if v.startswith(id + "@")
    )
    # The draft names the context's gas setup, or none where the context resolves none.
    setup = lambda setup_id: {} if setup_id is None else {"gas_setup": setup_id}
    trade = {
        "book": cat["books"][0]["id"],
        "legal_entity": party("legal_entity", body["legalEntityId"]),
        "counterparty": party("counterparty", body["counterpartyId"]),
        **setup(cat["gasSetupId"]),
    }
    assert (
        trade["legal_entity"]
        == f"{body['legalEntityId']}@{body['legalEntityRevision']}"
    ), trade
    physical = {
        "quantity_policy": "contract",
        "direction": "deliver",
        "delivery_from": "2021-01-01",
        "delivery_to": "2021-02-01",
        "product": p["product"],
        "quantity": "10000",
        "quantity_basis": "per_operating_day",
        "pipeline": p["pipeline"],
        "zone": p["zone"],
        "delivery_point": p["deliveryPoint"],
    }

    def charge(kind: str, direction: str, price: str):
        return {
            f"{kind}_share": "1",
            f"{kind}_part": "whole",
            f"{kind}_start": physical["delivery_from"],
            f"{kind}_end": physical["delivery_to"],
            f"{kind}_direction": direction,
            f"{kind}_source": "physical",
            f"{kind}_stage": "delivery",
            f"{kind}_price": price,
            f"{kind}_payment_at": "2021-02-05T00:00:00Z",
        }

    draft = {
        "product": "physical_gas",
        "version": 1,
        "trade": trade,
        "sides": [
            {
                "kind": "physical",
                "code": "physical",
                "values": physical,
                "calendarPolicy": body["physicalSides"][0]["calendarPolicy"],
            },
            {
                "kind": "cash",
                "code": "cash",
                "values": charge("cash", "receive", "3.412"),
                "calendarPolicy": body["cashSides"][0]["calendarPolicy"],
            },
            {
                "kind": "fee",
                "code": "fee",
                "values": charge("fee", "pay", "0.045"),
                "calendarPolicy": body["cashSides"][1]["calendarPolicy"],
            },
        ],
    }

    independent_choice_reads(c, query, context, draft)

    # Physical choices follow only the exact selected reference relationships, including unpriced points.
    paths = cat["physicalReferences"]
    pipelines = {l["pipeline"] for l in paths}
    assert len(pipelines) > 1, pipelines
    assert set(choices(context, draft, "physical", "pipeline")) == pipelines
    zones = choices(context, draft, "physical", "zone")
    assert set(zones) == {
        l["zone"] for l in paths if l["pipeline"] == p["pipeline"]
    } and not set(zones) & {
        l["zone"] for l in paths if l["pipeline"] != p["pipeline"]
    }, zones
    assert set(choices(context, draft, "physical", "delivery_point")) == {
        l["deliveryPoint"]
        for l in paths
        if (l["pipeline"], l["zone"]) == (p["pipeline"], p["zone"])
    }
    unpiped = {
        **draft,
        "sides": [
            {
                **draft["sides"][0],
                "values": {k: v for k, v in physical.items() if k != "pipeline"},
            },
            *draft["sides"][1:],
        ],
    }
    refused(
        "tickets/choices",
        {"context": context, "draft": unpiped, "side": "physical", "field": "zone"},
        "ticket_input",
    )
    refused(
        "tickets/choices",
        {"context": context, "draft": None, "side": "physical", "field": "zone"},
        "ticket_input",
    )

    # Lookups: a tariff is proposed as its exact reference, never as a price, and only for a delivery-stage fee;
    # the market price is read at the pinned close, not the newest.
    unpriced = {
        k: v for k, v in draft["sides"][2]["values"].items() if k != "fee_price"
    }
    with_fee = lambda values: {
        **draft,
        "sides": [*draft["sides"][:2], {**draft["sides"][2], "values": values}],
    }
    refused(
        "tickets/lookup",
        {
            "context": context,
            "draft": with_fee({**unpriced, "fee_stage": "receipt"}),
            "side": "fee",
            "field": "fee_tariff",
        },
        "ticket_lookup",
    )
    refused(
        "tickets/lookup",
        {"context": context, "draft": draft, "side": "fee", "field": "fee_tariff"},
        "ticket_lookup",
    )
    refused(
        "tickets/lookup",
        {"context": context, "draft": draft, "side": "fee", "field": "fee_price"},
        "ticket_input",
    )
    eligible = [
        t
        for t in cat["tariffs"]
        if (t["pipeline"], t["product"], t["quote"])
        == (p["pipeline"], p["product"], p["valuation"]["quote"])
        and t["validFrom"] <= "2021-01-01"
        and t["validTo"] >= "2021-02-01"
    ]
    assert len(eligible) == 1, eligible
    tariff = lookup(context, with_fee(unpriced), "fee", "fee_tariff")
    assert (tariff["value"], tariff["source"]) == (
        eligible[0]["code"],
        {"kind": "tariff", "label": f"Tariff {eligible[0]['name']}"},
    ), tariff
    tariffed = c.call(
        "tickets/preview",
        {
            "context": context,
            "draft": with_fee({**unpriced, "fee_tariff": tariff["value"]}),
        },
    )
    assert (
        tariffed["schedule"]["totals"]["fee.price"]["value"] == eligible[0]["rate"]
    ), (tariffed["schedule"]["totals"]["fee.price"], eligible[0]["rate"])
    newest = lookup(context, draft, "physical", "price")
    assert newest["value"] == view["totals"]["physical.market_price"]["value"], (
        newest,
        view["totals"]["physical.market_price"],
    )
    assert newest["source"] == {
        "kind": "market",
        "label": f"{p['deliveryPointName']} · close 2020-12-18",
    }, newest["source"]
    earlier = {
        **context,
        "snapshotId": initial_frame(c.call("workspace"), "2020-12-17")["id"],
    }
    early_view = c.call("tickets/preview", {"context": earlier, "draft": draft})[
        "schedule"
    ]
    early = lookup(earlier, draft, "physical", "price")
    assert (
        early["value"]
        == early_view["totals"]["physical.market_price"]["value"]
        != newest["value"]
    ), (early, newest)
    assert early["source"]["label"].endswith("close 2020-12-17"), early["source"]
    start = lookup(context, draft, "physical", "gas_day_start")["value"]
    minute = p["dayStartMinute"]
    assert start == f"{minute // 60:02d}:{minute % 60:02d}", start
    assert lookup(context, draft, "physical", "payment")["value"] == "cash,fee"

    # Preview and book: the mapped draft, with a payment and a fee side, is accepted by the composition store.
    preview = c.call("tickets/preview", {"context": context, "draft": draft})
    direct = c.call("gas/composition/preview", body)
    assert (
        preview["schedule"] == view
        and preview["presentValue"] == direct["presentValue"]
        and preview["sides"] == direct["sides"]
    ), preview["presentValue"]
    assert [s["role"] for s in preview["sides"]] == [
        "physical",
        "consideration",
        "fee",
    ], preview["sides"]
    # The quantity unit is the reference data's for the side's gas path; the description holds no unit symbol.
    assert preview["quantityUnit"] == p["valuation"]["quantityUnit"] and {
        f["unit"] for k in description["sides"] for f in k["fields"]
    } == {None, "quantity"}, preview["quantityUnit"]
    # A refused value names its side and field, so the ticket shows the reason on that field.
    malformed = {
        **draft,
        "sides": [
            {**draft["sides"][0], "values": {**physical, "quantity": "10,000"}},
            *draft["sides"][1:],
        ],
    }
    error = c.call(
        "tickets/preview", {"context": context, "draft": malformed}, expected=422
    )
    assert (error["code"], error["side"], error["field"]) == (
        "numeric_format",
        "physical",
        "quantity",
    ), error
    error = c.call(
        "tickets/preview",
        {
            "context": context,
            "draft": {
                **draft,
                "trade": {k: v for k, v in trade.items() if k != "book"},
            },
        },
        expected=422,
    )
    assert (error["code"], error["side"], error["field"]) == (
        "ticket_input",
        None,
        "book",
    ), error
    operation = str(uuid4())
    request = {
        "context": context,
        "draft": draft,
        "definitionRevisionId": preview["source"]["definitionRevisionId"],
        "operationId": operation,
    }
    booked = c.call("tickets/book", request)
    assert (
        c.call("tickets/book", request) == booked
        and c.call("tickets/status", {"operationId": operation})["tradeId"]
        == booked["tradeId"]
    ), booked
    retained = {
        **context,
        "knowledgeMode": "retained",
        "contextId": cat["context"]["contextId"],
    }
    refused(
        "tickets/book",
        {**request, "context": retained, "operationId": str(uuid4())},
        "historical_read_only",
    )
    refused(
        "tickets/book",
        {
            **request,
            "context": {**context, "contextId": cat["context"]["contextId"]},
            "operationId": str(uuid4()),
        },
        "historical_read_only",
    )
    refused(
        "tickets/book",
        {
            **request,
            "context": {**context, "convention": "trading_workspace_v1"},
            "operationId": str(uuid4()),
        },
        "valuation_convention",
    )
    shared = {**context, "convention": "trading_workspace_v1"}

    def fact_for(trade_id: str, offset: int = 0):
        page = c.call(
            "trading/positions",
            {
                "context": shared,
                "bookIds": [],
                "portfolioIds": [],
                "offset": offset,
                "limit": 64,
            },
        )["positions"]
        assert page, trade_id
        return next((f for f in page if f["tradeId"] == trade_id), None) or fact_for(
            trade_id, offset + 64
        )

    fact = fact_for(booked["tradeId"])
    opened = c.call(
        "tickets/trade",
        {
            "context": context,
            "tradeId": fact["tradeId"],
            "bindingId": fact["bindingId"],
            "revision": fact["revision"],
        },
    )
    assert opened["draft"] == draft, (opened["draft"], draft)
    assert (
        opened["schedule"] == view
        and opened["summaries"] == preview["summaries"]
        and opened["scheduleRefusal"] is None
        and opened["quantityUnit"] == preview["quantityUnit"]
    )
    assert (
        opened["actions"]["amend"]
        == {
            "allowed": True,
            "reason": None,
            "policy": "future_gas_composition_replace_v1",
        }
        and opened["actions"]["closeOut"]["allowed"] is False
    ), opened["actions"]
    assert (
        opened["links"] == preview["links"] == []
        and opened["quantityPolicy"] == "operational_projection_v1"
    ), (opened["links"], opened["quantityPolicy"])
    # A daily quantity recorded through its own operation shows on that day of the booked schedule, with its kind as the source, and in
    # the month's quantity; the amounts stay the contract's. A retry with the same operation receives its first outcome.
    quantities = c.call(
        "gas/quantities/read",
        {
            "context": context,
            "tradeId": fact["tradeId"],
            "selectionPolicy": opened["quantityPolicy"],
            "includeHistory": False,
        },
    )
    day = next(
        r
        for r in quantities["rows"]
        if r["sideCode"] == "physical" and r["day"] == "2021-01-05"
    )
    record = {
        "context": context,
        "tradeId": fact["tradeId"],
        "expectedRevision": quantities["expectedRevision"],
        "operationId": str(uuid4()),
        "obligationId": day["obligationId"],
        "kind": "nominated",
        "status": "provisional",
        "day": "2021-01-05",
        "quantity": "9000",
        "evidence": "Synthetic nomination",
        "expectedPreviousId": None,
    }
    receipt = c.call("gas/quantities/record", record)
    assert (
        c.call("gas/quantities/record", record) == receipt
        and c.call("gas/quantities/status", {"operationId": record["operationId"]})[
            "revisionId"
        ]
        == receipt["revisionId"]
    ), receipt
    recorded = c.call(
        "tickets/trade",
        {
            "context": context,
            "tradeId": fact["tradeId"],
            "bindingId": fact["bindingId"],
            "revision": fact["revision"],
        },
    )["schedule"]
    cells = {r["key"]: r["cells"] for r in recorded["rows"]}
    before = {r["key"]: r["cells"] for r in view["rows"]}
    shown = cells["2021-01-05"]["physical.quantity"]
    assert (shown["value"], shown["sources"], shown["incomplete"]) == (
        "-9000",
        ["nominated"],
        False,
    ), shown
    assert (
        cells["2021-01-05"]["physical.amount"]
        == before["2021-01-05"]["physical.amount"]
        and cells["2021-01-04"] == before["2021-01-04"]
    ), cells["2021-01-05"]
    # The recorded day's amount is still the contract's, and its sources say so: quantity times price need not equal it on that day.
    assert "contract" in cells["2021-01-05"]["physical.amount"]["sources"], cells[
        "2021-01-05"
    ]["physical.amount"]
    assert (
        cells["2021-01"]["physical.quantity"]["value"] == "-309000"
        and cells["2021-01"]["physical.amount"] == before["2021-01"]["physical.amount"]
    ), cells["2021-01"]
    refused(
        "tickets/trade",
        {
            "context": context,
            "tradeId": fact["tradeId"],
            "bindingId": str(uuid4()),
            "revision": fact["revision"],
        },
        "position_unavailable",
    )
    assert opened["actions"]["record"]["allowed"] is True, opened["actions"]
    # Day entries are offered only where the record operation takes them: on working data, to a role that may amend trades.
    recording = lambda at, reader=c: reader.call(
        "tickets/trade",
        {
            "context": at,
            "tradeId": fact["tradeId"],
            "bindingId": fact["bindingId"],
            "revision": fact["revision"],
        },
    )["actions"]["record"]
    captured_after = {
        **context,
        "knowledgeMode": "retained",
        "contextId": c.call("gas/catalog", context)["context"]["contextId"],
    }
    assert recording(captured_after) == {
        "allowed": False,
        "reason": "Return to working data before recording daily quantities.",
    }, recording(captured_after)
    refused(
        "gas/quantities/record",
        {
            **record,
            "context": captured_after,
            "operationId": str(uuid4()),
            "quantity": "9100",
            "expectedPreviousId": receipt["revisionId"],
        },
        "historical_read_only",
    )
    # Keep the trader's read proofs while other roles inspect the trade and publish subsequent revisions.
    other = PreviewClient(c.url)
    other.bootstrap()
    other.call("profile", {"profile": "risk"})
    unpermitted = recording(context, other)
    assert unpermitted == {
        "allowed": False,
        "reason": "Your current role does not have Amend Trade permission.",
    }, unpermitted
    # A stored single-point gas booking opens read-only as the composition it is: one physical side, its payment and its fee, each charged on the
    # side's delivered quantity and paid at the booking's one payment instant. Its schedule, from its own retained programs, is exactly the
    # one a ticket preview of those terms returns; it records no daily quantities, so it names no quantity selection.
    purchase = gas_purchase(context, cat, fee="0.045")
    single = {
        **{
            k: purchase[k]
            for k in [
                "snapshotId",
                "convention",
                "knowledgeMode",
                "legalEntityId",
                "legalEntityRevision",
                "counterpartyId",
                "counterpartyRevision",
                "bookId",
                "definitionRevisionId",
                "gasSetupId",
            ]
        },
        "operationId": str(uuid4()),
        "pipeline": p["pipeline"],
        "zone": p["zone"],
        "deliveryPoint": p["deliveryPoint"],
        "product": p["product"],
        "deliveryFrom": "2021-01-01",
        "deliveryTo": "2021-02-01",
        "quantity": "1000",
        "quantityBasis": "period_total_equal_days",
        "direction": "receive",
        "fixedPrice": "3",
        "usageFee": "0.045",
        "usageTariffCode": None,
        "usageFeeDirection": "pay",
        "paymentAt": "2021-02-02T00:00:00Z",
        "discounting": False,
        "deliveryCalendarPolicy": purchase["physicalSides"][0]["calendarPolicy"],
        "considerationCalendarPolicy": purchase["cashSides"][0]["calendarPolicy"],
        "feeCalendarPolicy": purchase["cashSides"][1]["calendarPolicy"],
    }
    single_fact = fact_for(
        stored_single_point(
            query,
            manifest["catalogId"],
            c.call("gas/composition/book", purchase)["tradeId"],
            single,
        )
    )
    point = c.call(
        "tickets/trade",
        {
            "context": context,
            "tradeId": single_fact["tradeId"],
            "bindingId": single_fact["bindingId"],
            "revision": single_fact["revision"],
        },
    )
    sides = point["draft"]["sides"]
    paid = sides[1]["values"]["cash_payment_at"]
    assert (
        datetime.fromisoformat(paid)
        == datetime.fromisoformat("2021-02-02T00:00:00+00:00")
        and sides[2]["values"]["fee_payment_at"] == paid
    ), sides
    charged = lambda kind, direction, price: {
        f"{kind}_share": "1",
        f"{kind}_part": "whole",
        f"{kind}_start": physical["delivery_from"],
        f"{kind}_end": physical["delivery_to"],
        f"{kind}_direction": direction,
        f"{kind}_source": "physical-1",
        f"{kind}_stage": "delivery",
        f"{kind}_price": price,
        f"{kind}_payment_at": paid,
    }
    assert point["draft"] == {
        "product": "physical_gas",
        "version": 1,
        "trade": trade,
        "sides": [
            {
                "kind": "physical",
                "code": "physical-1",
                "values": {
                    **physical,
                    "direction": "receive",
                    "quantity": "1000",
                    "quantity_basis": "period_total_equal_days",
                },
                "calendarPolicy": single["deliveryCalendarPolicy"],
            },
            {
                "kind": "cash",
                "code": "cash-1",
                "values": charged("cash", "pay", "3"),
                "calendarPolicy": single["considerationCalendarPolicy"],
            },
            {
                "kind": "fee",
                "code": "fee-1",
                "values": charged("fee", "pay", "0.045"),
                "calendarPolicy": single["feeCalendarPolicy"],
            },
        ],
    }, point["draft"]
    as_composed = c.call(
        "tickets/preview", {"context": context, "draft": point["draft"]}
    )
    exact = lambda value: json.dumps(value, sort_keys=True)
    assert point["schedule"] is not None and exact(point["schedule"]) == exact(
        as_composed["schedule"]
    ), (point["schedule"], as_composed["schedule"])
    assert (
        point["summaries"] == as_composed["summaries"]
        and point["scheduleRefusal"] is None
        and point["quantityUnit"] == as_composed["quantityUnit"]
        and point["links"] == []
    ), point["summaries"]
    assert (
        point["quantityPolicy"] is None
        and point["actions"]["record"]["allowed"] is False
        and point["actions"]["record"]["reason"]
    ), point["actions"]

    # Historical choices: a point retired by a later gas setup stays listed, and priced, in the earlier context.
    # Publication is append-only, so the check leaves the setup as it found it by publishing the found configuration again.
    other.call("profile", {"profile": "editor"})
    authored = other.call("gas-setup/catalog")
    original = authored["configuration"]
    retired = "synthetic_gas_point_d"
    without = {
        **original,
        "paths": [x for x in original["paths"] if x["point"] != retired],
        "meters": [m for m in original["meters"] if m["point"] != retired],
    }

    def publish(configuration: dict[str, Any], base):
        saved = other.call(
            "gas-setup/save",
            {
                "operationId": str(uuid4()),
                "baseSetupId": base,
                "configuration": configuration,
            },
        )
        other.call("profile", {"profile": "approver"})
        other.call(
            "gas-setup/publish",
            {"operationId": str(uuid4()), "setupId": saved["setupId"]},
        )
        other.call("profile", {"profile": "editor"})
        return saved["setupId"]

    later = publish(without, authored["activeSetupId"])
    order = next(
        v["publication_order"]
        for v in other.call("gas-setup/catalog")["versions"]
        if v["id"] == later
    )
    # A gas setup is named by its publication order.
    named = c.call(
        "tickets/choices",
        {
            "context": context,
            "draft": {
                "product": "physical_gas",
                "version": 1,
                "trade": {},
                "sides": [],
            },
            "side": None,
            "field": "gas_setup",
        },
    )["choices"]
    assert named == [{"value": later, "label": f"Published setup {order}"}], named
    setup_request = lambda at: {
        "context": at,
        "draft": {"product": "physical_gas", "version": 1, "trade": {}, "sides": []},
        "side": None,
        "field": "gas_setup",
    }
    earlier = c.call("tickets/choices", setup_request(retained))["choices"]
    assert earlier != named, (
        "An earlier knowledge cut cannot acquire the later published setup."
    )
    query(
        "REVOKE SELECT ON market_data.gas_valuation_assignments FROM openetrm_runtime;"
    )
    try:
        assert c.call("tickets/choices", setup_request(context))["choices"] == named
        assert c.call("tickets/choices", setup_request(retained))["choices"] == earlier
    finally:
        query(
            "GRANT SELECT ON market_data.gas_valuation_assignments TO openetrm_runtime;"
        )
        assert (
            query(
                "SELECT has_table_privilege('openetrm_runtime','market_data.gas_valuation_assignments','SELECT');"
            )
            == "t"
        )

    # A draft priced under the superseded setup, or under none, neither previews nor books once the context resolves the later one; the
    # refusal names the trade's setup field. A booking already made still answers its retry with its first outcome.
    def unpinned(path: str, body: dict[str, Any]):
        error = c.call(path, body, expected=422)
        assert (error["code"], error["side"], error["field"]) == (
            "ticket_input",
            None,
            "gas_setup",
        ), (path, error)

    without_setup = {
        **draft,
        "trade": {k: v for k, v in trade.items() if k != "gas_setup"},
    }
    for stale in [draft, without_setup]:
        unpinned("tickets/preview", {"context": context, "draft": stale})
        unpinned(
            "tickets/book",
            {
                "context": context,
                "draft": stale,
                "definitionRevisionId": preview["source"]["definitionRevisionId"],
                "operationId": str(uuid4()),
            },
        )
    assert c.call("tickets/book", request) == booked, (
        "A retried booking answers its first outcome after a later setup publication."
    )
    d = next(l for l in cat["locations"] if l["deliveryPoint"] == retired)
    at_d = lambda setup_id: {
        **draft,
        "trade": {
            **{k: v for k, v in trade.items() if k != "gas_setup"},
            **setup(setup_id),
        },
        "sides": [
            {
                **draft["sides"][0],
                "values": {
                    **physical,
                    "pipeline": d["pipeline"],
                    "zone": d["zone"],
                    "delivery_point": retired,
                    "product": d["product"],
                },
            }
        ],
    }
    assert retired in choices(
        retained, at_d(cat["gasSetupId"]), "physical", "delivery_point"
    )
    assert retired in choices(context, at_d(later), "physical", "delivery_point"), (
        "Removing a pricing path does not remove its master reference"
    )
    assert retired in choices(
        context, at_d(cat["gasSetupId"]), "physical", "delivery_point"
    ), "Physical choices do not select a pricing setup"
    then = lookup(retained, at_d(cat["gasSetupId"]), "physical", "price")
    assert (
        then["value"]
        and then["source"]["label"] == f"{d['deliveryPointName']} · close 2020-12-18"
    ), then
    publish(original, later)
    assert other.call("gas-setup/catalog")["configuration"] == original, (
        "The deal ticket check must leave the gas setup configuration it found."
    )

    # Historical party choices: a counterparty revised after a context was captured lists its earlier revision there.
    party = {
        "kind": "counterparty",
        "id": None,
        "expectedRevision": None,
        "code": "ticket_counterparty",
        "name": "Synthetic ticket counterparty",
        "effectiveAt": "2020-12-01T00:00:00Z",
    }
    first = other.call("parties/save", {**party, "operationId": str(uuid4())})
    captured = {
        **context,
        "knowledgeMode": "retained",
        "contextId": c.call("gas/catalog", context)["context"]["contextId"],
    }
    second = other.call(
        "parties/save",
        {
            **party,
            "operationId": str(uuid4()),
            "id": first["id"],
            "expectedRevision": 1,
            "name": "Revised synthetic ticket counterparty",
            "effectiveAt": "2020-12-02T00:00:00Z",
        },
    )
    listed = lambda at: [
        v
        for v in choices(
            at,
            {"product": "physical_gas", "version": 1, "trade": {}, "sides": []},
            None,
            "counterparty",
        )
        if v.startswith(first["id"] + "@")
    ]
    assert (
        second["revision"] == 2
        and listed(captured) == [f"{first['id']}@1"]
        and listed(context) == [f"{first['id']}@2"]
    ), (listed(captured), listed(context))
    print(
        "PASS deal ticket operations: description, catalog and party choices by parent and context, exact tariff references and labelled market prices at the pinned close, mapped drafts preview and book idempotently with payment and fee sides, working-data-only booking, and a booked trade reopens as its draft",
        flush=True,
    )
