"""Request contexts for the page-assistant database checks; owned synthetic preview only."""

import json
import re
import subprocess
import time
from collections.abc import Callable
from pathlib import Path
from typing import Any
from uuid import UUID, uuid4

ISSUER = "https://preview.invalid"
ADMINISTRATOR_ROLE = "(SELECT id FROM security.roles WHERE code='access_administrator')"
WINDOW = "CURRENT_TIMESTAMP-INTERVAL '1 day',CURRENT_TIMESTAMP+INTERVAL '1 day'"


def expect(sql: str, code: str):
    """Wraps `sql` in a `DO` block that passes only if it fails with SQLSTATE `code`.

    Args:
        sql: Statements expected to fail.
        code: SQLSTATE the failure must have.

    Returns:
        The `DO` block's SQL.
    """
    return f"DO $$ BEGIN {sql} RAISE EXCEPTION 'Expected rejection'; EXCEPTION WHEN SQLSTATE '{code}' THEN NULL; END $$;"


def refused(sql: str, message: str):
    """Wraps `sql` in a `DO` block that passes only if it raises exactly `message`.

    Args:
        sql: Statements expected to fail.
        message: Exact error message the failure must have.

    Returns:
        The `DO` block's SQL.
    """
    # Any other error, and the sentinel itself, escapes the handler.
    return (
        f"DO $$ BEGIN {sql} RAISE EXCEPTION 'Expected rejection'; "
        f"EXCEPTION WHEN raise_exception THEN IF SQLERRM<>'{message}' THEN RAISE; END IF; END $$;"
    )


def migration_body(migration: str):
    """A migration's statements without its own transaction, to run inside a check's.

    Args:
        migration: SQL text of the migration file.

    Returns:
        The statements without the leading `BEGIN;` and trailing `COMMIT;`.
    """
    return migration.strip().replace("BEGIN;", "", 1).removesuffix("COMMIT;")


def check_guard(
    query: Callable[..., Any],
    migration: str,
    number: str,
    guard: str,
    changes: list[Any] | tuple,
):
    """Before migration `number` applies: it refuses a helper whose definition or privileges differ from those it was written against.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        migration: SQL text of the migration.
        number: Migration number named in the messages.
        guard: Guard name the migration's refusal must start with.
        changes: (SQL change, helper name) pairs; each change is applied before
            the migration in a rolled-back transaction.

    Raises:
        AssertionError: When the migration applies over a changed helper.
    """
    body = migration_body(migration)
    for change, helper in changes:
        try:
            query(f"BEGIN;{change}{body}ROLLBACK;")
        except RuntimeError as error:
            assert f"{guard}: unexpected helper {helper}" in str(error), error
        else:
            raise AssertionError(f"Migration {number} applied over a changed {helper}")
    print(
        f"PASS migration {number} refuses a changed definition or privilege of a helper it relies on",
        flush=True,
    )
    # A caller's search path changes how pinned definitions print; the migration sets its own.
    query(f"BEGIN;SET LOCAL search_path=security,assistant,public;{body}ROLLBACK;")
    print(
        f"PASS migration {number} recognizes its helpers under any caller search path",
        flush=True,
    )


def refused_at(failure: str | None, code: str, site: str):
    """Whether a verbose error output refuses with `code` at the frame matching `site`.

    For an authorization error, that frame is the recheck that called actor().

    Args:
        failure: Verbose psql error output, or None when the statement succeeded.
        code: Text, such as a SQLSTATE, the output must contain.
        site: Regular expression the refusing frame must match.

    Returns:
        True when the output contains `code` and the refusing frame matches
        `site`.
    """
    frames = [line.removeprefix("CONTEXT:  ") for line in (failure or "").splitlines()]
    frames = [frame for frame in frames if frame.startswith("PL/pgSQL function")]
    if code not in (failure or "") or not frames:
        return False
    return (
        re.search(
            site,
            frames[1]
            if frames[0].startswith("PL/pgSQL function assistant.actor()")
            and len(frames) > 1
            else frames[0],
        )
        is not None
    )


