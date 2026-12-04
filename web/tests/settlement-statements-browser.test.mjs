import test from 'node:test';
import assert from 'node:assert/strict';
import {browserAvailable,browserTestTimeout,withBrowserPage} from './browser-page.mjs';

const party=(id,name)=>({id,code:id,name});
const terms={id:'terms',revision:2,effectiveMonth:'2021-01-01',procedure:'net_we_issue_v1',dueGrouping:'due_instant_v1',products:['physical_gas'],taxTreatment:'no_tax_lines_v1',nets:true};
const ready={legalEntity:party('entity','Synthetic entity 2'),counterparty:party('party','Synthetic party 2'),agreement:{code:'entity_2_party_2',name:'Test framework'},
 state:'ready',refusal:null,terms,
 lines:[{tradeId:'trade-a',billId:'bill-a',billOrdinal:1,direction:'pay',dueAt:'2021-02-02T00:00:00Z',dueGroup:'2021-02-02T00:00:00.0000000Z',amount:'-600',currency:'usd',documentNumber:null},
  {tradeId:'trade-b',billId:'bill-b',billOrdinal:1,direction:'receive',dueAt:'2021-02-02T00:00:00Z',dueGroup:'2021-02-02T00:00:00.0000000Z',amount:'400',currency:'usd',documentNumber:'SYN-000001'}],
 dueRows:[{currency:'usd',dueGroup:'2021-02-02T00:00:00.0000000Z',receive:'400',pay:'-600',net:'-200'}],
 exceptions:[{tradeId:'trade-a',code:'trade_adjustment_pending',detail:null}],notCovered:[{tradeId:'trade-a',cashSlot:3,code:'capacity',reason:'payment_kind'}],
 documents:[{id:'doc-1',number:'SYN-000001',kind:'net_statement',label:'net_statement',ordinal:1,previousId:null,currency:'usd',documentDate:'2021-01-15',issuedAfterDue:false,
  totals:{receive:'400',pay:'0',net:'400'}}],
 next:[{currency:{catalogId:'reference',revisionId:'currency-v1',code:'usd'},kind:'net_statement',ordinal:2,previousId:'doc-1',refusal:null}],canIssue:true};
const refused={...ready,counterparty:party('other','Synthetic party 1'),agreement:{code:'entity_2_party_1',name:'Test framework'},state:'refused',refusal:'settlement_terms_required',terms:null,
 dueRows:[],exceptions:[{tradeId:'trade-c',code:'trade_bill_missing',detail:'incomplete'},{tradeId:'trade-d',code:'synthetic_code',detail:null}],notCovered:[],documents:[],next:[],canIssue:false};
const read={month:'2021-01-01',scopePolicy:'agreement_delivery_month_v1',amountPolicy:'sum_of_daily_determinations_v1',scope:'commercial_statement_only',scopes:[ready,refused]};
const details=(id,line)=>({id,revision:1,effectiveAt:'2020-01-01T00:00:00Z',addressLines:[line,'Example City'],countryCode:'US',invoiceContact:'Synthetic desk',taxRegistration:null});
const draft={document:{kind:'net_statement',label:'net_statement',ordinal:2,previousId:'doc-1',month:'2021-01-01',documentDate:'2021-01-20',issuedAfterDue:true,
  layoutVersion:'counterparty_document_layout_v1',agreement:{id:'agreement',code:'entity_2_party_2',name:'Test framework',revision:1},
  currency:{catalogId:'reference',revisionId:'currency-v1',code:'usd'},terms:{id:'terms',revision:2,effectiveMonth:'2021-01-01',procedure:'net_we_issue_v1',
   dueGrouping:'due_instant_v1',taxTreatment:'no_tax_lines_v1'},series:{id:'series-1',code:'syn_entity_2_gas'},
  legalEntity:{...party('entity','Synthetic entity 2'),revision:1,details:details('d1','1 Synthetic Way')},counterparty:{...party('party','Synthetic party 2'),revision:1,details:details('d2','9 Example Road')},
  lines:[{tradeId:'trade-a',billId:'bill-a',billOrdinal:1,direction:'pay',dueAt:'2021-02-02T00:00:00.000000Z',dueGroup:'2021-02-02T00:00:00.0000000Z',amount:'-600'}],
  dueRows:[{dueGroup:'2021-02-02T00:00:00.0000000Z',receive:'0',pay:'-600',net:'-600'}],totals:{receive:'0',pay:'-600',net:'-600'},notIncluded:[]},
 nextNumber:'SYN-000002',previewHash:'a'.repeat(64),contentDigest:'b'.repeat(64)};
