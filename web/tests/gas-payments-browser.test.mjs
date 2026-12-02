import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";
// A binding that governs gas days before 11 February: its January occurrence is held whole, its February one for 10 days,
// and a later binding holds the rest of February's occurrence. Held days, the split and the total are the backend's (D489).
const view = {
  tradeId: "trade",
  bindingId: "kept",
  expectedRevision: 2,
  bindings: 2,
  coverageFrom: null,
  coverageTo: "2021-02-11",
  canWrite: true,
  occurrences: [
    {
      slot: 1,
      code: "payment",
      role: "consideration",
      occurrence: 0,
      deliveryFrom: "2021-01-01",
      deliveryTo: "2021-02-01",
      paymentAt: "2021-02-02T00:00:00Z",
      currency: "usd",
      minorUnits: 2,
      recorded: "-100",
      heldFrom: "2021-01-01",
      heldTo: "2021-02-01",
      heldDays: 31,
      crossing: [],
    },
    {
      slot: 1,
      code: "payment",
      role: "consideration",
      occurrence: 1,
      deliveryFrom: "2021-02-01",
      deliveryTo: "2021-03-01",
      paymentAt: "2021-03-02T00:00:00Z",
      currency: "usd",
      minorUnits: 2,
      recorded: null,
      heldFrom: "2021-02-01",
      heldTo: "2021-02-11",
      heldDays: 10,
      crossing: [
        {
          bindingId: "later",
          coverageFrom: "2021-02-11",
          coverageTo: null,
          slot: 1,
          occurrence: 0,
          deliveryFrom: "2021-02-11",
          deliveryTo: "2021-03-01",
          heldFrom: "2021-02-11",
          heldTo: "2021-03-01",
          heldDays: 18,
          currency: "eur",
          minorUnits: 2,
          recorded: "-50",
        },
      ],
    },
  ],
  payments: [
    {
      paymentId: "p",
      slot: 1,
      businessKey: "synthetic-earlier",
      revision: 2,
      paidAt: "2021-01-20T00:00:00Z",
      currency: "usd",
      amount: "-100",
      allocations: [{ occurrence: 0, amount: "-100" }],
    },
  ],
};
const mount = `const module=await import('/gas-payments.js');const {setupGasPayments}=module;const tick=()=>new Promise(r=>setTimeout(r,0));`;
const set = `const set=async(name,value)=>{const field=root.querySelector('[data-payments='+name+']');field.value=value;field.dispatchEvent(new Event('change',{bubbles:true}));await tick();};`;
// The backend's answers: a suggested split and the reviewed total, deliberately not what the panel could derive itself.
const answers = `const answers={'gas/payments/read':${JSON.stringify(view)},'gas/payments/split':{allocations:[{occurrence:0,amount:'-311'},{occurrence:1,amount:'-99'}]}};`;

