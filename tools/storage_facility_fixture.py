"""Owned synthetic source and authorization for physical facility qualifiers."""

import json
import os
import shutil
import subprocess
from collections.abc import Callable
from pathlib import Path
from typing import Any
from uuid import uuid4

from tools.check_booked_side_programs import runtime_query
from tools.preview_fixture import catalogue_fixture, trading_fixture


def literal(value: dict[str, Any] | str | None):
    """Encodes a value as a quoted SQL `jsonb` literal.

    Args:
        value: Value to encode as JSON.

    Returns:
        The SQL literal text.
    """
    return "'" + json.dumps(value).replace("'", "''") + "'::jsonb"


class StorageFacilityFixture:
    """Owned synthetic storage facility commands, reads and source."""

    def __init__(self, query: Callable[..., Any], manifest: dict[str, Any]):
        """Seeds trading fixtures and facility grants and selects two gas points.

        Args:
            query: Runs SQL on the preview database and returns its text output.
            manifest: Fixture manifest with the seeded catalog and workspace ids.
        """
        self.query, self.manifest = query, manifest
        self.catalog = manifest["catalogId"]
        self.at = "2021-01-15T16:00:00Z"
        query(trading_fixture(self.catalog))
        query(
            f"SELECT security.initialize_operating_policies('{manifest['tenantId']}','{manifest['workspaceId']}');"
        )
        query(catalogue_fixture(manifest, "https://preview.invalid"))
        query(
            "INSERT INTO security.role_permissions SELECT id,p FROM security.roles CROSS JOIN "
            "unnest(ARRAY['ReadFacilityQuantities','RecordFacilityQuantities','ConfigureFacilityLimits'])p WHERE code='trader' ON CONFLICT DO NOTHING;"
        )
        self.points = json.loads(
            query(
                "SELECT jsonb_agg(to_jsonb(p)||jsonb_build_object('quantity',q.code) ORDER BY p.point_code) "
                "FROM ref_data.gas_delivery_conventions p JOIN ref_data.quantity_specifications q "
                "ON(q.catalog_id,q.revision_id,q.commodity_code)=(p.catalog_id,p.revision_id,p.product_code) "
                f"WHERE(p.catalog_id,p.revision_id)=('{manifest['referenceCatalogId']}','{manifest['referenceRevisionId']}') "
                "AND p.point_code IN('synthetic_gas_point_a','synthetic_gas_point_c') AND q.code='test_gas_quantity';"
            )
        )
        assert len(self.points) == 2
        self.point = self.points[0]

    def capture(self, *, day: str | None = None, cutoff: str | None = None):
        """Captures an operation context for `day` with an optional cutoff.

        Args:
            day: Business day, or None for the fixture's day.
            cutoff: Knowledge cutoff, or None for none.

        Returns:
            The captured context id.
        """
        cut = "NULL" if cutoff is None else "'" + cutoff + "'"
        return runtime_query(
            self.query,
            self.manifest,
            f"SELECT security.resolve_operation_context('{self.catalog}','{day or self.at[:10]}',{cut});",
        )

    def call(self, sql: str, *, context=None, profile: str = "trader"):
        """Runs `sql` as a runtime profile in captured market and trading contexts.

        Args:
            sql: SQL to run after the contexts are selected.
            context: Market context id, or None to capture one.
            profile: Runtime profile to run as.

        Returns:
            The SQL output.
        """
        return runtime_query(
            self.query,
            self.manifest,
            f"SELECT security.use_market_context('{self.catalog}','{context or self.capture()}');"
            f"SELECT security.use_trading_context('{self.catalog}','{self.at}');" + sql,
            profile=profile,
        )

    def record(
        self,
        body: dict[str, Any],
        assessment=None,
        operation: str | None = None,
        effective: str | None = None,
        *,
        context=None,
    ):
        """Records a storage facility command under a captured context.

        Args:
            body: Storage facility command body.
            assessment: Assessment recorded with the command, or None.
            operation: Operation id, or None for a new one.
            effective: Effective instant, or None for the fixture's time.
            context: Operation context id, or None to capture one for the effective day.

        Returns:
            The parsed command outcome.
        """
        effective = effective or self.at
        selected = context or self.capture(day=effective[:10])
        return json.loads(
            runtime_query(
                self.query,
                self.manifest,
                f"SELECT security.record_storage_facility('{self.catalog}','{operation or uuid4()}',{literal(body)},'{effective}',"
                f"{literal(assessment)},'{selected}')::text;",
            )
        )

    def read(self, facility: str, context=None):
        """Reads a storage facility's facts under a captured context.

        Args:
            facility: Id of the storage facility.
            context: Market context id, or None to capture one.

        Returns:
            The parsed facility facts.
        """
        return json.loads(
            self.call(
                f"SELECT security.read_storage_facility('{self.catalog}','{facility}')::text;",
                context=context,
            )
        )

    def source(self):
        """Book/report/allocate through frozen ordinary managed operations.

        Returns:
            The booked source ids, cached after the first run.

        Raises:
            RuntimeError: When the managed source run exits with an error.
        """
        if hasattr(self, "_source"):
            return self._source
        directory = Path(self.query("SHOW unix_socket_directories;")).resolve()
        assert directory.name.startswith("oetrm-ref-")
        root = Path(__file__).resolve().parents[1]
        frozen = directory / "storage-source-binaries"
        binaries = (
            Path(os.environ["STORAGE_FACILITY_BINARIES"])
            if os.environ.get("STORAGE_FACILITY_BINARIES")
            else root / "tests/OpenEtrm.Api.Checks/bin/Debug/net10.0"
        )
        shutil.copytree(binaries, frozen)
        packet = directory / "storage-source.json"
        packet.write_text(
            json.dumps(
                {
                    "host": str(directory),
                    "manifest": self.manifest,
                    "at": self.at,
                    "pointCode": self.point["point_code"],
                    "quantityCode": self.point["quantity"],
                }
            )
        )
        packet.chmod(0o600)
        result = subprocess.run(
            [
                str(Path(os.environ["DOTNET"]).resolve()),
                str(frozen / "OpenEtrm.Api.Checks.dll"),
                "--storage-facility-native",
                str(packet),
            ],
            cwd=root,
            capture_output=True,
            text=True,
            timeout=120,
            check=False,
        )
        if result.returncode:
            raise RuntimeError(result.stdout + result.stderr)
        print(result.stdout.strip(), flush=True)
        self._source = json.loads(Path(str(packet) + ".source.json").read_text())
        return self._source


