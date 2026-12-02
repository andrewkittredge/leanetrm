import test from 'node:test';
import assert from 'node:assert/strict';
import {browserAvailable,browserTestTimeout,withBrowserPage} from './browser-page.mjs';

const settings={skip:!browserAvailable,timeout:browserTestTimeout};
const page='<meta name="viewport" content="width=device-width,initial-scale=1"><link rel="stylesheet" href="/app.css"><main id="details"></main>';
const proposal={implementation:'gas_storage_inventory_range_search_v2',inventoryStep:'10',objective:'100',presentValue:'80',currency:'USD',path:[
 {gasDay:'2031-01-01',injection:'0',withdrawal:'10',opening:'10',closing:'0',band:0,injectionFuel:'0',withdrawalFuel:'0',openingExact:'10',closingExact:'0'}]};
const read={position:{tradeId:'trade',bindingId:'binding',instrumentType:'gas_storage',measureLabel:'Planned value',unavailableReason:null},
 terms:{unit:'MMBtu',currency:'USD',commodity:'gas',injection_curve_code:'supply',withdrawal_curve_code:'supply',minimum_inventory:'0',maximum_inventory:'100',
  injection_fuel:'0',withdrawal_fuel:'0',ratchet_basis:'bands',flow_policy:'single',fuel_basis:'in_kind',opening_inventory:'10',terminal_minimum:'0',terminal_maximum:'0',
  injection_charge:'0',withdrawal_charge:'0',monthly_capacity_charge:'0.2',term_from:'2031-01-01',term_to:'2032-01-01',clock_code:'UTC',day_start_minute:0,payment_rule:{days:10}},
 ratchets:[{lower:'0',upper:'100',maximum_daily_injection:'100',maximum_daily_withdrawal:'100'}],days:[{gas_day:'2031-01-01'}],plan:null,path:null,planRefusal:null,
 planSearches:['gas_storage_inventory_lattice_search_v1','gas_storage_inventory_range_search_v2']};
const setup=`const {readGasStorageView}=await import('/gas-storage-view.js');window.sent=[];
 const view=await readGasStorageView(async(path,body)=>{sent.push({path,body});if(path==='gas-storage/get')return ${JSON.stringify(read)};
  if(path==='gas-storage/proposal')return ${JSON.stringify(proposal)};throw Error('No plan write should occur');},
 {snapshotId:'cut'},{instrumentType:'gas_storage',tradeId:'trade',bindingId:'binding',tradeReference:'T1',instrumentReference:'I1',book:'Book',revision:'1',executedAt:'2030-01-01T00:00:00Z',booking:{}},
 {working:{snapshotId:'cut'},recorded:()=>{}});view.view('UTC').termsContent(document.getElementById('details'));
 window.set=(id,value)=>{const c=document.getElementById(id);c.value=value;c.dispatchEvent(new Event('input',{bubbles:true}));c.dispatchEvent(new Event('change',{bubbles:true}));};
 set('storage-plan-search','gas_storage_inventory_range_search_v2');set('storage-plan-step','10');set('storage-plan-reason','Synthetic plan');
 document.getElementById('storage-propose').click();await new Promise(resolve=>setTimeout(resolve,100));`;

for(const [field,value] of [['storage-plan-search','gas_storage_inventory_lattice_search_v1'],['storage-plan-step','20']]){
 test('changing '+field+' invalidates the previously priced plan before adoption',settings,()=>withBrowserPage(page,async evaluate=>{
  await evaluate(`(async()=>{${setup}})()`);
  assert.equal(await evaluate("document.querySelector('.storage-adoption').hidden"),false);
  await evaluate(`set('${field}','${value}');document.getElementById('storage-adopt').click();new Promise(resolve=>setTimeout(resolve,0))`);
  assert.equal(await evaluate("sent.filter(r=>r.path==='gas-storage/plan').length"),0);
  assert.equal(await evaluate("document.querySelector('.storage-adoption').hidden"),true);
 }));
}

test('an uncertain storage-plan write retains its exact command through an authority refusal and retry',settings,()=>withBrowserPage(page,async evaluate=>{
 const uncertain=setup.replace("throw Error('No plan write should occur');",`if(path==='gas-storage/plan'){
  const attempts=sent.filter(r=>r.path===path).length;
  if(attempts===1)throw Error('Response lost');
  if(attempts===2)throw Object.assign(Error('Access changed'),{code:'access_denied'});
  return {operationId:body.operationId,tradeId:body.tradeId};
 }throw Error('Unexpected request');`).replace("view.view('UTC')","window.view=view;view.view('UTC')");
 await evaluate(`(async()=>{${uncertain}})()`);
 await evaluate("document.getElementById('storage-adopt').click();new Promise(resolve=>setTimeout(resolve,0))");
 assert.equal(await evaluate('view.updatesBlocked()'),true);
 assert.equal(await evaluate("['storage-plan-search','storage-plan-step','storage-plan-reason','storage-propose'].every(id=>document.getElementById(id).disabled)"),true);
 // Even programmatic events cannot replace the retained command after an unanswered write.
 await evaluate("set('storage-plan-step','20');set('storage-plan-reason','Changed reason');document.getElementById('storage-adopt').click();new Promise(resolve=>setTimeout(resolve,0))");
 assert.equal(await evaluate('view.updatesBlocked()'),true);
 await evaluate("document.getElementById('storage-adopt').click();new Promise(resolve=>setTimeout(resolve,0))");
 const commands=await evaluate("sent.filter(r=>r.path==='gas-storage/plan').map(r=>r.body)");
 assert.equal(commands.length,3);assert.deepEqual(commands[1],commands[0]);assert.deepEqual(commands[2],commands[0]);
 assert.equal(commands[0].source.inventoryStep,'10');assert.equal(commands[0].reason,'Synthetic plan');
 assert.equal(await evaluate('view.updatesBlocked()'),false);
}));

