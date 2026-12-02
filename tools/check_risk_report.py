"""Bounded artifact custody and a previously over-limit full-PV report in an owned fixture."""

from __future__ import annotations

import json
import select
import subprocess
import time
from collections.abc import Callable
from concurrent.futures import ThreadPoolExecutor
from fractions import Fraction
from pathlib import Path
from typing import Any
from uuid import uuid4

from tools.check_managed_pool import selected_request
from tools.preview_client import PreviewClient


def verify_samples(report: dict[str, Any], paths: int):
    """Checks the Monte Carlo matrix losses and exact VaR/ES per partition.

    Args:
        report: Completed Monte Carlo risk report.
        paths: Number of simulated paths the report must hold.
    """
    study = report["monteCarlo"]
    matrix = study["matrix"]
    exposures = {e["id"]: e for e in study["exposures"]}
    assert study["result"]["available"] and study["result"]["samples"] == paths
    assert len(matrix["rows"]) == len(study["generation"]["samples"]) == paths
    assert exposures and not report["excludedPositions"]
    assert len(exposures) == len(study["exposures"])
    assert len(matrix["columns"]) == len(exposures) and set(matrix["columns"]) == set(
        exposures
    )

    def partition_key(entry: dict[str, Any]):
        return entry["measure"], json.dumps(entry["currency"], sort_keys=True)

    partitions = study["result"]["partitions"]
    keys = [partition_key(p) for p in partitions]
    assert len(keys) == len(set(keys)) and set(keys) == {
        partition_key(e) for e in exposures.values()
    }
    for row in matrix["rows"]:
        assert (
            len(row["losses"]) == len(row["scenarioValues"]) == len(matrix["columns"])
        )
        for i, key in enumerate(matrix["columns"]):
            assert Fraction(row["losses"][i]) == Fraction(
                exposures[key]["baseValue"]
            ) - Fraction(row["scenarioValues"][i])
    assert report["work"]["unitPricerCalls"] > report["work"]["uniqueValuations"] * 2
    assert any(
        Fraction(change) != 0
        for sample in study["generation"]["samples"]
        for change in sample["changes"]
    )
    assert any(Fraction(loss) != 0 for row in matrix["rows"] for loss in row["losses"])
    alpha = Fraction(study["request"]["policy"]["confidence"])
    for partition in partitions:
        indices = [
            i
            for i, key in enumerate(matrix["columns"])
            if (exposures[key]["measure"], exposures[key]["currency"])
            == (partition["measure"], partition["currency"])
        ]
        losses = []
        for row in matrix["rows"]:
            losses.append(sum(Fraction(row["losses"][i]) for i in indices))
        ordered = sorted(losses)
        rank = (paths * alpha.numerator + alpha.denominator - 1) // alpha.denominator
        mass = paths * (1 - alpha)
        left = mass
        integral = 0
        for loss in reversed(ordered):
            take = min(left, Fraction(1))
            integral += take * loss
            left -= take
            if not left:
                break
        assert Fraction(partition["valueAtRisk"]) == ordered[rank - 1]
        assert Fraction(partition["expectedShortfall"]) == integral / mass


def request(
    client: PreviewClient, manifest: dict[str, Any], paths: int, seed: str = "42"
):
    """Returns a Monte Carlo request over weekday history with `paths` and `seed`.

    Args:
        client: Risk client that reads the catalog and history.
        manifest: Synthetic fixture manifest naming the reference catalog and revision.
        paths: Number of simulated paths.
        seed: Random seed of the simulation.

    Returns:
        The history request and Monte Carlo policy.
    """
    _, base = selected_request(client)
    scope = {key: base[key] for key in ("context", "bookIds", "portfolioIds")}
    catalog = client.call("portfolio/risk/catalog", scope, timeout=300)
    history = client.call(
        "portfolio/risk/history",
        {
            "scope": scope,
            "pricingPolicy": catalog["pricingPolicy"],
            "policy": {**catalog["history"]["profile"], "minimumSamples": 60},
            "calendar": {
                "revision": {
                    "catalogId": manifest["referenceCatalogId"],
                    "revisionId": manifest["referenceRevisionId"],
                },
                "code": "weekdays_utc",
            },
            "from": "2020-01-06",
            "to": "2020-12-19",
            "closeTime": "16:00:00",
            "ambiguousTime": "reject",
            "invalidTime": "reject",
        },
        timeout=300,
    )
    profile = catalog["monteCarlo"]
    return {
        "history": history["request"],
        "policy": {
            **profile["profile"],
            **profile["defaults"],
            "paths": paths,
            "seed": seed,
        },
    }


