// Measures the actual application and paint in an owned synthetic preview.
import {readFile,writeFile} from 'node:fs/promises';
import {withOwnedBrowser} from '../tests/browser/owned-browser.mjs';

const [targetFile,browser,output]=process.argv.slice(2);
const target=JSON.parse(await readFile(targetFile,'utf8'));
function observeLoad(expectedKeys){
 const gridModule=import('/vendor/tabulator.js');
 window.beginBlotterMeasurement=(from=performance.now())=>{
  window.blotterMeasurement=undefined;
  window.blotterObserver?.disconnect();
  let pending=false,facts,finishing=false;
  const observer=new MutationObserver(()=>{
   const page=document.getElementById('futures-page');
   if(!page||page.hidden)return;
   if(page.dataset.pricingState==='pending')pending=true;
   const preview=document.getElementById('blotter-facts-preview');
   if(facts===undefined&&preview&&!preview.hidden&&preview.querySelector('tbody tr'))facts=performance.now()-from;
   if(!pending||finishing||page.dataset.pricingState!=='complete')return;
   finishing=true;
   (async()=>{
    const {TabulatorFull}=await gridModule;
    const end=performance.now()+60000;
    let keys;
    for(;;){
     if(window.blotterObserver!==observer)return;
     const element=document.querySelector('#desk-positions .standard-data-grid');
     const table=element?TabulatorFull.findTable(element)[0]:null;
     keys=table?.getData().map(row=>row.__key).sort();
     if(element&&!element.classList.contains('stale')&&JSON.stringify(keys)===JSON.stringify(expectedKeys))break;
     if(performance.now()>end)throw Error('The complete expected grid was not installed.');
     await new Promise(requestAnimationFrame);
    }
    await new Promise(requestAnimationFrame);await new Promise(requestAnimationFrame);
    if(window.blotterObserver!==observer)return;
    window.blotterMeasurement={timeOrigin:performance.timeOrigin,bookedFactsMs:facts??null,completePaintMs:performance.now()-from,
     snapshotId:document.getElementById('snapshot')?.value,
     positions:keys.length,
     renderedRows:document.querySelectorAll('#desk-positions .tabulator-row:not(.tabulator-group)').length,
     error:document.getElementById('error')?.hidden===false?document.getElementById('error').textContent:null,
     completedRequests:performance.getEntriesByType('resource').filter(entry=>entry.name.includes('/api/')&&entry.startTime>=from)
      .map(entry=>({path:new URL(entry.name).pathname,durationMs:entry.duration,transferBytes:entry.transferSize,decodedBodyBytes:entry.decodedBodySize}))};
    observer.disconnect();
   })().catch(error=>{if(window.blotterObserver===observer)window.blotterMeasurement={error:String(error)};observer.disconnect();});
  });
  observer.observe(document,{subtree:true,childList:true,attributes:true});
  window.blotterObserver=observer;
 };
}
const result={scope:'all authorized books',protocol:'Blotter click to every expected grid row installed and two animation frames. Each sample starts in a freshly loaded page after selecting the exact benchmark close. Login, page bootstrap and close selection are outside the clock. API process is already warm; completed requests only.',navigation:[]};
await withOwnedBrowser(targetFile,browser,async({command,evaluate,wait,persona,set,idle,url})=>{
 await command('Emulation.setDeviceMetricsOverride',{width:1440,height:1050,deviceScaleFactor:1,mobile:false});
 await command('Page.addScriptToEvaluateOnNewDocument',{source:`(${observeLoad.toString()})(${JSON.stringify(target.rowKeys)});`});
 await command('Page.navigate',{url});await wait(idle,60000);await persona('trader');await wait(idle,60000);
 async function selectClose(){const snapshot=await evaluate(`(async()=>{const data=await(await window.workspaceFetch('/api/workspace')).json();
  const frames=data.frames.filter(frame=>frame.at===${JSON.stringify(target.snapshotAt)}&&data.initialFrameIds.includes(frame.id));
  if(frames.length!==1)throw Error('The owned browser requires one exact initial benchmark frame.');return frames[0].id;})()`);
 await set('#snapshot',snapshot);await wait(idle,60000);}
 async function collect(kind){
  await wait('window.blotterMeasurement!==undefined',60000);
  const sample=await evaluate('window.blotterMeasurement');
  if(sample.error||sample.renderedRows<1)throw Error('No complete financial grid: '+JSON.stringify(sample));
  const at=await evaluate(`(async()=>{const data=await(await window.workspaceFetch('/api/workspace')).json();
   return data.frames.find(frame=>frame.id===${JSON.stringify(sample.snapshotId)})?.at;})()`);
  if(at!==target.snapshotAt)throw Error('The measured page changed the selected market frame: '+JSON.stringify({at,expected:target.snapshotAt}));
  sample.snapshotAt=at;
  result[kind].push(sample);
 }
 for(let sample=0;sample<target.samples;sample++){
   await evaluate("document.getElementById('nav-market').click();true");await wait(idle,60000);
   const previous=await evaluate('performance.timeOrigin');
   await command('Page.reload',{ignoreCache:true});
   await wait(`performance.timeOrigin!==${JSON.stringify(previous)}&&document.readyState==='complete'`,60000);
   await wait(idle,60000);
  await selectClose();
  if(await evaluate("document.querySelectorAll('#desk-positions .tabulator-row:not(.tabulator-group)').length>0"))
   throw Error('A fresh-page sample must not already contain a financial grid.');
  await evaluate("window.beginBlotterMeasurement();document.getElementById('nav-futures').click();true");
  await collect('navigation');await wait(idle,60000);
 }
});
await writeFile(output,JSON.stringify(result,null,2)+'\n');
console.log('BLOTTER_BROWSER='+JSON.stringify(result));
