"""Exact saved swap lifecycle profiles against native owned period metadata."""

import json
import os
import subprocess
import time
from collections.abc import Callable
from concurrent.futures import ThreadPoolExecutor
from copy import deepcopy
from pathlib import Path
from typing import Any
from uuid import uuid4

from tools.check_futures_margin_adoption import successor_grants
from tools.check_index_fixings import RULE
from tools.check_lifecycle_actions import upgrade_checks as action_upgrade_checks
from tools.check_reference_editing import main
from tools.close_session_fixture import sql_session
from tools.lifecycle_calendar_fixture import (
    check_calendar_authority,
    independent_calendar,
)
from tools.preview_fixture import (
    catalogue_fixture,
    identity,
    trade_booking,
    trading_fixture,
)
from tools.preview_fixture import fixture as baseline
from tools.synthetic_side_calendars import all_dates_policy, side_calendar_policy


def upgrade_checks(query: Callable[..., Any], migration: Path):
    """Runs action upgrade checks and guards the swap task source migration.

    Args:
        query: Runs SQL on the preview database and returns its text result.
        migration: Migration about to be applied; the guard checks run for 0289.
    """
    action_upgrade_checks(query, migration)
    if migration.name != "0289_lifecycle_swap_task_sources.sql":
        return
    from tools.assistant_context import check_guard

    for signature in (
        "automation.create_lifecycle_job(uuid,jsonb)",
        "automation.require_lifecycle_settings(automation.lifecycle_profiles)",
    ):
        changes = [
            (change, signature)
            for change in (
                f"ALTER FUNCTION {signature} SET work_mem='64kB';",
                f"ALTER FUNCTION {signature} STRICT;",
                f"ALTER FUNCTION {signature} LEAKPROOF;",
                f"ALTER FUNCTION {signature} PARALLEL SAFE;",
                f"ALTER FUNCTION {signature} STABLE;",
                f"ALTER FUNCTION {signature} SECURITY INVOKER;",
                f"GRANT EXECUTE ON FUNCTION {signature} TO PUBLIC;",
                f"GRANT EXECUTE ON FUNCTION {signature} TO openetrm_runtime WITH GRANT OPTION;",
                f"ALTER FUNCTION {signature} OWNER TO CURRENT_USER;",
                f"DO $$DECLARE d text=pg_get_functiondef('{signature}'::regprocedure);BEGIN EXECUTE replace(d,'AS $function$','AS $function$ /* synthetic drift */ ');END$$;",
                f"UPDATE pg_proc SET provariadic='uuid'::regtype WHERE oid='{signature}'::regprocedure;",
                f"UPDATE pg_proc SET proargmodes=array_fill('i'::\"char\",ARRAY[{signature.count(',') + 1}]) WHERE oid='{signature}'::regprocedure;",
                f"UPDATE pg_proc SET proargnames=ARRAY['synthetic_changed']::text[] WHERE oid='{signature}'::regprocedure;",
            )
        ]
        check_guard(
            query,
            migration.read_text(),
            migration.name[:4],
            "lifecycle_swap_task_source_upgrade",
            changes,
        )


def fixture(root: Path):
    """Returns the preview fixture with fixing frames included.

    Args:
        root: Repository root that holds the fixture sources.

    Returns:
        The reference, market and security SQL and manifest of the preview
            fixture.
    """
    return baseline(root, fixing_frames=True)


