import test from 'node:test';
import assert from 'node:assert/strict';
import {browserAvailable,withBrowserPage,browserTestTimeout} from './browser-page.mjs';

// Exercise the real PPA controls against a deterministic API double. Financial
// results are returned by the double; the browser only selects and displays them.
async function fixture(work){
 await withBrowserPage('<div id="host"><section id="ppa-page"></section></div>',async evaluate=>{
  await evaluate(`(async()=>{
   const {setupPpa}=await import('/ppa-editor.js');
   const amount=n=>({numerator:String(n),denominator:'1'}),measures={completePv:amount(12),valueExcludingOverdue:amount(12),overdueKnownBalance:amount(0),overdueEstimated:amount(0)};
   const reference={catalogId:'reference',revisionId:'reference-v1'};
   const catalog={knownAt:'2031-11-01T00:00:00Z',definitions:{revisionId:'definitions-v1'},reference,compositionTemplates:[],cadences:[60],
    breakEven:{compositions:[],selectedRole:'fixed_payment',measures:['CompletePv'],quoteRounding:['half_even_v1']},
    books:[{id:'book-a',name:'Book A',portfolio:'Synthetic'},{id:'book-b',name:'Book B',portfolio:'Synthetic'}],legalEntities:[],counterparties:[],
    references:{quantityGroups:{contract:[],energy:[{code:'energy',unit_code:'mwh'}],certificate:[],capacity:[]},currencies:[{code:'usd'}],quantitySpecs:[{code:'energy',unit_code:'mwh'}],units:[{code:'mwh',symbol:'MWh'}],clocks:[],calendars:[],locations:[],priceIndices:[]},
    definitionsMetadata:{generationAssets:[],assetVersions:[],volumeSources:[],priceCurves:[]},touVersions:[],contextTouVersions:[],limits:{requestRows:100},
    policies:{pendingActuals:['require_actuals_v1','estimate_until_actual_v1']},
    authoringPolicies:{discounting:[false],quantityStages:[],hourMemberships:[]}};
   const binding={trade_id:'trade-a',revision:1,binding_id:'binding-a',instrument_id:'instrument-a',coverage_from:'2031-11-01T00:00:00Z',coverage_to:'2031-12-01T00:00:00Z',quantity:'1'};
   const head={trade_id:'trade-a',revision:1,book_id:'book-a',action:'booked'};
   const editor={tradeId:'trade-a',knownAt:catalog.knownAt,head,bindings:[binding],instruments:[],history:[head],revisionBindings:[]};
   const nativeRow={sideId:'side-a',interval:{start:'2031-11-01T00:00:00Z',end:'2031-11-01T01:00:00Z'},kind:'Payment',quantity:amount(1),amount:amount(999),quantityState:'Projected',economicClass:'Unrealised',coverage:'Discounted',valueAt:'2031-12-10T00:00:00Z'};
   const preview={...measures,currency:{code:'usd'},scope:{explicitSubset:false},receipt:{coverage:'ppa_coverage_v1',implementations:['ppa_v1'],powerLocations:[],quantityRevisions:[],actuals:[],shapes:[],assetVersions:[],observations:[],clockRules:[],schedules:[],definitions:'definitions-v1',reference:'reference-v1',snapshot:'frame-a',valuationAt:catalog.knownAt,knownAt:catalog.knownAt,pendingActuals:'require_actuals_v1',payment:{paymentAt:'2031-12-10T00:00:00Z'},publishedAt:'2031-12-09T12:00:00Z'},bindings:[{bindingId:'binding-a',tradeId:'trade-a',revision:1,identity:'economic-a',quantity:'1',coverage:{from:binding.coverage_from,to:binding.coverage_to},measures,sides:[{sideId:'side-a',role:'fixed_payment',ordinal:0,coefficient:'1',receipt:{model:'model_v1',numericalPolicy:'exact_v1',factors:[]},measures:{...measures,periods:[{...nativeRow,month:'2031-11-01',rows:1,quantitySpecification:{revision:reference,code:'energy'}},{...nativeRow,month:'2031-12-01',rows:1,quantitySpecification:{revision:reference,code:'energy'}}],rows:[]}}]}]};
   window.zone='America/New_York';window.calls=[];window.release=null;window.hold=null;window.total=64;window.errors=[];
   const api=async(path,body)=>{
    calls.push({path,body:structuredClone(body)});
    if(window.refusal&&path==='ppa/preview')throw Object.assign(new Error('Refused'),{code:window.refusal.code,details:window.refusal});
    const result=path==='ppa/frames'?[{id:'frame-a',name:'Synthetic frame',at:catalog.knownAt}]:path==='ppa/catalog'?catalog:path==='ppa/editor'?editor:
     path==='ppa/directory'?{heads:[head],bindings:[binding],total:window.total}:path==='ppa/preview'?preview:
     path==='ppa/inspect'?{...preview,detail:{bindingId:'binding-a',sideId:'side-a',draftSide:null,month:body.preview.detailMonths[0],total:1,offset:body.offset,limit:body.limit,hasMore:false,rows:[nativeRow]}}:
     path==='time/inspect'?{candidates:[{instant:'2031-11-02T05:00:00Z',offset:'-04:00'},{instant:'2031-11-02T06:00:00Z',offset:'-05:00'}]}:window.receipt??{operationId:'operation-a',tradeId:'trade-a',bookId:'book-a',controlState:'current',revision:2,tradeReference:7,bindings:[{bindingId:'binding-a',quantity:'1'}]};
    if(window.hold===path){window.hold=null;await new Promise((resolve,reject)=>{window.release=resolve;window.reject=reject;});}
    return structuredClone(result);
   };
   let busy=false;window.action=Promise.resolve();let ppa;
   const act=work=>{if(busy)return Promise.resolve();return window.action=(async()=>{busy=true;ppa.sync();try{await work();}catch(e){errors.push(e.message);}finally{busy=false;ppa.sync();}})();};
   window.catalog=catalog;window.receipts=[];window.takeOver=false;
   ppa=setupPpa({api,act,busy:()=>busy,zone:()=>window.zone,actor:()=> 'synthetic-actor',can:()=>true,historical:()=>false,onBooked:async receipt=>{window.receipts.push(receipt);return window.takeOver;}});
   window.ppa=ppa;await ppa.load();
   window.set=(id,value,type='change')=>{const n=document.getElementById(id);n.value=value;n.dispatchEvent(new Event(type,{bubbles:true}));};
   window.click=async id=>{document.getElementById(id).click();await window.action;};
   set('ppa-book-filter','book-a');set('ppa-pending-actuals','require_actuals_v1');
   window.inspectTrade=async()=>{await click('ppa-list');document.querySelector('[data-trade=trade-a]').click();await window.action;};
  })()`);
  await work(evaluate);
 });
}

