"""Publish D334 close sessions and grants for owned synthetic checks."""

from __future__ import annotations

import hashlib
from collections.abc import Callable
from typing import Any
from uuid import uuid4

from tools.preview_client import PreviewClient


def draft(
    code: str,
    calendar: str,
    cutoff: str = "17:30",
    curves: list[str] | tuple = ("future",),
    effective: tuple[str, str] = ("2020-12-01", "2021-12-01"),
):
    """Build a synthetic close-session draft body.

    Args:
        code: Session code.
        calendar: Calendar code of the session.
        cutoff: Local cutoff time, HH:MM.
        curves: Curve codes the session closes.
        effective: Effective-from and effective-to dates.

    Returns:
        The draft body.
    """
    return {
        "code": code,
        "name": f"Synthetic {code}",
        "calendarCode": calendar,
        "cutoff": cutoff,
        "curves": list(curves),
        "effectiveFrom": effective[0],
        "effectiveTo": effective[1],
    }


def publish(
    editor: PreviewClient, approver: PreviewClient, body: dict[str, list[str] | str]
):
    """Save a draft and publish it; returns the published version.

    Args:
        editor: Client that saves the draft.
        approver: Client that publishes it.
        body: Close-session draft body.

    Returns:
        The published version.
    """
    saved = editor.call(
        "close-sessions/save", {"requestId": str(uuid4()), "draft": body}
    )
    return approver.call(
        "close-sessions/publish",
        {
            "requestId": str(uuid4()),
            **{k: saved[k] for k in ("code", "version", "generation")},
        },
    )


def principal(query: Callable[[Any], Any], manifest: dict[str, Any], login: str):
    """Look up the principal id of `login` in the manifest's workspace.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        manifest: Fixture manifest naming the tenant and workspace.
        login: Login handle of the workspace member.

    Returns:
        The principal id.
    """
    return query(
        f"SELECT principal_id FROM security.workspace_memberships WHERE(tenant_id,workspace_id,login_handle)=('{manifest['tenantId']}','{manifest['workspaceId']}','{login}');"
    )


def grant(
    admin: PreviewClient,
    query: Callable[..., Any],
    manifest: dict[str, Any],
    login: str,
    session: str,
):
    """Grant `login` the close `session` from 2020 with no practical end.

    Args:
        admin: Administrator client that records the grant.
        query: Runs SQL on the preview database and returns its text output.
        manifest: Fixture manifest naming the tenant and workspace.
        login: Login handle of the member to grant.
        session: Close session code.

    Returns:
        The grant response.
    """
    return admin.call(
        "close-sessions/grants",
        {
            "requestId": str(uuid4()),
            "principalId": principal(query, manifest, login),
            "session": session,
            "grantedFrom": "2020-01-01T00:00:00Z",
            "grantedTo": "9999-01-01T00:00:00Z",
        },
    )


def sql_session(
    query: Callable[..., Any],
    manifest: dict[str, Any],
    code: str,
    calendar: str,
    cutoff: str,
    curves: list[str],
    logins: list[str],
    revision: str | None = None,
    effective: tuple[str, str] = ("2020-12-01", "2021-12-01"),
    curve_sources: dict[str, Any] | None = None,
):
    """Publish a session over an exact definition revision directly, with grants, for checks that build their own bundle.

    Args:
        query: Runs SQL on the owned database and returns its output.
        manifest: Fixture manifest naming the catalog, revision, tenant and workspace.
        code: Session code.
        calendar: Calendar code of the session.
        cutoff: Local cutoff time.
        curves: Curve codes the session closes.
        logins: Login handles granted the session.
        revision: Definition revision of the session; the manifest's when None.
        effective: Effective-from and effective-to dates.
        curve_sources: Definition revision per curve code, overriding `revision`.
    """
    catalog, revision = manifest["catalogId"], revision or manifest["revisionId"]
    owner = principal(query, manifest, "approver")
    sources = curve_sources or {}
    curve_rows = ",".join(
        f"('{catalog}','{code}',1,'{sources.get(c, revision)}','{c}')" for c in curves
    )
    grants = "".join(
        f"INSERT INTO security.close_session_grants VALUES(gen_random_uuid(),'{principal(query, manifest, login)}','{manifest['tenantId']}','{manifest['workspaceId']}',"
        f"'{catalog}','{code}','2020-01-01','9999-01-01',false,'{owner}',gen_random_uuid(),NULL,NULL);"
        for login in logins
    )
    query(f"""INSERT INTO market_data.close_sessions VALUES('{catalog}','{code}','Synthetic {code}');
    INSERT INTO market_data.close_session_versions(catalog_id,code,version,state,generation,definition_revision_id,reference_catalog_id,reference_revision_id,
     calendar_code,cutoff_local,effective_from,effective_to,actor_id,request_id,request,publisher_id,publish_request_id)
    SELECT '{catalog}','{code}',1,'published',2,id,reference_catalog_id,reference_revision_id,'{calendar}','{cutoff}','{effective[0]}','{effective[1]}',
     '{owner}',gen_random_uuid(),'{{}}','{owner}',gen_random_uuid() FROM market_data.revisions WHERE(catalog_id,id)=('{catalog}','{revision}');
    INSERT INTO market_data.close_session_curves VALUES {curve_rows};{grants}""")


