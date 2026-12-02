"""Independent cross-trade payment ledger checks on isolated stock PostgreSQL."""

import json
from collections.abc import Callable
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime
from fractions import Fraction as F
from pathlib import Path
from typing import Any
from uuid import uuid4

from tools.check_lifecycle_swaps import checks as swaps
from tools.check_lifecycle_swaps import fixture
from tools.check_reference_editing import main


def cross(
    query: Callable[..., Any],
    manifest: dict[str, Any],
    call: Callable[..., Any],
    managed: Callable[..., Any],
    booking: dict[str, Any],
    occurrence: dict[str, Any],
    policy: dict[str, Any],
    snapshot,
    calendar,
):
    """Checks the cross-trade payment ledger: discharge, replay and reversal.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        manifest: Preview manifest of the catalog and reference revisions.
        call: Runs SQL in a trader request context and returns its text output.
        managed: Runs a managed lifecycle swap packet and returns its outcomes.
        booking: Swap booking command each new trade copies.
        occurrence: Lifecycle profile each new trade's determination copies.
        policy: Lifecycle action policy the payment policy copies.
        snapshot: Snapshot id of the bookings and determinations.
        calendar: Calendar source of the swap fixture; unused here.

    Raises:
        AssertionError: When an expected refusal succeeds, an expired admission
            commits, a revoked permission recovers a receipt or the legacy
            writer reverses one child of a group.
    """
    catalog = manifest["catalogId"]

    def lit(value: dict[str, Any]):
        return "'" + json.dumps(value).replace("'", "''") + "'::jsonb"

    query(
        "INSERT INTO security.role_permissions SELECT role_id,p FROM security.role_permissions CROSS JOIN unnest(ARRAY['ManageNettingAgreements','RecordNetSettlements'])p WHERE permission='AmendTrade' ON CONFLICT DO NOTHING;"
    )

    def book_pair():
        trades = []
        ids = []
        for selected in (0, 1):
            trade = managed(
                {
                    "snapshotId": snapshot,
                    "booking": {**booking, "operationId": str(uuid4())},
                }
            )["LIFECYCLE_SWAP_BOOKED"]["tradeId"]
            trades.append(trade)
            binding = query(
                f"SELECT binding_id FROM trading.swap_trade_revisions WHERE(catalog_id,trade_id,revision)=('{catalog}','{trade}',1);"
            )
            p = {
                **occurrence,
                "operationId": str(uuid4()),
                "profileId": str(uuid4()),
                "tradeId": trade,
                "membershipOrdinal": selected,
            }
            call(f"SELECT lifecycle.save_swap_profile('{catalog}',{lit(p)});")
            source = call(
                f"SELECT security.resolve_operation_context('{catalog}','2021-01-15',NULL);"
            )
            managed(
                {
                    "snapshotId": snapshot,
                    "frameAt": "2021-01-15T08:00:00Z",
                    "context": {
                        "contextId": source,
                        "asOf": "2021-01-15T08:00:00Z",
                        "businessDate": "2021-01-15",
                        "snapshotId": snapshot,
                    },
                    "target": {
                        "handler": "financial_swap",
                        "scopeId": trade,
                        "bindingId": binding,
                    },
                    "membershipOrdinal": selected,
                }
            )
            ids.append(
                query(
                    f"SELECT id FROM settlement_data.swap_determinations WHERE trade_id='{trade}';"
                )
            )
        return trades, ids

    trades, ids = book_pair()
    at = "2021-03-20T08:00:00Z"

    # request_contexts is private: use a psql DO-free CTE to retain the admitted ID.
    def native(
        fn: str,
        body: dict[str, Any],
        profile: str = "trader",
        delay: float = 0,
        deadline: float = 30,
    ):
        return json.loads(
            call(
                f"WITH s AS MATERIALIZED(SELECT security.resolve_operation_context('{catalog}','2021-03-20',NULL) id),a AS MATERIALIZED(SELECT id,security.admit_trading_business_source('{catalog}',id,'{at}','2021-03-20') FROM s) SELECT settlement_data.{fn}('{catalog}',{lit(body)},'{at}',id,clock_timestamp()+interval '{deadline} seconds')::text FROM a;"
                + (f"SELECT pg_sleep({delay});" if delay else ""),
                profile,
            ).splitlines()[-1]
        )

    agreement = str(uuid4())
    source = str(uuid4())
    terms = {
        "agreementId": agreement,
        "expectedRevision": 0,
        "name": "Synthetic bilateral agreement",
        "evidence": "Synthetic explicit eligibility record",
        "fromAt": "2021-01-15T08:00:00Z",
        "untilAt": "2022-01-01T00:00:00Z",
        "active": True,
        "policy": "explicit_cross_trade_swap_net_v1",
        "sourceId": source,
        "sourceCode": "synthetic_cash_feed",
        "sourceName": "Synthetic cash feed",
        "members": [{"tradeId": t, "revision": 1} for t in trades],
    }

    def command(kind: str, details: dict[str, Any]):
        return {
            "operationId": str(uuid4()),
            "previewHash": "a" * 64,
            "preview": {
                "kind": kind,
                "details": details,
                "context": {
                    "convention": "independent_side_financial_swap_v2",
                    "knowledgeMode": "current",
                    "contextId": None,
                    "snapshotId": snapshot,
                },
            },
        }

    saved = command("agreement", terms)
    assert (
        managed(
            {
                "snapshotId": snapshot,
                "frameAt": "2021-01-15T08:00:00Z",
                "crossNet": {
                    "asOf": at,
                    "businessDate": "2021-03-20",
                    "request": saved["preview"],
                },
            }
        )["LIFECYCLE_SWAP_OUTCOME"]["revision"]
        == 1
    )
    assert native("save_netting_agreement", saved)["revision"] == 1
    assert native("save_netting_agreement", saved)["revision"] == 1
    currency = {
        "revision": {
            "catalogId": manifest["referenceCatalogId"],
            "revisionId": manifest["referenceRevisionId"],
        },
        "code": "usd",
    }

    def versions():
        return [
            {
                "tradeId": t,
                "revision": int(
                    query(
                        f"SELECT max(revision) FROM trading.swap_trade_revisions WHERE trade_id='{t}';"
                    )
                ),
                "version": int(
                    query(
                        f"SELECT max(sequence) FROM settlement_data.swap_commands WHERE trade_id='{t}';"
                    )
                ),
            }
            for t in trades
        ]

    def balances():
        return [
            F(
                query(
                    f"SELECT contribution-coalesce((SELECT sum(amount) FROM settlement_data.swap_payment_allocations WHERE determination_id='{i}'),0) FROM settlement_data.swap_determinations WHERE id='{i}';"
                )
            )
            for i in ids
        ]

    def detail(
        values: list[str],
        amount: str = "50",
        reference: str = "Synthetic receipt",
        **extra,
    ):
        return dict(
            agreementId=agreement,
            agreementRevision=1,
            paymentId=None,
            expectedPaymentRevision=0,
            policy=terms["policy"],
            currency=currency,
            amount=amount,
            effectiveAt=at,
            reference=reference,
            evidence="Synthetic settlement evidence",
            versions=versions(),
            allocations=[
                {"tradeId": t, "determinationId": i, "amount": v}
                for t, i, v in zip(trades, ids, values)
            ],
            **extra,
        )

    assert balances() == [-300, 350]
    before_payment = (
        datetime.fromisoformat(query("SELECT clock_timestamp();"))
        .isoformat()
        .replace("+00:00", "Z")
    )
    first = command("record", detail(["-300", "350"]))
    outcome = managed(
        {
            "snapshotId": snapshot,
            "frameAt": "2021-01-15T08:00:00Z",
            "crossNet": {
                "asOf": at,
                "businessDate": "2021-03-20",
                "request": first["preview"],
            },
        }
    )["LIFECYCLE_SWAP_OUTCOME"]
    root = outcome["paymentId"]
    first["operationId"] = outcome["operationId"]
    # Native request replay is tested independently with the acknowledged original source key.
    first["operationId"] = str(uuid4())
    outcome = native("record_cross_net", first)
    assert balances() == [0, 0] and outcome["acknowledged"]
    assert native("record_cross_net", first) == outcome
    fresh = {**first, "operationId": str(uuid4())}
    assert native("record_cross_net", fresh)["acknowledged"]
    amend = detail(["-250", "300"])
    amend.update(paymentId=root, expectedPaymentRevision=1)
    changed = native("record_cross_net", command("amend", amend))
    assert (
        changed["revision"] == 2
        and changed["amount"] == "0"
        and balances() == [-50, 50]
    )
    reverse = detail([])
    reverse.update(paymentId=root, expectedPaymentRevision=2)
    reversal = command("reverse", reverse)
    undone = native("record_cross_net", reversal)
    assert undone["amount"] == "-50" and balances() == [-300, 350]
    repeated = native("record_cross_net", {**reversal, "operationId": str(uuid4())})
    assert repeated["acknowledged"] and repeated["revision"] == 3
    partial = native(
        "record_cross_net",
        command("record", detail(["-100", "120"], "20", "Synthetic partial")),
    )
    assert balances() == [-200, 230]
    zero = native(
        "record_cross_net",
        command("record", detail(["-200", "200"], "0", "Synthetic zero")),
    )
    assert zero["amount"] == "0" and balances() == [0, 30]
    assert (
        query(
            f"SELECT sum(amount) FROM settlement_data.swap_cash_payments WHERE trade_id IN('{trades[0]}','{trades[1]}');"
        )
        == "20"
    )
    assert (
        query(
            f"SELECT count(*) FROM settlement_data.netting_payments WHERE agreement_id='{agreement}';"
        )
        == "3"
    )
    for body, code in [
        (
            command("record", detail(["-1", "31"], "30", "Overapplication")),
            "netting_allocation",
        ),
        (
            command(
                "record",
                {
                    **detail(["-1", "31"], "30", "Early"),
                    "effectiveAt": "2021-01-15T08:00:00Z",
                },
            ),
            "netting_backdated_unsupported",
        ),
    ]:
        try:
            native("record_cross_net", body)
        except RuntimeError as e:
            assert code in str(e), str(e)
        else:
            raise AssertionError("Expected " + code)
    view = managed(
        {
            "snapshotId": snapshot,
            "frameAt": "2021-01-15T08:00:00Z",
            "crossNet": {
                "asOf": at,
                "businessDate": "2021-03-20",
                "request": first["preview"],
                "read": True,
            },
        }
    )["LIFECYCLE_SWAP_OUTCOME"]
    assert len(view["payments"]) == 3 and sorted(
        F(l["outstanding"]) for l in view["obligations"]
    ) == [0, 30]
    historical = managed(
        {
            "snapshotId": snapshot,
            "frameAt": "2021-01-15T08:00:00Z",
            "crossNet": {
                "asOf": at,
                "businessDate": "2021-03-20",
                "request": first["preview"],
                "read": True,
                "knownAt": before_payment,
            },
        }
    )["LIFECYCLE_SWAP_OUTCOME"]
    assert historical["payments"] == [] and sorted(
        F(l["outstanding"]) for l in historical["obligations"]
    ) == [-300, 350]
    # Every retry has its own original authority deadline, enforced at COMMIT.
    before_count = query(
        f"SELECT count(*) FROM settlement_data.netting_commands WHERE catalog_id='{catalog}';"
    )
    for attempted in [first, {**first, "operationId": str(uuid4())}]:
        try:
            native("record_cross_net", attempted, delay=0.7, deadline=0.4)
        except RuntimeError as e:
            assert "cross_net_commit_guard" in str(e) and "denied" in str(e), str(e)
        else:
            raise AssertionError("Expired original admission committed")
    assert (
        query(
            f"SELECT count(*) FROM settlement_data.netting_commands WHERE catalog_id='{catalog}';"
        )
        == before_count
    )
    query(
        "DELETE FROM security.role_permissions WHERE permission='RecordNetSettlements' AND role_id=(SELECT id FROM security.roles WHERE code='trader');"
    )
    try:
        native("record_cross_net", first)
    except RuntimeError as e:
        assert "denied" in str(e), str(e)
    else:
        raise AssertionError("Revoked permission recovered a receipt")
    query(
        "INSERT INTO security.role_permissions SELECT id,'RecordNetSettlements' FROM security.roles WHERE code='trader';"
    )
    # Restore the zero-discharge applications, then race a legacy gross payment
    # against a group that needs that exact same remaining native contribution.
    undo_zero = detail([], "0", "Synthetic zero")
    undo_zero.update(paymentId=zero["paymentId"], expectedPaymentRevision=1)
    native("record_cross_net", command("reverse", undo_zero))
    assert balances() == [-200, 230]
    version = versions()[0]["version"]
    payment_policy = {
        **policy,
        "operationId": str(uuid4()),
        "policyId": str(uuid4()),
        "action": "swap.payment",
    }
    call(f"SELECT lifecycle.save_policy('{catalog}',{lit(payment_policy)});")
    payment_profile = {
        **occurrence,
        "operationId": str(uuid4()),
        "profileId": str(uuid4()),
        "tradeId": trades[0],
        "membershipOrdinal": 0,
        "action": "swap.payment",
        "policyId": payment_policy["policyId"],
    }
    call(f"SELECT lifecycle.save_swap_profile('{catalog}',{lit(payment_profile)});")
    binding = query(
        f"SELECT binding_id FROM trading.swap_trade_revisions WHERE(catalog_id,trade_id,revision)=('{catalog}','{trades[0]}',1);"
    )

    def legacy(amount: str, ref: str, reverses=None):
        context = call(
            f"SELECT security.resolve_operation_context('{catalog}','2021-03-20',NULL);"
        )
        return managed(
            {
                "snapshotId": snapshot,
                "frameAt": "2021-01-15T08:00:00Z",
                "context": {
                    "contextId": context,
                    "asOf": at,
                    "businessDate": "2021-03-20",
                    "snapshotId": snapshot,
                },
                "target": {
                    "handler": "financial_swap",
                    "scopeId": trades[0],
                    "bindingId": binding,
                },
                "action": "swap.payment",
                "payment": {
                    "expectedRevision": 1,
                    "expectedVersion": version,
                    "determinationId": ids[0],
                    "amount": amount,
                    "currency": currency,
                    "effectiveAt": at,
                    "reference": ref,
                    "reversesId": reverses,
                },
            }
        )

    child = query(
        f"SELECT child_id FROM settlement_data.netting_attributions WHERE payment_id='{root}' AND revision=1 AND trade_id='{trades[0]}';"
    )
    try:
        legacy("300", "Synthetic refused child reversal", child)
    except RuntimeError as e:
        assert "netting_group_reversal_required" in str(e), str(e)
    else:
        raise AssertionError("Legacy writer reversed one child of a group")
    contested = command("record", detail(["-200", "230"], "30", "Synthetic contested"))

    def attempt(action: Callable[..., Any]):
        try:
            return ("ok", action())
        except RuntimeError as e:
            return ("refused", str(e))

    with ThreadPoolExecutor(max_workers=2) as pool:
        results = list(
            pool.map(
                attempt,
                [
                    lambda: native("record_cross_net", contested),
                    lambda: legacy("-200", "Synthetic gross competitor"),
                ],
            )
        )
    assert [kind for kind, _ in results].count("ok") == 1, results
    assert balances() in ([0, 0], [0, 230]), balances()
    assert any(
        code in text
        for kind, text in results
        if kind == "refused"
        for code in [
            "settlement_version_conflict",
            "netting_stale_preview",
            "settlement_overallocation",
            "settlement_allocation",
            "Select an observed payment of this profile's exact retained occurrence and source version.",
        ]
    ), results
    # Withdrawing an agreement blocks new applications but must not strand cash.
    withdrawn = {**terms, "expectedRevision": 1, "fromAt": at, "active": False}
    native("save_netting_agreement", command("agreement", withdrawn))
    remaining = balances()
    reverse_partial = detail([], "20", "Synthetic partial")
    reverse_partial.update(paymentId=partial["paymentId"], expectedPaymentRevision=1)
    result = managed(
        {
            "snapshotId": snapshot,
            "frameAt": "2021-01-15T08:00:00Z",
            "crossNet": {
                "asOf": at,
                "businessDate": "2021-03-20",
                "request": command("reverse", reverse_partial)["preview"],
            },
        }
    )["LIFECYCLE_SWAP_OUTCOME"]
    assert result["amount"] == "-20" and balances() == [
        remaining[0] - 100,
        remaining[1] + 120,
    ]
    old_fact = managed(
        {
            "snapshotId": snapshot,
            "frameAt": "2021-01-15T08:00:00Z",
            "crossNet": {
                "asOf": at,
                "businessDate": "2021-03-20",
                "request": command("agreement", terms)["preview"],
            },
        }
    )["LIFECYCLE_SWAP_OUTCOME"]
    assert (
        old_fact["acknowledged"]
        and old_fact["revision"] == 1
        and old_fact["currentRevision"] == 2
    )
    # References are scoped to the explicit cash source, including after an
    # agreement revision changes source. Equal reference/time never merges sources.
    trades, ids = book_pair()
    agreement = str(uuid4())
    terms = {
        **terms,
        "agreementId": agreement,
        "sourceId": str(uuid4()),
        "sourceCode": "synthetic_source_a",
        "sourceName": "Synthetic source A",
        "members": [{"tradeId": t, "revision": 1} for t in trades],
    }
    native("save_netting_agreement", command("agreement", terms))
    first_source = managed(
        {
            "snapshotId": snapshot,
            "frameAt": "2021-01-15T08:00:00Z",
            "crossNet": {
                "asOf": at,
                "businessDate": "2021-03-20",
                "request": command(
                    "record",
                    detail(["-100", "120"], "20", "Synthetic shared reference"),
                )["preview"],
            },
        }
    )["LIFECYCLE_SWAP_OUTCOME"]
    successor = {
        **terms,
        "expectedRevision": 1,
        "fromAt": at,
        "sourceId": str(uuid4()),
        "sourceCode": "synthetic_source_b",
        "sourceName": "Synthetic source B",
    }
    native("save_netting_agreement", command("agreement", successor))
    second = detail(["-100", "120"], "20", "Synthetic shared reference")
    second["agreementRevision"] = 2
    second_request = command("record", second)["preview"]
    second_source = managed(
        {
            "snapshotId": snapshot,
            "frameAt": "2021-01-15T08:00:00Z",
            "crossNet": {
                "asOf": at,
                "businessDate": "2021-03-20",
                "request": second_request,
            },
        }
    )["LIFECYCLE_SWAP_OUTCOME"]
    assert first_source["paymentId"] != second_source["paymentId"] and balances() == [
        -100,
        110,
    ]
    acknowledged = managed(
        {
            "snapshotId": snapshot,
            "frameAt": "2021-01-15T08:00:00Z",
            "crossNet": {
                "asOf": at,
                "businessDate": "2021-03-20",
                "request": second_request,
            },
        }
    )["LIFECYCLE_SWAP_OUTCOME"]
    assert (
        acknowledged["acknowledged"]
        and acknowledged["paymentId"] == second_source["paymentId"]
        and balances() == [-100, 110]
    )
    assert (
        query(
            f"SELECT count(*) FROM settlement_data.netting_payments WHERE agreement_id='{agreement}';"
        )
        == "2"
    )
    print(
        "PASS cash-source identity: equal references and times under separate sources retain distinct payments and retry outcomes",
        flush=True,
    )
    print(
        "PASS temporal and admission boundaries: pre-payment knowledge, revoked replay, original commit expiry, child reversal guard and shared legacy/group concurrency",
        flush=True,
    )
    print(
        "PASS cross-trade ledger: one cash root, native conservation, full/partial/zero discharge, replay, allocation-only amendment and exact reversal",
        flush=True,
    )


