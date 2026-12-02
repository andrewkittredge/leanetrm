"""Commission lines in futures and option reads and the Blotter (D496).

A trade's line states, per currency, what of its commission cash is unpaid and what is paid, beside gross execution
P&L and never inside it or an option's value. A determined fee counts from the effective time of the revision that
recorded it, a payment from its paid time, both under the read's knowledge cutoff; an amendment's reversal nets with
the fee it reverses.
"""

from __future__ import annotations

from collections.abc import Callable
from decimal import Decimal
from fractions import Fraction
from typing import Any
from uuid import uuid4

from tools.preview_client import PreviewClient

TRADING = "trading_workspace_v1"
FUTURES = "contract_lot_execution_pnl_v2"
OPTION = "futures_option_premium_v1"


def _checker():
    passed = 0

    def check(name: str, condition: bool, actual=None):
        nonlocal passed
        assert condition, f"{name}: {actual}"
        passed += 1
        print(f"PASS commission value: {name}", flush=True)

    return check, lambda: passed


def _setup(c: PreviewClient, query: Callable[..., Any], prefix: str):
    """Brokers of this check's own, so its schedule rows share no key with rows another check saved in the same fixture.

    Args:
        c: Authenticated client that saves the counterparties as an editor.
        query: Runs SQL on the preview database to grant the editor permissions.
        prefix: Code and name prefix that keeps this check's parties distinct.

    Returns:
        A function that saves a counterparty for a code and returns the saved
            party.
    """
    for permission in ("ManageAgreements", "ReadTrades"):
        query(
            f"INSERT INTO security.role_permissions SELECT id,'{permission}' FROM security.roles WHERE code='market_data_editor' ON CONFLICT DO NOTHING;"
        )
    c.call("profile", {"profile": "editor"})

    def counterparty(code: str):
        return c.call(
            "parties/save",
            {
                "operationId": str(uuid4()),
                "kind": "counterparty",
                "id": None,
                "expectedRevision": None,
                "code": f"{prefix}_{code}",
                "name": f"Synthetic {prefix} {code}",
                "effectiveAt": "2020-01-01T00:00:00Z",
            },
        )

    return counterparty


def _save_row(c: PreviewClient, **row):
    c.call("profile", {"profile": "editor"})
    saved = c.call(
        "commissions/schedule/save",
        {
            "operationId": str(uuid4()),
            "row": {
                "rowId": None,
                "expectedRevision": 0,
                "validFrom": "2020-01-01",
                "validTo": None,
                "status": "active",
                "decimalPlaces": 2,
                "rounding": "currency_minor_units_to_even_v1",
                **row,
            },
        },
    )
    c.call("profile", {"profile": "trader"})
    return saved


def _broker_fields(
    clearing: dict[str, Any],
    executing: dict[str, Any] | None = None,
    effect: str | None = None,
):
    return {
        "clearingBrokerId": clearing["id"],
        "clearingBrokerRevision": clearing["revision"],
        "executingBrokerId": executing["id"] if executing else None,
        "executingBrokerRevision": executing["revision"] if executing else None,
        "positionEffect": effect,
    }


