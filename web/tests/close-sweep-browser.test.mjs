import test from 'node:test';
import assert from 'node:assert/strict';
import {browserAvailable,browserTestTimeout,withBrowserPage} from './browser-page.mjs';
const choices={sessions:[{code:'synthetic_close',name:'Synthetic close'}],books:[{id:'book',name:'Synthetic book'}],
 futuresPolicies:[{id:'margin',revision:2,mode:'review',fromAt:'2026-01-01T00:00:00Z',untilAt:'2027-01-01T00:00:00Z'}],
 canEnroll:true,canSweepOptions:true,canDeliverPhysically:false,actions:['futures.margin','option.expiry','swap.determine'],
 discoveryPolicy:'lifecycle_close_sweep_v1',swapDuePolicy:'swap_period_ended_by_close_business_day_v1',knowledgePolicy:'current_knowledge_at_execution_v1',
 maximumPage:8,maximumTimeoutSeconds:30,maximumAttempts:3,minimumIntervalSeconds:60,maximumIntervalSeconds:3600};
test('close sweep requires explicit selections and sends exactly the chosen terms',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage('<section id="host"></section>',async evaluate=>{
 await evaluate(`(async()=>{const {setupCloseSweep}=await import('/close-sweep.js');window.sent=[];window.field=k=>document.querySelector('[data-close-sweep="'+k+'"]');
  window.view=setupCloseSweep(document.querySelector('#host'),{api:async(path,body)=>{if(path==='time/inspect')return{candidates:[{instant:body.localTime+'Z',offset:'+00:00'}]};
   if(path==='lifecycle/sweeps/choices')return ${JSON.stringify(choices)};throw Error(path);},act:work=>window.waiting=work(),busy:()=>false,pending:()=>false,
   identity:()=>'actor',zone:()=>'UTC',mutate:async(path,body)=>{sent.push({path,body});}});})()`);
 assert.equal(await evaluate("field('enroll').disabled"),true);
 await evaluate("field('choices').click();waiting");
 assert.equal(await evaluate("field('session').value"),'','No session is preselected');
 assert.equal(await evaluate("[...field('physical').options].find(o=>o.value==='dispatch').disabled"),true,'Physical dispatch needs gas holdings authority');
 await evaluate("field('futures.margin').click()");
 assert.equal(await evaluate("field('futures-policy').required&&!field('futures-policy').disabled"),true);
 assert.equal(await evaluate("field('swap-due').disabled"),true);
 await evaluate(`field('option.expiry').click();field('session').selectedIndex=1;field('books').options[0].selected=true;field('futures-policy').selectedIndex=1;
  field('physical').value='exclude';field('discovery').selectedIndex=1;field('knowledge').selectedIndex=1;
  for(const [key,value] of Object.entries({name:'Synthetic EOD sweep',from:'2026-10-01',to:'2026-12-01',due:'2026-11-29T18:00:00',expires:'2026-12-01T00:00:00',
   interval:'300','page-size':'8',dispatch:'4',timeout:'30',attempts:'2'})){field(key).value=value;field(key).dispatchEvent(new Event('input',{bubbles:true}));}
  field('due').dispatchEvent(new Event('change',{bubbles:true}));`);
 assert.equal(await evaluate("field('enroll').disabled"),false);
 await evaluate("field('enroll').click();waiting");
 const sent=await evaluate('sent');
 assert.equal(sent.length,1);assert.equal(sent[0].path,'lifecycle/sweeps/enroll');
 assert.deepEqual(sent[0].body.source,{session:'synthetic_close',from:'2026-10-01',to:'2026-12-01',bookIds:['book'],actions:['futures.margin','option.expiry'],
  futuresPolicyId:'margin',futuresPolicyRevision:2,swapDuePolicy:null,physicalDelivery:false,discoveryPolicy:'lifecycle_close_sweep_v1',
  knowledgePolicy:'current_knowledge_at_execution_v1',pageLimit:8,dispatchLimit:4,childTimeoutSeconds:30,childMaximumAttempts:2});
 assert.equal(sent[0].body.schedule.intervalSeconds,300);assert.equal(sent[0].body.schedule.dueAt,'2026-11-29T18:00Z');
}));
