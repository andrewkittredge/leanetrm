"""Independent native regressions for broker commission upgrade, retry and exact-reference boundaries (D494)."""

import argparse
import json
from collections.abc import Callable
from pathlib import Path
from typing import Any
from uuid import uuid4

from tools.check_reference_editing import main
from tools.preview_fixture import (
    catalogue_fixture,
    futures_brokers,
    trade_booking,
    trading_fixture,
)
from tools.preview_fixture import fixture as baseline

LEGACY_SIGNATURES = (
    "security.book_futures_with_parties(uuid,uuid,uuid,uuid,text,uuid,timestamptz,timestamptz,numeric,numeric,text,uuid,integer,text,jsonb)",
    "security.amend_futures_with_parties(uuid,uuid,uuid,integer,uuid,uuid,text,uuid,timestamptz,timestamptz,timestamptz,numeric,numeric,text,text,text,uuid,integer,text,jsonb)",
    "security.book_futures_option(uuid,uuid,uuid,uuid,text,numeric,numeric,date,text,timestamptz,timestamptz,text,uuid,integer,text,jsonb)",
)


# Independent inventory of the published commission helpers, not parsed from the repair's guards.
HELPERS = (
    "amend_futures_with_brokers",
    "amend_futures_with_parties",
    "book_futures_option",
    "book_futures_option_with_brokers",
    "book_futures_with_brokers",
    "book_futures_with_parties",
    "determine_execution_commissions",
    "execution_commission_amount",
    "execution_commission_inputs",
    "execution_commission_settled",
    "execution_commission_state",
    "execution_commission_writer",
    "record_execution_brokers",
    "require_execution_brokers",
    "save_execution_commission_row",
)
ALIASES = (
    "book_futures_before_execution_brokers",
    "amend_futures_before_execution_brokers",
    "book_futures_option_before_execution_brokers",
)


def helper_state(query: Callable[..., Any]):
    """Returns the signature, metadata and source of each commission helper.

    Args:
        query: Runs SQL on the database under test and returns its text result.

    Returns:
        One object per helper and alias, ordered by name.
    """
    names = ",".join(
        "'" + name + "'"
        for name in HELPERS + ALIASES + ("require_legacy_execution_replay",)
    )
    return json.loads(
        query(f"""SET search_path=pg_catalog;
        SELECT jsonb_agg(jsonb_build_object('signature',p.oid::regprocedure::text,'name',p.proname,
         'metadata',to_jsonb(p)-'prosrc'-'proname','source',p.prosrc) ORDER BY p.proname)
        FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
        WHERE n.nspname='security' AND p.proname IN({names});""")
    )


