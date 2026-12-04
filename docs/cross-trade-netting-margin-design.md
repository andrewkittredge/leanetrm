# Cross trade netting and cross margining design

Status: D501 implements the bounded [cross-trade swap payment-netting phase](cross-trade-swap-netting.md)
including its shared-table workspace. Bilateral portfolio margin,
collateral/calls and cleared-account margin remain proposals, delivered in separate
phases under the [implementation plan](cross-trade-netting-margin-plan.md).
The implemented contract governs current APIs and behavior; proposed object names,
margin formulas and future acceptance cases below are not installed capabilities.

Cross-trade payment netting combines eligible obligations into a settlement with
explicit gross allocations. Portfolio margin calculates a requirement over an
explicitly eligible set of positions. Collateral records what has actually been
posted or received against that requirement. These are separate operations:
settling a payment does not adopt a margin model, and issuing a margin call does
not prove a transfer or settle the underlying trades.

## Existing implementation and reuse

| Existing contract | Reuse and boundary |
| --- | --- |
| [Cross-trade swap netting](cross-trade-swap-netting.md), `CrossTradeSwapNetting`, `CrossTradeNettingStore` | Implemented explicit agreements, one observed cash identity, native signed applications, repairs/reversals and shared-table inspection. No margin election or collateral lifecycle is implied. |
| [Swap settlement](swap-settlement.md), `SwapNetSettlement` | Exact gross determinations, partial allocations, zero discharge and reversal. Its same-trade policy stays unchanged; cross-trade eligibility is a new policy. |
| [Native futures lifecycle](lifecycle-delivery.md), `FuturesMarginTrajectory`, `FuturesMarginStore` | Official daily/final settlement, correction closure, retained basis and independent cash memberships. Futures variation margin already exists. |
| `CashPaymentInstrument`, `CashPaymentSide`, `CashPaymentStore` | Owned paid state and cash valuation. Reuse qualified cash mechanisms; do not treat collateral principal as an unconditional due cash instrument. |
| [Gas bills](gas-monthly-bills.md) and [indexed crude cash](indexed-crude-cash.md) | Documents reference native determinations; their existing scope and payment rules are preserved. Later netting adapters require their own qualification. |
| [Valuation layers](valuation-context-layers.md) and risk workers | Immutable shared scenarios, inherited Instrument/Side PV, quantity applied once, source certificates and retained results. |
| [Historical context](context.md) and D238 | Effective time, certified knowledge visibility, current authority and idempotent command outcomes. |

Older milestone text saying all futures margin is unimplemented is superseded by
the native lifecycle contract and code. Neither that lifecycle nor the existing
risk aggregation implements initial margin or clearing-account offsets.

## Scope and financial decisions

The first payment consumer is two or more financial swap trades in one catalogue,
between one exact legal-entity/counterparty pair, in one exact currency revision,
with identical due instants and compatible settlement policy versions. This gives
a concrete extension of working behavior before adding other cash families.
Cross-book membership is allowed only through an explicit agreement and complete
authority over all members. A book is a reporting owner, not a legal netting set.

The bilateral phase adds collateralized current exposure and an internal
scenario-based initial-margin assessment. The cleared phase adds explicit
clearing accounts, eligible product groups, internal estimates and reconciliation
to externally stated requirements. An internal estimate must never be presented
as an official clearing or regulatory requirement.

The payment rows below describe the selected D501 scope. Margin rows remain
proposed choices that must be resolved in versioned terms before implementation.

