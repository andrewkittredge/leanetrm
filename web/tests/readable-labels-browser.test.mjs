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

test('saved curve definitions with equal display names remain distinguishable and open their exact definitions',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage('<main id="host"></main>',async evaluate=>{
 const result=await evaluate(`(async()=>{
  const {setupCurveDefinitionEditor}=await import('/curve-definition-editor.js');
  const definitions=['first_curve','second_curve'].map((code,i)=>({id:'definition-'+i,version:1,generation:1,state:'published',mappingGeneration:1,definition:{code,name:'shared_curve',contractKind:'interest_rate',contracts:null}}));
  const api=async path=>path==='curve-definitions/catalog'?{choices:[],maximumContracts:120,references:{commodityLocations:[],quotes:{},profiles:{},targets:{},futuresProducts:{},sources:[],currencies:[]}}:path==='date-schedules'?{contractDefinitions:[]}:{definitions,canEdit:false,canPublish:false};
  const view=setupCurveDefinitionEditor(api,work=>work(),()=> 'close',()=> 'UTC',()=>false);document.getElementById('host').append(view.element);await view.load();
  return [...document.querySelectorAll('#curve-definition-list .shortcut-saved-row')].map(row=>{const label=row.querySelector('strong').textContent;row.querySelector('button').click();return {label,code:document.getElementById('curve-definition-code').value};});
 })()`);
 assert.equal(new Set(result.map(r=>r.label)).size,2);
 assert.deepEqual(result.map(r=>r.code),['first_curve','second_curve']);
 for(const row of result){assert.match(row.label,/^Choice [12] · Shared Curve$/);assert.doesNotMatch(row.label,/_|definition-/);}
}));
