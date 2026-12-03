import test from 'node:test';
import assert from 'node:assert/strict';
import {browserAvailable,browserTestTimeout,withBrowserPage} from './browser-page.mjs';

const workspaceFixture=(overrides={})=>({
 catalogId:'40000000-0000-0000-0000-000000000001',
 definitionRevisionId:'60000000-0000-0000-0000-000000000001',
 working:true,
 canEdit:true,
 syntheticImportEnabled:true,
 defaultBusinessDate:'2020-12-18',
 defaultObservedAtUtc:'2020-12-18T16:00:00.000000Z',
 summary:{batchCount:2,settlementCount:2,promotedCount:1,mappingCount:1,clearingStatementCount:1},
 mappings:[{
  id:'m-1',providerCode:'CME',exchangeCode:'NYMEX',productCode:'SYN_NG',contractCode:'SYN_NG_202101',
  maturityPeriod:'2021-01',instrumentKind:'Future',optionRight:null,strikePrice:null,revision:1,
  definitionRevisionId:'60000000-0000-0000-0000-000000000001',seriesId:'90000000-0000-0000-0000-000000000001',
  referenceCatalogId:'10000000-0000-0000-0000-000000000001',referenceRevisionId:'20000000-0000-0000-0000-000000000001',
  sourceCode:'fixture',publicationOrder:1
 }],
 batches:[{
  id:'b-1',connectorId:'cme_settlement_prices',providerCode:'CME',provenanceKind:'SyntheticProxy',
  intakeKind:'settlements',requestId:'11111111-1111-1111-1111-111111111111',
  startedAtUtc:'2020-12-18T16:00:00.000000Z',completedAtUtc:'2020-12-18T16:00:01.000000Z',
  inputSha256:'a'.repeat(64),outputSha256:'b'.repeat(64),documents:[],tradingEnabled:false,recordCount:2,publicationOrder:2
 }],
 settlements:[
  {
   id:'s-2',batchId:'b-1',provenanceKind:'SyntheticProxy',connectorId:'cme_settlement_prices',
   providerCode:'CME',exchangeCode:'NYMEX',productCode:'SYN_NG',contractCode:'SYN_NG_202101',
   maturityPeriod:'2021-01',instrumentKind:'Future',optionRight:null,strikePrice:null,
   businessDate:'2020-12-18',observedAtUtc:null,role:'daily_settlement',publicationState:'final',
   revisionNumber:2,price:'3.295',previousRevisionPrice:'3.275',priceDelta:'+0.02',
   currencyCode:'USD',quoteUnitCode:'MMBtu',volume:'1420',openInterest:'38000',
   documentSha256:'c'.repeat(64),publicationOrder:3,promotion:null,matchingMappingIds:['m-1']
  },
  {
   id:'s-1',batchId:'b-1',provenanceKind:'SyntheticProxy',connectorId:'cme_settlement_prices',
   providerCode:'CME',exchangeCode:'NYMEX',productCode:'SYN_NG',contractCode:'SYN_NG_202101',
   maturityPeriod:'2021-01',instrumentKind:'Future',optionRight:null,strikePrice:null,
   businessDate:'2020-12-18',observedAtUtc:null,role:'daily_settlement',publicationState:'final',
   revisionNumber:1,price:'3.275',previousRevisionPrice:null,priceDelta:null,
   currencyCode:'USD',quoteUnitCode:'MMBtu',volume:'1420',openInterest:'38000',
   documentSha256:'d'.repeat(64),publicationOrder:2,
   promotion:{id:'p-1',mappingId:'m-1',observationId:'obs-1',definitionRevisionId:'60000000-0000-0000-0000-000000000001',seriesId:'90000000-0000-0000-0000-000000000001',sourceCode:'fixture',observedAtUtc:'2020-12-18T16:00:00.000000Z',correctsObservationId:null,publicationOrder:3},
   matchingMappingIds:['m-1']
  }
 ],
 clearingStatements:[{
  id:'cs-1',batchId:'b-1',provenanceKind:'SyntheticProxy',connectorId:'cme_clearing_statements',
  statementId:'CME-STMT-20201218-01',revisionNumber:1,predecessorStatementId:null,
  clearingHouseCode:'CME_CLEARING',clearingFirmCode:'FCM-01',accountCode:'ACCT-01',accountClass:'CustomerSegregated',
  businessDate:'2020-12-18',asOfUtc:'2020-12-18T22:00:00.000000Z',sourceVersion:'cme_clear_synth_1.0',
  documentSha256:'e'.repeat(64),
  positions:[{exchangeCode:'NYMEX',productCode:'SYN_NG',contractCode:'SYN_NG_202012',maturityPeriod:'2020-12',instrumentKind:'Future',longLots:'10',shortLots:'0',settlementPrice:'3.275',currencyCode:'USD',variationMarginAmount:'2500.00'}],
  requirements:[{component:'InitialMargin',currencyCode:'USD',amount:'27071.00',methodCode:'cme_span2_api_v1',programCode:'ENERGY_SPAN2'},{component:'VariationMargin',currencyCode:'USD',amount:'1600.00',methodCode:'cme_vm',programCode:'ENERGY_SPAN2'}],
  publicationOrder:4
 }],
 seriesChoices:[{definitionRevisionId:'60000000-0000-0000-0000-000000000001',seriesId:'90000000-0000-0000-0000-000000000001',seriesCode:'series_1',contractKind:'future',futuresSeriesCode:'test_gas_202101',curveCode:'future',curveName:'Gas futures',quoteCode:'test_gas_outright',currencyCode:'usd',currencyDisplayCode:'USD',unitCode:'mmbtu_it',unitSymbol:'MMBtu (IT)',clearingIncrement:'0.001',deliveryFrom:'2021-01-01',deliveryTo:'2021-02-01',label:'Gas futures · test_gas_202101 (series_1 · USD/MMBtu (IT) · inc 0.001)'}],
 sourceChoices:[{code:'fixture',kind:'synthetic',locator:'synthetic:reference-fixture-v1'}],
 ...overrides
});

