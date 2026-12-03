# Scheduled Close-Triggered Volatility Surface Fitting (D512 Phase B / D518) Implementation Plan

> **For agentic workers:** Follow TDD (write failing checks before implementation), keep TypeScript presentation-only, preserve exact-version foreign keys and D238 idempotency, never silently default financial terms or sessions, forbid agent principals from enrolling or fitting surfaces, and commit with `git commit -s`.

**Goal:** Implement D512 Phase B ("Scheduled close-triggered fitting", decision `D518`, migration `0471_vol_surface_close_sweeps.sql`): explicit per-session recurring enrollments (`vol_surface_close_sweep_v1`) following the D493 close-sweep pattern that watch a configured close session within an explicit business-day window and dispatch standard `vol_surface_fit_v1` jobs into the existing `risk.jobs` queue (executed by `openetrm_risk_worker`) for each enrolled published surface definition whenever a close in force is recorded or superseded by a replacement close.

**Architecture:**
1. **Dedicated operation and minimal authority (`vol_surface_close_sweep_v1`):**
   - Separate from `lifecycle_action_v1` so volatility surface fitting never requires trade mutation authority (`AmendTrade`, `BookTrade`, or gas holdings permissions).
   - Required permissions on BOTH the enrolling/owning human principal AND the executing scoped service principal: `RunJobs`, `ReadMarketData`, `ReadTrades`, `PublishMarketData`.
   - Explicitly forbids `kind = 'agent'` on BOTH the owner/caller and the executing service principal (and forbids `delegation_id IS NOT NULL`), matching `risk.submit_vol_surface_fit`.
2. **Exact-version enrollment & D493 close-cursor state (`0471_vol_surface_close_sweeps.sql`):**
   - `automation.vol_surface_sweep_profiles` (immutable profile per enrollment revision: `tenant_id`, `workspace_id`, `catalog_id`, `session_code` FK to `market_data.close_sessions`, `[from_day, to_day)` <= 366 days, `discovery_policy = 'vol_surface_close_sweep_v1'`, `knowledge_policy = 'current_knowledge_at_execution_v1'`, explicit sensitivity settings `sensitivity_policy`, `ticks`, `price_steps`, `absolute_tolerance`, `delta_relative_tolerance`, `gamma_relative_tolerance`, `page_limit` 1..8, `dispatch_limit` 1..page_limit).
   - `automation.vol_surface_sweep_enrollments` (`id`, `revision`, `profile_id`, `catalog_id`, `job_id` DEFERRABLE FK to `automation.jobs`).
   - `automation.vol_surface_sweep_targets` (`profile_id`, `catalog_id`, `definition_id`, `definition_version` exact-version FK to `market_data.vol_surface_definition_versions(catalog_id, definition_id, version)`, ordered deterministically by `(definition_id, definition_version)`).
   - `automation.vol_surface_sweep_progress` (mutable cursor per profile: `swept_order`, `close_id`, `after_definition_id`, `after_definition_version`). Same-session enrollment revisions continue after `swept_order`.
   - `automation.vol_surface_sweep_scan_results` and `automation.vol_surface_sweep_dispatches` (immutable per-run scan receipts and per-target dispatch outcomes: `queued` / `existing_job` with exact FK to `risk.jobs(id)`, `deferred` with `dispatch_limit` / `risk_quota`, or `refused` with structured code such as `vol_surface_shock_default_required`, `vol_surface_definition_source`, `vol_surface_product`, etc.).
   - `automation.vol_surface_sweep_admissions` and `automation.vol_surface_sweep_commands` with deferred commit triggers enforcing live authority, `granted_to` deadlines, and scan-to-run completion sealing.
