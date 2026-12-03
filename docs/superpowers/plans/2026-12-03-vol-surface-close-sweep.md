# Scheduled Close-Triggered Volatility Surface Fitting (D512 Phase B / D519) Implementation Plan

> **For agentic workers:** Follow TDD (write failing checks before implementation), keep TypeScript presentation-only, preserve exact-version foreign keys and D238 idempotency, never silently default financial terms or sessions, forbid agent principals from enrolling or fitting surfaces, and commit with `git commit -s`.

**Goal:** Implement D512 Phase B ("Scheduled close-triggered fitting", decision `D519`, migration `0471_vol_surface_close_sweeps.sql`): explicit per-session recurring enrollments (`vol_surface_close_sweep_v1`) following the D493 close-sweep pattern that watch a configured close session within an explicit business-day window and dispatch standard `vol_surface_fit_v1` jobs into the existing `risk.jobs` queue (executed by `openetrm_risk_worker`) for each enrolled published surface definition whenever a close in force is recorded or superseded by a replacement close.

**Architecture:**
1. **Dedicated operation and minimal authority (`vol_surface_close_sweep_v1`):**
   - Separate from `lifecycle_action_v1` so volatility surface fitting never requires trade mutation authority (`AmendTrade`, `BookTrade`, or gas holdings permissions).
   - Required permissions on BOTH the enrolling/owning human principal AND the executing scoped service principal: `RunJobs`, `ReadMarketData`, `ReadTrades`, `PublishMarketData`.
   - Explicitly forbids `kind = 'agent'` on BOTH the owner/caller and the executing service principal (and forbids `delegation_id IS NOT NULL`), matching `risk.submit_vol_surface_fit`.
2. **Exact-version enrollment & D493 close-cursor state (`0471_vol_surface_close_sweeps.sql`):**
   - `automation.vol_surface_sweep_profiles` (immutable profile per enrollment revision: `tenant_id`, `workspace_id`, `catalog_id`, `session_code` FK to `market_data.close_sessions`, `[from_day, to_day)` <= 366 days, `discovery_policy = 'vol_surface_close_sweep_v1'`, `knowledge_policy = 'current_knowledge_at_execution_v1'`, explicit sensitivity settings `sensitivity_policy = 'option_sensitivities_layers_v1'`, `ticks`, `price_steps`, `absolute_tolerance`, `delta_relative_tolerance`, `gamma_relative_tolerance`, `page_limit` 1..8, `dispatch_limit` 1..page_limit).
   - `automation.vol_surface_sweep_enrollments` (`id`, `revision`, `profile_id`, `catalog_id`, `job_id` DEFERRABLE FK to `automation.jobs`).
   - `automation.vol_surface_sweep_targets` (`profile_id`, `catalog_id`, `definition_id`, `definition_version` exact-version FK to `market_data.vol_surface_definition_versions(catalog_id, definition_id, version)`, ordered deterministically by `(definition_id, definition_version)`).
   - `automation.vol_surface_sweep_progress` (mutable cursor per profile: `swept_order`, `close_id`, `after_definition_id`, `after_definition_version`). Same-session enrollment revisions continue after `swept_order`.
   - `automation.vol_surface_sweep_scan_results`, `automation.vol_surface_sweep_dispatches`, and `automation.vol_surface_sweep_children` (immutable per-run scan receipts, per-target dispatch outcomes, and retry-safe child job tracking keyed by `(run_id, definition_id, definition_version)` with `UNIQUE(profile_id, risk_job_id)` and `risk.authorized(risk.jobs)` wrapped to keep queued child fits bound to live human owner authority and non-cancelled sweep state).
   - Statement-level `BEFORE INSERT` write-scope triggers (`market_closes`, `observations`, `vol_surface_revisions`), `BEFORE INSERT` target/sensitivity guard (`vol_surface_sweep_fit_guard` on `risk.jobs`), deferred commit seal trigger (`vol_surface_sweep_fit_sealed` on `risk.jobs`), `automation.vol_surface_sweep_admissions`, and `automation.vol_surface_sweep_commands`.
