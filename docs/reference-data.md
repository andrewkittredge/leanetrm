# Reference data and futures

Status: approved baseline requirements with an initial schema implementation and
173 combined reference/market/security/coordinate/rate checks passing. No booking, valuation, activation or historical publication service is
implemented by the schema alone.
The local [market-data slice](implementation.md) adds measurement-basis, quantity,
quote, profile, settlement-target and cash-rounding references. Broader product
and state-dependent conversion support remains gated below. The bounded
[synthetic futures workflow](implementation.md#current-trading-implementation)
now consumes explicit dated lot quantities, exact curve membership and retained
trading milestones. Explicitly configured [lifecycle actions](lifecycle-actions.md)
also implement bounded daily/final futures margin and physical-delivery obligations;
broader settlement ingestion and lifecycle coverage remain separate work.

## Business references, setup and internal records

Business reference data identifies shared facts and business objects: units,
currencies, commodities, typed locations, venues, calendars, product/contract terms
and index/rate identities. **Market setup** defines how the installation constructs
and interprets prices: quote/quantity conventions, delivery patterns, settlement
rules and rounding. Catalog/revision records and relationship tables support both;
they are internal storage, not extra user-maintained reference categories.

The preview exposes curated Reference data and Market setup views. It hides joins
and version machinery from the category lists. This changes presentation, not
access rights. Pricing configuration remains versioned, explicitly selected and
subject to current permissions; labeling it setup never permits a silent default.
Existing exact-version foreign keys stay intact in their current storage schema.
Physical table consolidation and retirement of overlapping legacy definitions
require a separate migration rather than a cosmetic schema rename.

Display-only labels separate identifier words and preserve familiar abbreviations
in selectors, status messages, charts and reference names. They never replace
option values, stored names, exact reference keys or command payloads. Calendar
choices use their actual coverage and publication facts; otherwise identical
labels receive a choice number, not an invented revision number.

Published curve choices carry the name of their exact saved version separately
from the original composite label. Composition responses also separate authored
names from the backend's policy text and exact weights. The UI formats only those
names; source references and the original description remain available unchanged.

Expanded receipts use readable field headings and known classification labels.
Amounts, unit symbols, formulas, arbitrary parameter names and exact record
references remain intact. Authorization reviews retain every selected value, and
downloads and retries use the original data. PPA refusal details retain an exact
trade identifier when its readable trade reference is unavailable.

The category list contains 24 business categories. Each has a current consumer;
none is retained solely to populate the inspector. The categories are grouped for
presentation, while the exact reference/version keys remain the calculation inputs.

| Category | Current consumer |
| --- | --- |
| Units | Typed quantities and unit prices, the quantity converter, futures lots and power quantity entry |
| Unit conversions | The managed converter's exact inverse/chained ratios and price-times-quantity consistency checks |
| Currencies | Money, quote and rate references; trade entry and currency-separated totals |
| Commodities | Compatible quote/quantity selection, futures terms and curve/trade entry filtering |
| Locations | Exact curve, futures-product and price-index location references |
| Location types | The exact type required when validating a location; types do not infer geography or pricing dependencies |
| Exchanges | Exact futures-product venue references |
| Clearing houses | Futures-product clearing references and exchange/clearing compatibility constraints in the executable reference baseline |
| Calendars | Business-day date schedules, swap payment adjustment and power settlement/TOU coverage |
| Calendar dates | Explicit business-day/holiday overrides consumed by those same schedules and power calculations |
| Futures products | Contract economics, quote and lot conventions used by futures entry and valuation |
| Futures contracts | Exact dated contract identities used by curves, reusable instruments, trades and risk factors |
| Contract dates | First/last-trading checks, expiry-based selection and retained contract schedules |
| Price indexes | Forward settlement targets, floating swap sides and the single-index power preview |
| Trading eligibility | Exact execution-policy admission and lifecycle checks; a date-only source never supplies an invented exchange instant |
| Interest rates | The zero-rate/discount-factor model and swap discounting under its selected convention |
| Data sources | Exact observation-source matching and retained product evidence; source identity does not establish distribution rights |
| Market clocks | Contract milestones, calendar rules, schedules, TOUs and elapsed-hour power integration |
| Delivery patterns | Declared constituent/delivery mappings in composed curves; unsupported shaping is rejected |
| Settlement rules | Explicit forward/index targets and swap/power settlement construction |
| Price conventions | Quote units, multipliers, price-domain and clearing-grid checks |
| Quantity definitions | Exact commodity, unit and measurement-basis identity used by amounts, conversions and side quantities |
| Measurement bases | Compatible quantity/price arithmetic and declared conversion-ratio orientation |
| Numeric input types | Dimensionless/quantity-ratio series validation and typed multiplication in scale/add curves |

The managed consumers live in the market-data amount/curve/power modules,
[the reference adapter](../src/OpenEtrm.Api/PreviewDatabase.cs),
[unit operations](../src/OpenEtrm.Api/UnitOperations.cs), the futures and swap
operations, and the date-schedule store. Internal dimension, relationship,
evidence, publication and revision records stay out of the category menu; their
foreign-key and history responsibilities remain in place. Removing a menu item
does not authorize deleting a retained or referenced record.

The page's search box searches every category the person may read through
`GET /reference/search`. It matches each item's code and name (for example a
unit's symbol or a contract's label) literally and case-insensitively, after
trimming surrounding spaces; it never matches other columns, identifiers or
serialized text. In working data it matches and shows applied display labels,
and a historical context keeps the original labels. Each category lists at most
10 hits and the whole search 60, with a note when more exist. A futures product's
hit carries a one-line summary of its exchange, location, lot size and quote unit,
built by the backend from rows of the product's own revision.

