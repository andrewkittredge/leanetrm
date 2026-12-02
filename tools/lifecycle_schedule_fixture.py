"""Execute one explicitly configured synthetic product through the real task processor."""

import json
import os
import subprocess
from collections.abc import Callable
from datetime import UTC, datetime, timedelta
from pathlib import Path
from typing import Any
from uuid import uuid4


def _lit(value: dict[str, Any]):
    return "'" + json.dumps(value).replace("'", "''") + "'::jsonb"


def _request(
    *, close_id, target, action, occurrence_id, policy_id, policy_revision, settings
):
    now = datetime.now(UTC)
    return {
        "schedule": {
            "requestId": str(uuid4()),
            "name": "Synthetic scheduled " + action,
            "operation": "lifecycle_action_v1",
            "dueAt": (now - timedelta(seconds=1)).isoformat(),
            "expiresAt": (now + timedelta(hours=1)).isoformat(),
            "intervalSeconds": None,
            "timeZone": "UTC",
            "misfire": "run_once",
            "overlap": "forbid",
            "timeoutSeconds": 30,
            "maximumAttempts": 2,
            "profileId": None,
            "profileVersion": None,
        },
        "definition": {
            "closeId": close_id,
            "target": target,
            "action": action,
            "occurrenceId": occurrence_id,
            "policyId": policy_id,
            "policyRevision": policy_revision,
            "knowledgePolicy": "current_knowledge_at_execution_v1",
            "settingsPolicy": "source_known_exact_action_settings_v1",
            "inputPolicy": "source_derived_only_no_cash_corrections_v1",
            "settings": settings,
        },
    }


def _prepare(
    query: Callable[..., Any],
    manifest: dict[str, Any],
    execution_permission: str,
    extra_permissions: list[str],
):
    # A disposable service has only the named current consumer's permissions.
    # This fixture never changes an installed or pre-existing application role.
    if query("SELECT to_regrole('pilot_fixture_scheduler') IS NULL;") == "t":
        from tools.check_pilot_close import prepare

        prepare(query, manifest)
    assert execution_permission in ("AmendTrade", "BookTrade")
    assert set(extra_permissions) <= {"ReadGasOwnedHoldings", "RecordGasOwnedHoldings"}
    permissions = ",".join(repr(p) for p in (execution_permission, *extra_permissions))
    query(
        f"INSERT INTO security.role_permissions SELECT role_id,p FROM security.role_permissions CROSS JOIN unnest(ARRAY[{permissions}])p WHERE permission='ImportObservations' ON CONFLICT DO NOTHING;"
    )


def _checks(dotnet, flag: str, path):
    return subprocess.run(
        [
            str(dotnet or os.environ.get("DOTNET", "dotnet")),
            "run",
            "--no-build",
            "--no-restore",
            "--project",
            "tests/OpenEtrm.Api.Checks",
            "--",
            flag,
            str(path),
        ],
        cwd=Path(__file__).resolve().parents[1],
        capture_output=True,
        text=True,
        timeout=60,
        check=False,
    )


def _claim(query: Callable[..., Any]):
    return json.loads(
        query(
            f"SET SESSION AUTHORIZATION pilot_fixture_scheduler;SELECT automation.claim_lifecycle_next('{uuid4()}',120)::text;"
        )
    )


def _cancel(query: Callable[..., Any], call: Callable[..., Any], job):
    cancel = {
        "requestId": str(uuid4()),
        "id": job,
        "expectedVersion": int(
            query(f"SELECT version FROM automation.jobs WHERE id='{job}';")
        ),
        "action": "cancel",
    }
    call(f"SELECT automation.control_job({_lit(cancel)})::text;")


def admit(
    query: Callable[[Any], Any],
    manifest: dict[str, Any],
    call: Callable[[str], Any],
    *,
    execution_permission: str,
    extra_permissions: list[str],
    expected_admission_error: str | None = None,
    **definition,
):
    """Save one scheduled action without running it: the job, or None when its admission is refused as expected.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        manifest: Synthetic fixture identifiers, including the catalog.
        call: Runs SQL under the scheduling user's context and returns its output.
        execution_permission: Permission the service executes with, `AmendTrade`
            or `BookTrade`.
        extra_permissions: Further gas holdings permissions the service needs.
        expected_admission_error: Error code the admission must refuse with, if any.
        **definition: Lifecycle action terms: close, target, action, occurrence, policy
            and settings.

    Returns:
        The created job, or None when admission is refused as expected.

    Raises:
        AssertionError: When admission succeeds despite
            `expected_admission_error`.
    """
    _prepare(query, manifest, execution_permission, extra_permissions)
    create = f"SELECT automation.create_lifecycle_job('{manifest['catalogId']}',{_lit(_request(**definition))})::text;"
    if expected_admission_error is None:
        return json.loads(call(create))["outcome"]
    jobs = "SELECT count(*)::text||':'||(SELECT count(*) FROM automation.commands)::text FROM automation.jobs;"
    before = query(jobs)
    try:
        call(create)
    except RuntimeError as error:
        assert expected_admission_error in str(error), str(error)
    else:
        raise AssertionError("The task accepted " + expected_admission_error)
    assert query(jobs) == before
    return None


