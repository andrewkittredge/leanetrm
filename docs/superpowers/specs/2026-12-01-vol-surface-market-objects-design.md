# Volatility surfaces as priced market objects

Status: **approved design (2026-12-01), recorded in [D512](../../decisions.md#d512--volatility-surfaces-as-priced-market-objects).**
Increment 1 (surface definitions, dated absolute default shocks and D408 option
analytics consumption,
[D513](../../decisions.md#d513--volatility-surface-definitions-and-dated-absolute-default-shocks))
and Increment 2 (certified per-product surface bindings and explicit opt-in
`vol_surface_bound_v1` option valuation,
[D514](../../decisions.md#d514--certified-per-product-volatility-surface-bindings-and-opt-in-surface-backed-option-valuation))
are **merged on `master`** (PR #441 with PR #448 integrated; not yet deployed).
Increment 4 (parallel `absolute`/`relative` portfolio surface shocks, `relative`
default shocks, single-axis dual `vega`/`relativeVega` analytics and
volatility-layered `PriceSteps` refresh) is **merged on `master`** (PR #461) under
[D518](../../decisions.md#d518--parallel-volatility-surface-shocks-relative-defaults-dual-vega-analytics-and-volatility-layered-price-steps)
(not yet deployed). Scheduled close-triggered fitting (Phase B) is
**pending review in PR #462** on branch `vol-surface-close-sweep` under
[D521](../../decisions.md#d521--scheduled-close-triggered-volatility-surface-fitting-sweeps)
(not yet merged or deployed). Increment 3 (nullable `transport_wing_rule`,
smooth-model `sticky_moneyness_model_v1` dynamics, dynamics-named Greeks and
explicit opt-in fixed-strike versus fixed-moneyness option volatility P&L
attribution) is **implemented locally on branch `vol-surface-sticky-moneyness`**
under
[D522](../../decisions.md#d522--sticky-moneyness-volatility-dynamics-transport-wing-rules-dynamics-named-greeks-and-pl-option-volatility-attribution)
(not yet merged or deployed). Default shipped valuation
remains `option_implied_volatility_held_v1`; Increments 5–8
remain planned work. See [volatility surfaces](../../vol-surfaces.md) and
[futures options](../../futures-options.md#valuation).

## Purpose

A volatility surface becomes a market object in the same sense as a price curve. It
holds the market's volatilities for one option chain at one close and states how it
is shocked. Options read their volatility from it as an input and know nothing about
how it is built, moved or shocked. Risk shocks the surface, calls PV up and down and
reports the differences; delta, gamma, cross gamma, theta and vega all come from that
repricing. First-class surface shocks also replace the bounded sets of per-series
volatility shifts that the option analytics use today (`FuturesOptionSensitivities`).

## Principles

1. **Instruments are unaware.** An option declares a volatility input and prices
   from whatever value the scenario supplies, as `FuturesOptionInstrument` does now
   through `PricingInputs.Volatility`. No instrument, book or report knows the
   surface's model or its shocks.
2. **Traded series are anchors.** A series with an exchange settlement is valued at
   its own settlement-implied volatility, exactly. No model, smile or interpolation
   replaces a traded value, and no buffer is added. Price curves follow the same rule:
   their interpolation is `none`, so only contract prices exist.
3. **Everything else is an explicit, versioned choice.** Every setting is selected,
   recorded and echoed. A coordinate or move the selected settings do not cover is
   refused with a structured error naming it. Nothing falls back silently.
4. **Shocks live on the market object.** The surface owns how it is shocked and its
   default shock size (D502). Reports and scenarios choose which shocks to apply.
5. **No setting ahead of its consumer.** A setting enters the definition in the
   increment whose consumer reads it.

## Terms

- **Chain.** All listed series of one exact futures option product version at one
  close, as a surface is keyed today.
- **Slice.** The series of one expiry. Each slice has its own underlying futures price
  F, read from the same snapshot. In commodity products consecutive slices usually
  exercise into different delivery months.
- **Coordinate.** Log-moneyness k = ln(K / F) within a slice, as today.
- **Anchor.** A series whose settlement solved for an implied volatility at the close.
  Each listed put and call is its own anchor and prices at its own volatility, even
  where they share a strike (American exercise and clearing-increment rounding make
  them differ). A series valued at intrinsic is not an anchor and keeps its declared
  fallback policy.
- **Node.** The surface's value at a listed strike: the out-of-the-money anchor's
  volatility, the put for K < F and the call for K ≥ F (`OtmRight`; K = F takes the
  call, with no averaging). Where the out-of-the-money right did not solve there is
  no node at that strike, as in D304, while a solved in-the-money right still prices
  from its own anchor.
- **Model.** An `IVolModel` (today `smile_quadratic_log_moneyness_v1`) fitted to a
  slice's nodes, giving a smooth σ̂(k). It shapes moves of the surface. It never sets
  a traded series' base value.

## Decided by the owner (2026-12-01)

1. **Per-product binding.** Each option product resolves its surface definition
   through a certified, revisioned per-product binding stored in `market_data` (riding
   `trading.publications` and `trading.knowledge_receipts`, as curve shock defaults do
   under D502), governed by `SealMarketDefinitions` for writes and `ReadMarketData`
   for reads (no `ReadTrades`). Each binding revision points by exact foreign key to
   an immutable `(definition_id, definition_version)` for one `futures_option_products`
   row. A valuation policy selects the volatility source convention explicitly rather
   than repeating a per-product map in every request; retained risk jobs pin
   `(binding_id, definition_id, definition_version, vol_surface_revision_id)` at
   admission.
2. **Increment 1 default consumer.** Increment 1 wires the D408 option analytics to read
   and pin the surface definition's active default shock (absolute basis only;
   relative enters in Increment 4). Every published surface definition therefore has
   a default shock and an executable consumer from version 1, avoiding both inert
   settings and a legacy no-default backfill path.
3. **Scheduled fitting.** Close-triggered surface fitting stays a separate increment
   after Increment 4, reusing the D493 close-sweep pattern per close session with
   explicitly enrolled products and definitions under a scoped service principal.
   Surface-backed valuation remains explicitly opt-in until scheduled fitting ships.
4. **Worker fencing, multiplicative composition, explicit arbitrage choice and
   migration continuity.**
   - `openetrm_risk_worker` runs both `vol_surface_fit_v1` jobs and portfolio risk
     jobs. Rather than inheriting `security.curve_shock_default_authority`'s blanket
     worker denial, admission pins exact definition, shock-default, binding and
     surface revision identities in the job payload, and the worker validates/reads
     them through dedicated attempt-fenced SQL readers under current actor authority
     and a live lease.
   - Relative volatility shifts use a parent-multiplicative convention
     (`relative_annualized_volatility_parent_multiplicative_v1`), keeping shift
     arithmetic exact in `SignedRatio` and rounding once half-even to 30 places at
     the `LatticeDecimal` boundary. Under combined sticky moneyness and parallel
     relative shock `(1 + h)`, the shock scales both anchors and the smooth model `σ̂`,
     giving `σ′ = (σ_base + σ̂(k′) − σ̂(k)) · (1 + h)`.
   - Arbitrage checks in Increment 6 require an explicit choice on the definition
     (`report` or `refuse`), never a silent default; `report` is offered for listed
     chains and `refuse` is for smooth definitions pricing off-anchor coordinates.
   - Increment 1's migration creates no fabricated surface definitions or defaults
     (D502 rule). Existing pre-definition surface revisions remain immutable legacy
     history; the interactive preview seed publishes explicit synthetic demo
     definitions and defaults.

## The surface definition

A **surface definition** is a new versioned object in `market_data`, for one exact
futures option product, governed as curve definitions are:

- Read published definitions: `ReadMarketData`; drafts are visible to
  `WriteMarketDefinitions` and `SealMarketDefinitions`.
- Save drafts: `WriteMarketDefinitions`.
- Publish a version, with its first default shock, and record default-shock
  revisions: `SealMarketDefinitions`. An approver needs no `ReadTrades`.

A version states only what a current consumer reads:

| Setting | Enters in | Consumer |
| --- | --- | --- |
| Model | increment 1 | the fit |
| Solver policy (`american_futures_option_crr_v1` for American, `european_futures_option_black76_v1` for European) | increment 1 | the fit, and the parity check of every consumer |
| Model transport wing rule | increment 3 | sticky moneyness |
| Arbitrage check policy, `report` or `refuse` | increment 6 | the fit and every pricing read |
| Strike interpolation and extrapolation | increment 7 | over-the-counter coordinates |
| Time interpolation within one underlying | increment 7 | over-the-counter expiries |

**Default shock (as D502).** The default shock is not part of the immutable version.
Publishing a version requires its first default atomically (enforced by a deferred
constraint, as in `0453_curve_shock_defaults.sql`); later changes are dated revisions
with an effective instant (or from the version's start while all predecessors apply
from the start) and a reason, read at a business instant and knowledge cutoff under
`SealMarketDefinitions`. A default is one of:

- **absolute** (enters in increment 1): an exact positive amount of annualized
  volatility (0.01 is one volatility point), admitting an exact half step;
- **relative** (enters in increment 4): an exact fraction of each volatility strictly
  inside (0, 0.5), admitting an exact half step, so the double down step `1 − 2h`
  stays positive.

A consumer pins the default revision it read (D506) and refuses a different one on
replay. Defaults are stored as their own revisioned owner family in `market_data`
(`market_data.vol_surface_shock_defaults`), with the volatility bases only.

## Increment 1: surface definitions, absolute defaults and D408 analytics

- Author, save, publish and read versioned surface definitions in `market_data` for
  an exact `futures_option_products` row, naming `model` and `solverPolicy` matching
  the product's exercise style.
- Publish atomically with a required first `absolute` default shock; record dated
  revisions under `SealMarketDefinitions` with D238 command replay and same-fact
  idempotency.
- Fit admission pins `(surface_definition_id, surface_definition_version, shock_default_id)`
  and validates that the active default revision at the close matches; the risk worker
  verifies the pinned definition and shock default through an attempt-fenced reader
  under current actor authority.
- Option analytics (D408) replace the hardcoded `0.01` volatility bump with the
  pinned absolute default shock revision; the surface echoes the definition version
  and default shock revision it was fitted under. Changing the default shock via a
  dated revision records a new surface revision on refit without minting a new
  definition version.
- Pre-definition stored surface revisions stay immutable legacy history; no migration
  backfills definitions or defaults. Preview seeding publishes explicit synthetic demo
  definitions and `0.01` defaults for ON and LO.

## Increment 2: valuation reads the surface

- **Binding.** Each product resolves its surface definition through the certified,
  revisioned per-product binding in `market_data`, read at the close's business
  instant and knowledge cutoff. A held product with no binding is refused
  (`vol_surface_binding_missing`). A valuation policy selects the volatility source
  explicitly: `option_implied_volatility_held_v1` (today) or surface-backed
  (`vol_surface_bound_v1`). There is no automatic switch.
- **Revision pinning.** A valuation pins the exact surface revision for the close. A
  retained risk job pins `(binding_id, definition_id, definition_version,
  vol_surface_revision_id)` at admission, and its worker reads that exact revision
  through a fenced worker reader, never the latest.
- **Solver parity.** The surface's solver policy must equal the valuation policy's
  option numerical policy exactly. A Leisen-Reimer valuation against a CRR-fitted
  surface is refused (`vol_surface_solver_policy`), since base PV would not equal
  settlement.
- **Freshness.** A surface whose `inputsRevised` is true, or whose pinned settlements
  or discount points differ from the valuation's, is refused (`vol_surface_stale`).
- **Anchors and receipts.** An anchor's volatility is the stored solved volatility.
  The receipt names the surface revision, definition version, series and volatility;
  it does not claim bisection iterations, which a stored surface does not keep. Under
  sticky strike a gap expiry's anchors still price from their stored volatilities.
- **Parity gate.** For listed books the base PV and every sticky-strike shocked value
  equal `option_implied_volatility_held_v1` exactly. That equality is the increment's
  acceptance check.
- **Missing surface.** A surface-backed policy with no fitted surface for a held
  product at the close is refused (`vol_surface_missing`). Fitting is manual until
  scheduled fitting ships, so the policy stays opt-in.
- **Lifecycle projections.** `FuturesOptionCashValueBinding` and
  `FuturesOptionPhysicalValueBinding` (D401) stay on
  `option_implied_volatility_held_v1` and refuse a surface-backed policy until they
  are extended.

## Increment 4: shocks and default shocks

- **Parallel absolute.** Every anchor and node moves by `h`. Measure: `vega`, per 1
  volatility point.
- **Parallel relative.** Every anchor and node scales by `(1 + h)` under
  `relative_annualized_volatility_parent_multiplicative_v1` (exact in `SignedRatio`,
  rounded once half-even to 30 places at `LatticeDecimal`). Anchors scale by their
  own volatility, not by an offset to a node, so an absent out-of-the-money node
  changes nothing. Measure: `relativeVega`, per 1% of volatility.
- **Separate measures.** `vega` and `relativeVega` have distinct units
  (`ScenarioFactorUnit`) and are never added together. In portfolio risk each axis
  produces only its own measure, since volatilities differ across positions; both are
  shown when both run.
- **Option analytics (D408).** Admits `relative` default shocks alongside `absolute`.
  A single series has one `σ`, so one sampled axis gives both measures without
  doubling tree prices: under an absolute default `h` the samples are `σ ± h/2, h, 2h`,
  `vega` is the derivative times `0.01`, and `relativeVega` is `σ` times that, rounded
  once; under a relative default the samples are `σ(1 ± h/2, h, 2h)`, `relativeVega`
  is the derivative with respect to the relative step times `0.01`, and `vega` is that
  divided by `σ`, rounded once. The sampled axis governs the half, nominal and double
  agreement check. First-class surface shocks replace the 16-target `VolatilityWeight`
  chunking in `FuturesOptionSensitivities`.
- **Price steps under volatility layers.** A volatility layer changes the tree's
  price step. `RiskEngine.WithLayer` re-resolves declared price steps when a
  volatility shift is applied, not only when `CalculationAt` changes, so the D395
  two-step check stays valid under stressed volatility.
- **Scenarios.** Explicit scenarios and stresses ("volatility +5 points",
  "volatility × 1.2") state their own shifts and never read the default.

## Scheduled close-triggered fitting

Implemented locally on branch `vol-surface-close-sweep` under
[D521](../../decisions.md#d521--scheduled-close-triggered-volatility-surface-fitting-sweeps)
(migration `0472_vol_surface_close_sweeps.sql`, not yet merged or deployed):

- Reuses the D493 close-sweep pattern on a dedicated
  `vol_surface_close_sweep_v1` operation: explicit per-session enrollment naming
  the exact-version published surface definitions to fit when a close in force
  is recorded (and refit when a replacement close supersedes it), executed under
  a scoped service principal with minimal surface-fitting authority (`RunJobs`,
  `ReadMarketData`, `ReadTrades`, `PublishMarketData`; no `AmendTrade` or
  `BookTrade`; no agent principals or delegations). An unconfigured session fits
  nothing.
- Dispatches standard `vol_surface_fit_v1` jobs into `risk.jobs` (executed by
  `openetrm_risk_worker`), protected by statement-level non-fit write guards,
  deferred commit sealing (`vol_surface_sweep_fit_sealed`), and wrapped
  `risk.authorized(risk.jobs)` binding queued child fits to live human owner
  authority.
- Enables books and closes to adopt surface-backed valuation cleanly once
  merged and provisioned on hosted schedulers.

## Increment 3: sticky moneyness

`sticky_moneyness_model_v1` is a report and scenario setting. When `F` moves to `F′`,
a series with base coordinate `k` and shocked coordinate `k′` takes
`σ′ = σ_base + σ̂(k′) − σ̂(k)`, using the slice's smooth fitted model. Combined with a
parallel relative shock `(1 + h)`, the shock scales both anchors and the smooth model,
giving `σ′ = (σ_base + σ̂(k′) − σ̂(k)) · (1 + h)`. The base value is unchanged, since
`k′ = k` at the base. The transport is smooth for the quadratic and SVI models, so
half, nominal and double differences converge; a piecewise interpolant with `C⁰`
corners at the nodes would make gamma diverge as `O(1/h)`. The model transports even
where strike interpolation is `none`.

- **Wings.** The definition's transport wing rule states how `σ̂` continues beyond the
  outermost fitted strikes for small moves: `model_continuation_v1` (the model itself,
  refused where it is not positive) or `refuse`. A flat wing puts a corner at the
  outermost nodes and is not offered for transport.
- **Gap expiries.** An expiry with no fitted model refuses sticky moneyness
  (`vol_dynamics_unfitted`); it does not fall back to sticky strike.
- **Greeks named by dynamics.** Delta and gamma under sticky strike and under sticky
  moneyness are separate measures; neither is plain "delta" where both exist.
- **P&L explain.** Under sticky moneyness, vega multiplies the volatility change at
  fixed moneyness, net of the smile slide that sticky-moneyness delta already counts,
  so skew P&L is not counted twice.

## Increments 5 to 8

5. **Model-parameter and per-slice vegas.** Each model declares its shockable
   parameters with their unit, valid domain and step convention; the surface's default
   sizes only parallel and per-slice shocks. The quadratic smile's level `a` is
   collinear with a parallel absolute shift, so the two are never summed.
6. **SVI and arbitrage checks.** The check policy is an explicit choice on the
   definition (`report` or `refuse`, never a silent default), with structured
   violation records in reads and receipts. Two kinds: discrete call convexity across
   listed strikes (any exercise style, any grid), and the continuous density condition
   `g(k) ≥ 0` for smooth European parameterizations such as SVI. Calendar checks apply
   only between slices sharing one underlying future (serial or weekly options);
   across delivery months seasonal volatility is not arbitrage and there is no
   calendar check. `report` is offered for listed-option chains; `refuse` is for
   smooth definitions that price off-anchor coordinates.
7. **Over-the-counter coordinates.** Strike interpolation (`none`,
   `total_variance_linear_v1` linear in `w = σ²T` against `k`, or a `C²` residual
   spline) and extrapolation for unlisted strikes; time interpolation only between
   slices of one underlying future, since an intermediate expiry between two delivery
   months has no defined forward.
8. **Curve volatility marks and structured extrinsic consumers.** Gas exercise rights
   (D448), gas swing rights (D457), heat-rate call options (D431) and in-progress
   storage and toll extrinsic models read volatility through the same
   `PricingInputs.Volatility` boundary (Principle 1). Curve volatility marks become
   first-class term-structure volatility objects with their own default shocks. A
   structured transaction booked on a forward/index curve never infers volatility
   from a listed option product silently; it either reads direct published curve
   volatility marks, binds explicitly to a named listed-option surface coordinate
   (such as ATM `k = 0` or an explicit strike/slice coordinate via Increments 2 and
   7), or reads a derived term-structure volatility object explicitly linked to that
   surface. When a structured trade binds to a listed-option surface, shocking that
   surface reprices both the structured extrinsic position and any listed-option
   hedges together in one shared scenario, giving exact net portfolio vega without
   commodity-specific risk code. Multi-period correlations, spot-versus-prompt
   mean reversion and Samuelson dynamics remain separate explicit inputs and are
   never inferred from single-expiry option smiles.

## Structured-transaction design boundaries (from Increment 1 onward)

Even though Increment 1's first consumer is listed-option fitting and D408 analytics,
its contracts must stay reusable by structured extrinsic consumers later:

- Surface definitions and shock defaults live in `market_data` keyed by definition
  identity, never coupled to `FuturesOptionInstrument` or option trade tables.
- When Increment 2 introduces the runtime volatility-surface provider behind
  `PricingInputs.Volatility`, the provider contract accepts any `Instrument` or
  `Side` declaring a typed surface coordinate (listed anchor, ATM `k = 0`, or
  explicit slice/moneyness coordinate), not only `FuturesOptionMarketBinding`.

## Increment order

`1 → 2 → 4 → scheduled close-triggered fitting → 3 → 5 → 6 → 7 → 8`.

Each increment has its own decision, independent checks, adversarial review where
required and pull request. Increment 2 precedes 4 and 3 so base valuation and
scenarios share one surface-backed source under an exact-parity gate; increment 4
delivers portfolio vega and relative vega on listed books without waiting for smile
transport; scheduled fitting prepares operational closes before books adopt
surface-backed valuation by default.

## Measures and where they are used

| Use | Reads | Notes |
| --- | --- | --- |
| Greeks | the surface default shock in force at the close for the step | `vega` and `relativeVega` as separate measures; deltas and gammas named by dynamics |
| P&L explain | vega × the volatility change at fixed moneyness under sticky moneyness, at fixed strike under sticky strike | the residual keeps the rest |
| Scenarios and stresses | their own stated shifts | the surface applies them |
| Historical VaR | historical changes of nodes or model parameters | later; needs a volatility history |
