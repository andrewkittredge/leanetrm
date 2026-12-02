"""Populate the predecessor through admitted booking/receipt operations, then upgrade."""

from __future__ import annotations

import json
from collections.abc import Callable
from datetime import datetime
from pathlib import Path
from typing import Any
from uuid import uuid4

from tools.check_booked_side_programs import capture_context, runtime_query
from tools.preview_client import PreviewClient, initial_frame
from tools.preview_fixture import trade_booking
from tools.synthetic_side_calendars import side_calendar_policy


def check_lifecycle_guard(query: Callable[..., Any], migration: Path):
    """Checks the migration guard refuses a changed crude lifecycle helper.

    Args:
        query: Runs SQL on the owned preview database and returns its output.
        migration: Migration whose guard block is replayed.
    """
    signature = "security.require_crude_lifecycle(uuid,uuid,boolean)"
    original = query(f"SELECT pg_get_functiondef('{signature}'::regprocedure)")
    guard = (
        "DO $guard$"
        + migration.read_text().split("DO $guard$", 1)[1].split("END$guard$;", 1)[0]
        + "END$guard$;"
    )
    changes = [
        original.replace("BEGIN", "BEGIN\n PERFORM 1;", 1),
        f"ALTER FUNCTION {signature} OWNER TO CURRENT_USER",
        f"ALTER FUNCTION {signature} SET search_path=public",
        f"REVOKE EXECUTE ON FUNCTION {signature} FROM openetrm_runtime",
    ]
    for mutation in changes:
        query(f"""DO $test$ BEGIN
          BEGIN
            EXECUTE $mutation${mutation}$mutation$;
            EXECUTE $check${guard}$check$;
            RAISE EXCEPTION 'Expected indexed lifecycle upgrade refusal';
          EXCEPTION WHEN raise_exception THEN
            IF SQLERRM<>'crude_indexed_lifecycle_upgrade' THEN RAISE; END IF;
          END;
        END$test$;""")
    assert query(f"SELECT pg_get_functiondef('{signature}'::regprocedure)") == original
    print(
        "PASS indexed lifecycle upgrade refuses changed helper body, owner, configuration and grants",
        flush=True,
    )


