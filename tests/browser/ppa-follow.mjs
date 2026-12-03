import {bookingSession,checkSwapped,headerCutoff,noPendingDetails} from './booking-release.mjs';
import {ppaTicket} from './ppa-ticket.mjs';

// Where a booking's trade is followed (D516): not past the Blotter left mid-valuation, nor into a pivot's rows, and through three pages
// of booked facts at most, whatever books the view selects.
export async function run(a){
 const {evaluate,wait,check,click,set,idle}=a;
 const {book,settle,since,notBusy}=await bookingSession(a);
 const notice=text=>`document.querySelector('#notice').textContent.includes(${JSON.stringify(text)})`;
 const notRead="It is not among the rows read so far. If it is in this view's selected books, it appears when the Blotter's values are read.";
 const valued=id=>`window.ppaShared.some(h=>h.tradeId===${JSON.stringify(id)})`;
 // The grid kept on screen, with no booked rows over it, labelled in the header with the read it came from.
 const keptLabel=prior=>`${headerCutoff}.exact===${JSON.stringify(prior.exact)}`;

 // Left and opened again while its values are held: the Blotter is read afresh, and the values arriving late replace nothing.
 const left=await book('Synthetic follow booking F');
 await evaluate("document.querySelector('#nav-market').click()");await wait(`!document.querySelector('#market-page').hidden&&${notBusy}`);
 await evaluate("document.querySelector('#nav-futures').click()");await wait(idle,60000);
 const context=await evaluate("document.querySelector('#futures-page').dataset.pricingContext");
 await check('a Blotter left and opened again while a booking is valuing is read afresh, with nothing drawn from booked facts',
  `${noPendingDetails}&&document.querySelector('#futures-page').dataset.pricingState==='complete'&&${valued(left)}`);
 await settle();
 await check('the left read\'s values, arriving later, replace nothing',`${noPendingDetails}&&document.querySelector('#futures-page').dataset.pricingContext===${JSON.stringify(context)}`);

 // A pivot keeps its previous totals while a booking is valued, labelled with their cutoff, and draws no booked rows.
 await click('#blotter-pivot>summary');await set('#blotter-mode','pivot');await click('#blotter-dimensions input[value="book"]');await click('#blotter-measures input[value="tradeCount"]');
 await click('#blotter-apply');await wait("document.querySelector('#blotter-table-title').textContent.startsWith('Pivot')&&"+idle);
 const prior=await evaluate(headerCutoff);
 await book('Synthetic follow booking G');
 await check('a pivot\'s previous totals stay labelled with their knowledge cutoff, with no booked rows, while a booking is valued',
  `document.querySelector('#blotter-facts-preview').hidden&&!document.querySelector('#desk-positions').hidden&&${headerCutoff}.exact===${JSON.stringify(prior.exact)}&&document.querySelector('#desk-stale-note').textContent.startsWith('Totals at the previous knowledge cutoff, '+${JSON.stringify(prior.label)}+' · ')&&${notice('Its terms open from the Individual trades view.')}`,
  "({header:document.querySelector('#header-calculation-time').textContent,note:document.querySelector('#desk-stale-note').textContent,notice:document.querySelector('#notice').textContent})");
 await settle();await wait(idle,60000);
 await check('the pivot\'s new totals replace the labelled ones',"document.querySelector('#desk-stale-note').hidden&&document.querySelector('#futures-page').dataset.pricingState==='complete'");
 await set('#blotter-mode','trades');await click('#blotter-apply');await wait("document.querySelector('#blotter-table-title').textContent.startsWith('Positions')&&"+idle);

 // A trade booked into a book the view leaves out is looked for no further than three pages of facts: the page is given back saying it is
 // saved, is not among the rows read, and appears with the values if the view's books hold it.
 await click('#blotter-scope>summary');await click('#blotter-books-picker>summary');
 const other=await evaluate("[...document.querySelectorAll('#blotter-books-picker input[type=checkbox]')].map(n=>n.value).find(v=>v!=='d1000000-0000-0000-0000-000000000002')");
 await click(`#blotter-books-picker input[type=checkbox][value="${other}"]`);await click('#blotter-scope-apply');await wait(idle);
 const scoped=await evaluate(headerCutoff);
 await book('Synthetic follow booking H');
 await check('a booking into a book the view leaves out is looked for in three pages of facts at most, and the page says it is saved and not among the rows read',
  `${notice(notRead)}&&!document.querySelector('#blotter-facts-preview tr[data-booked]')&&${since('trading/positions')}<=3&&${keptLabel(scoped)}`,
  "({notice:document.querySelector('#notice').textContent,positions:window.__releaseRequests.slice(window.__submittedAt)})");
 await settle();await wait(idle,60000);
 await click('#blotter-scope>summary');await click('#blotter-books-picker>summary');await click(`#blotter-books-picker input[type=checkbox][value="${other}"]`);await click('#blotter-scope-apply');await wait(idle);

 // Facts read in pages: a booked trade, last in reference order, is followed through three pages at most.
 const bindings=await evaluate("parseInt(document.querySelector('#futures-summary').textContent)");
 await evaluate(`window.__factsPage=${Math.max(1,Math.floor(bindings/4))}`);
 const paged=await evaluate(headerCutoff);
 await book('Synthetic follow booking I');
 await check('a booked trade past three pages of facts is not followed further: the page is given back saying it is saved and not among the rows read',
  `${notice(notRead)}&&!document.querySelector('#blotter-facts-preview tr[data-booked]')&&${since('trading/positions')}===3&&${keptLabel(paged)}`,
  "({notice:document.querySelector('#notice').textContent,positions:window.__releaseRequests.slice(window.__submittedAt)})");
 await settle();await wait(idle,60000);
 await evaluate(`window.__factsPage=${Math.ceil((bindings+2)/3)}`);
 await book('Synthetic follow booking J');
 await check('a booked trade within three pages of facts is followed to its page and opens from its booked row',
  `[...document.querySelectorAll('#blotter-facts-preview tr[data-booked]')].length===1&&${since('trading/positions')}===3&&document.querySelector('#position-details .side-panel-meta')?.textContent.startsWith('Saved · revision 1')`,
  "({positions:window.__releaseRequests.slice(window.__submittedAt),rows:document.querySelectorAll('#blotter-facts-preview tbody tr').length})");
 await evaluate('window.__factsPage=0');await settle();await wait(idle,60000);await checkSwapped({check});

 // Details drawn from an earlier booking's facts close once a newer booking's read does not hold them, and stay closed through that
 // read's failed valuation and its Retry.
 await book('Synthetic follow booking K');
 await wait("document.querySelector('#position-details .side-panel-meta')?.textContent.startsWith('Saved · revision 1')");
 const total=await evaluate("parseInt(document.querySelector('#futures-summary').textContent)");
 await evaluate(`window.__factsPage=${Math.max(1,Math.floor(total/4))}`);
 await book('Synthetic follow booking L',{pending:true});
 await check('a newer booking not among the rows read closes the details drawn from an earlier booking\'s facts',`${noPendingDetails}&&${notice(notRead)}`,
  "({details:document.querySelector('#position-details')?.textContent.slice(0,200),notice:document.querySelector('#notice').textContent})");
 await settle();await evaluate('window.__failWorkspace=true');await settle();
 await wait(`document.querySelector('#futures-page').dataset.pricingState==='failed'&&${notBusy}`,60000);
 await check('the newer booking\'s failed valuation leaves no details drawn from the earlier booking\'s facts',`${noPendingDetails}&&!document.querySelector('#blotter-retry').hidden`,
  "({details:document.querySelector('#position-details')?.textContent.slice(0,200),status:document.querySelector('#blotter-load-text').textContent})");
 await evaluate("window.__factsPage=0;document.querySelector('#blotter-retry').click()");await wait(idle,60000);
 await check('its Retry reads the Blotter whole, with no details drawn from booked facts',`${noPendingDetails}&&document.querySelector('#futures-page').dataset.pricingState==='complete'`);

 // A termination from the trade's start leaves it no positions: the grid on screen stays as it is, with its label, while its values are
 // read, no page of facts is read for the trade, and the page says it holds no positions.
 const ended=await book('Synthetic follow booking M',{hold:false});await wait(idle,60000);
 const reference=await evaluate(`window.ppaShared.find(h=>h.tradeId===${JSON.stringify(ended)}).tradeReference`);
 const rowsShown="JSON.stringify([...document.querySelectorAll('#desk-positions .tabulator-row:not(.tabulator-group)')].filter(r=>r.getClientRects().length).map(r=>r.textContent))";
 await set('#blotter-filters .table-search',reference);
 await wait(`JSON.parse(${rowsShown}).length===1&&JSON.parse(${rowsShown})[0].includes(${JSON.stringify(reference)})&&`+idle);
 await click('#desk-positions .tabulator-row:not(.tabulator-group)');await wait("!!document.querySelector('#ppa-manage')&&"+idle);await click('#ppa-manage');
 if(await evaluate("document.querySelector('#ppa-inspection').hidden"))await ppaTicket(a).chooseFrame(a.fixture.baseFrameAt);
 await click('#ppa-terminate-open');await set('#ppa-termination-at','2031-11-02T00:00');await set('#ppa-termination-reason','Synthetic termination from the start');
 await click('#ppa-terminate-review');await click('#ppa-termination-confirm');
 const before={rows:await evaluate(rowsShown),cutoff:await evaluate(headerCutoff)};
 await evaluate("window.__submittedAt=window.__releaseRequests.length;window.__holdWorkspace=true;document.querySelector('#ppa-terminate').click()");
 await wait(`${notBusy}&&${notice('It holds no positions.')}&&typeof window.__releaseWorkspace==='function'`,60000);
 await check('a revision that leaves the trade no positions keeps the grid on screen and its label while its values are read, reading no page of facts for it',
  `${since('trading/positions')}===1&&document.querySelector('#blotter-facts-preview').hidden&&!document.querySelector('#desk-positions').hidden&&${rowsShown}===${JSON.stringify(before.rows)}&&${headerCutoff}.exact===${JSON.stringify(before.cutoff.exact)}`,
  `({positions:${since('trading/positions')},preview:!document.querySelector('#blotter-facts-preview').hidden,rows:${rowsShown},header:${headerCutoff},notice:document.querySelector('#notice').textContent})`);
 await settle();await wait(idle,60000);
 await check('its values, once read, hold no position of the trade',`!${valued(ended)}&&document.querySelector('#futures-page').dataset.pricingState==='complete'`);
 await set('#blotter-filters .table-search','');
 await check('no uncaught browser errors',JSON.stringify(a.errors)+'.length===0');
}
