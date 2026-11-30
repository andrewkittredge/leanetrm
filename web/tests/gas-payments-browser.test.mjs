import test from 'node:test';
import assert from 'node:assert/strict';
import {browserAvailable,browserTestTimeout,withBrowserPage} from './browser-page.mjs';
// A binding that governs gas days before 1 February: its January occurrence is held whole, its February one for 10 days.
const view={tradeId:'trade',bindingId:'kept',expectedRevision:2,bindings:2,coverageFrom:null,coverageTo:'2021-02-11',canWrite:true,
 occurrences:[{slot:1,code:'payment',role:'consideration',occurrence:0,deliveryFrom:'2021-01-01',deliveryTo:'2021-02-01',paymentAt:'2021-02-02T00:00:00Z',currency:'usd',minorUnits:2,recorded:'-100'},
  {slot:1,code:'payment',role:'consideration',occurrence:1,deliveryFrom:'2021-02-01',deliveryTo:'2021-03-01',paymentAt:'2021-03-02T00:00:00Z',currency:'usd',minorUnits:2,recorded:null}],
 payments:[{paymentId:'p',slot:1,businessKey:'synthetic-earlier',revision:2,paidAt:'2021-01-20T00:00:00Z',currency:'usd',amount:'-100',allocations:[{occurrence:0,amount:'-100'}]}]};
const mount=`const {setupGasPayments,splitByDays}=await import('/gas-payments.js');const tick=()=>new Promise(r=>setTimeout(r,0));`;
const set=`const set=async(name,value)=>{const field=root.querySelector('[data-payments='+name+']');field.value=value;field.dispatchEvent(new Event('change',{bubbles:true}));await tick();};`;

test('a suggested split follows held gas days in whole minor units, the remainder on the last, and refuses what it cannot divide',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage('<div id="host"></div>',async evaluate=>{
 const result=await evaluate(`(async()=>{${mount}
  return [splitByDays('-410',2,[{days:31},{days:10}]),splitByDays('100',0,[{days:1},{days:1},{days:1}]),splitByDays('-1.005',2,[{days:1}]),splitByDays('-10',2,[{days:0}]),
   splitByDays('-0.01',2,[{days:31},{days:10}])];
 })()`);
 // The last: one occurrence would receive nothing, which cannot be recorded, so no split is suggested.
 assert.deepEqual(result,[['-310','-100'],['33','33','34'],null,null,null]);
}));

test('the binding\'s occurrences and payments are shown, and recording sends exactly the reviewed payment with its binding',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage('<div id="host"></div>',async evaluate=>{
 const result=await evaluate(`(async()=>{${mount}
  const calls=[],queued=[];const api=async(path,body)=>{calls.push({path,body});return ${JSON.stringify(view)};};
  const workflow={busy:()=>false,pending:()=>undefined,queue:async command=>{queued.push(command);},changed(){}};
  window.panel=setupGasPayments(document.querySelector('#host'),{api,context:()=>({snapshotId:'frame',knowledgeMode:'current'}),tradeId:'trade',bindingId:'kept',actor:()=> 'operator',zone:()=> 'UTC',workflow});await tick();
  const root=document.querySelector('.gas-payments');${set}
  const read=calls[0];
  await set('slot','1');
  const labels=[...root.querySelectorAll('[data-payments=allocations] label')].map(l=>l.textContent);
  await set('key','synthetic-remittance');await set('paid','2021-02-12T00:00:00Z');await set('amount','-410');
  root.querySelector('[data-payments=split]').click();await tick();
  const suggested=[...root.querySelectorAll('input[data-occurrence]')].map(i=>i.value);
  // A suggestion is only a starting point: the stated allocation is what is recorded.
  root.querySelector('input[data-occurrence="1"]').value='-110';root.querySelector('input[data-occurrence="0"]').value='-300';
  root.querySelector('form').requestSubmit();await tick();
  const review=root.querySelector('[data-payments=reviewed]').textContent;
  // An edit after the review withdraws it: nothing is sent until it is reviewed again.
  await set('amount','-411');const withdrawn=root.querySelector('[data-payments=confirm]').hidden;root.querySelector('[data-payments=confirm]').click();await tick();const sentEarly=queued.length;
  await set('amount','-410');
  // A refresh keeps the allocation typed for an occurrence the payment still has.
  await window.panel.refresh(false);const kept=[...root.querySelectorAll('input[data-occurrence]')].map(i=>i.value);
  root.querySelector('form').requestSubmit();await tick();
  root.querySelector('[data-payments=confirm]').click();await tick();
  return {read,labels,suggested,review,withdrawn,sentEarly,kept,queued,scope:root.querySelector('[data-payments=scope]').textContent,
   occurrences:[...root.querySelectorAll('[data-payments=occurrences] tbody tr')].map(r=>[...r.cells].map(c=>c.textContent.trim())),
   payments:[...root.querySelectorAll('[data-payments=payments] tbody tr')].map(r=>[...r.cells].map(c=>c.textContent.trim()))};
 })()`);
 assert.deepEqual(result.read,{path:'gas/payments/read',body:{context:{snapshotId:'frame',knowledgeMode:'current'},tradeId:'trade',bindingId:'kept'}});
 assert.match(result.scope,/2 periods; this binding governs its first gas days before 2021-02-11/);
 assert.deepEqual(result.labels.map(l=>l.replace(/\s+/g,' ')),['Occurrence 0 · gas days 2021-01-01 to 2021-02-01 · 31 held','Occurrence 1 · gas days 2021-02-01 to 2021-03-01 · 10 held']);
 assert.deepEqual(result.suggested,['-310','-100']);
 assert.match(result.review,/Occurrence 0: -300\nOccurrence 1: -110/);
 assert.equal(result.withdrawn,true);assert.equal(result.sentEarly,0);assert.deepEqual(result.kept,['-300','-110']);
 assert.equal(result.queued.length,1);const sent=result.queued[0];
 assert.equal(sent.path,'gas/payments/record');assert.equal(sent.label,'Gas payment');assert.match(sent.operationId,/^[0-9a-f-]{36}$/);
 assert.deepEqual(sent.body,{context:{snapshotId:'frame',knowledgeMode:'current'},tradeId:'trade',bindingId:'kept',expectedRevision:2,slot:1,businessKey:'synthetic-remittance',
  paidAt:'2021-02-12T00:00:00Z',currency:'usd',amount:'-410',allocations:[{occurrence:0,amount:'-300'},{occurrence:1,amount:'-110'}]});
 assert.deepEqual(result.occurrences.map(r=>[r[0],r[1],r[6]]),[['Payment','0','-100'],['Payment','1','']]);
 assert.deepEqual(result.payments.map(r=>[r[1],r[2],r[4],r[6]]),[['synthetic-earlier','2','-100','0: -100']]);
}));

