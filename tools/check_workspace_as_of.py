"""Workspace selection stays tab-local. Only an expressly saved mapping retains its inputs."""

from __future__ import annotations

import json
from collections.abc import Callable
from datetime import datetime
from typing import Any
from urllib.request import HTTPCookieProcessor, build_opener
from uuid import UUID, uuid4

from tools.check_booked_side_programs import capture_context
from tools.native_read_transport import captured_input
from tools.preview_client import PreviewClient


def open_tab(account: PreviewClient, identifier: UUID | None = None):
    """One account cookie and CSRF identity, independent page headers for GET and POST.

    Args:
        account: Signed-in client whose cookies and session the tab shares.
        identifier: Page view id the tab sends; a new one when None.

    Returns:
        The bootstrapped tab client.
    """
    tab = PreviewClient(account.url)
    tab.jar = account.jar
    tab.session = account.session
    tab.opener = build_opener(HTTPCookieProcessor(tab.jar))
    tab.opener.addheaders = [("X-OpenETRM-View", str(identifier or uuid4()))]
    tab.bootstrap()
    return tab


def prepare(tab: PreviewClient, day: str, mode: str = "current", at: str | None = None):
    """The date-schedule context `tab` resolves for `day`, `mode` and `at`.

    Args:
        tab: Tab client that resolves the context.
        day: Effective business date.
        mode: Knowledge mode, `current` or `at`.
        at: Knowledge cutoff for mode `at`.

    Returns:
        The resolved context.
    """
    return tab.call(
        "date-schedules/context", {"effectiveOn": day, "mode": mode, "knownAt": at}
    )["context"]


def select(tab: PreviewClient, context: dict[str, Any]):
    """Applies `context` as the tab's market cutoff, asserting it is unchanged.

    Args:
        tab: Tab client whose market context changes.
        context: Resolved context to apply.
    """
    result = tab.call(
        "market/context",
        {
            "effectiveOn": context["effectiveOn"],
            "mode": "at",
            "knownAt": context["knownAt"],
            "selection": "latest_correction",
        },
    )
    assert result["context"] == context, (
        "Applying a displayed cutoff changed its coordinates or identity"
    )


def priced(tab: PreviewClient, day: str):
    """The tab's context, the origin of its `day` close and that close's prices.

    Args:
        tab: Tab client that reads the close.
        day: Business date of the close.

    Returns:
        The tab's navigation context, the close's origin id and its (contract id,
        value) points.
    """
    navigation = tab.call("workspace/navigation")
    matching = [
        row
        for row in navigation["frames"]
        if row.get("close")
        and row["businessDate"] == day
        and row["close"]["session"] == "demo_close_1600"
    ]
    assert len(matching) == 1, (
        f"Expected one {day} close in this tab, got {len(matching)} at {navigation['context']}"
    )
    close = matching[0]
    answer = tab.call("evaluate", {"snapshotId": close["id"], "curve": "ng_monthly"})
    assert answer["snapshotId"] == close["id"] and answer["points"]
    return (
        navigation["context"],
        close["originCloseId"],
        [(point["contractId"], point["value"]) for point in answer["points"]],
    )