test(
  "the panel shows the backend's held days and crossing occurrences, asks it for the split and the total, and records exactly the reviewed payment",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<div id="host"></div>', async (evaluate) => {
      const result = await evaluate(`(async()=>{${mount}${answers}
  const calls=[],queued=[];let total={currency:'usd',amount:'-410',allocated:'-400',balanced:false};
  const api=async(path,body)=>{calls.push({path,body});return path==='time/inspect'?{candidates:[{instant:'2021-02-12T00:00:00+00:00',offset:'-06:00'}]}:path==='gas/payments/review'?total:answers[path];};
  const workflow={busy:()=>false,pending:()=>undefined,queue:async command=>{queued.push(command);},changed(){}};
  window.panel=setupGasPayments(document.querySelector('#host'),{api,context:()=>({snapshotId:'frame',knowledgeMode:'current'}),tradeId:'trade',bindingId:'kept',actor:()=> 'operator',zone:()=> 'America/Chicago',workflow});await tick();
  const root=document.querySelector('.gas-payments');${set}
  await set('slot','1');
  const labels=[...root.querySelectorAll('[data-payments=allocations] label')].map(l=>l.textContent);
  await set('key','synthetic-remittance');await set('paid','2021-02-11T18:00');await set('amount','-410');
  root.querySelector('[data-payments=split]').click();await tick();
  const suggested=[...root.querySelectorAll('input[data-occurrence]')].map(i=>i.value);
  // A suggestion is only a starting point: the stated allocation is what is reviewed and recorded.
  root.querySelector('input[data-occurrence="1"]').value='-100';root.querySelector('input[data-occurrence="0"]').value='-300';
  root.querySelector('form').requestSubmit();await tick();
  // An allocation the backend does not find equal to the amount is not offered for recording.
  const unbalanced={sum:root.querySelector('[data-payments=sum]').textContent,confirm:root.querySelector('[data-payments=confirm]').hidden};
  root.querySelector('input[data-occurrence="1"]').value='-110';total={...total,allocated:'-410',balanced:true};
  root.querySelector('form').requestSubmit();await tick();
  const review=root.querySelector('[data-payments=reviewed]').textContent,sum=root.querySelector('[data-payments=sum]').textContent;
  // An edit after the review withdraws it: nothing is sent until it is reviewed again.
  await set('amount','-411');const withdrawn=root.querySelector('[data-payments=confirm]').hidden;root.querySelector('[data-payments=confirm]').click();await tick();const sentEarly=queued.length;
  await set('amount','-410');
  // A refresh keeps the allocation typed for an occurrence the payment still has.
  await window.panel.refresh(false);const kept=[...root.querySelectorAll('input[data-occurrence]')].map(i=>i.value);
  root.querySelector('form').requestSubmit();await tick();
  root.querySelector('[data-payments=confirm]').click();await tick();
  return {calls:calls.filter(c=>c.path.startsWith('gas/payments/')&&c.path!=='gas/payments/read'),inspections:calls.filter(c=>c.path==='time/inspect'),read:calls[0],labels,suggested,unbalanced,review,sum,withdrawn,sentEarly,kept,queued,exported:Object.keys(module).sort(),
   scope:root.querySelector('[data-payments=scope]').textContent,
   occurrences:[...root.querySelectorAll('[data-payments=occurrences] tbody tr')].map(r=>[...r.cells].map(c=>c.textContent.trim())),
   crossing:[...root.querySelectorAll('[data-payments=crossing] tbody tr')].map(r=>[...r.cells].map(c=>c.textContent.trim())),
   payments:[...root.querySelectorAll('[data-payments=payments] tbody tr')].map(r=>[...r.cells].map(c=>c.textContent.trim()))};
 })()`);
      const context = { snapshotId: "frame", knowledgeMode: "current" };
      assert.deepEqual(result.read, {
        path: "gas/payments/read",
        body: { context, tradeId: "trade", bindingId: "kept" },
      });
      assert.deepEqual(result.inspections, [
        {
          path: "time/inspect",
          body: { localTime: "2021-02-11T18:00", timeZone: "America/Chicago" },
        },
      ]);
      // The panel computes nothing: it exports only its setup.
      assert.deepEqual(result.exported, ["setupGasPayments"]);
      assert.match(
        result.scope,
        /2 periods; this binding governs its first gas days before 2021-02-11/,
      );
      assert.deepEqual(
        result.labels.map((l) => l.replace(/\s+/g, " ")),
        [
          "Occurrence 0 · gas days 2021-01-01 to 2021-02-01 · 31 held",
          "Occurrence 1 · gas days 2021-02-01 to 2021-03-01 · 10 held",
        ],
      );
      assert.deepEqual(result.calls[0], {
        path: "gas/payments/split",
        body: {
          context,
          tradeId: "trade",
          bindingId: "kept",
          expectedRevision: 2,
          slot: 1,
          amount: "-410",
          occurrences: [0, 1],
        },
      });
      assert.deepEqual(result.suggested, ["-311", "-99"]);
      assert.deepEqual(result.calls[1], {
        path: "gas/payments/review",
        body: {
          context,
          tradeId: "trade",
          bindingId: "kept",
          expectedRevision: 2,
          slot: 1,
          amount: "-410",
          allocations: [
            { occurrence: 0, amount: "-300" },
            { occurrence: 1, amount: "-100" },
          ],
        },
      });
      assert.deepEqual(result.unbalanced, {
        sum: "Allocated -400 of -410 usd",
        confirm: true,
      });
      assert.match(result.review, /Occurrence 0: -300\nOccurrence 1: -110/);
      assert.equal(result.sum, "Allocated -410 of -410 usd");
      assert.match(result.review, /Feb 11, 2021, 6:00 PM CST/);
      assert.equal(result.occurrences[0][5], "Feb 2, 2021");
      assert.match(result.payments[0][3], /Jan 19, 2021, 6:00 PM CST/);
      assert.equal(result.withdrawn, true);
      assert.equal(result.sentEarly, 0);
      assert.deepEqual(result.kept, ["-300", "-110"]);
      assert.equal(result.queued.length, 1);
      const sent = result.queued[0];
      assert.equal(sent.path, "gas/payments/record");
      assert.equal(sent.label, "Gas payment");
      assert.match(sent.operationId, /^[0-9a-f-]{36}$/);
      assert.deepEqual(sent.body, {
        context,
        tradeId: "trade",
        bindingId: "kept",
        expectedRevision: 2,
        slot: 1,
        businessKey: "synthetic-remittance",
        paidAt: "2021-02-12T00:00:00Z",
        currency: "usd",
        amount: "-410",
        allocations: [
          { occurrence: 0, amount: "-300" },
          { occurrence: 1, amount: "-110" },
        ],
      });
      assert.deepEqual(
        result.occurrences.map((r) => [r[0], r[1], r[4], r[7]]),
        [
          ["Payment", "0", "31", "-100"],
          ["Payment", "1", "10", ""],
        ],
      );
      // Another binding's figures carry their own currency.
      assert.deepEqual(
        result.crossing.map((r) => [r[0], r[1], r[2], r[3], r[6], r[7], r[8]]),
        [["Payment", "1", "gas days from 2021-02-11", "0", "18", "eur", "-50"]],
      );
      assert.deepEqual(
        result.payments.map((r) => [r[1], r[2], r[4], r[6]]),
        [["synthetic-earlier", "2", "-100", "0: -100"]],
      );
    }),
);

