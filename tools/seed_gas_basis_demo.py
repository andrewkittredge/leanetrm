"""A repeatable pipeline-gas example, only inside its matching disposable preview."""

from __future__ import annotations

import json
from collections.abc import Callable
from copy import deepcopy
from pathlib import Path
from typing import TYPE_CHECKING, Any
from uuid import UUID, uuid5

from tools.preview_client import initial_frame
from tools.preview_fixture import RCAT, RREV, trade_booking
from tools.seed_demo_instruments import owned_client
from tools.seed_preview_positions import BOOKS
from tools.synthetic_side_calendars import side_calendar_policy

if TYPE_CHECKING:
    from tools.preview_client import PreviewClient

NAMESPACE = UUID("1833468b-b5d8-45f0-856b-3c036b69b20c")


def history_frames(query: Callable[[str], Any], manifest: dict[str, Any]):
    """Expose the generated dated observations through ordinary curve-history reads.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        manifest: Fixture manifest; the last 96 history frames are prepended.

    Raises:
        ValueError: When the synthetic weekday history is incomplete.
    """
    from tools.preview_fixture import CAT, REV

    rows = json.loads(
        query(
            f"SELECT coalesce(jsonb_agg(x ORDER BY x.at),'[]') FROM(SELECT observed_at at,jsonb_agg(id ORDER BY series_id) AS \"observationIds\" FROM market_data.observations WHERE catalog_id='{CAT}' AND definition_revision_id='{REV}' AND source_code='fixture' AND source_event_id LIKE 'close/%' GROUP BY observed_at)x;"
        )
    )
    if len(rows) != 246:
        raise ValueError(
            "The gas basis demo requires its complete synthetic weekday history."
        )
    contracts = manifest["frames"][0]["curveContracts"]
    manifest["frames"] = [
        {
            "at": row["at"],
            "observationIds": row["observationIds"],
            "curveContracts": deepcopy(contracts),
        }
        for row in rows[-96:]
    ] + manifest["frames"]


def book(client: PreviewClient, body: dict[str, Any]):
    """Book a demo trade.

    Where another seed has recorded a second agreement with the counterparty, the booking names the demo's framework
    agreement, as a trader would choose it, rather than leave the choice to the desk.

    Args:
        client: Trader session that books the trade.
        body: Gas composition booking request.

    Returns:
        The booking result.

    Raises:
        AssertionError: When booking fails other than for an ambiguous agreement.
        ValueError: When there is not exactly one synthetic framework agreement.
    """
    try:
        return client.call("gas/composition/book", body)
    except AssertionError as error:
        if "desk_agreement_ambiguous" not in str(error):
            raise
    choice = client.call("gas/composition/book", body, expected=422)[
        "agreementSelection"
    ]
    framework = [a["id"] for a in choice["choices"] if a["name"] == "Test framework"]
    if len(framework) != 1:
        raise ValueError(
            "The gas demo requires exactly one synthetic framework agreement among the applicable agreements."
        )
    client.call(
        "desk/choose",
        {
            "operationId": choice["operationId"],
            "agreementId": framework[0],
            "expectedProfile": "trader",
        },
    )
    return client.call("gas/composition/book", body)


