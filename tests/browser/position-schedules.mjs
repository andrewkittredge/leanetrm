import {blotterAt,decemberClose} from './gas-ticket.mjs';
// The rows of a position's Side schedules shown in its grid: those whose key starts with a prefix, such as a Side's `<slot>|`.
export const scheduleRows=(host,prefix)=>`[...document.querySelectorAll(${JSON.stringify(host+' .side-schedule-inspection .inspection-rows .tabulator-tableholder .tabulator-row')})].filter(r=>r.dataset.rowKey?.startsWith(${JSON.stringify(prefix)}))`;
// The drawn rows of a position's Side schedules as the texts of the cells under the given column titles, row by row; none before the
// schedules are shown.
export const scheduleCells=(host,titles)=>`(()=>{const grid=document.querySelector(${JSON.stringify(host+' .side-schedule-inspection .inspection-rows')});if(!grid)return [];
 const fields=${JSON.stringify(titles)}.map(t=>[...grid.querySelectorAll('.tabulator-col')].find(c=>c.querySelector('.tabulator-col-title')?.textContent===t)?.getAttribute('tabulator-field'));
 return [...grid.querySelectorAll('.tabulator-tableholder .tabulator-row')].map(r=>fields.map(f=>r.querySelector('.tabulator-cell[tabulator-field="'+f+'"]')?.textContent??null));})()`;
// Filters a position's Side schedule rows by the grid's own search, as a person would; an empty text clears it.
export const filterSchedule=(host,text)=>`(()=>{const search=document.querySelector(${JSON.stringify(host+' .side-schedule-inspection .inspection-rows .table-search')});
 search.value=${JSON.stringify(text)};search.dispatchEvent(new Event('input',{bubbles:true}));return true;})()`;
// Waits until a position's Side schedules have read every Side, then brings a Side's rows into view on whichever page of the grid holds
// them: those of one delivery window when it names one, opened from its month row.
export async function inspectPositionSide({evaluate,wait},slot,{host='#position-details-view',deliveryWindow}={}){
 const root=host+' .side-schedule-inspection',status=JSON.stringify(root+' [role=status]'),grid=JSON.stringify(root+' .inspection-rows');
 const settled=`/^[\\d,]+ (of [\\d,]+ )?(rows|delivery windows)/.test(document.querySelector(${status})?.textContent??'')`;
 const fail=async error=>{throw Error(error.message+' · '+await evaluate(`document.querySelector(${status})?.textContent`),{cause:error});};
 // Turns the grid's pages from the first until a row with the key prefix is drawn.
 const show=prefix=>wait(`(()=>{if(${scheduleRows(host,prefix)}.length)return true;const pages=document.querySelector(${grid})?.querySelector('.tabulator-paginator');
  const next=pages?.querySelector('[data-page="next"]');if(next&&!next.disabled)next.click();return false;})()`,30000);
 await wait(settled,60000).catch(fail);
 await evaluate(`document.querySelector(${grid})?.querySelector('.tabulator-paginator [data-page="first"]')?.click()`);
 if(deliveryWindow===undefined){await show(`${slot}|`).catch(fail);return;}
 const month=`${slot}|${deliveryWindow}`;
 await show(month).catch(fail);
 await evaluate(`${scheduleRows(host,month)}[0].querySelector('.tabulator-data-tree-control')?.click()`);
 await wait(`${settled}&&!document.querySelector(${status}).textContent.startsWith('Reading')&&${scheduleRows(host,month+'|')}.length>0`,60000).catch(fail);
}

export async function run(actions){
 const {command,evaluate,wait,click,set,persona,check,shot,idle,url}=actions;
 await command('Page.enable');await command('Runtime.enable');
 await command('Emulation.setDeviceMetricsOverride',{width:1440,height:1100,deviceScaleFactor:1,mobile:false});
 await command('Page.navigate',{url});await wait(idle);await persona('trader');
 await blotterAt(actions,await decemberClose(evaluate));
 await wait("document.querySelector('#futures-page').dataset.pricingState==='complete'&&"+idle);
 await evaluate("document.querySelector('#desk-positions .desk-pill-swap').closest('.tabulator-row').click()");
 await wait("!!document.querySelector('#position-details-view .side-terms-list')");
 await check('position details show retained terms without a Curve tab or curve plot',"[...document.querySelectorAll('#position-details-tabs [role=tab]')].map(n=>n.textContent).join()==='Terms,Side schedules,Risk,History'&&!document.querySelector('#position-details-view .chart')");
 await click('#position-details-tabs-schedules');
 for(const slot of [0,1]){
  await inspectPositionSide({evaluate,wait,set},slot);
  await check('each native Side renders quantity, price, DF, signed cash and PV through the shared inspector',`(()=>{const grid=document.querySelector('#position-details-view .inspection-rows');return ['Side','Quantity','Price','DF','Amount','PV','Delivery'].every(label=>[...grid.querySelectorAll('.tabulator-col-title')].some(h=>h.textContent===label))&&${scheduleRows('#position-details-view',slot+'|')}.length>0&&!document.querySelector('#position-details-tabs-curve')&&document.querySelector('#error').hidden;})()`,"document.querySelector('#position-details-view').innerText");
 }
 await click('#position-details-view .inspection-calculation');await wait("!!document.querySelector('#position-details-view .inspection-steps tbody tr')");
 await check('calculation detail retains averaging weights and native source inputs',"document.querySelector('#position-details-view .inspection-steps').textContent.toLowerCase().includes('weight')&&document.querySelector('#position-details-view .inspection-steps').textContent.includes('Inputs')");
 await evaluate("document.querySelector('#blotter-pane-details').closest('.dock-group').querySelector('.dock-maximize').click()");
 await shot('position-side-schedules');
 await command('Emulation.setDeviceMetricsOverride',{width:390,height:844,deviceScaleFactor:1,mobile:false});
 await wait("document.documentElement.scrollWidth<=document.documentElement.clientWidth+1");
 await check('side schedules fit the narrow detail pane while their tables scroll inside it',"document.documentElement.scrollWidth<=document.documentElement.clientWidth+1&&document.querySelector('#position-details-tabs-schedules').getAttribute('aria-selected')==='true'");
}
