# Execution commissions on exchange-traded futures and options

D494 selects the first fee consumer that D92 waited for: broker commissions on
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

Brokers are recorded in `trading.execution_brokers`, one row per revision with an
exact key to that revision. The booking and amendment operations that record
them wrap the existing operations in the same transaction; the legacy operations without
brokers reconcile accepted pre-upgrade requests only; fresh writes require brokers. A retry returns its first
outcome and a retry with different brokers conflicts (`futures_conflict`). An
amendment that changes only brokers or the position effect is a change.
A close-out draft repeats the position's recorded brokers and leaves the
position effect for the person to state.

Revisions written before this contract keep no brokers and are not backfilled.
Their commissions are unassessed with reason `no_broker_recorded` until the
trade is amended or rebooked with brokers. A future booked by an option event
(exercise, assignment, expiry) is not an execution: its commission is
unassessed with reason `event_booked_future`, because exercise and assignment
fees are out of scope. It stays unassessed for every later revision, including
one that names brokers.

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
  | `per_notional_v1` | rate × \|lots\| × the execution's resolved contract quantity × execution price × the product's quote multiplier; unassessed (`notional_unavailable`) without a positive notional in the row's currency |

  Per-notional uses the futures lot resolution already retained for the
  execution, the same quantities as execution P&L. It applies to futures
  products only: an option has no selected notional definition (premium or
  underlying), so saving a per-notional option row is refused. Its currency
  must equal the product's price currency: saving a row that differs is
  refused, and no FX conversion is inferred. An execution whose price, resolved
  contract quantity or quote multiplier is not positive, or whose product
  currency is not the row's exact catalog/revision/code identity, is booked with the fee unassessed
  (`notional_unavailable`); no price sign is inferred.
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
- Saving terms identical to a current head records nothing and returns that
  head (D238). A retried request returns its first outcome; the same request
  identity with other terms conflicts (`commission_request_conflict`), and a
  revision against a superseded head is stale (`commission_stale`).
- An unconfirmed schedule save keeps its original request and terms for the
  signed-in profile. Editing, Cancel or a context reset does not discard it;
  Retry sends the same command. A later denial cannot establish the outcome
  of an earlier unconfirmed save. A first definite refusal permits correction.
- A row has no business start of its own: its trade-date range is its
  validity, so a read sees the revisions its knowledge cutoff knows. Rows are
  edited only over working data.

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
- A later explicit **Determine commissions** operation determines the current
  revision's fees that are not yet determined, or that no row covered, against
  the heads current at its own knowledge time. It also reverses any earlier
  revision's fee that is still live, so one set of fees is live whichever path
  wrote the revision.
- A revision that recorded brokers but was never determined reads as **not yet
  determined**, never as an empty list.
- Automatic determination follows the accepted write: a booking requires
  `BookTrade`, and an amendment requires `AmendTrade`. Explicit **Determine
  commissions** always requires `AmendTrade`, including on revision one.
  Both paths require `ReadTrades` and a request over working data.

All writes are idempotent by request id (D238). A retry returns the first
outcome, including an explicit determination that initially records no fee
because the trade has no brokers or was booked by an option event. Later
amendments do not change that retained response.

**Unassessed reasons:**
- `no_broker_recorded`
- `no_schedule_row`
- `position_effect_missing`
- `notional_unavailable`
- `event_booked_future`

**Determined amounts.** The rounded fee is payable: it is the opposite sign of
the broker's charge. A determined zero (a round-turn closing execution) is a
fact with no cash obligation.

**Amendment and cancellation.** Every amendment reverses each earlier revision's
determined fee that is not yet reversed, then determines the new revision's fees
from the row in force on that revision's trade date. That includes an amendment
that changes only the book, so the fee follows the trade's book; when nothing
that prices the fee changed, the reversal and the revised fee cancel.

A reversal is a new fact with the opposite amount and the original payment date,
in the book that carried the fee.
If the original was paid, the reversal leaves a receivable; it never records a
refund. History keeps every determination. Futures and futures options have no
cancellation operation today; one added later must reverse the same way.

**Where the facts live.** Determinations are immutable rows in
`settlement_data.execution_commission_determinations`, recorded by
`security.determine_execution_commissions`. The managed calculation
(`src/OpenEtrm.Api/CommissionDeterminations.cs`) supplies each result; the
native writer selects the row and recomputes the amount, and refuses any
difference (`commission_determination`). They take the revision's effective
time and, for a booking or amendment, its publication. `no_schedule_row`,
`position_effect_missing` and `notional_unavailable` are recorded. `no_broker_recorded` and
`event_booked_future` are read-time states of a revision that recorded no
brokers, so they need no write.

## Cash, value and P&L

A nonzero determined fee owns an ordinary trade-bound cash obligation
(`trading.cash_payment_memberships` with a dated cash payment instrument). It
uses the same mechanism as an option premium or a futures margin adjustment.
Payments use the shared recorded-cash operation. Fees never enter futures or
option PV, price sensitivities or margin.

**Commission line (D496).** A futures trade's holding row, and a futures-option
trade's option row, state the trade's commission line:

- `complete`: whether every applicable commission of the head revision is
  determined;
- `kinds`: each applicable commission's state, and its reason when unassessed;
- `amounts`: per currency, `unpaid` (determined amounts less recorded payments)
  and `paid` (recorded payments).

