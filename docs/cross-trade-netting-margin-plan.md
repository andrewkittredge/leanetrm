# Cross trade netting and cross margining implementation plan

Status: the bounded [cross-trade swap payment-netting workflow](cross-trade-swap-netting.md)
is implemented under D501. Bilateral and cleared cross-margining remain
separate planned deliveries. This plan tracks delivery of the
[design](cross-trade-netting-margin-design.md); local checks do not authorize
publication or production deployment.

| Phase | Current status |
| --- | --- |
| A — Executable contracts | Payment-netting policy selected; bilateral, collateral and clearing terms remain proposed. |
| B — Cross-trade swap payment ledger | Implemented: exact agreements, native allocations, repairs, reversals and idempotent receipts. |
| C — Settlement workspace | Implemented: shared-table inspection, agreement authoring, review/record/status and existing trade-ledger attribution. Broader reporting and release qualification remain work. |
| D — Bilateral assessments | Planned. No margin-set calculation or internal IM assessment is installed. |
| E — Calls and cash collateral | Planned. No call/transfer/collateral workflow is installed. |
| F — Cleared accounts | Partial/planned: managed clearing-statement connector and reconciler merged in PR #468 under D519 ([exchange connectors](exchange-connectors.md)); persisted clearing-statement intake and reconciliation (`Markets → Exchange intake`, local synthetic CME SPAN 2 / ICE IRM 2 proxy mode gated off in hosted mode) pending in PR #471 under D527; live internal-book clearing reconciliation, clearing accounts and calls remain planned. |
| G — Qualified methods and extensions | Planned for live official conformance; managed adapter interfaces, centralized `MarginAssessment` facade, native `RiskEngine` futures PV scenario scan (`NativeScenarioScanMarginAdapter` / `tools/OpenEtrm.ExchangeDemo`), clean-room local SPAN/schedule/SIMM evaluators and CME SPAN 2 / ICE IRM 1–2 / SIMM proxy clients with synthetic loopback proxies merged in PR #468 under D519 ([margin adapters](margin-adapters.md)). |

The intended front-to-back scope includes recognized margin methodologies through
[qualified adapters](cross-trade-netting-margin-design.md#margin-methodology-adapters).
Native futures VM exists, and D519 adds the managed adapter interfaces, clean-room
local evaluators and synthetic loopback proxies. Persisted operational IM/collateral,
margin calls, UI workflows and certified official SPAN, SPAN 2, ICE IRM or ISDA SIMM
conformance remain planned scope.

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

Payment netting has an independent release boundary after its C qualification.
Bilateral assessment at D will not imply operational collateral management before
E. Cleared estimates and statement reconciliation at F will remain distinct from
official method reproduction at G. No step silently enables the next capability.

## Phase A Executable contracts — payment policy selected

D501 selects `explicit_cross_trade_swap_net_v1`: explicit agreement membership,
one exact party pair, identical currency revision and due instant, signed gross
allocations, native rounding, full/partial/zero settlement and forward-only
corrections. The [implemented contract](cross-trade-swap-netting.md) is authoritative
for the current numerical and temporal bounds.

Before implementing bilateral margin, select its exposure measure, directional
VM/IM terms, thresholds, minimum transfer amount equality/order, rounding, call
clocks, pending-call behavior and collateral return/interest treatment. Cleared
work needs its own account/program, supported products and requirement source.
The finite synthetic examples in the design remain proposed acceptance cases;
no executable margin model or live agreement is seeded.

Gate for each later consumer: typed terms, refusal cases and independent expected
results; record accepted choices in `docs/decisions.md` before implementation.
Internal stress assessment must be identified separately from official margin.

## Phase B Atomic swap payment netting — implemented

The vertical slice now includes:

- `CrossTradeSwapNetting` beside the retained same-trade `SwapNetSettlement` policy.
- Migrations 0451/0452 with exact agreement/trade memberships, one observed payment
  identity, immutable application revisions and native per-trade attributions.
- Shared serialization and sequence fences with existing determination, payment,
  netting and reversal writers; group attributions cannot be reversed individually.
- `CrossTradeNettingStore` and `/api/swaps/netting/read`, `/preview`, `/record` and
  `/status`. Agreement, new payment, repair and reversal use explicit operation
  kinds through the same review/record contract.
- Original request replay, same-fact acknowledgment, knowledge-time history and
  original authority/source/deadline checks through commit.

Managed and disposable native checks exercise independent full/partial/zero cash
examples, allocation conservation, repairs, reversals, historical reads, expiry,
revoked retries, writer concurrency and guarded migrations. Existing trade ledgers
remain the balance owners. Earlier source records are not rewritten or enrolled
by migration. No additional cash family is enabled by this implementation.

## Phase C Settlement workspace — implemented

**Lifecycle → Cross-trade netting** uses shared searchable, sortable grids for
agreements, obligations and settlement history, with 25-row pages for larger
lists. Selection opens exact details; a selected payment has its own filterable
allocation-history grid. Keyboard navigation, column filters and exact UTC date
sorting reuse shared controls. Filters/layouts survive form navigation and stay
scoped to the displayed actor, context, agreement and, for history, payment.

Agreement setup, explicit allocation entry, backend before/change/after review,
recording, allocation repair, group reversal and unknown-outcome recovery are
implemented. Unsaved drafts block agreement navigation. Historical views permit
inspection but disable writes; all monetary arithmetic remains in the backend.

Each trade's existing settlement reader consumes its own signed attribution.
The workspace shows the observed external payment once and its application
history separately. Repair changes applications with zero external cash effect;
reversal restores their current state. These attributions are not additional
bank transfers or new trading P&L.

The focused frontend build/checks and a separate live synthetic preview verified
the workflow. See [verification](cross-trade-swap-netting.md#verification) for the
reproducible checks and the limits of that evidence. The full publication/release
matrix, larger workload measurements, general treasury reporting and production
qualification remain separate work; a local UI pass does not complete those gates.

Release boundary: cross-trade swap payment netting only. Gas bills and crude
documents retain their existing scope; counterparty invoicing remains separate.

## Phase D Bilateral margin assessments — planned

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

## Phase E Calls and cash collateral — planned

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

## Phase F Cleared accounts and reconciliation — planned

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

## Phase G Qualified methods and later consumers — planned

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
