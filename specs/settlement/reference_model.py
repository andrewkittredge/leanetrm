"""PROPOSED contract oracle. Pure immutable state; no application imports or I/O.

Authority/head arguments represent trusted snapshots, not caller claims. Serial
transitions specify future atomic outcomes, not SQL/RLS/durability implementation.
"""

from __future__ import annotations

from dataclasses import dataclass
from datetime import UTC, datetime, timedelta
from fractions import Fraction
from fractions import Fraction as F
from zoneinfo import ZoneInfo

ROUND = "cash_2dp_half_even_per_occurrence_v1"
APPROVAL = "two_principals_exact_action_24h_v1"


class Refusal(ValueError):
    """A contract refusal raised with its structured refusal code."""


def require(condition, code: str):
    """Raises `Refusal` with `code` unless `condition` holds.

    Args:
        condition: Contract condition that must be truthy.
        code: Structured refusal code reported when the condition fails.

    Raises:
        Refusal: When `condition` is falsy.
    """
    if not condition:
        raise Refusal(code)


def native_month(year: int, month: int, zone: str, minutes: int):
    """Returns the UTC cells of a local-zone month at a 15- or 60-minute cadence.

    Args:
        year: Calendar year of the local month.
        month: Calendar month number (1-12).
        zone: IANA time zone that defines the local month boundaries.
        minutes: Cell length in minutes; only 15 and 60 are accepted.

    Returns:
        Consecutive `(start, end)` UTC cell pairs covering the month.
    """
    require(minutes in (15, 60), "cadence")
    z = ZoneInfo(zone)
    start = datetime(year, month, 1, tzinfo=z).astimezone(UTC)
    end = datetime(year + (month == 12), month % 12 + 1, 1, tzinfo=z).astimezone(UTC)
    step = timedelta(minutes=minutes)
    cells = []
    while start < end:
        cells.append((start, start + step))
        start += step
    return tuple(cells)


def gross_cash(
    whole_asset_mwh: tuple,
    capacity_mw: tuple,
    contract_mw: Fraction,
    strike: Fraction,
    sign: int,
):
    """Returns signed cash for the contract's MW share of whole-asset energy.

    Args:
        whole_asset_mwh: Metered whole-asset energy per asset, all non-negative.
        capacity_mw: Positive capacity per asset, aligned with `whole_asset_mwh`.
        contract_mw: Contracted MW that sets the share of the summed asset energy.
        strike: Price per MWh applied to the contract's share.
        sign: Payment direction, -1 or 1.

    Returns:
        Exact signed cash before rounding.
    """
    require(len(whole_asset_mwh) == len(capacity_mw) > 0, "asset_coverage")
    require(all(x is not None and x >= 0 for x in whole_asset_mwh), "meter_required")
    require(
        all(c > 0 for c in capacity_mw) and contract_mw > 0 and sign in (-1, 1),
        "quantity",
    )
    return (
        sign
        * F(contract_mw)
        * sum(whole_asset_mwh, F(0))
        * F(strike)
        / sum(capacity_mw, F(0))
    )


def round_cash(amount: Fraction | int, policy: str):
    """Rounds cash half-even to cents under the named rounding policy.

    Args:
        amount: Exact cash amount to round.
        policy: Rounding policy name; must be the supported per-occurrence policy.

    Returns:
        The amount rounded to cents, half to even, keeping its sign.
    """
    require(policy == ROUND, "rounding_policy")
    scaled = abs(F(amount)) * 100
    quotient, remainder = divmod(scaled.numerator, scaled.denominator)
    if 2 * remainder > scaled.denominator or (
        2 * remainder == scaled.denominator and quotient % 2
    ):
        quotient += 1
    return F(quotient if amount >= 0 else -quotient, 100)


@dataclass(frozen=True)
class Family:
    """A settlement family's fixed payment terms and trusted lineage."""

    catalog: str
    trade: str
    name: str
    origin: str
    currency: str
    zone: str
    due: datetime
    parties: tuple
    sign: int
    assignments: tuple  # trusted explicit (binding, side) lineage mappings

    def occurrence(self, year: int, month: int):
        """Returns the family's occurrence key for a settlement month.

        Args:
            year: Settlement year.
            month: Settlement month number.

        Returns:
            The `(catalog, trade, family name, year, month)` occurrence key.
        """
        return self.catalog, self.trade, self.name, year, month