const settle=()=>new Promise(r=>setTimeout(r,50));
const page='<link rel="stylesheet" href="/vendor/tabulator.css"><link rel="stylesheet" href="/app.css"><main id="host"></main>';
const mount=`(async()=>{const {setupSettlementStatements}=await import('/settlement-statements.js');window.calls=[];
 window.api=async(path,body)=>{calls.push({path,body:structuredClone(body)});
  if(path==='desk/document-series/read')return {series:[{id:'series-1',code:'syn_entity_2_gas',prefix:'SYN-',legalEntity:{id:'entity'}},{id:'series-x',code:'other_entity',prefix:'OTH-',legalEntity:{id:'elsewhere'}}]};
  if(path==='settlements/documents/preview')return structuredClone(${JSON.stringify(draft)});
  if(path==='settlements/documents/issue'){if(window.failNext){window.failNext=false;throw Error('Connection interrupted');}return {number:'SYN-000002'};}
  return structuredClone(${JSON.stringify(read)});};
 window.view=setupSettlementStatements(document.querySelector('#host'),{api,context:()=>({snapshotId:'snapshot',knowledgeMode:'current',contextId:null}),zone:()=> 'UTC',busy:()=>false});})()`;
const rows=table=>`[...document.querySelectorAll('[data-statements-table="${table}"] .tabulator-row[data-row-key]')].map(r=>[...r.querySelectorAll('.tabulator-cell')].map(c=>c.textContent.trim()))`;
async function waitFor(evaluate,expression){for(let i=0;i<100;i++){if(await evaluate(expression))return;await settle();}throw Error('Timed out waiting for '+expression);}
async function choose(evaluate,month){await evaluate(`(()=>{const input=document.querySelector('[data-statements=month]');input.value='${month}';input.dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-statements=read]').click();})()`);
 await waitFor(evaluate,`!!document.querySelector('[data-statements-table="scopes"] .tabulator-row[data-row-key]')`);await settle();}

test('statements read the chosen month in the gas context and show each statement as the backend states it',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage(page,async evaluate=>{
 await evaluate(mount);await settle();
 // No month is assumed: nothing is read until one is chosen.
 await evaluate("document.querySelector('[data-statements=read]').click()");await settle();
 assert.equal(await evaluate('calls.length'),0);
 assert.match(await evaluate("document.querySelector('[data-statements=message]').textContent"),/Choose a delivery month/);
 await choose(evaluate,'2021-01');
 assert.deepEqual(await evaluate('calls[0]'),{path:'settlements/statements/read',body:{context:{snapshotId:'snapshot',knowledgeMode:'current',contextId:null,convention:'physical_gas_fixed_quantity_v4'},
  month:'2021-01-01',legalEntityId:null,counterpartyId:null}});
 assert.deepEqual(await evaluate(rows('scopes')),[
  ['Synthetic entity 2','Synthetic party 2','Test framework · entity_2_party_2','Ready','','One net statement, issued by us','By due instant'],
  ['Synthetic entity 2','Synthetic party 1','Test framework · entity_2_party_1','Refused','No settlement terms govern this month for gas','','']]);
}));

