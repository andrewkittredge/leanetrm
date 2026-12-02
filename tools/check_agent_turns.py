"""Turns in the database (docs/ai-assistant.md §5.1, §7.1–§7.6, §8).

An ask in the person's own context, admission, the owned input record, the worker's writes under the turn's token, a
turn's calls, their retries and its tool steps, the source set and its rechecks, earlier turns' inclusion, cancellation
and the sources that request it, recovery at a worker start, the owner's reads and the Providers directory's tests; in
SQL, playing the asking request and the worker; owned synthetic preview only.
"""

from __future__ import annotations

import base64
import hashlib
import json
import re
import secrets
import subprocess
import tempfile
import threading
import time
from collections.abc import Callable
from pathlib import Path
from typing import Any
from uuid import UUID, uuid4

from tools.assistant_context import (
    ISSUER,
    WINDOW,
    Contexts,
    check_guard,
    expect,
    holding,
    migration_body,
    refused,
    waiting,
)
from tools.assistant_fixture import AGENTS, MODELS, Fixture
from tools.check_model_versions import command as model_command
from tools.check_provider_tests import Worker, bytea, usage
from tools.preview_client import PreviewClient

ROOT = Path(__file__).resolve().parents[1]
GRANTS = "assistant/grants"
EFFECTIVE = "2020-12-18"
REPORT = {"page": "curves", "selection": {"curve": "test_curve"}}
# A step refusing a request before any read, as record_tool_step's arguments after the token.
DECLINED = (
    "'read_current_page'",
    "NULL",
    "'{}'::jsonb",
    "'page_not_supported'",
    "NULL",
    "NULL",
    "NULL",
)
# Usage by dimension for close_turn_call: nothing sent bills nothing; unknown once anything was sent.
NOTHING, UNKNOWN = ("nb",) * 5, (None,) * 5
# Every row an ask or a worker write touches.
RECORDS = (
    "SELECT md5(string_agg(value,E'\\n' ORDER BY value)) FROM("
    "SELECT row_to_json(k)::text value FROM assistant.conversations k UNION ALL "
    "SELECT row_to_json(t)::text FROM assistant.turns t UNION ALL "
    "SELECT row_to_json(e)::text FROM assistant.turn_events e UNION ALL "
    "SELECT row_to_json(c)::text FROM assistant.model_calls c WHERE c.turn_id IS NOT NULL UNION ALL "
    "SELECT row_to_json(o)::text FROM assistant.model_call_outcomes o JOIN assistant.model_calls c ON c.id=o.call_id WHERE c.turn_id IS NOT NULL UNION ALL "
    "SELECT row_to_json(s)::text FROM assistant.tool_steps s UNION ALL SELECT row_to_json(a)::text FROM assistant.tool_read_access a)s;"
)
HELPERS = (
    "security.has_permission(text)",
    "security.principal_has_permission(uuid,uuid,uuid,text,timestamp with time zone)",
    "security.capture_date_context(uuid,date,timestamp with time zone)",
    "security.market_access(uuid,text)",
    "assistant.actor()",
    "assistant.is_instructions(text)",
    "assistant.is_display_name(text)",
    "assistant.grant_actor(boolean)",
    "assistant.may_use(security.request_contexts,assistant.agents,integer)",
    "assistant.version_permissions(uuid,integer)",
    "assistant.covering_grant(security.request_contexts,uuid,integer)",
    "assistant.model_qualified(uuid)",
    "assistant.provider_qualified(uuid)",
    "assistant.current_attestation(uuid)",
    "assistant.current_model_version(uuid)",
    "assistant.price_in_force(uuid,timestamp with time zone)",
    "assistant.holds_worker_lock(integer)",
    "assistant.token_cost_v1(assistant.price_revisions,bigint,bigint,bigint,bigint)",
    "assistant.check_model_call()",
    "assistant.check_model_call_outcome()",
    "assistant.provider_state(uuid)",
    "assistant.test_state(uuid)",
    "assistant.close_test(uuid,bytea,text,text,text,bigint,text,bigint,text,bigint,text,bigint,text,bigint,text)",
    "assistant.start_worker()",
    "assistant.provider_directory()",
)


def check_upgrade(query: Callable[[str], Any], migration: str):
    """Before 0069 applies: it refuses a changed helper or replaced definition, or one whose privileges differ.

    Args:
        query: Runs SQL as the preview database owner and returns its output.
        migration: Text of migration 0069, run inside rolled-back transactions.
    """
    check_guard(
        query,
        migration,
        "0069",
        "agent_turns",
        (
            *(
                (f"ALTER FUNCTION {helper} SET work_mem='64kB';", helper)
                for helper in HELPERS
            ),
            (
                "GRANT EXECUTE ON FUNCTION assistant.may_use(security.request_contexts,assistant.agents,integer) TO openetrm_runtime;",
                "assistant.may_use(security.request_contexts,assistant.agents,integer)",
            ),
            (
                "REVOKE EXECUTE ON FUNCTION assistant.start_worker() FROM openetrm_runtime;",
                "assistant.start_worker()",
            ),
        ),
    )


ASK = (
    "assistant.ask_turn(uuid,text,uuid,uuid,integer,text,jsonb,uuid,text,uuid,uuid,text,text,timestamp with time zone,text,bigint,text,"
    "integer,integer,integer)"
)
ASK_HELPERS = (
    "assistant.grant_actor(boolean)",
    "assistant.is_instructions(text)",
    "assistant.is_display_name(text)",
    "assistant.holds_worker_lock(integer)",
    "assistant.turn_state(assistant.turns)",
    "assistant.turn_event(assistant.turns,text,jsonb)",
    "assistant.end_turn_as(assistant.turns,text,text)",
    "assistant.ask_authority(security.request_contexts,assistant.agents,integer)",
    "assistant.call_blocker(uuid,integer,timestamp with time zone)",
)


def check_admitted_upgrade(query: Callable[[str], Any], migration: str):
    """Before 0071 applies: it refuses a changed ask or helper the ask relies on, or one whose privileges differ.

    Args:
        query: Runs SQL as the preview database owner and returns its output.
        migration: Text of migration 0071, run inside rolled-back transactions.
    """
    check_guard(
        query,
        migration,
        "0071",
        "admitted_asks",
        (
            *(
                (f"ALTER FUNCTION {helper} SET work_mem='64kB';", helper)
                for helper in (*ASK_HELPERS, ASK)
            ),
            (
                "GRANT EXECUTE ON FUNCTION assistant.turn_state(assistant.turns) TO openetrm_runtime;",
                "assistant.turn_state(assistant.turns)",
            ),
            (f"REVOKE EXECUTE ON FUNCTION {ASK} FROM openetrm_runtime;", ASK),
        ),
    )


CONVERSATION = "assistant.conversation(text,uuid,bigint)"
STEP_HELPERS = (
    *ASK_HELPERS,
    ASK,
    "security.has_permission(text)",
    "security.has_pre_pilot_permission(text)",
    "security.principal_has_permission(uuid,uuid,uuid,text,timestamp with time zone)",
    "security.market_access(uuid,text)",
    "security.reference_access(uuid,text)",
    "security.trading_access(uuid,text)",
    "security.capture_date_context(uuid,date,timestamp with time zone)",
    "assistant.are_agent_tools(text[])",
    "assistant.price_in_force(uuid,timestamp with time zone)",
    "assistant.current_attestation(uuid)",
    "assistant.token_cost_v1(assistant.price_revisions,bigint,bigint,bigint,bigint)",
    "assistant.request_cancel(uuid,text)",
    "assistant.unclosed_call(uuid)",
    "assistant.turn_authorized(assistant.turns)",
    "assistant.fenced_turn(uuid,bytea)",
    "assistant.pin_turn(uuid,bytea,date,jsonb,integer)",
    "assistant.start_turn(uuid,bytea)",
    "assistant.open_turn_call(uuid,bytea)",
    "assistant.close_turn_call(uuid,bytea,text,text,text,bigint,text,bigint,text,bigint,text,bigint,text,bigint,text)",
    "assistant.append_turn_text(uuid,bytea,text)",
    "assistant.end_turn(uuid,bytea,text,text)",
    "assistant.stop_turn(text,uuid)",
    "assistant.conversations(text)",
    CONVERSATION,
    "assistant.unfinished_turn(text)",
    "market_data.guard_knowledge_receipt()",
    "assistant.check_model_call_outcome()",
    "assistant.close_test(uuid,bytea,text,text,text,bigint,text,bigint,text,bigint,text,bigint,text,bigint,text)",
)


def check_steps_upgrade(query: Callable[[str], Any], migration: str):
    """Before 0072 applies: it refuses a changed helper or definition for the tool steps.

    The helper is one the tool steps rely on and the definition one they replace; one whose privileges differ is refused
    too.

    Args:
        query: Runs SQL as the preview database owner and returns its output.
        migration: Text of migration 0072, run inside rolled-back transactions.
    """
    check_guard(
        query,
        migration,
        "0072",
        "tool_steps",
        (
            *(
                (f"ALTER FUNCTION {helper} SET work_mem='64kB';", helper)
                for helper in STEP_HELPERS
            ),
            (
                "GRANT EXECUTE ON FUNCTION assistant.fenced_turn(uuid,bytea) TO openetrm_runtime;",
                "assistant.fenced_turn(uuid,bytea)",
            ),
            (
                f"REVOKE EXECUTE ON FUNCTION {CONVERSATION} FROM openetrm_runtime;",
                CONVERSATION,
            ),
        ),
    )


STREAM_HELPERS = (
    "security.has_permission(text)",
    "security.has_pre_pilot_permission(text)",
    "security.principal_has_permission(uuid,uuid,uuid,text,timestamp with time zone)",
    "security.market_access(uuid,text)",
    "security.reference_access(uuid,text)",
    "security.trading_access(uuid,text)",
    "assistant.grant_actor(boolean)",
    "assistant.turn_state(assistant.turns)",
    "assistant.turn_sources(uuid)",
    "assistant.sources_readable(uuid)",
    "assistant.owner_turn(assistant.turns)",
    CONVERSATION,
)


def check_stream_upgrade(query: Callable[[str], Any], migration: str):
    """Before 0078 applies: it refuses a changed helper or definition for the stream's read.

    The helper is one the stream's read relies on and the definition one it replaces. One whose privileges differ is
    refused too, among them the risk worker's to the market and reference access functions (0073).

    Args:
        query: Runs SQL as the preview database owner and returns its output.
        migration: Text of migration 0078, run inside rolled-back transactions.
    """
    check_guard(
        query,
        migration,
        "0078",
        "turn_stream",
        (
            *(
                (f"ALTER FUNCTION {helper} SET work_mem='64kB';", helper)
                for helper in STREAM_HELPERS
            ),
            (
                "REVOKE EXECUTE ON FUNCTION security.market_access(uuid,text) FROM openetrm_risk_worker;",
                "security.market_access(uuid,text)",
            ),
            (
                "GRANT EXECUTE ON FUNCTION assistant.owner_turn(assistant.turns) TO openetrm_runtime;",
                "assistant.owner_turn(assistant.turns)",
            ),
            (
                f"REVOKE EXECUTE ON FUNCTION {CONVERSATION} FROM openetrm_runtime;",
                CONVERSATION,
            ),
        ),
    )


NAVIGATION_HELPERS = (
    "assistant.is_plain_text(text)",
    "assistant.are_agent_tools(text[])",
    "assistant.turn_state(assistant.turns)",
    "assistant.turn_event(assistant.turns,text,jsonb)",
    "assistant.unclosed_call(uuid)",
    "assistant.turn_authorized(assistant.turns)",
    "assistant.fenced_turn(uuid,bytea)",
    "assistant.is_read_access(jsonb)",
    "assistant.sources_accessible(assistant.turns)",
    "assistant.record_tool_step(uuid,bytea,text,text,jsonb,text,timestamp with time zone,jsonb)",
    "assistant.owner_event(assistant.turn_events,text)",
)


def check_navigation_upgrade(query: Callable[[str], Any], migration: str):
    """Before 0086 applies: it refuses a changed helper or definition for a Navigate step.

    The helper is one a Navigate step relies on and the definition one it replaces; one whose privileges differ is
    refused too.

    Args:
        query: Runs SQL as the preview database owner and returns its output.
        migration: Text of migration 0086, run inside rolled-back transactions.
    """
    check_guard(
        query,
        migration,
        "0086",
        "navigation_targets",
        (
            *(
                (f"ALTER FUNCTION {helper} SET work_mem='64kB';", helper)
                for helper in NAVIGATION_HELPERS
            ),
            (
                "GRANT EXECUTE ON FUNCTION assistant.owner_event(assistant.turn_events,text) TO openetrm_runtime;",
                "assistant.owner_event(assistant.turn_events,text)",
            ),
            (
                "REVOKE EXECUTE ON FUNCTION assistant.record_tool_step(uuid,bytea,text,text,jsonb,text,timestamp with time zone,jsonb) FROM openetrm_runtime;",
                "assistant.record_tool_step(uuid,bytea,text,text,jsonb,text,timestamp with time zone,jsonb)",
            ),
        ),
    )


SESSION_INFO = "security.hosted_session_info(text)"
HOSTED_HELPERS = (
    ASK,
    SESSION_INFO,
    "assistant.grant_actor(boolean)",
    "assistant.request_cancel(uuid,text)",
    "security.issue_hosted_context(text,name)",
    "security.require_hosted_session()",
)


def check_hosted_upgrade(query: Callable[[str], Any], migration: str):
    """Before 0087 applies: it refuses a changed helper or definition for hosted sessions.

    The helper is one a hosted turn's session binding relies on and the definition one it replaces; one whose privileges
    differ is refused too.

    Args:
        query: Runs SQL as the preview database owner and returns its output.
        migration: Text of migration 0087, run inside rolled-back transactions.
    """
    check_guard(
        query,
        migration,
        "0087",
        "hosted_turn_sessions",
        (
            *(
                (f"ALTER FUNCTION {helper} SET work_mem='64kB';", helper)
                for helper in HOSTED_HELPERS
            ),
            (
                f"GRANT EXECUTE ON FUNCTION {SESSION_INFO} TO openetrm_runtime;",
                SESSION_INFO,
            ),
            (f"REVOKE EXECUTE ON FUNCTION {ASK} FROM openetrm_runtime;", ASK),
        ),
    )


def check_curve_proposals_upgrade(query: Callable[[str], Any], migration: str):
    """Before 0089 applies: it refuses a changed helper or one whose privileges differ.

    Args:
        query: Runs SQL as the preview database owner and returns its output.
        migration: Text of migration 0089, run inside rolled-back transactions.
    """
    helpers = (
        "assistant.agent_tools()",
        "assistant.is_navigation_target(assistant.turns,jsonb)",
        "assistant.grant_actor(boolean)",
        "assistant.sources_readable(uuid)",
        "assistant.turn_state(assistant.turns)",
    )
    check_guard(
        query,
        migration,
        "0089",
        "curve_proposals",
        (
            *(
                (f"ALTER FUNCTION {helper} SET work_mem='64kB';", helper)
                for helper in helpers
            ),
            *(
                (f"GRANT EXECUTE ON FUNCTION {helper} TO PUBLIC;", helper)
                for helper in helpers
            ),
        ),
    )


def check_job_reads_upgrade(query: Callable[[str], Any], migration: str):
    """Before 0119 applies: it refuses a changed helper the job reads rely on or definition they replace, or one whose privileges differ.

    Args:
        query: Runs SQL as the preview database owner and returns its output.
        migration: Text of migration 0119, run inside rolled-back transactions.
    """
    helpers = (
        "assistant.agent_tools()",
        "assistant.agent_access(assistant.turns,text,text,uuid,uuid)",
        "assistant.is_read_access(jsonb)",
        "assistant.sources_readable(uuid)",
        "assistant.is_navigation_target(assistant.turns,jsonb)",
        "automation.edit_reason(automation.jobs)",
    )
    check_guard(
        query,
        migration,
        "0119",
        "job_reads",
        (
            *(
                (f"ALTER FUNCTION {helper} SET work_mem='64kB';", helper)
                for helper in helpers
            ),
            *(
                (f"GRANT EXECUTE ON FUNCTION {helper} TO PUBLIC;", helper)
                for helper in helpers
            ),
            (
                "ALTER TABLE assistant.tool_read_access RENAME CONSTRAINT tool_read_access_check TO tool_read_access_renamed;",
                "assistant.tool_read_access_check",
            ),
        ),
    )


def check_curve_drafts_upgrade(query: Callable[[str], Any], migration: str):
    """Before 0128 applies: it refuses a changed definition or privilege of the helpers it replaces.

    Args:
        query: Runs SQL as the preview database owner and returns its output.
        migration: Text of migration 0128, run inside rolled-back transactions.
    """
    helpers = (
        "assistant.agent_tools()",
        "assistant.is_navigation_target(assistant.turns,jsonb)",
        "security.custom_curve_visible(uuid,uuid,integer)",
    )
    check_guard(
        query,
        migration,
        "0128",
        "curve_drafts",
        (
            *(
                (f"ALTER FUNCTION {helper} SET work_mem='64kB';", helper)
                for helper in helpers
            ),
            *(
                (f"GRANT EXECUTE ON FUNCTION {helper} TO PUBLIC;", helper)
                for helper in helpers
            ),
        ),
    )


def check_curve_drafts(
    query: Callable[..., Any],
    check: Callable[..., None],
    manifest: dict[str, Any],
    first,
    follow,
    other,
):
    """The assistant's draft-save scope (D260), playing saved drafts in SQL.

    Args:
        query: Runs SQL as the preview database owner and returns its output.
        check: Asserts a named condition and prints it as passed.
        manifest: Synthetic fixture manifest naming the catalog and revision the drafts use.
        first: Id of a turn of one conversation.
        follow: Id of another turn of the same conversation as `first`.
        other: Id of a turn of another conversation that has recorded tool steps under one model call.
    """
    from tools.typed_recipe_fixture import author_token, draft_recipe, publish_recipe

    catalog = manifest["catalogId"]
    token = author_token(query, manifest)

    def writable(curve, version, turn: Turn):
        return query(
            f"SELECT security.custom_curve_agent_writable('{catalog}',{curve},{version},{turn});"
        )

    def curve(name: str, *generations, published: bool = False):
        """A curve with version 1 at the last of `generations`, each a saver: None for none, 'person', or a turn id.

        Args:
            name: Code of the synthetic curve.
            *generations: One saver per generation, oldest first.
            published: Whether version 1 is also published at its last generation.

        Returns:
            The curve's id and the SQL that writes it.
        """
        identity = uuid4()
        rows = [
            draft_recipe(
                catalog,
                identity,
                name,
                "out",
                catalog,
                manifest["revisionId"],
                "future",
            )
        ]
        for generation, saver in enumerate(generations, 1):
            if generation > 1:
                rows.append(
                    f"UPDATE market_data.custom_curve_versions SET generation={generation} WHERE(catalog_id,curve_id)=('{catalog}','{identity}');"
                )
            if saver == "person":
                rows.append(
                    f"INSERT INTO market_data.custom_curve_generation_savers SELECT '{catalog}','{identity}',1,{generation},'person',owner_id,NULL,NULL "
                    f"FROM assistant.turns WHERE id='{first}';"
                )
            elif saver:
                # The step's record is a deferred reference, which these rolled-back transactions never reach.
                rows.append(
                    f"INSERT INTO market_data.custom_curve_generation_savers SELECT '{catalog}','{identity}',1,{generation},'assistant',a.principal_id,"
                    f"t.id,1 FROM assistant.turns t JOIN assistant.agents a ON a.id=t.agent_id WHERE t.id='{saver}';"
                )
        if published:
            rows.append(publish_recipe(catalog, identity, len(generations)))
        return identity, "".join(rows)

    fresh = f"'{uuid4()}'"
    person, by_person = curve("synthetic_person_draft", "person")
    assistant, by_assistant = curve("synthetic_assistant_draft", other)
    taken, taken_over = curve("synthetic_taken_draft", other, "person")
    legacy, unrecorded = curve("synthetic_legacy_draft", None)
    sealed, by_sealed = curve("synthetic_sealed_curve", other, published=True)
    same_conversation = curve("synthetic_same_conversation", first)
    answers = query(
        f"BEGIN;SET LOCAL SESSION AUTHORIZATION preview_runtime;SELECT security.use_context('{token}');"
        + by_person
        + by_assistant
        + taken_over
        + unrecorded
        + by_sealed
        + same_conversation[1]
        + ";".join(
            (
                f"SELECT security.custom_curve_agent_writable('{catalog}',{fresh},1,'{first}')",
                f"SELECT security.custom_curve_agent_writable('{catalog}','{person}',1,'{first}')",
                f"SELECT security.custom_curve_agent_writable('{catalog}','{same_conversation[0]}',1,'{follow}')",
                f"SELECT security.custom_curve_agent_writable('{catalog}','{same_conversation[0]}',1,'{other}')",
                f"SELECT security.custom_curve_agent_writable('{catalog}','{assistant}',1,'{other}')",
                f"SELECT security.custom_curve_agent_writable('{catalog}','{taken}',1,'{other}')",
                f"SELECT security.custom_curve_agent_writable('{catalog}','{legacy}',1,'{other}')",
                f"SELECT security.custom_curve_agent_writable('{catalog}','{sealed}',1,'{other}')",
                f"SELECT security.custom_curve_agent_writable('{catalog}','{assistant}',2,'{other}')",
                f"SELECT security.custom_curve_agent_writable('{catalog}',{fresh},1,'{uuid4()}')",
                f"SELECT security.custom_curve_agent_writable('{catalog}',{fresh},1,NULL)",
                f"SELECT security.custom_curve_agent_writable(NULL,{fresh},1,'{first}')",
            )
        )
        + ";ROLLBACK;"
    ).split()
    check(
        "the assistant may save a new curve's first draft, or a new generation of a draft whose latest generation it saved in the same "
        "conversation; never a person's latest generation, one no saver was recorded for, a published version, or for an unknown turn",
        answers == ["t", "f", "t", "f", "t", "f", "f", "f", "f", "f", "f", "f"],
        answers,
    )

    # A draft target names a successful save step of its own turn; a refusal, another tool's step or another turn's is no target.
    call = query(
        f"SELECT call_id FROM assistant.tool_steps WHERE turn_id='{other}' ORDER BY ordinal LIMIT 1;"
    )
    steps = (
        f"INSERT INTO assistant.tool_steps VALUES('{other}',90,'{call}','save_custom_curve_draft','custom_curves.save_draft_v1','{{}}',NULL,"
        "clock_timestamp(),clock_timestamp()),"
        f"('{other}',91,'{call}','save_custom_curve_draft',NULL,'{{}}','custom_curve_agent_scope',NULL,clock_timestamp()),"
        f"('{other}',92,'{call}','prepare_custom_curve','custom_curves.prepare_v1','{{}}',NULL,clock_timestamp(),clock_timestamp()),"
        f"('{other}',93,'{call}','save_custom_curve_draft','custom_curves.save_draft_v1','{{}}',NULL,clock_timestamp(),clock_timestamp());"
    )
    # Step 90 saved a draft and recorded the assistant as its saver; step 93 succeeded as an identical save, which records none.
    target_draft, target_rows = curve("synthetic_target_draft")
    steps += target_rows + (
        f"INSERT INTO market_data.custom_curve_generation_savers SELECT '{catalog}','{target_draft}',1,1,'assistant',a.principal_id,"
        f"t.id,90 FROM assistant.turns t JOIN assistant.agents a ON a.id=t.agent_id WHERE t.id='{other}';"
    )
    pinned = query(
        "SELECT json_build_object('mode',knowledge_mode,'contextId',context_id,'frameId',frame_id)::text "
        f"FROM assistant.turns WHERE id='{other}';"
    )

    def target(
        step: int = 90,
        turn: Turn = other,
        page: str = "custom_curves",
        kind: str = "draft",
        **extra,
    ):
        selection = json.dumps({"turnId": turn, "step": step, **extra})
        return (
            f"SELECT assistant.is_navigation_target(t,jsonb_build_object('page','{page}','kind','{kind}','selection','{selection}'::jsonb,"
            f"'context','{pinned}'::jsonb,'label','Curve builder: synthetic draft')) FROM assistant.turns t WHERE t.id='{other}'"
        )

    answers = query(
        f"BEGIN;SET LOCAL SESSION AUTHORIZATION preview_runtime;SELECT security.use_context('{token}');RESET SESSION AUTHORIZATION;"
        + steps
        + ";".join(
            (
                target(),
                target(91),
                target(92),
                target(1),
                target(turn=first),
                target(page="curves"),
                target(note="x"),
                target(kind="proposal"),
                target(92, kind="proposal"),
                target(93),
            )
        )
        + ";ROLLBACK;"
    ).split()
    check(
        "a draft target opens Curve builder at a successful save step of its own turn that recorded the assistant as a saver, with exactly "
        "its turn and step; a refused save, an identical save that saved nothing, another tool's step, another turn, another page or another "
        "selection is no target, and a proposal still names a preparation",
        answers == ["t", "f", "f", "f", "f", "f", "f", "f", "t", "f"],
        answers,
    )
    # The risk worker reads who saved a generation, as it reads curve versions, and nothing more.
    privileges = query(
        "SELECT string_agg(has_column_privilege('openetrm_risk_worker','market_data.custom_curve_generation_savers',c,'SELECT')::text,',' "
        "ORDER BY o) FROM unnest(ARRAY['saved_by','generation','actor_id','turn_id','step']) WITH ORDINALITY u(c,o);"
    )
    inserts = query(
        "SELECT has_table_privilege('openetrm_risk_worker','market_data.custom_curve_generation_savers','INSERT');"
    )
    check(
        "the risk worker reads who saved a generation and never its actor, turn or step, and never records a saver",
        privileges == "true,true,false,false,false" and inserts == "f",
        (privileges, inserts),
    )


