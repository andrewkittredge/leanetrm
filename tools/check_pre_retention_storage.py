"""Keep independent raw term-admission checks before retained-schedule admission.

Positive post-retention bookings run through the managed API. A separate native
check proves that an otherwise valid raw booking cannot commit without schedules.
"""

import subprocess
from collections.abc import Callable
from contextlib import contextmanager
from pathlib import Path
from typing import Any
from uuid import uuid4


@contextmanager
def database(
    query: Callable[..., Any],
    psql: list[Path | str],
    environment: dict[str, str],
    root: Path,
    statements: list,
    *,
    before: int = 125,
):
    """Yields SQL runners for a temporary database migrated only below `before`.

    Args:
        query: Runs SQL on the owned preview database; creates and drops the
            temporary database.
        psql: psql command line whose `-d` database is replaced by the temporary
            one.
        environment: Environment for the psql processes.
        root: Repository root holding the migrations.
        statements: Fixture SQL applied after the migrations, without role or
            clock publication statements.
        before: First migration number not applied.

    Yields:
        A runner that executes SQL on the temporary database and returns its
        output, and the psql command line it uses.

    Raises:
        RuntimeError: When a migration or fixture statement fails.
    """
    name = "openetrm_before_retention_" + uuid4().hex
    target = [str(value) for value in psql]
    target[target.index("-d") + 1] = name

    def sql(statement: str):
        result = subprocess.run(
            target,
            input=statement,
            text=True,
            capture_output=True,
            env=environment,
            cwd=root,
            timeout=30,
            check=False,
        )
        if result.returncode:
            raise RuntimeError(result.stderr)
        return result.stdout.strip()

    def without_roles(statement: str):
        return "\n".join(
            line
            for line in statement.splitlines()
            if not line.startswith("CREATE ROLE ")
        )

    query("CREATE DATABASE " + name + " TEMPLATE template0;")
    try:
        for migration in sorted(
            (root / "db/migrations").glob("[0-9][0-9][0-9][0-9]_*.sql")
        ):
            if int(migration.name[:4]) < before:
                sql(without_roles(migration.read_text()))
        # Rendered clock publications belong to the new reference contract.
        # Historical admission fixtures predate that publication operation.
        for statement in statements:
            historical = "\n".join(
                line
                for line in statement.splitlines()
                if not line.startswith("SELECT ref_data.publish_clock_capture(")
            )
            sql(without_roles(historical))
        yield sql, target
    finally:
        query("DROP DATABASE " + name + " WITH(FORCE);")


def ppa(
    query: Callable[[str], Any],
    psql: list[Path | str],
    environment: dict[str, str],
    root: Path,
    statements: list,
    manifest: dict[str, Any],
):
    """Runs the PPA booking and temporal storage checks on the pre-retention schema.

    Args:
        query: Runs SQL on the owned preview database.
        psql: psql command line for the temporary database.
        environment: Environment for the psql processes.
        root: Repository root holding the migrations.
        statements: Fixture SQL applied after the migrations.
        manifest: Fixture manifest the storage checks read.
    """
    from tools.check_ppa_bookings_storage import run_checks as booking_checks
    from tools.check_ppa_temporal_storage import run_checks as temporal_checks

    with database(query, psql, environment, root, statements) as (native, _):
        booking_checks(native, manifest)
        temporal_checks(native, manifest)


def swaps(
    query: Callable[[str], Any],
    psql: list[Path | str],
    environment: dict[str, str],
    root: Path,
    statements: list,
    manifest: dict[str, Any],
):
    """Runs whole-term swap checks, then checks 0125 refuses unscheduled bookings.

    Args:
        query: Runs SQL on the owned preview database.
        psql: psql command line for the temporary database.
        environment: Environment for the psql processes.
        root: Repository root holding the migrations.
        statements: Fixture SQL applied after the migrations.
        manifest: Fixture manifest the storage checks read.

    Raises:
        AssertionError: When migration 0125 accepts the unscheduled bookings.
    """
    from tools.check_whole_term_swap_schema import run_storage_checks

    with database(query, psql, environment, root, statements) as (native, _):
        run_storage_checks(native, manifest)
        before = native(
            "SELECT (SELECT count(*) FROM trading.swap_instruments)::text||':'||(SELECT count(*) FROM trading.swap_trade_revisions)::text;"
        )
        assert before != "0:0", (
            "The cutover check requires a real current-shape booking without retained graphs."
        )
        try:
            native(
                (root / "db/migrations/0125_retained_side_schedules.sql").read_text()
            )
        except RuntimeError as refusal:
            assert "side_schedule_rebooking_required" in str(refusal), refusal
        else:
            raise AssertionError(
                "Retained-schedule installation accepted existing definitions without artifacts."
            )
        assert native("SELECT to_regclass('trading.side_schedules') IS NULL;") == "t"
        assert (
            native(
                "SELECT (SELECT count(*) FROM trading.swap_instruments)::text||':'||(SELECT count(*) FROM trading.swap_trade_revisions)::text;"
            )
            == before
        )
        print(
            "PASS retained-schedule upgrade: current-shape unscheduled bookings refuse atomically pending explicit rebooking",
            flush=True,
        )


def ordinary_swaps(
    query: Callable[[str], Any],
    psql: list[Path | str],
    environment: dict[str, str],
    root: Path,
    statements: list,
    manifest: dict[str, Any],
):
    """Runs the historical swap storage checks below migration 0123.

    Args:
        query: Runs SQL on the owned preview database.
        psql: psql command line for the temporary database.
        environment: Environment for the psql processes and storage checks.
        root: Repository root holding the migrations.
        statements: Fixture SQL applied after the migrations.
        manifest: Fixture manifest the storage checks read.
    """
    from tools.check_swaps_storage import run_checks

    # This historical scalar writer has no explicit settlement contract. Its
    # original authorization checks belong before the whole-term rebooking boundary.
    with database(query, psql, environment, root, statements, before=123) as (
        native,
        target,
    ):
        run_checks(native, manifest, target, environment)