def _run(query: Callable[..., Any], job):
    """The job's single run, in a claim's shape, with the state and login it finished with; empty when nothing claimed it.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        job: Job identifier.

    Returns:
        The run as JSON text, or empty text.
    """
    return query(
        "SELECT jsonb_build_object('id',r.id,'jobId',r.job_id,'operation',j.operation,'fence',r.fence,'workerId',r.worker_id,"
        "'leaseUntil',r.lease_until,'deadlineAt',r.deadline_at,'dueAt',r.due_at,'intervalSeconds',j.interval_seconds,'profile',NULL,"
        f"'state',r.state,'login',r.worker_login)::text FROM automation.runs r JOIN automation.jobs j ON j.id=r.job_id WHERE r.job_id='{job}';"
    )


def process(
    query: Callable[[Any], Any],
    manifest: dict[str, Any],
    call: Callable[..., Any],
    job,
    *,
    mode: str = "automatic",
    refusal: str | None = None,
    dotnet=None,
    scheduler=None,
):
    """Run the next due job, which must be this one.

    A run refused by name records no result; it is finished with that code and its job cancelled, as a worker leaves a
    refused occurrence.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        manifest: Synthetic fixture identifiers written for the check run.
        call: Runs SQL under the scheduling user's context and returns its output.
        job: Identifier of the job that must run next.
        mode: Expected result mode; only `automatic` records a lifecycle command.
        refusal: Error code the run must be refused with, if any.
        dotnet: Path of the dotnet executable; `DOTNET` or `dotnet` when omitted.
        scheduler: A (login, run once) pair that runs the real worker process
            instead of a fixture claim.

    Returns:
        The run's claim.

    Raises:
        RuntimeError: When the fixture-claimed run fails.
    """
    if scheduler is not None:
        assert refusal is None, (
            "A refused occurrence is qualified through the fixture claim"
        )
        login, run_once = scheduler
        run_once()
        run = _run(query, job)
        assert run, f"The real scheduler claimed no run of job {job}"
        claim = json.loads(run)
        assert (claim["state"], claim["login"]) == ("succeeded", login), claim
        _outcome(query, claim, mode)
        print(
            f"PASS the real scheduler process claims and completes this {mode} occurrence under its own service identity",
            flush=True,
        )
        return claim
    claim = _claim(query)
    assert claim["jobId"] == job and claim["operation"] == "lifecycle_action_v1", (
        claim,
        job,
    )
    host = query("SHOW unix_socket_directories;")
    path = Path(host) / ("scheduled-" + claim["id"] + ".json")
    path.write_text(json.dumps({"manifest": manifest, "host": host, "claim": claim}))
    path.chmod(0o600)
    checked = _checks(dotnet, "--lifecycle-schedule-run", path)
    if refusal is not None:
        assert checked.returncode and refusal in checked.stdout + checked.stderr, (
            checked.stdout[-2000:] + checked.stderr[-2000:]
        )
        assert (
            query(
                f"SELECT count(*) FROM automation.lifecycle_results WHERE run_id='{claim['id']}';"
            )
            == "0"
        )
        query(
            f"SET SESSION AUTHORIZATION pilot_fixture_scheduler;SELECT automation.finish_run('{claim['id']}',{claim['fence']},'{claim['workerId']}',false,'{refusal}',NULL);"
        )
        if query(f"SELECT state FROM automation.jobs WHERE id='{job}';") == "active":
            _cancel(query, call, job)
        return claim
    if checked.returncode:
        raise RuntimeError(checked.stdout + checked.stderr)
    _outcome(query, claim, mode)
    print(checked.stdout.strip(), flush=True)
    return claim


