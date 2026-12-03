// What a booking that gives the page back before its values shows (D516): the probe that holds or fails the valued Blotter read the
// booking starts, the checks of the pending state the page is given back in, and a session that books PPAs for those checks.
import {openPpaBookings,startNewTrade} from './new-trade.mjs';
import {ppaCaptureScript,ppaTicket} from './ppa-ticket.mjs';

// Holds (__holdWorkspace, one read each time it is set) or fails once (__failWorkspace) the next valued Blotter read, a held one as it
// is answered, fails once the next booked-facts read (__failFacts), and records each request path and long task. Held reads are
// released oldest first (__releaseWorkspace), which resolves once the released reply is in. With __factsPage set, each page of booked
// facts holds at most that many rows, as a smaller page would.
export const releaseProbeScript=`(()=>{if(window.__releaseProbe)return;window.__releaseProbe=true;window.__releaseRequests=[];window.__longTasks=[];
 const held=[];
 const failure=()=>{if(!window.__failWorkspace)return null;window.__failWorkspace=false;
  return new Response(JSON.stringify({code:'synthetic_valuation_unavailable',message:'Synthetic valuation unavailable'}),{status:422,headers:{'Content-Type':'application/json'}});};
 window.fetch=window.__workspaceProbe(window.fetch,async(path,init,send)=>{
  const route=String(path).replace(/^.*?\\/api\\//,'');window.__releaseRequests.push(route);
  if(route==='trading/workspace'&&window.__holdWorkspace){
   window.__holdWorkspace=false;let release;const turn=new Promise(resolve=>{release=resolve;});
   // A reply the server has sent for an asynchronous read the page gives up arrives at once: the page waits for it before reading
   // further on that stream. A fetched reply has no such wait and stays held.
   // It is answered as sent: a failure set meanwhile is for the read that replaces it.
   const givenUp=()=>release(true);
   if(window.__asyncReadReply(init)){if(init.signal?.aborted)givenUp();else init.signal?.addEventListener('abort',givenUp,{once:true});}
   // Answered even when the page has given the read up, as a reply already on its way would be.
   const answer=turn.then(given=>(given?null:failure())??send(path,{...init,signal:undefined}));
   held.push({release,answer});
   window.__releaseWorkspace=()=>{const next=held.shift();if(!held.length)window.__releaseWorkspace=undefined;next.release();return next.answer.then(()=>undefined,()=>undefined);};
   return answer;
  }
  const failed=route==='trading/workspace'?failure():null;if(failed)return failed;
  if(route==='trading/positions'&&window.__failFacts){window.__failFacts=false;
   return new Response(JSON.stringify({code:'synthetic_facts_unavailable',message:'Synthetic facts unavailable'}),{status:422,headers:{'Content-Type':'application/json'}});}
  const response=await send(path,init);
  if(route==='trading/positions'&&response.ok){
   const page=await response.clone().json();window.__factsKnownAt=page.context.knownAt;
   if(window.__factsPage){const offset=JSON.parse(init.body).offset,positions=page.positions.slice(0,window.__factsPage);
    return new Response(JSON.stringify({...page,positions,nextOffset:offset+positions.length<page.total?offset+positions.length:null}),{status:200,headers:{'Content-Type':'application/json'}});}
  }
  return response;
 });
 new PerformanceObserver(list=>{for(const entry of list.getEntries())window.__longTasks.push(Math.round(entry.duration));}).observe({entryTypes:['longtask']});
})()`;

// The trade grid's column order now, and every column header the grid moves from here on.
export const watchColumnsScript=`(()=>{const headers=document.querySelector('#desk-positions .tabulator-headers');
 window.__columnOrder=[...headers.children].map(c=>c.getAttribute('tabulator-field'));window.__columnMoves=0;window.__longTasks=[];
 new MutationObserver(records=>{window.__columnMoves+=records.length;}).observe(headers,{childList:true});})()`;
export const columnsKept="JSON.stringify([...document.querySelector('#desk-positions .tabulator-headers').children].map(c=>c.getAttribute('tabulator-field')))===JSON.stringify(window.__columnOrder)&&window.__columnMoves===0";

