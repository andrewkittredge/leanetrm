"""Real retained risk work on two local pool workers; placement is simulated.

The read barrier belongs only to disclosure checks. Measured calculations run
without barriers, injected delays or a modified database engine.
"""

from __future__ import annotations

import json
import os
import platform
import time
from collections.abc import Callable
from concurrent.futures import ThreadPoolExecutor
from fractions import Fraction
from typing import TYPE_CHECKING, Any
from uuid import UUID, uuid4

from tools.check_managed_pool import CLUSTER, NODE, SERVICE, TASK, selected_request

if TYPE_CHECKING:
    from tools.check_managed_pool import ReadBarrier
    from tools.preview_client import PreviewClient


def run(
    manifest: dict[str, Any],
    query: Callable[[str], Any],
    admin: PreviewClient,
    risk: PreviewClient,
    worker: Callable[[dict[str, Any]], dict[str, float]],
    barrier: Callable[[], ReadBarrier],
):
    """Runs two concurrent simulations on two pool workers and checks disclosure.

    Args:
        manifest: Synthetic fixture identifiers, including the reference catalog.
        query: Runs SQL on the preview database and returns its text output.
        admin: Preview client signed in as an administrator.
        risk: Preview client signed in as a risk user.
        worker: Runs one pool worker task and returns its timing and memory.
        barrier: Creates a barrier that holds the trade revisions lock.
    """
    paths = 1024
    tasks = [
        {"id": TASK, "node": NODE, "slot": 1, "state": "running"},
        {
            "id": "synthetictask000000000002",
            "node": "syntheticnode0000000000002",
            "slot": 2,
            "state": "running",
        },
    ]

    def capacity(count: int):
        generation = admin.call("infrastructure/pool")["pool"]["generation"]
        receipt = admin.call(
            "infrastructure/pool/scale",
            {
                "requestId": str(uuid4()),
                "clusterId": CLUSTER,
                "expectedVersion": generation,
                "replicas": count,
            },
        )
        observe(count, receipt["generation"])
        return receipt["generation"]

    def observe(count: int, generation):
        query(
            f"SET SESSION AUTHORIZATION jobs_fixture_worker;SELECT automation.inspect_pool('{CLUSTER}','{SERVICE}',{generation},{count},'{json.dumps(tasks if count else [])}',true,'{generation}');"
        )

    def pool(client: PreviewClient = risk):
        return client.call("infrastructure/pool")["pool"]

    def receipt(identifier: str):
        return risk.call("portfolio/risk/jobs/" + str(UUID(identifier)), timeout=300)

    _, base = selected_request(risk)
    # Prove ownership isolation even when the operator also has ordinary
    # financial authority, rather than relying on a missing risk permission.
    query("""INSERT INTO security.role_grants
        SELECT gen_random_uuid(),a.principal_id,g.role_id,a.tenant_id,a.workspace_id,clock_timestamp(),g.granted_to,false
        FROM security.workspace_memberships a JOIN security.workspace_memberships r
          ON(r.tenant_id,r.workspace_id)=(a.tenant_id,a.workspace_id) AND r.login_handle='risk'
        JOIN security.role_grants g ON g.principal_id=r.principal_id AND NOT g.revoked
        WHERE a.login_handle='admin' AND NOT EXISTS(SELECT FROM security.role_grants prior
          WHERE(prior.principal_id,prior.role_id,prior.tenant_id,prior.workspace_id)=(a.principal_id,g.role_id,a.tenant_id,a.workspace_id) AND NOT prior.revoked);""")
    selected_request(admin)

    # A deliberately blocked read tests disclosure, not workload performance.
    capacity(2)
    submission = risk.call(
        "portfolio/risk/jobs", {"requestId": str(uuid4()), "request": base}
    )
    with ThreadPoolExecutor(max_workers=1) as executor:
        with barrier():
            running = executor.submit(worker, tasks[0])
            deadline = time.monotonic() + 4
            while time.monotonic() < deadline:
                observed = pool()
                busy = [t for t in observed["tasks"] if t["state"] == "busy"]
                if busy:
                    break
                time.sleep(0.05)
            assert busy, "The owned worker did not claim the disclosure fixture"
            workload = busy[0].get("workload")
            assert workload and workload["jobId"] == submission["id"], (
                "A current owner cannot inspect their assigned risk workload"
            )
            assert workload["bookCount"] == len(workload["books"]) > 0
            assert (
                workload["selectedTradeCount"] is None
                and workload["kind"] == "sensitivities"
            )
            assert all(set(book) == {"id", "name"} for book in workload["books"])
            assert all(t.get("workload") is None for t in pool(admin)["tasks"]), (
                "Infrastructure administrators gained another owner’s financial scope"
            )
            admin.call("portfolio/risk/jobs/" + submission["id"], expected=403)
            # Runtime callers cannot turn the private projector into a job lookup.
            assert (
                query(
                    "SELECT has_function_privilege('openetrm_runtime','automation.pool_workload(text,text)','EXECUTE');"
                )
                == "f"
            )
            assert (
                query(
                    "SELECT has_function_privilege('openetrm_runtime','automation.pool_directory_without_workloads()','EXECUTE');"
                )
                == "f"
            )
            # Rollback-only corrupt/stale fixture states must not disclose an
            # assignment. The real worker's immutable request stays untouched.
            changes = [
                f"UPDATE automation.pool_tasks SET attempt_number=attempt_number+1 WHERE task_id='{TASK}';",
                f"UPDATE automation.pool_tasks SET fresh_until=clock_timestamp()-interval '1 second' WHERE task_id='{TASK}';",
                f"UPDATE risk.jobs SET lease_expires_at=clock_timestamp()-interval '1 second' WHERE id='{submission['id']}';",
                f"UPDATE risk.jobs SET state='cancelled',lease_token=NULL,lease_expires_at=NULL,worker_login=NULL,finished_at=clock_timestamp() WHERE id='{submission['id']}';",
            ]
            for change in changes:
                query(f"""BEGIN;SET LOCAL lock_timeout='2s';{change}
                    INSERT INTO security.request_contexts(id,actor_id,tenant_id,workspace_id,runtime_login,expires_at,backend_pid,transaction_id)
                    SELECT gen_random_uuid(),principal_id,tenant_id,workspace_id,'preview_runtime',now()+interval '1 minute',
                    pg_backend_pid(),pg_current_xact_id() FROM security.workspace_memberships WHERE login_handle='risk';
                    SET LOCAL SESSION AUTHORIZATION preview_runtime;
                    DO $check$ BEGIN
                      IF EXISTS(SELECT FROM jsonb_array_elements(automation.pool_directory()->'tasks') t WHERE t->'workload'<>'null'::jsonb)
                      THEN RAISE EXCEPTION 'Stale or unauthorized workload disclosed';END IF;
                    END $check$;ROLLBACK;""")
        running.result(timeout=330)
    assert receipt(submission["id"])["state"] == "completed"
    assert all(t.get("workload") is None for t in pool()["tasks"])
    # Exercise current revocation after the live input transaction has released
    # its authorization lock. This rollback-only active assignment is synthetic.
    query(f"""BEGIN;
        UPDATE risk.jobs SET state='running',result=NULL,finished_at=NULL,lease_token=gen_random_uuid(),
          lease_expires_at=clock_timestamp()+interval '1 minute',worker_login='preview_risk_worker' WHERE id='{submission["id"]}';
        UPDATE automation.pool_tasks SET job_id='{submission["id"]}',attempt_number=1,seen=clock_timestamp(),
          fresh_until=clock_timestamp()+interval '1 minute' WHERE task_id='{TASK}';
        UPDATE security.role_grants SET revoked=true WHERE principal_id=(SELECT principal_id FROM security.workspace_memberships WHERE login_handle='risk');
        INSERT INTO security.request_contexts(id,actor_id,tenant_id,workspace_id,runtime_login,expires_at,backend_pid,transaction_id)
        SELECT gen_random_uuid(),principal_id,tenant_id,workspace_id,'preview_runtime',now()+interval '1 minute',
          pg_backend_pid(),pg_current_xact_id() FROM security.workspace_memberships WHERE login_handle='risk';
        SET LOCAL SESSION AUTHORIZATION preview_runtime;
        DO $check$ BEGIN
          IF EXISTS(SELECT FROM jsonb_array_elements(automation.pool_directory()->'tasks') t WHERE t->'workload'<>'null'::jsonb)
          THEN RAISE EXCEPTION 'Revoked authority disclosed workload';END IF;
        END $check$;ROLLBACK;""")
    print(
        "PASS pool workload disclosure: exact owned active attempt, admitted books, administrator isolation and idle clearing",
        flush=True,
    )

    # Every native factor, using the UI's advertised part size. The complete
    # ladder need not fit the HTTP request limit in a single envelope.
    scope = {key: base[key] for key in ("context", "bookIds", "portfolioIds")}
    catalog = risk.call("portfolio/risk/catalog", scope)
    candidates = [
        (
            book["bookId"],
            risk.call("portfolio/risk/catalog", {**scope, "bookIds": [book["bookId"]]}),
        )
        for book in catalog["books"]
    ]
    book, catalog = max(
        candidates, key=lambda candidate: (len(candidate[1]["factors"]), candidate[0])
    )
    scope = {**scope, "bookIds": [book]}
    ladder = {
        **base,
        "bookIds": [book],
        "detail": "books",
        "bumps": [
            {
                "factor": factor["factor"],
                "size": "0.1",
                "convention": catalog["bumpConvention"],
            }
            for factor in catalog["factors"]
        ],
    }
    assert len(ladder["bumps"]) > 1, (
        "The complete-book fixture must exercise multiple native factors"
    )
    part_size = catalog["limits"]["maxHoldingsBumps"]
    ladder_parts = [
        {**ladder, "bumps": ladder["bumps"][offset : offset + part_size]}
        for offset in range(0, len(ladder["bumps"]), part_size)
    ]
    ladder_references = [
        risk.call("portfolio/risk", part, timeout=300) for part in ladder_parts
    ]

    # Full-PV Monte Carlo across all fixture books. The policy is explicit and
    # retained; neither the worker count nor the batch changes a draw's address.
    full_scope = {key: base[key] for key in ("context", "bookIds", "portfolioIds")}
    all_factors = risk.call("portfolio/risk/catalog", full_scope)
    history = risk.call(
        "portfolio/risk/history",
        {
            "scope": full_scope,
            "pricingPolicy": all_factors["pricingPolicy"],
            "policy": {**all_factors["history"]["profile"], "minimumSamples": 10},
            "calendar": {
                "revision": {
                    "catalogId": manifest["referenceCatalogId"],
                    "revisionId": manifest["referenceRevisionId"],
                },
                "code": "weekdays_utc",
            },
            "from": "2020-12-01",
            "to": "2020-12-19",
            "closeTime": "16:00:00",
            "ambiguousTime": "reject",
            "invalidTime": "reject",
        },
        timeout=300,
    )
    profile = all_factors["monteCarlo"]
    print(
        "RISK_POOL_INPUT="
        + json.dumps(
            {
                "paths": paths,
                "factors": len(all_factors["factors"]),
                "historyFrom": history["request"]["from"],
                "historyTo": history["request"]["to"],
                "historyManifestBytes": len(
                    json.dumps(history["manifest"], separators=(",", ":")).encode()
                ),
            }
        ),
        flush=True,
    )
    requests = [
        {
            "history": history["request"],
            "policy": {
                **profile["profile"],
                **profile["defaults"],
                "paths": paths,
                "seed": seed,
            },
        }
        for seed in ("42", "43")
    ]
    references = [
        risk.call("portfolio/risk/monte-carlo", request, timeout=300)
        for request in requests
    ]
    for reference in references:
        study = reference["monteCarlo"]
        assert study["result"]["available"] and study["result"]["samples"] == paths
        assert any(
            Fraction(change) != 0
            for sample in study["generation"]["samples"]
            for change in sample["changes"]
        )
        assert any(
            Fraction(loss) != 0
            for row in study["matrix"]["rows"]
            for loss in row["losses"]
        )
        assert (
            reference["work"]["unitPricerCalls"]
            > reference["work"]["uniqueValuations"] * 2
        ), "Flat draws must not qualify a repricing workload"
    jobs = [
        risk.call(
            "portfolio/risk/monte-carlo/jobs",
            {"requestId": str(uuid4()), "request": request},
            timeout=300,
        )
        for request in requests
    ]
    run_id = str(uuid4())
    ladder_jobs = [
        risk.call(
            "portfolio/risk/jobs",
            {
                "requestId": str(uuid4()),
                "request": part,
                "run": {"id": run_id, "part": index + 1, "parts": len(ladder_parts)},
            },
            timeout=300,
        )
        for index, part in enumerate(ladder_parts)
    ]
    generation = capacity(2)
    overlap = False
    assignments = {}
    last_observation = time.monotonic()
    with ThreadPoolExecutor(max_workers=2) as executor:
        futures = [executor.submit(worker, task) for task in tasks]
        while any(not future.done() for future in futures):
            if time.monotonic() - last_observation > 30:
                observe(2, generation)
                last_observation = time.monotonic()
            assignment = pool()
            busy = [task for task in assignment["tasks"] if task["state"] == "busy"]
            overlap = overlap or len(busy) == 2
            assignments.update(
                {
                    task["workload"]["jobId"]: task["id"]
                    for task in busy
                    if task.get("workload")
                }
            )
            time.sleep(0.1)
        measured = {
            result["task"]: result for result in (future.result() for future in futures)
        }
    assert overlap, (
        "Two active worker jobs did not overlap; no concurrency claim is justified"
    )
    assert set(assignments) == {job["jobId"] for job in jobs}, (
        "The running UI did not identify the two complete simulations"
    )
    ladder_measurements = []
    for job in ladder_jobs:
        observe(2, generation)
        ladder_measurements.append(worker(tasks[0]))
        assert receipt(job["id"])["state"] == "completed", (
            "The next queued ladder part did not finish"
        )
    reports = []
    for index, (job, reference) in enumerate(zip(jobs, references)):
        result = receipt(job["jobId"])
        assert result["state"] == "completed", result.get("error")
        report = result["result"]
        study = report["monteCarlo"]
        assert study["result"]["available"] and study["result"]["samples"] == paths
        assert (
            len(study["generation"]["samples"]) == len(study["matrix"]["rows"]) == paths
        )
        assert (
            study["result"]["partitions"]
            and study["exposures"]
            and not report["excludedPositions"]
        )
        assert study == reference["monteCarlo"], (
            "Worker simulation differs from exact direct execution"
        )
        # Independent fractional-tail oracle, after netting each native partition.
        exposures = {entry["id"]: entry for entry in study["exposures"]}

        def partition_key(entry: dict[str, Any]):
            return entry["measure"], json.dumps(entry["currency"], sort_keys=True)

        assert {partition_key(p) for p in study["result"]["partitions"]} == {
            partition_key(e) for e in exposures.values()
        }
        for row in study["matrix"]["rows"]:
            for column_index, key in enumerate(study["matrix"]["columns"]):
                assert Fraction(row["losses"][column_index]) == Fraction(
                    exposures[key]["baseValue"]
                ) - Fraction(row["scenarioValues"][column_index])
        for partition in study["result"]["partitions"]:
            columns = [
                i
                for i, key in enumerate(study["matrix"]["columns"])
                if (exposures[key]["measure"], exposures[key]["currency"])
                == (partition["measure"], partition["currency"])
            ]
            losses = sorted(
                sum(Fraction(row["losses"][i]) for i in columns)
                for row in study["matrix"]["rows"]
            )
            confidence = Fraction(study["request"]["policy"]["confidence"])
            rank = (
                len(losses) * confidence.numerator + confidence.denominator - 1
            ) // confidence.denominator
            mass = len(losses) * (1 - confidence)
            left = mass
            tail = Fraction()
            for loss in reversed(losses):
                take = min(left, Fraction(1))
                tail += take * loss
                left -= take
                if not left:
                    break
            assert Fraction(partition["valueAtRisk"]) == losses[rank - 1]
            assert Fraction(partition["expectedShortfall"]) == tail / mass
        reports.append(
            {
                "kind": "full_pv_monte_carlo",
                "seed": requests[index]["policy"]["seed"],
                "paths": study["result"]["samples"],
                "heldInstruments": report["heldInstruments"],
                "nativeExposures": len(study["exposures"]),
                "factors": len(study["factors"]),
                "work": report["work"],
                "worker": measured[assignments[job["jobId"]]],
            }
        )
    ladder_results = [receipt(job["id"])["result"] for job in ladder_jobs]
    for result, reference in zip(ladder_results, ladder_references):
        for key in ("context", "inputs", "scenario", "factors", "excludedPositions"):
            assert result[key] == reference[key], ("ladder", key)
    assert sum(len(result["factors"]) for result in ladder_results) == len(
        ladder["bumps"]
    )
    reports.append(
        {
            "kind": "complete_book_delta_ladder",
            "books": 1,
            "factors": len(ladder["bumps"]),
            "heldInstruments": ladder_results[0]["heldInstruments"],
            "parts": len(ladder_parts),
            "workByPart": [result["work"] for result in ladder_results],
            "workers": ladder_measurements,
        }
    )
    capacity(0)
    summary = {
        "protocol": "local_managed_pool_workload_v1",
        "placement": "simulated inventory; two real local worker processes",
        "concurrentWorkerJobs": 2,
        "environment": {
            "platform": platform.platform(),
            "machine": platform.machine(),
            "logicalCpus": os.cpu_count(),
            "build": "Debug",
            "database": "stock PostgreSQL 19",
            "workers": 2,
        },
        "workloads": reports,
    }
    print("RISK_POOL_WORKLOAD=" + json.dumps(summary), flush=True)
    print(
        f"PASS two concurrent {paths}-path full-PV simulations, independent tail oracles, complete-book delta ladder, exact direct/worker parity and truthful owned workload projection",
        flush=True,
    )
