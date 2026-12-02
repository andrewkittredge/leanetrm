"""A complete, source-pinned synthetic recipe for native storage checks."""

import json
from collections.abc import Callable
from typing import Any
from uuid import UUID, uuid4

from tools.seed_exact_rows import literal


def author_token(query: Callable[..., Any], manifest: dict[str, Any]):
    """Own a synthetic author/publisher without changing the permission-separation profiles.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        manifest: Preview manifest naming the tenant and workspace.

    Returns:
        The issued request context token of the synthetic author.
    """
    principal = str(uuid4())
    subject = "recipe_" + uuid4().hex
    tenant, workspace = (literal(manifest[key]) for key in ("tenantId", "workspaceId"))
    query(f"""BEGIN;
INSERT INTO security.principals(id,kind,enabled) VALUES('{principal}','human',true);
INSERT INTO security.identity_bindings(issuer,subject,principal_id,login_kind)
 VALUES('https://preview.invalid','{subject}','{principal}','human_interactive');
INSERT INTO security.workspace_memberships(tenant_id,workspace_id,principal_id,login_handle,display_name,enabled,version)
 VALUES({tenant},{workspace},'{principal}','{subject}','Synthetic recipe author',true,1);
INSERT INTO security.role_grants(id,principal_id,role_id,tenant_id,workspace_id,granted_from,granted_to,revoked)
 SELECT gen_random_uuid(),'{principal}',id,{tenant},{workspace},CURRENT_TIMESTAMP-INTERVAL '1 day',CURRENT_TIMESTAMP+INTERVAL '1 day',false
 FROM security.roles WHERE code IN('market_data_editor','market_data_approver');COMMIT;""")
    return query(
        f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context('https://preview.invalid','{subject}','human_interactive',{tenant},{workspace},NULL,'preview_runtime',120);"
    )


def draft_recipe(
    catalog: str,
    curve: UUID | str,
    code: str,
    output: str,
    source_catalog,
    source_revision,
    source_curve: str,
):
    """Insert under the transaction's already-bound author context, then resume owner-only fixture setup.

    Args:
        catalog: Market catalog id of the curve.
        curve: Id of the new custom curve.
        code: Code of the new curve, also used in its name.
        output: Id of the output node.
        source_catalog: Market catalog id of the source curve.
        source_revision: Market revision id of the source curve.
        source_curve: Code of the source curve.

    Returns:
        SQL that inserts the draft recipe as the runtime and then resets the
            session authorization.
    """
    # Reference parameters are normalized into custom_curve_node_sources, never stored in JSON.
    nodes = [
        ("source", "source", {}),
        (
            "select",
            "select",
            {"mode": "positions", "first": "1", "count": "1", "binding": "context"},
        ),
        (
            "dates",
            "dates",
            {
                "mode": "prior_calendar",
                "count": "1",
                "includeContext": "true",
                "sampling": "context_utc_time",
                "corrections": "exact_context_frame_history_latest_visible",
            },
        ),
        ("sample", "sample", {}),
        (output, "output", {}),
    ]
    prefix = literal(catalog) + "," + literal(curve) + ",1"
    values = ",".join(
        "("
        + prefix
        + ","
        + literal(node)
        + ","
        + literal(kind)
        + ","
        + literal(json.dumps(parameters))
        + "::jsonb)"
        for node, kind, parameters in nodes
    )
    edges = ",".join(
        "("
        + prefix
        + ","
        + literal(node)
        + ","
        + literal(port)
        + ","
        + literal(source)
        + ")"
        for node, port, source in [
            ("select", "source", "source"),
            ("sample", "selection", "select"),
            ("sample", "dates", "dates"),
            (output, "values", "sample"),
        ]
    )
    return f"""SET LOCAL SESSION AUTHORIZATION preview_runtime;
INSERT INTO market_data.custom_curves(catalog_id,id,code) VALUES({literal(catalog)},{literal(curve)},{literal(code)});
INSERT INTO market_data.custom_curve_versions(catalog_id,curve_id,version,generation,state,name,output_node,engine_version,layout)
 VALUES({prefix},1,'draft',{literal("Synthetic " + code)},{literal(output)},'custom_curve_recipe_v2','{{}}');
INSERT INTO market_data.custom_curve_nodes(catalog_id,curve_id,version,node_id,kind,parameters) VALUES{values};
INSERT INTO market_data.custom_curve_edges(catalog_id,curve_id,version,node_id,port,source_node) VALUES{edges};
INSERT INTO market_data.custom_curve_node_sources(catalog_id,curve_id,version,node_id,source_catalog_id,source_revision_id,source_curve_code)
 VALUES({prefix},'source',{literal(source_catalog)},{literal(source_revision)},{literal(source_curve)});
RESET SESSION AUTHORIZATION;"""


def publish_recipe(catalog: str, curve: UUID | str, generation: int):
    """Return SQL that publishes custom curve `curve` at `generation`.

    Args:
        catalog: Market catalog id of the curve.
        curve: Id of the custom curve.
        generation: Expected generation of version 1.

    Returns:
        SQL that publishes the curve as the runtime and then resets the session
            authorization.
    """
    return f"""SET LOCAL SESSION AUTHORIZATION preview_runtime;
DO $publish_fixture$ BEGIN PERFORM security.publish_custom_curve({literal(catalog)},{literal(curve)},1,{generation});END $publish_fixture$;
RESET SESSION AUTHORIZATION;"""
