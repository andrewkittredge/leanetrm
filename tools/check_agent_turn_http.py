"""Turns over HTTP (docs/ai-assistant.md §7.2, §7.4, §7.5, §7.6, §8).

An ask in the person's session and the worker running it against the loopback fake provider: the request it sends,
its text, usage and ending, a repeat, the knowledge an ask may name, Stop and the sources that cancel a turn
mid-stream, its limits, a worker that loses its generation, and the owner's reads; owned synthetic preview only. Its
agents have no tools, which the tool checks that follow give theirs. Runs after the SQL turn checks, which leave the
agent-worker lock free for the API to take again, and hands its administrator and trader sessions to the tool and
stream checks that follow, so they open none.
"""

from __future__ import annotations

import json
import subprocess
import threading
import time
from collections.abc import Callable
from pathlib import Path
from typing import TYPE_CHECKING, Any
from uuid import uuid4

from tools.assistant_context import Contexts
from tools.assistant_fixture import Fixture
from tools.check_provider_tests import HOLDERS, KEY, Worker
from tools.fake_model_provider import USAGE, event, recording, status, stream
from tools.preview_client import PreviewClient, initial_frame

if TYPE_CHECKING:
    from tools.check_agent_turns import Turn
    from tools.fake_model_provider import FakeProvider, Trap

ASK, STOP, GRANTS = "assistant/turns/ask", "assistant/turns/stop", "assistant/grants"
REPORT = {"page": "curves", "selection": {"view": "curve", "curve": "future"}}
QUESTION = "What does this page show?"
INSTRUCTIONS = "Synthetic agent instructions."
ENDED = ("completed", "failed", "cancelled", "interrupted")


def opening(model: str, text: str):
    """A Messages stream up to its first text delta, as message_start reports the input.

    Args:
        model: Model identifier reported in message_start.
        text: Text of the first content block delta.

    Returns:
        The server-sent event text of the stream's opening.
    """
    start = {k: v for k, v in USAGE.items() if k != "output_tokens_details"} | {
        "output_tokens": 1,
        "service_tier": "standard",
        "inference_geo": "global",
    }
    return (
        event(
            "message_start",
            {
                "type": "message_start",
                "message": {
                    "id": "msg_synthetic_turn",
                    "type": "message",
                    "role": "assistant",
                    "model": model,
                    "content": [],
                    "stop_reason": None,
                    "stop_sequence": None,
                    "usage": start,
                },
            },
        )
        + event(
            "content_block_start",
            {
                "type": "content_block_start",
                "index": 0,
                "content_block": {"type": "text", "text": ""},
            },
        )
        + delta(text)
    )


def delta(text: str):
    """A content block delta event that streams `text`.

    Args:
        text: Text appended to content block 0.

    Returns:
        The server-sent event text.
    """
    return event(
        "content_block_delta",
        {
            "type": "content_block_delta",
            "index": 0,
            "delta": {"type": "text_delta", "text": text},
        },
    )


def closing(stop: str = "end_turn"):
    """The rest of the stream that `opening` began.

    Args:
        stop: Stop reason reported in message_delta.

    Returns:
        The server-sent event text that ends the message.
    """
    return (
        event("content_block_stop", {"type": "content_block_stop", "index": 0})
        + event(
            "message_delta",
            {
                "type": "message_delta",
                "delta": {"stop_reason": stop, "stop_sequence": None},
                "usage": USAGE,
            },
        )
        + event("message_stop", {"type": "message_stop"})
    )