def check_agent_curve_writes(
    query: Callable[..., Any],
    psql: list[Path | str],
    environment: dict[str, str],
    check: Callable[..., Any],
    contexts: Contexts,
    catalog,
    turn: Turn,
    token,
    call,
    elsewhere,
):
    """D260 in SQL under the agent's own request context.

    The agent writes a draft only for the curve version it claimed, with the turn's token, for one successful save step
    of that turn, while it holds DraftCustomCurves and its delegator holds WriteMarketDefinitions at every write and at
    commit; each claim saves exactly one new generation, recorded as that step's, and the agent never publishes,
    activates or writes anything else.

    Args:
        query: Runs SQL as the preview database owner and returns its output.
        psql: psql command line for a second session that holds a lock while others wait.
        environment: Environment variables for that psql session.
        check: Asserts a named condition and prints it as passed.
        contexts: Request contexts of the preview tenant and workspace the agent's contexts are issued in.
        catalog: Id of the market data catalog the drafts are written in.
        turn: Turn running a published version that switches on Save curve draft, asked by a market data editor under
            a covering grant.
        token: The turn's fencing token.
        call: One of the turn's model calls.
        elsewhere: Another person's turn in another conversation.

    Raises:
        AssertionError: When a commit the checks expect refused succeeds, or a claim lets a waiting write through.
    """
    principal, delegation = query(
        "SELECT a.principal_id||' '||t.delegation_id FROM assistant.turns t JOIN assistant.agents a ON a.id=t.agent_id "
        f"WHERE t.id='{turn}';"
    ).split()
    agent_role = "(SELECT id FROM security.roles WHERE code='agent_reader')"
    editor_role = "(SELECT id FROM security.roles WHERE code='market_data_editor')"
    drop_draft = f"DELETE FROM security.role_permissions WHERE(role_id,permission)=({agent_role},'DraftCustomCurves');"
    drop_write = f"DELETE FROM security.role_permissions WHERE(role_id,permission)=({editor_role},'WriteMarketDefinitions');"
    revoke = (
        f"UPDATE security.agent_delegations SET revoked=true WHERE id='{delegation}';"
    )
    expire = f"UPDATE security.agent_delegations SET granted_to=clock_timestamp() WHERE id='{delegation}';"
    cancel = f"SELECT assistant.request_cancel('{turn}','session_ended');"

    def step(ordinal: int, code: str | None = None):
        done = (
            "'custom_curves.save_draft_v1','{}',NULL,clock_timestamp(),clock_timestamp()"
            if code is None
            else f"NULL,'{{}}','{code}',NULL,clock_timestamp()"
        )
        return f"INSERT INTO assistant.tool_steps VALUES('{turn}',{ordinal},'{call}','save_custom_curve_draft',{done});"

    def issued(
        subject: str = principal,
        kind: str = "agent_credential",
        delegated: str = f"'{delegation}'",
    ):
        return query(
            "SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
            f"'{ISSUER}','{subject}','{kind}','{contexts.tenant}','{contexts.workspace}',{delegated},'preview_runtime',60);"
        )

    def bound(**subject):
        return f"SET LOCAL SESSION AUTHORIZATION preview_runtime;SELECT security.use_context('{issued(**subject)}');"

    def run(setup: str, statement: str, ending: str = "ROLLBACK", **subject):
        return query(f"BEGIN;{setup}{bound(**subject)}{statement}{ending};")

    def refused_at_commit(setup: str, statement: str, code: str):
        try:
            run(setup, statement, "COMMIT")
        except RuntimeError as error:
            assert code in str(error), error
        else:
            raise AssertionError(f"An agent draft committed that {code} should refuse")

    def denied(sql: str, code: str = "42501"):
        return f"DO $$BEGIN {sql};RAISE EXCEPTION 'Expected a refusal' USING ERRCODE='XX000';EXCEPTION WHEN SQLSTATE '{code}' THEN NULL;END$$;"

    def unavailable(sql: str):
        return (
            f"DO $$BEGIN {sql};RAISE EXCEPTION 'Expected a refusal' USING ERRCODE='XX000';"
            "EXCEPTION WHEN raise_exception THEN IF SQLERRM<>'agent_runtime_unavailable' THEN RAISE;END IF;END$$;"
        )

    def as_owner(sql: str):
        return f"RESET SESSION AUTHORIZATION;{sql}SET LOCAL SESSION AUTHORIZATION preview_runtime;"

    def claim(
        curve, version=1, ordinal=72, with_turn=turn, with_token=token, at=catalog
    ):
        return f"PERFORM security.claim_custom_curve_draft('{at}','{curve}',{version},'{with_turn}',{bytea(with_token)},{ordinal})"

    def claimed(curve: UUID, **arguments):
        return f"DO $$BEGIN {claim(curve, **arguments)};END$$;"

    def draft(curve: UUID, code: str):
        return (
            f"INSERT INTO market_data.custom_curves VALUES('{catalog}','{curve}','{code}');"
            "INSERT INTO market_data.custom_curve_versions(catalog_id,curve_id,version,generation,state,name,output_node,engine_version,layout) "
            f"VALUES('{catalog}','{curve}',1,1,'draft','Synthetic agent draft','out','custom_curve_recipe_v2','{{}}');"
            f"INSERT INTO market_data.custom_curve_nodes VALUES('{catalog}','{curve}',1,'out','output','{{}}');"
        )

    def bump(curve: UUID, generation: int):
        return (
            f"UPDATE market_data.custom_curve_versions SET generation={generation},name='Synthetic agent draft {generation}' "
            f"WHERE(catalog_id,curve_id,version)=('{catalog}','{curve}',1);"
        )

    def saver(
        curve: UUID,
        generation: int,
        saved_by: str = "assistant",
        ordinal: int = 72,
        by_turn=turn,
    ):
        actor = "NULL,NULL" if saved_by == "person" else f"'{by_turn}',{ordinal}"
        return f"INSERT INTO market_data.custom_curve_generation_savers VALUES('{catalog}','{curve}',1,{generation},'{saved_by}','{principal}',{actor});"

    mine, other = uuid4(), uuid4()
    # Committed, through the real commit-time check: a new curve's first draft, then its revision under a second claim.
    run(
        step(70),
        claimed(mine, ordinal=70)
        + draft(mine, "synthetic_agent_draft")
        + saver(mine, 1, ordinal=70),
        "COMMIT",
    )
    run(
        step(71),
        claimed(mine, ordinal=71)
        + bump(mine, 2)
        + saver(mine, 2, ordinal=71)
        + f"DO $$BEGIN IF NOT security.custom_curve_visible('{catalog}','{mine}',1) THEN RAISE EXCEPTION 'The agent cannot read its own draft';END IF;END$$;",
        "COMMIT",
    )
    check(
        "under its own context the agent commits a new curve's first draft and then a revision, each claimed with its turn's token for one "
        "successful save step and recorded as that step's (D260)",
        query(
            "SELECT string_agg(generation||':'||saved_by||':'||step,',' ORDER BY generation) FROM market_data.custom_curve_generation_savers "
            f"WHERE(catalog_id,curve_id)=('{catalog}','{mine}');"
        )
        == "1:assistant:70,2:assistant:71",
    )
    run(
        step(72),
        claimed(mine)
        + bump(mine, 3)
        + saver(mine, 3)
        + denied(f"PERFORM security.publish_custom_curve('{catalog}','{mine}',1,3)")
        + denied(
            f"PERFORM security.publish_custom_curve_activation('{catalog}','{mine}',gen_random_uuid(),0,'{{}}'::jsonb)"
        )
        + denied(
            f"UPDATE market_data.custom_curve_versions SET state='published' WHERE(catalog_id,curve_id)=('{catalog}','{mine}')"
        )
        + denied(
            "INSERT INTO market_data.custom_curve_versions(catalog_id,curve_id,version,generation,state,name,output_node,engine_version,layout,"
            f"publication_order,published_at,publication_xid) VALUES('{catalog}','{mine}',2,1,'published','Synthetic sealed','out',"
            "'custom_curve_recipe_v2','{}',999,clock_timestamp(),pg_current_xact_id())"
        )
        + denied(
            "INSERT INTO market_data.custom_curve_versions(catalog_id,curve_id,version,generation,state,name,output_node,engine_version,layout) "
            f"VALUES('{catalog}','{mine}',2,1,'draft','Synthetic second version','out','custom_curve_recipe_v2','{{}}')"
        )
        + denied(
            f"INSERT INTO market_data.custom_curves VALUES('{catalog}','{other}','synthetic_unclaimed')"
        )
        + denied(
            f"INSERT INTO market_data.date_schedules(catalog_id,id,symbol) VALUES('{catalog}','{uuid4()}','synthetic_agent_schedule')"
        )
        + denied(saver(mine, 3, "person").rstrip(";"))
        + denied(saver(mine, 3, ordinal=71).rstrip(";"))
        + denied(claim(mine), "P0001"),
    )
    check(
        "the agent never publishes, activates, seals or adds a version, writes an unclaimed curve or any other market definition, records "
        "a save as a person's or another step's, or claims twice in one context"
    )
    for setup, statement, code in (
        (step(72), claimed(mine) + bump(mine, 3), "custom_curve_agent_saver"),
        (
            step(72),
            claimed(mine)
            + bump(mine, 3)
            + saver(mine, 3)
            + "SET CONSTRAINTS ALL IMMEDIATE;"
            + bump(mine, 4),
            "custom_curve_agent_saver",
        ),
        (
            step(72),
            claimed(mine)
            + f"INSERT INTO market_data.custom_curve_nodes VALUES('{catalog}','{mine}',1,'extra','output','{{}}');",
            "custom_curve_agent_saver",
        ),
        (
            step(72),
            claimed(mine)
            + bump(mine, 3)
            + saver(mine, 3)
            + bump(mine, 4)
            + saver(mine, 4),
            "custom_curve_agent_saver",
        ),
        (
            step(72),
            claimed(other)
            + f"INSERT INTO market_data.custom_curves VALUES('{catalog}','{other}','synthetic_orphan');",
            "custom_curve_agent_saver",
        ),
        (
            step(72, "custom_curve_agent_scope"),
            claimed(mine) + bump(mine, 3) + saver(mine, 3),
            "custom_curve_agent_saver",
        ),
        (
            step(72),
            claimed(mine) + bump(mine, 3) + saver(mine, 3) + as_owner(revoke),
            "delegation_denied",
        ),
        (
            step(72),
            claimed(mine) + bump(mine, 3) + saver(mine, 3) + as_owner(drop_write),
            "delegation_denied",
        ),
        (
            step(72),
            claimed(mine) + bump(mine, 3) + saver(mine, 3) + as_owner(cancel),
            "delegation_denied",
        ),
    ):
        refused_at_commit(setup, statement, code)
    check(
        "a claim commits exactly one new generation recorded as its successful save step, checked on every agent write so setting constraints "
        "immediate checks each later write; a missing saver, a write without a new generation, two generations, an orphan curve or a refused "
        "step is refused, and so is a revocation, cancellation or loss of the person's authoring before commit"
    )
    # A claim holds the version row and the turn until it commits: a person's save and a cancel wait for it.
    holder = f"{step(72)}{bound()}SELECT 1 FROM (SELECT security.claim_custom_curve_draft('{catalog}','{mine}',1,'{turn}',{bytea(token)},72))x"

    def waits():
        for statement in (
            f"UPDATE market_data.custom_curve_versions SET name='Synthetic person save' WHERE(catalog_id,curve_id)=('{catalog}','{mine}');",
            cancel,
        ):
            try:
                query(f"SET lock_timeout='300ms';{statement}")
            except RuntimeError as error:
                assert "lock timeout" in str(error), error
            else:
                raise AssertionError("A claim did not hold its version and turn")

    holding(psql, environment, holder, waits)
    check(
        "a claim holds its version and turn until it commits, so a person's save and a cancel wait for the agent's save"
    )
    person_draft, theirs = uuid4(), uuid4()
    held = (
        f"{draft(person_draft, 'synthetic_person_held')}{saver(person_draft, 1, 'person')}"
        f"{draft(theirs, 'synthetic_other_conversation')}{saver(theirs, 1, by_turn=elsewhere, ordinal=1)}"
    )
    run(
        held,
        denied(claim(person_draft), "P0001")
        + denied(claim(theirs), "P0001")
        + denied(claim(uuid4(), version=2), "P0001")
        + f"DO $$BEGIN UPDATE market_data.custom_curve_versions SET name='Synthetic taken' WHERE(catalog_id,curve_id)=('{catalog}','{person_draft}');"
        "IF FOUND THEN RAISE EXCEPTION 'The agent changed a person''s draft';END IF;END$$;",
    )
    run(
        "",
        denied(
            f"INSERT INTO market_data.custom_curves VALUES('{catalog}','{uuid4()}','synthetic_agent_unclaimed')"
        ),
    )
    for setup in (drop_draft, drop_write, revoke, expire, cancel):
        run(setup, denied(claim(uuid4())))
    run(
        "",
        unavailable(claim(uuid4(), with_token=b"\x01" * 32))
        + denied(claim(uuid4(), at=uuid4()))
        + unavailable(claim(uuid4(), with_turn=elsewhere))
        + denied(claim(uuid4(), ordinal=0)),
    )
    run(
        "UPDATE assistant.worker_generation SET generation=generation+1;",
        unavailable(claim(uuid4())),
    )
    run(
        "",
        denied(claim(uuid4())),
        subject="editor",
        kind="human_interactive",
        delegated="NULL",
    )
    check(
        "a claim is refused for a person's draft, another conversation's draft, a new curve's later version, without DraftCustomCurves on "
        "the agent or WriteMarketDefinitions on its delegator, under a revoked or expired grant, for a cancelled turn, without the turn's "
        "token, in another catalog, for another person's turn, from a worker of an earlier generation, or outside an agent context; nothing "
        "is written without one"
    )
    # A catalog holds at most 64 curves, counted across the catalog: people's drafts the agent cannot see count too.
    held = int(
        query(
            f"SELECT count(*) FROM market_data.custom_curves WHERE catalog_id='{catalog}';"
        )
    )
    assert held < 63, held
    fill = "".join(
        draft(identity, f"synthetic_person_limit_{n}") + saver(identity, 1, "person")
        for n, identity in enumerate(uuid4() for _ in range(63 - held))
    )

    def hidden(curves: int):
        return (
            f"DO $$BEGIN IF(SELECT count(*) FROM market_data.custom_curve_versions WHERE catalog_id='{catalog}')>={curves}"
            " THEN RAISE EXCEPTION 'The agent sees the people''s drafts';END IF;END$$;"
        )

    at_limit = (
        f"DO $$BEGIN {claim(uuid4())};RAISE EXCEPTION 'Expected a refusal' USING ERRCODE='XX000';"
        "EXCEPTION WHEN raise_exception THEN IF SQLERRM<>'custom_curve_catalog_limit' THEN RAISE;END IF;END$$;"
    )
    run(step(72) + fill, hidden(63) + claimed(uuid4()))
    run(
        step(72) + fill + draft(uuid4(), "synthetic_person_limit_last"),
        hidden(64) + at_limit,
    )
    check(
        "a new curve's claim is refused custom_curve_catalog_limit once the catalog holds 64 curves, counting people's drafts the "
        "agent cannot see, and is taken below that"
    )
    # An identical definition is a save that writes nothing (D260): its claim alone commits, and a retry does the same.
    for _ in range(2):
        run(step(73) if _ == 0 else "", claimed(mine, ordinal=73), "COMMIT")
    check(
        "a claim that writes nothing, as an identical save does, commits unchanged, and so does its retry",
        query(
            "SELECT generation FROM market_data.custom_curve_versions "
            f"WHERE(catalog_id,curve_id,version)=('{catalog}','{mine}',1);"
        )
        == "2",
    )
    for revoked in (drop_draft, drop_write):
        run(
            step(72),
            claimed(uuid4())
            + as_owner(revoked)
            + denied(
                f"INSERT INTO market_data.custom_curves VALUES('{catalog}','{uuid4()}','synthetic_agent_draft')"
            ),
        )
    check(
        "each draft write rechecks the agent's DraftCustomCurves and its delegator's current WriteMarketDefinitions"
    )
    check(
        "the runtime cannot probe the assistant scope directly",
        query(
            "SELECT has_function_privilege('openetrm_runtime','security.custom_curve_agent_writable(uuid,uuid,integer,uuid)','EXECUTE');"
        )
        == "f",
    )


def check_assistant_curve_saves(
    query: Callable[..., Any],
    check: Callable[..., Any],
    dotnet,
    environment: dict[str, str],
    catalog: str,
    turn: Turn,
    token,
    call,
):
    """D260 through the managed store under the agent's own context.

    It calls CustomCurvesStore.Save as the Save curve draft tool will run it. Each generation the store writes records
    who saved it; the assistant's identical save writes nothing; a refused claim writes nothing, unless the exact
    references it resolves to have moved; and no read or receipt carries the turn's token.

    Args:
        query: Runs SQL as the preview database owner and returns its output.
        check: Asserts a named condition and prints it as passed.
        dotnet: .NET SDK executable that runs the managed store checks.
        environment: Environment variables for the managed store checks.
        catalog: Id of the market data catalog the drafts are saved in.
        turn: A running turn of a drafting agent.
        token: The turn's fencing token.
        call: One of the turn's model calls.
    """
    principal, delegation = query(
        "SELECT a.principal_id||' '||t.delegation_id FROM assistant.turns t JOIN assistant.agents a ON a.id=t.agent_id "
        f"WHERE t.id='{turn}';"
    ).split()
    steps = list(range(80, 87))
    # The tool records its successful step in the save's own transaction; here each is recorded first.
    query(
        "".join(
            f"INSERT INTO assistant.tool_steps VALUES('{turn}',{ordinal},'{call}','save_custom_curve_draft',"
            "'custom_curves.save_draft_v1','{}',NULL,clock_timestamp(),clock_timestamp());"
            for ordinal in steps
        )
    )
    definition = {
        "code": f"synthetic_saved_{uuid4().hex[:8]}",
        "name": "Synthetic assistant draft",
        "output": "out",
        "nodes": [
            {
                "id": "source",
                "kind": "source",
                "parameters": {"curve": "future"},
                "inputs": {},
            },
            {
                "id": "select",
                "kind": "select",
                "parameters": {
                    "mode": "positions",
                    "first": "1",
                    "count": "1",
                    "binding": "context",
                },
                "inputs": {"source": "source"},
            },
            {
                "id": "dates",
                "kind": "dates",
                "parameters": {
                    "mode": "context",
                    "sampling": "context_utc_time",
                    "corrections": "exact_context_frame_history_latest_visible",
                },
                "inputs": {},
            },
            {
                "id": "sample",
                "kind": "sample",
                "parameters": {},
                "inputs": {"selection": "select", "dates": "dates"},
            },
            {
                "id": "out",
                "kind": "output",
                "parameters": {},
                "inputs": {"values": "sample"},
            },
        ],
    }

    def stored(**moved):
        """Runs the store's checks under the agent's context; returns the identities they report.

        Args:
            **moved: Further fixture fields, such as the curve whose exact references moved.

        Returns:
            The identities the store checks report, parsed from their last output line.
        """
        with tempfile.TemporaryDirectory() as directory:
            fixture = Path(directory) / "curve-savers.json"
            fixture.write_text(
                json.dumps(
                    {
                        "principal": principal,
                        "delegation": delegation,
                        "turn": turn,
                        "token": token.hex(),
                        "steps": steps,
                        "definition": definition,
                        **moved,
                    }
                )
            )
            ran = subprocess.run(
                [
                    str(dotnet),
                    "run",
                    "--project",
                    "tests/OpenEtrm.Api.Checks",
                    "--",
                    "--custom-curve-savers",
                    str(fixture),
                ],
                cwd=ROOT,
                env=environment,
                capture_output=True,
                text=True,
                timeout=180,
                check=False,
            )
        assert ran.returncode == 0, ran.stdout + ran.stderr
        lines = [line for line in ran.stdout.splitlines() if line.strip()]
        for line in lines[:-1]:
            print(line, flush=True)
        return json.loads(lines[-1])

    saved = stored()
    curve = saved["curve"]
    check(
        "through the store, each generation records its saver: the assistant with its turn and step, then a person",
        query(
            "SELECT string_agg(generation||':'||saved_by||':'||coalesce(step::text,'-')||':'||coalesce(turn_id::text,'-'),',' ORDER BY generation) "
            f"FROM market_data.custom_curve_generation_savers WHERE(catalog_id,curve_id,version)=('{catalog}','{curve}',1);"
        )
        == f"1:assistant:80:{turn},2:assistant:81:{turn},3:person:-:-",
    )
    receipts = query(
        "SELECT string_agg(request_id||':'||(actor_id='"
        + principal
        + "'),',' ORDER BY request_id) FROM market_data.custom_curve_requests "
        f"WHERE catalog_id='{catalog}' AND request_id IN({','.join(repr(r) for r in saved['requests'])});"
    )
    check(
        "the assistant's saves keep their receipts under its own principal, a person's under theirs, and the assistant's identical save "
        "and every refused save write none",
        sorted((receipts or "").split(","))
        == sorted(
            [f"{r}:true" for r in saved["receipted"]]
            + [f"{r}:false" for r in saved["personal"]]
        ),
        receipts,
    )
    check(
        "a refused save leaves no curve, version or saver behind",
        query(
            f"SELECT count(*) FROM market_data.custom_curves WHERE catalog_id='{catalog}' AND code IN({','.join(repr(c) for c in saved['refusedCodes'])});"
        )
        == "0"
        and query(
            f"SELECT count(*) FROM market_data.custom_curve_generation_savers WHERE turn_id='{turn}' AND step IN(82,83,84);"
        )
        == "0",
    )
    # The second draft's source now names an earlier exact bundle, as a draft saved before a release would: a synthetic
    # sealed copy of the selected definition revision holding the same source curve. The owner rewrites the pin directly,
    # with triggers off, since no save may pin a bundle other than the selected one.
    moving = saved["moving"]
    selected = query(
        f"SELECT source_revision_id FROM market_data.custom_curve_node_sources WHERE(catalog_id,curve_id,version)=('{catalog}','{moving}',1);"
    )
    earlier = uuid4()
    query(f"""BEGIN;SET LOCAL session_replication_role=replica;
        INSERT INTO market_data.revisions SELECT (jsonb_populate_record(r,jsonb_build_object('id','{earlier}'))).* FROM market_data.revisions r
         WHERE(catalog_id,id)=('{catalog}','{selected}');
        INSERT INTO market_data.curves SELECT (jsonb_populate_record(c,jsonb_build_object('revision_id','{earlier}'))).* FROM market_data.curves c
         WHERE(catalog_id,revision_id,code)=('{catalog}','{selected}','future');
        UPDATE market_data.custom_curve_node_sources SET source_revision_id='{earlier}' WHERE(catalog_id,curve_id,version)=('{catalog}','{moving}',1);
        COMMIT;""")
    resaved = stored(moved=moving)
    check(
        "the assistant's identical graph whose exact references moved is a new generation, recorded as its step's and pinned to the "
        "selected bundle, with its receipt",
        query(
            "SELECT string_agg(generation||':'||saved_by||':'||step,',' ORDER BY generation) FROM market_data.custom_curve_generation_savers "
            f"WHERE(catalog_id,curve_id,version)=('{catalog}','{moving}',1);"
        )
        == "1:assistant:85,2:assistant:86"
        and query(
            f"SELECT string_agg(DISTINCT source_revision_id::text,',') FROM market_data.custom_curve_node_sources "
            f"WHERE(catalog_id,curve_id,version)=('{catalog}','{moving}',1);"
        )
        == selected
        and query(
            f"SELECT count(*) FROM market_data.custom_curve_requests WHERE request_id='{resaved['request']}' AND actor_id='{principal}';"
        )
        == "1",
    )
    hidden = (token.hex(), base64.b64encode(token).decode())
    check(
        "no receipt or saver read carries the turn's token",
        query(
            "SELECT count(*) FROM market_data.custom_curve_requests WHERE "
            + " OR ".join(
                f"strpos(response::text||payload::text,'{value}')>0" for value in hidden
            )
            + ";"
        )
        == "0",
    )


