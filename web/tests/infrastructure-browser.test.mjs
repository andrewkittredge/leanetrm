import test from "node:test";
import assert from "node:assert/strict";
import { readFileSync, writeFileSync } from "node:fs";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";

const settings = { skip: !browserAvailable, timeout: browserTestTimeout };
const assets =
  '<meta name="viewport" content="width=device-width, initial-scale=1"><link rel="stylesheet" href="/app.css">';
const page =
  assets +
  '<section id="jobs-page"><div id="jobs-worker-pool"></div><div id="jobs-infra-log"></div><div id="nodes"></div><div id="details" hidden></div></section>';
const node = {
  clusterId: "synthetic-cluster",
  id: "synthetic-node",
  version: 12,
  name: "Synthetic worker",
  role: "worker",
  state: "ready",
  availability: "active",
  cpuNano: 2000000000,
  memoryBytes: 4294967296,
  observedAt: "2026-11-30T15:00:00Z",
  stale: false,
  actions: [],
};
const pool = {
  clusterId: "synthetic-cluster",
  maximum: 2,
  desired: 1,
  observed: 1,
  observedAt: "2026-11-30T15:00:00Z",
  generation: 4,
  diagnostic: null,
  canScale: true,
  tasks: [
    {
      id: "synthetic-task",
      node: "Synthetic worker",
      engine: "synthetic-engine",
      seen: "2026-11-30T15:00:00Z",
      state: "idle",
    },
  ],
};
const workload = {
  jobId: "11111111-1111-1111-1111-111111111111",
  kind: "monte_carlo",
  attempt: 1,
  startedAt: "2026-11-30T15:00:00Z",
  scenarioCount: 8192,
  shocks: null,
  run: null,
  selectedTradeCount: null,
  bookCount: 2,
  booksTruncated: false,
  books: [
    { id: "book-a", name: "Synthetic power" },
    { id: "book-b", name: "Synthetic gas <scope>" },
  ],
};

test(
  "node workload graphic opens authorized retained scope and clears it when no longer disclosed",
  settings,
  () =>
    withBrowserPage(page, async (evaluate) => {
      await evaluate(
        `(async()=>{const {setupWorkerPool}=await import('/worker-pool-view.js');window.pool=${JSON.stringify(pool)};pool.tasks[0]={...pool.tasks[0],state:'busy',workload:${JSON.stringify(workload)}};window.view=setupWorkerPool({identity:()=>'actor',instant:v=>v,busy:()=>false,act:async w=>w(),scale:async()=>{},api:async()=>null});view.show(pool,false);})()`,
      );
      assert.match(
        await evaluate(
          "document.querySelector('.infra-workload-map').textContent",
        ),
        /Synthetic worker.*Monte Carlo.*8,192.*2 books/s,
      );
      assert.equal(
        await evaluate(
          "document.querySelectorAll('.infra-workload-map progress').length",
        ),
        0,
        "requested work is not a fabricated completion percentage",
      );
      await evaluate(
        "document.querySelector('.infra-workload-map button').click()",
      );
      assert.match(
        await evaluate(
          "document.querySelector('.infra-worker-detail').textContent",
        ),
        /All eligible holdings in the admitted books/,
      );
      assert.equal(
        await evaluate(
          "document.querySelector('.infra-worker-detail a').getAttribute('href')",
        ),
        "#risk/job/" + workload.jobId,
      );
      assert.equal(
        await evaluate(
          "document.querySelectorAll('.infra-worker-detail tbody tr').length",
        ),
        2,
      );
      assert.match(
        await evaluate(
          "document.querySelector('.infra-worker-detail tbody').textContent",
        ),
        /Synthetic gas <scope>/,
      );
      await evaluate("pool.tasks[0].workload=null;view.show(pool,false)");
      assert.doesNotMatch(
        await evaluate(
          "document.querySelector('#jobs-worker-pool').textContent",
        ),
        /Synthetic power|8,192/,
      );
      assert.match(
        await evaluate(
          "document.querySelector('.infra-workload-map').textContent",
        ),
        /Scope unavailable/,
      );
      await evaluate('pool.tasks[0].state="stale";view.show(pool,false)');
      assert.match(
        await evaluate(
          "document.querySelector('.infra-workload-map').textContent",
        ),
        /Heartbeat stale/,
      );
      await evaluate("view.clear()");
    }),
);

