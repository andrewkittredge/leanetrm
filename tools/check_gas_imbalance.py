"""Independent synthetic cash-out booking, historical statements and authority checks."""

from __future__ import annotations

import json
from collections.abc import Callable
from copy import deepcopy
from fractions import Fraction
from pathlib import Path
from typing import Any
from uuid import uuid4

from tools.check_booked_side_programs import runtime_query
from tools.check_gas_pricing import request, staged_booking
from tools.preview_client import PreviewClient, initial_frame
from tools.preview_fixture import CURRENCY


def run_checks(
    url: str,
    query: Callable[[str], Any],
    manifest: dict[str, Any],
    run_worker: Callable[[], None],
    admin_load: Callable[..., Any],
):
    """Checks cash-out booking, P&L, amendments, statements and authority.

    Args:
        url: Base URL of the preview API.
        query: Runs SQL on the preview database; raises `RuntimeError` on failure.
        manifest: Preview manifest with the catalog, tenant and workspace ids.
        run_worker: Runs the risk worker once to process queued jobs.
        admin_load: Runs the private administrator load command for a request
            and returns its completed process.

    Raises:
        AssertionError: When an inconsistent payment or settlement is accepted.
    """
    failures = []
    c = PreviewClient(url)
    c.bootstrap()
    c.call("profile", {"profile": "trader"})
    before, template = request(c)
    body = deepcopy(template)
    body["physicalSides"][0].update(deliveryFrom="2021-01-01", deliveryTo="2021-01-05")
    body["physicalSides"][0].pop("quantityPolicy")
    body["cashSides"] = []
    pair = {
        "code": "balance",
        "profile": "daily_index_cashout_v1",
        "side": "gas",
        "index": "synthetic_entry_daily",
        "spreadOwedToUs": "0",
        "spreadOwedByUs": "0",
        "paymentDay": 15,
        "statementPolicy": "final_statement_balance_v1",
        "statementBasis": "daily_imbalance_v1",
        "accountNetting": "net_accounts_v1",
        "calendarPolicy": template["cashSides"][0]["calendarPolicy"],
    }
    body["imbalanceCashouts"] = [pair]
    preview = c.call("gas/composition/preview", body)
    assert preview["unassessedDays"] == 0
    assert all(
        row["state"] == "not_applicable" and row["amount"] is None
        for row in preview["imbalanceRows"]
    )
    booked = c.call("gas/composition/book", body)
    assert c.call("gas/composition/book", body) == booked
    cat, trade, binding = (
        manifest["catalogId"],
        booked["tradeId"],
        booked["instrumentId"],
    )
    stored = json.loads(
        query(
            f"SELECT jsonb_agg(jsonb_build_array(slot,role,balance_side,cashout_profile,statement_basis,account_netting,statement_policy) ORDER BY slot) FROM trading.gas_component_terms WHERE instrument_id='{binding}'"
        )
    )
    assert stored == [
        [0, "physical", None, None, None, None, None],
        [
            1,
            "imbalance_cashout",
            "owed_to_us",
            pair["profile"],
            pair["statementBasis"],
            pair["accountNetting"],
            pair["statementPolicy"],
        ],
        [
            2,
            "imbalance_cashout",
            "owed_by_us",
            pair["profile"],
            pair["statementBasis"],
            pair["accountNetting"],
            pair["statementPolicy"],
        ],
    ], stored
    for field, value in [
        ("side", "missing"),
        ("statementBasis", "unknown"),
        ("spreadOwedToUs", None),
        ("accountNetting", "unknown"),
    ]:
        bad = deepcopy(body)
        bad["operationId"] = str(uuid4())
        if value is None:
            bad["imbalanceCashouts"][0].pop(field)
        else:
            bad["imbalanceCashouts"][0][field] = value
        assert (
            c.call("gas/composition/book", bad, expected=422)["code"]
            == "gas_composition_input"
        )
        staged_booking(query, manifest, body, bad, "gas_composition_input")
    linked = deepcopy(body)
    linked["operationId"] = str(uuid4())
    linked["physicalSides"].append(
        {
            **linked["physicalSides"][0],
            "code": "linked",
            "quantity": None,
            "link": {
                "source": "gas",
                "formula": "gross_less_fraction",
                "fraction": "0.02",
            },
        }
    )
    assert (
        c.call("gas/composition/book", linked, expected=422)["code"]
        == "gas_composition_input"
    )

    after = {
        **before,
        "snapshotId": initial_frame(c.call("workspace"), "2021-01-05")["id"],
    }

    def read_binding(
        context: dict[str, Any] | None = None, at: str = "2021-01-05T08:00:00Z"
    ):
        from tools.native_read_transport import select_context_inputs

        source = c.call(
            "gas/quantities/read",
            {
                "context": context or after,
                "tradeId": trade,
                "selectionPolicy": "operational_projection_v1",
            },
        )["context"]
        bind = (
            select_context_inputs(cat, source)
            + f"SELECT security.use_market_context('{cat}','{source['contextId']}');SELECT security.use_trading_context('{cat}','{at}');"
        )
        return bind

    def read(
        context: dict[str, Any] | None = None,
        profile: str = "trader",
        at: str = "2021-01-05T08:00:00Z",
    ):
        return json.loads(
            runtime_query(
                query,
                manifest,
                read_binding(context, at)
                + f"SELECT security.read_gas_valuation_balances('{cat}','{trade}','{binding}');",
                profile=profile,
            ).splitlines()[-1]
        )

    # No account is a complete read with empty dated scopes, never a booking refusal.
    empty = read()
    assert len(empty) == 1 and all(not day["accounts"] for day in empty[0]["days"]), (
        empty
    )
    principal = query(
        "SELECT principal_id FROM security.identity_bindings WHERE issuer='https://preview.invalid' AND subject='trader'"
    )
    for role in ["gas_operator", "gas_service_admin"]:
        query(
            f"INSERT INTO security.role_grants SELECT '{uuid4()}','{principal}',id,'{manifest['tenantId']}','{manifest['workspaceId']}',clock_timestamp()-interval '1 day',clock_timestamp()+interval '1 hour',false FROM security.roles WHERE code='{role}'"
        )
    obligation = c.call(
        "gas/quantities/read",
        {
            "context": after,
            "tradeId": trade,
            "selectionPolicy": "operational_projection_v1",
        },
    )["rows"][0]["obligationId"]

    def write(
        kind: str, details: dict[str, Any], day: str = "2021-01-01", trade_id=None
    ):
        proposal = {
            "context": after,
            "tradeId": trade_id or trade,
            "expectedRevision": 1,
            "day": day,
            "kind": kind,
            "details": details,
        }
        preview = c.call("gas/operations/preview", proposal)
        command = {
            "preview": proposal,
            "operationId": str(uuid4()),
            "previewHash": preview["previewHash"],
        }
        path = (
            "gas/operations/configure" if kind == "service" else "gas/operations/record"
        )
        result = c.call(path, command)
        assert c.call(path, command) == result
        return result

    own = write(
        "service",
        {
            "obligationId": obligation,
            "holderRole": "legal_entity",
            "externalReference": "synthetic-cashout-account",
            "expectedPreviousId": None,
            "validFrom": "2021-01-01",
            "validTo": "2021-01-05",
            "active": True,
            "statementPolicy": pair["statementPolicy"],
            "termsReference": "Synthetic operator agreement",
            "evidence": "Synthetic service evidence",
        },
    )
    accounts = c.call(
        "gas/operations/read", {"context": after, "tradeId": trade, "day": "2021-01-01"}
    )["state"]["accounts"]
    account = next(a for a in accounts if a["id"] == own["accountId"])
    heads = []
    frozen = None
    for day, amount in [
        ("2021-01-01", "300"),
        ("2021-01-02", "300"),
        ("2021-01-03", "-200"),
    ]:
        if day == "2021-01-03":
            frozen = c.call(
                "gas/quantities/read",
                {
                    "context": after,
                    "tradeId": trade,
                    "selectionPolicy": "operational_projection_v1",
                },
            )["context"]
        heads.append(
            write(
                "statement",
                {
                    "accountId": account["id"],
                    "serviceVersionId": account["version_id"],
                    "externalReference": "synthetic-" + day,
                    "expectedPreviousId": None,
                    "balance": amount,
                    "status": "final",
                    "reportedAt": "2021-01-05T00:00:00Z",
                    "includedMovementId": None,
                    "evidence": "Synthetic signed statement",
                },
                day,
            )
        )
    route_values(c, after, body, booked, [0, 1830, -640], 1, run_worker)
    rows = read()
    assert [
        day["accounts"][0]["statement"]["balance"]
        if day["accounts"][0]["statement"]
        else None
        for day in rows[0]["days"]
    ] == ["300", "300", "-200", None], rows
    earlier = {**after, "knowledgeMode": "retained", "contextId": frozen["contextId"]}
    c.select_inputs(frozen)
    assert read(earlier)[0]["days"][2]["accounts"][0]["statement"] is None
    c.call("date-schedules/context", {"effectiveOn": "2021-01-05", "mode": "current"})
    before_d4 = c.call(
        "gas/quantities/read",
        {
            "context": after,
            "tradeId": trade,
            "selectionPolicy": "operational_projection_v1",
        },
    )["context"]
    write(
        "statement",
        {
            "accountId": account["id"],
            "serviceVersionId": account["version_id"],
            "externalReference": "synthetic-2021-01-04",
            "expectedPreviousId": None,
            "balance": "-200",
            "status": "final",
            "reportedAt": "2021-01-05T00:00:00Z",
            "includedMovementId": None,
            "evidence": "Synthetic late fourth day statement",
        },
        "2021-01-04",
    )
    route_values(c, after, body, booked, [0, 1830, -1300], 0, run_worker, queued=False)
    c.select_inputs(before_d4)
    historical = c.call(
        "gas/composition/editor",
        {
            "context": {
                **after,
                "knowledgeMode": "retained",
                "contextId": before_d4["contextId"],
            },
            "tradeId": trade,
        },
    )["valuation"]
    assert historical["unassessedDays"] == 1 and historical["presentValue"] == "1190", (
        historical
    )
    c.call("date-schedules/context", {"effectiveOn": "2021-01-05", "mode": "current"})
    # The administrator loads the same cash-out profile on a started term.
    from tools.gas_pricing_fixture import ADMINISTRATOR

    def load_pair(
        suffix: str, basis: str, index: str = "synthetic_entry_daily", spread: str = "0"
    ):
        terms = deepcopy(body)
        terms.update(snapshotId=after["snapshotId"], operationId=str(uuid4()))
        terms["imbalanceCashouts"][0].update(
            statementBasis=basis,
            index=index,
            spreadOwedToUs=spread,
            spreadOwedByUs=spread,
        )
        loaded = admin_load({"administrator": ADMINISTRATOR[0], "composition": terms})
        assert loaded.returncode == 0, loaded.stderr
        held = json.loads(loaded.stdout)
        source = c.call(
            "gas/quantities/read",
            {
                "context": after,
                "tradeId": held["tradeId"],
                "selectionPolicy": "operational_projection_v1",
            },
        )["rows"][0]["obligationId"]
        owner = write(
            "service",
            {
                "obligationId": source,
                "holderRole": "legal_entity",
                "externalReference": "synthetic-" + suffix + "-account",
                "expectedPreviousId": None,
                "validFrom": "2021-01-01",
                "validTo": "2021-01-05",
                "active": True,
                "statementPolicy": pair["statementPolicy"],
                "termsReference": "Synthetic service terms",
                "evidence": "Synthetic service evidence",
            },
            trade_id=held["tradeId"],
        )
        accounts = c.call(
            "gas/operations/read",
            {"context": after, "tradeId": held["tradeId"], "day": "2021-01-01"},
        )["state"]["accounts"]
        version = next(
            account["version_id"]
            for account in accounts
            if account["id"] == owner["accountId"]
        )
        for day, amount in [
            ("2021-01-01", "300"),
            ("2021-01-02", "300"),
            ("2021-01-03", "-200"),
        ]:
            write(
                "statement",
                {
                    "accountId": owner["accountId"],
                    "serviceVersionId": version,
                    "externalReference": "synthetic-" + suffix + "-" + day,
                    "expectedPreviousId": None,
                    "balance": amount,
                    "status": "final",
                    "reportedAt": "2021-01-05T00:00:00Z",
                    "includedMovementId": None,
                    "evidence": "Synthetic operator statement",
                },
                day,
                held["tradeId"],
            )
        return terms, held, owner, version

    monthly, month_trade, month_account, month_version = load_pair(
        "monthly", "month_to_date_balance_v1"
    )
    route_values(c, after, monthly, month_trade, [0, 900, -1600], 1, run_worker)
    delayed, delayed_trade, _, _ = load_pair(
        "delayed", "daily_imbalance_v1", "synthetic_entry_delayed"
    )
    forecast = route_values(
        c,
        after,
        delayed,
        delayed_trade,
        [0, 1830, -640],
        1,
        run_worker,
        unpublished=True,
    )
    assert (
        forecast["measures"]["unrealized"] == "-640"
        and forecast["measures"]["realizedUnsettled"] == "1830"
    )
    _, negative_trade, _, _ = load_pair("negative", "daily_imbalance_v1", spread="-4")
    negative = c.call(
        "gas/composition/editor",
        {"context": after, "tradeId": negative_trade["tradeId"]},
    )["valuation"]
    negative_day = next(
        row
        for row in negative["imbalanceRows"]
        if row["day"] == "2021-01-01" and row["balanceSide"] == "owed_to_us"
    )
    assert negative_day["amount"] == "-300", negative_day
    payment = {
        "operationId": str(uuid4()),
        "tradeId": negative_trade["tradeId"],
        "expectedRevision": 1,
        "slot": 1,
        "businessKey": "synthetic-negative-index",
        "paidAt": "2021-01-05T01:00:00Z",
        "currency": CURRENCY,
        "amount": "-300",
        "allocations": [{"occurrence": 0, "amount": "-300"}],
    }
    try:
        runtime_query(
            query,
            manifest,
            f"SELECT security.record_gas_cash_payment('{cat}','{json.dumps(payment)}'::jsonb,'2021-01-05T08:00:00Z');",
        )
    except RuntimeError as error:
        assert "gas_payment_amount" in str(error), str(error)
    else:
        raise AssertionError(
            "A payment against the entry direction at a negative price was accepted"
        )
    counterparty = write(
        "service",
        {
            "obligationId": obligation,
            "holderRole": "counterparty",
            "externalReference": "synthetic-other-holder",
            "expectedPreviousId": None,
            "validFrom": "2021-01-01",
            "validTo": "2021-01-05",
            "active": True,
            "statementPolicy": pair["statementPolicy"],
            "termsReference": "Synthetic counterparty service",
            "evidence": "Synthetic counterparty service evidence",
        },
    )
    assert all(
        [a["accountId"] for a in d["accounts"]] == [account["id"]]
        for d in read()[0]["days"]
    )
    counterparty_version = next(
        a["version_id"]
        for a in c.call(
            "gas/operations/read",
            {"context": after, "tradeId": trade, "day": "2021-01-01"},
        )["state"]["accounts"]
        if a["id"] == counterparty["accountId"]
    )
    counterparty_head = write(
        "statement",
        {
            "accountId": counterparty["accountId"],
            "serviceVersionId": counterparty_version,
            "externalReference": "synthetic-counterparty-statement",
            "expectedPreviousId": None,
            "balance": "-100",
            "status": "final",
            "reportedAt": "2021-01-05T00:00:00Z",
            "includedMovementId": None,
            "evidence": "Synthetic counterparty balance",
        },
    )
    net = {
        "operationId": str(uuid4()),
        "tradeId": trade,
        "expectedRevision": 1,
        "sourceSlot": 0,
        "month": "2021-01-01",
        "paidAt": "2021-01-05T01:00:00Z",
        "currency": CURRENCY,
        "amount": "1190",
        "toUs": [
            {"occurrence": 0, "amount": "900"},
            {"occurrence": 1, "amount": "930"},
        ],
        "byUs": [{"occurrence": 2, "amount": "-640"}],
    }

    def settle(command: dict[str, Any]):
        wire = json.dumps(command).replace("'", "''")
        return json.loads(
            runtime_query(
                query,
                manifest,
                f"SELECT security.record_gas_cash_settlement('{cat}','{wire}'::jsonb,'2021-01-05T08:00:00Z');",
            )
        )

    # A failed net conservation check rolls back both child payment facts.
    before_payments = query(
        f"SELECT count(*) FROM trading.gas_cash_payments WHERE trade_id='{trade}'"
    )
    try:
        settle({**net, "operationId": str(uuid4()), "amount": "1191"})
    except RuntimeError as error:
        assert "gas_settlement_amount" in str(error), str(error)
    else:
        raise AssertionError(
            "A net amount inconsistent with its directional allocations was accepted"
        )
    assert (
        query(
            f"SELECT count(*) FROM trading.gas_cash_payments WHERE trade_id='{trade}'"
        )
        == before_payments
    )
    settled = settle(net)
    assert settle(net) == settled
    same = settle({**net, "operationId": str(uuid4())})
    assert same["settlementId"] == settled["settlementId"]
    amounts = json.loads(
        query(
            f"SELECT jsonb_agg(jsonb_build_array(p.slot,p.amount::text) ORDER BY p.slot) FROM trading.gas_cash_settlements s JOIN trading.gas_cash_payments p ON p.catalog_id=s.catalog_id AND p.id IN(s.to_us_payment_id,s.by_us_payment_id) WHERE s.id='{settled['settlementId']}'"
        )
    )
    assert amounts == [[1, "1830"], [2, "-640"]], amounts
    # A known receipt cannot be disclosed as a settlement before its paid instant.
    for instant, expected in [
        ("2021-01-05T00:00:00Z", "0"),
        ("2021-01-05T08:00:00Z", "1"),
    ]:
        visible = runtime_query(
            query,
            manifest,
            read_binding(at=instant)
            + f"SELECT count(*) FROM trading.gas_cash_settlements WHERE id='{settled['settlementId']}';",
        ).splitlines()[-1]
        if visible != expected:
            failures.append(
                f"settlement business time: {instant}: expected {expected}, got {visible}"
            )
    try:
        settle(
            {
                **net,
                "operationId": str(uuid4()),
                "amount": "1200",
                "toUs": [
                    {"occurrence": 0, "amount": "910"},
                    {"occurrence": 1, "amount": "930"},
                ],
            }
        )
    except RuntimeError as error:
        assert "gas_settlement_conflict" in str(error), str(error)
    else:
        raise AssertionError("A second net settlement of the month was accepted")
    correction = write(
        "statement",
        {
            "accountId": account["id"],
            "serviceVersionId": account["version_id"],
            "externalReference": "synthetic-2021-01-01",
            "expectedPreviousId": heads[0]["id"],
            "balance": "-100",
            "status": "final",
            "reportedAt": "2021-01-05T00:00:00Z",
            "includedMovementId": None,
            "evidence": "Synthetic sign correction",
        },
    )
    corrected = c.call("gas/composition/editor", {"context": after, "tradeId": trade})[
        "valuation"
    ]
    received = next(
        row
        for row in corrected["imbalanceRows"]
        if row["day"] == "2021-01-01" and row["balanceSide"] == "owed_to_us"
    )
    paid = next(
        row
        for row in corrected["imbalanceRows"]
        if row["day"] == "2021-01-01" and row["balanceSide"] == "owed_by_us"
    )
    assert (
        received["accrued"],
        received["paid"],
        received["outstanding"],
        received["cashState"],
    ) == ("0", "900", "-900", "Overpaid"), received
    assert paid["accrued"] == "-300", paid

    def transfer(
        buyer, buyer_version, seller, seller_version, owner_trade, reference: str
    ):
        agreed = write(
            "imbalance",
            {
                "buyerAccountId": buyer,
                "buyerVersionId": buyer_version,
                "sellerAccountId": seller,
                "sellerVersionId": seller_version,
                "externalReference": reference,
                "quantity": "50",
                "price": "3",
                "agreedAt": "2021-01-05T01:00:00Z",
                "dueAt": "2021-02-02T00:00:00Z",
                "decimalPlaces": 2,
                "roundingPolicy": "currency_minor_units_to_even_v1",
                "profile": "paired_offsetting_imbalance_v1",
                "evidence": "Synthetic paired transfer",
            },
            trade_id=owner_trade,
        )
        for side in ["counterparty", "pipeline"]:
            write(
                "response",
                {
                    "nominationId": None,
                    "imbalanceId": agreed["id"],
                    "side": side,
                    "decision": "approved",
                    "quantity": "50",
                    "externalReference": reference + "-" + side,
                    "respondedAt": "2021-01-05T02:00:00Z",
                    "expectedPreviousId": None,
                    "evidence": "Synthetic transfer approval",
                },
                trade_id=owner_trade,
            )
        write(
            "imbalance_apply",
            {"imbalanceId": agreed["id"], "evidence": "Synthetic accepted transfer"},
            trade_id=owner_trade,
        )

    transfer(
        counterparty["accountId"],
        counterparty_version,
        month_account["accountId"],
        month_version,
        month_trade["tradeId"],
        "synthetic-month-transfer",
    )
    # This revised report excludes the earlier movement, so current balance is
    # +150. A second accepted movement sends 50 to the daily-basis owned account.
    write(
        "statement",
        {
            "accountId": counterparty["accountId"],
            "serviceVersionId": counterparty_version,
            "externalReference": "synthetic-counterparty-statement",
            "expectedPreviousId": counterparty_head["id"],
            "balance": "100",
            "status": "final",
            "reportedAt": "2021-01-05T00:00:00Z",
            "includedMovementId": None,
            "evidence": "Synthetic corrected counterparty balance",
        },
    )
    transfer(
        account["id"],
        account["version_id"],
        counterparty["accountId"],
        counterparty_version,
        trade,
        "synthetic-daily-transfer",
    )
    from tools.check_portfolio_risk import VIEW

    holdings = c.call(
        "trading/blotter",
        {"context": {**after, "convention": "trading_workspace_v1"}, "view": VIEW},
    )["holdings"]
    assert (
        next(row for row in holdings if row["tradeId"] == month_trade["tradeId"])[
            "unavailableReason"
        ]
        == "gas_imbalance_transfer"
    )
    assert (
        next(row for row in holdings if row["tradeId"] == trade)["presentValue"]
        == "-1710"
    )
    write(
        "statement",
        {
            "accountId": account["id"],
            "serviceVersionId": account["version_id"],
            "externalReference": "synthetic-2021-01-01",
            "expectedPreviousId": correction["id"],
            "balance": None,
            "status": "withdrawn",
            "reportedAt": "2021-01-05T00:00:00Z",
            "includedMovementId": None,
            "evidence": "Synthetic withdrawn statement",
        },
    )
    assert read()[0]["days"][0]["accounts"][0]["statement"]["status"] == "withdrawn"
    withdrawn = c.call("gas/composition/editor", {"context": after, "tradeId": trade})[
        "valuation"
    ]
    paid_unknown = next(
        row
        for row in withdrawn["imbalanceRows"]
        if row["day"] == "2021-01-01" and row["balanceSide"] == "owed_to_us"
    )
    assert (
        paid_unknown["cashState"] == "UnassessedPaid"
        and paid_unknown["paid"] == "900"
        and paid_unknown["accrued"] is None
        and paid_unknown["outstanding"] is None
    ), paid_unknown
    assert paid_unknown["statements"][0]["status"] == "withdrawn"
    # Account and service scope is selected under both temporal axes.
    frozen_service = c.call(
        "gas/quantities/read",
        {
            "context": after,
            "tradeId": trade,
            "selectionPolicy": "operational_projection_v1",
        },
    )["context"]
    write(
        "service",
        {
            "obligationId": obligation,
            "holderRole": "legal_entity",
            "externalReference": "synthetic-cashout-account",
            "expectedPreviousId": account["version_id"],
            "validFrom": "2021-01-02",
            "validTo": "2021-01-05",
            "active": True,
            "statementPolicy": pair["statementPolicy"],
            "termsReference": "Synthetic revised service dates",
            "evidence": "Synthetic service correction",
        },
    )
    assert not read()[0]["days"][0]["accounts"]
    c.select_inputs(frozen_service)
    assert read(
        {**after, "knowledgeMode": "retained", "contextId": frozen_service["contextId"]}
    )[0]["days"][0]["accounts"]
    c.call("date-schedules/context", {"effectiveOn": "2021-01-05", "mode": "current"})
    earlier_business = {
        **after,
        "snapshotId": initial_frame(c.call("workspace"), "2021-01-02")["id"],
    }
    assert all(
        not day["accounts"]
        for day in read(earlier_business, at="2021-01-02T08:00:00Z")[0]["days"]
    )

    # P&L includes complete recorded cash, with quantity-only changes in residual.
    def pnl_checks():
        nonlocal after
        _terms, position, owner, version = load_pair("pnl", "daily_imbalance_v1")
        original = after
        later = {
            **after,
            "snapshotId": next(
                frame["id"]
                for frame in c.call("workspace")["frames"]
                if frame["at"].startswith("2021-01-15T08:")
            ),
        }
        policies = c.call("portfolio/pnl/policies")
        endpoint = lambda context: {
            "snapshotId": context["snapshotId"],
            "convention": "trading_workspace_v1",
            "knowledgeMode": "at",
        }

        def pnl():
            cutoff = c.call(
                "gas/quantities/read",
                {
                    "context": later,
                    "tradeId": position["tradeId"],
                    "selectionPolicy": "operational_projection_v1",
                },
            )["context"]["knownAt"]
            request = {
                "opening": endpoint(original),
                "closing": endpoint(later),
                "knownAt": cutoff,
                "bookIds": [],
                "portfolioIds": [],
                "tradeIds": [position["tradeId"]],
                "accountingPolicy": policies["accounting"],
                "attributionPolicy": policies["attribution"],
                "factorPolicy": policies["factors"],
                "factorBump": policies["factorBump"]["offered"],
                "time": {
                    "mode": "opening_to_closing_clock_v1",
                    "policy": policies["clockPolicy"],
                    "clock": None,
                },
            }
            c.call("profile", {"profile": "risk"})
            try:
                return c.call("portfolio/pnl/run", request, timeout=300)["report"]
            finally:
                c.call("profile", {"profile": "trader"})

        missing = pnl()["totals"][0]["values"]
        assert (
            missing["incomplete"]
            and missing["openingUnassessedDays"]
            == missing["closingUnassessedDays"]
            == 1
        ), missing
        write(
            "statement",
            {
                "accountId": owner["accountId"],
                "serviceVersionId": version,
                "externalReference": "synthetic-pnl-2021-01-04",
                "expectedPreviousId": None,
                "balance": "0",
                "status": "final",
                "reportedAt": "2021-01-05T00:00:00Z",
                "includedMovementId": None,
                "evidence": "Synthetic complete cash-out",
            },
            "2021-01-04",
            position["tradeId"],
        )
        try:
            after = later
            # The exact native statement identity is retained by the statement table.
            previous_id = query(
                f"SELECT id FROM trading.gas_balance_statements WHERE account_id='{owner['accountId']}' AND day='2021-01-01' ORDER BY revision DESC LIMIT 1"
            )
            write(
                "statement",
                {
                    "accountId": owner["accountId"],
                    "serviceVersionId": version,
                    "externalReference": "synthetic-pnl-2021-01-01",
                    "expectedPreviousId": previous_id,
                    "balance": "200",
                    "status": "final",
                    "reportedAt": "2021-01-15T00:00:00Z",
                    "includedMovementId": None,
                    "evidence": "Synthetic later effective correction",
                },
                trade_id=position["tradeId"],
            )
            values = pnl()["totals"][0]["values"]
            assert (
                values["residual"]["amount"] == "-300"
                and values["economicPnl"]["amount"] == "-300"
                and not values["incomplete"]
            ), values
            for amount in ["900", "600"]:
                cash = {
                    "operationId": str(uuid4()),
                    "tradeId": position["tradeId"],
                    "expectedRevision": 1,
                    "slot": 1,
                    "businessKey": "synthetic-pnl-cash",
                    "paidAt": "2021-01-06T01:00:00Z",
                    "currency": CURRENCY,
                    "amount": amount,
                    "allocations": [{"occurrence": 0, "amount": amount}],
                }
                runtime_query(
                    query,
                    manifest,
                    f"SELECT security.record_gas_cash_payment('{cat}','{json.dumps(cash)}'::jsonb,'2021-01-15T08:00:00Z');",
                )
                values = pnl()["totals"][0]["values"]
                assert (
                    values["cash"]["amount"] == amount
                    and values["economicPnl"]["amount"] == "-300"
                ), values
        finally:
            after = original
        print(
            "PASS cash-out P&L: explicit endpoint coverage, quantity residual and complete revised cash ledger",
            flush=True,
        )

    try:
        pnl_checks()
    except (AssertionError, RuntimeError, KeyError) as error:
        failures.append("cash-out P&L: " + str(error))

    # A running amendment carries the cash-out (D497): each binding values and settles its own days of the month.
    def amendment_checks():
        from tools.check_gas_running_amendment import RUNNING

        second = {
            **before,
            "snapshotId": initial_frame(c.call("workspace"), "2021-01-02")["id"],
        }

        def operation(
            context: dict[str, Any],
            held,
            revision: int,
            kind: str,
            details: dict[str, Any],
            day: str = "2021-01-01",
        ):
            proposal = {
                "context": context,
                "tradeId": held,
                "expectedRevision": revision,
                "day": day,
                "kind": kind,
                "details": details,
            }
            preview = c.call("gas/operations/preview", proposal)
            path = (
                "gas/operations/configure"
                if kind == "service"
                else "gas/operations/record"
            )
            return c.call(
                path,
                {
                    "preview": proposal,
                    "operationId": str(uuid4()),
                    "previewHash": preview["previewHash"],
                },
            )

        def booked(basis: str, sides=None):
            terms = deepcopy(body)
            terms["operationId"] = str(uuid4())
            terms["imbalanceCashouts"][0]["statementBasis"] = basis
            if sides is not None:
                terms["physicalSides"] = sides
            return terms, c.call("gas/composition/book", terms)

        def opened(held, reference: str):
            source = c.call(
                "gas/quantities/read",
                {
                    "context": second,
                    "tradeId": held,
                    "selectionPolicy": "operational_projection_v1",
                },
            )["rows"][0]["obligationId"]
            owner = operation(
                second,
                held,
                1,
                "service",
                {
                    "obligationId": source,
                    "holderRole": "legal_entity",
                    "externalReference": reference,
                    "expectedPreviousId": None,
                    "validFrom": "2021-01-01",
                    "validTo": "2021-01-05",
                    "active": True,
                    "statementPolicy": pair["statementPolicy"],
                    "termsReference": "Synthetic service terms",
                    "evidence": "Synthetic service evidence",
                },
            )
            listed = c.call(
                "gas/operations/read",
                {"context": second, "tradeId": held, "day": "2021-01-01"},
            )["state"]["accounts"]
            return owner["accountId"], next(
                a["version_id"] for a in listed if a["id"] == owner["accountId"]
            )

        def statement(
            context: dict[str, Any],
            held,
            revision: int,
            owner,
            day: str,
            balance: str,
            reported: str,
        ):
            operation(
                context,
                held,
                revision,
                "statement",
                {
                    "accountId": owner[0],
                    "serviceVersionId": owner[1],
                    "externalReference": f"synthetic-amended-{held[:8]}-{day}",
                    "expectedPreviousId": None,
                    "balance": balance,
                    "status": "final",
                    "reportedAt": reported,
                    "includedMovementId": None,
                    "evidence": "Synthetic amended statement",
                },
                day,
            )

        def amendment(
            terms: dict[str, Any],
            held: dict[str, Any],
            effective: str,
            ended: tuple = (),
            basis: str | None = None,
        ):
            draft = c.call(
                "tickets/trade",
                {
                    "context": before,
                    "tradeId": held["tradeId"],
                    "bindingId": held["instrumentId"],
                    "revision": 1,
                },
            )["draft"]
            draft["sides"] = [
                side for side in draft["sides"] if side["code"] not in ended
            ]
            next(side for side in draft["sides"] if side["code"] == "gas")[
                "values"
            ].update(delivery_from=effective)
            if basis is not None:
                next(side for side in draft["sides"] if side["code"] == "balance")[
                    "values"
                ].update(imbalance_statement_basis=basis)
            return {
                "context": second,
                "draft": draft,
                "tradeId": held["tradeId"],
                "bindingId": held["instrumentId"],
                "expectedRevision": 1,
                "definitionRevisionId": terms["definitionRevisionId"],
                "reason": "Synthetic change from a gas day forward",
                "policy": RUNNING,
                "effectiveDay": effective,
                "operationId": str(uuid4()),
            }

        def quantities(held, binding):
            rows = c.call(
                "tickets/trade",
                {
                    "context": after,
                    "tradeId": held,
                    "bindingId": binding,
                    "revision": 2,
                },
            )["imbalanceRows"]
            return {
                (row["day"], row["balanceSide"]): row["quantity"]
                for row in rows
                if row["quantity"] not in (None, "0")
            }, rows

        # Month-to-date balances 300, 500, 200 and 600 are daily imbalances of 300, 200, -300 and 400; daily statements report those.
        for basis, reported in [
            ("month_to_date_balance_v1", ["300", "500", "200", "600"]),
            ("daily_imbalance_v1", ["300", "200", "-300", "400"]),
        ]:
            terms, held = booked(basis)
            owner = opened(held["tradeId"], "synthetic-amended-" + basis)
            statement(
                second,
                held["tradeId"],
                1,
                owner,
                "2021-01-01",
                reported[0],
                "2021-01-02T00:00:00Z",
            )
            amended = c.call("tickets/amend", amendment(terms, held, "2021-01-03"))
            kept, successor = held["instrumentId"], amended["instrumentId"]
            assert amended["revision"] == 2 and successor != kept, amended
            for day, balance in zip(
                ["2021-01-02", "2021-01-03", "2021-01-04"], reported[1:]
            ):
                statement(
                    after,
                    held["tradeId"],
                    2,
                    owner,
                    day,
                    balance,
                    "2021-01-05T00:00:00Z",
                )
            early, rows = quantities(held["tradeId"], kept)
            assert early == {
                ("2021-01-01", "owed_to_us"): "300",
                ("2021-01-02", "owed_to_us"): "200",
            }, (basis, rows)
            late, rows = quantities(held["tradeId"], successor)
            assert late == {
                ("2021-01-03", "owed_by_us"): "300",
                ("2021-01-04", "owed_to_us"): "400",
            }, (basis, rows)
            if basis != "month_to_date_balance_v1":
                continue

            # The month is settled once by each binding, for its own days.
            def settle(command: dict[str, Any]):
                wire = json.dumps(command).replace("'", "''")
                return json.loads(
                    runtime_query(
                        query,
                        manifest,
                        f"SELECT security.record_gas_cash_settlement('{cat}','{wire}'::jsonb,'2021-01-05T08:00:00Z');",
                    )
                )

            month = {
                "tradeId": held["tradeId"],
                "expectedRevision": 2,
                "sourceSlot": 0,
                "month": "2021-01-01",
                "paidAt": "2021-01-05T01:00:00Z",
                "currency": CURRENCY,
            }

            def refused(command: dict[str, Any], code: str):
                try:
                    settle(command)
                except RuntimeError as error:
                    assert code in str(error), (code, str(error))
                else:
                    raise AssertionError("Settlement accepted: " + json.dumps(command))

            refused(
                {
                    **month,
                    "operationId": str(uuid4()),
                    "amount": "900",
                    "toUs": [{"occurrence": 0, "amount": "900"}],
                    "byUs": [],
                },
                "gas_settlement_binding",
            )
            refused(
                {
                    **month,
                    "operationId": str(uuid4()),
                    "bindingId": kept,
                    "amount": "1320",
                    "toUs": [{"occurrence": 3, "amount": "1320"}],
                    "byUs": [],
                },
                "gas_payment_occurrence",
            )
            first = settle(
                {
                    **month,
                    "operationId": str(uuid4()),
                    "bindingId": kept,
                    "amount": "1520",
                    "toUs": [
                        {"occurrence": 0, "amount": "900"},
                        {"occurrence": 1, "amount": "620"},
                    ],
                    "byUs": [],
                }
            )
            second_half = settle(
                {
                    **month,
                    "operationId": str(uuid4()),
                    "bindingId": successor,
                    "amount": "360",
                    "toUs": [{"occurrence": 1, "amount": "1320"}],
                    "byUs": [{"occurrence": 0, "amount": "-960"}],
                }
            )
            settled = json.loads(
                query(
                    f"SELECT jsonb_agg(jsonb_build_array(instrument_id,month,amount::text) ORDER BY amount) FROM trading.gas_cash_settlements WHERE trade_id='{held['tradeId']}'"
                )
            )
            assert settled == [
                [successor, "2021-01-01", "360"],
                [kept, "2021-01-01", "1520"],
            ], settled
            assert first["settlementId"] != second_half["settlementId"]
        # Cash settled for a day on or after the effective day refuses the amendment, as any recorded payment does (D475).
        terms, held = booked("daily_imbalance_v1")
        # A working read certifies the booked revision's knowledge before cash is recorded against it.
        c.call(
            "gas/payments/read",
            {
                "context": after,
                "tradeId": held["tradeId"],
                "bindingId": held["instrumentId"],
            },
        )
        recorded = {
            "operationId": str(uuid4()),
            "tradeId": held["tradeId"],
            "expectedRevision": 1,
            "sourceSlot": 0,
            "month": "2021-01-01",
            "paidAt": "2021-01-05T01:00:00Z",
            "currency": CURRENCY,
            "amount": "100",
            "toUs": [{"occurrence": 2, "amount": "100"}],
            "byUs": [],
        }

        def record(command: dict[str, Any]):
            wire = json.dumps(command).replace("'", "''")
            return json.loads(
                runtime_query(
                    query,
                    manifest,
                    f"SELECT security.record_gas_cash_settlement('{cat}','{wire}'::jsonb,'2021-01-05T08:00:00Z');",
                )
            )

        outcome = record(recorded)
        blocked = c.call(
            "tickets/amend", amendment(terms, held, "2021-01-03"), expected=422
        )
        assert blocked["code"] == "gas_amendment_paid", blocked
        assert (
            c.call("tickets/amend", amendment(terms, held, "2021-01-04"))["revision"]
            == 2
        )
        # After the amendment the same operation returns its first outcome; the same settlement under a new operation must
        # name its binding. A working read certifies the amended revision first.
        c.call(
            "gas/payments/read",
            {
                "context": after,
                "tradeId": held["tradeId"],
                "bindingId": held["instrumentId"],
            },
        )
        assert record(recorded) == outcome
        try:
            record({**recorded, "operationId": str(uuid4()), "expectedRevision": 2})
        except RuntimeError as error:
            assert "gas_settlement_binding" in str(error), str(error)
        else:
            raise AssertionError(
                "A settlement without its binding was accepted after the amendment"
            )
        print(
            "PASS cash-out across a running amendment: each binding values its own days, a month-to-date successor continues from the day before, "
            "each binding settles its own days of the month, and settled cash on or after the effective day refuses",
            flush=True,
        )

    def repeated_amendment_checks():
        """Three bindings share one month-to-date account; a later correction never changes an earlier knowledge view."""
        from tools.check_gas_running_amendment import RUNNING

        second = {
            **before,
            "snapshotId": initial_frame(c.call("workspace"), "2021-01-02")["id"],
        }
        terms = deepcopy(body)
        terms["operationId"] = str(uuid4())
        terms["imbalanceCashouts"][0]["statementBasis"] = "month_to_date_balance_v1"
        held = c.call("gas/composition/book", terms)
        trade_id, first = held["tradeId"], held["instrumentId"]
        obligation = c.call(
            "gas/quantities/read",
            {
                "context": second,
                "tradeId": trade_id,
                "selectionPolicy": "operational_projection_v1",
            },
        )["rows"][0]["obligationId"]

        def operation(
            context: dict[str, Any],
            revision: int,
            kind: str,
            details: dict[str, Any],
            day: str,
        ):
            proposal = {
                "context": context,
                "tradeId": trade_id,
                "expectedRevision": revision,
                "day": day,
                "kind": kind,
                "details": details,
            }
            preview = c.call("gas/operations/preview", proposal)
            path = (
                "gas/operations/configure"
                if kind == "service"
                else "gas/operations/record"
            )
            return c.call(
                path,
                {
                    "preview": proposal,
                    "operationId": str(uuid4()),
                    "previewHash": preview["previewHash"],
                },
            )

        owner = operation(
            second,
            1,
            "service",
            {
                "obligationId": obligation,
                "holderRole": "legal_entity",
                "externalReference": "synthetic-repeated-cashout-account",
                "expectedPreviousId": None,
                "validFrom": "2021-01-01",
                "validTo": "2021-01-05",
                "active": True,
                "statementPolicy": pair["statementPolicy"],
                "termsReference": "Synthetic continuing service terms",
                "evidence": "Synthetic service evidence",
            },
            "2021-01-01",
        )["accountId"]
        version = next(
            a["version_id"]
            for a in c.call(
                "gas/operations/read",
                {"context": second, "tradeId": trade_id, "day": "2021-01-01"},
            )["state"]["accounts"]
            if a["id"] == owner
        )

        def amend(binding, revision: int, day: str):
            draft = deepcopy(
                c.call(
                    "tickets/trade",
                    {
                        "context": second,
                        "tradeId": trade_id,
                        "bindingId": binding,
                        "revision": revision,
                    },
                )["draft"]
            )
            next(side for side in draft["sides"] if side["code"] == "gas")["values"][
                "delivery_from"
            ] = day
            return c.call(
                "tickets/amend",
                {
                    "context": second,
                    "draft": draft,
                    "tradeId": trade_id,
                    "bindingId": binding,
                    "expectedRevision": revision,
                    "definitionRevisionId": terms["definitionRevisionId"],
                    "reason": "Synthetic repeated forward amendment",
                    "policy": RUNNING,
                    "effectiveDay": day,
                    "operationId": str(uuid4()),
                },
            )

        middle = amend(first, 1, "2021-01-03")["instrumentId"]
        latest = amend(middle, 2, "2021-01-04")["instrumentId"]
        assert len({first, middle, latest}) == 3

        def statement(day: str, balance: str, previous=None):
            return operation(
                after,
                3,
                "statement",
                {
                    "accountId": owner,
                    "serviceVersionId": version,
                    "externalReference": "synthetic-repeated-cashout-" + day,
                    "expectedPreviousId": previous,
                    "balance": balance,
                    "status": "final",
                    "reportedAt": "2021-01-05T00:00:00Z",
                    "includedMovementId": None,
                    "evidence": "Synthetic repeated-amendment statement",
                },
                day,
            )

        receipts = {
            day: statement(day, balance)
            for day, balance in [
                ("2021-01-01", "300"),
                ("2021-01-02", "500"),
                ("2021-01-03", "200"),
                ("2021-01-04", "600"),
            ]
        }

        def quantities(binding, context: dict[str, Any] = after):
            rows = c.call(
                "tickets/trade",
                {
                    "context": context,
                    "tradeId": trade_id,
                    "bindingId": binding,
                    "revision": 3,
                },
            )["imbalanceRows"]
            return {
                (row["day"], row["balanceSide"]): row["quantity"]
                for row in rows
                if row["quantity"] not in (None, "0")
            }

        # Independent differences of the four reported balances: 300, 200, -300, 400. Neither amendment restarts the pool.
        expected = [
            {("2021-01-01", "owed_to_us"): "300", ("2021-01-02", "owed_to_us"): "200"},
            {("2021-01-03", "owed_by_us"): "300"},
            {("2021-01-04", "owed_to_us"): "400"},
        ]
        assert [quantities(binding) for binding in [first, middle, latest]] == expected
        frozen = c.call(
            "gas/quantities/read",
            {
                "context": after,
                "tradeId": trade_id,
                "bindingId": latest,
                "selectionPolicy": "operational_projection_v1",
            },
        )["context"]
        statement("2021-01-03", "250", receipts["2021-01-03"]["id"])
        # Correcting the middle binding's closing balance changes both adjacent differences: -250 and 350, conserving 600.
        assert quantities(first) == expected[0]
        assert quantities(middle) == {("2021-01-03", "owed_by_us"): "250"}
        assert quantities(latest) == {("2021-01-04", "owed_to_us"): "350"}
        try:
            c.select_inputs(frozen)
            pinned = {
                **after,
                "knowledgeMode": "retained",
                "contextId": frozen["contextId"],
            }
            assert [
                quantities(binding, pinned) for binding in [first, middle, latest]
            ] == expected
        finally:
            c.call(
                "date-schedules/context",
                {"effectiveOn": "2021-01-05", "mode": "current"},
            )
        print(
            "PASS repeated cash-out amendments: three bindings retain 300, 200, -300 and 400 of one month-to-date pool; "
            "a correction changes adjacent differences to -250 and 350 while the pinned knowledge view keeps the original figures",
            flush=True,
        )

    def amendment_edges():
        from tools.check_gas_running_amendment import RUNNING

        second = {
            **before,
            "snapshotId": initial_frame(c.call("workspace"), "2021-01-02")["id"],
        }

        def operation(
            context: dict[str, Any],
            held,
            revision: int,
            kind: str,
            details: dict[str, Any],
            day: str,
        ):
            proposal = {
                "context": context,
                "tradeId": held,
                "expectedRevision": revision,
                "day": day,
                "kind": kind,
                "details": details,
            }
            preview = c.call("gas/operations/preview", proposal)
            path = (
                "gas/operations/configure"
                if kind == "service"
                else "gas/operations/record"
            )
            return c.call(
                path,
                {
                    "preview": proposal,
                    "operationId": str(uuid4()),
                    "previewHash": preview["previewHash"],
                },
            )

        def booked(
            basis: str,
            sides: list[dict[str, str]] | None = None,
            book_id: str | None = None,
        ):
            terms = deepcopy(body)
            if book_id is not None:
                terms["bookId"] = book_id
            terms["operationId"] = str(uuid4())
            terms["imbalanceCashouts"][0]["statementBasis"] = basis
            if sides is not None:
                terms["physicalSides"] = sides
            return terms, c.call("gas/composition/book", terms)

        def account(
            context: dict[str, Any],
            held,
            revision: int,
            holder: str,
            reference: str,
            day: str,
            last: str,
            binding=None,
            on: str | None = None,
        ):
            # The account is opened on the obligation that delivers the day it is configured on.
            on = on or day
            rows = c.call(
                "gas/quantities/read",
                dict(
                    context=context,
                    tradeId=held,
                    selectionPolicy="operational_projection_v1",
                    **({"bindingId": binding} if binding else {}),
                ),
            )["rows"]
            obligation = next(row["obligationId"] for row in rows if row["day"] == on)
            owner = operation(
                context,
                held,
                revision,
                "service",
                {
                    "obligationId": obligation,
                    "holderRole": holder,
                    "externalReference": reference,
                    "expectedPreviousId": None,
                    "validFrom": day,
                    "validTo": last,
                    "active": True,
                    "statementPolicy": pair["statementPolicy"],
                    "termsReference": "Synthetic service terms",
                    "evidence": "Synthetic service evidence",
                },
                on,
            )
            listed = c.call(
                "gas/operations/read",
                dict(
                    context=context,
                    tradeId=held,
                    day=on,
                    **({"bindingId": binding} if binding else {}),
                ),
            )["state"]["accounts"]
            return owner["accountId"], next(
                a["version_id"] for a in listed if a["id"] == owner["accountId"]
            )

        def statement(
            context: dict[str, Any], held, revision: int, owner, day: str, balance: str
        ):
            reported = (
                "2021-01-02T00:00:00Z" if context is second else "2021-01-05T00:00:00Z"
            )
            operation(
                context,
                held,
                revision,
                "statement",
                {
                    "accountId": owner[0],
                    "serviceVersionId": owner[1],
                    "externalReference": f"synthetic-edge-{owner[0][:8]}-{day}",
                    "expectedPreviousId": None,
                    "balance": balance,
                    "status": "final",
                    "reportedAt": reported,
                    "includedMovementId": None,
                    "evidence": "Synthetic statement",
                },
                day,
            )

        def amendment(
            terms: dict[str, Any],
            held: dict[str, Any],
            effective: str,
            ended: tuple = (),
            basis: str | None = None,
        ):
            draft = c.call(
                "tickets/trade",
                {
                    "context": before,
                    "tradeId": held["tradeId"],
                    "bindingId": held["instrumentId"],
                    "revision": 1,
                },
            )["draft"]
            draft["sides"] = [
                side for side in draft["sides"] if side["code"] not in ended
            ]
            next(side for side in draft["sides"] if side["code"] == "gas")[
                "values"
            ].update(delivery_from=effective)
            if basis is not None:
                next(side for side in draft["sides"] if side["code"] == "balance")[
                    "values"
                ].update(imbalance_statement_basis=basis)
            return {
                "context": second,
                "draft": draft,
                "tradeId": held["tradeId"],
                "bindingId": held["instrumentId"],
                "expectedRevision": 1,
                "definitionRevisionId": terms["definitionRevisionId"],
                "reason": "Synthetic change from a gas day forward",
                "policy": RUNNING,
                "effectiveDay": effective,
                "operationId": str(uuid4()),
            }

        def ticket(held, binding):
            return c.call(
                "tickets/trade",
                {
                    "context": after,
                    "tradeId": held,
                    "bindingId": binding,
                    "revision": 2,
                },
                expected=(200, 422),
            )

        def quantities(held, binding):
            rows = ticket(held, binding)["imbalanceRows"]
            return {
                (row["day"], row["balanceSide"]): row["quantity"]
                for row in rows
                if row["quantity"] not in (None, "0")
            }

        edges = []

        def edge(name: str, check: Callable[..., Any]):
            try:
                check()
                print("PASS cash-out across a running amendment: " + name, flush=True)
            except (AssertionError, RuntimeError, KeyError) as error:
                edges.append(f"cash-out across a running amendment, {name}: {error}")

        # A kept binding whose cash-out side has no gas day it governs values its other sides; the cash-out is the successor's.
        def kept_without_days():
            early = {
                **body["physicalSides"][0],
                "code": "early",
                "deliveryFrom": "2021-01-01",
                "deliveryTo": "2021-01-03",
            }
            gas = {
                **body["physicalSides"][0],
                "deliveryFrom": "2021-01-03",
                "deliveryTo": "2021-01-05",
            }
            terms, held = booked("daily_imbalance_v1", [early, gas])
            amended = c.call(
                "tickets/amend", amendment(terms, held, "2021-01-03", ended=("early",))
            )
            kept = ticket(held["tradeId"], held["instrumentId"])
            assert c.last_status == 200 and not kept["imbalanceRows"], kept
            assert (
                ticket(held["tradeId"], amended["instrumentId"])
                and c.last_status == 200
            )

        edge(
            "a kept binding without cash-out days values its other sides",
            kept_without_days,
        )

        # An accepted transfer on any day of a month-to-date month refuses that month on every binding.
        def transfers():
            for day, refused in [("2021-01-01", "successor"), ("2021-01-04", "kept")]:
                terms, held = booked("month_to_date_balance_v1")
                trade_id = held["tradeId"]
                own = account(
                    second,
                    trade_id,
                    1,
                    "legal_entity",
                    "synthetic-transfer-own-" + day,
                    "2021-01-01",
                    "2021-01-05",
                )
                other = account(
                    second,
                    trade_id,
                    1,
                    "counterparty",
                    "synthetic-transfer-other-" + day,
                    "2021-01-01",
                    "2021-01-05",
                )
                amended = c.call("tickets/amend", amendment(terms, held, "2021-01-03"))
                for d, balance in zip(
                    ["2021-01-01", "2021-01-02", "2021-01-03", "2021-01-04"],
                    ["300", "500", "200", "600"],
                ):
                    statement(after, trade_id, 2, own, d, balance)
                statement(after, trade_id, 2, other, day, "-100")
                # The short counterparty account buys 50 of the long account's balance.
                agreed = operation(
                    after,
                    trade_id,
                    2,
                    "imbalance",
                    {
                        "buyerAccountId": other[0],
                        "buyerVersionId": other[1],
                        "sellerAccountId": own[0],
                        "sellerVersionId": own[1],
                        "externalReference": "synthetic-split-transfer-" + day,
                        "quantity": "50",
                        "price": "3",
                        "agreedAt": "2021-01-05T01:00:00Z",
                        "dueAt": "2021-02-02T00:00:00Z",
                        "decimalPlaces": 2,
                        "roundingPolicy": "currency_minor_units_to_even_v1",
                        "profile": "paired_offsetting_imbalance_v1",
                        "evidence": "Synthetic paired transfer",
                    },
                    day,
                )
                for side in ["counterparty", "pipeline"]:
                    operation(
                        after,
                        trade_id,
                        2,
                        "response",
                        {
                            "nominationId": None,
                            "imbalanceId": agreed["id"],
                            "side": side,
                            "decision": "approved",
                            "quantity": "50",
                            "externalReference": f"synthetic-split-transfer-{day}-{side}",
                            "respondedAt": "2021-01-05T02:00:00Z",
                            "expectedPreviousId": None,
                            "evidence": "Synthetic transfer approval",
                        },
                        day,
                    )
                operation(
                    after,
                    trade_id,
                    2,
                    "imbalance_apply",
                    {
                        "imbalanceId": agreed["id"],
                        "evidence": "Synthetic accepted transfer",
                    },
                    day,
                )
                binding = (
                    amended["instrumentId"]
                    if refused == "successor"
                    else held["instrumentId"]
                )
                got = ticket(trade_id, binding)
                assert "gas_imbalance_transfer" in json.dumps(got), (day, refused, got)

        edge(
            "a transfer anywhere in a split month-to-date month refuses it on both bindings",
            transfers,
        )

        # A cash-out carried across the amendment keeps its statement basis.
        def basis_change():
            terms, held = booked("daily_imbalance_v1")
            got = c.call(
                "tickets/amend",
                amendment(terms, held, "2021-01-03", basis="month_to_date_balance_v1"),
                expected=422,
            )
            assert got["code"] == "gas_amendment_cashout_basis", got

        edge("a changed statement basis refuses the amendment", basis_change)

        # Without an account carried onto it, a successor's month-to-date opening month is unassessed, as for a mid-month term.
        def not_carried():
            terms, held = booked("month_to_date_balance_v1")
            trade_id = held["tradeId"]
            ending = account(
                second,
                trade_id,
                1,
                "legal_entity",
                "synthetic-ending-account",
                "2021-01-01",
                "2021-01-03",
            )
            # A counterparty's account is carried too, but the cash-out reads only our legal entity's accounts.
            account(
                second,
                trade_id,
                1,
                "counterparty",
                "synthetic-carried-counterparty",
                "2021-01-01",
                "2021-01-05",
            )
            statement(second, trade_id, 1, ending, "2021-01-01", "300")
            amended = c.call("tickets/amend", amendment(terms, held, "2021-01-03"))
            statement(after, trade_id, 2, ending, "2021-01-02", "500")
            fresh = account(
                after,
                trade_id,
                2,
                "legal_entity",
                "synthetic-fresh-account",
                "2021-01-03",
                "2021-01-05",
                amended["instrumentId"],
            )
            for d, balance in [("2021-01-03", "200"), ("2021-01-04", "600")]:
                statement(after, trade_id, 2, fresh, d, balance)
            assert quantities(trade_id, amended["instrumentId"]) == {}, ticket(
                trade_id, amended["instrumentId"]
            )["imbalanceRows"]
            assert quantities(trade_id, held["instrumentId"]) == {
                ("2021-01-01", "owed_to_us"): "300",
                ("2021-01-02", "owed_to_us"): "200",
            }

        edge(
            "a successor without a carried account leaves its opening month unassessed",
            not_carried,
        )

        def mixed_opening_accounts():
            # This oracle values exactly the two started bindings, not the unrelated
            # transfer/refusal and amendment fixtures accumulated in the other books.
            book = str(uuid4())
            query(
                f"INSERT INTO trading.books SELECT catalog_id,'{book}',portfolio_id,'Synthetic mixed opening accounts',publication_order,effective_at "
                f"FROM trading.books WHERE(catalog_id,id)=('{cat}','{body['bookId']}');"
            )
            terms, held = booked("month_to_date_balance_v1", book_id=book)
            trade_id = held["tradeId"]
            carried = account(
                second,
                trade_id,
                1,
                "legal_entity",
                "synthetic-mixed-carried",
                "2021-01-01",
                "2021-01-05",
            )
            amended = c.call("tickets/amend", amendment(terms, held, "2021-01-03"))
            fresh = account(
                after,
                trade_id,
                2,
                "legal_entity",
                "synthetic-mixed-new",
                "2021-01-03",
                "2021-01-05",
                amended["instrumentId"],
            )
            for day, balance in [
                ("2021-01-01", "300"),
                ("2021-01-02", "500"),
                ("2021-01-03", "200"),
                ("2021-01-04", "600"),
            ]:
                statement(after, trade_id, 2, carried, day, balance)
            for day, balance in [("2021-01-03", "100"), ("2021-01-04", "150")]:
                statement(after, trade_id, 2, fresh, day, balance)
            rows = ticket(trade_id, amended["instrumentId"])["imbalanceRows"]
            assert {row["day"] for row in rows} == {"2021-01-03", "2021-01-04"}, rows
            assert all(row["quantity"] is None for row in rows), rows
            assert quantities(trade_id, held["instrumentId"]) == {
                ("2021-01-01", "owed_to_us"): "300",
                ("2021-01-02", "owed_to_us"): "200",
            }
            # The Blotter must preserve the same policy when preparing multiple started bindings together.
            # Kept cash is 300 x 3 + 200 x 3.10 = 1520; neither successor day has an assessed cash amount.
            holdings = c.call(
                "trading/blotter",
                {
                    "context": {**after, "convention": "trading_workspace_v1"},
                    "view": {**VIEW, "bookIds": [book]},
                },
            )["holdings"]
            assert len(holdings) == 2 and all(
                row["tradeId"] == trade_id for row in holdings
            ), (len(holdings), sorted({row["tradeId"] for row in holdings}))
            assert held["instrumentId"] != amended["instrumentId"], holdings
            assert all(
                row["unavailableReason"] is None
                and row["measure"] == "gas_lifecycle_value_v1"
                for row in holdings
            ), holdings
            assert {
                row["bindingId"]: (
                    Fraction(row["presentValue"]),
                    row["unassessedDays"],
                    row["incomplete"],
                )
                for row in holdings
            } == {
                held["instrumentId"]: (1520, 0, False),
                amended["instrumentId"]: (0, 2, True),
            }, holdings

        edge(
            "a carried account plus a new account leaves every opening-month day unassessed",
            mixed_opening_accounts,
        )

        # A side or cash-out that starts on the effective day starts the month there, whatever account is carried onto it.
        def started_cashout():
            early = {
                **body["physicalSides"][0],
                "code": "early",
                "deliveryFrom": "2021-01-01",
                "deliveryTo": "2021-01-03",
            }
            gas = {
                **body["physicalSides"][0],
                "deliveryFrom": "2021-01-03",
                "deliveryTo": "2021-01-05",
            }
            terms, held = booked("daily_imbalance_v1", [early, gas])
            trade_id = held["tradeId"]
            own = account(
                second,
                trade_id,
                1,
                "legal_entity",
                "synthetic-started-account",
                "2021-01-01",
                "2021-01-05",
                on="2021-01-03",
            )
            amended = c.call(
                "tickets/amend",
                amendment(
                    terms,
                    held,
                    "2021-01-03",
                    ended=("early",),
                    basis="month_to_date_balance_v1",
                ),
            )
            for d, balance in [("2021-01-03", "200"), ("2021-01-04", "600")]:
                statement(after, trade_id, 2, own, d, balance)
            assert quantities(trade_id, amended["instrumentId"]) == {}, ticket(
                trade_id, amended["instrumentId"]
            )["imbalanceRows"]

        edge(
            "a cash-out that starts on the effective day leaves its opening month unassessed",
            started_cashout,
        )

        # Service terms may hold a day their obligation's side does not deliver. A read of that day states the account's balance
        # unassessed with its reason, and a read of another trade is not refused because of it. An operation on that day, and
        # a source missing for any other reason, still refuse (D498).
        def undelivered_day():
            early = {
                **body["physicalSides"][0],
                "code": "early",
                "deliveryFrom": "2021-01-01",
                "deliveryTo": "2021-01-03",
            }
            gas = {
                **body["physicalSides"][0],
                "deliveryFrom": "2021-01-03",
                "deliveryTo": "2021-01-05",
            }
            _, held = booked("daily_imbalance_v1", [early, gas])
            own = account(
                second,
                held["tradeId"],
                1,
                "legal_entity",
                "synthetic-undelivered-account",
                "2021-01-01",
                "2021-01-05",
                on="2021-01-03",
            )
            _, other = booked("daily_imbalance_v1")
            for trade_id in [held["tradeId"], other["tradeId"]]:
                read = c.call(
                    "gas/operations/read",
                    {"context": second, "tradeId": trade_id, "day": "2021-01-01"},
                )
                stated = [b for b in read["balances"] if b["accountId"] == own[0]]
                assert (
                    len(stated) == 1
                    and stated[0]["amount"] is None
                    and "delivers no gas" in stated[0]["refusal"]
                ), (trade_id, read["balances"])
            delivered = c.call(
                "gas/operations/read",
                {"context": second, "tradeId": held["tradeId"], "day": "2021-01-03"},
            )
            assert (
                next(b for b in delivered["balances"] if b["accountId"] == own[0])[
                    "refusal"
                ]
                == "A missing balance statement is unassessed, never zero."
            ), delivered["balances"]
            refused = c.call(
                "gas/operations/preview",
                {
                    "context": second,
                    "tradeId": held["tradeId"],
                    "expectedRevision": 1,
                    "day": "2021-01-01",
                    "kind": "statement",
                    "details": {
                        "accountId": own[0],
                        "serviceVersionId": own[1],
                        "externalReference": "synthetic-undelivered-statement",
                        "expectedPreviousId": None,
                        "balance": "100",
                        "status": "final",
                        "reportedAt": "2021-01-02T00:00:00Z",
                        "includedMovementId": None,
                        "evidence": "Synthetic statement",
                    },
                },
                expected=422,
            )
            assert refused["code"] == "gas_operations_scope", refused
            obligation = next(
                a["obligation_id"]
                for a in read["state"]["accounts"]
                if a["id"] == own[0]
            )

            def day_source(as_of: str, flow_day: str = "'2021-01-01'"):
                return runtime_query(
                    query,
                    manifest,
                    f"SELECT(security.gas_service_day_source('{cat}','{obligation}',{flow_day},'{as_of}') IS NULL)::text;",
                    commit=False,
                ).splitlines()[-1]

            # A missing native day is invalid, not evidence of no delivery.
            try:
                day_source("2021-01-05T08:00:00Z", "NULL")
            except RuntimeError as error:
                assert "gas_operations_scope" in str(error), str(error)
            else:
                raise AssertionError(
                    "A missing native flow day was answered as unassessed"
                )
            answered = day_source("2021-01-05T08:00:00Z")
            assert answered == "true", answered
            # Before the trade's head is in effect the obligation has no source for any reason D498 names: it refuses as before.
            try:
                day_source("2020-01-01T00:00:00Z")
            except RuntimeError as error:
                assert "gas_operations_scope" in str(error), str(error)
            else:
                raise AssertionError(
                    "A day source was answered before the head was in effect"
                )

        edge(
            "an account whose obligation delivers nothing on the day read is unassessed that day",
            undelivered_day,
        )
        assert not edges, "\n".join(edges)

    try:
        amendment_checks()
    except (AssertionError, RuntimeError, KeyError) as error:
        failures.append("cash-out across a running amendment: " + str(error))
    try:
        repeated_amendment_checks()
    except (AssertionError, RuntimeError, KeyError) as error:
        failures.append("repeated cash-out amendments: " + str(error))
    try:
        amendment_edges()
    except (AssertionError, RuntimeError, KeyError) as error:
        failures.append(str(error))
    # Operating permissions remain separate. Financial authority alone discloses
    # the exact same statement heads; losing trade authority refuses, not [] .
    query(
        f"DELETE FROM security.role_grants WHERE principal_id='{principal}' AND role_id IN(SELECT id FROM security.roles WHERE code IN('gas_operator','gas_service_admin'))"
    )
    assert read()[0]["days"][1]["accounts"][0]["statement"]["status"] == "final"
    financial_only = c.call(
        "gas/composition/editor", {"context": after, "tradeId": trade}
    )["valuation"]
    assert financial_only["incomplete"] and financial_only["unassessedDays"] == 1
    denied = f"DO $test$ BEGIN BEGIN PERFORM security.read_gas_valuation_balances('{cat}','{trade}','{binding}');RAISE EXCEPTION 'read_disclosed';EXCEPTION WHEN insufficient_privilege THEN NULL;END;END$test$;"
    runtime_query(
        query,
        manifest,
        read_binding()
        + f"RESET SESSION AUTHORIZATION;DELETE FROM security.role_grants WHERE principal_id='{principal}';SET LOCAL SESSION AUTHORIZATION preview_runtime;"
        + denied,
        commit=False,
    )
    worker_scope(c, query, manifest, before, booked, failures)
    assert not failures, "\n".join(failures)
    print(
        "PASS cash-out native booking: complete immutable pair, replay, independent refusals and scoped statement heads",
        flush=True,
    )


