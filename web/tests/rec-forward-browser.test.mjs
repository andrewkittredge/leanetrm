import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";
import { recFieldLayout, savedSideGroups } from "./side-layout-fixtures.mjs";
test(
  "REC assignment choices distinguish product and generation vintage from a shared pricing contract",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<main id="host"></main>', async (evaluate) => {
      const result = await evaluate(`(async()=>{
  const {setupRecForward}=await import('/rec-forward-view.js');
  const host=document.getElementById('host');let last=Promise.resolve();
  const label='synthetic_shared_mark · 2031-01-01 to 2031-02-01 · USD/E_A',price={curveCode:'shared_mark',curveName:'synthetic_shared_mark',priceUnitLabel:'USD/E_A',deliveryFrom:'2031-01-01',deliveryTo:'2031-02-01'};
  const catalog={ownerId:'owner',snapshotId:'frame',contextId:'cert',knownAt:'2026-11-16T00:00:00Z',definitionRevisionId:'dr',
   assignments:[
    {code:'solar_vintage',productCode:'synthetic_solar',vintageFrom:'2023-01-01',vintageTo:'2024-01-01',quantityCode:'certs',currencyCode:'usd',label,...price},
    {code:'wind_vintage',productCode:'synthetic_wind',vintageFrom:'2024-01-01',vintageTo:'2025-01-01',quantityCode:'certs',currencyCode:'usd',label,...price}],
   quotes:[],priceContracts:[],books:[],legalEntities:[],counterparties:[],paymentImplementation:'monthly_payment_date_rules_v1',
   calendarImplementation:'side_calendar_policy_v1',convention:'rec_forward_v1',canBook:false};
  catalog.fieldLayout=${JSON.stringify(recFieldLayout)};
  const widget=setupRecForward(host,{zone:()=> 'America/Chicago',api:async path=>{if(path==='rec/trades/catalog')return catalog;throw Error(path);},
   act:work=>last=work(),busy:()=>false,identity:()=> 'assignment-labels',snapshots:()=>[{id:'frame',label:'Synthetic financial close'}],
   context:snapshotId=>({snapshotId,convention:'rec_forward_v1',knowledgeMode:'current'}),changed:()=>{}});
  const field=title=>[...host.querySelectorAll('label')].find(n=>n.firstChild.textContent===title).querySelector('select');
  widget.load();field('REC financial market close').value='frame';
  [...host.querySelectorAll('button')].find(n=>n.textContent==='Load REC trade choices').click();await last;
  const select=field('REC asset and generation-vintage assignment');
  return {sideGroups:[...host.querySelectorAll('[data-field-layout-group]')].map(group=>group.dataset.fieldLayoutGroup),selected:select.value,choices:[...select.options].filter(n=>n.value).map(n=>({value:n.value,label:n.textContent}))};
 })()`);
      assert.equal(
        result.selected,
        "",
        "loading explicit assignments must not choose a product or vintage",
      );
      assert.deepEqual(result.sideGroups, [
        "agreement",
        "delivery",
        "consideration",
      ]);
      assert.deepEqual(result.choices, [
        {
          value: "solar_vintage",
          label:
            "Synthetic Solar · generation vintage 2023-01-01 through exclusive 2024-01-01 · Synthetic Shared Mark · 2031-01-01 to 2031-02-01 · USD/E_A",
        },
        {
          value: "wind_vintage",
          label:
            "Synthetic Wind · generation vintage 2024-01-01 through exclusive 2025-01-01 · Synthetic Shared Mark · 2031-01-01 to 2031-02-01 · USD/E_A",
        },
      ]);
    }),
);
test(
  "REC forward reviews an explicit qualified asset and preserves trade identity through an uncertain book",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<main id="host"></main>', async (evaluate) => {
      const result = await evaluate(
        `(async()=>{const {setupRecForward}=await import('/rec-forward-view.js');const host=document.getElementById('host'),calls=[];let last=Promise.resolve(),receipt,unknown=true;const catalog={ownerId:'owner',snapshotId:'frame',contextId:'cert',knownAt:'2026-11-16T00:00:00Z',definitionRevisionId:'dr',referenceCatalogId:'rc',referenceRevisionId:'rr',products:[{code:'product',name:'Synthetic qualified REC'}],assignments:[{code:'assignment',productCode:'product',vintageFrom:'2025-01-01',vintageTo:'2026-01-01',curveCode:'asset',contractId:'mark',quoteCode:'quote',currencyCode:'usd',quantityCode:'certs',deliveryFrom:'2031-01-01T00:00:00Z',deliveryTo:'2032-01-01T00:00:00Z',label:'Synthetic qualified REC · 2025 generation'}],quotes:[{code:'quote',label:'USD per qualified certificate',quantityCode:'certs',currencyCode:'usd'}],priceContracts:[],paymentImplementation:'monthly_payment_date_rules_v1',calendarImplementation:'side_calendar_policy_v1',convention:'rec_forward_v1',books:[{id:'b',name:'Book'}],legalEntities:[{id:'e',revision:2,name:'Entity'}],counterparties:[{id:'c',revision:3,name:'Counterparty'}],canBook:true,fieldLayout:${JSON.stringify(recFieldLayout)}};const preview={snapshotId:'frame',contextId:'cert',knownAt:catalog.knownAt,convention:'rec_forward_v1',productCode:'product',vintageFrom:'2025-01-01',vintageTo:'2026-01-01',deliveryFrom:'2031-01-15T00:00:00Z',deliveryTo:'2031-01-16T00:00:00Z',quantity:{numerator:'100',denominator:'1'},valuation:{measure:'rec_contractual_present_value',perspective:'trade_holder',currency:{code:'usd'},value:{numerator:'17',denominator:'3'},sides:[{name:'physical_delivery',coefficient:'-1',grossValue:{numerator:'1',denominator:'1'},contribution:{numerator:'-1',denominator:'1'},rows:[]},{name:'consideration',coefficient:'1',grossValue:{numerator:'20',denominator:'3'},contribution:{numerator:'20',denominator:'3'},rows:[]}]},limitations:['No registry action.']};const api=async(path,body)=>{calls.push({path,body:structuredClone(body)});if(path==='rec/trades/catalog')return catalog;if(path==='time/inspect'){const instants={'2031-01-14T18:00':'2031-01-15T00:00:00Z','2031-01-15T18:00':'2031-01-16T00:00:00Z'};return {candidates:[{instant:instants[body.localTime],offset:'-06:00'}]};}if(path==='rec/trades/preview'||path==='rec/trades/valuation')return preview;if(path==='amounts/display')return body.map(x=>x.value);if(path==='rec/trades/book'){receipt={operationId:body.operationId,tradeId:body.tradeId,revision:1,tradeReference:'REC1',changed:true};if(unknown){unknown=false;throw Object.assign(Error('Reply unknown'),{code:'response_unknown'});}return receipt;}if(path==='rec/trades/status')return receipt??null;if(path==='rec/trades/get')return {tradeId:receipt.tradeId,revision:1,instrumentId:'synthetic-binding',tradeReference:'REC1',sides:[],sideGroups:${JSON.stringify(savedSideGroups("synthetic-binding", ["Contractual certificate delivery", "Contractual cash consideration"]))}};throw Error(path);};const widget=setupRecForward(host,{zone:()=> 'America/Chicago',api,act:work=>last=(async()=>{try{await work();}catch(error){}})(),busy:()=>false,identity:()=> 'alpha',snapshots:()=>[{id:'frame',label:'Synthetic market close'}],context:snapshotId=>({snapshotId,convention:'rec_forward_v1',knowledgeMode:'current'}),changed:()=>{}});const field=t=>[...host.querySelectorAll('label')].find(n=>n.firstChild.textContent===t).querySelector('input,select');const set=(t,v)=>{const n=field(t);n.value=v;n.dispatchEvent(new Event('change',{bubbles:true}));};const click=async t=>{[...host.querySelectorAll('button')].find(n=>n.textContent===t).click();await last;};widget.load();const blank=field('REC financial market close').value==='';set('REC financial market close','frame');await click('Load REC trade choices');for(const [t,v]of Object.entries({'REC asset and generation-vintage assignment':'assignment','REC delivery from':'2031-01-14T18:00','REC delivery exclusive end':'2031-01-15T18:00','REC certificate quantity':'100','REC physical direction':'deliver','REC consideration direction':'receive','REC consideration pricing':'fixed','REC consideration quote':'quote','REC consideration fixed price':'7.000000000001','REC consideration payment convention':'monthly_calendar_unadjusted','REC payment calendar days after delivery month':'18','REC Side calendars':'not_applicable','REC discounting':'undiscounted','REC trade book':'b','REC legal entity':JSON.stringify(['e',2]),'REC counterparty':JSON.stringify(['c',3]),'REC trade date':'2026-11-15','REC trade convention':'rec_forward_v1'}))set(t,v);await click('Review REC forward');const timing=[...host.querySelectorAll('details')].map(d=>({side:d.querySelector('summary').textContent,columns:[...d.querySelectorAll('th')].map(n=>n.textContent)}));await click('Book REC forward');const body=calls.find(x=>x.path==='rec/trades/book').body;await click('Check REC trade command');widget.reset();await widget.inspect('frame',body.tradeId,1);return {timing,inspected:calls.filter(x=>x.path==='rec/trades/get').at(-1).body,blank,body,status:calls.find(x=>x.path==='rec/trades/status').body,cleared:!widget.unconfirmed(),shown:host.textContent.includes('REC1')};})()`,
      );
      assert.equal(
        result.timing
          .find((t) => t.side.startsWith("physical delivery"))
          .columns.includes("Delivery value"),
        true,
      );
      assert.equal(
        result.timing
          .find((t) => t.side.startsWith("consideration"))
          .columns.includes("Payment date"),
        true,
      );
      assert.equal(result.inspected.context.snapshotId, "frame");
      assert.equal(result.inspected.revision, 1);
      assert.equal(result.blank, true);
      assert.equal(result.body.terms.deliveryFrom, "2031-01-15T00:00:00Z");
      assert.equal(result.body.terms.deliveryTo, "2031-01-16T00:00:00Z");
      assert.equal(result.body.terms.productCode, "product");
      assert.equal(result.body.terms.vintageFrom, "2025-01-01");
      assert.equal(result.body.terms.quantity, "100");
      assert.equal(
        result.body.terms.consideration.fixedPrice,
        "7.000000000001",
      );
      assert.equal(
        result.body.terms.calendarPolicy.implementation,
        "side_calendar_policy_v1",
      );
      assert.equal(result.body.terms.calendarPolicy.delivery.applicable, false);
      assert.notEqual(result.body.tradeId, result.body.operationId);
      assert.equal(result.status.operationId, result.body.operationId);
      assert.equal(result.status.ownerId, "owner");
      assert.equal(result.body.context.knowledgeMode, "current");
      assert.equal(result.cleared, true);
      assert.equal(result.shown, true);
    }),
);