test(
  "a node without management actions still opens details and explains the control boundary",
  settings,
  () =>
    withBrowserPage(page, async (evaluate) => {
      await evaluate(
        `(async()=>{const {setupInfrastructure}=await import('/infrastructure-view.js');window.commands=[];window.view=setupInfrastructure(document.querySelector('#nodes'),document.querySelector('#details'),{identity:()=>'actor',instant:v=>v,busy:()=>false,act:async w=>w(),mutate:async(...args)=>commands.push(args)});view.show([${JSON.stringify(node)}]);})()`,
      );
      assert.match(
        await evaluate(
          "document.querySelector('#nodes tbody tr td:last-child').textContent",
        ),
        /View details.*No controls available/,
      );
      await evaluate("document.querySelector('#nodes tbody button').click()");
      assert.match(
        await evaluate("document.querySelector('#details').textContent"),
        /Synthetic worker/,
      );
      assert.match(
        await evaluate("document.querySelector('#details').textContent"),
        /installation operator/i,
      );
      assert.match(
        await evaluate("document.querySelector('#details').textContent"),
        /uptime.*not collected/i,
      );
      assert.deepEqual(await evaluate("commands"), []);
      await evaluate(
        `view.show([{...${JSON.stringify(node)},actions:['pause','drain']}]);Array.from(document.querySelectorAll('#nodes tbody button')).find(b=>b.textContent==='Pause scheduling').click()`,
      );
      assert.deepEqual(await evaluate("commands"), [
        [
          "infrastructure/availability",
          {
            clusterId: "synthetic-cluster",
            nodeId: "synthetic-node",
            expectedVersion: 12,
            availability: "pause",
          },
        ],
      ]);
      await evaluate("view.clear()");
      assert.equal(
        await evaluate("document.querySelector('#details').textContent"),
        "",
      );
    }),
);

test(
  "worker console uses filterable literal log records, refreshes, and clears on loss of access",
  settings,
  () =>
    withBrowserPage(page, async (evaluate) => {
      await evaluate(
        `(async()=>{const {setupWorkerPool}=await import('/worker-pool-view.js');window.calls=[];window.pool=${JSON.stringify(pool)};window.view=setupWorkerPool({identity:()=>'actor',instant:v=>v,busy:()=>false,act:async w=>{window.action=w();await action;},scale:async()=>{},api:async path=>{calls.push(path);return [{id:2,source:'synthetic-task',message:'completed <img src=x onerror=alert(1)>',at:'2026-11-30T15:01:00Z'},{id:1,source:'synthetic-task',message:'claimed synthetic run',at:'2026-11-30T15:00:00Z'}];}});view.show(pool,true);})()`,
      );
      assert.match(
        await evaluate(
          "document.querySelector('#jobs-worker-pool table').textContent",
        ),
        /Synthetic worker/,
      );
      await evaluate(
        "Array.from(document.querySelectorAll('#jobs-worker-pool button')).find(b=>b.textContent==='Worker app logs').click();action",
      );
      assert.equal(
        await evaluate(
          "document.querySelectorAll('#jobs-infra-log tbody tr').length",
        ),
        2,
      );
      assert.equal(
        await evaluate(
          "document.querySelectorAll('#jobs-infra-log img').length",
        ),
        0,
      );
      await evaluate(
        "{const search=document.querySelector('#jobs-infra-log input[type=search]');search.value='completed';search.dispatchEvent(new Event('input'));}",
      );
      assert.equal(
        await evaluate(
          "document.querySelectorAll('#jobs-infra-log tbody tr:not([hidden])').length",
        ),
        1,
      );
      await evaluate(
        "Array.from(document.querySelectorAll('#jobs-infra-log button')).find(b=>b.textContent==='Refresh logs').click();action",
      );
      assert.deepEqual(await evaluate("calls"), [
        "infrastructure/logs/worker",
        "infrastructure/logs/worker",
      ]);
      await evaluate("view.show(pool,false)");
      assert.equal(
        await evaluate("document.querySelector('#jobs-infra-log').textContent"),
        "",
      );
      assert.equal(
        await evaluate(
          "Array.from(document.querySelectorAll('#jobs-worker-pool button')).some(b=>b.textContent==='Worker app logs')",
        ),
        false,
      );
      await evaluate("view.clear()");
    }),
);