def checks(
    query: Callable[..., Any],
    manifest: dict[str, Any],
    economic_worker: Callable[[Any, dict[str, Any], Path, Any, dict[str, Any]], Any]
    | None = None,
    *,
    schedule_only: bool = False,
    cross_trade_checks: Callable[
        [
            Any,
            dict[str, Any],
            Any,
            Any,
            dict[str, Any],
            dict[str, Any],
            dict[str, Any],
            Any,
            Any,
        ],
        Any,
    ]
    | None = None,
):
    """Checks swap lifecycle settings, snapshots, status receipts and reversals.

    Args:
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview fixture manifest with the catalog, tenant and workspace.
        economic_worker: Runs the economic projection packet in place of the
            native check; called with the query, manifest, packet path, native
            runner and packet.
        schedule_only: Whether to stop after the scheduled determination checks.
        cross_trade_checks: Runs cross-trade checks on the prepared booking and
            then stops.

    Raises:
        AssertionError: When the owned status writer never reaches its
            publication fence.
        RuntimeError: When the native lifecycle check project exits with an
            error.
    """
    catalog, tenant, workspace = (
        manifest[k] for k in ("catalogId", "tenantId", "workspaceId")
    )
    query(trading_fixture(catalog))
    query(f"SELECT security.initialize_operating_policies('{tenant}','{workspace}');")
    issuer = "https://preview.invalid"
    query(catalogue_fixture(manifest, issuer))

    def lit(value: dict[str, Any]):
        return "'" + json.dumps(value).replace("'", "''") + "'::jsonb"

    def call(sql: str, profile: str = "trader"):
        token = query(
            "SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
            f"'{issuer}','{profile}','human_interactive','{tenant}','{workspace}',NULL,'preview_runtime',60);"
        )
        return query(
            f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{token}');{sql}COMMIT;"
        )

    def reject(body: dict[str, int | str], code: str):
        try:
            call(f"SELECT lifecycle.save_swap_profile('{catalog}',{lit(body)});")
        except RuntimeError as error:
            assert code in str(error), str(error)
        else:
            raise AssertionError("Expected " + code)

    calendar_source, calendar_reference = independent_calendar(query, manifest)
    snapshot = str(uuid4())
    period = {
        "currency": "usd",
        "deliveryFrom": "2021-01-01",
        "deliveryTo": "2021-02-01",
        "paymentSchedule": RULE,
    }
    booking = dict(
        operationId=str(uuid4()),
        snapshotId=snapshot,
        bookId="d1000000-0000-0000-0000-000000000001",
        definitionRevisionId=manifest["revisionId"],
        convention="independent_side_financial_swap_v2",
        knowledgeMode="current",
        quantity="100",
        fixedCoefficient="-1",
        discounting=False,
        commodity="test_gas",
        fixed=dict(
            **period, price="3", calendarPolicy=all_dates_policy(observation=False)
        ),
        floating=dict(
            **period,
            calendarPolicy=side_calendar_policy(
                calendar_reference, delivery=True, observation=True, payment=True
            ),
            curve="base_forward",
            index="test_price",
            resetFrequency="monthly",
            averagingMethod="none",
            spread="0",
            settlement={
                "mode": "curve_target",
                "index": None,
                "projectionPolicy": None,
            },
        ),
        **trade_booking(),
    )
    host = query("SHOW unix_socket_directories;")
    path = Path(host) / "lifecycle-swap-check.json"

    def managed(packet: dict[str, Any]):
        path.write_text(json.dumps(dict(manifest=manifest, host=host, **packet)))
        path.chmod(0o600)
        checked = subprocess.run(
            [
                os.environ.get("DOTNET", "dotnet"),
                "run",
                "--no-build",
                "--no-restore",
                "--project",
                "tests/OpenEtrm.Api.Checks",
                "--",
                "--lifecycle-swap-native",
                str(path),
            ],
            cwd=Path(__file__).resolve().parents[1],
            capture_output=True,
            text=True,
            timeout=90,
            check=False,
        )
        if checked.returncode:
            raise RuntimeError(checked.stdout + checked.stderr)
        for line in checked.stdout.splitlines():
            if line.startswith("PASS "):
                print(line, flush=True)
        return {
            key: json.loads(line[len(key) + 1 :])
            for line in checked.stdout.splitlines()
            for key in [
                "LIFECYCLE_SWAP_BOOKED",
                "LIFECYCLE_SWAP_REVIEWED",
                "LIFECYCLE_SWAP_OUTCOME",
            ]
            if line.startswith(key + " ")
        }

    booked = managed({"snapshotId": snapshot, "booking": booking})[
        "LIFECYCLE_SWAP_BOOKED"
    ]
    policy = {
        "operationId": str(uuid4()),
        "policyId": str(uuid4()),
        "expectedRevision": 0,
        "action": "swap.determine",
        "mode": "review",
        "fromAt": "2020-01-01T00:00:00Z",
        "untilAt": "2022-01-01T00:00:00Z",
        "implementation": "explicit_lifecycle_action_policy_v1",
    }
    call(f"SELECT lifecycle.save_policy('{catalog}',{lit(policy)});")
    profile = {
        "operationId": str(uuid4()),
        "profileId": str(uuid4()),
        "tradeId": booked["tradeId"],
        "expectedRevision": 0,
        "originRevision": 1,
        "action": "swap.determine",
        "policyId": policy["policyId"],
        "policyRevision": 1,
        "membershipOrdinal": 1,
        "paymentOrdinal": 0,
        "deliveryFrom": "2021-01-01",
        "deliveryTo": "2021-02-01",
        "referenceCatalogId": manifest["referenceCatalogId"],
        "referenceRevisionId": manifest["referenceRevisionId"],
        "currency": "usd",
        "decimalPlaces": 2,
        "roundingPolicy": "currency_minor_units_to_even_v1",
        "duePolicy": "swap_due_nominal_v1",
        "recognitionPolicy": "swap_completed_period_trading_pnl_v1",
        "correctionPolicy": "swap_explicit_correction_due_v1",
    }
    first = json.loads(
        call(f"SELECT lifecycle.save_swap_profile('{catalog}',{lit(profile)})::text;")
    )
    assert (
        json.loads(
            call(
                f"SELECT lifecycle.save_swap_profile('{catalog}',{lit(profile)})::text;"
            )
        )
        == first
    )
    publications = query(
        f"SELECT count(*) FROM trading.publications WHERE catalog_id='{catalog}';"
    )
    acknowledged = json.loads(
        call(
            f"SELECT lifecycle.save_swap_profile('{catalog}',{lit({**profile, 'operationId': str(uuid4())})})::text;"
        )
    )
    assert acknowledged["revision"] == first["revision"] == 1
    assert (
        query(
            f"SELECT count(*) FROM trading.publications WHERE catalog_id='{catalog}';"
        )
        == publications
    )
    for changed, code in [
        ({"paymentOrdinal": 1}, "lifecycle_swap_occurrence"),
        ({"currency": "absent"}, "lifecycle_swap_occurrence"),
        ({"decimalPlaces": 3}, "settlement_rounding"),
        ({"expectedRevision": "0"}, "lifecycle_input"),
    ]:
        reject({**profile, "operationId": str(uuid4()), **changed}, code)
    next_policy = {
        **policy,
        "operationId": str(uuid4()),
        "policyId": str(uuid4()),
        "mode": "manual",
    }
    call(f"SELECT lifecycle.save_policy('{catalog}',{lit(next_policy)});")
    changed_profile = {
        **profile,
        "operationId": str(uuid4()),
        "expectedRevision": 1,
        "policyId": next_policy["policyId"],
    }
    call(f"SELECT lifecycle.save_swap_profile('{catalog}',{lit(changed_profile)});")
    acknowledged = json.loads(
        call(
            f"SELECT lifecycle.save_swap_profile('{catalog}',{lit({**profile, 'operationId': str(uuid4()), 'expectedRevision': 2})})::text;"
        )
    )
    assert (
        acknowledged["acknowledgedRevision"] == 1
        and acknowledged["currentRevision"] == 2
        and acknowledged["semanticAcknowledgement"]
        and not acknowledged["changed"]
    )
    call(
        f"SELECT lifecycle.finish_command('{catalog}','{profile['operationId']}','swap_profile',{lit(profile)},'AmendTrade',clock_timestamp()+interval '20 seconds');"
    )
    source = call(
        f"SELECT security.resolve_operation_context('{catalog}','2021-01-15',NULL);"
    )
    binding = query(
        f"SELECT binding_id FROM trading.swap_trade_revisions WHERE(catalog_id,trade_id,revision)=('{catalog}','{booked['tradeId']}',1);"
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
        "target": {
            "handler": "financial_swap",
            "scopeId": booked["tradeId"],
            "bindingId": binding,
        },
    }
    if cross_trade_checks is not None:
        cross_trade_checks(
            query,
            manifest,
            call,
            managed,
            booking,
            profile,
            policy,
            snapshot,
            calendar_source,
        )
        return
    if schedule_only:
        scheduled_checks(
            query, manifest, call, managed, booking, profile, policy, snapshot
        )
        return
    original = managed({**packet, "expectedVersion": 1, "expectedCurrentVersion": 1})[
        "LIFECYCLE_SWAP_REVIEWED"
    ]
    status = json.loads(
        call(
            f"SELECT settlement_data.swap_operation_status('{catalog}','{original['operationId']}')::text;"
        )
    )
    assert (
        status["found"]
        and status["operationId"] == original["operationId"]
        and status["tradeId"] == booked["tradeId"]
    )
    assert json.loads(
        call(
            f"SELECT settlement_data.swap_operation_status('{catalog}','{original['operationId']}')::text;",
            "risk",
        )
    ) == {"found": False}
    calculation = json.loads(
        query(
            "SELECT jsonb_build_object('contextId',d.context_id,'contractualDue',to_char(o.contractual_due AT TIME ZONE 'UTC','YYYY-MM-DD\"T\"HH24:MI:SS.US\"Z\"'),"
            "'completionAt',to_char(o.completion_at AT TIME ZONE 'UTC','YYYY-MM-DD\"T\"HH24:MI:SS.US\"Z\"'),'completionPolicy',o.completion_policy,"
            "'contractHash',o.contract_hash,'inputHash',d.input_hash,'total',d.rounded_total::text,'numerator',d.exact_numerator::text,'denominator',d.exact_denominator::text,'evidence',d.evidence)::text "
            "FROM settlement_data.swap_determinations d JOIN settlement_data.swap_occurrences o ON(o.catalog_id,o.id)=(d.catalog_id,d.occurrence_id) "
            f"WHERE(d.catalog_id,d.trade_id)=('{catalog}','{booked['tradeId']}');"
        )
    )
    racing = {**original, "operationId": str(uuid4())}
    application = "synthetic_swap_status_" + uuid4().hex
    with ThreadPoolExecutor(max_workers=1) as pool:
        writing = pool.submit(
            call,
            f"SET application_name='{application}';SELECT security.admit_trading_business_source('{catalog}','{source}','2021-01-15T08:00:00Z','2021-01-15');"
            f"DO $race$DECLARE until_at timestamptz=lifecycle.capture_action_authority('{catalog}','swap.determine',{lit(racing)});BEGIN "
            f"PERFORM pg_advisory_xact_lock(730849102);PERFORM pg_sleep(2);PERFORM lifecycle.determine_swap_action('{catalog}',{lit(racing)},until_at,{lit(calculation)});END$race$;",
        )
        deadline = time.monotonic() + 10
        while (
            query(
                f"SELECT count(*) FROM pg_stat_activity WHERE application_name='{application}' AND wait_event='PgSleep';"
            )
            != "1"
        ):
            if time.monotonic() > deadline:
                raise AssertionError(
                    "The owned status writer did not reach its publication fence"
                )
            time.sleep(0.02)
        reconciled = json.loads(
            call(
                f"SELECT settlement_data.swap_operation_status('{catalog}','{racing['operationId']}')::text;"
            )
        )
        writing.result()
    assert (
        reconciled["found"]
        and reconciled["operationId"] == racing["operationId"]
        and reconciled["tradeId"] == booked["tradeId"]
    ), "A negative status escaped an in-flight earlier settlement request"
    print(
        "PASS retained swap status: exact actor receipt and negative lookup serialized with an in-flight authorized producer",
        flush=True,
    )
    with successor_grants(query, manifest, "trader", "ReadMarketData"):
        managed({"status": {"operationId": original["operationId"], "expire": True}})
        managed({"status": {"operationId": original["operationId"], "expire": False}})

    def counts():
        return query(
            f"SELECT(SELECT count(*) FROM settlement_data.swap_determinations WHERE trade_id='{booked['tradeId']}')::text||':'||(SELECT count(*) FROM settlement_data.swap_cash_payments WHERE trade_id='{booked['tradeId']}')::text||':'||(SELECT count(*) FROM settlement_data.swap_payment_allocations WHERE trade_id='{booked['tradeId']}')::text||':'||(SELECT count(*) FROM settlement_data.swap_commands WHERE trade_id='{booked['tradeId']}' AND acknowledged_operation_id IS NULL)::text;"
        )

    assert counts() == "1:0:0:1"
    old = identity("7", 5000000)
    pins = next(
        f["observationIds"]
        for f in manifest["frames"]
        if f["at"] == "2021-01-15T08:00:00Z"
    )
    current = packet
    for n, value in [(2, "3.6"), (3, "3.6")]:
        correction = str(uuid4())
        query(
            f"INSERT INTO market_data.observations SELECT catalog_id,'{correction}',definition_revision_id,series_id,reference_catalog_id,reference_revision_id,source_code,source_event_id,'{n}',role,publication_state,observed_at,clock_timestamp(),{value},id FROM market_data.observations WHERE(catalog_id,id)=('{catalog}','{old}');"
        )
        pins = [correction if p == old else p for p in pins]
        old = correction
        latest = call(
            f"SELECT security.resolve_operation_context('{catalog}','2021-01-15',NULL);"
        )
        current = {
            **packet,
            "snapshotId": str(uuid4()),
            "selectedObservations": pins,
            "correctionDueAt": f"2021-01-{14 + n:02}T08:00:00Z",
            "context": {**packet["context"], "contextId": latest},
            "expectedVersion": n,
            "expectedCurrentVersion": n,
        }
        current["context"]["snapshotId"] = current["snapshotId"]
        managed(current)
        assert counts() == f"{n}:0:0:{n}"
        publications = query(
            f"SELECT count(*) FROM trading.publications WHERE catalog_id='{catalog}';"
        )
        managed(
            {
                **packet,
                "reviewedRequest": original,
                "expectedVersion": 1,
                "expectedCurrentVersion": n,
            }
        )
        assert (
            counts() == f"{n}:0:0:{n}"
            and query(
                f"SELECT count(*) FROM trading.publications WHERE catalog_id='{catalog}';"
            )
            == publications
        )
    malformed = deepcopy(original)
    malformed["selection"]["determination"]["expectedVersion"] = -1
    managed(
        {**packet, "reviewedRequest": malformed, "expectedError": "lifecycle_input"}
    )
    latest = query(
        f"SELECT id FROM settlement_data.swap_determinations WHERE trade_id='{booked['tradeId']}' ORDER BY ordinal LIMIT 1;"
    )
    payment_policy = {
        **policy,
        "operationId": str(uuid4()),
        "policyId": str(uuid4()),
        "action": "swap.payment",
    }
    call(f"SELECT lifecycle.save_policy('{catalog}',{lit(payment_policy)});")
    call(
        f"SELECT lifecycle.save_swap_profile('{catalog}',{lit({**profile, 'operationId': str(uuid4()), 'profileId': str(uuid4()), 'action': 'swap.payment', 'policyId': payment_policy['policyId']})});"
    )
    old_payment_context = call(
        f"SELECT security.resolve_operation_context('{catalog}','2021-01-20',NULL);"
    )
    payment = {
        "expectedRevision": 1,
        "expectedVersion": 3,
        "determinationId": latest,
        "amount": "100",
        "currency": original["selection"]["determination"]["preview"]["currency"],
        "effectiveAt": "2021-01-20T08:00:00Z",
        "reference": "Synthetic observed cash 1",
        "reversesId": None,
    }
    paid_packet = {
        **current,
        "action": "swap.payment",
        "payment": payment,
        "context": {
            **current["context"],
            "contextId": old_payment_context,
            "asOf": "2021-01-20T08:00:00Z",
            "businessDate": "2021-01-20",
        },
        "expectedVersion": 4,
        "expectedCurrentVersion": 4,
    }
    paid_result = managed(paid_packet)
    assert counts() == "3:1:1:4"
    paid_request = json.loads(
        query(
            f"SELECT request FROM lifecycle.commands WHERE(catalog_id,operation_id)=('{catalog}','{paid_result['LIFECYCLE_SWAP_REVIEWED']['operationId']}');"
        )
    )
    check_calendar_authority(
        query,
        manifest,
        calendar_source,
        [
            (
                "profile read",
                f"SELECT lifecycle.read_swap_profile('{catalog}','{booked['tradeId']}','swap.payment','{paid_request['selection']['profileId']}',1,'{old_payment_context}','2021-01-20T08:00:00Z','2021-01-20')",
            ),
            *[
                (
                    label,
                    f"SELECT security.admit_trading_business_source('{catalog}','{old_payment_context}','2021-01-20T08:00:00Z','2021-01-20');SELECT lifecycle.record_swap_payment_action('{catalog}',{lit(body)},clock_timestamp()+interval '30 seconds')",
                )
                for label, body in (
                    ("committed payment retry", paid_request),
                    ("new payment", {**paid_request, "operationId": str(uuid4())}),
                )
            ],
        ],
    )
    assert (
        managed(paid_packet)["LIFECYCLE_SWAP_OUTCOME"]["paymentId"]
        == paid_result["LIFECYCLE_SWAP_OUTCOME"]["paymentId"]
    )
    after_payment = call(
        f"SELECT security.resolve_operation_context('{catalog}','2021-01-21',NULL);"
    )
    later_payment = {
        **paid_packet,
        "payment": {**payment, "expectedVersion": 4},
        "context": {
            **paid_packet["context"],
            "contextId": after_payment,
            "asOf": "2021-01-21T08:00:00Z",
            "businessDate": "2021-01-21",
        },
    }
    publications = query(
        f"SELECT count(*) FROM trading.publications WHERE catalog_id='{catalog}';"
    )
    managed(later_payment)
    assert counts() == "3:1:1:4"
    assert (
        query(
            f"SELECT count(*) FROM trading.publications WHERE catalog_id='{catalog}';"
        )
        == publications
    )
    managed(
        {
            **later_payment,
            "payment": {**later_payment["payment"], "amount": "101"},
            "expectedError": "settlement_payment_evidence_conflict",
        }
    )
    assert counts() == "3:1:1:4"
    managed(
        {
            **packet,
            "history": True,
            "paymentCount": 0,
            "determinationCount": 0,
            "bookId": booking["bookId"],
        }
    )
    future_known = call(
        f"SELECT security.resolve_operation_context('{catalog}','2021-01-14',NULL);"
    )
    history = {
        **current,
        "history": True,
        "paymentCount": 1,
        "determinationCount": 3,
        "future": True,
        "futureDeterminations": True,
        "bookId": booking["bookId"],
        "context": {
            **current["context"],
            "contextId": future_known,
            "asOf": "2021-01-14T08:00:00Z",
            "businessDate": "2021-01-14",
        },
    }
    managed(history)
    actual = json.loads(
        call(
            f"SELECT security.use_market_context('{catalog}','{future_known}');SELECT security.use_trading_context('{catalog}','2021-01-14T08:00:00Z','2021-01-14'::date);SELECT settlement_data.swap_state('{catalog}','{booked['tradeId']}')::text;"
        )
    )
    assert actual["determinations"] == [] and actual["payments"] == [], (
        "Actual opening paid recognition consumed future-effective known facts."
    )
    fixed_profile = {
        **profile,
        "operationId": str(uuid4()),
        "profileId": str(uuid4()),
        "membershipOrdinal": 0,
    }
    call(f"SELECT lifecycle.save_swap_profile('{catalog}',{lit(fixed_profile)});")
    sql_session(
        query,
        manifest,
        "synthetic_economic_close",
        "test_business",
        "16:00",
        ["base_forward"],
        [],
    )
    economic_source = call(
        f"SELECT security.resolve_operation_context('{catalog}','2021-01-15',NULL);"
    )
    economic_packet = {
        **current,
        "economicProjection": True,
        "session": "synthetic_economic_close",
        "bookId": booking["bookId"],
        "context": {**current["context"], "contextId": economic_source},
    }
    if economic_worker is None:
        managed(economic_packet)
    else:
        economic_worker(query, manifest, path, managed, economic_packet)
    quantity = {
        "revision": {
            "catalogId": manifest["referenceCatalogId"],
            "revisionId": manifest["referenceRevisionId"],
        },
        "code": "test_gas_quantity",
    }
    periods = [("2021-01-01", "2021-02-01"), ("2021-02-01", "2021-03-01")]

    def side(fixed):
        native_periods = []
        for start, end in periods:
            terms = {
                **(booking["fixed"] if fixed else booking["floating"]),
                "deliveryFrom": start,
                "deliveryTo": end,
            }
            terms.pop("calendarPolicy")
            native_periods.append(
                {
                    "amount": "100",
                    "fixed": terms if fixed else None,
                    "floating": None if fixed else terms,
                }
            )
        return {
            "calendarPolicy": all_dates_policy(observation=not fixed),
            "basis": "period_total",
            "quantity": quantity,
            "amount": None,
            "allocation": None,
            "priceApplication": "period_average_times_quantity_v1",
            "power": None,
            "periods": native_periods,
        }

    scheduled = {
        **booking,
        "operationId": str(uuid4()),
        "quantity": None,
        "fixedCoefficient": None,
        "fixed": None,
        "floating": None,
        "swapType": "scheduled_financial_swap",
        "firstCoefficient": "-1",
        "scheduled": {
            "implementation": "whole_term_scheduled_financial_swap_v1",
            "first": side(True),
            "second": side(False),
        },
    }
    multi = managed({"snapshotId": snapshot, "booking": scheduled})[
        "LIFECYCLE_SWAP_BOOKED"
    ]
    profiles = []
    for ordinal, (start, end) in enumerate(periods):
        occurrence = {
            **profile,
            "operationId": str(uuid4()),
            "profileId": str(uuid4()),
            "tradeId": multi["tradeId"],
            "paymentOrdinal": ordinal,
            "deliveryFrom": start,
            "deliveryTo": end,
        }
        call(f"SELECT lifecycle.save_swap_profile('{catalog}',{lit(occurrence)});")
        profiles.append(occurrence["profileId"])
    multi_source = call(
        f"SELECT security.resolve_operation_context('{catalog}','2021-01-15',NULL);"
    )
    multi_binding = query(
        f"SELECT binding_id FROM trading.swap_trade_revisions WHERE(catalog_id,trade_id,revision)=('{catalog}','{multi['tradeId']}',1);"
    )
    managed(
        {
            **packet,
            "context": {**packet["context"], "contextId": multi_source},
            "target": {
                "handler": "financial_swap",
                "scopeId": multi["tradeId"],
                "bindingId": multi_binding,
            },
            "profileIds": profiles,
        }
    )
    assert (
        query(
            "SELECT bool_and(NOT has_function_privilege('preview_runtime',p.oid,'EXECUTE')) FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace WHERE(n.nspname,p.proname) IN(('settlement_data','determine_swap'),('security','record_swap_cash'),('security','record_swap_net'));"
        )
        == "t"
    )
    print(
        "PASS accepted swap snapshots: old source after later corrections, same-price changed lineage, no publication or financial sequence on acknowledgement",
        flush=True,
    )
    print(
        "PASS native swap lifecycle settings: exact period ordinal/quote currency, idempotent financial configuration, stable publication and final source admission",
        flush=True,
    )
    original_payment = query(
        f"SELECT id FROM settlement_data.swap_cash_payments WHERE trade_id='{booked['tradeId']}' ORDER BY cash_at LIMIT 1;"
    )
    reversal_source = call(
        f"SELECT security.resolve_operation_context('{catalog}','2021-01-21',NULL);"
    )
    reversal = {
        **later_payment,
        "context": {**later_payment["context"], "contextId": reversal_source},
        "payment": {
            **payment,
            "expectedVersion": 4,
            "amount": "-100",
            "effectiveAt": "2021-01-21T08:00:00Z",
            "reference": "Synthetic original cash reversal",
            "reversesId": original_payment,
        },
        "expectedVersion": 5,
        "expectedCurrentVersion": 5,
        "checkReversalChoice": original_payment,
    }
    managed(reversal)
    assert counts() == "3:2:2:5"
    print(
        "PASS shared single-payment reversal: exact original choice, signed opposite amount and one restored gross balance",
        flush=True,
    )
    from tools.check_lifecycle_swap_net import checks as net_checks

    net_checks(
        query,
        manifest,
        call,
        managed,
        booking,
        profile,
        policy,
        snapshot,
        calendar_source,
    )
    scheduled_checks(query, manifest, call, managed, booking, profile, policy, snapshot)


