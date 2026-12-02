#!/usr/bin/env python3
"""Prepare a fresh private pilot catalog, owner invitation and credential key files.

The owner invitation is one-time, and the key files hold the page assistant's credentials. For an existing installation,
prepare only the key files. Never connect to a database.
"""

import argparse
import hashlib
import json
import os
import re
import secrets
import subprocess
from datetime import date
from pathlib import Path
from typing import Any
from urllib.parse import urlparse
from uuid import UUID, uuid4

KEY_FILES = ("credential.key", "credential-retry.key")


def credential_keys(directory, uid: int, gid: int):
    """Writes the page assistant's two credential key files into a private directory.

    The directory is owned by the account the API runs as and readable by it alone (docs/ai-assistant.md §5.2, §11).
    Each file holds a 32-byte key and appears only once complete: written to a temporary file, flushed to disk and
    linked into place, which never replaces a file. Neither may exist already, and no key is shown.

    Args:
        directory: Private directory that receives the key files.
        uid: Owner user id of the key files.
        gid: Owner group id of the key files.

    Raises:
        FileExistsError: When a key file already exists.
    """
    directory = Path(directory)
    paths = [directory / name for name in KEY_FILES]
    for path in paths:
        if path.exists() or path.is_symlink():
            raise FileExistsError(
                f"{path.name} already exists. Key files are written once per installation; remove one an "
                "interrupted run left only while no provider key has been entered since."
            )
    staged = []
    try:
        for path in paths:
            temporary = directory / f".{path.name}.{secrets.token_hex(8)}"
            with os.fdopen(
                os.open(
                    temporary,
                    os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW,
                    0o600,
                ),
                "wb",
            ) as key:
                staged.append(temporary)
                os.fchown(key.fileno(), uid, gid)
                os.fchmod(key.fileno(), 0o600)
                key.write(secrets.token_bytes(32))
                key.flush()
                os.fsync(key.fileno())
        for temporary, path in zip(staged, paths):
            os.link(temporary, path)
    finally:
        for temporary in staged:
            temporary.unlink(missing_ok=True)
        listing = os.open(directory, os.O_RDONLY)
        try:
            os.fsync(listing)
        finally:
            os.close(listing)


