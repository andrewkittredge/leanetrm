"""Explicit financial bindings for synthetic publication authoring checks."""

from typing import Any


def index_binding(choice: dict[str, Any], *, symbol: str, statistic: str):
    """A financial index binding from `choice` with `symbol` and `statistic`.

    Args:
        choice: Catalog index choice supplying the key, commodity, location, quote and unit.
        symbol: Publication symbol of the index.
        statistic: Published statistic of the index.

    Returns:
        The binding.
    """
    return {
        key: choice[key] for key in ("key", "commodity", "location", "quote", "unit")
    } | {"symbol": symbol, "statistic": statistic}
