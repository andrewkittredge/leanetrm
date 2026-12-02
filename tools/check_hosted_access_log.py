"""The workspace's access log (D504) against the hosted API.

Password sign-ins, refusals and sign-outs appear in order, a long period pages whole, each read from a period's start is
itself recorded, and only access administrators may read it.
"""

import time
from collections.abc import Callable
from typing import Any
from urllib.parse import urlencode
from uuid import uuid4


def read_all(client: Any, period: str):
    """Every entry of the period, page after page, with each page's size.

    Args:
        client: Signed-in hosted session that reads the log.
        period: Query string naming the zone and the period's dates.

    Returns:
        The entries in the order read and the size of each page.
    """
    entries, sizes, after = [], [], None
    while True:
        cursor = (
            ""
            if after is None
            else "&"
            + urlencode(
                {
                    "afterAt": after["at"],
                    "afterSource": after["source"],
                    "afterEntry": after["entry"],
                }
            )
        )
        page, _ = client.call(f"/api/admin/audit?{period}{cursor}")
        entries += page["entries"]
        sizes.append(len(page["entries"]))
        after = page["next"]
        if after is None:
            return entries, sizes


def run_checks(
    Client: type,
    query: Callable[..., Any],
    restart: Callable[[], None],
    admin_login: str,
    member_login: str,
    password: str,
):
    """Checks the hosted access log's order, paging, self-recording and authority.

    Args:
        Client: Hosted API client class; each instance is a new session.
        query: Runs SQL on the preview database and returns its text output.
        restart: Restarts the API, beginning a fresh sign-in rate window.
        admin_login: Login of an access administrator.
        member_login: Login of a member without access administration.
        password: Password of both accounts.
    """
    # A fresh sign-in rate window for the sign-ins below.
    restart()
    today = time.strftime("%Y-%m-%d", time.gmtime())
    tomorrow = time.strftime("%Y-%m-%d", time.gmtime(time.time() + 86400))
    period = f"zone=UTC&from={today}&to={tomorrow}"
    in_order = lambda entries: (
        entries == sorted(entries, key=lambda e: (e["at"], e["source"], e["entry"]))
    )

    member = Client()
    member.login(member_login, "not-the-password", "/auth?failed=1")
    member.login(member_login, password)
    member.bootstrap()
    member.call("/api/admin/audit?" + period, expected=403)
    member.call("/api/logout", {})

    admin = Client()
    admin.login(admin_login, password)
    admin.bootstrap()
    log, _ = admin.call("/api/admin/audit?" + period)
    assert (
        log["zone"] == "UTC"
        and log["from"] == today
        and log["to"] == tomorrow
        and log["next"] is None
    ), log
    assert log["utcFrom"].startswith(today + "T00:00:00") and log["utcTo"].startswith(
        tomorrow + "T00:00:00"
    ), log
    mine = [
        (e["action"], e["accepted"])
        for e in log["entries"]
        if e["login"] == member_login and e["source"] == "sign_in"
    ]
    assert mine[-3:] == [("login", False), ("login", True), ("logout", True)], mine
    assert in_order(log["entries"])
    print(
        "PASS the access log lists refused and accepted password sign-ins and sign-outs in order, for administrators only",
        flush=True,
    )

    # Paging: more than one page of entries is read whole, once each, in order.
    member_id = query(
        f"SELECT principal_id FROM security.workspace_memberships WHERE login_handle='{member_login}';"
    )
    query(
        f"INSERT INTO security.hosted_auth_audit(principal_id,event,accepted) SELECT '{member_id}','logout',true FROM generate_series(1,620);"
    )
    entries, sizes = read_all(admin, period)
    assert sizes == [500, len(entries) - 500], sizes
    keys = [(e["source"], e["entry"]) for e in entries]
    # The first read and this one each record a read of the period; reading on from a cursor records nothing.
    assert len(keys) == len(set(keys)) == len(log["entries"]) + 620 + 1 and in_order(
        entries
    )
    reads = [
        e
        for e in entries
        if e["source"] == "log_read"
        and e["period"] == {"zone": "UTC", "from": today, "to": tomorrow}
    ]
    assert len(reads) == 2 and all(e["login"] == admin_login for e in reads), reads
    for bad, code in (
        ("zone=Nowhere/Invalid&from=2026-01-01&to=2026-01-02", "access_log_zone"),
        ("zone=posix/UTC&from=2026-01-01&to=2026-01-02", "access_log_zone"),
        ("zone=UTC%00&from=2026-01-01&to=2026-01-02", "access_log_zone"),
        ("from=2026-01-01&to=2026-01-02", "access_log_zone"),
        (f"zone=UTC&from={tomorrow}&to={today}", "access_log_range"),
        ("zone=UTC&from=2026-01-01&to=2027-01-03", "access_log_range"),
        ("zone=UTC&from=2026-1-1&to=2026-01-02", "access_log_range"),
        ("zone=UTC&from=2026-01-01", "access_log_range"),
        (period + "&afterAt=2026-01-01T00:00:00Z", "access_log_cursor"),
        (
            period + "&afterAt=yesterday&afterSource=sign_in&afterEntry=1",
            "access_log_cursor",
        ),
    ):
        refusal, _ = admin.call("/api/admin/audit?" + bad, expected=422)
        assert refusal["code"] == code, (bad, refusal)
    print(
        "PASS the access log pages a long period whole, records its own reads and refuses an unknown or POSIX zone, a reversed, overlong or malformed range or a partial cursor",
        flush=True,
    )

    # A day whose midnight occurs twice starts at its first occurrence, where the day before ends (Havana fell back from
    # 01:00 to 00:00 on 1 November 2026).
    before, _ = admin.call(
        "/api/admin/audit?zone=America/Havana&from=2026-10-31&to=2026-11-01"
    )
    day, _ = admin.call(
        "/api/admin/audit?zone=America/Havana&from=2026-11-01&to=2026-11-02"
    )
    assert before["utcTo"] == day["utcFrom"] and day["utcFrom"].startswith(
        "2026-11-01T04:00:00"
    ), (before, day)

    # A principal's sign-ins belong to its hosted account's workspace, not to another workspace it is a member of.
    tenant, workspace = query(
        f"SELECT tenant_id||' '||workspace_id FROM security.hosted_accounts WHERE principal_id='{member_id}';"
    ).split()
    elsewhere, visitor = str(uuid4()), str(uuid4())
    query(f"""INSERT INTO security.workspaces VALUES('{tenant}','{elsewhere}','synthetic_{elsewhere[:8]}');
      INSERT INTO security.principals VALUES('{visitor}','human',true);
      INSERT INTO security.workspace_memberships VALUES('{tenant}','{elsewhere}','{visitor}','home_{visitor[:8]}','Synthetic visitor',true,1);
      INSERT INTO security.workspace_memberships VALUES('{tenant}','{workspace}','{visitor}','visitor_{visitor[:8]}','Synthetic visitor',true,1);
      INSERT INTO security.hosted_accounts(principal_id,issuer,tenant_id,workspace_id) VALUES('{visitor}','https://elsewhere.invalid/local','{tenant}','{elsewhere}');
      INSERT INTO security.hosted_auth_audit(principal_id,event,accepted) VALUES('{visitor}','login',true);""")
    entries, _ = read_all(admin, period)
    assert not any(e["login"] == f"visitor_{visitor[:8]}" for e in entries)
    print(
        "PASS the access log bounds a repeated local midnight at its first occurrence and keeps a sign-in to its own workspace",
        flush=True,
    )
