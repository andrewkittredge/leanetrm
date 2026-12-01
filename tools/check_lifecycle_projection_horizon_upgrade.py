"""Qualify the historical additive horizon migration on its actual schema."""

from check_lifecycle_projection_horizon import before_migration, checks, loaded_fixture
from check_reference_editing import main

if __name__ == "__main__":
    main(
        checks=checks,
        before_migration=before_migration,
        fixture_factory=loaded_fixture,
        through_migration="0271",
    )