| Decision | Selected payment contract or proposed margin contract | Extension requiring another decision |
| --- | --- | --- |
| Payment scope | Financial swaps; one party pair, currency revision and due instant | Gas/crude/mixed cash, calendar windows, overdue grouping, FX |
| Agreement applicability | Recorded eligibility evidence and explicit exact swap trade revisions | Broader legal scope, affiliates, novations or default remedies |
| Partial payment | Explicit signed allocations; no automatic priority | Oldest-first or proportional allocation |
| Bilateral VM | Cash collateral in valuation currency; explicit collateralized exposure measure | Settlement-to-market, foreign assets, securities or interest |
| IM method | Explicit synthetic scenario scan for internal assessment only | Qualified contractual model or external methodology |
| Margin horizon | Explicit current-clock stress profile for first assessment | Economic horizon with qualified lifecycle and time evolution |
| Calls | Explicit thresholds, minimum transfer amount, rounding, due clock and pending-transfer treatment | Automatic call issuance, dispatch or bank integration |
| Cleared scope | One legal owner, intermediary, clearing organization, account class and program version | Permitted cross-account or cross-clearing arrangements |
| Allocation to books/trades | Scenario contribution explain; no allocated IM charge | A selected capital/cost allocation rule |

Explicit zero thresholds, zero haircuts or no interest are terms, not defaults.
Missing terms must return a structured error. The proposed margin profiles must
enforce account segregation and separate posted/received IM pools even if combining
them would reduce a total. Within each margin component and direction, the proposed
first profile admits a binding to exactly one active set and offset group.
Overlapping or ambiguous membership must be refused; VM and IM may deliberately
reference the same positions.

Payment netting, collateral exposure netting, and default close-out netting have
separate eligibility. This release does not terminate trades, calculate a default
close-out amount, novate obligations or determine legal enforceability.

## Ownership and proposed types

Names in this section are conceptual types, not current API identifiers. The
payment concepts are implemented through `CrossNetAgreementDetails`,
`CrossNetMember`, `CrossNetPaymentDetails` and the `settlement_data.netting_*`
relations described in the [implemented contract](cross-trade-swap-netting.md).
The broader eligibility-assessment relationships and margin types remain
proposed; add each only with its named consumer and phase. In particular, the
current payment agreement stores evidence and exact trade revisions, not a
separate legal-assessment engine or a reusable portfolio margin set.

| Object | Ownership and required relationships |
| --- | --- |
| `NettingAgreementVersion` | Exact parties, effective interval, recorded eligibility assessment, scope and payment election. References supporting evidence and its assessment version; a boolean alone is insufficient. |
| `AgreementMembership` | Stable trade/binding lineage and exact admitted revision, effective interval and agreement version. Amendment continuity is validated; matching party labels never enroll a trade. |
| `SettlementNettingSet` | Agreement plus exact currency, due instant and compatible lifecycle policy group. Its selected membership is sealed for each accepted operation. |
| `NetSettlement` | One observed cash movement or noncash discharge, with immutable gross applications to native obligations across trades. |
| `MarginAgreementVersion` | Exact bilateral parties, exposure measure, VM/IM terms, eligible collateral, valuation/call clocks and calculation policy. References permitted agreement memberships explicitly. |
| `MarginSetVersion` | Eligible bindings and offset groups under a bilateral agreement or clearing program; payment-netting membership is not inherited. |
| `MarginAssessment` | Complete membership, native valuation-state references, market source pins, scenarios, model/numerical versions and requirements. |
| `MarginCall` | Reviewed assessment, component/direction, due instant and immutable amendments, disputes and transfer applications. |
| `CollateralAccount` | Exact owner, holder/custodian, agreement, currency, component and segregation terms. Posted and received IM remain distinct. |
| `CollateralMovement` | Observed deposit, return or correction with immutable lineage, effective time and source reference. Its applications identify the account and call. |
| `ClearingAccountVersion` | Legal owner, intermediary, clearing organization, account class and explicit program enrollment. |
| `ExternalMarginStatement` | Account, component, as-of coordinate, source identity/revision, covered portfolio and stated requirement. Reconciliation never replaces an internal assessment. |

Settlement and margin sets are operational scopes, not new Instruments containing
peer trades. Prices remain in concrete Side and Instrument implementations.
Any new valued collateral return claim must be an Instrument composed of concrete
Sides with explicit return/interest terms; it cannot bypass the inherited PV
contract. A collateral balance report alone does not assert such a claim's PV.

