import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";

test(
  "REC evidence workspace preserves serial strings and original actor recovery",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<main id="host"></main>', async (evaluate) => {
      const result = await evaluate(
        `(async()=>{const {setupRecInventory}=await import('/rec-inventory-view.js');const host=document.getElementById('host'),calls=[],pins={referenceCatalogId:'rc',referenceRevisionId:'rr'};let actor='alpha',last=Promise.resolve(),uncertain=true,receipt;const directory={ownerId:'owner-alpha',context:{contextId:'cert',effectiveOn:'2026-11-15',knownAt:'2026-11-16T00:00:00Z',knownThrough:1},at:'2026-11-15T23:59:59Z',accounts:[{id:'a',bookId:'b',legalEntityId:'e',legalEntityRevision:2,...pins,registryCode:'registry',registryAccountReference:'Synthetic account'}],books:[{id:'b',name:'Synthetic book'}],legalEntities:[{id:'e',revision:2,name:'Entity'}],counterparties:[{id:'c',revision:3,name:'Counterparty'}],products:[{code:'rec',name:'Synthetic REC',...pins,registryCode:'registry'}],registries:[{code:'registry',label:'Synthetic registry',...pins}],evidenceSources:[{code:'evidence',label:'Supplied evidence',...pins}],purposes:[{code:'purpose',label:'Synthetic purpose',...pins}],destinations:[],deliveryChoices:[],canConfigure:true,canRecord:true};const api=async(path,body)=>{calls.push({path,body:structuredClone(body)});if(path==='time/inspect')return {candidates:[{instant:body.localTime+(body.localTime.length===16?':00Z':'Z'),offset:'+00:00'}]};if(path==='rec/directory')return {...directory,ownerId:'owner-'+actor,context:{...directory.context,effectiveOn:body.context.effectiveOn}};if(path==='rec/read')return {ownerId:'owner-'+actor,context:{...directory.context,effectiveOn:body.context.effectiveOn},at:directory.at,account:directory.accounts[0],generation:3,segments:[],balances:[],history:[{kind:'receipt',revision:1,effectiveAt:'2026-11-15T01:00:00Z',knownAt:'2026-11-16T00:00:00Z',from:'9007199254740993',to:'9007199254741003',evidenceSource:'evidence',evidenceReference:'Captured original certificate evidence'}],canRecord:true};if(path==='rec/record'){receipt={requestId:body.requestId,accountId:'a',changed:true,generation:4};if(uncertain){uncertain=false;throw Object.assign(Error('Reply unknown'),{code:'response_unknown'});}return receipt;}if(path==='rec/status')return receipt??{found:false};if(path==='amounts/display')return body.map(x=>x.value);throw Error(path);};const widget=setupRecInventory(host,{zone:()=> 'UTC',api,act:work=>last=(async()=>{try{await work();}catch(e){}})(),busy:()=>false,identity:()=>actor,context:()=>({effectiveOn:'2026-11-15',knowledgeMode:'current',retained:null,convention:'rec_business_date_end_utc_v1'}),changed:()=>{}});const field=t=>[...host.querySelectorAll('label')].find(x=>x.firstChild.textContent===t).querySelector('input,select');const set=(t,v)=>{const n=field(t);n.value=n.type==='datetime-local'?v.replace(/Z$/,''):v;n.dispatchEvent(new Event('change',{bubbles:true}));};const click=async t=>{[...host.querySelectorAll('button')].find(x=>x.textContent===t).click();await last;};await widget.load();set('Working REC inventory business date','2026-11-14');await click('Read REC inventory date');set('Certificate account','a');await last;const historyShown=host.textContent.includes('Captured original certificate evidence');set('Inventory evidence action','receipt');for(const [k,v]of Object.entries({'Receipt product':'rec','Registry lot reference':'Synthetic serial lot','Generation vintage from':'2025-01-01','Generation vintage exclusive end':'2026-01-01','First included serial':'9007199254740993','Exclusive end serial':'9007199254741003','Receipt evidence kind':'issuance','Evidence source':'evidence','Evidence reference':'Synthetic source file','Inventory evidence effective':'2026-11-14T12:00:00Z'}))set(k,v);await click('Record inventory evidence');const command=calls.find(x=>x.path==='rec/record').body;actor='beta';widget.reset();await widget.load();const other=!widget.unconfirmed();actor='alpha';widget.reset();await widget.load();const original=widget.unconfirmed();await click('Check REC command');const check=calls.find(x=>x.path==='rec/status').body;return {command,check,other,original,cleared:!widget.unconfirmed(),history:historyShown,label:host.textContent.includes('Supplied evidence only')};})()`,
      );
      assert.equal(result.command.action.from, "9007199254740993");
      assert.equal(result.command.action.to, "9007199254741003");
      assert.equal(result.command.expectedGeneration, 3);
      assert.equal(result.command.ownerId, "owner-alpha");
      assert.equal(result.command.context.effectiveOn, "2026-11-14");
      assert.equal(
        result.command.context.convention,
        "rec_business_date_end_utc_v1",
      );
      assert.equal(result.check.requestId, result.command.requestId);
      assert.equal(result.check.ownerId, "owner-alpha");
      assert.equal(result.other, true);
      assert.equal(result.original, true);
      assert.equal(result.cleared, true);
      assert.equal(result.label, true);
      assert.equal(result.history, true);
    }),
);