test('returning to the Contract tab keeps an unanswered plan visible and warns before leaving the detail',settings,()=>withBrowserPage(page,async evaluate=>{
 const remount=setup.replace("throw Error('No plan write should occur');",`if(path==='gas-storage/plan')throw Error('Response lost');throw Error('Unexpected request');`)
  .replace("view.view('UTC').termsContent", "window.view=view;window.cleanup=view.view('UTC').termsContent");
 await evaluate(`(async()=>{${remount}})()`);
 await evaluate("document.getElementById('storage-adopt').click();new Promise(resolve=>setTimeout(resolve,0))");
 await evaluate("cleanup();view.view('UTC').termsContent(document.getElementById('details'))");
 assert.equal(await evaluate("document.querySelector('.storage-adoption').hidden"),false);
 assert.equal(await evaluate('view.unsaved?.()'),true);
 assert.equal(await evaluate("document.getElementById('storage-adopt').disabled"),false);
 await evaluate("document.getElementById('storage-adopt').click();new Promise(resolve=>setTimeout(resolve,0))");
 const commands=await evaluate("sent.filter(r=>r.path==='gas-storage/plan').map(r=>r.body)");
 assert.equal(commands.length,2);assert.deepEqual(commands[1],commands[0]);
}));

for(const outcome of ['failure','success']){
 test('a remounted storage detail observes its in-flight plan '+outcome,settings,()=>withBrowserPage(page,async evaluate=>{
  const during=setup.replace("throw Error('No plan write should occur');",`if(path==='gas-storage/plan')return new Promise((resolve,reject)=>{window.finishWrite=()=>${outcome==='success'?"resolve({operationId:body.operationId,tradeId:body.tradeId})":"reject(Error('Response lost'))"};});throw Error('Unexpected request');`)
   .replace("recorded:()=>{}", "recorded:()=>{window.recorded=(window.recorded??0)+1;}")
   .replace("view.view('UTC').termsContent", "window.view=view;window.cleanup=view.view('UTC').termsContent");
  await evaluate(`(async()=>{${during}})()`);
  await evaluate("document.getElementById('storage-adopt').click();cleanup();view.view('UTC').termsContent(document.getElementById('details'))");
  assert.equal(await evaluate("document.getElementById('storage-adopt').disabled"),true);
  await evaluate("finishWrite();new Promise(resolve=>setTimeout(resolve,0))");
  if(outcome==='failure')assert.equal(await evaluate("document.getElementById('storage-adopt').disabled"),false);
  else{assert.equal(await evaluate('window.recorded'),1);assert.equal(await evaluate('view.unsaved()'),false);}
 }));
}

test('returning to Contract during a cancelled proposal leaves the new form usable and no stale plan',settings,()=>withBrowserPage(page,async evaluate=>{
 const pending=setup.replace(`return ${JSON.stringify(proposal)};`,`return new Promise(resolve=>{window.finishProposal=()=>resolve(${JSON.stringify(proposal)});});`)
  .replace("view.view('UTC').termsContent", "window.view=view;window.cleanup=view.view('UTC').termsContent");
 await evaluate(`(async()=>{${pending}})()`);
 await evaluate("cleanup();view.view('UTC').termsContent(document.getElementById('details'));finishProposal();new Promise(resolve=>setTimeout(resolve,0))");
 assert.equal(await evaluate("document.getElementById('storage-propose').disabled"),false);
 assert.equal(await evaluate("document.querySelector('.storage-adoption').hidden"),true);
}));

test('a plan confirmed while History is open refreshes when its Contract returns',settings,()=>withBrowserPage(page,async evaluate=>{
 const history=setup.replace("throw Error('No plan write should occur');",`if(path==='gas-storage/plan')return new Promise(resolve=>{window.finishWrite=()=>resolve({operationId:body.operationId,tradeId:body.tradeId});});throw Error('Unexpected request');`)
  .replace("recorded:()=>{}", "recorded:()=>{window.recorded=(window.recorded??0)+1;}")
  .replace("view.view('UTC').termsContent", "window.view=view;window.cleanup=view.view('UTC').termsContent");
 await evaluate(`(async()=>{${history}})()`);
 await evaluate("document.getElementById('storage-adopt').click();cleanup();finishWrite();new Promise(resolve=>setTimeout(resolve,0))");
 assert.equal(await evaluate('view.unsaved()'),false);
 await evaluate("view.view('UTC').termsContent(document.getElementById('details'));new Promise(resolve=>setTimeout(resolve,0))");
 assert.equal(await evaluate('window.recorded'),1);
}));