const reconcileFixture={
 statementRecordId:'cs-1',statementId:'CME-STMT-20201218-01',revisionNumber:1,
 clearingHouseCode:'CME_CLEARING',clearingFirmCode:'FCM-01',accountCode:'ACCT-01',accountClass:'CustomerSegregated',
 businessDate:'2020-12-18',mode:'SyntheticMarginProxy',provenanceKind:'SyntheticProxy',positionBasis:'StatementReportedPositionsOnly',status:'Matched',
 marginProxySummary:{adapterId:'cme_span2_proxy',methodFamily:'CmeSpan2',methodVersion:'cme_span2_api_v1',resultKind:'SyntheticProxy',currencyCode:'USD',initialMargin:'27071',maintenanceMargin:'24610',addOnMargin:'0',totalRequirement:'27071',inputSha256:'1'.repeat(64),outputSha256:'2'.repeat(64)},
 positionDifferences:[{contractKey:'NYMEX|SYN_NG|SYN_NG_202012|2020-12|Future||',status:'Matched',statementLongLots:'10',statementShortLots:'0',bookLongLots:'10',bookShortLots:'0',statementPrice:'3.275',bookPrice:'3.275',statementVariationMargin:'2500.00',bookVariationMargin:'2500.00'}],
 marginDifferences:[{component:'InitialMargin',currencyCode:'USD',statedAmount:'27071.00',assessedAmount:'27071',variance:'0',matched:true,coverageComplete:true}]
};

const settle=()=>new Promise(r=>setTimeout(r,50));
const page='<link rel="stylesheet" href="/vendor/tabulator.css"><link rel="stylesheet" href="/app.css"><main id="host"></main>';
const rows=table=>`[...document.querySelectorAll('[data-exchange-table="${table}"] .tabulator-row[data-row-key]')].map(r=>[...r.querySelectorAll('.tabulator-cell')].map(c=>c.textContent.trim()))`;
async function waitFor(evaluate,expression){for(let i=0;i<100;i++){if(await evaluate(expression))return;await settle();}throw Error('Timed out waiting for '+expression);}

