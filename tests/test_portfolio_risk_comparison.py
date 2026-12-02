"""Replay comparison ignores only validated physical cache-work counters."""

import unittest
from copy import deepcopy

from tools.check_portfolio_risk import financial


class FinancialComparisonTests(unittest.TestCase):
    """Checks which report fields the `financial` replay comparison keeps."""

    def report(self):
        """Returns a synthetic portfolio risk report with work counters.

        Returns:
            A new report dictionary that a test may modify.
        """
        return {
            "totals": [{"amount": "25/3"}],
            "context": {"id": "synthetic-cutoff"},
            "work": {
                "rebuiltCurveNodes": 0,
                "reusedCurveNodes": 0,
                "curveGraphEvaluatedNodes": 12,
                "curveGraphReusedReads": 3,
                "unitPricerCalls": 5,
                "rowEvaluations": 721,
            },
            "connectedScenarios": [
                {
                    "manifestId": "synthetic-topology",
                    "work": {
                        "evaluatedNodes": 12,
                        "reusedReads": 3,
                        "affectedNodes": 4,
                        "traversedAffectedEdges": 8,
                    },
                }
            ],
        }

    def test_cache_history_does_not_change_financial_comparison(self):
        """Different curve-graph cache counters compare equal and are not mutated."""
        initial = self.report()
        replay = deepcopy(initial)
        replay["work"]["curveGraphEvaluatedNodes"] = 0
        replay["work"]["curveGraphReusedReads"] = 15
        replay["connectedScenarios"][0]["work"].update(evaluatedNodes=0, reusedReads=15)
        self.assertEqual(financial(initial), financial(replay))
        self.assertEqual(
            initial, self.report(), "comparison must not mutate the report"
        )

    def test_economic_evidence_and_pricing_work_remain_exact(self):
        """Changing amounts, context, manifest or pricer work changes the result."""
        for field in (
            "amount",
            "context",
            "manifest",
            "unitPricerCalls",
            "rowEvaluations",
        ):
            with self.subTest(field=field):
                changed = self.report()
                if field == "amount":
                    changed["totals"][0]["amount"] = "26/3"
                elif field == "context":
                    changed["context"]["id"] = "different-cutoff"
                elif field == "manifest":
                    changed["connectedScenarios"][0]["manifestId"] = (
                        "different-topology"
                    )
                else:
                    changed["work"][field] += 1
                self.assertNotEqual(financial(self.report()), financial(changed))

    def test_physical_counters_must_be_nonnegative_integers(self):
        """Negative, boolean, string or missing cache counters are rejected."""
        for field in ("curveGraphEvaluatedNodes", "curveGraphReusedReads"):
            for invalid in (-1, True, "12", None):
                with self.subTest(field=field, invalid=invalid):
                    changed = self.report()
                    changed["work"][field] = invalid
                    with self.assertRaises(AssertionError):
                        financial(changed)


if __name__ == "__main__":
    unittest.main()