def state(*tables):
    """A digest of every row in the named assistant tables.

    Args:
        *tables: Names of the assistant tables to digest.

    Returns:
        SQL that selects an md5 digest of every row of those tables.
    """
    return (
        "SELECT md5(string_agg(value,E'\\n' ORDER BY value)) FROM("
        + " UNION ALL ".join(
            f"SELECT row_to_json(t)::text value FROM assistant.{table} t"
            for table in tables
        )
        + ")s;"
    )


def holding(
    psql, environment, lock: str, work: Callable[..., Any], ending: str = "ROLLBACK"
):
    """Runs `work` while another session holds `lock`, so a command needing it waits there.

    That session then ends its transaction with `ending`.

    Args:
        psql: psql command line for the lock-holding session.
        environment: Environment of the lock-holding session.
        lock: SQL statement that takes the lock.
        work: Called once the lock is held.
        ending: Statement that ends the holder's transaction.

    Returns:
        What `work` returns.
    """
    holder = subprocess.Popen(
        psql,
        env=environment,
        stdin=subprocess.PIPE,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        text=True,
    )
    try:
        holder.stdin.write(f"BEGIN; {lock};\n\\echo LOCKED\n")
        holder.stdin.flush()
        while holder.stdout.readline().strip() != "LOCKED":
            assert holder.poll() is None, holder.stderr.read()
        return work()
    finally:
        if holder.poll() is None:
            holder.stdin.write(f"{ending};\n")
            holder.stdin.close()
        holder.wait(timeout=10)


def waiting(query: Callable[..., Any], count: int, operation: str, timeout: int = 4):
    """Returns once `count` backends running `operation` wait on a lock, or fails after `timeout` seconds.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        count: Number of waiting backends to wait for.
        operation: Name of the SQL function the waiting backends call.
        timeout: Seconds to wait before failing.
    """
    deadline = time.monotonic() + timeout
    while query(
        f"SELECT count(*) FROM pg_stat_activity WHERE wait_event_type='Lock' AND query LIKE '%{operation}(%';"
    ) != str(count):
        assert time.monotonic() < deadline, (
            f"{count} request(s) did not reach {operation}"
        )
        time.sleep(0.05)


