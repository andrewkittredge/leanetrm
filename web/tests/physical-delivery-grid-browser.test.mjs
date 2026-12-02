import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";
import { delivery } from "./physical-interval-fixture.mjs";

test(
  "physical delivery pagination filters the complete term and selects the original record",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<link rel="stylesheet" href="/app.css"><main></main>',
      async (evaluate) => {
        const result = await evaluate(`(async()=>{
  const {renderPhysicalDeliveryGrid}=await import('/physical-delivery-grid.js'),{emptyGridLayout}=await import('/data-grid.js');
  const view=${JSON.stringify(delivery)},host=document.querySelector('main');let selected;
  view.rows=Array.from({length:205},(_,i)=>({...view.rows[0],key:String(i),sideCode:i===204?'Last delivery':'First deliveries',period:i<100?'2031-01-01':'2031-02-01'}));
  const grid=renderPhysicalDeliveryGrid(host,'physical','actor',view,'UTC',()=>false,{layout:emptyGridLayout(),onLayout(){},onRowOpen:i=>{selected=i;return true;}});
  const until=async f=>{for(let n=0;n<200;n++){if(f())return;await new Promise(r=>setTimeout(r,10));}throw Error('Expected paginated delivery rows');};
  await until(()=>host.querySelector('.tabulator-row'));const next=host.querySelector('[data-page=next]');if(!next)throw Error('Expected delivery pagination');next.click();await until(()=>host.querySelector('.tabulator-row[data-row-key="100"]'));const paged=true;
  const search=host.querySelector('input[type=search]');search.value='Last delivery';search.dispatchEvent(new Event('input'));await until(()=>host.querySelectorAll('.tabulator-row').length===1);
  host.querySelector('.tabulator-row').click();await until(()=>selected!==undefined);const count=host.querySelector('.table-row-count').textContent;grid.destroy();return {paged,selected,count};
 })()`);
        assert.ok(result.paged);
        assert.equal(result.selected, 204);
        assert.equal(result.count, "1 of 205 rows");
      },
    ),
);
