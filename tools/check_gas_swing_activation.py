"""Contract examples shared by authenticated native and HTTP quantity-right checks."""

from __future__ import annotations

from collections.abc import Callable
from copy import deepcopy
from typing import TYPE_CHECKING, Any
from uuid import uuid4

if TYPE_CHECKING:
    from tools.preview_client import PreviewClient


def january(base: dict[str, Any]):
    """Returns a January copy of `base` with a swing right on its gas Side.

    Args:
        base: Gas composition booking request to copy.

    Returns:
        The January booking request.
    """
    body = deepcopy(base)
    body.update(operationId=str(uuid4()))
    body["physicalSides"][0].update(deliveryFrom="2021-01-01", deliveryTo="2021-02-01")
    body["swingRights"] = [
        {
            "side": "gas",
            "entries": ["gas", "strike"],
            "holder": "us",
            "dailyMinimum": "900",
            "dailyMaximum": "1100",
            "planningStep": "100",
            "limitPeriod": "delivery_month",
            "totalMaximum": "1005",
            "totalBasis": "per_day_v1",
            "changeCount": 2,
            "countRule": "differs_from_base_v1",
            "planRule": "best_plan_on_forwards_v1",
            "deadlineRule": "lead_before_first_gas_day_v1",
            "leadHours": 6,
            "quantityPolicy": "swing_elected_quantity_v1",
            "pricing": {
                "model": "gas_swing_one_factor_lognormal_v1",
                "dayCount": "act_365_fixed_instant_v1",
                "numericalPolicy": "swing_trinomial_6h_unit_reference_v2",
                "marksConvention": "curve_marks_log_return_held_v1",
            },
        }
    ]
    return body


def booking_fields(
    client: PreviewClient, query: Callable[..., Any], manifest: dict[str, Any], base
):
    """Checks swing booking field coordinates and refusals on every entry path.

    Args:
        client: Preview client signed in as a trader.
        query: Runs SQL on the preview database and returns its text output.
        manifest: Synthetic fixture identifiers, including the catalog.
        base: Gas composition booking request the January swing copy is made
            from.
    """
    from tools.check_gas_pricing import staged_booking

    body = january(base)
    booked = client.call("gas/composition/book", body)
    from tools.check_gas_exercise import stage_gas_composition

    native = dict(body, operationId=str(uuid4()))

    def trades():
        return int(query("SELECT count(*) FROM trading.trades"))

    before = trades()
    stage_gas_composition(
        query,
        manifest,
        booked["instrumentId"],
        native,
        "2020-12-18T10:00:00Z",
        refusal="swing_booking_frame",
    )
    assert trades() == before
    receipt = stage_gas_composition(
        query, manifest, booked["instrumentId"], native, "2020-12-18T16:00:00Z"
    )
    assert receipt["tradeId"] and trades() == before + 1
    print(
        "PASS native named-frame clock mismatch leaves trade count unchanged and a matching command publishes",
        flush=True,
    )
    session_frames(client, query, manifest, body, booked)
    context = {k: body[k] for k in ("snapshotId", "convention", "knowledgeMode")}
    draft = client.call(
        "tickets/trade",
        {
            "context": context,
            "tradeId": booked["tradeId"],
            "bindingId": booked["instrumentId"],
            "revision": 1,
        },
    )["draft"]
    for field in (
        "swing_limit_period",
        "swing_plan_rule",
        "swing_deadline_rule",
        "quantity_policy",
        "swing_model",
        "swing_numerical_policy",
    ):
        invalid = deepcopy(draft)
        if field == "quantity_policy":
            next(side for side in invalid["sides"] if side["code"] == "gas")["values"][
                field
            ] = "unsupported"
        else:
            invalid["swingRights"][0][field] = "unsupported"
        refusal = client.call(
            "tickets/preview", {"context": context, "draft": invalid}, expected=422
        )
        assert (refusal.get("code"), refusal.get("field")) == (
            "swing_model_scope"
            if field in ("swing_model", "swing_numerical_policy")
            else "swing_right",
            field,
        ), refusal
        if field == "quantity_policy":
            assert refusal["side"] == "gas" and refusal.get("termRow") is None, refusal
        else:
            assert (refusal["termSection"], refusal["termRow"]) == ("swingRights", 0), (
                refusal
            )
    right = body["swingRights"][0]
    for edits, code, field in [
        ({"limitPeriod": "unsupported"}, "swing_right", "limitPeriod"),
        ({"planRule": "unsupported"}, "swing_right", "planRule"),
        ({"deadlineRule": "unsupported"}, "swing_right", "deadlineRule"),
        (
            {"quantityPolicy": "swing_elected_delivery_quantity_v1"},
            "swing_right",
            "quantityPolicy",
        ),
        ({"planningStep": "0"}, "swing_right", "planningStep"),
        ({"dailyMaximum": "950"}, "swing_right", "dailyMaximum"),
        ({"totalMinimum": "985"}, "swing_right", "totalMaximum"),
        ({"totalBasis": None}, "swing_right", "totalBasis"),
        ({"changeCount": -1}, "swing_right", "changeCount"),
        ({"countRule": None}, "swing_right", "countRule"),
        ({"totalMaximum": "800"}, "swing_feasibility", "totalMaximum"),
        (
            {"planningStep": "0.000000000000000001"},
            "swing_numerical_scope",
            "numericalPolicy",
        ),
    ]:
        invalid = dict(
            body, operationId=str(uuid4()), swingRights=[dict(right, **edits)]
        )
        refusal = client.call("gas/composition/book", invalid, expected=422)
        assert (refusal.get("code"), refusal.get("field")) == (code, field), (
            edits,
            refusal,
        )
        fields = {"field": field}
        if code == "swing_numerical_scope":
            fields.update(dimension="candidate visits", limit=100_000_000)
        staged_booking(query, manifest, body, invalid, code, fields=fields)
    for policy in ("model", "numericalPolicy"):
        invalid = dict(
            body,
            operationId=str(uuid4()),
            swingRights=[
                dict(right, pricing=dict(right["pricing"], **{policy: "unsupported"}))
            ],
        )
        assert (
            client.call("gas/composition/book", invalid, expected=422)["code"]
            == "swing_model_scope"
        )
        staged_booking(query, manifest, body, invalid, "swing_model_scope")
    assert booked["instrumentId"]
    print(
        "PASS native/composition/ticket field coordinates for period, plan, deadline and source selection; grid, width, count, basis, cap and fan-out refusals",
        flush=True,
    )


