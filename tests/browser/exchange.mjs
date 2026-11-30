import {visibleCurveCellsReady} from './curve-cells.mjs';
import {setupWorkspaceProbe} from './workspace-probe.mjs';
import {chooseFutures} from './futures-selection.mjs';
import {newTrade} from './new-trade.mjs';
import {newTarget,popOut,press} from './blotter-window.mjs';
export async function run({command,evaluate,wait,click,set,persona,check,shot,idle,url,tab}){
 await command('Runtime.enable');await command('Page.enable');
 await command('Emulation.setDeviceMetricsOverride',{width:1440,height:1100,deviceScaleFactor:1,mobile:false});
 await command('Page.navigate',{url:url+'/?example=exchange'});await wait("document.querySelectorAll('.curve-button').length>0&&"+idle);
 await setupWorkspaceProbe(evaluate);
 await evaluate(`(()=>{const send=window.fetch;window.__exchangeCatalog=null;window.__exchangeWorkspaceReads=0;window.__exchangeCatalogReads=0;window.fetch=window.__workspaceProbe(send,async(input,init,send)=>{const path=String(input);if(path.endsWith('/api/trading/workspace'))window.__exchangeWorkspaceReads++;if(path.endsWith('/api/futures/catalog'))window.__exchangeCatalogReads++;const response=await send(input,init);if(path.endsWith('/api/futures/catalog')&&response.ok){const data=await response.clone().json();if(data.kind==='priced_contracts')window.__exchangeCatalog=data;}return response;});})()`);
 await persona('trader');await click('#example');await click('#nav-futures');
 await check('exchange dataset is visibly selected and prices are identified as synthetic',"document.querySelector('#example-dataset').value==='exchange'&&document.querySelector('#example-dataset').selectedOptions[0].textContent.includes('synthetic prices')");
 await evaluate("(()=>{const grid=document.querySelector('#desk-positions'),holder=grid.querySelector('.tabulator-tableholder');grid.scrollIntoView({block:'center'});holder.scrollLeft=holder.scrollWidth;})()");
 await wait(`document.querySelectorAll('#desk-positions svg.sparkline').length>0&&${visibleCurveCellsReady}`);
 await check('the exchange dataset opens on the desk: its futures, their execution P&L tile and their curves',"document.querySelector('#error').hidden&&!document.querySelector('#desk').hidden&&!![...document.querySelectorAll('#blotter-strip .strip-item')].find(i=>i.querySelector('.strip-label').textContent==='Futures execution P&L')?.dataset.currency&&document.querySelectorAll('#desk-positions svg.sparkline').length>0&&[...document.querySelectorAll('#desk-positions .desk-pill')].every(p=>p.textContent==='FUT')");
 // D496: the seeded futures name brokers, but no commission row covers them, so the strip says so and states no amount.
 await check('the summary strip states commissions apart from P&L, and that none of these trades\' commissions is determined',"(()=>{const i=[...document.querySelectorAll('#blotter-strip .strip-item')].find(i=>i.querySelector('.strip-label').textContent==='Commissions');return !!i&&i.querySelector('.strip-value').textContent==='Not determined'&&/^\\d+ trades? ha(s|ve) a commission not determined$/.test(i.querySelector('.strip-reason')?.textContent??'')&&!i.dataset.currency;})()");
 await click('#profile-open');await check('Profile does not expose deal amount precision',"!document.querySelector('#precision-money')&&!document.querySelector('#precision-price')");await click('#profile-close');
 const workspaceReads=await evaluate('window.__exchangeWorkspaceReads');
 await newTrade({click,wait},'futures');
 await wait("!!window.__exchangeCatalog&&document.querySelector('#futures-contract-commodity').options.length>1&&"+idle);
 await check('exchange futures entry reads its contract catalog once without repricing the workspace',`window.__exchangeCatalogReads===1&&window.__exchangeWorkspaceReads===${workspaceReads}`);
 const select=async(curve,day)=>{const c=await evaluate(`window.__exchangeCatalog.contracts.find(c=>c.curve===${JSON.stringify(curve)}&&new Intl.DateTimeFormat('en',{month:'short',timeZone:'UTC'}).format(new Date(c.deliveryFrom+'T00:00:00Z'))===${JSON.stringify(day)})`);if(!c)throw Error('Missing '+curve+' '+day);await chooseFutures({evaluate,set,click},c);};
 await select('nymex_ng','Nov');
 await check('physical Henry Hub futures show typed lot, execution tick and lifecycle scope',"(()=>{const t=document.querySelector('#futures-terms').textContent;return t.includes('10000 MMBtu')&&t.includes('physical delivery')&&t.includes('Execution tick 0.001')&&t.includes('daily/final settlement is not processed');})()");
 await select('ice_spm','Nov');await check('monthly power distinguishes nominal MW from dated MWh per lot',"(()=>{const t=document.querySelector('#futures-terms').textContent;return t.includes('384 MWh per lot')&&t.includes('nominal 1 MW');})()");
 await select('ice_spm','Jan');await check('different delivery periods retain their own published power lot',"document.querySelector('#futures-terms').textContent.includes('400 MWh per lot')");
 await select('ice_wah','Nov');await check('basis future shows its exact benchmark and independent quote meaning',"(()=>{const t=document.querySelector('#futures-terms').textContent,c=window.__exchangeCatalog.contracts.find(c=>c.curve==='ice_wah'&&c.basisSettlement?.benchmarkSeries.code==='nymex_ng_20261101');return c?.index==='waha_bidweek'&&c.indexName==='Waha Bidweek'&&typeof c.benchmarkName==='string'&&!c.benchmarkName.includes('_')&&t.includes(c.indexName+' minus '+c.benchmarkName)&&!t.includes('waha_bidweek')&&t.includes('own market factor');})()");
 await check('unconfirmed daily maturities are excluded from trading',"!window.__exchangeCatalog.contracts.some(c=>['ice_css','ice_pda'].includes(c.curve))");
 await shot('exchange-contract-entry');
 await command('Page.navigate',{url:url+'/'});await wait("document.querySelectorAll('.curve-button').length>0&&"+idle);await persona('trader');await click('#example');await click('#nav-futures');
 await newTrade({click,wait},'futures');
 await check('returning to the original example restores its independent dated catalog',"document.querySelector('#example-dataset').value==='baseline'&&document.querySelector('#futures-contract').options.length===1");
 // The Blotter popped out of the exchange example reads that example, and so does a position's own window opened from it. A fresh page, as
 // pressing Pop out is a person's gesture, after which the page would ask before it is left holding the edits above.
 await command('Page.navigate',{url:url+'/?example=exchange'});await wait("document.querySelectorAll('.curve-button').length>0&&"+idle);
 await click('#example');await click('#nav-futures');await wait("!!document.querySelector('#desk-positions .tabulator-row[data-row-key]')&&"+idle,30000);
 const popup=await popOut({command,evaluate,url,tab});
 await check('the pop-out Blotter reads the exchange example it was popped out of',JSON.stringify(await popup.evaluate("performance.getEntriesByType('resource').some(r=>['/examples/exchange/api/trading/workspace','/examples/exchange/api/trading/workspace/stream'].includes(new URL(r.name).pathname))&&!performance.getEntriesByType('resource').some(r=>['/api/trading/workspace','/api/trading/workspace/stream'].includes(new URL(r.name).pathname))")));
 const row="#desk-positions .tabulator-row[data-row-key] .desk-reference";
 const position=await newTarget(command,async()=>{await press(popup,row,1);await press(popup,row,2);},url+'/position.html#');
 if(!position)throw Error('A double click in the pop-out opened no trade window.');
 await check('a position\'s own window opened from the pop-out names the exchange example',JSON.stringify(new URLSearchParams(new URL(position.url).hash.slice(1)).get('example')==='exchange'));
 await command('Target.closeTarget',{targetId:position.targetId});await popup.close();
 await wait("document.querySelector('#blotter-away').hidden&&"+idle,30000);
}
