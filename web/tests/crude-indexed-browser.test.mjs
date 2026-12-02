import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  withBrowserPage,
  browserTestTimeout,
} from "./browser-page.mjs";

test(
  "assessment entry explains missing published clocks and recovers only with an explicit selection",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await withBrowserPage('<main id="host"></main>', async (evaluate) => {
      const result = await evaluate(`(async()=>{
   const {crudeAssessmentFields}=await import('/crude-assessment-fields.js');let calls=0;
   const ui=crudeAssessmentFields({api:async()=>{calls++;},act:async f=>f(),changed:()=>{},context:()=>({}),assignment:()=>undefined,calendar:()=>({})});
   document.querySelector('#host').append(ui.element);ui.setCatalog({sources:[],clocks:[]});ui.sync(true,false);
   const button=document.querySelector('[data-action=dates]'),clock=document.querySelector('[name=clock]'),state=document.querySelector('[data-state]');
   button.click();const empty={disabled:button.disabled,message:state.textContent,calls};
   document.querySelector('[name=pricingMonth]').dispatchEvent(new Event('change',{bubbles:true}));const afterEdit=state.textContent;
   ui.setCatalog({sources:[],clocks:[{reference:{revision:{catalogId:'catalog',revisionId:'revision'},code:'captured'},name:'Captured clock'}]});ui.sync(true,false);
   const available={disabled:button.disabled,selected:clock.value,message:state.textContent};ui.sync(true,true);const locked=button.disabled;
   ui.setCatalog({sources:[],clocks:[]});ui.sync(true,false);return{empty,afterEdit,available,locked,disabledAgain:button.disabled};
  })()`);
      assert.equal(result.empty.disabled, true);
      assert.equal(result.empty.calls, 0);
      assert.match(result.empty.message, /published clock rules/);
      assert.match(result.empty.message, /reference revision/);
      assert.equal(result.afterEdit, result.empty.message);
      assert.equal(result.available.disabled, false);
      assert.equal(result.available.selected, "");
      assert.doesNotMatch(result.available.message, /unavailable/);
      assert.equal(result.locked, true);
      assert.equal(result.disabledAgain, true);
    });
  },
);