test(
  "closing the console fences a delayed response and a failed refresh removes old log records",
  settings,
  () =>
    withBrowserPage(page, async (evaluate) => {
      await evaluate(
        `(async()=>{const {setupWorkerPool}=await import('/worker-pool-view.js');window.mode='pending';window.view=setupWorkerPool({identity:()=>'actor',instant:v=>v,busy:()=>false,act:async w=>{window.action=w().catch(()=>{});await action;},scale:async()=>{},api:async()=>{const records=[{id:1,source:'task',message:'obsolete log',at:'2026-11-30T15:00:00Z'}];if(mode==='pending')return new Promise(resolve=>window.release=()=>resolve(records));if(mode==='ready')return records;throw Error('denied');}});view.show(${JSON.stringify(pool)},true);Array.from(document.querySelectorAll('#jobs-worker-pool button')).find(b=>b.textContent==='Worker app logs').click();})()`,
      );
      await evaluate(
        "Array.from(document.querySelectorAll('#jobs-infra-log button')).find(b=>b.textContent==='Close console').click();release();action",
      );
      assert.equal(
        await evaluate("document.querySelector('#jobs-infra-log').textContent"),
        "",
      );
      await evaluate(
        "mode='ready';Array.from(document.querySelectorAll('#jobs-worker-pool button')).find(b=>b.textContent==='Node events').click();action",
      );
      assert.match(
        await evaluate("document.querySelector('#jobs-infra-log').textContent"),
        /obsolete log/,
      );
      await evaluate(
        "mode='denied';Array.from(document.querySelectorAll('#jobs-infra-log button')).find(b=>b.textContent==='Refresh logs').click();action",
      );
      assert.match(
        await evaluate("document.querySelector('#jobs-infra-log').textContent"),
        /Logs unavailable/,
      );
      assert.equal(
        await evaluate(
          "document.querySelectorAll('#jobs-infra-log tbody tr').length",
        ),
        0,
      );
      await evaluate("view.clear()");
    }),
);

test(
  "a delayed diagnostic read cannot disclose messages after the account changes",
  settings,
  () =>
    withBrowserPage(page, async (evaluate) => {
      await evaluate(
        `(async()=>{const {setupWorkerPool}=await import('/worker-pool-view.js');window.actor='first';window.view=setupWorkerPool({identity:()=>actor,instant:v=>v,busy:()=>false,act:async w=>{window.action=w();await action;},scale:async()=>{},api:async()=>new Promise(resolve=>window.release=()=>resolve([{id:1,source:'task',message:'first account diagnostic',at:'2026-11-30T15:00:00Z'}]))});view.show(${JSON.stringify(pool)},true);Array.from(document.querySelectorAll('#jobs-worker-pool button')).find(b=>b.textContent==='Worker app logs').click();})()`,
      );
      await evaluate("actor='second';release();action");
      assert.doesNotMatch(
        await evaluate("document.querySelector('#jobs-infra-log').textContent"),
        /first account diagnostic/,
      );
      await evaluate("view.clear()");
    }),
);

test(
  "a focused console button does not stop status refresh or permission revocation",
  settings,
  () =>
    withBrowserPage(page, async (evaluate) => {
      await evaluate(
        `(async()=>{const {setupWorkerPool}=await import('/worker-pool-view.js');window.polls=[];window.setTimeout=callback=>{polls.push(callback);return polls.length;};window.calls=[];window.view=setupWorkerPool({identity:()=>'actor',instant:v=>v,busy:()=>false,act:async w=>{window.action=w();await action;},scale:async()=>{},api:async path=>{calls.push(path);return path==='infrastructure/pool'?{pool:${JSON.stringify(pool)},canReadLogs:false}:[{id:1,source:'task',message:'private diagnostic',at:'2026-11-30T15:00:00Z'}];}});view.show(${JSON.stringify(pool)},true);})()`,
      );
      await evaluate(
        "{const button=Array.from(document.querySelectorAll('#jobs-worker-pool button')).find(b=>b.textContent==='Worker app logs');button.focus();button.click();}action",
      );
      await evaluate("polls.shift()()");
      // The callback dispatches its asynchronous status request before returning.
      await evaluate("Promise.resolve()");
      assert.ok((await evaluate("calls")).includes("infrastructure/pool"));
      assert.equal(
        await evaluate("document.querySelector('#jobs-infra-log').textContent"),
        "",
      );
      await evaluate("view.clear()");
    }),
);

