"""D502 curve-owned default price shocks: recorded revisions and the risk catalog's offered sizes, in an owned synthetic preview."""

from __future__ import annotations

from collections.abc import Callable
from datetime import datetime, timedelta
from decimal import Decimal
from typing import TYPE_CHECKING, Any
from uuid import uuid4

from tools.check_portfolio_risk import initial_frame

if TYPE_CHECKING:
    from tools.preview_client import PreviewClient


def run_checks(Client: type, check: Callable[..., None], query: Callable[[str], Any]):
    """Checks recorded default shock revisions and the catalog's offered sizes.

    Args:
        Client: Preview client class; one signed-in instance per profile.
        check: Records a named passing condition or raises `AssertionError`.
        query: Runs SQL on the preview database; reads the curve's quote tick.
    """

    def client(profile: str):
        value = Client()
        value.bootstrap()
        value.call("profile", {"profile": profile})
        return value

    risk, approver, editor, viewer = (
        client(p) for p in ("risk", "approver", "editor", "viewer")
    )
    frame = initial_frame(risk.call("workspace"), "2020-12-18")
    at = datetime.fromisoformat(frame["at"])

    def catalog(knowledge: str = "current", context_id=None):
        context = {
            "snapshotId": frame["id"],
            "convention": "trading_workspace_v1",
            "knowledgeMode": knowledge,
        }
        if context_id:
            context["contextId"] = context_id
        return risk.call(
            "portfolio/risk/catalog",
            {"context": context, "bookIds": [], "portfolioIds": []},
        )

    before = catalog()
    targets = before["scenarioTargets"]
    check(
        "every catalog target states its default shock, and the synthetic books hold none yet",
        targets
        and all(
            t["shockDefault"]["status"] == "missing"
            and t["shockDefault"]["size"] is None
            and t["shockDefault"]["sources"]
            for t in targets
        ),
    )
    # A held futures contract whose quote one seeded curve publishes, with that curve's own quote tick.
    target = next(
        t
        for t in targets
        if t["kind"] == "contract"
        and t["coordinate"] == "market_quote"
        and len(t["shockDefault"]["sources"]) == 1
        and t["shockDefault"]["sources"][0]["owner"]["kind"] == "native_curve"
    )
    owner = target["shockDefault"]["sources"][0]["owner"]
    tick = Decimal(
        query(f"""SELECT trim_scale(q.trading_tick) FROM market_data.curves c JOIN ref_data.quote_specifications q
        ON(q.catalog_id,q.revision_id,q.code)=(c.reference_catalog_id,c.reference_revision_id,c.quote_code)
        WHERE(c.catalog_id,c.revision_id,c.code)=('{owner["curve"]["revision"]["catalogId"]}','{owner["curve"]["revision"]["revisionId"]}','{owner["curve"]["code"]}');""")
    )

    def setup(who: PreviewClient):
        """The defaults editor's own read of the close: its certified context, within the session that records.

        Args:
            who: Signed-in client whose session opens the editor.

        Returns:
            The editor setup with its context, `asOf`, edit right and owner states.
        """
        return who.call(
            "curve-shock-defaults/setup", {"snapshotId": frame["id"], "owners": [owner]}
        )

    def record(who: PreviewClient, command: dict[str, Any], expected: int = 200):
        opened = (
            setup(who)
            if expected != 403
            else {"context": before["context"], "asOf": frame["at"]}
        )
        return who.call(
            "curve-shock-defaults/record",
            {"context": opened["context"], "asOf": opened["asOf"], "command": command},
            expected=expected,
        )

    first = {
        "requestId": str(uuid4()),
        "owner": owner,
        "expectedRevision": 0,
        "default": {"basis": "trading_ticks", "amount": None, "ticks": 2},
        "effectiveAt": None,
        "reason": "Synthetic desk default",
    }
    opened = setup(viewer)
    check(
        "a reader sees the curve has no default yet and cannot record one",
        not opened["canEdit"]
        and opened["states"][0]["status"] == "missing"
        and opened["states"][0]["headRevision"] == 0,
    )
    assert record(viewer, first, expected=403)["code"] == "curve_shock_default_denied"
    assert (
        record(editor, first, expected=403)["code"] == "curve_shock_default_denied"
    ), "Recording a default needs publishing authority"
    recorded = record(approver, first)
    check(
        "a seeded curve receives its first default by revision, from its start, with publishing authority only",
        recorded["revision"] == 1
        and recorded["changed"]
        and recorded["effectiveAt"] is None
        and recorded["default"]
        == {"basis": "trading_ticks", "amount": None, "ticks": 2},
    )
    check(
        "a retried revision returns its first outcome and a reused request identity cannot record another command",
        record(approver, first) == recorded
        and record(approver, {**first, "reason": "Another reason"}, expected=409)[
            "code"
        ]
        == "curve_shock_default_request_conflict",
    )

    # The catalog's own retained context was captured before the revision was recorded: the revision is not known there.
    retained = catalog("retained", before["context"]["contextId"])
    check(
        "a context whose cutoff precedes a revision does not see it",
        next(t for t in retained["scenarioTargets"] if t["id"] == target["id"])[
            "shockDefault"
        ]["status"]
        == "missing",
    )
    after = catalog()
    offered = next(t for t in after["scenarioTargets"] if t["id"] == target["id"])[
        "shockDefault"
    ]
    check(
        "a later cutoff offers the default as a size in the target price unit, from the curve quote tick",
        offered["status"] == "configured"
        and Decimal(offered["size"]) == 2 * tick
        and offered["sources"][0]["revision"] == 1
        and offered["sources"][0]["default"]["ticks"] == 2,
    )
    others = [
        t
        for t in after["scenarioTargets"]
        if owner not in [s["owner"] for s in t["shockDefault"]["sources"]]
    ]
    check(
        "targets of other curves keep no default",
        others and all(t["shockDefault"]["status"] == "missing" for t in others),
    )

    # A revision dated after the run's instant applies only from its date.
    later = (at + timedelta(days=1)).isoformat().replace("+00:00", "Z")
    second = {
        **first,
        "requestId": str(uuid4()),
        "expectedRevision": 1,
        "effectiveAt": later,
        "default": {"basis": "absolute", "amount": "0.25", "ticks": None},
        "reason": "Wider from tomorrow",
    }
    assert (
        record(approver, {**second, "expectedRevision": 0}, expected=409)["code"]
        == "curve_shock_default_stale"
    )
    dated = record(approver, second)
    again = record(approver, {**second, "requestId": str(uuid4())})
    check(
        "the same default at the same date is the existing revision, not a second one",
        dated["revision"] == 2
        and dated["changed"]
        and again["revision"] == 2
        and not again["changed"]
        and again["id"] == dated["id"],
    )
    # The fact at an instant is its latest revision there: restating a superseded default there is a new revision, not a no-op.
    restated = record(
        approver,
        {
            **second,
            "requestId": str(uuid4()),
            "expectedRevision": 2,
            "default": {"basis": "trading_ticks", "amount": None, "ticks": 2},
        },
    )
    reverted = record(
        approver, {**second, "requestId": str(uuid4()), "expectedRevision": 3}
    )
    check(
        "restating a superseded default at the same instant records it again",
        (
            restated["revision"],
            restated["changed"],
            reverted["revision"],
            reverted["changed"],
        )
        == (3, True, 4, True),
    )
    earlier = (at - timedelta(days=1)).isoformat().replace("+00:00", "Z")
    backdated = record(
        approver,
        {
            **second,
            "requestId": str(uuid4()),
            "expectedRevision": 4,
            "effectiveAt": earlier,
        },
        expected=422,
    )
    undated = record(
        approver,
        {
            **second,
            "requestId": str(uuid4()),
            "expectedRevision": 4,
            "effectiveAt": None,
        },
        expected=422,
    )
    check(
        "a revision cannot take effect before the revision it follows",
        backdated["code"] == undated["code"] == "curve_shock_default_time",
    )
    tick_custom = record(
        approver,
        {
            **first,
            "requestId": str(uuid4()),
            "expectedRevision": 4,
            "effectiveAt": later,
            "default": {
                "basis": "absolute",
                "amount": "0.000000000000000001",
                "ticks": None,
            },
        },
        expected=422,
    )
    check(
        "an amount without an exact half step is refused",
        tick_custom["code"] in ("curve_shock_default", "curve_shock_default_input"),
    )

    current = catalog()
    still = next(t for t in current["scenarioTargets"] if t["id"] == target["id"])[
        "shockDefault"
    ]
    check(
        "the run instant selects the revision in force, not the newest one",
        still["status"] == "configured"
        and Decimal(still["size"]) == 2 * tick
        and still["sources"][0]["revision"] == 1,
    )
    opened = setup(viewer)
    history = viewer.call(
        "curve-shock-defaults/history",
        {
            "context": opened["context"],
            "asOf": opened["asOf"],
            "owner": owner,
            "offset": 0,
            "limit": 1,
        },
    )
    rest = viewer.call(
        "curve-shock-defaults/history",
        {
            "context": opened["context"],
            "asOf": opened["asOf"],
            "owner": owner,
            "offset": 1,
            "limit": 5,
        },
    )
    check(
        "a reader pages the curve history newest first with each reason and knowledge time",
        [r["revision"] for r in history["revisions"]] == [4]
        and history["hasMore"]
        and [r["revision"] for r in rest["revisions"]] == [3, 2, 1]
        and not rest["hasMore"]
        and history["revisions"][0]["reason"] == "Wider from tomorrow"
        and rest["revisions"][0]["knownAt"],
    )

    # D506: one operation records a first default, in trading ticks from each curve's start, for every stated curve that has none,
    # all or none, and states exactly which curves it records, keeps and leaves to an amount.
    missing = []
    for target in catalog()["scenarioTargets"]:
        for source in target["shockDefault"]["sources"]:
            if source["default"] is None and source["owner"] not in missing:
                missing.append(source["owner"])
    ticked = [o for o in missing if o["kind"] != "custom_curve"]
    assert len(ticked) > 1, (
        "The synthetic books price their targets from more than one curve without a default"
    )
    held_back = ticked[-1]
    stated = [o for o in missing if o != held_back]
    first = {
        "requestId": str(uuid4()),
        "snapshotId": frame["id"],
        "owners": stated + [owner],
        "ticks": 1,
        "reason": "Synthetic first defaults",
        "record": False,
    }
    assert (
        viewer.call("curve-shock-defaults/record-first", first, expected=403)["code"]
        == "curve_shock_default_denied"
    )
    preview = approver.call("curve-shock-defaults/record-first", first)
    check(
        "a preview names each curve it would record and keeps a curve with its own revisions, recording nothing",
        len(preview["wouldRecord"]) == len(ticked) - 1
        and not preview["recorded"]
        and len(preview["customNeedingAmount"]) == len(missing) - len(ticked)
        and [k["label"] for k in preview["keptWithRevisions"]]
        == [owner["curve"]["code"]]
        and all(
            s["default"] is None
            for t in catalog()["scenarioTargets"]
            for s in t["shockDefault"]["sources"]
            if s["owner"] in missing
        ),
    )
    recorded = approver.call(
        "curve-shock-defaults/record-first", {**first, "record": True}
    )
    check(
        "recording writes every previewed first default; a retry, with its curves in any order or as a review, returns its first outcome",
        [k["label"] for k in recorded["recorded"]]
        == [k["label"] for k in preview["wouldRecord"]]
        and not recorded["wouldRecord"]
        and approver.call(
            "curve-shock-defaults/record-first", {**first, "record": True}
        )
        == recorded
        and approver.call(
            "curve-shock-defaults/record-first",
            {**first, "record": True, "owners": first["owners"][::-1]},
        )
        == recorded
        and approver.call("curve-shock-defaults/record-first", first) == recorded,
    )
    check(
        "a request identity that recorded cannot record or review other ticks, another reason or other curves",
        all(
            approver.call(
                "curve-shock-defaults/record-first", {**first, **changed}, expected=409
            )["code"]
            == "curve_shock_default_request_conflict"
            for changed in (
                {"record": True, "ticks": 2},
                {"record": True, "reason": "Another reason"},
                {"ticks": 2},
                {"record": True, "owners": first["owners"] + [held_back]},
                {"record": True, "owners": [held_back]},
                {"record": True, "owners": first["owners"][:1]},
            )
        ),
    )
    later = approver.call(
        "curve-shock-defaults/record-first",
        {**first, "requestId": str(uuid4()), "owners": [held_back], "record": True},
    )
    check(
        "another request records the curve the first one did not state",
        [k["owner"] for k in later["recorded"]] == [held_back],
    )
    after = catalog()
    check(
        "each first default is the curve's only revision, and every target its curves publish is sized at a later cutoff",
        all(
            t["shockDefault"]["status"] == "configured"
            for t in after["scenarioTargets"]
            if all(
                s["owner"]["kind"] != "custom_curve"
                for s in t["shockDefault"]["sources"]
            )
        )
        and all(
            s["revision"] == 1
            for t in after["scenarioTargets"]
            for s in t["shockDefault"]["sources"]
            if s["owner"] in ticked
        ),
    )