test('the PPA cards are separate: none is nested inside the market inputs card',{skip:!browserAvailable,timeout:browserTestTimeout},async()=>{
 await fixture(async evaluate=>{
  assert.deepEqual(await evaluate("['ppa-pending','ppa-book-directory'].map(id=>document.getElementById(id).parentElement.id)"),['ppa-page','ppa-page']);
 });
});

test('a PPA refusal names each affected trade, by its exact identifier when no reference was sent',{skip:!browserAvailable,timeout:browserTestTimeout},async()=>{
 await fixture(async evaluate=>{
  await evaluate("window.refusal={code:'ppa_definition_revision',message:'No valuation',affectedBindings:[{tradeId:'6abf2a03-43a5-416c-aa17-098fa45830a2',reason:'ppa_definition_revision'},{tradeId:'4045f650-79fe-4970-b8f8-1c705d02d1c0',tradeReference:'TR-000007',reason:'ppa_terms'}]};click('ppa-book-value')");
  assert.deepEqual(await evaluate("[...document.querySelectorAll('#ppa-error tbody tr')].map(tr=>tr.cells[0].textContent)"),['6abf2a03-43a5-416c-aa17-098fa45830a2','TR-000007']);
 });
});

test('PPA book valuation cannot repaint after its pending-actuals selection changes',{skip:!browserAvailable,timeout:browserTestTimeout},async()=>{
 await fixture(async evaluate=>{
  await evaluate("hold='ppa/preview';document.querySelector('#ppa-book-value').click();new Promise(resolve=>{const poll=()=>window.release?resolve():setTimeout(poll,5);poll();})");
  await evaluate("set('ppa-pending-actuals','estimate_until_actual_v1');release();action");
  assert.equal(await evaluate("document.querySelector('#ppa-result').hidden"),true);
  assert.deepEqual(await evaluate('errors'),[]);
 });
});

