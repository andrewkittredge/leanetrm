"""All gas read consumers retain the same original bound at final shared return."""

from collections.abc import Callable
from typing import Any

from tools.check_reference_editing import main
from tools.gas_loan_quantity_fixture import configure, fixture
from tools.gas_loan_reconciliation_upgrade import checks as loan_upgrade
from tools.gas_owned_fact_upgrade import checks as fact_upgrade
from tools.gas_read_deadline_upgrade import checks as read_upgrade
from tools.gas_read_final_authority import checks as read_checks


def checks(query: Callable[..., Any], manifest: dict[str, Any]):
    """Configures the loan quantity fixture and runs the final read checks.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        manifest: Preview manifest of the catalog, tenant and workspace.
    """
    read_checks(query, manifest, configure(query, manifest))


def upgrade(query: Callable[..., Any], migration):
    """Runs the loan, owned-fact and read-deadline upgrade checks.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        migration: Migration file being applied.
    """
    loan_upgrade(query, migration)
    fact_upgrade(query, migration)
    read_upgrade(query, migration)


if __name__ == "__main__":
    main(checks=checks, fixture_factory=fixture, before_migration=upgrade)