@dataclass(frozen=True)
class Binding:
    """A trade head's binding: term, MW, strike, payment terms and assets."""

    id: str
    side: str
    start: datetime
    end: datetime
    mw: F
    strike: F
    due: datetime
    currency: str
    parties: tuple
    sign: int
    assets: tuple  # exact (asset/source/stage key, capacity MW, version) triples


@dataclass(frozen=True)
class Contribution:
    """One native cell's contribution from its covering binding."""

    key: tuple  # excludes caller occurrence/lineage aliases
    binding: Binding
    start: datetime
    end: datetime


@dataclass(frozen=True)
class PlannedOccurrence:
    """The planned contributions and required keys of one occurrence."""

    rows: tuple
    required_keys: frozenset
    occurrence: tuple
    trade_head: int


def plan(
    family: Family,
    year: int,
    month: int,
    minutes: int,
    history: dict[int, tuple[Binding]],
    selected_head: int,
    active_from: datetime,
    active_to: datetime,
    as_of: datetime,
):
    """Plans one contribution per active native cell from the selected head.

    Args:
        family: Settlement family whose zone, terms and lineage the bindings must match.
        year: Settlement year.
        month: Settlement month number.
        minutes: Native cell length in minutes.
        history: Bindings recorded at each trade head, keyed by head number.
        selected_head: Trade head whose bindings are planned; other heads are ignored.
        active_from: UTC start of the active period; must be a native cell boundary.
        active_to: UTC end of the active period; must be a native cell boundary.
        as_of: Business time, which must fall at or after the month's end.

    Returns:
        The `PlannedOccurrence` with one contribution per active cell.
    """
    grid = native_month(year, month, family.zone, minutes)
    require(as_of >= grid[-1][1], "month_not_complete")
    require(
        active_from in {s for s, _ in grid}
        and active_to in {e for _, e in grid}
        and active_from < active_to,
        "active_coverage",
    )
    require(selected_head in history, "trade_head")
    bindings = history[selected_head]  # deliberately never sum historical revisions
    for b in bindings:
        require((b.id, b.side) in family.assignments, "lineage_mapping")
        require(
            (b.due, b.currency, b.parties, b.sign)
            == (family.due, family.currency, family.parties, family.sign),
            "incompatible_terms",
        )
        require(
            b.start < b.end
            and b.mw > 0
            and len({a for a, _, _ in b.assets}) == len(b.assets),
            "binding",
        )
    rows = []
    for start, end in grid:
        selected = [b for b in bindings if b.start < end and start < b.end]
        active = active_from <= start and end <= active_to
        require(len(selected) == (1 if active else 0), "coverage")
        if active:
            b = selected[0]
            require(b.start <= start and end <= b.end, "native_boundary")
            key = family.catalog, family.trade, family.origin, start, end
            rows.append(Contribution(key, b, start, end))
    return PlannedOccurrence(
        tuple(rows),
        frozenset(r.key for r in rows),
        family.occurrence(year, month),
        selected_head,
    )


@dataclass(frozen=True)
class Reading:
    """A revisioned metered energy reading for one asset interval."""

    target: tuple  # asset/source/stage, UTC start, UTC end; excludes revision
    revision: str
    energy: F
    known: datetime


@dataclass(frozen=True)
class Finality:
    """A sequenced finality head for a target and the reading it finalizes."""

    target: tuple
    id: str
    sequence: int
    previous: str | None
    reading: str | None
    state: str
    effective: datetime
    known: datetime