3. **Reuse of standard `vol_surface_fit_v1` queue (`VolSurfaceCloseSweepProcessor`):**
   - `JobWorkerStore.Claim` claims `vol_surface_close_sweep_v1` via `automation.claim_vol_surface_sweep_next`.
   - `OccurrenceReadAdmission.Admit` issues `automation.issue_vol_surface_sweep_context` and admits the waiting close's business day (`automation.admit_occurrence_inputs`).
   - `PilotCloseProcessor` dispatches `vol_surface_close_sweep_v1` to `VolSurfaceCloseSweepProcessor`, which captures the waiting close in force and target page, checks existing active jobs / `priorFailedAttempts` / `dispatchLimit`, submits standard `vol_surface_fit_v1` jobs into `risk.jobs` inside per-target savepoints, and seals the scan receipt via `automation.publish_vol_surface_sweep_result(...)`.
   - Existing `openetrm_risk_worker` executes every queued `vol_surface_fit_v1` job as normal (calibrating + D408 analytics + immutable surface revision publication).
4. **API & Workbench UI:**
   - `GET /api/vol-surfaces/sweeps/choices` (`ReadMarketData` + `ReadTrades`), `POST /api/vol-surfaces/sweeps/enroll` (`RunJobs`, D238 `503 job_outcome_unknown` on uncertain attempts), `GET /api/jobs/vol-surface-sweeps/{id}` (`ReadMarketData` + `ReadTrades`).
   - `web/src/vol-surface-sweep.ts` + `web/src/vol-surface-sweep-report.ts` wired into `web/src/jobs-view.ts` using shared `regular-table.ts` for swept closes and dispatched `vol_surface_fit_v1` jobs, with zero silent defaults.

**Tech Stack:** Stock PostgreSQL 19 (`db/migrations/0471_vol_surface_close_sweeps.sql`), C# / .NET 10 (`OpenEtrm.Automation`, `OpenEtrm.Api`, `OpenEtrm.Worker`), TypeScript (`web/`), Python verification suites (`tools/`).

