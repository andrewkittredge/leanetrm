import test from 'node:test';
import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
import {browserAvailable,browserTestTimeout,withBrowserPage} from './browser-page.mjs';
const html=await readFile(new URL('../src/index.html',import.meta.url),'utf8');
const page=html.match(/<section id="parties-page"[\s\S]*?<\/section>/)[0].replace(' hidden','');
test('parties with the same name remain distinct while editing their exact saved identities',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage(page,async evaluate=>{
 const result=await evaluate(`(async()=>{
 const {setupPartyEditors}=await import('/party-view.js');
 const versions=['a','b'].map(id=>({id,code:'party_'+id,name:'Northern Trading',revision:1,effectiveAt:'2027-01-01T00:00:00Z'}));
 const api=async path=>{if(path==='commissions/schedule')throw Object.assign(Error('Trade access is unavailable'),{status:403});
  return path==='parties/catalog'?{versions,canEdit:true}:{products:[],entities:[],parties:[],agreements:[],clearances:[],trades:[],canEdit:false,canCredit:false,canDownload:false,canConfirm:false,working:true};};
 const editor=setupPartyEditors({api,act:fn=>fn(),busy:()=>false,zone:()=>'UTC',profile:()=>'synthetic',source:()=>'snapshot'});await editor.load();
 const rows=[...document.querySelectorAll('#party-list tbody tr')],labels=rows.map(r=>r.cells[0].textContent);
 rows[1].querySelector('button').click();return {labels,code:document.getElementById('party-code').value,title:document.getElementById('party-edit-title').textContent,commissionNotice:document.getElementById('broker-commissions').textContent};
 })()`);
 assert.deepEqual(result.labels,['Choice 2 · Northern Trading','Choice 1 · Northern Trading']);
 assert.equal(result.code,'party_a');assert.match(result.title,/Choice 1 · Northern Trading/);
 assert.match(result.commissionNotice,/Reading broker commissions requires trade access/);
}));
