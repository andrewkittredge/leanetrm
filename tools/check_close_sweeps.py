"""Close-triggered lifecycle sweeps (D493) on disposable native PostgreSQL."""

import json
from collections.abc import Callable
from datetime import UTC, date, datetime, timedelta
from pathlib import Path
from typing import Any
from uuid import uuid4

from tools.check_lifecycle_option_scheduling import fixture, prepare
from tools.check_reference_editing import main
from tools.lifecycle_schedule_fixture import process
from tools.preview_fixture import futures_brokers

# The shared lifecycle helpers migration 0440 replaces, each guarded by the digest it was written against.
GUARDED = (
    "automation.lifecycle_permissions(uuid)",
    "automation.require_gas_billing_job_family()",
    "automation.gas_billing_discovery_context()",
    "automation.lock_gas_billing_owner()",
    "automation.require_lifecycle_settings(automation.lifecycle_profiles)",
    "automation.lifecycle_definition(automation.lifecycle_profiles)",
    "automation.admit_occurrence_inputs()",
    "automation.capture_lifecycle_source()",
    "automation.require_lifecycle_action_scope(uuid,text,jsonb,boolean)",
    "automation.publish_lifecycle_result(text,jsonb,jsonb)",
    "automation.finish_lifecycle_result()",
    "automation.create_lifecycle_job_scoped(uuid,jsonb,uuid)",
    "security.trading_access(uuid,text)",
    "automation.lifecycle_job_result(uuid)",
)


def upgrade_checks(query: Callable[..., Any], migration: Path):
    """Checks the 0440 migration's function guards and shape refusal.

    Args:
        query: Runs SQL on the preview database and returns its text result.
        migration: Migration about to be applied; only 0440 is checked.

    Raises:
        AssertionError: When migration 0440 applies over a changed lifecycle
            profile shape.
    """
    if migration.name != "0440_lifecycle_close_sweeps.sql":
        return
    from tools.assistant_context import check_guard, migration_body

    check_guard(
        query,
        migration.read_text(),
        migration.name[:4],
        "close_sweep_upgrade",
        [
            (f"ALTER FUNCTION {signature} SET work_mem='64kB';", signature)
            for signature in GUARDED
        ],
    )
    try:
        query(
            "BEGIN;ALTER TABLE automation.lifecycle_profiles DROP CONSTRAINT lifecycle_profiles_check;"
            "ALTER TABLE automation.lifecycle_profiles ADD CONSTRAINT lifecycle_profiles_check CHECK(handler IS NOT NULL);"
            + migration_body(migration.read_text())
            + "ROLLBACK;"
        )
    except RuntimeError as error:
        assert "close_sweep_upgrade: unexpected lifecycle profile shape" in str(
            error
        ), error
    else:
        raise AssertionError(
            "Migration 0440 applied over a changed lifecycle profile shape"
        )
    print("PASS migration 0440 refuses a changed lifecycle profile shape", flush=True)


def as_scheduler(query: Callable[..., Any], sql: str):
    """Runs `sql` as the pilot fixture scheduler.

    Args:
        query: Runs SQL on the preview database and returns its text result.
        sql: Statements to run under the scheduler's session authorization.

    Returns:
        The text result of `sql`.
    """
    return query(f"SET SESSION AUTHORIZATION pilot_fixture_scheduler;{sql}")


def due_now(query: Callable[..., Any], job):
    """Makes `job` due now.

    Args:
        query: Runs SQL on the preview database.
        job: Id of the automation job to make due.
    """
    query(f"UPDATE automation.jobs SET next_due_at=clock_timestamp() WHERE id='{job}';")


def next_lifecycle_job(query: Callable[..., Any], manifest: dict[str, Any]):
    """The job `claim_lifecycle_next` takes next in this workspace, by its own ordering.

    Args:
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview fixture manifest with the tenant and workspace ids.

    Returns:
        The id of the next due active lifecycle job, or empty text if none is due.
    """
    return query(
        f"SELECT id FROM automation.jobs WHERE(tenant_id,workspace_id)=('{manifest['tenantId']}','{manifest['workspaceId']}') AND operation='lifecycle_action_v1'"
        " AND state='active' AND next_due_at<=clock_timestamp() ORDER BY last_reconciled_at,next_due_at,id LIMIT 1;"
    )