## Cross trade payment netting

### Eligibility and calculation

The implemented read resolves native determinations and outstanding amounts under
one business time and knowledge cutoff, with native party and agreement admission.
The preview rejects incompatible selections with structured errors. A richer
catalogue of exclusion reasons and complete-set selection remains proposed. An
explicitly selected item that is ineligible causes refusal rather than silent
omission. A future all-eligible selection requires complete discovery; a page limit
cannot define its membership.

For each selected obligation, let `b_i` be its signed outstanding cash amount and
`a_i` the entered allocation. Positive amounts are receivable by us.

```text
sign(a_i) = sign(b_i), 0 < abs(a_i) <= abs(b_i)
net_cash = sum(a_i)
remaining_i = b_i - a_i
```

Retain native contractual rounding at each gross determination. Sum its rounded
amounts exactly; do not recalculate an unrounded net and round again. All operands
have the same exact currency reference. The agreement does not override a source
obligation's legal parties, finality, due instant or cash policy.

An accepted preview is neither payment nor a reservation. Recording an observed
net payment atomically records the header and all applications. A zero sum is a
noncash discharge. There is no new payable at the header: the gross obligations
remain the authoritative sources and the applications reduce their balances.

### Persistence and concurrency

Use relational headers and typed application relations with exact native foreign
keys. The initial application relation targets swap determinations. Add a distinct
cash-membership relation only when the futures consumer ships; avoid an arbitrary
`source_type/source_id` reference or duplicate obligation registry.

Extend native paid-state readers to include these applications exactly once.
Existing single-trade payment, same-trade netting and reversal writers must share
the same balance fence with cross-trade writes. A safe new writer beside unfenced
old writers is insufficient. Preserve old records and policies without rewriting
their history or manufacturing historical agreement enrollment.

Lock the agreement/set admission and participating native balance owners in a
documented canonical order. Recheck current heads, outstanding amounts, membership,
review hash and authority before commit. Concurrent membership additions must
invalidate a complete-set preview as well as changes to existing members.
All applications, publication evidence and the command outcome commit together.

Use the existing command ID/actor/payload contract for retries. Also identify an
observed payment by a typed account/source namespace, external reference and
effective instant. A fresh command recording the same fact returns that fact;
changed evidence becomes an explicit correction, never a second identical cash
entry. Changed reuse of a request ID is refused.

Correction of an erroneously recorded payment appends a reversal event and inverse
native applications once, linked to the original payment. The original header
remains intact. This does not claim that the bank sent a refund. An actual refund
needs a separate observed cash fact; a linked refund workflow remains outside the
current payment profile. Neither operation may delete history.

An allocation-only repair keeps the same observed payment identity and amount.
It appends a versioned application amendment: exact inverse applications followed
by explicit replacement applications whose signed total equals the unchanged
header. The old and new balance owners are locked together, expected application
head is checked, and eligibility/capacity is revalidated after releasing the old
applications inside the same transaction. The amendment has zero external cash
effect. Readers resolve its history at the cutoff; old request retries return
their first receipt and identify any later current application revision. They
cannot restore the old allocation. A new payment request never edits allocations.

Correction of an underlying amount leaves earlier cash intact and creates the
native adjustment obligation. New netting consumes that adjustment under its
explicit due terms. Reversing a payment with amended applications reverses the
exact current application state, with an expected head, rather than replaying
its obsolete original allocation set.

The first profile admits only forward activity on every affected owner: an
operation's effective instant must be at or after all currently known cash,
application and correction activity affecting those balances. Reversal also
requires its original payment and applications to be visible and already
effective. Equal-instant activities retain an explicit causal predecessor.
Late facts that would insert activity before a later accepted balance transition
are refused by this netting path until a complete trajectory-validation contract
exists; checking only today's available balance is insufficient. Original
effective times are never changed to make a refusal disappear.

