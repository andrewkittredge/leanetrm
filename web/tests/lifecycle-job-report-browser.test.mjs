import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";
const report = {
  job: { id: "job", name: "Synthetic margin task", state: "completed" },
  close: {
    id: "close",
    name: "Synthetic close",
    at: "2026-11-02T15:00:00Z",
    businessDate: "2026-11-02",
  },
  definition: {
    action: "futures.margin",
    target: { handler: "futures", scopeId: "trade", bindingId: "binding" },
    policyId: "policy",
    policyRevision: 3,
    settings: {
      tradeRevision: 2,
      marginPolicyId: "margin",
      marginPolicyRevision: 4,
    },
  },
  results: [
    {
      runId: "run",
      sourceContextId: "context",
      knownAt: "2026-11-03T12:00:00Z",
      mode: "review",
      recordedAt: "2026-11-03T12:00:01Z",
      proposal: {
        request: {
          target: {
            handler: "futures",
            scopeId: "trade",
            bindingId: "binding",
          },
        },
        review: { details: { amount: "10" } },
      },
      outcome: null,
    },
  ],
};
const settle = () => new Promise((r) => setTimeout(r, 40));
test(
  "lifecycle task details show the retained review and source while execution stays in the shared Lifecycle workspace",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<section id="host"></section>', async (evaluate) => {
      await evaluate(
        `(async()=>{const {setupLifecycleJobReport}=await import('/lifecycle-job-report.js');window.writes=[];window.opened=0;window.identity='actor';window.view=setupLifecycleJobReport(document.querySelector('#host'),{api:async(path,body)=>{writes.push({path,body});return ${JSON.stringify(report)};},identity:()=>identity,instant:value=>'local '+value,busy:()=>false,act:async work=>work(),openLifecycle:async()=>{opened++;}});await view.load('job');})()`,
      );
      await settle();
      const text = await evaluate(
        "document.querySelector('#host').textContent",
      );
      assert.match(text, /Synthetic margin task/);
      assert.match(text, /Review required/);
      assert.match(text, /known as of.*local 2026-11-03T12:00:00Z/i);
      await evaluate(
        "Array.from(document.querySelectorAll('button')).find(b=>b.textContent==='Open Lifecycle').click()",
      );
      await settle();
      assert.equal(await evaluate("opened"), 1);
      assert.deepEqual(
        (await evaluate("writes")).map((w) => w.path),
        ["jobs/lifecycle/job"],
      );
    }),
);
test(
  "late task results cannot cross an actor switch",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<section id="host"></section>', async (evaluate) => {
      await evaluate(
        `(async()=>{const {setupLifecycleJobReport}=await import('/lifecycle-job-report.js');window.identity='first';window.view=setupLifecycleJobReport(document.querySelector('#host'),{api:()=>new Promise(resolve=>window.release=()=>resolve(${JSON.stringify(report)})),identity:()=>identity,instant:v=>v,busy:()=>false,act:async work=>work()});window.reading=view.load('job');})()`,
      );
      await settle();
      await evaluate("identity='second';view.reset();release()");
      await evaluate("reading");
      assert.equal(
        await evaluate("document.querySelector('#host').textContent"),
        "",
      );
    }),
);
test(
  "gas scope reports distinguish assessed pages from executed cash without a financial close",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<section id="host"></section>', async (evaluate) => {
      const gas = {
        job: { id: "job", name: "Synthetic gas scope", state: "active" },
        close: null,
        definition: {
          kind: "gas_billing_scope",
          source: { mode: "automatic", from: "2021-01-01", to: "2021-02-01" },
        },
        scope: {
          counts: { ready: 2, waiting_for_final: 4, needs_correction: 1 },
          executed: 1,
          proposals: 0,
          childJobs: 2,
          scanSourceRunId: "source",
          completedSourceRunId: null,
        },
        results: [
          {
            ...report.results[0],
            mode: "discovery",
            proposal: null,
            outcome: {
              state: "partial_assessment",
              dispatched: 2,
              backpressure: false,
              page: { hasMore: true, items: [] },
            },
          },
        ],
      };
      await evaluate(
        `(async()=>{const {setupLifecycleJobReport}=await import('/lifecycle-job-report.js');window.view=setupLifecycleJobReport(document.querySelector('#host'),{api:async()=>(${JSON.stringify(gas)}),identity:()=>'actor',instant:v=>v,busy:()=>false,act:async w=>w()});await view.load('job');})()`,
      );
      const text = await evaluate(
        "document.querySelector('#host').textContent",
      );
      assert.match(text, /Scan in progress/);
      assert.match(text, /Executed bills: 1/);
      assert.match(text, /waiting for final: 4/i);
      assert.doesNotMatch(text, /Executed under the saved policy/);
    }),
);
test(
  "close sweep reports show readable session, task and dispatch reasons without changing the retained reply",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<section id="host"></section>', async (evaluate) => {
      const reasons = [
        "owner_quota",
        "dispatch_limit",
        "lifecycle_schedule_settings",
        "lifecycle_schedule_source",
        "lifecycle_profile_revision",
        "lifecycle_swap_occurrence",
      ];
      const sweep = {
        job: { id: "job", name: "Close sweep futures.margin", state: "active" },
        close: null,
        definition: { kind: "lifecycle_close_sweep" },
        results: [],
        sweep: {
          source: {
            session: "synthetic_close",
            from: "2026-10-01",
            to: "2026-12-01",
            actions: ["futures.margin"],
            physicalDelivery: false,
          },
          sweptThrough: null,
          inProgress: "close",
          scans: [
            {
              closeId: "close",
              businessDate: "2026-11-02",
              items: 6,
              dispatched: 0,
              backpressure: true,
              recordedAt: "2026-11-02T18:00:00Z",
              dispatch: reasons.map((reason, i) => ({
                action: "futures.margin",
                tradeId: "trade" + i,
                bindingId: "binding" + i,
                occurrenceId: "occurrence" + i,
                assessment: "ready",
                state: i < 2 ? "deferred" : "refused",
                reason,
                jobId: null,
              })),
            },
          ],
        },
      };
      await evaluate(`(async()=>{const {setupLifecycleJobReport}=await import('/lifecycle-job-report.js');window.reply=${JSON.stringify(sweep)};
  const view=setupLifecycleJobReport(document.querySelector('#host'),{api:async()=>reply,identity:()=>'actor',instant:v=>v,busy:()=>false,act:async w=>w()});await view.load('job');})()`);
      const text = await evaluate(
        "document.querySelector('#host').textContent",
      );
      assert.match(text, /Close sweep · Futures margin/);
      assert.match(text, /session Synthetic Close/);
      for (const label of [
        "Job limit reached",
        "Page dispatch limit reached",
        "Lifecycle settings need review",
        "Lifecycle source needs review",
        "Lifecycle configuration needs review",
        "Swap period needs review",
      ])
        assert.ok(text.includes(label), label);
      assert.doesNotMatch(
        text,
        /synthetic_close|futures\.margin|owner_quota|dispatch_limit|lifecycle_schedule_|lifecycle_profile_revision|lifecycle_swap_occurrence/,
      );
      assert.deepEqual(await evaluate("reply"), sweep);
    }),
);
