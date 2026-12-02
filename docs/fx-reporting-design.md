# FX curves and reporting-currency P&L

Status: selected design, 2026-11-30; implementation in progress, not deployed.
[D508](decisions.md#d508--initial-fx-development-scope) records the selected scope:
FX curves and reporting P&L first, explicit synthetic zero basis, gross P&L with
commissions separate, and bookable hedges/basis calibration later. The contracts
below are selected in
[D510](decisions.md#d510--fx-first-delivery-contracts).
Independent endpoint cutoffs are native P&L work under
[D509](decisions.md#d509--original-and-restated-native-pnl-contexts).

Implemented on the local branch: managed same-anchor FX curves, scheduled
fixing selection, exact-date settlement, explicit direct/inverse/two-leg paths,
reporting P&L over complete native points and recorded dated-cash conversion.
Quotes retain immutable factors and full bundle evidence; later report cutoffs
do not replace the bundle's own input contexts. Native P&L API/UI endpoint
knowledge selection is also implemented. FX definitions/bundles are not yet
persisted or available through public P&L ingress. Fee balance bridges,
population replay and FX scenario/risk integration remain open.
The authorized ingress adapter must also prove the selected close or scheduled
cash release, plus visibility of calendar/profile versions at the cutoff.
Constructing a prepared rate with a cash/endpoint purpose does not establish
those authorization and publication facts by itself.

## Value basis and first consumers

Translation must consume a declared measure, valuation instant and funding
context. A factor of one does not identify the measure: genuine PV can have a
unit factor under a selected zero-rate policy.

| Native result | Selected treatment |
| --- | --- |
| Remaining PV at valuation instant t | Convert with valuation-effective X(t), retaining the native PV and its contract |
| Deterministic nominal cash N payable at exact T > t | Report forward-converted future cash N × F(t,T), clearly labelled with T; PV is N × F(t,T) × D_Q(t,T) under an explicitly selected compatible funding context |
| Due or overdue unpaid cash, T <= t | Reuse the native due/unpaid valuation policy and convert its current remaining PV with X(t); the existing nominal policy gives N × X(t) |
| Generic undiscounted model value, stochastic payoff aggregate, execution P&L or horizon value | No automatic conversion into remaining PV; translated P&L is unavailable until that measure has a qualified conversion contract |

An undiscounted swap, LNG value, option model or lifecycle projection cannot be
made eligible by guessing a cash date. In particular, multiplying a stochastic
foreign payoff estimate by a forward is not a general cross-currency model.
Native diagnostic values remain available under their original meanings.

The managed dated-cash consumer reads **existing recorded currency-cash
memberships**: premiums, determined commissions and finalized settlement
obligations. It displays owned remaining nominal cash and its forward-converted
amount at each future due date, with optional explicitly selected PV. Due unpaid
amounts retain their original due dates and native remaining-value policy; do not
construct a backward forward, move the due date or treat due as paid. Actual paid
amounts are excluded. It consumes the existing Instrument/Side current PV,
preserves native ownership/quantity, and checks numerical funding compatibility
with its selected currency curve. Fully paid cash requires no FX input.
Commissions remain outside gross P&L. This is the executable component consumer
of longer-dated forwards; its database/report adapter remains open.
Future cash from different dates is not summed and labelled present value.

Existing currency-specific rates and Side cash schedules supply the calculation.
The converted reporting projection never changes native economic terms or
discounting. Forward/PV equality requires matching funding conventions.

## Fixing and curve bundle

Select `fx_same_anchor_bundle_v1`. A bundle contains the ordered exact pair
B/Q (rate in Q per B), mid spot S, source trade date, spot value date s,
**one valuation-effective anchor a**, and exact base/quote discount definitions
and their input receipts. Spot belongs to a; both curves are evaluated at a,
with all underlying observations eligible at or before a. Curve definitions
retain their own day count, compounding, interpolation and numerical policies.

The profile explicitly names the source and regional close session that produces
these complete bundles, including its release schedule and clock. First delivery
seeds a spot observation and both currency curve contexts at every supported
bundle anchor. A raw external fixing is incomplete; neither “latest close” nor
a different session supplies its curves. Older curve valuations require a future
explicit rebasing contract, not automatic reuse. Older pillar observations can
still be valid inputs to a curve explicitly evaluated at a.

Keep observation/valuation anchor a, original source publication p, platform
knowledge time and conversion instant u distinct. For cash require
`a <= p <= u`; all selected revisions must be visible at the report's cutoff.
A correction can revise evidence for the original anchor, not introduce market
observations after it into frozen carry.

## Fixing selection and carry

Select `fx_scheduled_final_mid_v1`: endpoint valuation consumes the exact
bundle retained by its selected close. Cash consumes the latest **scheduled**
bundle whose release was due by payment time u; its original publication must
also be at or before u, with a final revision visible at the selected cutoff.
A missing expected bundle cannot be skipped in favour of an older one.
Corrections resolve under the knowledge cutoff without replacing source dates.

For a 10:00 payment whose named profile publishes daily at 16:05, use the prior
scheduled 16:00-anchor/16:05-release bundle and its two curves. For a 16:10
payment, that day's bundle is required. An unavailable expected bundle makes the
translation unavailable. The cash profile is explicitly selected, not inferred
from either endpoint's region.

Select `fx_scheduled_gap_frozen_curves_v1`: carry only through a gap allowed
by that publication schedule, up to **168 elapsed hours from a**. The proposed
synthetic fixture includes a longest five-day publication gap; two extra days
provide a protective age ceiling, never permission to skip a due release.
Publication and settlement calendars remain separate. A longer closure requires
another explicit policy version.

Every translation after a, including same-day cash after publication, consumes
the bundle's spot and both curves covering u and s. This cost is intentional:
using raw S as immediate cash would mix spot-value-date money with endpoint PV.
Carried values are derived and retain age, reason and original receipts. Close
capture must explicitly retain any carry; report reads cannot repair missing
close inputs. Actual payment dates are never shifted by FX calendars.

## Forward and immediate conversion

For positive discount factors from the bundle at a:

```text
F(a,T) = S(a,s) × [D_B(a,T)/D_B(a,s)] / [D_Q(a,T)/D_Q(a,s)]
X(a)   = S(a,s) × D_Q(a,s)/D_B(a,s)
X_carried(u) = F(a,u)
X(a) × D_B(a,T) = F(a,T) × D_Q(a,T)
```

A current bundle has a=t. The same retained factors supply every route; dates
outside either curve's coverage are unavailable. Zero-basis covered interest
parity is a selected synthetic construction, not a prediction of future spot;
[the BIS describes the parity and basis distinction](https://www.bis.org/publications/cip-fx-swaps-cross-currency-swaps-and-factors-move-basis).
Nonzero basis and observed-forward calibration remain later consumers.

## Settlement calendars and exact currencies

Select pair-specific, versioned source trade-date/value-date rules:
EUR/USD and GBP/USD T+2; USD/CAD T+1. Their settlement-centre calendars are
respectively TARGET/New York, London/New York and Toronto/New York.
These synthetic profiles require qualification; they are not universal market rules.
Each additional populated currency needs its own supported profile.

The initial synthetic T+2 profiles require two eligible foreign-currency days
after trade date, excluding weekends; the final date must also be USD eligible.
The CAD profile requires one CAD-eligible day and a USD-eligible final date.
Thus an intervening USD-only holiday can differ from a holiday on the value
date. Source trade dates are explicit; source day-roll/cutoff rules, DST,
calendar versions and coverage are validated. The first source-date rule uses
the captured source clock's local anchor date with no next-day roll, and an
explicit settlement clock/time resolves the exact spot instant. An unrelated
trade date or a shifted time on the right value date is refused. Production calendars need separate
qualification. First delivery queries exact maturities; it does not generate
standard tenors or adjust existing contractual cash dates.

Use an explicitly selected direct, inverse or triangulated path. Normalize legs
with different spot dates to a common value date before multiplication.
No cross-reference-revision currency mapping exists: refuse it in first delivery,
even when codes match. Same-exact-currency conversion is one. A pair definition
contains two exact currency references; any permitted reference revisions are
explicit in that definition, never matched by code.

## Numerical policy

Select `fx_reporting_leaf_half_even_18_v1`:

- Consume discount factors from their retained rate policy, currently
  `rate_curve_lattice30_to_even_18_v1`; they have already rounded to 18 places.
  Keep X and F as reduced exact ratios of those factors. Do not round the FX rate
  for display and then reuse it in calculation.
- Apply native signed quantity once. Translate each full owned holding/binding
  or cash allocation, then round that monetary leaf **once to 18 decimal places,
  ties to even**. Retain native exact amounts and exact leaf calculation evidence.
  A requested PV uses the unrounded future conversion, not a rounded nominal row.
- Aggregate the resulting scaled integers exactly; never round worker subtotals.
  Stable native leaf identities must be identical across partitions. A correction
  subtracts separately rounded original/revised leaves, not a separately rounded
  correction amount. Display/currency-minor-unit rounding does not feed results.
- Limit reduced per-operation rational numerators/denominators to 4096 bits,
  cancelling before multiplication. Two bounded operands need at most 8192-bit
  product/denominator scratch and 8193-bit addition scratch; reduce and check the
  result after each operation. Check before multiplying a leaf by 10^18 for
  quantization. Admit each aggregate only if the sum of absolute scaled leaf
  values fits 4096 bits; this bounds all intermediate totals independently of
  ordering or partitioning, even when positive and negative leaves cancel.
  The implemented P&L consumer retains original converted leaves through final
  aggregation; its API does not accept worker subtotals as replacement leaves.
- Range failure makes the affected reporting aggregate unavailable, not rounded
  more coarsely. Native results are unaffected. No unbounded portfolio-wide sum
  of rational values or rational rounding errors is required.

The translation quantization bound is 0.5 × 10^-18 per rounding operation,
counting both endpoint/version evaluations; a matched difference can contribute
10^-18. This does not bound the rate engine's own approximation error.
Fee bridges retain independently computed local event/subinterval quantization
adjustments, summed as integers. Lifecycle conservation checks also distinguish
bounded leaf-quantization differences from economic movement when an event
splits or merges holdings. Compute such explanations locally without changing
the gross-P&L identity; neither bridge may use an unexplained residual or rebuild
an unbounded exact aggregate merely to calculate roundoff.

## Completeness and failure boundary

Run native accounting and reporting conversion as distinct result sections.
If native accounting is complete but any required FX/basis/date input is missing,
retain native totals, list affected holdings/allocations, and mark the **requested
reporting-currency total unavailable**. Available converted rows are explicitly
partial; do not display their subtotal as the full result. A new source/target
currency combination is a coverage gap, not zero.

Missing FX for one source currency need not hide other native currency totals.
Commission payment translation has its own completeness status: missing fee FX
does not suppress otherwise complete gross reporting P&L.
Native accounting failures keep their existing refusal behavior. Authorization,
malformed context and integrity failures do not produce financial partial results.
Unavailable optional Greeks affect explanation only, not a complete actual P&L.

## P&L, revisions and fees

Use original endpoint PVs and event-effective cash conversions:

```text
gross P&L = closing value - opening value + period economic cash
          + prior-cash knowledge adjustments - non-earning transfers
```

Keep native allocation revision/amount/knowledge time separate from FX bundle
revisions. Do not feed translated copies into native `AccountingFlow` or invent
payment revisions when historical FX changes. An unchanged EUR +100 receipt
corrected from 1.10 to 1.12 USD/EUR has native adjustment zero and reporting
prior-cash adjustment USD +2.

An as-known report retains opening FX under opening knowledge; a later correction
of that opening quote does not rewrite it or become a cash adjustment. A restated
run recomputes both endpoints under its later cutoff. Historical cash corrections
appear separately because the native accounting contract compares accumulated
cash facts across cutoffs. This asymmetry is intentional.

Commission balances remain nominal and separate. Native signed unpaid U=A-P,
where A is recognized determinations/reversals and P is payments. For the fee
balance bridge, recompute opening unpaid/FX under closing knowledge, state the
difference as a prior-knowledge adjustment, then add translated period fee facts,
subtract payments and add independently calculated FX movement on outstanding
balances between events, plus explicit quantization adjustments.
This restated-opening bridge explains a balance; it is not the gross-P&L identity.
Prior corrections must not also be added a second time as event flows.

Paid trade cash stops carrying trade FX exposure; subsequent bank-balance FX
requires its own owner/consumer. Contractual fee Sides retain their economics:
D496 separates commissions, not every charge named a fee.

## Risk and pending integration

Native Instrument/Side PV remains authoritative. Shared managed reporting
valuation adds declared conversion dependencies and revalues through the same
base/up/down scenario boundary. Risk must not multiply completed native risk by
base FX or infer exposure from nominal amounts.

With EUR/GBP derived through USD, primitive exposure is on EUR/USD and GBP/USD.
A cross-pair display can group those contributions but must not invent a third
independent factor. Quote direction is part of factor identity: a relative shock
to EUR/USD is not the same relative shock to its reciprocal.

Index default shocks/Greek improvements are **pending in separate work**, not a
dependency already implemented here. Until integrated, requests retain their
explicit existing bump policies. Conversion factor identity, units, defaults and
overrides must remain versioned with each run.

## Independent acceptance examples

All values below are synthetic. Numeric cases use explicitly supplied factors;
calendar cases are independent of real holiday schedules.

| Case | Inputs and expected result |
| --- | --- |
| Same-day parity and dated cash | S=1.10, EUR DF=.98, USD DF=.95: F=539/475. EUR 100 due at T becomes USD 2156/19 future cash, rounded once if reported; USD PV is 107.80. Future cash and PV cannot share a measure label |
| Deferred spot | Spot-date EUR/USD factors .99/.98, T factors .90/.80, S=1.10: F=1.225, X=49/45; EUR 100 due at T has USD PV 98 |
| Published-then-carried cash | a=2026-11-20 16:00Z, p=16:05Z, u=2026-11-22 12:00Z, s=2026-11-24 00:00Z; S=1.10; base D(u)/D(s)=.999/.998, quote=.997/.996. X_carried=2736261/2487515; EUR +100 translates to USD 109.999778895805653433 after the selected leaf rounding |
| Value-basis refusal | A true PV with unit discount remains eligible; an undated undiscounted option/model total is unavailable, not assigned an inferred T |
| Overdue cash and actual payment | EUR +100 due yesterday remains unpaid: at X=1.10 its current value is USD 110. Hold X fixed; payment today replaces that remaining value with USD +110 economic cash, giving zero gross P&L. No backward forward, shifted due date or inferred payment |
| Market/FX | EUR PV 100 unchanged, X 1.10→1.20: USD P&L 10. EUR PV 100→105 instead: USD 16, including the .50 interaction |
| Fees | EUR unpaid -100 at X=1.10; pay -40 at 1.15; close at 1.20: USD opening -110, payment -46, FX movement -8, closing -72. Correct payment to -45 in a later view: payment -51.75, FX movement -7.75, closing -66 |
| Missing input | Missing Friday bundle prevents Sunday conversion despite a valid Thursday bundle. Native totals survive; requested translated total is unavailable with affected identities |
| Age | Scheduled-gap inputs admit exactly 168 elapsed hours, reject one instant beyond, and never skip an expected release |
| Synthetic USD-only holiday | Trade Fri 2026-11-20; weekends closed, Mon 23 USD closed only: EUR/USD spot Tue 24. Instead close USD Tue 24 only: spot Wed 25 |
| Synthetic local holiday/T+1 | Same trade, EUR closed Mon 23: EUR/USD spot Wed 25. With no weekday closures USD/CAD spot Mon 23; with USD Mon closed, Tue 24 |
| Numerical population | Many distinct fixing denominators: bounded leaf evaluation and exact integer totals; reordered/partitioned rows reproduce values. Test signed ties, corrections, local fee roundoff, range bounds and operation-count error bounds |

These are acceptance cases, not evidence of executed application FX checks. The
[lifecycle qualification plan](pnl-lifecycle-qualification.md) owns population
coverage and native reconciliation. Implementation and verification status are
recorded there separately from policy selection.
