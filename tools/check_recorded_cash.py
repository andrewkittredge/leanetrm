"""Owned currency-cash checks: actual payment, revision replay, history and native expiry fences."""

import json
import math
import re
import threading
import time
from collections.abc import Callable
from datetime import datetime
from decimal import Decimal
from fractions import Fraction
from statistics import NormalDist
from typing import Any
from uuid import uuid4

from tools.preview_client import PreviewClient
from tools.preview_fixture import futures_brokers

POLICY = "explicit_paid_cash_nominal_due_v1"
GREEKS = {
    "central_first_difference_v1": "Delta",
    "central_diagonal_second_difference_v1": "Gamma",
    "central_mixed_second_difference_v1": "Cross gamma",
}


def value(money: dict[str, Any]):
    """An exact report amount; the report states no display text of its own.

    Args:
        money: Report money with exactly `amount` and `currency`.

    Returns:
        The amount as an exact fraction.
    """
    assert set(money) == {"amount", "currency"}, money
    return Fraction(money["amount"])


def exact(estimate: dict[str, Any]):
    """One exact step of a finite-difference estimate.

    Args:
        estimate: Step stated as integer `numerator` and `denominator` text.

    Returns:
        The step as an exact fraction.
    """
    return Fraction(int(estimate["numerator"]), int(estimate["denominator"]))


def effect_matches(effect: dict[str, Any], terms: list):
    """A Greek effect over these estimates: no amount when none is available, otherwise the sum of the available ones.

    Args:
        effect: Bridge step or factor effect stating an amount and unavailable count.
        terms: Finite-difference estimates that make up the effect.

    Returns:
        Number of estimates without an amount.
    """
    missing = [k for k in terms if k["amount"] is None]
    assert effect["unavailableEstimates"] == len(missing) and all(
        k["unavailableReason"] for k in missing
    ), effect
    if terms and len(missing) == len(terms):
        assert effect["amount"] is None, effect
    else:
        assert value(effect["amount"]) == sum(
            (value(k["amount"]) for k in terms if k["amount"] is not None), Fraction(0)
        ), effect
    return len(missing)


