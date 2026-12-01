"""D506: record a first default price shock, in trading ticks, for each curve that the selected books' risk targets are priced
from and that has never stated one. It calls the same operation as the Risk view's Record these defaults action: the risk catalog
names the curves, and curve-shock-defaults/record-first records each from the curve's start with the stated reason, all or none.
Custom curves need an absolute amount and are only listed. Without --record it lists what it would record and changes nothing."""

import argparse
from uuid import uuid4

from tools.preview_client import PreviewClient


def missing_owners(catalog):
    """The catalog's source curves that state no default, each once. The server decides what each one gets."""
    seen, owners = set(), []
    for target in catalog["scenarioTargets"]:
        for source in target["shockDefault"]["sources"]:
            key = repr(sorted(source["owner"].items()))
            if source["default"] is None and key not in seen:
                seen.add(key)
                owners.append(source["owner"])
    return owners


def backfill(
    url, snapshot_id, ticks, reason, record, books=(), reader="risk", writer="approver"
):
    def client(profile):
        value = PreviewClient(url)
        value.bootstrap()
        value.call("profile", {"profile": profile})
        return value

    catalog = client(reader).call(
        "portfolio/risk/catalog",
        {
            "context": {
                "snapshotId": snapshot_id,
                "convention": "trading_workspace_v1",
                "knowledgeMode": "current",
            },
            "bookIds": list(books),
            "portfolioIds": [],
        },
    )
    owners = missing_owners(catalog)
    if not owners:
        return {
            "recorded" if record else "wouldRecord": [],
            "keptWithRevisions": [],
            "customNeedingAmount": [],
        }
    # One operation decides, records all or none and returns the exact curves (D506); the same request identity replays it.
    result = client(writer).call(
        "curve-shock-defaults/record-first",
        {
            "requestId": str(uuid4()),
            "snapshotId": snapshot_id,
            "owners": owners,
            "ticks": ticks,
            "reason": reason,
            "record": record,
        },
    )
    return {
        key: result[key]
        for key in (
            "recorded" if record else "wouldRecord",
            "keptWithRevisions",
            "customNeedingAmount",
        )
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--url", required=True, help="A preview application URL")
    parser.add_argument(
        "--snapshot",
        required=True,
        help="The close (snapshot id) whose held risk targets name the curves",
    )
    parser.add_argument(
        "--ticks",
        required=True,
        type=int,
        help="Trading ticks each recorded default states",
    )
    parser.add_argument(
        "--reason", required=True, help="Why these defaults apply, recorded with each"
    )
    parser.add_argument(
        "--book",
        action="append",
        default=[],
        help="A book to read; repeat for several, or omit for all visible books",
    )
    parser.add_argument(
        "--record",
        action="store_true",
        help="Record the defaults; without it, only list them",
    )
    args = parser.parse_args()
    result = backfill(
        args.url, args.snapshot, args.ticks, args.reason, args.record, args.book
    )
    for key, owners in result.items():
        print(f"{key}: {len(owners)}")
        for owner in owners:
            print("  " + owner["label"])


if __name__ == "__main__":
    main()
