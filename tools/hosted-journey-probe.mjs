// Observes the rendered application; it does not replace requests or pricing.
export function installJourneyProbe(){
 const now=()=>performance.timeOrigin+performance.now();
 const probe=window.__hostedJourney={longTasks:[],expectedKeys:null};
 try{new PerformanceObserver(list=>{for(const e of list.getEntries())if(probe.longTasks.length<1000)probe.longTasks.push({at:performance.timeOrigin+e.startTime,durationMs:e.duration});}).observe({type:'longtask',buffered:true});}catch{}
 let finishing=false,gridModule;
 const observer=new MutationObserver(()=>{
  const page=document.getElementById('futures-page');
  if(!page||page.hidden||probe.blotterClicked===undefined)return;
  const facts=document.getElementById('blotter-facts-preview');
  if(probe.firstFacts===undefined&&facts&&!facts.hidden&&facts.querySelector('tbody tr'))probe.firstFacts=now();
  if(page.dataset.pricingState!=='complete'||finishing||probe.gridPainted!==undefined)return;
  finishing=true;
  void(async()=>{
   const {TabulatorFull}=await(gridModule??=import('/vendor/tabulator.js'));
   const until=performance.now()+60000;
   const visible=node=>node?.checkVisibility()&&node.getBoundingClientRect().height>0;
   const state=()=>{
    const node=document.querySelector('#desk-positions .standard-data-grid');
    const table=node?TabulatorFull.findTable(node)[0]:null;
    const keys=table?.getData().map(row=>row.__key).sort();
    return {node,keys,context:page.dataset.pricingContext,ready:page.dataset.pricingState==='complete'&&visible(page)&&visible(node)&&!node.classList.contains('stale')&&Array.isArray(keys)&&(keys.length===0||[...node.querySelectorAll('.tabulator-row')].some(visible))};
   };
   let candidate;
   while(performance.now()<until){
    const before=state();
    if(before.ready&&before.context){
     if(!candidate||candidate.node!==before.node||candidate.context!==before.context||candidate.serialized!==JSON.stringify(before.keys)){
      await new Promise(requestAnimationFrame);await new Promise(requestAnimationFrame);
      const after=state();
      candidate=after.ready&&after.node===before.node&&after.context===before.context&&JSON.stringify(after.keys)===JSON.stringify(before.keys)
       ?{node:after.node,context:after.context,serialized:JSON.stringify(after.keys),at:now()}:undefined;
     }
     // Capture paint in-page, then validate against the independently received stream.
     // Debugger parsing and round trips must not become part of the measured render time.
     if(candidate&&Array.isArray(probe.expectedKeys)&&candidate.serialized===JSON.stringify(probe.expectedKeys)){
      const final=state();
      if(final.ready&&final.node===candidate.node&&final.context===candidate.context&&JSON.stringify(final.keys)===candidate.serialized){
       probe.installedRows=final.keys.length;probe.gridPainted=candidate.at;return;
      }
     }
    }else{
     candidate=undefined;
    }
    await new Promise(requestAnimationFrame);
   }
   throw Error('The complete expected grid was not installed.');
  })().catch(()=>{probe.failure='complete-grid-observation-failed';});
 });
 observer.observe(document,{subtree:true,childList:true,attributes:true});
}

export const journeyProbeSource=`(${installJourneyProbe.toString()})();`;

// Only the runner's own fresh-profile, unbooked diagnostic drafts may be left.
export async function navigateDiagnosticScreen(selector,discardOwnedDraft=false){
 const control=document.querySelector(selector);
 if(!control?.checkVisibility()||control.disabled)throw Error('The requested navigation is unavailable.');
 const start=performance.timeOrigin+performance.now();control.click();
 await new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve)));
 const confirmations=[...document.querySelectorAll('button')].filter(b=>b.checkVisibility()&&b.textContent.trim()==='Discard changes');
 if(confirmations.length){
  if(!discardOwnedDraft||confirmations.length!==1)throw Error('Unexpected draft confirmation.');
  confirmations[0].click();
 }
 return start;
}
