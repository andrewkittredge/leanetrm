"""Publication inputs retain financial references without catalogue display fields."""

import unittest
from copy import deepcopy

from tools.price_publication_fixture import index_binding


class PricePublicationFixtureChecks(unittest.TestCase):
    """Checks for the price publication fixture's `index_binding`."""

    def test_choice_projects_only_explicit_binding_fields(self):
        """`index_binding` drops display fields and leaves its input unmodified."""
        expected = {
            "key": {"code": "index"},
            "commodity": {"code": "gas"},
            "location": {"code": "point"},
            "quote": {"code": "gbp_gj"},
            "unit": {
                "currency": {"code": "gbp"},
                "quantity": {"code": "gj"},
                "multiplier": "100",
            },
        }
        choice = deepcopy(expected) | {
            "name": "Synthetic index",
            "unitLabel": "GBP/GJ × 100",
            "futureDisplayField": "Synthetic display",
        }
        before = deepcopy(choice)
        self.assertEqual(
            index_binding(choice, symbol="SYNTHETIC", statistic="monthly_index"),
            expected | {"symbol": "SYNTHETIC", "statistic": "monthly_index"},
        )
        self.assertEqual(choice, before)