def page(
    query,
    manifest: dict[str, Any],
    job,
    *,
    forge: dict[str, dict[str, Any]] | None = None,
    after_admission: Callable[[], Any] | None = None,
):
    """Run one page of this due sweep as the worker does: admitted inputs, then source, page and result in one transaction.

    `forge`, a child request, is first submitted directly under the same run and must be refused.

    Args:
        query: Runs SQL on the preview database; its `raw` form runs refused
            statements.
        manifest: Preview fixture manifest with the catalog, tenant and workspace.
        job: Id of the sweep job that must be claimed next.
        forge: Child job request that both creation paths must refuse.
        after_admission: Called after input admission and before the page runs.

    Returns:
        The captured sweep source and the page's scan outcome.

    Raises:
        AssertionError: When a forged child is admitted outside the sweep page.
    """
    assert next_lifecycle_job(query, manifest) == job, (
        "A due child would be claimed before the sweep"
    )
    claim = json.loads(
        as_scheduler(
            query, f"SELECT automation.claim_lifecycle_next('{uuid4()}',120)::text;"
        )
    )
    assert claim["jobId"] == job, claim
    issue = lambda: as_scheduler(
        query,
        f"SELECT automation.issue_lifecycle_context('{claim['id']}',{claim['fence']},'{claim['workerId']}');",
    )
    query(
        f"SET SESSION AUTHORIZATION pilot_fixture_runtime;BEGIN;SELECT security.use_context('{issue()}');SELECT automation.admit_occurrence_inputs();"
        "SELECT security.finish_operation_read();COMMIT;"
    )
    if after_admission is not None:
        after_admission()
    if forge is not None:
        literal = "'" + json.dumps(forge).replace("'", "''") + "'::jsonb"
        for sql, code in (
            (
                f"SELECT automation.create_lifecycle_job_scoped('{manifest['catalogId']}',{literal},'{claim['id']}');",
                "permission denied for function",
            ),
            (
                f"SELECT automation.create_lifecycle_job('{manifest['catalogId']}',{literal});",
                "lifecycle_schedule_scope",
            ),
        ):
            try:
                query.raw(
                    f"SET SESSION AUTHORIZATION pilot_fixture_runtime;BEGIN;SELECT security.use_context('{issue()}');SELECT automation.capture_lifecycle_source();{sql}ROLLBACK;"
                )
            except RuntimeError as error:
                assert code in str(error), error
            else:
                raise AssertionError(
                    "A sweep run admitted a child outside its own page"
                )
    lines = query(
        f"SET SESSION AUTHORIZATION pilot_fixture_runtime;BEGIN;SELECT security.use_context('{issue()}');SELECT automation.capture_lifecycle_source()::text;"
        "SELECT automation.publish_lifecycle_result('discovery',NULL,automation.run_close_sweep_page())::text;SELECT security.finish_operation_read();COMMIT;"
    ).splitlines()
    source = next(
        value
        for value in (json.loads(line) for line in lines if line.startswith("{"))
        if "sweep" in value
    )
    outcome = json.loads(
        query(
            f"SELECT automation.close_sweep_scan_outcome(s)::text FROM automation.close_sweep_scan_results s WHERE run_id='{claim['id']}';"
        )
    )
    assert (
        query(
            f"SELECT state||'|'||(SELECT mode FROM automation.lifecycle_results WHERE run_id=r.id) FROM automation.runs r WHERE id='{claim['id']}';"
        )
        == "succeeded|discovery"
    )
    return source, outcome


def literal(value: dict[str, Any]):
    """`value` as a quoted SQL `jsonb` literal.

    Args:
        value: JSON object to encode.

    Returns:
        The quoted, cast SQL literal.
    """
    return "'" + json.dumps(value).replace("'", "''") + "'::jsonb"


def enrollment(source: dict[str, Any], **schedule):
    """One explicit synthetic enrollment request; every source field is stated by the caller.

    Args:
        source: Sweep source fields merged over the fixed discovery policies.
        **schedule: Schedule fields that override the synthetic defaults.

    Returns:
        The enrollment request with fresh request, enrollment ids and due window.
    """
    now = datetime.now(UTC)
    return {
        "schedule": {
            "requestId": str(uuid4()),
            "name": "Synthetic close sweep",
            "operation": "lifecycle_action_v1",
            "dueAt": (now - timedelta(seconds=1)).isoformat(),
            "expiresAt": (now + timedelta(hours=2)).isoformat(),
            "intervalSeconds": 60,
            "timeZone": "UTC",
            "misfire": "run_once",
            "overlap": "forbid",
            "timeoutSeconds": 30,
            "maximumAttempts": 2,
            "profileId": None,
            "profileVersion": None,
        }
        | schedule,
        "enrollmentId": str(uuid4()),
        "expectedRevision": 0,
        "jobId": None,
        "expectedJobVersion": None,
        "source": {
            "discoveryPolicy": "lifecycle_close_sweep_v1",
            "knowledgePolicy": "current_knowledge_at_execution_v1",
            "childTimeoutSeconds": 30,
            "childMaximumAttempts": 2,
        }
        | source,
    }


def save(call: Callable[..., Any], catalog: str, body: dict[str, Any]):
    """The outcome of saving the enrollment `body` natively.

    Args:
        call: Runs SQL under an issued trader context and returns its text result.
        catalog: Catalog id the enrollment is saved in.
        body: Enrollment request to save.

    Returns:
        The decoded `outcome` of the save.
    """
    return json.loads(
        call(
            f"SELECT automation.save_close_sweep_enrollment('{catalog}',{literal(body)})::text;"
        )
    )["outcome"]


