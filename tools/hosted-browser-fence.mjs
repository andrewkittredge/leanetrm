// The diagnostic permits exactly one application page. Pause its descendants
// before execution; an unexpected web popup/worker ends the run. Browser-owned
// UI and installed extension workers are outside this application boundary.
export async function fenceBrowser(pageSocketUrl,onUnexpected){
 const page=new URL(pageSocketUrl),primary=page.pathname.split('/').at(-1);
 const response=await fetch(`http://${page.host}/json/version`,{signal:AbortSignal.timeout(5000)});
 const version=await response.json(),address=new URL(version.webSocketDebuggerUrl);
 if(address.protocol!=='ws:'||address.host!==page.host||address.username||address.password||address.search||address.hash||!/^\/devtools\/browser\/[^/]+$/.test(address.pathname))throw Error('Owned browser endpoint mismatch.');
 const socket=new WebSocket(address.href);
 let sequence=0,closed=false;const pending=new Map(),ready=Promise.withResolvers();
 const call=(method,params={},sessionId)=>{
  if(closed)return Promise.reject(Error('Target fence closed.'));
  const id=++sequence,p=Promise.withResolvers();
  const timer=setTimeout(()=>{pending.delete(id);p.reject(Error('Target fence command timed out.'));},5000);
  pending.set(id,{...p,timer});socket.send(JSON.stringify({id,method,params,sessionId}));return p.promise;
 };
 const fail=()=>{if(!closed)onUnexpected('target-fence-unavailable');};
 socket.addEventListener('close',()=>{for(const p of pending.values()){clearTimeout(p.timer);p.reject(Error('Target fence closed.'));}pending.clear();fail();closed=true;});
 socket.addEventListener('error',fail);
 socket.addEventListener('message',event=>{
  const message=JSON.parse(event.data);
  if(message.id){const p=pending.get(message.id);if(!p)return;pending.delete(message.id);clearTimeout(p.timer);message.error?p.reject(Error('Target fence command refused.')):p.resolve(message.result);return;}
  if(message.method!=='Target.attachedToTarget')return;
  const {sessionId,targetInfo}=message.params;
  if(targetInfo.type==='service_worker'&&/^chrome-extension:\/\/[a-p]{32}\//.test(targetInfo.url)){
   void call('Target.detachFromTarget',{sessionId}).catch(fail);return;
  }
  // Current headful Chromium exposes its own address-bar popup as a target.
  // This exact browser-owned UI is not an application page or a worker.
  if(targetInfo.type==='browser_ui'&&['chrome://omnibox-popup.top-chrome/','chrome://omnibox-popup.top-chrome/omnibox_popup_aim.html'].includes(targetInfo.url)){
   void call('Runtime.runIfWaitingForDebugger',{},sessionId).catch(fail);return;
  }
  if(targetInfo.targetId!==primary){onUnexpected('unexpected-browser-target-'+targetInfo.type);return;}
  void(async()=>{
   await call('Target.setAutoAttach',{autoAttach:true,waitForDebuggerOnStart:true,flatten:true},sessionId);
   await call('Runtime.runIfWaitingForDebugger',{},sessionId);
   ready.resolve();
  })().catch(fail);
 });
 await new Promise((resolve,reject)=>{const timer=setTimeout(()=>reject(Error('Target fence connection timed out.')),5000);socket.addEventListener('open',()=>{clearTimeout(timer);resolve();},{once:true});socket.addEventListener('error',()=>{clearTimeout(timer);reject(Error('Target fence connection failed.'));},{once:true});});
 let readyTimer;
 try{await call('Target.setAutoAttach',{autoAttach:true,waitForDebuggerOnStart:true,flatten:true});await Promise.race([ready.promise,new Promise((_,reject)=>{readyTimer=setTimeout(()=>reject(Error('Primary target fence did not attach.')),5000);})]);}
 catch(error){closed=true;socket.close();throw error;}
 finally{clearTimeout(readyTimer);}
 return {close(){closed=true;socket.close();}};
}

// The caller's finally owns shutdown and deletion. Interrupts must reach it.
export function onInterrupt(interrupt){
 const handlers=new Map(['SIGINT','SIGTERM','SIGHUP'].map(signal=>[signal,()=>interrupt('interrupted-'+signal.toLowerCase())]));
 for(const [signal,handler]of handlers)process.on(signal,handler);
 return ()=>{for(const [signal,handler]of handlers)process.off(signal,handler);};
}