def commercial_storage_profile(query: Callable[[Any], Any], manifest: dict[str, Any]):
    """A physical version and an expressly negotiated rate sheet for commercial booking checks.

    Args:
        query: Runs SQL on the preview database and returns its text output.
        manifest: Synthetic fixture manifest with the seeded catalog and workspace ids.

    Returns:
        The id of the saved commercial profile.
    """
    cat, definition = manifest["catalogId"], manifest["revisionId"]
    query(
        f"SELECT security.initialize_operating_policies('{manifest['tenantId']}','{manifest['workspaceId']}');"
    )
    query(
        "INSERT INTO security.role_permissions SELECT id,p FROM security.roles CROSS JOIN unnest(ARRAY['ReadFacilityQuantities','ConfigureFacilityLimits'])p WHERE code='trader' ON CONFLICT DO NOTHING;"
    )
    point = json.loads(
        query(
            "SELECT to_jsonb(p) FROM ref_data.gas_delivery_conventions p WHERE point_code='synthetic_gas_point_d' LIMIT 1;"
        )
    )
    facility, ip, op = [str(uuid4()) for _ in range(3)]
    context = runtime_query(
        query,
        manifest,
        f"SELECT security.resolve_operation_context('{cat}','2020-12-01',NULL);",
    )
    physical = {
        "kind": "define",
        "facilityId": facility,
        "expectedStateVersion": 0,
        "expectedPreviousId": None,
        "referenceCatalogId": point["catalog_id"],
        "referenceRevisionId": point["revision_id"],
        "facilityCode": point["point_code"],
        "commodity": point["product_code"],
        "quantity": "test_gas_quantity",
        "clock": "test_utc",
        "minimum": "0",
        "maximum": "2000000000",
        "implementation": "storage_total_physical_step_ratchets_v1",
        "inventoryBasis": "total_physical_inventory_v1",
        "rateBasis": "native_quantity_per_elapsed_hour_v1",
        "simultaneousFlow": "separate_injection_withdrawal_v1",
        "lossTreatment": "no_loss_v1",
        "ports": [
            {
                "portId": i,
                "pipeline": point["pipeline_code"],
                "zone": point["zone_code"],
                "point": point["point_code"],
                "product": point["product_code"],
                "direction": d,
                "contractDirection": s,
            }
            for i, d, s in [(ip, "inject", 1), (op, "withdraw", -1)]
        ],
        "ratchets": [
            {
                "lower": "0",
                "upper": "2000000000",
                "injectionPerHour": "100",
                "withdrawalPerHour": "100",
            }
        ],
        "evidence": "Synthetic hourly operating limits",
    }
    version = json.loads(
        runtime_query(
            query,
            manifest,
            f"SELECT security.record_storage_facility('{cat}','{uuid4()}',{literal(physical)},'2020-12-01',NULL,'{context}');",
        )
    )["versionId"]
    profile = {
        "kind": "storage",
        "name": "Contract regression facility",
        "code": "contract_regression",
        "expectedRevision": 0,
        "definitionRevisionId": definition,
        "storageVersionId": version,
        "injectionPortId": ip,
        "withdrawalPortId": op,
        "effectiveAt": "2020-12-01T00:00:00Z",
        "ratchets": [
            {
                "lower": "0",
                "upper": "2000000000",
                "maximumDailyInjection": "2000",
                "maximumDailyWithdrawal": "1500",
            }
        ],
    }
    return json.loads(
        runtime_query(
            query,
            manifest,
            f"SELECT desk.save_profile('{cat}','{uuid4()}',{literal(profile)});",
        )
    )["id"]