def run_checks(
    url: str,
    query: Callable[[str], Any],
    manifest: dict[str, Any],
    migrations: list[Path],
):
    """Populates the indexed crude predecessor, upgrades it and checks preservation.

    Args:
        url: Base URL of the preview application.
        query: Runs SQL on the owned preview database and returns its output.
        manifest: Preview manifest with the synthetic and reference catalog ids.
        migrations: Pending migrations applied in order over the populated
            predecessor.
    """
    assert (
        migrations
        and query("SELECT to_regclass('trading.crude_assessment_sides') IS NULL") == "t"
    )
    c = PreviewClient(url)
    c.bootstrap()
    c.call("profile", {"profile": "trader"})
    frame = initial_frame(c.call("workspace"), "2020-12-18")
    context = {
        "snapshotId": frame["id"],
        "convention": "physical_crude_fixed_volume_v1",
        "knowledgeMode": "current",
    }
    catalog = c.call("crude/catalog", context)
    book = str(uuid4())
    query(f"""INSERT INTO trading.books SELECT (jsonb_populate_record(NULL::trading.books,to_jsonb(b)||
      jsonb_build_object('id','{book}','code','z_synthetic_upgrade_book','name','Z synthetic upgrade book'))).* FROM trading.books b
      WHERE(b.catalog_id,b.id)=('{manifest["catalogId"]}','{catalog["books"][0]["id"]}');""")
    assignment = catalog["assignments"][0]
    calendar = {
        "revision": {
            "catalogId": manifest["referenceCatalogId"],
            "revisionId": manifest["referenceRevisionId"],
        },
        "code": "test_utc_every_day",
    }
    body = dict(
        **context,
        **trade_booking(),
        operationId=str(uuid4()),
        bookId=book,
        definitionRevisionId=assignment["definitionRevisionId"],
        assignmentCode=assignment["code"],
        profile="physical_crude_standard_volume_v1",
        quantityBasis="standard_volume_total",
        tolerance="0",
        discounting=False,
        deliveryFrom="2021-01-01T00:00:00Z",
        deliveryTo="2021-02-01T00:00:00Z",
        paymentAt="2021-02-01T00:00:00Z",
        quantity="1000",
        direction="receive",
        considerationDirection="pay",
        fixedPrice="70",
        handlingFee=None,
        handlingFeeDirection=None,
        deliveryCalendarPolicy=side_calendar_policy(
            calendar, delivery=True, observation=False, payment=False
        ),
        considerationCalendarPolicy=side_calendar_policy(
            calendar, delivery=True, observation=False, payment=True
        ),
    )
    booked = c.call("crude/book", body)
    trade, cat = booked["tradeId"], manifest["catalogId"]
    requests = []

    def record(kind: str, **fields):
        request = dict(
            context=context,
            tradeId=trade,
            expectedRevision=1,
            expectedVersion=len(requests),
            operationId=str(uuid4()),
            businessKey="synthetic_upgrade_" + kind,
            profile="physical_crude_receipt_cash_v1",
            effectiveAt="2021-01-05T12:00:00Z",
            evidence="Synthetic predecessor upgrade evidence",
            **fields,
        )
        cut = capture_context(query, manifest, "2021-01-15")
        sql = f"SELECT security.record_crude_lifecycle('{cat}','{kind}','{json.dumps(request)}','2021-01-15T23:00:00Z','{cut}')::text;"
        result = json.loads(runtime_query(query, manifest, sql))
        requests.append((sql, result))
        return result["eventId"]

    receipt = record(
        "receipt",
        quantity="1000",
        titleTransferred=True,
        disposition="owned_inventory",
        saleTradeId=None,
        saleRevision=None,
    )
    invoice = record(
        "invoice",
        receiptId=receipt,
        component="consideration",
        decimalPlaces=2,
        roundingPolicy="crude_cumulative_receipt_cash_v1",
        previewHash="synthetic_predecessor",
    )
    record("payment", invoiceId=invoice, amount="60000", direction="pay")
    cut = capture_context(query, manifest, "2021-01-15")
    # Include original immutable payloads and exact executable bytes, not merely row counts.
    tables = [
        "trades",
        "crude_trade_revisions",
        "crude_instruments",
        "crude_memberships",
        "crude_operational_events",
        "crude_receipts",
        "crude_invoices",
        "crude_payments",
        "crude_lifecycle_commands",
        "sides",
        "side_schedules",
        "side_schedule_programs",
    ]

    def retained_rows():
        result = {}
        for table in tables:
            projection = (
                "to_jsonb(t)-'profile'"
                if table == "crude_instruments"
                else "to_jsonb(t)"
            )
            result[table] = query(
                f"SELECT coalesce(jsonb_agg({projection} ORDER BY {projection}::text),'[]'::jsonb)::text FROM trading.{table} t WHERE catalog_id='{cat}';"
            )
        return result

    before = retained_rows()
    indexed_retry = None
    for migration in migrations:
        if migration.name.startswith("0423_"):
            check_lifecycle_guard(query, migration)
        if migration.name.startswith("0431_"):
            from tools.check_fact_anchor_upgrade import run_checks as guards

            guards(
                query,
                migration,
                number="0431",
                guard="crude_payment_allocation_upgrade",
                signatures=(
                    "trading.crude_indexed_open(uuid,uuid)",
                    "trading.crude_indexed_fact(jsonb)",
                    "trading.crude_indexed_candidate(uuid,text,jsonb,timestamp with time zone,uuid)",
                    "security.record_crude_indexed_cash(uuid,text,jsonb,timestamp with time zone,uuid)",
                    "security.read_crude_indexed_cash(uuid,uuid)",
                ),
            )
            indexed_retry = indexed_predecessor(c, query, manifest, context, body)
            indexed_before = query(
                f"SELECT jsonb_agg(to_jsonb(p) ORDER BY id)::text FROM trading.crude_indexed_payments p WHERE catalog_id='{cat}'"
            )
        query(migration.read_text())
        if migration.name.startswith("0431_"):
            assert (
                query(
                    f"SELECT jsonb_agg(to_jsonb(p) ORDER BY id)::text FROM trading.crude_indexed_payments p WHERE catalog_id='{cat}'"
                )
                == indexed_before
            )
    after = retained_rows()
    for table, rows in before.items():
        assert all(row in json.loads(after[table]) for row in json.loads(rows)), (
            "Upgrade changed predecessor facts or retained executable bytes"
        )
    if indexed_retry:
        request, outcome = indexed_retry
        assert c.call("crude/indexed/payment", request) == outcome, (
            "The typed API changed a predecessor raw command retry"
        )
    for sql, outcome in requests:
        assert json.loads(runtime_query(query, manifest, sql)) == outcome, (
            "Upgrade changed the first command outcome"
        )
    # The new API reads the original certified context and the original cash result.
    from tools.native_read_transport import captured_context

    retained = captured_context(query, cut)
    selected = c.call(
        "date-schedules/context",
        {
            "effectiveOn": retained["effectiveOn"],
            "knownAt": retained["knownAt"],
            "mode": "at",
        },
    )["context"]
    assert (
        selected["contextId"] == retained["contextId"]
        and selected["knownThrough"] == retained["knownThrough"]
    )
    assert datetime.fromisoformat(selected["knownAt"]) == datetime.fromisoformat(
        retained["knownAt"]
    )
    retained = selected
    frame_after = next(
        f for f in c.call("workspace")["frames"] if f["at"].startswith("2021-01-15T")
    )
    old = c.call(
        "crude/operations/read",
        {
            "context": {
                "snapshotId": frame_after["id"],
                "convention": context["convention"],
                "knowledgeMode": "retained",
                "contextId": retained["contextId"],
            },
            "tradeId": trade,
        },
    )
    assert (
        old["balances"]["cash"][0]["paid"] == "-60000"
        and old["balances"]["cash"][0]["outstanding"] == "-10000"
    ), old["balances"]
    print(
        "PASS indexed crude populated upgrade: predecessor receipt/invoice/payment, exact programs, historical cash and command replay preserved",
        flush=True,
    )