test('PPA automatic schedule reads discard late replies after the actuals policy changes',{skip:!browserAvailable,timeout:browserTestTimeout},async()=>{
 await fixture(async evaluate=>{
  await evaluate("(async()=>{await inspectTrade();hold='ppa/inspect';await click('ppa-value-trade');await new Promise(resolve=>{const poll=()=>window.release?resolve():setTimeout(poll,5);poll();});})()");
  await evaluate("set('ppa-pending-actuals','estimate_until_actual_v1');release();new Promise(r=>setTimeout(r,40))");
  assert.equal(await evaluate("document.querySelector('#ppa-preview-rows').children.length"),0);
  assert.equal(await evaluate("document.querySelector('#ppa-result').hidden"),true);
  assert.equal(await evaluate("calls.filter(c=>c.path==='ppa/inspect').length"),1);
 });
});

test('PPA changing the selected book resets both directory page controls',{skip:!browserAvailable,timeout:browserTestTimeout},async()=>{
 await fixture(async evaluate=>{
  await evaluate("(async()=>{await click('ppa-list');await click('ppa-list-next');set('ppa-book-filter','book-b');})()");
  assert.deepEqual(await evaluate("['ppa-list-prev','ppa-list-next'].map(id=>document.getElementById(id).disabled)"),[true,true]);
 });
});

test('PPA termination offset choices invalidate an already reviewed boundary',{skip:!browserAvailable,timeout:browserTestTimeout},async()=>{
 await fixture(async evaluate=>{
  await evaluate("(async()=>{await inspectTrade();await click('ppa-terminate-open');set('ppa-termination-at','2031-11-02T01:00','input');set('ppa-termination-reason','Synthetic correction','input');await click('ppa-terminate-review');const offset=document.querySelector('#ppa-termination-at + select');offset.value='2031-11-02T05:00:00Z';offset.dispatchEvent(new Event('change',{bubbles:true}));await click('ppa-terminate-review');document.querySelector('#ppa-termination-confirm').checked=true;document.querySelector('#ppa-termination-confirm').dispatchEvent(new Event('change'));offset.value='2031-11-02T06:00:00Z';offset.dispatchEvent(new Event('change',{bubbles:true}));})()");
  assert.equal(await evaluate("document.querySelector('#ppa-terminate').disabled"),true);
  assert.equal(await evaluate("document.querySelector('#ppa-termination-review').textContent"),'');
 });
});


