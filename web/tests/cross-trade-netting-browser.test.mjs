import test from "node:test";
import assert from "node:assert/strict";
import { writeFile } from "node:fs/promises";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";
const currency = {
  revision: { catalogId: "reference", revisionId: "currency-v1" },
  code: "usd",
};
const agreement = {
  id: "agreement",
  revision: 1,
  name: "Synthetic bilateral swaps",
  evidence: "Eligible trades under the synthetic payment agreement.",
  from_at: "2021-01-01T00:00:00Z",
  until_at: "2022-01-01T00:00:00Z",
  active: true,
  source_id: "source",
};
const directory = {
  agreements: [agreement],
  sources: [
    { id: "source", code: "synthetic_cash", name: "Synthetic cash feed" },
  ],
  trades: [
    {
      trade_id: "trade-a",
      revision: 1,
      reference_number: "TR-000021",
      book_name: "Power portfolio",
    },
    {
      trade_id: "trade-b",
      revision: 1,
      reference_number: "TR-000022",
      book_name: "Hedge portfolio",
    },
  ],
};
const state = {
  agreement,
  versions: [
    { tradeId: "trade-a", revision: 1, version: 2 },
    { tradeId: "trade-b", revision: 1, version: 3 },
  ],
  obligations: [
    {
      tradeId: "trade-a",
      determinationId: "fixed",
      amount: "-300",
      outstanding: "-300",
      dueAt: "2021-03-18T00:00:00Z",
      membershipOrdinal: 0,
      deliveryFrom: "2021-01-01",
      deliveryTo: "2021-02-01",
      currency,
    },
    {
      tradeId: "trade-b",
      determinationId: "floating",
      amount: "350",
      outstanding: "350",
      dueAt: "2021-03-18T00:00:00Z",
      membershipOrdinal: 0,
      deliveryFrom: "2021-01-01",
      deliveryTo: "2021-02-01",
      currency,
    },
  ],
  payments: [],
};
const settle = () => new Promise((r) => setTimeout(r, 50));
async function mount(
  evaluate,
  { historical = false, permissions = true } = {},
) {
  await evaluate(
    `(async()=>{if(!document.querySelector('link[href="/vendor/tabulator.css"]')){const style=document.createElement('link');style.rel='stylesheet';style.href='/vendor/tabulator.css';style.dataset.gridStyles='';document.head.insertBefore(style,document.querySelector('link[href="/app.css"]'));}const {mountCrossTradeNetting}=await import('/cross-trade-netting.js');window.view=${JSON.stringify(state)};window.directory=${JSON.stringify(directory)};window.calls=[];window.errors=[];window.uncertain=false;window.commits=0;window.failRead=false;window.historical=${historical};window.actor='operator';window.context={snapshotId:'snapshot',knowledgeMode:'current',contextId:null};window.api=async(path,body)=>{calls.push({path,body:structuredClone(body)});if(path==='swaps/netting/read'&&failRead)throw Error('Refresh unavailable');if(path==='swaps/netting/read')return body.agreementId?structuredClone({...view,agreement:directory.agreements.find(a=>a.id===body.agreementId)}):structuredClone(directory);if(path==='time/inspect')return {candidates:[{instant:'2021-03-20T08:00:00Z',offset:'+00:00'}]};if(path==='swaps/netting/preview')return {previewHash:'a'.repeat(64),kind:body.kind,grossPaid:'-300',grossReceived:'350',netCash:'50',applications:[{tradeId:'trade-a',determinationId:'fixed',change:body.kind==='reverse'?'300':'-300',outstandingBefore:body.kind==='reverse'?'0':'-300',outstandingAfter:body.kind==='reverse'?'-300':'0'},{tradeId:'trade-b',determinationId:'floating',change:body.kind==='reverse'?'-350':'350',outstandingBefore:body.kind==='reverse'?'0':'350',outstandingAfter:body.kind==='reverse'?'350':'0'}]};if(path==='swaps/netting/record'){if(uncertain)throw Error('Connection interrupted');return {operationId:body.operationId,paymentId:'root',revision:1};}if(path==='swaps/netting/status')return {found:false};throw Error(path);};window.mount=()=>window.desk=mountCrossTradeNetting(document.querySelector('#host'),{api,identity:()=>actor,context:()=>context,historical:()=>historical,zone:()=> 'UTC',permission:()=>${permissions},changed(){},committed(){commits++;},current:()=>true});mount();})()`,
  );
  await waitFor(
    evaluate,
    `!!document.querySelector('[data-netting-table="agreements"] .tabulator-row[data-row-key]')`,
  );
  await settle();
}
async function edit(evaluate) {
  await openRow(evaluate, "agreements", "agreement");
  await evaluate("document.querySelector('[data-netting=record]').click()");
  await evaluate(
    `(()=>{const form=document.querySelector('[data-netting=form]');const field=name=>[...form.querySelectorAll('label')].find(l=>l.firstChild.textContent===name).querySelector('input');field('Observed net amount').value='50';field('Source reference').value='Synthetic receipt 001';field('Settlement evidence').value='Synthetic payment evidence';form.querySelector('[type=datetime-local]').value='2021-03-20T08:00:00';[...form.querySelectorAll('label')].find(l=>l.firstChild.textContent==='Settlement currency').querySelector('select').selectedIndex=1;for(const [i,row] of [...form.querySelectorAll('.netting-allocation')].entries()){row.querySelector('[type=checkbox]').checked=true;row.querySelector('input:last-child').value=i?'350':'-300';}form.requestSubmit();})()`,
  );
  await settle();
}
test(
  "cross-trade review retains explicit strings, exact owners, immutable retry and allocation lineage",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<link rel="stylesheet" href="/app.css"><main id="host" style="max-width:1180px;margin:30px auto"></main>',
      async (evaluate, command) => {
        await mount(evaluate);
        await edit(evaluate);
        const request = await evaluate(
          "calls.find(c=>c.path==='swaps/netting/preview').body",
        );
        assert.equal(request.details.amount, "50");
        assert.deepEqual(request.details.allocations, [
          { tradeId: "trade-a", determinationId: "fixed", amount: "-300" },
          { tradeId: "trade-b", determinationId: "floating", amount: "350" },
        ]);
        assert.deepEqual(request.details.versions, state.versions);
        assert.equal(
          request.context.convention,
          "independent_side_financial_swap_v2",
        );
        assert.match(
          await evaluate(
            "document.querySelector('[data-netting-review]').textContent",
          ),
          /50 USD.*Gross paid -300.*Gross received 350/s,
        );
        if (process.env.NETTING_SCREENSHOT) {
          await command("Emulation.setDeviceMetricsOverride", {
            width: 1440,
            height: 1250,
            deviceScaleFactor: 1,
            mobile: false,
          });
          const shot = await command("Page.captureScreenshot", {
            format: "png",
            captureBeyondViewport: true,
          });
          await writeFile(
            process.env.NETTING_SCREENSHOT,
            Buffer.from(shot.data, "base64"),
          );
        }
        if (process.env.NETTING_MOBILE_SCREENSHOT) {
          await command("Emulation.setDeviceMetricsOverride", {
            width: 390,
            height: 1000,
            deviceScaleFactor: 1,
            mobile: false,
          });
          const shot = await command("Page.captureScreenshot", {
            format: "png",
            captureBeyondViewport: true,
          });
          await writeFile(
            process.env.NETTING_MOBILE_SCREENSHOT,
            Buffer.from(shot.data, "base64"),
          );
          assert.equal(
            await evaluate(
              "document.documentElement.scrollWidth<=window.innerWidth",
            ),
            true,
          );
        }
        await evaluate(
          "uncertain=true;document.querySelector('[data-netting=commit]').click()",
        );
        await settle();
        const first = await evaluate(
          "calls.find(c=>c.path==='swaps/netting/record').body",
        );
        assert.equal(first.previewHash, "a".repeat(64));
        assert.equal(await evaluate("desk.edited()"), true);
        await evaluate("desk.dispose();mount()");
        await settle();
        await evaluate(
          "uncertain=false;[...document.querySelectorAll('button')].find(b=>b.textContent==='Retry original request').click()",
        );
        await settle();
        const retry = await evaluate(
          "calls.filter(c=>c.path==='swaps/netting/record').at(-1).body",
        );
        assert.deepEqual(retry, first);
        assert.equal(await evaluate("desk.edited()"), false);
      },
    ),
);
test(
  "editing invalidates review and retained views disable writes while allowing history navigation",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<main id="host"></main>', async (evaluate) => {
      await mount(evaluate);
      await edit(evaluate);
      await evaluate(
        "document.querySelector('[data-netting=form] input').dispatchEvent(new Event('input',{bubbles:true}))",
      );
      assert.equal(
        await evaluate("!!document.querySelector('[data-netting=commit]')"),
        false,
      );
      await evaluate("desk.dispose()");
      await mount(evaluate, { historical: true });
      await openRow(evaluate, "agreements", "agreement");
      assert.equal(
        await evaluate(
          "document.querySelector('[data-netting=record]').disabled",
        ),
        true,
      );
      assert.equal(
        await evaluate("document.querySelector('[data-netting=new]').hidden"),
        true,
      );
      assert.match(
        await evaluate(
          "document.querySelector('.netting-message').textContent",
        ),
        /Historical/,
      );
    }),
);
test(
  "late preview cannot restore review after a user switches context",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<main id="host"></main>', async (evaluate) => {
      await mount(evaluate);
      await evaluate(
        "const base=api;api=async(path,body)=>{if(path==='swaps/netting/preview')return new Promise(r=>window.resolvePreview=r);return base(path,body)};desk.dispose();mount()",
      );
      await settle();
      await edit(evaluate);
      await evaluate(
        "context={...context,snapshotId:'different'};resolvePreview({previewHash:'b'.repeat(64),netCash:'50',kind:'record'})",
      );
      await settle();
      assert.equal(
        await evaluate("!!document.querySelector('[data-netting=commit]')"),
        false,
      );
    }),
);

