"""Exact values for HTTP checks: UTC instants, exact fractions and half-even rounding."""

from datetime import datetime
from decimal import ROUND_HALF_EVEN, Decimal, localcontext
from fractions import Fraction
from typing import Any


def instant(value: str):
    """Parses an ISO 8601 instant.

    Args:
        value: ISO 8601 instant text.

    Returns:
        The parsed datetime.
    """
    return datetime.fromisoformat(value)


def fraction(value: dict[str, Any]):
    """Returns the `Fraction` of a numerator/denominator value.

    Args:
        value: Value with `numerator` and `denominator` fields.

    Returns:
        The exact fraction.
    """
    return Fraction(int(value["numerator"]), int(value["denominator"]))


def rounded(value: Fraction, places: int):
    """Rounds `value` half-even to `places` decimal places.

    Args:
        value: Exact value to round.
        places: Number of decimal places.

    Returns:
        The rounded decimal.
    """
    with localcontext() as context:
        context.prec = 100
        return (Decimal(value.numerator) / Decimal(value.denominator)).quantize(
            Decimal(1).scaleb(-places), rounding=ROUND_HALF_EVEN
        )