def check_option_strip(
    report: dict[str, Any],
    opening: dict[str, Any],
    closing,
    months: list,
    options: dict,
    selection: dict[str, Any],
):
    """One call on each of a few underlying futures months of two curves.

    The calls are held across both closes, under one bump selection. Each option is at the money, where its tree value
    bends. Two price steps put its half, nominal and double steps on one, two and four whole steps. Four put its double
    step eight steps out, where its gamma estimate lies more than 2% below its nominal.

    Args:
        report: Full P&L report over the option strip.
        opening: Opening close frame the options were booked at.
        closing: Closing frame of the report.
        months: Held underlying delivery months as `Mon YYYY` labels.
        options: Held option catalog entries by instrument id.
        selection: Factor bump selection the report ran under.
    """
    held = len(months)
    factors = report["factors"]
    assert len(factors) == held
    # Each factor is named by its futures curve and delivery month, and moved between two exact prices. Factors read one curve
    # after the other, here by the curves' tickers, which sort as their codes do, and each curve by delivery month.
    labels = [f["label"] for f in factors]
    named = [label.rsplit(" · ", 2) for label in labels]
    assert (
        sorted(month for _, _, month in named) == sorted(months)
        and len({name for name, _, _ in named}) == 2
    ), labels
    assert named == sorted(
        named, key=lambda factor: (factor[1], datetime.strptime(factor[2], "%b %Y"))
    ), labels
    for f in factors:
        assert (
            f["unavailableReason"] is None
            and Fraction(f["change"]["price"])
            == Fraction(f["closing"]["price"]) - Fraction(f["opening"]["price"])
            and Fraction(f["priceTick"]) > 0
        ), f
    # No holding prices two of these futures together, so no cross-factor repricing is requested.
    assert report["sensitivities"] and not any(
        s["mixed"] for s in report["sensitivities"]
    )
    assert {p["state"] for p in report["positions"]} == {"continuing"} and len(
        report["positions"]
    ) == 2 * held
    # Holdings read by trade reference, then by instrument reference.
    references = [
        (p["tradeReference"], p["instrumentReference"]) for p in report["positions"]
    ]
    assert references == sorted(references), references
    # Each option lists estimates for its own underlying alone; premium cash prices no factor.
    assert (
        sorted(
            len({k["axes"][0] for k in p["contributions"]}) for p in report["positions"]
        )
        == [0] * held + [1] * held
    )
    estimates = [k for p in report["positions"] for k in p["contributions"]]
    assert all(k["label"] == GREEKS[k["formula"]] for k in estimates)
    (total,) = report["totals"]
    steps = {s["label"]: s for s in total["bridge"]}
    assert [(s["label"], s["kind"]) for s in total["bridge"]] == [
        ("Delta", "greek"),
        ("Gamma", "greek"),
        ("Cross gamma", "greek"),
        ("Residual", "residual"),
        ("Cash", "cash"),
        ("Prior cash corrections", "adjustment"),
        ("Transfers", "adjustment"),
    ]
    # An effect with no available estimate has no amount; it is never shown as zero and moves nothing in the bridge.
    unavailable = 0
    for formula, label in GREEKS.items():
        step = steps[label]
        unavailable += effect_matches(
            step, [k for k in estimates if k["formula"] == formula]
        )
        if step["amount"] is None:
            assert step["start"] == step["end"], step
    assert total["values"]["unavailableEstimates"] == unavailable
    assert value(total["bridge"][-1]["end"]) == value(total["values"]["economicPnl"])
    # The report states the selection it ran under, and bumps each factor by that many price steps of the step its option
    # declares, rounded up to whole ticks.
    policies = report["policies"]
    absolute = Fraction(policies["absoluteTolerance"])
    agreement = {
        "Delta": Fraction(policies["deltaRelativeTolerance"]),
        "Gamma": Fraction(policies["gammaRelativeTolerance"]),
    }
    assert report["request"]["factorBump"] == selection and (
        absolute,
        agreement["Delta"],
        agreement["Gamma"],
    ) == tuple(
        Fraction(selection[member])
        for member in (
            "absoluteTolerance",
            "deltaRelativeTolerance",
            "gammaRelativeTolerance",
        )
    ), policies
    assert (
        f"by {selection['priceSteps']} price steps where a holding that prices it declares a price step, and otherwise by 1 trading tick"
        in policies["coverage"]
    )
    for f in factors:
        tick, step, size = (
            Fraction(f["priceTick"]),
            Fraction(f["bump"]["priceStep"]),
            Fraction(f["bump"]["size"]),
        )
        assert (
            size == math.ceil(selection["priceSteps"] * step / tick) * tick
            and step > tick
        ), f["bump"]
    # An estimate is used exactly when its half and double steps lie within its Greek's agreement of its nominal.
    for k in estimates:
        half, nominal, double = (
            exact(k["estimate"][name]) for name in ("half", "nominal", "double")
        )
        assert (
            k["estimate"]["stable"]
            == (
                max(abs(half - nominal), abs(double - nominal))
                <= absolute + agreement[k["label"]] * abs(nominal)
            )
            == (k["amount"] is not None)
        ), k
    gammas = [k for k in estimates if k["label"] == "Gamma"]
    assert len(gammas) == held and value(steps["Delta"]["amount"]) > 0
    if selection["priceSteps"] == 2:
        assert (
            unavailable == 0
            and total["greekCoverage"] == "selected_price_factors"
            and value(steps["Gamma"]["amount"]) > 0
        ), total["values"]
        # Each gamma is the option's own: within 2% of the Black-76 gamma at its held volatility, strike, expiry and discount.
        # The reference leaves out early exercise, which adds under half a percent for these options.
        contracts = {
            c["id"]: c
            for source in report["sources"]
            if source["id"] == opening["id"]
            for c in source["contracts"]
        }
        discount = {
            p["instrumentId"]: float(p["input"]["factor"])
            for p in report["discounts"]["opening"]["payments"]
        }
        by_axis = {f["axis"]: f for f in factors}
        for p in report["positions"]:
            for k in p["contributions"]:
                if k["label"] != "Gamma":
                    continue
                instrument = p["position"]["bindingId"]
                option = options[instrument]
                factor = by_axis[k["axes"][0]]
                futures, strike = (
                    float(factor["opening"]["price"]),
                    float(option["strike"]),
                )
                years = (
                    datetime.fromisoformat(option["expiryAt"])
                    - datetime.fromisoformat(opening["at"])
                ).total_seconds() / (365 * 86400)
                width = float(
                    contracts[instrument]["volatility"][0]["value"]
                ) * math.sqrt(years)
                d1 = (math.log(futures / strike) + width * width / 2) / width
                reference = (
                    discount[instrument]
                    * NormalDist().pdf(d1)
                    / (futures * width)
                    * float(option["multiplier"])
                )
                assert (
                    abs(float(exact(k["estimate"]["nominal"])) / reference - 1) < 0.02
                ), (factor["label"], float(exact(k["estimate"]["nominal"])), reference)
                assert Fraction(
                    contracts[instrument]["priceSteps"][0]["size"]
                ) == Fraction(factor["bump"]["priceStep"])
    else:
        # No gamma agrees: the effect has no amount, is never shown as zero and moves nothing in the bridge.
        assert unavailable == held and all(
            k["amount"] is None
            and k["unavailableReason"] == "finite_difference_unstable"
            for k in gammas
        ), gammas[:1]
        assert (
            steps["Gamma"]["amount"] is None and total["greekCoverage"] == "partial"
        ), total["values"]
    # What Greeks explain is the sum of the available effects. A holding states its own: an amount, or none when it has
    # estimates and none of them is available.
    assert value(total["values"]["explained"]) == sum(
        value(steps[label]["amount"])
        for label in GREEKS.values()
        if steps[label]["amount"] is not None
    )
    for p in report["positions"]:
        assert (p["values"]["explained"] is None) == (
            bool(p["contributions"])
            and all(k["amount"] is None for k in p["contributions"])
        ), p["values"]
    # Every factor states what it explains by itself, and the factors' deltas add up to the bridge's.
    effects = {e["axis"]: e for e in total["factorEffects"]}
    assert list(effects) == [f["axis"] for f in factors]
    for axis, effect in effects.items():
        for name, formula in (
            ("delta", "central_first_difference_v1"),
            ("gamma", "central_diagonal_second_difference_v1"),
        ):
            effect_matches(
                effect[name],
                [
                    k
                    for k in estimates
                    if k["formula"] == formula and k["axes"] == [axis]
                ],
            )
    assert sum(value(e["delta"]["amount"]) for e in effects.values()) == value(
        steps["Delta"]["amount"]
    )
    # Each endpoint states its rate-curve definition once; each payment names that curve and its endpoint snapshot.
    for side, at in (("opening", opening), ("closing", closing)):
        evidence = report["discounts"][side]
        (curve,) = evidence["curves"]
        assert len(evidence["payments"]) == held and curve["definition"]["tenors"], (
            evidence["curves"]
        )
        assert all(
            p["input"]["snapshotId"] == at["id"]
            and p["input"]["mappingId"] == curve["mappingId"]
            and p["input"]["pillars"]
            and "snapshot" not in p["input"]
            and "definition" not in p["input"]
            for p in evidence["payments"]
        ), evidence["payments"][:1]


def working_frame_at(workspace: dict[str, Any], at: str):
    """Recorded closes can share the cash fixture's valuation instant but carry different market inputs.

    Args:
        workspace: Workspace read listing frames and the initial frame ids.
        at: ISO valuation instant of the wanted working frame.

    Returns:
        The single initial non-close frame at `at`.
    """
    instant = datetime.fromisoformat(at)
    matches = [
        f
        for f in workspace["frames"]
        if f["id"] in workspace["initialFrameIds"]
        and not f.get("close")
        and datetime.fromisoformat(f["at"]) == instant
    ]
    assert len(matches) == 1, (
        f"Expected one original working snapshot at {at}, found {len(matches)}"
    )
    return matches[0]