// The knowledge cutoff the page header labels the Blotter with: as it reads, and exactly. A label shows the minute, which two reads can share.
export const headerCutoff="({label:document.querySelector('#header-calculation-time').textContent.split('knowledge cutoff ')[1],exact:document.querySelector('#header-calculation-time').dataset.knownAt})";
const bookedRow="document.querySelector('#blotter-facts-preview tr[data-booked]')";

/** The page given back while the booking's valued read is held: its row, its pending values, the prior totals and its terms. */
export async function checkReleased({check,wait,evaluate},{prior,state='valuing',text='Valuing…'}){
 await check('a booking gives the page back before its valuation completes',
  "document.body.getAttribute('aria-busy')==='false'&&document.querySelector('#futures-page').dataset.pricingState==='pending'&&typeof window.__releaseWorkspace==='function'");
 await check('the booked trade is drawn from its booked facts, saved, with every value cell saying it is being valued',
  `(()=>{const row=${bookedRow},cells=row?[...row.querySelectorAll('td[data-pending]')]:[];return !!row&&JSON.parse(row.dataset.position)[0]===window.ppaSavedTrade&&row.cells[0].textContent.includes('Saved · revision')&&!document.querySelector('#blotter-facts-preview').hidden&&document.querySelector('#desk-positions').hidden&&cells.length===2&&cells.every(c=>c.dataset.pending===${JSON.stringify(state)}&&c.textContent===${JSON.stringify(text)});})()`,
  `(()=>{const row=${bookedRow};return {row:row?.textContent,saved:window.ppaSavedTrade,preview:document.querySelector('#blotter-facts-preview').hidden};})()`);
 await check('the totals kept on screen are marked for the previous knowledge cutoff, and the booked rows are labelled with their own',
  `${headerCutoff}.exact===window.__factsKnownAt&&window.__factsKnownAt!==${JSON.stringify(prior.exact)}&&!document.querySelector('#desk-stale-note').hidden&&document.querySelector('#desk-stale-note').textContent.startsWith('Totals at the previous knowledge cutoff, '+${JSON.stringify(prior.label)}+' · ')&&document.querySelectorAll('#blotter-strip [data-stale]').length>0&&!document.querySelector('#position-details').classList.contains('stale')`,
  "({header:document.querySelector('#header-calculation-time').textContent,exact:document.querySelector('#header-calculation-time').dataset.knownAt,facts:window.__factsKnownAt,note:document.querySelector('#desk-stale-note').textContent})");
 await check('export is not offered for pending rows and says why',"document.querySelector('#blotter-export').disabled&&document.querySelector('#blotter-export').title==='Export is offered once the positions are valued.'");
 await check('the PPA page reads neither its catalog nor an inspection the Blotter would hide',
  "(()=>{const after=window.__releaseRequests.slice(window.__releaseRequests.findIndex(r=>/^ppa\\/(book|amend|terminate)$/.test(r))+1),blotter=after.indexOf('trading/freshness');return blotter>=0&&!after.includes('ppa/catalog')&&!after.includes('ppa/frames')&&!after.slice(0,blotter).includes('ppa/editor')&&document.querySelector('#ppa-page').hidden;})()",
  'window.__releaseRequests');
}

/** The booked position's terms, opened from its booked facts before its value. */
export async function checkBookedTerms({check,wait},{text='Valuing…'}={}){
 await wait("!!document.querySelector('#position-details #ppa-manage')&&document.body.getAttribute('aria-busy')==='false'");
 await check('the booked trade opens on its terms from its booked facts, saved and with its value pending',
  `document.querySelector('#position-details .side-panel-meta').textContent.startsWith('Saved · revision')&&document.querySelector('#position-details .side-panel-figure').textContent.includes(${JSON.stringify(text)})&&document.querySelector('#position-details').textContent.includes('PPA trade')&&!document.querySelector('#position-details').textContent.includes('Pending meter readings')`);
}