test(
  "uncertain request survives denied storage and remount; committed cash invalidates caches even when refresh fails",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<main id="host"></main>', async (evaluate) => {
      await mount(evaluate);
      await evaluate(
        "Storage.prototype.setItem=()=>{throw Error('Storage denied')};Storage.prototype.getItem=()=>{throw Error('Storage denied')}",
      );
      await edit(evaluate);
      await evaluate(
        "uncertain=true;document.querySelector('[data-netting=commit]').click()",
      );
      await settle();
      const first = await evaluate(
        "calls.find(c=>c.path==='swaps/netting/record').body",
      );
      await evaluate("desk.dispose();mount()");
      await settle();
      assert.equal(await evaluate("desk.edited()"), true);
      await evaluate(
        "uncertain=false;failRead=true;[...document.querySelectorAll('button')].find(b=>b.textContent==='Retry original request').click()",
      );
      await settle();
      assert.deepEqual(
        await evaluate(
          "calls.filter(c=>c.path==='swaps/netting/record').at(-1).body",
        ),
        first,
      );
      assert.equal(await evaluate("commits"), 1);
    }),
);

test(
  "reversal review displays every backend-derived gross restoration",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<main id="host"></main>', async (evaluate) => {
      await mount(evaluate);
      await evaluate(
        `view.payments=[{id:'payment',agreementRevision:1,reference:'Synthetic original',observedAt:'2021-03-20T08:00:00Z',amount:'50',currency:${JSON.stringify(currency)},events:[{revision:1,kind:'record',effectiveAt:'2021-03-20T08:00:00Z',evidence:'Synthetic original',allocations:[{tradeId:'trade-a',determinationId:'fixed',amount:'-300'},{tradeId:'trade-b',determinationId:'floating',amount:'350'}]}]}]`,
      );
      await openRow(evaluate, "agreements", "agreement");
      await openRow(evaluate, "settlements", "payment");
      await evaluate(
        "[...document.querySelectorAll('button')].find(b=>b.textContent==='Reverse settlement').click()",
      );
      await settle();
      await evaluate(
        "const f=document.querySelector('form');f.querySelector('[type=datetime-local]').value='2021-03-20T09:00:00';[...f.querySelectorAll('label')].find(l=>l.firstChild.textContent==='Settlement evidence').querySelector('input').value='Synthetic reversal';f.requestSubmit()",
      );
      await settle();
      const body = await evaluate(
        "calls.find(c=>c.path==='swaps/netting/preview').body",
      );
      assert.deepEqual(body.details.allocations, []);
      const text = await evaluate(
        "document.querySelector('[data-netting-review]').textContent",
      );
      assert.match(
        text,
        /Outstanding before.*Outstanding after.*TR-000021.*300.*-300.*TR-000022.*-350.*350/s,
      );
    }),
);

