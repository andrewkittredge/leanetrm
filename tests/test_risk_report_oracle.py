"""The integration oracle must reject incomplete financial evidence."""

import unittest
from copy import deepcopy
from typing import Any

from tools.check_risk_report import verify_samples


def complete_report():
    """Returns a complete synthetic two-currency Monte Carlo risk report.

    Returns:
        A new report dictionary with two samples, which `verify_samples` accepts.
    """
    return {
        "excludedPositions": [],
        "work": {"unitPricerCalls": 6, "uniqueValuations": 2},
        "monteCarlo": {
            "request": {"policy": {"confidence": "0.5"}},
            "exposures": [
                {"id": "a", "measure": "pv", "currency": "usd", "baseValue": "10"},
                {"id": "b", "measure": "pv", "currency": "eur", "baseValue": "20"},
            ],
            "generation": {"samples": [{"changes": ["1"]}, {"changes": ["-1"]}]},
            "matrix": {
                "columns": ["a", "b"],
                "rows": [
                    {"scenarioValues": ["8", "17"], "losses": ["2", "3"]},
                    {"scenarioValues": ["9", "16"], "losses": ["1", "4"]},
                ],
            },
            "result": {
                "available": True,
                "samples": 2,
                "partitions": [
                    {
                        "measure": "pv",
                        "currency": "usd",
                        "valueAtRisk": "1",
                        "expectedShortfall": "2",
                    },
                    {
                        "measure": "pv",
                        "currency": "eur",
                        "valueAtRisk": "3",
                        "expectedShortfall": "4",
                    },
                ],
            },
        },
    }


class RiskReportOracleChecks(unittest.TestCase):
    """`verify_samples` acceptance of Monte Carlo report evidence."""

    def test_complete_two_currency_report(self):
        """A complete two-currency report passes verification."""
        verify_samples(complete_report(), 2)

    def test_incomplete_or_duplicate_evidence_is_refused(self):
        """Excluded, missing or duplicate evidence fails verification."""

        def excluded(r: dict[str, Any]):
            r["excludedPositions"].append({"reason": "missing_input"})

        def empty_partitions(r: dict[str, Any]):
            r["monteCarlo"]["result"]["partitions"].clear()

        def missing_partition(r: dict[str, Any]):
            r["monteCarlo"]["result"]["partitions"].pop()

        def duplicate_partition(r: dict[str, Any]):
            r["monteCarlo"]["result"]["partitions"].append(
                deepcopy(r["monteCarlo"]["result"]["partitions"][0])
            )

        def duplicate_exposure(r: dict[str, Any]):
            r["monteCarlo"]["exposures"].append(
                deepcopy(r["monteCarlo"]["exposures"][0])
            )

        def missing_column(r: dict[str, Any]):
            r["monteCarlo"]["matrix"]["columns"].pop()
            for row in r["monteCarlo"]["matrix"]["rows"]:
                row["scenarioValues"].pop()
                row["losses"].pop()

        def duplicate_column(r: dict[str, Any]):
            r["monteCarlo"]["matrix"]["columns"][1] = "a"

        def extra_row_value(r: dict[str, Any]):
            r["monteCarlo"]["matrix"]["rows"][0]["scenarioValues"].append("99")

        for corrupt in (
            excluded,
            empty_partitions,
            missing_partition,
            duplicate_partition,
            duplicate_exposure,
            missing_column,
            duplicate_column,
            extra_row_value,
        ):
            with self.subTest(corrupt=corrupt.__name__):
                report = complete_report()
                corrupt(report)
                with self.assertRaises(AssertionError):
                    verify_samples(report, 2)


if __name__ == "__main__":
    unittest.main()
