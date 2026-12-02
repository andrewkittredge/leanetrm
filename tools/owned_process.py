"""Teardown for a subprocess explicitly started with start_new_session=True."""

import os
import signal
import subprocess
import time
from subprocess import Popen
from typing import Any


def live_group_members(group: int):
    """Returns the live, non-zombie process IDs in process group `group`."""
    listing = subprocess.run(
        ["ps", "-axo", "pid=,pgid=,stat="],
        text=True,
        capture_output=True,
        check=True,
        timeout=5,
    )
    return [
        int(parts[0])
        for line in listing.stdout.splitlines()
        if len(parts := line.split()) == 3
        and int(parts[1]) == group
        and not parts[2].startswith("Z")
    ]


def stop_owned_group(process: Popen[bytes] | Popen[str], grace_seconds: float = 3):
    """Terminates, then kills, the owned process group led by `process`."""
    # The caller creates a new session whose group ID is this exact child PID.
    # Refuse the caller's process group; never accept an arbitrary PID from a user.
    group = process.pid
    if group <= 1 or group == os.getpgrp():
        raise RuntimeError("Refusing an unowned process group")
    for action in [signal.SIGTERM, signal.SIGKILL]:
        if not live_group_members(group):
            process.wait(timeout=grace_seconds)
            return
        try:
            os.killpg(group, action)
        except (ProcessLookupError, PermissionError):
            # macOS refuses to signal a group whose remaining members are already exiting;
            # whether every member is gone is decided below, as after any signal.
            pass
        deadline = time.monotonic() + grace_seconds
        while time.monotonic() < deadline:
            if not live_group_members(group):
                process.wait(timeout=grace_seconds)
                return
            time.sleep(0.05)
    raise RuntimeError("Owned browser process group did not stop; retain its files")


def stop_owned_groups(processes: list[Any], grace_seconds: float = 3):
    """Stops each owned process group in reverse order, raising all failures."""
    failures = []
    for process in reversed(processes[:]):
        try:
            stop_owned_group(process, grace_seconds)
            processes.remove(process)
        except Exception as error:  # noqa: BLE001 - the harness records any failure and reports it
            failures.append(error)
    if failures:
        raise ExceptionGroup(
            "Owned process cleanup is incomplete; retain its private files.", failures
        )
