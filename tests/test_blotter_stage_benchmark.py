"""Tests for the blotter stage benchmark's gas value oracle."""

import unittest
from decimal import Decimal

from tools.benchmark_blotter_stages import check_gas_values


class GasBenchmarkOracleTests(unittest.TestCase):
    """Tests for `check_gas_values` against synthetic blotter rows."""

    def test_every_seeded_trade_is_present_once_with_its_independent_value(self):
        """Accepts exact gas rows and rejects missing, extra or changed rows."""
        expected = {"gas-a": Decimal(10), "gas-b": Decimal(-2)}
        rows = [
            {
                "instrumentType": "physical_gas",
                "tradeId": key,
                "presentValue": str(value),
            }
            for key, value in expected.items()
        ]
        check_gas_values(
            [{"instrumentType": "future", "tradeId": "future-a"}, *rows], expected
        )
        for invalid in (
            [],
            rows[:1],
            [*rows, rows[0]],
            [rows[0], dict(rows[1], tradeId="unseeded-gas")],
            [rows[0], dict(rows[1], instrumentType="future")],
            [rows[0], dict(rows[1], presentValue="2")],
        ):
            with self.subTest(rows=invalid), self.assertRaises(AssertionError):
                check_gas_values(invalid, expected)