/** The valued read has replaced the booked facts: its grid, totals, label and the details' position, and nothing kept stale. */
export async function checkSwapped({check}){
 await check('the valued read replaces the booked rows, the prior totals and their label together, and the details its position',
  "document.querySelector('#blotter-facts-preview').hidden&&!document.querySelector('#desk-positions').hidden&&document.querySelector('#desk-stale-note').hidden&&document.querySelectorAll('#blotter-strip [data-stale]').length===0&&document.querySelector('#futures-page').dataset.pricingState==='complete'&&!document.querySelector('#position-details [data-pending]')&&!document.querySelector('#position-details .side-panel-meta')?.textContent.startsWith('Saved')",
  "({header:document.querySelector('#header-calculation-time').textContent,preview:document.querySelector('#blotter-facts-preview').hidden,meta:document.querySelector('#position-details .side-panel-meta')?.textContent})");
}

/**
 * A browser session that books synthetic physical PPAs from the Blotter's panel. While a booking's values are held the page is idle as
 * a person sees it, not busy though its Blotter is still valuing: `relaxed` waits for that. `book` fills and books a PPA, holding its
 * valued read unless asked not to, and resolves once the page is given back; `settle` releases the oldest held read, once one is held,
 * and waits for its reply to be in. A booking's valued read may be sent after the page is given back.
 */
export async function bookingSession(a){
 const {command,evaluate,wait,persona,set,click,idle,url,fixture}=a;
 const notBusy="document.body.getAttribute('aria-busy')==='false'";
 const relaxed={...a,wait:(expression,ms)=>wait(expression.split(idle).join(notBusy),ms),
  click:async(selector,ms)=>{await evaluate(`document.querySelector(${JSON.stringify(selector)}).click()`);await wait(notBusy,ms);}};
 await command('Runtime.enable');await command('Page.enable');await command('Emulation.setDeviceMetricsOverride',{width:1440,height:1000,deviceScaleFactor:1,mobile:false});
 await command('Page.navigate',{url:url+'/'});await wait("document.querySelectorAll('.curve-button').length>0&&"+idle);await persona('trader');
 await click('#profile-open');await set('#zone','America/New_York');await click('#preferences-form button[type=submit]');
 await evaluate(ppaCaptureScript);await evaluate(releaseProbeScript);
 async function book(reason,{hold=true,pending=false}={}){
  // A booking made while another's values are pending opens New trade from the Blotter on screen, which keeps that read.
  const driver=pending?relaxed:a,ticket=ppaTicket(driver);
  if(pending){await startNewTrade(driver);await driver.click('#new-trade-ppa');await driver.wait("document.querySelector('#page-title').textContent==='New PPA'&&"+notBusy);}
  else await openPpaBookings(driver);
  await ticket.chooseFrame(fixture.baseFrameAt);await ticket.terms('fixed_physical');
  await set('#ppa-reason',reason);await driver.click('#ppa-confirm');
  await evaluate(`window.__savedBefore=window.ppaSavedTrade;window.__submittedAt=window.__releaseRequests.length;window.__holdWorkspace=${hold};document.querySelector('#ppa-submit').click()`);
  await wait(`${notBusy}&&window.ppaSavedTrade!==window.__savedBefore${hold?"&&typeof window.__releaseWorkspace==='function'":''}`,60000);
  return evaluate('window.ppaSavedTrade');
 }
 async function settle(){await wait("typeof window.__releaseWorkspace==='function'",60000);
  await evaluate('window.__releaseWorkspace()');
  await evaluate('new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve)))');}
 // Requests of a route since the last booking was submitted.
 const since=route=>`window.__releaseRequests.slice(window.__submittedAt).filter(r=>r===${JSON.stringify(route)}).length`;
 return {notBusy,relaxed,book,settle,since};
}
// No details or row the page shows is drawn from booked facts any more: nothing in them says it is pending.
export const noPendingDetails="!document.querySelector('#position-details [data-pending]')&&!document.querySelector('#position-details .side-panel-meta')?.textContent.startsWith('Saved')&&!document.querySelector('#blotter-facts-preview tr[data-booked]')";
