"""Computed parents stay connected through booked risk and retained worker replay."""

from __future__ import annotations

from collections.abc import Callable
from copy import deepcopy
from fractions import Fraction
from typing import TYPE_CHECKING, Any
from uuid import uuid4

if TYPE_CHECKING:
    from tools.preview_client import PreviewClient


def run_checks(
    client: PreviewClient,
    manifest: dict[str, Any],
    query: Callable[[Any], Any],
    run_worker: Callable[[], None],
    frame: dict[str, Any],
    parent,
    signed: dict[str, Any],
    terms: dict[str, Any],
    parent_price: Fraction,
    signed_price: Fraction,
):
    """Runs the composed portfolio publish, booking, risk and worker checks.

    Args:
        client: Authenticated client that switches profiles and calls the routes.
        manifest: Preview fixture manifest with the catalog, tenant and workspace.
        query: Runs SQL on the preview database and returns its text result.
        run_worker: Runs the worker that completes queued risk jobs.
        frame: Workspace frame whose id selects the snapshot.
        parent: Published weighted curve version used as the first parent.
        signed: Signed curve definition saved and published as the second parent.
        terms: Swap booking terms whose floating leg selects the composed curve.
        parent_price: Exact price of the first parent.
        signed_price: Exact price of the signed parent.
    """
    client.call("profile", {"profile": "editor"})
    signed = deepcopy(signed)
    signed.update(code="synthetic_signed_parent", name="Synthetic signed parent")
    second = client.call(
        "custom-curves/save",
        {
            "requestId": str(uuid4()),
            "snapshotId": frame["id"],
            "definition": signed,
            "layout": {},
        },
    )
    client.call("profile", {"profile": "approver"})
    second = client.call(
        "custom-curves/publish",
        {
            "snapshotId": frame["id"],
            "requestId": str(uuid4()),
            "shockDefault": {"basis": "absolute", "amount": "0.01", "ticks": None},
            "id": second["id"],
            "version": second["version"],
            "generation": second["generation"],
        },
    )

    def reference(version: dict[str, Any]):
        return {
            "catalogId": manifest["catalogId"],
            "curveId": version["id"],
            "version": version["version"],
            "outputNode": version["definition"]["output"],
        }

    composition = {
        "code": "synthetic_composed_portfolio",
        "name": "Synthetic composed portfolio",
        "aggregation": "normalized_weighted_mean_v1",
        "alignment": "exact_delivery_intervals_v1",
        "inputs": [
            {"source": reference(parent), "weight": "7"},
            {"source": reference(second), "weight": "3"},
        ],
    }
    prepared = client.call(
        "custom-curves/compose", {"snapshotId": frame["id"], "composition": composition}
    )
    details = prepared["descriptionParts"]
    assert details["lead"] == "Weighted average of "
    assert details["inputs"] == [
        {"weight": i["weight"], "name": v["definition"]["name"], "source": i["source"]}
        for i, v in zip(composition["inputs"], [parent, second])
    ]
    assert (
        prepared["description"]
        == details["lead"]
        + "; ".join(
            f"{i['weight']} × {i['name']} (v{i['source']['version']})"
            for i in details["inputs"]
        )
        + details["tail"]
    )
    definition = prepared["definition"]
    preview = client.call(
        "custom-curves/preview", {"snapshotId": frame["id"], "definition": definition}
    )
    expected = (7 * parent_price + 3 * signed_price) / 10
    exact = preview["points"][0]["price"]
    assert Fraction(int(exact["numerator"]), int(exact["denominator"])) == expected
    client.call("profile", {"profile": "editor"})
    saved = client.call(
        "custom-curves/save",
        {
            "requestId": str(uuid4()),
            "snapshotId": frame["id"],
            "definition": definition,
            "layout": {},
        },
    )
    client.call("profile", {"profile": "approver"})
    published = client.call(
        "custom-curves/publish",
        {
            "snapshotId": frame["id"],
            "requestId": str(uuid4()),
            "shockDefault": {"basis": "absolute", "amount": "0.01", "ticks": None},
            "id": saved["id"],
            "version": saved["version"],
            "generation": saved["generation"],
        },
    )
    check_weights(query, manifest, published["id"])
    client.call("profile", {"profile": "trader"})
    choices = client.call(
        "swaps/catalog",
        {key: terms[key] for key in ("snapshotId", "convention", "knowledgeMode")},
    )
    index = next(
        i
        for i in choices["indices"]
        if i["curve"] == terms["floating"]["curve"]
        and i["definitionRevisionId"] == terms["definitionRevisionId"]
    )
    selection = next(
        p["reference"]
        for p in index["customProjections"]
        if p["reference"]["curveId"] == published["id"]
    )
    booking = {
        **terms,
        "operationId": str(uuid4()),
        "floating": {**terms["floating"], "customProjection": selection},
    }
    booked = client.call("swaps/book", booking)
    client.call("profile", {"profile": "risk"})
    context = {key: terms[key] for key in ("snapshotId", "knowledgeMode")}
    context["convention"] = "trading_workspace_v1"
    catalog = client.call(
        "portfolio/risk/catalog",
        {"context": context, "bookIds": [terms["bookId"]], "portfolioIds": []},
    )

    def axis(code: str):
        return next(
            t["factor"]
            for t in catalog["scenarioTargets"]
            if t["factor"]["coordinate"] == "computed_output"
            and t["factor"]["target"]["curve"]["code"] == code
            and t["factor"]["target"]["kind"] == "points"
            and len(t["factor"]["target"]["points"]) == 1
        )

    axes = [axis(v["definition"]["code"]) for v in (parent, second, published)]
    request = {
        "context": {
            **context,
            "knowledgeMode": "retained",
            "contextId": catalog["context"]["contextId"],
        },
        "bookIds": [terms["bookId"]],
        "portfolioIds": [],
        "detail": "holdings",
        "bumps": [
            {"factor": factor, "size": "0.1", "convention": catalog["bumpConvention"]}
            for factor in axes
        ],
        "stress": [],
        "convention": catalog["convention"],
        "numericalPolicy": catalog["numericalPolicy"],
        "pricingPolicy": catalog["pricingPolicy"],
    }
    base = client.call("portfolio/risk", request)
    for factor, delta in zip(base["factors"], (7, 3, 10)):
        value = next(
            p["values"]
            for p in factor["positions"]
            if p["tradeId"] == booked["tradeId"]
        )
        assert (
            Fraction(value["base"]) == expected * 10
            and Fraction(value["delta"]) == delta
            and Fraction(value["gamma"]) == 0
        ), value
    stressed = {
        **request,
        "stress": [
            {"factor": axes[0], "size": "1", "convention": catalog["stressConvention"]},
            {
                "factor": axes[2],
                "size": "0.2",
                "convention": catalog["stressConvention"],
            },
        ],
    }
    result = client.call("portfolio/risk", stressed)
    value = next(
        p["values"]
        for p in result["factors"][0]["positions"]
        if p["tradeId"] == booked["tradeId"]
    )
    assert Fraction(value["base"]) == expected * 10 + 9
    queued = client.call(
        "portfolio/risk/jobs", {"requestId": str(uuid4()), "request": stressed}
    )
    run_worker()
    finished = client.call("portfolio/risk/jobs/" + queued["id"])
    assert finished["state"] == "completed", finished
    assert finished["result"]["factors"] == result["factors"]
    assert (
        finished["result"]["inputs"]["connectedMarkets"]
        == result["inputs"]["connectedMarkets"]
    )
    assert client.call("portfolio/risk", request)["factors"] == base["factors"], (
        "Nested stresses changed their base context"
    )
    print(
        "PASS composed portfolio: two computed parents, typed persisted weights, booked PV, independent parent/root output sensitivities, nested scenarios and retained-worker parity",
        flush=True,
    )


