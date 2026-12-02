"""Original gas commands resolve the same accepted native financial fact."""

from collections.abc import Callable
from typing import Any

from tools.check_reference_editing import main
from tools.gas_loan_quantity_fixture import configure, fixture
from tools.gas_loan_reconciliation_upgrade import checks as upgrade_checks
from tools.gas_owned_fact_acknowledgements import checks as fact_checks
from tools.gas_owned_fact_upgrade import checks as fact_upgrade


def checks(query: Callable[..., Any], manifest: dict[str, Any]):
    """Configures the fixture and runs the owned fact acknowledgement checks.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        manifest: Preview manifest used to configure the loan quantity fixture.
    """
    fact_checks(query, manifest, configure(query, manifest))


def upgrade(query: Callable[..., Any], migration):
    """Runs the loan reconciliation and owned-fact upgrade checks for `migration`.

    Args:
        query: Runs SQL on the database being upgraded.
        migration: Migration file being applied.
    """
    upgrade_checks(query, migration)
    fact_upgrade(query, migration)


if __name__ == "__main__":
    main(checks=checks, fixture_factory=fixture, before_migration=upgrade)
