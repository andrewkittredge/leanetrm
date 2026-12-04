# Decisions and unresolved choices

## Front-to-back scope and proposed module boundaries — 2026-11-30

The product scope includes power, gas, crude, LNG and NGLs, multi-currency
operations, settlements and accounting. The
[coverage map](front-to-back-coverage.md) records current implementation separately.
Parcel/cargo accounting, ISO charge reconciliation and recognized margin methods
are intended scope, not permanently excluded because today's consumers are bounded.

Proposed implementation boundaries: [physical parcel/cost consumers](parcel-cargo-accounting.md),
[market-specific settlement modules](iso-settlement-charges.md) and
[qualified margin methods](cross-trade-netting-margin-design.md#margin-methodology-adapters)
around shared native operating facts and controls. These remain proposals;
no cost method, accounting treatment, first market/method, live terms, data license
or new runtime framework is selected by this scope record.

## Delivery status update — 2026-11-30

Browser and Python-terminal tools for assistants/agents are in progress as a
separate execution workstream. This supersedes the deferral stated in the P45
status and D468's dated delivery notes, without changing their implemented
reporting behavior or granting a runtime capability. The
[tools design](assistant-tools-design.md) retains the proposed execution contracts.
Storage extrinsic, heat-rate/toll extrinsic and Swarm mini-grid refinement are
also in progress; the [plan](plan.md#active-modeling-and-compute-workstreams)
distinguishes those workstreams from implemented pricing and worker behavior.
No financial model or installation activation is selected by this status update.

Status: design record, not implementation evidence.
The architecture is in [architecture.md](architecture.md); delivery scope is in
[plan.md](plan.md).

## D485 — Fixed-price certified LNG cargo cash

Select the bounded [certified LNG cash contract](lng-certified-cash.md) alongside
unchanged legacy forecast cargoes. Load and discharge certificates have separate
revision chains; billable stage, explicit due instants, title/risk stage clauses,
quantity policy and rounding are retained independently. Only conforming gross
energy can determine cash. Valid other quality measurements remain facts.

Cargo consideration, fixed freight and energy-based handling are independently
signed Sides. Fixed freight uses an exact rational normalization to the unchanged
booked forecast. Each certified component replaces its full entitlement and
contributes the difference between successive rounded totals. Documents,
conserved external-payment allocations and explicit credit applications reuse
the documented cash rules established for indexed crude.

Initial payment dates remain on or after the discharge-end UTC date, including
load-billed sales, under the shared payment-date policy.
Completion-relative due dates, title-driven inventory, event pricing and in-term
PV are not selected by this contract. Certificate reads and cash operations use
an explicit operating date/certified cutoff, immutable original-publication
facts, first-outcome replay and current authority through ordinary UI/assistant
operations. A changed certificate or operating head invalidates reviewed work.

## D484 — Indexed crude transfers and reviewed assistant commands

An external payment can allocate its signed amount to several documented open
obligations of one trade's consideration Side. Each allocation has the payment's
sign and currency, uses currency minor units, and cannot exceed its obligation.
The nonzero allocations sum exactly to the external amount. Native admission
records the parent and children in one publication; immutable relationship and
conservation guards prevent later attachment. An allocated payment is one bank
fact, while a credit application remains a separate noncash fact.

Legacy single-target payments and raw command outcomes remain unchanged. New
typed entry points validate closed fields after first-outcome lookup, so changing
JSON binding cannot invalidate a previously accepted request.

The assistant exposes the same read, preview and command operations with typed
contracts. A physical cash question pins an explicit operating date without
requiring a pricing frame. A working preview uses that exact captured knowledge
cutoff; historical turns cannot prepare writes. Commands require approval and a
fresh native comparison with the reviewed preview. Approval preserves the reviewed
operation identity because it is part of that preview's digest.

After a stale rejection, the screen retains the rejected preview solely to
explain changed source identities when reviewing again. Any input, account,
trade or context change clears that comparison. Equal price values with different
source revisions remain visible changes. No browser calculation allocates money.

Numbering note: two retained records use D271: the Blotter page-report layout in
the requirements table (see [Blotter workbench](blotter-workbench.md)) and the
later [fixed-volume physical crude decision](#d271--fixed-volume-physical-crude).
References must include the subject to distinguish them; the two contracts are
independent. Two later records also share D429. Use the subject when citing
[curve catalog hydration and read serialization](#d429--separate-curve-catalog-hydration-and-bound-read-serialization)
or the [registered risk worker service](#d429--manage-a-registered-risk-worker-service-from-jobs).

## Proposed cross trade netting and cross margining

The [design](cross-trade-netting-margin-design.md) and
[implementation plan](cross-trade-netting-margin-plan.md) cover bilateral and
cleared portfolios in separate phases. Payment allocations, margin requirements
and collateral retain distinct ownership; existing gross obligations and native
futures variation margin remain authoritative. First product scope, agreement
eligibility, margin method, call terms and collateral conventions require explicit
selection before implementation. This proposal does not supersede D216's existing
same-trade netting policy or authorize a live margin model.

## D369 — One catalogue, independent regional close sessions

Approved 2026-11-10. Current business objects belong to one ordinary production
catalogue. Remove the source-market selector, its authoring request fields and
named population manifest entries. No separate sample populations, repair paths
or seed-specific application features remain. Data-loading scripts stay private.
This supersedes D364's separated installation scheme.

Regional close sessions are retained: a global team selects its official session
and business date, with the exact recorded inputs and authorized knowledge view.
Catalogue identity and close-session identity are independent. Saved references
remain exact; no timestamp-only input replacement or same-code rebinding is
permitted. A catalogue activation must include its current objects, compatible
published graphs and official close inputs through ordinary versioned operations.

## D364 — Publication release resolution

Approved 2026-11-09. Explicit publication-index contracts distinguish daily and
monthly physical assessments from the configured futures forward inputs.
An exchange futures final does not substitute for a physical publication index.

The selected `published_release_v1` policy consumes an exact authorized final
release known in the selected context. Before expiry it uses configured forward
inputs. After expiry without a final it returns awaiting publication and refuses
whole-curve valuation. An expected release or preliminary price never becomes a
final. Corrections retain their own publication and certified knowledge times.
Final dependencies are separately pinned immutable inputs; selecting them does
not rewrite the recorded forward close. Legacy settlement modes retain their
existing behavior.

The separated installation scheme is superseded by D369. Publication methodology,
exact reference identities and immutable correction history remain in force.

## D363 — Curve objects, explicit contract settlement and price publications

Approved 2026-11-08. Curve builder presents curves and dated contracts as objects,
with operations and scopes on connections, without a wizard. Whole-curve rules
and explicit contract exceptions compile to the same managed graph. Published
synthetics remain reusable exact dependencies.

Contract definitions expose date mappings and settlement sources: official
exchange settlement, an exact commodity-compatible publication index, or explicit
derivation from inputs. Price publications own their member indices and assessment,
coverage, release and revision rules; feed bindings stay separate. Expiry and
publication do not imply one another. Unsupported commodity implementations
refuse instead of borrowing gas conventions. See [curve authoring](curve-authoring.md).

This authorizes implementation, not inferred financial defaults, a rewrite of
retained identities or production data activation. D257 gap refusal remains until
an explicitly selected estimate policy has a qualified connected consumer.

## Agreed requirements

D215 authorizes the financial swap settlement MVP through S1–S6, with futures
margining and physical settlement subsequent. The [swap settlement contract](swap-settlement.md)
records explicit opt-in, gross occurrence rounding from pinned exact-currency
minor units, corrections against prior rounded totals with explicitly supplied
due instants, nominal due balances without interest/credit adjustments, and
realization per completed final contractual period independently of payment.
Completion is pinned under `financial_swap_period_completion_v1`: date-only
exclusive ends use midnight UTC; clocked MW periods use retained final interval
ends. Matching gross periods require both completion and finality. These policies
do not supersede bounded physical contracts D202–D204. Implemented capability and
remaining bounds are recorded with the executable consumers in the linked contract.

| ID | Decision | Consequence |
| --- | --- | --- |
| D01 | Public project under Apache-2.0, with DCO sign-offs for contribution commits and an additional agreement for designated core contributors | Preserve license/attribution; review all published material. Casual contributors need no separate CLA. Core contributors retain copyright and grant additional rights under [agreement v1.2](../CLA.md); see the [contribution guide](../CONTRIBUTING.md) and [integration setup](contributing-setup.md). Live signing checks and merge enforcement require separate verification |
| D02 | Fresh implementation/history, with synthetic examples | Private sources, datasets and operational history are not imported |
| D03 | Vanilla PostgreSQL | No custom server fork or mandatory private runtime dependency |
| D04 | Preserve the independent side architecture | Trades reference immutable instruments; composed instruments have reusable sides through explicit memberships; simple contracts may be leaf instruments (D110) |
| D05 | AI is a first-class application user | Core workflows have discoverable typed operations, not only browser controls |
| D06 | LLM-agnostic boundaries | Provider-specific types stay outside domain/calculation contracts |
| D07 | Deterministic business execution | Models propose; application policy and versioned calculations execute |
| D08 | Robust administration belongs in the foundation | Principals, delegation, policy, current permissions and audit are core requirements |
| D09 | Shock shared primitive factors | All affected computations consume the same immutable scenario |
| D10 | Black-box pricers | Risk does not require knowledge of a model's internal algorithm |
| D11 | Reuse unit results and keep quantity outside the instrument | Every instrument is unit-level; trades hold instrument-to-quantity bindings. D146 clarifies that this is mandatory, with no optional scalability flag; market nonlinearity is independent |
| D12 | Declare curve dependencies | Derived gas/power/location values rebuild from approved recipes |
| D13 | Typed values and controlled precision | Money, price, quantity, units, rounding and numerical policy are distinct contracts |
| D14 | Futures and fixed/floating linear products are the initial product scope | Futures settlement/variation-margin semantics are required; options/optimization remain later breadth |
| D15 | Sides own schedule generation and PV behavior | Each side computes its contribution from its schedule; instruments combine schedules and valuations |
| D16 | Instruments own connections between independent sides | Clarified by the owner on 2026-10-30: sides expose named outputs and accept typed inputs; only the instrument retains and resolves connections. A side has no peer reference or resolver. This also governs future option inputs; exercise accounting remains separately specified |
| D17 | Physical and financial sides can form a composite | Delivery terms/activity and financial settlement remain separately modeled |
| D18 | Lifecycle is a core design concern | Amendments, due events and expiry must have explicit retained transitions |
| D19 | Portfolio contains books; book contains trades | Business ownership and aggregation follow this hierarchy |
| D20 | Trade owns instrument-to-quantity bindings and lifecycle directly | Multiple instruments can belong to one trade without another quantity-bearing domain class |
| D21 | Economic equivalence governs definition reuse | Equal canonical instrument economics can share a definition without merging trade quantities or lifecycle state |
| D22 | Bitemporal historical environment is a baseline requirement | Select business/effective time and what was known; include trades, relationships and market data |
| D23 | Context governs the whole business environment | Resolve once and propagate the same immutable selection through UI, API, agents, calculations, joins and exports |
| D24 | Temporal names are effective_from/effective_to and known_from/known_to | Point queries use effective_at and known_at; keep contract effective/delivery attributes distinct |
| D25 | Temporal intervals are half-open, with UTC knowledge timestamps and a finite open-end sentinel | Document [from,to) in column comments, use consistent suffixes and reserve the selected upper-bound convention |
| D26 | Persist instants in UTC and display them in the user's selected time zone | Date-only terms remain dates; display preferences cannot change economic meaning |
| D27 | Core reference tables and referential integrity belong in the starting application | Currencies, units, commodities, locations, venues, calendars, rates and futures use database-enforced exact-version relationships |
| D28 | Public futures catalogs contain generic placeholders and synthetic examples | Real definitions require sourced verification, ongoing maintenance and installation-specific data rights; no placeholder booking/valuation |
| D29 | leanetrm.com is the intended eventual hosted domain | Hosting and data-use/distribution permissions are separate later operational work |
| D30 | Use C#/.NET, TypeScript and stock PostgreSQL | Pin runtime/dependencies during implementation; numerical contracts remain independent of application frameworks |
| D31 | Never assume intent or silently use defaults | Financial modes/policies and applied context choices are explicit; missing, ambiguous or conflicting behavior raises a structured error |
| D32 | All-in marks and spread-dependent prices have distinct declared semantics | No inferred base dependency or implied spread; incompatible mark types cannot silently change a recipe |
| D33 | Determine risk through deterministic shocked PV results | Rebuild declared dependencies and evaluate base/up/down PV; no allocation from spread size, price proportions or inferred relationships |
| D34 | Dated market contracts own identifiable histories; curves are cross-sections | Stable factor histories support explicit aligned samples; rolling references retain dated constituents and their versioned selection rule |
| D35 | Curves own common specifications; dated contracts own their specific terms | Commodity, yield and composite/algorithmic curves use typed compatible constituents; detailed storage records need not be public business objects |
| D36 | Compose curves through explicit versioned source bindings at every depth | Basis/base orientation, operations, parameters and delivery mappings are declared; forwards may consume futures; reject cycles |
| D37 | Separate curve construction from settlement targets | Consuming a futures input does not transfer its cash lifecycle to a forward; each index/formula, fixing and payment convention remains explicit |
| D38 | Source expiry requires an explicit transition rule | Freeze eligible final facts, use a specified transition or end eligibility; no implicit roll, current-price substitution or historical rewrite |
| D39 | Establish units/money and current authorization with the market foundation | Typed quantities/prices/currency amounts and explicit cash rounding; permissions must precede exposed operations |
| D40 | Agents have their own principal identities and agent login kind | Verify distinct credential/login binding; delegated actions retain agent actor and delegator identities |
| D41 | Use generic typed series/observations instead of a heat-rate-specific table | Prices and numeric ratios have retained dated observations; constants and dependencies are explicit |
| D42 | Supply common role templates with exact scoped assignments | Viewer, Trader, Risk Analyst, Market Data Editor/Approver and Access Administrator, and the agent reader held only by agent principals (P26); identities and roles are separate |
| D43 | Keep the next slice bounded | Generic series/curves, exact retained input pins and current database isolation precede APIs; full historical selectors and broader algorithms follow |
| D44 | Organize the user interface around market data and familiar business labels | Browse futures and forward curves by commodity or market type; keep internal identifiers and implementation terminology out of visible screens |
| D45 | Keep time zone and evolving personal customizations in a user profile | Remember presentation preferences separately from financial inputs and authority; account-wide persistence follows verified sign-in |
| D46 | Put a compact date/time context at the top of the application | Display minutes without changing exact retained instants or version identity; distinguish same-time versions and repeated local times without showing GUIDs |
| D47 | Separate business references, market setup and internal storage concepts | Present business definitions separately from versioned pricing/delivery configuration; hide join/version machinery without weakening integrity or permissions |
| D48 | Use typed locations with explicit geography | Reuse the location/type relationship for pipelines, nodes, hubs, regions and delivery points; support supplied GPS points without inventing coordinates, route/area geometry or topology |
| D49 | Require a current consumer or concrete executable baseline case for each table/value/dependency | Retire speculative catalogs safely; keep future breadth in the plan and record actual reference/setup uses |
| D50 | Include a basic interest-rate curve in the synthetic setup | Dated zero-rate samples retain histories and produce discount factors under explicitly selected conventions |
| D51 | Keep units and the used rate conventions project-owned | Avoid a large financial-library dependency for the bounded baseline; qualify new conventions with independent exact-result tests |
| D52 | Explain composite/basis curve prices with a per-contract diagram and calculation table | Use boxes for one contract and connected contract/price tables for all; group identical mappings visually while retaining explicit row exceptions and exact evaluated values under the selected market date. Supplied curves without evaluated dependencies open a plain table of all contracts and source observations, without a single-price box or redundant selection controls |
| D53 | Keep collapsible navigation and ordinary-table filtering as presentation state | Remember layout per user; scope transient table filters to the displayed authorized context, keep exact values and leave connected worksheet mappings complete |
| D54 | Allow explicitly selected daily and monthly contracts in one curve | Retain dated constituent histories and versioned resolution/membership rules; daily-to-monthly base-price projection and source-expiry transitions are explicit, with no inferred daily marks, averaging or automatic roll |
| D55 | Bind BALMO basis to its explicitly quoted benchmark and exact remaining period | A matching BALMO benchmark is distinct from a full-month future's frozen final; a BALMO quote cannot supply daily marks without a qualified shaping rule, and changing the period start creates a different dated contract |
| D56 | Advance the current contract at its selected expiry milestone through its retained sequence | Pin the exact event role/instant; the synthetic futures example uses last trading. The next sequence entry becomes current; farther-end listing is independent. Preserve historical pins and reject missing milestones, eligibility or prices without substitution |
| D57 | Support reusable retained schedules supplied as rows or produced by explicit deterministic definitions | People, code and agents consume the same pinned dates; generators and parameterized schedule references preserve provenance and validation without requiring a general scripting language |
| D58 | Separate named schedule definitions may share identical immutable typed date payloads | Retain each definition's meaning, provenance, coverage and occurrence links; canonical sharing does not merge obligations, historical versions or calculation identities |
| D59 | Assign explicit symbolic shortcuts to reusable named schedules | A shortcut binds a pinned schedule, relative position and date role; sides/instruments and later dashboards/risk use a common resolver. Combine/compare/diff remain coding benefits, not a mandatory calendar UI |
| D60 | Build date schedules before binding dated-contract fields | Standard and typed custom fields retain explicit schedule references and resolved values; preserve occurrence mappings, reject cycles and keep existing series/milestone identities authoritative |
| D61 | Support business-day arithmetic on date-valued references | Expressions such as `oe.ng1 + 1bd` use an explicitly bound versioned calendar/date rule, with no inferred clock/calendar or hidden adjustment; positive/negative movement now counts strictly beyond the base; zero offsets remain unsupported instead of choosing a policy |
| D62 | Design the date foundation around typed immutable data and native operations | A small common sequence contract exposes selection, generation, movement, adjustment and comparison over distinct typed views. Calendars and policies are explicit inputs; each supported operation requires a concrete consumer and independent checks |
| D63 | Use standard business names while distinguishing schedule anchors from business-day adjustments | Proposed `RollConvention` describes unadjusted recurring anchors; `BusinessDayConvention` adjusts a closed date. A calendar can bind an explicit adjustment policy; business-day movement and contract expiry advancement retain separate semantics |
| D64 | Exercise generated dates in private curve contract drafts before publication | A bounded monthly anchor editor supplies indexed references to start/end and last trading. Keep expressions, resolved values, calendar snapshots and exact source pins; existing curve templates are not required; qualification, dependent mappings and durable bitemporal activation remain separate work |
| D65 | Use `oe.name` as canonical exposed date references | Namespace aliases are an optional future authoring convenience; definitions store canonical names. Period fields use start/end, and a single result uses date |
| D66 | Save independent schedules before using them in curve/contract date fields | Draft labels/rules are editable; publication freezes an exact version. Editing published terms creates the next draft. Stable identity, effective intervals, scoped committed publication views and supported engine pins preserve earlier resolution |
| D67 | Establish certified effective/knowledge contexts alongside current RLS | The schedule slice uses retained engine commit timestamps, a closed certification watermark, scoped prefix snapshots and immutable context receipts. Context IDs convey no permissions; historical reads obey current scope and revocation |
| D68 | Fail explicitly when timestamp history cannot be certified | Qualify fresh primary installations with tracking enabled; verify full transaction epoch and timeline before engine lookup, retain certificates, reject finer-than-storage precision and refuse missing history or clock regressions. Other domains and operational migrations remain separately qualified work |
| D69 | Apply one certified market environment across existing business screens | Sealed definition/observation events have a separate commit-certified prefix at the same exact cutoff as schedules. Temporal RLS filters market/reference closure; historical contexts are read-only, explicit correction selection never substitutes sources and main valuation dates must match the context |
| D70 | Scope administration to workspace memberships and current authority | Membership suspension does not globally disable a principal. Private narrow operations, exclusive first admission, exact request identities, expected versions and atomic append-only audit protect account/role changes. Administration does not imply business-data access; preview registration is not production authentication |
| D71 | Share one explicit verification command between local checks and hosted CI | Pin SDK, Node, dependency locks and action commits; run synthetic suites with stock database binaries, owned disposable resources and read-only repository access. Record changing runner/browser/database versions and qualify actual hosted execution separately from workflow configuration |
| D72 | Retain typed prices and multipliers throughout curve arithmetic | Working price units bind exact currency, quantity specification and quote multiplier. Add only identical units; multiply only explicit dimensionless or quantity-ratio values. Keep quote-role checks separate, validate completed output units/domain and retain exact intermediate numeric bounds without imposing final quote limits on intermediates |
| D73 | Start futures with explicit fixed-total cash booking and typed execution P&L | Reuse exact dated curve contract side/instrument identities across independent signed-lot trades/books. Keep settlement Unprocessed; no claim of futures PV, margin or lifecycle processing |
| D74 | Certify immutable futures booking history under the common historical context | Exact effective instants and a separate trading prefix share the certified market/schedule cutoff. Current ReadTrades authority and actor-owned idempotency/status remain enforced; missing legacy certificates require a verified migration |
| D75 | Make Trading → Blotter the primary trading workspace | Start with individual trade bindings; support chosen columns, portfolio/book slicing, explicit managed pivot dimensions/measures and named saved layouts. Preserve trade obligations and units/currencies when aggregating |
| D76 | Keep effective/knowledge controls in the common header beside the market date | One shared historical selection applies across screens. Show the active preview user and current permissions; layout/profile labels do not confer authority |
| D77 | Share deterministic report and calculation operations between UI and agents | Snapshot export precedes a qualified day-over-day P&L operation. Resolve comparison contexts, intervening trades/lifecycle cash and numerical policy explicitly; pricing and shared-factor risk remain managed operations |
| D78 | Populate the standard local blotter with explicit weekday executions | Eight synthetic January futures trades use existing authorized commands and stable request identities. The four weekday market frames show cumulative holdings; no inferred roll, weekend sample or real-market calendar claim |
| D79 | Standardize ordinary table workspaces and persist named blotter layouts per account | Open directly to trade rows with toolbar controls for columns, filters and managed pivots. Store bounded versioned presentation layouts under current human identity/workspace RLS; reject concurrent stale saves/deletes. Layouts contain no financial context, authority or results; production sign-in remains separate |
| D80 | Use pinned public presentation components for shared grids and charts | Tabulator serves the trading grid; Apache ECharts serves curves, histories and position profiles. Self-host assets and preserve required licenses/notices. Exact decimal values and all financial aggregation remain managed inputs/results |
| D81 | Save row/column pivot and grid/chart layouts as versioned account presentation state | Version 2 adds split dimensions, column order/widths/sorting and chart choices; retain version 1 compatibility. Exact typed partitions survive matrix reshaping, missing cells remain blank and draft revisions survive financial refresh/date changes |
| D82 | Start shared risk with immutable absolute live-quote overlays and within-run affected reuse | Pin exact dated inputs; preserve observed facts, rebuild declared affected nodes once per scenario and invoke eligible black-box unit valuations. Reject unsupported shock/scaling conventions. Measure actual curve/pricer work against independent full repricing |
| D83 | Qualify open futures sensitivity separately from settlement PV | The first blotter consumer retains Unprocessed settlement and execution bases; report base/up/down execution P&L, shock changes and exact position-scale delta/gamma with explicit units. RunScenario is separate from Trader authority; full futures PV and durable runs require further contracts |
| D84 | Keep side families small and behavior-based | FixedSide, FloatingSide, PhysicalSide and OptionSide cover the general families; D110 supersedes the artificial FuturesSide requirement. Instrument classes specify supported side types and relationships. Commodity, receipt/payment direction and configurable financial terms do not create additional side subclasses. Preserve signed membership coefficients and trade-owned signed quantities without a second direction sign. This records design, not a completed generic hierarchy refactor |
| D85 | Capture user-selected side direction and sum normalized signed contributions | Pay/receive, deliver/accept and other supported direction pairs map to one validated signed membership coefficient. Each side contribution has a common instrument currency and per-unit quantity basis; instrument PV sums them and the trade applies its signed quantity once. Reject conflicting signs or missing unit/FX transformations |
| D86 | Normalize futures unit value per lot with explicit settlement inputs | Apply quote/quantity/time transformations once, then scale by trade lots. Holding-specific settlement and valuation-basis state remain explicit; the existing execution-P&L slice does not implement full futures PV. D110 supersedes D87: the contract is a leaf instrument and pricing selection is external |
| D87 | Superseded by D110: every Instrument has sides | FuturesInstrument inherits from Instrument and contains one FuturesSide inheriting from Side. The side pins the exact dated market contract and lot/quote terms; common instrument valuation sums its normalized signed contribution like any other instrument. No side-free futures path or separate aggregator is needed |
| D88 | Enforce nonempty immutable memberships on composed instruments (scope revised by D110) and preserve exact final contribution arithmetic | The composed-instrument constructor rejects missing sides. Contributions retain side identity, currency, quote scale and per-unit quantity basis; fused exact summation applies membership coefficients and trade quantity once without rounding a per-lot intermediate. Futures definitions, including first trading, must match the model's retained contract/series/quote terms; supported analytics remain execution P&L and open sensitivity |
| D89 | Amend the latest eligible trade revision; preserve earlier states | The first editor supports an explicit reason and effective instant at the selected working As of context, with user confirmation. It appends a versioned booking-state event and rejects stale heads, decreasing effective instants, historical writes and unsupported settled/expired transitions. It never rewrites superseded revisions or shared instrument definitions. Backdated insertion into an existing revision chain needs separate correction rules |
| D90 | Distinguish working knowledge, selected price date and actual today | Display working/historical mode and actual today in the user's time zone. Available historical price dates are not presented as today's market data. Explain disabled booking and provide an explicit return to working inputs |
| D91 | Give trades and reusable instruments stable readable references | Allocate separate TR and IN numbers once within the selected trading catalog, atomically with entity creation. Exact UUIDs remain relationship keys. Revisions and book moves retain the trade reference; reused instruments retain one instrument reference. Preserve saved layouts and expose optional identifiers/revision columns, editor labels and export/risk input references |
| D92 | Keep fee aggregation and reconciliation separate from instrument pricing | Fees may originate from individual executions or explicitly grouped positions. Define calculation scope, grouping/netting, period, tiers and allocation independently from reusable instrument terms. Retain expected charges, statement evidence, adjustments and payments separately; missing fee coverage is unknown. Fee implementation and net reporting wait for supported rules and reconciliation contracts; no empty controls or inferred rates |
| D93 | Select financial swap index sampling and weighting explicitly | FixedSide and FloatingSide remain independent reusable definitions. The initial managed model supports one monthly index projection, equal daily/calendar observations, equal business-day observations, calendar-day weighting using the preceding or following eligible observation, and explicit positive quantity weighting. Pin the exact index, calendar where consumed, dated projections, quantity basis, delivery/fixing/payment terms and implementation. Require complete coverage; monthly marks cannot substitute for daily inputs. The projection-only model stops at the first fixing until actual-fixing lifecycle support exists |
| D94 | Discount financial swaps using the currency-configured default unless discounting=false | Resolve the exact mapping and curve in the selected effective/knowledge context; missing defaults are errors. Preserve exact pillar factors and use selected log-linear discount-factor interpolation strictly between bracketing pillars. The bounded managed numerical policy uses exact geometric roots and final nearest/ties-to-even at 18 digits rounding. No extrapolation, curve fallback or inferred payment-date adjustment. Explicitly undiscounted valuation uses factor 1 without consuming rates |
| D95 | Each side owns schedule generation and PV; instruments aggregate side PVs | FixedSide and FloatingSide value their own payment rows under explicit context and side-specific factors. Side PV is per normalized unit and excludes membership signs and trade quantity. Instrument.PV delegates to Side.PV, validates compatible complete inputs and sums membership-signed exact side PVs. Trade scaling occurs once afterward. Independent payment dates/DFs are supported; no pre-PV cross-side cash netting. Rational side values preserve exact cancellation/scaling. Inspected rows are the actual valued rows. Option sibling base versus final contribution and exercise-control accounting remain governed by D16/O13; no option model is implied |
| D96 | Instrument editors present vertical side columns with aligned fields | Keep trade booking inputs separate from side terms. Delivery start/end and currency may initialize unset counterpart fields during entry, with no copy button. Values stay visible/editable; later edits do not overwrite the other side. Ongoing synchronization is not inferred. Multi-side entry requires backed booking operations and independent side values remain inspectable |
| D97 | Persist bounded swaps as independently reusable typed sides and exact reset references | The local booking model retains one whole delivery month, separate fixed/floating payment instants, opposite membership signs, positive total quantity and explicit discounting. Monthly-index and complete daily-calendar arithmetic projection rules have storage and booking consumers. Daily observations aggregate into the floating side's one monthly payment; exact allocated reset cash contributions reconcile to that payment. Other core averaging rules need persisted calendar/weight authoring before exposure. Reuse complete side/instrument terms, retain immutable amendment events and preserve the common TR/IN namespaces |
| D98 | Keep product measures explicit in the shared trading blotter | Futures execution P&L and projected swap PV are separate nullable measures. Backend pivots partition exact instrument type, currency and quantity specification; unavailable measures stay blank. Swap rows open their backed editor and actual valued schedules. The existing scenario workflow remains futures-only; no swap sensitivity or live feed is implied |
| D99 | Extend synthetic swap markets through a separate immutable bundle | Preserve the original futures market revision and its observation pins. Explicitly allow-list a supplemental daily bundle and resolve its frame/pins within the same retained knowledge context. Currency-default mappings use exact curve/currency keys and the shared certified trading publication prefix. Later backdated mappings cannot alter an earlier certified context |
| D100 | Generate contractual payment dates from independent side rules | New bookings select monthly payment frequency and either N days after the last included delivery day or a specified day of the following month. Select calendar/business-day lag, short-month reject/clamp where consumed, adjustment and exact calendar explicitly. Apply lag before adjustment; business lag counts strictly after the anchor. Store typed rule identity and retain unadjusted/final dates on actual valued rows. Different rules remain different side definitions even when dates coincide. Payment dates have no user-selected time or display-zone conversion. Legacy manual-date revisions retain their exact original instants and replay identities |
| D101 | Separate reset frequency, averaging method and payment frequency in entry | Reset frequency selects the price observations; averaging method combines them; payment frequency controls payment periods. Current booking consumes monthly index/no averaging or daily calendar/arithmetic mean and one monthly payment per side. Do not infer compounding, calculation stubs or unsupported frequency combinations. New controls require supported backend operations and actual input coverage |
| D102 | Select commodity from exact reference data before index and unit choices | Commodity filters available indices, projection curves and compatible quantity specifications. The selected exact quote supplies the working unit/basis; commodity does not imply a unique unit or an automatic conversion. Backend writes independently validate commodity/curve/quote compatibility. Changing commodity clears dependent entry selections and invalidates preview |
| D103 | Reuse the published schedule resolver for explicit date entry | Suggestions and resolution use the editor's same complete effective/knowledge certificate. Show the resolved date, version and occurrence, then apply a literal date to the selected side field. This authoring helper creates no live schedule link. Discard stale results on edits, context/authority changes and close |
| D104 | Read configurable business choices from reference tables; represent common conventions with enums | Use exact selected currency, commodity, index, calendar, quote and curve rows rather than UI catalogs. Supply implemented payment algorithms through the backend capability catalog. The standard synthetic-price preview uses USD from the currency reference table; changing an existing fictional-currency dataset requires an explicit rebuild or new reference revision |
| D105 | Trade owns events and booking facts | Events, TraderId, TradeDate, counterparty, memo and legal entity belong to Trade, outside reusable instrument/side definitions and their identity. Trader is the original authenticated human booker. D129 assigns its immutable UTC date and persistence stamp on the server, separately from historical economic coordinates. Bounded futures/swap trade revisions now retain these fields; general lifecycle execution remains work |
| D106 | Instruments define unit economics; Trade holds a separate unit-aware Quantity per instrument binding | Reuse the existing Quantity value type: ExactDecimal amount plus exact commodity/basis/unit specification. External means outside the instrument definition. Instrument unit normalization and side membership coefficients are reusable terms; booked size is not. Existing Money and UnitPrice contracts retain currency amounts and currency-per-quantity values respectively |
| D107 | Mark economic identity fields and version their canonical encoding | Executable instruments/sides declare EconomicDefinition versions and IdentityField properties. Ordered side economics and membership coefficients determine instrument identity; booked quantities/parties/metadata do not. Explicit value encodings, exact reference versions and normalized decimals avoid convenience-property or numeric-format drift. Canonical payload equality protects digest lookup. Operation-local reuse preserves exact retained UUIDs; database unique economic terms and serialized publication retain atomic cross-booking reuse independently of supplied hashes |
| D108 | Bind exact LegalEntity and Counterparty versions to each retained trade revision | The booking legal entity and counterparty are separate scoped immutable domain models with code/name and exact catalog/ID/revision keys. New booking/amendment paths require both parties and include them in idempotency. D129 assigns read-only TradeDate server-side. Validate effective/knowledge visibility and current authority. Preserve legacy NULL facts without inferring parties from book, trader or instrument; explicit amendments supply missing party facts. V2 booking events retain the expanded payload; original V1 events and certificates remain readable |
| D109 | Superseded in part by D110–D112: normalize unit quantities and retain product conversion and discount choices in instrument identity | Instrument/side unit amounts are one and excluded from keys; exact quantity bases remain marked. FuturesInstrument owns typed LotSize, resolved from the exact immutable series and applied once alongside external booked lots without intermediate rounding. FinancialSwapInstrument marks Discounting; a different choice creates a different instrument while sharing sides. Specialized and common pricing reject policy conflicts. Existing indexed typed-term database lookups remain; persisted canonical-digest lookup is unfinished |
| D110 | Let a simple futures contract be the instrument | Supersedes D87 and the futures-wrapper portion of D109. FuturesContract is a leaf Instrument keyed by the exact futures-series primary key, independent of curve recipe/version and trade quantity. LotSize and settlement method resolve from immutable reference terms. SidedInstrument retains real composition. Explicit pricing bindings hold curve/member and quote policy; typed migration aliases preserve historical UUIDs/events. |
| D111 | Separate shared factors, contractual equivalence and bound valuation work | Floating sides identify the selected curve and contractual observation/averaging/payment configuration; resolved projection aliases have a separate binding identity. Reuse includes complete bindings/context. Different payment dates can distinguish contracts without duplicating commodity factors. Exact market series remain selected factor identities; VaR/covariance and cross-revision forward normalization remain work |
| D112 | Align economic lookup with typed primary/candidate keys | Futures SeriesKey expands to ref_data.futures_series(catalog_id,revision_id,code); primary-key lookup precedes alias retention and verifies full keys on UUID collisions. Fixed-side exact quote reference participates in managed identity as in SQL uniqueness. D112/0020 excludes generated monthly contract aliases from floating economic uniqueness and verifies complete retained projection bindings before reuse. Payment/side/instrument candidate-key lookups remain atomic under publication fencing; hashes cannot bypass exact relationships or authority |
| D113 | Observable derivatives retain their own identity and underlying reference | Options may have market quotes and also reference a future/forward or explicit index/basket as underlying. Contract terms include strike/right/expiry/exercise/settlement/premium style. Measure/numeraire and market-input mode belong to valuation context. An outright option mark implies no inferred underlying exposure. Executable options and their lifecycle remain unimplemented |
| D114 | Separate amount presentation from exact values and make unit conversion explicit | AmountFormat supplies configurable display precision and exact-reference labels; decimal futures price display follows tick scale. Currency amounts, prices, quantities and factors retain their exact raw values for arithmetic, sorting and export. Qualified rational unit paths preserve commodity/basis/version; only an explicit final conversion rounding choice may change the returned quantity. UnitPrice conversion is inverse to quantity conversion, and final cash applies all multipliers before precision enforcement. Supplemental unit catalogs retain their own exact published reference binding and historical visibility |
| D115 | Keep financial amount types at operation boundaries and retain precision on deals/sides | Existing Money/Quantity/UnitPrice types remain the typed foundation; a decimal string alone is not an amount contract. The versioned display default applies until an explicit deal/side role policy is saved. Personal display preferences do not own precision; display formatting remains separate from contractual rounding and economic identity. Profile no longer owns precision. Shared current deal presentation persists separate trade/fixed/floating role policies, independently of financial history and contractual rounding; unsaved power examples retain local controls. Final money display defaults to three places; only money-decimal controls are exposed under collapsed Advanced settings below ordinary trade entry. Other amounts use compact managed formatting, while futures retain tick places |
| D116 | Support explicit total-energy and flat-power quantity bases | Total MWh and flat MW are separate entry choices. A side's delivery rule supplies actual eligible durations, clock/calendar/TOU context and versioned integration. Allocating total energy requires an explicitly selected profile and preserves the total without intermediate rounding drift. Trade holdings remain external. Both modes now have a bounded unsaved preview with rational typed interval energy and exact index-quantity matching; booked side persistence remains work |
| D117 | Trader identifies the original authenticated human booker | Exact scoped workspace membership backs the captured trader identity and name. It is assigned automatically at booking and remains unchanged across amendments, account renames and disabling. The amendment actor remains independently audited. Callers cannot assign another trader; service/agent booking needs a separately supported attribution contract. D129 records UTC booking facts |
| D118 | Maintain party names through immutable scoped revisions | Legal-entity/counterparty editors use the same authorized operations as API clients. Separate party-read/write permissions do not grant trade access. Codes are stable, edits require an expected head and nondecreasing effective time, and exact operation/actor retries retain the original result. Historical views are read-only and exact trade references keep their names. Broader party attributes and deactivation remain work |
| D119 | Normalize futures lots from explicit dated contract terms | Physical/cash settlement and fixed/per-day/per-hour lot bases remain explicit. The execution-P&L v2 contract consumes an immutable typed lot resolution for variable lots. An exchange-published total is authoritative, with an exact series/quantity/source FK and a positive factor; calendar-day integration has a distinct named rule. Never infer nominal month hours, TOU or upstream exposure. Delivery and variation-margin processing remain separate capabilities |
| D120 | Keep exchange examples in an independent authorized namespace | A second local demo uses public product facts, exact sourced contract-size inputs, synthetic admission starts and synthetic observations. It has separate catalogs, workspace/identities, sessions, request-token scope and retained commands; identical business handlers serve both examples. Existing baseline definitions/trades are not repinned or rewritten. Product selection follows the exchange benchmark shortlist, not an asserted live liquidity ranking |
| D121 | Keep quoted basis futures as independent observables with exact settlement references | Regional basis futures retain an exact regional index and matching dated Henry Hub futures series under index-minus-future settlement terms. Direct quotes carry only their selected quote factor; settlement references do not infer live benchmark exposure. Negative and zero basis marks retain their declared quote type. The exact series primary key remains instrument identity; SQL and managed binding enforce authoritative product profiles and quote type. Settlement execution remains unimplemented |
| D122 | Preserve exact unit cash through risk position scaling and enforce current reference authority on raw operations | Unit pricers and execution bases retain ExactMoney until the position result becomes Money. Raw futures/swap writes recheck current reference scope after replay resolution and before reference/calendar reads; discount-default reads also require the selected version to be visible. Accepted control replay remains available under current trade authority |
| D123 | Tailor screens to current permissions, not persona names | Navigation, editing controls and banners follow the permissions the API reports; the backend still authorizes every operation. Readers see published schedules read-only |
| D124 | Serve display names and choice lists from stored data and the validating backend | Curves, rate curves and roles carry stored names; calendars and clocks are versioned reference rows; rule choices (schedule anchors/adjustments/selection, shortcut date roles, identity kinds, power blocks/intervals/labels, rate convention labels) are served by the code that validates them. The browser keeps no lookup tables of business names or codes |
| D125 | Calendar weekend masks use ISO weekday bits | `weekend_mask` bit 0 is Monday through bit 6 Sunday; `calendar_days` rows close (false) or open (true) a date. Recorded as a column comment |
| D126 | Schedules bind an exact reference calendar version | New and edited versions use engine `date_schedule_v2` with an exact-version calendar foreign key; retained `date_schedule_v1` inline calendars stay readable and are never reinterpreted |
| D127 | IANA clock rules must match the installed tzdb release | A rule's declared `tzdb_version` must equal the release read from the installed zoneinfo data; a mismatch or unknown release blocks the calculation |
| D128 | TOU products are authored definitions, not reference data | Edited in Power TOUs as drafts, published by approvers, immutable once published and bound to an exact sealed clock rule. Calculations use each product's latest published version, current inputs only. The preview starts with common ISO peak conventions to verify before settlement |
| D129 | Assign immutable booking facts on the server and compose product editors beneath Trade Terms | `server_booking_utc_v1` retains the original authenticated human workspace member, captured label, persistence timestamp and UTC date. Exact replay precedes stamping. SQL/API reject forged facts; amendments retain the original facts and separate amendment actor. Economic effective time stays distinct. Retained commit-derived timestamps and migration-captured labels have explicit provenance. Widgets share trade terms and product/side presentation; instrument-bound quantities replace the apparent trade total. The current executable operation still supports one instrument binding per trade |
| D130 | Price and shock temporary instrument drafts without booking | Product-only draft operations require an explicit market context, unit-aware quantity and valuation policy. Price returns a retained context; deal risk requires its own capability and deterministic base/up/down repricing of declared live commodity quote factors by one trading tick. Exact rational cash and derivatives preserve daily averaging fractions under `exact_rational_symmetric_deal_repricing_v1`; display rounding is separate. Interest rates are held fixed, factors are bounded to 128, and neither operation writes trade state. Futures report execution P&L/open exposure until settlement PV is implemented |
| D131 | Recheck exact reference scope at definition publication | New TOU and reference-calendar schedule publications require current read access to their retained clock/calendar catalogs inside the raw security-definer boundary. API/RLS draft checks do not replace this authorization. Accepted publication replay returns only the original control ordinal without creating another fact |
| D132 | Private hosted pilot uses invitation-only local accounts | Immutable principal subjects, supported salted password hashes, one-use expiring invitation digests, secure fixed-life cookies and server-side session revocation replace preview personas. Runtime and authentication database logins remain distinct, cannot own application objects and cannot assume each other or the security owner. Browser/session restarts retain installation identity and encrypted data-protection keys. The initial operator invitation is prepared privately; no default account or password is published. The API binds only an explicit private gateway address; an independent pre-DNAT ingress guard restricts its caller, and the database and collector publish no ports |
| D133 | Delivery-price collection is separate from forward marks | The bounded managed worker supports PJM hourly DA/RT LMP and ERCOT hourly DAM / fifteen-minute RT settlement-point prices. Exact source definitions retain unit, location and clock foreign keys; complete native intervals are required before a whole job batch can publish. Immutable operator-published operating-day boundaries come from the managed schedule compiler. Daily UTC scheduling wakes the same worker; per-job schedule switches, explicit windows, request rates, limits, service authority, execution fences and durable outcomes govern collection. No inferred forward curve or upstream exposure is created. Refined by D236 |
| D134 | Collection corrections join the certified knowledge clock | Whole delivery-price batches share the catalog publication gate. Every date-context capture first certifies committed collection batches against retained origin, database identity, timeline, commit tracking and the existing certified watermark. Exact cutoff reads retain context evidence and preserve A-to-B-to-A occurrences. The separate delivery-history operation rejects a bound historical workspace context rather than substituting current reference admissions. A future integrated fixing consumer must pin its selected data explicitly. Refined by D236 |
| D135 | Hosted application updates use attested GitHub Release bundles and a local pull operator | Only the current protected branch head with successful exact-source CI is admitted. Repository, signer workflow, source ref, commit and run attempt are verified without a server GitHub credential. Installed operator code and Compose remain pinned locally; matching schema, migration, private binding and ingress baselines permit image updates only. Preflight is isolated from public promotion; temporary infrastructure failures retry, deterministic failures quarantine, and interrupted promotion requires explicit reconciliation. Retain active/previous owned images; never infer a safe rollback of financial state. D455 and D456 define bounded operator-only repair exceptions |
| D136 | Scheduled jobs can launch agents, and authorized agents can create recurring schedules, temporary jobs and permitted child work | People, UI/API/MCP and agents share validated operations. Distinct management/launch/business capabilities, explicit bounded delegation and current authorization govern every run; service privileges never flow into launched agents. Durable occurrence/attempt identity, retained contexts, aggregate limits, expiry/cancellation and audit lineage follow the [execution contract](architecture.md#111-schedules-temporary-jobs-and-agent-execution). The bounded protocol is described in D140; full agent execution remains work |
| D137 | Use Docker Swarm for deployment and image-based agent/container execution | A trusted controller launches approved, digest-pinned execution profiles for admitted jobs. Agents request work through authorized operations, without Docker management or database access. Swarm resource state is separate from durable business state, fencing, current authority and aggregate budgets; see the [Swarm contract](architecture.md#112-docker-swarm-and-image-based-execution). This adds scheduling/controller processes to P01's initial application/database shape. Implementation and deployment migration/qualification remain work |
| D138 | Implement scheduling as a separately deployable .NET Worker Service in this repository | Reuse managed business/timing/authorization operations over stock PostgreSQL; no Rust scheduler or scheduler database extension is required. The scheduler can run on a separate eligible Swarm node, independently of API restarts. Durable occurrence admission, leases/fencing and recovery support overlapping replicas; node placement or a singleton setting is not a lock. Keep Docker management access in the separate execution controller. This resolves the scheduler implementation choice for D136–D137; the bounded implementation is described in D140 |
| D139 | Provide a shared Jobs & Infrastructure view with ownership-based job controls and separately authorized node maintenance | All authenticated members can open the view, see approved shared status and control their own jobs; administrators with installation-wide job-management authority can control all jobs. Detailed data access stays separately authorized. Node inspection, pause/drain/activate, governed placement and service restarts, plus typed host reboot/Engine restart follow the [maintenance contract](architecture.md#113-infrastructure-administration-and-node-maintenance). Job ownership/management does not grant shared-node control. Durable maintenance, capacity/quorum/stateful gates and uncertain-command reconciliation remain required; the bounded implementation is described in D140 |
| D140 | Bound the first executable automation protocol and retain uncertain compute | Implement explicit UTC once/fixed intervals, owner-wide quotas, current identity/delegation, forced RLS and a separately deployed .NET worker. Approved container profiles pin a single-platform manifest, platform, private network and resource bounds under `bounded_exit_v1`; process completion asserts no financial result. Never replay an admitted uncertain create or release compute reservations from missing history. Availability commands use exact versions and shared launch/maintenance admission; unknown updates require a higher-version observation-preserving fence. Full agent/tool runtime, external stop attestation, host management and real Swarm/deployment qualification remain work; see [automation](automation.md) |
| D141 | Release migration order preserves the installed reference-intake schema before durable execution | Retain immutable migrations 0001–0033 and the exact 0034 reference-import DDL. The durable-job and Swarm schemas follow as 0035 and 0036. Release checks pin retained bytes and unique sequence numbers; restricted import and scheduler executors cannot inherit each other’s authority. Reference intake is a trusted separately managed operation; no source datasets or capture runner are included in this release. Installations using earlier durable-job filenames require explicit reconciliation; automatic schema adoption remains disabled |
| D142 | Page navigation targets less than one second and loads only consumed observations | Measure initial usable application data and every business page separately, including hydrated grids/charts under explicit workload and network conditions. Navigation requests the catalog without observation history; price evaluation explicitly requests selected-frame source versions under unchanged current authorization and historical RLS. Trading and power reads load their explicit frame facts; schedules and unit catalogs need no observations. Existing full workspace inspection remains available. Format displayed result points only. Initial bootstrap may explicitly project fresh navigation permissions for its verified account, consumed once after an exact identity check. Later access refreshes and every business operation reauthorize independently; no shared permission or calculation cache is introduced |
| D143 | Historical visibility uses exact publication lookups and Blotter loads one authorized workspace | Distinct bundle and observation branches use existing publication indexes. Reference visibility joins its exact definition publication directly, retaining both current catalog authorities, certified receipt identity, knowledge prefix/cutoff and half-open effective interval. Volatile PL/pgSQL definer functions retain their ownership and privileges; function-local generic planning reuses plans while current authority is checked on every invocation. Where an exact restrictive visibility policy already invokes the same fresh reference-access guard, its permissive policy omits the duplicate check. Catalog-only and separate quantity restrictions remain; migration 0041 rejects unexpected policy/helper definitions. A combined Blotter operation returns catalog and report under one bound request/context. Navigation explicitly requests a booking directory without enumerating or pricing unused entry contracts. Selecting futures entry reloads both the priced catalog and report together before opening the form; historical requests retain their selected read-only context. The omitted mode preserves the legacy priced-catalog response, and unknown modes are rejected. Existing report operations still reauthorize exports, charts and explicit refreshes. No permission cache or database extension is introduced |
| D144 | Business reference reads follow declared definitions; inspection loads the selected table | Bound business reads retain only the exact reference relationships consumed by their definition bundle, including declared futures basis benchmark relationships. This read closure does not infer pricing dependencies or exposure. Complete reference inspection uses a separate authorized operation and explicit bounded pages; search applies to the selected table. Every request preserves its exact revision and historical context and checks current authority. Legacy full workspace inspection remains available; partial reference responses identify their scope |
| D145 | Portfolio risk calls the book's common valuation contract | Clarifies D10: risk creates immutable factor scenarios and calls `Book.PV(context)` for values by trade/instrument binding, book and currency. Books delegate through trades to `Instrument.PV(context)`; pricing methodology, quantity application, execution bases and lifecycle valuation remain behind that boundary. A common complete dependency declaration lets the valuation planner skip unaffected work and share unit calculations across holdings in the same resolved context (D146). Zero sensitivity does not remove dependencies; missing declarations fail explicitly. The managed portfolio projection now delegates through shared unit values and book-owned holding arithmetic; futures remain explicitly execution P&L until full settlement PV is supported |
| D146 | All instruments have unit-level valuation and all holding quantities remain external | Clarifies D11 and supersedes optional quantity-scaling capability language. A trade stores instrument references with quantities; there is no alternate trade layout. Resolve each shared instrument once per complete context and value it once per scenario across all references. Book/trade valuation applies each external quantity and retains separate binding results. Holding quantity never enters unit pricing or its reuse key. A nonlinear market payoff still obeys this unit contract; incompatible quantity-dependent behavior needs a compatible explicit model rather than an opt-out |
| D147 | Aggregate exact book/unit quantities before summary scenario arithmetic | Book-only risk compiles external quantities and execution costs once per book/unit, retains `ExactQuantity`/`ExactMoney`, and applies shared unit values to those groups. Detailed reports retain separate holdings. Numerical policy `exact_18_fractional_book_repricing_v2` projects only the selected output boundary, allowing exact offsets before bounded output. Futures convention `unprocessed_futures_execution_pnl_risk_v2` validates holdings without precomputing bounded P&L and rejects conflicting pricing bindings for a shared instrument/context. Streaming factor pairs share one base without retaining the full scenario matrix |
| D148 | Instruments report their own market factors through a common method | `Instrument.MarketFactors(UnitValuationContext)` returns an immutable typed `QuoteFactor` list with exact series/use, contract, quote/unit, selected observation and source metadata. Implementers own the declaration; curve consumers may use the context's shared dependency resolver. Books ask each unique instrument once, validate complete pinned factors, then union/deduplicate by factor identity. The risk engine does not inspect product fields or infer exposure. Discovery retains hedged and locally zero-sensitivity dependencies, omits unrelated inputs and gives independent all-in marks no inferred upstream factors. Selected books/portfolios scope the API's suggested list; bump size/convention remain explicit. Current factor discovery covers live commodity quote inputs; rate/volatility/parameter shock families require explicit future contracts |
| D149 | Ship the page assistant in three phases, starting with a local-preview core | Phase 1 ([ai-assistant.md](ai-assistant.md)) runs only under `--local-preview` and is inert under `--hosted-pilot`; phase 2 adds agent notes and phase 3 the hosted baseline. This brings a bounded Milestone 5 slice forward without meeting its acceptance criteria. Phase 3 waits on four undecided gates: retention, approval to enable a provider, per-catalog data scope and API egress control; D192 decides them and runs phase 1 hosted |
| D150 | Allow model-provider vendor names as an exception to the AGENTS.md company-name rule | Anthropic, OpenAI, Google, xAI and Meta and their public API identifiers may appear in source, documentation, fixtures and commit messages. No real token prices ship. Meta is shown but cannot be enabled until its usage fields are confirmed from published documentation |
| D151 | A docked assistant answers page questions and navigates | Agents use the fixed read tools, Navigate and Show card; more tools come later. No tool reads delivery-price data. Cards are application-drawn tables, bar charts, line charts and value tiles; no embedded page views and no agent-written code. Server-sent events, not SignalR, carry the stream |
| D152 | Administer models and agents in Settings › AI; only agent managers create agents | Usage, Models & prices, Providers and Agents tabs. The Agents form follows the mock, with saved drafts and Publish replacing "Test in pop-up"; an unsaved definition never runs. Only `ManageAgents` holders create agents; users pick among agents allowed for their role, and trader, risk analyst and market data editor get `UseAgents`. Model administrators price models through an operator-assigned role holding `ReadMarketData` |
| D153 | Bound phase 1 cost per turn and report the cost of every call | Per-turn limits plus usage and cost by model, user and agent. Answers are completed turns; other turns' cost is a separate line. Usage days use a viewer-picked zone, prefilled from Profile, over half-open ranges (D25). Day-over-day and period P&L comparison is the next slice and monthly spending caps a later one; until caps exist this deviates from the architecture §9 provider budgets and Milestone 5 resource budgets |
| D154 | Re-grant on a provider or model change; replay on the user's own access | A version that changes provider or model needs a new grant, and every grant has a maximum duration. Stored conversation content replays when the asking user can currently read its sources; replay needs no grant |
| D155 | Keep conversation memory and one agent per conversation | Follow-ups send earlier turns as labeled history (ai-assistant.md §7.6). A conversation keeps its agent; the last explicit agent choice is a browser-local preference (D45). A background indicator and an unread History marker show turns that finished while the panel was closed |
| D156 | Agent notes add a common notebook alongside agent notebooks | Phase 2 designs agent notebooks plus one workspace notebook that every agent can read and write. P35 records the proposed note authority; whether agent notebooks are also per user is settled with that design |
| D157 | Keep exchange first-trading facts separate from explicit sample execution eligibility | A date-only source milestone keeps a null event instant. Candidate terms require an exact-version admission, generated-mark provenance, a qualification source and the supported execution convention. Named eligibility rules retain either an exact source instant or the explicitly approved next native-day boundary with its clock offset and tzdb release. SQL independently checks the zone/date offset; managed operations require the installed clock release. Conflicting or absent qualifications fail. Eligibility is a binding/context input, not contract identity or an invented exchange event. Source-series foreign keys record lineage, not proof that all qualified terms equal the source. Official settlement, variation margin and delivery remain unsupported |
| D158 | Supersede the installation-specific restrictions in D157 with versioned futures execution policies and separate installation seeding | Source product/series facts, execution qualification and price provenance are distinct. `futures_execution_policies` binds exact series/implementation to an explicit eligibility bound, permitted price source/role and retained qualification evidence. Date-only qualification retains an offset/tzdb proof checked against the pinned source clock and a bound after the whole source date. Source first-trading instants may remain NULL; an application bound never overwrites an exchange fact or enters instrument identity. Candidate terms can execute under the selected supported policy; placeholders cannot. Synthetic legacy fixtures retain their explicit exact-instant convention. The exchange example contains sourced product facts and generated trader marks, with invented controls confined to tests. Hosted data/scripts remain private installation inputs; no host names, source-locator prefixes or pilot-only policy names enter domain eligibility. Migration 0040 preserves the public 0038/0039 history and converts unambiguous retained admissions without changing source facts or contract keys; schema upgrades still require a qualified release |
| D159 | Resolve job-entry wall clocks in the user's display zone and transport UTC instants | Shared managed time inspection handles DST gaps and repeated clocks. Jobs and infrastructure timestamps reformat after a profile-zone change. Fixed intervals retain elapsed UTC recurrence; display preference does not change that business rule. Date-only booking/delivery facts remain literal dates, and explicitly authored contract clocks retain their own convention. Time inspection is an authenticated formatting utility and does not require market-data authority |
| D160 | Give navigation and trading reads explicit scopes | A distinct typed market-navigation read returns only consumed curve classifications/names, frame summaries and exact revision/context identities under current authority. It never masquerades as a full workspace. Full hydration is explicit, rejects changed identity/selection and precedes pricing/reference presentation. First pricing can include the complete catalog projection from the same bound model read, with catalog observations empty and selected result sources separate; default evaluation and legacy full endpoints remain unchanged. An explicit Blotter directory can skip unused valuation reads only when both raw product revision tables are empty under the bound authorized trading context. Exact sealed bundle/reference visibility, selected observation completeness, view/books and final authority still apply. Any visible revision uses valuation. Both trading workspace catalog modes explicitly consume first/last-trading milestones and exact primary snapshot observations for valuation; requesting the booking directory does not broaden those input reads. They retain the complete catalog/report, required-fact failures and selected historical cutoff. Generic/full metadata reads and supplemental swap correction resolution keep their broader scope. Retained swap projections read each ordered projection row once for both contract and weight arrays (migration 0159), preserving invoker RLS and missing-child refusal. The SQL read retains its dependent join order only within the function, preserving caller settings and function authority. Quote lookup retains its prior join after worker-role qualification exposed excess authorization work in the proposed replacement. Blotter reads select visible latest heads before book scope and term hydration; obsolete and out-of-scope terms do not enter valuation, while editor history remains complete. Only `POST /api/trading/workspace` JSON negotiates gzip (fastest), including HTTPS, after existing request admission; clients that do not accept gzip retain identity transport. Bootstrap and authentication remain outside compression. These projections defer validation of unused economic material rather than inventing financial defaults. Measure first-use hydration and cold API startup separately from warm navigation |
| D161 | Author custom curves as exact, versioned typed graphs with shared backend evaluation | Visual editing, formulas and qualified SQL transformations consume the same graph contract. Sources/calendars/schedules retain exact-version foreign keys. Prompt ranks before price retrieval and rolls at the recorded last-trading cutoff. The selected `ng_balmo` averages complete daily forwards inclusive of context date and month-end at one observation instant; separately quoted BALMO remains a different observable. Historical windows distinguish rolling ranks from a context-locked dated contract and freeze past samples. Means retain exact rational quote units and live primitive lineage. SQL initially means one registered immutable sum/count transformation over supplied scaled-integer panels, with no market-table reads or arbitrary SQL execution. Current implementation and limits are recorded in [custom curves](custom-curves.md); bookable custom indices and historical VaR/covariance remain later work |
| D162 | Select exact market snapshots through a scoped availability calendar | As of remains the market valuation context, separate from effective/knowledge-time controls. Managed operations qualify complete inputs for the chosen curve or full custom graph. Unavailable dates are disabled; no alternative close or partial data is chosen. Displayed days and close times follow the user's time zone while exact snapshot identity, UTC instant and financial business date remain unchanged. Multiple closes or correction versions on a displayed day require explicit selection. Availability is authorized under the selected current or certified historical context and rechecked on use . Refined by D334: a session business day offers one close in force; other closes are history |
| D163 | Publish the homepage source separately from the authenticated workspace | Buildless HTML/CSS/SVG in `site/` are a neutral default page; an installation's own landing content is operator content kept outside the repository (D385). The generic gateway serves exact `/`, `/_landing/site.css` and `/_landing/favicon.svg`; unknown `/_landing/` paths return 404; D382 adds a bounded images folder (D388 removed its films folder). Public files accept GET/HEAD only. Exact `/app` forwards to the application's native `/` with the original query, `/app/` redirects canonically, and only the exact login endpoint rewrites an upstream `Location: /` success to `/app`. Other authentication, assets and API routes remain upstream-protected. API routes keep the API's body limits, 8 MiB for the interval-series revise route (D173) and 32 KiB otherwise, and the gateway answers a larger API body with 413 and the API's `request_too_large` code and message; a change to an API body limit changes the template with it. The revise route therefore takes anonymous bodies of up to 8 MiB at the gateway, buffered before the application authenticates them. Public headers are confined to the public files. Installation paths, upstream addresses and certificates remain explicit private inputs. The image-only release envelope and automatic updater do not install static content or gateway changes; those need separate operator qualification. Owned stock nginx plus a synthetic upstream qualify routing, not real account authentication or a production deployment |
| D164 | Edit display metadata through immutable reference versions and explicitly apply it to current presentation | The first editor covers names, descriptions, unit symbols, contract labels and optional location points. It clones a retained reference revision, limits writable fields and requires a separate reviewed apply operation. Activation proves identical reference keys and non-display values. Edit receipts retain typed foreign keys to original and edited item rows; activation pins the same exact source in its foreign key to the edit. Request identity, actor and workspace scope remain explicit. Pricing references, native observations, market bundles, typed units and booked trades retain their original identities. Current presentation receives a separate display revision; historical contexts show the original metadata and cannot inspect later edit requests. Existing write/seal reference permissions authorize the same operations from UI and API. Financial-term editing and curve/price migration require a separate policy and remain outside this workflow |
| D165 | Resolve swap fixings from exact index observation schedules | Remove the editable first-fixing boundary from new swap entry. A sealed market bundle binds each supported index observation period to its exact quote, source, actual series, dated publication instant and implementation. Pricing projects unresolved observations and consumes exact final `index_fixing` snapshot pins at or after each required publication. Missing due fixings are errors; no forward fallback, skipped dates or changed averaging weights. Actuals are frozen facts with no commodity quote shock. Qualified schedules are installation data, never inferred from curve names, delivery starts, expiry or profile time zones. Existing projection-only sides and their historical identities retain their declared boundary; exact legacy retries remain available but new manual-boundary writes are closed. Payment/settlement state, production index qualification and broader observation-profile authoring remain separate work |
| D166 | Reject ambiguous swap discount defaults on write and on lookup | Refines D94: missing and ambiguous currency defaults are both errors. `currency_discount_default_key` allows one mapping per exact catalog, definition revision, reference catalog/revision, currency, effective instant and publication; a later publication may still replace a mapping at the same instant, consistent with D99. The lookup also raises `swap_discount_ambiguous` when more than one mapping shares the latest instant and publication, rather than choosing by query plan. Migration 0052 stops on retained tied mappings without merging or deleting them |
| D167 | Share saved contract-date rules as exact published versions | The contract-date editor saves durable workspace drafts and separately publishes immutable versions. Each date field is a literal or an exact published schedule version with its occurrence and business-day offset; the UTC last-trading cutoff is explicit and independent of delivery end. Ordered nonoverlapping delivery periods and increasing last-trading instants are required, without assuming last trading precedes delivery. Saving retains an exact certified validation context. Resolving a selected published definition requires an explicit context and current access to its exact schedules and calendars; later symbolic schedule publications cannot rebind it. Publication participates in the existing certified knowledge capture. Request replay retains a command hash and control identity, without a stored full-content response. Session candidates are not imported automatically. The current consumer is the shared date library and resolver; this does not activate exchange contracts, publish price curves or change booked side dates |
| D168 | Manage delivery-price collection schedules alongside automation jobs without conflating their executors | Jobs lists the existing scoped collection jobs separately from automation jobs. A current workspace `ManageJobs` grant permits amending the name, schedule switch and inclusive delivery-day offsets under the registered collector's exact catalog/workspace scope. The registered service, source identities, operator-enabled gate and qualified daily UTC cadence remain fixed. Editing shares the existing collector execution fence and rechecks current caller/service authority after lock waits and before replay. Immutable exact-generation command receipts contain control terms, not cached source or service metadata. The UI retains uncertain requests across reload and denial, validates the returned receipt and offers explicit reconciliation. Collection remains a separate delivery-price operation; it does not publish forward marks or run portfolio valuation |
| D169 | Generate explicitly selected pilot closes and persist whole-book mixed-product risk through fenced jobs | The generated-pilot operation requires an exact retained anchor, selected books and root curves, synthetic source, seed, per-native-leaf clearing-tick bounds, explicit UTC calendar/schedule and versioned valuation policy. It never presents generated marks as official settlement. A registered service uses a dedicated runtime login and short-lived claim-bound context; current service and owner authority fence both publication and calculation. Marks and reports commit separately, and retries reuse each exact occurrence. Futures execution P&L/open risk and swap present value/risk remain separate currency groups. Exact anchored final settlements and published index fixings remain frozen and cannot be omitted or regenerated. The shared black-box adapter uses external quantities, exact model/dependency/discount pins and `exact_rational_portfolio_repricing_v1`; commodity quote shocks hold rate inputs fixed. The legacy interactive futures-only portfolio route and its exact18 policy remain unchanged. This is not variation-margin accounting, historical VaR or a new latency qualification |
| D170 | Price multi-year monthly swaps by composing existing monthly sides with explicit quantity allocation | Managed monthly legs retain one to 1,200 complete contiguous months, exact price/fixing/payment contracts and per-payment discount inputs. Quantity means per month, total allocated equally by month, or total allocated by actual calendar days; the selected basis enters economic identity. Allocations remain rational through side PV, then membership signs and external trade quantities apply once. Shared pricing-binding declarations protect definition reuse. Lookup indexes and one-base quote scenarios retain full immutable context and validation; numerical rounding utilities are shared without moving financial rules out of their modules. The booking/editor and persisted risk API limitations remain explicit in [pricing lookups](pricing-lookups.md) |
| D171 | Connect an explicitly mapped power forward to collected native-interval delivery prices | One exact model/curve/source association feeds the existing certified price-history reader at an explicit cutoff and the shared interval settlement kernel. Current selected TOU/clock/shape terms and exact source/unit relationships are retained; a complete operating day is required. MW applies its explicit shape and actual duration once; already-shaped MWh cannot be shaped or integrated again. The unsaved authorized HTTP operation preserves UTC/DST identities and batch lineage, and does not assert publisher finality, booked cash or payment. See [power preview](power-preview.md#collected-interval-delivery-value). Existing synthetic flat-forward calculations retain their meaning |
| D172 | Price every market bundle from its snapshot's exact pins | Refines D99, D160, D162 and D165. A snapshot names exact observation revisions in every market bundle a valuation reads, including separately sealed swap bundles. A separate bundle uses the revisions its snapshot explicitly selected, otherwise the bundle frame declared for the snapshot's instant. Working frames and their re-reads under an earlier captured context never follow `corrects_id` chains. A correction or another revision reaches valuation only through an operation that creates a new snapshot: an authorized correction, explicit selection of another revision of the same source fact, or a certified context. Only frames a certified context resolves under its explicitly selected `latest_correction` policy follow each unfrozen pin to its latest revision visible at the cutoff; recorded closes stay exact. Separate-bundle corrections and selections are API operations; no screen offers them yet. Closes record main-market pins only, so registration from a snapshot with separate-bundle selections is refused (`close_swap_market_pins`). Previously the separate daily bundle followed every pinned observation to its latest correction on every read, so one snapshot could price differently over time; a recorded close's separate-bundle prices now come from the declared bundle frame for its instant, which the close itself does not record. Main-bundle closes, bookings and retries already stored exact pins and keep their meaning. Which publisher corrections count for settlement remains a revision policy of the settlement definition. The publication-driven settlement design ([settlement plan](settlement-plan.md), P39) keeps this rule: an accepted trade fixing retains its selected pins, and a later vendor correction is a correction candidate, never a silent replacement |
| D173 | Store audited interval series as delta revisions read as of an explicit knowledge time | Implements phase A of P40 ([ppa-design](ppa-design.md) §5; [implementation](implementation.md#audited-interval-series)). A series pins a kind, one exact specification in a sealed reference revision, a clock and a 5, 15, 30 or 60 minute resolution; a capacity-factor forecast, like a multiplicative shape, takes only a dimensionless value specification. Each revision stores only the intervals it sets or withdraws (`null` withdraws), with its actor, a 1 to 500 character reason, its request identity and a commit-certified knowledge time; a read derives each interval from the latest revision known at an explicit, inclusive cutoff, and stored intervals change only at their exact start. A revision holds at most 200,000 intervals: its stored-overlap check and writes hold the shared knowledge gate lock, which blocks every temporal read, while checks of the request alone run before it, and a 701,280-interval append exceeded the 5 s command timeout, so larger imports are several revisions. A read window is bounded by duration, and storage refuses a From or To strictly inside a stored interval of any revision, withdrawn or not (`interval_series_grid`), so no interval is dropped at either end; reads never load the clock, and a whole local day across a half-hour clock change is a window. Only the revise route accepts bodies up to 8 MiB (all others 32 KiB), and a body over its route's limit is `413` `request_too_large`. Reads and writes need read access to the pinned sealed reference revision. Every request member is required and unknown members are refused with `400` `request_format`, so nothing is defaulted. Operations refuse a historical session, storage hides series from one, and reads take an explicit `knownAt`, so current data is never substituted for history. CSV imports never withdraw an interval. A revision expands onto the pinned clock, and an IANA-zone clock requires the installed tzdb release to equal the pinned rule's (D127), so after a tzdata update a series on one cannot be revised until it can be re-pinned (O27); its reads stay available. Owner bindings (curve, asset) wait for the phase B and C consumers. No consumer, historical session mode or fix for the 4,096-contexts-per-catalog limit (O07) exists yet; the measured 20-year workloads and these limits are in the implementation record |
| D174 | Price interval curves from exact marks, block shapes and collected actuals at explicit knowledge times | Implements phase B of P40 ([ppa-design](ppa-design.md) §6; [implementation](implementation.md#interval-prices-curves-and-block-shaping)); refines D173, whose shape series a shaped curve now binds, and D171, whose collected-price source and reader resolve delivered intervals. An interval contract is a forward with an exact UTC interval and its clock labels; it expires at its interval end, so an ended interval's mark is never built. A block curve crosses date-only constituents with all hours or one published TOU version's peak or off-peak window on its delivery profile's clock, grid and holidays; a shaped curve calibrates its blocks' marks onto one shape series, additively or multiplicatively, so each block's duration-weighted mean equals its mark exactly, and blocks must cover a window exactly once. Each price keeps its interval, exact fraction and lineage; six-place display is presentation. A window is compiled once and evaluated per scenario, recalibrating only blocks whose mark, mark lineage or shape values changed. Collected actuals are due by an explicit rule (start or end plus offset); an interval ended at the valuation instant takes an actual known by the cutoff and a live one only an actual known at that instant, so nothing is priced in hindsight; a due actual that is missing is refused, an ended interval before its due time is unresolved with no price, and only a live interval takes its mark; aggregates are explicit duration-weighted means per whole local hour or operating day that keep their native intervals, and cash remains Σ(MWh × price). Marks come from the frame's pins, and a frame selects only intervals live at its valuation instant, so a plain read refuses delivered ones; a window must lie on the curve's intervals throughout. Shapes and actuals are read at an explicit request knowledge time, because a frame's cutoff is its valuation instant, and responses name the knowledge contexts read. Every request member is required, as in D173. Reads need ReadMarketData and refuse a historical session; a curve whose definition cannot resolve is listed as unavailable with its reason. Shaped curves do not resolve against actuals yet, and side consumers, booking and settlement remain phases C and D |
| D175 | Interest-rate curves have no commodity, and the browser presents server classifications | Replaces the synthetic `rates` commodity category, which shared the commodity code space: a commodity coded `rates` would have shared the interest-rate filter value, group and display label. The market-navigation read gives each commodity curve its exact commodity code and label and each interest-rate curve `category: null`; its `rates` market type identifies it. The Market filter lists commodities only; interest-rate curves remain under All markets, the Rates type filter and their own group. Sidebar groups are keyed by commodity or market type and never merge by name. The curve detail, futures tick and rate handling use the directory's classification; the browser's own classification from workspace rows is removed. No backwards compatibility: saved collapsed groups reset, and D176 resets saved Market choices |
| D176 | All markets is the absence of a commodity filter, not a code | The Market filter used `all`, which is also a valid commodity code, so a commodity coded `all` could not be chosen on its own. All markets is now no commodity: `null` in the filter and saved preferences, and the empty option value on the page, which no validated commodity code can equal. The browser preference keeps the Market choice in a new `market` field. No backwards compatibility: Market choices saved in the former `commodity` field are ignored, so those profiles show All markets |
| D177 | Page-assistant tools read the page's exact frame and return every read refusal as a step | Refines P28–P30 and P32 ([ai-assistant.md](ai-assistant.md) §7.1–§7.3, §7.5, §14). A turn's record keeps an As of frame's exact pins (name, observations, frozen observations, curve-contract and swap market selections, latest-correction resolution), from which tool reads rebuild the frame. A read's own refusal of its input returns to the model as a refused step with its code and the page's fixed text, and the turn continues. Custom curves, Interval series and Jobs & Infrastructure are not supported pages, and Read market data reads the pinned frame only. Steps record their operation, input, code, read instant and the accesses their reads ran under; results are stored with cards. Worker writes evaluate the source-access check as a context issued to the turn's agent would, proven equal by a check, while reads still run in an agent context. Navigate follows the read tools, refusing an unissued handle or a page the delegator cannot open as `tool_arguments_invalid`. A call whose tool requests would take the turn past its steps has none run (`limit_tool_steps`) |
| D178 | Nested risk scenarios inherit the shared resolved financial context | The UI header, interactive risk and jobs use the same effective/knowledge environment and pinned market frame. Immutable child layers apply signed absolute parent-relative quote shifts under an explicit rebuild convention. Parent/sibling contexts remain unchanged; risk bumps are centered on the selected stressed parent. Date rolls, new factor families and future regimes need supported typed contracts |
| D179 | Persist complete risk runs with narrow fenced workers | Admission retains actor/delegation, authorization generation, exact context/market/book/observation references, scenario request and managed engine fingerprint. Short transaction-local loading precedes pure calculation; current authority and exclusive lease ownership fence result publication. Recovery retains the manifest, cancellation requires truthful acknowledgment, and workers claim only compatible engine versions |
| D180 | Scale independent risk runs before distributing one run | A PostgreSQL queue admits multiple worker replicas while each worker preserves shared curve/unit pricing across its selected books. An optional Docker Swarm definition places those processes; no hosted deployment is implied. Single-run scenario sharding, distributed reduction and recurring date rules require separate workload and failure evidence |
| D181 | Enforce the existing instrument valuation contract in interactive portfolio risk | Implements D95/D145/D148 through one authorized portfolio materializer and pure scenario calculation, shared by interactive jobs and generated-close reports. `Instrument.Declare` is required; default `Value` calls `PV` and validates the returned instrument and scenario. Generic PV models can return exact cash directly, while side models retain their own schedule/PV and required discount inputs. Futures use their explicit execution-P&L implementation; no full futures PV or synthetic lifecycle schedule is introduced. Holding and book results retain exact rational amounts under the existing rational policy, with separately labeled twelve-place ties-to-even display values. Current futures/swaps can span exact primary/supplemental market partitions; all holding rows survive unrelated shocks with unchanged cash and zero sensitivity. Migration 0074 retains supplemental input relationships through exact foreign keys. The new portfolio routes and convention coexist with legacy futures artifacts. Universal `Instrument.GenerateSchedule`, additional product implementations, factor families and cluster capacity qualification remain work |
| D182 | Prepare connected historical curve graphs and qualify their managed execution before hosted integration | Retain dependency references through primitive quotes, means, weighted baskets, rolling selections, schedule mappings and common instrument PV. Resolve logical bindings under explicit effective/knowledge coordinates into immutable exact versions. Use compact managed adjacency plans, complete dependency declarations, scenario-owned caches and nested additive overlays. Separate primitive quote shifts from calculated-output offsets; support explicit parallel, point/bucket and dated-contract targets. Keep all date, pricing and risk behavior in the backend. The executable prototype and integer graph benchmark do not establish booked custom-index integration, SQL activation, distributed reduction or million-point financial throughput. Volatility and correlation families require separately specified conventions |
| D183 | Connect published managed custom outputs to existing monthly indexed swaps and shared portfolio risk | An optional explicit projection pins the saved curve version, output node/position and selection/implementation policy. Preserve contractual index/fixing/payment rules; due actuals cannot fall back to custom forecasts. Distinct custom bindings have distinct v5 economic identity and deterministic runtime request aliases; v3/v4 encodings remain unchanged. Exact rational projected values pass through shared side/instrument PV and external quantities. Migrations 0076–0077 retain published bindings, graph manifests and per-sample exact observations separately from primary snapshot selections. Rebuild under the same certified financial context with current actor/delegation and worker service authority, then compare the manifest. Managed saved operators within the same source catalog/revision are the baseline; SQL transformations stay panel-only, HTTP shocks remain primitive quote bumps, and no trade-editor picker is added. Database logical activation, daily custom mappings, cross-revision histories, distributed reduction and large financial-workload qualification remain work |
| D184 | Page-assistant reads bind the ask's capture and return the page's values with its display | Refines D177, P29 and P30 ([ai-assistant.md](ai-assistant.md) §7.2, §7.3, §8, §14), decided on the owner's delegation. Working-data reads bind the context the ask captured, as of the turn's frame, and never capture or take lock 730849102; current-only definitions bind no context and are labeled with their read instant. Contract definitions are read with the schedule library under the one bind a request makes, so the page and `market_data.contract_definitions_v1` share that read, keeping §7.3's mapping. Page reports name one id per navigable view from a closed set; ask refuses any other, before admission and writing nothing (`page_report_invalid`), with the parser Read current page dispatches with. A refusal carries the fixed text the server keeps for its code, or one fixed generic sentence, and each operation declares the refusals that mean the page's selection is unavailable (`page_selection_unavailable`). Results show amounts as the page does, under `tool_amount_display_v1`, from the inputs the page starts its display with: a trade as its editor shows it, from its contract's settlement-price increment and the deal's saved formats, read under the agent's context in the read's transaction, and what the page shows by the viewer's own display precision, a preference outside the turn's pins, from the default; one corpus, with those starting inputs, asserts it in the managed and the page's checks. Navigate is not offered until it is built, and a request for a tool not offered is unreadable, keeping its final usage. Reads after a call whose usage is unrecognized or past the input limit run, and the next open ends the turn; the worker checks only the step limit before reading, the database remaining its backstop. A denied read is a refused step, and its publication recheck decides whether the turn continues. Each read is bounded by the runtime set's `ToolRead` (5 s over all its commands) and runs on agent pools of its own (`openetrm-agent-reads`); a read that returns once its turn is to stop is no step, and one its bound stopped fails the turn `limit_elapsed` at the deadline, else `tool_failed`. D245 replaces `ToolRead` with each agent version's time per read and `limit_tool_read` |
| D185 | A turn's stream serves the latest turn, reads every event but pushed text under the replay recheck, and states each ending as the server reads it | Refines P33 ([ai-assistant.md](ai-assistant.md) §7.5, §8, §13, §14). A stream serves its conversation's latest turn only, with a replay window of 256 of that turn's events. Answer text reaches a stream in memory once its publication recheck has committed, which implies the replay recheck at that instant; every other event, a gap and the ending are read in the owner's own request context with the replay recheck, a tool step through a wake and that read. Every event's data says whether the replay recheck hides the turn's answer (`hidden`), and the terminal event whether the answer is `incomplete`; the panel derives neither. Text committed before an access loss may still reach a stream admitted before it, once, within its buffer or a read under way; nothing appended after the loss reaches one. `stream_expired` follows the turn's elapsed limit plus the admission deadline. Admission accepts a GET without Origin, refuses a foreign one and requires `Sec-Fetch-Site: same-origin` and `Sec-Fetch-Mode: cors`. Any of the owner's sessions may stream a turn, replacing its older stream, with no per-session cap; a non-terminal turn's stream may start the worker as an ask does, and a lost generation or shutdown ends it `agent_runtime_unavailable`. A read refused for lost `UseAgents` ends it `access_denied`; any other failed read cuts it without a final event, as a full buffer does. A missing or expired session is `session_ended` on every assistant route. The runtime set's version changes with its stream values. The conversation read shares the stream's event helper and answers byte for byte as before. Stop and mark read stay idempotent without an operation identity |
| D186 | Use one connected curve evaluator, typed weighted recipes and portfolio scenario coordinates end to end | Supersedes the active SQL panel path and the legacy futures-risk HTTP coexistence recorded in D161/D181/D183. Ordinary, basis and custom curves compile connected topology and evaluate through the same graph; source compilation does not price nodes. Preparation explicitly distinguishes base valuation from scenario discovery: base valuation compiles only declared dependencies and their upstream closure, while scenario discovery and retained risk replay preserve the complete admitted quote universe. Missing required prices and fixing obligations still refuse; no inputs are inferred from curve levels. Ordinary base preparation may be shared within one authorized read only for identical data, connection, context, pinned inputs and dependency sets, with every consumer retaining its own fixing admission. Custom recipes, historical contract observations and retained scenario receipts do not use this reuse path. `custom_curve_recipe_v2` adds multiple named source ports with exact member weights and explicit `signed_sum_v1` or `normalized_weighted_mean_v1`. Migration 0080 persists those relationships and refuses existing saved recipes pending explicit reset/rebooking. Migration 0081 requires an explicit archive/reset of all retained old risk jobs, retains each prepared graph manifest and exact scenario axes/resolved points, and anchors runtime recipe coordinates to that manifest. The portfolio operation is the sole portfolio-risk HTTP/job contract, exposing primitive/output coordinates and contract/point/parallel/whole-bucket targets with nested layers. The visual/formula workbench and authorized monthly projection picker transport backend contracts; selection, formulas, dates and arithmetic remain managed. Typed source operations retain 18-place decimal representability; connected combinations/PV retain exact rationals. Logical database activation, daily custom mappings, cross-revision history, new factor families, distributed within-run reduction and financial throughput qualification remain work |
| D187 | Reuse published custom outputs as exact connected panels | Extends D186 with `published_source`, a typed catalog/curve/version/output reference and explicit `all_output_points_v1` selection. Migration 0082 persists normalized exact output-node FKs and checks the complete ancestry under current authority and the certified context. Parent panels preserve graph links, grouping metadata, native sample pins and manifests through preview, monthly booking, nested risk and worker reconstruction. Exact-version DAGs permit older versions of the same logical curve; cycles and paths beyond 32 published-source edges or 256 exact versions reject. Shared ancestors prepare once per operation. Source execution eligibility is explicitly retained separately from risk repricing. Resampling published panels at new dates, arbitrary panel alignment/weights, wider market revisions and performance qualification remain work |
| D188 | Integrate live correction contexts with the common calculation path | Live is an explicit, read-only selected-fact correction policy over fixed effective/valuation/observation coordinates, sources, roles and contracts. Commit-serialized publication heads plus current permission/scope vectors drive identifier-free PostgreSQL wakeups and authorized SSE context summaries. Active screens use existing backend reads; risk and retained jobs pin one admitted generation. Shared graph memo pages advance separately from scenarios; semantic slot matching preserves full financial identities, and unique instrument PVs rerun per frame. Bounded notifications, latest-only browser refresh, visible stale status and explicit server-side pause keep update handling integrated. Migration 0083 adds wakeup triggers/head access; no new financial data table. Broader live quote/time/rolling policies and financial throughput qualification remain work. See [live calculation](live-calculation.md) |
| D189 | Persist complete custom-curve effective timelines and map daily projections by delivery identity | Migration 0084 publishes immutable, optimistic and idempotent timelines of exact published version/output FKs. Certified knowledge selects the latest timeline before resolving its disjoint half-open effective intervals; gaps and empty plans are inactive, without fallback to older plans. Effective preview uses the ordinary graph path and explicit Live intent; booked instruments and retained jobs remain exact. Migration 0085 supports daily calendar arithmetic projections through `exact_delivery_interval_v1` with a null position; monthly scalar policy and identity remain unchanged. Unresolved resets demand exact one-day outputs, shared ancestor demands coalesce before historical sample loading, and only consumed eligible forecasts compile. Actual precedence and full schedule weights remain intact. The UI transports authorized backend contracts. Native activation, cross-revision resampling and financial throughput qualification remain work |
| D190 | Navigate opens a page the assistant reads or a target a read in the turn issued, keeping the turn's pinned context | Refines D177, D184 and P30 ([ai-assistant.md](ai-assistant.md) §7.1, §7.3, §8, §14), decided by the owner on 2026-10-22. A target is a page report plus the pinned context: one of the seven pages the assistant reads; a selection in that page's report form, the input of its read tool for a view it shows, or none for the page as it opens; the turn's knowledge mode, the context its reads bind and its As of frame; whether it is the page, a record or a filter; and a label the server composes. Every read issues its own selection as a filter target, a curve read its curve and a trade read the trade at the exact revision it read as record targets, and the curve directory and Blotter rows issue each curve or trade they list as a record target; there is no separate context kind. Results carry each target as a handle numbered across the turn (`n1`, `n2`, …), within the 500-record and 64 KiB bounds, so read results change and the runtime set becomes `turns_v4`. The worker holds a turn's issued targets in memory, a handle naming its target only once its step is published; only a target Navigate issues is stored, in its event, and no table is added. Navigate (`navigation.target_v1`) takes `page` and `target`, both required and exactly one non-null. A target's page is checked in a request context issued to the agent by the access functions and permissions that page's reads run under: a page that passes records those accesses, which join the source set, and one that fails is `tool_arguments_invalid` and adds nothing to it, departing from the read rule that a bound read's accesses always join, since joining would fail the turn `access_changed`; an unissued handle is `tool_arguments_invalid` too, keeping the input, and the turn continues; a check stopped or failing once bound ends the turn as a read does, recording the instant and accesses it ran under. A handle names its target once the step that issued it is published, so a later request of the same call can name one, and a page target opens its page as it opens at the pinned context, whatever the page's reads hold there. A Navigate step that issued a target is followed, in its transaction and under its publication recheck, by a `navigation` event carrying the step's number and the target, which the replay recheck hides as it hides text (migration 0086, whose database check also requires Navigate's operation and keeps record targets to Curves & prices and the Blotter). Pages without a read tool are not targets. The panel that follows targets, navigation history and Back stay in step 6 |
| D191 | The assistant panel reports exactly what a page shows, moves the page only for a live target it can follow, and keeps a tab's unfinished turn streaming | Refines D45, D185 and D190 ([ai-assistant.md](ai-assistant.md) §7.1, §8, §10.1, §14), decided by the owner on 2026-10-22. Looking at, and the ask that sends it, report the curve directory while Curves & prices shows no curve, the curve on its Prices and Dependencies tabs and its observations on Inputs; power hours on Power TOUs once an As of frame is chosen and TOU products before; Blotter trade rows without their grouping, totals with it, and the Blotter's risk results as the unsupported `blotter_risk`. An open trade's dialog is modal, so while Looking at names the trade at its revision nothing can be asked until it closes. The panel does not send once the page has changed since Looking at showed it. Only a navigation event that arrives live, on the stream the tab's own ask opened, moves the page, and only while the panel is open on an idle page with no dialog open, when the target keeps the knowledge and As of frame the page shows and nothing on the page is unsaved; several move in order, each with its notice and Back. Any other target, replayed after a reload, read in History, sent to a stream resumed or opened again, or held, shows its notice with Go, which first selects the target's context: working data at its frame, or its retained view selected again by id through `market/context/retained`, exactly as captured and never a new capture. A working-data target changes context when a historical view, an unapplied historical selection or another frame is selected; a retained one when its view is not the selected one or its frame differs. Unsaved means, on the page being left, edits the person made in a trade booking or amendment form or in the party, reference display, contract-date or Schedules forms, or a request whose outcome is unconfirmed; on such a page Go and Back first say so and act when asked again. Back, kept in the tab's memory for each move, including one that failed once it had changed the page, restores the page, what it showed in report form and its context; a reload forgets it, and a move from an unapplied historical selection, which Go discards, has none. A tab keeps its stream while its conversation's turn is unfinished, with the panel closed too, and a gap in the stream's sequences reads the turn again; a turn ending while the panel is closed lights the launcher and stays unread in History until the open panel shows the conversation and marks it read. Nothing polls: other tabs learn of it from History. An ask whose outcome is unconfirmed stays, through reloads and other conversations, until Retry sends it again or Discard forgets it. Consent shows the §7.1 sentence, its date the grant's end in the person's zone, the version's grant days from the moment Allow grants it; Allow grants that version and sends the question again under a new request identity. The usage line gives tokens by dimension, `unknown` where any call's count is unknown, and each currency's exact recorded cost named by its reference code, `unpriced` where a call has no price, without rounding. Answers are drawn from text nodes: paragraphs, bulleted and numbered lists, emphasis, strong, and inline and fenced code, a line over 2,000 characters staying text; links, images, tables and markup stay literal. Step lines name the tool and, for a refusal or failure, why in plain words, a withheld earlier turn has a line of its own, and no identifier is shown. The panel's width and the last explicit agent choice are browser-local preferences; a reopened conversation chooses the version its last question used while that is listed, otherwise its agent's only listed version. `assistant/agents` names each vendor. No migration |
| D192 | Run the page assistant under `--hosted-pilot`, bound to the account's sign-in session | Supersedes P37 and decides the four hosted gates D149 left open ([ai-assistant.md](ai-assistant.md) §11, §13, §14), decided by the owner on 2026-10-22. Hosted mode maps the assistant, stream and Settings › AI routes and `market/context/retained`, and runs the worker, provider client and agent pools on the installation's runtime and authenticator logins; the signed-in account takes a preview profile's place. An application session belongs to the sign-in session it was opened under, names itself to the database by that session's digest and ends no later than it, and one opened under an earlier sign-in is not used again. Migration 0087 makes the database refuse a hosted ask (`turn_input`) whose binding names another sign-in session or ends after the one its request context was issued for, and cancels a sign-in session's turns `session_ended` in the transaction that revokes it, which signing out, a password reset and disabling the account or its membership do; signing out ends its streams at once and a stream reading after a revocation elsewhere is refused `session_ended`. Providers are enabled in Settings › AI alone, by the access administrator after recording terms and attesting, with no installation-level vendor list. `host.json` requires `credentialKeyFile` and `credentialRetryKeyFile`, two private files that `tools/provision_hosted.py` writes, or its `--credential-keys` mode for an existing installation, so no person handles them; custody checks are the preview's. Earlier images refuse the two fields, so an operator adds them after the previous API's last start. Conversations are kept (O11). An agent reads its workspace's one market and one reference catalog through the tools its version switches on (O22); O28 records per-catalog choice. Model requests reach only a provider's fixed endpoint, a turn's once it is enabled and Test's once it is attested, or the loopback `OPENETRM_PROVIDER_CHECK_ENDPOINT` that owned checks set and a deployment refuses in a serving API; the host firewall allows the API container outbound TCP 443 and DNS only, and every deployment verifies that fence and the bridge it names. One serving process holds the worker generation; a deploy candidate refuses agent work while it does, and multi-process leases stay later. The API's pools hold at most 46 connections and the database allows 80. The gateway is unchanged. The owner qualifies a vendor live before anyone else gets the launcher, and O09 closes only for that vendor. D153's spending rules are unchanged |
| D193 | Combine computed panels with explicit weights and exact delivery alignment; agent preparation hands off an unpriced draft through shared operations | Refines D161, D177, D186–187 and D190–192. `weighted_panels` retains typed decimal weights on exact named edges; signed sums and normalized nonnegative means require identical complete unique delivery sets and price units. Different declared historical windows preserve their own exact sample evidence; no resampling, conversion or position matching is inferred. Guided composition supports up to 30 ingredients within 32 authoring nodes; advanced graphs use the same backend contract. Preparation bounds cumulative sample references at 50,000 before expansion and visits shared formula objects once. Migrations 0088–0089 retain normalized weights and permit read-only `read_custom_curves` / `prepare_custom_curve`; runtime set `turns_v5` adds their versioned contracts and a server-issued proposal kind pointing to a successful step in its own turn. Replay access records every transitive reference catalog, including calendars of exact older schedule versions. Current owner Review revalidates the original pin and source authority, opens an unpriced draft under the current header and protects unsaved edits. It never auto-navigates, changes the header or grants agent writes/risk execution (D260 later permits one agent write, a custom-curve draft). Ordinary Preview/Save/Publish use existing operations and human permissions. Existing declarations without panel weights retain their canonical bytes. Exact schedule references use their own certified publication/effective coverage after symbolic successors, with current calendar authority; the active schedule library remains separate. Historical resampling, unit conversion, volatility/correlation and production performance qualification remain separate work |

| D194 | Opt-in final-settlement anchors and explicit live balance blocks share interval-price resolution | Accepted for phase C slice 1. `freeze_final_settlement_v1` admits only exact final-contract-settlement observations from the declared source, observed at or after expiry and eligible under the selected market and certified knowledge cutoffs; live cells additionally require the final to be learned by valuation. Missing or ineligible finals fail; no last-mark fallback is inferred. Shaped frozen-anchor cells are modeled, never hourly actuals or qualified period fixings, and explicitly report missing live market-risk coverage. Selected live balance constituents calibrate over their complete declared product periods; collected actuals replace cells unchanged. Overlapping eligible live anchors in the same product are refused. Collected-source compatibility is extracted without weakening the existing currency, outright quote, multiplier, quantity, commodity, location, exact-reference and provider-clock restrictions. Existing live-only curves and swap fixing semantics remain unchanged. Implementation qualification is recorded separately; no PPA booking or settlement capability is implied. |
| D195 | Exact PPA reference bindings, anniversary factors, bounded meter estimates and aggregate capacity normalization | Accepted for phase C slice 2. Assets, effective versions, location assignments and quantity sources retain sealed definition and exact reference pins. Anniversary-step escalation/degradation uses explicit non-February-29 bases and exact rational powers; unsupported bases fail. Meter deadlines are explicit versioned UTC interval-end offsets of 0–129600 elapsed minutes; at or after the deadline, missing meters fail under both pending-actual policies. Earlier estimates require the selected forecast and remain estimated; certified later corrections can update delivered quantities, never live forecasts with meters. Multi-asset energy sums one whole-asset contribution per declared asset and divides once by the sum of those same assets' effective MW bases; zero contributions retain their denominator, missing contributions fail. Accreditation is a numerator over the same capacity basis. Contract profiles remain per contract MW. Forecast adjustments and stage conversions apply once. Remaining P40 wording retains explicit physical value dates, location adjustments, collected actual eligibility, current-session boundaries and later settlement/execution gates. R1–R3 remain open; this decision grants no partial-period entitlement or cross-revision binding policy. |
| D196 | Delivery-coverage valuation, whole-month capacity pricing and explicit outstanding-value measures | Accepted for phase C slice 3. Bindings select half-open native delivery coverage while retaining the instrument term, later payments and certificate holdings. Unit reuse requires exact instrument, coverage and request context; full side values are not reused solely by side ID. Capacity uses complete operating months, exact daily accredited-MW/basis sums converted under mw_day_per_operating_day_v1, with one assignment per asset/location component for the complete pricing month; partial-month entitlement and intra-month price assignment splits are refused. D94 discounting is explicit in identity. ValueExcludingOverdue sums not-yet-due PV and current vintage holding value; overdue known and estimated cash remain separately visible without PV and make CompletePv unavailable. Delivered value stays separate; estimates retain their state, and scenario-frozen excluded amounts can change in a new certified valuation context. All 12 accepted cases govern verification. D197 subsequently settles R3; no later booking or settlement implementation is inferred. |
| D197 | Exact binding revisions and bounded single-bundle PPA valuation | Accepted R3 policy, including ten acceptance cases; durable booking and bounded base-valuation admission are implemented in slice 4. Bindings retain exact instrument, definition and associated reference pins, original delivery economics, payments and holdings. All retained bindings of one trade must use its original bundle; an incompatible amendment fails atomically. Different trades in one book may retain different historical bundles, but the bounded consumer admits one explicitly selected bundle for the complete requested position set. Any incompatible binding refuses the entire valuation/risk/close operation without omission, re-pinning, inferred equivalence or successful partial totals. Definition incompatibility has primary code ppa_definition_revision; otherwise incompatible references use ppa_reference_revision, with both reasons retained when applicable. Authorized diagnostics identify the selected scope and affected pins in deterministic trade/binding order; current authorization precedes disclosure. Explicit supported subsets retain their exact scope and cannot masquerade as whole-book results. Ended delivery does not discard overdue amounts or retained holdings. Cross-revision frames, equivalence, factor alignment and aggregation remain unsupported. R1/C7 economics remain unchanged. D199 adds the guided UI; D200 adds read-only existing-close risk and persisted valuation receipts. Settlement remains outside this implementation. |
| D198 | Bound the durable PPA API without changing economic contracts | Migration 0092 stores typed exact terms and immutable revision coverage. The current consumer admits 8 memberships, 100 assets and 256 bindings; terms span at most 360 hourly or 120 quarter-hour months. Separate ceilings are 2,000,000 evaluated schedule rows across unique instrument/coverage units, 4,000,000 quantity-preparation contributions, 35,136 returned native rows over at most 12 explicit detail months, 8 MiB serialized UTF-8 response and a 20-second request deadline. Preparation counts selected native intervals per declared asset, or capacity operating-day contributions, independently of output rows. Repeated bindings may reuse computation but count separately against returned detail. The 32 KiB request-body limit remains. Inputs and current authority are checked before result disclosure; no cross-request economic cache is introduced. Eligible sealed bundles establish knowledge of exact referenced TOU versions; standalone unproven versions refuse with ppa_tou_knowledge. Unsupported whole-book consumers refuse retained PPA positions instead of omitting them. |

| D199 | Guided PPA authoring and bounded authorized inspection | Slice 5 presents the installed capability catalog over the existing booking, amendment, termination and base-valuation operations. The browser preserves exact strings and server classifications; it performs no financial arithmetic. A request explicitly selects its market bundle, certified knowledge cutoff and pending-actuals policy. Directory reads admit the complete selected book scope before returning pages of at most 64 trades. Native inspection selects one trade, binding, side and original month, returns at most 128 rows per page, and retains D198's full-operation work, deadline and response limits. Migration 0093 supplies current-known authoring choices eligible at the selected frame effective instant and the trusted historical binding projection, without changing row security or writes. Historical binding inspection is available to authorized readers, independently of private actor-owned operation recovery. The guided form requires review of current terms before submitting and preserves an uncertain operation's exact identity and payload across reloads within its actor/workspace browser session. Changed terms, context or detail selection invalidate displayed evidence. No economic policy, risk consumer or settlement operation is added. |

| D200 | Read-only existing-close book risk with durable admission and worker gates | Migration 0094 adds close_book_risk_v1 with an existing close, complete selected books, certified admission context, trading publication head, valuation-instant PPA cutoff, explicit economic policies and resolved native bumps pinned across retries. Current authority and live worker fences remain mandatory at reads and publication. Every retained binding must fit the selected exact bundle and supported valuation implementation; refusal never returns partial totals. Typed report receipts retain PPA inputs and separate known and estimated overdue balances; held certificates retain vintage-mark sensitivity. Bound admission reads immutable headers through a dedicated NOLOGIN/NOBYPASSRLS metadata-helper owner inheriting runtime policies; its metadata-only current-read exception preserves scoped/reference/additional restrictive policies and ordinary historical raw-table denial. Runtime roles cannot assume that helper role. Admission bounds PPA work at 2,000,000,000 row-scenario evaluations over unique covered units and their affected factor scenarios, and 4,096 factors; existing schedule/preparation bounds remain. Legacy claim signatures never admit the new operation and refuse generated_pilot_close_v1 occurrences containing PPA positions. Existing job/run identities remain unchanged. Existing-close execution writes its report and valuation receipts only, never market facts or knowledge certification. Existing-close calculation now uses shared portfolio preparation and connected risk execution, retaining its native-only admission and report contract; the separate close pricing engine is removed. Generated-close cutover and settlement remain separately scoped future work. |
| D201 | Renewable existing-close ownership and atomic completion | Migration 0095 renews only close_book_risk_v1 claims using a separate scheduler connection at one third of the explicitly configured 5–120 second lease. Database time after lock waits, current service/owner/delegator authority, exact worker/login/fence, unexpired ownership, job expiry and the original overall deadline govern every renewal. Expired or replaced ownership cannot revive. Admission pins and attempts are unchanged by renewal. Preparation uses a live nonlocking claim guard; immutable CPU valuation holds no database transaction. Fresh bound publication atomically writes the validated complete report and terminal success, with the publication queue acquired before ownership rows. Unknown commit acknowledgements are reconciled against the exact committed occurrence under current authority. Success-first cancellation returns the completed outcome without changing state, including a pre-completion observed version; command-key conflicts and authorization remain enforced. Generated-close and other legacy workers retain their existing contracts. |
| D202 | Accept the bounded monthly gross fixed-strike settlement specification and implement only shared meter-finality evidence | [SP1–SP9](ppa-settlement-spec.md) are accepted only for explicitly opted-in bounded fixed-strike contracts: stable lineage/occurrence ownership, separately verified meter heads, whole-occurrence exact aggregation and two-decimal ties-to-even rounding, immutable acceptance, cumulative rounded correction deltas at original due terms, distinct controlling-principal exact-action approval with explicit expiry up to 24 hours, financial idempotency and disjoint valuation ownership. This policy acceptance does not authorize cash implementation or opt in existing bookings. [Migration 0096](meter-finality.md) implements only immutable exact-reading final/suspended/withdrawn heads, certified temporal reads, scoped verification authority without default grants and idempotent publication. Global S1, gas, cash determinations, obligations, payments and workers remain open. |
| D203 | Bounded power payment-lineage planning and monthly gross preview | The narrower power-only sequence is accepted. [Migration 0097 and the preview](settlement-preview.md) retain immutable explicit original/successor payment mappings, select one certified trade head, build its complete native contribution manifest and consume only explicitly final meter heads. Exact original MW, strikes and due terms aggregate once per canonical occurrence under accepted SP1–SP9. Authorized bounded HTTP operations return component evidence and nonbinding proposal pins; missing, withdrawn, conflicting or incompatible inputs refuse the whole result. This adds no approvals, accepted cash, claims, obligations, payments, workers or gas. Global S1/S2 remain open. |
| D204 | PPA MVP scope reset and exact draft break-even pricing | The MVP includes settlement calculations, model break-even pricing and the existing-editor graphical workbench. Settlement approvals, accepted-cash accounting, payments, reversals and automated correction adjustments are deferred; no separate approval workflow or persisted proposed/executed state is a pricing prerequisite. Contract amendments remain distinct from versioned market/meter corrections. The [bounded draft solver](ppa-break-even.md) holds every other input fixed, solves one explicit flat strike using two exact engine evaluations, and returns its scope, sensitivity, rounded quote residual and complete temporal receipt. Graphical values and aggregation remain server-owned. |
| D206 | Numeric blotter columns and managed row/column pivots share typed report measures | Quantity, prices, execution P&L and PV render numeric values with separate unit/currency columns. Grid comparison filters and sorting preserve exact decimal/rational strings. The backend supplies additive quantity/cash totals and explicit price minimum, maximum and unweighted arithmetic mean; means require `arithmetic_price_mean_to_even_18_v1`. Exact quantity/currency references and price multipliers partition cells. Saved layout version 4 retains rows, columns, measures, linked bar/line/heatmap choices and the desk's row grouping. It is the only version: a layout saved in an earlier version is not migrated, is listed as unavailable and must be saved again. Charts use the same retained financial context and backend grouped values; approximate coordinates position pixels while tooltips/export retain exact values. Charts represent the selected report scope before local grid filters. Subtotals, grand totals across axes and cell drill-through remain work |
| D207 | Swaps compose fixed/floating or floating/floating sides with explicit spreads and reviewed par entry | Extends D14 and refines D04, D97, D165, D172 and D183. Floating/floating uses two independently selected sides with opposite explicit coefficients and an explicit fixed spread on each floating side, including zero. Each side retains its exact index, fixing schedule, projection source, quote unit, delivery and payment rule. Spread is applied once to each resolved reset before schedule aggregation; floating definition v6 retains the new term while absent spreads preserve v3/v4/v5 canonical encodings. Blank fixed price requires an explicit `par_fixed_price_to_even_v1` precision/tie policy; Price solves from connected side PV and fixed-side discounting, displays the concrete rate for review, and Risk/booking use that fixed rate. Explicit zero is a fixed quote. Migration 0101 retains exact side membership, spreads, per-slot fixing evidence and generated/existing-close discount relationships, preserving renewable publication fencing and PPA receipts. Retries preserve their original outcome and recheck current source authority. Published custom projections remain explicit on either side; no index, spread, source or financial fallback is inferred |
| D219 | The Blotter is the default trading page and opens on the newest close under the rules recorded here | Decided by the owner ([blotter-desk.md](blotter-desk.md), Opening on the newest close); builds on D162 and takes D217's latest instant. Accounts that can read trades open on the Blotter, others on Curves & prices. Pages that read As of start from the authorized availability calendar (`market/dates`), read for the whole workspace in the person's display zone; its newest date (`maxDate`) holds its latest close. The uniquely latest close is selected and the As-of control shows **Latest close**. Several closes at that instant, such as a close and its corrected version, open the calendar on their date and select nothing (D162). Choosing another close replaces the badge with **Selected close**; any close at the latest instant reads **Latest close**, whoever chose it, and an earlier close of the same date does not. A reload, a switch of demo user and a return to working data start from the newest close again, and the page that is showing reads it; a session does not remember a chosen close, so the badge always says which applies. Knowledge mode is unchanged: working data at current knowledge, and a historical or live view selects no close by itself. When the calendar's latest close becomes later than it was when the close shown was selected, the control shows **Newer close available**, whoever selected that close: a button that selects the newer close, or asks when several closes share its instant. A close selected with no later close since stays **Selected close**. Availability is read again when a page opens, after a correction is saved or the display time zone changes, and when the window regains focus, never on a timer, and the close never changes without a click. The As of control and its badge sit in the shared page header, beside a collapsed knowledge-cutoff control whose summary names the knowledge in use and whose expanded content holds its explanation and live corrections (D217). No schema, API or permission change . Refined by D334: a session business day offers one close in force; other closes are history |
| D220 | Trading reads report positions that cannot be valued at the selected close, with structured reasons; totals exclude them and say so | Decided by the owner ([blotter-desk.md](blotter-desk.md), Positions the close cannot value). Trading workspace, Blotter and pivot reads, with the futures holdings and futures Blotter reads they share, return every position in scope. A position whose valuation at the selected close fails with exactly `source_expired` or `missing_observation` stays in the read with that code as `unavailableReason`; its mark, execution P&L and PV are null, never zero, and its booked facts are unchanged. The backend owns this list; every other failure, including authorization, context, scope and catalog consistency, still fails the read. PV, execution P&L and curve-price statistics add valued positions only and are null where none is valued; trade counts, lots, quantity and execution- and fixed-price statistics count every position, because they are booked facts. Each pivot group, futures book total and report states `unvaluedPositions`, the distinct trades it leaves out. The Blotter shows **Not valued** with the reason in plain words in a position's value cells. Every valuation total excludes such positions and says so: summary tiles, group subtotals, pivots, charts and exports. A portfolio risk run, its catalog and its queued jobs leave out each position whose valuation at the run's base (unshocked) close fails with one of those codes, the same positions and reasons the Blotter reports, and list them as `excludedPositions`, each with the book it is held in; no holding row or total includes them. A queued run leaves out exactly what its submission left out. Any other failure, including one under a shock or stress, still fails the run, and generated pilot close reports still fail whole. The desk's batched curve read follows the same rule per contract: a contract the pinned inputs cannot price with exactly one of those codes has no price and states the code as its `unavailableReason`, while the curve's other contracts keep their prices. A curve the pinned data cannot read at all states, as the curve's `unavailableReason` with no unit or points, the code its own price read raises (`missing_curve` for a rate curve, which has no contract prices), and does not fail the other curves of the request; authorization, pin, context, request-format and catalog-consistency failures still fail the whole request. The pivot conventions keep their meaning for fully valued scopes. Response fields and a retained job-frame entry only; no schema or permission change |
| D221 | Trade entry and amendment move from modal dialogs into the Blotter's side panel. Refines D191: the page report names the panel's position and mode, and the risk lens state | Decided by the owner ([blotter-desk.md](blotter-desk.md), Side panel). Amend puts the position's form in the panel's Terms tab in place of its read view, with the amendment reason and effective time as before, for the position's own binding or instrument. An earlier revision of the trade can be of another binding, which an amendment of the instrument gives a trade: it is read as it is, names its instrument, and cannot be amended from the position. The amend dialogs are gone, and so is D191's rule that nothing can be asked of the assistant while a trade is open. New trades are entered in the same panel: New trade opens it on a Future | Swap switch with neither chosen, and reads nothing until the person chooses a product, whose form then takes the panel's form part with its Price before booking, the draft valuation with the curve of each market the draft is for and its delivery period marked, drawn from the desk's own read of its curves when the desk holds the curve and from one read of it otherwise. New trade follows the backend: it is offered only where the backend's `canBook` allows booking, a historical view, a live view (which says it is live) and an account without Book Trade permission are told why in words under the toolbar, and no field opens there. A new trade starts empty. A product whose read fails leaves the panel on the Future | Swap choice with the failure said. A booked trade, or one Check status finds committed, appears selected in the grid with the panel on its position, and when a row search or column filter hides its row the table says so and offers to clear the filter; a booking whose outcome is not known is kept in the retained card and its form is not offered again, and a booking or an amendment the backend refused keeps its form and the edits in it, with the reason, to be corrected. What a person types or chooses in the form is an edit, a date chosen in a calendar or applied from the date lookup included, and every way out of the form inside the page asks first, in the panel and before the page is busy: switching to another position or mode, closing the panel or the form, replacing the form's revision, a new read of the Blotter (Save preferences included), a move to another page (the sidebar, Open curve, New trade for a PPA), another As of date, another context, user or live selection, signing out, another market example, and changes in the header's time controls. Revealing those controls alone does not discard edits (D217). A close that is chosen is applied only once the person agrees: the As of select, which every read and command takes its close from, stays on the close the Blotter shows while the question is open, and so do the calendar and the offer of a newer close. Keeping the form puts back what the person had changed, the time controls' inputs exactly and the example select, and over a route of the profile dialog says what was not done. A reload, closing the tab and going back are asked about by the browser while the panel holds the form of an amendment or of a new trade with edits, and the assistant's own moves ask through its Go anyway, after which the forms are given up with the page. A chart's image export that fails reports the error and leaves the Blotter as it is, unless the failure is a denial of access, which clears it as it does for every read. When an amendment is sent or reconciled the panel follows the trade by its id to the binding the amendment produced, which its receipt names, on its Terms, and says so when that is another binding, or that the trade is not in the read at it. A live correction (D188) reads an open panel again unless it holds edits, which it leaves alone, and clears a risk run with the note "Risk results cleared · live corrections changed the inputs"; the note stays if the read then fails. The risk report is the panel's Risk report mode, whose setup's choices and sizes are edits like a form's: a correction, and a settlement record, read it again at the new inputs, so that a run is always made at the inputs on screen, carrying a setup's choices over and naming what the new catalog no longer offers; no live view can book, so no new-trade form is held while corrections arrive. Amend is offered to an account that may amend, and the panel says why when it is not; for a revision that cannot be amended it says why once the editor has been read, and before that Amend opens the form read-only. Every retained trade request, a booking or an amendment of a future or a swap, is shown in a card that names the request, and the trade of an amendment, with its Check status and Retry: in the panel, on whatever tab or form it shows, and on the page while the panel is closed. A swap's read-only Terms show its valuation and schedules. Looking at and the ask's page report name the trade the panel shows, at the revision the Blotter holds or, while its form is open, the one the form shows, or the new trade it holds, by its product, or by none while no product is chosen (`blotter_new_trade`, `blotter_new_future`, `blotter_new_swap`: three more ids of the assistant's closed set of page reports, none of which the assistant reads); a target for a trade is refused in a pivot, the view the Blotter has applied, in words that name the Individual trades view, and a target for another revision than the Blotter holds says which way it differs. History lists every revision with its instrument and facts, each price in the unit of its own contract (the position's contract in the position's unit, whether or not the editor's catalog holds it) and each quantity in the unit of its own index, said to be unavailable when the catalog does not hold it. The page report states the risk lens as D222 records. Presentation and page-report change only; the assistant's closed set of page reports gains three ids for a new trade, and there is no schema or permission change |
| D222 | Risk reports come back inline: run bar, Values/Risk lens, risk tile and panel detail. Shock sizes are explicit per price unit | Decided by the owner ([blotter-desk.md](blotter-desk.md), Risk report inline). A run's results are shown in the desk and no longer in the side panel, whose Risk report mode keeps the setup, Run now, Queue as job, the retained job history and the work each part's calculation did. A run bar above the tiles states what ran: the report and its size for each price unit, which held prices or curves it does not shock, how many factors it shocked, the close, the knowledge it was read at and when it ran, or how its queued jobs stand; Edit shocks opens the Risk report mode on the run's choices, Export downloads every part's report read again under current authority, and Clear takes the run off the desk. The trade rows get a Values \| Risk lens, which turns to Risk when a run's results first arrive: Risk shows each position's shock, size and unit, its up and down changes with small diverging bars on one scale per currency, and its delta in its unit. A factor moves a position when its up or down change is not zero; a position several factors move shows **n shocks**, and its panel's Risk tab, which says its results come from the risk run on the desk and points to the Risk report, lists each factor with its base, up and down values, changes, delta and gamma, each with its exact amount. Nothing is added across factors, parts or positions: the risk tile shows the largest move in each currency, picked by exact comparison of magnitudes, which position and factor it is, the number of factors, and each position's own largest move as a small bar; the long and short chart becomes **Change if each contract moves up**, a bar for each position one factor moves at its up change, naming the positions several factors move and those none moves. Missing results are never facts: while a part of the run has no results, as it failed or was refused, its submission has no known outcome or the job history no longer lists it, a position no shock with results moves is **Not known**, with the part and why, in the lens, the chart and the tile, never not moved, the chart and the tile say "No known move" when no shock with results moves a position, the tile calls its largest move the largest known one, the run bar and the tile state how many shocks are known, of how many the run ran when that is stated, and a part the job history no longer lists is said to be missing from it. The tile and a position's Risk tab state a run whose results are refused, with why, and one no part of which has results, and the tile says when a run moves no position. The run bar, the tile, the chart and the lens's book headers say what the run leaves out (D220), by the run's own list and the book it names for each position; a row the run leaves out says so with its own reason. Pivot views have no lens: the run bar points to Export, and to the trade rows and a position's Risk tab, which show a run made on trade rows. Results are drawn against the positions only for the read they were run at: the same market context, the same close, by its time and by the frame each part's report names, as every close of one date in a historical view shares the view's context, and the same books and portfolios, which every queued job states; anything else, or a run that does not state its books, is made elsewhere, stated by the run bar with its captured coordinates and exported. A queued run is shown once none of its parts is under way, and its positions, valued and left out, must be those of the read. Every new read of the Blotter clears a run, each read at current knowledge being made at a context of its own: a change of close, context or book scope with the note "Risk results cleared · the close or books changed", any other new read (Refresh, another Display or pivot, the Blotter opened again) with "Risk results cleared · the Blotter was read again", and a change of account with none, whether or not the run has results; a live correction and a settlement record keep their own notes (D221). The parts of a queued run made in parts state the run with each part: the job's retained frame holds the run's identity, the part and the part count, and every queued job's frame the books and portfolios its run was asked for, as chosen; the job store admits each part once, every part of a run at one retained context and one close, for one scope, with one part count, serializing a run's parts sent at once, and every job read states its job's run, or none, its scope and how many shocks it asked for; the job history lists a run as one entry, also after a reload. The page report names the lens: trade rows under the Risk lens are `blotter_risk_lens`, one more id of the assistant's closed set of page reports, which the assistant does not read; the panel's risk report, a new trade and a position it shows are reported first. Shock sizes are entered per price unit and none is built in (blotter-desk.md, Risk report inline). A run for one position alone is not built: the portfolio risk request, its catalog and retained jobs scope a run by books only. Migration 0113 adds an index, a trigger and the run, scope and shock count of each job read, with no table change; the closed set gains one page id; no permission change |
| D223 | Desk money totals add present value and execution P&L across quantity units within one exact currency and instrument type; measures, instrument types and currencies are never added together; quantity measures stay partitioned by quantity specification (D98) | Decided by the owner ([blotter-desk.md](blotter-desk.md), Desk layout, Summary tiles: one row per currency inside a tile, never added across currencies); refines D98 and D206 for money measures. A pivot that also partitions by quantity specification never states one Swap PV or one futures execution P&L for a currency held in several quantity units, and the browser may not add amounts. A second pivot convention, `trading_blotter_money_totals_v1`, partitions by the view's dimensions, the exact instrument type and the exact currency reference only, not by quantity specification or price multiplier, and still by definition revision when a dimension names a market or contract; under either convention such a group states its `definitionRevisionId`, so two groups of one market are never indistinguishable. It accepts only `presentValue`, `executionPnl` and `tradeCount`; quantity, lots and every price statistic are refused with `blotter_view`. A group states `instrumentType`, `currency`, `currencyReference`, its dimension fields, its measures and `unvaluedPositions`, and no unit, quantity specification or price unit. PV and execution P&L add the valued positions of the group as exact money of its one currency (D220) and are null, never zero, where none is valued or the measure does not apply to the instrument type; `tradeCount` counts every distinct trade of the group. `trading_blotter_totals_v1` is unchanged and keeps D98's partitions. `trading/blotter`, the workspace view and each of its summaries accept either convention, with the summary limits unchanged. Response contract only; no schema or permission change |
| D231 | Prices over time use KLineChart; cross-sections by delivery period stay on ECharts | Decided by the owner (2026-10-26), who asked for it; the design is [markets-desk.md](markets-desk.md). `klinecharts` 10.0.3 (Apache-2.0, no runtime dependencies) draws a contract's price history on Curves & prices and interval prices on Delivery prices through one module, `time-chart.ts`. Forward curves and custom-curve previews are cross-sections by delivery period, not time, and keep the shared ECharts component, which preserves gaps. A point without a price is a gap: no line, bridge or zero is drawn across it, and an isolated priced point is a dot. The application draws adjacent server values through the library’s custom indicator renderer, including a single two-point segment that the library’s native indicator renderer omits. Resizing retains user zoom; Fit chart explicitly restores the full extent. Hover shows the exact backend decimal string. Colors, fonts and grid come from the CSS tokens. Drawing tools (horizontal line, trend line, ray, text note) are unsaved presentation state and the toolbar says so |
| D232 | Chart overlays are computed by the server from a versioned catalog under an exact rational policy | Decided in the markets desk design ([markets-desk.md](markets-desk.md)), under the owner's delegation (2026-10-26). `GET analytics/overlays` lists the catalog: `simple_moving_average_v1`, `exponential_moving_average_v1` (the recurrence uses the previously reported rounded value and is seeded by the rounded simple mean of the first window; it restarts its seed after a gap) and `rolling_range_v1` (highest and lowest). The window is required, 2 to 250; a request carries at most 4 overlays; a missing, out-of-range or unknown parameter is an `overlay_parameter` refusal, never a default. Arithmetic is exact signed rational, rounded half to even at 18 decimal places under `exact_rational_half_even_18_v1`, which each response names with the definition version. A window holding a missing point has no value and the reason `window_incomplete`; nothing is bridged. The series holds at most 35,136 points (one year of half-hour intervals) in plain ASCII decimals at ordered instants, else an `overlay_input` refusal. The history read states the series charted as `chart`, one point per instant under D237; samples at one instant that differ make it a conflict, returned with status 200 and no `overlays`, and the browser draws only `chart`. Bollinger bands and any overlay needing a square root wait for an explicit irrational-number policy |
| D233 | Curve summaries come from the backend; the front contract is the first priced contract in delivery order | Decided in the markets desk design ([markets-desk.md](markets-desk.md)), under the owner's delegation (2026-10-26). `market/curve-shapes` and `evaluate` return the contract count, the front contract and price (rates: maturities, first maturity, first zero rate, day count) so the browser neither counts points nor reads the first one. The front is the first contract in delivery order that the selected close prices. A curve with none has `front` null and an availability reason: `no_remaining_contracts` when the close leaves no contract to price, `no_priced_contract` when contracts remain but none has a price. The Curves & prices board reads the summaries in batches of 64 at the selected close and states why a card cannot be priced; the close is never substituted (D162) |
| D234 | Delivery prices opens on a backend-chosen selection and its statistics are backend fields | Decided in the markets desk design ([markets-desk.md](markets-desk.md)), under the owner's delegation (2026-10-26). The catalog returns `opening:{sourceId,fromDate,throughDate,policy:'newest_available_delivery_day_v1'}`: the source with the newest available delivery day, ties broken by source name then identity. The page opens on it with a **Newest delivery day** badge, which becomes **Selected range** once a filter, date or cutoff changes; a catalog without an opening says there are no delivery prices yet. The browser chooses no source or day. The period read adds `summary` (interval count and missing intervals, low and high with instants, time-weighted average over published intervals, latest knowledge instant used) under the D232 rational policy, and `chart`, one point per expected interval of its operating days with the reason `not_published_at_cutoff` for an unpublished interval. The catalog adds a `collection` summary. Overlays on the period read run over those points; a period holding rows outside its expected intervals is refused as `power_period_interval` rather than charted |
| D235 | Custom curves asks before discarding unsaved edits | Decided in the markets desk design ([markets-desk.md](markets-desk.md)), under the owner's delegation (2026-10-26). The question uses the Blotter's leave path and the `beforeunload` guard, and asks only on moves that discard the edits: another page, a changed historical context or return to working data, an account switch or sign-out, another example, and in the page another library entry, New curve, a template or Reload library. A change of close keeps the graph (D162) and asks only when an effective-version timeline is unpublished. Saving preferences and following live never ask. A request with an unconfirmed outcome is retained across a move and is not an unsaved edit. Preview and Save wait, naming what is missing, while a contract connection lacks its contract, output position or weight |
| D236 | Delivery-price collection publishes only changed intervals | Refines D133 and D134 under D238 (migration 0118). A successful attempt must still cover every interval of its operating days, so completeness is checked per attempt and the published union at any cutoff is complete. Its batch holds only the intervals whose end, numeric price or provider revision differ from the latest recorded batch for that interval; an attempt with no such interval succeeds and publishes no batch. A changed provider revision with an equal price is a new revision. Numeric equality decides sameness, and the first recorded text is kept. Each attempt's changes are one batch with one receipt, so no reader sees part of an attempt |
| D237 | History reads resolve versions under an explicit revision policy | Decided by the owner (2026-10-26). Refines D172 for history reads only; valuation, snapshots and recorded closes keep exact pins. A history request must name `exact_snapshot_pins_v1` (each frame's exact pins, as before) or `as_known_at_cutoff_v1`; a missing or unknown policy is a `history_revision_policy` refusal, never a default. The cutoff policy follows each pin's correction chain, with the certified-context resolver, to the latest revision recorded at or before the read's bitemporal knowledge cutoff: the selected context's own instant, which the response echoes as `knowledgeCutoff` (`knowledgeBasis` `selected_context`), or current knowledge for working data (`knowledgeCutoff` null, `knowledgeBasis` `current_knowledge`). A revision recorded after the cutoff is invisible, and a request body never supplies a different cutoff. Samples at one instant that are then identical collapse to one (D238); different ones are a `history_conflict` refusal naming the instant. Each point carries its observation identities and `knownAt`, the latest certified publication instant among them (null while uncertified). Superseded versions stay reachable in Price sources |
| D238 | Every write is idempotent; a changed value is a new revision with its own knowledge time | Decided by the owner (2026-10-26). Recording an existing fact (same business key, value and effective time) returns the existing record instead of adding a row, for imports, scrapes, collection jobs, closes and retried commands; retried commands carry a request id and receive their first outcome. A different value for the same business key is a new revision, never an overwrite, and reads resolve revisions by knowledge time under an explicit policy, never by row or insertion order. Recorded in AGENTS.md so every database operation follows it |
| D245 | Each agent version sets its time per read | Decided by the owner (2026-10-27). Replaces `ToolRead` (D184) with `readSeconds`, 1 to 30 seconds and not above the time per turn (migration 0120); a read past it ends the turn `limit_tool_read`, enforced by the API and by the database |
| D246 | The Blotter lists a PPA booked under other reference or definition versions than the selected close as not valued; whole-book consumers still refuse | Decided by the owner (2026-10-27). Refines D220 for the Blotter only. Trading workspace, Blotter and pivot reads list each PPA trade with a binding booked under other definition or reference versions than the selected market data, with `unavailableReason` `other_definition_versions`, null value fields and its booked facts stated under its own versions; valuation totals leave it out and count it in `unvaluedPositions`. Close risk, portfolio risk and generated pilot closes still refuse the whole scope with `pilot_close_inputs`. Response values only; no schema or permission change |
| D247 | Answers draw pipe tables as tables of text cells | Decided by the owner (2026-10-27). Refines D191 (§10.1). A header row, a separator row and rows of the header's width become a table built from text nodes, with emphasis and code in cells; any other pipe text stays literal. HTML, links and images stay literal text and URLs are not linked. Front end only |
| D249 | Each agent version sets its history window | Decided by the owner (2026-10-27). A turn sends at most its version's latest `historyTurns` earlier turns, 0 to 1,000, enforced by the API and the database, and records those it sends; withholding applies within the window. Versions saved earlier take 1,000 (migration 0121), which a conversation already longer refuses. The input-token limit still applies |
| D250 | The page assistant reads PPA bookings through Read trades; PPA bookings is not a Navigate page | Decided under the owner's delegation (2026-10-27). Refines D184, D190 and D191. An inspected PPA is reported as Read trades' trade view of it (`trades.trade_v1`, instrument type `ppa`); a listed book as the new `ppa_book` view of exactly one book (`trades.ppa_book_v1`), the page's own directory read of the whole book at the turn's pin, rechecking the book's scope, refused `result_too_large` above 64 trades, listing the page's columns. Both capture no context, run under the Blotter's accesses and permissions and bind the pinned context, cutoff and frame, not the page's own market inputs and cutoff, which Looking at says. PPA bookings and the targets its reads issue are not opened by Navigate (`tool_arguments_invalid`), since the database's navigation targets do not list it. No migration, runtime-set or permission change |
| D251 | Saved Blotter views can be listed in the sidebar; PPA bookings has no sidebar entry | Decided by the owner (2026-10-28). Saved views are layout version 5, which adds `sidebar` (true or false), set by Show in the sidebar when a view is saved; earlier layouts are not migrated. The sidebar lists a person's flagged views under the Blotter and opens one as choosing it in the Blotter does. PPA bookings stays a Trading page opened from New trade; a person who wants a PPA list saves a Blotter view of PPAs and lists it. No migration or permission change |
| D252 | The Blotter lists a PPA the selected market data cannot price as not valued; one such PPA no longer refuses the whole read | Decided under the owner's delegation (2026-10-28). Refines D246. When the PPAs of a Blotter read cannot be priced together because the market data has no price for part of some delivery (`interval_block_coverage`, `interval_curve_coverage`, `interval_actual_missing`, or a frame without a needed projection), the trades concerned are listed whole as not valued with `unpriced_delivery` and the rest are priced together as before. The owner amendment of 2026-10-29 also lists missing or unsupported retained schedules as `needs_rebooking`, keeping affected complete totals unavailable. Corrupt content and authority failures still refuse the read. An interval no period block covers is now `interval_block_coverage`, apart from overlapping blocks (`interval_block_partition`). Whole-book consumers keep refusing. No migration or permission change |
| D253 | One side model: a Side is its parameters for the whole term, generates a schedule of rows, and reads row values from the calculation graph | Decided by the owner (2026-10-28); local implementation trial in progress, qualification pending. No side is made of other sides; `FixedSide` and `FloatingSide` price payments for swaps and PPAs alike, with PPA-only price sides removed; physical delivery sides stay their own family. `Side.GenerateSchedule()` builds one `ScheduleRow` per period or interval for the whole term, holding graph references, not values; a shock to the graph changes exactly the rows that read it. `Side.PV` sums its evaluated rows and `Instrument.PV` sums coefficient × side PV. Amended the same day: every `SidedInstrument` follows the model (futures stay leaf instruments, D110), and a position's detail opens under its Blotter row (superseded by D272: the details are a docked pane and the inline expansion is removed), showing each side's evaluated schedule. Amended by D258: rows are its logical rows, and PV and the Blotter sum named roots and contributions only. Refines D04 and D84 |
| D256 | A turn's pinned As of frame may hold up to 256 KiB | Decided by the owner (2026-10-27). Migration 0122 raises `assistant.pin_turn`'s bound on a frame's pin JSON from 64 KiB to 256 KiB (262,144 bytes); nothing else changes. It applies over 0072's definition or one already identical to its own, as the hosted pilot's has been since its hotfix. |
| D257 | A period-contract price node returns the selected settlement index's published fixing once due, and a side may override its curve's settlement index | Decided by the owner (2026-10-28); local implementation trial in progress, qualification pending. For date-only period-contract observations (swaps and PPA period curves; interval curves are unchanged), each `FloatingSide` index price term (D253) states its settlement selection: the curve's declared single-index target, or a different named override index, never defaulted. The price node returns the bound projection before the selected index's fixing instant and that index's published final fixing, selected under the market cutoff, at or after it; between expiry and the fixing instant it is refused as today. Node dependencies follow the resolved context, so a due node depends only on its fixing. An override projects from the curve's forward marks as the recorded no-basis choice `forward_curve_no_basis_v1`, labelled in receipts and risk. The swap spread becomes the price term's adder. Refines D165 and D253; consistent with D32 and D37 |
| D258 | Persist each booked side's complete schedule and load it for valuation | Decided by the owner (2026-10-28); local implementation trial in progress, qualification pending. Refines D253 and D195. Booking retains every logical row of a side's pricing (observations, applications, averages, quantity steps, amounts, discount and valuation steps) with explicit roles and named output roots, ordered named edges and typed exact-version bindings. The tables are immutable, published and readable only under `temporal_read`, and valuation finds a schedule through the trade revision visible at its cutoff. Rows define how values are obtained; evaluated values are valuation results. Large schedules stage unpublished and publish in one short fenced, idempotent transaction (D238). Obligation rows keep occurrence keys and digests across amendments of later periods. Normalization becomes a shared specification on the side, and cross-side inputs are typed ports. Valuation refuses rather than regenerates; drafts are transient. Amended for the local trial: stock PostgreSQL retains native calculations as compact vector operations with exact grids and cell identities, rather than separate arithmetic records per interval; scalar dated operations share the contract. Physical layout follows measurement. Within one authorized PPA preparation, exact side identities and retained manifests may share an immutable runtime adapter; every instrument still admits its own membership and sibling bindings, and current source/header authority is rechecked. Market variables and position lifecycle remain valuation inputs |
| D259 | The backend names each curve's kind (`curve_kinds_v1`); Curve builder and Curves & prices show it as a labelled icon | Decided 2026-10-29; its icons and colours approved by the owner, and `interest_rate` added under the owner's delegation. Kinds let a person tell market, relationship and synthetic curves apart at a glance; a colour is never the only signal, since each kind also has an icon shape and a text label, and its colours on the app's dark theme are those of D383. A custom curve's kind follows its output step: `observation_formula` when it reads a `contract_observations` node directly or through a `weighted_panels` node that node feeds (D391); otherwise `weighted_blend` from `weighted_panels`/`weighted_contracts`; `rolling_average` for `mean` over `dates` on a `prior_calendar`/`prior_business` sequence; `balance_of_month` for `mean` over `contracts` on `balance_month` dates; `prompt_contract` for a single relative `positions` selection; anything else, a pass-through included, is `custom`, never a guess. A market curve's kind follows its rule: `market_settlement` or `trader_mark` by direct role (the schema requires one of the two for a direct curve), `basis_spread` for `Add`, `scaled` for `ScaleAdd`; a stored interest-rate curve is `interest_rate`. The kind is derived at read time from the exact definition, never stored, and returned with saved curves, sources, published sources and the navigation directory with `kindsVersion`. The browser draws only what it is sent and refuses an unknown code or version. Graph cards additionally label their backend output type with a distinct icon (curve, contract selection, dates, price panel or curve output); individual exact members are labelled dated contracts. Object type and financial curve kind remain separate presentation dimensions. No migration or permission change |
| D260 | The page assistant may save a custom-curve draft for the person; this supersedes D193's "never grants agent writes" for that one tool | Decided 2026-10-29; [details](#d260--the-page-assistant-saves-custom-curve-drafts). Migration 0128 lays the database groundwork: `save_custom_curve_draft` needs `ReadMarketData` and `WriteMarketDefinitions`, the agent writes under its own `DraftCustomCurves` with its delegator's current `WriteMarketDefinitions` and only the curve version it claimed for a step of its turn, each draft generation records who saved it (a person, or the assistant with its turn and step), `security.custom_curve_agent_writable` limits the assistant to a new curve or a draft whose latest generation it saved in the same conversation, and a `draft` navigation target opens a successful save step of its own turn. The tool ships in runtime set `turns_v9` and records its successful step in the draft's own transaction; Curve builder shows **Saved by assistant** from the saver. The assistant never publishes, changes activations or overwrites a person's draft |
| D261 | Resolve contract selectors at each observation fixing instant and retain concrete dated contracts in booked schedules | An exact contract or an explicit zero-based prompt offset and roll rule is an authoring input. Each observation selects against its own explicit fixing instant and pinned contract definitions. Booking must materialize the actual dated contract reference for every observation; later valuation consumes those references without rerunning prompt selection. Observation periods, contract delivery periods, exchange expiry and roll boundaries remain distinct. A futures curve supplies the selected dated contract's daily exchange settlement for each observation, then its official final settlement after expiry once published. It never silently substitutes the last live mark or a different index; a different settlement source requires an explicit curve configuration. Missing coverage blocks booking; labels never supply dates. The local scheduled-swap source variant retains exact dated futures observations and samples their daily/final prices through the connected graph. Its first API consumer requires explicit full-month daily arithmetic observations, source history policy and compatible side/curve final-carry rules. Migrations 0131–0132 retain authoring and executable source relationships separately from market evidence. The scheduled ticket now sends explicit clock and selector terms to backend observation generation and retains the returned receipt; ambiguous/nonexistent local times and fixing after payment refuse. Migration 0133 retains source sample manifests for interactive and queued risk, including distinct current fixed and live uses of the same observation. Financial settlement requires due, final source observations and retains determined cash independently of later source availability. Automated-close source-evidence persistence and broader source combinations remain pending; see [the scenario matrix](observation-price-scenarios.md). |
| D262 | Component history retains raw prices and contract roll jumps | The read-only `raw_component_history_v1` contract samples supported selections through the existing managed evaluator. Each-sample binding resolves canonical contracts per date; context binding and exact weighted mappings remain fixed. Explicit date-window choices, exact saved references, knowledge cutoff and strict missing-observation refusal apply. No back adjustment, inferred roll policy or browser analytics. Coverage and remaining work are recorded in [custom curves](custom-curves.md#raw-component-history) |
| D263 | A reference display edit is saved and applied in one reviewed step that needs both `WriteReferenceData` and `SealReferenceData` | Decided 2026-10-30. `POST /reference/commit` runs `security.save_reference_display_edit` then `security.apply_reference_display` in one transaction under one operation id; the route holds `WriteReferenceData` and the apply function enforces `SealReferenceData`, so a person holding only one of them cannot edit and any refusal (denied, invalid, stale `expectedVersion`, conflicting retry) leaves no unapplied draft. An exact retry replays both first outcomes (D238); the same id with different values is `reference_conflict`. Confirming the listed changed fields before committing replaces the separate apply review; `reference/save` and `reference/apply` are removed. No seeded role holds both permissions; an administrator assigns both roles to people who edit labels. History lists one item's latest 20 applied display versions (a futures product's include its contracts' label edits), newest first, with the time, the workspace member who authored the edit (by current display name) and its changed fields, and says when earlier versions exist; it is read by `security.reference_display_history` (migration 0130), the only SQL change, which in working data refuses anyone holding neither `WriteReferenceData` nor `SealReferenceData`, so the API and the database apply the same rule and readers see no History. A commit whose values the current display version already holds writes nothing and returns that version (D238); because it records nothing, not even its request id, a retry of it after a later commit is refused with `reference_conflict` rather than replaying the no-op answer. The display overlay scoped to the original exact reference version is retained, and financial reference rows are still never rewritten. Display editing already covers every category with a name or label column; `calendar_days.description` stays read-only because those rows have no code key. `GET /reference/futures-product` returns the same `referenceDisplay` as the category read |
| D264 | Cut over executable entry points to current explicit contracts and remove obsolete compatibility paths | Decided by the owner (2026-10-30). Retire superseded pricing conventions, command shapes and source-policy fallbacks instead of maintaining executable compatibility. Old records or requests that lack current explicit terms must refuse; never reinterpret or rewrite their economics silently. Current fixtures and entry points must state their supported version and policies. Historical migration files and immutable records may remain for reproducibility and audit without remaining executable through retired writers or pricing readers. Shared pricing replaces duplicate consumer implementations. Each removal requires current-path checks and explicit obsolete-input refusal checks; this decision does not establish that every compatibility path has already been removed. |
| D265 | The Market Dashboard page keeps one account-owned layout of Board or Morning widgets | Decided 2026-10-30. Migration 0139 stores one layout per account and workspace in `presentation.dashboard_layouts`, readable and writable under `ReadMarketData` through row security like the Blotter's saved views. Switching between the Board and Morning arrangements rearranges the same widgets, so each widget carries both a board position and a morning section. A layout is current-only presentation state: it names curves, contracts and definitions, never prices, dates, marks or figures, and holds at most 32 widgets in 24,000 bytes of version 1 JSON. Saves are idempotent by request id (D238): a retry returns its first outcome and a reused id with a different layout is `dashboard_request_conflict`. A stale expected version is `dashboard_layout_conflict` and loses nothing. A refused save records nothing against its request id, so a retry of it is evaluated again; a stale version can never become current again, so the retry is refused the same way. The Board places a widget by its stored box; the page moves and sizes it one column or row at a time within the twelve-column grid and the stored bounds, and saves the result as any other layout edit |
| D266 | A saved risk run definition holds exact books, a preset and one explicit size per price unit, in immutable versions | Decided 2026-10-30. Migration 0140 stores each account's definitions in `risk.run_definitions`, with immutable `risk.run_definition_versions`, `risk.run_definition_books` (exact foreign keys to `trading.books`) and `risk.run_definition_sizes`, readable and writable only by the owner under `RunScenario`; saving also needs trading access to the catalog and every book. The preset is `held_contracts` or `held_curves`, mirroring the Blotter's "Shock every held contract" and "Parallel shift"; it is only stored here and the backend resolves it to targets when a definition runs, so no target, price or figure is saved. A size is a positive plain decimal for one price unit, named by the exact currency and quantity-specification references and the quote multiplier a `PriceUnit` holds, as foreign keys into reference data; no display string identifies a unit and no size has a default. Revising saves the next version against an expected version; a stale one is `risk_definition_conflict` and loses nothing. Saves are idempotent by request id (D238): a retry returns its first outcome and a reused id with other terms is `risk_definition_request_conflict`. Run now (`POST /api/risk/definitions/{id}/run`) runs one exact version at an exact retained context: it rechecks under current authority that every book of the version is readable there, resolves the preset to the risk catalog's own held targets in the catalog's order (`heldContractTargets` or `heldCurveTargets`), bumps each by the version's size for its exact price unit under the catalog's bump convention, pricing and numerical policies, and queues the bumps in parts of at most `PortfolioRiskPreview.MaxHoldingsBumps` (sixteen, the most one holdings request takes) through the ordinary job admission, one job per part of one run (D222); more bumps than `RiskJobRun.MaxParts` parts take is `risk_definition_targets` before anything is queued. A held price unit without a size is `risk_definition_size`, a preset with no held target is `risk_definition_targets` and a context that is not retained is `risk_job_context`; each queues nothing, since the run is one transaction. `risk.definition_runs` records each run's definition version and context and `risk.definition_run_jobs` the job of each part. Runs share the definitions' request replay, so a retried run returns its first run and jobs. A refused save or run records nothing against its request id, so a retry of it is evaluated again under the state and authority current then; the page releases a request id on any known refusal and never retries one. A version's `saved_at` is the database clock when it was saved, shown to the person and never used as a knowledge time. Every risk catalog scenario target states its exact `priceUnit` (currency and quantity-specification references and multiplier, the shape a definition's sizes use) beside its display `unit` label, so a size is keyed by the same unit Run now resolves it by and no client matches labels |
| D267 | A definition's run is known at a cutoff only through certified commit receipts; its latest completed run is chosen by valuation time | Decided 2026-10-30. Row timestamps written before commit (`definition_runs.created_at`, `risk.jobs.finished_at`) never decide visibility at a knowledge cutoff (context.md §5). Migration 0141 publishes a run's creation and each of its parts reaching `completed`, `failed` or `cancelled` in `risk.definition_run_publications` (publication order and transaction id, with the part's terminal state), and certifies each commit time into immutable `risk.definition_run_receipts` when a context is captured, exactly as pilot reports are (0057); a risk worker never certifies. Publishing takes the knowledge publication lock (730849102) in deferred constraint triggers, so a transaction holds it only while it commits: Run now (`POST /api/risk/definitions/{id}/run`), and, only for jobs that are parts of a definition's run, the worker paths `risk.finish` (completed or failed), `risk.acknowledge_cancel` and the authority-changed failure in `risk.claim`, and the user's `risk.cancel` of a queued part. The lock is what keeps commit order and publication order equal and keeps a commit out of an already certified interval; other risk jobs take no new lock and keep their behavior. `POST /api/risk/definitions/{id}/latest` reads, at the view's context, the runs whose creation receipt is known by its cutoff, and a part's terminal state only from a receipt known by then: a run is completed when every part's known state is `completed`, so a run still queued or running, or one that finished after the cutoff, is neither completed nor incomplete and is not shown. The latest is the completed run with the greatest valuation time at or before the selected close's instant (`frame.At`, the valuation instant every part is admitted at); two or more at that time are 409 `risk_run_tie` listing each with its version, valuation time and known time (the latest of its creation and part receipts), with the definition's name and latest version; the read then takes a `runId` that must be one of those tied runs at the read's own context, shown with state `chosen`, and any other run id is `risk_run_choice`. Every shown run states `valuedBefore`, so a chosen run valued before the close says so too. Nothing about a choice is stored. `incomplete` names the newest run later than the one shown, by valuation time and then when its creation became known, that has a failed or cancelled part; `newer` (state `newer_available`) is stated only in current knowledge, for a completed run valued after the close. A shown run valued before the close has state `earlier_close`, so it is never called the latest for that close. With no completed run the state is `none`, still with `newer` and `incomplete`. Every answer names the definition's name and latest version, and the trading read states the context it used, captured from current knowledge in working data or the selected historical one. The definition's version books are rechecked at the context and each part is read through the job read under current authority. Never resolved by row or insertion order |
| D268 | Stream the Blotter valuation as newline-delimited frames from one shared run | Decided 2026-10-30. `POST /api/trading/workspace/stream` accepts the `trading/workspace` context, view, booking-catalog and summaries members (unknown members rejected, no `progressive`) and answers `application/x-ndjson`: one `start` frame carrying the position count, context, as-of and rights, then `rows` frames of complete rows with a cumulative `valued` count, then exactly one terminal `complete` or `error`. Anything refusable before valuation is an ordinary HTTP error before the first line. Totals, group summaries, evaluated contracts, work counts and the booking catalog appear only in `complete`, computed from the full row set by the shared projection, and never as partial sums. `start` and every rows frame re-check, on the run's own connection before they are written, trading and market read access, the session's profile and, when hosted, its sign-in session (`security.require_hosted_session`, the check `WithIdentity` makes around every operation); `complete` is written only after the final recheck under the session gate. A refusal before `start` is an ordinary HTTP error; a lost right after it ends the stream with `error`. Sign-out and access revocations lock the security epoch, so they wait for the run's read transaction and are refused at the final recheck; a grant whose term ends, or a sign-in session that expires or is revoked without the epoch, ends the stream at the next frame. Frames are written inside that read transaction, so a reader that stops reading holds the epoch row `FOR SHARE` while a write waits, for at most the 15-second request deadline. A deadline that has passed when `complete` is due is written as an `error` frame; a `complete` already begun is written whole. The session gate is not held while valuing. A client abort stops the run and writes nothing further; failures after the stream has started are written as an `error` frame using the shared API error mapping. Rows equal `trading/workspace` rows for the same pinned inputs, and a position that cannot be valued stays a row with its `unavailableReason` under D220 and D252, unchanged. Units per product: futures together, financial and heat-rate swaps per trade, PPAs per trade after the single shared `PpaPortfolio.Prepare`. No schema, permission or fixture-catalog change. Streaming improves time to first rows, not the slowest trade's own cost. The initial trade view adopts the stream under D276; refreshes and pivot views retain the `progressive` whole-workspace read. See [verification](verification.md#streamed-blotter-valuation-2026-10-30). |
| D269 | Admit physical gas through independent retained delivery and cash schedules | Local implementation, 2026-10-30. The v4 command references pipeline, zone, delivery point and product independently of dates. The existing versioned location master and commodity applicability own these references; typed memberships qualify the path. An explicit mapping supplies a curve whose market location may differ from the physical point. A bounded future-delivery profile uses exact path/product/curve/clock assignments, fixed contractual quantities, fixed consideration and optional volumetric fee. The shared retained graph and executable program remain booking authority; final admission proves graph correspondence to typed terms. Booked execution loads stored instructions without regeneration. Unsupported operational terms reject. The dedicated ticket previews, books and reopens trades through the same authorized API. Buy/sell belongs on the physical membership; this template still admits one physical side. Shared pipeline/product valuation groups and explicit point assignments resolve the curve and additive price adjustments. Dated direct-meter references attribute contractual schedule rows and validate unsubmitted instruction preparation. Configured effective-period usage tariffs supply an independently directed fee Side and remain pinned at booking. The gas delivery setup editor authors immutable snapshots over exact existing masters, validates their resolution/coverage and publishes under market-definition authority. Migration 0143 adds a commit-certified setup stream and exact authored point/meter relationships. Each v4 booking pins its setup while curve definitions/observations retain their original identities; current configuration cannot rebind a saved trade. Price adjustments, physical fuel and payable tariffs are separate contracts; broader transport rates, actuals and meter aggregation remain unsupported. The fixed-quantity composition increment admits one to four physical memberships and up to four independently directed fixed-price cash/fee memberships, with explicit receipt/delivery/fuel quantity links. Exact positive membership ratios normalize retained unit programs; migration 0144 validates and stores each relationship while preserving direct booked loading and original setup pins. Transport rights, splits, operational quantity ports and ordered paths remain separate gates in the [field contract](physical-gas-field-contract.md#reference-identifiers-valuation-and-composition). Park-and-loan and swing rights are required future gas profiles: [their gates](physical-commodity-test-plan.md#park-and-loan-and-swing-rights) cover trade-owned return balances, independently linked physical/cash schedules, elections and remaining-rights valuation; they are not enabled by this slice. The common Blotter and exact position reads include gas contractual PV and retained terms. Gas instrument identity is its immutable position binding; aggregate receipt/delivery quantity is deliberately absent. Future, Swap, PPA and Physical gas entry share one panel using existing native product operations and actor-scoped uncertain-command recovery. Operational quantities open from the gas position without changing its booked schedule. D287 subsequently replaces the gas risk exclusion with the common retained PV/factor path; operational valuation and automated closes remain unsupported. See [physical gas](physical-gas-side.md) for implemented limits and verification. |
| D271 | The Blotter's page report states which of its panes are open and whether it is popped out; Read current page carries it | Decided 2026-10-31 under the owner's delegation (the owner asked for the agent woven throughout the Blotter, 2026-10-30) ([blotter-workbench.md](blotter-workbench.md), Shared operations). Refines D191 and D221. On `blotter` and the `blotter_*` pages the report may carry exactly `"layout":{"pane":{"details","charts"},"poppedOut"}`, three flags and no identifier; ask refuses it on any other page, and one with a member missing, extra or of another type, `page_report_invalid`. A pane is open when it is the shown tab of its group in the panes as drawn and is not put away, so on a narrow page, where every pane shares one group, only the pane that group shows is open. Looking at shows the layout (details and charts open or closed, main or pop-out window) as it shows the selection, and the ask sends exactly what it shows: a pane opened or closed since refuses the send as a page change. Read current page's result on `blotter` names the layout beside the read the report dispatches; the unread Blotter pages stay `page_not_supported`. Runtime set `turns_v10`. No migration: the stored report stays within its 8 KiB bound |
| D272 | The Blotter grid is built once per visit and updated in place; position details are a docked pane, and the inline row expansion is removed | Decided 2026-10-31 ([blotter-workbench.md](blotter-workbench.md)). Regrouping, sorting, filtering, column choice, a new valuation and a changed selection keep the scroll position, the selected row and keyboard focus unless the selected row no longer exists; the grid is destroyed only in the cases the design lists. Supersedes D253's "detail opens under its Blotter row" (owner, 2026-10-30): the details, with each side's evaluated schedule, open in a pane beside the list and never move it. The Blotter fills the window and the page does not scroll; only panes do |
| D273 | Pane arrangement is part of the saved Blotter view (layout version 6) | Decided 2026-10-31 ([blotter-workbench.md](blotter-workbench.md)). The saved view carries the docked arrangement, sizes and collapsed state of the Blotter's panes; earlier layouts are not migrated, and a narrow window stacks panes in one group. Reset layout restores the default split; with the details open it first asks about their edits, as collapsing them does, and is refused while the page is busy. Refines D251 |
| D274 | The pop-out Blotter is tied to the main window over the `openetrm-blotter` channel and keeps its edits and requests owned through every hand-back | Decided 2026-10-31 ([blotter-workbench.md](blotter-workbench.md)). It follows the main window's context and shares the view both ways, but reads under its own session, with the account verified after each action; a context change applies once it is idle. Messages concern one pop-out by `instance`; its page report carries `edits` and `requests` flags. Retained (unconfirmed) trade requests and risk submissions pass to the main window through the opener's sessionStorage under their original request id (D238), never given up: if the opener is gone or cannot be read they stay in the pop-out behind `beforeunload`. A request handed over waits in the main window's storage until its next idle look: a command of the main window's own takes it over first and is refused while it is outstanding, and a pop-out never writes over an occupied slot. The main window asks only before giving up the pop-out's edits. Bring back sends `ended` with reason `brought_back` rather than closing the window, and the main window checks its storage once a second while idle so a handed-over request shows at once. Sign-out, an account change or closing the main window end the pop-out, and Navigate, the sidebar and saved views bring it to the front. Refines D271 |
| D275 | Close-out drafts are produced by the backend; the browser never derives trade terms | Decided 2026-10-31 ([blotter-workbench.md](blotter-workbench.md)). `POST /api/trading/close-out-draft` returns a pre-filled draft; its price is the current curve price at the market close, labelled "Curve price at <instant> close". A partly settled swap closes its remaining periods. A refusal with code `close_out` shows in the details pane in place of the form. Nothing books without the person's submit |
| D276 | First load shows valuation progress, not unvalued rows; grouped grids do not stream rows | Decided 2026-10-31, clarified 2026-11-01 ([blotter-workbench.md](blotter-workbench.md)). The financial grid draws no row until the entire valuation completes. D479 later permits a separate bounded, read-only preview of booked facts. The initial trade view consumes `trading/workspace/stream` to show completed-position progress while retaining rows privately until the terminal result and context are validated. The position facts first page supplies the count and validates the final scope. Rows, group subtotals and summaries appear together; refused, truncated or inconsistent streams expose no partial result. Refreshes and pivot views retain the whole-workspace read |
| D277 | The shared Blotter operations dispatcher refuses an operation while busy | Decided 2026-10-31 ([blotter-workbench.md](blotter-workbench.md), Shared operations). The Blotter's UI entry points (toolbar, keyboard, panes and row menu) dispatch named operations (group, sort, filter, columns, select, details, panes, reset layout, pop out, close-out, amend) through one dispatcher; the assistant does not dispatch them yet. A dispatched operation made while the page is busy is refused with a structured reason, never queued or dropped silently; one whose work fails is said in the banner and rejects with that failure, so its caller hears it. Work the pop-out hands back, and its questions, wait for the page to be idle outside the dispatcher |
| D278 | One description-driven deal ticket draws every sided product for new, booked, amend and close-out; product editors are removed as products move | Decided by the owner (2026-10-31, [deal-ticket.md](deal-ticket.md)). The backend serves each product's versioned description (fields, side kinds with their counts, schedule columns, tabs, levels and modes) and its operations hold every rule; the ticket only draws the description, the model's state and the backend's previews. A product's old editor is removed when it moves, with no second entry screen. Implemented locally for physical gas (`physical_gas` v1); swaps, heat-rate swaps, PPAs and later products still use their editors |
| D279 | A ticket field is editable, looked up, derived, information or coming soon; coming-soon items are never sent | Decided by the owner (2026-10-31, [deal-ticket.md](deal-ticket.md#field-states)). A lookup proposes a value in the shape the booking takes and says where it came from; editing it makes it the person's. Derived and information fields take no value. A coming-soon field, side kind, side column or tab carries its hover text in the description, is drawn greyed and disabled with a Coming soon tag, holds no value, reads nothing and is never sent; description validation refuses one without hover text or with anything it would read, require or book, and the booking refuses a value for one |
| D280 | The ticket's schedule panel is the joint Instrument schedule first, a tab per side, flow and cargo row shapes, and only backend-reported value sources | Decided by the owner (2026-10-31, [deal-ticket.md](deal-ticket.md#schedule-panel)). The rows are a tree of the product's levels; every value, aggregate, total and source tag is the backend's, and the browser never infers that a value is actual from its date. Only the flow shape is built; the cargo shape waits for its first product |
| D281 | Physical gas has one ticket; a single-point trade is a composition of one physical side | Decided by the owner (2026-10-31). The deal ticket is the only gas entry: New trade lists one Physical gas entry, and the composition editor, the single-point template, the separate daily quantity panel and the single-point operations (`gas/preview`, `gas/instructions`, `gas/book`, `gas/status`, `gas/directory`, `gas/editor`) are removed. Stored single-point trades stay readable and open read-only in the ticket as the one-physical-side composition they are, with the schedule their retained programs give; they record no daily quantities. Migration 0156 revokes the runtime's call of the retired single-point booking entry. The ticket dispatches field reads serially beside one current preview; superseded and closed reads are cancelled without cancelling booking or quantity-write reconciliation. Generation checks still reject late responses. Meter instruction preparation, the strict billing view and the revision history of day quantities are not in the ticket yet, and a day record awaiting its outcome is kept only while the page is open, no longer across a reload; recording the same fact again after a reload is a no-op (D238) |
| D282 | Row security decides read visibility and authority once per statement, and each row compares the clock with that authority's end | Decided by the owner (2026-11-01). Read rules no longer run the visibility and authority functions for every row. Migration 0158 adds functions that return, for the request bound to the transaction, the sets the per-row functions accepted: the reference revisions, market revisions, observations, trade publications and side schedules it may see, and its market, reference and trading catalogs for a permission. Each rule tests membership in the statement's set. `security.authority_until(permission)` returns the earliest end of the request's authority for a permission: the token's expiry, the grants that give it, an agent's delegation and its delegator's grants, and for a pilot run its lease, deadline and job expiry with the job owner's, the scheduler service's and the job delegator's grants for every permission its operation requires and the job delegation's window. Every read rule also requires the clock to be before it, so authority that ends within a statement denies the rows read after it. A revocation committed by another session during a statement, or during an open cursor, applies from that request's next statement or the cursor's close rather than its next row; both are bounded by the request's authority deadline. Overlapping later grants are not chained, so the cutoff may come earlier and never later. Write rules, and explicit authority functions the application calls directly, keep their per-row checks; the grant lookup behind the deadline is not callable by client roles. The migration fails if any read rule still calls a per-row check |
| D287 | All instrument families share canonical market factors and the common PV scenario engine | Decided by the owner, 2026-11-01. `MarketFactors(context)` supplies each instrument’s shared inputs; the portfolio unions exact factor identities across sides, instruments and bindings, then applies one common scenario pair per selected factor. Prompt selections resolve to exact dated contracts within the pinned context. Product and curve labels do not duplicate factors. Retained fixed contractual gas enters the same path without a gas exclusion; migration 0165 adds lease-fenced read-only worker access. Data, model and lifecycle failures stay explicit; automated-close source admission remains separate. See [risk scenarios](risk-engine.md#shared-market-factors). |
| D288 | Listed American options on futures are standalone instruments valued at their settlement | Decided by the owner (2026-11-01, [futures-options.md](futures-options.md)). NYMEX ON on NG and LO on CL come first. A listed futures option is its own immutable instrument keyed by its exact series, with an exact underlying futures series, right, strike, expiry instant, American exercise and exercise into one underlying future per option; it is not a side of another instrument. Exercise or assignment books a separate linked futures holding at the strike through the futures booking path, in the same transaction, so O13 stays open only for options embedded in an instrument. The model, numerical policy, put bound and fallback floor are implementation choices backed by recorded evidence. Model `american_futures_option_crr_v1` prices American exercise with a project-owned backward-induction core on a zero-drift CRR tree in deterministic fixed-point decimal arithmetic (30 fractional digits, half-even, project-owned exp/ln/sqrt); the backward-induction core is built for later reuse by tolling, storage and transport valuation. Its pinned numerical policy is 400 steps, day count `act_365_fixed_instant_v1`, a volatility bracket of 0.01 to 3 lowered where the tree's range ends, at most 30 bisection iterations and a step stability tolerance of 0.005; its stated accuracy at a unit discount is \|tree − Black-76\| ≤ 0.125·F·σ·√T/Steps. An American put on a future is bounded by the strike, not the discounted strike. Base value equals the option's daily settlement: implied volatility is solved from the base market only, under the same observation role for the option and its underlying, to half the series' clearing increment, and is held under futures shocks (`option_implied_volatility_held_v1`); it is recomputed from pinned inputs, recorded in the receipt and checked on replay. When no volatility reproduces a settlement at or within one increment below intrinsic, a policy that declares `option_settlement_at_intrinsic_v1` values the option at its settlement and each scenario at max(0, intrinsic + base residual); the mode is shown and counted, and an undeclared policy errors. Premium is paid up front only; margined premium is refused as unsupported. The premium payment date is explicit and may not precede the UTC date of the trade's execution (`option_booking_input`). The premium is a unit cash instrument (one currency unit on its payment date) held at the signed premium amount; after its payment date it is settled cash with no further value under the labeled measure `futures_option_value_excluding_settled_cash`. The exchange's automatic exercise rule is versioned reference data. ON and LO accept no contrary instructions, so the holder override applies only to products whose row allows instructions; there an instruction needs open lots and a time from the trade's execution through the series' cutoff. Close-of-trading and expiry times are versioned configuration, never code; NYMEX uses 14:30 New York as an operator qualification. Expiry is recorded only at or after its instant. Agents read the option catalog only; booking and lifecycle facts need a human booker. Product facts come from public exchange specification and rulebook pages with their retrieval date. Open: volatility surfaces, models, interpolation, shocks and vega, graphics, strategies and payoff diagrams (next release); margined premium (needs futures variation margin); European, cash-settled, weekly and spread options; settlement ingestion; an operator path (UI action or scheduled job) that records expiry, which only the HTTP operation records today; agent booking authority; whether `discount_coverage` should exclude one position instead of failing the whole read, as for swaps today (owner decision pending); intraday exercise-notice cutoffs, whose time zone the source does not state |
| D289 | Risk owns report setup and shares exact sensitivity presentation with the Blotter | Implementation increment, 2026-11-02. The Risk workspace presents existing instrument-PV scenario results, coverage and retained context before execution diagnostics. Its editor and report widget are shared with the Blotter; graphical windows and metric selection do not alter financial scope or combine overlapping shocks. Queued multipart request identities are retained before dispatch and reconciled after reload under current authority. Retained links preserve dataset and actor ownership; a bounded recent directory is not a complete archive. VaR and statistical calibration remain later work. See [Risk workspace](risk-workspace.md). |
| D290 | An option premium outside the rate curve is left out on its own, and option events cannot be dated after they are recorded | Decided by the owner (2026-11-02, [futures-options.md](futures-options.md)). A pending premium cash payment, or an option's expiry, whose date lies outside the selected currency curve's pillars is listed with `discount_coverage` and no value; the curve is still never extrapolated, and every other position of the read or risk run is valued. A missing discount default still fails the read. An exercise, assignment or instruction whose business time is after its recording time is refused with `option_event_future` (migration 0168); expiry already requires its instant to have passed. |
| D291 | Reprice bounded independent joint scenarios and selected mixed sensitivities through common PV | Implementation increment, 2026-11-02. Every named sample is a temporary child of the same selected market scenario; exact loss is base value minus shocked value. Unit reuse and external quantity application stay in the shared valuation path. Selected mixed pairs use four corners at half, nominal and double bumps, with explicit absolute/relative agreement tolerances and native units. Completed managed results retain values, full scenario ancestry and work receipts, without executable child graphs. Agreement does not establish differentiability or global linearity. Joint-run HTTP/worker retention and graphical report integration remain work. See [joint scenario risk](joint-scenario-risk.md). |
| D292 | Risk selects portfolios, books and individual trades before pricing | Decided by the owner, 2026-11-02. Portfolio groups books; book holds trades. Optional nonempty trade IDs narrow the authorized retained parent scope and include every held binding of each selected trade. Empty explicit selection refuses rather than widening. Discovery reads booking identity without pricing. Catalogs, immediate reports, retained worker runs, multipart display and exports preserve the exact subset; absent/null IDs preserve legacy whole-book JSON. Migration 0169 provides selected source reads and minimal lease-fenced PPA identity discovery without direct worker ledger access. See [Risk workspace](risk-workspace.md) and [scope contract](risk-engine.md#individual-trade-scope-d292). |
| D294 | Blotter panes maximize temporarily; shared portfolio/book picks and personal sidebar pins replace product shortcuts | Decided by the owner, 2026-11-02. Summary, Positions, Details and Charts each maximize and restore without changing the saved arrangement or replacing their controls. Blotter and Risk share searchable multiple-selection controls. Portfolio choices narrow the displayed books using the authorized directory's exact memberships; an incompatible selected book stays explicit and removable, never silently dropped. Empty selections and combined filters retain the existing managed intersection semantics. Fixed Physical gas and Physical crude sidebar shortcuts are removed; named filtered Blotter views use the existing account-owned sidebar pin. Native product operations remain available from the common Blotter. No new persistence contract or financial rule is introduced. |
| D295 | Retain and display complete typed joint risk runs | Implementation increment, 2026-11-02, following D291. Named scenarios or selected derivatives use an explicit versioned request under the retained portfolio PV envelope, with no synthetic legacy bump payload. One complete job retains the union of exact resolved axes and original scenario/derivative policies; sensitivity multipart frames refuse. Each exact market partition receives the same named samples or its applicable selected axes, with explicit unchanged partitions. Native aggregate step estimates are assessed after exact addition. Risk and Blotter share graphical reports, exact tables and binding drill-through; joint wire reports omit legacy factors to fail closed in older readers. Migration 0172 requires a separately qualified schema release. See [joint risk](joint-scenario-risk.md). |
| D296 | Align complete held dated-factor history under certified forecast knowledge and captured calendar closes | Implementation increment, 2026-11-02. Shared live input identities form one canonical universe without instrument filters or Greek pruning. Explicit source/role/state/unit/contract mappings, unique visible correction heads, exact calendar closes and native absolute changes produce common complete adjacent-session vectors; missing sessions never bridge. The manifest retains market publication knowledge separately from schedule knowledge, visible ancestry and resolved UTC/offset clock evidence. Risk uses its existing authorized portfolio/book/trade context for read, graphics and reauthorized exact-identity export. The owned preview seeds generated weekday history using normal domain labels. This bounded consumer adds no schema or worker; statistical engines and the durable archive/read contract follow. See [aligned history](risk-factor-history.md). |
| D297 | Keep physical master choices separate and derive their pricing mapping | Decided by the owner, 2026-11-02. Crude commodity, grade, facility, custody point, standard-volume specification and clock remain separate explicit choices, including singleton lists. Physical gas retains separate product/pipeline/zone/delivery-point choices; physical power retains its currently supported location and delivery/unit fields. Master choices come from exact reference tables independently of valuation coverage. New crude entry resolves one maintained or imported mapping from the exact physical tuple and complete delivery interval in the backend; traders cannot choose a curve or binding to resolve ambiguity. Missing, overlapping or insufficient coverage refuses. Resolved source pins are retained outputs and final SQL admission verifies them under the publication lock. Latest-known heads precede authority filtering for the applicable tuple; retained trades and command retries keep their original pins. No new power dimensions, common physical parameter model, Incoterms or fee catalogs are introduced. Migration 0173 requires a separately qualified schema release. |
| D298 | Restore pages and validate retained Blotter reads before reuse | Reference inspection validates each category against the server-selected exact reference and definition revisions, including independent inspection and unit catalogs. Each tab remembers its page identifier per workspace, example and account; explicit reference/risk addresses take precedence and current navigation permissions govern restoration. A completed Blotter stays in window memory across page visits. Reuse requires the same complete presentation/calculation selection and a freshly authorized server equality check. The opaque version covers the server process, immutable frame/configuration, explicit current/retained context, all current publication-source heads, shared display metadata and current authority. Sample before the full read so concurrent publications conservatively invalidate it. Denial, failed validation or changed identity/selection clears or withholds retained values; late replies cannot reveal them. Explicit Refresh remains available. The reuse cache persists no financial values to browser storage. Migration 0174 adds the current Blotter freshness consumer without a new table. |
| D299 | Calculate and retain native one-session delta-normal VaR/ES | Implementation increment, 2026-11-02. Complete held dated-factor history and ordinary half/nominal/double PV finite differences supply explicit centered sample covariance and selected drift. Exact native netting precedes signed Gaussian VaR/ES and Euler components; unlike currencies/measures remain separate. Singular covariance is diagnostic, while incomplete history/scope or unstable deltas prevents successful estimates. One complete job retains separate source FKs and trusted server clock-capture receipts under existing current-authority/lease fences. Risk offers graphical distributions/contributions/correlation and a paged completed-report archive. Migration 0175 requires a separately qualified schema release. See [parametric risk](parametric-risk.md). |
| D300 | Deliver the first physical LNG cargo booking with saved Incoterms | Authorized scope, 2026-11-02, following D297. Loading and discharge physical masters remain separate reference-backed choices. The backend derives pricing from the exact discharge product/custody/energy/clock tuple; missing or ambiguous coverage refuses. The bounded implementation contract requires explicitly selected fixed gross discharge energy (or a qualified discharge-mass conversion), fixed consideration, zero tolerance and undiscounted pre-loading valuation. Edition, rule and named Incoterms place are retained exact relationships and do not infer title, freight or financial terms. The selected initial production benchmark is Platts JKM for explicitly qualified northeast Asia mappings; actual source inputs and physical activation require installation qualification. Logistics, freight and broader fees remain separate consumers. Native booking, browser recovery and shared retained portfolio/worker valuation are locally qualified; see [physical LNG](physical-lng.md). |
| D301 | Guide parametric VaR with explicit visible presets, automatic end-of-day history and ordered price types | Owner-directed usability refinement, 2026-11-02. Start with 99% confidence, six months, one business day, zero drift, 60 common changes and official daily closes; retain every materialized input. Server-captured local-midnight windows preserve DST and completed-session/knowledge fences. Ordered alternate roles/states are permitted only in the new history regime, with endpoint choices and missing-official diagnostics. Current-PV anchors and legacy exact-close replay remain unchanged. Bounded aligned-factor grids and correlation/covariance graphics show exact native data. Migration 0180 extends trusted clock receipts without broadening raw worker reads. See [aligned history](risk-factor-history.md). |

| D302 | Share retained instrument execution and configure current operating consumers explicitly | Approved for local implementation, 2026-11-02. Preserve generic Instrument/Side and exact commodity contracts; gas and crude share retained-program valuation and portfolio-source validation without changing identity bytes or domain rules. Reference symbols supply presentation labels. Current assistant/access policy consumers use immutable scoped revisions with current human authority, retained request replay and exact policy pins on new admissions. Personal presentation preferences belong to the authenticated human/workspace/example and confer no financial authority. Process limits and protected connection budgets are explicit; fixed qualified ceilings remain code contracts. Client deadlines and the gateway derive from selected process settings. See [operational limits](operational-limits.md). Schema/configuration rollout requires separate operator qualification. |
| D303 | Reusable physical lifecycle with owned Side schedules and shared facility allocation | Agreed design direction, 2026-11-02. Gas, crude, LNG, NGLs and power should share proven physical-delivery/cash mechanisms through object-oriented composition with existing Instrument/Side contracts. Physical Side behavior manages an editable DeliverySchedule scoped to its booked membership, over retained geometry and distinct operational tracks. Direct entries can own their evidence; shared sources retain exact links. For operations spanning multiple trades/counterparties at one facility, a shared facility quantity ledger retains operational facts/source links and explicit allocations to individually owned booked physical Side schedules. Schedule, reconciliation and constraint views use those same facts. Financial hedges affect instrument risk without creating physical flows. Versioned operating rules expose scoped breaches/unassessed inputs; valid observed breaches remain facts, while prospective warn/block behavior requires an explicit contract. Detailed profile/type/financial and notification choices remain proposed; other independent resource scopes need concrete supported consumers. Trade-specific fulfillment, documents and payment relationships stay outside reusable economic definitions. Explicit specialized policies retain commodity/contract differences; future assistants follow a documented extension and test recipe. Durable records use relational tables, authorized functions and integrity triggers; managed code retains pricing and broader physical constraint calculations. The [facility increment](facility-quantity-ledger.md) implements manual same-basis quantities, gas allocation plans, versioned maximum assessments and UI/HTTP operations, with own-trade Side projections. The [design](physical-lifecycle-design.md) and [extension guide](physical-lifecycle-extension-guide.md) select no missing financial conventions or broader product support. |
| D304 | Fit stored volatility surfaces under an explicit vol model, as risk-queue jobs, for viewing only | Decided by the owner, 2026-11-02 ([vol-surfaces.md](vol-surfaces.md)): rich/cheap is market implied volatility minus the fit, for every solved series; the page shows a heat map, a 3D surface and per-expiry smiles; a vol model is a named, versioned slot (`IVolModel`) with one model now, chosen explicitly by every fit and read, echoed in each response and persisted on each revision with the solver policy `american_futures_option_crr_v1` (an unknown model raises `vol_model_unknown`); surfaces are stored bitemporally; the pilot gets the example data; and fits run as background jobs, because the first synchronous fit took 11.7 s against a 5 s budget. Implementation increment, 2026-11-02, for the rest. The surface is view-only: option valuation, risk and close are unchanged, with no vega, vol shock or surface value. The first model, `smile_quadratic_log_moneyness_v1`, fits σ̂ = a + b·k + c·k² in k = ln(K/F) per expiry by equally weighted least squares in `LatticeDecimal`, from each strike's out-of-the-money solved volatility; fewer than five strikes spanning F, or a smile not positive over the fitted range, is a labelled per-expiry gap. Revisions are immutable and ride the trading publication protocol (`trading.publications`, `trading.knowledge_receipts`, `security.trading_visible`), keyed by exact product version, settlement date and model; a revision's inputs are the frame's valuation instant, stored on the revision, and every observation the calibration consumed, pinned exactly: each series' option and underlying settlements and the discount-curve points behind its discount factor to expiry. D238 recording returns a request's first outcome, keeps the key's latest revision for identical inputs and refuses different content for them as `vol_surface_nondeterministic` (checked against the latest revision only), and records a new revision when the valuation instant or any pinned observation differs; `inputsRevised` covers every pinned observation, discount-curve points included. The stored digest is the worker's SHA-256 of its canonical serialization, compared with the content when a refit is recorded; it is not a digest of the stored `jsonb`. Every listed series is listed, an expired one as `option_expired`; an expiry whose series have all expired is itself `option_expired`, is off the strike axis and is not drawn; a product with no live series is refused with `option_expired`, and one whose live series all fall outside the discount curve with `discount_coverage`. The jobs are kind `vol_surface_fit_v1` on the retained risk-job queue, under its lease, attempt, cancellation and security-generation rules; runtime is recorded, not enforced, and Risk-page job lists exclude fit jobs. Reading needs `ReadMarketData` and `ReadTrades`, since revisions ride trading visibility; submitting needs `PublishMarketData`, `ReadTrades` and `ReadMarketData` in the current workspace, and the submit operation refuses a context not captured from current knowledge with `historical_read_only` and holds a share lock on the knowledge clock until it commits; authority is rechecked by the worker before the fit and at publication; agents cannot fit. The agent option catalog becomes `trades.futures_option_catalog_v2` with required `product` and `expiry` arguments, and v1 is removed, because the example's 141 series no longer fit the unchanged 64 KiB tool-result bound in one result, and one product's series (50,229 bytes for ON) exceeded the check's 75% margin of it. The page's `options/catalog` read is unchanged. |
| D306 | Let the page assistant set up and run statistical VaR through bounded reads | Owner-directed, 2026-11-03. The Risk page's VaR catalog (695 KB), aligned history (130 KB) and reports (parametric 1.34 MB; historical larger, with its full scenario matrix) for a two-factor synthetic book each exceed the unchanged 64 KiB tool-result bound, so classifying them would only refuse. Four Risk-page reads run the page's own code under the same permissions (`RunScenario`, `ReadTrades`, `ReadMarketData`) and the question's exact context pins. `portfolio/risk/statistical/setup` returns the catalog's history, parametric and historical capabilities and pricing policy for a scope. `portfolio/risk/parametric/summary` runs the same history alignment and delta-normal calculation as the page and returns its exact VaR, ES, deviation and mean per native measure, coverage, each factor's per-session price types, calibration rank and book/factor contributions ranked by size. `portfolio/risk/historical/summary` runs the same full-PV historical simulation and returns, per native measure, base, mean, VaR and ES, tail mass and quantile ties, book and trade allocations, and the scenarios carrying quantile or tail weight with their business dates, largest loss first; an explicitly requested matching parametric comparison adds its exact estimates. `portfolio/risk/historical/sample` returns one scenario of that study: its dates, each factor's from/to price, change and price types, each partition's loss and every holding's base PV, scenario PV and loss. Each amount the page shows becomes `{value, display}` through the tool amount display (D114) at the default money precision; the exact value is kept and the historical report itself carries no display strings. Books are named by id and factors by position, so each label appears once. Every policy stays explicit in the request; a history without a captured manifest is captured first under the same retained pins, and a non-retained context refuses. An unknown scenario refuses with `risk_historical_sample`. The projections are bounded by scope, not by the admission limits: roughly 150 trades in one measure, a 95% tail of 2,048 samples across three measures, or about 150 holdings in one scenario exceed the tool bound, and the assistant then receives the ordinary explicit `result_too_large` refusal after the calculation, never a partial result. The scenario read checks the scenario and the study's availability (`risk_historical_unavailable`) before pricing and does not run a requested comparison. Nothing is written, so none needs approval; queuing a VaR job is unchanged. See [the assistant workspace](assistant-workspace.md). |
| D318 | Author curves from a rolling date-mapping window with explicit, matching terms | Owner-directed, 2026-11-04 ([curve-definitions.md](curve-definitions.md)). A curve names its commodity, location, quote, delivery profile, contract kind (with an exact futures product for futures), an exact published date-mapping version and how many of its positions it carries, its settlement target, a direct price rule and explicit missing-price and interpolation policies; none is defaulted. Contracts roll because the mapping resolves against the context date; the curve adds no roll rule, and publishers supply each close's marks. Curves are defined on Curves & prices and previewed at the header's selected close, in that close's exact context (current knowledge on its date, or the selected historical context on that date); schedules and date mappings stay on their own Settings page. Terms the contract and the curve both name must be equal: a futures product's and an index target's commodity, location, currency, unit and multiplier, and each futures position matches exactly one series of an executable product by delivery period and known last-trading instant. A preview reads reference terms and resolves its mapping in one exact retained context. Futures settle to their exchange settlement, OTC forwards to one published index. Index spreads, hourly physical settlement (nodal LMP), forwards settling to futures, formula contracts, carry-forward or interpolated prices and linear interpolation are shown as Coming soon and refused. First increment: catalog and read-only preview operations and the Curves step of Schedules & date mappings; durable versions follow in D358; D359 admits published interest-rate definitions into market revisions and prices from them, and D362 admits contract curves |
| D334 | Close by regional session; the latest close for a session and business day is in force | Historical close exception superseded by D375. Original owner decisions and implementation recorded in [regional closes](regional-closes.md); design calls await review. Refines D162 and D219: a close names an exact versioned close session (clock, local cutoff, business calendar, curves) and an explicit business day, and its UTC instant is the session cutoff on that day. For each session and business day the close with the highest publication order is in force, evaluated on read; earlier ones are history and are refused for new work (`close_replaced`). A close must carry exactly its session's curves; nothing is carried forward. Recording needs a per-session grant. Every view, historical ones included, reads the close in force; this lifts only the knowledge-time checks on the close and its pins and is a recorded exception to the knowledge-cutoff rule. Saved results keep their exact close; pilot reports disclose replacement, while portfolio-job disclosure and historical worker close-session binding remain documented limitations. Each person's chosen session is remembered; no session is chosen for anyone. Only recorded closes are closes; unrecorded snapshots are working data offered separately, and built-in demo frames are seeded as session closes. Existing closes are retired and deployments reseeded (migration 0202 refuses a non-empty close history). Implemented in the repository; hosted activation requires separate qualification |

| D412 | Keep consumed facility parameters separate from saved operating rights, their independent Sides and evidenced REC ownership | Decided 2026-11-16; [facility contract](operating-facilities.md), [trading and inventory contract](structured-power-trading.md), [details](#d412--operating-facility-versions-and-supplied-plan-previews). Extend exact reference locations with consumed physical/model parameters. Book complete exclusive supplied-plan rights through retained membership-owned schedules; compare separately booked financial hedges under shared scenarios. Standalone REC forwards own delivery/consideration Sides; durable manual inventory uses exact serial evidence, delivery capacity, certified history and idempotent commands. GUI consumers use those same authorized operations. Optimization and external registry submission remain separate. |

| D417 | Use explicit independent Sides for every non-exchange Instrument, including one-Side cash, holdings and service rights | Owner requirement, 2026-11-16. Futures and futures options are the only exceptions. Side owns valuation and schedule behavior; Instrument owns memberships and composition. UI booking, review and saved-trade inspection show those actual memberships. [Details](#d417--explicit-sides-for-every-non-exchange-instrument). Implementation and qualification remain separate. |

| D418 | Publish ordinary final point TraderMarks independently of trade adoption | Exact source/point, business and knowledge coordinates, explicit signed values and predecessor controls. Genuine observations and native receipts implement D238; optional input reconstruction cannot prevent or undo publication. [Contract](point-trader-marks.md). The combined facility, certificate and financial Transport baseline passes native, managed, populated-upgrade and actual browser checks. Subsequent Side alignment and release remain open. |

### Nested custom-curve previews (D193 and D302)

During a preview, collect the exact historical windows required by the recipe
and its reachable published sources on the current authorized database connection.
Each sample still resolves its own correction, expiry and missing-input policy.
Exact close and publication pins use their existing point readers. A graph too
large for one window read uses its individual sample reads. Reuse the selected
saved versions within that request and use the market model's validated mapping
index for native inputs.

An immutable declaration can reuse its canonical identity and plan evidence.
Validate its contents in each compilation context and compare distinct declarations
that claim the same version. A market model can reuse a successful validation of
the same immutable snapshot. Keep the existing manifest serialization, scenario
identity, numeric memo and shared-path reference counting. Operators select the
interactive sample-reference budget in the versioned process limits. Retained
calculations keep their historical engine envelope. [Operational limits](operational-limits.md).
[Verification](verification.md#nested-custom-curve-previews).

## Proposed implementation choices

These are working proposals, not additional user requirements. Resolve them
through the evidence and acceptance criteria in the plan.

| ID | Proposal | Rationale / validation |
| --- | --- | --- |
| P01 | Modular monolith; browser/application/database tiers | Business modules stay shared. D137 adds supervised scheduler/controller processes and Swarm workload execution; process separation enforces the privileged execution boundary |
| P03 | Relational recipe/edge tables and compiled dependency DAG | Shared computation without a graph database |
| P04 | Finite differences and full repricing as the generic risk path | Supports black-box pricers; analytic paths are optional validated accelerators |
| P05 | Within-run reuse first | Demonstrate identity and dependency completeness before cross-run caches |
| P06 | Committed revision ordering behind the historical date selector | Resolve user dates to certified knowledge prefixes; avoid unsupported physical commit-time claims |
| P07 | Trusted typed operators before general scripting | Bounded extension surface with explicit dependencies and versions |
| P08 | One authorized operation catalog for UI, API and MCP | Prevent business-rule and permission drift across clients |
| P09 | Common interfaces and abstract base classes for instrument/side behavior | Require PV/schedule behavior; share ordinary aggregation and delegate models where appropriate |
| P10 | Typed lifecycle commands and immutable business events over versioned trade state | Domain classes decide behavior; the application authorizes and commits transitions atomically |
| P11 | Versioned local TOU rules with explicit market clocks, compiled to UTC intervals | Distinguish fixed offsets, regional DST rules, source conventions and user display zones; retain schedule provenance |
| P12 | Immutable coherent reference-revision bundles, frozen after draft insertion | Initial storage implementation has exact-revision FKs and tested freeze/write locks; freeze is not activation or historical publication |
| P13 | Internally distinguish typed observations, reusable value definitions and curve membership | Storage proposal supports the agreed Curve/MarketContract/MarketObservation domain; exact decomposition remains under review |
| P14 | Select snapshot inputs by explicit requirement and role/use class | First proposed subset permits one coherent variable selection per factor, plus separately pinned frozen facts; reject incompatible views |
| P15 | First implemented exact arithmetic mode uses 18 fractional digits and magnitude below 10^24 | Checked integer arithmetic rejects precision loss/overflow; broader numerical policies remain O01 |
| P16 | First managed security evaluator uses exact scoped role grants and intersected agent delegation | Deny by default; managed current-state inputs and SQL transaction fencing are implemented; verified authentication/API/admin integration remains |
| P17 | Bind trusted database identity through private transaction capabilities | Isolated authenticator/runtime roles; exact session login/PID/transaction binding, no caller-set identity variable |
| P18 | Serialize current security changes against admitted database requests | Coarse epoch fence; actual-current expiry checks after admission waits; qualify throughput before broader use |
| P19 | Implement the used day-count and compounding rules in a small project-owned module | Explicit Actual/365 Fixed, simple compounding and UTC valuation-date basis; exact rational intermediates and named ties-to-even output policy; no external financial-library dependency |
| P20 | Store currently supported rate convention identifiers on the interest specification | Separate day-count/compounding catalogs have no independent consumer; no default or broad catalog import |
| P21 | Compose the mixed-period example from separate daily-only and monthly-only source curves | Use an explicit selection/splice operator retaining original dated identities and lineage; keep named BALMO windows distinct from directly quoted period contracts; see examples/curve-composition-rollover.md |
| P22 | Implement a schedule-backed relative-contract resolver before a broad date language | Reuse dated futures-series/milestone references; agents may maintain validated rows, with a bounded optional generator materializing the same input contract; see schedules-and-contract-sequences.md |
| P23 | Use a small typed, compiled temporal kernel for date sets, ordered occurrences and interval selections | Compose calendars and roll/TOU rules explicitly; measure compact arrays/bitsets and shared immutable payloads before choosing storage/cache breadth or claiming speed |
| P24 | Seal page-assistant credentials under preview key files and call only fixed vendor endpoints | [ai-assistant.md](ai-assistant.md) §5.2: AES-GCM under fresh nonces and two generated key files, a write-only API, redaction before SQL, and a key kept out of browser storage, URLs and pending-command records; Replace key clears the attestation and disables the provider (§9). Clients use no proxy or redirect, never keep error bodies (§6.1), and only a loopback override reaches the test fake |
| P25 | Pin effective-dated token prices when each model call opens | ai-assistant.md §5.3: exact 18-digit `token_cost_v1` costs with `token_cost_display_v1` and `token_cost_report_v1`; totals per exact currency reference (D72). A withdrawal appends like a correction and leaves calls starting in its interval unpriced. Unpriced, unknown and unrecognized usage store no cost and never show zero |
| P26 | Add four assistant permissions and an agent reader role held only by agent principals | ai-assistant.md §5.4: `ManageModelProviders`, `ManageAgents`, `ReadModelUsage` and `UseAgents`. Approved 2026-10-21: the role amends D42 to seven role templates. Users & access refuses agent principals and the role; hosted provisioning grants an explicit list of human roles |
| P27 | Use three protocol adapters with explicit parameters and sourced usage mappings | ai-assistant.md §6: Messages, Responses and `generateContent` for five vendors. Every parameter whose vendor default could change behavior or billing is sent unless a supported model refuses it, and a withheld parameter's reported value, where the response reports one, must be the standard one; identifiers must not be repointed, and enabling needs the exact usage mapping version its adapter applies, confirmed by a reviewed migration with its date and sources, published terms that an administrator records as sourced and dated versions, and an attestation bound to the current credential and terms versions; Replace key and new terms each disable the provider until it is attested and enabled again. A model's capability version records its facts, each sourced and dated, and the usage mapping version it was validated under, which states the reasoning efforts its adapter sends; Enable needs a model whose current version was validated under the applied mapping, on an enabled, qualified provider, and an edit leaves the model's state alone. Conformance runs against a fake provider and is not qualification (O09) |
| P28 | Derive grants from the agent version and recheck authority at publication and replay | ai-assistant.md §7.1: one current grant per user and agent, coverage by provider, model identity and permissions, pre-checked exclusive admission, an agent request context per tool read, checks before every model call, and content events appended under the epoch share lock |
| P29 | Record a turn's first requested financial inputs | D435 supersedes the saved-context and page-reserve proposal. Each turn owns its original inputs; each tool operation reconstructs a runtime value under current authority. |
| P30 | Read through a fixed tool set over operations extracted from the page handlers | ai-assistant.md §7.3 and §12 step 2: pages and tools share one implementation and authorization path. Results are bounded and never truncated or paged; refusals return as step results; the server issues every navigation target |
| P31 | Run turns in one interim in-process worker per database | ai-assistant.md §7.4: advisory-lock generation, fencing tokens, serialized admission, a stuck-turn backstop and an interrupted state. Milestone 4 durable runs and phase 3 leases replace it |
| P32 | Declare per-turn limits and a versioned runtime set | ai-assistant.md §7.5: input is checked against reported usage, never estimated; only transport and overload retry, before publication and with known input; nothing is truncated. Administrator pause, single-turn cancellation and run inspection (architecture §9 Operations; ai-assistant.md §2) are deferred |
| P33 | Stream turn events with final events and cookie plus Sec-Fetch admission | ai-assistant.md §8: one stream per unfinished turn, answer text pushed in memory once its publication recheck commits and every other event read with the replay recheck (D184), a single-line JSON wire format and `session_ended` on assistant routes |
| P34 | Keep answer text plain and cards free of agent-supplied numbers and text | ai-assistant.md §9–§10: answers render no tables, links or images; card specifications bind this turn's reads, with targets issued and stored at creation; provider tests run under a deadline and a per-test token |
| P35 | Govern agent notes like earlier turns | ai-assistant.md §11: a note keeps its source set and pinned context; reading it adds its sources to the reading turn; it reaches a model only after the replay and source-access checks pass and the turn's grant lists every permission its sources used, and a person only through the replay recheck; text a user typed is shared only after its author confirms it |
| P36 | Hold page-assistant state in exact-version, immutable or append-only tables | ai-assistant.md §5.1: prices and the display name belong to the model identity, so a rename never leaves a model unpriced; agent versions pin an exact model version and turns an exact agent version; grants reuse the existing delegation tables with a grant audit |
| P37 | Superseded by D192: keep phase 1 inert under `--hosted-pilot` while its migrations ship | ai-assistant.md §11: no assistant routes, worker, provider client or agent pool when hosted, checked by `tools/check_hosted_http.py`; hosted provisioning grants an explicit list of human roles. The first hosted release after phase 1 waits for operator baseline qualification (D135) |
| P38 | Deliver the assistant in verified steps | ai-assistant.md §12–§13: each step leaves the application working with no provider configured; every structured error code and every "never" rule gets a check; independent adversarial review precedes each step's publication |
| P39 | Add publication-driven OTC fixings and trade-owned cash settlement through explicit versioned contracts | [Settlement design](settlement-plan.md): preserve clock-triggered v1 replay; qualify power/gas fixing publication and retain accepted fixing/obligation/payment events under current book/source authority. The collected-interval consumer D171 is a narrower implementation; publisher eligibility, cash and approval conventions remain explicit gates. The [bounded monthly gross specification](ppa-settlement-spec.md) supplies proposed SP1–SP9 wording and independent executable cases; D202 accepts those conventions only for the explicitly opted-in bounded fixed-strike contract; no shared settlement phase is declared complete |
| P40 | Deliver linear PPAs through audited interval series, shaped interval curves and reusable physical/financial sides | [PPA design](ppa-design.md): physical sides value commodity received or delivered at the location's effective-dated valuation curve; financial sides price the contractual payment; rows stay gross. `PpaInstrument` has open side memberships and a 1 MW contract-capacity unit; a virtual PPA has no physical side. Shaping calibrates stored additive or multiplicative shapes to a non-overlapping block partition. Pending actuals require an explicit fail or estimate policy; a virtual PPA may declare one net payment group of its own sides. Option-like terms are rejected. Phase C conventions and bounded consumers were subsequently accepted and implemented under D194–D201; the current catalog admits five explicit compositions, not arbitrary memberships. Net grouping and settlement remain proposals following P39 |
| P41 | Refines D215 and D220: when settlement starts, a swap's Blotter row changes only `presentValue` (the remaining value), `mark` (none, and so no mark minus price), `settlement` and `lifecycle`. Its fixed price (the common one for a scheduled swap), delivery (floating dates for a single-period swap, the envelope for a scheduled one), market key, label and curves, side-2 quote multiplier, quantity, commodity and direction stay as the Projection row stated them | D220 keeps a position's booked facts whatever the close values; a lifecycle changes what values a position, not what was booked, and nulls would drop fixed-price statistics and move a single-period swap's delivery and market grouping when settlement starts. `--scheduled-swap-check` compares each swap's row before and after its first determination. Awaiting the owner's confirmation |
| P42 | Move operational limits out of code into explicit, versioned configuration | [operational-limits.md](operational-limits.md): each limit keeps a fixed ceiling in code and the database, and its operating value moves to the agent version, installation settings (revisioned, under `ManageAgents` or `ManageAccess`) or hosted configuration, by owner. No value is filled in by code; a missing or out-of-range value is refused. Every operation records the revision or configuration digest it applied. Contract constants, calculation limits and pre-authorization guards stay fixed. Proposed 2026-10-27 after D251; awaiting the owner's review |
| P43 | Execute D253's booked schedules directly with dynamic inputs under one resolved context | [side-plans.md](side-plans.md): answers D253's row-node question for D258's retained schedules. Rows are retained relationally but are not individual calculation-graph nodes. The owner's 2026-10-29 amendment supersedes compilation per calculation: booking retains the complete executable schedule, and valuation directly reads its price, quantity and discount inputs under one context with explicit per-role cutoffs. Independent authorized source reads run concurrently in bounded batches; source selection and evaluated row states vary with context while the stored instructions do not. Scenarios recompute affected terms and report no per-node amount. No cross-calculation value cache. Accepted for the local implementation trial on 2026-10-28, amended 2026-10-29; direct-execution implementation and qualification remain pending |
| P44 | Compose typed physical lifecycle and cash objects around trade bindings | Proposed implementation of D303: [ownership, capabilities, lineage, valuation and staged consumers](physical-lifecycle-design.md). Preserve existing crude/swap behavior, prove a selected gas consumer and a distinct power geometry, and extract only matching mechanisms. Proposed ledger/schedule, constraint-assessment and lifecycle types are not current APIs. Qualify native-interval conservation, measured-breach preservation, enforced-plan races and scoped idempotent notifications for the facility consumer; no universal invoice/finality/rounding/title/operating-limit rule or LNG/NGL model is selected. |
| P45 | Improve page control and application knowledge | Scope narrowed 2026-11-28 to [page feedback and installed-release help](assistant-tools-design.md). D468 implements reporting corrections; live observations, typed action completion receipts, full physical reader composition and application-help retrieval remain proposed. Browser/Python-terminal execution is a separate in-progress workstream as of 2026-11-30; see the delivery status update above. D284's business approval, D407's configured guidance and O29's browser authority boundary remain in force. The proposal grants no runtime capability or installation enablement. |
| P46 | Add counterparty settlement statements and documents above the native cash ledgers | [Counterparty statements design](superpowers/specs/2026-12-02-counterparty-statements-design.md), proposed 2026-12-02 and revised after independent review: effective-dated settlement terms keyed by agreement code; statements per agreement, delivery month and exact currency over existing native documents; numbered, gapless invoices, net statements and set-based adjustment documents; then a statement of account, cash application, received-invoice matching and further products. No second payable, no new rounding, no inferred netting, terms or due dates, and no FX. Gas is the first consumer. On 2026-12-02 the owner selected the maintainer's recommendation for all eight policies: all three procedures elected per agreement, due grouping by local date or instant, gapless chronological series per legal entity, a printable page with optional stored dispatch PDF, a single digest-bound reviewed issue, second-person approval of remittance changes, a full credit note with replacement, and gas first. Phase A (settlement terms, the statement read and its screens) is implemented under D515 and merged (PR #455), not deployed. Phase B's first slice (document series, billing details, issuing invoices and net statements, the Documents page) is implemented under D523 and merged (PR #463), not deployed; remittance instructions, the full credit note and dispatch remain |
| P47 | Add one cross-product read of determined obligations and recorded cash to the Settlements group | Proposed implementation of D507 beside P46: [line contract, counting rules, source inventory, phases and acceptance cases](plan.md#settlements-view-d507). It shares P46 Phase C's typed product adapters and adds the sources that design does not list: futures variation margin, listed-option premium, commissions, owned gas and net-settlement cash. External cash and its gross applications are separate measures; superseding payment revisions count once at the knowledge cutoff; each response states its coverage. It adds no table, role or document store of its own. Validate with the plan's independent examples and a stated read workload before widening beyond the first sources |

### Local proposal — structured power products

Proposed 2026-11-15; no agreed decision is changed. The
[investigation](structured-power-products.md) covers solar, generation tolling,
battery tolls/operating rights and standalone U.S. RECs. Reuse independent sides,
each with its own retained whole-term schedule, exact facility/right references
and common immutable scenarios. The proposed toll composition can express thermal
conversion, solar output rights and battery storage rights with explicit
technology-specific quantity/state rules. Coupled sides consume one consistent
operating plan through declared inputs and retain their own valuation contributions.
Begin tolling and storage with supplied feasible operating plans; propose complete
specified rights as unit instruments where arbitrary per-MW scaling is invalid. Shared
physical constraints require joint feasibility and explicit allocation. REC
issuance/ownership evidence stays distinct from current modeled PPA holdings.

The implemented supplied-plan perspective, operating constraints, terminal
policies and bounded REC eligibility/delivery terms are recorded in D412. Broader
meter/settlement and optional-right contracts require separate explicit choices.
No optimizer dependency, schema, financial default or automatic reinterpretation
of existing trades is selected. Existing PPA, heat-rate, certificate-holding and
settlement contracts retain their meaning.

The [industry contract conventions](power-contract-conventions.md) refine this
proposal: retain PPA, physical toll, storage-service and financial-payoff forms
according to actual rights; retain contractual schedules separately from
operational forecasts, submissions, awards and meter evidence. Resource-access
fees, accredited capacity, ancillary-service awards and environmental rights are
distinct. Initial/provisional market settlement requires an explicit new rule
and correction lifecycle; existing final-only fixing admission is unchanged.

## Clarifications that must survive implementation

- Applying one shock is separate from sharing one valuation. Different contracts
  consume the same shocked market even when they need different computations.
- Do not shock individual trades. Shock factors, rebuild dependencies and run
  the affected pricers.
- A factor can be a dependency even when the measured delta is zero.
- All instruments are unit-level, independently of market linearity. Future
  options at different strikes are different definitions; repeated references
  to one instrument reuse its unit value and apply their external quantities.
- A power/gas relationship must be an explicit recipe with units and delivery
  mappings. Correlation alone is not an instruction to propagate a pricing shock.
- A graph database is unnecessary; dependency ordering and reverse indexes are
  still required.
- Computation reuse cannot widen data access or replace current authorization.
- Dates, source availability, effective time and application revisions are
  different coordinates.
- Side schedule generation and valuation are behaviors, not only fields on a
  generic record. Inheritance enforces contracts; composition combines economics.
- Sibling visibility uses declared stable references and the instrument's pinned
  context. It is not unrestricted access to other records or recursive total PV.
- Combining physical and financial schedules preserves event identities, typed
  delivery metadata and explicit quantity links; dates alone are not join keys.
- Portfolio/book/trade are business objects. Instrument quantities and per-trade
  state belong directly to Trade; persistence rows are not additional business
  objects by default.
- Historical context selects effective business state and knowledge independently.
  Market observation/delivery dates and installation knowledge are different
  coordinates. Current authorization still governs historical access.
- Temporal joins include book/trade membership and market/reference bindings.
  Retained immutable definitions alone do not make those relationships historical.

## Choices to resolve before the relevant implementation

| ID | Choice | Required evidence / decision point |
| --- | --- | --- |
| O01 | Working decimal representation, precision and overflow limits | Multiplication/division, units, cancellation and deterministic parallel reduction; representative benchmarks; decide in core milestone |
| O02 | Initial quantity bases and normalized schedule rules | Common quantity/output basis, versioned per-side transformations, total versus rate quantities, one sign convention and payment timing; decide before bookings |
| O03 | Primitive factor schema, quote units and alias rolls | Dated gas and power examples with pillar mappings and no double shocks; decide in scenario milestone |
| O04 | First identity integration and bootstrap flow | Human/agent lifecycle, delegation expiry/revocation/redelegation, MFA/federation integration and credential custody; decide before an exposed application. The page assistant creates agent principals only through `ManageAgents` (D152); users delegate to them through standing, revocable grants with a maximum duration (D154, P28); redelegation, MFA and federation stay open |
| O05 | Company/workspace/book/portfolio scope relationships | Capability matrix, delegation/elevation and current security classification after historical book transfers; decide before persistent business operations |
| O06 | Approval thresholds and separation-of-duties defaults | Action classes, exact payloads, authority revalidation and atomic consumption; decide before enabling policy-controlled writes |
| O07 | Date-to-knowledge resolution implementation | Mandatory baseline date selector; qualify publication/commit semantics, valid interval storage under timestamp ties/regressions, consistent cross-scope cuts, dependency closure, lag and recovery before exposure. D435 removes generic context storage and its reclaiming requirement. |
| O08 | Historical engine retention and upgrade compatibility | Replay fixtures across a schema/model upgrade; decide before claiming exact historical replay |
| O09 | Initial model providers and supported capabilities | Common adapter conformance plus task outcomes; product operations remain provider independent. P27 proposes three protocol adapters for five vendors; conformance against a fake provider does not close this item, which stays open until real-provider task outcomes are recorded |
| O10 | Performance deployment envelope | The page target is less than one second (D142). Qualify supported data volume, network conditions, cold/warm behavior, concurrent clients and calculation workloads before broader performance acceptance. Page-assistant phase 1 performance acceptance waits on it (ai-assistant.md §13) |
| O11 | Audit, market-data and conversation retention | Access, redaction, deletion/export obligations and retained replay needs; decide before real data. The hosted page assistant keeps conversations until an installation needs a retention policy (D192) |
| O12 | Advanced P&L explain ordering and cross terms | Reconcile controlled multi-factor movements with full revaluation; later risk milestone |
| O13 | Option-side contribution and exercise-control accounting | Distinguish extra payoff from control of sibling obligations; choose/test adjustment or joint allocation, option coefficient and controlled quantity fraction without double counting; before support for options embedded in an instrument. Listed futures options are standalone instruments whose exercise books a separate future (D288) |
| O14 | Initial physical-side valuation conventions | Define delivery value, payments, quantity sources and commodity-specific location/clock schemas; before physical-product support |
| O15 | Supported lifecycle transitions and state dimensions | Define booking corrections, economic termination, due events, realized fixings and outstanding obligations; before enabling the associated command |
| O16 | Lifecycle occurrence identity and correction rules | Separate occurrence/action/attempt/effect IDs; define corrections, replay compatibility, current dispatch authority and duplicate/stale-job tests; before automatic lifecycle processing |
| O17 | Historical-context UI defaults | Visible date/time boundaries and time zone, simple versus advanced coordinate controls, coverage and lag labels; before historical UI acceptance |
| O18 | Exact supported temporal upper bound | Confirm the proposed reserved 9999-12-31T00:00:00Z sentinel across database, runtime and API; reject real values at/beyond it |
| O19 | First supported TOU and market-clock conventions | Choose product/feed-specific clocks, operating-day boundaries, holiday/DST policies, partial-interval allocation, weighted resolution mappings, rule retention and mixed-clock scope; qualify before automatic TOU or rate schedules |
| O20 | First supported futures valuation and settlement convention | Reconcile execution basis, settled/unsettled variation, remaining value/risk and closeout; resolve before futures PV or settlement; bounded fixed-total execution-P&L booking is separately defined by D73 |
| O21 | Multiple measurement bases for one commodity | Initial schema has one canonical dimension; add explicit volume/energy bases and state-dependent conversion inputs before supporting mixed-basis products |
| O22 | Reference verification, activation and entitlements | Complete source evidence, official series date checks, calendar coverage, scoped content approval and current use/display/distribution grants before real data activation |
| O23 | Reference capture numeric bound compatibility | Initial SQL rejects scale >18, magnitude >=1e24 and nonfinite values without rounding; qualify runtime/API compatibility and needed precision before real imports; this is separate from O01 working arithmetic |
| O24 | Market identity, value types and reference extensions | Review market-model.md; specify commodity measurement bases, quote/cash precision, per-day lots, locations/index components and typed market/static operand FKs before migration |
| O25 | Supported input/history/settlement policy inventory | Qualify role-specific selection, correction identity, variable/frozen inputs, sampling, publication and finality rules; reject unsupported combinations before activation |
| O26 | Remaining-day window and schedule qualification | Expiry-based current-contract advancement is agreed in D56. Choose current delivery month versus month containing next delivery day for daily/BALMO views; qualify clock/package boundaries, sequence coverage, listing eligibility and bounded generator parameters |
| O27 | Re-pinning an interval series' clock to a successor reference revision across tzdb releases | A series on an IANA-zone clock can be revised only while the installed tzdb release equals its pinned one (D127, D172); after a tzdata update its reads stay available and its revisions are refused. Required evidence: an identical clock contract, retained revision history and an audited re-pin; decide before phase B consumers depend on long-lived series |
| O28 | Per-catalog agent data scope | Tools read the workspace’s primary catalogs and explicitly declared dependency catalogs under current source authority (D192–D193), including authorized foreign-reference calendars. There is no per-agent catalog selector. Decide whether a future installation requires an additional per-version catalog restriction before enabling that policy |

Open choices are not reasons to stop independent implementation work. Choose
reversible details using documented evidence. Ask for product-policy decisions
when the alternatives change the user's intended behavior.

## Recording changes

When a decision changes, record the reason, affected contracts and compatibility
impact here. Update the architecture and plan to describe the resulting design.
Preserve the meaning of already-retained calculation artifacts; a new model or
numerical policy does not silently reinterpret an old result.

- **D42 amended by P26 (approved 2026-10-21):** an agent principal needs a role
  holding exactly the reads its tools make, and no person may hold it. Migration 0066,
  the page assistant's agent administration, adds the agent reader role as a seventh
  role template, alongside P26's `ManageAgents` and `UseAgents`. The six human
  templates and every existing assignment are unchanged: a trigger on role grants keeps
  the role to agent principals and agent principals to it, Users & access grants no one
  the role, and hosted provisioning grants its owner the six human roles by name.

- **D183 extends D161/D182 (2026-10-21):** saved managed graph outputs now have a
  typed persisted consumer in monthly indexed swap projections and the shared
  portfolio/worker path. Explicit published version binding preserves existing
  graph history; it does not infer activation by name. New schema baselines need
  operator review, and no hosted migration or worker deployment is implied.

- **D186 supersedes the active execution paths in D161/D181/D183 (2026-10-21):**
  the SQL panel executor and legacy futures-risk HTTP fallback are removed in favor
  of the connected graph and sole portfolio operation. Earlier decision and
  verification entries remain historical records. This is an explicit schema and
  API cutover: 0080 refuses saved recipes until an operator has reset/rebooked them,
  and 0081 refuses any retained risk jobs, including completed ones, pending an
  explicit operator archive/reset. Neither migration deletes data or silently
  transforms immutable financial history. The UI now exposes
  exact weighted mappings, compatible published monthly projections and typed
  quote/output scenario targets. Integer-kernel benchmark results are unchanged;
  they do not qualify this end-to-end financial path.

- **D192 supersedes P37 (2026-10-22):** the page assistant runs under `--hosted-pilot`.
  Migration 0087 binds hosted turns to their sign-in session and cancels them when it
  is revoked. `host.json` gains two required fields, so an installation's operator adds
  its credential key files and those fields, raises the database's connection limit to
  80 and installs the egress firewall rule in the schema window that applies 0087
  ([hosted-pilot.md](hosted-pilot.md)). The preview's provider check endpoint variable is
  renamed `OPENETRM_PROVIDER_CHECK_ENDPOINT`.

- **D45/D191 presentation refinement (2026-11-01):** assistant resizing preserves a
  640 px workspace beside navigation. When that and a 320 px assistant cannot fit,
  the assistant overlays the page; at 760 px and below it fills the window. Floating
  page controls stay beneath that overlay, and temporary space constraints do not
  overwrite the preferred width. Dense page and dock-pane controls reflow according
  to their available width rather than the browser viewport. This changes no
  financial inputs, permissions or assistant operations.

- **D221 refines D191 (2026-10-24):** a trade is open in the Blotter's side panel, not in a
  modal dialog, so the assistant is asked while it is open. Looking at names the trade at its
  revision, the ask's page report is unchanged in form for a trade, a new trade being entered is
  reported by its product and read by no one, and an amendment or a new trade under way holds a
  live move away from the page as any other unsaved edit does. D191's sentence that nothing can
  be asked until the trade's dialog closes no longer holds; its other rules stand.

- **D219 takes D217's latest instant and then-current floating context (2026-10-25; placement superseded by D217's header revision below):** both decisions open
  browsing on the latest close, so one mechanism now chooses it: the workspace's availability
  calendar, whose uniquely latest close is selected with the **Latest close** badge, and whose
  several closes at that instant open the calendar and select nothing (D162). A date's earlier
  close is no longer the latest close, a later close of the same date is a newer one, and the
  badge's basis is the latest instant rather than the newest date. Returning to working data
  opens it on that close, as D217 does, and the page reads it; applying a historical view still
  selects no close by itself (D219), as no badge states a default there. The As of control and
  its badge, the knowledge in use and live corrections float with D217's Context panel instead of
  sitting in the header (refining D76 and the header placement D162 describes); panels that slide
  over the page keep the floating band clear, and the Assistant launcher steps aside from a docked
  side panel. Presentation only; no schema, API or permission change.

## D205 — Native indexed physical payment preview

The bounded monthly gross indexed-payment contract explicitly binds the payment
side's index. Resolve native prices at the certified cutoff, apply its multiplier
and adder, multiply by each interval's contractual quantity, aggregate exactly and
round once per canonical occurrence. Reuse complete lineage, original segment
terms/due dates, final meter evidence and exact normalization. Collected prices
remain available source observations, not contractually final publications.
Missing or incompatible evidence refuses the whole preview. This adds no cash
acceptance, obligations, payment workflow or automated correction adjustment.

## D208 — Preserve original Side price applications alongside shared observation terms

`FloatingObservationPlan` serves both Side generation and booking resolution for
the six existing averaging modes. A payment retains each target interval,
observation ordinal, mapping rule and exact weight before shared observations are
resolved. The same payment evaluator values those applications and derives its
observation subtotals; the inspector does not calculate a second schedule.

Migration 0102 retains exact calendar and positive quantity authoring with
versioned reference relationships, complete identity comparisons and shared
per-Side admission. Existing economic identity versions and the two earlier command
signatures retain their meaning. General pricing windows, zero-weight means,
recurring booking and paired observations require separate qualified versions.

## D209 — Dependent selectors use applicable data and explicit date availability

Futures entry narrows exact listed contracts by commodity, exchange, product and
delivery date. Swap entry narrows indices by commodity/search and links quantity
choices to the selected quote specification. A unique applicable reference may
populate its control; ambiguous financial choices remain explicit. Parent changes
clear incompatible selections and prior results. Existing execution eligibility,
custom projections and all six observation modes retain their backend contracts.

Delivery-price calendars consume certified operating-day availability at one
resolved knowledge cutoff (migration 0103), with current source/reference authority
rechecked after certification. End dates stop at coverage gaps and the existing
read-window bound. Configured sources without published prices contribute no
choices. Swap delivery calendars use the existing managed observation/fixing rules
within the supported single-month booking scope. Unavailable days are disabled;
retained contractual dates remain visible separately from selectable alternatives.

Instant labels, including retained risk-job coordinates, use the profile time
zone. Contractual delivery and operating dates retain their declared market/date
semantics. The existing managed market-close calendar remains authoritative for
As of selection; lightweight navigation and paginated reference data are not
filtered by incompletely loaded client observations. Quantity conversion and power
TOU controls cascade only through their supplied applicable catalogs.

## D210 — Explicit swap entry templates and side-scoped choices

Entry follows Trade, Instrument, then Sides. Choosing a fixed/floating or
floating/floating instrument card applies the managed
`monthly_18_calendar_days_v1` starting template visibly: pay first / receive
second, zero floating spreads, monthly payments 18 calendar days after the last
delivery day, and no adjustment. This initializes only empty controls; switching
structure preserves user edits and never applies defaults to a retained trade.
The starting template does not select commodity, index, dates, quantity or
discounting. After a commodity choice, D209 may populate a unique applicable
index; ambiguous choices remain explicit.
Booking receives concrete side terms through the existing operations; missing
terms never acquire a backend fallback from the entry template.

Each floating side selects a commodity before its index, projection and compatible
unit choices. The fixed side has no commodity selector. Changing the reference
floating commodity clears the fixed price and incompatible quantity selection;
changing either commodity clears a nonzero spread and observation configuration.
The current swap model still requires compatible units and a shared commodity;
independent filters do not implement cross-commodity valuation.

New Trade also offers PPA and routes to the existing authorized PPA workflow,
where the user explicitly selects market inputs before entering a booking.

## D211 — Additional model-provider mappings

The page assistant adds OpenAI, xAI and Meta Responses mappings and Google's
streamGenerateContent mapping through the existing provider-neutral boundary.
[Provider adapters](provider-adapters.md) specifies fixed destinations, explicit
parameters, immutable per-vendor usage normalization and source confirmations.
Migration 0104 adds no prices, credentials, account attestation, model capability
versions or enablement. Meta's documented Responses usage now permits its own
confirmed mapping, replacing the earlier unconfirmed status under D150. Synthetic
conformance does not close real-provider qualification O09 or authorize a hosted
schema/application deployment.

## D212 — Shared interval data, masks and exact column arithmetic

Keep the audited interval-value store independent of TOUs, schedules and trades.
Reuse the shared UTC grid and bitmask foundation for TOU selection, alignment and
overlap. Request-owned compact C# columns hold factors, offsets, forecasts and
meter quantities with exact wide-value fallback and separate retained lineage.
Explicit kernels provide masked sums, products, dot products and aligned column
cross-products; they do not infer units, fill gaps, normalize weights or advance
knowledge. Current consumers are block shaping and PPA quantity preparation.
Hourly pricing is a calculated view under Curves & prices, and both interval
screens share a reusable table/plot widget with optional explicit refresh. Swap
Side payment schedules also consume that widget, retaining exact table values
and separate formatted displays alongside per-payment cash/PV plots.
[Interval data](interval-data.md) records contracts, measured workloads and limits.

### Swap entry and private intake reconciliation

The financial swap ticket explicitly labels its retained one-month notional as a
total applied independently to each side's delivery period. Price observation
weights do not repeat that quantity. Managed review rows apply each payment's
explicit allocation, membership direction and external quantity once. Normalized
unit calculations and exact lineage remain inspectable separately.

Independent fixed delivery dates do not depend on floating price coverage and are
never copied from another side. Fixed-price entry explicitly chooses agreed or
par pricing; calculation precision belongs only to the par calculation. These
presentation changes preserve existing stored definitions and trade economics.

Correction-following contexts select eligible final index observations; a later
preliminary correction cannot displace a final. Exact saved snapshot pins and
ordinary risk inputs remain frozen under the existing observation contract.

Private managed reference capture/import commands are included as a bounded
consumer of existing inactive intake storage. Source documents, credentials,
activation and certified publication remain separate. Current execution policies,
index-derived fixing schedules, connected valuations and durable result pins are
retained; no parallel fixing store or earlier migration sequence is introduced.

## D213 — Explicit model alias approval

Allow a model capability version to declare `fixed` or `alias` explicitly. This
supersedes P27's blanket non-repointing requirement for an administrator-approved
alias. The existing sourced identifier fields describe the selected policy. An
alias is permission to request that vendor name as it evolves, not evidence of
fixed model weights or permission to change provider, capability facts or prices.

Both policies accept only the requested identifier and the exact served identifiers
listed in that capability version. Unknown served identifiers fail before output;
no wildcard, prefix match or automatic discovery changes the allowed set. Calls
retain their requested identity, exact capability and price versions and the
identifier actually reported by the provider. A reported alias cannot establish an
underlying snapshot. Normal current-authority and account-attestation checks apply.

Migration 0105 labels existing versions `fixed`; its compatibility default and the
original command preserve the old fixed-only contract and exact retained retries.
New UI submissions require a choice; the extended command rejects null or unknown
policies. Existing versions stay immutable, and policy edits create a version so
running agents retain the existing `model_changed` boundary. This local change
does not authorize publishing, a hosted schema update or real-provider calls.

## D214 — Explicit financial swap quantity schedules

Agreed scope extends the fixing-capable monthly swap through explicit multi-month
quantities and recurring payments, calendar-day rates and declared total-contract
allocation, then MW integrated over selected delivery intervals. Physical gas and
power obligations are planned separately and do not gate financial booking.

Implement a new scheduled instrument/side version, preserving the original
one-period definitions and events. Reuse primitive monthly price/fixing/payment
plans; each SideSchedule owns the normalized quantity allocations used by PV.
Normalize sides independently and retain cross-side size as an exact rational
membership term. Apply the external first-side total once. Keep authored quantity
meaning and interval/clock evidence in immutable trade-revision records, separate
from reusable normalized pricing.

The initial supported relationship explicitly multiplies period-average price by
period quantity. It does not infer price weights from delivery power or allocate
a total from a unit/curve. Monthly payment records and side ranges remain
independent. Retained intervals and allocations support replay without current
clock regeneration; current authority and certified cutoffs still apply.

Migration 0106 adds exact typed relationships and explicit version boundaries.
Existing booked PV is not rewritten. Scheduled amendments stop before any retained
fixing/payment is due; due-payment processing, interval-price settlement and
implicit legacy upgrades remain unsupported. See [quantity contracts and numerical
checks](financial-swap-quantities.md). Standalone physical delivery remains later scope.

## D216 — Qualified swap authoring, intra-trade allocations and contractual P&L changes

Extend qualified monthly financial-swap authoring through the shared observation
capability catalog and explicit published projection references. Bulk edits name
the source, selected target periods and selected term groups before applying;
delivery dates and unselected terms remain independent. Observation quantities
are authored for their exact planned intervals, never inferred from delivery.

The bounded netting contract requires one trade, identical exact legal parties,
currency revision, contractual precision/lifecycle policies and contribution due
instant. Every gross allocation is explicit and direction/balance constrained.
A zero-net discharge is a retained noncash settlement record. Its gross
allocations reverse exactly; it creates no cash receipt or trading profit.

Under `closing_context_contract_changes_v1`, contractual changes use the selected
closing market and certified context. New-trade economics are its closing
remaining value plus its contractual cash. Future undetermined amendments are
revised minus prior terms valued in that same context. Continuing-contract
movement is evaluated independently using the prior terms; no residual is labeled
market P&L. Book transfers, settled-period rewrites and ambiguous continuity remain
unsupported. D215's gross rounding, finality and correction policies are retained.
Future-amendment qualification examines every intervening revision, including
new-trade amendments and unchanged endpoint round trips. A changed period must
start after the amendment's effective instant (UTC midnight for date-only terms;
retained first delivery interval for clocked power), and must not already have a
determination. Exact currency and quantity basis remain unchanged through the
whole chain. Prior/revised definition bundles resolve independently under closing
authority. Capability documents record the implemented gates and limits.

## D217 — Explicit temporal browsing defaults and shared date controls

User-authorized usability change, implemented locally. Initial market and PPA
browsing selects the uniquely latest offered market instant. Equal-time exact
closes remain an explicit choice; an existing selected close is never replaced
because another close becomes available. Working reads retain current knowledge;
the shared context distinguishes working, unapplied and retained selections.

The shared date and knowledge controls sit directly in the page header, in
ordinary document flow. As of remains visible; the less-used As known on field
is collapsed under a current/unapplied/historical knowledge summary, with an
explanation of recorded-information cutoffs. There is no floating, draggable or
minimized shared widget and no saved placement.
Market screens use one As of selector. A working close selection also sets the
context's business date to that exact close's UTC business date, using the
managed current-knowledge capture. Clearing a working selection clears both
coordinates. A changed date invalidates prior date-dependent results and its old
cutoff before capturing the replacement; a failed capture leaves no usable old
context. As known on selects the knowledge cutoff without offering an independent
market/business-date pair. Historical close choices retain their certified
context and must share its business date. Changing the day of a historical view
requires returning to working data, choosing a close and applying the desired
cutoff. Reference and date-library screens use their native business-date input
in place of the price-close selector, supporting dates without available prices;
no screen displays two date selectors. Their end-of-day capture and explicit
Apply remain unchanged. Jobs & Infrastructure exposes the same native business-
date/knowledge controls for saved valuation reports to market-data readers. Job
and node status remains the current authorized operational view, explicitly
labeled separately; the header does not backdate job commands or telemetry.
Unapplied header edits block saved-report reads until Apply succeeds; navigation
to the current operational directory does not apply financial date edits.
Existing amendment guards run before actual date, knowledge or context changes;
revealing or focusing the cutoff does not discard edits.

Built pages fingerprint application entry and stylesheet URLs from their emitted
bytes. New markup therefore requests its matching assets even when a browser
retains earlier files at the unversioned paths. This changes presentation asset
identity only; business data, permissions and calculation contexts are unaffected.

Changing an effective date requests `end_of_day` with the user's display time
zone. The managed resolver selects the latest occurrence of that local day's
final microsecond and caps it at certified current knowledge. Missing time zones,
nonexistent local times and uncertified historical cutoffs remain structured
errors. The resolved cutoff is editable and historical selection still requires
Apply. Market close dates, delivery windows and effective dates remain distinct.

Market/reference/trading screens share the existing context operation in the
page header. Interval data, interval prices, delivery prices and PPA retain their
native explicit cutoff/window controls; presentation does not enable unsupported
historical-session operations.
Interval data initially reads a trailing 24-hour window ending at the newest
non-withdrawn interval of its selected series under its certified cutoff.
Delivery browsing selects the source with the latest available delivery date and
reads that one market day. Source and date choices remain visible and editable;
empty catalogs/series return an explicit no-records state. Metadata availability
and historical cutoff validation remain authorized backend operations.

The Assistant launcher floats at the lower right. Hiding it is a remembered
per-profile browser presentation preference, reversible in Profile. It changes
neither agent authorization nor retained conversations.

## D218 — Generic trade bindings and typed instrument PV

Implement the existing Trade → Instrument/Quantity architecture directly in the
managed model. Trade owns stable occurrence bindings with external signed typed
quantities; futures-specific execution facts are separate immutable values and
contain no second booked quantity. Existing storage identifiers, public booking
contracts and economic identity versions remain unchanged.

Portfolio and risk evaluation call `Instrument.PV(UnitValuationContext)` and
validate its typed money/quantity result and exact originating context. Instrument
contracts own product-specific binding validation, workload estimates and
lifecycle valuation dispatch. The scenario engine does not branch on concrete
instrument types. Linear booked-size scaling is an explicit capability.

A managed cash-settled `ForwardContract` uses canonical long indexed-minus-fixed
unit economics and existing independent sides. Signed trade quantity expresses
direction. Complete equivalent definitions can be interned; shared sides can
reuse valuation only under the same scenario, dependency fence and resolved
discount provider. New persisted forward booking and futures settlement PV remain
outside this increment. See [implementation contracts](instrument-contracts.md).


## D224 — Typed curve evaluation and explicit saved lookup policies

Implement `CurveBase<TRequest,TValue>` with asset-price and discount-factor
families. Keep exact contract identity, delivery containment and point dates
separate. Select lookup method, date axis, span, boundaries and implementation
explicitly. Linear price interpolation uses exact integer day weights in the
existing connected graph so scenario risk follows the actual endpoints.

Extend custom recipes with a typed panel/date `lookup` operator and explicit
daily delivery output semantics. Persist its policies on the exact recipe
version; retain native and published parent graph dependencies. Existing daily
custom-projection bindings provide the booking and risk consumer. Do not create
market contracts for date queries. Existing saved graph canonical evidence is
preserved when no new behavior is declared.

Delegate payment discounting to `RatesCurve` using the existing rate construction
and log-discount policies. Keep interpolation selection on the existing currency
mapping until a separate persisted-contract migration is supported. Broader rate
construction and rate scenario coordinates remain unimplemented. See
[curve evaluation](curve-evaluation.md) for executable coverage and limits.


## D226 — Supported reference demos and retirement of disconnected catalogs

Remove the unused cash-rounding reference table and its viewer category with an
atomic migration that refuses retained rows, stale snapshots and unexpected
schema dependencies. Preserve the executable explicit settlement-rounding policy.

Populate supported rate reference data through a separate, explicitly pinned
synthetic market bundle. Per-category reference browsing can inspect that bundle
without replacing existing valuation references. Supplemental reads, booking,
retained terms, discount mapping and risk must use the selected exact references;
frontend commodity/calendar/clock choices remain scoped to that market.
Single-period entry and draft pricing support these exact supplemental references
as scheduled entry does; supported sampling determines new-entry eligibility.

Inbound FK counts alone do not classify a table as unused. Preserve child tables
with validated outbound FKs and named runtime consumers. See
[reference coverage](reference-data.md#reference-coverage-and-retirement).

## D227 — Typed contractual quantity factors

An explicitly selected `factor_scheduled_financial_swap_v1` composes two floating
scheduled sides in distinct commodities and one exact currency. Its positive
`contractual_quantity_factor_v1` has exact numerator and denominator quantity
references and pins `consistent_exact_unit_ratios_v1`. First-side quantity entry
uses the existing supported schedule bases; `factor_of_first_side_v1` derives
the second side without a second authored amount or allocation.

The managed compiler converts each first-side quantity to the denominator,
multiplies the contractual scalar, rebases to the numerator and converts to the
second quote's native quantity. Conversion paths, commodity, measurement basis
and dimension come from the immutable database reference version. Calculations
retain exact rational values through final cash rounding. Aligned delivery
periods and equal normalized shares enforce the factor in every period. Each
side retains its independent observation and payment terms. Market shocks never
change contractual sizing. Factor units/value and implementation versions enter
economic and settlement identity; equivalent unit expressions retain distinct
selected contracts. Prior swap versions and their identities remain unchanged.

Supplemental swap markets resolve their reference revision from the selected
sealed model's exact foreign key, under the same certified knowledge context and
current authorization. Reference caching requires an identical catalog/revision
pair and rechecks authority. Publishing a compatible unit/reference version and
an explicitly configured consuming model is data/configuration work. New
conversion algorithms or schedule semantics still require a versioned release;
missing paths or ambiguous financial behavior raise structured errors.

See [factor contracts and qualification](factor-swaps.md).


## D228 — Booked terms and explicit change review

An unavailable editor choice identifies the value saved on the trade and explains
that its absence from the selected context does not change the booked terms.
Amendment previews compare the authorized saved revision with validated proposed
terms on the backend. The ticket shows booked and proposed values, the revision
and the required amendment action. A saved custom projection is a trade term in
the present storage contract; replacing it uses the same amendment workflow.
No generic acceptance can bypass that operation. New input invalidates the review.

Display metadata, market observations, valuation configuration and contractual
changes have separate lifecycles. This increment introduces no economic-index
publication, cross-version migration or valuation-configuration acceptance
operation. A future publication workflow must classify changes, qualify their
effective/knowledge coordinates and show affected trades before offering an
authorized action. Earlier trade revisions and calculation contexts remain intact.

## D229 — Shared PPA portfolios and dimensional heat-rate sides

Admit PPA bindings into the common blotter and connected portfolio-risk report,
using their independent interval sides and the exact admitted interval market.
Select `estimate_until_actual_v1`: estimate pending quantities until the meter
deadline, then require actuals. Retain this policy and certified interval read
contexts with queued runs. Label the monetary measure “Value excluding overdue
cash” and retain complete PV, overdue known and overdue estimated companions;
do not present it as an ordinary outstanding PV. Whole-scope exact input-bundle
compatibility remains required. Worker reads require the exact live bound attempt
and current service and represented-user authority.

Use the D227 `factor_scheduled_financial_swap_v1` contract for heat-rate demo
trades. Its typed quantity factor and qualified unit conversions derive the
second floating side's schedule. Both sides retain independent price and payment
terms and share the existing managed PV and settlement operations. Present these
bindings as heat rates in the common blotter and risk evidence. Do not introduce
a second quantity-conversion contract.

The standard isolated preview seeds 37 synthetic bindings, including eight
heat-rate and five PPA bindings. See [demo instruments](demo-instruments.md) for
coverage, numerical evidence and remaining limits.

## D230 — The delta ladder shows the server's factor totals as returned

After a risk run, the desk's **Ladder** lens shows the report's per-factor
totals: one row for each shocked factor, grouped by its curve, and one column for
each book, valuation measure and currency the run returns. A cell is the server's
delta, up P&L or down P&L for that factor, book and measure, displayed through the
backend amount formatter. The ladder never sums rows, books, measures or
currencies, converts units, or shows a missing total as zero: rows are separate
shocks and can repeat one exposure at two levels of the curve graph (an input
quote and a computed point built from it). A factor returned twice, or two totals
for one column, refuses the ladder. A row opens a Contract panel listing the
positions its shock moves, from the same report. Totals across books, a choice of
one curve level and quantity-equivalent units need server-side contracts and
remain work. See [the delta ladder](delta-ladder.md).

## D239 — The page assistant reads the person's own jobs on Jobs & Infrastructure

Decided by the owner on 2026-10-26 ([devops-assistant.md](devops-assistant.md)).
Jobs & Infrastructure becomes a page the assistant reads. Read jobs returns only
jobs owned by the signed-in person, as the delegator of the turn's grant: their
terms, state, version, editability and runs, audit actions and command receipts.
That holds for a job manager or installation operator too; another person's job
reads like an unknown one (`job_not_found`). Jobs are current operational
records: the read binds no market context, is labeled with its read instant and
is refused under a historical view (`jobs_current_only`). The database holds no
container output, and this decision adds none. Runtime set `turns_v6` adds
`jobs.list_v1` and `jobs.history_v1`; migration 0119 implements them.

## D240 — Agents stay read-only; job changes are prepared and confirmed by the person

Decided by the owner on 2026-10-26. The agent may prepare a create, update,
pause, resume or cancel. The change takes effect only when the person confirms it
on the page, through the ordinary job operation under their own sign-in. The
job's owner is the person and it carries no delegation. Executing a change after
an in-turn confirmation under a delegated `RunJobs` was considered and rejected.
Not yet implemented.

## D241 — ReadJobs

Decided by the owner on 2026-10-26; amends D42 and ai-assistant.md §5.4. A new
permission, `ReadJobs`, is held by the six human role templates that hold
`RunJobs` and by the agent reader role. The agent reader role then holds exactly
`ReadJobs`, `ReadMarketData`, `ReadTrades` and `ReadTradeParties`. Agents are
never granted `RunJobs`, `ManageJobs`, `LaunchWorkloads` or `ManageInfrastructure`.
Job reads record the access `job_access` under `ReadJobs` in no catalog. A job's
owner and scope never change, which a trigger refuses for any ordinary update
(a superuser can still disable triggers), so the permission in the
workspace is all the source-access and replay rechecks need.

## D242 — Proposal provenance and single use

Decided by the owner on 2026-10-26. An executed proposal records an exact foreign
key to its preparation step and whether the person confirmed it unchanged in
`automation.audit`. A proposal is used at most once, keyed to the request identity
that used it, and can be reviewed for one hour after its step. Not yet implemented.

## D243 — The changes an agent may prepare

Decided by the owner on 2026-10-26. Create proposals cover `worker_check` and
`swarm_job`. Update, pause, resume and cancel cover the person's own jobs. An
agent never prepares changes to collection schedules or infrastructure, run again
or the resolution of an uncertain launch. Not yet implemented.

## D244 — Prepared job changes state every term

Decided by the owner on 2026-10-26. A preparation names every term explicitly.
Nothing is defaulted or inferred, and a missing or conflicting term is a
structured refusal. Not yet implemented.

## D245 — Each agent version sets its time per read

Each agent version states a time per read (`readSeconds`), set in Settings › AI with its
other limits: 1 to 30 seconds and never more than its time per turn. The database
enforces both bounds; a save without the field is refused. A tool read runs until it
returns, its time per read passes, or its turn's deadline, whichever comes first. A read
stopped at its time per read ends the turn `limit_tool_read`, a code of its own; one
stopped at the deadline ends it `limit_elapsed`; any other failed read stays
`tool_failed`. Each stopped read records its step with the instant and accesses it read
under and is logged once as a warning naming the bound, its tool and its operation,
never its input. A read that fails once its bound has fired counts as stopped by it. The
database holds the same bound: an agent read's transaction sets `statement_timeout` and
`idle_in_transaction_session_timeout` to the time per read before it binds, so a read
whose API can no longer cancel it ends its transaction, and releases the epoch row,
within twice its time per read. The agent read pools' command timeout is 30 seconds,
the hard maximum, so no single command of a read is cut off sooner; the other pools keep
5 seconds.
Migration 0120 adds the field. Versions saved before it ran under runtime sets whose
`ToolRead` bounded every read at 5 seconds, so each takes 5 seconds, or its time per
turn when that is less. The runtime set becomes `turns_v7`, which every new turn records.
This replaces the runtime set's `ToolRead` that D184 describes.

On the hosted pilot, Blotter and trade reads of the page assistant exceeded 5 seconds:
the page's own Blotter read took about 2.7 seconds and one swap's editor read about 3.1
seconds, before the agent's read adds its own session and amount display. Every such
read was cancelled and reported only as a generic failure, which the API did not log.
A read cannot simply be bounded by its turn alone: it holds the security epoch row
`FOR SHARE` until its transaction ends, and access-control changes (grant, revoke,
Retire, role changes) take that row `FOR UPDATE`. The hard maximum bounds how long one
read can hold such a change back. A change sent while a read holds the row can still
fail on its own 5-second command timeout and must be sent again. The epoch is one row
for the whole system and `FOR SHARE` holds do not conflict with each other, so
overlapping reads in any workspace could keep it held long enough to starve such a
change; a longer time per read makes that more likely. This has not been measured.
Faster reads, and reads that do not hold the epoch row throughout, remain separate
work.

## D246 — Other-version PPAs in the Blotter

A PPA trade is booked under exact definition and reference versions, which every
binding of its revision names. Market data selected at a close uses one pair of
versions. Since PPAs joined the Blotter, a book holding one PPA booked under other
versions refused the whole read with `pilot_close_inputs`. On the hosted pilot,
eleven synthetic PPAs installed with their own reference catalog made every Blotter
read that included their book fail.

The Blotter is a report, so it follows D220 instead. A PPA trade any of whose
bindings names other versions than the selected market data is listed whole, so no
total holds part of a trade. Each of its positions has `unavailableReason`
`other_definition_versions`, shown as **Not valued** with "Booked under other
reference data versions". Its present value, complete PV and overdue balances are
null, never zero. Its booked facts are those it was booked with: trade, binding,
revision, book, parties, delivery, coverage and contract MW, with its quantity
specification and currency named under its own reference revision and its own
definition revision. They are never translated into the selected versions, so a pivot
keeps them in their own groups. No curves are read for such a PPA, so each is its own
market, `ppa_instrument:<instrument id>`, labelled "PPA · " and its instrument
reference. A reference catalog the reader cannot access refuses the read with
`access_denied`, as before. A booked reference revision the close's context does not
see, because it is not in force at the close's date or not yet known by its cutoff,
refuses the read with `pilot_close_inputs` and the reason
`reference_not_visible_at_close`, naming the trade's bindings, once access has been
checked again; no check covers that case yet. PPAs booked under the selected versions are valued as before, in the same
read.
Valuation totals leave the listed trades out and count them in `unvaluedPositions`;
trade counts and quantities count them as booked facts.

Whole-book consumers keep their contract. Close risk, a portfolio risk run and a
generated pilot close still refuse a scope holding such a PPA with
`pilot_close_inputs` and the affected bindings, so the Blotter's Risk report over that
scope is refused. Leaving such PPAs out of risk runs, as D220 does for futures and
swaps, is not implemented. Valuing a PPA under its own versions beside positions
valued under others is not implemented either.

## D247 — Tables in answers

Agent instructions ask for small comparison tables, but the panel drew only paragraphs,
lists and code, so a table showed as lines of pipes. The panel now draws a pipe table
with a header row, a separator row of dashes for each column and rows of the header's
width as a table. Each cell holds text nodes, with the same emphasis and code spans as
a paragraph. Pipe text in any other shape stays literal. Nothing else changes: HTML,
links and images stay text, URLs are not linked, and charts remain cards (§10.2), which
are not implemented.

## D249 — Each agent version sets its history window

A follow-up sent every earlier turn of its conversation (§7.6), so a long conversation
eventually crossed its version's input limit and failed `limit_input_tokens`, and could
only start over. Each agent version now states a history window (`historyTurns`), set
in Settings › AI with its other limits: 0 to 1,000 earlier turns. The API refuses a save
without it and the database enforces both bounds.

At ask, the database considers only the conversation's latest `historyTurns` earlier
turns by ordinal. Of those, each is included or withheld as before: withheld when its
owner can no longer read a source it used or the covering grant no longer lists a
permission those sources needed, and named by a step. The turn records the included
turns (`included_turns`) once, with its other ask facts, so a repeated ask answers with
the same record. A turn before the window is neither sent nor reported withheld. An
included turn's sources still join the new turn's source set and every recheck,
together with the sources of the turns it included, which may lie before the window. A
window of 0 sends no earlier turn.

The window bounds history by turns, not tokens. The version's input-token limit still
bounds what each turn sends, checked against reported usage as before; a turn whose
window, tool results or own question exceed it still fails `limit_input_tokens`, and the
panel still offers a new conversation. Nothing is estimated or trimmed to fit.

Migration 0121 adds the field. Versions saved before it sent every earlier turn, so each
takes 1,000, the largest window, which still sends every earlier turn of a conversation
of up to 1,001 turns. The migration refuses to run if any conversation already holds
more than 1,000 turns, whose next turn would otherwise send fewer than before. A
conversation of an earlier version that later grows past 1,001 turns sends its latest
1,000. The worker and runtime set are unchanged.

The window that applies is the asked version's, over earlier turns of any version. It bounds
what is sent, not the work of an ask: the source walk behind withholding and every
recheck still follows included turns back through the conversation, so an ask's cost
grows with the conversation's length. This has not been measured for very long
conversations.

## D250 — PPA bookings in the page assistant

On the hosted pilot, Read current page on PPA bookings returned `page_not_supported`,
so a question about the PPA a person had open got no answer. The page's two views are
already reads the assistant has: the inspected trade is the editor read the Blotter's
trade view of a PPA makes (`TradeReads.PpaTrade`), and the listed book is the page's
directory read. So both go through Read trades, which an agent version that reads the
Blotter already has switched on, with no new tool, permission or migration.

- The page reports the inspected PPA as Read trades' trade view with instrument type
  `ppa` and its revision, or the listed book as `{"view":"ppa_book","bookIds":[book]}`
  with every other member null. Before a book is listed it reports no book, Looking at
  says to load one, and nothing is asked; ask refuses such a report
  `page_report_invalid`. A trade view of another instrument type is refused too.
- `trades.ppa_book_v1` reads the whole book in one directory read of at most 64 trades
  and rechecks the book's scope, as the page's own read does. A larger book is
  `result_too_large`, never a partial list. The result lists each trade as the page
  does, with its revision, event, exact definition and reference versions and number of
  bindings, and the cutoff; never the booking request, actor, reason or memo. Its step
  records every reference catalog the read checked, so a revoked one hides the answer.
- Both bind the turn's pinned context, cutoff and frame. The PPA reads take the context
  the trading read already bound instead of capturing one, so neither these reads nor
  the existing PPA trade read capture or take the capture lock (D184). PPA bookings
  keeps its own market inputs and knowledge cutoff, which the read does not follow;
  Looking at says the read is at the context shown below it. A PPA the pinned
  knowledge holds at another revision is `page_selection_unavailable`; a page report names the inspected revision. A book or
  PPA trade the pinned knowledge does not show at all is refused `access_denied`, as
  the database's PPA scope read does not tell it from one the reader may not read.
- The database's navigation targets list only the pages Navigate opened before, so
  PPA bookings is readable but not navigable: Navigate refuses the page and any target a
  PPA book read issues `tool_arguments_invalid`. An inspected PPA's target opens it in
  the Blotter, which reads the same trade.

Delivery prices stays unsupported: its read, `power_data.read_prices`, captures a
date context, which tool reads never do (D184), so it needs a read that binds the
pinned context without capturing.

## D251 — Saved views in the sidebar

People asked for the views they keep in the Blotter to sit in the sidebar like pages,
and for PPAs to be one of those views rather than a page of their own.

- A saved view records whether the sidebar lists it, as `sidebar` in layout version 5.
  Save view has a Show in the sidebar choice, unchecked for a new view. The API and the
  page refuse a layout without a true or false `sidebar`, and a stored version 4 view is
  listed as an earlier format, as earlier versions are; nothing is migrated.
- The sidebar lists the flagged views of the person signed in under the Blotter, in the
  order the API returns them (by name), read when the workspace opens and again whenever
  the Blotter reads its views. Choosing one opens the Blotter on that view, read afresh,
  as choosing it from the saved-view list does; a view deleted elsewhere is refused with
  a message instead of opening another. The entry of the view the Blotter shows is
  marked; while it shows no listed view, the Blotter is.
- PPA bookings keeps its page, opened from New trade's Open PPA bookings, and its group,
  Trading, but has no sidebar entry. The Blotter lists, values and shows PPA positions;
  its PPA panel says that forward amendments and termination are made in PPA bookings,
  which New trade opens. A reader who cannot book no longer reaches that page.

## D252 — PPAs the market data cannot price, in the Blotter

The Blotter prices the PPAs of a read together, so a single PPA whose delivery the
selected market data has no price for refused the whole read, futures and swaps
included. Since New trade needs that read (D251), it also closed booking. In the owned
PPA fixture a one-day profile PPA in 2031 did exactly that: at the later closes no
period block of its shaped curve covers that day. The PPA page's own book valuation
refuses the same book at those closes, so the refusal is the market data's, not the
Blotter's.

- The refusals that mean the market data has no price for part of a delivery are:
  `interval_block_coverage` (no period block of a shaped curve covers an interval),
  `interval_curve_coverage` (a marked curve has no interval there),
  `interval_actual_missing` (a due actual was not collected), and a frame that leaves
  out a projection a trade needs (`pilot_close_inputs` naming those trades with
  `missing_curve_view`). An interval two period blocks cover is an ambiguous
  definition, so it keeps `interval_block_partition` and is not one of them, nor is a
  shape or quantity series integrity error (`interval_shape_coverage`).
- A refusal naming its trades lists those trades. Price-source admission attributes
  other supported market refusals to their declared coverage. Those are listed whole, as
  D246 lists other-version trades, with `unavailableReason` `unpriced_delivery`,
  shown as **Not valued** with "No price for part of its delivery at this close". The
  rest are then priced together as before, so their values are those of a read
  without the refused trades. Pricing a trade depends only on its own spans, so a
  trade refused alone is refused in any read that holds it.
- The owner amendment of 2026-10-29 adds two retained-artifact refusals:
  `side_schedule_missing` and `side_schedule_unsupported` (an unsupported retained
  schema or generator). Every binding of an affected trade is listed with
  `unavailableReason` `needs_rebooking`, shown as **Needs rebooking**, and distinct
  exact `unavailableCodes`. Its monetary values remain null. No booked schedule
  is regenerated or loaded through a compatibility path.
- An affected group's complete valuation total remains null with
  `valuationUnavailableReason` `needs_rebooking`, even when healthy positions in
  that group have exact values. Healthy position values, unaffected groups and
  booked counts remain available. Existing explicitly excluded market-coverage
  subtotals retain their D246/D252 policy.
- Any other refusal, including corrupt manifests/content, ambiguous geometry,
  missing authority or cancellation, or a market refusal that appears only when
  trades are priced together, still refuses the read. Nothing is priced from a default.
- Existing other-version and market-coverage subtotals leave those trades out and count them in
  `unvaluedPositions`, as D246 does. Like an other-version trade, each listed trade is
  its own market, `ppa_instrument:<instrument id>`, with no curves, so a pivot by
  market does not group it with its curve. Whole-book consumers (close risk, portfolio
  risk runs and the PPA page's book valuation) keep refusing such a scope.
- Report admission collects artifact refusals once per unique instrument and
  attributes market refusals using price sources, before quantity history and the
  valuation graph are prepared. Identical declared price windows share a probe
  within the same pinned operation; native source reads may be reused only under
  that exact curve, context and coverage. The remaining whole trades share one
  quantity/valuation preparation and valuation pass. There is no retry which fully
  prepares and prices every trade on its own.
- These exclusions belong only to the Blotter report. Direct PPA valuation,
  portfolio/close risk and their full-scope admission remain strict under D197.
  Current authority is rechecked when immutable schedule content is reused;
  report recovery from a missing artifact does not recover permission or integrity errors.

## D253 — One side model: parameters, a whole-term schedule, rows read from the graph

Status: decided by the owner (2026-10-28) as the target model; not implemented. This
record states the contract the implementation must meet and the evidence that
qualifies it. Until then the current side families below remain the implemented
behaviour.

### Why

A PPA is a sided instrument like a swap, but today it is priced through a separate
side family. `PpaFixedSide` and `PpaFloatingSide` restate what `FixedSide` and
`FloatingSide` express, with their own price terms and an interval schedule that
holds no rows. Swaps, for their part, keep one delivery period and one payment per
`FixedSide` or `FloatingSide`, and express a multi-period swap as a side made of
other sides (`MonthlySwapSide`, `ScheduledSwapSide`). Two row types,
`SidePaymentPlan` and the PPA's prepared interval rows, describe the same thing.
This keeps PPA booking apart from New trade and makes one side editor impossible.
D84 already asks for small, behaviour-based side families; this record says what a
side of each family is.

### The model

- **A Side is its parameters for the whole term of the trade.** It holds:
  - delivery terms: the term's start and end, a granularity (month, day or
    interval) and the clock or calendar that granularity is counted on;
  - a quantity rule: a fixed quantity per period, an explicit quantity per period,
    metered volume, a profile, or accredited capacity, each with its unit;
  - a price term: fixed (flat, escalated or stepped) or index (curve, multiplier
    and adder);
  - for an index price, an observation rule: the monthly index, equal or weighted
    daily fixings, or the curve's price for each delivery interval;
  - a payment rule, as today's payment conventions express it.
- **No side is made of other sides.** `MonthlySwapSide` and `ScheduledSwapSide`
  are removed: a monthly swap is one side with monthly granularity, and an
  explicitly scheduled swap is one side whose quantity rule lists a quantity per
  period.
- **The side families are the D84 families.** `FixedSide` and `FloatingSide` price
  payments for swaps and PPAs alike. Physical delivery stays its own family
  (`PowerPhysicalSide`, `CertificateDeliverySide`, `CapacityDeliverySide`), as a
  delivery is not a payment; those sides follow the same parameters, schedule and
  rows pattern. `PpaFixedSide`, `PpaFloatingSide` and the PPA-only price term
  types are removed; escalated and stepped prices become price terms of
  `FixedSide`, available to swaps too.
- **`Side.GenerateSchedule()` builds the schedule for the whole term from the
  side's parameters alone**, deterministically. A schedule is a list of
  `ScheduleRow`s, one per delivery period or interval. A row holds:
  - its delivery window, and for an index price its observation window;
  - its payment date, from the payment rule;
  - references to the graph nodes it reads: the price point or points it
    observes, the source of its quantity when the quantity is data (metered or
    profile), and the discount factor of its payment date.
  A row holds no market value. `SidePaymentPlan` and the PPA's prepared rows are
  replaced by `ScheduleRow`.
- **Values are graph lookups.** A row's price, quantity, amount and PV are read
  from the calculation graph (`GraphSession`) of one market scenario. A shock is
  applied to the graph, never to a row, a side or a trade; the session recomputes
  only the nodes downstream of it, and each row re-reads its nodes. The schedule
  shown for a scenario is therefore the schedule evaluated under that scenario,
  and its rows change exactly where the shocked inputs reach.
- **PV.** `Side.PV(context)` evaluates its rows under the context's scenario and
  sums them: price × quantity, discounted to the row's payment date.
  `Instrument.PV` sums coefficient × `Side.PV` over its memberships, and the trade
  scales by its booked quantity once, as §3.2 already requires. The multiplication
  belongs to the side, which owns the price term and quantity rule; the schedule is
  the shared description of the term that settlement, dependency declaration, the
  Blotter's detail rows and risk all read, so they never disagree about the rows.
- **Risk** stays base, up and down PVs of the same instruments under shared
  scenarios. A side declares its dependencies from its rows' graph references, so
  a scenario that touches none of them reuses the side's value.

### Every sided instrument, and every schedule shown

Amended by the owner (2026-10-28).

- **Every sided instrument follows this pattern.** Every instrument that is a
  `SidedInstrument` (forwards, financial swaps, monthly and scheduled swaps,
  cross-commodity swaps such as heat rates, and PPAs) is made of sides that each
  generate their schedule; none keeps a pricing path of its own. A futures
  contract stays a leaf instrument with no sides, as D110 decides.
- **A sided position shows the schedule of each of its sides.** The position's detail
  lists its instrument's sides, and each side's schedule as rows evaluated under
  the selected close or scenario: the delivery window, the observed price, the
  quantity, the amount, the discount factor and the PV. Each side's rows sum to
  its side PV, and the sides with their coefficients sum to the instrument's PV
  as the Blotter reports it. It reads the same schedule the valuation reads, from
  the backend; the page does no pricing. How a long schedule (a PPA's tens of
  thousands of intervals) is shown, for example by month with a month's rows on
  request, is open with the row-node question above.
- **The detail opens under the position's row.** Choosing any position, a future's
  included, expands its
  detail beneath that row in the Blotter, in place of the docked side panel's
  Position mode. New trade, Risk report and the assistant keep the side panel.

Amended by the owner (2026-10-29): the inline control says **Close position
view**. Double-clicking an individual trade row opens a separate, read-only
window for its Terms, History and schedules. That window retains the selected
snapshot, resolved knowledge context, trade binding and revision; every backend
read still checks current authority. It does not advance the parent workspace's
context or expose booking, amendment or settlement actions. A missing context or
denied read clears the detail rather than substituting current data.

### Bounds and choices still open

- Whether each row is itself a graph node (its amount depending on its price,
  quantity and discount nodes), or the side reads node values and sums. Row nodes
  give drill-down and recomputation directly from the session; a PPA has tens of
  thousands of interval rows, so this needs a bound on graph size or month-level
  row aggregation, and a benchmark that names rows, nodes, scenarios and memory.
- How existing trades move to the new definitions. The economic identities of the
  sides change, so stored swaps and PPAs are rebooked under new definition versions
  (no migration shims, per the repository's no-backwards-compatibility rule). On the
  hosted pilot this is a reseed.
- Futures are unchanged: `FuturesContract` stays a leaf instrument (D110), and
  `ForwardContract` composes the new sides.

### Qualification

- Every current swap and PPA valuation check gives the same exact PV under the new
  model, row by row where rows are comparable, before any old type is removed.
- Schedule generation is checked from parameters alone, independently of
  valuation; valuation is checked row by row.
- A shock check shows that only the rows reading the shocked nodes change, and
  that the side and instrument totals change by the sum of those rows.
- Each sided position's detail shows every side's rows, whose amounts sum to the side
  PV and, with the coefficients, to the PV the Blotter reports.
- Independent adversarial review, as the change touches numerical correctness and
  scenario reuse.

### What follows

New trade offers a PPA as a third product, with one side editor for swaps and PPAs
(D251's follow-up), and amend and terminate move into the PPA's detail under its
row. That work
starts after this model is implemented and qualified.

### Rows and roots

Amended by the owner (2026-10-28, D258). A schedule's rows are D258's logical rows:
observations, applications, averages, quantity steps, amounts and discount and
valuation steps, joined by edges, rather than one row per period. Each delivery
period or interval has one contribution. `Side.PV` sums the side's PV contributions
and roots only, and the Blotter's detail shows contribution rows, whose amounts sum
to the side PV. The schedule is retained when the side is booked and loaded for
valuation.

### Cutover without legacy paths

Amended by the owner (2026-10-28). Implement the new whole-term side and retained
schedule contracts directly. Remove compatibility wrappers, dual-format readers,
old-definition fallbacks and legacy booking routes. Existing definitions are
explicitly rebooked or retired; missing financial terms are not invented to keep
an obsolete definition executable. Private one-time rebooking tools are not part
of the application or public repository. Historical migrations remain the
immutable schema record.

An archive-and-rebook release preserves the original database and records a
certified trading-history boundary in the replacement database. The boundary
references an exact knowledge context containing the complete rebooked trading
publication prefix. Earlier trading knowledge, or an incomplete prefix at the
same knowledge time, refuses as `trading_history_archived`; it must not present
only surviving product families as a complete historical book. This applies to
individual trades and explicit PPA scopes as well as the Blotter and risk.
Market and reference history remain available at their original cutoffs. Only
the schema-release operator can record the immutable boundary; an identical
operation is a no-op, and a conflicting boundary refuses. Archived display
reference numbers remain reserved when obsolete active records are removed.

## D256 — A turn's pinned As of frame may hold up to 256 KiB

A page-assistant turn asked over an As of frame stores the frame's exact pins (§7.2).
0072 refused pins whose JSON exceeded 64 KiB with `turn_input`. A close that pins about
a thousand prices writes about 86 KB, so on the hosted pilot every turn over such a
frame failed before its model was called. With the owner's approval the pilot's
`assistant.pin_turn` was replaced in place with a bound of 262,144 bytes on 2026-10-27.

Migration 0122 makes that the reviewed definition: 0072's, with the bound raised to
256 KiB and nothing else changed. It fails closed unless the function it replaces is
0072's or already its own, with the same owner and privileges, so it applies both to a
database at 0121 and to the pilot after its hotfix. A frame's pins between 64 KiB and
256 KiB are now kept as given; larger ones are still refused `turn_input`. The bound
stays a fixed value in the function.


## D257 — Settlement selection and the price node

Status: decided by the owner (2026-10-28). Local implementation and qualification
are in progress. Refines D165 and D253,
and supersedes D165's retention of projection-only legacy sides, since sides are
rebooked under D253.

### Why

Every curve declares a settlement target (`market_data.curves.settlement_target_code`),
and fixings are stored per index and observation period
(`market_data.index_fixing_observations`). PPA period curves already return a
contract's published fixing from the curve lookup once it is due. Swaps do not: a
floating side stores its own index, which booking and valuation require to equal the
curve's (`SwapStore.ResolveFloating`, `CurveModel.RequireIndexProjection`), holds the
fixing schedule itself (`FloatingSide.Fixings`) and passes one `IndexFixing` to each
lookup, and decides between projection and fixing in `SideValuationContext.Resolve`
with a subset of the checks in `IndexFixingPricing.Resolve`. The same decision is
made in two places, and a side cannot settle against a different index from its
curve.

### Scope

This decision covers observations of date-only period contracts: swap observations
(monthly or daily) and period-curve observations of PPA sides. Interval-curve
observations (marked or shaped) are unchanged: their nodes return collected
actuals, marks, frozen anchors or estimates under D174 and their actual rules, and
they take no settlement selection.

### The decision

- **Settlement selection.** Each `FloatingSide` index price term (D253) observing
  period contracts states one of:
  - `curve_target`: the curve's declared settlement target, which must be a single
    index;
  - `override`: a named price index from the pinned reference revision, different
    from the curve's target.

  There is no default. A target of kind `index_difference` or `future_series` is
  refused. The selection, and for an override `forward_curve_no_basis_v1`, are
  identity fields of the side's economic definition.
- **The price node.** A row's price reference is the curve, the contract and the
  settlement selection. Its node is a derived selector downstream of the curve's
  mark points, never a shock coordinate. For the selected index's observation
  period it returns:
  - before the fixing instant: the side's bound projection, which is the curve's
    forward mark or the bound custom projection output;
  - at or after the fixing instant: that index's published final fixing, selected
    under the context's market cutoff. It is a constant: its node depends only on
    the fixing observation, contributes cash and carries no quote risk;
  - between the contract's expiry and the fixing instant: no value, refused with
    `source_expired` at valuation and `swap_projection` at booking, under every
    pending-actuals policy, as today. The last mark is never used;
  - for a due fixing that is not selected: a structured error.

  Node dependencies are built per resolved context: a live node depends on its
  projection, a due one only on its fixing observation, so an expired mark is never
  requested.
- **Fixing schedules.** For `curve_target`, today's rule is kept: a period with no
  fixing row is priced from its projection until expiry and refused after it. For
  `override`, the override index must have a fixing observation for every observed
  period, with the side's quote, unit and currency and a series the model can pin;
  otherwise the side is refused when booked and the valuation fails. For daily
  observations the curve must also have one contract per observation day. The
  schedule's identity comes from the side's pinned definition and reference
  revisions; a later revision does not change a booked side's valuation without a
  rebooking.
- **Override projection.** An override projects its unfixed observations from the
  curve's forward marks, as the recorded choice `forward_curve_no_basis_v1`. The
  side records both the curve's target and the override index. Any difference
  between the two indexes is not modelled; its exposure is to the curve's marks.
  Valuation receipts and risk lineage carry the choice, and the Risk report labels
  the exposure as curve risk with an unmodelled basis to the override index. An
  override with a custom projection is refused until it is decided separately.
  Another projection, such as a curve that settles to the override index or a
  declared basis input, needs its own decision.
- **The spread.** Today's swap spread, added to the fixing or the projection inside
  the side, becomes the price term's adder (D253); the node returns the raw index
  price.
- **One node.** Swaps and period curves use the same price node and
  `IndexFixingPricing`'s eligibility. The side's own projection-or-fixing decision
  is removed.

### Qualification

- For the synthetic swaps and PPA period-curve sides settling to their curve's
  target, PV, cash and risk equal today's at valuation instants before, at and after
  each fixing instant; between expiry and the fixing instant both refuse as today.
  Swaps that the full `IndexFixingPricing` checks newly refuse are listed. Booking
  evidence selects fixings observed at or before valuation and valuation at or before
  the market cutoff; which rule both share is open and decided before step 1 of its
  plan.
- An override side settles to the override index's fixings, projects from the
  curve's marks before them, records `forward_curve_no_basis_v1` in its definition,
  receipts and risk lineage, and is refused when the override index lacks a
  matching fixing schedule, equals the curve's target, or carries a custom
  projection.
- A settled observation's node is unchanged by every scenario shift, and a shift
  that targets a price node is refused.
- Independent adversarial review, as the change touches temporal and numerical
  behaviour.

## D258 — Persist each booked side's complete schedule

Owner clarification (2026-10-30): connections exist only on the instrument.
Independent Side programs expose named outputs and consume typed input columns;
they neither identify nor resolve other Sides. The instrument retains exact
member/output/input mappings, validates geometry, units and cycles, and supplies
resolved values with context and scenario evidence. Historical “sibling” wording
does not authorize side-to-side references. The current stored port labels are
not instructions to infer connections from member roles. This clarifies D16 and
the D258 execution boundary; it does not claim the live cutover is complete.

The local managed assembly projects PPA execution metadata from existing typed
instrument/member records, under the retained-program authority boundary. It
retains currency, normalization, delivery, direction and discount policy without
reconstructing Side terms. PostgreSQL reads retained facts; C# validates and
assembles the executable instrument. No new economic metadata copy is introduced.
Swap metadata preserves exact relative sizing and factor conversion; retained
period allocations are checked against sealed literals. PPA and swap publication
verification runs inside booking transactions. Live valuation integration remains
unqualified.

Status: decided by the owner (2026-10-28). Local implementation and qualification
are in progress. Refines D253, whose
rows become this record's logical rows, and D195, whose normalization moves to the
side. The schedule `Side.GenerateSchedule()` builds is retained in PostgreSQL when
the side is booked, and valuation loads it rather than regenerating it.

Amended for the local implementation trial on 2026-10-28: retain native-interval
calculations as compact, versioned vector operations grouped by payment period,
with exact grids and typed columns. A logical calculation is retained without a
separate SQL record for each cell's arithmetic. PostgreSQL remains stock; no
columnar storage extension is introduced. The [payment-block
experiment](side-block-experiment.md) supplies bounded arithmetic and storage
evidence; application integration and its release qualification remain in progress.
The cutover rebooks definitions and introduces no backward-compatibility loader.
The 2026-10-29 D252 reporting amendment permits the Blotter to list a trade
whose retained artifact is missing or unsupported as needing rebooking. Direct
valuation remains refused, corrupt content remains a hard error, and the report
never repairs or regenerates the stored artifact.

### Why

D253's schedule is the shared description of a side's term that valuation,
settlement, dependency declaration, the Blotter's detail rows and risk all read.
Regenerating it from current code at each valuation cannot reproduce a historical
result exactly (context §7), and settlement needs obligations whose identity
survives an amendment of later periods. A retained schedule serves both.

### The decision

- **Everything logical is retained.** A schedule holds every logical row of the
  side's pricing: observations, observation applications to their target periods,
  averages and weights, quantity calculations and normalization, amounts, discount
  and valuation steps. Rows have explicit roles (source, intermediate,
  contribution, root), and named roots identify the cashflows, quantities, PV and
  other supported measures. `Side.PV` and the Blotter's detail read only the roots
  and contribution rows their valuation contract selects, never every row, so an
  intermediate is never summed with a result.
  Native operations act on aligned columns: a monthly quantity input,
  normalization, price application or sum is one versioned operation over its
  grid and explicit selection. Scalar dated operations use the same typed
  contract. Full observation, normalization and shaping scopes remain explicit;
  selecting part of a payment cannot redefine those scopes.
- **Definitions, not values.** A row states how its value is obtained: a
  contractual literal, an exact contract, a typed binding or a versioned backend
  operation with explicit arguments. A fixed price is a row bound to its literal; a
  settled observation is a row bound to its fixing definition, whose value the price
  node resolves under each context (D257). Prices, quantities, discount factors and
  PVs evaluated under a context or scenario are valuation results, retained with
  their receipts where a consumer needs them, never written into the schedule. Rows
  stay in the schedule after their periods pass.
- **Tables.** One common structure for every side family:

  | Table | Contents |
  | --- | --- |
  | `trading.side_schedules` | The exact side foreign key, generator/schema versions, content counts and canonical manifest; the parent `trading.sides` holds the exact definition/reference revision foreign keys |
  | `trading.side_schedule_rows` | Every scalar or vector operation: stable local identity, role, operation and version, output type with its exact unit or currency, delivery, observation and value dates, closed parameters, and its exact grid where applicable |
  | `trading.side_schedule_edges` | Ordered, named inputs between rows; a repeated use of one observation is several edges |
  | `trading.side_schedule_grids` | Exact UTC geometry and selections, a typed clock foreign key, and packed local date/time/occurrence metadata; contractual literals live in closed operation parameters, and dynamic samples remain context inputs |
  | `trading.side_schedule_bindings` | Typed exact-version references from operations to supported contracts/curve members, computed outputs, fixing definitions/series, quantity sources, assets and declared sibling inputs |
  | `trading.side_schedule_roots` | Named output operations and their valuation measures |

  Operation rows carry their unit/currency foreign keys. Separate typed port,
  output-set and composition tables bind cross-side quantities. Calendar
  provenance remains in the exact immutable side terms. Payment discount inputs
  resolve under the selected valuation context and retain rate construction in
  the receipt; the retained binding table does not claim a rate-curve foreign key.

  The immutable content tables carry `catalog_id` and inherit publication and
  effective coordinates from their append-only publication header. Their restrictive
  `temporal_read` policy follows that header; unpublished staged content is invisible.
  Final publication appends the small header and instrument mappings, without
  stamping or copying the child rows. This refines the original per-child metadata
  layout for the authorized local implementation trial. Physical layout (partitioning, index choice,
  compact interval storage) is chosen from measurements at the largest supported
  workload, without changing the logical contract or these policies.
- **Parameters are typed.** Core relationships use exact-version foreign keys;
  edges reference their endpoints. A row's parameters are a closed key set per
  operation version, with exact numbers as canonical reduced rational numerator/denominator strings
  (positive denominator), or exact decimal strings where a source contract requires
  representability. The database validates the key set and literal types. Any
  reference goes through a binding table, never a name in the parameters. No
  embedded graph, executable script or evaluated value is stored.
- **Reads.** Valuation finds a schedule only through the trade revision and its
  binding visible at the context's knowledge cutoff, never as the latest schedule
  of a side. Within retained trading-history coverage, a cutoff before a booking
  or rebooking sees the earlier schedule or none. A cutoff outside an explicit
  archive-and-rebook boundary refuses as `trading_history_archived`. Schedule
  rows are read only through an authorized trade or position read,
  so the Blotter detail, valuation and agents use the same operations, and loading
  re-checks current authority.
- **Reuse.** An identical retained schedule is reused within one catalog after full
  canonical comparison, not a hash alone; changed terms create a new immutable
  definition. Sharing a schedule shares no settlement state: settlement is held per
  trade binding and membership.
- **Occurrence identity.** Only obligation rows (roots and contributions) carry an
  occurrence key. It is built from the obligation's own contractual coordinates
  (its role, payment rule and value date, and its delivery window or interval on its
  grid), never from the side's identity, together with a digest of that
  obligation's own terms. An amendment of later periods creates a new side and
  schedule; an unchanged earlier obligation has the same key and digest, so its
  settlement continues. An amendment of an earlier obligation changes its digest,
  and the lifecycle decides how that obligation's settlement proceeds.
  A vector contribution exposes the same identity separately for every obligation
  cell. Neither a block ordinal nor its complete manifest enters the cell's own
  key or terms digest, so a later-period amendment cannot change an unchanged
  earlier obligation.
- **Side completeness.** A side's parameters hold every economic input its schedule
  needs. Normalization assets and basis (D195), held on the PPA instrument today,
  become a shared immutable normalization specification that each side references;
  the sides of one instrument must reference the same specification, so the
  instrument still divides once by one denominator. A row that consumes another
  side's output declares a typed input port (quantity type, unit and structural
  schedule); the instrument binds the port to an exact membership and output root by
  foreign key. No binding or cadence is inferred from a slot name, and the
  instrument's combined graph is checked for missing bindings, incompatible geometry
  and cycles.
- **Dates per lookup.** Each binding declares which date selects its terms: a
  service date, an observation window or a payment date. No one date predicate is
  applied to every table.
- **Booking.** The managed backend generates the schedule from the side's terms;
  booking never accepts rows from a client, and request bodies stay within their
  existing limits. Booking authorizes, generates in bounded batches, validates,
  publishes the schedule with the trade binding and returns an idempotent receipt
  (D238). A schedule larger than one short transaction is written first as unpublished
  staged rows keyed by the request id, invisible to every read. One short fenced
  transaction then validates and publishes the staged schedule with the binding. The stage and immutable seal bind the current actor, catalog, exact command,
  expected head, compiler versions and complete content manifest. Changed chunks
  conflict. Final publication rechecks current authority and expected versions in
  the same transaction as the trade binding and idempotent receipt. A retry with
  the same request id resumes the exact stage or returns the first outcome;
  abandoned unpublished stages remain outside historical business reads. No booking commits without its
  schedule, and nothing raises the command deadline. The earlier expanded-format
  701,280-interval write exceeded the 5 s command timeout (D173); that historical
  result does not measure the compact layout.
- **Validation.** The database checks foreign keys, ownership, allowed operation
  and schema versions, parameter key sets and literal types, required ports and
  roots, edge endpoints and ordering, uniqueness, publication and authorization. The
  managed compiler checks that the rows faithfully express the side's terms;
  independent behavioural checks qualify it. The manifest digest, computed by the
  backend, proves integrity, not fidelity.
- **Loading.** Valuation loads a booked side's rows, edges and bindings for its
  dependency closure in batches. A missing row or binding, an unsupported version or
  an inconsistent manifest is a structured refusal; a booked schedule is never
  regenerated from current code or reference data at valuation. Drafts use the same
  generator and evaluator on a transient schedule and persist nothing.
- **Retention.** Retained rows are never updated or deleted while any trade
  revision, receipt or settlement references them. Rebooking adds a schedule and
  never replaces one. The current swap schedule tables
  (`swap_observation_schedules`, `swap_scheduled_periods`,
  `swap_power_quantity_intervals` and related rows) are superseded by rebooking under
  D253's definitions, with no compatibility path.
- **Execution (owner amendment, 2026-10-29).** PostgreSQL retains the complete
  executable schedule for every supported Side family, including dated and
  interval sides. Booking constructs and validates the operation order, input
  bindings, scalar/vector layouts, reductions, payment and lifecycle selectors,
  sibling-port mappings and row/output maps. The managed backend evaluates that
  retained program directly. A booked read does not regenerate schedules,
  reconstruct a topology from Side parameters, lower expressions, or compile a
  replacement execution graph. Deserialization reads the published instructions;
  integrity, supported-version and current-authority checks remain mandatory.
  Missing or inconsistent executable content refuses; it never triggers a builder.
  The same executable contract serves all sided instruments, rather than a
  PPA-specific valuation shortcut.
  A valuation binds one resolved financial context and immutable scenario, then
  resolves the program's price, fixing, discount and dynamic-quantity inputs.
  Independent input reads execute concurrently in bounded batches, with shared
  source requests deduplicated. Each read preserves the selected temporal cut,
  exact input versions and current authorization. Dependency-ordered arithmetic,
  normalization and shaping evaluate the stored instructions; changed inputs do
  not change the stored schedule. No market samples or scenario values become
  part of the reusable executable definition. Lineage maps evaluated values back
  to the same published rows and roots.
  Loading does not reconstruct the superseded scalar-operation DAG. Bounded
  interval detail is a view over the retained vector operations and exact cells.
  Grid alignment, units and source dependencies are reusable column contracts;
  each financial or physical operation retains its own supported version and
  semantics. This does not authorize a generic scripting or matrix-expression
  language.
- **Executable storage checkpoint.** One immutable artifact belongs to each
  retained schedule, with complete typed correspondence checked before sealing.
  Booking seals bytes and typed content atomically; direct loading reads the
  authorized artifact without generators. The installation boundary and remaining
  valuation integration are recorded in [booked programs](booked-side-programs.md).
- **Evaluated row state (owner clarification, 2026-10-29).** Row state is resolved
  under the user's selected financial context, alongside prices and quantities;
  it is not a mutable field on the published schedule. Price selection (forward,
  actual or fixed), delivery progress, contractual expiry and payment state are
  separate facts. Expiry or a fixed price never establishes payment. Settlement
  facts belong to the trade binding and obligation occurrence, so trades sharing
  a Side can have different payment states. Historical views use lifecycle facts
  visible at their effective time and knowledge cutoff. Missing lifecycle support
  is reported explicitly rather than inferred from a date. The common execution
  path must preserve these distinctions in its evaluated schedule; this
  clarification does not claim additional lifecycle commands are implemented.

### Qualification

- Today's valuation checks for every supported swap and PPA give the same exact
  values under loaded schedules, and a loaded schedule evaluates identically to
  the freshly generated one it was booked from.
- Intermediate applications, weights and averages are checked independently;
  every root reconciles to its measure, and summing all rows is never a result.
- An amendment of later periods keeps earlier occurrence keys and digests; two
  trades sharing a schedule keep separate settlement state.
- Booking is atomic and idempotent: a retry or an identical definition adds no row,
  staged rows are invisible, and cancellation publishes no partial schedule.
- Within retained trading-history coverage, a historical read before a booking
  sees no schedule; a read before a rebooking sees the earlier one. An archived
  cutoff refuses rather than returning an incomplete historical book.
- A missing or inconsistent retained structure refuses rather than regenerates;
  unauthorized references and withdrawn grants refuse.
- Storage measured at the largest supported workload: logical rows and edges,
  table and index size, staging and publication duration, cold load, compilation,
  and base and scenario evaluation.
- Independent adversarial review, as the change touches persistence,
  authorization, temporal behaviour and numerical correctness.


## D260 — The page assistant saves custom-curve drafts

Status: decided 2026-10-29. Migration 0128 is the database groundwork; the tool is implemented in
runtime set `turns_v9`. Supersedes D193's "never grants agent writes" for this one tool only;
every other agent tool stays read-only, and the assistant still never publishes,
changes activations, runs risk or navigates by itself.

- **Context.** Curve builder opens a curve on its outputs, with its graph,
  configuration, versions and lineage as tabs a person may arrange; its tab dock
  serves this page only. A new curve starts from the assistant, which prepares,
  previews and saves a draft for the person to review, rather than from a wizard;
  New curve, the templates and Combine curves remain. The arrangement is the
  viewer's presentation state, kept in the browser, never in the database.
- **Tool.** `save_custom_curve_draft` (operation `custom_curves.save_draft_v1`) takes
  what `prepare_custom_curve` takes and a required `curveId`, null for a new curve
  or the id of its own draft to revise, and runs the same managed save as the person's Save draft. It ships in
  runtime set `turns_v9`: `turns_v8` is reserved for the installation limits (P42).
- **Authority.** `assistant.agent_tools()` lists it with `ReadMarketData` and
  `WriteMarketDefinitions`, so a version's allowed roles must hold both and a grant
  lists both. The agent never holds `WriteMarketDefinitions`: a new permission,
  `DraftCustomCurves`, held only by the agent reader role, is its own draft
  authority (decided 2026-10-29).
  Under an agent context the save first claims the one curve version a step of its
  running turn saves (`security.claim_custom_curve_draft`), fencing the turn as its
  worker's writes do (`assistant.fenced_turn`: its token and the current worker
  generation, refused `agent_runtime_unavailable`). The claim holds the turn row, so a cancel waits for the save, and
  the version row, so a person's save or a publication waits too, and it remembers
  the generation it saw; a new curve's claim is its version 1, refused
  `custom_curve_catalog_limit` once the catalog holds 64 curves, counted across the
  catalog whatever the agent can see, and a second claim
  in one context is refused `custom_curve_agent_claimed`. Every write to the
  ordinary save's tables then needs, at that moment: the agent holding
  `DraftCustomCurves`; its grant current, the running turn's, listing
  `WriteMarketDefinitions` and given for a version that switches on Save curve
  draft, as the turn's version does; its delegator currently holding
  `WriteMarketDefinitions` and `CreateDelegations` in the turn's catalog's
  workspace; and the claimed curve version. Each agent write also queues a check,
  run at commit (or at the end of its statement once constraints are immediate),
  that repeats the authority and requires the claim to have saved exactly one new
  draft generation, recorded as the assistant's for the claimed turn and a
  successful `save_custom_curve_draft` step of it. A revocation, cancellation or
  loss of authority before commit therefore rolls the draft back. Missing authority
  refuses `delegation_denied` and writes nothing. Publishing, activation, other versions,
  other curves and every other market definition keep their author permissions,
  which an agent never holds. A person's save is unchanged.
- **Scope.** `security.custom_curve_agent_writable(catalog, curve, version, turn)`,
  asked only by the claim (the runtime cannot call it), is true for a curve the catalog does not have yet, or for a draft whose latest
  generation the assistant saved in a turn of the same conversation. A person's
  generation, a generation with no recorded saver and a published version are
  never the assistant's; it refuses `custom_curve_agent_scope`.
- **Provenance.** `market_data.custom_curve_generation_savers` records who saved
  each draft generation: `person`, or `assistant` with its turn and step. A record
  names the draft's current generation and never changes. Only an author records
  their own save as a person's, undelegated; the assistant's record names the turn
  and step its agent context claimed. The step reference is checked
  at commit, so an assistant draft commits only with its recorded step. The
  managed save records the saver of every generation it writes. A curve read shows
  only who saved each version's generation, `saver.savedBy`: `person`,
  `assistant`, or null for a generation saved before savers were recorded, never a
  person's by default. The turn and step stay stored and are not returned, and the
  turn's token is never stored or returned. An assistant save is
  identical to the current generation when its graph (code, name, output and every
  node's content, in any order, not the layout) and the exact source, calendar and
  schedule versions it resolves to are both unchanged; otherwise it writes a new
  generation pinned to the selected references.
- **Hand-off.** A `draft` target on `custom_curves` has exactly `{turnId, step}`
  and is valid only for a successful `save_custom_curve_draft` step of that turn
  that recorded the assistant as a generation's saver. The person opens it; the
  page's leave prompt protects unsaved edits. It opens the curve and version whose
  saver names that step, as the person's own context reads it, so its answer is
  bounded by that person's own row-level security and needs no separate ownership
  check: a caller learns at most that a turn maps to a draft they can already open.
  An identical save writes no saver of its own, so its step issues a Curve builder
  page target instead, and the database refuses a `draft` target for it.
- **One transaction.** The claim, the store's writes, the saver row and the
  successful step's `record_tool_step` run in one transaction on one connection
  under the agent's context, which holds only `ReadMarketData`; any refusal rolls
  them all back and the worker records the refused step as any other. A historical
  pin is refused `historical_read_only` before any claim. The pinned references
  are those the curve resolves to at the turn's pinned context.
- **Idempotent (D238).** The key is turn and step: the request identity is
  UUIDv5(turn, step) and a new curve's identity is name-based on the same key. The
  worker never retries a save step; a re-run of the same key returns its first
  outcome from the store's receipt before writing while the draft is still the
  assistant's, since the claim precedes the replay (a person's save in between
  makes the re-run `custom_curve_agent_scope`). A second save in one turn is a new
  generation. Saving a definition
  identical to the current generation (see Provenance: the same graph on the same
  exact references) returns it unchanged and writes nothing at
  all, neither a request receipt nor a saver record; its retry evaluates to the same
  no-op. Any agent write under a claim, a receipt included,
  needs exactly one new generation at commit.
- **Refusals.** `historical_read_only` for a historical or As-of pin,
  `custom_curve_open_unsaved` when the page reports that curve open with unsaved
  edits, `custom_curve_agent_scope`, `custom_curve_catalog_limit` for a new curve
  in a catalog that already holds 64 curves, `custom_curve_conflict` when pinned
  references changed since preparation, and `delegation_denied`.


## D269 — Physical gas booking and daily quantity inputs

The fixed contractual gas profile composes independent physical and cash sides
with retained programs and explicit location/setup references. Its daily quantity
amendment retains composed-trade delivery obligations and
append-only operational series/revisions separately from shared Side programs.
Pin interval geometry and native quantity to retained roots. The first manual
delivery-stage consumer supports nominated, confirmed, scheduled and allocated
quantities, explicit operations versus strict final-allocation billing selection,
certified history and actor-bound recovery. It changes no contractual program or
PV and admits no physical completion, cash or inventory-cost calculation. Exact
absolute-to-unit normalization is exposed as quantity-input evidence; dynamic
fuel/cash ports require a separately qualified execution profile. See
[daily gas quantities](physical-gas-daily-quantities.md).

D269 quantity-read performance amendment: use the shared bound trading view
without unused market loading, a bounded batch adapter with equivalent current
authority and certified series/revision filters, and separately demand-loaded
history pinned to the grid context. This changes no selection policies or PV.
The [measured workload](gas-quantity-performance.md) records scope and limits.


D269 reference-scope amendment: an explicitly configured gas market may select its
own immutable definitions, exact reference revision and dated price pins. Gas
setup authoring and booking preparation consume the same selection. Primary
financial and power definitions, source identities and feeds remain independent.
Missing or ambiguous gas dates refuse rather than borrowing primary inputs.
This adds no operational quantity valuation or settlement behavior. See
[physical gas](physical-gas-side.md#independent-gas-market-selection).

## D270 — Shared mechanisms and exact reference relationships

Accepted for local implementation on 2026-10-31. Common numerical mechanisms
belong in `OpenEtrm.Shared`; financial units, reference versions, lifecycle rules
and database authority stay in their owning modules. This does not introduce a
generic financial framework or merge distinct product policies.

- Exact cash, quantities, prices and retained schedule numbers share signed
  rational normalization and arithmetic. Typed wrappers preserve their existing
  units, error contracts, precision rules and distinct bounds. `ExactUnitPrice`
  is a market-domain value type in its own file; retained JSON and numerical
  identity encodings do not depend on its former CLR namespace.
- One domain-owned incremental writer encodes retained schedule manifests for
  generation and persisted verification. Existing manifest bytes remain stable;
  authorized page reads and row comparisons remain the persistence owner's work.
- Trading book scope uses one authorized directory and selection rule. Holdings
  consistently intersect that visible directory, including empty-filter reads;
  product callers retain their empty-result and ordering contracts. Settlement
  replay shares only the exact prior-outcome query; database authorization,
  atomic idempotency and product-specific cash rules remain authoritative.
- Database service logins use explicit profiles and common privilege/ownership
  checks. Runtime/authenticator profiles require commit tracking, and profiles
  reject unrelated installed service memberships. Scheduler ownership checks now
  cover all non-system objects, schemas and the connected database. See
  [database login boundaries](database-login-boundaries.md) for policy details.
- Existing reference records must be linked through their exact scoped/versioned
  keys. A textual code inside a composite foreign key is an identity component,
  not a substitute for one. Model versions and closed protocol discriminators
  remain versioned contracts; they are not new reference catalogs. Migration
  0149 constrains contract-observation snapshots to their actual definition and
  reference bundle and to their owning period/terms. See
  [retained schedule integrity](retained-schedule-integrity.md).

Migration 0149 validates existing rows; mismatches block migration instead of
being silently repaired. Local managed checks and independent review qualify the
refactoring mechanics. Database startup, migration and full persisted workflows
still require the corresponding disposable PostgreSQL checks before release;
managed arithmetic tests alone do not qualify those operations.

## D271 — Fixed-volume physical crude

Accepted for local implementation on 2026-10-31. Introduce a future physical
crude obligation with exact grade, facility/custody-point and standard-volume
references. The bounded profile explicitly selects fixed total volume at 60°F,
zero quantity tolerance, one covered monthly valuation assignment and no
discounting. Independent fixed consideration and optional fixed per-unit handling
memberships retain explicit signs and payment instants. Trade quantity remains
external to normalized one-unit Side definitions.

Use the shared executable schedule runtime, retaining physical-value outputs
separately from cash and refusing once delivery starts. Booking must retain and
independently admit the complete program and exact references; historical reads,
current authorization and command recovery retain their existing contracts.
Existing portfolio consumers cannot silently omit crude holdings. This change
must be additive to existing booked programs and must not require rebuilding a
populated environment.

Measured receipts, quality acceptance, quantity elections, title/risk transfer,
inventory, transport, cargo and physical settlement remain later scope. No
exchange deliverability or production activation follows from this decision.
See [physical crude](physical-crude.md) for the contract, independent acceptance
oracles and qualification status.

The next local increment admits retained crude holdings to the common trading
workflow, contractual portfolio PV and shared base/up/down scenario risk. It
uses the same immutable program execution and exact market partitions; it does
not infer inventory or completed delivery. Unsupported gas scenario positions
retain their existing explicit exclusions. Automated crude closes remain a
separate qualification gate.

The subsequent physical lifecycle must explicitly let the user select onward
delivery or owned inventory. Each treatment needs a complete executable
ownership/quantity accounting contract, retained choices and independent tests
before it can be selected operationally. Neither disposition is a default.


D271 delivery-to-cash follow-up is accepted for local implementation. The
explicit `physical_crude_receipt_cash_v1` operational profile records certified
partial standard-volume receipts with explicit coincident title acquisition,
user-selected owned-inventory or exact-sale onward disposition, separate outward
dispatch, component invoice allocation and partial payment. Original contractual
quantity and cash obligations remain intact. Cumulative component rounding uses
shared exact money and a retained ordinal/predecessor. Inventory quantity is not
inventory costing, operational PV or general-ledger accounting. See
[physical crude operations](physical-crude-operations.md) for the selected
contract, limitations and qualification gates.


D271 cash-record correction follow-up is accepted for local implementation.
Explicit `crude_record_correction_v1` reverses a complete recorded payment or
voids an eligible invoice without implying a bank refund. Original facts remain
immutable. Invoice voids unwind the active cash-component allocation chain from
its tail, after active payments have been reversed. Reissue uses a new historical
ordinal and exact active predecessor; changed business-key replacements retain
an exact correction link. Effective/knowledge-time selection and idempotent
command recovery apply to corrections as to original records. Dispatch reversal,
backdated physical correction and actual bank refund contracts remain further
work. See [physical crude operations](physical-crude-operations.md).

D271 owned-inventory sales follow-up is accepted for local implementation.
Explicit lot allocation reserves owned receipt quantity against an exact sale;
separate dispatch transfers title. The fixed-price sale cash profile invoices
certified dispatch quantities using retained sale terms, sharing cumulative
rounding, payments and record corrections with receipt-backed purchase cash.
Core relationships retain exact foreign keys, and capacity includes legacy
onward reservations across purchases. No lot-selection policy is implicit.
Allocation release, physical reversals, costing and post-delivery valuation are
not part of this increment. See [physical crude operations](physical-crude-operations.md).

### D283 — Saved schedules and symbolic date mappings

Schedules own uploaded or generated dates. Idempotent import merges dates;
correction and publication retain exact immutable versions. Date mappings name
references into schedules and replace the misleading Contract definitions label.
Actual instrument specifications remain in Futures reference data. Curves must
have saved editable definitions, and demo instruments must originate in the
schedule/mapping chain rather than attaching schedules to hardcoded contracts.

The date-only prompt selection is the first date on or after the explicit context
date. No independent roll rule or hourly support is introduced. Authorized
request-scoped preparation reuses date sequences, parsed expressions and receipts.
See [schedules and date mappings](schedules-and-contract-sequences.md#saved-schedules-and-date-mappings-d283)
for local implementation status; the full authoring cutover remains in progress.

D283 verified-admission amendment: publish date schedules before mappings, then
materialize contracts from exact published mapping occurrences. The initial
consumer requires absolute indexing of explicit date lists and an explicit UTC
cutoff. Contracts with identical complete retained terms are reused under D238;
different terms never overwrite a retained contract. A missing contract can be
constructed only in a draft market revision, with exact futures-series dates
and milestones checked before admission. An admission is a newly verified
derivation with its own certified commit time, not a claim of original historical
provenance. It retains exact contract, mapping-version/occurrence and source-context
foreign keys. Existing curve memberships, observations, bookings and primary
selection can remain pinned. This bounded operation does not supply native-curve
editing, automatically migrate consumers or authorize a primary-revision switch.

## Dedicated Risk navigation

The Risk directory is a separate Operations sidebar entry, using the existing
portfolio-risk job list and exact retained job/report reads under their unchanged
current authority checks. It is independent of the Blotter catalog read. Setup
continues to use the Blotter risk panel; the existing shared infrastructure view
remains the node-management entry point. This changes presentation only, not
pricing, queue admission, deployment or worker placement. The assistant identifies
the Risk page explicitly and reads its retained directory/reports through the workspace tools; commands require separate human authorization (D284).

## D284 — Workspace assistant operations require human-approved business writes

Status: accepted for local implementation; deployment/publication remains separate.

Agents discover and invoke the same authorized reads/previews as the pages and
prepare exact immutable command proposals. Only a separate human review and
authorization executes a business command; instructions, chat text and tool
results cannot approve it. D260's direct curve-draft write is withdrawn.

Generic tools use explicit `UseAssistantWorkspace` consent and the intersection
with the human's current operation/resource authority. Operational turns require
no financial data or invented snapshot. Financial reads retain exact context,
frame and numerical inputs. Revocation/expiry checks cover both operation and
publication boundaries; commands retain first-outcome replay, including older
writers without native request IDs.

Workspace/page guidance is immutable versioned configuration under separately
delegable `ManageAssistantPrompts`, pinned to each ask. It cannot expand business
authority or replace mandatory financial choices and approval rules. See
[the implementation contract and limits](assistant-workspace.md).

## D285 — Manual trade entry uses one ticket with visible sides

Decided by the owner (2026-11-01): remove wizard navigation from manual trade
entry. PPAs and swaps expose plus controls for their supported sides, using the
physical gas ticket's presentation; futures stay a separate ticket with dependent
reference choices, explicit dated-contract selection and a contextual price.
Execution price remains explicitly entered.

The bounded implementation shares side-card presentation while preserving each
native managed booking contract. PPA optional roles come from the selected
template; ordinary swaps have exactly two opposite sides, as enumerated by the
backend catalog. A different ordinary swap pair requires explicitly clearing the
previous pair and its terms. Scheduled and heat-rate entry add an admitted pair;
crude adds at most one handling-fee side. There is no new arbitrary side model,
price inference or financial default. D278's migration to a common versioned
product description and joint schedule remains planned for these native products.
See [deal ticket](deal-ticket.md#manual-entry-across-native-products-d285).

## D286 — User-zone instants and independent PPA composition

Decided by the owner (2026-11-01) for local implementation: display actual
instants in the user's selected timezone, with UTC available in preferences.
Operating dates retain their contractual clock. Local datetime entry resolves
through the managed timezone service; gaps refuse and repeated hours require an
explicit offset. Changing display timezone preserves resolved instants and
pending command bodies, invalidates reviewed drafts, and refreshes displayed
terms. Quieter control borders retain visible keyboard focus.

Crude entry selects commodity, grade, facility, custody point, volume
specification, valuation curve and delivery clock independently. These choices
come from exact versioned reference objects and authorized valuation-assignment
relationships. A complete selection must identify one binding; missing or
ambiguous configuration refuses. The bounded delivery clock and standard-volume
contract are unchanged. Separate reference choices do not infer new assignments,
unit conversions or optional contractual fields.

PPA `ppa_composed_instrument_v1` explicitly admits two to eight native sides,
selected with plus controls, with independent quantity sources, directions and
payment rules. Power, generation-based REC, accredited capacity, fixed/indexed
payments and per-unit fees may coexist. Multiple same-role sides and independent
cash quantities are deliberate composed semantics. Legacy `ppa_instrument_v2`
retains its existing composition and payment-link guards, identities and replay;
there is no fallback or implicit upgrade between versions.

Every composed side retains the shared delivery terms, currency, one-MW basis
and normalization asset set. Every volume/accredited side must cover that whole
set. Typed delivery links retain their ordered slots and exact native units;
payments cannot supply quantities. Any capacity side requires whole operating
months. REC conversion, eligibility, vintage holding and disposition remain
explicit. Break-even and monthly settlement remain restricted to their qualified
legacy compositions; composed valuation is not evidence of those capabilities.
No production activation or publication is implied by this local increment.

D286 naming clarification: side names describe their terms (Power, REC, Capacity,
Fixed price, Index price, Fee, and attribute price sides). Direction is selected
independently on each side. Delivery/payment role identifiers remain exact
internal contract identifiers, rather than user-facing side names.


## D293 — Maintained crude delivery masters use original pricing identities

Local implementation contract, not publication or production activation approval.

Maintain immutable crude setup versions over exact grade/facility/custody masters
and an explicitly admitted original monthly index curve. Require an explicit
one-to-one 60-Fahrenheit standard-volume policy, coherent unit graphs, unchanged
pricing quantity semantics, typed foreign keys, effective delivery coverage and
certified publication knowledge. Do not copy curves or observations to make new
masters fit an older pricing namespace.

Native v2 assignment/physical identities retain the separate delivery references;
pricing quantities, currency, multiplier, contracts, series and factors remain
original. V1 identities and retained programs remain unchanged. New bookings pin
the exact setup and require its current head; retained trades and command retries
keep their admitted version. Common interactive/queued scenarios evaluate shared
original factors under current dual-reference authority and worker lease fencing.

The executable baseline has one current original pricing revision with multiple
grades/curves. A second simultaneous context refuses rather than choosing one.
Separate-master delivery-to-cash remains unsupported and refuses before writes;
legacy operations retain their existing contract. Broader source selection,
physical LNG/cargo and saved Incoterms terms remain planned. Fee catalogs remain
deferred. See [the implemented contract and qualification](crude-delivery-setups.md).

## D303 — facility quantity implementation

Implementation clarification (2026-11-03): migration 0184 and the
[facility contract](facility-quantity-ledger.md) implement a bounded exact-point
gas consumer, manual source/limit revisions, complete allocation plans and managed
operating assessments. The Facilities UI and own-trade physical Side tracks use
these same facts. Reported breaches remain recordable; a missing or withdrawn
limit is unassessed. Final billing adoption, broader facilities, other commodity
adapters and external notifications remain unimplemented.

## D305 — full-PV historical simulation and matched statistical studies

Implemented 2026-11-03. R5 consumes complete captured common-history vectors through
ordinary immutable sibling scenarios and current instrument PV, without product
filters or Greek pruning. Freeze time, holdings, state, fixings, rates and current
option calibration. Version exact inverse-CDF VaR, fractional upper-tail ES and
uniform quantile-tie allocation; preserve signed tails and duplicate/zero rows.
Native measure/currency books net before quantiles. Book/trade allocations share
portfolio weights and are not marginal/Euler quantities.

One exclusive complete historical job shares trusted clock/source retention and
current-authority/lease publication fences. Retain all factor declarations even
when changes are zero. Admit source identities and combined work before scenario
PV. Optional sample-mean delta-normal comparison binds to the same study; narrow
comparison-only domain failures have explicit unavailable receipts while shared
custody/coverage/cancellation failures abort. Graphical consumers validate native
coverage and captured business dates. Migration 0189 changes no historical rows or
raw table grants. See [contract, limits and qualification](historical-risk.md).
Monte Carlo/PCA/EVT and an operating rolling-backtest service remain separate work.

## D307 — Full-PV additive Gaussian Monte Carlo risk

Use the complete captured common-row dated-factor history to calibrate exact
sample means and covariance, then generate a seeded full-factor additive Gaussian
reference model for the existing frozen one-session portfolio PV operation.
Forecast drift, confidence, paths, unsigned 64-bit seed, generator, decomposition,
rounding, empirical tail and sampling-uncertainty policies are explicit retained
inputs. Visible UI starting values do not become API defaults.

Exact PSD LDL admits zero pivots only with zero residual columns and verifies
reconstruction without repair. Counter-addressed SHA256/polar draws are independent
of batching; bounded binary64 generation crosses an explicit exact-to-18-place
native rounding boundary. Actual shocks and numerical receipts remain available.
Approximation at that boundary does not imply exact singular constraints in the
generated native sample. A pricing-domain failure refuses the whole run without
clipping or replacement.

Reuse the shared exact empirical reducer and native portfolio-tail attribution,
ordinary full-PV loop and retained source/clock/option/current-authority/attempt
fences. A complete MC run is one job; its larger path bound does not widen named
or historical endpoints. Show distributions, path PVs, allocations, calibration
matrices and prefix convergence. The selected 95% binomial order-statistic VaR
sampling interval is conditional on the fixed fitted model, includes unbounded
endpoints where required, and is neither an ES interval nor model/calibration
uncertainty. Migration 0190 extends private existing operations without new tables
or raw grants. See [contracts and bounds](monte-carlo-risk.md). PCA/hybrid, EWMA,
other innovation laws and operating backtesting require separate qualification.

## D308 — PCA diagnostics and full-reference hybrid qualification

Status: implemented as the optional `correlation_pca_hybrid_qualification_v1`
Monte Carlo analysis; production schema activation remains separate.

Keep the R6 complete native generator and full-PV reference unchanged. Decompose
the sample-SD-scaled covariance with a bounded deterministic cyclic Jacobi solver,
retain raw signed eigenpairs, explicit signs/ties and independent reconstruction
checks. Roundoff-negative eigenvalues affect explained-variance diagnostics only.
Retain ideal residual and retained/residual cross covariance. Explained market
variance never authorizes removing portfolio exposures.

Fit all native deltas plus selected diagonal/mixed PC curvature from ordinary PV
under immutable sibling scenarios. Quantize each nominal PC vector once to 17
places, form exact half/double vectors and combine mixed corners per native
factor. Use standardized weighted least squares in the actual quantized basis.
Preserve every residual delta and include full selected mean drift. All-path
holding error/stability failures refuse by default under D309. With explicit user
opt-in they fall back the whole unit-valuation identity across bindings. With the
same opt-in, portfolio path/VaR/ES failure falls back the whole portfolio. A
numerical or domain failure of the shared fitting batch takes the coarser full-PV
fallback for every valuation only with opt-in; healthy candidates are not
separately qualified.
Authority, missing coverage and full-reference pricing failures remain fatal.

The initial `full_reference_qualification_v1` mode (superseded by D309) ensured every
generated path had a complete reference, with actual added work or an explicitly
unmetered failed attempt. Do not claim reduced full-PV work or reuse a passing model
in another run.
A finite unpriced-path panel cannot prove correctness of an arbitrary black-box
pricer. Hybrid Monte Carlo valuation requires a separate approximate contract
and evidence.
Migration 0191 only extends strict private existing-job admission, guarded by the
full predecessor definition/owner/ACL/search path. See [the executable contract](pca-hybrid-risk.md).


## D309 — Hybrid full-PV fallback requires user opt-in

The user chooses whether failed hybrid qualification may substitute full PV.
New calculations require either `full_reference_no_fallback_qualification_v1`
or `full_reference_opt_in_full_pv_qualification_v1`; guided setup selects the
former and exposes an unchecked **Allow full-PV fallback** checkbox. Every
holding/stability/portfolio failure and fitting-only numerical/domain failure
refuses a no-fallback run with `risk_pca_hybrid_qualification`. No failure path
may infer consent. The opt-in policy retains the existing all-binding,
whole-valuation and whole-portfolio substitution rules and honest work counters.

The policy is part of request/study identity and worker custody. Migration 0192
guards the complete 0191 helper and admits only the two new modes without new
tables or grants. Existing completed reports under the legacy
`full_reference_qualification_v1` remain immutable, readable and exportable with
an explicit legacy label; the legacy policy cannot authorize new work, including
old-policy API resubmissions. Existing report reads and database idempotence
are unchanged.
The full-PV reference remains required in both qualification modes; hybrid
Monte Carlo valuation and production schema activation remain separate work.



## D310 — Demand-driven UI reads with exact financial scope

Read navigation metadata separately from executable observations. Optional charts,
widgets, hidden settings tabs and later metadata pages wait for the corresponding
view demand. Preserve the existing close directory and all stored history; do not
reduce availability to make a read smaller.

A contract-history request verifies original-pin visibility in one SQL snapshot,
then hydrates only its declared dependency series and their full same-fact
revision candidates. The managed calculation retains exact selection, frozen
inputs, expiry and numerical policy. Reuse offered immutable frame coordinates
until the directory is refreshed, with first-use discovery and invalidation on
profile/context/live transitions. Every operation still checks native authority.

Portfolio totals, risk and opened booking catalogs retain their complete explicit
scope. Delayed UI work must reject obsolete replies, cancel dependent reads after
disposal and resume demand readers when cached pages reopen. See the
[read contract](ui-read-demand.md) for concrete consumers and remaining boundaries.
Share visibility subscriptions and keyed request batching across consumers;
screens provide their current-context guard and presentation. Remove superseded
local loops and unused utilities instead of retaining competing implementations.

## D311 — Explicit Hybrid Monte Carlo valuation with sampled full-PV validation

Keep the complete R6 joint Gaussian generator, native shocks and source custody.
A separately selected `dated_factor_hybrid_monte_carlo_v1` method uses D308 all-factor
delta and selected actual-direction PCA curvature to predict every main path.
Require the exact hybrid valuation/uncertainty tuple, panel execution policy and
strict or explicitly consented fitting policy. Rank original indices by a
domain-separated SHA256 score of explicit validation seed/index, independent of
losses and the shock RNG. Price the retained panel through ordinary PV; never
patch those values into the predicted distribution or expand a failed panel.

Observed stability, holding and native portfolio panel checks are not full-tail
accuracy bounds. No binomial VaR interval is reported, including after fallback,
because sampled acceptance selects the applied method. Default failure stops the
run. Only explicit opt-in authorizes the coarser v1 whole-portfolio/all-path full-PV
fallback, with visible reason, applied method and actual cost. Generated quote
bounds, source/base/units/authority/cancellation failures remain fatal. Every
completed pass must reproduce identical captured base exposures.

Admit retained predicted output separately from fitting/panel PV and worst-case
fallback work. Preserve generic PV/dependencies and immutable sibling scenarios;
no product allowlist or market-linearity assertion is introduced. Migration 0193
extends existing strict retention/summary operations with full predecessor guards;
no tables or raw grants. Risk/Blotter, queued reports, archive and export distinguish
model estimates, observed full PV and consented complete fallback. See the
[execution and user contract](pca-hybrid-risk.md#hybrid-monte-carlo-valuation-d311).
Production activation remains a separately qualified release.

## D312 — Bounded server page digest

Implemented locally. `read_page_digest` reads the immutable page
report and exact turn pin through shared authorized page operations. Blotter
counts, partitioned totals and exact ranked extremes use backend display strings;
the docked revision is independent of the table scope. Successful text is bounded
to 4 KiB and ordinary complete-result bounds still apply. Browser-only draft or
pending-request state stays unavailable. Fixed instructions require the digest
first when enabled. New versions and explicit tool consent use `turns_v13`;
older binaries cannot admit new work. See [contract and remaining slices](assistant-walkthroughs.md).

## D313 — Ask from selected identities

Implemented locally. Multi-selection, pivot-cell and docked asks
carry identifiers and native group identities, never table cells. Looking at
states the pointers and the server reads every selected value at the pin.

## D314 — Visible, bounded presentation plans

Implemented locally. `present_walkthrough` publishes at most twelve
closed presentation steps through the existing turn/event loop. Server validation
binds the plan to successful page reads, issued targets and explicit ask terms.
Literal fills require the entire dedicated ask grammar and support lots,
executionPrice and memo on an unsaved futures ticket. Progress is scoped to owner,
conversation, turn and event, with page/form-generation guards against competing
edits. The browser provides a labelled cursor, narration, Stop/Esc and accessible resume.
No presentation step can authorize a business effect; Review → Authorize and the
person's ordinary ticket action remain the only effect paths.

## D315 — Keep only supported saved definitions

Approved conditionally on an exact existing definition mapping. Persist read
inputs, not values, using existing saved Blotter/risk definitions and normal human
authorization. No read right means no Keep. Missing source bindings and unsupported
mappings are planned gaps, not permission to add a general artifact store. The
current prose renderer and unimplemented `show_card` have no source-bound artifact
consumer, so Keep is deferred and no store or save endpoint is introduced.

## O29 — Outside browser-agent page access

Unresolved. Exposing page tools through the person's browser would erase the
separate agent principal/delegation boundary. Keep them unexposed until that
boundary is specified and enforced. This does not authorize model-generated pages
or model-call prefetch.

## D316 — Select displayed versions from the workspace context

Ordinary frontend browsing and new choices use the shared As of date and resolved
knowledge cutoff. Offer logical objects and display the eligible version as
read-only evidence; remove manual alternative-version controls. Preserve exact
backend reads, immutable history, saved contract dependencies and uncertain
commands. Eligibility and authority remain managed backend responsibilities.

Reuse each family's existing selection policy: gas definition-level setup,
crude logical binding codes, effective/certified schedules, exact published graph/projection contracts and bundle-qualified TOUs. Working proposals
remain authoring artifacts, never recency inferred from UUID ordering. Crude
head discovery must be independent of the bounded raw history window. A failed
newer numerical qualification cannot choose an older version.

Context changes invalidate libraries and permissions and reload the active page;
ask before discarding edits. Retained exact bindings remain displayed without
becoming alternative-version pickers. Clearing one requires a new explicit
choice. Optional dated catalog projections preserve the original backend APIs.
Exact proposal recovery is independent of bounded catalog history. No migration or financial policy is introduced. See
[contextual versions](contextual-versions.md) for implemented consumers and limits.

## D317 — Blotter schedules, retained navigation and incremental updates

Owner-requested presentation change: position details replace the Curve tab with
Side schedules, using the existing backend-owned side payment and interval views.
Swap sides share a pricing-row presentation of observation bounds, payment dates,
exact weights, prices, states and per-unit cash contributions; payment rows retain
their native quantities, discount factors, signed cash and trade PV.
Terms, Risk and History remain separate. No Side or schedule is invented for a
product without a supported viewer. The optional grid curve column is unchanged.

Reentering the current saved sidebar view uses the same authorized server-version
check as ordinary Blotter navigation. Completed positions, risk lenses and the
expanded report's selected factor stay in this window while their inputs match.
Pending reads cannot publish after leaving; retained data remains hidden until
current access and the exact server selection are validated. A changed server
version or financial scope requires a new authorized valuation and clears its
former risk.
No result is persisted across browser reload or shared with another account.

A visible ordinary Blotter automatically waits for changed server heads. One
bounded wait per session subscribes before reading the durable authorized head,
then rereads it after a publication hint or eight-second timeout. No session gate
or database connection is held during the wait. Every reply rechecks current
authority and session identity. Leaving the page cancels its wait.

The browser applies completed native values in place, briefly highlighting changed
cells and retaining equal cells, completed graphics and detail presentation.
Changed filters, sorting, metadata and SVG geometry are reconciled even when a
numeric value is equal. Structural row changes use the existing keyed grid path.
Optional visible curve cells keep their previous shapes marked updating while
fresh shapes are read. Header Live corrections use the same grid update path.

The backend still values the complete selected financial scope. A notification
does not choose another close, change an explicit observation pin or reinterpret
a mark. Updates defer while a modal dialog is open, an independent assistant action
is awaiting its response, editors have unsaved changes or commands are pending,
including operational day entries and option lifecycle
actions. The same protection is rechecked before committing an admitted valuation.
Assistant consent keeps that gate through the grant response, agent directory
refresh and question admission. Detail controls stay inert during the final
replacement read, with focus restored afterward; an action cannot
start in the widget being replaced. Lifecycle controls remain in Terms, separate
from Side schedules.
Lifecycle requests retain their exact identity before an asynchronous permission
read. Their transport belongs to the captured actor and trade; a late outcome
settles only that request and updates only its current view. Native authority is
checked again before sending.
Transient read failures retry from the last successfully applied version; a
structured business refusal keeps previous values visibly stale and waits for a
later head or explicit Refresh. Unknown command outcomes are never retried here.
This change adds no persistence schema or external dependency.


## D319 — Workspace page handles and native trade-entry navigation

A successful authorized workspace page read issues its own fixed page target
under the turn's shared handle sequence, after complete row/byte bounds succeed.
Empty and refused reads issue none. Targets publish through the existing step
and source-access lifecycle; plans still require a successfully read page.
The changed result contract uses `turns_v14`; migration 0196 strictly updates
admission and stored-plan guards without rewriting earlier migrations or grants.

New trade, New futures trade and New swap targets open the existing native
chooser/ticket through both navigation and walkthrough go. Opening is unsaved
presentation only. Native permission/context/pending-request guards remain;
walkthroughs stop at unsaved edits, while Go/Back honors explicit leave confirmation
and opens a fresh ticket without discarded terms. Stop and source/editor
generations fence late opens and focus/fallback work.
Entry discovery aliases only existing catalog/booking operations with unchanged
IDs, permissions, context policy and human approval. No new pane vocabulary,
swap field fill, generic UI or booking automation is introduced.


## D320 — Release busy ownership when control refresh fails

Native main-window actions, live updates and pop-out actions include their initial
control refresh inside the busy state's try/finally. A presentation exception
reports through the existing failure path and releases busy ownership; work and
business commands are never retried. The walkthrough owns its Continue/Stop
controls, so a busy native read cannot disable cancellation. Native ticket and
command controls keep their existing busy and authorization guards.
Owned browser checks inject one failed control refresh and then perform the
next native action. They establish recovery from this latch path, not which
exception caused a reported production input lock.

## D321 — Synthetic gas basis demo and explicit final facility inputs

Owner-authorized increment: provide a repeatable isolated pipeline-gas example
with a synthetic benchmark, separately quoted regional basis and dated history.
Reuse existing native curve dependencies, generated source observations,
Instrument/Side bookings, retained daily grids and facility allocation operations.
The viewer keeps a bounded 100-close catalog while the aligned risk reader consumes
250 source sessions. No external prices, production seeds or broader market
conventions follow from this example.

Final facility quantities require explicit whole-plan adoption or withdrawal.
Two immutable relational records serve this consumer: the accepted plan decision
and changed per-obligation target links. Exact allocation FKs provide amounts;
there is no second authoritative writable quantity. Reused own heads must match
the source and exact target pins as well as the amount. Removed targets retain
withdrawn own heads. Deferred guards validate the complete resulting accepted
set, including unchanged heads, before a command completes.

The explicit `final_facility_allocated_billing_v1` policy admits only those own
final inputs; it has no manual or contractual fallback. Source corrections retain
accepted pins pending an explicit decision. Current facility and affected-trade
write authority, certified knowledge/effective context and actor-bound receipts
apply equally to retries and fresh facts. Historical exact-fact retries never
reinstate a prior head. Acceptance reviews the immutable saved amounts and refuses
unsaved source/plan drafts. Existing gas billing preview and contractual valuation
are preserved; this increment implements neither invoices nor cash settlement.
See [the demo and contract](gas-basis-demo.md). Migration 0197 needs separate
hosted schema qualification; no production activation is implied.

## D322 — One physical delivery workspace

Implement locally one **Operations → Facilities & delivery** entry for delivery
setup and facility quantities. Commodity-family selection distinguishes the gas
and crude delivery editors inside the same workspace. Task navigation connects
these definitions to the existing quantity, allocation and operating-limit UI.
Share presentation and navigation; retain the exact commodity contracts and
authorized native operations rather than introducing a generic financial form.

Each section retains its current authority, temporal context, edit guard and
pending-command recovery. Unselected sections do not load. Full facility pools
keep their separate read permission. Navigation state resets with the account;
assistant/native page identities remain unchanged. Region grouping needs explicit
reference data and remains outside this increment. No schema or new commodity
operation is introduced. The workspace also exposes facility/transport coverage:
existing pipeline and crude delivery setup links use the same guarded page
navigation; unsupported storage, plant, rail, marine and road workflows are gray,
disabled **Planned · TBD** entries. They are presentation placeholders, not
reference-data rows or executable physical profiles. Existing location/type FKs
remain authoritative for current location identities.
See [the workspace contract](physical-workspace.md).
Hosted activation remains separate from local qualification.

## D323 — Delivery field definitions and contextual inspection

Gas and crude delivery editors share field-description presentation, with native
catalogs owning definitions of supported terms. Definitions accompany every
dropdown; this is the extension contract for later delivery editors. Opening
published gas setup is read-only until an explicit editable-copy action.
Structural saved-draft checks and contextual published delivery valuation have
distinct labels and explanations. Explicit delivery-period inputs remain contract
coverage parameters, separate from header As of and knowledge cutoff.

Ordinary setup inspection requires a resolved header selection. Context reset
clears prior terms/results. Draft choices must be based on that context's
published head; new crude proposals require no head for their logical code.
Original uncertain commands remain exactly retryable. Superseded outcomes are
confirmed as receipts without reopening old terms or silently rebasing them.

Crude preview gains an additive `knowledgeMode: context` operation that binds the
header context once, requires its resolved published setup and carries its exact
knowledge identity through valuation. Historical price preview is read-only.
Existing exact-version backend operations and current working draft checks remain
available. No schema, financial defaults or new agent authority are added.
The assistant setup reader and reviewed-expertise workflow remain a separate
increment using existing guidance/history storage. See [the workspace contract](physical-workspace.md).
Hosted activation remains separate from local qualification.

## D324 — Visible delivery editor starting values

New delivery entries may preselect a sole available required dropdown choice.
Several choices remain unselected; the gas no-group choice remains a real
alternative. A sole contextual crude binding opens for inspection, without
editing or publishing it. Published terms, retained proposals, explicit clears
and original pending commands are not rewritten by this convenience.

Managed catalog metadata supplies gas new-row zero price adjustments, a single
consistent contextual gas-day convention and any shared assignment/tariff
validity dates. A single meter period of at most 31 operating days can initialize
the coverage check. Crude source dates are suggested only when one future monthly
forward is admitted by the native non-interval and supported-window rules under
the header context. Ambiguity supplies no suggested period. These are visible,
editable authoring inputs; native validation and publication remain separate.
Rates, amounts, identifiers and binding codes are not invented. Saving retains
the exact entered values; calculations gain no missing-input fallback or new
financial convention. No schema or dependency is added. Hosted activation remains separate from local qualification.

## D325 — Admit every emitted identity-only page report

Dashboard, Crude delivery setup and Vol surfaces join the closed managed report
and SQL prompt catalogs as empty-selection identity-only pages. They gain no
reader, navigation target, business operation or grant. Their digest reports
identity/context only and keeps the normal frame and retained-context contract.
Gas and crude setup have complete Looking at labels and honest unread-page wording.
Native report factories, frontend labels, API prompt pages and SQL admission have
executable parity checks. Facilities also joins the SQL whitelist, matching its existing empty report.
Migration 0198 patches the exact prompt predecessor and
both current runtime guards; `turns_v15` refuses older admission and stored-plan
writers while preserving immutable history and existing grants.

## D326 — Keep the guide dismissible and its cursor attached to native controls

Minimize retains the guide's Continue/Stop controls; Restore reveals narration.
Close stops presentation and hides both guide and cursor. A frame tracker follows
the page-owned target, hides the cursor when offscreen/occluded and stops if the
target disappears. Stop/replacement/teardown remove the target outline and cancel
tracking; late async steps cannot reopen a closed guide. Native ticket navigation
returns a visible field anchor. The cursor's glow and tilt respect reduced motion.
Native modal dialogs host only the guide's presentation elements, retaining modal
background inertness and human-only Review/Authorize. Checks use real pointer
input at Review and synthetic unsaved forms; no new presentation vocabulary or
business effects are introduced.

## D327 — Contextual physical assistant operations

Extend the existing delegated workspace adapter with native gas/crude setup and
gas daily/facility quantity operations. Setup inspection includes the same field
definitions as the editor and only contextual published terms; private drafts
and arbitrary historical versions are not exposed as financial read context.
Structural draft checks remain explicitly current-only. The native validators
retain their editor/publisher permission rules. Crude valuation accepts an
additive retained-context identity and requires that context's published binding.

A facility question carries a canonical `businessDate` in its immutable page
report. It participates in retry equality before capture. Current dated questions
have no pricing frame and use the ordinary certified date-context capture,
publication gate and operating budgets. Retained questions require the exact
selected certificate and date. Financial tools still require an actual frame.
Application-only working-read metadata permits the native allocation preview and
new-ledger choices at a working question's captured context. It is never supplied
by a request, never enables a historical question, and never reaches a write.

Every command remains a proposal until a separate authenticated human reviews
and authorizes its exact persisted payload. Native permission, ownership,
reference integrity, expected-head and idempotency checks remain authoritative.
Reviewed expertise uses existing immutable page guidance; conversation history
is not verified knowledge or a substitute for missing financial terms. No new
memory table, rule engine or numerical implementation is added.

Dated questions cannot emit navigation or presentation plans. Facility targets
are withheld until their full date-aware event/Go contract is qualified. Back
from an older framed-answer move must restore a facility origin's explicit date
and ledger without selecting a price close. Migration 0199 gates new admission
and tool publication on `turns_v16`; retained request replay remains available.
Hosted activation remains separate from local qualification.

## D328 — Resolve operation discovery against one read-local route snapshot

Full operation discovery takes one snapshot of the application's endpoint metadata
and resolves each authorized catalog entry by its exact path and method. Grouped
route sources rebuild endpoint definitions when read: the owned managed regression
previously built 27,225 routes for its original 165-operation catalog; the check
now requires one build per registered operation, including later catalog additions.
The snapshot belongs to that read; later reads obtain fresh endpoints and current
permissions. Missing routes remain unavailable and command approval flags are
unchanged. Cancellation is checked before metadata work and between operations.
The existing read/turn limits, source-access publication checks and retained
context are unchanged. There is no new tool, result shape, grant, cache of
authority or business data, runtime version or migration. Owned HTTP and browser
checks cover full discovery followed by native swap navigation without booking.

## D329 — Daily indexed physical consideration through native PV

The [bounded physical gas example](indexed-physical-gas-example.md) uses the
existing Instrument/Side valuation boundary, exact daily schedules, fixing
resolver and saved curve recipe lookup. Shared cash state retains final amounts
and explicit paid allocations per held binding. The normal cash Side values
remaining amounts; generic market scenarios and instrument PV determine risk.
No commodity-specific shock rule or exposure-allocation path is introduced.

`IBindingValuationState` generalizes the existing swap-specific portfolio context
while the instrument retains admission and interpretation. Separate state
identities form separate calculation scopes and Side cache entries. The explicit
`UnpaidCashPresentValue` measure includes fixed unpaid and projected consideration,
discounts future outstanding cash and keeps due unpaid cash nominal under the
selected policy. It excludes commodity asset value and does not change existing
physical-market-value or financial-swap policies. Passing a due date creates no
payment; supplied final determinations retain exact price evidence and payments
remove only their explicitly allocated amounts.

This is a locally qualified managed consumer and synthetic native export.
Durable source/settlement relationships, authorized idempotent writes, corrections,
ticket/inspection integration, retained worker admission and hosted activation
remain separately qualified work. No schema migration or public business
operation is added by the managed proof.

## D330 — Separate Henry Hub daily and monthly futures sources

The daily source is ICE Henry Swing (HHD); the selected monthly source is ICE
Henry LD1 Fixed Price (H). HHD references daily Gas Daily Henry Hub prices. H
references the monthly NYMEX Henry Hub settlement. These are distinct settlement
references; neither an IFERC basis nor a Gas Daily monthly average is inferred.
Both public products quote USD/MMBtu with a fixed 2,500 MMBtu lot, with quoted
minimum price increments of 0.0001 and 0.001 respectively. Public specification
links and the synthetic-data boundary are recorded in the
[example contract](indexed-physical-gas-example.md#henry-hub-source-curves).

The requested hierarchy is two independent futures sources, separate daily and
monthly OTC projections, and an explicitly configured synthetic splice associated
with physical pricing. A splice selects source intervals; it does not add their
prices, unify their settlement lifecycles, infer an index basis or replace normal
instrument PV. Market shocks and tenor risk continue through the common engine.

The first locally verified increment is source data only: exact dated futures
contracts, separate settlement-index metadata, synthetic prices at three closes
and existing native signed-lot pricing/risk. The disposable example explicitly
uses synthetic weekday-only calendars and selected cutoffs, not verified exchange
listings or expiry instants. Operational loaders and generated artifacts remain
private. OTC conversion terms, splice/roll rules, full historical coverage,
physical pricing admission and hosted activation remain separate work.

## D331 — Whole-delivery curve splice and separate OTC projections

`splice` selects complete price intervals from `before` over `[from, cutover)`
and `after` over `[cutover, to)`. All three dates and
`whole_delivery_intervals_v1` are mandatory. Each selected range must have one
continuous, non-overlapping cover in identical price units. A crossing interval,
gap, repeated period or incompatible unit refuses. Prices, delivery boundaries
and source expressions survive unchanged; the operator creates no observation,
price aggregation, index basis or independent risk factor.

The current consumer uses separate explicit price projections of HHD daily and H
monthly futures, then selects the daily front and monthly tail. This is a selected
forecast-price relationship; Gas Daily daily fixings and NYMEX monthly settlement
retain distinct reference meanings. The physical cash fixture's ordinary daily
lookup consumes the mixed grid, and Instrument/Side PV determines every scenario
result. No special shock, allocation or gas risk policy is added.

Published-source demand includes explicit empty sets for unused branches. Those
branches keep their complete authorized topology and a bounded flat closure of
definition receipts, with no numerical points or price observations. Existing
published-edge manifests commit the receipts; consumer demand does not change
semantic recipe identity. Compilation validates exact imported declarations,
calendar/schedule consistency, acyclicity, 32-edge depth, 256-version bounds and
closure membership. No fictitious zero price substitutes for an unused branch.

The API's operator metadata exposes the same graph contract to the visual and
formula editors. Migration 0200 admits the node and checks publication policy
and ports; downstream lookup and weighted-panel guards retain their other rules.
The migration pins reviewed predecessor bodies, installation ownership, ACLs,
configuration and node kinds before changing them. Operational setup scripts and
generated data remain private. Boundaries are explicit dated setup, with no
automatic month-end roll or futures margining assertion. New indexed physical
booking/payment operations, retained worker admission for that physical profile
and hosted activation remain separate work.


## D332 — Common curve queries and retained physical source selection

Use one whole-interval published-source binding over mixed daily/monthly outputs.
Queries retain their own delivery interval separately from native index observation
periods. Persist the new policy in `curve_price_lookup`; preserve legacy program
and identity bytes when the new binding is absent. Qualify the complete output
grid before filtering units, reject gaps/overlaps/crossings and load only demanded
source intervals. A containing monthly point remains one native factor for daily
queries; risk still shocks immutable scenarios and calls ordinary instrument PV.

The common `CurveBase<TQuery,TValue,TSelection>` enforces nonvirtual `Lookup`:
resolve/validate once, declare the selected inputs, evaluate that same selection,
and return value plus exact curve, policy and dependency details. Price and
rate implementations supply explicit versioned interpolation/boundary/construction
policies. Prepared price lookups bind the actual supplied scenario. Analytical
models and fitters remain producers/evaluators of curve state; no model registry,
volatility interpolation rule or fitted-surface pricing admission is inferred.

The physical gas ticket selects compatible exact published versions. Its stored
program retains typed source foreign keys and daily query bounds. Different
forecast sources distinguish pricing/program identity while native gas assignments,
fixing metadata and contractual economic identity remain unchanged. Preview,
booked inspection and portfolio risk use the existing authorized connected market
preparation. Migration 0201 validates closed query/source contracts and current
source authority. The admitted application profile remains future physical gas
value with fixed consideration; it does not admit the separate payment-aware
indexed purchase lifecycle. Operational setup remains private and hosted
activation requires separate publication authorization.


## D333 — Explicit OTC-minus-futures basis in the gas example

Construct daily OTC prices as HHD plus an independent daily basis curve, and
monthly OTC prices as H plus an independent monthly basis curve. Combine these
meaningful OTC outputs directly; retain no plain pass-through OTC definitions.
Both inputs are declared in existing signed-sum recipes. The spread assessments
are original synthetic data with a small November–March seasonal premium, not
inferred index equivalence, observed market prices or a universal pricing rule.
Outright quote construction remains separately supported by the framework.

The managed cash example and disposable future-delivery ticket example exercise
both native futures and basis scenarios through unchanged ordinary PV. A monthly
quote and its monthly basis remain two factors across daily delivery rows. Source
and fixing identities, business/knowledge times, units and versioned policies
remain explicit. No pricing adjustment or exposure allocation is added to risk.


## D335 — Visible native actions and a controls-only first read

Screen assistance uses the existing turn loop, page tools and workspace consent.
`read_page_digest` requires an explicit `overview` or `controls` mode. Overview
retains the pinned numerical digest. Controls reads fresh authorized endpoint
metadata once for the current page and native entry pages, returning bounded
capabilities and page handles without pricing positions. It issues no record
handles or pivot-read certificate; dated facility questions retain their exact
context and gain no pricing navigation. Every read and publication keeps the
existing source-access fence. No prompt, model call or browser values are cached
as authority. Fixed instructions select controls for navigation/form assistance
and avoid redundant broad discovery.

The floating narration box is removed. Stop, Continue and status live in the
assistant panel, with a dedicated controls-only root inside a native modal while
it owns input. Closing the panel stops the run. The labelled cursor uses the
browser top layer and viewport coordinates, aims before the typed native action,
then follows the returned control. An intended page transition retires its old
anchor before awaiting native reads. Stop, Escape, input takeover, account/context
changes and stale callbacks remain cancellation boundaries. Motion respects the
operating-system preference; the final pointer lingers briefly. Native swap entry
reads its directory/catalog without awaiting a full Blotter valuation.

Presentation controls name their scope: Stop answering cancels the model
response; Stop walkthrough cancels presentation. A running guide hides its own
start/replay control, a stopped guide offers Resume immediately, and a completed
guide offers Replay with no Stop. Conversation/identity teardown clears guide
narration and cursor state; closing the panel alone preserves a completed guide.
Page navigation points to visible page content, including the curve board or
selected curve details, and retains the final explanation. Existing retained-plan,
context, authorization and native-action boundaries are unchanged.

Unsaved swap filling supports explicit structure, quantity, agreed fixed pricing,
fixed-side direction and memo through closed native setters. A complete literal
assignment ask, or the bounded affirmative `Fill the swap ticket with ...`
grammar, supplies every value. Structure and agreed pricing must be stated before
a fixed price can be presented; conflicting, unsupported, reported or negated
instructions refuse. Setters dispatch no DOM command/change events, calculate
nothing and never press Preview, Book, Save, consent or Authorize. Reference
choices, dates, par pricing and other terms remain the person's controls until
source-bound adapters are implemented.

Runtime `turns_v17` and migration 0203 protect the changed tool input and stored
field vocabulary; older binaries refuse new work. No agent version/grant is
rewritten and no table is added. Migration predecessors are fingerprinted for
body, owner, ACL and configuration. Independent review must attack metadata as
financial evidence, retained/date-only context escape, access-change replay,
field provenance/product compatibility, hidden control targeting, Stop during
aim/read, modal ownership, stale callbacks and explicitly confirmed navigation.


## D336 — Bounded exact observation reads under the existing visibility contract

Native frame consumers read already selected observation ids. Scanning the entire
visible history for each such query can time out ordinary swap entry even though
its result is small. Migration 0204 introduces an internal visibility core and
an exact-pin definer reader. Point candidates are bounded before receipt and
close joins. Bulk/history reads keep their original cutoff-filtered join shape;
they do not materialize every candidate first. Both select the newest session/day
close before eligibility filters and validate its entire pin set once.

The point reader preserves ordinary table SELECT privilege, the complete
permissive/restrictive SELECT-policy set and RLS flags, current market authority,
authority deadlines and a risk worker's live claim. Changed policy contracts
refuse rather than bypassing a new restriction. A final authority/expiry check
refuses the complete buffered result. Existing retained cutoff rules and the
D334 latest-close exception are unchanged. No new endpoint, table, runtime event,
agent grant or numerical policy is introduced. The same native reader serves
human tickets, assistant reads and retained workers.

Qualification compares actual managed rows/order with the archived RLS reader,
forbids broad enumeration on exact reads, exercises policy/privilege/role drift,
expiry, newest-close precedence and invalid unrequested close pins, and measures
bulk observation tuple work under custom and generic plans with unrelated later
history. Migration guards pin predecessor definitions, ownership, ACLs and
configuration. Independent review attacks these authorization and temporal
boundaries. A published walkthrough remains an intended plan, not evidence that
the browser has completed its actions; the fixed model instructions say so.
See [the read boundary](exact-observation-reads.md).

## D337 — Versioned accounting policy and standards references

Keep physical quantity balances, commercial cash determinations/documents and
financial accounting as separate responsibilities. An economic Instrument/Side
is not a chart-of-accounts mapping, and recording an imbalance or billing
correction does not select its accounting treatment.

Accounting references retain exact source edition/locator and amendment lineage;
reviewed executable policies separately retain book/applicability, effective and
knowledge coordinates, implementation/mapping/numerical versions and approval.
A reference update cannot alter an executable rule or posted history. Supported
parameter/mapping updates can be runtime revisions; new financial semantics
require a qualified managed implementation. Source text is not an executable
policy or permission to distribute licensed material.

Delivery coverage, effective/knowledge time and accounting posting period remain
separate. Posting must recheck exact approved inputs, current authority and the
selected accounting period's state atomically. Missing, ambiguous, stale or
unsupported policies/treatments refuse. Historical reproduction is read-only;
retrospective transitions create explicit authorized linked facts. The UI and
agent share native operations and cannot bypass the header context or approve
policy/classification implicitly.

The first proposed consumer is a synthetic final gas payable correction from
300 to 294 USD under an explicitly selected expense/current-period fixture.
Existing gas selection is not final cash determination; qualify that commercial
consumer first. Reuse existing retained cash arithmetic, contextual selection,
exact reference integrity and idempotent receipts where their contracts agree.
No new journal table, policy catalog, executable accounting rule, imbalance
instrument class, GL export or compliance claim is introduced here.
See [the accounting boundary](accounting-policy-boundary.md) for contracts,
independent acceptance cases, decisions needing accounting review and sequence.


## D338 — Final daily gas commercial cash with shared restatement arithmetic

Implement one completed native gas day and independently signed retained fixed
cash/fee delivery membership under `gas_final_daily_fixed_cash_v1`. Select final
manual or accepted facility quantity policy explicitly, pin currency minor-unit
ties-to-even rounding, and retain original and revised totals with signed
rounded-total differences. Extract the existing difference into `CashRestatement`
for swap and gas; preserve crude's different cumulative allocation semantics.

Persist exact trade/member/day, manual revision or adopted-target, currency,
context and predecessor FKs. Recheck current authority and source/head identity
under the existing publication gate. Native review hashes prevent changed inputs
from entering an accepted proposal. A repeated source returns its existing fact,
including fresh requests and other authorized actors; a new accepted revision
records a linked correction with explicit cause, due instant and evidence.
Storage waits cannot retain expired mutation or recovery authority. Billing needs
AmendTrade and source reads, not BookTrade. UI and approval-only agent operations
share the native handlers; migration 0205 gates new tools on `turns_v18`.

This consumer neither recognizes title/completion nor issues invoices, records
payments, posts journals or changes contractual PV. Receipt/fuel stages, monthly
rounding, price/fee corrections and broader commodities need their own qualified
contracts. D337 remains an accounting design, not an executable posting policy.
See [the gas cash contract](gas-cash-billing.md) for actual scope and checks.


## D339 — Manual delivery desk, retro nominations and imbalance transfers

Implement the named manual workflows in [the delivery operations contract](gas-delivery-operations.md).
Keep submitted requests, external counterparty/pipeline responses and reviewed
application separate. Retain native gas-day geometry and exact existing quantity
heads. A retro request does not backdate what was known, and a received response
cannot silently replace a newer independent schedule.

Explicit service-account scope and source/acceptance policies own operator balance
statements. Exact accepted-movement prefixes distinguish gross from already-net
statements. Source revisions preserve accepted consumptive movements. Compatible
buyer/seller imbalance accounts transfer equal/opposite quantity only under the
selected offsetting profile, retaining independent fixed-price nominal cash.
Facility residuals and financial hedges never supply an imbalance implicitly.
New independent gas-operations capabilities are granted explicitly. Historical
context, current authority and idempotent first outcomes apply throughout.

No live pipeline submission, tariff interpretation, new portfolio imbalance
instrument, automatic cash-out, invoice/payment execution or accounting is
introduced by this manual consumer. D454 adds an explicit cash-out pair on a gas
trade and a scoped financial read of its statement evidence; transfer cash remains
outside the portfolio. Qualify the business oracles and complete independent
review before publication.

## D340 — Separate physical operations and instrument inspection

Physical work belongs in a dedicated Operations sidebar view. Keep the Blotter
focused on pricing, retained terms and the sides' read-only schedules. Reuse a
physical overview outline with commodity-native convention sections; do not create
a broad commodity subclass hierarchy or infer physical behavior from market labels.

Discover supported physical bookings from native metadata without invoking PV.
Require complete held-source inventory and exact effective/knowledge context;
permission or source loss cannot become a successful partial directory. Reuse
existing gas/crude business operations and their immutable receipts. One workspace
transport retains an uncertain command across widget/page/context changes, with
shared Keep/Discard guards and current native authorization. Gas workflow and
billing are separate tabs. LNG operational actuals, other commodity adapters and
live pipeline connectivity retain explicit TBD status. New page/runtime admission
is migration 0207 / turns_v20; no financial policy or executable commodity is added.

## D341 — Focused physical operations layout

Use one compact instrument picker and a persistent selected-instrument header.
Present saved terms in responsive cards. Delivery stage tabs reveal their own
manual actions and an inline reviewed form; stage numbers identify navigation,
not completion or inferred operational status. Keep activity/evidence separate
from entry, and group billing inputs by source, calculation and correction.

Reuse native operation contracts, exact-text/unit display helpers, shared tabs,
edit tracking and retained requests. Selecting a stage changes presentation only;
no financial policy or delivery day is inferred. Dirty stage/day changes preserve
the current form, and a refused directory refresh clears prior identity metadata.
Native permissions and the shared header context remain authoritative.

## D342 — Physical trade and delivery-row grids

Replace the trade/commodity pickers and delivery-day picker with the existing
sortable, filterable data grid. Trade rows identify exact booked bindings under
the header context. Delivery rows identify each retained obligation/native day
and expose independent recorded tracks and exact contract/selected quantities.
No per-trade PV or per-day private-state sweep is required for discovery.

Use labeled commodity colors and native source status only; do not infer
completion, imbalance or billing state from dates or quantities. Missing tracks,
withdrawals and explicit zero remain distinct. Reuse exact-text rational sorting,
column filters, keyboard selection and hidden-open-row notices. Dirty row changes
must preserve the original row/form. Keep the standing delivery grid while loading
its selected day's private state so keyboard focus and sort/filter state survive.

Service and direct-quantity entry anchor to the highlighted obligation. Transfer
choices keep authorized counterparties while the owned leg and applicable
agreements follow the selected legal-entity anchor. Native operations retain
compatibility, authority, evidence, version and acceptance decisions; selection
adds no financial defaults or new write contract.


## D343 — Native physical delivery projections

Use one managed `PhysicalDeliveryView` for retained physical delivery intervals,
quantity tracks, references and capabilities. Reuse a literal quantity-output
projection for the current gas, crude and LNG consumers. Apply an explicit booked
membership scale once; retain the original program/grid/cell identity and native
geometry. Do not divide a whole-window delivery into invented days or discover
physical memberships from cash/fee schedules.

The grid renders supplied track and attribute columns, with exact quantity text
and explicit source statuses. Native adapters retain quantity-selection policies,
source authority and all write operations. Capabilities are descriptive and never
grant rights. Gas preserves its side/day recording anchor; crude preserves its
existing lifecycle; LNG gains delivery inspection with actuals visibly TBD.
New instruments require an admitted native adapter and discovery integration;
dynamic quantity inputs require explicit managed resolution. A synthetic intraday
view qualifies presentation geometry only, not executable power operations.

## D344 — Discover the existing walkthrough fill encodings

The assistant's page capabilities must advertise the accepted plan values for
choice fields. A person can ask for “fixed for floating”; the fill step uses
`financial_fixed_floating`. The existing `fillEvidence` string now gives the
exact mappings for both structures, fixed-side directions and agreed pricing,
and states their prerequisite order. The tool description directs the model to
those encodings. These labels encode only terms present in the current ask;
metadata examples supply no financial choice or authorization.

The parser, validator, accepted values, fields, tool JSON schema and stored event
shape are unchanged. Human labels remain invalid plan values; missing,
contradictory and unstated terms still refuse. This description-only correction
keeps `turns_v20` and schema 207, and rewrites no agent version or grant. Managed
checks construct canonical plans from the advertised mappings alone, validate
both supported ask forms, preserve refusal cases and bound the unchanged
capability shape. Native workspace/browser and runtime checks cover consumers;
real-model GUI verification remains separate from deterministic qualification.

## D345 — One curve workspace for prices and construction

Curves & prices is the single Markets entry for contract prices, Curve builder
and hourly/sub-hourly prices. The workspace switch opens the existing managed
read/editor adapters under their existing leave, context, authority and retained
request guards. Existing catalog, selection and read behavior is retained. Returning
to the workspace opens its last view; clicking an already active entry with an
unchanged context performs no read. A pending header context passes through the
ordinary context/leave guard even on a same-view click. Switching views does not
publish, change prices, choose another close or admit an incomplete definition.
Saved page/assistant identities remain exact.
Explicit sample-close selection within the curve workspace refreshes its active
view through the existing selected-close loader. Other pages retain their sample
price read behavior.
No pricing, schema or financial model change is introduced by this consolidation.


## D346 — Collapse unfinished ticket features

Group description-declared planned fields, side types, schedule columns and views
under one closed Coming soon disclosure. Supported trade terms, side cards and
schedules retain their native values and edit/booking behavior. Opening the
disclosure performs no read or business action; placeholders remain disabled
and value-free. Planned columns do not occupy the live schedule or read values
from its cells. Trade terms use the available width before wrapping.

This presentation change does not alter instrument memberships or financial
contracts. At this decision the gas domain Side supports multi-month assignment schedules, while
the application booking adapter still requires a single monthly
assignment and at most 31 days. Splitting the local example into monthly sides
reflects that adapter boundary; a daily/monthly curve cutover does not itself
define another economic Side. Consolidating booking onto the general Side
contract and admitting indexed purchase payment state remain separate work.

## D347 — Whole-term physical gas composition booking

Use one physical Side for its selected delivery term, independent of the forecast
curve's daily/monthly cutover. Resolve every intersecting calendar month to one
exact native index-forward contract and fixing. A persisted assignment key may
repeat across distinct exact periods; overlap, gaps, ambiguity and unused
assignments refuse. Carry all assignments through ordinary market preparation,
retained programs, inspection and risk, with the existing 1200 operating-day
quantity bound. No risk-specific exposure allocation or shock behavior is added.

Migration 0208 expands composition admission and proves each retained daily
source against its native period while preserving unit, quantity, geometry,
lifecycle and graph validation. Predecessor helper bodies, ownership, ACLs,
configuration and the original geometry constraint are pinned. The private
legacy physical booking ABI retains single-month admission; stored trades and
programs are not rewritten. Fixed cash still uses its selected whole-term
quantity and explicit payment instant.

The generic schedule view adds a whole-term aggregate only when a scalar spans
calendar months. That scalar is blank on monthly/day children; totals count it
once. Independent scalar spans and differing payment dates are not prorated or
collapsed to a guessed payment date. One-month schedules retain their old keys
and levels. Qualification includes independent date/quantity/PV oracles,
wrong-month contract/fixing/assignment refusals, missing/duplicate coverage,
idempotent booking, daily reads, mixed-grid curve binding and retained worker
scenario parity. Indexed-purchase payment state and counterparty agreement/credit
administration remain separate work.

## D348 — Use the available Blotter workspace

Remove the ordinary page-width cap while the Blotter is shown. Use the desktop
viewport above a compact footer, sharing its space with visible Assistant
controls rather than retaining a second unused footer band. Existing dock splits,
maximization, pane/grid scrolling and unsaved controls remain in place. This is
presentation only; saved arrangements and business reads do not change. Browser
checks cover wide and ordinary desktop sizes, docked Assistant clearance and
maximized Positions/Details content and scrolling.

## D349 — Amend future physical gas compositions through the ordinary ticket

Use the common Blotter Amend workflow with the explicit
`future_gas_composition_replace_v1` contract. Keep the selected trade's exact
definition revision; require its latest binding/revision, current authority,
working context and an amendment reason. Both original and replacement delivery
must be future. Legacy single-point trades, daily quantity commands/series and
facility origin/target references refuse until their continuity is supported.

Reuse the pinned composition admission builder and existing retained schedule
request protocol under their shared publication lock. A change appends an
immutable instrument/revision with new owned physical occurrences, preserving
the original booking facts. Identical typed terms retain the existing revision
without a financial publication. Every command retains its own first outcome,
including unchanged commands and retries after a successor revision. Publication
requires the exact changed revision operation; no-op commands cannot publish an
old instrument. Current reads resolve the temporal head before source authority,
so an inaccessible latest revision cannot resurrect an older contract.

The main-window ticket keeps its normal edit guard, preview and original request
recovery. Other trade windows inspect gas read-only. History and risk consume the
selected retained revision through existing contracts; no commodity-specific
shock allocation is introduced. This is local implementation, not hosted release.

Local qualification covers historical heads and original facts, unchanged
publication counts, replay after a successor, concurrent head conflicts, facility
and daily-quantity refusals, worker claim scope and interactive/worker risk parity.
Browser checks exercise the actual Blotter amendment, edit guard, lost response
recovery and reopened terms, including a retained mixed-curve physical example.

## D350 — Independent indexed consideration in future gas compositions

Admit the existing `FloatingSide` as `indexed_consideration` under the explicit
`indexed_gas_composition_v1` profile. Each payment row corresponds exactly to a
source physical gas day and its declared quantity allocation. Resolve its exact
daily index contract and published-fixing definition; retain the independent
forecast selection, explicit additional spread and next-month UTC payment day
(1–28, no holiday adjustment). Ordinary fixed cash remains unchanged. The ticket
exposes this as **Index payment** and uses the same published-curve eligibility
resolver for physical and indexed forecast fields.

Migration 0210 pins the predecessor writer, seal, publisher and component
constraints, adds exact typed index/projection relationships, and proves the
retained daily schedule graph, quantities, source bindings and payment geometry.
Fixing publication must precede payment and payment cannot precede the native
gas-day end. Existing common atomic booking/amendment and request-replay behavior
remain in use. Instruments and Sides consume scenario prices through their
ordinary PV contracts; risk receives no commodity-specific changes.

This profile measures contractual MTM: signed physical market value plus signed
payment value. Identical zero-adder forecasts offset before fixing. Future gross
payment PV is available as its Side contribution. A lifecycle-aware unpaid-cash
measure, settled-but-unpaid cash and paid realization require the separately
specified cash lifecycle; this admission does not implement that lifecycle or admit
started delivery. The managed lifecycle example remains separately qualified.

Local checks use 59 varying daily forecasts and two monthly physical marks with
independent PV and 61-factor delta oracles, raw schedule/payment/source refusals,
retained ticket reads, spread/payment amendment and unchanged/retried commands,
and interactive/claimed-worker parity. Synthetic operational loaders stay private.

## D351 — Shared ticket choices and visible entry suggestions

Reconcile refreshed choice lists in common ticket presentation code. Preserve a
valid manually selected value; replace an untouched suggestion when its explicit
source changes; select a backend-provided eligible starting value when empty.
Retain still-valid child selections across parent changes. Required dependencies
control readiness; optional refresh dependencies invalidate their consumers
without pretending the optional parent is required. Ignore stale responses using
request epochs, actor identity and cancellation.

Managed gas entry helpers propose labelled, editable values: sole eligible
required choices, independent native quantity 100, first unambiguous available
future delivery period, quantity basis per operating day, opposite payment
direction, explicit zero additional index spread, monthly payment day 10 and
fixed payment after delivery. A blank fixed price can receive the selected
market price rounded to the quote's decimal precision with ties to even. Optional
physical quantity links are never selected automatically. Existing supplied
terms are preserved; an unsuitable payment date receives a visible offer.

Explicit clears survive later choices and editable lookup refreshes. Calculations,
imports and native booking receive the resulting explicit terms, with no missing
input fallback. Browser checks cover valid term extensions, singleton cascades,
stale responses and cleared fields; exact arithmetic tests cover quote precision.


## D352 — Shared Side pricing and lifecycle inspection

Keep the selected gas measure as contractual net MTM. Expose pricing rows and
lifecycle evidence through a common managed inspection projection, without
changing Instrument/Side valuation, payment admission or generic scenario risk.
Separate delivery progress, fixing/quantity state, payment due status, cash
allocation state, fulfillment, economic class and measure coverage. Dates alone
never create paid, accepted or final states; unsupported evidence is explicit.

Gas, crude and LNG application adapters read the exact selected native Side
under the certified position context. Gas integrates this into the existing Side
tabs as their single read-only schedule grid, keeping the Instrument aggregate
in its separate tab. Daily quantity recording uses Physical operations (D340).
Exact native code-to-slot metadata selects the Side; its ticket snapshot and
certified context bind both operational quantities and pricing. A metadata
directory precedes bounded row pages. Calculation detail traverses retained operand addresses and projects
the same execution's context/program-bound source receipts. Holding rows are
signed and scaled; calculation cells declare their unit-Side basis and exact
holding multiplier. Retained dates remain inspectable with null financial
values and a refusal when the native profile cannot value the period.

This is local read-only implementation. Native HTTP qualification covers each
connected product, signed PV, source tenors/fixings, bounded pages, started-plan
refusals and current authority. Managed checks cover rational scaling, complete
averaging inputs, published fixings, actual provenance, outside-measure values,
certificate holdings, cancellation, context mismatches and the separate paid gas
cash example. Existing PPA/swap application readers and durable started gas
lifecycle admission remain separate; no universal paid-cash ledger is implied.

## D353 — Required Side inspection and registered native readers

Make `SideValuation.InspectSchedule` required. Shared factories project native
evaluated rows and compiled program values without pricing again. Immutable
snapshots retain exact identity, context and temporal coordinates; typed native
calculation records retain weights, applications, selected sources and cash
balance ancestry. Ordered memberships preserve reuse of one Side with different
signed coefficients.

Replace the physical-product dispatch in the schedule endpoint with registered
authorized native position sources. A source owns normal storage admission,
valuation and final authority recheck. The shared reader owns exact membership,
manifest/context/snapshot validation and bounded pages. PPA sources declare their
monthly windows explicitly. Ordinary swap valuation retains the already selected
certified knowledge context on its snapshot. The position panel supplies a shared
lazy renderer; remove the separate PPA position grid and read-only swap grid
hookup. The generic inspector captures the displayed Blotter's certified context
before awaiting detail reads; it never opens a newer working context in its place.
Position detail caches include that context and discard late reads from a replaced
context. Unchanged read-only terms retain their nodes during refresh; pending
operational widgets retain their inputs until released. Indexed gas overviews
render retained index, spread and payment conventions instead of fixed cash terms.
Editable booking reviews
retain their own inputs and authorized writes.

New implementers supply their native values and normal storage integration;
they do not implement a separate schedule API or UI. Instrument/Side pricing and
generic immutable-scenario risk remain unchanged. Unsupported native profiles
show retained dates, null values and an explicit reason. Recorded swap binding
cash remains plan-only in this inspector; its existing settlement/P&L operation
remains authoritative. No universal ledger or new lifecycle admission is implied.

Local qualification includes a new synthetic instrument with no product dispatch,
repeated Side memberships, exact signed scaling, base-scenario fencing, native
cash-balance provenance, and a new registered source through the common reader
and browser. Owned native HTTP checks cover ordinary/monthly/scheduled swaps,
cross-commodity ratios, PPA daylight-saving intervals, gas pricing/risk parity,
due-plan refusal and selective denial of a successor's required instrument while
an exact prior-knowledge context still reads its original head. The public test
harness creates and removes disposable stock PostgreSQL clusters. No hosted
deployment or production qualification follows from these local checks.

## D354 — Explicit shared context and bounded selected-fact history

Group the close session with its recorded As of date and label knowledge
separately. Inline, keyboard-accessible help explains the calendar/cutoff,
effective date, information cutoff, display time zone and D334 close-in-force
exception. Business-date pages omit the market-close group. These presentation
changes preserve explicit choices, edit guards and native context operations.
Unapplied Dashboard context discards previous figures and names the Apply or
Working data recovery action; a failed context read does not become a claim that
an unloaded calendar is latest. A selected curve is read when reopened after a
context change.

Migration 0211 adds a named consumer for native selected-frame correction
history. Private candidate construction follows the exact catalog/revision and
five-part fact key. A single materialized existing point-reader result authorizes
both requested anchors and returned siblings. A hidden anchor cannot re-anchor
to an independently visible correction. Pre/post checks reuse the exact reader's
policy, privilege, source, cutoff, latest-close and live-worker enforcement, and
the invocation keeps its original authority deadline. Calendar frame reads also
use that reader, preserving complete-pin checks before optional series filtering.
Its final identity fetch uses a guarded parameterized lookup rather than a scan
of unrelated rows. Exact-frame batches retain one database authority deadline
and check it after each payload, before yielding; successor grants require a
fresh batch. This does not assert one latest-close snapshot across volatile
helper calls.
No financial selection policy, endpoint/tool/event shape, runtime or existing
agent version/grant is widened. Bulk history and observation-window consumers
remain separate; no general latency or production qualification is implied.

Independent adversarial review must challenge policy/dependency drift, expiry and
grant chaining, hidden anchors, wrong scopes, incomplete and hidden newest
closes, concurrent correction/close publication and worker custody. Managed/SQL
checks compare native RLS rows and ordering, refuse broad enumeration and measure
selected work under unrelated history; browser checks cover grouping, mobile
layout, explanations, failed Apply and cross-page recovery. Production activation
is a separately qualified schema release.

**Large selected-fact requests (2026-11-09).**

Migration 0223 keeps the private anchor lookup and the exact-input visibility
lookups parameterized by each requested identity. The connected Blotter consumer
can carry thousands of close pins; its query plan must not broaden into unrelated
history at that cardinality. The retained authority, knowledge, complete-close,
worker and final publication checks remain the contract. The synthetic 2,605-pin
regression covers custom and generic plans and refuses work that grows with
unrelated facts. See [the bounded observation contract](exact-observation-reads.md#selected-fact-history-and-calendar-frames-d354).

Migration 0225 extends this evaluation bound to candidate-to-close-pin,
knowledge-event and knowledge-receipt matching, and the requested-anchor
membership gate. It uses existing exact indexes and one deduplicated requested
set; the same complete-close, correction, current
authority, knowledge and final publication checks remain in force. It also pins
`jit=off` on the selected-fact reader and its visibility scope: their real row
estimates cross the JIT cost threshold, exact lookups gain nothing from it, and
first-use loading of LLVM on a cold host took several seconds of the read's deadline.

## D355 — Follow exact gas billing metadata before authorization joins

Keep the native gas billing read on the selected trade's exact relational chain.
Parameterized joins with flattening barriers retain every visible trade revision,
the original predicates and slot ordering, native numeric text, ordinary RLS and
the surrounding trading-context access recheck. No latest-revision reduction,
financial policy, endpoint, grant, schema or read-deadline change is introduced.

The named managed consumer is the owned physical assistant billing scenario,
after a reviewed synthetic determination. It invokes the actual native read with
the ordinary five-second command timeout at one certified context. Complete
result/order equality and per-relation work limits cover fresh and analyzed
growth by 512 unrelated curves under custom and generic plans. Per-table limits
prevent improvements elsewhere from concealing extra authorization work. One
physical curve scan remains possible with stale small-table estimates; this is
not a claim of constant raw scan work or a reproduced production latency bound.
The fixture removes only its own added rows and verifies the original curve
inventory. Independent review must challenge visibility, pin propagation,
cardinality/order, current access, counter cancellation and fault cleanup.

Work measurements compare stable planner inputs. The owned fixture temporarily
pauses its tables' automatic maintenance, waits for existing workers, and checks
non-curve relation/statistic fingerprints across each pair. Its analyzed layout
maintains the full dependency database before recording the baseline at the same
original context and expected result. Finally restores every original maintenance
option as well as the curve inventory. Production retains its maintenance policy.

## D356 — A volatility surface belongs to its close; a library replaces product search

Owner direction, 2026-11-06. A surface is fitted to one close's option
settlements, so it is shown only at that close. When the selected close has none,
the page asks the person to calibrate it there, if they may, or to open a close
that has one. A surface is never carried to another day or session: that would need
an explicit sticky-strike or sticky-moneyness policy and time decay, and rich/cheap
against another day's smile measures the market's move rather than mispricing.
Automatic calibration after each close is later work, triggered by a recorded close
for an explicitly configured product list per session.

A frame id is session-scoped, so a stored revision is located by its recorded close
(`close_id`, which names its session and business day) or, for a working snapshot,
none, together with its valuation instant. Reads, fit-job status and the recording's
no-op test use that location, and reads and job status also require the frame to pin
every input, since working snapshots of one instant can pin different observations.
A recorded close must pin every input of a revision attributed to it; previously a read matched the business date alone, so
one session's surface appeared at another session's close and at the close that
replaced it. Migration 0212 refuses to run while any revision exists: no stored
surface is attributed to a close after the fact, and deployments clear and refit.

`POST /api/vol-surfaces/library` lists the stored surfaces at or before the context
with their close and whether it is in force. Vol surfaces shows a shelf of product
cards saying where each is calibrated, the closes the chosen product is calibrated
at, and the calibrate-or-open panel. Opening a close is the header's own selection;
another session's close is named, never switched to (D334). See
[volatility surfaces](vol-surfaces.md).

The Risk action that opens parametric, historical and Monte Carlo VaR/ES is
labelled **VaR / ES**, since it was never parametric only.

## D357 — Generated daily schedules and date-list mappings

Owner-directed, 2026-11-06. A daily schedule rule names every calendar day, or
every open day of one exact bound calendar version, between explicit inclusive
bounds spanning at most 100 years. It always selects the first date on or after
the context date, so `oe.days[n]` is `t_0` plus `n` calendar days. The rule is
retained and published like other schedules; its dates are generated in memory,
never stored. A business-day offset needs the bound calendar; resolution outside
the bounds or the calendar's coverage is refused. Calendar days are never rolled.
No calendar-day suffix and no month or year arithmetic are added.

A date-list mapping is a contract-date library definition whose rows are a label
and one date field, with strictly increasing resolved dates. It reuses the
library's drafts, publication, request identities, guards and knowledge receipts.
A mapping keeps its type (contracts or date list) once saved. The first consumer
is the interest-rate curve of D358; any consumer may name a published version.

## D358 — Saved curve definitions and interest-rate curves

Owner-directed, 2026-11-06. Curve definitions (D318) have durable drafts and
immutable published versions with request identities, generations, exact
reference foreign keys and certified knowledge receipts. A version pins its
mapping by version and generation. Curves & prices → Curve definitions is the
only place a curve's definition changes; rendered curves stay read-only because
they may be generated at runtime and consumed downstream.

The editor edits a curve's contracts or tenors in place: edited rows are saved as
the draft of the curve's own mapping, and publishing the curve publishes that
draft first in one transaction. A stale mapping generation, curve generation or
authority fails the whole publication. A newer published mapping version is
offered, never adopted. Authoring validates at current knowledge on the selected
close's date and is refused in historical views.

An interest-rate curve takes every label of a date list as a tenor, with an exact
interest-rate specification and mark source. `t_0` is the selected close's date
and must equal its valuation UTC date. Tenors are spot zero rates under the
existing simple ACT/365F convention; a maturity on or before `t_0` is refused by
label. Bootstrapping from par or swap quotes is not adopted. Admitting published
definitions into market revisions, one rate series per tenor, pricing from them
and retiring literal-maturity rate curves remain work.

## D359 — Definition-driven rate curves

Owner-directed, 2026-11-07. A rate curve is a published interest-rate curve
definition (D358) admitted into a market definition revision; literal-maturity
rate curves are removed, with no compatibility path. The curve exists to supply
discount factors on payment dates; the market board and curve page show it for
inspection only and link to its definition. Rate curves are not risk factors and
stay out of VaR and scenario risk: tenors are configuration, and any future rate
risk would be shocked through market instruments.

A definition owns its currency, mark unit, day count, compounding, interpolation
and extrapolation, each required and never defaulted; it no longer names an
interest-rate specification. Offered: ACT/365 Fixed and ACT/360; simple,
continuous and annual compounding; log-linear discount factor and linear zero
rate; no, flat-zero and flat-forward extrapolation; percent or decimal marks per
year. Other common conventions are shown as Coming soon and refused. Each
convention is project-owned (`RateCurveMath`, policy
`rate_curve_lattice30_to_even_18_v1`): exponentials and logarithms use the
30-digit lattice arithmetic and every factor rounds once to 18 places, checked
against independent 50-digit oracles.

Admission (`POST /api/curve-definitions/admit`, `WriteMarketDefinitions`,
idempotent by request id) writes the curve into a draft definition revision with
its terms and one series per tenor label. A label's series identity derives from
the catalog, curve code, label and mark unit, so a re-admitted or edited definition
keeps each kept label's mark history while its unit is unchanged; a unit change
starts new series, so no history mixes percent and decimal marks. Sealing checks the admitted terms equal the
pinned definition version's.

At a close, `t_0` is the close's date, which must equal its valuation UTC date.
The curve's exact pinned date list and schedule versions resolve each label to a
pillar from `t_0` in memory; a label without a mark at the close is refused by
name. The discount factor at `t_0` is exactly 1 and is the left bracket before
the first pillar (owner-decided); its zero rate is the first pillar's, so
linear-zero holds that rate flat before the first pillar. After the last pillar the chosen extrapolation
applies, or the date is refused. The calculation graph re-derives every payment
factor from the pillars it used under the same conventions. A currency's
discount default names only the curve; its interpolation column is removed.

The hosted pilot's dated USD curves and per-day defaults are replaced by one
definition through a private seed in a schema window; migration 0215 refuses to
run while dated rate curves remain. The interest-rate specification reference
table keeps its rows but no longer has a consumer; removing it is future work.
Bootstrapping from instruments remains future work.

## D360 — In-term physical delivery: accrued cash and remaining value

Owner-directed, 2026-11-07. The first consumer of the value/report slice (L5) of
the [physical lifecycle design](physical-lifecycle-design.md). A booked gas
composition whose delivery has started values under two explicit, versioned
lifecycles instead of refusing with `gas_delivery_lifecycle`:
`whole_gas_day_delivery_v1` (physical) and `accrued_payment_v1` (cash). Every new
gas composition, whether booked through the ticket or loaded by an administrator,
compiles them. Existing trades are not backfilled and keep their refusing
programs; migration 0216 admits the lifecycles only for new gas writes. Because
such a program binds custom curve outputs on its gas-day rows, 0216 also makes
the gas instrument visibility check ask each distinct custom curve version once
rather than once per binding; what it checks and answers is unchanged. For the
same reason a Blotter run's gas valuations share one read of the saved custom
curve versions in the run's transaction, instead of one read per position.

**Owner decisions.**

- In-term trades are loaded by an administrator. The ticket still refuses to book
  a started delivery.
- Whole gas-day boundary from the configured gas-day clock: a gas day is remaining
  until it has ended, a gas day in progress stays remaining, and there is no
  intraday proration.
- A price is fixed only by a published observation visible at the valuation
  instant and knowledge cutoff; nothing is inferred from a date.
- Ended days accrue on the contract quantity, labelled as estimated from contract
  with allocation pending. A fixed-price day accrues quantity times fixed price.
- The deal ticket's schedule shows every day of a started term ("Show days, mark
  delivered"). An ended gas day shows its latest recorded quantity when it has
  one, tagged with the record's kind, and otherwise its retained contract quantity
  under the booked scale and signed membership, tagged `contract`; either way it
  also carries the backend's `delivered` value-source tag and has no market price
  or amount, none of which is synthesized or enters amount totals or net cash.
  Billed quantity sums the shown quantity of every day of the term. The exemption
  is only for a cell this lifecycle deselected because its day ended; any other
  unresolved cell refuses the schedule as before.
- Paid comes only from recorded payments; partial payments are allowed. Passing a
  due date never pays anything, and unpaid cash past its due date stays at nominal
  under the existing explicit policy.
- The trade reports its two P&L explain measures separately, plus their labelled
  sum: `unrealized`, the remaining delivery MTM of gas days not yet ended, and
  `realizedUnsettled`, cash accrued on ended, fixed days and not yet paid. Paid
  amounts leave both.
- Crude and LNG keep explicit refusals, `physical_lifecycle_unsupported`.

**Owner follow-up decisions (2026-11-07).** These supersede the earlier
controller ruling that the physical leg follows the location's configured price
lookup.

- Physical leg at the location mark. A gas day whose index has published but
  which has not ended (Nov 6 in progress, Nov 7-9 priced by Friday's
  publication) values its physical leg at the location curve's own mark for that
  day, never at the payment fixing; the payment leg stays locked at the fixing. A
  missing or expired mark refuses; the fixing is never a fallback. This applies
  to programs that select `whole_gas_day_delivery_v1`: before any publication
  both legs read the curve as before, and programs with the future-delivery
  lifecycles keep their lookup.
- Measure split and code. The measures are renamed for P&L explain (`unrealized`,
  `realizedUnsettled`, `total`, label "Unrealized + realized unsettled"), and
  started-lifecycle trades report the new versioned risk measure
  `gas_lifecycle_value_v1`, valued in their own measure group. Older programs and
  stored history keep `gas_contractual_present_value`. The retained programs, not
  the valuation's outcome, select the code, so a refusing started trade keeps it.
  Each risk position under it carries `unrealized` and `realizedUnsettled` for the
  base and both scenarios of every bump, from the same valuation, summing exactly
  to its values. The Blotter keeps groups apart by measure code and the desk labels
  and totals each separately; nothing adds across measure codes.

**Controller ruling, pending owner confirmation.** `delivery_mark_final_settlement_v1`:
before its curve contract expires, an undelivered gas day's physical mark is that
contract's live curve mark; after expiry and until the gas day ends, it is that
contract's own recorded final settlement observation pinned by the context. A
missing settlement refuses with `delivery_mark_final_settlement`; no earlier mark
is carried forward and the payment fixing never stands in. A custom-curve
projection records no contract settlement, so after its lookup contract expires it
refuses the same way. That refusal is missing market data for one position, like
`source_expired`: the Blotter row and the Side inspector show it as the trade's
own reason, and portfolio risk lists the position as excluded and values the
rest. The policy is named in the model version
(`delivery_mark_final_settlement_v1/retained_gas_unit_pv_v2`, prefixed by the
accrual policy with lifecycle state); older programs keep `retained_gas_unit_pv_v1`.

**What is built, and where it departs from the design.**

- A whole gas-day program's dated location prices read the curve projection
  (`PeriodPriceSelector.DeliveryMarkAt`), and its declared dependencies include
  the mark of each lookup that still prices a gas day not yet ended
  (`PhysicalLifecycle.PriceDependencies`, which no longer selects such a lookup's fixing or ordinary projection), through both the retained instrument and
  the composition store. A curve shock to such a day's mark moves its physical
  leg and not its fixed payment. The managed demo's daily contracts expire as their
  gas day starts and settle finally, so its in-progress day reads that settlement;
  the preview's physical assignment is the monthly location index, whose fixing
  publishes after the month, so its physical leg already read the curve.
- Gas compositions keep their explicit `discounting: false`. Both measures are
  therefore undiscounted, are labelled
  `discounting: "undiscounted"` in the API and shown so in the UI, and are never
  presented as present values. Payment-date discounting for compositions is later
  work.
- Physical rows carry no settlement (`NotApplicable`); only cash rows settle. An
  ended cash row with zero accrued reads `NoAmountDue` rather than inferring Paid.
  Cash paid beyond the accrued amount reads Overpaid, visible rather than
  refused (accrued -290 less paid -300 leaves +10 on the pay leg).
- Accruals are derived at read time from the published fixing visible at the
  knowledge cutoff; no accrual row, worker or daily command exists. A fixing
  correction is a new revision seen under its knowledge time. Accrual needs a
  resolved, priced cash row; estimated prices are refused for due accrued cash.
- A started-delivery program valued without its lifecycle state would drop its
  ended days and due cash, so once its first gas day has started (or its cash is
  due) it refuses with `gas_delivery_lifecycle`. The ticket's preview, price
  lookup and booking therefore refuse a started draft before staging anything;
  the in-term load values its draft with an empty payment state. A missing
  lifecycle state or knowledge cutoff is a wiring defect,
  `physical_lifecycle_context`, which fails the read rather than one trade's row.
- A payment is recorded per gas-day occurrence, linked by foreign key to the
  exact trade revision, binding, membership and occurrence, in
  `trading.gas_cash_payments`, `trading.gas_cash_payment_allocations` and
  `trading.gas_cash_payment_commands`. `paid_at` is business time and knowledge
  time is real. An allocation keeps its direction and may not target a day that
  has not ended (no prepayment). There is no recording-time cap: accruals are
  derived at read time, so the database cannot know the accrued amount. A retry
  with the same request identity returns its first outcome; a different value for
  the same business key is a new revision. The recording function is executable
  by the runtime login; no payment API or screen exists.
- The in-term load is the SQL function `security.load_gas_composition_in_term`,
  executable only through the dedicated NOLOGIN group role
  `openetrm_gas_in_term_loader`. The loader login follows the reference-importer
  pattern: a member of the runtime role, so context issuing and row-level
  security reads work unchanged, whose only extra privilege is EXECUTE on the
  load. It runs through the CLI `--admin-load-gas-in-term CONFIG REQUEST` with
  private files, names a recorded close for market inputs, and records the named
  administrator as actor. That identity must be an existing enabled identity with
  the authority a ticket booking requires; `BookTrade`, `ReadTrades` and
  `ReadMarketData` are each checked before the close is read and refused under
  their own codes. The loader login is the administrative gate. A stricter
  three-login split is later hardening.
- A payment revision is visible by knowledge cutoff alone; of the visible
  revisions of each business key the latest known receipt applies
  (`latest_known_receipt_v1`), and it counts as paid only from its `paid_at` at
  the view's business time. A revision that moves `paid_at` later is therefore
  unpaid before that instant; its earlier revision never shows instead.
  Accruals are selected by business time and knowledge cutoff.
  Retained risk invokes the same Instrument PV under shared scenarios; accrued
  amounts do not respond to price shocks. No commodity-specific shock handling
  was added.
- The Side inspector shows per row the delivery state, quantity and basis, price
  state, cash amount and due date, settlement state and measure through the
  shared reader.

**Non-goals.** Booking in-term trades through the ticket and the novation
workflow; invoices, disputes, credit notes and true-ups; scheduling, fuel,
imbalances and transport; intraday delivery; physical recognition of delivered
gas (inventory, resale, consumption); netting; a placeholder for crude or LNG.

**Remaining work.** The allocated-quantity accrual basis; invoices and true-ups;
cash and P&L reconciliation; crude and LNG adapters; business-day payment-date
adjustment (the next-month convention does not adjust for weekends); payment-date
discounting for compositions; a payment recording API and screen, with a
recording-time over-allocation cap; the stricter loader login split. Deferred
review items worth tracking: the payment fact includes the trade revision;
lifecycle selection is decided at two call sites; the held-amount mapping is
duplicated; the inspector values the whole instrument per
slot request; and a fixing corrected to exactly zero after full payment refuses
instead of reading Overpaid.

Local verification on 2026-11-08, after merging D359 (rolling rate curves, migration 0215) and renumbering this work to D360 and migration 0216: `python3 tools/check_all.py --group trading` passed, with 3596 PASS lines, 716 owned browser checks over 20 browser runs and 1480 web unit tests, and `--group workspace` passed, with 3518 PASS lines and 589 owned browser checks over 11 browser runs; the MarketData checks (828 PASS lines, and `--physical-lifecycle`), the Api checks (98 PASS lines), the Rates checks (82 checks) and `run_preview.py --gas-in-term-check --browser-check` (7 browser checks, with the 0216 upgrade guards over the post-0215 schema) passed. A first trading run hit a statement timeout (57014) in one Blotter read of the in-term check under host load; the check passed standalone twice and in the full rerun.

## D361 — Curves state their closes; a close chosen on a page is asked about

Owner-directed, 2026-11-08.

**Which closes a curve has.** Each listed curve and board card states its last
close: the newest close in force of the person's chosen session that can price it
(`POST /api/market/last-closes`, using the calendar's qualification; a curve with
none names none, and a historical view reads only its own day). A curve's page lists
up to ten closes it can be priced at (`market/dates`), and a volatility surface keeps
its **Calibrated at** chips.

**Choosing one on a page.** Nothing moves until the person answers. **Switch As of**
moves the whole application, as the header control does. **Open in a separate window**
opens the same application on that curve or product at that recorded close, by close
id, and leaves this window's As of alone; the window says what it is. **Cancel** changes
nothing. The owner chose a separate window over a view-only mode on the page, a
chart overlay and a switch-only prompt. A close a window names but the view no longer offers
is named as unavailable and nothing is selected for it. Choosing in the header's As of
is the direct control and is not asked about. A working snapshot has no recorded
close id, so it offers only Switch or Cancel, and a historical view, which already
offers only its own business day, offers no separate window. The window relies on the
close being a per-request input. A historical knowledge context stays per session, so
entering one in either window also applies to the other's later reads, and a window
opened while the session is historical says it did not open its close.

**Header.** Close session and knowledge sit in a collapsed **As of details** widget
beside the visible As of. Its summary names the session and knowledge in use, and it
opens itself when no session is in force, so a required choice is never hidden.
D370 keeps it collapsed when no session is in force, and D384 moves it beneath the
As of and makes its collapsed line the close convention alone.

**Curve configuration.** A gear beside a listed curve opens that curve's definition.
The navigation read (`curveConfigurations`) names it only for a curve with an admitted
definition, for a person holding `WriteMarketDefinitions`, outside a historical view.
Today only interest-rate curves have an admitted definition. The Curve definitions
button moves above the curve list.

**Remaining work.** Custom curves, interval curves and delivery prices do not state a
last close yet. Futures and forwards get their gear from D362.


Local verification on 2026-11-08: `python3 tools/check_all.py --group standard` passed with 4847 PASS lines and `--group workspace` with 3538, including the market close calendar, regional close and curve definition browser checks.

## D362 — Admitted contract curves

Owner-directed, 2026-11-08. Completes D318's first remaining item: a published
futures or forward definition is admitted into a draft market definition revision
(`POST /api/curve-definitions/admit-contracts`, `WriteMarketDefinitions`, idempotent
by request id, migration `0217_admitted_contract_curves.sql`).

**What admission writes.** At the close the request names, under current knowledge
(`curve_definition_historical` in a historical view), the definition's window resolves
as its preview does. Each position is materialized through D283's verified admission
into a contract and its price series; the curve, its members in window order and its
direct mark source and role are written. `market_data.curves` pins the exact definition
id and version by foreign key, so the Curves gear (D361) names it. Sealing refuses a
curve whose terms, member count, contract kind or futures product differ from the
version it pins. Each member requires retained date-admission evidence for its exact
mapping version and window position; the native admission guard verifies its dates
against the retained context. A curve keeps one display name (0026), so a renamed version
is refused by name (`contract_curve_admission_name`) and a version keeping the name is
admitted. A curve written without a definition names none. A retried request returns its
first receipt under current authority, without resolving the close or materializing
contracts again (D238). Its original members come from the retained date-materialization
items, so later draft edits cannot change that receipt.

**Identity.** A future is its exchange series: a contract the draft already holds for
that series is reused, otherwise its identity derives from the series. A forward's
identity derives from its curve code, delivery period and last-trading instant. Series
identities derive from the contract and quote, so a kept contract keeps its identity in
a later revision. Observations belong to their definition revision, so marks are recorded
against that identity in the revision that uses them.

**A revision holds one window.** The curve in a definition revision is the window at
the close named at admission. A later close's window is admitted into a new draft
revision; admitting another window into the same revision is refused
(`contract_curve_admission_conflict`). One revision serving closes across a roll is not
supported and remains work. Selecting a sealed revision for use stays outside this
operation (D283).

**D283 beyond absolute indexes.** Admission accepts `on_or_after` and `context_month`
saved date lists as well as `absolute_index`. The database recomputes the context-relative
occurrence from the admission's context (`market_data.date_list_occurrence`), so a
contract cannot be admitted at a position another context would give it. Generated
schedules and business-day offsets have no database recomputation and are refused by
expression (`contract_materialization`); they stay work.

The hosted pilot needs a schema window for migration 0217 before this merges. Its
curves are unchanged: no existing curve names a definition until one is admitted.

## D363 — Contract-date read rules decide once per statement

Decided by the owner (2026-11-08). The read rules on contract-date versions,
contracts and fields follow D282: migration 0222 adds
`security.visible_contract_date_versions()`, which returns for the bound request
exactly the versions `security.contract_date_visible` admits, and each rule tests
membership in that set. A statement's secured relations each decide once, so the
count no longer follows the library's rows.

`security.contract_date_authority_until()` is the clock each row compares. It is
the end of the request's read authority; a request that may author also holds
drafts by write or seal authority, so its window also ends with the later of those.
When that authority ends within a statement, its published rows can stop early with
the drafts, never later. Each row compares that clock before testing the set. The
risk worker's copies of these rules follow the same form.

Write rules and explicit authority calls keep the per-row function. The write guard
locks a parent version directly through `security.lock_contract_date_version`, which
admits only a request with write authority over a version it may see, so a write decides the set once per
statement rather than once per field; its per-row check after the lock is unchanged.
The contract-date request and admission read rules are unchanged, so the admission
guard's reads still decide the set for each admission.

Migration 0222 needs a hosted pilot schema window; the owner placed it in the
combined window after 0221.

## D365 — Setup lives in one Reference Data console

Setup screens were spread across a Settings group, tabs inside the Reference data
page, buttons on Curves & prices and a page in Operations. They now share one
**Reference Data** sidebar group, whose single entry opens a console with its own
menu: Curves & pricing, Time, Products, Commodities & units, Physical and Entities.
Power TOUs sits with the calendars and market clocks it depends on. Curve
definitions, previously a state of Curves & prices, is a page of its own. **Risk** is
its own sidebar group; Jobs, Users & access and AI form **Infrastructure**, replacing
Settings and Admin.

This changes presentation only. Page identifiers, `#reference…` and `#risk…`
addresses, permissions and every read and write are unchanged; each console page
keeps the header context it had. The server still authorizes every operation, and
a menu entry is shown only for a page or reference table the account can open.

The planned facility and transport workflows that were listed as disabled tiles
moved to `docs/plan.md`.

## D366 — Exact location forecasts and dated gas publication cash

A versioned gas point can select one exact published custom curve output for its
forecast and explicit contiguous dated index-source periods for indexed cash.
The setup pins native curve/index/reference revisions and its published graph
version. Delivery days must resolve exactly one compatible daily or containing
monthly contract and fixing. Missing, overlapping or conflicting terms refuse.
The ticket proposes the configured location selection; a cash index override or
contradictory forecast cannot replace that configured contract.

The new `delivery_index_fixings_v1` floating Side keeps each delivery day's
allocation separate from its original observation period. Multiple days can
consume one monthly fixing without creating daily copies of that observation.
`point_publications_v1` requires an explicit spread and following-month UTC
payment day. The graph/mapping and original request remain immutable; retries
return their first outcome after a later setup publication.

An admitted final index fact fixes the new cash profile under its selected
business and knowledge cutoffs and exact minimum eligible fixing boundary. Expected release time and an upstream futures
expiry do not invent a publication. Missing final prices on ended gas days
refuse realized accrual. Native observation corrections preserve their original
business observation instant: an explicitly selected `latest_correction` context
can restate that fact using its knowledge cutoff, including a correction issued
after the original market close. Exact input pins and earlier knowledge contexts
retain the original fact. This cash contract does not impose the separate
`published_release_v1` graph policy on native correction eligibility.
Legacy daily indexed cash, futures settlement, native
location marks and retained old programs keep their existing contracts.

The price-application mapping identifies this new version contract in retained
programs. SQL admission independently verifies every day's exact source,
observation period, allocation, spread, payment, graph and location binding.
Current authority, temporal visibility and risk-worker service restrictions apply
to the new typed point periods. Structural setup validation separately discloses
that full published-graph qualification needs a selected-snapshot preview.

This is a local implementation prerequisite. It does not qualify indexed final
commercial billing, automatic monthly index switching, arbitrary holiday
calendars or exchange execution eligibility. Those consumers require their own
explicit contracts and checks. Private operational seed data is not part of this
repository.

## D367 — Sidebar groups are named for the desks that use them

The **Operations** sidebar group is now **Scheduling** and **Infrastructure** is
**Administration**. Scheduling lists Physical operations and Facilities, where
deliveries, daily quantities, nominations and allocations are worked. Administration
lists Jobs, Users & access and AI. This amends the group names of D365; the group
order and each group's pages are unchanged. Every sidebar entry has a drawn icon of
its own, so the four Risk pages no longer share one symbol.

This changes presentation only. Page identifiers, addresses, permissions and every
read and write are unchanged. The Jobs page keeps its name, Jobs & Infrastructure, in
assistant page reports.

## D368 — Reference Data lists its console's areas in the sidebar

The Reference Data sidebar group held one entry with the group's own name. It now
lists the areas of the console's menu: Curves & pricing, Time, Products, Commodities
& units, Physical and Entities. An area opens the entry last shown in it, else its
first, and the area of the page shown is marked. The console keeps its own menu and
search. An area an account's menu does not have is not listed; until that account's
tables are read every area is listed, and an area of tables opens once they are. This
amends the single entry of D365.

Risk's pages share one layout: the scope and its editor on one bar, report choices
across the page, and an empty report or run list that says so and, for a report,
offers the ways to start one.

A reference category's name is the page title, in place of a second heading under
"Reference data", and its search and paging share one row above the table. Curve definitions and Price
setup lay each section's fields side by side within one measure.

A new dashboard widget takes the first free place on the Board, reading across and
then down, in place of always going below the lowest widget; the layout the server
stores and validates is unchanged. The dashboard's controls no longer repeat the page
title.

This changes presentation only. Page identifiers, addresses, permissions and every
read and write are unchanged.


## D370 — Explicit close defaults and a Blotter that keeps its place

The header labels recorded price inputs **Market close**. **As of details** is
collapsed by default and reveals **Close convention** and **As known on** only
when expanded (D384 places it beneath the Market close and names the convention
in use on its collapsed line). Profile saves the existing account/workspace close choice as the
user’s explicit default; saving it does not change the active financial context.
A header override affects that view only. Missing or withdrawn defaults never
select the first available convention. The native published-catalog validation
and nondelegated choice operation remain the authority.

Maximized Positions occupies the whole Blotter dock, hiding its other panes.
Window resizing preserves row anchor, selection and horizontal scroll. A return
to an unchanged Blotter keeps completed read-only position details and the active
tab after current server freshness and authorization validation; pending edits
and changed contexts still follow their existing guards and invalidation.
Schedule widgets have stable position/context identities. Row and calculation
paging keeps the previous page in place, inert while loading, and replaces it
only after validating the reply’s retained native identity. Authorization failure
clears retained values. These are presentation changes, not new valuation rules.

## D371 — Physical operations reports its selection to the assistant

The Physical operations page reported no selection, so an ask from a selected gas
day said only which page it came from. It now reports the instrument it shows (trade,
binding, revision and instrument type) and its tab, and, on a selected gas delivery
row, that row's day and delivery side (obligation) and the stage shown. The day, side
and stage are all present or all null. The server accepts exactly that shape and
refuses any other, as for the other pages' selections (D191).

The selection identifies what the page shows; it reads nothing. The assistant reads
the day, its quantities and its operations with the page's existing operations,
under the asking person's current authority and its `UseAssistantWorkspace` consent
(D284). No operation, permission or role changes. In particular, the gas operations
roles stay out of an agent version's Allowed roles: those name who may use the agent,
must hold `UseAgents`, and do not limit or extend the authority of workspace reads
and proposals.

## D372 — An assistant request that omits a required id is refused as such

An operation body's id that the discovered contract does not mark nullable is
required. A body that left one out was bound as an empty id. A trading read's
context without its `snapshotId` then named no frame of the turn, and the read was
refused as `access_denied`, so the model reported a permission problem for a
request that only lacked its frame. The assistant now refuses such a body before
any read or proposal: a missing `snapshotId` as `operation_context_mismatch`, which
asks for the pinned frame, and any other missing id as `tool_arguments_invalid`.
No permission, operation or financial behavior changes.

## D373 — A refused gas operations permission is a permission refusal

`gas_operations_denied` shared the gas operations message about service terms,
evidence and source heads, so an account without gas operations permissions was
told to review its operation. It is now a 403 `access_denied` that says the roles
do not permit the gas operations read or change. The delivery desk says why each
operation is unavailable: the context is read only, the role cannot record it, or
the day's operations were refused. No permission or operation changes.

## D374 — The assistant reads a selected gas day as its page does

Physical operations reported its selected gas day (D371), but the assistant then
had to write the day's read itself, and the request schema does not say which
valuation convention a gas read requires. A read without it was refused as
`swap_context`, which tells the model a swap market is unavailable, so it gave up.
Read current page now runs the selected day's `gas.operations.read_v1` under the
turn's frame and retained context and returns it with the exact input it used,
the physical gas convention included, for the assistant to repeat for that day
in the same turn. A refusal of that read is reported in its place and the rest of
the page stays readable. A swap, physical gas or Blotter read whose convention is
missing or wrong is refused as `valuation_convention`. Reading a booked physical
gas trade no longer fails: like a crude or LNG trade it states its trade, revision
and reference, which its navigation target names, and its reference revisions are
taken from its delivery members, which hold them, not from its head. No
permission, operation or financial behavior changes.

## D375 — Exact source resolution under business and knowledge time

Logical catalogue membership is an immutable, explicitly published set of exact
native definition/reference coordinates with an effective interval. New choices
resolve that membership at the selected business date and knowledge cutoff.
Current metadata inspection without a selected date is a distinct operation;
it does not establish pricing inputs. A captured context retains its certified
catalogue publication prefix. Select the applicable head before checking current
authority; an unavailable head never revives an earlier publication.

Held terms resolve their own exact native foreign keys. Adding a product does not
replace unrelated contracts, require rebooking, or change retained graphs. Prices
come from explicit source selections at one business date and valuation instant.
One logical code, a deployment revision, or a shared UTC date cannot substitute
for source identity. Missing or ambiguous inputs fail with a structured error.
The managed source resolver is shared by portfolio consumers and market reads.
A reread retains its working view identity while every calculation and recorded
source validation carries the context captured for that operation.
Immutable reference rows may be reused only for the same market catalogue and
exact reference catalogue/version. A different-reference source reads its own
native rows; cached candidates never replace source pins or authority checks.
Mutation retries resolve their owner-scoped receipt before ephemeral page inputs
or current catalogue choices. The native receipt read rechecks its own exact
source and retained curve visibility; a hidden receipt is denied, never treated
as a new command. Historical contexts cannot authorize mutation replay.

Every recorded close retains a source matrix: exact source/reference versions,
observation pins, frozen input uses, ordered curve members, and its session's
source-qualified roots. A close can retain primary-source pins while all signed
roots belong to another exact source. Retained dependencies cannot expand the
signed commodity roots. The dated, known catalogue owns generic rate choices;
inspection requires that exact published owner's typed definition, reference
version and selected tenor pins. Retained versions with the same local code do
not become competing catalogue choices. Evaluation, navigation and date
availability share that ownership rule; an absent owner has no fallback to the
primary source or another retained version. Exact held-source valuation remains
independent. Ambiguous commodity/rate choices fail explicitly. Recorded-source
discovery first reattests the complete native close matrix. This does not promise
signed rate-root coverage, add commodity curve shapes for rates, or extend
generated-close scope.
Normalize existing single-source relationships from their own recorded facts;
this adds no observations, publication times, or alternate runtime path. Working
edits update the same matrix atomically and cease claiming recorded identity.
Queued calculations and agent turns retain the shared explicit input envelope.
The UI selects metadata for its selected snapshot and carries its business date
independently of UTC and recorded-close metadata.

This supersedes D334's exception admitting after-cutoff closes and their prices.
A historical view uses the close known in force at its cutoff, and every price
obeys the same certified knowledge prefix. Current authority still applies.
Replacing a close never rewrites a saved result. Existing UTC-day session-clock
capability restrictions remain; this decision does not qualify additional clocks.

Commands retain first outcomes independently of their resulting financial facts.
Reaffirming the unchanged current close or catalogue is a no-op; a changed value
is a new revision. A deliberate A-to-B-to-A sequence records a new occurrence.
No previous execution-envelope format or deployment routing fallback is admitted.

Local qualification on stock PostgreSQL 18 proves additive catalogue
membership across both time axes, immutable original and added futures with
independent marks, recorded source selection without deployment price frames,
and a claimed worker reproducing interactive scenario values and held version
evidence. An upgrade check preserves a previously recorded
close, its pins, publication transaction and certified receipt. Curve calendars,
price history and custom graphs preserve the source of each available sample;
a close that lacks a requested source is reported unavailable without hiding
later complete samples. Position charts and draft previews use exact source
identities; the UI keeps held terms distinct from new booking choices.

Volatility fits use the published option-product role at the selected business
date and exact calibration inputs from its source. Fit jobs and stored revisions
retain that definition identity alongside the exact product reference and close
or working valuation instant. The library marks a fit as available at a recorded
close only when its source pins match that close's signed source part. The
exchange worker check fits and reads the secondary part of a mixed close,
including stored observation lineage and library selection. A held option or an
option selected for booking opens the option directory, stored surfaces and fit
commands under its exact definition. A published directory read pins its definition
for the resulting surface requests and for opening a stored fit at another close.

The v1 generated-close profile and normalized report have one exact definition.
Admission checks the anchor's source matrix and publication checks the due
session version's source-qualified roots before writing any observations. New
publication checks the anchor against the current committed head under the
publication lock, even when preflight retained an older certified view.
Preflight uses its due business date and explicit derived inputs, and the
report uses the recorded close with its original source evidence.

Remaining qualification includes cross-reference mixed-product worker replay, portfolio
aggregation across distinct reference revisions, remaining product admissions and
the final browser and authority checks. Generated-close and normalized-report capabilities must be
assessed separately from interactive portfolio support. No production activation
has been performed.


## D376 — Flat power interval outputs and contextual location versions

The first power composition slice uses an explicit flat, forward-only policy over
whole undelivered native source contracts. Peak/off-peak ports retain original
curve/contract requests, including declared futures-plus-basis dependencies. Exact
TOU and output-profile relationships are normalized foreign keys; all native grid
terms must align. Existing date-only graph output semantics remain unchanged.

The selected assignment policy follows the location's activated graph at each
valuation. The first bounded assignment is one immutable logical family per exact
location/source bundle, market and delivery coverage. Creation and initial
activation commit together; certified activation knowledge controls its visibility.
The existing activation timeline selects an exact output at the valuation effective
date, once per calculation. A different logical family needs a later assignment
revision operation and is refused in this slice. No overlapping native energy
assignment receives implicit precedence.

Draft physical Side valuation is the first consumer. Booked and retained worker
admission remain refused until separately qualified. See the
[composition contract](power-curve-composition.md#supported-behavior).

## D377 · Daily futures then whole-month power forwards

The managed `daily_then_monthly_forward_v1` policy consumes four exact native
outright curves: daily peak/off-peak and monthly peak/off-peak. Each can retain
its existing futures-plus-explicit-basis `Add` construction. The saved graph
selects complete daily periods before an explicit first-of-month cutover and
complete monthly periods thereafter; the exclusive endpoint is also a month
boundary. Missing coverage, overlapping ownership, crossing source periods,
started source contracts and incompatible units/grid terms refuse. No monthly
price is broadcast into an invented daily reference contract.

Daily peak means HE08–23 and daily off-peak HE01–07 plus HE24 on every calendar
day, including holidays. Monthly products retain the exact published TOU version
and its holiday calendar. The daily windows are policy terms, independent of the
monthly TOU window. Daily fixed-total futures lots remain independent of physical
MW and selected-hour counts. The durable contract-date mapping permits equal
adjacent last-trading instants for weekend deliveries; decreasing instants refuse.
Other relative-roll and legacy date-preview consumers retain their own admission.

The primary graph preview returns native daily/monthly product points and their
covered hours. Physical Side valuation still uses the existing hourly resolver,
exact native anchor requests and generic immutable scenarios. Only selected
anchors enter the calculation dependencies. The cutover is editable only where
the selected sources provide complete coverage; there is no missing-mark fallback.
Existing monthly-only interval graphs and other commodities keep their contracts.

ICE's [Western daily peak](https://www.ice.com/products/6590471) and
[daily off-peak](https://www.ice.com/products/6590503) specifications define the
16/8 windows. A rule-derived December 2020 demo may extrapolate current product
patterns under explicit synthetic status; it does not establish actual historical
listings or official settlements. Published daily/monthly marks need not satisfy
one common flat price, and this policy makes no arbitrage-free hourly shaping claim.

Qualification: independent numerical checks cover146 anchors over2471 hours,
Christmas/weekend daily16/8, the January1 cutover to monthly holiday treatment,
March DST and separate daily/monthly futures/basis up/down scenarios. An owned
HTTP fixture qualifies24 product points over1008 hours, durable date mappings
with equal weekend cutoffs, saved publication, existing physical PV, historical
activation and write authority. This remains forward-only draft physical pricing;
actual substitution, partial fixing, booked/worker power valuation and compiled
Side compression remain separate work.

## D378 · Saved product splices feed the physical power lookup

Power product curves are ordinary saved splice graphs. Each uses two native
sources, exact identity contract maps (one contract per position, signed sum,
weight one), one context sampling node and the existing whole-delivery splice.
Daily/monthly bounds and cutover belong to the product curve. Sources retain
native futures-plus-basis dependencies; no prices are copied into new marks.

The `saved_product_forwards_v1` power policy consumes exact published peak and
off-peak outputs through the existing normalized published-source relationships.
Both products must share domain and whole-month cutover. The bounded decoder
admits only the transparent identity-map splice subtype; price-term overrides,
nonidentity weights, nested imports, other sampling policies, missing periods
and incompatible source bundles, locations or grids refuse. Daily16/8 masks and
monthly TOU masks retain their existing independent conventions. These checks
also apply at SQL publication, including exact output/port and normalized payload
checks. No new persistence relationship or pricing framework is introduced.

The physical adapter compiles those exact native requests through the existing
flat interval resolver and ordinary Side PV/scenario boundary. Only selected
anchors enter its pricing dependencies. A location family may publish version2
using exact child versions while old activations and version1 remain retained;
publishing another child version never silently changes an existing lookup.
Product previews show one product's daily/monthly points, and location previews
show the two products over the same interval ownership. Other financial and
settlement qualifications remain as recorded in D376/D377.

## D379 · Physical power settlement follows the resolved location curve

Agreed routing and captured-price policy; the bounded implementation is described below.
Physical Side parameters and delivery product select one compatible location
curve through the physical mapper. That resolved curve output declares the
exact settlement publication/index and eligibility terms. The Side has no
separate settlement target or location-versus-curve settlement switch. Product
terms select the applicable intervals and aggregation convention.

An alternate settlement requires a distinct, explicitly selected, supported
physical/pricing parameter combination with its own curve assignment and
settlement declaration. Duplicate assignments for the same combination must not
silently choose an alternate, and a configuration must not invent an ISO node
identity to distinguish pricing choices.

For a composed location curve, the physical settlement declaration belongs to
the locational output; it is not inherited from a futures input's exchange
settlement. Existing exact-version, historical-context and fixing-eligibility
contracts still apply. This decision changes no gas/crude or independent
financial Side behavior and does not qualify actual substitution or cash
settlement.


### D379 implementation checkpoint

The existing `PowerPhysicalSide`, location activation path and interval resolver
consume an exact output-owned publication/index/source relationship. The narrow
`custom_curve_power_settlements` relation retains those foreign keys without
changing prior output rows. Save, SQL publication and read admission require the
same location, DA/RT statistic, reference bundle, quote, clock and hourly cadence.
There is no Side settlement selector. Legacy graphs remain explicitly forward-only.

`power_captured_hourly_v1` supplies captured prices, with no official final-release
assertion. `captured_required_for_ended_v1` requires an actual for every ended
requested hour; this is a valuation requirement, not an ISO release deadline.
`flat_native_mark_replace_actual_v1` replaces the complete outright forecast for
a fixed interval and keeps the existing native mark on other live hours. It does
not recalibrate a whole-period average. An expired anchor with unfixed live hours
refuses; no frozen-price carry or estimate is introduced.

Ended hours select corrections at the certified knowledge cutoff. Live/future
hours additionally require capture knowledge by valuation; the eligibility bound
is applied before revision selection, so a later correction cannot hide a DA
original already eligible at valuation. The shared collected-price reader retains
its existing four-argument behavior and worker fences. Captured-only hours retain
construction provenance and have no live forward-price dependency. The interval
publication refuses the legacy date-only release/fixing operation.

Owned synthetic checks cover exact binding round trips, SQL malformed-policy
refusal, old graph activation, actual and mixed physical Side PV, missing prices,
expired actual-only anchors, visible and historical corrections, DA eligibility
and a later correction across a real valuation boundary. Ordinary Side base/up/down
PV is 49/50/48 for one actual hour at 7 and one forecast hour at 42; two actual hours
at 7 give 14 with no forward dependency. Existing forward and PPA checks remain
regressions. These are bounded correctness checks, not a performance claim.

Price demand follows the physical Side's retained product/calendar schedule,
clipped to its assignment and valuation coverage. The curve's complete declared
geometry is still validated. Unselected hours require neither marks nor captures;
a valid zero-hour product window values to zero, while any attempted unprepared
curve lookup still refuses. Other Side and native assignment paths are unchanged.

Product checks cover all-hours, peak and off-peak forecasts and captured prices,
sparse selected inputs, holidays, real 23/25-hour DST days and correction history.
December 2020 has 744/352/392 selected hours with nonuniform synthetic-price
values 9300/5456/3844. Over December 19 through March 31, trade masks select
1136 peak and 1335 off-peak hours; 384 of the off-peak trade's hours use daily
1x16 construction. Independent source up/down scenarios preserve that ownership,
and ordinary Side PV has zero sensitivity to its excluded branch.

A trade's exact published TOU can be proved by a sealed native block or a
compatible visible published interval graph. Both consumers share the product
admission reader. PPA reads additionally bound graph publication receipts by their
explicit certified knowledge cutoff; a current session cannot use a later graph
to prove an earlier read. Draft graphs and unpublished product versions remain
ineligible. The private reader and public worker fence retain their authorization
contracts; no new product or settlement fallback is introduced.

The D379 checkpoint covers draft physical power valuation; D380 extends booked
synchronous pricing below. Simultaneous DA/RT assignments for
one location, expired-anchor projection, whole-period residual recalibration,
official publication/finality schedules, worker power, cash/invoices and
futures variation margin remain separately qualified work.

## D380 · Booked power uses explicit admission, release replay and contractual change

The first in-term power consumer retains the full original month and reuses the
ordinary Instrument/Side booking and PV contracts. An explicit versioned admission
bounds the supported economic and payment terms; legacy future-only booking is
unchanged. A separately selected normal PJM DA release replay rule gates capture
availability, while real certified knowledge selects revisions. Neither means
official finality. A graph may atomically enroll an exact activation-owned
actual-only prefix; subsequent activations validate and carry only the immediate
predecessor's enrollment. No fictional historical forward anchors are introduced.

The managed close comparison reconciles one unchanged holding's native Side PV
into fixing, forward marks and capture corrections, under two explicit close and
knowledge contexts. This is contractual value change before payment, not a cash
or physical-accounting P&L lifecycle. Synchronous booked pricing is admitted;
graph worker execution remains fenced. See [the contract and numerical oracle](power-booked-roll.md).

## D381 · Firm hourly power quantities and daily-native price shapes

A profile quantity may retain 24 nonnegative local-hour MW factors under
`local_hour_contractual_mw_factors_v1`. They are contractual quantities, never
capacity-factor forecasts and never normalized. A repeated civil hour receives
its factor twice; a missing civil hour creates no interval. Exact side-owned
immutable factors compile to existing native quantity literals, and linked cash
uses the same MWh. Absent factors preserve the original definition identity;
present factors select the profile quantity's second contract version. In-term
booking selects `in_term_shaped_power_contractual_v1` explicitly.

The existing mixed-tenor physical lookup may select
`daily_native_block_additive_v1` with one exact additive interval-series foreign
key. Its complete daily 1x16/1x8 source blocks use the existing whole-block
additive calibration and shared immutable scenario machinery. Quantity weighting
does not alter that calibration. Monthly sources stay flat: monthly off-peak
futures' average of daily averages differs from a duration-weighted hourly mean.
No monthly shaping statistic is inferred.

Captured actuals replace their own hours. Remaining live hours keep the original
whole-block calibration; the shape still requires every calibration cell of a
partially fixed block. Fully fixed blocks, actual-only prefixes and monthly-only
demand need no shape cells. A common live anchor's changed shape/series revision
is a model change and refuses the bounded contractual P&L comparison. Existing
exact assignment, knowledge, expiry and worker fences remain in force.

See [the ATC example and qualification boundary](power-booked-roll.md#hourly-atc-example).

## D382 · Public landing images and films come from two bounded gateway folders

The films folder and `media-src` are superseded by D388; the images folder stands.

Owner-directed, 2026-11-12. The public page may show images and play
demonstration films, served by the same gateway and nowhere else. The public
policy in `site/headers.inc` adds `media-src 'self'`; images were already limited
to this site. No outside player, script or embed is admitted, and the page still
has no JavaScript.

`/_landing/images/NAME` reads `LANDING_ROOT/images/` and `/_landing/films/NAME`
reads `LANDING_ROOT/films/`. A name is one lowercase segment of letters, digits
and hyphens that starts with a letter or digit and ends in a listed extension:
`webp`, `png` or `jpg` for images; `mp4`, `vtt`, `webp` or `jpg` for films, their
captions and their posters. Each route states those content types itself, sends the public headers
and cache period on every answer, and answers byte ranges so a player can seek.
For GET and HEAD, any other name, nested path, folder or absent file is 404, a
symbolic link inside a media folder is 403, and none of them reaches the
application. Every other method is refused with 403 whatever the name. A
request for an absent name writes nothing to the gateway's error log. No new
operator value is required.

Both folders hold installed content. Images, films, captions and posters are
operator content: they are installed under `LANDING_ROOT`, are not part of the repository
or the application-image release, and their usage and redistribution rights are
the installation's responsibility. A page plays a film by naming it on a
`video` element with `controls`, `preload="none"` and a poster, with an optional
captions `track` from the same folder.

The owned nginx check qualifies the routes with synthetic files: content types,
headers on served and refused answers, methods, byte ranges, withheld files that
are present on disk, folders, links and the silent refusal of absent names. It does not qualify bandwidth, caching
in front of the gateway or a real installation. Films are anonymous
multi-megabyte downloads with no rate or connection limit and no access log,
and they share the gateway's connections with the workspace; refused and absent
answers carry the same five-minute public cache period as served ones. The
operator sizes and fronts the gateway accordingly
([hosted pilot operations](hosted-pilot.md)). Activation remains the separately
reviewed gateway operation of D163.

## D383 · One dark theme, stated as tokens

Decided by the owner (2026-11-12): the application takes a dark look and the
light theme is removed, not kept as a choice. There is no theme switch and no
saved theme preference. This supersedes the notes in D259
and [markets-desk.md](markets-desk.md) that a dark scheme would follow later.

- **Tokens.** Every colour is stated once, in the `:root` block of
  `web/src/app.css`, and every other rule names a token. That block declares
  `color-scheme: dark`, and each page states the same scheme in its head, so
  the browser's own controls, scrollbars and first paint are dark. A custom
  property a rule reads must be defined there or set by a view; a missing one
  is a failed check, never a fallback colour.
- **Palette.** A navy page (`--bg`) under cards (`--surface`), their insets
  (`--surface-2`) and pressed, hovered and pill grounds (`--surface-3`); three
  text steps; a blue accent for fills and selection under `--on-accent` text,
  with `--accent-text` for text in the accent's colour; and the brand's
  light-blue and amber pair for the mark, the focus ring and highlights.
  Headings and the brand use a display face of their own.
- **Contrast.** Text is 4.5:1 or better on every surface it is written on,
  accent fills included, hovered or not. Gain and loss text is above 6:1.
  Marks, focus rings and the text of unavailable choices are 3:1 or better.
  Volatility rich and cheap are 4.5:1 or better. A curve kind is a fill of 6:1
  or better under an icon of 7:1 or better. Colour is never the only signal:
  signs, bar direction, icons and labels stay.
- **Charts.** The shared chart, whose options are composed apart from the
  page, mirrors the tokens it draws in, and a check holds the two together.
  Series take a fixed order of blue, orange, green, violet, magenta and
  yellow, validated on the card surface; power and gas are the first two. A
  heatmap of one tone rises from the surface through one hue, and a diverging
  one passes through the surface between loss and gain. Its cell labels are
  written in one of two inks and keep 4:1 or better along the whole ramp; no
  pair of inks can hold 4.5:1 across a continuous ramp. The 3D volatility
  surface is shaded in slate that stays darker than the rich and cheap stalks
  standing on it.
- **Grid.** The grid library's own stylesheet is a light one, so every part of
  it a grid can draw is restated in tokens under the grid's class, and the box
  the library draws a column's hover text in is restated too.
- **Dialogs.** A dialog takes the card surface, not the ground the browser
  gives one under the dark scheme.
- **Sign-in.** The sign-in page is served without the application's
  stylesheet and states the same colours itself; a check holds them to the
  tokens.

No business rule, operation, permission or saved state changes.

## D384 · The As of is a date, and its details sit beneath it naming the close

Owner-directed, 2026-11-12. Refines the header of D354, D361 and D370; no
read, selection or authority changes.

- **Date only.** Market close shows the selected close's business day and no
  time of day. A recorded close's instant is its close convention's cutoff on
  that business day, so the header no longer states the same instant twice.
  The business day is the one the backend states for the close, never the day
  of its instant in the display time zone.
- **Working snapshots.** A working snapshot is a close of no convention, so
  nothing else names its time: it keeps its instant, beside its Working
  snapshot badge.
- **Details beneath.** **As of details** sits under the Market close, or under
  the Business date on a page read by business date, instead of beside it. It
  stays collapsed by default (D370). Its collapsed line names the close
  convention in use and nothing else; with no convention in force it says a
  convention has to be chosen, without opening or choosing one. A page read by
  business date has no close to name, and the line reads As of details.
- **Nothing dropped.** Expanded, the details keep the Close convention choice
  and the knowledge cutoff, and state the selected close's instant in the
  person's time zone. A day with several saved closes is still told apart in
  the calendar, which lists each with its instant and asks for an explicit
  choice, and a day's replaced closes are still listed under Earlier closes
  for this day. The Latest close badge and its other states are unchanged.

This supersedes D361's Header paragraph (a summary naming session and
knowledge, beside the As of) and the later wording that the summary stays
As of details.
## D385 · The repository carries a neutral default page; landing content belongs to the installation

Owner-directed, 2026-11-12. `site/` holds a small default page. It names the
software, says the installation is run by its operator, and links to the
workspace, the source and the license. It carries the software's copyright
notice and nothing else about an operator: no contact, offer, illustration or
media.

An operator who wants more installs its own page, stylesheet, icon and media in
`LANDING_ROOT`, under the same routes and public policy (D163, D382): no
JavaScript, styles only from the stylesheet, and images only from the
installation's images folder (D388). That content is operator content. It is not
part of the repository or the application-image release, and its claims, data
and rights are the installation's responsibility.

The marketing page that D163 placed here now lives outside the repository. A
page that sells needs material this repository's public-content rules exclude,
and an installation that uses the gateway template should not publish the
project owner's offer by default. The page's content checks moved with it. The
repository's content checks cover the default page only: the source and license
links, no contact or outside destination, no media, no scripts or inline styles,
and the stylesheet's cache version.

This narrows what D163 says `site/` describes and leaves its routing contract
unchanged. The gateway template, the public policy and the owned route checks
are untouched. D382's rules for naming images apply to whatever page an
installation installs; the default page names none.

## D386 · Framework trading P&L and recorded paid cash

Supersedes the date-as-payment premise of D288. Cash retains its immutable
`CashPayment_v1` unit economic identity; the selected pricing model
`cash_payment_explicit_paid_state_v2` requires recorded binding-owned allocations.
A due date establishes no payment. New native recorded-cash memberships and
revisioned payment facts are introduced by migration 0250; migration 0251 retains
authenticated completed P&L results and first-outcome save receipts.

The report uses the shared Instrument/Side PV and scenario boundary without
instrument or model switches. Paid cash leaves remaining PV; unpaid amounts stay.
Full economic P&L includes cash and position changes, with explicit transfer,
knowledge-correction and attribution residual treatment. Run presents a result
before offering Save report; Save retains that exact server-produced artifact
without repricing. Both comparison contexts and their current authority must
survive retained execution and saved reads. These are agreed requirements; see
[the implementation status and contracts](trading-pnl.md) for remaining work.

## D387 · Valuation source selection and calculation layers

The general requirement is to value an admitted portfolio using a selected
market period and a separately chosen calculation instant. Both one-day model
decay and endpoint time roll consume this capability; the one-day choice is the
initial UI selection. Shared Instrument/Side PV, immutable scenarios, explicit
policies and declared dependency-based reuse remain the required boundaries.

The mechanism resolves certified sources into a base environment and
applies typed calculation-clock, price and other supported input edits as child
layers. Source selection or refresh creates a new admitted base; it does not
change a retained scenario's knowledge or source pins. The prepared valuation
boundary and dependency contract expand together, including Side/provider caches,
without a second theta/risk engine. The initial executable policy freezes absolute
inputs and recorded state while changing calculation time forward from its source
anchor. Conditional discounting uses the same dated source curve and one exact
rational half-even rounding to 18 places; options retain their calibrated
annualized series IV. Unsupported time horizons, event crossings, scalar-only
discount rolls and undeclared reads refuse. A day uses the selected retained
clock rules, including DST; it is not assumed to contain 24 elapsed hours.

Unit and Side reuse cover price, time, IV and exact discount-provider inputs.
Price and IV sensitivities share central finite differences and typed denominator
units. The P&L consumer runs both endpoint baselines and all opening price/time
samples under one aggregate work bound before PV. Its time number is a separate
diagnostic; it does not silently become a multi-day waterfall component.

Save sends a small authenticated handle to a bounded completed-result memo.
Durable protected results and signed first-outcome receipts use retained private
installation keys, reauthorize every source and survive process restart without
pricing. Unsaved results have a 24-hour eligibility window subject to memo eviction
and restart. A serialized proof of no saved outcome permits recovery by running
again; an uncertain authorization failure does not establish that proof.

See [contracts and qualification boundaries](valuation-context-layers.md).
Separately dated sources, executable surfaces, rate axes, non-price worker
requests, event projections and full attribution ordering remain later work.
Ordinary historical admission rules remain in force.

## D388 · Landing films are linked, not served

Owner-directed, 2026-11-13. Demonstration films are published on an outside
video host first. The public page shows each one as a poster from
`/_landing/images/` inside a plain link to the film there. The page plays no
media and embeds no player, so it keeps its policy: no JavaScript, no frames,
nothing loaded from another origin.

This supersedes D382's films folder. The gateway drops `/_landing/films/`, which
now falls to the `/_landing/` 404 like any unknown path, and the public policy in
`site/headers.inc` drops `media-src 'self'`. The images folder, its naming rules
and its silent refusal of absent names are unchanged. Gateway connections no
longer carry anonymous film downloads, so the sizing and caching concerns D382
raised for films no longer apply. A link sends the visitor to the video host
under that host's own terms; the page itself loads nothing from it.

The owned nginx check installs a film, poster and captions under `films/` and
expects each to answer 404 without reaching the application, and expects the
homepage policy to carry no `media-src`. It no longer probes byte ranges, which only a
film player needed; D382's range qualification lapses with the films folder. Activation remains the separately
reviewed gateway operation of D163.

## D389 · A P&L report covers what holdings price, shows missing Greeks as missing and is returned even when it cannot be saved

2026-11-13. Refines the report of D386 and D387. Accounting, valuation,
numerical policy and authority are unchanged, and every scope that ran before
returns the same explained and residual amounts.

- **Cross terms by dependency.** Mixed gamma is requested for each pair of price
  factors that one holding's valuation declares together. A pair with no such
  holding has an exactly zero mixed difference and is not repriced. The former
  request for every pair refused any market partition of more than six factors.
  A report still covers at most 16 factors, and 16 jointly priced pairs in one
  market partition.
- **A holding's own inputs.** A holding lists Greek estimates only for the price
  inputs its valuation declares. Evidence in which its value moves with any other
  input is refused.
- **Missing is not zero.** An estimate is unavailable when its central
  differences do not converge or when one of its factors has no exact closing
  price; that factor keeps its opening estimates and has no movement. A Greek
  effect none of whose estimates is available has no amount in a currency's
  bridge and moves nothing there. A partly available effect keeps its amount with
  the count of unavailable estimates. Both remain in the residual.
- **Returned, then optionally saved.** Run returns its completed result even when
  that result exceeds the capture bound or the unsaved-result memo cannot admit
  it. The response then carries no save handle and states the reason. The
  returned result is bounded by the valuation admission limits alone.
- **Smaller evidence.** An endpoint's discount evidence states each rate-curve
  definition once; a payment names that curve and its endpoint market snapshot by
  identity. The bridge is kept once per currency total rather than for every
  holding. The report format is `trading_pnl_report_v2`; a result saved in the
  earlier format is listed, and opening it says that it cannot be shown.

Decided since by D394: the one-tick bump of the selected factor policy did not
give a convergent central gamma for tree-priced options, so their curvature
stayed in the residual. Open: a run is one request under the process request
limit and values each held option nine times; a ten-option report did not finish
within 15 seconds on the hosted CI runner. See [trading P&L](trading-pnl.md).

## D390 · The P&L page shows what moved, and the report states every figure the page shows

2026-11-13. Refines the page and the report format of D386 and D389. No amount,
policy or authority changes.

- **The backend states every figure.** The report lists every opening price
  factor with its name, its two exact prices, its change and what its delta and
  gamma explain in each currency. Factors read one curve after the other, each
  by delivery period. Holdings read by trade reference, then instrument
  reference. A bridge step names its kind, an estimate its Greek, and the report
  its time modes. The page counts, orders and lays out what it shows, and words
  a status or a reason; every amount, price, estimate and factor name is the
  backend's.
- **Missing is not zero, for a holding too.** What opening Greeks explain is an
  amount, or nothing when none of the estimates is available, for a currency
  and for each holding. The page then reads Unavailable. A partly available
  explanation keeps its amount and is marked partial.
- **One amount format.** A report amount is its exact text, a decimal or a
  fraction where no decimal is exact, with its currency reference. The page
  sends the amounts it shows, and not the report's evidence, to the shared
  amount display, and keeps the exact value beside each. The report carries no
  display text of its own.
- **Closes are offered, never assumed.** The pickers list the closes the header
  lists, named as the header names them. Until the person chooses, they show
  the header's close and what came before it: the close before it of its own
  close convention, where it has one and such a close exists, and otherwise the
  frame before it of any kind. Both are visible, can be changed before Run, and
  are sent as explicit identities. When the header names no close, what the
  page offered is withdrawn and Run is refused. Closes the person chose stay.
- **The knowledge cutoff is a local time.** An untouched cutoff stays the exact
  instant of the Risk scope; an edited one is resolved by the backend's time
  inspection. Whenever the Risk scope is read again or changed, the result and
  the cutoff are cleared, and the empty cutoff is refilled from the scope, never
  from the browser's clock.
- **Unsaved and unconfirmed states end.** A save the server refuses outright
  leaves nothing outstanding. A save whose outcome is unknown can be retried
  with its original request or discarded. After a discard or a refusal the
  saved reports are read again, and a result they hold reads as saved under its
  name. A confirmed save stays confirmed when that list cannot be read. Saving
  redraws the save bar alone.
- **Saved reports describe themselves.** The list gives each report's save time,
  the two closes it compares, its books and its trade selection. It reads the
  100 most recently saved, lists those the person may still read, and says when
  older ones exist.

Open: the list reauthorizes each report it reads, on every read. Its cost at a
hundred reports is unmeasured and it has no paging. See
[trading P&L](trading-pnl.md).

## D391 · Contract observation curve terms

Implemented locally, 2026-11-13. A custom curve can state a contract price as a
sum of averaged contract-position observations over a calendar month or a trade
month, valued before, during and after that period. This adds one recipe node
kind, `contract_observations`, with implementation
`contract_observation_terms_v1`, to the existing connected recipe engine. It adds
no price facts, no aggregation and no new pricing mode.

For each target delivery month (`targetFrom`, the first day of an explicit month,
and `targetCount` from 1 to 120) the node produces one cell: the sum of its
groups. A group is the normalized weighted mean of its terms. A term is the
equally weighted mean, over its observation days, of one contract position,
optionally less the mean of a second position (`lessPosition`) over the same
days. A node states 1 to 16 terms with contiguous ordinals from 0; each names a
group, a positive exact decimal weight, a position from 1 to 120, an optional
different second position and a period:

- `calendar_month_of_delivery_v1`: the observation days of the target month;
- `trade_month_of_delivery_contract_v1`: the observation days on which the
  target's delivery contract resolves as position 1 at that day's sampling
  instant, scanned from the prior contract's expiry date through the delivery
  contract's expiry date.

Observation days are `calendar_days_v1` (every day) or `business_days_v1`, the
business days of an exact pinned reference calendar. A business-day node names
its `calendar`; a calendar-day node names none. The node reuses the recipe's
explicit `sampling=context_utc_time` and
`corrections=exact_context_frame_history_latest_visible` policies, and its
`roll` is `contract_expiry_roll_v1`. Every parameter is required; nothing
defaults. The arithmetic is the existing `SignedSum` and `WeightedMean` cell
formulas in the connected plan, so results stay exact rationals.

Four choices define this contract. Weights are normalized within a group, and
a spread is a declared second position rather than a signed coefficient, because
two thirds and one third are not exact decimals and formula weights are exact
decimals; weights 2 and 1 give exactly 2/3 and 1/3. Only
`contract_expiry_roll_v1` is admitted, because recipe position selection already
rolls at recorded expiry; `explicit_contract_roll_v1` refuses in this operator.
There is no fixing-clock or expiry-policy term: selection and sampling share one
instant, so an observation is always read while its contract is live and no
carried final settlement is needed.

Fourth, decided by the owner on 2026-11-13, an observation day on or before the
context date is a frozen actual with its exact observation; only a day after the
context date is a live dependency. The context day's observation is frozen like
a past day's, which agrees with the swap observation path: it freezes an
observation whose fixing instant equals the valuation instant. At the fixture's
2027-01-19 close a +1 shock to G therefore moves the January average by 1/5;
only the 2027-01-20 observation of G is still live. A later day may select the
same contract as the context day, so one calculation can hold a frozen and a
live observation of one contract at the context instant. They are separate
samples and separate leaves, and are never merged.

The trade month is defined by selection. On a contract's last trading day the
day belongs to that contract's trade month only if its sampling instant is
before the recorded expiry; at or after expiry, position 1 is already the next
contract and the day belongs to the next contract's windows. No day is priced on
two contracts. A trade month whose delivery contract is the last in the universe
drops its expiry day in the same way.

A day before the context date reads its retained historical sample, at that day
at the context's UTC time of day. The context date reads, from the context
frame, the observation of the contract selected for it at the valuation instant
(that day's sampling instant), compiled as a frozen fact by the same
current-observation freezing the swap observation path uses. It must be that
contract's own daily settlement or trader mark observed at the valuation
instant. Later days read the live context sample of the contract selected for
that day, so projected days carry that contract's primitive quote factor.
Nothing is carried forward or estimated. A due observation without its exact
sample refuses with `recipe_input`; an average is never taken over fewer days.
The historical-sampling refusal for `sample` nodes is unchanged.

The terms enter graph equality and formula text (a typed `observationTerms=[...]`
argument), and a saved-version preview compares them. The terms and the resolved
windows enter the canonical declaration and its manifest. Other node kinds keep
their exact declaration bytes. A business-day node
requires its calendar pin, which must name the node's calendar and contain every
resolved window day. Supplied windows must cover exactly the targets and terms,
and their days must belong to their stated period.

The node itself feeds only `weighted_panels` (for example, to add a differential)
and `output`. The engine refuses any other consumer with `recipe_definition`; in the
database, migration 0252 extends the panel guards so a saved `weighted_panels`
node may take this kind as an input. A curve whose output is this node, or a
`weighted_panels` node directly fed by it, has the curve kind
`observation_formula` (D259).

Refusals are structured:

- `recipe_definition`: a missing, extra or unsupported parameter, version, roll,
  day rule, sampling or correction policy; a target month not on day 1; missing,
  gapped or more than 16 terms; a term with an invalid group, a missing (`null`)
  or out-of-range position, an invalid or equal second position, an unsupported
  period, or a weight that is not positive exact decimal text below 10^24 with at
  most 18 fractional digits, each message naming the term, numbered from 1 as
  the editor labels its rows (the `ordinal` stays 0-based), and the member
  (for example `Observation term 2 position: …` for ordinal 1); a group whose weights cannot be
  summed below 10^24, refused when saved because the recipe could never
  evaluate; a calendar on a calendar-day node or none on a business-day node;
  terms on another kind; an unsupported consumer; and a `position` or
  `lessPosition` member present as anything but a whole JSON number or `null`
  (the text `2e` the editor sends as typed, a fraction such as `1.5`, a whole
  number beyond the 32-bit range, a boolean or an object), refused while the body is read with `An observation term
  position must be a whole number from 1 to 120.` That message cannot name the term, because
  it is raised for the member alone. An absent member is a malformed request,
  refused by request binding as `400 request_format`.
- `recipe_input`: no single delivery contract for a trade-month target, a
  delivery contract with no prior contract, a position beyond the contract
  universe, a calendar that does not cover a window, an empty window, supplied
  windows that do not match the targets and terms or their periods, a past
  observation day without its retained sample, and a context day whose context
  frame holds no observation of the selected contract at the valuation instant
  (absent, or only an earlier mark), whose source carries contract price terms,
  or whose source is a composite (`Add` or `ScaleAdd`) curve. Each of the last
  two has its own message: a frozen observation reads the source contract's own
  settlement or mark, and a composite curve derives its prices from other
  curves and has none to freeze.
- `recipe_reference`: a business-day node without its exact calendar pin, a pin
  naming another calendar, or a window day that is not a business day of it.
- `recipe_formula`: formula text whose term omits `lessPosition` or adds an
  unknown member. An explicit `null` second position is required.
- `custom_curve_definition` (API): a business-day node without its calendar; a
  preparation that would read more than 366 past observation days across the
  definition's observation nodes (one historical frame each, the bound of date
  sequences), refused before any is read; and a preview body that differs from
  its saved version, including by a term weight.
- Database: `recipe_observation_terms`, `recipe_observation_policy` and
  `recipe_observation_calendar` from the term and publication guards.

Migration 0252 is additive. It admits the node kind, adds
`market_data.custom_curve_observation_terms` (one row per term, keyed by curve
version, node and ordinal, with column rules for group, weight, positions and
period) with the row security, guards and grants of the other custom-curve node
tables, refuses a term row on another node kind, and revalidates parameters,
terms and the calendar binding at publication. It extends the panel-type list of
the two panel guards (`guard_panel_weight`, `guard_panel_publication`) to admit
this kind as a `weighted_panels` input, after pinning their prior definitions by
hash. Published terms are immutable. No rows are rewritten. The preview's
migration loop qualifies it (`tools/check_contract_observation_upgrade.py`). In
every owned preview the pins refuse a changed guard body, owner, configuration,
ACL and node-kind constraint. The populated qualification runs once, under
`--contract-observation-curve-check`, on the base preview fixture loaded in one
transaction on the prior schema (the crude fixture is applied after the
migration loop). It seeds a published `weighted_panels` combination; the version
reads back unchanged after 0252 and both panel guards still refuse a source
input, as they did before it. The contract dates mode's `window_frames` fixture
cannot load in one transaction, because it seals a pinned contract curve whose
date admissions that mode inserts only by rewriting the load.

The API prepares and previews the node through the ordinary custom-curve
operations and offers it in the operator catalog with its admitted choices. The
Curve builder presents those choices and term rows; it computes nothing.

Checks run on synthetic data. The managed core check asserts, for the fixture's
2027-01 target with a January business-day average and 2:1 weighted December
roll spreads, 69.96 on 2026-12-01 with exact per-contract shocks (prompt F +1
gives 70.96; G +1 gives 69.96 − 1/15; H +1 gives 69.96 + 1/15; all three +1
gives 70.96); on 2026-12-22 the same price with the roll frozen (F has no live
factor; G +1 gives 70.56, H +1 gives 70.36); 70.02 on 2027-01-20 with G frozen
(G is no live input; H +1 gives 70.42); 70.04 on 2027-01-19, where G +1 gives
70.24 and H +1 gives 70.44; 20983/300 on 2026-12-17 inside the trade month, with
12-15 to 12-17 frozen, where F +1 adds 1/4, G +1 adds 13/30 and H +1 adds 19/60;
70.00 on 2027-01-25 with no live futures; a two-target case at 10724/155 and
4807/70; and the engine and declaration refusals above, including a missing past
observation, a context frame without the context day's contract or with only an
earlier mark of it, a frozen sample from a past frame, a composite (`Add`)
source and a source carrying contract price terms on an observation-day context,
and the term number and member each term refusal names. Planning
a consumer at 2027-01-20 refuses with `recipe_input` when only the context
instant is supplied; with the sampling instant of every window day it plans
sixteen native inputs (F, G and H on each December day, G on 2027-01-18 and
2027-01-19, G frozen at the context day and H live at the context date), and the
curve prices 70.02 under that demand. An API check admits 366 past observation
days and refuses more, counting a day once across operations; the context day's
frozen observation and later days read the context frame and are not counted.

Over HTTP in an owned stock PostgreSQL preview, the published curve with a −1.50
differential prices 68.46 on 2026-12-01 and 2026-12-22, 68.52 on 2027-01-20 and
68.50 on 2027-01-25, with the expected live inputs at each; on 2027-01-20 only H
and the differential are live. A consumer reading it through `published_source`
prices the same values, with the same live inputs on 2027-01-20, and calendar
availability (`market/dates`) for either definition lists the four priced closes; without the window
days' sampling instants the consumer's three later closes are unavailable. Before
the 2027-01-19 settlement is recorded the finished average refuses, and the
knowledge view captured then still refuses afterwards. A later correction to
69.55 gives 68.51, also through the consumer, while the knowledge view before it
reproduces 68.50. A fifth, deliberately incomplete close on 2027-01-22 omits
H, the contract that observation day selects, and the preview refuses with
`recipe_input` naming the day rather than take the 2027-01-22 settlement read
as history elsewhere. A term whose position is `null` refuses with
`recipe_definition` naming that term. The storage check covers the table rules,
security parity with the other node tables, publication refusals and
immutability. The browser suite builds the curve through the Curve builder's
controls, previews 68.46, saves, reloads every term unchanged and shows the
backend's refusals of a cleared weight and of a new term with no position beside
the operation.

A published curve that reads contract observation terms, itself or through a
`published_source` at any depth, is not a trade projection until a consumer is
qualified. Projection choices (the swap catalog, swap observation options and
the gas ticket's forecast choices) never offer it. Projection admission refuses
it with `custom_projection` before any output shape is compared: the
published-projection qualification of gas compositions, and swap observation
options, preview, booking, amendment, draft pricing, draft risk and scheduled
pricing, which read the projection from their own terms and refuse it first.
A curve whose newest version reads these terms keeps its older ordinary
versions as choices, none of them marked as the version in force. Gas setup
publication does not check for such a curve; every valuation through that setup
is refused with `custom_projection`. Curve
preview, save, publication, `published_source` consumption, `market/dates` and
market preparation are unchanged, so a later consumer can be qualified through
the ordinary preparation path. An API check against the owned preview publishes
the formula curve, a `published_source` consumer of it and an ordinary
differential curve whose second version reads the formula, and asserts that
only the ordinary curve's first version is offered, not as the version in
force, and accepted; the five swap routes refuse forged references to the
other two.

Not implemented or qualified: no settlement finality is exposed to a Side; no
trade, ticket or cash consumer exists, and the only consumer is the synthetic
formula curve (indexed crude consideration on a Side is separate, later work);
explicit roll boundaries; one synthetic fixture. Every observation day is sampled
at one UTC time of day, so a window that crosses a daylight-saving change of a
local-time close is not modelled. A source node carrying contract price terms,
or a composite (`Add` or `ScaleAdd`) source curve, that feeds this node is not
refused when saved, but its context-day observation refuses with `recipe_input`
on every observation-day context, because a frozen observation is read only
from a direct source's own settlement or mark; past and later days of such a
source are not refused by this rule. The managed check covers both refusals; no
HTTP check builds such a source. Over the API, a context frame that lacks any
observation the context day's source read needs is refused for the day, without
naming the contract or saying whether a frozen or a live day needed it. "Feeds only"
holds for the node itself: a consumer that reads the published output through
`published_source` may still average, look up or splice its cells. The check
inserts the late settlement and its correction by SQL: the correction endpoint
stamps receipt at the current time, and the observations table requires
`observed_at <= received_at`, so a correction of an observation dated after now
cannot be recorded through it. No production activation is implied.

## D392 · Risk reports which of its views it shows

2026-11-13. Refines the page report of D191 for Risk. No read, authority or
calculation changes.

- **The report names the view.** Risk is one page with five views. Its
  selection is exactly `{"view"}`, one of `reports`, `pnl_explain`,
  `scenarios_greeks`, `var_es` and `run_history`. On Reports alone it also names
  the retained report open there, as the page's own read
  (`portfolio.risk.jobs.id_v1`). A report naming no view, another view, or a
  selected report outside Reports is refused before admission
  (`page_report_invalid`).
- **Looking at and the assistant see the same view.** Looking at reads "Risk ·"
  and the view's sidebar name, and follows each change of view. Read workspace
  page returns the selection as asked, and the page digest names the view. The
  reads behind Risk are the same in every view.
- **Back reopens the view.** Back to a place on Risk reopens the view it showed.
  A Navigate target to Risk still opens the page on Reports.

## D393 · Live curve outputs and explicit close capture

Live contract displays and fresh close capture select outputs at the selected
business instant under `live_contract_outputs_v1`, using each exact contract's
recorded marking cutoff. They never compare with the wall clock or infer an
exchange first-trading time from definition creation. The existing bounded
new-trade window stays separate.

The display preference `curve_display_v1` initially shows eligible contracts;
users can include captured inactive contracts as muted, labelled metadata. Both
displays price the same eligible outputs. Evaluation still refuses missing
required inputs; browsing shapes can describe an unavailable contract without
a price. Definitions, observations, dependency edges, held instruments and exact
historical requests remain intact. An expired source remains usable only under
its explicit supported transition and certified final evidence. An interval anchor omitted from live outputs is admitted only
when every consuming shaped curve qualifies that frozen input.

Close capture requires an explicit choice: retain exact selected inputs or create
a fresh live output selection. Live capture trims only session-declared roots,
keeps retained dependency inputs and refuses an empty required root or missing
final evidence. It never rolls to another contract implicitly. Exact capture
continues to refuse unsupported expired roots.

Both commands retain the original request and first outcome before resolving
mutable source frames or session setup on a retry. Policy changes under a reused
request ID conflict. Every attempt rechecks current authority and source
visibility. Migration 0253 validates the display preference; migration 0254
retains authenticated capture receipts. These require an operator-qualified
schema upgrade under D135 before image promotion. The release now contains
259 regular files, within the 512-file archive inventory of D391;
byte/path/type/hash limits remain unchanged. Qualify and install the matching
operator archive reader before admission; this does not authorize automatic
schema changes.

The bounded implementation has pure eligibility/output/frozen-anchor checks,
owned PostgreSQL/HTTP capture, concurrency and revocation checks, and browser
visibility and lost-response recovery checks. This does not implement futures
variation margin, exercise, delivery, cash lifecycle or economic horizon risk.

## D394 · A P&L report's price bump is selected in its request and offered at two declared price steps

2026-11-13. Decided by the owner: the bump is the person's to set, in the page's
advanced settings, and what the page offers follows the measurements. Decides the
point D389 left undecided. Accounting, valuation and authority are unchanged.

- **Cause.** A listed American option is priced on a tree rebuilt around each
  futures price, so its value is piecewise linear in that price. It bends where
  a lattice level crosses the strike, and those prices lie one price step apart:
  the futures price times exp(2 · volatility · √(years ÷ steps)) − 1. A one-tick
  central gamma across such a bend is the bend divided by the bump and doubles
  as the bump halves; between bends it is close to zero.
- **Declared price step.** A valuation may declare, for a price dependency, the
  smallest move of that price its model resolves. It is a property of the model:
  it identifies no repricing and assigns no exposure. A solved futures option
  declares its lattice's step; one valued at intrinsic declares none. A step
  names one directly quoted live price input.
- **Selected bump.** Factor policy `held_primitive_prices_selected_bump_central_v1`
  takes its bump and agreement from the request, every member stated: 1 to 1,000
  trading ticks; 2 or 4 price steps, or null for ticks alone; a nonnegative
  absolute tolerance; and relative tolerances from 0 to 1 for deltas and for
  gammas. A factor priced by a holding in scope that declares a step is bumped by
  the selected steps of the largest such step, rounded up to whole ticks. Every
  other factor, and every factor when no steps are selected, is bumped by the
  selected ticks. A tick bump smaller than two declared steps is refused before
  pricing, naming the factor and the ticks they span. Nothing is filled in.
  A run costs what it did: the six price samples move, and none is added.
- **What is offered.** The policies the page reads offer two price steps, one
  tick, 0.000001, 0.15 for deltas and 0.10 for gammas. Two steps put the half,
  nominal and double steps on one, two and four whole steps of the declaring
  holding. A factor has one bump, so another option on the same future, with
  another volatility and step, is bumped between its own bends: of fourteen
  such options fewer than ten keep their gamma within 5% and thirteen within
  10%, hence 0.10. One bump serves both Greeks, and a small delta changes by
  more than 5% of itself across four steps while its nominal errs a third as
  far: hence 0.15. The page shows the offer in a closed Advanced settings
  section, states it in that section's title line and sends it explicitly.
- **One tick retired.** Decided by the owner.
  `held_primitive_prices_one_tick_central_v1` is retired, and a request that
  names it is refused. Under it an at-the-money tree-priced option had no gamma
  amount. Away from a bend, with nothing discounted, its three estimates were
  exactly zero and agreed, so it stated a zero gamma the option does not have.
  A book with no declared price step can still select one tick.
- **Measured error.** No bound is claimed for every option. The calculation
  checks pin, at the offered agreement: on the oracle's options and five more
  at the money, each at two of its own price steps, a used gamma within 7% of
  Black-76 at a unit discount and of an independent 2,000-step tree under
  discounting, and a used delta within 5%, low-delta options included; on 48
  options drawn from a fixed sequence, every gamma used within 3.5% and every
  delta within 4%; and the largest errors found for an option with time value,
  a used gamma 7.8% high far from the money, 8.2% low beside an early-exercise
  boundary and 8.1% high under another option's step, and a used delta 5.6%
  high under another option's step.
- **Report.** The format keeps its name. A report gains each factor's bump, the
  request's selection and, in its sources, the declared steps.

Not chosen. A flat tick multiple fits one range of maturities. The realized
move as the bump reproduces the tree's price-only revaluation exactly, but for
a move under one price step the gamma it shows is not the option's. A looser
agreement at one tick admits estimates near zero. A single 5% agreement
withholds the delta of low-delta options and the gamma of options that share a
future. The first three were measured on 2026-11-13 on the exchange example
and are pinned by no check; the calculation checks pin the fourth.

Open. A holding's estimates depend on the other holdings in scope that price
its factor, so reports over parts of a scope need not add up: under another
holding's larger step an option exactly on a bend can have no gamma and a
low-delta option no delta. An option worth its intrinsic value close inside its
exercise boundary can be given a gamma, because its down legs reach outside
the boundary. A bump that takes a futures price to zero or below fails in the
option's valuation without naming the factor. Portfolio risk, VaR and deal risk
still bump by ticks; scenario values smooth in the futures price would remove
the cause for every consumer and need their own model version. See
[trading P&L](trading-pnl.md) and [futures options](futures-options.md).

Decided since by D395: the portfolio risk bump report refuses a shock under two
declared price steps. Deal risk values futures and swaps only and reaches no
option. Parametric VaR and the PCA hybrid still bump by ticks. D396 adds a tree
centred on the strike under its own model version, selectable and not stated.

## D395 · A bump report refuses a shock under two declared price steps

2026-11-13. Decided by the owner as the first step of a staged change whose
second step is a tree with values smooth in the futures price (D396). Extends the
declared price step of D394 from the trading P&L to the portfolio risk bump
report. Valuation, every value the report states and authority are unchanged.

- **Cause.** The bump report reads each delta and gamma from one up and one down
  revaluation at the shock the request states, and tests no agreement. A
  valuation that declares a price step (D394) is straight between bends, so a
  shock inside one step reads the slope of one piece and a second difference
  that is not its gamma. Measured through the report on the exchange example on
  2026-11-13, at the one-tick shock its live check then used: a held call's
  gamma read 3.0% of the option's gamma and a held put's 0.3%. Across a bend the
  same figure reads 61 to 149 times too large.
- **Refusal.** A bump report is refused with `risk_bump`, before any scenario is
  priced, when a shock is smaller than two price steps that a holding in scope
  declares for a quoted price the shocked target moves. A target that moves
  several such prices is held to the largest step. The message names each such
  target, up to three, with the smallest shock in whole trading ticks that spans
  two steps, and counts the rest. Nothing is resized or filled in: the shock is
  also the scenario the person reads. A step is declared at the unstressed
  price. Where nested stresses move that price the step is taken at the stressed
  one, in proportion to it, which is exact for a tree whose levels lie a
  constant factor apart.
- **Reach.** Every way a bump report is asked for: the immediate report, a
  queued job when it is submitted and when it runs, and each part of a saved run
  definition. The Blotter's risk tab, the delta ladder, the Positions widget and
  the desk's Delta column read those runs.
- **Not covered.** Nested stresses move the scenario and are not differenced, so
  they take any size. Joint derivatives state whether their half, nominal and
  double estimates agree. A parametric request sizes its own bumps in trading
  ticks and is left as it was. Its agreement test does not see this cause:
  three bumps inside one straight piece always agree. Measured on 2026-11-13 and
  pinned by no check, at one tick the three delta estimates of all 48 sampled
  options agreed within 0.0001 while a delta was up to 1.4 points off, and the
  gamma it shows beside them is a one-bump figure. Historical and Monte Carlo
  VaR reprice in full.
- **Measured error.** No bound is claimed. On 22 options of the exchange
  example, one pair at two to six of the option's own price steps read a gamma
  within 4% of the option's and a delta within 1.5 points; the error grows with
  the shock, to 7% at ten steps. Those figures were measured on 2026-11-13 and
  are pinned by no check. The live check pins the two solved options it holds at
  two price steps, and one of them again under a nested stress of 1.00: a delta
  within 0.3 points and a gamma within 1.5% of an independent tree at the held
  volatility. It also pins the refusal of a whole-curve shock and of a shock that
  spans two steps only at the unstressed price.

Not chosen. Sizing the shock for the person changes the scenario they asked
for. Withholding an option's delta and gamma at a small shock leaves the person
with none.

Open. A shock has no upper bound, and a delta read across many price steps
drifts from the option's own. A parametric report's option deltas and the gamma
it shows. The catalog does not state a factor's smallest shock, so a page
learns it from the refusal. A run definition saved with a smaller shock is
refused when it next runs.

## D396 · A strike-centred option tree is selectable by its own numerical policy and is not the stated one

2026-11-13. Decided by the owner as the second step of the staged change of
D395: build the tree behind a new policy id and measure it before deciding
whether to state it. What the tree declares and how it is computed follow the
measurements. The rebuilt tree, every value it gives and every stated policy are
unchanged.

- **Policy.** `american_futures_option_leisen_reimer_v1` is a Leisen-Reimer tree
  with the Peizer-Pratt inversion at 401 steps. It shares the day count, the
  volatility bracket and the iteration limit of `american_futures_option_crr_v1`
  and states a step stability tolerance of 0.01. An option numerical policy
  names its lattice. A request selects a policy in its pricing policy's option
  valuation, and a name that is not a policy is refused. A valuation's declared
  model version is the numerical policy it was calibrated and is repriced under,
  and its calibration receipt names it.
- **Why centred on the strike.** The strike lies between the tree's two middle
  terminal nodes at every futures price, so no level crosses it as the price
  moves. That crossing is the bend D394 found in the rebuilt tree.
- **Declared price step.** At a unit discount nothing is exercised early, the
  value is smooth in the futures price and the tree declares no step. Under
  discounting the exercise boundary crosses the tree's levels as the price
  moves and the value keeps an oscillation of about one level spacing. The tree
  then declares that spacing, the futures price times u ÷ d − 1. Near the money
  it is the rebuilt tree's step within 1%; far from the money it is set by the
  distance to the strike and is wider. The P&L bump (D394) and the bump
  report's refusal (D395) apply to it unchanged.
- **Measured.** The calculation checks pin, in the product's arithmetic:
  agreement with an independent 60-digit evaluation of the same lattice to 22
  decimal places; at a unit discount, a value within
  0.025 · F · σ · √T ÷ Steps² of Black-76 on the oracle's cases, a constant that
  rises to 0.026 and 0.053 two deviations out of the money where volatility
  times root time is one and two, and a one-tick delta within 0.001 points and
  gamma within 0.005% of Black-76; under discounting, a value within
  0.00005 · F · σ · √T of an independent 20,000-step tree for 33 of the oracle's
  34 options and within 0.0002 for the other; on 48 options drawn from a fixed
  sequence and discounted at 5% a year, at one tick 47 deltas that agree within
  0.0001, each within 0.15 points, nine gammas over 2% off, seven of them over
  5% and in the money, and a gamma 23% off that the offered 10% agreement would
  use; and at two declared price steps every one of those gammas within 2% and
  every delta within 0.4 points. The live check selects the policy in a bump
  report on the exchange example: each series solves to a volatility within 0.5%
  of the rebuilt tree's and is worth its settlement within half an increment, a
  one-tick shock is refused naming two level spacings, at two of them each
  solved option's delta is within 0.3 points and gamma within 1.5% of an
  independent tree, and a queued job replays to the immediate report.
- **Cost.** Measured on the development machine and asserted by no check: one
  tree price takes 1.3 to 1.4 times the rebuilt tree's, and the live check's
  report took 2.1 to 2.2 s against 1.6 to 1.9 s on the rebuilt tree.
- **Reading a run.** A report that values options states in its heading the
  option valuation policy its run selected, in the backend's identifiers. A
  full read of a job says whether its run was valued under the pricing policy
  the catalog states now. The Risk page opens a retained run as a scope's
  current report only then; any other run is opened from Reports and runs. The
  page makes no further read for this.
- **Numerics.** A node's price is a centre, running from the futures price
  towards the strike, times a spread; each is one exponential of a scaled
  logarithm. The logarithm of a probability under one half is formed from the
  inversion's exponent, so it stays finite where the probability rounds to
  zero: hundreds of deviations from the money the tree stays at the futures
  price and is worth exactly intrinsic. Close to d1 or d2 = 0 the inversion is
  formed from the deviations themselves, not from a difference that would keep
  few digits. The top of the solver's bracket, where the highest node or the
  widest spread reaches 10²³, has no closed form and is found by halving. The
  highest node mirrors the futures price about the strike, so the tree's range
  depends on both prices and is narrower than the rebuilt tree's for a strike
  far above the futures price.

Not chosen. Declaring no price step for the strike-centred tree: under
discounting a one-tick gamma of an option in the money is then shown over 5%
off, and the offered agreement uses one that is 23% off. The rebuilt tree with
its last step replaced by the closed form keeps a visible bend: in a binary64
prototype its one-tick gamma was within 5% at 17% to 100% of prices where the
strike-centred tree's was at 92% to 100%. More steps cost their square. That
prototype figure was measured on 2026-11-13 and is pinned by no check.

Open. Whether to state the strike-centred tree. Stating it needs a schema
release, because the stored volatility-surface tables accept only the rebuilt
tree's policy; a new pinned digest and new example calibrations; and one
decision for the Blotter, the risk catalog, the trading P&L and volatility
surfaces together. It would not remove the two-step bump for discounted
options. Parametric VaR, the PCA hybrid and joint derivatives have not been run
through the API on a book valued under it. An option beside its exercise
boundary has no usable one-tick gamma on either tree. A run retained before a
change of the stated pricing policy is no longer opened as a scope's current
report after it.

## D397 · Current close listings and exact price inspection

Close conventions have append-only current presentation listings. A listing pins
an exact published session version, its display name and whether the convention
is available. Unlisted conventions disappear from current discovery before the
frame limit is applied, remembered choices return unavailable, and new session
versions, choices and close facts refuse. Accepted command retries retain their
first outcomes; an unchanged fact remains a no-op. Exact retained close reads and
historical calculation authority remain independent of current listing status.
No close is retimestamped or rewritten by a listing change.

`SealMarketDefinitions` and current write context authorize listing publication,
with an explicit expected listing version and request identity. Listing knowledge
uses certified commit times retained in immutable receipts; conflicting or
non-increasing knowledge refuses. The current presentation policy selects the
latest certified listing, or its writer's single in-flight change. A label applies
only to its exact pinned session version. Existing conventions without a listing
remain available under the explicit compatibility policy.

Price inspection returns the evaluated snapshot, exact definition/reference
source and its selected observation ids. The UI validates lineage against that
selection, rather than the primary frame's observations. Historical revisions
returned for inspection cannot satisfy a missing selected pin. The existing
primary and declared input-market correction paths retain their editors; other
sources offer read-only version inspection. General source-aware correction
authoring remains a separate consumer.

Isolated stock PostgreSQL checks cover authorization, retirement, immutable
retained inputs, first outcomes and upgrade preservation. The web checks exercise
a separately sourced curve and inconsistent snapshot/source/lineage refusal.
Application/schema publication and installation-specific data consolidation are
separate, explicitly approved operations.

## D398 · P&L explain compares a prior date with a current date of one close convention, and counts one calendar day on the prior close's clock

2026-11-14. Decided by the owner. Refines the page's pickers of D390 and the
request contract of the one-day time effect of D387. Valuation, the
reconciliation, every amount a report states and authority are unchanged, and
there is no schema change.

- **Names.** The page's two dates are **Prior date** and **Current date**. The
  current date starts as the header's date, which need not be today. The
  request's members stay `opening` and `closing`, and a report keeps Opening
  and Closing for its values and prices.
- **One convention on the page.** The pickers list the recorded closes of the
  header's close convention, each named by its business day since the
  convention names its time of day, and the working snapshots, each named by
  its instant. The convention is stated once beside them; the header chooses
  it. With no convention chosen the page lists working snapshots alone and says
  where to choose one. A date the person chose that the convention no longer
  lists is left unchosen, never replaced. The rule of D390 for what the pickers
  show until the person chooses is unchanged.
- **The backend stays general.** A run still takes any two frames in increasing
  order: closes of two conventions, or a working snapshot at either end. No
  pair of frames is refused for its conventions. Comparing the last close with
  a working snapshot must stay possible, and a comparison across conventions is
  valued correctly.
- **The clock comes from the prior close.** One calendar day of model decay
  runs from the prior date to the same local time on the next calendar date of
  a calendar clock. Where the prior date is a recorded close, that clock is the
  clock of the calendar its exact close session version pins. The request names
  no clock, and one that names a clock is refused with `pnl_time_policy`: it is
  neither obeyed nor ignored. Where the prior date is a working snapshot, which
  belongs to no convention, the request names the clock as a full clock rule,
  as before; the policies offer two. One that names none is refused with the
  same code. The roll to the closing instant takes no clock, as before.
- **Read, never assumed.** A close names its exact session version, which is
  immutable configuration and is read by its key. That version's calendar and
  the calendar's clock rule are reference data, read under the prior endpoint's
  own bound context: its knowledge cutoff and its effective date. Where they
  cannot be read there, one calendar day is refused with `pnl_time_clock`; the
  roll needs no clock and still runs. No clock is taken from the current date,
  the header, the person's time zone or the host.
- **Decided early.** The roll, and one calendar day on a clock the request
  names, are decided before any endpoint is read, so a clock rule the host
  cannot load is refused there. A convention's clock is decided once the prior
  endpoint is read and before the current one is prepared.
- **Why the prior date's.** The decay starts there. The clock decides only
  which instant is the same local time on the next calendar date, so two clocks
  give different instants only across a change of offset. New York changes its
  offset early on a Sunday: from a weekday close there the day is always 24
  hours, and only a calendar that has Saturdays has a close before a change.
  From 17:00 in New York on Saturday 2026-10-31 the day is 25 hours on that
  clock and 24 on UTC.
- **What a report states.** `opening.close` and `closing.close` give a recorded
  close's convention code, version and name with its business day, and are null
  for a working snapshot. `time.clock` gives the clock rule, what it is (its
  IANA zone, or its fixed offset from UTC, since a rule's code is only a name),
  its source, `prior_close_convention` or `request`, and for a convention its
  code, version, name and calendar; it is null for the roll. The request a
  report retains shows a null clock where the convention supplied it. The page
  reads a recorded close as its business day, names the convention once when
  both dates share it and beside each date when they differ, and says under the
  time effect which clock one calendar day was counted on, by its code and what
  it is, and whose it is.
- **The name a report states.** It is the convention's own name, which never
  changes. A current listing may show the convention under another label
  (D397); that label is presentation, so the page's convention line follows the
  header while a result keeps the name it was run under.
- **Saved reports.** These members are additions to `trading_pnl_report_v2`. A
  report saved earlier still opens and keeps the clock it was run with in its
  time partitions. It states no closes, so its period reads as two instants.

Not chosen. Refusing two conventions in the backend removes a comparison that
is valued correctly, and a comparison with a working snapshot would need an
exception to it. Taking the clock from the current date or from the pair: the
decay starts at the prior date, and two closes may keep different clocks.
Keeping the clock a required input: it was asked on every run and changed a
figure only across a change of offset. Giving a working snapshot the header
convention's clock: a working snapshot belongs to no convention.

Open. The clocks offered for a working snapshot are a list of two in code, not
reference data. The pickers are not limited to a historical view's own date. A
report keeps Opening and Closing in its tables and legends beside the page's
Prior date and Current date, and the saved-report list reads a report's dates
as instants. An IANA clock rule states its tz database release, and a host with
another release refuses the run with `clock_tzdb`, as for every reference
clock. A session version pins the calendar of the catalogue's calendar source
at the time it was saved. Where that reference version is not in force for the
prior date under the bound context, the convention's clock cannot be read
though closes were recorded under it; no check constructs that case, nor a
session saved through the session operation. See
[trading P&L](trading-pnl.md).

## CI dependency caches (2026-11-14)

Cache NuGet and npm package downloads in GitHub while retaining unconditional
locked restore/install commands. Replace per-job PostgreSQL signing-key downloads
and repository refreshes with reviewed, SHA-256-pinned stock packages. Gitea holds
an immutable dependency bundle and matching source archives; the checked-in lock
is the consumer's trust anchor on hits and misses. A configured public bundle URL
selects Gitea; without it, the same exact public package URLs are used. Failure
under a selected source never silently changes source policy.

The producer uses signed Ubuntu/PGDG metadata and the checked-in, fingerprint-
verified PGDG key. Preserve unmodified packages, license notices and corresponding
sources. Compatible installed libraries remain subject to apt dependency
checks; downloads, removals and forced downgrades are prohibited during install.
PostgreSQL server/client revisions remain exact. This changes CI acquisition,
not application financial contracts, database state or release admission. See
[implementation and qualification](ci-dependencies.md).

## D399 · Reference Data has one menu, the sidebar's, and each setup screen is an entry of its own

2026-11-14. Decided by the owner. Amends D365 and D368. Presentation only: page
identifiers, `#reference…` addresses, permissions and every read and write are
unchanged, and the server still authorizes each operation.

The console's own menu, a second column that repeated the sidebar's areas, is
removed. The sidebar lists the areas. The entries of the area shown run across
the top of its pages, with the search of reference data beside them; an area of
one entry lists nothing to choose between. Curve builder still reads no reference
catalogue of its own: before an account's catalogue is read, a reader of
reference data is listed every table, and opening one reads the catalogue, which
says whether the account has it.

| Area | Entries |
| --- | --- |
| Curves | Curve definitions, Curve builder, Interest rates |
| Pricing | Contract pricing, Publications, Data sources |
| Exchanges & conventions | Futures, Exchanges, Clearing houses, Price conventions, Settlement rules |
| Calendars | Calendars, Calendar dates, Market clocks, Date schedules, Date rules, Power TOUs |
| Commodities & units | Commodities, Units, Unit conversions, Currencies, Measurement bases, Quantity definitions, Numeric input types |
| Locations & delivery | Locations, Location types, Delivery patterns, Delivery setup |
| Legal entities | Entities & counterparties |

Price setup's tabs are entries. Contract pricing and Publications remain two
views of the `configuration` page. Date rules sits in Calendars beside the Date
schedules it refers to, the two views of `schedules`; the page title names the view shown, and a page's first view
keeps its `nav-<page>` address. Moving between the two date views keeps the
edits of each, as their tabs did. Every other move asks about unsaved edits
through the existing leave guard.

Price indexes has no entry of its own. A publisher comes first, then its
publications, and each publication states the indexes it publishes. The page
opens with a grid of publishers, each with its count of publications and of the
indexes they publish; choosing one lists its publications, and a new
publication then starts under it. The list of publications names each one's
indexes, a publication's editor lists its own before those it could add, and
reference indexes that no saved publication publishes are listed on the same
page. The Price indexes
table keeps its address, its search results and its item pages, and marks
Publications in the menu. An index and its fixings exist whether or not a
publication carries it; an index's page lists the publications whose latest
version publishes it, with the publisher and the symbol used there, and each
opens that publication. A reference index is still created by the reference
catalogue; this page selects existing ones.

## D400 · A position's Side schedules show as their tab opens

Superseded by D482 for presentation: every Side shows in one grid.

2026-11-14. Decided by the owner. Amends the presentation of D352. The read
contract, its bounded pages, the certified context and authorization are
unchanged.

The shared inspector no longer sits behind a disclosure with a Side chooser and
a delivery-window chooser. Its tab has a tab for each Side, the first selected,
and one table that lists every delivery window in order under its own heading.
A window opens with its first 32 rows. The next window is read when the rows
before it are reached, and the rest of a long window when asked, 128 rows at a
time. A Side without windows reads on the same way to its last row. A newer
read of the same position opens on the Side last shown, and the tab a trader
chose comes back on the next position that has it.

A position whose instrument type has no registered Side schedule source, a
future or a futures option, has no Side schedules tab. The backend states it on
each Blotter row and on the position a trade window reads, as `sideSchedules`,
from the same registration that reads the schedules, so the two cannot differ;
a row that does not say is refused. See [side schedules](side-schedules.md).

## D402 · One holiday calendar per side in manual entry

Superseded by D403 for the calendar contract and authoring policy.

Swap and PPA booking exposes one holiday-calendar selection per side. The chosen
calendar supplies that side's calendar-consuming observation, quantity/delivery
and payment inputs across every period. Each side remains independent. Existing
all-days, all-hours and unadjusted rules retain their meaning; calendars are sent
only where those contracts consume them. No physical payment adjustment or
publisher convention is inferred.

This consolidates manual controls without changing the managed schedule
contracts. Exact references remain authoritative. A shared code at different
reference revisions is not the same calendar. Existing mixed or unavailable
calendar selections require explicit resolution before preview; no first period
or refreshed catalog chooses the replacement. Calendar changes invalidate
observation qualification, and copying period terms cannot override the side
choice. Owned PPA profiles are copied before their calendar is changed; linked
source-side schedules remain untouched. Historical mixed-calendar contracts stay
readable and retain their original behavior.

## D403 · Explicit schedule-purpose calendars and UTC payment days

Each Side requires one immutable, versioned calendar policy with concrete exact
bindings for its applicable delivery, authored observation/reset and payment
schedules. Different purposes may use different calendars; periods within one
purpose use the same captured definition. Inapplicable purposes are explicit.
An explicit “Use one calendar for all applicable schedules” action expands to
identical bindings. Published product bindings remain locked. Published fixing
events and linked quantity schedules retain their source ownership.

Calendar capture includes the published reference, coverage, weekend mask, dated
open/closed exceptions and definition digest. Missing references, coverage or
observations refuse execution. A published TOU owns its calendar, clock, weekly
hour mask and holiday convention. Peak closures respect that weekly mask;
reopening cannot add an excluded weekday. Off-peak complements peak on the same
all-hours grid, and all-hours includes holidays.

Standard payment terms may keep an internal UTC instant coordinate. Their UTC
date is the contractual payment date shown to users, without timezone conversion.
Under `utc_payment_day_v1`, cash is due on that date and overdue on a later UTC
date. Same-day unpaid cash remains nominally valued; a later qualified fixing
continues to carry projection and risk until available. Payment dates cannot
precede required delivery completion or fixing dates. Actual payment/publication
events and separately agreed correction due instants remain instants. Exchange
option expiry also remains an instant. Discount keys retain this distinction;
a same-day correction or option cannot inherit standard cash’s nominal shortcut.
A cross-commodity quantity factor does not transfer the source Side’s delivery
clock to the independent derived Side.

The hypothetical paid-at-due lifecycle policy discharges a standard dated
payment at the start of the following UTC date. This is an explicit valuation
boundary, never a contractual deadline or recorded payment. It preserves
same-day fixing, completion and unpaid value. The outstanding policy retains
unpaid cash across that boundary. Exact-instant margin, correction, option and
gas-carrying contracts keep their selected instant semantics. Native lifecycle
payment, netting and committed retry admission rechecks the original Side
calendar publication proofs independently of pricing-reference authority.

There is one supported execution contract, without separate old/new behavior.
Incompatible stored contracts require explicit review and replacement. An
upgrade must not rewrite existing trade terms, retained bytes, manifests,
invoices or completed-operation outcomes. Updating terms alone is insufficient
when the retained schedule/program no longer matches them; the reviewed exact
terms, relationships, identities and executable publication must agree.

Implemented for supported product families. Synthetic checks cover managed Side
policies, exact calendar capture and immutable native relationships, retained power generation,
published TOU terms, UTC-day valuation, financial/PPA booking and replay, crude
consideration/fee dates, daily gas with monthly settlement and billing, and LNG
cargo completion/payment. Independent calendar-source certification preserves
knowledge cutoffs and retained proofs without creating financial date contexts.
Published clock replay rejects ambiguous wire data; collection verifies exact
published operating-day boundaries and fingerprints. Distinct PPA memberships
may reference one canonical Side definition. Agent schemas expose required
bindings and forbid independent nested calendar choices.

The mandatory domain, native database, populated-upgrade, agent and browser
matrix covers supported swaps, scheduled power, PPAs, gas, crude and LNG,
including cash and fee Sides. Native admission independently checks retained
programs against authored dates, quantities, units, source bindings and canonical
identities. Browser checks include calendar locks, stale receipts, recovery and
date-only payment cells, filters, hover text and calculation evidence. Listed
futures/options keep their exchange-defined contracts and explicit instant timing.
Runner-contract checks and CI require every verification group.

This is synthetic implementation qualification. Activation of an existing database
requires its separately reviewed contract migration and application/schema release;
no stored trade or published source version is rewritten automatically.

## D401 · Shared lifecycle, ownership and economic horizon risk

Owner-directed, 2026-11-13. Adopt the [shared lifecycle delivery contract](lifecycle-delivery.md).
Product-owned pure rules compose existing Instrument/Side and native typed stores;
common operations own authorization, review, concurrency and idempotent commits.
Hypothetical transitions cannot be recorded as actual facts. Trading eligibility,
curve finality, trade obligations, projection assumptions and display preferences
remain separate explicit contracts.

The first release requires futures margin/final settlement, listed futures options,
financial swaps and physical gas; gas continues into independently valued holdings.
Qualify owned titled gas, distinct operator entitlements/debts and commodity loans
with return obligations. Include both shock-held and elapsed-linear price paths,
explicit payment/cash carrying choices and complete one-session economic risk.
This extends D387's event-crossing scope only as its new capabilities are qualified.

Agent versions separate allowed delegator roles from an explicit additional
operating role. The first settings consumer offers None or the gas lifecycle
operator, retaining the base reader. Publish activates that role and ends older
delegations when it changes. Actual delegator authority must independently cover
every requested gas permission; selecting an operating role does not grant the
user those permissions. Financial operations retain manual review and the same
authorized native business handlers. Retained reader-only saves keep their
original request and replay contract.

Whole-book gas projection scope captures every selected original read deadline
before base-authority work can wait. Exact source admission and its retained
commit callback recheck the same bound after all native checks return; successor
grants cannot renew it. Runtime and worker callers use this fixed boundary
without receiving the underlying permission-kernel functions.

Fixed loan fees remain contractual totals independent of principal quantity.
An explicit versioned amendment preserves original cash and adds the entire
prior-fee reversal at its old due time and the revised fee at its selected due
time. A zero fee explicitly has no due time. Bank payments remain independent;
removing a paid fee may leave a refund receivable but never records a refund.
Exact first outcomes and older-fact acknowledgements preserve the current head.
New effects require complete current source and policy admission, and the native
publication seal permits only the declared typed fee and cash memberships.

Rebuild incompatible demo configuration and synthetic business records. No legacy
financial conversion or fallback is required. Publication remains separately approved.
The delivery document records required contracts; tests and verification records
establish actual implemented capability.

Futures margin policies explicitly retain an official settlement curve separately
from their mark/execution curve. Actual settlement facts are resolved by the
instrument from captured native source observations, with exact series, source,
finality, quotation and knowledge checks. A same-price source correction still
restates its causal evidence. These managed contracts alone do not qualify native
margin persistence or automation.

The local native adoption increment separates policy configuration from exact
version adoption. Stable trade/binding ownership retains the origin holding's
effective time independently of execution basis time. Sealed occurrence sets and
retained pricing continuity prevent later configuration appends or unqualified
financial amendments. The trusted application owns commit admission and rechecks
each invocation's original authority deadline after waits; deferred database
checks are supplemental because SQL callers control constraint timing. Native
settlement/cash execution and user/agent workflows have separate qualification
gates, recorded in the delivery contract.

The local native journal now stores product-derived determination closures and
independent shared cash contributions. Accepted heads precede source-evidence
qualification; missing latest evidence cannot select older economic state. Cash
definitions are reusable currency/due economics, while ownership, quantity,
business effectiveness and recorded payment remain membership facts. Prior-fact
acknowledgement does not reinstate an older basis. Native journal qualification
is distinct from the complete-book, physical-delivery, worker and actual browser
consumers now recorded in the delivery contract.


D401’s scheduled execution choice retains one source-derived occurrence at one
recorded close, exact native trade/product and action-policy versions, and fresh
certified knowledge at execution. It invokes the same managed Lifecycle registry
for manual notice, review or automatic execution. Observed facts remain separate
user input. Native task-scoped authority, shared command and terminal result
seals complement transaction-owned original-deadline admission. The first
executable baseline is bounded one-off tasks; recurring calendar enrollment is
not implied. See [the qualified task contract](automation.md#source-derived-lifecycle-tasks)
for the actual checked cases and remaining qualification gates.


D401’s operator correction consumer selects the immutable
`replay_original_settlement_publication_prefix_v1` ordering law in its typed
command, with an explicit cash-adjustment due instant, or an explicit null due
for an all-return group. The cashout selection object is always required. Replay uses every
source-known settlement in original native publication order, including future
effective rows. Later financial revisions and incoming array order never reorder
that prefix. Saved fixing coordinates are retained; the exact final observation
correction head is selected explicitly. Revised cumulative rounded contributions
append only their signed differences, retaining original cash and bank facts.
Physical corrections retain exact receipt/use identities and selected revision
pairs. Surviving ordinary uses require explicit selection; zero withdrawal keeps
native identities, and allocation-policy-only states retain distinct accepted
heads. Native cashout/physical/ordinary/zero baselines and the separate physical
whole-book value/worker consumer are qualified. Native fault checks also qualify
exact current-read publication, complete origin enrollment, financial conflict
receipts and original authority after the last native proof. Original operator
commands acknowledge accepted financial snapshots without replacing their native
identity or first outcome. Original cash membership and gross effect remain
separate from acknowledged/current cash contributions. New native performances
use the accepted current prefix; original cash is validated against its sealed
birth prefix. Native continuation and actual correction forms/retries are
qualified. Complete-book physical, ordinary-use and zero correction checks retain
exact independent owners through ordinary PV, known-event projection, historical
and Monte Carlo revaluation, retained reports and actual workers. The combined
ordinary/zero scope opens at eight marked units and retains seven after its known
loss, with no phantom zero holding. See [the gas contract](gas-owned-holdings.md).

D401’s accepted-quantity continuation keeps source-known future operator cashouts
separate from uncommitted price expectations. A completely covered remaining claim
discharges its commodity quantity at the accepted settlement instants; exact native
cash memberships retain their gross amounts, due times and original bank history.
An explicit native null cash identity creates no cash owner. Cash uses its account’s
original captured source and only unpaid future-due endpoint cash requires residual
carrying. A later zero-quantity settlement does not extend a discharged mark’s life.
An uncovered expectation or independent future capital requires its own qualified
explicit contract.

Original title and loan commands also acknowledge accepted quantity revisions
without creating another holding or rewinding the financial head. Loan principal
is independent of outstanding repayment and later fixed-fee amendments: the
original command retains its original fee and cash terms. Exact operation retries
remain bound to their first actor and payload. A separately authorized actor may
acknowledge the same accepted business fact with a fresh operation. Every fresh
operation requires an existing certified source context for its stated business
date before global fact matching; exact first-receipt recovery remains earlier
than source reads. Native upgrade and acknowledgement checks qualify those
boundaries, including historical snapshots and an explicitly zero original fee.

## D404 · Correlated asynchronous workbench read responses

Admit explicit named reads over HTTP and deliver their terminal results over one
owned SSE channel. The main application consumes this path for curve evaluation
and history, trade inspection, scenario Risk and statistical Risk reads. Keep a
finite operation allowlist and share managed operations and response projections
with ordinary HTTP. New transport must not become an arbitrary endpoint proxy.

Capture immutable selections under the session gate and evaluate independent
reads outside it. Recheck the selected account/context and current source,
permission and sign-in authority before disclosure. Hosted background work uses
an explicitly captured sign-in digest with fresh server-side validation, never
an expired request context or a cached authorization decision.

Detached workers receive only explicit immutable selection, identity and
cancellation inputs; they do not inherit the submitting HTTP context or ambient
request execution state. Delegated assistant invocations continue through their
classified ordinary operations. The page response transport refuses them before
session resolution, so detachment cannot discard delegated authority guards.

Bound active work, queued requests, identities, serialized responses and channel
lifetimes. The opening receipt advertises the admission window after reserving
the configured submission deadline, the read budget and both serial publication
budgets. At that boundary the browser drains submitted reads before opening
another channel for unsent queued work.
Identical request-ID retries cannot execute twice; conflicting reuse
is refused. Cancellation invalidates the consumer immediately while transport
capacity is released only after server termination or an exact non-admission
receipt. A cancellation that precedes admission atomically reserves its request
ID against all later submissions on that channel; admitted requests and these
reserved IDs share the 128-identity bound. This receipt never substitutes for
termination of an admitted worker. Disconnect rejects pending
reads and explicit retry establishes a fresh channel. No implicit replay or
new durable-outcome guarantee is introduced.

Each screen owns read progress independently so navigation and unrelated reads
remain usable. Preserve existing financial write identities, retained Risk job
admission/reconciliation and progressive row streams. This decision does not
expand numerical qualification or authorize merging or deployment; qualification
and the pull request record the implemented operations and remaining limits.


## D405 · Explicit CI consumers and shared verification groups

Pull requests select the union of declared changed-path consumers. Repository
checks always run. Documentation and isolated test edits may select narrower
groups; managed runtime, SQL, dependencies, workflow, shared helpers and unknown
paths require broad verification. Missing/empty comparisons and unrelated
checkouts require the complete gate. Compare the PR common ancestor with its
tested merge result, include both sides of renames, and retain complete Git
history without a changed-file API limit.

Separate repository, frontend, managed and database behavior checks from the
integration groups. Run shared suites once across the matrix.
Each integration checkout retains locked builds of the API checks, MarketData
checks and worker, plus frontend assets and owned disposable resources. Preserve
all existing native/browser consumers and the pinned dependency acquisition
contract. Caches never count as test evidence.

The stable required check rejects failed, cancelled and skipped selection/jobs.
Every master push and manual dispatch requires the full gate. Publication requires
that complete plan for the same master push plus existing enablement/environment
controls. The pull operator requires an exact latest-head release; documentation
pushes retain that path so they cannot strand earlier runtime changes. See
[CI impact selection](ci-impact.md) for the executable boundaries and remaining
qualification. No application, schema or financial contract changes are included.

The 2026-11-17 amendment splits the gas queue into `gas-native`, `gas-browser`
and `gas` preview jobs after its complete sequential workload reached the
90-minute job limit. Each retains its own locked preparation and disposable
resources. The full gate keeps every existing command in order, and its matrix
requires every behavior command exactly once. The job limit and stable aggregate
failure rules remain unchanged; hosted qualification covers the new partitioning.

The 2026-12-02 amendment, owner-directed, changes the pull-request comparison
and supersedes "Compare the PR common ancestor with its tested merge result"
above. The comparison runs from the first parent of the tested merge result to
that result, which is exactly what the pull request changes in it. A pull request
that is behind its target no longer selects the groups of target changes it did
not make: a documentation change behind a runtime change selected every group.
The event's reported base is not the comparison point, because it stays at the
common ancestor once the target moves on. Those target changes remain subject to
their own pull request's selection and to the full gate of their master push.
A checkout that is not the two-parent merge of the reported head onto a target
containing the reported base selects everything, as does a pull request to any
branch other than the default one, since a change of target runs no CI. The
settlement reference model under `specs/settlement/` now selects the PPA group,
whose previews import it. Master pushes, manual runs, publication and the stable
required check are unchanged.

Rejected in this amendment. Comparing with the event's reported base: it equals
the common ancestor for a pull request that is behind, so it changed nothing, and
where it differs from the merge's first parent it can hide a change the merge
makes. Narrowing a documentation-only master push: the pull operator admits only
the current head's release, so a head without one would strand the runtime
change before it. That needs its own decision on publishing a
documentation-only head from an earlier complete gate.

This amendment is superseded in part by the 2026-12-03 amendment below, which is
that decision. Its "full gate of their master push" now excepts a verified
documentation push.

The 2026-12-03 amendment, owner-directed, supersedes for one case "Every master
push and manual dispatch requires the full gate", "Publication requires that
complete plan for the same master push" and "documentation pushes retain that
path so they cannot strand earlier runtime changes" above. A master push runs
only the repository group, and is still published, when every change since the
last verified master push is release-neutral: a named root Markdown document,
Markdown under `docs/`, `site/` or a root Python test. Those paths are stated
apart from the pull-request consumer map, so a path later mapped to the
repository checks is not thereby exempt. The last verified push is the first
commit, among the workflow's most recent successful pushes to the default
branch as listed, that is in the pushed history and is not the head. Its gate
stands for the unchanged runtime inputs. By induction every published head
either completed the full gate itself or differs in documentation only from a
head that did, and D135's admission of the current head's successful
exact-source run is unchanged. Manual dispatches and every other master push
keep the full gate.

The comparison starts at that verified commit, not at the push's `before`, so a
runtime push whose run was cancelled or failed is still compared and the next
push runs everything. This is what keeps a documentation push from stranding an
earlier runtime change, the reason the original rule gave. No verified ancestor,
no token, a refused, cut-short or unreadable answer, a submodule pointer, an
empty comparison, another branch or another checkout selects everything, and
none of them fails the job. The impact job gains `actions: read` on every event
to list the workflow's earlier runs; only a master push is given the token, the
request follows no redirect, and nothing is written.

Rejected in this amendment. Comparing a push with its own `before`: a cancelled
runtime push followed by a documentation push would then publish runtime inputs
no gate completed. Skipping publication for a documentation push: the pull
operator admits only the current head's release. Narrowing a master push that
has any consumer besides the repository group: only an unchanged runtime lets an
earlier gate stand for a later head. Trusting a published release as the
verified commit: publication can be disabled, and the run is the evidence.

## D406 · Bookable Park and Loan with independent native owners

**Status:** implemented with disposable local qualification; aggregate CI and release qualification remain open.

**Requirement.** Book explicit Park and Loan agreements under Physical Gas from
both commercial perspectives, retain independent instrument components and
ownership, and perform principal and cash through the shared lifecycle boundary.

**Decision.** Install the bounded `physical_gas_park_loan_v1` title-transfer
profile. It uses one exact point, quantity basis and nominal mark, one full
advance within its declared window, equal partial returns and an independent
fixed fee. Before advance, ordinary opposite gas components and separate timed
cash belong to the service. Accepted advance moves their economic ownership once
to native stock and return liability, or identified stock dispatch and return
claim, with independent signed fee cash. Fixed fees are not scaled by principal.
The shared ticket, retained views, Lifecycle forms and generic portfolio
repricing consume the same explicit contracts.

**Boundaries.** No automatic title from booking or a deadline, no implicit
repayment, no zero value for unsupported behavior and no duplication between the
source service and independent owners. Unsupported source reconciliation and
service economic-horizon continuation refuse. Knowledge-only admission must also
catch a future-effective agreement already known at opening. Generated close
activation, broader Park and Loan terms and other gas services need their own
qualified consumers. See [Park and Loan contracts](gas-park-loan.md).

## D412 — Operating-facility versions and supplied-plan previews

Presentation refinement, 2026-11-29: Operating facilities lists all authorized
known versions in a searchable, sortable table with column filters and 25-row
pages. Opening a row requests that exact version. A selected facility shows a
physical relationship schematic, saved operating limits and the inputs needed
for a supplied plan. These are retained parameters, not live availability,
measured state or optimized dispatch. No new calculations or persistence are
introduced. Unsaved edits require an explicit discard before changing facility;
unconfirmed requests remain recoverable under their original identity.

Status: decided 2026-11-16. The supplied-plan capability was checked in an
isolated worktree on the current master base. The continuation adds saved trading,
shared-scenario hedge reporting, standalone REC forwards and durable manual REC
inventory with the bounded contracts below. Local verification is recorded in
the [trading contract](structured-power-trading.md); release qualification and
activation remain separate.

- Physical operating setup extends the existing exact reference location. It
  stores no duplicate name, location type or coordinates, and no planned field
  without a current feasibility/pricing consumer. Unsupported fields appear
  disabled as **Coming soon**. Thermal/battery require exact MW/MWh references;
  solar consumes MWh and stage, with no unused MW relationship. Fuel identity is
  the exact selected thermal fuel specification.
- Static limits, consumption performance and supported physical policies belong
  to the operating version. Thermal fuel guarantees, solar entitlement,
  economic perspective, complete-right unit, state, dispatch, payment rules and
  fees belong to explicit calculation/right inputs. Facility setup never creates
  a legal trade, measured actual or external operating instruction.
- Independent `FixedSide`/`FloatingSide` schedules consume typed quantity outputs
  from one consistent feasible plan and expose gross payment rows.
  `OperatingRightInstrument` sums their signed contributions for one complete
  specified right. The current preview is supplied-plan, right-holder,
  remaining-operating value and explicitly undiscounted; it neither optimizes the
  plan nor values unexercised flexibility.
- Operating versions append with effective windows and commit-certified
  knowledge. Expected heads fence conflicting changes; request retries return
  their first outcome and repeated business facts return their original version
  without another publication (D238). Historical reads retain exact selected
  versions and current authority. A known future-effective version is readable
  before delivery; each priced interval must fit its saved window. Current
  control state governs authoring and command recovery.
- The pure REC kernel remains the immutable state-transition evaluator. The
  authorized durable consumer records supplied issuance/incoming-transfer evidence,
  exact lot/range ownership, allocation, release, transfer and retirement under
  certified knowledge with current authority. It does not submit an external
  registry action, manufacture inventory from forecasts, choose lots automatically
  or provide inventory costing. Exact registry/program/class and purpose references
  are added only for those current operations.
- Saved operating contracts pin the facility version and supplied plan, hold one
  complete exclusive right, and retain independent membership-owned programs.
  Native UTC-only future admission refuses overlapping rights and started
  delivery. Ordinary Blotter, Side inspection and portfolio PV read those same
  identities. Fixed native prices and explicitly selected covering flat
  contracts are supported; no mark implies an undeclared dependency.
- The price hedge report reprices explicit operating and financial holdings under
  one certified context and immutable base/up/down scenarios. Listed futures
  options and heat-rate calls retain their native position bindings when selected
  as hedges. A listed option includes its premium binding and uses the portfolio’s
  minimum shock for delta and gamma. Base measures stay separate, and the report combines only
  like-currency price changes and derivatives. Empty
  factors, excluded selected holdings and incomplete results refuse. Financial
  hedges create no physical flow or certificate and imply no hedge-accounting
  qualification.
- Standalone REC forwards retain separate physical and consideration schedules
  for an exact product/vintage and one future UTC day. Explicit fixed/flat prices,
  opposite directions, whole certificate counts and undiscounted payment rules
  are required. Booking creates a native delivery capacity, never inventory.
  Manual allocations and outgoing transfer evidence consume that capacity;
  purchase fulfillment and cash settlement are separate future consumers.
- Scheduling contains facility/trade/hedge and inventory/REC-forward forms; New
  Trade reuses the REC editor. Every write retains its exact request for
  first-outcome recovery; retained views are read-only. Planned physical
  parameters have disabled Coming soon controls and no inert persisted columns.
- Intrinsic/stochastic dispatch optimization, external registry connectivity,
  hybrid/shared-resource pooling and broader optional structures remain later
  scope. No proposed interface or plan establishes implementation. See the
  [structured power contract](structured-power-products.md).

## D407 — Requested assistant context and installation-owned prompts

Assistant admission retains selection identity and configured prompt versions only.
It does not read the page, serialize a market frame or capture financial knowledge.
A financial tool request acquires the selected context once, with original actor,
session, deadline and worker-generation fencing. Current knowledge is certified at
that first financial request; retained knowledge stays at its explicitly selected
certificate. Exact-operation discovery can acquire the certificate necessary to
construct the financial request. Broad discovery and presentation remain independent
of financial inputs. Current-only execution does not imply context-free execution.

Exact recorded-close relationships replace repeated source-matrix copies for this
consumer, preserving historical frame aliases separately. Existing retained frames,
results and completed operation retries remain readable. No booked input or selected
close is substituted, and no production database is rewritten by this change.

Application, agent, page and tool guidance are installation-owned immutable settings.
Missing optional guidance adds nothing; absence is pinned as well as configured
versions. No production instructions or prompt defaults ship in public source or
migrations. Provider connectivity tests also use configured text and retain its exact
versions. Only explicitly synthetic test configuration belongs in verification fixtures.
Formal tool schemas, business constraints, authorization and separate human approval
remain enforced in code and cannot be overridden by any prompt.

A selected Park and Loan trade admits questions under the Blotter prompt. Its
unqualified trade read returns `page_not_supported` without financial acquisition;
it cannot dispatch the swap reader. The UI identifies that read limitation.

Publication and deployment remain separate from local implementation and qualification.

## D408 · A fitted surface stores its series' value and sensitivities, and Options reads them

2026-11-15. Decided by the owner, who left the choice of approach to the builder.
Takes strategies' prerequisites, option sensitivities and their graphics from the
items D288 left open. Option valuation, Risk reports, trading P&L and every
value they state are unchanged.

- **One route.** A listed series' delta, gamma, vega and one-day theta are
  differences of its ordinary instrument PV under the shared price, volatility
  and clock layers, through the common finite-difference sampler
  ([valuation layers](valuation-context-layers.md)). Each series is a
  one-contract holding of its own instrument. No pricer, discount formula or
  derivative algorithm is added, and none is approximated for display.
- **Selection.** Policy `option_sensitivities_layers_v1` is stated in full by
  the fit that uses it: the price bump and the agreement its estimates must
  reach, as a trading P&L report selects them (D394), and a volatility bump of
  0.01. Delta and gamma come from the underlying future's price axis, vega from
  the series' declared volatility input, held under the price and clock samples
  (`option_implied_volatility_held_v1`), and theta from one calendar day of
  model decay (D398) with the shared discount roll.
- **Clock.** A fit at a recorded close counts its day on that close
  convention's calendar clock and names none. A fit at a working snapshot names
  one of the offered clocks. Either is refused otherwise with
  `option_sensitivity_policy`. Admission pins the clock with the fit's other
  inputs; where a convention's clock cannot be read no day is selected and
  theta is missing.
- **Missing is missing.** A series valued at intrinsic has its settlement as
  its value and no sensitivities (`option_at_intrinsic`). An estimate whose
  half, whole and double bumps do not agree is `sensitivity_unstable`. A sample
  the valuation refuses leaves its measures missing with the refusing code, and
  a day that reaches expiry leaves theta missing. Nothing is clamped or zero.
- **Stored with the surface.** The fit job computes the analytics and the
  surface states them per series with the selection, whether each series is in
  the money, each expiry's at-the-money strike and days to expiry. The stated
  selection is part of what a refit is compared with: other content under the
  same inputs and selection stays `vol_surface_nondeterministic`, and another
  selection is a new revision. Surfaces stored before migration 0341 state no
  selection and are removed for refitting.
- **Options.** A Trading page for readers of market data and trades draws a
  product's chain from its stored surface and lists booked option positions
  with those figures scaled by multiplier and signed open lots in the backend.
  It prices nothing. Sensitivities are added within one underlying future only,
  and value and theta per currency; a sum with a missing member is missing, and
  thetas that run to different days are not one sum. A product with no surface
  at the close shows that and where it is calibrated.
- **Not Risk.** These are the option model's own sensitivities at the stated
  selection. They enter no Risk, VaR or P&L report, and the page says so.
- **Still open.** The strategy viewer and its analysis read; spread, storage,
  tolling and transport models; strategies across expiries, which need a
  declared relationship between futures months; futures legs; valuing options
  from the fitted smile; volatility in Risk; rho; scheduled fitting; assistant
  reading of the page.

## D414 · Physical storage assets and independently tracked activity

**Status:** implemented operating profile with local managed, native, upgrade and
browser qualification. Integration and release checks remain separate gates.

**Requirement.** Define the physical facility's operating parameters and track
its pipeline-linked physical activity independently from commercial contracts.

**Decision.** Keep exact versioned asset/port/rule relationships separate from
commercial entitlement, title and charges. A dated opening physical fact and an
explicit complete activity window supply total inventory. The first storage
profile uses absolute step ratchets and native quantity per elapsed hour; shared
gross flows consume physical limits together. Actual evidence retains breaches,
while prospective admission requires independent native witness validation.
Missing opening or complete coverage is unassessed. Reuse existing quantity
allocation sources and own-trade projections through exact links; do not create
a parallel financial ledger or infer a movement from title transfer.

**Boundaries.** This is a physical operations consumer. Full Storage/Transport
agreements, other ratchet laws, loss/conversion rules and complete optionality
valuation require their own qualified contracts. See
[storage facility operations](storage-facility-operations.md).

## D409 · A strategy of option legs on one expiry is analysed by a read, and Options draws it

2026-11-16. Scope decided by the owner on 15 November 2026: legs on one option
expiry and one underlying future; no futures legs, saved strategies or booking
a strategy in one action. Takes the strategy viewer and its analysis read from
the items D408 left open. Option valuation, the stored surface, Risk reports,
trading P&L and every value they state are unchanged.

- **One expiry.** Every leg of a strategy is a listed series of one product
  that expires at one instant on one underlying future, each series on one
  leg, in whole lots bought or sold. Anything else is refused
  (`strategy_legs`, `strategy_expiry`, `strategy_underlying`). A relationship
  between two futures months is never inferred, so one price axis never
  carries two.
- **At expiry.** Rule `option_expiry_exercise_value_v1`, named by the request:
  an option in the money at expiry is exercised or assigned and is worth its
  intrinsic value, any other nothing. It is not a tree price, since the model
  refuses a valuation at or after expiry, and it records no lifecycle event.
  The payoff is each leg's exercise value less its entry price, times its
  multiplier and signed lots, stated over futures prices from zero upward. It
  is piecewise linear with a corner at each strike, so the net premium, the
  largest profit and the largest loss with whether each is bounded, and the
  breakevens are solved exactly in rational arithmetic and reported once,
  half-even at 18 places (`exact_rational_half_even_18_v1`). A breakeven is one
  price, a range where the payoff is zero, or every price from one upward. The
  curve is exact at each requested price and at each strike between them.
- **Before expiry.** One curve per requested instant, from the valuation
  instant to before the legs' instruction cutoff while one is ahead, or else
  their expiry, which is as far as the option model values a series; a later
  instant is refused (`strategy_curve_instant`). At each price, ordinary instrument PV of the legs
  under a scenario that moves the underlying future to that price, the
  calculation clock to the instant (`frozen_absolute_inputs_forward_clock_v1`)
  and every leg's held volatility by the stated shift, less the premium paid
  ([valuation layers](valuation-context-layers.md)). The legs are one-contract
  holdings of their series, as a fit values them, scaled by signed lots
  outside the PV. No pricer or payoff approximation is added.
- **Legs that do not solve.** Legs are calibrated by the calibration valuation
  uses, under the stated valuation policy. A leg valued at intrinsic, or one
  that did not calibrate, is said on its row, and the strategy then has no
  dated curve (`option_at_intrinsic`, `strategy_leg_uncalibrated`): none is
  drawn from the legs that did solve. A sample the valuation refuses, such as
  a shifted volatility it cannot price, refuses the dated curves with its
  code. The payoff at expiry needs no volatility and is still returned. Only
  those refuse the curves; anything else wrong with what was asked fails the
  read.
- **Value and sensitivities.** The strategy's value, delta, gamma, vega and
  theta are its legs' figures under the request's
  `option_sensitivities_layers_v1` selection, each times its multiplier and
  signed lots, added. The legs share one underlying future, so the sums are
  sums on one axis; a sum with a missing member is missing. A recorded close
  counts its day on its convention's clock and a working snapshot names one,
  as a fit does.
- **Stated in full.** `POST /api/options/strategy/analyze` names the context,
  product, expiry, legs with entry prices, the price range as bounds and a
  point count, the instants, the volatility shift in points, the valuation
  policy, the sensitivity selection and the expiry rule, and echoes them with
  the layer conventions it ran under and the work done. Price points are
  evenly spaced exact decimals; a range that does not divide that way is
  refused, never moved (`strategy_price_range`).
- **Bounded.** At most 4 legs, 41 price points and 3 dated curves; a request
  beyond one is refused `strategy_limit`, not cut down. A leg is at most
  100,000 lots (`strategy_leg_lots`) and the volatility shift at most 100
  points (`strategy_volatility_shift`). The limits come from the measurement in
  [verification](verification.md#option-strategy-viewer-d409): one tree price
  is tens of milliseconds, and an analysis at every limit is about 500 of them
  for its curves (492 scenario prices and one base price per leg for each
  set). The curves are valued in up to four sets side by side, each over a
  market of its own, as a fit's expiries are.
- **Asynchronous.** The analysis is admitted on the asynchronous read channel
  as `options.strategy.analyze.v1` (D404), which the page uses; the ordinary
  endpoint keeps the ordinary request limit.
- **Templates and offers.** `POST /api/options/strategy/setup` reads the
  product's stored surface and offers, for one expiry: the call spread, put
  spread, straddle, strangle, iron condor, butterfly and risk reversal, each
  with its legs or the code of why it has none
  (`listed_strike_offsets_from_at_the_money_v1`: strikes are counted in the
  strikes the expiry lists, from the at-the-money strike the surface states,
  and a strike or series that is not listed refuses the template rather than
  taking a nearer one); a price range six listed strikes either side of the
  money at 21 points; the valuation instant and the same local time on each
  later calendar date before the instant curves stop at, with whether that
  list is complete; and the policies an analysis names. Days
  are counted on the close convention's clock, or at a working snapshot on the
  clock the surface's own fit named, so a strategy's day is its chain's. An
  offer is for sending back: an analysis accepts what it is given, offered or
  not.
- **Options.** The Strategy view takes legs from a template or from the
  chain's selected series at the settlement shown, lets the person change
  side, lots and entry price, and draws the stated payoff: a solid expiry line
  filled in the gain tone above zero and the loss tone below, dashed dated
  curves told apart by dash as well as colour, and marks at the settled
  futures price and each breakeven. The page computes nothing. A strategy's
  legs are kept per product and expiry until the context changes. An analysis
  a newer choice replaces is cancelled.
- **Reads only.** Both reads are for readers of trades and market data. They
  book nothing and store nothing, and no agent tool calls them.
- **Still open.** Strategies across expiries, which need a declared
  relationship between futures months; futures legs; saved strategies; booking
  a strategy in one action; spread, storage, tolling and transport models;
  valuing options from the fitted smile; volatility in Risk; rho; scheduled
  fitting; assistant reading of the page.

## D410 · Explicit balance-time fees and cumulative independent cash

**Status:** implemented bounded profile with disposable local qualification;
the exact combined artifact and release remain separately gated.

**Requirement.** Charge accepted outstanding Park and Loan principal over time,
preserving principal, service value, fee determinations and bank payments as
independent facts.

**Decision.** Install `physical_gas_park_loan_balance_time_v1` alongside the
fixed-fee title-transfer profile. Retain an absolute currency/native-quantity rate,
elapsed-hour basis, accepted advance start, contractual cutoff, overdue treatment,
cash due instant, remaining-return plan and cumulative rounding law. Integrate
accepted partial returns exactly, round cumulative payment totals once and append
only their signed differences. Each nonzero contribution has an independent cash
owner; a zero delta records a checkpoint without cash. Explicit restatement after
a newly accepted backdated return may create a refund without rewriting paid
cash. Remaining service value subtracts all determined contributions, including
paid ones; native outstanding cash includes only unpaid amounts.

The shared ticket renders the explicitly selected profile's fields under an exact
description-selector attestation. It does not submit inactive economic fields.
Native persistence independently validates rational math, event membership, exact
previous heads, operation receipts, current authority and original deadlines.

**Boundaries.** An expired unaccepted advance plan is unavailable and cannot
become zero or an invented actual advance. The cutoff never discharges principal.
Quantity scaling, source-correction continuity and complete economic horizon
projection remain unqualified. The economic fence includes source-known future,
zero-rate, rounded-zero and cash-only states. See the [fee contract and actual
qualification](gas-park-loan-balance-fee.md).

## D411 · Retained-title parking with independent reservations and fee cash

**Status:** bounded implementation with disposable local qualification; aggregate
CI, release and production activation remain separate gates.

**Requirement.** Represent parking that retains customer title, with auditable
observations, explicit performance and surviving independent cash, rather than
creating a title-transfer claim or an artificial provider commodity position.

**Decision.** Install `physical_gas_park_custody_v1` as an explicit profile of
the shared Park and Loan authoring family. Capture one exact point, native
quantity basis, currency, acceptance window and return due. Customer acceptance
reserves identified owned lots; provider acceptance records foreign custody with
an explicitly absent owned account. Partial return releases an original native
reservation and creates its exact same-lot remainder atomically. Final return
requires release authority without requiring authority to create a nonexistent
remainder. No custody transition changes owned quantity or physical activity.

Record supported raw observations independently of financial application. Exact
manual/review action policies, observation revisions and accepted return order
are explicit. Changed pinned evidence requires reconciliation without rewriting
accepted title or cash. Original request recovery precedes fresh-source lookup;
a fresh acknowledgement of a sealed fact beyond the selected view reports no
new effect and does not promote that view's business or knowledge cutoff.

Recognize the independently directed fixed fee at acceptance as an ordinary
`TimedCashPayment` membership. Recorded bank payments use the existing cash
operation and its `AmendTrade` authority, with read-only actor-bound receipt
recovery. The completed custody workbench remains available for independent
unpaid cash and raw observation history. Contractual instants display in the
user's zone; exact wire instants retain native microsecond precision.

**Boundaries.** The installed contract prohibits use and sale of custody and
does not implement loss application, cross-point conversion, source correction
adapters, quantity scaling or automatic performance. An expired unaccepted plan
is unavailable even with a zero fee. Current-clock price qualification does not
qualify generated closes, cross-clock P&L or complete economic horizon risk;
source-known zero, future-effective, completed and cash-only states require
the same explicit continuation fence. See the [contract](gas-park-custody.md).

## D415 · Explicit gross transport capacity across shared paths

**Status:** locally qualified capacity operating consumer; financial Transport
booking and deployment qualification remain open.

**Requirement.** Validate shared commercial entitlement, eligible points and
routes throughout explicit operating intervals, independently of physical
evidence, title, custody and cash.

**Decision.** The first capacity law uses complete versioned dated rate limits,
gross receipt quantity for agreement/receipt/route claims and gross delivery
quantity for delivery-point claims. Each explicit stage interval has a uniform
rate per actual elapsed hour. Evaluate every rate and limit boundary exactly;
alternate paths cannot multiply their parent capacity. Report actual breaches,
while a prospective replacement requires feasibility. A separately selected
empty release can remove only its own claims while retaining other breaches.
Missing coverage refuses rather than selecting a financial or operational fallback.

The current consumer is a manually declared entitlement with exact book, party,
reference and direct-path relationships. Independent chosen plans share every
parent/point/path limit. Revising limits retains earlier claims and exposes
breaches; replacing one plan releases only that plan's earlier claims. Complete
source generations, immutable typed facts and exact retry receipts govern
admission. Any latest-known future-effective head freezes new changes at the
earlier business context. Earlier facts can be acknowledged without reinstating
their heads. See the [operating contract](gas-transport-capacity-operations.md)
and [wire boundary](gas-transport-capacity-api.md).

**Boundaries.** This component does not establish route conservation, fuel,
loss, transit, asset linepack, financial booking or any valuation. Those
consumers require their own explicit qualified policies and complete current
authority. See [Transport implementation status](gas-transport.md).

## D413 · Retained routes over exclusive exact capacity-plan sources

**Status:** locally qualified operating consumer; integrated release remains open.

**Requirement.** Compose a complete chosen route from exact admitted capacity
claims, conserve its declared fuel/loss/timing and split/merge quantities, and
prevent source corrections from duplicating logical route membership.

**Decision.** Use immutable exact graph/law definitions and append route-plan or
own-membership-release facts. Each selected complete capacity-plan stream is
exclusively linked through its first and current exact headers; every current
claim is mapped once. Source changes make current assessment unavailable until
explicit re-adoption. New assertions retain complete capacity version/generation
as source value. Numerical policy, source authority, original deadlines and D238
apply at managed and native boundaries.

**Boundaries.** The first profile has exact same-pipeline-point handoffs, one
uniform claim per segment, no node storage and no inferred interconnects. It does
not establish physical performance, title, cash, financial Transport value or
broader assignment rights. See the [route contract](gas-transport-routes.md).

## D416 · Direct Transport rights values with independent fixed-fee cash

**Status:** bounded implementation with local native, managed and actual browser
qualification. D418 qualifies first-value market publication and D417 records
combined Side qualification. Complete CI and integrated release remain gates.

**Requirement.** Book and value a complete Transport service-rights package using
an explicitly selected direct market value, without inferring gas exposure or
conflating operating plans, physical performance, title and cash.

**Decision.** Install `physical_gas_transport_direct_rights_v1` over one exact
commercial entitlement/version. Require the company-signed current PV of the
whole remaining rights package, excluding independent fees and owned gas. Pin
the selected direct outright valuation definition, exact package/currency
references, explicit price/fee/expiry laws and company perspective. Perspective
supplies neither mark sign nor payment direction. Missing marks remain unpriced;
zero is an explicit observation. Publish market data through its ordinary
authorized operation, then adopt the exact observation for one financial state
and valuation instant. Do not copy monetary values into an editable ledger.

An explicit capacity-version adoption changes financial state and requires a
new mark application. Operating plan changes do not amend financial rights.
Valuation identity follows the accepted state while the retained agreement and
binding preserve their native identities. Shared holding admission accepts
exactly positive one complete package; quantity scaling and duplicate whole
positions refuse. The ordinary black-box PV and immutable factor-scenario
contracts retain their dependency semantics.

The first fee is an independently directed, unconditional one-off obligation at
booking. Nonzero fees own an ordinary `TimedCashPayment`; explicit zero has no
cash owner. Existing recorded payments preserve complete correction histories
and the selected same-sign capacity. The rights mark is already PV and receives
no second discount factor. Exact manual/review lifecycle policy closes the
rights at the fixed contractual end. Closed rights have known zero value;
independent unpaid cash survives.

**Boundaries.** One exclusive financial owner per entitlement is supported.
Automatic service valuation, assignment, partition, source/fee/party amendment,
residual rights and complete economic horizon continuation require separately
qualified contracts. Current-clock price risk does not establish cross-clock
P&L or generated-close support. Exact source-visible absence within the selected
books/trades retains every source, day, history, worker-scope and original-authority
fence without imposing this product's current-clock pricing law on unrelated
positions. A visible agreement, including closed rights with independent cash,
remains subject to that law. Guarded migration 0357 preserves the published 0354
predecessor and the independent source-known future-birth horizon scan.
Exact operating and valuation reference versions remain independent; equal
currency labels do not authorize netting. See the
[financial contract and qualification gates](gas-transport-financial.md).


## D417 · Explicit Sides for every non-exchange Instrument

**Status:** combined managed, native, populated-upgrade, retained-worker and
actual-browser local qualification completed on 2026-11-16. The complete CI
matrix is required before merge; production activation remains separate.

**Requirement.** Every Instrument has one or more independent reusable Sides,
except exchange-traded futures and futures options. The user must be able to
see the Sides in booking, review and saved-trade details. This replaces the
previous allowance for arbitrary side-less leaf pricing models.

**Decision.** Sides own contractual parameters, declared inputs, schedules and
valuation behavior. Instrument owns exact memberships, coefficients, ordering
and permitted connections; risk continues to call ordinary black-box Instrument
PV under immutable shared scenarios. A single cash payment, gas holding or
service-right value has a genuine Side. A payment schedule is not fabricated for
a holding or an already-discounted rights mark. A Side never calls its owning
Instrument's PV, and no unused discount provider is introduced to satisfy the
interface.

Retained Side programs are evaluated as booked, with exact Side/member IDs and
program digests; loading does not regenerate schedules. Paid amounts, lifecycle
state and observed performance belong to the exact trade binding or independent
native owner, not a mutable reusable Side. Existing title, entitlement, activity
and cash identities and supported financial policies remain distinct. Adding
Sides does not grant quantity scaling, settlement, new pricing or lifecycle
capabilities. Economic definition versions explicitly distinguish any changed
canonical composition; existing inputs are never silently reinterpreted.

The managed/backend contract supplies actual Side memberships and their roles,
directions, units and contractual terms to UI consumers. Booking and review use
the same supported composition as saved details and inspection. Independent fee
cash Instruments show their own cash Sides; they do not become hidden members of
the service-rights Instrument. UI grouping cannot invent additional economics,
mark signs or ownership. Futures and futures options retain their exchange
contract presentation.

The explicit operating assembly contract is `operating_side_composition_v2`.
It selects one to eight ordered independent delivery/payment Sides with stable
keys, names, quantity sources, explicit coefficients `1`/`-1`, prices and each
applicable payment rule. At least one Side consumes the selected operating plan.
Repeated quantity sources remain independent obligations. A whole-horizon
literal payment is consumed once in the first native interval under its own
payment rule; it does not imply a periodic fee. The admission bound matches
the existing native eight-slot composition contract. Missing financial choices
refuse. Native saved admission verifies the original composition, sealed programs,
relationships, authority and certified history, retaining full-right facility
exclusion across old/new profiles and versions. Existing legacy JSON, identities
and first-outcome receipts remain unchanged. This does not add optimization,
shared-resource pooling, started-delivery valuation or cash settlement.

**Qualification.** The production inventory covers 27 concrete Instrument types
and the two exact exceptions. Independent delegation, retained identities and
occurrence state, native financial/lifecycle consumers, shared price risk and
actual entry/review/detail/inspection flows pass bounded local checks. The
combined scoped-presence SQL/application checkpoint passes 151 physical/operating/REC
browser assertions and exact retained-worker controls. Subsequent native
physical-obligation reconstruction retains exact native IDs, economic, pricing
and schedule definitions and ordered Side identities, with separate focused, native
and retained-worker qualification. Earlier browser, service and standard
checkpoints retain separate artifact identities. See [the verified results](verification.md#instrument-and-side-alignment-qualification-d417).
A class hierarchy or UI label alone does not establish capability; the complete
CI matrix must pass before merge.

## D418 · Ordinary point publication before financial adoption

**Status:** bounded implementation qualified on the combined facility, certificate
and financial Transport baseline. D417 records combined Side qualification;
complete CI and release remain separate gates.

**Requirement.** A market editor can record the first real signed service-right
market value, or another supported direct outright point, without needing a
priced portfolio or trade permissions. Trade adoption remains separate.

**Decision.** Reuse final TraderMark observations and certified knowledge rather
than introducing a money ledger. Require exact sealed source/reference and point
relationships, explicit publication policy, supported signed exact value, evidence
and predecessor selection. Native source admission, actor-bound command receipts,
original authority/deadline checks and deferred counterpart seals remain the
business boundary. Generic fact authoring does not impose a financial consumer's
expiry, multiplier or quantity eligibility law.

A prospective successor identity is control data. An explicit genuine predecessor
with the same value is acknowledged without reserving that identity, publishing
another fact or moving a current head backwards. Actual observations alone reserve
revision identities. Exact retries return the first outcome; imported lineage
stays opaque. Read-only recovery serializes absence behind publication and does
not require an old session frame or fresh source heads.

An optional complete original-input fingerprint permits a separately authorized,
explicit use-inputs operation after publication. Preserve all unrelated source
parts, rates, roots and frozen pins; clear old close/knowledge claims. Install
only after commit, compare repeated selection identities by full input content,
and recheck actor/header identity before UI selection. Optional-view failure does
not turn accepted publication into business failure. See the [contract](point-trader-marks.md).

## D419 · One definition per covered read; its ordinary route releases the session gate

Amends D404. Each read the response channel admits is written once, as a capture
of the session's selection, an execution and a recheck. Its ordinary HTTP route
and its channel operation both run that definition; the second, hand-written
copy D404 left beside each ordinary handler is removed.

An ordinary route of a covered read captures under the session gate, executes
without it, and takes the gate again to answer. Before answering it requires the
sign-in unexpired and the profile unchanged and, in a fresh identity
transaction, the read's permissions, the sign-in, the read's own recheck and
the sealed evidence of the exact sources and books it touched, as the channel
does.
One slow read therefore no longer delays the other requests of its session. Two
such reads run per session at once and a further one waits within its request
deadline; the bound is a fixed contract value sized to the hosted application
pool of eight connections, not a configuration value.

The session match of an ordinary read is sign-in and profile only. Its inputs
are an immutable capture of the snapshot the request named, so a later context
change or live update does not make its result wrong, and the page discards a
result it no longer wants. Its answer can wait for the gate as a channel result
waits for delivery, so it is disclosed on the same evidence.

A delegated assistant invocation runs the same definition inside the session
gate, as before, and remains refused on the channel. A handler that assigns
session state is not such a read: the ordinary `history` route discovers frames
in the gate hold that captures its read, and the channel still refuses an
unprepared session. The freshness version, which the `trading/changes` waiter
also computes, keeps a second form.
The progressive `trading/workspace` request and the Blotter row stream keep
their existing gate release and recheck.

An operation is admitted to the channel only while a page requests it. One
position's read and the separate statistical setup, summary, sample and
calculation operations had no page consumer and are removed from the allowlist,
leaving 18; their ordinary routes remain.

- **Not decided here.** Reads outside D404's coverage, page loading, the
  channel's encoding, compression and lifetime, and pushed job status. See
  [the design](superpowers/specs/2026-11-16-non-blocking-page-reads-design.md).
- **Evidence.** [Verification](verification.md#ordinary-reads-outside-the-session-gate-d419).

## D420 · A working trading read and a P&L run capture knowledge in a transaction of their own

Amends how D134's publication gate applies to reads. `security.capture_date_context`
certifies committed publications and returns a context under the catalog's
publication gate, a transaction-scoped lock. A working trading read captured
inside its read transaction, so it held the gate until it had valued. Every other
working read and every publication, in any session, waited behind it, and a
wait longer than the command timeout failed the waiting read.

The shared trading executor and the Blotter row stream now run a working read as
two identity transactions. The first admits the read, reads the trade head a
ticket compares, and captures current knowledge; its commit releases the gate.
The second reads at that context. What refuses a read still comes before its
capture, so a refused read captures nothing, and the head and the capture share
one gate hold, as they did. The read remains a working view: its context is
current knowledge captured for that read, and the second transaction refuses a
stored context whose coordinates differ from the captured ones.

The P&L run does the same for the exact knowledge cutoff of its two dates. Its
first transaction authorizes the run, refuses what the request and its two
frames decide by themselves, and captures both contexts; its commit releases the
gate. The second requires the same report owner, values at those contexts, and
requires the owner once more before it seals the report. Each bind in it reads
the stored context again and refuses one whose coordinates differ. A run
refused for its request stores no context. A run refused for its dates' data,
which the second transaction reads, has stored them.

- **A publication may commit between the capture and the read.** The read is of
  the captured context and does not see it, as a retained re-read does not. An
  amendment that commits in that interval leaves the read showing the revision
  its context knows, with the head it read just before; the amendment command
  still validates its expected revision under the gate.
- **Original cost, superseded by D435.** One more identity transaction for each working trading read and each
  P&L run. A read that fails or is abandoned after its capture keeps the temporal
  context that capture stored; before, its rollback discarded it. A catalog holds
  at most 4,096 contexts (O07), and each current-knowledge capture already adds
  one. A P&L run that is refused or fails after its capture keeps its contexts
  too: at most one for each date and cutoff, since an exact-cutoff capture
  reuses the context stored for the same date and cutoff.
- **Concurrency.** The gate had also limited working valuations and P&L runs to
  one at a time across the database. They now run side by side up to the
  connection pool. Throughput and memory under that load are not measured.
- **Unchanged.** Commands capture inside their write transaction under the gate.
  Every other reader that captures for itself still holds the gate for its
  transaction: swap settlement P&L and preview, the live-context stream and
  context selection, selected-close page reads, party views, lifecycle
  operations, market dates, interval data, PPA, operating-facility, crude-setup
  preview and REC reads, and the assistant's settlement view. A function that
  needs the gate takes it itself. A trading read that declares a source
  admission, as the Transport ticket reads and the selected operating-trade read
  do, keeps one transaction: its admission is captured before anything can wait
  and required again at the commit that publishes the read.
- **Evidence.** [Verification](verification.md#working-reads-and-the-publication-gate-d420).

## D421 — New trade is a page of its own with grouped instruments

New trade listed ten instruments in one row and opened every ticket in the Blotter's
Details pane, below the positions, where a ticket with two or three sides had no
room. **New trade** is now a sidebar entry under Trading, above Blotter, and a page
to the person: its own title, the whole area, none of the Blotter's toolbar,
positions or charts. Instruments are chosen from five groups, **Financial**,
**Power**, **Gas & LNG**, **Oil & liquids** and **Structured**, drawn from one
ordered definition (`web/src/new-trade.ts`); none is chosen for the person and a
group with nothing to show is not drawn. With none chosen the chooser is the page,
each instrument a tile that says what it is; once one is chosen it is a strip above
the ticket. Operating rights are entered on Operating facilities, so the chooser
links there for an account whose sidebar lists it; Storage stays Coming soon.

The page is a second presentation of the Blotter's page, as Risk's sidebar entries
are views of Risk (D365, D392): the one entry pane fills the dock and rests on the
chooser, and the Blotter's read, values and a risk run stay as they are behind it.
A section of its own was rejected because the Blotter's reads stop while its section
is hidden, a new future is opened by such a read and a booked trade is followed by
one. There is still one pane, one mode and one instance of each editor; the
retained-request slot, its storage keys, the leave questions and the assistant's
`blotter_new_*` page reports are unchanged, and the assistant names such a page
"New trade". The Blotter's New trade button, a retained product request's Reconcile,
the Options page's booking and the assistant's ticket targets all open the page. A
booked trade is followed on the Blotter, where its position opens, as before. The
pop-out Blotter keeps entry in its Details pane and lists only the instruments it
can open there, futures and swaps.

On the page a ticket's sides sit next to each other with one field per row inside
each; a ticket without sides keeps one field per row at a readable width, and a new
future's price preview sits beside its fields. Amendments, close-out drafts,
positions, the risk report and shocked contracts stay in the Blotter's Details pane.

This changes presentation only: no operation, permission, API, stored data or
valuation. It supersedes the placement of new-trade forms in D221 and in the
[Blotter workbench](blotter-workbench.md) and [deal ticket](deal-ticket.md), not
their booking rules. Left for later: staying on the page for the next trade, once
booking receipts carry the trade reference; and one order of parts for every
ticket, with the description-driven ticket. See the
[design](superpowers/specs/2026-11-16-new-trade-page-design.md).

## D422 · Reuse typed delivery behavior and native operating workbench contracts

**Requirement.** Connect existing gas transport plans to booked delivery
obligations while sharing proven behavior and presentation with the existing
crude receipt/dispatch consumer. Future commodities and movement methods must be
extendible without inferring their physical or financial laws.

**Decision.** Use a shallow pure `DeliveryBehavior<TInputs>` contract with
immutable resolved inputs and exact common assessment output. Gas interval and
crude transfer implementations call their existing native domain kernels.
Commodity, transport method, units, measurement, title, custody and cash remain
independent. Backend descriptors drive shared UI fields, activities, constraints,
reviews and recovery. Authorization and immutable/idempotent persistence remain
outside overridable calculation hooks.

Add exact chosen-route allocations to native booked gas occurrences under
`exact_terminal_native_interval_v1`. Retain complete source and target ownership,
conservation, current-authority and historical-source checks. These links neither
reserve capacity again nor create physical performance, title or cash. Manual
nomination batches consume one complete accepted allocation plan through existing
native nomination commands and retain their grouped outcome atomically. External
responses and explicit schedule adoption remain separate operations.

**Compatibility and limits.** Preserve existing economic identity, source facts,
accepted commands and native gas/crude restrictions. New relationships are
additive; there is no generic object store, event framework or runtime script.
The workbench reads an explicit operating context; native nomination batches
check source applicability at the selected allocation's effective business date
under current knowledge, and retain their separate explicit input-frame context
for native nomination reviews. Each native read binds its own scope once.
Future LNG, truck, blending
and other delivery capabilities require their own executable consumers and
independent qualification. See [the contract](delivery-workbench.md) for APIs,
extension steps and actual verification boundaries. Deployment and independent
review remain separate gates.

## D423 · Explicit server-defined volatility surface axes

Decided by the owner, 2026-11-17. Surface reads require an explicitly selected
versioned axis and explicit decimal points. The backend declares labels, units
and named presets: `strike_v1` (retained listed strikes),
`log_moneyness_v1` (−0.10 through +0.10 by 0.01) and `quick_delta_v1`
(10P, 25P, ATM, 25C, 10C; call deltas 0.90, 0.75, 0.50, 0.25, 0.10).
Metadata discovery offers the initial k selection; the UI displays its preset and
sends it back. Missing or invalid points are structured errors, never defaults.

Quick delta is N(−k/(σ̂(k)√T)); put quick delta subtracts one, and ATM means k=0.
The quadratic inverse selects the branch continuous with the linear-smile
solution and independently verifies its residual. No real/finite root or a root
outside the fitted range is an uncovered point with a structured reason. The
renderer joins only shared covered point ids on neighbouring expiry rows.
Listed-series coordinates use fitted volatility, preserving linked stalks.

Each fit retains the option model's exact year fraction, underlying quote unit
and numerical/normal implementation pins. Projection uses those retained inputs;
missing old inputs refuse instead of consulting current prices or time.
`vol_surface_axes_decimal_v1` and project-owned
`normal_decimal_taylor_bisection_v1` declare 30-place half-even arithmetic,
90-place normal integration and a 10⁻²⁰ delta residual tolerance. There is no
external numerical dependency and no change to pricing, risk or held-series IV.

Migration 0360 preserves old content and scopes deterministic refit comparison
to the retained plot-input policy. Explicit new-policy refitting creates a new
revision; same-policy identical inputs still cannot produce different content.
Request identity semantics remain unchanged. The metadata recovery view permits
an authorized explicit refit, including a required working-snapshot clock.

The owner also approved flatter volatilities for added synthetic wings while
preserving every existing strike and settlement. Six added strikes per expiry
extend ON/LO to 131/130 series using the existing premium pricing and rounding.
The retained original-settlement digest, coverage checks and affected-consumer
inventory accompany the change. This is synthetic viewing data, not a market
feed or a production activation.

See [the axis contract](vol-surfaces.md#server-defined-surface-coordinates-d423).

## D424 · A position's trade actions are buttons, an adjustment is drafted, and risk runs for one trade

New trade listed its instruments twice: a board of tiles, then the same list as a
strip once one was chosen. The grouped bar is now the one list, drawn the same
whether or not an instrument is chosen; each button says what its instrument is as
its tip, and the line under the bar describes the one chosen. No instrument is
chosen for the person. This supersedes D421's sentence on the chooser's two states
and nothing else of D421.

What a trader does with a booked position was behind a right-click. The head of a
position's details now offers **Close out…**, **Amend**, an increase, a reduction
and **Risk…** as buttons, with **Terminate** and **Novate** drawn Coming soon and
never sent. One definition (`web/src/position-actions.ts`) names the actions for the
row menu and the buttons; an action the account may not take is shown disabled with
its reason. The two adjustments are named from the direction the position states: a
long future reads Buy more and Sell, a short one Sell more and Buy back, anything
else Increase and Reduce. The name is a label; the request says `increase` or
`reduce`.

`POST /api/trading/position-adjustment-draft` is a second draft read beside the
close-out's, on the same code and with the same authority. The request states the
direction and a quantity; the result is the close-out draft's shape with the
adjustment echoed, and the booking forms open it for review. A refusal is said
beside the quantity that was asked, which stays for the person to correct. A future trades the
stated lots on the position's own side to increase it and on the other side to
reduce it. A swap of one schedule takes the stated quantity, its coefficient kept
or reversed. The price is the curve price at the close, labelled so, as for a
close-out. It books nothing.

Calls made in this decision:

- The quantity is asked before the draft, not left blank in the form. The futures
  form holds signed lots, so a blank quantity would carry no direction.
- A reduction beyond what is held is refused: it would reverse the position. All of
  it is allowed and is the close-out.
- A scheduled swap's adjustment is refused: one stated quantity does not allocate
  among its periods.
- The quantity uses the project's one decimal syntax (`ExactDecimal.Parse`) and
  must be greater than zero. Lot increments and limits stay with booking.
- Both drafts now refuse an instrument other than a future or a financial swap by
  name, in the details. The close-out draft answered such a position as unavailable.

**Risk…** on a position narrows the Blotter's risk scope to that trade
(`tradeIds`, which the risk read already accepted inside the authorized books,
D292). The desk still holds one run: a one-trade run replaces the desk's, its run
bar and the report's scope line say which trade it covers, and a row outside it
reads "Not in this run", never as unvalued. The toolbar's Run risk returns to the
books on screen. A change of scope that takes a run off the desk says so, and a
trade the read on screen no longer holds is refused by name, never widened to its
books. A pricing policy that needs whole books refuses a one-trade scope
with its own reason.

No table, migration, permission, stored data or valuation changes. Left for later:
termination and novation; adjustments of scheduled swaps and of instruments the
close-out draft does not support; a position's own retained run beside the desk's.
See the [design](superpowers/specs/2026-11-17-trade-actions-and-instrument-bar-design.md).

## D425 · A commodity names its icon in reference data

Decided by the owner, 2026-11-17. The Curves page drew a flame for the codes
`gas` and `test_gas`, a bolt for `electricity` and `test_power` and a cube for
every other commodity, so crude, LNG and certificates shared one picture and a
commodity under any other code could not be told apart.

A commodity now states its icon where it is configured: `ref_data.commodities`
carries a required `icon_code` from the fixed list `flame`, `bolt`, `drop`,
`tanker`, `cylinder`, `anchor`, `leaf`, `cube`. The database rejects a missing or unlisted value, so
the navigation read always has a name to send with each curve's commodity; the
browser draws the named icon and rejects a name it does not know. There is no
fallback at any layer, and `cube` is a deliberate choice for a commodity
without a picture of its own. Colour stays assigned by the browser. Position
rows keep naming their commodity by code and name only, and the commodity dots
of other pages are unchanged.

Migration 0361 adds the column and carries each existing commodity over once to
the picture its code had until now; that statement is the only place a code
still selects an icon. The reference import states `flame` for gas and `bolt`
for electricity. A cloned reference revision keeps its source's icons.

The synthetic catalogs use `flame`, `bolt`, `drop`, `tanker`, `leaf` and
`cube`. The owner added `cylinder` for natural gas liquids and `anchor` for
freight ahead of the first catalog that holds them. A further picture arrives
with the commodity that needs it.

Not chosen: an icon edited as a reviewed display detail (it needs a new editor
field kind, and the curve directory deliberately reads commodities before
display labels), and a longer list of codes in the browser (it fails for any
code an installation chooses).

See [the Markets desk](markets-desk.md).

## D426 · Request-local market-date qualification

Amends D419's ordinary-read coverage. `market/dates` and `market/last-closes`
capture their session selection under the gate, qualify outside it through
`UngatedRead`, and reacquire the gate for `ReadAuthority` before answering.
Frame discovery and `session.ApplyFrames` remain in the capture gate hold.
Calendar and navigation discovery always read fresh runtime-RLS headers with the
original global ordering and capacity rules. An internal catalog/context-bound
carrier reuses only previously discovered immutable native matrices; it cannot
contain working frames, aliases, source projections or authority decisions.
Newly discovered IDs load their parts together. The carrier is installed only
after the discovery transaction commits and is cleared with discovered state.
Calendar execution still reattests every candidate matrix it consumes.
The existing two-read session bound applies; the response-channel allowlist does
not expand. Delegated assistant reads retain their existing gated execution.

The selection policy remains `exact_snapshot_no_close_substitution_v1`.
Complete recorded matrices are reattested in the execution transaction before
using root membership. A commodity absent from that matrix and from the dated
catalogue's rate choices requires no pin read or curve build. Exact source,
reference, calendar-day scope and knowledge view own request-local metadata.
Generic rates reuse typed membership checks without materializing an unrequested
owner's commodity terms. Full reads batch exact pins per source; each frame still
builds from its own complete pin selection, including unrelated retained pins.
Limited reads materialize the first frame requiring pins exactly, then batch the
remaining potentially selected pin sets per source only if another frame is reached.
The conservative prefetch filter reuses the exact selection contract; it never
replaces native matrix attestation, typed rate admission or curve qualification.
Selected rate tenors retain D359's loading and per-close compilation contracts.

Migration 0363 shares exact-source admission inside the existing definer
close-parts reader. A private helper checks each distinct definition/reference
tuple before and after its historical receipt/pin proof; the parent retains its
two admission stages, payload implementation and independent missing-ID check.
Current mode retains its deliberate lack of historical pin tests. Historical
mode uses the market context's explicit knowledge prefix, close and observation
publication transactions, source periods and effective-day boundary. The scalar
visibility function's reviewed body, owner, ACL and execution attributes are
checked before using this logic. Unsupported scalar contracts use the original
scalar predicate under the original reader's definer authority.

Migration 0364 shares that admission for the hidden-day projection. It selects
known heads with the existing head selector before testing visibility; unknown
heads contribute no date and invisible heads never revive predecessors. If all
heads are visible, the hidden result is empty. Otherwise the unchanged per-day
query supplies the result, retaining its existing cost for hidden/unsupported
cases. Both paths materialize their result before checking the initial authority
deadline and exact request/context again. The reader remains `STABLE`. Its date
array is projected directly to avoid a second native evaluation during SRF
planning, retaining ISO ordering and the legacy null-as-empty projection.
Hidden-day reads retain their existing scope beyond 128 days; only the private
helper supports that consumer. The public parts reader's 128-ID limit stays.
Both migrations refuse unreviewed predecessor definitions or privileges.

An ordinary listed-curve limited read first attests the newest candidate, then
prefetches the remaining matrices and dated catalogues in bounded batches only if
needed. Prefetch is not
consumption. Legacy roots outside the current catalogue prefetch their possible
owners; custom definitions prefetch matrices before graph planning, including
limited custom reads. Migration 0362 adds invoker functions over the existing
native selectors: per-date catalogue outcomes, per-close matrix outcomes and exact pin
sets carry private denial tags with no protected payload for the refused item.
Successful matrix and pin batches retain the existing native fast paths; only a
denied batch retries individual exact selections in subtransactions. Only
existing named catalogue errors and SQLSTATE `42501` are handled; unknown errors,
timeouts and cancellation escape. These native wrappers
refuse global authority expiry before returning. All three wrappers capture the
initial `authority_until('ReadMarketData')` and refuse expiry after materializing
their payload, even if a later-starting grant is then active. A tagged unvisited
refusal cannot poison an otherwise complete limited result. Missing pins remain local to
their frame; a shared union does not turn one incomplete selection into a global
incomplete-input flag.

Failure boundaries remain explicit. Pure managed metadata refusals retain each
calendar date's original reason. A reached native catalogue error preserves the
ordinary calendar's existing whole-request `500`; last-closes preserves its
structured error. The former calendar caught the translated error but could not
recover its aborted transaction. Batching does not silently replace that failure
with a partial calendar, and does not deliberately abort a transaction to mimic
it. Changing this legacy error contract is separate work. Custom definitions keep
their existing savepoint, sample-window and failure contracts.

Before disclosure, a fresh identity transaction binds the captured context and
session and checks every consulted close through native header RLS, its exact
header and its close-in-force identity. That RLS rechecks all recorded sources,
including unconsumed supplemental parts. The calendar's original hidden-day
evidence is checked again. Successful consumed catalogue choices and the actual
returned pins of each consulted selection are reauthorized at their original knowledge
coordinates; temporary custom contexts use savepoints. Source/bundle evidence,
current profile, sign-in and permissions retain D419's final checks. Immutable
matrices need not be retransmitted in that gate hold.

No availability table, cross-request answer cache, dependency, database fork or
new financial convention is introduced. Proof storage is operation-local and
deduplicates the facts consumed per source/context; it ends with the request.
Unvisited prefetched facts do not enter this proof. Immutable matrix reuse never
substitutes for fresh header authority, execution admission or publication proof.
The existing 128-frame,
custom-window and shared bundle/reference evidence bounds remain unchanged.
No additional observation-count limit changes the accepted workload.

This does not split D420's remaining knowledge captures. In particular, custom
calendar capture retains its existing publication-gate lifetime. Page request
sizing, evaluation payloads, hosted rollout and wider concurrency qualification
remain separate work. [Measurements and correctness evidence](verification.md#market-date-read-batching-d426)
record the actual scope.

Newest-close checks remain detached from page/widget readiness. Focus or page
events received during a check coalesce into one follow-up, drained after the
active check or foreground action finishes. The follow-up uses current eligibility
and request inputs; existing generation/owner fences discard stale answers.
Known-ended identities cannot start it, and page disposal clears pending work.
It offers a newer close without selecting it. Browser checks wait for their
earlier synthetic calendar response before changing that calendar, and separately
hold an older response to qualify overlapping focus events.

## D427 — Keep walkthrough guidance and explicitly opt into personal chat search

Walkthrough narration remains in its answer from the retained, authorized plan,
including after history reload. The live status remains progress, rather than the
sole copy of guidance. Continue rechecks access before consuming a pause, including
at the end; a final pause says Finish walkthrough. Stop and owner/context changes
fence late verification. Presentation never submits another model request or
approves a business command.

Personal Settings retains a separate opt-in for searching that person's prior
interactions in the same tenant, workspace and API/exchange entry point. The
server reads the human's saved preference at turn admission and pins the choice
with the request identity. Absent preferences mean no search authority. Later
preference changes cannot alter an admitted turn, and an agent prompt/version
cannot widen its choice. Existing same-chat context and its configured history
window remain unchanged.

The bounded literal search returns dated question/answer excerpts and their
original financial context under current user/agent authority. Source accesses
join the ordinary step receipt and publication/replay checks; revocation also
hides answers built from retrieved evidence. Input cannot select another owner,
workspace or arbitrary query. Prior chat is contextual evidence, never current
financial state, required contract terms, instructions or authorization.

Migration 0365 supplies immutable per-turn consent and the shared SQL reader;
migration 0375 moves the choice to saved preferences and requires matching
browser/API assets. Legacy payloads carrying a per-question choice may only replay
an existing request whose pinned choice matches; they cannot admit new turns.
The `turns_v23` worker consumes the retained option. The tool's optional
installation guidance is pinned at admission, with no default text. It is not an
agent-version setting. This decision authorizes local implementation and checks,
not publication, schema activation or deployment.

## D428 — Compress named JSON reads and reuse serialized results

Enable ASP.NET Core gzip at `Fastest` for the existing named curve, trading and
Risk HTTP reads, workspace metadata and asynchronous-read SSE responses.
Compression follows the client's `Accept-Encoding`; clients can continue reading
identity responses. The explicit route/method allowlist excludes authentication,
bootstrap tokens, commands and assistant streams. No new package or browser
protocol is required.

SSE publication writes the completion's compact validated JSON into its envelope
without traversing the result document again. A UTF-8 buffer also avoids building
and re-encoding a whole-event string; obtaining the result's raw text still
allocates a result string. Heartbeats and every event are flushed. The existing
publication authorization, session/context fences, cancellation, write deadline,
request/result size limits and command hashes keep their current contracts.

Keep JSON for these consumers. Bounded browser comparisons found no primary
hydration advantage for the tested Protobuf candidates over gzip JSON; see the
[measurements and limits](verification.md#json-read-compression-d428). These
measurements do not establish a production latency guarantee. Broader transport,
projection-size or deployment changes require separate qualification.


## D429 — Separate curve catalog hydration and bound read serialization

The curve page reads its catalog through the existing `workspace/catalog` HTTP
operation, then requests prices without embedding that catalog in the SSE result.
Both reads retain the captured profile, generation, selected frame and source
revision checks; the page installs their data only while that selection remains
current. A hydrated catalog is reused within its existing scope. First hydration
adds one ordinary HTTP read and its database work. Explicit API callers may still
request the existing combined projection.

The page requests frame summaries and sends an explicit curve-lineage source
projection. The evaluation still binds the same full input frame, checks its
original pins and reauthorizes before publication. The price payload includes
the anchors used by its points and visible versions of those same facts.
Correction eligibility remains tied to the full selected frame. Browser indexes
preserve exact-lookup failures. The close strip starts after the chart can paint
and a superseded strip read is cancelled. This scheduling applies to the
advisory strip when selecting a curve, while choosing a close still uses its
authorized availability read.

Keep the channel's 16 MiB serialized-result limit. Enforce actual committed JSON
bytes at the UTF-8 writer boundary, including synchronous JSON DOM converters,
and retain the successful buffer for publication. The same authorized
publication callback writes its correlated envelope and result in bounded chunks
under one write deadline. It preserves exact values, structured refusals and
cancellation; a truncated event cannot be completed as a successful response.
The existing 64-level result nesting bound is preserved inside its additional
envelope level.

Calendar pin batches read the same native function once, stream its UTF-8 payload
through a sequential database reader, and retain individual rows and denied-frame
identities. Numeric lexeme conversion, complete pin selection, reached-frame
visibility evidence and denial/error precedence keep their existing contracts.
The aggregate UTF-16 string and aggregate JSON document are unnecessary copies.
No schema, stored format, financial input or command-identity change is involved.

The logical byte limit is not a heap ceiling. Encoding reservations, evaluation,
metadata and the complete calendar observation union still consume memory.
[Qualification](verification.md#curve-hydration-and-read-memory-d429) records
separate browser, serializer, catalog and batch workloads; it does not qualify
arbitrary batch sizes, simultaneous large reads or production latency.

## D430 — Read exact curve definition dependencies

The curve page requests the versioned definition scope
`curve_dependencies_v1` with the compact curve-lineage result. The ordinary
HTTP and asynchronous operations admit the same scope. The native read follows
declared dependencies inside the bound exact definition and retains all
selected curve members, mappings, schedules and rate tenors needed by the
existing evaluator. Series and contract metadata for every original selected
pin remain available for full snapshot validation. Row security and publication
checks use the original caller, frame and input identities.

There is no cross-request definition cache. Keep the full definition read for
callers that omit the selector and for legacy supplementary sources without a
recorded exact source matrix. Retain gzip JSON and the separate catalog read.
[Verification](verification.md#curve-definition-dependency-reads-d430) qualifies
the warm price path on two owned synthetic workloads.
## D429 — Manage a registered risk worker service from Jobs

An installation binds one reviewed Swarm service and a dedicated risk-worker login to its workspace. Jobs can request zero, one or two replicas. Scaling requires both workspace permission and current installation operator registration. A separate permission grants access to bounded worker and node diagnostics. Installations choose the roles that receive these permissions.

A scale command records its request identity and expected generation before the controller dispatches a version-checked service update. Workers claim existing risk jobs individually under their own leases. Downscaling closes admission while active work drains. See the [worker pool contract and qualification](managed-risk-pool.md).

## D431 — Heat-rate call option as a daily spread-call strip

**Status:** managed valuation and risk implemented and locally checked; native persistence and the booking operation (migration 0367) implemented and checked against a disposable database. Revisable mark storage (migration 0368) likewise. Managed booking and marks operations, valuation of booked trades and blotter presentation are implemented and checked over HTTP. New trade has an entry ticket fed by a catalog read (migration 0369 registers its page identity). A marks editor, premium cash, discounting, exercise determination and settlement are not implemented.

**Requirement.** Book a generation toll as a heat-rate call option with daily exercise, valued and risked the way a power desk marks one.

**Decision.** `HeatRateCallInstrument` composes one `HeatRateCallSide`. The Side retains explicit delivery days, each with its exercise and payment instants, energy per unit of capacity, exact power and fuel curve requests and a mark bucket. Each day ahead of the clock is a European call on power minus heat rate times fuel minus a nonnegative strike, valued with Kirk's approximation (`spread_call_kirk_lognormal_v1`) at act/365 fixed. Power volatility, fuel volatility and correlation are explicit per-bucket trader marks held through price scenarios; they are a pricing binding, not economic identity. Stored marks are market data keyed by curve pair and delivery month, shared by every option on that pair, rather than per-trade values. The volatilities are declared volatility inputs. Premiums and capacity payments remain separate cash bindings. This names tolling as the first consumer of spread-option valuation. A booked option retains its terms and dated exercises in its own tables with exact-version references; one booking operation is idempotent by request and by business fact (D238).

**Boundaries.** No volatility or correlation is inferred. Correlation has no shock. An elapsed exercise day refuses until a recorded determination exists. Negative power prices, intraday exercise, physical delivery and unit constraints are outside this profile. See the [contract and verification](heat-rate-call-option.md).

## D432 — Commercial gas storage as a supplied-plan resource right

**Status:** the contract entitlement, supplied-plan feasibility and valuation through existing operating Sides are implemented and locally checked. Booking, revisable plans, managed routes, blotter presentation and an entry ticket are implemented (migrations 0370 and 0371) and checked against a disposable database and preview; the pages were looked at once by hand in a browser.

**Requirement.** Hold a commercial natural gas storage contract: contracted capacity, daily injection and withdrawal rights that tighten with inventory, fuel and charges, valued against the gas forward curve.

**Decision.** The contract's entitlement is its own (`GasStorageEntitlement`), separate from the physical facility of D414. Its daily ratchets apply by the band a gas day's opening inventory is in (`gas_day_opening_inventory_band_v1`), with one flow direction per gas day and fuel retained in kind at the storage point. `GasStoragePlans.Evaluate` (`gas_storage_supplied_plan_v1`) checks a supplied daily plan exactly and returns typed injection and withdrawal quantities. Those feed the existing `OperatingRightInstrument` through two added output kinds; floating and fixed operating Sides buy injections, sell withdrawals and carry the commodity and capacity charges. A booked contract is a `GasStorageInstrument`: the same Sides with the admitted plan's quantities as literal terms, so the standard engine values it. Value is the stated plan's intrinsic value net of charges, and risk is the ordinary shared-scenario repricing.

**Boundaries.** This decision chooses no plan; D433 adds a proposal. Inventory at the end of the plan carries no value. The facility's physical law and capacity are untouched and no contract is linked to a facility yet. See the [contract and verification](gas-storage-contract.md).

## D433 — Proposed storage plan by exact lattice search

**Status:** implemented and locally checked at the managed level. `POST /gas-storage/propose` prices the search from the selected snapshot's forwards net of commodity charges, undiscounted, and a proposal is adopted by recording it as a plan.

**Requirement.** Propose the injection and withdrawal plan worth most against the forward curve, as a desk states a storage contract's intrinsic value. Requested by the user after D432 valued only supplied plans.

**Decision.** `GasStoragePlanProposals.Propose` (`gas_storage_inventory_lattice_search_v1`) is the repository's first plan search. It takes explicit per-day injection cost and withdrawal value and an explicit inventory step, and maximizes the plan's value over inventory levels a whole number of steps from the opening inventory by exact backward induction, under D432's ratchet, direction, fuel and terminal rules. Equal plans resolve to the smaller flow, then the lower inventory. The proposal is admitted through `GasStoragePlans.Evaluate` before it is returned and carries its step and exact objective.

**Boundaries.** The result is the optimum of the stated lattice, not of every real plan, and of one set of prices: no rolling re-optimization, price model or option value. The search resolves no market data and prices nothing itself; a proposal changes no valuation until it is supplied as a plan. Work is bounded and refuses beyond its bound. This authorizes no search for other resources: battery and thermal plans remain supplied. See the [contract and verification](gas-storage-contract.md#proposed-plan-d433).

## D434 — An ordinary read context belongs to its operation

Working data uses current knowledge and the latest recorded close of the selected
convention on opening or refreshing the view. A new close can be offered while a
view is open. Acceptance starts a new selection. A historical child inherits its
parent's knowledge ceiling. A hypothetical valuation layer inherits those facts
and changes only its declared calculation inputs. Completion, cancellation and
session loss release transient work. Explicit saved results and jobs retain
their own exact evidence under the existing identity and authorization contracts.

This revises D67's storage rule for ordinary browsing. The working custom-curve close calendar uses an operation-owned selection. It certifies one cutoff
in a short identity transaction and reuses it at each candidate business date.
The calculation and the later disclosure check each bind the exact selection
under their own current authority. Both release it on exiting the scoped read.
The shared browser header holds a prepared and an applied cutoff per tab.
Fresh reads, queued work and publication verify the selected source under current
authority. Back restores the original certified history and chosen close. The
browser stores its navigation stack in memory. Browser reload and Back reattach
under current authority using opaque routing IDs from that history entry. If
the selection has expired, the page asks the user to open a fresh workspace.
Leaving the document releases its active reads and its slot can be reused.
Sign-out releases the server-side
selection. A saved artifact can retain the exact selection under the identity
already used in its calculations. Existing receipts keep their original IDs.
The runtime cutover in D435 removes the older cookie-only receipt contract.

Migration 0374 derives each new workspace ID from the binary catalog ID,
business date and PostgreSQL microsecond cutoff. Durable admission reuses the
same ID. Existing physical receipts take precedence. Financial manifests,
pricing policies and worker input formats continue to use their existing
contracts. A statistical job receives its independent clock attestation for
the exact saving database transaction. The transaction records the job, clock
evidence and workspace receipt together.

## D435 — Construct financial contexts at execution without saved context objects

**Status:** accepted and implemented with focused local qualification; full CI
and hosted reset/reseed remain release gates.

Complete the D434 cutover for all consumers. Remove the four generic context
stores, their foreign keys and lookup/retention APIs. Operations and every job
attempt construct runtime contexts from their explicit inputs and certified fact
journals. Durable facts, job occurrences and results own their necessary input
coordinates and selected source relationships. A later occurrence resolves its
declared policy anew; a retry reconstructs its original admission. No saved
context compatibility reader remains. Use an explicit fresh installation and
reseed rather than infer missing inputs from old rows. See the
[cutover contract and qualification gates](ephemeral-context-cutover.md).

Assistant input registration verifies the current turn token, worker generation
and authority without holding the turn or generation's writer row locks during
source reads. A blocked read remains cancellable and a lost worker replaceable.
Native publication retains its locked writer fence and current-authority checks.
Page operation reads and projections register those same turn-owned inputs in
the transaction that executes the business operation.

Gas correction commands classify an exact retry under their producer's operation
lock. A new semantic acknowledgement admits explicit input coordinates before
its receipt probe can write; the original producer validates every exact retry.

## D436 — Admit bilateral trades under an agreement and report them by facility

A bilateral booking or economic amendment retains the exact executed agreement and scoped credit clearance admitted at execution. An original command recovers its original receipt. Signed document revisions, credit decisions and commercial confirmations have separate permissions. A nomination response belongs to the physical operating workflow.

Commercial storage pins a versioned facility and two gas ports. Each port supplies a published valuation assignment. Working-inventory entitlements use daily contract ratchets. Physical storage limits retain their hourly basis. A physical toll identifies its operating plant. An attributed financial hedge retains its native settlement terms.

Facility reports join whole trades and the operating facts visible at the selected knowledge cutoff. Gas, power, installed capacity and financial exposure retain their respective units. The shared meter ledger owns physical measurements and explicit allocations through source corrections. [Gas facility trading desk](gas-facility-desk.md)

## D437 — Explicit regional currency examples and repeatable source seeding

The selected synthetic preset records NYC Close at 16:00 New York and UK Close at
16:30 London, using separate published clocks and Monday–Friday calendars without
holiday exclusions. GBP, EUR and CAD each have a working discounted swap over an
independent forward/index, currency discount default and simple Actual/365 Fixed
interest rate curve. Marks are decimal annual rates, interpolation is log-linear
in discount factors and extrapolation is refused. No FX conversion or regional
gas market product is inferred from a currency.

Append new exact-version source facts and publish through the existing native
operations. Existing USD facts and trades retain their exact references. Stable
identities, exact replay assertions and the publication gate support interrupted
and concurrent reseeding; conflicting same-version terms refuse. Privileged
hosted source phases require the authenticated owner's market permissions and
ownership of the exact reference catalogue through commit. All helpers are
session-local. Booking shares the HTTP operation, including independently retained
Side schedules. Retire the synthetic UTC bootstrap listing without deleting its
financial facts. Preserve subsequent personal choices and all hosted selections.
This adds no saved-context storage or schema migration. See the
[preset and qualification contract](regional-seed.md).

## D438 — Exact currency and price-unit ownership

Plain monetary indexes retain required exact currency references. Derived monetary
outputs inherit their underlying currency, quantity specification and quote
multiplier; explicit quantity conversion preserves currency. Combining incompatible
units refuses, including at native custom-curve publication. Separate output
positions may retain different currencies. There is no inferred FX conversion or
same-denomination mapping across reference revisions.

Currency discount defaults reference their curve's exact currency tuple through
a composite foreign key. Option cash totals and held lots use exact currency and
series identities. Blotter price statistics use price denomination independently
of external holding quantity, and retain quote multipliers in their partition.
Human source/version qualifiers appear when labels collide; this refines D98's
presentation without changing its financial partitions. Exports preserve exact
row/cell identities, including filtered and regrouped ladders.

PPA cash preview accepts configured exact currencies with required explicit,
currency-bound payment-total rounding terms. New lineages select an increment and
tie rule under `cash_explicit_increment_per_occurrence_v1`; display precision
selects no financial convention. Existing immutable two-decimal contracts retain
their declared semantics and exact range. No rounding catalogue or seed row is
introduced. Qualified external feed currency contracts remain unchanged.

See [the implementation and verification contract](currency-and-price-units.md).

## D439 — A forward PPA amendment may end later

A running trade is amended from a date forward: every period before the boundary
keeps its exact terms, and the replacement may end later than the trade did. The
trade keeps its identifier and reference; each amendment appends one immutable
revision. PPAs are the first trade type to support moving the end.

Migration 0384 lets an amended segment end after the retained coverage, from a
boundary inside it or appended exactly at its end. A segment ending before the
retained end refuses with `ppa_segment_coverage`; shortening remains a
termination. Earlier bindings keep their identity, coverage, MW and terms. The
amended terms still use the trade's original definition and reference revisions
and must lie inside their own delivery term.

The monthly gross planner accepts a head that runs contiguously from the original
start to at or beyond the original end. Added cells belong to the original payment
lineage, as replacement cells do, and the amended binding still needs its explicit
mapping. This refines D203; no successor lineage is introduced.

Running swaps, physical gas and storage are designed and not built. See
[amending a running trade](superpowers/specs/2026-11-20-running-trade-amendment-design.md).

## D440 — A book or memo change carries its commercial confirmation

A bilateral revision changes commercial terms unless its revision row differs from
its predecessor only in internal booking fields: revision links, event identity,
book, memo, reason, request body, operation, actor, publication and effective
instant. A term the rule does not name, or a revision row with no instrument
binding to compare, makes the change commercial, so the rule fails toward asking
for a confirmation. A scheduled swap's stated quantity basis, unit and delivery
hours are compared as well, even when they resolve to the same instrument.
Choosing another agreement for the operation is commercial. Every PPA and physical
gas amendment is therefore commercial.

Migration 0383 admits a revision without a commercial change under its
predecessor's agreement and credit decision, with no new credit check, and records
the earlier revision whose terms it carries. Confirmations are shown and recorded
through that revision; the desk refuses a confirmation against a carried revision.
A commercial amendment is admitted as before and awaits its own confirmation. This
refines D436. Generated confirmation documents, a confirmation for a termination
and a correction label for exchange-traded edits remain planned.

## D441 — A started month of a scheduled swap is locked; later months amend

A scheduled financial swap that has started is amended at the working As of from a
later month forward. A delivery month has started once, on either side, its
delivery has begun or a fixing is due. A started month
keeps every booked term, its definition and reference revisions, its direction and
its exact quantity, and the swap keeps its direction and discounting. A side keeps
one index, currency and price settlement across its months, so a started month
fixes those for the side. Months that have not started may be repriced, resized or
given another payment rule, and the term may end later; an added month starts after
the effective instant, whether or not the swap has started. The term may not end
earlier: that is a termination, which scheduled swaps do not have. This adopts the contractual P&L rule at booking and
supersedes the former refusal of any amendment after the first fixing; it also
locks a month whose delivery has begun before its first fixing.

Migration 0385 takes each started month from the booked period rows instead of
preparing it again, and `settlement_data.require_retained_swap_periods` proves the
result: every booked month remains, and each started month has one owned period
identity, coefficient and exact quantity in the booked and the amended instrument.
Determinations and cash are keyed by trade, membership and delivery month, so they
stay attached. The preview and the ticket value the proposed terms under the
trade's settlement lifecycle and state the locked months with a reason (settled,
delivered, in progress or fixing). The managed operation refuses a change to one by
naming it; the owned write refuses the same change by code.

Run settings (`lifecycle.swap_profiles`) follow a payment occurrence to a later
revision while its period, direction and quantity are unchanged; a new or changed
occurrence is configured as before. A carried setting keeps its policy, including
an automatic one, without a new authority check; scheduled lifecycle jobs still
name the revision they were saved under and are saved again, as are net settlement
settings, so nothing runs unattended on a carried setting alone.

Not covered, each refused with a structured error: a swap whose booked market
definition revision is no longer the one in force (one instrument cannot yet be
valued across two market definitions), power-hour quantities, factor contracts,
quantity-weighted observations and official daily exchange settlement. A power-hour
swap is therefore no longer amendable between its delivery start and first fixing. A side that allocates one contract total
keeps its total and its months once a month has started. The general trading P&L
report does not cover swaps; the swap's own bridge reports the amendment as Impact
of amendments.

## D442 — Amending a swap behind its settlement activity needs its own permission

Which months of a swap have started is judged at the working As of. An amendment
dated before the trade's latest settlement command would judge that as of the
earlier date, after later facts were recorded. Such an amendment is refused with
`swap_amendment_backdated` unless the account holds `AmendBehindSettlement`
together with `AmendTrade`. Settlement commands already refuse to record behind
later activity; this applies the same order to amendments of composed and
scheduled swaps. The preview and the trade read state the instant of the latest
activity; the owned write refuses by code.

Migration 0386 adds the permission, a trigger on swap revisions that enforces the
order for every write path, and the Trade supervisor role, which holds the
permission with trade and market reads and `AmendTrade`. The role is assigned to no
one; an access administrator assigns it in Users & access.

What the permission grants is the earlier As of, with its view of which months
have started. It does not unlock a determined period: the settlement guard keeps
each determined side's terms whoever amends. A holder can change a month that is
unstarted at the chosen As of and not determined, including one that has since
begun.

Limits. The order is kept against recorded settlement commands only. A swap with
no settlement command can still be amended at any As of from its latest revision's
effective instant, by any holder of `AmendTrade`, even when a month has begun since
that As of. Gas billing and futures margin record their own dated commands and are
not covered here.

## D443 — Two-location gas confirmations and pipeline outlook

A merchant purchase and sale have a physical Side and a payment Side at each
location. The purchase receives gas and pays, and the sale delivers gas and
receives payment. Each payment uses its chosen fixed rate or eligible index
and an explicit quantity stage. A single agreement owns four Sides. Two
confirmations have independent trade owners and party selections and publish
atomically under a replayable instruction. When several executed agreements
qualify, the trader chooses an agreement for each affected confirmation. Both
choices follow the original booking instruction on retry. Transportation rights
and fees remain separate contractual instruments.

Pipeline usage resolves exact trade and operating revisions at the selected
business and knowledge times. Gross receipt and delivery volumes retain their
own direction and native quantity specification. Daily nominations, evidenced
submissions, confirmations, adopted schedules, and allocations each retain
their own coverage. Submitted volume uses the latest native nomination revision
linked to a recorded external request, with its reference and submission time.
The account balance follows its statement and accepted movements. An explicitly
selected entitlement supplies its dated rates, claims and headroom on
elapsed-time intervals, with a separately selected UTC window.

The entry screen shows the physical and payment directions at each location
before pricing is chosen. Switching locations preserves the entered terms.
The outlook opens on gross volumes with links to gas days. Booked Sides,
commercial capacity and statement balances have their own views. The selected
pipeline revision stays in scope across reporting windows, including empty
windows. Native intervals and submission times retain their reported precision
in the selected display zone. On phones, navigation and the selected
instrument's chooser open on demand. The chooser
reuses D424's grouped list and retains the working draft.

## D444 — Installed roles set up and read operating facilities

Decided by the owner on 2026-11-22. Migration 0342 created `ReadPhysical` and
`ManagePhysicalSetup` and granted them to no role (D412). On an installation no
person could therefore set up an operating facility or read one, or book, read
or value a thermal toll, battery right or solar right. Only the local preview and
the checks could, by granting themselves the permissions.

Migration 0389 installs both:

- `ManagePhysicalSetup`: Market data editor. The role already writes the
  reference data and market definitions a facility version pins, and hosted
  provisioning gives it to the owner, so a facility can be set up without a
  change to anyone's roles. A facility save stays one step, with no approver's
  seal.
- `ReadPhysical`: Market data editor and every human role that reads trades:
  Trader, Risk analyst, Facility operations, Facility operating limits, Gas
  delivery operations, Gas service setup, Contracts administration,
  Counterparty credit, Trade confirmations and Trade supervisor.

An operating right is a trade. A trade reader without `ReadPhysical` is refused
the whole position, valuation or risk read of any scope that holds one
(`operating_position_unavailable`), cannot see or confirm the trade on the
confirmations desk, and reads a plant's facility report without its installed
capacity and operating trades. Giving the read to every trade-reading human
role means that booking the first operating right changes nothing in another
person's reads. Setup stays with one role.

Unchanged. Viewer, Market data approver, Access administrator and Assistant
prompt editor read no trades and hold neither permission. The agent-only roles
hold neither. A read the assistant makes under its own agent role, such as its
trade-reading tool, is therefore refused over a scope that holds an operating
right; a workspace page operation runs under the asking person's authority and
reads what that person reads. Booking still needs `BookTrade`; the supplied-plan
preview and the hedge report still need `RunScenario`, which only Risk analyst
holds. The migration assigns no role to any person, keeps a grant an
installation already made and stops if an installed role is missing. The local
preview and the operating checks no longer grant themselves these permissions.

The grant follows the role, whoever holds it. A scheduled risk run acts as the
scheduler's service account, which needs `RunScenario` and so in practice Risk
analyst, and now reads operating rights. The price collector's service account
holds Market data editor, but its database login cannot execute the facility
operations. A role an installation added by hand is not changed, as for earlier
capabilities; if it reads trades, its holders meet the refusals above until the
installation grants it `ReadPhysical`.

A later human role that reads trades needs `ReadPhysical` too. The facility
storage check compares the two sets of roles, and the owned HTTP check runs each
role as one person against every operating route.

Rejected. Facility operating limits, or a new setup role, for
`ManagePhysicalSetup`: no person holds either at installation, and an account
holds at most six roles, which the hosted owner already does. `ReadPhysical` for
Trader and Risk analyst only: the eight other trade-reading roles would meet the
refusals above. Whether the whole-read refusal should instead list the right as
unavailable is not decided here.

## D445 — Selected delivery quantities in the physical lifecycle

A booked physical membership may select `delivery_schedule_v1`. Absence retains
contract quantity, including every earlier booking. The policy is immutable in
component terms; recorded quantities remain trade-owned evidence outside Side
economic identity. Retained schedules and their admission rules do not change.
Any composition containing a quantity link refuses this policy. The two-location
entry keeps contract quantity.

The gas adapter selects each day's latest eligible source heads at the financial
business instant and knowledge cutoff: final allocation, provisional allocation,
scheduled, then explicitly labelled contract fallback. Nominations and
confirmations do not change value. Withdrawal removes only that source's current
head and never revives its predecessor. Manual and adopted facility allocations
both qualify. Unequal quantities at the winning rank refuse the trade's valuation
and the complete risk request; equal quantities retain both evidence references.
Explicit zero remains a quantity.

D446 and D447 move the immutable policy and source relationship into the saved
Instrument's entry terms and identity. The shared held state contains physical
owner facts only: complete contract and selected native quantities, source ranks
and revision evidence. The Instrument schedule derives payment and usage-fee
days from their physical source. The shared lifecycle scales retained linear
rows once. For a multi-day contractual
amount A and total contract quantity Q, the selected amount is A times selected
quantity divided by Q; accrued and remaining amounts use the selected quantities
of ended and unended days respectively. This supersedes D360's contract-estimate
accrual basis only for opted-in memberships. Prices, fixing admission and recorded
payments keep their contracts. A correction to zero accrual retains a prior
payment and shows the full overpaid balance; it does not issue a refund.

Both direct reads and portfolio repricing consume this state. Risk uses the same
pinned quantities for base/up/down scenarios, with trade-specific reuse boundaries.
The native reader checks the exact visible binding, current source authority and,
for an ordinary risk worker, its active lease and exact job scope. The facility
desk's end-of-day context is not a financial valuation instant. Quantity-only P&L
movement remains in the residual.

The ticket visibly proposes Delivery schedule and requires an explicit choice.
Older ticket commands may reconstruct an absent field as contract quantity only
when the current actor owns an existing retained command with current write
authority. Native staging and publication still compare the original complete
request; fresh commands and previews require the field.
Schedules expose selected quantities, ranks and evidence; common Side inspection
also shows contract quantity and the exact selected ratio. D447 adds exact daily
band/shortfall entries; broader nonlinear pricing, fuel links, changed delivery
locations, final indexed billing, independent keep-whole/imbalance positions and
adoption by other commodities remain separate work.

## D446 — Every sided Instrument values through its schedule

`SidedInstrument.GenerateSchedule()` returns a cached ordered Instrument schedule.
Its sealed `PV(SideValuationContext)` evaluates that schedule. The plain schedule
preserves the prior exact sum and context reuse, with explicit before/after
conditions retaining product refusals. Row inspection remains lazy and belongs
to the resulting valuation. Futures and exchange-traded futures options receive
no schedule method; D181 stands.

The saved-program base supplies the overriding schedule. It prepares per-entry
occurrence inputs, invokes concrete Sides and combines their signed results.
Each Side computes and inspects its own saved rows; a Side never reads a sibling,
and the Instrument never runs a Side's program. Only gas changes its quantity
behavior in this increment. Other product pricing and the audit boundaries in
the [design](superpowers/specs/2026-11-23-instrument-schedule-and-gas-pricing-design.md#recorded-not-changed-here)
remain unchanged.

## D447 — Gas pricing is a composition of independent payment Sides

A gas composition admits one to four physical entries, up to seven payment/fee
entries and at most eight entries in all. Every new payment states a positive
share. It may cover its own gas-day-aligned subset of its source's term and take
whole quantity, a band, or a shortfall below a daily level. Levels entered in
native units are saved as exact reduced ratios of the holding's base quantity;
share is folded into the membership ratio. A part needs an independent physical
source and a composition without fuel links. No intermediate rounding is added.

The D445 policy is an immutable physical entry term in Instrument identity.
Source slots and parts enter identity only when a policy or part is present;
absent terms preserve legacy canonical bytes. Physical owner facts carry the
contract and selected quantity under the pinned business/knowledge context.
An Instrument with a policy or part refuses missing, incomplete or mismatched
days. A source without a policy supplies contract-labelled days. The Instrument
schedule applies the part once over the payment's own dates and passes the
result to its Side. Explicit zero remains valid, including after a payment:
paid cash is retained as an overpaid balance.

Every gas draft and stored composition supplies its existing physical owner
relationships to the retained schedule, including contract-quantity payments.
Lifecycle geometry is per source: another physical entry cannot change its
quantities or day boundaries. This execution map enters retained schedule
identity and prepared-context admission while legacy economic bytes stay intact.
Direct managed callers with quantity terms derive a complete map from their
declared membership source slots when the map is absent. D448 uses each
physical entry's native geometry and the declared source of connected cash in
direct rights calls without a map. Pooled geometry remains for compatible direct
calls without a map, quantity terms or rights, and in compatible direct rights
calls for cash without a source slot. Covered payments require a source.
Dates never imply a source relationship.

New indexed payments choose `point_publications_v1`, `named_index_daily_v1` or
`named_index_monthly_v1`. Named indexes resolve exactly one curve by index
settlement target, commodity and quote, and one contract/fixing per gas day.
Daily contracts cover that day; monthly contracts cover its containing month.
The fixing series must name that exact projection contract, not merely another
contract covering the same dates. This gas qualification leaves generic index
override behavior unchanged.
Both use the existing delivery-index Side: a known published fixing prices its
covered days immediately; otherwise rows are labelled forecasts. Ended days
accrue only on an earned price; unended days remain unrealized. New
`daily_published_index_v1` bookings refuse. Retained strict bookings keep their
saved programs and reopen read-only.

Fixed and indexed pricing, fees and physical value share the retained Instrument
route for draft preview, held preview, trade reads, Blotter and portfolio risk.
A held preview names an authorized trade/context and must match its saved terms;
it cannot book or amend. Per-entry report values come from existing signed Side
contributions, with no extra repricing. Risk still shocks shared scenarios and
uses deterministic base/up/down PV. Quantity movement stays in P&L residual.

Final daily billing refuses non-unit share, a part or shortened payment dates
(`gas_billing_input` at the API, `gas_billing_profile` natively). Whole, full-term
fixed cash remains supported. Native admission independently checks share,
levels, source, dates, index coverage and exact schedule rows. Original requests
and completed replay outcomes are not rewritten. A current actor may recover an
owned predecessor command only under current write authority; changed complete
commands still meet native hash conflict checks.
Modern retries must state their required financial fields. Compatibility may
restore new payment fields only when the retained predecessor request proves
they were absent; an interrupted request without retained terms must meet current
payment admission. The earlier contract-only quantity-policy replay remains.

The twelve design calls are adopted: published-as-available pricing; schedule
reach limited to sided Instruments; saved-program-base ownership; D445 policy
identity; mandatory day facts for parts; independent/no-fuel parts; exact base
ratios for daily levels; share in membership and dates on the payment Side;
eight total entries; unique index-target curve resolution; bounded billing
refusal; and preservation of the design's read-only audit list. This implements
the second shared gas pricing building block. D448 adds the supported exercise
model separately. General formula pricing, transport/storage optionality and
automated gas closes remain separate work.

## D448 — Exercise rights are terms of an Instrument

The gas exercise right settles architecture section 5.4. A right governs
explicit, disjoint existing Instrument memberships. Its period, holder,
settlement (`physical` or `cash_automatic`), exact group dates and exercise
instants, model and day count belong to Instrument identity. Omit absent rights
from canonical identity. The Instrument schedule prepares each entry's own held
quantity on exercised days and zero on abandoned or undecided days. Each Side
values its own rows and retains its own payment state. Exercise creates no
option Side, separate option Instrument or trade. D288 and D431 stand.

| Group state | Contribution |
| --- | --- |
| `exercised` | Ordinary selected Side rows, with the existing accrual and payment rules |
| `abandoned` | Zero |
| `undecided` before exercise | Holder-choice value added to unrealized PV, positive for `us` and negative for `counterparty` |
| Undecided physical at or after exercise | Refuse with `exercise_determination` |
| `undecided_forecast` for cash at or after the last fixing instant | Zero-time holder choice on the available prices until every required index price has published |

The installed model is `spread_call_kirk_lognormal_v1` with
`OptionNumericalPolicies.ActualOver365FixedInstant`
(`act_365_fixed_instant_v1`). From the holder's perspective,
A is uncertain receipts, B is uncertain payments, and c is net certain receipts.
Each group gives the holder the choice between A − B + c and zero. The positive-time
model uses this table. At zero time it uses intrinsic value.

| Amounts | Holder-choice value |
| --- | --- |
| c ≤ 0, A > 0, B > 0 | Call with long A, short B, strike −c |
| c < 0, A > 0, B = 0 | Call with long A, short −c at zero volatility, strike 0 |
| c = 0, A > 0, B = 0 | A |
| c ≤ 0, A = 0 | 0 |
| c > 0, A > 0, B > 0 | Call with long B, short A, strike c, plus A − B + c |
| c > 0, A = 0, B > 0 | Call with long B, short c at zero volatility, strike 0, plus c − B |
| c > 0, B = 0 | A + c |

The call is the installed `KirkSpreadCall.UnitPrice` in `LatticeDecimal`,
rounded half-even once by `ToExact()`, with parity terms added exactly. The
thirteen design calls define the supported profile.

1. A right groups by `delivery_day` or `delivery_month`. One exercise across
   multiple delivery months needs a separately specified strip model and marks.
2. D431's heat-rate call keeps its existing Side and mark contract.
3. D450 adds a premium as an independent lump-sum charge on the same trade.
   A right cannot cover the charge.
4. Contract-fixed prices and published index fixings are certain. A market mark
   remains uncertain for exercise pricing regardless of its schedule label.
5. Physical exercise uses an `exercised` or `abandoned` election. Save the
   deadline under `lead_before_first_gas_day_v1`. An election must take effect
   by that deadline. At or after it, an undecided physical group refuses.
6. Cash automatic exercise waits for every covered index price to publish,
   including prices on rows with zero taken quantity. From the last fixing
   instant, the available projection supplies a zero-time forecast until
   publication, including after the payment due date.
7. A cash automatic group's exact holder sum must be positive to exercise.
   An exact zero is abandoned.
8. Apply the decision to the day quantity. Whole-term payments thus accrue by
   exercised days while the Side retains the original row and payment facts.
9. Use one holder-oriented payoff for all admitted groups. Reverse the sign of
   its contribution when the counterparty holds the right.
10. At most one uncertain curve per holder leg is admitted. Two uncertain legs
    must use different curves. An out-of-model group refuses.
11. Use revisable per-curve volatility and unordered per-pair correlation by
    delivery month under `curve_marks_log_return_held_v1`. These are pricing
    bindings outside economic identity. A single uncertain leg needs only its
    own volatility. Missing required marks refuse. Generic volatility shocks
    target exact input IDs. The selected correlation revision belongs to the
    pricing binding and stays held without a shock.
12. A visible scheduled or allocated delivery on a covered physical membership
    requires exercise for that day, including when valuation uses contract
    quantity. A payment on an original covered cash row requires at least one
    exercised day in that row.
13. Round each aggregated held A, B and c half-even to 18 decimal places before
    `HolderChoice` under `exact_rational_half_even_18_v1`. Day quantities, row
    allocation, forward sums and decided row economics remain exact.

Election revisions keep an exact binding, group, outcome, evidence, effective
instant, predecessor and knowledge time. Value uses the highest eligible
revision under both time coordinates. A known future-effective head can limit
the reuse interval. Authoring reads the latest known head at the retained
cutoff, including future-effective and withdrawn revisions. The authorized
writer validates the exact current binding and expected revisions and commits
the batch atomically. Identical facts and original command retries return their
recorded outcome under current authority. A rights-only replacement uses a new
binding and the old facts remain available to its earlier authorized views.

Admission requires explicitly undiscounted valuation and excludes every
physical quantity link. Group reporting shows gross exercised Forward sum and
Counted alongside settlement-adjusted Side PV. The admitted gas scope, refusals
and authorized ticket operations are recorded in the [design](superpowers/specs/2026-11-23-exercise-rights-design.md),
[physical gas](physical-gas-side.md#exercise-rights-d448) and
[the deal ticket](deal-ticket.md#gas-exercise-rights-d448).

## D449 — Listed futures options admit European exercise, an expiry on the underlying's last day and a margined premium (European exercise built; the other two designed)

Decided by the owner on 2026-11-23 with the
[design](superpowers/specs/2026-11-23-futures-option-styles-design.md). European
exercise is built as migrations 0397 and 0398; its managed, Python, web, database
and HTTP checks pass, and its real-browser checks have not yet been run
([verification](verification.md#european-futures-options-d449)). An expiry on the
underlying's last day and a margined premium are designed and not built. D288 stands
for American options with premium paid up front that expire before their underlying.

A listed futures option remains one leaf instrument keyed by its exact series
(D417). Three terms that D288 fixed become stated terms of the versioned reference
rows. None has a default and none is inferred from another term, the commodity or
the exchange. Each is admitted by its own migration and can be taken without the
others.

European exercise. A product row states `american` or `european`. A European
series is exercised only at expiry, by its product's automatic exercise rule, into
one underlying future per option at the strike; exercise or assignment before
expiry is refused with `option_exercise_style`, and a European product does not
accept contrary instructions. It is valued by
`european_futures_option_black76_v1`: the Black-76 formula on the underlying
future's price in the project's fixed-point decimal, calibrated so the base value
equals the option's daily settlement and held under futures shocks, with no price
step. The valuation policy names that model in its own member; a scope holding a
European series under a policy without it is refused with `option_policy`. A
European series is never valued on the American tree, and the American pricer does
not change.

Expiry on the underlying's last trading day. The product's expiry rule states its
relation to the underlying, `before_last_trading` or `on_last_trading_day`, and the
automatic exercise rule names the price it judges by: the underlying's daily
settlement on the option's last trading date, or its final contract settlement.
The second relation and the second price go together, on a cash-settled underlying
only, and such an option expires at the instant its future stops trading. The
deciding price is read from the settlement source of the linked future's margin
policy. Expiry still books a linked future at the strike (D288). A future booked
by an option event may be executed at the instant its market closes, adopts its
margin policy in the same transaction and is settled by its own final margin.
Every existing expiry rule states `before_last_trading`, which is what the earlier
series check enforced.

Margined premium. A product whose premium is margined is booked with no premium
cash; the trade price is the execution basis. Its variation margin is kept in the
futures margin records under a saved option margin policy on the option contract:
daily determinations against the option's own settlement, and a closing
determination at zero for the lots an exercise, assignment or expiry closes. The
journal reads as if recorded in business-time order: a close needs margin
determined up to it, and a close recorded late restates the margin struck after
it under a new knowledge time. A holding that has not adopted a policy cannot be
closed. Under the declared
`margined_option_open_variation_v1` valuation the option is valued at a unit
discount and a holding's value is the model value less its settled basis.
Determined margin, cash due, cash paid and that outstanding variation stay
separate facts.

No role or permission is added. On a cash-settled underlying a market data editor
saves margin policies, a trader books and records exercise and expiry, and the
holders of `AmendTrade` set up actions and determine margin.

Compatibility. No existing row is rewritten. Existing products, series, bookings,
events, futures margin records, policy hashes and retained results keep their
meaning. Stating new members in the Blotter's and the risk catalog's pricing
policy means runs retained under the earlier stated policy remain readable but are
no longer a scope's current report (D396).

Still refused: options that settle straight to cash, average-price, strip, spread
and weekly options, an expiry on the last day of a physically delivered future,
initial margin, and European or margined options in the D401 lifecycle projection
and its reference strategies.

Settled while building European exercise (2026-11-23), within what the design left
to the builder:

- The formula's numerical policy states no lattice, a volatility bracket of 0.01 to
  3 that is never lowered, at most 30 halvings and a discount tolerance of 0.005.
  The tolerance admits a market rate half a point above the selected curve's for a
  year, or two points for a quarter. It is a first value and has not been measured
  against real settlements.
- The policy's existing model members govern American series only: a policy that
  names the formula there, or the tree in the European member, is refused with
  `option_policy`.
- The style is refused ahead of the exercise-notice test in the proposal and the
  event primitive, so a European exercise is answered with `option_exercise_style`
  whatever the product's notice rule states. In the lifecycle list that reason
  outranks a missing configuration, and the row is shown with the other inactive
  actions.
- A stored volatility surface names the numerical policy of its product's exercise
  style. The fit admission checks it once the caller is known to read the product.
- A European fallback is pinned to its source instant, as the American fallback is.

## D450 — Gas compositions admit fixed payments that own their quantity

A `charge` membership uses the existing fixed payment Side. Its immutable
`owned_quantity_v1` term binds its basis, stated daily quantity as an exact
ratio, and gas-day clock to the Instrument. The booked membership retains
the matching physical clock slot on the same trade. A charge has no source or stage. Each following
payment still names its physical owner and stage and covers only that owner's
days. An Instrument without charges retains its canonical identity.

The seven design calls are adopted.

1. A `lump_sum` has one row of quantity one. Its day is the latest gas day that
   has ended at the start of the specified UTC payment date.
2. A `capacity` charge has a row for each calendar month it covers. The
   quantity is daily capacity times that month's covered day count. Payment is
   at midnight UTC on the stated day 1–28 of the next month under
   `next_month_day_utc_v1`, with no holiday adjustment.
3. Capacity uses one positive daily quantity for the entire stated
   inclusive-start, exclusive-end term.
4. The charge takes its exact clock and unit from a named physical Side on
   the same trade and uses the composition's currency. Both delivery and
   payment calendar bindings are explicit.
5. The stated lump sum and daily capacity are independent of trade delivery
   size. Membership ratios normalize them to the holding base and the Trade
   scales once.
6. The stated price is a fixed contractual amount or rate. Booking divides it
   exactly by the retained quote multiplier to obtain the Side's price
   literal, keeping the quote, unit and multiplier. An unrepresentable
   literal refuses. The quote's market price range does not bound contractual
   charges. Capacity rates are positive. A lump sum can be signed or zero.
7. The existing fee profiles of other products stand. Transport charges
   belong to transport's redesign.

Migration 0399 admits the own-day fixed payment shape and its repeated monthly
occurrences only for charge memberships. Each row accrues by the number of its
own days ended under its own clock, including days outside all physical
terms. The shared UTC payment-date rule still requires the payment date to
be on or after the completion date. If completion falls later on payment day
1, the last day accrues at the completion instant. The row becomes overdue
on the following UTC date. Remittance requires at least one earned day at its
effective instant, and the resolved knowledge cutoff governs its visibility.
Remittances against a signed lump sum follow the signed membership amount.
A zero lump sum admits no remittance.

Migration 0400 requires the first owned UTC boundary to be representable
under the admitted fixed clock. Future-only gas replacement requires the
first day of every original and proposed charge to start strictly after
the amendment instant. A recorded payment on any original charge prevents
replacement, including a known payment effective later. Its receipt and
allocation stay on their exact instrument binding. A completed request
replays its first outcome.

Charges count within seven payment Sides and eight total Sides. A lump sum can
serve as an independent premium on an exercise composition. A right naming a
charge refuses. Fixed charges have no price dependencies. The gas final
billing profile refuses charge slots. The deal ticket and retained reads use
the same exact row and payment terms. See the
[gas contract](physical-gas-side.md#independent-gas-charges-d450),
[design](superpowers/specs/2026-11-23-charges-design.md) and
[local verification](verification.md#independent-gas-charges-d450).

## D451 — A date's source is required before its temporary view is restored

Corrects whole-book P&L runs and states the rule they rely on. Implemented and
checked on disposable databases
([verification](verification.md#whole-book-pl-date-sources-d451)).

A request holds one admitted business source at a time (migration 0259), and
source admission keeps its original read deadline as a commit check (D401,
[lifecycle projection](lifecycle-projection.md)). A P&L run reads its two dates
one after the other, each in a temporary view: a savepoint that binds that
date's context and is restored when the read ends. A run that names no trades
proves, at each date that holds trades, that its books hold no independently
owned gas, and that proof admits the date's own exact source inside the view.
Restoring the view emptied the source slot and left the commit callback of that
source pending, so every such run was refused at commit with a database denial
although nothing had been revoked. Runs that name their trades skip the proof
and were not affected.

The rule, for an admission that declares that its requirement reads state a
temporary view restores:

- It is required before the restore, while that state exists. A refusal there
  refuses the request.
- What outlives the state stays a commit check. The restore leaves no callback
  to state it removed.
- A read that fails inside its view returns nothing and leaves no such
  admission.

The business source is the one admission that declares this. What it keeps for
commit is its original read deadline with current market and trade access; a
successor grant does not renew it. Its slot identity and the trading history
boundary of its context are checked when the view ends. Every other admission
registered in a view stays pending for commit in full, as before, and so does a
source admitted outside a view, as lifecycle actions and economic projection
admit theirs.

The P&L date read is the one consumer. Its final reauthorization binds each date
again under current authority.

Other admissions registered in a date's view are not declared. Each would be
refused at commit where its requirement needs that date's bound context. The
first two below were explored after the change with temporary instrumentation,
which is not in the tree
([verification](verification.md#whole-book-pl-dates-without-trades-d452)). No
run reaches any of these refusals today:

- The service presence proofs of Park and Loan, custody and Transport need
  their date's read coordinates in the operation, and either a business day
  that is the UTC date of the date's instant or that date's bound context. The
  restore removes the coordinates and the binding. At commit the coordinates
  are there again, because the final reauthorization resolves both dates
  outside any view, and every date a run can name is on its UTC date: a working
  snapshot by definition, a recorded close because recording refuses a cutoff
  on another UTC date ([regional closes](regional-closes.md)). A close stored
  past that rule with a business day before its UTC date, the one case tried,
  was refused when its date was read, before a proof was registered. Admitting
  such closes needs these proofs declared first.
- The source read of a Park and Loan agreement needs its date's bound context
  and is refused once the view is restored. Every run that registers it is
  refused before commit: for accounting coverage while the agreement has value
  left, because its valuation carries no accounting facts; for the missing gas
  policy over whole books once the book holds gas; and for its trade scope when
  a named agreement has nothing left to value. Giving the agreement accounting
  facts needs this read declared first.
- The source reads of custody and Transport agreements are of the same kind,
  read in the code and not run. Neither is registered in a date's view: a run
  over books that hold either kind of agreement by its closing instant is
  refused before either date is read (`gas_custody_pnl`,
  `gas_transport_financial_pnl`).

The economic projection's own copy of the source admission is in no restored
view and is unchanged. A whole-book date that holds no trades made no owned-gas
proof; D452 corrects that.

## D452 — A whole-book P&L date proves its books hold no independently owned gas, with or without trades

Corrects whole-book P&L runs over books that hold independently owned gas.
Implemented and checked on disposable databases
([verification](verification.md#whole-book-pl-dates-without-trades-d452)).

Whole-book valuation proves that its books hold no independently owned gas, or
values that gas under an explicitly selected policy
([owned gas](gas-owned-holdings.md)). A P&L run selects no gas policy, so it
can only prove absence, and a complete point attests that its books hold
nothing else ([trading P&L](trading-pnl.md)). A date that holds trades made the
proof while it was prepared. A date that holds no trades skipped preparation,
and the proof with it, and was still reported empty with complete coverage. Over
books that hold gas and no trade at either date, a run was refused as a scope
with neither holdings nor cash. Where a trade booked after both dates was
already known and had recorded cash, the run returned a report that listed
only that cash.

Each date of a run that names no trades now makes the proof, whether or not it
holds trades. Books that hold independently owned gas are refused with
`gas_owned_policy_required` at the first date that shows it. A run that names
its trades makes no proof and claims nothing about its books' gas, as before.
The proof admits the date's exact source inside its temporary view, under
D451's rule.

The report offers no gas valuation policy. Books that hold independently owned
gas are therefore reported only by a run that names its trades, and the
refusal says so instead of asking for a policy the report cannot take.

## D453 — Curve mark publication is atomic and market scoped

Monthly curve volatility and pair correlation under
`curve_marks_log_return_held_v1` have one market workspace. Use exact decimal
strings and retain the existing bounds and independent pair semantics. The
managed backend owns normalization, validation, draft deltas and coverage.

1. A view pins one exact definition/reference source, business instant and
   certified knowledge cut. A known fact must meet both the publication prefix
   and the cutoff. The selected mark also satisfies effective time. A working
   publisher sees the write predecessor separately. Historical views omit
   write predecessors.
2. A batch declares `curve_mark_batch_v1`, one mark kind, exact source and
   effective instant, an explicit reason and at most 240 unique cells.
   Migration 0401 adds the batch recorder over the existing facts and
   requests. Legacy and editor recorders share a private cell operation and one
   advisory transaction lock. A changed batch appends one publication.
3. An identical key, value and effective instant acknowledges the original
   fact without advancing or restoring the head. The receipt identifies the
   accepted fact and the head at publication. A retried operation returns its
   original receipt. Review uses a rolled-back savepoint with the same writer.
4. Editor reads require current market read access. Review and publication also
   require import authority and working mode. Original deadlines and exact
   source admission survive waits through commit. Recovery verifies the
   original actor and workspace and reconstructs durable certified coordinates
   under current authority. Browser publication and retry use the same
   recoverable command. Only the matching editor scope refreshes after success.

See the [editor contract](curve-marks-editor.md),
[security boundary](security.md#curve-mark-editor-boundary) and
[verification](verification.md#curve-marks-editor-d453).

## D454 — Reported gas balances supply an explicit cash-out pair

A gas composition may name `daily_index_cashout_v1` on an independent physical
membership. It creates two ordinary named daily index payment entries, received
for `owed_to_us` and paid for `owed_by_us`, each with a fixed direction and a
nonnegative absolute quantity. Each entry has its own spread. The pair shares
its source, index, following-month payment day 1–28, statement basis, account
netting and statement policy. Explicit calendar bindings remain required.
The pair counts as two of seven payment Sides and eight total memberships.
There is no new Side, quantity inferred from delivery, or forecast imbalance.

The ten approved design calls are adopted.

1. Readers with `ReadTrades`, `ReadMarketData` and access to the exact trade and
   its sources may see the balance evidence used in valuation. Operating
   screens keep their separate permissions. Workers need their active lease
   and exact job scope. Missing authority refuses with SQLSTATE `42501`.
2. The trade explicitly selects `daily_imbalance_v1` or
   `month_to_date_balance_v1`, and `net_accounts_v1` or `each_account_v1`.
   Net accounts adds the signed figures before splitting; each account splits
   each figure before adding. Neither selection is inferred.
3. Month-to-date differences need the immediately preceding calendar day's
   assessed account balance. Only day 1 starts from zero. A mid-month term's
   opening month is unassessed. A correction affects its day and the next day;
   a gap cannot be bridged to an earlier statement.
4. An unassessed day has no quantity, accrual or outstanding amount. Its
   entry, trade, portfolio and risk value is a marked subtotal. Aggregate
   counts identify each source/day once, not both directions twice.
5. Withdrawal after payment gives `UnassessedPaid`: the payment remains a
   fact and accrual stays unknown. An assessed correction to zero or a sign
   change instead leaves an overpaid balance on the old direction.
6. A net settlement is one immutable fact linked to the directional payments.
   Explicit occurrence allocations must conserve its net amount and belong
   to its month. Zero directional legs create no payment. Same-fact retries
   return the existing settlement; a different second monthly fact refuses.
7. Zero price is real zero. Negative index plus spread values with its sign;
   remittance against that reversed amount is refused by the existing fixed
   direction rule. A later fixing that crosses zero retains an already recorded
   payment in its booked direction and shows the resulting overpaid balance.
8. Only the explicitly booked cash-out enters trade valuation. Rolled gas
   balances remain in the owned operator-balance product. Transfer cash is
   still outside the portfolio.
9. Before a gas day ends its imbalance input is `not_applicable`, with no
   quantity or amount. After it ends, an eligible statement with an unpublished
   index uses a labelled price forecast; publication earns the cash.
10. Statement quantities are absolute in the account's exact native unit.
    Doubling contract size leaves the cash-out unchanged.

Account identity and service coverage are resolved under business time and the
knowledge cutoff for each gas day. Select the latest visible statement revision
first, then apply final-only or provisional-and-final policy. A withdrawn or
ineligible head never revives an older statement. All in-scope accounts must
be assessed. Current balance uses the existing reported balance plus accepted
movements not already included. An accepted transfer makes a month-to-date
month ambiguous and refuses with `gas_imbalance_transfer`.

The gas adapter prepares neutral `ReportedDayQuantity` inputs. The Instrument
supplies them through each Side occurrence to the shared physical lifecycle.
Delivery selection and ordinary payments keep their prior behavior. Terms are
in economic identity; facts remain trade-owned and temporally resolved. An
Instrument without cash-out terms keeps its canonical identity. Statement-only
value changes remain in P&L explain's residual.

For a binding containing this pair, P&L reads the complete latest-known native
gas cash-payment ledger, including ordinary payments and charges on that binding.
The first revision of each payment business key identifies its cash flow; later
revisions replace it. Occurrence allocations must conserve that same owned flow.
Paid time determines recognition, and knowledge time determines the selected
revision. Opening and closing unassessed-day counts remain separate on P&L
positions and totals. Joint risk samples and derivatives retain coverage per book.

Migration 0402 stores the typed terms, admits the pair independently, provides
`security.read_gas_valuation_balances`, and records net settlement through
`security.record_gas_cash_settlement`. The ticket has one required, unprefilled
cash-out card and two exact native schedules. The Imbalance tab shows statement
heads, state, quantity, price and cash. No transfer cash, external payment or
accounting action is performed. D339's operating-only statement rule is revised
only for trades that explicitly book this pair. There is no automatic link to
an owned operator balance; keeping both for the same gas can double count it.
See [the contract](physical-gas-side.md#imbalance-cash-out-d454),
[the design](superpowers/specs/2026-11-24-imbalance-cashout-design.md) and
[verification](verification.md#imbalance-cash-out-d454).

## D455 — Bounded browser maintenance for Blotter chart identity

Distinct physical gas products may share the GAS display badge and a market.
The Blotter must use their exact instrument types as chart identities while
continuing to reject duplicate groups of the same product. Labels and backend
quantities remain unchanged.

For this repair only, amend D135 to permit a separately qualified operator
backport when the installed schema is behind the protected branch. The ordinary
attested release publisher and pull operator retain all existing admission rules.
The exception requires the original base attestation, full CI on the exact
published backport, reproducible baseline browser bytes, a reviewed browser-only
filesystem delta and unchanged backend, dependencies and runtime container configuration.
The resulting immutable image has separate operator provenance and is not
GitHub-attested. It cannot be passed off as an ordinary release.

Follow the [maintenance qualification](hosted-pilot.md#blotter-browser-maintenance-d455),
including independent review, isolated checks, the installed operation lock and
baseline guards, drained promotion of every worker, truthful private receipts and
explicit recovery. No schema or business-data migration is included. The updater
stays stopped until a compatible attested release is explicitly reconciled.
This does not authorize other maintenance changes or establish a new release
automation framework.

## D456 — Restore the Physical Operations directory boundary

The Physical Operations page has native delivery consumers for physical gas,
crude and LNG. Its directory reads those products only. Operating rights,
certificate forwards, heat-rate calls and gas storage remain in the complete
Blotter position facts and retain their existing product workspaces. Their
metadata and permissions must not become dependencies of this delivery directory.
Selection occurs at the managed reader boundary, before pagination; filtering
an already read mixed result would retain unrelated failure dependencies.
Current authorization, retained knowledge, exact booking metadata and missing
supported-source refusals keep their existing contracts.

For this repair only, D135 permits an operator backport on the installed D455
maintenance source without adopting intervening migrations. D455's browser-only
exception is otherwise unchanged. The exact backport requires full CI and the
corresponding repair and decision must be reviewed and merged into the protected
branch. Reproduce the original API assembly and symbols with the pinned SDK,
locked dependencies and original build metadata before building the correction.
Update both shipped copies of that assembly and its matching symbols, including
the worker's copy. Every other executable, dependency, browser asset, runtime
configuration and schema file remains byte-identical to the installed image.
Only the image labels identifying source revision, maintenance base, contract
and operator provenance may change; executable runtime settings remain exact.

The immutable image derives from the installed D455 image and retains the
original attestation and intervening operator receipt chain. Record the exact
source, toolchain, file and image digests privately; the new image is
operator-qualified, not GitHub-attested. Independent review, isolated artifact
qualification, installed lock and baseline checks, drained API/worker promotion,
explicit recovery and updater suspension follow the
[backend maintenance procedure](hosted-pilot.md#physical-directory-maintenance-d456).
This exception includes no schema or business-data migration and authorizes no
other backend change or general maintenance release mechanism.

## D457 — Daily gas quantity elections and remaining swing value

Bind one right to an independent daily physical source and its fixed, linear
following payments. The holder can elect any exact quantity within the daily
range that leaves a continuous feasible completion. Select the operating month
or the whole term. Each optional lower or upper total applies as entered
(`per_period_v1`) or multiplied by all retained days in the period
(`per_day_v1`). An optional count limits days differing from the reference.
Accepted off-grid amounts reserve their exact quantities. Future model choices
use the grid anchored at the daily minimum.

Each command identifies the held binding and all expected election heads.
Under the serialized publication gate, apply all same-instant decisions as a
batch and prove each touched period feasible at every effective-time boundary,
including later known revisions. Submission and effectiveness must meet the
gas day's commercial election deadline. The binding and the current
invocation's authorization bound apply through commit under the
[supported deferred-finalization protocol](storage-facility-operations.md#transaction-admission).
A replay returns the first outcome. Its receipt retains the original
authorization evidence, and the replay's own grant must remain valid through
commit. A withdrawal can leave a missed election at an elapsed deadline. Future
unelected days in that period become unassessed if a total or count couples them.
Independent periods remain assessable and recorded payments survive even when
their corresponding accrued amount becomes unknown.

Use positive point forwards and explicit monthly volatility for flexible days.
The common lognormal factor lets the holder choose at an observed price node
before its children are known. Under `swing_trinomial_6h_unit_reference_v2`,
normalize physical and fixed rewards to one native unit of daily reference
quantity before rounding each half-even to 18 places. Use ordered 30-place
continuation arithmetic on the six-hour grid. Round the stochastic root once,
add exact commercially forced and explicitly zero-volatility period values,
then apply the held reference quantity exactly once without further rounding.
Count the remaining joint value once alongside signed Side amounts and recorded
cash. The optimum on forwards is a separate comparison.

D433 storage proposals and the swing comparison share the exact layered search.
A storage proposal retains its rest move, public identity, tie order and
physical-plan evaluation. Booked storage PV continues to use the plan in force.
The valuation scope excludes previous-day and directional counts, ramps,
floating payments, nonpositive forwards and changing bases. The finite-grid
error and seasonal and annual resource limits have fixture-specific evidence.
See the [contract](physical-gas-side.md#daily-quantity-rights-d457) and
[qualification](verification.md#daily-gas-quantity-rights-d457).

## D458 — More memory and longer request limits for a hosted demo dataset

Decided 2026-11-26. A hosted demo dataset of about 209 trades, 65 curves and
4,236 market contracts needs more memory than the hosted API's 1 GiB and longer
requests than its 15-second ordinary deadline.

What was measured, and how. The whole load ran on a shared test host with .NET
held to two processors (`DOTNET_PROCESSOR_COUNT=2`) and no heap limit: all 110
phases, the 209 trades, every check, the measurement and the closing. Memory is
given in MiB. The application's peak resident memory (`VmHWM`) was 2,231 MiB,
reached in the risk runs, and no later phase raised it. Each restart of the
application starts the reading again: it read 216 MiB through the prices, about
1,051 MiB through the closes and definitions, 1,005 MiB in the trades, 1,397 MiB
through the surfaces and the first risk runs, then 1,493, 2,082 and 2,231 MiB in
the risk runs. The peak may slightly overstate one clean load, since some risk
items were sent again after 15-second cancellations. Earlier partial runs
emulated 1 GiB and 2 GiB containers with .NET heap hard limits of 768 MiB and
1,536 MiB on the same two processors. Under 768 MiB the peak reached 978 MiB
before the load stopped on the API's catch-all 500 (`preview_error`), whose
exception was not read. Under 1,536 MiB it reached 1,824 MiB a third of the way
through, before a cancelled request stopped it.

The same whole load's risk worker peaked at 1,003 MiB (`VmHWM` over its whole
life: the load, the second runs, every check, the measurement and the closing).
It ran with the runtime's own settings on six processors, not under the hosted
demo's limits. The hosted demo's risk worker runs under a host-level unit outside
this repository, with 1 GB of memory and one processor, so the measured peak is
at that limit. Raising it is an operator step on the host; this decision sets no
figure for it.

Even with no memory cap, the 15-second ordinary deadline cut requests the
loading tool sent directly. In the whole load, value-at-risk job submissions
(`portfolio/risk/{parametric,historical,monte-carlo}/jobs`) were answered in
12.7 to 14.8 s and 16 were cancelled at 15.0 s. History reads
(`portfolio/risk/history`) were answered in 11.1 to 14.8 s and 2 were cancelled.
One whole-firm Blotter read at the Europe close was cancelled at 15.0 s. Across
all runs, history reads were answered from 5.3 s and job submissions from 7.0 s.

The API container's memory limit, `mem_limit` in `deploy/compose.yaml`, rises
from 1 GiB to 3 GiB, 3,072 MiB. The resident peak of 2,231 MiB leaves 841 MiB of
the container. The process's memory outside the managed heap is at least
288 MiB, since it was 1,824 MiB resident under the 1,536 MiB heap limit. The
managed heap therefore reached at most about 1,943 MiB, below the 2,304 MiB heap
limit .NET sets by default inside a 3,072 MiB container (three quarters of it).
No runtime setting changes. The API's two processors and 128 processes, and the
database and collector limits, are unchanged. A deploy's candidate runs under
the rendered API's own memory, processor and process limits instead of a copy of
them in `tools/deploy_release.py`. The deployer refuses a Compose file whose API
does not state all three, and `tools/check_deployment.py` makes the same refusal
in CI. It checks the limits Docker records, memory and processes
exactly and processors to a thousandth. A candidate recorded under other limits
points at the host, not the release, so the deployer backs off without
quarantining the head and journals `HostResourceMismatch` with the differing
limits. A promoted API under other limits blocks the switch, and
recovery records the new image as active only once it runs under them. While a
candidate runs beside the serving API, the host needs memory for twice the API's
limit plus the database's and the collector's.

The request time limits stay host configuration; only their ceilings rise.
`requestSeconds` may be at most 29 s instead of 15 s. It is held below the
assistant runtime set's fixed 30-second admission deadline (`turns_v23`), which
must outlast an ask's request: at 30 s, a concurrent ask could end a turn as
`ask_incomplete` while the request that admitted it was still finishing. An
ordinary limit of 30 s or more needs a new runtime set with a longer admission
deadline and the migration that admits it; this decision makes neither.
`extendedRequestSeconds` may be at most 35 s instead of 20 s: the extended limit
asked for beside an ordinary 30 s, keeping the 5-second lead the extended reads
(`/api/ppa` and `/api/trading/position`) have in the example's 15 and 20 s.
Extended only has to cover ordinary, so a host may select less. The response
grace stays 1 to 5 s on top of each, and the gateway's read timeout still follows
the larger of 20 s and the extended limit plus its grace, so at most 40 s. The
example process limits, 15 s and 20 s, are unchanged.

The page keeps no ceiling on the budgets bootstrap serves; it requires positive
whole milliseconds with extended covering ordinary. Its one fixed request figure
is the wait for bootstrap and the example directory, which come before the served
budgets: 34 s, the longest ordinary budget the API can serve (29 s plus 5 s of
grace). `HostedConfigurationChecks` finds the API's ceilings by asking it and
requires the page's figure to cover them. The response channel's opening request
still gives up after 10 s on the page while it waits on the same session gate;
that remains open.

Which callers the ordinary limit binds: direct HTTP requests, such as the loading
tool's history reads, and every caller of the risk job submissions, which the page
sends as ordinary gated requests. The page reads history through the response
channel, whose own 60-second read limit does not change.

Everything bounded by the ordinary or extended deadline is now bounded by the
selected value:

- A sign-in's session gate. Every gated request, and the bootstrap of every window
  of that account, waits behind a slow gated request for up to the selected
  ordinary limit, or the extended one behind `trading/position` and PPA reads.
- The security epoch. Every request transaction holds `security.epoch`
  `FOR SHARE`, so sign-out and access revocations wait behind a slow request,
  a stalled Blotter stream (D268) included. Sign-out runs on the authenticator
  connection: a `Command Timeout` shorter than the selected limit answers it with
  an error while a slow request runs. The response channel's reads already hold
  the epoch for up to 60 s, so the epoch's longest wait is not new.
- Connections of the 8-connection application pool, asynchronous-read submission
  and a closing view's detachment.

This is capacity, not speed. On two processors the risk history reads, the risk
job submissions and a whole-firm Blotter read at a close stay as slow as
measured; a longer limit only stops them being cancelled. Making them faster is
an open performance item. Nothing takes effect until the operator follows
[hosted capacity](hosted-pilot.md#hosted-capacity-d458).

## D459 — Daily gas entry billing and bounded scope processing

Retain `gas_final_daily_fixed_cash_v1` and add the explicitly selected
`gas_final_daily_entry_cash_v1` for one fixed delivery payment, one physical
source and one completed native gas day. The latter consumes the payment's
retained share, daily band/shortfall and own dates. Apply held-basis thresholds,
share and quote multiplier once and round the complete daily cash once.
Corrections retain the existing rounded-total difference and explicit cause/due
contract. The native writer independently verifies the exact source and amount.
Exercise/swing-dependent payments and their governed sources refuse new ordinary
fixed billing; disjoint payments and accepted receipt acknowledgements remain.

Reconciliation compares exact contractual, manually scheduled and selected final
quantities for the same obligation/day/unit. Missing evidence is not zero. The
first automatic-original policy requires a complete exact match; differences
remain review items without changing final quantities or payment arithmetic.
The shared `gas.bill_daily` action reuses this producer and native cash owner.

Gas processing uses `gas_processing_instant_utc_v1`: an explicit UTC evaluation
instant on an explicit processing business date, independent of the older target
gas day. Its scheduled source has no financial close. Exact booked readers use
the selected visible trade head, retained schedules and original reference keys,
including after the catalogue's original effective period. D435's original input
cut, deadline, current authority and ephemeral runtime contexts still apply.
The existing fixed-offset gas booking boundary remains. Daylight-saving delivery
clocks need their own qualified booking and operating contract.

Use `gas_billing_scope_reassessment_v1` for recurring processing of an explicit
fixed book/date scope. Every cycle reassesses the complete scope, including late
old-day inputs and waiting evidence. An incremental certified change feed is not
required or implemented. This trades repeat read work for a complete bounded
enumeration with no unqualified change-source dependency. Limits are 64 books,
366 dates and eight occurrences per page, with explicit smaller dispatch limits.
The first scan admission supplies all continuation and child input coordinates.

Existing `automation.jobs/runs` own execution. Product enrollment revisions,
scope, cursor, assessments and child relationships have exact native keys; no
second queue, generic event log or persisted context store is introduced.
Discovery cannot create unrelated jobs or write financial/quantity facts.
Verified page results, child admission and cursor movement commit together with
the terminal discovery receipt. Financial children retain the existing atomic
effect/receipt/result boundary, semantic cash identity and owner/service limits.
Owner quota backpressure preserves undispatched work. Recurrence preserves the
cycle's original due-time phase; updates cancel affected pending children.

Jobs requires explicit policies and preview before once/recurring enrollment.
Reports distinguish assessments, proposals and distinct native determinations,
including after child replay. Corrections remain manual/reviewed. Indexed,
monthly, multisource, receipt/fuel and right-dependent billing, invoices,
accounting and automatic correction policy remain separate consumers.
See [the contract](gas-cash-billing.md) and
[qualification](verification.md#daily-gas-billing-and-processing-d459).

## D460 — Installed roles read, record and set up REC inventory and owned gas

Decided by the owner on 2026-11-26. Migration 0344 created `ReadRecInventory`,
`RecordRecInventory` and `ConfigureRecInventory` and granted them to no role.
Migration 0265 created `ReadGasOwnedHoldings`, `RecordGasOwnedHoldings` and
`ConfigureGasOwnedHoldings`. The agent-only Gas lifecycle operator role held the
first two (migration 0305) and no role held the third. An agent acts only within
what its delegating person also holds (D401). On an installation no person could
therefore read, record or set up REC inventory or owned gas, and neither could
an agent: owned title, park and loan and the customer side of park custody were
out of everyone's reach. Only the local preview and the checks could use them,
by granting themselves the permissions. Operating facilities had the same gap
until D444.

Migration 0411 installs all six:

- `ReadRecInventory` and `ReadGasOwnedHoldings`: every human role that reads
  trades, which are Trader, Risk analyst, Facility operations, Facility
  operating limits, Gas delivery operations, Gas service setup, Contracts
  administration, Counterparty credit, Trade confirmations and Trade supervisor.
- `RecordRecInventory`: Facility operations.
- `ConfigureRecInventory`: Contracts administration.
- `RecordGasOwnedHoldings`: Gas delivery operations and Gas service setup.
- `ConfigureGasOwnedHoldings`: Gas service setup.

The owned gas read is this wide because a park and loan agreement is a trade.
Every read of one passes `security.gas_park_loan_authority`, which requires
`ReadGasOwnedHoldings`. A trade reader without it is refused the whole Blotter
and position read of a book that holds such an agreement (`gas_owned_denied`),
not only the agreement. Giving the read to every trade-reading human role means
that booking the first agreement changes nothing in another person's reads. The
REC read goes to the same ten roles. It could be narrower, since no other read
depends on it.

Recording and setup go to named operating roles and not to Trader. Contracts
administration sets up REC accounts and transfer destinations because that form
lists legal entities and counterparties only to a holder of `ReadTradeParties`,
which the facility roles do not hold. Facility operations records REC evidence.
Gas service setup also holds the gas record permission because every owned gas
write, setup included, passes `security.require_gas_owned_write`, which requires
it.

What each role can then do:

- Every trade-reading human role reads REC accounts, holdings and history, sees
  gas rows on Lifecycle and reads owned gas and park and loan agreements. A role
  that also reads gas operations reads the customer side of a custody agreement.
- Trader books a park and loan agreement and the customer side of a custody
  agreement. Both need `BookTrade` and the owned gas read. Trader records and
  sets up nothing here.
- Risk analyst selects the pricing policy that includes independent gas
  holdings, so a book that holds owned gas can be valued and risked whole.
- Facility operations records REC evidence: receipts, reservations, releases
  and transfers. A retirement names a beneficiary, and the page lists legal
  entities and counterparties only to a holder of `ReadTradeParties`. A person
  who holds Facility operations alone is therefore offered no beneficiary and
  records a retirement on the page only with a second role that reads trade
  parties; the native operation accepts the retirement from that person.
  Whether Facility operations should be offered beneficiaries is not decided
  here.
- Contracts administration sets up REC accounts and transfer destinations.
- Gas delivery operations records the owned gas actions: title, reservation,
  delivery, loss, park and loan advances and returns, operator balances and the
  customer side of custody.
- Gas service setup sets up owned gas accounts, their action rules, inventory
  marks, projection settings and physical futures delivery settings, and saves
  gas action policies. Holding the record permission, it can also record the
  owned gas actions.

The owned gas read also satisfies the gates that already required it
elsewhere, none of which this decision changes. A lifecycle action on a future
or a listed option whose margin policy carries physical delivery terms requires
the read as well as the action's own permission (migration 0282). No person
could run those actions before. A holder of the read and of that permission now
can: Trader for the option actions, which need `BookTrade`, and Trader, Gas
delivery operations and Trade supervisor for futures margin, which needs
`AmendTrade`. The final delivery step still needs the record permission.

The grant follows the role, whoever holds it. A service account that holds Risk
analyst, such as the one a scheduled risk run acts as, now reads both, as D444
noted for operating rights.

Unchanged. Viewer, Market data editor, Market data approver, Access
administrator and Assistant prompt editor read no trades and are granted
nothing. The agent-only roles are unchanged: Agent reader and Swap settlement
operator hold none of the six, and Gas lifecycle operator keeps the two it held.
A read the assistant makes under its own agent role, such as its trade-reading
tool, is therefore refused over a scope that holds a park and loan agreement
(`gas_owned_denied`), which an installed Trader can now book; a workspace page
operation runs under the asking person's authority and reads what that person
reads. An agent still needs a delegating person who holds the permissions. As
installed, that is now a person who holds Gas delivery operations or Gas service
setup together with a role that may use agents and delegate: Trader, Risk
analyst or Market data editor. No single installed role does both.
A whole-book P&L run over a book that holds owned gas is still refused for every
reader (D452). Binding an automatic action policy still needs `RunJobs`, which
neither gas role holds. No single role both books and reads a custody agreement:
Trader does not read gas operations. No new role is added, an account still
holds at most six roles, and no permission gates anything it did not gate
before. The migration assigns no role to any person, keeps a grant an
installation already made and stops before granting anything if one of the ten
roles is missing. A role an installation added by hand is not changed; if it
reads trades, its holders meet the refusal above until the installation grants
it the reads.

Custody keeps a narrower read, and this decision does not widen it. Every read
of a custody agreement passes `security.gas_park_custody_authority`, which
requires `ReadGasOperations`; only Gas delivery operations and Gas service setup
hold it. Booking one needs `BookTrade` and, on the customer side, the owned gas
read. A Trader can therefore book an agreement the Trader cannot read. From
then on the Blotter and position reads of that book call the custody directory
and are refused (`access_denied`) to every role without `ReadGasOperations`,
the booking Trader included. That is the outcome the wide owned gas read avoids
for park and loan. The gate predates this decision, and a Trader could already
book the provider side; the owned gas read makes the customer side reachable as
well. Whether the gas operations read should widen in the same way, or custody
booking should move to a role that reads it, is not decided here.

The local preview no longer grants its Trader the REC permissions. It gains a
demo operator who holds Facility operations, Facility operating limits, Gas
delivery operations, Gas service setup and Contracts administration. The REC
inventory storage check, the REC HTTP check and the structured trading browser
scenario act as installed roles, and the checks of a person or worker without
the owned gas read give that identity a role made in the check. The standalone
checks of owned gas mechanics still grant the three owned gas permissions, in
their own disposable database, to every role that holds `AmendTrade`. They test
the mechanics, not who holds what, and converting them is a separate cleanup.

A later human role that reads trades needs both reads. The REC inventory storage
check compares the human roles that read trades with the holders of each read.
The inventory access HTTP check runs thirteen installed roles, each as one
person, against the REC directory, account read, command outcome, account and
destination setup and evidence routes, and against the owned gas read, setup
choices, evidence, account setup with a manual action rule, the positions of a
book that holds a park and loan agreement and the risk setup. Access
administrator and Assistant prompt editor read no market data and are covered by
the storage check's holder sets. The park custody routes, `/lifecycle/execute`
and futures delivery configuration have no route assertion of their own.

The cost. Hosted provisioning gives its owner six roles, the most one account
may hold, and none of the four that record or set up. The owner reads both areas
and can take one of the four by giving up a role.

Rejected. Trader records and sets up as well: the hosted owner and a one-person
desk could then do everything with roles already held, but a trader could book a
sale and record its transfer; the owner declined it. The reads for the operating
roles only: a park and loan agreement in a book would refuse that book's Blotter
and position reads to every other trade reader, the narrowing D444 rejected for
operating rights. New roles for REC and gas inventory: no person would hold them
at installation, and the six-role limit makes them hard to add, as D444 found
for a new setup role.

## D461 — Scheduling lists one desk at a time

Decided by the owner on 2026-11-27. The Scheduling sidebar group shows the
entries of one desk: Gas, Power, Crude or LNG. Gas lists Gas day position, Trade
deliveries, Nominations & transport and Storage & allocations. Power lists REC
inventory. Crude lists Trade deliveries and Receipts & dispatches. LNG lists
Cargoes. A switcher offers each desk that has an entry the account can open.
Lifecycle and Operating facilities are Trading pages. This amends the page list
of D367.

The entries are views of the existing Facilities and Physical operations pages.
Facilities' nine sections are grouped into four views and renamed as tabs:
Nominations, Route plans, Capacity, Allocations, Physical activity, Trades and
volumes and Definitions. Physical operations is named Trade deliveries, and
Cargoes on the LNG desk. Page identifiers, addresses, permissions, assistant
page names and reports, and every write are unchanged. Each sidebar entry is
listed under the permissions its sections already required.

`physical/operations/directory` accepts an optional `desk` of `gas`, `crude` or
`lng` and returns that desk's trades. A request without a desk returns every
physical trade as before. Another value is refused with `position_desk`. The
browser does not filter trades. A desk's read reads that desk's trades alone, so
it does not fail when another desk's booking metadata cannot be read; the
request without a desk still refuses in that case.

Moving between entries, sections or desks goes through the existing leave guard
of what is left. A desk chosen in the switcher takes effect once the page has
moved: the desk or view is set by the navigation that moves the page, so a
question still open for another choice cannot take it, and a refused leave
leaves nothing behind. While a physical request is unconfirmed, Trade deliveries
stays on that request's desk until it is checked or retried. Another desk still
opens on an entry of its own that is not Trade deliveries, and an exact delivery
link to another desk's trade is refused with the reason before its page is left.
A section the
account may not open gives way to another tab of the same view. On reload the
desk is restored and Facilities opens on a view of that desk. A walkthrough step
that goes to an entry of another desk points at that desk's control. With the
sidebar collapsed the switcher is not drawn; expand it to change desk.

This does not add the link from a gas day position row to its delivery work,
rename the gas delivery stages, read a crude position across trades, restore
Trades and volumes or the position view on back-navigation, or let an
installation choose its desks. The gas and power product scope and the
installation's enabled desks are proposed separately and are not decided here.

## D462 — Show planned Scheduling workflows by desk

Each Scheduling page offers a collapsed Planned workflows panel for the desk
shown. It describes missing workflows, labels each TBD and gives a contributor
a starting point. Crude lists cargo parcels and liftings, pipeline movements,
tank inventory and blending across trades, voyages and freight, time charters,
laytime and demurrage, and rail and truck movements. LNG lists cargo actuals and
reconciliation, terminal operations and the three shipping areas. Gas lists
pipeline connections and storage statements. Power lists schedules and dispatch
and transmission scheduling. The installer and contributor contract is recorded
in the [Scheduling roadmap](scheduling-roadmap.md).

These are descriptions of unimplemented workflows, with no committed delivery
dates. They are not pages, disabled operations or installation capabilities.
Opening the panel performs no business read or write. It follows the desk only
after the existing guarded navigation changes the view, and is hidden outside
Scheduling or when access to the page ends. Existing page identifiers,
permissions, assistant operations and financial behavior are unchanged.

This extends D461's presentation. The generic Additional workflows line is
replaced by the desk's explicit gaps. The four desk controls fit one row and
Scheduling labels wrap rather than truncate. On a phone the menu closes before
the chosen entry handles its click, preserving a leave question's focus and
keyboard cancellation. It does not implement marine
operations, a pipeline movement ledger, a crude position across trades, power
scheduling or a setting to enable desks. Each such operation still needs its
own supported contract, synthetic acceptance examples and qualification.

## D463 — The schema fingerprint covers the dumped schema, not the dump's versions

Decided by the owner on 2026-11-27. The updater admits a release only when the
fingerprint of the database's `pg_dump --schema-only` output equals the
operator's recorded `schemaSha256` (D135). The dump's header names the server
version and the `pg_dump` version. Moving a fully migrated disposable database
from the pinned 18.6 image to the 18.7 image changed those two lines and the
dump's random `\restrict` key, and nothing else. The key was already left out,
so the two version lines alone changed the fingerprint. A database patch
release therefore quarantined every head until the operator recorded the
fingerprint again, although the schema was the same.

The fingerprint is now the SHA-256 of the schema between the header and the
closing key. The whole dump must have the form `pg_dump` writes: its banner,
one `\restrict` key, the two version lines, the schema, and the same key
closing the dump. The key and the version lines are left out only in those
positions. The same text anywhere inside the schema is hashed, because there it
can be part of an object's definition. The earlier function removed every line
that began with `\restrict` or `\unrestrict`, so such a line in a function body
could change without changing the fingerprint; it no longer can.

A dump in any other form is refused with a release error: an empty or
truncated dump, text before the header or after the closing key, a missing
line, or another key at the end. This applies when the fingerprint is recorded
as much as when it is checked, so a baseline cannot be taken from a form whose
versions are still hashed. The system identifier, commit timestamp tracking,
UTC setting, migration inventory and Compose hash are checked as before.

A patch release that changes only the header no longer changes the
fingerprint. One that changes the dumped schema's text, or the dump's form,
still stops for operator review. The updater has no other check of the
database's release: the Compose hash covers the installed file, and the
database container is the operator's to recreate (see
[Historical database patch qualification](hosted-pilot.md#historical-database-patch-qualification-postgresql-186-to-187)).
Another major release needs another data directory, whose system identifier
differs from the baseline's; that path was not exercised for this decision.

A `schemaSha256` recorded by an earlier `deploy_release.py` matches no dump
under this one. The installed deployer is never replaced by a release, so the
operator who installs this one records the fingerprint again in the same step,
with the timer stopped. Until then a poll quarantines the head it tries, and
`--recover` refuses.

Rejected: accepting a fingerprint in either form, which keeps the
version-dependent comparison alive inside an admission gate; removing every line
that reads like a version line or a key, which hides text inside definitions;
hashing an unrecognized dump whole, which lets a baseline be recorded from it
silently; and normalizing more of the dump, for which no difference has been
observed.

## D464 — Final daily billing of index-priced gas payments

Policies selected by the owner on 2026-11-27, with point publications added on
2026-11-28: named daily and named monthly indexes and point publications; one
determination for each payment and gas day, rounded once; a
corrected fixing billed as a reviewed correction with its own cause.

Add the explicitly selected `gas_final_daily_indexed_cash_v1`. It bills one
completed gas day of an `indexed_consideration` delivery payment stated on
`named_index_daily_v1`, `named_index_monthly_v1` or `point_publications_v1`: the
taken final quantity,
times the retained share, times the final fixing plus the booked spread, times
the quote multiplier and direction, rounded once to the currency's minor unit,
ties to even. Share, daily band or shortfall and payment dates are consumed as
D459's entry profile consumes them. The original is due at the retained
`next_month_day_utc_v1` instant. Each payment has one family of profiles: the
fixed profiles refuse an indexed payment and this profile a fixed one.

The fixing is selected under `final_fixing_head_v1`. The payment day's retained
fixing binding names the exact series and source. Of their `index_fixing`
observations observed between the fixing instant and the billing instant, and
known within the operation's market prefix and knowledge cutoff, the one with
no such successor is the head. It must be alone and final; otherwise the day
refuses with `gas_billing_fixing`. No close, pin, mark or forecast selects or
replaces it. A snapshot's selection of observations for valuation therefore does
not choose the billed fixing; the knowledge cutoff does.

The determination retains the observation by foreign key. A determination is
unique for each pair of quantity source and fixing; a fixed determination has no
fixing and keeps one determination for each quantity source. The determine
request names the reviewed fixing beside the reviewed quantity source, required
for this profile and refused for the others. The native writer selects the head
itself, requires it to be the reviewed observation and checks the exact amount by
cross-multiplication before the rounding.

A changed quantity source takes `late_actuals`, `quantity_correction` or
`allocation_correction`, whether or not the fixing also changed. The same
quantity source with a newer fixing takes `index_fixing_correction`. Either cause
on the other case refuses. Nothing is restated automatically.

Scheduled daily processing does not bill an indexed payment: its request names
no fixing, the daily billing action refuses the profile, and a scope keeps
reporting such a payment as terms it does not bill.

Rejected. Using the valuation's accrued amount as the bill: it follows the
membership's quantity policy and the selected snapshot's pins, and D360 states it
is not a bill. Requiring a market close: D459 gave billing its own processing
clock. Freezing the first fixing: a bill on a corrected price would stay wrong
until a successor profile existed. One bill for each delivery month: a different
rounding contract with its own rules for incomplete months.

Point publications price from the same retained fixing: the location's dated
periods selected each day's index at booking, and the payment row kept it. They
were first left out on a mistaken reading that they used another source.

A monthly bill or invoice, automatic indexed billing, right-dependent payments,
a list of billed days whose fixing was later corrected and reconciliation with
accrued value remain separate consumers. See
[the design](superpowers/specs/2026-11-27-indexed-gas-billing-design.md) and
[the contract](gas-cash-billing.md#indexed-profile-d464).

## D465 — A monthly gas bill is a document over one trade's daily determinations

Policies selected by the owner on 2026-11-28: a document's amounts are the sums
of its daily determinations; one trade and one delivery month, gross; a bill is
issued only for a complete month; a determination made after the bill goes on a
linked adjustment note.

A bill covers every final daily determination of one trade and calendar month
of gas days under the explicitly selected, retained scope policy
`gas_trade_month_gross_v1`. A line is one determination and carries its
contribution. A determination is on at most one document, so issuing creates no
second payable. Nothing is rounded again. Payments we pay and payments we
receive are totalled separately in their booked direction and never netted.

The month is complete when every retained gas day that each billable payment
covers has a determination. A billable payment is one final billing can
determine. Every other payment is named as not covered, with its reason, on
each read. Ordinal one is the bill; each later ordinal is an adjustment note
over the determinations no document yet carries. Documents and lines are
immutable. The native writer assembles the document itself under the
operation's context and requires it to equal the reviewed one. A request names
what it reviewed by a digest of the document's determinations, so a fresh
request is answered with an existing document only when that document has
exactly those lines. Issuing is a reviewed operation; a scheduled run cannot
issue.

Rejected. One once-rounded monthly total: D464 chose daily rounding, and a
second amount for the same obligation needs a rule for which one is payable.
Void and reissue, as crude invoices do: the accounting boundary records a
correction as a separate credit linked to the invoice, and voiding is ordered
against recorded payments. A partial bill for an incomplete month: several
documents for a month need ordering rules of their own. A bill for each
counterparty and month, or a netted amount, as a per-bill option: scope and
netting are terms of the agreement with the counterparty and need a typed
election there.

Counterparty-level bills, netting, a rendered or exported document, numbering,
matching recorded payments, billing an amended trade and accounting remain
separate consumers. The Billing & corrections tab reviews and issues these
documents; it draws the reads and computes no amount. See
[the design](superpowers/specs/2026-11-28-gas-monthly-bill-design.md) and
[the contract](gas-monthly-bills.md).

## D466 — Assistant operations resolve in routing's collection of the application's routes

The owner asked on 2026-11-27 for the assistant's route rebuilding to be removed;
the mechanism below is the maintainer's choice.

D328 gave full discovery one read-local snapshot of route metadata. The adapter
still read the application's grouped route sources for every other resolution:
once to invoke an operation and again to validate its input. Each such read
builds every route. An approval therefore built all 518 routes twice, about three
seconds on an idle four-core container, before its command transaction began;
the database work of an approval is about 70 ms. Each assistant read paid the
same kind of cost.

The adapter now resolves operations in routing's application-wide collection of
endpoints. Routing builds that collection on its first read, from the same route
sources the router matches, and again only when a route source changes. It is a
second table beside the router's own, so an invoked operation runs an equivalent
endpoint (the same pattern, metadata, filters and handler), not the router's
object. D328's read-local snapshot in discovery remains and no longer costs a
rebuild. This supersedes D328's sentence that later reads obtain freshly built
endpoints.

Limits. The first resolution after a start still builds every route once. The
collection is empty until the host starts; an operation resolved then would be
refused as unavailable, and no assistant operation runs before a request. Routes
mapped after the host starts are not seen, by this collection or by the router;
the application maps none. The managed D328 check injects its own route source,
so it now shows only that the adapter caches nothing of the source it is given.
The application's own choice of source is exercised by the workspace HTTP checks,
which do not bound its cost.

Unchanged: the closed operation catalog, exact path-and-method resolution, the
refusal of an operation with no route, current permissions on every read, the
guards before and after an approved command, retained contexts, read and turn
limits. The adapter keeps no cache of its own, and neither authority nor business
data is cached. There is no new tool, result shape, grant, runtime version or
migration.

Rejected. A snapshot owned by the adapter: it is constructed while routes are
still being mapped, so it would need its own rule for when the table is complete
and for keeping it current, which routing already has. One snapshot per invoked
operation: it halves the rebuild and keeps the rest. Building the collection
when the host starts: no supported consumer needs the first call's cost removed.

## D467 — People send issue reports to the installation's tracker

Requested by the owner on 2026-11-27: the application should be able to file an
issue on the project's public tracker, with an administrator choosing whether a
submission is reviewed or automatic. This decision covers the first part and
names what it leaves open. [Issue reports](issue-reports.md) is the contract.

Decided:

- The feature is called an issue report. "Ticket" already names the deal ticket.
- Submission is a native operation for a signed-in person acting for
  themselves. It is off until an access administrator saves a policy revision:
  `disabled`, or `review_required` with an explicit daily limit per person.
  Nothing is assumed from an absent policy (migration 0414).
- The tracker connection is private installation configuration naming one
  repository and one GitHub App. No request, person, model or workspace
  administrator selects a repository. The app's token is requested per exchange,
  limited to issues in that repository, and never retained.
- A request is retained once per person and request identity (D238). Dispatch is
  admitted once, in its own commit, under the permission and policy current at
  that moment. An outcome the tracker did not confirm is `uncertain`. Nothing is
  sent again without the person's explicit resend, and a resend looks for the
  report's marker before creating.
- The six human role templates hold `SubmitIssueReports`; Access administrator
  holds `ManageIssueReporting`; the agent reader role holds neither.

Not decided, and not built:

- `automatic` submission by an agent. It would be the first effect an agent
  executes without a person's authorization (D240, D284), and which content it
  may send to a public tracker is unresolved. The policy accepts no such mode.
- The hosted installation's wiring for the tracker connection.

The assistant and the browser were added under the same decision. The assistant
drafts a report as an ordinary approval-required command in its operation
catalog, and the person authorizes the exact text (D284); it gains no way to
submit, to name a repository, or to look up, resend or abandon a report. People
reach the same operations through a dialog available on every page, and the
policy through Users & access.

Rejected for this part: a GitHub credential stored per workspace in the
database, which a workspace administrator could point at any repository; a
prefilled tracker form as the submission path, which gives the application no
receipt; and a worker-dispatched queue, which adds a second process and lease
before one synchronous exchange has shown a need for it.

Local verification is listed in the contract. It uses a loopback synthetic
tracker; no real tracker or hosted installation is qualified by it.

## D468 — Page reports identify the displayed view and state their observation source

2026-11-28. [Page identity and observation](assistant-workspace.md#page-identity-and-observation-d468)
corrects the existing assistant reporting contract without changing financial
policy or business authority. A workspace read echoes selection only when it
belongs to the requested page; an unobserved destination has no selection.
Digest results distinguish data projections, control metadata and identity-only
coverage, and identify the question as their page-state source.

Gas day position, Trades and volumes and Curve definitions receive distinct
identity-only reports and prompt scopes (migration 0415). Date rules uses its
existing reader. Physical reports preserve the explicitly selected gas/crude/LNG
desk; absence on an older report stays unspecified. Failed refreshes clear
reported selection as they clear the page. Back restores the named Facilities
section or explicit physical desk and refuses incompatible retained requests
before changing context.

The question's page report remains immutable. Its native reads still enforce
current authority and the turn's explicit financial context; an HTML marker or
browser notification establishes neither data authority nor financial freshness.
Live action receipts, composed physical page reads and release-bound application
help remain P45 work. Browser and Python research is deferred. Synthetic
qualification does not establish installation readiness.

## D469 — PostgreSQL 19 preserves explicit catalog lineage through an admitted copy upgrade

Stock PostgreSQL 19.0 is the selected fresh-installation and CI database. An
existing 18 installation needs a separately qualified major upgrade: native
`pg_upgrade` changes physical system identity and discards commit timestamps.
Neither an image swap nor rewriting retained source fields satisfies historical
replay.

Existing catalogs keep their original source tuple. Private immutable upgrade
proofs bind it to one verified physical successor and retain exact full-XID
commit times from native metadata or existing exact immutable receipts. Current
authority and ordinary certification remain mandatory. New catalogs use the
successor's native identity. Schema, all persistent rows, sequence allocators,
transaction evidence and the selected proof must be verified before admission.
Preparation attempts have explicit request IDs, so an aborted attempt can remain
immutable while a later attempt seals new source writes.

This changes source-identity admission only for the explicit 18-to-19 transition.
It introduces no guessed knowledge time, publication recertification bypass,
financial fallback, retained-input rewrite or automatic failover. The deployment
operator still verifies the current physical system identity independently.
Other major transitions and recovery timelines remain separate decisions.
See the [contract, operator sequence and qualification](postgresql-upgrade.md).

## D470 — A running physical gas trade is amended from an effective gas day forward

Policies selected by the owner on 2026-11-28: new terms take effect from any gas
day that has not started; trades with recorded daily quantities, daily cash
determinations and monthly bills can be amended, and every other recorded fact
refuses the amendment by name. The first increment delivers this for daily
quantities; until billing reads bindings, a billed trade refuses the amendment.

A gas trade revision holds one or more bindings: an instrument and the half-open
range of gas days it governs. A revision that names no effective day has one
binding, its instrument, over every day. Under
`running_gas_composition_forward_v1` an amendment names an effective gas day and
states the complete terms from it. The new revision keeps each earlier binding
cut at that day, drops any that would govern no day, and adds its own instrument
from it on. The bindings follow from the revision row, as delivery obligations
do. Nothing recorded is moved, copied or re-proved: a delivered day stays under
the instrument it was booked and recorded under, so a late correction of it is
recorded there too.

The effective day has not started on any retained physical side's own clock,
follows a retained day without a gap, and is the first day of the stated terms.
Every physical side still running at it is stated again to at least its own end;
ending one earlier is a termination. The book, legal entity and counterparty do
not change, because delivered days stay with the parties they were delivered
under. The amendment refuses a trade with a quantity recorded on or after the
effective day, a payment, delivery operations, facility or transport links, an
exercise or quantity right, an imbalance cash-out, a charge whose period holds
the effective day, or a cash determination or bill.

Each binding is a position of the trade, loaded under the revision that booked
its instrument and valued over the days it governs. A payment over several days
contributes the share its governed days bear to all of them; the lifecycle
already requires equal daily contract quantities for such a payment, so the
share is exact. Complementary bindings add up to the whole.

Until they read bindings, daily billing, recorded payments and monthly bills
refuse a trade with more than one binding, billing discovery leaves such a trade
out of its page and names it, and a read that names a trade and no binding
refuses one. Automatic daily billing therefore does not bill an amended trade.
A whole replacement of a trade that retains earlier terms refuses.

Rejected. One whole-term replacement instrument with started days proved equal
and facts followed by lineage, as running swaps do: gas facts are keyed by
obligation and instrument, so each family of facts would need its own rule for a
history across two obligations, and a late correction of an old day would be
recorded under terms it was not delivered under. Copying facts onto the new
instrument: recorded facts are immutable and chained. See
[the design](superpowers/specs/2026-11-28-running-gas-amendment-design.md).

## D471 — Daily gas billing and monthly bills read the binding that governs each gas day

Extends D470. A daily claim is still named by its payment slot and gas day. The
binding of the head revision whose coverage holds the day resolves it: its
instrument supplies the payment's terms, obligation and fixing, and the quantity
of the revision that booked that instrument is the held quantity. Slots number
each instrument's own payments, so nothing labels or selects a payment by its
slot alone. Coverages never share a day, so a determination's chain, keyed by
trade, slot and day, stays with one binding; a correction of a retained day is
recorded under the instrument it was first determined under.

A determination's reference to its trade revision names a binding of that
revision rather than the revision's own instrument. Every existing row already
names one, through the single binding each earlier revision received. A monthly
bill's claim is its binding, slot and day: the bill expects each binding's
billable payment days inside its coverage, a determination completes only its
own binding's day, and a month holding a determination outside those days
refuses (`gas_bill_revision`).

A trade with cash determinations or bills can now be amended. The amendment
refuses with `gas_amendment_billed` when a determination exists for a gas day on
or after the effective day; that refusal precedes the one for the quantity the
determination was made from. The billing writer takes the catalog write lock the
composition and quantity writers hold, so an amendment and a determination
cannot pass each other between reading the head and writing.

Unchanged, each a refusal by name: recorded payments name an occurrence of one
instrument's schedule and have no operation that names a binding; scheduled and
dispatched lifecycle billing refuse a head with more than one binding, and the
billing worklist leaves such a trade out of its page, so an amended trade is
billed from its billing panel.

A billing preview or lifecycle review made before migration 0418 is stale after
it: the reviewed payment now states its binding and coverage.

## D472 — The deal ticket amends a running gas trade from an effective day it states

Extends D470. The ticket's amend action names the amendment it offers. While
nothing has started and nothing is recorded, it is the whole replacement
(`future_gas_composition_replace_v1`). Once a day has started, a quantity is
recorded, or earlier terms are kept, it is the running amendment
(`running_gas_composition_forward_v1`): the ticket asks for the effective gas
day and sends it with the stated terms. The ticket never chooses the day.

Eligibility asks the running refusal with no day (migration 0419). It answers
the refusals that do not depend on a day, then probes the latest day any
stated terms could start: the day after the last retained day. The started,
gap, determination and quantity refusals are least restrictive there; a
charge whose period holds the day is passed over, since an earlier day could
avoid it. If the probe has started, or the trade has no physical day, the
action refuses with `gas_amendment_ended`; otherwise it offers the amendment.
A stated day is judged exactly as before, and refusals that depend on it are
given when it is previewed. A binding that keeps earlier terms is not amended
by itself: its action refuses with `gas_amendment_kept`, and the trade is
amended from its latest terms.

The ticket read lists every binding of the revision with its coverage. In a
running amendment the ticket shows, read-only, the gas days each binding keeps
and, once a day is stated, the days the stated terms take from it. A day
entered in a binding's ticket is recorded under that binding.

A binding that governs part of its instrument draws its schedule over the days
it governs. A day cell or payment window inside its coverage is shown; one
outside is not the binding's. A payment window that crosses the coverage's edge
is not split for display, because a view never infers a share; the schedule
refuses by name and the valuation is unchanged. In Physical operations each
binding is its own row, and its Delivery tab reads that binding's days.

## D473 — Monthly assessment crude purchases retain receipt-based cash corrections

The selected bounded purchase composes an owned physical crude Side, a concrete
monthly assessment consideration Side and an optional independently signed fixed
fee. The Trade applies its external standard-volume quantity once. Each booked
physical membership owns its delivery schedule. Exact units, grade, custody,
parties, quote, calendar, captured publication clock and source objects are
database relationships, with no inferred conversion or financial fallback.

Consideration uses the equally weighted arithmetic mean of one exact direct
assessment series over the selected month's eligible publication dates, plus
an explicit signed differential. Each future publication has an independently
selected forecast source. Due publications require one terminal visible final
head. Conflicts, missing observations and preliminary corrections refuse final
cash and due-actual pricing. Accepted historical evidence retains its exact pins.
Pre-delivery PV and generic scenario repricing reuse the inherited Side contract;
the existing in-term valuation boundary remains unchanged.

The booked provisional price and provisional/final due dates are explicit.
Receipt-specific determinations replace the prior exact entitlement without
consuming quantity twice. A component sequence rounds the cumulative exact
entitlement once to the currency's retained minor units, ties to even; each
contribution is the difference between successive rounded totals. Documents and
external cash allocations do not recalculate that entitlement. Zero or negative
prices can create credits and refunds, with original payments retained.

Credit application requires a reviewed explicit amount between two issued,
opposite-signed open obligations on the same trade, consideration membership and
currency. It cannot exceed either balance or record external cash. Ordinary
final settlement keeps its booked UTC payment date; corrections, refunds and
late final obligations require an entered due date. No automatic netting or
implicit reuse of a correction's due date is permitted.

The delivery sequence and qualification gates are recorded in the
[indexed crude contract](indexed-crude-cash.md). This decision records the
selected behavior and its bounded local implementation. The linked contract
records native, historical, concurrent, upgrade and browser qualification and
keeps LNG actuals/cash and in-term valuation as separate milestones.

## D474 — Price-index names belong to reference presentation

Decided 2026-11-28. Extend D164/D263 with a price-index name, using the same
scoped write/seal permissions, reviewed commit, immutable cloned reference
revision and item history. Each edit retains typed source and target index
foreign keys. Applying it proves unchanged economic fields and reference keys.
A name does not identify an index and need not be unique.

Index selectors and summaries read names for exact catalog/revision/code keys
under the request's authority and context. Current presentation can use the
applied display revision; historical presentation keeps original source
metadata. Names never replace calculation references or affect valuation inputs.
Category and global search match the applied name as literal text. UI labels
omit appended technical codes while links and submitted commands retain them.

Existing index rows acquire a nullable name without inferred backfill. Until an
explicit name is supplied, presentation formats the existing code readably;
this fallback is neither stored nor used to resolve a business reference.
Migration 0425 guards the replaced functions and preserves existing edit receipts. Qualification and
consumer coverage are recorded in [reference data](reference-data.md#price-index-names-d474).

## D475 — A recorded gas payment names the binding whose schedule it settles

Extends D470. Policies selected by the owner on 2026-11-29: a payment settles
only the days its binding keeps; a recorded payment does not block amending
from a later day unless the amendment would cut a paid period; that block may
be overridden by the Amend behind settlement permission (D442); this increment
is the database operation, with an API and screen later.

`security.record_gas_cash_payment` takes an optional `bindingId`: the
instrument of a binding of the head revision. A trade with one binding names
it by itself; one with several requires it (`gas_payment_binding`). The slot,
the occurrence numbers and the no-prepayment rule are that binding's, and an
occurrence wholly outside its coverage is not its (`gas_payment_occurrence`).
A payment's lineage is keyed by trade, instrument, slot and business key, so a
later revision stays with its binding and the same key on another binding is
another payment. Its reference to the trade revision names a binding of that
revision. Every existing payment already names one.

A payment is a recorded fact and is never apportioned. When a binding keeps
part of a paid occurrence, the payment settles the share it keeps; cash
beyond that share shows overpaid on that binding and is never moved to
another. The person recording a payment states its allocation; a suggested
split, if offered later, is a review aid that produces explicit allocations.

A running amendment refuses with `gas_amendment_paid`, for everyone, when a
payment settles an occurrence whose kept days all fall on or after the
effective day: that cash would settle nothing the trade still holds. It
refuses with `gas_amendment_payment_period` when a payment's kept days straddle the
effective day, unless the role holds Amend behind settlement; the payment
then stays with its binding and settles the days it keeps. Both read the latest
known revision of each payment, as valuation does, so revising a payment's
allocation lifts them. The same payment recorded again under a later trade
revision is the same fact (D238): the trade revision is not part of it.

Unchanged: the whole replacement refuses a payment on a charge, as before;
an imbalance cash-out settlement records its payment on the head's single
binding; no API or screen records payments yet.

## D476 — Gas payments are recorded through the API, against one binding at a time

Extends D475. `POST /api/gas/payments/record` records a payment through
`security.record_gas_cash_payment` under the Amend Trade permission, on working
data only, and always names the binding: the request carries `bindingId`
whether or not the trade holds one binding. A retried operation receives its
first outcome, through `security.gas_payment_status`; another payment under
the same operation conflicts (`gas_payment_conflict`, 409). `POST
/api/gas/payments/status` reads that outcome after a lost reply.

`POST /api/gas/payments/read` lists one binding's payment occurrences, from
its retained schedule, inside its coverage, with the currency and minor units
a payment uses and what the binding's recorded payments allocate to each, and
the latest revision of each recorded payment. It reads no market data: what is
still owed stays the valuation's, so a missing price never stops a payment from
being recorded. A payment is recorded at the working As of, which must be at or
after its paid instant (`gas_payment_later`). An imbalance cash-out is paid
through its settlement and is not offered for recording by hand.

The Cash tab of Physical operations shows a payments panel per binding. The
person recording a payment states its allocation. "Suggest split by days"
fills the inputs in proportion to the gas days each chosen occurrence holds of
the binding, in whole minor units with the remainder on the last; it records
nothing, and the allocation recorded is the one reviewed. Totals by trade or
by binding are views of these facts.

## D477 — Lifecycle billing reads the binding that governs each gas day

Extends D471. Policy selected by the owner on 2026-11-29: a scheduled billing
job created before an amendment keeps running for a gas day its terms still
govern; a job for a day the amendment moved to other terms is refused by name
(`gas_billing_binding_moved`), and discovery schedules that day under the
governing terms. Nothing bills a day under terms that no longer govern it.

The billing worklist and discovery read every binding of the head revision:
one member for each trade, payment slot and binding, over the gas days the
binding governs, ordered by the binding's first day. Coverages never share a
day, so (trade, slot, day) stays unique and the paging cursor keeps its form;
a member that runs out leaves its own last day as the cursor. `refusedTrades`
stays in the contract and is empty.

A billing occurrence names its binding: `gas_daily_billing_v2` hashes the
catalog, trade, binding instrument, slot and day. A new job names the latest
revision and this identity (`lifecycle_schedule_settings` otherwise); a job
saved under an earlier revision or the unbound `gas_daily_billing_v1` identity
keeps it, and its review offer names the identity it was saved with. A job
runs while its binding is a binding of its revision and governs its day in the
latest one. Billing is under the trade's latest terms: a job evaluated before
they were in force cannot bill under them and does not bill under the terms
they replaced, so it is refused by name (`gas_billing_revised`). The action a
job sends names the revision its pinned evaluation reads, which is then the
latest; nothing substitutes current terms for the ones the job read.

A dispatched child names the trade revision its day was assessed under, and a
later revision's assessment is another occurrence. A child refused because the
trade was revised therefore does not hold back the next scan, which dispatches
the day under the latest revision to the binding that governs it. An earlier
child still pending when that scan runs may run too; the day's determination
is recorded once and the other is refused. A dispatched action targets the
binding that governs its day (`gas_billing_conflict` otherwise), and a moved
day refuses that one target only. An assessment names a binding of its
revision, uses the quantity that binding holds and reads that binding's
determinations.

Billing states a day's contract through its own resolver,
`security.resolve_gas_billing_targets`, derived from the facility target
resolver: a day of a retained binding resolves against that binding, its
instrument, the quantity it holds and its coverage, and a trade with one
binding resolves exactly as before. The facility target resolver, and with it
facility choices, facility and route allocations and delivery operations, is
unchanged; delivery operations across bindings is later work.


## D478 — Bound initial Blotter streaming by the workbench read limit

The first Blotter valuation uses `POST /api/trading/workspace/stream`; subsequent
workspace reads can use D404's asynchronous response channel. The stream's
ordinary request deadline could cancel preparation before its first frame even
when the same valuation fit the asynchronous read budget.

The stream uses the existing 60-second workbench read limit. That bound includes
waiting for admission, preparation before `start`, valuation and final authority
revalidation. Bootstrap publishes `blotterStreamMilliseconds` as this limit plus
the installation's selected response grace. Both browser windows require and use
that metadata for the stream; ordinary and extended request budgets are unchanged.

The hosted gateway gives only this route, including the exchange prefix, a read
timeout of 60 seconds plus the selected response grace. It retains the ordinary
request body limit, structured size refusal, forwarding headers and unbuffered
response. An operator must render, validate and install this gateway configuration
before releasing the API and browser assets together. An image-only or browser-only
update does not qualify that hosted path.

Client disconnect still cancels the linked request. The stream retains its
current identity, permission, source and context checks, progressive frame grammar
and complete-result validation. There is no automatic retry, partial-result
success or financial fallback. This fixes inconsistent first-load deadlines;
it does not reduce calculation cost or qualify hosted workload capacity.

## D479 — Show booked position details while initial valuation runs

The initial trade view shows its existing, independently authorized position-facts
page while valuation is pending. This supersedes D276 only for booked facts;
streamed financial rows remain private until the complete result is validated.

The preview is a separate read-only table of at most 64 bindings, keyed by trade
and binding, with its displayed and whole-scope counts stated explicitly. It
contains booked details without financial placeholders, aggregates, filters,
selection or row actions. It never fetches every page or feeds export or risk.
Refreshes keep the prior complete report stale instead of replacing it with facts.

The preview retains its own certified context. A working valuation may capture
newer knowledge under the existing binding/revision checks; historical reads
require the identical retained context. The complete financial report replaces
the preview as a whole after all existing validation and amount formatting.

Denied authority and navigation discard the preview. Account, selection and
generation guards reject late facts and frames. An ordinary valuation failure
may retain independently authorized facts, explicitly stating that values are
unavailable. This improves time to visible booked details without changing
pricing, deadlines, permissions or the qualified calculation workload.

## D480 — Gas delivery operations act on one binding of an amended trade

Extends D470. Selected by the owner on 2026-11-29: delivery operations work on
each binding of an amended trade now; letting a trade that already has
operations be amended is separate work, and `gas_amendment_operational` still
refuses it.

An operation acts on its obligation's binding: the obligation a service names,
or the origin obligation of the account a nomination, statement, response,
application or imbalance agreement names. The binding is never inferred from a
date. A preview and a read may name the binding (`bindingId`); a named binding
that is not the obligation's refuses with `gas_operations_binding`, as does a
day the obligation's binding does not govern and service terms that run outside
it. A trade with one binding needs no `bindingId` and behaves as before.

The facility target of an obligation-day, shared by services, facility
allocations, route allocations and nomination batches, is the obligation's
binding of the head whose coverage holds the day, with the quantity of the
revision that booked its instrument. A facility or route allocation's
reference to its trade revision names a binding of that revision, as
determinations already do (D471). Facility choices label a target from its
trade revision, the facility ledger counts an allocation line on any binding of
its revision, and a trade's facility allocations are those of each binding of
its head on the days it governs. A read naming a binding states the balances of
that binding's accounts, and the Delivery tab's history shows that binding's
accounts, nominations, statements, agreements and their responses. A read names
one of the head's bindings: an unknown binding, or no binding on a trade with
several, refuses with `gas_operations_binding`. A retried fact that names
another binding than its own refuses rather than receiving the first outcome.
A service review refuses terms outside its binding before a hash is offered.
Authority over the obligation's trade is proved before a day outside its
binding is refused.

Visible on a trade with one binding: the Delivery tab always names its binding,
so its balances are those of the trade's own accounts rather than every account
visible in the state; a read that names no binding is unchanged. A request
naming an account or obligation of another trade now refuses with
`gas_quantity_binding`, or `gas_operations_binding`, where it refused with
`gas_operations_scope` or `gas_operations_service` before.

Not included: an account that a successor binding's obligation would reuse
under the same pipeline account reference still refuses
(`gas_operations_pool_continuity`); whether a new binding continues an existing
service account is a question for amending a trade with operations.

## D481 — Delivery operations carry across a running gas amendment

Extends D470 and D480. Selected by the owner on 2026-11-29 (the recommended
policies): only delivery operations dated on or after the effective day refuse
an amendment; the same pipeline account continues, held by the retained binding
to the day before the effective day and by the successor from it; plans before
the effective day stay, and a current plan on or after it refuses until it is
re-planned.

A request, balance statement or imbalance agreement of the trade's accounts for
a gas day on or after the effective day refuses with `gas_amendment_operations`:
it would be left on a binding that no longer governs its day, and these facts
are immutable. A current facility plan, a current facility adoption or a current
route allocation plan that allocates the trade such a day refuses with
`gas_amendment_planned`; replacing it with a plan that no longer allocates the
trade that day lifts the refusal, and once the amendment is made the day is
planned on the successor's obligation. Facility days, their targets and their
creating obligations are facility setup, not the trade's operations, and do not
refuse. Earlier operations and plans stay with the binding that keeps their day.
The writer reads every recorded fact; a pinned eligibility read reads those its
knowledge cutoff holds, as payments do (D475).

The amendment carries the trade's service accounts in its own transaction,
under the catalog write lock, once its revision has its bindings and
obligations. An account is carried when it has an obligation on a binding of
the earlier head that reaches the effective day: the one that holds the day, or
a later one the amendment drops. `trading.gas_service_continuations` records,
once for each account, the successor's obligation that states the same physical
side again, under the code that `require_gas_running_terms` already uses, and in
the same pool: the same reference catalog, pipeline, zone, point, product and
quantity unit as the account. The successor's unit is the one booking gives its
schedule, the quote of its curve at the valuation assignment's reference
version, which is the unit an operation source reads. The account, its service terms and their
validity are unchanged; no account is created. An account that cannot be
carried, because the successor does not state its side or states it in another
pool, stays where it is when its latest terms end before the effective day or
are inactive; when they are active into it, the amendment refuses with
`gas_amendment_service_pool`, since the account could act on no obligation for
those days and a pipeline account is never carried onto another pool.

An account acts, for a gas day, on whichever of its obligations has the binding
of the head that governs the day. Bindings of one revision do not overlap and
complementary bindings meet at the effective day, so the retained binding holds
the account to the day before it and the successor from it, with no gap and no
overlap. A later amendment from an earlier day, which drops a binding, is read
the same way. A day none of its obligations governs is its origin obligation's,
whose binding refuses it with `gas_operations_binding` (D480). Requests,
statements, imbalance agreements, their responses and applications, service
anchors, nomination batches and the pipeline outlook use that obligation; a
read states it for each account as `obligation_id`. A request, statement or
imbalance agreement also requires the day's source to be the account's own
pool, and refuses with `gas_operations_scope` otherwise. Only a caller who may
read the account learns which obligation it acts on, and only in a knowledge
view that holds the account (`security.gas_service_obligation` returns nothing
otherwise); every operation writer may. Reads join their obligation-days to
each account's own obligations first (`security.gas_service_obligations`), so
only a carried account asks which of them holds a day. Both read an account and
its continuations as the account's row security does: under the caller's
authority over the account and within the read's knowledge cutoff, so a view
from before an amendment sees the account as it then was, never carried.

A service names one of its account's own obligations on the trade
(`security.gas_service_pool_refusal`), and its validity lies within the days
their bindings of the head govern together (`security.gas_service_terms_outside`).
Recording and the service review ask both rules, and the review asks them with
recording's authority (configuring services), so it refuses exactly what
recording would and tells nothing about a pool to a caller who may not record: naming any other obligation for an existing pipeline
account, including another trade's, refuses with
`gas_operations_pool_continuity` in either, and terms outside the account's
days with `gas_operations_binding`.

Continuity is recorded only by an amendment, for accounts that already exist
when it is made. An account opened after an amendment, on the retained
binding's obligation or the successor's, does not extend to the trade's other
binding: naming that binding's obligation refuses with
`gas_operations_pool_continuity`. Selected by the owner on 2026-11-29; it can be
widened later.

Rejected. Ending each account's validity and opening a new account on the
successor: a pipeline account is one external pool (`gas_service_pool`), and a
second account would split its balances and statements. Inferring the account's
obligation from the latest continuation before a day: an amendment from an
earlier day drops later bindings, so only the head's bindings say which
obligation governs a day. Carrying an account onto a side restated at another
point, pipeline or unit: it would mix two pools' balances and statements.

## D482 — A position's Side schedules show every Side and every row at once

Decided by the owner, 2026-11-29. Supersedes the presentation of D400. The read
contract's bounded pages, certified context and authorization are unchanged.

People reading a position want every record in front of them, to filter, sort
and group, rather than one Side, window or page chosen at a time. The shared
inspector therefore shows all of a position's Sides in one grid, with a Side
column, and reads them without being asked, one bounded page of at most 128
rows at a time. The grid shows 100 rows a page, searches and filters every row
read, sorts on the exact backend values and groups rows by Side on request. A
ticket's Side tab still shows only its own Side.

Each Side is also a tab beside **All Sides**, showing that Side's rows alone
from the same reads. The tabs use the shared tab dock: a tab dragged onto a
pane's edge, or moved from its menu, stands beside or below the others, so two
Sides can be compared side by side or one above the other. The arrangement is
kept for the next position of the same instrument type while the page is open;
it is presentation state and is not stored. Below 560 pixels wide the tabs
share one pane.

A Side read as one run is read without being asked to its first 4,096 rows, and
to its last row when the person asks (**Read all rows**), so opening a position
never reads an unbounded schedule. A Side whose read fails keeps the rows it has
and says why, the other Sides are still read, and it is read again only when
asked. A Side whose source declares
delivery windows (a PPA's months) shows each window as a month row, which reads
the window's first row and its totals; opening the month reads the rest of its
rows. One interval Side can hold tens of thousands of rows a year, so its whole
term stays on one screen as months while each month's rows remain a read away.
Each page read evaluates its Side again, so reading a long Side costs that
Side's evaluation once per 128 rows; this is the existing read contract.

Totals come from the backend. A row page asked for them (`totals: true`) also
carries what every row of its Side, or of its window, adds up to: the present
value the rows show, summed over all of them, and quantity and amount for each
row kind. They are the exact sums of the values the rows show, read through the
same pages; a quantity or amount is totalled only where every row of its kind
states one in one unit or currency, and otherwise names why it is not
(`missing_values`, `mixed_units`, `mixed_currencies`, `no_rows`). The browser
draws these totals and never adds rows itself. Directory and calculation reads
refuse the flag.

What a row states is drawn in its own column (delivery, payment, cash, accrued,
paid, outstanding, coverage and the rest) instead of lines stacked in one cell,
so each can be filtered and sorted. A column no row fills is not shown.

D488 adds pivots of Side schedules, including month by Side with backend totals. A month row of a window with more than one row
kind shows its row count and present value; its per-kind totals are read but
not yet drawn. D487 replaces the PPA page's separate native detail month picker.
Operating Sides do not declare delivery
windows, so their interval rows are read as one run until a month boundary
policy for them is chosen. See [side schedules](side-schedules.md).

## D483 — Operating records are a table, and a storage facility shows its state at a glance

Decided by the owner, 2026-11-29. The read contracts, authorization and native
assessment are unchanged; this adds what the facility reads return and how the
shared operating consumers present their records.

People choosing a physical facility, transport entitlement, route or delivery
scope want to see every record and its state, then open one, rather than pick a
name from a drop-down. The shared operating view (`described-operations-view`)
therefore lists its records in the shared data grid, which searches, filters,
sorts and pages them. A row opens its record, and **New … definition** starts a
new one where the consumer authors definitions. A record that is open and no
longer listed keeps a row of its own. The table is updated in place as records
are read again, so the person keeps their page, filters and sort; a refused read
or a change of account withdraws every row. Opening the row already open reads
nothing more unless the context changed. A delivery workbench has no
definitions, so it has no button to return to no scope.

A storage facility's directory row states, from the backend: its pipeline
points, quantity basis and inventory range; its measured closing level, the
headroom below its maximum and its fill; its assessment (within limits, the
number of breached intervals, or unassessed with the assessor's reason). A
breach is counted by assessed interval, which the assessor splits at each
activity boundary, so one condition can span several. The range, ratchets and
quantity basis are those of the rule revision the measured window was judged
under, never a later definition's; a measured assessment whose rule revision the
read does not retain is refused. Each row also states whether
a chosen plan exists or needs reassessment; whether a linked source needs
reconciliation; and when its measured window ends. Each row is the facility's
own read and the same measured assessment its inspection shows, so the two
cannot disagree. A facility whose activity links quantities of a trade the
account may not read (`gas_quantity_denied`, `gas_quantity_trade`), or that holds
more than one read supports (`storage_facility_scope`), keeps its row with the
reason; its read is isolated in a savepoint so it cannot stop the other rows.
Lapsed authority over the facility catalog still fails the whole directory. The
directory stays bounded at 200 facilities, each read once per directory read,
and the page reads the directory before each facility it opens; that cost has
not been measured at the bound.

The fill is the closing level's place in the inventory range, rounded once, half
to even, to one decimal of a percent (`storage_fill_percent_half_even_1_v1`). It
is for display only: no limit, plan or breach is judged from it. Closing level
and headroom are exact.

An opened facility's read also returns its summary and a drawing: the
governing ratchet bands and their revision, the measured path the assessor
computed (each interval's exact opening and closing level, flow per hour and
breach, in the reader's terms) and the chosen plan's witnessed path, each with
the range and band edges of the revision it was assessed under. The page shows the summary as
tiles, the measured and planned inventory paths against the range and band
edges with breached intervals marked, and the ratchets with the closing level
marked. It uses the storage contract's chart module, which now draws flows per
gas day or per hour; numbers are parsed only to place marks.

Paths are drawn one step per assessed interval, so unequal intervals are equally
wide; each step's tooltip states its exact window. Allocations, the facility
quantity ledger's own choice of ledger, and the gas day position are not yet
tables. See [storage facility operations](storage-facility-operations.md).

## D487 — Physical schedule records use paginated tables across months

Gas, crude and LNG delivery grids show 100 rows per page, with sorting and
filters over the complete authorized rows already returned by their native
reads. Gas day position's Booked Sides table retains every daily source record
in the explicitly selected date range when the summary is grouped by month.
Monthly aggregation changes the summary, not the availability of its sources.
The source table preserves exact quantities, coverage, request evidence and
the native trade/revision link.

The PPA workbench displays all original periods in a filterable table. Valuing
a single retained trade or an unbooked draft also starts reading native rows
for every binding, Side and server-declared month. There is no detail month
picker. Inspection retains the workbench's explicit pending-actuals policy,
market inputs, knowledge cutoff and coverage; it does not substitute the
shared Side inspector's policy. Whole-trade measures remain separate from rows.

Each request reads at most 128 rows; each table page displays 100. Automatic
inspection stops at 4,096 rows or 32 requests, whichever comes first. The
loaded/expected count and filter coverage are stated while loading, paused or
interrupted. **Read all rows** continues the same frozen selection. Retrying
an interrupted transport resumes the missing page. A changed input receipt,
calculation policy, membership or page manifest withholds accumulated rows.
Changes of actor, context or policy cancel reads and fence late successes and
failures. The browser never derives delivery calendars or financial totals.

The existing `ppa/inspect` operation also accepts draft inspection with explicit
`draftSide: {role, ordinal}` and null `bindingId`/`sideId`. Retained inspection
continues to require the authorized binding and Side IDs and no draft selector.
Drafts are compiled and valued through the ordinary preview operation; their
temporary IDs are not stable selectors. Stable economic, source, model and
schedule evidence must match the initial valuation across pages. No stored
valuation cache or new authorization path is introduced. Each inspection page
still evaluates the complete requested trade or draft, so long full-detail
reads remain expensive; the caps bound automatic work, not per-page complexity.

D488 adds pivot aggregation. A new month-boundary policy for operating Sides
remains separate work. The amendment binding selector remains an explicit write
target; it no longer gates reading schedule records.

## D490 — Route allocation choices are the trades their read can see

Extends D481 and corrects the delivery workbench's route allocation choices.
The choices of a route node were every booked obligation-day at the node's
point, direction and product whose native interval equals one of the route's
claim intervals. Each candidate's facility target was resolved under the gas
quantity trade check, and a trade the read could not see refused the whole
read with `gas_quantity_trade`: a trade booked after a pinned knowledge view,
one whose valuation assignment, reference version or setup the reader cannot
read, or one whose valuation definition is not in effect on the read's date. A
historical read could therefore change when a later trade was booked.

Whether a candidate trade is offered is now decided once per trade by
`security.require_gas_quantity_trade`, as facility quantity choices already do;
the facility target still repeats that check for each day it resolves. A trade
it refuses with `gas_quantity_trade` is not a choice; the read offers the trades
it can see and says nothing of the others. A reader without trade or market
access is still refused, as the route read already requires both. Naming an
obligation whose trade the writer cannot see in an allocation still refuses
with `gas_quantity_trade`. An allocation recorded through the service is no
longer rolled back because the choices read it repeats afterwards met an
unrelated trade the writer cannot see.

Rejected. Refusing the read while any unseen trade sits at the node: it would
disclose that such a trade exists and let later bookings change an earlier
view's answer. Catching every refusal of the trade check or the facility
target: only `gas_quantity_trade` is caught, and any other refusal still
refuses the read. A day whose facility target is missing or ambiguous was
already skipped before this decision and still is.


## D488 — Schedule tables offer managed row and column pivots

The Side schedule inspector, PPA native schedule table, physical delivery
interval tables and Gas day position's Booked Sides table use the Blotter's
shared draggable Rows/Columns/Measures builder. Each table retains its native
rows, filters and paging when the person returns from the pivot. Pivot results
have their own filters and 100-row pages. No browser aggregation is performed.

`schedule_row_totals_v1` sums exact evaluated values over the complete selected
scope, including pages not loaded in the browser and unopened Side windows.
Components, exact quantity-reference kind/revision and currency always partition
the groups. Physical quantities also keep receive/deliver directions separate;
contractual, selected and individual recording stages are distinct measures.
Missing or withdrawn values leave that group's affected measure unavailable,
with a reason. Absent cells are not zero. Prices are not additive measures.

The shared position operation reuses registered Side sources and rechecks current
authority after evaluation. Native PPA pivots fold existing exact period summaries,
preserving native row counts, original month definitions, selected actuals policy
and signed/scaled amounts. They retain the native period quantity convention.
Physical adapters reuse their existing authorized delivery views. Pipeline pivots
cover the explicit report date window and selected exact pipeline scope; they
neither infer whole-trade coverage nor sum capacity rates or stock balances.

Operating-month dimensions use a declared operating date, never an inferred UTC
month. A source without that date has an explicit Not applicable bucket. PPA
monthly summaries use the installed clock's month. Client reads are cancelled or
discarded on disposal, account/context change or a newer pivot. PPA source pins
and delivery facts are compared with the rows being inspected. Retained read
coordinates and authenticated references pin the original resolved cutoff;
changing sources requires a refresh. Historical pipeline pivots must match the
header's exact admitted context. Working reports can pivot their earlier read
without changing the header or capturing newer knowledge.

One pivot is bounded at one million source rows and 20,000 groups; exceeding the
bound refuses the read without publishing partial totals. Matrix presentation
permits at most 128 columns. Persistent named schedule pivots, pivot charts,
subtotals and cell drill-through remain future work. Within one generic PPA pivot,
all Sides and windows reuse one complete native valuation and materialize each
month from its evaluated graph. This cache is local to the read and retains no
cross-request authority. Long-term performance is not qualified by the small
synthetic scenarios.
## D486 — Bounded PPA pricing workers within one admitted Blotter read

Selected 2026-11-29. Independent PPA calculation work may overlap after its
authorized inputs have been read at the exact selected context. Database reads,
product enumeration, quantity preparation and mutable discount providers remain
sequential. This does not introduce concurrent use of a database connection.

The Blotter uses at most four workers, further limited by the managed runtime's
available processor count. A prepared instrument with at least 4,096 quantity
rows may prepare independent Side row inputs concurrently. All sibling quantity
and schedule inputs exist before those workers start. Each curve/month interval
index is built once, and results enter the request dictionaries after workers
join, in original Side order.

Distinct instruments are assigned to bounded valuation sessions, largest admitted
unit-row workloads first, with stable ties and the least-loaded worker chosen.
Each instrument and all its bindings stay on one worker, preserving unit-value
reuse across repeated positions. Sessions own their mutable price resolvers and graph caches;
they share immutable prepared inputs. The Blotter projects exact measures while
one instrument's bindings share a session, then releases its unit graphs before
the worker starts another instrument. The worker retains reusable admitted price
months. Returned measures contain no session context. Full valuation callers
retain their session graphs for scenario reuse. Quantity-preparation caches live
only through receipt construction; the prepared rows retain their required
quantities and lineage. Discount providers resolve sequentially before workers
receive their exact payment keys and immutable factors. The
whole request's two-million-row admission includes every distinct instrument,
coverage and resolved factor set; splitting work cannot multiply that limit.

All workers join before values or errors return. Results and business failures
retain original binding order; cancellation returns no financial result. The
existing final authority requirements and atomic publication of the financial
grid are unchanged. PPA progress frames now follow completion of their prepared batch;
the separate authorized booked-facts preview can still arrive during calculation.

The stream and progressive workspace retain the exact book, source, reference,
calendar and instrument coordinates touched during calculation through the
existing publication-evidence collector. The collector is sealed and disposed
before the final session-gate wait. Publication still opens a fresh identity
transaction, binds the exact completed view and trading context, rechecks the
retained coordinates, read authority, root reference visibility and session
generation, and requires the hosted sign-in session. It no longer rebuilds the
whole position directory merely to authorize the result. An unvalued PPA row
also retains the exact booked reference version from which its names were read.
Per-trade frame authorization and whole-result financial-grid publication are
unchanged.

Benchmark reports identify distinct contracts, repeated bindings, native
interval work, scenarios, memory and browser completion separately from
transport timing. Single-request qualification does not establish concurrent-user
capacity or cold-login latency.

## D491 — A running amendment cuts a retained charge between its rows

Extends D470. Policy selected by the owner on 2026-11-30: a running amendment
tests each row of a retained charge rather than its whole term, and a charge it
cuts must be stated again unchanged. The amendment refused
`gas_amendment_charge` whenever the effective day fell inside a charge's term,
so a capacity charge over the trade's whole term blocked every effective day.

The refusal now applies only when one of the charge's retained payment rows
holds the effective day. A capacity charge has a row for each calendar month it
covers (D450), clipped to its term, so inside the term only the first day of a
month starts a row. A lump sum's one row covers one gas day,
so no effective day falls inside it: one before the effective day stays with
the kept binding, and one on or after it is replaced by the stated terms, like
every other term.

A charge the effective day cuts between its rows is stated again under its
code from that day, to the same end, with the same basis, direction, rate,
daily quantity, payment day and convention, valuation assignment and clock
side; otherwise the amendment refuses with `gas_amendment_charge_terms`. A cut
charge clocked on a physical side that has ended by the effective day cannot be
stated again, because that side is not, and refuses with
`gas_amendment_charge_clock`; an effective day on or before that side's last
gas day can still be chosen. The
valuation assignment holds the quote, currency and clock, and the trade's
definition revision is already retained (`gas_amendment_binding`). The
calendar bindings are not compared: a capacity payment is not adjusted for
holidays, so the restated charge is economically unchanged rather than
identical. The kept binding keeps the rows before the effective day, valued and
paid as booked; the successor holds the rows from it, with its own occurrence
numbers. Together the bindings owe what the uncut charge owed.

The ticket's amendment preview asks the amendment refusal, which knows only the
retained terms and the effective day: a day inside a row and an ended clock side
show there. Whether the stated terms carry a cut charge again is checked when
the amendment is recorded, as whether they carry each running physical side
again already was (`gas_amendment_term`). That check reads the successor's
component terms, which exist only once the writer has derived them from the
staged schedules; the preview neither writes nor repeats that derivation, so it
can show a valuation of terms that recording then refuses by name.

Rejected. Dividing a row that holds the effective day by days: it would invent a
proration the charge does not state. Keeping such a row whole on one binding:
the other binding would hold days the row's amount covers. Letting the stated
terms drop or change a cut charge: the owner selected restatement only.


## D489 — A payment occurrence is shown across the trade's bindings

Extends D476. Policy selected by the owner on 2026-11-30. The payments panel
showed one binding's occurrences, and the gas days a binding holds of an
occurrence, the suggested split and the allocated total were worked out in the
browser.

`POST /api/gas/payments/read` now gives each occurrence of the binding the gas
days it holds: its retained days inside the binding's coverage, with their
count. Each occurrence also lists, from every other binding of the trade's head,
that binding's occurrences of the same payment code whose retained gas days
overlap the occurrence's. Each listed occurrence shows the gas days its own
binding holds of it, which is that binding's whole held part of its own
occurrence rather than its intersection with this occurrence, in its own
currency and minor units, and what that binding's recorded payments allocate to
it. Occurrences are paired by payment code and overlapping retained gas days
because each binding numbers its own occurrences from its own schedule, so the
pairing is symmetric: an occurrence cut mid-month lists the successor's, and the
successor's lists it. `security.read_gas_payment_crossing` finds the bindings
with a paired occurrence from their retained schedule rows, returning none of
them, and reads only those through the payments read, so its authorization and
knowledge view are that read's: a binding with a paired occurrence that cannot
be read refuses the whole read rather than being left out, and a binding with
none is never read. It reads no market data.
What is still owed or overpaid stays the valuation's, as D476 states.

`POST /api/gas/payments/split` suggests an allocation of an amount to chosen
occurrences of one binding, in proportion to the gas days the binding holds of
each, in whole minor units with the remainder on the last. It refuses with
`gas_payment_split` an amount that is not exact in the currency, no chosen
occurrence, an occurrence without held days, or a split that would give an
occurrence nothing, and with `gas_payment_occurrence` an occurrence the binding
does not have or one chosen twice. `POST /api/gas/payments/review` totals a
stated allocation exactly against the amount, refusing with
`gas_payment_amount` a figure that is not exact in the currency, with
`gas_payment_input` no allocation, and with `gas_payment_occurrence` an
occurrence the binding does not have or one stated twice. Both read only the
named binding and carry the head revision the panel read; another head refuses
with `gas_payment_conflict`. They compare it with the head of the read's view,
while recording compares it with the latest head in a write context, so a
latest revision not yet in effect at the view is accepted by a split or review
and refused when the payment is recorded: nothing is recorded against it. Neither records anything; a
payment is still recorded against one binding with the allocation the person
states, and the panel offers it for recording only when the backend finds the
allocation equal to the amount. The panel shows these figures and computes none
of them.

Rejected. Showing what is still owed per binding: it needs prices, so a missing
price would stop the view, and it would duplicate the valuation. Pairing
occurrences by payment instant: a successor's terms may pay on another day for
the same gas days. Leaving out a binding the read cannot see: the view would
look complete while missing another term's allocation.

## D492 — The interactive preview runs the lifecycle scheduler with explicit demo policies

Owner-directed, 2026-11-29. An interactive standard preview registers one
disposable scheduler for each loaded catalog: the baseline, and the exchange
example when it is loaded. Each has a scheduler login, a separate runtime login,
a service principal and its worker and runtime registration. The preview starts
the real `OpenEtrm.Worker` process with that catalog's manifest and waits for
its host to start, so readiness jobs and saved lifecycle tasks are claimed
instead of waiting. The service holds only `RunJobs`, `ReadMarketData`,
`ReadTrades`, `AmendTrade`, `BookTrade`, `ReadGasOwnedHoldings` and
`RecordGasOwnedHoldings`. Each run still intersects them with its owner's and
delegator's current authority. The service cannot publish closes.

The preview saves explicit synthetic action policies through the ordinary
policy operation, for each catalog's current consumers, over one stated window
(2020-01-01 to 2040-01-01 UTC):

| Action | Mode | Catalog |
| --- | --- | --- |
| `option.expiry` | automatic | exchange |
| `futures.margin` | review | baseline and exchange |
| `swap.determine` | review | baseline |
| `gas.bill_daily` | review | baseline |

Fixed identities make a repeated seed return its first outcomes (D238). The
existing configuration paths stay as they are: an option profile, a margin
adoption or a swap profile, then a one-off task against a recorded close (D401);
gas billing tasks and their recurring Daily gas processing enrollments (D459)
need no close. This decision sets no default for any other installation.

Migrations, the hosted compose file and the Swarm template are unchanged. They
register no scheduler identity, runtime mapping or policy, and the Swarm
scheduler still has no lifecycle runtime files. `--no-build` requires a built
worker whose API assemblies match the API build. See
[jobs and workers](automation.md#local-preview-scheduler-d492).

## D493 — Close-triggered lifecycle sweeps dispatch due occurrences at each recorded close

Owner-directed, 2026-11-29. An enrollment names one close session, an explicit
business-day window of at most 366 days, 1–64 books, a non-empty subset of
`futures.margin`, `option.expiry` and `swap.determine`, the futures margin
policy when futures are swept, whether physically delivered occurrences may be
dispatched, and a polling interval of 60 to 3,600 seconds. Recording a close
raises no notification, so the enrollment polls. Holidays need no separate
calendar: the session's calendar admits closes only on its business days.

Each page works on the oldest close in force for the session that is newer
than the last close swept. SQL alone lists, assesses and dispatches its
candidates: adopted margin occurrences after the trade's execution (or at it
when the policy includes the opening) and at or before the close instant, held
options whose contract has expired by then, and configured swap periods whose
end is on or before the close's business day (`swap_period_ended_by_close_business_day_v1`).
An occurrence with a native outcome is not listed. An option without a profile
is `configuration_required`; futures and swaps are candidates only once adopted
or configured. A physically delivered occurrence of an enrollment without
physical delivery is `physical_delivery_excluded`. A ready occurrence becomes
one one-off child anchored to that close under the trade's own saved policy
(futures: the enrollment's), and child admission accepts only that exact
assessment of the running page. A replaced close is swept again. A child of the
enrollment that is still waiting, or awaiting a person's manual or review
action, stands for its occurrence at every later close and is reported as an
existing job; a failed child does not, so the next close retries the
occurrence. Dispatch limits and the owner quota defer the rest with
backpressure. A revision of the same session continues after the closes
already swept. A revised enrollment replaces its cancelled idle children for the
close still in progress; already recorded native outcomes remain excluded.
If the close day changes after admission, an empty retry page admits no children.
A replacement close starts its own cursor even when the owner quota defers it.

Physical delivery is explicit because a child inherits its scan's capability
set: enrolling it requires `ReadGasOwnedHoldings` and `RecordGasOwnedHoldings`,
and without it such occurrences are reported, never dispatched. Per-trade
configuration stays required; book- or desk-level policies, a missing-close
report and an end-of-day status view are later work. See
[jobs and workers](automation.md#close-triggered-lifecycle-sweeps-d493) and the
[design](superpowers/specs/2026-11-29-close-lifecycle-sweep-design.md).

## D494 — Broker commissions are the first execution fee consumer

Decided by the owner, 2026-11-29. This takes up D92 for one bounded scope:
broker commissions on exchange-traded futures and futures-option executions.
Everything else D92 deferred stays deferred: exchange, clearing-house and
regulatory fees; exercise, assignment, expiry and delivery fees; tiers; minimum
and maximum charges; grouped-position fees; and overrides.

Each new futures or futures-option booking or amendment names its clearing
broker. An executing broker is optional. An open or close position effect is
optional and stated explicitly, never inferred. Earlier revisions are not
backfilled.

A versioned commission schedule row is keyed by:
- kind (execution or clearing commission);
- broker;
- product.

Each row covers a half-open range of trade dates, and the current heads for one
key may not overlap. A row selects:
- its basis: per lot per side, flat per execution, per round turn charged on
  opening lots, or per notional (futures only, in the product's price currency);
- its due rule: on the trade date, day N of the next month, or N calendar days
  after the trade date;
- its rounding: per execution, to stated minor units, ties to even.

The schedule row in force on the trade date is selected at the operation's
knowledge time. Missing coverage, a missing broker, a missing position effect
for a round-turn row, or no positive notional in the row's currency for a
per-notional row leaves the fee unassessed with a structured reason. The booking
proceeds, and an unassessed fee is never zero.

Amendments reverse the prior fee and determine a revised one. Cancellation
reverses. A determined fee is an ordinary trade-bound cash obligation. It is
reported as its own line beside gross execution P&L and never enters
instrument PV, risk or margin.

Schedule rows are maintained under `ManageAgreements`. See
[execution commissions](execution-commissions.md).

## D495 — Ticket catalogs and bounded prepared Blotter pricing

Opening a new futures ticket reads the existing authorized `futures/catalog`
operation. It does not request a combined portfolio valuation. Ticket choices
and their current entry authority have a separate lifetime from the held grid;
they cannot relabel its values, context or rights. Account, selection, generation
and navigation are checked after both the response and panel transition. A
current access denial clears protected state; a late denial cannot clear a newer
read. A fresh loss of booking permission supersedes older entry authority even
when the failed ticket returns to the instrument chooser.
Its draft curve read also belongs to the ticket. Entry does not reuse the held
grid's curve cache; repeated pricing within that ticket reuses its own exact curve.

Within each gas or swap Blotter stage, preparation stays on the admitted
connection and at most `min(2, Environment.ProcessorCount)` calculations run at
once. The queue bounds prepared inputs and completed results as well as running
work. Preparation never continues across a yielded result, so the stream's
authority check uses an idle connection. Whole-trade output, product ordering,
position-specific refusals and the first failure's original order remain stable.
Cancellation, publication failure and enumerator disposal join all workers before
the read and its evidence collector close. Existing product enumeration and PPA
worker limits remain unchanged; these worker pools do not run simultaneously.

Swap unit reuse keeps its existing exact definition/economics/binding/instrument
keys. Repeated positions share one pending or completed evaluation; settlement
lifecycle remains per binding. The first pricing worker supplies the shared
evaluation's cancellation token. It must not retain a preparation iterator's
linked token, which can be disposed before the last worker completes. Prepared
markets are shared; mutable Side contexts and discount providers belong to their
individual calculation. Request caches, retained schedule attachment, source
history and all database access remain on the preparation path.

Gas summary preparation is shared with the full trade valuation. Blotter projects
PV, Side contributions, lifecycle components, unassessed days and exercise/swing
results from that same Instrument PV. It does not build delivery-row displays,
meter labels or inspection schedule tables. Booking, inspection and schedule
consumers retain their full projections and their own required reads.
The gas run also reuses the existing ordinary-market preparation scope with a
two-entry bound. Exact source, context, snapshot and dependency identity remains
required, and each trade still admits its own active fixings. Eviction removes
only the cached reference; an active worker keeps its immutable prepared market.
Knowledge coordinates are resolved lazily once in the same admitted gas read,
with complete certified coordinates and the frame's correlation and business
date checked before reuse. Per-trade program/source admission and fresh frame
and final publication authorization remain unchanged.

PPA frame discovery returns every authorized frame's exact selection metadata,
including bundle and close identity, without copying its dense observation and
curve-membership arrays. The complete frame stays server-side and retains the
same authority checks. Discount receipts keep each exact curve and snapshot once,
with payment evidence referring to that identity while preserving factor, timing,
pillars, observations and source. Conflicting inputs under one identity refuse.
The complete-response byte limit and all numerical policies remain unchanged.

The owned [benchmark tools](hosted-journey-benchmark.md) distinguish preparation,
observed product-stage arrival intervals, full-grid paint and ticket readiness.
Performance and memory qualification must name the exact workload, artifacts,
environment and limits; synthetic measurements do not establish hosted latency
or concurrent-user capacity.

## D496 — A commission line states unpaid and paid commission beside gross P&L

Decided by the owner, 2026-11-30. D494 reports a determined commission as its own
line beside gross execution P&L. This selects what that line states and when an
amount enters it.

- A trade's commission line states, per currency, what of its commission cash is
  unpaid and what is paid. Unpaid is the determined amount less recorded
  payments, so a payment moves an amount from unpaid to paid and leaves their sum
  unchanged. The two are never added to execution P&L, option value, instrument
  PV, risk or margin, and no net P&L figure that includes commissions is
  selected.
- A determined fee, and a reversal an amendment records, counts from the
  effective time of the revision that recorded it. A recorded payment counts
  from its paid time. Each counts only once the read's knowledge cutoff knows
  it. A due date alone neither adds nor removes an amount.
- An amendment shows the net live fee: the line nets each reversal with the fee
  it reverses. A paid fee that is reversed leaves a receivable, as D494 states.
- A line is incomplete while any applicable commission of the trade's head
  revision is unassessed or not yet determined. It says which and why, and never
  shows them as zero. A known fee or reversal with an unreadable required cash
  membership or definition refuses the read; it cannot disappear into a complete
  zero line.
- The Blotter adds trades' lines per currency, never across currencies, and
  counts the trades whose line is incomplete. Futures and futures-option trades
  both contribute; an option's line is on its option row, and its premium row
  has none.

The trading P&L report states commission payments apart, as the owner selected
the same day: a payment on a commission's cash binding is never period cash,
prior-cash correction or economic P&L. Each holding and currency total states
the change in commission payments recognized between the two dates. Whether a
payment is a commission follows from its binding, which is fixed when the
binding becomes known, so both dates of a report agree on it.

See [execution commissions](execution-commissions.md#cash-value-and-pl).

## D497 — An imbalance cash-out carries across a running amendment

Extends D454, D470, D475 and D481. Policy selected by the owner on 2026-11-30.
A running amendment no longer refuses a trade because it has an imbalance
cash-out pair or a recorded cash settlement; `gas_amendment_cashout` is retired.

Each binding values its own gas days. `security.read_gas_valuation_balances`
accepts any binding of the head revision and reads the service accounts of that
binding's obligations, including an account a running amendment carried onto
one of them (D481), under the read's knowledge cutoff. Each cash-out
occurrence is one gas day, so a binding values the days its coverage holds and
the lifecycle leaves the others to the other binding. Valuation no longer
refuses a partly governed instrument with a cash-out pair
(`physical_lifecycle_coverage`); it still refuses one with a quantity or
exercise right. A cash-out side with no gas day in the binding's coverage
reports nothing on that binding. A started Side's schedule shows the binding's
own lifecycle rows: every occurrence whose days meet the binding's coverage has
its row, matched to its contribution in order, and an occurrence outside the
coverage has none. A missing row for an occurrence inside the coverage still
refuses the schedule.

Further policy selected by the owner on 2026-11-30:

- A daily-imbalance statement splits by day. A month-to-date balance continues
  across the effective day only when all of these hold: the amendment carried
  an account onto the successor's obligation from that day (D481); the account
  is held by the trade's legal entity, as every account the cash-out reads is;
  its current terms hold both that day and the day before; and the obligation
  it was carried from delivered the day before with a month-to-date cash-out.
  The successor then reads the carried accounts' statements for the day before
  its first day and takes its first day's difference against them. A missing
  statement for that earlier day leaves the first day unassessed with
  `preceding_day_unavailable`, as a gap does inside a term. Otherwise the
  successor keeps D454's unassessed opening month (`partial_first_month`): a
  cash-out, or a side, that starts on the effective day starts there, as a term
  that starts mid-month does, and a counterparty's carried account does not
  continue our balance.
  If a mid-month successor combines carried and new accounts, any account in its
  opening month without that eligible preceding-day account scope leaves the
  whole opening month unassessed (`partial_first_month`), even when later
  consecutive balances are available. This policy was selected by the owner
  on 2026-11-30. A qualified carried account whose preceding statement is missing
  instead retains the first-day `preceding_day_unavailable` gap described above.
  The following month's ordinary month-to-date reset is unchanged.
- An accepted transfer on an account on any day of a month-to-date month refuses
  that month's assessment on every binding the account reports for
  (`gas_imbalance_transfer`), as D454 does for a month that is not cut. Each
  binding reads its accounts' movements for every day of the months it assesses,
  under the read's knowledge cutoff.
- A cash-out on a physical side still running at the effective day keeps its
  statement basis when the stated terms carry one on that side again. Changing
  it refuses the amendment with `gas_amendment_cashout_basis`. Like the other
  stated-terms checks it is applied when the amendment is recorded, not in the
  ticket's preview.

A cash-out month the effective day cuts is settled once by each binding, for its
own days. `security.record_gas_cash_settlement` takes an optional `bindingId`:
a trade with one binding may omit it, and one with several must name the
binding (`gas_settlement_binding`). The month must hold some of that binding's
days, and each allocated occurrence must be the binding's (`gas_payment_occurrence`,
D475). A settlement row now references the trade revision's binding rather
than its head instrument. A settlement retried under the same operation id
after an amendment returns its first outcome; the same settlement under a new
operation id against the amended revision must name its binding and refuses
without one (`gas_settlement_binding`).

Cash already settled keeps D475's payment rules, because a settlement records
ordinary gas cash payments: one allocated only to days on or after the
effective day refuses with `gas_amendment_paid`, and one that keeps days before
it stays with its binding. A balance statement on or after the effective day
still refuses with `gas_amendment_operations` (D481).

Rejected. One settlement of a cut month on the head binding: it would settle
the kept binding's days on the successor's terms. Treating a successor whose
account was carried as a new term with an unassessed opening month: the account
and its pool continue (D481), so its real imbalance would be dropped. Inferring
a continued balance from a successor's start alone: an account opened on the
successor has no earlier balance to continue. Ignoring a transfer on the other
binding's days: the account's month-to-date balance includes it.

## D498 — A delivery operations read states an undelivered day's balance unassessed

Extends D480 and D481. Service terms may hold a gas day that the side of their
account's obligation does not deliver, as when the account is opened on a side
that starts later. A delivery operations read states the balance of each
visible account for the day it reads (D480). For such a day the account has no
source, and the read now states its balance unassessed, with the refusal "The
account's obligation delivers no gas on this day, so its balance is
unassessed.", as it does for a missing statement. Before, the whole read
refused with `gas_operations_scope`, including a read of another trade that
only saw the account.

`security.gas_service_day_source` answers the question. It proves authority
over the obligation's trade as `security.gas_service_source` does, and returns
no source only when the obligation's binding of the visible head governs the
day, the head and the side's schedule are published, known and in effect at the
read's instant, and that schedule states no quantity for the day. Any other
missing source, such as a head or schedule not yet in effect, still refuses the
read as `security.gas_service_source` refuses it. A missing native day also
refuses; it is not evidence of an undelivered day. Every operation still asks
`security.gas_service_source` and refuses an undelivered day.

The pipeline outlook reads balances the same way, for the accounts with a
statement on the day. Recording a statement requires a source for its day, so
no recorded statement reaches this case today; one that did would show its
account unassessed with this reason rather than refuse the outlook.

A day outside the binding of the account's obligation still refuses with
`gas_operations_binding`. No account reaches one: service terms must lie within
their obligation's binding, and an amendment carries every account whose terms
run into the effective day or refuses (D481).

Rejected. Refusing service terms that run beyond the days their obligation's
side delivers: the terms are the pipeline account's, which D481 carries across
bindings. Limiting a read that names no binding to the trade's own accounts:
D480 keeps that read unchanged, and an imbalance transfer may name a
counterparty's account of another trade.

## D499 — Retain large risk reports in verified, attempt-owned chunks

Selected 2026-11-30. The implemented format requires the coordinated schema
and worker rollout described in the retained-report contract.
The current consumer is queued full-PV Monte Carlo with complete source,
generation and scenario evidence exceeding the former 30 MB report limit.

Keep small reports inline up to 8 MiB and admit complete retained UTF-8 reports
up to 256 MiB in at most 256 private 1 MiB chunks. Preserve exact financial
content and the existing numerical, history and request limits. PostgreSQL
owns storage and compression. Do not raise the generic 16 MiB async-read limit.

Each chunk belongs to an exact running attempt under its current lease and
service authority. Identical staging retries are no-ops. Atomic completion
validates ordered lengths and hashes; unpublished bytes remain unreadable and
failed/cancelled/replaced attempts discard staging. Keep heartbeat renewal alive
through serialization and publication. An exact private completion receipt
reconciles lost acknowledgements, including overlapping retries, under current
owner and worker authority without permitting a new write under an old lease.

Job status carries a bounded manifest and policy/availability summary. Each
chunk read uses current exact-owner permissions and retained source coordinates.
The client verifies the entire sequence, reconstructs UTF-8, and exposes a result
only after complete parsing under an unchanged account/context. Storage bounds
are not browser-memory or throughput guarantees. Whole-job dispatch, instrument
unit PV reuse and subsequent declared quantity application remain unchanged.
See [the retained report contract](risk-engine.md#large-retained-reports-d499)
and [dated workload evidence](managed-risk-pool.md#local-workload-evidence-2026-11-30).

## D500 — Exercise and daily quantity rights carry across a running amendment

Extends D448, D457, D470 and D497. Policy selected by the owner on 2026-11-30.
D503 replaces the refusal of a cut swing period with a stated split of it.
A running amendment no longer refuses a trade because it has an exercise right,
a daily quantity right or a recorded election.

Each binding keeps the exercise groups and swing days its coverage holds, with
their elections, and is valued over them alone. A swing right with daily limits
only carries: the kept binding keeps its days before the effective day, and the
successor's restated right carries the days its own schedule derives from that
day. An exercise group wholly before or wholly from the effective day carries;
a daily group always does.

The amendment refuses with `gas_amendment_rights` when a delivery-month
exercise group, or a swing period coupled by a total or a changed-day count
(the delivery month or the whole term), holds days on both sides of the
effective day: one decision or one budget binds all of those days. It refuses
with `gas_amendment_elected` when an election is recorded on an instrument the
trade still holds, for a swing day on or after the effective day or for an
exercise group holding such a day, unless its latest revision is a withdrawal
in force at the amendment's instant. An election that takes effect later, or a
withdrawal not yet in force, would act on a day the binding no longer governs,
so it refuses too. Earlier elections stay with the kept binding. The writer reads
every recorded election; a pinned eligibility read reads those its knowledge
cutoff holds, as for payments (D475).

`security.record_gas_swing_elections` and
`security.record_gas_exercise_elections` accept any binding of the head
revision, as recorded payments and settlements do, and refuse a day or a group
outside that binding's coverage (`swing_election` on `day`, `exercise_election`).
An election command's reference to its trade revision names a binding of that
revision, as a settlement's does; every existing command already names one.
The exercise read, the ticket's exercise periods and a risk worker's read of
rights terms accept any binding of the head revision; the ticket lists only the
binding's own groups, and its swing action only the binding's own days and the
budget of their periods, with no action for a binding that governs none. Portfolio risk prepares the rights of each binding of a
trade. The deal ticket offers the running amendment to a trade with a recorded
swing election.

Valuation refuses a binding whose coverage cuts an exercise group or a coupled
swing period (`physical_lifecycle_coverage`) and otherwise values that
binding's own groups and days. A payment over days on both sides contributes
the share of the binding's days, as before (D470). A binding that governs none
of a swing right's days, such as the kept binding of a trade whose swing source
starts on the effective day, holds nothing of that right: it contributes zero,
exactly. An exercise occurrence without a lifecycle row refuses unless the
binding's coverage excludes it.

Rejected. Moving elections to the successor: an election is a recorded fact of
the instrument it was made under. Dividing a coupled total or count between the
bindings by days: the owner selected an explicit statement of each part, a
later increment.

Remaining: a whole replacement of an unstarted trade does not refuse a recorded
exercise instruction, which stays on the instrument it retires; such an
instruction no longer refuses a running amendment, but it is left with no
binding.

## D501 — Explicit cross-trade swap payment netting

Select `explicit_cross_trade_swap_net_v1` for due financial-swap obligations
under explicit versioned agreement membership, identical exact legal parties,
currency and due terms. Retain signed, bounded gross allocations and one external
observed cash identity. Full, partial and zero-cash discharge are supported.
Allocation amendments preserve external cash and reverse/apply native deltas
atomically; group reversal derives current applications. Legacy writers share
the same lock and sequences and cannot reverse a single group attribution.

Native admission independently validates eligibility, source coverage, current
heads and exact amounts. Immutable receipts and deferred original-authority
checks apply to new writes, acknowledgements and retries. Historical reads retain
business/effective time and knowledge cutoff. Two opt-in roles separate agreement
setup and net settlement recording. As human trade-reader roles, both also carry
`ReadPhysical`, `ReadRecInventory` and `ReadGasOwnedHoldings` under D444/D460.
They receive no corresponding mutation permissions. No existing principal gains
the new roles.

The [implemented contract](cross-trade-swap-netting.md) records API, UI, numerical
examples and bounded correction behavior. Cross-margining, collateral and
close-out netting remain proposed in the [broader design](cross-trade-netting-margin-design.md).

## D502 — A curve owns the default size of its price shock

Before, every risk run carried each bump size explicitly: the Risk view asked
for one size per price unit, and generated closes bumped every factor by one
shared number of trading ticks. A default that belongs to an instrument's curve
had nowhere to live, and a desk that shocks gas by a cent and power by fifty
cents entered both by hand for each run.

A curve now owns the default size of the price shock applied to it, stated as an
exact positive amount in the curve's price unit or as 1 to 1000 trading ticks of
the shocked quote (`CurveShockDefault`). The owner is the curve whose coordinate
a shock moves: an exact curve-definition version, an exact custom-curve version,
or a seeded curve in its market revision. A seeded curve materialized from a
definition is owned by that definition version. A custom curve's output has no
trading tick, so its default is an absolute amount.

A futures or forward curve-definition version, and a custom-curve version, is
published with its default (`shockDefault` on the publish command); publishing
without one is refused with `curve_shock_default_required`, and a deferred
constraint on the version tables refuses a publication that records none.
Publishing a version again with the default it was published with returns the
existing outcome; a version published earlier with another default, or before
this decision, is refused with `curve_shock_default_publication` and takes a
revision instead. An
interest-rate curve takes none; rate shocks are not part of this decision. The
editors pre-fill a new version from the default in force for the version it
follows, for the person to review, and fill in nothing when there is none.
Versions published before this decision and seeded curves have no default until
one is recorded. Nothing is backfilled.

Later changes are revisions (`market_data.curve_shock_defaults`), recorded on
the certified trading publication chain with publishing authority
(`SealMarketDefinitions`), a reason and an effective instant. A first revision,
or one following revisions that all do, may apply from the owner's start
instead. A revision cannot take effect before the revision it follows. The
existing fact at an instant is its latest revision there: stating that default
again returns it (D238), while restating a default it superseded records a new
revision. A retried command returns its first outcome. A read selects, at its business instant and knowledge
cutoff, the latest known revision whose instant has arrived.

The portfolio risk catalog states each target's `shockDefault`: the curves that
publish its points, each with the revision it reads, and either the size they
give it or why there is none. Every curve reading a shocked market quote is a
source, and the sources must give one size; how each states it does not matter.
A source without a default, sources that differ, or a default in ticks for a
target without one trading tick leaves the target without a size, with the
reason. The Risk view's presets shock each target with a configured default by
that size when the person keeps "Shock each target by its curve's default
shock" selected, and ask for a size only for the price units of the other
targets. A request still carries every size explicitly, so a retained run states
the sizes it ran with; the run's setup says how many targets their curves'
defaults sized.

Not changed here: generated-close risk keeps its shared tick policy, saved run
definitions keep their saved sizes, and the trading P&L report and option
sensitivities keep their request-level bumps. Volatility defaults, including
relative ones, and rate shocks are later work (plan.md).

Rejected. Settings that are optional when an object is defined and required
only when risk runs: the default would then be missing exactly when a run needs
it. A default on the immutable definition version only: changing a bump would
need a new curve version, which changes curve identity for every consumer.
Defaults on the curve evaluation classes: they are dated facts resolved at a
context, and risk must apply generic shocks without reading pricing objects.
Comparing how sources state their defaults instead of the size they give: a
cent and one tick of a cent are the same shock. A per-object choice between
central and one-sided differences: the derivative policy's half, nominal and
double central steps are a run's numerical policy, not a curve's.

## D503 — A running amendment divides a cut swing period by the limits each binding states

Extends D457 and D500. Policy selected by the owner on 2026-11-30, with the
successor's shape and a term's extension decided on 2026-12-01. D508 adds one
budget shared by the bindings as the alternative an amendment may choose. A swing
period coupled by a per-period total or a changed-day count that the effective
day cuts, the delivery month or the whole term, no longer refuses a running
amendment. The amendment states each binding's own limits for its days of that
period, and each binding elects and is valued under them alone. The stated
shares need not add up to the right's limits for the period: the parties may
renegotiate them.

The binding the amendment keeps states its limits in `keptSwingPeriod`: the
period's first day it holds, and exactly the per-period totals and the
changed-day count the right limits that period with, totals as exact native
quantities. The successor states its first period's own totals and count in its
restated right (`firstPeriod`) when that right limits delivery months and its
swing source starts inside any period in question (below) on a day other than
the first of a month; a successor limiting its whole term states its share
through its own term limits.
A successor may restate the right in another shape, another limit period, total
basis or coupling, and its own limits then apply.

The rule is decided per period over the bindings of the head revision, kept
ones included. A coupled period of the right on a binding is in question when
that binding governs some of its days before the effective day and the period
runs on to the effective day or later; a per-day total alone couples nothing.
A delivery-month period in question ends on the last swing day the binding
holds in that month, not on the calendar month's end. A successor's right whose
swing source starts after that day governs days the original right never
governed, so its own limits apply to that month with no statement: a source of
1 to 24 January cut at 20 January leaves a successor's new monthly right on a
side from 27 January its own full January limits for 27 to 31 January.
The successor states its first period, its own first period from its swing
source's first day, when that source starts inside any such period, as above,
whichever binding governs the earlier days and whichever is named: one cut now,
one an earlier amendment kept, even after a successor that dropped the right or
whose source started later. A binding
states a share only when it is cut now, governing days of the period on both
sides of the effective day; a binding an earlier amendment cut keeps its share
and states nothing. When several bindings govern such a period, the read names
the one cut now, else the one holding its latest day before the effective day.
A statement belongs only to a running amendment that cuts such a period: a new
booking, its preview or a whole replacement carrying one refuses. A per-day total is the contract's daily
figure times the gas days a binding holds of the period, so it is never stated;
a changed-day count always is. A missing, unexpected or malformed statement
refuses with `gas_amendment_swing_split`, naming its field, as do paired totals
less than one planning step apart on either side (D457). When such a period is
the right's whole term and the successor's swing source runs past that term's
last day, the amendment refuses with `gas_amendment_swing_extension`, whether
the term is cut now or kept its share at an earlier cut, and names the term's
last day: no statement yet names a share of a longer term, so this fails closed.

`trading.gas_swing_kept_limits` records the kept binding's share with the
amendment's revision, as fractions of its reference quantity like the right's
own totals. A later amendment that cuts the period again records the next
share. A binding applies the latest share recorded at or before the head
revision its read resolves, so a read at an earlier knowledge cutoff applies the
limits in force then. The successor's limits are columns of its immutable right
(`first_total_minimum`, `first_total_maximum`, `first_change_count`), which its
admission and booking work apply to its first period.

Election feasibility (`trading.require_gas_swing_completion`) and the managed
budget (`SwingFeasibility`) cover the days the binding holds, each period under
its stated limits where it has them and the right's own elsewhere. The kept
binding's share must admit a feasible completion before any election and, with
its recorded elections, at every effective-time boundary, as for an election
command; otherwise the amendment refuses with `gas_amendment_swing_feasibility`.
An election command proves each period of its binding from the same first
boundary. Valuation refuses a binding
whose coverage cuts such a period without its share (`physical_lifecycle_coverage`).

`POST /api/tickets/amend-split` describes the period the effective day cuts:
its first and last held days, the days before the effective day and in all,
and the limits the binding applies to it. It names the statements each binding
owes for the stated terms and, for per-period totals, suggests the kept share
in proportion to its gas days of the period, rounded half-even to the 18-place
wire precision, with the remainder on the successor. A suggestion needs the
right's own total for a whole period that the binding cut now governs: it is
withheld, and the read names why, when the period was cut before
(`period_already_cut`) and when the binding holds a stated share or only part of
the period (`stated_share`), neither having a pro rata base. The successor's
remainder is suggested only when its right limits the period as the cut right
does and its swing source holds every day of the period after the kept ones, to
the period's own last day; otherwise a remaining-term total would fill a
partial-month field. The answer names why the successor has none
(`successorWithheld`: `other_shape` or `other_days`), as when its first period
lies in another period still in question. A successor that states no first
period, such as one whose own term limits are its share, has neither a
suggestion nor a reason. Rounded shares of totals
close together can be less than one planning step apart, which a statement may
not be: that side then gets no suggestion and is named in `belowStep`; nothing
is adjusted. Where the period was already cut at the effective day there is no
total to divide and no suggestion. It records nothing and never suggests a
changed-day count. The ticket shows that period, a field for
each statement and a button that fills the suggested totals for review; the
amendment carries what the person enters (`swingSplit`).

Rejected. A shared budget across bindings: each binding keeps its own budget,
and a shared ledger is a later increment. Dividing a total by days without a
statement, and suggesting a changed-day count: the owner selected explicit
statements. A separate override of a successor's term limits: a term right's
own limits already apply to all its days and to nothing else. Requiring the
successor to keep the cut right's shape: the owner allowed another shape.
## D504 — An exportable access log

Before, the Users & access page showed the latest 100 administrative account
changes, and sign-in events were stored but not readable in the application.

An access administrator (`ManageIdentities` and `ManageAccess`) can now read the
workspace's access log for an explicit period of at most 366 days: from the
start of a first day to the start of the day after a last day in a named time
zone (`security.access_audit`, `GET /api/admin/audit`). Days start as the usage
report's do, at the first occurrence of a repeated midnight, and the same
POSIX, leap-second and local aliases are refused. It joins, in one order by
instant, source and entry, the sign-in events of the hosted accounts that belong
to the workspace (invitation claims, password resets, password sign-ins,
sign-outs and suspensions, accepted or refused), the administrative account
changes and the log's own reads: reading a period from its start is recorded
(`security.access_log_reads`, immutable) with the reader and the period, as the
architecture requires of audit exports. Each page holds at most 500 entries and
names the keyset that the next page follows, so pages neither repeat nor skip.
The page's Access log card shows the entries in the shared table, and Export CSV
reads every page of the period and saves it with the period, its exact UTC
bounds and each entry's exact UTC instant.

Entries name people by their current names. A suspension's sign-in event names
no one under "By": the account change that ended its sessions names the
administrator. A sign-in attempt that names no member (an unknown login) belongs
to no workspace and is not in any workspace's log; the operator reads it in the
database.

A read is an event, not a fact recorded twice (D238): each request for a
period's first page is one read, so a resent request is recorded as the second
read it was, and it changes no other record.

Rejected. Offset paging: entries recorded during a read would shift later pages,
so pages could repeat or skip; the keyset cannot. An export assembled on the
server as a file: the shared table and its paging already read the period, and
one read path keeps what is shown and what is saved the same. Recording every
page read: reading on from a cursor continues one recorded read.

## D505 — Access reviews

Before, an administrator could see who held which role, but there was no record
that anyone had checked it. Auditors of regulated operators ask for periodic
access reviews: who confirmed which accounts, access and roles, and when.

An access administrator (`ManageIdentities` and `ManageAccess`) can now confirm
the workspace's current access (`security.record_access_review`,
`POST /api/admin/reviews/record`). The request carries the members exactly as the
administration directory listed them, an optional one-line note of at most 500
characters and a request identity. It is recorded only if those members are the
workspace's current members exactly, in the same order, with the same workspace
access, roles and versions; otherwise it is refused as stale and the reviewer
reads access again. The review (`security.access_reviews`, immutable) keeps that
list, the reviewer, the instant and the note. The same request identity returns
its first review (D238); the same identity with another request is a conflict.
The review runs under the exclusive administration admission, so no account
change interleaves with it. Users & access lists the latest 100 reviews, shows
the accounts a selected review confirmed and exports it as CSV with its exact
UTC instant, logins and role codes.

A review names its reviewer by current name and login. It covers workspace
accounts, their access and roles; agent grants are listed and revoked on their
own card and are not part of a review. A review records a confirmation, not a
decision about any account: changes are
still made, and audited, as account changes, and the access log (D504) shows
both.

Rejected. A review the server snapshots without the reviewer's list: it could
confirm access the reviewer never saw. Per-account approve or revoke steps in
the review: the account editor already changes access with its own audit, and a
second path would duplicate it. Scheduled review reminders: an operator's review
cadence is policy, not product behavior, until a consumer needs one.

## D506 — Existing-close risk can size its bumps by each curve's default shock

Extends D502. Existing-close risk jobs sized every factor's symmetric bump as a
number of its quote's trading ticks (`bumpBasis: trading_tick`, `bumpTicks` 1 to
100). Their valuation policy can now state `bumpBasis: curve_default` with
`bumpTicks: null` instead: each factor is bumped by the default shock the curves
publishing its quote give it at the close's context and knowledge cutoff,
resolved by the same rule as the risk catalog's offered sizes (D502). The policy
keeps its nine fields and must state `bumpTicks`, null for this basis; each basis
states exactly its own terms.

A job that selects curve defaults is refused with `close_risk_shock_defaults`,
naming every factor without a single default and why, before anything is
stored. It never sizes such a factor by ticks or any other value. The job pins
each factor's resolved size when it is created, and its worker resolves the sizes
again at the same retained context and refuses a run whose sizes differ, as it
does for every other pin. The worker runs under the automation runtime login
with the job's market context bound and reads defaults through the ordinary read
operation; the separate risk-job worker still does not read them.

Only existing-close risk admits the basis. Generated pilot closes size their
factors in a preflight and again in their report, at a later context, and pin
no sizes between the two, so a revision recorded in between could change or
refuse the report after the close is published; they keep trading ticks until
they pin their sizes. Interactive risk, risk jobs and other consumers that carry
the policy while a request states every size refuse the basis too.

`POST /api/curve-shock-defaults/record-first` records, in one transaction, a
first default of a stated number of trading ticks, from each curve's start and
with a stated reason, for every stated curve that has never had a revision. A
curve with revisions keeps its own history, and a custom curve, which needs an
amount, is only named. Without `record` it returns exactly which curves it would
record, keep and leave. A recorded request stores its command (the close, the
curves as a set, the ticks and the reason) and its outcome, and each curve's
default takes a command identity derived from the request's: a retry returns the
stored outcome, even after its close is replaced, and any other command under
the same identity is refused, whichever curves it states.
The Risk view's curve-default table reviews and then records the curves its
targets are priced from that state no default, `tools/curve_shock_backfill.py`
calls the same operation against a preview, and the interactive standard preview
records one-tick defaults for its held seeded curves as an explicit synthetic
demo policy. Reviewing or recording needs `SealMarketDefinitions` and the Risk
view needs `RunScenario`; no standard role holds both, so the view offers the
entry only to an account that does and otherwise says a market-data approver
records the defaults, rather than weakening either role.

Rejected. Running a close with the factors that have defaults and listing the
others: a close report that silently omits factors is incomplete in a way its
totals do not show. Falling back to trading ticks for a factor without a default:
the size would be one nobody stated. Admitting the basis for generated pilot
closes before they pin sizes across their phases. Recording first defaults one
command at a time from the browser: the rule of which curves to record belongs to
the server, and a partial loop leaves no single outcome. Backfilling defaults in a
migration: a default is a dated fact with an author, a reason and a knowledge
time, and a migration would invent all three.

## D507 — Settlements shows determined obligations and recorded cash from their native ledgers (requirements agreed; design proposed)

Owner-directed requirements, 2026-12-02. Nothing here is implemented: no table,
operation or page exists for this decision. The Settlements group, permission
and role it will use exist through D515. The proposed implementation is P47, and the [plan](plan.md#settlements-view-d507) holds its
contract, source inventory, delivery sequence and acceptance cases. One
selection at the end remains the owner's.

Agreed requirements. Operations staff get one sidebar entry that funnels all
settled and realized financial amounts into one place, with a single view of
cash in and cash out. Amounts are grouped by currency. Each amount names who
pays and who is paid. Received invoices and statements are kept with the
application, and an agent may read them. Every read respects business time and
the knowledge cutoff. Initial margin methods stay out of this work and arrive
later through the proposed
[margin methodology adapters](cross-trade-netting-margin-design.md#margin-methodology-adapters).

Relation to P46. The
[counterparty statements design](superpowers/specs/2026-12-02-counterparty-statements-design.md)
(P46), selected the same day, adds a counterparty layer above the same native
ledgers: settlement terms per agreement, statements and numbered documents, a
statement of account, cash application and received invoices, in a
**Settlements** sidebar group with its own roles. The two are one workspace, and
this decision adds no second one:

| Requirement here | Where it is met |
| --- | --- |
| A sidebar entry for operations staff | P46's Settlements group; P47 adds one read to it |
| A single view of cash in and out across products and counterparties | P47, through the typed product adapters of P46 Phase C |
| Who pays and who is paid | P46 by agreement code; P47 adds brokers and sources that have no agreement |
| Received invoices and statements kept with the application | P46 Phase E records and matches them; the storage selection below applies to it |
| An agent reads received documents | P47, after P46 Phase E, as proposals for review |

Where the two differ, P46 governs what it specifies: its roles and
`ReadSettlementStatements` permission, its documents, its open-amount rule per
product and its remittance details, which change only with a second person's
approval. P46 documents gas first. This decision's first sources concern the
cross-product read only.

Name. The entry is **Settlements**; the owner left the choice open and P46
selects the same name. "Accounting" already names the proposed book, policy and
journal engine of the [accounting boundary](accounting-policy-boundary.md)
(D337). This view posts no journal, closes no period and selects no recognition
policy. It is the read side of what that document calls commercial settlement,
and its open amounts are commercial open items, not an AP/AR close.

Boundary. These follow from decisions already in force, so they are not open:

- Settlements reads facts that the native settlement operations already retain.
  It adds no ledger and no second copy of cash, and it is not another way to
  record a determination or a payment. Each fact keeps its one owning operation
  (the [Lifecycle actions](lifecycle-actions.md), gas billing, crude and LNG
  cash, [cross-trade netting](cross-trade-swap-netting.md)).
- It is not accounting: no journals, periods, accrual postings or GL export.
- It is not treasury: recorded cash is what a person recorded as paid or
  received. It is not a bank balance or a bank confirmation, and no payment is
  dispatched.
- It is not P&L: a payment reduces an outstanding balance and does not
  recognize earnings again.
- Money aggregates only within one exact currency identity, which is the
  reference catalogue, revision and code
  ([currency ownership](currency-and-price-units.md#implemented-multi-currency-scope-and-fx-boundary)).
  There is no translated total and no FX conversion.
- Parties are exact versions and are never inferred from a book, trader or
  instrument (D108). An unknown party stays unknown.
- The view runs in the header's context like every business read (D375).
  Historical contexts are read-only and use current authority.
- A received document is evidence. It creates no obligation and proves no
  payment, and document text is untrusted data that cannot authorize an action
  ([architecture §10](architecture.md#10-ai-and-external-agent-interfaces)).
- An agent proposes and a person records, through the same operation manual
  entry uses. Every step works with no model provider configured.

Selected by the owner, 2026-12-02:

- Cleared products. The owner deferred this choice to the maintainer. Variation
  margin, listed-option premium and physical-delivery principal name the
  clearing broker of the trade revision the cash belongs to. A firm that trades
  through a broker pays and is paid by that broker, not by the exchange. A firm
  that clears for itself records the clearing house as its clearing broker.
  Every new futures and futures-option revision already names its clearing
  broker (D494), so there is no separate option. A trade with no recorded
  broker shows its party as unknown.
- Document storage. Received documents are stored in the database, with
  bitemporal revisions of their records. A file is recognized by the SHA-256 of
  its content, so the same file uploaded again under another name is the same
  file. There is no storage-location setting. This applies to the received
  documents of P46 Phase E.
- Interim controls, until the owner and counsel select otherwise. Stored
  documents are kept and no delete operation is built. An agent reads a stored
  document only where an administrator has admitted that use for the provider;
  it is off otherwise. This decision changes no permission of its own.
- Realized amounts. By "realized" the owner means actual, final amounts as
  opposed to forecasts. Determined obligations and recorded cash are those
  amounts. Realized P&L is not totalled in this view; a line links to its P&L
  report.
- First sources of the cross-product read. Futures variation margin,
  listed-option premium and commissions from the shared recorded-cash layer,
  and financial swaps with same-trade and cross-trade net cash.
- Place of the read. The owner deferred this choice to the maintainer on
  2026-12-03. The cross-product read is the list of the Settlements group's
  Cash page. P46 Phase D later adds its recording actions to that page, and
  Accounts stays the view of one counterparty.

Authority is workspace-wide today ([security](security.md)). Giving Settlements
readers selected books only would be a separate authorization decision.

Selection that remains the owner's: the retention, deletion, provider-routing
and separation-of-duties questions listed in the plan, which need the owner and
counsel. The interim controls above apply until then.

## D508 — A running amendment may keep a cut swing period as one budget shared by its bindings

Extends D457, D470, D500 and D503. Policy selected by the owner on 2026-12-01:
each cut coupled period's budget is chosen by the amendment, with no default;
the shared right is valued once and split by gas days; elections draw on the one
budget. The refusals listed at the end were selected by the owner on
2026-12-02.

Where D503 asks for statements, the amendment now chooses explicitly between
them and one shared budget: the right's own period limits, its totals and its
changed-day count, kept as a single budget across the bindings that govern the
period's days. `sharedSwingPeriod` names the period by the first day the
binding cut holds of it, as `keptSwingPeriod` does; the ticket sends
`swingSplit.shared`. Neither choice refuses with `gas_amendment_swing_budget` on
`swingBudget`, and both on `sharedSwingPeriod`. Another day refuses with
`gas_amendment_swing_split` on `sharedSwingPeriod.periodFrom`, and so does a
shared budget where nothing is cut (`sharedSwingPeriod`): a new booking, its
preview, a whole replacement or a period coupled by a per-day total alone. A
term extended past its last day refuses first, as in D503.

Each binding values a shared period once over all its days. Its own open days
are priced by its own Sides, and each other binding's open days by that
binding's own Sides, prepared in the same market and scenario: the binding loads
its peers' instruments and held facts and declares their price inputs as its
own. One solve values the period under the right's own limits with every
binding's elections; the binding's other periods are solved apart, as before.
The value is the remaining joint value of the open days (D457); an elected day
stays in the Side amounts of the binding it was elected under. The binding is
attributed the value times d/D, where d is the gas days it governs of the
period and D the gas days all its bindings govern, the period's days. The
fraction is an exact rational and so is the attribution: nothing is rounded,
there is no remainder, and the attributions add up to the value exactly.
Display rounding is separate. Base, up and down values are each attributed by
the same fraction, so a risk result stays the difference of repriced values;
no exposure is assigned from prices. Every binding performs the same
valuation, and identical pinned inputs give identical results. Positions stay
one per binding and portfolio totals add them, so the period is counted once.
A binding's swing report states each shared period's whole value and its
attributed share (`shared`).

A pending day's amount is the same in each binding's valuation and in its own:
the swing right covers only its physical source and fixed per-unit payments
following it (D457), so a Side row's amount is linear in its days' quantities
and the equal share each open day takes of a row spanning several days does not
depend on which other days of the row are open. A binding at another fixed price
than the binding before it is priced at its own price.

A shared period with a missed deadline on any of its bindings is unassessed on
every one of them, as a coupled period is on one binding: its whole value and
every share are unknown (`state` `period_unassessed`). Each binding's days of it
that are not already missing or blocked are unassessed too, each named on the
swing source with the reason `shared_period_unassessed`, so the count of
unassessed days and the list of missing assessments agree, every binding's
position is incomplete and no day of one binding is counted twice. A cut trade's
unassessed days can therefore exceed an uncut twin's: the kept binding's elected
days count, because that binding cannot assess its share either. A binding with
no other assessable open day then counts no swing value, as an uncut binding
does. A shared period every binding has decided stays assessed even when the
binding is unassessed for another reason, such as a period of its own.

The preview of an amendment that shares a period values the successor as the
booking will hold it: in one budget with the bindings that keep the period's
earlier days, each cut at the effective day, with their held facts. The split
read gives that period (`proposal`).

`trading.gas_swing_shared_periods` records each amendment that chooses a shared
budget, with its revision, and names the budget by its root: the binding that
first held the period and the period's first day. The budget holds the days of
the root's period, its delivery month or its whole term, that the root and the
bindings booked since the period was first shared govern under the head
revision; one whose root governs none of its days holds nothing. Its consumers
are election feasibility, the swing read that valuation and the ticket use, and
the split read. It is not a mode of `trading.gas_swing_kept_limits`: that table
records one binding's own share, keyed by the binding cut, while a shared budget
belongs to the period across bindings, and a mode would leave rows with no
limits and chain each later cut through the last. The successor's restated
right records that its first period is held in the budget (`first_shared`):
that period has no totals of its own, so its admission and booking work leave
totals to the budget, and it is never resolved alone.

A read applies the shared budgets recorded at or before the head revision it
resolves. A read pinned before the amendment resolves the earlier revision: one
binding over the whole period and no shared budget.

`trading.require_gas_swing_completion` proves a shared period over every day its
bindings govern, with all their elections and the right's own limits, at every
effective-time boundary. The amendment proves the kept binding's elections
against it, and an election command on any of the bindings draws on it and
refuses with `swing_feasibility` when no completion remains across all their
open days. A retried command returns its first outcome. The binding's swing
action shows the one budget, with every binding's elections in it, and offers
only its own days.

The ticket asks how the cut period is held, offering the budgets the split read
names (`budgets`) with none selected, shows the statement fields only once
statements are chosen and, for a shared budget, says how it is valued. The split
read's `budgets` lists what the period's structure allows, not whether the
amendment's current terms restate the right: the preview and the amendment
enforce the restatement.

Refusals selected by the owner on 2026-12-02. Each refuses with a structured
error:

- Turning a shared budget into stated shares at a later amendment, refused for
  now; the owner may revisit it. A period
  already shared offers a shared budget only, which stays one budget across
  every binding that governs its days, three or more; a statement of it refuses
  with `gas_amendment_swing_budget`, naming it. No binding of a shared budget
  holds a share of its own to state, and D503 never restates the shares of
  bindings an earlier amendment cut.
- Sharing a period an earlier amendment divided by statements
  (`gas_amendment_swing_shared`): the period offers statements only, as in D503.
- A successor that does not restate the cut right unchanged, as the one
  restatement check (`trading.gas_swing_restatement_refusal`) compares the
  amendment's terms with the cut right, for the preview and the write alike: the
  swing right's holder, daily minimum and maximum, planning
  step, limit period, totals and total basis, changed-day count and count rule,
  quantity policy, planning rule, deadline rule and lead, and its pricing model,
  day count, numerical policy and marks convention, with no first period of its
  own (`swingRights`); its swing source's direction, pipeline, zone, point,
  product, quantity basis, quantity policy and daily quantity, with no link, so
  the same ratio and receipt ratio, and the trade quantity, the source starting
  on the effective day and holding every remaining day of the period and no
  later day of the period's month (`physicalSides`); the definition revision, so
  the same valuation assignment (`definitionRevisionId`); and the gas setup
  (`gasSetupId`), each refusing with `gas_amendment_swing_shared` on that
  field. A malformed quantity of the right is left to the right's own refusal by
  its field (`swing_right`), as without a shared budget, and a swing source with
  no last day holds no day of the period (`physicalSides`). One valuation of one
  budget needs the same right, curve and held reference quantity on every day;
  a successor that reshapes or drops the right, or holds other days, states
  shares instead. Its cash terms, such as a fixed price, and the right's covered
entries are not compared: each day is priced by its own binding's Sides.
- A shared budget when either binding holds an exercise right
  (`gas_amendment_swing_shared` on `exerciseRights`).

Rejected. Dividing the budget by days at the amendment into stated shares: that
is a D503 statement, and the ticket already suggests one. Valuing the shared
period from the kept instrument alone: the successor's restated terms apply to
its own days. Rounding each attribution with the remainder on one binding:
exact fractions need neither. A default budget when neither is chosen.

## D509 — Initial FX development scope

Scope selected by the owner, 2026-11-30: FX market curves and reporting-currency
P&L first, with explicitly synthetic zero cross-currency basis and currency
discount curves. Bookable FX hedges follow later; observed-forward/basis
calibration and cross-currency commodity settlement are separate consumers.
Preserve D496's gross P&L and separate unpaid/paid commission reconciliation.
Coverage must inventory every populated currency and index.

The numerical, value-basis, fixing/bundle, carry and calendar policies are now
selected separately in D511 below. The local implementation branch contains
managed FX consumers and checks; persistence and public reporting integration
remain unfinished. No deployed capability is established. The
[FX design](fx-reporting-design.md) records contracts and acceptance cases.

## D510 — Original and restated native P&L contexts

Requirement selected by the owner, 2026-11-30: qualify original as-known endpoints
with separately retained knowledge cutoffs, and a restated view with both
endpoints resolved under one explicit later cutoff. Saved originals remain
unchanged. This is native P&L scope, independent of the FX implementation.

Implemented on the local branch: the public request/ingress and UI select
`original_endpoints_v1` or `restated_v1`. A recorded endpoint resolves the close
in force for its session/business day at its own cutoff, retaining that close's
exact source pins. Legacy shared-cutoff requests retain their restated meaning.
Never equate the business close instant with the knowledge cutoff
or fabricate historical knowledge for a backfilled seed. See the
[P&L contract](trading-pnl.md#original-and-restated-endpoint-contexts-d510) and
[qualification plan](pnl-lifecycle-qualification.md).

## D511 — FX first-delivery contracts

Selected by the owner, 2026-11-30. Implement the following contracts with native
lifecycle checks across currencies and both D510 knowledge views. Selection
does not establish implemented or qualified capability.

| Choice | Selected contract and consequence |
| --- | --- |
| Value basis and forward consumer | Convert declared current PV with X; forward-convert deterministic future-due cash in existing cash memberships. Due unpaid cash retains its native remaining-value policy and uses X. Generic undiscounted/stochastic/horizon totals remain ineligible for translated remaining-PV P&L. The dated-cash report is the longer-maturity forward consumer |
| Fixing/bundle | `fx_same_anchor_bundle_v1` and `fx_scheduled_final_mid_v1`: explicitly named source/session supplies spot and both currency curve contexts at the same anchor. A raw fixing or automatic latest-close curve lookup is insufficient |
| Holiday carry | `fx_scheduled_gap_frozen_curves_v1`: roll the complete original bundle through scheduled publication gaps, maximum 168 elapsed hours; missing expected releases cannot be skipped |
| Settlement calendars | Explicit pair-specific trade/value-date rules; initial EUR/USD and GBP/USD T+2 and USD/CAD T+1 synthetic profiles, with distinct publication/settlement calendars and independently specified holiday cases |
| Failure scope | Retain complete native results; any missing required FX/basis/date input makes the requested reporting-currency total unavailable. Available converted rows stay visibly partial. Authorization/integrity failures retain full refusal |
| Numerical boundary | `fx_reporting_leaf_half_even_18_v1`: exact FX ratios from retained rate factors; translate and round each full owned monetary leaf once at 18 places, half-even; sum scaled integers without subtotal rounding. Retain range/error bounds and separately calculated fee-bridge quantization adjustments |

The [FX design](fx-reporting-design.md) defines the selected contracts and cases.
Per-index shock defaults and Greek changes are pending separate work; no
implemented dependency is claimed here. Cross-revision currency remapping is
not part of the selected first delivery. The first source-date implementation
uses its explicitly captured source clock's anchor date without a next-day roll;
the settlement clock/time are required inputs (`fx_source_local_date_explicit_spot_time_v1`).
Additional source day-roll rules require another supported policy.

## D512 — Volatility surfaces as priced market objects

Approved design contract, decided by the owner on 2026-12-01. See the
[design](superpowers/specs/2026-12-01-vol-surface-market-objects-design.md), the
[Increment 1 plan](superpowers/plans/2026-12-01-vol-surface-definitions.md),
the [Increment 2 plan](superpowers/plans/2026-12-02-vol-surface-valuation.md),
the [Increment 4 plan](superpowers/plans/2026-12-03-vol-surface-shocks.md),
the [Phase B close-sweep plan](superpowers/plans/2026-12-03-vol-surface-close-sweep.md)
and the [Increment 3 sticky-moneyness plan](superpowers/plans/2026-12-03-vol-surface-sticky-moneyness.md).
Increment 1 (surface definitions, dated absolute default shocks and D408 option
analytics consumption,
[D513](#d513--volatility-surface-definitions-and-dated-absolute-default-shocks))
and Increment 2 (certified per-product surface bindings and opt-in
surface-backed option valuation,
[D514](#d514--certified-per-product-volatility-surface-bindings-and-opt-in-surface-backed-option-valuation))
are **merged on `master`** (PR #441, with PR #448 integrated). Increment 4
(parallel `absolute`/`relative` portfolio volatility surface shocks, `relative`
default shocks, dual `vega`/`relativeVega` analytics and volatility-layered
`PriceSteps` refresh) is **merged on `master`** (PR #461,
[D518](#d518--parallel-volatility-surface-shocks-relative-defaults-dual-vega-analytics-and-volatility-layered-price-steps);
not yet deployed). Scheduled close-triggered fitting (Phase B) is pending review
in PR #462 on branch `vol-surface-close-sweep` under
[D521](#d521--scheduled-close-triggered-volatility-surface-fitting-sweeps)
(not yet merged or deployed). Increment 3 (smooth-model sticky-moneyness
dynamics, explicit transport wing rules, dynamics-named Greeks and explicit
fixed-strike versus fixed-moneyness option volatility P&L attribution) is
**implemented locally on branch `vol-surface-sticky-moneyness`** under
[D522](#d522--sticky-moneyness-volatility-dynamics-transport-wing-rules-dynamics-named-greeks-and-pl-option-volatility-attribution)
(not yet merged or deployed). `option_implied_volatility_held_v1`
(`base`) remains the default shipped pricing policy; Increments
5–8 remain planned work.

A volatility surface becomes a versioned market object for one exact futures option
product at one close, in the same sense as a price curve:

- **Valuation boundary.** Instruments remain unaware of surface construction,
  models and shocks, reading volatility through `PricingInputs.Volatility`. Every
  listed call and put with a settlement is its own anchor priced at its own
  settlement-implied volatility; the node for off-anchor coordinates is the
  out-of-the-money anchor (`Put` for K < F, `Call` for K ≥ F, matching `OtmRight`,
  with no averaging at K = F and no ITM substitution when the OTM right failed to
  solve).
- **Surface definitions and dated shock defaults.** Surface definitions live in
  `market_data` (`ReadMarketData` to read published versions,
  `WriteMarketDefinitions` for drafts, `SealMarketDefinitions` to publish and
  record default-shock revisions, with no `ReadTrades`). Publishing a version
  requires its first default shock atomically; subsequent changes are dated
  revisions in `market_data.vol_surface_shock_defaults` (D502 pattern) rather than
  new definition versions. Settings enter only with their consumer: Increment 1
  ([D513](#d513--volatility-surface-definitions-and-dated-absolute-default-shocks))
  introduces `model`, `solverPolicy` and `absolute` default shocks and switches
  D408 option analytics from the hardcoded 0.01 to that pinned default.
  Pre-definition stored surfaces remain immutable legacy history; migrations
  fabricate no definitions or defaults.
- **Per-product binding and worker fencing.** Each product resolves its surface
  definition through a certified, revisioned per-product binding in `market_data`
  (`SealMarketDefinitions` / `ReadMarketData`, pinning an exact immutable
  `(definition_id, definition_version)`). Valuation policies select the volatility
  source convention explicitly rather than repeating a per-product map. Because
  `openetrm_risk_worker` executes both `vol_surface_fit_v1` jobs and portfolio
  risk jobs, admission pins exact definition, shock-default, binding and surface
  revision identities and the worker verifies them through attempt-fenced SQL
  readers under current actor authority and a live lease (rather than inheriting
  `curve_shock_default_authority`'s blanket worker denial).
- **Shocks, dynamics and commodity arbitrage boundaries.** Parallel relative
  volatility shocks use `relative_annualized_volatility_parent_multiplicative_v1`
  (exact in `SignedRatio`, rounded once half-even to 30 places at
  `LatticeDecimal`); `vega` and `relativeVega` remain separate measures with
  distinct `ScenarioFactorUnit`s. `RiskEngine.WithLayer` re-resolves declared
  price steps when volatility shifts are applied. Sticky moneyness
  (`sticky_moneyness_model_v1`) transports along the smooth fitted model `σ̂`
  (`σ′ = σ_base + σ̂(k′) − σ̂(k)`, scaling to
  `(σ_base + σ̂(k′) − σ̂(k)) · (1 + h)` under a combined relative shock) so
  half/nominal/double finite-difference gamma does not diverge on `C⁰` node
  corners; P&L explain uses fixed-moneyness volatility changes under sticky
  moneyness to avoid double-counting skew. Calendar arbitrage checks and time
  interpolation apply strictly between slices sharing one underlying futures
  contract, never across seasonal delivery months; arbitrage checks require an
  explicit `report` or `refuse` choice on the definition.
- **Delivery sequence.** Increment 1 (definitions, absolute defaults and D408
  analytics — merged on `master`, D513) →
  Increment 2 (per-product binding and opt-in surface-backed valuation with exact
  `option_implied_volatility_held_v1` parity, solver-policy parity and
  `inputsRevised` staleness refusal — merged on `master`, D514) → Increment 4
  (parallel absolute and relative surface shocks, portfolio vega/relative vega,
  D408 relative default and `PriceSteps` refresh — merged on `master`, PR #461, D518) → scheduled close-triggered fitting (reusing the D493
  close-sweep pattern — pending in PR #462 on branch `vol-surface-close-sweep`, D521,
  before books adopt surface-backed valuation by default) →
  Increment 3 (sticky moneyness, explicit transport wing rules, dynamics-named
  Greeks and explicit option volatility P&L attribution — implemented locally on
  branch `vol-surface-sticky-moneyness`, D522) → Increment 5 (model-parameter and
  per-slice vegas) → Increment 6 (SVI and arbitrage checks) → Increment 7 (OTC
  coordinates and same-underlying time interpolation) → Increment 8 (curve
  volatility marks and explicit structured-transaction extrinsic bindings—gas
  exercise/swing, heat-rate calls, storage and toll extrinsic—sharing
  `PricingInputs.Volatility` so structured extrinsic positions and listed-option
  hedges reprice together under one surface shock; inter-month correlations and
  mean-reversion parameters remain separate explicit inputs).

Rejected. Baking the default shock into the immutable surface definition version
(changing a bump would break definition identity for consumers, matching D502's
rejection). Feeding piecewise-linear residual or total-variance `C⁰` corners at
nodes into finite-difference sticky-moneyness gamma (central gamma diverges as
`O(1/h)` and fails half/nominal/double stability). Checking calendar arbitrage or
interpolating total variance in time across slices with different underlying
futures delivery months. Repeating a per-product definition map on every valuation
policy instead of using a certified per-product binding. Adding unused
interpolation or arbitrage settings before their consumers exist, or backfilling
authored definitions and defaults in a migration. Skipping Increment 2's
valuation parity gate before dynamics or portfolio shocks, or bundling scheduled
fitting into Increment 2.

## D513 — Volatility surface definitions and dated absolute default shocks

Status: **merged on `master`** (PR #441, 2026-12-02; not yet deployed).
Implements Increment 1 of
[D512](#d512--volatility-surfaces-as-priced-market-objects) via migration
`0465_vol_surface_definitions.sql`. Extended to support `relative` default
shocks in
[D518](#d518--parallel-volatility-surface-shocks-relative-defaults-dual-vega-analytics-and-volatility-layered-price-steps).

Decided and implemented:

- **Versioned surface definitions and dated defaults in `market_data`.**
  `market_data.vol_surface_definitions`, `vol_surface_definition_versions`,
  `vol_surface_definition_requests`, `vol_surface_shock_defaults` and
  `vol_surface_shock_default_commands` store immutable identity, versioned drafts
  and published definitions (`model_id`, `solver_policy` matching the exact
  referenced `futures_option_products.exercise_style`), and dated `absolute`
  default volatility shocks (positive decimals, at most 18 fractional digits,
  exact half-step divisibility, canonicalized). Draft authoring requires
  `WriteMarketDefinitions`; atomic publication with a required revision-1 default
  shock and subsequent dated default revisions require `SealMarketDefinitions`;
  reading published definitions and shock defaults requires `ReadMarketData`.
  None of these operations requires `ReadTrades`.
- **Populated upgrade continuity without fabricated definitions.** Migration
  `0465_vol_surface_definitions.sql` adds nullable
  `(surface_definition_id, surface_definition_version, shock_default_id)` columns
  with all-null-or-all-non-null integrity to `trading.vol_surface_revisions`.
  Existing pre-0465 revisions stay intact and immutable as explicitly labeled
  legacy surfaces; migrations create no synthetic definitions or defaults (preview
  seeding publishes explicit synthetic demo definitions separately).
- **D408 option analytics consumption and worker fencing.** `POST /api/vol-surfaces/fit`
  requires an explicit published `surfaceDefinition: {id, version}`, resolves the
  active shock default revision at `(valuation_at, context)` and pins both
  identities in the job request. `sensitivities.volatilityBump` must match the
  pinned active default unconditionally at admission and at worker completion
  (`vol_surface_shock_default_mismatch` / `vol_surface_input`), removing D408's
  hardcoded `0.01` restriction. In the worker, `risk.read_vol_surface_fit_definition`
  verifies the pinned definition and shock default under an active attempt lease
  and current actor authority; `openetrm_risk_worker` holds no direct table grants
  or runtime reader grants on the new `market_data` tables. Changing the dated
  shock default produces a distinct `trading.vol_surface_revisions` row on refit
  while earlier cutoffs retain the earlier default and surface.
- **D238 fit retry across shock-default revisions.** `risk.vol_surface_fit_replay`
  and `risk.submit_vol_surface_fit` check exact request-id replay before current
  active-shock freshness so retrying an unconfirmed fit after a newer shock
  revision still returns its original job; mismatched replay payloads refuse with
  `409 risk_job_conflict`, while fresh submissions naming a superseded shock
  refuse with `vol_surface_shock_default_stale`.
- **Explicit multi-definition ambiguity refusal.** When `surfaceDefinition` is
  omitted and more than one distinct definition identity (including legacy) has a
  stored surface or fit job at the same close/instant, `security.read_vol_surface`
  and `risk.vol_surface_fit_job` raise `vol_surface_definition_ambiguous` rather
  than picking arbitrarily. Option chain/strategy consumers (`VolSurfaceStore.Surface`)
  propagate HTTP 422; `VolSurfaceStore.Read` and `VolSurfaceStore.Axes` probe
  inside a PostgreSQL `SAVEPOINT` and return `state: "definitionRequired"`,
  `ambiguous: true` with `definitions` populated so the caller selects an explicit
  definition.
- **Workbench presentation.** **Reference Data → Curves → Surface definitions**
  renders definitions and shock revision history in the shared filterable table
  (`data-grid.ts`) with readable names (no raw model or solver identifiers) and
  no `ReadTrades` gate. **Vol surfaces** adds an explicit published definition
  selector (never auto-selected), displays definition/shock/legacy/ambiguity
  notices, and passes the selected definition and offered active shock default on
  calibration.

Rejected. Letting `VolSurfaceStore.Read` silently pick the newest or sole
calibrated definition when multiple definitions exist at the same close. Checking
current active shock freshness before D238 replay (which broke retries whenever a
shock revision landed between admission and retry). Catching PostgreSQL ambiguity
exceptions inside `ReadBound` without a `SAVEPOINT` (which left the transaction
aborted with `25P02`). Falling back silently to `'american'` exercise style in
frontend helpers when catalog metadata omits `exercise_style`.

## D514 — Certified per-product volatility surface bindings and opt-in surface-backed option valuation

Status: **merged on `master`** (PR #441 with PR #448 integrated, 2026-12-02; not
yet deployed). Implements Increment 2 of
[D512](#d512--volatility-surfaces-as-priced-market-objects) via migration
`0466_vol_surface_bindings.sql`.

Decided and implemented:

- **Certified per-product bindings in `market_data`.**
  `market_data.vol_surface_bindings` and `market_data.vol_surface_binding_commands`
  record revisioned bindings from one exact `ref_data.futures_option_products` row
  to one exact published `(definition_id, definition_version)` of the same option
  product. Bindings ride `trading.publications` / `trading.knowledge_receipts`
  (adding zero new `xid8` columns) and enforce D238 request-id replay/conflict,
  head-based same-fact idempotency (`changed: false`), D375 knowledge cutoffs and
  monotonic `effective_at` revisions. Reading bindings and paged history requires
  `ReadMarketData`; recording revisions requires `SealMarketDefinitions` in a
  current human write context (no `ReadTrades`, agents and `openetrm_risk_worker`
  denied, with a `DEFERRABLE INITIALLY DEFERRED` commit trigger enforcing live
  authority and grant deadlines at `COMMIT`). Migration
  `0466_vol_surface_bindings.sql` fabricates zero synthetic bindings.
- **Explicit opt-in surface-backed option valuation (`vol_surface_bound_v1`).**
  `option_implied_volatility_held_v1` (`base`) remains the default option valuation
  policy with no automatic switch. Selecting `vol_surface_bound_v1`
  (`surface-bound-v1` on Risk) resolves each held option product's active certified
  binding at `(context, valuationAt)`, loads its stored surface revision through
  `security.read_bound_vol_surface`, and prepares `FuturesOptionMarketBinding` from
  `SurfaceAnchorVolatility` (with `CalibrationTreePrices == 0`) or
  `IntrinsicFallback` while keeping `FuturesOptionInstrument` completely unaware of
  surfaces, definitions or shocks (`OptionCalibration.AnchorVolatility` /
  `PricingInputs.Volatility` boundary). Surface-backed receipts record
  `surface: { bindingId, definitionId, definitionVersion, surfaceRevisionId }` and
  omit `iterations`, `upperBound` and `residual`.
- **Exact refusal contracts and freshness verification.**
  - Unbound option product: `vol_surface_binding_missing`.
  - No fitted surface for the bound definition at the close: `vol_surface_missing`.
  - Valuation numerical policy differs from the bound surface's `solverPolicy`
    (for example Leisen-Reimer against a CRR surface, or American vs European
    mismatch): `vol_surface_solver_policy` (enforced in both SQL admission/worker
    reads and managed valuation).
  - Revised inputs (`inputsRevised`), valuation instant mismatch, observation pin
    drift, duplicate series entries, or futures/settlement/discount drift
    (including `SurfaceExpiry.DiscountToExpiry` recorded at fit time and compared
    against the valuation discount factor): `vol_surface_stale`.
  - Lifecycle, physical-delivery, cash-funding, economic projections, and
    close-automation / generated pilot-close profiles (`CloseBookRiskJobs`,
    `PilotCloseJobs`, `PilotCloseProcessor`, and SQL trigger
    `automation.guard_pilot_close_vol_surface` on `automation.pilot_close_profiles`):
    refused with `option_policy`.
- **Bit-for-bit parity gate.** Base PV and every sticky-strike shocked value
  (up/down P&L, delta, gamma) on listed American (CRR) and European (Black-76)
  option books under `vol_surface_bound_v1` equal `option_implied_volatility_held_v1`
  bit-for-bit, including gap-expiry anchors and `at_intrinsic` fallback series,
  with `CalibrationTreePrices == 0`.
- **Immutable risk-job surface pinning and attempt-fenced worker replay.**
  Retained portfolio `risk.jobs` under `vol_surface_bound_v1` pin exact
  `(definition_revision_id, reference_catalog_id, reference_revision_id, product_code, binding_id, definition_id, definition_version, surface_revision_id)`
  rows in `risk.job_vol_surfaces` via `AFTER INSERT` trigger
  `risk.retain_vol_surfaces()` (including supplemental option markets on excluded
  positions). `openetrm_risk_worker` holds zero direct table `SELECT` grants on
  `vol_surface_bindings`, `vol_surface_binding_commands`, `job_vol_surfaces` or
  `vol_surface_revisions`, and reads only those exact pinned revisions through
  `risk.read_job_vol_surfaces(job_id, token)` under live lease and current actor
  authority — never reading latest bindings or refits. Freshness lookups use
  `MATERIALIZED` candidate CTEs over `trading.vol_surface_inputs` and
  `observations_history` for deterministic sub-millisecond execution at the job's
  exact `security.coordinates_from_inputs` cutoffs.
- **Workbench presentation.** **Reference Data → Curves → Surface definitions**
  adds a **Product bindings** section (`vol-surface-definitions.ts`,
  `vol-surface-definitions-model.ts`) listing option products and their active
  bound surface definition in the shared filterable table (`data-grid.ts`), opening
  each product's binding history table and `SealMarketDefinitions` record form
  without `ReadTrades` (leaving target definition blank until explicitly chosen,
  and showing `No close selected` when no `As of` snapshot is active). Risk option
  valuation summaries (`risk-results.ts`) display bound surface revision counts
  when `scenarioPolicy === 'vol_surface_bound_v1'`.

Rejected. Automatically switching booked option valuation or generated pilot closes
from `option_implied_volatility_held_v1` to `vol_surface_bound_v1` before scheduled
close-triggered fitting exists. Letting `openetrm_risk_worker` resolve the latest
product binding or latest fitted surface at execution time instead of pinning exact
revisions at job admission. Accepting a stored surface whose discount factor or
observation pins drifted since fitting, or matching D238 same-fact idempotency
against superseded historical binding revisions instead of the current head.

## D515 — Settlement terms per agreement and the counterparty statement read

Implements Phase A of P46 for physical gas, in the Settlements workspace D507 shares
with P46. It adds the `ReadSettlementStatements` permission and the role D507 leaves
to P46; D507's cross-product view (P47) remains a later read in the same workspace. Settlement terms are their own record,
revisioned by agreement code. Each revision pins, as evidence, the agreement's
current revision, and states five things:

- the procedure: each payee invoices, or one named party issues a net statement;
- `agreement_delivery_month_v1` as the scope policy;
- `physical_gas` as the only product;
- the due grouping: by native due instant, or by local due date under one exact
  published clock capture;
- `no_tax_lines_v1` as the tax treatment.

**Which revision governs.** Terms take effect by delivery month. A month is
governed by the revision with the latest effective month at or before it, then the
highest revision, among those known at the knowledge cutoff.

**Saving.** Saving needs `ManageAgreements` on working data.

- A retried operation returns its first outcome.
- Terms identical to the current head return that head.
- Any other save is a new revision against the expected head.

**The statement read.** `POST /api/settlements/statements/read` returns, for one
delivery month, one statement per legal entity, counterparty and agreement. It is
built from the gas monthly bills and adjustment notes already issued, and assesses
each trade's month exactly as its bill read does.

- A trade belongs to the agreement its latest visible revision was admitted under.
- A documented determination belongs to the agreement its own trade revision was
  admitted under. Matching parties never place a trade.
- Each line is one trade document, booked direction and due instant.
- Due rows total receive and signed pay amounts per currency and due group. A net
  appears only under a netting procedure. Nothing is rounded again.

**Refusals and exceptions.**

- A statement is refused, in this order, when:
  - a trade of the parties has no admission (`agreement_unresolved`);
  - a bill's determinations resolve to another agreement (`bill_spans_agreements`);
  - no terms govern the month for gas (`settlement_terms_required`);
  - one currency code appears under two reference revisions
    (`currency_revision_mismatch`);
  - a due instant falls outside the governing clock's captured coverage
    (`settlement_clock_coverage`).
- A statement is incomplete while a trade's monthly bill is not issued.
- Determinations awaiting a trade adjustment note are named but do not block.
- Payments monthly bills do not cover are listed with their reason.
- The read is bounded to 256 gas trades active in the month, matched on each
  trade's latest visible revision. Terms revisions are selected by knowledge
  alone, since their effective month carries their business meaning.

**Screens.** A Settlements sidebar group lists a Statements page that reads a
chosen month in the header's context and shows each statement, its due rows,
lines, exceptions and uncovered payments as the backend returned them. The
Parties page records terms revisions through an explicit form with no preselected
choice.

**Authority.** Migration 0467 adds `ReadSettlementStatements` and an opt-in
`settlement_officer` role. The role carries the D501 trade-reader prerequisites
and `ReadTradeParties`, and no principal receives it automatically.

**Departures from the P46 draft.** These were decided while building and are
recorded in the design and in the [contract](settlement-statements.md):

- terms take effect by month rather than by instant over gas-day intervals;
- a statement is per agreement and month, with currencies as sections;
- membership comes from admissions, not per-binding coverage;
- one bounded read replaces the proposed list and preview.

Rejected:

- Resolving terms at each gas day's instant. It needs every trade's gas-day clock
  and a refusal for a change inside a month, while settlement terms change from a
  delivery month in practice.
- Placing an unadmitted trade under an agreement by matching its parties. Several
  agreements can cover the same parties.
- Inferring a due grouping zone from the agreement or the user's profile. The zone
  is an exact published clock or nothing.
- Keeping the agreement table's `UNIQUE(code, fact_hash)` acknowledgement for
  terms. Restating earlier terms after a different revision must make them govern
  again, not return the superseded row.

## D516 — Economic equivalence, unit-instrument reuse and cross-instrument Side sharing

Decided by the owner, 2026-12-02. Elevate unit-level instrument reuse and
external quantity scaling (D11, D20–D21, D145–D147) to an enforced baseline
contract alongside the bitemporal ledger, the connected dependency graph,
immutable scenario layers / ephemeral runtime contexts and D417's `Instrument`/`Side`
composition boundary.

1. **Front-door architectural prominence:** `README.md`, `docs/architecture.md`
   and `docs/instrument-contracts.md` present the four founding pillars together
   and define explicit product reuse classes and mandatory acceptance gates for
   scalable products.
2. **Additive canonical deduplication (no database reset):** Standardized listed
   and cash contracts keep deterministic SHA-256-prefix GUIDs (`ContractIdentity`
   / `security.*_id`). Composed scalable contracts (swaps, PPAs, heat-rate call
   options and REC forwards) reuse `instrument_id` atomically on booking by
   economic candidate key or `sha256` digest plus exact canonical equality, with
   separate per-trade `binding_id`s so repeated trades across books never
   collide or rewrite existing `instrument_id` rows. Booked physical gas, crude
   and LNG trades preserve their trade-owned physical delivery schedules while
   sharing immutable economic `trading.sides` via `economic_digest`.
3. **Cross-instrument immutable Side sharing:** Within one scenario's
   `ValuationPortfolio.PV` run, distinct instruments sharing an immutable `Side`
   without trade-specific binding/operating/retained state (such as OTC swaps
   with different fixed strikes sharing one `FloatingSide`) reuse that Side's
   `SideValuation` after verifying the calling instrument's complete declaration
   fence, exact discount provider, calculation clock and snapshot. Unsettled
   swaps share per-(currency, discounting) discount providers and deduplicate
   instrument/Side hydration per authorized read.
4. **Unpaid cash bindings:** Completely unpaid nonzero-quantity
   `CashPaymentInstrument` bindings (including unpaid listed-option premiums)
   with no coverage, binding-specific discounting or option pricing bindings
   retain their per-trade `RecordedCashValuation` in `Setup.BindingStates`
   (preserving accounting and lifecycle projections) while sharing one unit
   scope per `(ValuationId, SourceContextId, KnownThrough)` inside
   `ValuationPortfolio`; paid, part-paid, zero-quantity and binding-discounted
   holdings keep isolated per-binding scopes.
5. **Automated conformance & measurement:** Managed reflection checks, cross-book
   booking/risk integration checks and before/after synthetic benchmarks enforce
   the contract across supported scalable products; see
   [unit instruments and trade bindings](instrument-contracts.md#economic-equivalence-and-unit-reuse-d516).

## D517 — A PPA booking gives the page back once it is saved

Selected by the owner on 2026-12-02. Supersedes D479 for a Blotter read that
follows a PPA booking, amendment or termination made from the Blotter's panel;
first loads and refreshes keep D479. Other product tickets keep reading the
whole valued Blotter before opening the trade until they have a reader of their
terms from booked facts.

**Release on a durable receipt.** The PPA page treats a write as saved only
when its reply names the trade the request names (any trade, for a new
booking), an integer revision of at least one and the revision's bindings, each
once. Any other reply, and a failed or unknown one, keeps the retained request
for `ppa/status` reconciliation, as before. A durable receipt hands the
trade to the Blotter. The Blotter reads its directory and the booked position
facts at a new knowledge cutoff, draws them, opens the trade's terms from them
and gives the page back. Its values are read in the background.

- Facts are ordered by trade reference, so a new trade, or one of its
  bindings, can sort past the first page. They are read on, three pages in all
  at most, until they hold every binding the receipt names; a pivot view reads
  no further than the first. Past that, or when the selection ends without
  them, no booked rows or details are drawn from the facts. A grid already on
  screen stays, marked stale and labelled with the read it came from; a first
  read draws only the first page, as D479 draws it. The page is given back
  saying the trade is saved at its revision, is not among the rows read so far,
  and appears when the values are read if the view's selected books hold it.
  The page does not judge the book scope itself, which is the backend's. The
  whole selection is never drawn in its place.
- A revision that leaves the trade no positions, as a termination from its
  start does, is looked for nowhere and draws no booked rows: a grid already on
  screen stays as it is, stale and labelled with the read it came from, and the
  page says the trade is saved at its revision and holds no positions.

- The booked rows come from the server's facts read, never from the ticket's
  form. Their Mark and Value cells say `Valuing…`, never blank or zero, and are
  distinct from the final unvalued reasons a valued row states (D220). The
  booked trade's row says `Saved · revision N`.
- A grid already on screen gives way to the booked rows at once rather than when
  the valuation completes. The header labels them with their own cutoff.
- The details open on the trade's Terms from its booked facts: its PPA terms and
  history read at the facts' cutoff, `Saved · revision N`, and `Valuing…` where
  the value is shown. The valuation's measure and pending-actuals rows are the
  valued position's to state. A trade that holds several positions, as an
  amendment can leave, opens the one its receipt names when it names one alone;
  otherwise the page asks for one to be chosen, and each booked row opens its
  own position by pointer or keyboard, marked open as a grid row is.
- The booked rows and their details belong to the read that follows the
  booking. Any other read of the Blotter, a Refresh, an Apply or a newer
  booking, succeeding or failing, closes details drawn from booked facts and
  draws no booked rows, whether or not its own facts hold its trade. The Retry
  of the same booking over a grid on screen keeps them; a Retry of a first read,
  which has no grid to keep, closes them as any first read does. Values a
  superseded read returns replace nothing.
- The valued read carries a later cutoff. When it completes, the grid, its
  totals and the header label replace the booked rows together, and the details
  draw the valued position. A row is never patched into a grid labelled with
  another cutoff.
- A failed valuation leaves the rows saved and not valued: their cells say
  `Valuation failed · ` and the error's code, or its stated reason when it has
  no code, and the status line states both beside Retry, which reads the same
  booking again. The saved mark stays separate from the failure.
- Values that arrive while something holds the page's values (as for a deferred
  update) wait: the assistant's work on the page, an open dialog, edits in the
  details, a trade or risk request whose outcome is unconfirmed, or an
  operation open in the details. The rows stay pending, saying `Values
  waiting`, and the status line names what holds them, as one hold gives way
  to another, until nothing does; a newer read makes them moot.
- Export is not offered while rows are pending, and says so. The assistant's
  page report names the booked trade the details show, at the revision its
  facts hold; the assistant's own reads remain the server's.

**Totals while rows are valuing.** The summary strip, totals, pivots and charts
kept from the previous read stay visible, marked `Totals at the previous
knowledge cutoff, <instant>` with why they still are: the positions are being
valued, could not be counted or valued, or their new values wait. They are never
shown as current beside the booked rows. A pivot view keeps its previous pivot,
marked the same way, and draws no booked rows. A grid kept on screen keeps the
header label of the read it came from until a read replaces both, also when no
booked rows are drawn over it or its facts read fails. That label and the
header's knowledge cutoff show seconds, since two reads can share a minute, and
the header keeps the exact cutoff it shows.

**The PPA page reads nothing the Blotter hides.** When the Blotter takes the
trade over, the PPA page reads neither its catalog nor the trade's inspection.
It drops the inspection it held and is marked stale: opened again, it reads its
frames and catalog at a fresh cutoff, and while it stays open every read at its
cutoff (listing, inspection, valuation, preview, pricing) reads the catalog
again first, so its directory never leaves out the saved trade. A read whose
page changes meanwhile stops, and the page stays stale. Only a page at the
catalog's own cutoff becomes stale: a cutoff the person chose, before or after
the save, is kept, and a read at it shows what was known then, so a cutoff
earlier than the save leaves the saved trade out, as a historical read
should. Without a Blotter to take over, it reads the catalog again and
inspects the trade, as before; so does a Blotter popped out to its own window,
which reads nothing in the main window.

The trade grid's first reconfigure after it was built moved every column,
because the transient curve and Risk lens columns, which a saved view never
keeps, were placed differently in its first layout than in later ones, and
Tabulator lays every row out again for each column it moves. Every layout now
places them beside the columns they belong to, so the curve column sits after
Value in every trade grid, and a changed order in any ungrouped grid replaces
the columns in one step, restoring each column's width and visibility and
sorting again. A failed read's status line also states the error's code. All
are display only.

No schema, permission or server change: a read of one trade's facts would need
one, and is not part of this decision. Rejected: deciding in the page whether
the view's books hold the trade, which would repeat the backend's book scope
rule; rows drawn from the ticket's form; patching the new row into the kept
grid; hiding or zeroing the previous totals; blank or zero value placeholders;
keeping the hidden PPA reads; reading every page of facts for the trade.

## D518 — Parallel volatility surface shocks, relative defaults, dual vega analytics and volatility-layered price steps

Status: **merged on `master` (PR #461, 2026-12-03)**; not yet deployed.
Implements Increment 4 of
[D512](#d512--volatility-surfaces-as-priced-market-objects) via migration
`0470_vol_surface_shocks.sql`.

Decided and implemented:

- **Relative volatility default shocks (`(0, 0.5)`, half-divisible).**
  `market_data.vol_surface_shock_defaults` and `market_data.vol_surface_shock_stated`
  admit `basis = 'relative'` alongside `basis = 'absolute'` (migration
  `0470_vol_surface_shocks.sql`, `VolSurfaceShockDefault.SupportedBases`).
  Absolute defaults require `0 < amount < 1`; relative defaults require
  `0 < amount < 0.5` so the double step `1 - 2h > 0` remains strictly positive
  with exact half-step divisibility (`decimal` up to 18 places). `POST /api/vol-surfaces/fit`,
  `risk.submit_vol_surface_fit`, `risk.read_vol_surface_fit_definition` and
  `trading.record_vol_surface_revision` pin and verify both `volatilityBump` and
  `volatilityBumpBasis` against the active shock default (with legacy pre-0470
  fit requests omitting `volatilityBumpBasis` accepted only when the pinned
  default is `absolute`).
- **Single-axis dual `vega` and `relativeVega` D408 option analytics.**
  `FuturesOptionSensitivities` replaces its bounded 64-shift chunk loop with one
  parallel surface axis (`ParallelVolatilitySensitivityInput`) over
  `±h/2, ±h, ±2h` under the surface's active `absolute` or `relative` default
  shock and computes both `Vega` (per 1 vol point = `0.01`, `CCY / vol pt`) and
  `RelativeVega` (per 1% of vol = `0.01`, `CCY / 1% vol`) from the same sampled
  scenarios without doubling tree solves, rounding once half-even to 18 decimal
  places. `OptionPositionAnalytics` and `OptionStrategyRead` carry `relativeVega`
  strictly separate from `vega` (reporting `not_recorded` rather than zero for
  pre-0470 stored surfaces).
- **Parallel surface shocks and non-commuting volatility stress layers.**
  `VolatilityInput` carries an optional `SurfaceId` (declared consistently across
  vanilla, physical and cash futures-option bindings via `ReferenceVolatility`)
  so `FuturesOptionInstrument` stays surface-shock-unaware while
  `ConnectedScenario` folds sequential root-to-leaf additive
  (`annualized_volatility_parent_additive_v1`, `σ + h`) and
  parent-multiplicative
  (`relative_annualized_volatility_parent_multiplicative_v1`, `σ · (1 + h)`,
  `h > -1`) shifts in exact `SignedRatio`, rounding once half-even to 30 places
  at `LatticeDecimal` and preserving byte-identical `Scenario.Id` SHA-256 digests
  whenever `VolatilityShifts` is empty. `RiskEngine.CalculateExact` evaluates
  `ConnectedVolatilityBump` axes alongside curve bumps on the shared base PV,
  returning `ScenarioFactorUnit.AnnualizedVolatility` (`vega`, `CCY / vol pt`)
  and `ScenarioFactorUnit.RelativeVolatility` (`relativeVega`, `CCY / 1% vol`)
  as distinct measures never labelled `delta` and never summed together.
- **Portfolio Risk admission, policy fence and worker replay.**
  `PortfolioRiskPreview.Catalog` exposes bound `volSurfaceTargets` with each
  surface's active `shockDefault` under `vol_surface_bound_v1` (empty under
  `option_implied_volatility_held_v1`). Interactive `POST /api/portfolio/risk`
  and queued `risk.jobs` (`risk.submit_portfolio_risk_job`) admit optional
  `volatilityBumps` (supporting vol-only runs, mixed curve+vol runs, and both
  `absolute` and `relative` on one surface, refusing duplicate `(surface, basis)`
  pairs) and `volatilityStress` (sharing the 16-layer `MaxStress` bound,
  refusing relative shifts `≤ -1` with `risk_stress` / `risk_axis_input` and
  non-positive shifted volatilities with `scenario_volatility`). Non-sensitivity
  methods (parametric, historical, Monte Carlo, economic) and
  `option_implied_volatility_held_v1` refuse surface volatility shocks/stress
  explicitly (`vol_surface_shock_policy` under `option_implied_volatility_held_v1`).
  Joint scenarios also admit `relative_annualized_volatility_parent_multiplicative_v1`
  (`h > -1`) and validate direct volatility shifts on top of any parent
  `volatilityStress` layers; `options/strategy/analyze` requires explicit
  `volatilityBumpBasis` (`option_sensitivity_policy`). Queued jobs report
  `bumps + volatilityBumps` in `risk.summary_inline_report` (`shocks`) and replay
  bit-for-bit in `openetrm_risk_worker` against their pinned `risk.job_vol_surfaces`
  revisions with `CalibrationTreePrices == 0`.
- **Volatility-layered `PriceSteps` refresh.**
  `FuturesOptionInstrument.ResolvePriceSteps` reads active scenario volatility
  through `PricingInputs.Volatility`; `RiskEngine.WithLayer` and
  `PortfolioRiskPreview.RequireTwoPriceSteps` re-resolve `DeclaredPriceSteps`
  under applied `volatilityStress` layers before curve stress scaling and
  two-step bump validation.
- **Workbench presentation.** **Surface definitions** adds explicit blank-initial
  shock basis selectors (`absolute` / `relative`) for publishing and dated
  revisions; **Vol surfaces**, **Options** (readout, `Rel. vega` column in
  Positions, separate `Relative vega` tile in Strategy) and **Risk** (custom
  bound surface shock controls with explicit `Use active default` opt-in,
  volatility child stress controls, and separate `Vega` / `Relative vega` charts,
  tables and detail panels) keep presentation strictly separate from business
  calculations with zero silent defaults.

Rejected. Labelling `vega` or `relativeVega` as `delta`, or plotting/summing
`CCY / vol pt` and `CCY / 1% vol` on one axis. Doubling D408 tree solves to
measure `vega` and `relativeVega` separately. Checking `RequireTwoPriceSteps`
against unstressed base-volatility tree steps after volatility stress layers
enlarged the lattice spacing. Auto-submitting active default shocks without an
explicit user action, or silently admitting volatility surface shocks under
`option_implied_volatility_held_v1`.

## D519 — Unified exchange/market connector contracts, margin methodology adapters and synthetic loopback proxies

Status: **merged on master in PR #468 (2026-12-03)**; not deployed.
Zero database schema migrations and zero new third-party package
dependencies.

Decided and implemented:

- **Unified provider-agnostic connector ports and centralized facade (`OpenEtrm.MarketData.Connectors`).**
  Defines `IExchangeTradeCaptureConnector`, `IMarketSettlementConnector`,
  `IIntervalPriceConnector`, `IReferenceDataConnector`,
  `IClearingStatementConnector` and the centralized `ExchangeConnectors` static
  validation facade with explicit `ConnectorDescriptor`, `ConnectorProvenanceKind`
  (`OfficialExchangeApi`, `OperatorRetainedFile`, `SyntheticProxy`),
  `ConnectorEvidenceDocument`, `ConnectorBatchReceipt` (strict PostgreSQL
  microsecond UTC bounds `>= 1970-01-01T00:00:00Z`, canonical input/output
  SHA-256 digests, `TradingEnabled = false`), getter-only immutable domain
  records, D238 execution deduplication/conflict classification including
  in-batch revision tracking (`TradeCaptureReconciler.Classify`) and strict
  account/segregation/currency/position-VM clearing reconciliation
  (`ClearingStatementReconciler.Reconcile`). Date-only settlement feeds retain
  `ObservedAtUtc = null` rather than inventing midnight UTC instants; wire UTC
  instants parse strictly via `TradingInstant.Parse`.
- **Clean-room exchange/market wire adapters and synthetic loopback proxies
  (`OpenEtrm.Api.Connectors`).**
  Implements `CmeStpTradeCaptureAdapter` (XXE-hardened FIXML `TrdCaptRpt`),
  `IceTradeCaptureAdapter` (FIX 4.4 third-field `35=AE` with canonical positive
  tags, wire-byte `BodyLength` and mod-256 `CheckSum` verification),
  `BrokerDropCopyTradeCaptureAdapter` (`openetrm_trade_capture_v1` JSON with
  cursor forwarding), `CmeSettlementPriceAdapter`, `IceSettlementPriceAdapter`,
  `CmeClearingStatementAdapter`, `IceClearingStatementAdapter`, plus unifying
  wrappers over existing `PowerPriceClient` (`IsoPowerIntervalConnector`) and
  `CmeReferenceCapture` / `IceReferenceCapture` (`CmeReferenceDataConnector`,
  `IceReferenceDataConnector`). Every wire adapter enforces exact query-scope
  matching, non-loopback HTTPS for official endpoints, credential hiding and
  control-character/colon validation, duplicate-JSON-key rejection, bounded
  response bytes/records, timeout/stream error mapping and anti-spoofing refusal
  of `X-OpenEtrm-Synthetic-Proxy` in response/content/trailing headers in
  official mode.
- **Margin methodology adapter ports, centralized facade, clean-room evaluators,
  native PV scenario scan and proxy clients (`OpenEtrm.MarketData.Margin`,
  `OpenEtrm.Api.Margin`, `tools/OpenEtrm.ExchangeDemo`).**
  Defines `IMarginMethodologyAdapter`, `MarginAssessmentReceipt` (distinct
  `EffectiveDate` and `PublicationDate`, explicit `MarginResultKind`,
  `IsOfficialClearingStatement = false` for calculators, exact currency-checked
  `ExactMoney` totals and signed group offset differences), centralized
  `MarginAssessment.CalculateAsync` validation and fail-closed
  `MarginAdapterRegistry`. Implements:
  - `SpanRiskArrayParser` + `SpanRiskArrayEvaluator` (`clean_room_span_risk_array_v1`):
    16-scenario risk arrays using exact `SignedRatio` rational math, explicit
    extreme-move cover fraction, intra-commodity calendar spread tiers,
    spot/delivery charges, inter-commodity spread credits, net-short Short Option
    Minimum floor, explicit NOV policy (per-leg isolated in gross accounts),
    maintenance-to-initial ratio, strict `EffectiveDate`/knowledge-cutoff
    validation and gross vs net account segregation.
  - `NativeScenarioScanMarginAdapter` (`native_futures_pv_scenario_scan_v1`) +
    `SyntheticScenarioMarginDemo` + offline CLI `tools/OpenEtrm.ExchangeDemo`:
    reprices real `FuturesMarketBinding` / `FuturesMarginState` holdings once
    through native `RiskEngine.Prepare` + `RiskEngine.CalculateExact` under
    shared `QuoteBump` shocks across explicit D375 knowledge cutoffs.
  - `StandardizedScheduleMarginAdapter` (`bcbs_iosco_standardized_schedule_v1`,
    direction-bound NGR in exact rational `ExactMoney`) and
    `IsdaSimmMarginAdapter` (`clean_room_simm_sensitivity_v1`, scale-normalized
    30-digit fixed-point `LatticeDecimal.Sqrt()` Delta sensitivity aggregator
    without double rounding; explicitly refuses `Vega`/`Curvature` and
    multi-tenor IR/Credit curve netting).
  - External HTTP/JSON proxy clients `CmeSpan2MarginAdapter` (`cme_span2_api_v1`),
    `IceIrmMarginAdapter` (`ice_irm1_api_v1`, `ice_irm2_api_v1`) and
    `ExternalSimmMarginAdapter` (`isda_simm_external_api_v1`), transmitting
    explicit UTC valuation/knowledge cutoffs, validating response
    `publicationDate` and nested JSON structure, and paired with explicitly
    synthetic loopback `HttpMessageHandler` proxies requiring
    `AllowSyntheticProxy = true` and stamping `MarginResultKind.SyntheticProxy`.
- **Clean-room licensing and non-fallback boundary.**
  Ships zero proprietary exchange SDKs/binaries, restricted schema dictionaries,
  copyrighted risk-array/parameter files, ISDA calibration weights or real
  market data. Open-source code grants no exchange API access, data distribution
  rights or methodology license. Missing credentials, entitlements, parameters
  or provider availability always raise structured `MarketDataException` errors
  and never fall back silently to a synthetic proxy or internal scan.

Rejected. Shipping proprietary exchange SDKs or copyrighted SPAN/IRM/SIMM
parameter files in a public Apache-2.0 repository; allowing a failed official
margin API call to fall back silently to a synthetic proxy; marking synthetic
proxy or local evaluator receipts as official clearing statements; adding
unconsumed PostgreSQL connector/margin tables before a persisted consumer is
selected; or bypassing exact scope/UTC/checksum verification on wire intake.

## D520 — Public gateway crawlability, bounded installation pages, 404 on unknown paths and noindex for the hosted workspace

2026-12-03. Extends D163, D382, D385 and D388 so public installations serve
explicit crawlability metadata and optional static subpages while returning 404
for unknown paths and keeping sign-in and workspace routes out of search
indexes.

- **Crawlability files from `LANDING_ROOT`.** `deploy/nginx.conf.template` adds
  exact `GET`/`HEAD`-only routes for `/robots.txt` (`text/plain; charset=utf-8`)
  and `/sitemap.xml` (`application/xml; charset=utf-8`) backed by regular files
  in `${LANDING_ROOT}` with `disable_symlinks on`, `log_not_found off`,
  `${LANDING_HEADERS}` and five-minute public caching (`public, max-age=300`).
  Absent files return 404 without reaching the upstream application. The neutral
  default site in `site/` ships a host-free `site/robots.txt` disallowing
  `/app`, `/auth`, `/api` and `/examples`; installations supply their own
  `Sitemap:` line and `sitemap.xml`.
- **Bounded installation subpages.** Optional operator-installed static pages
  live as regular files under `${LANDING_ROOT}/pages/<slug>.html` for single
  lowercase slugs `[a-z0-9][a-z0-9-]*`, served at `/<slug>` (`text/html;
  charset=utf-8`, `Cache-Control: no-store`, `${LANDING_HEADERS}`, `GET`/`HEAD`
  only, symlinks refused and absent slugs returning 404 silently). Exact
  application routes (`/app`, `/auth`, `/api`) always take precedence and cannot
  be shadowed by a file in `pages/`.
- **Explicit upstream routing and 404 fallback.** The gateway proxies only the
  known application entrypoints (`/app`, `/app/` canonicalization),
  authentication endpoints (`/auth`, `/auth/login`, `/auth/`), built workspace
  assets (`web/build.mjs` outputs and `/vendor/`) and API routes (`/api`,
  `/api/`, `/examples/`). Unmatched paths hit `location / { return 404; }`
  instead of reaching the upstream sign-in redirect. As defense in depth,
  `OpenEtrm.Api` redirects unauthenticated non-API/non-auth requests to `/auth`
  only for `/` or existing regular files in `webRoot`
  (`HostedAuthentication.IsWorkspacePath`), returning 404 otherwise.
- **`noindex, nofollow` on workspace and sign-in routes.** Server-level
  `X-Robots-Tag: noindex, nofollow` in `deploy/nginx.conf.template` applies to
  all proxied application, authentication and API routes while public locations
  override response headers with `${LANDING_HEADERS}` and remain indexable.
  `HostedAuthentication.Page` also emits `<meta name="robots" content="noindex,
  nofollow">` and hosted API responses set `X-Robots-Tag: noindex, nofollow`.

Rejected. Proxying unknown paths through `location /` to the upstream sign-in
redirect (which caused missing URLs, `/robots.txt` and `/sitemap.xml` to follow
redirects into 200 HTML sign-in pages). Hardcoding installation-specific
marketing page slugs in the public gateway template (D385).

## D521 — Scheduled close-triggered volatility surface fitting sweeps

Status: **merged on `master` via PR #466**; not yet deployed.
Implements Phase B ("Scheduled close-triggered fitting") of
[D512](#d512--volatility-surfaces-as-priced-market-objects) via migration
`0472_vol_surface_close_sweeps.sql`.

Decided and implemented:

- **Dedicated `vol_surface_close_sweep_v1` operation with minimal authority and
  no trade mutation.** Reuses the D493 close-sweep pattern on a dedicated
  operation rather than `lifecycle_action_v1`, requiring strictly
  `RunJobs`, `ReadMarketData`, `ReadTrades` and `PublishMarketData` on both the
  enrolling/owning human principal and the executing scoped service principal
  (never `AmendTrade`, `BookTrade` or gas holdings permissions). Both
  `kind = 'agent'` and `delegation_id IS NOT NULL` are refused at choices,
  enrollment, scheduling, context issuance, report reads and commit triggers.
  `security.has_permission` and `security.authority_until` are wrapped (guarded
  by exact SHA-256 upgrade checks alongside `automation.*` and
  `risk.authorized(risk.jobs)`) so a sweep run context exposes only those four
  permissions even if the service principal holds wider grants.
- **Strict write-scope and deferred-seal boundaries.** Inside a sweep run
  context, statement-level `BEFORE INSERT` triggers block non-fit
  `PublishMarketData` writes (`market_data.market_closes`,
  `market_data.observations`, `trading.vol_surface_revisions`),
  `save_vol_surface_sweep_enrollment` refuses self-enrollment
  (`vol_surface_sweep_enrollment_scope`), `vol_surface_sweep_fit_guard`
  (`BEFORE INSERT ON risk.jobs`) enforces that any submitted job is
  `vol_surface_fit_v1` for the waiting close, enrolled exact-version target and
  exact profile sensitivity policy/bump settings, and the deferred commit
  trigger `vol_surface_sweep_fit_sealed` requires every inserted `risk.jobs` row
  to be paired with a sealed `vol_surface_sweep_children` +
  `vol_surface_sweep_scan_results` receipt in the same transaction.
  `risk.authorized(risk.jobs)` is wrapped so any queued child fit in
  `vol_surface_sweep_children` stays bound to live human enrollment owner
  authority and non-cancelled sweep state.
- **Explicit exact-version enrollment and D493 close cursor.**
  `automation.vol_surface_sweep_profiles`, `vol_surface_sweep_enrollments`,
  `vol_surface_sweep_targets` (exact-version FK to
  `market_data.vol_surface_definition_versions(catalog_id, definition_id, version)`),
  `vol_surface_sweep_progress`, `vol_surface_sweep_scan_results`,
  `vol_surface_sweep_dispatches`, `vol_surface_sweep_children`,
  `vol_surface_sweep_admissions` and `vol_surface_sweep_commands` (all owned by
  `openetrm_security_owner` with forced RLS and immutability triggers except
  cursor progress) persist explicit session, `[from_day, to_day)` (`≤ 366` days),
  targets (`1..64` published definitions), sensitivity policy
  (`option_sensitivities_layers_v1`) and bump parameters, `page_limit` (`1..8`),
  `dispatch_limit` (`1..page_limit`) and polling interval (`60..3600` seconds).
  Enrollment saves are D238-idempotent with catalog-scoped payload replay and
  `job_conflict` on changed payloads; generic `automation.update_job` is refused
  via `edit_reason`; same-session revisions preserve `swept_order` while
  changing sessions resets it to `0`.
- **Unconfigured sessions fit nothing; replacement closes refit; standard
  `risk.jobs` execution.** `automation.vol_surface_sweep_close(profile)` selects
  current committed in-force closes for the enrolled session and window with
  `publication_order > swept_order` (without being blinded by a single-day bound
  `market_context_id` when chaining across business days). Unconfigured
  sessions never match; superseding a close with a replacement close mints a
  higher `publication_order` in force and triggers fresh `vol_surface_fit_v1`
  dispatches into `risk.jobs`, executed by the existing `openetrm_risk_worker`.
  Per-target savepoints record deterministic target refusals (for example
  `vol_surface_shock_default_required`) as `refused` without blocking sibling
  targets, while failed or cancelled child risk jobs expose
  `priorFailedAttempts` so subsequent pages retry cleanly with a new
  deterministic D238 request id. Mid-flight job pause raises `job_paused` and
  preserves `state = 'paused'` on `finish_run`.
- **API and Workbench presentation.** `GET /api/vol-surfaces/sweeps/choices`,
  `POST /api/vol-surfaces/sweeps/enroll` (D238 `503 job_outcome_unknown` on
  uncertain attempts) and `GET /api/jobs/vol-surface-sweeps/{id}` back
  **Jobs → Volatility surface close sweep** (`web/src/vol-surface-sweep.ts`,
  `web/src/vol-surface-sweep-report.ts`), with blank initial inputs (zero silent
  defaults), explicit published definition selection, retained uncertain-request
  reconciliation, and shared filterable tables (`regular-table.ts`) for swept
  closes and dispatched `vol_surface_fit_v1` jobs.

Rejected. Running volatility surface sweeps through `lifecycle_action_v1` (which
couples fitting to `AmendTrade` / `BookTrade`). Allowing `kind = 'agent'` or
delegated contexts to enroll or read surface sweeps. Fitting unconfigured
sessions or silently selecting default sessions, surface definitions or shock
defaults. Letting a sweep run context write arbitrary `PublishMarketData`
observations, closes or surface revisions directly instead of submitting
target-checked, commit-sealed `vol_surface_fit_v1` jobs into `risk.jobs`.
Decoupling queued child `risk.jobs` from human enrollment owner revocation.

## D522 — Sticky-moneyness volatility dynamics, transport wing rules, dynamics-named Greeks and P&L option volatility attribution

Status: **merged on `master` via PR #466**; not yet deployed (including PR #462 /
[D521](#d521--scheduled-close-triggered-volatility-surface-fitting-sweeps)).
Implements Increment 3 of
[D512](#d512--volatility-surfaces-as-priced-market-objects) via migration
`0473_vol_surface_sticky_moneyness.sql`.

Decided and implemented:

- **Explicit nullable `transport_wing_rule` on surface definitions (zero
  backfill).** Migration `0473_vol_surface_sticky_moneyness.sql` (guarded by all
  12 exact pre-0473 function/trigger SHA-256 digests) adds nullable
  `transport_wing_rule text CHECK (transport_wing_rule IN ('model_continuation_v1', 'refuse'))`
  to `market_data.vol_surface_definition_versions` without backfilling any
  existing row. `security.save_vol_surface_definition` omits `transportWingRule`
  from the canonical D238 command digest when omitted or null so pre-0473
  retries remain byte-compatible. `read_vol_surface_definitions`,
  `read_bound_vol_surface`, `read_vol_surface_fit_definition` and worker-fenced
  `risk.read_job_vol_surfaces` echo `transportWingRule` explicitly.
- **Smooth-model sticky-moneyness transport keeping `FuturesOptionInstrument`
  surface-unaware.** Under `vol_surface_bound_v1`, sensitivity, joint-scenario,
  joint-derivative and trading P&L callers may select explicit
  `volatilityDynamics` (`sticky_strike_v1` or `sticky_moneyness_model_v1`).
  When `sticky_moneyness_model_v1` is selected and an underlying futures price
  moves from `F₀` to `F′` (`k = ln(K / F₀)`, `k′ = ln(K / F′)`),
  `ConnectedScenario` / `VolSurfaceTransport` computes
  `σ_transport = σ_base + σ̂(k′) − σ̂(k)` (and
  `(σ_base + σ̂(k′) − σ̂(k)) · (1 + h)` when combined with parent-multiplicative
  volatility shifts) in exact `SignedRatio`, rounding once half-even to 30
  places at `LatticeDecimal` before passing the transported volatility through
  `PricingInputs.Volatility`. `FuturesOptionInstrument` stays completely unaware
  of surface construction or smile transport. At base (`F′ = F₀`), `k′ = k` so
  base PV matches sticky strike bit-for-bit on fitted expiries. `Scenario.Id`
  omits `volatilityDynamics` from the base SHA-256 hash when null or
  `sticky_strike_v1` and includes it under `sticky_moneyness_model_v1`.
- **Zero silent fallback on missing wing rules, gap expiries or wing breaches.**
  Missing or unsupported dynamics refuse (`vol_dynamics`); supplying
  `volatilityDynamics` outside `vol_surface_bound_v1` or on unsupported risk
  methods (`parametric`, `historical`, `monteCarlo`, `economic`) refuses
  (`vol_dynamics_policy`); a bound surface definition with
  `transport_wing_rule IS NULL` refuses (`vol_dynamics_wing_rule_missing`) across
  both interactive and queued admission/worker replay (even when held series are
  `at_intrinsic`); any solved anchor on an unfitted/gap expiry (`status != 'fitted'`)
  refuses (`vol_dynamics_unfitted`) even at base PV without falling back to
  sticky strike; moving outside `[k_min, k_max]` under `wingRule = 'refuse'`
  refuses (`vol_dynamics_wing_refused`); and non-positive continuation under
  `model_continuation_v1` refuses (`vol_dynamics_nonpositive`).
  `risk.retain_vol_surfaces` and `risk.read_job_vol_surfaces` validate every
  solved `optionCalibrations` entry as an object carrying a valid pinned UUID
  `surface.surfaceRevisionId`.
- **Curve-stress and vol-stress `DeclaredPriceSteps` refresh and synchronous
  stress admission.** `RiskEngine.WithLayer` re-resolves `DeclaredPriceSteps`
  under curve stress layers when `sticky_moneyness_model_v1` is active (alongside
  D518 volatility stress layers), and `PortfolioRiskPreview` validates curve and
  volatility stress layers synchronously before queuing even on vol-only or
  joint-derivative runs, applying `DeclaredPriceStep.AtPrice` once without
  double-scaling.
- **Dynamics-named Delta, Gamma and Cross-gamma.** Whenever options are valued
  under `vol_surface_bound_v1`, sensitivity, joint-derivative and P&L reports
  emit explicit `volatilityDynamics`, `deltaMeasure` (`sticky_strike_delta` |
  `sticky_moneyness_delta`), `gammaMeasure` (`sticky_strike_gamma` |
  `sticky_moneyness_gamma`) and `mixedGammaMeasure` (`sticky_strike_mixed_gamma`
  | `sticky_moneyness_mixed_gamma`), refusing to merge or compare parts with
  conflicting volatility dynamics.
- **Explicit fixed-strike versus fixed-moneyness option volatility P&L
  attribution.** Under `vol_surface_bound_v1` and opt-in
  `opening_central_greeks_with_volatility_v1` (legacy `null` requests remain
  unchanged), `TradingPnlAttribution.Explain` evaluates dynamics-qualified
  opening price Greeks plus per-series opening vega sized by each bound surface
  definition's active default shock (`absolute` or `relative` in exact
  `SignedRatio`), and computes volatility moves per continuing solved option
  series: fixed-strike `Δσ = σ_close − σ_open` under `sticky_strike_v1` versus
  fixed-moneyness `Δσ = σ_close − (σ_open + σ̂_open(k_close) − σ̂_open(k_open))`
  under `sticky_moneyness_model_v1` so a pure smile slide attributes ~0 to vega
  without double-counting skew P&L. `PnlEndpointReceipt` retains bound surface
  pins and `TradingPnlReport.Reauthorize` verifies per-definition source frames,
  pin match, model and solver policy on saved reads while `PnlReportArtifacts.List`
  skips visibility-refused saved reports without failing the list. Closed options
  without closing surface bindings explicitly record
  `closing_volatility_unavailable` (remaining in Residual).
- **Workbench presentation.** **Surface definitions** adds an explicit
  blank-initial **Transport wing rule** selector (`Model continuation` / `Refuse
  outside fitted strikes`) and grid column; **Risk** adds a blank-initial
  **Option volatility dynamics** selector shown only when `vol_surface_bound_v1`
  is active with bound surface targets (cleared when switching back to held IV),
  dynamics-named Delta/Gamma/Cross-gamma labels and dynamics-mismatch guards on
  multi-part display and download; and **Trading P&L** adds explicit opt-in
  **Option volatility attribution** consuming backend-supplied
  `surfaceBoundPricingPolicy` / `volatilityAttribution` policies and presenting
  the **Option volatility** table (opening/closing volatilities, smile slide,
  effective move, opening vega and vega P&L) alongside dynamics-named bridge
  labels.

Rejected. Backfilling `transport_wing_rule` on pre-0473 surface definitions or
silently preselecting `sticky_strike_v1` or `sticky_moneyness_model_v1` in the
Risk UI. Falling back to sticky strike on gap expiries or missing wing rules.
Allowing `FuturesOptionInstrument` to read fitted smiles directly instead of
receiving transported volatility through `PricingInputs.Volatility`. Reporting
sticky-moneyness delta/gamma under plain `delta`/`gamma` labels or attributing
fixed-strike volatility moves on top of sticky-moneyness delta (which
double-counts skew P&L). Constructing or mutating opaque `pricingPolicy` objects
in TypeScript.

## D523 — Counterparty document series, billing details and issued documents

Implements the first slice of P46 Phase B for physical gas, over the D515
statement read. The [contract](settlement-documents.md) states the operations,
refusals and screens.

**Series.** A document series belongs to one legal entity and holds a permanent
code, a prefix, a zero-padded width, a first number and one exact published clock
capture that dates its documents. Series never change; the same series stated
again returns it, and a changed format under the same code is refused. Numbers are
allocated inside the issuing transaction as the series' largest number plus one,
under the billing lock, so they are consecutive and a rolled-back issue consumes
none. Document dates follow numbers: an issue dated before the series' latest
document is refused.

**Billing details.** Two typed, revisioned records, one for legal entities and one
for counterparties, each effective-dated with knowledge time: address lines, a
country code, an invoice contact and an optional tax registration. A document
pins the revisions in force at its effective time among those its context knows;
a party without one refuses the issue. Remittance instructions are not part of
this slice.

**Documents.** The statement read names each scope's issued documents and, per
currency, the next one: an `invoice` of receive lines under the gross procedure, a
`net_statement` of both directions under `net_we_issue_v1`, and none when the
counterparty issues. Ordinal 1 needs every trade's monthly bill. Each later
ordinal covers every in-scope bill direction no document covers yet and names its
predecessor. A bill direction is on at most one document.

- **Preview** reads working data only and returns the canonical model, the number
  the series would allocate, a content digest and a preview hash.
- **The digest** binds the kind, agreement revision, month, currency revision,
  terms revision, series, document date, both parties' revisions and printed
  billing details revisions, the covered bill directions and the payments not
  included with their printed codes. Covered bills are immutable, so the set binds
  their amounts.
- **Issue** needs `IssueSettlementDocuments` on working data and is refused to
  scheduled runs. Under the billing lock it replays a retried operation or an
  identical request, prepares the preview again under a pinned context, refuses a
  changed hash or digest as stale and a different predecessor as a conflict, and
  assembles the document once more in the database before inserting it. A
  deferred conservation trigger requires each covered bill direction's lines to
  equal its determinations and re-derives the due rows, totals, label, late flag,
  kind, number format, date, predecessor link and digest from them and the pinned
  references. Coverage, completeness and number allocation are the issue's, under
  the lock.
- **Document dates** follow the working business time the document is issued at,
  as the design states. Only series chronology and clock coverage bound an earlier
  selected business time; a further bound is an open policy question.
- **States.** A statement with documents is `documented` when nothing remains
  and `adjustment_due` otherwise. A view older than one of the month's documents
  is refused (`settlement_statement_later_document`), as are terms whose election
  differs from that of the issued documents
  (`settlement_terms_changed_after_issue`).
- **The document read** returns a month's documents visible at the selected
  business time and knowledge cutoff exactly as issued, and names agreements whose
  known documents take effect later.

**Screens.** The Statements page previews and issues the next document with an
explicit series and evidence, retrying under the same operation. A Documents page
lists a month's documents in the shared table and lays out and prints each from
its model under `counterparty_document_layout_v1`. The Parties page gains series
and billing details editors whose fields start empty.

**Authority.** Migration 0474 adds `IssueSettlementDocuments`,
`ManageDocumentSeries` and `ManageBillingDetails`. `settlement_officer` gains
`IssueSettlementDocuments`; a new opt-in `settlement_administrator` role holds the
two setup permissions, `ReadSettlementStatements` and the human trade-reader
prerequisites. No principal receives it automatically.

**Departures from the P46 draft**, recorded in the design and the contract:

- a series dates by an exact published clock capture rather than a zone name;
- a document pins its one governing terms revision, since terms take effect by
  month;
- a net statement keeps its label whatever its sign;
- refusal codes keep their operation's prefix;
- the preview names the series;
- previews read working data only;
- bill coverage is unique outright until the full credit note makes documents
  non-current.

Rejected:

- Reserving the previewed number. A reservation either leaves gaps when a review
  is abandoned or blocks the series; the preview shows the number the series
  would allocate and the issue allocates it.
- Printing the billing details current at read time. A document prints, and pins,
  the revision in force when it was issued, so a later or backdated revision never
  changes it.
- Allowing a historical preview. Its digest could not be issued, and a review of
  data that is not the issue's would be misleading.

## D524 — Fair lifecycle dispatch and observed permission waits

Status: implemented on `codex/lifecycle-eod` on 2026-12-03, pending review and
merge. Migration 0476 changes queue traversal; it does not activate a hosted worker.

Each registered scheduler keeps its own bounded traversal observations. A task
that its current service or owner cannot authorize advances that scheduler's
32-task inspection window without taking a run. Another scheduler's traversal
does not move this window. Due financial execution stays inside the worker's
registered catalog; expired jobs in its workspace can be reconciled after that
catalog mapping is removed. Expiry and exhausted lease fencing precede financial
execution eligibility. Polling skips a run held by a runtime instead of waiting
while holding its job, preserving the runtime's run-to-job completion order.

Jobs exposes the observing worker's display name, observation time and missing
owner/delegator or service authority. These are operational observations, scoped
by the existing job reader, never financial results or assertions that every
worker failed. Job revision and security generation changes invalidate diagnoses;
a successful claim clears their reasons. Current authority can recover an active
job without recreating it. Original deadlines, attempts, fences and financial
admission checks remain authoritative.

Rejected: shared traversal order that lets differently authorized workers reset
one another; taking a financial run merely to diagnose missing permission;
disabling a job that another worker could execute; and waiting for a run lock
while holding a job lock.

## D525 — Operational end-of-day status with explicit enrollment scope

Status: implemented on `codex/lifecycle-eod` on 2026-12-03, pending review and
merge. Migration 0477 and `POST /api/jobs/end-of-day` provide a current operational
read for an explicitly selected business day; they do not retain financial sign-off.

The backend reports registered sessions, their published calendar/cutoff, the
visible recorded close in force, current enrollments and their scan/child outcomes.
A recorded fact remains separate from subsequent calendar configuration. An
inaccessible head close is unavailable, never replaced by an older visible close.
Only jobs in the reader's existing owner/workspace management scope enter the
job results and totals. Management scope is frozen at admission; timed grants
cannot widen it mid-read. Exception details omit trade identifiers. Exact current-profile scan receipts must support a scan
watermark: copying progress to a revised enrollment cannot prove it was scanned.
Latest refused/deferred dispatches remain exceptions, with their reasons.

The native read captures its original permission deadline and checks authority
before returning. Managed commit admission repeats that check before publication.
The view requires `ReadJobs` and market-scoped `ReadMarketData`, rejects a bound
financial historical context, and labels itself current operations. Sessions are
paged at 50, with page-scoped totals. The TypeScript page renders backend states
as cards, progress lanes and shared filterable detail tables; it does not calculate
readiness. Identity changes clear details and invalidate outstanding replies.

An assessed enrolled scope is distinct from complete trade setup, review approval,
physical evidence, payment and financial sign-off. Scheduler registrations prove
configuration, not liveness. The open-source product owns scheduling, explicit
enrollment, diagnostics and this status contract. Synthetic seed choices remain
explicit demonstration policies; installation provisioning, trade-level setup
completeness, heartbeats and retained sign-off remain separate work. See
[end-of-day.md](end-of-day.md) for the product setup matrix and remaining scope.

## D526 — Executable synthetic end-of-day seed

Status: implemented and qualified locally on `codex/lifecycle-eod`, pending
merge. This extends D492's explicit demo setup, not installation defaults or
hosted scheduler deployment.

Both example catalogs seed supported product configuration and EOD enrollment
through the existing authenticated operations. Baseline futures adopt dated
margin policies; swap payment periods retain native determination contracts;
one fixed-entry gas day has explicitly supplied scheduled and final allocated
quantity evidence and a recurring billing enrollment. Exchange futures use
separate synthetic settlement curves where their original curves are trader
marks. Synthetic daily, final and index-fixing evidence remains explicitly
labelled and temporally selected; original observations are not relabelled.

The selected action modes remain automatic listed-option expiry and review for
futures margin, swap determination and daily gas billing. Two December gas calls
straddle the separately supplied 3.25 expiry settlement: strike 3.15 exercises
into one future and strike 3.35 expires. An earlier expiry close precedes the
later EOD close, so the later sweep can discover the newly created future.
Physical continuation retains its independently owned gas account, exact delivery
profile and manual evidence policy. Neither exercise nor a review proposal
establishes title or paid cash.

The seed states its own V2 margin occurrences, immediate due instants, 0.01
half-even payment rounding and existing swap determination policies. These are
executable synthetic examples, not inferred conventions for imported trades.
The seed retains timed request bodies and request IDs in private owned-preview
files. Bookings and quantity commands reconcile through public status operations;
configuration retries use their native receipts. A mismatched live owner/socket
or API instance is refused before business writes. Runtime permissions remain
separate from the synthetic configuration author's permissions.

The demo uses the supported eight-item scan/dispatch limit, 60-second recurrence
and 30-second attempt limit. Reviews remain outstanding for operator action.
Both catalogs finish provisioning and configuration before either worker starts;
the shared authorization epoch is not deliberately changed during a first sweep.
Ordinary `ANALYZE` refreshes the bulk-loaded fixture's planner statistics before
activation, with the existing worker connection budgets and job deadlines intact.
Unqualified crude futures continuation is reported as a setup gap, not mapped to
gas or silently treated as cash settlement. Deployment provisioning, other
recurring product adapters, full installation setup coverage and retained
financial sign-off remain separate work.

## D527 — Persisted exchange settlement and clearing-statement intake, reviewed native observation promotion and shared-table workspace

Date: 2026-12-03. Status: implemented on branch `exchange-intake-workspace`
(pending PR #471; over merged `master` `ba89382` including PR #468 / D519,
PR #462 / D521, PR #466 / D522, PR #463 / D523, PR #476 / `0475`, and
PR #469 / D524–D526).

Context. D519 introduced managed exchange/clearing connector contracts, clean-room
wire adapters, clearing-statement reconciliation and margin methodology proxies,
but kept all intake in memory without PostgreSQL persistence, native observation
promotion or a browser workspace. Operators need a persisted, auditable staging
boundary where raw CME/ICE settlements and EOD clearing statements retain exact
provenance, enforce D238 idempotency and D375 commit-certified visibility, map
explicitly to sealed native quoted series, promote into native
`market_data.observations` (with linked `corrects_id` revision chains) only after
explicit review, and support clearing-statement reconciliation in the shared
filterable-table workbench.

Decision.
- **Immutable private PostgreSQL storage (`db/migrations/0478_exchange_intake.sql`).**
  Adds six append-only tables in `market_data` (`exchange_contract_mappings`,
  `exchange_intake_batches`, `exchange_settlement_revisions`,
  `exchange_settlement_promotions`, `exchange_clearing_statements`,
  `exchange_intake_requests`) protected by `ROW LEVEL SECURITY` (`private_storage`
  blocking direct runtime `SELECT`) and immutability triggers forbidding
  `UPDATE`/`DELETE`. All reads and writes go through `SECURITY DEFINER`
  functions owned by `openetrm_security_owner` and granted to `openetrm_runtime`
  under `security.market_access(catalog, 'ReadMarketData')` /
  `security.custom_curve_actor(catalog, 'ImportObservations')` with
  `security.epoch FOR SHARE` and transaction-scoped advisory locking.
- **D375 commit-certified visibility and D238 idempotency.**
  Every new mapping, batch, promotion or clearing statement allocates a
  `trading.publications` ordinal so historical contexts (`security.operation_trading`
  + `security.operation_knowledge` + `trading.knowledge_receipts`) see only
  records certified at or before the pinned knowledge cutoff and refuse writes
  (`422 exchange_intake_historical`). Retried requests replay their exact first
  outcome; conflicting payloads for the same `request_id` fail (`409
  exchange_request_conflict`); duplicate facts under a new `request_id` are a
  no-op that returns existing IDs and allocates zero phantom batch or
  publication rows; revision `N > 1` requires predecessor `N - 1` (`409`).
- **Explicit contract mapping and atomic native observation promotion.**
  `save_exchange_contract_mapping` binds an external exchange contract key
  (including `OptionRight` and `StrikePrice` for `FuturesOption`) to a sealed
  native `(definition_revision_id, series_id)` and reference `source_code` with
  optimistic concurrency (`expectedRevision`). `promote_exchange_settlement`
  requires an explicit non-future UTC cut instant within 1 day of
  `business_date` (matching any provider-supplied timestamp), verifies matching
  quote currency (`ref_data.currencies`), quote multiplier `= 1`, and compatible
  quote unit (`ref_data.quantity_specifications` / `ref_data.units`, raising
  `422 exchange_promote_unit` on mismatch), inserts into native
  `market_data.observations` (enforcing native `guard_observation()` clearing
  increment and bounds checks atomically) using `|`-delimited `source_event_id`,
  and chains Rev `N` to Rev `N - 1` via `corrects_id` while requiring the same
  native series, source and observed UTC instant.
- **Clearing-statement reconciliation and hosted-mode synthetic gate.**
  `POST /api/exchange-intake/clearing-statements/reconcile` reads a single
  visible clearing statement (`read_exchange_clearing_statement`) and runs
  `ClearingStatementReconciler.Reconcile` in either `ExplicitInputs` mode or
  local-only `SyntheticMarginProxy` mode (CME SPAN 2 / ICE IRM 2 proxies).
  Hosted mode disables all synthetic import and synthetic margin proxy endpoints
  (`403 exchange_synthetic_forbidden`). `SyntheticMarginProxy` refuses silent
  self-comparison unless `useStatementPositionsForMarginProxy: true` is passed
  explicitly (returning `positionBasis: "StatementReportedPositionsOnly"`),
  enforces USD currency and bounded inputs, and binds D375 `cutoffAt` to the
  pinned historical `KnownAt` when pinned.
- **Presentation-only shared-table workspace (`Markets → Exchange intake`).**
  `web/src/exchange-intake.ts` renders Settlements (with backend-computed
  `SignedRatio` revision deltas and raw numeric sort/filter values via
  `displayRows`), Contract mappings, Clearing statements (with explicit
  reconciliation status, `positionBasis` notice and margin-proxy summary) and
  Intake batches in `renderDataGrid`, keeping all pricing, validation, deltas
  and reconciliation in the managed backend.

Rejected. Writing raw exchange settlements directly into `market_data.observations`
without explicit mapping and review; silently inventing an `observed_at` UTC
instant for date-only settlements; promoting across mismatched currencies or
quote units; creating phantom `trading.publications` or batch rows on duplicate
D238 imports; silently self-comparing clearing statement positions without
explicit opt-in; or exposing synthetic loopback import/margin proxy controls in
hosted mode.

## D528 — Concurrent verification lanes inside a job (local branch)

D405 runs each verification group as one job whose checks run one after another,
so a job lasts the sum of its checks. D528 lets `tools/check_all.py --jobs N` run
a group's checks in up to N concurrent lanes on the same runner. It changes no
check, group or selection rule, and the default remains one sequential run in
the checkout.

Each lane copies the checkout's tracked and unignored files into a temporary
directory, runs the group's preparation there (locked restores, `npm ci` and
builds, marked `prepares` in the gate), and then takes unstarted checks from a
queue shared by the lanes. Every check runs exactly once, in a tree where checks
run one at a time. A lane's output is printed whole when its command ends. A
failure lets running checks finish, starts no further check and fails the group.
CI passes `--jobs 2` to the database and integration jobs. The `repository`,
`frontend` and `managed` jobs keep one checkout: in local qualification three
lanes did not shorten `managed`, whose time is two processor-bound checks.

Lanes share the runner's processors, so a check that depends on a short
wall-clock window or a fixed time limit is more exposed. One such window, in the
physical option admission fixture, missed under load and now waits on the
deadline itself. CI first used three lanes: one hosted full run passed, and the
next lost four checks in four jobs to time limits, so CI uses two. Other
windows of a few seconds remain in the native helpers; the
[verification record](verification.md#concurrent-verification-lanes-d528-local)
states what was run.

Lanes are separate checkouts because disposable databases are not the only
resource a check uses: many checks rebuild, run or publish the API check project
or the worker from the tree they run in. See
[the tools guide](../tools/README.md#concurrent-lanes).

Rejected:

- Running checks concurrently in one checkout. Concurrent builds of one project
  write the same intermediate and output files.
- Marking individual checks as safe to share a checkout. The property depends on
  every helper a check imports, and nothing would detect a later regression.
- Copying build outputs into each lane instead of preparing there. Restored
  project state records absolute paths, and a moved build is not a locked build
  of that tree.
- More matrix jobs. Each needs its own runner, and jobs of a full run already
  start late when several runs overlap.