def select_final(
    target: tuple,
    readings: tuple[Reading, ...],
    publications: tuple[Finality, ...],
    as_of: datetime,
    known_at: datetime,
):
    """Returns the visible final reading and its finality head for a target.

    Args:
        target: `(asset/source/stage key, UTC start, UTC end)` reading target.
        readings: Supplied reading revisions, all validated before selection.
        publications: Supplied finality heads, validated as per-target chains.
        as_of: Business time limiting effective finality heads.
        known_at: Knowledge cutoff limiting heads and readings.

    Returns:
        The `(reading, finality head)` pair finalized by the latest visible head.
    """
    # Validate supplied facts before selection, including excluded future facts.
    require(
        len({(r.target, r.revision) for r in readings}) == len(readings),
        "duplicate_reading",
    )
    require(all(r.energy >= 0 for r in readings), "invalid_reading")
    require(len({h.id for h in publications}) == len(publications), "duplicate_head")
    chains = {}
    for h in publications:
        chains.setdefault(h.target, []).append(h)
    for t, members in chains.items():
        chain = sorted(members, key=lambda h: h.sequence)
        previous = None
        for seq, h in enumerate(chain, 1):
            require(
                h.sequence == seq and h.previous == (previous.id if previous else None),
                "head_chain",
            )
            require(
                h.state in ("final", "withdrawn", "suspended")
                and t[2] <= h.effective <= h.known,
                "finality_time",
            )
            require(
                previous is None
                or (previous.known <= h.known and previous.effective <= h.effective),
                "head_time",
            )
            previous = h
    visible = [
        h
        for h in publications
        if h.target == target and h.effective <= as_of and h.known <= known_at
    ]
    require(bool(visible), "missing_finality")
    head = max(visible, key=lambda h: h.sequence)
    require(head.state == "final", "finality_unavailable")
    rows = [
        r
        for r in readings
        if r.target == target and r.revision == head.reading and r.known <= known_at
    ]
    require(len(rows) == 1 and rows[0].known <= head.known, "reading_unavailable")
    return rows[0], head


@dataclass(frozen=True)
class Proposal:
    """A priced settlement proposal pinned to its heads and policies."""

    occurrence: tuple
    book: str
    trade_head: int
    rows: tuple
    heads: tuple
    exact: F
    rounded: F
    due: datetime
    currency: str
    as_of: datetime
    known_at: datetime
    rounding: str
    approval_policy: str


def preview(
    family: Family,
    year: int,
    month: int,
    book: str,
    trade_head: int,
    planned: PlannedOccurrence,
    readings: tuple[Reading, ...],
    publications: tuple[Finality, ...],
    as_of: datetime,
    known_at: datetime,
    rounding,
    approval_policy: str,
):
    """Prices a planned occurrence from final readings into a `Proposal`.

    Args:
        family: Settlement family of the occurrence.
        year: Settlement year.
        month: Settlement month number.
        book: Book recorded on the proposal.
        trade_head: Trade head the plan must have been made from.
        planned: Planned occurrence whose contributions are priced.
        readings: Supplied reading revisions for the contributions' assets.
        publications: Supplied finality heads for those readings.
        as_of: Business time used to select final readings.
        known_at: Knowledge cutoff used to select final readings.
        rounding: Rounding policy applied to the exact total.
        approval_policy: Approval policy name; must be the supported policy.

    Returns:
        The `Proposal` with exact and rounded cash and the pinned finality heads.
    """
    rows = planned.rows
    require(
        planned.occurrence == family.occurrence(year, month)
        and planned.trade_head == trade_head,
        "plan_context",
    )
    require(
        frozenset(r.key for r in rows) == planned.required_keys, "contribution_coverage"
    )
    require(approval_policy == APPROVAL, "approval_policy")
    require(
        bool(rows) and len({r.key for r in rows}) == len(rows), "contribution_coverage"
    )
    total, pins = F(0), set()
    for row in rows:
        energy, capacity = [], []
        for asset, mw, _ in row.binding.assets:
            reading, head = select_final(
                (asset, row.start, row.end), readings, publications, as_of, known_at
            )
            energy.append(reading.energy)
            capacity.append(mw)
            pins.add((head.target, head.id))
        total += gross_cash(
            tuple(energy),
            tuple(capacity),
            row.binding.mw,
            row.binding.strike,
            row.binding.sign,
        )
    return Proposal(
        family.occurrence(year, month),
        book,
        trade_head,
        rows,
        tuple(sorted(pins)),
        total,
        round_cash(total, rounding),
        family.due,
        family.currency,
        as_of,
        known_at,
        rounding,
        approval_policy,
    )


@dataclass(frozen=True)
class Actor:
    """An account's principal, book, grants and delegation state."""

    account: str
    principal: str
    book: str
    grants: frozenset
    delegated: bool
    principal_grants: frozenset
    delegation_active: bool