3. **Reuse of standard `vol_surface_fit_v1` queue (`VolSurfaceCloseSweepProcessor`):**
   - `JobWorkerStore.Claim` claims `vol_surface_close_sweep_v1` via `automation.claim_vol_surface_sweep_next`.
   - `OccurrenceReadAdmission.Admit` issues `automation.issue_vol_surface_sweep_context` and admits the waiting close's business day (`automation.admit_occurrence_inputs`).
   - `PilotCloseProcessor` dispatches `vol_surface_close_sweep_v1` to `VolSurfaceCloseSweepProcessor`, which:
     1. Calls `automation.capture_vol_surface_sweep_source()` to obtain the next `close_in_force` (`publication_order > swept_order`), targets page, and cursor.
     2. If no close is waiting (unconfigured sessions never match!), publishes an empty scan (`items=0`, `dispatched=0`, `more=false`, `backpressure=false`).
     3. If the close's business day changed since admission, publishes an empty retry page (`more=true`, 1s retry) matching D493.
     4. For each target in the page (up to `pageLimit`), inside a target `SAVEPOINT`:
        - Checks for an existing non-failed `risk.jobs` row already dispatched for `(enrollment_id, close_id, definition_id, definition_version)` -> records `existing_job`.
        - Checks `dispatchLimit` -> records `deferred` (`dispatch_limit`, `backpressure=true`) and leaves cursor before deferred targets.
        - Otherwise resolves current knowledge at the close's business day (`KnowledgeResolver.Source(..., "current")`), binds `PinnedContext` + `TradingContext` at `close.At`, loads `MarketCloses.Frame`, resolves the target definition's active dated shock default (`VolSurfaceShockDefaultStore.ReadActive`), computes deterministic D238 `requestId`, and calls `VolSurfaceStore.Submit(...)` to enqueue a real `vol_surface_fit_v1` job in `risk.jobs` (with `clock = null` since recorded closes use their close convention's calendar clock!).
        - Product/configuration refusals (`vol_surface_shock_default_required`, `vol_surface_definition_source`, `vol_surface_definition_mismatch`, `vol_surface_product`, `vol_surface_context`, `option_sensitivity_policy`, `close_replaced`, `historical_read_only`) roll back ONLY the target savepoint and record `refused` + `reason`, letting remaining targets proceed. Authority/fence errors (`access_denied`, `risk_job_denied`, `job_fence`) abort the whole page without advancing the cursor.
     5. Calls `automation.publish_vol_surface_sweep_result(...)` which seals scan/dispatch rows, advances `swept_order` when the close finishes without backpressure, marks the run `succeeded`, and updates `automation.jobs.next_due_at` (`60s` backpressure, `1s` more pages/closes, else `interval_seconds`).
   - Existing `openetrm_risk_worker` executes every queued `vol_surface_fit_v1` job as normal (calibrating + D408 analytics + immutable surface revision publication).
4. **API & Workbench UI:**
   - `GET /api/vol-surfaces/sweeps/choices` (`ReadMarketData` + `ReadTrades`), `POST /api/vol-surfaces/sweeps/enroll` (`RunJobs`), `GET /api/jobs/vol-surface-sweeps/{id}` (`ReadMarketData` + `ReadTrades`).
   - `web/src/vol-surface-sweep.ts` + `web/src/vol-surface-sweep-report.ts` wired into `web/src/jobs-view.ts` using shared `regular-table.ts` for swept closes and dispatched `vol_surface_fit_v1` jobs, with zero silent defaults (blank session, window, published definitions, sensitivity settings, polling interval and limits).

**Tech Stack:** Stock PostgreSQL 19 (`db/migrations/0471_vol_surface_close_sweeps.sql`), C# / .NET 10 (`OpenEtrm.Automation`, `OpenEtrm.Api`, `OpenEtrm.Worker`), TypeScript (`web/`), Python verification suites (`tools/`).

**Status:** **In progress on branch `vol-surface-close-sweep`** (stacked on `vol-surface-portfolio-vega` `66e1fea` / PR #461). Migration `0471_vol_surface_close_sweeps.sql` and decision `D518`.

**Spec:** [Volatility surfaces as priced market objects](../specs/2026-12-01-vol-surface-market-objects-design.md#scheduled-close-triggered-fitting) (D512)

---

## Core Invariants

1. **Unconfigured sessions fit nothing:** Only sessions explicitly named by an active `vol_surface_close_sweep_v1` enrollment within `[from_day, to_day)` are swept.
2. **Minimal scoped authority, zero trade mutation, zero agents:** Requires `RunJobs`, `ReadMarketData`, `ReadTrades`, `PublishMarketData` on both owner and service principal; never requires `AmendTrade` or `BookTrade`; explicitly refuses `kind = 'agent'` and `delegation_id IS NOT NULL` at enrollment, claiming, context issuance, and commit.
3. **Replacement closes trigger refit:** Cursor tracks `publication_order > swept_order` over `security.close_in_force`. Replacing a close mints a higher `publication_order` in force, so the next sweep picks up the replacement close and dispatches fresh `vol_surface_fit_v1` jobs.
4. **D238 idempotency & no duplicate fits:** Replaying enrollment returns the exact retained job (`job_conflict` on payload mismatch); re-running or paging never duplicates an already-dispatched fit for the same `(enrollment, close, definition, version)`.
5. **Standard worker execution:** Every dispatched fit is a real `risk.jobs` (`vol_surface_fit_v1`) row executed by `openetrm_risk_worker`, preserving all D513/D514/D517 definition, shock-default, and worker-fencing guarantees.
6. **Zero silent defaults:** Session, date window, published surface definitions, sensitivity bump settings, polling interval, and page/dispatch limits are all explicit caller inputs; missing active shock defaults at a close are recorded as `refused` (`vol_surface_shock_default_required`), never defaulted.

---

## Tasks

### Task 1: Native PostgreSQL 19 Migration (`0471_vol_surface_close_sweeps.sql`) & Native DB Suite
- [ ] Write failing native PG19 suite `tools/check_vol_surface_close_sweeps.py` (registered in `tools/check_all.py` and `tests/test_check_all.py`).
- [ ] Implement `db/migrations/0471_vol_surface_close_sweeps.sql` with exact SHA-256 guards on wrapped helpers & `automation.jobs` constraints.
- [ ] Verify all native PG19 assertions: upgrade guards, permission boundaries (`RunJobs`+`ReadMarketData`+`ReadTrades`+`PublishMarketData`, NO `AmendTrade`/`BookTrade`), agent denial, unconfigured session no-op, close cursor + replacement close refit, backpressure/paging, D238 replay/conflict, same-session revision cursor continuity, deferred commit trigger authority expiry, and `check_reference_schema.py` + `check_close_sweeps.py` regression.

### Task 2: Scheduler, Worker & API Integration (`OpenEtrm.Automation`, `OpenEtrm.Api`, `OpenEtrm.Worker`)
- [ ] Extend `JobWorkerStore` (`OpenEtrm.Automation/Jobs.cs`) with `Claim` for `vol_surface_close_sweep_v1` and `VolSurfaceSweepCompleted`.
- [ ] Add `src/OpenEtrm.Api/VolSurfaceCloseSweeps.cs` & `src/OpenEtrm.Api/VolSurfaceCloseSweepProcessor.cs`, wire into `OccurrenceReadAdmission`, `PilotCloseProcessor`, `OpenEtrm.Worker/Program.cs`, and `OpenEtrm.Api/Program.cs` routes + error mappings.
- [ ] Add unit checks `tests/OpenEtrm.Api.Checks/VolSurfaceCloseSweepApiChecks.cs` (`--vol-surface-close-sweeps`).
- [ ] Add live end-to-end HTTP + scheduler (`OpenEtrm.Worker --once`) + `--risk-worker once` integration check in `tools/check_vol_surface_close_sweeps_e2e.py` (enroll session -> record close -> sweep dispatches `vol_surface_fit_v1` -> risk worker calibrates & publishes surface -> unconfigured session fits nothing -> replacement close triggers fresh refit -> missing shock default refuses cleanly).

### Task 3: Frontend Workbench (`web/`)
- [ ] Add `web/src/vol-surface-sweep.ts` and `web/src/vol-surface-sweep-report.ts` and wire into `web/src/jobs-view.ts` and `web/src/job-requests.ts`.
- [ ] Add unit & headless Chrome component tests (`web/tests/vol-surface-sweep-browser.test.mjs`).
- [ ] Build (`npm run build --prefix web`) and pass all Node + Chrome tests.

### Task 4: Docs, Independent Adversarial Review, Verification & PR
- [ ] Document D518 across `README.md`, `docs/decisions.md`, `docs/vol-surfaces.md`, `docs/automation.md`, `docs/frontend-wiring.md`, `docs/architecture.md`, `docs/plan.md`, `docs/verification.md`, and `docs/superpowers/specs/2026-12-01-vol-surface-market-objects-design.md`.
- [ ] Obtain independent adversarial review via subagent and resolve every finding.
- [ ] Re-verify all builds, DB, API, E2E, frontend tests, commit (`git commit -s`), push, and open Phase B PR.