def storage_checks(
    client: PreviewClient,
    query: Callable[..., Any],
    psql: list[Path | str],
    environment: dict[str, str],
):
    """Checks risk report artifact storage, retries, leases and cleanup.

    Args:
        client: Risk client that submits and reads the jobs.
        query: Runs SQL on the preview database and returns its text output.
        psql: psql command line for the owned database, holding the first publication open.
        environment: Process environment for that psql session.

    Raises:
        AssertionError: When a concurrent publication retry does not wait on the first commit.
    """
    _, base = selected_request(client)
    submitted = client.call(
        "portfolio/risk/jobs", {"requestId": str(uuid4()), "request": base}
    )
    jid = submitted["id"]
    engine = query(f"SELECT request->>'engineVersion' FROM risk.jobs WHERE id='{jid}'")
    prefix = "SET SESSION AUTHORIZATION preview_risk_worker;"
    claim = json.loads(query(prefix + f"SELECT risk.claim(300,'{engine}')"))
    assert claim["jobId"] == jid
    token = claim["leaseToken"]
    # A valid JSON byte sequence whose UTF-8 representation crosses the inline
    # threshold. It exercises storage independently of a pricer's algorithm.
    query(
        prefix
        + f"""DO $$DECLARE bytes bytea=convert_to('{{"evidence":"'||repeat('x',9*1048576)||'"}}','UTF8');part bytea;BEGIN
      FOR i IN 0..(octet_length(bytes)-1)/1048576 LOOP
       part=substring(bytes FROM i*1048576+1 FOR 1048576);
       PERFORM risk.stage_report_chunk('{jid}','{token}',i,part,encode(sha256(part),'hex'));
       PERFORM risk.stage_report_chunk('{jid}','{token}',i,part,encode(sha256(part),'hex'));
      END LOOP;
      BEGIN PERFORM risk.stage_report_chunk('{jid}','{token}',0,'changed',encode(sha256('changed'::bytea),'hex'));RAISE EXCEPTION 'Expected conflict';
       EXCEPTION WHEN raise_exception THEN IF SQLERRM<>'risk_report_conflict' THEN RAISE;END IF;END;
      BEGIN PERFORM risk.stage_report_chunk('{jid}',gen_random_uuid(),0,'x',encode(sha256('x'::bytea),'hex'));RAISE EXCEPTION 'Expected fence';
       EXCEPTION WHEN insufficient_privilege THEN NULL;END;
    END$$;"""
    )
    assert client.call("portfolio/risk/jobs/" + jid)["result"] is None
    artifact = json.loads(
        query(f"""SELECT jsonb_build_object('protocol','risk_report_utf8_chunks_v1','bytes',sum(octet_length(payload)),
     'chunks',jsonb_agg(jsonb_build_object('index',chunk_index,'bytes',octet_length(payload),'sha256',digest) ORDER BY chunk_index),
     'digest',encode(sha256(convert_to('risk_report_utf8_chunks_v1'||E'\\n'||string_agg(chunk_index::text||':'||octet_length(payload)::text||':'||digest||E'\\n','' ORDER BY chunk_index),'UTF8')),'hex'))
     FROM risk.report_chunks WHERE job_id='{jid}';""")
    )
    payload = json.dumps({"reportStorage": artifact, "summary": {}})
    bad = json.dumps({"reportStorage": {**artifact, "digest": "0" * 64}, "summary": {}})
    query(
        prefix
        + f"""DO $$BEGIN
     BEGIN PERFORM risk.finish('{jid}','{token}','{bad}',NULL);RAISE EXCEPTION 'Expected manifest refusal';
      EXCEPTION WHEN raise_exception THEN IF SQLERRM<>'risk_report_manifest' THEN RAISE;END IF;END;
    END$$;"""
    )
    # Hold the first successful publication before commit. A retry must wait,
    # reread the completed attempt, then return its first outcome.
    publishing = subprocess.Popen(
        psql,
        env=environment,
        stdin=subprocess.PIPE,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        text=True,
    )
    try:
        publishing.stdin.write(
            prefix + f"BEGIN;SELECT risk.finish('{jid}','{token}','{payload}',NULL);\n"
        )
        publishing.stdin.flush()
        assert (
            select.select([publishing.stdout], [], [], 10)[0]
            and publishing.stdout.readline().strip() == "completed"
        )
        with ThreadPoolExecutor(max_workers=1) as executor:
            retry = executor.submit(
                query,
                prefix + f"SELECT risk.finish('{jid}','{token}','{payload}',NULL)",
            )
            deadline = time.monotonic() + 5
            while time.monotonic() < deadline:
                if (
                    query(
                        "SELECT count(*) FROM pg_stat_activity WHERE wait_event='transactionid' AND query LIKE '%risk.finish%'"
                    )
                    == "1"
                ):
                    break
                time.sleep(0.02)
            else:
                raise AssertionError(
                    "Concurrent publication retry did not wait on the first commit"
                )
            _out, error = publishing.communicate("COMMIT;\n\\q\n", timeout=10)
            assert publishing.returncode == 0, error
            assert retry.result(timeout=10) == "completed"
    finally:
        if publishing.poll() is None:
            publishing.kill()
            publishing.wait()
    assert (
        query(prefix + f"SELECT risk.finish('{jid}','{token}','{payload}',NULL)")
        == "completed"
    )
    query(
        prefix
        + f"""DO $$BEGIN
     BEGIN PERFORM risk.finish('{jid}','{token}','{bad}',NULL);RAISE EXCEPTION 'Expected conflicting retry refusal';
      EXCEPTION WHEN insufficient_privilege THEN NULL;END;
    END$$;"""
    )
    complete = client.call("portfolio/risk/jobs/" + jid)
    assert complete["result"]["evidence"] == "x" * (9 * 1048576)
    other = PreviewClient(client.url)
    other.bootstrap()
    other.call("profile", {"profile": "admin"})
    other.call(f"portfolio/risk/jobs/{jid}/result/{artifact['digest']}/0", expected=403)
    assert (
        query(
            "SELECT has_table_privilege('openetrm_runtime','risk.report_chunks','SELECT')"
        )
        == "f"
    )
    # Cancelled and failed attempts must not retain unpublished bytes.
    for terminal in ("failed", "cancelled"):
        pending = client.call(
            "portfolio/risk/jobs", {"requestId": str(uuid4()), "request": base}
        )["id"]
        owned = json.loads(query(prefix + f"SELECT risk.claim(300,'{engine}')"))
        assert owned["jobId"] == pending
        lease = owned["leaseToken"]
        query(
            prefix
            + f"SELECT risk.stage_report_chunk('{pending}','{lease}',0,'x',encode(sha256('x'::bytea),'hex'))"
        )
        if terminal == "failed":
            query(
                prefix
                + f"SELECT risk.finish('{pending}','{lease}',NULL,'risk_report_manifest')"
            )
        else:
            client.call("portfolio/risk/jobs/" + pending + "/cancel", {})
            query(prefix + f"SELECT risk.acknowledge_cancel('{pending}','{lease}')")
        assert (
            query(f"SELECT count(*) FROM risk.report_chunks WHERE job_id='{pending}'")
            == "0"
        )
    print(
        "PASS artifact storage: exact retry, conflicting bytes, lease fence, atomic manifest, private staging, owner-only pages, failed/cancelled cleanup",
        flush=True,
    )