def scheduled_checks(
    query: Callable[..., Any],
    manifest: dict[str, Any],
    call: Callable[..., Any],
    managed: Callable[[dict[str, Any]], dict[str, Any]],
    booking: dict[str, Any],
    profile: dict[str, int | str],
    policy: dict[str, int | str],
    snapshot: str,
):
    """Checks scheduled swap determination and refusal of incomplete task sources.

    Args:
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview fixture manifest with the catalog, revision and frames.
        call: Runs SQL under an issued trader context and returns its text result.
        managed: Runs a packet through the native lifecycle check and returns
            its outputs by name.
        booking: Swap booking request reused with fresh operation ids.
        profile: Swap lifecycle profile fields saved for each booked trade.
        policy: Lifecycle policy fields saved as an automatic policy.
        snapshot: Snapshot id of the bookings.
    """
    catalog = manifest["catalogId"]

    def lit(value: dict[str, Any] | list):
        return "'" + json.dumps(value).replace("'", "''") + "'::jsonb"

    query(
        "INSERT INTO security.role_permissions SELECT role_id,p FROM security.role_permissions CROSS JOIN unnest(ARRAY['RunJobs','PublishMarketData'])p WHERE permission='AmendTrade' ON CONFLICT DO NOTHING;"
    )
    sql_session(
        query,
        manifest,
        "synthetic_swap_lifecycle_close",
        "test_business",
        "08:00",
        ["base_forward"],
        ["trader"],
    )

    def close_inputs(frame_at: str):
        """The exact retained frame's observations and curve members, as a close pins them.

        Args:
            frame_at: Instant of the manifest frame to pin.

        Returns:
            The frame's observation pins and its base forward curve members.
        """
        frame = next(f for f in manifest["frames"] if f["at"] == frame_at)
        pinned = ",".join(repr(v) + "::uuid" for v in frame["observationIds"])
        pins = json.loads(
            query(
                f"SELECT jsonb_agg(jsonb_build_object('definitionRevisionId',o.definition_revision_id,'seriesId',o.series_id,'observationId',o.id,'inputUse',CASE WHEN o.role IN('final_contract_settlement','index_fixing') THEN 'frozen' ELSE 'variable' END)) FROM market_data.observations o WHERE o.catalog_id='{catalog}' AND o.id=ANY(ARRAY[{pinned}]);"
            )
        )
        members = [
            {
                "definitionRevisionId": manifest["revisionId"],
                "curve": "base_forward",
                "contractId": contract,
                "ordinal": n,
                "scope": "root",
            }
            for n, contract in enumerate(frame["curveContracts"]["base_forward"])
        ]
        return pins, members

    def record_close(name: str, frame_at: str, day: str):
        """Record the session's close for `day` at its 08:00 cutoff, pinning the frame observed by then.

        Args:
            name: Name of the close.
            frame_at: Instant of the manifest frame whose inputs are pinned.
            day: Business day of the close.

        Returns:
            The registered close id.
        """
        inputs = close_inputs(frame_at)
        return call(
            f"SELECT security.register_market_close('{catalog}','{manifest['revisionId']}','{uuid4()}','{name}','synthetic_swap_lifecycle_close','{day}','{day}T08:00:00Z',{lit(inputs[0])},{lit(inputs[1])});"
        )

    pins, members = close_inputs("2021-01-15T08:00:00Z")
    close = record_close(
        "Synthetic swap action close", "2021-01-15T08:00:00Z", "2021-01-15"
    )
    booked = managed(
        {"snapshotId": snapshot, "booking": {**booking, "operationId": str(uuid4())}}
    )["LIFECYCLE_SWAP_BOOKED"]
    binding = query(
        f"SELECT binding_id FROM trading.swap_trade_revisions WHERE(catalog_id,trade_id,revision)=('{catalog}','{booked['tradeId']}',1);"
    )
    automatic = {
        **policy,
        "operationId": str(uuid4()),
        "policyId": str(uuid4()),
        "mode": "automatic",
    }
    call(f"SELECT lifecycle.save_policy('{catalog}',{lit(automatic)});")
    saved = {
        **profile,
        "operationId": str(uuid4()),
        "profileId": str(uuid4()),
        "tradeId": booked["tradeId"],
        "expectedRevision": 0,
        "policyId": automatic["policyId"],
    }
    call(f"SELECT lifecycle.save_swap_profile('{catalog}',{lit(saved)});")
    source = call(
        f"SELECT security.resolve_operation_context('{catalog}','2021-01-15',NULL);"
    )
    occurrence = call(
        f"SELECT security.use_market_context('{catalog}','{source}');SELECT security.use_trading_context('{catalog}','2021-01-15T08:00:00Z','2021-01-15'::date);SELECT lifecycle.swap_profile_occurrence('{catalog}','{saved['profileId']}',1);"
    )
    from tools.lifecycle_schedule_fixture import execute

    claim = execute(
        query,
        manifest,
        call,
        close_id=close,
        target={
            "handler": "financial_swap",
            "scopeId": booked["tradeId"],
            "bindingId": binding,
        },
        action="swap.determine",
        occurrence_id=occurrence,
        policy_id=automatic["policyId"],
        policy_revision=1,
        execution_permission="AmendTrade",
        extra_permissions=[],
        settings={
            "tradeRevision": 1,
            "optionProfileRevision": None,
            "swapProfileId": saved["profileId"],
            "swapProfileRevision": 1,
            "marginPolicyId": None,
            "marginPolicyRevision": None,
        },
    )
    count, total = query(
        f"SELECT count(*)||'|'||min(rounded_total)::text FROM settlement_data.swap_determinations WHERE trade_id='{booked['tradeId']}';"
    ).split("|")
    from fractions import Fraction

    assert count == "1" and Fraction(total) == 350
    assert (
        query(
            f"SELECT count(*) FROM settlement_data.swap_cash_payments WHERE trade_id='{booked['tradeId']}';"
        )
        == "0"
    )
    assert (
        query(
            f"SELECT count(*) FROM settlement_data.swap_commands WHERE operation_id='{claim['id']}' AND acknowledged_operation_id IS NULL;"
        )
        == "1"
    )
    print(
        "PASS actual scheduled swap determination: exact saved period, retained close, independent 3.5 x100 oracle, one native contribution and atomic terminal receipt",
        flush=True,
    )
    from tools.check_close_sweeps import swap_checks

    swap_checks(
        query,
        manifest,
        call,
        close=close,
        profile=profile,
        policy_id=automatic["policyId"],
        record_close=lambda day: record_close(
            f"Synthetic swap sweep close {day}", "2021-01-31T08:00:00Z", day
        ),
        book_swap=lambda book: managed(
            {
                "snapshotId": snapshot,
                "booking": {**booking, "bookId": book, "operationId": str(uuid4())},
            }
        )["LIFECYCLE_SWAP_BOOKED"],
    )

    # The source's explicit primary is independent of the swap's declared price
    # definition. Only a complete recorded matrix may carry its second source.
    other, series, observation = str(uuid4()), str(uuid4()), str(uuid4())
    query(f"""INSERT INTO market_data.revisions(catalog_id,id,reference_catalog_id,reference_revision_id,state,generation)
      SELECT catalog_id,'{other}',reference_catalog_id,reference_revision_id,'draft',0 FROM market_data.revisions WHERE(catalog_id,id)=('{catalog}','{manifest["revisionId"]}');
      INSERT INTO market_data.revision_periods SELECT catalog_id,'{other}',effective_from,effective_to FROM market_data.revision_periods WHERE(catalog_id,revision_id)=('{catalog}','{manifest["revisionId"]}');
      INSERT INTO market_data.contracts(catalog_id,revision_id,id,reference_catalog_id,reference_revision_id,kind,delivery_from,delivery_to,expiry_at,futures_series_code,futures_option_series_code) SELECT c.catalog_id,'{other}',c.id,c.reference_catalog_id,c.reference_revision_id,c.kind,c.delivery_from,c.delivery_to,c.expiry_at,c.futures_series_code,
       c.futures_option_series_code FROM market_data.contracts c JOIN market_data.curve_members m ON(m.catalog_id,m.revision_id,m.contract_id)=(c.catalog_id,c.revision_id,c.id)
       WHERE(m.catalog_id,m.revision_id,m.curve_code,c.delivery_from)=('{catalog}','{manifest["revisionId"]}','base_forward','2021-01-01');
      INSERT INTO market_data.series(catalog_id,revision_id,id,code,reference_catalog_id,reference_revision_id,contract_id,quote_code,value_specification_code)
       SELECT c.catalog_id,'{other}','{series}','synthetic_anchor_quote',c.reference_catalog_id,c.reference_revision_id,c.id,q.quote_code,NULL
       FROM market_data.contracts c JOIN market_data.curves q ON(q.catalog_id,q.revision_id,q.code)=('{catalog}','{manifest["revisionId"]}','base_forward') WHERE(c.catalog_id,c.revision_id)=('{catalog}','{other}');
      INSERT INTO market_data.curves(catalog_id,revision_id,code,reference_catalog_id,reference_revision_id,commodity_code,location_code,quote_code,profile_code,settlement_target_code,rule,direct_source_code,direct_role,name)
       SELECT catalog_id,'{other}','synthetic_anchor',reference_catalog_id,reference_revision_id,commodity_code,location_code,quote_code,profile_code,settlement_target_code,'direct','fixture','trader_mark','Synthetic independent anchor'
       FROM market_data.curves WHERE(catalog_id,revision_id,code)=('{catalog}','{manifest["revisionId"]}','base_forward');
      INSERT INTO market_data.curve_members SELECT catalog_id,'{other}','synthetic_anchor',id,0 FROM market_data.contracts WHERE(catalog_id,revision_id)=('{catalog}','{other}');
      UPDATE market_data.revisions SET state='sealed' WHERE(catalog_id,id)=('{catalog}','{other}');
      INSERT INTO market_data.observations(catalog_id,id,definition_revision_id,series_id,reference_catalog_id,reference_revision_id,source_code,source_event_id,source_revision_id,role,publication_state,observed_at,received_at,value,corrects_id)
       VALUES('{catalog}','{observation}','{other}','{series}','{manifest["referenceCatalogId"]}','{manifest["referenceRevisionId"]}','fixture','synthetic_anchor','1','trader_mark','final','2021-01-15T08:00:00Z',clock_timestamp(),9,NULL);""")
    query(
        catalogue_fixture(
            manifest,
            "https://preview.invalid",
            curve_sources=[other],
            request_id=str(uuid4()),
            expected_head=query(
                f"SELECT id FROM market_data.catalogue_publications WHERE catalog_id='{catalog}' ORDER BY publication_order DESC LIMIT 1;"
            ),
        )
    )
    sql_session(
        query,
        manifest,
        "synthetic_swap_second_source",
        "test_business",
        "08:00",
        ["synthetic_anchor"],
        ["trader"],
        revision=other,
    )
    anchor_pin = {
        "definitionRevisionId": other,
        "seriesId": series,
        "observationId": observation,
        "inputUse": "variable",
    }
    anchor_contract = query(
        f"SELECT id FROM market_data.contracts WHERE(catalog_id,revision_id)=('{catalog}','{other}');"
    )
    anchor_member = {
        "definitionRevisionId": other,
        "curve": "synthetic_anchor",
        "contractId": anchor_contract,
        "ordinal": 0,
        "scope": "root",
    }

    def register_complete(complete: bool):
        return call(
            f"SELECT security.register_market_close('{catalog}','{other}','{uuid4()}','Synthetic selected source matrix','synthetic_swap_second_source','2021-01-15','2021-01-15T08:00:00Z',"
            f"{lit([anchor_pin] + (pins if complete else []))},{lit([anchor_member] + ([{**m, 'scope': 'retained'} for m in members] if complete else []))});"
        )

    missing = register_complete(False)
    second = managed(
        {"snapshotId": snapshot, "booking": {**booking, "operationId": str(uuid4())}}
    )["LIFECYCLE_SWAP_BOOKED"]

    def configure(trade: dict[str, Any], membership: int = 1):
        saved_period = {
            **saved,
            "operationId": str(uuid4()),
            "profileId": str(uuid4()),
            "tradeId": trade["tradeId"],
            "membershipOrdinal": membership,
        }
        call(f"SELECT lifecycle.save_swap_profile('{catalog}',{lit(saved_period)});")
        selected = call(
            f"SELECT security.resolve_operation_context('{catalog}','2021-01-15',NULL);"
        )
        occurrence = call(
            f"SELECT security.use_market_context('{catalog}','{selected}');SELECT security.use_trading_context('{catalog}','2021-01-15T08:00:00Z','2021-01-15'::date);SELECT lifecycle.swap_profile_occurrence('{catalog}','{saved_period['profileId']}',1);"
        )
        return {
            "query": query,
            "manifest": manifest,
            "call": call,
            "target": {
                "handler": "financial_swap",
                "scopeId": trade["tradeId"],
                "bindingId": query(
                    f"SELECT binding_id FROM trading.swap_trade_revisions WHERE(catalog_id,trade_id,revision)=('{catalog}','{trade['tradeId']}',1);"
                ),
            },
            "action": "swap.determine",
            "occurrence_id": occurrence,
            "policy_id": automatic["policyId"],
            "policy_revision": 1,
            "execution_permission": "AmendTrade",
            "extra_permissions": [],
            "settings": {
                "tradeRevision": 1,
                "optionProfileRevision": None,
                "swapProfileId": saved_period["profileId"],
                "swapProfileRevision": 1,
                "marginPolicyId": None,
                "marginPolicyRevision": None,
            },
        }

    arguments = configure(second)
    execute(
        close_id=missing,
        expected_admission_error="lifecycle_schedule_source",
        **arguments,
    )
    complete = register_complete(True)
    execute(close_id=complete, **arguments)
    assert (
        Fraction(
            query(
                f"SELECT rounded_total FROM settlement_data.swap_determinations WHERE trade_id='{second['tradeId']}';"
            )
        )
        == 350
    )
    print(
        "PASS swap task source closure: omitted independent price definition refused without enrolment; exact two-definition close executes the retained native period",
        flush=True,
    )

    reader_context = call(
        f"SELECT security.resolve_operation_context('{catalog}','2021-01-15',NULL);"
    )
    managed(
        {
            "snapshotId": snapshot,
            "sourceViews": complete,
            "bookId": booking["bookId"],
            "context": {
                "contextId": reader_context,
                "asOf": "2021-01-15T08:00:00Z",
                "businessDate": "2021-01-15",
                "snapshotId": snapshot,
            },
            "target": arguments["target"],
        }
    )

    quantity = {
        "revision": {
            "catalogId": manifest["referenceCatalogId"],
            "revisionId": manifest["referenceRevisionId"],
        },
        "code": "test_gas_quantity",
    }

    def fixed(price: str):
        return {
            "calendarPolicy": all_dates_policy(observation=False),
            "basis": "period_total",
            "quantity": quantity,
            "amount": None,
            "allocation": None,
            "priceApplication": "period_average_times_quantity_v1",
            "power": None,
            "periods": [
                {
                    "amount": "100",
                    "fixed": {
                        **{
                            k: v
                            for k, v in booking["fixed"].items()
                            if k != "calendarPolicy"
                        },
                        "price": price,
                    },
                    "floating": None,
                }
            ],
        }

    deterministic = {
        **booking,
        "operationId": str(uuid4()),
        "quantity": None,
        "fixedCoefficient": None,
        "fixed": None,
        "floating": None,
        "swapType": "scheduled_financial_swap",
        "firstCoefficient": "-1",
        "scheduled": {
            "implementation": "whole_term_scheduled_financial_swap_v1",
            "first": fixed("3"),
            "second": fixed("4"),
        },
    }
    before_fixed = query(
        "SELECT count(*)::text||':'||(SELECT count(*) FROM trading.publications)::text FROM trading.swap_trade_revisions;"
    )
    managed(
        {
            "snapshotId": snapshot,
            "booking": deterministic,
            "expectedBookingError": "scheduled_swap_input",
        }
    )
    assert (
        query(
            "SELECT count(*)::text||':'||(SELECT count(*) FROM trading.publications)::text FROM trading.swap_trade_revisions;"
        )
        == before_fixed
    )
    print(
        "PASS fixed-only composition is explicitly unsupported by the current native swap product, with no guessed floating source or financial enrollment",
        flush=True,
    )


if __name__ == "__main__":
    main(checks=checks, fixture_factory=fixture, before_migration=upgrade_checks)