## Price-index names (D474)

A price index has an optional authored name separate from its exact code. A name
edit uses the existing reviewed reference commit and history. Names need not be
unique: equal labels never merge choices or change the code, reference revision,
quote, unit or publication sent by a selector. The managed API resolves names for
those exact references under the request's current authority and context, in a
separate presentation result; it never replaces calculation reference rows.

Migration 0425 leaves existing names null until explicitly authored. An unnamed
index is displayed with a readable formatting of its code; that compatibility
label is not stored or used for pricing or identity. Current category and global
search match applied names literally, including quotes and backslashes. Historical
reads and trading reads pinned to a captured knowledge context retain source
metadata and do not borrow a current display overlay. Unnamed source indexes
remain readable through the presentation fallback in those views.

Apply this ordinary schema migration after completing any pending D469 major
upgrade admission: that admission compares the predecessor's exact schema and
row digests. The migration guards the replaced functions' definitions, ownership,
permissions and execution settings. Local PostgreSQL 19 checks cover populated
edit history, original rows and receipts, continued editing, denied writes,
exact retries and current/historical presentation. Browser checks cover 27
synthetic index choices, duplicate names, exact link/request identities and the
publication and billing screens. These checks do not imply a hosted rollout.

## Editing metadata and applying current display changes

The Reference data editor supports display metadata for ten existing categories:
currency and commodity names, location names and optional point coordinates,
location-type descriptions, unit symbols, exchange and clearing-house names,
futures-product names, futures-contract labels and price-index names (D474). Stable codes, relationships,
units, ratios, contract terms and other financial values are read-only. The other
categories remain inspectable because they have the current consumers listed
above; this editor does not promise financial-term authoring for them. Calendar-day
descriptions stay read-only because those rows have no code key.

Committing requires both scoped `WriteReferenceData` and `SealReferenceData`
and reading the original sealed reference version. No seeded role holds both
permissions; an administrator assigns both roles to people who edit labels.
An item's page has one **Edit** button that turns its display fields into inputs
in place; financial fields stay as text and exact codes remain link and request
identities. Save lists the changed
fields for confirmation, then sends one `POST /reference/commit` (D263) from the
item's exact base version. On a futures product's page one Edit covers the
product name and every contract label; each changed item is its own commit,
sent in order, and the first refusal stops the rest, which stay unsent in the
form. In one transaction a commit saves a new immutable metadata version from
the currently applied display version, or from the original version when no
display change is active, and applies it. A commit changes one item. Optional coordinates are transported as exact decimal strings,
with both coordinates required together and no browser rounding.

