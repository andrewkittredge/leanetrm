"""Project-authored synthetic fixed-standard-volume crude inputs, owned preview only."""

from datetime import UTC, datetime
from typing import Any

from tools.preview_fixture import CAT, CURRENCY, RCAT, RREV, R, commodity

REVISION = "60000000-0000-0000-0000-000000000051"
CONTRACT = "50000000-0000-0000-0000-000000000051"
SERIES = "90000000-0000-0000-0000-000000000051"
FORECAST_CONTRACT = "50000000-0000-0000-0000-000000000053"


def prepare(reference: str, market, manifest: dict[str, Any], *, indexed: bool = False):
    """Adds synthetic crude references, a marked forward curve and its frames.

    Args:
        reference: Reference fixture SQL, returned unchanged.
        market: Market fixture SQL; the crude references go before its
            reference revision update.
        manifest: Fixture manifest whose frames receive crude marks.
        indexed: Whether to add the assessment and forecast index curves.

    Returns:
        The reference SQL, the extended market SQL and the manifest with its
        `crudeMarket` revision and frames.
    """
    refs = f"""
{commodity(R, "synthetic_crude", "Synthetic crude oil", "volume", "drop")}
INSERT INTO ref_data.commodity_units VALUES ({R},'synthetic_crude','petroleum_barrel','volume');
INSERT INTO ref_data.measurement_bases VALUES ({R},'synthetic_crude_standard_60f','synthetic_crude','volume');
INSERT INTO ref_data.quantity_specifications VALUES ({R},'synthetic_crude_quantity','synthetic_crude','synthetic_crude_standard_60f','petroleum_barrel','volume');
INSERT INTO ref_data.quote_specifications VALUES ({R},'synthetic_crude_outright','synthetic_crude','outright','synthetic_crude_quantity','{CURRENCY}',1,0.01,0.01,-1000,1000);
INSERT INTO ref_data.commodity_locations VALUES ({R},'synthetic_crude','test_facility_a'),({R},'synthetic_crude','test_delivery_point_a'),({R},'synthetic_crude','test_hub_a');
INSERT INTO ref_data.price_index_definitions VALUES ({R},'synthetic_crude_index','synthetic_crude','test_hub_a','{CURRENCY}','petroleum_barrel',1,'test_business');
INSERT INTO ref_data.settlement_targets VALUES ({R},'synthetic_crude_target','index','synthetic_crude_index',NULL);
INSERT INTO ref_data.crude_grades(catalog_id,revision_id,code,commodity_code,name,quantity_code,standard_temperature,temperature_scale)
 VALUES({R},'synthetic_grade_a','synthetic_crude','Synthetic grade A','synthetic_crude_quantity',60,'fahrenheit');
INSERT INTO ref_data.crude_delivery_points VALUES({R},'synthetic_crude','synthetic_grade_a','test_facility_a','test_delivery_point_a');
"""
    if indexed:
        refs += f"INSERT INTO ref_data.quote_specifications VALUES ({R},'synthetic_crude_assessment_quote','synthetic_crude','outright','synthetic_crude_quantity','{CURRENCY}',1.000,0.01,0.01,-1000,1000);\n"
    market = market.replace(
        "UPDATE ref_data.revisions SET", refs + "\nUPDATE ref_data.revisions SET", 1
    )
    m = f"'{CAT}','{REVISION}'"
    statements = [
        f"""BEGIN;
INSERT INTO market_data.revisions VALUES({m},{R},'draft',0);
INSERT INTO market_data.revision_periods VALUES({m},'2020-01-01','2022-01-01');
INSERT INTO market_data.contracts VALUES({m},'{CONTRACT}',{R},'forward','2021-01-01','2021-02-01','2021-02-01T00:00:00Z',NULL);
INSERT INTO market_data.series VALUES({m},'{SERIES}','synthetic_crude_forward',{R},'{CONTRACT}','synthetic_crude_outright',NULL);
INSERT INTO market_data.curves(catalog_id,revision_id,code,reference_catalog_id,reference_revision_id,commodity_code,location_code,quote_code,profile_code,settlement_target_code,rule,direct_source_code,direct_role,name)
 VALUES({m},'synthetic_crude_forward',{R},'synthetic_crude','test_hub_a','synthetic_crude_outright','test_uniform','synthetic_crude_target','direct','fixture','trader_mark','Synthetic crude forward');
INSERT INTO market_data.curve_members VALUES({m},'synthetic_crude_forward','{CONTRACT}',0);
INSERT INTO market_data.index_fixing_observations(catalog_id,revision_id,index_code,observation_from,observation_to,reference_catalog_id,reference_revision_id,quote_code,series_id,source_code,fixing_at,implementation)
 VALUES({m},'synthetic_crude_index','2021-01-01','2021-02-01',{R},'synthetic_crude_outright','{SERIES}','fixture','2020-12-31T12:00:00Z','published_index_observations_v1');
INSERT INTO market_data.crude_valuation_assignments(catalog_id,revision_id,code,reference_catalog_id,reference_revision_id,commodity_code,grade_code,facility_code,custody_point_code,curve_code,clock_code)
 VALUES({m},'synthetic_crude_assignment',{R},'synthetic_crude','synthetic_grade_a','test_facility_a','test_delivery_point_a','synthetic_crude_forward','test_utc');
UPDATE market_data.revisions SET state='sealed' WHERE catalog_id='{CAT}' AND id='{REVISION}';
"""
    ]
    if indexed:
        sources = []
        for n, name in enumerate(("assessment", "forecast"), 52):
            series = f"90000000-0000-0000-0000-{n:012d}"
            contract = CONTRACT if name == "assessment" else FORECAST_CONTRACT
            if name == "forecast":
                sources.append(
                    f"INSERT INTO market_data.contracts VALUES({m},'{contract}',{R},'forward','2021-02-01','2021-03-01','2021-03-01T00:00:00Z',NULL);\n"
                )
            sources.append(f"""
INSERT INTO market_data.series VALUES({m},'{series}','synthetic_crude_{name}',{R},'{contract}','synthetic_crude_assessment_quote',NULL);
INSERT INTO market_data.curves(catalog_id,revision_id,code,reference_catalog_id,reference_revision_id,commodity_code,location_code,quote_code,profile_code,settlement_target_code,rule,direct_source_code,direct_role,name)
 VALUES({m},'synthetic_crude_{name}',{R},'synthetic_crude','test_hub_a','synthetic_crude_assessment_quote','test_uniform','synthetic_crude_target','direct','fixture','trader_mark','Synthetic crude {name}');
INSERT INTO market_data.curve_members VALUES({m},'synthetic_crude_{name}','{contract}',0);
""")
        statements[0] = statements[0].replace(
            "UPDATE market_data.revisions SET",
            "".join(sources) + "UPDATE market_data.revisions SET",
            1,
        )
    frames = []
    for n, frame in enumerate(manifest["frames"]):
        oid = f"70000000-0000-0000-0000-{5100 + n:012d}"
        statements.append(
            f"INSERT INTO market_data.observations VALUES('{CAT}','{oid}','{REVISION}','{SERIES}',{R},'fixture','synthetic_crude_mark_{n}','1','trader_mark','final','{frame['at']}','{datetime.now(UTC).isoformat()}',80,NULL);"
        )
        pins = [oid]
        curves = {"synthetic_crude_forward": [CONTRACT]}
        if indexed:
            forecast = f"70000000-0000-0000-0000-{5300 + n:012d}"
            statements.append(
                f"INSERT INTO market_data.observations VALUES('{CAT}','{forecast}','{REVISION}','90000000-0000-0000-0000-000000000053',{R},'fixture','synthetic_crude_forecast_{n}','1','trader_mark','final','{frame['at']}','{datetime.now(UTC).isoformat()}',80,NULL);"
            )
            pins.append(forecast)
            curves.update(
                synthetic_crude_assessment=[CONTRACT],
                synthetic_crude_forecast=[FORECAST_CONTRACT],
            )
        frames.append(
            {
                "at": frame["at"],
                "observationIds": pins,
                "frozenObservationIds": [],
                "curveContracts": curves,
            }
        )
    statements.append("COMMIT;")
    return (
        reference,
        market + "\n" + "\n".join(statements),
        {**manifest, "crudeMarket": {"revisionId": REVISION, "frames": frames}},
    )


