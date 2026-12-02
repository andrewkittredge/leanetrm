"""Versioned broker commission schedule rows (D494): authority, idempotent saves, revisions, overlap and refused terms."""

from __future__ import annotations

from collections.abc import Callable
from typing import Any
from uuid import UUID, uuid4

from tools.preview_client import PreviewClient


def run_checks(
    url: str,
    query: Callable[[str], Any],
    manifest: dict[str, Any],
    client: PreviewClient | None = None,
):
    """Checks schedule authority, idempotent saves, revisions, overlap and refusals.

    Args:
        url: Base URL of the preview application.
        query: Runs SQL on the owned preview database and returns its output.
        manifest: Preview manifest with the synthetic catalog id.
        client: Signed-in client to reuse; a new one is opened on `url` if omitted.
    """
    passed = 0

    def check(name: str, condition: bool):
        nonlocal passed
        assert condition, name
        passed += 1
        print("PASS commission schedule: " + name, flush=True)

    # The contracts officer's permission, granted to the editor profile in this owned fixture only.
    for permission in ("ManageAgreements", "ReadTrades"):
        query(
            f"INSERT INTO security.role_permissions SELECT id,'{permission}' FROM security.roles WHERE code='market_data_editor' ON CONFLICT DO NOTHING;"
        )
    c = client or PreviewClient(url)
    c.bootstrap()
    c.call("profile", {"profile": "trader"})
    frame = next(
        f for f in c.call("workspace")["frames"] if f["at"].startswith("2020-12-18")
    )
    c.call("profile", {"profile": "trader"})
    read = lambda: c.call(
        "commissions/schedule",
        {
            "context": {
                "snapshotId": frame["id"],
                "convention": "contract_lot_execution_pnl_v2",
                "knowledgeMode": "current",
            }
        },
    )
    check("a trader reads the schedule but cannot edit it", read()["canEdit"] is False)
    c.call("profile", {"profile": "editor"})
    directory = read()
    check("the contracts officer may edit", directory["canEdit"] is True)
    broker, other = [
        next(b for b in directory["brokers"] if b["code"] == code)
        for code in ("party_2", "party_1")
    ]
    product = next(
        p
        for p in directory["products"]
        if p["product"] == "futures" and p["quoteCurrency"]
    )
    currency = product["quoteCurrency"]
    # The standard fixture has one currency; a second one, where a fixture has it, exercises the per-notional currency rule.
    others = [x["code"] for x in directory["currencies"] if x["code"] != currency]

    def row(**changes):
        terms = {
            "rowId": None,
            "expectedRevision": 0,
            "kind": "clearing_commission",
            "brokerId": broker["id"],
            "brokerRevision": broker["revision"],
            "product": "futures",
            "productCode": product["code"],
            "validFrom": "2020-01-01",
            "validTo": None,
            "status": "active",
            "basis": "per_lot_per_side_v1",
            "rate": "1.25",
            "currencyCode": currency,
            "decimalPlaces": 2,
            "rounding": "currency_minor_units_to_even_v1",
            "dueRule": "next_month_day_utc_v1",
            "dueParameter": 15,
        }
        return {**terms, **changes}

    def save(terms: dict[str, Any], operation: UUID | None = None, expected: int = 200):
        return c.call(
            "commissions/schedule/save",
            {"operationId": str(operation or uuid4()), "row": terms},
            expected=expected,
        )

    c.call("profile", {"profile": "trader"})
    check("a trader cannot save a row", save(row(), expected=403) is not None)
    c.call("profile", {"profile": "editor"})

    operation = uuid4()
    first = save(row(), operation)
    check("a new row is revision one", first["revision"] == 1)
    check("a retried save returns its first outcome", save(row(), operation) == first)
    check("saving the same terms again records nothing new", save(row()) == first)
    check(
        "a rate written at another scale is the same fact",
        save(row(rate="1.250")) == first,
    )
    check(
        "the same request identity with different terms conflicts",
        save(row(rate="2"), operation, expected=409)["code"]
        == "commission_request_conflict",
    )
    check(
        "an overlapping row for the same broker, kind and product is refused",
        save(row(validFrom="2020-06-01", rate="2"), expected=422)["code"]
        == "commission_overlap",
    )
    execution = save(
        row(
            kind="execution_commission",
            brokerId=other["id"],
            brokerRevision=other["revision"],
            basis="flat_per_execution_v1",
            rate="5",
        )
    )
    check("another kind and broker is a separate row", execution["id"] != first["id"])

    revised = save(
        row(rowId=first["id"], expectedRevision=1, rate="1.5", validTo="2021-01-01")
    )
    check(
        "a revision keeps the row and advances its revision",
        revised == {"id": first["id"], "revision": 2},
    )
    check(
        "a stale revision is refused",
        save(row(rowId=first["id"], expectedRevision=1, rate="1.75"), expected=409)[
            "code"
        ]
        == "commission_stale",
    )
    check(
        "a row may not change its broker, kind or product",
        save(
            row(rowId=first["id"], expectedRevision=2, kind="execution_commission"),
            expected=422,
        )["code"]
        == "commission_terms",
    )
    later = save(
        row(
            validFrom="2021-01-01",
            rate="1.6",
            dueRule="trade_date_utc_v1",
            dueParameter=None,
        )
    )
    check(
        "a row starting where the revised one ends does not overlap",
        later["revision"] == 1 and later["id"] != first["id"],
    )
    withdrawn = save(
        row(
            rowId=later["id"],
            expectedRevision=1,
            validFrom="2021-01-01",
            rate="1.6",
            dueRule="trade_date_utc_v1",
            dueParameter=None,
            status="withdrawn",
        )
    )
    replacement = save(row(validFrom="2021-03-01", rate="1.7"))
    check(
        "a withdrawn row covers nothing, so a replacement may overlap it",
        withdrawn["revision"] == 2 and replacement["revision"] == 1,
    )

    for name, terms in [
        ("a negative rate", row(rate="-0.01")),
        ("more than twelve decimal places", row(decimalPlaces=13)),
        ("day twenty-nine of the next month", row(dueParameter=29)),
        ("an unsupported kind", row(kind="exchange_fee")),
        ("an end before the start", row(validTo="2019-12-31")),
        ("a due parameter on the trade date rule", row(dueRule="trade_date_utc_v1")),
        (
            "a currency outside the reference data",
            row(validFrom="2030-01-01", currencyCode="synthetic_absent"),
        ),
        (
            "per notional on an option product",
            row(product="futures_option", basis="per_notional_v1", rate="0.0001"),
        ),
    ]:
        check(
            f"{name} is refused",
            save(terms, expected=422)["code"] == "commission_terms",
        )
    if others:
        check(
            "per notional in another currency is refused",
            save(
                row(
                    validFrom="2030-01-01",
                    basis="per_notional_v1",
                    rate="0.0001",
                    currencyCode=others[0],
                ),
                expected=422,
            )["code"]
            == "commission_terms",
        )
    notional = save(
        row(
            kind="execution_commission",
            validFrom="2030-01-01",
            basis="per_notional_v1",
            rate="0.0001",
        )
    )
    check(
        "per notional in the product's quote currency is accepted",
        notional["revision"] == 1,
    )

    rows = read()["rows"]
    history = sorted(
        (r["revision"], r["rate"], r["validTo"]) for r in rows if r["id"] == first["id"]
    )
    check(
        "the directory lists every revision of a row with its terms",
        history == [(1, "1.25", None), (2, "1.5", "2021-01-01")],
    )
    check(
        "each listed revision names its broker version and recording time",
        all(
            r["broker"]
            == {
                "id": broker["id"],
                "revision": broker["revision"],
                "code": broker["code"],
                "name": broker["name"],
            }
            and r["recordedAt"]
            for r in rows
            if r["id"] == first["id"]
        ),
    )
    check(
        "schedule rows are immutable",
        query(f"""BEGIN;DO $$BEGIN UPDATE trading.execution_commission_rows SET rate=0 WHERE catalog_id='{manifest["catalogId"]}';
RAISE EXCEPTION 'expected immutable';EXCEPTION WHEN OTHERS THEN IF SQLERRM='expected immutable' THEN RAISE; END IF;END$$;ROLLBACK;""")
        is not None,
    )
    print(f"PASS commission schedule: {passed} checks", flush=True)
