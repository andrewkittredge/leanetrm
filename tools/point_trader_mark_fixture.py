"""Synthetic empty direct points and independent rate pins for publication checks."""

import hashlib
import json
from collections.abc import Callable
from datetime import datetime
from typing import Any
from uuid import uuid4

from tools.gas_transport_financial_fixture import FinancialTransportFixture, literal

POLICY = "manual_final_direct_point_trader_mark_v1"


def instant(value: str):
    """Returns an ISO instant in UTC with microseconds and a `Z` suffix.

    Args:
        value: ISO instant text.

    Returns:
        The normalized instant text.
    """
    return (
        datetime.fromisoformat(value)
        .isoformat(timespec="microseconds")
        .replace("+00:00", "Z")
    )


def identity(domain: str, fields: list[str]):
    """Returns `domain` with the SHA-256 of its length-prefixed fields.

    Args:
        domain: Identity domain.
        fields: Fields hashed after the domain.

    Returns:
        The domain, a colon and the hexadecimal digest.
    """
    payload = b"".join(
        str(len(value.encode("utf-8"))).encode("ascii") + b":" + value.encode("utf-8")
        for value in [domain, *fields]
    )
    return domain + ":" + hashlib.sha256(payload).hexdigest()


class PointTraderMarkFixture(FinancialTransportFixture):
    """A financial Transport fixture over a revision without direct points."""

    def __init__(self, query: Callable[..., Any], manifest: dict[str, Any]):
        """Seals a copied revision with fresh rate pins and no point marks.

        Args:
            query: Runs SQL on the owned preview database and returns its output.
            manifest: Preview manifest; it gains the copied revision's input market.
        """
        super().__init__(query, manifest)
        original, selected = self.definition_revision, str(uuid4())
        self.imported_definition, self.imported_observation = original, self.observation
        self.imported_rate_observations = self.rate_observations
        rows = [
            "BEGIN;SELECT pg_advisory_xact_lock(730849102);",
            f"INSERT INTO market_data.revisions VALUES('{self.catalog}','{selected}','{self.reference}','{self.valuation_reference}','draft',0);",
        ]
        for table in [
            "revision_periods",
            "contracts",
            "curves",
            "series",
            "curve_members",
            "rate_curves",
            "rate_curve_tenors",
        ]:
            rows.append(
                f"INSERT INTO market_data.{table} SELECT(jsonb_populate_record(NULL::market_data.{table},"
                f"to_jsonb(r)||jsonb_build_object('revision_id','{selected}'))).* FROM market_data.{table} r "
                f"WHERE(catalog_id,revision_id)=('{self.catalog}','{original}');"
            )
        rows.append(
            f"INSERT INTO market_data.curves SELECT(jsonb_populate_record(NULL::market_data.curves,to_jsonb(c)||"
            f"jsonb_build_object('code','transport_rights_alias','name','Synthetic exact point alias'))).* FROM market_data.curves c "
            f"WHERE(catalog_id,revision_id,code)=('{self.catalog}','{selected}','transport_rights');"
        )
        rows.append(
            f"INSERT INTO market_data.curve_members SELECT(jsonb_populate_record(NULL::market_data.curve_members,to_jsonb(m)||"
            f"jsonb_build_object('curve_code','transport_rights_alias'))).* FROM market_data.curve_members m "
            f"WHERE(catalog_id,revision_id,curve_code)=('{self.catalog}','{selected}','transport_rights');"
        )
        rows.append(
            f"UPDATE market_data.revisions SET state='sealed' WHERE(catalog_id,id)=('{self.catalog}','{selected}');"
        )
        selected_rates = {}
        for at, observations in self.rate_observations.items():
            pins = []
            for old in observations:
                observation = str(uuid4())
                pins.append(observation)
                rows.append(
                    f"INSERT INTO market_data.observations SELECT(jsonb_populate_record(NULL::market_data.observations,to_jsonb(o)||"
                    f"jsonb_build_object('id','{observation}','definition_revision_id','{selected}','source_event_id','{observation}',"
                    f"'source_revision_id','1','corrects_id',NULL,'received_at',clock_timestamp()))).* FROM market_data.observations o "
                    f"WHERE(catalog_id,id)=('{self.catalog}','{old}');"
                )
            selected_rates[at] = pins
        rows.append(
            f"INSERT INTO trading.publications SELECT '{self.catalog}',coalesce(max(publication_order),0)+1,pg_current_xact_id() FROM trading.publications WHERE catalog_id='{self.catalog}';"
        )
        from tools.rate_curve_fixture import discount_default

        rows.append(
            discount_default(
                self.catalog,
                str(uuid4()),
                selected,
                f"'{self.reference}','{self.valuation_reference}'",
                "usd",
                "transport_package_discount",
                f"(SELECT max(publication_order) FROM trading.publications WHERE catalog_id='{self.catalog}')",
                "2020-01-01T00:00:00Z",
            )
        )
        rows.append("COMMIT;")
        query("\n".join(rows))
        self.definition_revision = selected
        self.rate_observations = selected_rates
        self.observation = self.provider_observation = None
        self.frames = [
            {
                "at": at,
                "observationIds": pins,
                "frozenObservationIds": [],
                "curveContracts": {},
            }
            for at, pins in selected_rates.items()
        ]
        manifest.setdefault("inputMarkets", []).append(
            {"revisionId": selected, "frames": self.frames}
        )
        # The publisher persona has only its ordinary market permissions. No
        # financial/operating authority is borrowed from the fixture's trader.
        query(
            "DELETE FROM security.role_permissions WHERE role_id=(SELECT id FROM security.roles WHERE code='market_data_editor') "
            "AND permission NOT IN('ReadMarketData','ImportObservations');"
        )

    def point_target(
        self,
        *,
        previous: str | None = None,
        event: str | None = None,
        curve: str = "transport_rights",
        contract: str | None = None,
        series: str | None = None,
        at: str | None = None,
    ):
        """Returns the exact point and source identity a trader mark targets.

        Args:
            previous: Id of the observation the mark replaces, if any.
            event: Source event id; derived from the point when omitted.
            curve: Curve code.
            contract: Contract id; the fixture's contract when omitted.
            series: Series id; the fixture's series when omitted.
            at: Observation instant; the valuation instant when omitted.

        Returns:
            The mark target with its point, source and revision identities.
        """
        at = instant(at or self.valuation_at)
        series = series or self.series
        point = [
            self.catalog,
            self.definition_revision,
            series,
            "synthetic_transport_marks",
            "trader_mark",
            at,
        ]
        event = event if event is not None else identity("manual_point_event_v1", point)
        return {
            "definitionRevisionId": self.definition_revision,
            "referenceCatalogId": self.reference,
            "referenceRevisionId": self.valuation_reference,
            "curveCode": curve,
            "contractId": contract or self.contract,
            "seriesId": series,
            "source": "synthetic_transport_marks",
            "quote": "signed_transport_pv",
            "observedAt": at,
            "sourceEventId": event,
            "sourceRevisionToken": identity(
                "manual_point_revision_v1", [*point, event, previous or ""]
            ),
            "expectedPreviousObservationId": previous,
        }

    def command(
        self,
        value: int | str,
        *,
        target: dict[str, Any] | None = None,
        evidence: str = "Synthetic explicitly entered signed point value",
    ):
        """Returns a manual trader-mark command for `value` at a point target.

        Args:
            value: Signed point value.
            target: Point target; the default `point_target()` when omitted.
            evidence: Evidence text.

        Returns:
            The mark command.
        """
        return {
            "policy": POLICY,
            "target": target or self.point_target(),
            "value": value,
            "evidence": evidence,
            "originalInputs": None,
        }

    def market_context(self, *, profile: str = "editor", day: str | None = None):
        """Resolves an operation context for `day` as `profile`.

        Args:
            profile: Profile that resolves the context.
            day: Business day; the valuation day when omitted.

        Returns:
            The operation context id.
        """
        return self.call(
            f"SELECT {self.context_operation}('{self.catalog}','{day or self.valuation_at[:10]}',NULL);",
            profile=profile,
        )

    def publish(
        self,
        body: dict[str, Any],
        *,
        operation: str | None = None,
        context=None,
        profile: str = "editor",
        commit: bool = True,
    ):
        """Records a point trader mark and returns its receipt.

        Args:
            body: Mark command.
            operation: Operation id; a new one when omitted.
            context: Operation context; resolved as `profile` when omitted.
            profile: Profile that records the mark.
            commit: Whether to commit the transaction.

        Returns:
            The publication receipt.
        """
        operation = operation or str(uuid4())
        context = context or self.market_context(profile=profile)
        return json.loads(
            self.call(
                f"SELECT security.record_point_trader_mark('{self.catalog}','{operation}',{literal(body)},"
                f"'{context}','{self.valuation_at}')::text;",
                profile=profile,
                commit=commit,
            )
        )

    def publication_heads(self):
        """Counts the catalog's observations, knowledge events and publications.

        Returns:
            A JSON array of the three counts.
        """
        return self.query(
            f"SELECT jsonb_build_array((SELECT count(*) FROM market_data.observations WHERE catalog_id='{self.catalog}'),"
            f"(SELECT count(*) FROM market_data.knowledge_events WHERE catalog_id='{self.catalog}'),"
            f"(SELECT count(*) FROM trading.publications WHERE catalog_id='{self.catalog}'));"
        )
