import test from 'node:test';
import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
import {browserAvailable,browserTestTimeout,withBrowserPage} from './browser-page.mjs';
const html=await readFile(new URL('../src/index.html',import.meta.url),'utf8');
const page=html.match(/<section id="parties-page"[\s\S]*?<\/section>/)[0].replace(' hidden','');
for(const readable of [false,true])test(`parties with the same name keep exact editing identities with commission access ${readable?'readable':'denied'}`,{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage(page,async evaluate=>{
 const result=await evaluate(`(async()=>{
 const {setupPartyEditors}=await import('/party-view.js');
 const versions=['a','b'].map(id=>({id,code:'party_'+id,name:'Northern Trading',revision:1,effectiveAt:'2027-01-01T00:00:00Z'}));
 const api=async path=>{if(path==='commissions/schedule'){if(!${readable})throw Object.assign(Error('Trade access is unavailable'),{status:403});return {canEdit:false,rows:[],brokers:[],products:[],currencies:[]};}
  if(path==='desk/settlement-terms/read')return {procedures:[],dueGroupings:[],products:[],scopePolicy:'agreement_delivery_month_v1',taxTreatment:'no_tax_lines_v1',working:true,canEdit:false,agreements:[],clocks:[],terms:[]};
  if(path==='desk/document-series/read')return {working:true,canEdit:false,series:[],entities:[],clocks:[]};
  if(path==='desk/billing-details/read')return {working:true,canEdit:false,details:[],parties:[]};
  return path==='parties/catalog'?{versions,canEdit:true}:{products:[],entities:[],parties:[],agreements:[],clearances:[],trades:[],canEdit:false,canCredit:false,canDownload:false,canConfirm:false,working:true};};
 const editor=setupPartyEditors({api,act:fn=>fn(),busy:()=>false,zone:()=>'UTC',profile:()=>'synthetic',source:()=>'snapshot'});await editor.load();
 const rows=[...document.querySelectorAll('#party-list tbody tr')],labels=rows.map(r=>r.cells[0].textContent);
 rows[1].querySelector('button').click();return {labels,code:document.getElementById('party-code').value,title:document.getElementById('party-edit-title').textContent,commissionNotice:document.getElementById('broker-commissions').textContent,commissionTable:!!document.querySelector('#broker-commissions table')};
 })()`);
 assert.deepEqual(result.labels,['Choice 2 · Northern Trading','Choice 1 · Northern Trading']);
 assert.equal(result.code,'party_a');assert.match(result.title,/Choice 1 · Northern Trading/);
 assert.equal(result.commissionTable,readable);
 if(readable)assert.doesNotMatch(result.commissionNotice,/Reading broker commissions requires trade access/);
 else assert.match(result.commissionNotice,/Reading broker commissions requires trade access/);
}));
