"""Inspect the actual native contract between the unpublished swing migrations."""

from collections.abc import Callable
from pathlib import Path
from typing import Any

WRITER = "security.write_gas_composition(uuid,jsonb,timestamptz,boolean)"
PUBLISHED = "1918e843d3f761ae794312ab0ce254df33ef0197aedd8004e1893454bc701098"


def owner_only_prefix(query: Callable[..., Any], prefix: str):
    """Checks a prefix keeps the published writer and owner-only swing calls.

    Args:
        query: Runs SQL on the database being upgraded.
        prefix: Migration prefix named in failures and the PASS line.

    Raises:
        AssertionError: When the writer differs from the published one, a swing
            object is accessible to a runtime role, or a role may call an
            owner-only swing function.
        RuntimeError: When a refused call fails for another reason.
    """
    assert (
        query("""SELECT to_regclass('security.gas_swing_booking_frames') IS NULL AND
        to_regprocedure('security.attest_gas_swing_booking_frame(uuid,uuid,uuid,jsonb,uuid,timestamptz,timestamptz)') IS NULL""")
        == "t"
    ), prefix
    digest = query(
        f"SELECT encode(sha256(convert_to(pg_get_functiondef('{WRITER}'::regprocedure),'UTF8')),'hex')"
    )
    exposed = query("""
        WITH callers AS (SELECT unnest(ARRAY['openetrm_runtime','openetrm_risk_worker']) AS role),
        accessible AS (
          SELECT role, p.oid::regprocedure::text AS object FROM callers CROSS JOIN pg_proc p
          JOIN pg_namespace n ON n.oid=p.pronamespace WHERE n.nspname IN ('security','trading')
          AND p.proname LIKE '%gas_swing%' AND has_function_privilege(role,p.oid,'EXECUTE')
          UNION ALL
          SELECT role, t.oid::regtype::text FROM callers CROSS JOIN pg_type t
          WHERE t.oid=to_regtype('trading.gas_swing_ratio') AND has_type_privilege(role,t.oid,'USAGE')
          UNION ALL
          SELECT role, c.oid::regclass::text FROM callers CROSS JOIN pg_class c
          JOIN pg_namespace n ON n.oid=c.relnamespace WHERE n.nspname='trading' AND c.relkind='r'
          AND c.relname LIKE 'gas_swing_%' AND (has_any_column_privilege(role,c.oid,'SELECT,INSERT,UPDATE,REFERENCES')
            OR has_table_privilege(role,c.oid,'DELETE,TRUNCATE,TRIGGER'))
        ) SELECT role||' '||object FROM accessible ORDER BY role,object""")
    if digest != PUBLISHED or exposed:
        raise AssertionError(
            f"{prefix} must retain published writer {PUBLISHED}, found {digest}; accessible swing objects: {exposed}"
        )
    for role in ("openetrm_runtime", "openetrm_risk_worker"):
        for function, signature in (
            ("trading.gas_swing_terms", "NULL::uuid,NULL::uuid"),
            ("security.gas_swing_write_until", "NULL::uuid"),
            ("security.require_gas_swing_binding", "NULL::uuid,NULL::uuid,NULL::uuid"),
            (
                "security.require_gas_swing_receipt",
                "NULL::uuid,NULL::uuid,NULL::timestamptz",
            ),
            (
                "security.record_gas_swing_elections",
                "NULL::uuid,NULL::jsonb,NULL::timestamptz",
            ),
            ("security.read_gas_swing_elections", "NULL::uuid,NULL::uuid,NULL::uuid"),
            (
                "trading.save_gas_swing",
                "NULL::uuid,NULL::uuid,NULL::uuid,NULL::jsonb,NULL::timestamptz",
            ),
        ):
            try:
                query(f"SET ROLE {role};SELECT {function}({signature});")
            except RuntimeError as error:
                if not any(
                    word in str(error)
                    for word in ("does not exist", "permission denied")
                ):
                    raise
            else:
                raise AssertionError(f"{prefix} allowed {role} to call {function}")
    print(
        f"PASS {prefix} retains published 0402 composition writer and owner-only swing operations",
        flush=True,
    )


