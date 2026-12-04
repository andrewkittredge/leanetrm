# D512 Increment 3: Sticky-Moneyness Volatility Dynamics Implementation Plan

**Status:** Implemented locally on branch `vol-surface-sticky-moneyness` (not yet merged or deployed; stacked on pending PR #462 `0472_vol_surface_close_sweeps.sql` and merged `master` `993b968`).
**Decision:** [D522](../../decisions.md#d522--sticky-moneyness-volatility-dynamics-transport-wing-rules-dynamics-named-greeks-and-pl-option-volatility-attribution).
**Design spec:** [2026-12-01-vol-surface-market-objects-design.md](../specs/2026-12-01-vol-surface-market-objects-design.md) (§ Increment 3: sticky moneyness).

## Goal

Implement explicit `sticky_moneyness_model_v1` volatility dynamics on surface-backed option valuation (`vol_surface_bound_v1`), preserving Principle 1 (`FuturesOptionInstrument` stays completely unaware of smile transport and reads only `PricingInputs.Volatility`):

1. **Surface definition setting (`transport_wing_rule`):**
   - Add nullable `transport_wing_rule text CHECK (transport_wing_rule IN ('model_continuation_v1', 'refuse'))` on `market_data.vol_surface_definition_versions` (migration `0473_vol_surface_sticky_moneyness.sql`).
   - Zero synthetic backfill on pre-0473 rows; `sticky_moneyness_model_v1` explicitly refuses `NULL` (`vol_dynamics_wing_rule_missing`).
   - Preserve exact pre-0473 D238 command digests in `security.save_vol_surface_definition` by omitting `transportWingRule` from the canonical digest when omitted/null.
   - Echo `transportWingRule` on definition reads, bound-surface reads, fit-definition reads, and worker-fenced `risk.read_job_vol_surfaces`.
2. **Smooth smile transport in `ConnectedScenario` / `ConnectedMarket`:**
   - When `volatilityDynamics == "sticky_moneyness_model_v1"` and underlying futures moves from $F_0$ to $F'$ ($k = \ln(K/F_0)$, $k' = \ln(K/F')$):
     $$\sigma_{\text{transport}} = \sigma_{\text{base}} + \hat{\sigma}(k') - \hat{\sigma}(k)$$
     Combined with additive (`+ h`) or parent-multiplicative (`· (1 + h)`) volatility shifts in exact `SignedRatio`, rounded once half-even to 30 places at the `LatticeDecimal` boundary:
     $$\sigma' = (\sigma_{\text{base}} + \hat{\sigma}(k') - \hat{\sigma}(k)) \cdot (1 + h)$$
   - At base ($F' = F_0$), $k' = k$ so $\Delta\hat{\sigma} = 0$ and base PV equals sticky strike bit-for-bit on fitted expiries.
   - **Refusals (zero silent fallback):**
     - `vol_dynamics`: unsupported volatility dynamics value.
     - `vol_dynamics_policy`: `volatilityDynamics` supplied outside `vol_surface_bound_v1` or paired with unsupported risk methods (`parametric`, `historical`, `monteCarlo`, `economic`), or `sticky_moneyness_model_v1` invoked on a non-surface-backed volatility input.
     - `vol_dynamics_wing_rule_missing`: bound surface definition has `transport_wing_rule IS NULL`.
     - `vol_dynamics_unfitted`: solved anchor lies on a gap expiry (`status != "fitted"`, missing parameters or fitted strike bounds) — refused even at base PV; never falls back to sticky strike.
     - `vol_dynamics_wing_refused`: under `wingRule == "refuse"`, either $k$ or $k'$ lies outside $[k_{\min}, k_{\max}]$ when $F' \neq F_0$.
     - `vol_dynamics_nonpositive`: under `model_continuation_v1`, $\hat{\sigma}(k) \le 0$, $\hat{\sigma}(k') \le 0$, or $\sigma_{\text{base}} + \hat{\sigma}(k') - \hat{\sigma}(k) \le 0$.
   - **`Scenario.Id` continuity:** omit `volatilityDynamics` from the SHA-256 base hash when `null` or `"sticky_strike_v1"`; include it when `"sticky_moneyness_model_v1"`.
   - **Curve-stress `PriceSteps` refresh:** `RiskEngine.WithLayer` re-resolves `DeclaredPriceSteps` on curve shifts when `sticky_moneyness_model_v1` is active; `PortfolioRiskPreview.PriceSteps.cs` applies curve `stress` layers before reading `DeclaredPriceSteps` (preserving single `DeclaredPriceStep.AtPrice` scaling without double-scaling).
3. **Dynamics-named Delta & Gamma:**
   - Sensitivity and joint-derivative reports emit explicit `volatilityDynamics`, `deltaMeasure` (`sticky_strike_delta` | `sticky_moneyness_delta`), `gammaMeasure` (`sticky_strike_gamma` | `sticky_moneyness_gamma`), and `mixedGammaMeasure` (`sticky_strike_mixed_gamma` | `sticky_moneyness_mixed_gamma`) wherever `vol_surface_bound_v1` is active, never conflating sticky-strike and sticky-moneyness Greeks under plain "delta"/"gamma".
4. **P&L Explain fixed-strike vs fixed-moneyness option volatility attribution:**
   - Explicit opt-in `volatilityDynamics` (`sticky_strike_v1` | `sticky_moneyness_model_v1`) on `TradingPnlRequest` under `vol_surface_bound_v1` (legacy `null` requests remain 100% unchanged).
   - Opening finite differences measure dynamics-qualified price delta/gamma/mixed-gamma plus per-series vega sized by the opening surface definition's active default shock (supporting both `absolute` and `relative` defaults in exact `SignedRatio`).
   - Volatility movement per continuing solved option series:
     - `sticky_strike_v1`: $\Delta\sigma = \sigma_{\text{close}} - \sigma_{\text{open}}$ (fixed strike).
     - `sticky_moneyness_model_v1`: $\Delta\sigma = \sigma_{\text{close}} - (\sigma_{\text{open}} + \hat{\sigma}_{\text{open}}(k_{\text{close}}) - \hat{\sigma}_{\text{open}}(k_{\text{open}}))$ (fixed moneyness, net of smile slide already counted by sticky-moneyness delta, enforcing opening wing rule & unfitted checks).
   - Pure smile-slide move produces ~0 fixed-moneyness vega P&L and avoids double-counting skew P&L.
   - `PnlEndpointReceipt` retains bound surface pins and `TradingPnlReport.Reauthorize` verifies surface visibility/authority on save/read.
5. **Workbench UI, Adversarial Review & Documentation:**
   - Surface definitions editor: explicit **Transport wing rule** selector (blank by default, zero silent default) and grid column.
   - Risk view: explicit **Option volatility dynamics** selector shown only when `vol_surface_bound_v1` is active (cleared/hidden on switch to held IV), `vol_dynamics_*` refusal handling, dynamics-named Delta/Gamma headings/charts/tables.
   - Trading P&L view: dynamics-named bridge/contribution/factor labels and optional volatility-factors table when present.
   - Independent adversarial review across SQL, C# pricing/scenarios/P&L, API/worker, and TS UI.
   - Owning documentation updated (`D522`) with zero broken Markdown anchors.

## TDD Task Breakdown

### Task 1: Domain Engine (`OpenEtrm.MarketData` + `OpenEtrm.MarketData.Checks`)
1. Write failing checks in `tests/OpenEtrm.MarketData.Checks/VolSurfaceStickyMoneynessChecks.cs` (`--vol-surface-sticky-moneyness`, wired in `Program.cs`, `tools/check_all.py`, `tests/test_check_all.py`).
2. Implement:
   - `VolSurfaceDefinitions.cs`: `VolTransportWingRules`, `VolSurfaceDynamics`, optional `TransportWingRule` on `VolSurfaceDefinitionDraft` & `BoundVolSurface`.
   - `VolSurfaceTransport.cs` (new small cohesive file in `Options/`): `SurfaceSliceTransport`, `SmileSlide`, `TransportVolatility`, `VolatilityMovement`.
   - `ImpliedVolatility.cs` & `FuturesOptions.cs`: carry `SurfaceSliceTransport` on `SurfaceAnchorVolatility` → `VolatilityInput.Transport` (`[JsonIgnore]`), populate from `PrepareFromSurface` (verifying fitted bounds from `FitPoint` series and `Grid` consistency).
   - `VolatilityInput.cs`: add `[JsonIgnore] public SurfaceSliceTransport? Transport { get; init; }`.
   - `ConnectedScenarios.cs` & `ConnectedValuation.cs`: `VolatilityDynamics` on `ConnectedScenario.Base` / `WithLayer`, `Scenario.Id` compatibility, exact `ApplyVolatility(input, price)` with smile transport + shift folding, `ConnectedMarket.Compatible` check.
   - `ConnectedPortfolioRisk.cs`: `WithLayer` curve-stress `ResolvePriceSteps` refresh under `sticky_moneyness_model_v1`, `VolatilityDynamics` on `ConnectedScenarioReceipt` and `ConnectedBookRiskRun`.
   - `SensitivityInputs.cs` & `TradingPnlAttribution.cs`: `RelativeVolatilitySensitivityInput`, `PnlVolatilityMovement`, `RiskEngine.CentralVega`, option volatility attribution in `TradingPnlAttribution.Explain`, dynamics-qualified `Measure` on `PnlGreekContribution`.

### Task 2: Database Migration (`0473_vol_surface_sticky_moneyness.sql`) & PG19 Check Suite
1. Compute exact pre-0473 function SHA-256 digests on PG19.
2. Author `db/migrations/0473_vol_surface_sticky_moneyness.sql` with exact guards, nullable `transport_wing_rule`, zero backfill, D238 canonical compatibility, admission validation of `request->'volatilityDynamics'`, and summary echo.
3. Write & run `tools/check_vol_surface_sticky_moneyness.py` (registered in `tools/check_all.py` & `tests/test_check_all.py`), plus full regression across `check_reference_schema.py`, `check_vol_surface_definitions.py`, `check_vol_surface_bindings.py`, `check_vol_surface_shocks.py`, and `check_vol_surface_close_sweeps.py`.

### Task 3: API, Worker & P&L Report (`OpenEtrm.Api` + `OpenEtrm.Api.Checks`)
1. Wire `TransportWingRule` in `VolSurfaceDefinitionStore.cs`, `VolSurfaceBindingStore.cs`, `VolSurfaceStore.cs`, and preview seed (`tools/run_preview.py`).
2. Wire `VolatilityDynamics` in `CustomCurves.Connected.cs`, `PortfolioValuation.cs`, `PortfolioRiskPreview.cs`, `PortfolioRiskPreview.PriceSteps.cs`, `PortfolioRiskPreview.Joint.cs`, `PortfolioJointRisk.cs`, `PortfolioJointCalculation.cs`, `RiskJobs.cs`, `RiskWorker.cs`, `Program.cs`.
3. Wire fixed-strike / fixed-moneyness option volatility attribution and surface reauthorization in `TradingPnlReport.cs` & `PnlReportArtifacts.cs`.
4. Add unit checks (`tests/OpenEtrm.Api.Checks/VolSurfaceStickyMoneynessApiChecks.cs`, `--vol-surface-sticky-moneyness`) and live HTTP + `--risk-worker once` integration checks (`tools/check_vol_surface_sticky_moneyness_api.py`).

### Task 4: Workbench UI (`web/`)
1. `vol-surface-definitions-model.ts` & `vol-surface-definitions.ts`: **Transport wing rule** selector (explicit blank default) and grid column.
2. `index.html`, `risk-view.ts`, `risk-scenarios.ts`, `risk-presets.ts`: **Option volatility dynamics** selector under `surface-bound-v1`, `vol_dynamics_*` refusal codes.
3. `risk-report.ts`, `risk-results.ts`, `risk-results-view.ts`, `joint-risk.ts`, `joint-risk-results-view.ts`, `risk-lens.ts`, `pnl-model.ts`, `pnl-report.ts`: dynamics-qualified Delta/Gamma/Vega labels & volatility-factors display.
4. Unit tests + serial headless Chrome browser tests (`npm run build --prefix web`, `npm test --prefix web`, Chrome suites).

### Task 5: Independent Adversarial Review, Docs (`D522`), Final Verification & PR
1. Run independent `research` subagent adversarial review; fix and regression-test every finding.
2. Update all owning documentation (`README.md`, `docs/decisions.md` (`D522`), `docs/vol-surfaces.md`, `docs/futures-options.md`, `docs/risk-engine.md`, `docs/valuation-context-layers.md`, `docs/trading-pnl.md`, `docs/frontend-wiring.md`, `docs/architecture.md`, `docs/plan.md`, `docs/verification.md`, spec & plan) and check 0 broken anchors.
3. Verify public-repo hygiene, commit with `git commit -s`, push, and open Increment 3 PR.
