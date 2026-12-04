import test from 'node:test';
import assert from 'node:assert/strict';
import {browserAvailable,browserTestTimeout,withBrowserPage} from './browser-page.mjs';

const details=(id,line,tax=null)=>({id,revision:1,effectiveAt:'2020-01-01T00:00:00.000000Z',addressLines:[line,'Example City'],countryCode:'US',invoiceContact:'Synthetic desk',taxRegistration:tax});
const party=(id,name,line,tax)=>({id,code:id,name,revision:1,details:details('details-'+id,line,tax)});
const base={kind:'invoice',ordinal:1,previousId:null,month:'2021-01-01',layoutVersion:'counterparty_document_layout_v1',
 agreement:{id:'agreement',code:'entity_2_party_1',name:'Test framework',revision:1},currency:{catalogId:'reference',revisionId:'currency-v1',code:'usd'},
 terms:{id:'terms',revision:1,effectiveMonth:'2021-01-01',procedure:'gross_each_payee_invoices_v1',dueGrouping:'due_instant_v1',taxTreatment:'no_tax_lines_v1'},
 series:{id:'series-1',code:'syn_entity_2_gas'},legalEntity:party('entity','Synthetic entity 2','1 Synthetic Way','SYN-TAX-0001'),
 counterparty:party('party','Synthetic party 1','7 Example Road'),notIncluded:[],evidence:'Synthetic review',effectiveAt:'2021-01-15T08:00:00.000000Z'};
const invoice={...base,id:'doc-2',number:'SYN-000002',label:'invoice',documentDate:'2021-01-15',issuedAfterDue:false,contentDigest:'c'.repeat(64),
 lines:[{tradeId:'trade-c',billId:'bill-c',billOrdinal:1,direction:'receive',dueAt:'2021-02-02T00:00:00.000000Z',dueGroup:'2021-02-02T00:00:00.0000000Z',amount:'100'}],
 dueRows:[{dueGroup:'2021-02-02T00:00:00.0000000Z',receive:'100',pay:'0',net:null}],totals:{receive:'100',pay:'0',net:null}};
const credit={...invoice,id:'doc-4',number:'SYN-000004',label:'credit_note',ordinal:2,previousId:'doc-2',documentDate:'2021-01-31',issuedAfterDue:true,
 lines:[{...invoice.lines[0],billId:'note-c',billOrdinal:2,dueAt:'2021-01-20T00:00:00.000000Z',dueGroup:'2021-01-20T00:00:00.0000000Z',amount:'-10'}],
 dueRows:[{dueGroup:'2021-01-20T00:00:00.0000000Z',receive:'-10',pay:'0',net:null}],totals:{receive:'-10',pay:'0',net:null}};
// Two due instants a microsecond apart are two due rows, and stay distinguishable as shown.
const precise={...invoice,id:'doc-6',number:'SYN-000006',
 dueRows:[{dueGroup:'2021-02-02T00:00:00.0000000Z',receive:'60',pay:'0',net:null},{dueGroup:'2021-02-02T00:00:00.0000010Z',receive:'40',pay:'0',net:null}]};
const read={month:'2021-01-01',documents:[invoice,credit],later:[],scope:'commercial_document_only'};
const settle=()=>new Promise(r=>setTimeout(r,50));
const page='<link rel="stylesheet" href="/vendor/tabulator.css"><link rel="stylesheet" href="/app.css"><main id="host"></main>';
const mount=`(async()=>{const {setupSettlementDocuments}=await import('/settlement-documents.js');window.calls=[];window.printed=0;window.print=()=>{printed++;};
 window.api=async(path,body)=>{calls.push({path,body:structuredClone(body)});return structuredClone(${JSON.stringify(read)});};
 window.view=setupSettlementDocuments(document.querySelector('#host'),{api,context:()=>({snapshotId:'snapshot',knowledgeMode:'current',contextId:null}),busy:()=>false});})()`;
const rows=`[...document.querySelectorAll('[data-documents-table="documents"] .tabulator-row[data-row-key]')].map(r=>[...r.querySelectorAll('.tabulator-cell')].map(c=>c.textContent.trim()))`;
async function waitFor(evaluate,expression){for(let i=0;i<100;i++){if(await evaluate(expression))return;await settle();}throw Error('Timed out waiting for '+expression);}

