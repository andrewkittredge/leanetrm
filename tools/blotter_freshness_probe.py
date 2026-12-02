"""Test-only observer for real publication workflows in runner-owned synthetic previews."""

from collections.abc import Callable
from typing import Any

from tools.preview_client import PreviewClient


class BlotterFreshnessProbe:
    """Reads blotter freshness as a trader and checks which streams advanced."""

    def __init__(self, url: str, query: Callable[..., Any], manifest: dict[str, Any]):
        """Signs in as a trader and stores the freshness request and catalog.

        Args:
            url: Base URL of the preview API.
            query: Runs SQL on the preview database and returns its text output.
            manifest: Preview manifest naming the trading catalog.
        """
        self.client = PreviewClient(url)
        self.client.bootstrap()
        self.client.call("profile", {"profile": "trader"})
        frame = self.client.call("workspace/navigation")["frames"][0]
        self.request = {
            "snapshotId": frame["id"],
            "convention": "trading_workspace_v1",
            "knowledgeMode": "current",
        }
        self.query, self.catalog = query, manifest["catalogId"]

    def read(self):
        """Returns the freshness response and the latest market and trading orders.

        Returns:
            The `trading/freshness` response and the `[market event, trading
                publication]` maximum orders read from the database.
        """
        # The independent oracle also establishes that this publication did not touch the old market/trading streams.
        prior = self.query(
            f"SELECT jsonb_build_array((SELECT coalesce(max(event_order),0) FROM market_data.knowledge_events WHERE catalog_id='{self.catalog}'),(SELECT coalesce(max(publication_order),0) FROM trading.publications WHERE catalog_id='{self.catalog}'))::text;"
        )
        return self.client.call("trading/freshness", self.request), prior

    def changed(self, before, label: str):
        """Asserts freshness changed since `before` while the old streams did not.

        Args:
            before: An earlier `read()` result to compare against.
            label: Check name used in the assertion and the PASS line.
        """
        after = self.read()
        assert after[0] != before[0] and after[1] == before[1], label
        print("PASS Blotter freshness: " + label, flush=True)
