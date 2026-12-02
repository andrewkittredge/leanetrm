"""Explicit financial bindings for synthetic publication authoring checks."""

from typing import Any


def index_binding(choice: dict[str, Any], *, symbol: str, statistic: str):
    return {
        key: choice[key] for key in ("key", "commodity", "location", "quote", "unit")
    } | {"symbol": symbol, "statistic": statistic}
