# Volatility Surface Definitions and Absolute Default Shocks (Increment 1) Implementation Plan

> **For agentic workers:** Follow TDD task-by-task with failing behavior checks first, smallest correct implementation, and signed-off commits (`git commit -s`). Do not push until explicitly approved.

**Goal:** Make volatility surface definitions versioned market-data objects published atomically with a required dated absolute default shock (D502 pattern), pin each surface fit to its exact definition version and default shock revision, and switch D408 option analytics from the hardcoded `0.01` volatility bump to that pinned default shock.

**Architecture:** Mirror `market_data.curve_definitions` (`0214_curve_definitions.sql`) and `market_data.curve_shock_defaults` (`0453_curve_shock_defaults.sql`) in `market_data` (governed by `ReadMarketData`, `WriteMarketDefinitions`, and `SealMarketDefinitions` with no `ReadTrades`). Add an attempt-fenced SQL reader so `openetrm_risk_worker` validates the pinned definition version and shock-default revision under current actor authority and a live lease. Keep pre-definition rows in `trading.vol_surface_revisions` immutable as legacy history without fabricating definitions or defaults in the migration; publish explicit synthetic demo definitions (`0.01`) in preview seeding.

**Tech Stack:** C# / .NET 10 (`OpenEtrm.MarketData`, `OpenEtrm.Api`), stock PostgreSQL 19, TypeScript (`web/`), Python preview/HTTP checks, Chromium browser checks.