def resource_cases(query: Callable[..., Any]):
    """Checks native swing booking work against the portable resource fixture.

    Args:
        query: Runs SQL on the database under test.

    Raises:
        AssertionError: When a case's work or refusal differs from the fixture,
            or a thirty-year first deadline is admitted.
        RuntimeError: When that deadline fails for another reason.
    """
    import json
    from pathlib import Path

    fixture = json.loads(
        (
            Path(__file__).resolve().parents[1]
            / "tests/fixtures/gas-swing-unit-resource-v2.json"
        ).read_text()
    )
    # From D503 the booking work also takes a stated first period; the upgrade chain checks the published signature first.
    stated = (
        query("""SELECT to_regprocedure('trading.gas_swing_booking_work(date[],timestamptz[],timestamptz,numeric,numeric,
      numeric,numeric,text,numeric,numeric,text,integer,boolean,numeric,numeric,integer)') IS NOT NULL""").strip()
        in ("t", "true")
    )
    none = ",false,NULL,NULL,NULL" if stated else ""
    for case in fixture["Cases"]:
        origin = f"timestamptz '{fixture['Origin']}'"
        call = f"""SELECT trading.gas_swing_booking_work(
            ARRAY[date '2041-01-01'],ARRAY[{origin}+{case["FirstDeadlineTicks"]}*interval '6 hours'],{origin},
            1,0,{case["DailyMaximum"]},1,'term',NULL,NULL,NULL,NULL{none})"""
        try:
            work = json.loads(query(call))
        except RuntimeError as error:
            if case["Refusal"] is None or "swing_numerical_scope" not in str(error):
                raise
            dimension = case["Refusal"]
            limit = {
                "operations": 100_000_000,
                "candidate visits": 100_000_000,
                "modeled live bytes": 268_435_456,
            }[dimension]
            detail = next(
                line.split("DETAIL:", 1)[1]
                for line in str(error).splitlines()
                if "DETAIL:" in line
            )
            assert json.loads(detail) == {
                "field": "numericalPolicy",
                "dimension": dimension,
                "limit": limit,
            }, (case["Name"], detail)
        else:
            if case["Refusal"] is not None or (
                work["operations"],
                work["peakBytes"],
            ) != (case["Operations"], case["Bytes"]):
                raise AssertionError((case, work))
    # One elapsed choice and no remaining dates: exactly r+1 reachable terminal levels.
    for slots in (65535, 65536, 65537):
        call = f"SELECT states FROM trading.gas_swing_layer(1,1,{slots - 1},1,true,0,{slots - 1},NULL)"
        try:
            states = int(query(call))
        except RuntimeError as error:
            if slots != 65537 or "swing_numerical_scope" not in str(error):
                raise
            detail = next(
                line.split("DETAIL:", 1)[1]
                for line in str(error).splitlines()
                if "DETAIL:" in line
            )
            assert json.loads(detail) == {
                "field": "numericalPolicy",
                "dimension": "state slots",
                "limit": 65536,
            }
        else:
            assert states == slots <= 65536
    for days, period, upper, basis, expected in (
        (90, "term", 90100, "per_period_v1", (357, 3698739, 5130080)),
        (365, "delivery_month", 1005, "per_day_v1", (1457, 59016138, 23071872)),
    ):
        call = f"""SELECT trading.gas_swing_booking_work(array_agg(date '2041-01-01'+g ORDER BY g),
          array_agg(timestamptz '2040-12-31 18:00 UTC'+g*interval '1 day' ORDER BY g),timestamptz '2040-12-31 12:00 UTC',
          1000,900,1100,100,'{period}',NULL,{upper},'{basis}',2{none}) FROM generate_series(0,{days - 1}) g"""
        actual = json.loads(query(call))
        assert (
            actual["timeSteps"],
            actual["operations"],
            actual["peakBytes"],
        ) == expected, (days, actual)
        try:
            query(call.replace("2040-12-31 12:00", "2010-12-31 12:00"))
        except RuntimeError as error:
            if "swing_numerical_scope" not in str(error):
                raise
        else:
            raise AssertionError("Admitted a thirty-year first deadline")
    # A stated first period bounds its own work (D503): a term stated whole costs what the same term limit does.
    if stated:
        work = json.loads(
            query("""SELECT trading.gas_swing_booking_work(array_agg(date '2041-01-01'+g ORDER BY g),
      array_agg(timestamptz '2040-12-31 18:00 UTC'+g*interval '1 day' ORDER BY g),timestamptz '2040-12-31 12:00 UTC',
      1000,900,1100,100,'term',NULL,1,'per_period_v1',2,true,NULL,90100,2) FROM generate_series(0,89) g""")
        )
        assert (work["timeSteps"], work["operations"], work["peakBytes"]) == (
            357,
            3698739,
            5130080,
        ), work
    print(
        "PASS native structural work matches the portable operation, byte and daily fan-out fixtures",
        flush=True,
    )


