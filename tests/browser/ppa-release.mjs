import {bookingSession,checkSwapped,headerCutoff,noPendingDetails} from './booking-release.mjs';

// A booking gives the page back before its values (D516). Its pending state belongs to the read that follows it: a second booking's read
// replaces it, and any other read of the Blotter, a Refresh or an Apply, succeeding or failing, leaves nothing drawn from booked facts.
export async function run(a){
 const {evaluate,wait,check,idle}=a;
 const {book,settle,notBusy}=await bookingSession(a);
 const rowOf=(id,booked)=>`[...document.querySelectorAll('#blotter-facts-preview tr[data-position]${booked?'[data-booked]':''}')].some(r=>JSON.parse(r.dataset.position)[0]===${JSON.stringify(id)})`;
 const bookedRow=id=>rowOf(id,true);
 const valued=id=>`window.ppaShared.some(h=>h.tradeId===${JSON.stringify(id)})`;

 // Two bookings in quick succession: the second is booked while the first's values are still held.
 const first=await book('Synthetic release booking A');
 const second=await book('Synthetic release booking B',{pending:true});
 await check('a booking made while another is valuing shows its own row pending and its own terms, beside the first\'s booked row',
  `${bookedRow(second)}&&!${bookedRow(first)}&&${rowOf(first,false)}&&document.querySelector('#position-details .side-panel-meta')?.textContent.startsWith('Saved · revision 1')`,
  "({preview:document.querySelector('#blotter-facts-preview')?.textContent,meta:document.querySelector('#position-details .side-panel-meta')?.textContent})");
 await settle();
 await check('the first booking\'s values, arriving after the second booking, replace nothing',
  `document.querySelector('#futures-page').dataset.pricingState==='pending'&&${bookedRow(second)}&&document.querySelector('#position-details [data-pending]')?.dataset.pending==='valuing'`);
 await settle();await wait(idle,60000);await checkSwapped({check});
 await check('the second booking\'s values hold both trades',`${valued(first)}&&${valued(second)}`);

 // Refresh while a booking's values are held: the refreshed Blotter has no booked rows, and the details drawn from them close.
 const refreshed=await book('Synthetic release booking C');
 await evaluate("document.querySelector('#futures-refresh').click()");await wait(idle,60000);
 await check('a Refresh while a booking is valuing leaves no details or rows drawn from its booked facts',`${noPendingDetails}&&document.querySelector('#futures-page').dataset.pricingState==='complete'&&${valued(refreshed)}`,
  "({details:document.querySelector('#position-details')?.textContent.slice(0,200),pricing:document.querySelector('#futures-page').dataset.pricingState})");
 const refreshedRead=await evaluate(`({context:document.querySelector('#futures-page').dataset.pricingContext,cutoff:${headerCutoff}.exact})`);
 await settle();
 await check('the superseded booking\'s values, arriving after the Refresh, replace nothing',
  `${noPendingDetails}&&document.querySelector('#futures-page').dataset.pricingState==='complete'&&document.querySelector('#futures-page').dataset.pricingContext===${JSON.stringify(refreshedRead.context)}&&${headerCutoff}.exact===${JSON.stringify(refreshedRead.cutoff)}`,
  `({context:document.querySelector('#futures-page').dataset.pricingContext,cutoff:${headerCutoff}.exact,before:${JSON.stringify(refreshedRead)}})`);

 // A Refresh that fails while a booking is valuing leaves the previous read stale, and nothing says it is still being valued.
 await book('Synthetic release booking D');
 await evaluate("window.__failWorkspace=true;document.querySelector('#futures-refresh').click()");
 await wait(`document.querySelector('#futures-page').dataset.pricingState==='failed'&&${notBusy}`,60000);
 await check('a failed Refresh while a booking is valuing leaves no details or rows drawn from its booked facts',
  `${noPendingDetails}&&![...document.querySelectorAll('#futures-page *')].some(n=>n.checkVisibility()&&n.childElementCount===0&&n.textContent==='Valuing…')`,
  "({details:document.querySelector('#position-details')?.textContent.slice(0,200),status:document.querySelector('#blotter-load-text').textContent})");
 await settle();await evaluate("document.querySelector('#blotter-retry').click()");await wait(idle,60000);
 await check('Retry after the failed Refresh reads the Blotter whole',`document.querySelector('#futures-page').dataset.pricingState==='complete'&&${noPendingDetails}`);

 // A Refresh whose booked-facts read fails keeps the grid on screen labelled with the read it came from.
 const shownRead=await evaluate(headerCutoff);
 await evaluate("window.__failFacts=true;document.querySelector('#futures-refresh').click()");
 await wait(`document.querySelector('#futures-page').dataset.pricingState==='failed'&&${notBusy}`,60000);
 await check('a Refresh whose booked-facts read fails keeps the grid labelled with the read it came from',
  `${headerCutoff}.exact===${JSON.stringify(shownRead.exact)}&&!document.querySelector('#desk-positions').hidden`,
  `({header:${headerCutoff},grid:!document.querySelector('#desk-positions').hidden,status:document.querySelector('#blotter-load-text').textContent})`);
 await evaluate("document.querySelector('#blotter-retry').click()");await wait(idle,60000);

 // Apply while a booking is valuing reads the view again, as Refresh does.
 const applied=await book('Synthetic release booking E');
 await evaluate("document.querySelector('#blotter-apply').click()");await wait(idle,60000);
 await check('Apply while a booking is valuing leaves no details or rows drawn from its booked facts',`${noPendingDetails}&&document.querySelector('#futures-page').dataset.pricingState==='complete'&&${valued(applied)}`);
 await settle();
 await check('no uncaught browser errors',JSON.stringify(a.errors)+'.length===0');
}
