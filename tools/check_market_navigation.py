"""Small market navigation stays distinct from executable workspace data."""

from __future__ import annotations

from collections.abc import Callable
from typing import TYPE_CHECKING, Any
from uuid import UUID

if TYPE_CHECKING:
    from tools.preview_client import PreviewClient


def run_checks(
    c: PreviewClient,
    check: Callable[..., None],
    query: Callable[..., Any],
    manifest: dict[str, Any],
):
    """Checks navigation matches the catalog without evaluating pilot authority.

    Args:
        c: Preview client; switched to the viewer profile.
        check: Records one named check, failing when its condition is false.
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview manifest with the catalog id.

    Raises:
        AssertionError: When a fixture commodity has no icon or a fixture curve
            has no supported classification.
    """
    c.call("profile", {"profile": "viewer"})
    original = query(
        "SELECT pg_get_functiondef('automation.pilot_context_live(uuid)'::regprocedure);"
    )
    try:
        query("""CREATE OR REPLACE FUNCTION automation.pilot_context_live(token uuid) RETURNS boolean
        LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$
        BEGIN RAISE EXCEPTION 'An ordinary request evaluated a pilot-only authority graph';END;$$;""")
        navigation = c.call("workspace/navigation")
        check(
            "ordinary navigation does not evaluate a registered-worker authority graph"
        )
    finally:
        query(original)
    full = c.call("workspace/catalog")

    def compare(nav: dict[str, Any], workspace: dict[str, Any]):
        definitions, references = workspace["definitions"], workspace["references"]
        contracts = {row["id"]: row for row in definitions["contracts"]}
        interval_contracts = {
            row["contract_id"] for row in definitions["contract_intervals"]
        }
        commodities = {row["code"]: row for row in references["commodities"]}
        # D425: each commodity names its icon in reference data; the fixture's gas is a flame and its power a bolt.
        if (
            not {"test_gas": "flame", "test_power": "bolt"}.items()
            <= {code: row["icon_code"] for code, row in commodities.items()}.items()
        ):
            raise AssertionError("Fixture commodities must name their icons")
        expected = []

        # D259: a market curve's kind follows its stored rule and, for a direct curve, its role.
        def curve_kind(curve: dict[str, Any]):
            if curve["rule"] == "direct":
                return {
                    "daily_settlement": "market_settlement",
                    "trader_mark": "trader_mark",
                }[curve["direct_role"]]
            return {"add": "basis_spread", "scale_add": "scaled"}[curve["rule"]]

        for curve in definitions["curves"]:
            members = [
                row["contract_id"]
                for row in definitions["curve_members"]
                if row["curve_code"] == curve["code"]
            ]
            if interval_contracts.intersection(members):
                continue
            kinds = {contracts[contract]["kind"] for contract in members}
            if not kinds or not kinds <= {"future", "forward"}:
                raise AssertionError(
                    "Fixture curve has no explicit supported classification"
                )
            kind = (
                "mixed"
                if len(kinds) == 2
                else {"future": "futures", "forward": "forwards"}[next(iter(kinds))]
            )
            expected.append(
                {
                    "code": curve["code"],
                    "name": curve["name"],
                    "marketType": kind,
                    "category": {
                        "code": curve["commodity_code"],
                        "name": commodities[curve["commodity_code"]]["name"],
                        "icon": commodities[curve["commodity_code"]]["icon_code"],
                    },
                    "kind": curve_kind(curve),
                }
            )
        expected += [
            {
                "code": curve["code"],
                "name": curve["name"],
                "marketType": "rates",
                "category": None,
                "kind": "interest_rate",
            }
            for curve in definitions["rate_curves"]
        ]
        revision = definitions["revisions"][0]
        for item in expected:
            item["source"] = {
                "definitionRevisionId": revision["id"],
                "referenceCatalogId": revision["reference_catalog_id"],
                "referenceRevisionId": revision["reference_revision_id"],
            }
        return (
            sorted(nav["curves"], key=lambda r: r["code"])
            == sorted(expected, key=lambda r: r["code"])
            and nav["definitionRevision"]
            == {"catalogId": revision["catalog_id"], "revisionId": revision["id"]}
            and nav["referenceRevision"]
            == {
                "catalogId": revision["reference_catalog_id"],
                "revisionId": revision["reference_revision_id"],
            }
            and nav["frames"]
            == [
                {
                    **{key: frame[key] for key in ["id", "name", "at", "businessDate"]},
                    "originCloseId": frame.get("originCloseId"),
                    "close": frame.get("close"),
                }
                for frame in workspace["frames"]
            ]
            and all(
                nav[key] == workspace[key]
                for key in [
                    "profile",
                    "context",
                    "example",
                    "futuresConvention",
                    "initialFrameIds",
                    "referenceDisplay",
                    "frameCatalog",
                ]
            )
            and nav["curveNames"] == c.call("curve-names")
        )

    check(
        "navigation explicitly contains only its directory and frame-summary contract",
        set(navigation)
        == {
            "kind",
            "kindsVersion",
            "curveConfigurations",
            "profile",
            "context",
            "definitionRevision",
            "referenceRevision",
            "example",
            "futuresConvention",
            "initialFrameIds",
            "frames",
            "curveNames",
            "curves",
            "referenceDisplay",
            "frameCatalog",
            "live",
        }
        and navigation["live"] is None
        and navigation["kind"] == "market_navigation"
        and navigation["kindsVersion"] == "curve_kinds_v1"
        # Built-in frames are recorded session closes (D334): each names its stored close and its session day. A frame a
        # fixture never records stays a working snapshot, with neither.
        and all(
            set(frame) == {"id", "name", "at", "businessDate", "originCloseId", "close"}
            and (
                frame["originCloseId"] == frame["id"]
                and frame["close"]["session"]
                and frame["close"]["businessDate"]
                or frame["originCloseId"] is None
                and frame["close"] is None
            )
            for frame in navigation["frames"]
        )
        and any(frame["close"] for frame in navigation["frames"]),
    )
    # PPA-only configured frames consume retained session capacity but are not listed here.
    check(
        "ordinary navigation declares its bounded exact stored-close discovery policy",
        navigation["frameCatalog"]
        == {
            "durableSelection": "exact_recorded_close_pins_v1",
            "selectionPolicy": "preserved_session_plus_latest_visible_closes_v1",
            # Recorded closes are discovered, not retained: only the manifest's remaining frames use capacity.
            "maximumFrames": 128,
            "durableLimit": 128 - sum("closeId" not in f for f in manifest["frames"]),
            "hasMoreDurableCloses": False,
        },
    )
    check(
        "working navigation supplies only its exact unapplied display-metadata identity",
        navigation["referenceDisplay"]
        == {
            "sourceRevision": navigation["referenceRevision"],
            "displayRevision": navigation["referenceRevision"],
            "version": 0,
            "references": {},
        },
    )
    check(
        "navigation classifications, names, exact revisions and frames match the authorized workspace",
        compare(navigation, full),
    )
    check(
        "navigation is independent of the much larger executable workspace payload",
        len(str(navigation)) * 5 < len(str(full)),
    )
    hidden = str(UUID(full["definitions"]["curve_members"][0]["contract_id"]))
    try:
        query(
            "CREATE POLICY navigation_hidden_contract ON market_data.contracts AS RESTRICTIVE FOR SELECT TO openetrm_runtime USING(id<>'"
            + hidden
            + "');"
        )
        rejected = c.call("workspace/navigation", expected=422)
        check(
            "an RLS-hidden member cannot become a partial or guessed market classification",
            rejected["code"] == "market_navigation",
        )
    finally:
        query(
            "DROP POLICY IF EXISTS navigation_hidden_contract ON market_data.contracts;"
        )
    context = c.call(
        "market/context",
        {
            "effectiveOn": "2020-12-17",
            "mode": "current",
            "selection": "latest_correction",
        },
    )["context"]
    retained = c.call("workspace/navigation")
    check(
        "navigation preserves exact retained effective and knowledge coordinates",
        retained["context"] == context
        and retained["referenceDisplay"] is None
        and compare(retained, c.call("workspace/catalog")),
    )
    c.call("market/current", {})
    c.call("profile", {"profile": "admin"})
    c.call("workspace/navigation", expected=403)
    check("administration permission cannot authorize a market directory")
    c.call("profile", {"profile": "viewer"})
    catalog, tenant, workspace = [
        str(UUID(manifest[key]))
        for key in ["referenceCatalogId", "tenantId", "workspaceId"]
    ]
    scope = f"catalog_id='{catalog}' AND tenant_id='{tenant}' AND workspace_id='{workspace}'"
    mode = query(
        f"SELECT access_mode FROM security.reference_catalog_scopes WHERE {scope};"
    )
    if mode not in ("owner", "read_only"):
        raise AssertionError(
            "Owned reference scope is missing before navigation revocation check"
        )
    try:
        query(f"DELETE FROM security.reference_catalog_scopes WHERE {scope};")
        c.call("workspace/navigation", expected=403)
        check(
            "current reference revocation cannot return a stale or empty successful directory"
        )
    finally:
        query(
            f"INSERT INTO security.reference_catalog_scopes VALUES('{catalog}','{tenant}','{workspace}','{mode}');"
        )
    check(
        "restored reference authority is read afresh",
        compare(c.call("workspace/navigation"), full),
    )
