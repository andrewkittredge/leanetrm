import {chooseCalendars} from './side-calendars.mjs';
import {reloadPage,reloadPageLeaving} from './reload-page.mjs';
import {sideSession} from './side-session.mjs';
import {openPpaBookings} from './new-trade.mjs';
import {ppaCaptureScript,ppaTicket} from './ppa-ticket.mjs';
import {recalculations,within} from './recalculations.mjs';
import {checkBookedTerms,checkReleased,checkSwapped,columnsKept,headerCutoff,releaseProbeScript,watchColumnsScript} from './booking-release.mjs';
export async function run({command,evaluate,listen,wait,click,set,persona,check,shot,idle,fitsWidth,errors,url,fixture}){
 const {nativeReady,chooseFrame,first,fill,payment,terms}=ppaTicket({evaluate,wait,click,set});
 const text=id=>`document.querySelector('#${id}').textContent`;
 const captureFrames=()=>evaluate(ppaCaptureScript);
 const reload=async()=>{await reloadPage({command,evaluate,wait});await wait("document.querySelectorAll('.curve-button').length>0&&"+idle);};
 async function manageSaved(){
  const id=await evaluate('window.ppaSavedTrade');
  const reference=await evaluate(`window.ppaShared.find(p=>p.tradeId===${JSON.stringify(id)}).tradeReference`);
  await set('#blotter-filters .table-search',reference);await wait(`(()=>{const rows=[...document.querySelectorAll('#desk-positions .tabulator-row:not(.tabulator-group)')].filter(r=>r.getClientRects().length);return rows.length>0&&rows.every(r=>r.textContent.includes(${JSON.stringify(reference)}));})()&&`+idle);await click('#desk-positions .tabulator-row:not(.tabulator-group)');await wait("!!document.querySelector('#ppa-manage')&&"+idle);await click('#ppa-manage');if(await evaluate("document.querySelector('#ppa-inspection').hidden"))await chooseFrame(fixture.baseFrameAt);await set('#ppa-pending-actuals','require_actuals_v1');
 }

 let firstContract=true;
 async function newContract(composition){
  if(!firstContract){await openPpaBookings({click,wait,evaluate});await chooseFrame(fixture.baseFrameAt);}firstContract=false;
  await terms(composition,()=>check('physical power keeps an explicit reference location choice without a curve override',"document.querySelector('#ppa-component-0-location').value===''&&[...document.querySelector('#ppa-component-0-location').options].some(o=>o.value==='synthetic_unmapped_power_location')&&document.querySelector('#ppa-component-0-curve').disabled&&document.querySelector('#ppa-component-0-curve').closest('label').hidden"));
 }
 await command('Runtime.enable');await command('Page.enable');await command('Emulation.setDeviceMetricsOverride',{width:1440,height:1000,deviceScaleFactor:1,mobile:false});await command('Page.navigate',{url:url+'/'});await wait("document.querySelectorAll('.curve-button').length>0&&"+idle);await persona('trader');
 await click('#profile-open');await set('#zone','America/New_York');await click('#preferences-form button[type=submit]');
 await captureFrames();await openPpaBookings({click,wait,evaluate});
 await check('PPA exact market input choice is visible without opening Context',"document.querySelector('#ppa-frame').checkVisibility({checkVisibilityCSS:true,checkOpacity:true})&&!document.querySelector('#ppa-frame').closest('details:not([open])')");await chooseFrame(fixture.baseFrameAt);
 await check('PPA trade entry has every section visible together and no wizard navigation',"!document.querySelector('#ppa-next')&&!document.querySelector('#ppa-back')&&['ppa-book','ppa-from','ppa-components','ppa-preview','ppa-submit'].every(id=>document.getElementById(id).getClientRects().length>0)");
 await check('choosing an exact PPA frame opens its booking ticket in the common panel',"!document.querySelector('#ppa-ticket').hidden&&document.querySelector('#position-details-form').contains(document.querySelector('#ppa-ticket'))");
 await check('PPA actuals policy is visible in the shared workbench',"document.querySelector('#ppa-pending-actuals').getClientRects().length>0&&!document.querySelector('.floating-context').contains(document.querySelector('#ppa-pending-actuals'))");
 await check('PPA ticket loads its authorized exact-bundle capability catalog',"!document.querySelector('#ppa-page').hidden&&document.querySelector('#ppa-composition').options.length===7&&[...document.querySelector('#ppa-composition').options].some(o=>o.value==='composed_sides_v1')&&document.querySelector('#error').hidden",text('error'));
 await newContract('fixed_physical');
 await check('physical draft matches the independent 25-hour exact 2500 oracle',`${text('ppa-measures')}.includes('2,500.000')&&!document.querySelector('#ppa-result').hidden&&document.querySelector('#error').hidden`,text('ppa-error'));
 await check('physical draft exposes exact resolved prices and original payment dates before booking',`${text('ppa-preview-rows')}.includes('41.25 USD / MWh')&&document.querySelector('.ppa-schedule-evidence').textContent.includes('priceComponents')&&${text('ppa-periods')}.includes('Dec 9, 2031')&&document.querySelector('.ppa-schedule-evidence').textContent.includes('2031-12-10T00:00:00')`,text('ppa-error'));
 // A row the schedule grid draws restyles and lays out that grid, not the whole page: a page-wide recalculation for each row it
 // measured held the booking screen busy for seconds.
 const rowChange=await recalculations({command,evaluate,listen},"(()=>{const table=document.querySelector('#ppa-preview-rows .tabulator-table'),row=table.querySelector('.tabulator-row');for(let i=0;i<5;i++){const copy=row.cloneNode(true);table.append(copy);copy.offsetHeight;copy.remove();table.offsetHeight;}})()");
 const drawn=await evaluate("[...document.body.querySelectorAll('*')].filter(n=>n.getClientRects().length).length");
 await check('a schedule row restyles its grid, not the whole PPA page',`${Math.max(...rowChange.restyled)}*10<${drawn}`,JSON.stringify(JSON.stringify({restyled:rowChange.restyled,drawn})));
 const laidOut=await within({command},rowChange.layoutRoots,'#ppa-preview-rows .tabulator');
 await check('a schedule row lays out within its grid, not the whole PPA page',String(laidOut.every(Boolean)),JSON.stringify(JSON.stringify(laidOut)));
 await check('existing editor exposes a draft pricing workbench',"!!document.querySelector('#ppa-price-draft')");
 await first('ppa-price-side');await set('#ppa-price-measure','ValueExcludingOverdue');await set('#ppa-price-decimals','2');await set('#ppa-price-rounding','half_even_v1');
 await evaluate("window.ppaPricingFetch=window.fetch;window.ppaPricingWrites=[];window.fetch=async(...args)=>{const path=String(args[0]);if(/\\/ppa\\/(book|amend|terminate)$/.test(path))window.ppaPricingWrites.push(path);const response=await window.ppaPricingFetch(...args);if(path.endsWith('/ppa/break-even')&&response.ok)window.ppaPriceResult=await response.clone().json();return response;}");
 await click('#ppa-price-draft');
 await check('graphical physical draft uses exact server root, monthly volumes and separate cash',"!document.querySelector('#ppa-pricing').hidden&&document.querySelectorAll('#ppa-pricing svg').length===5&&window.ppaPriceResult.price.numerator==='165'&&window.ppaPriceResult.price.denominator==='4'&&document.querySelector('#ppa-pricing').textContent.includes('2000')&&document.querySelector('#ppa-pricing').textContent.includes('82500')&&document.querySelector('#ppa-pricing').textContent.includes('-80000')&&window.ppaPricingWrites.length===0",text('ppa-error'));
 await evaluate("document.querySelector('#ppa-pricing').scrollIntoView()");await shot('ppa-pricing-desktop');
 await command('Emulation.setDeviceMetricsOverride',{width:390,height:844,deviceScaleFactor:1,mobile:true});await check('pricing charts fit 390 px and retain exact drilldown',fitsWidth);await check('exact root and quote fit mobile without horizontal scrolling',"document.querySelector('.ppa-pricing-summary').scrollWidth<=document.querySelector('.ppa-pricing-summary').clientWidth+1");await shot('ppa-pricing-mobile');await evaluate("document.querySelector('.ppa-plots').scrollIntoView()");await shot('ppa-pricing-mobile-charts');await command('Emulation.setDeviceMetricsOverride',{width:1440,height:1000,deviceScaleFactor:1,mobile:false});
 await set('#ppa-price-decimals','3');await check('changed quote terms invalidate old charts and receipts',"document.querySelector('#ppa-pricing').hidden&&document.querySelector('#ppa-pricing').children.length===0");
 // Delay a real successful response, edit context while it is in flight, then release it.
 await evaluate("window.ppaDelayFetch=window.fetch;window.ppaRelease=null;window.fetch=async(...args)=>{const response=await window.ppaDelayFetch(...args);if(String(args[0]).endsWith('/ppa/break-even'))await new Promise(resolve=>window.ppaRelease=resolve);return response;};document.querySelector('#ppa-price-draft').click()");await wait('window.ppaRelease!==null');
 await set('#ppa-pending-actuals','estimate_until_actual_v1');await evaluate('window.ppaRelease()');await wait(idle);
 await check('late successful pricing response cannot restore stale context results',"document.querySelector('#ppa-pricing').hidden&&document.querySelector('#ppa-pricing').children.length===0&&window.ppaPricingWrites.length===0");await evaluate('window.fetch=window.ppaDelayFetch');await set('#ppa-pending-actuals','require_actuals_v1');
 await click('#ppa-price-draft');await check('fresh repricing after context change remains read-only',"!document.querySelector('#ppa-pricing').hidden&&window.ppaPricingWrites.length===0&&document.querySelector('#error').hidden",text('error'));
 await evaluate('window.fetch=window.ppaPricingFetch');await click('#ppa-preview');
 await evaluate("document.querySelector('#ppa-ticket').scrollIntoView()");await shot('ppa-guided-review');await set('#ppa-reason','Synthetic browser physical booking');await click('#ppa-confirm');
 // An identical double activation is serialized and never starts a second operation. The first booking since the page loaded gives
 // the page back before its values, whose read is held here until the pending state it leaves has been checked (D516).
 await evaluate(releaseProbeScript);await evaluate(watchColumnsScript);const priorCutoff=await evaluate(headerCutoff);
 await evaluate("window.__holdWorkspace=true;document.querySelector('#ppa-submit').click();document.querySelector('#ppa-submit').click()");
 await wait("typeof window.__releaseWorkspace==='function'&&document.body.getAttribute('aria-busy')==='false'",60000);
 await checkReleased({check,wait,evaluate},{prior:priorCutoff});await checkBookedTerms({check,wait});
 await evaluate('window.__releaseWorkspace()');await wait(idle,60000);await checkSwapped({check});
 await check('the first booking after the page loaded moves no grid column and holds the page in no long task of a second',`${columnsKept}&&window.__longTasks.every(duration=>duration<1000)`,"({moves:window.__columnMoves,tasks:window.__longTasks})");
 await manageSaved();
 await check('physical booking opens one retained trade and its original binding',"!document.querySelector('#ppa-inspection').hidden&&document.querySelectorAll('#ppa-bindings tbody tr').length===1&&document.querySelector('#error').hidden",text('error'));
 const physical=await evaluate("document.querySelector('#ppa-trade-title').dataset.tradeId");
 await check('double submission creates only revision one',`${text('ppa-trade-title')}.includes('revision 1')&&document.querySelectorAll('#ppa-history tbody tr').length===1`);
 const physicalReference=await evaluate(`window.ppaShared.find(p=>p.tradeId===${JSON.stringify(physical)}).tradeReference`);
 await reload();await captureFrames();await click('#nav-futures');await set('#blotter-filters .table-search',physicalReference);await wait("!!document.querySelector('#desk-positions .tabulator-row:not(.tabulator-group)')&&"+idle);await click('#desk-positions .tabulator-row:not(.tabulator-group)');await wait("!!document.querySelector('#ppa-manage')&&"+idle);await click('#ppa-manage');if(await evaluate("document.querySelector('#ppa-inspection').hidden"))await chooseFrame(fixture.baseFrameAt);
 await check('freshly reopened PPA exposes its required actuals policy outside the hidden entry ticket',"document.querySelector('#ppa-ticket').hidden&&!document.querySelector('#ppa-pending-actuals').value&&document.querySelector('#ppa-pending-actuals').checkVisibility({checkVisibilityCSS:true,checkOpacity:true})&&!document.querySelector('#ppa-pending-actuals').closest('details:not([open])')");await set('#ppa-pending-actuals','require_actuals_v1');
 await click('#ppa-value-trade');await nativeReady();await first('ppa-detail-binding');
 await check('native inspection retains both fall-back hours and server price provenance',`${text('ppa-preview-rows')}.includes('Nov 2, 2031, 1:00 AM GMT-4')&&${text('ppa-preview-rows')}.includes('Nov 2, 2031, 1:00 AM GMT-5')&&document.querySelector('.ppa-schedule-evidence').textContent.includes('priceComponents')&&document.querySelector('#error').hidden`,text('ppa-error'));
 await evaluate("document.querySelector('#ppa-inspection').scrollIntoView()");await shot('ppa-inspection');await evaluate("document.querySelector('#ppa-preview-rows').scrollIntoView()");await shot('ppa-native-intervals');
 await click('#ppa-preview-rows .schedule-pivot-menu summary');await click('#ppa-preview-rows .schedule-pivot-apply');
 await wait("document.querySelector('#ppa-preview-rows .schedule-pivot-status').textContent.includes('Complete schedule')");
 await check('native PPA schedule pivot uses all source records and exposes filterable exact totals',"document.querySelector('#ppa-preview-rows .schedule-pivot-status').textContent.includes('50 source records')&&!!document.querySelector('#ppa-preview-rows .schedule-pivot-table input[type=search]')&&document.querySelector('#ppa-preview-rows .schedule-pivot-table').textContent.includes('MWh')");
 await click('#ppa-preview-rows .schedule-pivot-menu summary');
 await evaluate("document.querySelector('#ppa-preview-rows').closest('.dock-group')?.querySelector('.dock-maximize')?.click()");
 await evaluate("document.querySelector('#ppa-preview-rows').scrollIntoView({block:'start'})");
 await shot('ppa-schedule-pivot');
 await evaluate("document.querySelector('#ppa-preview-rows').closest('.dock-group')?.querySelector('.dock-maximize')?.click()");
 await click('#ppa-preview-rows .schedule-pivot-back');

 await click('#ppa-amend');await set('#ppa-coverage-from','2031-11-02T01:00');await set('#ppa-mw','60');await set('#ppa-component-1-price','50');await click('#ppa-preview');
 await check('ambiguous amendment time requires an explicit offset',`${text('error')}.includes('occurs twice')&&!document.querySelector('#ppa-coverage-from + select').hidden`,text('error'));
 await set('#ppa-coverage-from + select',await evaluate(`[...document.querySelector('#ppa-coverage-from + select').options].find(o=>o.value&&new Date(o.value).toISOString()==='2031-11-02T06:00:00.000Z').value`));await click('#ppa-preview');
 await check('amendment preview is explicitly replacement coverage, not a whole trade total',`${text('ppa-result-scope')}.includes('Replacement coverage')&&document.querySelector('#error').hidden`,text('error'));
 // An amendment that leaves two positions lists both, saved and pending, and each opens its own terms, by keyboard or pointer (D516).
 await evaluate(releaseProbeScript);
 await set('#ppa-reason','Synthetic forward amendment');await click('#ppa-confirm');
 await evaluate("window.__holdWorkspace=true;window.__noticeBefore=document.querySelector('#notice').textContent;document.querySelector('#ppa-submit').click()");
 await wait("typeof window.__releaseWorkspace==='function'&&document.body.getAttribute('aria-busy')==='false'",60000);
 const amendedRows="[...document.querySelectorAll('#blotter-facts-preview tr[data-booked]')]";
 await check('an amendment leaving two positions lists both as saved booked rows and asks for one to be chosen, with no details open',
  `${amendedRows}.length===2&&${amendedRows}.every(r=>r.cells[0].textContent.includes('Saved · revision 2')&&r.querySelector('button'))&&document.querySelector('#notice').textContent.includes('holds 2 positions: choose one among its booked rows')&&!document.querySelector('#position-details .side-panel-meta')`,
  "({rows:document.querySelector('#blotter-facts-preview')?.textContent,notice:document.querySelector('#notice').textContent})");
 await evaluate(`${amendedRows}[1].querySelector('button').focus()`);
 for(const type of ['keyDown','keyUp'])await command('Input.dispatchKeyEvent',{type,key:'Enter',code:'Enter',windowsVirtualKeyCode:13,...type==='keyDown'?{text:'\r'}:{}});
 await checkBookedTerms({check,wait});
 await check('Enter on a booked row opens that position, and its row is marked open',`${amendedRows}[1].getAttribute('aria-current')==='true'&&!${amendedRows}[0].hasAttribute('aria-current')`);
 await evaluate(`${amendedRows}[0].cells[2].click()`);await wait(`${amendedRows}[0].getAttribute('aria-current')==='true'&&document.body.getAttribute('aria-busy')==='false'`);
 await checkBookedTerms({check,wait});
 // A booking whose valuation fails stays saved, its rows not valued with the reason's code, and Retry values them (D516).
 await evaluate("window.__failWorkspace=true;window.__releaseWorkspace()");await wait(idle,60000);
 await check('a failed valuation keeps the saved rows apart from their unvalued cells, with the reason code and Retry',
  "(()=>{const rows=[...document.querySelectorAll('#blotter-facts-preview tr[data-booked]')],cells=rows.flatMap(r=>[...r.querySelectorAll('td[data-pending]')]);return rows.length>0&&rows.every(r=>r.cells[0].textContent.includes('Saved · revision 2'))&&cells.length===rows.length*2&&cells.every(c=>c.dataset.pending==='failed'&&c.textContent==='Valuation failed · synthetic_valuation_unavailable')&&!document.querySelector('#blotter-retry').hidden&&document.querySelector('#blotter-load-text').textContent.includes('(synthetic_valuation_unavailable)')&&document.querySelector('#desk-stale-note').textContent.startsWith('Totals at the previous knowledge cutoff')&&document.querySelector('#desk-stale-note').textContent.endsWith('the positions could not be valued.');})()",
  "({preview:document.querySelector('#blotter-facts-preview').textContent,status:document.querySelector('#blotter-load-text').textContent,note:document.querySelector('#desk-stale-note').textContent})");
 await click('#blotter-retry');await wait(idle,60000);await checkSwapped({check});await manageSaved();
 await check('amendment preserves prefix and replacement bindings with historical revision',"document.querySelectorAll('#ppa-bindings tbody tr').length===2&&document.querySelectorAll('#ppa-history tbody tr').length===3&&document.querySelector('#error').hidden",text('error'));
 await click('#ppa-terminate-open');await set('#ppa-termination-at','2031-11-02T03:00');await set('#ppa-termination-reason','Synthetic termination');await click('#ppa-terminate-review');await click('#ppa-termination-confirm');await click('#ppa-terminate',60000);await manageSaved();
 await check('termination retains original payments and prior revision bindings',`${text('ppa-trade-title')}.includes('revision 3')&&document.querySelectorAll('#ppa-history tbody tr').length===5&&${text('ppa-retained-terms')}.includes('day_of_following_month')&&document.querySelector('#error').hidden`,text('error'));
 await newContract('virtual_fixed_for_floating');await check('virtual booking draft matches independent cash-only 2500 oracle',`${text('ppa-measures')}.includes('2,500.000')&&document.querySelector('#error').hidden`,text('ppa-error'));
 await first('ppa-price-side');await set('#ppa-price-measure','CompletePv');await set('#ppa-price-decimals','2');await set('#ppa-price-rounding','half_even_v1');await click('#ppa-price-draft');
 await check('virtual model pricing has contractual cash and no physical value',"!document.querySelector('#ppa-pricing').hidden&&document.querySelector('#ppa-pricing').textContent.includes('165/4')&&document.querySelector('#ppa-pricing').textContent.includes('No finite plot coordinates')&&document.querySelector('#error').hidden",text('ppa-error'));await click('#ppa-preview');await nativeReady();
 await check('virtual draft exposes server price provenance before booking',`!document.querySelector('#ppa-preview-detail').hidden&&document.querySelector('.ppa-schedule-evidence').textContent.includes('priceComponents')&&${text('ppa-preview-rows')}.includes('MWh')`,text('ppa-error'));await set('#ppa-reason','Synthetic browser virtual booking');await click('#ppa-confirm');
 // Lose only the first successful reply. The operation has committed; its retry must retain identity.
 await evaluate("window.ppaOriginalFetch=window.fetch;window.ppaWrites=[];window.fetch=async(...args)=>{const path=String(args[0]);if(path.endsWith('/ppa/book')){window.ppaWrites.push(JSON.parse(args[1].body));const response=await window.ppaOriginalFetch(...args);if(window.ppaWrites.length===1&&response.ok)throw Error('Synthetic lost reply');return response;}return window.ppaOriginalFetch(...args);}");
 await click('#ppa-submit',60000);await check('uncertain booking keeps the original immutable request',"!document.querySelector('#ppa-pending').hidden&&document.querySelector('#ppa-submit').disabled&&window.ppaWrites.length===1");const sent=await evaluate('window.ppaWrites[0]');
 // The panel holds the unconfirmed request, so a page the person has used asks before it unloads; they leave, and the request stays.
 await reloadPageLeaving({command,evaluate,wait});await wait("document.querySelectorAll('.curve-button').length>0&&"+idle);await captureFrames();await openPpaBookings({click,wait,evaluate});await chooseFrame(fixture.baseFrameAt);
 await check('reload retains only the current actor’s original pending operation',`!document.querySelector('#ppa-pending').hidden&&${text('ppa-pending-body')}.includes('${sent.operationId}')&&document.querySelector('#ppa-new').disabled`);
 await evaluate("window.ppaOriginalFetch=window.fetch;window.ppaWrites=[];window.fetch=async(...args)=>{if(String(args[0]).endsWith('/ppa/book'))window.ppaWrites.push(JSON.parse(args[1].body));return window.ppaOriginalFetch(...args);}");await click('#ppa-retry',60000);await manageSaved();
 await check('retry after reload recovers one operation identity and unchanged economics',`window.ppaWrites.length===1&&JSON.stringify(window.ppaWrites[0])===${JSON.stringify(JSON.stringify(sent))}&&document.querySelector('#ppa-pending').hidden&&document.querySelector('#error').hidden`,text('error'));await evaluate('window.fetch=window.ppaOriginalFetch');
 // Compose a third supported side through the visible + control, then book and reopen it.
 await newContract('fixed_physical');await click('[data-add-role=fixed_charge]');
 await check('adding an optional PPA side invalidates the old preview and prevents duplicates',"document.querySelector('#ppa-result').hidden&&document.querySelector('#ppa-submit').disabled&&document.querySelectorAll('#ppa-components [data-role=fixed_charge]').length===1&&!document.querySelector('[data-add-role=fixed_charge]')");
 await click('#ppa-components [data-role=fixed_charge] > button');
 await check('removing an optional PPA side restores its plus control',"!!document.querySelector('[data-add-role=fixed_charge]')&&document.querySelectorAll('#ppa-components [data-role=fixed_charge]').length===0");
 await click('[data-add-role=fixed_charge]');await set('#ppa-component-3-coefficient','-1');await payment(3);
 await fill({'ppa-component-3-price-kind':'flat','ppa-component-3-price-quantity':'test_power_quantity','ppa-component-3-multiplier':'1','ppa-component-3-price':'0.25'});
 await chooseCalendars({evaluate,set,wait},'#ppa-components [data-role=fixed_charge]','synthetic_eastern_holidays');await click('#ppa-preview');
 await check('three-side PPA preview deducts the independent 500 charge from 2500',"[...document.querySelectorAll('#ppa-measures tbody tr')].slice(0,2).every(r=>r.lastElementChild.textContent==='2,000.000')&&document.querySelector('#error').hidden",text('error'));
 await evaluate("document.querySelector('#ppa-components').scrollIntoView({block:'start'})");await shot('ppa-three-side-entry');
 // Values that arrive while a dialog is open wait, the booked row pending and saying why, until it closes (D516).
 await evaluate(releaseProbeScript);const threeSidePrior=await evaluate(headerCutoff);
 await set('#ppa-reason','Synthetic three-side PPA booking');await click('#ppa-confirm');
 await evaluate("window.__holdWorkspace=true;document.querySelector('#ppa-submit').click()");
 await wait("typeof window.__releaseWorkspace==='function'&&document.body.getAttribute('aria-busy')==='false'",60000);
 await checkReleased({check,wait,evaluate},{prior:threeSidePrior});
 await evaluate("document.querySelector('#profile-open').click()");await wait("document.querySelector('#profile-dialog').open&&document.body.getAttribute('aria-busy')==='false'");
 await evaluate('window.__releaseWorkspace()');await wait("document.querySelector('#blotter-load-text').textContent.startsWith('Values waiting')");
 await check('values that wait leave the booked row pending and say why',
  "document.querySelector('#futures-page').dataset.pricingState==='pending'&&[...document.querySelectorAll('#blotter-facts-preview tr[data-booked] td[data-pending]')].every(c=>c.dataset.pending==='waiting'&&c.textContent==='Values waiting')&&document.querySelector('#blotter-load-text').textContent.includes('dialog')&&document.querySelector('#desk-stale-note').textContent.endsWith('the new values wait.')");
 await evaluate("document.querySelector('#profile-dialog').close()");await wait(idle,60000);await checkSwapped({check});await manageSaved();
 await check('booked optional PPA side retains its exact role, direction and delivery quantity link',"(()=>{const m=window.ppaEditor.instruments[0].terms.memberships,s=m.find(s=>s.role==='fixed_charge');return document.querySelector('#ppa-retained-terms').textContent.includes('Memberships:')&&document.querySelector('#ppa-retained-terms').textContent.includes('Fixed Charge')&&m.length===3&&s.ordinal===0&&s.coefficient==='-1'&&s.side.quantity.kind==='slots'&&JSON.stringify(s.side.quantity.slots)==='[{\"role\":\"energy_delivery\",\"ordinal\":0}]';})()",text('ppa-retained-terms'));
 await click('#ppa-draft');await check('unbooked PPA pricing mode has no booking control',"document.querySelector('#ppa-submit').hidden&&document.querySelector('#ppa-submit').disabled&&document.querySelector('#ppa-confirm').closest('label').hidden");
 await set('#ppa-book-filter','d1000000-0000-0000-0000-000000000002');await click('#ppa-list');
 await check('PPA blotter lists retained trades and distinguishes unvalued amounts',`${text('ppa-blotter')}.includes('${physical}')&&${text('ppa-blotter')}.includes('Not valued')&&${text('ppa-directory-note')}.includes('complete selected book scope')`,text('error'));
 await set('#ppa-pending-actuals','require_actuals_v1');await set('#ppa-book-filter',fixture.independentSources.bookId);await click('#ppa-list');await click(`[data-trade="${fixture.independentSources.tradeId}"]`);const retained=await evaluate("window.ppaEditor.instruments[0].terms");await first('ppa-detail-binding');await click('#ppa-amend');await set('#ppa-mw','60');await click('#ppa-preview');
 await check('MW-only amendment preserves profile, independent certificate source and exact slot links',`document.querySelector('#error').hidden&&${text('ppa-reviewed')}.includes('Terms (record):')&&JSON.stringify(window.ppaValidatedTerms.memberships.map(m=>m.side.quantity))===${JSON.stringify(JSON.stringify(retained.memberships.map(m=>m.side.quantity)))}&&JSON.stringify(window.ppaValidatedTerms.normalizationAssets)===${JSON.stringify(JSON.stringify(retained.normalizationAssets))}`,text('ppa-error'));
 await set('#ppa-reason','Synthetic independent-source retention');await click('#ppa-confirm');await click('#ppa-submit',60000);await manageSaved();await check('independent-source amendment retains the same instrument with changed external MW',`${text('ppa-trade-title')}.includes('revision 2')&&window.ppaEditor.instruments.length===1&&${text('ppa-bindings')}.includes('60')&&document.querySelector('#error').hidden`,text('error'));
 await chooseFrame(fixture.overdue.frameAt);await set('#ppa-pending-actuals','estimate_until_actual_v1');await set('#ppa-book-filter',fixture.overdue.bookId);await click('#ppa-list');await click(`[data-trade="${fixture.overdue.tradeId}"]`);await click('#ppa-value-trade');
 await check('retained certificates and overdue known/estimated cash remain separate',`${text('ppa-measures')}.includes('200')&&${text('ppa-measures')}.includes('Unavailable')&&[...document.querySelectorAll('#ppa-measures tbody tr')].slice(2).every(r=>r.textContent.includes('-860'))&&${text('ppa-breakdown')}.includes('Held')&&document.querySelector('#error').hidden`,text('ppa-error'));
 await evaluate("document.querySelector('#ppa-result').scrollIntoView()");await shot('ppa-overdue');
 await nativeReady();
 await check('all native months load without month selectors',"!document.querySelector('#ppa-detail-month')&&!document.querySelector('#ppa-preview-month')&&document.querySelector('#ppa-preview-rows [role=status]').textContent.includes('Complete')&&!!document.querySelector('#ppa-preview-rows input[type=search]')");
 await set('#ppa-pending-actuals','require_actuals_v1');
 await check('changing valuation policy clears all old rows and provenance',"document.querySelector('#ppa-preview-rows').children.length===0&&document.querySelector('#ppa-result').hidden");
 await chooseFrame(fixture.baseFrameAt);await set('#ppa-pending-actuals','require_actuals_v1');await set('#ppa-book-filter',fixture.mixedBookIds[0]);await click('#ppa-list');await click('#ppa-book-value');
 await check('mixed revision book refuses the whole operation with exact affected bindings',`${text('ppa-error')}.includes('market-data version different')&&${text('ppa-error')}.includes('reference-data version different')&&!${text('ppa-error')}.includes('ppa_definition_revision')&&window.ppaRefusal.affectedBindings.every(b=>${text('ppa-error')}.includes(b.tradeReference??b.tradeId))&&document.querySelector('#ppa-result').hidden`,text('ppa-error'));
 await evaluate("document.querySelector('#ppa-error').scrollIntoView()");await shot('ppa-revision-refusal');
 await set('#ppa-book-filter',fixture.overdue.bookId);await chooseFrame(fixture.overdue.frameAt);await set('#ppa-pending-actuals','estimate_until_actual_v1');await set('#ppa-book-filter',fixture.overdue.bookId);await click('#ppa-list');await click(`[data-trade="${fixture.overdue.tradeId}"]`);await click('#ppa-value-trade');
 await command('Emulation.setDeviceMetricsOverride',{width:390,height:844,deviceScaleFactor:1,mobile:true});await check('PPA blotter and inspection fit a 390 px phone',fitsWidth,"[...document.querySelectorAll('body *')].filter(e=>e.getClientRects().length&&e.getBoundingClientRect().right>document.documentElement.clientWidth+1).slice(0,8).map(e=>e.id)");await evaluate("document.querySelector('#ppa-result').scrollIntoView()");await check('all four primary measures remain visible without horizontal scrolling at 390 px',"document.querySelector('#ppa-measures').scrollWidth<=document.querySelector('#ppa-measures').clientWidth+1");await shot('ppa-mobile');await command('Emulation.clearDeviceMetricsOverride');
 await click('#ppa-latest');await check('current-knowledge refresh clears previous priced rows and retained history',"document.querySelector('#ppa-blotter').children.length===0&&document.querySelector('#ppa-history').textContent===''&&document.querySelector('#ppa-inspection').hidden&&document.querySelector('#ppa-result').hidden");await click('#ppa-list');await click(`[data-trade="${fixture.overdue.tradeId}"]`);await click('#ppa-value-trade');
 const authority=await sideSession(url),trader=(await authority.call('admin')).members.find(m=>m.login==='trader');const revoked=await authority.replaceRoles(trader,[]);
 try{await click('#ppa-value-trade');await check('current authorization denial clears retained values, pins and party choices',"document.querySelector('#ppa-inspection').hidden&&document.querySelector('#ppa-result').hidden&&document.querySelector('#ppa-blotter').children.length===0&&document.querySelector('#ppa-retained-terms').textContent===''&&document.querySelector('#ppa-entity').options.length===0",text('error'));}
 finally{await authority.replaceRoles(revoked,trader.roles);}
 // A frame selection that fails removes the page's authoring choices and retained evidence.
 await openPpaBookings({click,wait,evaluate});await captureFrames();await chooseFrame(fixture.overdue.frameAt);await set('#ppa-pending-actuals','estimate_until_actual_v1');await set('#ppa-book-filter',fixture.overdue.bookId);await click('#ppa-list');await click(`[data-trade="${fixture.overdue.tradeId}"]`);
 const other=await evaluate(`window.ppaFrames.find(f=>new Date(f.at).getTime()!==new Date(${JSON.stringify(fixture.overdue.frameAt)}).getTime()&&!f.ppaBundle).id`);
 await evaluate("window.ppaOriginalFetch=window.fetch;window.fetch=async(...args)=>String(args[0]).endsWith('/ppa/catalog')?new Response(JSON.stringify({code:'synthetic_catalog_unavailable',message:'Synthetic unavailable selection'}),{status:503,headers:{'Content-Type':'application/json'}}):window.ppaOriginalFetch(...args)");await set('#ppa-frame',other);await wait(idle);
 await check('a failed frame selection removes old authoring choices and retained evidence',"document.querySelector('#ppa-entity').options.length===0&&document.querySelector('#ppa-inspection').hidden&&document.querySelector('#ppa-new').disabled&&document.querySelector('#ppa-pins').textContent===''");await evaluate('window.fetch=window.ppaOriginalFetch');
 // PPA bookings has no sidebar entry; a reader who cannot book reads PPAs in the Blotter, whose New trade is closed to them.
 await persona('risk');await wait("document.querySelector('#page-title').textContent==='Blotter'&&"+idle);
 await check('a reader who cannot book has no sidebar entry or New trade to PPA bookings',"!document.querySelector('#nav-ppa')&&document.querySelector('#futures-new').disabled");
 await persona('viewer');await check('identity change removes cached PPA records and the sidebar\'s saved views',"document.querySelector('#nav-blotter-views').children.length===0&&document.querySelector('#ppa-retained-terms').textContent===''&&document.querySelector('#ppa-blotter').children.length===0");
 await click('#nav-market');await check('ordinary enlarged-fixture market navigation remains usable',"!document.querySelector('#market-page').hidden&&document.querySelectorAll('.curve-button').length>0&&document.querySelector('#error').hidden",text('error'));
 await check('no uncaught browser errors',JSON.stringify(errors)+'.length===0');
}
