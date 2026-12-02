"""PPA workers reconstruct their own inputs and reject unadmitted descendants."""

from __future__ import annotations

import json
from collections.abc import Callable
from copy import deepcopy
from datetime import date, timedelta
from typing import TYPE_CHECKING, Any
from uuid import uuid4

from tools.native_read_transport import select_owned_inputs

if TYPE_CHECKING:
    from tools.preview_client import PreviewClient


def run_checks(
    c: PreviewClient,
    query: Callable[..., Any],
    manifest: dict[str, Any],
    request: dict[str, Any],
    ppa_trade,
):
    """Checks PPA risk workers' input custody, revocation and descendant refusal.

    Args:
        c: Preview client that submits the risk job.
        query: Runs SQL on the preview database and returns its text output.
        manifest: Synthetic fixture manifest with the seeded catalog and workspace ids.
        request: Portfolio risk request over the PPA books.
        ppa_trade: Id of the booked PPA trade.

    Raises:
        AssertionError: When a fenced or cancelled worker keeps reading PPA identities,
            or builds a source outside its admitted descendants.
    """
    catalog, tenant, workspace = (
        manifest[k] for k in ("catalogId", "tenantId", "workspaceId")
    )
    first = c.call(
        "portfolio/risk/jobs", {"requestId": str(uuid4()), "request": request}
    )
    stored = json.loads(
        query(f"SELECT row_to_json(j) FROM risk.jobs j WHERE id='{first['id']}';")
    )
    inputs = select_owned_inputs(
        catalog,
        {
            "id": stored["context_id"],
            "effective_on": stored["input_business_on"],
            "known_at": stored["input_known_at"],
            "system_id": stored["input_system_id"],
            "timeline": stored["input_timeline"],
        },
    )
    second_frame = deepcopy(stored["frame"])
    second_frame["ppaReadContexts"] = []

    def literal(value):
        return "'" + json.dumps(value).replace("'", "''") + "'::jsonb"

    token = query(
        "SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
        f"'https://preview.invalid','risk','human_interactive','{tenant}','{workspace}',NULL,'preview_runtime',120);"
    )
    submitted = json.loads(
        query(
            f"BEGIN;SET LOCAL SESSION AUTHORIZATION preview_runtime;SELECT security.use_context('{token}');"
            + inputs
            + f"SELECT security.use_market_context('{catalog}','{stored['context_id']}');SELECT security.use_trading_context('{catalog}','{stored['valuation_at']}');"
            f"SELECT risk.submit('{catalog}','{uuid4()}','{stored['context_id']}','{stored['revision_id']}','{stored['valuation_at']}',{literal(stored['request'])},{literal(second_frame)});COMMIT;"
        )
    )

    def worker(sql: str):
        return query("SET SESSION AUTHORIZATION preview_risk_worker;" + sql)

    claims = [
        json.loads(
            worker(f"SELECT risk.claim(60,'{stored['request']['engineVersion']}');")
        )
        for _ in range(2)
    ]
    by_id = {claim["jobId"]: claim for claim in claims}
    a, b = by_id[first["id"]], by_id[submitted["jobId"]]
    metadata = f"security.risk_ppa_trade_heads('{catalog}',ARRAY[{','.join(repr(book) + '::uuid' for book in request['bookIds'])}],ARRAY['{ppa_trade}'::uuid])"

    def runtime_bind():
        fresh = query(
            "SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
            f"'https://preview.invalid','risk','human_interactive','{tenant}','{workspace}',NULL,'preview_runtime',120);"
        )
        return (
            f"SET SESSION AUTHORIZATION preview_runtime;SELECT security.use_context('{fresh}');"
            + inputs
            + f"SELECT security.use_market_context('{catalog}','{stored['context_id']}');SELECT security.use_trading_context('{catalog}','{stored['valuation_at']}');"
        )

    worker_bind = f"SET SESSION AUTHORIZATION preview_risk_worker;SELECT risk.bind('{a['jobId']}','{a['leaseToken']}');"
    reference = query(
        f"SELECT reference_catalog_id FROM trading.ppa_trade_revisions WHERE trade_id='{ppa_trade}' LIMIT 1;"
    )
    unrelated = query(
        f"SELECT trade_id FROM trading.trade_revisions WHERE book_id='{request['bookIds'][0]}' LIMIT 1;"
    )
    unrelated_metadata = metadata.replace(ppa_trade, unrelated)
    assert (
        query(
            "BEGIN;" + runtime_bind() + f"SELECT count(*) FROM {metadata};ROLLBACK;"
        ).splitlines()[-1]
        == "1"
    )
    revoke = f"DELETE FROM security.reference_catalog_scopes WHERE catalog_id='{reference}' AND tenant_id='{tenant}' AND workspace_id='{workspace}';"
    query(
        "BEGIN;"
        + runtime_bind()
        + f"""RESET SESSION AUTHORIZATION;{revoke}
        SET SESSION AUTHORIZATION preview_runtime;
        DO $$BEGIN IF NOT security.trading_access('{catalog}','ReadTrades') OR NOT security.market_access('{catalog}','ReadMarketData')
         OR security.reference_access('{reference}','ReadMarketData') THEN RAISE EXCEPTION 'Reference revocation did not isolate the intended authority';END IF;
         IF EXISTS(SELECT * FROM {unrelated_metadata}) THEN RAISE EXCEPTION 'An unrelated selection returned a PPA identity';END IF;
         IF EXISTS(SELECT * FROM {metadata} h WHERE h ? 'trade_id') THEN RAISE EXCEPTION 'PPA identities survived revoked reference authority';END IF;
         IF NOT EXISTS(SELECT * FROM {metadata} h WHERE h ? '__unavailable_ppa_identity') THEN RAISE EXCEPTION 'Unreadable PPA scope was not marked incomplete';END IF;END$$;
        ROLLBACK;"""
    )
    # Revocation changes the security epoch: an already bound worker must fail
    # its exact-attempt fence, independently of the per-head runtime predicate.
    query(
        "BEGIN;"
        + worker_bind
        + f"""RESET SESSION AUTHORIZATION;{revoke}
        SET SESSION AUTHORIZATION preview_risk_worker;
        DO $$BEGIN PERFORM * FROM {metadata};RAISE EXCEPTION 'PPA identities survived revoked worker reference authority';EXCEPTION WHEN insufficient_privilege THEN NULL;END$$;
        ROLLBACK;"""
    )
    for changes, expected in [
        ("lease_token=gen_random_uuid()", "risk_job_fence"),
        ("state='cancellation_requested'", "risk_job_cancelled"),
    ]:
        try:
            query(
                "BEGIN;"
                + worker_bind
                + f"RESET SESSION AUTHORIZATION;UPDATE risk.jobs SET {changes} WHERE id='{a['jobId']}';SET SESSION AUTHORIZATION preview_risk_worker;SELECT * FROM {metadata};ROLLBACK;"
            )
        except RuntimeError as error:
            assert expected in str(error), str(error)
        else:
            raise AssertionError(
                "A stale or cancelled worker kept reading PPA risk identities"
            )
    print(
        "PASS PPA risk identities withhold unreadable references and fence revoked, stale and cancelled workers",
        flush=True,
    )
    context = json.loads(
        query(
            f"SELECT json_build_object('effective',input_business_on,'known',input_known_at) FROM risk.jobs WHERE id='{a['jobId']}';"
        )
    )
    capture = f"security.resolve_operation_context('{catalog}','{context['effective']}','{context['known']}')"
    admitted = worker(
        f"BEGIN;SELECT risk.bind('{a['jobId']}','{a['leaseToken']}');SELECT {capture};COMMIT;"
    )
    assert admitted.splitlines()[-1] == stored["context_id"], admitted
    admitted = worker(
        f"BEGIN;SELECT risk.bind('{b['jobId']}','{b['leaseToken']}');SELECT {capture};COMMIT;"
    )
    assert admitted.splitlines()[-1] == stored["context_id"], admitted
    child_day = (
        date.fromisoformat(context["effective"]) + timedelta(days=1)
    ).isoformat()
    child_capture = f"security.resolve_operation_context('{catalog}','{child_day}','{context['known']}')"
    child = query(
        "BEGIN;" + runtime_bind() + f"SELECT {child_capture};ROLLBACK;"
    ).splitlines()[-1]
    assert (
        child != stored["context_id"]
        and child not in stored["frame"]["ppaReadContexts"]
        and child not in second_frame["ppaReadContexts"]
    )
    for claim in (a, b):
        try:
            worker(
                f"BEGIN;SELECT risk.bind('{claim['jobId']}','{claim['leaseToken']}');SELECT {child_capture};COMMIT;"
            )
        except RuntimeError as error:
            assert "risk_job_denied" in str(error), str(error)
        else:
            raise AssertionError(
                "A worker constructed an interval source outside its own admitted descendants."
            )
    print(
        "PASS same-source jobs reconstruct their own roots and each refuses an unadmitted interval descendant",
        flush=True,
    )
    instrument = query(
        f"SELECT instrument_id FROM trading.ppa_revision_bindings WHERE trade_id='{ppa_trade}' LIMIT 1;"
    )
    source = manifest["ppa"]["series"][manifest["ppa"]["assets"][0] + "_60"]["forecast"]
    terms = f"security.read_ppa_terms('{catalog}','{instrument}')"
    header = f"market_data.read_interval_series_header('{source}')"
    worker(
        f"BEGIN;SELECT risk.bind('{a['jobId']}','{a['leaseToken']}');SELECT {terms};SELECT {header};COMMIT;"
    )
    query(f"""BEGIN;SET SESSION AUTHORIZATION preview_risk_worker;
        SELECT risk.bind('{a["jobId"]}','{a["leaseToken"]}');RESET SESSION AUTHORIZATION;
        UPDATE risk.workers SET enabled=false WHERE login='preview_risk_worker';
        SET SESSION AUTHORIZATION preview_risk_worker;
        DO $$BEGIN PERFORM {terms};RAISE EXCEPTION 'PPA terms survived revoked worker authority';EXCEPTION WHEN insufficient_privilege THEN NULL;END$$;
        DO $$BEGIN PERFORM {header};RAISE EXCEPTION 'PPA source metadata survived revoked worker authority';EXCEPTION WHEN insufficient_privilege THEN NULL;END$$;
        ROLLBACK;""")
    print(
        "PASS PPA definer reads reject revoked worker authority while the represented user remains authorized",
        flush=True,
    )
    for claim in claims:
        c.call("portfolio/risk/jobs/" + claim["jobId"] + "/cancel", {})
        worker(
            f"SELECT risk.acknowledge_cancel('{claim['jobId']}','{claim['leaseToken']}');"
        )
