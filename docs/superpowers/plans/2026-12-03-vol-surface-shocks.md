# Volatility Surface Shocks, Portfolio Vega & Relative Defaults (D512 Increment 4) Implementation Plan

> **For agentic workers:** Follow TDD (write failing checks before implementation), keep TypeScript presentation-only, preserve exact rational arithmetic, never silently default financial policy or shock sizes, and commit with `git commit -s`.

**Goal:** Implement Increment 4 of D512 ("Shocks and default shocks"): parallel `absolute` (`vega`) and `relative` (`relativeVega` under `relative_annualized_volatility_parent_multiplicative_v1`) volatility surface shocks in `RiskEngine` and portfolio Risk (interactive and queued worker), `relative` volatility shock defaults `(0, 0.5)` on `market_data.vol_surface_shock_defaults` with D408 single-axis dual-measure (`vega` + `relativeVega`) analytics replacing 64-shift chunking, `RiskEngine.WithLayer` re-resolving declared `PriceSteps` under volatility layers, and workbench UI controls + separate-unit Vega / Relative vega presentation.

**Architecture:** Extend `VolatilityInput` with optional `SurfaceId` so `FuturesOptionInstrument` stays surface-shock-unaware while `ConnectedScenario` applies sequential root-to-leaf exact `SignedRatio` additive and multiplicative shifts (single parallel surface shift or per-input shift). Extend `RiskEngine.CalculateExact` to evaluate optional `ConnectedVolatilityBump` axes alongside curve bumps on the shared base PV, emitting distinct `ScenarioFactorUnit.AnnualizedVolatility` (`vega`) and `ScenarioFactorUnit.RelativeVolatility` (`relativeVega`) results. Refresh `DeclaredPriceSteps` in `FuturesOptionInstrument.ResolvePriceSteps`, `RiskEngine.WithLayer`, and `PortfolioRiskPreview.RequireTwoPriceSteps` whenever volatility layers are applied. Add migration `0470_vol_surface_shocks.sql` enabling `relative` defaults in `market_data.vol_surface_shock_defaults` and retaining `volatilityBumps` / `volatilityStress` on portfolio `risk.jobs`.

**Tech Stack:** C# / .NET 10 (`OpenEtrm.MarketData`, `OpenEtrm.Api`), stock PostgreSQL 19 (`db/migrations/0470_vol_surface_shocks.sql`), TypeScript (`web/`), Python verification harnesses (`tools/`), headless Chromium (`tests/browser/`).

