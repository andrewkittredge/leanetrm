// What a booking that gives the page back before its values shows (D509): the probe that holds or fails the valued Blotter read the
// booking starts, and the checks of the pending state the page is given back in.

// Holds (__holdWorkspace) or fails once (__failWorkspace) the next valued Blotter read, and records each request path and long task.
export const releaseProbeScript=`(()=>{if(window.__releaseProbe)return;window.__releaseProbe=true;window.__releaseRequests=[];window.__longTasks=[];
 window.fetch=window.__workspaceProbe(window.fetch,async(path,init,send)=>{
  const route=String(path).replace(/^.*?\\/api\\//,'');window.__releaseRequests.push(route);
  if(route==='trading/workspace'&&window.__holdWorkspace){window.__holdWorkspace=false;await new Promise(resolve=>{window.__releaseWorkspace=()=>{window.__releaseWorkspace=undefined;resolve();};});}
  if(route==='trading/workspace'&&window.__failWorkspace){window.__failWorkspace=false;return new Response(JSON.stringify({code:'synthetic_valuation_unavailable',message:'Synthetic valuation unavailable'}),{status:422,headers:{'Content-Type':'application/json'}});}
  const response=await send(path,init);
  if(route==='trading/positions'&&response.ok)window.__factsKnownAt=(await response.clone().json()).context.knownAt;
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
