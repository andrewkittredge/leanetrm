# Lifecycle and currency P&L qualification

Status: qualification plan, 2026-11-30. Component checks exist; complete native
cross-event and populated-database qualification is outstanding. This plan adds
no production writes or deployed capability. The accounting contract remains
[trading P&L](trading-pnl.md); the proposed reporting-currency extension is
[FX reporting](fx-reporting-design.md).

## Scope and controls

Use economic P&L as a front-to-back reconciliation of trades, prices, lifecycle
facts, cash and ownership. Qualify every seeded currency and currency-denominated
index, not only USD or one representative foreign trade. A record's presence in
a large population is not evidence that its lifecycle is valued correctly.

Qualify both as-known endpoint contexts and restatement at an explicit later
cutoff. Keep gross P&L and a separate unpaid/paid commission reconciliation.
Reaching maturity, expiry, a delivery date or a due date does not by itself prove
an accepted event, ownership transfer or payment.

Tests use isolated disposable resources and synthetic data through native
business operations. Existing production is not a test target. Obtain an
explicitly scoped synthetic population snapshot or reproduce the seed in an isolated
installation; retain application/schema/seed identities and never import live
credentials or jobs into a test runtime. Preserve private population data and
installation evidence outside the public application repository.

## Present integration gaps

These are source-level boundaries, not claims that the full matrix was run:

| Area | Current boundary and integration work |
| --- | --- |
| Futures | `AccountingPricingPolicy` selects legacy execution P&L; `PortfolioAccounting` refuses it as a remaining-PV basis. Reuse native margin valuation and accepted cash under explicitly selected policies |
| Exercised options | `FuturesOptionPortfolio` withholds accounting facts when linked futures exist. Include parent, generated future, accepted margin and physical successor ownership without duplication |
| Swaps | General `SwapPortfolio` does not provide the accounting facts required by portfolio P&L; the separate swap settlement/P&L consumer is not general-report coverage |
| Physical gas | `GasPortfolio` supplies accounting facts for bounded started swing/balance cases; other endpoint values do not establish complete gas P&L |
| Physical inventory and services | Whole-book owned gas, cross-clock transport and custody have explicit report fences. Require owned continuation and cash contracts before removing them |
| Other physical products | PPA overdue-excluding values and crude/LNG operational cash do not establish full remaining-value accounting; qualify each product's supported lifecycle separately |
| Knowledge time | Public ingress requires one shared cutoff. Add independently selected opening/closing cutoffs for original as-known views |
| Commissions | P&L states payment changes separately; unpaid amounts and unassessed status come from commission lines and need an explicit reconciliation |
| Trade/book transfers | Generic non-earning-transfer arithmetic exists; no native producer was found in the reviewed source. Native evidence is required before claiming transfer coverage |
| FX | Native currency discounting exists; translated values, cash and P&L are proposed in the FX design |
| Scale | The report refuses more than 16 opening price factors and has synchronous request limits. Trade count alone cannot establish full-population coverage |

Structured refusals are correct safety behavior. Record them as coverage gaps,
not passes for economic reconciliation and not zero P&L. A missing component
must not produce a successful complete portfolio subtotal.

## Event and date inventory

Build an inventory from native definitions, accepted events and payment facts,
with exact trade/binding/book/owner, product, source/index, currency references,
business instant, knowledge publication and close convention. Distinguish:

- planned obligations, due but unprocessed events and accepted facts;
- futures last trading, final margin, delivery/title and cash payment;
- option exercise/assignment/expiry, linked futures and later physical ownership;
- native value currency, index quote currency/unit, settlement currency and fee
  currency; rate definitions and their actual date coverage;
- events missing a preceding/following valid close, or lacking historical sources.

For every event test the last eligible close before it, the event instant where
supported, the first close after it and the next payment/completion boundary.
Also run every adjacent retained close and selected multiday windows spanning
several events. Respect each session's clock and calendar; do not substitute UTC
calendar days or the latest close from another session.

Backfilled seed facts were not known at their earlier business dates. A genuine
as-known test uses retained cutoffs before/after actual publications. If an
original close or source did not yet exist, report that absence. Do not retime
knowledge to fabricate an original history.

## Required event matrix