def check_summary_dependency(query: Callable[[str], Any], migration: Path):
    """Checks a dependent `risk.summary` caller keeps inline and artifact parity.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        migration: Migration file about to be applied.
    """
    from tools.assistant_context import migration_body

    sample = json.dumps(
        {
            "request": {
                "bumps": [],
                "monteCarlo": {"policy": {"confidence": "0.99", "paths": 1024}},
            },
            "frame": {},
            "result": {"monteCarlo": {"result": {"available": True}}},
            "state": "completed",
        }
    )
    query(f"""BEGIN;
      CREATE FUNCTION pg_temp.dependent_risk_summary(job risk.jobs) RETURNS jsonb LANGUAGE sql
       BEGIN ATOMIC SELECT risk.summary(job);END;
      CREATE TEMP TABLE summary_sample AS SELECT job,pg_temp.dependent_risk_summary(job) expected
       FROM(SELECT jsonb_populate_record(NULL::risk.jobs,'{sample}'::jsonb) job)s;
      {migration_body(migration.read_text())}
      DO $$DECLARE sample record;artifact risk.jobs;BEGIN
       SELECT * INTO STRICT sample FROM summary_sample;
       IF sample.expected->'calibrationAvailable' IS DISTINCT FROM 'true'::jsonb
        OR pg_temp.dependent_risk_summary(sample.job) IS DISTINCT FROM sample.expected
       THEN RAISE EXCEPTION 'Inline summary changed';END IF;
       artifact=sample.job;artifact.result=jsonb_build_object('reportStorage',jsonb_build_object('protocol','risk_report_utf8_chunks_v1'),'summary',artifact.result);
       IF pg_temp.dependent_risk_summary(artifact) IS DISTINCT FROM sample.expected
       THEN RAISE EXCEPTION 'Existing parsed caller did not reach artifact summary';END IF;
      END$$;ROLLBACK;""")
    print(
        "PASS existing parsed summary caller retains inline parity and reads artifact availability",
        flush=True,
    )


