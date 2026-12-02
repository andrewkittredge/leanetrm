# Current implementation record

## Current capability index

The [README inventory](../README.md#feature-inventory) groups implemented product,
market, risk, operating and assistant capabilities. Current amendments and cash
extensions are specified in [physical gas](physical-gas-side.md),
[gas billing](gas-cash-billing.md), [indexed crude](indexed-crude-cash.md) and
[certified LNG cash](lng-certified-cash.md). Side inspection is described in
[Side schedules](side-schedules.md).

The source inventory includes broker commission reporting, profile-timezone
instant controls and gas cash-out continuity; installed releases have separate
qualification and activation evidence. Cross-trade
netting/margin remains a [proposed design](cross-trade-netting-margin-design.md).
Historical milestone sections below retain their original evidence and bounds;
use the owning current contracts for subsequent extensions. New PRs must update
both their feature guides and affected overview/status documents under the
[documentation requirement](../CONTRIBUTING.md#documentation-is-part-of-every-pr).

The sections below retain implementation checkpoints and their original test
counts. Current feature contracts are linked from [architecture](architecture.md)
and [the plan](plan.md); installed release evidence is recorded in the
[hosted baseline](hosted-pilot.md#verified-release-baseline). In particular, D435
replaces the saved-context storage described by early checkpoints with
[operation-owned runtime contexts](ephemeral-context-cutover.md).

## Daily gas quantity rights (D457)

Migrations 0403–0405 install retained rights, whole-right election revisions and
atomic public admission. Partial installation preserves the published composition
writer and restricts swing operations. The final migration admits dated point
lookups and the selected monthly or whole-term constraints.

Managed continuous feasibility admits off-grid commercial amounts. The storage
proposal and swing comparison share exact layered optimization. The stochastic
valuation uses a common factor, a fixed six-hour grid and a separate remaining
choice for each assessable period under the same inception clock. The booked
ticket, schedule, Blotter, holding, P&L and leased risk jobs consume retained
terms and evidence. For measured seasonal and annual bounds and unsupported
geometry, see [verification](verification.md#daily-gas-quantity-rights-d457).

## Imbalance cash-out (D454)

A gas composition can book a pair of existing daily index payment Sides against
its physical source's reported operator balance. Exact statement-basis and
account-netting rules prepare a distinct `ReportedDayQuantity` occurrence input;
the shared lifecycle values absolute quantities and represents unassessed cash
as absent. Delivery and ordinary following payments retain their prior values.
No-cash-out canonical identities remain unchanged.

Migration 0402 stores the typed entry terms, independently admits the complete
pair, exposes the scoped temporal financial statement read and records atomic
net settlements linked to directional payments. The ticket authors one pair
card, reopens two native schedule memberships and displays the backend's daily
statement evidence in the Imbalance tab. Entry, trade, portfolio and retained
risk reports carry incomplete-subtotal flags and deduplicated missing-day counts.
P&L for cash-out bindings carries the complete native gas payment ledger and
separate opening/closing coverage. Revised payment facts replace their prior
flow. Joint risk retains coverage on each book's samples and derivatives.

Full gas, trading, managed and frontend qualification passed after independent
review. Exact check counts and remaining limits are recorded in
[verification](verification.md#imbalance-cash-out-d454) and the
[physical gas contract](physical-gas-side.md#imbalance-cash-out-d454).

## Curve Marks Editor (D453)

**Markets → Volatility & correlation** implements editable volatility grids
and correlation matrices, focused monthly strips, exact draft differences and
coverage, revision history, and addressed TSV previews. The browser presents
managed calculations using the existing tables, theme and charts. The narrow
layout uses a drawer for the inspector.

Migration 0401 reuses the existing mark facts and request receipts and shares a
private cell recorder with the legacy commands. An editor batch commits under
one publication lock and returns one receipt. Status can recover the original
accepted facts under current market authority without the original browser
frame. Before sending, the editor verifies that the exact command and captured
context proof can be restored from session storage. A committed publication
refreshes only matching editor inputs. Financial reads and risk runs retain
their own refresh and replay contracts.

See the [feature contract](curve-marks-editor.md) and
[qualification](verification.md#curve-marks-editor-d453).

## Independent gas charges (D450)

Gas composition uses the existing fixed Side for both lump-sum and
constant daily capacity charges. The immutable owning term retains its
physical clock and stated daily quantity. The membership represents that
quantity as an exact ratio of the holding base. Quote multiplier normalization
preserves the stated cash without rounding. The shared lifecycle builds day states per owning
slot and applies recorded remittances by exact saved occurrence.
Legacy no-charge canonical identity and following-payment coverage are
preserved.

Migration 0399 extends gas component terms, native booking and payment
admission. It keeps the raw stated price, quantity, clock selector and
payment terms with the exact authorized versioned references. The native
writer checks the shape, quote arithmetic and calendars; cash admission
checks the earned-day boundary and nominal sign. Charges remain independent
of exercise decisions and outside final daily billing. Migration 0400 checks
the first owned UTC start for both bases. Future-only replacement requires
unstarted original and proposed charges, and refuses a recorded payment on
an original charge regardless of its paid instant.

The shared ticket uses explicit calendar controls, basis-specific labels
and field refusals. The combined schedule preserves monthly capacity rows
and counts completions at each native row's end. Each Side inspector
shows exact retained intervals and cash states. Local verification passed
18 gas, 20 trading and 81 managed runner workloads. Gas and trading reported
208 and 489 owned browser checks, and managed reported 804 core checks.
Independent review of the corrections passed. See the
[verification record](verification.md#independent-gas-charges-d450) for the
full qualification results.

## European listed futures options (D449)

A listed futures option product may state European exercise. Its series are valued
by `european_futures_option_black76_v1`, the Black-76 formula in the project's
30-digit decimal, calibrated so the base value equals the option's daily settlement
and held under futures shocks; it declares no price step. The option valuation
policy names the model in an optional `european` member, and the Blotter, the risk
catalog, the trading P&L and strategy analysis state the policy that carries it. A
European series under a policy without the member, on the American tree, or in the
lifecycle projection and its reference strategies is refused by name.

Migration 0397 admits the style and refuses exercise and assignment before expiry;
migration 0398 lets a stored volatility surface name the formula's policy for a
European product. The ticket states Exercise and Settlement, and the lifecycle list
says why a European option cannot be exercised early. Existing products, bookings,
events, fits and retained results are unchanged. An expiry on the underlying's last
trading day and a margined premium are designed and not built. The real-browser
checks of this increment have not been run; see
[verification](verification.md#european-futures-options-d449).

## Exercise rights on a gas Instrument (D448)

The retained gas schedule accepts optional rights over disjoint entry sets.
It gates the ordinary Side rows by each day's decision and adds only undecided
holder-choice amounts. The existing inherited PV is used by previews, reads,
the Blotter and interactive and retained risk. Exact scenario reports carry
group metadata through normal unit valuation reuse. Ordinary Side balances own
paid cash, and gross exercised group values remain available separately.

Migrations 0392–0396 persist exact right terms and groups, curve/month
volatility and pair/month correlation marks, and immutable election revisions
and command receipts. They also admit exact-input volatility shifts in retained
joint requests and add an authorized read of election authoring predecessors.
The standalone gas ticket supports new and eligible amended terms. A structurally
valid missing-mark draft remains bookable or amendable through that ticket
with an explicit valuation refusal. The booked ticket retains the correction
action for an unpriced physical exercise. A valued ticket can show its exercise
groups even when multiple delivery clocks prevent a combined grid.
The main working Blotter can prepare and record physical elections under
current authority. Historical and secondary windows remain read-only.

The earlier D448 qualification passed 17 gas, 20 trading and 81 managed
runner workloads. Gas and trading reported 193 and 489 owned browser checks,
and managed reported 803 core checks. The complete frontend run and the counting
conventions are recorded in [verification](verification.md#exercise-rights-on-a-gas-instrument-d448).
Integrated CI is a separate merge gate.

## Instrument schedules and gas pricing entries (D446–D447)

Every sided Instrument now exposes a cached schedule and its sealed PV delegates
to that schedule. Plain evaluation preserves Side reuse and product checks;
retained evaluation supplies occurrence inputs while each Side executes its own
saved program. Gas owner facts are prepared once into entry day quantities.
Payment share, band/shortfall and own dates use exact arithmetic, including
repeating daily quantities, explicit zero and overpaid balances.

Migration 0391 stores reduced shares/parts, admits independent named daily/monthly
index payments and enforces bounded billing. Native checks independently validate
request/program agreement, and predecessor function definitions and privileges
are pinned. Completed old command replay and old identity bytes remain intact.
The ticket, shared conditional controls and Side inspection expose the terms and
provenance. Preview, trade, Blotter and queued risk report the same entry values.
Local verification passes the full managed (80 runner checks), gas (17) and
trading (20) groups. The fixed benchmark preserves evaluated Side work across
all six workloads. Results and limitations are in [verification](verification.md).
Local verification does not publish or deploy the migration.

## Selected gas delivery quantities (D445)

An independent physical membership may save `delivery_schedule_v1`. The gas
adapter selects final allocation, provisional allocation, scheduled or labelled
contract fallback under both time cutoffs. It reads manual and adopted facility
heads together, retains all agreeing evidence, and refuses conflicting winning
values. The shared held state and in-term lifecycle apply the selected quantities
to physical value, cash accrual and risk; payments and usage fees inherit their
source. A correction to zero accrual retains paid cash as an overpaid balance.

Migration 0390 adds the immutable typed term and one authorized valuation read;
retained schedule shapes and existing trades stay unchanged. Ticket and Side
schedule views show the choice, selected ranks, provenance and exact quantity
adjustment. The same policy is accepted by the administrator in-term load. Other
commodities, fuel links, nonlinear pricing, changed points and separate quantity
P&L attribution remain unimplemented in this increment. Publication and deployment
are separate from this local implementation.

## Structured trades and historical replay

To book a thermal toll, choose the contract that matches its terms under
**New trade → Structured**. **Operating right** opens the facility workflow for
a supplied-plan toll, battery or solar right. **Heat-rate call option** books daily exercises and
values the remaining strip before the first exercise using power and fuel forwards
and explicit spread-option marks. See [operating rights](structured-power-trading.md)
and [heat-rate calls](heat-rate-call-option.md).

**Gas storage** books a commercial entitlement with daily ratchets, fuel and
charges. A desk can record a feasible plan or request a proposal at selected
forward prices. Booking alone supplies no injection or withdrawal schedule.
The booked contract supports valuation before its first gas day. Facility
allocation, actual flows and settlement remain open. See [gas storage](gas-storage-contract.md).

Migration `0372` preserves the correction history for both spread-option marks
and gas storage plans. A fresh request recording a superseded fact at its original
effective time returns its earliest matching revision and leaves the correction
in force. Retrying the original request returns its recorded outcome.

## Park and Loan commercial profile (D406)

The [first Park and Loan profile](gas-park-loan.md) books explicit title-transfer
agreements through the shared ticket. It supports all four service and commercial
perspective combinations, one complete advance, partial and overdue returns,
independent fixed fee cash and bank-payment revisions. Future commitments do not
create actual title. Source-service contributions transfer once to native stock,
return obligations or claims and fee cash, with no duplicate ownership. The
ordinary Risk workspace selects its explicit
whole-book native ownership policy; authority and selected-trade restrictions
remain enforced.

Current-clock price risk uses ordinary black-box valuation and immutable shared
scenarios. Nine actual queued jobs, including selected-trade scope, match complete
ordinary and retained reports. Worker readers preserve exact source and scope,
original actor authority and current worker permissions. Economic continuation
of an unadvanced or source-known future agreement refuses until separately
qualified. The later [balance-fee](gas-park-loan-balance-fee.md) and
[retained-title custody](gas-park-custody.md) profiles document their own cash
and principal terms. Upfront fees and broader return terms remain open.

Local checks include 68 real application browser assertions, 20 independent native
whole-book PV/scenario checkpoints and a populated schema upgrade with nine
predecessor-drift refusals. All 738 managed core checks and all 1,889 frontend
checks passed. The required runner contains 190 commands.
Aggregate CI, merge and deployment remain separate. No production resource was
used for this qualification.

## Asynchronous workbench reads (D404)

The main application delivers 18 named curve, trading, Risk and Options reads through
HTTP admission and correlated SSE completion when bootstrap advertises
`async_reads_v1`. Views track their own progress and discard superseded results;
commands, retained job admission and progressive trade rows keep their existing
contracts. Detached workers capture explicit identity and context, and publication
revalidates current authority and exact source proofs. Cancellation includes an
admission fence for requests not yet admitted.

Local qualification covers ordinary-HTTP/SSE financial parity, separate database
sessions, navigation during held replies, hosted sign-in expiry, duplicate Live
generations and obsolete Risk display outcomes. At the D404 checkpoint, the
frontend and Python suites passed 1,866 and 122 checks respectively. Those
checks exercise the named consumers. Production throughput remains unmeasured. See
[the transport contract](async-reads.md) and [verification](verification.md).

## Explicit Side calendars and payment days (D403)

Supported swaps, scheduled power, PPAs, physical gas, crude and LNG now require
one immutable Side calendar policy with exact per-purpose bindings. Managed
previews, booking and retained execution use captured published calendars and
clocks; native admission verifies dates, quantities, source contracts and program
agreement. Published TOU terms are locked, linked schedules keep their source
ownership, and whole-term Sides retain multiple periods and daily observations
with monthly settlement.

Standard payments use `utc_payment_day_v1`. Users see the contractual UTC date,
including in filters, hover text and calculation evidence. Same-day unpaid cash
remains valued; later same-day fixing retains projection and risk. Actual events,
negotiated correction due instants and exchange expiry retain instant semantics.
Crude consideration and fee dates stay independent through invoice aging; gas
and LNG dates survive booking, billing and retained replay.

At the D403 checkpoint the runner required 185 commands, including 64 isolated
application previews across fourteen CI partitions. That checkpoint
passed 737 managed core checks, 88 rate checks, 1,806 frontend checks and 121
Python checks; these are historical checkpoint counts. Domain, native database,
populated-upgrade, agent and browser checks are
mandatory in the runner and CI. Independent adversarial review findings were
resolved with verified fixes. These checks use stock PostgreSQL 18 and disposable
synthetic resources; the required aggregate CI result gates publication readiness.

Migrations 0318–0337 preserve stored rows, retained bytes, invoices and completed
command outcomes. There is one supported execution contract: incompatible stored
trades need reviewed migration of their terms, exact relationships, identities
and retained programs. Existing application databases were not modified. Merge,
contract migration and deployment remain separate steps. See
[the decision](decisions.md#d403--explicit-schedule-purpose-calendars-and-utc-payment-days)
and [the time contract](time-and-schedules.md).

D391 adds [contract observation terms](custom-curves.md#contract-observation-terms-d391)
to custom curves, implemented locally. A `contract_observations` node sums
groups of weighted, averaged contract-position observations over a calendar month
or a trade month, optionally as a spread to a second position. Past days read
retained samples; the context day is frozen at the context frame's own
observation at the valuation instant, as the swap observation path does; later
days read the live context sample of the contract selected for each day.
Migration 0252 stores
the terms; the API
prepares and previews the node; the Curve builder edits it. The only consumer is
a synthetic crude formula curve. No Side, trade, ticket or cash consumer, explicit
roll boundaries or production activation exist yet: a published curve that reads
these terms, directly or through a published source, is not offered or accepted
as a trade projection (`custom_projection`).

D376–D381 add [physical power forward-to-actual valuation](power-curve-composition.md)
through existing product curves, physical mapping and native Instrument/Side PV.
The bounded consumer supports daily/monthly product splices, curve-owned captured
hourly settlement, explicit DA release replay, actual-only prefixes, retained
hourly MW profiles and additive shapes on daily native blocks. The
[booked peak/ATC examples](power-booked-roll.md) reconcile contractual close
value changes and visible corrections. Monthly shaping, graph worker custody,
ISO finality integration and cash/accounting remain separate work.

D340 moves physical work into **Scheduling → Physical operations**. The Blotter
keeps pricing, retained instrument overviews and read-only Side schedules. The
operations directory reads exact booked metadata without PV, refuses missing held
source metadata and follows the header context. Gas and crude reuse their native
workflows; gas billing has its own tab. Gas/crude/LNG overview presenters share a
physical outline with commodity-specific saved conventions. LNG operational
actuals and other unsupported commodity workflows remain explicitly TBD.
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

Status: local synthetic preview. This is a bounded
foundation with runnable market-data, trading and operational workflows. No
existing application or production resource is used by its checks.

Current product scope includes futures execution P&L,
[listed American and European futures options](futures-options.md), single-period and
[scheduled financial swaps](financial-swap-quantities.md), opt-in
[swap settlement and P&L](swap-settlement.md), and common
[PPA/heat-rate portfolio consumers](demo-instruments.md). Bounded physical
[gas booking and daily quantities](physical-gas-side.md),
[manual gas operations](gas-delivery-operations.md),
[final daily gas cash](gas-cash-billing.md),
[crude booking/risk](physical-crude.md) with
[delivery-to-cash operations](physical-crude-operations.md), and
[LNG cargo booking/pre-delivery valuation](physical-lng.md) have their own exact
contracts and limits. Gas compositions now support up to 1200 operating days,
future replacement amendments and independent indexed consideration through the
existing FloatingSide. Started-delivery cash lifecycle admission remains separate.
The [shared Side inspector](side-schedules.md#pricing-and-lifecycle-inspection-d352)
provides lazy, paged pricing and lifecycle facts through registered native readers
for gas, crude, LNG, PPA and supported swaps. This read-only consolidation does
not complete the general swap/PPA retained-program valuation cutover. Statistical
risk includes
[parametric](parametric-risk.md), [historical](historical-risk.md),
[Monte Carlo](monte-carlo-risk.md) and explicitly selected
[PCA/hybrid modes](pca-hybrid-risk.md). The [Blotter workbench](blotter-workbench.md),
[gas deal ticket](deal-ticket.md) and [market dashboard](market-dashboard.md)
describe current presentation. [Regional sessions](regional-closes.md) select
one close in force per business day, including the disclosed D334 historical
knowledge-cutoff exception. The detailed sections below include earlier
checkpoints; their dated counts, measurements and then-remaining work are historical
evidence. Current product contracts linked above supersede those older status claims.

D303 adds [facility quantities and physical Side allocation tracks](facility-quantity-ledger.md).
The Facilities page, SQL/HTTP commands and managed native-period maximum evaluator
share exact references, retained gas-day targets, immutable facts and actor-bound
receipts. Current and historical views show source/claim reconciliation; ordinary
trade readers see only their own planned Side amounts. Versioned maxima flag
reported breaches and missing/withdrawn rules remain unassessed. Existing direct
gas quantities, billing, PV and cash are unchanged. This first adapter supports
one delivery point per facility and one retained gas day; broader facilities,
commodity adapters and external notifications remain unimplemented. D321 later
adds explicit whole-plan final-input adoption for supported gas targets, now
consumed by the separate D338 final daily cash profile. See
[the lifecycle extension guide](physical-lifecycle-extension-guide.md) before adding consumers.

D302 adds [versioned operating settings and personal presentation](operational-limits.md#implemented-consumers-d302).
Assistant/access policies have separate current-human permissions, immutable
revisions and idempotent receipts; new turns, grants, sessions and invitations
retain their admitted policy. Profile preferences persist for the authenticated
human/workspace/example, including display zone and navigation presentation.
Process/connection budgets are explicit, and browser/gateway limits derive from
the server configuration. Gas and crude share retained program execution and
source admission; exact commodity identities and financial rules remain in the
domain. Migrations 0181–0183 and matching private configuration require a separately
qualified rollout; the remaining P42 inventory is still planned.

The managed [connected calculation engine](connected-calculation.md) now drives
saved [custom curves](custom-curves.md), their authoring UI, booked swap
projections, portfolio risk and retained worker replay. Explicit weighted
combinations can consume other computed curves, with nested input and output
shocks following the same connected graph. Agent proposals use the same backend
validation and open as unpriced drafts for human review. TypeScript remains
presentation only. The [large-graph benchmark](connected-graph-benchmark.md)
measures the compact integer execution kernel; end-to-end loading and large exact
financial workloads still need performance qualification.

Earlier foundation checkpoint verification (2026-10-17): 60 frontend, 102 managed core,
24 mixed-resolution managed, 29 rate, 31 shared temporal and 20 schedule checks;
173 stock PostgreSQL schema checks; 198 standard and 24 mixed HTTP, 14 schedule-storage,
50 temporal/security storage, ten persisted-adapter and 49 owned rendered-browser
checks pass. Three process-cleanup checks also pass. The standalone dependency
check and local documentation links pass. Earlier counts below describe their
individual increments, rather than additional current suites. These results
qualify the synthetic local preview; they do not establish production readiness.

The small [shared utility library](../src/OpenEtrm.Shared/README.md) provides
immutable date sets, rolling, UTC grids, dependency planning, exact rational/
rounding mechanisms and credential-free connection-budget validation. Named
financial definitions, reference identities, authorization, storage and numerical
policies stay with their domain owners. API and worker processes consume the
connection budget; gas/crude retained execution shares a domain base over the
existing Instrument/Side model. Historical date-set microbenchmarks qualify raw
in-memory operations only. Monthly generation and durable schedule authoring are
current temporal consumers; project instructions require TDD, DRY and explicit
quality review before check-in.

The blotter now separates numeric amounts from units and currencies. Its pivot
builder assigns row and column dimensions, backend measures and linked bar,
line or heatmap plots. Numeric sorting/filtering retains exact values, including
rational custom marks and PV; saved layout v3 retains chart choices. Charts use
the selected financial report scope before local grid filters. Price aggregation
supports exact minimum/maximum and explicit rounded arithmetic mean. Subtotals
and cell drill-through are not implemented.

Swaps support financial fixed/floating and floating/floating types with separate
side schedules and explicit fixed spreads. Blank fixed-price entry can request a
managed par quote for review; Risk requires the resolved concrete quote. Both
floating slots preserve published fixing/custom-source evidence through pricing,
booking, amendments, portfolio valuation and generated/existing-close reports (D207,
migration 0101). The new migration requires a separately reviewed schema window;
no hosted migration, worker deployment or production qualification is implied.

## Durable jobs and shared infrastructure

The [automation implementation](automation.md) adds a separate .NET worker and
trusted controller over stock PostgreSQL. It includes owner/admin job controls,
explicit agent delegation checks, forced RLS, database-time claims and fences,
quota enforcement across workspaces, fair reconciliation and exact-request replay.
Jobs & Infrastructure is ordinary navigation; shared status grants no mutation
rights. Node availability requires both explicit identity permission and an
installation operator registration. The worker stack is separately configurable.

Synthetic Docker responses exercise approved digest/platform launch, strict
service/task identity, unknown outcomes and individual cleanup. A separate
[managed risk pool exercise](managed-risk-pool.md#disposable-multi-node-qualification)
verified placement, draining and lease recovery on a disposable Swarm. The
[risk engine](risk-engine.md) describes the financial context retained for each job. Broader
scheduled financial operations and host management remain work. No runtime
credentials or installation-specific configuration are seeded or included in
this repository.

## Role-tailored workbench and reference-driven choices

The browser shell uses one token-based stylesheet, a compact market-view chip
(current, historical or not-applied) and permission-driven navigation: readers
see Markets, Reference data and a read-only Schedules page (published versions
and date lookup); market-data editors and approvers also see Contract
definitions, schedule drafting/publication and the session-only roll shortcuts;
access administrators see Users & access. Visible controls follow the
permissions reported by `/api/access`; every operation is still authorized by
the backend.

Business names and choices come from stored data. Migration 0026 adds required
display names to curves, rate curves and roles; 0027 adds authored TOU products
(drafts, approver publication, immutable published versions bound to a sealed
clock rule, current-workspace only) edited on the Power TOUs page and seeded with
seven common ISO peak conventions; 0028 records the ISO `weekend_mask` meaning and binds
new schedule versions to an exact reference calendar (`date_schedule_v2`) under
the existing draft, publication and temporal rules, with a row-security check
that the calendar's reference catalog is readable. Power holidays come from the
settlement index calendar, product clocks from clock rules, rule choices (schedule
anchors, adjustments and selection, shortcut date roles, identity kinds, power
blocks and classifications, rate convention labels) from the validating backend, and an IANA clock is
refused unless its declared tzdb release equals the installed release. Economic
power choices (curve, period, product, hours, interval) start unselected.

D403 adds exact published calendar and clock capture for Side-owned schedules
and published TOUs. Their readers preserve captured coverage, overrides and
clock transitions, and authorize calendar sources independently of the pricing
reference revision. This does not extend the older general date-schedule reader
below. Published TOU hours, clock and holiday treatment cannot be overridden by
the booking ticket; an explicitly custom schedule retains its own parameters.

Retained `date_schedule_v1` inline calendars remain readable and are never
reinterpreted.

Schedule calendars must come from a sealed reference revision (a database
trigger enforces this for every writer), and readers receive published versions
only. An IANA clock also requires an installed zone file and an unchanged tzdb
release across loading; cached zones are cleared first. Known limits: in a
historical view, a reference calendar is visible only while a market revision
that pins it is visible, so a schedule outside that coverage fails with
`calendar_reference` rather than resolving; and the disposable fixture declares
its host's installed tzdb release, so the release check protects stored rules
moved between hosts rather than the fixture itself.

Curve display names reach every screen through one served directory
(`GET /api/curve-names`, all bundles of the catalog), so trading views show stored
names too; an unknown or conflicting code is an error. Migration 0026 refuses a
database that already holds curves until a verified naming migration supplies
them. The exchange example seeds the same published ISO TOU products on its own
market clocks, and its power indexes settle on the NERC-holiday calendars of
those clocks.
## Amount display and unit conversion

Deal editors expose final money decimal places under collapsed Advanced settings;
trade, fixed and floating roles retain independent policies. Shared current presentation
is stored against the exact trade identity with optimistic revisions and current
trade read/amend authority. It is independent of financial history, economic keys
and contractual cash rounding. Old browser Profile precision is ignored.
Decimal futures price display follows tick precision. The managed amount types
provide formatted `ToString` overloads using resolved exact-reference labels.
Tables show units alongside quantities/prices; formatting preserves raw sorting,
filters, inputs and exact exports. Display ties use to-even; current initial
presentation choices are 3/4/3/6 decimal places for money/price/quantity/factors.
Only money places are exposed; noncash display trims padding zeros and futures
prices preserve tick places.

Reference data → Units / Unit conversions provides a typed quantity converter.
The consumer uses stored exact ratios, inverse paths and explicit final rounding,
rejecting incompatible commodity/basis/dimension/version or missing paths.
`UnitPrice.ConvertTo` preserves price-times-quantity cash using the inverse ratio.
`UnitPrice.Times` defers intermediate multiplication to the existing exact-money
aggregation path. Gas composition/heating-value, density and FX conversions are not enabled.
Power duration/allocation has a separate unsaved consumer below. An optional exact supplemental unit bundle preserves
existing market definitions while giving the converter its selected catalog.

## Legal entities and counterparties

**Reference Data → Entities & counterparties** provides create/edit/history controls
for the existing versioned models. Codes are permanent within their party type
and catalog. Edits append name/effective-time revisions with an expected head;
equal effective instants remain distinguishable by publication knowledge.
Trades keep exact party references. Operations retain actor, request and relational
result references for safe retry, including after subsequent edits. Delete,
deactivation, corporate hierarchies and broader attributes are not implemented.

The market-data-editor template has `ReadTradeParties`/`WriteTradeParties`;
trader/risk templates have party read access. These permissions do not grant trade
read/booking or access administration. Reads use the selected effective/knowledge
context; historical writes reject. Denied or context-stale rows are cleared, and
uncertain save identities are retained separately by account/workspace.

The power example accepts typed quantity inputs with explicit total MWh or flat
MW basis. Total energy requires a selected allocation; the supported profile uses
actual selected interval durations. `ExactQuantity` retains fractions until final
rounding. Settlement requires the exact index quantity specification and returns
exact cash evidence and typed Money. Each example has editable display precision.
Compatible quantity definitions must exist in its selected reference revision;
another revision is not an automatic substitute. Booked swap sides do not yet
persist this quantity rule.

## Current trading implementation

Trade booking now consumes separate immutable `LegalEntity` and `Counterparty`
models with exact catalog/ID/revision keys. Both party versions are required on
new futures/swap bookings and amendments. Migration 0029 adds immutable booking
facts for the original authenticated human user, server persistence time and
UTC booking date; clients cannot set them. Economic effective time is separate.
Shared Trade Terms render above product/side editors; the quantity belongs to
the instrument binding, with no editable trade-wide total. The bounded operation
still supports one instrument binding per trade.
Retained states, history, optional blotter columns and exports expose the selected
facts. Party-only corrections append a revision without changing the reusable
unit instrument. Migration 0018 preserves legacy rows with NULL facts, adds exact
foreign keys/RLS and V2 event schemas, and closes older runtime write entrypoints.
Initial synthetic party versions are installation fixtures; the bounded name/code
editors described above are implemented. A general reference-authoring
or party-onboarding workflow is not implemented.

`IdentityField` marks economic properties and `EconomicDefinition` pins their
canonicalization contract on each executable instrument/side type. Explicit
encodings include normalized decimals, exact references, conventions and ordered
memberships. Canonical payload equality accompanies SHA-256 lookup. An owned
identity map validates futures definitions; swap unit-value reuse keys by economic
identity, including its explicit discounting choice, under the selected full context. Database
economic uniqueness and the publication gate continue to deduplicate persisted
definitions atomically. No global result cache or new numerical dependency is
introduced. Booking lookup uses typed primary/candidate keys enforced by database
indexes; managed digests support operation-local reuse.

`FuturesContract` is a leaf instrument with normalized amount one. Its marked
SeriesKey is the existing exact `ref_data.futures_series` primary key; LotSize and
settlement method resolve from its retained product/milestones. `CurveModel`
provides primary-key and constituent lookup returning one contract instance per
model, available before booking. Explicit `FuturesMarketBinding` holds curve/member
and quote-admission policy outside contract identity. Changing only a recipe or
pricing policy does not create a different future. Final exact P&L applies quote
multiplier, LotSize and external lots once.

Migration 0019 retains old UUIDs/events and adds typed exact-series aliases and
per-revision pricing references with FKs, RLS and immutable publication coordinates.
New bookings use the canonical series-key alias and create no futures side/wrapper.
Missing revision pricing metadata fails closed. Futures holdings/risk expose
`pricingBindingId` and separate canonical instrument identity; old operation-status
payloads retain `sideId` as a compatibility name for original request replay.

Fixed-side identity includes its exact quote key, matching database candidate-key
lookup. Floating-side identity names its curve and contractual observation/averaging/
payment configuration; actual projection references have a separate binding identity.
Swap calculation reuse includes both identities and the retained published UUID.
Instrument interning rejects a conflicting binding rather than substituting it.
Swap definitions mark Discounting, and common/specialized PV reject conflicting
policies. Existing market series, observations, explicit derived dependencies and
immutable scenario risk already separate market inputs from contractual cashflows.
Physical profiles beyond the bounded gas, crude and LNG contracts, and option
products other than listed futures options ([D288, D449](futures-options.md)),
remain unimplemented.
[Parametric risk](parametric-risk.md) implements native sample covariance and
one-session delta-normal VaR/ES. D307 adds [full-PV Monte Carlo](monte-carlo-risk.md), with explicit seeded joint
Gaussian shocks, ordinary PV repricing, empirical tails and sampling diagnostics.
D305 adds [full-PV historical simulation](historical-risk.md),
exact empirical quantiles/fractional-tail ES, signed book/trade allocation,
sample PV drilldown and matching same-job normal comparison. D308 adds
[PCA diagnostics and hybrid qualification](pca-hybrid-risk.md), complete residual
delta, same-path full-PV comparisons, fallback classifications and additional work
counters. D309 refuses failed qualification by default and requires an explicit
user selection before full-PV fallback; the choice survives retained worker
replay. D311 adds separately selected approximate [Hybrid Monte Carlo valuation](pca-hybrid-risk.md#hybrid-monte-carlo-valuation-d311)
with seeded full-PV validation, explicit whole-portfolio fallback consent and
retained observed-only error/work evidence. EVT and an operating backtest
workflow remain work; see the
[delivery sequence](plan.md#remaining-risk-delivery-sequence). D301 adds the guided
[VaR walkthrough](risk-factor-history.md#guided-var-setup-d301): a visible six-month,
99%, one-session starting profile, automatic history preparation, end-of-day local
windows and explicitly ordered price types. Official daily closes are initially
required; approved alternatives and missing official data are retained per endpoint.
The bounded factor grid and correlation/covariance switch share the same captured
report. Existing exact-close payloads retain their original hash and serialized
shape; migration 0180 extends the clock guards without widening worker permissions.

D301 qualification includes 18 managed history groups (including a baseline-produced
legacy replay fixture), the full managed suite, API adapter checks, 1,230 frontend
checks and 83 Python checks. Owned stock-PostgreSQL/worker checks cover official-only
missing coverage, explicit ordered fallback, the first hour of a 25-hour local
day, independent exact covariance and direct/worker parity. Sixteen parametric and
ten history browser checks cover automatic preparation, singleton calendars, cache
reuse, coverage grids, covariance graphics, export authorization, uncertain-command
recovery and phone layout. Deployment still requires separate schema qualification.

Trading opens a shared Blotter with individual futures trade bindings, managed
pivots, account-saved layouts, exact exports and shared charts. Eight synthetic
weekday bookings exercise cumulative holdings across the four standard frames.
Leaf futures contracts retain exact market terms; composed instruments retain nonempty immutable side memberships.
Pricing reports typed gross execution P&L and open quote sensitivity; it does not
implement futures PV, settlement cash, variation margin or fees.

A close that cannot value a held position no longer fails the Blotter (D220). The
trading workspace, Blotter and pivot reads, and the futures holdings and futures
Blotter reads, return every position in scope. Exactly `source_expired` and
`missing_observation` are position-specific (`ValuationStatus`): such a position keeps
its booked facts and states the code as `unavailableReason`, with null mark, execution
P&L and PV. Futures build all held markets once; only when that build fails with one
of the two codes are the markets that fail alone isolated (`ValuationStatus.BuildValued`,
shared with the curve shapes and the risk run's exclusion list), and the markets that build
are then priced together in one build. Swaps catch the codes per unit valuation and reuse the
outcome for every position holding that unit. Pivot groups, futures book totals and
the report add only valued positions to PV, execution P&L and curve-price statistics,
count every position in trades, lots, quantity and execution- and fixed-price
statistics, and state `unvaluedPositions`. The Blotter desk shows a **Not valued** chip with
the reason in plain words in place of a position's value: for a future's expired contract
"Contract expired · awaiting settlement", for a swap's expired source "Past marking cutoff", and
"Missing price at this close" for either. The CSV export writes the reason in the value cells.
Each summary tile notes the positions its own total excludes, from its own group's count, as
does a pivot chart's scope line when it plots PV, execution P&L or a curve-price statistic. Pivots add
a **Not valued** count per group, beside each column group of a cross-tab, whenever a
group leaves a position out; saved views do not keep that column. The export metadata
states the report's count. Every other failure still fails the read.

Portfolio risk runs, their catalog and their queued jobs leave out the positions the
run's base close cannot value and list them as `excludedPositions` (trade, binding, the
book it is held in, reference, instrument type and reason). Normally one preparation covers every held
position. Only when it fails with one of the two codes are the positions the Blotter
reports unvalued at that close left out and the rest prepared, so holding rows, inputs,
book totals and work are those of a run over exactly the remaining positions. A queued
run retains its submission's list and leaves out exactly those positions. A failure under
a shock or stress, like every other failure, still fails the run. Generated pilot close
reports, the trade editors and the priced futures booking catalog still fail when the
close cannot value one of their contracts. `tools/run_preview.py --check
--valuation-status-check` qualifies the reads and risk runs on the seeded example with
the custom-curve closes through Dec 31, 2020.

Blotter rows also state the commodity, swap direction and mark minus price the desk groups
and compares (blotter-desk.md, Backend changes). `commodity` is `{code, name}`, the reference
commodity of the position's curve, the pair the curve directory gives as the curve's category
before any reviewed display label, which the Blotter, like its unit symbols, does not apply; a
curve whose commodity reference is missing or ambiguous fails the read with
`ambiguous_reference`, and nothing is read from a curve or trade name. `direction` is
`pay_fixed` or `receive_fixed` from the stored coefficient of a swap's fixed side (-1 or 1),
`multi_side` for a swap of two floating sides, and null for a future; it follows the trade's
latest revision. `markMinusPrice` is the exact mark less a future's executed price or a swap's
fixed price, kept as an exact rational where the mark is one. It is null for a multi-side swap,
for a position the close cannot value and for a swap whose floating side has no single mark.
Commodity is also a pivot dimension, a column choice, a saved-view dimension and a grouping the
assistant's Blotter read accepts. The desk shows a position's commodity beside its market and its
direction beside its size, and the side panel shows its mark minus price. `tools/run_preview.py --check --desk-fields-check`
qualifies the fields on the seeded example, adding a receive-fixed swap, a floating/floating swap
and an amendment that changes a direction.

The desk's groupings and curve shapes each come from one read (blotter-desk.md, Backend
changes). `trading/workspace` takes up to four `summaries`, each a pivot view of exactly the
books and portfolios of the request's own view, each named once as the Blotter requires, and
states `summaries` beside `catalog` and `blotter`: one `{view, groups}` per summary in
request order, grouped from the rows the report was built from. Nothing is valued again, so
the report's `work` is that of the read without them. A fifth summary, a view that is not a
pivot, and a view of other books or portfolios, or one that repeats a book or portfolio, are
refused with `blotter_view`, over an empty book too. Under either pivot convention, a pivot whose
dimensions name a market or a contract keeps the definition revisions of one market apart, and each
of its groups states its `definitionRevisionId`, so two groups of one market never look alike.

The Blotter's trade rows are a desk (blotter-desk.md, Desk layout), drawn from one workspace
read and its four summaries. Its tiles show swap PV and futures execution P&L per exact currency
with a split per book, from the money totals; the number of positions read with their mix by
commodity and instrument type; and the risk run: not run at this close, its report open in the
panel, a queued run under way, a run's results, or a run made at another market context. Its button
opens the side panel's Risk report mode, and it follows a queued part that finishes on the report's
own timer through the report's `onChange`. Swap PV by market is one card with a
panel per currency, and long and short by market one card with a panel per quantity unit; each
panel has a caption, bars about 20px tall, and its bars listed as text beside the canvas. A swap's
booked quantity is unsigned, so its bar takes the side the backend's direction states (pay fixed
long, receive fixed short) where every swap of that market and unit shares one, and is otherwise
not drawn. Where two markets, currencies or units share a name, the label adds what identifies
each, never an ordinal: the code, or the start of the revision's id, the same eight or more
characters for a market's definition revision and for a currency's or unit's reference revision.
Positions group by book, market and definition revision, instrument type, or not at all, under
the subtotals of the matching summary; a header says "N of M positions" when row filters hide some
of its positions, and opens and closes from the keyboard. The market summary keeps quantity
specifications and currencies apart, so a market whose futures, or whose swaps, are held in more
than one would state that measure twice in its header, and grouping by market refuses it, as the
charts refuse a market they would draw as two bars of one name. A market whose futures and swaps
differ in unit or currency is not refused: its header states PV and P&L once each, and its long and
short bars sit in the panels of their own units. A grouping the read cannot show is refused in the
error banner and the grouping on screen stays. The desk selects everything it shows from a read
(tiles, rows, group headers and both charts) before it draws anything, so a read it refuses, such as
a live refresh, leaves the desk on screen and the read it was drawn from whole. The grid's row
search reads the words
its cells draw, such as the delivery month, the instrument kind, the direction, the unit and the
value's measure and currency, beside the exact amounts. Price and Mark each state the price unit
they are in (the currency per quantity unit, with the quote multiplier when it is not one), and a
valued swap without one mark says "Several marks". Each row draws its market's forward curve from
`market/curve-shapes` after the rows render, at most 64 curves to a read, in the market context the
positions were read in and only for markets of the close's own definition revision; a curve that
cannot be drawn, or was read in another context, says why in its own row, and so does every curve
of a desk kept after a live refresh that failed while they were being read. Pivot views keep their
table and configurable chart under the same tiles. Commodity colors are the design's identity
colors for gas and power, under the codes of the imported reference catalog (`gas`, `electricity`)
and of the synthetic one (`test_gas`, `test_power`), and palette colors for any other.

The desk fits the screens it is used on. The toolbar is one row at 1440 pixels wide, and Group by
sits with the positions heading, the grid's search and its row count on one line above the rows.
The tiles take the room their content needs, in two pairs (the money tiles, and the positions and
risk tiles), so a narrower desk, or an open assistant panel, shows them two by two and then one by one.
A figure is one token that never splits or is cut off: its currency drops beneath it when they do
not fit side by side, a row of tiles wraps before the figure or a book's split would not fit, and on
a desk too narrow even for a lone tile the figure shrinks to the desk's width. The saved views list
shows its whole label wherever the toolbar has room for it. The browser checks assert that, at 1440
by 900 and at 1280 by 800, the first position starts above the fold, at 1366 and 1280 that no money
total is clipped, and at 1280 that a total of twenty characters or more stays on one line and whole.

A row, or Enter on a focused row, opens its position in the desk's side panel (blotter-desk.md, Side
panel), and Escape closes it and returns focus to the row. The panel shell (`side-panel.ts`) holds
one mode at a time, here a position, which is a trade's binding at a revision: a trade can hold
several bindings, the Blotter lists each, and each is its own position (`desk-panel.ts` finds the
position in each read the desk draws, and opens the row asked for). The panel is docked beside the
charts and the positions, under the tiles, when the main area is 1180 pixels wide or more and the
assistant is closed; otherwise it is a drawer over the window's right edge, left of the assistant,
and a full-width sheet at 760 pixels and below. While a swap's settlement view is in it, the panel
is wide off a phone: a drawer of up to 720 pixels over the desk, which keeps its layout beneath,
docked or not, never over the navigation and, with the assistant open, left of it, so narrower where
the window beside them has less room. Leaving the view, by closing it, opening another position or
New trade, gives the panel its own width again. Opening the panel moves focus into it and never
moves the tiles. A docked panel takes the grid's width, so the grid gives up its Curve column, and
then its Mark column, which the panel shows for the position, for as long as the columns it shows do
not fit the room it has. It measures that room, so how much it gives up depends on what the rows say
and on the width the navigation leaves: a window wide enough for all seven keeps all seven (about
1700), and a narrower one gives up Curve before Mark, never gives up a column it has room for, and
takes a column back when the room returns. The sheet is the only part of the page in reach while it
is open: everything behind it is inert, except dialogs, and the page is given back when the sheet
closes, stops covering the page or the Blotter is left. A switch of mode or position asks first,
inside the panel, when it holds unsaved edits, which are what a person has typed or chosen in the
form of an amendment or of a new trade, tracked by the forms (`trackEdits`). A calendar or the date
lookup sets a value for the person through events that a form cannot tell from a script's, so each
marks the form edited itself, and Escape inside a calendar closes only the calendar. The same
question is asked before the panel is closed, before its form is closed, before another revision
replaces the form's, and before every other way out of the form inside the page: a new read of the
Blotter, which closes the panel, Save preferences included; a move to another page (the sidebar,
including its own Blotter, Open curve, and New trade for a PPA); another As of date, which is
applied only once the person agrees: the As of select, which every read and command takes its close
from, stays on the close the Blotter shows while the question is open, and so do the calendar and
the badge of a newer close, which is judged by that close and by no close that has only been chosen;
another context, a live selection or Current inputs; another user or signing out; another market
example in the sidebar, which loads another page; and the Context panel's time controls, which clear the
Blotter as they are changed: opening them asks, and so do a change of their date or knowledge time
and Use current knowledge once they are open. A dialog that is open keeps the panel, and the
question, out of reach, so the profile dialog is closed for the question. The page asks before it is
busy, so the buttons of the question stay enabled. While it is busy and the panel holds edits,
nothing can be asked and what reaches the page is not done: the time controls stay closed, a change
in them is put back, and Use current knowledge does not run; while the panel holds none, a change is
made as ever. Escape or Keep editing leaves everything as it was, and puts back what the person had
changed: the As of select was never moved, the time controls' date and knowledge time go back
exactly, and the sidebar's example select goes back to the example the page is. Keeping the
amendment over a route that closed the profile dialog (Save preferences, another user, signing out)
leaves the dialog closed and says what was not done. A reload, closing the tab and going back leave
the page without the panel's question, so the browser asks (`beforeunload`) while the panel holds
the form of an amendment or a new trade with edits: the listener is on from the first edit and off
once the edits are saved or given up. A page that is left on the person's word without the panel's
question, as by the assistant's Go anyway, gives the forms up as it goes, so that no form stays held
that nothing can return to. A session that has ended cannot send what the form holds, and is not
asked about. A chart's image export that fails reports the error and leaves the Blotter as
it is, unless the failure is a denial of access, which clears it as it does for every read. The
assistant's moves hold for unsaved edits through their own Go anyway (D191). A live correction
(D188) reads a position or new trade open in the panel again, unless it holds edits, which it leaves
alone, and clears a risk run before it reads, with the note "Risk results cleared · live corrections
changed the inputs" when its results were on screen or a queued part of it was under way
(`liveRefreshPlan`), so that a read that then fails leaves the note, as it leaves the desk it had. An
unconfirmed risk submission, which the report shows again under the inputs it was captured at, is
said to keep them ("Live corrections changed the inputs · the unconfirmed risk submission keeps the
inputs it was captured at") rather than to be cleared. An open risk report is read again at the
corrected inputs, so that a run is always made at the inputs on screen: a setup holding edits has the
person's choices carried over, and the setup says so and names what the new catalog no longer offers
(`riskRefreshPlan`, which a settlement record follows too, in its own words). No live view can book,
so no new-trade form is held while corrections arrive. The notices one action says are kept beside each other, and none replaces another unseen.

The position view shows the instrument, trade reference, revision and book, the market, delivery,
side and size, the value with its measure or the reason the close cannot value the position, and the
backend's `markMinusPrice`, labeled `Mark − executed` or `Mark − fixed` and left out where the
backend has none. The value is a gain or a loss and has its color; the mark minus price is a price
move, which way it cuts depends on the position's direction, and the browser does not combine the
two, so it has its sign in its text and the panel's own ink. Its tabs are a tablist that the arrow,
Home and End keys move along. Curve draws the desk's own curve-shapes response for the position's
market, which is never read again for the panel, with the delivery period's contracts marked and the
trade's price as a dashed reference line when the curve is quoted in the price's unit; it says why
when it is not, or when the curve cannot be shown. Terms and History come from one read of the amend
editor's own endpoint (`futures/editor` or `swaps/editor`) in the desk's market context, made when
either tab is first shown, and a read of the position's own revision that holds another binding of
the trade (a future's state names its binding) or another instrument of it (a swap's) than the
position is refused. Terms lists the booking facts, the position, with a future's price in its unit,
and the contract terms of a future, or the structure and each side of a swap, each side titled by
its own direction, and a swap's valuation and the schedule of each side, drawn as its form draws
them, in the display formats of the deal, which are read with it. History lists every revision with
the instrument it was of, when it took effect and was recorded and its facts, its numbers written as
Terms writes them, each price in the unit of its own contract, which for the position's contract is
the position's unit whether or not the editor's catalog holds it, and each quantity in the unit of
its own index, which it says are unavailable when the catalog does not hold them, in the panel's
width, as titled lists like Terms (a table of eleven to thirteen columns does not fit it). Risk says
that a risk run's results for the position will show there, and shows none yet.

Amend (D221) is offered to an account that may amend, and puts the position's form in the Terms tab
in place of its read view: the revision selector, the booking facts, the instrument and, for a swap,
each side with its valuation and payment schedules, the amendment reason and its effective time, the
preview and its confirmation, a retained request's Check status and Retry, and the deal's money
display, in the panel's one column. The editor is read for the position when Amend is pressed, and a
read that holds another binding of the trade, or for a swap another instrument, than the position is
refused. In the form, another revision of the trade can be chosen: an earlier one can be of another
binding, which an amendment of the instrument gives a trade, and is read as it is, names its
instrument, and is read-only, because only the position's own binding at its current revision can be
amended from it. While the form is open the head's button is Close editor, another tab keeps the
form and what it holds out of sight, a docked panel is scrolled to so that the form has the window's
height, and pressing Amend takes focus into the form, which travelling along the tabs does not. An
account that cannot amend is not offered Amend, and neither is a revision that cannot be amended
once the editor has been read, when Terms or History is first shown, and the panel says why in words
under its head; before that Amend opens the form, which is read-only and says why. When an amendment
has been sent, or its outcome found, the read that follows closes the panel as any new read does,
and the panel returns to the trade at the revision that read holds, on its Terms, at the binding the
amendment produced, which is another when it changed the instrument (a future's contract; a swap's
price, dates or payment terms), and says so; it says too when the trade is not in the read, or not
at the binding the receipt names, or is there as several positions when the receipt names none. A
request whose outcome is not known is kept in a card that names it (a futures or swap amendment of
its trade, a new futures trade, a new swap), with Check status and Retry: in the panel, above
whatever the panel shows, while it is open, and at the top of the Blotter while it is closed, so
that nothing leaves a person with a booking to enter again. Open curve opens
Curves & prices on the position's curve with the price history of its contract: a future's own, or a
swap's when its delivery period holds exactly one. It is unavailable for a market Curves & prices
does not list, and says why beside the button, which points assistive technology at that reason
(`aria-describedby`). A new read, a change of context or an access denial closes the panel; a newer
drawing of the same read, including a live refresh or the arrival of the curves, redraws it, and
closes it with a notice when the read no longer holds its position. A live refresh holds the page
busy, and the page disables every control while it is, which drops keyboard focus from the one that
had it; the panel keeps the id of the control that had focus when the page went busy (Open curve, a
tab or Retry) and gives focus back once it is enabled, if nothing else has taken focus meanwhile.
The page's other controls lose focus as before. Pressing the row that is already open leaves the
panel as it is. The assistant's page report names the trade the panel shows, at the revision the
Blotter holds or, while its form is open, the one the form shows, which can be an earlier one
(D221); a target for another revision opens the position at the Blotter's and says which way they
differ, and a target for a trade is refused in a pivot, before the page moves, in words that name
the Individual trades view: the view is the one the Blotter has applied, and not a Display choice
that has not been applied. The page report states no risk lens, which is not built. The browser
checks assert the placement at 1440 by 900 (the first position above the fold, the tiles unmoved),
the columns the grid keeps at 1440 with the navigation open and collapsed and at about 1700, and, as
a wider panel narrows the grid, that Curve goes before Mark, down to neither; the layout at 1100,
with the assistant open and at 760 with the page behind the sheet out of reach, the keyboard
behavior, the tabs, the reads, the ink of the mark minus price of a
short future and of a receive-fixed swap, and Open curve of a future and of a swap, the form of an
amendment in the Terms tab, and the questions asked before edits are given up: by a switch of
position, by each route out of the Blotter, by a calendar's or the date lookup's edit, by a change
in the time controls once they are open, by Use current knowledge, by Save preferences, by another
user, by signing out (kept only: the preview hides its button), by a newer close, by another market
example and by a swap's revision, each answered both ways. A close chosen in the calendar leaves the
As of select, the calendar, what the form sends and the offer of a newer close on the close the
Blotter shows until the person agrees, and keeping the amendment over a route of the profile dialog
says what was not done. The browser's own question is checked as the page's answer to the event it
sends, and the assistant's Go anyway leaves nothing for it to ask. The sidebar and its own Blotter,
another As of date, Open curve, the time controls, Save preferences, New trade for a PPA and Reload
latest revision ask nothing of a form with no edits, and Reload latest revision reads the editor
again. An amendment of the instrument, of a future's month and of a swap's price, is followed to its
new binding, with its first revision still readable. `--live-calculation-check` asserts that an
account that cannot amend is told why and not offered Amend, that a live refresh reads the panel's
terms again, a swap's among them, and draws the panel again, that it keeps focus on a tab and on
Open curve, and that it clears a risk run with a note that a failed read keeps, reads an open risk
report's catalog again for the new context, reads a setup holding the person's choice and typed size
again at the corrected inputs and runs it there with that size, and says an unconfirmed submission it
shows again keeps the inputs it was captured at.

The panel's Risk report mode (blotter-desk.md, Side panel) holds the risk report (`risk-view.ts`),
which the toolbar's Risk report and the risk tile open for an account that can run scenarios; one that
cannot is told why by both, and is offered neither. The mode reads the risk catalog of the Blotter read
on screen and offers three reports, none of them chosen for the person. Shock every held contract and
Parallel shift shock the scenario targets the catalog names for what the books hold
(`heldContractTargets`, `heldCurveTargets`), taken by their ids and in the catalog's order: the
browser matches no curve or contract (`risk-presets.ts`). Each target is shocked by the size entered
for its price unit, and there are no built-in sizes: the sizes a run used are kept for the session, by
account (`openetrm.desk.shockSizes.<profile>`), and prefilled the next time, each marked as prefilled
until the person changes it, once the backend has taken a part of a run of them; without session
storage the sizes start empty. Custom scenario is the
scenario lab with nested stresses. Each preset says how many contracts or curves it shocks, names the
held prices and curves the catalog has no whole target for, which it does not shock, and the report
lists the positions the close cannot value, which a run leaves out; a catalog or a result that does
not say these is refused, never read as saying none. A run of more than sixteen shocks
is made in parts of at most sixteen, at the catalog's one retained context: Run now sends the parts
one after another, and Queue as job submits one job for each part, each kept as the request it was
first sent as until its outcome is known. A part whose submission has no known outcome keeps the run
retained for Reconcile, which sends the same requests again and takes a job they return already done
with its result, and blocks another run until it is settled; meanwhile the other parts show their
results and that part says it has none. A part that is refused or fails is said to be, and the others
still run, until the run is no longer the one on screen. Each part of a queued run made in parts states
the run, its part and the part count, which its job keeps (D222), and the job history lists such a run
as one entry, read again after a run is queued, when its parts have ended and when the mode is opened,
so a reload shows the parts as one run too; choosing it reads each part the history lists. The mode
keeps the work each part's calculation did. What the report holds stays while the panel shows a
position or a new trade; a new read of the Blotter, a change of context and an access denial clear it,
and a live correction or a settlement record clears its run and reads it again at the new inputs,
carrying a setup's choices over. The setup's choices and entries are edits the panel asks about before
they are left, as a form's are, and a run takes them as its own. The page report names the mode
(`blotter_risk`), which the assistant does not read.

A run's results come back inline (D222, `risk-lens.ts`). A run bar above the tiles states the report
the run was set up as, with its size for each price unit and the held prices or curves it did not
shock, how many it shocked, the close, the knowledge the read was made at and when it ran, or how its
queued jobs stand, and its notes: a nested stress, the positions it leaves out, a part that failed, has
no known outcome, is missing from the job history or is not yet queued, and why results are not shown.
Edit shocks opens the Risk report mode on the run's choices, Export downloads every part's report read
again under current authority (it needs every part, and results that are refused are not offered), and
Clear takes the run off the desk. The trade rows' Values | Risk lens turns to Risk when a run's results
first arrive: Shock, Up, Down and Delta in place of Price, Mark, Value and Curve, each change with a small
diverging bar on one scale per currency and its exact amount, and **n shocks** for a position several
factors move; a factor moves a position when its up or down change is not zero. The risk tile shows each
currency's largest move, picked by exact comparison of magnitudes, its position and factor, the number of
factors and each position's own largest move as a small bar, or says that no position moves; it states a
run whose results are refused, with why, and a run no part of which has results, as a position's Risk tab
does. The run bar and the tile count the shocks known, of how many the run ran when its page or the jobs of
all its parts state it. The long and short chart
becomes Change if each contract moves up, a bar for each position one factor moves, naming those several
factors move and those none moves; and a position's Risk tab says its results come from the risk run on
the desk, points to the Risk report, and lists each factor that moves it with its base, up and down values,
changes, delta and gamma. Nothing is added across factors, parts or positions. Missing results are never
facts: while a part has no results, a position no shock with results moves is Not known, with the part and
why, in the lens, the chart, the tile and its Risk tab; the chart and the tile say "No known move" when no
shock with results moves a position, and the tile's largest move is the largest known one. The run bar, the tile, the chart and the lens's book and instrument-type headers say what the run
leaves out, from its own list and the book each entry names, and a row it leaves out says so with its own
reason. Results are shown in each position's own deal format, prepared by the backend's amount display, only
against the read they were run at: its market context, its close, by time and by the frame each part's
report names, as every close of one date in a historical view shares the view's context, and its books and
portfolios, which each queued job keeps in its frame; and only once every part states the same positions
it leaves out and the positions valued and left out are those of the read. Anything else is made
elsewhere, stated by the run bar and exported, never drawn against other positions; a queued run shows its
results once none of its parts is under way, and results prepared late, for a run no longer on screen, are
dropped. A pivot view has no lens, and the run bar points to Export and to a run made on trade rows. Every
new read of the Blotter clears a run, with or without results: a change of close, context or book scope
with "Risk results cleared · the close or books changed", any other new read (Refresh, another Display or
pivot, the Blotter opened again) with "Risk results cleared · the Blotter was read again", and a change of
account with none. The page report states the lens: trade rows under the Risk lens are `blotter_risk_lens`,
which the assistant does not read, after the panel's risk report, a new trade and a position. A run for one
position alone is not built: the portfolio risk operation scopes runs by books.
`tools/run_preview.py --check --risk-jobs-check --browser-check` drives each preset, the split run made
now and queued with its run identity, the run bar, the lens, the tile, the change chart and a position's
Risk tab, the Values lens and Clear, a part that fails, is refused or loses its reply and the positions
only it could move, a run with no results and one that moves nothing, results prepared late, polling that
does not place the panel again, the prefilled sizes, which a refused run does not change, what a preset
leaves out in its setup, results and download, the catalogs and results that do not say what they leave
out, a rational change and its exact amount, a pivot's note, the question asked before the setup's edits
are left, the notes a Refresh, another book scope and another close leave, the retained submissions and
the job history before and after a reload; and, in a historical view with two closes of one date, a run
from the job history made at the other close, which is made elsewhere, the same run at its own close, and a
part the job history no longer lists. The settlement netting check settles a retained record from its card
while the setup holds typed sizes, and the valuation-status check reads the positions a close cannot value
in the setup, the run bar, the lens, its book headers, the tile and the change chart.

New trade (D221) opens the side panel on a head with the title New trade, a Future | Swap switch of
two buttons with neither pressed, and the way to PPA bookings, which are booked on their own page.
It reads nothing and chooses nothing for the person. The panel is named for what it holds (New
trade, New future, New swap) and its body is a group of that name; the roles of a tablist and a
tabpanel belong to the tabs a position shows and go with them (`setupTabs`, `clearTabs`), so that no
mode shows a tabpanel without a tablist. New trade is offered only where the backend allows booking:
`newTradeControl` words the catalog's `canBook` and `bookingUnavailableReason` for the view and the
account, a request whose outcome is not known coming first, and before any read the page's own
reason, which names the view as the backend does (`bookingFallback`). A historical view, a live
view, which the backend says is live and not historical, and an account without Book Trade
permission are told why in a line under the toolbar that the button points assistive technology at,
never in a tooltip, and no field opens there; a new swap's catalog read is held to the same answer
(`bookingAllowed`). Choosing a product reads what its form needs and opens it in one action: a
future's form reads `futures/catalog` without repricing the held Blotter (D495),
and a swap's needs its catalog and observation choices. Ticket choices and current
entry authority remain separate from the grid's retained context and values. A question about
unsaved edits is asked first, before the page is busy, and the panel keeps what it held until the
form that replaces it is ready. A product whose read fails, whichever product it is and whichever
read it was, leaves the panel asking for a product with the failure said, never a product with
nothing in it, unless the person has been moved elsewhere in the meantime, as by a change of the
market selection, in which case the panel stays as that left it; an answer that comes while the page
is busy leaves the panel as it was and says that the product was not opened. A new trade starts
empty, with no contract, book or price of the trade before it. The form of a new future is
`futures-booking.ts`, which the page hosts as it hosts the forms of the amendments, and a form is
held by the panel as an amendment's is: what is typed in either is an edit, switching Future and
Swap, closing the panel and every other way out ask first, and the browser asks before the page is
left.

Price before booking is the draft valuation under its own title: Price and Risk, the draft's value
and exposure, and after Price the curve of each market the draft is for with the draft's delivery
period marked, a future's from the contract the draft was priced with, found in the catalog by its
curve and id and not by what the form offers now, and a swap's from each floating side
(`draftValuation`, `futuresDraftMarkets`, `swapDraftMarkets`; the chart is `curveChart`, which the
position's Curve tab draws too). The curve is the desk's own read of the curves it holds when the
desk holds it for the revision of the close's curves, which is waited for while it is under way, and
otherwise one read of that curve, kept until the desk reads again and never repeated for a second
price (`draftShapes`, `readCurveShapes`). The desk reads the curves of the rows it draws, and New
trade's page (D421) draws none: a new future, whose form reads the Blotter again, is drawn from its
own one read there. A market defined in another revision than the close's
curves is said not to have a shape, and one that names its revision is said so too when the revision
of the close's curves cannot be read, as that is not the same reason. A curve that cannot be read or
drawn, a desk read that failed included, says why beside the price and never fails it. A booked
trade, or one that Check status finds committed, is shown as the position it is: the Blotter is read
again, its row is marked and brought into view and the panel opens on the position
(`bookedPosition`), saying why when the read has no row to open for it, in a pivot or beyond the
books selected; when a row search or a column filter of the table hides the row, the table says so
above its rows and offers to clear the filter, which shows the row and moves focus to it. A booking
whose outcome is not known is kept in the card that names it, its form and its panel are gone, and
New trade is held back until it is settled, so that the same booking is never offered twice; a
booking or an amendment, of a future or of a swap, that the backend refused for good keeps its form
and the edits in it, with the reason, for the person to correct, and what was previewed or prepared
for it is dropped, so that it is previewed or prepared again. No live view can book, so no new-trade
form is held while corrections arrive: the browser checks assert that New trade is not offered in a
live view, and that it says the view is live. The assistant's page report names the new trade by its
product, or by none while none is chosen (`blotter_new_future`, `blotter_new_swap`,
`blotter_new_trade`, three more pages of the closed set that the assistant does not read), and its
Looking at says so. The browser checks assert the switch, the roles, the form and the focus in it
for each product, that neither the kind dialog nor the inline booking card exists, Price before
booking and its curve with its delivery marked, no curve read twice and a curve that cannot be drawn
leaving the price, the booked row selected in view with the panel on it, and the table's note when a
filter hides it, a new trade that starts empty, the reason New trade is not offered to a historical
view, a live view and a role without the permission, a product that cannot be read leaving the panel
on the choice, a refused booking or amendment keeping its form, the retained booking and Check
status, a question answered while the page is busy, and the questions asked before a new trade's
edits are given up, each answered both ways.

Scheduled swaps (D214) and swaps whose settlement lifecycle is under way (D215) are positions of the
desk like any other, and their rows state what the desk shows. A scheduled swap
(`contractIdentityKind` `scheduled_swap_instrument`) states no single quantity, mark or mark minus
price, a fixed price only when every fixed period shares one, its delivery as the envelope of its
periods and, when its periods project from several curves, those curves (`projectionCurves`) and the
market they make together (`marketKey`, `marketLabel`), by which pivots group it. `settlement` is
`Projection`, or `Active` once a settlement determination exists: an active swap's PV is its
lifecycle's remaining value, with that lifecycle's measures (`lifecycle`), it has no mark, and its
other facts are those its projection stated (P41). A scheduled or lifecycle valuation that fails
with one of the two position-specific codes leaves the position unvalued with that code (D220), and
a risk run leaves it out and lists it. The read's `work.swapValuations` counts the valuations it
attempts: one for each distinct single-period unit, which the positions holding it share, and one
for each scheduled swap and each swap valued by its lifecycle, which are valued for their own
binding, whether or not the close can value them. The desk refuses a swap kind or valuation state it
does not define. A scheduled swap's quantity reads By period, as does its fixed price where its
fixed periods differ, and its mark; a lifecycle-valued swap's mark reads Settlement lifecycle. Each
says what it means in its tooltip. The long and short chart draws no bar for a market whose swaps
have no single quantity, as where one of them is scheduled, and refuses a market the backend gives
none when no held swap of it lacks one; each of its panels names under its caption the markets it
draws no bar for and why, as it does for swaps of mixed directions or of two floating sides. A
position that projects from several curves has no curve shape and no Open curve, and says why. In
the panel, Terms lists a scheduled swap's structure, with no single quantity, and each side's
quantity basis and unit and every period's quantity and price or index, a term every period shares
once and any other By period, with the quantity review beneath; a lifecycle-valued swap adds its
lifecycle's measures. Each side's kind and direction are the read's: its valuation's, or, for a
revision valued by its lifecycle, which has no pure valuation, the `memberships` the read states
(D207); the page works none out. Amend of a scheduled swap opens its ticket
(`scheduled-swap-editor.ts`) in the form part, as any amendment opens, and the swap ticket's
Monthly schedules · one or more months opens it for a new swap, after the panel has asked about the
swap ticket's edits; generating period rows over entered ones asks in the panel first, before the
page is busy, and D216's reviewed common-term edits of selected periods are made there too.
The ticket of a swap that has started (D441) shows each started month as read-only with the
backend's reason, keeps its delivery start, quantity basis and unit, keeps every entered month when
the term is extended, and reviews the proposed terms by their lifecycle value
(`swap-locked-periods.ts`). At an As of before the swap's latest settlement activity the read
states that instant as the reason no amendment is offered, unless the account holds
`AmendBehindSettlement` (D442).
A swap's Terms, and either ticket, offer Settlement and P&L (`swap-settlement.ts`), which takes the
form part in place of the terms, with the head's Close editor, after the panel has asked about a
ticket's edits; there it also settles selected gross contributions of the trade by one net amount,
and reconciles P&L from a captured opening under an explicitly chosen contractual-change policy
(D216). Where the wide drawer has its 720 pixels, figures of up to 17 characters, and every
payment's action, are read without scrolling sideways (checked at 1440 by 900 and 1280 by 800
pixels); elsewhere, as on a phone, a table may scroll sideways, and each figure and action can be
scrolled to. Its tables wrap their labels and keep each figure on one line, and five of them stack a
row's identifying facts in one column beside its figures: payments (with each payment's action),
balances, net candidates, cash history and period transitions; a stacked column has no column
filter, its text is searched instead, and a long unbroken reference breaks within it. A cash record
or a net settlement being entered, and a correction's due instant, are edits the panel asks about,
and a filter of a table in them is not; an action of the view that would replace a typed due instant
(another payment's calculation, a refresh, a cash or net record) asks first, while an edit of the
net form, a choice of opening or policy, and a net review, opening capture or reconciliation that
fails keep it. Reading the view again keeps the selected contributions and their typed allocations,
by contribution, and a chosen contribution, cash movement or opening the new read still offers;
opening another trade's view starts with none of them, and with no contractual-change policy chosen.
A net settlement or its reversal is recorded only from the review of its exact allocations still
shown, which an edit of the net or payment form removes, and a filter does not. A determination the
backend refuses for good keeps its calculation and due instant, with the reason, and after any other
failure of a settlement command, which may follow one that went through, as when the Blotter cannot
be read after it, the view is read again. A settlement command that goes through clears risk results
run before it, with a note, and reads the Blotter again as a live correction does, so that the panel
and the view stay, and the view reads its state again, having cleared what the command consumed,
also when the Blotter cannot be read after it: a cash record its contribution, amount, instant and
reference; a reversal its instant, reference and movement, not a cash amount being entered for
another record; a net settlement its header and the contributions it allocates. One whose outcome is
not known is kept in the panel's card, named for what it was, across a reload too, with its entries
while the view is open; Check status settles it, and Retry, which needs AmendTrade as an amendment's
does, sends it again, each with the view left open and what the command consumed cleared once it is
known to have gone through. A retained swap booking, amendment or settlement command whose retry the
backend refuses for good is released with the backend's reason, as a first send's refusal is: their
backend answers a retry with the original's outcome before it refuses one, so the refusal means
nothing was written. A refusal of the caller (access, request token, a historical view), or of an
operation identity the backend holds for another actor or payload, which may be the original's, says
nothing of a retried original and keeps it, as does any refused retry of a futures booking or
amendment, which the backend admits before it looks up the earlier outcome.
`--valuation-status-check` books a
scheduled swap after its other checks and qualifies it valued at Dec 18 and unvalued at Dec 31, with
its booked facts, its totals and its risk exclusion. `--scheduled-swap-check` compares each swap's
row before and after its first determination (P41), checks the memberships a lifecycle read states
for a pay-fixed and a receive-fixed swap, and adds a close after the January determinations that
pins no February future, at which a swap whose lifecycle is under way is unvalued with
`missing_observation` and keeps its facts, its book total and the desk's money totals (D223) leave
it out, and a risk run, the same run queued and the risk catalog list it; its browser checks drive
qualified authoring in the scheduled ticket, its review, the settlement view with net settlement
and the contractual bridge, and their retained commands in the panel.

The desk's money totals come from a second pivot convention (D223). `trading_blotter_totals_v1`
also partitions by quantity specification (D98), so a currency's swap present value across MWh and
MMBtu positions is never one number in it, and the browser may not add amounts.
`trading_blotter_money_totals_v1` partitions by the view's dimensions, the exact instrument type and
the exact currency reference only, and by definition revision when a dimension names a market or
contract; it ignores quantity specification and price multiplier. It accepts only `presentValue`,
`executionPnl` and `tradeCount`: `quantity`, `lots`, every price statistic and a price policy are
refused with `blotter_view`, over an empty book too. A group states `instrumentType`, `currency`,
`currencyReference`, its dimension fields, its measures and `unvaluedPositions`, and no `unit`,
`quantitySpecification` or `priceUnit`. PV and execution P&L add the valued positions of the group
as exact money of its one currency (`ExactMoney.Add` raises `currency_mismatch` for any other) and
are null where none is valued or the measure does not apply to the instrument type (swaps have no
execution P&L, futures no PV). `tradeCount` counts the group's distinct trades and
`unvaluedPositions` those left out (D220). `trading/blotter`, the workspace
`view` and each of its `summaries` accept either convention, together, with the summary limits and
the single valuation unchanged. `--desk-fields-check` qualifies the totals on the seeded example
against exact sums of its rows, across its MWh and MMBtu swaps, and `--valuation-status-check` at
the mixed Dec 31 close. The example holds one currency and one definition revision of each market
it holds, so the API checks (`TradingBlotterChecks`) qualify a second currency, a second reference
revision of a currency code and a second definition revision on synthetic positions.

`POST /api/market/curve-shapes` (`snapshotId` and 1 to 64 distinct `curves`, otherwise
`curve_shapes`) reads the contract prices of several curves from one load of the data
`/evaluate` would load and one snapshot of its inputs, under the same pin, identity and
permission, including a selected historical context, which the response states as
`/evaluate` does. Each curve states `curve`, `unit`, `points` and `unavailableReason`. A
curve the pinned data can read has its price `unit`, named as the Blotter names the price
units of its pivots, and a point for each contract its view selects, in the order
`/evaluate` gives them, with the delivery period and the exact price `/evaluate` gives; its
`unavailableReason` is null. One build prices a whole curve. Only if it fails with
`source_expired` or `missing_observation` are the contracts that fail alone isolated, and
each states that code as its point's `unavailableReason` with no price (D220). A curve whose
view selects no contract has no points. A curve that cannot be read has null `unit` and
`points` and states the code its own `/evaluate` read raises, which is the failure of its
one build of every contract, whatever isolating its contracts then met: `missing_curve` for
a curve the pinned data does not define, `missing_curve_view` for one the frame selects no
view for, and the code of the build for any other failure, including a snapshot the model
refuses (the same for every curve). Its neighbours are still shaped. The one code
`/evaluate` does not raise is `missing_curve` for a rate curve: `/evaluate` answers a rate
curve with its rates, which are not contract prices, so the shapes state that the pinned
data defines no price curve of that code. What fails the whole request is what is not one
curve's: authorization, the pin and its context, the request's form, a pinned observation
that cannot be found when the snapshot is assembled, and a catalog inconsistency in the
references of the price unit of a curve that can be read. The isolation passes contracts
that build in blocks that double in size and halves a block that fails, so its builds follow
the contracts that fail and never exceed three for each contract; on a 405-contract curve
with four unpriceable contracts it takes about 15 builds, not 406. Each build still
validates the whole snapshot, which is what bounds the saving when every contract fails.
`tools/run_preview.py --check --desk-fields-check` qualifies both against the reads they
replace, and `--valuation-status-check` the contracts and curves a close cannot price.

The editor opens from trade rows. Amendments append immutable latest-head booking
states with expected revision, explicit reason/effective instant, current authority
and idempotent operation identity. Previous states remain read-only. Book moves
and amendments preserve stable trade references; reusable instruments have their
own references. UUIDs remain relationship keys. New table layouts show references.

Saved Blotter views are layout version 5, the only version the application saves or reads
(`blotter-layout.ts`, `TableViews.Validate`). Besides the grid, column split and chart choices
it records `rowGroup`, how trade rows are grouped: `book` (what a new view starts with),
`market`, `instrumentType`, or `null` for a flat list, and `sidebar`, whether the sidebar lists
the view under the Blotter (D251). Pivot views keep their own `groupBy`. Nothing is
migrated. The API refuses to save a layout of versions 1 to 4, or of any version it does not
know, with `table_view`. A stored view from an earlier version appears in the saved-view list as
`<name> · Earlier format · save again`: choosing it explains and applies nothing, saving a view
under its name replaces it, and Delete view removes it. A stored view that fails to read for any
other reason still fails the Blotter's load with that reason. A pivot that groups by instrument
type lists the column once (`pivotColumns`), so it also saves as a view.

The shared header distinguishes working knowledge, retained history and the selected
close. As of and its close badge stay visible; As known on, its cutoff explanation,
the Blotter's read context and Follow live corrections open under a compact knowledge
summary. Apply and Working data appear when needed. Returning to working data opens
its newest close (D217, D219). The controls scroll with the page and have no floating
or draggable state. Jobs exposes the same context for saved valuation reports, with
Apply required after edits; operational job and node status remains current.
The Assistant launcher steps aside from a docked side panel.
Disabled booking has an explanation and an explicit return to
working inputs. Power TOUs and Reference data are under
Settings. Visible branding is LeanETRM. These presentation choices do not alter
financial contexts or authorization.

Migrations 0011 through 0015 add certified trading publications/contexts, futures
bookings, account layouts, immutable trade revisions and readable references.
Both trading backfills acquire the publication gate and lock their source tables.
Migration 0013 additionally requires stopped runtime write admission and drained
legacy calls: the gate cannot replace a function body already executing.
Disposable upgrade checks preserve original bookings and earlier certificates.
See [database storage](../db/README.md) and [verification](verification.md).

## Financial swap numerical core

The managed core now includes independent FixedSide/FloatingSide definitions and
a FinancialSwapInstrument with normalized currency and quantity bases. Delivery
and payment terms are independently owned by each side. Opposite membership coefficients carry pay/receive; positive typed trade
quantity scales the result once. Contractual fixed prices retain PriceUnit without
inheriting the observed quote's domain or tick. Floating projections must equal the
originating model's retained outright index, quote and exact dated contracts.

Supported core averaging rules are monthly index, every calendar day, equal
business-day observations, calendar-day weighting using the preceding/following
eligible observation, and explicitly supplied positive daily quantity weights.
Business-day rules require a covered exact calendar. Every required projection
must be present in date order; unsupported rules and gaps fail explicitly. The
bounded primitive delivery interval is at most 366 days. Obsolete projection-only
contracts require explicit replacement under D264. Indexed sides consume exact
pinned actual fixings from their qualified schedules (D165, D172). Pure
instrument pricing retains its due-payment refusal; enrolled trades use the
separate [swap settlement lifecycle](swap-settlement.md).

`FloatingObservationPlan` now supplies the same six-mode date selection to the
Side and its booking adapter. A generated payment retains `Applications`, with
target bounds, observation ordinal, exact weight and a versioned mapping rule.
Previous/next rules retain every represented day, including the link to an
outside-period guard observation. Each observation is resolved once; the payment
evaluator creates application cash contributions and reconciles them into the
existing observation subtotals. `ObservationWeightTotal` is exact decimal text
from the unbounded integer sum, so displaying the denominator does not narrow the
existing numerical contract. The schedule itself can be evaluated directly.

The admission service distinguishes the period of a qualified fixing from
payment frequency and projected curve tenor. `/api/swaps/observation-options`
accepts partial authoring at an exact retained context and returns source/method
choices, required typed observation coordinates and structured coverage failures.
Quantity entry coordinates contain no placeholder amounts or inferred weights.
Submitted definitions use the same compatibility and observation-plan operations.
Exact reference keys and their revision objects reject unknown JSON members, so
an unrecognized nested financial policy cannot disappear during input binding.
These are synthetic source qualifications; a product name alone admits nothing.

Migration 0102 adds immutable observation-schedule headers and typed quantity
children. Exact-version foreign keys retain the curve, index, quote, calendar,
quantity specification and quantity contract. Hash lookup is followed by a full
definition/child comparison. Legacy and observation booking entry points delegate
one private writer. Composed booking uses the same per-Side observation selection
and fixing evidence for both floating memberships, retaining their calendars and
quantity weights independently. Side lookup includes both the explicit spread and
observation schedule. Atomic publications, command retries and amendment history
remain unchanged.
The additional authoring version is `side_observation_schedule_v1`; the existing
`FloatingSide_v3`, `index_observation_fixings_v1` and six averaging definitions
remain unchanged. New rules still use one complete delivery month and one payment
per Side. Quantity weights must remain strictly positive. Other observation
windows, explicit zero weights, blocks/events, persisted recurring strips and
contract-relative or paired sampling are not admitted by this version.

Focused verification commands use disposable synthetic resources:

```sh
dotnet run --project tests/OpenEtrm.MarketData.Checks -- --observation-schedules
dotnet run --project tests/OpenEtrm.Api.Checks -- --side-observation-compatibility
python3 tools/run_preview.py --pg-bin /path/to/postgresql/bin --dotnet /path/to/dotnet --side-observation-check
```

The managed checks compare independent exact values, original day mappings,
partly fixed risk, publication boundaries, large denominators and unchanged Side
reuse. The HTTP check exercises the real authoring, valuation and saved-trade
operations. Broader convention qualification needs its own implementation and
independent acceptance evidence; these checks do not establish market-source or
production qualification.

Each side applies its own quote multiplier and payment factors to exact rational
cash amounts. Exact side PVs survive signed instrument aggregation and later
trade quantity scaling. Repeating averages and final amounts remain exact
rationals. A consumer explicitly requesting working-decimal Money rejects an
unrepresentable amount; rational PV and risk outputs do not round to satisfy it.
The currency-default discount consumer builds rates from the same full snapshot,
retains exact mapping/curve and bracketing observation identities, and uses the
existing explicit simple Actual/365 Fixed rate policy. Log-linear interpolation of
stored 18-digit discount factors uses an exact integer geometric root and a single
nearest/ties-to-even at 18 digits output rounding. Pillar gaps are bounded to 3660 days;
extrapolation is rejected. discounting=false uses one without requiring a default
mapping or rate observations. Payment dates use the declared UTC rate date basis.

Each Side now declares GenerateSchedule and PV behavior. FixedSide and
FloatingSide independently generate their own payment plan, resolve their own
price inputs and evaluate their payment PVs through the shared linear payment
pricer. The instrument delegates to Side.PV, validates common currency/unit and
the same valuation-operation identity (including scenario and discount inputs),
and sums membership-signed exact side PVs. Cross-operation cached side results
are rejected even when snapshots match. Standalone snapshot/rate paths reject
conflicting contents under one observation identity.
The financial-swap trade-valuing operation applies positive typed trade quantity
once after that sum. The current instrument implementation is
`independent_side_financial_swap_v2`.

The original numerical core used one-payment sides composed into monthly strips.
D253 replaces those wrappers with whole-term `FixedSide` and `FloatingSide`
parameters and retains their complete pricing schedules. `MonthlyFinancialSwap`
supports one to 1,200 contiguous complete months in managed valuation; retained
bookings have their separate entity bound. The single-period and recurring
editors both use the new definitions. See [side schedules](side-schedules.md)
for the current contract and qualification.
Delivery/payment dates, calendars, lookup rules and quote multipliers belong to
each side's period parameters. SideValuationContext carries no
instrument, membership sign or trade quantity. A standalone fixed side can value
with only the selected snapshot and rate inputs; a floating side additionally
requires its declared model-owned market projections. Returned side schedules
are the actual evaluated rows. Shared payment dates do not merge the side rows.
The explicit scalar-factor compatibility operation rejects different payment
dates when discounting is enabled; the rates operation resolves each side's DF.

Rate-based rows retain exact currency/default mapping, curve definition and used
pillar maturities, annual rates, factors, observations and interpolation policy.
Side payments/side PVs use `independent_side_rational_pv_v1`; instrument aggregation
uses `signed_exact_side_pv_sum_v1`; final financial-swap trade scaling uses
`financial_swap_trade_scale_exact_rational_v1`. ExactMoney retains rational or
large side amounts through all those stages. Working-decimal Money conversion is
an explicit projection that applies its precision/range; exact trade PV and risk
remain rational. No rounded unit or gross-side PV is substituted.

FuturesContract explicitly rejects full PV without required variation-margin and
settlement state. Its existing execution-P&L/open-sensitivity operations remain
available through the common valuation contract. Sides implement schedule
generation; a universal instrument schedule interface remains proposed.
OptionSide is not implemented: explicit sibling references, base-versus-final
valuation modes and exercise-control double-counting constraints remain recorded
in the architecture; O13 does not yet select an adjustment or joint allocation.

These managed contracts now have persisted default resolution, authorized swap
booking/amendments, a shared blotter and a schedule-inspection editor, described
below. Draft swap risk, interactive booked-portfolio risk and generated-close
mixed-product reports are implemented. Interactive and generated-close consumers
share portfolio materialization and scenario calculation. Fee capture, calculation
and reconciliation remain work; current futures execution-P&L diagnostics are
gross and exclude fees.

The futures editor separates trade inputs from a vertical side panel populated
from actual selected contract metadata. The financial swap editor has aligned
fixed/floating columns and initializes only unset counterpart delivery/currency
fields. No copy button is present; later edits remain independent.

## Business scenario coverage and permanent browser regressions

[The scenario catalogue](business-scenarios.md) now maps current executable
business/edge cases separately from planned OTC fixing, futures variation-margin,
active schedule-roll integration and reusable scenario/risk behavior. Eight new
managed expiry-transition checks cover the early-expiring futures source through
its dependent's later expiry, exact transition, missing/wrong/provisional/premature
finals, observation cutoff and ignoring stale live inputs under an explicit frozen
final rule. They test the current price transition, not settlement cash accounting.

The 41 temporal and administrative browser regressions are maintained under
`tests/browser/`: 17 temporal and 24 administrative checks, invoked through the
owned preview runner's `--check --browser-check --browser` options. Target validation
requires the launcher's private marker, matching health run identity, loopback and
its owned database directory. Each suite uses a fresh browser profile. The runner
starts the browser runner in its own process group and awaits teardown of all live
members before removing profiles/database files, including Node timeout/interrupt.
Unconfirmed cleanup fails qualification and retains files. Three real-process
checks cover normal termination, SIGTERM-resistant descendants and a browser-like
child outliving its launcher. macOS refuses to signal a group whose remaining
members are already exiting (`EPERM`), as a large browser renderer can still be when
its launcher returns; two more checks simulate that refusal: such a group is awaited
until it is gone, and one that outlives the refusal still fails cleanup. Browser
regressions exercise lost post-commit and malformed gateway responses, exact
idempotent retry, actual two-session access revocation, stale-form clearing and
current permission boundaries.

The scenario-engine contract in that catalogue is proposed next work. It specifies
typed immutable hypothetical overlays (separate from observation corrections),
fixed facts, dated identities, declared dependency invalidation, shared black-box
PV, explicit quantity reuse and independent full-repricing/work-count checks.
Four additional power-curve regressions verify negative outright/basis prices,
independent all-in exposure and signed exact-money multiplication. Proposed power
curve specifications and PWR01–04 scenarios cover intervals, shapes, MW/MWh,
market clocks, partial fixings, components and explicit balancing semantics. No
hourly power lifecycle, reusable shocker, OTC fixing operation, margin ledger or
production authentication was added by these test/documentation changes.
The [CI workflow and shared verification command](verification.md) passed the
complete suite on the Ubuntu 24.04 hosted runner on 2026-10-17, including browser
sandbox and owned-resource teardown checks. Production deployment remains work.

## Shared historical market view and administration

The qualified historical context now covers the existing commodity curves,
interest-rate curves, market observation histories, exact immutable definition
and reference bundles, published schedules and contract-date resolution. This is
not a trade/lifecycle implementation: those business domains do not exist yet.

**View this context** applies the common effective date and exact UTC knowledge
cutoff. It explicitly selects the latest known correction of each already selected
source fact. It never chooses another source, fills missing dates, interpolates
or rolls a contract. The context fields are also used by the date configurator;
changing them clears displayed market results/reference rows. Navigation applies
pending coordinates before reading another business screen. Authoring a schedule
example alone is a private preview until the environment is explicitly applied.
**Return to current inputs** restores the separately labeled exact-input editing
mode. Its legacy pins are retained inputs, not wall-clock-certified snapshots.

Market dates are distinct from knowledge dates. A main price calculation requires
the selected input frame's UTC date to equal the effective context date; missing
prices do not silently use an earlier frame. History charts explicitly sample
earlier market dates with that same knowledge cutoff. Inputs after the effective
day are excluded. A future contract can still be present if its immutable
specification was effective and known in the selected environment.

Migration 0009 records sealed definition bundles and observation imports in a
separate ordered commit-event stream. It uses the existing publication/commit
gate and exact knowledge cutoff, but has its own prefix and immutable commit
certificates. Source `received_at` remains audit metadata, never knowledge proof.
Definition bundles have explicitly supplied half-open applicability periods;
reference closure follows their exact sealed version links. Point prices retain
their observation instants and explicit correction chains; no artificial
carry-forward validity interval is invented for a sampled price.

`use_market_context` originally bound one retained context to the authenticated database
transaction exactly once. Restrictive RLS hides later observations, unavailable
bundles and unrelated reference versions even from raw runtime SQL. Historical
INSERT/UPDATE operations are blocked by restrictive policies and permission
admission; definer publication/sealing operations cannot bypass that boundary.
Imports and sealing recheck current permission after waiting for their commit
gate. Certificate journals remain private-write, immutable and scoped. Migration
0376 removes generic context stores; current bindings are transaction-local and
durable consumers retain their own input evidence.
A concurrent uncommitted import is excluded from a cutoff before its actual
commit, even if its receipt timestamp predates the cutoff. Restoring current
access permits exact old replay; old context IDs never restore revoked rights.

**Users & access** now provides workspace-scoped identity creation, explicit fixed
role assignment/replacement, display-name changes and access suspension/restoration.
Humans, services and agents retain distinct immutable kinds. An agent role alone
still cannot act without the existing delegation intersection. Administrators
have no implicit market-data read permission; their screen loads without fetching
the market workspace. Identity switching clears old market and administration
content, and a denied administration reload clears its tables, the agent grant cards
included, and edit forms. In the local preview, Users & access also shows every agent
grant in force in the workspace and the latest grant changes, read-only
(ai-assistant.md §7.1).
Security administration always operates on current authority, irrespective of the
historical business view.

Workspace membership controls are separate from global principal status: suspending
a member here does not disable that identity in another workspace. Administration
uses narrowly granted definer operations; runtime has no direct access to the
private membership/audit tables. Mutations take exclusive security-epoch admission
before shared admission and reject attempts to upgrade a bound request. Every
change checks the expected member version and atomically records actor, scope,
request identity and before/after state in an append-only audit. Concurrent exact
retries produce one account and one audit outcome; payload reuse conflicts. The
last current administrator is protected, and removing one's own administration
requires another administrator.

The browser retains uncertain commands in session storage scoped to preview run,
tenant/workspace and identity. Retry sends the original payload and request ID;
editing a pending payload cannot silently create another action. Only explicit
known rejections discard it; lost responses and unrecognized server/gateway
failures retain it. The directory shows the latest 100 committed audit entries;
older records remain in storage. Preview limits are 256 members and six fixed
role templates, not a generic policy language or role editor.

Authentication in this disposable preview is simulated. The synthetic fixture
provides selectable personas, including **Access Administrator**. New human preview
identities can be selected in the creating browser session. Registration does not
create a password, send an invitation or verify external credentials. The preview
issuer/login namespace is global to this disposable installation; production
identity linking, MFA, external agent credential custody and deployment hardening
remain separate work. The separate hosted mode implements operator-provisioned
invitations, password sign-in/reset and initial-owner setup; see
[private pilot operations](hosted-pilot.md).
No production identity, database or existing application was modified.

Verification for this increment: 60 frontend tests, 184 standard HTTP checks,
24 mixed-resolution HTTP checks, 14 schedule-storage checks, 50 temporal/security
storage checks and ten adapter checks pass. Source review includes independent
adversarial temporal, authorization and async review. The final owned preview passed 41 independent browser checks (17 temporal and 24
administrative), with zero uncaught JavaScript errors. These cover common context
navigation, rates, correction replay, real two-session revocation, lost post-commit
responses, malformed gateway responses, administration and idempotent retries.
Desktop and 390px mobile screenshots were inspected.
These counts qualify the synthetic preview, not production or performance.

## Bitemporal schedule contexts and current authorization

This historical checkpoint introduced the certified time-based path for published
schedules and contract-date binding, a shared half-open `BitemporalRange`, and
retained server contexts with an effective business date and exact UTC `known_at`.
Migration 0376 later replaced those stores with runtime context construction;
the following controls and counts describe the original increment. The
browser's **Known on · UTC** control replaces publication-number authoring;
**Use current knowledge** explicitly captures a new context. Minute display keeps
the exact retained timestamp underneath. Editing either coordinate discards the
old context identity. Literal dates and every reference in a candidate use the
same resolved context. An unchanged candidate reuses that immutable context.

Knowledge means certified engine-recorded commit time on the qualified primary.
This is not a claim about client acknowledgements or replica visibility. The owned
preview enables stock PostgreSQL commit timestamp tracking at startup. A narrow
routine records the publisher's full transaction identity, validates its epoch
against a fresh snapshot horizon before reducing it to the engine identifier,
and persists the verified commit time. Publication and certification share their
transaction fence through commit. A request that starts before another publisher
can correctly include or exclude that publisher according to its eventual commit
time, rather than the request's transaction number or a pre-commit row timestamp.

Each catalog retains a coverage origin, certified watermark and committed prefix.
A new commit cannot enter a previously certified time interval. Missing retained
commit metadata, future/precoverage cutoffs, unsupported tracking, timeline changes
or clock regression raise explicit errors. There is no current-data fallback.
Engine microsecond precision is explicit; finer API inputs are rejected. Equal
commit times form one boundary group, and empty temporal rectangles are excluded.

Read-only temporal facts expose `effective_from/to` and `known_from/to` by splitting
business intervals at retained correction boundaries. A February-only correction
leaves January and March unchanged. Context reads use the certified prefix in
that projection so later publications cannot alter an earlier receipt's bounds
or provenance. Original published versions and certificates remain immutable.
Existing explicit `knownThrough` API requests remain logical-prefix replay; they
do not claim timestamp certification and are not used by the normal context UI.

RLS and current permission checks apply to schedule history, commit certificates,
operation-owned input evidence and temporal fact queries. Readers can resolve
certified historical coordinates;
editors can write drafts; approvers can publish. New context identifiers confer no
authority. Runtime cannot write or alter certificates or mint its own proof rows.
Permission is checked after admission waits and again after certification work.
A retained context fails after current read access is revoked and resumes exact
replay only after current access is restored. Scope checks also protect direct
SQL, not only browser routes.

Migration [0008](../db/migrations/0008_temporal_knowledge.sql) adds three bookkeeping
stores consumed by the original workflow; migration 0376 later drops its context
store while retaining certified fact history. It adds no generic business-table framework.
It requires tracking enabled before publications and rejects installations with
pre-existing unqualified publications instead of inventing a backfill. The preview
uses fresh owned databases. Failover/restore migration and tracking-history repair
require separate evidence; system/timeline changes fail fresh certification.
Previously retained snapshots remain immutable replay inputs under current access.

This schedule-specific foundation is now consumed by the shared market view
described above. Durable curve activation, trade/lifecycle history, arbitrary
cross-catalog activation and operational recovery remain outside this preview.

Verification: 31 shared temporal checks, 20 schedule adapter/resolution checks,
57 frontend checks, 162 HTTP checks, 14 schedule-storage checks, 25 temporal/storage
security checks and ten persisted-adapter checks passed. Independent source review
passed. Final isolated-browser testing passed 29 checks, including exact replay
across two cutoffs within one displayed minute, partial corrections, candidate
reload, explicit coverage errors, role controls and 390px layout. Desktop/mobile
screenshots were inspected. These results are not throughput or production claims.

## Independent schedules, publication and contract dates

**Reference Data → Calendars → Date schedules** creates date schedules independently of curves. Canonical
references use `oe.name`; configurable namespace aliases remain future authoring
convenience. A schedule generates monthly anchors with explicit first/last months,
day-of-month or month-end intent, short-month handling, business-day adjustment
and its own known calendar coverage, closed weekdays and closure dates. Bounds are
120 months and 3660 calendar days. No exchange calendar or financial rule is inferred.

The author explicitly chooses fixed occurrences or context-month selection. With
context-month selection, `oe.ng` or `oe.ng[0]` resolves the occurrence for the
selected context month; `oe.ng[1]` selects the next occurrence. With fixed selection,
an explicit index selects from the first stored occurrence. Missing context months
fail, rather than choosing a nearby month. `+Nbd` and `-Nbd` use the selected
version's calendar strictly beyond the base. Zero offsets remain unsupported.
A literal `2021-01-01` can be used in place of a reference in the same date field.

Schedules save to PostgreSQL with a stable identity and immutable reference name.
Draft display names and rules can be edited. Saves check the opened version,
state and generation; a refreshed list cannot silently advance a stale form's
concurrency token. Publishing requires the approver's current scoped permission.
A published version cannot be updated or deleted, including through privileged
ordinary DML; editing it saves a new draft version. One draft per schedule and
exact parent/version foreign keys are enforced by storage. Known compiler/
resolver implementation `date_schedule_v1` is retained; an unsupported engine
version fails instead of running the recipe through arbitrary current rules.
Changing those rules requires a new supported engine version.

The shared **Context date** and **Known on · UTC** coordinates are explicit.
Resolution first filters published versions by the effective interval and captured
publication prefix, then uses the newest eligible publication in that prefix.
A new publication does not change an earlier selected view. Publication and prefix
capture hold a common transaction fence through commit, with scoped ordinals;
permission is checked again after lock waits. The displayed publication timestamp
is audit metadata. Timestamp-based certification now exists for the schedule path described above;
broader market/reference temporal context remains unfinished.

**Reference Data → Calendars → Date rules** uses already published
schedules in `start`, `end` and last-trading fields. `date` is used for a single
resolved date. No existing curve specification is required. The example explicitly
binds consecutive months and a last-trading offset of three business days before
start at 15:30 UTC. Users can replace a reference with a literal date. The same
context resolves every field, and receipts retain source identity, version,
implementation, calendar and context. Changing context clears stale output.

The shared contract-date library now retains reviewed date rules as durable
workspace drafts and immutable published versions (D167), replacing the earlier
session-only candidate list. Units, market specification qualification, dependency
mappings and marks remain separate from schedule creation. Explicit save and
publish operations do not activate or price contracts. Each field has a literal
date or an exact published schedule-version foreign key; occurrence indexes,
business-day offsets, the validation-context foreign key and UTC cutoff are
retained. Readers can resolve a selected published version in an explicit context
without rebinding its sources to newer schedule publications. Drafts require
current authoring access, publication has its separate permission, and historical
visibility uses certified commit receipts. Migration 0054 and its qualification
requirements are described in [the schedule contract](schedules-and-contract-sequences.md#shared-contract-date-library).
The owned preview database is removed when its launcher stops.

Migration [0007](../db/migrations/0007_date_schedules.sql) adds two market setup
tables, justified by this authoring consumer. It adds no reference catalog or
external dependency. RLS uses existing scoped read, definition-writing and sealing
permissions. Runtime cannot update publication state or canonical reference names.
API operations are under `/api/date-schedules`: list/capture, save, publish,
resolve and contract preview/save/publish/exact-version resolve. API and UI share
the same operations. Contract save/publish responses are control-only receipts;
their request identities retain a SHA-256 command hash and exact version foreign
key, followed by an independently authorized library read.

Earlier schedule-slice verification: 27 shared temporal checks, 11 contract-sequence checks, 20 schedule
adapter/resolution checks, 57 frontend checks, 140 HTTP checks, 13 adversarial
schedule-storage checks and ten persisted-adapter checks. Storage checks include
published/identity immutability, stale generations, finite dates, scope isolation,
publication idempotency and capability expiry during a blocked publication.
Independent source review passed; independent browser lifecycle checks cover
save/rename/version publication, context/view changes, literals, contract bindings,
separate-browser persistence, private candidates, filters and mobile layout. The
final browser run passed 52 checks, including two-editor stale-form reload and
concurrent-publication saves returning conflicts without overwriting or forking.

## Imported contract date lookups

The collapsed **Inspect imported contract dates** tool creates a private lookup over an explicitly supplied
contract schedule. Calendar combine/compare/difference remain library operations;
they are coding capabilities rather than the primary editing workflow. No new
tables or dependencies were added.

The form specifies a name, symbol such as `oe.ng1`, source schedule, positive
contract position, date role and test context. The symbol's spelling does not
infer its product, ordinal, date role or roll convention. The synthetic example
explicitly configures position 1 and delivery start. Supported returned dates
are delivery start, exclusive delivery end and supplied last-trading business
date. The source table shows dated contracts and their first/last trading terms.
**Before expiry** and **At expiry** test the selected recorded boundary. Exact
server instants survive minute-only display, including subminute boundaries.

The reusable managed `ContractSequence` and `ScheduleShortcut` live in
[src/OpenEtrm.MarketData](../src/OpenEtrm.MarketData/ContractSequence.cs). Resolution
uses a binary search for the first unexpired member, then validates eligibility
through the requested position. It advances exactly at expiry, never skips an
ineligible expected contract and never consults prices. A receipt retains the
symbol, exact sequence/reference revisions, rule version, position, date role,
valuation instant, dated ContractKey and date. Shared named definitions reuse a
compiled immutable sequence without merging dated contracts or histories.
Future sides/instruments can consume this same managed contract; they are not
implemented consumers yet.

The first adapter supports futures whose expiry is explicitly bound to the
retained last-trading milestone. It reads existing exact contract/series/milestone
links under scoped authorization. The standard synthetic fixture now supplies
first-trading milestones for all six futures plus explicit UTC resolution
coverage. Missing or date-only required trading instants fail; no midnight,
current-data or eligibility default is inferred. The mixed-forward fixture has
no configured sequence rather than inventing its listing/roll rules.

The preview API exposes `GET /api/schedules` and `POST` operations under
`/api/schedules/preview`, `/keep` and `/resolve`. The resolve request accepts a
kept symbol and a new explicit UTC instant. Kept definitions are private artifacts
of one browser session and demo persona, limited to 32 symbols, with no overwrite.
An identical keep is idempotent; different terms under an existing symbol return
a conflict. Current market/reference authorization is checked on every operation,
including re-resolution; stored artifacts grant no additional access. These are
not published reference definitions, durable administration or a historical
knowledge-to-revision resolver. Existing publication/permission gates still apply.

UI edits hide old results, pending operations disable controls, persona switches
clear the editor and private list, and timezone preference changes refresh only
display labels. Returned business dates never change with the profile timezone.
No automatic trade rollover, general recurrence/date-language engine, generic payment
schedule editor, VaR, covariance or rolling price-history builder is claimed.

Historical verification for the earlier rolling-shortcut slice: 11 managed sequence checks, five targeted adapter checks, 55
frontend checks, and 79 HTTP plus ten persisted-adapter checks in a fresh owned
standard preview. Independent adversarial review covered ordering, temporal
boundaries, eligibility, precision and current authorization. An independent
web tester passed 36 checks in an isolated headless browser, covering exact
subminute expiry requests, saved-symbol reuse, conflicts, profile isolation,
timezone refresh, stale-result clearing, existing curves and 390px mobile layout.
Desktop/mobile screenshots were inspected. These are synthetic preview results,
not production or cross-browser qualification. Targeted commands:

```sh
dotnet run --project tests/OpenEtrm.MarketData.Checks -- --contract-sequences
dotnet run --project tests/OpenEtrm.Api.Checks -- --schedules
```

## Implemented scope

The managed library in [src/OpenEtrm.MarketData](../src/OpenEtrm.MarketData)
constructs immutable commodity curves from explicitly selected observations.
Supported operations are direct prices/spreads, base plus spread, and typed scaling
plus spread. Every constituent mapping is explicit. This first mapping
subset requires equal delivery periods and the same delivery-profile reference.
Unsupported shaping, interpolation, FX and automatic unit conversion are rejected
through the type/mapping contracts rather than inferred.

The [synthetic acceptance case](examples/mixed-resolution-gas.md) now qualifies
managed mixed daily/monthly views and separately quoted BALMO contracts through
equal-period benchmark/basis bindings. It adds 24 checks and an optional 87-row
synthetic CSV. The test includes an expired monthly future final to prove it is
not a fallback for missing BALMO marks. Monthly tail inputs are forward marks.
The fixture is now persisted/adapted through an explicit `--example mixed-gas`
disposable preview. Eight saved dates pin their per-curve contract selections;
month-end BALMO returns an explicit empty delivery window. Commodity histories
evaluate the exact requested dated member, including saved marks outside the
displayed window, and retain unavailable/expired samples as labeled chart gaps.
Corrections retain their source frame's selections. New preview instances serve
their own frozen web assets. Unequal-period
monthly-base projection, BALMO shaping, aggregation and OTC fixing rules remain
unsupported. Existing explicit final-future freezing does not qualify those rules.

The synthetic example has five levels: futures, base-location gas forwards,
regional gas forwards, hub power forwards and local power forwards. Shared
constituents evaluate once per build, and each result retains exact observation
lineage. All-in curves have only their declared direct inputs. Instrument pricers,
shared position risk and scenario APIs now consume this model. Full futures
settlement and variation-margin processing remain work.

Curves carry the common quote, location, delivery profile and settlement target.
Dated constituents retain delivery/expiry and exact futures-series links. Reusing
a contract within a definition bundle requires compatible quantity, currency,
location and profile specifications. Resolved futures metadata includes quote,
lot size/basis and dated terms. The database checks product economics and the
known last-trading milestone; the managed model requires the exact resolved
futures specification supplied by its caller.

The SQL and managed core fixtures test their respective boundaries. The preview
now includes an adapter from the exact persisted sealed bundle into the managed
model. It verifies the bundle's market and reference pins, uses invariant ISO-date
parsing and loads reference relationships through scoped RLS reads. The managed
core itself receives resolved inputs; it does not query a reference registry or
establish entitlement/approval. Cross-revision identity compatibility and qualified
ingestion remain gates before exposing general history APIs.

## Units and monetary precision

[0002_market_data.sql](../db/migrations/0002_market_data.sql) adds commodity
measurement bases, quantity specifications, quote specifications, uniform delivery
profile definitions, generic numeric value specifications, settlement target links
and cash-rounding conventions.
Energy and volume specifications can coexist for one commodity; their conversion
is not inferred. Legacy products/rate definitions still use the initial canonical
commodity-unit links. Mixed-basis product/rate extensions remain further work.

`Money` carries an exact currency reference. `Quantity` carries an exact
commodity/basis/unit specification. `UnitPrice` carries its quote specification,
including currency, denominator quantity and quote multiplier. Price × compatible
quantity returns money and applies the explicit quote multiplier. Arithmetic
rejects incompatible references; display minor units never select cash rounding.

The first supported numerical policy is
`exact_18_fractional_abs_lt_1e24_v1`: plain decimal inputs with at most 18 fractional
digits, magnitude strictly below 10^24, exact addition/subtraction/multiplication,
and checked bounds at every intermediate operation. Integer arithmetic implements
the policy; no binary floating-point or silent decimal multiplication rounding.
An operation needing additional precision raises `precision_loss`. This is a
qualified narrow arithmetic mode for this slice, not every future pricer's policy.

Cash rounding is a separate call with exact convention, currency, increment,
tie rule and requested stage (`cashflow` or `payment_total`). Supported ties are
to-even and away-from-zero, including negative values. Trading ticks and clearing
increments are separate metadata. Actual daily/final settlement observations must
meet their clearing increment; derived curve values are never rounded to it.

## Interest-rate curves and numerical policy

Rate curves are admitted published interest-rate curve definitions (D359; see
[curve definitions](curve-definitions.md)). Each tenor label has its own generic
numeric series and retained observation history; it is not a fictional commodity
contract. Marks are recorded in the definition's declared unit (percent or
decimal per year) and validated against that unit's range. The synthetic
**Interest rates** fixture curve keeps three fixed dated tenors with decimal marks.

[0215_rolling_rate_curves.sql](../db/migrations/0215_rolling_rate_curves.sql)
replaces the dated `rate_curve_points` of
[0006](../db/migrations/0006_rate_curves.sql) with `rate_curve_tenors`: an admitted
curve pins its definition version and carries its terms, which sealing checks
against that version; tenor series must be non-price, dimensionless numeric
series. Missing marks never become zero or an interpolated value.

At a close, `t_0` is the UTC date of the valuation instant, which must equal the
close's business date. The curve's pinned date list resolves each tenor to a pillar
from `t_0`. [RateCurveMath](../src/OpenEtrm.MarketData/Calculation/RateCurveMath.cs)
is an original, project-owned implementation of the offered conventions: ACT/365
Fixed and ACT/360 year fractions as exact ratios; simple, continuous and annual
compounding; log-linear discount-factor (the exact geometric root of
`DiscountInterpolation`) and linear zero-rate interpolation; no, flat-zero and
flat-forward extrapolation. The discount factor at `t_0` is exactly 1 and brackets
the first pillar. Exponentials and logarithms use the 30-digit lattice arithmetic
with guard digits, and each factor rounds once to 18 places, ties-to-even, under
policy `rate_curve_lattice30_to_even_18_v1`. Presentation rounds to six places.

Rate checks cover every offered convention against independent 50-digit Decimal
oracles (within one unit of the 18th place), the `t_0` anchor, extrapolation and
its refusal, the maximum bracket span, percent and decimal marks, negative rates,
unsupported conventions and exact sources, pins and cutoffs.

## Immutable inputs and source expiry

Definition bundles accept inserts while draft and become immutable when sealed.
Sealing validates completeness, types, cycle freedom, mappings and futures terms.
Each definition write locks and increments the bundle generation: a concurrent
sealer with a stale repeatable-read/serializable snapshot must retry. Sealing
establishes neither economic approval, data rights nor knowledge publication.

Price and numeric observations share the same storage. A `series` row identifies
an exact dated contract/quote or a reusable numeric input with a value specification.
The first non-price types are quantity ratio and dimensionless number. More value
kinds require their own supported typed specifications. No fictitious contract is
needed for a numeric series, and there is no `fixed_heat_rates` table.

`curve_inputs` binds a multiplier to either an exact numeric series/source/role or
an explicit typed constant. The first multiplier binding applies to the curve's
constituents as declared; delivery-dependent multiplier mappings remain future
scope. A missing series observation raises an error, never a constant fallback.
Ratio orientation is numerator=input quantity and denominator=output quantity.
Only the named direct/add/scale-add rules execute; no general scripting is enabled.

Observations append separately against sealed definitions. Source event/revision
identities are unique. Corrections retain and must reference an already existing,
compatible predecessor. Updates, deletions, forward-reference corrections and
correction forks are rejected. Duplicate source-revision writes are conflicts at
the SQL boundary; an idempotent ingestion operation is not yet implemented.

The managed snapshot takes exact observation selections under the explicitly named
`ExactPinnedFinalObservationsNoAgeFiltering` policy. This narrow policy intentionally
applies no age filtering to supplied pins; it does not select or carry forward
values. Production source priority, sampling and staleness policies are unimplemented.
Snapshots pin one coherent variable value per series, with separately
named frozen inputs. No implicit latest lookup occurs.

Source-expiry policies supported here are `require_live` and
`freeze_final_future`. The latter requires an explicitly selected final-contract
settlement from the declared source at/after the resolved future expiry. It never
substitutes a daily settlement or rolls. Missing final inputs raise an error.
Forward settlement targets and payments remain independent of upstream futures.

Both SQL and managed instants use the range from year 1 up to, exclusively,
`9999-12-31T00:00:00Z`; delivery dates also exclude that reserved date. Managed
contexts require UTC instants. Receipt timestamps are audit metadata, not
`known_from`. The separate schedule path now certifies engine commit-time contexts; these market
observation frames have not yet adopted that resolver.

## Pinned histories

`ObservationArchive.ReadPinnedHistory` reads a half-open observation-time interval
for one exact series from an explicit set of observation IDs. Raw corrections are
retained separately. The result never selects a newer correction, carries a price
forward or fills a missing sample. Those pins are supplied explicit inputs, not
certification of a wall-clock `known_at`. Histories are ready to identify sample
columns. [Aligned dated-factor history](risk-factor-history.md) and
[parametric risk](parametric-risk.md) subsequently add certified common sampling,
sample covariance and native delta-normal VaR/ES.

## Security boundary

[security.md](security.md) documents common role templates, persisted identities,
scoped grants/delegations, protected catalog ownership/sharing and enforced RLS.
Database requests bind trusted authenticated identity to an exact login/transaction,
with a revocation fence and actual-current expiry checks. An agent has a separate
principal/login kind and intersected delegated authority. The managed evaluator
also operates over supplied current security state.

The local preview includes workspace administration screens and atomic access
audit, alongside its restricted market/reference/schedule APIs and PostgreSQL
adapter. Production authentication, general trading APIs, business approval
commands and broader operation audit remain prerequisites for an exposed service.
The storage routines do not implement sign-in or a trading application.

## Verification

Use the SDK pinned by [global.json](../global.json). The MarketData and Rates libraries and their check projects use the framework
only. The API pins Npgsql for PostgreSQL access:

```sh
dotnet run --project tests/OpenEtrm.MarketData.Checks/OpenEtrm.MarketData.Checks.csproj
dotnet run --project tests/OpenEtrm.MarketData.Checks -- --mixed-resolution
dotnet run --project tests/OpenEtrm.Rates.Checks/OpenEtrm.Rates.Checks.csproj
python3 tools/check_reference_schema.py --pg-bin /path/to/preinstalled/postgresql/bin --market --security
```

The managed checks exercise numerical/type failures, five-level building, dependency
reuse and independent all-in values, frozen source expiry, immutable correction
contexts, concurrent deterministic builds and current scoped/agent authorization.
The database suite uses a new private Unix-socket-only cluster and tests real
constraints, correction writes and both write/seal orderings at all three supported
isolation levels. No native database build is performed. Passing checks establish
these bounded contracts, not a production application or performance benchmark.

At this market-data checkpoint, 90 managed core checks, 29 rate checks and 173
combined database checks passed. Independent adversarial reviews covered the series/unit/history
boundary and SQL authorization/RLS. These numbers describe synthetic regression
checks at that checkpoint. The [verification guide](verification.md#current-runner)
describes the current suites.

## Disposable local market workbench

The TypeScript client in `web/` and ASP.NET host in `src/OpenEtrm.Api/` are an
explicit **local synthetic preview**, not production authentication. Install the
SDK pinned in `global.json`, Node from `.node-version` with its bundled npm,
Python 3.12+ and stock PostgreSQL 19 binaries.

The browser build typechecks with TypeScript and uses the pinned build-only
esbuild 0.28.2 dependency to bundle the application entry. This reduces module
requests during startup. The existing chart and table vendor modules retain
their separate files and license notices; the deployed application needs no
Node runtime or bundler.

`npm run lint --prefix web` runs the pinned, development-only ESLint 10.16.0 with
its recommended rules (`web/eslint.config.mjs`) over the web project: the
TypeScript under `web/src` with the recommended `typescript-eslint` 8.74.0 rules,
and the JavaScript build scripts and modules under `web/tests`. `npm test --prefix
web` runs it first, so the complete verification command and CI include it. The
rules are syntactic; none reads type information.

TypeScript 7.0 has no programmatic API for the linter's parser, so two compilers
are installed side by side under npm aliases, as the TypeScript 7.0 release
describes. `@typescript/native` is TypeScript 7.0.2 and provides the `tsc` that
typechecks and emits the build. The name `typescript` resolves to
`@typescript/typescript6` 6.0.2, whose API only the parser imports; its `tsc6`
binary is not part of any build or check. Remove the second compiler when a
released parser supports the TypeScript 7 API.

The same command then runs `prettier --check` with the pinned, development-only
Prettier 3.10.1. The web project's TypeScript, JavaScript and JSON use Prettier's
default style; `web/.prettierrc.json` sets only `endOfLine: auto`, so a checkout
with either line ending passes. `npm run format --prefix web` rewrites files to
that style. `web/.prettierignore` leaves out the build output, the retained test
data under `web/tests/fixtures`, and the pages and stylesheets under `web/src`,
whose text the build and several checks match. Checks that extract a function or
statement from a source file match the formatted text, so a change to the
formatter's version or options can require updating their patterns.

Startup explicitly requests compact bootstrap metadata and an access projection.
For a selected, verified identity, the server reads its current permissions in
the same response; the browser validates the identity and consumes that projection
once for navigation. Anonymous local preview still selects its synthetic identity
explicitly and reads access afresh. Profile refreshes, identity changes and every
business operation independently check current authority. The default bootstrap
response retains its existing shape.

`GET /api/workspace/navigation` is a separate typed response for the initial
directory and date picker. Its managed read obtains each curve's explicit market
type and, for commodity curves, its commodity and label; interest-rate curves
have `category: null`. It also obtains all authorized curve display names, exact
bundle/reference/context identities and frame summaries. It does not construct
the pricing model or load observation values or the unit-conversion catalog.
The browser retains navigation separately from the full workspace and hydrates
the latter only for consumers of its definitions, references or source pins.
Hydration must match the same account, selection, context and revision pins;
late responses cannot restore an earlier view. Existing full workspace endpoints
retain their response contracts. Every definition and reference read orders its
rows by the table's primary key within the selected revision, so identical pins
give identical arrays whatever plan the database chooses.

First dated-curve pricing explicitly requests complete workspace metadata with
the evaluation. Both projections share one bound authorized model read; catalog
observations remain empty while the price response retains its selected source
facts. The browser validates both before accepting either and renders the exact
unit/header before the chart. Evaluation without this explicit request preserves
its existing response and avoids metadata-only reads. No-date curve details and
reference inspection continue to use the full catalog endpoint.

An explicit Blotter directory first checks whether either raw futures or swap
revision table contains a visible row under its already bound trading context.
Any such row retains the full valuation path. An empty set uses the same report
projection after validating the view/books, exact sealed bundle and reference
visibility, and completeness of selected observation pins. Directory metadata
and final authority checks remain fresh. Narrow navigation and empty reports
defer validation of economic material they do not consume; priced catalogs
and nonempty reports continue to require complete supported financial inputs.

Migration 0041 removes a duplicate permissive access check on 35 reference tables
whose restrictive visibility policy already checks the same authority on every
invocation. Catalog-only policies and the separate imported-quantity restriction
remain. Exact helper and policy guards reject schema drift before changing these
policies; retained deployments require a separately qualified schema baseline.

Run:

```sh
python3 tools/run_preview.py \
  --pg-bin /path/to/installed/postgresql/bin \
  --dotnet /path/to/installed/dotnet
```

Open the printed `http://127.0.0.1:PORT` URL. The screen opens as the read-only
Viewer demo user. **Market data → Curves & prices** lets users browse by commodity
or market type, with Futures, Forwards and Rates filters. Choose a curve and the **Market date**
dropdown at the top, or click **Explore sample power prices** to explicitly open
local power forwards for 18 Dec 2020. Six delivery months use four saved dates.
Select **Price history** beside a contract to follow its prices over time, distinct
from the curve's delivery-month axis.

**Profile** holds the user's display time zone and browsing layout. D302 stores
its closed presentation contract in authenticated human/workspace/example
versions: commodity/type filters, the selected detail tab, sidebar/curve-list and
menu-group collapse, and assistant launcher visibility/minimization. The Market
filter is a commodity code or none for **All markets**. These preferences are
shared by the main window and popped-out Blotter through the same server reader.
An absent row starts the current presentation contract; old browser records are
not imported. Unsupported browser zones are explained and require explicit Save
before replacement. Ordered saves retain uncertain request identities; ownership
changes and optimistic conflicts refuse instead of overwriting another profile.
No financial context, input policy, credential or authority is a preference.

The navigation sidebar can collapse to an icon rail on desktop or hide its menus
on mobile. Groups and the curve list expand independently, with keyboard-accessible
controls. Their server preferences do not change permissions or financial inputs.
Editor arrangements that use their own layout store retain that separate contract.

The curve list orders its groups, and the curves within each group, by display
name with the browser's locale collation; for example, **Local power · all-in
prices** precedes **Local power forwards**. Grouped by market type, each group
is one market type. Grouped by commodity, each group is one commodity, and
interest-rate curves, which have no commodity, form the **Interest rates** group.
Groups never merge by name. Interest-rate curves appear under **All markets** and
the **Rates** type filter. The **Market** filter lists **All markets** first,
then each commodity in display-name order. **All markets** is the absence of a
commodity filter rather than a code, so any commodity, whatever its code, can be
chosen on its own. The order depends only on names;
equal names keep the order of the server's directory response.

Every regular table provides **Filter rows**, **Column filters**, a matching-row
count and **Clear filters**. Case-insensitive search matches words across displayed
cells; text in hidden columns is not searched. Column dropdowns list their distinct
available values and match selected whole-cell values exactly, and a column filter
stays active while its column is hidden. Column selections combine with that search. Matching uses displayed strings,
including exact decimals, without parsing or rounding financial values. Filters
only hide table rows. Charts, calculations, selected market inputs and connected
worksheet tables remain complete.

Table filters are transient and scoped to the profile, exact market frame/curve
and relevant contract/view, or reference category/revision. They survive harmless
presentation redraws, reset when those data scopes change and clear on profile
load. Stale detached controls cannot edit a newly rendered table, and controls are
disabled during pending reads/writes. Filter text is not a persisted profile field.

Dates and times display to the minute in the selected profile time zone. Exact
instants and selected version IDs still drive requests. Repeated local clock times
show an offset when necessary; same-minute price versions have distinct readable
labels. Delivery dates retain their contractual calendar identity. User-visible
text, tables, date choices and errors omit GUIDs. Reference data resolves linked
names and units instead of displaying key columns. API keys remain exact underneath.

**Price sources** shows the prices and conversion factors actually used by the
selected curve. **Profile → Preview access** allows an explicit switch to Market
Data Editor. Use **View changes** on the January gas-future price and save `3.1`
instead of `3`: January local power builds from `29.1` to `29.8`. The separately
observed all-in alternative stays `29.1`. This is a data correction and new input
selection. Temporary [risk scenarios](risk-engine.md) use separate immutable
overlays without publishing corrections. Earlier selections retain
their inputs. **View this version** supports explicit reconciliation; the application
never switches to a newer revision automatically. If a write's acknowledgment is
lost, reload and inspect **Price changes** before resubmitting. Changing display
preferences preserves an unfinished edit; changing the financial context clears it.
Switching demo users clears the selected curve before applying their preferences.

The catalog browser separates business **Reference data** from **Market setup**
(pricing, delivery, settlement and rounding configuration). Internal relationships
and version records stay outside the category lists. This is presentation
organization over the same authorized exact-version data, not a new permission.
Location types reuse the existing taxonomy. The synthetic preview includes pipeline,
node, hub, region, terminal, delivery point and physical-site examples, plus a
supplied WGS 84 point on a synthetic facility. Optional paired latitude/longitude
columns are added by migration 0004, with no new table or GIS extension. No route,
region boundary, topology or geographic risk inference is implemented.

The reference inspector includes units, currencies, commodities, locations,
venues, rate/index definitions, futures and quote/quantity/value specifications.
Every financial numeric API value is a string; browser numbers are used only for
chart coordinates. Calculation occurs in the exact managed engine. The server
exposes the existing supported rules; there is no browser financial engine.

The launcher creates a new private directory and Unix-socket-only PostgreSQL
cluster, verifies its exact data directory before loading anything and seeds only
original synthetic data. It accepts no existing database URL. The app uses separate
restricted authenticator/runtime logins and current database grants, rather than
the bootstrap owner. Runtime transactions issue/bind a capability and check the
operation under RLS. Test identities are chosen from a finite server-owned list.
The preview adds these identities only to its owned fixture; the migrations seed
no users or grants.

HTTP listens only on IPv4 loopback with exact Host/Origin checks, request deadlines,
anti-forgery protection and random short-lived HttpOnly SameSite cookies. The
preview is not a general multiuser login service: any local browser can select a
test persona. Input selections are session-local and corrections are shared inside
the disposable synthetic workspace. Sessions serialize operations; the UI locks
context controls while a request is pending and never retries mutations.

Ctrl+C stops only the owned child process and cluster and removes their directory.
Uncertain database startup/cleanup retains its private directory instead of deleting
potentially live files. Build output stays in ignored directories. `--no-build`
reuses existing managed/client output. Interactive standard previews,
`--regional-seed-startup-check` and `--scheduler-check` also need a built
`src/OpenEtrm.Worker` matching the API build, because they run the lifecycle
scheduler (D492). No native builds, container images, existing
applications, production resources or external DNS are involved.

### Verification

```sh
# Includes build, 56 HTTP checks, ten adapter checks and owned-resource cleanup.
python3 tools/run_preview.py \
  --pg-bin /path/to/installed/postgresql/bin \
  --dotnet /path/to/installed/dotnet --check
```

Run `npm test --prefix web` for the 51 browser-independent presentation/preference
checks, including DST folds, exact date-choice identities, unit links, market-type
filters, hidden IDs, preference isolation/schema validation, storage failure,
reference/setup separation and coordinate labels.
These exercise the view model and preference storage, not a rendered browser.

The HTTP checks cover permissions, CSRF/Host/Origin boundaries, exact numeric
transport, ten commodity curves and one rate curve, dependency propagation versus independent all-in marks,
precision/grid rejection, old-input replay, correction conflicts, current roles,
session isolation and recovery without a mutation response. Rate checks cover
percentage display, exact rational discount factors, dated sample history, corrected
rate replay and independence from commodity prices. Adapter tests reject
mismatched bundle pins and run the real persisted fixture under non-Gregorian
server cultures. The separate core, rate and database suites contain 90, 29 and 173
checks respectively. Independent security and domain reviews cover the adapter,
async behavior, numerical/temporal boundaries and resource lifecycle. Nineteen worksheet checks in an isolated headless browser with a new temporary profile also
exercise single-contract diagrams, connected curve tables, common and exceptional
row mappings, shared-input tracing, single/all-contract toggles, month/date changes,
source revisions, independent all-in marks,
rate calculations, time-zone preferences, mobile scrolling and malformed-trace
error clearing. Desktop/mobile screenshots are inspected separately from the
functional checks. Another 27 rendered-browser checks cover layout/menu persistence,
profile isolation and reload, global/column/empty/clear filters across all six
regular table types, stale controls, context reset, pending-read disabling and
responsive navigation. The worksheet regression checks also pass with ordinary
table filters present. These remain preview QA, not production qualification.

### Per-contract pricing explanation

For curves with evaluated dependencies and for rates, **Price sources** and
**How it’s priced** open on one contract/maturity with linked selectors. A supplied
curve with no evaluated dependencies shows all contract prices and their source
observations immediately in a plain table, without single-price boxes or redundant
contract controls. **Show all contracts** displays a spreadsheet-style worksheet with
one table per curve, dated contract/price rows and connections between tables; the source table combines and deduplicates their observation
lineage. **Show selected contract** returns to the retained selection. This shared
presentation mode applies to rates too, and never changes the selected market
inputs or triggers a valuation request. A source revision outside the displayed
contracts is hidden when returning to a single-contract view. Commodity diagrams follow actual evaluator evidence: each node retains
its curve, dated contract, quote, exact value, observation lineage and variable or
frozen-final input use. Edges identify the actual base/spread evaluations; scaling
steps retain the exact multiplier and its observation, or an explicit constant.
Shared computations appear once per contract breakdown. Independent all-in prices
have a single supplied-price node and no inferred upstream relationship.

In the all-contract worksheet, a common connection replaces individual wires only
when its complete source/target row mapping is one-to-one, delivery starts/ends
match exactly, and the target rule, factor value/identity/specification, input
source/role and variable/frozen use agree. Every underlying row pair remains in
the view model. Differing or shared-source mappings get explicit row connections;
matching month labels or similar prices never establish a relationship.

Tables display exact strings in selectable cells, row numbers, column letters and
units. Scaling tables show their supplied factor. Non-monthly rows show exact
half-open delivery intervals; duplicate period labels receive deterministic
presentation ordinals rather than GUIDs. Selecting a row traces its ancestors and
its descendants separately, without expanding through a shared source to sibling
outputs and their unrelated inputs. The worksheet scrolls horizontally within its
panel; wider screens use the available width. Rates show separate annual-rate and
actual-day input tables connected to their exact discount-factor maturities.

The calculation table displays server-produced values and explicit equations; the
browser performs no financial arithmetic. The source table lists only observations
used by the selected contract, with supplied source names and units. Missing or
inconsistent links/lineage fail visibly and clear the diagram. Changing the market
date, curve or identity clears prior evidence before new work; corrections and
old-input replay retain the matching calculation trace. Rate views show annual
rate, actual days/365 and the original simple-discounting expression.

The diagram is a rendering of evaluated relationships, not a graph database or an
allocation of exposure. It scrolls inside its panel on narrow screens; the exact
calculation/source tables remain accessible alongside it. Structural view checks
cover dependency closure, shared nodes, frozen labels, stale root evidence,
missing/duplicate links and cycles. HTTP checks reconcile every returned trace
node using independent decimal arithmetic and verify all-in independence.

### Hosted preview gates

The intended hosted domain remains leanetrm.com. This host refuses to start unless
`--local-preview` is supplied and is not suitable for a public deployment. Before
hosting: integrate verified sign-in and session revocation, remove persona-based
capability issuance, commit durable operation audit, configure a private test
workspace/database, complete end-to-end browser checks and review the deployment,
TLS/proxy configuration, migrations, backups and rollback. Prepare a reviewable
isolated release before approval to expose it. Existing server applications and
DNS remain untouched. There is no deployment or production qualification in this
local preview.

## Mixed-period browser verification

The separate `--example mixed-gas` instance passes 24 HTTP checks over eight
saved market dates and seven commodity curves plus the basic interest curve.
The standard dataset still passes 56 HTTP checks and 10 adapter checks. The web
suite passes 51 checks, including exact daily/monthly/BALMO labels and explicit
history availability. Fifteen checks in a new isolated browser profile cover
dated history gaps, actual column-filter choices, single-contract source boxes,
connected all-contract tables, distinct BALMO inputs, month-end emptiness,
February rollover, hidden internal IDs and mobile page containment. These checks
use owned disposable resources; the user preview is a separate retained instance.
Desktop and mobile views are also inspected visually. No public deployment or
publication is implied.


## Financial swap booking and schedule inspection

The local application now books and amends monthly financial gas/power swaps
through the same authorized operations used by its editor. Each side owns delivery
and payment terms, generates its actual valued schedule and computes its own PV.
The instrument applies membership signs to completed side PVs; positive trade
quantity scales the sum once. Fixed contractual strikes do not inherit observed
market-price bounds or tick sizes. Preview validates current head, effective time,
reason and compatible exact quote/unit references before confirmation.

Booking exposes monthly-index and daily-calendar arithmetic averaging. The latter
requires complete, unambiguous, live dated daily contracts: a monthly mark cannot
fill a gap. Thirty-one January reset rows can feed one monthly payment. Reset cash
allocations remain rational and sum exactly to the side payment; the final trade
amount must fit the declared exact working format. Each side inspector retains
prices, weights, lookup/observation lineage, cash, payment time, discount mapping,
curve/pillars, DF and PV. User-local clocks affect display/entry; contractual
intervals and the explicit rate-date basis retain their meaning.

Currency defaults and supplemental immutable daily-market bundles respect the
common effective/knowledge context. A later backdated mapping does not alter a
certified earlier view. Migration 0052 rejects a second default for the same
definition revision, exact currency reference, instant and publication, and the
lookup raises `swap_discount_ambiguous` instead of choosing between tied latest
mappings (D166). The shared backend blotter displays projected swap PV and
futures execution P&L as separate nullable measures, with typed product partitions
in pivots. Saved account layouts retain their choices. New trade offers Futures
or Financial swap; both have backed booking and latest-head amendment operations.
The swap editor uses aligned vertical columns and initializes only unset peer
delivery/currency fields; subsequent edits remain independent.

Owned standard previews include sixteen explicit monthly/daily gas/power examples
across the same four weekdays, alongside the original eight futures. The examples
share Book B, while Book A stays futures-only. Portfolio risk now accepts either
book or their combined holdings under the common instrument valuation operation
(D181). Seeding uses
stable authorized commands and retries without duplicates. No live feed, actual
fixing ingestion, recurring payment strips, physical delivery, PPA or
fee/reconciliation workflow is enabled by this slice. Broader core averaging
strategies remain hidden until calendar/weight capture and persistence exist.


## Generated payment dates and commodity selection

New swap entry selects commodity from exact reference data and filters the
compatible floating indices, curves and working units. The editor labels its
selector Floating Index. Reset frequency and averaging method are distinct:
monthly index/no averaging or daily calendar/arithmetic mean are backed choices.
Payment frequency supports monthly settlement across a whole-term Side with multiple delivery months, including daily observations within each month.

Each side owns an explicit payment rule: days after its last delivery day, or a
specified day of the following month. Calendar/business-day lag, short-month
reject/clamp and unadjusted/following/preceding/modified-following/modified-preceding adjustments are
implemented with covered exact reference calendars. Lag precedes adjustment.
Missing/inapplicable parameters, inconsistent dates, unknown conventions and
unsupported coverage fail explicitly. Managed generation reuses the shared date
rolling kernel; database admission independently validates the generated result.

Actual valued plans retain their rule/calendar evidence and generated
unadjusted/final dates. Payment dates display as dates and never shift with user
time zone. Under D403's explicit `utc_payment_day_v1` policy, standard cash is
due on its UTC payment date, becomes overdue on a later UTC date and remains
valued while unpaid on that date. A later same-day fixing retains projection and
risk until its qualified publication is available. Correction due instants and
exchange option expiry retain instant semantics. Stored contracts are never
silently converted: incompatible contracts require reviewed replacement with
consistent terms, exact relationships, identities and retained programs. There
is one supported execution contract. Amendments append immutable definitions/events. New entry has no editable
payment date/time field. New rule identities remain distinct even if their
currently generated dates happen to coincide.

The swap editor's schedule-date helper calls the common published resolver for
delivery start/end entry. Its symbol catalog and date resolution share the exact
editor context; a later publication does not change either. Reviewed results show
the actual date, source version and occurrence. Apply writes a literal date to
the selected side field and invalidates valuation; the trade has no moving symbol
binding. Read-only revisions cannot apply results, and form/context changes,
denial and close discard pending or resolved helper state.

Payment-rule option lists are returned by the backend from the same typed
conventions used to parse inputs. User-maintained commodities, indices, calendars,
units and currencies still come from selected reference rows. The standard local
sample dataset links quotes, rates and trades to `usd` / `USD` / `US Dollar` in
`ref_data.currencies`; the UI does not substitute a currency label.

Shared grids suppress row activation after pointer dragging, text selection or
scrolling. Deliberate pointer and keyboard activation preserve source-row identity
through virtual scrolling. A column width a person sets survives later redraws at
another grid width, such as when an opened menu adds a page scrollbar, and a saved
view stores it. A redraw takes the rows out of the page and puts them back, which
makes the browser report text typed in a cell's entry as entered; the grid keeps
that report from the entry and makes it when the person presses Enter in the entry
or moves focus on, or as the redraw ends if the entry is gone or something else
has taken focus. Schedule tables have a single bounded scrolling area; shared table
text uses consistent spacing and tabular numeric alignment without changing exact
values or exports.

The separately selectable [exchange futures example](exchange-futures.md) uses
public product facts and synthetic observations. V2 lot normalization supports
physical/cash terms, fixed totals, explicit calendar-day rates and published
power-hour totals. Basis quotes retain exact regional-index and benchmark-series
settlement references while remaining independent factors for current mark risk.
Deal display precision is shared current presentation outside financial history;
Profile has no amount-precision controls. Daily/final settlement and variation
margin remain unimplemented.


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
Variation-margin processing and full futures settlement PV remain unimplemented.

## Shared quote-input scenarios and open futures sensitivity

The managed risk path now uses a `ValuationPortfolio` projection of trade-owned
instrument quantities. Common `Instrument.Value` delegates to instrument PV;
futures explicitly select execution P&L. The book owns holding arithmetic and
exact net quantity/cost compilation for book-only reports. Repeated instruments
share one unit value per affected scenario, including across books. The risk
engine compares returned values without inspecting pricing methods.

`Instrument.MarketFactors(context)` returns immutable exact quote-factor metadata.
Books ask each unique instrument once, validate its complete pinned factors and
union those references. Curve consumers use a common context resolver for explicit
transitive recipes; no upstream factor is inferred for an independently marked
all-in curve. API discovery respects selected books/portfolios. Bumps stay explicit;
manual available-factor scenarios remain possible. Book summaries support up to
4096 factors; holding-detail requests retain the 16-factor response bound.

Synthetic gas and ERCOT curve checks exercise real unit swap PV through four and
two basis edges, respectively, across multiple maturities. The independent oracle
uses explicit signed quote incidence, including a Waha/HSC hedge and an independent
Waha all-in control. Unit checks cover MWh/kWh price/quantity invariance, derivative
dimensions and wrong-basis rejection; existing power checks cover 23/24/25-hour
energy, TOU and exact fractional interval allocation. These checks do not qualify
exchange data or establish physical-energy equivalence between gas and power.

The [benchmark](risk-benchmark.md) reports 50,000-position calculation work and
memory. It excludes production reads/transport and does not lift booking database
bounds or implement generic booked-swap/rate/volatility risk. Full futures PV and
variation margin remain unsupported. Core policy and futures convention have new
v2 identifiers; older calculation artifacts retain their original meaning.

## Generated pilot closes and mixed-book reports

The explicitly configured generated-close operation uses the existing job
directory, schedules, leases and replacement fences (D169). It retains an exact
anchor, selected books and root curves, synthetic source, seed, native clearing
tick bounds and versioned calculation policies. The worker preflights whole
selected books before writing marks. Its dedicated service runtime cannot import
observations outside the validated publication operation.

The retained portfolio adapter loads futures execution-P&L holdings and swap-PV
holdings, preserves their separate measures and shares immutable quote scenarios.
External quantities scale shared unit valuations. Exact rational summaries retain
base/up/down cash and derivatives without implicit rounding; rate inputs stay
fixed during commodity quote shocks. The earlier decimal output policy is
unchanged. Supplemental swap model bundles are rejected by this operation.

Generated marks and immutable reports have separate commits. A replacement reuses
published inputs and reports; a close without its report remains an incomplete
occurrence. Saved report relationships use exact versioned foreign keys for trades,
bindings, market factors, units and discount inputs. Reading a report requires
current authority and respects the explicitly selected historical view. Stored
closes are discoverable in later sessions with their original variable and frozen
pins. These capabilities do not implement settlement, variation margin, complete
daily economic P&L or historical VaR, and the managed benchmark does not qualify
their database or end-to-end throughput. Hosted activation and installation data
remain separate release operations.

## Audited interval series

Phase A of the [PPA design](ppa-design.md) (§5, §10; proposal P40) is implemented as
an audited store of values per UTC interval (D173). Shaped interval curves
([phase B](#interval-prices-curves-and-block-shaping)) read additive and
multiplicative shape series. Phase C now consumes forecast and meter series
through exact asset/source bindings for quantity preparation and valuation.
Settlement acceptance and payment recording remain unimplemented.

**Definition.** A series pins a kind, one exact specification in a sealed reference
revision, a clock and a resolution of 5, 15, 30 or 60 minutes
([migration 0067](../db/migrations/0067_interval_series.sql); the contract is
described in [db/README.md](../db/README.md#audited-interval-series)). The kinds are
`additive_price_shape` (a quote specification), `multiplicative_price_shape` (a
dimensionless value specification), `capacity_factor_forecast` (a dimensionless
value specification: output MW per MW of capacity) and `metered_energy` (a quantity
specification of the energy dimension). Codes are unique within the catalog. A
series has no owner binding: the curve for shapes and the asset for volumes arrive
with their consumers in phases B and C.

**Revisions.** Each revision is an immutable delta that stores only the intervals it
sets or withdraws, where a `null` value withdraws. It records its actor, a reason of
1 to 500 characters (padding counts, not blank), its request identity and a
knowledge time certified at commit on the shared knowledge gate. A read at an
explicit cutoff takes each interval from the latest revision known then; a
withdrawn interval has no row. A write names the revision it builds on and fails
with `interval_series_revision_conflict` if another was saved first. Retrying a
request identity returns its original receipt; the same identity with a different
command fails with `interval_series_conflict`. A revision holds at most 200,000
intervals; larger imports are several revisions.

**Grid and values.** `IntervalSeriesGrid.Expand`
(`src/OpenEtrm.MarketData/Power/IntervalSeries.cs`) expands each imported segment
onto the cell grid of the series' pinned clock, using the `PowerHours.IsCell` rule
that `PowerHours.Compile` also uses. A start that is not exactly one clock cell, a
start outside 2000-01-01Z to 2100-01-01Z, or an overlap is a structured error;
nothing is aligned or shifted. Repeated DST hours are separate intervals. Storage
rechecks that every interval has the series' duration and refuses any interval that
overlaps a stored one at a different start, withdrawn or not, so a stored interval
changes only at its exact start. Values are canonical exact decimals of at most 18
fractional digits, within the series' value specification bounds where it has one.
The checks of the request alone (lengths, durations, order, decimals and bounds) run
before the shared knowledge gate lock; the replay, head and stored-overlap checks and
the writes run under it. The stored-overlap check probes two index ranges per new
interval, one on each side of its start, so it never visits the revisions stored at
that start.

**Reads.** A values read returns up to 35,136 intervals (366 days of quarter-hour
intervals) and the change log up to 100,000 rows, at a cutoff no later than now. A
revision whose knowledge time equals the cutoff is included. Storage bounds the
window's duration to 35,136 intervals and returns the whole intervals inside it. It
refuses with `interval_series_grid` a From or To strictly inside a stored interval of
any revision, a withdrawn one or one saved after the cutoff included, so no interval
is silently dropped at either end; a From or To in a gap with no stored interval is
accepted. Reads never load the pinned clock, so they stay available after a tzdata
update, and a whole local day across a half-hour clock change is a valid window.
The change log gives each change's previous value, new value, actor, reason and
knowledge time, and a summary per revision. The values read visits every stored
revision of each interval in its window, so its cost grows with the number of
revisions per interval (measured below).

**HTTP and permissions.** `src/OpenEtrm.Api/IntervalSeriesStore.cs` and `Program.cs`
serve `GET /api/interval-series` (the catalog, choices and a fresh `knownAt` from
the database's clock, the clock reads compare their cutoff with),
`POST /api/interval-series/define`, `revise`, `values` and `changes`. Reads need
`ReadMarketData`, definitions `WriteMarketDefinitions` and revisions
`ImportObservations`, and each also needs read access to the reference catalog the
series pins; a read rechecks that access after certifying its cutoff. Every route
refuses a historical session with `interval_series_historical`, and a restrictive
row-level policy hides all five tables from a runtime session in a historical view:
operations work on current data, and history is read by sending an explicit
`knownAt` rather than by switching the session. Each read's retained temporal context
belongs to its cutoff alone, dated by the cutoff's UTC day, since series are not
effective-dated. Instants are UTC with `Z` or `+00:00` and 0 or 1 to 6 fractional
digits; reads render `+00:00`. Every request member is required: a missing, unknown or
unreadable member is refused `400` with `request_format`, and nothing is defaulted.
Only `revise` accepts bodies up to 8 MiB; every other route keeps 32 KiB. A body over
its route's limit, with or without a declared length, is refused `413` with
`request_too_large`, whose message names that limit. A save whose outcome is unknown answers `503` with
`interval_series_outcome_unknown`; repeating the same request identity recovers the
receipt.

**Screen.** Market data › Interval series (`web/src/interval-series-view.ts`)
defines series and shows values and the change log at a chosen Known at. An import
reads a CSV file with the header `start,value`, UTC starts ending in `Z` and a value
on every row; an import never withdraws an interval. An editor chooses one interval
by clicking its row of the values, or by moving to it with the Up and Down keys and
pressing Enter or Space (the rows share one tab stop). An action bar shows its start
and value and offers Correct and Withdraw, each requiring a reason. Choosing another
interval closes a change begun on the last; every read of the values (Show, Reload
or after a save) and a change of series or time zone clears the choice. The values
have no row buttons, and the per-interval columns of the values and change-log
tables (Start, End, the values and Known from) have no column filter, which would
list one choice per interval; the search box still covers them. Any structured
refusal from these routes releases the form, since nothing was saved; only an
unknown outcome (`interval_series_outcome_unknown`, a reply lost or timed out in
transport, or an answer without a code) keeps the request outstanding for an exact
retry. Presentation only: grid, values and authority are checked by the backend. In
Chrome 156 on the benchmark machine below, in three runs of the browser check, the
largest window, 366 days of quarter-hour values with its 35,136-row change log, took
2.73 to 2.74 s from Show until both tables were painted, about 0.37 s of it before
the change log arrived. With it shown, choosing its last interval and starting a
Correct took 0.20 s, and opening Profile, which disables and enables every control
on the page, 0.65 to 0.67 s. The renderer's JavaScript heap held 43 to 45 MiB and
the page about 923,000 DOM nodes.

**Verification.**

```sh
dotnet run --project tests/OpenEtrm.MarketData.Checks -- --interval-series
python3 tools/run_preview.py --pg-bin /path/to/postgresql/bin --dotnet /path/to/dotnet \
  --interval-series-check --browser-check --browser /path/to/browser
```

The managed checks cover the grid on synthetic clocks, including repeated and skipped
hours, half-hour offsets and a half-hour clock change.
`tools/check_interval_series_storage.py` runs 20 storage checks,
`tools/check_interval_series_http.py` 12 HTTP checks and
`tests/browser/interval-series.mjs` 38 browser checks. `tools/check_all.py` runs all
of them: the managed checks with the other managed suites, and the preview command
above, browser checks included.

### Twenty-year qualification

```sh
python3 tools/run_preview.py --pg-bin /path/to/postgresql/bin --dotnet /path/to/dotnet \
  --interval-series-benchmark
```

`tools/benchmark_interval_series.py` runs in the launcher's newly created database.
The launcher prints its JSON report among its own log lines, as the block that starts
with a line holding only `{` and ends with one holding only `}`, and exits nonzero if
a step fails. An editor session drives the same authorized routes as the screen. Its
import bodies (about 1.2 MB each) exceed the 32 KiB limit of the other routes and stay
under the 8 MiB limit of `revise`. Each workload defines one series
(`capacity_factor_forecast`, value specification `test_zero_rate`, clock
`synthetic_eastern`), so there is one unique contract per workload and no
scenarios: no valuation or shock is evaluated. The evaluated work is the intervals
stored, read and logged below. The workloads `hourly_20y` and `quarter_hour_20y`
each:

1. import 2027-01-01T05:00Z to 2047-01-01T05:00Z with values cycling `0.1` to
   `0.9`: `hourly_20y` as one revision of 175,320 intervals, `quarter_hour_20y` as
   four five-year revisions of 175,296, 175,392, 175,296 and 175,296 intervals
   (701,280 in all);
2. read one 366-day window from 2036-07-01T05:00Z at a cutoff after the import
   (8,784 and 35,136 intervals, the second the largest window allowed);
3. append a correction of 10,000 intervals from the start of that window;
4. re-read the window at the earlier cutoff and require the same rows;
5. read the change log for 31 days from the same start.

The workload `hourly_rewrites` imports the same hourly span ten times, each a full
rewrite of 175,320 intervals that shifts every value along the cycle, so each interval
ends with ten stored revisions (1,753,200 stored intervals); it then reads the same
366-day window, every row from the tenth rewrite. The workloads run in this order in
one API process.

The benchmark stops with the failing workload and step on any refusal, timeout or
wrong count. It requires the declared interval counts to match the date spans, each
receipt to match its revision, every read to return exactly the window's interval
count with the expected values and revisions, and the change log to hold each
interval's import and correction rows. `requestBytes` and `reviseSeconds` list the
import requests, one per revision, as the client sent and timed them.
`maxReviseSeconds` is the slowest revision request of the workload, the correction
included, to be read against `requestTimeoutSeconds`: this client and the browser
transport (`web/src/app.ts`) both abandon a request after 20 s, so a slower request
fails the run instead of being reported. `revisionsPerInterval` is the number of
stored revisions of every interval the rewrite workload's read visits. Read times
include the client's decoding of the response. `tableBytes` and `indexBytes` are
the growth, over the whole workload, of the five interval series tables.
`apiResidentBytesAfter` is the resident memory of the launcher-owned API process
sampled with `ps` after the workload, not a peak; since the workloads share one
process, each figure follows the workloads before it. `cpu` is the architecture and
logical processor count.

Report (the API, migration, screen and benchmark are those of revision `9280f2a`; the
commit that records this report changes only documentation):

```json
{
  "environment": {
    "postgres": "16.14",
    "dotnet": "10.0.402",
    "cpu": "arm64, 14 logical processors",
    "memoryBytes": 51539607552,
    "os": "macOS-26.6.2-arm64-arm-64bit-Mach-O",
    "topology": "One machine: client, API (the launcher's Debug build) and PostgreSQL; loopback HTTP and a Unix-socket database."
  },
  "workloads": [
    {
      "name": "hourly_20y",
      "clock": "synthetic_eastern",
      "intervalMinutes": 60,
      "intervals": 175320,
      "revisionIntervals": [175320],
      "requestBytes": [1227470],
      "reviseSeconds": [1.2],
      "read366DaysIntervals": 8784,
      "read366DaysSeconds": 0.044,
      "correction10000Seconds": 0.073,
      "changes31DaysRows": 1488,
      "changes31DaysSeconds": 0.022,
      "maxReviseSeconds": 1.2,
      "requestTimeoutSeconds": 20,
      "tableBytes": 17309696,
      "indexBytes": 26107904,
      "apiResidentBytesAfter": 299761664
    },
    {
      "name": "quarter_hour_20y",
      "clock": "synthetic_eastern",
      "intervalMinutes": 15,
      "intervals": 701280,
      "revisionIntervals": [175296, 175392, 175296, 175296],
      "requestBytes": [1227308, 1227980, 1227308, 1227308],
      "reviseSeconds": [1.267, 1.337, 1.122, 1.145],
      "read366DaysIntervals": 35136,
      "read366DaysSeconds": 0.103,
      "correction10000Seconds": 0.066,
      "changes31DaysRows": 5952,
      "changes31DaysSeconds": 0.049,
      "maxReviseSeconds": 1.337,
      "requestTimeoutSeconds": 20,
      "tableBytes": 66232320,
      "indexBytes": 97943552,
      "apiResidentBytesAfter": 584269824
    },
    {
      "name": "hourly_rewrites",
      "clock": "synthetic_eastern",
      "intervalMinutes": 60,
      "intervals": 1753200,
      "revisionIntervals": [175320, 175320, 175320, 175320, 175320, 175320, 175320, 175320, 175320, 175320],
      "requestBytes": [1227475, 1227475, 1227475, 1227475, 1227475, 1227475, 1227475, 1227475, 1227475, 1227475],
      "reviseSeconds": [1.294, 1.366, 1.301, 1.501, 1.352, 1.347, 1.362, 1.612, 1.588, 1.503],
      "revisionsPerInterval": 10,
      "read366DaysIntervals": 8784,
      "read366DaysSeconds": 0.052,
      "maxReviseSeconds": 1.612,
      "requestTimeoutSeconds": 20,
      "tableBytes": 163250176,
      "indexBytes": 388669440,
      "apiResidentBytesAfter": 970932224
    }
  ]
}
```

(The printed report lists the arrays one element per line; the values are unchanged.)

Three runs of revision `9280f2a` on the same machine, the one above included, gave
import revisions of 1.20 to 1.23 s (hourly) and 1.12 to 1.55 s (quarter-hour, 4.9 to
5.6 s for all four), reads of 0.044 to 0.045 s and 0.103 to 0.108 s, corrections of
0.066 to 0.076 s and change logs of 0.022 to 0.025 s and 0.049 to 0.051 s. The ten
rewrites took 1.29 to 1.69 s each, the first 1.29 to 1.31 s and the tenth 1.50 to
1.67 s, and the 366-day read after them 0.052 to 0.056 s, against 0.044 to 0.045 s
for the same window with one revision per interval. The slowest revision request in
any run took 1.69 s, against the 20 s timeout. Table growth was identical in every
run. Quarter-hour index growth was 97,943,552 bytes in one run and 175,013,888 bytes
in two; rewrite index growth was 388,669,440 bytes in one and 384,425,984 bytes in
two. Series identifiers are random. In four runs of an earlier version that recorded
them, the larger quarter-hour growth occurred exactly when the quarter-hour series'
identifier sorted before the hourly series', so that its keys entered the middle of
the indexes instead of appending after the last key. The API process held 287 to
300 MB after the hourly workload, 584 to 643 MB after the quarter-hour workload, which
follows it in the same process, and 963 to 983 MB after the rewrites.

What this qualifies: one editor session importing and reading a 20-year hourly and
quarter-hour series through the authorized HTTP path, and rewriting the hourly series
in full ten times, on one machine with a Debug build of the API and loopback HTTP.
Stored revision depth is one revision per interval in `hourly_20y` and
`quarter_hour_20y`, two for their 10,000 corrected intervals, and ten in
`hourly_rewrites`; deeper revision histories are not measured. The benchmark generates no other load, but the host was
not otherwise isolated. It does not qualify concurrent clients, a hosted network, the
API's Release build, the memory of the database process or the API's peak memory.
The browser's cost to render the largest window is measured by the browser check
(Screen, above), not by this benchmark. The interval series tables were not
explicitly analyzed before the reads, so the reads used whatever planner statistics
existed at the time.

### Durable PPA bookings and bounded HTTP base previews

Slice 4 implements migration 0092, exact typed term storage, immutable binding
revisions and authorized catalog, validation, booking, amendment, termination,
status, editor, binding-page and base-preview operations. Concurrent identical
operation IDs produce one durable result; conflicting reuse refuses. Forward
amendment and termination preserve historical bindings and original economics.
Migration 0384 (D439) lets an amended segment end later than the retained coverage,
from a boundary inside it or appended at its end; an earlier end stays a termination.
The binding-page operation returns stored bindings, not valued schedule rows.

Accepted R3 admission checks the complete requested PPA position set before any
valuation. Incompatible definition/reference pins refuse the whole operation;
explicit compatible subsets remain labeled as subsets. Retained obligations and
certificate holdings survive ended delivery. Current reference authorization
precedes pin diagnostics and is rechecked before disclosure. Separately authorized
PPA frame discovery does not add PPA-only bundles to ordinary workspace inventory.
The Blotter lists PPA bookings. One booked under other definition or reference
versions than the selected close is listed as not valued with its booked facts, and
whole-book consumers refuse it (D246). Eight Blotter checks in the PPA portfolio
check read both, and a Blotter read without access to its reference catalog is refused.
A PPA whose delivery the selected market data cannot price is listed as not valued with
`unpriced_delivery`, and the rest of the read is priced as without it (D252); the PPA
UI check reads a book the PPA engine itself refuses at that close.

Verification passes 44 durable-storage checks, 12 temporal-storage checks, three
whole-book consumer guards, 18 basic HTTP checks, 43 independent economic HTTP
checks and 18 R3 checks covering all ten accepted cases. Advertised compositions
have exact compiler/book/editor/stored-valuation round trips. Independent probes
cover authority expiry and revocation, full payment-calendar coverage, exact
response/work boundaries and original-price replay over selected delivery coverage.
The managed suite retains 493 checks and all 122 independent Fraction/ZoneInfo
oracle comparisons; prior source, swap, draft and pilot-close regressions pass.

Complete HTTP base previews were measured with one instrument, one binding, five
sides and one scenario per workload. Each request performed one unit valuation,
five side calculations and two series validations/selections. A separate two-binding
80+20 MW check produced exact 2,500 with one unit valuation and one reused result.

| Workload | Native intervals / evaluated side rows | Full HTTP seconds | Allocated bytes through result construction | Sampled peak resident bytes |
| --- | --- | --- | --- | --- |
| 20-year hourly | 175,320 / 876,600 | 9.007 | 6,614,174,904 | 3,165,044,736 |
| 10-year quarter-hour | 350,688 / 1,753,440 | 19.005 | 12,895,192,872 | 4,510,285,824 |

Both measured requests met the existing 20-second target. Each is one warm-service
sample with fresh request-owned preparation, not a latency guarantee. The hourly
case uses Eastern weekday 07–23 and 720 unique market contracts; the quarter-hour
case uses Central weekday 06–22 and 360 contracts, with an explicitly compatible
ERCOT 15-minute source. Exact independent totals are 80,803,200 and 40,408,960.
The environment is macOS 26.6.2 Arm64, 14 logical processors, 48 GiB RAM, .NET SDK
10.0.402, Debug API and stock PostgreSQL 16.14 on the same machine over loopback.

Full HTTP time includes authorization, reads, preparation, valuation, serialization,
transfer and JSON parsing. Admission/definition reads took 0.206/0.217 seconds;
remaining reads/preparation took 6.510/13.285 seconds; valuation/result construction
took 2.273/5.484 seconds. Allocation deltas are process-wide cumulative traffic
through result construction, excluding serialization. RSS was sampled every 100 ms
(84/176 samples, maximum gaps 0.125/0.128 seconds); these maxima include process
history and are not OS high-water marks. The platform returned no usable .NET peak
working-set measurement. Neither wire byte counts nor repeated latency percentiles
were measured.

D198 bounds requests independently of the timings: 32 KiB bodies, 8 memberships,
100 assets, 256 bindings, 360 hourly or 120 quarter-hour months, two million
evaluated rows, four million preparation contributions, 35,136 returned native rows
over at most twelve detail months and 8 MiB UTF-8 responses. Capacity preparation
uses a conservative day-count bound. The 20-second cancellation deadline is not
hard CPU preemption; managed work checks cancellation at phase boundaries.
Unproven standalone TOU versions and scopes with no retained bindings refuse
explicitly. Whole-month capacity pricing remains required. No secondary
optimization is implemented; later slices are described in their own sections.

Independent adversarial review resolved reproduced correctness findings. The
enlarged long-workload fixture's ordinary navigation failure was subsequently
reproduced and fixed in a separately bounded follow-up. The curve-classification
query used nested joins that repeatedly scanned exact-revision contracts and
interval metadata, repeating volatile RLS visibility checks. Its five-second
Npgsql command timeout canceled the query; a database-owner timing concealed the
runtime authorization cost. The query now materializes those two exact-revision
sources once under the same runtime RLS context before its unchanged left joins,
membership validation and interval-curve exclusion. No timeout, policy, schema,
inventory semantics or financial calculation changed.

On fresh owned fixtures, baseline navigation changed from 0.084 to 0.058 seconds;
enlarged navigation changed from HTTP 500 after 5.039 seconds to 0.175 seconds.
The enlarged selected bundle contains 1,372 memberships, 1,342 contracts and 97
interval metadata rows. Runtime EXPLAIN ANALYZE confirms one scan of each
materialized source; the fixed classification query took 168.552 ms. A failing
HTTP regression preceded the fix. The baseline and enlarged checks compare the
complete authorized directory and retained contexts, including hidden-member
refusal, revoked scopes, restored access and PPA frame exclusion. Independent
adversarial probes reproduce those outcomes. These are local synthetic samples,
not concurrent-load qualification. The follow-up also reruns all 43 independent PPA
HTTP economic cases, all 18 R3 checks and exact reuse checks. Complete hourly and
quarter-hour previews take 9.435/19.186 seconds, both below 20 seconds, with
6,604,508,952/12,914,644,984 bytes allocated through construction and
3,094,724,608/4,429,676,544 bytes sampled peak RSS under the same measurement limits.

### Not done and limits

- Interval curves and PPA quantities consume series through their exact sealed
  curve/source/asset bindings. The series itself remains an independent reusable
  definition; visibility follows catalog/reference and applicable restrictive
  policies. There is no settlement acceptance consumer.
- No historical session mode. Series pages and routes refuse a session in a
  historical view, and storage shows such a session no series rows; history is
  available only through an explicit `knownAt`.
- No agent tool entry point yet. The operations exist only as the authorized HTTP
  operations that the screen also uses.
- A write checks stored overlaps and inserts while holding the transaction lock of
  the shared knowledge gate, which every temporal read and certified write also
  takes, so those operations wait for it; only the checks of the request alone run
  before it. Revisions of 175,296 to 175,392 intervals, including full rewrites over
  up to nine stored revisions per interval, took 1.12 to 1.69 s end to end in the
  measurements above (one session, Debug build, loopback), which bounds that wait for
  revisions of that size; a 200,000-interval revision was not measured. The
  200,000-interval cap exists because an earlier trial of a single 701,280-interval
  append exceeded the 5 s command timeout while holding that lock.
- A revision of 200,000 long decimals can exceed the 8 MiB body limit and is then
  refused `413` with `request_too_large`: that happens above roughly 38 characters
  per value, while the benchmark's values have 3.
- A revision expands onto the pinned clock, and an IANA-zone clock is used only
  while the installed tzdb release equals the one its clock rule declares (D127).
  After a tzdata update, every revision of an existing series on an IANA-zone clock
  is refused with `clock_tzdb`, and the series cannot be re-pinned to a successor
  reference revision: open decision O27. Reads never load the clock and stay
  available; the HTTP check reads values and the change log of a series whose clock
  declares another release, and only its revision is refused. Fixed-offset clocks are
  unaffected.
- Those measurements preceded D435. Values and change-log reads now construct
  runtime contexts without saved context rows or a lifetime context quota. The
  publication journals and explicit inclusive cutoff remain authoritative.
- Reads are bounded and not paged: windows over 35,136 intervals or change logs over
  100,000 rows are refused, not truncated. A values read's cost grows with the
  revisions stored per interval, which nothing bounds.
- The screen renders a whole window at once and is not paged. While the largest
  window was shown in the three runs above, the browser's renderer process peaked at
  2,042 to 2,050 MiB resident (sampled with `ps` during the check, not by it), against
  a JavaScript heap of about 45 MiB.

## Interval prices, curves and block shaping

Phase B of the [PPA design](ppa-design.md) (§6, §9 oracles 1–4, §10; proposal P40) is
implemented as reusable interval-price behaviour in `src/OpenEtrm.MarketData/Power`,
authorized reads and a Market data screen (D174). Phase C now consumes these
prices for reusable PPA sides, durable bookings, base valuation and existing-close
risk. Settlement remains Phase D work. The
storage contract is in [db/README.md](../db/README.md#interval-curves)
([migration 0070](../db/migrations/0070_interval_curves.sql)).

**Interval contracts and marked curves.** `market_data.contract_intervals` gives a
forward its exact UTC interval and the labels its clock gives it: operating date,
hour beginning, minute and occurrence (2 only for the second pass through a repeated
local hour). An interval contract delivers from its operating date to the next day
and expires at its interval end, and a curve's constituents are all interval or all
date-only. `IntervalContracts.Validate` requires every constituent to be one distinct
cell of `PowerHours.Compile`'s grid for its curve's delivery profile, labelled as
that compiler labels it. A directly marked interval price is an ordinary observation
of the contract's series, built by `CurveModel` like any mark; because the contract
expires at its interval end, the mark of an ended interval is never built.

**Blocks and shaping.** `curve_blocks` makes a direct, date-only curve a block curve:
all hours, or the peak or off-peak hours of one published TOU product version
(`IntervalBlocks`; holidays are off-peak). A shaped curve names one all-hours block
or the peak and off-peak blocks of one TOU version, a method (`additive` or
`multiplicative`) and one phase A shape series. Its blocks share one `DeliveryGrid`:
the clock, interval length and holiday calendar of their delivery profile.
`BlockShaping.Prepare` selects every block constituent the window touches, compiles
its whole delivery period, requires the blocks to cover every interval in the window
exactly once (`interval_block_partition`) and every block interval to have a shape
value with its exact boundaries (`interval_shape_coverage`; a withdrawn shape
interval is a gap). `BlockShaping.Evaluate` then calibrates each block exactly under
`duration_weighted_block_mean_v1` and `block_shape_v1`: additive
`Pᵢ = M + oᵢ − Σ(dⱼ·oⱼ)/Σdⱼ`, multiplicative `Pᵢ = M·fᵢ·Σdⱼ/Σ(dⱼ·fⱼ)`, so each block's
duration-weighted mean equals its mark, and a non-positive weighted factor mean is
`interval_shape`. Prepared inputs are evaluated per market scenario: with a base
build of the same definition, a block whose mark, mark lineage and shape values and
revisions are unchanged is reused, so a block-mark shock recalibrates only its block.
Each price keeps its block mark's observations and the revision that last set its
shape interval at the cutoff. Prices stay exact fractions; the API adds a six-place,
ties-to-even display string (`half_even_6dp_display_v1`).

**Actual and projected resolution.** `curve_actual_rules` gives a curve that has a
collected-price source ([0063](../db/migrations/0063_power_curve_settlement_sources.sql))
the instant each interval's actual is due: its start or end plus an offset of up to
seven days (`interval_actual_due_v1`). `IntervalPricing.Resolve` is bitemporal: an
interval that has ended at the valuation instant takes an actual known by the
cutoff, while one still live then takes only an actual already known at the
valuation instant (a day-ahead fixing), so no later publication prices it in
hindsight. Otherwise an interval whose actual is due is refused
(`interval_actual_missing`), an ended one is `Unresolved` with no price, and a live
one takes its pinned mark. Actuals come from the existing collected-price reader at
the cutoff and must be in the curve's exact price unit; one known after the cutoff
is refused. `IntervalPricing.Aggregate` returns duration-weighted means
(`duration_weighted_price_mean_v1`) per whole local hour, the repeated hour twice, or
per whole operating day; a window that cuts one is refused (`interval_aggregate`).
Each keeps its native intervals and has no mean while one is unresolved. Cash with varying quantities stays Σ(MWh × price) in
`PowerSettlement`.

**Reads.** `POST /api/interval-curves/catalog` lists the marked and shaped curves of
the selected frame, with the database clock as `knownAt`; `POST
/api/interval-curves/values` returns the points of a window of at most 35,136
intervals whose ends are grid boundaries of the curve's clock and whose every
interval is one of the curve's (`interval_curve_coverage`). Marks come from the
frame's pins. Like a close, a frame selects only the interval contracts live at its
valuation instant; an ended interval comes from the curve definition and has no mark,
so a plain marked read refuses a window that includes one (`interval_delivered`) and
`resolve` prices it from its actual. A shaped curve's shape and a resolved curve's actuals are read as known
at an explicit `knownAt`: a frame's cutoff is its valuation instant, earlier than
any shape revision or collection certified since, so the knowledge time is a request
input that a plain marked read refuses (`interval_curve_cutoff`). `resolve` uses the
frame's valuation instant, and `aggregate` (`hour` or `day`) requires it. Both routes
need ReadMarketData, authenticate before reading the snapshot and refuse a historical
session (`interval_curve_historical`), because TOU products and shape series are
current definitions. Every request member is required, `null` where it does not
apply, and unknown members are refused (`request_format`), as for interval series.
The catalog lists a curve whose definition cannot be resolved, such as a block
period its holiday calendar does not cover, as `unavailable` with its reason; it
neither drops it nor fails the other curves. A shaped or resolved read also returns
the knowledge contexts its shape or actual reads used. Points carry their labelled `interval`, an exact `price` with its
display string, and their lineage: observations, block and shape revision, or state,
due time and the actual's provider revision and knowledge time.

**Screen.** Market data › Interval curves reads the market date chosen in the header.
It offers a curve, a From and To in the profile's time zone, Known at (pre-filled with
the catalog's database time and needed only for a shaped or resolved read), Resolve
for curves with a due rule, and an hour or day aggregate. A chart (the shared chart,
without point symbols and sampled for display) and a table show each native
interval, the repeated hour with its UTC offset. Choosing a row or an aggregate states
where its price came from, without internal identifiers. An unavailable curve is
listed with its reason and cannot be read.

### Shared price resolution and balance blocks

Phase C slice 1 (D194) adds `PreparedCurve` and `IntervalPriceResolver`. Each
request prepares exact sources, shape revisions, actuals, coverage, valuation and
knowledge inputs once, partitioned by operating month. Resolvers retain those same
immutable inputs per scenario. Unaffected months reuse their base arrays; a changed
month reuses unchanged block calibrations. New requests cannot borrow a prior
request's cache, even when their curve codes match. `ExactQuantity.Times(ExactUnitPrice)`
produces exact money with the quote multiplier applied once.

[Migration 0090](../db/migrations/0090_interval_price_sources.sql) adds shaped actual
rules, explicit period/balance membership and opt-in `freeze_final_settlement_v1`.
The collected-source predicate is shared without changing its accepted inputs.
Sealed balance definitions retain exact quote, commodity, location, profile, product
membership and operating-day coverage. A selected live balance calibrates its own
complete period; actuals replace individual cells unchanged. Overlapping selected
live anchors for the same product interval and missing coverage are refused.

An expired opted-in block requires the exact selected final contract settlement;
there is no last-mark fallback. Its source, final role/state, expiry condition,
market cutoff and certified publication knowledge must qualify. A live cell cannot
use a final learned after valuation, even at a later research cutoff. Derived cells
are `Modeled`, labelled `final_settlement_anchor` and `frozen_anchor_only`, explicitly
reporting missing live market-risk coverage. A raw shaped read refuses frozen
anchors so it cannot omit these labels. Ended cells before the actual deadline
remain `Unresolved` with an optional estimate; due missing actuals are refused.

`POST /api/period-curves/values` consumes whole date-only periods of single-index
curves under the same authorized read operation. Live marks are `Projected`;
qualified due index fixings are `PublishedFixing` through the existing swap
eligibility helper. Missing due fixings and expired marks without a qualified
fixing fail. The managed period consumer also supports explicit empty fixing
schedules; the HTTP factory currently requires a single-index settlement target.
The interval screen shows resolved shaped states, estimates, anchors and missing
live coverage; optional exact quote shocks use the shared scenario engine.

Verification includes 385 managed check groups, 208 web tests, 84 interval storage
checks, 51 HTTP checks and 22 Chrome checks, plus the unchanged 23-check collected
source suite. A separate Python `Fraction`/`ZoneInfo` oracle matches 8,528 exact
HTTP cells across ten additive, multiplicative, frozen and base/up/down comparisons.
The 20-year hourly reuse workload covers 240 months, 480 unique block contracts and
24 factor pairs: each shock recalibrates one block and reuses 239 whole months.
This is a curve-consumer measurement, excluding database, API, authorization, trades
and portfolios; it does not qualify production throughput.

### Asset quantities and exact contract factors

Phase C slice 2 (D195) implements the quantity foundation, using migration
[0091](../db/migrations/0091_ppa_reference.sql). Generation assets, effective
capacity/accreditation versions, volume sources and location/attribute assignments
are sealed market definitions with exact reference foreign keys and current
authorization checks. There is no runtime definition-write API. Reads retain one
selected definition/reference bundle; they do not choose a policy for future
bindings across revisions.

`AssetVolumes` computes whole-asset MWh from capacity-factor forecasts and native
interval duration, applying only explicitly selected forecast adjustments. Meters
are already MWh. Requested generated/delivered stage conversion applies exactly
once. Sources pin their series, clock, grid, stages and `meter_due_v1` elapsed-minute
deadline. Delivered readings and corrections follow the certified knowledge cutoff;
live intervals always use forecasts. Before a missing meter's deadline, only explicit
`estimate_until_actual_v1` permits an estimate. At deadline equality and afterwards,
both pending policies refuse missing meters. Price deadlines remain independent.

`CapacityNormalization` sums every declared asset's energy at the requested stage,
then divides by the sum of those same assets' MW capacity bases in force. Explicit
zero energy retains its capacity denominator; missing or duplicate contributions
fail. Each asset retains its own normalized contribution, source revision and
capacity version. Daily accreditation uses summed accredited MW over summed basis
MW, requiring explicit accreditation for every asset. External contract MW scales
the result once. `ContractProfileQuantity` instead compiles per-contract-MW energy
on all-hours or exact published peak/off-peak profiles without asset normalization.

`anniversary_step_v1` uses an explicit non-February-29 base. Escalation `(1+r)^t`
and degradation `(1-r)^t` use bounded exact fractions, including twenty-year
powers that exceed eighteen decimal places. `LocationValuation` requires one exact
assignment across each consumed interval or operating day, retaining its declared
additive adjustment and price unit. It refuses gaps, overlaps and subdivisions.

Authorized current-session `POST /api/ppa/quantities`, `/api/ppa/capacity` and
`/api/ppa/profile` consume these definitions and return exact rational quantities
with version/source lineage. The interval read window is at most 365 elapsed days,
at 15 or 60 minutes; an asset set contains 1–100 distinct assets. These operations
provide quantity previews, not schedule amounts or instrument valuations.

Independent managed acceptance adds 26 behavior groups covering the same-asset
numerator/denominator, zero versus missing contributions, capacity-version changes,
exact compounding, DST, deadline equality and later-known corrections. Adversarial
regressions cover exact identities, immutable prepared rows, certified revision
ordering and multi-year holiday calendars. All 411 managed PASS groups and 208 web
tests pass, including the preserved slice 1 checks. Another 76 native PostgreSQL
storage checks and 32 HTTP checks exercise seals, authority, certified reads and
endpoint contracts. The slice 1 interval/storage/browser/oracle and collected-source
suites also pass against migration 0091.

### Managed covered side valuation

The managed consumer adds physical energy, fixed and indexed payments, certificate
holdings and whole-month capacity agreements. Each side generates a schedule and
values exact quantity/price components through the shared resolver; `SidedInstrument`
applies membership signs. The shared portfolio then applies binding MW once.
Physical, virtual, indexed and basis compositions have explicit role and quantity
validation. Price multipliers precede adders; anniversary and stepped strikes retain
their original dates across coverage boundaries.

Bindings retain the full instrument term and select native half-open delivery
coverage. Payment dates come from original complete operating months. Earlier
coverage retains outstanding amounts and current marks for its original certificate
vintages, including annual vintages. Capacity sums daily accredited-MW/basis ratios
into one MW-day period row with asset/location contributions. It requires complete
operating months and one price assignment covering each component's whole month.

`ValueExcludingOverdue` includes future dated PV and current holding value. Known
and estimated overdue cash remain separately visible, without PV, and make
`CompletePv` unavailable even when their net balance is zero. Historical physical
value is separate. Commodity risk preserves these base companion measures and
reports their contributing bindings. Holdings remain exposed to their exact vintage
marks. Input and scope receipts retain source/policy pins, native coverage, scenario
and resolved factors even when no row detail is requested.

Preparation requires an explicit coverage map for every selected instrument. Its
union selects native quantity cells before meter admission; uncovered history does
not create a meter or price requirement. Complete declared price blocks still
calibrate using their full shape. Valuation outside prepared coverage is refused.
An explicit profile mask may select no delivery cells and has a zero result.

One request owns its prepared quantities, raw prices and covered unit calculations.
Raw source/month work is shared; normalization remains instrument-specific and is
not counted as normalized-row reuse. A complete side value is evaluated within its instrument and sibling context. Unit
cache admission compares resolved factors as well as immutable input/coverage
identity; commodity scenarios reject a changed factor context. The managed consumer
admits at most two million evaluated rows per scenario session and 35,136 detailed
rows per unit request before row valuation. Selected-coverage quantity/input preparation
remains eager; native grid compilation may still visit unselected months.
D198 adds HTTP work and response limits; D200 adds durable admission limits.
These bound admitted work, not every preparation allocation or completion time.

Checkpoint B correctness verification passes 474 managed PASS groups (490 internal
runner checks), including 45 independent acceptance groups and 14 preparation
groups. A separately implemented Python Fraction/ZoneInfo oracle matches all 122
managed outputs across the 12 accepted cases and nine additional example families.
The rates suite passes 76 checks; the API builds with zero warnings/errors. Existing
swap, draft and pilot-close checks retain their financial expectations, and the
slice 1/2 native storage, HTTP, browser and oracle checks remain green. Independent
review reproduced and resolved scaling, factor-context, vintage, coverage-admission,
composition and receipt defects before closure.

Checkpoint B reuse measurements use one 20-year hourly five-side instrument,
175,320 hours, 100 trades at 80 MW, five books, 720 unique market contracts and
49 scenarios. Three fresh-input Release samples per workload ran on an Apple M4
Pro (14 logical processors, 48 GiB), macOS 26.6.2 Arm64 and .NET 10.0.13. Full-term
bindings have one scope, 49 unit calls and 245 side calculations; 50 full-term trades
plus 50 two-segment trades have three scopes, 101 unit calls, 46 unchanged scenario
values reused and 505 side calculations. Both perform 240 raw source/month
computations, resolve 528 curve months and reuse 22,992. Evaluated rows are
42,953,400 and 65,748,490 respectively. Every sample matches independent exact
base/delta/gamma expectations and work counters.

Full-term total samples take 77.695/121.953/109.983 seconds; amended samples take
121.155/114.473/138.711 seconds. Median totals are 109.983/121.155 seconds and
scenario-stage medians 35.701/52.862 seconds. Median cumulative managed allocation
is 84,478,248,384/117,711,909,032 bytes. The complete benchmark process peaks at
1,320,943,616 resident bytes, measured by the OS; that is not a separate workload
peak. Preparation is included, synthetic fixture creation excluded, and there is
no explicit warm-up. Preparation variability and substantial allocation traffic
limit performance conclusions. This completes Checkpoint B. At that checkpoint service work remained deferred; D197 subsequently
accepts R3 policy without implementing its booking or whole-book operations.

The subsequent bounded optimization prepares immutable quantity-series indexes
once per request. Exact series content, captured clock rules and the fixed knowledge
context govern reuse. Consumer headers still validate on every use; complete supplied
cells retain native-grid, duplicate/revision and certification checks before cutoff
selection, including cells outside selected coverage. Meter deadlines remain per
interval. The index caches observations, not normalized quantities or side values.
Standalone quantity calls use fresh owners, and reader withdrawal/authority behavior
is unchanged.

A runtime work-count check first failed with four full-series validations/selections
across two months, two instruments and four sides, then passed with two: one forecast
and one meter per request. Twelve independent preservation groups, all prior managed
checks and the 122-output independent oracle pass. Native PPA, interval/browser,
collected-source, stored-swap, draft and pilot-worker regressions also pass. The full
managed run contains 487 PASS groups (492 runner checks).

For one five-side instrument, one 80 MW binding and base valuation only, three
fresh-process Release samples reduce median 20-year hourly time from 31.984 to
5.126 seconds and cumulative allocation from 23.814 to 5.757 GB. The 10-year native
quarter-hour case falls from 35.802 to 9.072 seconds and from 29.602 to 11.438 GB.
The workloads evaluate 876,600 and 1,753,440 side rows over 720 and 360 unique market
contracts, with one scenario, one unit calculation and five side calculations each.
Whole-series validation and selection pass counts fall from 480/240 to two in both
cases; raw source/month and numerical row work remain unchanged.

Maximum observed process RSS across each control and three instrumented samples is
0.932 to 0.930 GB hourly and 1.969 to 1.791 GB quarter-hour. This includes fixture
construction and report output, whereas elapsed/allocation measurements exclude
them. Allocations are cumulative traffic, not retained memory. Measurements use the
same M4 Pro, 48 GiB, 14-processor, .NET 10.0.13 Release environment described above.
They establish the stated in-process base workloads only, without a service latency
or preparation-memory guarantee. No secondary optimization is implemented.

### Not done and limits

- Synchronous PPA HTTP previews provide base valuation. Read-only existing-close
  book risk has authorized HTTP admission, worker execution and persisted typed
  reports (D200/D201). Legacy generated-close operations still refuse PPA
  positions; generated-close cutover is unimplemented. No operation publishes a
  supported subset as a complete incompatible-book total. Settlement acceptance
  and payment recording remain unimplemented; realised valuation is not payment.
- The measured reuse workload is synthetic in-process arithmetic, not service
  throughput or production qualification. Selected-input preparation is eager; detail limits
  apply before valuation but do not establish a preparation memory bound.
- There is no historical session mode. Knowledge times are explicit per request,
  not pinned in a frame.
- A live interval priced by an actual known at the valuation instant (a day-ahead
  fixing) is evidenced by managed checks only: the collection worker certifies
  actuals at the database clock, after every synthetic frame.
- Live balance and frozen-anchor pricing require explicitly admitted definitions
  and selections. Frozen-only coverage is a limited valuation model, not complete
  remaining-period market-risk coverage. Real publisher final schedules and usage
  rights require separate qualification.
- Block holidays come from the delivery profile's calendar, which must cover each
  block period (`power_calendar`).
- The screen was measured on the synthetic shaped curve's widest span, 1,465 hourly
  intervals, not a multi-year window.



## Nested stress and background risk

The portfolio risk operation accepts up to sixteen signed absolute quote stresses
in parent order. Immutable managed scenarios retain the original snapshot and
derive a distinct identity for each child; removing a child leaves its parent
usable. Up/down risk is measured around that stressed base. Work receipts include
market preparation, shared unit evaluations and book quantity applications.

The header's resolved effective/knowledge context and exact market frame feed
both immediate calculations and queued jobs. Migrations 0073 and 0074 retain authorized
request identities, exact context/book/observation/curve-membership references,
financial choices and the engine fingerprint. The UI supports queueing, truthful
cancellation status, uncertain-submit reconciliation, recent owned jobs and
retained downloads. Inspecting an older job displays its captured dates.

Dedicated read-only workers claim one complete run at a time. They renew leases,
load retained inputs under fresh scoped authority, calculate outside database
transactions and publish behind current authorization and attempt-token checks.
Multiple processes distribute independent jobs; book aggregation stays within
each shared calculation. The optional Swarm worker definition is configuration,
not evidence of a deployed or capacity-qualified cluster. Single-run sharding,
cross-run caching and process-death confirmation for an unacknowledged
cancellation remain unsupported. See [risk engine](risk-engine.md) for contracts,
worker provisioning, limits and the isolated verification entry point.


The `/api/portfolio/risk` operation and its catalog/jobs routes use the common
portfolio materialization and calculation path also consumed by D169 generated
closes. The current eight futures and sixteen swaps can be selected together.
Exact market partitions preserve supplemental definition revisions, observation
uses and curve memberships through migration 0074's foreign keys; current
reference visibility and actor/service authority apply throughout. The earlier
futures routes retain their original numerical and valuation contracts. Recent
portfolio job history selects the portfolio operation convention.

This enforces the existing D95/D145/D148 boundary (D181): instruments implement
`PV()` and a required complete `Declare()`, while the generic risk engine compares
returned values under shared scenarios. `Side.GenerateSchedule()` and `Side.PV()`
are implemented abstract contracts; universal instrument schedule generation
remains proposed. Futures retain their explicit execution-P&L measure. A PV-only
model needs no artificial discount provider; actual side discount inputs remain
mandatory when the side consumes them.

The explicit rational policy supports holding detail as well as book summaries,
including nonterminating PV and sensitivities. The backend returns exact decimal
or fraction strings alongside display values rounded to twelve decimal places,
ties to even. Futures execution P&L and swap PV stay separate measures, and rates
remain fixed under commodity shocks. Unaffected market partitions retain every
requested holding with zero sensitivity. The common engine's existing decimal
policy continues to reject unrepresentable output instead of changing its meaning.

### Guided PPA booking and inspection

The PPA page uses the installed composition and reference catalog, with explicit
parties, book, delivery coverage, contract MW, independent components and payment
conventions. Validation and base valuation precede a reviewed booking. Amendments
preserve the original revision pins and label the replacement-only preview;
termination shows the exact boundary and retained bindings. An uncertain submission
keeps its operation identity and exact body in actor/workspace-scoped browser session
storage for status recovery or identical retry. Browser storage grants no authority.

The PPA blotter pages authorized retained trades separately from other products.
Individual valuation is an explicit subset; complete-book valuation refuses every
incompatible binding under R3. The page displays all four C7 measures, economic
classes, original payment periods and historical bindings. Exact fractional amounts
remain fractional strings. Native inspection pages show selected interval quantities,
prices, units, states, gross values and provenance, including both repeated DST
hours. The inspector is read-only and does not imply cash settlement.

`POST /api/ppa/directory` admits the selected books before returning at most 64
trades. `POST /api/ppa/inspect` accepts one trade, binding, side and detail month,
returning at most 128 interval rows. The existing full-request limits and current
authority rechecks apply. Neither route introduces cross-request valuation reuse
or changes the bounded consumer's economic policies. The guided browser suite is
part of `tools/check_all.py` and uses only the launcher's owned synthetic database.

Migration 0093 supplies the narrowly authorized authoring directory and historical
binding projection. Authoring choices are current-known and eligible at the selected
frame's effective instant, matching the existing booking execution contract. The
migration preserves private visibility helpers, actor-owned operation recovery and
all prior row-security rules; it introduces no tables or write permissions.

Local qualification passed 30 browser checks against the owned enlarged synthetic
fixture, 215 frontend tests, 493 managed core checks, the durable booking and
temporal storage checks, 43 independent economic HTTP checks, 18 R3 checks and
8 UI API groups. Browser evidence covers physical and virtual booking, original
payments and retained certificate holdings, separate known/estimated overdue
amounts, repeated DST hours, revision refusals, duplicate clicks and recovery after
a lost reply and reload. MW-only amendment preserves independent component
quantities, exact links and normalization assets. Current authority/context changes
clear retained views; another authorized reader can inspect history without
accessing the submitting actor's private operation receipt. Enlarged-fixture
navigation and a 390 px mobile layout pass, with no uncaught browser errors.
Independent adversarial review closed with no unresolved blocker.

This qualifies the synthetic local browser flow, not every browser/device,
production authentication, accessibility certification or concurrent deployment.
Wide detail tables scroll locally; the four primary measures remain visible at
390 px. No new long-term performance measurement or secondary optimization is
claimed. The existing-close risk consumer is described below.


### Existing-close PPA book risk

`POST /api/jobs/close-book-risk/create` admits the explicit one-off
`close_book_risk_v1` operation. It selects an existing recorded close and complete
books, not a set of generated marks. The admitted receipt retains the close,
certified context, trading publication head, valuation-instant PPA knowledge
cutoff, economic/numerical policies and resolved native bump list. Replays return
the original admission. Retries prepare against those exact retained inputs and
check the resulting factors and declared work against the receipt.

The managed portfolio adapter includes coverage-bound PPA positions in the shared
base/up/down valuation engine. Complete-scope admission checks authorization and
exact bundle compatibility before product-specific reads can hide positions.
Incompatible or unsupported bindings refuse the whole operation with authorized
binding diagnostics. Held certificates keep their native vintage-mark sensitivity;
known and estimated overdue balances remain separate from outstanding value.
Report mode distinguishes an existing close from a generated close. Typed receipt
rows retain interval input revisions, shape and collected actual sources, asset
versions and payment discount provenance.

Migration 0094 adds the admission and report relationships. The new claim overload
accepts an explicit supported-operation list. Old signatures keep their historical
operation set, and a generated-v1 occurrence containing PPA positions is blocked
before a legacy worker can omit them. Existing jobs, runs and reports are not
renamed. The existing-close processor shares the report phase and cannot publish
market prices. Retained reads reuse certified contexts instead of certifying later
corrections. Current owner/service authority and the live occurrence fence remain
mandatory, including after blocking reads and before report publication.

Bound admission needs exact immutable series headers before a worker profile
exists. The metadata helper is owned by `openetrm_interval_metadata_reader`, a
`NOLOGIN`, `NOBYPASSRLS` role inheriting runtime policies. Only that helper's
metadata read has a current-read exception; scoped, reference and additional
restrictive policies remain active. Runtime roles cannot assume the helper role.
Ordinary historical raw headers, revisions and values remain hidden. A hidden
required header hides the source binding, and callers explicitly refuse missing
header metadata. This replaces an owner-based read that bypassed additional
restrictive policies, detected by the preserved PPA storage regression.

Admission ceilings are 128 selected books, 256 PPA bindings, 4,096 native factors
and 2,000,000,000 declared PPA row-scenario evaluations. The latter sums each
unique instrument/coverage unit's rows times its base and affected factor scenarios;
unrelated monthly factors do not consume that unit's budget. Existing two-million
schedule-row and four-million quantity-preparation bounds also apply. Admission
prepares and validates inputs; it refuses excessive scenario work before PV risk
evaluation or creation of a claimable job.

At the initial slice-6 qualification, the worker used a maximum 120-second lease
without renewal during a portfolio transaction. The full 480-factor measurements
below therefore qualified the managed engine and reuse counters, not durable-job
completion, HTTP latency or production throughput. D201 subsequently qualifies
renewable existing-close completion for the separately identified workload below.
The resource ceiling still does not promise that every admitted workload finishes
within its explicit overall deadline. Generated-close cutover, settlement and
further performance changes remain outside this implementation.

The following synthetic measurements used three fresh processes per case, Release
.NET 10.0.13 on macOS 26.6.2 Arm64, 14 logical processors and 48 GiB RAM. Up to four
samples overlapped, with other local build/test work on the same host. These are
observed elapsed times under that schedule, not isolated latency comparisons.
Samples used frozen binaries. A subsequent change added explicit selected-factor
validation/filtering to the admission work-count helper; source-hash comparison
verified that the timed valuation implementation was unchanged.
Managed timing includes preparation and exact risk evaluation, but excludes fixture
construction, subsequent oracle assertions, database reads, HTTP and queueing.
Allocations are cumulative managed allocation traffic, not retained memory. Peak
resident memory is the maximum OS process-lifetime measurement, including fixture
and assertion work. GB below means decimal gigabytes. Swap usage was unchanged at
611.56 MiB between the recorded start and end snapshots.

| Workload | Median seconds (range) | Median allocated GB | Maximum resident GB | Row-scenario evaluations |
| --- | ---: | ---: | ---: | ---: |
| 20-year hourly, one binding, base only | 6.149 (6.072–6.203) | 6.446 | 0.935 | 876,600 |
| 20-year hourly, shared instrument | 886.614 (875.950–889.397) | 1,604.687 | 1.865 | 842,412,600 |
| 20-year hourly, amended coverage | 471.861 (470.588–473.572) | 812.662 | 1.777 | 423,404,780 |
| 20-year hourly, two distinct instruments | 1,723.645 (1,703.622–1,729.349) | 3,193.364 | 2.512 | 1,684,825,200 |
| 10-year quarter-hour, one binding, base only | 10.770 (10.654–10.913) | 12.792 | 1.745 | 1,753,440 |

Each instrument has five independent sides. The hourly term has 240 months and
175,320 native intervals; the quarter-hour term has 120 months and 350,688 native
intervals. The three risk cases use 100 trades across five books, 720 market
contracts and 480 explicit peak/off-peak energy bumps, producing 961 scenarios.
Certificate vintages remain inputs but are not bumped in this benchmark. The
amended case splits every trade at a mid-month boundary into two adjacent scopes
(200 bindings, one instrument). The distinct case has two actual strikes, 40 and
41; it does not represent 100 distinct economic contracts.

| Risk case | Unit-pricer calls | Side calculations | Quantity applications | Resolved / reused curve months | Calibrated / reused blocks |
| --- | ---: | ---: | ---: | ---: | ---: |
| Shared | 961 | 4,805 | 4,805 | 1,440 / 459,840 | 1,440 / 960 |
| Amended | 966 | 4,830 | 4,830 | 1,440 / 231,360 | 1,440 / 960 |
| Two distinct | 1,922 | 9,610 | 9,610 | 1,440 / 459,840 | 1,440 / 960 |

Quantity applications scale reused unit results by net book holdings; repeated
trades do not materialize their own schedules. The amended scopes reuse 956
unaffected unit-scenario values. Independent calendar arithmetic, full repricing
of selected factors and raw-output review verified exact values and invariant
work counters in all 15 samples. These measurements support the declared work
accounting. At that qualification, each of the three risk cases exceeded the
nonrenewing 120-second worker lease; the admission ceiling and overall timeout
were not raised. These original engine samples were not rerun as durable jobs by
the bounded D201 completion fix.

The complete local synthetic gate passed on 2026-10-22 with stock PostgreSQL 16,
the pinned .NET SDK and Node versions, and Chrome. It includes 497 managed core
checks, 215 frontend tests, 43 independent PPA HTTP economic checks, 18 R3 checks,
30 PPA browser checks, enlarged-fixture navigation, the actual existing-close
worker and unchanged generated-close regressions. Independent adversarial review
also passed current owner/service revocation, missing/later retained-context
refusals without certification writes, restrictive metadata policies, helper-role
isolation, cancellation and natural lease expiry during blocked reads. The
pre-upgrade comparison preserves historical jobs, runs, reports and financial
rows. No unresolved correctness finding remains in this bounded local scope;
the original long-running completion gap is addressed only by the specific D201
qualification below; broader workload and deployment limits remain open.


### Renewable existing-close completion qualification

D201 separates preparation, immutable CPU valuation and atomic publication.
The first failing actual-worker regression observed no renewal of a 15-second
lease during real ten-year hourly risk work. A second failing HTTP regression
observed a version conflict when cancellation followed committed success; the
narrow completed-outcome reconciliation now preserves that success.

A real one-instrument, five-side, one-binding, one-book workload covering
2031-11-01 through 2041-11-01 completed in 326.922 seconds. The recovery run killed
a calculating worker after renewal, waited for natural expiry, replaced it under
a higher fence with the original deadline/pins, and introduced a later forecast
correction. The replacement completed in 329.441 seconds. A Unix-domain
PostgreSQL wire proxy dropped its successful COMMIT acknowledgement only after
an independent direct query observed one report and terminal success. The worker
reconciled that committed occurrence and exited successfully. Repeated execution
and later cancellation retained exactly one report and one success audit event.

Independent civil-time/Fraction integration counted 87,672 delivery hours and
41,744 peak hours, giving exact base value 40,408,960. All 360 monthly energy and
certificate factor results matched independent up/down, delta and zero-gamma
checks. The 721 scenarios required 721 unit calls, 3,605 side calculations and
316,057,560 row evaluations. Quantity preparation ran once per month (120), with
960 resolved and 172,080 reused curve-months, and 1,080 rebuilt and 258,480 reused
curve nodes. These sum to the independently counted scenario/month work. No
numerical or reuse implementation changed.

The explicitly selected 15-second lease renewed every five seconds. During the
replacement, 62 observed lease advances ranged from 5.002430 to 5.016796 seconds
(median 5.004067); observation began after preparation. Original deadline, input
profile, cutoff and economic policies remained unchanged. Renewal failure,
cancellation and service-authority loss stopped CPU work in 3.553, 3.237 and
2.795 seconds respectively, without a report. The 45-second overall-deadline case
also produced no report; post-exit cleanup had committed within 0.501 seconds of
the original deadline. Database publication refuses expired ownership immediately;
physical cessation remains cooperative, bounded by renewal cadence/call latency
and calculation cancellation checks, not a zero-lag process-kill guarantee.

Observed worker startup, claim and preparation took 22.155–22.615 seconds in the
fault cases. Preparation retains the authorization epoch share lock during its
transaction, so authority edits can queue during that phase. Job/run ownership
rows are free: independent tests renewed in 0.015 seconds and cancelled in 0.014
seconds while a bound preparation transaction remained open. CPU valuation has
no database transaction. During CPU work, authority loss and cancellation changes
committed in 0.010 and 0.015 seconds. Publication retains short fenced locks and
commits the validated report and terminal success atomically. SQL timeouts bound
individual calls, not the total preparation duration.

Affected regressions passed: 497 managed core checks; independent PPA HTTP/R3
oracles; existing-close held-certificate, overdue and discount receipts; legacy
actual workers, historical identity and report recovery; automation ownership and
control; and verification-entry checks. Independent adversarial review passed
post-lock expiry, replacement fencing, deadline clamp, current owner/service
revocation, lock behavior, outcome replay and actual lost-acknowledgement recovery.
The earlier 44-stage complete gate remains historical evidence; the new renewable
completion stage is included in the now 45-stage gate and was run separately with
the affected suites for this bounded fix. No new complete-gate run is claimed.

Measurements use Release .NET 10.0.13, stock PostgreSQL 16 and macOS Arm64 on the
same 14-logical-processor, 48-GiB host; some local regression work overlapped.
These are completion/recovery observations, not repeated throughput or memory
benchmarks. Other previously measured large books have not been rerun end to
end. Legacy generated-close leases remain unchanged. Production deployment,
generated-close cutover and settlement remain unqualified/outside this change.


## Final Phase C scope

[Phase C qualification](ppa-phase-c.md) reconciles the five supported catalog
compositions, durable booking and guided UI, existing-close risk, renewable
completion and remaining limits. Final review adds descriptive unsupported-feature
metadata and aligns managed slot ordinals with the existing storage range 0–7;
neither change alters financial arithmetic or accepted policies. Current API
validation, persisted terms and catalog limits use the same bound. The
[next settlement task](ppa-settlement-next.md) is a proposal only.


Final Phase C qualification subsequently ran the entire expanded 45-stage gate on
the corrected tree: all stages passed in 1,532.375 seconds. The narrow final worker
fix contains cancellation callback AggregateExceptions after cancellation is
requested, joins renewal and preserves the authoritative exact-outcome lookup;
callback failure never implies a successful commit. Deterministic throwing-callback
checks, current-authority/caller-cancellation refusals and the actual long recovery
case pass. Replacement with lost acknowledgement completed in 332.465 seconds with
one report/success audit and unchanged exact value/work counts. 62 lease advances
had median 5.003870 seconds. Renewal-loss/cancellation/authority-loss stopping was
observed in 2.003/1.736/1.121 seconds after control; preparation took 23.307–24.550 seconds.
These are recovery observations, not new throughput or allocation benchmarks.
Independent whole-branch review is closed with no open material finding; all
remaining limits in the qualification record still apply.


### Shared meter-finality prerequisite (D202)

[Meter-finality operations and boundaries](meter-finality.md) describe migration
0096. Immutable final/suspended/withdrawn heads, exact source/raw/calendar foreign
keys, current scoped verification authority, complete-payload idempotency and
commit-certified temporal selection are implemented as authenticated runtime
database operations. A retained source definition covers the original operating
cell; later verification does not switch to a current source. The existing-close
worker context shortcut remains unchanged. No HTTP endpoint/capability, cash
acceptance, obligation, payment, settlement worker or gas implementation is added.
Existing Phase C quantity and valuation consumers do not consume this evidence yet.


### Bounded payment planning and gross preview (D203)

[Implementation and qualification](settlement-preview.md) cover migration 0097,
`MonthlyGrossPreview`, `SettlementPreview` and two authorized HTTP operations.
They add immutable explicit lineage mappings and read-only complete-month cash
previews with exact evidence and once-per-occurrence rounding. The capability
catalog advertises policies, permission, limits and exclusions. No existing
booking is automatically opted in and no role receives the proposal permission
by default. Existing Phase C valuation and finality publication are unchanged.
No approved/persisted cash proposal, acceptance, obligation, payment or worker is
implemented. Global S1/S2 and gas remain open.


D204 resets the current PPA MVP to settlement calculations, exact draft break-even
pricing and an extension of the existing graphical editor. The
[pricing and graphical workbench record](ppa-break-even.md) records its implemented scope
and independent evidence. Approvals, accepted-cash accounting, payments, reversals
and automated correction adjustments are deferred, not pricing prerequisites.
Trade amendments remain contractual changes; market/meter corrections remain
versioned inputs. Earlier lifecycle specifications are retained for future work;
they do not authorize a separate settlement approval workflow or claim global
settlement-phase completion.


The experimental PPA checkpoint reuses the immutable native quantity/evidence
rows of a single explicitly linked delivery slot. It validates distinct native
starts and explicit quantity states before reuse; multi-slot exact aggregation
remains unchanged. Migration 0099 removes one duplicate complete authority
evaluation from each existing-close worker context check without caching
authority or changing timeout/lease limits.


### Swap ticket economics and private reference intake

The persisted swap ticket describes its total notional per independent side
period, exposes compatible quantity references before projection selection, and
keeps fixed-side delivery dates independent of floating coverage. Entry separates
delivery, quantity, pricing, observations and payment rules while retaining the
common trade/party section, entry templates, qualified index conventions and
custom projection authoring.

Agreed and par fixed pricing are explicit. A missing agreed price fails;
calculation precision is required only for par. Managed review rows expose
resolved allocated quantity, signed trade cash, payment date, discount factor and
trade PV. Price/state rows remain primary; normalized interval widgets and exact
lineage remain expandable. Input/change events and asynchronous formatting cannot
restore an invalidated confirmation. Incompatible quote bases clear price/spread
amounts instead of reinterpreting them.

Correction-following index reads keep the latest eligible final revision when a
later preliminary correction exists. Exact saved snapshots and explicitly frozen
pins are unchanged. Certified context visibility and the existing immutable
observation correction chain supply retained result lineage.

Private capture/import commands replay source bytes into existing inactive
reference intake storage. Managed and database checks cover source identity,
unknown native facts, exact quantities, idempotency and current authority.
API, collection, scheduler and pilot-runtime startup reject trusted-importer
membership. These commands do not activate imported contracts or qualify an
installation's data rights or deployment.


The markets desk ([markets-desk.md](markets-desk.md), D231 to D235) gives the
three Markets pages the Blotter's structure. Curves & prices opens on a market
board of every visible curve at the selected close, with batched backend
summaries (contract count, front contract and price, or a stated reason such as
`no_remaining_contracts` or `no_priced_contract`); a selected curve shows backend
tiles, and a contract opens in the side panel with its history in a KLineChart
time chart and its pricing graph. Overlays (simple and exponential moving
averages, rolling range) are computed by the backend under
`exact_rational_half_even_18_v1`, require explicit windows, leave gaps where a
window is incomplete, and are drawn only from the series the read states as
`chart`. Drawings are unsaved presentation state. Curve builder (formerly
Custom curves) is a header bar, a library that offers the page assistant, and
the curve's views as tabs in a dock: Outputs (opened first, with the backend
preview summary), Graph, Configuration (with Combine curves), Versions and
Lineage. Tabs move between groups by drag and drop or a tab's menu, splits
nest two levels deep, the arrangement is kept per viewer in `localStorage`, and
a narrow page shows one group. A question is asked before unsaved edits are
discarded. Delivery prices has a filter bar, opens on the catalog's
`newest_available_delivery_day_v1` selection with a badge, and shows backend
statistics, the interval chart with overlays and the collection history.
Positions on this curve, Bollinger bands and the other follow-ups remain in
[plan.md](plan.md). Verification is the backend numerical checks, the web unit
tests, the markets desk browser checks at 1440 and 390 pixels and the page
benchmark.

The market dashboard's first phase ([market-dashboard.md](market-dashboard.md),
D265 to D267) adds a Dashboard page under a new Overview navigation group for
accounts with `ReadMarketData`. Its layout is one account-owned record (migration
0139), saved idempotently against an expected version and shown as a Board grid
or the four fixed Morning sections without losing a widget. Board widgets move and
size one step at a time from keyboard-accessible controls. Opening the page makes
one curve-shapes read for every Latest levels and Price chart widget, and a layout
edit keeps the drawn widgets. Latest levels shows
the backend's front contract, price and unit for 1 to 12 curves, with a refusal tile for a curve the close does not return or
price. Price chart draws a contract's history under the named
`exact_snapshot_pins_v1` policy. Positions by month shows the delta ladder of a
saved risk run definition's latest completed run (migrations 0140 and 0141): a
definition holds exact books, a preset and an explicit size per exact price unit
in immutable versions; Run now queues it at a retained context in parts of at
most sixteen shocks, and the widget follows the parts and reads the run when they
finish; the widget reads in the page's own context, states a newer completed run,
lists tied runs for the person to choose one; and a run counts at a knowledge cutoff only through
certified commit receipts. Each widget states its source, observation time and
Latest, Newer available, Valued at an earlier close, Chosen run or Historical
state from backend fields, and close footers follow a newer close found later, and renders
inside its own error boundary. A past or unapplied context makes the page read
only, with no Run now. Provider widgets, intraday prices, agent cards, close
lateness, Blotter use of definitions and Board drag remain in
[plan.md](plan.md). The page's benchmark result is in the dashboard document.

D321 implements the opt-in [gas basis demo](gas-basis-demo.md), including explicit
benchmark/basis data, dated history, immutable whole-plan final-input adoption,
withdrawal and read-only own-trade projections. Migration 0197 is local schema
work; hosted qualification and settlement integration remain separate.


## Common physical delivery view (D343)

The operations grid consumes a managed interval/track/capability contract from
native gas, crude and LNG reads. Gas's day projection shares the retained literal
quantity extractor with whole-window crude and LNG. Rows preserve exact booked
scope, direction, unit/reference versions and schedule source addresses. Crude's
existing operations remain separate; LNG's certified profile adds custody and cash
operations alongside forecast inspection. See [certified cargo cash](lng-certified-cash.md),
[the adapter contract](physical-delivery-view.md) for extension responsibilities
and the boundary around dynamic inputs and additional commodities.
