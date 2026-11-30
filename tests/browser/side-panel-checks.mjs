// A position and the risk report open in the Details pane below the positions grid, and a new trade in the same pane on its own page.
// Exercise the same edits, context fencing and keyboard paths in each of them.
import {chooseProduct,newTrade,startNewTrade,closeNewTrade} from './new-trade.mjs';
const panel="(document.querySelector('#position-details')??{hidden:true})",side="document.querySelector('#position-details')";
// The details show in their own pane, never inside a row: the pane, within which they scroll, below the grid, whose row they show keeps its seven cells, or, on a page too narrow
// for panes side by side or above one another, in place of the grid.
const detailsGeometry=`(()=>{const p=${panel},holder=document.querySelector('#desk-positions .tabulator-tableholder'),row=document.querySelector('#desk-positions .open-row');return !p.hidden&&document.querySelector('#blotter-pane-details').contains(p)&&!holder.contains(p)&&
  (document.querySelector('#blotter-pane-grid').hidden||document.querySelector('#blotter-pane-details').parentElement.getBoundingClientRect().top>=holder.getBoundingClientRect().bottom-1&&(!row||[...row.querySelectorAll(':scope>.tabulator-cell')].filter(c=>c.getClientRects().length).length===7));})()`;
const tiles="JSON.stringify([...document.querySelectorAll('#blotter-strip .strip-item')].map(t=>{const r=t.getBoundingClientRect();return [r.left+scrollX,r.top+scrollY,r.width,r.height].map(Math.round);}))";
const rowSelector=kind=>`#desk-positions .tabulator-row:not(.tabulator-group):has(.desk-pill-${kind})`;
const referenceOf=kind=>`document.querySelector(${JSON.stringify(rowSelector(kind))}).querySelector('.desk-reference').textContent`;
// While the panel moves to another row its details are briefly detached: a wait on the reference keeps polling until they are back.
const panelReference="document.querySelector('#position-details-head .side-panel-reference')?.textContent";
// A desk drawn again: its read is in, and its first position is on screen.
const redrawn=idle=>`${idle}&&!!document.querySelector('#desk-positions .tabulator-row:not(.tabulator-group)')`;
// The desk's seven columns by field (Trade, Market, Position, Price, Mark, Value, Curve): whether the grid shows one, and which of them.
const shows=field=>`document.querySelector('#desk-positions [role=columnheader][tabulator-field=${field}]').style.display!=='none'`;
const shownColumns="['c0','c1','c2','c3','c4','c5','c6'].filter(f=>document.querySelector('#desk-positions [role=columnheader][tabulator-field='+f+']').style.display!=='none').join()";
const gridFits="(()=>{const holder=document.querySelector('#desk-positions .tabulator-tableholder');return holder.scrollWidth<=holder.clientWidth+1;})()";
const gridWidths="(()=>{const holder=document.querySelector('#desk-positions .tabulator-tableholder');return [holder.scrollWidth,holder.clientWidth];})()";

/**
 * The mark minus price is a price move: its sign is in its text, and its ink is the panel's own whichever way the position cuts,
 * because the browser does not combine a price move with a direction into a gain or a loss. Opens the position of `reference`.
 */
export async function deltaInkCheck({evaluate,wait,click,set,check,idle},{what,reference}){
  await set('#blotter-filters .table-search',reference);
  await wait(`(()=>{const rows=[...document.querySelectorAll('#desk-positions .tabulator-row:not(.tabulator-group)')].filter(row=>row.getClientRects().length);return ${idle}&&rows.length===1&&rows[0].querySelector('.desk-reference')?.textContent===${JSON.stringify(reference)};})()`);
  await click('#desk-positions .tabulator-row:not(.tabulator-group)');
  await wait(`!${panel}.hidden&&${panelReference}===${JSON.stringify(reference)}`);
  await check(`${what} shows its mark minus price, signed, in the panel's own ink and in neither a gain nor a loss color`,
    `(()=>{const ink=value=>{const probe=document.createElement('i');probe.style.color=value;document.body.append(probe);const color=getComputedStyle(probe).color;probe.remove();return color;},delta=document.querySelector('#position-details .side-panel-delta b');return !!delta&&/^[+−]/.test(delta.textContent)&&getComputedStyle(delta).color===ink('var(--text)')&&getComputedStyle(delta).color!==ink('var(--gain-ink)')&&getComputedStyle(delta).color!==ink('var(--loss-ink)');})()`,
    "[document.querySelector('#position-details-head').innerText,document.querySelector('#position-details .side-panel-delta b')&&getComputedStyle(document.querySelector('#position-details .side-panel-delta b')).color]");
  await click('#details-collapse');
  await set('#blotter-filters .table-search','');
}