def authority(actors, account, permission, book):
    """Returns the actor's principal if it holds `permission` on `book`.

    Args:
        actors: Trusted actor snapshots to search.
        account: Account acting on the book.
        permission: Permission required in addition to read.
        book: Book the actor must belong to.

    Returns:
        The principal of the authorized actor.
    """
    actor = next((a for a in actors if a.account == account), None)
    require(
        actor is not None
        and bool(actor.principal)
        and actor.book == book
        and {"read", permission} <= actor.grants
        and {"read", permission} <= actor.principal_grants
        and (not actor.delegated or actor.delegation_active),
        "authority",
    )
    return actor.principal


@dataclass(frozen=True)
class Approval:
    """A maker-checker approval of an exact proposal and version."""

    id: str
    proposal: Proposal
    expected: int
    maker: str
    checker: str
    maker_principal: str
    checker_principal: str
    issued: datetime
    expires: datetime


def approve(
    id: str,
    proposal: Proposal,
    expected: int,
    maker: str,
    checker: str,
    now: datetime,
    expires: datetime,
    actors: tuple[Actor, ...],
):
    """Issues a two-principal approval expiring within 24 hours.

    Args:
        id: Approval identifier.
        proposal: Exact proposal being approved.
        expected: Accepted-revision count the approval applies to.
        maker: Account that proposes; needs propose permission on the book.
        checker: Account that approves; must resolve to a different principal.
        now: Issue time.
        expires: Expiry, after `now` and at most 24 hours later.
        actors: Trusted actor snapshots used to resolve both principals.

    Returns:
        The issued `Approval`.
    """
    m = authority(actors, maker, "propose", proposal.book)
    c = authority(actors, checker, "approve", proposal.book)
    require(m != c, "separation")
    require(now < expires <= now + timedelta(hours=24), "approval_expiry")
    return Approval(id, proposal, expected, maker, checker, m, c, now, expires)


@dataclass(frozen=True)
class Command:
    """An actor's acceptance command for an approved proposal."""

    actor: str
    id: str
    proposal: Proposal
    expected: int
    approval: Approval


@dataclass(frozen=True)
class Accepted:
    """An accepted occurrence revision and its rounded amount or delta."""

    occurrence: tuple
    revision: int
    proposal: Proposal
    amount: F  # original or correction delta, already rounded
    effective: datetime
    known: datetime


@dataclass(frozen=True)
class State:
    """Accepted receipts, claimed contribution keys and used approvals."""

    accepted: tuple = ()
    claims: frozenset = frozenset()
    used_approvals: frozenset = frozenset()
    receipts: tuple = ()