### Valuation and reporting

Each trade's remaining value reads its own applications. At book/trade level,
show gross applied amounts as allocated settlement attribution and distinguish
them from bank cash. The portfolio counts the external cash header once. Across
books, gross signed attributions sum to the header; they are not extra cash.
Neither payment netting nor zero discharge creates trading P&L. Reverse cash and
applications together so the existing economic bridge still reconciles.

The first policy refuses early payment before the common due instant. Early
settlement would change discount effects and needs its own explicit treatment.
Cross-currency payment netting and netting across currency revisions are deferred.

## Bilateral exposure and margin

### Exposure selection

Resolve complete margin-set membership before valuation. Retain exact native
binding states, product-specific remaining-value convention, treatment of accrued
and unpaid cash, and each source certificate. Reject mixed measures, unsupported
members, missing inputs or overlapping cash coverage. No member may disappear
because it offsets another member or fails to value.

For collateralized bilateral VM, the underlying trade receivable remains
outstanding when collateral moves. For futures settlement-to-market, use the
accepted settled basis and surviving determined cash; do not add execution P&L to
settled VM again. These conventions cannot be substituted for one another.

### Synthetic VM baseline

The proposed first fixture uses one currency, cash collateral, no interest,
explicit zero haircut and independently supplied directional thresholds. This
profile is an executable test contract, not an implied industry convention.

Let `E` be eligible signed exposure, `H_receive/H_post` the two nonnegative
thresholds and `C` settled VM held minus settled VM posted, in eligible value.

```text
target = max(E - H_receive, 0) - max(-E - H_post, 0)
delta = target - C
```

An explicitly selected policy then applies call rounding and minimum transfer
amount (including the equality boundary). The first proposal checks `abs(delta)`
against MTA, then rounds an admitted call with its stated cash rule. Zero delta
creates no call even at zero MTA; a call rounded to zero is also withheld.
The example selects MTA 50, two decimal places and ties-to-even. Returns and
direction changes use the same formula, with explicit applications to the
collateral being returned. Multiple IM components are excluded from `C`.
Direction changes have separate ownership applications: moving from held VM 40
to posted VM 60 requires returning 40 and posting 60, although total outbound
cash is 100. A call retains both legs and their applications; it cannot return
100 against a held balance of 40 or silently relabel held collateral as posted.
Gross account balances remain visible even when the signed target is displayed.

Unsettled calls do not become collateral. The first execution contract blocks
another actionable call for a component while a nonterminal call exists; a
reviewed supersession retains settled applications and replaces only the remaining
request. This avoids duplicate calls without pretending a pending transfer is
settled. Disputed amounts remain visible; they are neither erased nor counted as
received. A refusal to issue a call does not prevent recording an actual transfer.

Call previews bind the assessment ID, agreement/membership versions, selected
assessment-validity policy, collateral account heads and active-call versions.
Issue or supersession locks the accounts and component call owner in canonical
order, then revalidates that complete tuple and current authority. A transfer or
call change after review invalidates the preview. An expired assessment or changed
source scope requires a new assessment/review under the selected validity terms;
the operation cannot silently reuse yesterday's result or recalculate a different
call while accepting the old review hash.

### Initial margin and cross position offsets

For the internal baseline, select a versioned finite scenario set and permitted
offset groups. Each scenario modifies the same immutable market context and calls
ordinary held Instrument/Side PV. Product dependencies identify affected work;
they do not manufacture an offset percentage or assign risk outside repricing.

```text
loss(g,s) = sum(PV(i,base) - PV(i,s)) for members i of offset group g
scan(g) = max(0, max_s loss(g,s))
IM_estimate = sum_g max(floor(g), scan(g) + explicit_addons(g))
```

