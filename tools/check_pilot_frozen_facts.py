"""Qualify exact frozen actual carry using only the caller's owned fixture."""

import json
from collections.abc import Callable
from datetime import UTC, datetime, timedelta
from typing import Any
from uuid import uuid4

from tools.close_session_fixture import sql_session


def run_checks(
    query: Callable[..., Any], manifest: dict[str, Any], choices: dict[str, Any]
):
    """Checks frozen actual carry and generated close admission and anchoring.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        manifest: Preview fixture manifest naming the catalog, revision, tenant and workspace.
        choices: Pilot close job catalog offering the policies, operation and schedule.
    """
    catalog, revision = manifest["catalogId"], manifest["revisionId"]

    def human_token():
        return query(
            f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context('https://preview.invalid','approver','human_interactive','{manifest['tenantId']}','{manifest['workspaceId']}',NULL,'preview_runtime',120);"
        )

    # The exact sealed publication schedule already exists; only observations
    # invented for this disposable check are added. No market definition changes.
    actual, preliminary = str(uuid4()), str(uuid4())
    query(f"""INSERT INTO market_data.observations
     SELECT catalog_id,'{actual}',revision_id,series_id,reference_catalog_id,reference_revision_id,source_code,
      'synthetic-frozen-carry-final','1','index_fixing','final',fixing_at,clock_timestamp(),3.5,NULL
     FROM market_data.index_fixing_observations WHERE catalog_id='{catalog}' AND revision_id='{revision}'
      AND index_code='test_price' AND observation_from='2021-01-01';
     INSERT INTO market_data.observations SELECT catalog_id,'{preliminary}',definition_revision_id,series_id,
      reference_catalog_id,reference_revision_id,source_code,'synthetic-frozen-carry-preliminary','1',role,'preliminary',
      observed_at,clock_timestamp(),3.6,NULL FROM market_data.observations WHERE catalog_id='{catalog}' AND id='{actual}';""")
    fixed = json.loads(
        query(
            f"SELECT jsonb_build_object('seriesId',series_id,'observationId',id,'inputUse','frozen') FROM market_data.observations WHERE catalog_id='{catalog}' AND id='{actual}';"
        )
    )
    native = json.loads(
        query(f"""SELECT jsonb_build_object('seriesId',o.series_id,'anchorObservationId',o.id,'moveTicks',0,'value',o.value::text,'contractId',k.id)
     FROM market_data.curve_members m JOIN market_data.contracts k ON(k.catalog_id,k.revision_id,k.id)=(m.catalog_id,m.revision_id,m.contract_id)
     JOIN market_data.curves c ON(c.catalog_id,c.revision_id,c.code)=(m.catalog_id,m.revision_id,m.curve_code)
     JOIN market_data.series s ON(s.catalog_id,s.revision_id,s.contract_id,s.quote_code)=(k.catalog_id,k.revision_id,k.id,c.quote_code)
     JOIN market_data.observations o ON(o.catalog_id,o.definition_revision_id,o.series_id)=(s.catalog_id,s.revision_id,s.id)
     WHERE m.catalog_id='{catalog}' AND m.revision_id='{revision}' AND m.curve_code='future'
      AND k.delivery_from='2021-02-01' AND o.observed_at='2020-12-18T16:00:00Z';""")
    )
    members = [
        {"curve": "future", "contractId": native.pop("contractId"), "ordinal": 0}
    ]
    pins = [
        {
            "seriesId": native["seriesId"],
            "observationId": native["anchorObservationId"],
            "inputUse": "variable",
        },
        fixed,
    ]
    sql_session(
        query,
        manifest,
        "test_pilot_morning",
        "test_utc_every_day",
        "08:00",
        ["future"],
        ["approver", "pilot_fixture_worker"],
    )

    def register(
        candidate: list[dict[str, str]],
        expected: str | None = None,
        day: str = "2021-01-01",
        name: str = "Synthetic exact frozen facts",
    ):
        token = human_token()
        registered_pins = [
            {**pin, "definitionRevisionId": revision} for pin in candidate
        ]
        registered_members = [
            {**member, "definitionRevisionId": revision, "scope": "root"}
            for member in members
        ]
        invocation = f"security.register_market_close('{catalog}','{revision}','{uuid4()}','{name}','test_pilot_morning','{day}','{day}T08:00:00Z','{json.dumps(registered_pins)}'::jsonb,'{json.dumps(registered_members)}'::jsonb)"
        if expected:
            statement = f"DO $$BEGIN PERFORM {invocation};RAISE EXCEPTION 'Unqualified actual was registered';EXCEPTION WHEN SQLSTATE 'P0001' THEN IF SQLERRM<>'{expected}' THEN RAISE;END IF;END$$;"
        else:
            statement = f"SELECT {invocation};"
        result = query(
            f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{token}');{statement}{'ROLLBACK' if expected else 'COMMIT'};"
        )
        return result.splitlines()[-1] if not expected else None

    register([pins[0], {**fixed, "inputUse": "variable"}], "pilot_close_inputs")
    register([pins[0], {**fixed, "observationId": preliminary}], "pilot_close_inputs")
    anchor = register(pins)
    now = datetime.now(UTC)
    definition = {
        "session": "test_pilot_morning",
        "priorCloseId": anchor,
        "bookIds": [
            query(
                f"SELECT id FROM trading.books WHERE catalog_id='{catalog}' ORDER BY id LIMIT 1"
            )
        ],
        "curveCodes": ["future"],
        "sourceCode": "fixture",
        "seed": 17,
        "leafMoves": [{"curve": "future", "maxTicks": 7}],
        **{key: values[0]["value"] for key, values in choices["policies"].items()},
        "valuationPolicy": choices["valuationPolicyChoices"][0]["policy"],
    }
    schedule = {
        "requestId": str(uuid4()),
        "name": "Synthetic frozen carry qualification",
        "operation": choices["operation"],
        "dueAt": (now + timedelta(minutes=10)).isoformat(),
        "expiresAt": (now + timedelta(hours=1)).isoformat(),
        "intervalSeconds": None,
        **choices["schedulePolicy"],
        "timeoutSeconds": 120,
        "maximumAttempts": 1,
        "profileId": None,
        "profileVersion": None,
    }
    token = human_token()
    created = json.loads(
        query(
            f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{token}');SELECT automation.create_pilot_close_job('{json.dumps(schedule)}'::jsonb,'{json.dumps(definition)}'::jsonb);COMMIT;"
        ).splitlines()[-1]
    )
    due = "2021-01-02T08:00:00Z"
    query(f"UPDATE automation.jobs SET next_due_at='{due}' WHERE id='{created['id']}';")
    claim = json.loads(
        query(
            f"SET SESSION AUTHORIZATION pilot_fixture_scheduler;SELECT automation.claim_next('{uuid4()}',120,true);"
        )
    )
    assert claim["jobId"] == created["id"], (
        "The frozen qualifier claimed an unrelated occurrence"
    )

    def service_token():
        return query(
            f"SET SESSION AUTHORIZATION pilot_fixture_scheduler;SELECT automation.issue_pilot_context('{claim['id']}',{claim['fence']},'{claim['workerId']}');"
        )

    def publish(
        carried: list[Any],
        marks: list[dict[str, int | str]] | None = None,
        expected: str | None = None,
        context: str | None = None,
    ):
        values = [marks if marks is not None else [native], carried, members]
        args = ",".join(
            "'" + json.dumps(value).replace("'", "''") + "'::jsonb" for value in values
        )
        statement = f"PERFORM automation.publish_pilot_close({args});"
        if expected:
            statement = f"BEGIN {statement} RAISE EXCEPTION 'Invalid frozen payload was published';EXCEPTION WHEN SQLSTATE 'P0001' THEN IF SQLERRM<>'{expected}' THEN RAISE;END IF;END;"
        else:
            statement += f"""IF NOT EXISTS(SELECT 1 FROM market_data.market_close_pins WHERE catalog_id='{catalog}' AND close_id='{claim["id"]}' AND observation_id='{actual}' AND input_use='frozen')
             OR EXISTS(SELECT 1 FROM market_data.observations WHERE catalog_id='{catalog}' AND role='index_fixing' AND source_event_id LIKE 'pilot:%')
             OR NOT EXISTS(SELECT 1 FROM market_data.market_closes WHERE id='{claim["id"]}' AND(session_code,business_date,at)=('test_pilot_morning','2021-01-02','{due}'))
             THEN RAISE EXCEPTION 'Exact actual identity was replaced or generated';END IF;"""
        selected = (
            f"security.resolve_operation_context('{catalog}','2021-01-02',NULL)"
            if context == "current"
            else f"'{context}'::uuid"
            if context
            else "(automation.occurrence_read_inputs()).id"
        )
        query(f"""SET SESSION AUTHORIZATION pilot_fixture_runtime;BEGIN;SELECT security.use_context('{service_token()}');
         SELECT security.use_market_context('{catalog}',{selected});
         SELECT security.use_trading_context('{catalog}','{due}');DO $$BEGIN {statement} END$$;ROLLBACK;""")

    publish([fixed], expected="occurrence_inputs_required", context="current")
    query(
        f"SET SESSION AUTHORIZATION pilot_fixture_runtime;BEGIN;SELECT security.use_context('{service_token()}');SELECT automation.admit_occurrence_inputs();COMMIT;"
    )
    original_inputs = query(
        f"SELECT input_catalog_id::text||'|'||input_business_on::text||'|'||input_known_at::text||'|'||input_system_id||'|'||input_timeline FROM automation.runs WHERE id='{claim['id']}';"
    )
    publish([fixed], expected="occurrence_inputs_conflict", context="current")
    publish([fixed])
    publish([], expected="pilot_close_inputs")
    publish([{**fixed, "inputUse": "variable"}], expected="pilot_close_inputs")
    publish([{**fixed, "observationId": preliminary}], expected="pilot_close_inputs")
    publish(
        [fixed],
        [
            native,
            {
                "seriesId": fixed["seriesId"],
                "anchorObservationId": actual,
                "moveTicks": 0,
                "value": "3.5",
            },
        ],
        "pilot_close_inputs",
    )
    # D334: automation never replaces a recorded close for its session day, and never follows a replaced anchor.
    register(pins, day="2021-01-02")
    publish([fixed], expected="close_exists")
    preflight_context = query(
        f"SET SESSION AUTHORIZATION pilot_fixture_runtime;BEGIN;SELECT security.use_context('{service_token()}');"
        "SELECT (automation.occurrence_read_inputs()).id;COMMIT;"
    ).splitlines()[-1]
    assert register(pins, name="Synthetic revised anchor") != anchor
    publish([fixed], expected="close_replaced", context=preflight_context)
    publish([fixed], expected="close_replaced")
    assert (
        query(
            f"SELECT input_catalog_id::text||'|'||input_business_on::text||'|'||input_known_at::text||'|'||input_system_id||'|'||input_timeline FROM automation.runs WHERE id='{claim['id']}';"
        )
        == original_inputs
    )
    print(
        "PASS generated close publication requires first admission and refuses a later preflight cutoff",
        flush=True,
    )
    query(
        f"SET SESSION AUTHORIZATION pilot_fixture_scheduler;SELECT automation.finish_run('{claim['id']}',{claim['fence']},'{claim['workerId']}',false,'synthetic_qualification',NULL);"
    )
    assert (
        query(
            f"SELECT count(*) FROM market_data.market_closes WHERE run_id='{claim['id']}';"
        )
        == "0"
    )
    print(
        "PASS frozen actual carry: final exact index fact retained, variable/preliminary/missing/substituted/generated actuals rejected, no durable generated writes",
        flush=True,
    )
    # A replaced close is not offered for new work, so no job is admitted on it as an anchor.
    retry = {**schedule, "requestId": str(uuid4()), "name": "Synthetic replaced anchor"}
    refused = query(f"""SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{human_token()}');
     DO $$BEGIN PERFORM automation.create_pilot_close_job('{json.dumps(retry)}'::jsonb,'{json.dumps(definition)}'::jsonb);RAISE EXCEPTION 'accepted';
     EXCEPTION WHEN SQLSTATE 'P0001' THEN PERFORM set_config('openetrm.check_refusal',SQLERRM,false);END$$;SELECT current_setting('openetrm.check_refusal');ROLLBACK;""").splitlines()[
        -1
    ]
    assert refused == "close_replaced", refused
    print(
        "PASS generated closes join their anchor session at its cutoff, never replace a recorded close and never follow a replaced anchor",
        flush=True,
    )