_published, _granted, _clients = set(), set(), {}


def record(
    who: PreviewClient,
    frame: dict[str, Any],
    name: str,
    login: str = "approver",
    request_id: str | None = None,
    expected: int = 200,
):
    """Record a close of a frame for its business day in a synthetic UTC session.

    The session is at the frame's time of day and curves. The close publishes that session and grants the recorder once
    per preview. Built-in closes keep their own sessions. A check expecting a refusal passes its status, so the
    recording reaches the refusal past the session grant.

    Args:
        who: Client that records the close.
        frame: Workspace frame to close.
        name: Name of the close.
        login: Login handle of the recorder to grant the session.
        request_id: Request id of the recording; a new one when None.
        expected: HTTP status the recording must return.

    Returns:
        The recording response.
    """
    curves = sorted(frame["curveContracts"])
    cutoff = frame["at"][11:16]
    code = f"test_close_{cutoff.replace(':', '')}_{hashlib.sha256(','.join(curves).encode()).hexdigest()[:8]}"

    def client(profile: str):
        # One helper session per preview, switched between profiles: the preview caps the sessions a run may open.
        if who.url not in _clients:
            value = PreviewClient(who.url)
            value.bootstrap()
            _clients[who.url] = value
        value = _clients[who.url]
        value.call("profile", {"profile": profile})
        return value

    if (who.url, code) not in _published:
        saved = client("editor").call(
            "close-sessions/save",
            {
                "requestId": str(uuid4()),
                "draft": draft(
                    code,
                    "test_utc_every_day",
                    cutoff,
                    curves,
                    ("2020-01-01", "2100-01-01"),
                ),
            },
        )
        client("approver").call(
            "close-sessions/publish",
            {
                "requestId": str(uuid4()),
                **{k: saved[k] for k in ("code", "version", "generation")},
            },
        )
        _published.add((who.url, code))
    if (who.url, code, login) not in _granted:
        grant_member(client("admin"), login, code)
        _granted.add((who.url, code, login))
    return who.call(
        "market/closes/register",
        {
            "requestId": request_id or str(uuid4()),
            "snapshotId": frame["id"],
            "name": name,
            "session": code,
            "businessDate": frame["at"][:10],
        },
        expected=expected,
    )


def grant_member(admin: PreviewClient, login: str, session: str):
    """Grant a workspace member, found by login in the access directory, a session's recording authority.

    Args:
        admin: Administrator client that reads the directory and records the grant.
        login: Login handle of the member.
        session: Close session code.

    Returns:
        The grant response.
    """
    member = next(m for m in admin.call("admin")["members"] if m["login"] == login)
    return admin.call(
        "close-sessions/grants",
        {
            "requestId": str(uuid4()),
            "principalId": member["id"],
            "session": session,
            "grantedFrom": "2020-01-01T00:00:00Z",
            "grantedTo": "9999-01-01T00:00:00Z",
        },
    )