def upgrade_guards(query: Callable[..., Any], migration: Path, helpers, valid_row):
    """Checks that the forward repair refuses each drifted predecessor.

    Args:
        query: Runs SQL on the database under test; raises `RuntimeError` on failure.
        migration: Path of the forward repair migration.
        helpers: `helper_state` entries of the published commission helpers.
        valid_row: Id of a valid retained commission row copied into invalid probes.

    Raises:
        AssertionError: When the repair applies over a drifted predecessor.
    """
    from tools.assistant_context import migration_body

    body = migration_body(migration.read_text())

    def refused(change: str, expected: str):
        try:
            query("BEGIN;" + change + body + "ROLLBACK;")
        except RuntimeError as error:
            assert "ERROR:  execution_commission_contract_upgrade: " + expected in str(
                error
            ), error
        else:
            raise AssertionError("Forward repair admitted " + expected)

    for helper in helpers:
        signature = helper["signature"]
        for change in (
            (
                f"DO $$DECLARE d text=pg_get_functiondef('{signature}'::regprocedure);BEGIN "
                "EXECUTE replace(d,'AS $function$','AS $function$ /* synthetic predecessor drift */ ');END$$;"
            ),
            f"ALTER FUNCTION {signature} OWNER TO openetrm_runtime;",
            f"GRANT EXECUTE ON FUNCTION {signature} TO PUBLIC;",
            f"ALTER FUNCTION {signature} SET work_mem='64kB';",
        ):
            refused(change, "changed helper " + signature)
    refused(
        "ALTER TABLE trading.execution_commission_rows DROP CONSTRAINT execution_commission_rows_check1;",
        "changed due constraint",
    )
    for change in (
        "DISABLE ROW LEVEL SECURITY",
        "NO FORCE ROW LEVEL SECURITY",
        "OWNER TO openetrm_runtime",
    ):
        refused(
            "ALTER TABLE trading.execution_commission_rows " + change + ";",
            "changed due constraint",
        )
    for name in ALIASES + ("require_legacy_execution_replay",):
        refused(
            f"CREATE FUNCTION security.{name}() RETURNS integer LANGUAGE sql AS $$SELECT 1$$;",
            "replay name collision",
        )
    # The original CHECK admits UNKNOWN for a missing parameter. Preserve a real
    # row's exact references, then insert this invalid predecessor only in the probe.
    columns = query(
        "SELECT string_agg(quote_ident(attname),',' ORDER BY attnum) FROM pg_attribute WHERE attrelid='trading.execution_commission_rows'::regclass AND attnum>0 AND NOT attisdropped AND attgenerated='';"
    )
    for rule in ("next_month_day_utc_v1", "trade_date_plus_days_utc_v1"):
        refused(
            f"""INSERT INTO trading.execution_commission_rows({columns})
            SELECT {",".join("changed." + column for column in columns.split(","))}
            FROM trading.execution_commission_rows r CROSS JOIN LATERAL jsonb_populate_record(NULL::trading.execution_commission_rows,
             to_jsonb(r)||jsonb_build_object('id','{uuid4()}','due_rule','{rule}','due_parameter',NULL)) changed
            WHERE r.id='{valid_row}';""",
            "invalid retained due parameters",
        )
    print(
        "PASS forward repair refuses all 15 helper body/owner/ACL/config drifts, due constraint/RLS/owner drift, alias collisions and both invalid retained due parameters",
        flush=True,
    )


def literal(value: dict[str, Any]):
    """Returns `value` as a quoted SQL `jsonb` literal.

    Args:
        value: JSON-serializable object to embed in SQL.

    Returns:
        The literal with single quotes escaped.
    """
    return "'" + json.dumps(value).replace("'", "''") + "'::jsonb"


def fixture(root: Path):
    """Returns the baseline preview fixture with the trading fixture added.

    Args:
        root: Repository root that holds the fixture sources.

    Returns:
        The reference, market and security SQL and the manifest.
    """
    reference, market, security, manifest = baseline(root)
    return (
        reference,
        market,
        security + "\n" + trading_fixture(manifest["catalogId"]),
        manifest,
    )