test('opening a statement shows its due rows, lines, exceptions and payments not covered, computing nothing',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage(page,async evaluate=>{
 await evaluate(mount);await choose(evaluate,'2021-01');
 await evaluate(`document.querySelector('[data-statements-table="scopes"] .tabulator-row[data-row-key]').click()`);
 await waitFor(evaluate,`!!document.querySelector('[data-statements-table="due"] .tabulator-row[data-row-key]')`);await settle();
 assert.deepEqual(await evaluate(rows('due')),[['USD','Feb 2, 2021, 12:00 AM','400','-600','-200']]);
 assert.deepEqual(await evaluate(rows('lines')),[['trade-a','Monthly bill','Pay','Feb 2, 2021, 12:00 AM','-600','USD',''],['trade-b','Monthly bill','Receive','Feb 2, 2021, 12:00 AM','400','USD','SYN-000001']]);
 assert.deepEqual(await evaluate(rows('documents')),[['SYN-000001','Net statement','Original','2021-01-15','USD','400','0','400']]);
 assert.deepEqual(await evaluate(rows('exceptions')),[['trade-a','Determinations await the trade’s adjustment note','']]);
 assert.deepEqual(await evaluate(rows('not-covered')),[['trade-a','3','capacity','Charges and cash-outs have no daily determination']]);
 assert.match(await evaluate("document.querySelector('[data-statements=detail]').textContent"),/Terms revision 2 · from January 2021/);

 // A refused statement has no due rows; an exception code this screen does not know is shown as the backend named it.
 await evaluate(`document.querySelectorAll('[data-statements-table="scopes"] .tabulator-row[data-row-key]')[1].click()`);
 await waitFor(evaluate,`!!document.querySelector('[data-statements-table="exceptions"] .tabulator-row[data-row-key]')&&!document.querySelector('[data-statements-table="due"]')`);await settle();
 assert.deepEqual(await evaluate(rows('exceptions')),[['trade-c','The trade’s monthly bill is not issued','incomplete'],['trade-d','synthetic_code','']]);
 assert.match(await evaluate("document.querySelector('[data-statements=detail]').textContent"),/No settlement terms govern this month for gas/);
}));

test('a settlement officer previews the next document in the entity\'s series and issues exactly what was reviewed',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage(page,async evaluate=>{
 await evaluate(mount);await choose(evaluate,'2021-01');
 await evaluate(`document.querySelector('[data-statements-table="scopes"] .tabulator-row[data-row-key]').click()`);
 await waitFor(evaluate,`document.querySelectorAll('[data-statements=series] option').length===2`);
 assert.match(await evaluate("document.querySelector('[data-statements=next]').textContent"),/Net statement in USD · adjustment 1/);
 // Only the statement's own legal entity's series are offered, and none is chosen for the person.
 assert.deepEqual(await evaluate("[...document.querySelectorAll('[data-statements=series] option')].map(o=>[o.value,o.textContent])"),[['','Choose a series'],['series-1','syn_entity_2_gas · SYN-']]);
 await evaluate("document.querySelector('[data-statements=preview]').click()");await settle();
 assert.equal(await evaluate("calls.some(c=>c.path==='settlements/documents/preview')"),false);
 await evaluate(`(()=>{const s=document.querySelector('[data-statements=series]');s.value='series-1';s.dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-statements=preview]').click();})()`);
 await waitFor(evaluate,`!!document.querySelector('[data-counterparty-document=preview]')`);
 const request={context:{snapshotId:'snapshot',knowledgeMode:'current',contextId:null,convention:'physical_gas_fixed_quantity_v4'},month:'2021-01-01',legalEntityId:'entity',
  counterpartyId:'party',agreementCode:'entity_2_party_2',currency:{catalogId:'reference',revisionId:'currency-v1',code:'usd'},seriesId:'series-1'};
 assert.deepEqual(await evaluate("calls.find(c=>c.path==='settlements/documents/preview').body"),request);
 const text=await evaluate("document.querySelector('[data-counterparty-document=preview]').textContent");
 for(const expected of [/Net statement/,/next SYN-000002/,/Adjustment 1/,/Issued after a due date/,/9 Example Road/,/-600/])assert.match(text,expected);
 // Issuing needs stated evidence; an interrupted issue is retried under the same operation.
 await evaluate("document.querySelector('[data-statements=issue]').click()");await settle();
 assert.equal(await evaluate("calls.some(c=>c.path==='settlements/documents/issue')"),false);
 await evaluate("document.querySelector('[data-statements=evidence]').value='Synthetic review'");
 await evaluate("window.failNext=true;document.querySelector('[data-statements=issue]').click()");await settle();
 assert.match(await evaluate("document.querySelector('[data-statements=issue-message]').textContent"),/Connection interrupted/);
 await evaluate("document.querySelector('[data-statements=issue]').click()");
 await waitFor(evaluate,`/Issued SYN-000002/.test(document.querySelector('[data-statements=message]').textContent)`);
 const issues=await evaluate("calls.filter(c=>c.path==='settlements/documents/issue').map(c=>c.body)");
 assert.equal(issues.length,2);assert.equal(issues[0].operationId,issues[1].operationId);
 assert.deepEqual({...issues[1],operationId:undefined},{preview:request,previewHash:'a'.repeat(64),contentDigest:'b'.repeat(64),expectedPreviousId:'doc-1',
  evidence:'Synthetic review',operationId:undefined});
}));