def check_weights(query: Callable[..., Any], manifest: dict[str, Any], curve_id):
    """The database independently rejects invalid relations and post-insert draft drift.

    Args:
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview fixture manifest with the catalog, tenant and workspace.
        curve_id: Id of the published composed curve whose weights are copied.

    Raises:
        AssertionError: When a changed panel operator or policy publishes with
            invalid retained weights.
    """
    catalog, tenant, workspace = (
        manifest[k] for k in ("catalogId", "tenantId", "workspaceId")
    )
    assert (
        query(
            f"SELECT count(*) FROM market_data.custom_curve_panel_weights WHERE catalog_id='{catalog}' AND curve_id='{curve_id}'"
        )
        == "2"
    )
    fork = str(uuid4())
    setup = f"""INSERT INTO market_data.custom_curves VALUES('{catalog}','{fork}','synthetic_panel_fk');
      INSERT INTO market_data.custom_curve_versions(catalog_id,curve_id,version,generation,state,name,output_node,engine_version,layout)
       SELECT catalog_id,'{fork}',1,1,'draft','Synthetic panel FK',output_node,engine_version,layout
       FROM market_data.custom_curve_versions WHERE catalog_id='{catalog}' AND curve_id='{curve_id}' AND version=1;
      INSERT INTO market_data.custom_curve_nodes SELECT catalog_id,'{fork}',version,node_id,kind,parameters FROM market_data.custom_curve_nodes WHERE catalog_id='{catalog}' AND curve_id='{curve_id}' AND version=1;
      INSERT INTO market_data.custom_curve_edges SELECT catalog_id,'{fork}',version,node_id,port,source_node FROM market_data.custom_curve_edges WHERE catalog_id='{catalog}' AND curve_id='{curve_id}' AND version=1;
      INSERT INTO market_data.custom_curve_node_published_sources SELECT catalog_id,'{fork}',version,node_id,source_catalog_id,source_curve_id,source_version,source_output_node FROM market_data.custom_curve_node_published_sources WHERE catalog_id='{catalog}' AND curve_id='{curve_id}' AND version=1;
      INSERT INTO market_data.custom_curve_panel_weights SELECT catalog_id,'{fork}',version,node_id,source_port,source_node,weight FROM market_data.custom_curve_panel_weights WHERE catalog_id='{catalog}' AND curve_id='{curve_id}' AND version=1;
    """
    for change in (
        "parameters=parameters-'alignment'",
        "kind='mean',parameters='{}'::jsonb",
    ):
        token = query(
            f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context('https://preview.invalid','approver','human_interactive','{tenant}','{workspace}',NULL,'preview_runtime',60);"
        )
        try:
            query(
                f"BEGIN;INSERT INTO security.role_permissions SELECT id,'WriteMarketDefinitions' FROM security.roles WHERE code='market_data_approver';SET LOCAL SESSION AUTHORIZATION preview_runtime;SELECT security.use_context('{token}');"
                + setup
                + f"UPDATE market_data.custom_curve_nodes SET {change} WHERE catalog_id='{catalog}' AND curve_id='{fork}' AND kind='weighted_panels';SELECT security.publish_custom_curve('{catalog}','{fork}',1,1);ROLLBACK;"
            )
        except RuntimeError as error:
            assert "recipe_panel_weights" in str(error), error
        else:
            raise AssertionError(
                "A changed panel operator/policy was published with invalid retained weights"
            )
