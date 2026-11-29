import test from 'node:test';
import assert from 'node:assert/strict';
import {browserAvailable,browserTestTimeout,withBrowserPage} from './browser-page.mjs';

test('booking choices with identical names keep readable, distinct labels and exact party revisions',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage('<div id="sample-trade-terms"></div>',async evaluate=>{
 const result=await evaluate(`(async()=>{
  const {tradeAnnotations}=await import('/trade-annotations.js');
  const parties=[{id:'party-a',revision:2,code:'party_a',name:'same_party'},{id:'party-b',revision:2,code:'party_b',name:'same_party'}];
  const before=JSON.stringify(parties),view=tradeAnnotations('sample',()=> 'UTC');
  view.populate({id:'actor',revision:1,code:'actor',name:'Synthetic trader'},{legalEntities:parties,counterparties:parties});
  const select=document.getElementById('sample-counterparty'),rows=[...select.options].filter(o=>o.value).map(o=>({label:o.textContent,value:o.value}));
  select.value=rows[1].value;
  return {rows,selected:JSON.parse(select.value),unchanged:before===JSON.stringify(parties)};
 })()`);
 assert.equal(new Set(result.rows.map(r=>r.label)).size,2);
 for(const row of result.rows){assert.match(row.label,/^Choice [12] · Same Party · revision 2/);assert.doesNotMatch(row.label,/_|party-[ab]/);}
 assert.deepEqual(result.selected,['party-b',2]);assert.equal(result.unchanged,true);
}));
