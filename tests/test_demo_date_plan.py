"""Behavior checks for the demo contract-date guard and the panels it leaves out."""

import json
import re
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
import interval_curve_fixture
import ppa_fixture
import preview_fixture
from custom_curve_fixture import prepare
from demo_date_plan import verify_instrument_dates
from ppa_fixture import prepare as prepare_ppa

PILLARS = ["2021-01-18", "2021-06-18"]
PLAN = {
    "schedules": [{"definition": {"symbol": "oe.rate_pillars", "dates": PILLARS}}],
    "mappings": [
        {
            "code": "gas_delivery",
            "contracts": [
                {
                    "start": "2021-01-01",
                    "end": "2021-02-01",
                    "lastTradingAt": "2020-12-28T15:30:00+00:00",
                }
            ],
        },
        {
            "code": "forward_delivery",
            "contracts": [
                {
                    "start": "2021-01-01",
                    "end": "2021-02-01",
                    "lastTradingAt": "2021-02-01T00:00:00+00:00",
                }
            ],
        },
    ],
}
MAPPED = {
    "id": "plan-future",
    "kind": "future",
    "delivery_from": "2021-01-01",
    "delivery_to": "2021-02-01",
    "expiry_at": "2020-12-28T15:30:00+00:00",
}
UNMAPPED = {
    "id": "panel-future",
    "kind": "future",
    "delivery_from": "2020-11-01",
    "delivery_to": "2020-12-01",
    "expiry_at": "2020-10-28T15:30:00+00:00",
}


def verify(rows, *outside_plan):
    def query(sql):
        return json.dumps(rows if "market_data.contracts" in sql else PILLARS)

    return verify_instrument_dates(query, PLAN, "catalog", "revision", *outside_plan)


class VerifyInstrumentDatesTests(unittest.TestCase):
    def test_refuses_a_contract_with_no_source_mapping(self):
        with self.assertRaisesRegex(ValueError, "no source mapping: panel-future"):
            verify([MAPPED, UNMAPPED])

    def test_declaring_one_contract_outside_the_plan_covers_only_that_contract(self):
        self.assertEqual(verify([MAPPED, UNMAPPED], ["panel-future"]), 1)
        other = {**UNMAPPED, "id": "undeclared-future"}
        with self.assertRaisesRegex(ValueError, "no source mapping: undeclared-future"):
            verify([MAPPED, UNMAPPED, other], ["panel-future"])

    def test_refuses_a_revision_with_only_contracts_outside_the_plan(self):
        with self.assertRaisesRegex(ValueError, "no contracts"):
            verify([UNMAPPED], ["panel-future"])


class CustomCurveFixtureTests(unittest.TestCase):
    MARKET = "INSERT INTO market_data.contracts VALUES('c','plan-future');UPDATE ref_data.revisions SET a=1;UPDATE market_data.revisions SET b=1;COMMIT;"

    def test_declares_exactly_the_contracts_it_adds(self):
        for daily_lifecycle in (False, True):
            with self.subTest(daily_lifecycle=daily_lifecycle):
                _, market, manifest = prepare(
                    "",
                    self.MARKET,
                    {"frames": [], "schedules": []},
                    daily_lifecycle=daily_lifecycle,
                )
                added = re.findall(
                    r"INSERT INTO market_data\.contracts VALUES\('[^']+','[^']+','([^']+)'",
                    market,
                )
                self.assertTrue(added)
                self.assertCountEqual(manifest["contractsOutsideDatePlan"], added)


class PpaFixtureTests(unittest.TestCase):
    MARKET = (
        "UPDATE ref_data.revisions SET a=1;UPDATE market_data.revisions SET b=1;COMMIT;"
    )

    def test_declares_exactly_the_contracts_it_adds_beside_those_already_declared(self):
        manifest = {
            "frames": [{"observationIds": [], "curveContracts": {}}],
            "intervalCurves": {"capacity": "synthetic_capacity"},
            "contractsOutsideDatePlan": ["earlier-fixture-contract"],
        }
        _, market, _, prepared = prepare_ppa("", self.MARKET, "", manifest)
        added = re.findall(
            r"INSERT INTO market_data\.contracts VALUES\('[^']+','[^']+','([^']+)'",
            market,
        )
        self.assertEqual(len(added), 3)
        self.assertCountEqual(
            prepared["contractsOutsideDatePlan"], ["earlier-fixture-contract", *added]
        )
        self.assertEqual(
            manifest["contractsOutsideDatePlan"],
            ["earlier-fixture-contract"],
            "The caller's manifest is left unchanged.",
        )


class ComposedPpaFixtureTests(unittest.TestCase):
    def test_every_contract_the_interval_and_ppa_fixtures_add_is_declared_outside_the_plan(
        self,
    ):
        contracts = lambda sql: re.findall(
            r"INSERT INTO market_data\.contracts VALUES ?\('[^']+','[^']+','([^']+)'",
            sql,
        )
        base = preview_fixture.fixture(ROOT)
        inputs = ppa_fixture.prepare(*interval_curve_fixture.prepare(*base))
        added = set(contracts(inputs[1])) - set(contracts(base[1]))
        self.assertGreater(len(added), 3)
        self.assertCountEqual(inputs[3]["contractsOutsideDatePlan"], added)


if __name__ == "__main__":
    unittest.main()
