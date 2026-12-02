"""Certified cargo booking and cash in the runner's owned synthetic database."""

import json
from collections.abc import Callable
from concurrent.futures import ThreadPoolExecutor
from decimal import Decimal
from typing import Any
from uuid import uuid4

from tools.preview_client import PreviewClient, initial_frame


def run_checks(
    url: str,
    query: Callable[[str], Any],
    manifest: dict[str, Any],
    legacy: dict[str, Any],
    *,
    run_worker: Callable[[], None] | None = None,
    run_assistant: Callable[[Any], Any] | None = None,
):
    """Books certified LNG cargo cash and checks fees, payments, actuals and replay.

    Args:
        url: Base URL of the preview API.
        query: Runs SQL on the preview database and returns its text output.
        manifest: Synthetic fixture manifest naming the seeded ids.
        legacy: Receipt of an LNG cargo booked without certified terms; its request is rebooked as certified.
        run_worker: Runs one risk worker pass; when given, the LNG portfolio risk checks run on the booking.
        run_assistant: Checks the assistant against the certified booking body; skipped when None.
    """
    c = PreviewClient(url)
    c.bootstrap()
    c.call("profile", {"profile": "trader"})
    frame = initial_frame(c.call("workspace"), "2020-12-18")
    body = json.loads(
        query(
            f"SELECT request FROM trading.trades WHERE(catalog_id,id)=('{manifest['catalogId']}','{legacy['tradeId']}');"
        )
    )
    body.update(
        snapshotId=frame["id"],
        operationId=str(uuid4()),
        profile="fixed_certified_cargo_cash_v1",
    )
    fee = lambda role, basis, amount: {
        "role": role,
        "stage": "discharge",
        "basis": basis,
        "amount": amount,
        "direction": "pay",
        "paymentAt": body["paymentAt"],
        "calendarPolicy": body["considerationCalendarPolicy"],
    }
    body["certifiedCash"] = {
        "billableStage": "discharge",
        "quantityPolicy": "full_cargo_certified_energy_v1",
        "duePolicy": "explicit_due_instant_v1",
        "correctionDuePolicy": "explicit_per_determination_v1",
        "roundingPolicy": "currency_minor_units_to_even_v1",
        "titleClause": "discharge",
        "riskClause": "load",
        "fees": [
            fee("freight", "fixed_per_cargo", "20000"),
            fee("handling", "certified_energy", "0.1"),
        ],
    }
    value = c.call("lng/preview", body)
    assert Decimal(value["presentValue"]) == 24100, value
    assert [Decimal(s["presentValue"]) for s in value["sides"]] == [
        539000,
        -490000,
        -20000,
        -4900,
    ], value
    booked = c.call("lng/book", body)
    assert c.call("lng/book", body) == booked
    loaded = c.call(
        "lng/editor",
        {
            "context": {
                k: body[k] for k in ("snapshotId", "convention", "knowledgeMode")
            },
            "tradeId": booked["tradeId"],
        },
    )
    assert loaded["terms"]["certifiedCash"] == body["certifiedCash"]
    assert Decimal(loaded["valuation"]["presentValue"]) == 24100
    print(
        "PASS certified LNG: explicit cash contract, exact freight normalization, independent retained fee Sides and replay",
        flush=True,
    )
    terms = c.call(
        "trading/lng",
        {
            "context": {
                **{k: body[k] for k in ("snapshotId", "knowledgeMode")},
                "convention": "trading_workspace_v1",
            },
            "tradeId": booked["tradeId"],
            "bindingId": booked["instrumentId"],
            "revision": 1,
            "instrumentType": "physical_lng",
        },
    )
    assert len(terms["sideGroups"][0]["sides"]) == 4
    assert any(
        c["code"] == "lng_actuals" and c["implemented"]
        for c in terms["delivery"]["capabilities"]
    )
    from tools.check_side_schedule_inspection import check_physical

    check_physical(
        url, query, manifest, booked, "physical_lng", [539000, -490000, -20000, -4900]
    )
    if run_worker:
        from tools.check_lng_portfolio import run_checks as check_risk

        check_risk(
            url,
            booked,
            run_worker=run_worker,
            query=query,
            manifest=manifest,
            expected_base=24100,
        )
    if run_assistant:
        run_assistant(body)
    # A legacy economic instrument cannot acquire certified terms in a later
    # owner transaction, even though all simple reference keys would match.
    query(f"""DO $$BEGIN BEGIN
      INSERT INTO trading.lng_cash_contracts SELECT catalog_id,'{legacy["instrumentId"]}'::uuid,profile,billable_stage,quantity_policy,due_policy,
       correction_due_policy,rounding_policy,title_clause,risk_clause,forecast_energy FROM trading.lng_cash_contracts
       WHERE(catalog_id,instrument_id)=('{manifest["catalogId"]}','{booked["instrumentId"]}');
      SET CONSTRAINTS ALL IMMEDIATE;RAISE EXCEPTION 'synthetic guard did not refuse';
      EXCEPTION WHEN SQLSTATE 'P0001' THEN IF SQLERRM<>'lng_cash_contract_publication' THEN RAISE;END IF;END;END$$;""")
    operating = {
        "effectiveOn": "2021-01-16",
        "knowledgeMode": "current",
        "retained": None,
        "convention": "facility_business_date_end_utc_v1",
    }

    def read(day: str = "2021-01-16", trade=None):
        return c.call(
            "lng/cash/read",
            {
                "context": {**operating, "effectiveOn": day},
                "tradeId": trade or booked["tradeId"],
            },
        )

    def request(kind: str, day: str, key: str, trade=None, **fields):
        state = read(day, trade)["state"]
        return dict(
            context={**operating, "effectiveOn": day},
            tradeId=trade or booked["tradeId"],
            expectedRevision=1,
            expectedVersion=state["version"],
            operationId=str(uuid4()),
            businessKey=key,
            profile="fixed_certified_cargo_cash_v1",
            effectiveAt=day + "T15:00:00Z",
            evidence="Synthetic LNG operational evidence",
            **fields,
        )

    def record(kind: str, day: str, key: str, trade=None, **fields):
        data = request(kind, day, key, trade, **fields)
        preview = c.call("lng/cash/" + kind + "/preview", data)
        accepted = {**data, "previewHash": preview["previewHash"]}
        result = c.call("lng/cash/" + kind, accepted)
        assert c.call("lng/cash/" + kind, accepted) == result
        return result, accepted

    def certificate(
        stage: str, quantity: str, previous=None, quality: str = "conforming"
    ):
        return {
            "stage": stage,
            "quantity": quantity,
            "quantityCode": "synthetic_lng_energy"
            if stage == "load"
            else "synthetic_lng_mass",
            "quantityUnit": "mmbtu_it" if stage == "load" else "metric_tonne",
            "conversionCode": None if stage == "load" else "synthetic_lng_factor",
            "previousCertificateId": previous,
            "quality": quality,
            "qualityEvidence": "Synthetic independent quality certificate",
            "completedAt": "2021-01-05T00:00:00Z"
            if stage == "load"
            else "2021-01-15T18:00:00Z",
        }

    load, load_command = record(
        "certificate", "2021-01-16", "synthetic_load", **certificate("load", "50000")
    )
    discharge, _ = record(
        "certificate",
        "2021-01-16",
        "synthetic_discharge",
        **certificate("discharge", "980"),
    )
    equivalent = {
        **load_command,
        "operationId": str(uuid4()),
        "evidence": "Synthetic equivalent external evidence",
    }
    assert c.call("lng/cash/certificate", equivalent)["eventId"] == load["eventId"]
    assert (
        c.call("lng/cash/status", {"operationId": load_command["operationId"]}) == load
    )
    initial = read()
    assert initial["quantityOptions"] and all(
        q["commodity_name"] == "Synthetic LNG" for q in initial["quantityOptions"]
    ), "Certificate choices name the retained commodity"
    assert [x["gross_energy"] for x in initial["state"]["certificates"]] == [
        "50000",
        "49000",
    ]
    assert initial["state"]["contract"]["billable_stage"] == "discharge"
    assert (
        initial["state"]["contract"]["title_clause"] == "discharge"
        and initial["state"]["contract"]["risk_clause"] == "load"
    )
    determinations = []
    documents = []
    for slot, total in [(1, "-490000"), (2, "-20000"), (3, "-4900")]:
        determination, _ = record(
            "determination",
            "2021-01-16",
            "synthetic_initial_" + str(slot),
            slot=slot,
            certificateId=discharge["eventId"],
            dueAt=body["paymentAt"],
        )
        assert determination["calculation"]["data"]["roundedTotal"] == total
        document, _ = record(
            "document",
            "2021-01-16",
            "synthetic_invoice_" + str(slot),
            slot=slot,
            determinationIds=[determination["eventId"]],
            adjusts=[],
        )
        if slot == 1:
            competitor = PreviewClient(url)
            competitor.bootstrap()
            competitor.call("profile", {"profile": "trader"})
            commands = []
            for client in (c, competitor):
                payment = request(
                    "payment",
                    "2021-01-16",
                    "synthetic_competing_" + str(uuid4()),
                    slot=slot,
                    amount=total,
                    allocations=[
                        {"determinationId": determination["eventId"], "amount": total}
                    ],
                )
                commands.append(
                    (
                        client,
                        {
                            **payment,
                            "previewHash": client.call(
                                "lng/cash/payment/preview", payment
                            )["previewHash"],
                        },
                    )
                )

            def send(pair):
                client, payment = pair
                result = client.call("lng/cash/payment", payment, expected=(200, 409))
                return client.last_status, result

            with ThreadPoolExecutor(max_workers=2) as pool:
                outcomes = list(pool.map(send, commands))
            assert sorted(status for status, _ in outcomes) == [200, 409], outcomes
        else:
            record(
                "payment",
                "2021-01-16",
                "synthetic_bank_" + str(slot),
                slot=slot,
                amount=total,
                allocations=[
                    {"determinationId": determination["eventId"], "amount": total}
                ],
            )
        determinations.append(determination)
        documents.append(document)
    paid = read()
    assert (
        paid["cash"]["determined"] == "-514900"
        and paid["cash"]["paid"] == "-514900"
        and paid["cash"]["payable"] == "0"
    )
    stale = request(
        "certificate",
        "2021-01-17",
        "synthetic_stale_load",
        **certificate("load", "50001", load["eventId"]),
    )
    stale = {
        **stale,
        "previewHash": c.call("lng/cash/certificate/preview", stale)["previewHash"],
    }
    correction, _ = record(
        "certificate",
        "2021-01-17",
        "synthetic_discharge",
        **certificate("discharge", "982", discharge["eventId"]),
    )
    assert (
        c.call("lng/cash/certificate", stale, expected=409)["code"]
        == "lng_cash_conflict"
    )
    adjustments = []
    for slot, total, adjustment in [
        (1, "-491000", "-1000"),
        (2, "-20000", "0"),
        (3, "-4910", "-10"),
    ]:
        determined, _ = record(
            "determination",
            "2021-01-17",
            "synthetic_restatement_" + str(slot),
            slot=slot,
            certificateId=correction["eventId"],
            dueAt="2021-01-25T00:00:00Z",
        )
        assert (
            determined["calculation"]["data"]["roundedTotal"] == total
            and determined["calculation"]["data"]["contribution"] == adjustment
        )
        record(
            "document",
            "2021-01-17",
            "synthetic_adjustment_" + str(slot),
            slot=slot,
            determinationIds=[determined["eventId"]],
            adjusts=[documents[slot - 1]["eventId"]],
        )
        adjustments.append(determined)
    query(f"""DO $$BEGIN BEGIN
      INSERT INTO trading.lng_cash_document_adjustments VALUES('{manifest["catalogId"]}','{documents[0]["eventId"]}','{booked["tradeId"]}',
        '{booked["instrumentId"]}',1,(SELECT id FROM trading.lng_cash_documents WHERE catalog_id='{manifest["catalogId"]}' AND trade_id='{booked["tradeId"]}' AND slot=1 AND id<>'{documents[0]["eventId"]}'));
      SET CONSTRAINTS ALL IMMEDIATE;RAISE EXCEPTION 'synthetic guard did not refuse';
      EXCEPTION WHEN SQLSTATE 'P0001' THEN IF SQLERRM<>'lng_cash_publication' THEN RAISE;END IF;END;END$$;""")
    revised = read("2021-01-17")
    assert (
        revised["cash"]["determined"] == "-515910"
        and revised["cash"]["payable"] == "-1010"
        and revised["cash"]["paid"] == "-514900"
    )
    assert (
        revised["physical"]["forecastEnergy"] == "49000"
        and revised["physical"]["dischargeEnergy"] == "49100"
    )
    assert revised["physical"]["loadEnergy"] == "50000", (
        "Load and discharge evidence must not replace one another"
    )
    crossed = request(
        "payment",
        "2021-01-17",
        "synthetic_foreign_component",
        slot=1,
        amount="-10",
        allocations=[{"determinationId": adjustments[2]["eventId"], "amount": "-10"}],
    )
    assert (
        c.call("lng/cash/payment/preview", crossed, expected=422)["code"]
        == "lng_cash_payment"
    )
    for slot, amount in [(1, "-1000"), (3, "-10")]:
        record(
            "payment",
            "2021-01-17",
            "synthetic_adjustment_bank_" + str(slot),
            slot=slot,
            amount=amount,
            allocations=[
                {"determinationId": adjustments[slot - 1]["eventId"], "amount": amount}
            ],
        )
    assert read("2021-01-17")["cash"]["payable"] == "0"
    wrong = request(
        "determination",
        "2021-01-17",
        "synthetic_wrong_stage",
        slot=1,
        certificateId=load["eventId"],
        dueAt="2021-01-25T00:00:00Z",
    )
    assert (
        c.call("lng/cash/determination/preview", wrong, expected=422)["code"]
        == "lng_cash_stage"
    )
    invalid = request(
        "certificate",
        "2021-01-17",
        "synthetic_wrong_basis",
        **{
            **certificate("discharge", "980"),
            "stage": "load",
            "previousCertificateId": load["eventId"],
        },
    )
    c.call("lng/cash/certificate/preview", invalid, expected=422)
    # An unqualified measurement remains a fact, but this profile cannot bill it.
    offspec, _ = record(
        "certificate",
        "2021-01-18",
        "synthetic_discharge",
        **certificate("discharge", "983", correction["eventId"], "off_specification"),
    )
    blocked = request(
        "determination",
        "2021-01-18",
        "synthetic_quality_refusal",
        slot=1,
        certificateId=offspec["eventId"],
        dueAt="2021-01-25T00:00:00Z",
    )
    assert (
        c.call("lng/cash/determination/preview", blocked, expected=422)["code"]
        == "lng_cash_quality"
    )
    assert read("2021-01-18")["cash"]["determined"] == "-515910"
    retained = c.call(
        "market/context",
        {
            "effectiveOn": paid["context"]["effectiveOn"],
            "knownAt": paid["context"]["knownAt"],
            "mode": "at",
            "selection": "latest_correction",
        },
    )["context"]
    history = c.call(
        "lng/cash/read",
        {
            "context": {**operating, "knowledgeMode": "retained", "retained": retained},
            "tradeId": booked["tradeId"],
        },
    )
    assert (
        history["cash"] == paid["cash"]
        and history["state"]["certificates"] == paid["state"]["certificates"]
    )
    c.call("market/current", {})
    c.call(
        "lng/cash/read",
        {"context": operating, "tradeId": legacy["tradeId"]},
        expected=422,
    )
    c.call("profile", {"profile": "viewer"})
    c.call(
        "lng/cash/read",
        {"context": operating, "tradeId": booked["tradeId"]},
        expected=403,
    )
    c.call("profile", {"profile": "trader"})
    # A corrected-down entitlement and a later corrected-up entitlement remain
    # gross obligations until the operator explicitly applies the opposing credit.
    prior_document = next(
        d["id"]
        for d in read("2021-01-19")["state"]["documents"]
        if adjustments[0]["eventId"] in d["determinations"]
    )
    reduced, _ = record(
        "certificate",
        "2021-01-19",
        "synthetic_discharge",
        **certificate("discharge", "981", offspec["eventId"]),
    )
    receivable, _ = record(
        "determination",
        "2021-01-19",
        "synthetic_credit_entitlement",
        slot=1,
        certificateId=reduced["eventId"],
        dueAt="2021-01-25T00:00:00Z",
    )
    assert receivable["calculation"]["data"]["contribution"] == "500"
    credit_document, _ = record(
        "document",
        "2021-01-19",
        "synthetic_credit_document",
        slot=1,
        determinationIds=[receivable["eventId"]],
        adjusts=[prior_document],
    )
    restored, _ = record(
        "certificate",
        "2021-01-20",
        "synthetic_discharge",
        **certificate("discharge", "982", reduced["eventId"]),
    )
    payable, _ = record(
        "determination",
        "2021-01-20",
        "synthetic_replacement_entitlement",
        slot=1,
        certificateId=restored["eventId"],
        dueAt="2021-01-25T00:00:00Z",
    )
    assert payable["calculation"]["data"]["contribution"] == "-500"
    record(
        "document",
        "2021-01-20",
        "synthetic_replacement_document",
        slot=1,
        determinationIds=[payable["eventId"]],
        adjusts=[credit_document["eventId"]],
    )
    gross = read("2021-01-20")["cash"]
    assert gross["payable"] == "-500" and gross["receivable"] == "500"
    record(
        "credit_application",
        "2021-01-20",
        "synthetic_reviewed_credit",
        slot=1,
        payableId=payable["eventId"],
        receivableId=receivable["eventId"],
        amount="500",
    )
    cleared = read("2021-01-20")["cash"]
    assert (
        cleared["payable"] == cleared["receivable"] == "0"
        and cleared["paid"] == gross["paid"] == "-515910"
    )
    print(
        "PASS LNG cash admission: competing payments, stale certificate, cross-component refusal, immutable children and explicit gross credit",
        flush=True,
    )
    frame = initial_frame(c.call("workspace"), "2020-12-18")
    sale = {
        **body,
        "snapshotId": frame["id"],
        "operationId": str(uuid4()),
        "direction": "deliver",
        "considerationDirection": "receive",
        "certifiedCash": {
            **body["certifiedCash"],
            "billableStage": "load",
            "titleClause": "load",
            "riskClause": "load",
            "fees": [],
        },
    }
    sold = c.call("lng/book", sale)["tradeId"]
    loaded, _ = record(
        "certificate",
        "2021-01-16",
        "synthetic_load_sale",
        sold,
        **certificate("load", "50000"),
    )
    record(
        "certificate",
        "2021-01-16",
        "synthetic_discharge_sale",
        sold,
        **certificate("discharge", "980"),
    )
    cash, _ = record(
        "determination",
        "2021-01-16",
        "synthetic_load_cash",
        sold,
        slot=1,
        certificateId=loaded["eventId"],
        dueAt=body["paymentAt"],
    )
    assert cash["calculation"]["data"]["roundedTotal"] == "500000"
    record(
        "document",
        "2021-01-16",
        "synthetic_load_invoice",
        sold,
        slot=1,
        determinationIds=[cash["eventId"]],
        adjusts=[],
    )
    assert read(trade=sold)["cash"]["receivable"] == "500000"
    print(
        "PASS LNG actuals/cash: independent load/discharge revisions, N06 adjustment -1010, load-settled sale, preserved forecast, quality refusal and retained history",
        flush=True,
    )