test(
  "worker details and keyboard focus follow the same task across refreshed observations",
  settings,
  () =>
    withBrowserPage(page, async (evaluate) => {
      await evaluate(
        `(async()=>{const {setupWorkerPool}=await import('/worker-pool-view.js');window.pool=${JSON.stringify(pool)};window.view=setupWorkerPool({identity:()=>'actor',instant:v=>v,busy:()=>false,act:async w=>w(),scale:async()=>{},api:async()=>({pool,canReadLogs:true})});view.show(pool,true);const row=document.querySelector('#jobs-worker-pool tbody tr');row.focus();row.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true}));})()`,
      );
      for (const [state, label] of [
        ["busy", "Busy"],
        ["draining", "Draining"],
      ]) {
        await evaluate(
          `pool={...pool,tasks:[{...pool.tasks[0],state:${JSON.stringify(state)}}]};view.show(pool,true)`,
        );
        assert.equal(
          await evaluate(
            "document.querySelector('.infra-worker-detail').hidden",
          ),
          false,
        );
        assert.match(
          await evaluate(
            "document.querySelector('.infra-worker-detail').textContent",
          ),
          new RegExp(label),
        );
        assert.equal(
          await evaluate(
            "document.activeElement===document.querySelector('#jobs-worker-pool tbody tr')",
          ),
          true,
        );
      }
      await evaluate("view.show({...pool,tasks:[]},true)");
      assert.equal(
        await evaluate("document.querySelector('.infra-worker-detail').hidden"),
        true,
      );
      await evaluate("view.clear()");
    }),
);

const source = readFileSync(
  new URL("../src/index.html", import.meta.url),
  "utf8",
);
const jobsPage =
  assets +
  source
    .slice(
      source.indexOf('<section id="jobs-page"'),
      source.indexOf('<section id="no-access-page"'),
    )
    .replace('id="jobs-page" hidden', 'id="jobs-page"');