def prepare(
    origin: str,
    installation: str,
    tzdb: str,
    directory: Path,
    collection: dict[str, Any] | None = None,
    *,
    clock_publication: tuple | None = None,
):
    """Writes the catalog seed, manifest, owner invitation and credential keys.

    Args:
        origin: Exact HTTPS origin, without path or trailing slash.
        installation: Installation id, a UUID.
        tzdb: Qualified runtime tzdb release of the IANA clocks.
        directory: New private directory that receives the files.
        collection: Collection configuration whose sources and jobs are seeded;
            none when None.
        clock_publication: `(first date, last date, renderer)` of the published
            clock coverage; the renderer writes the capture SQL for a request
            file. Required with `collection`.

    Returns:
        The generated tenant, workspace, catalog, revision, owner, portfolio
            and book ids by name.

    Raises:
        ValueError: When the origin, tzdb release or clock coverage is invalid,
            or a collection lacks clock coverage.
    """
    parsed = urlparse(origin)
    if (
        parsed.scheme != "https"
        or not parsed.netloc
        or parsed.path
        or parsed.query
        or parsed.fragment
        or parsed.username
    ):
        raise ValueError("Supply the exact HTTPS origin without a trailing slash.")
    UUID(installation)
    if not tzdb or not all(c.isalnum() for c in tzdb):
        raise ValueError("Supply the qualified runtime tzdb release.")
    if collection is not None and clock_publication is None:
        raise ValueError(
            "Collection requires explicit published clock coverage and its managed renderer."
        )
    if clock_publication is not None:
        first, last, render = clock_publication
        if (
            not re.fullmatch(r"\d{4}-\d{2}-\d{2}", first)
            or not re.fullmatch(r"\d{4}-\d{2}-\d{2}", last)
            or date.fromisoformat(first) >= date.fromisoformat(last)
            or not callable(render)
        ):
            raise ValueError(
                "Supply ordered explicit clock coverage dates and the managed renderer."
            )
    directory.mkdir(mode=0o700, parents=True, exist_ok=False)
    ids = {
        name: str(uuid4())
        for name in [
            "tenant",
            "workspace",
            "reference",
            "referenceRevision",
            "catalog",
            "revision",
            "owner",
            "portfolio",
            "book",
        ]
    }
    t, w, r, rr, c, m, owner = [
        ids[n]
        for n in [
            "tenant",
            "workspace",
            "reference",
            "referenceRevision",
            "catalog",
            "revision",
            "owner",
        ]
    ]
    token = secrets.token_hex(32)
    digest = hashlib.sha256(token.encode()).hexdigest()
    ref = f"'{r}','{rr}'"
    clock_sql = ""
    if clock_publication is not None:
        request = directory / "clock-captures.json"
        captured = directory / "clock-captures.sql"
        request.write_text(
            json.dumps(
                dict(
                    referenceCatalogId=r,
                    referenceRevisionId=rr,
                    **{"from": first, "to": last},
                    clocks=[
                        {
                            "code": "utc",
                            "kind": "fixed_offset",
                            "fixedOffsetSeconds": 0,
                            "ianaZone": None,
                            "tzdbVersion": None,
                        },
                        {
                            "code": "pjm",
                            "kind": "iana",
                            "fixedOffsetSeconds": None,
                            "ianaZone": "America/New_York",
                            "tzdbVersion": tzdb,
                        },
                        {
                            "code": "ercot",
                            "kind": "iana",
                            "fixedOffsetSeconds": None,
                            "ianaZone": "America/Chicago",
                            "tzdbVersion": tzdb,
                        },
                    ],
                )
            )
        )
        request.chmod(0o600)
        render(request, captured)
        captured.chmod(0o600)
        clock_sql = (
            f"INSERT INTO ref_data.clock_rules VALUES({ref},'utc','fixed_offset',0,NULL,NULL),({ref},'pjm','iana',NULL,'America/New_York','{tzdb}'),({ref},'ercot','iana',NULL,'America/Chicago','{tzdb}');\n"
            + captured.read_text()
        )
    sql = f"""BEGIN;
DO $$ BEGIN IF EXISTS(SELECT 1 FROM security.tenants) OR EXISTS(SELECT 1 FROM market_data.catalogs) THEN RAISE EXCEPTION 'Fresh isolated database required';END IF;END $$;
INSERT INTO security.tenants VALUES('{t}','pilot');
INSERT INTO security.workspaces VALUES('{t}','{w}','trading');
SELECT security.initialize_operating_policies('{t}','{w}');
INSERT INTO ref_data.catalogs VALUES('{r}','pilot_reference','Trading reference data');
INSERT INTO ref_data.revisions(catalog_id,id,revision_key) VALUES({ref},'initial_units_v1');
INSERT INTO ref_data.currencies VALUES({ref},'usd','USD','US Dollar',2);
INSERT INTO ref_data.dimensions VALUES({ref},'energy',1,2,-2,0,0,0,0),({ref},'power',1,2,-3,0,0,0,0);
INSERT INTO ref_data.units VALUES({ref},'megawatt_hour','MWh','energy'),({ref},'kilowatt_hour','kWh','energy'),({ref},'megawatt','MW','power'),({ref},'kilowatt','kW','power');
INSERT INTO ref_data.unit_conversions VALUES({ref},'megawatt_hour','kilowatt_hour','energy',1000,1),({ref},'megawatt','kilowatt','power',1000,1);
INSERT INTO ref_data.commodities VALUES({ref},'electricity','Electricity','energy','bolt');
INSERT INTO ref_data.measurement_bases VALUES({ref},'electrical_energy','electricity','energy'),({ref},'electrical_power','electricity','power');
INSERT INTO ref_data.commodity_units VALUES({ref},'electricity','megawatt_hour','energy'),({ref},'electricity','kilowatt_hour','energy'),({ref},'electricity','megawatt','power'),({ref},'electricity','kilowatt','power');
INSERT INTO ref_data.quantity_specifications VALUES({ref},'power_mwh','electricity','electrical_energy','megawatt_hour','energy'),({ref},'power_kwh','electricity','electrical_energy','kilowatt_hour','energy'),({ref},'power_mw','electricity','electrical_power','megawatt','power');
{clock_sql}
UPDATE ref_data.revisions SET state='sealed' WHERE(catalog_id,id)=({ref});
INSERT INTO market_data.catalogs VALUES('{c}','trading');
INSERT INTO market_data.revisions VALUES('{c}','{m}',{ref},'draft',0);
INSERT INTO market_data.revision_periods VALUES('{c}','{m}','0001-01-01','9999-12-31');
UPDATE market_data.revisions SET state='sealed' WHERE(catalog_id,id)=('{c}','{m}');
INSERT INTO security.market_catalog_scopes VALUES('{c}','{t}','{w}');
INSERT INTO security.reference_catalog_scopes VALUES('{r}','{t}','{w}','owner');
INSERT INTO security.principals VALUES('{owner}','human',true);
INSERT INTO security.identity_bindings VALUES('{origin}/local','{owner}','{owner}','human_interactive');
INSERT INTO security.workspace_memberships VALUES('{t}','{w}','{owner}','pending_owner','Pending private invitation',true,1);
INSERT INTO security.role_grants SELECT gen_random_uuid(),'{owner}',id,'{t}','{w}',clock_timestamp(),'9999-12-31',false FROM security.roles WHERE code IN('viewer','trader','risk_analyst','market_data_editor','market_data_approver','access_administrator');
INSERT INTO security.hosted_accounts(principal_id,issuer,tenant_id,workspace_id) VALUES('{owner}','{origin}/local','{t}','{w}');
SELECT security.issue_hosted_invitation('{digest}','{owner}','claim');
INSERT INTO trading.publications VALUES('{c}',1,pg_current_xact_id());
INSERT INTO trading.portfolios VALUES('{c}','{ids["portfolio"]}','Trading',1,clock_timestamp());
INSERT INTO trading.books VALUES('{c}','{ids["book"]}','{ids["portfolio"]}','Trading',1,clock_timestamp());
COMMIT;
"""
    if collection is not None:
        from tools.provision_collection import prepare as prepare_collection

        reference_sql, collection_sql = prepare_collection(
            collection, ids, "openetrm_collection_login"
        )
        sql = sql.replace(
            "UPDATE ref_data.revisions SET state=",
            reference_sql + "\nUPDATE ref_data.revisions SET state=",
            1,
        )
        sql = sql.replace("COMMIT;", collection_sql + "\nCOMMIT;")
    manifest = {
        "mode": "hosted-pilot",
        "catalogId": c,
        "revisionId": m,
        "referenceCatalogId": r,
        "referenceRevisionId": rr,
        "tenantId": t,
        "workspaceId": w,
        "frames": [],
        "example": None,
        "identityIssuer": origin + "/local",
        "futuresConvention": "contract_lot_execution_pnl_v2",
    }
    for name, content in [
        ("seed.sql", sql),
        ("manifest.json", json.dumps(manifest, indent=2) + "\n"),
        ("owner-invitation.txt", origin + "/auth#invite=" + token + "\n"),
        (
            "installation.json",
            json.dumps({"installationId": installation, **ids}, indent=2) + "\n",
        ),
    ]:
        path = directory / name
        path.write_text(content)
        path.chmod(0o600)
    credential_keys(directory, os.getuid(), os.getgid())
    return ids


