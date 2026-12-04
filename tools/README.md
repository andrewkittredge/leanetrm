# Tools

This directory holds the verification runner, the integration checks it runs,
the fixtures they share, and the CI, benchmark and release scripts. The code
under test lives in `src/` and `web/`; the test payloads the runner invokes live
in [`tests/`](../tests/README.md).

This page explains how verification is put together. Related contracts:

- [`docs/ci-impact.md`](../docs/ci-impact.md): which groups a pull request selects.
- [`docs/ci-dependencies.md`](../docs/ci-dependencies.md): caches and PostgreSQL admission.
- [`docs/verification.md`](../docs/verification.md): dated records of checks performed.

## One runner, many groups

Every check is one entry in [`check_all.py`](check_all.py). That file is the
complete gate: it lists each command, in order, and names the group that owns it.

```sh
python3 tools/check_all.py --pg-bin /usr/lib/postgresql/19/bin \
  --dotnet "$(command -v dotnet)" --browser "$(command -v google-chrome)"
```

Without `--group` it runs everything in sequence. With `--group NAME` it runs
only that group's commands. The three tool paths are required and explicit; the
runner never searches for a database, SDK or browser. The first failing command
stops the run with its exit status.

`--jobs N` runs a group's checks in up to N concurrent lanes; see
[Concurrent lanes](#concurrent-lanes). The default is one, in the checkout itself.

CI runs the same file once per group, as a job matrix:

```mermaid
flowchart LR
  impact["impact<br/>ci_impact.py chooses groups"] --> matrix
  subgraph matrix["verification matrix: one runner per group"]
    direction TB
    shared["repository · frontend · managed · database"]
    integration["16 integration groups"]
  end
  matrix --> checks["checks<br/>requires every job to succeed"]
  checks --> publish["publish<br/>master, full gate only"]
```

1. **`impact`** runs [`ci_impact.py`](ci_impact.py) over the changed paths and
   emits the list of groups. Master pushes and manual runs always get every group.
2. **`verification`** starts one job per selected group. Jobs do not share a
   checkout, build output, database or result, and one failing job does not
   cancel the others.
3. **`checks`** is the single required status. It passes only if the impact job
   and every matrix job succeeded.
4. **`publish`** runs only for a master push that passed the complete gate.

The workflow is [`.github/workflows/ci.yml`](../.github/workflows/ci.yml).

## Groups

Groups are declared in `check_all.py` as `SHARED_GROUPS` and `GROUPS`.

The four shared groups own checks that need no per-scenario application:

| Group | Owns | PostgreSQL |
| --- | --- | --- |
| `repository` | Python unit tests in `tests/`, the settlement reference model, standalone-dependency and process-cleanup checks, Node tests of the browser harness | No |
| `frontend` | `npm test` in `web/` (build plus `web/tests/*.test.mjs`) | No |
| `managed` | The .NET check executables, one invocation per flag, plus independent numerical references | No |
| `database` | Schema, migration-upgrade, login-boundary and temporal-read checks against a disposable cluster | Yes |

The sixteen integration groups each cover one area of the product end to end:

| Group | Owns |
| --- | --- |
| `workspace` | Live calculation, context reads, async workbench, parties, units, interval data, hosted sign-in, jobs |
| `reference` | Reference intake and editing, curves, contract dates, market calendars, regional closes and seed |
| `standard` | The standard preview, curve-mark editing, runtime context replay |
| `exchange` | Exchange futures and options |
| `assistant` | Page assistant, agent settings, issue reports |
| `risk` | Risk jobs and workers; Monte Carlo, historical and parametric risk; factor history |
| `trading` | Swap authoring, booking workflow, demo instruments, close-out, execution commissions |
| `lifecycle` | Native lifecycle, margin, option expiry and gas correction helpers; lifecycle browsers; schedulers |
| `physical` | Facilities, storage, transport capacity and routes, delivery workbench, structured power, crude, LNG |
| `gas` | Gas preview workflows: operations, billing, charges, swing, amendments, indexed and in-term |
| `gas-native` | Gas native, populated-upgrade and retained-worker helpers |
| `gas-browser` | Gas application-browser checks |
| `portfolio` | Economic workers, projection scope, pilot close, connected portfolio, valuation status |
| `settlement` | Scheduled swap settlement |
| `ppa` | Power curves and context, PPA bookings, quarter-hour settlement, existing-close risk |
| `recovery` | PostgreSQL major upgrade, close-risk lease recovery |

Every integration group and `database` begins by building its own inputs: locked
`npm ci` and web build, then locked restore and build of `OpenEtrm.Api.Checks`,
`OpenEtrm.Worker` and `OpenEtrm.MarketData.Checks`. Checks after that point pass
`--no-build` and use those outputs.

Groups exist to bound wall-clock time, so they are sized by duration, not by
subject alone. The three `gas` groups are one area split by kind of check, and
`recovery`, `settlement` and `exchange` each hold one long workflow.

## Kinds of check

`check_all.py` runs four kinds of command.

| Kind | Form | What it does |
| --- | --- | --- |
| Native helper | `tools/check_<name>.py --pg-bin …` | Creates a disposable PostgreSQL cluster, applies the schema, and asserts database behavior directly. Some also take `--dotnet` to run a worker or managed check against that cluster, or `--browser` to drive the application. |
| Preview scenario | `tools/run_preview.py --check --<scenario>-check …` | Starts a cluster, loads a fixture, starts the API and web application, and runs the scenario's assertions. With `--browser-check` it then runs the matching suite in `tests/browser/run.mjs`. |
| Managed check | `dotnet run --project tests/OpenEtrm.<Area>.Checks -- --<flag>` | Runs one mode of a .NET check executable. No database. |
| Unit test | `python3 -m unittest`, `node --test`, `npm test` | Tests of the tooling, the browser harness and the frontend. |

Most `check_*.py` files are not listed in `check_all.py`. They are modules that
a preview scenario or another check imports and calls, so one listed command can
cover many of them. Before deleting or renaming one, search for its name across
`tools/`.

Other files here support those checks:

- `*_fixture.py`, `*_cases.py`, `preview_fixture.py`: synthetic data and case tables.
- `fake_model_provider.py`, `fake_issue_tracker.py`: loopback stand-ins for external services.
- `owned_process.py`, `owned_lifecycle_browser.py`: start and reliably stop the processes a check owns.
- `benchmark_*`: measurements, run by hand; not part of the gate.
- `ci_dependencies.py`, `ci/`: verified PostgreSQL package acquisition.
- `check_deployment.py`, `package_release.py`, `publish_release.py`, `deploy_release.py`: release and deployment.
- `OpenEtrm.Seed/`: the regional seed program.

## Isolation

Each check owns everything it touches. It creates a temporary directory and a
fresh PostgreSQL cluster inside it, reached through a Unix socket in that
directory, and removes both when it ends. An API started by a check listens on a
loopback port chosen at start. No check reads another check's database, files or
results, and none uses an existing application.

All data is synthetic.

That isolation does not extend to build outputs. Many checks rebuild, run or
publish `OpenEtrm.Api.Checks` or the worker from the checkout they run in, so
two checks cannot safely run at once in the same tree.

## Concurrent lanes

With `--jobs N` above one, the runner starts up to N lanes, never more than the
group has checks. Each lane:

1. Copies the checkout's tracked and unignored files into a temporary directory.
   Build outputs, `node_modules` and Git history are not copied.
2. Runs every preparation command there: the locked restores, `npm ci` and
   builds marked `prepares=True` in `check_all.py`.
3. Takes the next unstarted check from the group's shared queue, runs it in its
   own tree, and repeats until the queue is empty.

So each check still runs exactly once, inside a tree where checks run one at a
time, and lanes share no build output. Within a lane the gate's order is kept;
across lanes it is not, so a check must not depend on an earlier check having run.

A lane's output is collected and printed whole when the command ends, under its
usual `CHECK` line with the lane number and duration. A `START` line marks when
it began. When a command fails, running checks finish, no further check starts,
and the runner exits with the failure.

A new restore, install or build that later checks rely on must be marked
`prepares=True`, or only one lane will have it.

CI uses three lanes for `database` and the integration groups. `repository`,
`frontend` and `managed` keep one checkout, because lanes repeat the preparation
and those groups have no queue of database checks to gain from it.

## Rules the runner enforces

[`tests/test_check_all.py`](../tests/test_check_all.py) replays `run_checks` with
a recording stub and asserts the shape of the gate. A change to `check_all.py`
must keep these true:

- Every command in the complete gate appears in some group, so the matrix covers
  the whole gate.
- Each behavior command runs in exactly one group. Only restores, builds and
  `npm ci` repeat.
- Every integration group builds the web assets, API checks, worker and
  MarketData checks before its first database command, and builds nothing after.
- Every integration group owns at least one qualification suite.
- `repository`, `frontend` and `managed` need no PostgreSQL installation.
- A failed or interrupted group never prints its completion line.
- Python assertions must be enabled; the runner refuses to start under `-O`.
- With concurrent lanes, every lane prepares its own checkout first, each check
  still runs exactly once, and a failure starts no further check.

[`tests/test_ci_impact.py`](../tests/test_ci_impact.py) does the same for path
selection.

## Adding or moving a check

1. Write the check: a `check_<name>.py` helper, a `--<scenario>-check` mode in
   `run_preview.py`, or a flag in a .NET check project.
2. Register it in `check_all.py` with the `suite` that should own it. Choose the
   group whose area it belongs to, and prefer a shorter group when two fit.
3. Add or extend a test in `tests/test_check_all.py` stating that it runs once,
   in that group, with the selected tools.
4. If it is a browser scenario that only some groups consume, add it to
   `BROWSER_GROUPS` in `ci_impact.py`. Unlisted paths select every group.
5. Run the group locally with `--group NAME`, then update
   `docs/ci-impact.md` if group ownership changed.

To add a group, append it to `GROUPS` (or `SHARED_GROUPS`). The CI matrix is
derived from that tuple. A group that needs no database must also be named in
the PostgreSQL skip conditions in `ci.yml`.

## Current limits

- A single check is not split, so a group cannot finish faster than its longest
  check plus one lane's preparation. Jobs have a 90-minute limit.
- Lanes share the runner's processors and memory. Checks with short timeouts can
  be sensitive to that load.
- Path selection is conservative: changes under `src/`, `tools/`, SQL, shared
  fixtures and the API and MarketData check projects select every group.