def run_checks(
    url: str,
    query: Callable[[str], Any],
    manifest: dict[str, Any],
    client: PreviewClient | None = None,
):
    """Futures on the standard example.

    Covers booking, a payment, an amendment read at two dates, Determine commissions read under two knowledge cutoffs,
    the Blotter's totals and gross execution P&L.

    Args:
        url: Loopback origin of the preview API.
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview fixture manifest with the catalog and reference ids.
        client: Existing client to reuse; a new one is opened on `url` if None.
    """
    check, passed = _checker()
    c = client or PreviewClient(url)
    c.bootstrap()
    c.call("profile", {"profile": "trader"})
    frames = sorted(c.call("workspace")["frames"], key=lambda f: f["at"])
    later = next(f for f in frames if f["at"].startswith("2020-12-18"))
    first = max((f for f in frames if f["at"] < later["at"]), key=lambda f: f["at"])
    counterparty = _setup(c, query, "value")
    clearing, executing, uncovered = (
        counterparty("clearing_broker"),
        counterparty("executing_broker"),
        counterparty("uncovered_broker"),
    )
    c.call("profile", {"profile": "trader"})
    context = lambda frame: {
        "snapshotId": frame["id"],
        "convention": FUTURES,
        "knowledgeMode": "current",
    }
    catalog = c.call("futures/catalog", context(first))
    later_contracts = {
        k["id"] for k in c.call("futures/catalog", context(later))["contracts"]
    }
    contract = next(k for k in catalog["contracts"] if k["id"] in later_contracts)
    product = query(
        f"SELECT s.product_code FROM ref_data.futures_series s JOIN market_data.contracts k ON(k.reference_catalog_id,k.reference_revision_id,k.futures_series_code)=(s.catalog_id,s.revision_id,s.code) WHERE(k.catalog_id,k.id)=('{manifest['catalogId']}','{contract['id']}') LIMIT 1;"
    )
    schedule = c.call("commissions/schedule", {"context": context(first)})
    currency = next(
        p["quoteCurrency"]
        for p in schedule["products"]
        if p["product"] == "futures" and p["code"] == product
    )
    futures_row = {
        "product": "futures",
        "productCode": product,
        "currencyCode": currency,
    }
    _save_row(
        c,
        **futures_row,
        kind="clearing_commission",
        brokerId=clearing["id"],
        brokerRevision=clearing["revision"],
        basis="per_lot_per_side_v1",
        rate="0.415",
        dueRule="next_month_day_utc_v1",
        dueParameter=15,
    )
    _save_row(
        c,
        **futures_row,
        kind="execution_commission",
        brokerId=executing["id"],
        brokerRevision=executing["revision"],
        basis="per_round_turn_open_v1",
        rate="1.1",
        dueRule="trade_date_utc_v1",
        dueParameter=None,
    )
    book = catalog["books"][0]["id"]
    parties = {
        "legalEntityId": catalog["legalEntities"][0]["id"],
        "legalEntityRevision": catalog["legalEntities"][0]["revision"],
        "counterpartyId": catalog["counterparties"][0]["id"],
        "counterpartyRevision": catalog["counterparties"][0]["revision"],
    }
    body = {
        **context(first),
        **parties,
        **_broker_fields(clearing, executing, "open"),
        "operationId": str(uuid4()),
        "bookId": book,
        "curve": contract["curve"],
        "contractId": contract["id"],
        "definitionRevisionId": contract["definitionRevisionId"],
        "lots": "-3",
        "executionPrice": "3",
    }

    def blotter(frame: dict[str, Any], knowledge: dict[str, str] | None = None):
        view = {
            "mode": "trades",
            "bookIds": [book],
            "portfolioIds": [],
            "groupBy": [],
            "measures": [],
            "pivotConvention": None,
        }
        at = {
            "snapshotId": frame["id"],
            "convention": TRADING,
            **(knowledge or {"knowledgeMode": "current"}),
        }
        return c.call(
            "trading/workspace",
            {
                "context": at,
                "view": view,
                "bookingCatalog": "directory",
                "summaries": [],
            },
            timeout=120,
        )

    def row(read: dict[str, Any], trade):
        return next(r for r in read["blotter"]["holdings"] if r["tradeId"] == trade)

    def line(read, trade):
        found = row(read, trade)["commissions"]
        return found["complete"], [
            (a["currency"], a["unpaid"], a["paid"]) for a in found["amounts"]
        ]

    def total(read: dict[str, Any]):
        mine = [
            t
            for t in read["blotter"]["commissions"]["currencies"]
            if t["currencyReference"]["code"] == currency
        ]
        return (
            (Fraction(mine[0]["unpaid"]), Fraction(mine[0]["paid"]), mine[0]["trades"])
            if mine
            else (Fraction(0), Fraction(0), 0)
        )

    before = blotter(first)
    booked = c.call("futures/book", body)
    trade = booked["tradeId"]
    read = blotter(first)
    label = row(read, trade)["commissions"]["amounts"][0]["currency"]
    # 0.415 x 3 = 1.245 rounds to even 1.24; the opening round turn is 1.1 x 3 = 3.3.
    check(
        "a booking's commissions read as one unpaid line in their currency: -1.24 - 3.3 = -4.54",
        line(read, trade) == (True, [(label, "-4.54", "0")]),
        line(read, trade),
    )
    held = row(read, trade)
    gross = (
        (Fraction(held["mark"]) - Fraction(held["executionPrice"]))
        * Fraction(held["quoteMultiplier"])
        * Fraction(held["quantity"])
    )
    check(
        "execution P&L stays gross: (mark - price) x quote multiplier x quantity, with no commission in it",
        Fraction(held["executionPnl"]) == gross,
        (held["executionPnl"], gross),
    )
    added = tuple(a - b for a, b in zip(total(read), total(before)))
    check(
        "the Blotter's commission total in that currency grows by the trade's line, and counts it once",
        added == (Fraction("-4.54"), 0, 1)
        and read["blotter"]["commissions"]["incompleteTrades"]
        == before["blotter"]["commissions"]["incompleteTrades"],
        added,
    )

    fees = {
        f["kind"]: f
        for f in c.call(
            "futures/editor",
            {"context": context(first), "tradeId": trade, "revision": None},
        )["state"]["commissions"]
    }
    # Known nonzero fees are not zero merely because one required native cash header is inaccessible.
    # Hide their headers, not their determinations: the state still certifies both original amounts and cash bindings.
    assert all(Fraction(f["amount"]) < 0 and f["cash"] for f in fees.values()), fees
    bindings = ",".join("'" + f["cash"] + "'::uuid" for f in fees.values())
    instruments = query(
        f"SELECT string_agg(quote_literal(instrument_id::text)||'::uuid',',') FROM trading.cash_payment_memberships "
        f"WHERE(catalog_id,trade_id)=('{manifest['catalogId']}','{trade}') AND binding_id=ANY(ARRAY[{bindings}]);"
    )
    assert instruments
    query(
        "CREATE POLICY synthetic_commission_cash_header_hidden ON trading.cash_payment_instruments "
        f"AS RESTRICTIVE FOR SELECT TO openetrm_runtime USING(instrument_id<>ALL(ARRAY[{instruments}]));"
    )
    try:
        visible = c.call(
            "futures/editor",
            {"context": context(first), "tradeId": trade, "revision": None},
        )["state"]["commissions"]
        check(
            "inaccessible cash headers do not erase the known nonzero determinations",
            {(f["kind"], f["amount"], f["cash"]) for f in visible}
            == {(f["kind"], f["amount"], f["cash"]) for f in fees.values()},
            visible,
        )
        refused = c.call("futures/holdings", context(first), expected=422)
        check(
            "a commission line refuses an inaccessible required cash header instead of reporting complete zero",
            refused["code"] == "commission_line",
            refused,
        )
    finally:
        query(
            "DROP POLICY synthetic_commission_cash_header_hidden ON trading.cash_payment_instruments;"
        )
    execution_payment = {
        "snapshotId": first["id"],
        "knowledgeMode": "current",
        "operationId": str(uuid4()),
        "allocationId": str(uuid4()),
        "tradeId": trade,
        "bindingId": fees["execution_commission"]["cash"],
        "expectedRevision": 0,
        "paidAt": first["at"].replace("+00:00", "Z"),
        "amount": "-3.3",
        "policy": "explicit_paid_cash_nominal_due_v1",
    }
    c.call("cash-payments/record", execution_payment)
    check(
        "a recorded payment moves the execution commission from unpaid to paid",
        line(blotter(first), trade) == (True, [(label, "-1.24", "-3.3")]),
        line(blotter(first), trade),
    )

    c.call(
        "futures/amend",
        {
            **body,
            **context(later),
            "operationId": str(uuid4()),
            "tradeId": trade,
            "expectedRevision": 1,
            "effectiveAt": c.call("futures/catalog", context(later))["asOf"],
            "reason": "Synthetic lot correction",
            "amendmentConvention": "unprocessed_futures_booking_amendment_v1",
            "lots": "-2",
        },
    )
    # The live fees are 0.415 x 2 = 0.83 and 1.1 x 2 = 2.2. The paid -3.3 was reversed by +3.3, a receivable: unpaid is
    # -0.83 - 2.2 + 3.3 = 0.27 and paid stays -3.3, so the line still nets to the live fee of -3.03.
    check(
        "after an amendment the line nets each reversal with the fee it reverses, from the amendment's effective time",
        line(blotter(later), trade) == (True, [(label, "0.27", "-3.3")]),
        line(blotter(later), trade),
    )
    check(
        "a read at the earlier date still sees the booked fees, which the amendment had not yet replaced",
        line(blotter(first), trade) == (True, [(label, "-1.24", "-3.3")]),
        line(blotter(first), trade),
    )
    r = row(blotter(later), trade)
    check(
        "execution P&L at the later date stays gross",
        Fraction(r["executionPnl"])
        == (Fraction(r["mark"]) - Fraction(r["executionPrice"]))
        * Fraction(r["quoteMultiplier"])
        * Fraction(r["quantity"]),
    )

    pending = c.call(
        "futures/book",
        {
            **body,
            **context(later),
            **_broker_fields(uncovered),
            "operationId": str(uuid4()),
        },
    )["tradeId"]
    # A row saved after the booking covers the trade only once Determine commissions runs.
    _save_row(
        c,
        **futures_row,
        kind="clearing_commission",
        brokerId=uncovered["id"],
        brokerRevision=uncovered["revision"],
        basis="flat_per_execution_v1",
        rate="7.5",
        dueRule="trade_date_plus_days_utc_v1",
        dueParameter=30,
    )
    known = blotter(later)
    check(
        "a fee no row covered at booking leaves the line incomplete and states no amount, never zero",
        line(known, pending) == (False, [])
        and row(known, pending)["commissions"]["kinds"]
        == [
            {
                "kind": "clearing_commission",
                "status": "unassessed",
                "reason": "no_schedule_row",
            }
        ],
        row(known, pending)["commissions"],
    )
    # Retained contexts resolve in the session that read them, so this one is read again before any profile changes.
    retained = {
        "knowledgeMode": "retained",
        "contextId": known["catalog"]["context"]["contextId"],
    }
    c.call(
        "futures/commissions/determine",
        {"context": context(later), "tradeId": pending, "operationId": str(uuid4())},
    )
    check(
        "once Determine commissions determines it, the line is complete",
        line(blotter(later), pending) == (True, [(label, "-7.5", "0")]),
        line(blotter(later), pending),
    )
    check(
        "a read whose knowledge cutoff precedes the determination still sees it incomplete",
        line(blotter(later, retained), pending) == (False, []),
        line(blotter(later, retained), pending),
    )
    # The booked clearing fee of -1.24, already reversed, is paid at the later date: its reversal is left as a receivable.
    c.call(
        "cash-payments/record",
        {
            "snapshotId": later["id"],
            "knowledgeMode": "current",
            "operationId": str(uuid4()),
            "allocationId": str(uuid4()),
            "tradeId": trade,
            "bindingId": fees["clearing_commission"]["cash"],
            "expectedRevision": 0,
            "paidAt": later["at"].replace("+00:00", "Z"),
            "amount": "-1.24",
            "policy": "explicit_paid_cash_nominal_due_v1",
        },
    )
    # Unpaid 1.24 + 3.3 - 0.83 - 2.2 = 1.51 and paid -1.24 - 3.3 = -4.54: still the live fee of -3.03.
    check(
        "a payment counts from its paid time: paid at the later date, it moves that fee to paid there",
        line(blotter(later), trade) == (True, [(label, "1.51", "-4.54")]),
        line(blotter(later), trade),
    )
    check(
        "a read at an earlier date than the payment does not count it",
        line(blotter(first), trade) == (True, [(label, "-1.24", "-3.3")]),
        line(blotter(first), trade),
    )
    check(
        "a read whose knowledge cutoff precedes the payment does not count it",
        line(blotter(later, retained), trade) == (True, [(label, "0.27", "-3.3")]),
        line(blotter(later, retained), trade),
    )
    position = c.call("futures/holdings", context(later))
    check(
        "the futures holdings read states the same line on its holding",
        next(h for h in position["holdings"] if h["tradeId"] == pending)["commissions"]
        == row(blotter(later), pending)["commissions"],
    )
    # One existing allocation is revised, never appended as a second payment: another 0.20 paid leaves another 0.20 receivable.
    c.call(
        "cash-payments/record",
        {
            **execution_payment,
            "snapshotId": later["id"],
            "operationId": str(uuid4()),
            "expectedRevision": 1,
            "amount": "-3.5",
        },
    )
    check(
        "a payment correction changes paid and unpaid oppositely while retaining the net live fee",
        line(blotter(later), trade) == (True, [(label, "1.71", "-4.74")]),
        line(blotter(later), trade),
    )
    check(
        "a payment correction cannot enter an earlier pinned knowledge cutoff",
        line(blotter(later, retained), trade) == (True, [(label, "0.27", "-3.3")]),
        line(blotter(later, retained), trade),
    )
    print(f"PASS commission value: {passed()} futures checks", flush=True)