test(
  "working inventory date preserves the financial ticket and retained header remains authoritative",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<main id="host"></main>', async (evaluate) => {
      const result = await evaluate(
        `(async()=>{const {setupRecInventory}=await import('/rec-inventory-view.js');const host=document.getElementById('host'),calls=[];let wrong=false,refused=false,last=Promise.resolve(),header={effectiveOn:'2026-11-15',knowledgeMode:'current',retained:null,convention:'rec_business_date_end_utc_v1'};const api=async(path,body)=>{calls.push({path,body:structuredClone(body)});if(path==='time/inspect')return {candidates:[{instant:body.localTime+(body.localTime.length===16?':00Z':'Z'),offset:'+00:00'}]};if(path==='rec/directory')return {ownerId:'owner',at:'2026-11-15T23:59:59Z',context:{contextId:wrong?'other-certificate':(header.retained?.contextId??'current-certified'),effectiveOn:body.context.effectiveOn,knownAt:'2026-11-16T00:00:00Z'},accounts:[],books:[],legalEntities:[],counterparties:[],products:[],registries:[],evidenceSources:[],purposes:[],destinations:[],deliveryChoices:[],canRecord:header.knowledgeMode==='current',canConfigure:false};throw Error(path);};const widget=setupRecInventory(host,{zone:()=> 'UTC',api,act:work=>last=work(),busy:()=>false,identity:()=> 'alpha',context:()=>header,changed:()=>{},trading:{snapshots:()=>[{id:'financial-close',label:'Selected financial close'}],context:snapshotId=>({snapshotId,convention:'rec_forward_v1',knowledgeMode:'current'})}});const field=t=>[...host.querySelectorAll('label')].find(n=>n.firstChild.textContent===t).querySelector('input,select');await widget.load();field('REC financial market close').value='financial-close';const date=field('Working REC inventory business date');date.value='2026-11-14';date.dispatchEvent(new Event('change'));await widget.load();const independent=field('REC financial market close').value==='financial-close'&&calls.at(-1).body.context.effectiveOn==='2026-11-14'&&header.effectiveOn==='2026-11-15';header={effectiveOn:'2026-11-13',knowledgeMode:'retained',retained:{contextId:'retained-certificate',effectiveOn:'2026-11-13',knownAt:'2026-11-14T00:00:00Z',knownThrough:1},convention:'rec_business_date_end_utc_v1'};widget.reset();wrong=true;try{await widget.load();}catch{refused=true;}wrong=false;await widget.load();date.value='2026-11-12';await widget.load();const disabled=[...host.querySelectorAll('button')].find(n=>n.textContent==='Record inventory evidence').disabled;return {refused,independent,readonly:date.disabled&&date.value==='2026-11-13'&&disabled,retained:calls.at(-1).body.context};})()`,
      );
      assert.equal(
        result.refused,
        true,
        "a retained read must return the requested exact certificate",
      );
      assert.equal(result.independent, true);
      assert.equal(result.readonly, true);
      assert.equal(result.retained.effectiveOn, "2026-11-13");
      assert.equal(result.retained.retained.contextId, "retained-certificate");
    }),
);