def run_checks(url: str, query: Callable[[str], Any], manifest: dict[str, Any]):
    """Checks tab-local selection, exact replay and historical discovery.

    Args:
        url: Base URL of the preview API.
        query: Runs SQL on the preview database and returns its text output.
        manifest: Preview manifest naming the trading catalog.
    """
    catalog = manifest["catalogId"]

    def counts():
        return history_counts(query, catalog)

    # Capture complete inputs in the client before opening either tab.
    early_day, late_day = "2020-12-17", "2020-12-18"
    stored_day = late_day
    stored_id = capture_context(query, manifest, stored_day)
    stored_time = captured_input(query, stored_id)["known_at"]
    started = counts()
    legacy = PreviewClient(url)
    legacy.bootstrap()
    legacy.call("profile", {"profile": "editor"})
    first_id = uuid4()
    first = open_tab(legacy, first_id)
    second = open_tab(legacy)
    original = priced(first, early_day)
    alternate = priced(second, late_day)
    assert original[0] is None and alternate[0] is None and alternate[1] != original[1]

    # Reconstruct the exact earlier selection from its explicit date and cutoff.
    old = prepare(
        first, stored_day, "at", datetime.fromisoformat(stored_time).isoformat()
    )
    assert old["contextId"] == stored_id and datetime.fromisoformat(
        old["knownAt"]
    ) == datetime.fromisoformat(stored_time)

    early = prepare(first, early_day)
    late = prepare(second, late_day)
    assert early["contextId"] != late["contextId"]
    select(first, early)
    first.call(
        "market/context",
        {
            "effectiveOn": early_day,
            "knownAt": early["knownAt"],
            "mode": "at",
            "selection": "latest_correction",
            "restoreKey": "different-certified-history",
        },
        expected=422,
    )
    current = priced(first, early_day)
    assert current == (early, *original[1:]), (
        "The applied cut did not reproduce the selected close"
    )
    assert priced(second, late_day) == alternate, "As of changed another tab"
    assert legacy.call("workspace/navigation")["context"] is None, (
        "First tab leaked into the headerless workspace"
    )
    legacy.call("market/current", {})
    assert priced(first, early_day) == current, (
        "A headerless reset modified the first tab"
    )
    assert counts() == started, "Opening or applying a workspace retained temporal rows"

    select(second, late)
    # Back re-applies the original exact selection. It must not capture "now" again.
    select(first, prepare(first, late_day, "at", early["knownAt"]))
    select(first, early)
    assert priced(first, early_day) == current
    assert priced(second, late_day) == (late, *alternate[1:])
    legacy.call(
        "market/context",
        {
            "effectiveOn": stored_day,
            "knownAt": stored_time,
            "mode": "at",
            "selection": "latest_correction",
        },
    )
    assert priced(first, early_day) == current and priced(second, late_day)[0] == late
    first.call("market/current", {})
    assert priced(first, early_day) == original
    assert legacy.call("workspace/navigation")["context"]["contextId"] == stored_id
    assert counts() == started, (
        "Switching, restoring or returning to current retained temporal rows"
    )

    # A tab identifier conveys no access across account cookies.
    outsider = PreviewClient(url)
    outsider.bootstrap()
    outsider.call("profile", {"profile": "editor"})
    outsider.opener.addheaders = [("X-OpenETRM-View", str(first_id))]
    outsider.call("workspace/navigation", expected=403)
    print(
        "PASS tab and headerless views stay independent and Back, initialization and exact replay create no saved contexts",
        flush=True,
    )

    # Lifecycle discovery checks the business source again when its transaction commits.
    trader = PreviewClient(url)
    trader.bootstrap()
    trader.call("profile", {"profile": "trader"})
    tab = open_tab(trader)
    before = counts()
    cut = prepare(tab, late_day)
    select(tab, cut)
    frames = tab.call("workspace/navigation")["frames"]
    (close,) = [
        row
        for row in frames
        if row.get("close")
        and row["businessDate"] == late_day
        and row["close"]["session"] == "demo_close_1600"
    ]
    discovery = tab.call(
        "lifecycle/view",
        {
            "snapshotId": close["id"],
            "convention": "trading_workspace_v1",
            "knowledgeMode": "retained",
            "contextId": cut["contextId"],
        },
    )
    assert (
        discovery["context"]["contextId"] == cut["contextId"]
        and discovery["context"]["snapshotId"] == close["id"]
    )
    assert discovery["context"]["businessDate"] == late_day
    assert datetime.fromisoformat(
        discovery["context"]["asOf"]
    ) == datetime.fromisoformat(close["at"])
    assert counts() == before, "Lifecycle discovery stored an ordinary workspace cutoff"
    print(
        "PASS historical lifecycle discovery uses the selected close and cutoff without retaining them",
        flush=True,
    )

    saved_mapping(first, second, late_day, query, catalog)


def history_counts(query: Callable[..., Any], catalog: str):
    """Whether each retained-context table exists, as 1 or 0.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        catalog: Unused.

    Returns:
        One integer per table, in a fixed order.
    """
    tables = (
        "market_data.temporal_contexts",
        "market_data.market_contexts",
        "market_data.catalogue_contexts",
        "trading.contexts",
    )
    columns = [f"(to_regclass('{table}') IS NOT NULL)::integer" for table in tables]
    return tuple(map(int, query("SELECT " + ",".join(columns)).split("|")))


