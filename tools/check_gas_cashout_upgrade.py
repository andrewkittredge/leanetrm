"""Populated 0444-to-0445 cash-out upgrade in an owned disposable database (D497)."""

import argparse
import json
import os
import shutil
import subprocess
import tempfile
import time
from collections.abc import Callable
from copy import deepcopy
from pathlib import Path
from typing import Any
from urllib.request import urlopen
from uuid import uuid4

from tools.assistant_context import migration_body
from tools.check_booked_side_programs import capture_context, runtime_query
from tools.check_reference_editing import main
from tools.preview_fixture import CURRENCY, catalogue_fixture, trading_fixture
from tools.preview_fixture import fixture as baseline

ROOT = Path(__file__).resolve().parents[1]


def fixture(root: Path):
    """Returns the baseline fixture with gas pricing and imbalance days added.

    Args:
        root: Repository root holding the synthetic fixture files.

    Returns:
        The reference, market and access SQL, with the trading fixture appended
        to access, and the fixture manifest.
    """
    from tools.gas_pricing_fixture import add_fixture

    reference, market, access, manifest = add_fixture(
        *baseline(root, fixing_frames=True), imbalance_days=True
    )
    return (
        reference,
        market,
        access + "\n" + trading_fixture(manifest["catalogId"]),
        manifest,
    )


