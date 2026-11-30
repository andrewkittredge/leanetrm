import {mkdtemp,writeFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {newTrade} from './new-trade.mjs';
import {chooseCalendars} from './side-calendars.mjs';
import {openPhysicalTrade,openTradeDeliveries,selectDeliveryFrame} from './physical-operations-grid.mjs';

export async function run(a){
 const {command,evaluate,wait,click,set,submit,persona,check,idle,url,fitsWidth}=a;
 const ready=idle+"&&!document.querySelector('#physical-operations-refresh').disabled";
 await command('Emulation.setDeviceMetricsOverride',{width:1440,height:1000,deviceScaleFactor:1,mobile:false});
 await command('Page.navigate',{url});await wait("document.querySelectorAll('.curve-button').length>0&&"+idle);await persona('trader');
 await selectDeliveryFrame(a,'2020-12-18');await click('#nav-futures');await wait(idle);await newTrade(a,'lng');
 for(const key of ['book','entity','party'])await set('#lng-'+key,await evaluate(`document.querySelector('#lng-${key}').options[1].value`));
 for(const [key,value] of [['commodity','synthetic_lng'],['product','synthetic_lng_product'],['loadFacility','synthetic_lng_load_terminal'],['loadCustody','synthetic_lng_load_custody'],['dischargeFacility','synthetic_lng_discharge_terminal'],['dischargeCustody','synthetic_lng_discharge_custody'],['energyQuantityCode','synthetic_lng_energy'],['clock','test_utc'],['profile','fixed_certified_cargo_cash_v1'],['quantityCode','synthetic_lng_mass'],['quantityUnit','metric_tonne'],['edition','incoterms_2020'],['rule','incoterms_2020_cif'],['namedPlace','synthetic_lng_named_port'],['direction','receive'],['considerationDirection','pay'],['loadFrom','2021-01-03T00:00'],['loadTo','2021-01-04T00:00'],['dischargeFrom','2021-01-14T00:00'],['dischargeTo','2021-01-15T00:00'],['paymentAt','2021-02-01'],['quantity','980'],['fixedPrice','10']])await set('#lng-'+key,value);
 await check('certified LNG requires independent stage, clauses and fee elections',"!document.querySelector('#lng-certified-contract').hidden&&['billableStage','titleClause','riskClause','feeChoice'].every(k=>document.querySelector('#lng-'+k).value==='')");
 for(const [key,value] of [['billableStage','discharge'],['titleClause','discharge'],['riskClause','load'],['quantityPolicy','full_cargo_certified_energy_v1'],['duePolicy','explicit_due_instant_v1'],['correctionDuePolicy','explicit_per_determination_v1'],['roundingPolicy','currency_minor_units_to_even_v1'],['feeChoice','both'],['freightStage','discharge'],['freightBasis','fixed_per_cargo'],['freightDirection','pay'],['freightAmount','20000'],['freightAt','2021-02-01'],['handlingStage','discharge'],['handlingBasis','certified_energy'],['handlingDirection','pay'],['handlingAmount','0.1'],['handlingAt','2021-02-01']])await set('#lng-'+key,value);
 await click('input[name=lng-conversion][value=factor]');await set('#lng-conversionCode','synthetic_lng_factor');await chooseCalendars(a,'#lng-form','test_utc_every_day');
 await submit('#lng-form');await wait(idle);await check('cargo preview retains four independent Sides and exact fixed freight',"!document.querySelector('#lng-book-submit').disabled&&document.querySelectorAll('#lng-sides tbody tr').length===4&&document.querySelector('#lng-total').textContent.includes('24100')","({error:document.querySelector('#error').textContent,invalid:[...document.querySelectorAll('#lng-form :invalid')].map(n=>n.id),total:document.querySelector('#lng-total').textContent})");
 await evaluate(`{const original=window.fetch;window.lngWrites=[];window.fetch=async(...args)=>{const response=await original(...args);const path=String(args[0]);if(response.ok&&(path.endsWith('/lng/book')||['certificate','determination','document','payment'].some(kind=>path.endsWith('/lng/cash/'+kind)))){window.lngWrites.push({path,body:JSON.parse(args[1].body),result:await response.clone().json()});if(window.loseLngReply&&path.endsWith('/lng/cash/payment')){window.loseLngReply=false;throw new TypeError('Synthetic lost payment reply');}}return response;};}`);
 await click('#lng-book-submit');await wait("window.lngWrites.some(c=>c.path.endsWith('/lng/book'))&&"+idle);
 const trade=await evaluate("window.lngWrites.find(c=>c.path.endsWith('/lng/book')).result.tradeId");
 await selectDeliveryFrame(a,'2021-01-15T08:');await openTradeDeliveries(a,'lng');await wait(ready);await openPhysicalTrade(a,trade);await click('#physical-operations-tabs-delivery');await wait("!document.querySelector('#lng-cash-operations').hidden&&"+ready);
 const ops='#lng-cash-operations',field=name=>`${ops} [name=${name}]`;let day='2021-01-16',sequence=0;
 async function read(){await wait(ready);await set(field('businessDate'),day);await submit(`${ops} [data-read]`);await wait(`${ready}&&!document.querySelector('${ops} [data-command]').hidden`);}
 await read();
 async function operate(kind,fields,lost=false){
  await set(field('kind'),kind);await set(field('businessKey'),'synthetic_lng_browser_'+(++sequence));await set(field('effectiveAt'),day+'T15:00');await set(field('evidence'),'Synthetic browser cargo evidence');
  for(const [name,value] of Object.entries(fields)){if(name==='allocations'){for(const [id,amount] of value)await set(`${ops} [data-allocation="${id}"]`,amount);}else await set(field(name),value);}
  await submit(`${ops} [data-command]`);await wait(idle);await check('LNG '+kind+' previews before immutable recording',`!document.querySelector('${ops} [data-record]').disabled`,`({error:document.querySelector('#error').textContent,invalid:[...document.querySelectorAll('${ops} [data-command] :invalid')].map(n=>n.name||n.getAttribute('aria-label'))})`);
  const count=await evaluate('window.lngWrites.length');if(lost)await evaluate('window.loseLngReply=true');await click(`${ops} [data-record]`);await wait(`window.lngWrites.length>${count}&&${idle}`);
  if(lost){await check('uncertain LNG payment retains its original command',"!document.querySelector('#physical-operations-pending').hidden");await click('#physical-operations-retry');await wait(`document.querySelector('#physical-operations-pending').hidden&&${idle}`);await check('LNG payment retry reuses the exact identity and first outcome',"(()=>{const rows=window.lngWrites.slice(-2);return JSON.stringify(rows[0].body)===JSON.stringify(rows[1].body)&&JSON.stringify(rows[0].result)===JSON.stringify(rows[1].result);})()");}
  return evaluate(`window.lngWrites.filter(c=>c.path.endsWith('/lng/cash/${kind}')).at(-1).result.eventId`);
 }
 const cert=(stage,quantity,previous='none')=>({stage,previous,quantitySpec:JSON.stringify([stage==='load'?'synthetic_lng_energy':'synthetic_lng_mass',stage==='load'?null:'synthetic_lng_factor']),quantity,quality:'conforming',qualityEvidence:'Synthetic quality certificate',completedAt:stage==='load'?'2021-01-05T00:00':'2021-01-15T18:00'});
 await operate('certificate',cert('load','50000'));const discharge=await operate('certificate',cert('discharge','980'));
 await check('Delivery preserves different load and discharge certificates',`document.querySelector('${ops} [data-ledger]').textContent.includes('50000')&&document.querySelector('${ops} [data-ledger]').textContent.includes('49000')`);
 const shots=await mkdtemp(join(tmpdir(),'openetrm-lng-cash-'));async function screenshot(name){const shot=await command('Page.captureScreenshot',{format:'png',captureBeyondViewport:false});await writeFile(join(shots,name+'.png'),Buffer.from(shot.data,'base64'));}
 await evaluate(`document.querySelector('${ops}').scrollIntoView()`);await screenshot('delivery');
 await click('#physical-operations-tabs-cash');await wait(`${ready}&&!document.querySelector('${ops} [data-command]').hidden`);
 const originals=[];
 for(const [slot,amount] of [['1','-490000'],['2','-20000'],['3','-4900']]){
  const cash=await operate('determination',{slot,certificate:discharge,dueAt:'2021-02-01'});
  originals.push(await operate('document',{slot,determinations:cash,adjusts:[]}));await operate('payment',{slot,amount,allocations:[[cash,amount]]},slot==='1');
 }
 day='2021-01-17';await click('#physical-operations-tabs-delivery');await wait(ready);await read();const revised=await operate('certificate',cert('discharge','982',discharge));
 await click('#physical-operations-tabs-cash');await wait(`${ready}&&!document.querySelector('${ops} [data-command]').hidden`);
 for(const [slot,amount] of [['1','-1000'],['2','0'],['3','-10']]){
  const cash=await operate('determination',{slot,certificate:revised,dueAt:'2021-02-05'});await check('certificate correction preserves independently determined '+slot,`window.lngWrites.filter(c=>c.path.endsWith('/determination')).at(-1).result.calculation.data.contribution===${JSON.stringify(amount)}`);
  await operate('document',{slot,determinations:cash,adjusts:originals[Number(slot)-1]});
 }
 await check('Billing shows the N06 total and gross outstanding adjustment',`document.querySelector('${ops} [data-ledger]').textContent.includes('-515910')&&document.querySelector('${ops} [data-ledger]').textContent.includes('-1010')`);
 await evaluate(`document.querySelector('${ops}').scrollIntoView()`);await check('certified LNG workflow fits the desktop viewport',fitsWidth);await screenshot('billing');
 await command('Emulation.setDeviceMetricsOverride',{width:390,height:844,deviceScaleFactor:1,mobile:false});await evaluate(`document.querySelector('${ops}').scrollIntoView()`);await check('LNG cash cards fit the phone viewport',fitsWidth);await screenshot('billing-phone');
 console.log('LNG_CASH_SCREENSHOTS='+shots);
}
