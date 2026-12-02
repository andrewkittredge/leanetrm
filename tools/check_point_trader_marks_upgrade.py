"""Preserve genuine imported markets and valued agreements during publisher installation."""

from __future__ import annotations

import json
from collections.abc import Callable
from decimal import Decimal
from pathlib import Path
from typing import TYPE_CHECKING, Any
from uuid import uuid4

from tools.assistant_context import migration_body
from tools.check_fact_anchor_upgrade import run_checks as guard_checks
from tools.check_reference_editing import main
from tools.gas_park_loan_fixture import fixture
from tools.point_trader_mark_fixture import PointTraderMarkFixture
from tools.seed_fixture_market import load_fixture

if TYPE_CHECKING:
    from tools.gas_transport_financial_fixture import FinancialTransportFixture


def assert_native_value(f: FinancialTransportFixture, source: dict[str, Any]):
    """Asserts the native source keeps its 20 mark, 12.5 paid fee and currency.

    Args:
        f: Fixture whose query, catalog and reference ids resolve the mark.
        source: Native financial source read of the agreement.
    """
    # The historical migration qualifier reads its actual native contract.
    # Current managed valuation is exercised by check_point_trader_marks.
    assert source["unpricedReason"] is None
    terms, cash, mark = source["terms"], source["cash"], source["mark"]
    assert (
        terms["perspective"] == "customer"
        and terms["fixedFeeAmount"] == "12.5"
        and terms["feeDirection"] == "pay"
    )
    assert (
        cash["referenceCatalogId"] == f.reference
        and cash["referenceRevisionId"] == f.valuation_reference
        and cash["currency"] == "usd"
    )
    price = Decimal(
        f.query(
            f"SELECT value FROM market_data.observations WHERE(catalog_id,id)=('{f.catalog}','{mark['observationId']}');"
        )
    )
    assert (
        price == 20
        and Decimal(cash["amount"]) == Decimal("-12.5")
        and price + Decimal(cash["amount"]) == Decimal("7.5")
    )


