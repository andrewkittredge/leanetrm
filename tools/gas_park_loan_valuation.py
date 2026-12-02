"""Run independent whole-book PV and ordinary scenario checkpoints."""

from __future__ import annotations

import json
import os
import subprocess
from decimal import Decimal
from pathlib import Path
from typing import TYPE_CHECKING, Any

if TYPE_CHECKING:
    from tools.gas_park_loan_fixture import ParkLoanFixture


def checkpoint(
    f: ParkLoanFixture,
    booked: dict[str, Any],
    book,
    exposure: Decimal,
    unpaid: Decimal,
    service_components: int,
    name: str,
):
    """Runs the native park-loan PV and scenario checkpoint when DOTNET is set.

    Args:
        f: Park-loan fixture holding the database, market inputs and context capture.
        booked: Booking receipt of the park-loan trade.
        book: Book id of the trade.
        exposure: PV per unit of mark; the expected base, up and down PVs are 3, 4 and 2 times it plus `unpaid`.
        unpaid: Unpaid amount included in each expected PV.
        service_components: Expected number of service components.
        name: Name of the checkpoint.
    """
    dotnet = os.environ.get("DOTNET")
    if not dotnet:
        return
    market = f.valuation_inputs()
    directory = Path(f.query("SHOW unix_socket_directories;")).resolve()
    packet = {
        "host": str(directory),
        "manifest": f.manifest,
        "at": f.at,
        "businessDate": f.day,
        "contextId": f.capture(),
        "bookId": book,
        "tradeId": booked["tradeId"],
        "contractId": f.contract,
        "markId": market["markId"],
        "rateIds": market["rateIds"],
        "bumpSize": "1",
        "expectedBase": str(exposure * 3 + unpaid),
        "expectedUp": str(exposure * 4 + unpaid),
        "expectedDown": str(exposure * 2 + unpaid),
        "expectedServiceComponents": service_components,
        "checkpoint": name,
    }
    path = directory / "park-loan-valuation.json"
    path.write_text(json.dumps(packet))
    path.chmod(0o600)
    root = Path(__file__).resolve().parents[1]
    subprocess.run(
        [
            str(Path(dotnet).resolve()),
            str(
                root
                / "tests/OpenEtrm.Api.Checks/bin/Debug/net10.0/OpenEtrm.Api.Checks.dll"
            ),
            "--gas-park-loan-native",
            str(path),
        ],
        cwd=root,
        check=True,
        timeout=120,
    )