test(
  "a confirmed payment invalidates its actor financial caches after the editor is closed",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<main id="host"></main>', async (evaluate) => {
      await mount(evaluate);
      await evaluate(
        "const originalApi=api;api=async(path,body)=>path==='swaps/netting/record'?new Promise(resolve=>{window.finishRecord=()=>resolve({operationId:body.operationId,paymentId:'root',revision:1})}):originalApi(path,body);desk.dispose();mount()",
      );
      await settle();
      await edit(evaluate);
      await evaluate("document.querySelector('[data-netting=commit]').click()");
      await settle();
      await evaluate("desk.dispose();finishRecord()");
      await settle();
      assert.equal(await evaluate("commits"), 1);
    }),
);

test(
  "incomplete financial review cannot become a zero-cash confirmation",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<main id="host"></main>', async (evaluate) => {
      await mount(evaluate);
      await evaluate(
        "const originalApi=api;api=async(path,body)=>path==='swaps/netting/preview'?{previewHash:'a'.repeat(64),kind:'record'}:originalApi(path,body);desk.dispose();mount()",
      );
      await settle();
      await edit(evaluate);
      assert.equal(
        await evaluate("!!document.querySelector('[data-netting=commit]')"),
        false,
      );
    }),
);

const payment = {
  id: "payment",
  agreementRevision: 1,
  reference: "Synthetic receipt 001",
  observedAt: "2021-03-20T08:00:00Z",
  amount: "50",
  currency,
  events: [
    {
      revision: 1,
      kind: "record",
      effectiveAt: "2021-03-20T08:00:00Z",
      evidence: "Synthetic receipt evidence",
      allocations: [
        { tradeId: "trade-a", determinationId: "fixed", amount: "-300" },
        { tradeId: "trade-b", determinationId: "floating", amount: "350" },
      ],
    },
  ],
};
const tableRow = (table, key) =>
  `[data-netting-table="${table}"] .tabulator-row[data-row-key='${key}']`;
