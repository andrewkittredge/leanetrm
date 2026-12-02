"""The owned history fixture reaches the read consumer without widening other suites."""

import unittest

from tools.factor_history_fixture import calendar


class FactorHistoryFixtureTests(unittest.TestCase):
    """Checks the factor history fixture's `calendar` SQL."""

    def test_calendar_preserves_the_transaction_and_names_its_actual_rule(self):
        """The calendar SQL keeps the transaction and its `weekdays_utc` rule."""
        text = calendar(
            "BEGIN;\nSELECT 1;\nCOMMIT;\n",
            {"referenceCatalogId": "r", "referenceRevisionId": "v"},
        )
        self.assertTrue(text.startswith("BEGIN;\nSELECT 1;\n"))
        self.assertTrue(text.endswith("COMMIT;\n"))
        self.assertIn("'weekdays_utc','test_utc',96", text)
        self.assertNotIn("synthetic", text.lower())

    def test_missing_transaction_refuses(self):
        """SQL without a transaction is refused with `ValueError`."""
        with self.assertRaises(ValueError):
            calendar(
                "SELECT 1;", {"referenceCatalogId": "r", "referenceRevisionId": "v"}
            )
