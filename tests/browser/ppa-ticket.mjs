import {chooseCalendars} from './side-calendars.mjs';
import {idle} from './owned-browser.mjs';
import {workspaceProbeScript} from './workspace-probe.mjs';

// Records what the PPA checks read back from the page's own responses: the market frames, the Blotter's valued rows, the editor's read,
// the terms validated, a preview refusal, and the trade a write saved.
export const ppaCaptureScript=workspaceProbeScript+`(()=>{const original=window.fetch;window.fetch=window.__workspaceProbe(original,async(input,init,original)=>{const args=[input,init];const response=await original(...args);if(String(args[0]).endsWith('/trading/workspace')&&response.ok)window.ppaShared=(await response.clone().json()).blotter.holdings;if(String(args[0]).endsWith('/ppa/frames')&&response.ok)window.ppaFrames=await response.clone().json();if(String(args[0]).endsWith('/ppa/editor')&&response.ok)window.ppaEditor=await response.clone().json();if(String(args[0]).endsWith('/ppa/validate')&&response.ok)window.ppaValidatedTerms=JSON.parse(init.body).terms;if(String(args[0]).endsWith('/ppa/preview')&&!response.ok)window.ppaRefusal=await response.clone().json();if(['book','amend','terminate','status'].some(op=>String(args[0]).endsWith('/ppa/'+op))&&response.ok){const receipt=await response.clone().json();if(receipt.tradeId)window.ppaSavedTrade=receipt.tradeId;}return response;});})()`;

/** The PPA ticket as the browser checks fill it, with synthetic terms: its market frame, its fields and its preview. */
export function ppaTicket({evaluate,wait,click,set}){
 const nativeReady=async()=>{await wait("document.querySelector('#ppa-preview-rows [role=status]')?.textContent.includes('Complete')&&!!document.querySelector('#ppa-preview-rows .tabulator-row')");await click('#ppa-preview-rows .tabulator-row');};
 const chooseFrame=async(at,bundle=false)=>{await set('#ppa-frame',await evaluate(`window.ppaFrames.find(f=>new Date(f.at).getTime()===new Date(${JSON.stringify(at)}).getTime()&&!!f.ppaBundle===${bundle}).id`));await wait(idle);};
 const first=async id=>set('#'+id,await evaluate(`[...document.querySelector('#${id}').options].find(o=>o.value)?.value??(()=>{throw Error('Missing options for '+${JSON.stringify(id)}+'; '+document.querySelector('#error').textContent)})()`));
 const fill=async fields=>{for(const [id,value] of Object.entries(fields))await set('#'+id,value);};
 const payment=async index=>fill(Object.fromEntries(Object.entries({frequency:'monthly','payment-rule':'day_of_following_month','payment-number':'10','short-month':'reject',adjustment:'unadjusted'}).map(([k,v])=>[`ppa-component-${index}-${k}`,v])));
 // Fills a new contract of a composition and previews it; a physical contract's location is chosen after `beforeLocation`.
 async function terms(composition,beforeLocation=async()=>{}){
  await set('#ppa-composition',composition);await set('#ppa-book','d1000000-0000-0000-0000-000000000002');await first('ppa-entity');await first('ppa-counterparty');
  await fill({'ppa-clock':'synthetic_eastern','ppa-cadence':'60','ppa-from':'2031-11-01','ppa-to':'2031-12-01','ppa-coverage-from':'2031-11-02T00:00','ppa-coverage-to':'2031-11-03T00:00','ppa-mw':'80','ppa-unit':'test_capacity_quantity','ppa-currency':'usd','ppa-discount':'false','ppa-quantity-kind':'profile','ppa-profile-capacity':'test_capacity_quantity','ppa-profile-energy':'test_power_quantity','ppa-hours':'all','ppa-pending-actuals':'require_actuals_v1'});
  await chooseCalendars({evaluate,set,wait},'#ppa-components','synthetic_eastern_holidays');
  await set('#ppa-component-0-coefficient','1');await payment(0);await set('#ppa-component-1-coefficient','-1');await payment(1);
  await fill({'ppa-component-1-price-kind':'flat','ppa-component-1-price-quantity':'test_power_quantity','ppa-component-1-multiplier':'1','ppa-component-1-price':'40'});
  if(composition==='fixed_physical'){
   await beforeLocation();
   await set('#ppa-component-0-location','test_hub_a');
  }
  else await fill({'ppa-component-0-curve':'test_power_hourly_shaped','ppa-component-0-price-quantity':'test_power_quantity','ppa-component-0-multiplier':'1','ppa-component-0-index-multiplier':'1','ppa-component-0-adder':'1.25'});
  await click('#ppa-preview');await nativeReady();
 }
 return {nativeReady,chooseFrame,first,fill,payment,terms};
}
