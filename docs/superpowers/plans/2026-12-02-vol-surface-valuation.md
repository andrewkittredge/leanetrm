# Volatility Surface Valuation (D512 Increment 2) Implementation Plan

> **For agentic workers:** Follow TDD (write failing behavior checks first, implement the smallest correct change, refactor with checks green), keep TypeScript presentation-only, keep `FuturesOptionInstrument` surface-unaware (`PricingInputs.Volatility` boundary), never invent synthetic defaults or bindings in migrations, and keep commits local and signed off (`git commit -s`) until publication is approved.

**Goal:** Implement Increment 2 of D512 ("Valuation reads the surface"): governed revisioned per-product surface bindings in `market_data`, explicit opt-in surface-backed option valuation policy (`vol_surface_bound_v1`), exact revision pinning on retained risk jobs with an attempt-fenced worker reader, strict solver-policy parity and freshness enforcement, lifecycle refusal, and bit-for-bit PV and sticky-strike Greeks parity with `option_implied_volatility_held_v1`.

**Architecture:** Certified per-product bindings live in `market_data.vol_surface_bindings` (read under `ReadMarketData`, written under `SealMarketDefinitions`, zero `ReadTrades`), referencing exact published `market_data.vol_surface_definition_versions` of the same option product on `trading.publications` / `trading.knowledge_receipts` (no extra `xid8` column). Opting into `vol_surface_bound_v1` resolves each held option product's active binding at `(context, valuationAt)`, loads its stored surface revision, enforces solver parity (`vol_surface_solver_policy`) and input freshness (`vol_surface_stale`), and constructs `FuturesOptionMarketBinding` from `SurfaceAnchorVolatility` (0 calibration tree prices) or `IntrinsicFallback` without modifying `FuturesOptionInstrument`'s valuation boundary. Retained `risk.jobs` pin exact `(binding_id, definition_id, definition_version, surface_revision_id)` rows in `risk.job_vol_surfaces` via an `AFTER INSERT` trigger, and `openetrm_risk_worker` reads only those exact revisions through `risk.read_job_vol_surfaces(job_id, token)`.

**Tech Stack:** C# / .NET 10 (`OpenEtrm.MarketData`, `OpenEtrm.Api`), stock PostgreSQL 19 (`db/migrations/0466_vol_surface_bindings.sql`), TypeScript (`web/`), Python verification harnesses (`tools/`), headless Chromium (`tests/browser/`).

