"""Economic projection of exact native physical parents, stock and principal."""

import json
import os
import shutil
import subprocess
import sys
from collections.abc import Callable
from datetime import datetime, timedelta
from pathlib import Path
from typing import Any
from uuid import uuid4

from tools.check_gas_principal_carrying import checks as principal_checks
from tools.check_gas_principal_carrying import fixture as principal_fixture
from tools.check_reference_editing import main
from tools.close_session_fixture import sql_session
from tools.economic_worker_fixture import provision, run_saved
from tools.gas_physical_completion_fixture import complete


def fixture(root: Path):
    """The principal fixture with its source calendar extended to 2027.

    Args:
        root: Repository root holding the synthetic fixture files.

    Returns:
        The reference, market, security and manifest parts of the fixture.
    """
    reference, market, security, manifest = principal_fixture(root)
    calendar = "'source_business_days','test_utc',96,'2026-10-13','2026-10-17'"
    assert market.count(calendar) == 1
    return (
        reference,
        market.replace(
            calendar, "'source_business_days','test_utc',96,'2026-10-13','2027-01-01'"
        ),
        security,
        manifest,
    )


def checks(
    query: Callable[..., Any],
    manifest: dict[str, Any],
    *,
    future_origin: bool = False,
    closed: bool = False,
):
    """Runs the managed physical projection checks on captured parents.

    Args:
        query: Runs SQL on the owned database; raises `RuntimeError` on failure.
        manifest: Fixture manifest with the catalog, tenant, workspace, issuer
            and example instant.
        future_origin: Values one minute before the earliest final delivery
            occurrence, pinning the delivery contracts' marks.
        closed: Completes the physical parents first and values after they close.

    Raises:
        RuntimeError: When the physical projection check process fails.
    """
    principal_checks(query, manifest, carrying="nominal_mark_v1")
    catalog, tenant, workspace = (
        manifest[k] for k in ("catalogId", "tenantId", "workspaceId")
    )
    issuer = manifest["identityIssuer"]
    at = "2026-11-09T16:00:00Z" if closed else "2026-11-05T16:00:00Z"
    if future_origin:
        final = query(
            f"SELECT to_char(min(o.at) AT TIME ZONE 'UTC','YYYY-MM-DD\"T\"HH24:MI:SS.US\"Z\"') FROM settlement_data.futures_delivery_obligations d JOIN settlement_data.futures_margin_policy_occurrences o ON(o.catalog_id,o.policy_id,o.policy_revision,o.id)=(d.catalog_id,d.policy_id,d.policy_revision,d.final_occurrence_id) WHERE d.catalog_id='{catalog}';"
        )
        at = (
            (datetime.fromisoformat(final) - timedelta(minutes=1))
            .isoformat()
            .replace("+00:00", "Z")
        )
    query(
        "INSERT INTO security.role_permissions SELECT role_id,'RunScenario' FROM security.role_permissions WHERE permission='AmendTrade' ON CONFLICT DO NOTHING;"
    )

    def literal(value: dict[str, Any]):
        return "'" + json.dumps(value).replace("'", "''") + "'::jsonb"

    def call(sql: str):
        token = query(
            f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context('{issuer}','trader','human_interactive','{tenant}','{workspace}',NULL,'preview_runtime',60);"
        )
        return query(
            f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{token}');{sql}COMMIT;"
        )

    def capture(day: str | None = None):
        return call(
            f"SELECT security.resolve_operation_context('{catalog}','{day or at[:10]}',NULL);"
        )

    if closed:
        complete(query, manifest, call, capture)
    sql_session(
        query,
        manifest,
        "synthetic_native_physical_projection",
        "source_business_days",
        "16:00",
        ["nymex_ng"],
        [],
        effective=("2026-10-01", "2027-01-01"),
    )
    accounts = json.loads(
        query(
            f"SELECT jsonb_agg(to_jsonb(a) ORDER BY id) FROM trading.gas_owned_accounts a WHERE catalog_id='{catalog}';"
        )
    )
    selections = []
    for account in [] if closed else accounts:
        profile = {
            "profileId": str(uuid4()),
            "expectedRevision": 0,
            "implementation": "gas_accepted_quantity_lifecycle_projection_v3",
            "quantityDisposition": "retain_quantity_obligations_v1",
            "effectiveAt": "2026-10-01T00:00:00Z",
            "performances": [],
            "cashouts": [],
        }
        call(
            f"SELECT security.configure_gas_owned_projection('{catalog}','{uuid4()}','projection_profile','{account['id']}',{literal(profile)},'{at}','{capture()}',false);"
        )
        selections.append(
            {
                "accountId": account["id"],
                "profileId": profile["profileId"],
                "revision": 1,
            }
        )
    account = accounts[0]
    pins = json.loads(
        query(
            "SELECT jsonb_agg(o.id ORDER BY o.id) FROM market_data.observations o JOIN market_data.series s "
            "ON(s.catalog_id,s.revision_id,s.id)=(o.catalog_id,o.definition_revision_id,o.series_id) "
            f"WHERE(o.catalog_id,o.definition_revision_id,o.observed_at)=('{catalog}','{manifest['revisionId']}','{manifest['example']['at']}') "
            f"AND(o.role='parameter' OR s.contract_id='{account['mark_contract_id']}' OR {str(future_origin).lower()} AND s.contract_id IN(SELECT p.contract_id FROM settlement_data.futures_delivery_obligations d JOIN settlement_data.futures_margin_policies p ON(p.catalog_id,p.id,p.revision)=(d.catalog_id,d.policy_id,d.policy_revision) WHERE d.catalog_id='{catalog}'));"
        )
    )
    if closed:
        pins = []
    parents = json.loads(
        query(
            f"SELECT jsonb_agg(jsonb_build_object('tradeId',trade_id,'bindingId',binding_id) ORDER BY trade_id,binding_id) "
            f"FROM settlement_data.futures_delivery_obligations WHERE catalog_id='{catalog}';"
        )
    )
    contracts = json.loads(
        query(
            f"SELECT jsonb_agg(contract_id ORDER BY ordinal) FROM market_data.curve_members WHERE(catalog_id,revision_id,curve_code)="
            f"('{catalog}','{manifest['revisionId']}','nymex_ng');"
        )
    )
    host = query("SHOW unix_socket_directories;")
    packet = Path(host) / "native-physical-projection.json"
    packet.write_text(
        json.dumps(
            {
                "manifest": manifest,
                "host": host,
                "contextId": capture(),
                "at": at,
                "bookId": account["book_id"],
                "pins": pins,
                "contracts": contracts,
                "parents": parents,
                "gasProfiles": selections,
                "mode": "future" if future_origin else "closed" if closed else "active",
            }
        )
    )
    packet.chmod(0o600)
    root = Path(__file__).resolve().parents[1]
    frozen = Path(host) / "physical-economic-binaries"
    shutil.copytree(root / "tests/OpenEtrm.Api.Checks/bin/Debug/net10.0", frozen)
    provision(
        query,
        manifest,
        "synthetic_physical_continuation_worker",
        permissions=("ReadGasOwnedHoldings",),
    )
    result = subprocess.run(
        [
            os.environ.get("DOTNET", "dotnet"),
            str(frozen / "OpenEtrm.Api.Checks.dll"),
            "--gas-physical-projection",
            str(packet),
        ],
        cwd=root,
        capture_output=True,
        text=True,
        timeout=120,
        check=False,
    )
    if result.returncode:
        raise RuntimeError(result.stdout + result.stderr)
    print(result.stdout.strip(), flush=True)
    run_saved(
        query,
        manifest,
        packet,
        frozen,
        "synthetic_physical_continuation_worker",
        permissions=("ReadGasOwnedHoldings",),
        expected_jobs=1 if closed else 2,
    )


if __name__ == "__main__":
    closed = "--closed-parents" in sys.argv
    if closed:
        sys.argv.remove("--closed-parents")
    future = "--future-origin" in sys.argv
    if future:
        sys.argv.remove("--future-origin")
    if future and closed:
        raise ValueError("Select one explicit physical source fixture.")
    skip_build = "--no-build" in sys.argv
    if skip_build:
        sys.argv.remove("--no-build")
    else:
        build = subprocess.run(
            [
                os.environ.get("DOTNET", "dotnet"),
                "build",
                "tests/OpenEtrm.Api.Checks",
                "--no-restore",
            ],
            cwd=Path(__file__).resolve().parents[1],
            capture_output=True,
            text=True,
            timeout=120,
            check=False,
        )
        if build.returncode:
            raise RuntimeError(build.stdout + build.stderr)
    main(
        checks=lambda query, manifest: checks(
            query, manifest, future_origin=future, closed=closed
        ),
        fixture_factory=fixture,
    )
