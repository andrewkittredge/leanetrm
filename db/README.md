# Database schema and migration history

For a fresh database, run [bootstrap.sql](bootstrap.sql) as the actual role that
will create migration objects, before applying migrations in order. It establishes
the explicit seven-rights table-owner ACL reviewed by the migration guards on
stock PostgreSQL 19. Runtime grants and published migration files are independent
of this bootstrap. Additional maintenance privileges require an explicit operator
grant. Bootstrap refuses an existing application schema; upgrading an installed
database preserves its migration ledger and existing ACL provenance.

Existing PostgreSQL 18 installations use the explicit
[19 upgrade contract](../docs/postgresql-upgrade.md), including migration 0416,
exact commit evidence and physical continuity admission. Changing the server
image alone does not upgrade an installed database.

The [migrations directory](migrations/) lists the complete schema in application
order, starting with [0001_reference_data.sql](migrations/0001_reference_data.sql).
It includes reference/market data, certified
knowledge, access control, trading and settlement, agents, jobs and risk, retained
Side programs, dashboard layouts, regional closes, bounded physical gas/crude operations and
pre-loading LNG cargo booking/valuation with saved Incoterms.
The migration notes below include historical foundation checkpoints; statements
about what an individual migration lacks describe that checkpoint, not the whole
application. See [current implementation](../docs/implementation.md) and
[verification](../docs/verification.md) for consumers and qualification.

Recent schema groups and their contracts:

- [0475](migrations/0475_single_pass_permission_dispatch.sql) consolidates the
  stacked `0056`/`0279`/`0472` pilot/lifecycle/volatility-sweep wrappers on
  `security.has_permission(text)` into a single `security.request_contexts`
  lookup and dispatch pass, preserving exact semantics, owner, `SECURITY DEFINER`,
  `VOLATILE`, `search_path=pg_catalog` and runtime ACL while eliminating three
  repeated lookups per RLS check.