def checks(query: Callable[..., Any], manifest: dict[str, Any], dotnet):
    """Upgrades a populated 0444 database to 0445 and checks cash-out data holds.

    Args:
        query: Runs SQL on the owned database; raises `RuntimeError` on failure.
        manifest: Fixture manifest with the catalog, tenant and workspace ids.
        dotnet: Path of the dotnet executable that runs the baseline API.

    Raises:
        AssertionError: When the baseline API does not start or the upgrade
            accepts drifted predecessor sources or keys.
    """
    from tools.check_gas_pricing import request
    from tools.preview_client import PreviewClient
    from tools.run_preview import reserve_port

    catalog = manifest["catalogId"]
    query(
        f"SELECT security.initialize_operating_policies('{manifest['tenantId']}','{manifest['workspaceId']}');"
    )
    query(catalogue_fixture(manifest, "https://preview.invalid"))
    # The native harness owns this cluster; derive its actual socket directory, never attach another server.
    socket = query("SELECT current_setting('unix_socket_directories');")
    port = query("SELECT current_setting('port');")
    preview_root = Path(socket)
    with tempfile.TemporaryDirectory(
        prefix="oetrm-cashout-upgrade-", dir="/tmp"
    ) as directory:
        owned = Path(directory)
        run_id = str(uuid4())
        (preview_root / ".openetrm-preview").write_text(run_id)
        (preview_root / "manifest.json").write_text(json.dumps(manifest))
        shutil.copyfile(
            ROOT / "deploy/process-limits.example.json",
            preview_root / "process-limits.json",
        )
        shutil.copytree(ROOT / "web/dist", owned / "web")
        shutil.copytree(ROOT / "src/OpenEtrm.Api/bin/Debug/net10.0", owned / "api")
        api_port, reservation = reserve_port(0)
        url = f"http://127.0.0.1:{api_port}"
        env = {
            k: v
            for k, v in os.environ.items()
            if not k.startswith(("PG", "OPENETRM_PREVIEW_", "ASPNETCORE_"))
        }
        env.update(
            OPENETRM_PREVIEW_ROOT=str(preview_root),
            OPENETRM_PREVIEW_PORT=str(api_port),
            OPENETRM_PREVIEW_WEB=str(owned / "web"),
            OPENETRM_PREVIEW_RUNTIME=f"Host={socket};Port={port};Database=postgres;Username=preview_runtime;SSL Mode=Disable;Timeout=5;Command Timeout=30;Maximum Pool Size=8",
            OPENETRM_PREVIEW_AUTHENTICATOR=f"Host={socket};Port={port};Database=postgres;Username=preview_authenticator;SSL Mode=Disable;Timeout=5;Command Timeout=5;Maximum Pool Size=8",
        )
        reservation.close()
        with (owned / "api.log").open("w") as log:
            process = subprocess.Popen(
                [str(dotnet), str(owned / "api/OpenEtrm.Api.dll"), "--local-preview"],
                cwd=ROOT,
                env=env,
                stdout=log,
                stderr=subprocess.STDOUT,
            )
            try:
                deadline = time.monotonic() + 30
                while True:
                    if process.poll() is not None or time.monotonic() >= deadline:
                        raise AssertionError(
                            "Owned baseline API did not start: "
                            + (owned / "api.log").read_text()
                        )
                    if f"PREVIEW_READY {url}" not in (owned / "api.log").read_text():
                        time.sleep(0.1)
                        continue
                    try:
                        with urlopen(url + "/api/health", timeout=1) as response:
                            assert json.load(response)["runId"] == run_id, (
                                "Health response did not identify the owned API"
                            )
                            assert process.poll() is None, (
                                "Owned API exited before client admission"
                            )
                            break
                    except OSError:
                        if process.poll() is not None or time.monotonic() >= deadline:
                            raise AssertionError(
                                "Owned baseline API did not start: "
                                + (owned / "api.log").read_text()
                            )
                        time.sleep(0.1)
                client = PreviewClient(url)
                client.bootstrap()
                client.call("profile", {"profile": "trader"})
                _, template = request(client)
                body = deepcopy(template)
                body["physicalSides"][0].update(
                    deliveryFrom="2021-01-01", deliveryTo="2021-01-05"
                )
                body["physicalSides"][0].pop("quantityPolicy")
                body["cashSides"] = []
                body["imbalanceCashouts"] = [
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
                        "calendarPolicy": template["cashSides"][0]["calendarPolicy"],
                    }
                ]
                # Book an unstarted term. No new binding-aware stored valuation runs against the predecessor schema.
                booked = client.call("gas/composition/book", body)
            finally:
                process.terminate()
                try:
                    process.wait(timeout=15)
                except subprocess.TimeoutExpired:
                    process.kill()
                    process.wait(timeout=15)
    trade, binding = booked["tradeId"], booked["instrumentId"]
    # Advance the ordinary knowledge-receipt frontier after the committed booking, as an operating read does.
    # Capturing its explicit business date does not bind the subsequent write to a historical read-only view.
    capture_context(query, manifest, "2021-01-05")
    legacy = {
        "operationId": str(uuid4()),
        "tradeId": trade,
        "expectedRevision": 1,
        "sourceSlot": 0,
        "month": "2021-01-01",
        "paidAt": "2021-01-05T01:00:00Z",
        "currency": CURRENCY,
        "amount": "200",
        "toUs": [{"occurrence": 0, "amount": "300"}],
        "byUs": [{"occurrence": 1, "amount": "-100"}],
    }
    assert "bindingId" not in legacy

    def settle(value: dict[str, Any]):
        wire = json.dumps(value).replace("'", "''")
        return json.loads(
            runtime_query(
                query,
                manifest,
                f"SELECT security.record_gas_cash_settlement('{catalog}','{wire}'::jsonb,'2021-01-05T08:00:00Z');",
            )
        )

    accepted = settle(legacy)
    assert settle(legacy) == accepted
    print(
        "PASS predecessor 0444 accepts and reconciles the original single-binding cash-out settlement request",
        flush=True,
    )
    assert (
        query(
            f"SELECT count(*) FROM trading.gas_revision_bindings WHERE(catalog_id,trade_id,revision,instrument_id)=('{catalog}','{trade}',1,'{binding}');"
        )
        == "1"
    )
    assert (
        query(
            f"SELECT amount::text FROM trading.gas_cash_settlements WHERE id='{accepted['settlementId']}';"
        )
        == "200"
    )
    assert (
        query(
            f"SELECT sum(amount)::text FROM trading.gas_cash_payments WHERE id IN('{accepted['toUsPaymentId']}','{accepted['byUsPaymentId']}');"
        )
        == "200"
    )

    tables = json.loads(
        query(
            "SELECT jsonb_agg(n.nspname||'.'||c.relname ORDER BY n.nspname,c.relname) FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace "
            "WHERE n.nspname IN('trading','settlement_data') AND c.relkind='r' AND EXISTS(SELECT 1 FROM pg_attribute a WHERE a.attrelid=c.oid AND a.attname='catalog_id' AND NOT a.attisdropped);"
        )
    )

    def facts():
        return query(
            "SELECT jsonb_object_agg(name,digest) FROM("
            + " UNION ALL ".join(
                f"SELECT '{table}'::text name,md5(coalesce(jsonb_agg(to_jsonb(t) ORDER BY to_jsonb(t)::text),'[]')::text) digest FROM {table} t WHERE catalog_id='{catalog}'"
                for table in tables
            )
            + ")s;"
        )

    migration = ROOT / "db/migrations/0445_gas_cashout_bindings.sql"
    signatures = [
        "security.gas_running_amendment_refusal(uuid,uuid,integer,uuid,timestamp with time zone,date)",
        "security.require_gas_cashout_binding(uuid,uuid,uuid)",
        "security.read_gas_valuation_balances(uuid,uuid,uuid)",
        "trading.require_gas_running_terms(uuid,uuid,integer,uuid,date)",
        "security.record_gas_cash_settlement(uuid,jsonb,timestamp with time zone)",
    ]

    def metadata():
        return query(
            "SELECT jsonb_agg(to_jsonb(p)-'prosrc' ORDER BY p.oid) FROM pg_proc p WHERE p.oid=ANY(ARRAY["
            + ",".join(f"'{signature}'::regprocedure::oid" for signature in signatures)
            + "]);"
        )

    def sequences():
        return query(
            "SELECT coalesce(jsonb_agg(to_jsonb(s) ORDER BY schemaname,sequencename),'[]') FROM pg_sequences s WHERE schemaname IN('trading','settlement_data');"
        )

    def table_authority():
        return query(
            "SELECT jsonb_agg(jsonb_build_array(oid,relowner,relacl,relrowsecurity,relforcerowsecurity) ORDER BY oid) FROM pg_class WHERE oid=ANY(ARRAY["
            + ",".join(f"'{table}'::regclass::oid" for table in tables)
            + "]);"
        )

    before, before_metadata, before_sequences, before_authority = (
        facts(),
        metadata(),
        sequences(),
        table_authority(),
    )
    for signature in signatures:
        change = f"DO $$DECLARE d text=pg_get_functiondef('{signature}'::regprocedure);BEGIN EXECUTE replace(d,'AS $function$','AS $function$ /* synthetic source drift */ ');END$$;"
        try:
            query(
                "BEGIN;" + change + migration_body(migration.read_text()) + "ROLLBACK;"
            )
        except RuntimeError as error:
            assert "gas_cashout_binding_upgrade: unexpected " + signature in str(
                error
            ), error
        else:
            raise AssertionError(
                "Cash-out upgrade accepted predecessor source drift: " + signature
            )
    constraint = query(
        "SELECT conname FROM pg_constraint WHERE conrelid='trading.gas_cash_settlements'::regclass AND contype='f' AND confrelid='trading.gas_trade_revisions'::regclass;"
    )
    assert constraint and '"' not in constraint
    try:
        query(
            f'BEGIN;ALTER TABLE trading.gas_cash_settlements DROP CONSTRAINT "{constraint}";'
            + migration_body(migration.read_text())
            + "ROLLBACK;"
        )
    except RuntimeError as error:
        assert "gas_cashout_binding_upgrade: unexpected settlement keys" in str(
            error
        ), error
    else:
        raise AssertionError(
            "Cash-out upgrade accepted a missing predecessor settlement foreign key"
        )
    query(
        "BEGIN;SET LOCAL search_path=security,trading,public;"
        + migration_body(migration.read_text())
        + "ROLLBACK;"
    )
    assert facts() == before
    query(migration.read_text())
    assert facts() == before, (
        "Upgrade changed preexisting facts, ownership or command outcomes"
    )
    assert metadata() == before_metadata, (
        "Upgrade changed function OIDs, ownership, privileges or execution metadata"
    )
    assert table_authority() == before_authority, (
        "Upgrade changed table ownership, privileges or row security"
    )
    assert sequences() == before_sequences, "Upgrade changed persistent sequence state"
    assert (
        query(
            "SELECT convalidated AND confrelid='trading.gas_revision_bindings'::regclass FROM pg_constraint WHERE conrelid='trading.gas_cash_settlements'::regclass AND conname='gas_cash_settlements_binding';"
        )
        == "t"
    )
    assert settle(legacy) == accepted, (
        "A pre-upgrade single-binding retry did not return its first outcome"
    )
    assert facts() == before, "Legacy retry created or revised financial facts"
    assert sequences() == before_sequences
    print(
        "PASS populated 0444 to 0445 preserves cash-out Side schedules, accepted directional payments, settlement and request receipt; new binding FK validates old data; exact legacy retry, helper metadata, privileges, sequence state and source drift guards hold",
        flush=True,
    )


if __name__ == "__main__":
    parser = argparse.ArgumentParser(add_help=False)
    parser.add_argument(
        "--dotnet", type=Path, default=os.environ.get("DOTNET", "dotnet")
    )
    args, remaining = parser.parse_known_args()
    main(
        checks=lambda query, manifest: checks(query, manifest, args.dotnet),
        fixture_factory=fixture,
        through_migration="0444",
        arguments=remaining,
    )
