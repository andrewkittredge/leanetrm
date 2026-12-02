# CI impact selection

D405 keeps the complete local gate and selects conservative groups for pull
requests. `tools/ci_impact.py` emits the selected matrix and full-gate indicator.
Repository checks always run. Every master push and manual dispatch remains full;
application publication additionally requires the complete same-commit gate and
existing publication enablement/environment controls.

| PR changed paths | Selected checks in addition to repository |
| --- | --- |
| Named root Markdown documents, Markdown under `docs/`, separate `site/`, root Python tests | None |
| `specs/settlement/` | PPA, whose settlement previews import the reference model as their oracle |
| `web/tests/` | Frontend |
| Rates/Shared managed test projects | Managed |
| Explicitly mapped browser scenarios | Every declared consumer, including frontend startup consumers |
| `web/src/` | Frontend, database and all sixteen integration groups |
| Managed runtime, API/MarketData check projects, shared fixtures, SQL, dependencies, build/tooling, workflow, deployment, unknown paths/helpers | Every group |

The browser map is deliberately bounded. Update `BROWSER_GROUPS` when a scenario
gains another consumer; new scenarios and shared helpers already require the full
gate. Managed runtime feature dependencies and runtime coverage-based test
selection are not implemented. Runtime TypeScript remains presentation only.

The impact job uses full local Git history. A PR comparison runs from the first
parent of the checked-out merge result to that result, which is exactly what the
pull request changes in the tested merge (D405 as amended on 2026-12-02). The
event's reported base is not used as the comparison point: it stays at the
common ancestor once the target moves on. Target changes since that ancestor are
not selected again. They are subject to their own pull request's selection and
to the full gate of their master push; a failed or cancelled master gate is not
detected again by later pull requests. Every selected check still runs against
the merge result.

The checkout must be a two-parent merge whose second parent is the reported head
and whose first parent contains the reported base, and the pull request must
target the default branch. A change of target runs no CI, so a pull request to
any other branch selects everything. A selection is exact for the merge result
it tested; whether that result is the one merged depends on the repository's
up-to-date merge requirement, and the master push runs the full gate either way. Missing revisions, empty
diffs and unexpected events select everything. NUL-delimited paths preserve
unusual filenames; disabled rename detection includes old and new paths. Selection
failure cannot pass the stable required aggregate check.

Four shared groups own repository, frontend, managed and database behavior checks.
Each integration group builds its own locked frontend assets, API checks,
MarketData checks and worker. No mutable application, database, market scenario
or previous result is shared as test evidence. Lightweight groups skip PostgreSQL
installation; other jobs preserve pinned verified package acquisition and caches.
The complete local gate retains every command in the same order.

Gas qualification runs in three independently prepared jobs: `gas-native` owns
the 24 native, populated-upgrade and retained-worker helpers; `gas-browser` owns
the nine application-browser invocations, including the separate provider-only
custody case; `gas` owns the seven preview workflows. This separates the queue
that reached the 90-minute job limit without removing checks or extending that
limit. The dynamic matrix and full-gate indicator include all three jobs; every
behavior command still runs exactly once across a complete matrix.

Local qualification covers disposable Git histories, union/unknown path selection,
merge-result and stale-checkout handling, CLI outputs, partition command coverage,
shared checks executing once, fresh-build prerequisites and aggregate failure states.
Workflow lint and deployment rendering are separate checks. Hosted qualification
must complete on the published commit before claiming the changed matrix passed.
