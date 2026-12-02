"""LNG certificates use the ordinary reviewed operation at the question's cutoff."""

from __future__ import annotations

import json
import time
from collections.abc import Callable
from typing import TYPE_CHECKING, Any
from uuid import uuid4

from tools.assistant_context import Contexts
from tools.assistant_fixture import Fixture
from tools.fake_model_provider import recording, stream, tool_use
from tools.preview_client import PreviewClient, initial_frame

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
    """Checks the assistant reads LNG certificates at the question's cutoff.

    Args:
        url: Base URL of the preview API.
        query: Runs SQL on the preview database and returns its text output.
        manifest: Synthetic fixture identifiers for the assistant fixture.
        fake: Fake model provider that serves scripted replies and records
            requests.
        booking: LNG booking request copied onto the selected frame.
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
        "LNG cash",
    )
    fixture.qualify()
    identifier = "synthetic-lng-" + stamp
    model = fixture.model(identifier)
    agent = fixture.publish(
        fixture.save(
            fixture.create("LNG cash"),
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
    body = {
        **booking,
        "operationId": str(uuid4()),
        "snapshotId": initial_frame(owner.call("workspace"), "2020-12-18")["id"],
    }
    trade = owner.call("lng/book", body)["tradeId"]
    day = "2021-01-16"
    current = {
        "convention": "facility_business_date_end_utc_v1",
        "effectiveOn": day,
        "knowledgeMode": "current",
        "retained": None,
    }

    def op(name: str, body: dict[str, Any]):
        return {
            "operation": "lng.cash." + name + "_v1",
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
            stream(recording(identifier, text="Synthetic reviewed LNG result."))
        )
        turn = owner.call(
            "assistant/turns/ask",
            {
                "operationId": str(uuid4()),
                "conversationId": None,
                "agentId": agent["id"],
                "version": 1,
                "question": "Inspect the selected cargo certificate and prepare it for review.",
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
        "businessKey": "synthetic_assistant_discharge",
        "profile": "fixed_certified_cargo_cash_v1",
        "effectiveAt": day + "T15:00:00Z",
        "evidence": "Synthetic assistant custody evidence",
        "stage": "discharge",
        "quantity": "980",
        "quantityCode": "synthetic_lng_mass",
        "quantityUnit": "metric_tonne",
        "conversionCode": "synthetic_lng_factor",
        "previousCertificateId": None,
        "quality": "conforming",
        "qualityEvidence": "Synthetic independent quality certificate",
        "completedAt": "2021-01-15T18:00:00Z",
    }
    certificates = []

    def preview(rows):
        certificate = rows[0]["context"]
        certificates.append(certificate)
        return "read_page_operation", op(
            "certificate.preview",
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
        return "propose_page_action", op(
            "certificate", {**request, "previewHash": rows[0]["data"]["previewHash"]}
        )

    turn, results = ask(
        [
            (
                "discover_page_operations",
                {
                    "page": "physical_operations",
                    "operation": "lng.cash.certificate.preview_v1",
                },
            ),
            preview,
            propose,
        ]
    )
    assert results[1]["data"]["calculation"]["data"]["grossEnergy"] == "49000", results
    assert (
        owner.call("lng/cash/read", {"context": current, "tradeId": trade})["state"][
            "certificates"
        ]
        == []
    )
    approval = {"turnId": turn["id"], "step": 3}
    accepted = owner.call("assistant/actions/authorize", approval)
    assert (
        owner.call("assistant/actions/authorize", approval) == accepted
        and accepted["operationId"] == request["operationId"]
    )
    history = owner.call(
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
                            "retained": history,
                        },
                        "tradeId": trade,
                    },
                ),
            ),
            (
                "read_page_operation",
                op(
                    "certificate.preview",
                    {
                        **request,
                        "context": {
                            **current,
                            "knowledgeMode": "retained",
                            "retained": history,
                        },
                    },
                ),
            ),
        ],
        {"mode": "retained", "contextId": history["contextId"], "frameId": None},
    )
    assert (
        old[0]["data"]["state"]["certificates"] == []
        and old[1].get("code") == "historical_read_only"
    ), old
    owner.call("market/current", {})

    def after_cutoff(rows):
        retained = rows[0]["context"]
        correction = {
            **request,
            "operationId": str(uuid4()),
            "expectedVersion": 1,
            "previousCertificateId": accepted["eventId"],
            "quantity": "982",
        }
        value = owner.call("lng/cash/certificate/preview", correction)
        owner.call(
            "lng/cash/certificate", {**correction, "previewHash": value["previewHash"]}
        )
        return "read_page_operation", op(
            "certificate.preview",
            {
                **correction,
                "operationId": str(uuid4()),
                "context": {
                    **current,
                    "knowledgeMode": "retained",
                    "retained": retained,
                },
            },
        )

    _, stale = ask(
        [
            (
                "discover_page_operations",
                {
                    "page": "physical_operations",
                    "operation": "lng.cash.certificate.preview_v1",
                },
            ),
            after_cutoff,
        ]
    )
    assert stale[1].get("code") == "lng_cash_context", stale
    print(
        "PASS LNG assistant: typed discovery, exact date/cutoff, approved identity/retry, historical refusal and post-cutoff certificate fence",
        flush=True,
    )