Applying locks the target before proving that every retained key and non-display
value equals the original source. Extra economic rows also fail this proof. The
source, current display version and base must still match the confirmed request;
concurrent or stale changes require a fresh edit. Any refusal rolls back the
whole commit, so no unapplied draft remains. A successful commit seals the
metadata version and appends an exact source/display revision relationship in
the current workspace. Committing values that the current display version already
holds records nothing and returns that version (D238). An item's History lists
its latest 20 applied display versions with their changed fields, author and
server-recorded time in the user's time zone, and says when earlier versions are
not listed. The author is shown by the member's current workspace display name,
not the name held when the edit was made. Only people holding
`WriteReferenceData` or `SealReferenceData` read History, which
`security.reference_display_history` enforces; a reader sees none. The page
header shows the current display version. Moving away from an item with unsaved
edits, by a link, a tab or another page, asks before discarding them.

Current curve navigation, reference presentation, the unit converter and index
selectors can consume a separate display overlay scoped to the original exact
reference version. Reads bound to a captured trading context keep source
metadata, including when that context was just captured from working data.
Imbalance summaries use readable formatting of their retained index code.
Each edit has one typed item key with exact foreign keys to both the original and
edited reference rows. Its category and displayed code are generated from that
key. Activation pins the edit's original source revision in its composite foreign
key as well as the workspace and edited revision. JSON retains request/audit
payloads; it does not supply an alternative reference relationship.
The database's field descriptor supplies both the guarded SQL writable-key policy
and the managed editor metadata, so those declarations cannot drift independently.
Financial reference JSON and typed reference keys retain the original revision.
No market bundle, observation, quote, unit conversion ratio or booked trade is
rewritten or copied as part of applying labels. An updated symbol changes
formatting, while the underlying amount and conversion remain identical.
Historical contexts keep their original metadata and cannot inspect later edit
requests or commit current display changes. The futures-product read returns the
same display overlay as the category read, so a product page shows applied labels.

A commit retains its operation identifier and exact request payload for both its
saved version and its activation; an exact retry returns the first outcome and the
same identifier with different values is `reference_conflict`. A commit whose
values are already applied records nothing, so its retry after a later commit is
refused with `reference_conflict` instead of replaying the no-op answer. The UI
retains an unconfirmed request across reloads and retries it before allowing a new
change. Retries recheck current authority; an earlier successful receipt does not
grant continued access. A denied retry after an uncertain response does not prove
that the original transaction rolled back. Financial-term editing, requalification
of existing prices and financial curve migration require a separate workflow.
The initial authoring bounds are 100,000 copied reference rows per version and
64 authored versions per source revision and workspace; the editor lists the
latest 20 applied versions. Reaching a bound raises `reference_limit` and does not
prune historical versions or create a partial copy. Because a commit changes one
item, a product-page Save that changes the product name and 11 contract labels
uses 12 of the 64 versions, each with its own full copy of the reference rows.

Migration 0224 bounds trading-close validation during that copy by selecting the
product's exact last-trading milestones before checking their clocks and instants.
The same mismatch refusals, row permissions and immutable versions apply. The
owned reference check includes a populated daily-contract catalog, a mismatched
instant and a save/apply transaction with an exact retry under a statement deadline.

Unit symbols must contain a non-whitespace character, contain no C0/C1 controls and use
at most 80 Unicode scalar values, matching managed amount labels. Supplementary
characters count once. Migration 0049 validates existing rows and refuses an
unusable symbol without truncation or replacement. The editor receives explicit
scalar limits from the database descriptor: 80 for symbols, 300 for other text
and 48 for decimal entry. Missing or malformed bounds fail the editor read.

## Delivery price catalog integrity

