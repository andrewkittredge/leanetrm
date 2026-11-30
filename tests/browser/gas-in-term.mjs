// A started-delivery gas trade's measures, and its Sides' delivery, settlement and quantity-basis states, as the trade view draws them.
import {closeOn,openBookedSchedules,q} from './gas-ticket.mjs';
import {filterSchedule,scheduleCells} from './position-schedules.mjs';

export async function run(actions){
 const {command,evaluate,wait,click,set,check,persona,idle,url,fixture}=actions;
 await command('Emulation.setDeviceMetricsOverride',{width:1440,height:1100,deviceScaleFactor:1,mobile:false});
 await command('Page.navigate',{url});await wait("document.querySelectorAll('.curve-button').length>0&&"+idle);await persona('trader');
 // The Blotter prices every trade of the fixture, so its settling gets longer than the ordinary wait.
 const frame=await closeOn(evaluate,'2026-11-06');
 await set('#close-session',frame.session);await wait(idle,60000);await set('#snapshot',frame.id);await wait(idle,60000);
 await click('#nav-futures');await wait("document.querySelector('#page-title').textContent==='Blotter'&&"+idle,60000);
 const open=async holding=>{
  await set('#blotter-filters .table-search',holding.tradeReference);
  const row=`#desk-positions [data-row-key="${holding.tradeId}:${holding.instrumentId}"] .desk-reference`;
  await wait(`!!document.querySelector(${q(row)})`,30000);await click(row);
  await wait("!!document.querySelector('#position-details-tabs-schedules')&&"+idle,30000);
 };
 const host='#position-details .ticket-grid',inspector=host+' .side-schedule-inspection';
 // A booked Side's tab reads all of its rows; the grid then draws them.
 const sideRows=async code=>{
  const tab=`#position-details .ticket-tab[data-tab="${code}"]`;
  await wait(`!!document.querySelector(${q(tab)})`,30000);await click(tab);
  await wait(`/^\\d+ rows · Valued /.test(document.querySelector(${q(inspector+' [role=status]')})?.textContent)&&${scheduleCells(host,['Row'])}.length>0`,30000);
 };
 const cash=scheduleCells(host,['Cash','Paid on','Payment date / time','Coverage']);

 await open(fixture);
 await click('#position-details-tabs-terms');await wait("!!document.querySelector('#position-details-view .side-term')",30000);
 await check('the trade overview names its value measure and discounting basis',
  `(()=>{const row=[...document.querySelectorAll('#position-details-view .side-term')].find(r=>r.querySelector('dt').textContent==='Value measure');return row?.querySelector('dd').textContent==='Unrealized + realized unsettled · undiscounted';})()`,
  "[...document.querySelectorAll('#position-details-view .side-term')].slice(0,6).map(r=>r.textContent)");
 await openBookedSchedules(actions);
 await wait("!!document.querySelector('#position-details .ticket-measures')",30000);
 const {currency}=fixture,figures=[`Unrealized (remaining delivery)${fixture.unrealized} ${currency}`,`Realized, unsettled (delivered, not paid)${fixture.realizedUnsettled} ${currency}`,
  `Unrealized + realized unsettled${fixture.total} ${currency}`,'Discountingundiscounted'];
 await check('unrealized, realized unsettled and their labelled sum are separate undiscounted figures',
  `JSON.stringify([...document.querySelectorAll('#position-details .ticket-measures .ticket-summary-line')].slice(0,4).map(l=>l.textContent))===${q(JSON.stringify(figures))}`,
  "[...document.querySelectorAll('#position-details .ticket-measures .ticket-summary-line')].map(l=>l.textContent)");
 await check('expected cash is listed by due date, labelled as not added, and the measures never call themselves discounted',
  `(()=>{const text=document.querySelector('#position-details .ticket-measures').textContent,lines=[...document.querySelectorAll('#position-details .ticket-measures .ticket-summary-line')].map(l=>l.textContent);
   return lines[4]==='Expected cash by due date · not added to the total'&&${q(fixture.expectedCash)}.every((amount,n)=>lines[5+n].endsWith(amount+' '+${q(currency)}))&&lines.length===5+${fixture.expectedCash.length}&&!/(?<!un)discounted|present value/i.test(text);})()`);

 await click('#position-details .ticket-tab[data-tab="instrument"]');
 const tags="[...document.querySelectorAll('#position-details .ticket-grid .grid-source')].map(tag=>tag.textContent)";
 await wait(`${tags}.length>0`,30000);
 await check('the Instrument schedule marks ended gas days delivered',`${tags}.includes('Delivered')`,tags);

 await sideRows('payment');
 await check('a paid cash day says when it was paid',
  `(()=>{const paid=${cash}.filter(c=>c[0]==='Paid');return paid.length>0&&paid.every(c=>c[1].startsWith('Oct 10, 2026'));})()`,cash);
 // The unpaid days come after the paid ones; the grid's search brings them up.
 await evaluate(filterSchedule(host,'Accrued unpaid'));
 await check('an accrued unpaid cash day gives its due date and is not paid',
  `(()=>{const unpaid=${cash}.filter(c=>c[0]==='Accrued unpaid');
   return unpaid.length>0&&unpaid.every(c=>c[1]===''&&c[2]!==''&&c[3]==='Realized, unsettled (delivered, not paid)');})()`,cash);
 await evaluate(filterSchedule(host,'Remaining'));
 await check('undelivered cash days are remaining, due on a date, never paid',
  `(()=>{const remaining=${cash}.filter(c=>c[0]==='Remaining');
   return remaining.length>0&&remaining.every(c=>c[2]!==''&&c[1]===''&&c[3]==='Unrealized (remaining delivery)');})()`,cash);
 await evaluate(filterSchedule(host,''));
 await sideRows('gas');
 await check('the physical Side shows its delivery state and quantity basis, and no settlement state',
  `(()=>{const r=${scheduleCells(host,['Delivery','Quantity basis','Cash','Paid','Paid on'])};
   return r.some(c=>c[0]==='Ended')&&r.some(c=>c[1]==='estimated from contract; allocation pending')&&r.every(c=>c[2]==='Not applicable (physical delivery)'&&!c[3]&&!c[4]);})()`,
  scheduleCells(host,['Delivery','Quantity basis','Cash','Paid','Paid on']));

 await open(fixture.determined);await openBookedSchedules(actions);
 await sideRows('payment');
 await check('a final determination appears beside the accrual, which stays unchanged',
  `${scheduleCells(host,['Final determination · accrual unchanged','Accrued'])}.some(c=>c[0]===${q(fixture.determined.amount)}&&c[1]==='-310')`,
  scheduleCells(host,['Final determination · accrual unchanged','Accrued']));
}
