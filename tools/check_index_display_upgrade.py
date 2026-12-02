"""Qualify index names over populated reference display history on stock PostgreSQL."""

import json
from collections.abc import Callable
from pathlib import Path
from typing import Any
from uuid import uuid4

from tools.check_reference_editing import main


def run_checks(query: Callable[..., Any], manifest: dict[str, Any]):
    """Checks 0425 refuses drift and preserves retained display history.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        manifest: Preview manifest of the catalog, tenant and workspace.

    Raises:
        AssertionError: When a drifted predecessor is accepted.
    """
    catalog, source, tenant, workspace = [
        manifest[key]
        for key in (
            "referenceCatalogId",
            "referenceRevisionId",
            "tenantId",
            "workspaceId",
        )
    ]

    def call(profile: str, sql: str):
        token = query(
            f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context('https://preview.invalid','{profile}','human_interactive','{tenant}','{workspace}',NULL,'preview_runtime',60);"
        )
        return query(
            f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{token}');{sql};COMMIT;"
        )

    def snapshot(table: str, remove: str | None = None):
        expression = "to_jsonb(r)" + (f"-'{remove}'" if remove else "")
        return query(
            f"SELECT coalesce(jsonb_agg(v ORDER BY v::text),'[]')::text FROM(SELECT {expression} v FROM {table} r)s;"
        )

    draft, applied = str(uuid4()), str(uuid4())
    call(
        "editor",
        f"SELECT security.save_reference_display_edit('{catalog}','{source}','{source}','{draft}','currencies','usd','{{\"name\":\"Synthetic retained currency label\"}}')::text",
    )
    receipt = call(
        "approver",
        f"SELECT security.apply_reference_display('{catalog}','{source}','{draft}','{applied}',0)::text",
    )
    state = lambda: call(
        "viewer",
        f"SELECT security.reference_display_state('{catalog}','{source}')::text",
    )
    original_state = state()
    indexes = snapshot("ref_data.price_index_definitions")
    edits = snapshot("ref_data.display_edits")
    versions = snapshot("presentation.reference_display_versions")
    functions = "'security.reference_display_editor_fields(text)'::regprocedure,'security.save_reference_display_edit(uuid,uuid,uuid,uuid,text,text,jsonb)'::regprocedure"
    properties = f"SELECT jsonb_agg(jsonb_build_array(oid,proowner,proacl,proconfig,provolatile,prosecdef,proisstrict,proleakproof,proparallel) ORDER BY oid)::text FROM pg_proc WHERE oid IN({functions});"
    original_properties = query(properties)
    descriptor = "security.reference_display_editor_fields(text)"
    definition = query(f"SELECT pg_get_functiondef('{descriptor}'::regprocedure);")
    migration = (
        Path(__file__).resolve().parents[1]
        / "db/migrations/0425_price_index_display_names.sql"
    ).read_text()

    # A drifted body, authority or execution setting cannot be silently replaced.
    for mutate, restore in [
        (definition.replace("'Name'", "'Changed name'", 1), definition),
        (
            f"GRANT EXECUTE ON FUNCTION {descriptor} TO PUBLIC;",
            f"REVOKE EXECUTE ON FUNCTION {descriptor} FROM PUBLIC;",
        ),
        (
            f"ALTER FUNCTION {descriptor} SECURITY DEFINER;",
            f"ALTER FUNCTION {descriptor} SECURITY INVOKER;",
        ),
        (
            f"ALTER FUNCTION {descriptor} SET search_path=public;",
            f"ALTER FUNCTION {descriptor} SET search_path=pg_catalog;",
        ),
    ]:
        try:
            query(mutate)
            try:
                query(migration)
            except RuntimeError as error:
                assert "index_display_predecessor" in str(error), str(error)
            else:
                raise AssertionError("A drifted predecessor was accepted")
        finally:
            query(restore)
        assert query(properties) == original_properties
        assert snapshot("ref_data.display_edits") == edits

    query(migration)
    assert query(properties) == original_properties, (
        "Function authority and execution settings must be preserved"
    )
    assert snapshot("ref_data.price_index_definitions", "name") == indexes
    assert (
        query(
            "SELECT count(*) FROM ref_data.price_index_definitions WHERE name IS NOT NULL;"
        )
        == "0"
    )
    assert snapshot("ref_data.display_edits", "price_index_code") == edits
    assert (
        query(
            "SELECT count(*) FROM ref_data.display_edits WHERE price_index_code IS NOT NULL;"
        )
        == "0"
    )
    assert snapshot("presentation.reference_display_versions") == versions
    assert state() == original_state
    assert (
        call(
            "approver",
            f"SELECT security.apply_reference_display('{catalog}','{source}','{draft}','{applied}',0)::text",
        )
        == receipt
    )

    code = query(
        f"SELECT code FROM ref_data.price_index_definitions WHERE catalog_id='{catalog}' AND revision_id='{source}' ORDER BY code LIMIT 1;"
    )
    rename, activate = str(uuid4()), str(uuid4())
    call(
        "editor",
        f"SELECT security.save_reference_display_edit('{catalog}','{source}','{draft}','{rename}','price_index_definitions','{code}','{{\"name\":\"Synthetic regional assessment\"}}')::text",
    )
    call(
        "approver",
        f"SELECT security.apply_reference_display('{catalog}','{source}','{rename}','{activate}',1)::text",
    )
    names = json.loads(state())["references"]
    assert names["currencies"] == [
        {"code": "usd", "name": "Synthetic retained currency label"}
    ]
    assert names["price_index_definitions"] == [
        {"code": code, "name": "Synthetic regional assessment"}
    ]
    assert (
        query(
            f"SELECT response::text FROM presentation.reference_display_versions WHERE operation_id='{applied}';"
        )
        == receipt
    )
    print(
        "PASS populated index-name upgrade: predecessor drift refused; original rows, names, receipts, authority and existing display history preserved; subsequent rename accepted",
        flush=True,
    )


if __name__ == "__main__":
    main(checks=run_checks, through_migration="0424")