for (const staleCode of [
  "crude_indexed_preview_changed",
  "crude_indexed_context",
])
  test(
    "stale first-final " +
      staleCode +
      " compares rejected source identities and allocated cash stays one command",
    { skip: !browserAvailable, timeout: browserTestTimeout },
    async () => {
      await withBrowserPage(
        '<div id="editor-shelf"></div><main id="host"></main>',
        async (evaluate) => {
          const result = await evaluate(`(async()=>{
   const {setupCrudeIndexedOperations}=await import('/crude-indexed-operations.js');
   let source='reviewed-source',actor='trader',failure;const jobs=[],calls=[],queued=[];
   const data={context:{},historical:false,state:{version:6,canWrite:true,head:{revision:1},assessment:{provisional_due_at:'2027-02-02T00:00:00Z',final_due_at:'2027-02-05T00:00:00Z'},receipts:[{id:'receipt',quantity:'1000',business_key:'Cargo',effective_at:'2027-01-15T12:00:00Z'}],determinations:[],documents:[],invoices:[],cashPayments:[],creditApplications:[]},display:{quantityUnit:'bbl',currency:'USD'},physical:{accepted:'1000',remaining:'0',owned:'1000'},cash:{payable:'-16000',receivable:'0',paid:'-60000',unissuedPayable:'0',unissuedReceivable:'0',balances:[{determinationId:'original',documentId:'invoice',amount:'-75000',paid:'-60000',applied:'0',open:'-15000',dueAt:'2027-02-02T00:00:00Z'},{determinationId:'adjustment',documentId:'note',amount:'-1000',paid:'0',applied:'0',open:'-1000',dueAt:'2027-02-05T00:00:00Z'}]},fee:null};
   const ui=setupCrudeIndexedOperations({api:async(path,body)=>{calls.push({path,body});if(path.endsWith('/read'))return structuredClone(data);if(path==='time/inspect')return{candidates:[{instant:'2027-02-01T15:00:00Z',offset:'+00:00'}]};return{previewHash:'a'.repeat(64),calculation:{unchanged:false,data:path.includes('/payment/')?{amount:body.amount,allocations:body.allocations}:{receiptId:'receipt',price:{numerator:'76',denominator:'1',observations:[{ordinal:0,sourceCatalogId:'catalog',observationId:source,observedAt:'2027-01-01T12:00:00Z',value:'74'}]}}}};},act:async f=>{const j=f().catch(e=>failure=e.code);jobs.push(j);await j;},busy:()=>false,actor:()=>actor,zone:()=>'UTC',context:()=>({knowledgeMode:'current'}),retained:()=>undefined,host:()=>document.querySelector('#host'),queue:async c=>{if(c.path.endsWith('/determination'))throw Object.assign(Error('Sources changed'),{code:${JSON.stringify(staleCode)}});queued.push(c);},pending:()=>undefined,changed:()=>{}});
   const field=n=>document.querySelector('[name="'+n+'"]'),edit=(n,v)=>{field(n).value=v;field(n).dispatchEvent(new Event('change',{bubbles:true}));},review=async()=>{document.querySelector('[data-command]').dispatchEvent(new Event('submit',{cancelable:true}));await Promise.all(jobs.splice(0));};
   await ui.open('trade','2027-02-01');for(const [n,v]of Object.entries({kind:'determination',businessKey:'Final',effectiveAt:'2027-02-01T15:00',evidence:'Certificate',receipt:'receipt',stage:'final',dueAt:'2027-02-05'}))edit(n,v);
   await review();document.querySelector('[data-record]').click();await Promise.all(jobs.splice(0));const rejectedDisabled=document.querySelector('[data-record]').disabled;
   source='replacement-source';await review();const comparison=document.querySelector('[data-preview]').textContent;
   edit('evidence','Edited economic review');await review();const editedComparison=document.querySelector('[data-preview]').textContent;
   edit('kind','payment');edit('paymentMode','allocated');edit('amount','-16000');for(const [id,value]of [['original','-15000'],['adjustment','-1000']]){const input=document.querySelector('[data-allocation="'+id+'"]');input.value=value;input.dispatchEvent(new Event('input',{bubbles:true}));}
   await review();document.querySelector('[data-record]').click();await Promise.all(jobs.splice(0));actor='different';ui.sync();
   return{failure,rejectedDisabled,comparison,editedComparison,queued,hidden:document.querySelector('[data-command]').hidden};
  })()`);
          assert.equal(result.failure, staleCode);
          assert.equal(result.rejectedDisabled, true);
          assert.match(result.comparison, /reviewed-source/);
          assert.match(result.comparison, /replacement-source/);
          assert.match(result.comparison, /previously reviewed/);
          assert.doesNotMatch(result.editedComparison, /previously reviewed/);
          assert.equal(result.hidden, true);
          assert.equal(result.queued.length, 1);
          assert.equal(result.queued[0].body.amount, "-16000");
          assert.deepEqual(result.queued[0].body.allocations, [
            { determinationId: "original", amount: "-15000" },
            { determinationId: "adjustment", amount: "-1000" },
          ]);
        },
      );
    },
  );

