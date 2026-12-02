import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";
import { gasDeliveryFixture } from "./physical-delivery-fixture.mjs";
const fact = {
  tradeId: "trade",
  bindingId: "instrument",
  revision: 1,
  tradeReference: "TR-000001",
  bookId: "book",
  book: "Synthetic book",
  instrumentType: "physical_gas",
  marketLabel: "Synthetic gas",
  deliveryFrom: "2021-01-01",
  deliveryTo: "2021-01-03",
  bookedQuantity: null,
  bookedUnit: null,
};
const facts = {
  context: {
    contextId: "certificate",
    effectiveOn: "2021-01-15",
    knownAt: "2026-11-05T00:00:00Z",
  },
  asOf: "2021-01-15T08:00:00Z",
  positions: [fact],
  total: 1,
  nextOffset: null,
};
test(
  "an unconfirmed request names the desk whose deliveries it belongs to",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="host"></div><div id="editor-shelf"></div>',
      async (evaluate) => {
        const r =
          await evaluate(`(async()=>{const {setupPhysicalOperations}=await import('/physical-operations.js');let actor='reader';const page=setupPhysicalOperations(document.querySelector('#host'),{api:async()=>({}),act:async f=>f(),busy:()=>false,identity:()=>actor,context:()=>({}),zone:()=> 'UTC',permission:()=>true,changed(){}});
  const held=path=>{actor='actor-'+path;sessionStorage.setItem('physical-operations-request:'+actor,JSON.stringify({path,operationId:'synthetic-operation',body:{}}));return page.pendingDesk();};
  return [page.pendingDesk(),held('gas/operations/record'),held('gas/billing/determine'),held('gas/bills/issue'),held('crude/operations/receipt')];})()`);
        assert.deepEqual(r, [null, "gas", "gas", "gas", "crude"]);
      },
    ),
);
test(
  "the directory is read for the desk the page is shown under",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="host"></div><div id="editor-shelf"></div>',
      async (evaluate) => {
        const r = await evaluate(
          `(async()=>{const {setupPhysicalOperations}=await import('/physical-operations.js');const calls=[];let shown='crude';const context={snapshotId:'explicit-financial-close',convention:'trading_workspace_v1',knowledgeMode:'current'};const api=async(path,body)=>{calls.push({path,body});if(path==='physical/operations/directory')return {context:{contextId:'synthetic-context'},asOf:'2032-03-14T00:00:00Z',positions:[],total:0,nextOffset:null};throw Error('Unexpected '+path)};const page=setupPhysicalOperations(document.querySelector('#host'),{api,act:async f=>f(),busy:()=>false,identity:()=> 'operator',context:()=>context,zone:()=> 'UTC',permission:()=>true,changed(){},desk:()=>shown});await page.load();shown='lng';await page.load();return calls.map(call=>[call.path,call.body.desk]);})()`,
        );
        assert.deepEqual(r, [
          ["physical/operations/directory", "crude"],
          ["physical/operations/directory", "lng"],
        ]);
      },
    ),
);
test(
  "native delivery navigation refuses another visible revision instead of choosing it",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="host"></div><div id="editor-shelf"></div>',
      async (evaluate) => {
        const r = await evaluate(
          `(async()=>{const {setupPhysicalOperations}=await import('/physical-operations.js');const calls=[];const context={snapshotId:'explicit-financial-close',convention:'trading_workspace_v1',knowledgeMode:'retained',contextId:'exact-retained-context'};const api=async(path,body)=>{calls.push({path,body});if(path==='physical/operations/directory')return ${JSON.stringify(facts)};throw Error('Another revision must not be mounted')};const desk=setupPhysicalOperations(document.querySelector('#host'),{api,act:async f=>f(),busy:()=>false,identity:()=> 'operator',context:()=>context,zone:()=> 'UTC',permission:()=>true,changed(){}});let error='';try{await desk.open({tradeId:'trade',bindingId:'instrument',revision:2,instrumentType:'physical_gas',tab:'delivery'});}catch(e){error=e.message;}return{calls,error,selected:desk.selected()??null};})()`,
        );
        assert.match(r.error, /exact.*revision|revision.*selected/i);
        assert.equal(r.selected, null);
        assert.deepEqual(r.calls, [
          {
            path: "physical/operations/directory",
            body: {
              context: {
                snapshotId: "explicit-financial-close",
                convention: "trading_workspace_v1",
                knowledgeMode: "retained",
                contextId: "exact-retained-context",
              },
              bookIds: [],
              portfolioIds: [],
              offset: 0,
              limit: 64,
            },
          },
        ]);
      },
    ),
);
test(
  "native delivery navigation opens the requested binding in the native delivery tab under the selected financial context",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="host"></div><div id="editor-shelf"></div>',
      async (evaluate) => {
        const r = await evaluate(
          `(async()=>{const {setupPhysicalOperations}=await import('/physical-operations.js');const calls=[];const context={snapshotId:'explicit-financial-close',convention:'trading_workspace_v1',knowledgeMode:'current'};const directory=${JSON.stringify({ ...facts, positions: [{ ...fact, tradeId: "another-trade", bindingId: "another-binding" }, fact], total: 2 })};const api=async(path,body)=>{calls.push({path,body});if(path==='physical/operations/directory')return directory;if(path==='gas/quantities/read')return{expectedRevision:1,rows:[],delivery:${JSON.stringify(gasDeliveryFixture({ expectedRevision: 1, rows: [] }))}};if(path==='trading/gas')return{facilityAllocations:[]};throw Error('Unexpected '+path)};const desk=setupPhysicalOperations(document.querySelector('#host'),{api,act:async f=>f(),busy:()=>false,identity:()=> 'operator',context:()=>context,zone:()=> 'UTC',permission:()=>true,changed(){}});await desk.open({tradeId:'trade',bindingId:'instrument',revision:1,instrumentType:'physical_gas',tab:'delivery'});return{calls,shown:desk.shown(),tab:document.querySelector('#physical-operations-tabs-delivery').getAttribute('aria-selected')};})()`,
        );
        assert.deepEqual(r.shown, {
          tradeId: "trade",
          bindingId: "instrument",
          revision: 1,
          instrumentType: "physical_gas",
          tab: "delivery",
          day: null,
          obligationId: null,
          stage: null,
        });
        assert.equal(r.tab, "true");
        assert.deepEqual(
          r.calls.map((call) => call.path),
          [
            "physical/operations/directory",
            "gas/quantities/read",
            "trading/gas",
          ],
        );
        assert.ok(
          r.calls.every(
            (call) =>
              call.body.context.snapshotId === "explicit-financial-close",
          ),
        );
        assert.equal(
          r.calls[1].body.context.convention,
          "physical_gas_fixed_quantity_v4",
        );
        // Each binding of an amended trade is a row of its own: the delivery tab reads the days of the binding it opened.
        assert.equal(r.calls[1].body.bindingId, "instrument");
      },
    ),
);