def finalized_frame_booking(
    query,
    manifest: dict[str, Any],
    instrument,
    native: dict[str, str],
    at: str,
    attest: Callable[..., None],
    before,
):
    """Checks finalization keeps the live frame and refuses an expired deadline.

    Args:
        query: Runs SQL on the preview database and returns its text output.
            `query.raw` runs SQL on the raw disposable connection.
        manifest: Synthetic fixture identifiers, including the catalog.
        instrument: Instrument identifier of the staged composition.
        native: Native booking command bound to the working frame.
        at: Working frame instant.
        attest: Attests the booking frame for a request token.
        before: Trade count that every refused attempt must leave unchanged.

    Returns:
        The receipt of the finalized booking.

    Raises:
        AssertionError: When an expired frame admission commits.
    """
    from tools.check_gas_exercise import stage_gas_composition

    # Observe the transaction's private evidence using only the disposable
    # fixture owner's read access. Finalization and commit run as the caller.
    finish = """SELECT security.finish_operation_read();
      SELECT security.check_operation_seals();
      SELECT security.finish_operation_read();
      SET LOCAL SESSION AUTHORIZATION DEFAULT;
      """
    live = f"""EXISTS(SELECT FROM security.gas_swing_booking_frames f
      JOIN security.request_contexts q ON q.id=f.request_id
      WHERE f.operation_id='{native["operationId"]}' AND f.admitted
      AND q.backend_pid=pg_backend_pid() AND q.transaction_id=pg_current_xact_id_if_assigned()
      AND clock_timestamp()<f.authority_until AND f.authority_until<q.expires_at)"""
    runtime = "SET LOCAL SESSION AUTHORIZATION preview_runtime;"
    observed = stage_gas_composition(
        query,
        manifest,
        instrument,
        native,
        at,
        attest=attest,
        before_commit=finish + f"SELECT to_jsonb({live});" + runtime,
        commit=False,
    )
    assert query("SELECT count(*) FROM trading.trades") == before
    assert observed is True, (
        "Finalization must retain the live original frame until commit"
    )
    print(
        "PASS repeated operation finalization retains the live frame and rolls back cleanly",
        flush=True,
    )
    finalized = (
        finish
        + f"""DO $test$ BEGIN IF NOT {live} THEN
      RAISE EXCEPTION 'missing live frame after finalization';END IF;END$test$;"""
        + runtime
    )
    try:
        stage_gas_composition(
            query,
            manifest,
            instrument,
            native,
            at,
            attest=lambda token: attest(token, lifetime=4),
            before_commit="SELECT pg_sleep(4);",
        )
    except RuntimeError as error:
        assert "commit_gas_swing_booking_frame()" in str(error), error
    else:
        raise AssertionError("An expired frame admission committed.")
    assert query("SELECT count(*) FROM trading.trades") == before

    # The raw disposable connection ends with COMMIT immediately after this
    # check, just as the managed caller does. Its transport adds no finalizer.
    def raw(sql: str):
        return query.raw("\\set VERBOSITY verbose\n" + sql)

    cat = manifest["catalogId"]
    current = f"""DO $test$ BEGIN
      IF security.trading_access('{cat}','BookTrade') IS NOT TRUE
        OR security.trading_access('{cat}','ReadTrades') IS NOT TRUE
        OR security.market_access('{cat}','ReadMarketData') IS NOT TRUE
      THEN RAISE EXCEPTION 'expected current publication authority';END IF;
      END$test$;"""
    try:
        stage_gas_composition(
            raw,
            manifest,
            instrument,
            native,
            at,
            attest=lambda token: attest(token, lifetime=4),
            before_commit=finalized + "SELECT pg_sleep(4);" + current,
        )
    except RuntimeError as error:
        assert "42501:" in str(error) and "commit_gas_swing_booking_frame()" in str(
            error
        ), error
    else:
        raise AssertionError(
            "Expected the original frame deadline to refuse commit after finalization."
        )
    assert query("SELECT count(*) FROM trading.trades") == before
    print(
        "PASS expired original frame refused at commit after finalization with current publication authority and unchanged trade count",
        flush=True,
    )
    receipt = stage_gas_composition(
        query, manifest, instrument, native, at, attest=attest, before_commit=finalized
    )
    assert (
        query(
            f"SELECT count(*) FROM security.gas_swing_booking_frames WHERE operation_id='{native['operationId']}' AND admitted"
        )
        == "0"
    )
    return receipt