**Status:** **Implemented and verified on branch `vol-surface-portfolio-vega`** (from `master` `87be01d`, after PR #441 merged `D513`/`D514` and migrations `0465`/`0466`). Migration `0470_vol_surface_shocks.sql` and decision `D517`.

**Spec:** [Volatility surfaces as priced market objects](../specs/2026-12-01-vol-surface-market-objects-design.md#increment-4-shocks-and-default-shocks) (D512)

---

## Core Invariants

1. **Non-commuting exact layered shifts:** `annualized_volatility_parent_additive_v1` (`σ + h`) and `relative_annualized_volatility_parent_multiplicative_v1` (`σ · (1 + h)`) fold sequentially root → leaf in exact `SignedRatio` and round once half-even to 30 decimal places at `LatticeDecimal`.
2. **Separate measures and distinct units:** `vega` (per 1 vol point = `0.01`, `ScenarioFactorUnit.AnnualizedVolatility`) and `relativeVega` (per 1% of vol = `0.01`, `ScenarioFactorUnit.RelativeVolatility`) are never labelled `delta` and never combined or summed.
3. **D408 single-axis dual measures without doubling tree prices:** Both `absolute` (`0 < h < 1`) and `relative` (`0 < h < 0.5`, half-divisible) defaults are admitted. One parallel surface axis samples `σ ± h/2, h, 2h` (or `σ(1 ± h/2, h, 2h)`) with zero 64-shift chunking and derives both `vega` and `relativeVega` in exact rational arithmetic rounded once to 18 places.
4. **Price steps refresh under volatility layers:** `FuturesOptionInstrument.ResolvePriceSteps` reads active scenario volatility via `PricingInputs.Volatility`; `RiskEngine.WithLayer` and `PortfolioRiskPreview.RequireTwoPriceSteps` re-resolve `DeclaredPriceSteps` whenever volatility layers are applied.
5. **Explicit shocks, no silent defaults:** Risk catalog offers each bound surface's active default shock size/basis under `vol_surface_bound_v1`; explicit stress scenarios state their own shifts and never read the default. Surface volatility shocks are refused under `option_implied_volatility_held_v1`.
6. **Backward compatibility:** Existing pre-0470 stored surface JSON rows deserialize cleanly (`VolatilityBumpBasis` and `RelativeVega` are optional `init` properties); existing curve-only risk requests and D238 hashes stay byte-identical.

---

## Tasks

### Task 1: Pure Domain Contracts & Engine (`OpenEtrm.MarketData`)
- [x] Write failing checks in `tests/OpenEtrm.MarketData.Checks/VolSurfaceShockChecks.cs` (`--vol-surface-shocks`) and update `VolSurfaceDefinitionChecks.cs`.
- [x] Extend `VolSurfaceShockDefault` (`VolSurfaceDefinitions.cs`) for `relative` in `(0, 0.5)` half-divisible.
- [x] Extend `VolatilityInput`, `VolatilityShift` (`ParentMultiplicative`, `ParallelSurface`), `ConnectedScenario.ApplyVolatility`, `PreparedValuationEnvironment`, `ConnectedValuation`, `PreparedLifecycleProjection`, `PricingInputs.Volatility`, and `BookValuation.PV` cache check.
- [x] Refresh `PriceSteps` in `FuturesOptionInstrument.ResolvePriceSteps` and `RiskEngine.WithLayer` / `PreparedConnectedPortfolioRisk`.
- [x] Add `ScenarioFactorUnit.RelativeVolatility`, `ParallelVolatilitySensitivityInput`, `ConnectedVolatilityBump`, `ExactVolatilityRiskValues`, and `RiskEngine.CalculateExact` volatility-bump evaluation.
- [x] Update `FuturesOptionSensitivities` to use `ParallelVolatilitySensitivityInput` (no 64-shift chunking) and compute both `Vega` and `RelativeVega` from one sampled axis.
- [x] Build & pass all `OpenEtrm.MarketData.Checks` suites.

### Task 2: Native PostgreSQL 19 Migration (`0470_vol_surface_shocks.sql`)
- [x] Write failing native PostgreSQL 19 suite `tools/check_vol_surface_shocks.py` (registered in `tools/check_all.py` and `tests/test_check_all.py`).
- [x] Implement `db/migrations/0470_vol_surface_shocks.sql` with exact SHA-256 function guards:
  - Admit `'relative'` (`0 < amount < 0.5`, half-divisible) in `market_data.vol_surface_shock_defaults` and `market_data.vol_surface_shock_stated`.
  - Enforce `basis` parity in `risk.submit_vol_surface_fit`, `risk.read_vol_surface_fit_definition`, and `trading.record_vol_surface_revision`.
  - Admit `volatilityBumps`, `volatilityStress`, and relative joint volatility shifts in `risk.axis_commands_pre_economic_lifecycle` and `risk.retain_axes` (including volatility-only runs with empty curve `bumps`/`scenarioAxes`), and count volatility bumps in `risk.summary_inline_report`.
- [x] Pass `check_vol_surface_shocks.py`, `check_vol_surface_definitions.py`, `check_vol_surface_bindings.py`, `check_reference_schema.py`, and `unittest`.

### Task 3: API, Worker & Live End-to-End Verification (`OpenEtrm.Api`)
- [x] Extend `VolSurfaceShockDefaultStore`, `VolSurfaceDefinitionStore`, `OptionSurfaceAnalytics`, `VolSurfaceStore`, `OptionStrategyRead`, `OptionPositionAnalytics` for `relative` defaults and `relativeVega`.
- [x] Extend `PortfolioRiskPreview`, `PortfolioRiskPreview.PriceSteps`, `PortfolioValuation`, `PortfolioJointRisk`, `RiskJobs`, `RiskWorker` for `volSurfaceTargets`, `VolatilityBumps` (`vega` / `relativeVega`), `VolatilityStress` (`PriceSteps` refresh), and worker replay.
- [x] Add `tests/OpenEtrm.Api.Checks/VolSurfaceShockApiChecks.cs` (`--vol-surface-shocks`) and update existing API checks.
- [x] Add live HTTP + `--risk-worker once` checks in `tools/check_vol_surface_valuation_api.py` (relative default fit, portfolio `vega` & `relativeVega`, both together, volatility stress refreshing two-price-step check, parent-stress joint validation, worker replay).

### Task 4: Frontend Workbench (`web/`)
- [x] Support `absolute` & `relative` shock default basis in `vol-surface-definitions-model.ts` and `vol-surface-definitions.ts`.
- [x] Fix `vol-surface-view.ts` basis display and show `relativeVega` in surface/option analytics views.
- [x] Wire volatility surface shock & stress selection and separate `Vega` / `Relative vega` result tables & charts in `risk-scenarios.ts`, `risk-report.ts`, `risk-results.ts`, `risk-results-view.ts`, `risk-view.ts`, `risk-lens.ts`, and `index.html`.
- [x] Update & run `npm run build`, `npm test`, headless Chrome component tests, and live Chrome `tests/browser/options.mjs` and `tests/browser/vol-surfaces.mjs`.

### Task 5: Docs, Reconcile D513/D514 Merged Status, Adversarial Review & PR
- [x] Reconcile D513/D514 merged-on-master status and document D517 across `README.md`, `docs/decisions.md`, `docs/vol-surfaces.md`, `docs/futures-options.md`, `docs/risk-engine.md`, `docs/trading-pnl.md`, `docs/valuation-context-layers.md`, `docs/frontend-wiring.md`, `docs/architecture.md`, `docs/plan.md`, `docs/verification.md`.
- [x] Obtain independent adversarial review via subagent and resolve every finding (H1–H3, M4–M7, L8–L10).
- [x] Run final verification, inspect complete staged diff, commit (`git commit -s`), push, and open PR.