def main():
    """Parses arguments and prepares an installation or only its key files."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--origin")
    parser.add_argument("--installation-id")
    parser.add_argument("--tzdb")
    parser.add_argument("--output", type=Path)
    parser.add_argument(
        "--collection", type=Path, help="Private explicit source/job mapping contract"
    )
    parser.add_argument(
        "--clock-from", help="First captured operating date, YYYY-MM-DD"
    )
    parser.add_argument(
        "--clock-to", help="Exclusive final captured operating date, YYYY-MM-DD"
    )
    parser.add_argument(
        "--dotnet", type=Path, help="Qualified runtime for clock publication"
    )
    parser.add_argument(
        "--api", type=Path, help="Qualified OpenEtrm.Api.dll for clock publication"
    )
    parser.add_argument(
        "--credential-keys",
        type=Path,
        help="An existing installation's private application directory, to write only the two credential key files",
    )
    parser.add_argument(
        "--owner", help="UID:GID of the account the API runs as, with --credential-keys"
    )
    args = parser.parse_args()
    if args.credential_keys:
        if any(
            (
                args.origin,
                args.installation_id,
                args.tzdb,
                args.output,
                args.collection,
                args.clock_from,
                args.clock_to,
                args.dotnet,
                args.api,
            )
        ) or not re.fullmatch(r"[0-9]+:[0-9]+", args.owner or ""):
            parser.error("--credential-keys takes only --owner UID:GID.")
        uid, gid = (int(n) for n in args.owner.split(":"))
        credential_keys(args.credential_keys, uid, gid)
        print("Wrote the two credential key files. No key was shown.")
        return
    if not all((args.origin, args.installation_id, args.tzdb, args.output)):
        parser.error(
            "Supply --origin, --installation-id, --tzdb and --output, or --credential-keys with --owner."
        )
    selected = (args.clock_from, args.clock_to, args.dotnet, args.api)
    if (any(selected) or args.collection) and not all(selected):
        parser.error(
            "Clock publication requires --clock-from, --clock-to, --dotnet and --api; collection requires clock publication."
        )

    def render(request, target):
        subprocess.run(
            [
                str(args.dotnet.resolve()),
                str(args.api.resolve()),
                "--render-clock-captures",
                str(request.resolve()),
                str(target.resolve()),
            ],
            check=True,
        )

    prepare(
        args.origin,
        args.installation_id,
        args.tzdb,
        args.output,
        json.loads(args.collection.read_text()) if args.collection else None,
        clock_publication=(args.clock_from, args.clock_to, render)
        if all(selected)
        else None,
    )
    print(
        "Prepared private seed, exact manifest, owner invitation and credential key files. No database was modified."
    )


if __name__ == "__main__":
    main()