test(
  "a late delivery-page failure reports the row cleared when its widgets are removed",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="host"></div><div id="editor-shelf"></div>',
      async (evaluate) => {
        const daily = {
          expectedRevision: 1,
          canWrite: false,
          rows: [
            {
              obligationId: "obligation",
              sideCode: "receipt",
              pipeline: "synthetic_pipe",
              zone: "synthetic_zone",
              deliveryPoint: "synthetic_point",
              kind: "contractual",
              revisionId: null,
              day: "2021-01-01",
              start: "2021-01-01T06:00:00Z",
              end: "2021-01-02T06:00:00Z",
              quantitySpecification: { code: "gas_unit" },
              contractual: { numerator: "100", denominator: "1" },
              selected: { numerator: "100", denominator: "1" },
              heads: [],
            },
          ],
        };
        daily.delivery = gasDeliveryFixture(daily);
        await evaluate(`(async()=>{const {setupPhysicalOperations}=await import('/physical-operations.js');window.reports=[];
 const api=async path=>{if(path==='physical/operations/directory')return ${JSON.stringify(facts)};if(path==='gas/quantities/read')return ${JSON.stringify(daily)};if(path==='trading/gas')return new Promise((resolve,reject)=>window.failAllocations=reject);throw Error('Synthetic private operations unavailable')};
 window.desk=setupPhysicalOperations(document.querySelector('#host'),{api,act:async f=>f(),busy:()=>false,identity:()=> 'operator',context:()=>({snapshotId:'header',convention:'trading_workspace_v1',knowledgeMode:'current'}),zone:()=> 'UTC',permission:()=>true,changed(){reports.push(window.desk?.shown()??null)}});
 window.opening=desk.open({tradeId:'trade',bindingId:'instrument',revision:1,instrumentType:'physical_gas',tab:'delivery'});
 for(let i=0;i<100&&!desk.shown()?.day;i++)await new Promise(r=>setTimeout(r,10));})()`);
        assert.equal(await evaluate("reports.at(-1).day"), "2021-01-01");
        const result = await evaluate(
          "(async()=>{failAllocations(Error('Synthetic allocations read failed'));await opening;return {actual:desk.shown(),reported:reports.at(-1),error:document.querySelector('#physical-operations-message').textContent}})()",
        );
        assert.equal(result.actual.day, null);
        assert.equal(result.reported.day, null);
        assert.match(result.error, /allocations read failed/);
      },
    ),
);
test(
  "physical operations opens from retained booking metadata without pricing and starts with the instrument overview",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="host"></div><div id="editor-shelf"></div>',
      async (evaluate) => {
        const r =
          await evaluate(`(async()=>{const {setupPhysicalOperations}=await import('/physical-operations.js');const calls=[];const api=async(path,body)=>{calls.push({path,body});if(path==='physical/operations/directory')return ${JSON.stringify(facts)};if(path==='trading/gas')return {head:{revision:1,instrument_id:'instrument',fixed_price:'3',payment_at:'2021-02-02T00:00:00Z',usage_fee:null},physical:[],components:[]};throw Error('Unexpected '+path)};
 const desk=setupPhysicalOperations(document.querySelector('#host'),{api,act:async f=>f(),busy:()=>false,identity:()=> 'operator',context:()=>({snapshotId:'header',convention:'trading_workspace_v1',knowledgeMode:'current'}),zone:()=> 'UTC',permission:()=>true,changed(){}});await desk.load();await new Promise(r=>setTimeout(r,10));return {paths:calls.map(c=>c.path),header:calls.every(c=>c.body.context.snapshotId==='header'),overview:document.querySelector('#physical-operations-tabs-overview').getAttribute('aria-selected'),reference:document.querySelector('#physical-operations-reference').textContent==='TR-000001',prompt:document.querySelector('#physical-operations-message').textContent};})()`);
        assert.deepEqual(r.paths, [
          "physical/operations/directory",
          "trading/gas",
        ]);
        assert.equal(r.header, true);
        assert.equal(r.overview, "true");
        assert.equal(r.reference, true);
        assert.equal(r.prompt, "");
      },
    ),
);

