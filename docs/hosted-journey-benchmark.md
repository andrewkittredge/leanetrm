# Hosted login and Blotter diagnostics

`tools/benchmark_hosted_journey.mjs` measures an explicitly requested hosted
observation in a fresh, owned browser profile. Supply the exact HTTPS origin,
an installed Chromium executable and an existing private output directory:

```sh
node tools/benchmark_hosted_journey.mjs https://workspace.example \
  "$CHROME_BIN" /path/to/private-results --allow-hosted-readonly
```

Sign in manually in its window. The runner opens Blotter immediately after the
application's workspace-ready mark, then opens up to three available curves and
each offered booking form. It does not enter trade terms or submit bookings.
The login clock starts at the observed login POST; credential-entry time is
excluded. Every fresh-session measurement needs a fresh sign-in. Authenticated
reloads are a different workload.

The report separates login/startup, navigation, first booked facts, stream
completion and full-grid painting. Grid completion requires the exact keys
independently received in the complete stream, a visible rendered row, the same
pricing context and two animation frames without replacement or staleness.
The in-page paint timestamp is captured before debugger response processing.
Forms wait for their selected product or displayed failure, visible fields and
finite initial reads. The runner leaves only its own unbooked diagnostic drafts
when a form's initial choices raise the application's discard confirmation.
Curve checks separately report chart paint and the remaining finite reads,
including date choices. Settled measurements include a 500-ms request-quiet
interval and two animation frames; grid paint excludes that stability interval.
Curve checks require a visible canvas and contract rows; these
structural checks do not replace visual review of plot meaning or styling.

`hosted-journey.json` contains request paths, durations, wire/decoded bytes,
asynchronous operation timings, long tasks, counts of positions and unique
contracts, and available server work counters. It excludes passwords, cookies,
raw response bodies, trade identities, prices and curve names. Keep output and
browser-control files outside the public repository. Bind any comparison to
the actual serving commit/image, selected workload and external API memory/CPU
samples; do not infer server memory from browser memory or trade count alone.

This is a fresh browser cache against a running server, not a cold-server test
or latency distribution. Report failed or incomplete navigation separately.
An intercepted required read invalidates that observation; it is a diagnostic
configuration failure rather than a hosted latency sample.

The diagnostic page admits sign-in and explicitly listed reads. Unexpected web
popups and workers are paused before execution. Installed extension workers and
the browser's own address-bar UI are outside this application request guard;
this is not an isolation boundary for installed extensions. The existing owned
synthetic-preview harness retains its separate ownership requirements.

Optional `--inspect` requires an interactive terminal and keeps the guarded browser open for up to 30 minutes after
the automatic run, including a failed run. Send `finish` on its stdin to finish
inspection and remove the owned browser/profile. During diagnosis, `reload-policy`
reloads the local named-read policy after its source has been checked; blocked
requests still remain in the report and invalidate that sample. Interrupts also
stop the owned process group before deleting its temporary profile. A cleanup
failure retains the profile and reports the failure.

Focused local checks use isolated synthetic pages and no hosted account:

```sh
node --test tests/browser/hosted-benchmark.test.mjs \
  tests/browser/hosted-fence.test.mjs \
  web/tests/hosted-journey-probe-browser.test.mjs
```

For a repeatable synthetic pricing comparison, run the same benchmark at each
application revision while no other qualification workload is running:

```sh
python3 tools/run_preview.py --pg-bin /path/to/postgresql-19/bin \
  --dotnet /path/to/dotnet --blotter-stage-benchmark \
  --output /path/to/private-results/stages.json
```

This creates and removes an isolated database. Its 63 positions comprise eight
futures, 24 financial/heat-rate swaps, five short PPAs and 26 distinct three-Side
gas contracts. Gas has two 31-day physical schedules and one fixed payment per
contract. Five measured workspace/stream pairs follow warm-up at one retained
close and one base scenario; every stream must match the complete workspace
exactly. Independent gas cash arithmetic checks each total. The report includes
unique contracts, exposed evaluated-work counters, sampled API RSS, artifact
hashes, environment, futures catalog latency and observed stage-arrival intervals.
Those intervals include data preparation and transfer, and are not CPU profiles.
The default local run has no OS memory or CPU cap; capped qualification must
record its separate container limits and memory/OOM evidence.