The line nets every commission cash obligation of the trade that the read
sees: each determined fee and each reversal an amendment recorded, in whichever
book carries it. So after an amendment it states the live fee, and a reversed
fee that was paid leaves a positive unpaid amount, the receivable. A fee or
reversal counts from the effective time of the revision that recorded it, and
a payment from its paid time. Each counts only once the read's knowledge cutoff
knows it. Paid cash resolves as other trade cash does (`CashPaymentStore`,
`RecordedCashValuation`). A determined zero reads zero in its row's currency.
An unassessed or not yet determined commission makes the line incomplete and is
never shown as zero. A known fee or reversal whose required cash membership or
header is unreadable refuses with `commission_line`; the read cannot drop it and
report a complete zero.

Execution P&L stays gross, and an option's value excludes commissions. The
Blotter report's `commissions` adds trades' lines per currency (`unpaid`,
`paid`, `trades`) and counts `incompleteTrades`. The summary strip shows them as
**Commissions unpaid** and **Commissions paid**. The Blotter has an optional
**Commissions** column, and a position's summary lists its line beside its
value. Saved trade views retain this column and its filter, width, order and
sort as presentation settings; commissions remain unavailable as pivot or chart
measures. An option holding's Details list its commissions as the futures editor
does.

The trading P&L report states commission payments apart. Its ledger marks a
payment on a commission's cash binding (`db/migrations/0444_commission_cash_ledger.sql`),
and such a payment is never period cash, prior-cash correction or economic P&L.
Each holding and currency total states `commissions`, the change in commission
payments recognized between the two dates; the page shows it beside the result,
with a column of its own where one was paid. That report refuses futures holdings
today.

Not selected: a net P&L figure that includes commissions, and commission totals
by book or in the Blotter's pivots.

## Forward upgrade contract

Published migrations 0441–0444 remain unchanged. Migration 0447 repairs the
commission contract after that prefix; migrations 0445–0446 provide gas
cash-out binding and undelivered-day reads. The repair retains the original
writer OIDs as private helpers, keeps broker-aware entry-point OIDs and grants, and restores the
old signatures for authorized replay of accepted pre-broker commands only.
Fresh brokered writes continue through their explicit broker-aware operations.

The repair validates retained due parameters before replacing the constraint.
An invalid retained row, including a withdrawn revision, refuses the migration;
it is not assigned a payment date or rewritten. A per-notional determination
requires the complete currency reference identity. Existing determinations,
recorded payments and command receipts remain immutable.

Recorded determination receipts retain their original outcomes under current
authority. Original 0443 could return a no-fee result without recording a receipt.
Those absent operation identities and outcomes cannot be reconstructed from the
current head, and the repair invents no historical receipts. An installation that
served that version needs separate recovery analysis for such unrecorded retries.
Applying the complete upgrade from 0440 before opening the commission operations
does not introduce that serving gap. New no-fee determinations retain their first
outcomes even after a later broker amendment.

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
| Owner-selected policies (D494) | Decided 2026-11-29 |
| Commission calculation (bases, due rules, rounding, unassessed reasons) | Implemented: `src/OpenEtrm.MarketData/Trading/ExecutionCommissions.cs`; `tests/OpenEtrm.MarketData.Checks/ExecutionCommissionChecks.cs` (`--execution-commissions`) |
| Broker and position-effect fields on futures and option revisions | Implemented: `db/migrations/0441_execution_brokers.sql` and `0447_execution_commission_contract_repairs.sql` (`trading.execution_brokers`, brokered booking and amendment functions; the legacy entry points accept retained pre-upgrade requests only), `src/OpenEtrm.Api/ExecutionBrokers.cs`, the futures and option tickets and the futures amendment editor (`web/src/execution-brokers.ts`); close-out drafts repeat a position's recorded brokers; `tools/check_execution_brokers.py` (`run_preview.py --check --execution-commissions-check`) |
| Commission schedule rows, save/withdraw and reads | Implemented: `db/migrations/0442_execution_commission_rows.sql`, `src/OpenEtrm.Api/CommissionSchedule.cs`, the **Broker commissions** card on the Parties page (`web/src/broker-commissions.ts`); `tools/check_execution_commission_schedule.py` |
| Determination at booking and amendment; Determine commissions | Implemented: `db/migrations/0443_execution_commission_determinations.sql` and `0447_execution_commission_contract_repairs.sql`, `src/OpenEtrm.Api/CommissionDeterminations.cs`, the futures editor's **Commissions** section and **Determine commissions** action; `tools/check_execution_commission_determination.py`. Run all three checks with `--execution-commissions-check` |
| Cash obligation, value and P&L line | Implemented (D496): each nonzero determined fee owns a trade cash membership on its payment date, payable through recorded cash. `src/OpenEtrm.Api/CommissionLines.cs` reads each trade's line for futures reads (`FuturesStore`) and option rows (`FuturesOptionBlotter`), and the Blotter's totals (`TradingBlotter`); `ExecutionCommission.Line` and `Totals` calculate them; `web/src/execution-commissions.ts` words them in the summary strip, the Commissions column and the position summary. Checks: `--execution-commissions` (managed), `tools/check_execution_commission_value.py` (futures in `--execution-commissions-check`, options in `--exchange-check`), `web/tests/execution-commissions.test.mjs`. The trading P&L report states commission payments apart from economic P&L (`TradingPnlAccounting`, ledger marked by migration 0444; `--trading-pnl` and the option check's P&L oracle); it refuses futures holdings |
| Ticket, schedule editor and agent tools | Partial: futures and option tickets name brokers and position effect; the schedule editor is on the Parties page; the futures editor and the option holding view show commissions, and only the futures editor offers **Determine commissions**. Agent futures bookings and amendments, after approval, use the same operations and so name brokers and determine commissions, and agents' Blotter reads carry the commission line; no agent tool reads or edits schedule rows or runs Determine commissions |
| Exercise/assignment fees (lifecycle hook) | Out of scope |
