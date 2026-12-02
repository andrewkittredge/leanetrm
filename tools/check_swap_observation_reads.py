"""Only exact retained observation schedules are read for a selected swap."""

from __future__ import annotations

from collections.abc import Callable
from copy import deepcopy
from typing import TYPE_CHECKING, Any
from uuid import uuid4

if TYPE_CHECKING:
    from tools.preview_client import PreviewClient


def run_checks(
    client: PreviewClient,
    query: Callable[..., Any],
    context: dict[str, str],
    booking: dict[str, Any],
    observation_trade,
):
    """Checks that legacy swap sides skip unused observation tables.

    Args:
        client: Trader client that books and reads the swaps.
        query: Runs SQL on the preview database and returns its text output.
        context: Current swap trading context.
        booking: Swap booking with an observation schedule, rebooked without one as the legacy swap.
        observation_trade: Trade id of a swap booked with a retained observation schedule.
    """
    legacy = deepcopy(booking)
    legacy["operationId"] = str(uuid4())
    legacy["floating"].pop("observationSchedule")
    legacy["floating"]["averagingMethod"] = "arithmetic"
    saved = client.call("swaps/book", legacy)
    request = {"context": context, "tradeId": saved["tradeId"], "revision": None}
    captured = client.call("swaps/editor", request)
    request["context"] = {
        **context,
        "knowledgeMode": "retained",
        "contextId": captured["context"]["contextId"],
    }
    before = client.call("swaps/editor", request)
    observation_request = {**request, "tradeId": observation_trade}
    observation_before = client.call("swaps/editor", observation_request)
    # Neither ordinary side consumes the scheduled-swap projection. Only the
    # explicitly retained observation side consumes the observation relations.
    for relation in (
        "trading.scheduled_swap_term_projection",
        "trading.swap_observation_schedules",
        "trading.swap_observation_quantities",
    ):
        query(f"REVOKE SELECT ON {relation} FROM openetrm_runtime;")
        try:
            after = client.call("swaps/editor", request)
            assert after["state"]["terms"] == before["state"]["terms"], relation
            assert (
                after["valuation"] == before["valuation"]
                and after["history"] == before["history"]
            ), relation
            if relation == "trading.scheduled_swap_term_projection":
                observed = client.call("swaps/editor", observation_request)
                assert (
                    observed["state"]["terms"] == observation_before["state"]["terms"]
                )
                assert observed["valuation"] == observation_before["valuation"]
            else:
                denied = client.call("swaps/editor", observation_request, expected=403)
                assert denied["code"] == "access_denied"
        finally:
            query(f"GRANT SELECT ON {relation} TO openetrm_runtime;")
    restored = client.call("swaps/editor", observation_request)
    assert restored["state"]["terms"] == observation_before["state"]["terms"]
    assert restored["valuation"] == observation_before["valuation"]
    print(
        "PASS swap read scope: legacy sides do not consume unused observation tables; required exact schedules retain access checks",
        flush=True,
    )
