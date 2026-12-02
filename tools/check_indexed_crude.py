"""Indexed crude booking and cash checks in the runner's owned synthetic database."""

import json
from collections.abc import Callable
from contextlib import contextmanager
from decimal import Decimal
from fractions import Fraction
from typing import Any
from uuid import uuid4

from tools.preview_client import PreviewClient, initial_frame
from tools.preview_fixture import trade_booking
from tools.synthetic_side_calendars import side_calendar_policy


@contextmanager
def browser_prices(query: Callable[..., Any]):
    """Publish only the fixed synthetic assessment used by this owned browser run.

    Args:
        query: Runs SQL on the preview database; records each published
            correction.

    Yields:
        The loopback URL that publishes a correction of 74 or 72 when POSTed.
    """
    from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
    from threading import Thread

    from tools.crude_fixture import CAT, REVISION

    token = uuid4().hex

    class Handler(BaseHTTPRequestHandler):
        def log_message(self, *args):
            pass

        def do_POST(self):
            if self.path != "/" + token or self.headers.get("Content-Length") != "2":
                self.send_error(400)
                return
            value = self.rfile.read(2).decode()
            if value not in ("74", "72"):
                self.send_error(400)
                return
            try:
                query(f"""INSERT INTO market_data.observations SELECT catalog_id,gen_random_uuid(),definition_revision_id,series_id,reference_catalog_id,reference_revision_id,
                 source_code,source_event_id,'browser_{uuid4().hex}',role,'final',observed_at,clock_timestamp(),{value},id
                 FROM market_data.observations o WHERE(catalog_id,definition_revision_id,series_id)=('{CAT}','{REVISION}','90000000-0000-0000-0000-000000000052')
                 AND NOT EXISTS(SELECT 1 FROM market_data.observations n WHERE(n.catalog_id,n.corrects_id)=(o.catalog_id,o.id));""")
                self.send_response(204)
                self.end_headers()
            except Exception:  # noqa: BLE001 - the harness records any failure and reports it
                self.send_error(500)

    server = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
    thread = Thread(target=server.serve_forever, daemon=True)
    thread.start()
    try:
        yield f"http://127.0.0.1:{server.server_port}/{token}"
    finally:
        server.shutdown()
        server.server_close()
        thread.join(timeout=5)


