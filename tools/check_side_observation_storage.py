"""Exact foreign keys, raw admission and current-only Side observation writes."""

import json
from collections.abc import Callable
from copy import deepcopy
from typing import Any
from uuid import uuid4

from tools.synthetic_schedule_stage import copy_stage


def run_checks(
    query: Callable[..., Any],
    manifest: dict[str, Any],
    observed: dict[str, Any],
    weighted: dict[str, Any],
    paired: dict[str, Any],
):
    """Checks Side observation keys, quantities, RLS and immutable records.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        manifest: Preview manifest of the catalog, tenant, workspace and
            reference revision.
        observed: Fixed/floating swap booking whose floating Side has an
            observation schedule.
        weighted: Swap booking whose floating observations are quantity-weighted.
        paired: Floating/floating composition of the two floating Sides.
    """
    catalog = manifest["catalogId"]
    reference = manifest["referenceCatalogId"]
    revision = manifest["referenceRevisionId"]

    def reject(statement: str, state: str, message: str | None = None):
        guard = (
            "NULL;"
            if message is None
            else f"IF SQLERRM<>'{message}' THEN RAISE;END IF;"
        )
        return f"DO $$BEGIN {statement} RAISE EXCEPTION 'Expected raw rejection'; EXCEPTION WHEN SQLSTATE '{state}' THEN {guard}END$$;"

    def literal(value: bool | str):
        return "'" + str(value).replace("'", "''") + "'"

    stages = []

    def write(
        body: dict[str, Any],
        fixed,
        first: dict[str, str] | None,
        floating: dict[str, str],
        coefficient: str,
    ):
        parties = {
            key: body[key]
            for key in (
                "legalEntityId",
                "legalEntityRevision",
                "counterpartyId",
                "counterpartyRevision",
            )
        }
        encode = lambda value: None if value is None else json.dumps(value)
        operation = str(uuid4())
        stages.append(copy_stage(catalog, body["operationId"], operation))
        arguments = [
            catalog,
            operation,
            None,
            None,
            body["bookId"],
            body["definitionRevisionId"],
            reference,
            revision,
            body["commodity"],
            encode(fixed),
            encode(first),
            encode(floating),
            body["quantity"],
            coefficient,
            False,
            "2020-12-18T16:00:00Z",
            "2020-12-18T16:00:00Z",
            "Initial booking",
            body["convention"],
            None,
            json.dumps(parties),
            "{}",
        ]
        return (
            "PERFORM security.save_composed_swap("
            + ",".join(
                "NULL"
                if value is None
                else "false"
                if value is False
                else literal(value)
                for value in arguments
            )
            + ");"
        )

    def command(body: dict[str, Any]):
        return write(body, body["fixed"], None, body["floating"], "-1")

    def runtime(statement: str):
        token = query(
            "SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
            f"'https://preview.invalid','trader','human_interactive','{manifest['tenantId']}','{manifest['workspaceId']}',NULL,'preview_runtime',60);"
        )
        stage = "".join(stages)
        stages.clear()
        return f"BEGIN;{stage}SET LOCAL SESSION AUTHORIZATION preview_runtime;SELECT security.use_context('{token}');{statement}ROLLBACK;"

    def composed(first: dict[str, str], second: dict[str, str]):
        return write(paired, None, first, second, "1")

    before = query("SELECT count(*) FROM trading.publications;")
    bad = deepcopy(observed)
    bad["floating"]["calendarPolicy"]["observation"]["calendar"] = None
    query(runtime(reject(command(bad), "P0001", "side_calendar_policy")))
    bad = deepcopy(weighted)
    bad["floating"]["observationSchedule"]["quantities"][0]["quantity"]["value"] = "0"
    query(runtime(reject(command(bad), "P0001", "swap_averaging")))
    bad = deepcopy(observed)
    bad["floating"]["curve"] = "base_forward"
    bad["definitionRevisionId"] = manifest["revisionId"]
    query(runtime(reject(command(bad), "P0001", "swap_projection")))
    first = {**weighted["floating"], "spread": "0"}
    second = {**observed["floating"], "spread": "0"}
    bad = deepcopy(first)
    bad["observationSchedule"]["quantities"][0]["quantity"]["value"] = "0"
    query(runtime(reject(composed(bad, second), "P0001", "swap_averaging")))
    bad = deepcopy(second)
    bad["calendarPolicy"]["observation"]["calendar"] = None
    query(runtime(reject(composed(first, bad), "P0001", "side_calendar_policy")))
    assert query("SELECT count(*) FROM trading.publications;") == before
    assert (
        query(
            runtime(
                "SELECT NOT EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace WHERE n.nspname='security' AND p.proname IN('save_projected_swap_core','save_observation_swap_with_parties'));"
            )
        )
        == "t"
    )
    assert (
        query(
            runtime(
                "SELECT count(*)=4 AND bool_and(NOT has_function_privilege(current_user,p.oid,'EXECUTE')) FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace WHERE n.nspname='security' AND p.proname IN('swap_observation_rows','swap_observation_sampling','retain_floating_swap_side','retained_swap_fixing_evidence');"
            )
        )
        == "t"
    )
    query(
        runtime(
            reject(
                "PERFORM security.swap_observation_rows(NULL::uuid,NULL::uuid,NULL::uuid,NULL::uuid,NULL::text,NULL::text,NULL::date,NULL::date,NULL::text,NULL::jsonb);",
                "42501",
            )
        )
    )
    print(
        "PASS observation storage: fixed/floating and both floating slots enforce positive quantities, exact source cadence, required calendars and private helpers",
        flush=True,
    )

    def clone(table: str, overrides: dict[str, Any], predicate: str):
        replacement = json.dumps(overrides).replace("'", "''")
        return f"INSERT INTO trading.{table} SELECT(jsonb_populate_record(NULL::trading.{table},to_jsonb(s)||'{replacement}'::jsonb)).* FROM trading.{table} s WHERE {predicate} LIMIT 1;"

    schedule = query(
        "SELECT id FROM trading.swap_observation_schedules WHERE averaging='quantity_weighted' LIMIT 1;"
    )

    def header(change: dict[str, str]):
        values = {
            "id": str(uuid4()),
            "identity_hash": "\\x" + uuid4().hex + uuid4().hex,
            **change,
        }
        return clone(
            "swap_observation_schedules", values, "averaging='quantity_weighted'"
        )

    for change in [
        {"reference_revision_id": str(uuid4())},
        {
            "averaging": "observation_arithmetic",
            "calendar_code": "missing_calendar",
            "calendar_catalog_id": reference,
            "calendar_revision_id": revision,
        },
    ]:
        query("BEGIN;" + reject(header(change), "23503") + "ROLLBACK;")
    other = query(
        f"SELECT code FROM ref_data.quantity_specifications WHERE catalog_id='{reference}' AND revision_id='{revision}' AND code<>(SELECT quantity_code FROM trading.swap_observation_quantities LIMIT 1) ORDER BY code LIMIT 1;"
    )
    for change, state in [
        ({"contract_id": str(uuid4())}, "23503"),
        ({"quantity_code": other}, "23503"),
        ({"amount": "0"}, "23514"),
    ]:
        spare = str(uuid4())
        values = {"schedule_id": spare, "ordinal": 100, **change}
        query(
            "BEGIN;"
            + header({"id": spare})
            + reject(
                clone(
                    "swap_observation_quantities", values, f"schedule_id='{schedule}'"
                ),
                state,
            )
            + "ROLLBACK;"
        )
    # Isolate the exact Side FK from the earlier canonical identity trigger.
    # USER triggers are disabled only inside this rolled-back owner fixture.
    query(
        "BEGIN;ALTER TABLE trading.swap_floating_sides DISABLE TRIGGER USER;"
        + reject(
            clone(
                "swap_floating_sides",
                {
                    "id": str(uuid4()),
                    "identity_hash": "\\x" + uuid4().hex + uuid4().hex,
                    "observation_schedule_id": schedule,
                },
                "averaging='observation_arithmetic'",
            ),
            "23503",
        )
        + "ROLLBACK;"
    )
    for table in ("swap_observation_schedules", "swap_observation_quantities"):
        assert (
            query(
                f"SELECT relrowsecurity AND relforcerowsecurity FROM pg_class WHERE oid='trading.{table}'::regclass;"
            )
            == "t"
        )
        assert (
            query(
                f"SET SESSION AUTHORIZATION preview_runtime;SELECT count(*) FROM trading.{table};"
            )
            == "0"
        )
        query(
            runtime(
                reject(
                    f"INSERT INTO trading.{table} SELECT * FROM trading.{table} WHERE false;",
                    "42501",
                )
            )
        )
        query(
            "BEGIN;"
            + reject(f"UPDATE trading.{table} SET catalog_id=catalog_id;", "55000")
            + "ROLLBACK;"
        )
    print(
        "PASS observation storage: exact source/calendar/quantity/Side foreign keys, positive amounts, forced temporal RLS and immutable records",
        flush=True,
    )