def swap_checks(
    query: Callable[..., Any],
    manifest: dict[str, Any],
    call: Callable[[Any], Any],
    *,
    close,
    book_swap: Callable[[Any], Any],
    profile: dict[str, int | str],
    policy_id: str,
    record_close: Callable[[Any], Any],
):
    """A swap-only sweep of its own book.

    A January period is not due at a mid-January close; at the first close on or after its end it is dispatched and
    determined; a later close does not list it again.

    Args:
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview fixture manifest with the catalog id.
        call: Runs SQL under an issued trader context and returns its text result.
        close: Id of the mid-January close the first page must select.
        book_swap: Books a swap into the given book id and returns the booking.
        profile: Swap lifecycle profile fields to save for the booked trade.
        policy_id: Lifecycle policy id of the saved profile.
        record_close: Records a close on the given date and returns its id.
    """
    catalog = manifest["catalogId"]
    book = str(uuid4())
    query(
        f"INSERT INTO trading.books SELECT catalog_id,'{book}',portfolio_id,'Synthetic close sweep swaps',publication_order,effective_at FROM trading.books "
        f"WHERE(catalog_id,id)=('{catalog}',(SELECT book_id FROM trading.swap_trade_revisions WHERE catalog_id='{catalog}' ORDER BY publication_order LIMIT 1));"
    )
    booked = book_swap(book)
    call(
        f"SELECT lifecycle.save_swap_profile('{catalog}',{literal({**profile, 'operationId': str(uuid4()), 'profileId': str(uuid4()), 'tradeId': booked['tradeId'], 'expectedRevision': 0, 'policyId': policy_id})});"
    )
    job = save(
        call,
        catalog,
        enrollment(
            dict(
                session="synthetic_swap_lifecycle_close",
                bookIds=[book],
                actions=["swap.determine"],
                futuresPolicyId=None,
                futuresPolicyRevision=None,
                swapDuePolicy="swap_period_ended_by_close_business_day_v1",
                physicalDelivery=False,
                pageLimit=8,
                dispatchLimit=8,
                **{"from": "2021-01-15", "to": "2021-02-03"},
            )
        ),
    )["id"]
    _, early = page(query, manifest, job)
    assert (early["closeId"], early["items"], early["more"]) == (close, 0, False), early
    ended = record_close("2021-02-01")
    due_now(query, job)
    _, swept = page(query, manifest, job)
    assert swept["closeId"] == ended and [
        (d["tradeId"], d["assessment"], d["state"]) for d in swept["dispatch"]
    ] == [(booked["tradeId"], "ready", "queued")], swept
    process(query, manifest, call, swept["dispatch"][0]["jobId"])
    assert (
        query(
            f"SELECT count(*) FROM settlement_data.swap_determinations WHERE(catalog_id,trade_id)=('{catalog}','{booked['tradeId']}');"
        )
        == "1"
    )
    later = record_close("2021-02-02")
    due_now(query, job)
    _, after = page(query, manifest, job)
    assert (after["closeId"], after["items"], after["dispatched"]) == (later, 0, 0), (
        after
    )
    print(
        "PASS close sweep swaps: a period is not due before its end, is dispatched and determined at the first close after it, and is not listed again",
        flush=True,
    )


