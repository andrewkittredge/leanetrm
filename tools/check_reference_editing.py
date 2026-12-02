"""Immutable metadata edits and explicit display activation in an owned fixture."""

import json
import time
from collections.abc import Callable
from concurrent.futures import ThreadPoolExecutor
from typing import Any
from uuid import uuid4

from tools.authority_wait import lock_holder


def run_checks(query: Callable[..., Any], manifest: dict[str, Any]):
    """Checks immutable reference metadata edits, retries and isolation.

    Args:
        query: Runs SQL on the owned database; raises `RuntimeError` on failure.
        manifest: Fixture manifest with the reference catalog and revision,
            tenant, workspace and catalog ids.

    Raises:
        AssertionError: When an edit, retry or isolation check fails.
    """
    catalog, source, tenant, workspace = [
        manifest[k]
        for k in [
            "referenceCatalogId",
            "referenceRevisionId",
            "tenantId",
            "workspaceId",
        ]
    ]
    from tools.check_unit_symbol_integrity import run_checks as check_unit_symbols

    check_unit_symbols(query, manifest)

    def call(profile: str, sql: str, bound=None, selected_workspace: str = workspace):
        token = query(
            f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context('https://preview.invalid','{profile}','human_interactive','{tenant}','{selected_workspace}',NULL,'preview_runtime',60);"
        )
        bind = (
            f"SELECT security.use_market_context('{manifest['catalogId']}','{bound}');"
            if bound
            else ""
        )
        return query(
            f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{token}');{bind}{sql};COMMIT;"
        )

    def rejected(work: Callable[..., Any], code: str):
        try:
            work()
        except RuntimeError as error:
            assert code in str(error), str(error)
        else:
            raise AssertionError("Expected " + code)

    # The same declared field contract drives authoring and the editor. This
    # independent expected shape excludes financial keys and preserves UI order.
    descriptors = json.loads(
        call(
            "viewer",
            "SELECT security.reference_display_editor_fields('locations')::text",
        )
    )
    assert descriptors == [
        {
            "key": "name",
            "label": "Name",
            "kind": "text",
            "nullable": False,
            "maxLength": 300,
        },
        {
            "key": "latitude",
            "label": "Latitude",
            "kind": "decimal",
            "nullable": True,
            "maxLength": 48,
        },
        {
            "key": "longitude",
            "label": "Longitude",
            "kind": "decimal",
            "nullable": True,
            "maxLength": 48,
        },
    ]
    assert (
        call(
            "viewer",
            "SELECT security.reference_display_editor_fields('unit_conversions')::text",
        )
        == "[]"
    )
    editable = json.loads(
        query(
            "SELECT jsonb_object_agg(t,security.reference_display_editor_fields(t))::text FROM unnest(security.reference_display_tables())t WHERE jsonb_array_length(security.reference_display_editor_fields(t))>0;"
        )
    )
    text = lambda key, label, maximum=300: [
        {
            "key": key,
            "label": label,
            "kind": "text",
            "nullable": False,
            "maxLength": maximum,
        }
    ]
    assert editable == {
        "currencies": text("name", "Name"),
        "commodities": text("name", "Name"),
        "locations": descriptors,
        "location_types": text("description", "Description"),
        "units": text("symbol", "Display symbol", 80),
        "exchanges": text("name", "Name"),
        "clearing_houses": text("name", "Name"),
        "futures_products": text("name", "Name"),
        "futures_series": text("series_label", "Contract label"),
        "price_index_definitions": text("name", "Name"),
    }, "Unexpected editable reference policy"
    assert (
        query(
            "SELECT security.reference_display_fields('locations')=ARRAY['name','latitude','longitude'];"
        )
        == "t"
    )
    # Every cloned reference FK must point inside the same qualified closure;
    # this catches a newly required dependency missing from the ordered inventory.
    assert (
        query("""SELECT count(*) FROM pg_constraint f JOIN pg_class child ON child.oid=f.conrelid
      JOIN pg_namespace cn ON cn.oid=child.relnamespace JOIN pg_class parent ON parent.oid=f.confrelid
      JOIN pg_namespace pn ON pn.oid=parent.relnamespace WHERE f.contype='f' AND cn.nspname='ref_data'
      AND child.relname=ANY(security.reference_display_tables()) AND pn.nspname='ref_data'
      AND parent.relname<>'revisions' AND NOT parent.relname=ANY(security.reference_display_tables());""")
        == "0"
    ), "Reference clone inventory lacks a required FK dependency"
    original = query(
        f"SELECT name FROM ref_data.currencies WHERE catalog_id='{catalog}' AND revision_id='{source}' AND code='usd';"
    )
    context = call(
        "viewer",
        f"SELECT security.resolve_operation_context('{manifest['catalogId']}','2020-12-17',NULL)",
    )
    operation = str(uuid4())

    def save(
        profile: str = "editor",
        values: dict[str, str] | None = None,
        base: str = source,
        operation_id: str = operation,
    ):
        payload = json.dumps(values or {"name": "Synthetic revised dollar"})
        return json.loads(
            call(
                profile,
                f"SELECT security.save_reference_display_edit('{catalog}','{source}','{base}','{operation_id}','currencies','usd','{payload}'::jsonb)::text",
            )
        )

    stale = str(uuid4())
    save(operation_id=stale, values={"name": "Synthetic older draft"})
    saved = save()
    from tools.check_reference_integrity import run_checks as check_integrity

    check_integrity(query, manifest, operation)
    assert (
        call("viewer", "SELECT count(*) FROM ref_data.display_edits", bound=context)
        == "0"
    ), "Historical raw reads leaked later draft metadata"
    assert (
        call(
            "viewer",
            f"SELECT security.reference_display_state('{catalog}','{source}')::text",
            bound=context,
        )
        == "null"
    )
    assert saved["revisionId"] == operation and saved["state"] == "draft"
    # A commodity's icon is reference data: required, from the fixed vocabulary, and carried into every cloned revision.
    icons = lambda revision: query(
        f"SELECT string_agg(code||'='||icon_code,',' ORDER BY code) FROM ref_data.commodities WHERE catalog_id='{catalog}' AND revision_id='{revision}';"
    )
    assert {"test_gas=flame", "test_power=bolt"} <= set(icons(source).split(",")), (
        "The fixture commodities must name their icons"
    )
    assert icons(operation) == icons(source), (
        "A cloned reference revision must keep each commodity icon"
    )
    commodity = lambda columns, values: query(
        f"BEGIN;INSERT INTO ref_data.commodities(catalog_id,revision_id,code,name,quantity_dimension_code{columns}) VALUES('{catalog}','{operation}','synthetic_unmarked','Synthetic unmarked','energy'{values});ROLLBACK;"
    )
    rejected(lambda: commodity("", ""), 'null value in column "icon_code"')
    rejected(
        lambda: commodity(",icon_code", ",'barrel'"), "commodities_icon_code_check"
    )
    for icon in (
        "flame",
        "bolt",
        "drop",
        "tanker",
        "cylinder",
        "anchor",
        "leaf",
        "cube",
    ):
        commodity(",icon_code", f",'{icon}'")
    assert save() == saved, "An exact retry must retain one immutable reference version"
    rejected(lambda: save(values={"name": "Different retry"}), "reference_conflict")
    rejected(lambda: save("viewer", operation_id=str(uuid4())), "reference_denied")
    rejected(
        lambda: save(values={"display_minor_units": "9"}, operation_id=str(uuid4())),
        "reference_edit",
    )
    assert (
        query(
            f"SELECT name FROM ref_data.currencies WHERE catalog_id='{catalog}' AND revision_id='{source}' AND code='usd';"
        )
        == original
    )
    assert (
        query(
            f"SELECT name FROM ref_data.currencies WHERE catalog_id='{catalog}' AND revision_id='{operation}' AND code='usd';"
        )
        == "Synthetic revised dollar"
    )
    assert (
        json.loads(
            call(
                "viewer",
                f"SELECT security.reference_display_state('{catalog}','{source}')::text",
            )
        )["version"]
        == 0
    )
    apply_id = str(uuid4())
    sql = f"SELECT security.apply_reference_display('{catalog}','{source}','{operation}','{apply_id}',0)::text"
    rejected(lambda: call("editor", sql), "reference_denied")
    head_sql = f"SELECT json_build_object('legacy',security.calculation_head('{manifest['catalogId']}'),'fresh',security.blotter_head('{manifest['catalogId']}'))::text"
    head_before = json.loads(call("trader", head_sql))
    activated = json.loads(call("approver", sql))
    head_after = json.loads(call("trader", head_sql))
    assert (
        head_before["legacy"] == head_after["legacy"]
        and head_before["fresh"] != head_after["fresh"]
    )
    print(
        "PASS Blotter freshness: applied reference labels invalidate reuse independently of the pricing publication streams.",
        flush=True,
    )
    assert activated["version"] == 1 and activated["displayRevisionId"] == operation
    assert json.loads(call("approver", sql)) == activated
    display = json.loads(
        call(
            "viewer",
            f"SELECT security.reference_display_state('{catalog}','{source}')::text",
        )
    )
    assert display["references"]["currencies"] == [
        {"code": "usd", "name": "Synthetic revised dollar"}
    ]
    assert (
        query(
            f"SELECT name FROM ref_data.currencies WHERE catalog_id='{catalog}' AND revision_id='{source}' AND code='usd';"
        )
        == original
    )
    # Sealed financial rows cannot be changed, including through raw runtime SQL.
    rejected(
        lambda: call(
            "editor",
            f"UPDATE ref_data.currencies SET display_minor_units=9 WHERE catalog_id='{catalog}' AND revision_id='{source}' AND code='usd'",
        ),
        "permission denied",
    )
    rejected(
        lambda: query(
            f"UPDATE ref_data.currencies SET display_minor_units=9 WHERE catalog_id='{catalog}' AND revision_id='{source}' AND code='usd'"
        ),
        "immutable",
    )
    rejected(lambda: call("approver", sql, bound=context), "reference_denied")
    rejected(
        lambda: call(
            "editor",
            f"SELECT security.save_reference_display_edit('{catalog}','{source}','{source}','{uuid4()}','currencies','usd','{{\"name\":\"Historical mutation\"}}')",
            bound=context,
        ),
        "reference_denied",
    )

    # Re-authorize exact retries, rather than treating a receipt as authority.
    editor = query(
        "SELECT principal_id FROM security.identity_bindings WHERE subject='editor';"
    )
    approver = query(
        "SELECT principal_id FROM security.identity_bindings WHERE subject='approver';"
    )
    for actor, replay in [(editor, save), (approver, lambda: call("approver", sql))]:
        query(
            f"UPDATE security.role_grants SET revoked=true WHERE principal_id='{actor}';"
        )
        try:
            rejected(replay, "reference_denied")
        finally:
            query(
                f"UPDATE security.role_grants SET revoked=false WHERE principal_id='{actor}';"
            )

    # A privileged draft writer can add another immutable row, but that changes
    # financial identity. Applying it must fail independently of storage sealing.
    incompatible = str(uuid4())
    save(
        operation_id=incompatible,
        base=operation,
        values={"name": "Synthetic incompatible draft"},
    )
    query(
        f"INSERT INTO ref_data.currencies SELECT catalog_id,revision_id,'synthetic_extra','ZZZ','Synthetic extra currency',9 FROM ref_data.currencies WHERE catalog_id='{catalog}' AND revision_id='{incompatible}' AND code='usd';"
    )
    rejected(
        lambda: call(
            "approver",
            f"SELECT security.apply_reference_display('{catalog}','{source}','{incompatible}','{uuid4()}',1)",
        ),
        "reference_economic_change",
    )
    assert (
        query(
            f"SELECT state FROM ref_data.revisions WHERE catalog_id='{catalog}' AND id='{incompatible}';"
        )
        == "draft"
    )
    assert (
        json.loads(
            call(
                "viewer",
                f"SELECT security.reference_display_state('{catalog}','{source}')::text",
            )
        )["version"]
        == 1
    )

    rejected(lambda: save(operation_id=str(uuid4()), base=source), "reference_conflict")
    # An updated expected version cannot rescue a draft based on older labels.
    rejected(
        lambda: call(
            "approver",
            f"SELECT security.apply_reference_display('{catalog}','{source}','{stale}','{uuid4()}',0)",
        ),
        "reference_conflict",
    )
    rejected(
        lambda: call(
            "approver",
            f"SELECT security.apply_reference_display('{catalog}','{source}','{stale}','{uuid4()}',1)",
        ),
        "reference_conflict",
    )
    second = str(uuid4())
    save(operation_id=second, base=operation, values={"name": "Synthetic second label"})
    assert (
        json.loads(
            call(
                "approver",
                f"SELECT security.apply_reference_display('{catalog}','{source}','{second}','{uuid4()}',1)::text",
            )
        )["version"]
        == 2
    )
    assert json.loads(
        call(
            "viewer",
            f"SELECT security.reference_display_state('{catalog}','{source}')::text",
        )
    )["references"]["currencies"] == [{"code": "usd", "name": "Synthetic second label"}]
    # History names the applied versions of one item, newest first, with the author who saved each edit and only
    # its changed fields; unapplied drafts, other items and historical contexts list nothing. In working data only
    # people who may write or seal reference data read it (D263); a reader is refused.
    history = lambda table, code, bound=None, profile="editor": json.loads(
        call(
            profile,
            f"SELECT security.reference_display_history('{catalog}','{source}','{table}','{code}')::text",
            bound=bound,
        )
    )
    author = query(
        f"SELECT display_name FROM security.workspace_memberships WHERE principal_id='{editor}' AND workspace_id='{workspace}';"
    )
    listed = history("currencies", "usd")
    assert (
        listed["truncated"] is False
        and history("currencies", "usd", profile="approver") == listed
    ), listed
    assert [
        {k: v for k, v in h.items() if k != "recordedAt"} for h in listed["versions"]
    ] == [
        {
            "version": 2,
            "table": "currencies",
            "code": "usd",
            "author": author,
            "changes": {"name": "Synthetic second label"},
        },
        {
            "version": 1,
            "table": "currencies",
            "code": "usd",
            "author": author,
            "changes": {"name": "Synthetic revised dollar"},
        },
    ], listed
    assert (
        all(isinstance(h["recordedAt"], str) for h in listed["versions"])
        and listed["versions"][0]["recordedAt"] >= listed["versions"][1]["recordedAt"]
    )
    none = {"versions": [], "truncated": False}
    assert (
        history("currencies", "eur") == none and history("commodities", "usd") == none
    )
    assert history("currencies", "usd", bound=context) == none
    rejected(lambda: history("currencies", "usd", profile="viewer"), "reference_denied")
    assert history("currencies", "usd", bound=context, profile="viewer") == none

    # A second workspace may read the catalog but cannot discover this
    # workspace's drafts or adopt its activation target.
    other = str(uuid4())
    query(
        f"INSERT INTO security.workspaces VALUES('{tenant}','{other}','synthetic_reference_scope');INSERT INTO security.reference_catalog_scopes VALUES('{catalog}','{tenant}','{other}','read_only');INSERT INTO security.workspace_memberships SELECT tenant_id,'{other}',principal_id,login_handle,display_name,enabled,version FROM security.workspace_memberships WHERE tenant_id='{tenant}' AND workspace_id='{workspace}';INSERT INTO security.role_grants SELECT gen_random_uuid(),principal_id,role_id,tenant_id,'{other}',granted_from,granted_to,revoked FROM security.role_grants WHERE tenant_id='{tenant}' AND workspace_id='{workspace}';"
    )
    assert (
        call(
            "editor",
            "SELECT count(*) FROM ref_data.display_edits",
            selected_workspace=other,
        )
        == "0"
    )
    rejected(
        lambda: call(
            "editor",
            f"SELECT security.save_reference_display_edit('{catalog}','{source}','{source}','{operation}','currencies','usd','{{\"name\":\"Synthetic revised dollar\"}}')",
            selected_workspace=other,
        ),
        "reference_denied",
    )
    rejected(
        lambda: call(
            "approver",
            f"SELECT security.apply_reference_display('{catalog}','{source}','{second}','{uuid4()}',0)",
            selected_workspace=other,
        ),
        "reference_denied",
    )

    # Natural authority expiry during each admission lock wait must be checked
    # against the trusted clock after the lock, even for an exact replay.
    lock_key = f"hashtextextended('{catalog}'||'{source}'||'{tenant}'||'{workspace}',730849147)"

    def after_wait(lock_sql: str, work: Callable[[], None], expiring=None):
        # The grants of an `expiring` principal start a two-second term once the lock is held, which is then kept
        # until the work has waited for it within that term. Without one the lock is held for a fixed time.
        with ThreadPoolExecutor(max_workers=1) as pool:
            blocker = pool.submit(
                query,
                lock_holder(
                    "reference_lock_check",
                    lock_sql,
                    "(SELECT bool_and(granted_to<=clock_timestamp()) "
                    f"FROM security.role_grants WHERE principal_id='{expiring}' AND workspace_id='{workspace}')",
                )
                if expiring
                else f"SET application_name='reference_lock_check';BEGIN;{lock_sql};SELECT pg_sleep(1.5);COMMIT;",
            )
            deadline = time.monotonic() + 3
            while (
                query(
                    "SELECT EXISTS(SELECT 1 FROM pg_stat_activity WHERE application_name='reference_lock_check' AND wait_event='PgSleep');"
                )
                != "t"
            ):
                assert time.monotonic() < deadline, (
                    "Owned reference blocker did not acquire its lock"
                )
                time.sleep(0.01)
            try:
                if expiring:
                    query(
                        f"UPDATE security.role_grants SET granted_to=clock_timestamp()+interval '2 seconds' WHERE principal_id='{expiring}' AND workspace_id='{workspace}';"
                    )
                work()
            finally:
                blocker.result()

    # The principal row is held without its key, so issuing the editor's request context does not wait for it.
    for lock_sql in [
        f"SELECT id FROM security.principals WHERE id='{editor}' FOR NO KEY UPDATE",
        f"SELECT pg_advisory_xact_lock({lock_key})",
    ]:
        try:
            after_wait(
                lock_sql, lambda: rejected(save, "reference_denied"), expiring=editor
            )
        finally:
            query(
                f"UPDATE security.role_grants SET granted_to='9999-12-31' WHERE principal_id='{editor}' AND workspace_id='{workspace}';"
            )
    # A draft insertion that already holds the revision share lock must finish
    # before compatibility is proved. Proving before waiting at the seal would
    # approve an unobserved economic row committed during that wait.
    racing = str(uuid4())
    save(operation_id=racing, base=second, values={"name": "Synthetic racing label"})
    inserted = f"INSERT INTO ref_data.currencies SELECT catalog_id,revision_id,'synthetic_race','YYY','Synthetic concurrent currency',9 FROM ref_data.currencies WHERE catalog_id='{catalog}' AND revision_id='{racing}' AND code='usd'"
    after_wait(
        inserted,
        lambda: rejected(
            lambda: call(
                "approver",
                f"SELECT security.apply_reference_display('{catalog}','{source}','{racing}','{uuid4()}',2)",
            ),
            "reference_economic_change",
        ),
    )
    assert (
        query(
            f"SELECT state FROM ref_data.revisions WHERE catalog_id='{catalog}' AND id='{racing}';"
        )
        == "draft"
    )

    # Expiry while waiting on the draft lock must roll back the seal and receipt,
    # rather than make an already-admitted authority successful after expiry.
    expiring = str(uuid4())
    save(
        operation_id=expiring,
        base=second,
        values={"name": "Synthetic expired approval"},
    )
    try:
        after_wait(
            f"SELECT id FROM ref_data.revisions WHERE catalog_id='{catalog}' AND id='{expiring}' FOR UPDATE",
            lambda: rejected(
                lambda: call(
                    "approver",
                    f"SELECT security.apply_reference_display('{catalog}','{source}','{expiring}','{uuid4()}',2)",
                ),
                "reference_denied",
            ),
            expiring=approver,
        )
    finally:
        query(
            f"UPDATE security.role_grants SET granted_to='9999-12-31' WHERE principal_id='{approver}' AND workspace_id='{workspace}';"
        )
    assert (
        query(
            f"SELECT state FROM ref_data.revisions WHERE catalog_id='{catalog}' AND id='{expiring}';"
        )
        == "draft"
    )
    assert (
        json.loads(
            call(
                "viewer",
                f"SELECT security.reference_display_state('{catalog}','{source}')::text",
            )
        )["version"]
        == 2
    )
    assert (
        query(
            f"SELECT name FROM ref_data.currencies WHERE catalog_id='{catalog}' AND revision_id='{source}' AND code='usd';"
        )
        == original
    )
    # History lists the latest 20 applied versions and says when earlier ones are not listed.
    base = second
    for version in range(3, 22):
        step = str(uuid4())
        save(
            operation_id=step, base=base, values={"name": f"Synthetic label {version}"}
        )
        call(
            "approver",
            f"SELECT security.apply_reference_display('{catalog}','{source}','{step}','{uuid4()}',{version - 1})",
        )
        base = step
        listed = history("currencies", "usd")
        assert [h["version"] for h in listed["versions"]] == list(
            range(version, max(version - 20, 0), -1)
        ) and listed["truncated"] == (version > 20), listed
    print(
        "PASS reference metadata: immutable rows, compatibility proof, stale/revoked retries, workspace/history isolation and expiry after locks",
        flush=True,
    )
    from tools.check_reference_display_scale import run_checks as check_display_scale

    check_display_scale(query, manifest)


