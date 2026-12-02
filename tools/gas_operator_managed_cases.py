"""Shared operator action against an owned native cashout correction fixture."""

import copy
import json
import os
import subprocess
from collections.abc import Callable
from pathlib import Path
from typing import Any
from uuid import uuid4


def checks(
    query: Callable[..., Any],
    manifest: dict[str, Any],
    call,
    capture: Callable[..., Any],
    read: Callable[..., Any],
    record: Callable[..., Any],
    amend: Callable[..., Any],
    packet: dict[str, Any],
):
    """Runs the managed operator correction check on a reallocated selection.

    Args:
        query: Runs SQL on the owned database and returns its text output.
        manifest: Fixture manifest with the catalog id.
        call: Runs SQL in an issued trader runtime context; unused here.
        capture: Resolves an operation context and returns its id.
        read: Reads a position's operator quantity reconciliation under a context.
        record: Records an owned gas action on the operator account; unused here.
        amend: Reconciles operator quantities with a corrected body; unused here.
        packet: Operator account, claims, policy and reconciliation body from
            setup.

    Raises:
        RuntimeError: When the managed correction check process fails.
    """
    context = capture()
    selection = copy.deepcopy(packet["body"])
    for claim in selection["claims"]:
        source = read(claim["claimId"], context)
        claim["expectedRevision"] = source["claim"]["expectedRevision"]
        current = {row["id"]: row for row in source["settlements"]}
        for step in claim["settlements"]:
            step["expectedRevision"] = current[step["settlementId"]]["expectedRevision"]
    selection["claims"][0]["settlements"][0]["quantity"] = "0.875"
    selection["claims"][0]["settlements"][1]["quantity"] = "2.125"
    selection["cashout"]["adjustmentDueAt"] = "2020-12-26T12:00:00Z"
    selection["evidence"] = "Synthetic reviewed operator settlement reallocation"
    host = Path(query("SHOW unix_socket_directories;"))
    account = json.loads(
        query(
            "SELECT to_jsonb(a) FROM trading.gas_owned_accounts a "
            f"WHERE(a.catalog_id,a.id)=('{manifest['catalogId']}','{packet['accountId']}');"
        )
    )
    path = host / "gas-operator-managed.json"
    path.write_text(
        json.dumps(
            {
                "manifest": manifest,
                "host": str(host),
                "contextId": context,
                "accountId": packet["accountId"],
                "rootClaimId": packet["rootClaimId"],
                "otherClaimId": packet["otherClaimId"],
                "at": packet["at"],
                "policyId": packet["policyId"],
                "operationId": str(uuid4()),
                "selection": selection,
                "quantityUnit": account["quantity_code"],
                "currency": account["currency_code"],
                "adjustmentDueAt": selection["cashout"]["adjustmentDueAt"],
            }
        )
    )
    result = subprocess.run(
        [
            os.environ.get("DOTNET", "dotnet"),
            "run",
            "--no-build",
            "--no-restore",
            "--project",
            "tests/OpenEtrm.Api.Checks",
            "--",
            "--gas-operator-correction",
            str(path),
        ],
        cwd=Path(__file__).resolve().parents[1],
        capture_output=True,
        text=True,
        timeout=120,
        check=False,
    )
    print(result.stdout, flush=True)
    if result.returncode:
        raise RuntimeError(result.stderr)
