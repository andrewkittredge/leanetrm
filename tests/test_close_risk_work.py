"""Durable risk qualification distinguishes cached base values from scenario work."""

import unittest

from tools.check_close_risk_leases import check_work


class CloseRiskWorkTests(unittest.TestCase):
    """Checks `check_work` against an exact close risk work profile."""

    def test_twelve_month_native_quarter_hour_two_side_book(self):
        """Rejects any work counter or admission that differs from the book."""
        # November 2031 through October 2032 contains 366 days. The fixed
        # payment is unaffected by the 24 monthly peak/off-peak price factors.
        # Base: 70,272 amounts; four physical repricings: 140,544 amounts.
        cells = 35136
        work = {
            "uniqueInstruments": 1,
            "uniqueValuations": 1,
            "positionCount": 1,
            "scenarioCount": 49,
            "unitPricerCalls": 49,
            "volumeComputations": 12,
            "rowEvaluations": 210816,
            "uniqueSideCalculations": 50,
            "calibratedBlocks": 24,
            "reusedBlocks": 0,
            "scheduleGraphEvaluatedNodes": 1,
            "scheduleGraphReusedReads": 1,
            "resolvedCurveMonths": 12,
            "reusedCurveMonths": 0,
            "rebuiltCurveNodes": 0,
            "reusedCurveNodes": 0,
            "curveGraphEvaluatedNodes": 72,
            "curveGraphReusedReads": 1656,
        }
        admission = {"declaredRows": 70272, "declaredRowScenarios": 3443328}
        check_work(work, cells, admission)
        # Neither extra evaluations nor missing reuse may pass qualification.
        for field in (
            "scenarioCount",
            "unitPricerCalls",
            "volumeComputations",
            "rowEvaluations",
            "uniqueSideCalculations",
            "calibratedBlocks",
            "reusedBlocks",
            "resolvedCurveMonths",
            "reusedCurveMonths",
            "rebuiltCurveNodes",
            "reusedCurveNodes",
        ):
            for difference in (-1, 1):
                with (
                    self.subTest(field=field, difference=difference),
                    self.assertRaises(AssertionError),
                ):
                    check_work(
                        {**work, field: work[field] + difference}, cells, admission
                    )
        for field, admitted in admission.items():
            with self.subTest(field=field), self.assertRaises(AssertionError):
                check_work(work, cells, {**admission, field: admitted + 1})
        with self.assertRaises(AssertionError):
            check_work({**work, "curveGraphEvaluatedNodes": 71}, cells, admission)
        for field in (
            "scheduleGraphEvaluatedNodes",
            "scheduleGraphReusedReads",
            "curveGraphReusedReads",
        ):
            with self.subTest(field=field), self.assertRaises(AssertionError):
                check_work({**work, field: 0}, cells, admission)


if __name__ == "__main__":
    unittest.main()
