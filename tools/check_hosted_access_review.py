"""Access reviews (D505) against the hosted API.

An access administrator confirms exactly the accounts, access and roles they read, once per request identity; a
confirmation of changed or altered access is refused, and only access administrators may read or record reviews.
"""

from collections.abc import Callable
from typing import Any
from uuid import uuid4


def run_checks(
    Client: type,
    query: Callable[..., Any],
    admin_login: str,
    member_login: str,
    password: str,
):
    """Checks access reviews record what was read, once, by administrators only.

    Args:
        Client: Hosted API client class; each instance is a new session.
        query: Runs SQL on the preview database and returns its text output.
        admin_login: Login of an access administrator.
        member_login: Login of a member without access administration.
        password: Password of both accounts.
    """
    admin = Client()
    admin.login(admin_login, password)
    admin.bootstrap()
    directory, _ = admin.call("/api/admin")
    members = directory["members"]
    request = {
        "operationId": str(uuid4()),
        "note": "Synthetic quarterly review",
        "members": members,
    }
    review, _ = admin.call("/api/admin/reviews/record", request)
    reviewer = next(m["name"] for m in members if m["login"] == admin_login)
    assert (
        review["id"] == request["operationId"]
        and review["members"] == members
        and review["accounts"] == len(members)
    ), review
    assert (
        review["reviewer"] == reviewer
        and review["reviewerLogin"] == admin_login
        and review["note"] == request["note"]
    ), review
    again, _ = admin.call("/api/admin/reviews/record", request)
    assert again == review, "a retried confirmation returns its first review"
    conflict, _ = admin.call(
        "/api/admin/reviews/record", {**request, "note": "Another note"}, expected=409
    )
    assert conflict["code"] == "access_review_conflict", conflict
    listed, _ = admin.call("/api/admin/reviews")
    assert [r for r in listed["reviews"] if r["id"] == review["id"]] == [
        {k: v for k, v in review.items() if k != "members"}
    ], listed
    shown, _ = admin.call("/api/admin/reviews?id=" + review["id"])
    assert shown == review
    missing, _ = admin.call(f"/api/admin/reviews?id={uuid4()}", expected=404)
    assert missing["code"] == "access_review_not_found", missing
    print(
        "PASS an access review records exactly the accounts, access and roles confirmed, once per request identity",
        flush=True,
    )

    fresh = lambda **change: {
        "operationId": str(uuid4()),
        "note": "",
        "members": members,
        **change,
    }
    for body in (
        fresh(members=members[1:]),
        fresh(members=[{**members[0], "roles": []}, *members[1:]]),
    ):
        stale, _ = admin.call("/api/admin/reviews/record", body, expected=409)
        assert stale["code"] == "access_review_stale", stale
    for body in (
        fresh(note="line\nbreak"),
        fresh(note="x" * 501),
        fresh(note="nul\u0000"),
        fresh(operationId="not-a-uuid"),
        {**fresh(), "extra": True},
        {"operationId": str(uuid4()), "members": members},
    ):
        refused, _ = admin.call("/api/admin/reviews/record", body, expected=422)
        assert refused["code"] == "access_review_input", (body.get("note"), refused)
    # JSON the API reads but the database cannot hold is refused as input, not as an unknown outcome.
    for raw in (
        b'{"operationId":"'
        + str(uuid4()).encode()
        + b'","note":"\\ud800","members":[]}',
        b'{"operationId":"x","note":"","members":[1e1000000]}',
    ):
        refused, _ = admin.call("/api/admin/reviews/record", raw, expected=422)
        assert refused["code"] == "access_review_input", (raw, refused)
    # Access that changed after it was read is not confirmed.
    query(
        f"UPDATE security.workspace_memberships SET display_name='Synthetic renamed',version=version+1 WHERE login_handle='{member_login}';"
    )
    stale, _ = admin.call("/api/admin/reviews/record", fresh(), expected=409)
    assert stale["code"] == "access_review_stale", stale
    query(
        f"UPDATE security.workspace_memberships SET display_name='{next(m['name'] for m in members if m['login'] == member_login)}',version=version-1 WHERE login_handle='{member_login}';"
    )
    assert int(query("SELECT count(*) FROM security.access_reviews;")) == 1
    member = Client()
    member.login(member_login, password)
    member.bootstrap()
    member.call("/api/admin/reviews", expected=403)
    member.call("/api/admin/reviews/record", fresh(), expected=403)
    print(
        "PASS an access review refuses changed or altered access, a malformed note or request, and anyone without access administration",
        flush=True,
    )
