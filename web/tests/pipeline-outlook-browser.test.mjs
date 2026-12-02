import assert from "node:assert/strict";
import test from "node:test";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";

const setup = `const {setupPipelineOutlook}=await import('/pipeline-outlook.js');
const root=document.querySelector('main'),at='2021-11-07T06:30:07Z',end='2021-11-07T06:30:14Z',knownAt='2021-11-07T07:30:07.123456Z';
const base={pipeline:'synthetic_pipeline',product:'natural_gas',unit:'MMBtu',direction:'receive',referenceCatalogId:'catalog',zone:'zone_north'};
const stage={reported:0,provisional:0,withdrawn:0,quantity:null,reportedQuantity:null};
const row=rev=>({path:{...base,referenceRevisionId:rev,point:'point_'+rev},period:'2021-11-07',occurrences:1,contracted:'25',nominated:stage,submitted:stage,confirmed:stage,scheduled:stage,allocated:stage});
const source=r=>({path:r.path,day:r.period,start:at,end,reference:'Trade '+r.path.referenceRevisionId,side:'purchase_delivery',tradeId:'booked-'+r.path.referenceRevisionId,revision:4,contracted:'25',nominated:null,confirmed:null,scheduled:null,allocated:null,submitted:{quantity:'23',status:'final'},requests:[{externalReference:'Request A',submittedAt:knownAt}]});
let balanceOnly=false,actor='first',busy=false,reason=null,work,opened=[],errors=[];
const act=async fn=>{if(busy)return;busy=true;try{await fn();}catch(e){errors.push(e.message);}finally{busy=false;}};
const widget=setupPipelineOutlook(root,{context:()=>({effectiveOn:'2021-11-01'}),identity:()=>actor,zone:()=>'America/Chicago',busy:()=>busy,
 act:fn=>work=act(fn),tradeInspection:()=>reason,openTrade:(id,revision)=>act(async()=>opened.push([id,revision])),
 api:async(_,p)=>{const rows=balanceOnly?[]:(p.from==='2021-11-01'?['A','B']:['B']).map(row);return {at,context:{knownAt},rows,pathLabels:rows.map(r=>({...r.path,pipelineName:'Synthetic line',productName:'Natural gas',zoneName:'Northern zone',pointName:'Delivery point '+r.path.referenceRevisionId})),pipelines:rows,sources:rows.map(source),balances:balanceOnly?[{pipeline:'balance_line',pipelineName:'Balance-only pipeline',account:'Account A',unit:'MMBtu',day:'2021-11-07',amount:'12',reason:null,referenceCatalogId:'catalog',referenceRevisionId:'balance-revision'}]:[],entitlements:[{id:'agreement',label:'Agreement'}],
 capacity:p.entitlementId?{ready:true,unit:'MMBtu',tables:[{columns:['Start','End'],rows:[[at,end]],instantColumns:[0,1]}]}:null};}},()=>{});
await widget.load();
const rowsReady=async()=>{for(let n=0;n<200;n++){if(root.querySelector('.outlook-report .tabulator-row'))return;await new Promise(r=>setTimeout(r,10));}throw Error('Expected booked Side rows');};
const click=id=>document.querySelector(id).click(),panel=()=>root.querySelector('.outlook-report').innerText,filter=()=>root.querySelector('#outlook-filters select');`;
const browser = { skip: !browserAvailable, timeout: browserTestTimeout };

test(
  "booked Side links open the native revision and present a missing-context refusal",
  browser,
  () =>
    withBrowserPage("<main></main>", async (evaluate) => {
      const result = await evaluate(`(async()=>{${setup}
 click('#outlook-views-sources');await rowsReady();click('.outlook-report .outlook-drill');await work;
 reason='Choose a close to inspect the trade.';click('.outlook-report .outlook-drill');await work;return {opened,errors};})()`);
      assert.deepEqual(result, {
        opened: [["booked-A", 4]],
        errors: ["Choose a close to inspect the trade."],
      });
    }),
);