def install_chain(query: Callable[[str], Any], migrations):
    """Installs the swing migrations in order, checking guards and each prefix.

    Args:
        query: Runs SQL on the database being upgraded.
        migrations: The 0403, 0404 and 0405 migration files, in order.

    Returns:
        The gas program shape function source before the final migration.
    """
    from tools.check_fact_anchor_upgrade import run_checks
    from tools.check_gas_swing import overload_guard, period_predecessor, predecessor

    first, elections, final = migrations
    predecessor(query, first)
    query(first.read_text())
    owner_only_prefix(query, "0403")
    resource_cases(query)
    overload_guard(
        query,
        elections,
        "0404",
        "gas_swing_election_upgrade",
        ["security.require_gas_cashout_binding(uuid,uuid,uuid)"],
    )
    run_checks(
        query,
        elections,
        number="0404",
        guard="gas_swing_election_upgrade",
        signatures=["security.require_gas_cashout_binding(uuid,uuid,uuid)"],
    )
    query(elections.read_text())
    owner_only_prefix(query, "0404")
    shape = period_predecessor(query, final)
    query(final.read_text())
    return shape


def native_prefixes(
    query: Callable[..., Any],
    book: Callable[..., Any],
    manifest: dict[str, Any],
    migrations: list[Path],
    base,
    label: str,
    retained: Callable[[], None] | None = None,
):
    """Checks booking replay and expanded-booking refusal at each migration prefix.

    Args:
        query: Runs SQL on the database being upgraded.
        book: Books a request through the native writer and returns its receipt.
        manifest: Preview manifest naming the catalog.
        migrations: The 0403, 0404 and 0405 migration files, in order.
        base: Base gas composition booking request.
        label: Rehearsal name used in the PASS lines.
        retained: Checks the populated fixture's retained facts after each
            prefix; when None the database must hold no trades.

    Raises:
        AssertionError: When a prefix admits an expanded native booking or the
            final rollback fixture commits.
        RuntimeError: When a refused booking or the rollback fails for another
            reason.
    """
    import json
    from copy import deepcopy
    from uuid import uuid4

    from tools.check_booked_side_programs import capture_context, runtime_query
    from tools.check_gas_exercise import stage_gas_composition
    from tools.check_gas_swing_activation import january

    if retained is None:
        assert query("SELECT count(*) FROM trading.gas_trade_revisions") == "0"
    capture_context(query, manifest, "2020-12-18")
    at = "2020-12-18T16:00:00Z"

    def verify(prefix: str):
        owner_only_prefix(query, prefix)
        body = deepcopy(base)
        body["operationId"] = str(uuid4())
        receipt = book(body)
        saved = query(
            f"SELECT request::text FROM trading.trades WHERE id='{receipt['tradeId']}'"
        ).replace("'", "''")
        replay = runtime_query(
            query,
            manifest,
            f"SELECT security.book_gas_composition('{manifest['catalogId']}','{saved}'::jsonb,'{at}');",
        )
        assert json.loads(replay.splitlines()[-1]) == receipt
        before = query("SELECT count(*) FROM trading.trades")
        proposed = dict(
            json.loads(saved),
            operationId=str(uuid4()),
            swingRights=january(body)["swingRights"],
        )
        try:
            stage_gas_composition(
                query, manifest, receipt["instrumentId"], proposed, at
            )
        except RuntimeError as error:
            if "gas_composition_input" not in str(error):
                raise
        else:
            raise AssertionError(f"{prefix} admitted an expanded native booking")
        assert query("SELECT count(*) FROM trading.trades") == before
        if retained:
            retained()
        print(
            f"PASS {label} {prefix} runtime ordinary booking/replay and expanded booking refusal without any trade",
            flush=True,
        )

    verify("0402")
    for migration in migrations[:2]:
        query(migration.read_text())
        verify(migration.name[:4])
    final = migrations[-1].read_text()
    try:
        query(
            final[: final.rindex("COMMIT;")]
            + "DO $$BEGIN RAISE EXCEPTION 'synthetic rollback';END$$;COMMIT;"
        )
    except RuntimeError as error:
        if "synthetic rollback" not in str(error):
            raise
    else:
        raise AssertionError("final rollback fixture committed")
    verify("rolled-back 0405")
    query(final)
    if retained:
        retained()