def check_curve_draft_tool(
    query: Callable[..., Any],
    check: Callable[..., Any],
    dotnet,
    environment: dict[str, str],
    catalog: str,
    stamp,
    tool_turn: Callable[..., Any],
    editor,
    approver: PreviewClient,
    worker: Worker,
    end_turn: Callable[..., Any],
):
    """Save curve draft as the worker runs it (D260).

    AgentTools.Run, on running turns of a drafting agent a market data editor granted, records each successful save step
    in the save's own transaction and leaves every refused one to the worker's ordinary record.

    Args:
        query: Runs SQL as the preview database owner and returns its output.
        check: Asserts a named condition and prints it as passed.
        dotnet: .NET SDK executable that runs the managed tool checks.
        environment: Environment variables for the managed tool checks.
        catalog: Id of the market data catalog under check.
        stamp: Suffix that makes the synthetic curve codes unique.
        tool_turn: Gives a turn of that agent asked from Curve builder, pinned to a working frame, whose call stopped
            for tools, with its start answer.
        editor: Saves curves as a person.
        approver: Publishes curves as a person.
        worker: Holds the agent-worker lock.
        end_turn: Ends a turn once its phase is checked.
    """
    definition = {
        "code": f"synthetic_tool_{stamp}",
        "name": "Synthetic tool draft",
        "output": "out",
        "nodes": [
            {
                "id": "source",
                "kind": "source",
                "parameters": {"curve": "future"},
                "inputs": {},
            },
            {
                "id": "select",
                "kind": "select",
                "parameters": {
                    "mode": "positions",
                    "first": "1",
                    "count": "1",
                    "binding": "context",
                },
                "inputs": {"source": "source"},
            },
            {
                "id": "dates",
                "kind": "dates",
                "parameters": {
                    "mode": "context",
                    "sampling": "context_utc_time",
                    "corrections": "exact_context_frame_history_latest_visible",
                },
                "inputs": {},
            },
            {
                "id": "sample",
                "kind": "sample",
                "parameters": {},
                "inputs": {"selection": "select", "dates": "dates"},
            },
            {
                "id": "out",
                "kind": "output",
                "parameters": {},
                "inputs": {"values": "sample"},
            },
        ],
    }

    def run(phase: str, turn: Turn, started: dict[str, Any], **extra):
        """Runs one phase of CustomCurveToolChecks; returns the identities it reports.

        Args:
            phase: Name of the phase to run.
            turn: Turn whose fencing token the phase presents.
            started: The turn's start answer, naming the turn and its start.
            **extra: Further fixture fields for the phase.

        Returns:
            The identities the phase reports, parsed from its last output line.
        """
        with tempfile.TemporaryDirectory() as directory:
            fixture = Path(directory) / "curve-tool.json"
            fixture.write_text(
                json.dumps(
                    {
                        "phase": phase,
                        "turn": started["turn"],
                        "started": started["started"],
                        "token": turn.token.hex(),
                        "definition": definition,
                        **extra,
                    }
                )
            )
            ran = subprocess.run(
                [
                    str(dotnet),
                    "run",
                    "--project",
                    "tests/OpenEtrm.Api.Checks",
                    "--",
                    "--custom-curve-tool",
                    str(fixture),
                ],
                cwd=ROOT,
                env=environment,
                capture_output=True,
                text=True,
                timeout=180,
                check=False,
            )
        assert ran.returncode == 0, ran.stdout + ran.stderr
        lines = [line for line in ran.stdout.splitlines() if line.strip()]
        for line in lines[:-1]:
            print(line, flush=True)
        return json.loads(lines[-1])

    def rows(sql: str):
        return query(
            f"SELECT coalesce(string_agg(x,',' ORDER BY x),'') FROM({sql})r(x);"
        )

    def steps(turn: Turn):
        return (
            query(
                f"SELECT string_agg(ordinal||':'||coalesce(operation,'-')||':'||coalesce(code,'-'),',' ORDER BY ordinal) FROM assistant.tool_steps "
                f"WHERE turn_id='{turn.id}';"
            )
            or ""
        )

    # A curve a person published and a draft a person saved, which the agent cannot see.
    frame = editor.frame()

    def person_save(code: str):
        return editor.call(
            "custom-curves/save",
            {
                "requestId": str(uuid4()),
                "snapshotId": frame,
                "layout": {},
                "definition": {
                    **definition,
                    "code": code,
                    "name": "Synthetic person curve",
                },
            },
        )

    published_code, hidden_code = (
        f"synthetic_sealed_{stamp}",
        f"synthetic_hidden_{stamp}",
    )
    sealed = person_save(published_code)
    approver.call(
        "custom-curves/publish",
        {
            "snapshotId": frame,
            "requestId": str(uuid4()),
            "shockDefault": {"basis": "absolute", "amount": "0.01", "ticks": None},
            **{k: sealed[k] for k in ("id", "version", "generation")},
        },
    )
    hidden = person_save(hidden_code)

    main, started = tool_turn()
    saved = run(
        "main",
        main,
        started,
        published=sealed["id"],
        publishedCode=published_code,
        hidden=hidden["id"],
        hiddenCode=hidden_code,
    )
    curve = saved["curve"]
    principal = query(
        f"SELECT a.principal_id FROM assistant.turns t JOIN assistant.agents a ON a.id=t.agent_id WHERE t.id='{main.id}';"
    )
    check(
        "each successful save step is recorded in its draft's own transaction, as the assistant's saver of exactly the generation it wrote, "
        "and every refused step by the worker's ordinary record, with nothing written",
        steps(main)
        == (
            "1:custom_curves.save_draft_v1:-,2:custom_curves.save_draft_v1:-,3:custom_curves.save_draft_v1:-,4:-:custom_curve_open_unsaved,"
            "5:-:historical_read_only,6:custom_curves.save_draft_v1:custom_curve_agent_scope,7:custom_curves.save_draft_v1:custom_curve_conflict"
        )
        and rows(
            f"SELECT generation||':'||saved_by||':'||step FROM market_data.custom_curve_generation_savers WHERE turn_id='{main.id}'"
        )
        == "1:assistant:1,2:assistant:2"
        and query(
            f"SELECT count(DISTINCT curve_id) FROM market_data.custom_curve_generation_savers WHERE turn_id='{main.id}';"
        )
        == "1"
        and query(
            f"SELECT curve_id FROM market_data.custom_curve_generation_savers WHERE turn_id='{main.id}' LIMIT 1;"
        )
        == curve
        and query(
            f"SELECT count(*) FROM market_data.custom_curve_requests WHERE actor_id='{principal}' AND curve_id='{curve}';"
        )
        == "2"
        and query(
            f"SELECT count(*) FROM market_data.custom_curves WHERE id='{saved['hiddenRefused']}' OR code='{definition['code']}_h';"
        )
        == "0"
        and query(
            f"SELECT count(*) FROM market_data.custom_curves WHERE code='{hidden_code}';"
        )
        == "1",
        (steps(main), saved),
    )
    pinned = query(
        "SELECT json_build_object('mode',knowledge_mode,'contextId',context_id,'frameId',frame_id)::text "
        f"FROM assistant.turns WHERE id='{main.id}';"
    )
    targets = query(
        ";".join(
            f"SELECT assistant.is_navigation_target(t,jsonb_build_object('page','custom_curves','kind','draft','selection',"
            f"jsonb_build_object('turnId','{main.id}','step',{step}),'context','{pinned}'::jsonb,'label','Saved curve draft: x')) "
            f"FROM assistant.turns t WHERE t.id='{main.id}'"
            for step in (1, 2, 6)
        )
        + ";"
    ).split()
    check(
        "the draft targets the saves issue are targets the database accepts for their steps, and a refused step is none",
        targets == ["t", "t", "f"],
        targets,
    )
    end_turn(main)

    # Losing the person's authoring between preparing and saving refuses delegation_denied and writes nothing.
    editor_role = "(SELECT id FROM security.roles WHERE code='market_data_editor')"
    kept = query(
        f"SELECT coalesce(json_agg(p),'[]')::text FROM security.role_permissions p WHERE(role_id,permission)=({editor_role},'WriteMarketDefinitions');"
    )
    revoked, started = tool_turn()
    query(
        f"DELETE FROM security.role_permissions WHERE(role_id,permission)=({editor_role},'WriteMarketDefinitions');"
    )
    try:
        refused_curve = run("revoked", revoked, started)["curve"]
    finally:
        query(
            "INSERT INTO security.role_permissions SELECT * FROM json_populate_recordset(NULL::security.role_permissions,'"
            + kept.replace("'", "''")
            + "'::json);"
        )
    end_turn(revoked)
    check(
        "revoked authoring refuses save: the person's loss of market-data authoring before the save refuses it delegation_denied, writing nothing",
        query(
            f"SELECT count(*) FROM market_data.custom_curves WHERE id='{refused_curve}';"
        )
        == "0"
        and query(
            f"SELECT count(*) FROM market_data.custom_curve_generation_savers WHERE turn_id='{revoked.id}';"
        )
        == "0",
    )
    # A cancelled turn leaves no draft: its save is refused, and so is the step retried.
    cancelled, started = tool_turn()
    query(f"SELECT assistant.request_cancel('{cancelled.id}','session_ended');")
    refused_curve = run("cancelled", cancelled, started)["curve"]
    check(
        "cancelled turn leaves no draft: a save step of a turn whose cancel was requested, and its retry, are refused and write nothing",
        query(
            f"SELECT count(*) FROM market_data.custom_curves WHERE id='{refused_curve}';"
        )
        == "0"
        and query(
            f"SELECT count(*) FROM market_data.custom_curve_generation_savers WHERE turn_id='{cancelled.id}';"
        )
        == "0"
        and steps(cancelled) == "",
    )
    end_turn(cancelled)
    # A worker of an earlier generation claims nothing.
    stale, started = tool_turn()
    worker.generation = int(worker.run("SELECT assistant.start_worker();"))
    refused_curve = run("stale", stale, started)["curve"]
    check(
        "a stale worker is refused: a save step whose worker's generation has ended is refused agent_runtime_unavailable and writes nothing",
        query(
            f"SELECT count(*) FROM market_data.custom_curves WHERE id='{refused_curve}';"
        )
        == "0"
        and steps(stale) == "",
    )


PIN = "assistant.pin_turn(uuid,bytea,date,jsonb,integer)"


def check_pin_bound_upgrade(query: Callable[[str], Any], migration: str):
    """Before 0122 applies: it refuses a changed pin_turn or one whose privileges differ.

    It applies over a database whose pin_turn already carries 0122's definition, as the hosted pilot's has since its
    hotfix (D256).

    Args:
        query: Runs SQL as the preview database owner and returns its output.
        migration: Text of migration 0122, run inside rolled-back transactions.
    """
    check_guard(
        query,
        migration,
        "0122",
        "pin_turn_bound",
        (
            (f"ALTER FUNCTION {PIN} SET work_mem='64kB';", PIN),
            (f"REVOKE EXECUTE ON FUNCTION {PIN} FROM openetrm_runtime;", PIN),
        ),
    )
    hotfix = (
        f"SET LOCAL search_path=pg_catalog;DO $hotfix$ BEGIN EXECUTE replace(pg_get_functiondef('{PIN}'::regprocedure),"
        "'>65536)','>262144)');END $hotfix$;"
    )
    query(f"BEGIN;{hotfix}{migration_body(migration)}ROLLBACK;")
    print(
        "PASS migration 0122 applies over a pin_turn that already carries its definition",
        flush=True,
    )


def conversation_0072():
    """The conversation read as 0072 defined it, in a schema of its own.

    A schema of its own lets its parameters keep their names. It is for a transaction that creates it to compare with
    the read that replaced it and then rolls back.

    Returns:
        SQL that creates the `stream_check` schema and its conversation read, executable by the runtime.
    """
    text = (ROOT / "db/migrations/0072_tool_steps.sql").read_text()
    start = text.index("CREATE OR REPLACE FUNCTION assistant.conversation(")
    definition = text[start : text.index("END $$;", start) + len("END $$;")]
    return (
        "CREATE SCHEMA stream_check;"
        + definition.replace(
            "FUNCTION assistant.conversation(", "FUNCTION stream_check.conversation(", 1
        )
        + "ALTER FUNCTION stream_check.conversation(text,uuid,bigint) OWNER TO openetrm_security_owner;"
        "GRANT USAGE ON SCHEMA stream_check TO openetrm_runtime;GRANT EXECUTE ON FUNCTION stream_check.conversation(text,uuid,bigint) TO openetrm_runtime;"
    )


def literal(value):
    """Returns `value` as a quoted SQL literal, or `NULL` for None.

    Args:
        value: Value quoted by its string form, with single quotes doubled.

    Returns:
        The SQL literal text.
    """
    return "NULL" if value is None else "'" + str(value).replace("'", "''") + "'"


def lapsed_in(failure: str | None, function: str):
    """Whether a verbose error output is a lapsed authority that `function`'s own recheck refused.

    Args:
        failure: Verbose error output, or None when nothing failed.
        function: Assistant function expected to refuse; `pin_turn` also matches `pin_market_turn`, and `ask_turn`
            matches `ask_turn_core`.

    Returns:
        True when the output is a 42501 refusal raised by `assistant.grant_actor` called directly from that function.
    """
    entry = re.escape(function)
    if function == "pin_turn":
        entry = "(?:pin_turn|pin_market_turn)"
    elif function == "ask_turn":
        entry = "ask_turn_core"
    return bool(
        failure
        and "42501" in failure
        and re.search(
            rf"function assistant\.grant_actor\(boolean\) line \d+ at RAISE\n(?:(?!PL/pgSQL function).*\n)*PL/pgSQL function assistant\.{entry}\(",
            failure,
        )
    )


class Turn:
    """A turn's fencing token, held only by the process that asked."""

    def __init__(self):
        """Draws a random token and its SHA-256 digest; the id starts unset."""
        self.token = secrets.token_bytes(32)
        self.digest = hashlib.sha256(self.token).hexdigest()
        self.id = None