test(
  "a retained physical cash request survives tab changes and an unapplied header, then reconciles without resending",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="host"></div><div id="editor-shelf"></div>',
      async (evaluate, command) => {
        await evaluate(`(async()=>{const {setupPhysicalOperations}=await import('/physical-operations.js');window.unapplied=false;window.sends=[];window.errors=[];window.badStatus=true;const view={expectedRevision:1,canWrite:true,profile:'gas_final_daily_fixed_cash_v1',roundingPolicy:'currency_minor_units_to_even_v1',quantityPolicies:['final_allocated_billing_v1'],correctionReasons:[],claims:[{cashSlot:1,code:'payment',role:'consideration',stage:'delivery',sideCode:'receipt',day:'2021-01-01',price:'3',currency:'usd',decimalPlaces:2,supported:true,completed:true}],determinations:[]};
 const api=async(path,body)=>{if(path==='physical/operations/directory')return ${JSON.stringify(facts)};if(path==='trading/gas')return {head:{revision:1,instrument_id:'instrument',fixed_price:'3',payment_at:'2021-02-02T00:00:00Z',usage_fee:null},physical:[],components:[]};if(path==='gas/billing/read')return view;if(path==='gas/bills/read')return {expectedRevision:1,canWrite:true,scopePolicy:'gas_trade_month_gross_v1',payments:[],months:[]};if(path==='gas/billing/preview')return {previewHash:'reviewed',sourceId:'source',previousId:null,amount:'-300',contribution:'-300',currency:'usd',contractualDueAt:'2021-02-02T00:00:00Z',alreadyDetermined:false};if(path==='gas/billing/determine'){sends.push(body);return {operationId:body.operationId,tradeId:'another',determinationId:'cash'};}if(path==='gas/billing/status')return {operationId:body.operationId,tradeId:badStatus?'another':'trade',determinationId:'cash'};throw Error('Unexpected '+path)};
 window.desk=setupPhysicalOperations(document.querySelector('#host'),{api,act:async f=>{try{await f();}catch(e){errors.push(String(e));}},busy:()=>false,identity:()=> 'operator',context:()=>{if(unapplied)throw Error('Unapplied header');return {snapshotId:'header',convention:'trading_workspace_v1',knowledgeMode:'current'}},zone:()=> 'UTC',permission:()=>true,changed(){}});await desk.load();document.querySelector('#physical-operations-tabs-cash').click();})()`);
        await new Promise((r) => setTimeout(r, 30));
        await evaluate(
          `(()=>{for(const [name,value] of [['claim','0'],['policy','final_allocated_billing_v1'],['profile','gas_final_daily_fixed_cash_v1'],['rounding','currency_minor_units_to_even_v1'],['evidence','Synthetic cash evidence']])document.querySelector('[data-billing='+name+']').value=value;document.querySelector('[data-billing=evidence]').focus();document.querySelector('[data-billing=evidence]').select();})()`,
        );
        await command("Input.insertText", {
          text: "Synthetic trusted cash review",
        });
        await evaluate(
          "document.querySelector('.gas-billing form').requestSubmit()",
        );
        await new Promise((r) => setTimeout(r, 20));
        await evaluate(
          "document.querySelector('[data-billing=confirm]').click()",
        );
        await new Promise((r) => setTimeout(r, 20));
        const held = await evaluate(
          "!document.querySelector('#physical-operations-pending').hidden&&sends.length===1&&sends[0].preview.context.convention==='physical_gas_fixed_quantity_v4'",
        );
        assert.equal(held, true);
        await evaluate(
          "document.querySelector('#physical-operations-tabs-overview').click()",
        );
        assert.equal(
          await evaluate("!document.querySelector('#host-prompt').hidden"),
          true,
        );
        await evaluate(
          "[...document.querySelectorAll('#host-prompt button')].find(b=>b.textContent==='Keep editing').click()",
        );
        await new Promise((r) => setTimeout(r, 10));
        assert.equal(
          await evaluate(
            "document.querySelector('#physical-operations-tabs-cash').getAttribute('aria-selected')==='true'&&document.querySelector('[data-billing=evidence]').value==='Synthetic trusted cash review'",
          ),
          true,
        );
        await evaluate(
          "document.querySelector('#physical-operations-tabs-overview').click();[...document.querySelectorAll('#host-prompt button')].find(b=>b.textContent==='Discard changes').click()",
        );
        await new Promise((r) => setTimeout(r, 20));
        const state = await evaluate(
          "(()=>{unapplied=true;desk.reset();desk.sync();return {held:!document.querySelector('#physical-operations-pending').hidden,retry:document.querySelector('#physical-operations-retry').disabled,status:document.querySelector('#physical-operations-status').disabled}})()",
        );
        assert.deepEqual(state, { held: true, retry: true, status: false });
        await evaluate(
          "document.querySelector('#physical-operations-status').click()",
        );
        await new Promise((r) => setTimeout(r, 20));
        assert.equal(
          await evaluate(
            "!document.querySelector('#physical-operations-pending').hidden&&errors.some(e=>e.includes('retained status'))&&sends.length===1",
          ),
          true,
        );
        await evaluate(
          "badStatus=false;document.querySelector('#physical-operations-status').click()",
        );
        await new Promise((r) => setTimeout(r, 20));
        assert.equal(
          await evaluate(
            "document.querySelector('#physical-operations-pending').hidden&&sends.length===1",
          ),
          true,
        );
      },
    ),
);

