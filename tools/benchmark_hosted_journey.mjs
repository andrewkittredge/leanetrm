// Explicitly requested, sequential, read-only diagnostics on one hosted origin.
// Sign-in is manual in an isolated browser profile; no password or cookie is read.
import {spawn} from 'node:child_process';
import {mkdtemp,writeFile,stat,mkdir,rm} from 'node:fs/promises';
import {resolve,join} from 'node:path';
import {setTimeout as delay} from 'node:timers/promises';
import {connect,waitForBrowserPage,stopOwnedBrowserGroup,idle} from '../tests/browser/owned-browser.mjs';
import {admitRequest,journeyTimings,readSummary,settledAfterPaint} from './hosted-benchmark-contract.mjs';
import {journeyProbeSource,navigateDiagnosticScreen} from './hosted-journey-probe.mjs';
import {fenceBrowser,onInterrupt} from './hosted-browser-fence.mjs';

const [originArgument,browserArgument,outputArgument,authorization,inspection]=process.argv.slice(2);
if(inspection!==undefined&&inspection!=='--inspect')throw Error('Unknown diagnostic option.');
if(inspection&&!process.stdin.isTTY)throw Error('--inspect requires an interactive terminal for finish/reload-policy commands.');
const origin=new URL(originArgument);
if(origin.protocol!=='https:'||origin.origin+'/'!==origin.href||origin.username||origin.password||authorization!=='--allow-hosted-readonly')
 throw Error('Supply one explicit HTTPS origin, installed browser, private output directory and --allow-hosted-readonly.');
const output=resolve(outputArgument),browser=resolve(browserArgument);
if(!(await stat(output)).isDirectory()||!(await stat(browser)).isFile())throw Error('The output directory and installed browser must exist.');
const directory=await mkdtemp(join(output,'browser-'));
await mkdir(join(directory,'Default'));
await writeFile(join(directory,'Default','Preferences'),JSON.stringify({credentials_enable_service:false,profile:{password_manager_enabled:false}}),{mode:0o600});
const report={protocol:'hosted_login_journey_v1',origin:origin.origin,startedAt:new Date().toISOString(),cache:'fresh isolated browser profile; server process remains running',
 viewport:{width:1440,height:1050},samples:1,requests:[],logicalReads:[],blocked:[],screens:[],curves:[],errors:[],notes:['Manual credential entry is outside the clock. Timing starts at the real login POST.','Diagnostic page requests permit sign-in and listed reads; unrelated installed extension targets are outside this guard.','One fresh-login observation is not a latency distribution or a cold-server measurement.']};
const chrome=spawn(browser,['--no-first-run','--no-default-browser-check','--disable-background-networking','--disable-component-update','--disable-sync','--disable-extensions','--disable-default-apps','--metrics-recording-only',
 `--user-data-dir=${directory}`,'--remote-debugging-address=127.0.0.1','--remote-debugging-port=0','--window-size=1440,1050','about:blank'],{detached:true,stdio:'ignore'});