def session_frames(
    client: PreviewClient,
    query: Callable[[Any], Any],
    manifest: dict[str, Any],
    body: dict[str, Any],
    booked: dict[str, Any],
):
    """Checks working-frame booking, replay and expiry; older frames stay read-only.

    Args:
        client: Preview client signed in as a trader.
        query: Runs SQL on the preview database and returns its text output.
        manifest: Synthetic fixture identifiers, including the catalog.
        body: January swing booking request on the selected frame.
        booked: Receipt of that booking.
    """
    import json

    from tools.check_booked_side_programs import runtime_query
    from tools.check_gas_exercise import stage_gas_composition

    cat = manifest["catalogId"]
    from tools.preview_client import PreviewClient, initial_frame

    workspace = client.call("workspace")
    frame = next(f for f in workspace["frames"] if f["id"] == body["snapshotId"])
    observation = next(
        o
        for o in workspace["observations"]
        if o["id"] in frame["observationIds"] and o["role"] == "daily_settlement"
    )
    editor = PreviewClient(client.url)
    editor.bootstrap()
    editor.call("profile", {"profile": "editor"})
    corrected = editor.call(
        "corrections",
        {
            "snapshotId": frame["id"],
            "observationId": observation["id"],
            "value": observation["value"],
        },
    )
    working = client.call(
        "select-observation",
        {"snapshotId": frame["id"], "observationId": corrected["observationId"]},
    )["frame"]
    assert working["at"] == frame["at"] and working["id"] != frame["id"]
    command = dict(body, snapshotId=working["id"], operationId=str(uuid4()))
    assert client.call("gas/composition/book", command)["tradeId"]
    native = dict(command, operationId=str(uuid4()))
    actor = runtime_query(
        query, manifest, f"SELECT security.booking_actor('{cat}')->>'id';"
    ).splitlines()[-1]

    def attest(token, lifetime: int = 40, selected: dict[str, str] = native):
        wire = json.dumps(selected).replace("'", "''")
        query(f"""SET SESSION AUTHORIZATION preview_authenticator;
          SELECT security.attest_gas_swing_booking_frame('{token}','{actor}','{cat}','{wire}'::jsonb,
            '{selected["snapshotId"]}','{working["at"]}',clock_timestamp()+interval '{lifetime} seconds')""")

    signature = "security.attest_gas_swing_booking_frame(uuid,uuid,uuid,jsonb,uuid,timestamptz,timestamptz)"
    assert (
        query(
            f"SELECT NOT has_function_privilege('preview_runtime','{signature}','EXECUTE') AND NOT has_table_privilege('preview_runtime','security.gas_swing_booking_frames','INSERT')"
        )
        == "t"
    )
    before = query("SELECT count(*) FROM trading.trades")
    durable = dict(body, operationId=str(uuid4()))

    def expire_selected_close(token):
        attest(token, lifetime=1, selected=durable)
        query("SELECT pg_sleep(1)")
        runtime_query(query, manifest, "SELECT true;", attest=attest)
        # The original token still exists. Issuing another frame must retain its
        # expired source bound rather than treating the recorded close as unbound.
        assert (
            query(f"""SELECT count(*) FROM security.gas_swing_booking_frames f JOIN security.request_contexts q ON q.id=f.request_id
            WHERE q.id='{token}' AND f.authority_until<=clock_timestamp() AND q.expires_at>clock_timestamp()""")
            == "1"
        ), "lost original source deadline"

    stage_gas_composition(
        query,
        manifest,
        booked["instrumentId"],
        durable,
        frame["at"],
        refusal="42501",
        attest=expire_selected_close,
    )
    assert query("SELECT count(*) FROM trading.trades") == before
    print(
        "PASS issuing another frame retains the original expired recorded-close bound and denies fresh publication on its still-current token",
        flush=True,
    )
    for proposed, at, proof in [
        (native, working["at"], None),
        (native, "2020-12-18T10:00:00Z", attest),
        (dict(native, operationId=str(uuid4())), working["at"], attest),
        (dict(native, snapshotId=str(uuid4())), working["at"], attest),
    ]:
        stage_gas_composition(
            query,
            manifest,
            booked["instrumentId"],
            proposed,
            at,
            refusal="swing_booking_frame",
            attest=proof,
        )
    assert query("SELECT count(*) FROM trading.trades") == before
    receipt = finalized_frame_booking(
        query, manifest, booked["instrumentId"], native, working["at"], attest, before
    )
    wire = json.dumps(native).replace("'", "''")
    replay = runtime_query(
        query,
        manifest,
        f"SELECT security.book_gas_composition('{cat}','{wire}'::jsonb,'{working['at']}');",
    )
    assert json.loads(replay.splitlines()[-1]) == receipt
    stage_gas_composition(
        query,
        manifest,
        booked["instrumentId"],
        dict(native, operationId=str(uuid4())),
        working["at"],
        refusal="swing_booking_frame",
    )
    assert int(query("SELECT count(*) FROM trading.trades")) == int(before) + 1
    client.call(
        "market/context",
        {
            "effectiveOn": "2020-12-18",
            "mode": "current",
            "selection": "latest_correction",
        },
    )
    try:
        historical = initial_frame(client.call("workspace"), "2020-12-18")
        assert historical["id"] != frame["id"]
        refused = client.call(
            "gas/composition/book",
            dict(command, operationId=str(uuid4()), snapshotId=historical["id"]),
            expected=422,
        )
        assert refused["code"] == "historical_read_only"
    finally:
        client.call("market/current", {})
    live = client.call(
        "market/live",
        {
            "snapshotId": frame["id"],
            "policy": "selected_facts_latest_committed_corrections_v1",
        },
    )
    try:
        refused = client.call(
            "gas/composition/book",
            dict(command, operationId=str(uuid4()), snapshotId=live["frame"]["id"]),
            expected=422,
        )
        assert refused["code"] == "historical_read_only"
    finally:
        client.call("market/current", {})
    print(
        "PASS working frame HTTP/native booking, scope, replay, mismatched clock and expiry at commit; historical/live selections stay read-only",
        flush=True,
    )