test(
  "recording a determination refreshes both cash panels and keeps the monthly bill inputs entered beside it",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="host"></div><div id="editor-shelf"></div>',
      async (evaluate, command) => {
        await evaluate(`(async()=>{const {setupPhysicalOperations}=await import('/physical-operations.js');window.reads=[];
 const view={expectedRevision:1,canWrite:true,profile:'gas_final_daily_fixed_cash_v1',roundingPolicy:'currency_minor_units_to_even_v1',quantityPolicies:['final_allocated_billing_v1'],correctionReasons:[],claims:[{cashSlot:1,code:'payment',role:'consideration',stage:'delivery',sideCode:'receipt',day:'2021-01-01',price:'3',currency:'usd',decimalPlaces:2,supported:true,completed:true}],determinations:[]};
 const bills={expectedRevision:1,canWrite:true,scopePolicy:'gas_trade_month_gross_v1',payments:[{cashSlot:1,code:'payment',covered:true,reason:null}],months:[{month:'2021-01-01',state:'incomplete',refusal:null,missing:[{cashSlot:1,day:'2021-01-01'}],documents:[]}]};
 const api=async(path,body)=>{reads.push(path);if(path==='physical/operations/directory')return ${JSON.stringify(facts)};if(path==='trading/gas')return {head:{revision:1,instrument_id:'instrument',fixed_price:'3',payment_at:'2021-02-02T00:00:00Z',usage_fee:null},physical:[],components:[]};if(path==='gas/billing/read')return view;if(path==='gas/bills/read')return bills;
  if(path==='gas/billing/preview')return {previewHash:'reviewed',sourceId:'source',previousId:null,amount:'-300',contribution:'-300',currency:'usd',contractualDueAt:'2021-02-02T00:00:00Z',alreadyDetermined:false};
  if(path==='gas/billing/determine')return {operationId:body.operationId,tradeId:'trade',determinationId:'cash'};throw Error('Unexpected '+path)};
 window.desk=setupPhysicalOperations(document.querySelector('#host'),{api,act:async f=>f(),busy:()=>false,identity:()=> 'operator',context:()=>({snapshotId:'header',convention:'trading_workspace_v1',knowledgeMode:'current'}),zone:()=> 'UTC',permission:()=>true,changed(){}});await desk.load();document.querySelector('#physical-operations-tabs-cash').click();})()`);
        await new Promise((r) => setTimeout(r, 30));
        await evaluate(
          "(()=>{document.querySelector('[data-bills=month]').value='2021-01-01';document.querySelector('[data-bills=scope]').value='gas_trade_month_gross_v1';document.querySelector('[data-bills=evidence]').focus();})()",
        );
        await command("Input.insertText", {
          text: "Synthetic bill review in progress",
        });
        await evaluate(
          `(()=>{for(const [name,value] of [['claim','0'],['policy','final_allocated_billing_v1'],['profile','gas_final_daily_fixed_cash_v1'],['rounding','currency_minor_units_to_even_v1']])document.querySelector('[data-billing='+name+']').value=value;document.querySelector('[data-billing=evidence]').focus();})()`,
        );
        await command("Input.insertText", { text: "Synthetic cash review" });
        await evaluate(
          "document.querySelector('.gas-billing form').requestSubmit()",
        );
        await new Promise((r) => setTimeout(r, 20));
        await evaluate(
          "document.querySelector('[data-billing=confirm]').click()",
        );
        await new Promise((r) => setTimeout(r, 40));
        const after =
          await evaluate(`({recorded:document.querySelector('#physical-operations-pending').hidden&&reads.includes('gas/billing/determine'),
  billing:[document.querySelector('[data-billing=claim]').value,document.querySelector('[data-billing=evidence]').value],
  bills:[document.querySelector('[data-bills=month]').value,document.querySelector('[data-bills=scope]').value,document.querySelector('[data-bills=evidence]').value],
  reread:[reads.filter(p=>p==='gas/billing/read').length,reads.filter(p=>p==='gas/bills/read').length]})`);
        assert.deepEqual(after, {
          recorded: true,
          billing: ["", ""],
          bills: [
            "2021-01-01",
            "gas_trade_month_gross_v1",
            "Synthetic bill review in progress",
          ],
          reread: [2, 2],
        });
        await evaluate(
          "document.querySelector('#physical-operations-tabs-overview').click()",
        );
        assert.equal(
          await evaluate("!document.querySelector('#host-prompt').hidden"),
          true,
          "the kept bill inputs still ask before the tab is left",
        );
      },
    ),
);

