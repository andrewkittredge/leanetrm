"""Explicit synthetic booking terms for the balance-time fee qualifiers."""

from __future__ import annotations

import json
from collections.abc import Callable
from typing import TYPE_CHECKING, Any
from uuid import uuid4

from tools.gas_park_loan_fixture import literal

if TYPE_CHECKING:
    from tools.gas_park_custody_fixture import CustodyFixture
    from tools.gas_park_loan_fixture import ParkLoanFixture

PROFILE = "physical_gas_park_loan_balance_time_v1"


def terms(rate: str = "0.004", tie: str = "to_even", increment: str = "0.01"):
    """Balance-time fee terms at a rate, rounding tie rule and increment.

    Args:
        rate: Fee rate amount.
        tie: Rounding tie rule of the payment total.
        increment: Rounding increment of the payment total.

    Returns:
        The balance fee terms with their fixed accrual policies.
    """
    return {
        "rateAmount": rate,
        "basis": "accepted_outstanding_principal_v1",
        "timeBasis": "elapsed_utc_hour_v1",
        "startPolicy": "accepted_advance_v1",
        "endPolicy": "contractual_accrual_cutoff_v1",
        "overduePolicy": "accrue_outstanding_until_cutoff_v1",
        "projectionPolicy": "remaining_return_at_fee_cutoff_v1",
        "unadvancedPolicy": "unadvanced_plan_from_later_of_earliest_or_evaluation_v1",
        "determinationPolicy": "rounded_cumulative_difference_v1",
        "accrualThroughAt": "2020-12-20T13:00:00Z",
        "roundingIncrement": increment,
        "roundingTieRule": tie,
        "roundingStage": "payment_total",
    }


def booking(
    f: ParkLoanFixture,
    owned,
    claim,
    book,
    *,
    kind: str = "loan",
    perspective: str = "customer",
    rate: str = "0.004",
):
    """A park or loan booking request carrying balance-time fee terms.

    Args:
        f: Park and loan fixture with the context, revision, entity and party.
        owned: Id of the owned gas account.
        claim: Id of the operator balance account, or None.
        book: Id of the book to book into.
        kind: Service kind, `loan` or `park`.
        perspective: Booking perspective, `customer` or `provider`.
        rate: Balance fee rate amount.

    Returns:
        The booking request with a fresh operation and snapshot id.
    """
    return {
        "operationId": str(uuid4()),
        "profile": PROFILE,
        "convention": "physical_gas_fixed_quantity_v4",
        "knowledgeMode": "current",
        "contextId": f.capture(),
        "snapshotId": str(uuid4()),
        "bookId": book,
        "definitionRevisionId": f.manifest["revisionId"],
        "legalEntityId": f.entity,
        "legalEntityRevision": 1,
        "counterpartyId": f.party,
        "counterpartyRevision": 1,
        "ownedAccountId": owned,
        "claimAccountId": claim,
        "serviceKind": kind,
        "perspective": perspective,
        "quantity": "720",
        "advanceAt": "2020-12-20T10:00:00Z",
        "returnAt": "2020-12-20T12:00:00Z",
        "fixedFeeAmount": "0",
        "feeDirection": "pay",
        "feeDueAt": "2020-12-21T12:00:00Z",
        "titlePolicy": "fungible_gas_title_transfer_return_v1",
        "returnPolicy": "same_quantity_partial_returns_v1",
        "returnTiming": "accepted_advance_then_returns_v1",
        "carrying": "nominal_mark_v1",
        "balanceFee": terms(rate),
    }