test(
  "a split the backend refuses leaves the inputs as typed and says why",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<div id="host"></div>', async (evaluate) => {
      const result = await evaluate(`(async()=>{${mount}${answers}
  const api=async path=>{if(path==='gas/payments/split')throw Error('State an exact amount in the currency and choose occurrences this binding holds.');return answers[path];};
  const workflow={busy:()=>false,pending:()=>undefined,queue:async()=>{},changed(){}};
  setupGasPayments(document.querySelector('#host'),{api,context:()=>({}),tradeId:'trade',bindingId:'kept',actor:()=> 'operator',zone:()=> 'UTC',workflow});await tick();
  const root=document.querySelector('.gas-payments');${set}
  await set('slot','1');await set('amount','-1.005');root.querySelector('input[data-occurrence="0"]').value='-1';
  root.querySelector('[data-payments=split]').click();await tick();
  return {inputs:[...root.querySelectorAll('input[data-occurrence]')].map(i=>i.value),message:root.querySelector('[data-payments=message]').textContent};
 })()`);
      assert.deepEqual(result.inputs, ["-1", ""]);
      assert.match(result.message, /exact amount/);
    }),
);

test(
  "a read-only context records nothing",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<div id="host"></div>', async (evaluate) => {
      const result = await evaluate(`(async()=>{${mount}
  const api=async()=>(${JSON.stringify({ ...view, canWrite: false })}),workflow={busy:()=>false,pending:()=>undefined,queue:async()=>{throw Error('queued');},changed(){}};
  setupGasPayments(document.querySelector('#host'),{api,context:()=>({}),tradeId:'trade',bindingId:'kept',actor:()=> 'operator',zone:()=> 'America/Chicago',workflow});await tick();
  const root=document.querySelector('.gas-payments');
  return {message:root.querySelector('[data-payments=message]').textContent,disabled:[...root.querySelectorAll('form input,form select,form button')].every(c=>c.disabled)};
 })()`);
      assert.equal(result.message, "Payments are read only in this context.");
      assert.equal(result.disabled, true);
    }),
);