class Contexts:
    """Binds request contexts in the preview workspace, or in identities that roll back with their check."""

    def __init__(self, query: Callable[..., Any], manifest: dict[str, Any]):
        """Stores `query` and resolves the tenant, workspace and administrator.

        Args:
            query: Runs SQL on the preview database and returns its text output.
            manifest: Preview manifest holding the tenant and workspace ids.
        """
        self.query = query
        self.tenant, self.workspace = (
            str(UUID(manifest[key])) for key in ("tenantId", "workspaceId")
        )
        self.administrator = query(
            f"SELECT principal_id FROM security.identity_bindings WHERE issuer='{ISSUER}' AND subject='admin';"
        )

    def runtime(self, profile: str, statement: str):
        """Runs `statement` as the runtime role in a new context for `profile`.

        Args:
            profile: Identity subject the context is issued for.
            statement: SQL run in the issued context.

        Returns:
            The text output of the statement's transaction.
        """
        token = self.query(
            "SET SESSION AUTHORIZATION preview_authenticator; SELECT security.issue_context("
            f"'{ISSUER}','{profile}','human_interactive','{self.tenant}','{self.workspace}',NULL,'preview_runtime',60);"
        )
        return self.query(
            f"SET SESSION AUTHORIZATION preview_runtime; BEGIN; SELECT security.use_context('{token}'); {statement} COMMIT;"
        )

    def rolled_back(
        self,
        setup: str,
        subject: str,
        login_kind: str,
        workspace: UUID | str,
        delegation: str,
        statement: str,
    ):
        """Runs `setup`, then `statement` in a context for `subject`, and rolls back.

        Args:
            setup: SQL run first in the same transaction.
            subject: Identity subject the context is issued for.
            login_kind: Login kind of the issued context, such as `human_interactive`.
            workspace: Workspace the context is issued in.
            delegation: SQL expression of the delegation id, or `NULL`.
            statement: SQL run in the issued context.

        Returns:
            The text output of the rolled-back transaction.
        """
        return self.query(
            f"BEGIN; {setup}\nSET SESSION AUTHORIZATION preview_authenticator;\n"
            f"SELECT security.issue_context('{ISSUER}','{subject}','{login_kind}','{self.tenant}','{workspace}',{delegation},"
            "'preview_runtime',60) AS token \\gset\n"
            f"SET SESSION AUTHORIZATION preview_runtime;\nSELECT security.use_context(:'token');\n{statement}\nROLLBACK;"
        )

    def delegated_agent(
        self, statement: str, permission: str = "ManageModelProviders", also: tuple = ()
    ):
        """An agent runs `statement` under a current delegation of `permission`.

        The agent holds access_administrator, and the delegation also covers those `also` names. Agent principals hold
        only the agent reader role (migration 0066); the setup lifts that guard inside its own rolled-back transaction,
        so an operation's refusal of a delegated context shows on its own.

        Args:
            statement: SQL the agent runs.
            permission: Permission the delegation grants.
            also: Further permissions the delegation covers.

        Returns:
            The text output of the rolled-back transaction.
        """
        agent, delegation, permissions = uuid4(), uuid4(), (permission, *also)
        return self.rolled_back(
            f"INSERT INTO security.principals VALUES('{agent}','agent',true);"
            f"INSERT INTO security.identity_bindings VALUES('{ISSUER}','provider_agent','{agent}','agent_credential');"
            f"INSERT INTO security.workspace_memberships VALUES('{self.tenant}','{self.workspace}','{agent}','provider_agent','Synthetic agent',true,1);"
            "ALTER TABLE security.role_grants DISABLE TRIGGER agent_roles;"
            f"INSERT INTO security.role_grants VALUES('{uuid4()}','{agent}',{ADMINISTRATOR_ROLE},'{self.tenant}','{self.workspace}',{WINDOW},false);"
            "ALTER TABLE security.role_grants ENABLE TRIGGER agent_roles;"
            f"INSERT INTO security.agent_delegations VALUES('{delegation}','{agent}','{self.administrator}','{self.tenant}','{self.workspace}',{WINDOW},false);"
            "INSERT INTO security.delegation_permissions VALUES"
            + ",".join(f"('{delegation}','{p}')" for p in permissions)
            + ";",
            "provider_agent",
            "agent_credential",
            self.workspace,
            f"'{delegation}'",
            "".join(
                f"DO $$ BEGIN IF NOT security.has_permission('{p}') THEN RAISE EXCEPTION 'Delegation is not current'; END IF; END $$;\n"
                for p in permissions
            )
            + statement,
        )

    def second_workspace(self, statement: str):
        """The preview administrator runs `statement` in a new workspace of the same tenant.

        Args:
            statement: SQL the administrator runs in the new workspace.

        Returns:
            The text output of the rolled-back transaction.
        """
        workspace = uuid4()
        return self.rolled_back(
            f"INSERT INTO security.workspaces VALUES('{self.tenant}','{workspace}','assistant_isolation');"
            f"INSERT INTO security.workspace_memberships VALUES('{self.tenant}','{workspace}','{self.administrator}','admin','Synthetic administrator',true,1);"
            f"INSERT INTO security.role_grants VALUES('{uuid4()}','{self.administrator}',{ADMINISTRATOR_ROLE},'{self.tenant}','{workspace}',{WINDOW},false);",
            "admin",
            "human_interactive",
            workspace,
            "NULL",
            statement,
        )

    def expiring(
        self,
        psql: list[Path | str],
        environment: dict[str, str],
        expiry: str,
        lock: str,
        statement: str,
        grants: str = "true",
        warm: str | None = None,
        held: tuple[str, str] | None = None,
        subject: str = "admin",
        admission: str = "security.use_context",
    ):
        """Runs `statement` directly as the person `subject` until their authority expires.

        The statement runs while another session holds `lock`. `subject`, preview administrator by default, is bound by
        `admission`. Their authority is the role grants that `grants` selects (`expiry` 'grant') or their request
        context ('context'). The grants end by a write once the statement is seen waiting. A context ends by the clock,
        as its transaction locks its row: it is issued last, so only its binding and the guards before the wait fall
        inside its term. `warm` runs first in the same session, before the lock is taken, so a first-use wait such as
        compiling a function lands elsewhere. `held` names a (relation, lock mode) the session must already hold once it
        waits, proving where it waits. Returns the statement's verbose error output, or None if it succeeded.

        Args:
            psql: psql command line for both sessions.
            environment: Environment of both psql sessions.
            expiry: `grant` to expire the selected role grants, `context` to let the
                request context expire.
            lock: SQL statement the other session takes the lock with.
            statement: SQL run as `subject`.
            grants: SQL predicate on `security.role_grants` selecting the grants that
                end.
            warm: SQL run first in the same session, or None.
            held: (relation, lock mode) the session must hold once it waits, or None.
            subject: Identity subject the statement runs as.
            admission: SQL function that admits the issued context token.

        Returns:
            The statement's verbose error output, or None if it succeeded.
        """
        principal = self.query(
            f"SELECT principal_id FROM security.identity_bindings WHERE issuer='{ISSUER}' AND subject='{subject}';"
        )
        saved = json.loads(
            self.query(
                f"SELECT json_agg(json_build_object('id',id,'until',granted_to)) FROM security.role_grants "
                f"WHERE principal_id='{principal}';"
            )
        )
        pending = None
        try:
            application = "synthetic-expiry-" + uuid4().hex
            pending = subprocess.Popen(
                [*psql, "--set=VERBOSITY=verbose"],
                env={**environment, "PGAPPNAME": application},
                stdin=subprocess.PIPE,
                stdout=subprocess.PIPE,
                stderr=subprocess.PIPE,
                text=True,
            )
            if warm:
                pending.stdin.write(f"{warm}\n\\echo WARM\n")
                pending.stdin.flush()
                while pending.stdout.readline().strip() != "WARM":
                    assert pending.poll() is None, pending.stderr.read()

            def stalled():
                token = self.query(
                    "SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
                    f"'{ISSUER}','{subject}','human_interactive','{self.tenant}','{self.workspace}',NULL,'preview_runtime',"
                    f"{2 if expiry == 'context' else 60});"
                )
                pending.stdin.write(
                    f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT {admission}('{token}');{statement}COMMIT;"
                )
                pending.stdin.close()
                pending.stdin = None
                deadline = time.monotonic() + 4
                while (
                    self.query(
                        f"SELECT count(*) FROM pg_stat_activity WHERE application_name='{application}' AND wait_event_type='Lock';"
                    )
                    != "1"
                ):
                    assert time.monotonic() < deadline and pending.poll() is None, (
                        "The operation never reached its intended wait."
                    )
                    time.sleep(0.02)
                if held:
                    assert (
                        self.query(
                            "SELECT EXISTS(SELECT 1 FROM pg_locks l JOIN pg_stat_activity a USING(pid) "
                            f"WHERE a.application_name='{application}' AND l.relation='{held[0]}'::regclass "
                            f"AND l.mode='{held[1]}' AND l.granted);"
                        )
                        == "t"
                    ), "The operation waits before its intended point."
                if expiry == "grant":
                    # The write stands in for the clock only because these rechecks read the grants again; one that
                    # compares the clock with a deadline kept at admission would not see it. The waiting statement
                    # holds the epoch, which admits no control change, so the write skips the triggers, among them
                    # the one that advances the epoch. Its instant follows the statement's start, so a recheck that
                    # read transaction time would admit the statement and fail the check.
                    self.query(
                        "BEGIN;SET LOCAL session_replication_role=replica;UPDATE security.role_grants "
                        f"SET granted_to=clock_timestamp() WHERE principal_id='{principal}' AND ({grants});COMMIT;"
                    )
                expired = (
                    f"SELECT bool_and(granted_to<clock_timestamp()) FROM security.role_grants WHERE principal_id='{principal}' AND ({grants});"
                    if expiry == "grant"
                    else f"SELECT expires_at<clock_timestamp() FROM security.request_contexts WHERE id='{token}';"
                )
                deadline = time.monotonic() + 4
                while self.query(expired) != "t":
                    assert time.monotonic() < deadline, (
                        "The synthetic authority must expire before the lock is released."
                    )
                    time.sleep(0.05)

            holding(psql, environment, lock, stalled)
            _, errors = pending.communicate(timeout=10)
            return errors if pending.returncode else None
        finally:
            if pending is not None and pending.poll() is None:
                pending.kill()
                pending.wait(timeout=10)
            for grant in saved:
                self.query(
                    f"UPDATE security.role_grants SET granted_to='{grant['until']}'::timestamptz WHERE id='{grant['id']}';"
                )
