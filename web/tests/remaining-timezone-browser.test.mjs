import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";
import { readFile } from "node:fs/promises";

const browser = { skip: !browserAvailable, timeout: browserTestTimeout };
const markup = await readFile(
  new URL("../src/index.html", import.meta.url),
  "utf8",
);
test(
  "publication and observation evidence refresh known instant fields while preserving source identities and payment dates",
  browser,
  () =>
    withBrowserPage("<main></main>", async (evaluate) => {
      const result = await evaluate(`(async()=>{
  const {evidenceView}=await import('/evidence-display.js'),{refreshUserTimes}=await import('/user-time-display.js');let zone='UTC';
  const value={expectedReleaseAt:'2026-01-01T00:30:00Z',fixing:{fixingAt:'2026-01-01T00:30:00Z'},paymentAt:'2026-02-01T00:00:00Z',sourceId:'synthetic-source'};
  const node=evidenceView(value,()=>zone);document.querySelector('main').append(node);zone='America/Chicago';refreshUserTimes(document,zone);return {text:node.textContent,value};
 })()`);
      assert.match(
        result.text,
        /Expected Release At: Dec 31, 2025, 6:30 PM CST/,
      );
      assert.match(result.text, /Fixing At: Dec 31, 2025, 6:30 PM CST/);
      assert.match(result.text, /Payment At: 2026-02-01T00:00:00Z/);
      assert.match(result.text, /synthetic-source/);
      assert.equal(result.value.expectedReleaseAt, "2026-01-01T00:30:00Z");
    }),
);
test(
  "TOU publication labels refresh without discarding authored terms",
  browser,
  () =>
    withBrowserPage(
      markup.replace(/<script\b[^>]*>[\s\S]*?<\/script>/g, ""),
      async (evaluate) => {
        const result = await evaluate(`(async()=>{
  const {setupTouProducts}=await import('/tou-products.js');let zone='UTC';
  const reference={catalogId:'catalog',revisionId:'revision',code:'clock'},calendar={...reference,code:'calendar'};
  const version={id:'product',code:'synthetic',version:1,generation:1,state:'published',name:'Synthetic peak',clock:reference,calendar:{revision:{catalogId:'catalog',revisionId:'revision'},code:'calendar'},holidayTreatment:'weekly_mask_explicit_closures_v1',peakStartHour:7,peakEndHour:23,peakSaturday:false,publishedAt:'2026-01-01T00:30:00Z'};
  const widget=setupTouProducts(fn=>fn(),async()=>({versions:[version],contextVersions:[version],clocks:[{reference,kind:'fixed_offset',fixedOffsetSeconds:0}],calendars:[{reference:calendar,coverageFrom:'2025-01-01',coverageTo:'2027-01-01',weekendDays:[],closedDates:[],openDates:[]}],canEdit:true,canPublish:true}),()=>false,()=>zone,async()=>{});
  await widget.load();document.querySelector('#tou-list button[data-definition-id]').click();document.querySelector('#tou-name').value='Unfinished synthetic terms';
  const before=document.querySelector('#tou-list').textContent;zone='America/Chicago';widget.refresh();
  return {before,after:document.querySelector('#tou-list').textContent,name:document.querySelector('#tou-name').value,calendar:document.querySelector('#tou-calendar').value};
 })()`);
        assert.match(result.before, /Jan 1, 2026, 12:30 AM UTC/);
        assert.match(result.after, /Dec 31, 2025, 6:30 PM CST/);
        assert.equal(result.name, "Unfinished synthetic terms");
        assert.equal(result.calendar, "catalog|revision|calendar");
      },
    ),
);
test(
  "physical delivery filters and search use local labels while keeping exact filter identity",
  browser,
  () =>
    withBrowserPage(
      '<link rel="stylesheet" href="/vendor/tabulator.css"><div id="host"></div>',
      async (evaluate) => {
        const result = await evaluate(`(async()=>{
  const {physicalTradeGrid}=await import('/physical-operations-grid.js'),{renderDataGrid,emptyGridLayout}=await import('/data-grid.js');
  const fact={tradeId:'trade',bindingId:'binding',tradeReference:'TR-001',instrumentType:'physical_gas',book:'Synthetic',deliveryFrom:'2026-11-01T06:30:00Z',deliveryTo:'2026-11-01T07:30:00Z',bookedQuantity:null,bookedUnit:null};
  const model=physicalTradeGrid([fact],'America/Chicago'),grid=renderDataGrid(document.querySelector('#host'),'synthetic','synthetic',model.headers,model.rows,model.numeric,()=>false,{keys:model.keys,rowKeys:model.rowKeys,displayRows:model.displayRows,layout:emptyGridLayout(),onLayout(){}});
  await new Promise(r=>setTimeout(r,100));const filter=document.querySelector('[aria-label="Filter Delivery from"]'),label=filter.options[1].textContent;
  filter.value='0';filter.dispatchEvent(new Event('change'));const raw=grid.state().columns[3];
  const search=document.querySelector('.table-search');search.value='CDT';search.dispatchEvent(new Event('input'));await new Promise(r=>setTimeout(r,50));
  return {label,raw,count:document.querySelector('.table-row-count').textContent};
 })()`);
        assert.match(result.label, /Nov 1, 2026, 1:30 AM CDT/);
        assert.equal(result.raw, "2026-11-01T06:30:00Z");
        assert.equal(result.count, "1 of 1 rows");
      },
    ),
);
test(
  "an open trade ticket redraws datetime values in the new profile zone and preserves other draft terms",
  browser,
  () =>
    withBrowserPage("<main></main>", async (evaluate) => {
      const result = await evaluate(`(async()=>{
  const {setupTicket}=await import('/ticket-controller.js'),{refreshUserTimes}=await import('/user-time-display.js');let zone='UTC';const inspections=[];
  const f=(id,type)=>({id,label:id,meaning:'Synthetic term',type,unit:null,state:'editable',required:false,band:null,choices:null,dependsOn:[],lookup:null,soon:null,rule:null});
  const description={product:'synthetic_flow',version:1,rowShape:'flow',tradeFields:[f('at','datetime'),f('memo','text')],sideLimits:[],levels:['month'],modes:['new'],tabs:[],tradeColumns:[],sides:[]};
  const api=async(path,body)=>{if(path==='tickets/description')return description;if(path==='time/inspect'){inspections.push(body);return {candidates:[{instant:'2026-01-01T15:00:00Z'}]};}if(path==='tickets/preview')return {schedule:null,summaries:[],scheduleRefusal:{code:'schedule_view',message:'No schedule'},links:[]};throw Error(path);};
  const ticket=setupTicket(document.querySelector('main'),{api,zone:()=>zone,actor:()=>'synthetic',context:()=>({}),product:'synthetic_flow',instant:at=>at,initialDraft:{product:'synthetic_flow',version:1,trade:{at:'2026-01-01T00:30:00Z',memo:'Unsaved synthetic terms'},sides:[]},booked(){}});
  for(let n=0;n<100&&!document.querySelector('[data-field=at] input');n++)await new Promise(r=>setTimeout(r,10));
  zone='America/Chicago';refreshUserTimes(document,zone);const input=document.querySelector('[data-field=at] input');
  const value=input.value,label=input.getAttribute('aria-label'),memo=document.querySelector('[data-field=memo] input').value;
  input.value='2026-01-01T09:00';input.dispatchEvent(new Event('change'));await new Promise(r=>setTimeout(r,0));ticket.destroy();return {value,label,memo,inspections};
 })()`);
      assert.equal(result.value, "2025-12-31T18:30");
      assert.match(result.label, /America\/Chicago/);
      assert.equal(result.memo, "Unsaved synthetic terms");
      assert.deepEqual(result.inspections, [
        { localTime: "2026-01-01T09:00", timeZone: "America/Chicago" },
      ]);
    }),
);
test(
  "an open retained gas exercise uses the changed profile clock and refreshes deadline labels",
  browser,
  () =>
    withBrowserPage("<main></main>", async (evaluate) => {
      const result = await evaluate(`(async()=>{
  const {readGasView}=await import('/gas-trade-view.js'),{refreshUserTimes}=await import('/user-time-display.js');let zone='UTC';const calls=[];
  const action={allowed:true,label:'Record exercise',preparePath:'/api/gas/exercise/prepare',recordPath:'/api/gas/exercise/record',tradeId:'trade',instrumentId:'binding',expectedRevision:1,readContextId:'context',periods:[{right:0,from:'2026-02-01',to:'2026-02-02',exerciseAt:'2026-01-31T16:00:00Z',previousId:null,previousOutcome:null}],outcomes:[{value:'exercised',label:'Exercised'}]};
  const description={product:'physical_gas',version:1,rowShape:'flow',tradeFields:[],sideLimits:[],levels:['day'],modes:['booked'],tabs:[],tradeColumns:[],sides:[{kind:'physical',pill:'Physical',colour:'gas',min:1,initial:1,max:1,fields:[],columns:[]}]};
  const api=async(path,body)=>{calls.push({path,body});if(path==='trading/gas')return {head:{revision:1,instrument_id:'binding',payment_at:'2026-03-01T00:00:00Z'},physical:[],components:[],amend:{allowed:false},hasExerciseRights:true,sideGroups:[{instrumentId:'instrument',bindingId:'binding',label:'Synthetic instrument',sides:[{slot:0,sideId:'side',label:'Synthetic right',roleLabel:'Physical',directionLabel:'Receive',overviewSections:[{label:'Terms',values:[{label:'Basis',value:'Synthetic'}]}]}]}]};
   if(path==='tickets/description')return description;if(path==='tickets/trade')return {draft:{product:'physical_gas',version:1,trade:{},sides:[{kind:'physical',code:'physical-1',values:{}}]},schedule:null,summaries:[],groups:[{right:0,from:'2026-02-01',to:'2026-02-02',state:'exercised',forwardSum:'1',counted:'1',inputs:null}],currency:'USD',scheduleRefusal:{code:'schedule_view',message:'Synthetic'},quantityUnit:'MMBtu',links:[],snapshotId:'frame',sideSlots:{'physical-1':0},context:{contextId:'context',effectiveOn:'2026-01-01',knownAt:'2026-01-01T00:00:00Z'},actions:{amend:{allowed:false},closeOut:{allowed:false},record:{allowed:false},recordExercise:action}};
   if(path==='time/inspect')return {candidates:[{instant:'2026-01-01T15:00:00Z',offset:'-06:00'}]};if(path.endsWith('/prepare'))throw Object.assign(Error('Synthetic review stop'),{code:'exercise_election'});throw Error(path);};
  const detail=await readGasView(api,{snapshotId:'frame',knowledgeMode:'current'},{tradeId:'trade',bindingId:'binding',revision:'1',booking:{},executedAt:'2025-12-01T12:00:00Z',unavailableReason:null},{zone:()=>zone,actor:()=>'synthetic',onDenied(){},allowExercise:true});
  const close=detail.view(zone).schedules(document.querySelector('main'));for(let n=0;n<100&&!document.querySelector('.ticket-record-exercise');n++)await new Promise(r=>setTimeout(r,10));
  if(!document.querySelector('.ticket-record-exercise'))throw Error(document.querySelector('main').textContent);document.querySelector('.ticket-record-exercise').click();const form=document.querySelector('.ticket-exercise-action');
  const set=(name,value)=>{const field=form.elements.namedItem(name);field.value=value;field.dispatchEvent(new Event('change',{bubbles:true}));};
  for(const [name,value]of Object.entries({right:'0',firstPeriod:'2026-02-01',lastPeriod:'2026-02-01',outcome:'exercised',evidence:'Synthetic notice'}))set(name,value);
  zone='America/Chicago';refreshUserTimes(document,zone);const deadline=form.elements.namedItem('firstPeriod').selectedOptions[0].textContent;
  set('effectiveAt','2026-01-01T09:00');form.requestSubmit();await new Promise(r=>setTimeout(r,30));close();
  return {deadline,inspect:calls.find(c=>c.path==='time/inspect')?.body,prepared:calls.find(c=>c.path.endsWith('/prepare'))?.body};
 })()`);
      assert.match(result.deadline, /Jan 31, 2026, 10:00 AM CST/);
      assert.deepEqual(result.inspect, {
        localTime: "2026-01-01T09:00",
        timeZone: "America/Chicago",
      });
      assert.equal(result.prepared.effectiveAt, "2026-01-01T15:00:00Z");
    }),
);
test(
  "assistant proposal cutoff follows profile changes while its exact authorization payload stays intact",
  browser,
  () =>
    withBrowserPage("<main></main>", async (evaluate) => {
      const result = await evaluate(`(async()=>{
  const {setupAssistantActions}=await import('/assistant-actions.js'),{refreshUserTimes}=await import('/user-time-display.js');
  const at='2026-01-01T00:30:00Z';let zone='America/Chicago';
  const actions=setupAssistantActions({zone:()=>zone,identity:()=>'synthetic',changed:async()=>{},api:async()=>({operation:'synthetic.review',body:{knownAt:at},parameters:{},context:{mode:'historical',cutoff:at,frameId:'frame'}})});
  await actions.review({turnId:'turn',step:1});const before=document.querySelector('dialog').textContent,payload=document.querySelector('pre').textContent;
  zone='Asia/Tokyo';refreshUserTimes(document,zone);return {before,after:document.querySelector('dialog').textContent,payload,afterPayload:document.querySelector('pre').textContent};
 })()`);
      assert.match(
        result.before,
        /Prepared using knowledge through Dec 31, 2025, 6:30 PM CST/,
      );
      assert.match(
        result.after,
        /Prepared using knowledge through Jan 1, 2026, 9:30 AM GMT\+9/,
      );
      assert.equal(result.payload, result.afterPayload);
      assert.match(result.payload, /2026-01-01T00:30:00Z/);
    }),
);
test(
  "captured-price knowledge cutoff uses the profile clock and sends the resolved instant",
  browser,
  () =>
    withBrowserPage("<main></main>", async (evaluate) => {
      const result = await evaluate(`(async()=>{
  const {setupPowerPublicationPreview}=await import('/power-publication-preview.js');
  const calls=[],publication={key:{catalogId:'catalog',id:'publication',version:1},implementation:'power_captured_hourly_v1',indices:[{key:{revision:{catalogId:'reference',revisionId:'revision'},code:'index'}}]};
  let work=Promise.resolve(),failure,release;
  const widget=setupPowerPublicationPreview(document.querySelector('main'),{zone:()=>'America/Chicago',identity:()=>'synthetic',snapshot:()=>'snapshot',historical:()=>false,busy:()=>false,act:fn=>work=fn().catch(e=>failure=e.message),api:async(path,body)=>{
   calls.push({path,body});
   if(path==='power-imports')return {sources:[{id:'source',name:'Synthetic source',provider:'PJM',market:'DA',minutes:60}]};
   if(path==='time/inspect')return body.localTime==='2026-07-01T14:15'?{candidates:[{instant:'2026-07-01T19:15:00Z',offset:'-05:00'}]}:new Promise(resolve=>release=resolve);
   if(path==='price-publications/power/preview')return {...body,unitLabel:'USD/MWh',publication:publication.key,index:publication.indices[0].key,source:{id:'source'},contextId:'context',publicationStatus:'collected',contractuallyFinal:false,bindingSaved:false,expectedIntervals:0,missingIntervals:0,rows:[]};
   throw Error(path);
  }},()=>publication);
  widget.reset();document.querySelector('#power-publication-load-sources').click();await work;
  for(const [id,value]of Object.entries({'index':'index','source':'source','market':'DA','from':'2026-07-01','through':'2026-07-01','known':'2026-07-01T14:15'})){
   const input=document.querySelector('#power-publication-'+id);input.value=value;input.dispatchEvent(new Event('input',{bubbles:true}));
  }
  document.querySelector('#power-publication-check').click();await work;
  const input=document.querySelector('#power-publication-known'),initialFailure=failure;input.value='2026-07-01T14:16';input.dispatchEvent(new Event('input',{bubbles:true}));
  document.querySelector('#power-publication-check').click();document.querySelector('#power-publication-from').value='2026-07-02';document.querySelector('#power-publication-from').dispatchEvent(new Event('input',{bubbles:true}));
  release({candidates:[{instant:'2026-07-01T19:16:00Z',offset:'-05:00'}]});await work;
  return {calls,failure:initialFailure,previewCount:calls.filter(c=>c.path==='price-publications/power/preview').length,type:input.type,label:input.parentElement.textContent};
 })()`);
      assert.equal(result.failure, undefined);
      assert.equal(
        result.previewCount,
        1,
        "editing the request during time resolution cannot submit stale terms",
      );
      assert.equal(result.type, "datetime-local");
      assert.match(result.label, /America\/Chicago/);
      assert.deepEqual(
        result.calls.find((c) => c.path === "time/inspect")?.body,
        { localTime: "2026-07-01T14:15", timeZone: "America/Chicago" },
      );
      assert.equal(
        result.calls.find((c) => c.path === "price-publications/power/preview")
          ?.body.knownAt,
        "2026-07-01T19:15:00Z",
      );
    }),
);
