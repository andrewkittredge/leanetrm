# Managed risk workers

## Mini-grid scope and ongoing refinement

The implemented mini-grid uses a registered Docker Swarm service with one or two
risk-worker replicas. Workers claim independent complete retained runs; the pool
does not distribute one run's scenarios across nodes. Scaling, drain, heartbeats,
diagnostics and recovery/replay have the bounded qualification below.

Further performance and operating refinement is in progress as of 2026-11-30.
The disposable multi-node check proves functional behavior, not linear speedup,
production throughput or target-host capacity. Future performance claims need
measured workloads, unique contracts, scenarios, evaluated/reused work, memory,
concurrency and environment. The risk pool does not by itself enable arbitrary
assistant browser or Python execution.

Open **Jobs & Infrastructure → Risk worker pool**. Capacity cards show requested replicas, the last count observed in the Docker service specification and the installed maximum. A filterable table shows worker tasks, state, node, engine version and last heartbeat; selecting a row opens its details. The panel refreshes every five seconds while open, deferring while another action is busy. Swarm service replica count expresses desired placement. An idle or busy heartbeat comes from an actual worker process. Process CPU/memory usage and host uptime are not collected.

Node cards connect each observed worker to its active retained
risk request. An authorized owner sees the calculation method, requested paths
or sensitivity bumps, admitted book count and any explicit run-part number.
**Inspect worker** opens a filterable book table and a link to the retained job.
These are requested scope and observed assignment, not percentage complete or
per-instrument dispatch telemetry. A selected-trade count describes the request
filter; it is not an evaluated instrument count. An absent filter means all
eligible holdings in the admitted books.

Scope uses the existing exact actor/tenant/workspace `risk.owner` authority.
Infrastructure administration and diagnostic permissions do not grant access
to another owner's financial job. Migration 0448 adds no new permissions or tables.
The public directory function keeps its identity and grants; its private copy
is not executable by application or risk-worker roles.
Its private projector requires the current task, attempt, worker registration,
fresh heartbeat, unexpired lease and active job state, then rechecks assignment
and authority before returning. Book names come only from the job's immutable
admitted book relationships. The response includes the total and at most 100
books ordered by name and ID, with explicit truncation. Expired, ended,
reassigned or unauthorized scope returns null. Polling replaces old scope;
account reset and failed status refresh clear it.

Each worker executes a complete retained job. Independently submitted sensitivity
parts can run separately; a Monte Carlo job is not automatically sharded by path
or instrument. Within a calculation, unit PV reuse requires the same instrument,
delivery coverage, binding state and pricing bindings under pinned scenarios.
Quantity-scalable positions apply their declared quantity once after unit
valuation (books-only aggregation may net compatible quantities first). Whole
position/fixed-unit contracts do not acquire generic quantity scaling. There is
no cross-worker unit-PV cache.

**Run 1 worker** and **Run 2 workers** set the desired count, up to the installed maximum. **Stop after current jobs** immediately closes new claims by this pool. For a downscale the controller waits for active tasks to return from their financial calculation before updating the service replica count. Queued jobs remain in PostgreSQL. Independently registered legacy workers continue to serve their own compatible claims.

**Worker app logs** shows recent worker connections, job claims and the managed worker's completion, failure or cancellation messages. **Node events** shows changes in Swarm's observed health, scheduling availability and presence. Either opens a console with the latest 100 entries, newest first, from the bounded workspace history. Search and source filters operate on that returned page; select a row for its complete message. **Refresh logs** requests a fresh authorized snapshot; this is not a streaming tail. **Close console**, account reset and observed loss of diagnostic permission clear the displayed records and invalidate pending reads. A failed log refresh removes old records and shows an explicit unavailable state. All messages render as text. Host journals, arbitrary container output and interactive shells stay with the host operator. Ordinary scheduled jobs expose their own recent run metadata through **Run history**, without granting diagnostic access.

## Adding a worker node

Enrollment is performed by the cluster operator outside the application. The
page's **Add a worker node** guide summarizes this procedure; it does not create
hosts, return join tokens or raise the installed replica limit.

Three different operations can be automated:

| Operation | What it adds | Current status |
|---|---|---|
| Scale worker containers | More calculation processes on existing eligible hosts; no new host CPU or RAM | Implemented within the registered pool's maximum of two and one replica per node |
| Enroll an existing Linux host | A prepared machine joins the Swarm, receives approved labels and passes connectivity/health checks | Operator procedure below; an enrollment workflow is proposed |
| Provision and enroll a VM | Creates host capacity, then performs enrollment | Proposed; requires an explicit provider, region, size, private network, credentials and spending/deletion policy |

A sensible first enrollment automation would validate an explicitly selected
existing host, deliver the join credential through an operator-owned secret
channel, join it idempotently, apply approved labels and verify worker readiness.
VM creation would wrap that same enrollment operation in a provider-specific
provisioning step. Neither is implemented. A container shell
normally describes its own container environment; it is not a host management
console. This page keeps host access outside the application.

1. Prepare a Linux worker compatible with the approved image architecture and
   installed Engine/API contract. Verify private connectivity, image pull access,
   database trust and spare capacity alongside existing workloads. Each risk
   replica reserves one CPU and 2 GiB. The service permits at most one replica
   per node, so two replicas need two eligible workers.
2. On the existing manager, run `docker swarm join-token worker`. Execute its
   returned command privately on the new host. Keep the token in the operator's
   protected workflow. Verify the new worker with `docker node ls` on the manager.
   See Docker's [node enrollment guide](https://docs.docker.com/engine/swarm/join-nodes/)
   and [private network requirements](https://docs.docker.com/engine/swarm/swarm-tutorial/#open-protocols-and-ports-between-the-hosts).
3. On the manager, assign the approved display name and placement label, using
   `docker node update --label-add openetrm.display-name=APPROVED_NAME --label-add openetrm.compute=risk NODE_ID`.
   Substitute the installation's reviewed name and exact new node ID. This label
   makes the host eligible for the registered risk service, subject to its other
   constraints. Docker documents [node label updates](https://docs.docker.com/reference/cli/docker/node/update/).
4. Refresh Jobs after the controller observes the node. Use **Run 1 worker** or
   **Run 2 workers** within the installed maximum. Confirm the task is placed on
   the intended node and reports a fresh heartbeat, then verify an authorized
   synthetic job through its retained result and worker events. Joining alone
   does not create an additional worker process or raise the maximum.

The generic container-job placement label `openetrm.workloads` is separate from
`openetrm.compute=risk`. The current node-availability API requires the former
plus operator authority, so a compute-only worker may appear with no node
controls. Assign a workload label only for an explicitly approved workload pool;
do not add a guessed label just to enable a button. **Drain idle node** refuses
active tasks. Use the pool's **Stop after current jobs** when stopping risk work;
host maintenance and per-node migration remain the operator's responsibility.

Joining does not grant `ManageInfrastructure`, `ScaleWorkerPool` or
`ViewWorkerDiagnostics`. Those permissions and installation-operator registrations
remain separately administered. No host shell, restart/delete/recreate API or
automatic cluster expansion is provided by this view.

## Installation

1. Apply migration 0366 and deploy compatible API, controller and risk-worker binaries. Register the controller and its authenticated manager endpoint using the existing automation setup. Register a dedicated risk-worker login for this pool in the same tenant and workspace.
2. Render a service specification with `python3 tools/risk_worker_pool.py --profile /private/pool.json --output /private/service.json --stopped`. The profile takes `protocol` (`bounded_native_risk_pool_v1`), `id` (pool UUID), `image` (repository and SHA-256 digest), `architecture` (`arm64` or `amd64`), `replicas` (1 or 2), `databaseNetworkId`, `configSecretId`, `connectionSecretId` and `databaseRootSecretId`. Supply `configSecretName`, `connectionSecretName` and `databaseRootSecretName` alongside the corresponding IDs. Use the registered Swarm secret names from `docker secret inspect`. The container mount filenames are fixed by the renderer. Each eligible Linux worker node needs the label `openetrm.compute=risk` and capacity for a 1 CPU, 2 GiB reservation in addition to existing services and standalone containers.
3. Supply the worker configuration, connection and database trust root as separate secrets. The settings file points to `/run/secrets/risk-worker.connection`. Network connections require `SSL Mode=VerifyFull;GSS Encryption Mode=Disable;Root Certificate=/run/secrets/database-root.pem`. The service supplies the Swarm task ID, slot and node ID to each process. The registered login authenticates the pool. These task labels identify workers within that trusted service.
4. Using the installation's authenticated manager, create the reviewed service initially scaled to zero. Capture its exact service ID and the `Spec` returned by `GET /v1.47/services/{id}` on the same authenticated manager endpoint as the controller. An installation administrator registers it once in `automation.risk_pools(cluster_id,worker_login,service_id,approved_spec,maximum)`. Use the reviewed inspected JSON object for `approved_spec`, including the normalized image digest, command, labels, network and secret references. The installation owns this registration. API users cannot submit a Docker specification, choose an image or select a host endpoint.
5. Assign `ScaleWorkerPool` and `ViewWorkerDiagnostics` to local roles as needed. Scaling also requires an unexpired installation operator registration with capability `ManageInfrastructure`. Neither new permission is assigned by the migration.

The controller compares the inspected service against its registered specification and uses Docker's service version for updates. Replica count and the controller's generation label can change. The desired generation and request receipt are committed before dispatch. A subsequent inspection reconciles a lost response. A stale controller observation closes new claims after two minutes. Unexpected overlapping task slots or nodes suspend admission. Stale worker heartbeats are shown separately from idle workers.

## Local verification

With the repository SDK, PostgreSQL tools and Chromium available, run:

```sh
python3 tools/run_preview.py --historical-pool-check --browser-check \
  --pg-bin "$PG_BIN" --dotnet "$DOTNET" --browser "$BROWSER"
```

The disposable preview starts two local worker processes and submits three independent historical quote scenarios through the risk API. A retained portfolio and valuation clock stay fixed while the settlement quote changes. For each scenario the check compares the worker's native report with direct repricing and observes distinct, concurrent claims. Browser checks cover scaling, uncertain receipts, worker app logs and node events. The manager transport and task placement are simulated.

The broader local workload check is:

```sh
python3 tools/run_preview.py --risk-pool-workload-check --check \
  --pg-bin "$PG_BIN" --dotnet "$DOTNET"
```

It selects the synthetic book with the most catalog factors and submits every
factor in a books-detail sensitivity ladder, using the UI's advertised part size
and the existing numbered-run protocol to stay within request limits. It also prepares two full-PV Monte
Carlo requests over all fixture books, with 1,024 paths, explicit seeds 42/43 and
the generated December 1–18 history (at least ten aligned samples). The check requires nonzero generated
shocks and losses, actual unit repricing, available results and all requested
paths. Two real local managed worker processes claim the simulations; their
active jobs must overlap without an injected delay. Every completed report is
compared to direct execution, and an independent exact fractional-tail oracle
checks native-partition VaR/ES after netting. The emitted workload record includes
held-instrument and exact-valuation-scope counts, factor/scenario counts,
evaluated/reused work, elapsed worker time and sampled process peak RSS.

The disclosure fixture uses a separate database read barrier, before timed work,
to inspect an assignment reliably. That barrier is not a performance result.
Swarm inventory is simulated throughout this local check; it does not measure
multi-host network effects, container limits, live CPU utilization, or throughput
on a production-sized book. Timing includes worker startup, claim, loading,
calculation and persistence; memory is a fresh process sampled every 50 ms.

### Local workload evidence, 2026-11-30

The check passed on macOS 27.2.1 arm64, 14 logical CPUs, a Debug .NET
build and stock PostgreSQL 19. Two native worker processes ran on the same host
without container CPU/memory limits. These are single-run observations, not
throughput estimates or multi-node capacity qualification.

| Workload | Scope and evaluated work | Worker elapsed | Sampled peak RSS |
|---|---|---|---|
| Full-PV Monte Carlo, seed 42 | 24 holdings, 5 instrument identities / 5 exact valuation scopes, 65 market contracts, 66 factors, 1,024 paths + base; 5,125 unit calls and 24,600 quantity applications | 5.392 s | 850.3 MiB |
| Full-PV Monte Carlo, seed 43 | Same scope/work; separate seeded shocks and job, active concurrently | 5.391 s | 850.5 MiB |
| Complete book ladder | 20 holdings, 5 instrument identities / 5 exact valuation scopes, 65 market contracts, all 66 factors in five parts; 137 evaluated scenarios including each part's base, 163 unit calls and 522 reused unit/scenario values | 10.341 s across five sequential fresh workers | 238.8 MiB maximum |

Both simulations generated nonzero shocks and losses, and evaluated every
requested path. Their complete Monte Carlo records matched direct execution.
Independent rational arithmetic checked every loss against base minus scenario
PV, exact native partition coverage, VaR and fractional-tail ES. Each ladder
part matched its direct report, and all catalog factors were covered once.
The 19 managed joint-scenario checks also passed, including quantity applied
once and reuse across repeated instrument bindings. Migration drift checks,
owner/admin separation, revoked authority, stale/expired/ended attempts, and
51 focused UI/table/scheduling/navigation checks passed. Desktop and 390 px
browser layouts were rendered and inspected.

The initial experiment exposed two limits. A single complete ladder envelope
exceeded the 32 KiB HTTP request bound; the supported numbered-part protocol
handled it. The January–December 66-factor history with either 1,024 or 8,192
paths exceeded the 30 MB retained source/generation bound before pricing.
The qualified run used the explicitly shorter December 1–18 history instead.
An earlier 8,192-path run over only December 15–18 generated flat draws and
reused all unit values; it was excluded from repricing performance evidence.
The retained-size limitation is superseded by D499's verified
chunk storage; the initial timings above remain measurements of their original
shorter-history workload. A subsequent local check completed the formerly
refused January–December, 1,024-path request as a 36,430,126-byte report in 35
chunks, with 5,125 unit calls and independent exact VaR/ES reduction. Migration
drift, conflicting chunk retries, bad leases/manifests, owner isolation,
failed/cancelled staging cleanup and overlapping completion retries passed.
The 45 focused transport/reconstruction Node checks include exact >30 MB UTF-8
reconstruction, corruption refusal and identity changes. A separate headless
Chrome check reconstructed a >30 MB report and discarded an interrupted read.
That check exercises the reconstruction helper, not the complete workbench's
graphics/export flow or 256 MiB browser capacity. More replicas do not shard
one Monte Carlo job.

### Target-grid workload evidence, 2026-11-30

An operator-authorized run used two nodes of an existing three-node production
Swarm. All financial inputs were synthetic and the PostgreSQL database, worker
service, secrets and encrypted internal overlay belonged only to the test.
The main application, its database and its registered worker service were not
upgraded. A private driver submitted the ordinary pool-scale operation and fed
actual Docker task/node observations to the isolated installation; this did not
qualify a rollout of the production controller.

Both participating hosts were x86-64 Linux with four logical CPUs and 16 GiB
RAM, Docker Engine 29.9.1 and .NET runtime 10.0.13. The exact same Debug-built
API image ran on both workers against stock PostgreSQL 19.0. Each worker was
limited to one CPU, 2 GiB and 128 PIDs, with at most one replica per node. Runtime
inspection confirmed UID 1654, zero effective capabilities, no new privileges,
a read-only root and no published ports. Other services remained present on
these hosts, so these are observed elapsed times, not isolated CPU benchmarks.

Each row below represents two separately seeded jobs running concurrently on
distinct nodes, both completing on attempt one. Placement was read from Swarm
and correlated with the retained job/lease and authorized node workload cards.

| Full-PV workload | Scope and work per job | Worker elapsed, pair | Retained report, pair |
|---|---|---|---|
| Long-history book MC, seeds 42 / 43 | January 6–December 19, 2020 history; 24 holdings, 5 exact instrument/valuation scopes, 65 market contracts, 66 factors; 8,192 paths + base, 40,965 unit calls, 196,632 quantity applications, 565,317 curve graph node evaluations | 31.238 / 30.296 s | 65,546,102 / 65,549,664 bytes; 63 chunks each |
| Distinct daily-average swaps, seeds 44 / 45 | Same history; 24 distinct instruments/scopes (12 gas and 12 power), January 2021 daily delivery, no discounting, explicit quantity 100; 62 market contracts; 8,192 paths + base, 196,632 unit calls and quantity applications, 393,264 Side calls, 507,966 curve node evaluations | 64.110 / 60.251 s | 61,936,177 / 61,924,589 bytes; 60 chunks each |
| Discounted daily-average swaps, seeds 46 / 47 | 24 distinct scopes, 62 market contracts, explicit discounting; 4,096 paths + base, 98,328 unit calls and quantity applications, 196,656 Side calls, 254,014 curve node evaluations | 44.553 / 38.209 s | 54,816,972 / 54,816,113 bytes; 53 chunks each |
| Four-month scheduled gas swaps, seeds 50 / 51 | 24 distinct instruments/scopes, 120 daily contracts/factors; 8,192 paths + base, 196,632 unit calls and quantity applications, 393,264 Side calls, 983,160 curve node evaluations | 259.764 / 235.339 s | 71,815,685 / 71,816,107 bytes; 69 chunks each |

All four pairs generated nonzero shocks and losses. Complete report reads
verified the chunk hashes; independent rational arithmetic verified base minus
scenario PV and reported partitions' VaR and fractional-tail ES. Across the first
three batches, approximately seven-second Docker samples observed worker memory
peaks of 1,158.1 and 1,179.6 MiB. These are Docker-reported memory samples across
the workers' combined lifetimes, not per-job RSS high-water marks. Neither
worker exceeded its 2 GiB limit. Attempts at larger path counts were refused by
the separate 250,000 retained-value guard; that numerical limit was not raised.

The sustained pair used the existing whole-term scheduled-swap API with four
explicit monthly periods, January through April 2021, daily arithmetic averages,
100 MMBtu per monthly period on each Side and no discounting. The backend derives
the binding quantity and applies it once after normalized unit PV. For instrument
index 1–24, fixed price was `3 + index / 100` and floating spread `index / 1000`.
The synthetic daily gas curve was extended through April 30 using the existing
fixture price/history rules. Calibration used November 16–December 19, 2020,
the explicit UTC weekday calendar, minimum 20 samples, zero drift and 99%
confidence. No pricer changes, sleeps or artificial calculation delays were used.

For this pair, the strengthened independent oracle required nonempty, unique
exposure/column coverage, exact native partition coverage, matching row widths
and no excluded positions before checking every loss and tail reduction. The
first eight generated shocks and scenario PVs matched direct execution for each
seed, including matrix/exposure identities, history identity and calibration.
This is direct-execution agreement plus an independent aggregation oracle, not
a separate implementation of each instrument pricer. Fresh worker processes
reported Linux `VmHWM` of 1,604.8 and 1,551.1 MiB after completion; each process
served only its one job. These are process RSS high-water marks, distinct from
the earlier Docker samples. Both workers retained their leases throughout
calculation and publication, with no restart or OOM kill.

After verification, the test service, secrets, fixture, database, volume and
overlay were removed. Existing service IDs and replica counts matched the
pre-test inventory. This qualification did not publish source changes or
activate the new application schema.

These runs establish reports beyond the old 30 MB boundary on real separate
nodes and sustained multi-minute execution. They do not establish maximum
256 MiB browser capacity, single-job
sharding, cross-worker valuation reuse or general target-host capacity.

## Disposable multi-node qualification

A separate integration run used Docker Engine 29.5.2 on three arm64 Linux VMs on one physical host. One VM managed the Swarm and two were eligible workers. Each VM had two vCPUs and 4 GiB RAM. The controller used mutual TLS and Engine API v1.47. Both workers pulled the same image by digest from an authenticated fixture registry. The worker service used an internal encrypted overlay and verified the certificate of the disposable PostgreSQL 18 database.

| Exercise | Observed result |
|---|---|
| Submit three independent risk jobs with the pool stopped | Each repriced the same 24 synthetic positions in five instruments at the December 18, 2020 valuation clock, using settlement quote changes from December 15, 16 or 17. Direct reports supplied the expected results. |
| Select **Run 2 workers** in Jobs | Two distinct tasks on separate worker nodes held different jobs and leases concurrently. |
| Hold both calculations at a database read, then select **Stop after current jobs** | The controller reported draining with two replicas. Both active jobs finished after release, the third stayed queued, and the service reached zero. |
| Select **Run 1 worker** and terminate its container during the third calculation | Swarm replaced the task. After lease expiry the third job completed on attempt two. All three completed reports matched direct repricing for inputs, context, snapshot, scenario, factors, totals and exclusions. |
| Inspect a running worker and open diagnostics in Jobs | Linux enforced one CPU, 2 GiB memory and 128 PIDs. The worker ran as UID 1654 with zero effective capabilities, a read-only root filesystem, no new privileges and no published ports. The browser displayed worker completion messages and node events. |

For deployment, repeat this exercise with the intended image and private database route. Check both Swarm reservations and standalone API, database and worker container consumption on the target hosts before assigning workers. This fixture measures functional behavior at small scale. Deployment-host capacity, large-portfolio throughput and latency still need measurement.
