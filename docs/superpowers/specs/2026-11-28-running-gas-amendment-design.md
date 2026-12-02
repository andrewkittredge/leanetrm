# Amending a running physical gas trade: design

Status: the first increment is built under D470, the second under D471, the
third under D472, recorded payments across bindings under D475 and D476, and
lifecycle billing across bindings under D477, delivery operations on an
amended trade under D480, amending a trade with operations under D481, and
amending a trade with exercise or daily quantity rights under D500,
dividing a cut swing period by stated limits under D503, and sharing its budget
across the bindings under D507. It
specifies Slice 4 of
[amending a running trade](2026-11-20-running-trade-amendment-design.md). The
owner selected the two policies under [Selected policies](#selected-policies);
the rest is the maintainer's design, corrected after an independent review. See
[local qualification](../../verification.md#running-gas-amendments-d470).

## Intent

A physical gas composition can be amended only while every delivery day is in
the future and nothing operational exists
(`future_gas_composition_replace_v1`). Once its first gas day starts, every
amendment refuses with `gas_amendment_started`, and a trade with any recorded
quantity refuses with `gas_amendment_operational`. A desk cannot change the
volume, the price or the end of a deal that is delivering.

This design lets a running trade take new terms from a gas day forward, while
every started day and every fact recorded against it stays exactly as it is.

## Selected policies

The owner selected these on 28 November 2026.

1. **Effective day.** An amendment names an effective gas day that has not
   started at the working As of. Days before it keep the booked terms. Days
   from it on take the new terms and may run past the booked end. A month can
   therefore hold days under both sets of terms.
2. **Scope.** Trades with recorded daily quantities, daily cash determinations
   and monthly bills can be amended, and recording, billing and bills keep
   working on both sides of the effective day. Every other kind of recorded fact
   refuses the amendment by name. The first increment delivers this for daily
   quantities; billing follows as the second (see [Increments](#increments)).

From the shared rule of the parent design: a started day is never restated,
and ending earlier than the booked end is a termination, not an amendment.

## The model today

- A gas trade revision names one instrument. Every reader takes the latest
  revision's instrument as "the binding".
- An amendment creates a new instrument and new delivery obligations. Daily
  quantities, facility and transport links hang from the obligation. Cash
  determinations, recorded payments and elections name the instrument.
- So after an amendment nothing recorded earlier is reachable. That is why a
  trade with facts refuses.

## Approaches

1. **One trade, several bindings with coverage (chosen).** A revision holds
   one or more bindings. Each is an instrument and a half-open range of gas
   days it governs. A running amendment keeps the booked instruments for the
   days before the effective day and adds a successor instrument from it on.
   Nothing recorded is moved, copied or re-proved: a started day is still
   governed by the instrument it was booked and recorded under. Running PPAs
   already work this way (`trading.ppa_revision_bindings`).
2. **One whole-term replacement instrument, with started days proved equal and
   facts followed by lineage.** Every reader keeps one instrument, as running
   swaps do. But swap facts are keyed by trade and period, and gas facts are
   keyed by obligation and instrument. Each family of facts would need its own
   rule for a history that crosses two obligations, and a late correction of
   an old day would be recorded under terms it was not delivered under.
3. **Copy facts onto the new instrument.** Recorded facts are immutable and
   chained; copies would break their history and replay.

Approach 1 is chosen. Its cost is that every reader that assumes one
instrument must accept a binding of the head revision and respect its
coverage, and that the valuation must value a retained instrument over part of
its term. Its benefit is that no fact changes meaning.

## Contract

### Bindings

`trading.gas_revision_bindings`: for each trade revision, an ordinal, an
instrument, `coverage_from` and `coverage_to` (gas days, half-open).

- Every revision has at least one binding. Coverages of one revision do not
  overlap. The last binding's instrument is the revision's `instrument_id`.
- Existing revisions are given their one binding, covering their instrument's
  whole term, when the table is created. No reader infers a binding.
- A gas day belongs to the binding whose coverage contains it. A day in no
  coverage is not part of the trade.
- A side's gas day starts at that side's own clock boundary. Coverage is
  stated in gas days and applied to each side by its own clock.

### The amendment

Policy `running_gas_composition_forward_v1`, selected explicitly. The request
states the complete terms from the effective day forward, the effective day,
the exact head revision and a reason.

- The effective day is the first gas day of the stated terms. On every side
  of the stated terms and of every retained binding, that day has not started
  at the working As of.
- The effective day is inside the retained coverage or exactly at its end. A
  gap refuses.
- The stated terms end at or after the retained end. Ending earlier refuses:
  that is a termination.
- The new revision keeps each earlier binding with its coverage cut at the
  effective day. A binding left with no day is dropped. The successor
  instrument covers the effective day to its own end.
- The successor is admitted exactly as a booked composition is: definition
  revision, sources, units, graph, credit and agreement. It awaits its own
  commercial confirmation, as every gas amendment does (D440).
- One trade and one trade reference. A revision is immutable. A retried
  request returns its first outcome.

### Refusals

Each is a structured refusal that changes nothing.

| Code | When |
| --- | --- |
| `gas_amendment_effective` | No effective day, an impossible or started one, one that is not the first day of the stated terms, or one that leaves a gap |
| `gas_amendment_term` | The stated terms drop, or end before its own end, a physical side still running at the effective day |
| `gas_amendment_party` | The stated terms change the book, legal entity or counterparty |
| `gas_amendment_recorded` | A quantity is recorded for a gas day on or after the effective day |
| `gas_amendment_billed` | A cash determination exists for a gas day on or after the effective day (D471; the first increment refused any determination or bill) |
| `gas_amendment_operational` | The trade has service accounts, delivery operations, facility links or transport allocations |
| `gas_amendment_rights` | An exercise group holds days on both sides of the effective day (D500; the first increment refused any right, and D500 a cut coupled swing period) |
| `gas_amendment_swing_split` | A swing period coupled by a per-period total or a changed-day count holds days on both sides of the effective day, and a binding's statement of its own limits for it is missing, unexpected or malformed, or states paired totals less than one planning step apart (D503), or a shared budget names another day or is chosen where nothing is cut (D507) |
| `gas_amendment_swing_feasibility` | The kept binding's stated limits for the cut period admit no feasible completion, with or without the elections recorded for its days (D503) |
| `gas_amendment_swing_extension` | A period in question is the right's whole term, cut now or by an earlier amendment, and the successor's swing source runs past its last day, which the message names (D503) |
| `gas_amendment_swing_budget` | A cut coupled period that may be shared is given neither stated limits nor a shared budget (`swingBudget`), or both (`sharedSwingPeriod`), or a period already shared is given a statement, which it names (D507) |
| `gas_amendment_swing_shared` | A shared budget is chosen for a period an earlier amendment divided by statements, or the successor does not restate the cut right unchanged, on the same physical terms of its swing source, gas setup and held daily quantity, on every remaining day of the period and no later day of its month, or a binding holds an exercise right; the split read, the preview and the amendment refuse alike, naming the field that differs (D507; refusals selected by the owner on 2026-12-02) |
| `gas_amendment_elected` | An election is recorded on an instrument the trade still holds for a swing day on or after the effective day, or for an exercise group holding one, and no withdrawal of it is in force at the amendment's instant (D500) |
| `gas_amendment_cashout_basis` | The stated terms carry a cash-out on a side still running at the effective day with another statement basis (D497) |
| `gas_amendment_charge` | The effective day falls inside a row of a retained charge (D491; the first increment refused a day inside the charge's whole period) |
| `gas_amendment_charge_clock` | A retained charge the effective day cuts is clocked on a physical side that has ended by that day (D491) |
| `gas_amendment_charge_terms` | The stated terms do not carry a retained charge cut between its rows again, unchanged, from the effective day to its end (D491) |
| `gas_amendment_payment_period` | A recorded payment's kept days straddle the effective day, without Amend behind settlement (D475; the first increment refused any payment) |
| `gas_amendment_paid` | A recorded payment settles only days on or after the effective day (D475) |
| `gas_amendment_retained` | A whole replacement (`future_gas_composition_replace_v1`) of a trade that retains earlier terms |

A retained charge wholly before the effective day stays in force. One wholly
on or after it is replaced by the stated terms, like every other term. One the
effective day cuts between its rows keeps its earlier rows and is stated again,
unchanged, from that day (D491).

`future_gas_composition_replace_v1` is unchanged for a trade with one binding
that has not started.

### What a reader sees

- **Positions and valuation.** One position for each binding of the head
  revision, under one trade. Each is valued by its own instrument over its
  coverage. The trade's value is their sum.
- **Delivery and daily quantities.** A binding's days are its instrument's
  days inside its coverage. A quantity is recorded against the obligation of
  the binding that covers the day, including a late correction of a day before
  the effective day.
- **Daily billing and monthly bills.** A claim is a payment of the binding that
  covers the day; see [Billing across bindings](#billing-across-bindings).
  Lifecycle billing and billing discovery read every binding (D477), and
  recorded payments name their binding (D475).
- **A read that names only the trade.** A trade with several bindings
  requires the binding to be named; the read refuses otherwise.
- **Earlier knowledge and business time.** A view before the amendment sees
  the earlier revision and its bindings. Nothing recorded is rewritten.

### Valuing part of a retained instrument

A retained instrument is valued as booked, restricted to its coverage:

- A physical day outside the coverage contributes nothing.
- A cash occurrence covering days inside and outside the coverage contributes
  the share of its amount, and of its present value, that its covered days
  inside the coverage bear to all its covered days. The lifecycle already
  requires equal daily contract quantities to accrue a multi-day payment by
  whole days, so the share is exact. An occurrence that follows selected daily
  quantities takes the selected quantities of the days inside the coverage.
- An occurrence wholly outside the coverage contributes nothing.
- No amount is rounded: these are exact fractions of an exact amount.

The governing invariant, checked independently of the implementation: a
retained instrument cut at a day, plus a successor stating the same terms from
that day, has the value of the uncut instrument, measure by measure.

## Persistence

- `trading.gas_trade_revisions.effective_day`: the amendment's effective gas
  day. Null for a booking and for a whole replacement.
- `trading.gas_revision_bindings`: derived from the revision row when it is
  inserted, as delivery obligations already are. A revision with no effective
  day has one binding, its instrument, unbounded. A revision with one keeps
  each earlier binding that has a day before it, cut at it, and adds its own
  instrument from it on, unbounded above. A null bound is unbounded: a charge
  dated before the first delivery day stays inside its binding.
- The shared composition writer admits the second policy, asks the running
  refusal in place of the future one, checks the stated terms against the
  effective day once they are built, and writes the effective day on the
  revision. `security.gas_amendment_refusal` also refuses a head with more than
  one binding (`gas_amendment_retained`).
- The swing check installs migrations 0403 to 0405 after every later
  migration, to rehearse them on a populated database, and those three verify
  the writer's exact text. A migration that changes the writer can only follow
  them. The check therefore installs this migration, and any later one, after
  that chain.

## Billing across bindings

A daily claim is still named by its payment slot and gas day. The binding whose
coverage holds the day resolves it: that binding's instrument supplies the
payment's terms, its physical obligation and its fixing, and the quantity of the
revision that booked it is the held quantity. A day outside every coverage is
not a claim. Coverages never share a day, so a determination's chain, keyed by
trade, slot and day, stays with one binding; a correction of a retained day is
recorded under the instrument it was first determined under.

Slot numbers are per instrument: slot 1 can be the delivery payment in one
binding and a fee in another. Every read names the binding with the slot, and
nothing that labels or totals a payment looks it up by slot alone.

A determination records the trade revision it was made under and the binding's
instrument. Its reference to the revision therefore names a binding of that
revision rather than the revision's own instrument; every existing row already
does, through the one binding each revision received.

A monthly bill covers the union of the head's bindings: each binding's billable
payments over the expected days inside its coverage. A bill's claim is a
binding, slot and day, so one binding's determination never completes another's
day. `gas_bill_revision` refuses a month holding a determination outside those
days. A bill records the head revision and its own instrument, as before.

Recorded payments name a slot and an occurrence, and occurrence numbers restart
in each instrument's schedule, so a payment on an amended trade names its
binding (D475; see [Recorded payments across bindings](#recorded-payments-across-bindings)).
Automatic daily billing reads bindings too (D477): discovery lists each binding's
days, an occurrence names its binding, and a job saved before an amendment
keeps billing the days its terms still govern; a day the amendment moved, or a
job evaluated before the amendment's terms were in force, is refused by name and
scheduled again under the latest terms. D477 leaves facility targets and
delivery operations as they were; D480 acts on them per binding.

With billing reading bindings, an amendment may follow a billed day. A
determination for a gas day on or after the effective day refuses the
amendment (`gas_amendment_billed`, ahead of the quantity it was made from); a
bill line names a determination, so this covers bills too. The billing writer
takes the catalog write lock the amendment writer holds, so neither can pass
the other between reading the head and writing.

## Recorded payments across bindings

Selected by the owner on 29 November 2026 (D475). A payment names its binding:
its slot, occurrence numbers and no-prepayment rule are that binding's. Its
lineage is keyed by trade, instrument, slot and business key, so a revision
never moves to another binding. A payment is never apportioned: when a binding
keeps part of a paid occurrence, the payment settles the share it keeps and
cash beyond it shows overpaid. The person recording a payment states its
allocation; a suggested split in a later screen would only fill in explicit
allocations for review.

An amendment over a paid period refuses unless the role may amend behind
settlement; one that would leave a payment settling no kept day refuses for
everyone. Aggregation by trade or by binding, gross or net, is a view of these
facts and never changes them.

## Increments

1. **Built (D470).** Bindings, the native amendment, valuation over coverage and
   daily quantities. A trade with a cash determination or a bill refuses with
   `gas_amendment_billed`; daily billing, recorded payments, monthly bills and
   reads that name an amended trade without a binding refuse it by name. No
   screen states an effective day yet.
2. **Built (D471). Daily billing and monthly bills** across bindings, which lifts
   `gas_amendment_billed` and the billing and bill refusals; see
   [Billing across bindings](#billing-across-bindings).
   Recorded payments (D475, D476) and lifecycle billing and the worklist (D477)
   followed.
3. **Built (D472). The ticket and the screens**: the effective day in the
   amendment ticket, retained days shown read-only, and every binding in
   Physical operations, with a schedule view over a binding's coverage. A
   payment across a binding's edge is refused for display, not split.

## Verification

Tests are written first and are independent of the implementation.

- Managed: the cut-and-successor invariant on fixed, indexed and entry
  payments, with ended, in-progress and future days and with a paid
  occurrence; hand-computed shares of a multi-day payment; a day outside every
  coverage.
- Database, through the native operations: extending a running trade; a
  volume and price change from a mid-month day; each refusal; an unchanged
  earlier knowledge view and business-time view; a late final quantity for a
  retained day; a retry and a conflicting retry; a second amendment of an
  amended trade.
- Independent adversarial review of the temporal selection, authority,
  idempotency and the valuation arithmetic before publication.

## Delivery operations across bindings

Selected by the owner on 29 November 2026 (D480): operations on a trade that is
already amended now; amending a trade that already has operations later. An
operation acts on its obligation's binding, the obligation a service names or
the origin obligation of the account it names, never a binding inferred from a
date. A day or service terms outside that binding refuse with
`gas_operations_binding`. Facility targets, and the facility and route
allocations made from them, resolve the obligation's binding of the head; the
facility ledger, its choices and a trade's facility allocations read lines on
every binding. A read of a trade with several bindings names one.
An account acts, for a day, on whichever of its obligations has the head's
binding for that day.

## Carrying operations across an amendment

Selected by the owner on 29 November 2026 (D481): only operations dated on or
after the effective day refuse (`gas_amendment_operations`); a current facility,
adoption or route plan on or after it refuses until re-planned
(`gas_amendment_planned`); earlier operations and plans stay. The amendment
records, in its own transaction, that each service account whose obligation
held the effective day, or sat on a binding the amendment drops, continues on
the successor obligation that states the same physical side again in the same
pool (`trading.gas_service_continuations`); one that cannot, while its terms run
into the new terms, refuses the amendment (`gas_amendment_service_pool`). The
account is the same pool, with the same terms; the head's bindings decide which of its
obligations holds a day, so the retained binding holds it to the day before the
effective day and the successor from it. Any other obligation for an existing
pool still refuses with `gas_operations_pool_continuity`.

## Not included

- Dividing an exercise group at the effective day. Rights whose periods the
  effective day does not cut carry across an amendment (D500), as a cash-out
  does (D497), and a cut swing period is divided by the limits each binding
  states (D503) or kept as one budget the bindings share (D507). Turning a
  shared budget into stated shares later is not.
- Restating a started day, a termination, and a change of book alone without
  a new instrument.
- A profit and loss column for the impact of amendments.
- Gas storage (Slice 5 of the parent design).