test('exchange intake renders backend deltas, sorts/filters numeric columns cleanly, promotes with UTC instant, saves option mappings, and reconciles statements',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage(page,async evaluate=>{
 await evaluate(`(async()=>{
  const {setupExchangeIntake}=await import('/exchange-intake.js');
  window.calls=[];window.pageErrors=[];
  window.addEventListener('error',e=>{if(!/ResizeObserver loop/.test(e.message))pageErrors.push(e.message);});
  window.api=async(path,body)=>{
   calls.push({path,body:body===undefined?null:structuredClone(body)});
   if(path.startsWith('exchange-intake?'))return structuredClone(${JSON.stringify(workspaceFixture())});
   if(path==='exchange-intake/settlements/promote')return {observationId:'obs-2',correctsObservationId:'obs-1'};
   if(path==='exchange-intake/mappings/save')return {id:'m-opt',revision:1};
   if(path==='exchange-intake/clearing-statements/reconcile')return structuredClone(${JSON.stringify(reconcileFixture)});
   throw Error('Unexpected API call: '+path);
  };
  window.view=setupExchangeIntake(document.querySelector('#host'),{api,snapshotId:()=>'snap-1',zone:()=>'UTC',busy:()=>false});
  await window.view.load();
 })()`);
 await waitFor(evaluate,`document.querySelectorAll('[data-exchange-table="settlements"] .tabulator-row[data-row-key]').length===2`);
 await settle();

 // Verifies backend-supplied summary tiles, synthetic warning, and revision delta cells.
 assert.equal(await evaluate("document.querySelector('[data-exchange-tile=\"settlements\"] strong').textContent"),'2');
 assert.match(await evaluate("document.querySelector('[data-exchange=\"synthetic-bar\"]').textContent"),/Synthetic loopback proxy/);
 const gridRows=await evaluate(rows('settlements'));
 assert.equal(gridRows[0][7],'2');
 assert.equal(gridRows[0][8],'3.295');
 assert.equal(gridRows[0][9],'3.275');
 assert.equal(gridRows[0][10],'+0.02');
 assert.equal(gridRows[0][13],'Staged');
 assert.equal(gridRows[1][13],'Promoted');

 // H5: Sorting on Delta / Prev price columns with blank ('—') and '+0.02' display cells must sort cleanly without throwing.
 await evaluate("document.querySelector('[data-exchange-table=\"settlements\"] .tabulator-col[tabulator-field=\"c10\"]').click()");
 await settle();
 const ascRows=await evaluate(rows('settlements'));
 assert.deepEqual(ascRows.map(r=>r[10]),['—','+0.02']);
 await evaluate("document.querySelector('[data-exchange-table=\"settlements\"] .tabulator-col[tabulator-field=\"c10\"]').click()");
 await settle();
 const descRows=await evaluate(rows('settlements'));
 assert.deepEqual(descRows.map(r=>r[10]),['+0.02','—']);
 await evaluate("document.querySelector('[data-exchange-table=\"settlements\"] .tabulator-col[tabulator-field=\"c9\"]').click()");
 await settle();
 assert.deepEqual(await evaluate('pageErrors'),[]);

 // Promotes Rev 2 with explicit UTC cut instant.
 await evaluate("document.querySelector('[data-exchange=\"promote-submit\"]').click()");
 await waitFor(evaluate,"calls.some(c=>c.path==='exchange-intake/settlements/promote')");
 const promoCall=await evaluate("calls.find(c=>c.path==='exchange-intake/settlements/promote')");
 assert.equal(promoCall.body.stagedSettlementId,'s-2');
 assert.equal(promoCall.body.mappingId,'m-1');
 assert.equal(promoCall.body.observedAtUtc,'2020-12-18T16:00:00.000000Z');

 // M5: Contract mappings tab supports FuturesOption right + strike and does not prefill synthetic fixtures when all rows are mapped.
 await evaluate("document.querySelector('[data-exchange-tab=\"mappings\"]').click()");
 await waitFor(evaluate,"!!document.querySelector('[data-exchange=\"mapping-form\"]')");
 assert.equal(await evaluate("document.querySelector('[data-exchange=\"map-product\"]').value"),'');
 assert.equal(await evaluate("document.querySelector('[data-exchange=\"map-option-right\"]').closest('label').hidden"),true);
 await evaluate(`(()=>{
  const set=(sel,val)=>{const el=document.querySelector(sel);el.value=val;el.dispatchEvent(new Event('change',{bubbles:true}));el.dispatchEvent(new Event('input',{bubbles:true}));};
  set('[data-exchange="map-provider"]','CME');
  set('[data-exchange="map-exchange"]','NYMEX');
  set('[data-exchange="map-product"]','SYN_ON');
  set('[data-exchange="map-contract"]','SYN_ON_202101_C350');
  set('[data-exchange="map-maturity"]','2021-01');
  set('[data-exchange="map-kind"]','FuturesOption');
 })()`);
 assert.equal(await evaluate("document.querySelector('[data-exchange=\"map-option-right\"]').closest('label').hidden"),false);
 await evaluate(`(()=>{
  document.querySelector('[data-exchange="map-option-right"]').value='Call';
  document.querySelector('[data-exchange="map-strike-price"]').value='3.50';
  document.querySelector('[data-exchange="mapping-save"]').click();
 })()`);
 await waitFor(evaluate,"calls.some(c=>c.path==='exchange-intake/mappings/save')");
 const mapCall=await evaluate("calls.find(c=>c.path==='exchange-intake/mappings/save')");
 assert.equal(mapCall.body.instrumentKind,'FuturesOption');
 assert.equal(mapCall.body.optionRight,'Call');
 assert.equal(mapCall.body.strikePrice,'3.50');

 // Switches to Clearing statements, verifies blank VM input, explicit positionBasis opt-in & warning.
 await evaluate("document.querySelector('[data-exchange-tab=\"statements\"]').click()");
 await waitFor(evaluate,`document.querySelectorAll('[data-exchange-table="statements"] .tabulator-row[data-row-key]').length===1`);
 assert.equal(await evaluate("document.querySelector('[data-exchange=\"reconcile-vm\"]').value"),'');
 await evaluate("document.querySelector('[data-exchange=\"reconcile-vm\"]').value='1600.00';document.querySelector('[data-exchange=\"reconcile-synthetic\"]').click()");
 await waitFor(evaluate,"!!document.querySelector('[data-exchange=\"reconcile-status\"]')");
 const recCall=await evaluate("calls.find(c=>c.path==='exchange-intake/clearing-statements/reconcile')");
 assert.equal(recCall.body.useStatementPositionsForMarginProxy,true);
 assert.equal(recCall.body.assessedVariationMargin,'1600.00');
 assert.equal(await evaluate("document.querySelector('[data-exchange=\"reconcile-status\"]').dataset.status"),'Matched');
 assert.equal(await evaluate("document.querySelector('[data-exchange=\"reconcile-position-basis\"]').dataset.basis"),'StatementReportedPositionsOnly');
 assert.match(await evaluate("document.querySelector('[data-exchange=\"reconcile-margin-summary\"]').textContent"),/27071 \/ 24610 USD/);

 // Switches to Intake batches and verifies short request tag (not 'internal record') and tradingEnabled=No.
 await evaluate("document.querySelector('[data-exchange-tab=\"batches\"]').click()");
 await waitFor(evaluate,`document.querySelectorAll('[data-exchange-table="batches"] .tabulator-row[data-row-key]').length===1`);
 const batchRows=await evaluate(rows('batches'));
 assert.equal(batchRows[0][7],'req_111111111111');
 assert.equal(batchRows[0][9],'No');
}));