The first test profile states zero floors/add-ons explicitly. Its nonempty
scenario set contains paired up/down shocks. This is a current-clock stress scan,
not calibrated regulatory IM, VaR, expected shortfall or liquidation-horizon risk.
A production calculation requires an independently qualified method and its
contractual horizon, calibration, stress inputs, floors and add-ons. Future
horizon methods reuse qualified lifecycle projection and refuse unsupported
products/events rather than freezing their state silently.

Separate posted and received bilateral IM calculations and custody pools. They
must not be netted against one another, VM or commercial payments. In this loss
scan, the PV perspective is the posting party: our portfolio for posted IM and
the counterparty's explicitly defined portfolio for received IM. Our gains are
the counterparty's losses under the synthetic symmetric contract. An exact
negation is allowed only under a selected symmetric valuation
contract; symmetry is never inferred from the party pair. The first internal
bilateral fixture explicitly selects symmetric clean swap PV and uses negation.
Within each allowed directional calculation, compare the portfolio scan with the sum of
standalone scans using the identical scenario set and terms. Display the signed
difference, not a promised saving. Report scenario contributions with their signs;
they explain loss but are not an allocation of IM or collateral to trades.

## Collateral and call lifecycle

Assessment, issued call, disputed amount, settled transfer and eligible balance
are separate facts. Use immutable transitions for issue, dispute, amendment,
settlement applications, cancellation of an unsettled remainder and return.
Reject overapplication to a call; retain excess observed cash as explicitly
unapplied rather than deleting or rejecting the external fact. Partial settlement
leaves a remainder. A transfer correction has its own knowledge time and lineage.

The first live-capable collateral profile requires a selected interest treatment
and principal return terms before adoption. If those terms require pricing,
implement the concrete cash/return Side and independent numerical tests first.
Until then, the baseline is an assessment and collateral balance workflow, not
complete collateral valuation or accounting. Collateral principal transfers
must be excluded from derivative trading P&L. Interest/fees, when supported,
have their own owned claims and P&L treatment.

No pool balance can be pledged twice. Application and return writers serialize
on the collateral owner alongside call versions. Statements and documents do
not prove payment. No phase dispatches cash, sends calls or submits clearing
instructions without a separately implemented and authorized integration.

## Cleared portfolio margin

Require explicit account enrollment and a dated program version listing eligible
products, offset groups, calculation method and account boundaries. The trading
counterparty, clearing intermediary and clearing organization are distinct
relationships. Shared ownership, commodity, correlation or broker names alone
provide no authority to combine accounts.

Start with supported futures and independently qualified premium-paid futures
options. Margined-premium options remain excluded until their native lifecycle
ships and passes qualification. Unsupported option valuation or scenario coverage
refuses the complete margin assessment. IM never rewrites futures settled basis.

Support two labeled consumers in order:

1. An internal scenario assessment on one enrolled account, using the shared
   calculation above and a sealed position manifest.
2. A retained external requirement statement with its account, program, currency,
   component, source revision and coverage. Reconcile positions and requirements,
   retaining differences and missing coverage. An external amount without a
   supported method is a stated requirement, not a locally reproduced result.

Official methodology replication or a provider adapter requires selected public
or otherwise authorized inputs, model/version evidence and independent reference
results. A missing feed cannot fall back to the internal scan. A qualified account
VM payment-netting adapter may consume existing `TimedCashPayment` obligations;
its eligibility derives from the clearing settlement terms, separately from IM.
Intermediary add-ons and cross-account/cross-clearing programs are later explicit
profiles with their own eligibility and reconciliation gates.

## Margin methodology adapters