def checks(query: Callable[..., Any], manifest: dict[str, Any]):
    """Checks close sweep enrollment, pages, retries, replacement and margin.

    Args:
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview fixture manifest with the catalog and revision ids.

    Raises:
        AssertionError: When a changed enrollment reuses its request or a check
            fails.
    """
    prepared = prepare(query, manifest)
    call, lit, catalog, close, booked, policy, margin = (
        prepared[k]
        for k in ("call", "lit", "catalog", "close", "booked", "policy", "margin")
    )
    from tools.check_pilot_close import prepare as scheduler

    scheduler(query, manifest)
    # The fixture service may execute the children this sweep dispatches; the owner is the trader.
    query(
        "INSERT INTO security.role_permissions SELECT r.id,p FROM security.roles r CROSS JOIN unnest(ARRAY['AmendTrade','BookTrade','ReadGasOwnedHoldings','RecordGasOwnedHoldings'])p"
        " WHERE r.code='synthetic_pilot_operator' ON CONFLICT DO NOTHING;"
    )

    def book_option():
        return json.loads(
            call(
                f"SELECT security.book_futures_option_with_brokers('{catalog}','{uuid4()}','{prepared['book']}','{manifest['revisionId']}','{prepared['series']}',2,0.1,"
                f"'2026-10-19','premium_paid_up_front','2026-10-16T14:00:00Z',NULL,'futures_option_premium_v1',NULL,NULL,NULL,{lit(prepared['parties'])},{lit(futures_brokers(prepared['parties']))})::text;"
            )
        )

    configured = book_option()
    unconfigured = book_option()
    call(
        f"SELECT lifecycle.save_option_profile('{catalog}',{lit({'operationId': str(uuid4()), 'tradeId': configured['tradeId'], 'action': 'option.expiry', 'expectedRevision': 0, 'policyId': policy['policyId'], 'policyRevision': 1, 'marginPolicyId': margin['id'], 'marginPolicyRevision': 1, 'futureMarkCurve': 'nymex_ng', 'expiryCurve': 'nymex_ng'})});"
    )
    futures_policy = {
        "operationId": str(uuid4()),
        "policyId": str(uuid4()),
        "expectedRevision": 0,
        "action": "futures.margin",
        "mode": "review",
        "fromAt": "2026-10-01T00:00:00Z",
        "untilAt": "2027-01-01T00:00:00Z",
        "implementation": "explicit_lifecycle_action_policy_v1",
    }
    call(f"SELECT lifecycle.save_policy('{catalog}',{lit(futures_policy)});")
    day = date.fromisoformat(prepared["day"])
    final_day = date.fromisoformat(margin["occurrences"][0]["at"][:10])
    now = datetime.now(UTC)

    def option_enrollment(**changes):
        source = dict(
            session="synthetic_option_task_close",
            bookIds=[prepared["book"]],
            actions=["futures.margin", "option.expiry"],
            futuresPolicyId=futures_policy["policyId"],
            futuresPolicyRevision=1,
            swapDuePolicy=None,
            physicalDelivery=True,
            pageLimit=8,
            dispatchLimit=1,
            **{
                "from": day.isoformat(),
                "to": (final_day + timedelta(days=3)).isoformat(),
            },
        )
        body = enrollment(
            {k: changes.get(k, v) for k, v in source.items()},
            **{k: v for k, v in changes.items() if k not in source},
        )
        return body

    enroll = lambda body: save(call, catalog, body)

    def refused(body: dict[str, Any], code: str):
        try:
            enroll(body)
        except RuntimeError as error:
            assert code in str(error), error
        else:
            raise AssertionError("The enrollment accepted " + code)

    refused(option_enrollment(intervalSeconds=30), "close_sweep_enrollment")
    refused(option_enrollment(intervalSeconds=None), "close_sweep_enrollment")
    refused(
        option_enrollment(actions=["option.expiry", "option.expiry"]),
        "close_sweep_enrollment",
    )
    refused(option_enrollment(actions=["option.expiry"]), "close_sweep_enrollment")
    refused(
        option_enrollment(
            actions=["swap.determine"], futuresPolicyId=None, futuresPolicyRevision=None
        ),
        "close_sweep_enrollment",
    )
    refused(
        option_enrollment(to=(day + timedelta(days=400)).isoformat()),
        "close_sweep_enrollment",
    )
    refused(option_enrollment(session="synthetic_missing_session"), "close_session")
    refused(option_enrollment(physicalDelivery=None), "close_sweep_enrollment")
    choices = json.loads(
        call(f"SELECT automation.close_sweep_choices('{catalog}')::text;")
    )
    assert "synthetic_option_task_close" in [
        x["code"] for x in choices["sessions"]
    ] and prepared["book"] in [x["id"] for x in choices["books"]], choices
    assert (
        [(x["id"], x["revision"], x["mode"]) for x in choices["futuresPolicies"]]
        == [(futures_policy["policyId"], 1, "review")]
        and choices["canEnroll"]
        and choices["canSweepOptions"]
    ), choices
    body = option_enrollment()
    saved = enroll(body)
    assert enroll(body) == saved, (
        "A repeated enrollment request recorded another outcome"
    )
    retried = json.loads(json.dumps(body))
    retried["source"]["pageLimit"] = 7
    try:
        enroll(retried)
    except RuntimeError as error:
        assert "job_conflict" in str(error), error
    else:
        raise AssertionError("A changed enrollment reused its request")
    job = saved["id"]
    assert (
        saved["source"]["actions"] == ["futures.margin", "option.expiry"]
        and saved["intervalSeconds"] == 60
    )
    print(
        "PASS close sweep enrollment: explicit session, window, books, actions, futures policy and interval; refused shapes; idempotent request",
        flush=True,
    )

    source, first = page(query, manifest, job)
    assert (
        source["close"]["id"] == close
        and source["sweep"]["session"] == "synthetic_option_task_close"
    )
    assert (
        first["closeId"],
        first["items"],
        first["dispatched"],
        first["backpressure"],
        first["more"],
    ) == (close, 3, 1, True, False), first
    expected = {
        booked["tradeId"]: "ready",
        configured["tradeId"]: "ready",
        unconfigured["tradeId"]: "configuration_required",
    }
    assert {d["tradeId"]: d["assessment"] for d in first["dispatch"]} == expected, first
    queued = [d for d in first["dispatch"] if d["state"] == "queued"]
    deferred = [d for d in first["dispatch"] if d["state"] == "deferred"]
    assert (
        len(queued) == 1
        and len(deferred) == 1
        and deferred[0]["reason"] == "dispatch_limit"
    ), first
    child = json.loads(
        query(
            f"SELECT jsonb_build_object('owner',j.owner_id,'trader',(SELECT principal_id FROM security.workspace_memberships WHERE login_handle='trader' AND(tenant_id,workspace_id)=('{manifest['tenantId']}','{manifest['workspaceId']}')),"
            f"'close',p.close_id,'trade',p.trade_id,'policy',p.policy_id,'expires',j.expires_at=(SELECT expires_at FROM automation.jobs WHERE id='{job}'))::text "
            f"FROM automation.jobs j JOIN automation.lifecycle_profiles p ON p.id=j.lifecycle_profile_id WHERE j.id='{queued[0]['jobId']}';"
        )
    )
    assert (
        child["owner"] == child["trader"]
        and child["close"] == close
        and child["trade"] == queued[0]["tradeId"]
        and child["policy"] == policy["policyId"]
        and child["expires"]
    ), child
    assert (
        query(
            f"SELECT close_id::text||'|'||swept_order FROM automation.close_sweep_progress WHERE profile_id=(SELECT lifecycle_profile_id FROM automation.jobs WHERE id='{job}');"
        )
        == close + "|0"
    )
    print(
        "PASS close sweep page: due expiries at the recorded close, one dispatched under its own profile and owner, one deferred by the dispatch limit, one reported unconfigured",
        flush=True,
    )

    process(query, manifest, call, queued[0]["jobId"])
    due_now(query, job)
    _, second = page(query, manifest, job)
    by_trade = {d["tradeId"]: (d["assessment"], d["state"]) for d in second["dispatch"]}
    assert by_trade == {
        deferred[0]["tradeId"]: ("ready", "queued"),
        unconfigured["tradeId"]: ("configuration_required", None),
    }, second
    assert (second["dispatched"], second["backpressure"], second["more"]) == (
        1,
        False,
        False,
    ), second
    order = query(
        f"SELECT publication_order FROM market_data.market_closes WHERE id='{close}';"
    )
    assert (
        query(
            f"SELECT coalesce(close_id::text,'none')||'|'||swept_order FROM automation.close_sweep_progress WHERE profile_id=(SELECT lifecycle_profile_id FROM automation.jobs WHERE id='{job}');"
        )
        == "none|" + order
    )
    process(
        query,
        manifest,
        call,
        next(d["jobId"] for d in second["dispatch"] if d["state"] == "queued"),
    )
    print(
        "PASS close sweep retry: an executed expiry is no longer listed, the deferred one is dispatched and the close is swept through",
        flush=True,
    )

    due_now(query, job)
    _, idle = page(query, manifest, job)
    assert (idle["closeId"], idle["items"], idle["more"]) == (None, 0, False), idle
    assert (
        query(
            f"SELECT next_due_at>clock_timestamp()+interval '30 seconds' FROM automation.jobs WHERE id='{job}';"
        )
        == "t"
    ), "An idle sweep did not wait for its interval"
    print(
        "PASS close sweep idle: no new close in force records an empty page and waits for the interval",
        flush=True,
    )

    replacement = call(
        f"SELECT security.register_market_close('{catalog}','{manifest['revisionId']}','{uuid4()}','Synthetic corrected option expiry close','synthetic_option_task_close',"
        f"'{prepared['day']}','{prepared['option_at']}',{lit(prepared['pins'])},{lit(prepared['members'])});"
    )
    assert replacement != close
    forged = {
        "definition": {
            "closeId": replacement,
            "target": {
                "handler": "listed_option",
                "scopeId": booked["tradeId"],
                "bindingId": booked["optionInstrumentId"],
            },
            "action": "option.expiry",
            "occurrenceId": booked["tradeId"],
            "policyId": policy["policyId"],
            "policyRevision": 1,
            "knowledgePolicy": "current_knowledge_at_execution_v1",
            "settingsPolicy": "source_known_exact_action_settings_v1",
            "inputPolicy": "source_derived_only_no_cash_corrections_v1",
            "settings": {
                "tradeRevision": 1,
                "optionProfileRevision": 1,
                "swapProfileId": None,
                "swapProfileRevision": None,
                "marginPolicyId": margin["id"],
                "marginPolicyRevision": 1,
            },
        },
        "schedule": {
            "requestId": str(uuid4()),
            "name": "Forged sweep child",
            "operation": "lifecycle_action_v1",
            "dueAt": datetime.now(UTC).isoformat(),
            "expiresAt": (now + timedelta(hours=2)).isoformat(),
            "intervalSeconds": None,
            "timeZone": "UTC",
            "misfire": "run_once",
            "overlap": "forbid",
            "timeoutSeconds": 30,
            "maximumAttempts": 2,
            "profileId": None,
            "profileVersion": None,
        },
    }
    due_now(query, job)
    _, replaced = page(query, manifest, job, forge=forged)
    assert (
        replaced["closeId"] == replacement
        and replaced["dispatched"] == 0
        and not replaced["backpressure"]
    ), replaced
    assert [(d["tradeId"], d["assessment"]) for d in replaced["dispatch"]] == [
        (unconfigured["tradeId"], "configuration_required")
    ], replaced
    print(
        "PASS close sweep replacement: a corrected close in force is swept again without repeating processed expiries; a child submitted outside the page is refused",
        flush=True,
    )

    later = call(
        f"SELECT security.register_market_close('{catalog}','{manifest['revisionId']}','{uuid4()}','Synthetic final margin close','synthetic_option_task_close',"
        f"'{final_day.isoformat()}','{final_day.isoformat()}T{prepared['option_at'][11:]}',{lit(prepared['pins'])},{lit(prepared['members'])});"
    )
    due_now(query, job)
    _, final = page(query, manifest, job)
    margins = [d for d in final["dispatch"] if d["action"] == "futures.margin"]
    assert (
        final["closeId"] == later
        and len(margins) == 2
        and all(d["assessment"] == "ready" for d in margins)
    ), final
    assert (
        sorted(d["state"] for d in margins) == ["deferred", "queued"]
        and final["backpressure"]
    ), final
    margin_child = json.loads(
        query(
            f"SELECT jsonb_build_object('handler',p.handler,'policy',p.policy_id,'close',p.close_id,'margin',p.margin_policy_id)::text FROM automation.jobs j "
            f"JOIN automation.lifecycle_profiles p ON p.id=j.lifecycle_profile_id WHERE j.id='{next(d['jobId'] for d in margins if d['state'] == 'queued')}';"
        )
    )
    assert margin_child == {
        "handler": "futures",
        "policy": futures_policy["policyId"],
        "close": later,
        "margin": margin["id"],
    }, margin_child
    print(
        "PASS close sweep futures margin: exercise-created futures come due at a later close and are dispatched under the enrollment futures policy",
        flush=True,
    )

    # A child awaiting its run stands for its occurrence at every later close; nothing is dispatched twice.
    pause = lambda jobs: query(
        "UPDATE automation.jobs SET state='paused' WHERE id IN("
        + ",".join(f"'{j}'" for j in jobs)
        + ");"
    )
    pause([d["jobId"] for d in margins if d["state"] == "queued"])
    due_now(query, job)
    _, rest = page(query, manifest, job)
    assert (
        sorted(d["state"] for d in rest["dispatch"] if d["action"] == "futures.margin")
        == ["existing_job", "queued"]
        and not rest["backpressure"]
    ), rest
    pause([d["jobId"] for d in rest["dispatch"] if d["state"] == "queued"])
    following = call(
        f"SELECT security.register_market_close('{catalog}','{manifest['revisionId']}','{uuid4()}','Synthetic following close','synthetic_option_task_close',"
        f"'{(final_day + timedelta(days=1)).isoformat()}','{(final_day + timedelta(days=1)).isoformat()}T{prepared['option_at'][11:]}',{lit(prepared['pins'])},{lit(prepared['members'])});"
    )
    due_now(query, job)
    _, pending = page(query, manifest, job)
    assert (
        pending["closeId"] == following
        and pending["dispatched"] == 0
        and sorted(
            d["state"] for d in pending["dispatch"] if d["action"] == "futures.margin"
        )
        == ["existing_job", "existing_job"]
    ), pending
    print(
        "PASS close sweep pending work: children still waiting stand for their occurrences at a later close; none is dispatched again",
        flush=True,
    )

    # A sweep enrolled without physical delivery reports physically delivered occurrences and dispatches none of them.
    query(
        f"UPDATE automation.jobs SET state='paused' WHERE id='{job}' OR id IN(SELECT job_id FROM automation.close_sweep_children WHERE profile_id=(SELECT lifecycle_profile_id FROM automation.jobs WHERE id='{job}'));"
    )
    financial = enroll(
        option_enrollment(actions=["futures.margin"], physicalDelivery=False)
    )["id"]
    _, earlier = page(query, manifest, financial)
    assert (earlier["closeId"], earlier["items"], earlier["more"]) == (
        replacement,
        0,
        True,
    ), earlier
    due_now(query, financial)
    _, excluded = page(query, manifest, financial)
    assert (
        excluded["closeId"] == later
        and excluded["dispatched"] == 0
        and [d["assessment"] for d in excluded["dispatch"]]
        == ["physical_delivery_excluded"] * 2
    ), excluded
    print(
        "PASS close sweep physical delivery: without it enrolled, physically delivered margin occurrences are reported and never dispatched",
        flush=True,
    )

    # The real worker binary claims the sweep, dispatches through it and executes the child it dispatched.
    query(f"UPDATE automation.jobs SET state='paused' WHERE id='{financial}';")
    # The physical delivery profile belongs to the scenario's book, so the held call is booked there too.
    held = json.loads(
        call(
            f"SELECT security.book_futures_option_with_brokers('{catalog}','{uuid4()}','{prepared['book']}','{manifest['revisionId']}','{prepared['series']}',2,0.1,"
            f"'2026-10-19','premium_paid_up_front','2026-10-16T14:00:00Z',NULL,'futures_option_premium_v1',NULL,NULL,NULL,{lit(prepared['parties'])},{lit(futures_brokers(prepared['parties']))})::text;"
        )
    )
    call(
        f"SELECT lifecycle.save_option_profile('{catalog}',{lit({'operationId': str(uuid4()), 'tradeId': held['tradeId'], 'action': 'option.expiry', 'expectedRevision': 0, 'policyId': policy['policyId'], 'policyRevision': 1, 'marginPolicyId': margin['id'], 'marginPolicyRevision': 1, 'futureMarkCurve': 'nymex_ng', 'expiryCurve': 'nymex_ng'})});"
    )
    worker = enroll(
        option_enrollment(
            actions=["option.expiry"],
            futuresPolicyId=None,
            futuresPolicyRevision=None,
            dispatchLimit=8,
        )
    )["id"]
    import os

    from tools.scheduler_fixture import native

    login, run_once = native(
        query, manifest, "sweep_worker", dotnet=os.environ.get("DOTNET", "dotnet")
    )
    run_once()
    scan = query(
        f"SELECT automation.close_sweep_scan_outcome(s)::text FROM automation.close_sweep_scan_results s JOIN automation.runs r ON r.id=s.run_id "
        f"WHERE r.job_id='{worker}' AND r.worker_login='{login}';"
    )
    assert scan, "The real scheduler recorded no sweep page"
    swept = json.loads(scan)
    queued = [d for d in swept["dispatch"] if d["state"] == "queued"]
    assert swept["closeId"] == replacement and [d["tradeId"] for d in queued] == [
        held["tradeId"]
    ], swept
    run_once()
    found = query(
        f"SELECT to_jsonb(e)::text FROM trading.futures_option_events e JOIN automation.runs r ON r.id=e.request_id "
        f"WHERE(e.catalog_id,e.trade_id,e.kind)=('{catalog}','{held['tradeId']}','expiry') AND r.job_id='{queued[0]['jobId']}' AND r.worker_login='{login}';"
    )
    assert found, "The real scheduler did not execute the dispatched expiry: " + query(
        f"SELECT coalesce(jsonb_agg(jsonb_build_object('job',j.name,'state',r.state,'error',r.error_code)),'[]')::text FROM automation.runs r JOIN automation.jobs j ON j.id=r.job_id WHERE r.worker_login='{login}';"
    )
    event = json.loads(found)
    assert event["outcome"] == "exercised" and event["futures_trade_id"], event
    run_once()
    later_scan = json.loads(
        query(
            f"SELECT automation.close_sweep_scan_outcome(s)::text FROM automation.close_sweep_scan_results s JOIN automation.runs r ON r.id=s.run_id "
            f"WHERE r.job_id='{worker}' ORDER BY s.recorded_at DESC LIMIT 1;"
        )
    )
    assert (
        later_scan["closeId"] == later
        and later_scan["dispatched"] == 0
        and held["tradeId"] not in [d["tradeId"] for d in later_scan["dispatch"]]
    ), later_scan
    print(
        "PASS close sweep worker: the real scheduler sweeps a recorded close, dispatches the expiry and exercises it into its future, then reports it processed",
        flush=True,
    )


