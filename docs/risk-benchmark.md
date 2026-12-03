# Shared scenario calculation benchmark

This original synthetic benchmark qualifies managed calculation, not database or
service throughput. Reproduce it with the pinned SDK:

```sh
dotnet run --project tests/OpenEtrm.MarketData.Checks -c Release -- --risk-benchmark /tmp/openetrm-risk-benchmark.json
```

Observation on 2026-10-19: .NET 10.0.13, macOS 26.6.2, Arm64, 14 logical
processors, Release, sequential single-threaded calculation on an unisolated local
host. One warm-up precedes five samples; each run has fresh valuation caches.
No cross-run price cache is measured. Values below include base evaluation.

All workloads have **50,000 holdings**. Factors are independently shocked with
explicit absolute up/down pairs; 433 scenarios means one base plus 216 pairs,
not 433 simultaneous-factor combinations.

| Workload | Unique unit instruments | Factors / scenarios | Median | Allocations | Unit valuations | Quantity applications |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Repeated, holding detail | 1 | 1 / 3 | 283.22 ms | 359.39 MiB | 3 | 150,000 |
| Shared fan-out, holding detail | 128 | 3 / 7 | 271.75 ms | 382.77 MiB | 388 | 151,564 |
| Distinct, holding detail | 5,000 | 1 / 3 | 618.26 ms | 452.04 MiB | 15,000 | 150,000 |
| 1-month basis, book totals | 9 | 9 / 19 | 0.97 ms | 1.65 MiB | 53 | 212 |
| 24-month basis, book totals | 216 | 216 / 433 | 150.85 ms | 242.98 MiB | 1,272 | 5,088 |
| Futures, book totals | 1 | 1 / 3 | 136.85 ms | 187.14 MiB | 3 | 12 |

Allocations are median current-thread total bytes allocated during a run, not
retained memory or peak resident memory. The generated private JSON records the
sample range, environment, work counters, preparation costs and reference timings.
Database reads, authorization, retained context resolution, serialization,
concurrent requests and browser work are excluded. Booking database bounds are
unchanged; this does not demonstrate a 50,000-booking hosted service.

The first three workloads have base-plus-basis DAGs with 3, 257 and 10,001 nodes,
and 2, 129 and 5,001 primitive inputs. They include portfolio preparation and
comparison of every holding/book against a separately prepared independent
full-repricing reference inside timing. Reference calculations use independent
synthetic snapshots, full curve builds and a direct formula per holding. The
repeated and shared-fan-out workloads use two books. Distinct means 5,000 unique
instruments, each held repeatedly; it does not mean 50,000 unique instruments.
Simple references can be as fast as the general path; fewer unit calls alone do
not establish a universal latency improvement.

The futures workload includes retained input/lifecycle validation, lot
normalization and book preparation. It uses one shared 40-unit fixed-total future
across four books; exactly three instrument valuations and twelve net quantity
applications cover base/up/down. Validation does not compute separate holding
P&L. An independent signed-lot/mark oracle validates results outside timing.

## Multilevel basis workload

Synthetic monthly OTC recipes use public market-location names; they are not a
claim that these exact inter-hub differentials are exchange-listed products or
that these observations are real prices. Every edge is an independent explicit
basis input in matching currency, quantity, delivery period and profile:

```text
Henry Hub
  + (Houston Ship Channel - Henry Hub)       -> Houston Ship Channel
  + (Waha - Houston Ship Channel)            -> Waha
  + (SoCal Border - Waha)                    -> SoCal Border
  + (SoCal Citygate - SoCal Border)          -> SoCal Citygate

ERCOT North RT peak
  + (Houston Hub RT peak - North RT peak)    -> Houston Hub RT peak
  + (Houston Zone RT peak - Houston Hub)     -> Houston Zone RT peak

Independent Waha all-in mark                -> its own factor only
```

There are nine held unit swaps, nine primitive quotes and fifteen dependency
nodes per maturity. All instruments are real fixed/floating `FinancialSwapInstrument`
instances with external physical quantities and explicit undiscounted payments;
pricing delegates to their side PV implementations. Gas uses MMBtu and power MWh.
A separate independent signed quote-incidence oracle checks every book PV,
up/down P&L, delta and zero gamma outside timing; smaller correctness checks also
verify every holding, upstream hedge cancellation and all-in independence.