def signed_parcel(
    client: PreviewClient,
    query: Callable[..., Any],
    manifest: dict[str, Any],
    context,
    base,
):
    """Checks HTTP and native election of a five-sixths parcel and its signed PV.

    Args:
        client: Preview client signed in as a trader.
        query: Runs SQL on the preview database and returns its text output.
        manifest: Synthetic fixture identifiers, including the catalog.
        context: Gas swing context the elections are recorded and read at.
        base: Gas composition booking request the January swing copy is made
            from.
    """
    import json

    from tools.check_booked_side_programs import runtime_query
    from tools.check_gas_exercise import stage_gas_composition

    body = january(base)
    body["physicalSides"][0].update(
        quantity="3", deliveryFrom="2021-01-15", deliveryTo="2021-01-16"
    )
    body["cashSides"][0]["price"] = "4"
    term = body["swingRights"][0]
    for key in ("totalMaximum", "totalBasis", "changeCount", "countRule"):
        term.pop(key)
    term.update(dailyMinimum="2", dailyMaximum="4", planningStep="1")
    receipt = client.call("gas/composition/book", body)
    native = stage_gas_composition(
        query,
        manifest,
        receipt["instrumentId"],
        dict(body, operationId=str(uuid4())),
        "2020-12-18T16:00:00Z",
    )
    for trade in (receipt, native):
        ids = {k: trade[k] for k in ("tradeId", "instrumentId")}
        day = "2021-01-15"
        command = dict(
            **ids,
            operationId=str(uuid4()),
            expectedRevision=1,
            right=0,
            expectedHeads=[{"day": day, "revisionId": None}],
            elections=[
                {
                    "day": day,
                    "quantity": "2.5",
                    "exercisingParty": "us",
                    "submittedAt": "2020-12-18T16:00:00Z",
                    "effectiveAt": "2020-12-18T16:00:00Z",
                    "evidence": "Synthetic five-sixths parcel",
                }
            ],
        )
        if trade is native:
            stored = runtime_query(
                query,
                manifest,
                f"SELECT security.record_gas_swing_elections('{manifest['catalogId']}','{json.dumps(command)}'::jsonb,'2020-12-18T16:00:00Z');",
            )
            assert (
                json.loads(stored.splitlines()[-1])["elections"][0]["quantity"] == "2.5"
            )
        else:
            client.call("gas/swing/record", dict(context=context, **command))
        value = client.call(
            "gas/composition/editor", {"context": context, "tradeId": ids["tradeId"]}
        )["valuation"]
        assert [member["presentValue"] for member in value["sides"]] == [
            "7.75",
            "-10",
        ] and value["presentValue"] == "-2.25", value
    print(
        "PASS HTTP and native election of 5/6 of B3: exact 7.75 physical, -10 fixed, signed held PV -2.25",
        flush=True,
    )


