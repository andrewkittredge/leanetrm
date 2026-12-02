"""Real assistant discovery, pinned previews and ordinary approved cash commands."""

from __future__ import annotations

import json
import time
from collections.abc import Callable
from typing import TYPE_CHECKING, Any
from uuid import uuid4

from tools.assistant_context import Contexts
from tools.assistant_fixture import Fixture
from tools.fake_model_provider import recording, stream, tool_use
from tools.preview_client import PreviewClient

if TYPE_CHECKING:
    from tools.fake_model_provider import FakeProvider
    from tools.gas_balance_fee_fixture import BalanceFeeService


def run_checks(
    url: str,
    query: Callable[[str], Any],
    manifest: dict[str, Any],
    fake: FakeProvider,
    booking: dict[str, Any],
):
    """Checks assistant discovery, pinned cash previews and approved commands.

    Args:
        url: Base URL of the preview API.
        query: Runs SQL on the preview database and returns its output.
        manifest: Preview manifest for the assistant fixture contexts.
        fake: Fake model provider that scripts and records the assistant's turns.
        booking: Indexed crude booking request, booked again with a fresh
            operation id and frame.
    """

    def client(profile: str):
        c = PreviewClient(url)
        c.bootstrap()
        c.call("profile", {"profile": profile})
        return c

    admin = client("admin")
    owner = client("trader")
    stamp = uuid4().hex[:8]
    fixture = Fixture(
        admin,
        query,
        manifest,
        Contexts(query, manifest).administrator,
        stamp,
        "indexed cash",
    )
    fixture.qualify()
    identifier = "synthetic-cash-" + stamp
    model = fixture.model(identifier)
    agent = fixture.publish(
        fixture.save(
            fixture.create("indexed cash"),
            model,
            tools=[
                "discover_page_operations",
                "read_page_operation",
                "propose_page_action",
            ],
            roles=["trader"],
        )
    )
    owner.call(
        "assistant/grants/grant",
        {"operationId": str(uuid4()), "agentId": agent["id"], "version": 1},
    )
    # Book through this session, retaining a native frame rather than borrowing another session's id.
    from tools.preview_client import initial_frame

    booking = {
        **booking,
        "operationId": str(uuid4()),
        "snapshotId": initial_frame(owner.call("workspace"), "2020-12-18")["id"],
    }
    trade = owner.call("crude/book", booking)["tradeId"]
    day = "2021-01-15"
    current = {
        "convention": "facility_business_date_end_utc_v1",
        "effectiveOn": day,
        "knowledgeMode": "current",
        "retained": None,
    }

    def op(name: str, body: dict[str, Any]):
        return {
            "operation": "crude.indexed." + name + "_v1",
            "inputJson": json.dumps({"body": body, "parameters": {}}),
        }

    def ask(steps: list[Any], knowledge: dict[str, str | None] | None = None):
        start = len(fake.received)
        for n, step in enumerate(steps):

            def reply(
                handler: BalanceFeeService, n: int = n, step: Callable[..., Any] = step
            ):
                rows = (
                    []
                    if n == 0
                    else [
                        json.loads(p["content"])
                        for p in json.loads(handler.body)["messages"][-1]["content"]
                        if p["type"] == "tool_result"
                    ]
                )
                tool, data = step(rows) if callable(step) else step
                stream(tool_use(identifier, [(str(n), tool, data)]))(handler)

            fake.respond(reply)
        fake.respond(
            stream(recording(identifier, text="Synthetic reviewed cash result."))
        )
        turn = owner.call(
            "assistant/turns/ask",
            {
                "operationId": str(uuid4()),
                "conversationId": None,
                "agentId": agent["id"],
                "version": 1,
                "question": "Inspect the explicit physical cash operation and prepare it for review.",
                "pageReport": {
                    "page": "physical_operations",
                    "businessDate": day,
                    "selection": {},
                },
                "knowledge": knowledge
                or {"mode": "current", "contextId": None, "frameId": None},
            },
        )["turn"]
        deadline = time.monotonic() + 40
        while turn["state"] not in ("completed", "failed", "cancelled", "interrupted"):
            assert time.monotonic() < deadline, turn
            time.sleep(0.05)
            turn = owner.call(
                f"assistant/conversations/{turn['conversationId']}?after=0"
            )["turns"][0]
        assert turn["state"] == "completed", turn
        calls = [json.loads(r["body"]) for r in fake.received[start:]]
        return turn, [
            json.loads(p["content"])
            for call in calls[1:]
            for p in call["messages"][-1]["content"]
            if p["type"] == "tool_result"
        ]

    request = {
        "context": current,
        "tradeId": trade,
        "expectedRevision": 1,
        "expectedVersion": 0,
        "operationId": str(uuid4()),
        "businessKey": "synthetic_assistant_receipt",
        "profile": "crude_indexed_receipt_cash_v1",
        "effectiveAt": day + "T15:00:00Z",
        "evidence": "Synthetic assistant certificate",
        "quantity": "1000",
        "titleTransferred": True,
    }
    certificates = []
    previews = []

    def preview(rows):
        certificate = rows[0]["context"]
        certificates.append(certificate)
        return "read_page_operation", op(
            "receipt.preview",
            {
                **request,
                "context": {
                    **current,
                    "knowledgeMode": "retained",
                    "retained": certificate,
                },
            },
        )

    def propose(rows):
        preview = rows[0]["data"]
        previews.append(preview)
        return "propose_page_action", op(
            "receipt", {**request, "previewHash": preview["previewHash"]}
        )

    turn, results = ask(
        [
            (
                "discover_page_operations",
                {
                    "page": "physical_operations",
                    "operation": "crude.indexed.receipt.preview_v1",
                },
            ),
            preview,
            propose,
        ]
    )
    assert results[1]["data"]["calculation"]["data"]["quantity"] == "1000", results
    assert (
        owner.call("crude/indexed/read", {"context": current, "tradeId": trade})[
            "state"
        ]["receipts"]
        == []
    )
    approval = {"turnId": turn["id"], "step": 3}
    accepted = owner.call("assistant/actions/authorize", approval)
    assert owner.call("assistant/actions/authorize", approval) == accepted
    assert accepted["operationId"] == request["operationId"]
    assert (
        len(
            owner.call("crude/indexed/read", {"context": current, "tradeId": trade})[
                "state"
            ]["receipts"]
        )
        == 1
    )
    historical = owner.call(
        "market/context",
        {
            "effectiveOn": day,
            "knownAt": certificates[0]["knownAt"],
            "mode": "at",
            "selection": "latest_correction",
        },
    )["context"]
    _, old = ask(
        [
            (
                "read_page_operation",
                op(
                    "read",
                    {
                        "context": {
                            **current,
                            "knowledgeMode": "retained",
                            "retained": historical,
                        },
                        "tradeId": trade,
                    },
                ),
            ),
            (
                "read_page_operation",
                op(
                    "receipt.preview",
                    {
                        **request,
                        "context": {
                            **current,
                            "knowledgeMode": "retained",
                            "retained": historical,
                        },
                    },
                ),
            ),
        ],
        {"mode": "retained", "contextId": historical["contextId"], "frameId": None},
    )
    assert old[0]["data"]["state"]["receipts"] == [], old
    assert old[1].get("code") == "historical_read_only", old
    owner.call("market/current", {})
    # A working question keeps the cutoff it captured. A correction published
    # between discovery and preview must not enter that question's evidence.
    day = "2021-02-01"
    current = {**current, "effectiveOn": day}
    determination = {
        **request,
        "context": current,
        "operationId": str(uuid4()),
        "expectedVersion": 1,
        "businessKey": "synthetic_assistant_final",
        "effectiveAt": day + "T15:00:00Z",
        "receiptId": accepted["eventId"],
        "stage": "final",
        "dueAt": booking["paymentAt"],
    }
    del determination["quantity"]
    del determination["titleTransferred"]
    from tools.crude_fixture import CAT, REVISION

    prior = query(
        f"SELECT id FROM market_data.observations o WHERE(catalog_id,definition_revision_id,series_id)=('{CAT}','{REVISION}','{booking['assessment']['assessment']['seriesId']}') AND NOT EXISTS(SELECT 1 FROM market_data.observations n WHERE(n.catalog_id,n.corrects_id)=(o.catalog_id,o.id)) ORDER BY observed_at LIMIT 1"
    )
    changed = str(uuid4())

    def pinned_price(rows):
        certificate = rows[0]["context"]
        query(f"""INSERT INTO market_data.observations SELECT catalog_id,'{changed}',definition_revision_id,series_id,reference_catalog_id,reference_revision_id,
          source_code,source_event_id,'assistant_after_cutoff',role,'final',observed_at,clock_timestamp(),value,id
          FROM market_data.observations WHERE(catalog_id,id)=('{CAT}','{prior}');""")
        return "read_page_operation", op(
            "determination.preview",
            {
                **determination,
                "context": {
                    **current,
                    "knowledgeMode": "retained",
                    "retained": certificate,
                },
            },
        )

    _, priced = ask(
        [
            (
                "discover_page_operations",
                {
                    "page": "physical_operations",
                    "operation": "crude.indexed.determination.preview_v1",
                },
            ),
            pinned_price,
        ]
    )
    reviewed = priced[1]["data"]
    assert prior in json.dumps(reviewed) and changed not in json.dumps(reviewed), (
        reviewed
    )
    refused = owner.call(
        "crude/indexed/determination",
        {**determination, "previewHash": reviewed["previewHash"]},
        expected=409,
    )
    assert refused["code"] == "crude_indexed_preview_changed", refused
    assert (
        owner.call("crude/indexed/read", {"context": current, "tradeId": trade})[
            "state"
        ]["determinations"]
        == []
    )
    print(
        "PASS indexed assistant: typed discovery, exact date/cutoff, post-cutoff source exclusion, reviewed identity, approval/retry and historical refusal",
        flush=True,
    )