**Status:** **Implemented, verified, and merged on `master` (PR #441 with PR #448 integrated, 2026-12-02)** as migration `0466_vol_surface_bindings.sql` and decision [D514](../../decisions.md#d514--certified-per-product-volatility-surface-bindings-and-opt-in-surface-backed-option-valuation); not yet deployed.

**Spec:** [Volatility surfaces as priced market objects](../specs/2026-12-01-vol-surface-market-objects-design.md#increment-2-valuation-reads-the-surface) (D512)

---

## Non-Negotiable Constraints

1. **No automatic switch & zero fabricated bindings:** `option_implied_volatility_held_v1` remains the default pricing policy. `vol_surface_bound_v1` is explicit opt-in. Migration `0466_vol_surface_bindings.sql` creates zero synthetic bindings.
2. **Surface-unaware instrument boundary:** `FuturesOptionInstrument` consumes only `OptionCalibration.AnchorVolatility` / `PricingInputs.Volatility` and `IntrinsicFallback`; it never inspects surfaces, definitions, or shocks.
3. **Exact error codes:**
   - Missing active product binding: `vol_surface_binding_missing`
   - Missing fitted surface at the close: `vol_surface_missing`
   - Solver policy mismatch (e.g. Leisen-Reimer vs CRR surface): `vol_surface_solver_policy`
   - Revised inputs, pin drift, or futures/settlement/discount drift: `vol_surface_stale`
   - Lifecycle / physical / cash-funding / pilot-close refusal under `vol_surface_bound_v1`: `option_policy`
4. **Bit-for-bit parity gate:** Base PV and every sticky-strike shocked value (delta, gamma, up/down P&L) on listed American and European option books under `vol_surface_bound_v1` equal `option_implied_volatility_held_v1` bit-for-bit, with `CalibrationTreePrices == 0`.
5. **Governance & worker fencing:** Product bindings require `ReadMarketData` / `SealMarketDefinitions` without `ReadTrades`. `openetrm_risk_worker` receives zero direct SELECT grants on `vol_surface_bindings` or `vol_surface_revisions`, reading only the job's pinned rows through `risk.read_job_vol_surfaces(job_id, token)` under active lease and current actor authority (never latest).
6. **Upgrade continuity:** Add zero new `xid8` columns (reuse `trading.publications` / `trading.knowledge_receipts`) so `security.prepare_postgresql_upgrade` stays green.

---

## Task 1: Domain Contracts & Parity Gate (`OpenEtrm.MarketData`)

**Files:**
- Modify `src/OpenEtrm.MarketData/Options/VolSurface.cs`
- Modify `src/OpenEtrm.MarketData/Options/VolSurfaceDefinitions.cs`
- Modify `src/OpenEtrm.MarketData/Options/ImpliedVolatility.cs`
- Modify `src/OpenEtrm.MarketData/Trading/FuturesOptions.cs`
- Modify `src/OpenEtrm.MarketData/Trading/FuturesOptionPhysicalValueBinding.cs`
- Modify `src/OpenEtrm.MarketData/Trading/FuturesOptionCashValueBinding.cs`
- Create `tests/OpenEtrm.MarketData.Checks/VolSurfaceValuationChecks.cs`
- Modify `tests/OpenEtrm.MarketData.Checks/Program.cs`, `FuturesOptionChecks.cs`, `EuropeanFuturesOptionChecks.cs`

**Steps:**
- [x] Write failing checks in `tests/OpenEtrm.MarketData.Checks/VolSurfaceValuationChecks.cs` (`--vol-surface-valuation`):
  - American CRR and European Black-76 listed option books: base PV and sticky-strike bumped PV/delta/gamma under `PrepareFromSurface` equal `Prepare` (`option_implied_volatility_held_v1`) bit-for-bit.
  - Anchor receipt names `ScenarioPolicy = "vol_surface_bound_v1"`, `Surface = VolSurfaceAnchorRef(bindingId, definitionId, definitionVersion, surfaceRevisionId)`, `Volatility`, and `Iterations = null`, `UpperBound = null`, `Residual = null`.
  - Gap expiry (`vol_fit_insufficient_strikes`) anchors still price from their stored solved volatilities under sticky strike.
  - `"at_intrinsic"` series honors `fallbackDeclared` (matches `IntrinsicFallback` bit-for-bit) and refuses `option_calibration_fallback_undeclared` when undeclared.
  - Solver mismatch (Leisen-Reimer valuation vs CRR surface, or CRR vs Black-76) refuses with `vol_surface_solver_policy`.
  - Staleness refuses with `vol_surface_stale` when `InputsRevised == true`, when `ValuationAt` differs, when underlying/settlement/discount observation lineage is missing from `InputObservationIds`, when duplicate series entries appear, or when futures/settlement/discount (`SurfaceExpiry.DiscountToExpiry`) differs from the stored surface.
  - `FuturesOptionPhysicalValueBinding` and `FuturesOptionCashValueBinding` refuse surface-backed bindings (`option_policy`).
- [x] Implement domain changes (`VolSurfaceAnchorRef`, `BoundVolSurface`, `SurfaceExpiry.DiscountToExpiry`, `SurfaceAnchorVolatility`, `OptionCalibration.AnchorVolatility`, `FuturesOptionPricing.PrepareFromSurface`, physical/cash binding refusal).
- [x] Build and run `--vol-surface-valuation`, `--futures-options`, `--european-options`, `--vol-surface-definitions`, `--vol-surface`, `--physical-option-binding`, `--cash-option-binding`; commit with `git commit -s`.

---

## Task 2: Native Schema, RLS, Product Bindings & Worker Pinning (`db/migrations`)

**Files:**
- Create `db/migrations/0466_vol_surface_bindings.sql`
- Create `tools/check_vol_surface_bindings.py`
- Modify `tools/check_all.py` and `tests/test_check_all.py`

**Steps:**
- [x] Write failing disposable PostgreSQL 19 check `tools/check_vol_surface_bindings.py`:
  - Migration `0466` fabricates zero synthetic bindings and adds zero `xid8` columns.
  - `ReadMarketData` reads bindings & paged history without `ReadTrades`; `SealMarketDefinitions` records revisions without `ReadTrades`; `WriteMarketDefinitions`, agents, `openetrm_risk_worker`, `NULL` writing flag, historical read-only contexts, and expired `granted_to` deadlines at deferred `COMMIT` are denied (`42501`).
  - Cross-product binding and draft-definition binding are rejected structurally.
  - D238 exact replay (including canonicalized UUID casing) returns identical outcome; conflicting payload raises `vol_surface_binding_request_conflict`; identical current head target is a no-op (`changed: false`); stale `expectedRevision` for a different target raises `vol_surface_binding_stale`.
  - D375 dated revisions: null `effective_at` allowed while predecessors are null, monotonic non-decreasing once dated, earlier business instant / knowledge cutoff returns earlier binding.
  - `security.read_bound_vol_surface` validates close/pin visibility (`vol_surface_location_visible`), returns null when unfitted, returns `inputsRevised = false, pinsMatch = true` on fresh fit, and detects both `inputsRevised = true` and pin drift (`pinsMatch = false`) when observations are revised.
  - Retained `risk.jobs` under `vol_surface_bound_v1`: `risk.retain_vol_surfaces` pins exact rows in `risk.job_vol_surfaces`, enforces SQL solver-policy parity and `effective_on` match, refuses lifecycle/economic/physical/cash-funding policies, refuses unpinned/stale/mismatched surfaces, refuses `volSurfaceBindings` on `option_implied_volatility_held_v1` jobs; `automation.guard_pilot_close_vol_surface` refuses `vol_surface_bound_v1` on `automation.pilot_close_profiles`.
  - `openetrm_risk_worker` has zero direct SELECT grants on `market_data.vol_surface_bindings`, `vol_surface_binding_commands`, `risk.job_vol_surfaces` or `trading.vol_surface_revisions`; `risk.read_job_vol_surfaces(job_id, token)` returns ONLY the exact pinned revision (never a newer binding or refit), enforces active lease, rejects expired/wrong lease, rejects revoked actor authority (`risk_job_authority_changed`), and computes `inputsRevised` at `job.input_known_at` via `security.coordinates_from_inputs` and `MATERIALIZED` candidate CTEs.
- [x] Implement `db/migrations/0466_vol_surface_bindings.sql`.
- [x] Run `tools/check_vol_surface_bindings.py`, `tools/check_reference_schema.py --market --security`, `tools/check_vol_surface_definitions.py`, and `python3 -m unittest discover -s tests`; commit with `git commit -s`.

---

## Task 3: API Stores, Opt-In Surface-Backed Valuation & RiskWorker Integration (`OpenEtrm.Api`)

**Files:**
- Create `src/OpenEtrm.Api/VolSurfaceBindingStore.cs`
- Modify `src/OpenEtrm.Api/Program.cs`, `FuturesOptionPortfolio.cs`, `PortfolioValuation.cs`, `PortfolioRiskPreview.cs`, `PortfolioRiskPreview.Economic.cs`, `RiskPricingPolicies.cs`, `RiskJobs.cs`, `RiskWorker.cs`, `VolSurfaceFit.cs`, `VolSurfaceStore.cs`, `LifecyclePortfolioProjection.Prepare.cs`, `CloseBookRiskJobs.cs`, `PilotCloseJobs.cs`, `PilotCloseProcessor.cs`
- Create `tests/OpenEtrm.Api.Checks/VolSurfaceBindingApiChecks.cs`, `tools/check_vol_surface_valuation_api.py`
- Modify `tests/OpenEtrm.Api.Checks/Program.cs`, `RiskPricingPolicyChecks.cs`, `GasParkLoanNativeChecks.cs`, `tools/check_inventory_access_http.py`, `tools/seed_vol_surface_definitions.py`, `tools/run_preview.py`

**Steps:**
- [x] Write failing API checks in `tests/OpenEtrm.Api.Checks/VolSurfaceBindingApiChecks.cs` (`--vol-surface-bindings`) covering policy validation, lifecycle/physical/cash/close-automation refusal, binding command normalization, `RiskPricingPolicies` choices/resolve, and `CalibrationTreePrices` (0 for surface anchors).
- [x] Implement API stores, opt-in valuation wiring, supplemental option market pinning, `DiscountToExpiry` emission, and worker integration.
- [x] Write and run live end-to-end PostgreSQL 19 HTTP + `--risk-worker once` parity & refusal check (`tools/check_vol_surface_valuation_api.py`): 13/13 passed including bit-for-bit interactive and queued worker parity (`CalibrationTreePrices == 0`), pinned R1 replay after switching binding to R2, solver-policy refusal, staleness refusal, and economic lifecycle refusal.
- [x] Commit with `git commit -s`.

---

## Task 4: Presentation (`web/`)

**Files:**
- Modify `web/src/vol-surface-definitions-model.ts`, `web/src/vol-surface-definitions.ts`, `web/src/risk-results.ts`, `web/src/app.css`
- Modify `web/tests/vol-surface-definitions.test.mjs`, `web/tests/risk-results.test.mjs`, `tests/browser/vol-surfaces.mjs`

**Steps:**
- [x] Add unit and isolated headless Chromium DOM tests in `web/tests/vol-surface-definitions.test.mjs` and `web/tests/risk-results.test.mjs` covering shared filterable `Product bindings` and history `DataGrid`s, blank target refusal, `No close selected` state, 10-page product truncation notice, stale-load/form-reset guards, and Risk bound surface provenance label.
- [x] Extend `tests/browser/vol-surfaces.mjs` and run live Chrome end-to-end against Release PostgreSQL 19 + HTTP API + live `--risk-worker serve`: 76/76 checks passed including `approver` product binding authoring without `ReadTrades`, history grid, and 375 px responsive fit (zero horizontal scroll).
- [x] Commit with `git commit -s`.

---

## Task 5: Independent Adversarial Review, Full Verification & Documentation

**Steps:**
- [x] Invoke independent adversarial review (`research` subagent) across all Increment 2 diffs (13 findings: 1 Critical, 4 High, 4 Medium, 4 Low).
- [x] Fix every finding (`C1`, `H1`–`H4`, `M1`–`M4`, `L1`–`L4`) with regression checks.
- [x] Run complete post-fix verification suite across Release .NET builds & checks, web build & unit/Chrome DOM tests, PostgreSQL 19 SQL binding/definition/schema suites, live Release HTTP + `--risk-worker once` valuation parity suite, and live Chrome `tests/browser/vol-surfaces.mjs`.
- [x] Reconcile documentation (`README.md`, `docs/decisions.md` D512/D514, `docs/vol-surfaces.md`, `docs/futures-options.md`, `docs/risk-engine.md`, `docs/trading-pnl.md`, `docs/valuation-context-layers.md`, `docs/frontend-wiring.md`, `docs/architecture.md`, `docs/plan.md`, `docs/verification.md`, spec status) with strictly technical scope and accurate pending PR #441 / local branch status.
- [x] Inspect full diff and commit locally with `git commit -s`. **Do NOT push** until user explicitly approves.
