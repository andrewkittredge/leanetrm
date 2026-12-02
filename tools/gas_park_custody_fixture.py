"""Explicit synthetic inputs for same-point retained-title Park custody."""

import json
from collections.abc import Callable
from pathlib import Path
from typing import Any
from uuid import uuid4

from tools.gas_park_loan_fixture import ParkLoanFixture, literal
from tools.gas_park_loan_fixture import fixture as park_loan_fixture

PROFILE = "physical_gas_park_custody_v1"
RETURN_ORDER = "nondecreasing_accepted_custody_return_instants_v1"


def fixture(root: Path):
    """Adds the market hub as an explicit custody delivery point.

    Args:
        root: Repository root the Park loan fixture is built from.

    Returns:
        The reference, market and security SQL and the manifest of the extended fixture.
    """
    reference, market, security, manifest = park_loan_fixture(root)
    # This synthetic market hub is also an explicitly declared physical custody
    # point. Its existing independent market mark needs no location inference.
    pins = f"'{manifest['referenceCatalogId']}','{manifest['referenceRevisionId']}'"
    rows = f"INSERT INTO ref_data.pipeline_delivery_points VALUES({pins},'test_pipeline_a','synthetic_gas_zone_a','test_hub_a');\n"
    rows += f"INSERT INTO ref_data.gas_delivery_conventions VALUES({pins},'test_pipeline_a','synthetic_gas_zone_a','test_hub_a','test_gas','test_utc',0);\n"
    marker = "UPDATE ref_data.revisions SET"
    assert market.count(marker) == 1
    return reference, market.replace(marker, rows + marker, 1), security, manifest


