import test from 'node:test';
import assert from 'node:assert/strict';
import {browserAvailable,browserTestTimeout,withBrowserPage} from './browser-page.mjs';

const clock={catalogId:'reference',revisionId:'clock-v1',code:'utc'};
const entity={id:'entity',code:'entity_2',name:'Synthetic entity 2',revision:1};
const series={working:true,canEdit:true,entities:[entity],clocks:[clock],
 series:[{id:'series-1',code:'syn_entity_2_gas',prefix:'SYN-',width:6,firstNumber:1,firstNumberText:'SYN-000001',clock,legalEntity:entity}]};
const details={working:true,canEdit:true,parties:[{kind:'legal_entity',...entity},{kind:'counterparty',id:'party',code:'party_2',name:'Synthetic party 2',revision:1}],
 details:[{id:'details-1',partyKind:'legal_entity',partyId:'entity',revision:1,effectiveAt:'2020-01-01T00:00:00Z',addressLines:['1 Synthetic Way','Example City'],
  countryCode:'US',invoiceContact:'Synthetic settlements desk',taxRegistration:'SYN-TAX-0001'}]};
const settle=()=>new Promise(r=>setTimeout(r,50));
const host='<link rel="stylesheet" href="/app.css"><div id="document-series"></div><div id="billing-details"></div>';
const mount=(s,d)=>`(async()=>{const {setupDocumentSetup}=await import('/document-setup.js');window.calls=[];
 window.api=async(path,body)=>{calls.push({path,body:structuredClone(body)});
  if(path==='desk/document-series/read')return structuredClone(${JSON.stringify(s)});if(path==='desk/billing-details/read')return structuredClone(${JSON.stringify(d)});
  if(path==='time/inspect')return {candidates:[{instant:'2020-06-01T00:00:00Z',offset:'+00:00'}]};
  if(window.failNext){window.failNext=false;throw Error('Connection interrupted');}
  if(path==='desk/document-series')return {id:'series-2',code:body.record.code};if(path==='desk/billing-details')return {id:'details-2',revision:2};
  throw Error(path);};
 window.setup=setupDocumentSetup({api,act:async work=>{try{await work();}catch(error){window.failure=error.message;}},source:()=> 'snapshot',busy:()=>false,zone:()=> 'UTC'});
 await setup.load();})()`;
const rows=id=>`[...document.querySelectorAll('#${id} tbody tr')].map(tr=>[...tr.cells].map(c=>c.textContent.trim()))`;
const set=(name,value)=>`(()=>{const f=document.querySelector('[data-setup-field=${name}]');f.value=${JSON.stringify(value)};f.dispatchEvent(new Event('input',{bubbles:true}));f.dispatchEvent(new Event('change',{bubbles:true}));})()`;

test('series and billing details are listed, and offered for editing only on working data to an authorized account',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage(host,async evaluate=>{
 await evaluate(mount(series,details));await settle();
 assert.deepEqual(await evaluate(rows('document-series')),[['syn_entity_2_gas','Synthetic entity 2','SYN-000001','utc']]);
 // The printed form of a number is the backend's: the page shows it as given rather than formatting the series itself.
 await evaluate(`setup.reset();document.querySelector('#document-series').replaceChildren();document.querySelector('#billing-details').replaceChildren()`);
 await evaluate(mount({...series,series:[{...series.series[0],firstNumberText:'SYN-1/A'}]},details));await settle();
 assert.equal((await evaluate(rows('document-series')))[0][2],'SYN-1/A');
 await evaluate(`setup.reset();document.querySelector('#document-series').replaceChildren();document.querySelector('#billing-details').replaceChildren()`);
 await evaluate(mount(series,details));await settle();
 assert.deepEqual(await evaluate(rows('billing-details')),[['Synthetic entity 2','Legal entity','1','Jan 1, 2020, 12:00 AM','1 Synthetic Way, Example City','US','Synthetic settlements desk','SYN-TAX-0001']]);
 assert.equal(await evaluate("!!document.querySelector('[data-setup=document-series-new]')&&!!document.querySelector('[data-setup=billing-details-new]')"),true);
 for(const changed of [{canEdit:false},{working:false}]){
  await evaluate(`setup.reset();document.querySelector('#document-series').replaceChildren();document.querySelector('#billing-details').replaceChildren()`);
  await evaluate(mount({...series,...changed},{...details,...changed}));await settle();
  assert.equal(await evaluate("!!document.querySelector('[data-setup=document-series-new]')||!!document.querySelector('[data-setup=billing-details-new]')"),false,JSON.stringify(changed));
 }
}));

test('a series states every choice explicitly and retries under the same operation',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage(host,async evaluate=>{
 await evaluate(mount(series,details));await settle();
 await evaluate("document.querySelector('[data-setup=document-series-new]').click()");await settle();
 assert.deepEqual(await evaluate("['code','entity','prefix','width','first','clock'].map(n=>document.querySelector('[data-setup-field='+n+']').value)"),['','','','','','']);
 for(const [name,value] of [['code','syn_entity_2_power'],['entity','entity'],['prefix','SYP-'],['width','4'],['first','1']])await evaluate(set(name,value));
 await evaluate(`(()=>{const f=document.querySelector('[data-setup-field=clock]');f.value=f.options[1].value;f.dispatchEvent(new Event('change',{bubbles:true}));})()`);
 const submit=async()=>{await evaluate("document.querySelector('[data-setup=document-series-form] button[type=submit]').click()");await settle();};
 await evaluate('window.failNext=true');await submit();
 assert.equal(await evaluate('window.failure'),'Connection interrupted');
 await submit();
 const saves=await evaluate("calls.filter(c=>c.path==='desk/document-series').map(c=>c.body)");
 assert.equal(saves.length,2);assert.equal(saves[0].operationId,saves[1].operationId);
 assert.deepEqual(saves[1].record,{code:'syn_entity_2_power',legalEntityId:'entity',prefix:'SYP-',width:4,firstNumber:1,clock});
 assert.match(await evaluate("document.querySelector('[data-setup=document-series-message]').textContent"),/Saved series syn_entity_2_power/);
}));

test('billing details are recorded against the party\'s current head with an exact effective instant',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage(host,async evaluate=>{
 await evaluate(mount(series,details));await settle();
 await evaluate("document.querySelector('[data-setup=billing-details-new]').click()");await settle();
 assert.equal(await evaluate("document.querySelector('[data-setup-field=party]').value"),'');
 for(const [name,value] of [['party',JSON.stringify(['legal_entity','entity'])],['effective','2020-06-01T00:00'],['address','2 Synthetic Way\n\nExample City '],
  ['country','US'],['contact','Synthetic settlements desk']])await evaluate(set(name,value));
 await evaluate("document.querySelector('[data-setup=billing-details-form] button[type=submit]').click()");
 for(let i=0;i<40&&!await evaluate("calls.some(c=>c.path==='desk/billing-details')");i++)await settle();
 const save=await evaluate("calls.find(c=>c.path==='desk/billing-details').body");
 // A blank tax registration is stated as none; the next revision is made against the party's current head.
 assert.deepEqual(save.record,{partyKind:'legal_entity',partyId:'entity',effectiveAt:'2020-06-01T00:00:00Z',addressLines:['2 Synthetic Way','Example City'],
  countryCode:'US',invoiceContact:'Synthetic settlements desk',taxRegistration:null,expectedRevision:1});
}));