| Family | Cases and independent expected behavior |
| --- | --- |
| Futures VM | Long/short, nonunit lots, daily/final determination, unpaid/part-paid/paid, corrected settlement and reversal; pending VM plus accepted obligations and actual cash conserve the independently calculated amount |
| Futures maturity | Final margin ends the correct open exposure; outstanding cash survives until paid; no invented settlement from a date crossing |
| Options | Call/put, long/short, ITM/OTM/ATM, supported American/European policies, lapse, early/terminal exercise, assignment, partial/full lots, contrary instructions and unpaid/paid premiums; unsupported style/policy combinations remain explicit |
| Option successors | Option to generated future to daily/final margin, and where supported to physical obligation/title/inventory. Trace stable parent/child identities and quantity signs; no duplicated child or lost exercised value |
| Physical delivery | Scheduled/allocated/measured quantity, partial delivery, title/receipt, outstanding commercial cash, billing correction and payment. Separate contractual PV from inventory valuation and cost/COGS |
| Swaps and indexed cash | Fixing publication, period completion, outstanding settlement, partial/full/net payment and correction; reuse native gross allocations and prior paid history |
| Trade events | New bookings, quantity/price/term amendments, book moves, reductions and offset trades; cancellation/termination only where actually supported. Preserve owner continuity and both book sides of transfers |
| Fees | Applicable execution/clearing fees, determined zero, unassessed reasons, due/unpaid/partial/paid, amendments, reversal after payment and refund receivable; no fee paid twice and no inclusion in gross P&L |
| Temporal events | Late cash/event/FX publication, revised closes, corrected amounts/dates, effective-at-opening and effective-at-closing boundaries, known future-effective facts, exact retries and same-fact retries |
| Interval-only owners | Booking and settlement wholly inside the interval; cash owners absent at one/both endpoints; generated futures and transferred holdings. No selection limited to endpoint live holdings may silently omit them |
| Currencies/indices | Every populated denomination/index and unit/multiplier combination, differing fee currency, exact-reference collisions, supported negative rates, calendar differences and missing curve coverage |

Do not assert that all lifecycle days have zero P&L under frozen prices. Time,
funding, fixings and contractual decisions can create genuine movement. Use a
small independent signed-cash/remaining-value oracle with the selected policy.
Zero-gain payment or handoff tests hold the relevant economic inputs constant.

## Reconciliation and evidence

For each native currency and exact owned scope, prove:

```text
closing value − opening value + period economic cash
  + prior-cash knowledge corrections − non-earning transfers = gross P&L
```

Trace each contribution to its native binding, accepted event/allocation and
revision. Prove that the union is complete and each economic contribution is
counted once. Add independent numerical oracles; the engine recomputing its own
identity cannot prove that omitted cash or wrong prices are correct.

Separately reconcile commission unpaid balances from opening to closing through
effective determinations, reversals, payments and late corrections, preserving
each owned book and currency. A paid reversal leaves a receivable until an actual
refund. Keep incomplete fees visibly incomplete even where gross P&L is complete.
Existing economic charge Sides retain their own treatment.

Reporting-currency checks additionally prove the native/FX-forward/discount
identities and FX-only and joint-movement cases in the FX design. Native and
reporting totals remain separately inspectable. Saved reports preserve both
endpoint contexts and all translation evidence.

Qualify translation eligibility by declared value basis: current PV,
deterministic future-due nominal cash, due/overdue unpaid cash, or an unsupported
model/horizon total. A factor of one does not prove eligibility. Qualify a due
unpaid balance followed by actual payment without moving its original due date.
Under the selected FX failure boundary,
missing translation inputs preserve complete native results while making the
requested reporting-currency total unavailable; partial converted rows cannot
be presented as a complete result. Numerical qualification must include many
distinct fixing denominators, stable allocation boundaries across partitions,
signed ties and corrections under the selected leaf-rounding policy.

Repeat runs with identical pinned inputs must match exactly. Restore/restart,
current authorization revocation, idempotent commands and original-versus-restated
reads must preserve the expected results or structured refusals. A missing saved
input must not trigger recalculation using current data.

## Population coverage and execution

The eventual qualification artifact lists every requested date/scope/currency,
event family, value/cash owner, completion state and refusal. Its denominators
include unsupported and unprocessed cases. Report complete, incomplete, refused
and not-run separately, with actual reasons. A successful small selection cannot
stand for a whole book.

