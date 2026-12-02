import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";
const offer = {
  target: { handler: "futures", scopeId: "trade", bindingId: "binding" },
  action: "futures.margin",
  label: "Determine margin",
  occurrenceId: "occurrence",
  scheduleSettings: {
    tradeRevision: 2,
    optionProfileRevision: null,
    swapProfileId: null,
    swapProfileRevision: null,
    marginPolicyId: "margin",
    marginPolicyRevision: 4,
  },
  policyId: null,
  policyRevision: null,
};
const data = {
  recordedCloseId: "close",
  policies: [
    {
      id: "action",
      revision: 3,
      action: "futures.margin",
      mode: "automatic",
      from_at: "2026-01-01T00:00:00Z",
      until_at: "2027-01-01T00:00:00Z",
    },
  ],
  scheduling: {
    operation: "lifecycle_action_v1",
    knowledge: [
      {
        value: "current_knowledge_at_execution_v1",
        label: "Latest certified knowledge when the task runs",
      },
    ],
    settings: [
      {
        value: "source_known_exact_action_settings_v1",
        label: "Require the saved product versions",
      },
    ],
    inputs: [
      {
        value: "source_derived_only_no_cash_corrections_v1",
        label: "Use source facts; stop for extra input",
      },
    ],
    timeZone: "UTC",
    misfire: "run_once",
    overlap: "forbid",
    maximumTimeoutSeconds: 30,
    maximumAttempts: 3,
    maximumNameLength: 80,
  },
};
const settle = () => new Promise((r) => setTimeout(r, 35));
async function mount(evaluate, value = data) {
  await evaluate(
    `(async()=>{const {mountLifecycleSchedule}=await import('/lifecycle-scheduling.js');window.sent=[];window.errors=[];window.live=true;window.view=mountLifecycleSchedule(document.querySelector('#host'),${JSON.stringify(value)},${JSON.stringify(offer)},{api:async(path,body)=>({candidates:[{instant:body.localTime.startsWith('2026-11-15')?'2026-11-15T15:00:00Z':'2026-11-16T15:00:00Z',offset:'-06:00'}]}),act:async work=>{try{await work();}catch(e){errors.push(String(e));}},queue:async(path,body)=>sent.push({path,body}),current:()=>live,zone:()=> 'America/Chicago',changed(){}});window.field=label=>Array.from(document.querySelectorAll('label')).find(l=>l.firstChild.textContent===label)?.querySelector('input,select');})()`,
  );
  await settle();
}
async function fill(evaluate) {
  await evaluate(
    `(()=>{for(const [label,value] of [['Task name','Synthetic scheduled final'],['Action policy',JSON.stringify(['action',3])],['Run at','2026-11-15T09:00:00'],['Stop trying at','2026-11-16T09:00:00'],['Knowledge','current_knowledge_at_execution_v1'],['Product settings','source_known_exact_action_settings_v1'],['Action inputs','source_derived_only_no_cash_corrections_v1'],['Execution timeout (seconds)','30'],['Maximum attempts','2']])field(label).value=value;})()`,
  );
}
test(
  "a lifecycle task submits explicit saved product versions and local execution times without observed financial inputs",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<div id="host"></div>', async (evaluate) => {
      await mount(evaluate);
      await fill(evaluate);
      await evaluate("document.querySelector('form').requestSubmit()");
      await settle();
      const sent = await evaluate("sent");
      assert.equal(sent.length, 1);
      assert.equal(sent[0].path, "jobs/lifecycle/create");
      assert.deepEqual(sent[0].body.definition, {
        closeId: "close",
        target: offer.target,
        action: offer.action,
        occurrenceId: "occurrence",
        policyId: "action",
        policyRevision: 3,
        knowledgePolicy: data.scheduling.knowledge[0].value,
        settingsPolicy: data.scheduling.settings[0].value,
        inputPolicy: data.scheduling.inputs[0].value,
        settings: offer.scheduleSettings,
      });
      assert.equal(sent[0].body.schedule.dueAt, "2026-11-15T15:00:00Z");
      assert.equal(sent[0].body.schedule.expiresAt, "2026-11-16T15:00:00Z");
      assert.equal(sent[0].body.schedule.intervalSeconds, null);
      assert.equal(sent[0].body.schedule.profileId, null);
      assert.equal(sent[0].body.schedule.profileVersion, null);
      assert.equal(Object.hasOwn(sent[0].body.definition, "selection"), false);
      assert.match(
        await evaluate("document.querySelector('#host').textContent"),
        /America\/Chicago/,
      );
    }),
);
test(
  "task scheduling requires a recorded close and does not choose execution policies for the user",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<div id="host"></div>', async (evaluate) => {
      await mount(evaluate, { ...data, recordedCloseId: null });
      assert.equal(
        await evaluate("document.querySelectorAll('form').length"),
        0,
      );
      assert.match(
        await evaluate("document.querySelector('#host').textContent"),
        /Record.*close/i,
      );
      await mount(evaluate);
      assert.equal(await evaluate("field('Knowledge').value"), "");
      assert.equal(await evaluate("field('Product settings').value"), "");
      assert.equal(await evaluate("field('Action inputs').value"), "");
      assert.equal(await evaluate("field('Maximum attempts').value"), "");
    }),
);