test(
  "equal readable payment names stay distinct and record the selected slot",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<div id="host"></div>', async (evaluate) => {
      const result = await evaluate(`(async()=>{${mount}
 const data=${JSON.stringify(view)};data.occurrences=[{...data.occurrences[0],code:'purchase_payment'},{...data.occurrences[0],slot:2,code:'test_purchase_payment'}];
 const queued=[],workflow={busy:()=>false,pending:()=>undefined,queue:async command=>queued.push(command),changed(){}};
 const panel=setupGasPayments(document.querySelector('#host'),{api:async(path,body)=>path==='time/inspect'?{candidates:[{instant:'2027-01-01T00:00:00Z',offset:'+00:00'}]}:path==='gas/payments/review'?{currency:'usd',amount:body.amount,allocated:'-10',balanced:true}:data,context:()=>({snapshotId:'frame'}),tradeId:'trade',bindingId:'kept',actor:()=> 'operator',zone:()=> 'UTC',workflow});await tick();
 const root=document.querySelector('.gas-payments');${set}
 const choices=[...root.querySelector('[data-payments=slot]').options].slice(1).map(o=>[o.value,o.textContent]);
 await set('slot','2');await set('key','remittance');await set('paid','2027-01-01T00:00');await set('amount','-10');root.querySelector('input[data-occurrence]').value='-10';root.querySelector('form').requestSubmit();await tick();
 const review=root.querySelector('[data-payments=reviewed]').textContent,rows=root.querySelector('[data-payments=occurrences]').textContent;
 root.querySelector('[data-payments=confirm]').click();await tick();panel.destroy();return {choices,review,rows,slot:queued[0].body.slot};
 })()`);
      assert.deepEqual(result.choices, [
        ["1", "Choice 1 · Purchase Payment"],
        ["2", "Choice 2 · Purchase Payment"],
      ]);
      assert.match(result.review, /Choice 2 · Purchase Payment/);
      assert.match(result.rows, /Choice 1 · Purchase Payment/);
      assert.match(result.rows, /Choice 2 · Purchase Payment/);
      assert.doesNotMatch(result.review + result.rows, /purchase_payment/);
      assert.equal(result.slot, 2);
    }),
);

test(
  "late time resolution and payment totals cannot review changed terms, context, profile zone or actor",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<div id="host"></div>', async (evaluate) => {
      const result = await evaluate(`(async()=>{${mount}
  const outcomes=[];
  for(const stage of ['time/inspect','gas/payments/review'])for(const change of ['amount','context','zone','actor','unavailableContext']){
   let release,zone='America/Chicago',actor='operator',context={snapshotId:'frame'};const queued=[],calls=[];
   const api=async(path,body)=>{calls.push(path);if(path===stage)await new Promise(r=>release=r);return path==='time/inspect'?{candidates:[{instant:'2021-02-12T00:00:00+00:00',offset:'-06:00'}]}:path==='gas/payments/review'?{currency:'usd',amount:'-10',allocated:'-10',balanced:true}:${JSON.stringify(view)};};
   const workflow={busy:()=>false,pending:()=>undefined,queue:async command=>queued.push(command),changed(){}};
   const panel=setupGasPayments(document.querySelector('#host'),{api,context:()=>{if(!context)throw Error('Apply the edited header context first');return context;},tradeId:'trade',bindingId:'kept',actor:()=>actor,zone:()=>zone,workflow});await tick();
   const root=document.querySelector('.gas-payments');${set}
   await set('slot','1');await set('key','synthetic-remittance');await set('paid','2021-02-11T18:00');await set('amount','-10');root.querySelector('input[data-occurrence]').value='-10';
   const submission=root.querySelector('form').onsubmit(new Event('submit',{cancelable:true}));await tick();if(!release)throw Error('The expected asynchronous boundary was not reached');
   if(change==='amount')await set('amount','-11');else if(change==='context')context={snapshotId:'other'};else if(change==='zone')zone='Asia/Tokyo';else if(change==='unavailableContext')context=undefined;else actor='other';
   release();await submission;root.querySelector('[data-payments=confirm]').click();await tick();
   outcomes.push({stage,change,hidden:root.querySelector('[data-payments=confirm]').hidden,sent:queued.length,reviewCalls:calls.filter(p=>p==='gas/payments/review').length});panel.destroy();
  }
  return outcomes;
 })()`);
      for (const outcome of result) {
        assert.equal(outcome.hidden, true, JSON.stringify(outcome));
        assert.equal(outcome.sent, 0);
        assert.equal(
          outcome.reviewCalls,
          outcome.stage === "time/inspect" ? 0 : 1,
        );
      }
    }),
);