def run_checks(
    url: str,
    manifest: dict[str, Any],
    query: Callable[[str], Any],
    run_worker: Callable[..., Any],
    psql: list[Path | str],
    environment: dict[str, str],
):
    """Runs artifact checks and a large full-PV Monte Carlo job; returns its study.

    Args:
        url: Base URL of the preview API.
        manifest: Synthetic fixture manifest naming the seeded ids.
        query: Runs SQL on the preview database and returns its text output.
        run_worker: Runs one risk worker pass over the queued jobs.
        psql: psql command line for the owned database.
        environment: Process environment for the psql sessions.

    Returns:
        The job id and its Monte Carlo study.
    """
    client = PreviewClient(url)
    client.bootstrap()
    client.call("profile", {"profile": "risk"})
    storage_checks(client, query, psql, environment)
    paths = 1024
    body = request(client, manifest, paths)
    job = client.call(
        "portfolio/risk/monte-carlo/jobs",
        {"requestId": str(uuid4()), "request": body},
        timeout=300,
    )
    run_worker()
    receipt = client.call("portfolio/risk/jobs/" + job["id"], timeout=300)
    assert receipt["state"] == "completed", receipt.get("error")
    assert receipt["resultArtifact"]["bytes"] > 30_000_000
    verify_samples(receipt["result"], paths)
    print(
        "PASS large full-PV retained Monte Carlo "
        + json.dumps(
            {
                "bytes": receipt["resultArtifact"]["bytes"],
                "chunks": len(receipt["resultArtifact"]["chunks"]),
                "work": receipt["result"]["work"],
                "paths": paths,
            }
        ),
        flush=True,
    )
    return {"jobId": job["id"], "study": receipt["result"]["monteCarlo"]}
