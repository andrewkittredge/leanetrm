"""A disposable lifecycle scheduler: its service identity, the real worker process and the preview's demo policies.

Used by the interactive preview and native checks. Migrations still install no scheduler, service account or policy.
"""

import json
import os
import re
import subprocess
import threading
import time
from collections.abc import Callable
from pathlib import Path
from subprocess import Popen
from threading import Event
from typing import Any
from uuid import NAMESPACE_URL, uuid4, uuid5

from tools.owned_process import stop_owned_group
from tools.preview_client import PreviewClient

ROOT = Path(__file__).resolve().parents[1]
WORKER_DLL = ROOT / "src/OpenEtrm.Worker/bin/Debug/net10.0/OpenEtrm.Worker.dll"
API_BIN = ROOT / "src/OpenEtrm.Api/bin/Debug/net10.0"

# What scheduled lifecycle occurrences execute with. Each run still intersects these with
# its job owner's and delegator's current authority; close publication is not granted.
SERVICE_PERMISSIONS = (
    "RunJobs",
    "ReadMarketData",
    "ReadTrades",
    "AmendTrade",
    "BookTrade",
    "ReadGasOwnedHoldings",
    "RecordGasOwnedHoldings",
)

# The owner's 2026-11-29 choice for the synthetic demo, for each catalog's current consumers:
# listed options live only in the exchange example; swaps and physical gas only in the baseline.
DEMO_POLICIES = {
    "baseline": (
        ("futures.margin", "review"),
        ("swap.determine", "review"),
        ("gas.bill_daily", "review"),
    ),
    "exchange": (("option.expiry", "automatic"), ("futures.margin", "review")),
}
# One explicit effective window covering every synthetic demo date.
DEMO_WINDOW = ("2020-01-01T00:00:00Z", "2040-01-01T00:00:00Z")


def stale_worker_assemblies():
    """API assemblies whose copy beside the built worker differs from the API build; the worker runs the API's operations.

    Returns:
        Sorted names of the differing assemblies, or a single note when the
        worker is not built.
    """
    if not WORKER_DLL.is_file():
        return ["OpenEtrm.Worker.dll (not built)"]
    return sorted(
        a.name
        for a in API_BIN.glob("*.dll")
        if (WORKER_DLL.parent / a.name).is_file()
        and a.read_bytes() != (WORKER_DLL.parent / a.name).read_bytes()
    )


def provision(query: Callable[[str], Any], manifest: dict[str, Any], prefix: str):
    """Create one catalog's scheduler and runtime logins and their service principal; return both logins.

    Args:
        query: Runs SQL on the preview database as owner.
        manifest: Preview manifest naming the tenant, workspace and catalog.
        prefix: Lowercase identifier prefixing the logins and service role.

    Returns:
        The scheduler login and the lifecycle runtime login.

    Raises:
        ValueError: When `prefix` is not a lowercase identifier.
    """
    if not re.fullmatch(r"[a-z][a-z0-9_]*", prefix):
        raise ValueError("A scheduler prefix must be a lowercase identifier")
    tenant, workspace, catalog = (
        manifest[k] for k in ("tenantId", "workspaceId", "catalogId")
    )
    role, service = uuid4(), uuid4()
    scheduler, runtime = f"{prefix}_scheduler", f"{prefix}_lifecycle_runtime"
    permissions = ",".join(f"'{p}'" for p in SERVICE_PERMISSIONS)
    query(f"""INSERT INTO security.roles(id,code,name) VALUES('{role}','{prefix}_lifecycle_service','Synthetic {prefix} lifecycle scheduler service');
INSERT INTO security.role_permissions SELECT '{role}',p FROM unnest(ARRAY[{permissions}])p;
CREATE ROLE {scheduler} LOGIN IN ROLE openetrm_scheduler;
CREATE ROLE {runtime} LOGIN IN ROLE openetrm_runtime;
INSERT INTO security.principals VALUES('{service}','service',true);
INSERT INTO security.workspace_memberships VALUES('{tenant}','{workspace}','{service}','{scheduler}_service','Synthetic lifecycle scheduler',true,1);
INSERT INTO security.role_grants VALUES(gen_random_uuid(),'{service}','{role}','{tenant}','{workspace}',clock_timestamp(),'9999-12-31',false);
INSERT INTO automation.workers VALUES('{scheduler}','{service}','{tenant}','{workspace}','scheduler');
INSERT INTO automation.pilot_runtime_logins VALUES('{scheduler}','{runtime}','{catalog}');""")
    return scheduler, runtime


def environment(
    base,
    socket_directory: Path,
    logins: tuple[str, str],
    manifest_file: Path,
    *,
    application: str,
):
    """Write the scheduler's and runtime's private connection files beside the socket; return the worker's environment.

    Args:
        base: Environment to copy, without database, preview and web host
            variables.
        socket_directory: Database socket directory that receives the files.
        logins: Scheduler login and runtime login.
        manifest_file: Preview manifest file the worker reads.
        application: Database application name for both connections.

    Returns:
        The worker's environment variables.
    """
    files = []
    for login in logins:
        path = Path(socket_directory) / f"{login}.connection"
        path.write_text(
            f"Host={socket_directory};Port=55439;Database=postgres;Username={login};SSL Mode=Disable;"
            f"Timeout=5;Command Timeout=5;Maximum Pool Size=2;Application Name={application}"
        )
        path.chmod(0o600)
        files.append(path)
    worker = {
        k: v
        for k, v in base.items()
        if not k.startswith(("PG", "OPENETRM_PREVIEW_", "ASPNETCORE_"))
    }
    worker.update(
        OPENETRM_WORKER_CONNECTION_FILE=str(files[0]),
        OPENETRM_PILOT_RUNTIME_CONNECTION_FILE=str(files[1]),
        OPENETRM_PILOT_MANIFEST_FILE=str(manifest_file),
        OPENETRM_WORKER_POLL_SECONDS="1",
        OPENETRM_WORKER_LEASE_SECONDS="120",
        ASPNETCORE_URLS="not-an-http-listener",
    )
    return worker


