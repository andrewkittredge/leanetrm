export async function run({command,evaluate,wait,click,set,persona,check,shot,idle,url}){
 await command('Runtime.enable');await command('Page.enable');
 await command('Emulation.setDeviceMetricsOverride',{width:1440,height:1050,deviceScaleFactor:1,mobile:false});
 await command('Page.navigate',{url:url+'/'});
 await wait("document.querySelector('#nav-exchange-intake')&&"+idle,30000);

 await persona('editor');
 await click('#nav-exchange-intake');
 await wait("!document.querySelector('#exchange-intake-page').hidden&&"+idle,20000);

 await check('Exchange intake shows explicit synthetic proxy warning and summary tiles',
  "!document.querySelector('[data-exchange=\"synthetic-bar\"]').hidden&&document.querySelector('[data-exchange=\"synthetic-bar\"]').textContent.includes('Synthetic loopback proxy')&&document.querySelector('#error').hidden");

 // Import CME Rev 1 on default preview business date (2020-12-18 -> SYN_NG_202101)
 await click('[data-exchange="import-cme-1"]');
 await wait("document.querySelector('[data-exchange-table=\"settlements\"]')?.textContent.includes('SYN_NG_202101')&&"+idle,20000);
 await check('Staged CME Rev 1 settlements render in the shared filterable data grid',
  "document.querySelector('[data-exchange-table=\"settlements\"]').textContent.includes('SYN_NG_202101')&&document.querySelector('[data-exchange-table=\"settlements\"]').textContent.includes('3.275')&&document.querySelector('#error').hidden");

 // Select SYN_NG_202101 Rev 1 row and create explicit contract mapping via prefill button
 await evaluate(`(()=>{const rows=[...document.querySelectorAll('[data-exchange-table="settlements"] .tabulator-row[data-row-key]')];const target=rows.find(r=>r.textContent.includes('SYN_NG_202101')&&r.textContent.includes('3.275'));if(!target)throw Error('Missing SYN_NG_202101 Rev 1 row');target.click();})()`);
 await wait("!!document.querySelector('[data-exchange=\"prefill-mapping\"]')&&"+idle,15000);
 await click('[data-exchange="prefill-mapping"]');
 await wait("!!document.querySelector('[data-exchange=\"mapping-form\"]')&&"+idle,15000);
 const gasOption=await evaluate("Array.from(document.querySelector('[data-exchange=\"map-series\"]').options).find(o=>o.textContent.includes('series_1'))?.value||''");
 if(!gasOption)throw Error('Expected sealed series_1 choice in native series selector');
 await set('[data-exchange="map-series"]',gasOption);
 await click('[data-exchange="mapping-save"]');
 await wait("document.querySelector('[data-exchange-table=\"mappings\"]')?.textContent.includes('SYN_NG_202101')&&"+idle,20000);
 await check('Explicit contract mapping saves and appears in mappings grid',
  "document.querySelector('[data-exchange-table=\"mappings\"]').textContent.includes('SYN_NG_202101')&&document.querySelector('[data-exchange-table=\"mappings\"]').textContent.includes('series_1')&&document.querySelector('#error').hidden");

 // Return to Settlements, select SYN_NG_202101 Rev 1, promote into native market_data.observations
 await click('[data-exchange-tab="settlements"]');
 await wait("document.querySelector('[data-exchange-table=\"settlements\"]')?.textContent.includes('SYN_NG_202101')&&"+idle,15000);
 await evaluate(`(()=>{const rows=[...document.querySelectorAll('[data-exchange-table="settlements"] .tabulator-row[data-row-key]')];const target=rows.find(r=>r.textContent.includes('SYN_NG_202101')&&r.textContent.includes('3.275'));if(!target)throw Error('Missing SYN_NG_202101 Rev 1 row');target.click();})()`);
 await wait("!!document.querySelector('[data-exchange=\"promote-submit\"]')&&"+idle,15000);
 await click('[data-exchange="promote-submit"]');
 await wait("!!document.querySelector('[data-exchange=\"promotion-receipt\"]')&&"+idle,20000);
 await check('Promoting Rev 1 displays native observation receipt without errors',
  "document.querySelector('[data-exchange=\"promotion-receipt\"]').textContent.includes('Observation ID')&&document.querySelector('#error').hidden");

 // Import CME Rev 2 correction and verify backend-computed previous price and delta
 await click('[data-exchange="import-cme-2"]');
 await wait("[...document.querySelectorAll('[data-exchange-table=\"settlements\"] .tabulator-row[data-row-key]')].some(r=>r.textContent.includes('SYN_NG_202101')&&r.textContent.includes('3.295'))&&"+idle,20000);
 await check('CME Rev 2 correction shows backend-computed previous price (3.275) and delta (+0.02)',
  "[...document.querySelectorAll('[data-exchange-table=\"settlements\"] .tabulator-row[data-row-key]')].some(r=>r.textContent.includes('SYN_NG_202101')&&r.textContent.includes('3.295')&&r.textContent.includes('+0.02'))&&document.querySelector('#error').hidden");

 // Select SYN_NG_202101 Rev 2 row and promote the linked correction
 await evaluate(`(()=>{const rows=[...document.querySelectorAll('[data-exchange-table="settlements"] .tabulator-row[data-row-key]')];const target=rows.find(r=>r.textContent.includes('SYN_NG_202101')&&r.textContent.includes('3.295'));if(!target)throw Error('Missing SYN_NG_202101 Rev 2 row');target.click();})()`);
 await wait("!!document.querySelector('[data-exchange=\"promote-submit\"]')&&"+idle,15000);
 await click('[data-exchange="promote-submit"]');
 await wait("!!document.querySelector('[data-exchange=\"promotion-receipt\"]')&&document.querySelector('[data-exchange=\"promotion-receipt\"]').textContent.includes('Corrects observation')&&"+idle,20000);
 await check('Promoting Rev 2 shows linked Corrects observation native receipt',
  "document.querySelector('[data-exchange=\"promotion-receipt\"]').textContent.includes('Corrects observation')&&document.querySelector('#error').hidden");
 await shot('exchange-intake-settlements');

 // Import CME clearing statement for 2020-12-18 and run reconciliation (Matched + CoverageIncomplete)
 const beforeStatements=await evaluate("Number(document.querySelector('[data-exchange-tile=\"statements\"] strong').textContent)");
 await click('[data-exchange="import-stmt-cme"]');
 await wait(`Number(document.querySelector('[data-exchange-tile="statements"] strong').textContent)>${beforeStatements}&&`+idle,20000);
 await click('[data-exchange-tab="statements"]');
 await wait("document.querySelector('[data-exchange-table=\"statements\"]')?.textContent.includes('CME-STMT-20201218-01')&&"+idle,15000);
 await evaluate(`(()=>{const rows=[...document.querySelectorAll('[data-exchange-table="statements"] .tabulator-row[data-row-key]')];const target=rows.find(r=>r.textContent.includes('CME-STMT-20201218-01'));if(!target)throw Error('Missing CME-STMT-20201218-01 row');target.click();})()`);
 await wait("!!document.querySelector('[data-exchange=\"reconcile-synthetic\"]')&&"+idle,15000);
 await click('[data-exchange="reconcile-synthetic"]');
 await wait("document.querySelector('[data-exchange=\"reconcile-status\"]')?.dataset.status==='CoverageIncomplete'&&"+idle,20000);
 await check('Blank assessed variation margin surfaces CoverageIncomplete and explicit positionBasis notice',
  "document.querySelector('[data-exchange=\"reconcile-status\"]').dataset.status==='CoverageIncomplete'&&document.querySelector('[data-exchange=\"reconcile-position-basis\"]')?.dataset.basis==='StatementReportedPositionsOnly'&&document.querySelector('#error').hidden");

 await set('[data-exchange="reconcile-vm"]','1600.00');
 await click('[data-exchange="reconcile-synthetic"]');
 await wait("document.querySelector('[data-exchange=\"reconcile-status\"]')?.dataset.status==='Matched'&&"+idle,20000);
 await check('Synthetic SPAN 2 proxy reconciliation with explicit VM 1600.00 matches CME clearing statement (27071 / 24610 USD)',
  "document.querySelector('[data-exchange=\"reconcile-status\"]').dataset.status==='Matched'&&document.querySelector('[data-exchange=\"reconcile-margin-summary\"]').textContent.includes('27071 / 24610 USD')&&document.querySelector('#error').hidden");
 await shot('exchange-intake-clearing');

 // Reload page and verify persisted state survives reload cleanly
 await command('Page.reload',{ignoreCache:true});
 await wait("document.querySelector('#nav-exchange-intake')&&"+idle,30000);
 await click('#nav-exchange-intake');
 await wait("document.querySelector('[data-exchange-table=\"settlements\"]')?.textContent.includes('SYN_NG_202101')&&"+idle,20000);
 await check('Persisted exchange intake state survives full browser reload',
  "Number(document.querySelector('[data-exchange-tile=\"promoted\"] strong').textContent)>=2&&Number(document.querySelector('[data-exchange-tile=\"statements\"] strong').textContent)>=1&&document.querySelector('#error').hidden");

 // Viewer identity sees persisted tables read-only with synthetic bar & write forms hidden
 await persona('viewer');
 await click('#nav-exchange-intake');
 await wait("document.querySelector('[data-exchange-table=\"settlements\"]')?.textContent.includes('SYN_NG_202101')&&"+idle,20000);
 await check('Viewer inspects persisted exchange intake read-only without synthetic import or promotion controls',
  "document.querySelector('[data-exchange=\"synthetic-bar\"]').hidden&&!document.querySelector('[data-exchange=\"promote-form\"]')&&document.querySelector('#error').hidden");
}