def indexed_predecessor(
    c: PreviewClient,
    query: Callable[..., Any],
    manifest: dict[str, Any],
    context: dict[str, str],
    fixed: dict[str, Any],
):
    """Retain a pre-allocation payment with the original accepted raw wire form.

    Args:
        c: Signed-in trader client.
        query: Runs SQL on the owned preview database and returns its output.
        manifest: Preview manifest with the synthetic catalog id.
        context: Crude booking context.
        fixed: Fixed-price crude booking terms the indexed terms are built from.

    Returns:
        The recorded payment's raw request and accepted outcome.
    """
    catalog = c.call("crude/catalog", context)

    def source(name: str):
        row = next(s for s in catalog["assessment"]["sources"] if s["curve"] == name)
        return {k: row[k] for k in ("curve", "contractId", "seriesId")}

    clock = next(
        s["reference"]
        for s in catalog["assessment"]["clocks"]
        if s["reference"]["code"] == "test_utc"
    )
    calendar = {"revision": clock["revision"], "code": "test_utc_every_day"}
    terms = {
        **fixed,
        "operationId": str(uuid4()),
        "profile": "physical_crude_monthly_assessment_v1",
        "fixedPrice": None,
        "paymentAt": "2021-02-05T00:00:00Z",
        "considerationCalendarPolicy": side_calendar_policy(
            calendar, delivery=True, observation=True, payment=True
        ),
        "assessment": {
            "pricingMonth": "2021-01-01",
            "publicationClock": clock,
            "publicationTime": "12:00",
            "assessment": source("synthetic_crude_assessment"),
            "forecasts": [
                {
                    "day": f"2021-01-{d:02d}",
                    "source": source("synthetic_crude_forecast"),
                }
                for d in range(1, 32)
            ],
            "differential": "2",
            "provisionalPrice": "75",
            "provisionalDueAt": "2021-02-02T00:00:00Z",
        },
    }
    trade = c.call("crude/book", terms)["tradeId"]
    cat = manifest["catalogId"]
    version = 0

    def record(kind: str, **fields):
        nonlocal version
        request = dict(
            context={
                "convention": "facility_business_date_end_utc_v1",
                "effectiveOn": "2021-01-15",
                "knowledgeMode": "current",
                "retained": None,
            },
            tradeId=trade.upper(),
            expectedRevision=1,
            expectedVersion=version,
            operationId=str(uuid4()).upper(),
            businessKey="synthetic_upgrade_" + kind,
            profile="crude_indexed_receipt_cash_v1",
            effectiveAt="2021-01-15T12:00:00Z",
            evidence="Synthetic predecessor wire form",
            **fields,
        )
        cut = capture_context(query, manifest, "2021-01-15")
        preview = json.loads(
            runtime_query(
                query,
                manifest,
                f"SELECT security.preview_crude_indexed_cash('{cat}','{kind}','{json.dumps(request)}','2021-01-15T23:00:00Z','{cut}')::text;",
            )
        )
        request["previewHash"] = preview["previewHash"]
        outcome = json.loads(
            runtime_query(
                query,
                manifest,
                f"SELECT security.record_crude_indexed_cash('{cat}','{kind}','{json.dumps(request)}','2021-01-15T23:00:00Z','{cut}')::text;",
            )
        )
        version += 1
        return request, outcome

    _, receipt = record("receipt", quantity="1000", titleTransferred=True)
    _, determination = record(
        "determination",
        receiptId=receipt["eventId"],
        stage="provisional",
        dueAt="2021-02-02T00:00:00Z",
    )
    record("document", determinationIds=[determination["eventId"]], adjusts=[])
    return record(
        "payment", determinationId=determination["eventId"].upper(), amount=-60000
    )
