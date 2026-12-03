import test from 'node:test';
import assert from 'node:assert/strict';
import {releaseProbeScript} from './booking-release.mjs';

// The release probe installed over a synthetic transport that answers every read at once.
function probe(){
 const window={fetch:async()=>Response.json({synthetic:true}),__workspaceProbe:(transport,inspect)=>(input,init)=>inspect(input,init,transport),
  __asyncReadReply:init=>init?.asyncReply===true};
 Function('window','PerformanceObserver',releaseProbeScript)(window,class{observe(){}});
 return window;
}
const turn=()=>new Promise(resolve=>setTimeout(resolve,0));
function hold(window,init){
 window.__holdWorkspace=true;let answered=false;
 const reply=window.fetch('/api/trading/workspace',init).then(response=>{answered=true;return response;});
 return {reply,answered:()=>answered};
}

test('a fetched read the page gives up stays held until it is released',async()=>{
 const window=probe(),page=new AbortController(),read=hold(window,{signal:page.signal});
 page.abort();await turn();
 assert.equal(read.answered(),false);
 await window.__releaseWorkspace();
 assert.equal(read.answered(),true);
 assert.equal(window.__releaseWorkspace,undefined);
});

test('an asynchronous read\'s reply the page gives up arrives at once, and keeps its place among the held reads',async()=>{
 const window=probe(),page=new AbortController(),given=hold(window,{signal:page.signal,asyncReply:true}),kept=hold(window,{asyncReply:true});
 page.abort();await given.reply;
 assert.equal(kept.answered(),false);
 await window.__releaseWorkspace();
 assert.equal(kept.answered(),false);
 await window.__releaseWorkspace();
 assert.equal(kept.answered(),true);
});

test('a reply the page gave up does not take the failure set for the read that replaces it',async()=>{
 const window=probe(),page=new AbortController(),given=hold(window,{signal:page.signal,asyncReply:true});
 window.__failWorkspace=true;page.abort();
 assert.equal((await given.reply).status,200);
 const next=await window.fetch('/api/trading/workspace',{});
 assert.equal(next.status,422);
});
