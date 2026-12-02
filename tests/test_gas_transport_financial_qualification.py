"""The required managed financial consumer cannot disappear from qualification."""

import os
import unittest
from unittest.mock import patch

from tools.gas_transport_financial_managed import checkpoint


class FinancialQualificationTests(unittest.TestCase):
    """Checks that the managed financial checkpoint requires the .NET SDK."""

    def test_missing_sdk_refuses_before_fixture_or_process_work(self):
        """Raises when `DOTNET` is unset before any fixture or process runs."""
        with (
            patch.dict(os.environ, {}, clear=True),
            self.assertRaisesRegex(RuntimeError, "DOTNET.*required managed financial"),
        ):
            checkpoint(None, None, "read")


if __name__ == "__main__":
    unittest.main()
