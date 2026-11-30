import test from 'node:test';
import assert from 'node:assert/strict';
import {browserAvailable,browserTestTimeout,withBrowserPage} from './browser-page.mjs';

test('a complete LNG certificate reaches review without choosing an inapplicable clock offset',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage('<div id="host"></div><div id="editor-shelf"></div>',async evaluate=>{
 const result=await evaluate(`(async()=>{
  const {setupLngCashOperations}=await import('/lng-cash-operations.js');const calls=[];
  const detail={context:{effectiveOn:'2021-01-16'},historical:false,display:{quantityUnit:'MMBtu',currency:'USD'},
   state:{version:0,canWrite:true,head:{revision:1},contract:{billable_stage:'load',title_clause:'load',risk_clause:'load'},components:[],certificates:[],determinations:[],documents:[],cashPayments:[],creditApplications:[]},
   quantityOptions:[{code:'synthetic_energy',unit_code:'mmbtu',symbol:'MMBtu',conversion_code:null}],physical:{forecastEnergy:'49000',loadEnergy:null,dischargeEnergy:null},
   cash:{determined:'0',paid:'0',payable:'0',receivable:'0',unissuedPayable:'0',unissuedReceivable:'0',components:[]}};
  const api=async(path,body)=>{calls.push({path,body});if(path==='lng/cash/read')return detail;if(path==='time/inspect')return{candidates:[{instant:body.localTime+':00Z',offset:'+00:00'}]};if(path==='lng/cash/certificate/preview')return{previewHash:'reviewed',calculation:{data:{stage:'load',grossEnergy:'50000'},unchanged:false}};throw Error('Unexpected '+path);};
  let work;const page=setupLngCashOperations({api,act:f=>work=f(),busy:()=>false,actor:()=> 'synthetic_operator',zone:()=> 'UTC',context:()=>({knowledgeMode:'current'}),retained:()=>undefined,host:()=>document.querySelector('#host'),queue:async()=>{},pending:()=>undefined,changed(){}});
  await page.open('synthetic_trade','2021-01-16');const form=document.querySelector('[data-command]');
  for(const [name,value] of [['kind','certificate'],['businessKey','synthetic_certificate'],['effectiveAt','2021-01-16T15:00'],['evidence','Synthetic evidence'],['stage','load'],['previous','none'],['quantitySpec',JSON.stringify(['synthetic_energy',null])],['quantity','50000'],['quality','conforming'],['qualityEvidence','Synthetic quality'],['completedAt','2021-01-05T00:00']]){
   const input=form.querySelector('[name='+name+']');input.value=value;input.dispatchEvent(new Event('input',{bubbles:true}));input.dispatchEvent(new Event('change',{bubbles:true}));
  }
  const invalid=[...form.querySelectorAll(':invalid')].map(input=>input.name||input.getAttribute('aria-label'));
  form.requestSubmit();await work;return{invalid,preview:calls.find(c=>c.path==='lng/cash/certificate/preview')?.body??null,enabled:!form.querySelector('[data-record]').disabled};
 })()`);
 assert.deepEqual(result.invalid,[]);assert.equal(result.enabled,true);assert.equal(result.preview.quantity,'50000');assert.equal(result.preview.conversionCode,null);assert.equal(result.preview.previousCertificateId,null);
}));
