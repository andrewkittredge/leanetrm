import test from 'node:test';
import assert from 'node:assert/strict';
import {browserAvailable,withBrowserPage,browserTestTimeout} from './browser-page.mjs';
import {currentRows,dueText} from '../dist/broker-commissions.js';

const broker={id:'synthetic-broker',revision:2,code:'party_2',name:'Synthetic clearing broker'};
const row=(revision,changes={})=>({id:'row-1',revision,kind:'clearing_commission',broker,product:'futures',productCode:'synthetic_future',validFrom:'2020-01-01',
 validTo:null,status:'active',basis:'per_lot_per_side_v1',rate:'1.25',currencyCode:'usd',decimalPlaces:2,rounding:'currency_minor_units_to_even_v1',
 dueRule:'next_month_day_utc_v1',dueParameter:15,recordedAt:'2026-11-29T12:00:00Z',...changes});

test('the schedule lists each row once, at its current revision, and states its due rule in words',()=>{
 const heads=currentRows([row(1),row(2,{rate:'1.5'}),row(1,{id:'row-2'})]);
 assert.deepEqual(heads.map(r=>[r.id,r.revision,r.rate]),[['row-1',2,'1.5'],['row-2',1,'1.25']]);
 assert.equal(dueText(row(1)),'Day 15 of the next month');
 assert.equal(dueText(row(1,{dueRule:'trade_date_plus_days_utc_v1',dueParameter:30})),'30 days after the trade date');
 assert.equal(dueText(row(1,{dueRule:'trade_date_utc_v1',dueParameter:null})),'On the trade date');
});

test('a new commission row sends every term as chosen, an explicit open end and no day for the trade-date rule',{skip:!browserAvailable,timeout:browserTestTimeout},async()=>{
 await withBrowserPage('<div id="broker-commissions"></div>',async evaluate=>{
  await evaluate(`(async()=>{
   const {setupBrokerCommissions}=await import('/broker-commissions.js');
   const broker=${JSON.stringify(broker)};
   const directory={canEdit:true,rows:[],brokers:[broker],products:[{product:'futures',code:'synthetic_future',name:'Synthetic future',quoteCurrency:'usd'}],
    currencies:[{code:'usd',displayCode:'USD',name:'US dollar'}]};
   window.sent=[];
   const api=async(path,body)=>{if(path==='commissions/schedule')return directory;sent.push({path,body:structuredClone(body)});return {id:'row-1',revision:1};};
   const view=setupBrokerCommissions({api,act:work=>work(),source:()=>'synthetic-close',busy:()=>false,zone:()=>'UTC'});
   await view.load();
   [...document.querySelectorAll('#broker-commissions button')].find(b=>b.textContent==='New commission row').click();
   const form=document.querySelector('#broker-commissions form'),selects=[...form.querySelectorAll('select')],inputs=[...form.querySelectorAll('input')];
   const field=text=>[...form.querySelectorAll('label')].find(l=>l.firstChild.textContent===text).querySelector('select,input');
   field('Commission').value='clearing_commission';field('Broker').value=JSON.stringify([broker.id,broker.revision]);
   field('Product').value=JSON.stringify(['futures','synthetic_future']);field('Trade dates from').value='2020-01-01';
   const open=field('Open end');open.checked=true;open.dispatchEvent(new Event('change'));
   field('Basis').value='flat_per_execution_v1';field('Rate').value='7.5';field('Currency').value='usd';field('Decimal places').value='2';
   field('Rounding').value='currency_minor_units_to_even_v1';
   const due=field('Due');due.value='trade_date_utc_v1';due.dispatchEvent(new Event('change'));
   window.dayDisabled=field('Day or days').disabled;window.endDisabled=field('Trade dates to (exclusive)').disabled;
   form.requestSubmit();await new Promise(resolve=>setTimeout(resolve,20));
  })()`);
  assert.equal(await evaluate('dayDisabled'),true);
  assert.equal(await evaluate('endDisabled'),true);
  const [command]=await evaluate('sent');
  assert.equal(command.path,'commissions/schedule/save');
  assert.deepEqual(command.body.row,{rowId:null,expectedRevision:0,kind:'clearing_commission',brokerId:'synthetic-broker',brokerRevision:2,product:'futures',
   productCode:'synthetic_future',validFrom:'2020-01-01',validTo:null,status:'active',basis:'flat_per_execution_v1',rate:'7.5',currencyCode:'usd',decimalPlaces:2,
   rounding:'currency_minor_units_to_even_v1',dueRule:'trade_date_utc_v1',dueParameter:null});
  assert.match(command.body.operationId,/^[0-9a-f-]{36}$/);
 });
});