async function waitFor(evaluate, expression) {
  for (let i = 0; i < 150; i++) {
    if (await evaluate(expression)) return;
    await new Promise((r) => setTimeout(r, 20));
  }
  throw Error("Missing UI state: " + expression);
}
async function openRow(evaluate, table, key) {
  const selector = tableRow(table, key);
  await waitFor(
    evaluate,
    `!!document.querySelector(${JSON.stringify(selector)})`,
  );
  await evaluate(`document.querySelector(${JSON.stringify(selector)}).click()`);
  await settle();
}
async function search(evaluate, table, text) {
  await evaluate(
    `(()=>{const input=document.querySelector('[data-netting-table="${table}"] .table-search');input.value=${JSON.stringify(text)};input.dispatchEvent(new Event('input',{bubbles:true}));})()`,
  );
  await settle();
}

test(
  "shared netting tables filter exact rows and open agreement, obligation and payment details",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<link rel="stylesheet" href="/vendor/tabulator.css"><link rel="stylesheet" href="/app.css"><main id="host"></main>',
      async (evaluate, command) => {
        await mount(evaluate);
        await evaluate(
          `desk.dispose();directory.agreements.push({...directory.agreements[0],id:'withdrawn',name:'Synthetic retired agreement',active:false});view.payments=[${JSON.stringify(payment)},{...${JSON.stringify(payment)},id:'other-payment',reference:'Other receipt',amount:'0'}];mount()`,
        );
        await waitFor(
          evaluate,
          `!!document.querySelector('[data-netting-table="agreements"] .table-search')`,
        );
        await search(evaluate, "agreements", "bilateral");
        assert.equal(
          await evaluate(
            `document.querySelector('[data-netting-table="agreements"] .table-row-count').textContent`,
          ),
          "1 of 2 rows",
        );
        await openRow(evaluate, "agreements", "agreement");
        assert.match(
          await evaluate(
            "document.querySelector('.netting-content').textContent",
          ),
          /Eligible trades under the synthetic payment agreement/,
        );
        assert.equal(
          await evaluate(
            "document.querySelectorAll('[data-netting-table] .table-search').length",
          ),
          3,
        );
        await search(evaluate, "obligations", "Hedge");
        assert.equal(
          await evaluate(
            `document.querySelector('[data-netting-table="obligations"] .table-row-count').textContent`,
          ),
          "1 of 2 rows",
        );
        await openRow(evaluate, "obligations", "floating");
        assert.match(
          await evaluate(
            "document.querySelector('[data-netting-detail=obligation]').textContent",
          ),
          /TR-000022.*floating.*350/s,
        );
        await search(evaluate, "settlements", "receipt 001");
        await openRow(evaluate, "settlements", "payment");
        assert.match(
          await evaluate(
            "document.querySelector('[data-netting-detail=settlement]').textContent",
          ),
          /Synthetic receipt 001.*50 USD.*-300.*350/s,
        );
        assert.equal(
          await evaluate(
            "!!document.querySelector('[data-netting-detail=obligation]')",
          ),
          false,
        );
        await evaluate(
          "[...document.querySelectorAll('button')].find(b=>b.textContent==='Repair allocations').click()",
        );
        await evaluate(
          "[...document.querySelectorAll('[data-netting=form] button')].find(b=>b.textContent==='Cancel').click()",
        );
        await waitFor(
          evaluate,
          `!!document.querySelector(${JSON.stringify(tableRow("settlements", "payment"))})`,
        );
        assert.equal(
          await evaluate(
            `document.querySelector('[data-netting-table="obligations"] .table-search').value`,
          ),
          "Hedge",
        );
        assert.equal(
          await evaluate(
            `document.querySelector('[data-netting-table="settlements"] .table-search').value`,
          ),
          "receipt 001",
        );
        if (process.env.NETTING_TABLE_SCREENSHOT) {
          await command("Emulation.setDeviceMetricsOverride", {
            width: 1440,
            height: 1500,
            deviceScaleFactor: 1,
            mobile: false,
          });
          await openRow(evaluate, "settlements", "payment");
          const shot = await command("Page.captureScreenshot", {
            format: "png",
            captureBeyondViewport: true,
          });
          await writeFile(
            process.env.NETTING_TABLE_SCREENSHOT,
            Buffer.from(shot.data, "base64"),
          );
        }
        await command("Emulation.setDeviceMetricsOverride", {
          width: 390,
          height: 1000,
          deviceScaleFactor: 1,
          mobile: false,
        });
        await settle();
        assert.equal(
          await evaluate(
            "document.documentElement.scrollWidth<=window.innerWidth",
          ),
          true,
        );
      },
    ),
);

