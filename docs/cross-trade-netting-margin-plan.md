# Cross trade netting and cross margining implementation plan

Status: proposed, 2026-11-30. Implements the
[design](cross-trade-netting-margin-design.md) in separate bilateral and cleared
phases. This plan adds no runtime capability and selects no live financial terms.

The intended front-to-back scope includes recognized margin methodologies through
[qualified adapters](cross-trade-netting-margin-design.md#margin-methodology-adapters).
Native futures VM exists; SPAN, SPAN 2 (SPAN2), ICE IRM methods, SIMM, operational
IM/collateral and broker/clearing statement reconciliation remain unimplemented.
They are planned scope, not supplied by the synthetic scenario assessment.

## Delivery sequence

```mermaid
flowchart TD
    A[Policy contracts and independent examples] --> B[Agreement membership and cross trade swap netting]
    B --> C[Settlement workflow and reporting qualification]
    C --> D[Bilateral exposure and internal margin assessments]
    D --> E[Calls and cash collateral]
    E --> F[Cleared account assessments and statement reconciliation]
    F --> G[Qualified official methods and additional products]
```

Payment netting can ship independently after C. Bilateral assessment is useful
after D but does not claim operational collateral management until E. Cleared
internal estimates and statement reconciliation at F are separate from official
method reproduction at G. No step silently enables the next capability.

## Phase A Resolve the executable contracts

Record the selected first payment scope, same-due rule, agreement eligibility
assessment, amendment behavior, exact currency and explicit allocations.
For bilateral margin, select exposure measure, VM versus IM separation,
directional thresholds, MTA equality/order, rounding, call clocks, pending-call
behavior, collateral return and interest terms. For cleared accounts, select the
first account/program, supported product set and requirement source.

Deliver a finite synthetic scenario profile and the hand-calculated examples in
the design. Keep all live contractual and regulatory method choices unresolved
until supplied; do not seed an executable default agreement or margin model.
Record accepted decisions in `docs/decisions.md` before their implementation.

Gate: each proposed behavior has typed inputs, refusal cases and an independent
expected result. Internal stress assessment is explicitly distinguished from
contractual/official margin. The affected product adapters and source policies are
enumerated; unrelated future tables are excluded.

## Phase B Agreement membership and atomic payment netting

Implement a vertical slice for two existing financial swap trades.

1. Write failing managed checks for cross-trade eligibility, exact signed
   allocations, native rounding and the design's full/partial/zero examples.
2. Add small managed agreement and netting contracts beside
   `src/OpenEtrm.MarketData/Trading/SwapNetSettlement.cs`. Extract shared allocation
   arithmetic only after equivalence checks; preserve the original policy.
3. Add immutable agreement versions, typed trade/binding memberships, settlement
   headers and swap application relations in new migrations. Use exact native
   FKs, sealed accepted membership and explicit expected heads.
4. Extend native swap outstanding-balance reads and all existing payment/netting/
   reversal writers to participate in one serialization contract. Do not create
   a second writable gross balance.
5. Add managed API preview/record/reverse/amend-applications/status operations next to
   `SwapNetSettlement.cs`, `SwapNetLifecycleActions.cs` and
   `SettlementCommandReplay.cs`, retaining the existing operation/review pattern.

Native tests race two group payments, group versus old single-trade payment,
reversal versus payment, agreement withdrawal and member addition against review.
They exercise all-or-nothing rollback, request replay, same-fact acknowledgment,
late corrections and populated-upgrade preservation of existing cash/PV. Repair
allocations under the same observed payment identity; verify one +50 header
survives a -300/+350 to -200/+250 application amendment. Race amendment against
payment reversal and old-request replay; neither may restore an obsolete head.
Refuse a reversal before its original payment and a late payment preceding later
accepted balance activity; test equal-instant causal ordering independently.

Gate: no interleaving overapplies an obligation; one observed payment has one
financial effect; historical reads cannot see later membership or allocations.
Old single-trade behavior remains numerically and temporally identical.

## Phase C Settlement UI and economic reporting

Add agreement/membership authoring and group settlement review to the existing
shared lifecycle UI contracts. Keep allocation arithmetic, eligibility and totals
in the backend. Add source links, stale-review refusal, unknown-outcome recovery,
partial and zero settlement, exact reversal and historical read-only views.

Extend native valuation/read adapters so each trade sees its own applications.
Show one external cash header in aggregate reporting and signed application
attribution per trade/book. Reconcile remaining-value changes and cash with no
new trading P&L from netting. Do not relabel gross application amounts as separate
bank transfers.

Gate: managed, disposable native/HTTP and actual browser tests exercise two books,
one currency, rounding, partial/zero settlements and reversals. Revoking one
member's access prevents complete group disclosure or mutation without leaking
its identity. Screens show unsupported/missing scope rather than partial success.

Release boundary: cross-trade swap payment netting only. Gas bills and crude
documents retain their existing scope; counterparty invoicing is still separate.

## Phase D Bilateral margin assessments

Implement margin agreements and explicit margin-set membership with financial
swaps as the initial consumer. Keep these separate from payment elections.

Build a managed assessment service that resolves a complete native position
manifest and calls existing Instrument/Side PV under common immutable scenarios.
Retain base/scenario results, policy versions, eligible offset groups, source
certificates and signed scenario contributions. Use the selected remaining-value
measure with explicit cash coverage; do not mix execution P&L and margin basis.

Deliver current exposure, the synthetic VM target and internal IM scan with
standalone comparison. Retain assessments through existing job/result mechanisms
when their size warrants asynchronous work. Add only the domain-owned relational
assessment/membership evidence needed for replay; no generic context storage or
parallel event framework.

Tests cover the 180-to-20 permitted offset, prohibited grouping, co-directional
losses, asymmetric +120/-30 P&L with posted 30/received 120, scenarios shared
across every position, duplicate cash coverage, unsupported
members, nonlinear repricing and input-order/worker-count determinism. Replay
must preserve accepted sources despite later closes, prices or memberships.

Gate: complete assessment with independent numerical results; missing inputs or
permissions refuse the whole selected set. Reports say internal estimate and
state the method and horizon. No call or collateral movement is created by Run.

## Phase E Calls and cash collateral

Add explicit call issue/supersede/dispute/cancel-remainder operations, cash
collateral accounts, observed movements, call applications and returns. Version
the proposed blocking rule for nonterminal calls and retain partial applications
across supersession. Imported or manually observed excess cash remains unapplied.

Use existing cash primitives where their ownership and economic contract match.
Do not book a collateral deposit as a derivative settlement. Implement a concrete
return/interest Side only when the selected live profile requires that valuation;
otherwise label the workflow as balances/assessments and withhold full collateral
PV and accounting claims.

Tests cover VM 110, return 40, MTA boundaries, independent posted/received IM,
partial/disputed calls, duplicate fresh-ID facts, overapplication, actual excess
cash, call supersession, simultaneous returns and no collateral reuse. Verify
that recording collateral leaves the underlying derivative receivable unchanged.
Add a held-40 to posted-60 transition with separate return/post applications and
outbound cash 100. Race call issue/supersession against new collateral transfers,
changed assessments and competing calls; changed heads must reject the review.

Gate: every component reconciles requirement, settled eligible collateral,
unsettled calls and unapplied cash without double counting. Every live adopted
profile has selected interest/return terms and qualified behavior. Browser and
native permission/recovery gates pass. External messaging and bank dispatch are
outside this phase.

## Phase F Cleared accounts and reconciliation

Add exact clearing-account/program versions and dated explicit position
memberships. Use supported futures with native margin state and qualified
premium-paid futures options as the first product set. Account ownership,
intermediary, clearing organization and segregation class have distinct FKs.

Reuse the assessment service with explicit account offset groups. Retain external
requirement statements by account, component, source revision and as-of coordinate.
Reconcile position coverage, currency, valuation time and component before
comparing numbers. A mismatch remains unresolved; it cannot silently substitute
an internal estimate for a statement or vice versa.

For account VM cash netting, add a typed adapter for existing owned
`TimedCashPayment` memberships and their current paid-state writers. Extend the
shared serialization contract and repeat old/new writer races before enabling it.
An IM eligibility election alone does not authorize account cash netting.

Gate: missing account eligibility, unsupported option styles, mixed segregation
classes and mismatched statement coverage refuse by name. Existing futures
settled basis, correction chains, final margin, surviving cash and ordinary risk
remain unchanged. A corrected statement retains its predecessor and earlier
knowledge views. No official model equivalence is claimed.

## Phase G Qualified methods and later consumers

Choose one actual bilateral or clearing method and obtain authorized parameter
inputs and independent reference portfolios/results. Implement only the chosen
method, including its horizon, offset restrictions, floors/add-ons and fallback
refusals. Pin method and parameter releases and distinguish intermediary add-ons
from clearing requirements. Activation requires numerical parity/tolerances,
historical replay, operational reconciliation and current data entitlements.

Choose the method-specific integration deliberately: licensed API/SDK or an
authorized local implementation, with the applicable conformance and distribution
rights. Legacy SPAN, SPAN 2, ICE IRM methods, SIMM and standardized schedules
require different input contracts and eligible scopes. Do not implement all
methods or a runtime plugin framework before a named consumer is qualified.
Retain external what-if calculations separately from actual clearing statements
and customer calls; neither is an automatic instruction to move collateral.
Test product/method transitions, initial/maintenance and intermediary add-on
components where applicable, missing entitlements/parameters and prohibited
offsets. Broader FX, collateral and financial-posting work is separately gated.

Extend payment netting to gas and crude only after their native obligation,
document, direction, rounding, correction and amendment contracts pass independent
examples. Counterparty bills need their own typed agreement scope election and
must not create duplicate payables. Cross-currency netting needs explicit FX
fixing/source, conversion time, rounding and settlement instructions first.

Other separate future contracts: securities collateral, collateral interest,
cross-account/cross-clearing programs, allocated IM/capital charges, automatic
call dispatch, payment routing, regulatory reports and default close-out netting.
Do not create tables or placeholder executable controls for these in earlier phases.

## Verification and release discipline

Use TDD for each behavior: independently specified failing check, smallest
implementation, then refactor with checks green. Use existing managed check
projects, disposable unmodified PostgreSQL checks and browser fixtures. Keep
synthetic examples and operational run artifacts separate from public source.

Each slice must test effective/knowledge-time boundaries, current authorization
before and after waits, hidden-member handling, cancellation/lease loss, stale
previews, source replacement, retries and uncertain commits. Test existing writer
paths as well as new ones. Use existing transaction/publication infrastructure;
do not infer commit visibility from a wall-clock timestamp.

Qualify new migrations against fresh and populated disposable databases. Preserve
historical records without automatic enrollment, default grants or data resets.
Application/schema capability checks prevent old writers from running against
incompatible balance semantics. Once new allocations exist, rollback must keep
readers that understand them; disabling new writes is safer than ignoring or
deleting new financial history. Deployment remains a separately authorized action.

Obtain independent adversarial review of numerical, temporal, authority, scenario
reuse and release boundaries, resolve findings, and run relevant checks plus the
repository's required release matrix before publication. Record actual results
and remaining limitations in the existing verification documentation.

For performance qualification, vary positions, unique contracts, obligations,
offset groups, scenarios, retained cash histories and concurrent writers. Report
evaluated PV work, source-read counts, peak memory, environment and wall time.
Prove bounded paging, deterministic reductions and complete-scope admission;
there is no throughput claim or numerical size limit until measured.

## Completion criteria

Cross-trade netting is complete for a declared profile when one retained payment
or zero discharge correctly reduces several native obligations, survives
corrections/reversals/retries and preserves every trade's economic bridge.

Bilateral margin is complete for a declared profile when exposure, requirement,
calls and collateral reconcile under explicit agreement terms without settling
the underlying trades or mixing IM directions. Cleared support is complete for
its declared program only when account eligibility, chosen method or stated
requirement, native VM cash and reconciliation are independently qualified.
Internal assessment alone does not satisfy official margin calculation.