Delivery-price storage couples its market catalog from each collection job to
the attempt, batch and price, including the price source's catalog. Exact
composite foreign keys enforce these relationships independently of collector
validation. Migration 0048 refuses inconsistent retained catalogs rather than
repairing or discarding them. Its transactional backfill adds only the known
parent catalog keys; existing prices, source references and commit receipts stay
unchanged. The migration requires stopped admission and drained calls under a
separately qualified schema upgrade. Owned stock-database checks cover retained
rows, cross-catalog rejection and rollback; they do not qualify a live installation.

## Location types and geography

One Location model uses the existing exact-version `location_types` relationship.
Types can include pipeline, node, hub, region, terminal, delivery point and physical
site. Types describe the business meaning, not the geometry. There is no separate
business class/table for every location type, and a type is never inferred from
its name or available coordinates.

[0004_location_coordinates.sql](../db/migrations/0004_location_coordinates.sql)
adds optional point latitude/longitude to existing location versions. Both must be
supplied together in WGS 84 decimal degrees, with latitude in [-90,90] and longitude
in [-180,180]. The fixed coordinate convention follows the
[WGS 84 decimal-degree interchange convention](https://www.rfc-editor.org/rfc/rfc7946#section-4).
Numeric inputs retain the exact supported decimal representation; over-precision,
nonfinite values and out-of-range values are rejected without rounding.

Missing coordinates stay NULL; zero is a valid supplied coordinate, not a missing
value. Existing rows receive no inferred or backfilled point. A physical site can
retain a supplied GPS point, but a pipeline needs route geometry and a region a
boundary for their full geographic extents. A hub may represent a set of locations.
Routes, polygons, spatial queries and location memberships/topology are not yet
implemented. A supplied point does not establish any of them. In particular,
geographic proximity does not establish pipeline connectivity or a pricing/risk
dependency. Those relationships must be explicit when implemented.

Coordinate corrections create a new reference revision; retained definitions and
calculations keep their original version. Optional points allow unknown geography
and non-point/virtual locations; map-dependent operations must reject unavailable
geometry rather than invent it. No map-dependent operation exists in this slice.

## Required foundation

Trading additionally consumes scoped immutable `LegalEntity` and `Counterparty`
versions. A trade revision binds both through catalog/ID/revision foreign keys;
they are not properties of an instrument or inferred from a book/trader. Their
effective date and certified publication visibility govern selection. The local
preview supplies synthetic party versions for booking and amendment and bounded
authorized editors for appending legal-entity/counterparty versions. General
reference-catalog authoring remains outside that workflow.

Reference data is a core application module, not a collection of optional seed
files or arbitrary JSON attributes. The current schema provides these families:

| Family | Definitions and relationships |
| --- | --- |
| Currencies | Currency identity and display minor units; contractual rounding is separate |
| Units | Dimensions, units, commodity-compatible units and explicit multiplicative conversions |
| Commodities | Commodity identity, quantity dimension and permitted units |
| Locations | Typed locations and explicit commodity/location relationships |
| Venues | Exchanges and clearing houses, separately identified |
| Time | Versioned market clocks, calendars and dated business-day overrides |
| Rates and indexes | Interest-rate specifications consumed by dated zero rates; commodity-price index definitions used by settlement targets |
| Futures | Product terms, dated contract series, milestone states and supporting evidence |
| Provenance | Source identity, retrieval metadata, evidence and distribution review status |

Business relationships use foreign keys, including the catalog and exact reference
revision. Codes and names are labels/keys; a string naming an absent currency,
unit, location, commodity, exchange or product is not a valid relationship.
Imports, agents and UI writes face the same database constraints. Referenced rows
cannot be cascade-deleted or silently replaced. Structured extension payloads
cannot replace these core relationships with an entity/attribute/value model.

Dimensional consistency is enforced where it can be expressed relationally:
commodity units match the commodity dimension; conversion endpoints share a
dimension; product lot and quote units belong to their commodity. Constraints
also reject invalid numeric ranges, duplicate identities and incompatible null
combinations. Economic qualification still validates conversion consistency,
calendar coverage, source disagreements and model-supported behavior.

The initial commodity table declares one canonical quantity dimension per
commodity. Volume-versus-energy measurement bases for the same commodity require
a later explicit measurement-basis model and state-dependent conversion inputs;
they must not be modeled as an unconditional unit conversion. This baseline
restriction must be resolved before those mixed-basis products are enabled.

## Current table consumers and implementation policy

Add a table or dependency only with a named consumer or an executable baseline
case. A catalog import or a screen showing unused rows does not justify one.
After migrations 0001–0028, there are **34 reference tables**, including internal
version and relationship tables. Their bounded uses are:

| Tables in `ref_data` | Current consumer or executable baseline case |
| --- | --- |
| `catalogs`, `revisions` | Every exact reference key, draft/seal checks and scoped catalog ownership/sharing |
| `currencies` | Quote and interest currency links; managed Money rejects cross-currency addition; page-assistant price revisions bind an exact row of a sealed revision |
| `dimensions`, `units`, `commodities`, `commodity_units` | Futures lot/quote validation and compatible commodity-unit foreign keys |
| `unit_conversions` | Capture an explicit multiplicative conversion; write checks reject mismatched endpoint dimensions. Quantity/price conversion consumer validates exact ratios, versions, commodities and bases |
| `measurement_bases`, `quantity_specifications` | Typed quantity/price multiplication and explicit ratio orientation in scaling curves |
| `quote_specifications`, `value_specifications` | All-in/spread type checks, quote multipliers, numeric-series domains and price-clearing grids |
| `clock_rules`, `calendars`, `calendar_days` | Futures milestone clock/calendar links; published date schedules (engine `date_schedule_v2`) bind an exact calendar version for business-day adjustment and rolling; the power preview takes holidays from the settlement index calendar, and authored TOU products bind exact clock rules. `weekend_mask` bit 0 is Monday through bit 6 Sunday |
| `location_types`, `locations`, `commodity_locations` | Commodity curve location compatibility, futures location links, explicit pipeline/node/hub/region types and supplied GPS points |
| `exchanges`, `clearing_houses`, `exchange_clearing_houses` | Futures product links and rejection of unsupported exchange/clearing relationships |
| `interest_rate_definitions` | The sample zero-rate curve explicitly consumes currency, day count, compounding and implementation identifiers to calculate discount factors |
| `price_index_definitions`, `settlement_targets` | Forward curves retain their own exact index settlement target independently of upstream futures. Fixing/payment execution is not implemented |
| `sources`, `product_evidence` | Exact observation source checks; futures evidence/provenance capture and source/product linkage constraints. Data-rights qualification remains separate |
| `futures_products`, `futures_series`, `futures_milestones` | Product economics, dated delivery and authoritative last-trading validation in the five-layer example |
| `delivery_profiles` | Explicit equal-profile/equal-period constituent mappings; unsupported shaping fails |

[0005](../db/migrations/0005_retire_unused_definitions.sql) retires the unused FX,
heat-rate, standalone day-count and standalone compounding catalogs. It refuses
populated legacy tables or external dependent objects; it never discards retained
data. The original published migration stays unchanged. Selected day count,
compounding and implementation identifiers now live directly on the used
interest-rate specification, with no default and no imported convention catalog.

The rate module implements Actual/365 Fixed and simple compounding directly,
with exact integer-ratio intermediates. The [implementation notes](implementation.md#interest-rate-curves-and-numerical-policy)
record the explicit division/rounding policy and supported bounds. Units, Money
and Quantity also remain project-owned, with a deliberately small supported
catalog. A new convention needs an actual consumer and independent tests; no
broad financial library or imported master catalog is required.

Standard unit conversions and market economics remain distinct. A fixed energy
conversion can use a reviewed exact ratio, whereas gas-volume-to-energy conversion
requires explicit measurement conditions/heating value and power-to-energy
conversion requires duration/shape. Missing inputs never select an automatic
conversion. Database foreign keys, market unit variants, contractual measurement
bases and provenance remain mandatory.

## Common units and explicit conversions

The synthetic preview's quantity converter consumes project-authored unit and
conversion rows: Btu (IT), MMBtu (IT), therm (IT), Dth (IT), J/MJ/GJ, kWh/MWh,
kW/MW/GW, cubic metres, litres, cubic feet, Mcf/MMcf, US gallons, petroleum barrels,
kilograms, metric tonnes, pounds, short tons and troy ounces. Mcf and MMcf are
volume multiples, without inferred gas standard conditions or heating value.
The generic schema fixture retains its unrelated synthetic units; new standard
preview gas definitions explicitly select MMBtu (IT).

Ratios use exact defining constants, not typical fuel-content factors. For example,
1 MWh = 3.6 GJ, 1 petroleum barrel = 42 US gallons and 1 short ton = 2,000 pounds.
The exact IT Btu constant is 1,055.05585262 J; therm (US) is a different convention.
Definitions were checked against [NIST SP 811 conversion tables](https://www.nist.gov/pml/special-publication-811/nist-guide-si-appendix-b-conversion-factors/nist-guide-si-appendix-b8)
and [its exact Btu footnote](https://www.nist.gov/pml/special-publication-811/nist-guide-si-footnotes).
No external observations or proprietary master catalog are imported.

`consistent_exact_unit_ratios_v1` validates the supplied immutable conversion graph
and applies inverse/chained ratios without intermediate decimal rounding. Typed
quantities require the same exact commodity and measurement basis; matching a
physical dimension alone is insufficient. Price conversion applies the inverse
ratio while preserving the quote multiplier. Nonterminating results require an
explicit final precision/tie choice; display precision alone does not round stored
values. Reference data exposes a converter with exact or explicitly rounded mode.
A separately selected unit bundle can add definitions without changing the
reference versions of existing trades or curves; unavailable historical bundles
are not replaced with current rows.

## Reference revisions and history

The first storage contract is an immutable reference-revision bundle inside a
catalog. Every row and foreign key carries the same catalog/revision. Creating a
new revision retains the old one; it does not update rows used by existing runs.
This favors straightforward, coherent reference snapshots over independent
latest-row selection. Reference volume and snapshot-copy costs must be measured
before introducing finer-grained storage/reuse.

Draft revisions accept inserts. Definitions are append-only; corrections use a
new revision. Sealing stops further inserts and retains a complete bundle. A seal
is a storage freeze, not approval, activation, entitlement or historical knowledge
publication. Reference revision IDs will be included in resolved context manifests.

The schema's creation/retrieval timestamps are audit/source metadata. They are
not `known_from` and do not implement the unresolved knowledge-publication
protocol in [context.md](context.md). Business-effective selection and retained
publication intervals must be implemented before historical date selectors or
approved definitions can be exposed. No current/latest fallback is permitted.

Catalog namespaces are not an implemented authorization boundary. Workspace
ownership, current access, approval evidence, licensing grants and secure import,
export and activation operations remain application/persistence milestones.

## Futures are baseline products

The initial trading slice must include futures as well as fixed/floating linear
contracts. Keep three levels distinct:

1. A product definition specifies venue, commodity/location, quote currency and
   unit, quote multiplier, lot unit/basis, tick conventions and settlement method.
2. A dated series identifies an actual delivery period under one exact product
   revision. A prompt alias resolves to this dated identity for every run.
3. A Trade owns the signed contract quantity, execution/basis and lifecycle facts.
   The reusable product/series never acquires a trade's settlement state.

An immutable Instrument delegates economics and schedule behavior to its sides.
Future lifecycle settlement events update the Trade's outstanding/realized state.
The scenario mechanism still shocks dated market factors and reprices affected
instruments; it does not mutate contracts or Trade quantities.

Capture product terms with explicit units and quote scaling. One contract is not
one physical unit. A price quoted in a currency subunit needs its quote multiplier;
a per-hour lot is not a fixed total MWh lot. Tick values depend on those terms and
the dated delivery shape. Multi-tier/strategy tick rules require explicit future
support; one outright tick does not claim complete venue rule coverage.

Capture first trading, last trading, notice dates, delivery dates and final
settlement separately. Product introduction, series listing and a daily session
opening are different events. A delivery month alone does not determine every
deadline. Store native business dates and applicable clock rules, plus resolved
UTC instants when known. A date-only deadline is not an invented midnight instant.

Every milestone explicitly distinguishes unknown, known and not applicable.
Unknown first-notice data is not the same as a cash-settled contract having no
notice obligation. Date rules, holiday calendars and official series-specific
overrides are retained independently of calculated dates. Missing dates cannot
be replaced with plausible defaults or zeros.

## Accuracy and maintenance

Accuracy is a controlled process, not a permanent claim about a static seed file:

1. Import an entitled source or an authorized manual entry into a new draft.
2. Retain source identity, exact source version/evidence and retrieval metadata.
3. Check dimensions, lot/quote conversion, tick economics and calendar coverage.
4. Compare calculated series dates with authoritative published series dates and
   dated rule changes; record conflicts rather than silently choosing one.
5. Require current scoped approval of exact definition content and usage rights.
6. Freeze and publish a qualified revision through the context protocol; retain
   prior versions, exceptions and verification evidence.
7. Monitor rule/holiday/listing changes and requalify affected future series.

A source being authoritative does not grant redistribution rights. A schema
validation pass, source status label or storage seal does not establish either
economic accuracy or permission to use/distribute that data.

## Public placeholders and installation data

Ship generic schemas, empty placeholders and clearly synthetic fixtures in the
public project. The bounded exchange example may contain verified public
specification facts and source links. Do not ship copied rulebook prose, source documents, settlement
histories or privately licensed reference datasets.
Real definitions belong in installation-specific data loaded under appropriate
permissions. The project's code license does not license third-party data.

Placeholders have an explicit state and missing values; they are never executable
contract definitions. The initial schema intentionally has no active/approved
state. Candidate and synthetic labels are not authorization to book or price.
Activation must validate the complete product, series, clocks/calendars and every
required reference under current authority and applicable data-use permission.

Renaming or omitting the source's name does not establish reuse rights. A hosted
installation also needs its own use/display/distribution review; keeping data out
of source control alone does not resolve hosted-data rights. Source metadata is
not an enforcement mechanism. No redistribution operation is implemented yet.

## Futures valuation and settlement gate

Do not implement a futures holding as an ordinary uncollateralized forward held
unchanged from execution until expiry. Preserve execution economics, last-settled
basis, realized variation margin, unsettled variation and remaining exposure.
The sum must reconcile without counting the same price movement twice.

After settlement, remaining exposure can be nonzero even when the contract's
post-settlement value is zero. Ordinary risk freezes actual historical settlement
facts and shocks only still-variable inputs. Initial model policy must define
which amounts PV includes, cash timing, discounting and any price-alignment or
collateral assumptions. Initial margin is distinct from variation margin.

Execution P&L/open-risk use may consume source-qualified real terms under the
selected execution policy. Full futures valuation and lifecycle support still
require qualified daily/final settlement, closeout and delivery/notice rules. Physically deliverable products require an explicit supported path or an
enforced pre-delivery closeout policy; cash-settled tests do not prove physical
delivery support.

## Verification and remaining work

The migration tests must use a freshly created disposable database and verify
constraints with actual writes: orphan references, cross-revision/catalog links,
dimension mismatches, duplicate keys, invalid numbers, placeholder missingness,
referenced deletions and writes after sealing. Test freeze/write races too.

These storage checks do not qualify the economic model or the temporal resolver.
Further acceptance covers holiday exceptions, date-only versus instant deadlines,
unit/tick economics, pending verification, conflicting sources, expired permissions,
history replay and futures P&L/settlement reconciliation.

## Execution qualification and price provenance

Product/series `definition_state` records provenance/completeness, not permission
to execute. A real exchange contract does not become synthetic because its price
is generated. The exchange example uses candidate definitions with sourced terms
and a separate synthetic price source selected as `trader_mark`. Unknown listing
facts remain NULL; no application eligibility bound is presented as an exchange
first-trading event.

Migration 0040 adds exact-series/implementation execution policies with explicit
bounds/rules, price-role/source FKs and qualification-evidence FKs. SQL booking
and managed loading enforce the selected policy under current reference authority
and historical visibility. Instrument identity remains the series primary key.
This extends execution P&L/open-risk use, not variation-margin, final-settlement
or physical-delivery processing. Installation data and seeding scripts do not
require a private application admission mode.

For a known first-trading date without a time, qualification retains the next-local-
date UTC boundary's offset and declared tzdb version. Managed qualification checks
that proof against the pinned clock; SQL enforces the retained bound independently
of database-host timezone rules. The bound may be later, never earlier. Exact-
instant and wholly unknown-source policies carry no date proof. SQL also rejects
missing or repeated local midnight; minute-aligned offsets within fourteen hours
of UTC define the supported proof range. Contract-sequence shortcuts use the
selected execution policy to identify eligible contracts, while milestone receipts
retain their actual known/unknown source facts.


## Private managed reference intake

`--capture-reference` acquires public API enumerations or replays operator-retained
website download bytes into private, unqualified evidence packages. The public
implementation uses synthetic observations in its checks; it includes no external
source documents or credentials. Source identities, native date-only facts,
content hashes and explicit unknown fields remain distinct from mapped terms.

`--import-reference CONFIG CAPTURE` replays those retained bytes, verifies source
integrity and explicit mappings, and uses separately provisioned authenticator
and trusted-importer connections to write immutable inactive placeholders through
migration 0034's authorized operation. `--import-reference inspect CONFIG CAPTURE`
validates the plan before opening those connections. Private files require owner-only
permissions. Exact retries preserve the original operation; changed payloads conflict.

Runtime, collection, scheduler and pilot-runtime credentials must not carry the
trusted-importer role. Import never grants data distribution rights or execution
eligibility. Activation, certified reference publication and the selected futures
execution policy retain their existing separate contracts. The complete synthetic
runner covers managed intake and an owned PostgreSQL import/authority check.


## Reference coverage and retirement

Inbound FK count alone does not establish use. Child tables such as calendar
entries, contract milestones, lot resolutions and unit conversions reference their
parent keys and are queried through those parents. Their rows require no separate
inbound FK. Retain their validated outbound relationships and executable consumers.

Migration 0116 removes the disconnected cash-rounding reference table and category.
It refuses retained rows and uses no cascading drop. Executable cash rounding
continues to use the explicit settlement policy and exact currency precision;
there was no reference-table binding to preserve.

An optional exact `referenceCatalog` manifest pin selects the catalog inspected by
explicitly listed reference categories, without replacing valuation inputs or
historical references. Other categories retain their original source.
It includes the category list, reference revision and its sealed market-definition revision in
the same configured catalogs. The existing unit-catalog pin takes precedence for
unit categories. Supplemental market reads resolve their reference version from
the authorized persisted market FK, and reload references instead of sharing a
cache from another version. Primary manifest pins remain strict. These boundaries
allow an additive demo catalog and discounting bundle alongside retained trades.


The synthetic reference-demo fixture supplies annual decimal rate inputs, a
simple ACT/365 rate definition, three dated pillars, a currency discount mapping
and a monthly indexed forward. It retains original market frames and adds an
explicit supplemental bundle. Qualified scenarios exercise discounted swap PV,
booking, reopening and portfolio quote risk under the exact new reference version.
Its data and publication are explicit; no existing trade acquires discounting.

Use [the read-only FK inventory](../tools/reference_integrity_audit.sql) to inspect
exact table counts, inbound/outbound keys and constraint validation. The output
identifies whether the current login's counts are filtered by RLS. A zero inbound
count is not an unused-table finding; verify child-table queries and operations.