def run():
    """Installs the publisher over fixture data and checks its facts survive.

    Raises:
        AssertionError: When the upgrade accepts an unexplained manual revision
            namespace collision.
    """
    prepared = {}
    root = Path(__file__).resolve().parents[1]

    def before(query: Callable[..., Any], migration: Path):
        if migration.name != "0355_point_trader_marks.sql":
            return
        guard_checks(
            query,
            migration,
            number="0355",
            guard="point_trader_mark_upgrade",
            signatures=(
                "market_data.guard_observation()",
                "security.record_market_event()",
            ),
        )
        reference, market, access, manifest = fixture(root)
        load_fixture(query, reference, market, access, manifest)
        f = PointTraderMarkFixture(query, manifest)
        query(
            "CREATE FUNCTION security.synthetic_point_trader_mark_neighbor() RETURNS integer LANGUAGE sql STABLE "
            "SET search_path=pg_catalog AS 'SELECT 7';REVOKE ALL ON FUNCTION security.synthetic_point_trader_mark_neighbor() FROM PUBLIC;"
            "GRANT EXECUTE ON FUNCTION security.synthetic_point_trader_mark_neighbor() TO openetrm_runtime;"
        )

        def decoy():
            return query(
                "SELECT jsonb_build_object('definition',pg_get_functiondef(oid),'owner',pg_get_userbyid(proowner),"
                "'acl',proacl,'configuration',proconfig)::text FROM pg_proc WHERE oid='security.synthetic_point_trader_mark_neighbor()'::regprocedure;"
            )

        decoy_before = decoy()
        book, capacity, version = f.new_capacity("synthetic_imported_market_owner")
        booking = {
            **f.booking(key="synthetic_imported_market_agreement"),
            "definitionRevisionId": f.imported_definition,
            "bookId": book,
            "entitlementId": capacity["entitlementId"],
            "capacityVersionId": version["versionId"],
        }
        booked = f.book_financial(booking)
        adopted = f.record_financial(
            {
                **f.mark(booked["tradeId"], booking["operationId"]),
                "marketDefinitionRevisionId": f.imported_definition,
                "observationId": f.imported_observation,
            }
        )
        context = f.market_context()
        retained = f.read_financial(booked["tradeId"], context=context)
        retained.pop("authorityUntil")
        assert_native_value(f, retained)
        tables = json.loads(
            query(
                "SELECT jsonb_agg(n.nspname||'.'||c.relname ORDER BY n.nspname,c.relname) "
                "FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace WHERE n.nspname IN('ref_data','market_data','trading','settlement_data') "
                "AND c.relkind='r' AND EXISTS(SELECT 1 FROM pg_attribute a WHERE a.attrelid=c.oid AND a.attname='catalog_id' AND NOT a.attisdropped);"
            )
        )

        # Migration 0361 gives every commodity an icon after this upgrade; the proof compares the columns that preceded it.
        def row(table: str):
            return (
                "to_jsonb(t)-'icon_code'"
                if table == "ref_data.commodities"
                else "to_jsonb(t)"
            )

        def digest():
            catalogs = ",".join(
                "'" + catalog + "'"
                for catalog in [f.catalog, f.reference, manifest["referenceCatalogId"]]
            )
            return query(
                "SELECT jsonb_object_agg(name,digest) FROM("
                + " UNION ALL ".join(
                    f"SELECT '{table}'::text name,md5(coalesce(jsonb_agg({row(table)} ORDER BY {row(table)}::text),'[]')::text) digest "
                    f"FROM {table} t WHERE t.catalog_id IN({catalogs})"
                    for table in tables
                )
                + ")s;"
            )

        old = digest()
        try:
            query(
                "BEGIN;INSERT INTO market_data.observations SELECT(jsonb_populate_record(NULL::market_data.observations,to_jsonb(o)||"
                f"jsonb_build_object('id','{uuid4()}','source_event_id','synthetic_reserved_collision','source_revision_id','manual_point_revision_v1:unexplained',"
                f"'received_at',clock_timestamp()))).* FROM market_data.observations o WHERE(catalog_id,id)=('{f.catalog}','{f.imported_observation}');"
                + migration_body(migration.read_text())
                + "ROLLBACK;"
            )
        except RuntimeError as error:
            assert (
                "point_trader_mark_upgrade: unexplained reserved revision namespace"
                in str(error)
            ), str(error)
        else:
            raise AssertionError(
                "An unexplained pre-existing manual namespace collision was accepted."
            )
        assert digest() == old
        prepared.update(
            f=f,
            manifest=manifest,
            digest=digest,
            old=old,
            context=context,
            retained=retained,
            booked=booked,
            adopted=adopted,
            decoy=decoy,
            decoy_before=decoy_before,
        )

    def loaded(_):
        return "", "", "", prepared["manifest"]

    def verify(query: Callable[..., Any], _):
        f = prepared["f"]
        assert prepared["decoy"]() == prepared["decoy_before"], (
            "Publisher installation changed an unrelated helper with a similar name."
        )
        assert prepared["digest"]() == prepared["old"], (
            "Publisher installation changed existing reference, market, financial, title or operating rows."
        )
        retained = f.read_financial(
            prepared["booked"]["tradeId"], context=prepared["context"]
        )
        retained.pop("authorityUntil")
        assert retained == prepared["retained"]
        assert (
            query("SELECT count(*) FROM market_data.point_trader_mark_commands;") == "0"
        )
        assert_native_value(f, retained)
        first = f.publish(f.command("20"))
        assert first["changed"] is True
        f.observation = first["observationId"]
        booking = f.booking(key="synthetic_first_published_market_agreement")
        booked = f.book_financial(booking)
        assert f.read_financial(booked["tradeId"])["mark"] is None
        f.record_financial(f.mark(booked["tradeId"], booking["operationId"]))
        source = f.read_financial(booked["tradeId"])
        assert_native_value(f, source)
        assert (
            f.read_financial(prepared["booked"]["tradeId"])["mark"]["id"]
            == prepared["adopted"]["markId"]
        )
        print(
            "PASS historical native publisher upgrade preserves imported/reference/financial facts, exact mark20/fee12.5 source and currency; first publication and separate agreement adoption execute afterward.",
            flush=True,
        )

    main(
        verify,
        before_migration=before,
        fixture_factory=loaded,
        through_migration="0355",
    )


if __name__ == "__main__":
    run()
