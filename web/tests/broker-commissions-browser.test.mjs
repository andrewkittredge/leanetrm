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