DELIVERY_CATALOG = "10000000-0000-0000-0000-000000000169"
DELIVERY_REVISION = "20000000-0000-0000-0000-000000000169"
DELIVERY_DEFINITION = "60000000-0000-0000-0000-000000000169"
UNRELATED_CATALOG = "10000000-0000-0000-0000-000000000173"
UNRELATED_REVISION = "20000000-0000-0000-0000-000000000173"


def prepare_delivery(market, manifest: dict[str, Any]):
    """A separately maintained delivery catalog; original pricing data stays intact.

    Args:
        market: Market fixture SQL to extend.
        manifest: Fixture manifest.

    Returns:
        The market SQL with the delivery and an unrelated catalog added, and the
        manifest with its `referenceCatalog` entry.
    """
    sql = f"""
BEGIN;
INSERT INTO ref_data.catalogs VALUES('{DELIVERY_CATALOG}','synthetic_crude_delivery','Synthetic separate delivery masters');
INSERT INTO ref_data.revisions(catalog_id,id,revision_key,state) VALUES('{DELIVERY_CATALOG}','{DELIVERY_REVISION}','synthetic_crude_delivery','draft');
DO $$DECLARE t text;columns text;BEGIN
 FOREACH t IN ARRAY security.reference_display_tables() LOOP
  SELECT string_agg(CASE WHEN attname='catalog_id' THEN quote_literal('{DELIVERY_CATALOG}')||'::uuid' WHEN attname='symbol' AND t='units' THEN 'CASE WHEN code=''petroleum_barrel'' THEN ''barrel'' ELSE symbol END' WHEN attname='revision_id' THEN quote_literal('{DELIVERY_REVISION}')||'::uuid' ELSE quote_ident(attname) END,',' ORDER BY attnum)
  INTO columns FROM pg_attribute WHERE attrelid=('ref_data.'||t)::regclass AND attnum>0 AND NOT attisdropped AND attgenerated='';
  EXECUTE format('INSERT INTO ref_data.%I SELECT %s FROM ref_data.%I WHERE catalog_id=$1 AND revision_id=$2',t,columns,t) USING '{RCAT}'::uuid,'{RREV}'::uuid;
 END LOOP;
END$$;
INSERT INTO ref_data.crude_grades SELECT catalog_id,revision_id,'synthetic_delivery_grade',commodity_code,'Synthetic delivery grade',quantity_code,standard_temperature,temperature_scale
 FROM ref_data.crude_grades WHERE(catalog_id,revision_id,code)=('{DELIVERY_CATALOG}','{DELIVERY_REVISION}','synthetic_grade_a');
INSERT INTO ref_data.crude_delivery_points VALUES('{DELIVERY_CATALOG}','{DELIVERY_REVISION}','synthetic_crude','synthetic_delivery_grade','test_facility_a','test_delivery_point_a');
INSERT INTO ref_data.crude_grades SELECT catalog_id,revision_id,'synthetic_unmapped_grade',commodity_code,'Unmapped delivery grade',quantity_code,standard_temperature,temperature_scale
 FROM ref_data.crude_grades WHERE(catalog_id,revision_id,code)=('{DELIVERY_CATALOG}','{DELIVERY_REVISION}','synthetic_grade_a');
INSERT INTO ref_data.crude_delivery_points VALUES('{DELIVERY_CATALOG}','{DELIVERY_REVISION}','synthetic_crude','synthetic_unmapped_grade','test_facility_a','test_delivery_point_a');
UPDATE ref_data.revisions SET state='sealed' WHERE(catalog_id,id)=('{DELIVERY_CATALOG}','{DELIVERY_REVISION}');
INSERT INTO market_data.revisions VALUES('{CAT}','{DELIVERY_DEFINITION}','{DELIVERY_CATALOG}','{DELIVERY_REVISION}','draft',0);
INSERT INTO market_data.revision_periods VALUES('{CAT}','{DELIVERY_DEFINITION}','2020-01-01','2022-01-01');
UPDATE market_data.revisions SET state='sealed' WHERE(catalog_id,id)=('{CAT}','{DELIVERY_DEFINITION}');
COMMIT;
"""
    manifest = {
        **manifest,
        "referenceCatalog": {
            "referenceRevisionId": DELIVERY_REVISION,
            "definitionRevisionId": DELIVERY_DEFINITION,
            "tables": ["crude_grades", "crude_delivery_points"],
        },
    }
    unrelated = (
        sql.replace(DELIVERY_CATALOG, UNRELATED_CATALOG)
        .replace(DELIVERY_REVISION, UNRELATED_REVISION)
        .replace(DELIVERY_DEFINITION, "60000000-0000-0000-0000-000000000173")
        .replace("synthetic_crude_delivery", "synthetic_unrelated_delivery")
    )
    return market + sql + unrelated, manifest
