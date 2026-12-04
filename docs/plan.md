# Delivery plan and acceptance criteria

D524/D525 are implemented locally on `codex/lifecycle-eod`, pending review: fair
lifecycle traversal, expiry independent of financial execution permissions, scoped
waiting reasons and a visual [end-of-day status page](end-of-day.md). Remaining:
trade-level setup completeness, deployment provisioning and retained sign-off.

D526 wires both synthetic example markets through the real EOD scheduler under
the existing modes, including post-exercise future discovery and recurring daily
gas review. Implemented and qualified locally on the branch, pending merge. Physical
crude futures continuation remains an explicit adapter gap; general installation
provisioning, full trade-level setup coverage and financial sign-off remain open.

D516, implemented on local branch `d516/unit-instrument-reuse` (pending
approval and merge), elevates economic equivalence, unit-instrument reuse and
cross-instrument immutable `Side` sharing to enforced acceptance gates
alongside D417. Implemented on the branch: front-door documentation of the four
founding pillars (`README.md`, `docs/architecture.md`,
`docs/instrument-contracts.md`, `AGENTS.md`); scenario-local cross-instrument
`Side` reuse (including full `DiscountInputs` declaration-fence verification)
and deduplicated swap hydration, batched settlement state and shared
currency-default discounting; additive booking deduplication, D375-safe
definition-period instrument effective times, and separate per-trade
`binding_id`s for heat-rate call options (`0468`) and REC forwards (`0469`,
including Blotter retained-Side detail drawer compatibility); shared unit
scoping for unpaid `CashPaymentInstrument` bindings; reflection/cross-book
conformance checks (`--unit-reuse`, `check_unit_reuse_upgrade.py`); and Release
synthetic benchmarks (`docs/risk-benchmark.md`). Local branch verification is
recorded in [verification](verification.md#economic-equivalence-unit-instrument-reuse-and-side-sharing-d516-local);
merge and hosted deployment remain separate steps.

D508, pending merge, lets a running amendment keep a cut swing period as one
budget of the right's own limits shared by the bindings, chosen explicitly
instead of statements. Elections on any binding draw on it,
and each binding values the period once over all its days and is attributed
exactly its share by gas days, in base, up and down risk. Its refusals are the
owner's selected policy of 2026-12-02. Remaining: turning a shared budget into
stated shares at a later amendment, refused for now and open to revisiting; a
share of a term whose successor runs past its end; and dividing an exercise
group.

D507 asks for one bitemporal view of determined obligations and recorded cash
across every product, by exact currency, with payer and payee. P47 proposes it
as one read in the Settlements group that P46 designs, sharing that design's
product adapters, roles and received documents. The owner's legal and control
selection is outstanding under interim controls, and nothing is implemented.
See [the delivery sequence](#settlements-view-d507).

D503 divides a swing period coupled by a per-period total or a changed-day count
that the effective day cuts: the amendment states each binding's own limits for
its days of the period, which its elections and valuation use, and the backend
suggests the totals pro rata by gas days for review. A per-day total needs no
statement.

D501 adds the [cross-trade swap netting implementation](cross-trade-swap-netting.md)
with a Lifecycle workspace using shared filterable tables, row details,
explicit allocation review and settlement repair/reversal. Deployment
remains a separate step.
The [netting and margin plan](cross-trade-netting-margin-plan.md) retains bilateral
margin, collateral operations and cleared-account margin as later phases.

## Lifecycle P&L and FX qualification

The [lifecycle qualification plan](pnl-lifecycle-qualification.md) requires
before/event/after and multiday reconciliation for futures maturity, option
exercise and physical successors, trade events, cash and fees across every
populated currency/index. Both original as-known endpoint cutoffs and a later
restated view are required. Gross P&L and separate unpaid/paid commissions remain
the selected measures. Independent endpoint cutoff ingress, close-in-force
selection, UI and retained result checks are implemented on the local branch.
Native lifecycle integration into the general report remains incomplete.

The [FX reporting design](fx-reporting-design.md) selects FX curves and reporting
P&L first, using explicitly synthetic zero-basis covered interest parity with
currency-specific discount curves. Bookable hedges and observed-forward/basis
calibration follow separately. D509 records that selected scope; D510 records
the separate native endpoint-cutoff requirement. D511 selects value-basis
handling, a dated cash consumer, fixing bundles, carry, calendars, failure scope
and numerical boundaries. [Implementation](decisions.md#d511--fx-first-delivery-contracts)
is in progress. Managed FX bundles, settlement calendars, scheduled fixing
selection, reporting P&L and recorded dated-cash conversion have executable
component baselines. FX persistence, authorized public report ingress, the
unpaid/paid fee bridge and full population replay remain open; selection and
component checks are not installation qualification.
Index default shocks and Greek changes are pending separate work, not an
implemented dependency here. These plans do not qualify a populated
installation or authorize deployment; executed component checks and unrun gates
are distinguished in the qualification plan.

D500 carries exercise and daily quantity rights across a running amendment.
Each binding keeps the exercise groups and swing days it governs, with their
elections, and is valued over them. An exercise group that the effective day
would cut still refuses, as does an election that has not been withdrawn from
the days the new terms take over.

## Front-to-back coverage work

The intended product is an open source, multi-currency ETRM across power, gas,
crude, LNG and NGLs, including physical operations, settlements and accounting.
The [practitioner coverage map](front-to-back-coverage.md) makes incomplete scope
explicit. Planned delivery areas include:

- [Parcel/cargo accounting](parcel-cargo-accounting.md): shared physical identity
  and allocations, custody/title, inventory cost, landed-cost true-ups and realised
  margin; commodity-specific LNG balance and NGL processing consumers.
- [Counterparty statements and invoices](superpowers/specs/2026-12-02-counterparty-statements-design.md)
  (P46): effective-dated settlement terms per agreement, monthly statements over
  existing native documents, numbered invoices/net statements, statement of account,
  cash application and received-invoice matching. Gas is the first consumer.
  Phase A (D515, merged) adds [settlement terms and the gas statement
  read](settlement-statements.md) with a Settlements → Statements page and a terms
  editor. Phase B's first slice (D523, merged in PR #463) adds
  [document series, billing details and issued invoices and net
  statements](settlement-documents.md) with a Documents page; remittance
  instructions, the full credit note and replacement, and dispatch evidence remain.
- [ISO settlement modules](iso-settlement-charges.md): one selected market's
  statements/determinants, bounded charge estimates, corrections, disputes and
  cash reconciliation before broader charge coverage.
- [Exchange and clearing connectors](exchange-connectors.md) (D519, merged in
  PR #468; D527 implemented on branch `exchange-intake-workspace`, pending
  PR #471):
  D519 provides managed interfaces, clean-room wire adapters and synthetic
  loopback proxies for trade capture STP (CME FIXML, ICE FIX 4.4, generic
  broker drop-copy), CME/ICE settlements, unified ISO power interval and
  reference-capture wrappers, and clearing statement intake/reconciliation.
  D527 adds migration `0478_exchange_intake.sql` (private RLS staging for
  settlements, contract mappings, promotions and clearing statements), atomic
  reviewed promotion into native `market_data.observations` with `corrects_id`
  revision chains, clearing-statement reconciliation routes and the
  `Markets → Exchange intake` shared-table workspace. Persisted trade-capture
  STP staging/booking, live internal book-position reconciliation, scheduled
  polling workers, persistent FIX sessions and live venue qualification remain
  planned.
- [Margin method integration](margin-adapters.md)
  ([plan](cross-trade-netting-margin-plan.md)): D519, merged in PR #468,
  implements the managed adapter interfaces, centralized `MarginAssessment`
  facade, native `RiskEngine` futures PV scenario-scan adapter
  (`NativeScenarioScanMarginAdapter` and offline `tools/OpenEtrm.ExchangeDemo`),
  clean-room local SPAN risk-array / BCBS–IOSCO schedule / SIMM evaluators,
  external CME SPAN 2 / ICE IRM 1–2 / SIMM proxy clients and synthetic loopback
  proxies; D527 (pending PR #471) exposes local synthetic CME SPAN 2 / ICE IRM 2
  statement reconciliation inside `Markets → Exchange intake` (gated off in
  hosted mode). Persisted bilateral/cleared margin sets, calls, collateral and
  official clearing conformance remain planned.
- [Settlements view](#settlements-view-d507) (D507, P47): one cross-product read
  of determined obligations and recorded cash in P46's Settlements group, then
  agent-proposed extraction from received documents and futures broker statements.
- [Financial accounting](accounting-policy-boundary.md) and
  [currency workflows](currency-and-price-units.md#front-to-back-currency-workflows):
  selected recognition/cost policies, journals, periods, FX, AP/AR and GL reconciliation.

These are requirements and proposed delivery boundaries, not implemented modules
or committed completion dates. First contracts, markets, methods and accounting
policies must be selected with independent synthetic acceptance cases.

## Active modeling and compute workstreams

As of 2026-11-30, storage extrinsic and heat-rate/toll extrinsic modeling,
assistant/agent browser and Python-terminal tools, and further Swarm mini-grid
performance/refinement are in progress. See the [README workstreams](../README.md#in-progress)
and their linked contracts. These statuses are separate from merged capabilities
and the open PR inventory; no new algorithm, deployment or performance result is
selected by this roadmap update.

Gas quantity accounting, selected-quantity valuation/accruals, final billing and
payment records are implemented within their product contracts. WACOG (weighted
average cost of gas), cost pools, withdrawal/COGS allocation, inventory-inclusive
gas P&L and a retained shadow P&L matched to physical statements with monetary
variance reconciliation remain open. Financial accounting books, journals,
posting periods and qualified US GAAP/FASB or hedge-accounting policies remain
design work; operational accruals and MTM do not supply them. See
[accounting coverage](accounting-policy-boundary.md#current-gas-accounting-coverage).

Power already has distinct overdue/delivered valuation measures and fixed/indexed
physical PPA cash previews, but no accepted PPA cash/payment or ISO statement
reconciliation workflow. Crude and certified LNG already have commercial
documents, payment allocation and correction balances. Inventory costing/COGS,
in-term crude/LNG valuation, full shadow P&L-to-statement reconciliation and
financial-accounting postings remain open. The
[commodity coverage matrix](accounting-policy-boundary.md#power-crude-and-lng-accounting-coverage)
records their different quantity, cash and valuation boundaries.

Currency-specific yield curves and discounted USD/GBP/EUR/CAD synthetic examples
are implemented. FX translation, cross-currency settlement, quanto/compo products
and an AECO consumer remain open. Volatility smiles, option calibration/Greeks,
monthly vol/correlation marking, historical covariance and PCA are implemented
within their separate contracts; governed volatility surface definitions with
dated default shocks driving D408 option analytics
([D513](decisions.md#d513--volatility-surface-definitions-and-dated-absolute-default-shocks))
and certified per-product surface bindings with explicit opt-in surface-backed
option valuation (`vol_surface_bound_v1` / `surface-bound-v1`,
[D514](decisions.md#d514--certified-per-product-volatility-surface-bindings-and-opt-in-surface-backed-option-valuation))
are **merged on `master`**. Parallel `absolute`/`relative` portfolio volatility
surface shocks, `relative` defaults, dual `vega`/`relativeVega` analytics and
volatility-layered `PriceSteps` refresh are **merged on `master`** (PR #461)
([D518](decisions.md#d518--parallel-volatility-surface-shocks-relative-defaults-dual-vega-analytics-and-volatility-layered-price-steps);
not yet deployed). Scheduled close-triggered fitting (Phase B) is merged on `master` via PR #466
([D521](decisions.md#d521--scheduled-close-triggered-volatility-surface-fitting-sweeps),
not yet deployed). Smooth-model sticky-moneyness dynamics, explicit
transport wing rules, dynamics-named Greeks and explicit opt-in fixed-strike
versus fixed-moneyness option volatility P&L attribution (Increment 3) are
Merged on `master` via PR #466
([D522](decisions.md#d522--sticky-moneyness-volatility-dynamics-transport-wing-rules-dynamics-named-greeks-and-pl-option-volatility-attribution),
not yet deployed). Model-parameter/per-slice vegas and fuller
vomma/skew-slope/rate/correlation P&L explain remain planned work in
[D512](decisions.md#d512--volatility-surfaces-as-priced-market-objects)
([design](superpowers/specs/2026-12-01-vol-surface-market-objects-design.md)).
See [currency scope](currency-and-price-units.md),
[volatility scope](vol-surfaces.md) and [P&L scope](trading-pnl.md).

## Documentation and current delivery inventory

The [README feature inventory](../README.md#feature-inventory) groups this source
tree's implemented products and workflows. It includes schedule pivots, facility
diagrams, gas amendment/payment extensions, close sweeps, execution commissions
and their cash/P&L reporting, profile-timezone instant controls and evidence,
and running-amendment gas cash-out continuity with the explicit opening-month
policy. The owning guides state supported consumers and remaining limits;
hosted activation requires separate exact-artifact qualification. Changes must
reconcile those status statements under the
[documentation requirement](../CONTRIBUTING.md#documentation-is-part-of-every-pr).

FTRs, INC/DEC bids, ISO virtuals and point-to-point transmission/congestion
products remain outside the implemented power product scope. Current LMP and
curve support does not establish those contracts or a performance-only blocker.
See [power scope](power-curve-composition.md#iso-product-boundary).
[Cross-trade swap payment netting](cross-trade-swap-netting.md) is implemented
under D497. Bilateral assessments, margin calls/collateral and
cleared-account margin remain separate proposed phases in the
[delivery plan](cross-trade-netting-margin-plan.md). The
[design](cross-trade-netting-margin-design.md) distinguishes the selected payment
contract from later financial-policy choices. Deployment and live adoption
remain separate from implementation.

D497 carries an imbalance cash-out across a running amendment. Each binding
values and settles its own gas days of a month the effective day cuts, from the
accounts of its own obligation and those carried onto it. A mid-month successor
continues a month-to-date balance from the day before its first only through
a carried account of our legal entity whose terms span that day, from a side
that delivered the day before with a month-to-date cash-out; otherwise its
opening month is unassessed, as for a term that starts mid-month.
A mixed carried/new-account successor that starts mid-month keeps its whole opening month unassessed
when any account lacks its eligible opening balance. Later consecutive balances
do not supply that opening basis; an eligible carried account's missing statement
remains a separate first-day gap.
Remaining, in order: exercise and swing rights.

Operating facilities presentation (D412): the exact-version table and selected
facility schematics expose saved limits. Live operating telemetry, optimized
dispatch and plan comparison remain separate capabilities.
D489 shows a gas payment occurrence across the trade's bindings: the days each
binding holds of its own occurrence and what its payments allocate, in
its currency, with the suggested split and the allocated total worked out in the
backend. What is still owed stays in the valuation.

D491 amends a running gas trade with a retained charge from the first day of a
charge row: a capacity charge is cut between its calendar months and stated
again unchanged from the effective day. The ticket's preview does not yet check
the stated terms against a cut charge or a running physical side; recording
refuses them by name. D497 carries the imbalance cash-out across the amendment and D500
carries rights whose periods the effective day does not cut.

D493 implements the close-triggered lifecycle sweep: an enrolled close session's
recorded closes dispatch due futures margin, option expiry and swap determination
children in explicit books, with a Jobs form, a swept-close report and native, real
worker and browser qualification. Book- or desk-level policies, a missing-close report
and an end-of-day status view across sessions are the next steps.

D492 turns on the lifecycle scheduler in the interactive preview: the real
worker claims saved lifecycle tasks for the baseline and exchange catalogs under
explicit demo policies, and a native check runs a scheduled automatic option
expiry through the worker binary. D493 adds the close-triggered sweep; an
end-of-day status view and hosted scheduler enablement remain later steps.

D484 closes the indexed crude payment, stale-review and assistant entry gaps.
One external transfer can explicitly allocate to several open obligations.
After a stale rejection the operator can compare the rejected review's exact
source identities with the replacement, including unchanged price values.
The native browser path covers final adjustment, allocated payment, lost-response
retry, correction and refund.

Indexed crude entry now reports missing published clock captures before loading
dates and offers only captured publication clocks. Installations whose selected
sealed reference revisions lack captures still require a separately qualified
successor publication; the UI fix does not enable those dates by itself.

D485 implements the bounded [fixed-price LNG actuals and cash slice](lng-certified-cash.md),
including separate custody certificates, fixed freight and energy handling,
Delivery/Billing entry and the N06 correction. Initial payment dates cannot
precede the discharge-end UTC date, even for load-billed sales. Event pricing, elected tolerances,
off-spec acceptance, in-term PV and logistics remain subsequent milestones.

D483 lists the operating consumers' records (physical facilities, transport
capacity, route plans and delivery scopes) in a searchable, sortable table in
place of a drop-down, and gives each storage facility a backend summary of its
measured state and an overview of tiles, inventory paths and ratchets. The
facility quantity ledger's own ledger choice, the gas day position and trade
delivery day history are still pickers, and the directory's cost at its
200-facility bound is not yet measured.

D480 records gas delivery operations on each binding of an amended trade,
through the operation's obligation, and counts facility allocations on each
binding in the facility ledger. D481 amends a trade that already has
operations: only operations and current plans dated on or after the effective
day refuse, and its service accounts continue on the successor binding in the
same pool. Statements, facility adoptions, route allocation plans, route
allocations on a kept binding and nomination batches for a carried account are
exercised across an amendment. Extending an account opened after an amendment
to the trade's other binding remains. D490 offers a route's allocation choices
only for trades its read can see, so a later booking no longer refuses an
earlier view's read.

D477 bills an amended gas trade through the billing worklist, discovery and
scheduled jobs, each day under the binding that governs it; a job saved before
an amendment keeps billing the days its terms still govern, and one evaluated
before the amendment's terms were in force is refused by name and rescheduled
by the next scan.

D476 records gas payments through the API and a payments panel in the Cash
tab, one binding at a time, with a suggested split by held gas days for review.

D475 records a gas payment against the binding whose schedule it settles, and
lets a paid trade be amended from a later day.

D474 adds editable [price-index names](reference-data.md#price-index-names-d474)
and uses them in reference, publication, contract-price, futures, swap and gas
presentation. Local checks cover the PostgreSQL 19 schema upgrade, authorization,
retained identities and browser choices. Existing unnamed indexes retain a
presentation-only readable fallback until names are explicitly authored.

D473 implements [indexed crude through receipt cash](indexed-crude-cash.md)
first: monthly assessment pricing, explicit provisional/final terms, exact
receipt coverage and cumulative rounding, separate documents/payments and
reviewed same-component credit applications. The bounded local implementation
qualifies native admission, historical reads, queued risk, UI and populated upgrades.
D485 separately implements fixed-price certified LNG receipts/cash, described
above. In-term valuation and richer logistics remain open; the crude changes do
not implement those later milestones.

D472 states the effective gas day in the deal ticket's amendment of a running
gas trade, shows the days each binding keeps, draws a binding's schedule over
the days it governs and reads each binding's days in Physical operations.

D471 bills an amended gas trade's days under the binding that governs each day,
and one monthly bill holds the determinations of every binding. D477 subsequently
extends scheduled/dispatched lifecycle billing and the billing worklist to the
binding governing each day.

D470 lets a [running physical gas trade](physical-gas-side.md#running-amendments-d470)
take new terms from an effective gas day forward. Earlier instruments keep the
days before it and every quantity recorded against them; each binding is a
position valued over its own days. D491 carries a charge cut between its
rows, D489 shows a payment across a binding's edge, D497 carries an
imbalance cash-out, D500 carries rights whose periods the effective day does
not cut, D503 divides a cut swing period by the limits each binding states and
D508 may keep it as one budget the bindings share. Remaining: dividing an
exercise group at the effective day.

D469 adds [PostgreSQL 19 qualification and major-upgrade continuity](postgresql-upgrade.md).
Fresh installations and CI select stock 19.0. Existing 18 installations require
an independently reviewed copy upgrade, exact schema/data/sequence preservation,
retained commit evidence, explicit physical admission and a recoverable old
cluster. Changing the Compose image alone does not perform that transition.
Other major-version transitions require their own qualification.

D468 corrects [assistant page reports](assistant-workspace.md#page-identity-and-observation-d468)
and refresh notifications, with explicit digest coverage and question-time
provenance. Physical page reader composition, typed delivery controls with
completion receipts and installed-release application help remain the active
P45 work. Browser and Python-terminal execution is now a separate in-progress
workstream (status updated 2026-11-30); its proposed contracts are not runtime qualification.

D467 adds [issue reports](issue-reports.md): a signed-in person sends a reviewed
report to the installation's one configured tracker and receives the issue's
number and link. Policy revisions, retained requests, single dispatch admission
and unconfirmed outcomes are implemented with local checks against a synthetic
tracker. The assistant drafts a report for the person's authorization, and the
browser has the policy form and a Report an issue dialog. `automatic` submission
and hosted wiring remain work; `automatic` needs its own decision.

D465 implements [monthly gas bills](gas-monthly-bills.md) for one trade: a bill
over a complete delivery month's daily determinations and linked adjustment
notes for later ones, gross, with separate pay and receive totals and no new
rounding. Billing & corrections reviews and issues them. Counterparty-level
bills and netting need a typed election on the agreement; a rendered or
exported document, payment matching and accounting remain separate.

D464 implements [final daily billing of index-priced gas payments](gas-cash-billing.md#indexed-profile-d464),
on a named daily or monthly index or on point publications:
one reviewed determination for each payment and gas day from the final accepted
quantity and the final published fixing plus the booked spread, with the fixing
retained by foreign key and a corrected fixing billed under its own cause. The
fixing is selected by knowledge cutoff, without a market close. Qualification is
recorded in [verification](verification.md#indexed-gas-billing-d464).
Monthly bills are implemented under D465. Commercial invoices, automatic indexed
billing, right-dependent payments, a list of billed days whose fixing was later
corrected and reconciliation with
accrued value remain separate.

D462 adds a desk-specific **Planned workflows** panel and the
[Scheduling contribution roadmap](scheduling-roadmap.md). Crude parcels,
pipeline movements, tank inventory across trades, shipping and time charters
are explicitly TBD, alongside the listed Gas, Power and LNG gaps. These are
contribution areas; their operating and financial contracts remain to be designed
and implemented. Desk buttons fit one row and Scheduling labels wrap in the rail.

D461 lists [Scheduling one desk at a time](physical-workspace.md#scheduling-desks-d461):
Gas, Power, Crude or LNG, each with entries that are views of the existing
Facilities and Physical operations pages. Lifecycle and Operating facilities are
Trading pages. The physical directory lists one desk's trades on request.
Left for later: opening a Side and day's delivery work from the gas day
position, the gas stage names, a crude position across trades, the
installation's enabled desks, a Power scheduling entry beyond REC inventory,
and back-navigation to Trades and volumes or the position view. The designs are
[Scheduling by desk](superpowers/specs/2026-11-27-scheduling-workspace-design.md)
and [product scope and desks](superpowers/specs/2026-11-27-product-scope-and-desks-design.md).

D459 implements [daily gas entry billing and scoped processing](gas-cash-billing.md):
retained shares, daily bands/shortfalls and payment dates; exact reconciliation;
gas-native one-off lifecycle work; and bounded recurring book/date assessment
through the existing job worker. Jobs offers explicit preview, once/recurring
enrollment, pause and retained results. Each cycle reassesses the complete fixed
window, including late old-day evidence. It does not maintain an incremental
change feed or move the window implicitly. Qualification is recorded in
[verification](verification.md#daily-gas-billing-and-processing-d459).
Reviewed indexed billing and monthly bills are implemented under D464–D465.
Multisource billing, invoices, accounting, receipt/fuel billing,
exercise/swing-dependent final cash and automatic corrections remain separate.

D458 raises the hosted API's memory limit above the measured peak of a demo
dataset's whole load: 2,231 MiB resident on two processors with no heap limit.
Its risk worker peaked at 1,003 MiB, at the hosted demo's host-level 1 GB limit;
raising that limit is an operator step on the host. Deploy candidates run under
the API's limits, and hosts may select ordinary and extended request limits of
up to 29 s and 35 s. It is capacity, not speed: even with no memory cap, the
15-second deadline cancelled 16 risk job submissions, 2 history reads and a
whole-firm Blotter read. History reads took 5.3 to 14.8 s and job submissions
7.0 to 14.8 s, and making them faster remains open. Applying it needs the
[operator steps](hosted-pilot.md#hosted-capacity-d458).

D456 restores the Physical Operations directory to its native gas, crude and LNG
consumers while preserving all products in the Blotter. The mixed-product
regression covers exact retained paging and independence from unrelated product
reader authority. Its bounded backend backport requires the
[separate maintenance qualification](hosted-pilot.md#physical-directory-maintenance-d456).

D455 permits a separately qualified browser-only maintenance update for the
Blotter chart identity repair. The synthetic regression covers distinct gas
products sharing a display badge and continued rejection of duplicate groups.
The automatic updater remains unchanged; each installation still requires the
[maintenance qualification](hosted-pilot.md#blotter-browser-maintenance-d455).

D454 implements reported-balance cash-out on a gas trade: paired daily index
payments, explicit statement basis/netting, temporal evidence, unassessed
subtotals, recorded net settlement and the ticket's Imbalance tab. This replaces
the proposed scheduled-less-allocated balance building block with operator
statements. Other cash-out profiles, rolled balances on a trade and transport
imbalances remain separate work. All eight implementation tasks and the
independent review are complete; full gas, trading, managed and frontend
verification passed. See the
[contract](physical-gas-side.md#imbalance-cash-out-d454) and
[local qualification](verification.md#imbalance-cash-out-d454).

D457 implements the approved daily quantity contract and reconciled stochastic
valuation. The marked seasonal and annual fixtures qualify finite-grid PV and
ordinary risk jobs at concurrency one. Previous-day counts, ramps, cold
1,200-day booking performance and smaller-host service capacity remain open.
See the [quantity contract](superpowers/specs/2026-11-24-quantity-rights-with-limits-design.md),
[valuation and measurements](superpowers/specs/2026-11-25-gas-swing-design.md)
and [local qualification](verification.md#daily-gas-quantity-rights-d457).

D453 delivers monthly curve volatility and correlation authoring in the Markets
workspace. It includes grids, focused strips, historical reads, reviewed atomic
publication and recovery of an owned receipt. The gas exercise example consumes
an editor-published mark after an explicit financial refresh. Listed-option
surfaces and heat-rate-call spread authoring have separate contracts. See the
[editor contract](curve-marks-editor.md) and
[qualification](verification.md#curve-marks-editor-d453).

D452 makes each date of a whole-book P&L run prove that its books hold no
independently owned gas, including a date that holds no trades. Over books that
hold gas such a run was refused as an empty scope or, with the known cash of a
later trade, returned a report; it is now refused for the missing gas policy.
The two other limits D451 listed were explored and no run reaches them today.
The original checkpoint passed database and HTTP checks without running the
real-browser suites. Later aggregate CI is recorded in
[the verification guide](verification.md#reading-the-evidence); it does not add
unimplemented coverage.
See [trading P&L](trading-pnl.md#run-and-save) and
[verification](verification.md#whole-book-pl-dates-without-trades-d452).

D451 corrects P&L runs over whole books, which were refused at commit. Each
date's exact source is required before its temporary view is restored, and its
original read deadline stays a commit check. The original checkpoint passed
database and HTTP checks without running the real-browser suites; later aggregate
CI is recorded in [the verification guide](verification.md#reading-the-evidence). See
[trading P&L](trading-pnl.md#run-and-save) and
[verification](verification.md#whole-book-pl-date-sources-d451).

D450 implements independent fixed lump sums and capacity charges on a
standalone physical gas composition. The owning membership accrues at its
own gas-day ends, including outside physical delivery. The ticket, native
admission, exact retained reads, Blotter and risk share the same contract.
Lump sums can serve as premiums for exercise rights over other memberships.
Final gas billing retains its ordinary fixed consideration profile. Tariffs,
balance-based charges, and charges on transport need separate contracts. Local
verification passed 18 gas, 20 trading and 81 managed runner workloads.
Independent review passed for the corrections to charge admission, amendments
and presentation. See
[gas charges](physical-gas-side.md#independent-gas-charges-d450) and
[local qualification](verification.md#independent-gas-charges-d450).

D449 admits European exercise on a listed futures option: a product row states
the style, its series are valued by a Black-76 formula named in the option
valuation policy, and exercise before expiry is refused. The managed, Python, web,
database and HTTP checks pass. Later full CI passes the registered browser suites,
but no dedicated European browser fixture is implemented. See
[futures options](futures-options.md#european-exercise) and
[verification](verification.md#european-futures-options-d449). An expiry on the
underlying's last trading day and a margined premium remain designed, not built.

D448 implements exercise rights for explicitly undiscounted gas compositions
with independent physical sources. Daily and monthly rights use physical
elections or automatic cash determination.
Standalone gas booking and eligible amendments, exact held reads, the main
Blotter, shared scenarios and retained risk implement the same schedule
contract. See [gas exercise rights](physical-gas-side.md#exercise-rights-d448).

The earlier D448 qualification passed 17 gas, 20 trading and 81 managed
runner workloads. D450 supplies an independent premium. Strip exercise,
constrained and path-dependent rights, transport/storage optionality and a
marks editor need separate work. See the
[D448 qualification](verification.md#exercise-rights-on-a-gas-instrument-d448).

D446 and D447 implement the Instrument schedule and independent gas pricing
entries: exact share, daily band/shortfall and partial-term payments, with point,
named daily or named monthly index pricing. All gas routes use the retained
Instrument. Existing plain Instrument sums and shared-Side reuse stay unchanged;
broader final-billing profiles, formulas, transport/storage optionality and
the other gas building blocks remain separate work. The local qualification
and benchmark are recorded in [verification](verification.md).

D445 implements the first [shared gas pricing building block](superpowers/specs/2026-11-23-delivery-quantity-input-design.md):
selected delivery quantities in the shared physical lifecycle. New independent
physical memberships can opt in; payment and usage-fee quantities follow their
source. Existing trades and two-location entry keep contract quantity. Temporal
selection, ordinary queued risk, provenance and zero-after-payment balances have
explicit contracts. Local qualification is recorded in [verification](verification.md).
D447 replaces the weighted-price-term design with independent payment entries.
D450 adds lump-sum and capacity charge bases. Strip exercise across delivery
months and other balance profiles remain separate work. D457 adds constrained daily quantities.
D454 implements the daily-index cash-out profile from reported balances.

D443 adds **New trade → Gas & LNG → Two-location gas** and **Facilities →
Pipeline outlook**. Independent purchase and sale tickets can have different
parties, quantity bases and payment terms. One parent request commits the
new trades and their retained schedules, and the Blotter shows both
confirmation references. Current-month gas days and monthly forward windows
use the retained local delivery intervals. The selected commercial entitlement
supplies its own interval rates and headroom. Open the Gas delivery workbench
for route allocations and submitted nomination batches.
Hourly operator nominations, automatic submissions to a pipeline and automatic
attribution of all point activity to a capacity lease remain outside this profile.

D439 and D440 start [amending a running trade](superpowers/specs/2026-11-20-running-trade-amendment-design.md):
a forward PPA amendment may end later, and a book or memo change carries its
commercial confirmation. Running swaps, physical gas and storage, generated
confirmation documents and the trade types with no amendment remain planned.

D438 implements [currency and price-unit integrity](currency-and-price-units.md),
including native discount relationships, mark-free graph publication, exact
analytics partitions and explicit payment rounding. Release qualification covers
API/native bypass, populated upgrade refusal, configured currencies, presentation
and filtered export provenance. Local verification does not activate a hosted
installation or add PPA pricing examples.

D437 adds the [regional currency examples preset](regional-seed.md). Qualification
requires winter/summer close clocks, independent currency discounting, retained
USD parity, interrupted/concurrent replay and current owner authority at source
admission and commit. It introduces no new schema and qualifies no live data feed,
FX conversion or regional gas product. Full CI and activation remain release gates.

D435 requires the [runtime context cutover](ephemeral-context-cutover.md), including
removal of all four generic stores and their saved-context APIs, owner-specific
input evidence and fresh construction by every job attempt. The pre-0376
saved-context transition requires an explicit clean installation/reseed; later
releases do not repeat it. The prior D434 partial read migration does not complete
this contract. Focused qualification is recorded in the cutover contract, and the
[verified hosted baseline](hosted-pilot.md#verified-release-baseline) has crossed
this boundary with its full CI gate passed.

D432 adds the commercial [gas storage contract](gas-storage-contract.md) at the
managed level: its own entitlement with daily ratchets, exact feasibility of a
supplied injection and withdrawal plan, and that plan's flows valued through the
existing resource right. D433 adds a plan proposed from stated daily prices by
exact search over an inventory lattice. Fourteen managed checks pass locally.
Migration 0370 retains a booked contract and its revisable plan. Migration 0371
registers the entry page for the assistant. Managed routes book and value
contracts, record plans and propose them. New trade has a graphical ticket.
A facility link, discounting, measured flows and an automated browser check remain open.

D431 adds managed valuation and risk for a [heat-rate call option](heat-rate-call-option.md):
a daily strip of spread calls with explicit volatility and correlation marks.
Twenty-one managed checks pass locally, including the booking-time exercise schedule, and
migrations 0367 and 0368 retain a booked option and its revisable volatility and
correlation marks, each with an idempotent native operation.
Managed booking and marks routes, valuation of booked trades and blotter
presentation are checked over HTTP, and New trade has an entry ticket for the
option. A marks editor, premium cash, discounting, exercise determination and
settlement remain open.

Migration 0372 applies the existing D238 replay rule to both products. Recording
the same spread mark or storage plan again at its original effective time returns
the original matching revision, including after a correction. A distinct fact
still requires the expected current revision.

D429 qualifies separate catalog hydration, bounded asynchronous JSON serialization
and streamed calendar batch decoding in owned synthetic workloads. Larger
concurrent workloads, first-use request-count costs and production latency remain
capacity/interaction measurements; the logical response cap is unchanged. See
[verification](verification.md#curve-hydration-and-read-memory-d429).

D430 adds an explicit dependency-scoped definition read to curve evaluation.
[Local qualification](verification.md#curve-definition-dependency-reads-d430)
covers exact response parity and warm click-to-chart time with unrelated
contracts at two market sizes. Cold hydration, production-like latency and
concurrent capacity remain open. A curve-scoped display projection and managed
display formatting in the price response remain proposed changes.

D427 adds personal chat-history search through an explicit Personal Settings
opt-in, read server-side at admission and retained per turn, and repairs retained
walkthrough narration and final-pause verification. Its bounded
contract is in [workspace assistance](assistant-workspace.md#personal-chat-history-search-d427).
Migrations 0365/0375 and matching `turns_v23` browser/API assets require a separately
qualified release; local checks do not activate an installation.

D426 implements request-local calendar input batching and ordinary read gate
release. Qualification requires unchanged answer projections, statement counts
independent of additional unselected or selected-but-unpriceable closes, lazy
limited-read failures, and current authority at disclosure. The
[verification record](verification.md#market-date-read-batching-d426)
distinguishes bounded synthetic evidence from hosted latency and capacity. Page
request sizing and evaluation payload reduction remain separate increments.

D423 adds [explicit server-defined surface axes](vol-surfaces.md#server-defined-surface-coordinates-d423):
retained option year fractions, versioned k/quick-delta coordinates, visible point
presets and no-extrapolation coverage gaps. It changes viewing coordinates and
synthetic wing examples; pricing and risk keep their existing contracts.

D422 implements the bounded [delivery workbench](delivery-workbench.md) over
existing gas and crude native behavior. Its qualification gates cover common
interval/event presentation, conserved route-to-obligation allocations, reviewed
atomic manual nominations, source corrections, history, authority and recovery.
LNG cargo operations, other molecules and truck delivery remain explicit future
consumers. Extend the typed contracts only with an executable use case; the
shared shell does not establish another product's operational or financial law.

D417 aligns every non-exchange Instrument with explicit reusable Sides and makes
their memberships visible in booking, review and saved-trade views. Futures and
futures options remain the only exceptions. Acceptance requires independent Side
valuation and honest schedule inspection, complete production-type coverage,
unchanged native ownership and retained-program identities, and cash, lifecycle
and shared-scenario regression checks. Actual browser checks must verify the
integrated booking and inspection flows before release. Combined local
qualification is complete, including exact retained workers and actual desktop/phone
flows. The complete CI matrix must pass before merge; deployment and production
schema activation remain separate.

D418 implements [ordinary direct point market-value publication](point-trader-marks.md),
independent of financial adoption. Native and focused managed/UI checks cover a
first value on a genuine empty point, exact correction/acknowledgement, retained
actor-bound status and complete optional input provenance. The combined facility,
certificate and financial Transport baseline passes actual HTTP/browser and
upgrade checks. Combined Side alignment has local qualification; merge CI and
deployment remain separate gates.

D416 implements the selected [financial Transport rights and fixed-fee
contract](gas-transport-financial.md). Native and managed value/upgrade controls
and actual shared browser checks provide local evidence. D418 supplies first-value
market publication and combined Side qualification is complete locally. Release
and production activation remain separate gates.
Physical Transport performance remains open. The separate
[commercial gas storage contract](gas-storage-contract.md) supports booking and plan valuation.

D413 locally qualifies [retained chosen routes](gas-transport-routes.md) with
explicit graph/law definitions, complete exact source claims and exclusive
logical memberships. Correction makes a current assessment unavailable until
explicit re-adoption, while own release can free stale memberships. Local native,
managed, populated-upgrade and actual browser gates passed. Integrated release,
Transport performance and financial product qualification remain separate.

The route checkpoint passed 742 managed core, the full API schedule suite,
1,997 frontend and 152 Python checks. Native gates include exact full-witness
parity through nine actual managed checkpoints, source/membership concurrency,
deferred source changes, original authority, historical reads and populated
upgrades. The same frozen application artifact passed 55 route, 64 capacity and
30 storage browser checks, with desktop, local-zone and phone views reviewed.

D415 implements [commercial Transport capacity operations](gas-transport-capacity-operations.md)
with immutable legal/reference/path scope, complete dated gross limits and
independent chosen plans. Explicit empty release permits cleanup while retaining
other breaches. Local managed/native, populated-upgrade and actual browser
checks passed. Integration/release gates remain open.
This operating consumer does not enable financial Transport booking, route
conservation, accepted flow or complete service value.

The D415 checkpoint passed 741 managed core, 1,984 frontend and 146 Python
checks, the full API schedule suite, native source/concurrency/receipt/authority
controls and populated predecessor/drift checks. Actual browser qualification
passed 64 Transport checks and 30 existing-storage regression checks against
the same API, SQL and shared UI artifact. These results qualify the declared
operating consumer, not the remaining financial or physical Transport products.

## Mandatory Side composition (D417)

Status: the combined power/REC assembly and universal Side implementation pass
bounded local qualification. The combined scoped-presence source/SQL checkpoint
passes native admission, populated upgrades, exact retained workers and 151 actual
physical/operating/REC browser assertions. A subsequent physical-obligation
admission checkpoint qualifies independent reconstruction and exact definition
refusal through the actual native and retained-worker consumers. Earlier browser,
service and standard-workflow checkpoints retain their own artifact identities. See [the qualification record](verification.md#instrument-and-side-alignment-qualification-d417).
The complete CI matrix is a merge gate; release activation remains separate.

All financial instruments derive from `Instrument`. Only `FuturesContract` and
exchange-traded `FuturesOptionInstrument` may have no Sides. The current increment
covers power, REC and their required common retained-program/claim adapters,
using concrete subclasses of abstract `Side` with immutable independent schedules
and Side-owned PV. The universal rule does not qualify another product family.
Reuse shared fixed/floating economics without replacing asset-specific behavior
with product switches. Instruments combine signed memberships; Trade applies external typed
quantity once. Shared operating feasibility supplies typed quantities/state and
does not own Sides or another PV.

The implemented operating assembly contract:

1. Admits the explicit `operating_side_composition_v2` contract through the common
   managed API and UI: one to eight ordered independent Sides, explicit stable
   keys, names, quantity sources, coefficients, delivery/payment kind, prices and
   each Side's own payment rule where applicable. Repeated quantity sources remain
   separate obligations. Missing policies refuse rather than selecting a product
   template or generating financial terms from slot position. This full-right
   profile admits explicit coefficients `1`/`-1` and requires at least one
   plan-linked Side alongside any literal horizon payment Sides. The whole-right
   literal is consumed once in the first native interval, with payment from the
   first operating month under its explicit rule; it is not a periodic capacity
   fee. Delivery uses a typed physical-plan output. The admission bound matches
   the existing native eight-slot composition contract.
2. Preserves legacy valuation JSON, economic identities, accepted receipts and
   certified reads. Native saved-v2 admission independently validates the original
   composition and sealed programs before publication; saved reads execute
   concrete retained Sides without repricing authored definitions.
3. Retains exact Side/program memberships and source/cell/quantity relationships,
   current book/party/market/physical authority, expected heads, command replay,
   business-fact no-ops and worker fences. Full-right facility overlap protection
   spans old/new profiles and facility versions. Composition adds no pooled
   solar/storage dispatch or physical lifecycle.
4. Is covered by independent checks of Side dates and directions, repeated-source
   cash legs, retained reopen/inspection, single application of member/trade signs, ordinary
   portfolio base/up/down risk, malformed native commands and historical/current
   authority boundaries. Native expiry checks reject a semantic no-op whose
   receipt insertion outlives its authority. Final merged frontend/browser and
   managed/native/HTTP results are recorded in the
   [D417 qualification](structured-power-trading.md#d417-qualification).

See [the developer contract](instrument-contracts.md) and
[the operating profile](structured-power-trading.md#explicit-side-assembly-d417).

D406 locally qualifies a bounded [Park and Loan consumer](gas-park-loan.md):
explicit booking, native advance and partial return, independent fee cash, shared
ticket and lifecycle forms, and ordinary/retained current-clock price risk. Real
browser, native financial and populated-upgrade qualifiers passed. Aggregate CI,
release and service economic-horizon qualification remain open. Broader service
terms require separately qualified executable profiles.

D414 adds a [storage physical operations consumer](storage-facility-operations.md):
versioned asset rules, pipeline ports, dated opening evidence and independent
planned/measured activity. Native persistence, explicit coverage, concurrent plan
admission, existing allocation links and shared UI have local qualification.
Commercial [Storage](gas-storage-contract.md) and [Transport](gas-transport-financial.md)
have separate booking and valuation contracts. Linking storage contract flows
to facility activity remains open.

D410 implements [outstanding-balance elapsed-hour fees](gas-park-loan-balance-fee.md)
with explicit timing, remaining-return plans and cumulative cash rounding. Native
and managed determination, independent contributions and refunds, shared entry,
current-clock price scenarios and retained PRICE workers have disposable local
qualification. Complete economic horizon risk, broader service laws and source
reconciliation remain separate qualification work. The exact combined artifact
still requires its integration and release gates.

D411 implements [retained-title parking](gas-park-custody.md) as a distinct
Park and Loan profile. It preserves customer title through identified-lot
reservations, accepts provider foreign custody without a stock account, and
uses ordinary independent fee cash. Native operations, shared entry, browser
workflows and current-clock pricing have disposable local qualification. Wider
custody rights, correction adapters and economic continuation remain open.

D428 adds negotiated read-response gzip and direct reuse of serialized JSON in
SSE envelopes. Local semantic, negotiation, streaming and asynchronous-read
checks pass; integrated CI and production rollout remain separate gates.

The response channel now admits 18 named curve, trading, Risk and Options reads,
with independent view progress, bounded execution, cancellation admission fences
and exact authorization/context checks before SSE publication. Local qualification
covers transport parity, concurrent database work, late responses, hosted identity
expiry and Live replay ownership. Broader page migration and capacity qualification
remain separate work; see [coverage and limits](async-reads.md).

D403 replaces the absolute single-calendar restriction with an explicit
per-purpose Side calendar policy and one UTC payment-day execution contract.
Local managed and native checks cover exact published calendar capture, immutable
typed bindings, retained scheduled-power generation, published TOU terms, payment
completion/fixing boundaries, and financial/PPA booking and replay. Independent
calendar publications are readable under the original knowledge cutoff without
creating a financial date context. Retained proofs do not require certifying
later publications. Clock captures reject ambiguous wire data; native collection
verifies the published fingerprint and operating-day boundaries at both admission
and completion. New TOUs require exact published clock captures.

Crude retains independent consideration and fee dates through booking and invoices.
Gas checks cover daily observations with monthly settlement, multiple periods,
physical composition, billing corrections, current authority and retained worker
risk. LNG checks cover same-day evening discharge/payment, native admission,
retained worker valuation and booking recovery. Focused browser checks preserve
standard payment dates across display zones, including calculation details.
Standard cash remains nominal on its UTC payment day; negotiated correction
instants and exchange option expiry retain their explicit timing and rate inputs. Agent request schemas describe
required purpose bindings and Side-owned rules; omission checks are mandatory
in the verification runner.

The integrated verification runner requires all selected checks, including required
Park and Loan native, populated-upgrade, retained-worker and browser qualifiers,
with domain, native database, agent and browser coverage. Local checks at D406
passed 738 managed core checks and 1,889 frontend checks. The earlier D403
checkpoint passed 737 managed core checks, 88 rate checks and 28 owned lifecycle
browser checks; D404 passed 1,866 frontend and 122 Python checks.
The integrated CI matrix must pass before publication qualification is complete. Native rejection
probes cover altered calendar and clock captures, payment dates, quantities,
source contracts and retained program agreement.

Activation remains separate. Existing trades are unchanged; reviewed migration
must align exact terms, typed references, identities and retained executable
schedules. Calendar and TOU changes require explicit published versions, without
automatic backfill. Merging and deployment remain separate steps.

The current lifecycle increment follows [D401’s delivery contract](lifecycle-delivery.md).
Its native operations, inventory continuation and economic historical/Monte Carlo
consumers have disposable native, worker and browser qualification. Release
checks must qualify the exact integrated commit. Incompatible synthetic demo records
may be rebuilt; there is no legacy financial conversion layer.

Native futures retain dated margin policies, complete correction closure and
independent original/adjustment cash memberships. Listed options, financial swaps
and qualified physical-futures delivery use the same managed action boundary.
Owned gas, operator entitlements/debts and commodity-loan returns remain independent
holdings. Ordinary Instrument PV and retained economic historical/Monte Carlo
workers preserve their exact sources and surviving cash. Typed action forms,
configured agent roles and one-off scheduling invoke those native operations.
Original authority bounds survive waits and final admission.

Source-known future cashout continuation is qualified with exact independent
commodity/cash owners, no-rate overdue/paid endpoints and real economic workers.
Native operator continuation, correction forms and ordinary-use/zero portfolio
workers are qualified. Original title and loan commands acknowledge accepted
financial snapshots without replacing native identities or independent fee terms.
Fresh acknowledgements require an existing certified context for their stated
business date; exact first-outcome recovery retains its receipt-first contract.
See the [delivery contract](lifecycle-delivery.md) and
[gas contracts and qualification](gas-owned-holdings.md) for the bounded behavior;
no production schema activation is implied.

D393 implements live curve output selection, an optional inactive-contract
display, and explicit exact/live close capture with durable first-outcome retry.
The selection uses the chosen close, retains explicit frozen dependencies and
refuses missing final evidence or an empty root. Migrations 0253–0254 require a
qualified schema upgrade before activation. Broader product lifecycle and
economic horizon risk remain separate work.

D397 implements current close-convention listings and source-specific price
inspection. Isolated native checks cover retirement, retained reads, authority,
new-write refusal and accepted retries, including schema upgrade. The web checks
cover secondary-source inspection and inconsistent selection refusal. Activation
requires a separately approved application/schema release; deployment data and
private maintenance programs are outside this repository.

D399 lists a publication's indexes with it and selects them from the reference
catalogue. Authoring a new reference index from its publication is not
implemented: it needs a reference-catalogue write operation with its own
authorization, revision and knowledge-time contract.

The initial [valuation context and scenario layers](valuation-context-layers.md)
are implemented locally: complete time/discount/IV declarations, immutable
combined children, source-anchored discount and held-IV inputs, shared finite
differences and dependency-aware unit/Side reuse. The P&L UI offers both time
modes, initially selecting one-calendar-day model decay. That day is counted on
the calendar clock of the prior close's convention, or on a clock the person
names where the prior date is a working snapshot (D398).
Source admission and hypothetical calculation time remain separate. The bounded
report passed native run/save/read/restart and both time-mode checks on disposable
PostgreSQL 18, and the web suite passed. Development deployment remains a separate
step using the qualified artifact. Later slices cover
separately dated source composition, non-price worker envelopes, executable
surface and rate axes, projected lifecycle and full non-price attribution.

The framework trading P&L report is in implementation. Its agreed remaining-value,
paid-cash, generic scenario and Run → Save contracts and current boundaries are
recorded in [trading P&L](trading-pnl.md).

D381 qualifies the bounded hourly ATC quantity/price-shape consumer through
native Side checks and isolated booking checks. Monthly shaping statistics,
hourly profile authoring and graph worker execution remain separate work.
See [the ATC example](power-booked-roll.md#hourly-atc-example).

D380 defines the bounded [booked power close comparison](power-booked-roll.md).
Native numerical checks, owned HTTP checks and an isolated populated preview
qualify Friday/Monday fixing, forward marks, correction replay and ordinary
Blotter parity. Cash/invoices, physical accounting, worker graph
replay, observed ISO releases/finality and residual recalibration remain separate.

D391 adds contract observation terms to custom curves, implemented locally with
managed, stock PostgreSQL, HTTP and browser checks on one synthetic crude fixture.
The only consumer is that synthetic formula curve; a published curve that reads
these terms, directly or through a published source, is not offered or accepted
as a trade projection (`custom_projection`) until a consumer is qualified.
Indexed crude consideration
that consumes such a curve on a Side, with its booking, risk, delivery and cash,
is separate, later work; explicit roll boundaries remain unsupported. See
[custom curves](custom-curves.md#contract-observation-terms-d391).

D363 adds the Objects canvas, explicit source-node contract pricing and
publication definitions, occurrences and normalized final-price ingestion.
The bounded gas implementations use supplied publisher-calendar occurrences;
other commodity placeholders refuse. See [curve authoring](curve-authoring.md)
for executable behavior, qualification and remaining feed/calendar work.

D360 values started gas compositions under explicit whole gas-day and accrued
payment lifecycles: unrealized (remaining delivery MTM) and realized unsettled
(delivered, fixed, not paid) are reported separately, undiscounted and labelled
so, with their sum, under the risk measure `gas_lifecycle_value_v1`. Undelivered
physical days read the location curve's mark, never the payment fixing. Ended days accrue on the
contract quantity (allocation pending), derived at read time; payments are
recorded per gas day with business and knowledge time and first-outcome retries;
Side rows show delivery, price and settlement states. An administrator loads
in-term trades through a dedicated loader role and CLI. Existing trades are not
backfilled; crude and LNG refuse with `physical_lifecycle_unsupported`. Remaining:
allocated-quantity basis, invoices and true-ups, cash/P&L reconciliation, crude
and LNG adapters, business-day payment adjustment, payment-date discounting for
compositions, and a payment recording API and screen.

D355 follows exact selected gas billing metadata links without reordering the
authorized chain around unrelated curves. The owned physical assistant consumer
checks pinned native result/order and per-relation work before and after unrelated
curve growth and maintenance. This does not qualify broad metadata/history reads
or establish production latency. Ticket Save readiness also follows its existing
exact draft-and-reason preview guard; stale previews cannot enable the control.

D354 groups the close session, As of date and knowledge controls, explains their
different meanings and replaces stale Dashboard values with Apply guidance while
a context is unapplied. Selected correction history and calendar pins use bounded
authorized reads. Migration 0211 adds the named correction-history consumer;
production activation requires a qualified schema release. Broad history/window
reads remain separate consumers; this change does not qualify every history
query or remove the page's native pricing work.

D344 advertises the existing walkthrough choice encodings so a model can map
explicit human terms to valid fill values without guessing internal identifiers.
Validation and business approval remain unchanged. Model adherence still needs
real GUI verification; publishing a plan does not confirm browser execution.

D343 adds the [common physical delivery view](physical-delivery-view.md): explicit
native intervals, exact membership/source references, quantity tracks and declared
capabilities. Gas, crude and LNG reuse one grid over their native reads; commodity
operations retain their own policies and authority. Dynamic quantity resolution
and additional operational adapters remain separately qualified work.

D342 replaces physical trade and delivery-day pickers with shared sortable,
filterable grids. Exact binding/obligation/day identity, recorded source statuses
and native quantity text remain authoritative; selection preserves context, edit
and request-recovery guards. See [the operations grid contract](physical-workspace.md#trade-and-delivery-grids-d342).

D341 refines the [physical operations layout](physical-workspace.md#focused-operations-layout-d341):
compact instrument context, responsive saved-term cards, focused delivery stages
and grouped billing inputs. Presentation reuses native operations and existing
context, permission, edit and request-recovery guards.

D340 moves physical work into **Scheduling → Physical operations**. The Blotter
keeps pricing, retained instrument overviews and read-only Side schedules. The
operations directory reads exact booked metadata without PV, refuses missing held
source metadata and follows the header context. Gas and crude reuse their native
workflows; gas billing has its own tab. Gas/crude/LNG overview presenters share a
physical outline with commodity-specific saved conventions. D485 adds LNG
certificates and billing for the explicitly selected certified cash profile;
other unsupported commodity workflows remain explicitly identified.
Migration 0207 / assistant `turns_v20` add page admission and native discovery;
financial contracts, permissions and persistence remain their existing owners.

D339 adds [manual gas delivery operations](gas-delivery-operations.md): versioned
service accounts, nomination/retro requests, separate external acknowledgments,
reviewed schedule adoption, signed operator statements and paired imbalance
agreements. The dedicated gas workflow groups before flow, scheduling,
after flow and reconciliation. It reuses native daily quantities, facility
allocations, gas billing and the Blotter's retained-command transport. Migration
0206 and assistant `turns_v19` require separate release qualification. Live
connectivity, portfolio imbalance positions and accounting posting remain outside
this bounded consumer; new permissions require explicit grants.

D338 adds [final daily gas cash determinations](gas-cash-billing.md): an explicit
completed-day/fixed-delivery consumer with original and correcting contributions,
exact accepted source links and reviewed native/agent operations. It reuses swap
cash-restatement arithmetic while preserving crude's cumulative invoice contract.
Migration 0205 and assistant `turns_v18` require separate release qualification;
invoices, payments, accounting journals and contractual PV changes are excluded.

D337 records the [accounting policy and standards-update boundary](accounting-policy-boundary.md).
This is a design contract: exact reference/policy versions, separate posting
periods and reviewed adoption. Its first proposed consumer is a synthetic gas
billing correction; no journal engine, accounting policy or compliance claim is
implemented by this record.

D336 bounds exact observation reads by their selected ids while retaining the
existing cutoff, latest-close, permission and worker-claim rules. Bulk history
keeps its filtered join shape. Synthetic checks compare the native reader with
archived RLS and reject policy drift, expiry and invalid complete-close pins.
See [the contract](exact-observation-reads.md). This removes unrelated history
work from native swap catalog entry; model latency, other catalog reads and
portfolio pricing remain separate costs. Walkthrough publication describes an
intended plan; it does not acknowledge browser completion. A browser completion
protocol remains deferred rather than adding a second assistant loop.

D335 replaces the floating walkthrough box with inline controls and a cursor
that aims before native presentation actions. Controls-only digests and native
swap entry avoid full-portfolio valuation for navigation. Unsaved swap setters
cover explicit structure, quantity, agreed fixed price, fixed-side direction and
memo. Dynamic book/index/curve/party selection, delivery dates, remaining payment
terms and par policy need source-bound typed adapters before assisted filling;
no financial defaults or generic DOM automation are admitted. Numerical overview
digests can still refuse oversized results and take the underlying pricing time;
controls mode is not numerical evidence. Model round trips remain part of latency.

D487 makes physical delivery records and Gas outlook Booked Sides paginated
tables, retaining the daily sources under monthly summaries. PPA workbench
periods and native detail show all server-declared months and Sides with bounded
automatic reads, explicit continuation and the selected pending-actuals policy.
The browser performs no schedule or financial aggregation. See
[physical schedule tables](physical-workspace.md#physical-schedule-tables-d487).

D353 consolidates position schedule reads behind the required managed Side
inspection contract and a registered native source. PPA and ordinary, monthly,
scheduled and cross-commodity swap positions join the existing physical readers.
PPA detail uses explicit server-declared monthly windows. New registered products
receive the shared position renderer without a UI branch. Swaps retain the
certified knowledge context on their native valuation snapshots. Recorded swap
binding cash currently exposes a retained plan with an explicit inspection refusal;
its settlement/P&L operation remains available. Adapting that ledger's evaluated
corrections and payment allocations remains work; ordinary Side PV must never
substitute for them. Started physical lifecycle admission remains separate.

D352 locally connects gas, crude and LNG to one lazy, paged Side pricing and
lifecycle inspector. Exact source/contract/fixing evidence and the native
calculation graph are available on demand. The common evaluated-row adapter is
also checked against the managed indexed gas payment example and native power
source cases. Existing PPA and swap application readers remain unchanged;
consolidating them onto this inspector requires their own bounded scope and
lifecycle adapters. Started gas booking/payment admission remains separate work.

D350 locally qualifies future gas compositions with independent physical and
indexed payment Sides, daily varying price inputs, explicit monthly payments,
native shape refusals, idempotent booking/amendment and retained worker risk.
Durable started-delivery determinations, payments and unpaid-cash measures remain
separate work. D351 shares ticket choice reconciliation and visible managed
starting values while preserving manual choices and explicit clears.

D349 implements gas amendments from the main-window Blotter through the common
deal ticket. The explicit future composition replacement profile appends a new
immutable revision, retaining original booking facts and historical views.
Started trades, legacy single-point trades and operational/facility continuity
remain outside this profile and return an eligibility reason. Unchanged terms
do not publish another business revision. See [deal ticket](deal-ticket.md).

D347 qualifies one multi-month physical gas Side through preview, idempotent
booking, ticket/quantity reads, Blotter and retained interactive/worker risk.
Composition booking shares the existing 1–1200 operating-day bound and requires
exact native monthly coverage. Whole-term fixed cash keeps its explicit payment
date and is never allocated into monthly payments. The future-delivery profile
still does not book the separate indexed-purchase paid/unpaid lifecycle.
Counterparty master agreements, credit terms and legal documents remain planned;
their ticket placeholders are collapsed and admit no financial behavior.

D346 keeps unfinished ticket features in a closed disclosure and displays supported
trade terms compactly. Native Side memberships and calculation contracts remain
unchanged. D347 closes the composition adapter coverage gap that the earlier
long-term domain checks alone did not qualify.

D345 consolidates contract prices, computed curve construction/inspection and
hourly prices in one Curves & prices workspace. Existing view adapters and
financial contexts are preserved; the shared navigation remembers the last view
and uses the ordinary unsaved-edit and request guards.

D333 makes the OTC examples explicit futures-plus-basis curves, using separate
synthetic spread assessments with a small winter premium. Ordinary graph
arithmetic and instrument PV preserve independent futures and basis risk.

D332 extends common whole-interval curve binding to mixed grids and the physical
gas ticket, with retained source/query identity and normal connected PV/risk.
The shared curve base exposes one enforced `Lookup` contract with explicit
policies and selected input evidence. Local ticket, booking, inspection and
retained-worker checks qualify the future-delivery profile; hosted publication
and indexed-purchase cash lifecycle admission remain
separate. See [curve evaluation](curve-evaluation.md).

D331 locally implements separate Henry Hub daily/monthly OTC projections and a
mixed-grid splice through existing saved graphs and exact published-source links.
The managed physical cash example now consumes that hierarchy through the normal
daily lookup and PV contracts. Explicit range boundaries do not add automatic
rollover or full historical coverage. Migration 0200, durable indexed-physical
booking/payment admission and hosted activation require their own release work.

D330 starts the Henry Hub setup with separate HHD daily and H monthly futures
curves. A disposable local example qualifies 26 daily contracts, 36 monthly
contracts and three synthetic closes through existing native pricing and retained
risk operations. D331 adds the separate OTC projection definitions and explicit
delivery-range splice retaining source lineage. Automatic rollover, full physical
booking admission and hosted load remain separate work.

D329 locally qualifies the [daily indexed physical gas cash example](indexed-physical-gas-example.md)
using shared Side payment behavior and ordinary Instrument PV/risk. Next admission
requires exact persisted relationships, authorized/idempotent determination and
allocation operations, certified historical reads, native ticket/inspection and
retained worker parity. The managed example adds no booking/payment API, schema
migration or hosted activation and does not broaden existing physical PV.

D327 connects [native physical operations to the assistant](physical-workspace.md#physical-assistant-operations).
Facility questions retain an explicit operating date and certified knowledge cutoff
without inventing a pricing frame. Native authoring and quantity changes retain
human review, current authority and retry receipts. Schema/runtime activation is
separate from local qualification.

D324 adds [delivery editor starting values](physical-workspace.md#starting-new-entries)
under the existing context, validation and publication boundaries. Sole choices
and managed suggestions apply to new entries, preserving exact saved terms.

D323 adds [delivery field definitions and contextual inspection](physical-workspace.md#delivery-setup-fields-and-context).
The separate assistant setup reader must reuse native catalogs and context;
reviewed guidance can reuse existing immutable page-prompt revisions. Conversation
history alone is not verified expertise and must not supply missing financial terms.

D322 locally consolidates the physical screens in one Operations workspace.
The [workspace contract](physical-workspace.md) records implemented consumers and
scope. Region classification and broader facility allocation mappings remain
subsequent work; neither is inferred from the shared navigation.

D321 adds an opt-in [synthetic gas basis demo](gas-basis-demo.md) with explicit
benchmark/basis dependencies, dated history and whole-plan final-input adoption.
Accepted quantities retain exact allocation links under a separate strict policy;
source corrections require an explicit acceptance change. Migration 0197 and
hosted activation remain separate from local qualification.

D316 makes displayed versions follow the shared As of date and knowledge cutoff;
exact backend history and retained financial pins remain available. See
[contextual version presentation](contextual-versions.md) for implemented consumers
and historical limits.

Status: design baseline approved for implementation on 2026-10-16. Milestone 0 is
complete. The broad product milestones below remain incomplete; the bounded
capabilities described here have their own implementation and verification records.

The [assistant digest and walkthrough extension](assistant-walkthroughs.md)
(D312–D315) is approved for local implementation. The bounded digest is locally
qualified together with selection asks and bounded presentation walkthroughs;
see the implementation contract for supported native controls and literal fills.
D319 repairs native New trade/future/swap navigation and issues bounded workspace
page handles under `turns_v14`/migration 0196. Entry discovery reuses existing
operations; swap term filling and automated booking are not added. D320 releases
busy ownership after a failed control refresh in main/live/pop-out actions and
keeps walkthrough Stop available during native reads.
Unsaved draft/close-out/request counts lack server-readable identities and remain
explicitly unavailable; a concrete pointer-backed consumer must precede any store.
Keep requires source-bound read artifacts and an exact existing Blotter/risk
definition mapping. Current prose tables have no source-bound read operation/input
identity and `show_card` has no artifact consumer. Keep is deferred until that named consumer
and exact definition mapping exist. Unmappable reads remain unkeepable; no generic
artifact store is planned. Additional ticket/editor field adapters and pivot column
layout controls require their own explicit capabilities and checks. Outside browser
agents need separately enforced agent identity/delegation (O29). Generated pages and model-call prefetch are excluded.

D297 separates physical reference choices from pricing coverage in crude, gas
and the existing physical PPA consumer. Crude entry has individual master fields
and derives its unique pricing mapping in the backend. Missing or overlapping
mappings refuse; retained trades keep their admitted source. Migration 0173 adds
the final booking guard and needs a separately qualified release. Standalone
physical power dimensions and fee catalogs remain subsequent work. The next
[physical LNG cargo and saved Incoterms slice](physical-lng.md) is authorized and
implemented and locally qualified; schema release and production mapping
activation remain separate. See
[the entry contract](crude-delivery-setups.md#physical-reference-entry).

D301 completes the guided parametric setup: visible editable defaults, automatic
history preparation, no time entry, explicit official-close/alternate price-type
priority, aligned-factor coverage grids and switchable matrix graphics. End-of-day
sampling retains exact local windows and knowledge fences. Migration 0180 needs
a separately qualified schema rollout; see the [walkthrough and contracts](risk-factor-history.md).

D289 adds the [Risk results workspace](risk-workspace.md): Risk-owned setup,
shared sensitivity ladders/heatmaps and drill-through, visible incomplete coverage,
retained report links, and multipart submission recovery. The bounded recent-job
directory remains separate from the D299 completed statistical-report archive.
Delta-normal, full-PV historical and full-PV Monte Carlo VaR/ES are implemented
below. PCA / hybrid qualification is implemented in D308 and explicitly selected
Hybrid Monte Carlo valuation in D311. EVT and an operating rolling-backtest
workflow remain subsequent increments.

D294 adds temporary maximize/restore to every Blotter pane, a shared searchable
portfolio/book picker in Blotter and Risk, and personal saved-view sidebar pins
in place of fixed physical-product shortcuts. Membership comes from the bound
directory; managed scope resolution and existing saved-view persistence remain
unchanged. See [the workbench](blotter-workbench.md#panes-arrange-resize-collapse).

D291 adds the [managed joint-scenario and mixed-derivative boundary](joint-scenario-risk.md):
bounded named sibling shocks, exact full-PV loss, selected cross-gammas and explicit
half/nominal/double step diagnostics. D295 integrates typed HTTP admission,
durable worker replay and graphical scenario/Greek reports in Risk and Blotter.
Migration 0172 needs a separately qualified schema release.

D296 adds [aligned dated-factor history](risk-factor-history.md) (R3): complete
held-factor union, certified correction/knowledge selection, captured calendar
closes, exact common adjacent-session changes and explicit coverage diagnostics.
Risk prepares, graphs and reauthorizes exported manifests for the shared
portfolio/book/trade scope. Owned development data supplies 250 weekday closes
without changing factor identity. This bounded read adds no persistence table or
worker. D299 completes R4 covariance/delta-normal VaR/ES and the statistical
archive/read contract; D305 completes the bounded R5 full-PV historical estimator,
report/archive/comparison and initial frozen-forecast rolling fixtures.

D292 adds [individual trade selection in Risk](risk-workspace.md), following
portfolio → book → trades. Backend filtering precedes valuation, and retained
reports, worker replay and graphics preserve the exact subset, including all
bindings of each selected trade. Migration 0169 requires a separately qualified
schema release. This increment does not add a statistical engine.

D284 adds [workspace assistant operations and page guidance](assistant-workspace.md):
discovery, reads/previews and separately human-approved commands, immutable page
prompts under a delegated permission, and operational turns without financial-data
authority. Migrations 0162–0164 require a separately qualified schema release.
Existing versions need explicit tool configuration/publication and user consent;
their authority is not silently expanded. This supersedes D260's direct draft-save
exception and does not complete the wider scheduled/external-agent milestone.

The bounded D283 verified-admission operation now connects published date-list
mappings to draft contract construction or identical retained-contract reuse.
Admissions have exact source/context relationships and independent certified
knowledge times. Migration 0161 requires a qualified schema release; native-curve
editing, automatic consumer migration and primary-revision cutover remain work.
Private installation seeds are maintained outside the public repository.

The D285 [manual-entry update](deal-ticket.md#manual-entry-across-native-products-d285)
removes PPA wizard navigation, shares side cards and supported add-side controls
across native sided products, and offers dated futures contracts with a contextual
curve price. Native authorized operations and financial contracts remain in use;
migrating these products to the common description and joint schedule remains work.


Gas may use an explicitly configured independent market/reference selection;
this keeps physical location setup separate from the primary power and financial
inputs without rebasing their source identities or feeds.

D269 adds the local [physical gas booking slice](physical-gas-side.md): fixed
contractual delivery, independent consideration and optional usage fee, shared
retained executable schedules, and an authorized preview/book/reopen ticket.
Shared curve groups, point price adjustments, dated direct-meter schedule attribution
and configured per-unit tariffs are wired into that bounded profile. The
Gas delivery setup editor saves immutable drafts, previews resolution/coverage and
publishes versioned economic settings; saved trades retain their setup pins. Usage fees
have independent pay/receive directions. The fixed-quantity composition ticket now adds independently directed physical
and cash/fee sides, exact fuel links and retained per-member quantity ratios. The
[daily quantity workflow](physical-gas-daily-quantities.md) adds trade-owned daily
revisions, retained-grid reconciliation and explicit quantity-input selection. The
[performance checkpoint](gas-quantity-performance.md) adds bounded batch selection
and demand-loaded history. The common Blotter now includes gas positions, exact
retained terms and contractual PV alongside futures, swaps and PPAs. New trade uses
one product panel and each product’s existing authorized booking operations.
Physical gas entry uses the description-driven [deal ticket](deal-ticket.md); booked
daily quantities are recorded in **Scheduling → Physical operations** as separate
operational revisions. Interactive and retained portfolio risk include fixed
contractual gas through the common PV and shared market-factor operations (D287).
Manual nominations/acknowledgments, schedule adoption, statements and imbalance
agreements are now implemented in [gas operations](gas-delivery-operations.md).
Bounded [final daily cash determinations](gas-cash-billing.md) support fixed-price
delivery components and corrections. Broader physical completion, operational PV,
invoicing/payment execution and automated-close gas admission remain work. D347–D350 subsequently add multi-month
composition booking, future replacement amendments and independent indexed
consideration through the existing FloatingSide. These preserve contractual net
MTM and do not admit started-delivery cash lifecycle operations.
The first gas composition gate now supports fixed contractual memberships and
quantity links. Transport eligibility, allocation splits, operational inputs and
ordered paths require their own behavior;
see the [field contract](physical-gas-field-contract.md#reference-identifiers-valuation-and-composition).
Park-and-loan and swing rights are required gas profiles beyond this fixed-volume
slice. Their [acceptance gates](physical-commodity-test-plan.md#park-and-loan-and-swing-rights)
cover linked advance/return obligations, trade-owned outstanding balances and
fees, quantity elections and remaining-rights valuation. The standalone gas
ticket implements the D457 swing profile with retained daily elections.

Deferred TODO: delivery-relative monthly price-contract offsets on the explicit
price-reference binding. January delivery with offset +1 selects the February
pricing contract while preserving January delivery geometry and quantities.
Booking must retain the exact selected contract and qualified fixing treatment;
missing or ambiguous matches refuse. No executable offset field is admitted yet.
Valuation-relative rolling selection remains a separate convention. Operational
quantity valuation takes priority over this deferred feature.

D253 unifies dated and interval payments on whole-term FixedSide/FloatingSide,
with parameter-only schedules and one structural/evaluated row contract. PPA
references compile to bounded monthly graph columns for affected-only scenario
reuse. [Side schedules](side-schedules.md) records the exact oracle, bounds and
rebooking boundary. D258 retains every logical pricing row, edge, typed binding and named root in
PostgreSQL; loading and atomic staging/publication are under local qualification.
[Evaluation](side-plans.md) defines the accepted trial contract. Migrations
0123–0127 require a schema release. PPA entry is available in the common New trade
panel; the dedicated PPA page remains for its existing workflows. A private
from-zero pilot seed remains separate work.

An archive-and-rebook cutover retains a certified trading-history boundary and
the display-reference high-water marks. Earlier trading contexts refuse
explicitly; market and reference history are unaffected. Qualification includes
exact boundary retries, current-authority checks and historical incomplete-prefix
refusals before a release can use this boundary.

The D252 report amendment lists missing or unsupported retained PPA schedules as
**Needs rebooking**, retains healthy position values and leaves affected complete
totals unavailable. Admission removes the former per-trade full-preparation retry;
direct valuation/risk, corruption and current-authority failures remain strict.

The compact D258 trial retains native calculations as typed vector operations
over exact grids in stock PostgreSQL, rather than expanded cell-operation rows.
The [standalone experiment](side-block-experiment.md) qualifies bounded arithmetic
and storage workloads. Application parity, complete HTTP workload measurements
and the development cutover remain in progress; no columnar extension is used.

The 2026-10-29 D258 amendment requires booking to retain the complete executable
schedule for all Side families. The next common execution path loads it directly,
resolves dynamic inputs concurrently under one committed context and immutable
scenario, and exposes context-based row states. No booked read regenerates a
schedule or compiles a replacement execution graph. This remains implementation
work, delivered in small reviewable commits; the existing qualification records
do not establish completion of this amendment. See [the execution contract and
checks](side-plans.md).

The [executable storage checkpoint](booked-side-programs.md) connects booking to
an immutable program artifact and adds an authorized direct loader. Migration
0129 requires explicit rebooking. Production input adapters and switching booked
pricing to that loader remain separate integration steps; this checkpoint alone
does not remove the existing read-time valuation preparation.
The next managed source checkpoint binds stored columns to the existing dated,
native quantity/price and discount resolvers under an exact graph context. Its
API metadata decoder resolves qualified fixing publication times without Side
terms. Native contribution coverage and managed instrument-owned quantity connections
now have focused execution checks. Booking-time cell mappings and their authorized
direct loader are implemented under migration 0147, with explicit rebooking
required. PPA booking verifies sealed identities against persisted members before
commit. PPA and swap execution metadata load directly from typed headers,
including exact factor/native-unit conversion and period-allocation checks.
Migration 0148 applies booking-time publication identity checks to swaps.
In-memory source receipts and bounded dated custom-output scenarios have managed
checks. Durable receipts, production input concurrency, broader custom-output
integration and the booked portfolio/worker cutover remain work; these checks do
not establish readiness for that deployment.

D261 adds a bounded daily-observation consumer of exact dated futures contracts
to scheduled swaps. Booking materializes selection results; later sampling retains
the selected contract and observation instant. The
[scenario matrix](observation-price-scenarios.md#bounded-source-consumer) records
the explicit policies, backend-connected ticket authoring, retained interactive
and queued risk, and financial cash settlement. Automated-close source evidence and
broader source combinations remain work. This consumer does not complete the
general booked-program cutover.

D229 integrates PPA bindings into the common blotter and interactive/queued
portfolio risk, with an explicit pending-meter policy and distinct value measure.
Heat-rate examples use the existing typed factor contract and independent
floating-side schedules. See [demo instruments](demo-instruments.md) for the
implemented contracts, synthetic preview and bounded verification.

D224 adds typed asset and rate curve evaluators and an explicit saved lookup
operator in the existing custom-curve graph. Exact prices, interpolation and
scenario dependencies share the connected evaluator; payment discounting uses
`RatesCurve`. See [curve evaluation](curve-evaluation.md) for policies, consumers
and bounded scope.

D218 implements the common managed Trade/instrument-binding model and typed
instrument PV entry point. Existing futures, swap and PPA portfolio adapters use
the shared projection. The bounded managed forward contract reuses existing sides;
new persisted forward booking and futures settlement PV remain separate work.
See [unit instruments and trade bindings](instrument-contracts.md).

The interval-data foundation (D212) shares exact UTC grids and masks between TOUs,
schedules and compact value columns. Shaping and PPA quantity preparation retain
exact arithmetic, revision lineage and explicit missing-data behavior. Hourly
pricing is a Curves & prices view; the reusable interval-data widget separates
presentation and optional refresh from financial-context selection. See
[interval data](interval-data.md) for implemented consumers and measured limits.

The local custom-curve workspace implements typed visual graphs, formula
roundtrips, exact multi-date sampling, explicit date/schedule references and
separate save/publish operations (D161). Prompt, inclusive daily-forward BALMO
and per-tenor historical-average templates have executable synthetic consumers.
The D186 cutover uses one connected evaluator for ordinary curves, basis and
custom recipes. `weighted_contracts` connects multiple named source ports with
exact persisted member weights and explicit `signed_sum_v1` or
`normalized_weighted_mean_v1` aggregation. The visual/formula workbench edits this
contract; formulas compile only in the backend. SQL panel execution is removed.
[Custom curves](custom-curves.md) records the supported policies and limits.
Graph cards distinguish backend output types from financial curve kinds, with
separate dated-contract icons on exact member rows (D259).
D391 adds `contract_observations` nodes that average contract positions over
calendar or trade months; their curves have the kind `observation_formula`.
Published recipes supply explicit monthly indexed swap projections through
booking, portfolio and retained-risk operations. The editor offers compatible
published outputs from the authorized backend catalog and preserves the selected
exact version/output through amendments. Daily indexed projections can map each
unfixed reset to one computed output with the same exact delivery interval.
D262 adds raw component history for relative selections and exact weighted
contract mappings, with explicit sampling windows and retained roll jumps.
Cross-revision rolling histories, arbitrary output replay, adjusted roll series
remain work. D299/D305 supply native covariance and historical VaR through
explicit captured raw dated-factor inputs, without implicit output replay.

Published custom curves also act as reusable sources in the same visual/formula
workbench (D187). Explicit version/output FKs import the complete parent panel
under the same resolved context, keeping graph edges and transitive native sample
pins through booked PV and retained risk. Shared ancestors prepare once per
operation; cycles, more than 32 published-source edges per path or more than 256
exact versions reject. D193 adds signed/normalized weighted combinations of these panels under explicit
exact-delivery alignment. A guided composer builds the same graph as the advanced
visual/formula editor. Agent catalog/preparation tools use shared backend reads and
hand an unpriced proposal to the ordinary editor only on explicit Review.
D260 adds one agent write, a custom-curve draft saved through the ordinary Save
under the person's authoring permission, within a new curve or the assistant's own
draft in the same conversation; migration 0128 is its database groundwork, and the
tool ships in runtime set `turns_v9` (after `turns_v8`, reserved for P42), recording
its successful step in the draft's own transaction.
Historical resampling, interpolation and conversion remain work.

The managed [connected calculation engine](connected-calculation.md) (D182–183, D186)
adds compact dependency plans, nested sparse scenarios, bitemporal logical-to-exact
bindings, rational means/baskets, rolling selections and resolved schedule
connections. Parallel, explicit point, whole-delivery bucket and dated-contract
targets distinguish primitive quote shocks from computed-output offsets. A
synthetic consumer prices through the common instrument PV contract. The
[kernel benchmark](connected-graph-benchmark.md) exercises up to five million
connections; rich financial compilation, database context loading and production
throughput are not qualified by that integer workload. The saved managed recipe
adapter now retains its exact graph, calendars/schedules and multi-date source
pins through monthly swap PV, shared portfolio risk and the retained worker.
Historical samples are frozen; current inputs retain explicit live quote exposure.
The HTTP/UI risk catalog offers primitive quote and computed-output coordinates,
contract/point/parallel/whole-delivery-bucket targets and nested stresses. Portfolio
risk uses one HTTP operation family; legacy futures-risk routes are removed.
Migration 0080 admits only `custom_curve_recipe_v2` and refuses existing saved
recipes pending explicit reset/rebooking. Migration 0081 retains graph manifests
and typed scenario axes, and refuses any retained old jobs, including completed
ones, pending an explicit operator archive/reset before installation. These are
schema cutovers, not silent conversions of retained history.
Interactive preparation reads visible source-revision history and compiles source
topology without evaluation. `SourceCompilations` and `DeclaredSourceNodes` report
that work; the futures materialization build is still separately counted.
Historical query pushdown, broader
live-feed selection policies, financial workload qualification, volatility and correlation
scenarios remain work. Graph propagation within a pinned scenario is implemented. Explicit
[live corrections](live-calculation.md) advance successive certified header
contexts through committed notifications, with existing backend screen reads and
bounded numerical memoization. An existing scenario/job remains pinned; live
clock advancement and observation/contract rolling policies remain work. See the
[cutover prerequisites](connected-calculation.md#adopting-the-schema-cutover).
All calculation behavior stays in the backend.

Persisted custom-curve activation (D189) selects a complete effective timeline at
the certified knowledge cutoff, then an exact published output for the effective
date. Authoring requires current publishing authority and expected-revision
concurrency; gaps are inactive. The workbench supports timeline replacement and
effective preview through the existing evaluator. Exact booked/job references
remain independent of activation. Native-curve activation, resampling and
interpolation of published panels, and histories crossing market revisions remain
separate work.

The header's As of calendar qualifies available exact snapshots through the
managed backend (D162), including all inputs of a custom graph's history window.
It disables unavailable dates, preserves the user's display zone and requires an
explicit choice among multiple closes or saved versions. Changing only the
snapshot preserves the active custom graph and clears its old calculations.
Built-in availability reads all offered snapshots' exact pins without loading
unrelated observation history. Custom graphs retain the broader historical
read needed by their selected history and correction policies.

The [verification workflow](verification.md) now defines a single local/CI command
covering the existing managed, frontend, database and browser suites. The complete
command passed for the D186 cutover on the Ubuntu 24.04 hosted runner on
2026-10-22; verification records the exact source and runs. Production deployment
remains unqualified.

CI dependency acquisition has its own [cache qualification](ci-dependencies.md):
locked NuGet/npm caches, verified stock PostgreSQL packages and corresponding
sources, offline installation and a GitHub cache miss/save/restore/hit check.
These checks preserve the ordinary matrix and release gates.

D405 separates shared behavior checks from integration preparation and selects
conservative path consumers for pull requests. All existing full-gate commands
remain required. Master publication keeps the same-commit gate, except for a
documentation push that shares the runtime inputs of the last verified push. Managed runtime feature
selection and coverage-derived dependency analysis remain future work. See
[CI impact selection](ci-impact.md) for implemented boundaries and qualification.
Gas native, browser and preview consumers run as three independently prepared
jobs to keep the existing complete workload within each job's time budget.
D528 (local branch) runs a job's checks in concurrent lanes, each in its own
prepared copy of the checkout. With three lanes one hosted full run passed in 40
minutes and the next timed out four checks, so CI uses two; a hosted run with
two lanes is pending, and
splitting the longest single checks and narrower path selection remain future work.

The default public page, `robots.txt` and hosted gateway route contract are
available separately from the authenticated workspace (D163, D520), including
optional operator `sitemap.xml` and `pages/` subpages, 404 answers for unknown
paths, and `noindex, nofollow` on `/auth` and workspace routes. An owned nginx
check exercises static routes, native application routing and a synthetic
sign-in upstream. This is gateway routing qualification, not verification of a
real installation's identity service or authorization. Landing/gateway
activation remains an explicit operator step outside automatic
application-image updates.

The implemented trading workspace now has a shared Blotter with individual trade
rows, managed pivots, account-saved layouts, exact-data exports and shared charts.
Eight synthetic weekday futures bookings cover the four standard market frames.
Immutable futures contracts are shared directly by curve consumers and trades across books.
Typed execution P&L and deterministic base/up/down open sensitivity are implemented;
daily/final settlement, variation-margin transitions and generic futures PV remain
unimplemented. Quantities, quote scales, numerical policy and exact inputs stay in
the managed backend.

Futures execution admits explicitly qualified candidate terms under D158. Actual
first-trading timestamps can remain unknown when only a source date exists; an
exact-version policy supplies a separate supported boundary and selected price
source/role. Missing/conflicting policies, wrong sources/roles and inconsistent
or ambiguous clock boundaries reject. This does not enable official settlement,
variation margin or delivery. Public migrations 0038/0039 remain immutable
history; migration 0040 converts uniquely qualified retained admissions to generic
policies without changing native source facts. Their original source-prefix/hash
restrictions apply only to that legacy conversion. Existing installations require
a separately qualified schema release.

The shared managed valuation path is implemented (D145–148): risk creates
immutable scenarios and compares returned book/holding values. Instruments own
unit pricing and report factors through `MarketFactors(context)`. Books apply
external quantities and execution bases; summary reports compile exact net
quantities/costs once per book/unit. No optional quantity-scaling flag remains.
Market factors are exact dated references returned by instruments, checked against
complete pinned declarations and deduplicated by books. Generated-close automatic
bumps follow the selected holdings, including hedged upstream dependencies. The
interactive catalog also exposes eligible unheld live quotes in each prepared
market, compiled as lazy graph leaves; these yield explicit zero exposure for
unaffected holdings. All-in marks never acquire inferred upstream dependencies.

Nested immutable quote/output stresses and retained interactive portfolio jobs
are implemented locally (D178–183, D186). The same resolved header context supplies user and
worker calculations; child scenarios preserve parent values. Independent workers
share a fenced PostgreSQL queue, and an optional Swarm artifact describes their
placement. Single-run sharding, distributed reduction and real-cluster failure
qualification remain work. See [risk engine](risk-engine.md).

The 50,000-position Release [benchmark](risk-benchmark.md) covers repeated and
5,000-distinct unit values, actual futures execution-P&L, and actual swap PV through
four gas basis edges and two power basis edges with 216 independently shocked
monthly factors. Independent tests cover exact offsets, nonlinear zero-delta
values, quantity/price conversion invariance, dependency access fences,
conflicting bindings and cancellation. Streaming book summaries retain one factor
pair at a time and expose unit calls, reuse and quantity applications.

This qualifies the managed calculation path, not production throughput. The
interactive portfolio API and generated pilot-close worker share the retained
futures-and-swaps adapter (D169, D181), with separate futures execution-P&L and
swap-PV measures. The interactive operation covers the current mixed books and
their explicitly pinned supplemental market revisions. Its exact rational holding
and book outputs preserve nonterminating amounts without rounding and keep rate
inputs fixed under commodity price scenarios. Typed source arithmetic retains its
explicit 18-decimal-place representability checks; connected rational graph/PV
arithmetic does not remove those source contracts. Working-decimal output still
rejects unrepresentable results. Booking database bounds, large historical reads,
serialization/concurrent service load, broader instrument implementations,
rate/volatility shocks and complete futures settlement PV need separate
implementation/qualification. The earlier benchmark does not measure the new
worker, publication or report-read path.


Temporary futures and swap editors expose Price and Risk before booking. Trade
parties and book membership are required only for booking. The backend converts
explicit typed quantities against the selected pricing reference revision; it
rejects unsupported or inexact decimal conversions rather than choosing a rounding
policy. Price returns a pinned historical context reused by Risk. Draft risk
requires `RunDealRisk`, distinct from book-wide scenario authority, and reprices
the same instrument under immutable shared one-trading-tick quote scenarios.
Only declared live quote lineage is shocked; all-in marks acquire no inferred
upstream exposure. Interest rates remain fixed. Results retain exact rational
base/up/down cash, delta and gamma, including nonterminating daily-average
sensitivities. The UI formats those results through backend amount formatting,
clears them when terms/context change, and never books a trade as a side effect.
Swap drafts report PV; futures drafts report execution P&L and open exposure.
That original draft-price milestone did not implement variation margin. The later
[native futures lifecycle](lifecycle-delivery.md) implements supported VM,
settlement corrections and surviving cash; portfolio IM and collateral methods
remain under the proposed margin plan above.

Simple futures contracts are leaf instruments keyed by the exact futures-series
primary key, independent of the curve recipe. Explicit pricing bindings retain
selected curve/member and quote policy. D417 requires every other financial
product except exchange-traded options to use concrete Side composition with
nonempty immutable memberships; fixed/floating swaps are one existing consumer.
Fused exact aggregation preserves final arithmetic and trade-owned
quantities. Migration 0019 preserves historical UUID aliases and pricing bindings;
new future bookings create neither a side nor a wrapper definition.

Latest-head futures booking amendments append immutable versioned trade states.
They require explicit reason/effective time, current authority and expected-head
concurrency. Historical and superseded states remain read-only; arbitrary insertion
into earlier history, settlement and general lifecycle execution remain work.
Readable trade/instrument references survive amendments, book moves and definition
reuse. They appear in new table layouts, the editor, exports and risk input receipts;
existing saved layouts retain their choices. The header distinguishes working
knowledge, historical views, selected price date and actual today in the user's
zone. Power TOUs and Reference data are under Settings; visible branding is LeanETRM.

Trade owns events, TraderId, TradeDate, counterparty, memo and legal entity.
The backend assigns trader to the original authenticated human workspace member,
TradeDate to the UTC booking date and execution time to persistence time. These
facts are read-only and survive amendments. Memo and exact-version parties remain
editable trade terms. Shared presentation renders Trade Terms above the product
editor and its sides; quantities belong to instrument bindings. Instruments
remain unit definitions with separate unit-aware Quantity values held by Trade per
instrument binding. Reuse the existing project-owned Quantity, Money and UnitPrice
contracts backed by ExactDecimal; external quantities live outside the instrument
definition.

Versioned marked economic fields now define managed instrument/side identity.
Request-local loading and swap unit-value reuse consume the canonical keys;
atomic database uniqueness independently retains one definition across bookings.
Trade quantities, attribution and parties remain outside economic identity.
Futures SeriesKey is marked and matches the exact series primary-key columns;
LotSize is resolved from those immutable terms. Fixed-side quote references now
participate in keys, and floating sides separate contractual curve/observation
configuration from resolved pricing bindings. Swap discounting remains marked.
Lookup and uniqueness use typed primary/candidate keys; managed digests remain
calculation aids rather than database authority. Observable/factor identity is
separate from full contract equivalence. Later implementations cover
[listed futures options](futures-options.md), [heat-rate calls](heat-rate-call-option.md),
[bounded physical power booking](power-curve-composition.md) and
[parametric VaR and covariance](parametric-risk.md). Cross-revision
forward-observable normalization remains open.

New swap entry no longer accepts a manual first-fixing boundary (D165). An exact
sealed index schedule supplies dated publication instants and actual-series/source
bindings. The valuation path combines final, exactly pinned actual fixings with
remaining projections under unchanged observation weights. Due missing fixings
are structured errors. Actuals retain frozen lineage and cannot become live quote
risk. The later D264 executable cutover refuses obsolete projection-only
contracts instead of supplying compatibility pricing; retained facts remain
auditable and incompatible contracts require explicit rebooking. New raw/manual
boundary writes are closed. Every bundle, including the separate
daily swap bundle, prices its snapshot's exact pins; a corrected actual needs a
new snapshot or a certified cutoff (D172). Public fixtures are synthetic. Real
publisher schedules, peak-product observations and licensed actual data ingestion
require separate qualification. The bounded enrolled financial-swap
[settlement lifecycle](swap-settlement.md) now supplies determinations, corrections,
cash recording and P&L reconciliation; it does not implement futures margining.

Managed multi-year monthly pricing uses whole-term fixed/floating sides with
explicit monthly periods, preserving exact per-payment lookups and DFs. Per-month quantity, an
equal-month allocation of total quantity and a calendar-day-weighted allocation
are explicit versioned choices; rational allocation precedes external trade
scaling. Independent 10/30-year price, discount and shared-trade shock checks
qualify this managed consumer (D170). Retained recurring booking has its own
quantity-schedule and storage bounds.
Interactive and generated-close operations retain mixed-product reports through
the common portfolio path (D169, D181). See [pricing lookups](pricing-lookups.md).

Financial gas and power swaps now have local booking/amendment operations, a
shared trade blotter and an editor with independently valued side tables. The
booking model supports one whole delivery month, a single monthly index or the
five existing daily observation/weighting modes, independently generated payment dates and explicit currency-default
or no discounting. Daily resets aggregate into one monthly floating payment;
retained exact lookups, cash allocations, DFs and PVs are inspectable. Four explicit
weekday dates have synthetic monthly/daily gas and power examples.
Each side now selects either a period-end day lag or a day of the following
month, with explicit day basis, short-month behavior, date adjustment and exact
calendar where consumed. Generated date-only rows retain the rule evidence.
D403's per-purpose calendar controls require explicit published selections.
The shared-selection action expands concrete bindings; product-owned bindings
remain locked through validation and refresh.
New entry has commodity-filtered indices/units and separate reset-frequency and
averaging-method fields. Earlier manual-date revisions remain inspectable without
inferred replacement conventions; amendments must select the new rules explicitly.
If a selected exact quantity reference becomes unavailable, entry clears the
numeric quantity before initializing another working unit. It never reinterprets
the retained number in that new unit.
The swap editor can resolve published schedule symbols against its exact retained
context, review the source version/occurrence and apply a literal delivery date.
Suggestions obey that same cutoff. Payment-policy choices come from the backend's
typed supported conventions; reference choices remain database-backed. The standard
local example uses USD from the currency reference table with synthetic prices.
Shared tables now guard row activation during selection/scrolling and use a single
scroll container for schedule inspection.
Calendar-based rules retain an exact observation calendar and any required
outside-month guards. Quantity weighting retains a positive typed quantity for
each daily observation. Shared compatibility and schedule generation serve
authoring and submitted terms; original target applications are the rows valued
and inspected. Migration 0102 supplies normalized immutable authoring and shared
atomic booking. D253 replaces that earlier one-payment side shape with
whole-term parameters, including the single-period case.
Independent pricing windows, explicit zero weights, delivery blocks/events and
paired observations require separately qualified versions. D261 separately adds
the bounded [dated-contract observation consumer](observation-price-scenarios.md#bounded-source-consumer).
D214 adds explicitly versioned recurring
monthly financial-swap payments and quantity schedules; see
[quantity contracts](financial-swap-quantities.md) for qualified bounds.
Bounded physical and virtual PPA capabilities are documented below.
Draft swap quote risk supports unresolved
observations; final index fixings remain frozen inputs.
FixedSide and FloatingSide now independently generate and value their own
schedules through Side.PV. Each side owns all its periods directly;
payment/delivery dates and DFs can differ by period. Side results retain normalized unit
quantities, lookup terms/weights, prices/lineage, exact cash/PV and discount
construction evidence.
Instrument.PV only sums membership-signed side PVs under one full context; trade
quantity scales afterward. D214 retains explicit recurring periods through a new
scheduled contract. The browser inspector exposes valued payment and reset rows;
enrolled trades also use the D215–D216 settlement and P&L operations. Options
retain explicit sibling references
and distinct base/final valuation modes; the exercise-control accounting choice
in O13 is still open for options embedded in an instrument. Listed American options
on NYMEX futures are standalone instruments with their own model and lifecycle
(D288, [futures options](futures-options.md)). A listed product may instead state
European exercise, valued by a Black-76 formula under its own policy member (D449).
The D210 entry refinement places visual instrument cards between trade details
and side forms. A selected versioned template populates empty side terms;
commodity and market selections remain explicit. Each floating side owns its
commodity filter, and New Trade offers the existing PPA workflow. Cross-commodity
swap valuation remains outside this refinement.
The instrument editor uses vertical side fields, separated from trade-level
booking terms. Future multi-side editors align corresponding fields; delivery
start/end and currency may initialize only unset counterpart fields during entry,
without a copy button. Each value stays editable and later changes do not overwrite
the other side. Fixed/floating entry is implemented; persistent cross-side linking is not.
D494 selects broker commissions on futures and futures-option executions as the
first fee consumer ([execution commissions](execution-commissions.md)); its
status table records what is built. Other fees remain deferred: grouped-position
fees need explicit calculation scope, periods, netting, tiers and allocation.
Expected charges, statement evidence, adjustments and payments remain distinct;
missing fee coverage is unknown. No unsupported fee controls or assumed rates are exposed.
Reconciliation reporting and published closes follow supported financial/lifecycle
contracts. Existing execution-P&L diagnostics remain gross and exclude fees;
D496 reports commissions beside them as unpaid and paid amounts per currency.

Amount precision is now scoped to shared current deal presentation, with separate
trade/fixed/floating role policies and optimistic version checks. The Profile
precision fields are removed and old browser values are ignored. Futures prices
retain tick-derived decimal formatting; calculation precision and contractual
cash rounding remain explicit, separate policies. These controls persist on the
deal's role, not the reusable economic side identity.
Money/Quantity/UnitPrice
support formatted text with exact-reference labels. Reference data includes a
quantity-conversion consumer over common energy, power, volume and mass units;
exact ratios and final explicitly selected rounding stay in the managed backend.
Physical gas heating-value, density and power-duration conversions remain separate
future consumers. Supplemental unit catalogs preserve existing market/trade pins.

The standalone [power TOU preview](power-preview.md) now connects editable masks
to actual selected curve contracts and synthetic flat settlements. It qualifies
current-input calculations, explicit clock captures and fixed-MW integration.
The separate Power TOUs authoring workflow publishes immutable versions under
the exact reference-clock and historical-visibility rules; see
[the implementation record](implementation.md#role-tailored-workbench-and-reference-driven-choices).
The bounded collected-interval HTTP consumer now connects explicit curve/source
associations, one operating day and a certified price cutoff to the same typed
settlement arithmetic (D171). It supports interval MW with explicit shape and
already-shaped interval MWh, preserving source batches and UTC/DST identity.
Published-final fixing admission, booked cash obligations and payment remain work;
see [the consumer contract](power-preview.md#collected-interval-delivery-value) and
[the broader settlement design](settlement-plan.md). The browser's original flat
synthetic example retains its meaning.
The proposed [PPA design](ppa-design.md) (P40) orders the next power work as
audited interval series, interval curves with explicit block shaping, PPA booking
and valuation from reusable physical and financial sides, then PPA settlement on
the settlement design's lifecycle. The first two are implemented: audited interval
series (D173: store, authorized HTTP routes, screen and 20-year benchmark in
[the implementation record](implementation.md#audited-interval-series)) and interval
curves (D174: marked and block-shaped interval prices, actual/projected resolution and
explicit aggregation, with reads and a screen, in
[the implementation record](implementation.md#interval-prices-curves-and-block-shaping)).
Neither has a historical session mode. The locally implemented phase C slice 1 (D194)
adds exact rational quantity-times-price, shared prepared interval-price resolution,
explicit live balance blocks, opt-in frozen anchors, shaped collected actuals and the
qualified period-fixing consumer. Slice 2 (D195) adds sealed asset/source/location
definitions, exact forecast and meter quantities, explicit meter deadlines,
multi-asset normalization, daily accreditation, contract profiles and anniversary
compounding, with authorized quantity preview routes. D196 subsequently settles
R1/R2/C7 for the managed slice 3 consumer. D197 accepts R3’s exact-pin and
whole-operation incompatibility policy; slice 4 implements durable bookings and
the bounded base-valuation API.
Checkpoint evidence is separate from product scope:
D196 accepts native delivery coverage, whole-month capacity pricing and explicit
outstanding-value measures for slice 3. Managed side schedules, composition,
valuation and coverage-aware risk reuse passed Checkpoint B: independent exact
oracle comparison, measured full-term/segmented reuse and adversarial review.
Slice 4 adds exact typed booking storage, atomic lifecycle operations, R3 complete
scope admission and HTTP base valuation. Request-owned immutable validated series
indexes remain the only performance optimization; secondary optimizations remain
proposals. Slice 5 (D199) adds guided PPA booking, amendment/termination, a blotter
and bounded read-only inspection through the capability catalog and authorized API.
Physical and virtual booking, retained payments/holdings, overdue measures, repeated
DST hours, revision refusals, duplicate recovery, mobile layout and enlarged-fixture
navigation passed browser checks and independent review. Slice 6 (D200) adds a
read-only existing-close book-risk operation, typed persisted receipts and worker
operation gates. The full synthetic gate, independent adversarial review and all
15 managed benchmark samples passed. D201 subsequently qualified renewable
completion and recovery for an actual ten-year hourly risk workload beyond 120
seconds, preserving admission pins and the overall deadline. Other large books
have not been qualified end to end; legacy generated-close leases are unchanged.
Optional generated-close cutover and settlement remain later work. Qualification and measured HTTP limits are recorded in implementation.md;
service availability is not production or concurrent-load qualification.
The next quantity entry contract supports explicit total MWh and flat MW choices.
It must retain side delivery/allocation rules and typed generated quantities,
preserve total energy through interval allocation, and reject missing conversion
context. The unsaved preview now provides total-MWh entry with explicit flat-rate
allocation and exact interval quantities alongside flat-MW integration. Independent
checks cover DST, TOU/holidays, signed quantities, conservation, incompatible
references, cash rounding and overflow. Booked-side rate integration remains work.
Legal-entity/counterparty editors now append immutable versions through separate
party permissions, with retained history, optimistic conflicts and safe retries.
Immutable booking facts now reference actual scoped human users and preserve
the original captured booker across account changes and financial amendments.
Server-owned UTC dates/timestamps and separate economic coordinates follow D129.

The initial reference-data schema and disposable database checks are implemented.
The first local market-data slice now also implements commodity curve building,
typed units/money, generic series histories, a dated zero-rate/discount-factor
example, additive market/reference storage,
common roles, persisted current authority and database RLS. See [implementation.md](implementation.md) and [security.md](security.md).
This does not complete any application/service milestone. Changes follow the
publication discipline below.

Release migration order retains reference-intake storage as 0034, followed by
durable jobs (0035) and Swarm infrastructure (0036). Pinned migration identities
and independent executor authority are verified together (D141). The trusted
private managed reference capture/import commands replay retained source bytes
into the existing inactive reference storage. External source documents and
credentials remain outside the repository. Import does not activate trading,
certify historical publication or replace exact execution-policy admission.

The [bounded automation slice](automation.md) now implements durable UTC once/fixed-
interval jobs, a separate .NET Worker Service, forced RLS/current identity checks,
a shared Jobs & Infrastructure screen and a typed Swarm controller protocol.
Owned PostgreSQL, synthetic Docker HTTP and browser checks establish the local
contracts. Real Swarm failure qualification, full agent/provider/tool execution,
child budgets, financial jobs, host reboot/Engine restart and release migration
remain outstanding; the full automation milestone is not complete.

The Infrastructure presentation update adds worker capacity cards,
filterable task and console tables, selected-job run history, node detail actions
with read-only explanations, and an operator guide for joining worker nodes.
It reuses the existing authorized reads and commands. Its hosted rollout uses
the coordinated schema and worker procedure; raw process output, process metrics/uptime, host shells,
restart/delete/recreate and in-app node provisioning remain unimplemented.

The intended eventual hosted domain is leanetrm.com.

This plan separates the first runnable foundation from later product breadth.
Each milestone produces a reviewable working result with tests and documented
limits. It is not a promise to deliver all future capabilities in one commit.

The next settlement/roll/risk acceptance cases and current coverage are explicit in
[business scenarios](business-scenarios.md). They distinguish existing expiry/roll
primitives and the bounded shared scenario engine from unimplemented fixing
selection and variation margin; planned cases are not counted as passing tests.

Read [the architecture](architecture.md) and [decision record](decisions.md) for
the contracts these milestones must preserve.

The implemented bitemporal context now covers existing commodity/rate curves,
observation histories, immutable definition/reference bundles, schedules and
contract-date binding under current RLS. Scope, explicit revision selection and
remaining limits are recorded in
[implemented scope](implementation.md#shared-historical-market-view-and-administration).
Workspace identity/role administration and atomic access audit are implemented
in the loopback preview. Production credential integration, initial-admin bootstrap,
durable curve activation, broader trade lifecycle history and failover/restore
qualification remain work. Exact legacy input editing stays a separately labeled
mode and does not claim timestamp certification.

Current sequencing: the agreed curve structure is approved for a first bounded
implementation. Establish dated contract histories, units/money and explicit pricing
modes first, with the identity/authorization boundary implemented alongside them;
instrument behavior follows. The next power design starts with hourly curves,
with UTC intraday intervals, explicit market-clock
labels, separate day-ahead/real-time identities and contractual fixing rules.
Monthly/peak/off-peak aggregation and hourly price shaping are later qualified
operators, not automatic conversions. See [power cases](business-scenarios.md#power-curves-and-settlement-acceptance-cases).
The requirements in [market-data.md](market-data.md) distinguish the bounded
implementation from broader planned service behavior.
The first [market-model proposal](market-model.md) makes the required field/FK
links and synthetic direct/dependent examples concrete for review. That model
informed the local additive migration and managed core; broader shapes
remain under review.
Curve ownership, deep composition and the futures-to-forward boundary are now
agreed in that document. The implemented subset has explicit mapping/transition
and numerical contracts; broader policies and service integration remain work.

The bounded preview implements typed series/observations and deterministic curve
construction with exact revision pins and current scoped access. Credential
verification and production API integration remain work. Cross-catalog activation, customizable
policy languages, role hierarchies, book exceptions, VaR and broader curve operators
remain later work. Certified timestamp selection covers the existing market,
reference and schedule screens under the qualified primary's publication contract;
trade/lifecycle history and operational recovery remain unimplemented. Per-contract diagrams and
calculation tables expose actual evaluated dependency values under the selected
input frame; they neither calculate browser prices nor infer risk allocations.

Keep reference/setup scope justified by current consumers or executable baseline
cases; retain a [table inventory](reference-data.md#current-table-consumers-and-implementation-policy).
The interest-rate example consumes explicit Actual/365 Fixed and simple-compounding
identifiers through a small project-owned implementation. It uses dated samples with histories;
it does not implement bootstrapping, interpolation or discounted instrument PV.
FX conversion, automatic rate-payment schedules, broader rate conventions and
additional convention catalogs stay later scope until an implemented workflow
requires them. The supported units and financial conventions remain project-owned;
new breadth must preserve exact amount semantics and avoid silent defaults.

The [mixed-resolution gas acceptance case](examples/mixed-resolution-gas.md) now
runs 24 managed checks: daily near-period contracts and monthly tails, a separate
BALMO benchmark/basis, eight retained dates from mid-month through following
month-end, explicit mapping failures and replay. It corrects the earlier proposed
monthly-future base: only a spread defined against that reference may consume it.
The fixture is now persisted/adapted in an isolated `--example mixed-gas` preview,
with 24 HTTP checks over all eight frames and the original preview's 56 HTTP
and 10 adapter checks still passing. Qualified index fixings, source publication/knowledge eligibility,
weighted aggregation and broader mappings remain work. The mixed monthly tail
here uses forward marks; mixing futures and daily-index settlement conventions
needs explicit specification support. No new reference catalog is justified
merely by introducing another delivery frequency.

The next example is under review in
[separate source curves and rollover](examples/curve-composition-rollover.md):
daily-only/monthly-only sources, explicit splice selection, named BALMO windows,
and distinct tests for prompt rollover, new listing/eligibility and delivery
progression. Do not describe the existing demo's hard-coded per-date request
lists as an implemented roll engine. The month-end daily-window choice remains
open; no financial default has been selected.

The current-contract rule is now agreed: advance at recorded expiry through the
retained sequence; far-end listing remains independent. The first bounded backend
implementation is [the schedule-backed relative-contract resolver](schedules-and-contract-sequences.md)
over supplied futures rows, reusing series/milestone references. Tests qualify
explicit revision corrections, coverage, expiry boundaries and eligibility.
Certified historical schedule resolution and bounded monthly generation now run
in the preview; qualified futures-series generation and durable native-curve
activation remain work. D189 supplies separate custom effective-version timelines.
Do not build a broad date scripting language or duplicate holiday/expiry catalogs.
The separate daily/BALMO month-end selection remains open.

Monthly anchors, explicit calendar/adjustment choices, indexed date expressions
and the shared versioned contract-date library now run in the browser preview. See
[implemented scope](implementation.md#independent-schedules-publication-and-contract-dates).
Schedule drafts and immutable publications now persist in PostgreSQL with certified
effective/known resolution. Qualified futures-series generation and activation of
priceable curves remain work.

Shared immutable schedule payloads are agreed in D58. The first
[shared utility](../src/OpenEtrm.Shared/README.md) passes 31 checks for date-set
composition, adjustment collisions, canonical sharing and explicit UTC interval
selections. Its microbenchmark separates payload construction from warm reuse.
The browser now configures named symbolic date references such as `#ng1` over
explicit contract schedules. Combine/compare/diff stay coding utilities. Kept
shortcuts are immutable private preview artifacts, not published reference data.
Current-input clock/TOU compilation and certified historical schedule/market
selection are implemented within the documented preview boundaries. Durable
clock/TOU publication remains work; broader performance budgets require application workloads.

Next schedule work extends the existing start/end/last-trading bindings to typed
custom fields and stable mappings across corrected definitions. Qualify
effective/known selection and retained outputs before durable curve integration;
reject cycles between source schedules, contract construction and relative
selectors. The private preview implements indexed monthly references and
`oe.ng + 1bd`; published schedule versions and explicit captured views are
implemented. Backdated replay for future trading/lifecycle domains remains work.
See [date-field bindings](schedules-and-contract-sequences.md#date-schedules-before-contract-construction).



Blotter delivery includes numeric values with separate unit labels, exact
comparison filters, backend price statistics, configurable row/column pivots
and linked bar, line and heatmap plots (D206). Subtotals, cross-axis grand totals
and cell drill-through remain later work. Swap entry now covers fixed/floating
and floating/floating financial composition with explicit spreads and reviewed
par-rate entry (D207). Qualification includes selected actual fixings, published
custom projections, booking replay and generated/existing-close report compatibility.

The next observation-price integration starts with the
[commodity and forward/settlement acceptance matrix](observation-price-scenarios.md).
Qualify explicit source combinations before adding booking/pricing behavior;
existing component tests do not establish end-to-end support.

Schedule tables now offer managed row/column pivots (D488), sharing the Blotter
field builder. They cover the Side inspector, native PPA details, physical
intervals and Booked Sides in Gas day position. Saved schedule pivot views,
charts, subtotals and cell drill-through remain follow-ups; long-term generic
windowed Side pivot performance needs separate qualification.

## Milestone 0 — Record and review the design

Deliver:

- Domain vocabulary, side ownership and definition/version boundaries.
- Shared factor scenarios, black-box pricers and mandatory unit-level valuation.
- Curve dependencies, units, precision and historical input semantics.
- Administration, delegation, provider boundaries and durable execution rules.
- Public-content instructions, proposed choices and open decisions.

Acceptance:

- Independent adversarial review covers numerical reuse, authorization, temporal
  semantics, execution failures and public release boundaries.
- Review findings are resolved or explicitly recorded as unresolved decisions.
- Documentation clearly distinguishes requirements, proposals and implementation.
- Links and the complete outgoing diff are checked before publication.

## Milestone 1 — Build and prove the deterministic core

Build an independent core library with no database, network or model-provider
dependency. Pin the supported runtime/toolchain and dependencies.

Deliver:

- Typed monetary amounts, prices, quantities, units and coefficients.
- A documented bounded numerical policy, canonical decimal input/output,
  conversion rules, overflow/error behavior and explicit rounding boundaries.
- Independent versioned side definitions, memberships, instruments, portfolios, books and trades.
- Common instrument/side behavior interfaces and abstract implementations. Each
  side generates its schedule and computes its PV contribution; ordinary
  instruments combine schedules and sum normalized signed side contributions.
- A minimal explicit dated schedule/normalized-shape contract; automatic calendar
  breadth is not required to prove the core.
- UTC instant storage with separate date/local-time types and versioned clock
  provenance. User display zones do not affect economic results. Automatic TOU
  and rate schedules require the gates in
  [time-and-schedules.md](time-and-schedules.md) before being enabled.
- Fixed/floating linear valuation against an explicit immutable market context.
- A futures instrument/side contract and a synthetic fixed-lot futures valuation
  convention, with explicit settled basis, realized/unsettled variation margin,
  remaining risk and supported closeout policy. See
  [reference-data.md](reference-data.md).
- Unit instruments, external trade quantities and structured errors for models
  that cannot satisfy this contract.
- Versioned inspect/compose/preview/scenario request and response schemas, written
  for both human and agent clients from the beginning.
- Explicit business/knowledge context contracts for resolved historical inputs;
  fixture contexts can prove core behavior before the persistence resolver exists.

Initial pricing conventions:

- Explicit dated buckets and a declared total-quantity basis are the smallest
  supported shape. Rate/per-occurrence quantities are enabled only with their
  own normalization and time-integration tests.
- Start with single-currency cashflows and aggregation. Unsupported FX or
  cross-currency configurations return a structured error.
- Future observations use explicitly bound forward inputs; observations already
  fixed under the contract's schedule require the appropriate available realized
  fixing. A missing fixing never silently falls back to a forward quote.
- Undiscounted valuation is an explicit named mode. Discounted valuation requires
  pinned discount inputs for the payment dates; it cannot silently use one when
  those inputs are absent.
- Explicit versioned transformations normalize each side to the containing instrument
  quantity basis. Pay/receive labels do not add a sign beyond the signed
  membership coefficient and the trade's quantity for that instrument.
- Reject unsupported pricing/lifecycle conventions until their semantics and
  tests exist; a linear product label is not evidence of complete coverage.

Acceptance:

1. Construct a fixed/floating instrument from two independent sides.
2. Reuse one side across multiple instruments without sharing membership weights
   or the quantities held by trades.
3. Preserve correct units through price-times-quantity and heat-rate conversion.
4. Reject incompatible currencies/units, unsupported precision, overflow and
   missing inputs.
5. Prove positive, negative and zero quantity behavior and signed coefficients.
6. Prove normalized shapes share calculations only when the required inputs agree.
7. Prove settlement/aggregation rounding follows the declared contract.
8. Prove repeated evaluation of the same input manifest gives the same outputs.
9. Verify aggregation is identical across input enumeration, worker counts and
   execution scheduling under the documented reduction policy.
10. Test future forwards, realized fixings, missing fixings, explicit discount
    modes, incompatible quantity bases and unsupported currency configurations.
11. Verify schedule/PV polymorphism through the common interfaces, schedule reuse,
    composite delegation and stable sibling bindings. Reject missing peers and
    recursive instrument/side dependencies.
12. Hold an option and a separate premium instrument directly in one Trade's
    conceptual fixture; lifecycle contract tests preserve the premium's recorded
    history when the option changes. Distinct obligation histories do not collapse
    merely because a reusable definition is economically equivalent. This is a
    domain-contract test, not an option-pricing product release.
13. Reconcile synthetic futures execution-to-current P&L, settled variation,
    unsettled amounts and outstanding risk without double counting. A settlement
    can reset post-settlement value without removing market exposure. Reject
    unsupported physical-delivery, margin and settlement conventions explicitly.

Independent review focuses on numeric policy, identity and false quantity reuse.

## Milestone 2 — Shared scenarios and dependency propagation

Deliver:

- Dated primitive factor identities and explicit prompt-alias resolution.
- Typed, versioned curve recipes and a validated compiled dependency plan.
- Synthetic gas base/basis and power conversion/location examples.
- Base/up/down factor overlays over an immutable market snapshot.
- A black-box unit-pricer contract with declared dependencies.
- Repricing, delta/gamma and scenario P&L with explicit units and bump conventions.
- Within-run reuse and instrumentation of actual evaluated work.

Acceptance:

1. Apply an absolute base-gas shock once in each scenario.
2. Propagate through location gas, heat-rate-derived power and location power.
3. Reprice different dependent contracts against that same scenario; do not
   mutate or separately shock trades.
4. Verify the synthetic 0.10 USD/MMBtu, 7 MMBtu/MWh and 10,000 MWh case produces
   7,000 USD undiscounted scenario P&L under the stated fixed inputs.
5. Verify direct gas/basis and inherited power exposures use the right units.
6. Leave an unrelated factor's dependent computations unchanged and unexecuted
   where independence is proven.
7. Demonstrate a shared derived node is evaluated once per scenario.
8. Demonstrate shared unit calculations are reused across external quantities, while
   different shapes/terms have distinct valuation identities.
9. Compare reuse results with a slow independent full-portfolio repricing path.
10. Verify quote-input shocks and direct output-curve shocks are distinct requests.
11. Reject cycles, incomplete mappings and missing data; never return default zero.
12. Use a synthetic nonlinear black-box test pricer to prove scenario machinery
    does not assume market linearity. This test is not an option-product release.
13. Retain actual dated contracts so a prompt roll creates a new context and does
    not change a previously retained run.
14. Reject zero/invalid bumps, incompatible shock units, unsupported percentage
    conventions and insufficient numerical resolution with structured errors.
15. Distinguish explicit all-in inputs from base-plus-spread definitions. Reject
    incompatible mark kinds and missing choices; no inferred implied spread,
    dependency changes or silent fallback. Other declared pricer inputs remain.
16. Prove base/up/down repricing determinism and obtain sensitivities from PV
    outputs, without allocating risk from spread levels or price proportions.

Independent review focuses on shock propagation, units, finite-difference
cancellation, cache identity and missing dependencies.

## Milestone 3 — Persist operations with administration and history

Deliver:

- Reproducible stock-database setup and versioned additive migrations.
- Relational reference tables for currencies, units/dimensions/conversions,
  commodities, locations, exchanges/clearing houses, clocks/calendars, rate
  conventions and futures product/series definitions. Exact-version foreign keys
  constrain all core relationships; referenced data is retained.
- Public placeholders/synthetic fixtures, source evidence and a qualified
  installation-data import/approval path. No real data activation or distribution
  is implied by a schema validation pass or storage seal.
- Separate administrative/migration and unprivileged runtime connections.
- Principal lifecycle, agent/service identities and a scoped capability matrix.
- Explicit provisioning with no published default credentials.
- Versioned domain records, application revisions and immutable input manifests.
- Bitemporal facts/relationships and a qualified date-to-knowledge context resolver,
  including market observations, later imports/corrections and coverage limits.
- Consistent effective_from/effective_to and known_from/known_to columns, UTC
  knowledge timestamps, documented half-open boundaries and a reserved finite
  open-ended sentinel. Keep source observation/contract dates separate.
- Typed read, compose, preview, book, amend, calculate and request-status operations.
- Atomic idempotency records and append-only application audit.
- Current-authorization checks across historical reads, results and exports.
- Typed lifecycle commands/events with retained before/after bindings, validated
  transitions and state owned by the trade for its instrument bindings and obligation occurrences. See
  [Events and lifecycle](lifecycle.md).

Acceptance:

1. Provision a new isolated installation using only documented public artifacts.
2. Book a trade's instruments and quantities atomically through an authorized operation.
3. Resolve a duplicate request to its original outcome; reject a reused request
   identity with a different payload.
4. Recover after an uncertain response without creating another booking.
5. Reject stale expected versions and preserve earlier revisions after amendments.
6. Verify backdated changes do not rewrite an earlier input manifest or result.
7. Verify users/agents cannot cross workspace/book/portfolio scope or inspect
   hidden definitions through searches, errors, counts, caches or exports.
8. Complete a revoke and verify subsequent operations and cached/historical reads
   are denied; cover revoke/restore and pooled connection reuse.
9. Verify runtime database credentials cannot bypass the intended data boundary.
10. Verify administrative capability does not silently imply business-data access.
11. Verify approvals, where configured, bind the exact scope/payload/version and
    cannot be reused after their meaning changes. Atomically consume single-use
    approvals; test concurrent requests with different identities and an expired,
    disabled or no-longer-authorized approver.
12. Restart the service and retain bookings, audit, request outcomes and run inputs.
13. Test delegated scope intersection, expiry, revocation and disallowed
    redelegation, including attempts to inspect another principal's request status.
14. Amend one trade using a shared definition and verify all other trades and
    historical calculations retain their original terms/state.
15. Distinguish a booking correction from an economic early termination; retain
    existing deliveries, realized fixings and payable/receivable obligations.
16. Replay business events into the same state without sending external actions,
    repricing with current market data or reinterpreting events under new rules.
    Verify event/schema upgrades using retained handlers or tested migrations;
    unsupported reconstruction must fail explicitly.
17. Recompute remaining schedules and unit-valuation context after partial
    settlement/exercise/amendment. Preserve provenance while permitting reuse of
    equal normalized remaining economics; ordinary risk freezes actual decisions
    and realized fixings.
18. Reproduce historical and corrected-past views of a backdated amendment and a
    corrected quote. Retain historical portfolio/book/trade and curve/reference
    relationships, while permitting future-delivery trades already known then.
19. Qualify date-cutoff resolution under concurrent commits, lag, crashes, equal
    timestamps, clock regressions and missing retained coverage. Freeze successful
    context resolutions and reject unverifiable cutoffs without current fallback.
20. Validate one consistent cross-scope cut and complete historical dependency
    closure, including a trade referencing a concurrently published shared curve.
    Historical book membership cannot bypass current record classification.
21. Test exact shared boundaries, multiple same-day corrections, equal timestamp
    handling, UTC/zone conversion and sentinel round trips. Queries must neither
    double-count boundary versions nor treat the sentinel as a real business date.
22. Reject orphan and cross-catalog/revision reference writes at the database,
    incompatible unit/commodity dimensions, frozen-definition changes and seal/write
    races. Initial storage checks exist; runtime authorization, publication and
    activation integration remain incomplete.
23. Reject activation of incomplete placeholders, candidate series with an
    unqualified product, missing evidence/calendar coverage, conflicting dates
    and missing/expired use permissions. Keep hosted data rights separate from
    the public code license and installation-internal use.

Application revision pins implement the knowledge coordinate behind the required
historical date/time selector. Before accepting that selector, implement and test
the knowledge-time contract in [Historical context and temporal data](context.md).
Pre-commit row timestamps are not permanent commit/availability records.

Independent review covers authorization, temporal behavior, transaction races,
idempotency and migration/release boundaries.

## Milestone 4 — Durable runs and a usable browser slice

Amount presentation keeps final money decimal controls under collapsed Advanced
settings, defaulting to three places. Ordinary deal entry prioritizes contractual
terms; noncash amounts use compact backend formatting and futures tick places.

Deliver:

- Durable run states, worker ownership/fencing, bounded concurrency and restart
  recovery over pinned inputs.
- Progress, diagnostics, cooperative cancellation and request reconciliation.
- Browser flows for identity, scoped reference selection, side/instrument
  composition, trades, market recipes, risk results and administration.
- Calculation receipts with explainable dependency paths and input provenance.
- Market data navigation by commodity or by futures/forward market type, plain
  business labels and no visible internal identifiers.
- Distinct business reference and market setup views; internal relationship and
  revision tables stay behind the scenes. Typed locations support exact supplied
  GPS points; pipeline routes, region boundaries and topology are later scope.
- User profiles for time zone and extensible remembered presentation preferences;
  compact minute-level context labels preserve exact selected versions. Manual
  publication, certificate, operating-state, exercise and payment instants use the
  managed resolver in the profile zone; open trade forms and readable receipt
  instants refresh with profile changes. Contractual dates, source interchange
  and declared market clocks retain their own conventions. See
  [time and schedules](time-and-schedules.md). D302
  implements the bounded authenticated presentation contract; broader profile
  fields and live cross-window preference synchronization remain work.
- A historical environment selector that propagates one resolved context through
  navigation, tables, charts, schedules, risk and reports, with read-only defaults.
- Due-event reconciliation over retained occurrence IDs, version checks and an
  atomic outbox for committed lifecycle notifications/downstream work.
- Shared authorized operations and job views for recurring schedules and durable
  temporary jobs, with explicit timing, expiry, missed-run, overlap and retry
  policies. Retain definition/occurrence/attempt identities and execution context;
  job management is separate from permission to perform the scheduled work.
- A separately deployable .NET Worker Service for scheduling in this repository,
  sharing managed timing/admission/authorization code. Use stock PostgreSQL durable
  state and a restricted service identity, explicit polling/lease/recovery settings
  and fenced claims. Support separate Swarm node placement and API restarts without
  introducing a scheduler database extension or Docker access in the scheduler.
- Docker Swarm deployment and a trusted execution controller for bounded,
  digest-pinned container jobs under the [execution contract](architecture.md#112-docker-swarm-and-image-based-execution).
  Keep business scheduling separate from Swarm placement and task state; retain
  owned resource bindings, restart/recovery policy and explicit cancellation.
- A shared Jobs & Infrastructure view in ordinary navigation for all authenticated
  members, with approved shared status and own-job controls. Administrators with
  installation-wide job-management authority can control all jobs; protected
  inputs, logs, results and business data retain their own access checks.
  Per-resource permitted actions drive UI controls and backend operations enforce
  current ownership/authority. Shared authorized node/service
  operations under the [maintenance contract](architecture.md#113-infrastructure-administration-and-node-maintenance):
  inspect, pause/drain/activate, govern placement and restart owned services.
  Host reboot/Engine restart require a configured typed host adapter; retain
  durable maintenance progress, current authority, quorum/capacity/stateful gates
  and an independent operator recovery path.

Acceptance:

1. Complete the first synthetic trading/risk workflow through the browser.
2. Show base/up/down values, risk units and the path from factor to instrument to trade.
3. Show where unit computations were reused and how quantity was applied.
4. Show errors and partial runs explicitly; do not present incomplete portfolio
   totals as successful complete risk.
5. Interrupt a worker and resume/reconcile without duplicate committed results.
6. Reject publication from a worker that has lost its execution fence.
7. Verify cancellation-requested and cancelled are distinct, truthful states.
   Race cancellation against successful publication in both orders and assert one
   terminal result; stale workers cannot overwrite the outcome.
8. Revoke access during queued/running work and verify it cannot publish or return
   results under revoked authority. Include revoke/restore and a revoke committing
   between an earlier permission check and the attempted publication commit.
9. Verify a schema/model upgrade does not rewrite old receipts or claim replay
   using a different engine. Report unsupported replay honestly.
10. Race a manual amendment against a due event. Reject/reconcile stale work,
    deduplicate repeated delivery and retain already-realized obligations.
11. Verify expiry does not mean payment or physical settlement is complete, and
    an unresolved fixing cannot become an automatic lapse or zero valuation.
12. Restart and redeliver outbox work without repeating business effects; rebuilding
    projections does not reissue notifications, payments or exercises.
13. Allow distinct actions and reconsideration after missing facts on one stable
    occurrence, while preventing another external effect under a new attempt key.
14. Revoke recipients/delegation or change destination/automation policy between
    outbox enqueue and dispatch; block unauthorized delivery and retain outstanding
    obligations for separately authorized service/operator processing.
15. Change context during pagination/navigation/running requests and discard stale
    responses. All business panels use the same context; queued calculations keep
    their pinned inputs, and historical views retain current authorization.
    Include A-to-B-to-A context switching and reject unsupported lifecycle-roll or
    hindsight coordinate combinations.
16. Create, pause, amend and cancel recurring and temporary jobs through identical
    UI/API operations. Restart before dispatch and verify retained due work follows
    the selected missed-run/expiry policy; duplicate delivery admits one logical
    run. Expiry retains audit evidence and prevents new work without claiming that
    an already running worker has stopped.
17. Reject unauthorized job creation, cross-scope discovery and execution-identity
    substitution. Revoke the creator's automation delegation or execution grant
    after scheduling and deny subsequent admission/publication under that grant.
18. Verify each occurrence resolves its declared input-selection policy once,
    retains exact business/effective and knowledge coordinates, and retries the
    pinned calculation rather than silently selecting fresh inputs.
19. In an isolated disposable Swarm, launch a synthetic finite container job from
    an approved profile. Reject missing/revoked images, changed contracts, raw
    Docker specs and disallowed mounts/networks/secrets before Docker submission.
    Verify task credentials cannot reach Docker management or the database.
20. Lose a create response, restart the controller and interrupt a worker/node.
    Reconcile owned resources without duplicate logical effects. Include an old
    task still running after replacement: reject its tools/results by fencing,
    account for overlap and preserve pinned inputs/images and aggregate limits.
    Cover automatic restart within one logical attempt and forged bootstrap task
    IDs; reserve uncertain tasks' budgets before admitting any replacement.
    Race concurrent controllers through lease transfer and a delayed create that
    completes after cancellation; deny late task credentials and reconcile only
    obsolete owned resources without reverting the new owner's desired state.
21. Cancel while the manager is unreachable; retain cancellation-requested and
    usage accounting until all owned tasks terminate, while atomically denying
    new tool/effect/result admissions. Preserve effects committed before accepted
    cancellation. Cleanup cannot remove
    another run's resources. Qualify the selected Engine/API, finite-job restart
    behavior, storage bounds and result receipts; exit zero alone is not success.
    Verify explicit replica/concurrency bounds, reject global-job mode for finite
    runs and account for physical automatic restarts before credential admission;
    require controller-only replacement when overlap bounds cannot be enforced.
22. Rehearse Swarm deployment/recovery with isolated synthetic data, explicit
    database volume ownership/backups, secret/ingress boundaries and release
    admission. Verify migration from any standalone deployment before promotion;
    container rescheduling alone cannot pass database recovery acceptance.
23. Run the scheduler on a separate eligible Swarm node with a restricted database
    role. Restart the API while due work continues through shared managed operations.
    Overlap scheduler replicas during upgrade, lose a claim/renewal or database
    connection, and recover missed wake-ups: admit each occurrence once, reject
    stale-owner dispatch and preserve declared missed-run policy/current authority.
    Skew worker clocks and delay old renewals; shared database time controls due
    admission/expiry and stale renewal cannot restore ownership. When separate
    placement is selected, loss of eligible nodes cannot fall back to the API node.
    Verify scheduler credentials cannot perform Docker management operations.
24. Exercise node inspection, pause/drain/activate and owned service restart in a
    disposable Swarm through UI/API operations. Every authenticated member can
    open the shared view, inspect approved status and control their own jobs.
    Deny cross-owner actions and forged owner IDs; allow an administrator's
    explicit manage-all-jobs capability to control any job without granting its
    private content or extra business authority. Test owner/delegation changes,
    revoked authority, direct API calls and aggregate/detail/log access for leaks.
    Owners cannot read content after its read grant is revoked or restart shared
    services used by other jobs through an own-job action.
    Own-job retry/restart still applies approvals, lineage, expiry and budgets.
    Deny workspace/agent grants that
    lack infrastructure authority, cross-cluster targets, protected-label changes
    and shared-node disruption without the required cluster mandate. Restart
    preserves the approved image, business authority, retained job state and limits.
25. Use a synthetic host adapter to test reboot/Engine restart identity binding,
    authorization/approval changes, delayed/duplicated/lost responses and controller
    lease loss. Reconcile accepted commands before retry or restoration; report
    unsupported adapters and uncertain outcomes honestly. No arbitrary endpoint,
    shell command or agent-held host credential is admitted.
26. Race maintenance requests against the same cluster quorum/capacity margin;
    block unsafe steps and stale-owner follow-ups. Reject stale/unknown health,
    insufficient eligible capacity, unhandled standalone processes, node-local
    state and unqualified database/control-plane disruption. Confirm drain and
    replacement/stop state before the host action. Test return-to-service policy
    and independent recovery when the application/control path is unavailable.
    Race ordinary scheduler dispatch, controller launch/replacement/reconciliation
    and placement edits against maintenance: honor its shared durable admission
    gates, preserve reserved capacity and do not recreate intentionally stopped
    workloads before authorized resumption.

Independent review covers asynchronous behavior, result publication, current
authorization and retained-version boundaries.

## Milestone 5 — AI-operated application

P45 focuses on [responsive page assistance and application knowledge](assistant-tools-design.md).
D468 fixes incorrect identity, selection and refresh reporting. Next compose
physical-delivery reads under the existing question context, add observed typed
actions with completion receipts, and supply release-bound application help.
Browser/Python-terminal execution is in progress as a separate workstream as of
2026-11-30. The design records proposed boundaries; no merged or enabled external
tool is established by this status update.

The bounded model-administration extension D213 adds explicit fixed/alias policy
on immutable capability versions. Alias support keeps exact served-identifier
checks and existing pricing, authorization and credential gates. It requires
migration 0105 and matching application/UI assets; local synthetic checks do not
qualify a hosted release or real-account availability.

D211 adds the other four [provider adapters](provider-adapters.md), retaining
per-vendor usage mappings, explicit continuation handling and the existing
administration/worker gates. Real-provider task outcomes and hosted rollout
remain unqualified; the broader acceptance criteria below remain open.


Design the operation schemas from milestone 3 for agent use; this milestone adds
the model runtime and client adapters rather than a separate business-rule path.

The page assistant brings a bounded slice of this milestone forward in three
phases (D149): a [local-preview core](ai-assistant.md), agent notes and a hosted
baseline, which runs the core under `--hosted-pilot` (D192). The slice does not meet
the acceptance criteria below. Day-over-day and
period P&L comparison is the next slice and monthly spending caps a later one
(D153); until caps exist, the slice bounds cost per turn instead of the resource
budgets below.

Deliver:

- A discoverable versioned operation catalog with typed inputs/outputs, required
  authority, bounds, temporal context and idempotency behavior.
- API and MCP adapters invoking the same operations as the UI.
- A provider-neutral adapter and capability contract, with at least two adapters
  or an explicitly supported external-agent route plus adapter conformance tests.
- Scoped agent identities, delegation, allowed provider/model routing, protected
  credentials, resource budgets and auditable task progress.
- Exact-payload proposals/approvals and structured validation failures.
- Scheduler-launched agent tasks and agent-authored recurring schedules and
  temporary jobs under the [shared execution contract](architecture.md#111-schedules-temporary-jobs-and-agent-execution).
  Bounded child-agent launches require explicit redelegation, current authority
  and aggregate limits; the scheduler's service rights cannot flow into agents.
- Agent runs and permitted child workloads launch from approved Swarm execution
  profiles. The managed runtime keeps provider types outside domain contracts;
  image approval and launch do not confer tool or business authority.

Acceptance:

1. An agent discovers permitted operations and available reference definitions.
2. It composes a linear instrument from reusable sides, previews the cashflows,
   resolves missing/ambiguous terms and proposes a booking.
3. It obtains approval only where policy requires it and books exactly once.
4. It shocks a shared factor, runs risk and explains trade-value changes from
   retained calculation evidence.
5. It answers why an unrelated trade did not move without inventing inputs.
6. A second provider/agent route completes the same deterministic business task;
   compare state/results, not wording.
7. Denied permissions, stale proposals, malformed tool arguments, provider errors
   and step/budget exhaustion produce controlled outcomes.
8. Untrusted text cannot grant authority, approve a mutation, access secrets or
   redirect data to a disallowed provider.
9. Disconnect after a booking response is lost and reconcile the committed
   request outcome before attempting another mutation.
10. The browser and direct API remain usable without a configured model provider.
11. Agent tools honor the selected historical context across discovery, reads,
    previews, calculations and exports. A missing/invalid context cannot silently
    fall back to current business data.
12. An authorized agent creates a recurring job and a temporary job through the
    same operations as a person; both remain inspectable and controllable through
    the UI. Schedule creation alone cannot authorize any scheduled business effect.
13. A due job launches an agent under its declared principal/delegation, assignment,
    tools, provider policy, context and limits. Retain creator/scheduler/delegator
    and parent/child lineage; reconcile uncertain launch outcomes without duplicate
    logical runs. No launch is admitted when authority or required limits are absent.
14. Deny a child agent or job that expands authority, outlives delegation, escapes
    parent cancellation, or bypasses depth, fan-out, cost, rate or concurrency
    limits. Test revocation during queued/running child work and prevent publication
    with a stale authorization or execution fence.
    Include an agent-created recurring schedule's future occurrences: parent
    cancellation and aggregate limits cannot be bypassed by selecting a new root
    or waiting to enqueue children later. Verify independently surviving automation
    has a separate authorized durable grant and retains its creation lineage.
15. Require normal business approval policy for agent-generated effects. A schedule
    approval or task prompt cannot approve an arbitrary future payload. Verify
    standing automation policy, where supported, has explicit scope and limits.
16. Launch a scheduled agent in Swarm, then have it request an authorized child
    agent/container job and temporary schedule through normal operations. Deny
    unauthorized images, credential substitution and attempts to reach Docker or
    reset lineage/budgets. Test revocation, credential renewal and replacement
    tasks across the full parent/child workflow using synthetic operations.

Independent review covers delegated authority, data routing, approvals, tool
discovery and provider-failure/retry boundaries.

## Milestone 6 — Performance qualification and public baseline

The baseline release combines milestones 1–5. Record actual capability and limits;
do not imply this is a complete ETRM or production-qualified deployment.

Publish a reproducible benchmark matrix with synthetic workloads:

| Axis | Required cases |
| --- | --- |
| Trades/instrument bindings and unique unit definitions | Many copies of a few contracts; many distinct contracts; mixed books |
| Dependency topology | Chains, fan-out, shared children and unaffected branches |
| Scenario breadth | Single-factor up/down, multiple factors and parallel runs |
| Shape | Single period, multiple periods and distinct hourly profiles |
| Cache state | Cold plan/data; within-run reuse; any separately validated warm cache |
| Operations | Calculation, aggregation, persisted receipt and authorized result retrieval |

Record environment, versions, latency distribution, memory, throughput, database
reads and actual curve/pricer execution counts. Agree measurable budgets after
collecting the first representative results. Measure core CPU work separately
from database, serialization and end-to-end latency.

Business-page readiness has a less-than-one-second target (D142), including the
authorized data a person can use. The owned `tools/benchmark_pages.py` workload
measures startup, all navigation views and curve pricing with explicit network
latency, retained observation counts, contracts and booked positions. It can
enforce that budget separately from ordinary correctness checks. Broader
concurrency and larger reference/contract workloads still require qualification.
Startup requests identity metadata without the unused frame projection; the
default full bootstrap remains available. An explicit initial access projection
can supply fresh navigation permissions for the verified account in that same
response. The browser consumes it once after checking the account identity;
later access refreshes and all business operations reauthorize independently.
The initial directory uses a separate typed market-navigation operation rather
than reading the full pricing workspace. It includes explicit curve
classifications, frame summaries and exact revision/context identities. Full
workspace hydration precedes its actual pricing/reference consumers and must
match the unchanged identity, generation and selected view. Qualify first-use
pricing and reference inspection separately so deferred work is not hidden by
the startup measurement. For an explicitly requested Blotter directory, a global
absence of visible futures and swap revisions can avoid unused valuation reads;
selected pins, bundle/reference visibility, view/books and current authority
remain mandatory. Nonempty authorized revision sets use the full existing path.
These narrow contracts defer unused economic validation without treating absent
economic inputs as successful calculations.
First pricing may explicitly request complete catalog metadata from the same
authorized evaluation read, with unchanged default evaluation behavior and
separate selected-source versus catalog-observation projections. Verify one
context bind, exact metadata/source validation and first-use chart readiness.
Both trading workspace catalog modes explicitly limit valuation milestone metadata
to the required first/last-trading facts and primary observations to the selected
snapshot pins; the booking directory does not broaden its report's input reads.
Checks compare complete retained catalog/report responses, reject missing required
facts and prove unused metadata/corrections are not read. Generic/full metadata
reads retain their existing scope. Supplemental swap markets resolve corrections
only in a certified context's own frames (D172). End-to-end cold-entry
performance requires separate qualification.
Retained swap projections read ordered reset contracts and weights together.
Migration 0159 preserves invoker RLS and missing-child refusal, and retains the
read function's dependent join order within its own scope. The owned check bounds
projection row reads by selected facts, preserving exact output, column types,
function authority and caller configuration. Quote lookup plan changes require
separate worker-role qualification; the existing quote join is retained.
Blotter reads choose visible latest heads before book scope and term hydration;
checks refuse hidden required instruments, preserve historical book membership
and avoid obsolete or unselected terms. Editor history remains complete.
Full application latency remains a separate measurement.
The PPA report now reads its instruments' retained programs and schedules in
batches (migration 0471), evaluating each membership's authority three times per
read instead of once for every schedule part. The remaining retained-read cost is
those evaluations: in the measured book each `require_side_schedule_read` took
about 6 ms on average, most of it in about 95 `has_permission` calls, and one
part read's time rose from about 2 ms to 10 ms across the instruments of one
read, a cause not yet isolated. Making one evaluation cheaper is open work for the security
functions themselves; see [verification](verification.md#blotter-retained-program-batches).
Base connected valuation compiles the declared dependency closure; available quotes
are additional roots only for explicit scenario discovery and retained risk replay.
Qualification compares independently calculated prices, missing-input refusals,
empty projected demand and exact retained manifests, and counts prepared source
nodes separately from loaded market catalog size.
Ordinary base markets may share preparation within one authorized read only for
identical pinned inputs, context, definition object and dependency sets; every
consumer still admits its own due fixings. Custom recipes, historical contract
observations and scenario receipts retain their independent preparation paths.
Persisted PPA side adapters may be shared by exact economic/pricing identities
and content manifests within one operation. This does not yet replace native
whole-term schedule expansion with direct execution of retained vector programs.
Reference reads avoid a duplicate permissive scope check only where the mandatory
restrictive visibility policy already checks the same current authority per row.
Exact policy/helper guards and expiry, scope, historical and policy-composition
checks qualify migration 0041 separately from an application-image update.
After TypeScript checks, the pinned
build-only esbuild dependency bundles the presentation entry to avoid repeated
module discovery requests. Chart and table vendors retain their separate modules
and license notices. Blotter navigation
requests its explicit booking directory; priced futures entry loads only when
selected, together with a refreshed report under the same context (D143).

The five-sample bounded workload with 10,190 reference rows, 12,420 observations,
105 series, 92 contract definitions, 12 curves and 24 trades (16 swaps) passed that
budget for all ten navigation views. It retains 160 unique initial observation
pins; the priced curve evaluates 54 constituents with zero risk scenarios. With
40 ms browser latency, 10 MiB/s download and 5 MiB/s upload, initial readiness was
679 ms, curve pricing p95 was 138 ms and the slowest page p95 was 390 ms. Reference
inspection also verified consecutive 200-row pages and search beyond the first
page in 4,008 locations and 2,007 futures series. This run used stock PostgreSQL
16.14, .NET 10.0.402 and Chrome 155 on macOS 26.6.2 arm64; API resident memory was
513,504 KiB at the reporting instant, not a peak measurement. This bounded catalog
and single client do not establish larger-catalog or concurrency limits. Reports
retain source, migrations and frozen API/web artifact identities outside the
repository.

Acceptance:

- Results match the independent full-repricing reference for the supported domain.
- More copies of an eligible unit contract do not cause more unit-pricer calls;
  trade quantity scaling/aggregation costs remain visible.
- A single-factor shock executes affected dependencies rather than every curve.
- Resource bounds hold under concurrent requests and cancellation.
- Required tests, independent reviews and public-content checks pass.
- A fresh checkout builds and runs with public dependencies and synthetic data.
- Operator instructions cover initialization, upgrade, backup/restore, credential
  lifecycle and recovery for the actual implemented feature set.

## Fixed-volume physical crude (D271)

Implement and qualify the bounded [physical crude workflow](physical-crude.md):
exact grade and custody-point references, fixed contractual standard volume,
independent physical/consideration/handling contributions, retained booking and
read-only inspection, common positions/blotter and interactive/queued portfolio
risk. Use failing behavior checks first, then isolated managed,
database, API and browser qualification. Existing booked programs must survive
the additive migration, and unsupported portfolio scopes must refuse rather
than drop crude positions. Independent numerical, authorization and temporal
review is required before publication.

The bounded [delivery-to-cash slice](physical-crude-operations.md) now records
certified partial receipts, explicit title transfer, user-selected onward-delivery
or owned-inventory treatment, component invoice allocation and partial payments.
Independent quantity, cash, historical and recovery checks cover both treatments;
neither is a default. Full payment-record reversal and ordered invoice void/reissue
now preserve immutable history and original cash obligations. Actual bank refunds,
dispatch reversals, backdated physical corrections, raw custody measurement,
inventory costing, cargo and broader physical completion remain further contracts.
The qualified local increment allocates owned receipt lots to exact sales, records
separate dispatches and reconciles dispatch-backed sales invoices and collections.
Purchase obligations remain unchanged; no automatic lot selection, costing or
P&L is introduced. Managed, API, native and browser checks demonstrate the complete workflow; a
populated additive-upgrade check preserves prior operational and cash history.
Automated crude closes, amendments and cancellation remain further work.
Production activation remains a separate release gate.

D473 adds [monthly assessment crude consideration](indexed-crude-cash.md) with
explicit direct actual and forecast sources, booking, PV, scenario risk and
receipt cash. D391's broader custom formula curves and explicit contract-roll
policies remain separate consumers; D473 does not admit them as trade projections.

D293 local implementation adds the [crude delivery setup workflow](crude-delivery-setups.md):
versioned Save/Validate/Publish, separate exact delivery and pricing namespaces,
explicit 60-Fahrenheit volume equivalence, native booking/reopen and common
interactive/queued risk. Qualification uses independent numerical oracles,
a separate delivery catalog, original swap-source selections, authorization and
historical checks, and owned browser recovery/booking checks. One current pricing
revision is supported; broader source selection remains planned. New bindings
reject delivery-to-cash operations until their operational joins and contracts
are independently qualified. Production custody references and publication are
separate activation requirements.

The next physical LNG/cargo slice includes the saved Incoterms edition, rule and
named place. Physical cargo logistics and tanker freight need distinct explicit
contracts. Additional fee types/amounts remain deferred to their first executable
consumer; no unused catalog is added in this increment.

## Authorized structured power continuation (D412)

The [operating-facility slice](operating-facilities.md) retains supported thermal,
battery and solar physical parameters on exact existing locations, with supplied
plan feasibility and independent Side valuation. Its initial managed, storage,
HTTP and browser qualification is recorded in that capability contract.

The continuation implements saved trading and hedging plus durable REC inventory:

1. Retain exact operating-right terms and immutable, membership-owned schedules
   through current trade booking, party/book authorization, command receipts and
   certified historical reads. Preserve native Instrument/Side PV and existing
   physical delivery ownership; pin physical facility versions and explicit plan
   state/quantities without turning a forecast into an actual.
2. Price saved rights and separately booked financial hedges under one captured
   market/scenario context. Report gross sides, separate base measures and
   operating/hedge/net price changes using ordinary holdings; hedges do not
   change physical feasibility or infer an exposure from a price level.
3. Persist manually evidenced REC issuance/incoming holdings, exact certificate
   lots/ranges, allocation/release and transfer/retirement under current authority,
   exact registry/program/class/purpose references, append-only corrections,
   request replay and semantic fact idempotency. Reuse the pure range evaluator
   and native publication/history patterns. Provide the same authorized backend
   operations to UI and other clients, with retained unknown-outcome recovery.
4. Require independent numerical, temporal, authorization, overlap/conservation,
   concurrent retry and populated additive-upgrade cases, then exercise saved
   trade/hedge/inventory workflows in the shared UI. Record actual capability
   and remaining cash, balancing and settlement bounds in the
   [trading and inventory contract](structured-power-trading.md).

No optimizer, stochastic dispatch, external registry action, automatic lot
selection, inventory costing or shared-resource pooling is authorized by this
increment. The [structured product contract](structured-power-products.md) keeps
those extensions separate; proposed APIs or new reference seeds alone are not
implementation evidence.

## Later scope

Gas storage has a [physical facility workflow](storage-facility-operations.md)
and a separate [commercial contract](gas-storage-contract.md). Power facilities
support [supplied operating plans](operating-facilities.md). Broader dispatch,
rail, barge, tanker and truck operations, LNG terminals, processing plants,
ports and bulk tank farms still need their own operating contracts.

The [financial swap settlement sequence](swap-settlement.md) is now authorized
through S1–S6 (D215), with bounded local implementation and executable gates
recorded there. Futures have a bounded [native margin and delivery lifecycle](lifecycle-delivery.md).
Broader physical settlement remains open.
D216 adds bounded closing-context new-trade/future-amendment reconciliation and
explicit same-trade gross/net allocations. D497 adds the separate
[cross-trade swap payment-netting contract](cross-trade-swap-netting.md), retaining
D216's original scope. Broader transformations and cross-currency netting remain
unsupported; bilateral and cleared cross-margining are separate proposed phases.

Extend only after the baseline contracts are demonstrated:

- Broader calendars, delivery shapes and schedule authoring.
- Additional option exercise and settlement styles, volatility shocks and
  nonlinear model diagnostics beyond the listed futures and heat-rate call profiles.
  For listed futures options, European exercise is built and its real-browser
  checks are still to be run; an expiry on the underlying's last trading day
  and a margined premium are designed and not built (D449,
  [design](superpowers/specs/2026-11-23-futures-option-styles-design.md)).
- Option strategies beyond one expiry (D409 analyses and draws legs of one
  expiry on one underlying future). Strategies across expiries need a declared
  relationship between futures months first; futures legs, saved strategies and
  booking a strategy in one action follow it.
- Spread-option valuation for storage and transport. Tolling is its first
  consumer (D431); each further product line names its own.
- Option-side sibling dependencies, shared exercise groups and an explicit
  contribution/allocation convention that does not double-count the underlying.
- Physical/financial composite sides with typed gas/power delivery metadata and
  explicit activity-to-payment quantity links.
- Rolling storage re-optimization, storage option value beyond the bounded
  inventory-lattice proposal, and power dispatch optimization.
- Advanced fees, quantity tiers and any justified scripting sandbox.
- Multi-factor P&L explain, cross sensitivities and residual attribution.
- Delta ladder extensions (D230): one curve level per run, server totals across
  selected books, and server-stated quantity-equivalent units.
- Calibration, simulation, validated analytic/automatic differentiation paths.
- Safe cross-run result reuse and incremental market updates.
- Markets desk follow-ups ([markets-desk.md](markets-desk.md)):
  - Positions on this curve, which needs a trading read keyed by curve.
  - The contract history chart lost the image export the old history card had.
  - Bollinger bands, which need an explicit irrational-number policy.
  - Per-selection-node resolved contracts in custom-curve previews, so a
    Select contracts card can say which contract "Position N" resolved to at
    the close.
  - Custom-curve preview and save return 400 `request_format` for an empty
    contract id or a null output position instead of a structured refusal.
  - A saved, unedited weighted draft previewed by id and version was reported
    refused as `custom_curve_definition`; unconfirmed and pre-existing, to be
    reproduced before any fix.
  - Rates curves on the market board.
- Market dashboard follow-ups ([market-dashboard.md](market-dashboard.md)):
  - Phase 2: provider connections, observation and event storage, the provider
    setup screen, synthetic providers and the Weather, Inventory, Outages and
    News widgets, with lateness against each series' declared cadence.
  - Phase 3: intraday prices on Latest levels, from the live-price source shared
    with the Blotter work.
  - Phase 4: agent alerts and pinned chart cards, then watches once scheduled
    agent tasks exist.
  - Lateness of an expected close against its business calendar.
  - Running a saved risk run definition from the Blotter.
  - Dragging widgets on the Board; the page moves and sizes them one step at a
    time.
  - Measuring publication-lock contention from definition runs before a hosted
    release (verification.md).
- Live feed adapters and their entitlement/provenance controls.
- Commodity icons beyond the eight of D425; each arrives with the first commodity
  that names it.
- Settlement workflows, richer administration and deployment hardening.

An item in later scope must not be advertised as implemented because an interface
could accommodate it.

## Working and publication discipline

Work in small coherent commits with targeted tests and updated documentation.
The repository already has its own initial commit and a license change; do not
rewrite those commits or import private history to create a cosmetic single
commit. Implementation commits describe only this public project.

Before publishing, inspect all staged files and generated artifacts, dependency
sources/attribution, operational references, credentials, company/customer and
competing product names, commit metadata and the actual diff against the public
branch. Required technical identifiers and license notices stay accurate.

Keep draft changes local until the user explicitly approves publication. Writing
or reviewing an architecture proposal does not itself authorize pushing it.

Tests use newly allocated disposable resources and neutral synthetic fixtures.
No existing application, shared test workspace or production system is a test
target. Document what was run and what remains unverified.

Architecture notes are living contracts. Update them when implementation evidence
changes a proposal, and retain the compatibility consequences of the decision.

The bounded [exchange futures example](exchange-futures.md) extends executable
booking, amendment, execution P&L and open shocks to explicitly resolved physical,
variable-lot and quoted-basis contracts. Nineteen sourced product families cover
72 source-confirmed monthly maturities across twelve families, 61 executable.
Daily definitions remain non-executable until their listings are confirmed. Invented unit controls
stay in numerical tests. Full settlement,
variation margin, physical delivery and production data activation remain exit
criteria before a broader futures lifecycle claim.

## Private hosted pilot extension

The private pilot uses invitation-only local credentials and a fresh stock database.
Provider settings, source selections and real observations are private installation
data. A bounded managed PJM/ERCOT delivery-price collector and daily UTC timer
retain job outcomes, exact units, full market-day coverage and certified correction
history. Schedules can remain paused independently of an explicit operator run.
This does not activate futures catalogs, implement fixing-based valuation or certify
production readiness. The automated-release extension adds exact-source CI and
attestation admission, bounded data-only packaging, isolated candidate checks and
interruption/retention controls. Automatic database upgrades and rollback of
financial state remain outside that contract. See [pilot operations](hosted-pilot.md) for release gates and limits.

The standard execution-policy extension (D158) separates real exchange definitions
from generated price observations and installation seeding. Qualification covers
explicit execution eligibility, date-only source preservation, source/role matching,
current reference authority and historical visibility. Reconcile any privately
installed schema additions with the reviewed migration chain before deploying;
private seeding does not justify a separate application build or changed hashes.
Full futures lifecycle and official market-data activation remain work.

Job entry resolves user-zone wall clocks through the managed resolver (D159); UTC
storage and elapsed-interval recurrence remain explicit. Contractual clocks and
date-only facts are separate from timestamp presentation.

Workspace usability adds editable future job schedules and limits under current
authority, with retained request replay and physical-run cleanup guards. Reference
display authoring (D164) saves immutable versions and separately applies reviewed
labels to current presentation after an economic-identity proof. Financial-term
editing, replacing curve reference pins and transporting prices into new economic
versions remain unimplemented. The reference menu retains only categories with
documented current consumers. Delivery-price navigation consumes authorized source
metadata in commodity/operator/market/location order and keeps inclusive market
delivery dates distinct from user-zone interval timestamps. Synthetic schedule
examples use the existing monthly publication operation; literal daily contract
examples can be explicitly saved and published as shared date-rule definitions;
they do not become published exchange contracts. Exact source versions and a
certified validation context remain pinned, with resolution under a separately
selected context (D167). Contract activation and booked-side integration remain
outside this library.


Existing-close risk now has separately qualified renewable completion (D201):
actual ten-year hourly risk exceeded 120 seconds, with original admission pins and
overall deadline retained through worker death/replacement and lost commit
acknowledgement. Complete report and terminal success publish atomically. This
bounded fix does not qualify every admitted workload, eliminate the preparation
transaction's authorization fence, or change generated-close workers. See the
implementation record for measured limits. Settlement, generated-close cutover
and unrelated performance work remain separately scoped.


The [Phase C qualification record](ppa-phase-c.md) is the current capability and
limit inventory. Its [next settlement task proposal](ppa-settlement-next.md)
identifies the missing shared lifecycle prerequisites; it authorizes no settlement
implementation or generated-close cutover.

Final Phase C qualification is complete locally: the corrected tree passes all 45
stages, including real renewable worker replacement/lost-acknowledgement recovery,
and independent whole-branch review has no open material finding. This closes
Phase C within its recorded limits. The subsequently authorized bounded
[settlement policy/specification task](ppa-settlement-spec.md) is complete for
review, with an independent executable specification. SP1–SP9 were subsequently accepted for explicitly opted-in bounded fixed-strike
contracts (D202). The [shared meter-finality prerequisite](meter-finality.md) is implemented;
cash determination acceptance, obligations, payments, workers and
gas are outside its scope. Shared power/gas phase dependencies remain open.


D203 implements the separately authorized narrower power-only sequence:
[immutable payment continuity, complete occurrence planning and monthly gross
preview](settlement-preview.md). Global S1/S2 are not closed. Approval, immutable
cash acceptance, contribution claims, correction obligations, disjoint valuation
and payment execution still require separately authorized work.


D204 resets the current PPA MVP to settlement calculations, exact draft break-even
pricing and an extension of the existing graphical editor. The
[pricing and graphical workbench record](ppa-break-even.md) records its implemented scope
and independent evidence. Approvals, accepted-cash accounting, payments, reversals
and automated correction adjustments are deferred, not pricing prerequisites.
Trade amendments remain contractual changes; market/meter corrections remain
versioned inputs. Earlier lifecycle specifications are retained for future work;
they do not authorize a separate settlement approval workflow or claim global
settlement-phase completion.


Temporal browsing usability (D217) selects the latest unambiguous offered market
instant initially and resolves effective-date changes to explicit same-day
knowledge through the managed time-zone resolver. Temporal controls retain their
native cutoff contracts. Shared financial controls sit directly in the
page header: one As of selector (or the reference/date library's native business
date), a collapsed As known on cutoff with a short explanation, and explicit
Apply/Working data actions when needed. They scroll with the page and have no
floating, dragging or minimized state. Jobs & Infrastructure exposes this context
for saved reports; operational status and job controls remain current.
Market and business dates remain coupled in historical reads. Application entry
and stylesheet URLs carry emitted-content fingerprints.
Interval data opens the latest trailing day;
delivery prices open the latest available source/day, with explicit empty states.
The Assistant launcher floats at the lower right and its visibility is a browser
profile preference. Historical-session support is unchanged.

D227 adds selectable factor units and a versioned cross-commodity scheduled swap.
The [factor contract record](factor-swaps.md) describes supported monthly quantity
bases, independent price/payment rules, native source risk, gross settlement and
exact reference-version retention. Compatible new units consume published
conversion data; new financial semantics require a versioned implementation.
Physical delivery, cross-currency factors and interval-price × energy payoffs
remain outside this contract.

The Blotter desk's newest close (D219) takes the same latest instant: one
mechanism, the workspace's availability calendar, chooses the close when working
data opens or is returned to and states it with a **Latest close** badge; several
closes at that instant still ask (D162), and a historical view selects none by
itself. The As of control, its badge and knowledge controls sit in the page header,
which names the knowledge in use and offers live corrections.


D228 makes saved-value availability and amendment changes explicit in the swap
tickets. The backend compares the booked revision with the validated proposal;
single-period and scheduled tickets show the required amendment and exact changed
terms. Existing preview cashflows remain the valuation review. Publishing economic
index changes, selecting newer versions for existing contracts, bulk impact
analysis and a separate forecast-configuration migration remain future work.


Side observation entry now connects commodity-scoped index choices and observation
conventions in both directions for single-period and scheduled tickets. Period
qualification shares required source/fixing checks with delivery-date availability;
missing due actuals cannot remain offered as a usable selected plan. Entered
incompatible terms stay visible without an automatic replacement, and required
calendar controls remain available for repair. This is an extension of the D216
compatibility controls. D261 subsequently adds bounded exact-contract and
prompt-offset observation authoring; broader source/calendar combinations and
flexible roll rules remain work. See the
[scenario matrix](observation-price-scenarios.md#bounded-source-consumer).

Operational limits (P42, D302): the locally implemented current consumers are
assistant pin/concurrency/reserve/grant/output budgets, access lifetime/lockout/
enrollment/invitation policy, human presentation preferences, explicit process
limits and protected connection budgets. API metadata supplies risk dimensions
and browser request deadlines; the gateway renderer uses selected process values.
See [the implemented contract and remaining inventory](operational-limits.md).

Migrations 0181–0183, the required host `limits` section, explicit connection-file
budgets and regenerated gateway settings need one operator-qualified transition.
Earlier assistant runtimes cannot admit new turns after the policy migration.
Prior-image rollback must restore its matching host configuration; invitation
claims/resets and assistant admission have deliberately changed SQL contracts.
No production rollout or complete prior-image service recovery is qualified here.

The remaining P42 inventory includes collection/reference-command transport
settings, polling/heartbeat intervals, additional operation-specific presentation
metadata. These remain planned until their named consumers and independent checks
are implemented. D435 retired the saved-context ceiling target. Financial
contract bounds, numerical policies and parser safety ceilings stay explicit
versioned contracts; a configuration table is not a reason to relax them.


D261 resolves exact-contract and prompt-offset authoring terms at each observation
fixing instant into concrete dated contract receipts. The scheduled ticket uses
the managed generator and booking retains the resulting source relationships.
Daily official settlements and explicit final carry feed connected valuation,
interactive and queued risk, and financial cash determination. Retained risk jobs
replay admitted observation evidence; determined cash does not demand obsolete
source prices. Migration 0133 distinguishes fixed observations from live samples,
even when both use the same observation record. The bounded consumer still
requires full-month calendar-day arithmetic observations. Automated-close source evidence,
broader source/calendar combinations and the general booked-program
execution cutover remain separate work; see the scenario matrix.


### Executable contract cutover

D264 authorizes removing superseded executable contracts rather than preserving
compatibility readers. Current inputs must state current terms explicitly; obsolete
records require explicit replacement/rebooking instead of silent conversion.

The executable cutover removes the older fixed-total futures pricing convention,
synthetic execution qualification without policy rows, model edits without an
identifier policy, cash-only discount providers, and projection-only floating-side
authoring. Migrations 0134–0136 retire the obsolete SQL writer and enforce the
current execution-policy and dated-source admission contracts. Each dated indexed
lookup requires its fixing binding; contract observations retain their individual
fixing instants without the obsolete side-wide boundary. Existing incompatible
records refuse rather than acquiring inferred replacement terms. This includes
previous dated-contract programs carrying a side-wide fixing timestamp: their
individual observation terms remain auditable, but executable schedules require
explicit rebooking under the current format.

Verification covers 648 managed core checks, 85 rate checks, API checks, 838 web
checks and 171 swap browser checks. Disposable-database checks exercise current
futures policies, explicit model commands, indexed fixing corrections, scheduled
synthetic and dated-contract booking/pricing/settlement/risk replay, and coherent
malformed schedule programs. Independent review covered source
admission, retained pricing, lifecycle behavior and amendment boundaries.

Remaining compatibility should be identified by actual callers and persisted
contracts, not by searching for version suffixes alone.

Generated-close and existing-close jobs retain distinct operation identities and
publication permissions while sharing pricing. Historical migrations and upgrade
checks remain necessary to reproduce supported database upgrades. Neither
migration history nor distinct current operations are duplicate pricing engines.


D268 adds a streamed Blotter valuation (`POST /api/trading/workspace/stream`: start count, complete rows per trade as they finish, totals once at the end). Under D276 the initial trade view uses those frames to show completion progress, keeping valued rows private until the complete result is validated. D479 adds an independently authorized, bounded preview of booked facts during this wait. Refreshes and pivot views retain the `progressive` whole-workspace read.

D478 aligns the initial stream's deadline with the 60-second asynchronous
workbench read limit and supplies its browser deadline through bootstrap.
Preparation, valuation and the final authority recheck share that bound.
This removes the shorter first-navigation cutoff; reducing whole-portfolio
read latency and hosted release qualification remain separate work.

D479 uses the existing first page of at most 64 booked positions without another
read or automatic page traversal. Full financial results still publish together.
Further latency work must measure preparation, database reads, pure valuation,
wire bytes and rendering separately. Current product runs share a connection
and mutable request caches, so concurrent enumeration is not supported. D486
implements bounded Side-row preparation and independent PPA pricing sessions
after sequential admission. Workers release completed unit graphs while retaining
reusable admitted prices. Exact serial/parallel parity covers shared retained
Sides, DST, frozen prices, duplicate unit/measure reuse, ordered failures and
cancellation. Publication rechecks the exact inputs used in a fresh authorized
transaction without reconstructing the position directory; controlled revocation
checks cover stream and progressive reads.
The [local comparison](verification.md#bounded-ppa-pricing-parallelism-2026-11-29-local)
measured a 19.5% shorter fully populated browser-grid wait for the combined
long/multiple-contract workload (11.68 to 9.40 seconds). A separate two-CPU run
with the 3 GiB API limit completed every workload at a 2.444 GiB charged-memory
peak, with no memory-limit or OOM events. The unchanged stream-overhead guard
and corrected historical timezone check pass. This single-request qualification
does not establish concurrent-user capacity, hosted timings or cold-login latency.
Compression or another wire format requires a measured transfer bottleneck.

D495 adds catalog-only futures entry and bounded prepared gas/swap pricing.
Gas summary reads omit inspection-only schedule projections. Shared exact swap
units retain one evaluation, and sequential hydration/publication surrounds at
most two pricing workers. PPA frame choices and discount evidence use compact
identity-preserving projections. The owned mixed-stage benchmark and fresh-login
browser runner provide repeatable measurements; release qualification must still
establish the actual hosted timing and the deployment's memory limit.

Blotter preparation now reuses each projected scheduled swap's exact retained
unit valuation within its authorized read, applying each position's quantity
separately under D146. Settlement lifecycle remains specific to each binding.
PPA cadence checks index exact interval bounds, and dependency discovery resolves
each selected curve/month/settlement combination once per call. These changes
preserve exact financial and historical contracts; local measurements and their
limits are recorded in [verification](verification.md#blotter-read-preparation-2026-11-01-local).

D283 defines saved date lists and symbolic date mappings as inputs to instrument
and curve authoring. Implementation is local and in progress. Date imports and
shared context resolution are implemented; full demo provenance and editable
native curve definitions remain to be completed and qualified.
D318 starts native curve authoring: Define a curve on Curves & prices validates a
definition and previews its rolling contract window at the header's selected close ([curve definitions](curve-definitions.md)).
D357 adds generated daily schedules and date-list mappings; D358 saves, publishes
and edits definitions, including interest-rate curves whose tenors roll with the
context date. D359 admits published interest-rate definitions into market
revisions with one series per tenor, gives them their own currency, unit and
conventions, discounts payment dates from them and removes literal-maturity rate
curves; the hosted demo's dated curves are replaced in a schema window. D362 admits
contract-curve definitions at a named close. Remaining: admitting windows from generated
schedules or business-day offsets; the Coming soon rate conventions (30/360,
ACT/ACT ISDA, semi-annual and quarterly compounding, cubic-spline and
monotone-convex interpolation, basis-point marks), each with a consumer and
independent oracles; removing the now consumer-less interest-rate specification
table; and bootstrapping zero curves from market instruments (overnight fixings,
futures, OIS swaps), which has no current consumer and is not planned.

D286 local increment: separate crude reference selection, user-zone instant
entry/display, and explicitly versioned independent PPA side composition.
Local qualification covers mixed native quantities, capacity-set parity in direct
runtime writes, exact replay/amendment, source/link ordering and display-zone
changes during authoring. Independent asset normalization sets, partial-month
capacity, arbitrary REC inventory and composed break-even/monthly settlement
remain outside this contract. Production activation remains separate.


### Page restoration and Blotter reuse (D298)

Reference category sources are declared by the server and validated independently
of pricing definitions. Reload restores the current permitted page, with explicit
reference/risk addresses taking precedence. Only a page identifier is persisted.
Power TOUs keeps its historical context and shows a working-data requirement
instead of loading current-only definitions; returning to working data restores
the page. Working-close changes preserve the independent TOU editor.

Completed Blotter values stay in window memory across page visits. Reentry checks
current authority and an opaque version of the exact server selection and durable
publication/display heads before showing retained rows. Unchanged reads avoid
position and valuation requests; changed versions reload. D317 applies this same
path to the currently selected sidebar view and retains completed risk lenses
and the expanded report's factor selection. Pending display work is cancelled
on exit without discarding completed results. Position details expose existing
backend side schedules on their own tab instead of drawing a curve. Failed or
superseded checks cannot reveal retained values. Explicit Refresh remains a new read.

D317 adds bounded authorized change waits while an ordinary Blotter is visible.
Completed native values patch the existing grid and briefly highlight changed
cells; equal graphics and detail presentation stay mounted. Unsaved editors defer
updates. Temporary read failures retry the last unapplied server head, while a
business refusal keeps previous values explicitly stale until a later head or
Refresh. Selected pins, historical context and complete pricing scope do not
change as a consequence of a notification.

The freshness head includes interval-series and collected-price publications,
shared deal precision, workspace reference labels and all current context-capture
source streams. New input streams must extend this head before their values are
eligible for browser reuse. This increment does not persist values across reload,
introduce a shared pricing cache or subscribe ordinary working pages to the
header's Live financial-context policy. D317 reuses the head for presentation
refreshes under each page's existing selected context. Migration 0174 requires
normal qualified schema release handling; D317 adds no migration.


### Parametric risk increment (D299)

Delta-normal VaR/ES now consumes D296 aligned history through complete native
finite differences, explicit sample/drift/confidence/tail policies and exact
portfolio moments. Risk displays distributions, signed book/factor contributions,
correlation and local agreement evidence. One complete job retains source/clock
receipts for fenced replay; an authorized paged archive discovers completed
reports independently of recent recovery jobs. See [the implemented contract](parametric-risk.md).

### Historical risk increment (D305, R5)

[Historical simulation](historical-risk.md) implements exact empirical inverse-CDF
VaR and fractional-tail-mass ES from complete full-PV sibling scenarios. The same
current portfolio, quantities, time, fixings, rates and option calibration remain
frozen. Zero/repeated rows keep their probability mass; book/trade quantile/tail
allocations reconcile within native measure/currency partitions. Guided automatic
history preparation, distribution/loss widgets, sample PV drilldown, a matching
same-job normal comparison and the completed archive use the existing custody,
worker and authorized report operations. Migration 0189 extends private retention
contracts without new tables or broader observation grants.

The bounded qualification includes two no-look-ahead frozen-forecast HPL fixtures;
an operating rolling-backtest service remains work. Full Monte Carlo is the
reference before PCA/hybrid approximation. EVT requires separate tail qualification.
Production activation requires a separately qualified schema release.

### Shared physical lifecycle design (D303, P44)

The agreed design direction uses object-oriented reuse across physical gas, crude,
LNG, NGLs and power: individually owned physical Side schedules, a shared facility
quantity ledger where several trades/counterparties participate, and explicit allocations
between them. It builds on Instrument/Side and guides future extensions. The local
[design](physical-lifecycle-design.md) and [developer guide](physical-lifecycle-extension-guide.md)
define proposed object responsibilities, booked physical DeliverySchedules over
retained geometry, explicit operational quantity tracks and strategy boundaries,
source/occurrence/cash lineage and independent qualification cases. Independent
resource/movement scheduling is added only for a selected concrete consumer.
The multi-counterparty facility specimen selects one shared flow/measurement and
explicit allocations to individually owned booked physical schedules. Schedule,
reconciliation and constraint views use those same authoritative facts. Gates
cover source/target conservation, correction history, counterparty isolation,
explicit versioned operating limits, preserving measured breaches, enforced-plan
races and scoped idempotent notifications. Cash-settled hedges affect risk without
creating a physical flow; physical netting/curtailment requires a selected model.

The proposed sequence first preserves current crude/swap contracts, selects one
explicit synthetic gas lifecycle, proves reusable allocation/determination/cash
behavior with those consumers, and adds a power interval specimen. Shared LNG/NGL lifecycle adapters
remain future contract selections; existing LNG cargo booking keeps its current
qualified contract. No new table, commodity capability, cash rule,
PPA acceptance workflow or implementation authorization follows from the design.
Current gas/power/PPA and separate-master crude restrictions remain unchanged.

The [implemented facility increment](facility-quantity-ledger.md), migration 0184,
includes same-basis quantities, explicit allocation plans and versioned
native-period maximum assessments for retained gas days. The Facilities UI and
HTTP operations share authorization, receipts and backend quantity rules; trade
Sides show only their own read-only allocation track. Triggers enforce immutable
chains, conservation and exact references. Metadata/clock revisions cannot mint
capacity. Remaining slices include broader facility-to-point relationships, additional
final-input profiles, external source evidence and notification dispatch. Billing,
fulfillment and cash remain governed by their existing contracts.

### Monte Carlo risk increment (D307, R6)

[Full-PV Monte Carlo](monte-carlo-risk.md) uses an explicit additive Gaussian
model over the complete captured joint sample covariance. Exact singular-aware
LDL, counter-addressed seeded normals and an explicit native rounding boundary
supply reproducible full-factor shocks to the shared frozen PV loop. Empirical
VaR/ES, signed native book/trade allocations, loss/path drilldown, covariance
graphics and prefix convergence accompany a conditional 95% VaR sampling interval
with explicit unbounded endpoints. Guided setup retains EOD official-close
history and lowers its visible starting path count to the selected scope's work
budget. One complete retained job reuses source/clock/engine/attempt custody;
migration 0190 adds no raw grants or tables. D311 adds separate Hybrid Monte Carlo
valuation; EWMA, EVT
and the operating rolling-backtest service remain separate work. Production
activation requires a separately qualified schema release.

### PCA and hybrid qualification increment (D308, R7)

[The optional Monte Carlo analysis](pca-hybrid-risk.md) supplies deterministic
standardized PCA loadings/eigenvalues, ideal residual/cross covariance and complete
native-vector reconstruction checks. Black-box half/nominal/double FD fits every
native delta and selected actual-direction diagonal/mixed curvature. Every
candidate path is compared with its complete full-PV reference. D309 refuses
failed qualification by default; explicit user opt-in permits fallback of whole
valuations across bindings or the whole portfolio. With that opt-in, shared
fitting-domain failure falls back every valuation. Risk/Blotter reports add
comparison, residual, classification and actual extra-work widgets. Migrations
0191–0192 retain the explicit optional policy and fallback consent on the
existing job without new tables or grants.

This increment qualifies candidate models and adds work. D311 below adds a
separate explicitly approximate execution contract with its own accuracy/cost
evidence;
a pass on one captured seed/run never establishes global eligibility. Per-valuation
isolation of a failed shared FD batch, EWMA, EVT and operating rolling backtests
remain subsequent work. Schema activation stays with the separate release process.


### Remaining risk delivery sequence

The report workspace, shared scenarios, aligned history, parametric VaR/ES,
historical full-PV VaR/ES, full-PV Monte Carlo and PCA/hybrid qualification are
implemented in their documented bounded contracts. D309 makes full-PV fallback
an explicit opt-in. Merged implementation and production activation remain
separate statuses.

R7 now also includes **Hybrid Monte Carlo valuation (D311)**: explicit approximate
selection, native deltas/PCA curvature, independent seeded validation indices,
observed-panel error graphics and retained work. Strict failure stops the run;
only explicit opt-in permits all-path/all-holding full-PV fallback. Full-reference
linear/quadratic oracles and missed-panel nonlinear cases qualify the bounded
contract, not arbitrary future portfolios or tail accuracy. See the
[implemented scope](pca-hybrid-risk.md#hybrid-monte-carlo-valuation-d311).

1. **R8: EVT tail risk.** Fit a separately selected unconditional peaks-over-threshold
   model to eligible retained historical portfolio losses. Show threshold and
   exceedance counts, tail fit/stability, uncertainty and VaR/ES where defined.
   Refuse insufficient data, failed fitting or invalid support; non-finite ES must
   be reported as unavailable. Do not silently switch methods. Conditional
   volatility filtering requires its own qualified extension.
2. **R9: operating daily reports and rolling backtests.** Extend the existing
   archive and frozen-forecast fixtures into an authorized forecast/history and
   hypothetical-P&L workflow with matching horizons, visible exceptions and
   retained exports. Preserve no-look-ahead holdings, observations and corrections;
   report sample limitations. Recurring execution requires explicit configuration
   through the existing automation boundary.

### Curve-owned shock defaults (D502)

Merged (D502): a curve owns the default size of its price shock
([risk engine](risk-engine.md#curve-shock-defaults-d502)). Futures and forward curve
definitions and custom curves are published with one, seeded curves receive one by
dated revision, the risk catalog states each target's default, and the Risk view's
presets can run with them. Merged (D506):
existing-close risk jobs can size each factor by its curves' default, refusing a
job that has a factor without one, and one operation, used by the Risk view and
`tools/curve_shock_backfill.py`, records first defaults in trading ticks for held
curves that have none. Remaining, each its own increment with its own checks:

1. **Generated pilot closes.** Pin each factor's resolved default between the
   preflight and the report, then admit `curve_default` there too.

2. **Volatility surfaces as priced market objects and volatility defaults
   (D512; Increments 1 and 2 merged on `master` under D513 and D514;
   Increment 4 merged on `master` under D518; Phase B scheduled close-triggered
   fitting merged on `master` via PR #466 under D521; Increment 3 sticky-moneyness
   dynamics merged on `master` via PR #466 under D522).**
   Approved in [D512](decisions.md#d512--volatility-surfaces-as-priced-market-objects)
   ([design](superpowers/specs/2026-12-01-vol-surface-market-objects-design.md);
   [Increment 1 plan](superpowers/plans/2026-12-01-vol-surface-definitions.md);
   [Increment 2 plan](superpowers/plans/2026-12-02-vol-surface-valuation.md);
   [Increment 4 plan](superpowers/plans/2026-12-03-vol-surface-shocks.md);
   [Phase B close-sweep plan](superpowers/plans/2026-12-03-vol-surface-close-sweep.md);
   [Increment 3 sticky-moneyness plan](superpowers/plans/2026-12-03-vol-surface-sticky-moneyness.md)).
   Delivery sequence:
   - **Increment 1 (merged on `master`, PR #441,
     [D513](decisions.md#d513--volatility-surface-definitions-and-dated-absolute-default-shocks),
     migration `0465_vol_surface_definitions.sql`; not yet deployed):**
     versioned surface definitions and dated `absolute` default shocks in
     `market_data` (`ReadMarketData` / `WriteMarketDefinitions` /
     `SealMarketDefinitions` without `ReadTrades`), D408 option analytics
     consuming the pinned default shock, worker attempt fencing, D238 fit retry
     across shock revisions, explicit multi-definition ambiguity refusal, and
     **Reference Data → Curves → Surface definitions**.
   - **Increment 2 (merged on `master`, PR #441 with PR #448 integrated,
     [D514](decisions.md#d514--certified-per-product-volatility-surface-bindings-and-opt-in-surface-backed-option-valuation),
     migration `0466_vol_surface_bindings.sql`; not yet deployed):**
     certified per-product surface bindings (`ReadMarketData` /
     `SealMarketDefinitions`, zero `ReadTrades`, zero fabricated bindings),
     explicit opt-in `vol_surface_bound_v1` (`surface-bound-v1`) valuation with
     exact `option_implied_volatility_held_v1` parity and `CalibrationTreePrices == 0`,
     solver-policy parity (`vol_surface_solver_policy`), staleness refusal
     (`vol_surface_stale`), lifecycle/pilot-close refusal (`option_policy`),
     immutable risk-job pinning (`risk.job_vol_surfaces`) and attempt-fenced
     worker replay (`risk.read_job_vol_surfaces`), and **Product bindings** on
     **Surface definitions**.
   - **Increment 4 (merged on `master`, PR #461,
     [D518](decisions.md#d518--parallel-volatility-surface-shocks-relative-defaults-dual-vega-analytics-and-volatility-layered-price-steps),
     migration `0470_vol_surface_shocks.sql`; not yet deployed):**
     parallel `absolute` (`vega`, `CCY / vol pt`) and `relative`
     (`relativeVega`, `CCY / 1% vol`,
     `relative_annualized_volatility_parent_multiplicative_v1`) volatility
     surface shocks (`volatilityBumps`) and additive/multiplicative volatility
     stress layers (`volatilityStress`) on interactive and queued
     `vol_surface_bound_v1` portfolio Risk (`vol_surface_shock_policy` refusal
     under `option_implied_volatility_held_v1`), `relative` `(0, 0.5)`
     half-divisible default shocks on `market_data.vol_surface_shock_defaults`,
     single-axis dual `vega` and `relativeVega` D408 analytics without doubling
     tree solves, `PriceSteps` refresh under volatility layers, and Workbench
     UI controls and separate `Vega` / `Relative vega` displays.
   - **Phase B — Scheduled close-triggered fitting (merged on `master` via PR #466, [D521](decisions.md#d521--scheduled-close-triggered-volatility-surface-fitting-sweeps),
     migration `0472_vol_surface_close_sweeps.sql`; not yet deployed):**
     dedicated `vol_surface_close_sweep_v1` close-sweep enrollments per session
     and exact-version published surface definition list under minimal
     surface-fitting authority (`RunJobs`, `ReadMarketData`, `ReadTrades`,
     `PublishMarketData`; no `AmendTrade`/`BookTrade`; no agents),
     statement-level non-fit write guards and deferred `risk.jobs` sealing,
     live owner-authority wrapping on `risk.authorized(risk.jobs)`,
     unconfigured-session no-op, replacement-close refit, standard
     `vol_surface_fit_v1` execution by `openetrm_risk_worker`, and **Jobs →
     Volatility surface close sweep** UI. Hosted scheduler provisioning and
     default cutover to `vol_surface_bound_v1` remain separate release steps.
   - **Increment 3 (merged on `master` via PR #466,
     [D522](decisions.md#d522--sticky-moneyness-volatility-dynamics-transport-wing-rules-dynamics-named-greeks-and-pl-option-volatility-attribution),
     migration `0473_vol_surface_sticky_moneyness.sql`, including
     PR #462; not yet deployed):** nullable `transport_wing_rule`
     (`model_continuation_v1` | `refuse`, zero backfill), smooth-model
     `sticky_moneyness_model_v1` transport in `ConnectedScenario` keeping
     `FuturesOptionInstrument` surface-unaware, zero fallback on missing wing
     rules (`vol_dynamics_wing_rule_missing`) or gap expiries
     (`vol_dynamics_unfitted`), curve-stress `DeclaredPriceSteps` refresh,
     dynamics-named Delta/Gamma/Cross-gamma measures, explicit opt-in
     fixed-strike versus fixed-moneyness option volatility P&L attribution
     (`opening_central_greeks_with_volatility_v1`) with saved-report
     bound-surface reauthorization, and Workbench controls on Surface
     definitions, Risk and Trading P&L.
   - **Increments 5–8 (planned):** model-parameter and per-slice
     vegas; SVI with discrete and continuous butterfly checks and
     same-underlying calendar checks; over-the-counter coordinates with
     same-underlying time interpolation; and curve volatility marks plus
     explicit structured-transaction extrinsic bindings (gas exercise/swing,
     heat-rate calls, storage and toll extrinsic) sharing
     `PricingInputs.Volatility` so structured extrinsic positions and
     listed-option hedges reprice together under one surface shock.
   Parallel rate risk remains a separate increment.
3. **Other consumers.** Saved risk run definitions, the trading P&L report's
   opening Greeks and the joint-risk editor's derivative axes keep request-level
   sizes until they read defaults explicitly.

**EWMA calibration** remains a separate explicit estimator increment with its own
weighting/initialization and qualification contract. It is not silently bundled
into hybrid Monte Carlo valuation or EVT. No implementation, benchmark, production
capability or deployment is claimed by these remaining-work entries.

### UI read demand increment (D310)

Separate exact navigation metadata from observations and optional visual reads.
Scope contract history and source samples to declared input demand while retaining
same-statement visibility, correction branches, frozen pins and final authority.
Load optional board, dashboard and Blotter charts by visibility; settings by tab;
product directories by explicit page/search. Preserve whole-portfolio valuation
and risk. The [read contract](ui-read-demand.md) states the intentional directory
and portfolio boundaries. Database paging of all position-fact product adapters
remains a later increment; current response paging is not that qualification.


### Assistant page catalog and guide follow-up (D325–D326)

Identity-only page asks and dismissible, tracked guide controls are implemented.
Guide control states distinguish answer cancellation, active presentation,
Resume and Replay. Page navigation highlights visible destination content;
conversation/identity teardown clears prior narration. Disposable browser
regressions cover live updates, delayed verification, cross-turn controls,
completion reopening and identity reset. Hosted rollout remains separate.
Dashboard widget evidence and volatility reads remain outside the assistant until
named authorized operation consumers are classified and qualified. These pages
currently contribute page/context identity only; D327 adds native physical reads.
Arbitrary page controls, generated UI and business-effect walkthrough steps remain excluded.

Full operation discovery resolves against one read-local route-metadata snapshot
(D328), removing repeated grouped-route construction without extending the agent's
read limit. Reads and approved commands resolve in routing's collection of the
application's routes (D466) and no longer rebuild them. Other read latency and the security epoch
hold described in D245 remain separate work; this change is not a general
read-performance qualification.

### Unified catalogue and regional close sessions (D369)

Curve and publication authoring targets one active catalogue, without a separate
population selector. Exact saved references and historical knowledge remain
calculation inputs. Regional close sessions continue to select the official close
in force for their business day. Operational seed/repair installers are not public
application features.

Deployment requires an ordinary active catalogue containing the current business
objects, compatible published graph versions and exact official close inputs.
Deleting a selector alone does not qualify an existing separated dataset. Existing
business history must never be silently rebound or overwritten. No production
activation is implied by a local implementation.

### Exact temporal source resolution (D375)

Local implementation separates dated catalogue membership, retained native terms,
and exact pricing inputs. Recorded closes and execution envelopes carry explicit
source matrices and business dates. Current UI metadata follows its selected
snapshot. No production activation is implied.

Before release, complete mixed-product and retained-worker replay checks,
source-qualified authoring and booking checks, regional-calendar and browser
regressions, current-access revocation tests, generated-close/report capability
review, migration qualification on stock PostgreSQL, and independent adversarial
review. Initial catalogue membership must be published through the ordinary
operation; no historical publication knowledge is fabricated.

The current portfolio results bucket money by exact currency reference. To net
across revisions, the proposed first capability is an approved, versioned
same-denomination mapping with exact source and target currency foreign keys.
It admits only one-to-one amounts within a reference catalogue. Equal labels
or codes do not qualify a pair. Admission resolves the mapping at the selected
business date and certified cutoff and records its identity and target for
worker replay under current authority. Holdings and pricing axes keep their
native terms. Apply the mapping to exact reporting amounts and derivative
numerators before book aggregation. Group exact scenario losses or exposures
before computing VaR, expected shortfall or covariance. Qualify offsetting
positions, rational amounts, mapping changes between admission and replay, and
missing or revoked mapping evidence.

The normalized close report currently has a single definition contract.
A proposed mixed-source contract attaches model, position, dependency, factor,
discount and PPA evidence to their exact source part in the recorded matrix.
Reported cash separately carries its exact reporting currency. Admission must
prove every held position and required input is covered before calculation,
and native publication must verify each source-qualified receipt without
copying the close header's definition onto child evidence. Qualification
includes two sources sharing a local identifier, absent or revoked source
inputs, independent discount and PPA receipts, and worker recovery after the
first publication commits.

### Physical power forward-to-actual valuation (D376–D381)

Implemented bounded support includes published product splices, daily-to-monthly
location lookups, curve-owned hourly captures, sparse TOU demand, explicit DA
release replay, activation-owned actual history, booked native Side valuation,
firm hourly MW profiles and daily additive price shapes. The close comparison
separates fixing, remaining forward marks and capture corrections.

See [supported behavior and limits](power-curve-composition.md) and
[the booked numerical examples](power-booked-roll.md). Monthly shaping,
residual/nested calibration, subhourly graph products, an hourly profile editor,
graph worker execution, ISO finality integration and cash/accounting remain
separate work. An affine compiled optimization remains unmeasured.

D404 adds correlated asynchronous responses to named main-workbench reads.
Local checks qualify ordinary-HTTP/SSE business projection and exact financial
value parity, mixed concurrent curve/Risk work, independent page progress,
cancellation and late responses, account and historical-context changes, and
hosted sign-in revalidation. Actual VaR/ES configuration and retained-report
consumers keep their explicit statistical method policies. Progressive row
delivery and retained command recovery keep their separate contracts. Broader
operation coverage and throughput claims require
consumer-specific qualification; a transport design alone establishes neither.


### Assistant context and prompt configuration (D407)

The local implementation removes automatic market-frame capture and bundled
assistant guidance. Settings owns versioned application, page, tool and provider-test
text, with no production seeds. Qualification covers no-data questions, exact requested
financial reads, retained close aliases, configuration changes, authority and deadline
fencing, upgrade drift and browser behavior. Hosted configuration, publication and
rollout remain separate operations; no production activation is implied.

### New trade page and grouped instruments (D421)

New trade is a sidebar entry and a presentation of the Blotter's page: grouped
instrument chooser, tickets at the page's width, a booked trade followed on the
Blotter. Presentation only. Remaining: stay on the page for the next trade once
booking receipts carry the trade reference (backend); one order of parts for every
ticket using the description-driven layout. **Gas storage** and **Heat-rate call
option** now open their own tickets in the Structured group.

### Trade actions, adjustment drafts and one-trade risk (D424)

New trade's instruments are one grouped bar. A position's details offer Close out,
Amend, an increase, a reduction and Risk as buttons; the backend drafts an
adjustment for a stated quantity beside the close-out draft; Risk from a position
runs for that trade. Remaining: termination and novation (drawn Coming soon);
adjustments of scheduled swaps and of instruments the close-out draft does not
support; a position's own retained risk run beside the desk's.

### Amending a running trade (D439–D441)

A forward PPA amendment may move the end later, and the desk asks for a new
commercial confirmation only when a revision changes commercial terms. Remaining,
A running scheduled swap is amended from a later month forward with its started
months locked (D441). Remaining, in order: scheduled swaps across market definition
revisions, with power-hour quantities, factor contracts or official daily exchange
settlement, their termination, their net settlement settings and scheduled
lifecycle jobs after an amendment, and swap coverage in the general trading P&L
report with an Impact of amendments column, and an order rule for a swap amended
at an earlier As of before any settlement command exists (D442 covers recorded
settlement activity only); running physical gas across billing, payments,
delivery operations and rights (D470 covers delivery quantities); gas storage, after a started
contract can be valued. Also remaining: generated confirmation documents for new
bookings and amendments; a confirmation for a termination; a correction label for
exchange-traded edits; the amendment preview stating whether a confirmation will
be needed; listing the trades bound to a superseded definition revision and
moving them by amendment; and the trade types with no amendment. See the
[design](superpowers/specs/2026-11-20-running-trade-amendment-design.md).

### Managed risk workers (D429)

Jobs supports an installation-managed risk pool of up to two replicas. Disposable checks exercise two concurrent worker processes, direct repricing parity for three historical quote scenarios and browser controls. A disposable three-VM Swarm also qualified placement across two nodes, authenticated image pulls, private database connectivity, enforced limits, busy drain and worker replacement with financial replay. Target-host capacity and workload performance remain deployment gates. See [managed risk workers](managed-risk-pool.md).

The Infrastructure view adds owner-authorized active-job assignment cards, admitted book
details and links to retained risk jobs. It preserves whole-job worker dispatch
and unit valuation followed by declared quantity scaling. Host enrollment and VM
provisioning remain proposed; the guide distinguishes both from scaling existing
containers. Per-instrument dispatch, CPU/RSS telemetry and automatic Monte Carlo
path sharding are not implemented.

The broader local check completed two concurrent 1,024-path full-PV
Monte Carlo jobs (24 holdings, five exact valuation scopes, 66 factors) and a
complete 66-factor book ladder in five numbered parts, with exact direct/worker
parity and independent tail checks. Node placement was simulated. Longer
history/scenario evidence originally hit the 30 MB bound. D499 now implements
bounded chunk storage and exact client reconstruction for queued reports up to
256 MiB, with renewable publication and idempotent completion acknowledgement.
The previously refused 1,024-path long-history report passed at 36.4 MB with
independent tail checks. Direct-result, history and numerical-work bounds remain
unchanged. An isolated synthetic workload on two actual production-grid nodes
then completed paired 8,192-path runs. The sustained four-month scheduled-swap
pair took 259.764 and 235.339 seconds, returned 71.8 MB reports and passed exact
direct-prefix and independent complete loss/VaR/ES checks. Linux process RSS
high-water marks were 1,604.8 and 1,551.1 MiB under 2 GiB worker limits. The test
installation was removed; the main application/schema were not rolled out.
Maximum-size browser capacity, general deployment capacity and automatic
single-job sharding remain unqualified or unimplemented. See the dated
[local](managed-risk-pool.md#local-workload-evidence-2026-11-30) and
[target-grid evidence](managed-risk-pool.md#target-grid-workload-evidence-2026-11-30).

### Ordinary read contexts

D434 covers the working custom-curve close calendar and the shared browser
As of selector. Preparing, applying and restoring a historical cutoff use the
tab's in-memory selection. Explicitly saved results own their exact inputs.
Remaining work includes the standalone hourly interval reads, working trading
reads that return replayable context IDs and callers of the cookie-only
retained-context API. Migrate each with its existing save and replay consumers.

### Settlements view (D507)

Status: requirements agreed under
[D507](decisions.md#d507--settlements-shows-determined-obligations-and-recorded-cash-from-their-native-ledgers-requirements-agreed-design-proposed);
the design below is proposal P47. Nothing is implemented. Phase S0 must close
before any code is written.

This read belongs to the Settlements workspace of the
[counterparty statements design](superpowers/specs/2026-12-02-counterparty-statements-design.md)
(P46). That design is per counterparty and agreement, and documents gas first.
This one is across counterparties and products. They share one set of typed
product adapters: P46 Phase C presents them as one counterparty's open items
with aging, and this read presents them as cash in and out. Neither builds a
second adapter for a product, and this read adds no table, so P46's rule against
a generic source column or a duplicate obligation registry holds.

The read is not a thin layer: each source needs its own authorized read
operation, and the main risk is a wrong or partial total. The sequence proves
the contract on two unlike sources, including the hardest counting case, before
it widens.

#### Proposed contract (P47)

Lines. Every source maps its facts into three kinds of line:

- An obligation: an accepted determined amount, provisional or final as its
  source stages it, original or correction. Its amount is the determination's
  own contribution, never a restated total.
- External cash: one line for each movement with a counterparty, such as a
  payment, a receipt or a reversal.
- An application: how a movement or a non-cash discharge reduces obligations.
  Gross allocations, net-settlement applications, zero-net discharge and credit
  applications between an opposite payable and receivable are applications.

Each line carries its source family and native identity, a typed owner (trade
binding, native holding or account, or netting agreement), the exact currency
identity, the exact amount, its parties, its times and its lineage. A line also
carries its agreement code where its trade revision has an admission, so it can
be traced to its P46 statement. One sign convention applies, the one P46 and the
native ledgers use: positive is received by the booking legal entity and
negative is paid. Each adapter states its mapping and proves it with an
independent example.

Counting rules. These decide whether a total is right:

1. Determined sums obligation contributions. A document that groups
   obligations, such as a monthly gas bill or a crude or LNG document, is
   lineage and adds nothing. A voided invoice leaves determined through its
   void record.
2. External cash counts each movement once. Where one movement is also stored
   as per-trade or directional rows, those rows are applications:
   - Cross-trade net: the `settlement_data.netting_payments` header is the
     movement. A reversal is the opposite movement, recorded only as a
     `netting_events` row. An allocation amendment moves no cash. The per-trade
     `swap_cash_payments` rows that `netting_attributions.child_id` names are
     applications; their record kind does not distinguish them.
   - Gas imbalance cash-out: the `trading.gas_cash_settlements` header is the
     movement, and the directional legs it references in
     `trading.gas_cash_payments` are applications.
   - Same-trade swap net: the payment header counts once and its allocations
     are applications.
3. Applications sum to their movement, or to zero for a non-cash discharge.
4. Counterparty, legal-entity and currency filters total external cash. A trade
   or book filter totals applied cash, because one movement can span trades and
   books. The page labels which measure it shows.
5. Some stores revise a payment by appending a revision that supersedes the
   last: the shared recorded-cash layer, gas payments, owned-gas fee payments
   and futures delivery payments. For these the view counts the latest revision
   known at the cutoff, once. The adapter selects that revision by knowledge
   first and only then applies the As of to its paid instant; filtering by paid
   instant first would bring back a superseded amount. Earlier revisions are
   history on the line. Stores that reverse, such as swaps and fixed-price
   crude, show the original and the reversal as two lines.
6. An item with no amount, such as an unassessed commission (D494) or a period
   not yet determined, is counted in the coverage statement. It is never shown
   as zero.

Parties. No cash table stores a payer or payee, so each source declares its
rule and none is inferred:

| Source | Cash counterparty |
| --- | --- |
| Bilateral trades: swaps, gas, crude, LNG | The counterparty of the trade revision that the determination cites |
| Execution and clearing commissions | The executing and clearing broker respectively (D494), of the revision the determination cites |
| Futures variation margin, listed-option premium and physical-delivery principal | The clearing broker of the trade revision the cash belongs to (D507). A self-clearing firm records the clearing house as that broker |
| Cross-trade net cash | The agreement's exact party pair (D501) |
| Owned gas, custody, transport and operator cash | The party its native terms retain, shown exactly or as unknown |

Cash takes the parties of the obligations it is applied to. If neither rule
resolves a party, the line shows unknown; it never falls back to the trade's
latest revision. Payer and payee follow from the sign. This read shows no bank
or remittance details; P46 keeps our remittance instructions with its documents.

Time. A line keeps the source's effective instant, its knowledge instant from
the publication's knowledge receipt, and its money date: the due instant of an
obligation or the cash instant of a movement. Every native cash store reaches a
knowledge receipt, directly or through its operational event row. Cash recorded
later for an earlier date is absent before the cutoff at which it became known
and present after it with its original date; comparing two cutoffs labels it a
prior-cash knowledge adjustment, as the [swap bridge](swap-settlement.md) does.
Some sources refuse a record dated behind later activity, which limits where
this case can arise.

Measures. Determined, external cash in and out over a period of money dates,
applied cash, and open amounts. Where a native read reports an open amount the
view shows it. Otherwise it follows P46 Phase C: determined less paid at the
grain at which that product's ledger discharges cash, labelled partial where
determinations are incomplete. The view adds no further balance rule. Realized P&L is a P&L measure
under each report's recognition policy; totalling it beside cash would count the
same money twice. It stays out of these totals and a line links to its P&L
report. The owner's "realized" means actual amounts as opposed to forecasts
(D507), which determined and cash already are.

Coverage. Every response states which source families it includes for the
scope, which it does not, and how many items have no amount yet. The page never
presents a partial total as the whole.

Reads and paging. Swap, netting and gas-bill tables have no runtime read; they
are reached through per-trade or per-agreement definer functions. The existing
`security.read_cash_payment_ledger` needs `RunScenario`, takes an explicit book
list and stops at 20,000 rows without paging. S1 therefore adds native read
operations, as migrations with functions and no tables, written as the typed
adapters P46 Phase C also uses. Each carries its own visibility logic and needs
authorization and temporal review. Totals are
evaluated over the whole filtered scope under a stated bound and refuse above
it. One resolved context is pinned across the pages of a read.

Documents. P46 Phase E records a counterparty's invoice or statement as it
arrived and matches it to the expected lines; this read adds no document record
of its own. D507's selections apply to Phase E: the file is stored in the
database, it is recognized by the SHA-256 of its content whatever name it is
uploaded under (D238), and its record keeps bitemporal revisions. Proposed for
Phase E: reuse the table that already holds agreement files (`desk.documents`,
migration 0377: PDF only, at most 8 MiB, no raw access) with its own reader,
writer and permission, and identify a received document by its receiving legal
entity, issuer, class and the issuer's document number, so that a re-scan with
different bytes is a new revision of the same document. Because identical
content is stored once across document classes, retention is decided on the
records, not on the store. An object store would add a credential, a second
consistency boundary and separate retention controls; revisit on a measured
threshold of total size or backup and restore time.

Agent. After P46 Phase E, an agent may read a stored document and propose its
fields and candidate matches for review. Sending a document to a model provider
needs the installation's explicit admission of that use; nothing is routed
silently. The [provider adapters](provider-adapters.md) send text and function
tools today, so document input is a new capability with its own qualification.
An accepted record retains the document digest, the extractor's identity and
version, and the reviewer. Provider types stay out of domain contracts.

Access and place. The read is a page of P46's **Settlements** sidebar group.
It is the list of that group's **Cash** page (D507; the owner deferred this
choice to the maintainer on 2026-12-03). P46 Phase D later adds its recording
actions to that page, and **Accounts** stays the view of one counterparty. Records are shown in the shared filterable tables with paging;
selecting a row opens its lineage, applications, evidence and owning operation.
The read needs P46's `ReadSettlementStatements` with the reader permissions its
roles carry (`ReadMarketData`, `ReadTrades`, `ReadTradeParties`, `ReadPhysical`,
`ReadRecInventory`, `ReadGasOwnedHoldings`). It adds no role. P46 Phase A
(D515, merged) adds that permission and the `settlement_officer`
role, and its screens add the Settlements group with its Statements page; Phase B
(D523, merged in PR #463) adds the Documents page. S1 adds its read to that group as the
Cash page. Authority is workspace-wide.

Rejected. A unified cash ledger that products write to: a second copy can
disagree with the first, and immutable records would need conversion. A derived
settlement index maintained by every write: parallel persistence, to be
reconsidered only if the stated read workload fails, as its own decision. One
SQL union over the native tables: it double counts movements stored twice and
repeats each source's visibility rules. A translated single-currency total.
Taking the trade's latest counterparty as the payer for every source. Letting
an agent record an extracted invoice or payment without review. A sidebar
group, role, adapter set or document store beside P46's.

#### Sources to read

Schema inventory at migration 0457. It lists where facts are stored, not
qualified adapter contracts. S0 confirms every row, and each adapter re-verifies
its source before it is written.

| Source family | Obligation ledger | Lineage, not summed | Recorded cash | Owner |
| --- | --- | --- | --- | --- |
| Shared recorded-cash layer: listed-option premium, futures variation margin, commissions, gas custody and transport financial cash | The booked cash instrument or the determination bound to each cash membership: `settlement_data.futures_margin_determinations`, `settlement_data.execution_commission_determinations`, `trading.gas_park_custody_cash_members`, `trading.gas_transport_financial_cash_members` | Margin runs; unassessed commissions carry no amount | `settlement_data.cash_payment_revisions` (D386), superseding revisions | Trade binding |
| Financial swaps | `settlement_data.swap_determinations`, by contribution | Occurrences | `settlement_data.swap_cash_payments` with reversal lines; `swap_payment_allocations` are applications | Trade |
| Cross-trade swap netting | None of its own; it discharges swap determinations | `netting_events`, `netting_lines`, `netting_attributions` | `settlement_data.netting_payments` header; reversal as an event | Netting agreement |
| Gas daily billing | `trading.gas_cash_determinations`, by contribution | Monthly `trading.gas_bills` | `trading.gas_cash_payments` with allocations, superseding revisions | Trade |
| Gas imbalance cash-out and paired imbalance | To be confirmed in S0; `trading.gas_imbalance_applications` holds a determined cash amount with no payment store | — | `trading.gas_cash_settlements` header; its legs are applications | Trade or agreement |
| Owned gas, loans and operator claims | `trading.gas_owned_fees` | Loan-fee determinations, operator and claim settlement members | `trading.gas_owned_fee_payments`, superseding revisions. A loan repayment returns gas, not cash | Account or holding |
| Physical futures delivery | `trading.gas_futures_delivery_cash` | — | `trading.gas_futures_delivery_payments`, superseding revisions | Holding |
| Crude, fixed price | `trading.crude_invoices` less `trading.crude_invoice_voids`; positive amount with a separate direction | Receipts | `trading.crude_payments` with `trading.crude_payment_reversals` | Trade |
| Crude, indexed | `trading.crude_indexed_determinations`, provisional and final, by contribution | Documents and their lines | `trading.crude_indexed_payments`, signed, with allocations; `crude_indexed_credit_applications` are non-cash applications | Trade |
| LNG | `trading.lng_cash_determinations`, by contribution | Documents and their lines | `trading.lng_cash_payments` with allocations; `lng_cash_credit_applications` are non-cash applications | Trade |

Families believed to have no determination or cash store, to be confirmed in S0
and then named in every coverage statement: PPA (previews and payment
lineages only), REC forwards, thermal toll, battery and solar rights, heat-rate
calls, gas storage contracts, gas transport capacity and routes, projected
owned-gas cash-outs, swaps before their first determination and futures without
margin adoption.

#### Phases

| Phase | Deliverable | Gate |
| --- | --- | --- |
| S0 — Selections and contract | The owner's remaining D507 selection recorded, or its interim controls confirmed. The adapter shape agreed with P46 Phase C. Whether S1 includes the gas custody and transport financial cash that shares the recorded-cash layer, or names it in the coverage statement. The inventory above confirmed row by row. `docs/settlements.md` states the line shape, counting, sign and party rules and the coverage statement, with independent synthetic examples for two unlike sources | Examples reviewed before code; decisions updated |
| S1 — Read contract on two sources | The first sources the owner selected (D507): native read operations over the shared recorded-cash layer for futures variation margin, listed-option premium and commissions, and over financial swaps, including same-trade and cross-trade net cash. Context, legal entity, counterparty, currency, trade, book and money-date filters; keyset paging; per-currency totals under a stated bound; coverage statement. Its page in the Settlements group with shared tables, row details and links to owning operations | Cases ST01–ST12 below; independent review of authorization and temporal behavior; a stated read workload |
| S2 — Remaining native sources | One adapter per increment: gas billing; gas cash-out and paired imbalance; owned gas, loans and operator claims; physical futures delivery; crude; LNG. A product adapter that P46 Phase C has already built is reused | Each adapter's independent example; every balance equals its source's own page; the coverage statement names no excluded family that holds accepted cash |
| S3 — Agent proposals | After P46 Phase E: an agent reads a stored received document and proposes fields and candidate matches for review | Document input qualified through the provider adapters or local extraction; explicit provider admission; adversarial review of instructions embedded in documents; the manual path passes with no provider |
| S4 — Futures broker statements | Clearing account, statement lines from a received statement, matches to margin, commission and position lines; the broker's stated initial margin retained as an external stated requirement | Joins phase F of the [margin plan](cross-trade-netting-margin-plan.md); needs settlement prices the installation is licensed to use; statement formats other than PDF need a named consumer to widen the store; the trading P&L report's futures refusal resolved or stated |

Received documents and their matching are P46 Phase E, not a phase here.

Outside this sequence until separately decided: bank statements and balances,
payment dispatch, FX translation and reporting-currency
totals, journals and GL export, tax invoices and e-invoicing formats, book-level
authority and any initial margin calculation.

#### Acceptance cases for S1

Independent synthetic examples; expected values are stated before an adapter is
written. Amounts follow the sign convention: a payable is negative.

| Case | Required observable result |
| --- | --- |
| ST01 currencies | USD and EUR lines are never summed. Two revisions of one currency code also total separately. There is no grand total |
| ST02 sign and parties | A −300 payable and a +350 receivable show payer and payee by sign, from the trade revision each determination cites. A legacy trade without exact parties shows unknown |
| ST03 same-trade net | −300 and +350 settled by +50: external cash is +50 once, the applications are −300 and +350, and both obligations are discharged |
| ST04 cross-trade net | The +50 header is external cash once. The per-trade −300 and +350 rows are applications; a filter on one trade shows its applied amount and says so. An allocation amendment moves no external cash, and a reversal shows −50 |
| ST05 correction | A −300 payable and a +6 correction are two linked lines; determined is −294 and the original is unchanged |
| ST06 reversal | A swap payment and its reversal both show; external cash nets to zero and the outstanding amount is restored |
| ST07 superseding revision | A recorded 100 later revised to 120 counts as 100 at a cutoff between the two and 120 after, never 220. A revision that moves the paid date later does not leave the earlier amount counted |
| ST08 knowledge | Where the source admits it, cash dated 10 January and recorded 5 February is absent at a 31 January cutoff and present at a 6 February cutoff with its 10 January date |
| ST09 authority | A historical context is read-only and uses current authority. A reader who loses a required permission or the workspace membership reads nothing, history included |
| ST10 coverage | A scope holding a family without an adapter says so and its totals are labelled partial. An unassessed commission is counted as unassessed, not as zero |
| ST11 paging and bound | Totals do not depend on the page shown. One context serves every page, so pages neither repeat nor skip. A scope above the stated bound refuses instead of returning a partial total |
| ST12 brokers | A commission line names its executing or clearing broker; a variation-margin line names the trade's clearing broker, and a trade with no recorded broker shows unknown |

#### Legal and control questions

These need the owner and counsel, and the list is not legal advice. Until they
are selected, D507's interim controls apply: stored documents are kept and no
delete operation is built, an agent reads a stored document only where an
administrator has admitted that use for the provider, and settlement
permissions stay as they are.

- Retention and deletion. Stored documents are immutable. Commercial and tax
  record rules usually require keeping invoices for years, while privacy rules
  can require limiting or erasing personal data that an invoice carries, such
  as named contacts. S3 needs a retention period per document class and a
  lawful deletion path, which the immutable store does not have today.
- Stored copies. Whether a stored digital copy is sufficient, or an original
  must also be kept, depends on jurisdiction.
- Tax invoices. The application issues commercial records, not tax invoices.
  Jurisdictions with mandated electronic invoice formats or clearance need
  their own consumers.
- Trading recordkeeping. Derivative and energy-trading record duties are the
  installation's. Immutability and the access log help; no compliance is claimed.
- Confidentiality. Sending a counterparty's invoice or a broker statement to an
  external model provider can conflict with confidentiality terms or data
  residency duties. S4 needs explicit admission per provider or local extraction.
- Payment fraud. Changed bank details on an invoice are a common fraud route.
  P46 keeps our own remittance instructions and changes them only with a second
  person's approval. A counterparty's bank details are not stored, and no
  payment is dispatched.
- Screening. No sanctions or identity screening is performed. A payee named on
  this page is not a cleared payee.
- Separation of duties. P46 separates settlement setup from operations. For
  swaps, recording a determination and recording its cash both need
  `AmendTrade` today. Whether those need different people is a policy selection.
- Document access. Whether each read of a stored document is recorded, as
  access-log reads are (D504).
- Licensed inputs. Exchange settlement prices and some statement formats carry
  usage terms. The public repository keeps synthetic documents and prices only.

#### Documentation when a phase is implemented

Each phase updates `README.md`, the
[coverage map](front-to-back-coverage.md), [frontend wiring](frontend-wiring.md)
and [assistant workspace](assistant-workspace.md), adds its contract to
`docs/settlements.md`, and records only the checks actually run.