def january_http(client: PreviewClient, context, base):
    """Checks a late off-grid January HTTP election against its caps.

    Args:
        client: Preview client signed in as a trader.
        context: Gas swing context the elections are recorded and read at.
        base: Gas composition booking request the January swing copy is made
            from.
    """
    body = january(base)
    binding = client.call("gas/composition/book", body)
    ids = {key: binding[key] for key in ("tradeId", "instrumentId")}
    read = lambda: client.call("gas/swing/read", dict(context=context, **ids))

    def heads():
        return [
            {"day": h["day"], "revisionId": h["revisionId"]} for h in read()["heads"]
        ]

    def election(day: str, quantity: str):
        return {
            "day": day,
            "quantity": quantity,
            "exercisingParty": "us",
            "evidence": "Synthetic January acceptance",
            "submittedAt": "2020-12-17T16:00:00Z",
            "effectiveAt": "2020-12-17T16:00:00Z",
        }

    def command(rows: list[dict[str, str]]):
        return dict(
            context=context,
            **ids,
            expectedRevision=1,
            operationId=str(uuid4()),
            right=0,
            expectedHeads=heads(),
            elections=rows,
        )

    first = command([election("2021-01-01", "1050")])
    receipt = client.call("gas/swing/record", first)
    assert client.call("gas/swing/record", first) == receipt
    assert [e["quantity"] for e in read()["elections"]] == ["1050"]
    before = heads()
    for edits, field in [
        ({"quantity": "1100.001"}, "quantity"),
        ({"exercisingParty": "counterparty"}, "exercisingParty"),
        ({"evidence": "  "}, "evidence"),
        ({"submittedAt": "2020-12-18T00:00:00Z"}, "effectiveAt"),
    ]:
        invalid = command([dict(election("2021-01-04", "1000"), **edits)])
        failed = client.call("gas/swing/record", invalid, expected=422)
        assert (failed["code"], failed["field"], failed["termRow"]) == (
            "swing_election",
            field,
            3,
        ), failed
    excess = command([election("2021-01-02", "1100"), election("2021-01-03", "1100")])
    assert (
        client.call("gas/swing/record", excess, expected=422)["code"]
        == "swing_feasibility"
    )
    stale = dict(
        excess,
        operationId=str(uuid4()),
        expectedHeads=first["expectedHeads"],
        elections=[election("2021-01-04", "1000")],
    )
    assert (
        client.call("gas/swing/record", stale, expected=409)["code"]
        == "swing_election_conflict"
    )
    assert heads() == before
    ticket = client.call(
        "tickets/trade",
        {
            "context": context,
            "tradeId": ids["tradeId"],
            "bindingId": ids["instrumentId"],
            "revision": 1,
        },
    )
    (period,) = ticket["actions"]["recordSwing"]["periods"]
    assert (
        period["appliedUpper"],
        period["remainingUpper"],
        period["remainingMaximum"],
    ) == ("31155", "30105", "30100")
    remaining = command([election(h["day"], "1000") for h in before[1:]])
    client.call("gas/swing/record", remaining)
    assert sum(int(e["quantity"]) for e in read()["elections"]) == 31050
    print(
        "PASS January HTTP off-grid late-booked acceptance, 31155 applied cap, 30105 arithmetic remaining, 30100 feasible maximum and 30000 remaining base schedule",
        flush=True,
    )