def regression_checks(
    query: Callable[..., Any], manifest: dict[str, Any], case: str | None
):
    """Exercise cursor/revision races through ordinary enrollment and claimed native pages.

    Args:
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview fixture manifest with the catalog and revision ids.
        case: Race to exercise: `changed-anchor`, `replacement-cursor` or
            `revision-child`.
    """
    prepared = prepare(query, manifest)
    call, catalog, close, policy, margin = (
        prepared[k] for k in ("call", "catalog", "close", "policy", "margin")
    )
    from tools.check_pilot_close import prepare as scheduler

    scheduler(query, manifest)
    query(
        "INSERT INTO security.role_permissions SELECT r.id,p FROM security.roles r CROSS JOIN unnest(ARRAY['AmendTrade','BookTrade','ReadGasOwnedHoldings','RecordGasOwnedHoldings'])p"
        " WHERE r.code='synthetic_pilot_operator' ON CONFLICT DO NOTHING;"
    )
    day = date.fromisoformat(prepared["day"])

    def record(day: date, label: str):
        return call(
            f"SELECT security.register_market_close('{catalog}','{manifest['revisionId']}','{uuid4()}','{label}','synthetic_option_task_close',"
            f"'{day.isoformat()}','{day.isoformat()}T{prepared['option_at'][11:]}',{literal(prepared['pins'])},{literal(prepared['members'])});"
        )

    def body():
        return enrollment(
            dict(
                session="synthetic_option_task_close",
                bookIds=[prepared["book"]],
                actions=["option.expiry"],
                futuresPolicyId=None,
                futuresPolicyRevision=None,
                swapDuePolicy=None,
                physicalDelivery=True,
                pageLimit=1,
                dispatchLimit=1,
                **{
                    "from": day.isoformat(),
                    "to": (day + timedelta(days=3)).isoformat(),
                },
            )
        )

    def second_option():
        held = json.loads(
            call(
                f"SELECT security.book_futures_option_with_brokers('{catalog}','{uuid4()}','{prepared['book']}','{manifest['revisionId']}','{prepared['series']}',2,0.1,"
                f"'2026-10-19','premium_paid_up_front','2026-10-16T14:00:00Z',NULL,'futures_option_premium_v1',NULL,NULL,NULL,{literal(prepared['parties'])},{literal(futures_brokers(prepared['parties']))})::text;"
            )
        )
        call(
            f"SELECT lifecycle.save_option_profile('{catalog}',{literal({'operationId': str(uuid4()), 'tradeId': held['tradeId'], 'action': 'option.expiry', 'expectedRevision': 0, 'policyId': policy['policyId'], 'policyRevision': 1, 'marginPolicyId': margin['id'], 'marginPolicyRevision': 1, 'futureMarkCurve': 'nymex_ng', 'expiryCurve': 'nymex_ng'})});"
        )

    def control(job, action: str):
        version = int(query(f"SELECT version FROM automation.jobs WHERE id='{job}';"))
        return json.loads(
            call(
                f"SELECT automation.control_job({literal({'requestId': str(uuid4()), 'id': job, 'action': action, 'expectedVersion': version})})::text;"
            )
        )

    request = body()
    if case == "changed-anchor":
        later = record(day + timedelta(days=1), "Synthetic later waiting close")
        saved = save(call, catalog, request)
        job = saved["id"]
        _, result = page(
            query,
            manifest,
            job,
            after_admission=lambda: record(day, "Synthetic replaced admitted close"),
        )
        assert (
            result["closeId"],
            result["items"],
            result["dispatched"],
            result["backpressure"],
            result["more"],
        ) == (None, 0, 0, False, True), result
        assert (
            query(
                f"SELECT count(*) FROM automation.close_sweep_children WHERE profile_id=(SELECT lifecycle_profile_id FROM automation.jobs WHERE id='{job}');"
            )
            == "0"
        )
        due_now(query, job)
        _, resumed = page(query, manifest, job)
        assert resumed["closeId"] == later and resumed["dispatched"] == 1, resumed
        print(
            "PASS changed sweep anchor records an empty retry page and the next run admits the next close day",
            flush=True,
        )
        return
    second_option()
    saved = save(call, catalog, request)
    job = saved["id"]
    _, first = page(query, manifest, job)
    assert first["closeId"] == close and first["more"] and first["dispatched"] == 1, (
        first
    )
    child = next(d["jobId"] for d in first["dispatch"] if d["state"] == "queued")
    first_trade = next(
        d["tradeId"] for d in first["dispatch"] if d["state"] == "queued"
    )
    assert (
        query(
            f"SELECT after_trade_id IS NOT NULL FROM automation.close_sweep_progress WHERE profile_id=(SELECT lifecycle_profile_id FROM automation.jobs WHERE id='{job}');"
        )
        == "t"
    )
    if case == "replacement-cursor":
        control(child, "cancel")
        replacement = record(day, "Synthetic replacement under quota pressure")
        # Ordinary unrelated readiness jobs consume the same owner's quota without entering lifecycle claims.
        now = datetime.now(UTC)
        filler = {
            "requestId": None,
            "name": "Synthetic quota reservation",
            "operation": "worker_check",
            "dueAt": (now + timedelta(hours=1)).isoformat(),
            "expiresAt": (now + timedelta(hours=2)).isoformat(),
            "intervalSeconds": None,
            "timeZone": "UTC",
            "misfire": "run_once",
            "overlap": "forbid",
            "timeoutSeconds": 30,
            "maximumAttempts": 1,
            "profileId": None,
            "profileVersion": None,
        }
        fillers = json.loads(
            call(
                f"SELECT jsonb_agg(outcome->>'id')::text FROM (SELECT automation.create_job({literal(filler)}||jsonb_build_object('requestId',gen_random_uuid())) outcome "
                f"FROM generate_series(1,64-(SELECT count(*)::integer FROM automation.jobs WHERE owner_id=(SELECT owner_id FROM automation.jobs WHERE id='{job}') AND state IN('active','paused','blocked')))) reservations;"
            )
        )
        due_now(query, job)
        _, blocked = page(query, manifest, job)
        assert (
            blocked["closeId"] == replacement
            and blocked["backpressure"]
            and blocked["dispatch"][0]["reason"] == "owner_quota"
        ), blocked
        cursor = json.loads(
            query(
                f"SELECT jsonb_build_object('close',close_id,'action',after_action,'trade',after_trade_id,'binding',after_binding_id,'occurrence',after_occurrence_id)::text "
                f"FROM automation.close_sweep_progress WHERE profile_id=(SELECT lifecycle_profile_id FROM automation.jobs WHERE id='{job}');"
            )
        )
        assert cursor == {
            "close": replacement,
            "action": None,
            "trade": None,
            "binding": None,
            "occurrence": None,
        }, cursor
        control(fillers[0], "cancel")
        due_now(query, job)
        _, resumed = page(query, manifest, job)
        assert [(d["tradeId"], d["state"]) for d in resumed["dispatch"]] == [
            (first_trade, "queued")
        ], resumed
        print(
            "PASS a deferred replacement close resets its predecessor cursor and resumes at its first due occurrence",
            flush=True,
        )
        return
    assert case == "revision-child", case
    revised = json.loads(json.dumps(request))
    revised["schedule"]["requestId"] = str(uuid4())
    revised["schedule"]["name"] = "Synthetic revised close sweep"
    revised["expectedRevision"] = saved["enrollmentRevision"]
    revised["jobId"] = job
    revised["expectedJobVersion"] = int(
        query(f"SELECT version FROM automation.jobs WHERE id='{job}';")
    )
    updated = save(call, catalog, revised)
    assert updated["enrollmentRevision"] == 2
    assert (
        query(f"SELECT state FROM automation.jobs WHERE id='{child}';") == "cancelled"
    )
    due_now(query, job)
    _, resumed = page(query, manifest, job)
    assert [(d["tradeId"], d["state"]) for d in resumed["dispatch"]] == [
        (first_trade, "queued")
    ], resumed
    replacement = next(
        d["jobId"] for d in resumed["dispatch"] if d["state"] == "queued"
    )
    assert replacement != child
    process(query, manifest, call, replacement)
    assert (
        query(
            f"SELECT count(*) FROM trading.futures_option_events WHERE(catalog_id,trade_id,kind)=('{catalog}','{first_trade}','expiry');"
        )
        == "1"
    )
    print(
        "PASS revising an in-progress enrollment replaces its cancelled idle child and executes the due occurrence once",
        flush=True,
    )


if __name__ == "__main__":
    import argparse

    parser = argparse.ArgumentParser(add_help=False)
    parser.add_argument(
        "--regression",
        choices=["changed-anchor", "replacement-cursor", "revision-child", "all"],
    )
    selected, remaining = parser.parse_known_args()
    regressions = ["changed-anchor", "replacement-cursor", "revision-child"]
    cases = (
        [None, *regressions]
        if selected.regression is None
        else regressions
        if selected.regression == "all"
        else [selected.regression]
    )
    for case in cases:
        main(
            checks=checks
            if case is None
            else lambda query, manifest: regression_checks(query, manifest, case),
            fixture_factory=fixture,
            before_migration=upgrade_checks,
            arguments=remaining,
        )