def run_checks(
    url: str,
    query: Callable[[str], Any],
    manifest: dict[str, Any],
    *,
    run_worker: Callable[..., Any],
    run_browser: Callable[[Any], Any] | None = None,
    run_assistant: Callable[[Any], Any] | None = None,
):
    """Checks indexed crude booking, determinations, payments and allocations.

    Args:
        url: Base URL of the preview API.
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview manifest with the tenant and workspace ids.
        run_worker: Runs the risk worker once to process queued jobs.
        run_browser: Runs the browser checks with the price-publishing URL, or
            None to skip them.
        run_assistant: Runs the assistant checks on the booking body, or None to
            skip them.

    Returns:
        The booking receipt of the indexed crude trade.
    """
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
    assignment = catalog["assignments"][0]

    def source(name: str):
        row = next(s for s in catalog["assessment"]["sources"] if s["curve"] == name)
        return {k: row[k] for k in ("curve", "contractId", "seriesId")}

    actual, forecast = (
        source("synthetic_crude_assessment"),
        source("synthetic_crude_forecast"),
    )
    clock = next(
        s["reference"]
        for s in catalog["assessment"]["clocks"]
        if s["reference"]["code"] == "test_utc"
    )
    calendar = {"revision": clock["revision"], "code": "test_utc_every_day"}
    body = dict(
        **context,
        **trade_booking(),
        operationId=str(uuid4()),
        bookId=catalog["books"][1]["id"],
        definitionRevisionId=assignment["definitionRevisionId"],
        assignmentCode=assignment["code"],
        profile="physical_crude_monthly_assessment_v1",
        quantityBasis="standard_volume_total",
        tolerance="0",
        discounting=False,
        deliveryFrom="2021-01-01T00:00:00Z",
        deliveryTo="2021-02-01T00:00:00Z",
        paymentAt="2021-02-05T00:00:00Z",
        quantity="1000",
        direction="receive",
        considerationDirection="pay",
        fixedPrice=None,
        handlingFee=None,
        handlingFeeDirection=None,
        deliveryCalendarPolicy=side_calendar_policy(
            calendar, delivery=True, observation=False, payment=False
        ),
        considerationCalendarPolicy=side_calendar_policy(
            calendar, delivery=True, observation=True, payment=True
        ),
        assessment={
            "pricingMonth": "2021-01-01",
            "publicationClock": clock,
            "publicationTime": "12:00",
            "assessment": actual,
            "forecasts": [
                {"day": f"2021-01-{day:02d}", "source": forecast}
                for day in range(1, 32)
            ],
            "differential": "2",
            "provisionalPrice": "75",
            "provisionalDueAt": "2021-02-02T00:00:00Z",
        },
    )
    dates = c.call(
        "crude/assessment/dates",
        {
            "context": context,
            "definitionRevisionId": body["definitionRevisionId"],
            "pricingMonth": "2021-01-01",
            "publicationClock": clock,
            "publicationTime": "12:00",
            "calendarPolicy": body["considerationCalendarPolicy"],
        },
    )
    assert [d["day"] for d in dates["observations"]] == [
        f"2021-01-{day:02d}" for day in range(1, 32)
    ]
    assert all(
        d["fixingAt"].startswith(d["day"] + "T12:00:00") for d in dates["observations"]
    )
    # The independent forecast is 80, so cash is -82,000 and the physical mark is 80,000.
    value = c.call("crude/preview", body)
    assert Decimal(value["presentValue"]) == -2000, value
    booked = c.call("crude/book", body)
    assert c.call("crude/book", body) == booked
    assert (
        c.call("crude/editor", {"context": context, "tradeId": booked["tradeId"]})[
            "terms"
        ]["assessment"]
        == body["assessment"]
    )
    assert (
        query(
            f"SELECT count(*) FROM trading.crude_assessment_sides a JOIN trading.crude_memberships m ON(m.catalog_id,m.side_id)=(a.catalog_id,a.side_id) WHERE m.instrument_id='{booked['instrumentId']}'"
        )
        == "1"
    )
    shared = {**context, "convention": "trading_workspace_v1"}
    exact = {
        "context": shared,
        "tradeId": booked["tradeId"],
        "bindingId": booked["instrumentId"],
        "revision": 1,
        "instrumentType": "physical_crude",
    }
    position = c.call("trading/position", exact)
    holding = position["holding"]
    assert holding["fixedPrice"] is None and Fraction(holding["presentValue"]) == -2000
    assert set(holding["projectionCurves"]) == {
        "synthetic_crude_forward",
        "synthetic_crude_forecast",
    }
    retained = {
        **shared,
        "knowledgeMode": "retained",
        "contextId": position["context"]["contextId"],
    }
    c.call("profile", {"profile": "risk"})
    c.select_inputs(position["context"])
    risk = c.call(
        "portfolio/risk/catalog",
        {"context": retained, "bookIds": [body["bookId"]], "portfolioIds": []},
    )
    bumps = [
        {
            "factor": next(f["factor"] for f in risk["factors"] if name in f["curves"]),
            "size": "1",
            "convention": risk["bumpConvention"],
        }
        for name in ("synthetic_crude_forward", "synthetic_crude_forecast")
    ]
    request = {
        "context": retained,
        "bookIds": [body["bookId"]],
        "portfolioIds": [],
        "bumps": bumps,
        "convention": risk["convention"],
        "numericalPolicy": risk["numericalPolicy"],
        "pricingPolicy": risk["pricingPolicy"],
        "stress": [],
    }
    report = c.call("portfolio/risk", request)
    for factor, delta in zip(report["factors"], (1000, -1000)):
        position = next(
            p for p in factor["positions"] if p["tradeId"] == booked["tradeId"]
        )
        assert {
            k: Fraction(position["values"][k])
            for k in ("base", "up", "down", "delta", "gamma")
        } == {
            "base": -2000,
            "up": -2000 + delta,
            "down": -2000 - delta,
            "delta": delta,
            "gamma": 0,
        }
    job = c.call("portfolio/risk/jobs", {"requestId": str(uuid4()), "request": request})
    run_worker()
    completed = c.call("portfolio/risk/jobs/" + job["id"])
    assert completed["state"] == "completed", completed
    assert completed["result"]["factors"] == report["factors"]
    check_delivery_masters(url, query, manifest, context, body)
    cash = PreviewClient(url)
    cash.bootstrap()
    cash.call("profile", {"profile": "trader"})
    operating = {
        "convention": "facility_business_date_end_utc_v1",
        "effectiveOn": "2021-01-31",
        "knowledgeMode": "current",
        "retained": None,
    }
    state = cash.call(
        "crude/indexed/read", {"context": operating, "tradeId": booked["tradeId"]}
    )
    assert (
        state["cash"]["payable"] == "0" and state["physical"]["remaining"] == "1000"
    ), state

    def read(day: str = "2021-02-01", target=None):
        return cash.call(
            "crude/indexed/read",
            {
                "context": {**operating, "effectiveOn": day},
                "tradeId": target or booked["tradeId"],
            },
        )

    def command(
        kind: str,
        day: str,
        key: dict[str, str | None] | int | str,
        *,
        target=None,
        **fields,
    ):
        current = read(day, target)
        request = dict(
            context={**operating, "effectiveOn": day},
            tradeId=target or booked["tradeId"],
            expectedRevision=1,
            expectedVersion=current["state"]["version"],
            operationId=str(uuid4()),
            businessKey=key,
            profile="crude_indexed_receipt_cash_v1",
            effectiveAt=day + "T15:00:00Z",
            evidence="Synthetic independent cash check",
            **fields,
        )
        request["effectiveAt"] = cash.call(
            "time/inspect", {"localTime": day + "T15:00:00", "timeZone": "UTC"}
        )["candidates"][0]["instant"]
        preview = cash.call("crude/indexed/" + kind + "/preview", request)
        accepted = {**request, "previewHash": preview["previewHash"]}
        result = cash.call("crude/indexed/" + kind, accepted)
        assert cash.call("crude/indexed/" + kind, accepted) == result, (
            "An exact retry must return its first outcome"
        )
        return result, accepted

    receipt, receipt_request = command(
        "receipt",
        "2021-01-15",
        "synthetic_receipt",
        quantity="1000",
        titleTransferred=True,
    )
    provisional, provisional_request = command(
        "determination",
        "2021-01-15",
        "synthetic_provisional",
        receiptId=receipt["eventId"],
        stage="provisional",
        dueAt="2021-02-02T00:00:00Z",
    )
    assert Decimal(provisional["calculation"]["data"]["contribution"]) == -75000
    document, _ = command(
        "document",
        "2021-01-15",
        "synthetic_provisional_invoice",
        determinationIds=[provisional["eventId"]],
        adjusts=[],
    )
    command(
        "payment",
        "2021-01-16",
        "synthetic_partial_payment",
        determinationId=provisional["eventId"],
        amount="-60000",
    )
    assert read()["cash"]["payable"] == "-15000"
    from tools.crude_fixture import CAT, REVISION

    observation_ids = [str(uuid4()) for _ in range(31)]
    query(
        "BEGIN;"
        + "".join(
            f"""INSERT INTO market_data.observations SELECT catalog_id,'{oid}',revision_id,id,reference_catalog_id,reference_revision_id,
      'fixture','synthetic_assessment_{n}','1','trader_mark','final','2021-01-{n:02d}T12:00:00Z',clock_timestamp(),74,NULL
      FROM market_data.series WHERE(catalog_id,revision_id,id)=('{CAT}','{REVISION}','{actual["seriesId"]}');"""
            for n, oid in enumerate(observation_ids, 1)
        )
        + "COMMIT;"
    )
    stale_request = {
        **provisional_request,
        "operationId": str(uuid4()),
        "context": {**operating, "effectiveOn": "2021-02-01"},
        "expectedVersion": read()["state"]["version"],
        "businessKey": "synthetic_stale_final",
        "effectiveAt": "2021-02-01T15:00:00Z",
        "stage": "final",
        "dueAt": "2021-02-05T00:00:00Z",
    }
    stale_request.pop("previewHash")
    stale_review = cash.call("crude/indexed/determination/preview", stale_request)
    latest = observation_ids[0]
    for version, price in [("stale_review_change", 80), ("stale_review_restored", 74)]:
        changed = str(uuid4())
        query(f"""INSERT INTO market_data.observations SELECT catalog_id,'{changed}',definition_revision_id,series_id,reference_catalog_id,reference_revision_id,
          source_code,source_event_id,'{version}',role,'final',observed_at,clock_timestamp(),{price},id FROM market_data.observations WHERE(catalog_id,id)=('{CAT}','{latest}');""")
        latest = changed
        refused = cash.call(
            "crude/indexed/determination",
            {**stale_request, "previewHash": stale_review["previewHash"]},
            expected=409,
        )
        assert refused["code"] == "crude_indexed_preview_changed"
    observation_ids[0] = latest
    final, _ = command(
        "determination",
        "2021-02-01",
        "synthetic_final",
        receiptId=receipt["eventId"],
        stage="final",
        dueAt="2021-02-05T00:00:00Z",
    )
    assert Decimal(final["calculation"]["data"]["contribution"]) == -1000
    final_document, _ = command(
        "document",
        "2021-02-01",
        "synthetic_final_invoice",
        determinationIds=[final["eventId"]],
        adjusts=[document["eventId"]],
    )
    final_view = read()
    assert final_view["cash"]["payable"] == "-16000"
    allocations = [
        {"determinationId": provisional["eventId"], "amount": "-15000"},
        {"determinationId": final["eventId"], "amount": "-1000"},
    ]
    payment_request = {
        "context": {**operating, "effectiveOn": "2021-02-01"},
        "tradeId": booked["tradeId"],
        "expectedRevision": 1,
        "expectedVersion": final_view["state"]["version"],
        "operationId": str(uuid4()),
        "businessKey": "synthetic_allocated_payment",
        "profile": "crude_indexed_receipt_cash_v1",
        "effectiveAt": "2021-02-01T15:00:00Z",
        "evidence": "Synthetic bank transfer",
        "amount": "-16000",
        "allocations": allocations,
    }
    for invalid in [
        {"amount": "-15999.99"},
        {"allocations": [allocations[0], allocations[0]]},
        {"allocations": [{"determinationId": str(uuid4()), "amount": "-16000"}]},
        {
            "allocations": [
                {"determinationId": provisional["eventId"], "amount": "-16000"}
            ]
        },
    ]:
        cash.call(
            "crude/indexed/payment/preview",
            {**payment_request, **invalid},
            expected=422,
        )
    foreign = query(
        f"SELECT id FROM trading.crude_indexed_determinations WHERE trade_id<>'{booked['tradeId']}' ORDER BY id LIMIT 1"
    )
    cash.call(
        "crude/indexed/payment/preview",
        {
            **payment_request,
            "allocations": [{"determinationId": foreign, "amount": "-16000"}],
        },
        expected=422,
    )
    _payment, payment_request = command(
        "payment",
        "2021-02-01",
        "synthetic_allocated_payment",
        amount="-16000",
        allocations=allocations,
    )
    paid_view = read()
    assert (
        paid_view["cash"]["payable"],
        paid_view["cash"]["receivable"],
        paid_view["cash"]["paid"],
    ) == ("0", "0", "-76000")
    assert len(paid_view["state"]["cashPayments"]) == 2, (
        "One external payment must remain one bank fact"
    )
    assert len(paid_view["state"]["cashPayments"][-1]["allocations"]) == 2
    correction_ids = [str(uuid4()) for _ in range(31)]
    query(
        "BEGIN;"
        + "".join(
            f"""INSERT INTO market_data.observations SELECT catalog_id,'{new}',definition_revision_id,series_id,reference_catalog_id,reference_revision_id,
      source_code,source_event_id,'final_correction',role,'final',observed_at,clock_timestamp(),72,id FROM market_data.observations WHERE(catalog_id,id)=('{CAT}','{old}');"""
            for old, new in zip(observation_ids, correction_ids)
        )
        + "COMMIT;"
    )
    correction, _ = command(
        "determination",
        "2021-02-02",
        "synthetic_correction",
        receiptId=receipt["eventId"],
        stage="final",
        dueAt="2021-02-10T00:00:00Z",
    )
    assert Decimal(correction["calculation"]["data"]["contribution"]) == 2000
    command(
        "document",
        "2021-02-02",
        "synthetic_credit_note",
        determinationIds=[correction["eventId"]],
        adjusts=[final_document["eventId"]],
    )
    before_credit = read("2021-02-02")
    assert (
        before_credit["cash"]["payable"],
        before_credit["cash"]["receivable"],
        before_credit["cash"]["paid"],
    ) == ("0", "2000", "-76000")
    command(
        "payment",
        "2021-02-02",
        "synthetic_refund",
        determinationId=correction["eventId"],
        amount="2000",
    )
    settled = read("2021-02-02")
    assert (
        settled["cash"]["payable"],
        settled["cash"]["receivable"],
        settled["cash"]["paid"],
    ) == ("0", "0", "-74000")
    assert settled["physical"] == {
        "accepted": "1000",
        "remaining": "0",
        "owned": "1000",
    }
    if run_assistant:
        run_assistant(body)
        correction_ids = json.loads(
            query(
                f"SELECT jsonb_agg(id ORDER BY observed_at)::text FROM market_data.observations o WHERE(catalog_id,definition_revision_id,series_id)=('{CAT}','{REVISION}','{actual['seriesId']}') AND NOT EXISTS(SELECT 1 FROM market_data.observations n WHERE(n.catalog_id,n.corrects_id)=(o.catalog_id,o.id))"
            )
        )
    # Historical reads keep the accepted price evidence even after all 31 sources are corrected.
    selected = cash.call(
        "market/context",
        {
            "effectiveOn": final_view["context"]["effectiveOn"],
            "knownAt": final_view["context"]["knownAt"],
            "mode": "at",
            "selection": "latest_correction",
        },
    )["context"]
    historic = cash.call(
        "crude/indexed/read",
        {
            "context": {
                "convention": operating["convention"],
                "effectiveOn": selected["effectiveOn"],
                "knowledgeMode": "retained",
                "retained": selected,
            },
            "tradeId": booked["tradeId"],
        },
    )
    assert (
        historic["cash"] == final_view["cash"]
        and historic["state"]["determinations"] == final_view["state"]["determinations"]
    )
    historic_workbench = cash.call(
        "delivery/workbench/crude-receipt/read",
        {
            "context": {
                "convention": operating["convention"],
                "effectiveOn": selected["effectiveOn"],
                "knowledgeMode": "retained",
                "retained": selected,
            },
            "scopeId": booked["tradeId"],
        },
    )
    assert (
        historic_workbench["historical"]
        and historic_workbench["indexedCash"]["historical"]
    )
    assert historic_workbench["indexedCash"]["cash"] == historic["cash"]
    assert (
        historic_workbench["indexedCash"]["state"]["determinations"]
        == historic["state"]["determinations"]
    )
    cash.call("crude/indexed/receipt", receipt_request, expected=422)
    cash.call("market/current", {})
    selected = cash.call(
        "market/context",
        {
            "effectiveOn": paid_view["context"]["effectiveOn"],
            "knownAt": paid_view["context"]["knownAt"],
            "mode": "at",
            "selection": "latest_correction",
        },
    )["context"]
    paid_history = cash.call(
        "crude/indexed/read",
        {
            "context": {
                "convention": operating["convention"],
                "effectiveOn": selected["effectiveOn"],
                "knowledgeMode": "retained",
                "retained": selected,
            },
            "tradeId": booked["tradeId"],
        },
    )
    assert (
        paid_history["cash"] == paid_view["cash"]
        and paid_history["state"]["cashPayments"] == paid_view["state"]["cashPayments"]
    )
    cash.call("market/current", {})
    assert cash.call("crude/indexed/determination", provisional_request) == provisional
    same = {
        **provisional_request,
        "operationId": str(uuid4()),
        "dueAt": "2021-02-02T00:00:00.000000+00:00",
    }
    assert (
        cash.call("crude/indexed/determination", same)["eventId"]
        == provisional["eventId"]
    )
    cash.call(
        "crude/indexed/determination",
        {**same, "operationId": str(uuid4()), "dueAt": "2021-02-02T00:00:00.0000001Z"},
        expected=422,
    )
    cash.call(
        "crude/indexed/determination",
        {**same, "operationId": str(uuid4()), "dueAt": "2021-02-02T01:00:00+01:00"},
        expected=422,
    )
    cash.call(
        "crude/indexed/determination",
        {
            **same,
            "operationId": str(uuid4()),
            "effectiveAt": "2021-01-15T15:00:00.0000001Z",
        },
        expected=422,
    )
    cash.call(
        "crude/indexed/determination",
        {**same, "operationId": str(uuid4()), "previewHash": "a" * 17000},
        expected=422,
    )
    cash.call(
        "crude/indexed/receipt",
        {
            **receipt_request,
            "operationId": str(uuid4()),
            "expectedVersion": settled["state"]["version"],
            "quantity": "999",
        },
        expected=422,
    )
    # Partial receipts share cumulative minor-unit rounding; the independent fixed fee keeps its own ledger.
    small_body = {
        **body,
        "operationId": str(uuid4()),
        "quantity": "2",
        "handlingFee": "0.005",
        "handlingFeeDirection": "receive",
        "handlingFeePaymentAt": "2021-02-06T00:00:00Z",
        "feeCalendarPolicy": side_calendar_policy(
            calendar, delivery=True, observation=False, payment=True
        ),
        "assessment": {**body["assessment"], "provisionalPrice": "0.005"},
    }
    small = cash.call("crude/book", small_body)["tradeId"]
    partials, fees = [], []
    for n in range(2):
        received, _ = command(
            "receipt",
            "2021-01-15",
            f"synthetic_partial_{n}",
            target=small,
            quantity="1",
            titleTransferred=True,
        )
        determined, _ = command(
            "determination",
            "2021-01-15",
            f"synthetic_fraction_{n}",
            target=small,
            receiptId=received["eventId"],
            stage="provisional",
            dueAt="2021-02-02T00:00:00Z",
        )
        partials.append(determined["eventId"])
        assert Decimal(determined["calculation"]["data"]["contribution"]) == (
            Decimal(0) if n == 0 else Decimal("-0.01")
        )
        fee, _ = command(
            "fee_invoice",
            "2021-01-15",
            f"synthetic_fee_{n}",
            target=small,
            receiptId=received["eventId"],
        )
        fees.append(fee["eventId"])
        assert Decimal(fee["calculation"]["data"]["amount"]) == (
            Decimal(0) if n == 0 else Decimal("0.01")
        )
    # Two reviewers race to issue the same covered contributions under different
    # document references. Exactly one can consume the expected state version.
    from concurrent.futures import ThreadPoolExecutor

    contenders = []
    for n in range(2):
        client = PreviewClient(url)
        client.bootstrap()
        client.call("profile", {"profile": "trader"})
        request = {
            "context": {**operating, "effectiveOn": "2021-01-15"},
            "tradeId": small,
            "expectedRevision": 1,
            "expectedVersion": read("2021-01-15", small)["state"]["version"],
            "operationId": str(uuid4()),
            "businessKey": f"synthetic_combined_invoice_{n}",
            "profile": "crude_indexed_receipt_cash_v1",
            "effectiveAt": "2021-01-15T15:00:00Z",
            "evidence": "Synthetic concurrent document review",
            "determinationIds": partials,
            "adjusts": [],
        }
        review = client.call("crude/indexed/document/preview", request)
        contenders.append((client, {**request, "previewHash": review["previewHash"]}))

    def issue(contender, kind: str = "document"):
        client, request = contender
        try:
            return client.call("crude/indexed/" + kind, request), request
        except AssertionError as error:
            assert "got 409" in str(error), str(error)
            return None

    with ThreadPoolExecutor(max_workers=2) as pool:
        outcomes = list(pool.map(issue, contenders))
    assert len([r for r in outcomes if r is not None]) == 1, outcomes
    combined, combined_request = next(r for r in outcomes if r is not None)
    assert len(read("2021-01-15", small)["state"]["documents"]) == 1
    reversed_order = cash.call(
        "crude/indexed/document",
        {
            **combined_request,
            "operationId": str(uuid4()),
            "determinationIds": list(reversed(partials)),
        },
    )
    assert (
        reversed_order["unchanged"] and reversed_order["eventId"] == combined["eventId"]
    )
    command(
        "fee_payment",
        "2021-01-15",
        "synthetic_fee_received",
        target=small,
        invoiceId=fees[1],
        amount="0.01",
    )
    fee_state = read("2021-01-15", small)
    assert fee_state["fee"]["paid"] == "0.01" and fee_state["cash"]["paid"] == "0", (
        "Fixed fee cash must not settle indexed consideration"
    )
    # A separate native case retains reviewed credits after allocated external cash.
    credit_trade = cash.call("crude/book", {**body, "operationId": str(uuid4())})[
        "tradeId"
    ]
    cr, _ = command(
        "receipt",
        "2021-01-15",
        "synthetic_credit_receipt",
        target=credit_trade,
        quantity="1000",
        titleTransferred=True,
    )
    cp, _ = command(
        "determination",
        "2021-01-15",
        "synthetic_credit_original",
        target=credit_trade,
        receiptId=cr["eventId"],
        stage="provisional",
        dueAt="2021-02-02T00:00:00Z",
    )
    cd, _ = command(
        "document",
        "2021-01-15",
        "synthetic_credit_invoice",
        target=credit_trade,
        determinationIds=[cp["eventId"]],
        adjusts=[],
    )
    cf, _ = command(
        "determination",
        "2021-02-01",
        "synthetic_credit_final",
        target=credit_trade,
        receiptId=cr["eventId"],
        stage="final",
        dueAt="2021-02-05T00:00:00Z",
    )
    assert cf["calculation"]["data"]["contribution"] == "1000"
    command(
        "document",
        "2021-02-01",
        "synthetic_credit_document",
        target=credit_trade,
        determinationIds=[cf["eventId"]],
        adjusts=[cd["eventId"]],
    )
    contenders = []
    for n in range(2):
        client = PreviewClient(url)
        client.bootstrap()
        client.call("profile", {"profile": "trader"})
        request = {
            **payment_request,
            "tradeId": credit_trade,
            "operationId": str(uuid4()),
            "expectedVersion": read(target=credit_trade)["state"]["version"],
            "businessKey": f"synthetic_cash_race_{n}",
            "amount": "-74000",
            "allocations": [{"determinationId": cp["eventId"], "amount": "-74000"}],
        }
        request.pop("previewHash", None)
        review = client.call("crude/indexed/payment/preview", request)
        contenders.append((client, {**request, "previewHash": review["previewHash"]}))
    with ThreadPoolExecutor(max_workers=2) as pool:
        outcomes = list(
            pool.map(lambda contender: issue(contender, "payment"), contenders)
        )
    assert len([r for r in outcomes if r is not None]) == 1, outcomes
    gross = read(target=credit_trade)["cash"]
    assert (gross["payable"], gross["receivable"], gross["paid"]) == (
        "-1000",
        "1000",
        "-74000",
    )
    command(
        "credit_application",
        "2021-02-01",
        "synthetic_reviewed_credit",
        target=credit_trade,
        payableId=cp["eventId"],
        receivableId=cf["eventId"],
        amount="1000",
    )
    cleared = read(target=credit_trade)["cash"]
    assert (cleared["payable"], cleared["receivable"], cleared["paid"]) == (
        "0",
        "0",
        "-74000",
    )
    print(
        "PASS indexed allocations: gross conservation, cross-trade refusal, concurrent payment fence, retained history and separate reviewed credit",
        flush=True,
    )
    # Two distinct receipt determinations cannot both take the first zero-cent
    # contribution. The second reviewer must accept the new cumulative penny.
    race_trade = cash.call("crude/book", {**small_body, "operationId": str(uuid4())})[
        "tradeId"
    ]
    race_receipts = [
        command(
            "receipt",
            "2021-01-15",
            f"synthetic_race_receipt_{n}",
            target=race_trade,
            quantity="1",
            titleTransferred=True,
        )[0]["eventId"]
        for n in range(2)
    ]
    candidates = []
    for n, (client, _) in enumerate(contenders):
        request = {
            "context": {**operating, "effectiveOn": "2021-01-15"},
            "tradeId": race_trade,
            "expectedRevision": 1,
            "expectedVersion": 2,
            "operationId": str(uuid4()),
            "businessKey": f"synthetic_race_price_{n}",
            "profile": "crude_indexed_receipt_cash_v1",
            "effectiveAt": "2021-01-15T15:00:00Z",
            "evidence": "Synthetic concurrent determination review",
            "receiptId": race_receipts[n],
            "stage": "provisional",
            "dueAt": "2021-02-02T00:00:00Z",
        }
        preview = client.call("crude/indexed/determination/preview", request)
        assert Decimal(preview["calculation"]["data"]["contribution"]) == 0
        candidates.append((client, {**request, "previewHash": preview["previewHash"]}))
    with ThreadPoolExecutor(max_workers=2) as pool:
        outcomes = list(pool.map(lambda c: issue(c, "determination"), candidates))
    assert sum(outcome is not None for outcome in outcomes) == 1
    winner, winner_request = next(
        outcome for outcome in outcomes if outcome is not None
    )
    loser = next(
        request
        for _, request in candidates
        if request["receiptId"] != winner_request["receiptId"]
    )
    second, _ = command(
        "determination",
        "2021-01-15",
        loser["businessKey"],
        target=race_trade,
        receiptId=loser["receiptId"],
        stage="provisional",
        dueAt=loser["dueAt"],
    )
    assert Decimal(winner["calculation"]["data"]["contribution"]) == 0 and Decimal(
        second["calculation"]["data"]["contribution"]
    ) == Decimal("-0.01")
    assert len(read("2021-01-15", race_trade)["state"]["determinations"]) == 2
    foreign_receipt = {
        **provisional_request,
        "operationId": str(uuid4()),
        "tradeId": small,
        "expectedVersion": fee_state["state"]["version"],
    }
    cash.call("crude/indexed/determination/preview", foreign_receipt, expected=422)
    # Exact quote/Side foreign keys refuse another valid quote object from the same reference revision.
    query(f"""DO $probe$ BEGIN BEGIN INSERT INTO trading.crude_assessment_prices
      SELECT catalog_id,gen_random_uuid(),side_id,reference_catalog_id,reference_revision_id,'synthetic_crude_outright',stage,numerator,denominator
      FROM trading.crude_assessment_prices WHERE(catalog_id,id)=('{CAT}','{provisional["eventId"]}');
      RAISE EXCEPTION 'mismatched_quote_accepted';EXCEPTION WHEN foreign_key_violation THEN NULL;END;END$probe$;""")
    # A preliminary terminal head blocks finalisation, even with an older final
    # and a fully populated forecast curve. Accepted history keeps its old pins.
    if run_browser:
        with browser_prices(query) as control:
            run_browser(control)
        correction_ids = json.loads(
            query(
                f"SELECT jsonb_agg(id ORDER BY observed_at)::text FROM market_data.observations o WHERE(catalog_id,definition_revision_id,series_id)=('{CAT}','{REVISION}','{actual['seriesId']}') AND NOT EXISTS(SELECT 1 FROM market_data.observations n WHERE(n.catalog_id,n.corrects_id)=(o.catalog_id,o.id))"
            )
        )
    preliminary = str(uuid4())
    query(f"""INSERT INTO market_data.observations SELECT catalog_id,'{preliminary}',definition_revision_id,series_id,reference_catalog_id,reference_revision_id,
      source_code,source_event_id,'preliminary_correction',role,'preliminary',observed_at,clock_timestamp(),73,id FROM market_data.observations WHERE(catalog_id,id)=('{CAT}','{correction_ids[0]}');""")
    next_request = {
        **provisional_request,
        "operationId": str(uuid4()),
        "context": {**operating, "effectiveOn": "2021-02-03"},
        "effectiveAt": "2021-02-03T15:00:00Z",
        "expectedVersion": read("2021-02-03")["state"]["version"],
        "businessKey": "synthetic_blocked_final",
        "stage": "final",
        "dueAt": "2021-02-12T00:00:00Z",
    }
    refused = cash.call(
        "crude/indexed/determination/preview", next_request, expected=422
    )
    assert refused["code"] == "crude_assessment_missing_final", refused
    assert read("2021-02-03")["cash"] == settled["cash"], (
        "Later source publication must not restate accepted cash"
    )
    conflict = str(uuid4())
    query(f"""INSERT INTO market_data.observations SELECT catalog_id,'{conflict}',definition_revision_id,series_id,reference_catalog_id,reference_revision_id,
      source_code,'synthetic_independent_head','1',role,'final',observed_at,clock_timestamp(),72,NULL FROM market_data.observations WHERE(catalog_id,id)=('{CAT}','{preliminary}');""")
    refused = cash.call(
        "crude/indexed/determination/preview", next_request, expected=422
    )
    assert refused["code"] == "crude_assessment_conflicting_heads", refused
    cash.call("profile", {"profile": "risk"})
    cash.call(
        "crude/indexed/payment",
        {**payment_request, "operationId": str(uuid4())},
        expected=403,
    )
    print(
        "PASS indexed crude: native retained booking, exact reference relationships and reload",
        flush=True,
    )
    return booked