test(
  "netting row selection keeps drafts and separates agreement filters",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<link rel="stylesheet" href="/vendor/tabulator.css"><main id="host"></main>',
      async (evaluate) => {
        await mount(evaluate);
        await evaluate(
          "desk.dispose();directory.agreements.push({...directory.agreements[0],id:'another',name:'Another agreement'});mount()",
        );
        await openRow(evaluate, "agreements", "agreement");
        await search(evaluate, "obligations", "Hedge");
        await evaluate(
          "document.querySelector('[data-netting=record]').click()",
        );
        await openRow(evaluate, "agreements", "another");
        assert.equal(
          await evaluate("!!document.querySelector('[data-netting=form]')"),
          true,
        );
        assert.match(
          await evaluate(
            "document.querySelector('.netting-message').textContent",
          ),
          /Finish or cancel/,
        );
        assert.equal(
          await evaluate(
            "calls.filter(c=>c.path==='swaps/netting/read'&&c.body.agreementId==='another').length",
          ),
          0,
        );
        await evaluate(
          "[...document.querySelectorAll('[data-netting=form] button')].find(b=>b.textContent==='Cancel').click()",
        );
        await openRow(evaluate, "agreements", "another");
        assert.equal(
          await evaluate(
            `document.querySelector('[data-netting-table="obligations"] .table-search').value`,
          ),
          "",
        );
        await openRow(evaluate, "agreements", "agreement");
        assert.equal(
          await evaluate(
            `document.querySelector('[data-netting-table="obligations"] .table-search').value`,
          ),
          "Hedge",
        );
        await evaluate(
          `document.querySelector(${JSON.stringify(tableRow("obligations", "floating"))}).dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true}))`,
        );
        await waitFor(
          evaluate,
          "!!document.querySelector('[data-netting-detail=obligation]')",
        );
      },
    ),
);

