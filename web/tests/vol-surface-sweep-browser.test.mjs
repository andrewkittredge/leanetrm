import test from 'node:test';
import assert from 'node:assert/strict';
import {browserAvailable,browserTestTimeout,withBrowserPage} from './browser-page.mjs';

const choices={
 sessions:[{code:'nymex_eod_close',name:'NYMEX EOD Close'}],
 definitions:[
  {id:'11111111-1111-4111-8111-111111111111',version:1,code:'nymex_on_default',name:'NYMEX Natural Gas Option Default',
   product:{code:'nymex_on',name:'NYMEX Natural Gas Option',exerciseStyle:'american'},model:'smile_quadratic_log_moneyness_v1',solverPolicy:'american_futures_option_crr_v1'},
  {id:'22222222-2222-4222-8222-222222222222',version:2,code:'nymex_lo_default',name:'NYMEX Crude Option Default',
   product:{code:'nymex_lo',name:'NYMEX Crude Option',exerciseStyle:'american'},model:'smile_quadratic_log_moneyness_v1',solverPolicy:'american_futures_option_crr_v1'},
 ],
 canEnroll:true,
 operation:'vol_surface_close_sweep_v1',
 discoveryPolicy:'vol_surface_close_sweep_v1',
 knowledgePolicy:'current_knowledge_at_execution_v1',
 sensitivityPolicy:'option_sensitivities_layers_v1',
 offeredBump:{ticks:1,priceSteps:2,absoluteTolerance:'0.000001',deltaRelativeTolerance:'0.15',gammaRelativeTolerance:'0.1'},
 ticks:{min:1,max:1000},priceSteps:[2,4],
 maximumTargets:64,maximumPage:8,maximumTimeoutSeconds:30,maximumAttempts:3,minimumIntervalSeconds:60,maximumIntervalSeconds:3600,
};

test('vol surface close sweep requires explicit selections and sends exact contract',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage('<section id="host"></section>',async evaluate=>{
 await evaluate(`(async()=>{const {setupVolSurfaceSweep}=await import('/vol-surface-sweep.js');window.sent=[];
  window.field=k=>document.querySelector('[data-vol-surface-sweep="'+k+'"]');
  window.view=setupVolSurfaceSweep(document.querySelector('#host'),{
   api:async(path,body)=>{if(path==='time/inspect')return{candidates:[{instant:body.localTime+(body.localTime.length===16?':00Z':'Z'),offset:'+00:00'}]};
    if(path==='vol-surfaces/sweeps/choices')return ${JSON.stringify(choices)};throw Error(path);},
   act:work=>window.waiting=work(),busy:()=>false,pending:()=>false,identity:()=>'actor',zone:()=>'UTC',
   mutate:async(path,body)=>{sent.push({path,body});}});})()`);
 assert.equal(await evaluate("field('enroll').disabled"),true);
 await evaluate("field('choices').click();waiting");
 assert.equal(await evaluate("field('session').value"),'','No close session preselected');
 assert.equal(await evaluate("field('sensitivity-policy').value"),'','No sensitivity policy preselected');
 assert.equal(await evaluate("field('price-steps').value"),'','No price steps preselected');
 assert.equal(await evaluate("field('ticks').value"),'','No ticks preselected');
 await evaluate(`field('session').selectedIndex=1;
  field('definitions').options[0].selected=true;field('definitions').options[1].selected=true;
  field('sensitivity-policy').selectedIndex=1;field('price-steps').value='2';
  field('discovery').selectedIndex=1;field('knowledge').selectedIndex=1;
  for(const [k,v] of Object.entries({name:'Synthetic EOD Vol Sweep',from:'2026-10-01',to:'2026-12-01',
   ticks:'1','abs-tolerance':'0.000001','delta-tolerance':'0.15','gamma-tolerance':'0.1',
   due:'2026-11-29T18:00:00',expires:'2026-12-01T00:00:00',interval:'300','page-size':'8',dispatch:'4',timeout:'30',attempts:'2'})){
   field(k).value=v;field(k).dispatchEvent(new Event('input',{bubbles:true}));}
  field('definitions').dispatchEvent(new Event('change',{bubbles:true}));`);
 assert.equal(await evaluate("field('enroll').disabled"),false);
 await evaluate("field('enroll').click();waiting");
 const sent=await evaluate('sent');
 assert.equal(sent.length,1);
 assert.equal(sent[0].path,'vol-surfaces/sweeps/enroll');
 assert.deepEqual(sent[0].body.source,{
  session:'nymex_eod_close',from:'2026-10-01',to:'2026-12-01',
  targets:[
   {id:'11111111-1111-4111-8111-111111111111',version:1},
   {id:'22222222-2222-4222-8222-222222222222',version:2},
  ],
  sensitivities:{policy:'option_sensitivities_layers_v1',bump:{ticks:1,priceSteps:2,absoluteTolerance:'0.000001',deltaRelativeTolerance:'0.15',gammaRelativeTolerance:'0.1'}},
  discoveryPolicy:'vol_surface_close_sweep_v1',knowledgePolicy:'current_knowledge_at_execution_v1',pageLimit:8,dispatchLimit:4,
 });
 assert.equal(sent[0].body.schedule.operation,'vol_surface_close_sweep_v1');
 assert.equal(sent[0].body.schedule.intervalSeconds,300);
 assert.equal(sent[0].body.schedule.dueAt,'2026-11-29T18:00:00Z');
}));