test('documents of the chosen month are listed as issued, and one opens laid out with its number and evidence',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage(page,async evaluate=>{
 await evaluate(mount);await settle();
 // No month is assumed: nothing is read until one is chosen.
 await evaluate("document.querySelector('[data-documents=read]').click()");await settle();
 assert.equal(await evaluate('calls.length'),0);
 await evaluate(`(()=>{const input=document.querySelector('[data-documents=month]');input.value='2021-01';input.dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-documents=read]').click();})()`);
 await waitFor(evaluate,`!!document.querySelector('[data-documents-table="documents"] .tabulator-row[data-row-key]')`);await settle();
 assert.deepEqual(await evaluate('calls[0]'),{path:'settlements/documents/read',body:{context:{snapshotId:'snapshot',knowledgeMode:'current',contextId:null,
  convention:'physical_gas_fixed_quantity_v4'},month:'2021-01-01',legalEntityId:null,counterpartyId:null}});
 assert.deepEqual(await evaluate(rows),[
  ['SYN-000002','Invoice','2021-01-15','Synthetic party 1','Test framework · entity_2_party_1','USD','100','0','','Original',''],
  ['SYN-000004','Credit note','2021-01-31','Synthetic party 1','Test framework · entity_2_party_1','USD','-10','0','','Adjustment 1','After due']]);
 await evaluate(`document.querySelectorAll('[data-documents-table="documents"] .tabulator-row[data-row-key]')[1].click()`);
 await waitFor(evaluate,`!!document.querySelector('[data-counterparty-document="SYN-000004"]')`);
 const text=await evaluate(`document.querySelector('[data-counterparty-document="SYN-000004"]').textContent`);
 for(const expected of [/Credit note/,/Number SYN-000004/,/Document date 2021-01-31/,/Issued after a due date/,/Tax registration SYN-TAX-0001/,/7 Example Road/,/-10/])
  assert.match(text,expected);
 // A gross document has no net column.
 assert.deepEqual(await evaluate(`[...document.querySelectorAll('[data-counterparty-document="SYN-000004"] caption')].map(c=>c.textContent)`),['Due','Lines']);
 assert.deepEqual(await evaluate(`[...document.querySelector('[data-counterparty-document="SYN-000004"] table thead').querySelectorAll('th')].map(c=>c.textContent)`),['Due','Receive','Pay']);
 assert.match(await evaluate("document.querySelector('[data-documents=detail]').textContent"),/Reviewed: Synthetic review/);
 // Printing places a copy of this document alone in the print host.
 await evaluate("document.querySelector('[data-documents=print]').click()");
 assert.equal(await evaluate('printed'),1);
 assert.equal(await evaluate(`document.body.classList.contains('printing-document')&&!!document.querySelector('#print-document [data-counterparty-document="SYN-000004"]')`),true);
 await evaluate("window.dispatchEvent(new Event('afterprint'))");
 assert.equal(await evaluate(`document.body.classList.contains('printing-document')||!!document.querySelector('#print-document *')`),false);
}));

test('a month without documents says so and names agreements whose documents take effect later',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage(page,async evaluate=>{
 await evaluate(mount.replace(JSON.stringify(read),JSON.stringify({...read,documents:[],later:['entity_2_party_2']})));await settle();
 await evaluate(`(()=>{const input=document.querySelector('[data-documents=month]');input.value='2021-01';input.dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-documents=read]').click();})()`);
 await waitFor(evaluate,`/No document is issued/.test(document.querySelector('[data-documents=message]').textContent)`);
 assert.match(await evaluate("document.querySelector('[data-documents=message]').textContent"),/Documents of entity_2_party_2 take effect after the selected business time/);
}));

test('due instants are shown to the precision the backend states them',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage(page,async evaluate=>{
 await evaluate(mount.replace(JSON.stringify(read),JSON.stringify({...read,documents:[precise]})));await settle();
 await evaluate(`(()=>{const input=document.querySelector('[data-documents=month]');input.value='2021-01';input.dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-documents=read]').click();})()`);
 await waitFor(evaluate,`!!document.querySelector('[data-documents-table="documents"] .tabulator-row[data-row-key]')`);await settle();
 await evaluate(`document.querySelector('[data-documents-table="documents"] .tabulator-row[data-row-key]').click()`);
 await waitFor(evaluate,`!!document.querySelector('[data-counterparty-document="SYN-000006"]')`);
 assert.deepEqual(await evaluate(`[...document.querySelectorAll('[data-counterparty-document="SYN-000006"] table')[0].querySelectorAll('tbody tr')].map(r=>r.cells[0].textContent)`),
  ['2021-02-02 00:00:00 UTC','2021-02-02 00:00:00.000001 UTC']);
}));