def worker_scope(
    c: PreviewClient,
    query: Callable[..., Any],
    manifest: dict[str, Any],
    context: dict[str, Any],
    booked: dict[str, Any],
    failures: list[str],
):
    """Checks that cash-out statements are readable only in worker scope.

    Args:
        c: Client whose URL opens a new risk session.
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview manifest with the catalog id.
        context: Workspace context selector for the risk catalog.
        booked: Booking receipt with the trade and instrument ids.
        failures: Collects descriptions of refused-access probes that failed.
    """
    cat, trade, binding = (
        manifest["catalogId"],
        booked["tradeId"],
        booked["instrumentId"],
    )
    reader = (
        f"SELECT security.read_gas_valuation_balances('{cat}','{trade}','{binding}');"
    )
    denied = f"DO $test$ BEGIN BEGIN PERFORM security.read_gas_valuation_balances('{cat}','{trade}','{binding}');RAISE EXCEPTION 'read_disclosed';EXCEPTION WHEN insufficient_privilege THEN NULL;END;END$test$;"
    query(
        "BEGIN;SET LOCAL SESSION AUTHORIZATION preview_risk_worker;"
        + denied
        + "ROLLBACK;"
    )
    c = PreviewClient(c.url)
    c.bootstrap()
    c.call("profile", {"profile": "risk"})
    scope = {
        "context": {**context, "convention": "trading_workspace_v1"},
        "bookIds": [],
        "portfolioIds": [],
        "tradeIds": [trade],
    }
    catalog = c.call("portfolio/risk/catalog", scope)
    request = {
        **scope,
        "context": {
            **scope["context"],
            "knowledgeMode": "retained",
            "contextId": catalog["context"]["contextId"],
        },
        "detail": "holdings",
        "convention": catalog["convention"],
        "numericalPolicy": catalog["numericalPolicy"],
        "pricingPolicy": catalog["pricingPolicy"],
        "stress": [],
        "bumps": [
            {
                "factor": f["factor"],
                "size": "1",
                "convention": catalog["bumpConvention"],
            }
            for f in catalog["factors"]
        ],
    }
    job = c.call("portfolio/risk/jobs", {"requestId": str(uuid4()), "request": request})
    engine = query(
        f"SELECT request->>'engineVersion' FROM risk.jobs WHERE id='{job['id']}'"
    )
    claim = json.loads(
        query(
            f"SET SESSION AUTHORIZATION preview_risk_worker;SELECT risk.claim(120,'{engine}');"
        )
    )
    assert claim["jobId"] == job["id"]
    bind = f"SELECT risk.bind('{job['id']}','{claim['leaseToken']}');"

    def worker(statement: str):
        return query(
            "BEGIN;SET LOCAL SESSION AUTHORIZATION preview_risk_worker;"
            + bind
            + statement
            + "ROLLBACK;"
        )

    assert len(json.loads(worker(reader).splitlines()[-1])) == 1
    try:
        worker(
            "DO $test$ BEGIN BEGIN PERFORM id FROM trading.gas_cash_settlements;RAISE EXCEPTION 'settlement_disclosed';EXCEPTION WHEN insufficient_privilege THEN NULL;END;END$test$;"
        )
    except RuntimeError as error:
        failures.append("worker settlement access: " + str(error))
    for statement in [
        reader.replace(binding, str(uuid4())),
        reader.replace(trade, str(uuid4())),
        reader.replace(cat, str(uuid4())),
    ]:
        # Inspect SQLSTATE in the native session instead of accepting any error.
        perform = statement.replace("SELECT ", "PERFORM ", 1)
        worker(
            "DO $test$ BEGIN BEGIN "
            + perform
            + "RAISE EXCEPTION 'read_disclosed';EXCEPTION WHEN insufficient_privilege THEN NULL;END;END$test$;"
        )
    drift = f"RESET SESSION AUTHORIZATION;UPDATE risk.jobs SET lease_expires_at=clock_timestamp()-interval '1 second' WHERE id='{job['id']}';SET LOCAL SESSION AUTHORIZATION preview_risk_worker;"
    worker(drift + denied)
    query(
        f"SET SESSION AUTHORIZATION preview_risk_worker;SELECT risk.finish('{job['id']}','{claim['leaseToken']}',NULL,'synthetic_probe_complete');"
    )
    print(
        "PASS cash-out statement authority: active worker lease, exact trade/binding/catalog scope and SQLSTATE 42501 outside it",
        flush=True,
    )


