import {mkdtemp,copyFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join,dirname} from 'node:path';
import {chooseCalendars} from './side-calendars.mjs';
import {newTrade} from './new-trade.mjs';
import {openPhysicalTrade,openTradeDeliveries,selectDeliveryFrame} from './physical-operations-grid.mjs';
import {openRecord} from './operation-records.mjs';

// The runner publishes the synthetic maintained delivery mapping through its
// authorized setup operations before opening this ordinary application page.
export async function run(actions){
 const {command,evaluate,wait,click,set,submit,persona,check,shot,idle,fitsWidth,url}=actions;
 await command('Emulation.setDeviceMetricsOverride',{width:1440,height:1000,deviceScaleFactor:1,mobile:false});
 await command('Page.navigate',{url:url+'/'});await wait("document.querySelectorAll('.curve-button').length>0&&"+idle);await persona('trader');
 await selectDeliveryFrame(actions,'2020-12-18');await click('#nav-futures');await wait(idle);await newTrade(actions,'crude');
 await wait("document.querySelector('#crude-commodity').options.length>1&&"+idle);
 for(const id of ['crude-book','crude-entity','crude-party'])await set('#'+id,await evaluate(`document.querySelector('#${id}').options[1].value`));
 for(const [field,value] of [['commodity','synthetic_crude'],['grade','synthetic_delivery_grade'],['facility','test_facility_a'],['custodyPoint','test_delivery_point_a'],['quantityCode','synthetic_crude_quantity'],['clock','test_utc'],['profile','physical_crude_monthly_assessment_v1']])await set('#crude-'+field,value);
 const local=instant=>evaluate(`(async()=>{const {localTimeValue}=await import('/user-time.js');return localTimeValue(${JSON.stringify(instant)},document.querySelector('.crude-zone').textContent,true);})()`);
 await set('#crude-from',await local('2021-01-01T00:00:00Z'));await set('#crude-to',await local('2021-02-01T00:00:00Z'));
 await wait("document.querySelector('#crude-assignment').value!==''&&document.querySelector('#crude-assessment-fields [name=actual]').options.length>1");
 for(const [field,value] of [['direction','receive'],['cash-direction','pay'],['quantity','1000'],['payment','2021-02-05'],['fee-mode','none']])await set('#crude-'+field,value);
 await chooseCalendars(actions,'#crude-form','test_utc_every_day');
 const assessment='#crude-assessment-fields';
 for(const [field,value] of [['pricingMonth','2021-01-01'],['publicationTime','12:00'],['differential','2'],['provisionalPrice','75'],['provisionalDueAt','2021-02-02']])await set(`${assessment} [name=${field}]`,value);
 await set(`${assessment} [name=clock]`,await evaluate(`JSON.stringify([...document.querySelector('${assessment} [name=clock]').options].filter(o=>o.value).map(o=>JSON.parse(o.value)).find(r=>r.code==='test_utc'))`));
 const source=async(name,curve)=>set(`${assessment} [name=${name}]`,await evaluate(`[...document.querySelector('${assessment} [name=${name}]').options].find(o=>o.value&&JSON.parse(o.value)[0]===${JSON.stringify(curve)}).value`));
 await source('actual','synthetic_crude_assessment');await click(`${assessment} [data-action=dates]`);await wait(`${idle}&&document.querySelectorAll('${assessment} select[data-day]').length===31`);
 await source('bulkForecast','synthetic_crude_forecast');await click(`${assessment} [data-action=apply]`);
 await submit('#crude-form');await wait(idle);
 await check('indexed ticket reviews exact maintained delivery, calendar and independent forecast inputs',"!document.querySelector('#crude-book-submit').disabled&&document.querySelector('#crude-total').textContent.includes('-2,000.000 USD')", "({error:document.querySelector('#error').textContent,result:document.querySelector('#crude-total').textContent})");
 await evaluate(`{const original=window.fetch;window.indexedWrites=[];window.fetch=async(...args)=>{const response=await original(...args);const path=String(args[0]);if(response.ok&&(path.endsWith('/crude/book')||['receipt','determination','document','payment'].some(kind=>path.endsWith('/crude/indexed/'+kind))))window.indexedWrites.push({path,body:JSON.parse(args[1].body),result:await response.clone().json()});return response;};}`);
 await click('#crude-book-submit');await wait("window.indexedWrites.some(c=>c.path.endsWith('/crude/book'))&&"+idle);
 const trade=await evaluate("window.indexedWrites.find(c=>c.path.endsWith('/crude/book')).result.tradeId");
 await selectDeliveryFrame(actions,'2021-01-15T08:');await openTradeDeliveries(actions,'crude');await wait(idle);await openPhysicalTrade(actions,trade);
 await click('#physical-operations-tabs-delivery');await wait("!document.querySelector('#crude-indexed-operations').hidden&&"+idle);
 const ops='#crude-indexed-operations',field=name=>`${ops} [name=${name}]`;
 await set(field('businessDate'),'2021-01-31');await submit(`${ops} [data-read]`);await wait(`${idle}&&!document.querySelector('${ops} [data-command]').hidden`);
 async function operation(kind,fields){
  await set(field('kind'),kind);await set(field('businessKey'),'synthetic_browser_'+kind);await set(field('effectiveAt'),await local('2021-01-15T12:00:00Z'));await set(field('evidence'),'Synthetic custody certificate');
  for(const [name,value] of Object.entries(fields))await set(field(name),value);
  if(kind==='receipt')await click(field('title'));
  await submit(`${ops} [data-command]`);await wait(idle);
  await check('native indexed '+kind+' is reviewed before recording',`!document.querySelector('${ops} [data-record]').disabled`,"document.querySelector('#error').textContent");
  await click(`${ops} [data-record]`);await wait(`window.indexedWrites.some(c=>c.path.endsWith('/crude/indexed/${kind}'))&&${idle}`);
  return evaluate(`window.indexedWrites.find(c=>c.path.endsWith('/crude/indexed/${kind}')).result.eventId`);
 }
 const receipt=await operation('receipt',{quantity:'400'});
 const determination=await operation('determination',{receipt,stage:'provisional',dueAt:'2021-02-02'});
 await operation('document',{determinations:determination});
 await operation('payment',{obligation:determination,amount:'-30000'});
 await check('indexed operating cash preserves partial owned inventory and the original external payment',`document.querySelector('${ops} [data-ledger]').textContent.includes('400')&&document.querySelector('${ops} [data-ledger]').textContent.includes('600')&&document.querySelector('${ops} [data-ledger]').textContent.includes('-30000')`);
 await check('indexed ticket and receipt cash fit the desktop viewport',fitsWidth);
 await click('#nav-facilities-crude');await wait(idle);
 await set('#date-context-on','2021-01-31');await wait(idle);await click('#use-business-date-current');await wait(idle);
 await openRecord({wait,click},'delivery-workbench-crude',trade);
 await wait(`${idle}&&!document.querySelector('#crude-delivery-workspace [data-indexed-crude]').hidden`);
 await check('Scheduling shows the same owned receipts, issued consideration and external cash',"document.querySelector('#crude-delivery-workspace [data-indexed-crude]').textContent.includes('600')&&document.querySelector('#crude-delivery-workspace [data-indexed-crude]').textContent.includes('-30000')&&document.querySelector('#crude-delivery-workspace [data-native-delivery]').textContent==='Open indexed receipts and cash'");
 await check('indexed Scheduling fits the desktop viewport',fitsWidth);
 // Working-data reads need no financial close. Select a close explicitly before
 // opening its exact trade revision; the link must replace the panel's remembered
 // January 31 operating date with the January 15 date now shown in Scheduling.
 await selectDeliveryFrame(actions,'2021-01-15T08:');
 await openRecord({wait,click},'delivery-workbench-crude',trade);await wait(`${idle}&&!document.querySelector('#crude-delivery-workspace [data-native-delivery]').disabled`);
 const artifacts=await mkdtemp(join(tmpdir(),'openetrm-indexed-scheduling-'));console.log('INDEXED_SCHEDULING_VISUAL_ARTIFACTS='+artifacts);
 await shot('indexed-scheduling');await copyFile(join(dirname(process.argv[2]),'indexed-scheduling.png'),join(artifacts,'indexed-scheduling.png'));
 await click('#crude-delivery-workspace [data-native-delivery]');
 await wait(`${idle}&&!document.querySelector('${ops}').hidden&&!document.querySelector('${ops} [data-command]').hidden`);
 await check('Scheduling opens the exact trade with its selected operating date and cash',`document.querySelector('${field('businessDate')}').value==='2021-01-15'&&document.querySelector('${ops} [data-ledger]').textContent.includes('-30000')`);

}
