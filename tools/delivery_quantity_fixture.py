"""A synthetic monthly 3.20 location mark that stays live through delivery."""

from typing import Any

from tools.preview_fixture import CAT, REV, M, R, identity

POINT = "synthetic_quantity_point"
CURVE = "synthetic_quantity_location"


def add_fixture(
    reference: str,
    market,
    security,
    manifest: dict[str, Any],
    *,
    price: list[str] | str | tuple[str, str, str] = "3.20",
    prefix: str = "synthetic_quantity",
    number: int = 94500,
    curve_name: str = "Synthetic selected quantity location",
    quote: str = "test_gas_outright",
    target: str = "test_index_target",
    start_minute: int = 0,
    clock: str = "test_utc",
    months: tuple = (("2021-01-01", "2021-02-01"),),
):
    """Adds a synthetic delivery point and location curve marked on every frame.

    Args:
        reference: Reference fixture SQL, returned unchanged.
        market: Market fixture SQL that receives the references, definitions
            and marks.
        security: Security fixture SQL, returned unchanged.
        manifest: Synthetic fixture manifest whose frames gain the marks.
        price: Mark for every month, or one mark per month.
        prefix: Code prefix of the point, curve, group and series.
        number: First identity number of the contracts and series.
        curve_name: Display name of the location curve.
        quote: Quote code of the curve and its series.
        target: Target code of the curve.
        start_minute: Gas day start minute of the delivery convention.
        clock: Clock code of the point and its delivery convention.
        months: Start and end dates of each monthly contract.

    Returns:
        The reference, extended market, security SQL and the manifest.
    """
    point, curve, group, assignment = (
        prefix + suffix for suffix in ("_point", "_location", "_group", "_assignment")
    )
    name = prefix.replace("_", " ").capitalize()
    guarded = lambda table, sql: (
        f"DO $fixture$ BEGIN IF to_regclass('{table}') IS NOT NULL THEN {sql} END IF;END$fixture$;"
    )
    refs = [
        f"INSERT INTO ref_data.locations VALUES({R},'{point}','{name} delivery point','test_delivery_point','{clock}');",
        f"INSERT INTO ref_data.commodity_locations VALUES({R},'test_gas','{point}');",
        guarded(
            "ref_data.pipeline_delivery_points",
            f"INSERT INTO ref_data.pipeline_delivery_points VALUES({R},'test_pipeline_a','synthetic_gas_zone_a','{point}');",
        ),
        guarded(
            "ref_data.gas_delivery_conventions",
            f"INSERT INTO ref_data.gas_delivery_conventions VALUES({R},'test_pipeline_a','synthetic_gas_zone_a','{point}','test_gas','{clock}',{start_minute});",
        ),
    ]
    definitions = [
        f"INSERT INTO market_data.curves VALUES({M},'{curve}',{R},'test_gas','test_hub_a','{quote}','test_uniform','{target}','direct','fixture','trader_mark','{curve_name}');",
        guarded(
            "market_data.gas_valuation_groups",
            f"INSERT INTO market_data.gas_valuation_groups VALUES({M},'{group}',{R},'test_pipeline_a','test_gas','{curve}',0);",
        ),
        guarded(
            "market_data.gas_valuation_assignments",
            f"INSERT INTO market_data.gas_valuation_assignments(catalog_id,revision_id,code,reference_catalog_id,reference_revision_id,pipeline_code,zone_code,point_code,product_code,curve_code,group_code,group_adjustment,location_adjustment) VALUES({M},'{assignment}',{R},'test_pipeline_a','synthetic_gas_zone_a','{point}','test_gas','{curve}','{group}',0,0);",
        ),
    ]
    observations = []
    prices = [price] * len(months) if isinstance(price, str) else price
    for ordinal, ((start, end), mark) in enumerate(zip(months, prices, strict=True)):
        cid, sid = identity("5", number + ordinal), identity("9", number + ordinal)
        definitions.extend(
            [
                f"INSERT INTO market_data.contracts VALUES({M},'{cid}',{R},'forward','{start}','{end}','{end}T00:00:00Z',NULL);",
                f"INSERT INTO market_data.curve_members VALUES({M},'{curve}','{cid}',{ordinal});",
                f"INSERT INTO market_data.series VALUES({M},'{sid}','{prefix}_{ordinal}',{R},'{cid}','{quote}',NULL);",
            ]
        )
        for index, frame in enumerate(manifest["frames"]):
            frame["observationIds"] = [
                *frame["observationIds"],
                identity("7", number * 100 + index * max(10, len(months)) + ordinal),
            ]
            frame["curveContracts"] = {
                **frame["curveContracts"],
                curve: [*frame["curveContracts"].get(curve, []), cid],
            }
            oid = frame["observationIds"][-1]
            observations.append(
                f"INSERT INTO market_data.observations VALUES('{CAT}','{oid}','{REV}','{sid}',{R},'fixture','{prefix}_{index}_{ordinal}','1','trader_mark','final','{frame['at']}',CURRENT_TIMESTAMP,{mark},NULL);"
            )
    market = market.replace(
        "UPDATE ref_data.revisions SET",
        "\n".join(refs) + "\nUPDATE ref_data.revisions SET",
        1,
    )
    market = market.replace(
        "UPDATE market_data.revisions SET",
        "\n".join(definitions) + "\nUPDATE market_data.revisions SET",
        1,
    )
    market = market.rsplit("COMMIT;", 1)[0] + "\n".join(observations) + "\nCOMMIT;\n"
    return reference, market, security, manifest