test('commission captions stay readable and distinct by exact broker, product and currency after reorder',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage('<div id="broker-commissions"></div>',async evaluate=>{
 const brokers=['b','a'].map(key=>({id:'broker-'+key,revision:2,code:'broker_'+key,name:'Duplicate_broker'}));
 const products=['b','a'].map(key=>({product:'futures',code:'product_'+key,name:'Duplicate_product',quoteCurrency:'currency_'+key}));
 const currencies=['b','a'].map(key=>({code:'currency_'+key,displayCode:'SYN',name:'Duplicate_currency'}));
 const directory={canEdit:true,brokers,products,currencies,rows:brokers.map((b,i)=>row(1,{id:'row-'+i,broker:b,productCode:products[i].code,currencyCode:currencies[i].code}))};
 await evaluate(`(async()=>{const {setupBrokerCommissions}=await import('/broker-commissions.js');window.directory=${JSON.stringify(directory)};window.sent=[];
  window.view=setupBrokerCommissions({api:async(path,body)=>{if(path==='commissions/schedule')return directory;sent.push(structuredClone(body));return {id:'saved',revision:1};},act:work=>work(),source:()=>'close',busy:()=>false,zone:()=>'UTC'});
  window.openNew=()=>[...document.querySelectorAll('button')].find(b=>b.textContent==='New commission row').click();
  window.field=text=>[...document.querySelectorAll('form label')].find(l=>l.firstChild.textContent===text).querySelector('select,input');await view.load();openNew();})()`);
 const read=()=>evaluate(`Object.fromEntries(['Broker','Product','Currency'].map(key=>[key,[...field(key).options].filter(o=>o.value).map(o=>({value:o.value,label:o.textContent}))]))`);
 const first=await read();
 for(const options of Object.values(first)){
  assert.equal(new Set(options.map(o=>o.label)).size,options.length,JSON.stringify(options));
  assert.ok(options.every(o=>!o.label.includes('_')),JSON.stringify(options));
 }
 const displayed=await evaluate("[...document.querySelectorAll('#broker-commissions table tbody tr')].map(r=>[...r.cells].map(c=>c.textContent))");
 for(let i=0;i<directory.rows.length;i++){
  const r=directory.rows[i];
  assert.equal(displayed[i][0],first.Broker.find(o=>o.value===JSON.stringify([r.broker.id,r.broker.revision])).label);
  assert.equal(displayed[i][2],first.Product.find(o=>o.value===JSON.stringify([r.product,r.productCode])).label);
  assert.equal(displayed[i][5],r.rate+' '+first.Currency.find(o=>o.value===r.currencyCode).label);
 }
 await evaluate('(async()=>{directory.brokers.reverse();directory.products.reverse();directory.currencies.reverse();await view.load();openNew();})()');
 const second=await read();
 for(const key of Object.keys(first))assert.deepEqual(second[key].toSorted((a,b)=>a.value.localeCompare(b.value)),first[key].toSorted((a,b)=>a.value.localeCompare(b.value)));
 await evaluate(`(async()=>{field('Commission').value='clearing_commission';field('Broker').value='["broker-b",2]';field('Product').value='["futures","product_b"]';
  field('Trade dates from').value='2020-01-01';field('Open end').checked=true;field('Open end').dispatchEvent(new Event('change'));
  field('Basis').value='flat_per_execution_v1';field('Rate').value='7.5';field('Currency').value='currency_b';field('Decimal places').value='2';
  field('Rounding').value='currency_minor_units_to_even_v1';field('Due').value='trade_date_utc_v1';field('Due').dispatchEvent(new Event('change'));
  document.querySelector('form').requestSubmit();await new Promise(r=>setTimeout(r,20));})()`);
 const submitted=await evaluate('sent[0].row');
 assert.equal(submitted.brokerId,'broker-b');assert.equal(submitted.brokerRevision,2);assert.equal(submitted.productCode,'product_b');assert.equal(submitted.currencyCode,'currency_b');
}));

test('revising a commission row retains its exact earlier broker version and readable history',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage('<div id="broker-commissions"></div>',async evaluate=>{
 const retained={...broker,revision:1,name:'Retained_broker'};
 const directory={canEdit:true,rows:[row(1,{broker:retained})],brokers:[{...retained,revision:2,name:'Current_broker'}],
  products:[{product:'futures',code:'synthetic_future',name:'Synthetic_future',quoteCurrency:'usd'}],currencies:[{code:'usd',displayCode:'USD',name:'US dollar'}]};
 await evaluate(`(async()=>{const {setupBrokerCommissions}=await import('/broker-commissions.js');window.sent=[];const directory=${JSON.stringify(directory)};
  const view=setupBrokerCommissions({api:async(path,body)=>{if(path==='commissions/schedule')return directory;sent.push(structuredClone(body));return {id:'row-1',revision:2};},act:work=>work(),source:()=>'close',busy:()=>false,zone:()=>'UTC'});
  await view.load();[...document.querySelectorAll('button')].find(b=>b.textContent==='Revise').click();
  window.field=text=>[...document.querySelectorAll('form label')].find(l=>l.firstChild.textContent===text).querySelector('select,input');})()`);
 assert.equal(await evaluate("field('Broker').value"),JSON.stringify([broker.id,1]));
 assert.match(await evaluate("field('Broker').selectedOptions[0].textContent"),/Retained Broker/);
 assert.doesNotMatch(await evaluate("document.querySelector('form').textContent"),/Retained_broker|1\.25 usd/);
 await evaluate("(async()=>{field('Rate').value='2';document.querySelector('form').requestSubmit();await new Promise(r=>setTimeout(r,20));})()");
 const submitted=await evaluate('sent[0].row');assert.equal(submitted.brokerId,broker.id);assert.equal(submitted.brokerRevision,1);assert.equal(submitted.expectedRevision,1);assert.equal(submitted.rate,'2');
}));
