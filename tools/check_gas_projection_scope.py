"""The managed scope boundary cannot recapture Gas authority after a base wait."""

import json
import os
import subprocess
from collections.abc import Callable
from datetime import date, timedelta
from pathlib import Path
from typing import Any
from uuid import uuid4

from tools.check_futures_margin_adoption import successor_grants
from tools.check_gas_owned_holdings import checks as baseline
from tools.check_lifecycle_economic_worker import children, worker_checks
from tools.check_lifecycle_economic_worker import upgrade_checks as worker_upgrade
from tools.check_reference_editing import main
from tools.owned_process import stop_owned_groups
from tools.preview_fixture import fixture as base_fixture


def fixture(root: Path):
    """Returns the base fixture with the preview identity issuer.

    Args:
        root: Repository root that holds the fixture sources.

    Returns:
        The reference, market and security SQL and the manifest.
    """
    reference, market, security, manifest = base_fixture(root)
    manifest["identityIssuer"] = "https://preview.invalid"
    return reference, market, security, manifest


def checks(query: Callable[..., Any], manifest: dict[str, Any], *, probe: str = "base"):
    """Checks that a base wait cannot recapture Gas scope authority or publish.

    Args:
        query: Runs SQL on the owned database and returns its text result.
        manifest: Fixture manifest with the catalog, tenant, workspace and issuer.
        probe: `base` for the base-wait probes, `callback` for the callback
            probes only, or `both`.
    """
    assert probe in ("base", "callback", "both")
    baseline(query, manifest, economic_worker=worker_checks)
    host = Path(query("SHOW unix_socket_directories;"))
    # The existing baseline retains an exact source-known future account/book.
    # No opening holding or artificial market input is needed for scope admission.
    path = host / "gas-owned-managed.json"
    retained = json.loads(path.read_text())
    signature = "settlement_data.futures_margin_preview_authority(uuid)"
    original = query(f"SELECT pg_get_functiondef('{signature}'::regprocedure);")
    needle = (
        "RETURN settlement_data.futures_margin_preview_authority_pre_risk(catalog);"
    )
    assert original.count(needle) == 1
    changed = original.replace(
        "job risk.jobs;BEGIN", "job risk.jobs;fixture_until timestamptz;BEGIN"
    )
    assert changed != original
    changed = changed.replace(
        needle,
        "fixture_until=settlement_data.futures_margin_preview_authority_pre_risk(catalog);"
        "PERFORM pg_sleep(4);RETURN fixture_until;",
    )
    path = host / "gas-scope-authority.json"
    root = Path(__file__).resolve().parents[1]

    def verify(test_case: str, book_id: str | None = None, context_id=None):
        selected = retained | {"testCase": test_case}
        if book_id is not None:
            selected["bookId"] = book_id
        if context_id is not None:
            selected["contextId"] = context_id
        path.write_text(json.dumps(selected))
        path.chmod(0o600)
        subprocess.run(
            [
                os.environ.get("DOTNET", "dotnet"),
                "run",
                "--project",
                "tests/OpenEtrm.Api.Checks",
                "--no-build",
                "--no-restore",
                "--",
                "--gas-scope-authority",
                str(path),
            ],
            cwd=root,
            check=True,
        )

    verify("original")
    catalog, tenant, workspace = (
        manifest[k] for k in ("catalogId", "tenantId", "workspaceId")
    )
    issuer = manifest["identityIssuer"]
    from tools.native_read_transport import captured_input

    original_inputs = captured_input(query, retained["contextId"])
    other_day = (
        date.fromisoformat(original_inputs["effective_on"]) + timedelta(days=1)
    ).isoformat()
    token = query(
        "SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
        f"'{issuer}','trader','human_interactive','{tenant}','{workspace}',NULL,'preview_runtime',60);"
    )
    retained["otherContextId"] = query(
        f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{token}');"
        f"SELECT security.resolve_operation_context('{catalog}','{other_day}','{original_inputs['known_at']}');COMMIT;"
    )
    assert retained["otherContextId"] != retained["contextId"]
    verify("changed_source")
    # Give this control an explicitly empty book and a later captured source
    # that includes its own typed metadata publication. Existing fixture books
    # may contain source-known future ownership even with an empty opening.
    no_gas_book = str(uuid4())
    query(
        "BEGIN;SELECT pg_advisory_xact_lock(730849102);"
        f"INSERT INTO trading.publications SELECT '{catalog}',coalesce(max(publication_order),0)+1,pg_current_xact_id() FROM trading.publications WHERE catalog_id='{catalog}';"
        f"INSERT INTO trading.books SELECT b.catalog_id,'{no_gas_book}',b.portfolio_id,'Synthetic scope without gas',p.publication_order,b.effective_at "
        "FROM trading.books b JOIN trading.publications p ON p.catalog_id=b.catalog_id AND p.publication_xid=pg_current_xact_id() "
        f"WHERE(b.catalog_id,b.id)=('{catalog}','{retained['bookId']}');COMMIT;"
    )
    token = query(
        "SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
        f"'{issuer}','trader','human_interactive','{tenant}','{workspace}',NULL,'preview_runtime',60);"
    )
    no_gas_context = query(
        f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{token}');"
        f"SELECT security.resolve_operation_context('{catalog}','2020-12-19',NULL);COMMIT;"
    )
    before = query(
        f"SELECT max(publication_order) FROM trading.publications WHERE catalog_id='{manifest['catalogId']}';"
    )
    if probe == "callback":
        from tools.gas_scope_callback_authority import checks as callback_checks

        callback_checks(query, manifest, verify)
        assert (
            query(
                f"SELECT max(publication_order) FROM trading.publications WHERE catalog_id='{manifest['catalogId']}';"
            )
            == before
        )
        return
    try:
        query(changed)
        with successor_grants(
            query,
            manifest,
            "trader",
            "ReadGasOwnedHoldings",
            issuer=manifest["identityIssuer"],
        ):
            verify("gas_successor")
            verify("original")
        assert (
            query(
                f"SELECT EXISTS(SELECT 1 FROM trading.books WHERE(catalog_id,id)=('{catalog}','{no_gas_book}')) AND NOT EXISTS("
                "SELECT 1 FROM trading.gas_owned_positions p JOIN trading.gas_owned_accounts a ON(a.catalog_id,a.id)=(p.catalog_id,p.account_id) "
                f"WHERE(a.catalog_id,a.book_id)=('{catalog}','{no_gas_book}'));"
            )
            == "t"
        )
        with successor_grants(
            query,
            manifest,
            "trader",
            "ReadGasOwnedHoldings",
            issuer=manifest["identityIssuer"],
        ):
            verify("no_gas", no_gas_book, no_gas_context)
    finally:
        query(original)
    assert (
        query(
            f"SELECT max(publication_order) FROM trading.publications WHERE catalog_id='{manifest['catalogId']}';"
        )
        == before
    )
    if probe == "both":
        from tools.gas_scope_callback_authority import checks as callback_checks

        callback_checks(query, manifest, verify)
        assert (
            query(
                f"SELECT max(publication_order) FROM trading.publications WHERE catalog_id='{manifest['catalogId']}';"
            )
            == before
        )


if __name__ == "__main__":
    from tools.gas_projection_scope_upgrade import checks as scope_upgrade

    def upgrade(query: Callable[..., Any], migration):
        """Runs the worker and projection scope upgrade checks.

        Args:
            query: Runs SQL on the owned database and returns its text result.
            migration: Path of the migration about to be applied.
        """
        worker_upgrade(query, migration)
        scope_upgrade(query, migration)

    try:
        main(
            checks=lambda query, manifest: checks(query, manifest, probe="both"),
            fixture_factory=fixture,
            before_migration=upgrade,
            cleanup_ready=lambda: not children,
        )
    finally:
        stop_owned_groups(children)