let socket,driver,fence,primaryError,loginSubmitted,streamComplete,expectedKeys,stage='browser-startup',cleaning=false;
const cancellation=new AbortController();
const interrupt=code=>{if(!cleaning&&!cancellation.signal.aborted){cancellation.abort(code);driver?.abandon('Hosted diagnostic interrupted.');}};
const removeInterrupts=onInterrupt(interrupt);
let finishInspection=false,requestPolicy=admitRequest;
const controlInput=chunk=>{
 if(String(chunk).trim()==='finish')finishInspection=true;
 if(String(chunk).trim()==='reload-policy')track(import('./hosted-benchmark-contract.mjs?reload='+Date.now()).then(module=>{requestPolicy=module.admitRequest;console.log('READ_POLICY_RELOADED');}),'policy-reload-failed');
};
if(inspection){process.stdin.setEncoding('utf8');process.stdin.on('data',controlInput);process.stdin.resume();}
const requests=new Map(),logical=new Map(),pending=new Set();let lastFiniteRequest=0;
const save=()=>writeFile(join(output,'hosted-journey.json'),JSON.stringify(report,null,2)+'\n',{mode:0o600});
function track(promise,category='network-measurement-failed'){pending.add(promise);promise.catch(()=>{if(!cleaning&&!cancellation.signal.aborted)report.errors.push(category);}).finally(()=>pending.delete(promise));}
const safePath=url=>{const u=new URL(url);return u.pathname.replace(/[a-f0-9]{8}-[a-f0-9-]{27,}/gi,':id');};
try{
 const pageSocket=await waitForBrowserPage(directory,chrome);cancellation.signal.throwIfAborted();socket=new WebSocket(pageSocket);
 driver=await connect(socket);cancellation.signal.throwIfAborted();const {command,evaluate}=driver;
 async function wait(expression,timeout=90000){
  const until=performance.now()+timeout;
  while(performance.now()<until){
   cancellation.signal.throwIfAborted();
   if(chrome.exitCode!==null)throw Error('The owned benchmark browser exited.');
   try{if(await evaluate(expression))return;}catch(error){if(!/context|navigated|closed/i.test(error.message))throw error;}
   await delay(50,undefined,{signal:cancellation.signal});
  }
  throw Error('The hosted page did not reach its required state within '+timeout+' ms.');
 }
 async function bodySummary(id,entry){
  if(entry.path==='/auth/login'||!entry.path.startsWith('/api/')||entry.path==='/api/async-reads/events')return;
  if(!entry.path.endsWith('/trading/workspace/stream')&&!entry.path.startsWith('/api/ppa/'))return;
  const raw=await command('Network.getResponseBody',{requestId:id});
  const body=raw.base64Encoded?Buffer.from(raw.body,'base64').toString():raw.body;
  if(entry.path.endsWith('/trading/workspace/stream')){
   const frames=body.trim().split('\n').map(line=>JSON.parse(line));
   const first=frames[0],last=frames.at(-1),rows=frames.flatMap(frame=>frame.type==='rows'?frame.rows:[]);
   if(first.type!=='start'||last.type!=='complete'||first.positions!==last.positions||rows.length!==last.positions||frames.filter(f=>f.type==='complete').length!==1)
    throw Error('The Blotter stream did not provide a complete position set.');
   expectedKeys=rows.map(row=>row.tradeId+':'+row.bindingId).sort();
   if(new Set(expectedKeys).size!==expectedKeys.length)throw Error('The streamed position identities are not unique.');
   report.workload={...readSummary({holdings:rows}),scenarios:1,scope:'initial authorized trade view',serverSummary:readSummary(last.blotter)};
   streamComplete=entry.finishedEpochMs;
   await evaluate(`window.__hostedJourney.expectedKeys=${JSON.stringify(expectedKeys)};true`);
  }else{
   let value;try{value=JSON.parse(body);}catch{return;}
   entry.result=readSummary(value);
   if(typeof value.code==='string')entry.errorCode=value.code;
   entry.serializedBodyBytes=Buffer.byteLength(body);
   if(value.receipt)entry.receiptBytes=Buffer.byteLength(JSON.stringify(value.receipt));
  }
 }
 socket.addEventListener('message',event=>{
  const message=JSON.parse(event.data),p=message.params;if(!message.method)return;
  if(message.method==='Fetch.requestPaused'){
   const allowed=requestPolicy(origin.origin,p.request);
   if(!allowed)report.blocked.push({path:safePath(p.request.url),method:p.request.method,atEpochMs:Date.now(),stage});
   track(command(allowed?'Fetch.continueRequest':'Fetch.failRequest',allowed?{requestId:p.requestId}:{requestId:p.requestId,errorReason:'BlockedByClient'}));
  }
  if(message.method==='Network.requestWillBeSent'){
   const url=new URL(p.request.url);if(url.origin!==origin.origin)return;
   if(p.redirectResponse&&requests.has(p.requestId)){
    const old=requests.get(p.requestId);old.status=p.redirectResponse.status;old.durationMs=(p.timestamp-old.timestamp)*1000;
   }
   const entry={path:safePath(p.request.url),method:p.request.method,startedEpochMs:p.wallTime*1000,timestamp:p.timestamp,decodedBytes:0};
   requests.set(p.requestId,entry);report.requests.push(entry);
   if(url.pathname.startsWith('/api/')&&!['/api/async-reads/events','/api/trading/changes'].includes(url.pathname))lastFiniteRequest=Date.now();
   if(url.pathname==='/auth/login'&&p.request.method==='POST')loginSubmitted=entry.startedEpochMs;
   if(url.pathname==='/api/async-reads'&&p.request.method==='POST'){
    try{const request=JSON.parse(p.request.postData);if(typeof request.requestId==='string')logical.set(request.requestId,{operation:request.operation,startedEpochMs:entry.startedEpochMs});}catch{}
   }
  }
  if(message.method==='Network.responseReceived'){
   const entry=requests.get(p.requestId);if(!entry)return;
   Object.assign(entry,{status:p.response.status,mimeType:p.response.mimeType,protocol:p.response.protocol,
    headersMs:(p.timestamp-entry.timestamp)*1000,timing:p.response.timing,fromDiskCache:p.response.fromDiskCache??false,
    contentEncoding:Object.entries(p.response.headers).find(([key])=>key.toLowerCase()==='content-encoding')?.[1]??null});
  }
  if(message.method==='Network.dataReceived'){
   const entry=requests.get(p.requestId);if(entry)entry.decodedBytes+=p.dataLength;
  }
  if(message.method==='Network.loadingFinished'){
   const entry=requests.get(p.requestId);if(!entry)return;
   entry.durationMs=(p.timestamp-entry.timestamp)*1000;entry.finishedEpochMs=entry.startedEpochMs+entry.durationMs;entry.encodedBytes=p.encodedDataLength;
   track(bodySummary(p.requestId,entry));
  }
  if(message.method==='Network.loadingFailed'){
   const entry=requests.get(p.requestId);if(entry){entry.failed=true;entry.cancelled=p.canceled??false;entry.error='request-failed';entry.finishedEpochMs=entry.startedEpochMs+(p.timestamp-entry.timestamp)*1000;}
  }
  if(message.method==='Network.eventSourceMessageReceived'&&p.eventName==='response'){
   try{
    const reply=JSON.parse(p.data),start=logical.get(reply.requestId);if(!start)return;
    const stream=requests.get(p.requestId);if(!stream)return;
    report.logicalReads.push({...start,durationMs:stream.startedEpochMs+(p.timestamp-stream.timestamp)*1000-start.startedEpochMs,state:reply.state,
     responseBytes:Buffer.byteLength(p.data),errorCode:reply.error?.code,result:readSummary(reply.result)});logical.delete(reply.requestId);
   }catch{report.errors.push('An asynchronous response could not be measured.');}
  }
 });
 await command('Page.enable');await command('Runtime.enable');
 await command('Network.enable',{maxTotalBufferSize:64*1024*1024,maxResourceBufferSize:16*1024*1024,maxPostDataSize:32768});
 await command('Fetch.enable',{patterns:[{urlPattern:'*',requestStage:'Request'}]});
 fence=await fenceBrowser(pageSocket,interrupt);
 cancellation.signal.throwIfAborted();
 await command('Emulation.setDeviceMetricsOverride',{...report.viewport,deviceScaleFactor:1,mobile:false});
 await command('Emulation.setFocusEmulationEnabled',{enabled:true});
 await command('Page.addScriptToEvaluateOnNewDocument',{source:journeyProbeSource});
 const version=await command('Browser.getVersion');report.browser={product:version.product,userAgent:version.userAgent,jsVersion:version.jsVersion};
 cancellation.signal.throwIfAborted();
 await command('Page.navigate',{url:origin.origin+'/auth'});
 await writeFile(join(output,'browser-control.json'),JSON.stringify({pid:chrome.pid,profile:directory,socket:socket.url}),{mode:0o600});
 console.log('SIGN_IN_REQUIRED: Sign in once in the separate benchmark browser. The runner will then open Blotter and inspect read-only screens automatically.');
 stage='fresh-login';
 const startupFailure="location.pathname==='/app'&&!!document.getElementById('error')?.checkVisibility()&&!!document.getElementById('error')?.textContent.trim()";
 await wait("performance.getEntriesByName('leanetrm:workspace-ready').length>0||("+startupFailure+")",30*60*1000);
 if(await evaluate(startupFailure))throw Error('Workspace startup failed.');
 if(!Number.isFinite(loginSubmitted))throw Error('This run requires an observed fresh sign-in.');
 const workspaceReady=await evaluate("performance.timeOrigin+performance.getEntriesByName('leanetrm:workspace-ready')[0].startTime");
 stage='blotter';
 await evaluate("(()=>{const b=document.getElementById('nav-futures');if(!b||b.hidden||b.disabled)throw Error('Blotter is unavailable to this account.');window.__hostedJourney.blotterClicked=performance.timeOrigin+performance.now();b.click();})()");
 await wait("window.__hostedJourney?.gridPainted!==undefined||!!window.__hostedJourney?.failure");
 const measured=await evaluate("({...window.__hostedJourney,expectedKeys:undefined})");
 if(measured.failure)throw Error(measured.failure);
 report.journey={...measured,loginSubmitted,workspaceReady,streamComplete,expectedRows:expectedKeys?.length};
 report.timings=journeyTimings(report.journey);await save();console.log('BLOTTER_READY '+JSON.stringify(report.timings));
 const paint="new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve)))";
 const hasError="[...document.querySelectorAll('#error,[role=alert]')].some(n=>n.checkVisibility()&&n.textContent.trim())";
 async function finiteReads(after){
  const until=performance.now()+90000;
  const ready=()=>![...requests.values()].some(r=>r.startedEpochMs>=after&&r.path.startsWith('/api/')&&!['/api/async-reads/events','/api/trading/changes'].includes(r.path)&&r.finishedEpochMs===undefined&&!r.durationMs)&&
   Date.now()-lastFiniteRequest>=500&&![...logical.values()].some(r=>r.startedEpochMs>=after);
  for(;;){
   cancellation.signal.throwIfAborted();
   if(await settledAfterPaint(ready,()=>evaluate(paint)))return;
   if(performance.now()>until)throw Error('Finite page reads did not finish.');
   await delay(50,undefined,{signal:cancellation.signal});
  }
 }
 async function screenClick(selector,discardOwnedDraft=false){
  const start=await evaluate(`(${navigateDiagnosticScreen.toString()})(${JSON.stringify(selector)},${discardOwnedDraft})`);
  await wait(idle);await evaluate(paint);return start;
 }
 await finiteReads(report.journey.blotterClicked);
 report.blotterObservation=report.blocked.some(r=>r.stage==='fresh-login'||r.stage==='blotter')?'intercepted-required-read':'complete';
 report.workspaceSettledEpochMs=await evaluate('performance.timeOrigin+performance.now()');
 await save();
 stage='curves';
 const marketStart=await screenClick('#nav-market');await finiteReads(marketStart);
 const curveCount=await evaluate("[...document.querySelectorAll('.curve-button')].filter(n=>n.checkVisibility()&&!n.disabled).length");
 report.curvesOffered=curveCount;
 for(let i=0;i<Math.min(3,curveCount);i++){
  const start=await evaluate(`(()=>{const n=[...document.querySelectorAll('.curve-button')].filter(n=>n.checkVisibility()&&!n.disabled)[${i}];const t=performance.timeOrigin+performance.now();n.click();return t;})()`);
  await wait("document.getElementById('market-page')?.dataset.readState==='ready'&&"+idle);await evaluate(paint);
  const chartPaintMs=await evaluate('performance.timeOrigin+performance.now()')-start;
  await finiteReads(start);
  report.curves.push(await evaluate(`(()=>{const canvas=document.querySelector('#curve-chart canvas'),rows=document.querySelectorAll('#contracts tbody tr');return {ordinal:${i+1},chartPaintMs:${chartPaintMs},settledMs:performance.timeOrigin+performance.now()-${start},canvas:!!canvas&&canvas.checkVisibility()&&canvas.width>0&&canvas.height>0,rows:rows.length,error:${hasError}};})()`));
 }
 stage='booking-forms';
 const entryStart=await screenClick('#nav-new-trade');await finiteReads(entryStart);
 const products=await evaluate("[...document.querySelectorAll('#new-trade-product button[id][aria-pressed]')].filter(n=>n.checkVisibility()&&!n.disabled).map(n=>n.id)");
 report.productsOffered=products.length;
 for(const id of products){
  try{
   if(!await evaluate(`document.getElementById(${JSON.stringify(id)})?.checkVisibility()`))await screenClick('#new-trade-switch',true);
   const start=await screenClick('#'+id,true);
   await wait(`${hasError}||(document.getElementById(${JSON.stringify(id)})?.getAttribute('aria-pressed')==='true'&&[...document.querySelectorAll('#position-details-form input,#position-details-form select,#position-details-form textarea')].some(n=>n.checkVisibility()))`);
   await finiteReads(start);await wait(idle);await evaluate(paint);
   report.screens.push(await evaluate(`(()=>{const root=document.getElementById('position-details-form');return {product:${JSON.stringify(id)},durationMs:performance.timeOrigin+performance.now()-${start},visibleFields:root?[...root.querySelectorAll('input,select,textarea')].filter(n=>n.checkVisibility()).length:0,error:${hasError}};})()`));
  }catch{cancellation.signal.throwIfAborted();report.screens.push({product:id,error:true,failure:'form-did-not-become-ready'});}
 }
 report.status=!curveCount||!products.length||report.blocked.length||report.errors.length||report.curves.some(c=>!c.canvas||!c.rows||c.error)||report.screens.some(s=>s.error||!s.visibleFields)?'needs-investigation':'completed';
 await save();console.log('HOSTED_JOURNEY '+JSON.stringify({status:report.status,timings:report.timings,curves:report.curves,screens:report.screens,blocked:report.blocked}));
}catch{primaryError=Error('Hosted diagnostic failed.');report.status='failed';report.failure={stage,category:cancellation.signal.reason??'required-state-or-measurement-failed'};await save();console.error('HOSTED_JOURNEY_FAILED '+JSON.stringify(report.failure));process.exitCode=1;}
finally{
 if(inspection&&!cancellation.signal.aborted&&socket?.readyState===WebSocket.OPEN){
  console.log('INSPECTION_WINDOW: The guarded browser remains available for up to 30 minutes. Send finish on stdin to clean up.');
  try{for(const until=performance.now()+30*60*1000;!finishInspection&&performance.now()<until;){cancellation.signal.throwIfAborted();await delay(100,undefined,{signal:cancellation.signal});}}catch{}
 }
 cleaning=true;
 try{
  await stopOwnedBrowserGroup(chrome,primaryError);report.ownedBrowserStopped=true;
  fence?.close();driver?.abandon();socket?.close();await Promise.allSettled([...pending]);
  await rm(directory,{recursive:true});report.ownedProfileRemoved=true;
  await rm(join(output,'browser-control.json'),{force:true});await save();
 }catch{report.status='failed';report.cleanupFailure='owned-browser-or-profile-cleanup-failed';process.exitCode=1;await save();}
 finally{removeInterrupts();process.stdin.off('data',controlInput);process.stdin.pause();}
}