test(
  "the outlook displays native seconds, fractional knowledge and submission times, and both fall-back offsets",
  browser,
  () =>
    withBrowserPage("<main></main>", async (evaluate) => {
      const result = await evaluate(`(async()=>{${setup}
 click('#outlook-views-sources');await rowsReady();const sources=panel(),status=root.querySelector('.outlook-asof').innerText;
 click('#outlook-views-capacity');const entitlement=root.querySelector('[aria-label="Transport entitlement"]');
 entitlement.value='agreement';entitlement.dispatchEvent(new Event('change'));await work;return {sources,status,capacity:panel()};})()`);
      for (const text of [result.sources, result.capacity]) {
        assert.match(text, /01:30:07 UTC-05:00/);
        assert.match(text, /01:30:14 UTC-05:00/);
      }
      assert.match(result.sources, /Request A · .*01:30:07\.123456 UTC-06:00/);
      assert.match(
        result.status,
        /01:30:07 UTC-05:00.*Known at .*01:30:07\.123456 UTC-06:00/,
      );
    }),
);

test(
  "an explicit pipeline revision persists through an empty window within its account",
  browser,
  () =>
    withBrowserPage("<main></main>", async (evaluate) => {
      const result = await evaluate(`(async()=>{${setup}
 const selected=filter().options[1].value;filter().value=selected;filter().dispatchEvent(new Event('change'));
 root.querySelector('#outlook-from').value='2021-11-02';click('#outlook-read');await work;
 const empty={value:filter().value,label:filter().selectedOptions[0].textContent,body:panel()};
 actor='second';await widget.load();const other={value:filter().value,labels:[...filter().options].map(o=>o.textContent)};
 return {selected,empty,other};})()`);
      assert.equal(result.empty.value, result.selected);
      assert.match(result.empty.label, /Choice 1 · Synthetic line/);
      assert.match(result.empty.body, /No booked gas Sides in this window/);
      assert.equal(result.other.value, "");
      assert.ok(!result.other.labels.includes(result.empty.label));
    }),
);

test(
  "monthly outlook keeps every booked day in a searchable paginated table",
  browser,
  () =>
    withBrowserPage(
      '<link rel="stylesheet" href="/app.css"><main></main>',
      async (evaluate) => {
        const result =
          await evaluate(`(async()=>{${setup.replace("sources:rows.map(source)", "sources:Array.from({length:135},(_,i)=>({...source(rows[0]),side:'Receipt '+i,reference:i===134?'Last trade':'Trade A',tradeId:'trade-'+i,day:i<100?'2021-11-07':'2021-12-01'}))")}
 const period=root.querySelector('#outlook-period');period.value='month';click('#outlook-read');await work;click('#outlook-views-sources');
 const until=async f=>{for(let n=0;n<200;n++){if(f())return;await new Promise(r=>setTimeout(r,10));}throw Error('Expected paginated booked Sides');};
 await until(()=>root.querySelector('.outlook-report .tabulator-row'));const pages=[...root.querySelectorAll('.outlook-report .tabulator-page[data-page]')].map(b=>b.dataset.page).filter(v=>/^[0-9]+$/.test(v));
 const search=root.querySelector('.outlook-report input[type=search]');search.value='Last trade';search.dispatchEvent(new Event('input'));await until(()=>root.querySelectorAll('.outlook-report .tabulator-row').length===1);
 const text=panel();click('.outlook-report .outlook-drill');await work;widget.reset();return {pages,text,opened,cleared:!root.textContent};})()`);
        assert.deepEqual(result.pages, ["1", "2"]);
        assert.match(result.text, /2021-12-01/);
        assert.deepEqual(result.opened, [["trade-134", 4]]);
        assert.ok(result.cleared);
      },
    ),
);

test(
  "pipeline and point labels come from each exact reference while filter values retain their identities",
  browser,
  () =>
    withBrowserPage("<main></main>", async (evaluate) => {
      const result = await evaluate(`(async()=>{${setup}
 const options=[...filter().options].slice(1).map(o=>({value:JSON.parse(o.value),label:o.textContent}));
 const volume=panel();click('#outlook-views-sources');await rowsReady();return {options,volume,sources:panel()};})()`);
      assert.deepEqual(result.options, [
        {
          value: ["catalog", "A", "synthetic_pipeline"],
          label: "Choice 1 · Synthetic line",
        },
        {
          value: ["catalog", "B", "synthetic_pipeline"],
          label: "Choice 2 · Synthetic line",
        },
      ]);
      assert.match(result.volume, /Synthetic line/);
      assert.match(result.volume, /Natural gas/);
      assert.match(result.sources, /Delivery point A/);
      assert.match(result.sources, /Delivery point B/);
      assert.match(result.sources, /Purchase Delivery/);
      assert.doesNotMatch(
        result.volume + result.sources,
        /synthetic_pipeline|natural_gas|zone_north|point_A|purchase_delivery/,
      );
    }),
);