class BalanceFeeService:
    """One explicitly configured synthetic agreement and its accepted native facts."""

    def __init__(
        self,
        f: CustodyFixture | ParkLoanFixture,
        label: str,
        *,
        kind: str = "loan",
        perspective: str = "customer",
        fee_direction: str = "pay",
        quantity: str = "720",
        rate: str = "0.004",
        tie: str = "to_even",
        increment: str = "0.01",
    ):
        """Opens the accounts, binds their action policies and books the agreement.

        Args:
            f: Custody or park and loan fixture that opens accounts and books.
            label: Label of the agreement's accounts and evidence.
            kind: Service kind, `loan` or `park`.
            perspective: Booking perspective, `customer` or `provider`.
            fee_direction: Whether the booked side pays or receives the fee.
            quantity: Agreement quantity.
            rate: Balance fee rate amount.
            tie: Rounding tie rule of the fee payment total.
            increment: Rounding increment of the fee payment total.
        """
        self.f, self.label, self.quantity = f, label, quantity
        self.direction = (
            1
            if (kind, perspective) in [("loan", "customer"), ("park", "provider")]
            else -1
        )
        self.owned, self.book = f.account(label)
        self.claim = (
            f.account(label + "_claim", kind="operator_balance", book=self.book)[0]
            if self.direction == -1
            else None
        )
        self.policies = {}
        for account, actions in [
            (
                self.owned,
                [
                    "gas.owned.receive_title",
                    "gas.owned.dispatch",
                    "gas.loan.borrow",
                    "gas.loan.repay",
                    "gas.cash.record_payment",
                ],
            ),
            (
                self.claim,
                [
                    "gas.operator.record",
                    "gas.operator.settle",
                    "gas.cash.record_payment",
                ],
            ),
        ]:
            if account:
                for action in actions:
                    self.policies[account, action] = f.bind(account, action)
        self.fee_owner = self.owned if self.direction == 1 else self.claim
        f.bind(self.fee_owner, "gas.park_loan.fee_determine")
        f.at, f.day = "2020-12-19T16:00:00Z", "2020-12-19"
        self.body = booking(
            f,
            self.owned,
            self.claim,
            self.book,
            kind=kind,
            perspective=perspective,
            rate=rate,
        )
        self.body.update(
            quantity=quantity,
            feeDirection=fee_direction,
            balanceFee=terms(rate, tie, increment),
        )
        self.booked = json.loads(
            f.call(
                f"SELECT security.book_gas_park_loan('{f.catalog}',{literal(self.body)},'{f.at}')::text;"
            )
        )
        self.trade = self.booked["tradeId"]
        self.accepted = None

    def read(self, context=None):
        """The agreement's native state at a context, or at a fresh one.

        Args:
            context: Market context id to read at; a fresh capture if None.

        Returns:
            The decoded native park and loan state.
        """
        f = self.f
        selected = context or f.capture()
        return json.loads(
            f.call(
                f"SELECT security.use_market_context('{f.catalog}','{selected}');"
                f"SELECT security.use_trading_context('{f.catalog}','{f.at}');"
                f"SELECT security.read_gas_park_loan('{f.catalog}','{self.trade}','{selected}','{f.at}')::text;"
            )
        )

    def command(
        self,
        action: str,
        body: dict[str, Any],
        *,
        operation: str | None = None,
        context=None,
        preview: bool = False,
    ):
        """Records an action on the agreement and returns its outcome.

        Args:
            action: Park and loan action to record.
            body: Action request body.
            operation: Operation id; a fresh one if None.
            context: Market context id; a fresh capture if None.
            preview: Whether to preview the action without recording it.

        Returns:
            The decoded action outcome.
        """
        f = self.f
        return json.loads(
            f.call(
                f"SELECT security.record_gas_park_loan('{f.catalog}','{operation or uuid4()}',"
                f"'{self.trade}','{action}',{literal(body)},'{f.at}','{context or f.capture()}',{str(preview).lower()})::text;"
            )
        )

    def advance(self, checkpoint: Callable[[Any], None] | None = None):
        """Records the advance evidence and accepts the advance.

        Args:
            checkpoint: Called with `before` and `after` around the advance.

        Returns:
            The accepted advance outcome.
        """
        f = self.f
        f.at, f.day = "2020-12-20T16:00:00Z", "2020-12-20"
        at = self.body["advanceAt"]
        agreement = f.evidence(
            self.owned, self.label + "_agreement", "loan_agreement", self.quantity, at
        )
        title = f.evidence(
            self.owned,
            self.label + "_advance",
            "title_receipt" if self.direction == 1 else "physical_delivery",
            self.quantity,
            at,
        )
        claim = (
            f.evidence(
                self.claim,
                self.label + "_claim",
                "operator_statement",
                self.quantity,
                at,
            )
            if self.claim
            else None
        )
        lot = None
        if self.direction == -1:
            evidence = f.evidence(
                self.owned,
                self.label + "_funding",
                "title_receipt",
                self.quantity,
                "2020-12-19T08:00:00Z",
            )
            lot = f.native(
                self.owned,
                "receive_title",
                {
                    "evidenceId": evidence,
                    "quantity": self.quantity,
                    "titleAt": "2020-12-19T08:00:00Z",
                    "availableAt": "2020-12-19T08:00:00Z",
                    "originPolicy": "opening_owned_stock_v1",
                    "carrying": "nominal_mark_v1",
                },
                policy=self.policies[self.owned, "gas.owned.receive_title"],
            )["id"]
        if checkpoint:
            f.at = at
            checkpoint("before")
        self.accepted = self.command(
            "advance",
            {
                "expectedVersion": self.read()["stateVersion"],
                "agreementEvidenceId": agreement,
                "evidenceId": title,
                "claimEvidenceId": claim,
                "lotId": lot,
                "reservationId": None,
                "effectiveAt": at,
            },
        )
        if checkpoint:
            checkpoint("after")
            f.at = "2020-12-20T16:00:00Z"
        return self.accepted

    def returned(self, quantity: str, at: str, key: str):
        """Records return evidence and accepts a return of `quantity` at `at`.

        Args:
            quantity: Returned quantity.
            at: Effective instant of the return.
            key: Business key of the return and suffix of its evidence label.

        Returns:
            The accepted return outcome.
        """
        evidence = self.f.evidence(
            self.owned,
            self.label + "_" + key,
            "loan_return" if self.direction == 1 else "title_receipt",
            quantity,
            at,
        )
        return self.command(
            "return",
            {
                "expectedVersion": self.read()["stateVersion"],
                "businessKey": key,
                "evidenceId": evidence,
                "lotId": self.accepted["stockId"] if self.direction == 1 else None,
                "reservationId": None,
                "quantity": quantity,
                "effectiveAt": at,
            },
        )

    def selection(self, through: str, key: str, *, effective=None):
        """A fee determination through `through` following the latest one.

        Args:
            through: Instant the determination accrues through.
            key: Business key of the determination.
            effective: Effective instant; `through` if None.

        Returns:
            The fee determination request.
        """
        state = self.read()
        rows = state["fee"]["determinations"]
        return {
            "expectedVersion": state["stateVersion"],
            "previousDeterminationId": rows[-1]["id"] if rows else None,
            "through": through,
            "effectiveAt": effective or through,
            "businessKey": key,
            "evidence": "Synthetic accepted cumulative fee",
        }