- [0471](migrations/0471_blotter_retained_program_batches.sql) lets the Blotter
  read the retained programs and schedule content of up to 64 PPA instruments in
  one call, each through the unchanged instrument read, returning a missing or
  unsupported schedule as that instrument's refusal; a schedule beyond one typed
  page is still read by its typed parts
  ([report batches](../docs/booked-side-programs.md#report-batches)). It stores nothing.
- [0456](migrations/0456_access_reviews.sql) records
  [access reviews](../docs/security.md#access-reviews-d505): an access
  administrator's confirmation of exactly the current accounts, access and roles,
  immutable and idempotent on its request identity (D505).
- [0455](migrations/0455_access_audit_export.sql) reads the workspace's
  [access log](../docs/security.md#access-log-d504) for explicit days in a named
  zone, a keyset page at a time, for access administrators, and records each
  period read (D504).
- [0418](migrations/0418_gas_billing_bindings.sql) resolves reviewed
  [daily billing](../docs/gas-cash-billing.md) and [monthly bills](../docs/gas-monthly-bills.md)
  across each amended trade's retained bindings (D471). Scheduled lifecycle
  billing still refuses these trades.
- [0417](migrations/0417_gas_revision_bindings.sql) implements bounded
  [running gas amendments](../docs/physical-gas-side.md#running-amendments-d470):
  each binding owns its effective gas days; unsupported cross-binding consumers
  refuse. This is newer than the [verified hosted baseline](../docs/hosted-pilot.md#verified-release-baseline).
- [0416](migrations/0416_postgresql19_continuity.sql) adds the explicitly admitted
  [PostgreSQL 19 continuity contract](../docs/postgresql-upgrade.md), preserving
  source lineage and exact retained commit-time evidence.
- [0415](migrations/0415_assistant_page_identities.sql) aligns assistant admission
  with the [displayed page identity](../docs/assistant-workspace.md#page-identity-and-observation-d468).
- [0414](migrations/0414_issue_reports.sql) adds [issue reports](../docs/issue-reports.md):
  immutable workspace policy revisions, one retained report per person and
  request identity, single dispatch admission and explicit resolution of
  unconfirmed outcomes. The six human role templates hold `SubmitIssueReports`
  and Access administrator holds `ManageIssueReporting`; the agent reader role
  holds neither (D467).
- [0413](migrations/0413_gas_monthly_bills.sql) adds monthly gas bills and
  adjustment notes for one trade. A document's lines are existing daily cash
  determinations, each on at most one document, with separate pay and receive
  totals. The writer assembles each document itself and issues a bill only for
  a complete month (D465).
- [0412](migrations/0412_gas_indexed_billing.sql) adds final daily billing of gas
  payments on a named daily or monthly index or on point publications. A
  determination retains the
  published fixing observation that priced it and is unique for each quantity
  source and fixing. The writer selects the fixing head under the operation's
  knowledge, requires it to be the reviewed observation and checks the exact
  amount. A corrected fixing takes its own correction cause (D464).
- [0411](migrations/0411_inventory_role_grants.sql) installs the REC inventory
  capabilities that 0344 created and granted to no role, and the owned gas
  capabilities that 0265 created: the agent-only Gas lifecycle operator role held
  two of them (0305) and no role held the third. Every human role that reads
  trades holds `ReadRecInventory` and `ReadGasOwnedHoldings`. Facility operations
  holds `RecordRecInventory` and Contracts administration `ConfigureRecInventory`.
  Gas delivery operations and Gas service setup hold `RecordGasOwnedHoldings`, and
  Gas service setup holds `ConfigureGasOwnedHoldings` (D460).
- [0405](migrations/0405_gas_swing_point_periods.sql) qualifies the selected swing
  physical membership against the unique native daily or calendar-month point
  covering each gas day. The existing schedule proof checks its exact contract,
  fixing, quote and assignment. Gaps and overlaps refuse.
- [0404](migrations/0404_gas_swing_elections.sql) records a batch of physical gas
  swing elections against the complete set of day revisions. Each correction or
  withdrawal preserves the prior fact. The writer checks the shared volume budget
  at every effective transition and publishes the receipt and facts together.
  Financial reads select the latest effective revision known at the cutoff and
  the next known transition under the trade's current authority.
- [0403](migrations/0403_gas_swing_rights.sql) retains one physical gas swing
  right with its source membership, covered slots, exact reference and volume
  limits in contractual lots, gas-day grid references and deadlines. The separate
  pricing record pins the selected model, day count, numerical policy and mark
  convention. The composition writer checks the terms against the sealed Side
  schedules and compares normalized terms for amendment replay.
- [0402](migrations/0402_gas_imbalance_cashout.sql) retains a gas cash-out as two
  daily index payment entries. Financial reads resolve dated service accounts,
  statement heads and accepted transfers under business time and knowledge cutoff.
  A net settlement links immutable directional payments under one exact net fact.

- Gas compositions may retain independent lump sums and daily capacity charges.
  Each selects a physical membership for its clock and owns its payment quantities
  and dates. Capacity payments use the selected day of the next UTC month.
  A recorded payment requires an ended day in its own occurrence. Both charge
  bases require a representable first UTC start. Future replacement requires
  unstarted original and proposed charges and no recorded payment on an
  original charge. [0399](migrations/0399_gas_charge_entries.sql),
  [0400](migrations/0400_gas_charge_boundaries.sql)

- [0398](migrations/0398_european_option_surfaces.sql) lets a stored volatility
  surface name `european_futures_option_black76_v1`. The table check admits that
  id beside the rebuilt tree's; `risk.submit_vol_surface_fit` and
  `trading.record_vol_surface_revision` accept exactly the policy of the
  product's exercise style, so an American product still takes only the tree's
  and a European product only the formula's (D449).
- [0397](migrations/0397_european_futures_options.sql) admits `european` beside
  `american` in `ref_data.futures_option_products.exercise_style`, and adds the
  check that a European product accepts no contrary instructions. The lifecycle
  proposal and the option event primitive refuse exercise and assignment of a
  European series with `option_exercise_style`, ahead of their notice and
  exercise-window tests. No row is rewritten (D449).
- A physical exercise action compares each saved period with the latest revision
  known when the ticket opened, including future-effective instructions and
  withdrawals. Preparing a range requires current amendment authority on the
  selected trade. [0396](migrations/0396_gas_exercise_action_periods.sql)
- [0395](migrations/0395_joint_volatility_shifts.sql) admits named scenarios
  with explicit additive shifts to exact volatility input IDs. A sample has
  at most 16 price and volatility shifts combined. A volatility-only job
  retains the shifts in its request and uses an empty curve-axis list.
  Interactive and leased valuation resolve each ID against the declarations
  of the portfolio prepared at its retained cutoff.
- [0394](migrations/0394_gas_exercise_elections.sql) records physical exercise
  elections by trade, binding, right and group. A batch compares predecessors
  under the publication lock and retains its actor's first outcome. Repeating a
  previously recorded fact returns its revision, including after correction.
  Each trade has the daily quantity profile's limits of 10,000 commands and
  facts, with up to 1,000 revisions per group. Corrections
  and withdrawals take effect at their selected instants. Gas valuation and
  leased risk use the latest effective revision at their certified cutoff.
  A known future change bounds the period over which valuation inputs can be reused.
- [0393](migrations/0393_curve_marks.sql) stores revisable curve volatility and
  curve-pair correlation by exact market definition and delivery month. Curve
  code order identifies each pair. Recording a matching fact at its original
  effective instant returns its revision. Gas valuation reads the latest
  eligible revision under its valuation instant and trading knowledge cutoff.
  The runtime records marks with market import authority. A leased risk worker
  reads them under its bound job.
- [0392](migrations/0392_gas_exercise_rights.sql) stores gas exercise rights with
  ordered membership slots and half-open delivery groups. Admission derives physical
  exercise times from the selected sources' first gas-day boundaries and the agreed
  lead. Automatic cash groups use the latest bound index fixing in the group.
- [0391](migrations/0391_gas_pricing_entries.sql) stores exact gas payment shares,
  quantity parts and delivery dates, admits named daily and monthly index payments,
  and restricts daily fixed billing to whole, full-term payments with share one.
  Predecessor function definitions and privileges are pinned before patching.
- [0390](migrations/0390_gas_delivery_quantity_valuation.sql) adds the optional
  `delivery_schedule_v1` quantity policy to independent physical gas component
  terms; composition booking accepts it and refuses it beside any quantity link.
  `security.read_gas_valuation_quantities` returns one visible binding's manual
  and adopted facility quantity heads under the financial business and knowledge
  context, to the runtime and to a risk worker inside its leased job scope. A gas
  ticket may retry a command retained before the field existed (D445).
- [0389](migrations/0389_operating_role_grants.sql) installs the operating-facility
  capabilities that 0342 created and granted to no role: Market data editor holds
  `ManagePhysicalSetup`, and it and every human role that reads trades hold
  `ReadPhysical` (D444).
- [0386](migrations/0386_amend_behind_settlement.sql) refuses a swap amendment
  dated before the trade's latest settlement activity unless the account holds
  `AmendBehindSettlement`, and adds the Trade supervisor role that holds it (D442).
- [0385](migrations/0385_running_swap_amendment.sql) lets a scheduled swap that
  has started be amended from a later month forward. Started months are taken
  from the booked rows and proved unchanged, and run settings follow an unchanged
  payment occurrence to the new revision (D441).
- [0383](migrations/0383_carried_commercial_terms.sql) lets a bilateral revision
  that changes only internal booking fields carry the agreement, credit decision
  and confirmations of the revision before it (D440).
  [0384](migrations/0384_ppa_segment_extension.sql) lets a forward PPA amendment
  end later than the retained coverage (D439). See
  [amending a running trade](../docs/superpowers/specs/2026-11-20-running-trade-amendment-design.md).
- [0373](migrations/0373_ephemeral_calendar_context.sql) makes a working
  custom-curve calendar use one certified knowledge cutoff across the dates it
  reads. [0374](migrations/0374_workspace_as_of.sql) lets a workspace browse an
  As of selection without saving a permanent context for each visit. Saves and
  jobs retain the inputs they need to replay. See [historical context](../docs/context.md).
- [0372](migrations/0372_historical_mark_and_plan_replay.sql) changes the two writers
  for spread-option marks and gas storage plans.
  Re-recording an identical fact at the original effective time returns the earliest
  matching revision, even after a correction. Existing rows and request receipts
  keep their identities. See [spread marks](../docs/heat-rate-call-option.md) and
  [plan revisions](../docs/gas-storage-contract.md).
- **0367–0371** add heat-rate call bookings and spread marks, commercial gas
  storage bookings and plan revisions, and assistant page identities for both tickets.
- **0362–0366** cover batched calendar and close-visibility reads, opt-in
  [assistant history search](../docs/assistant-workspace.md#personal-chat-history-search-d427)
  and the registered [risk worker pool](../docs/managed-risk-pool.md).
- **0358–0361** add [delivery allocations and nomination batches](../docs/delivery-workbench.md),
  [option surface axis inputs](../docs/vol-surfaces.md) and commodity icons.
- **0342–0357** cover [operating rights and RECs](../docs/structured-power-trading.md),
  physical storage facilities, gas parking and Transport, direct point marks and
  explicit operating Side composition.

- 0253–0254: the saved Curves & prices contract-display preference
  (`curve_display_v1`), which changes display selection only, and the
  authenticated receipts of exact and live close capture, which keep each
  command's request and first outcome across retries (D393).
- 0252: typed terms of the [custom-curve](../docs/custom-curves.md) contract
  observation node: a positive weight within a named group, a contract position,
  an optional second position and the observed period. Terms are admitted only on
  that node kind; publication refuses missing or gapped terms, any missing or
  unsupported parameter, and a business-day node without exactly its calendar.
  The node is admitted as a computed-curve combination input. The API saves,
  publishes, prepares and previews the node (D391).
- 0208: whole-term [physical gas composition booking](../docs/deal-ticket.md),
  with daily quantities across up to 1,200 delivery days and exact native monthly
  price references; legacy single-point admission retains its original bound.
- 0209: future gas composition amendments through the ordinary ticket, with exact
  expected revisions, retained prior bookings and idempotent/no-op outcomes.
  Started delivery and existing operational relationships refuse this bounded
  replacement policy.
- 0210: daily indexed gas consideration using the ordinary floating-side program,
  exact published-index terms, explicit spread/projection and next-month payment
  rules. This adds no indexed gas billing/payment lifecycle.
- 0205–0207: [daily gas cash determinations](../docs/gas-cash-billing.md),
  [manual gas delivery operations](../docs/gas-delivery-operations.md) and the
  [Physical operations workspace](../docs/physical-workspace.md). These retain
  native authority, exact source links and idempotent command outcomes; they do
  not add live pipeline connectivity or accounting posting.
- 0204: [exact observation reads](../docs/exact-observation-reads.md) bounded by
  selected IDs with current authority, retained-worker and close-pin checks.
- 0202: [regional close sessions](../docs/regional-closes.md) and explicit selected
  session/business-day closes. Its original latest-close historical exception
  was superseded by D375 and migration 0231: close selection and prices obey
  the explicit knowledge cutoff.
- 0200–0201: [whole-delivery curve splicing](../docs/custom-curves.md) and
  [shared curve price queries](../docs/curve-evaluation.md), with exact input
  references, interval coverage and retained source evidence.
- 0194–0196, 0198–0199 and 0203: [page digests and bounded walkthroughs](../docs/assistant-walkthroughs.md),
  workspace navigation/report admission, physical context and typed presentation
  controls. The later physical-operation migrations advance assistant admission
  to `turns_v20`; schema, API and browser assets must agree.
- 0197: [final facility quantities](../docs/facility-quantity-ledger.md), explicit
  whole-plan adoption and exact source links for the supported gas consumer.
- 0193: separately selected approximate Hybrid Monte Carlo, explicit sampled
  validation and strict/opt-in whole-portfolio fallback. Existing job custody
  remains; summary identifies approximate and fallback outcomes. Complete prior
  retention/summary definition, owner, ACL and search-path guards; no new table
  or raw grant. Qualify matching schema/API/worker before hosted activation.
- 0192: hybrid fallback requires explicit user consent; strict or opt-in mode is
  retained on each request. Legacy completed reports remain unchanged; legacy
  policy cannot authorize new calculations. Full predecessor helper guard; no
  new table or raw grant.
- 0191: [PCA / hybrid qualification](../docs/pca-hybrid-risk.md), strict optional
  policy retention on the existing simulation job; complete private helper guard,
  no new table or raw grant.
- 0190: [full-PV Monte Carlo risk](../docs/monte-carlo-risk.md), with strict seeded
  method admission, complete axes, shared source/clock custody and authorized
  method/common archives. Existing private helpers retain guarded owner, ACL and
  search-path contracts. No new tables or raw grants; rollout is separate.

- 0176–0179: [physical LNG cargo](../docs/physical-lng.md), separate physical masters,
  saved Incoterms, exact discharge-energy conversion, native admission and retained
  Blotter/portfolio/worker execution. Schema release and market activation are separate.

- 0131–0138: [dated-contract observations](../docs/observation-price-scenarios.md),
  executable contract admission and retained worker reads.
- 0139–0141: [dashboard layouts, saved risk runs and certified run knowledge](../docs/market-dashboard.md).
- 0142–0146 and 0150: [physical gas setup/composition](../docs/physical-gas-side.md),
  [daily quantities](../docs/physical-gas-daily-quantities.md) and explicit risk exclusions.
- 0147–0149: [retained instrument cell mappings and booking admission](../docs/booked-side-programs.md)
  and [exact observation reference integrity](../docs/retained-schedule-integrity.md).
- 0151–0155 and 0157: [physical crude booking/risk](../docs/physical-crude.md)
  and [receipts, inventory sales, cash and corrections](../docs/physical-crude-operations.md).
- 0156: retirement of new single-point gas booking in favor of the
  [composition deal ticket](../docs/deal-ticket.md).
- 0158–0159: statement-scoped read visibility and bounded swap projection work;
  see [Blotter verification](../docs/verification.md#blotter-read-preparation-2026-11-01-local).
- 0160–0161: saved date lists and [contract date admissions](../docs/schedules-and-contract-sequences.md).
- 0162–0164: [page assistant](../docs/ai-assistant.md) prompts, workspace operations and operational context.
- 0165: gas in shared portfolio risk ([risk scenarios](../docs/risk-engine.md#shared-market-factors)).
- 0166: [listed American futures options](../docs/futures-options.md).
- 0167: explicit independent PPA composition ([deal ticket](../docs/deal-ticket.md)).
- 0168: option lifecycle events cannot be dated after they are recorded (D290).
- 0169: selected-trade risk source reads and lease-fenced PPA identity discovery
  ([individual scope](../docs/risk-engine.md#individual-trade-scope-d292)).
- 0170–0171: [maintained crude delivery setups](../docs/crude-delivery-setups.md),
  exact original pricing bindings, versioned native booking and leased worker reads.
- 0172: typed complete joint-scenario/selected-derivative jobs and private exact-axis
  retention validation ([joint risk](../docs/joint-scenario-risk.md)).
- 0173: physical crude reference resolution and final booking source-pin checks
  ([physical reference entry](../docs/crude-delivery-setups.md#physical-reference-entry)).
- 0174: authorized versions for reusing unchanged Blotter reads.

- 0175: immutable statistical history/clock receipts, lease-fenced source reads and
  authorized completed-report archive ([parametric risk](../docs/parametric-risk.md)).
- 0180: guided end-of-day history windows, ordered price types and retained
  endpoint coverage ([aligned history](../docs/risk-factor-history.md#guided-var-setup-d301)).
- 0181–0183: [current operating policies, personal presentation and hosted access
  admission](../docs/operational-limits.md#implemented-consumers-d302), with immutable
  revisions, exact policy pins and retained command receipts.
- 0184–0185: [facility quantity ledgers and bounded read plans](../docs/facility-quantity-ledger.md).
- 0186–0188: [volatility surface calibration and retained fit jobs](../docs/vol-surfaces.md),
  with exact source custody and current authority at admission.
- 0341: [option analytics stored with a fitted surface](../docs/vol-surfaces.md): the stated
  sensitivity selection joins the fit request and the identity a refit is compared against.

- 0189: complete historical statistical jobs, exact factor declarations, shared
  retained history custody and authorized method/combined archives (D305,
  [historical risk](../docs/historical-risk.md)). Expected helper body/owner/ACL/
  search-path guards refuse unknown upgrade states; no new tables or raw grants.


Apply migrations in order. Some deliberately refuse incompatible retained data;
existing installations require the separately qualified schema/rebooking procedure.
The local preview starts from a disposable cluster and applies the full chain.

## Reference-data storage foundation

[0019_contract_instruments.sql](migrations/0019_contract_instruments.sql) removes
new-booking futures side/wrapper allocation. The existing exact futures-series
primary key identifies the contract; compact UUID aliases are checked against the
full key. Typed immutable alias and per-revision pricing tables preserve legacy
IDs/events and exact selected curve/member references. Composite FKs require the
trade alias and selected constituent to resolve the same exact series. RLS follows
original publication/effective coordinates; missing pricing evidence fails closed.
Apply with runtime admission stopped and calls drained. This does not backfill
settlement state or implement futures PV.


[0020_swap_identity_keys.sql](migrations/0020_swap_identity_keys.sql) aligns the
floating-side candidate key with its curve/observation/payment definition. Resolved
monthly contract IDs remain binding evidence outside that key. Reuse validates
complete ordered reset bindings; ambiguity is rejected. Prior rows/UUIDs are not
rewritten, and conflicting retained keys stop migration. Drain runtime writes
before applying this migration as well.

[0018_trade_parties.sql](migrations/0018_trade_parties.sql) adds immutable scoped
legal-entity/counterparty versions and exact foreign keys on trade revisions.
New runtime booking/amendment entrypoints require both parties and an explicit
date-only trade date, retaining V2 booking events and full idempotency payloads.
Earlier entrypoints lose runtime execution permission. Existing V1 revisions and
their certificates retain NULL date/party facts without inferred backfills.
Apply this additive migration with runtime write admission stopped and admitted
calls drained; the publication gate does not replace draining old function bodies.

The attested release includes this bootstrap as `bootstrap.sql` at its root.

[0001_reference_data.sql](migrations/0001_reference_data.sql) is the first migration.
It requires stock PostgreSQL 19 and installs no extensions. This is a
storage foundation, not a complete application schema or a runnable service.

The original migration created 28 tables covering the following families.
Migrations 0002 and 0005 below add used specifications and retire unused catalogs;
the resulting reference schema has 31 tables. This historical list is not the
current active catalog inventory:

- Catalogs and immutable reference revisions.
- Currencies, dimensions, units, conversions, commodities and commodity units.
- Clock rules, calendars and dated business-day overrides.
- Location types, locations and commodity/location bindings.
- Exchanges, clearing houses and their supported relationships.
- Day-count and compounding conventions; FX, interest, heat-rate and price-index
  definitions. Dated observations and curve recipes belong to market data later.
- Futures products, dated series, milestone values, sources and product evidence.

Every revision child has a composite catalog/revision key and exact-revision
foreign keys. Definitions accept inserts only while their revision is draft;
updates/deletes are rejected. Corrections create another revision. A seal locks
out later inserts and waits for existing insertion transactions to finish.

The migration does not install real definitions or automatically load fixtures.
[The fixture](../tests/fixtures/reference-synthetic.sql) is entirely synthetic and
only for a disposable test database. There is no active/approved product state,
runtime application role, authorization service or knowledge-publication resolver.
Sealing freezes storage; it does not approve economics, data rights or use.

Reference numeric inputs reject unsupported range/scale rather than using a
rounding `numeric(p,s)` coercion. Calculation precision and runtime/API round trips
remain separate qualification gates. Semantic validation must check calendar
coverage, conversion consistency, milestone clocks/dates and evidence completeness.

## Disposable verification

Use preinstalled database binaries. The test runner never builds PostgreSQL,
accepts no existing database URL and starts no network listener. It creates its
own cluster/socket in a private temporary directory, checks that server's data
directory, applies the migration, loads synthetic fixtures and removes the cluster
after testing. Trust authentication applies only to that private test socket.
If startup or shutdown cannot be confirmed, the runner reconciles any server in
its newly owned directory and retains that directory rather than deleting it
under a potentially running process.

```sh
python3 tools/check_reference_schema.py --pg-bin /path/to/postgresql/bin
```

The runner uses only the Python standard library as test orchestration. This does
not change the approved C#/.NET application stack. It exercises real writes and
failure SQLSTATEs, including foreign keys, dimensional relationships, numeric/date
bounds, immutability and both orderings of insertion/freezing races under read
committed, repeatable read and serializable isolation. A transaction may receive a
serialization failure; no write is allowed to enter an already sealed revision.

The migration alone supplies no runtime access. The scoped runtime/RLS boundary
is added in 0003 below; verified activation, context publication and domain/trading
tables remain further work. Runtime roles must not own tables, disable triggers, change
DDL, truncate data or receive migration privileges. Database-owner control is an
administrative trust boundary, not an application permission system.

See [reference-data.md](../docs/reference-data.md) for business requirements and
remaining futures/rights gates.

## Market-data slice

[0002_market_data.sql](migrations/0002_market_data.sql) adds seven reference tables:
measurement bases, quantity specifications, quote specifications, uniform delivery
profiles, typed numeric value specifications, settlement target identities and
cash-rounding conventions. It also
permits the explicit per-delivery-day futures lot basis. Legacy commodity-unit
tables retain their original canonical-dimension contract.

Nine market tables cover catalogs, definition revisions, dated contracts, curves,
memberships, source inputs, explicit constituent mappings, generic typed series
and append-only observations. Curves own common references. All
relationships pin exact catalogs/revisions; unsupported mappings and cycles prevent
sealing. Futures must match their dated series, specified product economics and
known last-trading instant. Sealing also checks compatible reuse of constituents.

Market-definition writers increment a locked revision generation. This prevents a
concurrent stale-snapshot sealer from validating an incomplete view of the bundle.
Observation corrections require an existing compatible predecessor; source
event/revision keys are unique, and repeat writes raise conflicts. Idempotent
ingestion, qualified publication, selection queries and persistence adapters remain
application work. Stored observation values obey explicit domains and clearing
increments; no coercive rounding is applied.

```sh
python3 tools/check_reference_schema.py --pg-bin /path/to/postgresql/bin --market
```

This runs the reference suite plus market checks in the same newly owned disposable
cluster. It exercises the five-layer fixture, invalid key/type/mapping cases,
corrections and concurrent semantic sealing. The market migration alone grants no runtime access. The next migration supplies
the scoped security boundary described below.
See [implementation.md](../docs/implementation.md) for the managed core and limits.

## Current security and RLS

[0003_security.sql](migrations/0003_security.sql) persists scoped current authority
and six common role templates. It forces RLS on every market/reference table,
separates runtime/authenticator/definer privileges and binds trusted request
identity through private transaction capabilities. Reference sharing is explicitly
read-only; edits require the owning workspace and an applicable grant. No users,
credentials or automatic assignments are installed.

```sh
python3 tools/check_reference_schema.py --pg-bin /path/to/postgresql/bin --market --security
```

Checks use both role switching and a real unprivileged LOGIN on the private test
socket, plus revocation and expiry-after-lock-wait regressions. PostgreSQL role
creation/ownership is installation work and the disposable runner uses its own
new cluster administrator. Never grant runtime membership in authenticator or
security-owner roles. See [security.md](../docs/security.md) for the trust boundary
and required sign-in/API/audit integration.

## Location point coordinates

[0004_location_coordinates.sql](migrations/0004_location_coordinates.sql) adds two
nullable columns to the existing `ref_data.locations` table. It creates no tables
or extensions and does not change grants, RLS, exact type links or immutability.
The fixed convention is WGS 84 decimal degrees: latitude [-90,90], longitude
[-180,180]. Supply both or neither. Existing rows retain NULL coordinates; zero
is valid explicit data. The existing exact-number domain rejects unsupported
precision and nonfinite values without a rounding numeric typemod.

Coordinates belong to retained reference versions; corrections create new
versions. A point is not an entire pipeline route, region polygon or hub-membership
set. Location types already support those distinct business meanings; broader
geometry and topology remain unimplemented. See
[location semantics](../docs/reference-data.md#location-types-and-geography).

Apply numbered migrations in order in a new installation. The preview applies
the full numbered chain before its current synthetic fixtures. The schema runner separately
exercises upgrading already retained data with 0004 after the selected base suites,
then checks coordinate bounds, null pairing, finite values, precision, exact type
FKs and retained-version guards. The combined suite, including retirement and rates below, now passes 173 checks.

User-facing Reference data and Market setup are logical categories, not a reason
to move/duplicate their versioned SQL tables or relax their foreign keys.

## Retire unused catalogs without deleting retained data

[0005_retire_unused_definitions.sql](migrations/0005_retire_unused_definitions.sql)
removes unused `fx_rate_definitions`, `heat_rate_definitions`,
`day_count_conventions` and `compounding_conventions`. It also replaces the empty
interest definition's two convention FKs with explicit supported day-count,
compounding and implementation identifiers. These have no defaults and are
consumed by the rate example. The original published migration is unchanged.

Run retirement at READ COMMITTED. It locks all five affected tables, checks
unfiltered emptiness with `row_security=off` and uses no CASCADE. Populated data,
inadequate unfiltered access, unsupported transaction isolation or an external
dependent object aborts the whole transaction. Reconcile an installation's old
rows/dependencies explicitly before upgrading; never truncate them to force this
migration through. It is intended for the current empty installation catalogs,
not an automatic conversion of retained production definitions.

The disposable schema runner tests blocked populated rows, FORCE RLS filtering,
repeatable-read/serializable rejection, external dependencies and rollback before
applying this migration to the empty original schema. Only then does it load the
current reference fixture. That deliberately isolated migration test precedes
later market/security suites; the full preview applies numbered migrations in
normal order to a new empty cluster.

## Dated interest-rate curves

[0006_rate_curves.sql](migrations/0006_rate_curves.sql) adds two market tables,
`rate_curves` and `rate_curve_points`, bringing market storage to eleven tables.
The shared generic series/observations store annual decimal zero rates. Exact
maturity/specification/source FKs replace fictional commodity contracts. The
additional seal validator rejects empty curves, invalid sample types, conflicting
maturity reuse and unordered dates. The existing revision-generation lock and
forced scoped RLS also apply to both new tables.

The schema runner's `--market --security` path checks rate sealing, type and FK
constraints, immutable retained definitions, current permissions and cross-scope
isolation. The preview adds the executable project-owned discount-factor example.
See [the current reference-table inventory](../docs/reference-data.md#current-table-consumers-and-implementation-policy)
and [rate numerical policy](../docs/implementation.md#interest-rate-curves-and-numerical-policy).

## Independent date schedules

[0007_date_schedules.sql](migrations/0007_date_schedules.sql) adds stable schedule
identities and version rows for the schedule editor. These are market configuration,
not imported reference catalogs. Drafts are generation-checked and editable;
published versions and reference identities are immutable. Parent/version FKs,
finite effective intervals and scoped RLS are enforced. Publishing is a narrowly
granted operation with post-lock permission validation and a captured committed
publication prefix; audit timestamps do not claim wall-clock knowledge resolution.
The preview checks both API behavior and direct runtime/owner storage boundaries.

## Certified schedule knowledge

[0008_temporal_knowledge.sql](migrations/0008_temporal_knowledge.sql) records full
publication transaction identities, immutable commit certificates and retained
contexts. `date_schedule_facts_at` exposes half-open effective/known rectangles
inside a captured prefix, preserving partial corrections and exact old receipts.
RLS remains forced on all three new stores and security-invoker projections.

The installation requires `track_commit_timestamp=on` before publishing any facts.
The owned preview enables it at server startup; no extension or native build is
used. Existing publications without verified transaction evidence are rejected by
this additive migration. They require a separately qualified migration, not an
inferred timestamp backfill. Fresh certification checks primary/system/timeline
identity, supported transaction epoch, retained engine metadata and clock ordering.
A failed proof produces an explicit error. Certified receipts do not depend on
future retention of their original engine timestamp entry.

The engine configuration and retention limitations are documented in the official
[commit timestamp functions](https://www.postgresql.org/docs/16/functions-info.html#FUNCTIONS-COMMIT-TIMESTAMP)
and [tracking setting](https://www.postgresql.org/docs/16/runtime-config-replication.html#GUC-TRACK-COMMIT-TIMESTAMP).
The contract is engine-recorded commit time, not the later instant a particular
client or replica observed the record. Failover/restore/clock-repair procedures
remain unqualified; no production database is changed by preview testing.

## Shared market knowledge and workspace access administration

[0009_market_knowledge.sql](migrations/0009_market_knowledge.sql) extends the same
commit gate/cutoff to sealed market bundles and imported observations. Definition
applicability periods are explicit before sealing. Ordered event assertions and
immutable certificates retain exact full transaction links; market contexts have
their own prefix alongside the schedule prefix. Exact reference versions are
reachable only through certified effective bundles when a view binds. Restrictive
SELECT/INSERT/UPDATE policies prevent future reads and historical writes; current
permission checks also protect definer sealing/publication. Install before sealed
bundles/imports; existing data without verified transaction evidence is rejected.
The observation's received_at is never used as commit proof.

[0010_workspace_administration.sql](migrations/0010_workspace_administration.sql)
adds private scoped memberships and append-only administrative audit. No account,
credential, membership or admin grant is seeded. Runtime can call narrow authorized
routines only. Administrative admission takes the exclusive epoch lock first;
shared-to-exclusive upgrades are rejected. Member versions and exact operation
identities serialize edits and reconcile concurrent retries. Suspension is scoped,
last-admin/self-removal are guarded, and current rights govern historical access.
The fresh-install migration rejects existing grants requiring verified membership
mappings; production upgrades/bootstrap require a separate qualified procedure.

The preview creates all migrations before its explicitly synthetic fixture.
Its four demo personas and invalid issuer are test-only. Registering additional
preview identities issues no real credentials and sends no messages. See
[implemented scope](../docs/implementation.md#shared-historical-market-view-and-administration).


## Local trading storage additions

[0011_futures_bookings.sql](migrations/0011_futures_bookings.sql) adds immutable
synthetic futures sides/instruments, portfolios/books, trades/bindings and a
commit-certified trading publication prefix joined to the shared historical
context. Scoped forced RLS and private authorized booking/status operations
protect current and retained reads. Futures settlement is explicitly unprocessed.

[0012_account_table_views.sql](migrations/0012_account_table_views.sql) stores
bounded optimistic-versioned account presentation layouts. Layouts carry no
financial context, permissions or calculated values.

[0013_trade_amendments.sql](migrations/0013_trade_amendments.sql) retains original
bookings as revision 1 and appends latest-head amendments with immutable event
identities, prior revision, explicit effective instant and reason. Original root
rows remain unchanged. Exact retries return their original accepted event;
conflicting ownership/payloads and stale heads are rejected. Historical state is
read-only. This is booking-state amendment, not settlement/lifecycle processing.

[0014_trading_references.sql](migrations/0014_trading_references.sql) adds exact-FK
trade and instrument reference numbers, backfills originals and allocates new
numbers atomically under the publication gate. UUIDs remain relationship keys.
References survive amendments and reusable instrument sharing.

Migrations 0013/0014 acquire the global publication fence and source-table locks
before backfill. Apply 0013 only with runtime write admission stopped and legacy
calls drained; an already-running old function body cannot be replaced by that
fence. Qualify upgrades on disposable retained-booking fixtures, preserve original
publication/context coordinates and take an owned backup before a retained local
upgrade. These checks do not qualify a generic online production upgrade.

[0015_financial_swaps.sql](migrations/0015_financial_swaps.sql) adds immutable typed
fixed/floating sides, ordered exact reset references, required instrument
memberships, swap trade revisions and exact currency-default curve mappings.
Runtime access is SELECT-only under forced RLS and the existing certified trading
context. Authorized booking/amendment functions serialize through the publication
fence, append a publication atomically, validate complete daily/monthly coverage
and retain original events for idempotent retries. Futures and swaps share operation
identity collision checks and readable TR/IN references. Apply with runtime write
admission stopped and calls drained; this is an additive local migration.

Default mappings append under a new trading publication; do not insert new rows
under an already committed publication. Supplemental synthetic daily observations
use a separately sealed market revision and explicit manifest pins. Preserve
existing immutable revisions, observations and retained context certificates.


[0016_swap_payment_rules.sql](migrations/0016_swap_payment_rules.sql) adds typed,
immutable payment conventions and exact optional rule FKs on fixed/floating sides.
It preserves existing side columns and manual payment instants; newly generated
UTC boundaries are compatibility storage for date-only rule results, not authored
payment times. New side identity includes the complete payment rule. Private
calendar/date helpers independently validate backend-generated dates and bounded
coverage. Runtime writes use the new scheduled-swap function; legacy accepted
commands retain exact retry reconciliation without admitting new manual-date
bookings. All rule rows share their side's atomic trading publication and RLS.

Stop/drain runtime calls before this upgrade. Preservation checks compare the
original column projection, explicitly accounting for the newly added nullable
FK columns, and preserve original publications, contexts and command payloads.
No payment rule is inferred or backfilled onto an existing side.

[0021_party_editors.sql](migrations/0021_party_editors.sql) adds authorized,
append-only legal-entity and counterparty maintenance. Party versions retain
their stable identity/code, explicit effective instant and certified publication.
Typed operation receipts provide exact retries; expected revisions reject stale
updates. Reads honor the selected certified context, while writes require current
scoped authority and a current working context. Runtime roles have no direct
party-table write access. Stop and drain runtime calls before applying this
additive migration; preserve existing party versions and exact trade references.

[0022_standard_futures_lots.sql](migrations/0022_standard_futures_lots.sql) retains
exact product/profile and optional index relationships, dated typed lot factors,
and exact index-minus-benchmark settlement references for quoted basis futures.
The v2 execution-P&L convention admits explicitly resolved variable lots and
physical settlement terms without implementing delivery or variation margin.
Existing unambiguous product profiles are normalized without changing trade rows.

[0023_deal_amount_formats.sql](migrations/0023_deal_amount_formats.sql) stores shared
current deal display precision, with separate trade/fixed/floating policies,
optimistic revisions and scoped business operations. Presentation does not amend
financial history. [0024_preview_identity_scope.sql](migrations/0024_preview_identity_scope.sql)
retains verified identity-provider scope when administrators create local preview
accounts. Stop/drain runtime calls before applying these migrations.

[0025_trading_reference_authority.sql](migrations/0025_trading_reference_authority.sql)
rechecks current reference-catalog access before privileged futures/swap economic
reads and calendar evaluation. Exact accepted-command replay retains its control
semantics. Discount-default resolution also checks the selected reference and
market-definition visibility in historical contexts. Existing owners and ACLs
remain unchanged; stop/drain runtime calls before upgrading.

## Display names, authored TOU products and schedule calendars

[0026_display_names.sql](migrations/0026_display_names.sql) stores a display name
on every commodity and rate curve and on each role template. A curve code keeps
one name across all revisions of its catalog. Existing curve rows have no
defined name, so the migration refuses a database that already holds curves;
such an installation needs a verified naming migration first. Stop/drain runtime
calls before upgrading.

[0027_tou_products.sql](migrations/0027_tou_products.sql) replaces fixed TOU
choices with authored products: editors save drafts and approvers publish
immutable versions bound to an exact sealed clock rule. Readers see published
versions only, and power previews pin the product version they price.

[0028_schedule_calendars.sql](migrations/0028_schedule_calendars.sql) binds each
date-schedule version to an exact sealed holiday calendar from a reference
catalog the writer can access. The weekend mask uses ISO 8601 bits (bit 0 is
Monday). Draft schedule versions are hidden from readers.


[0029_server_booking_facts.sql](migrations/0029_server_booking_facts.sql) retains
immutable human booker, UTC booking date and persistence time. APIs and raw
business writes reject caller-supplied booking facts; exact retries precede
stamping. Existing economic coordinates remain unchanged. These additions follow
the stored-name, TOU-product and reference-calendar migrations 0026–0028.
[0030_deal_risk.sql](migrations/0030_deal_risk.sql) grants the distinct draft-deal
risk capability to traders and risk analysts.
[0031_definition_publication_scope.sql](migrations/0031_definition_publication_scope.sql)
requires current access to the exact clock/calendar catalog before a new TOU or
reference-calendar schedule publication. Accepted retries retain their original
control ordinal and create no new publication. Drain runtime writes for upgrades.
The display-name migration still rejects populated unnamed catalogs; this
sequence does not claim an automatic upgrade of those retained installations.

## Page-assistant model providers

[0043_model_providers.sql](migrations/0043_model_providers.sql) grants
`ManageModelProviders` to access administrators and adds the `assistant` schema
for the page assistant's providers ([ai-assistant.md](../docs/ai-assistant.md)
§5): one provider per workspace and vendor, insert-only credentials and an
append-only administration audit. No provider, credential or key material is
installed. The API seals each key itself, so the key never reaches a statement,
parameter or log: the database holds only nonce, ciphertext, tag and last four
characters, and the audit a redaction marker with a keyed retry digest. The runtime
has no table access; three definer operations recheck `ManageModelProviders` and
refuse delegated agent contexts. Providers stay unqualified until their adapters
ship. As a new migration it stops automatic hosted updates until the
operator qualifies a new baseline (D135).

## Page-assistant models and prices

[0051_model_catalog.sql](migrations/0051_model_catalog.sql) adds the page
assistant's models and price revisions ([ai-assistant.md](../docs/ai-assistant.md)
§5.1, §5.3). A model is a provider's vendor identifier, immutable and unique per
provider, with an audited display name; adding a vendor's first model creates its
provider without a credential. Capability versions come with qualification (§12
step 4). A price revision is immutable and effective-dated: a rate set per million
tokens in an exact currency row of a sealed reference revision, with an optional
long-prompt tier, or a withdrawal that prices nothing. Revisions append, and the
highest sequence whose half-open interval contains an instant governs it. The audit
gains the model it concerns, tied to that model's provider, and the Providers
directory lists provider changes only. Like credential replacement (0045), each
command rechecks current authority after its principal and model row waits, before
returning a replay and after its writes, and the migration first verifies the exact
authority helpers it relies on and the definition it replaces. No model or
price is installed. As a new migration it stops automatic hosted updates until the
operator qualifies a new baseline (D135).

## Unambiguous swap discount defaults

[0052_unambiguous_discount_defaults.sql](migrations/0052_unambiguous_discount_defaults.sql)
adds `currency_discount_default_key`: one currency discount default per exact
catalog, definition revision, reference catalog/revision, currency, effective
instant and publication. A later publication may still replace a mapping at the
same instant, consistent with D99. Retained tied mappings stop the migration; it
never merges or deletes them, so such an installation needs an explicitly reviewed
reconciliation before upgrading. `security.swap_discount_default` keeps its owner
and grants and raises `swap_discount_ambiguous` rather than choosing between tied
latest mappings (D166). The migration takes the security epoch and trading
publication fences and refuses an unexpected lookup definition. As a new migration
it stops automatic hosted updates until the operator qualifies a new baseline (D135).

## Page-assistant cache-read rule

[0053_model_cache_read_rule.sql](migrations/0053_model_cache_read_rule.sql) adds
`assistant.cache_read_required`: a rate set must price cache reads on every protocol
except the Messages API, which caches only on request
([ai-assistant.md](../docs/ai-assistant.md) §5.3, §6.1). Add price applies the helper
in place of its inline rule, and the Models & prices directory states it for each
model, so Settings › AI never restates the rule. The replaced definitions keep 0051's
checks, owners and grants, and the migration first verifies them and the authority
helpers they rely on. As a new migration it stops automatic hosted updates until the
operator qualifies a new baseline (D135).

## Page-assistant provider qualification

[0058_provider_qualification.sql](migrations/0058_provider_qualification.sql) adds
provider qualification ([ai-assistant.md](../docs/ai-assistant.md) §5.1, §6.3): usage
mapping versions confirmed from published documentation, installed with their date
and sources, and for each vendor the confirmed version its adapter applies (one, the
Messages mapping `messages_v1`); vendor terms that administrators record as immutable,
sourced and dated versions; and attestations bound to a credential and terms version.
A provider gains an enabled state, off until Enable, which needs its adapter's
confirmed mapping and an attestation of its current key and terms. Replace key and new terms each leave the provider unattested and disable it
in the same transaction. Four definer operations, Record terms, Attest, Enable and
Disable, advance the provider's version and, like credential replacement (0045),
recheck current authority after their principal and provider row waits, before
returning a replay and after their writes. No terms or attestation is installed. The
migration first verifies the authority and replay helpers it relies on and the
definitions it replaces. As a new migration it stops automatic hosted updates until
the operator qualifies a new baseline (D135).

## Page-assistant display-name rule

[0059_model_display_name_rule.sql](migrations/0059_model_display_name_rule.sql) gives a
model's display name the character rule of vendor terms text
([ai-assistant.md](../docs/ai-assistant.md) §6.3): 1 to 80 characters with no space at
either end and no C0 or C1 control, line or paragraph separator, bidirectional
embedding, override or isolate, or zero-width no-break space. 0051 trimmed only ASCII
spaces and refused only `[[:cntrl:]]`, the C0 and C1 controls, so a name could begin
with a no-break space or carry a right-to-left override or a line separator.
`assistant.is_plain_text` now lists those code points once, rather than naming a
locale's character class, and reads its escapes the same way whatever the session's
`standard_conforming_strings`. `assistant.is_display_name` and `assistant.is_terms_text`
each apply it with their own length, so terms text keeps its meaning. The replaced
definitions keep their signatures, owners and grants, the runtime cannot execute the new
helper, and the migration first verifies the definitions it replaces. A replaced
function does not recheck the rows its constraint admitted, so the migration reads every
stored display name, with row security off and under read committed isolation, which it
requires. One that breaks the rule stops it with `model_display_name`, naming each
affected model with its vendor and identifier. The migration never renames a model: a
rename is an administrator's audited change. Such an installation renames those models
through Models & prices, then applies the migration again. As a new migration it stops
automatic hosted updates until the operator qualifies a new baseline (D135).

## Page-assistant model capability versions

[0060_model_versions.sql](migrations/0060_model_versions.sql) adds model capability
versions ([ai-assistant.md](../docs/ai-assistant.md) §5.1, §6.3, §9). A version is
immutable and records, each with its source and checked date, the model's output
limit, the reasoning efforts it accepts, its identifier's stability, the identifiers
its vendor may report as served and its tool and streaming confirmations, together
with the usage mapping version it was validated under. Foreign keys tie a version to
its model's own provider and that provider's vendor, and to a mapping whose efforts
are stated: `assistant.mapping_efforts` records, immutably, the reasoning efforts a
confirmed mapping's adapter sends (`messages_v1`: low, medium, high, xhigh, max), and
an adapter applies only a mapping whose efforts are stated. A trigger holds, for the
owner too, that a version's efforts are ones its mapping states and that its served
identifiers exclude its model's own. Every list a version or confirmed mapping holds,
sources included, is one-dimensional, numbered from 1 and distinct, and every fact
was checked on a date that had begun when its version was recorded. A model gains an
enabled state, off until Enable, which needs a current version validated under the
mapping its vendor's adapter applies, on an enabled, qualified provider. Three definer
operations, Edit, Enable and Disable, advance the model's version and, like the model
commands of 0051, recheck current authority after their principal and model row waits,
before returning a replay and after their writes. The audit's model actions gain the
three. No version is installed. The migration first verifies the helpers it relies on
and the definitions it replaces. As a new migration it stops automatic hosted updates
until the operator qualifies a new baseline (D135).

## Page-assistant directory efforts

[0061_directory_efforts.sql](migrations/0061_directory_efforts.sql) has the Providers
directory state, with the usage mapping each vendor's adapter applies, the reasoning
efforts that mapping's adapter sends, so Settings › AI offers exactly those when an
administrator records a model's capabilities ([ai-assistant.md](../docs/ai-assistant.md)
§9). Nothing else changes, and the replaced directory keeps its owner and grants. The
migration first verifies the helpers it relies on and the definition it replaces. As a
new migration it stops automatic hosted updates until the operator qualifies a new
baseline (D135).

## Page-assistant provider tests

[0062_provider_tests.sql](migrations/0062_provider_tests.sql) adds model-call records,
opened for now only by provider Test ([ai-assistant.md](../docs/ai-assistant.md) §5.1,
§5.3, §7.4, §9). `assistant.model_calls` is immutable. Each call names, by foreign key:
- its model's exact capability version;
- the attested key and terms of the model's provider;
- the price revision in force at its start, a rate set;
- the administrator and request identity;
- the agent-worker generation.

A call also records:
- the digest of the per-test token that closes it;
- its reasoning effort and output limit, which the version must allow;
- its cost method, `token_cost_v1`.

`assistant.model_call_outcomes` holds at most one immutable outcome per call. Each records:
- when it was recorded, which a retried close can put well after the stream ended;
- the outcome code and the served identifier;
- each usage dimension's count with its source: reported, not billed, or unknown, which has no count;
- the usage status;
- the exact cost.

Recognized usage knows every priced dimension and reports no more reasoning than output. Only
recognized usage is priced, by `token_cost_v1` under the pinned revision, and tokens in a
dimension it does not offer leave the call unpriced. Two triggers hold, for the owner too:
- a call's effort, output limit and rate-set pin;
- an outcome's cost, and a served identifier its call neither requested nor accepts
  appearing only with a mismatch.

`assistant.worker_generation` holds the database's agent-worker generation, which advances
one at a time and names the backend that started it.

Three definer operations make up the protocol:
- **`start_worker`**: needs the session-level advisory lock 730849160. It advances the
  generation and closes once, as interrupted with unknown usage, every call an earlier
  generation left open.
- **`open_test`**: runs in the administrator's context.
  - A retry of a test returns its outcome, with or without a worker generation, or
    `test_in_progress` while it runs.
  - A new test needs the current generation, whose worker still holds the lock, and
    refuses in this order: `model_unqualified`, `model_provider_unqualified`,
    `parameter_required`, `model_unpriced`.
  - It returns the attested key, still sealed.
  - Like the 0051 commands, it rechecks current authority after its principal and row
    waits and after its writes.
- **`close_test`**: needs the test's own token, not a request context. A later close
  changes nothing.

Nothing is seeded but the generation row, at 0. The migration first verifies the helpers
it relies on. As a new migration it stops automatic hosted updates until the operator
qualifies a new baseline (D135).

## Page-assistant provider directory tests

[0064_directory_tests.sql](migrations/0064_directory_tests.sql) has the Providers
directory state each provider's latest test, by its start, as `test_state` gives it, open
or closed, and whether it ran under the key and terms attested now, so the Providers tab
shows its last test and when new ones have outdated it
([ai-assistant.md](../docs/ai-assistant.md) §9). Nothing else changes; the replaced
definition keeps its owner and grants. The migration first verifies the helpers it relies
on and the definition it replaces. As a new migration it stops automatic hosted updates
until the operator qualifies a new baseline (D135).

## Page-assistant worker start time

[0065_worker_start_time.sql](migrations/0065_worker_start_time.sql) has
`assistant.start_worker` lock the generation row before it stamps its start. In 0062 the
stamp could be taken before the start waited for an in-flight test open, so a test the
start then closed as interrupted could read as closed before it started. Nothing else
changes; the replaced definition keeps its owner and grants. The migration first verifies
the lock helper it relies on and the definition it replaces. As a new migration it stops
automatic hosted updates until the operator qualifies a new baseline (D135).

## Page-assistant agent administration

[0066_agent_administration.sql](migrations/0066_agent_administration.sql) adds
`ManageAgents` (access administrator), `UseAgents` (trader, risk analyst and market data
editor, each of which may delegate) and the agent reader role, which holds
`ReadMarketData`, `ReadTrades` and `ReadTradeParties`
([ai-assistant.md](../docs/ai-assistant.md) §5.4). A trigger on role grants keeps that
role to agent principals and agent principals to it, even for the owner, while any
grant can still be revoked; the migration first fails, revoking nothing, if an agent
principal holds a current role.
`apply_administration` refuses to create agents, to change an agent principal and to
grant the agent reader role (`agent_managed`), and its directory marks that role as not
assignable; otherwise both are as before.

Agents and their immutable versions and allowed roles are new tables. An agent keeps
its name, unique in its workspace ignoring the case of ASCII letters whatever the
database's locale, and its principal; each audited change advances its version, its
published version only moves forward and Retire is final. A version pins an exact model version and
states an effort that version records, an output limit within its own, tools from the
fixed set, its limits and a grant duration in days. Each allowed role row must name a
role holding `UseAgents` and every permission the version's tools need
(`agent_role_lacks_permission`). The model administration audit gains an agent column.
Each command's request names its action, and the administrator's principal row
serializes their commands, so an identical repeat waits for its original and answers as
it does. Save takes the runtime set's bounds on instructions and grant duration as
parameters and applies them after a repeat's replay. Create and Retire write control tables, so outside exclusive admission they refuse with
`admission_required` once every check has passed; `use_agent_admission` binds that
admission. The migration first verifies the helpers it relies on and the two
definitions it replaces. As a new migration it stops automatic hosted updates until the
operator qualifies a new baseline (D135).

## Audited interval series

[0067_interval_series.sql](migrations/0067_interval_series.sql) stores one value per UTC
interval with immutable revisions ([ppa-design.md](../docs/ppa-design.md) §5, phase A). The
HTTP routes, screen, limits and 20-year measurements are in
[implementation.md](../docs/implementation.md#audited-interval-series) (D173).
`market_data.interval_series` defines a series by its kind and one exact specification in a
sealed reference revision:
- `additive_price_shape`: a quote specification;
- `multiplicative_price_shape`: a dimensionless value specification;
- `capacity_factor_forecast`: a dimensionless value specification (MW per MW of capacity);
- `metered_energy`: a quantity specification of the energy dimension.

A series also pins its clock and a resolution of 5, 15, 30 or 60 minutes. A definition whose
specification or clock does not meet these rules is refused with `interval_series_definition`
(SQLSTATE 23514). Owner bindings, a curve for shapes and an asset for volumes, belong to later
phases.

Each revision in `market_data.interval_series_revisions` is a delta of at most 200,000
intervals and records its actor, reason and request identity. Its rows in
`market_data.interval_series_values` set the intervals it names, keyed by exact UTC start; a
null value withdraws one. Every revision is certified on the shared knowledge gate:
`security.capture_date_context` records its commit time as its `known_from` in
`market_data.interval_series_knowledge_receipts`. Row triggers refuse any update or delete of
the five tables, the owner's included, and runtime reads them only in a current
(non-historical) context, under current market access and, for a series and its revisions and
values, the series' exact reference version.

Four definer operations make up the contract. Each needs a current, non-historical context and
refuses without current authority with `interval_series_denied` (SQLSTATE 42501):
- **`define_interval_series`** needs `WriteMarketDefinitions` and refuses a malformed or used
  code with `interval_series_code`.
- **`append_interval_series_revision`** needs `ImportObservations`. A retried request returns
  its original receipt, and a changed one is refused with `interval_series_conflict`. It refuses
  a stale expected revision with `interval_series_revision_conflict` and, writing nothing, any
  interval of another duration, overlapping another in the revision or a stored interval at a
  different start (a withdrawn one included), or holding a non-canonical or out-of-bounds value
  with `interval_series_values`. A stored interval changes only at its exact start. Checks of
  the request alone run before the shared knowledge gate lock; the replay, head and
  stored-overlap checks and the writes run under it. It rechecks current authority after its
  writes.
- **`read_interval_series`** returns each interval's value in the latest revision known at an
  explicit cutoff, a revision known exactly at the cutoff included, with that head revision.
- **`interval_series_changes`** returns each change with its previous value, actor, reason and
  knowledge time, and a summary per revision, at most 100,000 rows.

Both reads return the whole intervals inside a window no longer than 35,136 intervals, at a
cutoff no later than now, and refuse anything else with `interval_series_window`. They refuse
a From or To strictly inside a stored interval of the series, of any revision and withdrawn or
not, with `interval_series_grid`, so no interval is dropped at either end; an end in a gap is
accepted, and reads never load the pinned clock. Each read
retains one temporal context per cutoff, dated by the cutoff's UTC day, and rechecks reference
access after certifying it. As a new migration it stops automatic hosted
updates until the operator qualifies a new baseline (D135).

## Page-assistant grants

[0068_agent_grants.sql](migrations/0068_agent_grants.sql) lets a person grant an agent
version its reads ([ai-assistant.md](../docs/ai-assistant.md) §7.1). A grant is a
delegation from the person to the agent principal, in the existing delegation tables,
for the permissions the version's tools need and until now plus its grant duration, all
taken from the stored version; the request names only the version. A unique index on
unrevoked delegations keeps one current grant per person and agent, so a grant revokes
the person's earlier one to that agent. The new grant audit, immutable, records each
grant with the version, model identity and permissions it was given for, and each end of
one: replaced, revoked or with Retire. `retire_agent` now also revokes the agent's open
grants and refuses a request identity a grant or Revoke used; otherwise it is as before,
and the replaced definition keeps its owner and grants. Grant and Revoke write control
tables, so outside exclusive admission they refuse with `admission_required` once every
check has passed; `use_grant_admission` binds that admission. The migration first
verifies the helpers it relies on and the definition it replaces. Since a grant is a
delegation with a grant record, it fails, revoking nothing, while any delegation is
unrevoked, even an expired one. As a new migration it stops automatic hosted updates
until the operator qualifies a new baseline (D135).

## Page-assistant turns

[0069_agent_turns.sql](migrations/0069_agent_turns.sql) records turns
([ai-assistant.md](../docs/ai-assistant.md) §5.1, §7.4): conversations, each one
person's in one scope with one agent; turns, each a question to one exact agent version
under the grant that covered it, with its page report, its pinned-context record, the
earlier turns it includes, its runtime set, fencing-token digest, worker generation and
session binding; and each conversation's turn events, appended once. A trigger holds,
for the owner too, that a turn's state and record only move forward. A model call is now
a test's or a turn's: a turn's call names its turn, its attempt and its conversation's
latest event when it opened instead of a request identity, administrator and token
digest, and its outcome may be `cancelled`. `close_test` now closes only a test's call;
otherwise it is as before and keeps its owner and grants. The Providers directory's
latest test leaves turn calls out, with an index for that lookup.

`ask_turn` runs in the person's own request context and refuses a conversation that is
not theirs in the scope, or has another agent, before admission. Admission, under the
workspace's advisory lock, first ends what is stuck: a turn still without its record at
the deadline fails `ask_incomplete`, or ends cancelled once its cancel was requested,
and a turn past its elapsed limit plus the deadline is interrupted. The person's
authority is then checked, after every wait, as for every call and with a covering
grant, before a second active turn (`turn_active`) or one past the workspace's limit
(`workspace_turn_limit`) is refused; the endings stand either way. `pin_turn` writes the
pinned-context record once: over working data it captures once under lock 730849102,
refusing while fewer than the runtime set's reserve of the catalog's 4,096 retained
contexts would remain (`knowledge_budget_reserved`); a retained context is pinned as
named, for a person who may read the catalog's market data.

The worker's operations take no request context. Each but the close presents the turn's
token under the current worker generation; the close needs only the token, so accounting
finishes in any state. A stale token or generation is `agent_runtime_unavailable`, a
write the turn's state does not accept `turn_state_conflict`. A turn makes one call,
retried only after a transport failure or overload whose input is known and that
published nothing, within the version's retries (`retry_not_allowed` otherwise); a retry
after the attempts' reported input exceeded the version's limit ends the turn
`limit_input_tokens`. Opening a call locks the model and provider first, then rechecks
the owner's authority and what stops a call, which end the turn. An answer append takes
the epoch row before the turn and rechecks the owner's authority, so once a revocation
commits it publishes nothing, records the refusal and answers refused `access_changed`,
as every later append does, and the turn can then only fail `access_changed` or be
interrupted; once the turn's cancel is requested it publishes nothing either. The worker
then closes the call with the usage it has and ends the turn, which needs every call
closed; a turn completes only after its call completed, and its terminal event, like its
usage, skips the publication recheck. A turn's usage sums what its calls reported per
dimension, counting unrecognized usage as unknown. Stop, the session's end and triggers
on provider Disable, Replace key and Record terms, model Disable, Retire and grant
revocation request a turn's cancel, unless its publication was refused, and notify the
worker on `assistant_turn_cancel`. `start_worker` now also interrupts every turn an
earlier generation left unfinished, and `provider_directory` leaves turn calls out; both
keep their owner and grants. The migration first verifies the helpers it relies on and
the definitions it replaces. As a new migration it stops automatic hosted updates until
the operator qualifies a new baseline (D135).

## Interval curves

[0070_interval_curves.sql](migrations/0070_interval_curves.sql) lets a curve's constituents be
exact delivery intervals ([ppa-design.md](../docs/ppa-design.md) §6, phase B).
`market_data.contract_intervals` extends one contract with its UTC interval and the labels its
clock gives it: operating date, hour beginning, minute and occurrence (2 only for the second
pass through a repeated local hour). An interval lasts 5, 15, 30 or 60 minutes. Rows are
immutable definition rows, guarded like the contracts they extend, and runtime reads them only
where the exact definition revision is visible, under the same read policies as the other
market definition tables. Directly marked interval prices are ordinary observations of the
interval contracts' series.

`market_data.curve_blocks` makes a curve a block curve: its date-only constituents crossed with
all hours, or with the peak or off-peak hours of one TOU product version, on the clock, holiday
calendar and grid of the curve's delivery profile. `market_data.shaped_curves` defines a shaped
curve by its method (`additive` or `multiplicative`), its calibration policy
(`duration_weighted_block_mean_v1`), its operator version (`block_shape_v1`) and the phase A shape
series its block marks are calibrated onto; `market_data.shaped_curve_blocks` names its blocks.
Block marks are ordinary observations of the block curves. `market_data.curve_actual_rules`
gives a curve with a collected-price source ([0063](migrations/0063_power_curve_settlement_sources.sql))
the instant each interval's actual is due: its start or end plus an offset of up to seven days,
under `interval_actual_due_v1`.

Sealing a definition revision refuses with `interval_curve_definition` (SQLSTATE 23514), naming
the broken rule in the detail:
- an interval contract that is not a forward, does not deliver from its operating date to the
  next day or does not expire at its interval end; a curve that mixes interval and date-only
  constituents; or an interval whose duration differs from its curve's delivery profile;
- a shaped curve code that is also a curve code;
- a block curve that is not a direct curve of date-only constituents on a 5, 15, 30 or 60 minute
  profile;
- a shaped curve without exactly one all-hours block, or the peak and off-peak blocks of one TOU
  product version;
- shaped-curve blocks that differ in quote, commodity, location or delivery profile;
- a peak or off-peak block whose TOU version is not published on its profile's clock;
- a shape series that is not an additive shape in the blocks' quote (additive) or a multiplicative
  shape (multiplicative) on their reference version, clock and grid;
- a due rule on a curve without interval constituents, or whose source differs from the curve's
  delivery profile in clock or interval length.

Every rule that reads a curve's reference rows, TOU versions, shape series or sources requires a
matching visible row, so a row the sealer cannot see refuses the seal. The checks are their own
trigger and leave `validate_revision` unchanged. All five tables are immutable definition rows under the read
policies of the other market definition tables. As a new migration it stops automatic hosted
updates until the operator qualifies a new baseline (D135).

## Page-assistant ask answers

[0071_admitted_asks.sql](migrations/0071_admitted_asks.sql) has `ask_turn` say when its
answer admitted the turn ([ai-assistant.md](../docs/ai-assistant.md) §7.4, §8). Only the
process that asked holds the turn's token, so only the answer that admits a turn may
have that process pin the turn and hand it to the worker; a repeat answers with its turn
as it stands, as before. In 0069 the two answers were alike. Nothing else changes; the
replaced definition keeps its owner and grants. The migration first verifies the helpers
the ask relies on and the definition it replaces. As a new migration it stops automatic
hosted updates until the operator qualifies a new baseline (D135).

## Page-assistant tool steps

[0072_tool_steps.sql](migrations/0072_tool_steps.sql) records a turn's tool steps
([ai-assistant.md](../docs/ai-assistant.md) §7.1–§7.3, §7.5, §7.6, §8).
`assistant.tool_steps` keeps each step that answers a request of a call that stopped for
tools, in order and numbered across the turn: its tool, a read's operation and the instant
it read, the request's input and the code of a refusal or failure.
`assistant.tool_read_access` keeps the access function, permission and catalog each read
ran under. Both are immutable, owned by the security owner with row security forced, and
written only by `record_tool_step`. It takes the epoch row FOR SHARE, refuses a call's
requests that would take the turn past the version's tool steps (`limit_tool_steps`),
rechecks the owner's authority and every source in the agent's authority, recording a
refused publication as an append does, and publishes a step event carrying only the step's
number, tool and code; once the turn's cancel is requested it records nothing. A step
names its own turn's call, through a key on `model_calls(id, turn_id)`, and a step without
input is a refusal of its arguments.

A call's close records how a completed call stopped (`stop`, with `tool_requests` for a
request for tools), so a turn completes only after its last call ended the turn;
`close_turn_call` is recreated with these two more arguments and granted to the runtime
again. The tool loop's next call opens once each request has its step; the version's
retries bound the failed calls of the whole turn, and an earlier call's input not known
ends the turn `limit_input_unverifiable`. A turn's source set is its reads and those of
the turns it included. Before every call and publication it passes as a context issued to
the turn's agent under its grant would answer it, evaluated without one. The owner's reads
hide the answer and text of a turn whose sources the owner can no longer read
(`access_changed`), and each turn they answer says whether that hid its answer (`hidden`);
the worker's answers do not. An ask withholds such a turn, and one whose sources the
covering grant does not list, naming each by a step, and is refused `access_changed` while
the turns it includes use a source the agent can no longer read. The pinned-context record
keeps an As of frame's exact pins, as canonical uuids with an instant the database reads,
and the worker's start answers what tool reads need.

The definitions it replaces in place keep their owners and grants. A turn an earlier
release left unfinished, whose closed call names no stop, is interrupted at the next
worker start, as every earlier generation's turn is. The migration first verifies the
helpers it relies on and the definitions it replaces. As a new migration it stops
automatic hosted updates until the operator qualifies a new baseline (D135).

## Retained interactive risk jobs

The initial [0073_risk_jobs.sql](migrations/0073_risk_jobs.sql) adds complete futures-risk
requests, exact context/book/observation relationships, worker registrations and
atomic lease/publication operations. Current actor, delegation and service scopes
remain authoritative through loading and publication, including revoke/restore.
Frozen input uses are explicit retained pins. A dedicated `openetrm_risk_worker`
role can read only the required financial tables under forced RLS; it cannot
issue runtime capabilities, book trades or launch containers.

[0074_portfolio_risk_jobs.sql](migrations/0074_portfolio_risk_jobs.sql) extends the
same queue to the shared instrument portfolio contract. Exact supplemental swap
revisions, observations, frozen uses and curve members are retained separately;
at that migration, existing futures request conventions and engine fingerprints
remain valid. The later D186 cutover below replaces that coexistence contract.

[0076_custom_curve_projections.sql](migrations/0076_custom_curve_projections.sql)
adds an immutable published custom-output binding to the existing monthly indexed
floating side. The relationship pins the curve version, output node and position,
selection and implementation. Existing indexed save callers retain their original
signature and null-binding command identity. Custom and ordinary projections have
different economic keys; actual-fixing qualification and payment rules remain.
The dedicated worker receives only the additional custom-graph/schedule SELECT
policies and pure visibility helpers, with its independent live service check.

[0077_connected_risk_inputs.sql](migrations/0077_connected_risk_inputs.sql) retains
graph manifests and exact recipe/source-member/sample-observation relationships.
Historical samples stay separate from the primary snapshot's input selections;
each sample keeps its snapshot, instant, use and explicit historical freezing.
Admission checks the selected certified knowledge context. Current authority also
covers retained recipe calendars and schedules, and workers verify reconstructed
manifests before pricing. These tables support the saved managed recipe consumer,
not logical curve activation by name or distributed graph execution.

The D186 connected-engine cutover adds two further schema boundaries:

- [0080_connected_recipe_weights.sql](migrations/0080_connected_recipe_weights.sql)
  admits `custom_curve_recipe_v2` and exact weighted source/member rows for multiple
  source ports. It refuses any saved recipes pending explicit operator
  reset/rebooking; SQL recipe execution is removed.
- [0081_connected_risk_axes.sql](migrations/0081_connected_risk_axes.sql) admits the
  sole portfolio risk operation. Every prepared valuation market retains a graph
  manifest; exact quote/output axes retain their resolved points and contract or
  bucket evidence. Runtime compiled-curve coordinates bind to that graph manifest,
  while persisted contracts retain exact-version foreign keys. A primary frame
  may anchor authority without a primary graph when only supplemental holdings
  are selected. The migration refuses any retained risk jobs, including completed
  jobs, pending explicit operator archive/reset. Legacy futures-risk HTTP fallback
  is removed.

Neither migration automatically deletes data, resets an installation or rewrites
immutable financial history. Both require a separately reviewed schema baseline;
an application or worker rollout cannot apply them implicitly.
See the [cutover checklist](../docs/connected-calculation.md#adopting-the-schema-cutover)
for complete-table inventory, archive/rebooking prerequisites and the separate
transaction boundaries of 0080 and 0081. No in-place reset/conversion tool is supplied.

The consumer and installation prerequisites are documented in
[risk scenarios and jobs](../docs/risk-engine.md) and
[connected calculation](../docs/connected-calculation.md). Existing automation migrations
0035/0036 and generated-close reports remain separate consumers. Apply ordered
migrations only through the reviewed installation process; the worker stack never
migrates an existing database. The disposable check is
`python3 tools/check_risk_jobs_db.py --pg-bin /path/to/postgresql/bin`.
The saved-projection integration gate is
`python3 tools/run_preview.py --pg-bin /path/to/postgresql/bin --dotnet /path/to/dotnet --check --connected-portfolio-check`.
It invokes the custom projection and connected risk SQL checks in its owned
database. Migrations 0076–0077 require a separately reviewed schema baseline;
neither an application image update nor a worker rollout applies them implicitly.

## Page-assistant usage

[0075_model_usage.sql](migrations/0075_model_usage.sql) adds `ReadModelUsage`, held by the
access administrator, with the Usage tab's report and audited export
([ai-assistant.md](../docs/ai-assistant.md) §5.3, §5.4, §9). Three definer operations
recheck it and refuse delegated agent contexts:
- **`usage_directory`**: what a report is grouped by (model, user or agent), its longest
  range, 366 days, and the latest 100 exports with their reader, zone, range and grouping.
- **`usage_report`**: the reader's workspace over a half-open range of local dates, at
  most 366 days (`report_range_invalid`), in a zone the database names exactly
  (`report_zone_invalid`), never `localtime`, `posixrules`, `Factory` or a `posix/` or
  `right/` name, host or tzcode artifacts it may also list. Each day is the half-open
  interval from its start to the next day's start, and a call falls on the day that
  holds its start. A day starts at the earlier of its midnight and the instant after the
  previous date's last microsecond, each read in the zone as PostgreSQL resolves local
  times: a skipped time takes the offset before the transition, a repeated one the
  offset after it. This is the first instant the zone's clocks show the date, except
  where a transition's skipped or repeated time strictly contains midnight in the tzdata
  release the database uses; release 2026c has such dates only before 2011. Where the
  clock moves back across midnight, no single interval holds a date's instants, so such
  a day ends where the next one starts. The report names its format, `usage_report_v1`,
  and a later format keeps a reader for every earlier one, since an export replays the
  report it stored. It states its zone and UTC bounds, each day's bounds, and the
  methods behind its amounts. Per exact currency reference, never added across
  references, a row per model, user or agent, one for provider tests and a total each:
  - count calls by usage state: priced, unpriced, unknown, unrecognized and open, and
    those without a cost;
  - sum each dimension's known tokens beside the calls that left it unknown, counting
    unrecognized usage as unknown, as a turn's usage does;
  - sum the cost of priced calls, with its share of the same-currency total's, and the
    priced calls superseded by a later revision in force at their start, with their
    cost; without a priced call there is no cost, never zero;
  - count turns through their calls in the cell, by terminal state, with the answers'
    cost of priced calls, a cost per answer only while each of their calls there has a
    cost, and the other turns with their cost of priced calls apart.

  Each day has, per currency, the cost of its priced calls, its calls and those
  without a cost. A report names models, users and agents and holds no question,
  answer or page report.
- **`export_usage`**: records the report it returns, with its request, in the model
  administration audit. A repeat answers with the recorded report and records nothing,
  and any other use of its request identity, in Settings › AI or Users & access, is
  `model_admin_conflict`. A constraint keeps an export from naming a provider, model,
  agent or key. The record holds the whole report: a year of 100,000 calls by 50 users
  stored about 14,650 bytes, 129,242 as text ([verification.md](../docs/verification.md)).

`token_cost_report_v1` rounds a cost per answer once to 18 places and a share once to a
2-place percentage, ties to even, and writes each with exactly those places;
`token_cost_display_v1` groups a cost's whole part by thousands and trims its trailing
zeros, rounding nothing. An index serves a report's range of call starts. The migration
first verifies the helper it relies on. As a new migration it stops automatic hosted
updates until the operator qualifies a new baseline (D135).

## Page-assistant event stream

[0078_turn_stream.sql](migrations/0078_turn_stream.sql) adds the live event stream's
read ([ai-assistant.md](../docs/ai-assistant.md) §8). `assistant.turn_stream` answers,
in the owner's own request context under `UseAgents`, one turn of a conversation the
person owns in the scope, its latest or one named in it, as their reads show it: its
state, whether its answer is incomplete or hidden, the instant its elapsed limit
passes, the conversation's latest sequence and the turn's events after a sequence,
the replay recheck hiding a text event's payload. It refuses a sequence beyond the
latest, before the event preceding the turn's first or leaving more of the turn's
events than the read's replay window (`replay_unavailable`), and, for an ended turn, a
sequence after which it has no event (`turn_not_running`). It writes nothing. Text the
worker publishes reaches a stream in the process that appended it, so nothing is
stored or notified for streams. `assistant.owner_event` shows one event as its owner
reads it, and the conversation read is recreated to share it, answering byte for byte
as before and keeping its owner and grants; only `turn_stream` is newly granted to the
runtime. The migration first verifies the helpers it relies on and the definition it
replaces, each with exactly the privileges it was written against, the risk worker's
on the market and reference access functions since 0073 included. As a new migration
it stops automatic hosted updates until the operator qualifies a new baseline (D135).

## Page-assistant workspace grants

[0079_workspace_grants.sql](migrations/0079_workspace_grants.sql) lets those who
administer a workspace's access read its page-assistant grants
([ai-assistant.md](../docs/ai-assistant.md) §7.1). `assistant.workspace_grants` lists
every grant in force there, unrevoked and unexpired, by person and then agent, and the
latest 100 grant audit records, newest first, so a grant older than those records is
still listed. Each names its person, agent and version, the model it was given for and
the permissions it lists, and nothing a turn holds. It needs `ManageIdentities` and
`ManageAccess` in an undelegated, unexpired request context of the workspace, rechecked
after the read as the account directory is, and writes nothing; Revoke stays the
delegator's. A new index serves the latest records. The migration first verifies the
helper it relies on. As a new migration it stops automatic hosted updates until the
operator qualifies a new baseline (D135).


Migration [0082_published_curve_sources.sql](migrations/0082_published_curve_sources.sql)
adds reusable published custom panels (D187). The normalized node binding names
an exact catalog/curve/version/output node, requires a published declared output
and preserves immutable ancestry. Visibility covers transitive native sources,
calendars, schedules and certified publication receipts, with current authority
checked on reads. Closure is bounded to 32 published-source edges per path and
256 exact versions; shared paths are deduplicated. Publication revalidates typed
binding completeness and the explicit whole-panel selection policy. Monthly
projection admission and retained-job source checks use that same closure. Workers
have read-only source-binding access and retain the source execution convention
separately from the risk convention. No saved graph or retained financial result
is rewritten. As a schema change, installation requires a separately qualified
baseline; applying it does not qualify deployment or production throughput.

Migration [0083_calculation_changes.sql](migrations/0083_calculation_changes.sql)
adds transactional, identifier-free calculation wakeups and an authorized
publication/authority head for Live correction contexts (D188). Existing
publication streams remain the durable record. Context certification does not
notify itself; market-only readers cannot observe private trading heads. This is
a schema release requiring the normal separately qualified deployment baseline.

Migration [0084_custom_curve_activation.sql](migrations/0084_custom_curve_activation.sql)
adds complete custom effective timelines (D189). Normalized immutable segment FKs
name exact published outputs. New committed knowledge replaces the whole timeline;
disjoint half-open intervals select its effective version, gaps are inactive and
an empty plan deactivates every date. Certification uses the existing publication
gate, checked commit timestamps and knowledge clock. Current Read/Seal authority
is checked after response assembly, including retries. Runtime callers use the
authorized functions; activation tables are private. Existing Live heads include
these publications; retained financial artifacts do not resolve activation again.

Migration [0085_daily_custom_projections.sql](migrations/0085_daily_custom_projections.sql)
adds explicit daily delivery mapping with null position. Monthly scalar bindings
retain their nonnegative positions, exact identities and policy. Null-safe reuse
and `UNIQUE NULLS NOT DISTINCT` protect normalized bindings and retained job
coordinates. Existing trades, jobs, publication receipts and source relationships
are preserved; neither migration requires record deletion or rebooking. These are
schema releases requiring a separately qualified deployment baseline. A local
synthetic test run does not qualify installation into an existing deployment.

## Page-assistant navigation targets

[0086_navigation_targets.sql](migrations/0086_navigation_targets.sql) records the
targets Navigate issues ([ai-assistant.md](../docs/ai-assistant.md) §7.1, §7.3, §8;
D190). `record_tool_step` is recreated with one more argument, the target, and granted
to the runtime again. Only a Navigate step without a code carries one, and it names
Navigate's check as a read names its read: its operation, `navigation.target_v1`, the
instant and the accesses it ran under, which join the turn's source set.
`assistant.is_navigation_target` accepts exactly a page, selection, context, kind and
label: the page one of the seven the assistant reads, a page target without a
selection, a record target on Curves & prices or the Blotter and a filter target on
any of them with an object of at most 8 KiB, the context the turn's pinned knowledge
mode, context and frame, and the label 1 to 200 characters of plain text; any other
target is `turn_input` and nothing is written. Once the step's publication recheck passes, its
target is published as a `navigation` event, a new event kind, right after the step's
own event and in the same transaction, carrying the step's number and the target; the
answer names the last event's sequence. `assistant.owner_event` is replaced in place,
keeping its owner and grants, so the owner's reads show a navigation event's target as
the hidden marker once the replay recheck hides its turn's answer, as they show its
text. No table is added: a turn's issued handles live in the worker that runs it, and
only a target a Navigate step issues is stored, in its event. The migration first
verifies the helpers it relies on and the definitions it replaces, each with exactly
the privileges it was written against. As a new migration it stops automatic hosted
updates until the operator qualifies a new baseline (D135).

## Hosted page-assistant sessions

[0087_hosted_turn_sessions.sql](migrations/0087_hosted_turn_sessions.sql) binds hosted
turns to their sign-in session ([ai-assistant.md](../docs/ai-assistant.md) §11; D192).
`security.hosted_session_info` is recreated with the session's end as one more column,
keeping its owner and grant, so an application session can end with its sign-in
session; its SQL callers read it by column name. `assistant.ask_turn` is replaced in
place, keeping its owner and grants, and refuses `turn_input` a hosted ask whose binding
names another sign-in session than its request context's or ends after it; a preview
ask is unchanged. A trigger on `security.hosted_sessions` requests the cancel of a
revoked session's queued and running turns with `session_ended`, in id order, in the
revoking transaction, which notifies the worker as every other cancel does. The
migration first pins the definitions it replaces and the helpers the binding relies on,
with their privileges, and refuses to apply over any other.


## Computed curve combinations and proposals

Migration [0088_computed_curve_combinations.sql](migrations/0088_computed_curve_combinations.sql)
adds `weighted_panels` and normalized decimal weights whose exact foreign keys
name their graph edge. Operator/policy/normalization and complete weight coverage
are rechecked on publication, including draft changes after insertion. Published
rows are immutable; the retained risk worker has scoped read access only. No
existing recipes or booked references require conversion.

Migration [0089_curve_agent_proposals.sql](migrations/0089_curve_agent_proposals.sql)
adds read-only curve catalog/preparation tools and proposal target validation.
A proposal names a successful preparation step of its own turn, never arbitrary
model JSON or a URL. The private owner helper rechecks current source access and
returns original arguments/context/pins to the managed revalidation path. It grants
no authoring capability. The migration fails closed over changed helper bodies,
ownership or ACLs under the authority epoch before replacing reviewed definitions.
## Shaped interval price sources

[0090_interval_price_sources.sql](migrations/0090_interval_price_sources.sql) adds explicit
collected-price and expiry contracts for the interval-price resolver. It does not alter 0071.
`shaped_curve_actual_rules` pins one collected source and `interval_actual_due_v1` rule to an
exact shaped-curve revision. Its source must match the period blocks' reference version,
clock and interval length. The shared `collected_source_fits` predicate retains the 0063
USD, outright, multiplier-one, MWh, commodity, location and provider-clock restrictions;
the marked mapping uses the same predicate. Definition, source and reference visibility
remain required, and sealed rows are immutable.

`curve_expiry_rules` allows `freeze_final_settlement_v1` only on direct date-only blocks
consumed by shaped curves. The managed consumer must still qualify and pin the exact final
settlement by source, role, final state, expiry and cutoffs. The rule never substitutes a
last forward mark or turns derived hours into observed actuals.

Each `shaped_curve_blocks` row explicitly declares `anchor_role` as `period` or `balance`.
Existing rows retain their period meaning; new rows have no role default. Period blocks
retain the original all-hours or peak/off-peak partition. A balance block shares its
period block's quote, commodity, location, profile, TOU version and membership. Each balance
constituent must start on an operating date within exactly one matching period constituent
and end at that constituent's end. Selection, overlapping live-anchor refusal, complete
pricing-period calibration and missing live-risk coverage are managed resolver behavior.
New seal failures use `interval_curve_definition` (SQLSTATE 23514), with a rule-specific detail.

This schema change requires a separately qualified deployment baseline under D135; local
verification does not qualify a hosted deployment.

## Asset quantity and location references

[0091_ppa_reference.sql](migrations/0091_ppa_reference.sql) adds immutable definitions in
one exact market/reference bundle. `generation_assets` declares each asset's location,
MW quantity specification and operating clock. `generation_asset_versions` retains positive
capacity bases and optional nonnegative accreditation over nonoverlapping effective intervals.
Every endpoint must be an unambiguous operating-day boundary on the selected clock. The
supported interval-series window is 2000–2099, with the closing boundary at the start of 2100;
IANA midnight validation uses the existing bounded minute-offset proof and refuses ambiguous
or unsupported boundaries. Managed qualification retains the selected clock and tzdb version.
Missing effective coverage is a consuming-operation error; it never selects another version.

`volume_sources` binds one whole-asset capacity-factor forecast and one whole-asset MWh meter.
Exact foreign keys preserve the asset/reference/clock relationship and both series' clock and
15- or 60-minute grid. Sealing checks series kinds, dimensionless forecast factors and compatible
MWh commodity units. Forecast adjustments explicitly declare `apply` with their parameter or
`reflected` with no second parameter. Availability zero and curtailment one are valid. Applied
degradation pins `anniversary_step_v1` and a non-February-29 base date. Stage loss is separate.
`meter_due_v1` requires an integer offset of 0–129600 elapsed minutes after interval end.
No source or deadline default is supplied; quantity calculation selects its pending-actuals policy.

`location_valuation_assignments` retains an effective location/attribute mapping, exactly one
marked or shaped curve, and an additive adjustment in that curve's price unit. Assignments for
the same location and attribute cannot overlap. Energy requires a collected-actual rule;
certificates require direct date-only contracts; capacity requires direct monthly contracts with
exact qualified fixing schedules and expiry no earlier than fixing. Requested gaps and grid
boundaries are checked by the managed consumer. No settlement eligibility or capacity-period
proration is implied.

All four tables use definition guards, restrictive market/reference visibility and current write
authority. Asset versions follow their parent asset; volume sources additionally require both
series to be visible; energy assignments retain collected-source visibility on reads and inserts.
Attribute quantity conversion and period pricing remain later consumers; these assignments
retain their declared quote unit without inferring a conversion or capacity entitlement. Seal failures use
`ppa_reference_definition` (SQLSTATE 23514). Source series revisions remain separately selected
under certified knowledge cutoffs. This migration adds no booking or definition-authoring API,
and requires a separately qualified deployment baseline under D135.


### Durable PPA bookings

[0092_ppa_bookings.sql](migrations/0092_ppa_bookings.sql) retains typed `ppa_sides`,
quantity/source/asset/slot and strike-step children, `ppa_instruments`, normalization
assets and explicit memberships. `ppa_trade_origins`, immutable `ppa_trade_revisions`
and `ppa_revision_bindings` preserve exact bundles, coverage and contract MW. Hashes
narrow candidate lookup; complete reconstructed exact terms establish reuse. Two
explicit memberships never collapse into one side merely because prices match.

`save_ppa_booking` serializes current admission, idempotence and lifecycle writes.
An amendment retains earlier coverage and original terms, adding an adjacent future
binding; termination retains only the earlier prefix. Exact-version foreign keys,
current market/reference authority and immutable records guard these operations.
All original payment months validate before retention. Historical readers use
certified publication prefixes and effective time, with current authority.

Trusted PPA scope readers admit the complete selected position set before revealing
pins. Mixed books remain representable; incompatible valuation bundles refuse the
whole operation. Certified market and discount readers prevent later publication
from entering an older cutoff. No database extension, seed catalog, new market-data
source, settlement ledger or durable valuation report is introduced by 0092.
Existing-close reports are added separately by 0094 below. Migration
0090 belongs to interval price sources and 0091 to PPA quantity references; 0092 was
available when this booking migration was allocated. Deployment requires a
separately qualified baseline under D135.


Migration `0093_ppa_authoring_reads.sql` supports the guided PPA consumer. It adds
one trusted read-only authoring directory and extends the existing complete-scope
reader with bounded historical bindings. Party choices use current certified
knowledge and eligibility at the selected frame's effective instant. Historical
inspection remains available to every authorized reader while operation recovery
stays private to its actor. No tables, write permissions, financial policies or
row-security rules change. Apply 0093 before the new API; deployment still requires
the separately qualified schema baseline. Migration 0092 is unchanged.


### Existing-close book risk

Migration `0094_close_book_risk.sql` adds `close_book_risk_v1` admission profiles,
selected books and resolved factors. The profile retains one recorded close,
certified context, trading publication head, valuation-instant cutoff and explicit
policies. Report mode distinguishes existing from generated closes while sharing
report readers and typed child receipts. PPA evidence pins quantity revisions,
shape revisions, collected actuals, asset versions, payment discount inputs and
separate overdue measures.

`pilot_report_input_pins` connects each report header to observation pins of its
exact close, so existing-close report identity need not equal close identity.
Legacy factor and discount-observation references are backfilled into this
relation without changing their retained financial rows. Upgrade checks compare
all original columns of historical jobs, occurrences, reports and their evidence.

The declared-operation claim overload admits only operations a worker implements.
The legacy signatures retain their earlier operation set, and a generated-v1
occurrence containing PPA bindings refuses before claim. Historical job, run and
report identities are unchanged. Existing-close service reads reuse retained
certification; they do not write market observations, closes or knowledge receipts.
Current service authority and occurrence fences are rechecked across blocking
reads and publication. Apply the migration before the new worker/API binaries.
The optional generated-close cutover is not implemented by this migration.

Bound admission reads immutable interval-series headers through a dedicated
`NOLOGIN`, `NOBYPASSRLS` function owner that inherits the runtime policies. Only
this metadata helper has the narrow current-read exception; scoped, reference and
additional restrictive policies still filter its rows. Runtime roles cannot
assume the helper role. Ordinary historical raw-table reads remain closed, as do
direct revision and value reads. A hidden required header hides its volume-source
binding instead of being recovered through an owner that bypasses row security.


Migration `0095_close_risk_renewal.sql` adds renewable fenced leases only for
existing-close risk, a nonlocking preparation guard, atomic validated report and
terminal publication, exact committed-outcome reconciliation and success-first
cancellation reconciliation. It changes no historical job/run/report identity,
financial row, admission pin or deadline. Existing-close request contexts remain
subject to live lease/current-authority checks even though their token expiry can
span renewals. The internal publisher/completion helper cannot be invoked by
runtime logins. Legacy worker operation gates and generated-close behavior remain
unchanged. Deployment requires the same drained schema-release boundary as 0094.


The final [Phase C qualification](../docs/ppa-phase-c.md) runs the full 45-stage
gate against 0090–0095 and includes fresh actual-role RLS/grant probes and legacy
identity preservation. No migration changed during final reconciliation. Passing
these isolated checks does not authorize a deployed schema upgrade.


Migration 0096 adds the shared [meter-finality prerequisite](../docs/meter-finality.md):
three immutable evidence/receipt tables, typed exact source/raw/calendar relationships,
`VerifySettlementMeters` with no default grants, and authorized one-cell database
publication/selection. Certification is inserted beneath the existing-close worker
context shortcut. It creates no cash lifecycle, HTTP operation or worker. Runtime
admission must be drained for separately qualified schema deployment. Global S1
and gas remain open.


Migration 0097 adds immutable payment-lineage and exact originating membership
mappings under forced RLS, plus scoped plan/read operations and
`ProposeSettlementDeterminations` without default grants. Existing trading
publication certification supplies temporal visibility. It creates no cash
determination, approval, claim, obligation, payment or worker table. See the
[bounded preview contract](../docs/settlement-preview.md). Schema deployment
remains separately qualified; no deployment is implied.


Migration `0099_close_risk_read_authority.sql` selects the worker eligibility
branch explicitly and evaluates the complete current existing-close authority
once per live-context check. Repeated calls still recheck current grants,
ownership, cancellation, lease and overall deadline. Legacy eligibility, function
ownership/ACLs, final read/publication guards and statement timeouts are unchanged.

Migration `0100_close_pin_visibility.sql` qualifies a close's exact native pin
set with certified temporal joins, while rechecking complete current authority
at entry and exit. Missing or ineligible pin evidence refuses the whole close.
Current reads retain their existing behavior; historical reads retain exact
publication transactions, knowledge cutoffs, effective dates and observation-time
bounds. Raw RLS policies and the bounded close-parts reader remain unchanged.


[0101_swap_composition.sql](migrations/0101_swap_composition.sql) serves composed
swap booking and generated/existing-close reports. It retains an exact fixed or first
floating side, the second floating side and explicit coefficients. Floating sides
add typed fixed spreads and retain custom projection references. The fenced
command records each floating slot's derived fixing evidence, compares only
submitted terms on retry, and rechecks current transitive source authority.
Existing zero-spread commands retain their replay contracts and reject subtype
conversion of floating/floating heads. Discount rows add an exact first-floating
membership FK alongside fixed, second-floating and PPA memberships. The inner
report writer preserves the existing renewable publication fence and PPA receipts;
complete-book scope resolves reference versions from the mandatory floating side.
Existing report rows remain unchanged. Apply only
in a reviewed schema window after draining runtime writes. No deployment or
backfill of immutable events is performed by the application.

Migration `0102_side_observation_schedules.sql` retains immutable observation-rule
headers and positive daily quantity weights for each independently selected
floating Side's existing averaging modes.
Exact-version foreign keys bind the curve, index, quote, calendar, quantity unit
and dated contracts. Earlier monthly/daily definitions and writer signatures
remain readable and replayable through the shared private writer. Composed swaps
retain both spread and observation-schedule identity with per-slot fixing evidence.
Before applying this separately qualified schema change, stop write admission and
drain requests. General observation windows and interval pricing remain separate
contracts.

Migration `0105_model_identifier_policy.sql` adds `fixed`/`alias` policy to
immutable model capability versions. Existing versions and the original command
retain their fixed-only contract, including the exact stored request/outcome used
by legacy retries. The extended command records an explicit policy in its audit
payload; changing it appends a capability version. Both policies use the existing
exact served-identifier checks and pinned price revisions. Deploy matching API
and web assets only after separately qualifying the schema update. No provider,
key, account attestation, model enablement or token price is supplied.

Migration `0112_swap_quantity_interval_read.sql` adds a narrowly authorized reader
for one retained scheduled-swap quantity revision. It checks current trading and
exact reference visibility, verifies immutable child provenance, assembles the
ordered intervals, and rechecks authority before returning. This avoids repeating
full visibility resolution for every hourly row. Existing row policies and
direct-table access remain unchanged. It supplies no market or fixing definitions.

Migration `0113_risk_job_runs.sql` lets each queued part of a portfolio risk run state the run it is a
part of, and every queued job the books and portfolios it was asked for (D222). A `BEFORE INSERT` trigger
on `risk.jobs`, `risk.guard_run()` (security definer, owned by `openetrm_security_owner`), checks a
frame's `run` (`id`, `part`, `parts`, with 1 ≤ part ≤ parts ≤ 256) and, under a transaction advisory lock
per actor and run, refuses with `risk_job_run` a part at another catalog, retained context or close (frame:
every close of a date shares a context), for another `scope`, with another part count, or a part number
already taken. `risk.summary` adds each job's `run`, `scope` and `shocks` (the number of its request's
bumps), so every job read and the recent-job list state them. No table changes; retained jobs keep their
frames, and those queued before the migration state no run or scope. Release order: apply the migration
first, then the API and web assets. The earlier API works unchanged on the new schema, but this release's
web reads `run` from every job, and its API would admit the parts of a run unchecked on the earlier schema.
Every frame this release's API writes carries `scope`, so a submission the earlier API committed and that is
sent again with its request identity after the upgrade differs in its frame and is refused with
`risk_job_conflict`; its job stands, and is read from the job history rather than reconciled. As a new
migration it stops automatic hosted updates until the operator qualifies a new baseline (D135).
`CREATE INDEX risk_jobs_run` is partial but not concurrent: it reads every retained job while holding a
lock that blocks new jobs, within the migration's 5 s lock and 15 s statement timeouts. An installation
with a large job history applies it with job admission stopped; a build that exceeds the timeout rolls
the whole migration back.

Migration `0119_agent_job_reads.sql` adds `ReadJobs` to the six human role templates
that hold `RunJobs` and to the agent reader role, and the owner-scoped reads
`automation.owned_jobs(integer)` and `automation.owned_job_history(uuid,bigint)` (D239,
D241). It records job reads as the tool-read access `job_access` in no catalog, adds
`read_jobs` to the agent tools and Jobs & Infrastructure to navigation targets,
and a trigger that keeps each job's owner, tenant and workspace fixed
(`job_owner_immutable`). It writes no job. Replacing the `tool_read_access` check
reads every recorded tool-read access under an exclusive lock on that table, within
the migration's 15 s statement timeout. The new rule only widens the old one, so
the scan cannot fail, but its time grows with the steps an installation has
recorded; one with a large assistant history applies the migration with assistant
turns stopped, and a scan past the timeout rolls the whole migration back. A guard refuses the migration if a helper it relies on or replaces
differs from the reviewed definition. Apply the migration before the API and web
assets: the earlier API never offers `read_jobs`, and this release's API records the
`job_access` access, which the earlier schema refuses. As a new migration it stops
automatic hosted updates until the operator qualifies a new baseline (D135).

Migration `0128_agent_curve_drafts.sql` is the database groundwork for the page
assistant's custom-curve drafts (D260). It adds
`market_data.custom_curve_generation_savers`, which records who saved each draft
generation (`person`, or `assistant` with its turn and step, the step checked at
commit), whose `saved_by` the risk worker reads as it reads curve versions, under its
live service authority, never the actor, turn or step; `security.custom_curve_saver(uuid,uuid,integer,text,uuid,integer)`, the actor its insert policy
admits; `security.custom_curve_agent_writable(uuid,uuid,integer,uuid)`, the
assistant's scope; `save_custom_curve_draft` to the agent tools, needing
`ReadMarketData` and `WriteMarketDefinitions`; and a `draft` navigation target for a
save step that recorded the assistant as a saver. It
adds `DraftCustomCurves`, held only by the agent reader role, and
`security.claim_custom_curve_draft`, through which an agent context, fenced by
`assistant.fenced_turn` with its turn's token and the current worker generation, claims the one curve version a step of its turn saves (a new curve only while the
catalog holds fewer than 64, counting curves the agent cannot see), locking the
turn and the version until it commits; each author policy of the ordinary save's
tables gains an agent twin that requires that claim and the agent's current
authority, `security.custom_curve_visible` shows a claimed draft to its agent, and
a deferred constraint trigger on each of those tables checks every agent write at
commit. A guard refuses the migration if `assistant.agent_tools()`,
`assistant.is_navigation_target(assistant.turns,jsonb)` or
`security.custom_curve_visible(uuid,uuid,integer)` differs from the reviewed
definition, if a policy it twins does not name the author permission exactly once
(the twin copies the rest of the policy as installed), or if a tool other than
`save_custom_curve_draft` needs `WriteMarketDefinitions`. Existing drafts have no saver record, so the
assistant may not change them. As a new migration it stops automatic hosted updates
until the operator qualifies a new baseline (D135).

## Booked executable Side programs

Migration `0129_booked_side_programs.sql` adds one immutable executable artifact
per retained Side schedule. Exact-version relationships remain in the typed
schedule tables. Program bytes and typed content seal in one transaction;
authorized direct reads require the selected publication/context and current
source access. The migration refuses any existing retained schedules and requires
an explicit rebooking release. It performs no read-time backfill or compatibility
conversion. See [the storage contract and qualification boundary](../docs/booked-side-programs.md).

## Reference display history

Migration `0130_reference_display_history.sql` adds the read-only
`security.reference_display_history(uuid,uuid,text,text)` behind a reference
item's History (D263). It returns `{versions,truncated}`: the item's latest 20
applied display versions, newest first, each with its version, item, applied time,
the author's current workspace display name and the fields its edit changed, and
whether earlier versions exist. A futures product's history includes its
contracts' label edits. The function re-proves the reference actor after reading,
returns no versions under a historical context and, in working data, refuses a
caller holding neither `WriteReferenceData` nor `SealReferenceData`. It writes
nothing and changes no table. As a new migration it stops automatic hosted
updates until the operator qualifies a new baseline (D135).

## Risk controls during input loading

Migration `0137_risk_input_load_locks.sql` changes the job-row locks in
`risk.owned_attempt` and `risk.cancel` to `FOR NO KEY UPDATE`. The attempt-context
foreign key inserted by `risk.bind` retains a `KEY SHARE` lock until input loading
commits; heartbeat and cancellation must not wait for that transaction. The new
locks still serialize state changes and retain all token, authority and result
publication checks. Claim/recovery locking, worker grants and deadlines remain
unchanged. `tools/check_risk_jobs_db.py` verifies both controls with the actual
bound transaction held open, along with stale-token and cancellation-first
result refusal. This additive migration requires the usual operator-qualified
schema baseline (D135).

## Worker reads of retained swap quantity intervals

Migration `0138_swap_quantity_worker_read.sql` exposes the existing exact retained
quantity reader to risk workers through a guarded wrapper. The wrapper checks
`risk.require_worker_attempt()` before and after reading; the original reader
retains its trade visibility, exact reference, child provenance and post-read
authority checks and is no longer directly executable by runtime or worker roles.
Settlement completion and contract bridges aggregate this reader's interval
bounds, avoiding a raw per-interval RLS scan. The scheduled fixture checks both
sides' independent London DST bounds, unbound access, stale and expired leases,
cancellation and revoked reference authority. This schema addition requires an
operator-qualified baseline (D135); it changes no worker deadlines.

## Market dashboard

Migration `0139_dashboard_layouts.sql` stores one Market Dashboard layout per
account and workspace in `presentation.dashboard_layouts` (D265), with its saves'
request replay in `presentation.dashboard_layout_requests`. Both tables force row
security: `security.dashboard_identity()` admits only the human actor of the
current request context holding `ReadMarketData`, and each row is visible and
writable only by its own account. A layout is at most 24,000 bytes of JSON naming
curves, contracts and definitions; the API validates its shape. The runtime role
may update a layout in place and only insert requests. As a new migration it stops
automatic hosted updates until the operator qualifies a new baseline (D135).

Migration `0140_risk_run_definitions.sql` stores saved risk run definitions
(D266): `risk.run_definitions` owned by one account, immutable
`risk.run_definition_versions` (name, preset and `saved_at`, the database clock at
the save, never a knowledge time), `risk.run_definition_books` with exact foreign
keys to `trading.books`, and `risk.run_definition_sizes`, one positive size per
exact price unit as foreign keys into reference currencies and quantity
specifications. `risk.definition_runs` records each run's version and retained
context, and `risk.definition_run_jobs` the job of each of its at most 256 parts.
`risk.definition_identity()` admits only a human actor holding `RunScenario`;
definitions and requests are visible to their owner, and versions, books, sizes,
runs and run jobs through their definition or run. Every table refuses update and
delete. As a new migration it stops automatic hosted updates until the operator
qualifies a new baseline (D135).

Migration `0141_risk_run_knowledge.sql` makes a definition's runs known only
through certified commit receipts (D267). Deferred constraint triggers publish a
run's creation, and each of its parts reaching `completed`, `failed` or
`cancelled`, into `risk.definition_run_publications` at commit under the knowledge
publication lock (730849102); other risk jobs publish nothing. It wraps
`security.capture_date_context` (renaming the previous wrapper
`security.capture_pre_definition_run_context`) so that capturing a context
certifies each publication's commit time into immutable
`risk.definition_run_receipts`, as pilot reports are (0057); a risk worker never
certifies. `risk.definition_run_history(uuid,uuid,uuid)` returns a definition's
runs known at a context's cutoff, and only to the definition's owner with
`ReadMarketData`. Worker finishes and cancellations of definition parts now commit
under the publication lock; contention with concurrent context captures is not yet
measured (docs/verification.md). As a new migration it stops automatic hosted
updates until the operator qualifies a new baseline (D135).


## 0181–0183: operating policy and personal presentation

0181 adds scoped immutable assistant/access operating revisions and receipts,
exact policy pins for new turns, agent versions and grants, and fail-closed helper
body/owner/ACL guards. New asks require runtime `turns_v12`; retries keep their
original result. 0182 adds human/workspace/example presentation revisions, owner
binding and idempotent optimistic saves, without financial context fields. 0183
uses current access policy at sign-in/enrollment/invitation admission and retains
session/invitation/login lineage. Old rows keep their recorded identity and expiry;
no prior policy is invented. The four-argument invitation claim is closed.

These migrations stop automatic hosted updates until the operator qualifies the
schema, API, explicit process/connection configuration and gateway together. See
[operating configuration](../docs/operational-limits.md#implemented-consumers-d302)
and [the hosted transition](../docs/hosted-pilot.md#operating-configuration-transition-d302).

## Migration 0184: shared facility quantities

The [facility contract](../docs/facility-quantity-ledger.md) adds exact-version
point/commodity/quantity/legal-entity relationships, typed retained gas-day targets,
immutable source/limit/plan revisions and actor-scoped request receipts. Definer
operations authorize reads/writes; forced RLS hides tables from runtime. Deferred
triggers independently enforce chains, provenance and source/target conservation.
Metadata or clock changes cannot create a fresh logical-day pool. Existing trade
readers receive only their own allocation projection, without facility totals or
global head identities. The operations and limits role presets are unassigned.
No legacy rows are rewritten. Qualify this schema and matching API/roles together
before any hosted activation; no automatic deployment is authorized by this increment.

## Migration 0185: facility read plans

The facility scope view reads its location, commodity, unit and legal-entity labels
by each ledger's exact keys; foreign keys and the header trigger guarantee those
rows, so the view returns the same rows. `security.facility_gas_target` selects the
trade's latest visible revision once before matching the requested day's schedule
rows. With partial statistics on small tables, the previous joins let the planner repeat
per-row visibility checks for every combination of reference or schedule rows. The
migration refuses an unexpected predecessor view or function and keeps owners and
privileges. Results, refusals and visibility rules are unchanged; no rows are rewritten. See
[verification](../docs/verification.md#facility-read-plans-2026-11-03-local).

## Migration 0188: volatility-fit admission authority

Native fit submission rechecks publication, trade-read and market-read authority
before returning a new job, the request's retained outcome or a queued-job reuse.
Token expiry during an advisory-lock wait refuses with `risk_job_denied`; any
reuse alias in that transaction rolls back. Existing jobs, permissions and
request outcomes are retained. The migration changes only the existing definer
function, preserves its owner and privileges, and requires a qualified schema
release. The owned stock PostgreSQL regression observes both advisory waits,
expires the bound token naturally and also checks valid replay and reuse.

## Migration 0341: option sensitivities of a fitted surface

A fit request states its option sensitivity selection under the `sensitivities`
key, which admission now requires to be an object. A stored surface states the
selection its analytics were computed under, and the recording compares a refit
with the latest revision of the same location and the same stated selection: the
same inputs and selection with other content remain `vol_surface_nondeterministic`,
and another selection records a new revision that the read returns as the
newest. A surface that states no selection is refused with `vol_surface_input`.

Surfaces stored before this release state no selection. The migration removes
them with their pinned inputs and command receipts; their fit jobs and request
identities remain as operational history, so each product is refitted after the
release. A completed fit also reports its analytics' tree prices and time. The
four existing functions are patched in place and keep their
owners and privileges; a function that no longer reads as expected stops the
migration. `options` joins the pages whose assistant guidance can be configured.
It requires a qualified schema release.

## Migration 0401 — atomic curve mark batches

The market editor publishes up to 240 supplied volatility cells or correlation
cells for one exact definition/reference source and effective instant. A changed
batch appends one trading publication. Every successful command owns one
actor-scoped receipt. An identical value at the same effective instant
acknowledges its original revision, including after a correction. Each editor
receipt records both the accepted revision and the chain head at publication.

The existing single-curve and single-pair commands keep their receipt formats
and share the private cell recorder with the batch command. Editor cells and
history qualify facts by certified trading prefix and knowledge time. History
labels each revision's effective eligibility. The editor checks market read
authority, requires observation import authority for publication, and recovers
an owned receipt from its recorded business date, cutoff and database lineage.
The editor exposes bounded definer operations to the runtime role. The existing
trade valuation and risk-worker reads retain their own authority boundaries.

See the [editor contract](../docs/curve-marks-editor.md) and
[verification](../docs/verification.md#curve-marks-editor-d453).

## Migration 0467 — settlement terms and counterparty statements

`desk.settlement_terms` retains an agreement's settlement terms by agreement code,
each revision pinning the exact agreement revision it was recorded against and,
for local-date due grouping, one exact published clock capture. Products are
limited to physical gas, the only statement consumer. `desk.save_settlement_terms`
records a revision under `ManageAgreements` with request receipts, head checks and
identical-head acknowledgement; `desk.settlement_terms_directory` lists them.
`security.read_settlement_gas_trades` supplies the statement read's candidate gas
trades, admitted agreements and visible terms under `ReadSettlementStatements`,
bounded to 256 trades. The migration adds the opt-in `settlement_officer` role.

See [settlement statements](../docs/settlement-statements.md).

## Migration 0474 — counterparty document series, billing details and documents

`settlement_data.document_series` retains one legal entity's immutable numbering
format and the exact published clock capture that dates its documents.
`desk.legal_entity_billing_details` and `desk.counterparty_billing_details` retain
revisioned, effective-dated addresses, contacts and optional tax registrations,
each pinning the party revision it was recorded against.
`settlement_data.counterparty_documents` retains each numbered invoice or net
statement of an agreement, delivery month, exact currency revision and kind, with
its ordinal and predecessor, governing terms, series, party and billing details
revisions, totals, document date and content digest. Its gas bills, lines, due rows,
exclusions and command receipts are child tables; a bill direction is on at most
one document, and a deferred trigger checks that each document's lines, due rows,
totals, label, number format, date, predecessor and digest are consistent with the
bills it covers and the references it pins.
`security.preview_counterparty_document`, `security.issue_counterparty_document`
and `security.read_counterparty_documents` assemble, issue and read documents;
`desk.save_document_series` and `desk.save_billing_details` record setup. The
migration adds `IssueSettlementDocuments` to `settlement_officer` and the opt-in
`settlement_administrator` role.

See [counterparty documents](../docs/settlement-documents.md).