def checks(query: Callable[..., Any], manifest: dict[str, Any]):
    """Checks netting role permissions, then the swap and cross-trade checks.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        manifest: Preview manifest of the catalog, tenant and workspace.
    """
    common = {
        "ReadMarketData",
        "ReadTrades",
        "AmendTrade",
        "ReadPhysical",
        "ReadRecInventory",
        "ReadGasOwnedHoldings",
    }
    for role, capability in [
        ("netting_agreement_admin", "ManageNettingAgreements"),
        ("netting_operator", "RecordNetSettlements"),
    ]:
        installed = set(
            query(
                f"SELECT p.permission FROM security.role_permissions p JOIN security.roles r ON r.id=p.role_id WHERE r.code='{role}';"
            ).split()
        )
        assert installed == common | {capability}, (role, installed)
        assert (
            query(
                f"SELECT count(*) FROM security.role_grants g JOIN security.roles r ON r.id=g.role_id WHERE r.code='{role}';"
            )
            == "0"
        ), role
    print(
        "PASS netting roles: exact human trade-reader prerequisites, separate mutation capabilities and no automatic assignments",
        flush=True,
    )
    swaps(query, manifest, cross_trade_checks=cross)


def upgrade(query: Callable[..., Any], migration: Path):
    """Before 0452 applies: it refuses drifted swap state or cash helpers.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        migration: Migration file being applied; only 0452 is checked.
    """
    if migration.name.startswith("0452_"):
        from tools.assistant_context import check_guard

        for signature in (
            "settlement_data.swap_state(uuid,uuid)",
            "settlement_data.apply_swap_cash(uuid,uuid,uuid,integer,integer,uuid,timestamptz,jsonb,numeric,uuid,uuid,text,timestamptz,text,uuid,jsonb,text)",
        ):
            changes = [
                (f"ALTER FUNCTION {signature} STABLE;", signature),
                (f"GRANT EXECUTE ON FUNCTION {signature} TO PUBLIC;", signature),
                (
                    f"DO $$DECLARE d text=pg_get_functiondef('{signature}'::regprocedure);BEGIN EXECUTE replace(d,'AS $function$','AS $function$ /* synthetic drift */ ');END$$;",
                    signature,
                ),
            ]
            check_guard(
                query, migration.read_text(), "0452", "cross_net_upgrade", changes
            )


if __name__ == "__main__":
    main(checks, fixture_factory=fixture, before_migration=upgrade)