test('a read-only context records nothing',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage('<div id="host"></div>',async evaluate=>{
 const result=await evaluate(`(async()=>{${mount}
  const api=async()=>(${JSON.stringify({...view,canWrite:false})}),workflow={busy:()=>false,pending:()=>undefined,queue:async()=>{throw Error('queued');},changed(){}};
  setupGasPayments(document.querySelector('#host'),{api,context:()=>({}),tradeId:'trade',bindingId:'kept',actor:()=> 'operator',zone:()=> 'UTC',workflow});await tick();
  const root=document.querySelector('.gas-payments');
  return {message:root.querySelector('[data-payments=message]').textContent,disabled:[...root.querySelectorAll('form input,form select,form button')].every(c=>c.disabled)};
 })()`);
 assert.equal(result.message,'Payments are read only in this context.');assert.equal(result.disabled,true);
}));

test('equal readable payment names stay distinct and record the selected slot',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage('<div id="host"></div>',async evaluate=>{
 const result=await evaluate(`(async()=>{${mount}
 const data=${JSON.stringify(view)};data.occurrences=[{...data.occurrences[0],code:'purchase_payment'},{...data.occurrences[0],slot:2,code:'test_purchase_payment'}];
 const queued=[],workflow={busy:()=>false,pending:()=>undefined,queue:async command=>queued.push(command),changed(){}};
 const panel=setupGasPayments(document.querySelector('#host'),{api:async()=>data,context:()=>({snapshotId:'frame'}),tradeId:'trade',bindingId:'kept',actor:()=> 'operator',zone:()=> 'UTC',workflow});await tick();
 const root=document.querySelector('.gas-payments');${set}
 const choices=[...root.querySelector('[data-payments=slot]').options].slice(1).map(o=>[o.value,o.textContent]);
 await set('slot','2');await set('key','remittance');await set('paid','2027-01-01T00:00:00Z');await set('amount','-10');root.querySelector('input[data-occurrence]').value='-10';root.querySelector('form').requestSubmit();await tick();
 const review=root.querySelector('[data-payments=reviewed]').textContent,rows=root.querySelector('[data-payments=occurrences]').textContent;
 root.querySelector('[data-payments=confirm]').click();await tick();panel.destroy();return {choices,review,rows,slot:queued[0].body.slot};
 })()`);
 assert.deepEqual(result.choices,[['1','Choice 1 · Purchase Payment'],['2','Choice 2 · Purchase Payment']]);
 assert.match(result.review,/Choice 2 · Purchase Payment/);assert.match(result.rows,/Choice 1 · Purchase Payment/);assert.match(result.rows,/Choice 2 · Purchase Payment/);
 assert.doesNotMatch(result.review+result.rows,/purchase_payment/);assert.equal(result.slot,2);
}));
