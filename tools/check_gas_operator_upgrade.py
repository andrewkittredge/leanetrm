"""Qualify operator source bridge guards against exact native metadata drift."""

from tools.check_reference_editing import main
from tools.gas_operator_source_upgrade import checks, verify

if __name__ == "__main__":
    main(
        checks=lambda query, _: verify(query),
        before_migration=checks,
        fixture_factory=lambda _: ("", "", "", {}),
    )