test('vol surface sweep choices show distinct readable captions without raw identifiers and report renders regular table including retry scans',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage('<section id="enroll"></section><section id="report"></section>',async evaluate=>{
 const dup={...choices,
  sessions:[{code:'session_b',name:'Daily_close'},{code:'session_a',name:'Daily_close'}],
  definitions:[
   {...choices.definitions[0],id:'22222222-2222-4222-8222-222222222222',name:'Gas_default'},
   {...choices.definitions[0],id:'11111111-1111-4111-8111-111111111111',name:'Gas_default'},
  ]};
 const report={
  job:{id:'33333333-3333-4333-8333-333333333333',name:'Synthetic EOD Vol Sweep',state:'active'},
  enrollmentId:'44444444-4444-4444-8444-444444444444',enrollmentRevision:1,
  source:{session:'nymex_eod_close',from:'2026-10-01',to:'2026-12-01',pageLimit:8,dispatchLimit:4},
  targets:[{id:'11111111-1111-4111-8111-111111111111',version:1,code:'nymex_on_default',name:'NYMEX Natural Gas Option Default',product:'nymex_on',model:'smile_quadratic_log_moneyness_v1',solverPolicy:'american_futures_option_crr_v1'}],
  sweptThrough:{id:'55555555-5555-4555-8555-555555555555',businessDate:'2026-10-16',at:'2026-10-16T18:30:00Z'},
  inProgress:null,
  scans:[
   {runId:'66666666-6666-4666-8666-666666666666',closeId:'55555555-5555-4555-8555-555555555555',businessDate:'2026-10-16',items:2,dispatched:1,backpressure:false,more:false,recordedAt:'2026-10-16T18:31:00Z',
    dispatches:[
     {definitionId:'11111111-1111-4111-8111-111111111111',definitionVersion:1,code:'nymex_on_default',name:'NYMEX Natural Gas Option Default',product:'nymex_on',model:'smile_quadratic_log_moneyness_v1',state:'queued',reason:null,riskJobId:'77777777-7777-4777-8777-777777777777',riskJobState:'completed',riskJobError:null,surfaceRevisionId:'88888888-8888-4888-8888-888888888888'},
     {definitionId:'22222222-2222-4222-8222-222222222222',definitionVersion:2,code:'nymex_lo_default',name:'NYMEX Crude Option Default',product:'nymex_lo',model:'smile_quadratic_log_moneyness_v1',state:'refused',reason:'vol_surface_shock_default_source',riskJobId:null,riskJobState:null,riskJobError:null,surfaceRevisionId:null},
    ]},
   {runId:'66666666-6666-4666-8666-666666666667',closeId:null,businessDate:null,items:0,dispatched:0,backpressure:false,more:true,recordedAt:'2026-10-16T18:32:00Z',dispatches:[]},
   {runId:'66666666-6666-4666-8666-666666666668',closeId:null,businessDate:null,items:0,dispatched:0,backpressure:false,more:false,recordedAt:'2026-10-16T18:33:00Z',dispatches:[]},
  ],
 };
 await evaluate(`(async()=>{const {setupVolSurfaceSweep}=await import('/vol-surface-sweep.js');const {setupVolSurfaceSweepReport}=await import('/vol-surface-sweep-report.js');
  window.field=k=>document.querySelector('[data-vol-surface-sweep="'+k+'"]');
  setupVolSurfaceSweep(document.querySelector('#enroll'),{api:async()=>(${JSON.stringify(dup)}),act:w=>window.waiting=w(),busy:()=>false,pending:()=>false,identity:()=>'actor',zone:()=>'UTC',mutate:async()=>{}});
  field('choices').click();await waiting;
  const rep=setupVolSurfaceSweepReport(document.querySelector('#report'),{api:async()=>(${JSON.stringify(report)}),busy:()=>false,identity:()=>'actor',instant:v=>v});
  await rep.load('33333333-3333-4333-8333-333333333333');})()`);
 const opts=await evaluate(`Object.fromEntries(['session','definitions'].map(k=>[k,[...field(k).options].filter(o=>o.value).map(o=>o.textContent)]))`);
 for(const labels of Object.values(opts)){
  assert.equal(new Set(labels).size,labels.length);
  assert.ok(labels.every(l=>!/[a-z0-9]_[a-z0-9]|[0-9a-f]{8}-[0-9a-f-]{27}/i.test(l)),JSON.stringify(labels));
 }
 const reportText=await evaluate("document.querySelector('#report').textContent");
 assert.match(reportText,/NYMEX Natural Gas Option Default · Version 1/);
 assert.match(reportText,/Published/);
 assert.match(reportText,/Surface definition shock default is unavailable or not visible at this close/);
 assert.match(reportText,/Close or context changed; retrying/);
 assert.match(reportText,/Retry scheduled/);
 assert.match(reportText,/No waiting close in force/);
}));