def seed_policies(url: str, example: str, catalog: str):
    """Save this example's demo policies through the ordinary operation; a repeat returns the first outcomes (D238).

    Args:
        url: Preview API base URL.
        example: Preview example, `baseline` or `exchange`, selecting the
            policies.
        catalog: Trading catalog id that seeds the stable policy ids.
    """
    client = PreviewClient(url, example)
    client.bootstrap()
    client.call("profile", {"profile": "trader"})
    for action, mode in DEMO_POLICIES[example]:
        policy = uuid5(
            NAMESPACE_URL, f"openetrm:preview-demo-policy:{catalog}:{action}"
        )
        client.call(
            "lifecycle/policies/save",
            {
                "operationId": str(uuid5(policy, "save")),
                "policyId": str(policy),
                "expectedRevision": 0,
                "action": action,
                "mode": mode,
                "fromAt": DEMO_WINDOW[0],
                "untilAt": DEMO_WINDOW[1],
                "implementation": "explicit_lifecycle_action_policy_v1",
            },
        )


def tail(log: Path, lines: int = 40):
    """Return the last `lines` lines of `log`, or `(no log)` when absent.

    Args:
        log: Log file to read.
        lines: Number of trailing lines kept.

    Returns:
        The trailing lines joined by newlines, or `(no log)`.
    """
    path = Path(log)
    return (
        "\n".join(path.read_text(errors="replace").splitlines()[-lines:])
        if path.is_file()
        else "(no log)"
    )


def start(
    dotnet: str,
    worker_dll: Path,
    worker_env: dict,
    log: Path,
    *,
    ready_seconds: int = 60,
):
    """Start the real scheduler and return once its host has started; a startup failure raises with its log.

    Args:
        dotnet: Path of the .NET runtime executable.
        worker_dll: Worker assembly to run.
        worker_env: Worker environment from `environment`.
        log: File receiving the worker's output.
        ready_seconds: Seconds to wait for the host to start.

    Returns:
        The running scheduler process.

    Raises:
        RuntimeError: When the scheduler exits during startup or does not
            start in time.
    """
    with open(log, "w") as output:
        process = subprocess.Popen(
            [str(dotnet), str(worker_dll)],
            cwd=ROOT,
            env=worker_env,
            stdout=output,
            stderr=subprocess.STDOUT,
            start_new_session=True,
        )
    deadline = time.monotonic() + ready_seconds
    while "Application started" not in Path(log).read_text(errors="replace"):
        if process.poll() is not None:
            raise RuntimeError(
                f"The lifecycle scheduler exited during startup ({process.returncode}):\n"
                + tail(log)
            )
        if time.monotonic() > deadline:
            stop_owned_group(process)
            raise RuntimeError(
                "The lifecycle scheduler did not start in time:\n" + tail(log)
            )
        time.sleep(0.2)
    return process


def watch(process: Popen[bytes], log: Path, label: str, stopping: Event):
    """Report a scheduler that stops before `stopping` is set, with its log, since its work would otherwise wait unseen.

    Args:
        process: Running scheduler process to wait on.
        log: Scheduler log whose tail is reported.
        label: Catalog label named in the warning.
        stopping: Set when the stop is intended, suppressing the warning.
    """

    def report():
        code = process.wait()
        if not stopping.is_set():
            print(
                f"WARNING: the {label} lifecycle scheduler stopped ({code}); scheduled work in that catalog will not run.\n"
                + tail(log),
                flush=True,
            )

    threading.Thread(target=report, daemon=True).start()


def native(
    query: Callable[..., Any], manifest: dict[str, Any], prefix: str, *, dotnet: str
):
    """Give a native check database a real scheduler; return its login and a function that runs it once.

    Args:
        query: Runs SQL on the native check database as owner and returns its
            text.
        manifest: Preview manifest naming the tenant, workspace and catalog.
        prefix: Lowercase identifier prefixing the logins and files.
        dotnet: Path of the .NET runtime executable.

    Returns:
        The scheduler login and a function that runs one worker pass.

    Raises:
        RuntimeError: When the built worker carries stale API assemblies.
    """
    if stale := stale_worker_assemblies():
        raise RuntimeError("Rebuild src/OpenEtrm.Worker: " + ", ".join(stale))
    socket_directory = query("SHOW unix_socket_directories;")
    logins = provision(query, manifest, prefix)
    manifest_file = Path(socket_directory) / f"{prefix}-manifest.json"
    manifest_file.write_text(json.dumps(manifest))
    manifest_file.chmod(0o600)
    worker_env = environment(
        os.environ,
        socket_directory,
        logins,
        manifest_file,
        application=prefix.replace("_", "-") + "-scheduler",
    )

    def once():
        result = subprocess.run(
            [str(dotnet), str(WORKER_DLL), "--once"],
            cwd=ROOT,
            env=worker_env,
            capture_output=True,
            text=True,
            timeout=90,
            check=False,
        )
        assert result.returncode == 0, result.stdout + result.stderr

    return logins[0], once