def january_native(
    client: PreviewClient,
    query: Callable[..., Any],
    manifest: dict[str, Any],
    context,
    base,
):
    """Checks native January booking, a late election, replay and refusals.

    Args:
        client: Preview client signed in as a trader.
        query: Runs SQL on the preview database and returns its text output.
        manifest: Synthetic fixture identifiers, including the catalog.
        context: Gas swing context the trade ticket is read at.
        base: Gas composition booking request the January swing copy is made
            from.

    Raises:
        AssertionError: When the native writer accepts a refused election.
    """
    import json

    from tools.check_booked_side_programs import runtime_query
    from tools.check_gas_exercise import stage_gas_composition

    body = january(base)
    ordinary = {k: v for k, v in body.items() if k != "swingRights"}
    ordinary["operationId"] = str(uuid4())
    source = client.call("gas/composition/book", ordinary)
    trade = stage_gas_composition(
        query, manifest, source["instrumentId"], body, "2020-12-18T16:00:00Z"
    )
    ids = {key: trade[key] for key in ("tradeId", "instrumentId")}
    cat = manifest["catalogId"]
    at = "2020-12-18T16:00:00Z"

    def read():
        sql = f"""SELECT security.use_market_context('{cat}',security.resolve_operation_context('{cat}','2020-12-18',NULL));
        SELECT security.use_trading_context('{cat}','{at}');SELECT security.read_gas_swing_elections('{cat}','{ids["tradeId"]}','{ids["instrumentId"]}')"""
        return json.loads(runtime_query(query, manifest, sql + ";").splitlines()[-1])

    def command(elections: list[Any]):
        heads = [
            {"day": h["day"], "revisionId": h["revisionId"]} for h in read()["heads"]
        ]
        return dict(
            **ids,
            expectedRevision=1,
            operationId=str(uuid4()),
            right=0,
            expectedHeads=heads,
            elections=[
                {
                    "day": d,
                    "quantity": q,
                    "exercisingParty": "us",
                    "submittedAt": "2020-12-17T16:00:00Z",
                    "effectiveAt": "2020-12-17T16:00:00Z",
                    "evidence": "Synthetic native acceptance",
                }
                for d, q in elections
            ],
        )

    def record(command: dict[str, Any]):
        wire = json.dumps(command).replace("'", "''")
        return json.loads(
            runtime_query(
                query,
                manifest,
                f"SELECT security.record_gas_swing_elections('{cat}','{wire}'::jsonb,'{at}');",
            ).splitlines()[-1]
        )

    first = command([("2021-01-01", "1050")])
    assert record(first) == record(first)
    before = read()
    assert [e["quantity"] for e in before["elections"]] == ["1050"]
    ticket = client.call(
        "tickets/trade",
        {
            "context": context,
            "tradeId": ids["tradeId"],
            "bindingId": ids["instrumentId"],
            "revision": 1,
        },
    )
    (period,) = ticket["actions"]["recordSwing"]["periods"]
    assert (
        period["appliedUpper"],
        period["remainingUpper"],
        period["remainingMaximum"],
    ) == ("31155", "30105", "30100")
    for test, error in [
        (
            command([("2021-01-02", "1100"), ("2021-01-03", "1100")]),
            "swing_feasibility",
        ),
        (dict(first, operationId=str(uuid4())), "swing_election_conflict"),
    ]:
        try:
            record(test)
        except RuntimeError as failure:
            if error not in str(failure):
                raise
        else:
            raise AssertionError(f"native writer accepted {error}")
        assert read()["heads"] == before["heads"]
    record(command([(h["day"], "1000") for h in before["heads"][1:]]))
    assert sum(int(e["quantity"]) for e in read()["elections"]) == 31050
    print(
        "PASS authenticated native January booking, late off-grid election, replay, stale and over-budget refusal and all 30 remaining days at 1000",
        flush=True,
    )


