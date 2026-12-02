"""Negative migration/admission checks in a harness-owned stock database."""

import json
from collections.abc import Callable
from copy import deepcopy
from typing import Any
from uuid import uuid4

from tools.native_read_transport import select_owned_inputs


def upgrade_checks(query: Callable[[str], Any], migration: str):
    """Checks the migration refuses an altered `risk.axis_commands` helper.

    Args:
        query: Runs SQL on the owned preview database and returns its output.
        migration: SQL text of the historical risk migration.

    Raises:
        AssertionError: When the migration accepts a changed helper.
    """
    guard = migration[
        : migration.index("CREATE OR REPLACE FUNCTION risk.axis_commands")
    ]
    definition = query(
        "SELECT pg_get_functiondef('risk.axis_commands(jsonb)'::regprocedure);"
    )
    changed = definition.replace("BEGIN", "BEGIN PERFORM 1;", 1)
    assert changed != definition
    for mutation in (
        changed + ";",
        "ALTER FUNCTION risk.axis_commands(jsonb) SET search_path=pg_catalog,public;",
        "GRANT EXECUTE ON FUNCTION risk.axis_commands(jsonb) TO PUBLIC;",
        "ALTER FUNCTION risk.axis_commands(jsonb) OWNER TO openetrm_runtime;",
    ):
        try:
            query("BEGIN;" + mutation + guard + "ROLLBACK;")
        except RuntimeError as error:
            assert "historical_risk_upgrade" in str(error), str(error)
        else:
            raise AssertionError(
                "Changed privileged helper accepted historical upgrade"
            )
    assert (
        query("SELECT pg_get_functiondef('risk.axis_commands(jsonb)'::regprocedure);")
        == definition
    )
    print(
        "PASS historical upgrade: altered helper body, ACL, owner and search path refuse atomically",
        flush=True,
    )


def admission_checks(query: Callable[..., Any], manifest: dict[str, Any], job_id):
    """Checks malformed historical risk requests refuse without side effects.

    Args:
        query: Runs SQL on the owned preview database and returns its output.
        manifest: Preview manifest with the synthetic catalog, tenant and workspace
            ids.
        job_id: Id of a completed historical risk job whose request is varied.

    Raises:
        AssertionError: When an invalid historical admission is accepted.
    """
    catalog, tenant, workspace = (
        manifest[k] for k in ("catalogId", "tenantId", "workspaceId")
    )
    row = json.loads(
        query(
            f"SELECT jsonb_build_object('request',request,'frame',frame,'context',context_id,'revision',revision_id,'at',valuation_at,'input',jsonb_build_object('id',context_id,'effective_on',input_business_on,'known_at',input_known_at,'system_id',input_system_id,'timeline',input_timeline)) FROM risk.jobs WHERE id='{job_id}';"
        )
    )
    literal = lambda value: "'" + json.dumps(value).replace("'", "''") + "'::jsonb"

    def submit(request, frame=None):
        token = query(
            f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context('https://preview.invalid','risk','human_interactive','{tenant}','{workspace}',NULL,'preview_runtime',60);"
        )
        return query(
            f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{token}');"
            + select_owned_inputs(catalog, row["input"])
            + f"SELECT security.use_market_context('{catalog}','{row['context']}');SELECT security.use_trading_context('{catalog}','{row['at']}');SELECT risk.submit('{catalog}','{uuid4()}','{row['context']}','{row['revision']}','{row['at']}',{literal(request)},{literal(frame or row['frame'])});COMMIT;"
        )

    cases = []
    for factors in ([], row["request"]["historical"]["factors"] * 2):
        bad = deepcopy(row["request"])
        bad["historical"]["factors"] = factors
        cases.append((bad, "risk_historical_input"))
    for field in ("joint", "parametric"):
        bad = deepcopy(row["request"])
        bad[field] = {}
        cases.append((bad, "risk_historical_input"))
    bad = deepcopy(row["request"])
    bad["historical"]["policy"]["horizon"] = "ten_days"
    cases.append((bad, "risk_historical_input"))
    bad = deepcopy(row["request"])
    bad["detail"] = "books"
    cases.append((bad, "risk_historical_input"))
    for extra in (False, True):
        bad = deepcopy(row["request"])
        replacement = deepcopy(bad["historical"]["factors"][0])
        replacement["target"]["contract"] = str(uuid4())
        if extra:
            bad["historical"]["factors"].append(replacement)
        else:
            bad["historical"]["factors"][0] = replacement
        cases.append((bad, "risk_historical_input" if extra else "risk_axis_input"))
    for request, expected in cases:
        try:
            submit(request)
        except RuntimeError as error:
            assert expected in str(error), str(error)
        else:
            raise AssertionError("Invalid historical admission accepted")
    assert (
        query(
            f"SELECT count(*) FROM risk.jobs WHERE id='{job_id}' AND state='completed';"
        )
        == "1"
    )
    print(
        "PASS historical SQL admission: missing/duplicate factors, mixed envelopes, foreign horizon and partial-book detail refuse without changing the completed run",
        flush=True,
    )