def _outcome(query: Callable[..., Any], claim: dict[str, Any], mode: str):
    assert (
        query(
            f"SELECT mode||'|'||(command_id IS NOT DISTINCT FROM CASE mode WHEN 'automatic' THEN run_id END)::text FROM automation.lifecycle_results WHERE run_id='{claim['id']}';"
        )
        == mode + "|true"
    )
    assert query(
        f"SELECT count(*) FROM lifecycle.commands WHERE operation_id='{claim['id']}';"
    ) == ("1" if mode == "automatic" else "0")


def execute(
    query: Callable[..., Any],
    manifest: dict[str, Any],
    call: Callable[[Any], Any],
    *,
    execution_permission: str,
    extra_permissions: list[str],
    expected_admission_error: str | None = None,
    terminal_boundary: bool = False,
    dotnet=None,
    scheduler=None,
    **definition,
):
    """Admit and process one scheduled job, optionally probing rollback first.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        manifest: Synthetic fixture identifiers, including the catalog.
        call: Runs SQL under the scheduling user's context and returns its output.
        execution_permission: Permission the service executes with, `AmendTrade`
            or `BookTrade`.
        extra_permissions: Further gas holdings permissions the service needs.
        expected_admission_error: Error code the admission must refuse with;
            when given, the job is only admitted, not processed.
        terminal_boundary: Whether to first probe that unfinished runs roll
            back their native effects.
        dotnet: Path of the dotnet executable; `DOTNET` or `dotnet` when omitted.
        scheduler: A (login, run once) pair that runs the real worker process.
        **definition: Lifecycle action terms: close, target, action, occurrence, policy
            and settings.

    Returns:
        None when admission is refused as expected, otherwise the run's claim.

    Raises:
        RuntimeError: When a terminal boundary probe run fails.
    """
    if expected_admission_error is not None:
        return admit(
            query,
            manifest,
            call,
            execution_permission=execution_permission,
            extra_permissions=extra_permissions,
            expected_admission_error=expected_admission_error,
            **definition,
        )
    if terminal_boundary:
        _prepare(query, manifest, execution_permission, extra_permissions)
        catalog = manifest["catalogId"]
        action = definition["action"]
        tables = (
            "trading.trades",
            "trading.trade_revisions",
            "trading.booking_facts",
            "trading.futures_option_events",
            "trading.scheduled_option_bookings",
            "settlement_data.futures_margin_adoptions",
            "lifecycle.commands",
            "trading.publications",
            "trading.gas_cash_determinations",
            "trading.gas_billing_commands",
        )
        counts = lambda: tuple(
            query(f"SELECT count(*) FROM {table} WHERE catalog_id='{catalog}';")
            for table in tables
        )
        before = counts()
        host = query("SHOW unix_socket_directories;")
        for early in (False, True):
            probe = _request(**definition)
            probe["schedule"].update(
                name="Synthetic lifecycle terminal boundary "
                + action
                + " "
                + str(early)
            )
            job = json.loads(
                call(
                    f"SELECT automation.create_lifecycle_job('{catalog}',{_lit(probe)})::text;"
                )
            )["outcome"]
            claim = _claim(query)
            assert claim["jobId"] == job["id"]
            path = Path(host) / (
                "lifecycle-terminal-"
                + action.replace(".", "-")
                + "-"
                + str(early)
                + ".json"
            )
            path.write_text(
                json.dumps(
                    {
                        "manifest": manifest,
                        "host": host,
                        "claim": claim,
                        "earlySeal": early,
                    }
                )
            )
            path.chmod(0o600)
            checked = _checks(dotnet, "--lifecycle-schedule-no-result", path)
            if checked.returncode:
                raise RuntimeError(checked.stdout + checked.stderr)
            assert counts() == before, (
                "An unfinished lifecycle task leaked native financial effects"
            )
            assert (
                query("SELECT count(*) FROM security.scheduled_option_booking_permits;")
                == "0"
            )
            query(
                f"SET SESSION AUTHORIZATION pilot_fixture_scheduler;SELECT automation.finish_run('{claim['id']}',{claim['fence']},'{claim['workerId']}',false,'synthetic_terminal_probe',NULL);"
            )
            _cancel(query, call, job["id"])
        print(
            "PASS scheduled "
            + action
            + " omitted-result and early-constraint probes roll back native financial effects and causal provenance together",
            flush=True,
        )
    admitted = admit(
        query,
        manifest,
        call,
        execution_permission=execution_permission,
        extra_permissions=extra_permissions,
        **definition,
    )
    return process(
        query, manifest, call, admitted["id"], dotnet=dotnet, scheduler=scheduler
    )