def checks(query: Callable[..., Any], manifest: dict[str, Any], case):
    """Runs the upgrade, retry, due-rule or currency regression `case` names.

    Args:
        query: Runs SQL on the database under test; raises `RuntimeError` on failure.
        manifest: Fixture manifest with the catalog, tenant and workspace ids.
        case: One of `upgrade-retry`, `due-parameters`, `noop-retry` or
            `currency-reference`.

    Raises:
        AssertionError: When a no-fee Determine succeeds without a current permission.
    """
    catalog, tenant, workspace, rcat, rrev = (
        manifest[k]
        for k in (
            "catalogId",
            "tenantId",
            "workspaceId",
            "referenceCatalogId",
            "referenceRevisionId",
        )
    )
    query(f"SELECT security.initialize_operating_policies('{tenant}','{workspace}');")
    query(catalogue_fixture(manifest, "https://preview.invalid"))
    query(
        "INSERT INTO security.role_permissions SELECT id,'ManageAgreements' FROM security.roles WHERE code='trader' ON CONFLICT DO NOTHING;"
    )
    # Permission is a fixture choice, independent of the public role's generated identity or code.
    query(
        "INSERT INTO security.role_permissions SELECT role_id,'ManageAgreements' FROM security.role_permissions WHERE permission='BookTrade' ON CONFLICT DO NOTHING;"
    )

    def call(sql: str, profile: str = "trader", scope: dict[str, Any] = manifest):
        token = query(
            "SET SESSION AUTHORIZATION preview_authenticator; SELECT security.issue_context("
            f"'{scope.get('identityIssuer', 'https://preview.invalid')}','{profile}','human_interactive','{scope['tenantId']}','{scope['workspaceId']}',NULL,'preview_runtime',60);"
        )
        return query(
            f"SET SESSION AUTHORIZATION preview_runtime; BEGIN; SELECT security.use_context('{token}'); {sql} COMMIT;"
        )

    contract = query(
        f"SELECT id FROM market_data.contracts WHERE catalog_id='{catalog}' AND revision_id='{manifest['revisionId']}' AND kind='future' ORDER BY delivery_from,id LIMIT 1;"
    )
    parties = trade_booking()
    brokers = futures_brokers(parties)
    operation = str(uuid4())
    old_book = (
        f"SELECT security.book_futures_with_parties('{catalog}','{operation}','d1000000-0000-0000-0000-000000000001',"
        f"'{manifest['revisionId']}','future','{contract}','2020-12-18T16:00:00Z',NULL,1,3,'contract_lot_execution_pnl_v2',NULL,NULL,NULL,{literal(parties)})::text;"
    )
    booked = json.loads(call(old_book))
    trade = booked["tradeId"]
    old_amend = (
        f"SELECT security.amend_futures_with_parties('{catalog}','{uuid4()}','{trade}',1,'d1000000-0000-0000-0000-000000000001',"
        f"'{manifest['revisionId']}','future','{contract}','2020-12-18T16:00:00Z','2020-12-18T16:00:00Z',NULL,2,3,'Synthetic pre-upgrade amendment',"
        f"'contract_lot_execution_pnl_v2','unprocessed_futures_booking_amendment_v1',NULL,NULL,NULL,{literal(parties)})::text;"
    )
    amended = json.loads(call(old_amend)) if case == "upgrade-retry" else None
    option = None
    if case == "upgrade-retry":
        # The independent exchange fixture already supplies an executable option and premium cash Side.
        from tools.exchange_fixture import fixture as exchange_fixture
        from tools.seed_fixture_market import load_fixture

        root = Path(__file__).resolve().parents[1]
        refs, marks, access, trading, other = exchange_fixture(root)
        load_fixture(query, refs, marks, access, other)
        query(trading)
        query(
            f"SELECT security.initialize_operating_policies('{other['tenantId']}','{other['workspaceId']}');"
        )
        query(catalogue_fixture(other, other["identityIssuer"]))
        option_book = query(
            f"SELECT id FROM trading.books WHERE catalog_id='{other['catalogId']}' ORDER BY id LIMIT 1;"
        )
        series = query(
            f"SELECT code FROM ref_data.futures_option_series WHERE(catalog_id,revision_id,product_code,option_right)="
            f"('{other['referenceCatalogId']}','{other['referenceRevisionId']}','nymex_on','call') ORDER BY expiry_at,strike LIMIT 1;"
        )
        option_parties = {}
        for role, table in [
            ("legalEntity", "legal_entities"),
            ("counterparty", "counterparties"),
        ]:
            key, revision = query(
                f"SELECT id::text||'|'||revision::text FROM trading.{table} WHERE catalog_id='{other['catalogId']}' ORDER BY id LIMIT 1;"
            ).split("|")
            option_parties[role + "Id"], option_parties[role + "Revision"] = (
                key,
                int(revision),
            )
        option_operation = str(uuid4())
        old_option = (
            f"SELECT security.book_futures_option('{other['catalogId']}','{option_operation}','{option_book}','{other['revisionId']}',"
            f"'{series}',2,0.1,'2026-10-19','premium_paid_up_front','2026-10-16T14:00:00Z',NULL,'futures_option_premium_v1',NULL,NULL,NULL,{literal(option_parties)})::text;"
        )
        option = json.loads(call(old_option, scope=other))
    product, currency = query(
        f"SELECT s.product_code||'|'||p.quote_currency_code FROM market_data.contracts c "
        "JOIN ref_data.futures_series s ON(s.catalog_id,s.revision_id,s.code)=(c.reference_catalog_id,c.reference_revision_id,c.futures_series_code) "
        "JOIN ref_data.futures_products p ON(p.catalog_id,p.revision_id,p.code)=(s.catalog_id,s.revision_id,s.product_code) "
        f"WHERE(c.catalog_id,c.revision_id,c.id)=('{catalog}','{manifest['revisionId']}','{contract}');"
    ).split("|")

    def row(**changes):
        return {
            "rowId": None,
            "expectedRevision": 0,
            "kind": "clearing_commission",
            "brokerId": brokers["clearingBrokerId"],
            "brokerRevision": brokers["clearingBrokerRevision"],
            "product": "futures",
            "referenceCatalogId": rcat,
            "referenceRevisionId": rrev,
            "productCode": product,
            "validFrom": "2020-01-01",
            "validTo": None,
            "status": "active",
            "basis": "per_lot_per_side_v1",
            "rate": "1.25",
            "currencyCode": currency,
            "decimalPlaces": 2,
            "rounding": "currency_minor_units_to_even_v1",
            "dueRule": "trade_date_utc_v1",
            "dueParameter": None,
        } | changes

    def save(terms: dict[str, Any]):
        return json.loads(
            call(
                f"SELECT security.save_execution_commission_row('{catalog}','{uuid4()}',{literal(terms)})::text;"
            )
        )

    # Install the exact published prefix before the new forward repair. Legacy
    # requests above were accepted on 0440; fresh brokered facts below exist on 0446.
    migrations = Path(__file__).resolve().parents[1] / "db/migrations"
    for number in range(441, 447):
        paths = list(migrations.glob(f"{number:04d}_*.sql"))
        assert len(paths) == 1, paths
        query(paths[0].read_text())
    repair = migrations / "0447_execution_commission_contract_repairs.sql"
    assert (
        query(
            f"SELECT count(*) FROM trading.execution_brokers WHERE(catalog_id,trade_id)=('{catalog}','{trade}');"
        )
        == "0"
    )
    if case != "upgrade-retry":
        query(repair.read_text())

    if case == "upgrade-retry":
        tables = [
            "trading.publications",
            "trading.trades",
            "trading.trade_revisions",
            "trading.futures_option_trade_revisions",
            "trading.instruments",
            "trading.trade_instruments",
            "trading.booking_facts",
            "trading.execution_brokers",
            "trading.cash_payment_memberships",
            "settlement_data.cash_payment_revisions",
            "settlement_data.execution_commission_determinations",
            "settlement_data.execution_commission_requests",
            "trading.execution_commission_rows",
            "trading.execution_commission_requests",
            "trading.cash_payment_instruments",
            "trading.trade_references",
            "trading.instrument_references",
            "trading.knowledge_receipts",
        ]

        def facts():
            # Compare retained values, not merely counts: replays must not revise or replace any fact.
            return query(
                "SELECT jsonb_build_array("
                + ",".join(
                    f"(SELECT md5(coalesce(jsonb_agg(to_jsonb(t) ORDER BY to_jsonb(t)::text),'[]')::text) FROM {table} t)"
                    for table in tables
                )
                + ")::text;"
            )

        valid = save(row())
        fresh = old_book.replace(operation, str(uuid4())).replace(
            "security.book_futures_with_parties(", "security.book_futures_with_brokers("
        )
        fresh = fresh.replace(
            f"{literal(parties)})::text;",
            f"{literal(parties)},{literal(brokers)})::text;",
        )
        prefix_booked = json.loads(call(fresh))
        assert (
            query(
                f"SELECT count(*) FROM trading.execution_brokers WHERE trade_id='{prefix_booked['tradeId']}';"
            )
            == "1"
        )
        helpers = helper_state(query)
        assert len(helpers) == 15 and {h["name"] for h in helpers} == set(HELPERS), (
            helpers
        )
        sequences = lambda: query(
            "SELECT jsonb_agg(to_jsonb(s) ORDER BY schemaname,sequencename)::text FROM pg_sequences s;"
        )
        authority_sql = """SELECT jsonb_build_object('tables',(SELECT jsonb_agg(jsonb_build_array(c.oid,c.relname,c.relowner,c.relacl,c.relrowsecurity,c.relforcerowsecurity) ORDER BY c.oid)
            FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace WHERE n.nspname IN('trading','settlement_data') AND c.relkind='r'),
            'policies',(SELECT jsonb_agg(to_jsonb(p) ORDER BY schemaname,tablename,policyname) FROM pg_policies p WHERE schemaname IN('trading','settlement_data')))::text;"""
        before, seq, authority = facts(), sequences(), query(authority_sql)
        upgrade_guards(query, repair, helpers, valid["id"])
        assert (
            facts() == before
            and sequences() == seq
            and helper_state(query) == helpers
            and query(authority_sql) == authority
        ), "A rejected upgrade left changes"
        query(repair.read_text())
        assert (
            facts() == before
            and sequences() == seq
            and query(authority_sql) == authority
        ), "Forward repair changed retained facts, sequences or table authority"
        after_helpers = {h["name"]: h for h in helper_state(query)}
        renamed = dict(
            zip(
                (
                    "book_futures_with_parties",
                    "amend_futures_with_parties",
                    "book_futures_option",
                ),
                ALIASES,
            )
        )
        for old in helpers:
            current = after_helpers[renamed.get(old["name"], old["name"])]
            assert old["metadata"] == current["metadata"], (
                "Changed existing OID or nonbody metadata",
                old["name"],
            )
            if old["name"] in renamed or old["name"] not in (
                "book_futures_with_brokers",
                "amend_futures_with_brokers",
                "book_futures_option_with_brokers",
                "execution_commission_settled",
                "determine_execution_commissions",
            ):
                assert current["source"] == old["source"], (
                    "Changed retained helper body",
                    old["name"],
                )
            if old["name"] in renamed:
                wrapper = after_helpers[old["name"]]
                assert wrapper["metadata"]["oid"] != old["metadata"]["oid"]
                assert (
                    wrapper["metadata"]["proargnames"] == old["metadata"]["proargnames"]
                ), old["name"]
        for name in renamed.keys() | {"require_legacy_execution_replay"}:
            sig = after_helpers[name]["signature"]
            acl = json.loads(
                query(
                    f"SELECT jsonb_agg(a.grantee::regrole::text||':'||a.privilege_type||':'||a.is_grantable::text ORDER BY a.grantee::regrole::text) FROM pg_proc p,LATERAL aclexplode(p.proacl)a WHERE p.oid='{sig}'::regprocedure;"
                )
            )
            expected_acl = (
                ["openetrm_security_owner:EXECUTE:false"]
                if name == "require_legacy_execution_replay"
                else [
                    "openetrm_runtime:EXECUTE:false",
                    "openetrm_security_owner:EXECUTE:false",
                ]
            )
            assert acl == expected_acl, (name, acl)
        # An existing brokered command still replays through its now-repointed wrapper.
        assert json.loads(call(fresh)) == prefix_booked and facts() == before
        print(
            "PASS populated forward repair preserves all facts/sequences/table authority, original writer aliases and existing helper OIDs/metadata; new replay wrappers retain argument names and closed ACLs",
            flush=True,
        )

        def replay(sql: str, expected, scope: dict[str, Any] = manifest):
            before = facts()
            observed = json.loads(call(sql, scope=scope))
            assert observed == expected, (expected, observed)
            assert facts() == before, "A legacy replay changed retained facts"

        def rejected(
            sql: str,
            message: str | None = None,
            *,
            code: str = "P0001",
            profile: str = "trader",
            scope: dict[str, Any] = manifest,
        ):
            before = facts()
            assert sql.startswith("SELECT "), sql
            check = (
                f"IF SQLERRM IS DISTINCT FROM '{message}' THEN RAISE;END IF;"
                if message
                else ""
            )
            call(
                "DO $replay$ BEGIN PERFORM "
                + sql.removeprefix("SELECT ")
                + " RAISE EXCEPTION 'Expected replay rejection'; EXCEPTION WHEN SQLSTATE '"
                + code
                + "' THEN "
                + (check or "NULL;")
                + " END $replay$;",
                profile,
                scope,
            )
            assert facts() == before, "A rejected replay changed retained facts"

        replay(old_book, booked)
        replay(old_amend, amended)
        replay(old_option, option, other)
        for signature, alias in zip(
            LEGACY_SIGNATURES,
            [
                "book_futures_before_execution_brokers",
                "amend_futures_before_execution_brokers",
                "book_futures_option_before_execution_brokers",
            ],
        ):
            private = "security." + alias + signature[signature.index("(") :]
            assert (
                query(
                    f"SELECT has_function_privilege('preview_runtime','{private}','EXECUTE');"
                )
                == "f"
            ), private
        for sql, alias, scope in [
            (old_book, "book_futures_before_execution_brokers", manifest),
            (old_amend, "amend_futures_before_execution_brokers", manifest),
            (old_option, "book_futures_option_before_execution_brokers", other),
        ]:
            original = sql.split("security.", 1)[1].split("(", 1)[0]
            rejected(
                sql.replace("security." + original + "(", "security." + alias + "("),
                code="42501",
                scope=scope,
            )

        # A second fully authorized principal may not claim the first actor's receipt.
        for scope, requests in [
            (
                manifest,
                [(old_book, "futures_conflict"), (old_amend, "futures_conflict")],
            ),
            (other, [(old_option, "option_conflict")]),
        ]:
            issuer = scope.get("identityIssuer", "https://preview.invalid")
            actor = query(
                f"SELECT principal_id FROM security.identity_bindings WHERE issuer='{issuer}' AND subject='trader';"
            )
            editor = query(
                f"SELECT principal_id FROM security.identity_bindings WHERE issuer='{issuer}' AND subject='editor';"
            )
            query(
                f"INSERT INTO security.role_grants SELECT gen_random_uuid(),'{editor}',role_id,tenant_id,workspace_id,granted_from,granted_to,false "
                f"FROM security.role_grants WHERE principal_id='{actor}' AND NOT revoked;"
            )
            for sql, conflict in requests:
                rejected(sql, conflict, profile="editor", scope=scope)
            query(
                f"UPDATE security.role_grants SET revoked=true WHERE principal_id='{actor}';"
            )
            try:
                for sql, _ in requests:
                    rejected(sql, code="42501", scope=scope)
            finally:
                query(
                    f"UPDATE security.role_grants SET revoked=false WHERE principal_id='{actor}';"
                )
        rejected(old_book.replace("NULL,1,3,", "NULL,7,3,"), "futures_conflict")
        rejected(
            old_amend.replace(
                "Synthetic pre-upgrade amendment", "Synthetic changed retry"
            ),
            "futures_conflict",
        )
        rejected(
            old_option.replace("',2,0.1,", "',3,0.1,"), "option_conflict", scope=other
        )
        for sql, old_operation, scope in [
            (old_book, operation, manifest),
            (old_amend, old_amend.split("','")[1], manifest),
            (old_option, option_operation, other),
        ]:
            rejected(
                sql.replace(old_operation, str(uuid4())),
                "execution_brokers",
                scope=scope,
            )

        # Add explicit brokers to a later revision; old operation receipts still describe the original revisions.
        later = old_amend.replace(old_amend.split("','")[1], str(uuid4())).replace(
            f"'{trade}',1,", f"'{trade}',2,"
        )
        later = later.replace(
            "security.amend_futures_with_parties(",
            "security.amend_futures_with_brokers(",
        )
        later = later.replace(
            f"{literal(parties)})::text;",
            f"{literal(parties)},{literal(brokers)})::text;",
        )
        json.loads(call(later))
        replay(old_book, booked)
        replay(old_amend, amended)
        legacy_later = later.replace(
            "security.amend_futures_with_brokers(",
            "security.amend_futures_with_parties(",
        )
        legacy_later = legacy_later.replace(f",{literal(brokers)})::text;", ")::text;")
        rejected(legacy_later, "futures_conflict")
        for sql, old_operation, scope, selected_brokers, conflict in [
            (old_book, operation, manifest, brokers, "futures_conflict"),
            (
                old_option,
                option_operation,
                other,
                futures_brokers(option_parties),
                "option_conflict",
            ),
        ]:
            legacy = sql.replace(old_operation, str(uuid4()))
            native = legacy.replace(
                "security.book_futures_with_parties(",
                "security.book_futures_with_brokers(",
            )
            native = native.replace(
                "security.book_futures_option(",
                "security.book_futures_option_with_brokers(",
            )
            native = native.replace(")::text;", f",{literal(selected_brokers)})::text;")
            json.loads(call(native, scope=scope))
            rejected(legacy, conflict, scope=scope)
        print(
            "PASS populated upgrade preserves all three legacy receipts, current authority and exact payloads; fresh/brokered legacy writes and private helper access are denied without changing facts",
            flush=True,
        )
        return

    if case == "due-parameters":
        failures = []
        for kind, rule in [
            ("clearing_commission", "next_month_day_utc_v1"),
            ("execution_commission", "trade_date_plus_days_utc_v1"),
        ]:
            try:
                accepted = save(row(kind=kind, dueRule=rule, dueParameter=None))
            except RuntimeError as error:
                assert "commission_terms" in str(error), error
            else:
                failures.append(f"{rule} accepted a missing parameter: {accepted}")
        assert not failures, "\n".join(failures)
        assert (
            query(
                f"SELECT count(*) FROM trading.execution_commission_rows WHERE catalog_id='{catalog}';"
            )
            == "0"
        )
        print(
            "PASS native commission rows refuse missing parameters for both parameterized due rules",
            flush=True,
        )
        return

    determine_operation = str(uuid4())
    determine = lambda managed: json.loads(
        call(
            f"SELECT security.determine_execution_commissions('{catalog}','{determine_operation}','{trade}','determination',{literal(managed)})::text;"
        )
    )
    first = determine([]) if case == "noop-retry" else None
    if first is not None:
        assert {fee["reason"] for fee in first["commissions"]} == {
            "no_broker_recorded"
        }, first

    if case == "currency-reference":
        successor = str(uuid4())
        call(
            f"SELECT security.save_reference_display_edit('{rcat}','{rrev}','{rrev}','{successor}','currencies','{currency}',"
            f"{literal({'name': 'Synthetic successor currency'})});",
            "editor",
        )
        call(
            f"SELECT security.apply_reference_display('{rcat}','{rrev}','{successor}','{uuid4()}',0);",
            "approver",
        )
        assert successor != rrev
        selected = save(
            row(referenceRevisionId=successor, basis="per_notional_v1", rate="0.0001")
        )
    else:
        assert case == "noop-retry", case
        selected = save(row())
    # The post-upgrade amendment records explicit brokers but does not itself determine a fee.
    amend = old_amend.replace(
        "security.amend_futures_with_parties(", "security.amend_futures_with_brokers("
    )
    amend = amend.replace(
        f"{literal(parties)})::text;", f"{literal(parties)},{literal(brokers)})::text;"
    )
    json.loads(call(amend))
    facts = json.loads(
        call(
            f"SELECT security.execution_commission_inputs('{catalog}','{trade}')::text;"
        )
    )
    before = query(
        f"SELECT count(*) FROM settlement_data.execution_commission_determinations WHERE(catalog_id,trade_id)=('{catalog}','{trade}');"
    )
    if case == "noop-retry":
        # Independent flat per-lot oracle: two lots at 1.25 payable, due on the execution's recorded trade date.
        managed = [
            {
                "kind": "clearing_commission",
                "status": "determined",
                "reason": None,
                "rowId": selected["id"],
                "rowRevision": 1,
                "exactAmount": "-2.5",
                "amount": "-2.5",
                "paymentDate": facts["tradeDate"],
            }
        ]
        retried = determine(managed)
        assert retried == first, (first, retried)
        assert (
            query(
                f"SELECT count(*) FROM settlement_data.execution_commission_determinations WHERE(catalog_id,trade_id)=('{catalog}','{trade}');"
            )
            == before
        )
        assert (
            query(
                f"SELECT count(*) FROM settlement_data.execution_commission_requests WHERE(catalog_id,operation_id)=('{catalog}','{determine_operation}');"
            )
            == "1"
        )
        for permission in ("AmendTrade", "ReadTrades"):
            roles = json.loads(
                query(
                    f"SELECT coalesce(jsonb_agg(role_id),'[]') FROM security.role_permissions WHERE permission='{permission}';"
                )
            )
            assert roles, permission
            query(
                f"DELETE FROM security.role_permissions WHERE permission='{permission}';"
            )
            try:
                try:
                    determine(managed)
                except RuntimeError as error:
                    assert "commission_denied" in str(error), error
                else:
                    raise AssertionError(
                        "A no-fee receipt bypassed current " + permission
                    )
            finally:
                for role in roles:
                    query(
                        f"INSERT INTO security.role_permissions(role_id,permission) VALUES('{role}','{permission}');"
                    )
            assert determine(managed) == first
        assert (
            query(
                f"SELECT count(*) FROM settlement_data.execution_commission_requests WHERE(catalog_id,operation_id)=('{catalog}','{determine_operation}');"
            )
            == "1"
        )
        assert (
            query(
                f"SELECT count(*) FROM settlement_data.execution_commission_determinations WHERE(catalog_id,trade_id)=('{catalog}','{trade}');"
            )
            == before
        )
        print(
            "PASS a no-broker Determine retry retains its first outcome after a brokered amendment and creates no new fee",
            flush=True,
        )
        return
    assert facts["referenceRevisionId"] == rrev and rrev != successor, facts
    assert facts["lotQuantity"] is not None and facts["currency"] == currency, facts
    # Equal codes are different exact currencies across reference revisions. No denomination mapping was supplied.
    expected = [
        {
            "kind": "clearing_commission",
            "status": "unassessed",
            "reason": "notional_unavailable",
            "rowId": None,
            "rowRevision": None,
            "exactAmount": None,
            "amount": None,
            "paymentDate": None,
        }
    ]
    outcome = determine(expected)
    assert [
        (fee["status"], fee["reason"], fee["amount"]) for fee in outcome["commissions"]
    ] == [("unassessed", "notional_unavailable", None)], outcome
    print(
        "PASS a per-notional fee never treats an execution currency and a successor-revision currency as the same exact reference",
        flush=True,
    )


if __name__ == "__main__":
    parser = argparse.ArgumentParser(add_help=False)
    parser.add_argument(
        "--case",
        choices=[
            "upgrade-retry",
            "due-parameters",
            "noop-retry",
            "currency-reference",
            "all",
        ],
        default="all",
    )
    selected, remaining = parser.parse_known_args()
    cases = (
        ["upgrade-retry", "due-parameters", "noop-retry", "currency-reference"]
        if selected.case == "all"
        else [selected.case]
    )
    for case in cases:
        main(
            checks=lambda query, manifest: checks(query, manifest, case),
            fixture_factory=fixture,
            through_migration="0440",
            arguments=remaining,
        )