test(
  "large netting tables page rows and retained allocation history opens exact detail",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<link rel="stylesheet" href="/vendor/tabulator.css"><link rel="stylesheet" href="/app.css"><main id="host"></main>',
      async (evaluate) => {
        await mount(evaluate);
        await evaluate(
          `desk.dispose();directory.agreements=Array.from({length:30},(_,i)=>({...directory.agreements[0],id:'agreement-'+i,name:'Synthetic agreement '+String(i).padStart(2,'0')}));view.payments=[${JSON.stringify(payment)}];mount()`,
        );
        await waitFor(
          evaluate,
          `!!document.querySelector('[data-netting-table="agreements"] .tabulator-page[data-page="next"]')`,
        );
        await evaluate(
          `document.querySelector('[data-netting-table="agreements"] .tabulator-page[data-page="next"]').click()`,
        );
        await openRow(evaluate, "agreements", "agreement-29");
        await openRow(evaluate, "settlements", "payment");
        await waitFor(
          evaluate,
          `!!document.querySelector('[data-netting-table="history"] .table-search')`,
        );
        await search(evaluate, "history", "Hedge");
        await openRow(
          evaluate,
          "history",
          JSON.stringify([1, "trade-b", "floating"]),
        );
        assert.match(
          await evaluate(
            "document.querySelector('[data-netting-allocation-detail]').textContent",
          ),
          /Synthetic receipt evidence.*TR-000022.*floating.*350 USD/s,
        );
      },
    ),
);