def upgrade_checks(query: Callable[[str], Any], migration: Path):
    """Runs the upgrade guard checks for the gas imbalance migration.

    Args:
        query: Runs SQL on the preview database and returns its text result.
        migration: Path of migration 0402.
    """
    from tools.check_fact_anchor_upgrade import run_checks

    run_checks(
        query,
        migration,
        number="0402",
        guard="gas_imbalance_upgrade",
        signatures=(
            "security.write_gas_composition(uuid,jsonb,timestamptz,boolean)",
            "trading.request_side_calendar_policy(jsonb,integer)",
            "security.record_gas_cash_payment(uuid,jsonb,timestamptz)",
            "security.publish_admitted_side_schedules(uuid,uuid,uuid)",
        ),
    )


def route_values(
    c,
    context: dict[str, Any],
    body: dict[str, Any],
    booked: dict[str, Any],
    expected: list[int],
    missing: int,
    run_worker: Callable[..., Any],
    queued: bool = True,
    unpublished: bool = False,
):
    """Checks cash-out route values, unknown days, totals and queued risk.

    Args:
        c: Trader client; switched to the risk profile and back.
        context: Workspace context of the reads.
        body: Gas composition booking request of the trade.
        booked: Booking receipt with the trade and instrument ids.
        expected: Expected present value of each side.
        missing: Expected number of unassessed days.
        run_worker: Runs the risk worker once to process queued jobs.
        queued: Whether to also check a queued risk job.
        unpublished: Whether the 2021-01-03 delivery factor expects a delta of -200.

    Returns:
        The editor valuation of the trade.
    """
    from fractions import Fraction

    from tools.check_portfolio_risk import VIEW, financial

    trade = booked["tradeId"]
    value = c.call("gas/composition/editor", {"context": context, "tradeId": trade})[
        "valuation"
    ]
    held_preview = c.call(
        "gas/composition/preview",
        {**body, "snapshotId": context["snapshotId"], "previewTradeId": trade},
    )
    assert [side["presentValue"] for side in held_preview["sides"]] == [
        side["presentValue"] for side in value["sides"]
    ]
    assert held_preview["unassessedDays"] == missing and held_preview[
        "incomplete"
    ] == bool(missing)
    assert [Fraction(side["presentValue"]) for side in value["sides"]] == expected, (
        value
    )
    assert [side["incomplete"] for side in value["sides"]] == [
        False,
        bool(missing),
        bool(missing),
    ], value["sides"]
    assert value["unassessedDays"] == missing and value["incomplete"] == bool(
        missing
    ), value
    ticket = c.call(
        "tickets/trade",
        {
            "context": context,
            "tradeId": trade,
            "bindingId": booked["instrumentId"],
            "revision": 1,
        },
    )
    assert ticket["imbalanceRows"] == value["imbalanceRows"]
    assert ticket["unassessedDays"] == missing and ticket["incomplete"] == bool(missing)
    assert ticket["scheduleEntries"] == value["scheduleEntries"]
    assert [(entry["code"], entry["owner"]) for entry in ticket["scheduleEntries"]] == [
        ("gas", "gas"),
        ("balance.to_us", "balance"),
        ("balance.by_us", "balance"),
    ]
    assert set(ticket["sideSlots"]) == {
        entry["code"] for entry in ticket["scheduleEntries"]
    }
    assert value["schedule"] is not None, value.get("scheduleRefusal")
    day = next(row for row in value["schedule"]["rows"] if row["key"] == "2021-01-04")
    if missing:
        assert day["cells"]["balance.to_us.quantity"]["value"] is None
        assert day["cells"]["balance.by_us.amount"]["value"] is None
    assert value["schedule"]["unassessedDays"] == missing
    row = next(
        row
        for row in value["imbalanceRows"]
        if row["day"] == "2021-01-01" and row["entry"] == "balance.to_us"
    )
    assert (
        row["quantity"] == "300"
        and row["reportedBalance"] == "300"
        and row["published"]
        and row["amount"] == "900"
    ), row
    shared = {**context, "convention": "trading_workspace_v1"}
    blotter = next(
        row
        for row in c.call("trading/blotter", {"context": shared, "view": VIEW})[
            "holdings"
        ]
        if row["tradeId"] == trade
    )
    assert (
        Fraction(blotter["presentValue"]) == sum(expected)
        and blotter["unassessedDays"] == missing
        and blotter["incomplete"] == bool(missing)
    ), blotter
    # The installed sensitivity request requires an explicit active factor.
    # Keep a one-unit future delivery beside the fully fixed cash-out; assertions
    # still inspect the cash-out's own values and each book's distinct coverage.
    if not hasattr(c, "_cashout_probe"):
        probe = deepcopy(body)
        probe.update(operationId=str(uuid4()), profile="fixed_gas_composition_v1")
        probe.pop("imbalanceCashouts")
        probe["cashSides"] = []
        probe["bookId"] = next(
            book["id"]
            for book in c.call("gas/catalog", context)["books"]
            if book["id"] != body["bookId"]
        )
        probe["physicalSides"][0].update(
            deliveryFrom="2021-01-06", deliveryTo="2021-01-07", quantity="1"
        )
        c._cashout_probe = c.call("gas/composition/book", probe)["tradeId"]
        c._cashout_probe_book = probe["bookId"]
    c.call("profile", {"profile": "risk"})
    scope = {
        "context": shared,
        "bookIds": [],
        "portfolioIds": [],
        "tradeIds": [trade, c._cashout_probe],
    }
    catalog = c.call("portfolio/risk/catalog", scope)
    request = {
        **scope,
        "context": {
            **shared,
            "knowledgeMode": "retained",
            "contextId": catalog["context"]["contextId"],
        },
        "detail": "holdings",
        "convention": catalog["convention"],
        "numericalPolicy": catalog["numericalPolicy"],
        "pricingPolicy": catalog["pricingPolicy"],
        "stress": [],
        "bumps": [
            {
                "factor": f["factor"],
                "size": "0.1",
                "convention": catalog["bumpConvention"],
            }
            for f in catalog["factors"][:16]
        ],
    }
    result = c.call("portfolio/risk", request)
    assert result["unassessedDays"] == missing and result["incomplete"] == bool(
        missing
    ), result
    for factor in result["factors"]:
        totals = {total["bookId"]: total for total in factor["totals"]}
        assert totals[body["bookId"]]["unassessedDays"] == missing
        assert Fraction(totals[body["bookId"]]["values"]["base"]) == sum(expected)
        assert totals[c._cashout_probe_book]["unassessedDays"] == 0
        assert Fraction(totals[c._cashout_probe_book]["values"]["base"]) == Fraction(
            "3.10"
        )
        position = next(
            position for position in factor["positions"] if position["tradeId"] == trade
        )
        assert Fraction(position["values"]["base"]) == sum(expected)
        assert [Fraction(entry["base"]) for entry in position["entries"]] == expected
        assert position["unassessedDays"] == missing and position["incomplete"] == bool(
            missing
        )
        expected_delta = (
            -200
            if unpublished and factor["factor"]["deliveryFrom"] == "2021-01-03"
            else 0
        )
        assert Fraction(position["values"]["delta"]) == expected_delta, (
            factor["factor"],
            position,
        )
        assert Fraction(position["components"]["realizedUnsettled"]["up"]) == Fraction(
            position["components"]["realizedUnsettled"]["base"]
        )
    # Alternate risk presentations retain the same base coverage marker.
    joint_request = {
        **request,
        "bumps": [],
        "joint": {
            "convention": "portfolio_joint_risk_v1",
            "derivatives": None,
            "scenarios": {
                "id": "synthetic_cashout_stress",
                "version": "1",
                "convention": "independent_joint_absolute_curve_scenarios_v1",
                "scenarios": [
                    {
                        "id": "up",
                        "label": "Synthetic upward mark",
                        "shifts": [
                            {
                                "factor": request["bumps"][0]["factor"],
                                "size": "0.1",
                                "convention": "absolute_curve_coordinate_parent_additive_v1",
                            }
                        ],
                    }
                ],
            },
        },
    }
    joint = c.call("portfolio/risk", joint_request)
    assert joint["unassessedDays"] == missing and joint["incomplete"] == bool(
        missing
    ), joint

    def coverage(totals):
        assert {
            total["bookId"]: (total["unassessedDays"], total["incomplete"])
            for total in totals
        } == {
            body["bookId"]: (missing, bool(missing)),
            c._cashout_probe_book: (0, False),
        }, totals

    coverage(joint["joint"]["baseTotals"])
    coverage(joint["joint"]["samples"][0]["totals"])
    derivative_request = {
        **joint_request,
        "joint": {
            "convention": "portfolio_joint_risk_v1",
            "scenarios": None,
            "derivatives": {
                "convention": "exact_central_half_nominal_double_v1",
                "mixed": [],
                "axes": [
                    {
                        "id": "first",
                        "bump": request["bumps"][0],
                        "deltaTolerance": {"absolute": "0", "relative": "0"},
                        "gammaTolerance": {"absolute": "0", "relative": "0"},
                    }
                ],
            },
        },
    }
    derivatives = c.call("portfolio/risk", derivative_request)
    coverage(derivatives["joint"]["baseTotals"])
    assert len(derivatives["joint"]["derivatives"]) == 2
    for derivative in derivatives["joint"]["derivatives"]:
        coverage(derivative["totals"])
    if queued:
        job = c.call(
            "portfolio/risk/jobs", {"requestId": str(uuid4()), "request": request}
        )
        run_worker()
        done = c.call("portfolio/risk/jobs/" + job["id"])
        assert done["state"] == "completed" and financial(done["result"]) == financial(
            result
        ), done
        assert done["result"]["unassessedDays"] == missing
    c.call("profile", {"profile": "trader"})
    print(
        "PASS cash-out routes: exact entry values, unknown days, incomplete totals, statement evidence and retained queued risk",
        flush=True,
    )
    return value


def browser_authority(query: Callable[..., Any], manifest: dict[str, Any]):
    """Explicit operating authority for the synthetic browser operator.

    Args:
        query: Runs SQL on the preview database and returns its text result.
        manifest: Preview manifest with the tenant and workspace ids.
    """
    principal = query(
        "SELECT principal_id FROM security.identity_bindings WHERE issuer='https://preview.invalid' AND subject='trader'"
    )
    for role in ["gas_operator", "gas_service_admin"]:
        query(
            f"INSERT INTO security.role_grants SELECT '{uuid4()}','{principal}',id,'{manifest['tenantId']}','{manifest['workspaceId']}',clock_timestamp()-interval '1 day',clock_timestamp()+interval '1 hour',false FROM security.roles WHERE code='{role}'"
        )