test(
  "a balance-only pipeline uses its account-pinned name without a booked path",
  browser,
  () =>
    withBrowserPage("<main></main>", async (evaluate) => {
      const result = await evaluate(
        `(async()=>{${setup}balanceOnly=true;await widget.load();click('#outlook-views-balances');return {text:panel(),choices:[...filter().options].slice(1).map(o=>[JSON.parse(o.value),o.textContent])};})()`,
      );
      assert.match(result.text, /Balance-only pipeline/);
      assert.doesNotMatch(result.text, /balance_line|balance-revision/);
      assert.deepEqual(result.choices, [
        [
          ["catalog", "balance-revision", "balance_line"],
          "Balance-only pipeline",
        ],
      ]);
    }),
);

test(
  "outlook pivots pin the displayed cutoff, reject a changed context and forward cancellation",
  browser,
  () =>
    withBrowserPage(
      '<link rel="stylesheet" href="/app.css"><main></main>',
      async (evaluate) => {
        const result =
          await evaluate(`(async()=>{const {setupPipelineOutlook}=await import('/pipeline-outlook.js');const root=document.querySelector('main');let pivotRead,resolve;
 const context={effectiveOn:'2021-01-01',knownAt:'2021-01-02T00:00:00Z',knownThrough:3,contextId:'displayed'};
 const path={pipeline:'Line',product:'Gas',unit:'MMBtu',quantityCode:'gas',direction:'receive',referenceCatalogId:'catalog',referenceRevisionId:'revision',point:'Point',zone:'Zone'};
 const stage={reported:0,provisional:0,withdrawn:0,quantity:null,reportedQuantity:null};
 const row={path,period:'2021-01-01',occurrences:1,contracted:'2',nominated:stage,submitted:stage,confirmed:stage,scheduled:stage,allocated:stage,submittedLessScheduled:null};
 const source={path,day:'2021-01-01',start:context.knownAt,end:context.knownAt,reference:'Trade',side:'Side',tradeId:'trade',revision:1,contracted:'2',nominated:null,submitted:null,confirmed:null,scheduled:null,allocated:null,requests:null};
 const report={context,at:context.knownAt,rows:[row],pipelines:[row],sources:[source],balances:[],entitlements:[],capacity:null};
 const widget=setupPipelineOutlook(root,{context:()=>({effectiveOn:'2021-01-01',knowledgeMode:'current',retained:null,convention:'facility_business_date_end_utc_v1'}),identity:()=> 'actor',zone:()=> 'UTC',busy:()=>false,act:fn=>fn(),tradeInspection:()=>null,openTrade:async()=>{},api:async(path,body,signal)=>{if(body.pivot){pivotRead={body,signal};return await new Promise(yes=>resolve=yes);}return report;}},()=>{});
 await widget.load();root.querySelector('#outlook-views-sources').click();root.querySelector('.schedule-pivot-apply').click();await new Promise(r=>setTimeout(r,10));
 const body=pivotRead.body;resolve({...report,context:{...context,contextId:'changed'},pivot:{spec:body.pivot,rows:0,groups:[]}});await new Promise(r=>setTimeout(r,20));const message=root.querySelector('.schedule-pivot-status').textContent;
 root.querySelector('.schedule-pivot-apply').click();await new Promise(r=>setTimeout(r,10));const signal=pivotRead.signal;root.querySelector('.schedule-pivot-back').click();return {body,message,aborted:signal?.aborted===true};})()`);
        assert.equal(result.body.pivotContext.contextId, "displayed");
        assert.match(result.message, /context|cutoff/i);
        assert.equal(result.aborted, true);
      },
    ),
);
