# Volatility surfaces

## Fitting and valuation capability boundary

Implemented fitting calibrates listed series to their settlements and fits one
quadratic log-moneyness smile per expiry, with residual diagnostics, term/3D views,
background fit jobs and stored per-series Greeks. Default booked-option PV
continues to use each series' own calibration (`option_implied_volatility_held_v1`);
under
[D514](decisions.md#d514--certified-per-product-volatility-surface-bindings-and-opt-in-surface-backed-option-valuation)
(merged on `master`), portfolio Risk also offers explicit opt-in surface-backed
valuation (`vol_surface_bound_v1` / `surface-bound-v1`) through certified
per-product surface bindings, matching `option_implied_volatility_held_v1`
bit-for-bit on base PV and sticky-strike shocks without recalibrating option
trees. Under
[D518](decisions.md#d518--parallel-volatility-surface-shocks-relative-defaults-dual-vega-analytics-and-volatility-layered-price-steps)
(merged on `master`, PR #461, Increment 4), surface definitions also support dated
`relative` default shocks `(0, 0.5)`, D408 option analytics compute both `vega`
and `relativeVega` from one parallel surface axis, and `vol_surface_bound_v1`
portfolio Risk admits parallel `absolute`/`relative` surface shocks (`vega` and
`relativeVega`) and sequential additive/multiplicative volatility stress layers.
Pending review in PR #462 on branch `vol-surface-close-sweep`
([D519](decisions.md#d519--scheduled-close-triggered-volatility-surface-fitting-sweeps),
Phase B, not yet merged or deployed),
**Jobs → Volatility surface close sweep** (`vol_surface_close_sweep_v1`) adds
explicit per-session recurring enrollments that dispatch standard
`vol_surface_fit_v1` jobs into `risk.jobs` whenever a close in force is recorded
or superseded by a replacement close, while unconfigured sessions fit nothing.
On the local branch `vol-surface-sticky-moneyness`
([D520](decisions.md#d520--sticky-moneyness-volatility-dynamics-transport-wing-rules-dynamics-named-greeks-and-pl-option-volatility-attribution),
Increment 3, stacked on pending PR #462; not yet merged or deployed),
surface definitions gain an explicit nullable `transport_wing_rule`
(`model_continuation_v1` or `refuse`, zero backfill on pre-0473 rows), and
opt-in `vol_surface_bound_v1` portfolio Risk (sensitivity, joint
scenarios/derivatives, interactive and queued) and Trading P&L admit explicit
`volatilityDynamics` (`sticky_strike_v1` or `sticky_moneyness_model_v1`),
transporting each solved anchor volatility along the bound slice's smooth fitted
model `σ̂` (`σ′ = σ_base + σ̂(k′) − σ̂(k)`, scaled by `(1 + h)` under combined
relative volatility shifts) in exact `SignedRatio` while keeping
`FuturesOptionInstrument` surface-unaware, reporting dynamics-named Delta, Gamma
and Cross-gamma, and offering opt-in fixed-strike versus fixed-moneyness option
volatility P&L attribution (`opening_central_greeks_with_volatility_v1`).

A price shock under `option_implied_volatility_held_v1` or `vol_surface_bound_v1`
with `sticky_strike_v1` keeps the anchor volatility. Under
`vol_surface_bound_v1` with `sticky_moneyness_model_v1` (D520, local), a futures
price shock shifts each solved anchor by `σ̂(k′) − σ̂(k)` along the slice's
fitted smile while refusing gap expiries (`vol_dynamics_unfitted`), missing wing
rules (`vol_dynamics_wing_rule_missing`), wing breaches (`vol_dynamics_wing_refused`)
and non-positive continuation (`vol_dynamics_nonpositive`). An explicit Options
strategy volatility shift is a different operation. Model-parameter/per-slice
vegas, SVI/arbitrage checks, OTC time interpolation and structured-extrinsic
surface bindings remain open. See
[scenario policy](futures-options.md) and
[P&L explain](trading-pnl.md#current-explain-and-volatility-policy).

Status: Increments 1 and 2 are merged on `master` (not yet deployed); Increment 4
is merged on `master` (PR #461, D518); Phase B scheduled
close-triggered fitting is pending review in PR #462 on branch
`vol-surface-close-sweep` (not yet merged or deployed); Increment 3 sticky
moneyness is implemented locally on branch `vol-surface-sticky-moneyness`
(not yet merged or deployed), verified as recorded in
[D520 verification](verification.md#sticky-moneyness-volatility-dynamics-and-pl-option-volatility-attribution-d520-local),
[D519 verification](verification.md#scheduled-close-triggered-volatility-surface-sweeps-d519-local),
[D518 verification](verification.md#parallel-volatility-surface-shocks-and-relative-defaults-d518-local),
[D514 verification](verification.md#certified-product-surface-bindings-and-opt-in-surface-backed-option-valuation-d514),
[D513 verification](verification.md#volatility-surface-definitions-and-dated-absolute-default-shocks-d513)
and [D304 verification](verification.md#volatility-surfaces-d304). This is not a
production activation record. The base decision is [D304](decisions.md); D356 keys
each surface to its close and adds the surface library;
[D513](decisions.md#d513--volatility-surface-definitions-and-dated-absolute-default-shocks)
(merged on `master`, Increment 1 of
[D512](decisions.md#d512--volatility-surfaces-as-priced-market-objects)) adds
versioned surface definitions, dated default volatility shocks and D408
default-shock consumption;
[D514](decisions.md#d514--certified-per-product-volatility-surface-bindings-and-opt-in-surface-backed-option-valuation)
(merged on `master`, Increment 2 of
[D512](decisions.md#d512--volatility-surfaces-as-priced-market-objects)) adds
certified per-product surface bindings, opt-in `vol_surface_bound_v1` option
valuation and immutable worker-fenced surface pinning on retained risk jobs;
[D518](decisions.md#d518--parallel-volatility-surface-shocks-relative-defaults-dual-vega-analytics-and-volatility-layered-price-steps)
(merged on `master`, PR #461, Increment 4 of D512) adds `relative` default shocks, dual
`vega`/`relativeVega` analytics, parallel portfolio surface shocks/stress and
volatility-layered `PriceSteps` refresh;
[D519](decisions.md#d519--scheduled-close-triggered-volatility-surface-fitting-sweeps)
(pending PR #462 on branch `vol-surface-close-sweep`, Phase B of D512) adds
scheduled close-triggered fitting sweeps (`vol_surface_close_sweep_v1`);
[D520](decisions.md#d520--sticky-moneyness-volatility-dynamics-transport-wing-rules-dynamics-named-greeks-and-pl-option-volatility-attribution)
(local branch `vol-surface-sticky-moneyness`, Increment 3 of D512) adds explicit
`transport_wing_rule`, smooth-model `sticky_moneyness_model_v1` dynamics,
dynamics-named Greeks and opt-in option volatility P&L attribution.

A volatility surface shows, for one listed futures option product at one close, the
implied volatility of every series, a fitted smile per expiry, and how far
each series sits from that smile (its rich/cheap). Under default Risk and close
policies each option series is still calibrated to its own settlement and held
under `option_implied_volatility_held_v1`, as described in
[futures options](futures-options.md#valuation). Opting into
`vol_surface_bound_v1` (`surface-bound-v1`) on portfolio Risk reads each listed
series' anchor volatility or intrinsic-fallback status from the product's bound
fitted surface revision instead.

## Surface definitions, dated default shocks and product bindings (D513 / D514 / D518 / D520)

**Surface definitions** live under **Reference Data → Curves → Surface definitions**
(`market_data.vol_surface_definitions`, `vol_surface_definition_versions`,
`vol_surface_shock_defaults`, migration `0465_vol_surface_definitions.sql`;
`market_data.vol_surface_bindings`, `vol_surface_binding_commands`, migration
`0466_vol_surface_bindings.sql`; relative default shocks and portfolio surface
shock admission, migration `0470_vol_surface_shocks.sql`; explicit nullable
`transport_wing_rule` and sticky-moneyness admission, migration
`0473_vol_surface_sticky_moneyness.sql`). They govern the model,
solver policy, optional sticky-moneyness transport wing rule
(`model_continuation_v1` or `refuse`, nullable with zero backfill on pre-0473
rows), default volatility shock (`absolute` `(0, 1)` or `relative`
`(0, 0.5)`, exact half-divisible) and certified per-product valuation surface
binding independently of trade visibility:

- **Permissions (no `ReadTrades`).** Reading published definitions, shock
  defaults and product bindings requires `ReadMarketData` (drafts are visible to
  `WriteMarketDefinitions` and `SealMarketDefinitions`). Saving definition drafts
  requires `WriteMarketDefinitions`. Publishing a definition version with its
  required initial `absolute` or `relative` default shock, recording dated
  shock-default revisions
  and recording certified product binding revisions require
  `SealMarketDefinitions`.
- **Immutable versions, mutable dated shock defaults.** Each definition version
  pins one exact `futures_option_products` row, one supported vol model
  (`smile_quadratic_log_moneyness_v1`), the solver policy matching the product's
  exercise style (`american_futures_option_crr_v1` for American,
  `european_futures_option_black76_v1` for European), and (under D520) an
  optional explicit `transport_wing_rule` (`model_continuation_v1` or `refuse`;
  when `NULL`, sticky-strike valuation still runs while
  `sticky_moneyness_model_v1` refuses with `vol_dynamics_wing_rule_missing`).
  Publishing requires an explicit positive, half-divisible `absolute` or
  `relative` default volatility shock (at most 18 fractional digits,
  canonicalized). Subsequent shock changes append dated revisions (`effectiveAt`,
  `reason`, D238 request-id idempotency, D375 knowledge cutoffs) without minting
  a new definition version.
- **Certified per-product valuation bindings (D514).** Each listed option product
  can be bound to one published `(definition_id, definition_version)` of the same
  product through dated immutable revisions (`effectiveAt`, `reason`, D238
  request-id replay/conflict and head-based same-fact idempotency, D375 knowledge
  cutoffs). Unbound products receive no default binding and are refused
  (`vol_surface_binding_missing`) when a caller opts into `vol_surface_bound_v1`.
  Retained portfolio risk jobs pin exact `(binding_id, definition_id, definition_version, surface_revision_id)`
  rows in `risk.job_vol_surfaces` at admission and read only those pinned
  revisions in `openetrm_risk_worker` via `risk.read_job_vol_surfaces(job_id, token)`.
- **Endpoints.** `GET /api/vol-surface-definitions`,
  `POST /api/vol-surface-definitions/save`, `POST /api/vol-surface-definitions/publish`,
  `POST /api/vol-surface-shock-defaults/{setup,read,history,record,status}`, and
  `POST /api/vol-surface-bindings/{setup,read,history,record,status}`.
- **Shared tables and readable labels.** The definition library, each published
  definition's shock revision history, the **Product bindings** table and each
  product's binding revision history render in the shared filterable table
  (`data-grid.ts`) with readable model, solver-policy, transport-wing-rule and
  volatility-point labels rather than raw implementation identifiers.
- **Populated upgrade continuity.** Migrations `0465_vol_surface_definitions.sql`,
  `0466_vol_surface_bindings.sql`, `0470_vol_surface_shocks.sql` and
  `0473_vol_surface_sticky_moneyness.sql` fabricate no synthetic definitions,
  defaults, wing rules or bindings and add zero new `xid8` columns. Pre-0465
  stored revisions remain immutable legacy history labeled explicitly as legacy
  on read, and pre-0473 definitions keep `transport_wing_rule = NULL`; preview
  seeding publishes explicit synthetic demo definitions separately.

## The page

**Vol surfaces** is a page in the Markets group of the sidebar. It is listed for a
person holding `ReadMarketData` and `ReadTrades`. It reads at the close (or working
snapshot) and knowledge context selected in the shared header, and has:

- a header naming that close by its session and business day, for example
  *Houston EOD · Fri, Oct 16, 2026*, or a working snapshot by its instant, with the
  vol model shown read-only and a link to **Surface definitions**;
- a shelf of product cards, one per `futures_option_products` row of the reference
  data in force at the context, each saying **Calibrated here** (with its fitted
  expiries and series), **Latest ·** the newest close it is calibrated at, or **Not
  calibrated yet**. Products calibrated here come first. A search box narrows the
  cards through the catalog's own search, and **More products** reads the next page.
  Nothing is chosen for the person;
- a **Term structure** card: the fitted volatility at the money by expiry, drawn
  from each fit's stored level and broken where an expiry is not fitted, over a
  card per expiry with its level, slope, fit points and residual, or why it is
  not fitted. A point or a card brings that expiry's smile into view;
- an explicit **Surface definition** selector listing the product's published
  definitions with their active default volatility shock at the selected close
  (nothing is selected silently); calibrating without choosing one refuses locally
  and submits nothing. When multiple calibrated definitions (including legacy)
  exist at the same close and no definition is selected, the read returns explicit
  `definitionRequired` (`ambiguous: true`) and prompts for a selection;
- where a fit is offered at a working snapshot, a **One day counted on** choice
  of clock with nothing chosen for the person; calibrating without one asks for it;
- in the selected series' readout, **Open chain**, which opens the series' row
  on [Options](futures-options.md#reads-and-entry-points);
- for the chosen product, its calibration state (naming the definition version,
  pinned default shock revision, legacy status where applicable, or revised-input
  / updated-default notices) with *Recalibrate* where allowed, and **Calibrated at**:
  a chip per close the product has a surface at, newest first (disambiguated by
  definition or *Legacy* whenever multiple surfaces share a close);
- a legend for rich/cheap.

A surface belongs to the close it was fitted at, so the page never shows another
close's surface in place of the selected one. When the selected close has none, a
panel says so and offers *Calibrate at* that close to a person who may fit, and
*Open* the newest close this product is calibrated at. Opening a close, from that
panel or from a chip, asks first (D361): switching chooses it in the header's As of
control, so every page reads it, and a recorded close can instead open in a separate
window on the same product, leaving this one where it is. A close of another session is not switched to
for the person (D334): the page names the session to choose in the header. A
replaced close is history, and a historical view offers only its own business day;
the page says so rather than moving.

A fitted surface is drawn three ways, linked so that hovering or focusing a series
in one view highlights it in the others and in a shared readout (series, right,
strike, log-moneyness, market, fitted and rich/cheap):

- **Heat map.** Rows are expiries, columns are the backend's strike axis, and each
  strike's cell is split into call and put. Cells are coloured on a diverging
  rich/cheap scale centred on zero. A cell with no rich/cheap states its reason; a
  strike with no listed series at an expiry is drawn as not listed, which is a
  different state from a data gap. Arrow keys move between listed cells.
- **3D surface.** Project-owned canvas code with no 3D library. Each fitted expiry's
  grid is a row of the mesh, coloured by volatility level; the straight panels
  between expiries are a visual join, not a fit, and the legend says so. Market
  volatilities sit on stalks from the smile, coloured rich or cheap. Drag or the
  arrow keys rotate the view, and a reset returns it to the default angle.
  A rich/cheap of exactly zero is shown as "On the smile", in a neutral colour, in
  every view.
- **Smiles.** One chart per expiry: the fitted grid as a line, the market
  volatilities as points shaped by right, and rich/cheap as bars. Each header states
  the RMS and largest absolute residual and the number of fit points.

The page maps values to pixels, colours and text only. It does not fit,
interpolate, compute moneyness or compute rich/cheap. Wire values are decimal
fractions as the solver returns them (0.012 is 1.2 volatility points) and are
serialized as exact decimal text; the page shows them in volatility points to two
decimals, rounding half to even.

An option trade's Details in the Blotter and the option ticket, once a series is
chosen, link to **Volatility surface**. The link opens the page on that option's
product through the same page change as the sidebar: it reads at the applied
context, and unsaved ticket entries are asked about first. The Blotter's own window
and a trade's own window offer no link, since the page lives in the main window.

## The vol model

The vol model is an explicit input of every fit and read. The response echoes it,
every stored revision records it, and an unknown model is refused with
`vol_model_unknown`; nothing selects a model implicitly. The contract
(`IVolModel` in `OpenEtrm.MarketData`) has an identifier, a fit of one expiry's
points and an evaluation of fitted parameters. One model ships:
`smile_quadratic_log_moneyness_v1`.

- **Coordinate.** k = ln(K / F), with F the expiry's underlying futures settlement
  from the same snapshot. Different expiries may have different underlyings.
- **Smile.** σ̂(k) = a + b·k + c·k², fitted per expiry by ordinary least squares
  with equal weights. The 3×3 normal equations are solved by Gaussian elimination
  with partial pivoting in `LatticeDecimal` (30 fractional digits, half-even, with
  the project's own `ln` and `sqrt`). No numerical library is used.
- **Fit points.** Each strike contributes at most one point: the out-of-the-money
  right's solved volatility (the put below F, the call at or above F). An
  in-the-money series is never substituted for an out-of-the-money one that did not
  solve.
- **Minimum data.** An expiry needs at least five distinct fitted strikes, with at
  least one below F and one at or above it. Otherwise, or when its underlying has no
  settlement, the expiry is `vol_fit_insufficient_strikes` and has no fitted smile.
- **Positivity.** A smile that is zero or below at any fitted strike, or at its
  vertex when the vertex lies inside the fitted range, makes the expiry
  `vol_fit_nonpositive`.
- **Quality.** A fitted expiry reports its parameters, point count, RMS residual and
  largest absolute residual.
- **Grid.** The response gives σ̂ at each strike from the lowest to the highest
  fitted strike in steps of the product's `strike_interval`, ending on the highest
  fitted strike. Nothing is extrapolated beyond the outermost fitted strikes, and
  there is no interpolation in time.

A gap expiry keeps its series and their market volatilities; the page shows it as a
labelled gap.

An expiry whose every series is at or past its expiry is `option_expired`, whatever
its underlying settlement. Its series stay listed, but its strikes are not on the
strike axis, and the page leaves it out of the heat map, the 3D surface and the
smiles, naming it once as expired. Months that have lapsed therefore never widen
the axis or add rows.

## Server-defined surface coordinates (D423)

The 3D mesh consumes a separate projection of the retained fit. No coordinate is
computed from current prices, current time or a series' market volatility.
`POST /api/vol-surfaces/axes` takes the same context, product, model and optional
exact definition selection as the surface read. It returns the available axis
policies and their named presets, with `initialAxis` explicitly offered as
`log_moneyness_v1`. The page displays that selection and its preset points before
sending them explicitly in a surface read. The metadata operation calculates no
surface nodes. Each fitted read returns the same policies in `surface.projection`.

| Axis id | Coordinate | Named preset |
| --- | --- | --- |
| `strike_v1` | Absolute underlying strike, in the underlying futures product's exact quote unit | Listed strikes: the retained union of live listed strikes |
| `log_moneyness_v1` | k = ln(K/F) | −0.10 to +0.10 by 0.01, including both ends |
| `quick_delta_v1` | Call quick delta N(−k / (σ̂(k)√T)) | 10P, 25P, ATM, 25C, 10C: 0.90, 0.75, 0.50, 0.25, 0.10, in strike order |

Put quick delta is call quick delta minus one. ATM is at the money forward:
call quick delta 0.50 and k = 0. This is a display coordinate, distinct from the
American option model's finite-difference delta stored in series analytics.
Every label and unit, including custom point labels, is supplied by the server.

Every live expiry retains `yearFraction`: the exact
`AmericanFuturesOptionModel.YearFraction` under the fit's option policy at its
valuation instant. It also retains the existing `daysToExpiry`. The depth axis
uses that year fraction, in years; height is fitted annualized volatility. The
server supplies all three axes' labels, units and tick values/labels.

`points` is a required array of exact decimal strings, between 1 and 501 entries.
A missing or empty list, nondecimal or nonstring value, duplicate numeric value
(including `0.5` and `0.50`), nonpositive strike, or delta outside (0,1) raises
`vol_axis_points`. An unknown or missing axis raises `vol_axis_unknown` when
points are otherwise valid. Points are ordered by strike: ascending for strike
and k, descending for call quick delta. The server declares quick delta
`reversed` so strike order runs left to right. Their canonical value is their point id.

For each explicit point, each fitted expiry supplies `nodes`: `pointId`,
`axisValue`, `label`, `logMoneyness`, implied `strike`, `fitted`, `covered` and a
structured `reason` (`code`, `message`) when uncovered. A node outside the fitted
range has no fitted volatility; its k and implied strike remain available where
the numerical range permits them. No expiry without a fit gets a mesh row. The
renderer joins consecutive point ids only when all four corners are covered and
the expiry rows are neighbours. It never joins across an uncovered point or a
gap expiry. Each listed series also carries `axisValue`, evaluated with the
fitted smile at its own k, so a market-volatility stalk stands at the surface's
coordinate. A listed series outside the fitted range has no stalk coordinate.

For a target call quick delta, put z = N⁻¹(Δq). With σ̂(k) = A + Bk + Ck²,
solve:

```text
(z√T C) k² + (1 + z√T B) k + z√T A = 0
```

The selected root is continuous with −z√T A/(1 + z√T B) as C tends to zero.
A rationalized evaluation avoids cancellation. A vanished linear denominator
has no finite branch and does not select the other root. The result must
reproduce its target delta within the stated tolerance and must lie inside the
retained fit grid's inclusive bounds. Extrapolation is prohibited.

`vol_surface_axes_decimal_v1` uses the project's 30-place, half-even
`LatticeDecimal` arithmetic and a delta residual tolerance of 10⁻²⁰.
`normal_decimal_taylor_bisection_v1` evaluates the normal integral by a
project-owned Taylor series with 90 fractional digits and rounds once to 30;
its inverse bisects the wide integral to a 30-place root. Normal tails beyond
12 standard deviations round to zero/one (omitted probability below 2×10⁻³³).
The retained plot inputs and returned projection identify both implementations.
Independent reference, symmetry, inverse-grid, tail and branch checks accompany
them; no external numerical dependency is added.

| Code | Meaning |
| --- | --- |
| `vol_axis_inputs_missing` | A stored fit lacks its own year fraction, forward, fitted range, unit or supported policy/implementation pin; current data is never substituted |
| `vol_axis_outside_fit` | This point lies outside an expiry's inclusive fitted range |
| `vol_axis_no_real_root` | The quadratic has no real root on the branch continuous from zero curvature, or that branch has no finite linear limit |
| `vol_axis_root_range` | That root exceeds the supported decimal range |
| `vol_axis_nonpositive_volatility` | The fitted volatility is not positive at the selected root |
| `vol_axis_invalid_root` | The selected root fails the quick-delta residual tolerance |

Coverage codes are per-node gaps, visible on hover and keyboard focus, rather
than a request failure. Missing retained inputs are a structured request error.
Older revisions remain immutable. Metadata discovery exposes an explicit refit
recovery state; migration `0360_vol_surface_axis_inputs.sql` compares refits
within the same retained plot-input policy so a new-policy fit records a new
revision without weakening same-policy determinism or request-id replay.

The sample retains every original strike and all 564 original settlements,
pinned by an independent digest regression. Six additional wing strikes per
expiry use `synthetic_flat_wings_v1`: the existing Black-76 premium generator
and clearing rounding with flatter, explicitly synthetic wing volatilities.
The original high-curvature synthetic smile has no 10-delta roots at several
expiries, so extending it unchanged cannot establish coverage. Added wings
change the fitted smiles and rich/cheap, but no old settlement. The inventory
of affected consumers is recorded in [fixture impact](vol-surface-fixture-impact.md).

## Market volatilities and rich/cheap

Each listed series is calibrated by the same calibration option valuation uses, under
the stated option policy and so by the model of the product's exercise style:
`american_futures_option_crr_v1` for an American product and
`european_futures_option_black76_v1` for a European one (D449). It reads the frame's
`daily_settlement` option and underlying observations and the currency's
payment-discount selection. A series'
outcome is `solved`, `at_intrinsic` (the intrinsic fallback, so no volatility) or the
calibration's error code, such as `option_settlement_missing` or `option_expired`.
Every listed series of the product is shown, a series at or past its expiry with
`option_expired`. Only solved series have a market volatility.

**Rich/cheap is market minus fit**, for every solved series of a fitted expiry, both
rights: its market volatility minus σ̂ at its strike. An in-the-money series'
rich/cheap therefore shows how far it sits from the out-of-the-money smile. A
positive value is rich and a negative one cheap.

The exchange example's settlements come from a synthetic smile in log-moneyness and
time to expiry, with fixed synthetic offsets on eight out-of-the-money series so that
both products show rich and cheap points. Each product lists five expiries of thirteen
strikes, each as a call and a put: 130 series for LO, and 131 for ON, which also keeps
its existing deep in-the-money call that settles at intrinsic. None of these values
is a market level.

## Option analytics

D408. The fit also values every calibrated series and stores, per unit of quote,
its `value` and four sensitivities: `delta` per 1.00 of the underlying futures
price, `gamma` per 1.00 squared, `vega` per volatility point and `theta` for one
calendar day, later minus earlier. Each is `{value, missing}`: an exact decimal,
or the code of why there is none. `priceBump` is the nominal futures bump used.

- **Route.** Each expiry's solved series are one-contract holdings in one
  prepared portfolio, valued by ordinary instrument PV under the shared layers
  through the common finite-difference sampler. Price, volatility and clock are
  sampled separately, so a refused sample leaves only its own measures missing.
- **Selection.** A fit states `{policy, bump, volatilityBump, clock}`: policy
  `option_sensitivities_layers_v1`; `bump` as a trading P&L report states its
  factor bump (`ticks`, `priceSteps`, `absoluteTolerance`,
  `deltaRelativeTolerance`, `gammaRelativeTolerance`); `volatilityBump` matching
  the selected published surface definition's active `absolute` default shock
  revision at the frame's valuation instant and captured context (D513, replacing
  the prior hardcoded `0.01`); and `clock`, null at a recorded close and one of
  the offered clock rules at a working snapshot. When an explicit published
  surface definition is selected, the read returns `sensitivities.offered`,
  `clocks` and `clockRequired` for the page to send back; nothing is filled in.
- **What the surface states.** `sensitivities` on the surface echoes the
  selection with `clockSource` (`close_convention` or `request`), `clockZone`
  and `dayTo`, the instant theta's day runs to, and `surfaceDefinition` /
  `shockDefault` identify the pinned definition version and shock-default
  revision. Each series also has `inTheMoney`, and each expiry
  `atTheMoneyStrike` (the listed strike nearest the underlying settlement, the
  higher of two equally near) and `daysToExpiry` (the model's own year fraction
  as days).
- **Missing codes.** `option_at_intrinsic`, `sensitivity_unstable`,
  `option_sensitivity_clock`, `valuation_time_coverage`, or the code a refused
  sample raised. A series that did not calibrate has no analytics. A pinned
  clock the worker cannot count a day on selects no day: the surface is still
  fitted and its thetas are missing.
- **Inputs.** The discount-curve points the one-day roll read are recorded with
  the fit's other observations, so a revision of one flags the stored surface.
- **Work.** A solved series costs about 17 tree prices beyond its calibration:
  a base value, six samples on each of the price and volatility axes (half,
  whole and double bumps), a base for each of the three sampled requests and
  the day's sample. The expiries are valued in parallel.
- **Identity.** A refit is compared with the latest revision of the same
  location, surface definition version, shock-default revision and stated
  selection (migrations `0341_vol_surface_sensitivities.sql` and
  `0465_vol_surface_definitions.sql`). Recording a new dated shock default and
  recalibrating records a new revision rather than `vol_surface_nondeterministic`.

These are the option model's own figures for the [Options page](futures-options.md#reads-and-entry-points).
They enter no Risk, VaR or P&L report.

## Stored revisions

A surface is stored as an immutable, bitemporal revision (migration
`0186_vol_surfaces.sql`; extended by `0465_vol_surface_definitions.sql`):

- **Business key.** The exact product version (reference catalog, reference revision
  and code, by foreign key), the settlement business date, the vol model, and
  (for post-0465 revisions) the exact published `(surface_definition_id,
  surface_definition_version)`. Pre-0465 revisions retain null definition and
  shock-default columns as immutable legacy history.
- **Location (D356, migration `0212_vol_surface_closes.sql`).** The recorded close the
  surface was fitted at (`close_id`, by foreign key to `market_data.market_closes`,
  which names its session and business day), or none for a working snapshot, and the
  valuation instant. A frame id is session-scoped (each sign-in sees a close under
  its own alias), so it is kept only as provenance and never locates a surface. A
  recorded close must be a close at the revision's valuation instant that pins every
  input of the revision. Working snapshots of one instant can pin different
  observations, so a read or fit-job status also takes the frame's pins: a revision
  is the frame's only when every input is one of them.
- **Business time.** The settlement business date (`effective_on`). For visibility
  it is the start of that UTC date, the date convention of trading contexts.
- **Knowledge time.** The trading publication protocol: each new revision takes the
  next `trading.publications` order, and its knowledge time is that publication's
  commit, certified into `trading.knowledge_receipts` by a later context capture.
  Reads use `security.trading_visible(catalog_id, publication_order, effective_at)`.
  No separate clock or client-supplied time is used, and a revision just recorded
  states no `knownFrom` until a capture certifies it.
- **Contents.** The resolved frame identity, the frame's valuation instant
  (`valuation_at`), the exact observation revisions the calibration consumed
  (`trading.vol_surface_inputs`), the pinned published surface definition version
  and shock-default revision (`surface_definition_id`, `surface_definition_version`,
  `shock_default_id`, all non-null on post-0465 fits), the solver policy, the
  surface as JSON and a digest. The solver policy is the one of the product's
  exercise style: the table admits the two ids, and the recording accepts for a
  product only its own (migration 0398). The `market_data.guard_knowledge_receipt()`
  trigger refuses updates and deletes.
  - The pinned observations are every observation the calibration read: each
    series' option settlement, its underlying futures settlement, and the
    discount-curve points behind each series' discount factor to expiry.
  - The valuation instant is an input because time to expiry runs from it.
  - The digest (`content_sha256`) is the worker's SHA-256 of its canonical
    serialization of the surface. The content is stored as `jsonb`, so the digest
    is not a digest of the stored or returned bytes. Recording compares it, with
    the content, to decide whether a refit reproduced the stored surface.

Recording follows D238:

- A request identity returns its first outcome; the same identity with different
  contents is refused with `vol_surface_input`.
- The inputs of a revision are its valuation instant, its pinned observations and
  its pinned surface definition and shock-default revision. If the key's latest
  revision at the same close (or working snapshot) and valuation instant has the
  same inputs, sensitivity selection, retained plot-input policy and content, it
  is returned and nothing new is stored. The same inputs under those same policies
  with different content are refused with `vol_surface_nondeterministic`. An
  explicit new plot-input policy or a newer shock-default revision records a new
  revision while preserving the old one.
- Different inputs, for example after a settlement or a discount-curve point is
  revised, or a fit at another valuation instant, record a new revision with its
  own knowledge time. Earlier revisions stay readable at earlier
  cutoffs.

A read returns the latest revision of the key at the context's close (or working
snapshot) and valuation instant, whose inputs the frame pins, visible at the bound
context, ordered by publication order, never by row order. When `surfaceDefinition`
is omitted and more than one distinct definition identity (including legacy) exists
at that location, the database raises `vol_surface_definition_ambiguous` rather
than choosing arbitrarily. It never falls back to another date, another session's
close, the close a newer one replaced, another instant of the day or another model.
It also states whether any pinned observation, settlement or discount-curve point,
has a newer revision known at that context (`inputsRevised`); the read never refits.

## Fit jobs

A fit is a background job of kind `vol_surface_fit_v1` on the retained risk-job
queue (`risk.jobs`), next to portfolio risk, under the same lease, attempt,
cancellation and security-generation rules (migrations `0187_vol_surface_jobs.sql`
and `0465_vol_surface_definitions.sql`). There is no separate queue, service or
cache.

- **`POST /api/vol-surfaces/fit`** takes `{requestId, snapshotId, product, model,
  surfaceDefinition, sensitivities}` and returns `{jobId, state}`.
  `surfaceDefinition` (`{id, version}`) is required and must name a published
  definition version visible at the captured context whose product, model and
  solver policy match. `sensitivities` states the
  [option analytics](#option-analytics) selection in full, with `volatilityBump`
  matching the active shock-default revision unconditionally (refused with
  `vol_surface_shock_default_mismatch`, `option_sensitivity_policy` or
  `request_format` when absent, mismatched or unsupported). Admission runs only
  over working data, at the context captured for the working frame; the submit
  operation itself refuses a context not captured from current knowledge with
  `historical_read_only`. It holds a share lock on the catalog's knowledge clock,
  so a later certification waits for the submit to commit rather than superseding
  its context first. Admission pins the frame, the exact product version, the
  business date, the model, the solver policy, the exact published surface
  definition version, the active shock-default revision, the engine version and
  the actor.
- The same request identity returns its first job (D238): `risk.vol_surface_fit_replay`
  and `risk.submit_vol_surface_fit` resolve exact retries before checking current
  active-shock freshness, so an unconfirmed submission retried after a newer shock
  revision still returns its original job, while a conflicting payload returns
  `409 risk_job_conflict` and a fresh submission using a superseded shock refuses
  with `vol_surface_shock_default_stale`. A queued or running job of the same
  person for the same key and pinned frame is returned instead of a second one.
  Native admission rechecks all three required authorities before returning,
  including after an advisory-lock wait. An expired token refuses with
  `risk_job_denied` and records no reuse alias (migration `0188`).
- A risk worker claims the job, rechecks the actor's authority and verifies the
  pinned definition version and shock-default revision through the attempt-fenced
  `risk.read_vol_surface_fit_definition`, reads the pinned inputs, fits, and
  records the revision in the transaction that completes the job. Both the worker
  fenced reader and completion verify the attempt's lease, current actor authority
  and security generation, and completion unconditionally verifies that the
  recorded surface's `volatilityBump` matches the pinned shock default. A lost
  lease or lost authority records nothing. A worker build claims only jobs
  admitted under its own engine version.
- A fit that fails records nothing and finishes the job `failed` with its code.
  Deterministic refusals at completion (`vol_surface_nondeterministic`,
  `vol_surface_input` and others) fail the job rather than being retried.
- The completed job records its measures: series, solved series and elapsed
  milliseconds. No runtime budget is enforced.
- The Risk page's job list reads portfolio risk jobs by their convention, so fit jobs
  do not appear there.

On `master`, there is no scheduled fit: a job is submitted when someone asks,
from the page or through the same operation. Scheduled close-triggered fitting
is pending review in PR #462
([D519](#scheduled-close-triggered-fitting-d519)).

## Reading

**`POST /api/vol-surfaces/read`** takes `{context, product, model, axis, points}`
and optionally `surfaceDefinition: {id, version}`, where `context` is the trading
read context the option operations use (`snapshotId`, convention
`futures_option_premium_v1`, `knowledgeMode` and, for a historical view,
`contextId`). It returns `snapshotId`, `model`, `solverPolicy`, `state` (`fitted`,
`notFitted` or `definitionRequired`), `ambiguous`, `legacy`, `surfaceDefinition`,
`shockDefault`, `definitions` (published definitions for the product with their
active shock defaults at the context), `selectedDefinition`, the `revision`
(`id`, `knownFrom`, `actor`, `inputsRevised`), the caller's newest fit `job` for
the key (`id`, `state`, `errorCode`), `canFit`, `sensitivities` (`offered` when a
published definition with an active shock default is selected) and the `surface`.
The business date is always the context's own; the database refuses any other date
with `vol_surface_context`. When `surfaceDefinition` is omitted and more than one
definition identity exists at the close, `VolSurfaceStore.Read` and `Axes` probe
inside a PostgreSQL `SAVEPOINT` and return `state: "definitionRequired"`,
`ambiguous: true` (`surface: null`, `job: null`) with `definitions` populated;
option chain/strategy callers (`VolSurfaceStore.Surface`) propagate HTTP 422
`vol_surface_definition_ambiguous`. The close and instant are those of the
context's frame. A replaced close stays readable as history and reads its own
surface; the header never offers it, and a fit there is new work, refused with
`close_replaced` (D334).

**`POST /api/vol-surfaces/library`** takes `{context, model, offset}` and,
optionally, `product` and `surfaceDefinition: {id, version}`. It lists, newest
business date first, the latest revision of each product (and definition identity)
at each close (or working snapshot) and instant on or before the context's
business date and known at its cutoff: `revision`, `product`, `productName`,
`closeId`, `businessDate`, `valuationAt`, `knownFrom`, `close` (`session`,
`businessDate`, `inForce`, or null for a working snapshot), `here`, `legacy`,
`surfaceDefinition`, `shockDefault`, and `expiries`, `fittedExpiries` and `series`
counts. `here` marks the surface a read at the context's own close, instant and
pins returns; those rows come first, so a page shows them whatever the library's
size. A surface whose close the reader cannot see is left out. Pages hold 48
surfaces; `hasMore` says whether more follow. It also returns `canFit`. The page
reads it whole for the cards, and per product (filtered by the selected definition
when one is chosen) for the chips.

## Permissions

| Operation | Needs |
| --- | --- |
| Read published surface definitions, shock defaults and product bindings, and **Surface definitions** | `ReadMarketData` (no `ReadTrades`) |
| Read draft surface definitions | `ReadMarketData` plus `WriteMarketDefinitions` or `SealMarketDefinitions` (no `ReadTrades`) |
| Save a surface definition draft | `WriteMarketDefinitions` (no `ReadTrades`) |
| Publish a surface definition (with initial default shock), record dated shock-default revisions and record certified product binding revisions | `SealMarketDefinitions` (no `ReadTrades`, current human write context) |
| Read a stored surface, and **Vol surfaces** | `ReadMarketData` and `ReadTrades` |
| Submit a fit job | `PublishMarketData`, `ReadTrades` and `ReadMarketData`, in the current workspace |
| Run and record a fit (worker, as the job's actor) | the same three, rechecked under live attempt lease before the fit and at completion |
| Read pinned surfaces for a retained `vol_surface_bound_v1` risk job (worker) | live attempt lease plus current `RunScenario`, `ReadMarketData` and `ReadTrades` for the job's actor (via `risk.read_job_vol_surfaces`, zero direct table grants) |

Reading stored surfaces needs `ReadTrades` because revisions ride the trading
visibility protocol. Fitting needs `ReadTrades` because the currency's discount
default is read through a trading read. A historical context is refused with
`historical_read_only`. Agent principals are refused at admission, and agents
have no fit or product-binding write operation; **Vol surfaces** is one the
assistant does not read.

## States and errors

The page states:

- **No option products** at the context, **no product matches** a search, or
  **choose an option product**.
- **Reading the surface…**
- **Multiple surfaces calibrated at** the close (`definitionRequired`), prompting
  the person to choose an explicit published surface definition above.
- **Not calibrated at** the close, with *Calibrate at* that close for a person who
  may fit in the current workspace, and *Open* the newest close the product is
  calibrated at. Others see that calibrating needs Publish market data and Read
  trades; a historical view says to calibrate in the current workspace.
- **Calibrating at** the close, queued or running, checking back every 1.5 seconds
  while the page is shown. A hidden page sends no reads and reads at once when shown
  again. When the job finishes, the product's chips and the cards are read again.
  In a current view, a newly completed job gets one fresh surface read before the
  final result is shown: completion can follow the preceding read's knowledge
  cutoff. This stays within the selected product and context; historical cutoffs
  remain pinned, and a fresh read that still has no surface stays not calibrated.
- **Calibrated at** the close, with its definition version, default shock revision
  and knowledge time, plus **Legacy surface (pre-definition)** where applicable,
  **Active default shock updated** when a newer shock revision exists, or
  **Inputs revised after this fit** with *Recalibrate*. A failed or cancelled last
  job is shown with its code.
- **Each gap expiry** names its reason, and each cell without rich/cheap names its
  series' outcome.
- **A structured error**, for example a product that the context's reference data
  does not list, which is named rather than replaced by another product or by none.

A calibration request whose outcome is unknown keeps its request identity, and
*Retry the calibration request* sends the same request; no fresh calibration is
offered meanwhile.

Request-level codes:

| Code | Meaning |
| --- | --- |
| `vol_model_unknown` | The model is not a supported vol model |
| `vol_surface_definition` | Invalid surface definition code, name, version, model, `transportWingRule` or exercise-style/solver-policy pairing |
| `vol_surface_definition_required` | A fit or selection omitted or malformed the required published surface definition identity |
| `vol_surface_definition_source` | The referenced surface definition version is unknown, unpublished (draft) or not visible at the context |
| `vol_surface_definition_mismatch` | The selected surface definition does not match the product, model or solver policy |
| `vol_surface_definition_ambiguous` | Multiple distinct surface definition identities (including legacy) exist at the close and `surfaceDefinition` was omitted |
| `vol_surface_shock_default` | Invalid volatility shock default basis, precision, positivity, half-step divisibility or revision time |
| `vol_surface_shock_default_required` | Publishing a surface definition or fitting without an active default volatility shock |
| `vol_surface_shock_default_mismatch` | The fit's `sensitivities.volatilityBump` or `volatilityBumpBasis` does not match the definition's active default shock |
| `vol_surface_shock_default_stale` | A fresh fit referenced a superseded shock-default revision or a shock revision expected a stale head |
| `vol_surface_binding_missing` | Opt-in `vol_surface_bound_v1` valuation encountered a listed option product with no active certified surface binding at `(context, valuationAt)` |
| `vol_surface_missing` | A bound option product has no fitted surface revision for its bound definition at the close |
| `vol_surface_solver_policy` | The option valuation numerical policy does not match the bound surface's `solverPolicy` (for example Leisen-Reimer against a CRR surface) |
| `vol_surface_stale` | The bound surface's inputs were revised after fitting, its observation pins or valuation instant drifted, a series is missing/duplicated, or its underlying futures, settlement or discount factor drifted |
| `vol_surface_binding_source` / `vol_surface_binding_stale` / `vol_surface_binding_time` / `vol_surface_binding_request_conflict` | Product binding target is unpublished or cross-product, `expectedRevision` is stale, `effectiveAt` violates monotonicity, or a `requestId` was reused with conflicting content |
| `vol_dynamics` | Unsupported option volatility dynamics model (expected `sticky_strike_v1` or `sticky_moneyness_model_v1`) |
| `vol_dynamics_policy` | Option volatility dynamics supplied outside `vol_surface_bound_v1` or paired with an unsupported risk method (`parametric`, `historical`, `monteCarlo`, `economic`) |
| `vol_dynamics_wing_rule_missing` | `sticky_moneyness_model_v1` encountered a bound surface definition with `transport_wing_rule IS NULL` |
| `vol_dynamics_unfitted` | `sticky_moneyness_model_v1` encountered a held solved anchor on an unfitted/gap expiry (`status != 'fitted'`) — refused even at base PV |
| `vol_dynamics_wing_refused` | Under `transport_wing_rule = 'refuse'`, a futures move placed a held option strike outside the fitted log-moneyness range `[k_min, k_max]` |
| `vol_dynamics_nonpositive` | Under `transport_wing_rule = 'model_continuation_v1'`, smile evaluation or transported volatility `σ_base + σ̂(k′) − σ̂(k)` was non-positive |
| `vol_surface_product` | The product is not an option product of this market, or not readable |
| `vol_surface_context` | The context states no business date or was not captured, the read's date is not the context's, or it names no valuation instant |
| `vol_surface_no_settlements` | The frame has no settlement of any live listed series of the product |
| `option_expired` | Every listed series of the product is at or past its expiry |
| `discount_coverage` | No live listed series' expiry is covered by the discount curve |
| `vol_surface_input` | A malformed request, request identity reuse with other contents, an inconsistent fit input, or a surface that states no sensitivity selection or contradicts its pinned shock default |
| `option_sensitivity_policy` | The fit states no supported sensitivity selection, names a clock at a recorded close, or names none or an unoffered one at a working snapshot |
| `vol_surface_nondeterministic` | A refit at the same valuation instant, definition, shock default and pinned observations produced different content |
| `historical_read_only` | A fit was requested from a historical context, or at a context not captured from current knowledge |
| `discount_curve_missing` | The currency has no discount default |

Per-expiry codes are `option_expired`, `vol_fit_insufficient_strikes` and `vol_fit_nonpositive`.

## Measured runtime

Fitting is dominated by calibration: each series runs the full pinned tree solve.
The first build measured 11.7 s for one product with 30 series in a Debug build,
which missed a 5 s synchronous budget, so fits became jobs. With the example's 70
and 71 series per product, a Debug `--vol-surface-fit` check took 24.7 to 31.2 s per
product across runs. A fit job took 18.3 to 22.6 s end to end in the preview, and
the fit inside the risk worker took 15.9 to 20.9 s across runs. These are local
observations, not a performance qualification; see
[verification](verification.md#volatility-surfaces-d304).

## Scheduled close-triggered fitting (D519)

Pending review in PR #462 on branch `vol-surface-close-sweep` (not yet merged or
deployed), **Jobs → Volatility surface close sweep** enrolls one close
session, a business-day window (`[from, to)`, at most 366 days), an explicit
list of 1–64 published exact-version surface definitions
(`market_data.vol_surface_definition_versions`), explicit D408 sensitivity
settings (`option_sensitivities_layers_v1` plus bump ticks, price steps and
tolerances), page/dispatch limits (`1..8`), and a polling interval (`60..3600`
seconds). Nothing is preselected or defaulted.

- **Unconfigured sessions fit nothing.** Only sessions named by an active
  `vol_surface_close_sweep_v1` enrollment within its business-day window are
  swept.
- **Minimal authority and no agent access.** Requires `RunJobs`,
  `ReadMarketData`, `ReadTrades` and `PublishMarketData` on both the enrolling
  human owner and the executing service principal—never `AmendTrade` or
  `BookTrade`. Both `kind = 'agent'` and delegated contexts are refused at
  choices, enrollment, execution and report reads. Statement-level write guards
  block non-fit `PublishMarketData` writes inside sweep run contexts, and
  `risk.authorized(risk.jobs)` keeps queued child fits bound to live human
  enrollment owner authority and non-cancelled sweep state.
- **Replacement closes refit through `risk.jobs`.** Each waiting close in force
  with `publication_order > swept_order` dispatches standard
  `vol_surface_fit_v1` jobs into `risk.jobs` (executed by the existing
  `openetrm_risk_worker`), using each definition's active dated default shock at
  the close instant (`vol_surface_shock_default_required` is recorded as a
  per-target refusal without blocking sibling targets). Superseding a close
  with a replacement close mints a higher `publication_order` in force and
  triggers fresh refits. See
  [close-triggered volatility surface sweeps](automation.md#close-triggered-volatility-surface-sweeps-d519).

## Remaining work

The approved roadmap for promoting surfaces to priced market objects is recorded
in [D512](decisions.md#d512--volatility-surfaces-as-priced-market-objects),
its [design specification](superpowers/specs/2026-12-01-vol-surface-market-objects-design.md),
the [Increment 1 plan](superpowers/plans/2026-12-01-vol-surface-definitions.md),
the [Increment 2 plan](superpowers/plans/2026-12-02-vol-surface-valuation.md),
the [Increment 4 plan](superpowers/plans/2026-12-03-vol-surface-shocks.md),
the [Phase B close-sweep plan](superpowers/plans/2026-12-03-vol-surface-close-sweep.md)
and the [Increment 3 sticky-moneyness plan](superpowers/plans/2026-12-03-vol-surface-sticky-moneyness.md).
**Increment 1** (governed surface definitions, dated default shocks and D408
default consumption,
[D513](decisions.md#d513--volatility-surface-definitions-and-dated-absolute-default-shocks))
and **Increment 2** (certified per-product surface bindings, opt-in
`vol_surface_bound_v1` valuation with exact `option_implied_volatility_held_v1`
parity, solver-policy parity, staleness refusal and pinned worker replay,
[D514](decisions.md#d514--certified-per-product-volatility-surface-bindings-and-opt-in-surface-backed-option-valuation))
are **merged on `master`** (PR #441 with PR #448 integrated; not yet deployed).
**Increment 4** (parallel `absolute`/`relative` portfolio surface shocks,
`vega` and `relativeVega` reporting, sequential additive/multiplicative
volatility stress layers, `relative` `(0, 0.5)` default shocks, D408 dual
`vega`/`relativeVega` analytics without doubling tree solves, and
volatility-layered `PriceSteps` refresh) is **merged on `master`** (PR #461) under
[D518](decisions.md#d518--parallel-volatility-surface-shocks-relative-defaults-dual-vega-analytics-and-volatility-layered-price-steps)
(not yet deployed). **Phase B scheduled close-triggered fitting** is
**pending review in PR #462** on branch `vol-surface-close-sweep` under
[D519](decisions.md#d519--scheduled-close-triggered-volatility-surface-fitting-sweeps)
(not yet merged or deployed). **Increment 3** (nullable `transport_wing_rule`,
smooth-model `sticky_moneyness_model_v1` dynamics, dynamics-named Greeks and
opt-in fixed-strike versus fixed-moneyness option volatility P&L attribution) is
**implemented locally on branch `vol-surface-sticky-moneyness`** under
[D520](decisions.md#d520--sticky-moneyness-volatility-dynamics-transport-wing-rules-dynamics-named-greeks-and-pl-option-volatility-attribution)
(not yet merged or deployed). Default Risk, close
automation and lifecycle projections continue to use
`option_implied_volatility_held_v1`; Increments 5–8 remain planned work:

- **Broader volatility risk (Increment 5, planned).** Parallel surface
  shocks (`vega` and `relativeVega`) and explicit additive/multiplicative
  volatility stress layers are merged on `master` under D518, and smooth-model
  sticky-moneyness dynamics plus opt-in first-order option volatility P&L
  attribution are implemented locally under D520 for opt-in
  `vol_surface_bound_v1`. Model-parameter and per-slice vegas,
  volatility-history VaR, higher-order vomma / skew-slope attribution and closed-option closing volatility capture remain open.
- **Default adoption of surface-backed valuation (planned, after D519 merges
  and hosted scheduler provisioning).** Switching books and close reports from
  `option_implied_volatility_held_v1` to `vol_surface_bound_v1` by default
  awaits hosted scheduler installation and explicit cutover qualification.
- **Reusing a surface at another close.** Not supported: carrying a smile to another
  day or session needs an explicit sticky-strike or sticky-moneyness policy and
  time decay, and rich/cheap against another day's smile measures the market's move,
  not mispricing.
- **Heavier vol models and off-anchor coordinates (Increments 6–8, planned)**,
  such as SVI with discrete/continuous butterfly and same-underlying calendar
  checks, unlisted strike/expiry interpolation, curve volatility marks and
  explicit structured-transaction bindings, and later SABR, local or
  stochastic volatility.
- **Agent fit access.** Agents cannot submit fits, enroll/read surface close
  sweeps or record product bindings, and the assistant does not read
  **Vol surfaces**.
- **Settlement ingestion.** Option settlements remain synthetic example rows.