test(
  "netting dates sort chronologically without losing submillisecond precision or row identity",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<link rel="stylesheet" href="/vendor/tabulator.css"><main id="host"></main>',
      async (evaluate) => {
        await mount(evaluate);
        await evaluate(
          "desk.dispose();directory.agreements=[{...directory.agreements[0],id:'april',name:'April agreement',from_at:'2021-04-01T00:00:00Z'},{...directory.agreements[0],id:'january',name:'January agreement',from_at:'2021-01-01T00:00:00Z'}];view.obligations[0].dueAt='2021-03-18T00:00:00.0000001Z';view.obligations[1].dueAt='2021-03-18T00:00:00+00:00';mount()",
        );
        const sort = async (table, column) => {
          await waitFor(
            evaluate,
            `!!document.querySelector('[data-netting-table="${table}"] .tabulator-col[tabulator-field="c${column}"]')`,
          );
          await evaluate(
            `document.querySelector('[data-netting-table="${table}"] .tabulator-col[tabulator-field="c${column}"]').click()`,
          );
          await settle();
        };
        await sort("agreements", 3);
        assert.deepEqual(
          await evaluate(
            `Array.from(document.querySelectorAll('[data-netting-table="agreements"] .tabulator-row[data-row-key]')).map(r=>r.dataset.rowKey)`,
          ),
          ["january", "april"],
        );
        await openRow(evaluate, "agreements", "january");
        assert.match(
          await evaluate(
            "document.querySelector('.netting-content h3').textContent",
          ),
          /January/,
        );
        await sort("obligations", 4);
        assert.deepEqual(
          await evaluate(
            `Array.from(document.querySelectorAll('[data-netting-table="obligations"] .tabulator-row[data-row-key]')).map(r=>r.dataset.rowKey)`,
          ),
          ["floating", "fixed"],
        );
        await openRow(evaluate, "obligations", "floating");
        assert.match(
          await evaluate(
            "document.querySelector('[data-netting-detail=obligation]').textContent",
          ),
          /TR-000022/,
        );
      },
    ),
);

for (const outcome of ["accepted", "unknown", "rejected"])
  test(
    "late old " + outcome + " reply preserves a newer pending request",
    { skip: !browserAvailable, timeout: browserTestTimeout },
    () =>
      withBrowserPage('<main id="host"></main>', async (evaluate) => {
        await mount(evaluate);
        await evaluate(
          `const originalApi=api;window.sent=[];api=async(path,body)=>{if(path==='swaps/netting/record'){sent.push(structuredClone(body));calls.push({path,body:structuredClone(body)});if(sent.length===1)return new Promise((resolve,reject)=>window.finishOld=()=>${outcome === "accepted" ? "resolve({operationId:body.operationId,paymentId:'first',revision:1})" : outcome === "unknown" ? "reject(Error('Delayed connection failure'))" : "reject(Object.assign(Error('Delayed refusal'),{code:'netting_stale_preview'}))"});throw Error('Second request outcome unknown');}if(path==='swaps/netting/status')return {operationId:sent[0].operationId,paymentId:'first',revision:1};return originalApi(path,body)};desk.dispose();mount()`,
        );
        await settle();
        await edit(evaluate);
        await evaluate(
          "document.querySelector('[data-netting=commit]').click()",
        );
        await settle();
        await evaluate("desk.dispose();mount()");
        await settle();
        await evaluate(
          "[...document.querySelectorAll('button')].find(b=>b.textContent==='Check outcome').click()",
        );
        await settle();
        assert.equal(await evaluate("desk.edited()"), false);
        await edit(evaluate);
        await evaluate(
          "document.querySelector('[data-netting=commit]').click()",
        );
        await settle();
        assert.equal(await evaluate("desk.edited()"), true);
        const second = await evaluate("sent[1].operationId");
        assert.equal(
          await evaluate(
            "JSON.parse(sessionStorage.getItem('cross-trade-netting:operator')).operationId",
          ),
          second,
        );
        await evaluate("finishOld()");
        await settle();
        assert.equal(await evaluate("commits"), outcome === "accepted" ? 2 : 1);
        assert.equal(
          await evaluate(
            "JSON.parse(sessionStorage.getItem('cross-trade-netting:operator'))?.operationId",
          ),
          second,
        );
        await evaluate("desk.dispose();mount()");
        await settle();
        assert.equal(await evaluate("desk.edited()"), true);
      }),
  );