test(
  "indexed operations preserve booked due coordinates, fee direction and review scope",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await withBrowserPage(
      '<div id="editor-shelf"></div><main id="host"></main>',
      async (evaluate) => {
        const result = await evaluate(`(async()=>{
   const {setupCrudeIndexedOperations}=await import('/crude-indexed-operations.js');
   window.jobs=[];window.calls=[];window.queued=[];window.actor='synthetic';window.zone='UTC';window.header={knowledgeMode:'current'};
   const data={context:{},at:'2027-02-01T23:59:59Z',historical:false,state:{version:4,canWrite:true,head:{revision:1,quantity_unit:'bbl'},assessment:{provisional_due_at:'2027-02-02T15:30:00.123456Z',final_due_at:'2027-02-05T18:00:00Z'},
    receipts:[{id:'receipt',business_key:'Receipt',quantity:'1000',effective_at:'2027-01-15T12:00:00Z',evidence:'Certificate'}],determinations:[],documents:[],invoices:[{id:'fee',business_key:'Fee'}],cashPayments:[],creditApplications:[]},
    display:{quantityUnit:'bbl',currency:'USD'},physical:{accepted:'1000',remaining:'0',owned:'1000'},cash:{currency:'USD',payable:'0',receivable:'0',paid:'0',unissuedPayable:'0',unissuedReceivable:'0',balances:[]},
    fee:{invoiced:'-10',paid:'0',uninvoiced:'0',invoices:[{invoiceId:'fee',amount:'-10',paid:'0',open:'-10',dueAt:'2027-02-05T00:00:00Z'}]}};
   window.ui=setupCrudeIndexedOperations({api:async(path,body)=>{calls.push({path,body});
    if(path==='crude/indexed/read')return structuredClone(data);
    if(path==='time/inspect')return{candidates:[{instant:'2027-02-01T15:00:00Z',offset:'+00:00'}]};
    return{previewHash:'a'.repeat(64),calculation:{unchanged:false,data:path.includes('fee_')?{amount:'10',direction:-1}:{dueAt:body.dueAt}}};},
    act:async f=>{const job=f();jobs.push(job);await job;},busy:()=>false,actor:()=>actor,zone:()=>zone,context:()=>header,retained:()=>undefined,host:()=>document.querySelector('#host'),queue:async c=>queued.push(c),pending:()=>undefined,changed:()=>{}});
   await ui.open('trade');const field=n=>document.querySelector('[name="'+n+'"]');
   field('businessDate').value='2027-02-01';document.querySelector('[data-read]').dispatchEvent(new Event('submit',{cancelable:true}));await Promise.all(jobs.splice(0));
   const edit=(name,value)=>{field(name).value=value;field(name).dispatchEvent(new Event('change',{bubbles:true}));};
   const review=async()=>{document.querySelector('[data-command]').dispatchEvent(new Event('submit',{cancelable:true}));await Promise.all(jobs.splice(0));};
   for(const [name,value]of Object.entries({kind:'determination',businessKey:'Ordinary cash',effectiveAt:'2027-02-01T15:00',evidence:'Certificate',receipt:'receipt',stage:'provisional',dueAt:'2027-02-02'}))edit(name,value);
   await review();const provisional=calls.at(-1).body.dueAt;
   edit('stage','final');edit('dueAt','2027-02-05');await review();const final=calls.at(-1).body.dueAt;
   edit('kind','fee_payment');edit('feeInvoice','fee');edit('amount','-10');await review();const feeReview=document.querySelector('[data-preview]').textContent;
   zone='America/Chicago';ui.sync();const zoneInvalidated=document.querySelector('[data-record]').disabled;
   edit('effectiveAt','2027-02-01T09:00');await review();actor='another';ui.sync();
   return{provisional,final,feeReview,zoneInvalidated,actorInvalidated:document.querySelector('[data-record]').disabled,commandHidden:document.querySelector('[data-command]').hidden};
  })()`);
        assert.equal(result.provisional, "2027-02-02T15:30:00.123456Z");
        assert.equal(result.final, "2027-02-05T18:00:00Z");
        assert.match(result.feeReview, /Pay/);
        assert.equal(result.zoneInvalidated, true);
        assert.equal(result.actorInvalidated, true);
        assert.equal(result.commandHidden, true);
      },
    );
  },
);

test(
  "indexed cash uses an explicit operating date, reviewed exact sources and entered correction due date",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await withBrowserPage(
      '<div id="editor-shelf"></div><main id="host"></main>',
      async (evaluate) => {
        const result = await evaluate(`(async()=>{
   const {setupCrudeIndexedOperations}=await import('/crude-indexed-operations.js');
   window.jobs=[];window.calls=[];window.queued=[];
   const data={context:{},at:'2027-02-01T23:59:59Z',historical:false,state:{version:4,canWrite:true,head:{revision:1,quantity_unit:'bbl'},assessment:{provisional_due_at:'2027-02-02T00:00:00Z',final_due_at:'2027-02-05T00:00:00Z'},
    receipts:[{id:'receipt',business_key:'Synthetic receipt',quantity:'1000',effective_at:'2027-01-15T12:00:00Z',evidence:'Synthetic certificate'}],determinations:[],documents:[],invoices:[],cashPayments:[],creditApplications:[]},
    display:{quantityUnit:'bbl',currency:'USD'},physical:{accepted:'1000',remaining:'0',owned:'1000'},cash:{currency:'USD',payable:'0',receivable:'0',paid:'0',unissuedPayable:'0',unissuedReceivable:'0',balances:[]},fee:null};
   const ui=setupCrudeIndexedOperations({api:async(path,body)=>{calls.push({path,body});
    if(path==='crude/indexed/read')return structuredClone(data);
    if(path==='time/inspect')return{candidates:[{instant:'2027-02-01T15:00:00Z',offset:'+00:00'}]};
    if(path==='crude/indexed/determination/preview')return{previewHash:'a'.repeat(64),calculation:{unchanged:false,data:{receiptId:'receipt',contribution:'2000',roundedTotal:'-74000',dueAt:'2027-02-10T00:00:00Z',price:{numerator:'74',denominator:'1',observations:[{ordinal:0,observedAt:'2027-01-31T12:00:00Z',value:'72',observationId:'actual'}]}}}};
    throw Error(path);},act:async f=>{const job=f();jobs.push(job);await job;},busy:()=>false,actor:()=>'synthetic',zone:()=>'America/Chicago',context:()=>({knowledgeMode:'current'}),retained:()=>undefined,host:()=>document.querySelector('#host'),queue:async c=>queued.push(c),pending:()=>undefined,changed:()=>{}});
   await ui.open('trade');const automaticReads=calls.length;
   const field=n=>document.querySelector('[name="'+n+'"]');field('businessDate').value='2027-02-01';document.querySelector('[data-read]').dispatchEvent(new Event('submit',{cancelable:true}));await Promise.all(jobs.splice(0));
   for(const [name,value]of Object.entries({kind:'determination',businessKey:'Synthetic correction',effectiveAt:'2027-02-01T09:00',evidence:'Synthetic price correction',receipt:'receipt',stage:'final',dueAt:'2027-02-10'})){field(name).value=value;field(name).dispatchEvent(new Event('change',{bubbles:true}));}
   document.querySelector('[data-command]').dispatchEvent(new Event('submit',{cancelable:true}));await Promise.all(jobs.splice(0));
   const review=document.querySelector('[data-preview]').textContent;document.querySelector('[data-record]').click();await Promise.all(jobs.splice(0));
   return{automaticReads,calls,queued,review,dates:document.querySelector('[data-ledger]').textContent};
  })()`);
        assert.equal(result.automaticReads, 0);
        assert.equal(result.calls[0].body.context.effectiveOn, "2027-02-01");
        assert.match(result.review, /Feb 10, 2027/);
        assert.match(result.review, /2000/);
        assert.match(result.dates, /Feb 5, 2027/);
        assert.equal(result.queued.length, 1);
        const command = result.queued[0];
        assert.equal(command.path, "crude/indexed/determination");
        assert.equal(command.body.receiptId, "receipt");
        assert.equal(command.body.expectedVersion, 4);
        assert.equal(command.body.dueAt, "2027-02-10T00:00:00Z");
        assert.equal(command.body.previewHash, "a".repeat(64));
      },
    );
  },
);

