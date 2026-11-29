export async function run({command,evaluate,wait,click,set,persona,check,shot,idle,url}){
 const rows="document.querySelectorAll('#desk-positions .tabulator-row:not(.tabulator-group)').length";
 async function profileWhilePending(){
  await evaluate("document.querySelector('#profile-open').click()");
  await wait("document.querySelector('#profile-dialog').open&&document.body.getAttribute('aria-busy')==='false'");
 }
 async function open({partial=false,holdFacts=false}={}){
  await command('Emulation.setDeviceMetricsOverride',{width:1440,height:1000,deviceScaleFactor:1,mobile:false});
  await command('Page.enable');await command('Runtime.enable');await command('Page.navigate',{url:'about:blank'});await command('Page.navigate',{url});await wait("!!document.querySelector('#snapshot')&&"+idle);
  await persona('trader');
  const frame=await evaluate("(async()=>{const w=await(await window.workspaceFetch('/api/workspace')).json();return w.frames.find(f=>f.at.startsWith('2020-12-18')&&w.initialFrameIds.includes(f.id)).id;})()");
  // Changing inputs on another page starts an uncached read when the Blotter opens.
  await click('#nav-market');await set('#snapshot',frame);await wait(idle);
  await evaluate(`(()=>{const send=window.fetch;let holdFacts=${holdFacts};window.__factsReads=0;window.fetch=async(input,init)=>{
   if(String(input)==='/api/trading/positions'){
    window.__factsReads++;const response=await send(input,init);if(!response.ok)return response;
    const page=await response.json();
    if(${partial}){page.positions=Array.from({length:64},(_,i)=>({...page.positions[i%page.positions.length],tradeId:'synthetic-trade-'+Math.floor(i/2),bindingId:'synthetic-binding-'+i,deliveryFrom:'2021-01-01T05:00:13Z',deliveryTo:'2021-01-02T05:00:13Z'}));page.total=100;page.nextOffset=64;}
    window.__factsPage=page;
    if(holdFacts){holdFacts=false;await new Promise(resolve=>{window.__releaseFacts=resolve;});}
    return new Response(JSON.stringify(page),{status:200,headers:{'Content-Type':'application/json'}});
   }
   if(String(input)!=='/api/trading/workspace/stream')return send(input,init);
   window.__streamSignal=init.signal;
   const response=await send(input,init);if(!response.ok)return response;
   const frames=(await response.text()).trim().split('\\n').map(line=>JSON.parse(line));
   if(${partial})frames.find(frame=>frame.type==='start').positions=100;
   window.__streamFrames=frames;
   const first=frames.findIndex(f=>f.type==='rows'&&f.rows.length);
   if(first<0)throw Error('Synthetic portfolio has no streamed rows');
   return new Response(new ReadableStream({start(controller){
    const emit=f=>controller.enqueue(new TextEncoder().encode(JSON.stringify(f)+'\\n'));
    frames.slice(0,first+1).forEach(emit);
    window.__releaseStream=mode=>{try{
     if(mode==='denied')emit({type:'error',code:'access_denied',message:'Synthetic authority revoked'});
     else if(mode!=='truncated')for(const frame of frames.slice(first+1)){
      if(mode==='context'&&frame.type==='complete')frame.blotter.context.contextId='wrong-context';emit(frame);
     }
     controller.close();
    }catch{}};
   }}),{status:200,headers:{'Content-Type':'application/x-ndjson'}});
  };})()`);
  await evaluate("document.querySelector('#nav-futures').click()");
  await wait(`typeof window.__releaseStream==='function'&&${holdFacts?"typeof window.__releaseFacts==='function'":"document.querySelector('#blotter-load-text').textContent.includes('complete')"}&&document.body.getAttribute('aria-busy')==='false'`);
 }
 try{
  await open();
  await check('first load shows independently read booked positions while valuation is pending',"document.querySelectorAll('#blotter-facts-preview tbody tr').length>0&&!document.querySelector('#blotter-facts-preview').hidden&&document.querySelector('#blotter-facts-preview').textContent.includes('Values pending')");
  await check('booked details are visible in the positions pane before values complete',"(()=>{const cell=document.querySelector('#blotter-facts-preview tbody td'),box=cell.getBoundingClientRect();return cell.checkVisibility()&&box.height>0&&box.top>=0&&box.bottom<innerHeight;})()");
  await check('booked preview retains its own context and exact row identities without financial or row actions',"(()=>{const page=window.__factsPage,preview=document.querySelector('#blotter-facts-preview');return preview.dataset.context===page.context.contextId&&JSON.stringify([...preview.querySelectorAll('tbody tr')].map(row=>row.dataset.position))===JSON.stringify(page.positions.map(p=>JSON.stringify([p.tradeId,p.bindingId])))&&preview.querySelectorAll('button,input,a').length===0&&![...preview.querySelectorAll('th')].some(cell=>/value|price|total/i.test(cell.textContent));})()");
  await check('valuation progress advances before the final frame without displaying rows',`${rows}===0&&document.querySelector('#futures-page').dataset.pricingState==='pending'&&document.querySelector('#blotter-load-text').textContent.includes('complete')`);
  await check('pending valuation has no rows, group totals, export or risk action',"document.querySelectorAll('#desk-positions .tabulator-group').length===0&&document.querySelector('#blotter-export').disabled&&document.querySelector('#blotter-risk').disabled&&document.querySelector('#blotter-strip').textContent.includes('Pending')");
  await shot('blotter-booked-preview');
  const ordinaryDeadline=await evaluate("(async()=>{const boot=await(await window.workspaceFetch('/api/bootstrap?includeFrames=false')).json();return boot.requestDeadlines.normalMilliseconds;})()");
  await new Promise(resolve=>setTimeout(resolve,ordinaryDeadline+100));
  await check('first-load stream remains pending beyond the ordinary request budget',"!window.__streamSignal.aborted&&document.querySelector('#futures-page').dataset.pricingState==='pending'");
  await evaluate('window.__releaseStream()');await wait("document.querySelector('#futures-page').dataset.pricingState==='complete'&&"+idle);
  await check('completion displays the complete grouped report',`${rows}>0&&!document.querySelector('#blotter-export').disabled&&document.querySelector('#blotter-load-status').hidden&&document.querySelector('#blotter-strip').textContent.indexOf('Pending')<0`);
  await check('completed values replace and discard the booked preview',"document.querySelector('#blotter-facts-preview').hidden&&document.querySelector('#blotter-facts-preview').childElementCount===0&&!document.querySelector('#desk-positions').hidden");
  await shot('blotter-complete-report');
  for(const failure of ['denied','truncated','context']){
   await open();await evaluate(`window.__releaseStream(${JSON.stringify(failure)})`);
   await wait("document.querySelector('#futures-page').dataset.pricingState!=='pending'&&"+idle);
   await check(failure+' stream never displays incomplete rows or enables export',`${rows}===0&&document.querySelector('#blotter-export').disabled&&!document.querySelector('#error').hidden`,"({rows:document.querySelectorAll('#desk-positions .tabulator-row:not(.tabulator-group)').length,exportDisabled:document.querySelector('#blotter-export').disabled,errorHidden:document.querySelector('#error').hidden,error:document.querySelector('#error').textContent})");
   await check(failure==='denied'?'revoked authority clears the booked preview':'valuation failure keeps independently read facts with an explicit unavailable status',failure==='denied'?"document.querySelector('#blotter-facts-preview').hidden&&document.querySelector('#blotter-facts-preview').childElementCount===0":"!document.querySelector('#blotter-facts-preview').hidden&&document.querySelector('#blotter-facts-preview caption').textContent.includes('Valuation failed · values unavailable')");
  }
  await open({partial:true});
  await check('large scopes show only the bounded first page and preserve multiple bindings of one trade',"document.querySelectorAll('#blotter-facts-preview tbody tr').length===64&&document.querySelector('#blotter-facts-preview caption').textContent==='Showing 64 of 100 booked positions · Values pending'&&window.__factsReads===1&&new Set([...document.querySelectorAll('#blotter-facts-preview tbody tr')].map(row=>row.dataset.position)).size===64");
  await shot('blotter-booked-preview-page');
  // These actions intentionally run while pricing is pending, so the ordinary page-idle helper cannot be used.
  await profileWhilePending();const originalZone=await evaluate("document.querySelector('#zone').value");
  await set('#zone','UTC');await evaluate("document.querySelector('#preferences-form').requestSubmit()");
  await wait("!document.querySelector('#profile-dialog').open&&document.body.getAttribute('aria-busy')==='false'");
  await check('pending physical delivery facts use the selected UTC display',"document.querySelector('#blotter-facts-preview tbody tr td:nth-child(5)').textContent.startsWith('2021-01-01 05:00:13 UTC')");
  await profileWhilePending();await set('#zone','America/Chicago');await evaluate("document.querySelector('#preferences-form').requestSubmit()");
  await wait("!document.querySelector('#profile-dialog').open&&document.body.getAttribute('aria-busy')==='false'");
  await check('changing time zone refreshes pending delivery facts without another facts read',"document.querySelector('#blotter-facts-preview tbody tr td:nth-child(5)').textContent.startsWith('2020-12-31 23:00:13 UTC-06:00 · America/Chicago')&&window.__factsReads===1");
  // Later scenarios share this browser session and retain its display preferences.
  await profileWhilePending();await set('#zone',originalZone);await evaluate("document.querySelector('#preferences-form').requestSubmit()");
  await wait("!document.querySelector('#profile-dialog').open&&document.body.getAttribute('aria-busy')==='false'");
  await click('#nav-market');await evaluate('window.__releaseStream()');
  await open({holdFacts:true});await click('#nav-market');
  await evaluate('window.__releaseFacts();window.__releaseStream()');await wait(idle);
  await check('late booked facts cannot restore a preview after navigation',"document.querySelector('#futures-page').hidden&&document.querySelector('#blotter-facts-preview').hidden&&document.querySelector('#blotter-facts-preview').childElementCount===0");
  await open();await click('#nav-market');await wait(idle);
  await check('leaving the blotter cancels the active stream',"window.__streamSignal.aborted");
  await check('leaving the blotter discards an already populated booked preview',"document.querySelector('#blotter-facts-preview').hidden&&document.querySelector('#blotter-facts-preview').childElementCount===0");
  await evaluate('window.__releaseStream()');
  await check('late frames cannot restore rows after leaving the blotter',`${rows}===0&&document.querySelector('#futures-page').hidden`);
  await open();await profileWhilePending();await set('#profile','viewer');await click('#open',30000);await evaluate('window.__releaseStream()');
  await check('changing accounts discards booked facts and late valuation frames',"document.querySelector('#futures-page').hidden&&document.querySelector('#blotter-facts-preview').hidden&&document.querySelector('#blotter-facts-preview').childElementCount===0");
 }finally{await evaluate('window.__releaseStream?.()');}
}
