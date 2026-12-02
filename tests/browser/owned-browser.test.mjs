import test from 'node:test';
import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {EventEmitter,once} from 'node:events';
import {createServer} from 'node:http';
import {mkdtemp,rm,stat,writeFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {setTimeout as delay} from 'node:timers/promises';
import {workspaceProbe} from './workspace-probe.mjs';

test('workspace fault inspection preserves exact read proofs across both response formats',async()=>{
  const proof=JSON.stringify({'00000000-0000-0000-0000-000000000001':'synthetic-proof'});
  const complete={type:'complete',catalog:{context:{contextId:'00000000-0000-0000-0000-000000000001'}},blotter:{},summaries:[]};
  const send=workspaceProbe(async()=>new Response(JSON.stringify(complete)+'\n',
    {headers:{'Content-Type':'application/x-ndjson','X-OpenETRM-Read-References':proof}}),
    async(path,options,read)=>{
      const response=await read(path,options);
      assert.equal(response.headers.get('X-OpenETRM-Read-References'),proof);
      assert.equal(response.headers.get('Content-Type'),'application/json');
      return response;
    });
  const response=await send('/api/trading/workspace/stream',{});
  assert.equal(response.headers.get('X-OpenETRM-Read-References'),proof);
  assert.equal(response.headers.get('Content-Type'),'application/x-ndjson');
  const frames=(await response.text()).trim().split('\n').map(JSON.parse);
  assert.deepEqual(frames.at(-1).catalog,complete.catalog);
});
import {waitForBrowserPort,waitForBrowserPage,stopOwnedBrowser,stopOwnedBrowserGroup,connect,browserPageActions,closeOwnedPageFromControl,idle} from './owned-browser.mjs';

async function fixture(t,args=['-e','setInterval(()=>{},1000)']){
  const directory=await mkdtemp(join(tmpdir(),'openetrm-browser-port-'));
  const child=spawn(process.execPath,args,{stdio:'ignore'});
  t.after(async()=>{
    if(child.exitCode===null&&child.signalCode===null){const closed=once(child,'exit');child.kill('SIGTERM');await closed;}
    await rm(directory,{recursive:true,force:true});
  });
  return {directory,child,file:join(directory,'DevToolsActivePort')};
}

test('browser startup waits through missing, empty, partial and invalid port files',async t=>{
  const {directory,child,file}=await fixture(t);
  const outcome=waitForBrowserPort(directory,child).then(port=>({port}),error=>({error}));
  for(const content of [null,'','314','nonsense\n','0\n','65536\n','3.14\n','1e3\n']){
    if(content!==null)await writeFile(file,content);
    assert.equal(await Promise.race([outcome,delay(120).then(()=>null)]),null,
      'readiness must remain pending until a complete valid port line: '+JSON.stringify(content));
  }
  await writeFile(file,'31415\n/devtools/browser/synthetic');
  assert.deepEqual(await outcome,{port:31415});
});

test('browser startup accepts both valid port boundaries after a complete line',async t=>{
  for(const port of [1,65535]){
    const {directory,child,file}=await fixture(t);await writeFile(file,port+'\n');
    assert.equal(await waitForBrowserPort(directory,child),port);
  }
});

test('browser startup reports an owned process exit before readiness',async t=>{
  const {directory,child}=await fixture(t,['-e','process.exit(9)']);
  await assert.rejects(waitForBrowserPort(directory,child),/exited before readiness/);
});

test('browser startup reports an owned process signal before readiness',async t=>{
  const {directory,child}=await fixture(t);
  const outcome=waitForBrowserPort(directory,child);
  child.kill('SIGTERM');
  await assert.rejects(outcome,/exited before readiness/);
});

test('browser startup preserves a spawn error',async t=>{
  const directory=await mkdtemp(join(tmpdir(),'openetrm-browser-port-'));
  t.after(()=>rm(directory,{recursive:true,force:true}));
  const child=spawn(join(directory,'missing-browser'),[],{stdio:'ignore'});
  await assert.rejects(waitForBrowserPort(directory,child),{code:'ENOENT'});
});

test('browser startup retains its bounded readiness deadline for an invalid file',async t=>{
  const {directory,child,file}=await fixture(t);await writeFile(file,'invalid\n');
  const start=performance.now();
  await assert.rejects(waitForBrowserPort(directory,child,1000),/did not become ready/);
  assert.ok(performance.now()-start>=1000,'invalid content must not skip the readiness wait');
});

async function debuggerFixture(t,respond){
  const owned=await fixture(t),server=createServer(respond);
  await new Promise(accept=>server.listen(0,'127.0.0.1',accept));
  const port=server.address().port,page=`ws://127.0.0.1:${port}/devtools/page/synthetic`;
  t.after(async()=>{server.closeAllConnections();await new Promise(accept=>server.close(accept));});
  await writeFile(owned.file,port+'\n/devtools/browser/synthetic\n');
  return {...owned,server,port,page};
}

test('complete port metadata still waits for the debugger HTTP listener',async t=>{
  let page;
  const owned=await debuggerFixture(t,(_request,response)=>response.end(JSON.stringify([{type:'page',webSocketDebuggerUrl:page}])));
  page=owned.page;await new Promise(accept=>owned.server.close(accept));
  const result=waitForBrowserPage(owned.directory,owned.child,1000).then(value=>({value}),error=>({error}));
  await delay(150);await new Promise(accept=>owned.server.listen(owned.port,'127.0.0.1',accept));
  assert.deepEqual(await result,{value:page});
});

test('debugger readiness waits for a page after empty and nonpage target lists',async t=>{
  let page,requests=0;
  const owned=await debuggerFixture(t,(_request,response)=>response.end(JSON.stringify(++requests===1?[]:requests===2?[{type:'service_worker'}]:[{type:'page',webSocketDebuggerUrl:page}])));
  page=owned.page;
  assert.equal(await waitForBrowserPage(owned.directory,owned.child,1000),page);
  assert.equal(requests,3);
});

test('debugger readiness treats an unavailable HTTP response as not ready',async t=>{
  let page,requests=0;
  const owned=await debuggerFixture(t,(_request,response)=>{if(++requests===1){response.writeHead(503);response.end('Starting');}else response.end(JSON.stringify([{type:'page',webSocketDebuggerUrl:page}]));});
  page=owned.page;
  assert.equal(await waitForBrowserPage(owned.directory,owned.child,1000),page);
  assert.equal(requests,2);
});

test('debugger HTTP readiness remains inside the total startup deadline',{timeout:2500},async t=>{
  const closed=Promise.withResolvers();
  const owned=await debuggerFixture(t,(_request,response)=>response.once('close',closed.resolve));
  await assert.rejects(waitForBrowserPage(owned.directory,owned.child,150),/debugger.*ready|debugger.*timed out/i);
  await closed.promise;
});

test('debugger readiness timeout identifies the stage and retains its last HTTP failure',async t=>{
  const owned=await debuggerFixture(t,(_request,response)=>{response.writeHead(503);response.end('Starting');});
  await assert.rejects(waitForBrowserPage(owned.directory,owned.child,250),error=>/debugger.*startup deadline/i.test(error.message)&&/HTTP 503/.test(error.cause?.message));
});

test('debugger readiness notices an owned process exit during an HTTP wait',async t=>{
  let page;
  const owned=await debuggerFixture(t,(_request,response)=>{const timer=setTimeout(()=>response.end(JSON.stringify([{type:'page',webSocketDebuggerUrl:page}])),400);t.after(()=>clearTimeout(timer));});
  page=owned.page;
  const result=waitForBrowserPage(owned.directory,owned.child,1000);setTimeout(()=>owned.child.kill('SIGTERM'),75);
  await assert.rejects(result,/exited.*debugger|debugger.*exited/i);
});

test('debugger attachment rejects a websocket outside the exact owned loopback port',async t=>{
  const owned=await debuggerFixture(t,(_request,response)=>response.end(JSON.stringify([{type:'page',webSocketDebuggerUrl:'ws://example.invalid:1234/devtools/page/synthetic'}])));
  await assert.rejects(waitForBrowserPage(owned.directory,owned.child,1000),/owned.*debugger|debugger.*owned/i);
});

test('browser teardown awaits successful SIGKILL escalation',async t=>{
  // The handler must be installed before exercising the graceful-stop deadline.
  const ready=spawn(process.execPath,['-e',"process.on('SIGTERM',()=>{});process.stdout.write('ready');setInterval(()=>{},1000)"],{stdio:['ignore','pipe','ignore']});
  t.after(async()=>{if(ready.exitCode===null&&ready.signalCode===null){const stopped=once(ready,'exit');ready.kill('SIGKILL');await stopped;}});
  await once(ready.stdout,'data');
  await stopOwnedBrowser(ready,undefined,75);
  assert.equal(ready.signalCode,'SIGKILL');
  assert.equal(ready.exitCode,null);
});

test('group teardown stops helpers that outlive the browser before its profile is removed',async t=>{
  // A synthetic browser exits on SIGTERM while its helper keeps writing into the profile, as Chrome's helpers can.
  const directory=await mkdtemp(join(tmpdir(),'openetrm-browser-group-'));
  const helper="const {mkdirSync,writeFileSync}=require('node:fs');setInterval(()=>{mkdirSync(process.argv[1]+'/Default',{recursive:true});writeFileSync(process.argv[1]+'/Default/state','x');},5)";
  const browser=spawn(process.execPath,['-e',`require('node:child_process').spawn(process.execPath,['-e',${JSON.stringify(helper)},process.argv[1]],{stdio:'ignore'});process.on('SIGTERM',()=>process.exit(0));process.stdout.write('ready');setInterval(()=>{},1000)`,directory],{stdio:['ignore','pipe','ignore'],detached:true});
  t.after(async()=>{try{process.kill(-browser.pid,'SIGKILL');}catch{}await rm(directory,{recursive:true,force:true});});
  await once(browser.stdout,'data');
  const state=join(directory,'Default','state'),until=performance.now()+5000;
  while(performance.now()<until){
    try{await stat(state);break;}catch(error){if(error.code!=='ENOENT')throw error;}
    await delay(10);
  }
  await stat(state); // The helper is writing before shutdown; readiness timeout must fail the check.
  await stopOwnedBrowserGroup(browser,undefined,200);
  await rm(directory,{recursive:true,force:true});
  await delay(100);
  await assert.rejects(stat(directory),{code:'ENOENT'},'no owned helper may write into the removed profile');
});

test('failed browser cleanup retains the original failure and cleanup detail',async()=>{
  const primary=Error('Synthetic debugger startup failure'),child=new EventEmitter(),signals=[];
  Object.assign(child,{exitCode:null,signalCode:null,pid:42,kill:signal=>{signals.push(signal);return true;}});
  await assert.rejects(stopOwnedBrowser(child,primary,20),error=>error instanceof AggregateError&&error.cause===primary&&error.errors[0]===primary&&/cleanup|stop|shutdown/i.test(error.errors[1].message));
  assert.deepEqual(signals,['SIGTERM','SIGKILL']);
});


// A debugger connection opened on a socket the check drives. Its deadlines run on the check's clock.
async function connection(t){
  t.mock.timers.enable({apis:['setTimeout']});
  const sent=[],socket={send:text=>sent.push(JSON.parse(text))},opening=connect(socket);
  socket.onopen();
  return {socket,sent,...await opening};
}

test('an evaluation gives the value of its reply, or fails by the exception its page threw',async t=>{
  const {socket,sent,evaluate}=await connection(t);
  const value=evaluate('1+1'),thrown=evaluate('synthetic()');
  socket.onmessage({data:JSON.stringify({id:sent[0].id,result:{result:{value:2}}})});
  socket.onmessage({data:JSON.stringify({id:sent[1].id,result:{exceptionDetails:{text:'Uncaught synthetic failure'}}})});
  assert.equal(await value,2);
  await assert.rejects(thrown,/Uncaught synthetic failure/);
});

test('a command the browser never answers fails by its name, and an evaluation by the start of its expression too',async t=>{
  const {command,evaluate}=await connection(t),long='synthetic+'.repeat(40);
  const unanswered=[
    assert.rejects(command('Page.enable'),{message:'Browser command timed out: Page.enable'}),
    assert.rejects(evaluate('document.title'),{message:'Browser command timed out: Runtime.evaluate: document.title'}),
    assert.rejects(evaluate(long),{message:'Browser command timed out: Runtime.evaluate: '+long.slice(0,160)}),
  ];
  t.mock.timers.tick(20000);
  await Promise.all(unanswered);
});

test('a command sent after the connection closed fails at once as closed, not later as unanswered',async t=>{
  const {socket,command}=await connection(t);
  socket.onclose();
  const sent=assert.rejects(command('Page.navigate'),{message:'Browser connection closed.'});
  t.mock.timers.tick(20000);
  await sent;
});

test('a command or evaluation nobody waits for is not reported by itself when the connection closes',async t=>{
  const unhandled=[],note=reason=>unhandled.push(reason);
  process.on('unhandledRejection',note);t.after(()=>process.off('unhandledRejection',note));
  const {socket,command,evaluate}=await connection(t);
  const waited=assert.rejects(command('Page.enable'),{message:'Browser connection closed.'});
  command('Page.navigate');evaluate('document.title');
  socket.onclose();
  command('Page.reload');evaluate('document.title');
  await waited;await new Promise(resolve=>setImmediate(resolve));
  assert.deepEqual(unhandled,[]);
});


test('a booking action may explicitly await its write and holdings refresh beyond the ordinary readiness budget',async()=>{
  let elapsed=0,clicks=0;
  const actions=browserPageActions(async expression=>{
    if(expression===idle)return elapsed>=11000;
    assert.match(expression,/synthetic-book/);clicks++;return undefined;
  },{pause:async ms=>{elapsed+=ms;},now:()=>elapsed});
  await actions.click('#synthetic-book',35000);
  assert.equal(clicks,1,'a longer wait must never resubmit a financial command');
  assert.equal(elapsed,11000);
});

test('ordinary page readiness keeps its short bound when the page never becomes idle',async()=>{
  let elapsed=0,polls=0;
  const actions=browserPageActions(async expression=>{assert.equal(expression,idle);polls++;return false;},
    {pause:async ms=>{elapsed+=ms;},now:()=>elapsed});
  await assert.rejects(actions.wait(idle),/Timed out/);
  assert.equal(elapsed,10000);assert.equal(polls,200);
});

test('a wait across a navigation polls the next page when the navigation cuts a poll off, and still fails on any other error',async()=>{
  const navigated=Error(JSON.stringify({code:-32000,message:'Inspected target navigated or closed'}));
  let elapsed=0,polls=0;
  const actions=browserPageActions(async()=>{polls++;if(polls===2)throw navigated;return polls===3;},{pause:async ms=>{elapsed+=ms;},now:()=>elapsed});
  await actions.wait("location.pathname==='/auth'");
  assert.equal(polls,3);
  const failing=browserPageActions(async()=>{throw Error(JSON.stringify({code:-32000,message:'Cannot find context with specified id'}));},{pause:async()=>{},now:()=>0});
  await assert.rejects(failing.wait(idle),/Cannot find context/);
  const clicking=browserPageActions(async()=>{throw navigated;},{pause:async()=>{},now:()=>0});
  await assert.rejects(clicking.click('#synthetic-book'),/navigated or closed/,'only a poll is repeated, never an action');
});

test('page action wait overrides stay finite and reject invalid budgets before clicking',async()=>{
  let calls=0;
  const actions=browserPageActions(async()=>{calls++;return true;});
  for(const invalid of [0,-1,Infinity,NaN,60001]){
    await assert.rejects(actions.click('#synthetic-book',invalid),/finite.*positive/);
    await assert.rejects(actions.wait(idle,invalid),/finite.*positive/);
  }
  assert.equal(calls,0);
});


test('settlement form waits for write, holdings and inspection without submitting twice',async()=>{
  let elapsed=0,submissions=0;
  const actions=browserPageActions(async expression=>{
    if(expression===idle)return elapsed>=46000;
    assert.match(expression,/synthetic-payment-form/);assert.match(expression,/requestSubmit/);submissions++;
  },{pause:async ms=>{elapsed+=ms;},now:()=>elapsed});
  await actions.submit('#synthetic-payment-form',60000);
  assert.equal(submissions,1,'refreshing financial state must never repeat the payment');
  assert.equal(elapsed,46000);
});

test('closing a popup accepts its lost debugger reply only after that exact target disappears',async()=>{
  let requests=0,closed=false,cleaned=0;
  const page={evaluate:async()=>{requests++;closed=true;throw Error('Browser connection closed.');},close:async()=>{cleaned++;}};
  await closeOwnedPageFromControl(page,async()=>!closed,'#close',{pause:async()=>{}});
  assert.equal(requests,1);assert.equal(cleaned,1);
});

test('closing a popup still confirms disappearance after a successful action reply',async()=>{
  let reads=0,cleaned=0;
  const page={evaluate:async()=>true,close:async()=>{cleaned++;}};
  await closeOwnedPageFromControl(page,async()=>++reads<3,'#close',{pause:async()=>{}});
  assert.equal(reads,3);assert.equal(cleaned,1);
});

test('a popup disconnect cannot pass while its target still exists',async()=>{
  let cleaned=0;
  const page={evaluate:async()=>{throw Error('Browser connection closed.');},close:async()=>{cleaned++;}};
  await assert.rejects(closeOwnedPageFromControl(page,async()=>true,'#close',{pause:async()=>{}}),/did not close/);
  assert.equal(cleaned,0);
});

test('an already missing popup or an unrelated action failure cannot pass its close check',async()=>{
  let requests=0,cleaned=0;
  const failure=Error('Unexpected evaluation failure');
  const page={evaluate:async()=>{requests++;throw failure;},close:async()=>{cleaned++;}};
  await assert.rejects(closeOwnedPageFromControl(page,async()=>false,'#close'),/already closed/);
  assert.equal(requests,0);
  await assert.rejects(closeOwnedPageFromControl(page,async()=>true,'#close'),error=>error===failure);
  assert.equal(cleaned,0);
});

test('a listener hears the browser’s events until it stops listening, and replies stay with their commands',async t=>{
  const {socket,sent,command,listen}=await connection(t),heard=[];
  const stop=listen(message=>heard.push(message.method));
  const reply=command('Tracing.end');
  socket.onmessage({data:JSON.stringify({method:'Tracing.dataCollected',params:{value:[]}})});
  socket.onmessage({data:JSON.stringify({id:sent[0].id,result:{}})});
  stop();
  socket.onmessage({data:JSON.stringify({method:'Tracing.tracingComplete',params:{}})});
  assert.deepEqual(await reply,{});
  assert.deepEqual(heard,['Tracing.dataCollected']);
});
