import test from 'node:test';
import assert from 'node:assert/strict';
import {recalculations,within} from './recalculations.mjs';

// A synthetic debugger connection: its trace delivers the events given, after Tracing.end is acknowledged.
function tracing(events){
  const listeners=new Set(),calls=[],emit=message=>{for(const listener of listeners)listener(message);};
  return {listeners,calls,connection:{listen:listener=>{listeners.add(listener);return()=>listeners.delete(listener);},
    evaluate:async expression=>{calls.push(['evaluate',expression]);},
    command:async(method,params)=>{calls.push([method,params?.traceConfig?.includedCategories]);
      if(method==='Tracing.end'){if(events.length)emit({method:'Tracing.dataCollected',params:{value:events}});setTimeout(()=>emit({method:'Tracing.tracingComplete',params:{}}),0);}
      return {};}}};
}
const restyle=elementCount=>({name:'UpdateLayoutTree',ph:'X',args:{elementCount}});
const layout=(...nodeIds)=>({name:'Layout',ph:'X',args:{beginData:{},endData:{layoutRoots:nodeIds.map(nodeId=>({nodeId,depth:1}))}}});

test('recalculations are the elements each traced style recalculation restyled and the node each layout started from',async()=>{
  const {listeners,calls,connection}=tracing([restyle(12),layout(7),{name:'Paint',ph:'X',args:{}},restyle(3),layout(8,9)]);
  assert.deepEqual(await recalculations(connection,'synthetic()'),{restyled:[12,3],layoutRoots:[7,8,9]});
  assert.deepEqual(calls,[['Tracing.start',['devtools.timeline']],['evaluate','synthetic()'],['Tracing.end',undefined]]);
  assert.equal(listeners.size,0);
});

test('an expression that restyles or lays out nothing cannot pass as recalculating little',async()=>{
  for(const events of [[],[restyle(4)],[layout(5)]]){
    const {listeners,connection}=tracing(events);
    await assert.rejects(recalculations(connection,'0'),/recalculated no style or no layout/);
    assert.equal(listeners.size,0);
  }
});

test('a failing expression still ends its trace and stops listening',async()=>{
  const {listeners,calls,connection}=tracing([]);
  connection.evaluate=async()=>{throw Error('Synthetic page failure');};
  await assert.rejects(recalculations(connection,'synthetic()'),/Synthetic page failure/);
  assert.deepEqual(calls.map(c=>c[0]),['Tracing.start','Tracing.end']);
  assert.equal(listeners.size,0);
});

test('a traced node is within an element by the page’s own answer, and every resolved node is released',async()=>{
  const calls=[],inside=new Set(['node-2']);
  const command=async(method,params)=>{calls.push([method,params]);
    if(method==='DOM.resolveNode')return {object:{objectId:'node-'+params.backendNodeId}};
    if(method==='Runtime.callFunctionOn')return {result:{value:inside.has(params.objectId)}};
    return {};};
  assert.deepEqual(await within({command},[1,2],'#grid'),[false,true]);
  assert.ok(calls.filter(([method])=>method==='Runtime.callFunctionOn').every(([,params])=>params.arguments[0].value==='#grid'));
  const group=calls.find(([method])=>method==='DOM.resolveNode')[1].objectGroup;
  assert.deepEqual(calls.at(-1),['Runtime.releaseObjectGroup',{objectGroup:group}]);
});
