"""The interactive preset covers every product it actually books."""

import unittest

from tools.preview_fixture import example_products


class PreviewProductsChecks(unittest.TestCase):
    """Checks the agreement products each interactive preset books."""

    def test_combined_presets_retain_their_own_agreement_products(self):
        """Asserts each preset combination books exactly its own products."""
        for gas, regional, ppa, expected in (
            (False, False, False, {"financial_swap"}),
            (True, False, False, {"physical_gas"}),
            (True, True, False, {"physical_gas", "financial_swap"}),
            (True, True, True, {"physical_gas", "financial_swap", "ppa"}),
        ):
            with self.subTest(gas=gas, regional=regional, ppa=ppa):
                products = example_products(
                    "standard", gas=gas, regional=regional, ppa=ppa
                )
                self.assertEqual(set(products), expected)
                self.assertEqual(len(products), len(expected))
        self.assertEqual(
            example_products("mixed-gas", gas=True, regional=False, ppa=False), []
        )
