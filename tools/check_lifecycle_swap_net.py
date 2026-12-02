"""Qualified gross/net swap actions reuse the existing native settlement ledger."""

import json
from collections.abc import Callable
from typing import Any
from uuid import uuid4


def checks(
    query: Callable[..., Any],
    manifest: dict[str, Any],
    call: Callable[..., Any],
    managed: Callable[[dict[str, Any]], dict[str, Any]],
    booking: dict[str, Any],
    occurrence: dict[str, int | str],
    determine_policy: dict[str, int | str],
    snapshot: str,
    calendar_source,
):
    """Checks swap net profile, lifecycle settlement and source boundaries.

    Args:
        query: Runs SQL on the owned database as its owner.
        manifest: Fixture manifest with the catalog and reference revision ids.
        call: Runs SQL in a trader's runtime context and returns its text result.
        managed: Runs a packet through the managed lifecycle swap check process
            and returns its booked, reviewed and outcome records.
        booking: Booking request of the swap whose net settlement is checked.
        occurrence: Determination profile command saved for each membership.
        determine_policy: Lifecycle action policy command the net policy copies.
        snapshot: Snapshot id the packets select.
        calendar_source: Market catalog whose revocation must refuse net actions.

    Raises:
        AssertionError: When a forged calculation or a repeated gross line is
            admitted.
    """
    catalog = manifest["catalogId"]

    def lit(value: dict[str, Any]):
        return "'" + json.dumps(value).replace("'", "''") + "'::jsonb"

    booked = managed(
        {"snapshotId": snapshot, "booking": {**booking, "operationId": str(uuid4())}}
    )["LIFECYCLE_SWAP_BOOKED"]
    trade = booked["tradeId"]
    binding = query(
        f"SELECT binding_id FROM trading.swap_trade_revisions WHERE(catalog_id,trade_id,revision)=('{catalog}','{trade}',1);"
    )
    for ordinal in (0, 1):
        profile = {
            **occurrence,
            "operationId": str(uuid4()),
            "profileId": str(uuid4()),
            "tradeId": trade,
            "membershipOrdinal": ordinal,
        }
        call(f"SELECT lifecycle.save_swap_profile('{catalog}',{lit(profile)});")
    source = call(
        f"SELECT security.resolve_operation_context('{catalog}','2021-01-15',NULL);"
    )
    packet = {
        "snapshotId": snapshot,
        "frameAt": "2021-01-15T08:00:00Z",
        "context": {
            "contextId": source,
            "asOf": "2021-01-15T08:00:00Z",
            "businessDate": "2021-01-15",
            "snapshotId": snapshot,
        },
        "target": {"handler": "financial_swap", "scopeId": trade, "bindingId": binding},
    }
    for ordinal in (0, 1):
        managed({**packet, "membershipOrdinal": ordinal})
        packet["context"] = {
            **packet["context"],
            "contextId": call(
                f"SELECT security.resolve_operation_context('{catalog}','2021-01-15',NULL);"
            ),
        }
    policy = {
        **determine_policy,
        "operationId": str(uuid4()),
        "policyId": str(uuid4()),
        "action": "swap.net",
    }
    call(f"SELECT lifecycle.save_policy('{catalog}',{lit(policy)});")
    profile = {
        "operationId": str(uuid4()),
        "profileId": str(uuid4()),
        "tradeId": trade,
        "expectedRevision": 0,
        "originRevision": 1,
        "action": "swap.net",
        "policyId": policy["policyId"],
        "policyRevision": 1,
        "referenceCatalogId": manifest["referenceCatalogId"],
        "referenceRevisionId": manifest["referenceRevisionId"],
        "currency": "usd",
        "decimalPlaces": 2,
        "roundingPolicy": "currency_minor_units_to_even_v1",
        "duePolicy": "swap_due_nominal_v1",
        "recognitionPolicy": "swap_completed_period_trading_pnl_v1",
        "correctionPolicy": "swap_explicit_correction_due_v1",
        "netPolicy": "explicit_same_due_swap_net_v1",
    }
    saved = json.loads(
        call(
            f"SELECT lifecycle.save_swap_net_profile('{catalog}',{lit(profile)})::text;"
        )
    )
    assert saved["revision"] == 1
    print(
        "PASS configured native swap net profile retains exact trade, currency and execution policy",
        flush=True,
    )
    assert (
        json.loads(
            call(
                f"SELECT lifecycle.save_swap_net_profile('{catalog}',{lit(profile)})::text;"
            )
        )
        == saved
    )
    publications = query(
        f"SELECT count(*) FROM trading.publications WHERE catalog_id='{catalog}';"
    )
    same = json.loads(
        call(
            f"SELECT lifecycle.save_swap_net_profile('{catalog}',{lit({**profile, 'operationId': str(uuid4())})})::text;"
        )
    )
    assert same["revision"] == 1 and not same["changed"]
    assert (
        query(
            f"SELECT count(*) FROM trading.publications WHERE catalog_id='{catalog}';"
        )
        == publications
    )
    currency = {
        "revision": {
            "catalogId": manifest["referenceCatalogId"],
            "revisionId": manifest["referenceRevisionId"],
        },
        "code": "usd",
    }
    ids = query(
        f"SELECT d.id FROM settlement_data.swap_determinations d JOIN settlement_data.swap_occurrences o ON(o.catalog_id,o.id)=(d.catalog_id,d.occurrence_id) WHERE(d.catalog_id,d.trade_id)=('{catalog}','{trade}') ORDER BY o.membership_ordinal;"
    ).splitlines()

    def balances():
        return query(
            f"SELECT string_agg((d.contribution-coalesce((SELECT sum(a.amount) FROM settlement_data.swap_payment_allocations a WHERE(a.catalog_id,a.determination_id)=(d.catalog_id,d.id)),0))::text,',' ORDER BY o.membership_ordinal) FROM settlement_data.swap_determinations d JOIN settlement_data.swap_occurrences o ON(o.catalog_id,o.id)=(d.catalog_id,d.occurrence_id) WHERE(d.catalog_id,d.trade_id)=('{catalog}','{trade}');"
        )

    # Independent ledger oracle: fixed -3 x100 and retained fixture fixing 3.5 x100.
    from fractions import Fraction as F

    assert list(map(F, balances().split(","))) == [-300, 350]
    reviewed_requests = []

    def record(
        version: int,
        amount: str | None,
        values: list[str],
        reference: str,
        reverses=None,
        expected_error: str | None = None,
    ):
        selected = {
            **packet,
            "action": "swap.net",
            "target": {**packet["target"], "handler": "financial_swap_net"},
            "context": {
                **packet["context"],
                "contextId": call(
                    f"SELECT security.resolve_operation_context('{catalog}','2021-01-15',NULL);"
                ),
            },
        }
        request = {
            "context": {
                "snapshotId": snapshot,
                "convention": "independent_side_financial_swap_v2",
                "knowledgeMode": "current",
                "contextId": None,
            },
            "tradeId": trade,
            "expectedRevision": 1,
            "expectedVersion": version,
            "currency": currency,
            "amount": amount,
            "allocations": [
                {"determinationId": i, "amount": value} for i, value in zip(ids, values)
            ],
            "policy": "explicit_same_due_swap_net_v1",
            "reversesId": reverses,
        }
        selected["net"] = {
            "preview": request,
            "effectiveAt": "2021-01-15T08:00:00Z",
            "reference": reference,
        }
        if expected_error:
            selected["expectedError"] = expected_error
        result = managed(selected)
        if expected_error:
            return None
        reviewed_requests.append(result["LIFECYCLE_SWAP_REVIEWED"])
        return result["LIFECYCLE_SWAP_OUTCOME"]

    first = record(2, "50", ["-300", "350"], "Synthetic net settlement")
    assert list(map(F, balances().split(","))) == [0, 0]
    reverse = record(3, None, [], "Synthetic full net reversal", first["paymentId"])
    reverse_payment = reverse["paymentId"]
    assert list(map(F, balances().split(","))) == [-300, 350]
    record(4, "20", ["-100", "120"], "Synthetic partial net settlement")
    assert list(map(F, balances().split(","))) == [-200, 230]
    zero = record(5, "0", ["-200", "200"], "Synthetic noncash discharge")
    assert zero["recordKind"] == "zero_net_discharge_v1" and list(
        map(F, balances().split(","))
    ) == [0, 30]
    record(6, None, [], "Synthetic noncash discharge reversal", zero["paymentId"])
    assert list(map(F, balances().split(","))) == [-200, 230]
    assert (
        query(
            f"SELECT count(*) FROM settlement_data.swap_cash_payments WHERE trade_id='{trade}';"
        )
        == "5"
    )
    assert (
        query(
            f"SELECT count(*) FROM settlement_data.swap_payment_allocations WHERE trade_id='{trade}';"
        )
        == "10"
    )
    print(
        "PASS shared net lifecycle: gross settlement, exact reversal, partial cash, zero discharge, first-outcome retry and unchanged financial sequence on acknowledgements",
        flush=True,
    )
    for cash, lines, code in [
        ("31", ["-200", "230"], "settlement_net_allocation"),
        ("29", ["-201", "230"], "settlement_net_allocation"),
        ("231", ["1", "230"], "settlement_net_allocation"),
    ]:
        record(7, cash, lines, "Synthetic refused net", expected_error=code)
    # Independent native admission: a forged calculation cannot hide behind
    # an otherwise acknowledged old financial snapshot or its unchanged hash.
    from copy import deepcopy

    first_request = deepcopy(reviewed_requests[0])
    first_request["operationId"] = str(uuid4())
    source = first_request["context"]
    first_request["context"] = {
        "contextId": source["contextId"],
        "asOf": "2021-01-15T08:00:00.000000Z",
        "businessDate": "2021-01-15",
    }
    calculation = {
        "contextId": source["contextId"],
        "amount": "50",
        "allocations": [
            {"determination": i, "amount": value}
            for i, value in zip(ids, ["-300", "350"])
        ],
    }

    def native(body: dict[str, Any], derived: dict[str, Any]):
        return call(
            f"SELECT security.admit_trading_business_source('{catalog}','{source['contextId']}','2021-01-15T08:00:00Z','2021-01-15');"
            f"SELECT lifecycle.record_swap_net_action('{catalog}',{lit(body)},lifecycle.capture_action_authority('{catalog}','swap.net',{lit(body)}),{lit(derived)})::text;"
        )

    accepted = json.loads(native(first_request, calculation).splitlines()[-1])
    assert (
        accepted["paymentId"] == first["paymentId"] and accepted["currentVersion"] == 7
    )
    from tools.lifecycle_calendar_fixture import check_calendar_authority

    retained = json.loads(
        query(
            f"SELECT request FROM lifecycle.commands WHERE(catalog_id,operation_id)=('{catalog}','{first_request['operationId']}');"
        )
    )
    check_calendar_authority(
        query,
        manifest,
        calendar_source,
        [
            (
                label,
                (
                    f"SELECT security.admit_trading_business_source('{catalog}','{source['contextId']}','2021-01-15T08:00:00Z','2021-01-15');"
                    f"SELECT lifecycle.record_swap_net_action('{catalog}',{lit(body)},clock_timestamp()+interval '30 seconds',{lit(calculation)})"
                ),
            )
            for label, body in (
                ("committed net retry", retained),
                ("new net settlement", {**retained, "operationId": str(uuid4())}),
            )
        ],
    )
    assert json.loads(native(first_request, calculation).splitlines()[-1]) == accepted

    for body, derived, code in [
        (
            dict(first_request, operationId=str(uuid4())),
            dict(calculation, amount="51"),
            "lifecycle_native_calculation",
        ),
        (
            dict(first_request, operationId=str(uuid4())),
            dict(
                calculation,
                allocations=[
                    {"determination": ids[0], "amount": "-301"},
                    {"determination": ids[1], "amount": "351"},
                ],
            ),
            "lifecycle_native_calculation",
        ),
    ]:
        try:
            native(body, derived)
        except RuntimeError as error:
            assert code in str(error), str(error)
        else:
            raise AssertionError("Expected " + code)
    assert (
        query(
            f"SELECT count(*) FROM settlement_data.swap_cash_payments WHERE trade_id='{trade}';"
        )
        == "5"
    )
    assert (
        query(
            f"SELECT count(*) FROM settlement_data.swap_payment_allocations WHERE trade_id='{trade}';"
        )
        == "10"
    )
    duplicate = deepcopy(first_request)
    duplicate["operationId"] = str(uuid4())
    duplicate["selection"]["net"]["preview"]["allocations"].append(
        deepcopy(duplicate["selection"]["net"]["preview"]["allocations"][0])
    )
    try:
        native(duplicate, calculation)
    except RuntimeError as error:
        assert "lifecycle_native_calculation" in str(error), str(error)
    else:
        raise AssertionError(
            "A repeated selected gross line was erased by native set comparison."
        )
    fresh = record(7, "50", ["-300", "350"], "Synthetic net settlement")
    assert (
        fresh["paymentId"] == first["paymentId"]
        and fresh["version"] == 3
        and fresh["currentVersion"] == 7
    )
    fresh_reversal = record(
        7, None, [], "Synthetic full net reversal", first["paymentId"]
    )
    assert (
        fresh_reversal["paymentId"] == reverse_payment
        and fresh_reversal["version"] == 4
        and fresh_reversal["currentVersion"] == 7
    )
    assert (
        query(
            f"SELECT count(*) FROM settlement_data.swap_cash_payments WHERE trade_id='{trade}';"
        )
        == "5"
    )
    assert (
        query(
            f"SELECT count(*) FROM settlement_data.swap_payment_allocations WHERE trade_id='{trade}';"
        )
        == "10"
    )
    record(
        7,
        "51",
        ["-300", "351"],
        "Synthetic net settlement",
        expected_error="settlement_payment_evidence_conflict",
    )
    record(
        -1,
        "50",
        ["-300", "350"],
        "Synthetic net settlement",
        expected_error="lifecycle_input",
    )
    spaced = record(7, "50", ["-300", "350"], "  Synthetic net settlement  ")
    assert spaced["paymentId"] == first["paymentId"] and spaced["currentVersion"] == 7
    # PostgreSQL btrim removes U+0020 only. Tabs remain part of the observed key.
    tabbed = record(7, "20", ["-10", "30"], "\tSynthetic net settlement\t")
    assert tabbed["paymentId"] != first["paymentId"] and tabbed["version"] == 8
    assert list(map(F, balances().split(","))) == [-190, 200]
    assert (
        query(
            f"SELECT count(*) FROM settlement_data.swap_cash_payments WHERE trade_id='{trade}';"
        )
        == "6"
    )
    assert (
        query(
            f"SELECT count(*) FROM settlement_data.swap_payment_allocations WHERE trade_id='{trade}';"
        )
        == "12"
    )
    # A settings acknowledgement of A after B never makes A current again.
    alternative = {
        **policy,
        "operationId": str(uuid4()),
        "policyId": str(uuid4()),
        "mode": "manual",
    }
    call(f"SELECT lifecycle.save_policy('{catalog}',{lit(alternative)});")
    changed = {
        **profile,
        "operationId": str(uuid4()),
        "expectedRevision": 1,
        "policyId": alternative["policyId"],
    }
    assert (
        json.loads(
            call(
                f"SELECT lifecycle.save_swap_net_profile('{catalog}',{lit(changed)})::text;"
            )
        )["revision"]
        == 2
    )
    prior = json.loads(
        call(
            f"SELECT lifecycle.save_swap_net_profile('{catalog}',{lit({**profile, 'operationId': str(uuid4()), 'expectedRevision': 2})})::text;"
        )
    )
    assert (
        prior["acknowledgedRevision"] == 1
        and prior["currentRevision"] == 2
        and not prior["changed"]
        and prior["semanticAcknowledgement"]
    )
    print(
        "PASS net source and acknowledgement boundaries: exact native gross lines, old snapshot after later cash, explicit settings A/B/A and no new allocations",
        flush=True,
    )