**Status:** **Implemented locally on branch `vol-surface-definitions` (2026-12-02)** as migration `0459_vol_surface_definitions.sql` and decision [D508](../../decisions.md#d508--volatility-surface-definitions-and-dated-absolute-default-shocks-local-branch); not yet merged or deployed.

**Spec:** [Volatility surfaces as priced market objects](../specs/2026-12-01-vol-surface-market-objects-design.md) (D507)

## Global Constraints

- **No silent defaults or backfills:** Publishing a surface definition requires an explicit `model`, `solverPolicy` (matching the option product's exercise style), and first `absolute` default shock. The migration never invents authored definitions or defaults.
- **No setting ahead of its consumer (Principle 5):** Increment 1 includes only `model`, `solverPolicy`, and `absolute` default shock (consumed immediately by surface fitting and D408 option analytics). `relative` shocks arrive in Increment 4, per-product bindings in Increment 2, wing rules in Increment 3, arbitrage policies in Increment 6, and interpolation/extrapolation in Increment 7.
- **Permission boundary:** Reading published definitions and shock defaults requires `ReadMarketData` (drafts also require `WriteMarketDefinitions` or `SealMarketDefinitions`). Saving drafts requires `WriteMarketDefinitions`. Publishing definitions (with first default) and recording default-shock revisions requires `SealMarketDefinitions` — no `ReadTrades`. Submitting/reading surface fits keeps its existing `PublishMarketData` / `ReadMarketData` / `ReadTrades` rules.
- **Worker fencing:** `openetrm_risk_worker` is never granted direct unrestricted reads of `market_data.vol_surface_shock_defaults` or `vol_surface_definition_versions`; it verifies the job's pinned `(definitionId, definitionVersion, shockDefaultId)` through an attempt-fenced `SECURITY DEFINER` reader bound to the active attempt, live lease, and current actor authority.
- **Idempotency and bitemporal history (D238, D375):** Command replay by `(catalog_id, actor_id, request_id)` returns the first outcome and conflicts (`409`) on payload mismatch. Recording the current default again returns the existing revision; changing the default appends a new dated revision without minting a new definition version. Reads select the latest known revision whose effective instant has arrived under the bound context's knowledge cutoff.
- **Exact parity for existing pricing and `0.01` demos:** Booked option valuation (`option_implied_volatility_held_v1`), portfolio risk, and trading P&L remain unchanged. A synthetic definition with default `0.01` reproduces existing D408 analytics values bit-for-bit; non-`0.01` defaults (e.g. `0.005`, `0.02`) must drive `OptionSensitivitySelection.VolatilityBump` and produce a distinct surface revision on refit.
- **Migration and decision numbers:** Use the next free migration number (`0459_vol_surface_definitions.sql` as of `cfd2a0f`) and next free decision number at integration. Keep synthetic examples neutral; verify with disposable PostgreSQL 19 and Chromium.

## Review Focus

1. **Approver without `ReadTrades`:** A `market_data_approver` can publish definitions and record shock-default revisions without holding `ReadTrades`, while `market_data_editor` can save drafts but is refused on publish/default revision (`403`).
2. **Worker fencing and staleness:** A `vol_surface_fit_v1` job pins `(definitionId, definitionVersion, shockDefaultId, shockAmount)` at admission; the worker re-verifies that exact definition and default revision under active lease and current actor authority, refusing expired leases, revoked actor grants, or mismatched pinned amounts.
3. **Solver-policy and exercise-style integrity:** Attempting to save/publish an American option product with `european_futures_option_black76_v1` (or a European product with `american_futures_option_crr_v1`) fails both in managed validation and in PostgreSQL constraints.
4. **D238 and revision identity:** Changing only the dated shock default (without creating a new definition version) produces a new `trading.vol_surface_revisions` row on refit rather than `vol_surface_nondeterministic`, while earlier closes and earlier knowledge cutoffs keep reading the earlier default revision.
5. **Populated upgrade continuity:** Existing pre-0458 `trading.vol_surface_revisions` rows survive upgrade intact (null definition/default columns, legacy read state) without disabling immutability or deleting historical fits; every post-0458 fit requires a published definition version and default shock.

---

### Task 1: Pure managed domain contracts (`OpenEtrm.MarketData`)

**Files:**
- Create `src/OpenEtrm.MarketData/Options/VolSurfaceDefinitions.cs`
- Create `tests/OpenEtrm.MarketData.Checks/VolSurfaceDefinitionChecks.cs`
- Modify `tests/OpenEtrm.MarketData.Checks/Program.cs` (register `--vol-surface-definitions`)
- Modify `src/OpenEtrm.MarketData/Options/VolSurface.cs` (add optional `SurfaceDefinitionRef` / `SurfaceShockDefaultRef` metadata on `SurfaceSensitivities` or `VolSurfaceResult`)

**Contracts:**
- `VolSurfaceDefinitionDraft(string Code, string Name, string ProductCode, string ModelId, string SolverPolicy)` with strict validation: canonical code pattern (`^[a-z][a-z0-9_.-]{0,63}$`), bounded name, `VolModels.Require(ModelId)`, and `SolverPolicy` matching the product's exercise style (`american_futures_option_crr_v1` vs `european_futures_option_black76_v1`).
- `VolSurfaceShockDefault(string Basis, string Amount)` with `Basis == "absolute"` only in Increment 1; exact positive decimal (at most 18 fractional digits, upper bound e.g. `< 3` or consistent positive annualized vol bound), admitting an exact half step (`DivideExact(2)`), mirroring [`CurveShockDefault`](../../../src/OpenEtrm.MarketData/Risk/CurveShockDefaults.cs).
- `VolSurfaceShockOwner(Guid CatalogId, Guid DefinitionId, int Version)` and `VolSurfaceShockResolution` (`configured` / `missing`).

**Steps:**
- [x] Write failing checks in `VolSurfaceDefinitionChecks.cs`: valid/invalid codes, unknown vol model (`vol_model_unknown`), American/European solver-policy mismatch (`vol_surface_definition`), non-positive/non-half-divisible/malformed shock default (`vol_surface_shock_default`), rejection of unimplemented `relative` basis in Increment 1, canonical decimal normalization (`0.0100` → `0.01`).
- [x] Run `dotnet run --project tests/OpenEtrm.MarketData.Checks -c Release -- --vol-surface-definitions` and observe expected failure.
- [x] Implement `VolSurfaceDefinitions.cs` and `VolSurface.cs` metadata records with zero silent fallbacks.
- [x] Run `OpenEtrm.MarketData.Checks` (new suite + existing `--vol-surface` and `--curve-shock-defaults` suites) and verify green; commit with `git commit -s`.

---

### Task 2: Native schema, RLS, atomic publish, dated defaults and worker fencing (`db/migrations`)

**Files:**
- Create `db/migrations/0459_vol_surface_definitions.sql` (next free number at integration)
- Create `tools/check_vol_surface_definitions.py`
- Modify `tools/run_preview.py` and `tools/check_all.py` (register focused check)

**Schema and SQL operations:**
1. **Surface definitions (`market_data`):**
   - `market_data.vol_surface_definitions(catalog_id, id, code)` (unique code per catalog, immutable identity).
   - `market_data.vol_surface_definition_versions(catalog_id, definition_id, version, generation, state, name, reference_catalog_id, reference_revision_id, product_code, model_id, solver_policy, validation_context_id, publication_order, published_at, publication_xid)` with:
     - exact FK to `ref_data.futures_option_products(catalog_id, revision_id, code)`
     - check enforcing `model_id = 'smile_quadratic_log_moneyness_v1'` and `solver_policy` matching the referenced product's `exercise_style` (enforced via trigger/function on save & publish)
     - partial unique index allowing at most one draft per definition
     - immutability trigger on published versions, identities, requests, and knowledge receipts (matching `0214_curve_definitions.sql`).
   - `market_data.vol_surface_definition_requests` and `market_data.vol_surface_definition_knowledge_receipts`.
   - `security.vol_surface_definition_visible(...)` and `security.publish_vol_surface_definition(...)` (`SealMarketDefinitions`, no `ReadTrades`), with a deferred constraint trigger requiring a first `vol_surface_shock_defaults` row on publish (matching `0453_curve_shock_defaults.sql`).
2. **Dated shock defaults (`market_data`):**
   - `market_data.vol_surface_shock_defaults(catalog_id, id, definition_id, definition_version, revision, previous_id, basis, amount, effective_at, publication_order, actor_id, request_id, reason)` referencing `(catalog_id, definition_id, definition_version)` and `trading.publications(catalog_id, publication_order)`, with `basis = 'absolute'`, `amount > 0`, `mod(amount * 1e18, 2) = 0`, `amount * 2 < 1e24` (or exact domain check matching `VolSurfaceShockDefault`).
   - `market_data.vol_surface_shock_default_commands` for D238 command replay and conflict checks.
   - `security.read_vol_surface_shock_defaults`, `security.vol_surface_shock_default_history`, `security.record_vol_surface_shock_default`, `security.vol_surface_shock_default_status` (mirroring `0453_curve_shock_defaults.sql`: `ReadMarketData` for reads, `SealMarketDefinitions` for writes, no `ReadTrades`).
3. **Fit integration and worker fencing (`trading` & `risk`):**
   - Add nullable `(surface_definition_id, surface_definition_version, shock_default_id)` columns + composite FKs on `trading.vol_surface_revisions`, with a check that all three are null together (legacy pre-0458 rows) or all three non-null together (all post-0458 rows). Do **not** delete or rewrite existing rows.
   - Add `risk.read_vol_surface_fit_definition(job_id, lease_token)` (or extend `risk.bind` verification) so `openetrm_risk_worker` validates the pinned `(definition_id, definition_version, shock_default_id)` and returns its exact `model_id`, `solver_policy`, and default shock amount only while the job attempt holds a valid lease and the job actor still holds current `ReadMarketData`, `ReadTrades`, and `PublishMarketData`.
   - Update `risk.submit_vol_surface_fit`, `trading.record_vol_surface_revision`, `risk.finish_vol_surface_fit`, `security.read_vol_surface`, `security.vol_surface_library`, and `risk.vol_surface_fit_job` (using digest/anchor guards as in `0341` / `0398`):
     - New fits require exact `(surfaceDefinitionId, surfaceDefinitionVersion, shockDefaultId)` in the job request, verify the definition is published and visible and matches the product/model/solverPolicy, and verify `shockDefaultId` is the revision in force at the frame's valuation instant and captured context.
     - Refit identity comparison includes `(surface_definition_id, surface_definition_version, shock_default_id)` alongside existing inputs and sensitivity selection: changing the default shock revision creates a new surface revision rather than `vol_surface_nondeterministic`.

**Steps:**
- [x] Write failing disposable PostgreSQL checks in `tools/check_vol_surface_definitions.py` covering: draft save (`WriteMarketDefinitions`), publish without default refused, atomic publish with first default (`SealMarketDefinitions` without `ReadTrades`), replay/conflict (D238), dated default revisions and historical knowledge-cutoff reads (D375), exercise-style/solver-policy refusal, worker fenced read (valid lease vs expired lease vs revoked actor), fit job pinning and refit after default revision change, and populated-upgrade preservation of pre-0458 rows.
- [x] Run focused check against disposable PostgreSQL 19 and observe expected missing-table/function failure.
- [x] Implement `db/migrations/0459_vol_surface_definitions.sql`.
- [x] Run `check_vol_surface_definitions.py`, `check_vol_surface_storage.py`, `check_vol_surface_admission_expiry.py`, and populated-upgrade checks; commit with `git commit -s`.

---

### Task 3: Managed API stores, routes, D408 default consumption and preview seeding (`OpenEtrm.Api`)

**Files:**
- Create `src/OpenEtrm.Api/VolSurfaceDefinitionStore.cs`
- Create `src/OpenEtrm.Api/VolSurfaceShockDefaultStore.cs`
- Modify `src/OpenEtrm.Api/OptionSurfaceAnalytics.cs`
- Modify `src/OpenEtrm.Api/VolSurfaceStore.cs`
- Modify `src/OpenEtrm.Api/Program.cs`
- Modify `tools/run_preview.py` (explicit synthetic demo definitions and `0.01` defaults for ON and LO in preview seed; never in migrations)
- Create `tests/OpenEtrm.Api.Checks/VolSurfaceDefinitionApiChecks.cs` and update `tests/OpenEtrm.Api.Checks/Program.cs`
- Update `tools/check_vol_surface_api.py` and `tools/check_vol_surface_fit.py`

**API operations and behavior:**
- `GET /api/vol-surface-definitions` (`ReadMarketData`; drafts only for `WriteMarketDefinitions` / `SealMarketDefinitions`)
- `POST /api/vol-surface-definitions/save` (`WriteMarketDefinitions`)
- `POST /api/vol-surface-definitions/publish` (`SealMarketDefinitions`, requires `shockDefault`)
- `POST /api/vol-surface-shock-defaults/setup`, `/read`, `/history`, `/record`, `/status` (exact D502 route contract, `ReadMarketData` / `SealMarketDefinitions`)
- Update `VolSurfaceFitRequest`, `VolSurfaceReadRequest`, `VolSurfaceAxesRequest`, `VolSurfaceLibraryRequest`:
  - `POST /api/vol-surfaces/fit` accepts explicit `surfaceDefinition: { id, version }` (replacing bare `model`), resolves the definition's `model`, `solverPolicy`, and active `shockDefault` revision at the close, and validates that `sensitivities.volatilityBump` matches the active default shock revision (refusing mismatches with `option_sensitivity_policy` / `vol_surface_shock_default_mismatch`).
  - `OptionSurfaceAnalytics.Select` removes the hardcoded `"0.01"` restriction and accepts the pinned positive exact `VolatilityBump` from the definition's active default shock revision; `SurfaceSensitivities` and the read response echo `surfaceDefinition` and `shockDefault` (`revisionId`, `revision`, `basis`, `amount`).
  - `VolSurfaceStore.Fit` (in the risk worker) calls the attempt-fenced reader to confirm the pinned definition version and shock-default revision match the job request before running `VolSurfaceFit.Compute` and `OptionSurfaceAnalytics.Attach`.
  - Reads (`/read`, `/axes`, `/library`) support reading by published definition version (and clearly mark pre-0458 legacy fits without a definition as legacy/refit-required rather than hiding them).

**Steps:**
- [x] Write failing API and HTTP tests covering: full definition lifecycle for `market_data_editor` and `market_data_approver` (without `ReadTrades`), denial of unprivileged accounts, D408 fit with default `0.01` matching existing pinned analytics exactly, D408 fit with non-`0.01` default (e.g. `0.02`) using `0.02` in finite-difference sampling and recording a distinct revision after a dated default revision, refusal when request bump disagrees with active default, and historical cutoff read returning the earlier default and earlier surface.
- [x] Run focused API and Python HTTP checks and capture expected failures.
- [x] Implement stores, routes, analytics integration, worker verification, and preview demo seeding.
- [x] Run managed checks, `check_vol_surface_definitions.py`, `check_vol_surface_api.py`, and `check_vol_surface_fit.py`; commit with `git commit -s`.

---

### Task 4: Presentation — definition editor, shock-default panel and Vol surfaces view (`web/`)

**Files:**
- Create `web/src/vol-surface-definitions.ts` (typed presentation helpers; no business rules)
- Modify `web/src/shock-default-panel.ts` or create a focused volatility shock-default variant reusing shared grid/form helpers (`data-grid.ts`, `zonedField`)
- Modify `web/src/vol-surface-view.ts` (and minimal wiring in `web/src/index.html` / `web/src/app.ts` if needed)
- Create `web/tests/vol-surface-definitions.test.mjs`
- Update `tests/browser/vol-surfaces.mjs`

**Presentation contract:**
- Display surface definitions in a shared filterable table (`data-grid.ts`) with row details (never a single-record dropdown or joined text): code, name, product, model, solver policy, state, version, and active default shock at the selected close.
- Draft authoring (`WriteMarketDefinitions`), atomic publish with required absolute default shock (`SealMarketDefinitions`), and dated shock-default revision history + record form (`SealMarketDefinitions`, reusing the D502 `shock-default-panel` pattern and pending-command request-id retention).
- On **Vol surfaces**, select a published definition for the product, display the active default shock revision and the exact shock step echoed in D408 analytics, and send the explicit definition + offered active default shock on *Calibrate* / *Recalibrate* (nothing silently filled in). Legacy pre-definition surfaces display an explicit notice offering calibration under a published definition.

**Steps:**
- [x] Write failing unit tests in `web/tests/vol-surface-definitions.test.mjs` and browser assertions in `tests/browser/vol-surfaces.mjs` (editor saves draft, approver without `ReadTrades` publishes with required default and records a dated default revision, trader/reader sees active default and calibrated analytics step, legacy/missing definition states render clearly).
- [x] Run `npm test --prefix web` and browser check to capture failures.
- [x] Implement presentation modules and wire into Vol surfaces.
- [x] Run `npm test --prefix web` and Chromium browser checks (`tests/browser/vol-surfaces.mjs`, `tests/browser/options.mjs` if affected); commit with `git commit -s`.

---

### Task 5: Independent review, full verification and documentation reconciliation

**Files:**
- Update `docs/vol-surfaces.md`, `docs/futures-options.md`, `docs/risk-engine.md`, `docs/frontend-wiring.md`, `docs/architecture.md`, `docs/plan.md`, `docs/decisions.md` (new Increment 1 decision number, referencing D507), `docs/verification.md` (actual recorded checks only), `README.md`, and update status line of `docs/superpowers/specs/2026-12-01-vol-surface-market-objects-design.md`.

**Steps:**
- [x] Run full relevant verification suites (`tools/check_standalone.py`, `OpenEtrm.MarketData.Checks`, `OpenEtrm.Api.Checks`, `npm test --prefix web`, disposable PostgreSQL 19 native/HTTP/worker/populated-upgrade/browser checks).
- [x] Obtain independent adversarial review covering authorization (approver without `ReadTrades`, editor denied publish), worker lease/actor fencing, temporal/knowledge-cutoff resolution, D238 replay/conflict, non-`0.01` D408 numerical verification, and populated-upgrade integrity. Resolve all findings with red/green checks.
- [x] Update documentation and decision/verification records (D508, migration `0459_vol_surface_definitions.sql`) with actual measured results; inspect complete staged diff (`git diff --cached`), confirm no credentials/logs/temp files, and commit with `git commit -s`.