test('exchange intake hides synthetic proxy controls and VM input in hosted mode and for read-only identities',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage(page,async evaluate=>{
 await evaluate(`(async()=>{
  const {setupExchangeIntake}=await import('/exchange-intake.js');
  window.api=async()=>structuredClone(${JSON.stringify(workspaceFixture({canEdit:false,syntheticImportEnabled:false}))});
  window.view=setupExchangeIntake(document.querySelector('#host'),{api,snapshotId:()=>'snap-1',zone:()=>'UTC',busy:()=>false});
  await window.view.load();
 })()`);
 await waitFor(evaluate,`document.querySelectorAll('[data-exchange-table="settlements"] .tabulator-row[data-row-key]').length===2`);
 assert.equal(await evaluate("document.querySelector('[data-exchange=\"synthetic-bar\"]').hidden"),true);
 assert.equal(await evaluate("document.querySelector('[data-exchange=\"promote-form\"]')"),null);
 await evaluate("document.querySelector('[data-exchange-tab=\"statements\"]').click()");
 await waitFor(evaluate,`document.querySelectorAll('[data-exchange-table="statements"] .tabulator-row[data-row-key]').length===1`);
 assert.equal(await evaluate("document.querySelector('[data-exchange=\"reconcile-synthetic\"]')"),null);
 assert.equal(await evaluate("document.querySelector('[data-exchange=\"reconcile-vm\"]')"),null);
 assert.ok(await evaluate("!!document.querySelector('[data-exchange=\"reconcile-explicit\"]')"));
}));
