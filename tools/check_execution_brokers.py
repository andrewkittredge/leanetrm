"""Clearing and executing brokers and the position effect belong to each futures revision (D494)."""

from __future__ import annotations

from collections.abc import Callable
from typing import Any
from uuid import uuid4

from tools.preview_client import PreviewClient


def run_checks(
    url: str,
    query: Callable[[str], Any],
    manifest: dict[str, Any],
    client: PreviewClient | None = None,
):
    """Runs the futures execution broker and position effect checks.

    Args:
        url: Base URL of the preview API.
        query: Runs SQL on the preview database and returns its text output.
        manifest: Synthetic fixture manifest naming the seeded ids.
        client: Client to reuse; a new one for `url` when None.
    """
    c = client or PreviewClient(url)
    c.bootstrap()
    c.call("profile", {"profile": "trader"})
    passed = 0

    def check(name: str, condition: bool):
        nonlocal passed
        assert condition, name
        passed += 1
        print("PASS execution brokers: " + name, flush=True)

    frames = c.call("workspace")["frames"]
    frame = next(f for f in frames if f["at"].startswith("2020-12-18"))
    context = {
        "snapshotId": frame["id"],
        "convention": "contract_lot_execution_pnl_v2",
        "knowledgeMode": "current",
    }
    catalog = c.call("futures/catalog", context)
    entity = next(p for p in catalog["legalEntities"] if p["code"] == "entity_1")
    party, broker = [
        next(p for p in catalog["counterparties"] if p["code"] == code)
        for code in ("party_1", "party_2")
    ]
    contract = catalog["contracts"][0]
    parties = {
        "legalEntityId": entity["id"],
        "legalEntityRevision": entity["revision"],
        "counterpartyId": party["id"],
        "counterpartyRevision": party["revision"],
    }
    brokers = {
        "clearingBrokerId": broker["id"],
        "clearingBrokerRevision": broker["revision"],
        "executingBrokerId": party["id"],
        "executingBrokerRevision": party["revision"],
        "positionEffect": "open",
    }
    body = {
        **context,
        **parties,
        **brokers,
        "operationId": str(uuid4()),
        "bookId": catalog["books"][0]["id"],
        "curve": contract["curve"],
        "contractId": contract["id"],
        "definitionRevisionId": contract["definitionRevisionId"],
        "lots": "2",
        "executionPrice": "3",
    }

    def without(values: dict[str, Any], *prefixes):
        return {k: v for k, v in values.items() if not k.startswith(prefixes)}

    def refused(path: str, values: dict[str, Any], code: str, status: int = 422):
        return (
            c.call(path, {**values, "operationId": str(uuid4())}, expected=status)[
                "code"
            ]
            == code
        )

    check(
        "a booking without a clearing broker is refused by name",
        refused("futures/book", without(body, "clearingBroker"), "execution_brokers"),
    )
    check(
        "an executing broker needs its exact version",
        refused(
            "futures/book",
            without(body, "executingBrokerRevision"),
            "execution_brokers",
        ),
    )
    check(
        "the position effect is open, close or absent",
        refused(
            "futures/book", {**body, "positionEffect": "both"}, "execution_brokers"
        ),
    )
    check(
        "an unavailable broker version is refused natively",
        refused(
            "futures/book", {**body, "clearingBrokerRevision": 99}, "execution_brokers"
        ),
    )

    first = c.call("futures/book", body)
    check(
        "a retried booking returns its first outcome",
        c.call("futures/book", body) == first,
    )
    check(
        "the same request identity with a different broker conflicts",
        c.call(
            "futures/book",
            {
                **body,
                "clearingBrokerId": party["id"],
                "clearingBrokerRevision": party["revision"],
            },
            expected=409,
        )["code"]
        == "futures_conflict",
    )

    def detail(trade, revision: int | None = None, selected: dict[str, str] = context):
        return c.call(
            "futures/editor",
            {"context": selected, "tradeId": trade, "revision": revision},
        )

    def named(p: dict[str, Any]):
        return {
            "id": p["id"],
            "revision": p["revision"],
            "code": p["code"],
            "name": p["name"],
        }

    initial = detail(first["tradeId"])
    check(
        "the editor reads the revision's exact brokers and position effect",
        initial["state"]["brokers"]
        == {
            "clearingBroker": named(broker),
            "executingBroker": named(party),
            "positionEffect": "open",
        },
    )

    direct = c.call(
        "futures/book",
        {
            **without(body, "executingBroker", "positionEffect"),
            "operationId": str(uuid4()),
        },
    )
    check(
        "an executing broker and position effect are optional",
        detail(direct["tradeId"])["state"]["brokers"]
        == {
            "clearingBroker": named(broker),
            "executingBroker": None,
            "positionEffect": None,
        },
    )

    amend = {
        **body,
        "operationId": str(uuid4()),
        "tradeId": first["tradeId"],
        "expectedRevision": 1,
        "effectiveAt": catalog["asOf"],
        "reason": "Synthetic broker correction",
        "amendmentConvention": "unprocessed_futures_booking_amendment_v1",
    }
    check(
        "an amendment without a clearing broker is refused by name",
        refused("futures/amend", without(amend, "clearingBroker"), "execution_brokers"),
    )
    changed = {**without(amend, "executingBroker"), "positionEffect": "close"}
    second = c.call("futures/amend", changed)
    check(
        "a broker-only amendment makes a new revision and a retry returns it",
        second["revision"] == 2 and c.call("futures/amend", changed) == second,
    )
    check(
        "the new revision states its own brokers while revision one keeps its own",
        detail(first["tradeId"])["state"]["brokers"]
        == {
            "clearingBroker": named(broker),
            "executingBroker": None,
            "positionEffect": "close",
        }
        and detail(first["tradeId"], 1)["state"]["brokers"]
        == initial["state"]["brokers"],
    )
    retained = {
        **context,
        "knowledgeMode": "retained",
        "contextId": initial["context"]["contextId"],
    }
    check(
        "a knowledge view before the amendment reads revision one's brokers",
        detail(first["tradeId"], None, retained)["state"]["brokers"]
        == initial["state"]["brokers"],
    )

    signatures = [
        "security.book_futures_before_execution_brokers(uuid,uuid,uuid,uuid,text,uuid,timestamptz,timestamptz,numeric,numeric,text,uuid,integer,text,jsonb)",
        "security.amend_futures_before_execution_brokers(uuid,uuid,uuid,integer,uuid,uuid,text,uuid,timestamptz,timestamptz,timestamptz,numeric,numeric,text,text,text,uuid,integer,text,jsonb)",
    ]
    check(
        "the runtime cannot invoke the private unbrokered writers",
        query(
            "SELECT string_agg(has_function_privilege('preview_runtime',p::regprocedure,'EXECUTE')::text,',') FROM unnest(ARRAY["
            + ",".join(f"'{s}'" for s in signatures)
            + "]) p;"
        )
        == "false,false",
    )
    check(
        "only a reader of trades in a request context learns whether a broker version exists",
        query(f"""BEGIN;SET LOCAL SESSION AUTHORIZATION preview_runtime;DO $$BEGIN PERFORM security.require_execution_brokers('{manifest["catalogId"]}',
'{{"clearingBrokerId":"{broker["id"]}","clearingBrokerRevision":{broker["revision"]},"executingBrokerId":null,"executingBrokerRevision":null,"positionEffect":null}}'::jsonb,now());
RAISE EXCEPTION 'expected denial';EXCEPTION WHEN insufficient_privilege THEN NULL;END$$;ROLLBACK;""")
        is not None,
    )
    check(
        "broker facts are immutable",
        query(f"""BEGIN;DO $$BEGIN UPDATE trading.execution_brokers SET position_effect=NULL WHERE catalog_id='{manifest["catalogId"]}';
RAISE EXCEPTION 'expected immutable';EXCEPTION WHEN OTHERS THEN IF SQLERRM='expected immutable' THEN RAISE; END IF;END$$;ROLLBACK;""")
        is not None,
    )
    print(f"PASS execution brokers: {passed} checks", flush=True)