def earned_cash_and_amendment(
    client: PreviewClient,
    query: Callable[..., Any],
    manifest: dict[str, Any],
    context,
    base,
):
    """Checks earned whole-term cash, its admission rule and withdrawal replay.

    Args:
        client: Preview client signed in as a trader.
        query: Runs SQL on the preview database and returns its text output.
        manifest: Synthetic fixture identifiers, including the catalog.
        context: Gas swing context the elections are recorded and read at.
        base: Gas composition booking request the January swing copy is made
            from.
    """
    import json

    from tools.check_booked_side_programs import runtime_query
    from tools.preview_fixture import CURRENCY

    trade = client.call("gas/composition/book", january(base))
    ids = {key: trade[key] for key in ("tradeId", "instrumentId")}
    cat = manifest["catalogId"]
    at = "2021-01-05T12:00:00Z"
    paid = "2021-01-04T12:00:00Z"

    def payment(amount: str = "-1", when: str = paid):
        return {
            "operationId": str(uuid4()),
            "tradeId": ids["tradeId"],
            "expectedRevision": 1,
            "slot": 1,
            "businessKey": "synthetic-january-cash",
            "paidAt": when,
            "currency": CURRENCY,
            "amount": amount,
            "allocations": [{"occurrence": 0, "amount": amount}],
        }

    def submit(p: dict[str, Any]):
        from tools.check_booked_side_programs import capture_context

        capture_context(query, manifest, "2021-01-05")
        return json.loads(
            runtime_query(
                query,
                manifest,
                f"SELECT security.record_gas_cash_payment('{cat}','{json.dumps(p)}'::jsonb,'{at}');",
            ).splitlines()[-1]
        )

    def refused(p: dict[str, Any]):
        try:
            submit(p)
        except RuntimeError as error:
            if "gas_payment_occurrence" not in str(error):
                raise
        else:
            raise AssertionError(
                "paid an occurrence without an elected day ended at paidAt"
            )

    draft = payment()
    refused(draft)

    def elect(q: str | None):
        heads = client.call("gas/swing/read", dict(context=context, **ids))["heads"]
        client.call(
            "gas/swing/record",
            dict(
                context=context,
                **ids,
                expectedRevision=1,
                operationId=str(uuid4()),
                right=0,
                expectedHeads=[
                    {"day": h["day"], "revisionId": h["revisionId"]} for h in heads
                ],
                elections=[
                    {
                        "day": "2021-01-02",
                        "quantity": q,
                        "exercisingParty": "us",
                        "evidence": "Synthetic earned cash",
                        "submittedAt": "2020-12-18T16:00:00Z",
                        "effectiveAt": "2020-12-18T16:00:00Z",
                    }
                ],
            ),
        )

    elect("1000")
    refused(payment(when="2021-01-02T12:00:00Z"))
    accepted = submit(draft)
    from tools.check_gas_swing_routes import paid_coverage_view

    def cutoff():
        return client.call("gas/swing/read", dict(context=context, **ids))["context"][
            "knownAt"
        ]

    known = cutoff()
    partial = paid_coverage_view(client, context, trade, known, withdrawn=False)
    elect(None)
    unknown = paid_coverage_view(client, context, trade, cutoff(), withdrawn=True)
    assert paid_coverage_view(client, context, trade, known, withdrawn=False) == partial
    print(
        f"PASS paid whole-term cash: known cutoff {known}, partial -3000/-1/-2999 on 30 missing days; "
        f"last withdrawal retains period cash {unknown['cash']['amount']} on 31 missing days and replays the earlier view",
        flush=True,
    )
    assert submit(draft) == accepted
    duplicate = submit(dict(draft, operationId=str(uuid4())))
    assert duplicate["paymentId"] == accepted["paymentId"]
    refused(payment("-2"))
    check = f"""SELECT security.gas_amendment_refusal('{cat}','{ids["tradeId"]}',1,'{ids["instrumentId"]}','2020-12-18T16:00:00Z');"""
    assert (
        runtime_query(query, manifest, check).splitlines()[-1] == "gas_amendment_swing"
    )
    print(
        "PASS native cash admission requires an elected ended day in the paid occurrence; withdrawal preserves original and semantic replay, and bars amendment",
        flush=True,
    )


