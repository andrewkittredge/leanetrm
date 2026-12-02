"""Original title and borrower commands acknowledge exact accepted snapshots."""

from collections.abc import Callable
from typing import Any

from tools.check_reference_editing import main
from tools.gas_loan_quantity_fixture import configure, fixture
from tools.gas_owned_title_acknowledgements import checks as fact_checks
from tools.gas_owned_title_upgrade import checks as upgrade_checks
from tools.gas_owned_title_upgrade import verify


def checks(query: Callable[..., Any], manifest: dict[str, Any]):
    """Verifies the upgrade, then checks title and borrower acknowledgements.

    Args:
        query: Runs SQL on the owned database and returns its output.
        manifest: Synthetic fixture manifest naming the catalog, tenant and workspace.
    """
    verify(query)
    fact_checks(query, manifest, configure(query, manifest))


if __name__ == "__main__":
    main(checks=checks, fixture_factory=fixture, before_migration=upgrade_checks)
