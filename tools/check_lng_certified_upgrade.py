"""Preserve a populated legacy LNG cargo while admitting the selected cash profile."""

import json
from collections.abc import Callable
from pathlib import Path
from typing import Any

from tools.check_fact_anchor_upgrade import run_checks as guards
from tools.preview_client import PreviewClient, initial_frame


def run_checks(
    url: str,
    query: Callable[[str], Any],
    manifest: dict[str, Any],
    receipt: dict[str, Any],
    migrations: list[Path],
):
    """Checks a populated LNG cargo survives the certified contract upgrade.

    Args:
        url: Base URL of the preview API.
        query: Runs SQL on the preview database and returns its text output.
        manifest: Synthetic fixture manifest with the seeded catalog and workspace ids.
        receipt: Booking receipt of the LNG cargo booked before the upgrade.
        migrations: Deferred 0433-0435 migrations, applied in order.
    """
    catalog = manifest["catalogId"]
    tables = [
        "lng_instruments",
        "lng_memberships",
        "lng_trade_revisions",
        "trades",
        "sides",
        "side_schedules",
        "side_schedule_programs",
    ]

    def rows():
        return {
            table: query(
                f"SELECT coalesce(jsonb_agg(to_jsonb(t) ORDER BY to_jsonb(t)::text),'[]'::jsonb) FROM trading.{table} t WHERE catalog_id='{catalog}'"
            )
            for table in tables
        }

    before = rows()
    c = PreviewClient(url)
    c.bootstrap()
    c.call("profile", {"profile": "trader"})
    frame = initial_frame(c.call("workspace"), "2020-12-18")
    request = json.loads(
        query(
            f"SELECT request FROM trading.trades WHERE(catalog_id,id)=('{catalog}','{receipt['tradeId']}')"
        )
    )
    context = {
        "snapshotId": frame["id"],
        "convention": "physical_lng_cargo_v1",
        "knowledgeMode": "current",
    }
    old = c.call("lng/editor", {"context": context, "tradeId": receipt["tradeId"]})
    for migration in migrations:
        if migration.name.startswith("0433_"):
            guards(
                query,
                migration,
                number="0433",
                guard="lng_certified_contract_upgrade",
                signatures=(
                    "security.book_physical_lng(uuid,jsonb,timestamp with time zone)",
                    "trading.require_lng_program_shape(uuid,uuid,integer,jsonb,market_data.lng_valuation_assignments)",
                    "trading.request_side_calendar_policy(jsonb,integer)",
                ),
            )
        if migration.name.startswith("0434_"):
            guards(
                query,
                migration,
                number="0434",
                guard="lng_cash_facts_upgrade",
                signatures=("trading.crude_round_cash(numeric,integer)",),
            )
        query(migration.read_text())
    assert rows() == before, (
        "The certified contract migration changed legacy facts or executable bytes"
    )
    assert c.call("lng/book", request) == receipt
    after = c.call("lng/editor", {"context": context, "tradeId": receipt["tradeId"]})
    assert after["valuation"] == old["valuation"] and after["terms"] == old["terms"]
    retained = c.call(
        "market/context",
        {
            "effectiveOn": old["context"]["effectiveOn"],
            "knownAt": old["context"]["knownAt"],
            "mode": "at",
            "selection": "latest_correction",
        },
    )["context"]
    historical_frame = initial_frame(c.call("workspace"), "2020-12-18")["id"]
    history = c.call(
        "lng/editor",
        {
            "context": {
                **context,
                "snapshotId": historical_frame,
                "knowledgeMode": "retained",
                "contextId": retained["contextId"],
            },
            "tradeId": receipt["tradeId"],
        },
    )
    assert history["valuation"] == old["valuation"] and history["terms"] == {
        **old["terms"],
        "snapshotId": historical_frame,
    }
    print(
        "PASS certified LNG populated upgrade: original terms, amounts, retained programs, historical reads and raw command outcome unchanged",
        flush=True,
    )
