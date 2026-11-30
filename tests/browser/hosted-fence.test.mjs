import test from 'node:test';
import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {createServer} from 'node:http';
import {mkdtemp,rm,access} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {setTimeout as delay} from 'node:timers/promises';
import {connect,waitForBrowserPage,stopOwnedBrowserGroup} from './owned-browser.mjs';
import {fenceBrowser,onInterrupt} from '../../tools/hosted-browser-fence.mjs';
const browser=process.env.CHROME_BIN??'/Applications/Google Chrome.app/Contents/MacOS/Google Chrome';
const available=await access(browser).then(()=>true,()=>false);
const headfulAvailable=process.platform==='darwin'||process.platform==='win32'||!!process.env.DISPLAY||!!process.env.WAYLAND_DISPLAY;

for(const [kind,headless]of [['popup',true],['worker',true],['popup',false],['worker',false]])test('unexpected '+kind+' cannot execute a write ('+(headless?'headless':'headful')+')',{timeout:20000,skip:!available||!headless&&!headfulAvailable},async()=>{
 const directory=await mkdtemp(join(tmpdir(),'hosted-fence-'));
 let writes=0,blocked=false,blockedReason;
 const server=createServer((req,res)=>{
  if(req.method==='POST')writes++;
  res.setHeader('Content-Type',req.url==='/worker'?'text/javascript':'text/html');
  const script="fetch('/write',{method:'POST'})";
  res.end(req.url==='/worker'?script:req.url==='/popup'?'<script>'+script+'</script>':'Fixture');
 });
 await new Promise(r=>server.listen(0,'127.0.0.1',r));
 const chrome=spawn(browser,[...(headless?['--headless=new']:[]),'--no-first-run','--disable-background-networking','--disable-component-update','--disable-sync','--disable-extensions','--disable-default-apps','--disable-popup-blocking','--remote-debugging-port=0',`--user-data-dir=${directory}`,'about:blank'],{detached:true,stdio:'ignore'});
 let socket,fence;
 try{
  const url=await waitForBrowserPage(directory,chrome);socket=new WebSocket(url);
  const {command,evaluate}=await connect(socket);
  fence=await fenceBrowser(url,reason=>{blocked=true;blockedReason=reason;});
  await command('Page.navigate',{url:`http://127.0.0.1:${server.address().port}/`});
  while(!await evaluate("document.readyState==='complete'"))await delay(20);
  await delay(300);
  assert.equal(blocked,false,'the primary page and internal browser UI are admitted: '+blockedReason);
  await evaluate(kind==='popup'?"setTimeout(()=>window.open('/popup'),0);true":"window.worker=new Worker('/worker');true");
  for(let i=0;i<50&&!blocked;i++)await delay(20);
  assert.equal(blocked,true,'the unexpected target is caught');
  await delay(150);
  assert.equal(writes,0,'its JavaScript remains paused');
 }finally{
  await stopOwnedBrowserGroup(chrome);fence?.close();socket?.close();await rm(directory,{recursive:true});await new Promise(r=>server.close(r));
 }
});

test('interrupt handlers route all supported signals through cleanup',{timeout:5000},()=>{
 const seen=[],before=new Map(['SIGINT','SIGTERM','SIGHUP'].map(s=>[s,process.listenerCount(s)]));
 const remove=onInterrupt(code=>seen.push(code));
 for(const signal of before.keys())process.emit(signal);
 remove();
 assert.deepEqual(seen,['interrupted-sigint','interrupted-sigterm','interrupted-sighup']);
 for(const [signal,count]of before)assert.equal(process.listenerCount(signal),count);
});