def long_transport(client, context, base, book_native: Callable[..., Any]):
    """Checks long-term bookings, large atomic elections and oversized refusals.

    Args:
        client: Preview client signed in as a trader.
        context: Gas swing context the elections are recorded and read at.
        base: Gas composition booking request the January swing copy is made
            from.
        book_native: Books a request through the native writer and returns the
            receipt.
    """
    import json
    from datetime import date, timedelta

    for days in (365, 1200):
        body = january(base)
        source = body["physicalSides"][0]
        source.update(
            deliveryPoint="synthetic_swing_long_point",
            deliveryTo=(date(2021, 1, 1) + timedelta(days=days)).isoformat(),
        )
        body["cashSides"][0]["paymentAt"] = "2024-06-10T12:00:00Z"
        terms = body["swingRights"][0]
        for key in ("totalMaximum", "totalBasis", "changeCount", "countRule"):
            terms.pop(key)
        if days == 1200:
            # The full-head transport example needs one physical membership; the annual contract also carries its fixed payment.
            body["cashSides"] = []
            terms.update(
                entries=["gas"], changeCount=0, countRule="differs_from_base_v1"
            )
        from time import monotonic

        started = monotonic()
        # The upstream program sealer can exceed the normal HTTP booking deadline with 1200 previously unseen days.
        # Stage and publish that fixture through the same authorized native writer before testing its HTTP transport.
        if days == 1200:
            receipt = book_native(body)
            channel = "authenticated native"
        else:
            receipt = client.call("gas/composition/book", body)
            channel = "HTTP"
        print(
            f"PASS {days}-day {channel} booking in {monotonic() - started:.2f}s",
            flush=True,
        )
        ids = {key: receipt[key] for key in ("tradeId", "instrumentId")}

        def read():
            return client.call("gas/swing/read", dict(context=context, **ids))

        dates = [h["day"] for h in read()["heads"]]
        assert len(dates) == days
        evidence = "測" * 499 + "🌱"

        def command(rows: list, view: dict[str, Any]):
            return dict(
                context=context,
                **ids,
                right=0,
                expectedRevision=1,
                operationId=str(uuid4()),
                expectedHeads=[
                    {"day": h["day"], "revisionId": h["revisionId"]}
                    for h in view["heads"]
                ],
                elections=rows,
            )

        def row(index: int, proof: str):
            return {
                "day": dates[index],
                "exercisingParty": "us",
                "submittedAt": "2020-12-17T16:00:00Z",
                "effectiveAt": "2020-12-17T16:00:00Z",
                "evidence": proof,
                "quantity": f"1000.{index + 1:04d}" if days == 365 else "1000",
            }

        def send(draft: dict[str, Any]):
            raw = json.dumps(draft, ensure_ascii=False, separators=(",", ":")).encode(
                "utf8"
            )
            return client.call("gas/swing/record", raw), len(raw)

        if days == 1200:
            # The compact ticket wire preserves literal Unicode; JSON controls still require escaping.
            # All heads and every election belong to the one prepared command.
            view = read()
            proof = "測🌱" + chr(1) * 496 + '"' + "\\"
            prepared = client.call(
                "gas/swing/prepare",
                dict(
                    context=context,
                    **ids,
                    expectedRevision=1,
                    readContextId=view["context"]["contextId"],
                    operationId=str(uuid4()),
                    right=0,
                    decision="elect",
                    firstDay=dates[0],
                    lastDay=dates[-1],
                    quantity="1000",
                    exercisingParty="us",
                    submittedAt="2020-12-17T16:00:00Z",
                    effectiveAt="2020-12-17T16:00:00Z",
                    evidence=" " * 12000 + proof,
                ),
            )
            original = prepared["command"]
            assert len(original["expectedHeads"]) == days and all(
                e["evidence"] == proof for e in original["elections"]
            )
        else:
            original = command(
                [row(i, "Synthetic annual instruction") for i in range(days)], read()
            )
        outcome, length = send(original)
        assert len(outcome["elections"]) == days
        if days == 1200:
            assert 3_800_000 < length <= 4 * 1024 * 1024, length
            # Insignificant JSON whitespace pads this exact replay to the inclusive HTTP limit.
            compact = json.dumps(
                original, ensure_ascii=False, separators=(",", ":")
            ).encode("utf8")
            assert (
                client.call("gas/swing/record", compact.ljust(4 * 1024 * 1024, b" "))
                == outcome
            )
            print(
                "PASS normalized 1,200-day Unicode and escaped evidence, one atomic record and exact 4 MiB HTTP replay",
                flush=True,
            )
        if days == 365:
            selected = read()["elections"]
            assert [
                (e["day"], e["quantity"].rstrip("0").rstrip(".")) for e in selected
            ] == [
                (r["day"], r["quantity"].rstrip("0").rstrip("."))
                for r in original["elections"]
            ]
        opened = read()
        assert all(h["revisionId"] for h in opened["heads"])
        action = command([row(0, evidence)], opened)
        stale = command([row(days - 1, "Synthetic distant correction")], opened)
        result, size = send(action)
        assert send(action)[0] == result
        assert (
            client.call("gas/swing/record", stale, expected=409)["code"]
            == "swing_election_conflict"
        )
        assert read()["elections"][0]["evidence"] == evidence
        print(
            f"PASS HTTP {days} atomic elections {length} UTF8 bytes, complete nonempty heads and a 500-scalar Unicode action {size} bytes",
            flush=True,
        )
    before = read()
    excessive = command([row(0, "測" * (4 * 1024 * 1024 // 3 + 1))], before)
    raw = json.dumps(excessive, ensure_ascii=False).encode("utf8")
    # Kestrel may refuse the declared length while the client is still uploading.
    # A streaming HTTP/1.1 client can read that response even if the peer closes the write half.
    from http.client import HTTPConnection
    from urllib.parse import urlsplit
    from urllib.request import Request

    endpoint = client.url + client.api_prefix + "gas/swing/record"
    parts = urlsplit(endpoint)
    request = Request(endpoint)
    client.jar.add_cookie_header(request)
    connection = HTTPConnection(parts.hostname, parts.port, timeout=20)
    try:
        connection.putrequest("POST", parts.path)
        for key, value in {
            "Content-Type": "application/json",
            "Content-Length": str(len(raw)),
            "Cookie": request.get_header("Cookie"),
            "Origin": client.url,
            "X-Preview-CSRF": client.token,
        }.items():
            connection.putheader(key, value)
        connection.endheaders()
        try:
            connection.send(raw)
        except (BrokenPipeError, ConnectionResetError):
            pass
        response = connection.getresponse()
        assert response.status == 413, response.status
        refusal = json.loads(response.read())
    finally:
        connection.close()
    assert (refusal["code"], refusal["field"]) == ("swing_payload", "elections")
    assert read()["heads"] == before["heads"]
    print(
        "PASS HTTP oversized Unicode command returned 413 swing_payload on elections and preserved every original head",
        flush=True,
    )