def populated_chain(
    query: Callable[..., Any],
    book: Callable[..., Any],
    manifest: dict[str, Any],
    migrations: list[Path],
    base,
):
    """Rehearse the actual chain in a registered, independently seeded 0402 sibling.

    Args:
        query: Runs SQL on the seeded sibling database.
        book: Books a request through the sibling's native writer and returns
            its receipt.
        manifest: Preview manifest naming the catalog.
        migrations: The 0403, 0404 and 0405 migration files, in order.
        base: Base gas composition booking request.
    """
    import json
    from copy import deepcopy
    from uuid import uuid4

    from tools.check_booked_side_programs import capture_context, runtime_query
    from tools.preview_fixture import CURRENCY
    from tools.synthetic_side_calendars import side_calendar_policy

    cat = manifest["catalogId"]
    at = "2020-12-18T16:00:00Z"
    ordinary = deepcopy(base)
    ordinary.update(operationId=str(uuid4()))
    ordinary["physicalSides"][0].update(
        deliveryFrom="2021-01-13", deliveryTo="2021-01-16"
    )
    calendar = ordinary["cashSides"][0]["calendarPolicy"]["payment"]["calendar"]
    assert query("SELECT to_regclass('trading.gas_swing_rights') IS NULL") == "t"

    def saved(body: dict[str, Any]):
        receipt = book(body)
        stored = json.loads(
            query(
                f"SELECT request::text FROM trading.trades WHERE id='{receipt['tradeId']}'"
            )
        )
        return stored, receipt

    plain = saved(ordinary)
    binary = saved(
        dict(
            ordinary,
            operationId=str(uuid4()),
            exerciseRights=[
                {
                    "entries": ["gas", "strike"],
                    "period": "delivery_day",
                    "holder": "us",
                    "settlement": "physical",
                    "leadHours": 6,
                }
            ],
        )
    )
    charges = saved(
        dict(
            ordinary,
            operationId=str(uuid4()),
            chargeSides=[
                dict(
                    code="premium",
                    basis="lump_sum",
                    direction="pay",
                    price="2",
                    clockSide="gas",
                    dailyQuantity=None,
                    paymentAt=at,
                    paymentDay=None,
                    **{"from": None, "to": None},
                    calendarPolicy=side_calendar_policy(
                        calendar, delivery=True, observation=False, payment=True
                    ),
                )
            ],
        )
    )
    cashout = saved(
        dict(
            ordinary,
            profile="indexed_gas_composition_v1",
            operationId=str(uuid4()),
            imbalanceCashouts=[
                {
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
                    "calendarPolicy": side_calendar_policy(
                        calendar, delivery=True, observation=True, payment=True
                    ),
                }
            ],
        )
    )
    capture_context(query, manifest, "2020-12-18")
    payment = {
        "operationId": str(uuid4()),
        "tradeId": charges[1]["tradeId"],
        "expectedRevision": 1,
        "slot": 2,
        "businessKey": "synthetic-prefix-cash",
        "paidAt": at,
        "currency": CURRENCY,
        "amount": "-1",
        "allocations": [{"occurrence": 0, "amount": "-1"}],
    }

    def native(function: str, body: dict[str, Any]):
        wire = json.dumps(body).replace("'", "''")
        return json.loads(
            runtime_query(
                query,
                manifest,
                f"SELECT security.{function}('{cat}','{wire}'::jsonb,'{at}');",
            ).splitlines()[-1]
        )

    paid = native("record_gas_cash_payment", payment)
    preserved = (plain, binary, charges, cashout)
    ids = ",".join("'" + r["instrumentId"] + "'" for _, r in preserved)

    def snapshot():
        return query(f"""SELECT to_jsonb(s)::text FROM trading.instrument_side_schedules s WHERE instrument_id IN({ids})
          UNION ALL SELECT to_jsonb(i)::text FROM trading.instruments i WHERE id IN({ids})
          UNION ALL SELECT to_jsonb(g)::text FROM trading.gas_instruments g WHERE instrument_id IN({ids})
          UNION ALL SELECT to_jsonb(m)::text FROM trading.gas_memberships m WHERE instrument_id IN({ids})
          UNION ALL SELECT to_jsonb(t)::text FROM trading.gas_component_terms t WHERE instrument_id IN({ids})
          UNION ALL SELECT to_jsonb(p)::text FROM trading.side_schedule_programs p JOIN trading.instrument_side_schedules s
           USING(catalog_id,schedule_id) WHERE s.instrument_id IN({ids})
          UNION ALL SELECT to_jsonb(h)::text FROM trading.gas_trade_revisions h WHERE instrument_id IN({ids})
          UNION ALL SELECT to_jsonb(s)::text FROM trading.sides s JOIN trading.instrument_side_schedules m
           ON(s.catalog_id,s.id)=(m.catalog_id,m.side_id) WHERE m.instrument_id IN({ids})
          UNION ALL SELECT to_jsonb(p)::text FROM trading.gas_cash_payments p WHERE instrument_id IN({ids})
          UNION ALL SELECT to_jsonb(a)::text FROM trading.gas_cash_payment_allocations a WHERE payment_id='{paid["paymentId"]}'
          UNION ALL SELECT trading.gas_exercise_terms('{cat}','{binary[1]["instrumentId"]}')::text ORDER BY 1;""")

    before = snapshot()

    def unchanged():
        for body, receipt in preserved:
            assert native("book_gas_composition", body) == receipt
        assert native("record_gas_cash_payment", payment) == paid
        assert snapshot() == before

    native_prefixes(query, book, manifest, migrations, ordinary, "populated", unchanged)
    print(
        "PASS populated 0402 gas, D448, D450 charge/payment and D454 retained native terms, identity, programs and original command receipts survive actual activation",
        flush=True,
    )
