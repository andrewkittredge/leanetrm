import test from 'node:test';
import assert from 'node:assert/strict';
import {browserAvailable,browserTestTimeout,withBrowserPage} from './browser-page.mjs';

const party=(id,name)=>({id,code:id,name});
const terms={id:'terms',revision:2,effectiveMonth:'2021-01-01',procedure:'net_we_issue_v1',dueGrouping:'due_instant_v1',products:['physical_gas'],taxTreatment:'no_tax_lines_v1',nets:true};
const ready={legalEntity:party('entity','Synthetic entity 2'),counterparty:party('party','Synthetic party 2'),agreement:{code:'entity_2_party_2',name:'Test framework'},
 state:'ready',refusal:null,terms,
 lines:[{tradeId:'trade-a',billId:'bill-a',billOrdinal:1,direction:'pay',dueAt:'2021-02-02T00:00:00Z',dueGroup:'2021-02-02T00:00:00.0000000Z',amount:'-600',currency:'usd'},
  {tradeId:'trade-b',billId:'bill-b',billOrdinal:1,direction:'receive',dueAt:'2021-02-02T00:00:00Z',dueGroup:'2021-02-02T00:00:00.0000000Z',amount:'400',currency:'usd'}],
 dueRows:[{currency:'usd',dueGroup:'2021-02-02T00:00:00.0000000Z',receive:'400',pay:'-600',net:'-200'}],
 exceptions:[{tradeId:'trade-a',code:'trade_adjustment_pending',detail:null}],notCovered:[{tradeId:'trade-a',cashSlot:3,code:'capacity',reason:'payment_kind'}]};
const refused={...ready,counterparty:party('other','Synthetic party 1'),agreement:{code:'entity_2_party_1',name:'Test framework'},state:'refused',refusal:'settlement_terms_required',terms:null,
 dueRows:[],exceptions:[{tradeId:'trade-c',code:'trade_bill_missing',detail:'incomplete'},{tradeId:'trade-d',code:'synthetic_code',detail:null}],notCovered:[]};
const read={month:'2021-01-01',scopePolicy:'agreement_delivery_month_v1',amountPolicy:'sum_of_daily_determinations_v1',scope:'commercial_statement_only',scopes:[ready,refused]};
const settle=()=>new Promise(r=>setTimeout(r,50));
const page='<link rel="stylesheet" href="/vendor/tabulator.css"><link rel="stylesheet" href="/app.css"><main id="host"></main>';
const mount=`(async()=>{const {setupSettlementStatements}=await import('/settlement-statements.js');window.calls=[];
 window.api=async(path,body)=>{calls.push({path,body:structuredClone(body)});return structuredClone(${JSON.stringify(read)});};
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
 assert.deepEqual(await evaluate(rows('lines')),[['trade-a','Monthly bill','Pay','Feb 2, 2021, 12:00 AM','-600','USD'],['trade-b','Monthly bill','Receive','Feb 2, 2021, 12:00 AM','400','USD']]);
 assert.deepEqual(await evaluate(rows('exceptions')),[['trade-a','Determinations await the trade’s adjustment note','']]);
 assert.deepEqual(await evaluate(rows('not-covered')),[['trade-a','3','capacity','Charges and cash-outs have no daily determination']]);
 assert.match(await evaluate("document.querySelector('[data-statements=detail]').textContent"),/Terms revision 2 · from January 2021/);

 // A refused statement has no due rows; an exception code this screen does not know is shown as the backend named it.
 await evaluate(`document.querySelectorAll('[data-statements-table="scopes"] .tabulator-row[data-row-key]')[1].click()`);
 await waitFor(evaluate,`!!document.querySelector('[data-statements-table="exceptions"] .tabulator-row[data-row-key]')&&!document.querySelector('[data-statements-table="due"]')`);await settle();
 assert.deepEqual(await evaluate(rows('exceptions')),[['trade-c','The trade’s monthly bill is not issued','incomplete'],['trade-d','synthetic_code','']]);
 assert.match(await evaluate("document.querySelector('[data-statements=detail]').textContent"),/No settlement terms govern this month for gas/);
}));