def read_trading_workspace(
    query: Callable[..., Any],
    runtime: Callable[..., Any],
    catalog: str,
    as_of: str,
    statement: str,
    known_at=None,
):
    """Read populated trade facts in a fresh transaction at an unretained workspace cutoff.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        runtime: Runs SQL in a runtime session of a profile and returns its text output.
        catalog: Id of the catalog read.
        as_of: Workspace instant; its date is the business day.
        statement: SQL that reads the facts as JSON.
        known_at: Knowledge cutoff; None reads current knowledge.

    Returns:
        The statement's JSON result.
    """
    before = history_counts(query, catalog)
    day = as_of[:10]
    knowledge = "NULL" if known_at is None else f"'{known_at}'"
    cut = runtime(
        f"""SELECT id,known_at,known_through,system_id,timeline
        FROM security.resolve_read_cut('{catalog}','{day}',{knowledge},false);""",
        "trader",
    )
    identifier, cutoff, prefix, system, timeline = cut.split("|")
    answer = runtime(
        f"""SELECT security.bind_operation_read('{catalog}','{identifier}','{day}','{cutoff}',{prefix},'{system}',{timeline});
        SELECT security.use_trading_context('{catalog}','{as_of}');
        {statement}
        SELECT security.finish_operation_read();""",
        "trader",
    )
    assert history_counts(query, catalog) == before, (
        "Reading a trading workspace stored its cutoff"
    )
    return json.loads(answer)


def saved_mapping(
    first: PreviewClient,
    second: PreviewClient,
    late_day: str,
    query: Callable[..., Any],
    catalog: str,
):
    """Checks a saved date mapping keeps its coordinates and retries once.

    Args:
        first: Tab that previews and saves the mapping.
        second: Tab of the same account that replays the save.
        late_day: Business date of the saved context.
        query: Runs SQL on the preview database and returns its text output.
        catalog: Id of the market catalog that holds the mapping.
    """

    def counts():
        return history_counts(query, catalog)

    started = counts()
    # An author explicitly saves the mapping they previewed in Working data.
    selected = prepare(first, late_day)
    definition = {
        "code": "workspace_dates_proof",
        "name": "Synthetic workspace dates",
        "context": selected,
        "contracts": None,
        "dates": [{"label": "Delivery", "date": "2021-02-01"}],
    }
    preview = first.call("date-schedules/date-lists/preview", definition)
    assert (
        preview["context"] == selected and preview["dates"][0]["date"] == "2021-02-01"
    )
    assert counts() == started
    save_path = "date-schedules/contracts/save"
    # A refused date-ordering change must leave its ephemeral cut untouched.
    refused = first.call(
        save_path,
        {
            **definition,
            "requestId": str(uuid4()),
            "dates": definition["dates"] + [{"label": "Earlier", "date": "2021-01-01"}],
        },
        expected=422,
    )
    assert refused["code"] == "date_list_order"
    assert counts() == started
    command = {**definition, "requestId": str(uuid4())}
    receipt = first.call(save_path, command)
    after = counts()
    assert after == started == (0, 0, 0, 0), (
        "Saving a mapping must not recreate context stores"
    )
    owned = query(f"""SELECT validation_context_id,validation_business_on,validation_known_at
        FROM market_data.contract_date_versions WHERE catalog_id='{catalog}'
        AND definition_id='{receipt["id"]}' AND version={receipt["version"]};""").split(
        "|"
    )
    assert owned[:2] == [selected["contextId"], selected["effectiveOn"]]
    assert datetime.fromisoformat(owned[2]) == datetime.fromisoformat(
        selected["knownAt"]
    )
    # Replay from a separate tab which never prepared this cut and read its saved source.
    first.call("market/current", {})
    second.call("market/current", {})
    assert second.call(save_path, command) == receipt
    (saved,) = [
        row
        for row in second.call("date-schedules")["contractDefinitions"]
        if row["id"] == receipt["id"]
    ]
    assert saved["definition"]["context"] == selected
    assert (
        prepare(second, late_day, "at", selected["knownAt"]) == selected
        and counts() == after
    )
    print(
        "PASS an explicitly saved date mapping retains the reviewed coordinates and retries once from another tab",
        flush=True,
    )
