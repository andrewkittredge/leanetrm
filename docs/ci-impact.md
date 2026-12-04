# CI impact selection

D405 keeps the complete local gate and selects conservative groups for pull
requests. `tools/ci_impact.py` emits the selected matrix and full-gate indicator.
Repository checks always run. Every manual dispatch remains full, and so does
every master push except a verified documentation push, described below.
Application publication requires the selection's own admission and the existing
publication enablement/environment controls.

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
to the gate of their master push, which is the full gate for anything but a
[verified documentation push](#verified-documentation-pushes); a failed or
cancelled master gate is not detected again by later pull requests. Every selected check still runs against
the merge result.

The checkout must be a two-parent merge whose second parent is the reported head
and whose first parent contains the reported base, and the pull request must
target the default branch. A change of target runs no CI, so a pull request to
any other branch selects everything. A selection is exact for the merge result
it tested; whether that result is the one merged depends on the repository's
up-to-date merge requirement. Either way the master push runs the full gate
unless every change since the last verified push is documentation. Missing revisions, empty
diffs and unexpected events select everything. NUL-delimited paths preserve
unusual filenames; disabled rename detection includes old and new paths. Selection
failure cannot pass the stable required aggregate check.

## Verified documentation pushes

A master push runs only the repository group when every change since the last
verified master push is release-neutral (D405 as amended on 2026-12-03): named
root Markdown documents, Markdown under `docs/`, `site/` and root Python tests.
Those paths are stated in `release_neutral`, apart from the pull-request
consumer map, so mapping another path to the repository checks does not exempt
it from the gate. No release input is under them, and the tracked tree has no
symlink or submodule that could put one there; a test keeps it so. The runtime
inputs are then those of the verified push, whose gate stands for them, so the
head is still published and the pull operator still finds a release for the
exact current head.

The last verified push is the first commit, among the thirty most recent
successful pushes of this workflow to the default branch as the API lists them,
that is in the pushed history and is not the head. An older commit listed first
only widens the comparison. The impact job has `actions: read` on every event,
but the workflow token reaches the selection step only on a master push. The
request follows no redirect, and each candidate is checked against local Git
history. Such a run completed either
the full gate or this same documentation selection, so every published head is
the full gate's runtime inputs or differs from them in documentation only.

The comparison is from that commit to the pushed head, not from the push's
`before`. A runtime push whose run was cancelled or failed therefore stays in the
comparison of every later push until a run succeeds. A runtime change that is
removed again before then leaves documentation, because the tree again equals
the verified one. Any other path, a submodule pointer, an empty comparison, no
token, a refused, cut-short or unreadable answer, no verified ancestor among the
listed pushes, another branch or another checkout selects everything, and none
of them fails the job.

The narrowed selection has not yet run on hosted runners. Its first use is the
first documentation-only merge after this change reaches `master`.

Four shared groups own repository, frontend, managed and database behavior checks.
Each integration group builds its own locked frontend assets, API checks,
MarketData checks and worker. No mutable application, database, market scenario
or previous result is shared as test evidence. Lightweight groups skip PostgreSQL
installation; other jobs preserve pinned verified package acquisition and caches.
The complete local gate retains every command in the same order.

D528 (local branch) runs the checks of the database and integration jobs in up
to two concurrent lanes with `tools/check_all.py --jobs 2`. Each lane prepares
its own copy of the checkout with the same locked restores, installs and builds,
and each check still runs exactly once. The `repository`, `frontend` and
`managed` jobs keep one checkout: lanes repeat the preparation, and those jobs
have no queue of database checks to gain from it. Selection, groups and the
required aggregate check are unchanged. Three lanes passed one hosted full run
and then timed out four checks in another, so CI uses two; no hosted run has yet
used two. See [the verification record](verification.md#hosted-runs).
See [the tools guide](../tools/README.md#concurrent-lanes).

Gas qualification runs in three independently prepared jobs: `gas-native` owns
the 24 native, populated-upgrade and retained-worker helpers; `gas-browser` owns
the nine application-browser invocations, including the separate provider-only
custody case; `gas` owns the seven preview workflows. This separates the queue
that reached the 90-minute job limit without removing checks or extending that
limit. The dynamic matrix and full-gate indicator include all three jobs; every
behavior command still runs exactly once across a complete matrix.

Local qualification covers disposable Git histories, union/unknown path selection,
merge-result and stale-checkout handling, verified documentation pushes against a
local stand-in for the runs listing (cut-short, malformed and redirected answers
included), CLI outputs, partition command coverage,
shared checks executing once, fresh-build prerequisites and aggregate failure states.
Workflow lint and deployment rendering are separate checks. Hosted qualification
must complete on the published commit before claiming the changed matrix passed.