Separate actual economic reconciliation from optional Greek explanation. Large
accounting runs should reuse retained worker admission and immutable inputs;
removing a 16-factor guard without qualifying work and resource limits is not a
solution. Aggregate only disjoint complete ownership/cash partitions under the
same policies and exact endpoint inputs. Independent Greek explanations need not
add: the existing scope-wide price-step selection can differ between partitions.

Measure unique contracts, factors, scenarios, evaluated work, elapsed time and
memory under a named environment. Retain complete partial-failure status and
deterministic recovery. Do not infer scalability from the number of seeded trades.

## Implementation sequence

1. Freeze the population inventory and replay contexts; add meaningful failing
   native acceptance checks for each gap before changing behavior.
2. Extend endpoint knowledge selection and connect cash futures' existing native
   remaining-PV and actual-cash projections to general P&L.
3. Qualify lapse/exercise/assignment and generated futures, then supported
   physical successors; integrate swap and other product accounting by their
   explicit contracts. Preserve refusals until each has independent evidence.
4. Add the commission balance reconciliation and complete native-currency matrix.
5. Implement FX curves and reporting P&L under the separately selected scope.
   Reuse the other Greeks work's versioned index shock metadata.
6. Run the complete dated population through bounded retained work, adjudicate
   every gap and obtain independent adversarial review before publication.

The first deliverable is a trustworthy coverage/result inventory, followed by
native and translated economic reconciliation. Full attribution, bookable FX
hedges and accounting journals retain their own acceptance gates.

## Verified component baseline

On 2026-11-30 the managed check project built without warnings or errors and the
following focused check groups passed: `--trading-pnl`, `--pnl-attribution`,
`--execution-commissions`, `--futures-margin`, `--futures-margin-value`,
`--option-lifecycle-projection`, `--physical-futures-value`, `--physical-option`,
`--cash-option-model`, `--swap-lifecycle-projection`,
`--physical-lifecycle-projection` and `--accounting-owners`.

The rates check project also built without warnings or errors; its full suite
reported 88 rate convention checks passed, including currency isolation,
negative rates, exact-instant cash, retained discount evidence, curve coverage
and scenario-specific lookup behavior.

These checks qualify their bounded arithmetic/projection contracts, including
intentional unsupported-policy refusals. They do not qualify the public P&L
operation over accepted native lifecycle events, the full seeded population,
production, independent endpoint cutoff ingress or proposed FX behavior. No
database integration or production replay was performed for this planning pass.

## Local implementation checks, 2026-11-30

Subsequent implementation checks on the local branch:

- Native regional-close and recorded-cash suites passed using owned disposable,
  unmodified PostgreSQL 19. They include original/replacement close selection,
  independent endpoint cutoffs, explicit restatement, interval cash, retained
  save/restart results and current-reference authorization refusal.
- All 51 P&L browser checks passed, including distinct original cutoffs,
  repeated-time offset invalidation and retained result presentation.
- FX numerical/calendar checks passed: exact parity, deferred spot,
  signed half-even ties, bounded aggregation, publication/settlement holiday
  differences, the end of calendar coverage and the 168-hour ceiling.
- Managed FX curve/reporting/cash checks cover full-bundle curve-only revisions,
  prior FX-only and combined native/FX cash corrections, independent gross/fee
  completeness, a one-year nonzero-rate cash consumer, partial payment and overdue
  due-date preservation. The full rates suite passed 93 checks, including exact
  inversion and different-spot-date triangulation. A subsequent focused regression
  also passed for later cash restatement using an unchanged earlier bundle without
  relabelling its retained cutoff. These are managed consumers, not public FX report tests.
- The native future PV and final-margin component matrix passed for long/short
  two-lot positions in USD, EUR, GBP and CAD under original and restated cutoffs.
  Independently expected native movement is 8 per long position; 1.1 reporting
  FX gives 8.8, and unpaid→partial→full payment adds no P&L with frozen inputs.
- Existing option lifecycle component cases passed in USD, EUR, GBP and CAD:
  exercise, abandonment, generated futures, explicit physical continuation,
  accepted historical events and unsupported-style refusals. This does not
  establish actual cross-close option/successor integration in public P&L.

Not run or implemented: a complete seeded-population replay, FX persistence and
authorized public reporting, general-report native futures/exercise/swap
continuation, separate unpaid/paid fee bridges, large-scope accounting independent
of optional Greek explanation, or production qualification. No production was
used for these checks. Per-currency synthetic checks do not prove coverage of
every index, unit or convention in a populated installation.