def main(
    checks=run_checks,
    before_migration=None,
    fixture_factory=None,
    arguments=None,
    cleanup_ready=None,
    through_migration=None,
    server_settings=(),
):
    """Runs `checks` on a disposable PostgreSQL cluster with the migrated fixture.

    Args:
        checks: Runs the checks with `query` and the fixture manifest.
        before_migration: Called with `query` and each migration file before it
            is applied, or None.
        fixture_factory: Builds the reference, market and security SQL and the
            manifest from the repository root; the preview fixture when None.
        arguments: Command-line arguments to parse instead of `sys.argv`; they
            name the PostgreSQL binaries with `--pg-bin`.
        cleanup_ready: Says whether the cluster directory may be removed after
            it stops, or None to remove it.
        through_migration: Number of the last migration to apply, or None for
            all.
        server_settings: Additional PostgreSQL `name=value` server settings.

    Raises:
        ValueError: When Python assertions are disabled.
        RuntimeError: When a PostgreSQL command or statement fails.
    """
    import argparse
    import os
    import shlex
    import shutil
    import subprocess
    import tempfile
    from pathlib import Path

    from tools.preview_fixture import fixture

    if not __debug__ or os.environ.get("PYTHONOPTIMIZE") not in (None, "", "0"):
        raise ValueError("Python assertions must remain enabled for verification.")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--pg-bin", type=Path, required=True)
    args = parser.parse_args(arguments)
    root = Path(__file__).resolve().parents[1]
    binaries = args.pg_bin.resolve()
    for name in ("initdb", "pg_ctl", "psql"):
        if not (binaries / name).is_file():
            parser.error("Missing installed PostgreSQL binary: " + str(binaries / name))
    directory = Path(tempfile.mkdtemp(prefix="oetrm-ref-", dir="/tmp")).resolve()
    directory.chmod(0o700)
    environment = {k: v for k, v in os.environ.items() if not k.startswith("PG")}
    environment.update(
        PGHOST=str(directory),
        PGPORT="55439",
        PGDATABASE="postgres",
        PGUSER="preview_owner",
        PGTZ="UTC",
    )
    safe_to_remove = True

    def run(command: list[Any], **options):
        result = subprocess.run(
            [str(v) for v in command],
            cwd=root,
            env=environment,
            capture_output=True,
            text=True,
            timeout=30,
            **options,
            check=False,
        )
        if result.returncode:
            raise RuntimeError(result.stderr)
        return result.stdout.strip()

    transport = None
    previous_native_inputs = os.environ.get("OPENETRM_NATIVE_CHECK_INPUTS")

    def raw_query(sql: str):
        return run(
            [binaries / "psql", "-X", "-qAt", "-v", "ON_ERROR_STOP=1"], input=sql
        )

    def query(sql: str):
        result = raw_query(transport.prepare(sql) if transport is not None else sql)
        return transport.receive(result) if transport is not None else result

    query.raw = raw_query
    try:
        run(
            [
                binaries / "initdb",
                "-D",
                directory / "data",
                "--auth-local=trust",
                "--auth-host=reject",
                "--locale=C",
                "--encoding=UTF8",
                "--username=preview_owner",
            ]
        )
        try:
            safe_to_remove = False
            run(
                [
                    binaries / "pg_ctl",
                    "-D",
                    directory / "data",
                    "-l",
                    directory / "postgres.log",
                    "-w",
                    "-o",
                    shlex.join(
                        [
                            "-k",
                            str(directory),
                            "-h",
                            "",
                            "-p",
                            "55439",
                            *(
                                part
                                for setting in (
                                    "track_commit_timestamp=on",
                                    *server_settings,
                                )
                                for part in ("-c", setting)
                            ),
                        ]
                    ),
                    "start",
                ]
            )
            query((root / "db/bootstrap.sql").read_text())
            for migration in sorted((root / "db/migrations").glob("*.sql")):
                if (
                    through_migration is not None
                    and migration.name[:4] > through_migration
                ):
                    break
                if migration.name in (
                    "0223_bounded_fact_anchor_reads.sql",
                    "0225_bounded_observation_matching.sql",
                ):
                    from tools.check_fact_anchor_upgrade import (
                        run_checks as check_fact_upgrade,
                    )

                    number = migration.name[:4]
                    check_fact_upgrade(
                        query,
                        migration,
                        number=number,
                        guard="fact_anchor_upgrade"
                        if number == "0223"
                        else "close_pin_upgrade",
                    )
                if migration.name == "0227_selected_fact_generic_plan.sql":
                    from tools.check_fact_anchor_upgrade import (
                        run_checks as check_fact_upgrade,
                    )

                    check_fact_upgrade(
                        query,
                        migration,
                        number="0227",
                        guard="fact_plan_upgrade",
                        signatures=(
                            "security.read_observation_facts(uuid,uuid,uuid[])",
                        ),
                    )
                if migration.name == "0238_selected_observation_event_probes.sql":
                    from tools.check_fact_anchor_upgrade import (
                        run_checks as check_observation_event_upgrade,
                    )

                    check_observation_event_upgrade(
                        query,
                        migration,
                        number="0238",
                        guard="observation_event_upgrade",
                        signatures=(
                            "security.observation_visibility_scope(uuid,uuid,uuid[])",
                        ),
                    )
                if migration.name == "0249_reference_version_receipt_probes.sql":
                    from tools.check_fact_anchor_upgrade import (
                        run_checks as check_reference_receipt_upgrade,
                    )

                    check_reference_receipt_upgrade(
                        query,
                        migration,
                        number="0249",
                        guard="reference_receipt_upgrade",
                        signatures=("security.reference_version_visible(uuid,uuid)",),
                    )
                if migration.name == "0332_calendar_publication_certification.sql":
                    from tools.check_fact_anchor_upgrade import (
                        run_checks as check_calendar_certification_upgrade,
                    )

                    check_calendar_certification_upgrade(
                        query,
                        migration,
                        number=migration.name[:4],
                        guard="calendar_certification_upgrade",
                        signatures=(
                            "security.capture_market_and_schedule_context(uuid,date,timestamptz)",
                            "security.resolve_side_calendar(uuid,uuid,text,jsonb)",
                            "security.list_side_calendars()",
                        ),
                    )
                if migration.name == "0333_collection_operating_clock.sql":
                    from tools.check_fact_anchor_upgrade import (
                        run_checks as check_operating_clock_upgrade,
                    )

                    check_operating_clock_upgrade(
                        query,
                        migration,
                        number=migration.name[:4],
                        guard="operating_clock_upgrade",
                        signatures=(
                            "power_data.begin_attempt(uuid,date,date)",
                            "power_data.finish_attempt(uuid,jsonb,text)",
                        ),
                    )
                if migration.name == "0331_published_clock_consumers.sql":
                    from tools.check_fact_anchor_upgrade import (
                        run_checks as check_clock_consumer_upgrade,
                    )

                    check_clock_consumer_upgrade(
                        query,
                        migration,
                        number=migration.name[:4],
                        guard="published_clock_consumer_upgrade",
                        signatures=("power_data.source_config(uuid)",),
                    )

                if migration.name == "0259_explicit_trading_business_date.sql":
                    from tools.check_fact_anchor_upgrade import (
                        run_checks as check_trading_date_upgrade,
                    )

                    check_trading_date_upgrade(
                        query,
                        migration,
                        number=migration.name[:4],
                        guard="trading_business_date_upgrade",
                        signatures=(
                            "settlement_data.require_futures_margin_source(uuid,uuid,timestamptz,uuid)",
                            "settlement_data.determine_swap(uuid,uuid,uuid,integer,integer,uuid,timestamptz,integer,date,date,timestamptz,uuid,uuid,text,integer,timestamptz,text,text,text,numeric,numeric,numeric,jsonb,jsonb,timestamptz)",
                            "settlement_data.apply_swap_cash(uuid,uuid,uuid,integer,integer,uuid,timestamptz,jsonb,numeric,uuid,uuid,text,timestamptz,text,uuid,jsonb,text)",
                        ),
                    )
                if migration.name == "0260_known_futures_history.sql":
                    from tools.check_fact_anchor_upgrade import (
                        run_checks as check_known_futures_upgrade,
                    )

                    check_known_futures_upgrade(
                        query,
                        migration,
                        number=migration.name[:4],
                        guard="known_futures_upgrade",
                        signatures=(
                            "security.record_cash_payment(uuid,jsonb,timestamptz)",
                        ),
                    )
                if migration.name == "0270_gas_owned_projection.sql":
                    from tools.check_fact_anchor_upgrade import (
                        run_checks as check_gas_projection_upgrade,
                    )

                    check_gas_projection_upgrade(
                        query,
                        migration,
                        number=migration.name[:4],
                        guard="gas_projection_upgrade",
                        signatures=(
                            "security.read_gas_owned_holdings(uuid,uuid,timestamptz,uuid[])",
                            "security.gas_owned_admission(uuid,text,jsonb,boolean)",
                            "trading.require_gas_owned_head(uuid,uuid,uuid,timestamptz)",
                        ),
                    )
                if migration.name == "0224_reference_display_close_validation.sql":
                    from tools.check_reference_display_scale import upgrade_checks

                    upgrade_checks(query, migration)
                if before_migration is not None:
                    before_migration(query, migration)
                query(migration.read_text())
            from tools.native_read_transport import NativeReadTransport

            native_inputs = directory / "native-read-inputs.json"
            if (
                query(
                    "SELECT to_regprocedure('security.resolve_operation_context(uuid,date,timestamptz)') IS NOT NULL;"
                )
                == "t"
            ):
                transport = NativeReadTransport(native_inputs)
                os.environ["OPENETRM_NATIVE_CHECK_INPUTS"] = str(native_inputs)
                query.read_sources = transport.sources
            reference, market, security, manifest = (
                fixture if fixture_factory is None else fixture_factory
            )(root)
            query(reference)
            from tools.seed_fixture_market import load_market

            security = load_market(query, market, security, manifest)
            if security:
                query(security)
            checks(query, manifest)
        finally:
            run(
                [
                    binaries / "pg_ctl",
                    "-D",
                    directory / "data",
                    "-w",
                    "-m",
                    "fast",
                    "stop",
                ]
            )
            safe_to_remove = True
    finally:
        if previous_native_inputs is None:
            os.environ.pop("OPENETRM_NATIVE_CHECK_INPUTS", None)
        else:
            os.environ["OPENETRM_NATIVE_CHECK_INPUTS"] = previous_native_inputs
        if safe_to_remove and (cleanup_ready is None or cleanup_ready()):
            shutil.rmtree(directory)
        else:
            print(
                "Owned resource cleanup unconfirmed; retaining its private directory: "
                + str(directory),
                flush=True,
            )


if __name__ == "__main__":
    main()