const job = {
  id: "job-one",
  name: "Synthetic daily readiness",
  operation: "worker_check",
  state: "completed",
  version: 2,
  dueAt: "2026-11-30T15:00:00Z",
  expiresAt: "2026-11-30T16:00:00Z",
  intervalSeconds: null,
  timeZone: "UTC",
  misfire: "run_once",
  overlap: "forbid",
  timeoutSeconds: 30,
  maximumAttempts: 1,
  profileId: null,
  profileVersion: null,
  profileName: null,
  canEdit: false,
  editReason: "Completed jobs retain read-only terms.",
  owner: "Synthetic operator",
  mine: true,
  actions: ["run_again"],
  runs: [
    {
      id: "run-one",
      state: "completed",
      startedAt: "2026-11-30T15:00:00Z",
      attempt: 1,
      observation: "worker ready",
      errorCode: null,
    },
  ],
};
test(
  "the Jobs page connects node details, job history and the worker console",
  settings,
  () =>
    withBrowserPage(jobsPage, async (evaluate, command) => {
      const runningPool = {
        ...pool,
        desired: 2,
        observed: 2,
        tasks: [
          { ...pool.tasks[0], state: "busy", workload },
          {
            ...pool.tasks[0],
            id: "synthetic-task-two",
            node: "Synthetic worker 2",
            state: "busy",
            workload: {
              ...workload,
              kind: "sensitivities",
              scenarioCount: null,
              shocks: 6,
              run: { part: 1, parts: 2 },
            },
          },
        ],
      };
      const directory = {
        workerPool: runningPool,
        canReadWorkerLogs: true,
        page: 0,
        total: 2,
        jobs: [
          job,
          {
            ...job,
            id: "job-two",
            name: "Another synthetic job",
            runs: [
              {
                ...job.runs[0],
                id: "run-two",
                observation: "other job details",
              },
            ],
          },
        ],
        collectionJobs: {
          page: 0,
          total: 0,
          jobs: [],
          settings: {
            minimumDayOffset: -31,
            maximumDayOffset: -1,
            maximumNameLength: 80,
          },
        },
        profiles: [],
        canCreate: true,
        manageAll: true,
        observedAt: node.observedAt,
        infrastructure: {
          state: "configured",
          observedAt: node.observedAt,
          nodes: [
            node,
            {
              ...node,
              id: "manager",
              name: "Synthetic manager",
              role: "manager",
            },
          ],
          commands: [],
        },
      };
      await evaluate(
        `(async()=>{const {setupJobs}=await import('/jobs-view.js');window.directory=${JSON.stringify(directory)};window.view=setupJobs({api:async path=>path.startsWith('jobs?')?directory:[{id:1,source:'synthetic-task',message:'completed synthetic run',at:'2026-11-30T15:00:00Z'}],act:async w=>{window.action=w();await action;},busy:()=>false,identity:()=>'actor',instant:v=>v,zone:()=>'UTC',contextReady:()=>true});await view.load();})()`,
      );
      await evaluate(
        "document.querySelector('#jobs-table button[aria-label=\"View run history for Synthetic daily readiness\"]').click()",
      );
      assert.match(
        await evaluate("document.querySelector('#job-history').textContent"),
        /Worker Ready/,
      );
      assert.doesNotMatch(
        await evaluate("document.querySelector('#job-history').textContent"),
        /other job details/,
      );
      await evaluate(
        "document.querySelector('#jobs-nodes tbody button').click()",
      );
      assert.equal(
        await evaluate("document.querySelector('#jobs-node-details').hidden"),
        false,
      );
      await evaluate(
        "Array.from(document.querySelectorAll('#jobs-worker-pool button')).find(b=>b.textContent==='Worker app logs').click();action",
      );
      assert.match(
        await evaluate("document.querySelector('#jobs-infra-log').textContent"),
        /completed synthetic run/,
      );
      await command("Emulation.setDeviceMetricsOverride", {
        width: 1280,
        height: 1000,
        deviceScaleFactor: 1,
        mobile: false,
      });
      await evaluate(
        "document.querySelector('#jobs-pool-card').scrollIntoView()",
      );
      if (process.env.INFRASTRUCTURE_SCREENSHOT) {
        const shot = await command("Page.captureScreenshot", { format: "png" });
        writeFileSync(
          process.env.INFRASTRUCTURE_SCREENSHOT,
          Buffer.from(shot.data, "base64"),
        );
      }
      await command("Emulation.setDeviceMetricsOverride", {
        width: 390,
        height: 844,
        deviceScaleFactor: 1,
        mobile: true,
      });
      assert.equal(
        await evaluate("window.innerWidth"),
        390,
        "the responsive check uses a narrow layout viewport",
      );
      assert.equal(
        await evaluate(
          "document.documentElement.scrollWidth<=window.innerWidth",
        ),
        true,
        "narrow layouts keep table scrolling inside the card",
      );
      if (process.env.INFRASTRUCTURE_SCREENSHOT) {
        await evaluate(
          "document.querySelector('#jobs-pool-card').scrollIntoView()",
        );
        const shot = await command("Page.captureScreenshot", { format: "png" });
        writeFileSync(
          process.env.INFRASTRUCTURE_SCREENSHOT.replace(".png", "-mobile.png"),
          Buffer.from(shot.data, "base64"),
        );
      }
      await evaluate(
        "directory.jobs[0]={...directory.jobs[0],name:'Close sweep futures.margin',runs:[{...directory.jobs[0].runs[0],state:'cancellation_requested',observation:'worker_ready'}]};view.load()",
      );
      await evaluate(
        "document.querySelector('#jobs-table button[aria-label^=\"View run history for\"]').click()",
      );
      assert.match(
        await evaluate("document.querySelector('#job-history h3').textContent"),
        /Futures margin/,
      );
      assert.doesNotMatch(
        await evaluate("document.querySelector('#job-history').textContent"),
        /futures\.margin|cancellation_requested|worker_ready/,
      );
      assert.match(
        await evaluate(
          "document.querySelector('#job-history tbody').textContent",
        ),
        /Cancellation requested.*Worker Ready/,
      );
      await evaluate("view.reset()");
      assert.equal(
        await evaluate("document.querySelector('#jobs-infra-log').textContent"),
        "",
      );
      assert.equal(
        await evaluate("document.querySelector('#job-history').textContent"),
        "",
      );
    }),
);