export async function sidePanelChecks({command,evaluate,wait,click,set,check,idle,press,settle,rowsRead,persona}){
  const waitUntil=wait;
  wait=async(expression,duration)=>{try{return await waitUntil(expression,duration);}catch(error){const state=await evaluate("({focus:[document.activeElement?.id,document.activeElement?.className],detail:document.querySelector('#position-details')?.hidden,detailConnected:!!document.querySelector('#position-details'),prompt:document.querySelector('#position-details-prompt')?.textContent,editing:document.querySelector('#trade-editing')?.hidden,query:document.querySelector('#blotter-filters .table-search')?.value,renderedReferences:[...document.querySelectorAll('#desk-positions .desk-reference')].map(n=>n.textContent),busy:document.body.getAttribute('aria-busy'),errorHidden:document.querySelector('#error')?.hidden,error:document.querySelector('#error')?.textContent})");throw Error(error.message+' · position state '+JSON.stringify(state));}};

  const held=reference=>`${rowsRead}.find(h=>h.tradeReference===${JSON.stringify(reference)})`;
  const shapeReads="window.__futuresResponses.filter(r=>r.path==='/api/market/input-curve-shapes').length";
  const shapeRequests="window.__curveShapeRequests";
  const editorReads="window.__futuresResponses.filter(r=>r.path==='/api/futures/editor').length";
  // The row's reference is read before it opens: the grid draws only the rows in its pane's view, which the opening details shrink. A row
  // opened leaves focus where it was; the checks then work in the details.
  const open=async(kind,tab='terms')=>{const reference=await evaluate(referenceOf(kind));await click(rowSelector(kind));await wait(`!${panel}.hidden&&${panelReference}===${JSON.stringify(reference)}`);await click('#position-details-tabs-'+tab);await evaluate(`${panel}.focus()`);};
  await settle(1440,900);
  // Capture the baseline while the desk's shape read is still in flight.
  // Its completion must not be mistaken for a new panel request.
  await evaluate("window.__holdShapes=true;document.querySelector('#futures-refresh').click()");
  await wait("typeof window.__releaseShapes==='function'&&"+redrawn(idle));
  const futureReference=await evaluate(referenceOf('fut')),tilesBefore=await evaluate(tiles),shapeRequestsBefore=await evaluate(shapeRequests),initialEditorReads=await evaluate(editorReads);
  await evaluate("window.__releaseShapes()");
  await open('fut','terms');
  await wait("!!document.querySelector('#position-details-body .side-panel-section')");
  await check('opening a position starts on its retained Terms and reads them once',`document.querySelector('#position-details-tabs-terms').getAttribute('aria-selected')==='true'&&${editorReads}===${initialEditorReads}+1`);
  await click('#position-details-tabs-terms');await evaluate(`${panel}.focus()`);
  await check('a row opens its position in the details: the trade reference and facts, no curve chart, and focus inside it',
    `!${panel}.hidden&&${panel}.getAttribute('aria-label')==='Position details'&&${panelReference}===${JSON.stringify(futureReference)}&&!document.querySelector('#position-details-body .chart canvas')&&document.activeElement===${panel}`,
    `[${panel}.hidden,${panelReference},document.activeElement.id]`);
  await check('the position shows in the details below the grid, not inside its row, without moving the summary strip',
    `${detailsGeometry}&&${tiles}===${JSON.stringify(tilesBefore)}`,`({tiles:${tiles},before:${JSON.stringify(tilesBefore)},detail:${panel}.getBoundingClientRect().toJSON(),grid:document.querySelector('#desk-positions .tabulator-tableholder').getBoundingClientRect().toJSON()})`);
  await check('opening a position preserves all seven desktop columns and the grid fits',
    `${shownColumns}==='c0,c1,c2,c3,c4,c5,c6'&&${gridFits}`,`[${shownColumns},${gridWidths}]`);
  await click('#sidebar-toggle');await settle(1440,900);
  await check('collapsing navigation keeps the details below the grid and all desktop columns',`${detailsGeometry}&&${gridFits}&&${shownColumns}==='c0,c1,c2,c3,c4,c5,c6'`);
  await click('#sidebar-toggle');await settle(1700,1000);
  await check('a wider window keeps the details below the grid without taking a side column',`${detailsGeometry}&&${gridFits}`);
  await settle(1440,900);
  const rowHeight=await evaluate("document.querySelector('#desk-positions .open-row').getBoundingClientRect().height");
  await click('#desk-positions [role=columnheader][tabulator-field=c0]');
  await check('sorting keeps the details on the position and its row marked',`${detailsGeometry}&&${panelReference}===${JSON.stringify(futureReference)}&&document.querySelector('#desk-positions .open-row .desk-reference').textContent===${JSON.stringify(futureReference)}`);
  await evaluate(`${panel}.focus()`);
  await check('the row the panel shows is marked in the grid',
    `(()=>{const rows=[...document.querySelectorAll('#desk-positions .open-row')];return rows.length===1&&rows[0].getAttribute('aria-current')==='true'&&rows[0].querySelector('.desk-reference').textContent===${JSON.stringify(futureReference)};})()`);
  await check('the panel states the position\'s backend value and measure, and its mark minus price labeled by what it was done at',
    `(()=>{const h=${held(futureReference)},delta=document.querySelector('#position-details .side-panel-delta'),value=document.querySelector('#position-details .side-panel-value .kpi-value');return document.querySelector('#position-details .side-panel-figure .side-panel-label').textContent==='Execution P&L'&&value.title===h.executionPnl+' '+h.currency&&(h.markMinusPrice===null?!delta:delta.querySelector('#position-details .side-panel-label').textContent==='Mark − executed'&&delta.title===h.markMinusPrice+' '+h.currency+'/'+h.unit&&delta.querySelector('b').textContent.replace(/^[+−]/,'').length>0);})()`,
    `document.querySelector('#position-details-head').innerText`);
  await check('position details reuse their retained facts without drawing or requesting a curve',
    `${shapeRequests}===${shapeRequestsBefore}&&!document.querySelector('#position-details-body .chart')&&document.querySelector('#position-details-body .side-panel-facts').children.length>=3`);

  // Keyboard: Escape collapses the details and gives focus back to the row; Enter on a focused row opens it again, focus staying on the row.
  await press('Escape','Escape',27);
  await wait(`${panel}.hidden&&document.activeElement.classList.contains('tabulator-row')`);
  await check('Escape collapses the details and returns focus to the row they showed',
    `${panel}.hidden&&document.activeElement.classList.contains('tabulator-row')&&document.activeElement.querySelector('.desk-reference').textContent===${JSON.stringify(futureReference)}&&!document.querySelector('#desk-positions .open-row')&&document.querySelector('#desk-positions [role=columnheader][tabulator-field=c6]').style.display!=='none'`,
    `[${panel}.hidden,document.activeElement.className,document.activeElement.textContent.slice(0,40)]`);
  await press('Enter','Enter',13,'\r');
  const onRow=`document.activeElement.classList.contains('tabulator-row')&&document.activeElement.querySelector('.desk-reference').textContent===${JSON.stringify(futureReference)}`;
  // The details open on the Terms tab last chosen, keeping keyboard focus on the row.
  await wait(`!${panel}.hidden&&${onRow}&&!!document.querySelector('#position-details-body .side-panel-facts')`);
  await check('Enter on a focused row opens the position in the details on the tab last chosen, and leaves focus on the row',`!${panel}.hidden&&${panelReference}===${JSON.stringify(futureReference)}&&${onRow}&&document.querySelector('#position-details-tabs-terms').getAttribute('aria-selected')==='true'`);

  // Tabs: a tablist the arrow keys move along; Terms and History share one read of the trade, in the desk's context, made the first time
  // either is shown.
  await click('#position-details-tabs-terms');await wait("!!document.querySelector('#position-details-body .side-panel-section')");
  const reads=await evaluate(editorReads);
  await evaluate("document.querySelector('#position-details-tabs-history').focus()");await press('ArrowRight','ArrowRight',39);
  await wait("!!document.querySelector('#position-details-body .side-panel-section')");
  await check('the tabs are a tablist, the arrow keys move along it and choose what they reach, and the tab panel is named by the selected tab',
    `(()=>{const tabs=[...document.querySelectorAll('#position-details-tabs [role=tab]')];return document.querySelector('#position-details-tabs').getAttribute('role')==='tablist'&&tabs.map(t=>t.textContent).join()==='Terms,Risk,History'&&tabs.filter(t=>t.getAttribute('aria-selected')==='true').length===1&&document.activeElement.id==='position-details-tabs-terms'&&document.activeElement.getAttribute('aria-selected')==='true'&&tabs.filter(t=>t.tabIndex===0).length===1&&document.querySelector('#position-details-body').getAttribute('role')==='tabpanel'&&document.querySelector('#position-details-body').getAttribute('aria-labelledby')==='position-details-tabs-terms';})()`,
    `[document.activeElement.id,document.querySelector('#position-details-body').getAttribute('aria-labelledby')]`);
  await check('Terms reuses the revision read on opening and lists its terms: the booking facts, the position, the dated contract and its commissions',
    `(()=>{const read=window.__futuresResponses.filter(r=>r.path==='/api/futures/editor'),h=${held(futureReference)},terms=Object.fromEntries([...document.querySelectorAll('#position-details-body .side-term')].map(r=>[r.children[0].textContent,r.children[1].textContent]));return read.length===${reads}&&read.at(-1).data.state.tradeReference===${JSON.stringify(futureReference)}&&terms.Lots===h.lots.replace('-','−')&&terms['Execution price']?.endsWith(' '+h.currency+'/'+h.unit)&&!!terms.Product&&terms.Trade.startsWith(${JSON.stringify(futureReference)})&&!!terms['Clearing commission']&&[...document.querySelectorAll('#position-details-body h3')].map(n=>n.textContent).join()==='Trade,Position,Contract,Commissions';})()`,
    `[${editorReads},${reads},document.querySelector('#position-details-view').innerText.slice(0,300)]`);
  await click('#desk-positions .open-row');await wait(idle);
  await check('pressing the row that is already open keeps the panel on its tab and its read: nothing is drawn or read again',
    `document.querySelector('#position-details-tabs-terms').getAttribute('aria-selected')==='true'&&!!document.querySelector('#position-details-body .side-panel-section')&&${editorReads}===${reads}&&${panelReference}===${JSON.stringify(futureReference)}`,
    `[document.querySelector('#position-details-tabs [aria-selected=true]').textContent,${editorReads},${reads}]`);
  // The tab strip's keys below start from Terms, whichever tab the press left the panel on.
  await click('#position-details-tabs-terms');await evaluate("document.querySelector('#position-details-tabs-terms').focus()");
  await check('a future has no Side schedules, so no tab for them, and no curve stands in',"!document.querySelector('#position-details-tabs-schedules')&&!document.querySelector('#position-details-view .chart')");
  await press('ArrowRight','ArrowRight',39);
  await check('Risk says its results come from the risk run on the desk, without claiming one, and points to the Risk report',`document.activeElement.id==='position-details-tabs-risk'&&document.querySelector('#position-details-view').textContent==="This position's risk comes from the risk run on the desk, and there is none yet. Run one from the Risk report."`);
  await press('ArrowRight','ArrowRight',39);
  await wait("!!document.querySelector('#position-details-view .side-panel-section')");
  await check('History lists the trade\'s revisions one by one, each with its facts, from the same read, and in the width of the panel',
    `(()=>{const read=window.__futuresResponses.filter(r=>r.path==='/api/futures/editor').at(-1).data,view=document.querySelector('#position-details-view'),sections=[...view.querySelectorAll('#position-details .side-panel-section')];return document.activeElement.id==='position-details-tabs-history'&&sections.length===read.history.length&&sections.every((section,i)=>section.querySelector('h3').textContent===\`Revision \${read.history[i].revision} · \${read.history[i].kind==='booked'?'Booked':'Amended'}\`&&[...section.querySelectorAll('dt')].map(n=>n.textContent).join()==='Effective,Recorded,Book,Instrument,Lots,Execution price,Trader ID,Memo,Trade date · when booked,Legal entity,Counterparty,Reason')&&!view.querySelector('table')&&view.scrollWidth<=view.clientWidth&&${editorReads}===${reads};})()`,
    `[${editorReads},${reads},document.querySelector('#position-details-view').innerText.slice(0,300)]`);
  await press('ArrowRight','ArrowRight',39);
  await check('the arrow keys wrap from the last tab to the first, which shows Terms again',`document.activeElement.id==='position-details-tabs-terms'&&!!document.querySelector('#position-details-body .side-panel-section')`);
  await press('End','End',35);await press('Home','Home',36);
  await check('End and Home go to the last and the first tab',`document.activeElement.id==='position-details-tabs-terms'&&document.querySelector('#position-details-tabs-terms').getAttribute('aria-selected')==='true'`);

  // Amend puts the form of the position the panel shows in its Terms tab, in place of the read view, and the panel stays on its position.
  await click('#side-panel-amend');
  await wait("!document.querySelector('#trade-editing').hidden&&document.querySelector('#position-details-form')?.contains(document.activeElement)");
  const formShown=`(()=>{const form=document.querySelector('#position-details-form');return !form.hidden&&form.contains(document.querySelector('#trade-editing'))&&document.querySelector('#position-details-view').hidden;})()`;
  await check('Amend puts the position\'s form in the Terms tab in place of its read view, names the trade, and moves focus into it',
    `${formShown}&&document.querySelector('#position-details-tabs-terms').getAttribute('aria-selected')==='true'&&document.querySelector('#trade-editor-reference').textContent.includes(${JSON.stringify(futureReference)})&&document.querySelector('#position-details-form').contains(document.activeElement)&&!${panel}.hidden&&${panelReference}===${JSON.stringify(futureReference)}&&document.querySelector('#side-panel-amend').textContent==='Close editor'`,
    `[${panel}.hidden,document.activeElement.id,document.querySelector('#side-panel-amend').textContent]`);
  await check('the amendment stays in the details, which scroll within their pane',
    `${detailsGeometry}&&(()=>{const pane=document.querySelector('#blotter-pane-details').parentElement;return pane.scrollHeight>=pane.clientHeight&&pane.getBoundingClientRect().bottom<=innerHeight+1;})()`,
    `({geometry:${detailsGeometry},details:${panel}.getBoundingClientRect().toJSON(),grid:document.querySelector('#desk-positions .tabulator-tableholder').getBoundingClientRect().toJSON(),cells:[...(document.querySelector('#desk-positions .open-row')?.querySelectorAll(':scope>.tabulator-cell')??[])].filter(c=>c.getClientRects().length).length,pane:document.querySelector('#blotter-pane-details').parentElement.getBoundingClientRect().toJSON(),innerHeight})`);
  await check('the form fits the panel: its fields take the one column and nothing scrolls sideways, and no dialog is open anywhere',
    `(()=>{const form=document.querySelector('#position-details-form'),box=${panel}.getBoundingClientRect();return form.scrollWidth<=form.clientWidth&&[...form.querySelectorAll('input:not([type=hidden]),select,textarea')].filter(n=>n.getClientRects().length).every(n=>n.getBoundingClientRect().right<=box.right+1)&&!document.querySelector('dialog[open]');})()`);
  // Another tab keeps the form out of sight, and what it holds.
  await evaluate("document.querySelector('#trade-lots').value='11'");
  await click('#position-details-tabs-risk');
  await check('another tab shows its own view, and keeps the form and what it holds out of sight',
    `document.querySelector('#position-details-form').hidden&&!document.querySelector('#position-details-view').hidden&&document.querySelector('#position-details-view').textContent.includes('risk run on the desk')&&document.querySelector('#position-details-form')?.contains(document.querySelector('#trade-editing'))&&document.querySelector('#trade-lots').value==='11'&&document.querySelector('#side-panel-amend').textContent==='Close editor'`);
  await click('#position-details-tabs-terms');
  await check('and Terms shows the form again as it was left',`${formShown}&&document.querySelector('#trade-lots').value==='11'`);
  await click('#side-panel-amend');
  await check('Close editor gives the Terms tab its read view again, and the head its Amend, on the same position',
    `document.querySelector('#position-details-form').hidden&&!document.querySelector('#position-details-view').hidden&&!!document.querySelector('#position-details-view .side-panel-section')&&document.querySelector('#trade-editing').hidden&&!document.querySelector('#position-details-form')?.contains(document.querySelector('#trade-editing'))&&document.querySelector('#side-panel-amend').textContent==='Amend'&&!${panel}.hidden&&${panelReference}===${JSON.stringify(futureReference)}`);
  await click('#position-details-tabs-terms');

  // The panel follows the desk drawing its read again, and a new read closes it.
  await set('#blotter-row-group','market');
  await wait(redrawn(idle));
  await check('regrouping the positions keeps the panel on its position, and marks its row in the new grid',
    `!${panel}.hidden&&${panelReference}===${JSON.stringify(futureReference)}&&document.querySelectorAll('#desk-positions .open-row').length===1&&document.querySelector('#desk-positions .open-row .desk-reference').textContent===${JSON.stringify(futureReference)}&&document.querySelector('#blotter-row-group').value==='market'`);
  await set('#blotter-row-group','book');
  await wait(redrawn(idle));

  // Open curve: Curves & prices on the position's curve, with its contract open in the panel.
  const market=await evaluate("document.querySelector('#side-panel-title').textContent");
  await click('#side-panel-open-curve');
  await wait("document.querySelector('#nav-market').classList.contains('active')&&!document.querySelector('#contract-panel').hidden&&!!document.querySelector('#history-values tbody tr')");
  await check('Open curve opens Curves & prices on the position\'s curve with its contract\'s price history in the panel',
    `document.querySelector('#nav-market').classList.contains('active')&&document.querySelector('#curve-title').textContent===${JSON.stringify(market)}&&!document.querySelector('#contract-panel').hidden&&document.querySelector('#contract-panel-head .side-panel-reference').textContent.startsWith(${JSON.stringify(market)})&&document.querySelector('#error').hidden`,
    `[document.querySelector('#curve-title').textContent,document.querySelector('#contract-panel-head').textContent,document.querySelector('#error').textContent,document.querySelector('#notice').textContent]`);
  await click('#nav-futures');
  await wait("!!document.querySelector('#desk-positions .tabulator-row:not(.tabulator-group)')");
  await check('coming back to the unchanged Blotter restores its selected position details',`!${panel}.hidden&&${panelReference}===${JSON.stringify(futureReference)}&&!document.querySelector('#futures-page').hidden&&document.querySelector('#position-details-tabs-terms').getAttribute('aria-selected')==='true'`);

  // A new read shows the position the details showed again, from the new read, on the tab they were on.
  await open('fut');
  const refreshed=await evaluate(panelReference);
  await click('#futures-refresh');
  await wait(redrawn(idle));
  await wait(`!${panel}.hidden&&${panelReference}===${JSON.stringify(refreshed)}`);
  await check('a new read shows the position in the details again, on its tab',`!${panel}.hidden&&${panelReference}===${JSON.stringify(refreshed)}&&document.querySelector('#position-details-tabs-terms').getAttribute('aria-selected')==='true'&&document.querySelector('#error').hidden`);
  await evaluate(`${panel}.focus()`);await press('Escape','Escape',27);await wait(`${panel}.hidden`);

  // A position's terms remain usable while the grid's optional curve shapes are pending.
  await evaluate('window.__holdShapes=true');await click('#futures-refresh');
  await wait("typeof window.__releaseShapes==='function'&&!!document.querySelector('#desk-positions .tabulator-row:not(.tabulator-group) .desk-pill')");
  await open('fut');
  await wait("!!document.querySelector('#position-details-view .side-panel-section')");
  await check('position terms do not wait for optional grid curve shapes',
    "!document.querySelector('#position-details-body .chart')&&!document.querySelector('#position-details-view').textContent.includes('Loading curve')&&!document.querySelector('#side-panel-open-curve').disabled");
  const shapeReadsHeld=await evaluate(shapeReads);
  await evaluate("document.querySelector('#side-panel-amend').focus()");
  await evaluate('window.__releaseShapes()');
  await wait(`${shapeReads}===${shapeReadsHeld}+1`);
  // The chart can arrive before the virtual grid finishes reattaching the row
  // and restoring its focused control. Both are asynchronous completion criteria.
  await wait("document.activeElement.id==='side-panel-amend'");
  await check('the panel drawn again, as its curve arrives, keeps keyboard focus on the control it was on',`document.activeElement.id==='side-panel-amend'`,'[document.activeElement.id,document.activeElement.tagName]');
  // The held read is the desk's own, and completes when it is released: the panel adds none to it.
  await check('the grid shape arriving adds no chart or extra request to position details',`${shapeReads}===${shapeReadsHeld}+1&&!document.querySelector('#position-details-view .chart')`);
  await evaluate(`${panel}.focus()`);await press('Escape','Escape',27);
  await wait(`${panel}.hidden`);

  // The details keep the surrounding page at narrower widths and beside the assistant.
  await settle(1100,900);
  const widthClosed=await evaluate('document.documentElement.scrollWidth');
  await open('fut');
  await check('a narrower window keeps the position in the details without widening the page',`${detailsGeometry}&&getComputedStyle(${panel}).position!=='fixed'&&document.documentElement.scrollWidth===${widthClosed}`);
  await evaluate("document.body.classList.add('assistant-open')");await settle(1440,900);
  await check('opening the assistant leaves the position in the details below the grid',`${detailsGeometry}&&document.querySelectorAll('[inert]').length===0`);
  await evaluate("document.body.classList.remove('assistant-open')");await settle(1440,900);
  await check('resizing the grid keeps keyboard focus in the same details',`document.activeElement===${panel}`,"[document.activeElement.id,document.activeElement.tagName]");
  await press('Escape','Escape',27);await wait(`${panel}.hidden`);
  await check('no row ever took the details\' height',`[...document.querySelectorAll('#desk-positions .tabulator-row:not(.tabulator-group)')].every(r=>Math.abs(r.getBoundingClientRect().height-${rowHeight})<=1)`);

  // Unsaved edits: the keystrokes a person makes in the form of an amendment are edits the panel holds, and leaving them asks inside it.
  await settle(1440,900);
  const prompt="(document.querySelector('#position-details-prompt')??document.querySelector('#position-details-prompt'))",futures=`document.querySelectorAll(${JSON.stringify(rowSelector('fut'))})`;
  if(await evaluate(`${futures}.length`)<2)throw Error('The unsaved-edit checks need two futures positions.');
  const [refA,refB]=[await evaluate(`${futures}[0].querySelector('.desk-reference').textContent`),await evaluate(`${futures}[1].querySelector('.desk-reference').textContent`)];
  const typeInto=async(selector,text)=>{await evaluate(`(()=>{const n=document.querySelector(${JSON.stringify(selector)});n.focus();n.select();})()`);await command('Input.insertText',{text});};
  // A virtual row's ordinal can change as another detail expands; follow its trade identity.
  const rowOf=reference=>`[...${futures}].find(row=>row.querySelector('.desk-reference').textContent===${JSON.stringify(reference)})`;
  // Opens the named futures position and then its form, unless they are open already.
  const amend=async reference=>{
    // Another read may start with this virtual row off screen. Locate it through
    // the ordinary row search, then restore the prior filter after opening it.
    const query=await evaluate("document.querySelector('#blotter-filters .table-search').value"),locate=!await evaluate(`!!${rowOf(reference)}`);
    if(locate){await set('#blotter-filters .table-search',reference);await wait(`!!${rowOf(reference)}`);}
    await evaluate(`${rowOf(reference)}.click()`);await wait(`${panelReference}===${JSON.stringify(reference)}`);
    if(locate)await set('#blotter-filters .table-search',query);
    if(await evaluate("document.querySelector('#trade-editing').hidden")){
      await click('#side-panel-amend');
      await wait("!document.querySelector('#trade-editing').hidden&&document.querySelector('#position-details-form')?.contains(document.activeElement)");
    }
  };
  // Answers the question that is asked; the check before it says whether one was.
  const answer=async index=>{await evaluate(`${prompt}.querySelectorAll('button')[${index}]?.click()`);await wait(`${prompt}.hidden`);await evaluate('new Promise(resolve=>requestAnimationFrame(resolve))');};
  // A route that asks shows its question at once; one that does not is told by the check that follows, and not by a timeout.
  const asks=()=>evaluate(`new Promise(resolve=>{const start=Date.now(),poll=()=>{if(!${prompt}.hidden||Date.now()-start>1500)resolve();else setTimeout(poll,25);};poll();})`);
  await amend(refA);
  await evaluate(`${rowOf(refB)}.click()`);await wait(`${panelReference}===${JSON.stringify(refB)}`);
  await check('a form with no edits is left at once: another row opens its position, nothing is asked, and the first position\'s form is gone',
    `${prompt}.hidden&&document.querySelector('#trade-editing').hidden&&!document.querySelector('#position-details-form')?.contains(document.querySelector('#trade-editing'))&&document.querySelector('#side-panel-amend').textContent==='Amend'&&document.querySelectorAll('#desk-positions .open-row').length===1`);
  await check('switching positions shows the other in the same details and moves the mark to its row, neither row taking the details\' height',
    `(()=>{const rows=[...document.querySelectorAll('#desk-positions .tabulator-row:not(.tabulator-group)')],prior=rows.find(r=>r.querySelector('.desk-reference').textContent===${JSON.stringify(refA)}),next=rows.find(r=>r.querySelector('.desk-reference').textContent===${JSON.stringify(refB)});return document.querySelectorAll('#position-details').length===1&&${detailsGeometry}&&next.classList.contains('open-row')&&!prior.classList.contains('open-row')&&Math.abs(prior.getBoundingClientRect().height-next.getBoundingClientRect().height)<=1;})()`);
  await amend(refA);await typeInto('#trade-lots','9');
  await evaluate(`${rowOf(refB)}.click()`);await wait(`!${prompt}.hidden`);
  await check('switching to another position with unsaved edits asks inside the panel first, focused on the answer that keeps them',
    `(()=>{const buttons=[...${prompt}.querySelectorAll('button')];return ${prompt}.getAttribute('role')==='alertdialog'&&${prompt}.textContent.includes('unsaved changes')&&buttons.map(b=>b.textContent).join()==='Keep editing,Discard changes'&&document.activeElement===buttons[0]&&${panelReference}===${JSON.stringify(refA)}&&document.querySelector('#trade-lots').value==='9';})()`,
    `[${prompt}.textContent,document.activeElement.textContent,${panelReference},document.querySelector('#trade-lots').value]`);
  await press('Escape','Escape',27);
  await check('Escape keeps the edits: the panel stays on its position and its form, the question closes, and the panel is still open',
    `${prompt}.hidden&&${prompt}.children.length===0&&!${panel}.hidden&&${panelReference}===${JSON.stringify(refA)}&&!document.querySelector('#trade-editing').hidden&&document.querySelector('#trade-lots').value==='9'&&document.activeElement===${panel}`);
  await evaluate(`${rowOf(refB)}.click()`);await wait(`!${prompt}.hidden`);
  await answer(1);await wait(`${panelReference}===${JSON.stringify(refB)}`);
  await check('Discard changes switches, closes the question and puts focus in the panel, with the edits and the form gone',
    `${prompt}.hidden&&document.activeElement===${panel}&&document.querySelector('#trade-editing').hidden&&document.querySelector('#side-panel-amend').textContent==='Amend'&&document.querySelectorAll('#desk-positions .open-row').length===1&&document.querySelector('#desk-positions .open-row .desk-reference').textContent===${JSON.stringify(refB)}`);
  await amend(refB);
  await check('the other position\'s form opens as that position is, without the edits the first one held',`document.querySelector('#trade-lots').value!=='9'&&document.querySelector('#trade-editor-reference').textContent.includes(${JSON.stringify(refB)})`);
  await typeInto('#trade-lots','8');
  await click('#details-collapse');await wait(`!${prompt}.hidden`);
  await check('closing the panel with unsaved edits asks first too',`${prompt}.querySelectorAll('button').length===2&&!${panel}.hidden&&!document.querySelector('#trade-editing').hidden&&document.querySelector('#trade-lots').value==='8'`);
  await answer(0);
  await check('and keeping them closes the question and leaves the panel open on its form, with the edits',`!${panel}.hidden&&!document.querySelector('#trade-editing').hidden&&document.querySelector('#trade-lots').value==='8'`);
  await click('#side-panel-amend');await wait(`!${prompt}.hidden`);
  await check('so does Close editor, which is how a person gives an amendment up',`${prompt}.querySelectorAll('button').length===2&&!document.querySelector('#trade-editing').hidden&&document.querySelector('#trade-lots').value==='8'`);
  await answer(1);
  // Closing the confirmation resolves the choice; closing the editor and its
  // final control refresh are a separate asynchronous operation.
  const editorClosed=`document.querySelector('#trade-editing').hidden&&!${panel}.hidden&&${panelReference}===${JSON.stringify(refB)}&&document.querySelector('#side-panel-amend').textContent==='Amend'`;
  await wait(editorClosed);
  await check('and discarding closes the form and keeps the panel on its position',editorClosed,
    `({editingHidden:document.querySelector('#trade-editing').hidden,panelHidden:${panel}.hidden,reference:${panelReference},expected:${JSON.stringify(refB)},amend:document.querySelector('#side-panel-amend').textContent,promptHidden:${prompt}.hidden,busy:document.body.getAttribute('aria-busy'),error:document.querySelector('#error').textContent})`);
  await amend(refB);await typeInto('#trade-lots','7');
  await click('#futures-new');await wait(`!${prompt}.hidden`);
  await check('New trade over a form with unsaved edits asks first, before the page is busy, and keeping them leaves the form and the panel as they are',
    `(()=>{const buttons=[...${prompt}.querySelectorAll('button')];return buttons.length===2&&buttons.every(b=>!b.disabled)&&!document.querySelector('#trade-editing').hidden&&document.querySelector('#trade-lots').value==='7'&&${panel}.getAttribute('aria-label')==='Position details'&&document.querySelector('#swap-editing').hidden;})()`);
  await answer(0);
  await click('#details-collapse');await wait(`!${prompt}.hidden`);await answer(1);
  await wait(`${panel}.hidden&&document.activeElement.classList.contains('tabulator-row')`);
  await check('discarding what a closing panel held closes it, with its form, and gives focus back to the row it was opened from',
    `${panel}.hidden&&document.querySelector('#trade-editing').hidden&&document.activeElement.classList.contains('tabulator-row')&&document.activeElement.querySelector('.desk-reference').textContent===${JSON.stringify(refB)}`);
  await amend(refB);await typeInto('#trade-lots','6');
  await click('#futures-refresh');await wait(`!${prompt}.hidden`);
  await check('a new read, which closes the panel, asks first about the edits it would give up',
    `${prompt}.querySelectorAll('button').length===2&&!${panel}.hidden&&!document.querySelector('#trade-editing').hidden&&document.querySelector('#trade-lots').value==='6'`);
  const readsBefore=await evaluate("window.__futuresResponses.filter(r=>r.path==='/api/trading/workspace').length");
  await answer(0);await wait(idle);
  await check('keeping them means no read was made, and the panel and the form are as they were',`!${panel}.hidden&&document.querySelector('#trade-lots').value==='6'&&window.__futuresResponses.filter(r=>r.path==='/api/trading/workspace').length===${readsBefore}`);
  await click('#futures-refresh');await wait(`!${prompt}.hidden`);await answer(1);
  await wait(`${redrawn(idle)}&&!${panel}.hidden&&${panelReference}===${JSON.stringify(refB)}`);
  await check('and discarding them lets the read happen: the form is gone, the desk is drawn again and the details show the position again from it',`!${panel}.hidden&&${panelReference}===${JSON.stringify(refB)}&&document.querySelector('#trade-editing').hidden&&document.querySelector('#error').hidden&&window.__futuresResponses.filter(r=>r.path==='/api/trading/workspace').length>${readsBefore}`);

  // Every route that would give the form up asks first, as a switch of position does: the sidebar, a new As of date, Open curve, the
  // sidebar's own Blotter and the header's time controls. A form with no edits is left by each of them without a question.
  const title="document.querySelector('#page-title').textContent",editing="!document.querySelector('#trade-editing').hidden",newForm="!document.querySelector('#futures-new-trade').hidden";
  // The browser's own question, as the page answers the event it sends before the page is left.
  const unloadAsks="(()=>{const event=new Event('beforeunload',{cancelable:true});window.dispatchEvent(event);return event.defaultPrevented;})()";
  const back=async()=>{await click('#nav-futures');await wait(`${title}==='Blotter'&&${redrawn(idle)}`);};
  const workspaceReads="window.__futuresResponses.filter(r=>r.path==='/api/trading/workspace').length";
  await amend(refB);
  await click('#nav-market');
  await check('the sidebar leaves a form with no edits without a question',`${prompt}.hidden&&${title}==='Curves & prices'`,`[${prompt}.hidden,${title}]`);
  await back();
  await amend(refB);await typeInto('#trade-lots','5');
  await click('#nav-market');await asks();
  await check('the sidebar asks before it leaves a form with edits, and nothing moves while it does',
    `${prompt}.querySelectorAll('button').length===2&&${title}==='Blotter'&&!${panel}.hidden&&${editing}&&document.querySelector('#trade-lots').value==='5'`,`[${prompt}.textContent,${title}]`);
  await answer(0);
  await check('keeping the edits leaves the page and the form as they were',`${title}==='Blotter'&&${editing}&&document.querySelector('#trade-lots').value==='5'&&!${panel}.hidden`);
  await click('#nav-market');await asks();await answer(1);await wait(`${title}==='Curves & prices'&&${idle}`);
  await check('discarding them goes to the page chosen',`${title}==='Curves & prices'`);
  await back();
  await check('the Blotter returns without the discarded amendment form',`document.querySelector('#trade-editing').hidden&&!${unloadAsks}`);
  // The sidebar's own Blotter releases the amendment while unchanged read-only details remain selected.
  await amend(refB);
  await click('#nav-futures');await wait(`document.querySelector('#trade-editing').hidden&&${redrawn(idle)}`);
  await check('the sidebar\'s Blotter closes the unedited amendment and retains its read-only position',`!${panel}.hidden&&${panelReference}===${JSON.stringify(refB)}&&document.querySelector('#trade-editing').hidden&&${prompt}.hidden&&${title}==='Blotter'&&!${unloadAsks}`);
  await amend(refB);await typeInto('#trade-lots','5');
  const readsBeforeBlotter=await evaluate(workspaceReads);
  await click('#nav-futures');await asks();
  await check('and asks first when it does, before it reads anything',`${prompt}.querySelectorAll('button').length===2&&${editing}&&${workspaceReads}===${readsBeforeBlotter}&&${title}==='Blotter'`,`[${workspaceReads},${readsBeforeBlotter}]`);
  await answer(0);
  await check('and keeping them reads nothing: the panel, its form and the edits stay',`${editing}&&document.querySelector('#trade-lots').value==='5'&&${workspaceReads}===${readsBeforeBlotter}`);
  await click('#nav-futures');await asks();await answer(1);await wait(`document.querySelector('#trade-editing').hidden&&${redrawn(idle)}`);
  await check('discarding them restores read-only details and reuses unchanged Blotter values',`!${panel}.hidden&&${panelReference}===${JSON.stringify(refB)}&&document.querySelector('#trade-editing').hidden&&!${unloadAsks}&&${workspaceReads}===${readsBeforeBlotter}`);
  // A new As of date.
  const closes=await evaluate("[...document.querySelector('#snapshot').options].map(o=>o.value).filter(Boolean)"),closeNow=await evaluate("document.querySelector('#snapshot').value"),closeOther=closes.find(close=>close!==closeNow);
  if(!closeOther)throw Error('The As of checks need a second close.');
  await amend(refB);
  await set('#snapshot',closeOther);await wait(`${redrawn(idle)}&&${panel}.hidden`);
  await check('another As of date is taken without a question when the form holds no edits',`${prompt}.hidden&&document.querySelector('#snapshot').value===${JSON.stringify(closeOther)}`);
  await set('#snapshot',closeNow);await wait(redrawn(idle));
  await amend(refB);await typeInto('#trade-lots','5');
  await set('#snapshot',closeOther);await asks();
  await check('a new As of date asks before it discards a form with edits',`${prompt}.querySelectorAll('button').length===2&&${editing}&&document.querySelector('#trade-lots').value==='5'`,`[${prompt}.textContent]`);
  const readsBeforeClose=await evaluate(workspaceReads);
  await answer(0);
  await check('keeping them puts the As of date back as it was, and reads nothing',`document.querySelector('#snapshot').value===${JSON.stringify(closeNow)}&&${editing}&&document.querySelector('#trade-lots').value==='5'&&${workspaceReads}===${readsBeforeClose}`,`[document.querySelector('#snapshot').value,${workspaceReads},${readsBeforeClose}]`);
  await set('#snapshot',closeOther);await asks();await answer(1);await wait(`${panel}.hidden&&${redrawn(idle)}`);
  await check('and discarding them takes the new date: the Blotter is read at it, and the panel is closed with its form',`document.querySelector('#snapshot').value===${JSON.stringify(closeOther)}&&document.querySelector('#trade-editing').hidden&&${workspaceReads}>${readsBeforeClose}`);
  await set('#snapshot',closeNow);await wait(redrawn(idle));
  // Open sample prices selects its close without anyone choosing it from the As of control. Keeping an amendment puts the control back on the
  // close the Blotter shows, which that one is, and not on the close that was chosen before it.
  await click('#nav-market');await click('#example');
  const sampleClose=await evaluate("document.querySelector('#snapshot').value");
  const [chosenBefore,chosenAfter]=closes.filter(close=>close!==sampleClose);
  if(!chosenAfter)throw Error('The sample prices check needs three closes.');
  await set('#snapshot',chosenBefore);await wait(idle);await click('#example');
  await check('Open sample prices selects the sample close, whichever close was chosen before it',`document.querySelector('#snapshot').value===${JSON.stringify(sampleClose)}`);
  await back();
  await amend(refB);await typeInto('#trade-lots','5');
  await set('#snapshot',chosenAfter);await asks();
  await check('another As of date, over the sample close, asks before it discards a form with edits',`${prompt}.querySelectorAll('button').length===2&&${editing}&&document.querySelector('#trade-lots').value==='5'`,`[${prompt}.textContent]`);
  await answer(0);
  await check('and keeping them puts the control back on the close the Blotter shows, the sample\'s, and not on the one chosen before it',`document.querySelector('#snapshot').value===${JSON.stringify(sampleClose)}&&${editing}&&document.querySelector('#trade-lots').value==='5'`,`[document.querySelector('#snapshot').value,${JSON.stringify(sampleClose)},${JSON.stringify(chosenBefore)}]`);
  await click('#side-panel-amend');await asks();await answer(1);
  await set('#snapshot',closeNow);await wait(redrawn(idle));
  // Open curve.
  await amend(refA);
  await click('#side-panel-open-curve');
  await check('Open curve leaves a form with no edits without a question',`${prompt}.hidden&&${title}==='Curves & prices'`,`[${prompt}.hidden,${title}]`);
  await back();
  await amend(refA);await typeInto('#trade-lots','5');
  await click('#side-panel-open-curve');await asks();
  await check('Open curve asks before it leaves a form with edits, and keeping them leaves everything as it was',`${prompt}.querySelectorAll('button').length===2&&${title}==='Blotter'&&${editing}&&document.querySelector('#trade-lots').value==='5'`);
  await answer(0);
  await click('#side-panel-open-curve');await asks();await answer(1);await wait(`${title}==='Curves & prices'&&${idle}`);
  await check('and discarding them opens the curve',`${title}==='Curves & prices'`);
  await back();
  // Revealing the knowledge controls does not change context; editing them still uses the amendment guard.
  const openTimeControls=async()=>{if(!await evaluate("document.querySelector('#as-of-context').open"))await click('#as-of-context>summary');};
  await openTimeControls();
  await amend(refB);
  await evaluate("document.querySelector('#date-context-view').focus()");
  await check('inline time controls can receive focus without changing or discarding the form',`${prompt}.hidden&&${editing}&&document.activeElement===document.querySelector('#date-context-view')`);
  await typeInto('#trade-lots','5');
  await evaluate("document.querySelector('#date-context-view').focus()");
  await check('focusing inline time controls retains an edited amendment without a question',`${prompt}.hidden&&${editing}&&document.querySelector('#trade-lots').value==='5'`);
  await click('#side-panel-amend');await asks();await answer(1);
  const contextInputs="[document.querySelector('#date-context-on').value,document.querySelector('#date-context-view').value]",contextNote="document.querySelector('#environment-context-note').textContent";
  const inputsBefore=await evaluate(contextInputs),noteBefore=await evaluate(contextNote),otherKnowledge='2020-12-16T12:00:01';
  const positionsShown="document.querySelectorAll('#desk-positions .tabulator-row').length";
  const restoreBlotter=async()=>{await click('#current-view-context');await set('#snapshot',closeNow);await wait(redrawn(idle));await openTimeControls();};
  await amend(refB);await typeInto('#trade-lots','5');
  await set('#date-context-view',otherKnowledge);await asks();
  await check('a cutoff edit asks before clearing the Blotter or its amendment',`${prompt}.querySelectorAll('button').length===2&&${editing}&&document.querySelector('#trade-lots').value==='5'&&${contextNote}===${JSON.stringify(noteBefore)}&&${positionsShown}>0`);
  await answer(0);
  await check('keeping edits restores the exact inline coordinates and retains the amendment',`JSON.stringify(${contextInputs})===${JSON.stringify(JSON.stringify(inputsBefore))}&&${contextNote}===${JSON.stringify(noteBefore)}&&${editing}&&document.querySelector('#trade-lots').value==='5'&&${positionsShown}>0`);
  await set('#date-context-view',otherKnowledge);await asks();await answer(1);await wait(idle);
  await check('agreeing to a cutoff edit clears the old context and gives the form up',`document.querySelector('#date-context-view').value===${JSON.stringify(otherKnowledge)}&&${contextNote}.includes('Context changed')&&document.querySelector('#trade-editing').hidden&&${positionsShown}===0`);
  await restoreBlotter();
  // The explicit current-knowledge action asks before reading or discarding an amendment.
  const knowledgeReads="window.__futuresResponses.filter(r=>r.path==='/api/date-schedules/context').length";
  await amend(refB);await typeInto('#trade-lots','5');
  await evaluate("document.querySelector('#date-context-view').value='2020-12-16T12:00:01'");
  const knowledgeBefore=await evaluate(knowledgeReads);
  await click('#date-context-latest');await asks();
  await check('Use current knowledge asks before it reads or changes the context',`${prompt}.querySelectorAll('button').length===2&&${editing}&&${knowledgeReads}===${knowledgeBefore}`);
  await answer(0);
  await check('keeping edits retains the form and does not read knowledge',`${editing}&&document.querySelector('#trade-lots').value==='5'&&document.querySelector('#date-context-view').value==='2020-12-16T12:00:01'&&${knowledgeReads}===${knowledgeBefore}&&${contextNote}===${JSON.stringify(noteBefore)}`);
  await click('#date-context-latest');await asks();await answer(1);await wait(idle);
  await check('agreeing reads current knowledge and gives the form up',`${knowledgeReads}>${knowledgeBefore}&&document.querySelector('#trade-editing').hidden`);
  await restoreBlotter();
  const currentReads="window.__futuresResponses.filter(r=>r.path==='/api/market/current').length";
  await amend(refB);await typeInto('#trade-lots','5');
  const currentBefore=await evaluate(currentReads);
  await click('#current-view-context');await asks();
  await check('Working data asks before reading the current workspace again',`${prompt}.querySelectorAll('button').length===2&&${editing}&&${currentReads}===${currentBefore}`);
  await answer(0);
  await check('keeping edits retains the form without reading current inputs',`${editing}&&document.querySelector('#trade-lots').value==='5'&&${currentReads}===${currentBefore}`);
  await click('#current-view-context');await asks();await answer(1);await wait(idle);
  await check('agreeing reads working data at its newest close and gives the form up',`${currentReads}>${currentBefore}&&document.querySelector('#trade-editing').hidden&&document.querySelector('#snapshot').value!==''&&document.querySelector('#market-date-badge').textContent==='Latest close'`);
  await set('#snapshot',closeNow);await wait(redrawn(idle));
  await openTimeControls();await amend(refB);await typeInto('#trade-lots','5');await typeInto('#trade-reason','Synthetic busy check');
  await evaluate("document.querySelector('#trade-amend-form').requestSubmit();window.contextDisabledWhileBusy=document.querySelector('#date-context-view').disabled");await wait(idle);
  await check('inline cutoff controls are disabled while a request is busy',`window.contextDisabledWhileBusy&&${prompt}.hidden&&${editing}&&document.querySelector('#trade-lots').value==='5'`);
  const [knownWhileBusy,noteWhileBusy]=await evaluate(`[document.querySelector('#date-context-view').value,${contextNote}]`);
  await evaluate("document.querySelector('#trade-amend-form').requestSubmit();const known=document.querySelector('#date-context-view');known.value='2020-12-16T12:00:01';known.dispatchEvent(new Event('input',{bubbles:true}));known.dispatchEvent(new Event('change',{bubbles:true}))");await wait(idle);
  await check('a cutoff edit dispatched while busy is restored without discarding the amendment',`${prompt}.hidden&&document.querySelector('#date-context-view').value===${JSON.stringify(knownWhileBusy)}&&${contextNote}===${JSON.stringify(noteWhileBusy)}&&${editing}&&document.querySelector('#trade-lots').value==='5'`);
  await click('#side-panel-amend');await asks();await answer(1);
  await amend(refB);
  await openTimeControls();
  await set('#date-context-view',otherKnowledge);await wait(idle);
  await check('a change in the open time controls is made without a question when the form holds no edits',`${prompt}.hidden&&${contextNote}.includes('Context changed')&&document.querySelector('#trade-editing').hidden`,`[${prompt}.textContent,${contextNote}]`);
  await restoreBlotter();await click('#as-of-context>summary');
  // PPA entry shares the product panel and its unsaved-edit guard.
  await amend(refB);
  await startNewTrade({click,wait});await click('#new-trade-ppa');
  await check('New trade for a PPA leaves a form with no edits without a question',`${prompt}.hidden&&${title}==='New PPA'&&document.querySelector('#side-panel-title').textContent==='New PPA'&&document.querySelector('#position-details-form').contains(document.querySelector('#ppa-page'))`,`[${prompt}.textContent,${title}]`);
  await closeNewTrade({click,evaluate,wait});await back();
  await newTrade({click,wait},'futures');await typeInto('#futures-lots','5');
  await click('#new-trade-ppa');await asks();
  await check('Switching to PPA asks first, and keeping edits preserves the current trade',`${prompt}.querySelectorAll('button').length===2&&${title}==='New future'&&${newForm}&&document.querySelector('#futures-lots').value==='5'`,`[${prompt}.textContent,${title}]`);
  await answer(0);
  await click('#new-trade-ppa');await asks();await answer(1);await wait(idle);
  await check('and agreeing opens the PPA form in the common workspace',`${title}==='New PPA'&&document.querySelector('#side-panel-title').textContent==='New PPA'&&document.querySelector('#position-details-form').contains(document.querySelector('#ppa-page'))`,title);
  await closeNewTrade({click,evaluate,wait});await back();
  await check('the Blotter comes back without the form: it starts fresh',`${side}.hidden&&document.querySelector('#futures-new-trade').hidden&&document.querySelector('#trade-editing').hidden`);

  // The form of a new trade is the panel's too: what is typed in it is an edit like an amendment's, and a switch of product, leaving its
  // page and every other way out of the form ask first. A form with no edits is left at once, and a new trade starts empty each time.
  await newTrade({click,wait},'futures');
  await click('#new-trade-swaps');
  await check('a new trade with no edits is switched to the other product without a question, and the first product\'s form is gone',`${prompt}.hidden&&document.querySelector('#side-panel-title').textContent==='New swap'&&!document.querySelector('#swap-editing').hidden&&document.querySelector('#futures-new-trade').hidden&&!document.querySelector('#position-details-form').contains(document.querySelector('#futures-form'))`);
  await typeInto('#swap-memo','Synthetic switch check');
  await check('what is typed in the new trade\'s form is an edit the browser is asked about when the page is left',unloadAsks);
  await click('#new-trade-futures');await asks();
  await check('switching Future and Swap with edits asks first, inside the panel, and nothing moves while it does',`(()=>{const buttons=[...${prompt}.querySelectorAll('button')];return buttons.map(b=>b.textContent).join()==='Keep editing,Discard changes'&&buttons.every(b=>!b.disabled)&&document.querySelector('#side-panel-title').textContent==='New swap'&&document.querySelector('#new-trade-swaps').getAttribute('aria-pressed')==='true'&&!document.querySelector('#swap-editing').hidden&&document.querySelector('#swap-memo').value==='Synthetic switch check';})()`);
  await answer(0);
  await check('keeping the edits leaves the new swap and what was typed in it as they were',`document.querySelector('#side-panel-title').textContent==='New swap'&&!document.querySelector('#swap-editing').hidden&&document.querySelector('#swap-memo').value==='Synthetic switch check'&&document.querySelector('#new-trade-swaps').getAttribute('aria-pressed')==='true'`);
  await click('#new-trade-futures');await asks();await answer(1);await wait(`document.querySelector('#side-panel-title')?.textContent==='New future'&&!document.querySelector('#futures-new-trade').hidden&&${idle}`);
  await check('discarding them opens the other product\'s form, and the swap form and what was typed in it are gone',`${prompt}.hidden&&document.querySelector('#swap-editing').hidden&&document.querySelector('#swap-memo').value===''&&document.querySelector('#new-trade-futures').getAttribute('aria-pressed')==='true'&&document.querySelector('#new-trade-swaps').getAttribute('aria-pressed')==='false'`);
  await check('and the browser is asked nothing when the page is left, because nothing is held now',`!${unloadAsks}`);
  await typeInto('#futures-lots','4');
  await click('#nav-futures');await asks();
  await check('leaving the page for the Blotter with a new trade\'s edits asks first, and keeping them leaves the page on its form',`${prompt}.querySelectorAll('button').length===2&&${title}==='New future'&&!${side}.hidden&&${newForm}&&document.querySelector('#futures-lots').value==='4'`,`[${prompt}.textContent,${title}]`);
  await answer(0);
  // The Blotter's Refresh is not on New trade's page: the As of date is, and choosing another reads the Blotter again.
  await set('#snapshot',closeOther);await asks();
  await check('another As of date, which reads the Blotter again, asks first about a new trade\'s edits too',`${prompt}.querySelectorAll('button').length===2&&${title}==='New future'&&!${side}.hidden&&${newForm}&&document.querySelector('#futures-lots').value==='4'`,`[${prompt}.textContent,${title},document.querySelector('#snapshot').value]`);
  await answer(0);
  await click('#nav-market');await asks();
  await check('the sidebar asks before it leaves a new trade with edits, and nothing moves while it does',`${prompt}.querySelectorAll('button').length===2&&${title}==='New future'&&${newForm}&&document.querySelector('#futures-lots').value==='4'`,`[${prompt}.textContent,${title}]`);
  await answer(1);await wait(`${title}==='Curves & prices'&&${idle}`);
  await back();
  await check('the Blotter comes back without the new trade, which is given up whole: no panel, no form and nothing for the browser to ask about',`${side}.hidden&&document.querySelector('#futures-new-trade').hidden&&!${unloadAsks}`);
  await newTrade({click,wait},'futures');
  await check('a new trade starts empty, with none of what the one before held',`document.querySelector('#futures-lots').value===''&&!document.querySelector('#futures-contract').value&&!document.querySelector('#futures-book').value&&!document.querySelector('#futures-execution').value`);
  await closeNewTrade({click,evaluate,wait});

  // Escape inside a calendar closes only the calendar, and travel along the tabs is not an opening of the form: focus stays on the tab.
  await amend(refA);
  await click('#trade-contract-date');
  await evaluate("document.querySelector('#trade-contract-date').focus()");await press('Escape','Escape',27);
  await check('Escape inside a calendar closes only the calendar: the panel and its form stay open',`!document.querySelector('#trade-contract-date').parentElement.open&&!${panel}.hidden&&${editing}&&${prompt}.hidden`);
  const editorReadsBeforeReload=await evaluate(editorReads);
  await click('#trade-reload');await wait(idle);
  await check('Reload latest revision reloads a form with no edits without a question: the editor is read again, and nothing is asked',`${prompt}.hidden&&${editing}&&${editorReads}>${editorReadsBeforeReload}`,`[${prompt}.textContent,${editorReads},${editorReadsBeforeReload}]`);
  await amend(refA);await typeInto('#trade-lots','17');
  await click('#position-details-tabs-history');await evaluate("document.querySelector('#position-details-tabs-history').focus()");await press('ArrowRight','ArrowRight',39);
  await check('arrow keys travelling to Terms leave focus on the tab, and the form keeps what it held',`document.activeElement.id==='position-details-tabs-terms'&&!document.querySelector('#position-details-form').hidden&&document.querySelector('#trade-lots').value==='17'`,`[document.activeElement.id,document.querySelector('#trade-lots').value]`);
  await click('#trade-reload');await asks();
  await check('Reload latest revision, which replaces what the form holds, asks first as every other route does',`${prompt}.querySelectorAll('button').length===2&&${editing}&&document.querySelector('#trade-lots').value==='17'`,`[${prompt}.textContent,document.querySelector('#trade-lots').value]`);
  await answer(0);
  await check('keeping the edits leaves the form as it was',`${editing}&&document.querySelector('#trade-lots').value==='17'`);
  await click('#trade-reload');await asks();await answer(1);await wait(idle);
  await check('and discarding them reloads the revision: the form shows the position\'s lots again',`${editing}&&document.querySelector('#trade-lots').value!=='17'`,`document.querySelector('#trade-lots').value`);
  await click('#details-collapse');await wait(`${panel}.hidden`);

  // Leaving the page altogether, by a reload, closing the tab or going back, is asked about by the browser while the form holds edits: its
  // question is the page's answer to an event the browser sends, and the check sends the event.
  await amend(refB);
  await check('leaving the page asks nothing of the browser while the form holds no edits',`!${unloadAsks}`);
  await typeInto('#trade-lots','5');
  await check('and asks it to confirm while the form holds edits',unloadAsks);
  await click('#side-panel-amend');await asks();await answer(1);
  await check('and no longer once they are given up',`!${unloadAsks}`);
  // Display preferences preserve the open amendment and its selected context.
  const savePreferences=async()=>{await click('#profile-open');await evaluate("document.querySelector('#preferences-form').requestSubmit()");};
  await amend(refB);
  const readsBeforePreferences=await evaluate(workspaceReads),lotsBeforePreferences=await evaluate("document.querySelector('#trade-lots').value"),closeBeforePreferences=await evaluate("document.querySelector('#snapshot').value");
  const preferencesPreserveContext=`${prompt}.hidden&&${editing}&&${workspaceReads}===${readsBeforePreferences}&&document.querySelector('#snapshot').value===${JSON.stringify(closeBeforePreferences)}&&!document.querySelector('#profile-dialog').open`;
  await savePreferences();await wait(`${idle}&&!document.querySelector('#profile-dialog').open`);
  await check('Save preferences preserves an unedited amendment and its close without reading the Blotter again or asking to discard it',`${preferencesPreserveContext}&&document.querySelector('#trade-lots').value===${JSON.stringify(lotsBeforePreferences)}&&!${unloadAsks}`);
  await typeInto('#trade-lots','5');
  await savePreferences();await wait(`${idle}&&!document.querySelector('#profile-dialog').open`);
  await check('Save preferences preserves unsaved amendment edits and their close without a discard question or another Blotter read',`${preferencesPreserveContext}&&document.querySelector('#trade-lots').value==='5'&&${unloadAsks}`,`[${prompt}.textContent,document.querySelector('#profile-dialog').open,${workspaceReads},${readsBeforePreferences},document.querySelector('#trade-lots').value]`);
  await click('#details-collapse');await asks();
  await check('closing the preserved amendment still asks before discarding its edits',`${prompt}.querySelectorAll('button').length===2&&${editing}&&document.querySelector('#trade-lots').value==='5'`);
  await answer(0);
  await check('keeping the preserved edits leaves the amendment and browser guard intact',`${editing}&&document.querySelector('#trade-lots').value==='5'&&${unloadAsks}`);
  await click('#details-collapse');await asks();await answer(1);await wait(`${panel}.hidden`);
  await check('discarding the preserved amendment closes it and clears the browser guard',`document.querySelector('#trade-editing').hidden&&!${unloadAsks}`);
  // A newer close arriving while a form is open is offered, and taking it asks first. The calendar's newest date is held back until the window is
  // focused again, as a close that becomes available during a session is.
  await evaluate(`(()=>{const send=window.fetch;window.fetch=async(input,init)=>{const path=typeof input==='string'?input:input.url;let response=await send(input,init);
    if(window.__hideNewestDate&&path.endsWith('/market/dates')&&response.ok&&JSON.parse(init.body).curve===null){const body=JSON.parse(init.body);if(body.maximumDates)response=await send(input,{...init,body:JSON.stringify({...body,maximumDates:body.maximumDates+1})});const data=await response.json();data.dates.pop();data.maxDate=data.dates.at(-1)?.date??null;response=new Response(JSON.stringify(data),{status:200,headers:{'Content-Type':'application/json'}});}
    return response;};})()`);
  await evaluate('window.__hideNewestDate=true');await persona('trader');await wait(redrawn(idle));
  const olderClose=await evaluate("document.querySelector('#snapshot').value"),olderReference=await evaluate(`${rowsRead}.find(holding=>holding.instrumentType==='future').tradeReference`);
  // A close chosen in the calendar waits for the person to agree to what choosing it gives up. Until they do, the control that every read and command
  // takes its close from, the calendar and the badge stay on the close the Blotter shows, and so does what the form sends while the question is open.
  await evaluate(`(()=>{const send=window.fetch;window.__snapshotsSent=[];window.fetch=async(input,init)=>{const path=typeof input==='string'?input:input.url;try{const body=JSON.parse(init?.body??'null');if(body?.snapshotId)window.__snapshotsSent.push([path,body.snapshotId]);}catch{}return send(input,init);};})()`);
  const closeLabel="document.querySelector('#market-date-open').textContent",labelBefore=await evaluate(closeLabel);
  const chosenClose=closes.find(close=>close!==olderClose&&close!==closeNow);
  await amend(olderReference);await typeInto('#trade-lots','5');
  const readsBeforeChoice=await evaluate(workspaceReads);
  await click('#market-date-open');
  const chosenDate=await evaluate(`window.__futuresResponses.filter(r=>r.path==='/api/market/dates').at(-1).data.dates.find(group=>group.frames.some(frame=>frame.id===${JSON.stringify(chosenClose)})).date`);
  await click(`#market-date-grid button[data-date="${chosenDate}"]`);await asks();
  // The calendar closes as the close is chosen, and its closing comes after the question has taken the focus: the question keeps it.
  await evaluate("new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve)))");
  await check('the question a close chosen in the calendar asks keeps the focus once the calendar has closed',`${prompt}.contains(document.activeElement)&&!document.querySelector('#market-date-dialog').open`,
    '[document.activeElement?.id,document.activeElement?.textContent,document.querySelector(\'#market-date-dialog\').open]');
  await check('a close chosen in the calendar asks before it is applied, and the control, the calendar and the Blotter are on the close they showed while it does',`${prompt}.querySelectorAll('button').length===2&&document.querySelector('#snapshot').value===${JSON.stringify(olderClose)}&&${closeLabel}===${JSON.stringify(labelBefore)}&&${editing}&&document.querySelector('#trade-lots').value==='5'&&${workspaceReads}===${readsBeforeChoice}`,`[${prompt}.textContent,document.querySelector('#snapshot').value,${JSON.stringify(olderClose)},${closeLabel},${JSON.stringify(labelBefore)},${workspaceReads},${readsBeforeChoice}]`);
  await typeInto('#trade-reason','Synthetic close question');
  await evaluate("document.querySelector('#trade-amend-form').requestSubmit()");await wait(idle);
  await check('what the form sends while the question is open is sent at the close the Blotter shows, and not at the one waiting to be agreed to',`window.__snapshotsSent.some(([path])=>path==='/api/futures/amend-preview')&&window.__snapshotsSent.every(([,id])=>id===${JSON.stringify(olderClose)})`,'JSON.stringify(window.__snapshotsSent)');
  await evaluate("window.__hideNewestDate=false;window.dispatchEvent(new Event('focus'))");
  await wait("!!document.querySelector('#market-date-badge button')");
  await check('a newer close found while the question is open is offered against the close the Blotter shows, and not against the one waiting to be agreed to',`!!document.querySelector('#market-date-badge button')&&document.querySelector('#snapshot').value===${JSON.stringify(olderClose)}`,`[document.querySelector('#market-date-badge').textContent,document.querySelector('#snapshot').value]`);
  await answer(0);
  await check('and keeping the amendment leaves the control, the calendar, the Blotter and the offer as they were',`document.querySelector('#snapshot').value===${JSON.stringify(olderClose)}&&${closeLabel}===${JSON.stringify(labelBefore)}&&${editing}&&document.querySelector('#trade-lots').value==='5'&&${workspaceReads}===${readsBeforeChoice}&&!!document.querySelector('#market-date-badge button')`,`[document.querySelector('#snapshot').value,${closeLabel},${workspaceReads},${readsBeforeChoice},document.querySelector('#market-date-badge').textContent]`);
  // The offer is judged by the close the Blotter shows, so the next check of the calendar still finds it due.
  const dateReads="window.__futuresResponses.filter(r=>r.path==='/api/market/dates').length",dateReadsBefore=await evaluate(dateReads);
  await evaluate("window.dispatchEvent(new Event('focus'))");
  await wait(`${dateReads}>${dateReadsBefore}`);await evaluate("new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve)))");
  await check('and the next check of the calendar still finds the newer close due: the offer is judged by the close the Blotter shows',`!!document.querySelector('#market-date-badge button')&&document.querySelector('#snapshot').value===${JSON.stringify(olderClose)}`,`[document.querySelector('#market-date-badge').textContent,document.querySelector('#snapshot').value]`);
  await amend(olderReference);await typeInto('#trade-lots','5');
  await click('#market-date-badge button');await asks();
  await check('Newer close available asks before it changes the close, and the close is the one it was',`${prompt}.querySelectorAll('button').length===2&&${editing}&&document.querySelector('#snapshot').value===${JSON.stringify(olderClose)}&&document.querySelector('#trade-lots').value==='5'`,`[${prompt}.textContent,document.querySelector('#snapshot').value,${JSON.stringify(olderClose)}]`);
  await answer(0);
  await check('keeping the edits leaves the close, the form and the offer as they were',`${editing}&&document.querySelector('#snapshot').value===${JSON.stringify(olderClose)}&&document.querySelector('#trade-lots').value==='5'&&!!document.querySelector('#market-date-badge button')`);
  await click('#market-date-badge button');await asks();await answer(1);await wait(redrawn(idle));
  await check('and agreeing selects the newest close and gives the form up',`document.querySelector('#snapshot').value===${JSON.stringify(closeNow)}&&document.querySelector('#trade-editing').hidden`,`[document.querySelector('#snapshot').value,${JSON.stringify(closeNow)}]`);
  // Another user is another workspace: the profile dialog makes way for the question, as it does for Save preferences.
  const userName="document.querySelector('#profile-label').textContent",profileCalls="window.__futuresResponses.filter(r=>r.path==='/api/profile').length";
  const userBefore=await evaluate(userName),profilesBefore=await evaluate(profileCalls);
  await amend(refB);await typeInto('#trade-lots','5');
  await click('#profile-open');await set('#profile','risk');await click('#open');await asks();
  await check('switching to another user asks before it discards a form with edits, and the dialog has made way for the question',`${prompt}.querySelectorAll('button').length===2&&!document.querySelector('#profile-dialog').open&&${userName}===${JSON.stringify(userBefore)}&&${editing}&&${profileCalls}===${profilesBefore}`,`[${prompt}.textContent,${userName},${profileCalls},${profilesBefore}]`);
  await answer(0);
  await check('keeping the edits leaves the user and the form as they were, and says that the user was not switched',`${userName}===${JSON.stringify(userBefore)}&&${editing}&&document.querySelector('#trade-lots').value==='5'&&${profileCalls}===${profilesBefore}&&!document.querySelector('#notice').hidden&&document.querySelector('#notice').textContent.includes('The user was not switched')`,`[document.querySelector('#notice').hidden,document.querySelector('#notice').textContent]`);
  // Sign out, which the preview hides, asks the same way: its button answers a click as any other does.
  await click('#profile-open');await evaluate("document.querySelector('#sign-out').click()");await asks();
  await check('signing out asks before it ends the session over a form with edits, and the dialog has made way for the question',`${prompt}.querySelectorAll('button').length===2&&!document.querySelector('#profile-dialog').open&&${editing}&&document.querySelector('#trade-lots').value==='5'`,`[${prompt}.textContent,document.querySelector('#profile-dialog').open]`);
  await answer(0);
  await check('keeping the edits ends nothing, says that nobody was signed out, and leaves the form',`${editing}&&document.querySelector('#trade-lots').value==='5'&&!document.querySelector('#notice').hidden&&document.querySelector('#notice').textContent.includes('You were not signed out')&&location.pathname!=='/auth'`,`[document.querySelector('#notice').textContent,location.pathname]`);
  await click('#profile-open');await set('#profile','risk');await click('#open');await asks();await answer(1);await wait(idle);
  await check('and agreeing switches to the other user and gives the form up',`${userName}!==${JSON.stringify(userBefore)}&&${profileCalls}>${profilesBefore}&&document.querySelector('#trade-editing').hidden`,`[${userName},${profileCalls},${profilesBefore}]`);
  await persona('trader');await wait(redrawn(idle));

  // On a narrow page the details take the panes' one group in place of the positions, with scrollable content and an accessible page.
  for(const width of [760,390]){
    await settle(width,900);
    const phoneWidth=await evaluate('document.documentElement.scrollWidth');
    await open('fut');
    const narrowDetails=`(()=>{const p=${panel},pane=document.querySelector('#blotter-pane-details');return !p.hidden&&!pane.hidden&&pane.contains(p)&&document.querySelector('#blotter-pane-grid').hidden&&p.getBoundingClientRect().width<=pane.getBoundingClientRect().width+1;})()`;
    await check(`at ${width} pixels position details show in place of the positions and do not widen the page`,`${narrowDetails}&&document.documentElement.scrollWidth===${phoneWidth}&&document.documentElement.scrollWidth<=document.documentElement.clientWidth+1`,`({details:${narrowDetails},detail:${panel}.getBoundingClientRect().toJSON(),page:[document.documentElement.scrollWidth,document.documentElement.clientWidth],before:${phoneWidth}})`);
    // Focus moved into the details settles there and stays.
    const settled=`(async()=>{for(let i=0;i<3;i++){if(document.querySelectorAll('[inert]').length!==0||document.activeElement!==${panel})return false;await new Promise(r=>requestAnimationFrame(r));}return true;})()`;
    await waitUntil(settled,3000).catch(()=>undefined);
    await check('the details leave page controls available and keep keyboard focus',settled,`({width:${width},inert:[...document.querySelectorAll('[inert]')].map(n=>n.id||n.className),focus:[document.activeElement?.id,document.activeElement?.className]})`);
    await click('#side-panel-amend');await wait("!document.querySelector('#trade-editing').hidden&&document.querySelector('#position-details-form')?.contains(document.activeElement)");
    await check('the mobile amendment stays in the details and its form receives focus',`!document.querySelector('#position-details-form').hidden&&document.querySelector('#position-details-form').contains(document.activeElement)&&document.querySelector('#position-details-form').scrollWidth<=document.querySelector('#position-details-form').clientWidth+1&&document.querySelectorAll('[inert]').length===0`);
    await click('#side-panel-amend');await click('#details-collapse');await wait(`${panel}.hidden`);
    await check('collapsing mobile details shows the positions again and leaves the page usable',`document.querySelectorAll('[inert]').length===0&&!document.querySelector('#blotter-pane-grid').hidden&&!document.querySelector('#desk-positions .open-row')`);
  }
  await settle(760,900);await open('fut');
  // Only completed read-only details are retained when another page is opened.
  await wait("!!document.querySelector('#position-details-view .side-panel-section')&&!document.querySelector('#position-details-view .side-panel-status')&&"+idle);
  const mobileReference=await evaluate(panelReference);await click('#side-panel-open-curve');
  await wait("document.querySelector('#nav-market').classList.contains('active')&&!document.querySelector('#contract-panel').hidden");
  await check('Open curve hides the Blotter and opens a usable contract sheet',`document.querySelector('#futures-page').hidden&&!document.querySelector('#contract-panel').closest('[inert]')`,
    `({positionHidden:${panel}.hidden,futuresPageHidden:document.querySelector('#futures-page').hidden,contractHidden:document.querySelector('#contract-panel').hidden,contractInert:document.querySelector('#contract-panel').closest('[inert]')?.id,openRows:document.querySelectorAll('#desk-positions .open-row').length,busy:document.body.getAttribute('aria-busy')})`);
  await click('#contract-panel-close');
  await check('closing the contract sheet leaves the page usable',`document.querySelector('#contract-panel').hidden&&document.querySelectorAll('[inert]').length===0`);
  await click('#nav-futures');
  // On a narrow page restored details occupy the single pane, so the hidden grid has no rendered rows to await.
  await wait(`!${panel}.hidden&&${panelReference}===${JSON.stringify(mobileReference)}&&document.querySelector('#position-details-tabs-terms').getAttribute('aria-selected')==='true'&&document.querySelectorAll('[inert]').length===0&&${idle}`);
  await check('returning to the unchanged Blotter restores the mobile position details',`!${panel}.hidden&&${panelReference}===${JSON.stringify(mobileReference)}&&document.querySelector('#position-details-tabs-terms').getAttribute('aria-selected')==='true'&&document.querySelectorAll('[inert]').length===0`,
    `({positionHidden:${panel}.hidden,reference:${panelReference},expected:${JSON.stringify(mobileReference)},terms:document.querySelector('#position-details-tabs-terms')?.getAttribute('aria-selected'),inert:[...document.querySelectorAll('[inert]')].map(n=>n.id),status:document.querySelector('#position-details-view .side-panel-status')?.textContent,error:document.querySelector('#error').textContent})`);
  await settle(1440,1050);
}
