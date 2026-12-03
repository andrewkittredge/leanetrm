import {idle} from './owned-browser.mjs';

// Page.reload returns before navigation finishes. Readiness must belong to the new document.
export async function reloadPage({command,evaluate,wait}){
  const previous=await evaluate('performance.timeOrigin');
  await command('Page.reload');
  await wait(`performance.timeOrigin!==${previous}&&${idle}`);
}

// A page that may ask before it unloads is reloaded as a person who answers Leave: once a person has used the page, the browser shows
// the question, and the reload waits on the answer.
export async function reloadPageLeaving({command,evaluate,wait}){
  const previous=await evaluate('performance.timeOrigin');
  await evaluate('setTimeout(()=>location.reload(),0);true');
  for(let n=0;n<100;n++){
    if(await command('Page.handleJavaScriptDialog',{accept:true}).then(()=>true,()=>false))break;
    if(await evaluate(`performance.timeOrigin!==${previous}`).catch(()=>false))break;
    await new Promise(resolve=>setTimeout(resolve,50));
  }
  await wait(`performance.timeOrigin!==${previous}&&${idle}`);
}
