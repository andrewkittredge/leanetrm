"""Qualify the reader-only commission upgrade over real paid cash, rolling back every probe."""

from collections.abc import Callable
from pathlib import Path
from typing import Any

from tools.assistant_context import migration_body
from tools.native_read_transport import select_context_inputs


def run_checks(
    query: Callable[..., Any],
    manifest: dict[str, Any],
    context: dict[str, Any],
    at: str,
    book,
    trade,
    fee,
    premium,
):
    """Checks the commission ledger upgrade preserves rows, facts and identity.

    Args:
        query: Runs SQL on the preview database; raises `RuntimeError` on failure.
        manifest: Preview manifest with the catalog, tenant and workspace ids.
        context: Retained trading context whose ledger is read.
        at: Trading instant of the ledger read.
        book: Book id that scopes the ledger read.
        trade: Trade id that scopes the ledger read.
        fee: Binding id of the paid commission fee.
        premium: Binding id of the ordinary premium payment.

    Raises:
        AssertionError: When the upgrade admits a drifted predecessor helper.
    """
    migrations = Path(__file__).resolve().parents[1] / "db/migrations"
    predecessor = next(migrations.glob("0250_*.sql")).read_text()
    start = predecessor.index("CREATE FUNCTION security.read_cash_payment_ledger(")
    end = predecessor.index("END$$;", start) + len("END$$;")
    restore = predecessor[start:end].replace(
        "CREATE FUNCTION", "CREATE OR REPLACE FUNCTION", 1
    )
    upgrade = migration_body(
        (migrations / "0444_commission_cash_ledger.sql").read_text()
    )
    signature = "security.read_cash_payment_ledger(uuid,uuid,timestamptz,uuid[],uuid[])"
    metadata = f"SELECT to_jsonb(p)-'prosrc' FROM pg_proc p WHERE p.oid='{signature}'::regprocedure"
    # Full rows, including publication and payment revision identities, rather than aggregate amounts alone.
    tables = (
        "trading.cash_payment_memberships",
        "trading.cash_payment_instruments",
        "settlement_data.cash_payment_revisions",
        "settlement_data.execution_commission_determinations",
        "trading.publications",
        "trading.knowledge_receipts",
    )
    facts = (
        "SELECT jsonb_build_array("
        + ",".join(
            f"(SELECT coalesce(jsonb_agg(to_jsonb(t) ORDER BY to_jsonb(t)::text),'[]') FROM {table} t)"
            for table in tables
        )
        + ")"
    )
    sequences = "SELECT coalesce(jsonb_agg(to_jsonb(s) ORDER BY schemaname,sequencename),'[]') FROM pg_sequences s"
    capture = f"""CREATE TEMP TABLE ledger_upgrade_metadata AS {metadata};
        CREATE TEMP TABLE ledger_upgrade_facts AS {facts};
        CREATE TEMP TABLE ledger_upgrade_sequences AS {sequences};
        CREATE TEMP TABLE ledger_upgrade_before(value jsonb);
        GRANT SELECT,INSERT ON ledger_upgrade_before TO preview_runtime;"""
    cat = manifest["catalogId"]
    bind = (
        select_context_inputs(cat, context)
        + f"SELECT security.use_market_context('{cat}','{context['contextId']}');SELECT security.use_trading_context('{cat}','{at}');"
    )
    read = f"security.read_cash_payment_ledger('{cat}','{context['contextId']}','{at}',ARRAY['{book}']::uuid[],ARRAY['{trade}']::uuid[])"
    statement = (
        bind
        + f"INSERT INTO ledger_upgrade_before SELECT v FROM {read} v;RESET SESSION AUTHORIZATION;"
        + upgrade
        + f"""
        DO $preserved$BEGIN
         IF ({metadata}) IS DISTINCT FROM (SELECT * FROM ledger_upgrade_metadata)
          OR ({facts}) IS DISTINCT FROM (SELECT * FROM ledger_upgrade_facts)
          OR ({sequences}) IS DISTINCT FROM (SELECT * FROM ledger_upgrade_sequences)
         THEN RAISE EXCEPTION 'Commission ledger upgrade changed metadata, retained facts or sequences';END IF;
        END$preserved$;
        SET LOCAL SESSION AUTHORIZATION preview_runtime;
        DO $rows$DECLARE old_rows jsonb;new_rows jsonb;fees integer;premiums integer;BEGIN
         SELECT jsonb_agg(value ORDER BY value::text) INTO old_rows FROM ledger_upgrade_before;
         SELECT jsonb_agg(v-'commission' ORDER BY (v-'commission')::text),
          count(*) FILTER(WHERE v->>'binding_id'='{fee}' AND v->'commission'='true'::jsonb),
          count(*) FILTER(WHERE v->>'binding_id'='{premium}' AND v->'commission'='false'::jsonb)
          INTO new_rows,fees,premiums FROM {read} v;
         IF old_rows IS DISTINCT FROM new_rows OR fees<>1 OR premiums<>1
         THEN RAISE EXCEPTION 'Commission ledger upgrade changed old rows or misclassified populated cash';END IF;
        END$rows$;"""
    )
    # This populated fixture belongs to the exchange workspace. Its HTTP risk profile
    # and this native probe must use the same issuer; the standard preview issuer
    # denotes a different principal and has no authority over these market inputs.
    token = query(
        "SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
        f"'https://exchange-preview.invalid','risk','human_interactive','{manifest['tenantId']}',"
        f"'{manifest['workspaceId']}',NULL,'preview_runtime',60);"
    )
    query(
        f"BEGIN;{restore}{capture}SET LOCAL SESSION AUTHORIZATION preview_runtime;"
        f"SELECT security.use_context('{token}');{statement}ROLLBACK;"
    )
    # Each drift probe starts from the canonical predecessor; an unrelated already-upgraded body cannot satisfy it.
    for drift in (
        f"ALTER FUNCTION {signature} SET work_mem='64kB';",
        f"GRANT EXECUTE ON FUNCTION {signature} TO PUBLIC;",
        restore.replace(
            "PERFORM security.require_cash_ledger_scope",
            "/* synthetic drift */ PERFORM security.require_cash_ledger_scope",
            1,
        ),
    ):
        try:
            query("BEGIN;" + restore + drift + upgrade + "ROLLBACK;")
        except RuntimeError as error:
            assert "commission_cash_ledger_predecessor" in str(error), error
        else:
            raise AssertionError("Commission ledger upgrade admitted predecessor drift")
    print(
        "PASS populated commission ledger upgrade: exact paid fee and ordinary premium rows preserved, flags distinguished, helper identity/security and financial facts/sequences unchanged; predecessor drift refused; probes rolled back",
        flush=True,
    )