test(
  "a refused directory refresh clears the former instrument and its navigation",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="host"></div><div id="editor-shelf"></div>',
      async (evaluate) => {
        const result =
          await evaluate(`(async()=>{const {setupPhysicalOperations}=await import('/physical-operations.js');let denied=false;const reports=[];const api=async path=>{if(denied)throw Error('access_denied');return path==='physical/operations/directory'?${JSON.stringify(facts)}:{head:{revision:1,instrument_id:'instrument',fixed_price:'3',payment_at:'2021-02-02T00:00:00Z',usage_fee:null},physical:[],components:[]}};
 const desk=setupPhysicalOperations(document.querySelector('#host'),{api,act:async f=>f(),busy:()=>false,identity:()=> 'operator',context:()=>({snapshotId:'header',convention:'trading_workspace_v1',knowledgeMode:'current'}),zone:()=> 'UTC',permission:()=>true,changed(){reports.push(desk.shown()??null)}});await desk.load();const before=document.querySelector('#physical-operations-reference').textContent;denied=true;await desk.load();return {before,reported:reports.at(-1),hidden:document.querySelector('#physical-operations-instrument').hidden,reference:document.querySelector('#physical-operations-reference').textContent,tabs:document.querySelector('#physical-operations-tabs').hidden,error:document.querySelector('#physical-operations-message').textContent};})()`);
        assert.equal(result.before, "TR-000001");
        assert.equal(result.hidden, true);
        assert.equal(result.reference, "");
        assert.equal(result.tabs, true);
        assert.match(result.error, /access_denied/);
        assert.equal(
          result.reported,
          null,
          "the assistant receives the cleared selection even when the refresh fails",
        );
      },
    ),
);

