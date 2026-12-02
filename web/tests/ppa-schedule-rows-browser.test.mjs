import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";
const browser = { skip: !browserAvailable, timeout: browserTestTimeout };
const setup = `
const {mountPpaScheduleRows}=await import('/ppa-schedule-rows.js');
const host=document.querySelector('main'),amount=n=>({numerator:String(n),denominator:'1'});
const receipt={coverage:'ppa_coverage_v1',implementations:['ppa_v1'],powerLocations:[],quantityRevisions:[],actuals:[],shapes:[],assetVersions:[],observations:[],clockRules:[],schedules:[],definitions:'definitions',reference:'reference',snapshot:'snapshot',valuationAt:'2031-01-01T00:00:00Z',knownAt:'2031-01-01T00:00:00Z',pendingActuals:'require_actuals_v1'};
const binding=(id,count=130)=>({tradeId:'trade',revision:2,bindingId:id,instrumentId:'instrument',identity:'economic',quantity:'7',coverage:{from:'2031-01-01T00:00:00Z',to:'2031-03-01T00:00:00Z'},sides:[{sideId:'side-'+id,role:'energy_delivery',ordinal:0,coefficient:'1',receipt:{model:'model_v1',numericalPolicy:'exact_v1',factors:[]},measures:{periods:[{month:'2031-01-01',rows:count},{month:'2031-02-01',rows:count}],rows:[]}}]});
let actor='first',calls=[],denied=0,hold=false,release,reject,bad=false,failsAt=0,failCode='network_unavailable',changedProof=false,malformedAt=0;
let request={snapshotId:'snapshot',knownAt:receipt.knownAt,pendingActuals:receipt.pendingActuals,scope:'trades',selectedIds:['trade'],explicitSubset:true,detailMonths:[]};
let preview={scope:{product:'ppa',scope:'trades',selectedIds:['trade'],explicitSubset:true},receipt,bindings:[binding('a'),binding('b')]};
const row=(side,month,i)=>({sideId:side,interval:{start:month==='2031-01-01'?'2031-11-02T05:00:00Z':'2031-11-02T06:00:00Z',end:'2031-11-02T07:00:00Z'},kind:'Payment',quantity:amount(i),amount:amount('9007199254740993000001'),presentValue:null,quantityState:'Projected',economicClass:'Unrealised',coverage:'Discounted',valueAt:'2031-12-10T00:00:00Z',priceComponents:[]});
const api=async(path,body,signal)=>{calls.push(structuredClone(body));if(calls.length===failsAt)throw Object.assign(Error('Synthetic interrupted read'),{code:failCode});const p=structuredClone(preview);let b=p.bindings.find(b=>b.bindingId===body.bindingId)??p.bindings[0],s=b.sides[0];if(body.draftSide){b.bindingId='transient-'+calls.length;s.sideId='transient-side-'+calls.length;}
 if(path==='ppa/schedules/pivot'){p.pivot={spec:body.pivot,rows:520,groups:[{dimensions:{side:{key:'s',label:'Energy'},month:{key:'Jan',label:'January'}},kind:'Delivery',quantitySpecification:{code:'mwh'},quantityReferenceKind:'quantity_specification',currency:{code:'usd'},quantityLabel:'MWh',currencyLabel:'USD',rows:520,values:{quantity:{value:'12345',reason:null},presentValue:{value:'67890',reason:null}}}]};if(changedProof)p.receipt.implementations=['changed'];return p;}
 const total=s.measures.periods.find(m=>m.month===body.preview.detailMonths[0]).rows;
 const rows=Array.from({length:Math.min(body.limit,total-body.offset)},(_,i)=>row(s.sideId,body.preview.detailMonths[0],i+body.offset));
 for(const row of rows)row.quantityLineage=[{source:'synthetic-meter',knownAt:'2031-11-02T06:30:00Z'}];
 p.detail={bindingId:b.bindingId,sideId:s.sideId,draftSide:body.draftSide??null,month:body.preview.detailMonths[0],total:bad?total+1:total,offset:body.offset,limit:body.limit,hasMore:body.offset+rows.length<total,rows};
 if(calls.length===malformedAt)delete p.receipt.schedules;if(changedProof){p.receipt.implementations=['changed'];s.receipt={...s.receipt,numericalPolicy:'changed'};}if(hold){hold=false;await new Promise((yes,no)=>{release=yes;reject=no;});}return p;};
const start=()=>mountPpaScheduleRows(host,{api,preview,request,zone:()=> 'America/New_York',actor:()=>actor,busy:()=>false,onDenied:()=>denied++,quantityLabel:r=>r.code});
const until=async f=>{for(let n=0;n<600;n++){if(f())return;await new Promise(r=>setTimeout(r,10));}throw Error('Expected schedule table state: '+host.textContent);};
const settled=()=>!!host.querySelector('[role=status]')&&!host.querySelector('[role=status]').hasAttribute('aria-busy');
`;
test(
  "native detail reads all months and bindings, pages and filters all loaded rows",
  browser,
  () =>
    withBrowserPage(
      '<link rel="stylesheet" href="/app.css"><main></main>',
      async (evaluate) => {
        const result =
          await evaluate(`(async()=>{${setup}const widget=start();await until(settled);await until(()=>host.querySelector('.tabulator-row'));
 const status=host.querySelector('[role=status]').textContent,first=host.querySelector('.tabulator-row').textContent;
 const search=host.querySelector('input[type=search]');search.value='Feb';search.dispatchEvent(new Event('input'));await until(()=>host.querySelector('.table-row-count')?.textContent==='260 of 520 rows');
 host.querySelector('.tabulator-row').click();await until(()=>host.querySelector('.ppa-schedule-evidence')?.textContent.includes('Payment Date'));
 const evidence=host.querySelector('.ppa-schedule-evidence').textContent;widget.dispose();return {status,first,evidence,calls,cleared:!host.textContent};})()`);
        assert.match(result.status, /520 of 520.*Complete/);
        assert.match(result.first, /1:00 AM GMT-4/);
        assert.match(result.evidence, /Payment Date: "?Dec 10, 2031/);
        assert.ok(result.cleared);
        assert.match(result.evidence, /Known At: Nov 2, 2031, 1:30 AM EST/);
        assert.match(result.evidence, /synthetic-meter/);
        assert.equal(result.calls.length, 8);
        assert.ok(
          result.calls.every(
            (c) =>
              c.limit <= 128 &&
              c.preview.pendingActuals === "require_actuals_v1",
          ),
        );
        assert.deepEqual(
          result.calls.map((c) => c.offset),
          [0, 128, 0, 128, 0, 128, 0, 128],
        );
      },
    ),
);
test(
  "draft native paging uses explicit roles and ordinals across changing transient IDs",
  browser,
  () =>
    withBrowserPage("<main></main>", async (evaluate) => {
      const result = await evaluate(
        `(async()=>{${setup}request={...request,scope:'draft',selectedIds:[],explicitSubset:false,terms:{original:true}};preview={...preview,scope:{product:'ppa',scope:'draft',selectedIds:[],explicitSubset:false},bindings:[binding('draft',2)]};const widget=start();await until(settled);const status=host.textContent;widget.dispose();return {calls,status};})()`,
      );
      assert.match(result.status, /4 of 4.*Complete/);
      assert.equal(result.calls.length, 2);
      assert.ok(
        result.calls.every(
          (c) =>
            c.bindingId === null &&
            c.sideId === null &&
            c.draftSide.role === "energy_delivery" &&
            c.draftSide.ordinal === 0 &&
            c.preview.terms.original,
        ),
      );
    }),
);
test(
  "automatic reads are bounded by requests even for sparse months and resume exactly",
  browser,
  () =>
    withBrowserPage("<main></main>", async (evaluate) => {
      const result = await evaluate(
        `(async()=>{${setup}preview.bindings=[binding('a',1)];preview.bindings[0].sides[0].measures.periods=Array.from({length:40},(_,i)=>({month:(2031+Math.floor(i/12))+'-'+String(i%12+1).padStart(2,'0')+'-01',rows:1}));const widget=start();await until(settled);const before=calls.length,status=host.querySelector('[role=status]').textContent;host.querySelector('.ppa-schedule-all').click();await until(()=>settled()&&calls.length===40);const after=host.textContent;widget.dispose();return {before,status,after,unique:new Set(calls.map(c=>c.preview.detailMonths[0])).size};})()`,
      );
      assert.equal(result.before, 32);
      assert.match(result.status, /32 of 40.*loaded rows only/i);
      assert.match(result.after, /40 of 40.*Complete/);
      assert.equal(result.unique, 40);
    }),
);
test(
  "disposed or foreign-actor requests cannot repaint or report a late rejection",
  browser,
  () =>
    withBrowserPage("<main></main>", async (evaluate) => {
      const result = await evaluate(
        `(async()=>{${setup}hold=true;let widget=start();await until(()=>release);widget.dispose();host.textContent='New view';reject(Object.assign(Error('Old denial'),{code:'access_denied'}));await new Promise(r=>setTimeout(r,40));const first=host.textContent;hold=true;release=undefined;widget=start();await until(()=>release);actor='second';release();await new Promise(r=>setTimeout(r,40));const rows=host.querySelectorAll('.tabulator-row').length;widget.dispose();return {first,rows,denied,calls:calls.length};})()`,
      );
      assert.equal(result.first, "New view");
      assert.equal(result.rows, 0);
      assert.equal(result.denied, 0);
      assert.equal(result.calls, 2);
    }),
);
test(
  "inconsistent page totals never become a successful partial schedule",
  browser,
  () =>
    withBrowserPage("<main></main>", async (evaluate) => {
      const result = await evaluate(
        `(async()=>{${setup}bad=true;const widget=start();await until(settled);const status=host.textContent,rows=host.querySelectorAll('.tabulator-row').length;widget.dispose();return {status,rows};})()`,
      );
      assert.match(result.status, /does not match/);
      assert.equal(result.rows, 0);
      assert.doesNotMatch(result.status, /Complete/);
    }),
);

test(
  "an interrupted read reports partial filters and retries only the missing page",
  browser,
  () =>
    withBrowserPage("<main></main>", async (evaluate) => {
      const result = await evaluate(
        `(async()=>{${setup}failsAt=2;const widget=start();await until(settled);const before=host.querySelector('[role=status]').textContent;host.querySelector('.ppa-schedule-retry').click();await until(()=>settled()&&calls.length===9);const after=host.querySelector('[role=status]').textContent;widget.dispose();return {before,after,offsets:calls.slice(0,3).map(c=>c.offset)};})()`,
      );
      assert.match(result.before, /128 of 520.*filters cover loaded rows only/);
      assert.match(result.before, /Synthetic interrupted read/);
      assert.match(result.after, /520 of 520.*Complete/);
      assert.deepEqual(result.offsets, [0, 128, 128]);
    }),
);
test(
  "invalid manifests withhold the whole schedule and cannot be retried as a partial success",
  browser,
  () =>
    withBrowserPage("<main></main>", async (evaluate) => {
      const result = await evaluate(
        `(async()=>{${setup}preview.bindings[1].sides[0].measures.periods[0].rows=-1;const widget=start();const status=host.textContent,canRetry=!host.querySelector('.ppa-schedule-retry').hidden;widget.dispose();delete preview.receipt.snapshot;preview.bindings=[binding('valid')];const next=start();await until(settled);const missing=host.textContent;next.dispose();return {status,canRetry,missing,calls:calls.length};})()`,
      );
      assert.equal(result.canRetry, false);
      assert.match(result.status, /does not match/);
      assert.match(result.missing, /does not match/);
      assert.equal(result.calls, 0);
    }),
);
test(
  "an authority refusal clears already loaded records and reports once",
  browser,
  () =>
    withBrowserPage("<main></main>", async (evaluate) => {
      const result = await evaluate(
        `(async()=>{${setup}failsAt=2;failCode='access_denied';const widget=start();await until(()=>denied===1);const content=host.textContent;widget.dispose();return {content,denied,calls:calls.length};})()`,
      );
      assert.equal(result.content, "");
      assert.equal(result.denied, 1);
      assert.equal(result.calls, 2);
    }),
);

test(
  "changed calculation versions withhold records from the original valuation",
  browser,
  () =>
    withBrowserPage("<main></main>", async (evaluate) => {
      const result = await evaluate(
        `(async()=>{${setup}changedProof=true;const widget=start();await until(settled);const status=host.textContent,rows=host.querySelectorAll('.tabulator-row').length;widget.dispose();return {status,rows};})()`,
      );
      assert.match(result.status, /does not match/);
      assert.equal(result.rows, 0);
    }),
);

test(
  "a malformed later receipt withholds the previously loaded page",
  browser,
  () =>
    withBrowserPage("<main></main>", async (evaluate) => {
      const result = await evaluate(
        `(async()=>{${setup}malformedAt=2;const widget=start();await until(settled);await new Promise(r=>setTimeout(r,30));const status=host.textContent,rows=host.querySelectorAll('.tabulator-row').length;widget.dispose();return {status,rows,calls:calls.length};})()`,
      );
      assert.match(result.status, /does not match/);
      assert.equal(result.rows, 0);
      assert.equal(result.calls, 2);
    }),
);

test(
  "PPA pivots keep the selected valuation policy and reject changed source pins",
  browser,
  () =>
    withBrowserPage(
      '<link rel="stylesheet" href="/app.css"><main></main>',
      async (evaluate) => {
        const result =
          await evaluate(`(async()=>{${setup}const widget=start();await until(settled);host.querySelector('.schedule-pivot-apply').click();await until(()=>host.querySelector('.schedule-pivot-status').textContent.includes('Complete schedule'));
 const pivotRequest=calls.find(c=>c.pivot),text=host.querySelector('.schedule-pivot-status').textContent;host.querySelector('.schedule-pivot-back').click();changedProof=true;host.querySelector('.schedule-pivot-apply').click();await until(()=>host.querySelector('.schedule-pivot-status').textContent.includes('Refresh and value'));
 return {request:pivotRequest,text,rows:host.querySelectorAll('.schedule-pivot-table .tabulator-row').length};})()`);
        assert.equal(
          result.request.preview.pendingActuals,
          "require_actuals_v1",
        );
        assert.deepEqual(result.request.preview.detailMonths, []);
        assert.match(result.text, /520 source records/);
        assert.equal(result.rows, 0);
      },
    ),
);