test('PPA inspection and evidence keep contractual payment dates across display zones',{skip:!browserAvailable,timeout:browserTestTimeout},async()=>{
 await fixture(async evaluate=>{
  for(const zone of ['America/New_York','Asia/Kathmandu']){
   await evaluate(`(async()=>{window.zone=${JSON.stringify(zone)};ppa.refresh();await inspectTrade();await click('ppa-value-trade');await new Promise(resolve=>{const poll=()=>document.querySelector('#ppa-preview-rows .tabulator-row')&&document.querySelector('#ppa-preview-rows [role=status]').textContent.includes('Complete')?resolve():setTimeout(poll,5);poll();});document.querySelector('#ppa-preview-rows .tabulator-row').click();})()`);
   const result=await evaluate(`({errors,receiptText:document.querySelector('#ppa-receipt').textContent,row:document.querySelector('#ppa-preview-rows .tabulator-row')?.textContent,evidenceText:document.querySelector('.ppa-schedule-evidence').textContent})`);
   assert.deepEqual(result.errors,[]);
   assert.equal(await evaluate("document.querySelector('#ppa-detail-month')===null&&document.querySelector('#ppa-preview-month')===null"),true);
   assert.match(await evaluate("document.querySelector('#ppa-preview-rows [role=status]').textContent"),/2 of 2.*Complete/);
   for(const text of [result.receiptText,result.evidenceText]){
    assert.match(text,/Payment Date: "?Dec 10, 2031/);
    assert.doesNotMatch(text,/paymentAt|valueAt|Value At:/);
   }
   assert.ok(result.receiptText.includes('Published At: '+(zone==='America/New_York'?'Dec 9, 2031, 7:00 AM EST':'Dec 9, 2031, 5:45 PM GMT+5:45')));
   assert.match(result.row,/Dec 10, 2031$/);
  }
 });
});

test('late valuation denials cannot clear the replacement policy view',{skip:!browserAvailable,timeout:browserTestTimeout},async()=>{
 await fixture(async evaluate=>{
  await evaluate("(async()=>{await inspectTrade();hold='ppa/preview';document.querySelector('#ppa-value-trade').click();await new Promise(resolve=>{const poll=()=>window.release?resolve():setTimeout(poll,5);poll();});})()");
  await evaluate("set('ppa-pending-actuals','estimate_until_actual_v1');reject(Object.assign(Error('Old denial'),{code:'access_denied'}));action");
  assert.equal(await evaluate("document.querySelector('#ppa-pending-actuals').value"),'estimate_until_actual_v1');
  assert.equal(await evaluate("document.querySelector('#ppa-inspection').hidden"),false);
  assert.deepEqual(await evaluate('errors'),[]);
 });
});

// D512: a durable termination the Blotter takes over reads nothing the Blotter hides, and leaves the page stale.
const terminate="(async()=>{await inspectTrade();await click('ppa-terminate-open');set('ppa-termination-at','2031-11-02T03:00','input');set('ppa-termination-reason','Synthetic correction','input');await click('ppa-terminate-review');const offset=document.querySelector('#ppa-termination-at + select');offset.value='2031-11-02T05:00:00Z';offset.dispatchEvent(new Event('change',{bubbles:true}));await click('ppa-terminate-review');errors.length=0;document.querySelector('#ppa-termination-confirm').checked=true;document.querySelector('#ppa-termination-confirm').dispatchEvent(new Event('change'));calls.length=0;await click('ppa-terminate');})()";
test('a saved PPA the Blotter takes over reads no catalog or inspection, and its directory reads a fresh catalog first',{skip:!browserAvailable,timeout:browserTestTimeout},async()=>{
 await fixture(async evaluate=>{
  await evaluate("window.takeOver=true");await evaluate(terminate);
  assert.deepEqual(await evaluate("({paths:calls.map(c=>c.path),receipts,errors})"),{paths:['ppa/terminate'],receipts:[{tradeId:'trade-a',revision:2,bindingIds:['binding-a']}],errors:[]});
  await evaluate("window.catalog.knownAt='2031-11-01T00:05:00Z';calls.length=0;click('ppa-list')");
  const listed=await evaluate("({paths:calls.map(c=>c.path).filter(p=>p.startsWith('ppa/')),knownAt:calls.find(c=>c.path==='ppa/directory')?.body.knownAt})");
  assert.deepEqual(listed.paths,['ppa/catalog','ppa/directory']);
  assert.equal(new Date(listed.knownAt).toISOString(),'2031-11-01T00:05:00.000Z');
  await evaluate("calls.length=0;click('ppa-list')");
  assert.deepEqual(await evaluate("calls.map(c=>c.path).filter(p=>p.startsWith('ppa/'))"),['ppa/directory'],'a fresh catalog is read once');
 });
});

test('a cutoff chosen after a saved PPA is kept: no fresh catalog replaces it',{skip:!browserAvailable,timeout:browserTestTimeout},async()=>{
 await fixture(async evaluate=>{
  await evaluate("window.takeOver=true");await evaluate(terminate);
  // The double states every local time twice, so the person chooses its offset too.
  await evaluate("(async()=>{window.catalog.knownAt='2031-11-01T00:05:00Z';set('ppa-known','2031-11-02T01:00','input');await click('ppa-list');const offset=document.querySelector('#ppa-known + select');offset.value='2031-11-02T05:00:00Z';offset.dispatchEvent(new Event('change',{bubbles:true}));calls.length=0;await click('ppa-list');})()");
  const listed=await evaluate("({paths:calls.map(c=>c.path).filter(p=>p.startsWith('ppa/')),knownAt:calls.find(c=>c.path==='ppa/directory')?.body.knownAt})");
  assert.deepEqual(listed.paths,['ppa/directory']);assert.equal(new Date(listed.knownAt).toISOString(),'2031-11-02T05:00:00.000Z');
 });
});

test('a saved PPA\'s stale page reads nothing at its old cutoff when it changes while its catalog is read again',{skip:!browserAvailable,timeout:browserTestTimeout},async()=>{
 await fixture(async evaluate=>{
  await evaluate("window.takeOver=true");await evaluate(terminate);
  await evaluate("window.hold='ppa/catalog';calls.length=0;window.listing=click('ppa-list');true");
  await evaluate("(async()=>{while(!window.release)await new Promise(r=>setTimeout(r,10));set('ppa-book-filter','book-b');window.release();await window.listing;})()");
  assert.deepEqual(await evaluate("calls.map(c=>c.path).filter(p=>p.startsWith('ppa/'))"),['ppa/catalog'],'the listing stops rather than read at the old cutoff');
  await evaluate("calls.length=0;click('ppa-list')");
  assert.deepEqual(await evaluate("calls.map(c=>c.path).filter(p=>p.startsWith('ppa/'))"),['ppa/catalog','ppa/directory'],'the page is still stale and reads its catalog first');
 });
});

test('a cutoff the person chose before a PPA is saved stays: the saved trade is left out of a read at it',{skip:!browserAvailable,timeout:browserTestTimeout},async()=>{
 await fixture(async evaluate=>{
  // The double states every local time twice, so the person chooses its offset too.
  await evaluate("(async()=>{set('ppa-known','2031-11-02T01:00','input');await click('ppa-list');const offset=document.querySelector('#ppa-known + select');offset.value='2031-11-02T05:00:00Z';offset.dispatchEvent(new Event('change',{bubbles:true}));errors.length=0;})()");
  await evaluate("window.takeOver=true");await evaluate(terminate);
  await evaluate("window.catalog.knownAt='2031-11-01T00:05:00Z';calls.length=0;click('ppa-list')");
  const listed=await evaluate("({paths:calls.map(c=>c.path).filter(p=>p.startsWith('ppa/')),knownAt:calls.find(c=>c.path==='ppa/directory')?.body.knownAt})");
  assert.deepEqual(listed.paths,['ppa/directory'],'no fresh catalog replaces the chosen cutoff');
  assert.equal(new Date(listed.knownAt).toISOString(),'2031-11-02T05:00:00.000Z');
 });
});

// A durable receipt names the trade the request names, an integer revision of at least one, and the revision's bindings, each once.
const notReceipts={
 'names no revision':{tradeId:'trade-a',tradeReference:7,bindings:[{bindingId:'binding-a'}]},
 'names no bindings':{tradeId:'trade-a',revision:2,tradeReference:7},
 'names bindings that are not a list':{tradeId:'trade-a',revision:2,bindings:{bindingId:'binding-a'}},
 'names a binding without its identity':{tradeId:'trade-a',revision:2,bindings:[{bindingId:'binding-a'},{quantity:'1'}]},
 'names a binding twice':{tradeId:'trade-a',revision:2,bindings:[{bindingId:'binding-a'},{bindingId:'binding-a'}]},
 'names another trade than the request':{tradeId:'trade-b',revision:2,bindings:[{bindingId:'binding-a'}]},
};
for(const [what,reply] of Object.entries(notReceipts))
 test(`a PPA write whose reply ${what} is not a receipt: the request stays for its status check`,{skip:!browserAvailable,timeout:browserTestTimeout},async()=>{
  await fixture(async evaluate=>{
   await evaluate(`window.takeOver=true;window.receipt=${JSON.stringify(reply)}`);await evaluate(terminate);
   assert.deepEqual(await evaluate("({receipts,pending:!document.querySelector('#ppa-pending').hidden,status:!document.querySelector('#ppa-status').disabled,unconfirmed:errors.some(e=>e.includes('could not confirm'))})"),
    {receipts:[],pending:true,status:true,unconfirmed:true});
  });
 });

test('without a Blotter to take it over, a saved PPA reads the catalog again and inspects the trade',{skip:!browserAvailable,timeout:browserTestTimeout},async()=>{
 await fixture(async evaluate=>{
  await evaluate(terminate);
  assert.deepEqual(await evaluate("calls.map(c=>c.path).filter(p=>p.startsWith('ppa/'))"),['ppa/terminate','ppa/catalog','ppa/editor']);
  assert.equal(await evaluate("document.querySelector('#ppa-inspection').hidden"),false);
 });
});
