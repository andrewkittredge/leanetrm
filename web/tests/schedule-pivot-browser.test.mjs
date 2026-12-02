import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";
const browser = { skip: !browserAvailable, timeout: browserTestTimeout };
test(
  "late pivot responses and revocations cannot publish after returning to rows or disposing",
  browser,
  () =>
    withBrowserPage(
      '<link rel="stylesheet" href="/app.css"><main><div id="rows">Native records</div></main>',
      async (evaluate) => {
        const result =
          await evaluate(`(async()=>{const {mountSchedulePivot}=await import('/schedule-pivot-view.js');let resolve,reject,denied=0;
 const root=document.querySelector('main'),rows=document.querySelector('#rows');const widget=mountSchedulePivot(root,{key:'synthetic',rows,dimensions:[['side','Side']],measures:[['quantity','Quantity']],initial:{groupBy:['side'],splitBy:[],measures:['quantity']},onDenied:()=>denied++,read:()=>new Promise((yes,no)=>{resolve=yes;reject=no;})});
 root.querySelector('.schedule-pivot-apply').click();root.querySelector('.schedule-pivot-back').click();reject(Object.assign(Error('Late denial'),{code:'access_denied'}));await new Promise(r=>setTimeout(r,20));
 const returned=!rows.hidden;root.querySelector('.schedule-pivot-apply').click();widget.dispose();resolve({});await new Promise(r=>setTimeout(r,20));return {returned,denied,pivots:root.querySelectorAll('.schedule-pivot').length};})()`);
        assert.deepEqual(result, { returned: true, denied: 0, pivots: 0 });
      },
    ),
);
test(
  "the shared builder moves and swaps axes and pivots use paginated filterable results",
  browser,
  () =>
    withBrowserPage(
      '<link rel="stylesheet" href="/app.css"><main><div id="rows">Native records</div></main>',
      async (evaluate) => {
        const result =
          await evaluate(`(async()=>{const {mountSchedulePivot}=await import('/schedule-pivot-view.js');let requested;const root=document.querySelector('main');mountSchedulePivot(root,{key:'synthetic',rows:document.querySelector('#rows'),dimensions:[['side','Side'],['month','Month']],measures:[['quantity','Quantity']],initial:{groupBy:['side','month'],splitBy:['month'],measures:['quantity']},onDenied:()=>{},read:async spec=>{requested=spec;return {spec,rows:130,groups:Array.from({length:130},(_,i)=>({dimensions:{side:{key:String(i),label:'Side '+i},month:{key:'Jan',label:'Jan'}},kind:'Delivery',quantitySpecification:{code:'mwh'},quantityReferenceKind:'quantity_specification',currency:null,quantityLabel:'MWh',currencyLabel:null,rows:1,values:{quantity:{value:String(i),reason:null}}}))};}});
 root.querySelector('.schedule-pivot-apply').click();for(let n=0;n<400&&!root.querySelector('.tabulator-paginator');n++)await new Promise(r=>setTimeout(r,10));
 const page=root.querySelector('.tabulator-paginator')?.textContent,search=!!root.querySelector('input[type=search]');root.querySelector('.schedule-pivot-back').click();document.querySelector('#synthetic-swap-axes').click();return {requested,page,search,row:[...document.querySelectorAll('#synthetic-dimensions input:checked')].map(n=>n.value),column:[...document.querySelectorAll('#synthetic-split-dimensions input:checked')].map(n=>n.value)};})()`);
        assert.deepEqual(result.requested.groupBy, ["side", "month"]);
        assert.ok(result.page);
        assert.equal(result.search, true);
        assert.deepEqual(result.row, ["month"]);
        assert.deepEqual(result.column, ["side"]);
      },
    ),
);

test("the pivot field builder fits a narrow Side pane", browser, () =>
  withBrowserPage(
    '<link rel="stylesheet" href="/app.css"><main style="width:340px"><div id="rows">Native records</div></main>',
    async (evaluate) => {
      const result = await evaluate(
        `(async()=>{const {mountSchedulePivot}=await import('/schedule-pivot-view.js');const root=document.querySelector('main');mountSchedulePivot(root,{key:'narrow',rows:document.querySelector('#rows'),dimensions:[['side','Side'],['month','Operating month'],['state','Quantity state']],measures:[['quantity','Contractual quantity'],['presentValue','Present value']],initial:{groupBy:['side'],splitBy:[],measures:['quantity']},onDenied:()=>{},read:async()=>{throw Error('unused');}});root.querySelector('details').open=true;await new Promise(r=>requestAnimationFrame(r));const panel=root.querySelector('.table-menu-panel');return {width:root.clientWidth,content:panel.scrollWidth,columns:getComputedStyle(root.querySelector('.pivot-builder')).gridTemplateColumns.split(' ').length};})()`,
      );
      assert.ok(result.content <= result.width);
      assert.equal(result.columns, 1);
    },
  ),
);
