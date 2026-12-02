"""Index names use the existing authorized, immutable reference display contract."""

import json
from collections.abc import Callable
from typing import Any
from uuid import uuid4

from tools.check_reference_editing import main


def run_checks(query: Callable[..., Any], manifest: dict[str, Any]):
    """Checks index renames, retries, denied financial edits and labels.

    Args:
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview fixture manifest with the catalog, reference revision,
            tenant and workspace.

    Raises:
        AssertionError: When an edit expected to be refused succeeds.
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
    fields = json.loads(
        query(
            "SELECT security.reference_display_editor_fields('price_index_definitions')::text;"
        )
    )
    assert fields == [
        {
            "key": "name",
            "label": "Name",
            "kind": "text",
            "nullable": False,
            "maxLength": 300,
        }
    ], "Price indexes must expose a name-only display editor"
    rows = json.loads(
        query(
            f"SELECT jsonb_agg(to_jsonb(i) ORDER BY code)::text FROM ref_data.price_index_definitions i WHERE catalog_id='{catalog}' AND revision_id='{source}';"
        )
    )
    code = rows[0]["code"]

    def call(profile: str, sql: str, context=None):
        token = query(
            f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context('https://preview.invalid','{profile}','human_interactive','{tenant}','{workspace}',NULL,'preview_runtime',60);"
        )
        bind = (
            f"SELECT security.use_market_context('{manifest['catalogId']}','{context}');"
            if context
            else ""
        )
        return query(
            f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{token}');{bind}{sql};COMMIT;"
        )

    def refused(work: Callable[..., Any], reason: str):
        try:
            work()
        except RuntimeError as error:
            assert reason in str(error), str(error)
        else:
            raise AssertionError("Expected " + reason)

    context = call(
        "viewer",
        f"SELECT security.resolve_operation_context('{manifest['catalogId']}','2020-12-17',NULL)",
    )
    operation, apply_id = str(uuid4()), str(uuid4())
    values = {"name": "Synthetic regional daily assessment"}

    def save(
        profile: str = "editor",
        changes: dict[str, Any] = values,
        request: str = operation,
        bound=None,
    ):
        return call(
            profile,
            f"SELECT security.save_reference_display_edit('{catalog}','{source}','{source}','{request}','price_index_definitions','{code}','{json.dumps(changes)}'::jsonb)::text",
            bound,
        )

    refused(lambda: save("viewer"), "reference_denied")
    for changes in [
        {"code": code},
        {"quote_multiplier": "2"},
        {"name": ""},
        {"name": " x"},
        {"name": None},
        {"name": "x" * 301},
    ]:
        refused(
            lambda changes=changes: save(changes=changes, request=str(uuid4())),
            "reference_edit",
        )
    first = save()
    assert save() == first, "An exact retry must retain the same draft"
    refused(lambda: save(changes={"name": "A different retry"}), "reference_conflict")
    apply = f"SELECT security.apply_reference_display('{catalog}','{source}','{operation}','{apply_id}',0)::text"
    refused(lambda: call("editor", apply), "reference_denied")
    applied = call("approver", apply)
    assert call("approver", apply) == applied
    display = json.loads(
        call(
            "viewer",
            f"SELECT security.reference_display_state('{catalog}','{source}')::text",
        )
    )
    assert display["references"]["price_index_definitions"] == [
        {"code": code, **values}
    ]
    original = json.loads(
        query(
            f"SELECT jsonb_agg(to_jsonb(i) ORDER BY code)::text FROM ref_data.price_index_definitions i WHERE catalog_id='{catalog}' AND revision_id='{source}';"
        )
    )
    assert original == rows, "Renaming must not rewrite original reference rows"
    copied = json.loads(
        query(
            f"SELECT jsonb_agg(to_jsonb(i) ORDER BY code)::text FROM ref_data.price_index_definitions i WHERE catalog_id='{catalog}' AND revision_id='{operation}';"
        )
    )
    assert copied == [
        {**row, "revision_id": operation, **(values if row["code"] == code else {})}
        for row in rows
    ], "Only the selected name and clone revision may change"
    assert (
        call(
            "viewer",
            f"SELECT security.reference_display_state('{catalog}','{source}')::text",
            context,
        )
        == "null"
    )
    refused(lambda: save(request=str(uuid4()), bound=context), "reference_denied")
    history = json.loads(
        call(
            "approver",
            f"SELECT security.reference_display_history('{catalog}','{source}','price_index_definitions','{code}')::text",
        )
    )
    assert len(history["versions"]) == 1 and history["versions"][0]["changes"] == values
    assert history["versions"][0]["table"] == "price_index_definitions"
    print(
        "PASS index display: authorized rename, exact retries, denied financial edits, retained source rows and historical labels",
        flush=True,
    )


if __name__ == "__main__":
    main(checks=run_checks)