def seed(url: str, run_id: str, owned_root: Path):
    """Book the demo gas trades, quantities and allocation, and save a summary.

    Args:
        url: Base URL of the owned preview API.
        run_id: Run id of the owned preview, checked before seeding.
        owned_root: Owned preview root; the summary is saved there.

    Returns:
        The summary of booked trades, obligations, ledger, plan and contexts.

    Raises:
        ValueError: When the expected synthetic books and counterparties are absent.
    """
    client = owned_client(url, run_id, owned_root)
    workspace = client.call("workspace")
    before = {
        "snapshotId": initial_frame(workspace, "2020-12-18")["id"],
        "convention": "physical_gas_fixed_quantity_v4",
        "knowledgeMode": "current",
    }
    after = {
        **before,
        "snapshotId": next(
            f["id"]
            for f in workspace["frames"]
            if f["at"].startswith("2021-01-15T08:00:00")
        ),
    }
    catalog = client.call("gas/catalog", before)
    point = next(
        p for p in catalog["locations"] if p["deliveryPoint"] == "synthetic_gas_point_a"
    )
    reference = {
        "revision": {"catalogId": RCAT, "revisionId": RREV},
        "code": "test_utc_every_day",
    }
    terms = {
        **before,
        **trade_booking(),
        "bookId": catalog["books"][0]["id"],
        "definitionRevisionId": point["definitionRevisionId"],
        "gasSetupId": catalog["gasSetupId"],
        "discounting": False,
        "profile": "fixed_gas_composition_v1",
        "physicalSides": [
            {
                "code": "gas",
                "pipeline": point["pipeline"],
                "zone": point["zone"],
                "deliveryPoint": point["deliveryPoint"],
                "product": point["product"],
                "direction": "receive",
                "deliveryFrom": "2021-01-01",
                "deliveryTo": "2021-01-02",
                "quantityBasis": "per_operating_day",
                "quantity": "100",
                "link": None,
                "calendarPolicy": side_calendar_policy(
                    reference, delivery=True, observation=False, payment=False
                ),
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
                "paymentAt": "2021-02-02T00:00:00Z",
                "calendarPolicy": side_calendar_policy(
                    reference, delivery=True, observation=False, payment=True
                ),
            }
        ],
    }
    books = (BOOKS[0], BOOKS[1], BOOKS[0])
    parties = (
        "d5000000-0000-0000-0000-000000000001",
        "d5000000-0000-0000-0000-000000000002",
        "d5000000-0000-0000-0000-000000000002",
    )
    if not set(books) <= {b["id"] for b in catalog["books"]} or not set(parties) <= {
        p["id"] for p in catalog["counterparties"] if p["revision"] == 1
    }:
        raise ValueError(
            "The gas demo requires its exact two synthetic books and counterparties."
        )
    trades, obligations = [], []
    for n in range(3):
        body = {
            **deepcopy(terms),
            "bookId": books[n],
            "counterpartyId": parties[n],
            "operationId": str(uuid5(NAMESPACE, f"trade/{n}")),
        }
        booked = client.call(
            "gas/composition/status", {"operationId": body["operationId"]}
        )
        if not booked.get("tradeId"):
            client.call("gas/composition/preview", body)
            booked = book(client, body)
        trades.append(booked["tradeId"])
        row = client.call(
            "gas/quantities/read",
            {
                "context": after,
                "tradeId": booked["tradeId"],
                "selectionPolicy": "operational_projection_v1",
                "includeHistory": False,
            },
        )["rows"][0]
        obligations.append(row["obligationId"])
        for kind, amount in [
            ("nominated", "90"),
            ("confirmed", "85"),
            ("scheduled", "80"),
        ]:
            operation = str(uuid5(NAMESPACE, f"quantity/{n}/{kind}"))
            outcome = client.call("gas/quantities/status", {"operationId": operation})
            if not outcome.get("revisionId"):
                client.call(
                    "gas/quantities/record",
                    {
                        "context": before,
                        "tradeId": booked["tradeId"],
                        "expectedRevision": 1,
                        "operationId": operation,
                        "obligationId": row["obligationId"],
                        "kind": kind,
                        "status": "provisional",
                        "day": "2021-01-01",
                        "quantity": amount,
                        "evidence": f"Synthetic pipeline {kind} statement",
                        "expectedPreviousId": None,
                    },
                )
    context = {
        "effectiveOn": "2021-01-15",
        "knowledgeMode": "current",
        "retained": None,
        "convention": "facility_business_date_end_utc_v1",
    }
    directory = client.call("facilities/quantities/directory", {"context": context})
    owner = directory["ownerId"]

    def record(name: str, command: dict[str, Any], hour: str = "08"):
        request = {
            "context": context,
            "operationId": str(uuid5(NAMESPACE, name)),
            "effectiveAt": f"2021-01-15T{hour}:00:00Z",
            "ownerId": owner,
            "command": command,
        }
        return client.call("facilities/quantities/record", request)["outcome"]

    created = record(
        "ledger",
        {
            "kind": "create",
            "obligationId": obligations[0],
            "day": "2021-01-01",
            "facility": point["deliveryPoint"],
        },
    )
    ledger = created["ledgerId"]
    source = record(
        "reported",
        {
            "kind": "source",
            "ledgerId": ledger,
            "expectedPreviousId": None,
            "quantity": "100",
            "evidence": "Synthetic pipeline flow statement",
        },
    )
    record(
        "limit",
        {
            "kind": "limit",
            "ledgerId": ledger,
            "expectedPreviousId": None,
            "quantity": "90",
            "evidence": "Synthetic operating maximum",
        },
    )
    plan = record(
        "plan",
        {
            "kind": "allocate",
            "ledgerId": ledger,
            "expectedPreviousId": None,
            "sourceRevisionId": source["revisionId"],
            "evidence": "Synthetic allocation statement",
            "allocations": [
                {"obligationId": o, "tradeRevision": 1, "quantity": q}
                for o, q in zip(obligations, ["60", "25", "10"])
            ],
        },
    )
    result = {
        "trades": trades,
        "obligations": obligations,
        "ledgerId": ledger,
        "sourceId": source["revisionId"],
        "planId": plan["revisionId"],
        "context": context,
        "bookingContext": before,
        "quantityContext": after,
        "benchmark": "base_forward",
        "basis": "gas_basis",
        "local": "local_gas",
        "curvesOn": "2020-12-18",
        "operationsOn": "2021-01-15",
        "historyFrom": "2020-01-06",
        "historyTo": "2020-12-18",
    }
    (Path(owned_root) / "gas-basis-demo.json").write_text(
        json.dumps(result, indent=2) + "\n"
    )
    return result