Status as of 2026-12-03: native futures variation margin is implemented.
[D519](decisions.md#d519--unified-exchange-market-connector-contracts-margin-methodology-adapters-and-synthetic-loopback-proxies)
implements the local managed adapter contracts, centralized `MarginAssessment`
enforcement facade, clean-room local evaluators (native `RiskEngine` futures PV
scenario scan, 16-scenario SPAN risk arrays, BCBS–IOSCO standardized schedule,
deterministic fixed-point SIMM sensitivity aggregation), external HTTP/JSON
proxy clients (CME SPAN 2, ICE IRM 1/2, external SIMM), synthetic loopback
proxies and offline `tools/OpenEtrm.ExchangeDemo` in
[margin adapters](margin-adapters.md), with zero schema migrations or
proprietary parameter files. Persisted margin agreements/accounts, operational
margin calls, collateral management, UI workspaces and official clearing-house
conformance remain unimplemented. The synthetic scenario scan and synthetic
proxies are not official clearing or regulatory requirements.

Recognized methods belong in the intended front-to-back scope through separately
qualified adapters. The application should own account/agreement admission,
complete position manifests, calls, disputes, collateral and reconciliation;
an authorized external engine may supply the methodology calculation. This is
a proposed boundary, not an installed plugin runtime or new generic framework.

| Method family | Contract and qualification required |
| --- | --- |
| Legacy SPAN | Authorized risk arrays, scanning and spread/delivery charges, intercommodity credits, short-option minima and exact account/product conventions; more than a maximum-loss scan |
| CME SPAN 2 | Dated product eligibility, model/software and parameter releases, historical/stressed market risk, liquidity/concentration and permitted cross-model offsets |
| ICE IRM 1 / IRM 2 | Exact clearing-house/product coverage and method version; IRM 2 filtered historical risk and its liquidity/concentration and diversification rules |
| Bilateral SIMM | Selected non-cleared agreement/regulatory profile, licensed version, qualified sensitivity classification/aggregation and calibration; existing price Greeks alone are insufficient |
| Bilateral standardized schedule | Separately selected applicability and schedule/netting rules; never an automatic substitute for another method |
| Other clearing or intermediary methods | Named account/product consumer, official model or broker/FCM add-on policy, reference results and independent qualification before support is advertised |

For official methods, prefer a supported licensed API/SDK or otherwise authorized
implementation first where available. Local replication is a separate decision
requiring sufficient authorized specifications/data, numerical parity and any
applicable conformance process. The public source repository cannot redistribute
restricted software, parameter packages or confidential model details merely
because an installation is entitled to use them.

Retain method-specific inputs behind a small assessment receipt: result kind
(internal estimate, external methodology calculation, external stated requirement
or qualified locally reproduced result), actual/hypothetical portfolio purpose,
account and complete position scope, trade/product mapping, eligible offsets,
method/parameter/software versions, effective date, market cut, currencies,
source identities, input/result hashes and component breakdown. Publication date
and effective date are separate; a newer published method need not apply yet.
An external API receipt alone is not a reproduction guarantee: retain the actual
calculation inputs/results and the evidence its access terms permit.
An official calculator's what-if result is not itself a clearing statement,
customer call or payable obligation; those retain independent source identities.

SPAN arrays, a portfolio API and SIMM sensitivities require different input
contracts. Internal/local PV continues through Instrument/Side under immutable
scenarios. An externally calculated requirement does not replace native trade
PV, Greeks, settlement basis or cash. Missing entitlement, parameters, supported
positions or a provider response cannot become a successful internal-scan
fallback labelled as official margin.

Clearing IM, broker/FCM add-ons and the customer's call remain separate amounts.
Initial versus maintenance requirements, intraday calls, delivery/concentration
add-ons, customer/house account classes and gross/net treatment require explicit
terms. Cross-margin offsets require an eligible dated program; correlation or
common ownership alone never grants them. Execution commissions are separate
charges and do not implement any margin methodology.

Margin calculation currency, obligation currency and collateral currency are
also distinct. Cross-currency collateral needs selected FX sources/cutoffs,
haircuts, eligibility, limits, rounding and settlement evidence. Securities,
substitutions, segregation/custodian balances, returns, collateral interest and
funding forecasts require their own consumers. Reporting translation cannot
authorize cross-currency netting or collateral reuse.

Qualification must compare one real method/account/product combination with
independent official reference portfolios: permitted/prohibited offsets, options,
delivery periods, add-ons, corrections, currencies and version transitions.
Separately prove calls, partial settlement, disputes, collateral movements and
statement reconciliation. An accurate IM number alone is not a margin operation.

Primary references, checked 2026-11-30:

- [CME SPAN methodology](https://www.cmegroup.com/solutions/risk-management/performance-bonds-margins/span-methodology-overview.html)
  and [SPAN 2 rollout/integration](https://www.cmegroup.com/solutions/risk-management/performance-bonds-margins/span-methodology-overview/launching-span-2.html).
  Legacy and SPAN 2 scope coexist; PC-SPAN does not implement SPAN 2.
- [CME SPAN 2 framework](https://www.cmegroup.com/clearing/files/cme-span-2-margin-framework.pdf)
  and [software integration/licensing](https://cmegroupclientsite.atlassian.net/wiki/spaces/EPICSANDBOX/pages/457087857/Margin%2BSoftware).
- [ICE IRM 2 methodology](https://www.ice.com/clearing/margin-models/irm-2/methodology)
  and [implementation/access FAQ](https://www.ice.com/clearing/margin-models/irm-2/faq):
  API and local-replication routes have their own access and qualification requirements.
- [BCBS–IOSCO margin framework](https://www.bis.org/committees/bcbs/basel-framework/standard/mgn?allChapters=true)
  and [ISDA SIMM licensing](https://www.isda.org/?p=7017).
  Applicability and method version must be selected for the actual agreement.

## Historical reads and authority

Every read resolves effective time and one certified knowledge cutoff through
agreements, memberships, determinations, balances, prices and statements.
Late agreement evidence cannot authorize an earlier knowledge view. A new
membership revision does not rewrite an accepted assessment or cash application.
Removed trades' old allocations remain readable. Novel backdated enrollment or
party changes with existing settlement activity are refused until a qualified
transition exists; historical inspection is not write authority.

Group membership cannot conceal unauthorized trades. Full-set calculations
require current access to every member and input; partial authorized totals are
not presented as complete. Errors must not disclose hidden identities or amounts.
Reading an accepted group record likewise requires complete current source
authority in the first release; finer redaction needs a separately defined policy.

D501 implements separate `ManageNettingAgreements` and `RecordNetSettlements`
capabilities through opt-in roles. Separate margin/program maintenance,
calculation, call and collateral capabilities remain proposed. Existing trade
read/write rights remain necessary and no migration grants new capabilities by
default. UI, agents, imports and jobs use identical managed/native operations.

Retained jobs seal membership, sources and policies; input drift requires a new
review where a write depends on current balances. Preserve cancellation/lease,
publication and original authority-deadline fences through commit, including
retries after uncertain outcomes. A new grant cannot extend an expired invocation.

Suggested structured errors include `netting_agreement_required`,
`netting_ineligible_obligation`, `netting_stale_preview`, `margin_incomplete_scope`,
`margin_measure_mismatch`, `margin_policy_unsupported`, `margin_call_conflict`
and `collateral_application_conflict`. Exact wire names are implementation choices.

## User workflow

### Implemented payment workflow

Open **Lifecycle → Cross-trade netting** in current knowledge. Create or select an
explicit agreement, inspect its determined obligations, enter signed allocations
and observed cash, then review and record. Select a settlement to inspect its
history, repair allocations or reverse the group. The
[workspace walkthrough](cross-trade-swap-netting.md#workspace-walkthrough) describes
the exact fields, permissions, date requirements and recovery actions.

Agreements, obligations and settlement history use shared filterable, sortable
tables; selecting a row opens its details. The selected settlement's allocation
history uses the same controls. Larger lists page at 25 rows. Table filtering
never creates financial membership or chooses allocations. Historical views are
read only; exact amounts and balance changes come from the backend.

### Planned margin workflow

Later Margin views will keep payment elections and margin elections separate.
A margin review will show complete covered positions, selected model/horizon,
portfolio and standalone requirement, allowed offset groups, settled collateral,
outstanding calls and the proposed call. It must distinguish internal estimates
from external stated requirements and qualified official calculations. Drilldown
will retain source determinations, scenario PV and collateral movements.

The same shared-table conventions should apply to agreements, enrolled positions,
assessments, calls, movements and external statements, with details opened from
rows. Summary figures must come from the backend. These views, margin calculations
and collateral operations are planned, not controls installed by payment netting.

## Independent numerical acceptance examples

All amounts and contracts here are synthetic and use one exact currency.
The payment examples describe the selected contract; VM, IM and collateral
examples remain acceptance targets for the unimplemented margin phases.

| Case | Inputs | Required result |
| --- | --- | --- |
| Cross-trade full settlement | Trade A owes 300; B receives 350; allocate -300/+350 | Receive 50 once; both outstanding balances zero; no new P&L |
| Partial settlement | Same obligations; allocate -100/+120 | Receive 20; balances -200/+230 |
| Zero discharge | Allocate -200/+200 across A/B | No bank cash; reduce each gross balance by 200 |
| Reversal | Reverse the partial settlement | Cash -20; restore -300/+350; equivalent retry acknowledges the retained reversal without a second cash effect |
| Allocation repair | One observed +50 payment applied -300/+350; amend to -200/+250 | External cash remains +50 once; restored outstanding -100/+100; original application history retained |
| Correction after payment | Settled A -300 later corrects to -320 | Original cash retained; new -20 adjustment with entered due terms |
| VM call | E=250, thresholds 100/100, C=40, MTA=50 | Target 150; receive call 110 |
| VM return | E=80, same thresholds, C=40, MTA=0 | Target 0; return 40 |
| VM direction change | Held VM 40; target posted VM 60; MTA=0 | Outbound 100 split into return 40 and new posting 60 |
| MTA boundary | Eligible delta 49.99 then 50; MTA=50 | No call then call 50 under explicit greater-than-or-equal rule |
| Permitted offset | A scenario P&L -100/+100; B +80/-80 | Standalone scans 100 and 80; combined scan 20; difference 160 |
| Prohibited offset | Same positions in separate groups | Requirement 180, even with the same counterparty |
| Two-way IM | Posted requirement 80; received requirement 100 | Separate obligations/pools 80 and 100, never a net 20 |
| Asymmetric IM scenarios | Our clean swap scenario P&L +120/-30; symmetric counterparty values; zero floors/add-ons | Posted scan 30; received scan 120; preserve both directions |
| Collateral and VM distinction | Derivative receivable 250; receive collateral 110 | Trade receivable remains 250; collateral balance changes by 110 |

Also test unequal gross rounding, losses that worsen together, nonlinear option
repricing, zero portfolios, malformed empty scenario sets, incomplete evidence,
member addition during review, old/new writer races and equal-valued source
replacements. Test oracles must be independent of the production algorithm.

## External contract context

The BIS summary distinguishes current-exposure VM from future-exposure IM and
describes bilateral IM exchange without offsetting posted and received amounts.
Those distinctions motivate separate components; they do not select a regulatory
regime for this application. [BIS margin summary](https://www.bis.org/publications/fsi-summary-margin-requirements-non-centrally-cleared-derivatives-executive-summary).

Cleared portfolio eligibility is program-specific. CME describes portfolio
margining with eligible products in a common account and explicit ownership and
intermediary conditions. This motivates retained enrollment rather than inferred
grouping. [CME portfolio margining](https://www.cmegroup.com/articles/faqs/portfolio-margining-onboarding.html).

No external parameter sets, proprietary model implementation or real portfolios
are included. Production program selection and data rights are separate gates.