def run_checks(
    url: str,
    query: Callable[[str], Any],
    psql: list[Path | str],
    manifest: dict[str, Any],
    environment: dict[str, str],
    dotnet,
):
    """Runs the turn, tool step, source, cancellation and recovery checks.

    Args:
        url: Base URL of the running preview API.
        query: Runs SQL as the preview database owner and returns its output.
        psql: psql command line for further sessions, such as the agent worker's.
        manifest: Synthetic fixture manifest naming the catalogs.
        environment: Environment variables for those sessions and the managed checks.
        dotnet: .NET SDK executable that runs the managed checks.

    Returns:
        The number of checks that passed.

    Raises:
        AssertionError: When a check fails or a tool step is not refused as expected.
    """
    contexts = Contexts(query, manifest)
    passed = 0

    def check(name: str, condition: bool = True, observed=None):
        nonlocal passed
        assert condition, name if observed is None else f"{name}: observed {observed}"
        passed += 1
        print("PASS " + name, flush=True)

    def client(profile: str):
        session = PreviewClient(url)
        session.bootstrap()
        session.call("profile", {"profile": profile})
        return session

    stamp = uuid4().hex[:8]

    def login(name: str):
        return f"synthetic_turn_{name}_{stamp}"

    def principal(subject: str):
        return query(
            f"SELECT principal_id FROM security.identity_bindings WHERE issuer='{ISSUER}' AND subject='{subject}';"
        )

    # The people this check creates act through one session, which switches to each before their request: a session signs
    # in only as the accounts it created and the preview keeps at most 64 sessions, and these people run their turns in
    # SQL, so a switch cancels none of them.
    people = client("admin")

    class Person:
        def __init__(self, profile: str):
            self.profile = profile

        def call(self, path, *arguments, **options):
            people.call("profile", {"profile": self.profile})
            return people.call(path, *arguments, **options)

    def persona(name: str, roles: list[str]):
        people.call("profile", {"profile": "admin"})
        people.call(
            "admin/create",
            {
                "operationId": str(uuid4()),
                "login": login(name),
                "name": f"Synthetic turn {name}",
                "kind": "human",
                "roles": roles,
            },
        )
        return Person(login(name))

    admin, trader, risk = (client(profile) for profile in ("admin", "trader", "risk"))
    analyst, _curator = (
        persona("analyst", ["risk_analyst"]),
        persona("curator", ["market_data_editor", "access_administrator"]),
    )
    catalog, reference = (
        str(UUID(manifest[key])) for key in ("catalogId", "referenceCatalogId")
    )
    # What a read of the catalog's market data runs under.
    market = [("market_access", catalog, "ReadMarketData")]

    # A qualified provider, a priced model and a published agent the trader has granted.
    fixture = Fixture(admin, query, manifest, contexts.administrator, stamp, "turn")
    fixture.qualify()
    usable = fixture.model(f"model-turn-usable-{stamp}")

    def agent(name: str, model_id=None, **limits):
        return fixture.publish(
            fixture.save(fixture.create(f"turn {name}"), model_id or usable, **limits)
        )

    def grant(session: PreviewClient, agent_state: dict[str, Any]):
        return session.call(
            f"{GRANTS}/grant",
            {"operationId": str(uuid4()), "agentId": agent_state["id"], "version": 1},
        )

    guide = agent("guide")
    covering = grant(trader, guide)
    worker = Worker(psql, environment, query)

    def answer(output: str):
        return json.loads([line for line in output.splitlines() if line.strip()][-1])

    def as_person(profile: str, sql: str):
        return answer(contexts.runtime(profile, sql))

    def as_worker(sql: str):
        return answer(query(f"SET SESSION AUTHORIZATION preview_runtime;{sql}"))

    def issued(subject: str):
        return query(
            "SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
            f"'{ISSUER}','{subject}','human_interactive','{contexts.tenant}','{contexts.workspace}',NULL,'preview_runtime',60);"
        )

    def ask_sql(
        turn: Turn,
        profile: str = "trader",
        operation: str | None = None,
        scope: str = "api",
        conversation=None,
        agent_id=None,
        version: int = 1,
        question: str = "What does this page show?",
        report=None,
        mode: str = "current",
        context=None,
        frame=None,
        generation=None,
        limit: int = 4000,
        workspace: int = 4,
        deadline: int = 30,
        session: str = "c" * 64,
        ends: str = "clock_timestamp()+interval '30 minutes'",
        runtime: str = "turns_v22",
    ):
        # The asking process names the catalog, the session binding, the token's digest under its worker generation and
        # the runtime set it applies: its version, the question bound, the workspace's turns and the admission deadline.
        return (
            f"assistant.ask_turn({literal(operation or uuid4())},'{scope}',{literal(conversation)},{literal(agent_id or guide['id'])},{version},"
            f"{literal(question)},{literal(json.dumps(REPORT if report is None else report))}::jsonb,'{catalog}','{mode}',{literal(context)},"
            f"{literal(frame)},'{session}',{literal(profile)},{ends},'{turn.digest}',"
            f"{worker.generation if generation is None else generation},'{runtime}',{limit},{workspace},{deadline})"
        )

    def ask(turn: Turn, profile: str = "trader", **request):
        asked = as_person(profile, f"SELECT {ask_sql(turn, profile, **request)}::text;")
        if "turn" in asked:
            turn.id = asked["turn"]["id"]
        return asked

    def refusal(profile: str, code: str, **request):
        sql = f"PERFORM {ask_sql(Turn(), profile, **request)};"
        contexts.runtime(
            profile, expect(sql, code) if code == "42501" else refused(sql, code)
        )

    def pin_sql(
        turn: Turn, pins: dict[str, Any] | None = None, token: bytes | None = None
    ):
        return (
            f"assistant.pin_turn('{turn.id}',{bytea(token or turn.token)},'{EFFECTIVE}',"
            f"{'NULL' if pins is None else literal(json.dumps(pins)) + '::jsonb'})"
        )

    def pin(turn: Turn, profile: str = "trader", **arguments):
        return as_person(profile, f"SELECT {pin_sql(turn, **arguments)}::text;")

    def worker_sql(operation: str, turn: Turn, *arguments, token: bytes | None = None):
        return f"assistant.{operation}('{turn.id}',{bytea(token or turn.token)}{''.join(',' + argument for argument in arguments)})"

    def start(turn: Turn):
        return as_worker(f"SELECT {worker_sql('start_turn', turn)}::text;")

    def open_call(turn: Turn):
        return as_worker(f"SELECT {worker_sql('open_turn_call', turn)}::text;")

    def append(turn: Turn, chunk: str):
        return as_worker(
            f"SELECT {worker_sql('append_turn_text', turn, literal(chunk))}::text;"
        )

    def end(turn: Turn, ending: str = "completed", code: str | None = None):
        return as_worker(
            f"SELECT {worker_sql('end_turn', turn, literal(ending), literal(code))}::text;"
        )

    def write_refused(
        code: str, operation: str, turn: Turn, *arguments, token: bytes | None = None
    ):
        query(
            "SET SESSION AUTHORIZATION preview_runtime;"
            + refused(
                f"PERFORM {worker_sql(operation, turn, *arguments, token=token)};", code
            )
        )

    def worker_refuses(
        operation: str, turn: Turn, *arguments, token: bytes | None = None
    ):
        write_refused(
            "agent_runtime_unavailable", operation, turn, *arguments, token=token
        )

    def close_sql(
        turn: Turn,
        opened: dict[str, Any],
        outcome: str = "succeeded",
        counts: tuple = (120, 0, 0, 40, 0),
        status: str = "recognized",
        stop: str | None = None,
        requests: int | None = None,
        token=None,
    ):
        # A response that completed names the identifier served and how it stopped.
        served = (
            literal(opened["identifier"])
            if outcome in ("succeeded", "usage_unrecognized")
            else "NULL"
        )
        return (
            f"assistant.close_turn_call('{opened['call']}',{bytea(token or turn.token)},'{outcome}',{served},'{status}',{usage(*counts)},"
            f"{literal(stop)},{literal(requests)})"
        )

    def close_call(
        turn: Turn,
        opened,
        outcome: str = "succeeded",
        counts: tuple = (120, 0, 0, 40, 0),
        status: str = "recognized",
        token=None,
        stop: str | None = None,
        requests: int | None = None,
    ):
        # A call that completed ended its turn, unless it stopped otherwise. Answers whether this close recorded the outcome.
        stop = stop or (
            "end_turn" if outcome in ("succeeded", "usage_unrecognized") else None
        )
        return (
            query(
                f"SET SESSION AUTHORIZATION preview_runtime;SELECT {close_sql(turn, opened, outcome, counts, status, stop, requests, token)};"
            )
            == "t"
        )

    def step_sql(
        turn: Turn,
        tool="read_market_data",
        operation=None,
        arguments="{}",
        code=None,
        at=None,
        access=None,
        target=None,
        token=None,
    ):
        """A step answering `turn`'s next tool request.

        Args:
            turn: Running turn whose next tool request the step answers.
            tool: Name of the requested tool.
            operation: Operation the step ran, or None when it ran none.
            arguments: JSON arguments of the request, or None.
            code: Refusal code, or None for a step that succeeded.
            at: SQL expression for when the step's read ran, or None.
            access: What a read ran under, as (function, catalog, permission) tuples or as JSON.
            target: JSON of the navigation target a Navigate step issued.
            token: Fencing token presented instead of the turn's own.

        Returns:
            SQL calling `assistant.record_tool_step` with these values.
        """
        accesses = (
            access
            if isinstance(access, str) or access is None
            else json.dumps(
                [
                    {
                        "access": function,
                        "catalogId": catalog_id,
                        "permission": permission,
                    }
                    for function, catalog_id, permission in access
                ]
            )
        )
        return worker_sql(
            "record_tool_step",
            turn,
            literal(tool),
            literal(operation),
            "NULL" if arguments is None else literal(arguments) + "::jsonb",
            literal(code),
            at or "NULL",
            "NULL" if accesses is None else literal(accesses) + "::jsonb",
            "NULL" if target is None else literal(target) + "::jsonb",
            token=token,
        )

    def read(
        turn: Turn,
        tool: str = "read_market_data",
        access=None,
        code: str | None = None,
        arguments: str = '{"curve":"test_curve"}',
    ):
        """The step of a read that ran under `access`, by default the catalog's market data.

        Args:
            turn: Running turn whose tool request the read answers.
            tool: Name of the requested tool.
            access: What the read ran under, as for `step_sql`.
            code: Refusal code, or None for a read that succeeded.
            arguments: JSON arguments of the request.

        Returns:
            The parsed answer of `record_tool_step`, run as the worker.
        """
        return as_worker(
            f"SELECT {step_sql(turn, tool, 'market_data.curves_v1', arguments, code, 'clock_timestamp()', access or market)}::text;"
        )

    def declined(turn: Turn, code, tool="read_current_page", arguments="{}"):
        """The step of a request refused before any read.

        Args:
            turn: Running turn whose tool request is refused.
            code: Refusal code the step records.
            tool: Name of the refused tool.
            arguments: JSON arguments of the request.

        Returns:
            The parsed answer of `record_tool_step`, run as the worker.
        """
        return as_worker(
            f"SELECT {step_sql(turn, tool, arguments=arguments, code=code)}::text;"
        )

    def step_refused(refusal: str, turn: Turn, **step):
        try:
            query(
                "SET SESSION AUTHORIZATION preview_runtime;"
                + refused(f"PERFORM {step_sql(turn, **step)};", refusal)
            )
        except RuntimeError as error:
            raise AssertionError(f"{step} is not refused {refusal}: {error}") from None

    def stop(turn: Turn, profile: str = "trader", scope: str = "api"):
        return as_person(
            profile, f"SELECT assistant.stop_turn('{scope}','{turn.id}')::text;"
        )["turn"]

    def state(turn: Turn):
        return query(
            f"SELECT state||':'||coalesce(outcome,'-') FROM assistant.turns WHERE id='{turn.id}';"
        )

    def kinds(turn: Turn):
        return query(
            f"SELECT string_agg(kind,',' ORDER BY sequence) FROM assistant.turn_events WHERE turn_id='{turn.id}';"
        )

    def closed(call):
        return query(
            f"SELECT outcome||':'||usage_status FROM assistant.model_call_outcomes WHERE call_id='{call}';"
        )

    def usage_of(turn: Turn):
        return json.loads(
            query(
                f"SELECT payload::text FROM assistant.turn_events WHERE turn_id='{turn.id}' AND kind='usage';"
            )
        )

    def dimensions(turn: Turn):
        """Per usage dimension, the count its calls reported and how many calls left it unknown.

        Args:
            turn: Turn whose usage event is read.

        Returns:
            A (count, unknown calls) pair for uncached input, cache read, cache write, output and reasoning.
        """
        summary = usage_of(turn)
        return [
            (summary[d]["count"], summary[d]["unknownCalls"])
            for d in ("uncachedInput", "cacheRead", "cacheWrite", "output", "reasoning")
        ]

    def ran(turn: Turn, profile: str = "trader", **request):
        """An admitted, pinned and started turn.

        Args:
            turn: Turn to ask, pin and start; receives its id.
            profile: Profile of the person who asks and pins.
            **request: Further `ask_turn` arguments, such as the agent id.

        Returns:
            The worker's answer to starting the turn.
        """
        asked = ask(turn, profile, **request)
        assert "turn" in asked, asked
        pin(turn, profile)
        started = start(turn)
        assert "started" in started, started
        return started

    def contexts_count():
        return int(
            query(
                f"SELECT count(*) FROM assistant.turns WHERE catalog_id='{catalog}' AND input_known_at IS NOT NULL;"
            )
        )

    def current(agent_state: dict[str, Any]):
        return next(
            a for a in admin.call(AGENTS)["agents"] if a["id"] == agent_state["id"]
        )

    def after(change, write):
        """A worker write's answer in a transaction that first makes `change` and then rolls back.

        Args:
            change: SQL run as the owner before the write.
            write: SQL expression of the worker write, run as the runtime.

        Returns:
            The write's parsed answer.
        """
        return answer(
            query(
                f"BEGIN;{change}SET SESSION AUTHORIZATION preview_runtime;SELECT {write}::text;ROLLBACK;"
            )
        )

    def opened_after(change: str, turn: Turn):
        return after(change, worker_sql("open_turn_call", turn))

    def waits(work: Callable[[], Any], operation: str):
        """Starts `work` in a thread and returns once it waits for a lock in `operation`, with the thread and its answer.

        Args:
            work: Call whose result becomes the answer.
            operation: Name of the database function in which `work` waits for a lock.

        Returns:
            The thread and a dict that receives the answer under "answer".
        """
        answers = {}
        thread = threading.Thread(target=lambda: answers.update(answer=work()))
        thread.start()
        waiting(query, 1, operation)
        return thread, answers

    trader_principal, trader_role = (
        principal("trader"),
        query("SELECT id FROM security.roles WHERE code='trader';"),
    )
    provider_id = query(
        f"SELECT provider_id FROM assistant.models WHERE id='{usable}';"
    )

    # Ask (§7.1, §8): a refused ask writes nothing and names what stops it.
    records = query(RECORDS)
    for request in (
        {"operation": "00000000-0000-0000-0000-000000000000"},
        {"scope": "elsewhere"},
        {"version": 0},
        {"question": ""},
        {"question": " padded"},
        {"report": ["not", "an", "object"]},
        {"report": {"page": "x" * 8200}},
        {"mode": "retained"},
        {"context": str(uuid4())},
        {"limit": 0},
        {"workspace": 0},
        {"deadline": 0},
    ):
        refusal("trader", "turn_input", **request)
    for ends in (
        "clock_timestamp()-interval '1 second'",
        "'infinity'",
        "'9999-12-31 00:00:00+00'",
    ):
        contexts.runtime(
            "trader",
            refused(
                f"PERFORM {ask_sql(Turn())};".replace(
                    "clock_timestamp()+interval '30 minutes'", ends
                ),
                "turn_input",
            ),
        )
    refusal("trader", "question_too_long", question="x" * 4001)
    check(
        "an ask names a request identity, a scope, the agent version, a question within its bound, a page report object of at most 8 KiB, "
        "the knowledge to pin, a session ending after now and before 9999-12-31 00:00 UTC, and its runtime set",
        query(RECORDS) == records,
    )
    refusal("viewer", "42501")
    refusal("editor", "agent_not_allowed")
    refusal("trader", "agent_not_allowed", agent_id=str(uuid4()))
    refusal("trader", "agent_not_allowed", version=2)
    draft = fixture.save(guide, usable)
    refusal("trader", "agent_not_allowed", version=2)
    refusal(login("curator"), "grant_permission_missing", version=2)
    refusal("risk", "grant_required")
    refusal("trader", "conversation_not_found", conversation=str(uuid4()))
    refusal("trader", "agent_runtime_unavailable", generation=worker.generation - 1)
    check(
        "an ask needs UseAgents, a version the person may use, every permission it needs, a covering grant, a conversation of theirs and "
        "the worker's current generation",
        query(RECORDS) == records and draft["newest"]["version"] == 2,
    )

    refusal("trader", "agent_runtime_unavailable", runtime="turns_v11")
    refusal("trader", "agent_runtime_unavailable", runtime="turns_v12")
    refusal("trader", "agent_runtime_unavailable", runtime="turns_v13")
    refusal("trader", "agent_runtime_unavailable", runtime="turns_v14")
    refusal("trader", "agent_runtime_unavailable", runtime="turns_v19")
    refusal("trader", "agent_runtime_unavailable", runtime="turns_v15")

    # A turn from ask to completion (§7.4).
    first = Turn()
    asked = ask(first)
    conversation = asked["turn"]["conversationId"]
    check(
        "an admitted ask creates the conversation and the queued turn under the covering grant, with its accepted event, and is answered "
        "as admitted",
        asked.get("admitted") is True
        and asked["turn"]["state"] == "queued"
        and asked["turn"]["ordinal"] == 1
        and asked["turn"]["version"] == 1
        and not asked["turn"]["draft"]
        and query(
            f"SELECT delegation_id||' '||cardinality(included_turns)||' '||generation||' '||token_digest||' '||runtime_set FROM assistant.turns "
            f"WHERE id='{first.id}';"
        )
        == f"{covering['id']} 0 {worker.generation} {first.digest} turns_v22"
        and kinds(first) == "accepted",
        asked,
    )
    records = query(RECORDS)
    operation = query(
        f"SELECT operation_id FROM assistant.turns WHERE id='{first.id}';"
    )
    replayed = ask(Turn(), operation=operation, runtime="turns_v11")
    for request in (
        {"question": "Something else?"},
        {"conversation": conversation},
        {"scope": "exchange"},
        {"mode": "retained", "context": str(uuid4())},
    ):
        refusal("trader", "turn_conflict", operation=operation, **request)
    check(
        "repeating the ask answers with its turn, not as admitted, and writes nothing; any other ask under its identity conflicts",
        replayed == {"turn": asked["turn"]} and query(RECORDS) == records,
        replayed,
    )
    pending_start = as_worker(
        f"BEGIN;SELECT {worker_sql('start_turn', first)}::text;ROLLBACK;"
    )
    check(
        "a turn starts without acquiring financial context",
        pending_start["turn"]["state"] == "running"
        and pending_start["turn"]["context"]["contextId"] is None
        and state(first) == "queued:-",
    )
    contexts.runtime("viewer", expect(f"PERFORM {pin_sql(first)};", "42501"))
    for profile, token in (("risk", None), ("trader", secrets.token_bytes(32))):
        contexts.runtime(
            profile,
            refused(
                f"PERFORM {pin_sql(first, token=token)};", "agent_runtime_unavailable"
            ),
        )
    check(
        "only the asking person presenting its token may record the selected context",
        query(RECORDS) == records,
    )
    before = contexts_count()
    pinned = pin(first)["turn"]
    record = query(
        f"SELECT context_id||' '||(cutoff=input_known_at)||' '||(pins IS NULL) FROM assistant.turns WHERE id='{first.id}';"
    )
    check(
        "working data is recorded once with the turn-owned original cutoff",
        pinned["context"]["contextId"] == record.split()[0]
        and record.endswith("true true")
        and contexts_count() == before + 1,
        record,
    )
    contexts.runtime(
        "trader", refused(f"PERFORM {pin_sql(first)};", "turn_state_conflict")
    )
    check("the pinned record is written once", contexts_count() == before + 1)
    started = start(first)
    check(
        "the worker starts the pinned turn and is given the version, its limits, the question, no earlier turn, and the catalog, pins, "
        "grant and agent principal its reads run under",
        started["turn"]["state"] == "running"
        and started["started"]["instructions"] == "Synthetic agent instructions."
        and started["started"]["limits"]
        == {
            "toolSteps": 8,
            "inputTokens": 200000,
            "outputTokens": 2048,
            "elapsedSeconds": 120,
            "readSeconds": 15,
            "retries": 2,
        }
        and started["started"]["modelId"] == usable
        and started["started"]["earlier"] == []
        and started["turn"]["question"] == "What does this page show?"
        and (
            started["started"]["catalogId"],
            started["started"]["pins"],
            started["started"]["delegationId"],
        )
        == (catalog, None, covering["id"])
        and started["started"]["agentPrincipal"]
        == query(
            f"SELECT principal_id FROM assistant.agents WHERE id='{guide['id']}';"
        ),
        started,
    )
    write_refused("turn_state_conflict", "start_turn", first)
    for operation_name, arguments in (
        ("start_turn", ()),
        ("open_turn_call", ()),
        ("append_turn_text", ("'text'",)),
        ("end_turn", ("'completed'", "NULL")),
        ("end_turn_session", ()),
        ("record_tool_step", DECLINED),
    ):
        worker_refuses(operation_name, first, *arguments, token=secrets.token_bytes(32))
    check("every worker write presents the turn's token", state(first) == "running:-")
    write_refused("turn_state_conflict", "end_turn", first, "'completed'", "NULL")
    # A real predecessor-runtime turn is created through the public entry point with
    # the predecessor core, then the current core is restored. Immutable history is never rewritten.
    signature = "assistant.ask_turn_core(uuid,text,uuid,uuid,integer,text,jsonb,uuid,text,uuid,uuid,text,text,timestamptz,text,bigint,text,integer,integer,integer)"
    check(
        "the admission core cannot bypass the preference entry point",
        query(
            f"SELECT has_function_privilege('preview_runtime','{signature}','EXECUTE');"
        )
        == "f",
    )
    admission = query(f"SELECT pg_get_functiondef('{signature}'::regprocedure);")
    assert admission.count("runtime_set NOT IN('turns_v22','turns_v23')") == 1
    legacy_person = persona("legacy_plan", ["trader"])
    grant(legacy_person, guide)
    legacy_plan_turn = Turn()
    try:
        query(
            admission.replace(
                "runtime_set NOT IN('turns_v22','turns_v23')",
                "runtime_set<>'turns_v19'",
            )
        )
        legacy_admitted = ask(
            legacy_plan_turn, profile=login("legacy_plan"), runtime="turns_v19"
        )
        assert legacy_admitted.get("admitted") is True, legacy_admitted
    finally:
        query(admission)
    pin(legacy_plan_turn, profile=login("legacy_plan"))
    start(legacy_plan_turn)

    def stored_plan_write(turn: Turn):
        plan = query(
            f"SELECT jsonb_build_object('pageReport',page_report,'context',jsonb_build_object('mode',knowledge_mode,'contextId',context_id,'frameId',frame_id),"
            f"'steps',jsonb_build_array(jsonb_build_object('kind','say','page',page_report->>'page','text','Synthetic runtime guard')))::text FROM assistant.turns WHERE id='{turn.id}';"
        )
        return worker_sql(
            "record_tool_step",
            turn,
            "'present_walkthrough'",
            "'workspace.walkthrough_v1'",
            "'{}'::jsonb",
            "NULL",
            "clock_timestamp()",
            "'[]'::jsonb",
            "NULL",
            literal(plan) + "::jsonb",
        )

    records_before_guard = query(RECORDS)
    # This rollback-only delegate distinguishes the runtime guard from later tool/state checks.
    query(
        "BEGIN;CREATE OR REPLACE FUNCTION assistant.record_tool_step(turn uuid,token bytea,tool text,operation text,input jsonb,code text,read_at timestamptz,access jsonb,target jsonb) "
        "RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog AS $$BEGIN RAISE EXCEPTION 'runtime_delegate_reached';END$$;"
        "SET SESSION AUTHORIZATION preview_runtime;"
        + refused(f"PERFORM {stored_plan_write(first)};", "runtime_delegate_reached")
        + refused(f"PERFORM {stored_plan_write(legacy_plan_turn)};", "turn_input")
        + "ROLLBACK;"
    )
    check(
        "stored walkthrough writes admit v20 and refuse a legitimately admitted v19 turn before the delegate, without changing history",
        query(RECORDS) == records_before_guard
        and query(
            f"SELECT runtime_set FROM assistant.turns WHERE id='{legacy_plan_turn.id}';"
        )
        == "turns_v19",
    )
    stop(legacy_plan_turn, profile=login("legacy_plan"))
    end(legacy_plan_turn, "failed", "request_cancelled")
    opened = open_call(first)["opened"]
    attestation = query(
        f"SELECT credential_version||' '||terms_version FROM assistant.current_attestation('{provider_id}');"
    )
    check(
        "a running turn's call pins the model's capability version, the attested key and terms and the price in force, as its first attempt "
        "after the conversation's latest event",
        opened["attempt"] == 1
        and opened["identifier"] == f"model-turn-usable-{stamp}"
        and opened["maxOutputTokens"] == 2048
        and str(opened["credentialVersion"]) == attestation.split()[0]
        and query(
            f"SELECT turn_id||' '||attempt||' '||model_version||' '||credential_version||' '||terms_version||' '||price_sequence||' '||after_sequence"
            f"||' '||(operation_id IS NULL AND actor_id IS NULL AND token_digest IS NULL) FROM assistant.model_calls WHERE id='{opened['call']}';"
        )
        == f"{first.id} 1 {fixture.version_of(usable)} {attestation} 1 1 true",
        opened,
    )
    write_refused("turn_state_conflict", "open_turn_call", first)
    write_refused(
        "turn_state_conflict", "end_turn", first, "'failed'", "'limit_elapsed'"
    )
    for chunk in ("", "x" * 2049):
        write_refused("turn_input", "append_turn_text", first, literal(chunk))
    check(
        "one call at a time, no turn ends while it is open, and answer text comes in chunks of 1 to 2,048 bytes"
    )
    query(
        "SET SESSION AUTHORIZATION preview_runtime;"
        + refused(
            f"PERFORM assistant.close_test('{opened['call']}',{bytea(first.token)},'succeeded','model-turn-usable-{stamp}','recognized',{usage(1, 0, 0, 1, 0)});",
            "agent_runtime_unavailable",
        )
    )
    check(
        "a provider test's close refuses a turn's call, even with the turn's token",
        closed(opened["call"]) == "",
    )
    appended = append(first, "The page shows ")
    append(first, "test_curve.")
    records = query(RECORDS)
    for target, token in (
        (opened, secrets.token_bytes(32)),
        ({"call": str(uuid4()), "identifier": None}, None),
    ):
        query(
            "SET SESSION AUTHORIZATION preview_runtime;"
            + refused(
                f"PERFORM assistant.close_turn_call('{target['call']}',{bytea(token or first.token)},'succeeded','model-turn-usable-{stamp}',"
                f"'recognized',{usage(120, 0, 0, 40, 0)},'end_turn',NULL);",
                "agent_runtime_unavailable",
            )
        )
    check(
        "a close without the turn's token, or of an unknown call, is refused and writes nothing",
        query(RECORDS) == records,
    )
    closes = (
        close_call(first, opened),
        close_call(first, opened, "model_provider_transport", UNKNOWN, "unknown"),
    )
    ended = end(first)["turn"]
    summary = usage_of(first)
    check(
        "a completed turn keeps its answer and closes with its usage and cost, then its terminal event; a second close records nothing",
        closes == (True, False)
        and appended["sequence"] == 2
        and ended["state"] == "completed"
        and ended["answer"] == "The page shows test_curve."
        and not ended["incomplete"]
        and closed(opened["call"]) == "succeeded:recognized"
        and query(
            f"SELECT string_agg(kind||':'||sequence,',' ORDER BY sequence) FROM assistant.turn_events WHERE conversation_id='{conversation}';"
        )
        == "accepted:1,text:2,text:3,usage:4,completed:5"
        and summary["calls"] == 1
        and summary["uncachedInput"] == {"count": 120, "unknownCalls": 0}
        and summary["output"] == {"count": 40, "unknownCalls": 0}
        and summary["cost"]
        == [
            {
                "currency": {
                    "catalogId": manifest["referenceCatalogId"],
                    "revisionId": manifest["referenceRevisionId"],
                    "code": "usd",
                },
                "amount": "0.00054288",
                "unpricedCalls": 0,
            }
        ],
        summary,
    )
    write_refused("turn_state_conflict", "append_turn_text", first, "'more'")
    write_refused(
        "turn_state_conflict", "end_turn", first, "'failed'", "'limit_elapsed'"
    )
    write_refused("turn_state_conflict", "open_turn_call", first)
    check(
        "an ended turn takes no further write, and Stop answers it as it ended",
        stop(first)["state"] == "completed",
    )

    # An identical ask sent while its original still runs waits for it and answers with its turn; one whose authority
    # lapses while it waits is refused at its recheck.
    original, operation = Turn(), str(uuid4())
    thread, answers = holding(
        psql,
        environment,
        f"SET SESSION AUTHORIZATION preview_runtime;SELECT security.use_context('{issued('trader')}');"
        f"SELECT {ask_sql(original, operation=operation)}",
        lambda: waits(lambda: ask(Turn(), operation=operation), "ask_turn"),
        ending="COMMIT",
    )
    thread.join(timeout=15)
    original.id = answers["answer"]["turn"]["id"]
    check(
        "an identical ask sent while its original still runs waits for it and answers with its turn, not as admitted",
        query(
            f"SELECT count(*)||' '||max(token_digest) FROM assistant.turns WHERE operation_id='{operation}';"
        )
        == f"1 {original.digest}"
        and "admitted" not in answers["answer"],
        answers,
    )
    lapsed = contexts.expiring(
        psql,
        environment,
        "context",
        f"SELECT 1 FROM security.principals WHERE id='{trader_principal}' FOR NO KEY UPDATE",
        f"SELECT {ask_sql(Turn(), operation=operation)};",
        subject="trader",
    )
    check(
        "a repeat whose authority lapses while it waits for its original is refused at its recheck",
        lapsed_in(lapsed, "ask_turn"),
        lapsed,
    )
    end(original, "failed", "request_cancelled")

    # A follow-up includes every earlier turn (§7.6); a conversation is its owner's, in its scope, with its agent, which an
    # ask checks before admission (§8), so its refusal never waits for the workspace's admission.
    other_guide = agent("other guide")
    grant(trader, other_guide)
    admission = f"SELECT pg_advisory_xact_lock(730849161,hashtext('{contexts.tenant}{contexts.workspace}'))"

    def unadmitted(profile: str, code: str, **request):
        contexts.runtime(
            profile,
            "SET LOCAL lock_timeout='1s';"
            + refused(f"PERFORM {ask_sql(Turn(), profile, **request)};", code),
        )

    holding(
        psql,
        environment,
        admission,
        lambda: (
            unadmitted("trader", "conversation_not_found", conversation=str(uuid4())),
            unadmitted(
                "trader",
                "conversation_agent_mismatch",
                conversation=conversation,
                agent_id=other_guide["id"],
            ),
            unadmitted(
                "trader",
                "conversation_not_found",
                conversation=conversation,
                scope="exchange",
            ),
            unadmitted("risk", "conversation_not_found", conversation=conversation),
        ),
    )
    follow = Turn()
    followed = ran(follow, conversation=conversation, question="And the cutoff?")
    check(
        "a follow-up in the same conversation includes the earlier turn with its answer, pinned context and ending, and an unknown "
        "conversation, another person's, one in another scope or one with another agent is refused before admission",
        followed["turn"]["ordinal"] == 2
        and [
            (e["ordinal"], e["answer"], e["state"])
            for e in followed["started"]["earlier"]
        ]
        == [(1, "The page shows test_curve.", "completed")]
        and followed["started"]["earlier"][0]["context"]["mode"] == "current",
        followed,
    )

    # Admission (§7.4): one active turn per person and the workspace's limit, once admission has ended what is stuck;
    # those endings stand when the ask is then refused.
    quitter = persona("quitter", ["trader"])
    for session in (risk, analyst, quitter):
        grant(session, guide)
    busy = ask(Turn(), conversation=conversation, question="Another one?")
    held = Turn()
    admitted = ask(held, "risk")
    capped = ask(Turn(), login("analyst"), workspace=2)
    check(
        "a person with an active turn is refused another, and an ask past the workspace limit is refused, counting every active turn",
        busy == {"refused": "turn_active"}
        and "turn" in admitted
        and capped == {"refused": "workspace_turn_limit"},
        (busy, capped),
    )
    time.sleep(1.2)
    late = Turn()
    admitted = ask(late, login("analyst"), workspace=2, deadline=1)
    contexts.runtime(
        "risk", refused(f"PERFORM {pin_sql(held)};", "turn_state_conflict")
    )
    check(
        "admission fails a turn still unpinned at the deadline with ask_incomplete, freeing its slot, and its record is then refused",
        "turn" in admitted
        and state(held) == "failed:ask_incomplete"
        and kinds(held) == "accepted,usage,failed"
        and state(follow) == "running:-",
        admitted,
    )
    quitting = Turn()
    ask(quitting, login("quitter"))
    stop(quitting, login("quitter"))
    quick = agent("quick guide", elapsedSeconds=1, readSeconds=1)
    grant(risk, quick)
    stuck = Turn()
    ran(stuck, "risk", agent_id=quick["id"])
    time.sleep(2.2)
    kept = ask(Turn(), deadline=1)
    check(
        "admission interrupts a turn past its elapsed limit and the deadline, fails one still unpinned and ends cancelled one whose cancel "
        "was requested before its record, and those endings stand when the ask is then refused",
        kept == {"refused": "turn_active"}
        and state(stuck) == "interrupted:-"
        and kinds(stuck) == "accepted,usage,interrupted"
        and state(late) == "failed:ask_incomplete"
        and state(quitting) == "cancelled:-"
        and state(follow) == "running:-",
        kept,
    )

    # A turn's call (§7.5): retried only after a transport failure or overload, as the next attempt within the
    # version's retries, while its input is known and it published nothing; tools bring further calls.
    attempts = []
    for outcome in (
        "model_provider_transport",
        "model_provider_overloaded",
        "model_provider_overloaded",
    ):
        attempts.append(open_call(follow)["opened"])
        close_call(follow, attempts[-1], outcome, NOTHING)
    write_refused("retry_not_allowed", "open_turn_call", follow)
    write_refused("turn_state_conflict", "end_turn", follow, "'completed'", "NULL")
    end(follow, "failed", "model_provider_overloaded")
    check(
        "a transport failure or overload is retried as the next attempt up to the version's retries, and a turn completes only after its "
        "call completed",
        [a["attempt"] for a in attempts] == [1, 2, 3]
        and state(follow) == "failed:model_provider_overloaded",
    )
    for outcome, counts, status in (
        ("model_provider_rate_limited", NOTHING, "recognized"),
        ("model_provider_transport", UNKNOWN, "unknown"),
    ):
        turn = Turn()
        ran(turn)
        close_call(turn, open_call(turn)["opened"], outcome, counts, status)
        write_refused("retry_not_allowed", "open_turn_call", turn)
        end(turn, "failed", outcome)
    unknown = usage_of(turn)
    check(
        "no other failure is retried, nor one whose input is unknown, whose counts stay unknown and leave the cost unpriced",
        unknown["uncachedInput"] == {"count": 0, "unknownCalls": 1}
        and unknown["cost"][0]["amount"] is None
        and unknown["cost"][0]["unpricedCalls"] == 1,
        unknown,
    )
    published = Turn()
    ran(published)
    opened = open_call(published)["opened"]
    append(published, "Partial ")
    close_call(published, opened, "model_provider_transport", NOTHING)
    write_refused("turn_state_conflict", "append_turn_text", published, "'late'")
    write_refused("retry_not_allowed", "open_turn_call", published)
    failed = end(published, "failed", "model_provider_stream_interrupted")["turn"]
    check(
        "text comes only from the call in flight, a failed call that published text is not retried, and a turn failing after text "
        "keeps it, marked incomplete",
        failed["incomplete"]
        and failed["answer"] == "Partial "
        and failed["outcome"] == "model_provider_stream_interrupted",
        failed,
    )
    unrecognized = Turn()
    ran(unrecognized)
    close_call(
        unrecognized,
        open_call(unrecognized)["opened"],
        "usage_unrecognized",
        (120, 0, 0, 40, 0),
        "unrecognized",
    )
    write_refused("retry_not_allowed", "open_turn_call", unrecognized)
    completed = end(unrecognized)["turn"]
    summary = usage_of(unrecognized)
    check(
        "no call follows a response with unrecognized usage, which completes its turn, and a turn's usage never counts unrecognized "
        "usage, leaving its cost unpriced",
        completed["state"] == "completed"
        and all(
            summary[d] == {"count": 0, "unknownCalls": 1}
            for d in ("uncachedInput", "cacheRead", "cacheWrite", "output", "reasoning")
        )
        and summary["cost"][0]["amount"] is None,
        summary,
    )
    summed = Turn()
    ran(summed)
    close_call(
        summed,
        open_call(summed)["opened"],
        "model_provider_overloaded",
        (100, 50, 25, 0, 0),
    )
    close_call(summed, open_call(summed)["opened"])
    write_refused("retry_not_allowed", "open_turn_call", summed)
    end(summed)
    summary = usage_of(summed)
    check(
        "no call follows a completed response, and a turn's usage sums each dimension over its calls and its cost per currency",
        summary["calls"] == 2
        and [
            summary[d]["count"]
            for d in ("uncachedInput", "cacheRead", "cacheWrite", "output")
        ]
        == [220, 50, 25, 40]
        and summary["cost"][0]["amount"] == "0.000729395",
        summary,
    )
    bounded_agent = agent("bounded", inputTokens=100)
    grant(trader, bounded_agent)
    bounded = Turn()
    ran(bounded, agent_id=bounded_agent["id"])
    close_call(
        bounded,
        open_call(bounded)["opened"],
        "model_provider_overloaded",
        (60, 20, 20, 5, 0),
    )
    close_call(
        bounded,
        open_call(bounded)["opened"],
        "model_provider_transport",
        (0, 0, 1, 0, 0),
    )
    over = open_call(bounded)
    check(
        "a retry opens while the input its earlier attempts reported is within the version's limit, and once that input exceeds it "
        "the turn ends limit_input_tokens instead",
        "opened" not in over and state(bounded) == "failed:limit_input_tokens",
        over,
    )
    callless = Turn()
    ran(callless)
    write_refused("turn_state_conflict", "end_turn", callless, "'completed'", "NULL")
    end(callless, "failed", "request_cancelled")
    check("a turn without a call never completes")

    # What stops a call (§7.1): a changed capability version, a price withdrawn, an unqualified model or provider.
    def subject(name: str):
        """A model of its own and an agent on it, granted to the trader.

        Args:
            name: Distinguishes the model's and agent's synthetic names.

        Returns:
            The model id and the published agent's state.
        """
        model_id = fixture.model(f"model-turn-{name}-{stamp}")
        agent_state = agent(name, model_id)
        grant(trader, agent_state)
        return model_id, agent_state

    changing, changing_agent = subject("changing")
    changed = Turn()
    ran(changed, agent_id=changing_agent["id"])
    fixture.edit(changing)
    refused_call = open_call(changed)
    refusal("trader", "model_changed", agent_id=changing_agent["id"])
    check(
        "the call after the model's capability version changed opens nothing and ends the turn model_changed, and an ask is refused so",
        "opened" not in refused_call and state(changed) == "failed:model_changed",
        refused_call,
    )
    withdrawn, withdrawn_agent = subject("withdrawn")
    unpriced = Turn()
    ran(unpriced, agent_id=withdrawn_agent["id"])
    query(
        f"INSERT INTO assistant.price_revisions VALUES('{withdrawn}',2,'withdrawal',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,"
        f"'2020-06-01',NULL,'{contexts.administrator}',clock_timestamp());"
    )
    refused_call = open_call(unpriced)
    refusal("trader", "model_unpriced", agent_id=withdrawn_agent["id"])
    check(
        "the call after its price was withdrawn opens nothing and ends the turn model_unpriced, and an ask is refused so",
        "opened" not in refused_call and state(unpriced) == "failed:model_unpriced",
        refused_call,
    )
    for setup, code in (
        (
            "DELETE FROM assistant.adapter_mappings WHERE vendor='anthropic';",
            "model_unqualified",
        ),
        (
            (
                f"INSERT INTO assistant.credentials SELECT '{provider_id}',max(version)+1,'\\x{'00' * 12}','\\x{'00' * 8}','\\x{'00' * 16}','0009',"
                f"'{contexts.administrator}',clock_timestamp() FROM assistant.credentials WHERE provider_id='{provider_id}';"
            ),
            "model_provider_unqualified",
        ),
    ):
        contexts.rolled_back(
            setup,
            "trader",
            "human_interactive",
            contexts.workspace,
            "NULL",
            refused(f"PERFORM {ask_sql(Turn())};", code),
        )
    check(
        "an ask is refused while the model's mapping or the provider's current key is unqualified"
    )

    # Each part of the owner's current authority (§7.1), lost on its own in a transaction that then rolls back, ends the
    # turn access_changed at its next call, though nothing requested its cancel.
    checked = Turn()
    ran(checked)
    guide_principal = query(
        f"SELECT principal_id FROM assistant.agents WHERE id='{guide['id']}';"
    )
    membership = (
        "UPDATE security.workspace_memberships SET enabled=false WHERE(tenant_id,workspace_id,principal_id)="
        f"('{contexts.tenant}','{contexts.workspace}','{{}}');"
    )
    stand_in = str(uuid4())
    losses = {
        f"their {permission}": f"DELETE FROM security.role_permissions WHERE role_id='{trader_role}' AND permission='{permission}';"
        for permission in ("UseAgents", "CreateDelegations", "ReadTrades")
    }
    losses |= {
        "an allowed role, every permission kept": (
            f"INSERT INTO security.roles(id,code,name) VALUES('{stand_in}','synthetic_turn_stand_in','Synthetic stand-in');"
            f"INSERT INTO security.role_permissions SELECT '{stand_in}',permission FROM security.role_permissions WHERE role_id='{trader_role}';"
            f"INSERT INTO security.role_grants VALUES(gen_random_uuid(),'{trader_principal}','{stand_in}','{contexts.tenant}','{contexts.workspace}',{WINDOW},false);"
            f"UPDATE security.role_grants SET revoked=true WHERE principal_id='{trader_principal}' AND role_id='{trader_role}';"
        ),
        "their principal": f"UPDATE security.principals SET enabled=false WHERE id='{trader_principal}';",
        "their membership": membership.format(trader_principal),
        "the grant's term": f"UPDATE security.agent_delegations SET granted_to=clock_timestamp() WHERE id=(SELECT delegation_id FROM assistant.turns WHERE id='{checked.id}');",
        "the agent's membership": membership.format(guide_principal),
    }
    outcomes = {loss: opened_after(change, checked) for loss, change in losses.items()}
    check(
        "the call after its owner lost any part of their authority opens nothing and ends the turn access_changed: their UseAgents, "
        "CreateDelegations or a permission the version needs, an allowed role, their principal or membership, the term of its grant, "
        "the agent's membership",
        "opened" in opened_after("", checked)
        and all(
            "opened" not in outcome and outcome["turn"]["outcome"] == "access_changed"
            for outcome in outcomes.values()
        )
        and state(checked) == "running:-",
        outcomes,
    )
    end(checked, "failed", "request_cancelled")

    # A draft turn runs while its owner manages agents, and a later save never fails it; nor does a later Publish fail a
    # published version's turn.
    manager = persona("manager", ["trader", "access_administrator"])
    manager.call(
        f"{GRANTS}/grant",
        {"operationId": str(uuid4()), "agentId": guide["id"], "version": 2},
    )
    drafted = Turn()
    started = ran(drafted, login("manager"), version=2)
    fixture.save(current(guide), usable)
    opened = open_call(drafted)["opened"]
    close_call(drafted, opened, "model_provider_overloaded", NOTHING)
    unmanaged = opened_after(
        "DELETE FROM security.role_permissions WHERE role_id=(SELECT id FROM security.roles WHERE code='access_administrator') "
        "AND permission='ManageAgents';",
        drafted,
    )
    end(drafted, "failed", "request_cancelled")
    evolving = agent("evolving")
    grant(trader, evolving)
    published_turn = Turn()
    ran(published_turn, agent_id=evolving["id"])
    fixture.publish(fixture.save(current(evolving), usable))
    kept = open_call(published_turn)
    close_call(published_turn, kept["opened"], "model_provider_overloaded", NOTHING)
    end(published_turn, "failed", "request_cancelled")
    check(
        "a draft turn is admitted to a person who manages agents and runs while they do, after a later save, and a later Publish never "
        "fails a published version's turn",
        started["turn"]["draft"]
        and "opened" not in unmanaged
        and unmanaged["turn"]["outcome"] == "access_changed"
        and "opened" in kept,
        (started["turn"], unmanaged, kept),
    )

    # The publication recheck (§7.1): an append waits for a revocation in progress and, once it commits, publishes
    # nothing; the worker then closes its call with the usage it has and ends the turn.
    def muted(name: str, revocation: Callable[[Any], str]):
        session = persona(name, ["trader"])
        granted = grant(session, guide)
        turn = Turn()
        ran(turn, login(name))
        opened = open_call(turn)["opened"]
        append(turn, "Before ")
        thread, answers = holding(
            psql,
            environment,
            "SELECT 1 FROM security.epoch WHERE id=true FOR UPDATE",
            lambda: waits(lambda: append(turn, "after."), "append_turn_text"),
            ending=revocation(granted) + ";COMMIT",
        )
        thread.join(timeout=15)
        return turn, opened, answers["answer"]

    lost, opened, refusal_answer = muted(
        "silenced",
        lambda granted: (
            f"UPDATE security.role_grants SET revoked=true WHERE principal_id='{principal(login('silenced'))}'"
        ),
    )
    silenced = principal(login("silenced"))
    query(
        f"INSERT INTO security.role_grants VALUES(gen_random_uuid(),'{silenced}','{trader_role}','{contexts.tenant}','{contexts.workspace}',{WINDOW},false);"
    )
    again, unstopped = append(lost, "after."), stop(lost, login("silenced"))
    # The stream ended normally, and the worker asks to complete.
    closes = close_call(lost, opened, counts=(120, 0, 0, 40, None))
    ended = end(lost)["turn"]
    check(
        "an append waiting for a role revocation in progress publishes nothing once it commits and answers refused access_changed, and "
        "the turn records it: with the role granted again a later append is refused too and a Stop requests nothing, and the turn fails "
        "access_changed whatever the worker asks, keeping the text published before, marked incomplete, and the usage the call reported",
        refusal_answer.get("refused") == "access_changed"
        and "sequence" not in refusal_answer
        and refusal_answer["turn"]["state"] == "running"
        and again.get("refused") == "access_changed"
        and "sequence" not in again
        and unstopped["state"] == "running"
        and closes
        and (ended["state"], ended["outcome"], ended["answer"], ended["incomplete"])
        == ("failed", "access_changed", "Before ", True)
        and dimensions(lost) == [(120, 0), (0, 0), (0, 0), (40, 0), (0, 1)],
        (refusal_answer, again, unstopped, ended, usage_of(lost)),
    )
    revoked, opened, cancelled_answer = muted(
        "revoked",
        lambda granted: (
            f"UPDATE security.agent_delegations SET revoked=true WHERE id='{granted['id']}'"
        ),
    )
    close_call(revoked, opened, "cancelled", (120, 0, 0, None, None), "unknown")
    ended = end(revoked, "failed", "model_provider_transport")["turn"]
    check(
        "an append waiting for a grant revocation in progress, which cancels its turn, publishes nothing once it commits and answers the "
        "cancel requested, and the turn ends cancelled access_changed whatever the worker reports",
        "sequence" not in cancelled_answer
        and cancelled_answer["turn"]["state"] == "cancel_requested"
        and (ended["state"], ended["outcome"], ended["answer"])
        == ("cancelled", "access_changed", "Before "),
        (cancelled_answer, ended),
    )
    grant(persona("finishing", ["trader"]), guide)
    finishing = Turn()
    ran(finishing, login("finishing"))
    opened = open_call(finishing)["opened"]
    append(finishing, "Done.")
    close_call(finishing, opened)
    query(
        f"UPDATE security.role_grants SET revoked=true WHERE principal_id='{principal(login('finishing'))}';"
    )
    finished = end(finishing)["turn"]
    check(
        "a turn whose call completed completes after its owner lost their role, as its terminal event carries no business data and "
        "skips the publication recheck",
        (finished["state"], finished["answer"]) == ("completed", "Done."),
        finished,
    )
    # A refused first append leaves no text to stop a retry, so the next open meets the recorded refusal first.
    grant(persona("refusing", ["trader"]), bounded_agent)
    refusing = Turn()
    ran(refusing, login("refusing"), agent_id=bounded_agent["id"])
    opened = open_call(refusing)["opened"]
    query(
        f"UPDATE security.role_grants SET revoked=true WHERE principal_id='{principal(login('refusing'))}';"
    )
    hidden = append(refusing, "Hidden.")
    close_call(refusing, opened, "model_provider_overloaded", (60, 20, 21, 0, 0))
    reopened = open_call(refusing)
    check(
        "after a refused first append, the next open fails the turn access_changed, though the call closed retryable over the input limit",
        hidden.get("refused") == "access_changed"
        and "opened" not in reopened
        and state(refusing) == "failed:access_changed",
        (hidden, reopened),
    )

    # Cancellation (§7.4, §7.5): Stop and every source that cancels move a turn to cancel requested and tell the worker;
    # no content is published after it, the worker closes its call with the usage it has, and its next write ends the
    # turn cancelled.
    listener = subprocess.Popen(
        psql,
        env=environment,
        stdin=subprocess.PIPE,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        text=True,
    )
    listener.stdin.write("LISTEN assistant_turn_cancel;\n\\echo LISTENING\n")
    listener.stdin.flush()
    while listener.stdout.readline().strip() != "LISTENING":
        assert listener.poll() is None, listener.stderr.read()
    stopped = Turn()
    ran(stopped)
    opened = open_call(stopped)["opened"]
    for profile, scope, turn_id in (
        ("risk", "api", stopped.id),
        ("trader", "api", str(uuid4())),
        ("trader", "exchange", stopped.id),
    ):
        contexts.runtime(
            profile,
            refused(
                f"PERFORM assistant.stop_turn('{scope}','{turn_id}');", "turn_not_found"
            ),
        )
    requested = stop(stopped)
    unpublished = append(stopped, "More.")
    write_refused("turn_state_conflict", "end_turn", stopped, "'completed'", "NULL")
    write_refused("turn_state_conflict", "start_turn", stopped)
    close_call(stopped, opened, "cancelled", (120, 0, 0, None, None), "unknown")
    ended = end(stopped)["turn"]
    check(
        "Stop is its owner's alone, in the scope, and requests the cancel once; no text is published after it; once the worker closed the "
        "call, its next write ends the turn cancelled without a code, whatever it asked, counting what the call reported and no more",
        requested["state"] == "cancel_requested"
        and requested["cancelRequestedAt"]
        and "sequence" not in unpublished
        and unpublished["turn"]["state"] == "cancel_requested"
        and stop(stopped) == {**ended, "hidden": None}
        and "hidden" not in ended
        and (ended["state"], ended["outcome"]) == ("cancelled", None)
        and closed(opened["call"]) == "cancelled:unknown"
        and kinds(stopped) == "accepted,usage,cancelled"
        and dimensions(stopped) == [(120, 0), (0, 0), (0, 0), (0, 1), (0, 1)],
        (ended, usage_of(stopped)),
    )
    early = Turn()
    ask(early)
    stop(early)
    unpinned = pin(early)["turn"]
    later = Turn()
    ask(later)
    pin(later)
    stop(later)
    unstarted = start(later)
    check(
        "a record write or start that finds the cancel requested ends the turn cancelled instead",
        (unpinned["state"], unpinned["context"]["contextId"]) == ("cancelled", None)
        and "started" not in unstarted
        and unstarted["turn"]["state"] == "cancelled",
        (unpinned, unstarted),
    )
    ending = Turn()
    ran(ending)
    requested = as_worker(f"SELECT {worker_sql('end_turn_session', ending)}::text;")[
        "turn"
    ]
    refused_call = open_call(ending)
    check(
        "the asking session's end requests the cancel, and the next write ends the turn cancelled with session_ended",
        requested["state"] == "cancel_requested"
        and "opened" not in refused_call
        and state(ending) == "cancelled:session_ended",
        refused_call,
    )
    cancels = [stopped.id, early.id, later.id, ending.id]

    def cancelled_by(source: Callable[..., Any], agent_id=None):
        """Runs `source` while a trader turn runs: the cancel it requests and how the worker's next call then ends the turn.

        Args:
            source: Action expected to request the cancel.
            agent_id: Agent the turn runs, or None for the guide.

        Returns:
            The turn's state and cancel code after `source`, its state and outcome after the next call, and whether
            that call opened.
        """
        turn = Turn()
        ran(turn, agent_id=agent_id)
        source()
        requested = query(
            f"SELECT state||':'||coalesce(cancel_code,'-') FROM assistant.turns WHERE id='{turn.id}';"
        )
        refused_call = open_call(turn)
        cancels.append(turn.id)
        return (
            requested,
            f"{refused_call['turn']['state']}:{refused_call['turn']['outcome']}",
            "opened" in refused_call,
        )

    _, retiring = subject("retiring")
    disabled, disabling = subject("disabling")
    raced_model, racing = subject("racing")
    observed = {
        "Disable of its provider": cancelled_by(
            lambda: fixture.provider_change("disable")
        )
    }
    refusal("trader", "model_provider_disabled")
    fixture.provider_change("enable")
    observed["a key replacing its provider's"] = cancelled_by(fixture.replace_key)
    refusal("trader", "model_provider_disabled")
    fixture.qualify()
    bystander = Turn()
    ran(bystander, "risk")
    observed["Disable of its model"] = cancelled_by(
        lambda: admin.call(
            f"{MODELS}/disable", model_command(disabled, fixture.row_version(disabled))
        ),
        disabling["id"],
    )
    refusal("trader", "model_disabled", agent_id=disabling["id"])
    observed["Retire of its agent"] = cancelled_by(
        lambda: admin.call(
            f"{AGENTS}/retire",
            {
                "operationId": str(uuid4()),
                "agentId": retiring["id"],
                "expectedVersion": current(retiring)["version"],
            },
        ),
        retiring["id"],
    )
    refusal("trader", "agent_retired", agent_id=retiring["id"])
    observed["Revoke of its grant"] = cancelled_by(
        lambda: trader.call(
            f"{GRANTS}/revoke", {"operationId": str(uuid4()), "grantId": covering["id"]}
        )
    )
    refusal("trader", "grant_required")
    grant(trader, guide)
    observed["a grant replacing its own"] = cancelled_by(lambda: grant(trader, guide))
    codes = {
        "Disable of its provider": "model_provider_disabled",
        "a key replacing its provider's": "model_provider_disabled",
        "Disable of its model": "model_disabled",
        "Retire of its agent": "agent_retired",
        "Revoke of its grant": "access_changed",
        "a grant replacing its own": "access_changed",
    }
    check(
        "Disable of the provider or a key replacing its own, Disable of the model, Retire of the agent and Revoke or replacement of the "
        "grant each request the cancel of a turn they affect with their code, the next call ends it cancelled so and opens nothing, and "
        "while the cause stands an ask is refused for it",
        all(
            observed[name] == (f"cancel_requested:{code}", f"cancelled:{code}", False)
            for name, code in codes.items()
        ),
        observed,
    )
    check("a source cancels only the turns it affects", state(bystander) == "running:-")
    end(bystander, "failed", "request_cancelled")

    # A hosted ask (§11) binds the sign-in session its request context was issued for, ending no later than it, and revoking
    # that session cancels its turns session_ended in the revoking transaction, however it is revoked.
    hosted_issuer = "https://hosted.synthetic.invalid/local"

    def hosted_account(name: str):
        """A hosted account holding the trader role, with a password it can sign in with, that has granted the guide.

        Args:
            name: Distinguishes the account's synthetic login and display name.

        Returns:
            The account's principal id.
        """
        person = str(uuid4())
        query(
            f"INSERT INTO security.principals VALUES('{person}','human',true);"
            f"INSERT INTO security.identity_bindings VALUES('{hosted_issuer}','{person}','{person}','human_interactive');"
            f"INSERT INTO security.workspace_memberships VALUES('{contexts.tenant}','{contexts.workspace}','{person}','hosted_{name}_{stamp}',"
            f"'Synthetic hosted {name}',true,1);"
            f"INSERT INTO security.role_grants SELECT gen_random_uuid(),'{person}',id,'{contexts.tenant}','{contexts.workspace}',clock_timestamp(),"
            "'9999-12-31',false FROM security.roles WHERE code='trader';"
            "INSERT INTO security.hosted_accounts(principal_id,issuer,tenant_id,workspace_id,login,password_hash,credential_version) "
            f"VALUES('{person}','{hosted_issuer}','{contexts.tenant}','{contexts.workspace}','hosted_{name}_{stamp}','synthetic_hash',1);"
        )
        as_hosted(
            signed_in(person),
            f"SELECT assistant.grant_agent('{uuid4()}','{guide['id']}',1,90);",
            "assistant.use_grant_admission",
        )
        return person

    def signed_in(person: str):
        """A new sign-in session of the account, as its digest: the authenticator finishes a verified login, as the API does.

        Args:
            person: Principal id of the hosted account.

        Returns:
            The new session's token digest.
        """
        digest = secrets.token_hex(32)
        version, password_hash = query(
            f"SELECT credential_version||' '||password_hash FROM security.hosted_accounts WHERE principal_id='{person}';"
        ).split()
        assert (
            query(
                "SET SESSION AUTHORIZATION preview_authenticator;"
                f"SELECT security.finish_hosted_login('{person}',{version},'{password_hash}',true,'{digest}');"
            )
            == person
        )
        return digest

    def as_hosted(digest: str, sql: str, admission: str = "security.use_context"):
        token = query(
            f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_hosted_context('{digest}','preview_runtime');"
        )
        return query(
            f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT {admission}('{token}');SELECT security.require_hosted_session();{sql}COMMIT;"
        )

    def session_end(digest: str):
        return query(
            f"SELECT expires_at FROM security.hosted_sessions WHERE token_digest='{digest}';"
        )

    def hosted_ran(turn: Turn, person: str, digest: str):
        """An admitted, pinned and started turn the account asked in the sign-in session `digest`.

        Args:
            turn: Turn to ask, pin and start; receives its id.
            person: Principal id of the hosted account that asks.
            digest: Token digest of the sign-in session the ask binds.
        """
        asked = answer(
            as_hosted(
                digest,
                f"SELECT {ask_sql(turn, person, session=digest, ends=literal(session_end(digest)) + '::timestamptz')}::text;",
            )
        )
        assert asked.get("admitted"), asked
        turn.id = asked["turn"]["id"]
        answer(as_hosted(digest, f"SELECT {pin_sql(turn)}::text;"))
        assert "started" in start(turn), turn.id

    owner = hosted_account("owner")
    signed = signed_in(owner)
    for session, ends in (
        ("d" * 64, literal(session_end(signed)) + "::timestamptz"),
        (
            signed,
            literal(session_end(signed)) + "::timestamptz+interval '1 microsecond'",
        ),
    ):
        as_hosted(
            signed,
            refused(
                f"PERFORM {ask_sql(Turn(), owner, session=session, ends=ends)};",
                "turn_input",
            ),
        )
    check(
        "the database refuses a hosted ask turn_input whose binding names another sign-in session or ends after the one its request context "
        "was issued for"
    )

    def hosted_cancel(revoke: Callable[..., Any]):
        """Runs `revoke` while an account's turn runs in a sign-in session `revoke` names.

        Another account's turn runs on meanwhile.

        Args:
            revoke: Revokes a session, called with the account's principal id and the session's digest.

        Returns:
            The cancel it requests, how the worker's next call then ends the turn, whether that call opened, and the
            other turn's state.
        """
        person, other = (
            hosted_account(f"r{uuid4().hex[:6]}"),
            hosted_account(f"o{uuid4().hex[:6]}"),
        )
        turn, unaffected = Turn(), Turn()
        digest = signed_in(person)
        hosted_ran(turn, person, digest)
        hosted_ran(unaffected, other, signed_in(other))
        revoke(person, digest)
        requested = query(
            f"SELECT state||':'||coalesce(cancel_code,'-') FROM assistant.turns WHERE id='{turn.id}';"
        )
        refused_call = open_call(turn)
        cancels.append(turn.id)
        observed = (
            requested,
            f"{refused_call['turn']['state']}:{refused_call['turn']['outcome']}",
            "opened" in refused_call,
            state(unaffected),
        )
        end(unaffected, "failed", "request_cancelled")
        return observed

    def reset(person, _):
        invitation = secrets.token_hex(32)
        query(
            "INSERT INTO security.hosted_invitations(token_digest,principal_id,purpose,expires_at) "
            f"VALUES('{invitation}','{person}','reset',clock_timestamp()+interval '1 hour');"
        )
        login_name = query(
            f"SELECT login FROM security.hosted_accounts WHERE principal_id='{person}';"
        )
        assert (
            query(
                "SET SESSION AUTHORIZATION preview_authenticator;"
                f"SELECT security.claim_hosted_invitation('{invitation}','{login_name}','Synthetic hosted reset','new_synthetic_hash',15,(security.invitation_access_policy('{invitation}')->>'revisionId')::uuid);"
            )
            == person
        )

    revocations = {
        "signing out": hosted_cancel(
            lambda _, digest: query(
                f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.revoke_hosted_session('{digest}');"
            )
        ),
        "a password reset": hosted_cancel(reset),
        "disabling the account's membership": hosted_cancel(
            lambda person, _: query(
                f"UPDATE security.workspace_memberships SET enabled=false WHERE principal_id='{person}';"
            )
        ),
        "disabling the account": hosted_cancel(
            lambda person, _: query(
                f"UPDATE security.principals SET enabled=false WHERE id='{person}';"
            )
        ),
    }
    check(
        "revoking a sign-in session, by signing out, a password reset or disabling the account or its membership, requests the cancel of "
        "its turns with session_ended in that transaction, the next call ends each cancelled so and opens nothing, and a turn asked under "
        "another account's sign-in session runs on",
        all(
            observed
            == (
                "cancel_requested:session_ended",
                "cancelled:session_ended",
                False,
                "running:-",
            )
            for observed in revocations.values()
        ),
        revocations,
    )
    person = hosted_account(f"s{uuid4().hex[:6]}")
    kept, left = Turn(), signed_in(person)
    hosted_ran(kept, person, signed_in(person))
    query(
        f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.revoke_hosted_session('{left}');"
    )
    check(
        "signing out of one of an account's sign-in sessions leaves the turn it asked under another running",
        state(kept) == "running:-",
        state(kept),
    )
    end(kept, "failed", "request_cancelled")
    opening = Turn()
    ran(opening, agent_id=racing["id"])
    thread, answers = holding(
        psql,
        environment,
        f"SELECT 1 FROM assistant.models WHERE id='{raced_model}' FOR UPDATE",
        lambda: waits(lambda: open_call(opening), "open_turn_call"),
        ending=f"UPDATE assistant.models SET version=version+1,enabled=false WHERE id='{raced_model}';COMMIT",
    )
    thread.join(timeout=15)
    cancels.append(opening.id)
    check(
        "a call opening while its model is switched off waits for the switch, then ends the turn cancelled model_disabled",
        "opened" not in answers["answer"]
        and state(opening) == "cancelled:model_disabled",
        answers,
    )
    listener.stdin.write("SELECT 1;\n\\echo HEARD\n")
    listener.stdin.close()
    heard = re.findall(
        r'Asynchronous notification "assistant_turn_cancel" with payload "([0-9a-f-]+)"',
        listener.stdout.read(),
    )
    listener.wait(timeout=10)
    check(
        "the worker is told of each cancel request once, by a notification naming the turn",
        sorted(heard) == sorted(cancels),
        (heard, cancels),
    )

    # A retained context (§7.2) is pinned as named, with an As of frame's exact pins, and nothing is captured.
    retained = query(f"SELECT context_id FROM assistant.turns WHERE id='{first.id}';")
    frame = str(uuid4())
    observation = str(uuid4())
    from tools.native_read_transport import captured_input

    business_date = captured_input(query, retained)["effective_on"]
    pins = {
        "at": "2020-12-18T12:00:00Z",
        "businessDate": business_date,
        "close": None,
        "originCloseId": None,
        "ppaBundle": None,
        "source": None,
        "sourceInputs": None,
        "curveContracts": {"test_curve": []},
        "frameId": frame,
        "frozenObservationIds": [observation],
        "name": "Synthetic certified inputs",
        "observationIds": [observation],
        "resolvesLatestCorrection": True,
        "swapMarketSelections": {str(uuid4()): [observation]},
    }
    as_of = Turn()
    ask(as_of, mode="retained", context=retained, frame=frame)
    for wrong in (
        None,
        {**pins, "frameId": str(uuid4())},
        *(
            {key: value for key, value in pins.items() if key != missing}
            for missing in pins
        ),
        {**pins, "extra": True},
        {**pins, "at": 1},
        {**pins, "name": None},
        {**pins, "observationIds": {}},
        {**pins, "frozenObservationIds": {}},
        {**pins, "curveContracts": []},
        {**pins, "swapMarketSelections": []},
        {**pins, "resolvesLatestCorrection": "true"},
        {**pins, "at": None},
        {**pins, "at": "yesterday"},
        {**pins, "at": "2020-13-18T12:00:00Z"},
        {**pins, "at": "2020-12-18T12:00:00+16:00"},
        {**pins, "at": "2020-12-18T12:00:00+00:60"},
        {**pins, "name": "   "},
        {**pins, "observationIds": [1]},
        {**pins, "observationIds": ["not-a-uuid"]},
        {**pins, "frozenObservationIds": [str(uuid4())]},
        {**pins, "curveContracts": {"test_curve": ["not-a-uuid"]}},
        {**pins, "curveContracts": {"": []}},
        {**pins, "swapMarketSelections": {"not-a-uuid": []}},
        {**pins, "swapMarketSelections": {str(uuid4()): [1]}},
    ):
        contexts.runtime(
            "trader", refused(f"PERFORM {pin_sql(as_of, pins=wrong)};", "turn_input")
        )
    before = contexts_count()
    # PostgreSQL 19 keeps standard strings enabled; the retained-pin validators
    # still enforce the same exact input contract.
    query(expect("SET standard_conforming_strings=off;", "0A000"))
    pinned = as_person("trader", f"SELECT {pin_sql(as_of, pins=pins)}::text;")["turn"]
    check(
        "a retained context is pinned as named with the As of frame's exact pins, capturing nothing: an instant this database reads, a "
        "name, its observations and the ones it froze among them, its curve-contract and swap market selections, all as canonical uuids, "
        "and whether it resolves the latest correction",
        (pinned["context"]["contextId"], pinned["context"]["frameId"])
        == (retained, frame)
        and contexts_count() == before + 1
        and json.loads(
            query(f"SELECT pins::text FROM assistant.turns WHERE id='{as_of.id}';")
        )
        == pins
        and query("SELECT assistant.is_uuid_array(NULL);") == "f",
        pinned,
    )
    end(as_of, "failed", "request_cancelled")

    # A close pins about a thousand prices (D256): a frame's pins of up to 256 KiB are kept, and larger ones refused.
    def frame_pins(count: int):
        observations = [str(uuid4()) for _ in range(count)]
        return {
            **pins,
            "observationIds": observations,
            "frozenObservationIds": observations[:1],
        }

    large, beyond = frame_pins(2000), frame_pins(7000)
    sized = Turn()
    ask(sized, mode="retained", context=retained, frame=frame)
    initial_policy = next(
        p["current"]
        for p in admin.call("settings/operating-policies")["policies"]
        if p["kind"] == "assistant"
    )
    reduced_policy = admin.call(
        "settings/operating-policies",
        {
            "operationId": str(uuid4()),
            "kind": "assistant",
            "expectedVersion": initial_policy["version"],
            "values": {
                **initial_policy["values"],
                "pinBytes": 1024,
                "toolResultRows": 1,
                "toolResultBytes": 1024,
            },
        },
    )
    contexts.runtime(
        "trader", refused(f"PERFORM {pin_sql(sized, pins=beyond)};", "turn_input")
    )
    as_person("trader", f"SELECT {pin_sql(sized, pins=large)}::text;")
    sizes = query(
        f"SELECT octet_length(pins::text)||','||octet_length({literal(json.dumps(beyond))}::jsonb::text) FROM assistant.turns "
        f"WHERE id='{sized.id}';"
    )
    kept, refused_size = map(int, sizes.split(","))
    check(
        "an As of frame's pins of more than 64 KiB and up to 256 KiB are kept as given, and larger ones are refused",
        65536 < kept <= 262144 < refused_size
        and json.loads(
            query(f"SELECT pins::text FROM assistant.turns WHERE id='{sized.id}';")
        )
        == large,
        sizes,
    )
    admitted_limits = start(sized)["started"]["operatingLimits"]
    check(
        "a turn admitted before a policy change pins its original byte and output limits",
        admitted_limits["revisionId"] == initial_policy["revisionId"]
        and admitted_limits["pinBytes"] == 262144
        and "retainedContextReserve" not in admitted_limits
        and admitted_limits["toolResultRows"] == 500
        and admitted_limits["toolResultBytes"] == 65536,
    )
    end(sized, "failed", "request_cancelled")
    under_new_policy = Turn()
    ask(under_new_policy, mode="retained", context=retained, frame=frame)
    contexts.runtime(
        "trader",
        refused(f"PERFORM {pin_sql(under_new_policy, pins=large)};", "turn_input"),
    )
    pin(under_new_policy, pins=pins)
    next_started = start(under_new_policy)["started"]
    check(
        "a new turn applies the revised pin and output budgets without changing the older admitted turn",
        next_started["operatingLimits"]["revisionId"] == reduced_policy["revisionId"]
        and next_started["operatingLimits"]["toolResultRows"] == 1,
    )
    with tempfile.TemporaryDirectory(prefix="openetrm-admitted-output-") as owned:
        output = Path(owned) / "admitted.json"
        output.write_text(json.dumps(next_started["operatingLimits"]))
        subprocess.run(
            [
                str(dotnet),
                "run",
                "--no-build",
                "--project",
                "tests/OpenEtrm.Api.Checks",
                "--",
                "--tool-output-limits",
                str(output),
            ],
            cwd=ROOT,
            check=True,
        )
    end(under_new_policy, "failed", "request_cancelled")
    admin.call(
        "settings/operating-policies",
        {
            "operationId": str(uuid4()),
            "kind": "assistant",
            "expectedVersion": reduced_policy["version"],
            "values": initial_policy["values"],
        },
    )
    plain = Turn()
    ask(plain, mode="retained", context=retained)
    contexts.runtime(
        "trader", refused(f"PERFORM {pin_sql(plain, pins=pins)};", "turn_input")
    )
    pinned = pin(plain)["turn"]
    end(plain, "failed", "request_cancelled")
    missing_operation = str(uuid4())
    admission_counts = "SELECT jsonb_build_array((SELECT count(*) FROM assistant.turns),(SELECT count(*) FROM assistant.conversations))::text;"
    before_missing = query(admission_counts)
    refusal(
        "trader",
        "read_inputs_required",
        operation=missing_operation,
        mode="retained",
        context=str(uuid4()),
    )
    check(
        "an unknown retained source is refused before admitting a turn or conversation",
        query(admission_counts) == before_missing
        and query(
            f"SELECT count(*) FROM assistant.turns WHERE operation_id='{missing_operation}';"
        )
        == "0",
    )
    guarded = Turn()
    ask(guarded, mode="retained", context=retained)
    contexts.rolled_back(
        f"DELETE FROM security.role_permissions WHERE role_id='{trader_role}' AND permission='ReadMarketData';",
        "trader",
        "human_interactive",
        contexts.workspace,
        "NULL",
        expect(f"PERFORM {pin_sql(guarded)};", "42501"),
    )
    end(guarded, "failed", "request_cancelled")
    check(
        "pins belong only to a turn with a frame, and a retained context must be one of the catalog's, which the person may read now",
        pinned["context"]["contextId"] == retained
        and pinned["context"]["frameId"] is None,
    )

    # Reads (§8): a person reads and marks only their own conversations, in their scope.
    def listed(profile: str, scope: str = "api"):
        return as_person(profile, f"SELECT assistant.conversations('{scope}')::text;")[
            "conversations"
        ]

    owned = set(
        query(
            f"SELECT string_agg(id::text,' ') FROM assistant.conversations WHERE owner_id='{trader_principal}' AND scope='api';"
        ).split()
    )
    latest = query(
        f"SELECT e.conversation_id FROM assistant.turn_events e JOIN assistant.conversations k ON k.id=e.conversation_id "
        f"WHERE k.owner_id='{trader_principal}' AND k.scope='api' ORDER BY e.recorded_at DESC LIMIT 1;"
    )
    mine = listed("trader")
    check(
        "a person's conversations are theirs in the scope, latest activity first, each with its agent and latest turn",
        {k["id"] for k in mine} == owned
        and mine[0]["id"] == latest
        and not owned & {k["id"] for k in listed("risk")}
        and next(k for k in mine if k["id"] == conversation)["latestTurn"]["id"]
        == follow.id
        and next(k for k in mine if k["id"] == conversation)["agentName"]
        == f"Synthetic turn guide {stamp}",
        mine[0],
    )
    last = int(
        query(
            f"SELECT max(sequence) FROM assistant.turn_events WHERE conversation_id='{conversation}';"
        )
    )
    one = as_person(
        "trader", f"SELECT assistant.conversation('api','{conversation}',3)::text;"
    )
    check(
        "one conversation answers its turns in order and its events after a sequence",
        [t["id"] for t in one["turns"]] == [first.id, follow.id]
        and [e["sequence"] for e in one["events"]] == list(range(4, last + 1))
        and one["events"][0]["kind"] == "usage",
        one["events"][:2],
    )
    for profile, sql in (
        ("risk", f"PERFORM assistant.conversation('api','{conversation}',0);"),
        ("trader", f"PERFORM assistant.conversation('exchange','{conversation}',0);"),
        ("risk", f"PERFORM assistant.mark_read('api','{conversation}',1);"),
    ):
        contexts.runtime(profile, refused(sql, "conversation_not_found"))
    for sql in (
        f"PERFORM assistant.mark_read('api','{conversation}',-1);",
        f"PERFORM assistant.mark_read('api','{conversation}',{last + 1});",
        "PERFORM assistant.conversations('elsewhere');",
        f"PERFORM assistant.conversation('elsewhere','{conversation}',0);",
        "PERFORM assistant.unfinished_turn(NULL);",
        f"PERFORM assistant.mark_read('elsewhere','{conversation}',1);",
        f"PERFORM assistant.stop_turn('elsewhere','{first.id}');",
    ):
        contexts.runtime("trader", refused(sql, "turn_input"))
    marked = [
        as_person(
            "trader",
            f"SELECT assistant.mark_read('api','{conversation}',{through})::text;",
        )["conversation"]["readThrough"]
        for through in (3, 1)
    ]
    unread = next(k for k in listed("trader") if k["id"] == conversation)["unread"]
    as_person(
        "trader", f"SELECT assistant.mark_read('api','{conversation}',{last})::text;"
    )
    check(
        "a person marks their conversation read through a sequence it holds, never backward, and it is unread while later events exist",
        marked == [3, 3]
        and unread
        and not next(k for k in listed("trader") if k["id"] == conversation)["unread"],
        marked,
    )
    exchanged = Turn()
    ask(exchanged, scope="exchange")
    unfinished = {
        scope: as_person(
            "trader", f"SELECT assistant.unfinished_turn('{scope}')::text;"
        )["turn"]
        for scope in ("api", "exchange")
    }
    in_exchange = listed("trader", "exchange")
    end(exchanged, "failed", "request_cancelled")
    check(
        "each scope keeps its own conversations and unfinished turn",
        unfinished["api"] is None
        and unfinished["exchange"]["id"] == exchanged.id
        and [k["id"] for k in in_exchange] == [unfinished["exchange"]["conversationId"]]
        and unfinished["exchange"]["conversationId"]
        not in {k["id"] for k in listed("trader")},
        unfinished,
    )

    # The stream's read (§8): one turn of one of its owner's conversations, the latest unless named, in their own context
    # while they hold UseAgents, with its events after a sequence as the conversation read shows them, at most the replay
    # window's, and refused outside them. It writes nothing.
    def streamed(
        profile: str,
        conversation_id,
        after: int,
        turn_id=None,
        window: int = 256,
        scope: str = "api",
    ):
        return as_person(
            profile,
            f"SELECT assistant.turn_stream('{scope}','{conversation_id}',{literal(turn_id)},{after},{window})::text;",
        )

    def read_back(conversation_id, after: int = 0):
        return as_person(
            "trader",
            f"SELECT assistant.conversation('api','{conversation_id}',{after})::text;",
        )["events"]

    def elapsed_until(turn: Turn, seconds: int):
        return query(
            f"SELECT asked_at+interval '{seconds} seconds' FROM assistant.turns WHERE id='{turn.id}';"
        )

    def same_instant(a, b):
        return query(f"SELECT '{a}'::timestamptz='{b}'::timestamptz;") == "t"

    live = Turn()
    ran(live)
    opened = open_call(live)["opened"]
    append(live, "One ")
    append(live, "two.")
    stream_of = query(
        f"SELECT conversation_id FROM assistant.turns WHERE id='{live.id}';"
    )
    records = query(RECORDS)
    whole = streamed("trader", stream_of, 0)
    check(
        "the stream's read answers the latest turn as its owner reads it, the instant its elapsed limit passes, the conversation's latest "
        "sequence and the turn's events after a sequence as the conversation read shows them, writing nothing",
        {k: whole["turn"][k] for k in ("id", "state", "incomplete", "hidden")}
        == {"id": live.id, "state": "running", "incomplete": False, "hidden": None}
        and whole["turn"]["startedAt"] is not None
        and same_instant(whole["deadline"], elapsed_until(live, 120))
        and whole["latest"] == 3
        and whole["events"] == read_back(stream_of)
        and [e["kind"] for e in whole["events"]] == ["accepted", "text", "text"]
        and streamed("trader", stream_of, 1)["events"] == read_back(stream_of, 1)
        and streamed("trader", stream_of, 3)["events"] == []
        and query(RECORDS) == records,
        whole,
    )
    check(
        "a sequence beyond the conversation's latest, or further behind the turn's last than the replay window, is refused replay_unavailable, "
        "and a read within the window sends every event after it",
        streamed("trader", stream_of, 4)
        == streamed("trader", stream_of, 0, window=2)
        == {"refused": "replay_unavailable"}
        and streamed("trader", stream_of, 0, window=3)["events"] == read_back(stream_of)
        and query(RECORDS) == records,
    )
    close_call(live, opened)
    end(live)
    ended = streamed("trader", stream_of, 3)
    check(
        "once the turn has ended its read sends the rest through its terminal event, and nothing follows its last, which is refused "
        "turn_not_running",
        (ended["turn"]["state"], ended["turn"]["incomplete"]) == ("completed", False)
        and [e["kind"] for e in ended["events"]] == ["usage", "completed"]
        and streamed("trader", stream_of, 5) == {"refused": "turn_not_running"},
        ended,
    )
    broken = Turn()
    ran(broken, conversation=stream_of, question="And then?")
    opened = open_call(broken)["opened"]
    append(broken, "Half")
    later = streamed("trader", stream_of, 5)
    named = streamed("trader", stream_of, 3, turn_id=live.id)
    close_call(broken, opened, "cancelled", UNKNOWN, "unknown")
    end(broken, "failed", "request_cancelled")
    failed = streamed("trader", stream_of, 7)
    check(
        "a follow-up's read starts after the earlier turn, whose events it never sends, and is refused replay_unavailable before them; a turn "
        "the stream names reads alone though a later one began; and a turn ending without completing after publishing text is incomplete",
        later["turn"]["id"] == broken.id
        and [e["kind"] for e in later["events"]] == ["accepted", "text"]
        and streamed("trader", stream_of, 4) == {"refused": "replay_unavailable"}
        and named["turn"]["id"] == live.id
        and [e["kind"] for e in named["events"]] == ["usage", "completed"]
        and named["latest"] == 7
        and (failed["turn"]["state"], failed["turn"]["incomplete"]) == ("failed", True)
        and [e["kind"] for e in failed["events"]] == ["usage", "failed"],
        (later, named, failed),
    )
    records = query(RECORDS)
    for profile, sql, code in (
        (
            "risk",
            f"PERFORM assistant.turn_stream('api','{stream_of}',NULL,0,256);",
            "conversation_not_found",
        ),
        (
            "trader",
            f"PERFORM assistant.turn_stream('exchange','{stream_of}',NULL,0,256);",
            "conversation_not_found",
        ),
        (
            "trader",
            f"PERFORM assistant.turn_stream('api','{uuid4()}',NULL,0,256);",
            "conversation_not_found",
        ),
        (
            "trader",
            f"PERFORM assistant.turn_stream('elsewhere','{stream_of}',NULL,0,256);",
            "turn_input",
        ),
        (
            "trader",
            "PERFORM assistant.turn_stream('api',NULL,NULL,0,256);",
            "turn_input",
        ),
        (
            "trader",
            f"PERFORM assistant.turn_stream('api','{stream_of}',NULL,-1,256);",
            "turn_input",
        ),
        (
            "trader",
            f"PERFORM assistant.turn_stream('api','{stream_of}',NULL,0,0);",
            "turn_input",
        ),
        (
            "trader",
            f"PERFORM assistant.turn_stream('api','{stream_of}','{first.id}',0,256);",
            "turn_input",
        ),
    ):
        contexts.runtime(profile, refused(sql, code))
    contexts.runtime(
        "viewer",
        expect(
            f"PERFORM assistant.turn_stream('api','{stream_of}',NULL,0,256);", "42501"
        ),
    )
    query(
        "SET SESSION AUTHORIZATION preview_runtime;"
        + expect(
            f"PERFORM assistant.turn_stream('api','{stream_of}',NULL,0,256);", "42501"
        )
    )
    check(
        "the stream's read is its owner's alone, in their scope, with UseAgents and a request context, names a turn only of the "
        "conversation, and refuses malformed input, writing nothing; the runtime executes the read but not the helper that shows an event",
        query(RECORDS) == records
        and query(
            "SELECT has_function_privilege('preview_runtime','assistant.turn_stream(text,uuid,uuid,bigint,integer)','EXECUTE')"
            "::text||has_function_privilege('preview_runtime','assistant.owner_event(assistant.turn_events,text)','EXECUTE')::text;"
        )
        == "truefalse",
    )

    def as_0072(conversation_id, after: int, setup: str = ""):
        """The conversation read and 0072's, side by side, in a transaction that rolls back.

        Args:
            conversation_id: Conversation both reads return.
            after: Event sequence after which the reads return events.
            setup: SQL run first in the transaction.

        Returns:
            The current read's output and 0072's.
        """
        lines = [
            line
            for line in contexts.rolled_back(
                setup + conversation_0072(),
                "trader",
                "human_interactive",
                contexts.workspace,
                "NULL",
                f"SELECT assistant.conversation('api','{conversation_id}',{after})::text;"
                f"SELECT stream_check.conversation('api','{conversation_id}',{after})::text;",
            ).splitlines()
            if line.strip()
        ]
        return lines[-2], lines[-1]

    compared = [
        as_0072(conversation_id, after)
        for conversation_id in (conversation, stream_of)
        for after in (0, 3)
    ]
    check(
        "the conversation read answers byte for byte as 0072's did, now that it shows each event as the stream's read does",
        all(current == replaced for current, replaced in compared),
        compared,
    )

    # The Providers directory's latest test (0064) leaves turn calls out.
    directory = as_person("admin", "SELECT assistant.provider_directory()::text;")
    calls = f"FROM assistant.model_calls WHERE provider_id='{provider_id}' ORDER BY started_at DESC,id DESC LIMIT 1"
    latest_test = query(
        f"SELECT id FROM(SELECT id,started_at FROM assistant.model_calls WHERE provider_id='{provider_id}' AND turn_id IS NULL)c "
        "ORDER BY started_at DESC,id DESC LIMIT 1;"
    )
    check(
        "the Providers directory shows a provider's latest test, never a later turn call",
        query(f"SELECT turn_id IS NOT NULL {calls};") == "t"
        and directory["tests"].get("anthropic", {}).get("id") == (latest_test or None),
        directory["tests"],
    )

    # Tool steps (§7.3, §7.5): a call that stops requesting tools is answered by one step per request, in order, before
    # the tool loop's next call opens. A read names its operation, the instant it read and what it ran under; a refusal
    # before any read names neither. Each is published as a step event that carries no business data.
    def step_events(turn: Turn):
        return [
            json.loads(payload)
            for payload in query(
                f"SELECT string_agg(payload::text,E'\\n' ORDER BY sequence) FROM assistant.turn_events "
                f"WHERE turn_id='{turn.id}' AND kind='step';"
            ).splitlines()
        ]

    def sources_of(turn: Turn):
        return query(
            f"SELECT string_agg(access||' '||permission,',' ORDER BY access) FROM assistant.turn_sources('{turn.id}');"
        )

    declining = {"tool": "read_current_page", "code": "page_not_supported"}
    reader = agent("reader", toolSteps=3)
    grant(trader, reader)
    looping = Turn()
    ran(looping, agent_id=reader["id"])
    step_refused("turn_state_conflict", looping, **declining)
    opened = open_call(looping)["opened"]
    step_refused("turn_state_conflict", looping, **declining)
    close_call(looping, opened, stop="tool_use", requests=2)
    write_refused("turn_state_conflict", "open_turn_call", looping)
    write_refused("turn_state_conflict", "end_turn", looping, "'completed'", "NULL")
    check(
        "a step answers a request of a closed call, and until each request has one no call opens and the turn does not complete"
    )
    records = query(RECORDS)
    reading = {
        "operation": "market_data.curves_v1",
        "arguments": '{"curve":"test_curve"}',
        "at": "clock_timestamp()",
        "access": market,
    }
    for wrong in (
        {**reading, "tool": "read_schedules"},
        {**reading, "tool": None},
        {**declining, "code": "Not a code"},
        {**reading, "arguments": "[]"},
        {**reading, "arguments": json.dumps({"curve": "x" * 8200})},
        {**reading, "arguments": None},
        {**reading, "operation": "Market data"},
        {**reading, "at": None},
        {**reading, "at": "clock_timestamp()+interval '1 minute'"},
        {**reading, "at": "clock_timestamp()-interval '1 hour'"},
        {**reading, "access": None},
        {**reading, "access": []},
        {**declining, "at": "clock_timestamp()"},
        {**declining, "access": market},
        {**reading, "access": [("catalog_access", catalog, "ReadMarketData")]},
        {**reading, "access": [("market_access", catalog, "ReadTrades")]},
        {**reading, "access": [("trading_access", catalog, "ReadMarketData")]},
        {**reading, "access": [("reference_access", catalog, "ReadMarketData")]},
        {**reading, "access": [("market_access", str(uuid4()), "ReadMarketData")]},
        {
            **reading,
            "access": json.dumps([{"access": "market_access", "catalogId": catalog}]),
        },
        {
            **reading,
            "access": json.dumps(
                [{"access": "market_access", "catalogId": catalog, "permission": None}]
            ),
        },
        {
            **reading,
            "access": json.dumps(
                [
                    {
                        "access": "market_access",
                        "catalogId": catalog.replace("-", ""),
                        "permission": "ReadMarketData",
                    }
                ]
            ),
        },
        {
            **reading,
            "access": json.dumps(
                {
                    "access": "market_access",
                    "catalogId": catalog,
                    "permission": "ReadMarketData",
                }
            ),
        },
    ):
        step_refused("turn_input", looping, **wrong)
    query(
        "SET SESSION AUTHORIZATION preview_runtime;"
        + refused(
            f"PERFORM {step_sql(looping, **{**reading, 'operation': 'market-data.curves_v1'})};",
            "turn_input",
        )
    )
    check(
        "a step names one of the version's tools and a code if any; a read names a versioned operation, an instant from its call's close "
        "until now and each market, reference, trades or parties access it ran under in a catalog of that kind; a refusal before any read "
        "names neither; and the request's input is an object of at most 8 KiB",
        query(RECORDS) == records,
    )
    first_step = read(
        looping, access=[*market, ("reference_access", reference, "ReadMarketData")]
    )
    second_step = declined(looping, "page_not_supported")
    step_refused("turn_state_conflict", looping, **declining)
    write_refused("turn_state_conflict", "end_turn", looping, "'completed'", "NULL")
    stored = query(
        f"SELECT string_agg(concat_ws(' ',ordinal,call_id='{opened['call']}',tool,coalesce(operation,'-'),input::text,coalesce(code,'-'),"
        f"read_at IS NOT NULL),E'\\n' ORDER BY ordinal) FROM assistant.tool_steps WHERE turn_id='{looping.id}';"
    )
    accessed = query(
        f"SELECT string_agg(concat_ws(' ',step,access,permission,market_catalog_id,reference_catalog_id),',' ORDER BY access) "
        f"FROM assistant.tool_read_access WHERE turn_id='{looping.id}';"
    )
    check(
        "each step answers the next request in order, numbered across the turn, and its event carries its number, its tool and any code, "
        "never its input or a value",
        (first_step["step"], second_step["step"]) == (1, 2)
        and second_step["sequence"] == first_step["sequence"] + 1
        and stored.splitlines()
        == [
            '1 t read_market_data market_data.curves_v1 {"curve": "test_curve"} - t',
            "2 t read_current_page - {} page_not_supported f",
        ]
        and accessed
        == f"1 market_access ReadMarketData {catalog},1 reference_access ReadMarketData {reference}"
        and step_events(looping)
        == [
            {"ordinal": 1, "tool": "read_market_data"},
            {"ordinal": 2, "tool": "read_current_page", "code": "page_not_supported"},
        ],
        (stored, accessed, step_events(looping)),
    )
    looped = open_call(looping)["opened"]
    append(looping, "The curve reads 42.")
    close_call(looping, looped)
    ended = end(looping)["turn"]
    check(
        "the tool loop's next call opens once a step answered each request, and the turn completes once its last call ended the turn",
        looped["attempt"] == 2
        and ended["state"] == "completed"
        and kinds(looping) == "accepted,step,step,text,usage,completed",
        ended,
    )

    # Navigation targets (§7.3, §8): a Navigate step that issued a target names Navigate's operation, the instant its page
    # was checked and the accesses it was checked under, and is published as its step event and then a navigation event
    # carrying the target, which keeps the turn's pinned context; a refusal carries none, and so does every read.
    navigator = agent(
        "navigator",
        tools=("read_current_page", "read_market_data", "read_trades", "navigate"),
        toolSteps=6,
    )
    grant(trader, navigator)
    navigating = Turn()
    ran(navigating, agent_id=navigator["id"])
    pinned = json.loads(
        query(
            "SELECT json_build_object('mode',knowledge_mode,'contextId',context_id,'frameId',frame_id)::text "
            f"FROM assistant.turns WHERE id='{navigating.id}';"
        )
    )
    curve_target = {
        "page": "curves",
        "selection": {"view": "curve", "curve": "test_curve"},
        "context": pinned,
        "kind": "record",
        "label": "Curves & prices: curve test_curve",
    }
    page_target = {
        "page": "blotter",
        "selection": None,
        "context": pinned,
        "kind": "page",
        "label": "Blotter",
    }
    curves_access = [*market, ("reference_access", reference, "ReadMarketData")]
    moving = {
        "tool": "navigate",
        "operation": "navigation.target_v1",
        "arguments": '{"page":null,"target":"n1"}',
        "at": "clock_timestamp()",
        "access": curves_access,
        "target": json.dumps(curve_target),
    }

    def aimed(**changes):
        return {**moving, "target": json.dumps({**curve_target, **changes})}

    close_call(navigating, open_call(navigating)["opened"], stop="tool_use", requests=3)
    records = query(RECORDS)
    for wrong in (
        {**reading, "target": json.dumps(curve_target)},
        {**declining, "target": json.dumps(curve_target)},
        {**moving, "target": None},
        {
            **moving,
            "code": "tool_arguments_invalid",
            "operation": None,
            "at": None,
            "access": None,
        },
        {**moving, "operation": None, "at": None, "access": None},
        {**moving, "operation": "market_data.curves_v1"},
        {**moving, "target": "[]"},
        {**moving, "target": '"curves"'},
        {
            **moving,
            "target": json.dumps(
                {k: v for k, v in curve_target.items() if k != "label"}
            ),
        },
        {**moving, "target": json.dumps({**curve_target, "handle": "n1"})},
        aimed(kind="elsewhere"),
        aimed(kind=None),
        aimed(page="users_access"),
        aimed(page="settings_ai"),
        aimed(page="Curves"),
        aimed(page=None),
        aimed(page="schedules"),
        aimed(kind="page"),
        aimed(selection=None),
        aimed(selection=[]),
        aimed(selection="curve"),
        aimed(selection={"curve": "x" * 8200}),
        aimed(context={**pinned, "contextId": str(uuid4())}),
        aimed(context={**pinned, "contextId": None}),
        aimed(context={**pinned, "frameId": str(uuid4())}),
        aimed(context={**pinned, "mode": "retained"}),
        aimed(context={k: v for k, v in pinned.items() if k != "frameId"}),
        aimed(context={**pinned, "cutoff": None}),
        aimed(context=None),
        aimed(label=""),
        aimed(label=" Curves & prices"),
        aimed(label="Curves\nprices"),
        aimed(label="Curves\u202eprices"),
        aimed(label="x" * 201),
        aimed(label=None),
        aimed(label=3),
    ):
        step_refused("turn_input", navigating, **wrong)
    check(
        "a Navigate step that issued a target names Navigate's operation, the instant its page was checked and what it was checked under, "
        "and a target on a page the assistant reads, the page itself, a curve or trade, or a filter, keeping the turn's pinned context and "
        "labeled in plain text; a refusal and a read carry none",
        query(RECORDS) == records,
    )
    unlisted_market = (
        "DELETE FROM security.delegation_permissions WHERE permission='ReadMarketData' "
        f"AND delegation_id=(SELECT delegation_id FROM assistant.turns WHERE id='{navigating.id}');"
    )
    refused_target = after(unlisted_market, step_sql(navigating, **moving))
    to_curve = as_worker(f"SELECT {step_sql(navigating, **moving)}::text;")
    to_nothing = declined(
        navigating, "tool_arguments_invalid", "navigate", '{"page":null,"target":"n9"}'
    )
    to_blotter = {
        **moving,
        "arguments": '{"page":"blotter","target":null}',
        "target": json.dumps(page_target),
        "access": [("trading_access", catalog, "ReadTrades"), *curves_access],
    }
    opened_page = as_worker(f"SELECT {step_sql(navigating, **to_blotter)}::text;")
    events = [
        (int(sequence), kind, json.loads(payload))
        for sequence, kind, payload in (
            line.split(" ", 2)
            for line in query(
                f"SELECT string_agg(sequence||' '||kind||' '||payload::text,E'\\n' ORDER BY sequence) FROM assistant.turn_events "
                f"WHERE turn_id='{navigating.id}';"
            ).splitlines()
        )
    ]
    stored = query(
        f"SELECT string_agg(concat_ws(' ',ordinal,tool,coalesce(operation,'-'),input::text,coalesce(code,'-'),read_at IS NOT NULL,"
        f"(SELECT count(*) FROM assistant.tool_read_access a WHERE (a.turn_id,a.step)=(s.turn_id,s.ordinal))),E'\\n' ORDER BY ordinal) "
        f"FROM assistant.tool_steps s WHERE turn_id='{navigating.id}';"
    )
    check(
        "a Navigate step's target is published as a navigation event right after its step's own event, carrying the step's number and the "
        "target and no more; its publication is rechecked as a step's is, and a refusal publishes its step alone",
        refused_target.get("refused") == "access_changed"
        and "sequence" not in refused_target
        and (to_curve["step"], to_nothing["step"], opened_page["step"]) == (1, 2, 3)
        and [kind for _, kind, _ in events]
        == ["accepted", "step", "navigation", "step", "step", "navigation"]
        and [sequence for sequence, _, _ in events]
        == list(range(events[0][0], events[0][0] + 6))
        and (to_curve["sequence"], to_nothing["sequence"], opened_page["sequence"])
        == (events[2][0], events[3][0], events[5][0])
        and [payload for _, kind, payload in events if kind == "navigation"]
        == [
            {"ordinal": 1, "target": curve_target},
            {"ordinal": 3, "target": page_target},
        ]
        and [payload for _, kind, payload in events if kind == "step"]
        == [
            {"ordinal": 1, "tool": "navigate"},
            {"ordinal": 2, "tool": "navigate", "code": "tool_arguments_invalid"},
            {"ordinal": 3, "tool": "navigate"},
        ]
        and stored.splitlines()
        == [
            '1 navigate navigation.target_v1 {"page": null, "target": "n1"} - t 2',
            '2 navigate - {"page": null, "target": "n9"} tool_arguments_invalid f 0',
            '3 navigate navigation.target_v1 {"page": "blotter", "target": null} - t 3',
        ],
        (refused_target, to_curve, to_nothing, opened_page, events, stored),
    )
    close_call(navigating, open_call(navigating)["opened"])
    end(navigating)
    navigated_in = query(
        f"SELECT conversation_id FROM assistant.turns WHERE id='{navigating.id}';"
    )
    out_of_scope = (
        f"DELETE FROM security.market_catalog_scopes WHERE catalog_id='{catalog}';"
    )
    readable = as_person(
        "trader", f"SELECT assistant.conversation('api','{navigated_in}',0)::text;"
    )
    unreadable = [
        json.loads(line)
        for line in contexts.rolled_back(
            out_of_scope,
            "trader",
            "human_interactive",
            contexts.workspace,
            "NULL",
            f"SELECT assistant.conversation('api','{navigated_in}',0)::text;"
            f"SELECT assistant.turn_stream('api','{navigated_in}',NULL,0,256)::text;",
        ).splitlines()
        if line.strip()
    ]

    def payloads(read: dict[str, Any], kind: str):
        return [e["payload"] for e in read["events"] if e["kind"] == kind]

    check(
        "the owner's reads show each navigation target, and once the replay recheck hides the turn's answer, the conversation and the "
        "stream's reads show the target's hidden marker instead, leaving its steps as they are",
        payloads(readable, "navigation")
        == [
            {"ordinal": 1, "target": curve_target},
            {"ordinal": 3, "target": page_target},
        ]
        and len(unreadable) == 2
        and all(
            payloads(read, "navigation") == [{"hidden": "access_changed"}] * 2
            and payloads(read, "step") == payloads(readable, "step")
            for read in unreadable
        )
        and state(navigating) == "completed:-",
        (readable, unreadable),
    )
    check_curve_drafts(query, check, manifest, first.id, follow.id, navigating.id)
    check(
        "the former direct curve-save capability is withdrawn from every runtime role",
        query(
            "SELECT count(*) FROM security.role_permissions WHERE permission='DraftCustomCurves';"
        )
        == "0",
    )

    # A close names how a call that completed stopped, and only such a call (§7.4); one stopped at its output limit
    # neither completes its turn nor is followed.
    stopping = Turn()
    ran(stopping, agent_id=reader["id"])
    opened = open_call(stopping)["opened"]
    for outcome, how, requests in (
        ("succeeded", None, None),
        ("usage_unrecognized", None, None),
        ("succeeded", "paused", None),
        ("model_provider_overloaded", "end_turn", None),
        ("succeeded", "tool_use", None),
        ("succeeded", "tool_use", 0),
        ("succeeded", "end_turn", 1),
    ):
        query(
            "SET SESSION AUTHORIZATION preview_runtime;"
            + refused(
                f"PERFORM {close_sql(stopping, opened, outcome, stop=how, requests=requests)};",
                "turn_input",
            )
        )
    unclosed = closed(opened["call"]) == ""
    close_call(stopping, opened, stop="output_limit")
    write_refused("turn_state_conflict", "end_turn", stopping, "'completed'", "NULL")
    write_refused("retry_not_allowed", "open_turn_call", stopping)
    step_refused("turn_state_conflict", stopping, **declining)
    end(stopping, "failed", "limit_output_tokens")
    check(
        "a close names how a completed call stopped, ending its turn, at its output limit or requesting tools with how many, and a call "
        "that did not complete names neither; after the output limit no call or step follows and the turn does not complete",
        unclosed and state(stopping) == "failed:limit_output_tokens",
    )
    cancelling = Turn()
    ran(cancelling, agent_id=reader["id"])
    close_call(cancelling, open_call(cancelling)["opened"], stop="tool_use", requests=1)
    stop(cancelling)
    unrecorded = declined(cancelling, "page_not_supported")
    ended = end(cancelling)["turn"]
    check(
        "once its cancel is requested a step records and publishes nothing, and the turn ends cancelled",
        "step" not in unrecorded
        and unrecorded["turn"]["state"] == "cancel_requested"
        and step_events(cancelling) == []
        and query(
            f"SELECT count(*) FROM assistant.tool_steps WHERE turn_id='{cancelling.id}';"
        )
        == "0"
        and ended["state"] == "cancelled",
        unrecorded,
    )

    # A batch of requests that would take the turn past its version's tool steps runs none and ends it (§7.5).
    batched = Turn()
    ran(batched, agent_id=reader["id"])
    close_call(batched, open_call(batched)["opened"], stop="tool_use", requests=2)
    read(batched)
    unargued = declined(batched, "tool_arguments_invalid", "read_market_data", None)
    close_call(batched, open_call(batched)["opened"], stop="tool_use", requests=1)
    read(batched)
    close_call(batched, open_call(batched)["opened"], stop="tool_use", requests=1)
    records = query(RECORDS)
    step_refused("limit_tool_steps", batched, **declining)
    unrun = query(RECORDS) == records
    end(batched, "failed", "limit_tool_steps")
    oversized = Turn()
    ran(oversized, agent_id=reader["id"])
    close_call(oversized, open_call(oversized)["opened"], stop="tool_use", requests=4)
    records = query(RECORDS)
    step_refused("limit_tool_steps", oversized, **declining)
    unrun = unrun and query(RECORDS) == records
    end(oversized, "failed", "limit_tool_steps")
    check(
        "a batch of tool requests that would take the turn past its version's tool steps, counting the steps it already took, records none, "
        "and the turn ends limit_tool_steps; a refusal of a request's arguments keeps no input",
        unrun
        and unargued["step"] == 2
        and state(batched) == "failed:limit_tool_steps"
        and state(oversized) == "failed:limit_tool_steps"
        and query(
            f"SELECT input IS NULL FROM assistant.tool_steps WHERE (turn_id,ordinal)=('{batched.id}',2);"
        )
        == "t",
        unargued,
    )

    # The tool loop's calls share the turn's retries and its input limit (§7.5).
    retrying = Turn()
    ran(retrying, agent_id=reader["id"])
    close_call(retrying, open_call(retrying)["opened"], stop="tool_use", requests=1)
    read(retrying)
    attempts = []
    for _ in range(3):
        attempts.append(open_call(retrying)["opened"])
        close_call(retrying, attempts[-1], "model_provider_overloaded", NOTHING)
    write_refused("retry_not_allowed", "open_turn_call", retrying)
    write_refused("turn_state_conflict", "end_turn", retrying, "'completed'", "NULL")
    end(retrying, "failed", "model_provider_overloaded")
    check(
        "the tool loop's next call is retried after an overload as the turn's next attempt, while the turn's failed calls are within the "
        "version's retries, and a turn whose last call failed does not complete though an earlier one did",
        [a["attempt"] for a in attempts] == [2, 3, 4],
        attempts,
    )
    unverifiable = Turn()
    ran(unverifiable, agent_id=reader["id"])
    close_call(
        unverifiable,
        open_call(unverifiable)["opened"],
        "usage_unrecognized",
        (120, 0, 0, 40, 0),
        "unrecognized",
        stop="tool_use",
        requests=1,
    )
    read(unverifiable)
    refused_call = open_call(unverifiable)
    check(
        "after a call whose usage was not recognized the next call opens nothing and ends the turn limit_input_unverifiable",
        "opened" not in refused_call
        and state(unverifiable) == "failed:limit_input_unverifiable",
        refused_call,
    )
    small_reader = agent("small reader", inputTokens=100)
    grant(trader, small_reader)
    crossing = Turn()
    ran(crossing, agent_id=small_reader["id"])
    close_call(
        crossing,
        open_call(crossing)["opened"],
        counts=(60, 20, 20, 5, 0),
        stop="tool_use",
        requests=1,
    )
    read(crossing)
    within = open_call(crossing)["opened"]
    close_call(crossing, within, counts=(0, 0, 1, 5, 0), stop="tool_use", requests=1)
    read(crossing)
    over = open_call(crossing)
    check(
        "the tool loop's next call opens while the input its calls reported is within the version's limit, and once past it the turn "
        "ends limit_input_tokens instead",
        within["attempt"] == 2
        and "opened" not in over
        and state(crossing) == "failed:limit_input_tokens",
        over,
    )

    # The source set (§7.1, §7.3): what each read ran under joins it, even a read that then failed, and a refusal before
    # any read adds nothing. The source-access check evaluates it in the agent's authority before every publication and
    # call: here the turn's grant no longer lists a permission a source used, in a transaction that then rolls back.
    sourced = Turn()
    ran(sourced, agent_id=reader["id"])
    close_call(sourced, open_call(sourced)["opened"], stop="tool_use", requests=3)
    read(sourced)
    read(
        sourced,
        "read_trades",
        [("trading_access", catalog, "ReadTrades")],
        "result_too_large",
        "{}",
    )
    unlisted = (
        "DELETE FROM security.delegation_permissions WHERE permission='ReadTrades' "
        f"AND delegation_id=(SELECT delegation_id FROM assistant.turns WHERE id='{sourced.id}');"
    )
    refused_step = after(unlisted, step_sql(sourced, **declining))
    declined(sourced, "tool_not_enabled")
    refused_open = after(unlisted, worker_sql("open_turn_call", sourced))
    opened = open_call(sourced)["opened"]
    refused_text = after(unlisted, worker_sql("append_turn_text", sourced, "'Hidden.'"))
    append(sourced, "Sourced.")
    close_call(sourced, opened)
    end(sourced)
    check(
        "a read joins the source set with what it ran under even when it then failed, a refusal before any read adds nothing, and a "
        "source the turn's grant no longer covers refuses a step's and text's publication and ends the turn access_changed at its next call",
        sources_of(sourced) == "market_access ReadMarketData,trading_access ReadTrades"
        and refused_step.get("refused") == "access_changed"
        and "sequence" not in refused_step
        and "opened" not in refused_open
        and refused_open["turn"]["outcome"] == "access_changed"
        and refused_text.get("refused") == "access_changed"
        and "sequence" not in refused_text
        and state(sourced) == "completed:-",
        (refused_step, refused_open, refused_text),
    )
    stepper = persona("stepper", ["trader"])
    grant(stepper, reader)
    silenced_steps = Turn()
    ran(silenced_steps, login("stepper"), agent_id=reader["id"])
    close_call(
        silenced_steps, open_call(silenced_steps)["opened"], stop="tool_use", requests=2
    )
    query(
        f"UPDATE security.role_grants SET revoked=true WHERE principal_id='{principal(login('stepper'))}';"
    )
    unpublished, again = (
        read(silenced_steps),
        declined(silenced_steps, "page_not_supported"),
    )
    ended = end(silenced_steps, "failed", "limit_elapsed")["turn"]
    check(
        "a step after its owner lost their role publishes nothing and records the refusal, though its read joins the source set; a later "
        "step records nothing, and the turn fails access_changed whatever the worker asks",
        unpublished.get("refused") == again.get("refused") == "access_changed"
        and "sequence" not in unpublished
        and query(
            f"SELECT count(*) FROM assistant.tool_steps WHERE turn_id='{silenced_steps.id}';"
        )
        == "1"
        and step_events(silenced_steps) == []
        and sources_of(silenced_steps) == "market_access ReadMarketData"
        and (ended["state"], ended["outcome"]) == ("failed", "access_changed"),
        (unpublished, again, ended),
    )

    def waited(name: str, write: Callable[[Any], str]):
        """The answer of the write `write` gives for a running turn of a new person's.

        The write is sent while a revocation of their role holds the epoch row, and the answer is taken once that
        revocation commits.

        Args:
            name: Names the new trader's synthetic login.
            write: Gives the SQL expression of a worker write for the turn.

        Returns:
            The turn and the write's answer.
        """
        grant(persona(name, ["trader"]), reader)
        turn = Turn()
        ran(turn, login(name), agent_id=reader["id"])
        close_call(turn, open_call(turn)["opened"], stop="tool_use", requests=1)
        sql = write(turn)
        thread, answers = holding(
            psql,
            environment,
            "SELECT 1 FROM security.epoch WHERE id=true FOR UPDATE",
            lambda: waits(
                lambda: as_worker(f"SELECT {sql}::text;"),
                sql.split("(")[0].removeprefix("assistant."),
            ),
            ending=f"UPDATE security.role_grants SET revoked=true WHERE principal_id='{principal(login(name))}';COMMIT",
        )
        thread.join(timeout=15)
        return turn, answers["answer"]

    def answered_then_opened(turn: Turn):
        declined(turn, "page_not_supported")
        return worker_sql("open_turn_call", turn)

    held_step, step_answer = waited(
        "waiting_step", lambda turn: step_sql(turn, **declining)
    )
    held_open, open_answer = waited("waiting_call", answered_then_opened)
    end(held_step, "failed", "limit_elapsed")
    check(
        "a step or a call waiting for a revocation of its owner's role in progress publishes or opens nothing once it commits, and the "
        "turn fails access_changed",
        step_answer.get("refused") == "access_changed"
        and "sequence" not in step_answer
        and "opened" not in open_answer
        and state(held_open) == state(held_step) == "failed:access_changed",
        (step_answer, open_answer),
    )

    # Without a request context, the source-access check answers what security.<access>() answers in one issued to the
    # turn's agent under its grant (§7.1), state by state, each made in a transaction that then rolls back.
    probe = Turn()
    ran(probe, agent_id=reader["id"])
    delegation = query(
        f"SELECT delegation_id FROM assistant.turns WHERE id='{probe.id}';"
    )
    reader_principal = query(
        f"SELECT principal_id FROM assistant.agents WHERE id='{reader['id']}';"
    )
    accesses = (
        ("market_access", "ReadMarketData", catalog),
        ("reference_access", "ReadMarketData", reference),
        ("trading_access", "ReadTrades", catalog),
        ("trading_access", "ReadTradeParties", catalog),
    )

    mirrored = ",".join(
        f"assistant.agent_access(t,'{access}','{permission}',{'NULL' if access == 'reference_access' else literal(catalog_id)},"
        f"{literal(catalog_id) if access == 'reference_access' else 'NULL'})::text"
        for access, permission, catalog_id in accesses
    )
    issued_access = ",".join(
        f"security.{access}('{catalog_id}','{permission}')::text"
        for access, permission, catalog_id in accesses
    )

    def compared(change):
        """After `change`, each access as an issued agent context answers it and as the source-access check does.

        Args:
            change: SQL run first in the rolled-back transaction.

        Returns:
            The issued context's answers and the source-access check's, each as comma-separated booleans.
        """
        return query(
            f"BEGIN;{change}\nSELECT concat_ws(',',{mirrored}) AS mirrored FROM assistant.turns t WHERE t.id='{probe.id}' \\gset\n"
            "SET SESSION AUTHORIZATION preview_authenticator;\n"
            f"SELECT security.issue_context('{ISSUER}','{reader_principal}','agent_credential','{contexts.tenant}','{contexts.workspace}',"
            f"'{delegation}','preview_runtime',60) AS token \\gset\n"
            "SET SESSION AUTHORIZATION preview_runtime;\nSELECT security.use_context(:'token');\n"
            f"SELECT concat_ws(',',{issued_access})||' '||:'mirrored';\nROLLBACK;"
        ).split()[-2:]

    states = {
        "current": "",
        "its grant revoked": f"UPDATE security.agent_delegations SET revoked=true WHERE id='{delegation}';",
        "its grant's term over": f"UPDATE security.agent_delegations SET granted_to=clock_timestamp() WHERE id='{delegation}';",
        "ReadTrades no longer granted": f"DELETE FROM security.delegation_permissions WHERE delegation_id='{delegation}' AND permission='ReadTrades';",
        **{
            f"the delegator's {permission}": f"DELETE FROM security.role_permissions WHERE role_id='{trader_role}' AND permission='{permission}';"
            for permission in ("ReadMarketData", "ReadTrades", "CreateDelegations")
        },
        "the delegator's membership": membership.format(trader_principal),
        "the delegator's principal": f"UPDATE security.principals SET enabled=false WHERE id='{trader_principal}';",
        "the agent's role": f"UPDATE security.role_grants SET revoked=true WHERE principal_id='{reader_principal}';",
        "ReadTrades in the agent's role": "DELETE FROM security.role_permissions WHERE role_id='a0000000-0000-0000-0000-000000000007' "
        "AND permission='ReadTrades';",
        "the agent's membership": membership.format(reader_principal),
        "the market catalog's scope": f"DELETE FROM security.market_catalog_scopes WHERE catalog_id='{catalog}';",
        "the reference catalog's scope": f"DELETE FROM security.reference_catalog_scopes WHERE catalog_id='{reference}';",
    }
    answers = {name: compared(change) for name, change in states.items()}
    # A disabled agent principal is issued no context, and the check answers nothing as accessible.
    unissued = query(
        f"BEGIN;UPDATE security.principals SET enabled=false WHERE id='{reader_principal}';"
        f"SELECT concat_ws(',',{mirrored}) FROM assistant.turns t WHERE t.id='{probe.id}';ROLLBACK;"
    )
    end(probe, "failed", "request_cancelled")
    check(
        "without a request context the source-access check answers each market, reference, trades and parties access as one issued to the "
        "turn's agent answers it: currently, and without the grant, its term, a permission it lists, the delegator's permission, "
        "CreateDelegations, membership or principal, the agent's role, a permission of it or its membership, or the catalog's scope; and "
        "for a disabled agent, which no context is issued to, nothing",
        answers["current"] == ["true,true,true,false"] * 2
        and all(answered == mirrored for answered, mirrored in answers.values())
        and all(
            answers[name][0] != answers["current"][0]
            for name in states
            if name != "current"
        )
        and unissued == "false,false,false,false",
        (answers, unissued),
    )

    # Earlier turns (§7.6): one is included only while its owner can still read every source it used and the covering
    # grant lists every permission those sources needed; each withheld one is named by a step, and an included one's
    # sources join the new turn's, with those of the turns it included.
    history = query(
        f"SELECT conversation_id FROM assistant.turns WHERE id='{sourced.id}';"
    )
    including = Turn()
    included = ran(
        including,
        agent_id=reader["id"],
        conversation=history,
        question="And the trades?",
    )
    end(including, "failed", "request_cancelled")
    check(
        "a follow-up includes an earlier turn whose sources its owner can read and its grant covers, and those sources join its own",
        [e["ordinal"] for e in included["started"]["earlier"]] == [1]
        and sources_of(including) == sources_of(sourced),
        included["started"],
    )
    fixture.publish(
        fixture.save(
            current(reader),
            usable,
            tools=("read_current_page", "read_market_data"),
            toolSteps=3,
        )
    )
    trader.call(
        f"{GRANTS}/grant",
        {"operationId": str(uuid4()), "agentId": reader["id"], "version": 2},
    )
    narrowed = Turn()
    asked = ask(
        narrowed,
        agent_id=reader["id"],
        version=2,
        conversation=history,
        question="What changed?",
    )
    withheld = [
        (kind, json.loads(payload))
        for kind, payload in (
            line.split(" ", 1)
            for line in query(
                f"SELECT string_agg(kind||' '||payload::text,E'\\n' ORDER BY sequence) FROM assistant.turn_events WHERE turn_id='{narrowed.id}';"
            ).splitlines()
        )
    ]
    check(
        "under a grant that no longer lists a permission its sources needed, an earlier turn is withheld, as is a turn that included it; "
        "each is named by a step after the accepted event, and the new turn still counts them",
        asked["turn"]["ordinal"] == 3
        and query(
            f"SELECT cardinality(included_turns) FROM assistant.turns WHERE id='{narrowed.id}';"
        )
        == "0"
        and [kind for kind, _ in withheld] == ["accepted", "step", "step"]
        and [payload for _, payload in withheld[1:]]
        == [{"withheld": 1}, {"withheld": 2}],
        withheld,
    )
    pin(narrowed)
    start(narrowed)
    close_call(narrowed, open_call(narrowed)["opened"], stop="tool_use", requests=1)
    read(narrowed)
    opened = open_call(narrowed)["opened"]
    append(narrowed, "Prices moved.")
    unscoped = (
        f"DELETE FROM security.market_catalog_scopes WHERE catalog_id='{catalog}';"
    )
    running_hidden = json.loads(
        contexts.rolled_back(
            unscoped,
            "trader",
            "human_interactive",
            contexts.workspace,
            "NULL",
            "SELECT assistant.unfinished_turn('api')::text;",
        ).splitlines()[-1]
    )["turn"]
    close_call(narrowed, opened)
    end(narrowed)
    contexts.rolled_back(
        f"UPDATE security.role_grants SET revoked=true WHERE principal_id='{reader_principal}';",
        "trader",
        "human_interactive",
        contexts.workspace,
        "NULL",
        refused(
            f"PERFORM {ask_sql(Turn(), agent_id=reader['id'], version=2, conversation=history)};",
            "access_changed",
        ),
    )
    check(
        "an ask whose included turns used a source the agent can no longer read is refused access_changed"
    )

    # The window (D249): a turn sends at most its version's last historyTurns earlier turns, in order, and records them; a turn
    # before the window is neither sent nor reported withheld.
    def conversed(agent_state: dict[str, Any], questions: tuple):
        turns, conversation = [], None
        for question in questions:
            turn = Turn()
            started = ran(
                turn,
                agent_id=agent_state["id"],
                conversation=conversation,
                question=question,
            )
            end(turn, "failed", "request_cancelled")
            conversation = query(
                f"SELECT conversation_id FROM assistant.turns WHERE id='{turn.id}';"
            )
            turns.append((turn, started))
        return turns

    windowed, forgetful = (
        agent("windowed", historyTurns=2),
        agent("forgetful", historyTurns=0),
    )
    grant(trader, windowed)
    grant(trader, forgetful)
    sent = conversed(windowed, ("First?", "Second?", "Third?", "Fourth?"))
    last, started = sent[-1]
    check(
        "a turn sends its version's last earlier turns in order, records exactly those, and reports no turn before the window withheld",
        [[e["ordinal"] for e in s["started"]["earlier"]] for _, s in sent]
        == [[], [1], [1, 2], [2, 3]]
        and [e["question"] for e in started["started"]["earlier"]]
        == ["Second?", "Third?"]
        and query(
            f"SELECT array_to_string(included_turns,',') FROM assistant.turns WHERE id='{last.id}';"
        )
        == f"{sent[1][0].id},{sent[2][0].id}"
        and "step" not in kinds(last).split(","),
        [s["started"]["earlier"] for _, s in sent],
    )
    check(
        "a version that sends no earlier turns sends none, and records none",
        all(
            s["started"]["earlier"] == []
            for _, s in conversed(forgetful, ("First?", "Second?"))
        ),
    )

    # The replay recheck (§7.1): once the owner can no longer read a source, here with the market catalog out of the
    # workspace's scope in a transaction that then rolls back, a turn that used it, and every turn including one, is read
    # with its answer and text hidden as access_changed and withheld from an ask; it needs no grant, so a revoked one
    # hides nothing.
    operation = query(
        f"SELECT operation_id FROM assistant.turns WHERE id='{narrowed.id}';"
    )
    hidden = [
        json.loads(line)
        for line in contexts.rolled_back(
            unscoped,
            "trader",
            "human_interactive",
            contexts.workspace,
            "NULL",
            f"SELECT assistant.stop_turn('api','{narrowed.id}')::text;"
            f"SELECT {ask_sql(Turn(), operation=operation, agent_id=reader['id'], version=2, conversation=history, question='What changed?')}::text;"
            "SELECT assistant.conversations('api')::text;"
            f"SELECT {ask_sql(Turn(), agent_id=reader['id'], version=2, conversation=history, question='Anything else?')}::text;"
            f"SELECT assistant.conversation('api','{history}',0)::text;",
        ).splitlines()
        if line.strip()
    ]
    stopped_answer, repeated, listed_now, followed_up, replayed = hidden
    texts = {
        e["turnId"]: e["payload"] for e in replayed["events"] if e["kind"] == "text"
    }
    latest_listed = next(k for k in listed_now["conversations"] if k["id"] == history)[
        "latestTurn"
    ]
    check(
        "a turn whose source its owner can no longer read, and every turn that included one, is answered by Stop, a repeated ask and the "
        "conversation and unfinished-turn reads with its answer and text hidden as access_changed, and an ask withholds them",
        all(
            (t["answer"], t["hidden"]) == ("", "access_changed")
            for t in replayed["turns"][:3]
        )
        and replayed["turns"][3]["hidden"] is None
        and (running_hidden["id"], running_hidden["answer"], running_hidden["hidden"])
        == (narrowed.id, "", "access_changed")
        and (
            stopped_answer["turn"]["hidden"],
            repeated["turn"]["hidden"],
            stopped_answer["turn"]["answer"],
        )
        == ("access_changed", "access_changed", "")
        and texts
        == {
            sourced.id: {"hidden": "access_changed"},
            narrowed.id: {"hidden": "access_changed"},
        }
        and followed_up["turn"]["ordinal"] == 4
        and [
            e["payload"]
            for e in replayed["events"]
            if e["turnId"] == followed_up["turn"]["id"]
        ][1:]
        == [{"withheld": 1}, {"withheld": 2}, {"withheld": 3}]
        and latest_listed["hidden"] == "access_changed",
        hidden,
    )
    before_narrowed = int(
        query(
            f"SELECT min(sequence)-1 FROM assistant.turn_events WHERE turn_id='{narrowed.id}';"
        )
    )
    stream_hidden, read_hidden = [
        json.loads(line)
        for line in contexts.rolled_back(
            unscoped,
            "trader",
            "human_interactive",
            contexts.workspace,
            "NULL",
            f"SELECT assistant.turn_stream('api','{history}',NULL,{before_narrowed},256)::text;"
            f"SELECT assistant.conversation('api','{history}',{before_narrowed})::text;",
        ).splitlines()
        if line.strip()
    ]
    check(
        "the stream's read hides a turn's text as the conversation read does once its owner can no longer read a source of it, and leaves "
        "its other events, its steps included, as they are",
        stream_hidden["turn"]["hidden"] == "access_changed"
        and stream_hidden["events"] == read_hidden["events"]
        and [e["payload"] for e in stream_hidden["events"] if e["kind"] == "text"]
        == [{"hidden": "access_changed"}]
        and [e["payload"] for e in stream_hidden["events"] if e["kind"] == "step"]
        == [
            {"withheld": 1},
            {"withheld": 2},
            {"ordinal": 1, "tool": "read_market_data"},
        ],
        stream_hidden,
    )
    compared = [as_0072(history, after, unscoped) for after in (0, before_narrowed)]
    check(
        "with a turn's answer hidden too, the conversation read answers byte for byte as 0072's did",
        all(current == replaced for current, replaced in compared)
        and "access_changed" in compared[0][0],
        compared,
    )
    revoked_grant = query(
        f"SELECT delegation_id FROM assistant.turns WHERE id='{narrowed.id}';"
    )
    trader.call(
        f"{GRANTS}/revoke", {"operationId": str(uuid4()), "grantId": revoked_grant}
    )
    replayed = as_person(
        "trader", f"SELECT assistant.conversation('api','{history}',0)::text;"
    )
    shown = streamed("trader", history, before_narrowed)
    check(
        "the replay recheck needs no grant, so a turn reads in full after its grant is revoked, in the conversation and the stream's reads",
        replayed["turns"][2]["answer"] == "Prices moved."
        and replayed["turns"][2]["hidden"] is None
        and shown["turn"]["hidden"] is None
        and [e["payload"] for e in shown["events"] if e["kind"] == "text"]
        == [{"text": "Prices moved."}],
        (replayed["turns"][2], shown),
    )
    for statement in (
        f"UPDATE assistant.tool_steps SET code='changed' WHERE turn_id='{sourced.id}';",
        f"DELETE FROM assistant.tool_steps WHERE turn_id='{sourced.id}';",
        f"UPDATE assistant.tool_read_access SET market_catalog_id=NULL WHERE turn_id='{sourced.id}';",
        f"DELETE FROM assistant.tool_read_access WHERE turn_id='{sourced.id}';",
    ):
        query(expect(statement, "55000"))
    for statement, code in (
        (
            (
                f"INSERT INTO assistant.tool_steps SELECT turn_id,99,id,'read_market_data',NULL,NULL,NULL,NULL,clock_timestamp() "
                f"FROM assistant.model_calls WHERE turn_id='{sourced.id}' LIMIT 1;"
            ),
            "23514",
        ),
        (
            (
                f"INSERT INTO assistant.tool_steps SELECT '{sourced.id}',99,id,'read_market_data',NULL,'{{}}',NULL,NULL,clock_timestamp() "
                f"FROM assistant.model_calls WHERE turn_id='{looping.id}' LIMIT 1;"
            ),
            "23503",
        ),
    ):
        query(expect(statement, code))
    check(
        "steps and what their reads ran under never change, a step without input is a refusal of its arguments, and a step answers its "
        "own turn's call"
    )

    # Records (§5.1) never move backward, even for the owner.
    rewriting = Turn()
    ran(rewriting)
    opened = open_call(rewriting)["opened"]
    escaped = as_worker(
        f"SELECT {worker_sql('append_turn_text', rewriting, 'repeat(chr(1),2048)')}::text;"
    )
    query(
        f"UPDATE assistant.turns SET publication_refused_at=clock_timestamp() WHERE id='{rewriting.id}';"
    )
    for statement in (
        f"UPDATE assistant.turns SET answer='Changed' WHERE id='{rewriting.id}';",
        f"UPDATE assistant.turns SET state='queued' WHERE id='{rewriting.id}';",
        f"UPDATE assistant.turns SET publication_refused_at=NULL WHERE id='{rewriting.id}';",
    ):
        query(expect(statement, "55000"))
    query(
        expect(
            f"UPDATE assistant.turns SET state='completed',ended_at=clock_timestamp() WHERE id='{rewriting.id}';",
            "23514",
        )
    )
    close_call(rewriting, opened, "cancelled", UNKNOWN, "unknown")
    end(rewriting, "failed", "request_cancelled")
    check(
        "a chunk of 2,048 bytes that escape the most fits its event, and a turn whose publication was refused fails access_changed "
        "whatever ending the worker reports",
        escaped["sequence"] > 0 and state(rewriting) == "failed:access_changed",
    )
    for statement in (
        f"UPDATE assistant.turn_events SET payload='{{}}' WHERE conversation_id='{conversation}' AND sequence=1;",
        f"DELETE FROM assistant.turn_events WHERE conversation_id='{conversation}';",
        f"UPDATE assistant.conversations SET read_through=read_through-1 WHERE id='{conversation}';",
        f"UPDATE assistant.conversations SET agent_id='{other_guide['id']}' WHERE id='{conversation}';",
        f"DELETE FROM assistant.conversations WHERE id='{conversation}';",
        f"UPDATE assistant.turns SET state='running',ended_at=NULL WHERE id='{first.id}';",
        f"UPDATE assistant.turns SET question='Changed?' WHERE id='{first.id}';",
        f"UPDATE assistant.turns SET answer='Rewritten.' WHERE id='{first.id}';",
        f"UPDATE assistant.turns SET ended_at=clock_timestamp() WHERE id='{first.id}';",
        f"DELETE FROM assistant.turns WHERE id='{first.id}';",
    ):
        query(expect(statement, "55000"))
    check(
        "events never change, a conversation changes only what its owner read and only forward, a running turn's answer only grows, a "
        "refused publication stays recorded and its turn never completes, and a turn never moves backward or changes once ended"
    )

    # A pin waits for publication and constructs its own runtime source.
    waiting_turn = Turn()
    ask(waiting_turn)
    occupied = contexts_count()
    thread, answers = holding(
        psql,
        environment,
        f"SET SESSION AUTHORIZATION preview_runtime;SELECT security.use_context('{issued('risk')}');"
        f"SELECT security.resolve_operation_context('{catalog}','{EFFECTIVE}',NULL);SELECT security.finish_operation_read()",
        lambda: waits(lambda: pin(waiting_turn), "pin_turn"),
        ending="COMMIT",
    )
    thread.join(timeout=15)
    check(
        "a record write waiting for publication records its own input once",
        "answer" in answers
        and contexts_count() == occupied + 1
        and state(waiting_turn) == "queued:-",
        answers,
    )
    end(waiting_turn, "failed", "request_cancelled")
    reserving = Turn()
    ask(reserving)

    # An ask or record write whose authority lapses while it waits is refused at its own recheck, writing nothing.
    records, before = query(RECORDS), contexts_count()
    lapsed = contexts.expiring(
        psql,
        environment,
        "context",
        admission,
        f"SELECT {ask_sql(Turn())};",
        held=("security.principals", "RowShareLock"),
        subject="trader",
    )
    lapsed_agent = contexts.expiring(
        psql,
        environment,
        "context",
        f"SELECT 1 FROM assistant.agents WHERE id='{guide['id']}' FOR UPDATE",
        f"SELECT {ask_sql(Turn())};",
        held=("assistant.turns", "RowShareLock"),
        subject="trader",
    )
    lapsed_pin = contexts.expiring(
        psql,
        environment,
        "context",
        "SELECT pg_advisory_xact_lock(730849102)",
        f"SELECT {pin_sql(reserving)};",
        held=("assistant.turns", "RowShareLock"),
        subject="trader",
    )
    unwritten = query(RECORDS) == records and contexts_count() == before
    end(reserving, "failed", "request_cancelled")
    retained_wait = Turn()
    ask(retained_wait, mode="retained", context=retained)
    records = query(RECORDS)
    lapsed_retained = contexts.expiring(
        psql,
        environment,
        "context",
        f"SELECT 1 FROM assistant.turns WHERE id='{retained_wait.id}' FOR UPDATE",
        f"SELECT {pin_sql(retained_wait)};",
        subject="trader",
    )
    check(
        "an ask waiting for admission or for its agent and a record write waiting for its turn or to capture are refused at their own "
        "recheck once their authority lapses, writing nothing",
        lapsed_in(lapsed, "ask_turn")
        and lapsed_in(lapsed_agent, "ask_turn")
        and lapsed_in(lapsed_pin, "pin_turn")
        and lapsed_in(lapsed_retained, "pin_turn")
        and unwritten
        and query(RECORDS) == records,
        (lapsed, lapsed_agent, lapsed_pin, lapsed_retained),
    )
    end(retained_wait, "failed", "request_cancelled")

    # The running-turn resolver is a distinct mutation contract: no admission capture, exact retry, and fresh authority.
    requested = Turn()
    ask(requested)
    start(requested)

    def resolve_sql(
        turn: Turn,
        token: bytes | None = None,
        pins: str = "NULL",
        date: str = EFFECTIVE,
    ):
        return f"assistant.resolve_turn_context('{turn.id}',{bytea(token or turn.token)},'{date}',{pins})"

    unresolved_records, unresolved_count = query(RECORDS), contexts_count()
    contexts.runtime(
        "trader",
        refused(
            f"PERFORM {resolve_sql(requested, token=secrets.token_bytes(32))};",
            "agent_runtime_unavailable",
        ),
    )
    contexts.runtime("risk", expect(f"PERFORM {resolve_sql(requested)};", "42501"))
    check(
        "requested context resolution refuses a wrong token or owner without recording a context",
        query(RECORDS) == unresolved_records and contexts_count() == unresolved_count,
    )
    resolved = as_person("trader", f"SELECT {resolve_sql(requested)};")
    resolved_records = query(RECORDS)
    retry = as_person("trader", f"SELECT {resolve_sql(requested)};")
    conflicting_pins = resolve_sql(requested, pins="'{}'::jsonb")
    contexts.runtime("trader", refused(f"PERFORM {conflicting_pins};", "turn_conflict"))
    contexts.runtime(
        "trader",
        refused(
            f"PERFORM {resolve_sql(requested, date='2020-12-19')};", "turn_conflict"
        ),
    )
    check(
        "requested context resolution returns the exact first outcome and refuses different pins or dates",
        retry == resolved
        and contexts_count() == unresolved_count + 1
        and query(RECORDS) == resolved_records,
    )
    end(requested, "failed", "request_cancelled")

    expiring_read = Turn()
    ask(expiring_read)
    start(expiring_read)
    before_records, before_contexts = query(RECORDS), contexts_count()
    expired_read = contexts.expiring(
        psql,
        environment,
        "context",
        "SELECT pg_advisory_xact_lock(730849102)",
        f"SELECT {resolve_sql(expiring_read)};",
        held=("assistant.turns", "RowShareLock"),
        subject="trader",
    )
    check(
        "context authority expiring during requested capture rolls back every context and pin",
        expired_read is not None
        and "42501" in expired_read
        and query(RECORDS) == before_records
        and contexts_count() == before_contexts,
    )
    end(expiring_read, "failed", "request_cancelled")

    cancelling_read = Turn()
    ask(cancelling_read)
    start(cancelling_read)
    before_contexts = contexts_count()
    thread, answers = holding(
        psql,
        environment,
        f"SELECT 1 FROM assistant.turns WHERE id='{cancelling_read.id}' FOR UPDATE",
        lambda: waits(
            lambda: contexts.runtime(
                "trader",
                refused(
                    f"PERFORM {resolve_sql(cancelling_read)};", "turn_state_conflict"
                ),
            ),
            "resolve_turn_context",
        ),
        ending=f"SELECT assistant.request_cancel('{cancelling_read.id}',NULL);COMMIT",
    )
    thread.join(timeout=15)
    check(
        "a cancellation committed while resolution waits prevents its capture",
        "answer" in answers
        and state(cancelling_read) == "cancel_requested:-"
        and contexts_count() == before_contexts
        and query(
            f"SELECT context_id IS NULL AND pins IS NULL FROM assistant.turns WHERE id='{cancelling_read.id}';"
        )
        == "t",
    )
    end(cancelling_read, "failed", "request_cancelled")

    # Recovery (§7.4): a worker start waits for a worker write in flight, then interrupts every turn an earlier
    # generation left queued, running or cancel requested, closing its open call.
    raced, running, stopping = Turn(), Turn(), Turn()
    ask(raced)
    ran(running, login("analyst"))
    opened = open_call(running)["opened"]
    append(running, "Early ")
    ran(stopping, "risk")
    stop(stopping, "risk")

    def race():
        thread, answers = waits(lambda: pin(raced), "pin_turn")
        worker.stop()
        successor = Worker(psql, environment, query, start=False)
        successor.send("SELECT assistant.start_worker();")
        waiting(query, 1, "assistant.start_worker")
        return thread, answers, successor

    thread, answers, successor = holding(
        psql, environment, "SELECT pg_advisory_xact_lock(730849102)", race
    )
    thread.join(timeout=15)
    successor.generation = int(successor.receive())
    worker = successor
    interrupted = json.loads(
        query(
            f"SELECT row_to_json(t)::text FROM assistant.turns t WHERE id='{running.id}';"
        )
    )
    check(
        "a worker start waits for a write in flight, then interrupts every turn an earlier generation left unfinished, once, closing its "
        "open call and keeping its published text marked incomplete",
        answers["answer"]["turn"]["context"]["contextId"]
        and state(raced) == "interrupted:-"
        and (interrupted["state"], interrupted["answer"], interrupted["incomplete"])
        == ("interrupted", "Early ", True)
        and closed(opened["call"]) == "interrupted:unknown"
        and state(stopping) == "interrupted:-"
        and kinds(running) == "accepted,text,usage,interrupted",
        interrupted,
    )
    worker_refuses("end_turn", running, "'failed'", "'limit_elapsed'")
    worker_refuses("record_tool_step", running, *DECLINED)
    refusal("trader", "agent_runtime_unavailable", generation=worker.generation - 1)
    orphan = Turn()
    ran(orphan)
    worker.stop()
    worker_refuses("open_turn_call", orphan)
    refusal("risk", "agent_runtime_unavailable")
    check(
        "while no session holds the worker lock, no ask or worker write is accepted",
        state(orphan) == "running:-",
    )
    worker = Worker(psql, environment, query)
    check("the next worker interrupts that turn", state(orphan) == "interrupted:-")
    worker.stop()
    print(f"{passed} turn checks passed.", flush=True)
    return passed