def accept(
    state,
    command: Command,
    actors,
    current_heads,
    current_trade_head,
    now,
    certified_at,
):
    """Accepts an approved command, returning the new state and receipt.

    Args:
        state: Current accepted state.
        command: Acceptance command carrying its proposal and approval.
        actors: Trusted actor snapshots used to recheck authority.
        current_heads: Current finality heads; must match the proposal's pins.
        current_trade_head: Current trade head; must match the proposal's head.
        now: Acceptance time, which must fall within the approval window.
        certified_at: Knowledge time recorded on the receipt.

    Returns:
        The `(new state, receipt)` pair; a retried command returns the unchanged
            state and its original receipt.
    """
    p, approval = command.proposal, command.approval
    permission = "accept" if command.expected == 0 else "adjust"
    authority(actors, command.actor, permission, p.book)
    # Original command reconciliation precedes expiry/current-head checks.
    for original, receipt in state.receipts:
        if (original.proposal.occurrence[0], original.actor, original.id) == (
            p.occurrence[0],
            command.actor,
            command.id,
        ):
            require(original == command, "command_conflict")
            return state, receipt
    history = [a for a in state.accepted if a.occurrence == p.occurrence]
    latest = history[-1] if history else None
    require(not any(p.heads == a.proposal.heads for a in history), "already_accepted")
    require(command.expected == len(history), "version")
    require(
        approval.proposal == p and approval.expected == command.expected,
        "approval_content",
    )
    require(approval.id not in state.used_approvals, "approval_used")
    require(
        approval.issued <= now < approval.expires
        and approval.expires - approval.issued <= timedelta(hours=24),
        "approval_expired",
    )
    m = authority(actors, approval.maker, "propose", p.book)
    c = authority(actors, approval.checker, "approve", p.book)
    require(
        (m, c) == (approval.maker_principal, approval.checker_principal) and m != c,
        "separation",
    )
    require(
        tuple(sorted(current_heads)) == p.heads and current_trade_head == p.trade_head,
        "stale_proposal",
    )
    require(
        p.rounding == ROUND
        and p.approval_policy == APPROVAL
        and round_cash(p.exact, p.rounding) == p.rounded,
        "policy",
    )
    require(
        certified_at >= now >= p.as_of and certified_at >= p.known_at, "acceptance_time"
    )
    keys = frozenset(r.key for r in p.rows)
    require(len(keys) == len(p.rows) > 0, "contribution_coverage")
    if latest:
        original = history[0].proposal
        require(
            (p.rows, p.currency, p.due, p.rounding)
            == (original.rows, original.currency, original.due, original.rounding),
            "original_terms",
        )
    else:
        require(not keys & state.claims, "contribution_owned")
    delta = p.rounded - sum((a.amount for a in history), F(0))
    receipt = Accepted(p.occurrence, len(history) + 1, p, delta, now, certified_at)
    return State(
        state.accepted + (receipt,),
        state.claims | keys,
        state.used_approvals | {approval.id},
        state.receipts + ((command, receipt),),
    ), receipt


@dataclass(frozen=True)
class Balance:
    """Primary, overdue and complete values with the unaccepted count."""

    primary: F
    overdue: F
    complete: F | None
    unaccepted_count: int


@dataclass(frozen=True)
class PaymentEvidence:
    """External evidence of a full payment of an accepted obligation."""

    obligation: tuple  # (occurrence, accepted revision)
    amount: F
    effective: datetime
    known: datetime


def value_partition(
    provisional: tuple,
    accepted: tuple,
    paid: tuple,
    as_of: datetime,
    known_at: datetime,
    discount: Fraction | None,
):
    """`paid` is immutable external S4 evidence, not a payment command.

    Args:
        provisional: (contribution key, signed exact cash, due) known rows only;
            rows covered by a visible acceptance are excluded.
        accepted: Accepted receipts; those visible at `as_of`/`known_at` count.
        paid: Full payments of accepted obligations, deducted once visible.
        as_of: Business time for visibility and for deciding what is overdue.
        known_at: Knowledge cutoff for receipts and payments.
        discount: Explicit factor for cash not yet due, even for
            no-discounting (factor1).

    Returns:
        The `Balance` of discounted primary value, overdue cash, the complete
            value (None when anything is overdue) and the unaccepted row count.
    """
    visible = [a for a in accepted if a.effective <= as_of and a.known <= known_at]
    require(len({p.obligation for p in paid}) == len(paid), "duplicate_payment")
    obligations = {(a.occurrence, a.revision): a for a in accepted}
    for p in paid:
        a = obligations.get(p.obligation)
        require(
            a is not None and a.amount != 0 and p.amount == a.amount,
            "full_named_payment",
        )
        require(
            a.effective <= p.effective <= p.known and a.known <= p.known, "payment_time"
        )
    payments = {
        p.obligation: p.amount
        for p in paid
        if p.effective <= as_of and p.known <= known_at
    }
    covered = {r.key for a in visible for r in a.proposal.rows}
    require(
        len({key for key, _, _ in provisional}) == len(provisional),
        "duplicate_valuation",
    )
    rows = [(cash, due) for key, cash, due in provisional if key not in covered]
    count = len(rows)
    for a in visible:
        cash = a.amount - payments.get((a.occurrence, a.revision), F(0))
        if cash:  # accepted zero has no outstanding cash/payment right
            rows.append((cash, a.proposal.due))
    primary, overdue, has_overdue = F(0), F(0), False
    for cash, due in rows:
        if as_of >= due:
            overdue += cash
            has_overdue = True
        else:
            require(discount is not None and discount > 0, "discount_required")
            primary += cash * discount
    return Balance(primary, overdue, None if has_overdue else primary, count)