The 24-month case holds 216 unique instruments **in all four books**, giving 864
book/instrument quantity groups. Its 50,000 quantities are aggregated once during
plan preparation. Of 50,000 holding references, 49,784 are additional references to
shared instruments. Of 93,528 possible unit/scenario valuations, 1,272 execute and
92,256 reuse unaffected base values. There are 5,088 net quantity applications,
1,704 curve-node evaluations and 154,176 curve-node reuses. These are computation
counts, not exposure allocations inferred from dependencies.

The 24-month plan preparation median is 28.90 ms,
with 45.74 MiB allocated. It is measured separately
from the 150.85 ms scenario run. The one-month case prepares 36
book/instrument groups in 32.59 ms. Position/model/schedule construction
is excluded; preparation here means compiling existing validated instrument and
holding objects into the book valuation projection. Adding phase medians is not
an end-to-end latency measurement.

The core report exposes actual unit calls, reused unit/scenario values, repeated
instrument references, unique Side calculations and quantity applications. Detailed
reports intentionally retain holding rows and their arithmetic; book-only mode
avoids that matrix. Exact quantities/cash remain unrounded until the selected
output boundary. Cancellation and independent adversarial review cover the common
valuation path.

## Unit-instrument and cross-instrument Side reuse workloads (D516, local)

Observation on 2026-12-02 on branch `d516/unit-instrument-reuse`: .NET 10.0.13
(SDK 10.0.402), Ubuntu 24.04.5 LTS, X64, 2 logical processors, Release,
sequential single-threaded calculation on an isolated container host. One
warm-up precedes five samples; each run starts with empty valuation caches.
All workloads hold **50,000 bindings** across 4 books.

| Workload | Unique unit instruments | Factors / scenarios | Median | Allocations | Unit valuations | Unique Side calls | Quantity applications |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Multi-strike shared-floating swaps, book totals | 504 (24 shared `FloatingSide`s) | 24 / 49 | 1,439.58 ms | 849.60 MiB | 1,512 | 1,584 (vs 3,024 without Side sharing) | 6,048 |
| Repeated heat-rate call strips (20 exercise days), book totals | 4 | 2 / 5 | 288.76 ms | 122.45 MiB | 20 (vs 250,000 without instrument reuse) | 20 | 80 |

- **Multi-strike shared-floating swaps (`multi_strike_shared_floating_swaps`):**
  24 monthly Henry Hub `FloatingSide`s paired with 21 distinct fixed strikes per
  month (`2.00` to `3.00` in `0.05` steps) = 504 unique `FinancialSwapInstrument`s
  across 4 books (2,016 book/instrument groups). Plan preparation median is
  `186.16 ms` (`60.73 MiB`). Of 24,696 unit/scenario candidates, 1,512 execute
  and 23,184 reuse unaffected base values. Cross-instrument immutable `Side`
  sharing (D516) reduces total `Side` evaluations from **3,024** to **1,584**
  and cuts `FloatingSide` evaluations from **1,512** to **72** (a **21×**
  reduction). Validated outside timing against an independent closed-form Henry
  Hub minus strike book PV and delta oracle.
- **Repeated heat-rate call strips (`heat_rate_call_repeated_strips`):**
  4 unique 20-day daily Kirk spread-call strips (distinct heat rates and strikes,
  explicitly discounted at `0.99`) held across 50,000 signed trades in 4 books
  (16 book/instrument groups), shocked on power and fuel curves (2 factors, 5
  scenarios) under `exact_rational_portfolio_repricing_v1`. Plan preparation
  median is `201.94 ms` (`59.24 MiB`). Unit instrument reuse reduces Kirk strip
  valuations from **250,000** to **20** (49,996 repeated instrument references).
  Validated outside timing against an independent 20-day Kirk spread-call book
  oracle for base, power up/down and fuel up/down shocks.
- Same-host reference measurements for the earlier workloads on this 2-processor
  X64 container (`2026-12-02`, Release): repeated `2,241.85 ms` (`609.31 MiB`),
  shared fan-out `4,468.55 ms` (`1,191.06 MiB`), distinct `4,091.45 ms`
  (`1,048.25 MiB`), 1-month basis `470.81 ms` (`226.99 MiB`), 24-month basis
  `10,824.64 ms` (`6,062.57 MiB`), futures `747.91 ms` (`239.33 MiB`).

These managed benchmarks do not measure database throughput, authorization,
retained-context resolution, serialization, rate/volatility shock grids,
futures variation margin, settlement PV or production capacity.