test('vol surface sweep ignores stale choices and stale enroll status after actor switch and clears on reset',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage('<section id="host"></section>',async evaluate=>{
 await evaluate(`(async()=>{const {setupVolSurfaceSweep}=await import('/vol-surface-sweep.js');
  window.actor='actor_a';window.field=k=>document.querySelector('[data-vol-surface-sweep="'+k+'"]');
  window.view=setupVolSurfaceSweep(document.querySelector('#host'),{
   api:()=>new Promise(resolve=>{window.resolveChoices=()=>resolve(${JSON.stringify(choices)});}),
   act:w=>window.waiting=w(),busy:()=>false,pending:()=>false,identity:()=>window.actor,zone:()=>'UTC',mutate:async()=>{}});
  field('choices').click();window.actor='actor_b';window.view.reset();window.resolveChoices();await window.waiting;})()`);
 assert.equal(await evaluate("field('session').options.length"),1,'Stale choices from prior actor must not populate after switch/reset');
 assert.equal(await evaluate("field('enroll').disabled"),true);

 // Post-mutate stale-async guard: switching actor while mutate() is in flight must not overwrite the reset status.
 await evaluate(`(async()=>{const {setupVolSurfaceSweep}=await import('/vol-surface-sweep.js');
  const host=document.querySelector('#host');host.replaceChildren();
  window.actor='actor_a';window.field=k=>host.querySelector('[data-vol-surface-sweep="'+k+'"]');
  window.view=setupVolSurfaceSweep(host,{
   api:async(path,body)=>path==='time/inspect'?{candidates:[{instant:body.localTime+(body.localTime.length===16?':00Z':'Z'),offset:'+00:00'}]}:(${JSON.stringify(choices)}),
   act:w=>window.waiting=w(),busy:()=>false,pending:()=>false,identity:()=>window.actor,zone:()=>'UTC',
   mutate:()=>new Promise(resolve=>{window.resolveMutate=resolve;})});
  field('choices').click();await window.waiting;
  field('session').selectedIndex=1;field('definitions').options[0].selected=true;
  field('sensitivity-policy').selectedIndex=1;field('price-steps').value='2';
  field('discovery').selectedIndex=1;field('knowledge').selectedIndex=1;
  for(const [k,v] of Object.entries({name:'Stale Switch Sweep',from:'2026-10-01',to:'2026-12-01',
   ticks:'1','abs-tolerance':'0.000001','delta-tolerance':'0.15','gamma-tolerance':'0.1',
   due:'2026-11-29T18:00:00',expires:'2026-12-01T00:00:00',interval:'300','page-size':'8',dispatch:'1',timeout:'30',attempts:'2'})){
   field(k).value=v;field(k).dispatchEvent(new Event('input',{bubbles:true}));}
  field('definitions').dispatchEvent(new Event('change',{bubbles:true}));
  field('enroll').click();
  await new Promise(r=>setTimeout(r,20));
  window.actor='actor_b';window.view.reset();window.resolveMutate();await window.waiting;})()`);
 assert.equal(await evaluate("document.querySelector('[role=status]').textContent"),'','Stale mutate resolution must not write enrolled status after actor switch');
}));
