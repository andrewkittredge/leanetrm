"""Publish explicit synthetic date examples only in a verified owned preview."""

from __future__ import annotations

import json
from pathlib import Path
from uuid import uuid5

from tools.demo_date_plan import NAMESPACE
from tools.preview_client import PreviewClient
from tools.preview_fixture import CAT, RCAT, REV, RREV, WORKSPACE


def seed_schedule_examples(
    url: str, run_id: str, owned_root: Path, client: PreviewClient | None = None
):
    """Publish the sample schedule or date plan after verifying the owned preview.

    Args:
        url: Base URL of the preview API, for a new client.
        run_id: Run id the owned preview and its API must report.
        owned_root: Root of the owned preview with its manifest and any date
            seed.
        client: Existing client to reuse, or None for a new one.

    Returns:
        The published sample schedule version, or the published date plan
        mappings when a date seed is present.

    Raises:
        ValueError: When the preview, its fixture or identity differs, or the
            sample schedule, calendar or publication is not as expected.
    """
    root = Path(owned_root).resolve()
    if (
        not (root / "data/postmaster.pid").is_file()
        or (root / ".openetrm-preview").read_text() != run_id
    ):
        raise ValueError("Schedule examples require the matching live owned preview.")
    manifest = json.loads((root / "manifest.json").read_text())
    required = {
        "mode": "local-synthetic-preview",
        "catalogId": CAT,
        "revisionId": REV,
        "referenceCatalogId": RCAT,
        "referenceRevisionId": RREV,
        "workspaceId": WORKSPACE,
    }
    if any(manifest.get(key) != value for key, value in required.items()):
        raise ValueError(
            "Schedule examples require the exact standard synthetic fixture."
        )
    client = client or PreviewClient(url)
    if client.call("health") != {"mode": "local-synthetic-preview", "runId": run_id}:
        raise ValueError(
            "Schedule example HTTP identity differs from the owned preview."
        )
    boot = client.bootstrap()
    if (boot["workspaceId"], boot["runId"]) != (WORKSPACE, run_id):
        raise ValueError("Schedule example workspace differs from the owned preview.")
    client.call("profile", {"profile": "editor"})
    if (root / "date-seed-input.json").is_file():
        return seed_date_plan(client, root)
    library = client.call("date-schedules")
    sample = library["examples"]["monthly"]
    if sample["definition"]["symbol"] != "oe.sample_gas_months":
        raise ValueError("The explicitly selected synthetic schedule template changed.")
    calendars = [
        c["reference"]
        for c in library["calendars"]
        if c["reference"]
        == {"catalogId": RCAT, "revisionId": RREV, "code": "test_business"}
    ]
    if len(calendars) != 1:
        raise ValueError("The explicit synthetic business calendar is unavailable.")
    expected = {
        key: sample[key]
        for key in ["definition", "selection", "effectiveFrom", "effectiveTo"]
    }
    expected["calendar"] = calendars[0]
    existing = [
        v
        for v in library["versions"]
        if v["definition"]["symbol"] == sample["definition"]["symbol"]
    ]
    if existing:
        if (
            len(existing) != 1
            or existing[0]["state"] != "published"
            or any(existing[0][key] != value for key, value in expected.items())
        ):
            raise ValueError(
                "Existing sample schedule differs or is incomplete; inspect it before continuing."
            )
        return existing[0]
    draft = client.call(
        "date-schedules/save",
        {"id": None, "version": None, "generation": None, **expected},
    )
    client.call("profile", {"profile": "approver"})
    published = client.call(
        "date-schedules/publish",
        {key: draft[key] for key in ["id", "version", "generation"]},
    )
    if published["state"] != "published" or any(
        published[key] != value for key, value in expected.items()
    ):
        raise ValueError("The exact synthetic schedule publication was not confirmed.")
    return published


def seed_date_plan(client: PreviewClient, root: Path):
    """Publish the exact mappings used by the offline instrument compiler.

    Args:
        client: Signed-in client whose profile is switched to author and publish.
        root: Owned preview root holding the date seed input and compiled seed.

    Returns:
        The published version of each mapping.

    Raises:
        ValueError: When an existing mapping is incomplete or revised, or a
            resolved mapping differs from the compiled dates or sources.
    """
    source = json.loads((root / "date-seed-input.json").read_text())
    compiled = json.loads((root / "date-seed.json").read_text())
    results = []
    for definition, expected in zip(
        source["mappings"], compiled["mappings"], strict=True
    ):
        client.call("profile", {"profile": "editor"})
        existing = [
            v
            for v in client.call("date-schedules")["contractDefinitions"]
            if v["definition"]["code"] == definition["code"]
        ]
        if existing:
            if len(existing) != 1 or existing[0]["state"] != "published":
                raise ValueError(
                    "An incomplete or revised demo mapping requires inspection."
                )
            saved = existing[0]
        else:
            # A profile change ends the previous actor's read references. Capture
            # these coordinates for this authoring operation, after choosing it.
            context = client.call(
                "date-schedules/context",
                {"effectiveOn": "2020-12-18", "knownAt": None, "mode": "current"},
            )["context"]
            saved = client.call(
                "date-schedules/contracts/save",
                {
                    **definition,
                    "context": context,
                    "requestId": str(uuid5(NAMESPACE, "save:" + definition["code"])),
                },
            )
            client.call("profile", {"profile": "approver"})
            saved = client.call(
                "date-schedules/contracts/publish",
                {
                    **{k: saved[k] for k in ("id", "version", "generation")},
                    "requestId": str(uuid5(NAMESPACE, "publish:" + definition["code"])),
                },
            )
        current = client.call(
            "date-schedules/context",
            {"effectiveOn": "2020-12-18", "knownAt": None, "mode": "current"},
        )["context"]
        resolved = client.call(
            "date-schedules/contracts/resolve",
            {"id": saved["id"], "version": saved["version"], "context": current},
        )
        for actual, wanted in zip(
            resolved["contracts"], expected["contracts"], strict=True
        ):
            if any(
                actual[k] != wanted[k]
                for k in ("label", "start", "end", "lastTradingAt")
            ):
                raise ValueError(
                    "The saved mapping differs from the dates used to compile demo instruments."
                )
            for key in ("startReference", "endReference", "lastTradingReference"):
                if (
                    actual[key]["source"]["scheduleId"]
                    != wanted[key]["source"]["scheduleId"]
                ):
                    raise ValueError(
                        "The saved mapping does not retain the original source schedule."
                    )
        results.append(saved)
    return results