**Status:** **Implemented and verified locally on branch `vol-surface-close-sweep`** (stacked on PR #461 `vol-surface-portfolio-vega` / `D518`; not yet merged or deployed). Migration `0471_vol_surface_close_sweeps.sql` and decision `D519`.

**Spec:** [Volatility surfaces as priced market objects](../specs/2026-12-01-vol-surface-market-objects-design.md#scheduled-close-triggered-fitting) (D512)

---

## Core Invariants

1. **Unconfigured sessions fit nothing:** Only sessions explicitly named by an active `vol_surface_close_sweep_v1` enrollment within `[from_day, to_day)` are swept.
2. **Minimal scoped authority, zero trade mutation, zero agents:** Requires `RunJobs`, `ReadMarketData`, `ReadTrades`, `PublishMarketData` on both owner and service principal; never requires `AmendTrade` or `BookTrade`; explicitly refuses `kind = 'agent'` and `delegation_id IS NOT NULL` at choices, enrollment, claiming, context issuance, report reads, and commit.
3. **Replacement closes trigger refit:** Cursor tracks `publication_order > swept_order` over current committed in-force closes. Replacing a close mints a higher `publication_order` in force, so the next sweep picks up the replacement close and dispatches fresh `vol_surface_fit_v1` jobs.
4. **D238 idempotency & no duplicate fits:** Replaying enrollment returns the exact retained job (`job_conflict` on payload mismatch); re-running or paging never duplicates an active fit for the same `(enrollment, close, definition, version)`, while failed/cancelled children expose `priorFailedAttempts` for clean retry.
5. **Standard worker execution:** Every dispatched fit is a real `risk.jobs` (`vol_surface_fit_v1`) row executed by `openetrm_risk_worker`, preserving all D513/D514/D518 definition, shock-default, and worker-fencing guarantees and remaining bound to live human owner authority via `risk.authorized(risk.jobs)`.
6. **Zero silent defaults:** Session, date window, published surface definitions, sensitivity bump settings, polling interval, and page/dispatch limits are all explicit caller inputs; missing active shock defaults at a close are recorded as `refused` (`vol_surface_shock_default_required`), never defaulted.

---

## Tasks

### Task 1: Native PostgreSQL 19 Migration (`0471_vol_surface_close_sweeps.sql`) & Native DB Suite
- [x] Write failing native PG19 + live worker suite `tools/check_vol_surface_close_sweeps.py` (registered in `tools/check_all.py` and `tests/test_check_all.py`).
- [x] Implement `db/migrations/0471_vol_surface_close_sweeps.sql` with exact SHA-256 guards on all 9 wrapped helpers (including `risk.authorized(risk.jobs)`) & `automation.jobs` constraints.
- [x] Verify all 55 native PG19 + live worker assertions: upgrade guards, permission boundaries (`RunJobs`+`ReadMarketData`+`ReadTrades`+`PublishMarketData`, NO `AmendTrade`/`BookTrade`), agent denial, unconfigured session no-op, close cursor + replacement close refit, backpressure/paging, D238 replay/conflict, same-session revision cursor continuity, deferred commit trigger authority expiry, adversarial hardening regressions (F1/F2/F3/F6/F8/F14), and `check_reference_schema.py` + `check_close_sweeps.py` + `check_vol_surface_shocks.py` regressions.

### Task 2: Scheduler, Worker & API Integration (`OpenEtrm.Automation`, `OpenEtrm.Api`, `OpenEtrm.Worker`)
- [x] Extend `JobWorkerStore` (`OpenEtrm.Automation/Jobs.cs`) with `Claim` for `vol_surface_close_sweep_v1` and `VolSurfaceSweepCompleted`.
- [x] Add `src/OpenEtrm.Api/VolSurfaceCloseSweeps.cs` & `src/OpenEtrm.Api/VolSurfaceCloseSweepProcessor.cs`, wire into `OccurrenceReadAdmission`, `PilotCloseProcessor`, `OpenEtrm.Worker/Program.cs`, and `OpenEtrm.Api/Program.cs` routes + error mappings.
- [x] Add unit checks `tests/OpenEtrm.Api.Checks/VolSurfaceCloseSweepApiChecks.cs` (`--vol-surface-close-sweeps`).
- [x] Run live end-to-end scheduler (`OpenEtrm.Worker --once`) + `--risk-worker once` integration inside `tools/check_vol_surface_close_sweeps.py` Step 11 (enroll session -> record close -> sweep dispatches `vol_surface_fit_v1` -> risk worker calibrates & publishes real surface -> unconfigured session fits nothing -> replacement close triggers fresh refit).

### Task 3: Frontend Workbench (`web/`)
- [x] Add `web/src/vol-surface-sweep.ts` and `web/src/vol-surface-sweep-report.ts` and wire into `web/src/jobs-view.ts` and `web/src/job-requests.ts`.
- [x] Add unit & headless Chrome component tests (`web/tests/vol-surface-sweep-browser.test.mjs`).
- [x] Build (`npm run build --prefix web`) and pass all Node + Chrome tests.

### Task 4: Docs, Independent Adversarial Review, Verification & PR
- [x] Document D519 across `README.md`, `docs/decisions.md`, `docs/vol-surfaces.md`, `docs/automation.md`, `docs/frontend-wiring.md`, `docs/architecture.md`, `docs/plan.md`, `docs/verification.md`, and `docs/superpowers/specs/2026-12-01-vol-surface-market-objects-design.md`.
- [x] Obtain independent adversarial review via subagent and resolve all 16 findings (2 Critical, 6 High, 5 Medium, 3 Low).
- [x] Re-verify all builds, DB, API, E2E, frontend tests, commit (`git commit -s`), push, and open Phase B PR.