test(
  "the selected instrument summary stays compact on a phone",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<link rel="stylesheet" href="/app.css"><main><div id="host"></div><div id="editor-shelf"></div></main>',
      async (evaluate, command) => {
        await command("Emulation.setDeviceMetricsOverride", {
          width: 390,
          height: 844,
          deviceScaleFactor: 1,
          mobile: false,
        });
        const result =
          await evaluate(`(async()=>{await new Promise(resolve=>{const link=document.querySelector('link');if(link.sheet)resolve();else link.onload=resolve});const {setupPhysicalOperations}=await import('/physical-operations.js');
 const api=async path=>path==='physical/operations/directory'?${JSON.stringify(facts)}:{head:{revision:1,instrument_id:'instrument',fixed_price:'3',payment_at:'2021-02-02T00:00:00Z',usage_fee:null},physical:[],components:[]};
 const desk=setupPhysicalOperations(document.querySelector('#host'),{api,act:async f=>f(),busy:()=>false,identity:()=> 'operator',context:()=>({snapshotId:'header',convention:'trading_workspace_v1',knowledgeMode:'current'}),zone:()=> 'UTC',permission:()=>true,changed(){}});await desk.load();const head=document.querySelector('#physical-operations-instrument');return {height:head.getBoundingClientRect().height,gap:head.querySelector('dl').getBoundingClientRect().top-head.firstElementChild.getBoundingClientRect().bottom,fits:document.documentElement.scrollWidth<=innerWidth};})()`);
        assert.equal(result.fits, true);
        assert.ok(result.height < 180, JSON.stringify(result));
        assert.ok(result.gap < 28, JSON.stringify(result));
      },
    ),
);
