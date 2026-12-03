import test from 'node:test';
import assert from 'node:assert/strict';
import {browserAvailable,browserTestTimeout,withBrowserPage} from './browser-page.mjs';

const clock={catalogId:'reference',revisionId:'clock-v1',code:'utc'};
const directory={procedures:['gross_each_payee_invoices_v1','net_we_issue_v1','net_counterparty_issues_v1'],dueGroupings:['due_instant_v1','due_date_in_zone_v1'],
 products:['physical_gas'],scopePolicy:'agreement_delivery_month_v1',taxTreatment:'no_tax_lines_v1',working:true,canEdit:true,
 agreements:[{id:'agreement-v3',code:'entity_2_party_2',name:'Test framework',revision:3}],clocks:[clock],
 terms:[{id:'terms-2',agreementCode:'entity_2_party_2',revision:2,agreementId:'agreement-v3',effectiveMonth:'2021-01-01',procedure:'net_we_issue_v1',scopePolicy:'agreement_delivery_month_v1',
   products:['physical_gas'],dueGrouping:'due_date_in_zone_v1',clock,taxTreatment:'no_tax_lines_v1'},
  {id:'terms-1',agreementCode:'entity_2_party_2',revision:1,agreementId:'agreement-v3',effectiveMonth:'2021-01-01',procedure:'gross_each_payee_invoices_v1',scopePolicy:'agreement_delivery_month_v1',
   products:['physical_gas'],dueGrouping:'due_instant_v1',clock:null,taxTreatment:'no_tax_lines_v1'}]};
const settle=()=>new Promise(r=>setTimeout(r,50));
const mount=d=>`(async()=>{const {setupSettlementTerms}=await import('/settlement-terms.js');window.calls=[];
 window.api=async(path,body)=>{calls.push({path,body:structuredClone(body)});if(path==='desk/settlement-terms/read')return structuredClone(${JSON.stringify(d)});
  if(path==='desk/settlement-terms'){if(window.failNext){window.failNext=false;throw Error('Connection interrupted');}return {id:'terms-3',agreementCode:'entity_2_party_2',revision:3};}
  throw Error(path);};
 window.terms=setupSettlementTerms({api,act:async work=>{try{await work();}catch(error){window.failure=error.message;}},source:()=> 'snapshot',busy:()=>false,zone:()=> 'UTC'});
 await terms.load();})()`;
const rows=`[...document.querySelectorAll('#settlement-terms tbody tr')].map(tr=>[...tr.cells].map(c=>c.textContent.trim()))`;
const host='<link rel="stylesheet" href="/app.css"><div id="settlement-terms"></div>';

test('settlement terms list every revision and offer recording only to an agreement manager on working data',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage(host,async evaluate=>{
 await evaluate(mount(directory));await settle();
 assert.deepEqual(await evaluate(rows),[
  ['Test framework · entity_2_party_2','2','January 2021','One net statement, issued by us','By local due date · utc','No tax lines'],
  ['Test framework · entity_2_party_2','1','January 2021','Each party invoices what it is owed','By due instant','No tax lines']]);
 assert.equal(await evaluate("!!document.querySelector('[data-terms=record]')"),true);
 for(const changed of [{canEdit:false},{working:false}]){
  await evaluate(`terms.reset();document.querySelector('#settlement-terms').replaceChildren()`);await evaluate(mount({...directory,...changed}));await settle();
  assert.equal(await evaluate("!!document.querySelector('[data-terms=record]')"),false,JSON.stringify(changed));
 }
}));

test('recording terms states every choice explicitly and retries under the same operation',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage(host,async evaluate=>{
 await evaluate(mount(directory));await settle();
 await evaluate("document.querySelector('[data-terms=record]').click()");await settle();
 // Nothing is chosen for the person: every choice starts empty, and the clock is asked for only when due dates group by local date.
 assert.deepEqual(await evaluate("['agreement','month','procedure','grouping'].map(n=>document.querySelector('[data-terms-field='+n+']').value)"),['','','','']);
 assert.equal(await evaluate("document.querySelector('[data-terms-field=clock]').closest('label').hidden"),true);
 await evaluate(`(()=>{const set=(n,v)=>{const f=document.querySelector('[data-terms-field='+n+']');f.value=v;f.dispatchEvent(new Event('change',{bubbles:true}));};
  set('agreement','agreement-v3');set('month','2021-02');set('procedure','gross_each_payee_invoices_v1');set('grouping','due_date_in_zone_v1');})()`);
 assert.equal(await evaluate("document.querySelector('[data-terms-field=clock]').closest('label').hidden"),false);
 await evaluate(`(()=>{const f=document.querySelector('[data-terms-field=clock]');f.value=f.options[1].value;f.dispatchEvent(new Event('change',{bubbles:true}));})()`);
 const submit=async()=>{await evaluate("document.querySelector('[data-terms=form] button[type=submit]').click()");await settle();};
 await evaluate('window.failNext=true');await submit();
 assert.equal(await evaluate('window.failure'),'Connection interrupted');
 await submit();
 const saves=await evaluate("calls.filter(c=>c.path==='desk/settlement-terms').map(c=>c.body)");
 assert.equal(saves.length,2);assert.equal(saves[0].operationId,saves[1].operationId);
 assert.deepEqual(saves[1].record,{agreementId:'agreement-v3',effectiveMonth:'2021-02-01',procedure:'gross_each_payee_invoices_v1',scopePolicy:'agreement_delivery_month_v1',
  products:['physical_gas'],dueGrouping:'due_date_in_zone_v1',clock,taxTreatment:'no_tax_lines_v1',expectedRevision:2});
 assert.match(await evaluate("document.querySelector('[data-terms=message]').textContent"),/Saved terms revision 3/);
}));
