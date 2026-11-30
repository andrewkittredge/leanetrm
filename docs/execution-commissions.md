# Execution commissions on exchange-traded futures and options

D484 selects the first fee consumer that D92 waited for: broker commissions on
exchange-traded futures and futures-option executions. This document is the
contract. The **Status** section at the end separates what is implemented
from what is still to build.

## Scope

- Two commission kinds:
  - `execution_commission`, charged by the trade's executing broker;
  - `clearing_commission`, charged by the trade's clearing broker.
- Futures trades and futures-option trades, both premium-paid and margined.
- Out of scope:
  - exchange, clearing-house and regulatory fees;
  - fees on exercise, assignment, expiry or futures delivery;
  - tiers, minimum and maximum charges;
  - manual overrides.

## Brokers and position effect on the trade

A futures or futures-option trade revision names two brokers:

- a **clearing broker**: required on every booking and amendment written under
  this contract;
- an **executing broker**: optional. A trade without one has no execution
  commission.

Each broker is an exact counterparty version (`trading.counterparties`). The
trade's counterparty keeps its existing meaning.

An optional explicit **position effect** (`open` or `close`) states whether the
execution opens or closes lots. The application never infers it from
positions.

Revisions written before this contract keep no brokers and are not backfilled.
Their commissions are unassessed with reason `no_broker_recorded` until the
trade is amended or rebooked with brokers. A future booked by an option event
(exercise, assignment, expiry) is not an execution: its commission is
unassessed with reason `event_booked_future`, because exercise and assignment
fees are out of scope.

## Commission schedule

A commission schedule row is an immutable revision with its own knowledge time.

**Key:**
- kind;
- broker (counterparty identity, citing the exact version it was saved
  against);
- product: a futures product or a futures-option product, by reference catalog
  and code, citing the exact reference revision.

**Validity:** a half-open range of trade dates. The end is either a stated date
or an explicitly selected open end.

**Terms:**
- **Rate:** nonnegative and exact.
- **Currency:** an exact reference currency.
- **Basis**, one of:

  | Basis | Amount for one execution |
  |---|---|
  | `per_lot_per_side_v1` | rate × \|lots\| |
  | `flat_per_execution_v1` | rate |
  | `per_round_turn_open_v1` | rate × \|lots\| when the position effect is `open`; zero when `close`; unassessed (`position_effect_missing`) when not stated |
  | `per_notional_v1` | rate × \|lots\| × the execution's resolved contract quantity × execution price × the product's quote multiplier |

  Per-notional uses the futures lot resolution already retained for the
  execution, the same quantities as execution P&L. It applies to futures
  products only: an option has no selected notional definition (premium or
  underlying), so saving a per-notional option row is refused. Its currency
  must equal the product's price currency: saving a row that differs is
  refused, and no FX conversion is inferred.
- **Due rule**, one of the following, all producing a UTC payment date under
  `utc_payment_day_v1`:
  - `trade_date_utc_v1`: due on the trade date;
  - `next_month_day_utc_v1`: due on the stated day 1–28 of the month after the
    trade date, with no holiday adjustment;
  - `trade_date_plus_days_utc_v1`: due the stated 1–366 calendar days after
    the trade date, with no business-day adjustment.
- **Rounding:** `currency_minor_units_to_even_v1` with stated decimal places
  (0–12). Each execution's fee rounds once.

**Saving rules:**
- Rows with the same kind, broker and product may not have overlapping
  validity among their current heads; saving an overlapping row is refused.
- A withdrawn head covers nothing. Withdrawing a row is a new revision.
- A changed rate is a new revision. Fees already determined keep the revision
  they cite.

## Determination

**When fees are determined.** A booking or amendment determines each
applicable commission kind in the same publication transaction. The row
selected is the head current at the operation's knowledge time whose validity
covers the trade date.

- Exactly one covering row gives a **determined** fee. It retains:
  - the row revision, basis and rate;
  - the execution facts it used;
  - the exact and rounded amounts;
  - the payment date.
- No covering row gives an **unassessed** fee with a structured reason. The
  booking still succeeds and the fee is never shown or valued as zero.
- A later explicit **Determine commissions** operation retries unassessed fees
  against the heads current at its own knowledge time.

All writes are idempotent by request id (D238). A retry returns the first
outcome.

**Unassessed reasons:**
- `no_broker_recorded`
- `no_schedule_row`
- `position_effect_missing`
- `event_booked_future`

**Determined amounts.** The rounded fee is payable: it is the opposite sign of
the broker's charge. A determined zero (a round-turn closing execution) is a
fact with no cash obligation.

**Amendment and cancellation.** An amendment that changes lots, price, trade
date, brokers or position effect reverses the prior determined fee and
determines a revised one. The revised fee uses the row in force on the
revision's trade date. A cancellation only reverses. The reversal is a new
fact with the opposite amount and the original payment date. If the original
was paid, the reversal leaves a receivable; it never records a refund. History
keeps every determination.

## Cash, value and P&L

A nonzero determined fee owns an ordinary trade-bound cash obligation
(`trading.cash_payment_memberships` with a dated cash payment instrument). It
uses the same mechanism as an option premium or a futures margin adjustment,
and is valued as ordinary cash.

Payments use the shared recorded-cash operation. Fees never enter futures or
option PV, price sensitivities or margin. Reports show commissions as their
own line beside gross execution P&L, which stays gross.

## Authorization

- **Saving and withdrawing schedule rows:** the existing `ManageAgreements`
  permission (the contracts officer role), since commission terms are an
  agreement with the broker. No permission is added.
- **Booking and amending:** keep their existing permissions.
- **Determine commissions:** requires `AmendTrade` on the trade.
- **UI and agents:** both use the same native operations.

## Status

| Part | State |
|---|---|
| Owner-selected policies (D484) | Decided 2026-11-29 |
| Commission calculation (bases, due rules, rounding, unassessed reasons) | Implemented: `src/OpenEtrm.MarketData/Trading/ExecutionCommissions.cs`; `tests/OpenEtrm.MarketData.Checks/ExecutionCommissionChecks.cs` (`--execution-commissions`) |
| Broker and position-effect fields on futures and option revisions | Planned |
| Commission schedule rows, save/withdraw and reads | Planned |
| Determination at booking and amendment; Determine commissions | Planned |
| Cash obligation, value and P&L line | Planned |
| Ticket, schedule editor and agent tools | Planned |
| Exercise/assignment fees (lifecycle hook) | Out of scope |
