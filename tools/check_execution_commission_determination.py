"""Commission determination at booking and amendment, and the Determine commissions operation (D494)."""

from __future__ import annotations

import json
from collections.abc import Callable
from datetime import date, timedelta
from typing import Any
from uuid import uuid4

from tools.preview_client import PreviewClient


def run_checks(
    url: str,
    query: Callable[[str], Any],
    manifest: dict[str, Any],
    client: PreviewClient | None = None,
):
    """Checks commission determination at booking, amendment and on request.

    Args:
        url: Base URL of the preview API.
        query: Runs SQL on the preview database and returns its text output.
        manifest: Synthetic fixture manifest with the seeded catalog and workspace ids.
        client: Existing session to use instead of a new client for `url`.
    """
    passed = 0

    def check(name: str, condition: bool):
        nonlocal passed
        assert condition, name
        passed += 1
        print("PASS commission determination: " + name, flush=True)

    for permission in ("ManageAgreements", "ReadTrades"):
        query(
            f"INSERT INTO security.role_permissions SELECT id,'{permission}' FROM security.roles WHERE code='market_data_editor' ON CONFLICT DO NOTHING;"
        )
    c = client or PreviewClient(url)
    c.bootstrap()
    c.call("profile", {"profile": "trader"})
    frame = next(
        f for f in c.call("workspace")["frames"] if f["at"].startswith("2020-12-18")
    )
    context = {
        "snapshotId": frame["id"],
        "convention": "contract_lot_execution_pnl_v2",
        "knowledgeMode": "current",
    }
    c.call("profile", {"profile": "editor"})

    # Brokers of this check's own, so its schedule rows share no key with rows another check saved in the same fixture.
    def counterparty(code: str):
        return c.call(
            "parties/save",
            {
                "operationId": str(uuid4()),
                "kind": "counterparty",
                "id": None,
                "expectedRevision": None,
                "code": code,
                "name": "Synthetic " + code.replace("_", " "),
                "effectiveAt": "2020-01-01T00:00:00Z",
            },
        )

    broker, executor = (
        counterparty("determination_clearing_broker"),
        counterparty("determination_executing_broker"),
    )
    notional_broker = counterparty("determination_notional_broker")
    schedule = c.call(
        "commissions/schedule",
        {
            "context": {
                "snapshotId": frame["id"],
                "convention": "contract_lot_execution_pnl_v2",
                "knowledgeMode": "current",
            }
        },
    )
    party = next(b for b in schedule["brokers"] if b["code"] == "party_1")
    c.call("profile", {"profile": "trader"})
    catalog = c.call("futures/catalog", context)
    contract = catalog["contracts"][0]
    product = query(
        f"SELECT s.product_code FROM ref_data.futures_series s JOIN market_data.contracts k ON(k.reference_catalog_id,k.reference_revision_id,k.futures_series_code)=(s.catalog_id,s.revision_id,s.code) WHERE(k.catalog_id,k.id)=('{manifest['catalogId']}','{contract['id']}') LIMIT 1;"
    )
    currency = next(
        p["quoteCurrency"]
        for p in schedule["products"]
        if p["product"] == "futures" and p["code"] == product
    )

    def save_row(**terms):
        c.call("profile", {"profile": "editor"})
        row = {
            "rowId": None,
            "expectedRevision": 0,
            "product": "futures",
            "productCode": product,
            "validFrom": "2020-01-01",
            "validTo": None,
            "status": "active",
            "currencyCode": currency,
            "decimalPlaces": 2,
            "rounding": "currency_minor_units_to_even_v1",
            **terms,
        }
        saved = c.call(
            "commissions/schedule/save", {"operationId": str(uuid4()), "row": row}
        )
        c.call("profile", {"profile": "trader"})
        return saved

    clearing = save_row(
        kind="clearing_commission",
        brokerId=broker["id"],
        brokerRevision=broker["revision"],
        basis="per_lot_per_side_v1",
        rate="0.415",
        dueRule="next_month_day_utc_v1",
        dueParameter=15,
    )
    save_row(
        kind="execution_commission",
        brokerId=executor["id"],
        brokerRevision=executor["revision"],
        basis="per_round_turn_open_v1",
        rate="1.1",
        dueRule="trade_date_utc_v1",
        dueParameter=None,
    )
    parties = {
        "legalEntityId": catalog["legalEntities"][0]["id"],
        "legalEntityRevision": catalog["legalEntities"][0]["revision"],
        "counterpartyId": party["id"],
        "counterpartyRevision": party["revision"],
    }
    brokers = {
        "clearingBrokerId": broker["id"],
        "clearingBrokerRevision": broker["revision"],
        "executingBrokerId": executor["id"],
        "executingBrokerRevision": executor["revision"],
        "positionEffect": "open",
    }
    body = {
        **context,
        **parties,
        **brokers,
        "operationId": str(uuid4()),
        "bookId": catalog["books"][0]["id"],
        "curve": contract["curve"],
        "contractId": contract["id"],
        "definitionRevisionId": contract["definitionRevisionId"],
        "lots": "-3",
        "executionPrice": "3",
    }

    def editor(trade, revision: int | None = None):
        return c.call(
            "futures/editor",
            {"context": context, "tradeId": trade, "revision": revision},
        )

    def fees(trade, revision: int | None = None):
        return {f["kind"]: f for f in editor(trade, revision)["state"]["commissions"]}

    first = c.call("futures/book", body)
    traded = date.fromisoformat(
        editor(first["tradeId"])["state"]["booking"]["tradeDate"]
    )
    next_month = (traded.replace(day=1) + timedelta(days=32)).replace(day=15)
    booked = fees(first["tradeId"])
    check(
        "a booking determines its clearing commission once, rounded to even: 0.415 x 3 = 1.245 -> 1.24 payable",
        (
            booked["clearing_commission"]["status"],
            booked["clearing_commission"]["exactAmount"],
            booked["clearing_commission"]["amount"],
            booked["clearing_commission"]["paymentDate"],
            booked["clearing_commission"]["row"]["id"],
        )
        == ("determined", "-1.245", "-1.24", next_month.isoformat(), clearing["id"]),
    )
    check(
        "an opening execution pays the round-turn execution commission on the trade date",
        (
            booked["execution_commission"]["status"],
            booked["execution_commission"]["amount"],
            booked["execution_commission"]["paymentDate"],
        )
        == ("determined", "-3.3", traded.isoformat()),
    )
    count = lambda trade: int(
        query(
            f"SELECT count(*) FROM settlement_data.execution_commission_determinations WHERE(catalog_id,trade_id)=('{manifest['catalogId']}','{trade}');"
        )
    )
    check(
        "a retried booking records no second determination",
        c.call("futures/book", body) == first and count(first["tradeId"]) == 2,
    )
    cash = query(f"""SELECT string_agg(i.currency_code||'|'||i.payment_date::text,',' ORDER BY i.payment_date) FROM settlement_data.execution_commission_determinations d
JOIN trading.cash_payment_memberships m ON(m.catalog_id,m.trade_id,m.binding_id)=(d.catalog_id,d.trade_id,d.cash_binding_id)
JOIN trading.cash_payment_instruments i ON(i.catalog_id,i.instrument_id)=(m.catalog_id,m.instrument_id) WHERE(d.catalog_id,d.trade_id)=('{manifest["catalogId"]}','{first["tradeId"]}');""")
    check(
        "each determined fee owns ordinary trade cash in its currency on its payment date",
        cash == f"{currency}|{traded.isoformat()},{currency}|{next_month.isoformat()}",
    )

    unstated = c.call(
        "futures/book", {**body, "operationId": str(uuid4()), "positionEffect": None}
    )
    check(
        "a round-turn row without a stated position effect leaves the execution commission unassessed, never zero",
        (
            fees(unstated["tradeId"])["execution_commission"]["status"],
            fees(unstated["tradeId"])["execution_commission"]["reason"],
            fees(unstated["tradeId"])["execution_commission"]["amount"],
        )
        == ("unassessed", "position_effect_missing", None),
    )
    direct = c.call(
        "futures/book",
        {
            **body,
            "operationId": str(uuid4()),
            "executingBrokerId": None,
            "executingBrokerRevision": None,
        },
    )
    check(
        "a trade without an executing broker has no execution commission",
        set(fees(direct["tradeId"])) == {"clearing_commission"},
    )
    closing = c.call(
        "futures/book", {**body, "operationId": str(uuid4()), "positionEffect": "close"}
    )
    check(
        "a closing execution's round-turn commission is a determined zero with no cash",
        (
            fees(closing["tradeId"])["execution_commission"]["amount"],
            fees(closing["tradeId"])["execution_commission"]["cash"],
        )
        == ("0", None),
    )

    notional_row = save_row(
        kind="clearing_commission",
        brokerId=notional_broker["id"],
        brokerRevision=notional_broker["revision"],
        basis="per_notional_v1",
        rate="0.0001",
        dueRule="trade_date_utc_v1",
        dueParameter=None,
    )
    by_notional = {
        **body,
        "clearingBrokerId": notional_broker["id"],
        "clearingBrokerRevision": notional_broker["revision"],
    }
    negative = c.call(
        "futures/book",
        {**by_notional, "operationId": str(uuid4()), "executionPrice": "-1"},
    )
    check(
        "a per-notional row with no positive notional still books the trade and leaves its fee unassessed, never zero",
        (
            fees(negative["tradeId"])["clearing_commission"]["status"],
            fees(negative["tradeId"])["clearing_commission"]["reason"],
            fees(negative["tradeId"])["clearing_commission"]["amount"],
        )
        == ("unassessed", "notional_unavailable", None),
    )
    positive = fees(
        c.call("futures/book", {**by_notional, "operationId": str(uuid4())})["tradeId"]
    )["clearing_commission"]
    check(
        "the same row determines the fee of an execution with a positive price",
        (positive["status"], positive["row"]["id"])
        == ("determined", notional_row["id"]),
    )

    uncovered = c.call(
        "futures/book",
        {
            **body,
            "operationId": str(uuid4()),
            "clearingBrokerId": executor["id"],
            "clearingBrokerRevision": executor["revision"],
        },
    )
    check(
        "a clearing broker without a covering row leaves its fee unassessed with its reason",
        (
            fees(uncovered["tradeId"])["clearing_commission"]["status"],
            fees(uncovered["tradeId"])["clearing_commission"]["reason"],
        )
        == ("unassessed", "no_schedule_row"),
    )
    determine = {
        "context": context,
        "tradeId": uncovered["tradeId"],
        "operationId": str(uuid4()),
    }
    still = c.call("futures/commissions/determine", determine)
    check(
        "determining again while still uncovered records nothing new",
        still["commissions"] == editor(uncovered["tradeId"])["state"]["commissions"]
        and count(uncovered["tradeId"]) == 2,
    )
    save_row(
        kind="clearing_commission",
        brokerId=executor["id"],
        brokerRevision=executor["revision"],
        basis="flat_per_execution_v1",
        rate="7.5",
        dueRule="trade_date_plus_days_utc_v1",
        dueParameter=30,
    )
    later = {**determine, "operationId": str(uuid4())}
    covered = c.call("futures/commissions/determine", later)
    check(
        "once covered, Determine commissions records the fee from the row now in force",
        {
            f["kind"]: (f["status"], f["amount"], f["paymentDate"])
            for f in covered["commissions"]
        }["clearing_commission"]
        == ("determined", "-7.5", (traded + timedelta(days=30)).isoformat()),
    )
    check(
        "a retried determination returns its first outcome",
        c.call("futures/commissions/determine", later) == covered,
    )
    save_row(
        kind="clearing_commission",
        brokerId=party["id"],
        brokerRevision=party["revision"],
        basis="flat_per_execution_v1",
        rate="1.2",
        dueRule="trade_date_utc_v1",
        dueParameter=None,
        validFrom="2035-01-01",
    )
    check(
        "it still does after the schedule gains a row",
        c.call("futures/commissions/determine", later) == covered,
    )

    amend = {
        **body,
        "operationId": str(uuid4()),
        "tradeId": first["tradeId"],
        "expectedRevision": 1,
        "effectiveAt": catalog["asOf"],
        "reason": "Synthetic lot correction",
        "amendmentConvention": "unprocessed_futures_booking_amendment_v1",
        "lots": "-2",
    }
    second = c.call("futures/amend", amend)
    revised = fees(first["tradeId"])
    check(
        "an amendment determines the new revision's fees: 0.415 x 2 = 0.83 and 1.1 x 2 = 2.2",
        second["revision"] == 2
        and (
            revised["clearing_commission"]["amount"],
            revised["execution_commission"]["amount"],
        )
        == ("-0.83", "-2.2"),
    )
    reversals = query(
        f"SELECT string_agg(amount::text||'|'||payment_date::text,',' ORDER BY amount) FROM settlement_data.execution_commission_determinations WHERE(catalog_id,trade_id,entry)=('{manifest['catalogId']}','{first['tradeId']}','reversal');"
    )
    check(
        "it reverses each prior fee at its original payment date",
        reversals == f"1.24|{next_month.isoformat()},3.3|{traded.isoformat()}",
    )
    check(
        "revision one keeps its own determined fees",
        fees(first["tradeId"], 1)["clearing_commission"]["amount"] == "-1.24",
    )

    book_b = catalog["books"][1]["id"]
    moved = c.call(
        "futures/amend",
        {**amend, "operationId": str(uuid4()), "expectedRevision": 2, "bookId": book_b},
    )
    by_book = dict(
        tuple(line.split("|"))
        for line in query(f"""SELECT m.book_id::text||'|'||trim_scale(sum(d.amount))::text FROM settlement_data.execution_commission_determinations d
JOIN trading.cash_payment_memberships m ON(m.catalog_id,m.trade_id,m.binding_id)=(d.catalog_id,d.trade_id,d.cash_binding_id)
WHERE(d.catalog_id,d.trade_id)=('{manifest["catalogId"]}','{first["tradeId"]}') GROUP BY m.book_id;""").splitlines()
    )
    check(
        "a book move reverses the fees in the book that carried them and charges the new book",
        moved["revision"] == 3
        and by_book == {catalog["books"][0]["id"]: "0", book_b: "-3.03"},
    )

    # A brokered amendment written without determining leaves the revision not yet determined, never empty; Determine then
    # determines it and reverses the earlier fees.
    token = query(
        "SET SESSION AUTHORIZATION preview_authenticator; SELECT security.issue_context("
        f"'https://preview.invalid','trader','human_interactive','{manifest['tenantId']}','{manifest['workspaceId']}',NULL,'preview_runtime',60);"
    )
    parties_json = json.dumps(parties).replace("'", "''")
    brokers_json = json.dumps(brokers).replace("'", "''")
    query(
        f"SET SESSION AUTHORIZATION preview_runtime; BEGIN; SELECT security.use_context('{token}'); "
        f"SELECT security.amend_futures_with_brokers('{manifest['catalogId']}','{uuid4()}','{first['tradeId']}',3,'{book_b}','{contract['definitionRevisionId']}',"
        f"'{contract['curve']}','{contract['id']}','{frame['at']}','{catalog['asOf']}',NULL,-4,3,'Synthetic raw amendment','contract_lot_execution_pnl_v2',"
        f"'unprocessed_futures_booking_amendment_v1',NULL,NULL,NULL,'{parties_json}'::jsonb,'{brokers_json}'::jsonb); COMMIT;"
    )
    check(
        "a revision nobody determined reads as not yet determined",
        {
            f["kind"]: f["status"]
            for f in editor(first["tradeId"])["state"]["commissions"]
        }
        == {
            "clearing_commission": "undetermined",
            "execution_commission": "undetermined",
        },
    )
    healed = {
        f["kind"]: f["amount"]
        for f in c.call(
            "futures/commissions/determine",
            {
                "context": context,
                "tradeId": first["tradeId"],
                "operationId": str(uuid4()),
            },
        )["commissions"]
    }
    live = query(f"""SELECT trim_scale(sum(amount))::text FROM settlement_data.execution_commission_determinations
WHERE(catalog_id,trade_id)=('{manifest["catalogId"]}','{first["tradeId"]}');""")
    check(
        "Determine commissions then determines it and reverses the earlier revision's fees, so one set of fees is live",
        healed == {"clearing_commission": "-1.66", "execution_commission": "-4.4"}
        and live == "-6.06",
    )

    # Equal currency codes on different exact reference revisions are not a denomination mapping.
    c.call("profile", {"profile": "editor"})
    reference_broker = counterparty("determination_reference_broker")
    c.call("profile", {"profile": "trader"})
    reference_trade = c.call(
        "futures/book",
        {
            **body,
            "operationId": str(uuid4()),
            "clearingBrokerId": reference_broker["id"],
            "clearingBrokerRevision": reference_broker["revision"],
            "executingBrokerId": None,
            "executingBrokerRevision": None,
        },
    )["tradeId"]
    check(
        "the exact-reference case starts with an uncovered execution",
        fees(reference_trade)["clearing_commission"]["reason"] == "no_schedule_row",
    )

    def native(profile: str, sql: str):
        token = query(
            "SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
            f"'https://preview.invalid','{profile}','human_interactive','{manifest['tenantId']}','{manifest['workspaceId']}',NULL,'preview_runtime',60);"
        )
        return query(
            f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{token}');{sql}COMMIT;"
        )

    rcat, rrev, successor = (
        manifest["referenceCatalogId"],
        manifest["referenceRevisionId"],
        str(uuid4()),
    )
    native(
        "editor",
        f"SELECT security.save_reference_display_edit('{rcat}','{rrev}','{rrev}','{successor}','currencies','{currency}',"
        '\'{"name":"Synthetic successor currency"}\'::jsonb);',
    )
    native(
        "approver",
        f"SELECT security.apply_reference_display('{rcat}','{rrev}','{successor}','{uuid4()}',0);",
    )
    terms = {
        "rowId": None,
        "expectedRevision": 0,
        "kind": "clearing_commission",
        "brokerId": reference_broker["id"],
        "brokerRevision": reference_broker["revision"],
        "product": "futures",
        "referenceCatalogId": rcat,
        "referenceRevisionId": successor,
        "productCode": product,
        "validFrom": "2020-01-01",
        "validTo": None,
        "status": "active",
        "basis": "per_notional_v1",
        "rate": "0.0001",
        "currencyCode": currency,
        "decimalPlaces": 2,
        "rounding": "currency_minor_units_to_even_v1",
        "dueRule": "trade_date_utc_v1",
        "dueParameter": None,
    }
    encoded = json.dumps(terms).replace("'", "''")
    native(
        "editor",
        f"SELECT security.save_execution_commission_row('{manifest['catalogId']}','{uuid4()}','{encoded}'::jsonb);",
    )
    observed = c.call(
        "futures/commissions/determine",
        {"context": context, "tradeId": reference_trade, "operationId": str(uuid4())},
    )["commissions"]
    check(
        "managed and native determination preserve the execution currency revision instead of borrowing the schedule revision",
        [(f["status"], f["reason"], f["amount"], f["cash"]) for f in observed]
        == [("unassessed", "notional_unavailable", None, None)],
    )
    check(
        "the execution retains its original reference version after the successor is published",
        query(
            f"SELECT reference_revision_id FROM trading.futures_revision_markets WHERE(catalog_id,trade_id,revision)=('{manifest['catalogId']}','{reference_trade}',1);"
        )
        == rrev,
    )

    check(
        "the runtime cannot write determinations directly",
        query(
            "SELECT has_table_privilege('preview_runtime','settlement_data.execution_commission_determinations','INSERT');"
        )
        == "f",
    )
    check(
        "determinations are immutable",
        query(f"""BEGIN;DO $$BEGIN UPDATE settlement_data.execution_commission_determinations SET amount=0 WHERE catalog_id='{manifest["catalogId"]}';
RAISE EXCEPTION 'expected immutable';EXCEPTION WHEN OTHERS THEN IF SQLERRM='expected immutable' THEN RAISE; END IF;END$$;ROLLBACK;""")
        is not None,
    )
    print(f"PASS commission determination: {passed} checks", flush=True)