def check_delivery_masters(
    url: str,
    query: Callable[..., Any],
    manifest: dict[str, Any],
    context: dict[str, str],
    booking: dict[str, Any],
):
    """The ordinary resolver's exact delivery masters survive receipt and cash.

    Args:
        url: Base URL of the preview API.
        query: Runs SQL on the preview database; withdraws and restores the
            delivery catalog scope.
        manifest: Preview manifest with the tenant and workspace ids.
        context: Crude trading context the resolver and operations read in.
        booking: Indexed crude booking body whose terms are booked again on the
            mapped delivery.
    """
    c = PreviewClient(url)
    c.bootstrap()
    c.call("profile", {"profile": "editor"})
    catalog = c.call("crude-setup/catalog")
    delivery = next(
        d
        for d in catalog["deliveryPoints"]
        if d["grade_code"] == "synthetic_delivery_grade"
    )
    source = next(
        s for s in catalog["sources"] if s["curve"] == "synthetic_crude_forward"
    )
    configuration = {
        "code": "synthetic_indexed_delivery",
        "deliveryReferenceCatalogId": delivery["catalog_id"],
        "deliveryReferenceRevisionId": delivery["revision_id"],
        "commodity": delivery["commodity_code"],
        "grade": delivery["grade_code"],
        "facility": delivery["facility_code"],
        "custodyPoint": delivery["custody_point_code"],
        "clock": "test_utc",
        "definitionRevisionId": source["definitionRevisionId"],
        "curve": source["curve"],
        "validFrom": "2021-01-01",
        "validTo": "2021-02-01",
        "quantityPolicy": "same_standard_volume_at_60f_v1",
    }
    saved = c.call(
        "crude-setup/save",
        {
            "operationId": str(uuid4()),
            "baseSetupId": None,
            "configuration": configuration,
        },
    )
    c.call("profile", {"profile": "approver"})
    c.call(
        "crude-setup/publish",
        {"operationId": str(uuid4()), "setupId": saved["setupId"]},
    )
    c.call("profile", {"profile": "trader"})
    grade = next(
        g
        for g in catalog["deliveryReferences"]["grades"]
        if g["code"] == configuration["grade"]
    )
    physical = {
        "referenceCatalogId": delivery["catalog_id"],
        "referenceRevisionId": delivery["revision_id"],
        "commodity": configuration["commodity"],
        "grade": configuration["grade"],
        "facility": configuration["facility"],
        "custodyPoint": configuration["custodyPoint"],
        "quantityCode": grade["quantity_code"],
        "clock": configuration["clock"],
    }
    resolved = c.call(
        "crude/resolve",
        dict(
            **context,
            physical=physical,
            deliveryFrom=booking["deliveryFrom"],
            deliveryTo=booking["deliveryTo"],
        ),
    )
    assignment = resolved
    body = {
        **booking,
        "operationId": str(uuid4()),
        "assignmentCode": assignment["code"],
        "crudeSetupId": assignment["crudeSetupId"],
        "definitionRevisionId": assignment["definitionRevisionId"],
        "handlingFee": "0.1",
        "handlingFeeDirection": "pay",
        "handlingFeePaymentAt": booking["paymentAt"],
    }
    # Fixed fee calendars have no observations.
    body["feeCalendarPolicy"] = side_calendar_policy(
        booking["assessment"]["publicationClock"] | {"code": "test_utc_every_day"},
        delivery=True,
        observation=False,
        payment=True,
    )
    booked = c.call("crude/book", body)
    operating = {
        "convention": "facility_business_date_end_utc_v1",
        "effectiveOn": "2021-01-31",
        "knowledgeMode": "current",
        "retained": None,
    }

    def read():
        return c.call(
            "crude/indexed/read", {"context": operating, "tradeId": booked["tradeId"]}
        )

    state = read()
    assert state["state"]["delivery"]["delivery_revision_id"] == delivery["revision_id"]
    assert (
        state["state"]["head"]["reference_revision_id"]
        == source["referenceRevisionId"]
        != delivery["revision_id"]
    )
    assert state["physical"]["remaining"] == "1000"

    def record(kind: str, **fields):
        current = read()
        request = dict(
            context=operating,
            tradeId=booked["tradeId"],
            expectedRevision=1,
            expectedVersion=current["state"]["version"],
            operationId=str(uuid4()),
            businessKey="synthetic_mapped_" + kind,
            profile="crude_indexed_receipt_cash_v1",
            effectiveAt="2021-01-15T12:00:00Z",
            evidence="Synthetic maintained delivery evidence",
            **fields,
        )
        preview = c.call("crude/indexed/" + kind + "/preview", request)
        return c.call(
            "crude/indexed/" + kind, {**request, "previewHash": preview["previewHash"]}
        )["eventId"]

    receipt = record("receipt", quantity="400", titleTransferred=True)
    determination = record(
        "determination",
        receiptId=receipt,
        stage="provisional",
        dueAt=body["assessment"]["provisionalDueAt"],
    )
    record("document", determinationIds=[determination], adjusts=[])
    record("payment", determinationId=determination, amount="-30000")
    fee = record("fee_invoice", receiptId=receipt)
    record("fee_payment", invoiceId=fee, amount="-40")
    state = read()
    assert state["physical"] == {"accepted": "400", "remaining": "600", "owned": "400"}
    assert state["cash"]["paid"] == "-30000" and state["cash"]["payable"] == "0"
    assert state["fee"]["paid"] == "-40"
    workbench = c.call(
        "delivery/workbench/crude-receipt/read",
        {"context": operating, "scopeId": booked["tradeId"]},
    )
    for part in ["physical", "cash", "fee", "display"]:
        assert workbench["indexedCash"][part] == state[part], (
            "Scheduling and Trade deliveries share the authorized cash projection"
        )
    assert workbench["indexedCash"]["context"] == workbench["context"]
    assert workbench["indexedCash"]["state"]["head"]["trade_id"] == booked["tradeId"]
    assert isinstance(workbench["indexedCash"]["state"]["receipts"][0]["quantity"], str)
    assert isinstance(
        workbench["indexedCash"]["state"]["determinations"][0]["price"]["numerator"],
        str,
    )
    assert workbench["nativeActions"][0]["label"] == "Open indexed receipts and cash"
    assert workbench["indexedCash"]["display"] == {
        "quantityUnit": "bbl (42 US gal)",
        "currency": "USD",
    }
    assert workbench["tables"] == [], (
        "Indexed history uses its dedicated shared presentation"
    )
    assert workbench["assessment"]["profile"] == "crude_owned_receipt_transfer_v1"
    assert (
        workbench["assessment"]["quantitySpecification"]["revision"]["revisionId"]
        == source["referenceRevisionId"]
    )
    activity = workbench["assessment"]["activities"][0]
    assert (
        activity["location"]["revision"]["revisionId"] == delivery["revision_id"]
        and activity["quantity"] == "400"
    )
    assert (
        activity["geometry"]["kind"] == "transfer"
        and activity["geometry"]["through"] is None
    )
    legacy = {
        **body,
        "operationId": str(uuid4()),
        "profile": "physical_crude_standard_volume_v1",
        "fixedPrice": "70",
        "assessment": None,
        "considerationCalendarPolicy": body["feeCalendarPolicy"],
    }
    legacy_trade = c.call("crude/book", legacy)
    refused = c.call(
        "crude/operations/read",
        {"context": context, "tradeId": legacy_trade["tradeId"]},
        expected=422,
    )
    assert refused["code"] == "crude_mapped_lifecycle", (
        "The new profile must not silently enable the legacy mapping contract"
    )
    # Delivery authority is checked at use, even after the exact economic booking.
    tenant, workspace = manifest["tenantId"], manifest["workspaceId"]
    query(
        f"DELETE FROM security.reference_catalog_scopes WHERE(catalog_id,tenant_id,workspace_id)=('{delivery['catalog_id']}','{tenant}','{workspace}');"
    )
    try:
        c.call(
            "crude/indexed/read",
            {"context": operating, "tradeId": booked["tradeId"]},
            expected=403,
        )
    finally:
        query(
            f"INSERT INTO security.reference_catalog_scopes VALUES('{delivery['catalog_id']}','{tenant}','{workspace}','owner');"
        )
    assert read()["cash"] == state["cash"]
    print(
        "PASS indexed crude delivery masters: exact resolver mapping, separate unit revisions, partial owned receipt and independent cash",
        flush=True,
    )