test(
  "assessment ticket retains backend publication dates and explicit per-date forecast identities",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await withBrowserPage('<main id="host"></main>', async (evaluate) => {
      const result = await evaluate(`(async()=>{
   const {crudeAssessmentFields}=await import('/crude-assessment-fields.js');window.jobs=[];
   const ref={revision:{catalogId:'exact-catalog',revisionId:'exact-revision'},code:'published-clock'};
   const sources=[{curve:'actual',contractId:'a',seriesId:'s1',name:'Synthetic actual',deliveryFrom:'2027-01-01',deliveryTo:'2027-02-01',source:'fixture',role:'trader_mark'},
    {curve:'forecast',contractId:'f',seriesId:'s2',name:'Synthetic forecast',deliveryFrom:'2027-02-01',deliveryTo:'2027-03-01',source:'fixture',role:'trader_mark'}];
   const ui=crudeAssessmentFields({api:async(path)=>{if(path!=='crude/assessment/dates')throw Error(path);return{observations:[{day:'2027-01-02',fixingAt:'2027-01-02T12:00:00Z'},{day:'2027-01-05',fixingAt:'2027-01-05T12:00:00Z'}]};},
    act:async f=>{const job=f();jobs.push(job);await job;},changed:()=>{},context:()=>({snapshotId:'frame',knowledgeMode:'current'}),assignment:()=>({definitionRevisionId:'definition'}),calendar:()=>({calendar:'exact-calendar'})});
   document.querySelector('#host').append(ui.element);ui.setCatalog({sources,clocks:[{reference:ref,name:'Published clock'}]});ui.sync(true,false);
   const field=n=>document.querySelector('[name="'+n+'"]');for(const [name,value]of Object.entries({pricingMonth:'2027-01-01',clock:JSON.stringify(ref),publicationTime:'12:00',actual:JSON.stringify(['actual','a','s1']),differential:'2',provisionalPrice:'75',provisionalDueAt:'2027-02-02'}))field(name).value=value;
   document.querySelector('[data-action=dates]').click();await Promise.all(jobs.splice(0));let missing=false;try{await ui.read();}catch{missing=true;}
   field('bulkForecast').value=JSON.stringify(['forecast','f','s2']);document.querySelector('[data-action=apply]').click();const retained=await ui.read();
   field('publicationTime').value='13:00';field('publicationTime').dispatchEvent(new Event('change',{bubbles:true}));let stale=false;try{await ui.read();}catch{stale=true;}
   return{missing,stale,retained};
  })()`);
      assert.equal(result.missing, true);
      assert.equal(result.stale, true);
      assert.deepEqual(result.retained.forecasts, [
        {
          day: "2027-01-02",
          source: { curve: "forecast", contractId: "f", seriesId: "s2" },
        },
        {
          day: "2027-01-05",
          source: { curve: "forecast", contractId: "f", seriesId: "s2" },
        },
      ]);
      assert.equal(
        result.retained.publicationClock.revision.revisionId,
        "exact-revision",
      );
    });
  },
);