class CustodyFixture(ParkLoanFixture):
    """The Park loan fixture extended with Park custody commands."""

    def __init__(self, query: Callable[..., Any], manifest: dict[str, Any]):
        """Sets up the Park loan fixture and grants gas operations permissions.

        Args:
            query: Runs SQL on the owned database and returns its output.
            manifest: Synthetic fixture manifest naming the catalog and reference revision.
        """
        super().__init__(query, manifest)
        query(
            "INSERT INTO security.role_permissions SELECT role_id,p.code FROM security.role_permissions r "
            "CROSS JOIN security.permissions p WHERE r.permission='AmendTrade' AND p.code IN "
            "('ReadGasOperations','RecordGasOperations','ConfigureGasServices') ON CONFLICT DO NOTHING;"
        )

    def book_scope(self, label: str):
        """Creates a synthetic book labelled `label` and returns its id.

        Args:
            label: Suffix of the book's synthetic name.

        Returns:
            The new book id.
        """
        book = str(uuid4())
        self.query(
            f"INSERT INTO trading.books SELECT catalog_id,'{book}',portfolio_id,'Synthetic {label}',publication_order,effective_at "
            f"FROM trading.books WHERE(catalog_id,id)=('{self.catalog}','d1000000-0000-0000-0000-000000000001');"
        )
        return book

    def booking(
        self,
        book: str,
        perspective: str,
        owned,
        *,
        fee: str = "12.5",
        direction: str = "pay",
    ):
        """Returns a complete Park custody booking request for `book`.

        Args:
            book: Id of the book to book into.
            perspective: `customer` or `provider` side of the custody service.
            owned: Id of the customer's gas owned account, or None for the provider.
            fee: Fixed fee amount; `0` books no fee due date.
            direction: Whether the fixed fee is paid (`pay`) or received (`receive`).

        Returns:
            The booking request with a fresh operation id and captured context.
        """
        return {
            "operationId": str(uuid4()),
            "snapshotId": str(uuid4()),
            "contextId": self.capture(),
            "definitionRevisionId": self.manifest["revisionId"],
            "convention": "physical_gas_fixed_quantity_v4",
            "knowledgeMode": "current",
            "profile": PROFILE,
            "bookId": book,
            "legalEntityId": self.entity,
            "legalEntityRevision": 1,
            "counterpartyId": self.party,
            "counterpartyRevision": 1,
            "referenceCatalogId": self.manifest["referenceCatalogId"],
            "referenceRevisionId": self.manifest["referenceRevisionId"],
            "point": self.terms["location"],
            "quantitySpecification": self.terms["quantity"],
            "currency": self.terms["currency"],
            "ownedAccountId": owned,
            "serviceKind": "park",
            "perspective": perspective,
            "quantity": "720",
            "parkAt": "2020-12-20T10:00:00Z",
            "returnAt": "2020-12-21T12:00:00Z",
            "titlePolicy": "customer_title_retained_v1",
            "returnPolicy": "same_point_same_basis_partial_custody_returns_v1",
            "returnTiming": "accepted_custody_then_returns_v1",
            "returnOrder": RETURN_ORDER,
            "usePolicy": "no_use_or_sale_of_custody_v1",
            "lossPolicy": "unqualified_loss_requires_reconciliation_v1",
            "physicalPolicy": "custody_only_no_inferred_flow_v1",
            "planPolicy": "unaccepted_custody_plan_from_later_of_earliest_or_evaluation_v1",
            "fixedFeeAmount": fee,
            "feeDirection": direction,
            "feeDueAt": None if fee == "0" else "2020-12-22T12:00:00Z",
            "feeRecognition": "accepted_custody_v1",
        }

    def book(self, body: dict[str, Any]):
        """Books Park custody from `body` and returns the native outcome.

        Args:
            body: Park custody booking request.

        Returns:
            The decoded booking outcome.
        """
        return json.loads(
            self.call(
                f"SELECT security.book_gas_park_custody('{self.catalog}',{literal(body)},'{self.at}')::text;"
            )
        )

    def read(self, trade, *, context=None):
        """Reads the trade's Park custody at the captured or given context.

        Args:
            trade: Id of the custody trade.
            context: Operation context id to read at; a fresh capture when omitted.

        Returns:
            The decoded custody read.
        """
        selected = context or self.capture()
        return json.loads(
            self.call(
                f"SELECT security.use_market_context('{self.catalog}','{selected}');"
                f"SELECT security.use_trading_context('{self.catalog}','{self.at}');"
                f"SELECT security.read_gas_park_custody('{self.catalog}','{trade}','{selected}','{self.at}')::text;"
            )
        )

    def custody_evidence(
        self,
        trade,
        key: str,
        kind: str,
        quantity: str,
        observed: str,
        *,
        revision: int = 0,
        operation: str | None = None,
        context=None,
    ):
        """Records independently observed custody evidence for the trade.

        Args:
            trade: Id of the custody trade.
            key: Source key of the evidence.
            kind: Evidence kind.
            quantity: Observed quantity as decimal text.
            observed: Instant the custody was observed.
            revision: Evidence revision the record expects to supersede.
            operation: Operation id; a fresh one when omitted.
            context: Operation context id; a fresh capture when omitted.

        Returns:
            The decoded recorded evidence.
        """
        body = {
            "sourceKey": key,
            "expectedRevision": revision,
            "kind": kind,
            "quantity": quantity,
            "observedAt": observed,
            "evidence": "Synthetic independently observed custody record",
        }
        return json.loads(
            self.call(
                f"SELECT security.record_gas_park_custody_evidence('{self.catalog}','{operation or uuid4()}',"
                f"'{trade}',{literal(body)},'{self.at}','{context or self.capture()}')::text;"
            )
        )

    def custody_policy(self, action: str):
        """Saves a manual policy for the custody action and returns its id.

        Args:
            action: Custody action name after the `gas.park_custody.` prefix.

        Returns:
            The new policy id.
        """
        policy = str(uuid4())
        body = {
            "operationId": str(uuid4()),
            "policyId": policy,
            "expectedRevision": 0,
            "action": "gas.park_custody." + action,
            "mode": "manual",
            "fromAt": "2020-01-01T00:00:00Z",
            "untilAt": "2022-01-01T00:00:00Z",
            "implementation": "explicit_lifecycle_action_policy_v1",
        }
        self.call(f"SELECT lifecycle.save_policy('{self.catalog}',{literal(body)});")
        return policy

    def record(
        self,
        trade,
        action: str,
        body: dict[str, Any],
        policy: str,
        *,
        operation: str | None = None,
        context=None,
        preview: bool = False,
    ):
        """Records or previews a custody lifecycle action under `policy`.

        Args:
            trade: Id of the custody trade.
            action: Custody lifecycle action, such as `return`.
            body: Action request body.
            policy: Id of the saved action policy, at revision 1.
            operation: Operation id; a fresh one when omitted.
            context: Operation context id; a fresh capture when omitted.
            preview: Previews the action without recording it.

        Returns:
            The decoded action outcome or preview.
        """
        return json.loads(
            self.call(
                f"SELECT security.record_gas_park_custody('{self.catalog}','{operation or uuid4()}',"
                f"'{trade}','{action}',{literal(body)},'{self.at}','{context or self.capture()}','{policy}',1,{str(preview).lower()})::text;"
            )
        )