def run_checks(
    url: str,
    query: Callable[[str], Any],
    psql: list[Path | str],
    manifest: dict[str, Any],
    environment: dict[str, str],
    log: Path,
    fake: FakeProvider,
    trap: Trap,
):
    """Runs the HTTP turn checks; returns the administrator and trader sessions.

    Args:
        url: Base URL of the preview API for new sessions.
        query: Runs SQL on the preview database and returns its text result.
        psql: psql command line for the session that holds the epoch row.
        manifest: Preview manifest with the catalog ids.
        environment: Environment for the psql process.
        log: API log file that must never contain the provider key.
        fake: Loopback fake provider that serves scripted responses.
        trap: Proxy trap that must record no connections.

    Returns:
        The administrator and trader sessions, for the checks that follow.
    """
    assert not fake.script, "An earlier suite left responses scripted."
    contexts = Contexts(query, manifest)
    passed = 0
    stalled = []

    def check(
        name: str, condition: bool = True, observed: list[Any] | tuple | None = None
    ):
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
        return f"synthetic_http_turn_{name}_{stamp}"

    def persona(name: str, roles: list[str]):
        session = client("admin")
        session.call(
            "admin/create",
            {
                "operationId": str(uuid4()),
                "login": login(name),
                "name": f"Synthetic HTTP turn {name}",
                "kind": "human",
                "roles": roles,
            },
        )
        session.call("profile", {"profile": login(name)})
        return session

    admin, trader = client("admin"), client("trader")
    fixture = Fixture(
        admin, query, manifest, contexts.administrator, stamp, "http turn"
    )
    fixture.qualify()
    model_name = f"model-turn-http-{stamp}"
    model = fixture.model(model_name)

    def agent(name: str, **limits):
        return fixture.publish(
            fixture.save(fixture.create(f"http turn {name}"), model, tools=(), **limits)
        )

    def grant(session: PreviewClient, agent_state: dict[str, Any]):
        return session.call(
            f"{GRANTS}/grant",
            {"operationId": str(uuid4()), "agentId": agent_state["id"], "version": 1},
        )

    guide = agent("guide")
    grant(trader, guide)

    def frame_of(session: PreviewClient):
        return initial_frame(session.call("workspace/navigation"), "2020-12-18")

    frame = frame_of(trader)

    def ask(
        session=trader,
        question: str = QUESTION,
        agent_state=None,
        knowledge=None,
        operation: str | None = None,
        conversation=None,
        expected: int = 200,
        at=None,
    ):
        body = {
            "operationId": operation or str(uuid4()),
            "conversationId": conversation,
            "agentId": (agent_state or guide)["id"],
            "version": 1,
            "question": question,
            "pageReport": REPORT,
            "knowledge": knowledge
            or {"mode": "current", "contextId": None, "frameId": (at or frame)["id"]},
        }
        return session.call(ASK, body, expected=expected)

    def read(turn, session: PreviewClient = trader):
        conversation = session.call(
            f"assistant/conversations/{turn['conversationId']}?after=0"
        )
        return next(t for t in conversation["turns"] if t["id"] == turn["id"]), [
            e for e in conversation["events"] if e["turnId"] == turn["id"]
        ]

    def settled(
        turn,
        session=trader,
        timeout: int = 15,
        until: Callable[[Any, Any], bool] = lambda t, events: t["state"] in ENDED,
    ):
        """The turn and its events once `until` holds, by default once the turn has ended.

        Args:
            turn: Turn to read, with its id and conversation id.
            session: Session that reads the conversation.
            timeout: Seconds to wait before the check fails.
            until: Predicate on the turn and its events that ends the wait.

        Returns:
            The current turn and its events.
        """
        deadline = time.monotonic() + timeout
        while True:
            current, events = read(turn, session)
            if until(current, events):
                return current, events
            assert time.monotonic() < deadline, (current, events)
            time.sleep(0.05)

    def texting(turn: Turn, session: PreviewClient = trader):
        """The turn once its first text was published.

        Args:
            turn: Turn to read.
            session: Session that reads the conversation.

        Returns:
            The current turn and its events.
        """
        return settled(
            turn,
            session,
            until=lambda t, events: any(e["kind"] == "text" for e in events),
        )

    def stalling(text: str = "Partial "):
        """A response that streams `text` and then waits; the checks release whatever is left at the end.

        Args:
            text: Text streamed before the response waits.

        Returns:
            The event that releases the rest of the response.
        """
        release = threading.Event()
        stalled.append(release)
        fake.respond(
            stream(opening(model_name, text), release, delta("more.") + closing())
        )
        return release

    def sent():
        return len(fake.received)

    def pinging(text: str = "Partial "):
        """A response that streams `text`, then keeps its connection busy with comments.

        The comments go on until the client drops the connection, which `dropped` records. Once `more` is set, it sends
        one more delta first.

        Args:
            text: Text streamed before the comments start.

        Returns:
            The `more` and `dropped` events.
        """
        more, dropped = threading.Event(), threading.Event()

        def respond(handler):
            handler.send_response(200)
            handler.send_header("Content-Type", "text/event-stream")
            handler.end_headers()
            pending, deadline = opening(model_name, text), time.monotonic() + 60
            try:
                while time.monotonic() < deadline:
                    handler.wfile.write(pending.encode())
                    handler.wfile.flush()
                    pending = ": ping\n\n"
                    if more.is_set():
                        more.clear()
                        pending = delta("more.")
                    time.sleep(0.1)
            except OSError:
                dropped.set()

        fake.respond(respond)
        return more, dropped

    def hold_epoch():
        """Holds the epoch row FOR UPDATE in a session of its own until the returned session's input is closed.

        Returns:
            The psql process holding the lock.
        """
        holder = subprocess.Popen(
            psql,
            env=environment,
            stdin=subprocess.PIPE,
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
            text=True,
        )
        holder.stdin.write(
            "BEGIN;\nSELECT 1 FROM security.epoch WHERE id=true FOR UPDATE;\n"
        )
        holder.stdin.flush()
        deadline = time.monotonic() + 10
        while (
            query(
                "SELECT count(*) FROM pg_stat_activity WHERE state='idle in transaction' "
                "AND query='SELECT 1 FROM security.epoch WHERE id=true FOR UPDATE;';"
            )
            != "1"
        ):
            assert time.monotonic() < deadline, "The epoch row was not held."
            time.sleep(0.05)
        return holder

    def outcomes(turn: dict[str, Any]):
        """The turn's call outcomes, in attempt order.

        Args:
            turn: Turn whose model calls are read.

        Returns:
            The outcomes joined by spaces.
        """
        return query(
            f"SELECT string_agg(o.outcome,' ' ORDER BY c.attempt) FROM assistant.model_calls c JOIN assistant.model_call_outcomes o "
            f"ON o.call_id=c.id WHERE c.turn_id='{turn['id']}';"
        )

    # Asking (§7.2, §7.4, §8): the ask admits and hands the selected turn to the worker, which completes it.
    requests = sent()
    fake.respond(stream(recording(model_name, text="The page shows test_curve.")))
    asked = ask()
    turn, events = settled(asked["turn"])
    usage = next(e["payload"] for e in events if e["kind"] == "usage")
    check(
        "an ask is admitted with its selected frame and no financial context and run by the worker to completion, keeping the streamed answer "
        "and closing with its usage before its terminal event",
        asked["turn"]["state"] in ("queued", "running")
        and asked["turn"]["context"]["contextId"] is None
        and asked["turn"]["context"]["frameId"] == frame["id"]
        and query(
            f"SELECT pins IS NULL AND recorded_at IS NULL FROM assistant.turns WHERE id='{turn['id']}';"
        )
        == "t"
        and (turn["state"], turn["answer"], turn["incomplete"])
        == ("completed", "The page shows test_curve.", False)
        and [e["kind"] for e in events] == ["accepted", "text", "usage", "completed"]
        and usage["calls"] == 1
        and usage["uncachedInput"] == {"count": 21, "unknownCalls": 0}
        and usage["output"] == {"count": 9, "unknownCalls": 0},
        (turn, events),
    )
    request = fake.received[-1]
    body = json.loads(request["body"])
    check(
        "the turn's one request goes to the check endpoint with the key in its own header: only the configured version's "
        "instructions, the question, its output limit and effort, and, for a version without tools, none",
        sent() == requests + 1
        and (request["method"], request["path"]) == ("POST", "/v1/messages")
        and dict(request["headers"])["x-api-key"] == KEY
        and KEY[-4:].encode() not in request["body"]
        and body
        == {
            "model": model_name,
            "max_tokens": 2048,
            "stream": True,
            "system": [{"type": "text", "text": INSTRUCTIONS}],
            "messages": [
                {"role": "user", "content": [{"type": "text", "text": QUESTION}]}
            ],
            "thinking": {"type": "adaptive", "display": "omitted"},
            "output_config": {"effort": "low"},
            "service_tier": "standard_only",
            "inference_geo": "global",
        },
        body,
    )
    requests = sent()
    repeated = trader.call(
        ASK,
        {
            "operationId": query(
                f"SELECT operation_id FROM assistant.turns WHERE id='{turn['id']}';"
            ),
            "conversationId": None,
            "agentId": guide["id"],
            "version": 1,
            "question": QUESTION,
            "pageReport": REPORT,
            "knowledge": {"mode": "current", "contextId": None, "frameId": frame["id"]},
        },
    )
    check(
        "repeating the ask answers with its turn as it stands and sends nothing",
        repeated == {"turn": turn} and sent() == requests,
        repeated,
    )

    # A follow-up sends each earlier turn as labeled history (§7.6).
    fake.respond(stream(recording(model_name, text="It was captured then.")))
    followed, _ = settled(
        ask(question="And the cutoff?", conversation=turn["conversationId"])["turn"]
    )
    sent_text = json.loads(fake.received[-1]["body"])["messages"][0]["content"][0][
        "text"
    ]
    check(
        "a follow-up sends the earlier turn as history, labeled with its ending and pinned context, then the question",
        followed["state"] == "completed"
        and sent_text
        == f"Earlier turn 1 (completed; no pinned context):\nQuestion: {QUESTION}\nAnswer: The page shows test_curve.\n\nCurrent question: And the cutoff?",
        sent_text,
    )

    # Text is coalesced and published in pieces of at most 2,048 bytes (§7.4).
    pieces = [f"Part {n} of a long answer: " + "€" * 300 + ". " for n in range(8)]
    fake.respond(
        stream(
            opening(model_name, pieces[0])
            + "".join(delta(p) for p in pieces[1:])
            + closing()
        )
    )
    long, events = settled(ask()["turn"])
    texts = [e["payload"]["text"] for e in events if e["kind"] == "text"]
    check(
        "an answer streamed in many deltas at once is coalesced and published whole and in order, in pieces of at most 2,048 bytes",
        (long["state"], long["answer"]) == ("completed", "".join(pieces))
        and "".join(texts) == long["answer"]
        and all(len(t.encode()) <= 2048 for t in texts)
        and len(texts) < len(pieces),
        [len(t.encode()) for t in texts],
    )

    # What an ask may pin (§7.2): never a default, never a fallback.
    for knowledge, code, status_code in (
        (
            {"mode": "current", "contextId": None, "frameId": str(uuid4())},
            "snapshot_missing",
            422,
        ),
        (
            {"mode": "retained", "contextId": str(uuid4()), "frameId": None},
            "context_required",
            422,
        ),
        (
            {"mode": "elsewhere", "contextId": None, "frameId": frame["id"]},
            "context_required",
            422,
        ),
    ):
        refused = ask(knowledge=knowledge, expected=status_code)
        assert refused["code"] == code, (knowledge, refused)
    check(
        "working data is asked at a frame of the session, and a retained context only while the session has it selected"
    )
    viewing = client("trader")
    viewing.opener.addheaders = [("X-OpenETRM-View", str(uuid4()))]
    viewing.bootstrap()
    selected = viewing.call(
        "market/context",
        {
            "effectiveOn": "2020-12-18",
            "mode": "current",
            "selection": "latest_correction",
        },
    )["context"]
    past = frame_of(viewing)
    captures = (
        "SELECT count(*) FROM assistant.turns WHERE requested_known_at IS NOT NULL;"
    )
    before = query(captures)
    refused = ask(viewing, at=past, expected=422)
    assert query(captures) == before
    fake.respond(stream(recording(model_name, text="It was so then.")))
    retained = settled(
        ask(
            viewing,
            knowledge={
                "mode": "retained",
                "contextId": selected["contextId"],
                "frameId": past["id"],
            },
        )["turn"],
        viewing,
    )[0]
    check(
        "an admitted historical turn owns the exact selected coordinates and a refused working-data ask retains nothing",
        refused["code"] == "context_required"
        and (
            retained["state"],
            retained["context"]["mode"],
            retained["context"]["contextId"],
        )
        == ("completed", "retained", selected["contextId"])
        and query(
            f"SELECT pins IS NULL AND input_known_at IS NULL "
            f"AND requested_context='{selected['contextId']}' AND requested_business_on='{selected['effectiveOn']}'::date "
            f"AND requested_known_at='{selected['knownAt']}'::timestamptz AND requested_system_id IS NOT NULL AND requested_timeline>0 "
            f"FROM assistant.turns WHERE id='{retained['id']}';"
        )
        == "t"
        and int(query(captures)) == int(before) + 1,
        (refused, retained),
    )
    risk = client("risk")
    check(
        "an ask without a covering grant is refused",
        ask(risk, at=frame_of(risk), expected=403)["code"] == "grant_required",
    )

    # Stop (§7.4): the call in flight is cancelled, its usage recorded, and the turn ends cancelled.
    stalling()
    stopped = ask()["turn"]
    texting(stopped)
    check(
        "a person with an active turn is refused another",
        ask(expected=409)["code"] == "turn_active",
    )
    requested = trader.call(STOP, {"turnId": stopped["id"]})["turn"]
    ended, events = settled(stopped)
    usage = next(e["payload"] for e in events if e["kind"] == "usage")
    check(
        "Stop requests the cancel, the worker cancels the call in flight, and the turn ends cancelled keeping the text published "
        "before, marked incomplete, with the call's usage unknown, since a cancelled stream reports no final count (§6.2)",
        requested["state"] in ("cancel_requested", "cancelled")
        and (ended["state"], ended["outcome"], ended["answer"], ended["incomplete"])
        == ("cancelled", None, "Partial ", True)
        and outcomes(ended) == "cancelled"
        and usage["calls"] == 1
        and all(
            usage[d] == {"count": 0, "unknownCalls": 1}
            for d in ("uncachedInput", "cacheRead", "cacheWrite", "output", "reasoning")
        ),
        (ended, usage),
    )

    # The sources that cancel a turn reach the worker mid-stream (§7.5).
    switching = client("trader")
    stalling()
    switched = ask(switching, at=frame_of(switching))["turn"]
    texting(switched, switching)
    switching.call("profile", {"profile": "trader"})
    check(
        "a profile switch cancels the turns its session asked with session_ended",
        settled(switched)[0]["outcome"] == "session_ended",
    )
    stalling()
    disabled = ask()["turn"]
    texting(disabled)
    fixture.provider_change("disable")
    check(
        "provider Disable cancels a turn mid-stream with model_provider_disabled",
        settled(disabled)[0]["outcome"] == "model_provider_disabled",
    )
    fixture.qualify()

    # The publication recheck (§7.1): text after a revocation is refused, and the turn fails access_changed.
    silenced = persona("silenced", ["trader"])
    grant(silenced, guide)
    release = stalling()
    lost = ask(silenced, at=frame_of(silenced))["turn"]
    texting(lost, silenced)
    query(
        f"UPDATE security.role_grants SET revoked=true WHERE principal_id=(SELECT principal_id FROM security.identity_bindings "
        f"WHERE subject='{login('silenced')}');"
    )
    release.set()
    ended = settled(lost, silenced)[0]
    check(
        "text after a role revocation is refused, and the turn fails access_changed keeping what it published, marked incomplete",
        (ended["state"], ended["outcome"], ended["answer"], ended["incomplete"])
        == ("failed", "access_changed", "Partial ", True),
        ended,
    )

    # A publication the database does not take stops the call in flight, which is closed, and the turn fails
    # agent_runtime_unavailable (§7.4): here an append that waits past its bound for the epoch row while the call still
    # streams. The row is held until the turn has ended, which no request can see meanwhile.
    more, dropped = pinging()
    unwritten = ask()["turn"]
    texting(unwritten)
    holder = hold_epoch()
    try:
        more.set()
        deadline = time.monotonic() + 30
        while (
            query(f"SELECT state FROM assistant.turns WHERE id='{unwritten['id']}';")
            not in ENDED
        ):
            assert time.monotonic() < deadline, (
                "The turn did not end while its text could not be published."
            )
            time.sleep(0.05)
    finally:
        holder.stdin.close()
        holder.wait(timeout=30)
    ended = settled(unwritten)[0]
    check(
        "a publication the database does not take stops the call in flight and closes it, and the turn fails "
        "agent_runtime_unavailable, keeping the text published before, marked incomplete",
        (ended["state"], ended["outcome"], ended["answer"], ended["incomplete"])
        == ("failed", "agent_runtime_unavailable", "Partial ", True)
        and outcomes(ended) == "cancelled"
        and dropped.wait(timeout=5),
        (ended, outcomes(ended)),
    )

    # Limits and provider endings (§7.5).
    # Long enough for the call to open, so the stalled response is this turn's.
    hasty = agent("hasty", elapsedSeconds=5, readSeconds=5)
    grant(trader, hasty)
    stalling()
    requests = sent()
    elapsed = settled(ask(agent_state=hasty)["turn"], timeout=20)[0]
    check(
        "a turn past its elapsed limit fails limit_elapsed, its call closed so, keeping the text published before, marked incomplete",
        (elapsed["state"], elapsed["outcome"], elapsed["answer"], elapsed["incomplete"])
        == ("failed", "limit_elapsed", "Partial ", True)
        and outcomes(elapsed) == "limit_elapsed"
        and sent() == requests + 1,
        (elapsed, outcomes(elapsed)),
    )
    for stop, outcome in (
        ("max_tokens", "limit_output_tokens"),
        ("refusal", "model_refused"),
    ):
        fake.respond(stream(opening(model_name, "Cut ") + closing(stop)))
        ended = settled(ask()["turn"])[0]
        assert (ended["state"], ended["outcome"]) == ("failed", outcome), (stop, ended)
    fake.respond(
        status(
            529,
            {
                "type": "error",
                "error": {"type": "overloaded_error", "message": "Synthetic overload"},
            },
        )
    )
    requests = sent()
    overloaded = settled(ask()["turn"])[0]
    check(
        "a response stopped at the output limit fails limit_output_tokens, a refusal model_refused, and an overload after sending, "
        "whose input is unknown, fails model_provider_overloaded without a retry",
        (overloaded["state"], overloaded["outcome"])
        == ("failed", "model_provider_overloaded")
        and sent() == requests + 1,
        overloaded,
    )

    # Refusals (§8), each with its status, sending nothing.
    requests = sent()
    operation = query(
        f"SELECT operation_id FROM assistant.turns WHERE id='{turn['id']}';"
    )
    for overrides, code, status_code in (
        ({"question": "a" * 4001}, "question_too_long", 422),
        ({"question": ""}, "turn_input", 422),
        ({"operation": operation, "question": "Something else?"}, "turn_conflict", 409),
        (
            {"agent_state": hasty, "conversation": turn["conversationId"]},
            "conversation_agent_mismatch",
            409,
        ),
    ):
        refused = ask(expected=status_code, **overrides)
        assert refused["code"] == code, (overrides, refused)
    check(
        "a question too long or missing, a conflicting repeat and a conversation with another agent are refused with their statuses, "
        "as is Stop for an unknown turn, sending nothing",
        trader.call(STOP, {"turnId": str(uuid4())}, expected=404)["code"]
        == "turn_not_found"
        and sent() == requests,
    )

    # One worker per database (§7.4): a worker that loses its connection ends its generation, stopping and closing the
    # call in flight, and the next worker interrupts the turn.
    _, dropped = pinging()
    orphan = ask()["turn"]
    texting(orphan)
    query(f"SELECT pg_terminate_backend(pid) FROM({HOLDERS})h;")
    deadline = time.monotonic() + 10
    while query(f"SELECT count(*) FROM({HOLDERS})h;") != "0" or not outcomes(orphan):
        assert time.monotonic() < deadline, (
            "The worker kept its lock or its call after losing its connection."
        )
        time.sleep(0.05)
    successor = Worker(psql, environment, query)
    check(
        "a worker that loses its connection releases the lock and stops and closes the call in flight, and the next worker "
        "interrupts the turn",
        outcomes(orphan) == "cancelled"
        and dropped.wait(timeout=5)
        and settled(orphan)[0]["state"] == "interrupted",
        outcomes(orphan),
    )
    check(
        "while another session holds the lock, an ask is refused agent_runtime_unavailable",
        ask(expected=503)["code"] == "agent_runtime_unavailable",
    )
    successor.stop()
    fake.respond(stream(recording(model_name, text="Back.")))
    check(
        "once the lock is free again, the next ask starts a generation and completes",
        settled(ask()["turn"])[0]["state"] == "completed",
    )

    # Reads (§8).
    listed = trader.call("assistant/conversations")["conversations"]
    marked = trader.call(
        "assistant/conversations/read",
        {"conversationId": turn["conversationId"], "through": 1},
    )["conversation"]
    check(
        "a person lists their own conversations, reads their unfinished turn and marks a conversation read, and no other person sees them",
        turn["conversationId"] in {k["id"] for k in listed}
        and trader.call("assistant/turns/unfinished")["turn"] is None
        and marked["readThrough"] >= 1
        and turn["conversationId"]
        not in {k["id"] for k in risk.call("assistant/conversations")["conversations"]}
        and risk.call(
            f"assistant/conversations/{turn['conversationId']}?after=0", expected=404
        )["code"]
        == "conversation_not_found",
    )

    for release in stalled:
        release.set()
    check(
        "no log line or request body carries the key, and no request goes through a proxy",
        KEY not in log.read_text(errors="replace")
        and all(KEY.encode() not in r["body"] for r in fake.received)
        and trap.connections == 0,
    )
    print(f"{passed} HTTP turn checks passed.", flush=True)
    return admin, trader
