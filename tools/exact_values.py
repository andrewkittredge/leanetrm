"""Exact values for HTTP checks: UTC instants, exact fractions and half-even rounding."""

from datetime import datetime
from decimal import ROUND_HALF_EVEN, Decimal, localcontext
from fractions import Fraction
from typing import Any


def instant(value: str):
    """Parses an ISO 8601 instant."""
    return datetime.fromisoformat(value)


def fraction(value: dict[str, Any]):
    """Returns the `Fraction` of a numerator/denominator value."""
    return Fraction(int(value["numerator"]), int(value["denominator"]))


def rounded(value: Fraction, places: int):
    """Rounds `value` half-even to `places` decimal places."""
    with localcontext() as context:
        context.prec = 100
        return (Decimal(value.numerator) / Decimal(value.denominator)).quantize(
            Decimal(1).scaleb(-places), rounding=ROUND_HALF_EVEN
        )