def run_checks(
    url: str,
    query: Callable[[str], Any],
    manifest,
    verify_persistence: Callable[[Any], None] | None = None,
):
    """Checks recorded cash, its history and expiry fences, and full P&L.

    Args:
        url: Base URL of the preview API.
        query: Runs SQL on the preview database and returns its text output.
        manifest: Preview manifest naming the market catalog.
        verify_persistence: Optional check of a saved P&L report's id, report and save command.
    """
    base = PreviewClient(url)
    base.bootstrap()
    c = PreviewClient(url, "exchange")
    c.opener = base.opener
    c.bootstrap()
    c.call("profile", {"profile": "trader"})
    frame = working_frame_at(c.call("workspace"), "2026-10-16T16:00:00Z")
    context = {
        "snapshotId": frame["id"],
        "knowledgeMode": "current",
        "convention": "futures_option_premium_v1",
    }
    catalog = c.call("options/catalog", context)
    option = next(
        o
        for o in catalog["options"]
        if o["product"] == "nymex_lo" and o["right"] == "call"
    )
    book = catalog["books"][0]["id"]
    cat = manifest["catalogId"]
    date = frame["at"][:10]
    parties = {
        k: catalog[items][0][name]
        for k, items, name in [
            ("legalEntityId", "legalEntities", "id"),
            ("legalEntityRevision", "legalEntities", "revision"),
            ("counterpartyId", "counterparties", "id"),
            ("counterpartyRevision", "counterparties", "revision"),
        ]
    }
    terms = {
        "operationId": str(uuid4()),
        **context,
        "bookId": book,
        "series": option["series"],
        "definitionRevisionId": option["definitionRevisionId"],
        "side": "buy",
        "lots": "2",
        "premium": "1",
        "premiumPaymentDate": date,
        "premiumStyle": "premium_paid_up_front",
        **parties,
        **futures_brokers(parties),
    }
    booked = c.call("options/book", terms)
    owed = -Decimal(option["multiplier"]) * 2

    def premium(
        trade: dict[str, Any] = booked, knowledge: dict[str, str] | None = None
    ):
        view = {
            "mode": "trades",
            "bookIds": [book],
            "portfolioIds": [],
            "groupBy": [],
            "measures": [],
            "pivotConvention": None,
        }
        rows = c.call(
            "trading/blotter",
            {
                "context": {
                    **context,
                    "convention": "trading_workspace_v1",
                    **(knowledge or {}),
                },
                "view": view,
            },
        )["holdings"]
        return next(
            r
            for r in rows
            if r["tradeId"] == trade["tradeId"]
            and r["bindingId"] == trade["premiumInstrumentId"]
        )

    row = premium()
    assert row["cashState"] == "due_unpaid" and Decimal(row["presentValue"]) == owed, (
        row
    )
    command = {
        "snapshotId": frame["id"],
        "knowledgeMode": "current",
        "operationId": str(uuid4()),
        "allocationId": str(uuid4()),
        "tradeId": booked["tradeId"],
        "bindingId": booked["premiumInstrumentId"],
        "expectedRevision": 0,
        "paidAt": frame["at"],
        "amount": format(owed / 4, "f"),
        "policy": POLICY,
    }
    first = c.call("cash-payments/record", command)
    assert first["revision"] == 1
    row = premium()
    assert row["cashState"] == "part_paid" and Decimal(
        row["presentValue"]
    ) == owed * Decimal(".75"), row
    old_inputs = c.call("options/catalog", context)["context"]
    old = old_inputs["contextId"]
    spelling = {
        **command,
        "operationId": command["operationId"].upper(),
        "paidAt": frame["at"].replace("+00:00", "Z"),
        "amount": format(owed / 4, ".3f"),
    }
    assert c.call("cash-payments/record", spelling) == first
    same = c.call("cash-payments/record", {**spelling, "operationId": str(uuid4())})
    assert same["allocationId"] == first["allocationId"] and same["revision"] == 1
    changed = {
        **command,
        "operationId": str(uuid4()),
        "expectedRevision": 1,
        "amount": format(owed / 2, "f"),
    }
    assert c.call("cash-payments/record", changed)["revision"] == 2
    assert Decimal(premium()["presentValue"]) == owed / 2
    publications = query(
        f"SELECT count(*) FROM trading.publications WHERE catalog_id='{cat}';"
    )
    for expected in (0, 2):
        repeated = {
            **command,
            "operationId": str(uuid4()),
            "expectedRevision": expected,
        }
        original = c.call("cash-payments/record", repeated)
        assert (
            original["revision"] == 1
            and c.call("cash-payments/record", repeated) == original
        )
        assert Decimal(premium()["presentValue"]) == owed / 2
    assert (
        query(f"SELECT count(*) FROM trading.publications WHERE catalog_id='{cat}';")
        == publications
    )
    assert (
        query(
            f"SELECT max(revision) FROM settlement_data.cash_payment_revisions WHERE catalog_id='{cat}' AND allocation_id='{command['allocationId']}';"
        )
        == "2"
    )
    stale = c.call(
        "cash-payments/record",
        {
            **command,
            "operationId": str(uuid4()),
            "amount": format(owed * Decimal(".3"), "f"),
        },
        expected=409,
    )
    assert stale["code"] == "cash_payment_revision"
    conflict = c.call(
        "cash-payments/record",
        {**command, "amount": format(owed / 2, "f")},
        expected=409,
    )
    assert conflict["code"] == "cash_payment_conflict"
    invalid = c.call(
        "cash-payments/record",
        {**command, "operationId": str(uuid4()), "policy": "unselected"},
        expected=422,
    )
    assert invalid["code"] == "cash_payment_input"
    retained = premium(knowledge={"knowledgeMode": "retained", "contextId": old})
    assert retained["cashState"] == "part_paid" and Decimal(
        retained["presentValue"]
    ) == owed * Decimal(".75"), retained
    rest = {
        **changed,
        "operationId": str(uuid4()),
        "allocationId": str(uuid4()),
        "expectedRevision": 0,
    }
    assert c.call("cash-payments/record", rest)["revision"] == 1
    row = premium()
    assert row["cashState"] == "paid" and Decimal(row["presentValue"]) == 0, row
    other = c.call("options/book", {**terms, "operationId": str(uuid4())})
    assert other["premiumInstrumentId"] == booked["premiumInstrumentId"]
    assert (
        Decimal(premium(other)["presentValue"]) == owed
        and premium(other)["cashState"] == "due_unpaid"
    )
    c.call("profile", {"profile": "risk"})
    c.call("cash-payments/record", {**rest, "operationId": str(uuid4())}, expected=403)
    c.call("profile", {"profile": "trader"})
    assert (
        query(
            f"SELECT count(*) FROM settlement_data.cash_payment_revisions WHERE catalog_id='{cat}' AND allocation_id='{command['allocationId']}';"
        )
        == "2"
    )
    print(
        "PASS recorded cash: due is unpaid; partial/full facts, normalized replay, revisions, historical cutoffs and shared-unit isolation.",
        flush=True,
    )

    def quote(value: str):
        return "'" + str(value).replace("'", "''") + "'"

    def token(seconds: int):
        return query(
            "SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
            f"'https://exchange-preview.invalid','trader','human_interactive','{manifest['tenantId']}','{manifest['workspaceId']}',NULL,'preview_runtime',{seconds});"
        )

    bound = token(30)
    mismatch = str(uuid4())
    from tools.native_read_transport import select_context_inputs

    guard = query(f"""BEGIN;SET SESSION AUTHORIZATION preview_runtime;SELECT security.use_context('{bound}');
        {select_context_inputs(cat, old_inputs)}
        SELECT security.use_market_context('{cat}','{old}');SELECT security.use_trading_context('{cat}','{frame["at"]}');
        SELECT security.require_cash_payment_read('{cat}','{old}','{frame["at"]}');
        DO $check$ BEGIN BEGIN PERFORM security.require_cash_payment_read('{cat}','{mismatch}','{frame["at"]}');
        RAISE EXCEPTION 'Mismatched cash context was accepted';EXCEPTION WHEN insufficient_privilege THEN NULL;END;
        BEGIN PERFORM security.require_cash_payment_read('{cat}','{old}','{date}T15:00:00Z');
        RAISE EXCEPTION 'Mismatched cash instant was accepted';EXCEPTION WHEN insufficient_privilege THEN NULL;END;
        END $check$;SELECT 'cash_context_checked';ROLLBACK;""")
    assert "cash_context_checked" in guard
    print(
        "PASS cash history requires the actual bound context and exact valuation instant.",
        flush=True,
    )
    native_keys = [
        "operationId",
        "allocationId",
        "tradeId",
        "bindingId",
        "expectedRevision",
        "paidAt",
        "amount",
        "policy",
    ]

    def expiry_check(body: dict[str, int | str], label: str):
        owner_name = "cash_owner_" + uuid4().hex
        waiter_name = "cash_waiter_" + uuid4().hex
        failures = []
        result = []

        def own():
            try:
                query(
                    f"BEGIN;SET application_name={quote(owner_name)};SELECT pg_advisory_xact_lock(730849102);SELECT pg_sleep(4);COMMIT;"
                )
            except BaseException as error:  # noqa: BLE001 - the harness records any failure and reports it
                failures.append(error)

        owner = threading.Thread(target=own)
        owner.start()
        deadline = time.monotonic() + 2
        while (
            query(
                f"SELECT count(*) FROM pg_locks l JOIN pg_stat_activity a ON a.pid=l.pid WHERE a.application_name={quote(owner_name)} AND l.locktype='advisory' AND l.granted;"
            )
            != "1"
        ):
            assert time.monotonic() < deadline, "Owned publication lock not acquired"
            time.sleep(0.02)
        bound = token(2)
        payload = {k: body[k] for k in native_keys}

        def call():
            try:
                result.append(
                    query(f"""BEGIN;SET application_name={quote(waiter_name)};SET SESSION AUTHORIZATION preview_runtime;SELECT security.use_context('{bound}');
                DO $check$ BEGIN BEGIN PERFORM security.record_cash_payment('{cat}',{quote(json.dumps(payload))}::jsonb,{quote(frame["at"])}::timestamptz);
                RAISE EXCEPTION 'Expired cash authority was accepted';EXCEPTION WHEN insufficient_privilege THEN NULL;END;END $check$;
                SELECT 'expiry_checked';ROLLBACK;""")
                )
            except BaseException as error:  # noqa: BLE001 - the harness records any failure and reports it
                failures.append(error)

        caller = threading.Thread(target=call)
        caller.start()
        waiting = False
        deadline = time.monotonic() + 1.5
        while time.monotonic() < deadline:
            waiting = (
                query(
                    f"SELECT count(*) FROM pg_locks l JOIN pg_stat_activity a ON a.pid=l.pid WHERE a.application_name={quote(waiter_name)} AND l.locktype='advisory' AND NOT l.granted;"
                )
                == "1"
            )
            if waiting:
                break
            time.sleep(0.02)
        caller.join(8)
        owner.join(8)
        assert (
            waiting
            and not caller.is_alive()
            and not owner.is_alive()
            and not failures
            and result
            and "expiry_checked" in result[0]
        ), (label, waiting, failures, result)

    expiry_check(command, "exact operation replay")
    no_op = {**changed, "operationId": str(uuid4()), "expectedRevision": 0}
    expiry_check(no_op, "new command for the same recorded fact")
    assert (
        query(
            f"SELECT count(*) FROM settlement_data.cash_payment_commands WHERE(catalog_id,operation_id)=('{cat}','{no_op['operationId']}');"
        )
        == "0"
    )
    print(
        "PASS native cash authority expires safely while exact replay and fact no-op wait for the publication lock.",
        flush=True,
    )
    # A trade opened and paid inside the interval has no opening holdings. Its cash must survive in full P&L.
    c.call("profile", {"profile": "risk"})
    policies = c.call("portfolio/pnl/policies")
    (ny_clock,) = [
        clock for clock in policies["clocks"] if clock["ianaZone"] == "America/New_York"
    ]
    earlier = working_frame_at(c.call("workspace"), "2026-10-13T16:00:00Z")
    cutoff = c.call("options/catalog", context)["context"]["knownAt"]
    endpoint = lambda f: {
        "snapshotId": f["id"],
        "convention": "trading_workspace_v1",
        "knowledgeMode": "at",
    }
    # The prior date is a working snapshot, which belongs to no close convention: the request names the calendar clock one
    # calendar day is counted on, and one that names none is refused. Nothing fills a clock in.
    assert "close" not in earlier, earlier
    one_day = {
        "mode": "one_calendar_day_model_decay_v1",
        "policy": policies["clockPolicy"],
        "clock": ny_clock,
    }
    request = {
        "opening": endpoint(earlier),
        "closing": endpoint(frame),
        "knownAt": cutoff,
        "bookIds": [book],
        "portfolioIds": [],
        "tradeIds": [booked["tradeId"]],
        "accountingPolicy": policies["accounting"],
        "attributionPolicy": policies["attribution"],
        "factorPolicy": policies["factors"],
        "factorBump": policies["factorBump"]["offered"],
        "time": one_day,
    }
    assert (
        c.call(
            "portfolio/pnl/run",
            {**request, "time": {**one_day, "clock": None}},
            expected=422,
        )["code"]
        == "pnl_time_policy"
    )
    run = c.call("portfolio/pnl/run", request, timeout=300)
    assert run["saveRefusal"] is None
    assert (
        len(
            json.dumps(
                {
                    "requestId": str(uuid4()),
                    "name": "Close reconciliation",
                    "artifact": run["artifact"],
                }
            ).encode()
        )
        < 32768
    )
    report = run["report"]
    assert report["version"] == "trading_pnl_report_v2" and report["positions"]
    assert report["engineVersion"] and report["valuationPolicy"]

    # The report states each date's recorded close, or none for a working snapshot, and that the request named the clock.
    def states(stated: dict[str, Any], listed: dict[str, Any]):
        close = listed.get("close")
        return (
            stated is None
            if close is None
            else stated["name"]
            and {
                key: stated[key]
                for key in ("session", "sessionVersion", "businessDate")
            }
            == {
                key: close[key] for key in ("session", "sessionVersion", "businessDate")
            }
        )

    assert states(report["opening"]["close"], earlier) and states(
        report["closing"]["close"], frame
    ), (report["opening"], report["closing"])
    named = {
        "source": "request",
        "session": None,
        "sessionVersion": None,
        "name": None,
        "calendar": None,
        "rule": ny_clock,
        "zone": "America/New_York",
    }
    assert report["time"]["clock"] == named, report["time"]["clock"]
    total = report["totals"][0]["values"]
    assert value(total["openingValue"]) == 0 and value(total["cash"]) == Fraction(
        owed
    ), total
    assert value(total["economicPnl"]) == value(total["closingValue"]) + Fraction(
        owed
    ), total
    assert {p["state"] for p in report["positions"]} == {"new"}
    save = {
        "requestId": str(uuid4()),
        "name": "Close reconciliation",
        "artifact": run["artifact"],
    }
    saved = c.call("portfolio/pnl/save", save)
    assert saved["report"] == report
    conflict = c.call(
        "portfolio/pnl/save", {**save, "name": "Changed name"}, expected=409
    )
    assert conflict["code"] == "pnl_save_conflict"
    assert c.call("portfolio/pnl/save", save) == saved
    no_op = c.call("portfolio/pnl/save", {**save, "requestId": str(uuid4())})
    assert no_op == saved
    restored = c.call("portfolio/pnl/saved/" + report["id"])
    assert (
        restored["report"] == report and restored["resultHash"] == saved["resultHash"]
    )
    # The saved list describes each report: when it was saved, the closes it compares and its scope.
    listed = c.call("portfolio/pnl/saved")
    (entry,) = [r for r in listed["reports"] if r["id"] == report["id"]]
    assert (
        not listed["more"]
        and entry["name"] == "Close reconciliation"
        and entry["savedAt"]
        and entry["openingAt"] == earlier["at"]
        and entry["closingAt"] == frame["at"]
    ), entry
    assert (
        entry["books"] == [catalog["books"][0]["name"]]
        and entry["tradeSelection"] == "Selected trades"
    ), entry
    c.call(
        "portfolio/pnl/save",
        {
            **save,
            "requestId": str(uuid4()),
            "artifact": run["artifact"][:-8] + "AAAAAAAA",
        },
        expected=422,
    )
    c.call("profile", {"profile": "trader"})
    c.call("portfolio/pnl/saved/" + report["id"], expected=403)
    c.call("profile", {"profile": "risk"})
    if verify_persistence:
        verify_persistence({"id": report["id"], "report": report, "command": save})
    print(
        "PASS full P&L: new/paid in-term trade, signed cash, exact displayed save/read, command replay, same-fact no-op, tamper and foreign-owner refusal.",
        flush=True,
    )

    # A continuing solved option exercises the shared price/clock path at both
    # closes, rather than proving only the cash/new-position branch above.
    c.call("profile", {"profile": "trader"})
    early_context = {**context, "snapshotId": earlier["id"]}
    early_catalog = c.call("options/catalog", early_context)
    on = next(
        o
        for o in early_catalog["options"]
        if o["series"] == manifest["missingSettlement"]["series"]
    )
    early_parties = {
        k: early_catalog[items][0][name]
        for k, items, name in [
            ("legalEntityId", "legalEntities", "id"),
            ("legalEntityRevision", "legalEntities", "revision"),
            ("counterpartyId", "counterparties", "id"),
            ("counterpartyRevision", "counterparties", "revision"),
        ]
    }
    held = c.call(
        "options/book",
        dict(
            operationId=str(uuid4()),
            **early_context,
            **futures_brokers(early_parties),
            bookId=book,
            series=on["series"],
            definitionRevisionId=on["definitionRevisionId"],
            side="buy",
            lots="1",
            premium="1",
            premiumPaymentDate=earlier["at"][:10],
            premiumStyle="premium_paid_up_front",
            **early_parties,
        ),
    )
    cutoff = c.call("options/catalog", context)["context"]["knownAt"]
    c.call("profile", {"profile": "risk"})
    request = {**request, "knownAt": cutoff, "tradeIds": [held["tradeId"]]}
    continuing = c.call("portfolio/pnl/run", request, timeout=300)["report"]
    assert {p["state"] for p in continuing["positions"]} == {"continuing"}
    assert continuing["factors"] and continuing["time"]["status"] == "complete", (
        continuing["time"]
    )
    assert continuing["time"]["totals"] and any(
        value(t["value"]) != 0 for t in continuing["time"]["totals"]
    )
    assert continuing["time"]["clock"] == named and all(
        p["clock"]["calendar"]["zone"] == named["zone"]
        for p in continuing["time"]["partitions"]
    ), continuing["time"]
    assert any(p["contributions"] for p in continuing["positions"])
    assert continuing["sensitivities"] and all(
        "estimate" in c and "units" in c
        for p in continuing["positions"]
        for c in p["contributions"]
    )
    rolled = c.call(
        "portfolio/pnl/run",
        {
            **request,
            "time": {
                "mode": "opening_to_closing_clock_v1",
                "policy": policies["clockPolicy"],
                "clock": None,
            },
        },
        timeout=300,
    )["report"]
    assert (
        rolled["time"]["status"] == "complete"
        and rolled["time"]["totals"]
        and rolled["time"]["clock"] is None
    ), rolled["time"]
    assert all(p["clock"]["at"] == frame["at"] for p in rolled["time"]["partitions"])
    # The same holding from a recorded close of the same instant and inputs. One calendar day is counted on the calendar clock
    # of that close's convention, which keeps Chicago time: the request names no clock, and naming one is refused, not obeyed
    # or ignored. No offset changes between these dates on either clock, so the convention's reaches the instant the named
    # New York clock reached, with the same amounts, and the report states Chicago.
    from tools.seed_session_closes import publish_session, record_close

    publish_session(
        query,
        manifest,
        "synthetic_prior_close",
        "Synthetic prior close",
        [
            {
                "curves": sorted(earlier["curveContracts"]),
                "cutoff": earlier["at"][11:16],
                "from": earlier["at"][:10],
                "to": frame["at"][:10],
            }
        ],
        calendar="cpt_published_peak",
    )
    recorded = record_close(query, manifest, "synthetic_prior_close", 1, earlier)
    prior = next(
        f for f in c.call("workspace")["frames"] if f.get("originCloseId") == recorded
    )
    assert (
        prior["at"] == earlier["at"]
        and prior["close"]["session"] == "synthetic_prior_close"
    ), prior
    from_close = {
        **request,
        "knownAt": c.call("options/catalog", context)["context"]["knownAt"],
        "opening": endpoint(prior),
        "time": {**one_day, "clock": None},
    }
    assert (
        c.call("portfolio/pnl/run", {**from_close, "time": one_day}, expected=422)[
            "code"
        ]
        == "pnl_time_policy"
    )
    closed = c.call("portfolio/pnl/run", from_close, timeout=300)["report"]
    counted = closed["time"]["clock"]
    assert (
        states(closed["opening"]["close"], prior)
        and closed["opening"]["close"]["name"] == "Synthetic prior close"
    ), closed["opening"]
    assert {key: counted[key] for key in named if key not in ("rule", "zone")} == {
        "source": "prior_close_convention",
        "session": "synthetic_prior_close",
        "sessionVersion": 1,
        "name": "Synthetic prior close",
        "calendar": "cpt_published_peak",
    }, counted
    assert (
        counted["rule"] == {**ny_clock, "code": "cpt", "ianaZone": "America/Chicago"}
        and counted["zone"] == "America/Chicago"
        and closed["request"]["time"]["clock"] is None
    ), counted
    assert closed["time"]["status"] == "complete" and all(
        p["clock"]["calendar"]["zone"] == counted["zone"]
        for p in closed["time"]["partitions"]
    ), closed["time"]
    assert [p["clock"]["at"] for p in closed["time"]["partitions"]] == [
        p["clock"]["at"] for p in continuing["time"]["partitions"]
    ], closed["time"]
    assert closed["time"]["totals"] == continuing["time"]["totals"], (
        closed["time"]["totals"],
        continuing["time"]["totals"],
    )
    assert all(
        closed["totals"][0]["values"][key] == continuing["totals"][0]["values"][key]
        for key in ("openingValue", "closingValue", "economicPnl")
    ), closed["totals"]
    print(
        "PASS continuing option P&L: shared price Greeks, one calendar day on a named clock from a working snapshot and on the convention's clock from a recorded close, and exact endpoint clock roll with retained opening inputs.",
        flush=True,
    )

    # A run that names no trades covers its whole books, as the Risk page asks for it. Each date that holds trades then
    # proves, under that date's own exact source, that the books hold no independently owned gas. One option held at both
    # dates in a book of its own is reported as the run that names that one trade reports it, and can be saved.
    c.call("profile", {"profile": "trader"})
    own_book = str(uuid4())
    query(
        f"INSERT INTO trading.books SELECT catalog_id,'{own_book}',portfolio_id,'Synthetic whole-book P&L',publication_order,effective_at FROM trading.books WHERE(catalog_id,id)=('{cat}','{book}');"
    )
    alone = c.call(
        "options/book",
        dict(
            operationId=str(uuid4()),
            **early_context,
            **futures_brokers(early_parties),
            bookId=own_book,
            series=on["series"],
            definitionRevisionId=on["definitionRevisionId"],
            side="buy",
            lots="1",
            premium="1",
            premiumPaymentDate=earlier["at"][:10],
            premiumStyle="premium_paid_up_front",
            **early_parties,
        ),
    )
    c.call("profile", {"profile": "risk"})
    in_book = {
        **request,
        "knownAt": c.call("options/catalog", context)["context"]["knownAt"],
        "bookIds": [own_book],
    }
    whole_run = c.call("portfolio/pnl/run", {**in_book, "tradeIds": None}, timeout=300)
    whole = whole_run["report"]
    named_trade = c.call(
        "portfolio/pnl/run", {**in_book, "tradeIds": [alone["tradeId"]]}, timeout=300
    )["report"]
    assert whole_run["saveRefusal"] is None and whole_run["artifact"], whole_run[
        "saveRefusal"
    ]
    assert (
        whole["scope"]["tradeSelection"] == "All trades in the selected books"
        and named_trade["scope"]["tradeSelection"] == "Selected trades"
    ), whole["scope"]
    assert {p["position"]["tradeId"] for p in whole["positions"]} == {
        alone["tradeId"]
    } and {p["state"] for p in whole["positions"]} == {"continuing"}, whole["positions"]
    assert (
        whole["totals"] == named_trade["totals"]
        and whole["positions"] == named_trade["positions"]
    ), (whole["totals"], named_trade["totals"])
    print(
        "PASS whole-book P&L: a run naming no trades reports a book's holdings as the run naming each of them does.",
        flush=True,
    )

    # A date of a whole-book run attests complete coverage of its books, so it proves that they hold no independently owned
    # gas whether or not it holds trades (D452). One book takes title to gas on 15 October: it holds none at the 13th and
    # 14th and some at the 15th and 16th. It holds no trade until the 16th. Another book holds no gas and one trade from
    # the 16th on.
    c.call("profile", {"profile": "trader"})
    gas_book, later_book = str(uuid4()), str(uuid4())
    query(
        f"INSERT INTO trading.books SELECT k.catalog_id,b.id,k.portfolio_id,b.name,k.publication_order,k.effective_at FROM trading.books k,"
        f"(VALUES('{gas_book}'::uuid,'Synthetic owned gas'),('{later_book}'::uuid,'Synthetic later trade'))b(id,name) WHERE(k.catalog_id,k.id)=('{cat}','{book}');"
    )
    query(
        "INSERT INTO security.role_permissions SELECT r.role_id,p.code FROM security.role_permissions r CROSS JOIN security.permissions p "
        "WHERE r.permission='AmendTrade' AND p.code IN('ReadGasOwnedHoldings','RecordGasOwnedHoldings','ConfigureGasOwnedHoldings') ON CONFLICT DO NOTHING;"
    )

    def native(sql: str):
        return query(
            f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{token(60)}');{sql}COMMIT;"
        )

    def owned(
        account: str,
        action: str,
        body: dict[str, Any],
        at: str,
        policy: str = "NULL,NULL",
    ):
        return json.loads(
            native(
                f"SELECT security.record_gas_owned('{cat}','{uuid4()}','{action}','{account}',{quote(json.dumps(body))}::jsonb,'{at}',"
                f"security.resolve_operation_context('{cat}','{at[:10]}',NULL),{policy},false)::text;"
            )
        )

    gas = json.loads(
        query(
            "SELECT jsonb_build_object('markCurve',c.code,'quantity',q.quantity_code,'currency',q.currency_code,'location',c.location_code)::text "
            "FROM market_data.curves c JOIN ref_data.quote_specifications q ON(q.catalog_id,q.revision_id,q.code)=(c.reference_catalog_id,c.reference_revision_id,c.quote_code) "
            f"WHERE(c.catalog_id,c.revision_id,c.code)=('{cat}','{manifest['revisionId']}','nymex_ng');"
        )
    )
    between, held_from = (
        working_frame_at(c.call("workspace"), at)
        for at in ("2026-10-14T16:00:00Z", "2026-10-15T16:00:00Z")
    )
    account, title_policy, received = str(uuid4()), str(uuid4()), "2026-10-15T08:00:00Z"
    owned(
        account,
        "account",
        dict(
            code="synthetic_owned_gas",
            kind="owned_inventory",
            bookId=gas_book,
            legalEntityId=parties["legalEntityId"],
            legalEntityRevision=parties["legalEntityRevision"],
            counterpartyId=None,
            counterpartyRevision=None,
            referenceCatalogId=manifest["referenceCatalogId"],
            referenceRevisionId=manifest["referenceRevisionId"],
            definitionRevisionId=manifest["revisionId"],
            markContractId=earlier["curveContracts"]["nymex_ng"][0],
            titlePolicy="explicit_accepted_title_v1",
            lossPolicy="separate_evidenced_loss_v1",
            effectiveAt="2026-10-01T00:00:00Z",
            **gas,
        ),
        earlier["at"],
    )
    manual = {
        "operationId": str(uuid4()),
        "policyId": title_policy,
        "expectedRevision": 0,
        "action": "gas.owned.receive_title",
        "mode": "manual",
        "fromAt": "2026-01-01T00:00:00Z",
        "untilAt": "2028-01-01T00:00:00Z",
        "implementation": "explicit_lifecycle_action_policy_v1",
    }
    native(f"SELECT lifecycle.save_policy('{cat}',{quote(json.dumps(manual))}::jsonb);")
    owned(
        account,
        "bind_policy",
        {
            "action": "gas.owned.receive_title",
            "policyId": title_policy,
            "policyRevision": 1,
            "effectiveAt": "2026-10-01T00:00:00Z",
        },
        earlier["at"],
    )
    receipt = owned(
        account,
        "evidence",
        {
            "sourceKey": "synthetic_title_receipt",
            "kind": "title_receipt",
            "quantity": "720",
            "occurredAt": received,
            "evidence": "Synthetic observed title receipt",
            "expectedRevision": 0,
        },
        held_from["at"],
    )["id"]
    owned(
        account,
        "receive_title",
        {
            "evidenceId": receipt,
            "quantity": "720",
            "titleAt": received,
            "availableAt": received,
            "originPolicy": "opening_owned_stock_v1",
            "carrying": "nominal_mark_v1",
        },
        held_from["at"],
        policy=f"'{title_policy}',1",
    )

    def whole_books(opening, closing, books: list[str]):
        return {
            **request,
            "knownAt": c.call("options/catalog", context)["context"]["knownAt"],
            "opening": endpoint(opening),
            "closing": endpoint(closing),
            "bookIds": books,
            "tradeIds": None,
        }

    def refused_for_owned_gas(opening, closing):
        refused = c.call(
            "portfolio/pnl/run", whole_books(opening, closing, [gas_book]), expected=422
        )
        assert (
            refused["code"] == "gas_owned_policy_required"
            and "does not value" in refused["message"]
            and "Name the trades" in refused["message"]
        ), refused

    c.call("profile", {"profile": "risk"})
    # With no trade at either date the run is refused at the current date, which holds the gas, never as a scope that holds nothing.
    refused_for_owned_gas(earlier, frame)
    # A trade booked at the 16th, its premium paid then, is known to runs between earlier dates that do not hold it.
    c.call("profile", {"profile": "trader"})
    later = [
        c.call(
            "options/book", {**terms, "operationId": str(uuid4()), "bookId": selected}
        )
        for selected in (gas_book, later_book)
    ]
    c.call(
        "cash-payments/record",
        {
            **command,
            "operationId": str(uuid4()),
            "allocationId": str(uuid4()),
            "tradeId": later[0]["tradeId"],
            "bindingId": later[0]["premiumInstrumentId"],
            "amount": format(owed, "f"),
        },
    )
    c.call("profile", {"profile": "risk"})
    # Where the gas is held at a date without trades, that cash no longer makes a report of the books.
    refused_for_owned_gas(between, held_from)
    # Where neither date holds the gas yet, each proves its absence and the report lists that cash alone.
    before_gas = c.call(
        "portfolio/pnl/run", whole_books(earlier, between, [gas_book]), timeout=300
    )["report"]
    assert {p["position"]["tradeId"] for p in before_gas["positions"]} == {
        later[0]["tradeId"]
    } and {p["state"] for p in before_gas["positions"]} == {"cash_only"}, before_gas[
        "positions"
    ]
    # The date that holds the trade proves the absence while it is valued, after a prior date without gas or trades has proved it.
    refused_for_owned_gas(between, frame)
    # A run that names its trades covers those trades alone and claims nothing about the books' gas, at a date that holds
    # the gas and none of them as at one that holds both.
    by_trade = c.call(
        "portfolio/pnl/run",
        {
            **whole_books(held_from, frame, [gas_book]),
            "tradeIds": [later[0]["tradeId"]],
        },
        timeout=300,
    )["report"]
    assert {p["position"]["tradeId"] for p in by_trade["positions"]} == {
        later[0]["tradeId"]
    } and {p["state"] for p in by_trade["positions"]} == {"new"}, by_trade["positions"]
    # Books with no gas pass the proof at a date with no trades: that date is reported empty and the trade as new.
    without_gas = c.call(
        "portfolio/pnl/run", whole_books(earlier, frame, [later_book]), timeout=300
    )
    assert without_gas["saveRefusal"] is None and {
        p["position"]["tradeId"] for p in without_gas["report"]["positions"]
    } == {later[1]["tradeId"]}, without_gas["report"]["positions"]
    assert {p["state"] for p in without_gas["report"]["positions"]} == {
        "new"
    } and without_gas["report"]["holdings"]["opening"] == [], without_gas["report"][
        "holdings"
    ]
    print(
        "PASS whole-book P&L owned gas: each date proves its books hold no independently owned gas, with or without trades; "
        "a run naming its trades and books with no gas are reported.",
        flush=True,
    )

    # One report explains holdings priced on two curves: the centre call of the first product's first two listed underlying
    # months and of the other product's first, booked at the opening close. A run values each held option nine times, at both
    # closes, under six price samples and under one clock sample, all inside one request: the strip is kept to what the
    # request limit admits on a slow host.
    c.call("profile", {"profile": "trader"})
    calls = {}
    for o in early_catalog["options"]:
        if o["right"] == "call":
            calls.setdefault(o["product"], {}).setdefault(
                o["underlyingSeries"], []
            ).append(o)
    strip, months, centres = [], [], {}
    for position, product in enumerate(sorted(calls)):
        for underlying in sorted(calls[product])[: 2 if position == 0 else 1]:
            listed = calls[product][underlying]
            centre = sorted(listed, key=lambda o: Decimal(o["strike"]))[
                len(listed) // 2
            ]
            centres[centre["instrumentId"]] = centre
            months.append(
                datetime.strptime(underlying.rsplit("_", 1)[1], "%Y%m%d").strftime(
                    "%b %Y"
                )
            )
            strip.append(
                c.call(
                    "options/book",
                    dict(
                        operationId=str(uuid4()),
                        **early_context,
                        bookId=book,
                        series=centre["series"],
                        definitionRevisionId=centre["definitionRevisionId"],
                        side="buy",
                        lots="1",
                        premium="1",
                        premiumPaymentDate=earlier["at"][:10],
                        premiumStyle="premium_paid_up_front",
                        **early_parties,
                        **futures_brokers(early_parties),
                    ),
                )
            )
    assert len(strip) == 3, len(strip)
    cutoff = c.call("options/catalog", context)["context"]["knownAt"]
    c.call("profile", {"profile": "risk"})
    strip_scope = {
        **request,
        "knownAt": cutoff,
        "tradeIds": [t["tradeId"] for t in strip],
    }
    wide = c.call("portfolio/pnl/run", strip_scope, timeout=300)
    offered = policies["factorBump"]["offered"]
    strip_report = wide["report"]
    check_option_strip(strip_report, earlier, frame, months, centres, offered)
    assert wide["saveRefusal"] is None
    kept = c.call(
        "portfolio/pnl/save",
        {
            "requestId": str(uuid4()),
            "name": "Option strip",
            "artifact": wide["artifact"],
        },
    )
    assert kept["report"] == strip_report
    assert c.call("portfolio/pnl/saved/" + strip_report["id"])["report"] == strip_report
    print(
        "PASS multi-curve option P&L: three underlyings on two curves in one saved report, no cross-factor work without a joint dependent, and every option gamma explained at two declared price steps.",
        flush=True,
    )
    # A selection of the person's own is used as stated. Four price steps and a 2% gamma agreement leave every gamma
    # unavailable here: each has no amount, and its curvature stays in the residual.
    narrow = {**offered, "priceSteps": 4, "gammaRelativeTolerance": "0.02"}
    check_option_strip(
        c.call("portfolio/pnl/run", {**strip_scope, "factorBump": narrow}, timeout=300)[
            "report"
        ],
        earlier,
        frame,
        months,
        centres,
        narrow,
    )
    # Nothing is filled in: the policy needs its selection, a selection is bounded, and it states every member. The retired
    # one-tick policy selects nothing. A tick bump smaller than two price steps a holding declares is refused before
    # pricing, naming the factor and the ticks those steps span.
    for body in (
        {"factorBump": None},
        {"factorBump": {**offered, "ticks": 0}},
        {"factorBump": {**offered, "priceSteps": 3}},
        {"factorBump": {**offered, "gammaRelativeTolerance": "-0.05"}},
    ):
        assert (
            c.call("portfolio/pnl/run", {**strip_scope, **body}, expected=422)["code"]
            == "pnl_factor_bump"
        ), body
    for bump in (None, offered):
        assert (
            c.call(
                "portfolio/pnl/run",
                {
                    **strip_scope,
                    "factorPolicy": "held_primitive_prices_one_tick_central_v1",
                    "factorBump": bump,
                },
                expected=422,
            )["code"]
            == "pnl_context"
        )
    unstated = {
        member: stated for member, stated in offered.items() if member != "priceSteps"
    }
    assert (
        c.call(
            "portfolio/pnl/run", {**strip_scope, "factorBump": unstated}, expected=400
        )["code"]
        == "request_format"
    )
    below = c.call(
        "portfolio/pnl/run",
        {**strip_scope, "factorBump": {**offered, "priceSteps": None}},
        expected=422,
    )
    needed = re.fullmatch(
        r".+ · \w{3} \d{4}: The selected bump of 1 tick is smaller than two price steps that a holding declares for this factor, which span (\d+) ticks\. "
        r"Select price steps, or at least (\d+) ticks\.",
        below["message"],
    )
    assert (
        below["code"] == "pnl_factor_bump"
        and needed
        and needed.group(1) == needed.group(2)
        and int(needed.group(1)) > 120
    ), below
    print(
        "PASS P&L factor bump: a selection of the person's own is used as stated, with no amount for a gamma that does not agree; it is fully stated and bounded; "
        "the one-tick policy is retired; a tick bump below two declared price steps is refused.",
        flush=True,
    )
    reference = manifest["referenceCatalogId"]
    query(
        f"DELETE FROM security.reference_catalog_scopes WHERE catalog_id='{reference}' AND tenant_id='{manifest['tenantId']}' AND workspace_id='{manifest['workspaceId']}';"
    )
    try:
        c.call("portfolio/pnl/saved/" + report["id"], expected=403)
        c.call("portfolio/pnl/save", save, expected=403)
        assert not c.call("portfolio/pnl/saved")["reports"]
    finally:
        query(
            f"INSERT INTO security.reference_catalog_scopes VALUES('{reference}','{manifest['tenantId']}','{manifest['workspaceId']}','owner');"
        )
    assert c.call("portfolio/pnl/saved/" + report["id"])["report"] == report
    print(
        "PASS saved P&L source revocation: reads, retries and library visibility recheck current exact reference access.",
        flush=True,
    )

    # Futures on two delivery months of each listed family, held at the opening close, are more factors than one report
    # explains: a run over them is refused before pricing, with its count.
    c.call("profile", {"profile": "trader"})
    futures_context = {**early_context, "convention": manifest["futuresConvention"]}
    families = {}
    for contract in sorted(
        c.call("futures/catalog", futures_context)["contracts"],
        key=lambda listed: listed["deliveryFrom"],
    ):
        families.setdefault(contract["curve"], []).append(contract)
    chosen = [
        contract for curve in sorted(families) for contract in families[curve][:2]
    ]
    assert len(chosen) > 16, len(chosen)
    futures = [
        c.call(
            "futures/book",
            dict(
                operationId=str(uuid4()),
                **futures_context,
                bookId=book,
                curve=contract["curve"],
                contractId=contract["id"],
                definitionRevisionId=contract["definitionRevisionId"],
                lots="1",
                executionPrice=str(
                    Decimal(contract["mark"]) - Decimal(contract["tick"])
                ),
                **early_parties,
                **futures_brokers(early_parties),
            ),
        )
        for contract in chosen
    ]
    cutoff = c.call("options/catalog", context)["context"]["knownAt"]
    c.call("profile", {"profile": "risk"})
    refused = c.call(
        "portfolio/pnl/run",
        {
            **request,
            "knownAt": cutoff,
            "tradeIds": [future["tradeId"] for future in futures],
        },
        expected=422,
    )
    counted = re.fullmatch(
        r"This scope has (\d+) price factors\. The opening-Greeks explanation covers at most 16; choose a smaller scope\.",
        refused["message"],
    )
    assert (
        refused["code"] == "pnl_factor_limit" and counted and int(counted.group(1)) > 16
    ), refused
    print(
        "PASS P&L factor limit: a scope priced on more factors than one report explains is refused before pricing, with its count.",
        flush=True,
    )