def run_option_checks(url: str, query: Callable[[str], Any], manifest):
    """Futures options on the exchange example.

    The option row states the trade's line, its premium row none, and a commission changes neither row's value.

    Args:
        url: Loopback origin of the preview API.
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview fixture manifest passed to the ledger upgrade check.
    """
    check, passed = _checker()
    base = PreviewClient(url)
    base.bootstrap()
    c = PreviewClient(url, "exchange")
    c.opener = base.opener
    c.bootstrap()
    c.call("profile", {"profile": "trader"})
    counterparty = _setup(c, query, "option_value")
    covered, uncovered = (
        counterparty("clearing_broker"),
        counterparty("uncovered_broker"),
    )
    c.call("profile", {"profile": "trader"})
    # Earlier checks record further snapshots on this day; book at the first of its closes that lists option series.
    listed = []
    for frame in sorted(
        (f for f in c.call("workspace")["frames"] if f["at"].startswith("2026-10-16")),
        key=lambda f: f["at"],
    ):
        context = {
            "snapshotId": frame["id"],
            "convention": OPTION,
            "knowledgeMode": "current",
        }
        catalog = c.call("options/catalog", context)
        listed.append((frame["at"], len(catalog["options"])))
        calls = [o for o in catalog["options"] if o["right"] == "call"]
        if calls:
            break
    assert calls, f"no close on 2026-10-16 lists an option call: {listed}"
    option = calls[0]
    schedule = c.call(
        "commissions/schedule", {"context": {**context, "convention": FUTURES}}
    )
    # An option product has no quote currency of its own; this row charges in US dollars, the options' premium currency.
    currency = next(
        cur["code"] for cur in schedule["currencies"] if cur["displayCode"] == "USD"
    )
    _save_row(
        c,
        product="futures_option",
        productCode=option["product"],
        currencyCode=currency,
        kind="clearing_commission",
        brokerId=covered["id"],
        brokerRevision=covered["revision"],
        basis="per_lot_per_side_v1",
        rate="0.5",
        dueRule="trade_date_utc_v1",
        dueParameter=None,
    )
    book = catalog["books"][0]["id"]
    parties = {
        "legalEntityId": catalog["legalEntities"][0]["id"],
        "legalEntityRevision": catalog["legalEntities"][0]["revision"],
        "counterpartyId": catalog["counterparties"][0]["id"],
        "counterpartyRevision": catalog["counterparties"][0]["revision"],
    }

    premium = format(
        Decimal(option["premiumTick"]) * 125, "f"
    )  # on the product's own premium tick

    def book_option(broker):
        return c.call(
            "options/book",
            {
                "operationId": str(uuid4()),
                **context,
                "bookId": book,
                "series": option["series"],
                "definitionRevisionId": option["definitionRevisionId"],
                "side": "buy",
                "lots": "2",
                "premium": premium,
                "premiumPaymentDate": "2026-10-19",
                "premiumStyle": "premium_paid_up_front",
                **parties,
                **_broker_fields(broker),
            },
        )

    charged, free = book_option(covered), book_option(uncovered)
    held = c.call(
        "options/holding", {"context": context, "tradeId": charged["tradeId"]}
    )
    check(
        "the option holding states its revision's commissions as the futures editor does: 0.5 x 2 lots = 1 payable",
        [(f["kind"], f["status"], f["amount"]) for f in held["commissions"]]
        == [("clearing_commission", "determined", "-1")],
        held["commissions"],
    )
    view = {
        "mode": "trades",
        "bookIds": [book],
        "portfolioIds": [],
        "groupBy": [],
        "measures": [],
        "pivotConvention": None,
    }
    read = c.call(
        "trading/blotter",
        {"context": {**context, "convention": TRADING}, "view": view},
        timeout=300,
    )
    rows = read["holdings"]
    of = lambda booked, binding: next(
        r
        for r in rows
        if r["tradeId"] == booked["tradeId"] and r["bindingId"] == booked[binding]
    )
    line = of(charged, "optionInstrumentId")["commissions"]
    check(
        "the option row states the trade's commission line",
        (line["complete"], [(a["unpaid"], a["paid"]) for a in line["amounts"]])
        == (True, [("-1", "0")]),
        line,
    )
    check(
        "the premium row states no commission line",
        "commissions" not in of(charged, "premiumInstrumentId"),
    )
    lines = [r["commissions"] for r in rows if "commissions" in r]
    totals = read["commissions"]
    expected = {}
    for each in lines:
        for a in each["amounts"]:
            key = (
                a["currencyReference"]["code"],
                a["currencyReference"]["revision"]["revisionId"],
            )
            unpaid, paid, trades = expected.get(key, (Fraction(0), Fraction(0), 0))
            expected[key] = (
                unpaid + Fraction(a["unpaid"]),
                paid + Fraction(a["paid"]),
                trades + 1,
            )
    check(
        "the Blotter totals add every futures and option line per currency, each trade once, and count incomplete ones",
        {
            (
                t["currencyReference"]["code"],
                t["currencyReference"]["revision"]["revisionId"],
            ): (Fraction(t["unpaid"]), Fraction(t["paid"]), t["trades"])
            for t in totals["currencies"]
        }
        == expected
        and totals["incompleteTrades"] == sum(not each["complete"] for each in lines)
        and len(lines) == len({r["tradeId"] for r in rows if "commissions" in r}),
        totals,
    )
    check(
        "an uncovered fee leaves the option's line incomplete",
        of(free, "optionInstrumentId")["commissions"]["complete"] is False
        and of(free, "optionInstrumentId")["commissions"]["amounts"] == [],
    )
    check(
        "a commission enters neither the option's value nor its premium's: both equal an identical trade without one",
        all(
            Decimal(of(charged, b)["presentValue"])
            == Decimal(of(free, b)["presentValue"])
            for b in ("optionInstrumentId", "premiumInstrumentId")
        ),
        [
            (of(charged, b)["presentValue"], of(free, b)["presentValue"])
            for b in ("optionInstrumentId", "premiumInstrumentId")
        ],
    )
    # The charged option's fee is paid at the close, and both trades' premiums are paid then too. The trading P&L report states
    # the fee apart: its economic P&L and period cash are the uncharged twin's, and only the commissions figure differs.
    owed = format(-Decimal(premium) * Decimal(option["multiplier"]) * 2, "f")
    for booked in (charged, free):
        c.call(
            "cash-payments/record",
            {
                "snapshotId": frame["id"],
                "knowledgeMode": "current",
                "operationId": str(uuid4()),
                "allocationId": str(uuid4()),
                "tradeId": booked["tradeId"],
                "bindingId": booked["premiumInstrumentId"],
                "expectedRevision": 0,
                "paidAt": frame["at"].replace("+00:00", "Z"),
                "amount": owed,
                "policy": "explicit_paid_cash_nominal_due_v1",
            },
        )
    c.call(
        "cash-payments/record",
        {
            "snapshotId": frame["id"],
            "knowledgeMode": "current",
            "operationId": str(uuid4()),
            "allocationId": str(uuid4()),
            "tradeId": charged["tradeId"],
            "bindingId": held["commissions"][0]["cash"],
            "expectedRevision": 0,
            "paidAt": frame["at"].replace("+00:00", "Z"),
            "amount": "-1",
            "policy": "explicit_paid_cash_nominal_due_v1",
        },
    )
    from tools.check_recorded_cash import working_frame_at

    c.call("profile", {"profile": "risk"})
    policies = c.call("portfolio/pnl/policies")
    (clock,) = [k for k in policies["clocks"] if k["ianaZone"] == "America/New_York"]
    earlier = working_frame_at(c.call("workspace"), "2026-10-13T16:00:00Z")
    cutoff = c.call("options/catalog", context)["context"]["knownAt"]
    endpoint = lambda f: {
        "snapshotId": f["id"],
        "convention": TRADING,
        "knowledgeMode": "at",
    }

    def pnl(trade):
        return c.call(
            "portfolio/pnl/run",
            {
                "opening": endpoint(earlier),
                "closing": endpoint(frame),
                "knownAt": cutoff,
                "bookIds": [book],
                "portfolioIds": [],
                "tradeIds": [trade],
                "accountingPolicy": policies["accounting"],
                "attributionPolicy": policies["attribution"],
                "factorPolicy": policies["factors"],
                "factorBump": policies["factorBump"]["offered"],
                "time": {
                    "mode": "one_calendar_day_model_decay_v1",
                    "policy": policies["clockPolicy"],
                    "clock": clock,
                },
            },
            timeout=300,
        )["report"]

    with_fee, without = pnl(charged["tradeId"]), pnl(free["tradeId"])
    totals = lambda report: report["totals"][0]["values"]
    fee_rows = [
        p
        for p in with_fee["positions"]
        if p["position"]["bindingId"] == held["commissions"][0]["cash"]
    ]
    check(
        "a paid commission is stated apart in the trading P&L report and changes no economic P&L or period cash",
        Fraction(totals(with_fee)["commissions"]["amount"]) == -1
        and Fraction(totals(without)["commissions"]["amount"]) == 0
        and Fraction(totals(without)["cash"]["amount"]) == Fraction(owed)
        and all(
            Fraction(totals(with_fee)[k]["amount"])
            == Fraction(totals(without)[k]["amount"])
            for k in ("economicPnl", "cash", "priorCash")
        )
        and len(fee_rows) == 1
        and fee_rows[0]["state"] == "cash_only"
        and Fraction(fee_rows[0]["values"]["economicPnl"]["amount"]) == 0,
        (totals(with_fee), totals(without), fee_rows),
    )
    from tools.check_commission_cash_ledger_upgrade import (
        run_checks as check_ledger_upgrade,
    )

    source = c.call("options/catalog", context)["context"]
    check_ledger_upgrade(
        query,
        manifest,
        source,
        frame["at"],
        book,
        charged["tradeId"],
        held["commissions"][0]["cash"],
        charged["premiumInstrumentId"],
    )
    print(f"PASS commission value: {passed()} option checks", flush=True)
