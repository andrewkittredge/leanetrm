import test from 'node:test';
import assert from 'node:assert/strict';
import {browserAvailable,browserTestTimeout,withBrowserPage} from './browser-page.mjs';

const amounts={base:'100',up:'102',down:'98',upPnl:'2',downPnl:'-2',delta:'20',gamma:'3'};
const values={...amounts,display:amounts,currency:'USD',currencyReference:{code:'usd'},deltaUnit:'USD / gas',gammaUnit:'USD / gas²'};
const report=o=>({context:{contextId:'c1'},snapshotId:'s1',scenario:{id:'base',depth:0,isBase:true},excludedPositions:[],projectionPolicies:[],
 factors:[{factor:{id:'jan',label:'Gas · Jan 2027',coordinate:'market_quote',kind:'contract',unit:'gas',curves:['gas'],deliveryFrom:'2027-01-01',deliveryTo:'2027-02-01'},bump:'0.182',
  totals:[{bookId:'A',book:'A',measure:'pv',measureLabel:'Present value',values}],positions:[]}],...o});
const policy={observationRole:'daily_settlement',numericalPolicy:'american_futures_option_leisen_reimer_v1',scenarioPolicy:'option_implied_volatility_held_v1',calibrationFallback:'option_settlement_at_intrinsic_v1'};
// The heading of the shared report widget, as Risk and the Blotter draw it for one report.
const heading=(evaluate,drawn)=>evaluate(`(async()=>{
 const {setupRiskResults}=await import('/risk-results-view.js');
 const r=${JSON.stringify(drawn)},host=document.querySelector('#host');
 setupRiskResults(host,()=>'UTC').show({key:1,queued:false,running:false,retained:true,setupText:'Held contracts',context:r.context,scope:{bookIds:['A'],portfolioIds:[]},parts:[{report:r,unknown:false,unlisted:false}]});
 return host.querySelector('.risk-result-heading').textContent;
})()`);

test('a report that values options states its option valuation policy in its heading, and one that values none states nothing about options',{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage(
 '<link rel="stylesheet" href="/app.css"><div id="host" style="width:1100px"></div>',async evaluate=>{
  const valued=await heading(evaluate,report({scenarioPolicy:policy.scenarioPolicy,optionCalibrations:[{mode:'solved'}],inputs:{positions:[],markets:[],pricingPolicy:{futuresOptions:policy}}}));
  assert.match(valued,/Option valuation · numerical policy american_futures_option_leisen_reimer_v1 · scenario policy option_implied_volatility_held_v1 · calibration fallback option_settlement_at_intrinsic_v1 · observation role daily_settlement/);
  assert.match(valued,/Captured scope/,'beside the captured scope');
  const plain=await heading(evaluate,report({scenarioPolicy:null,optionCalibrations:[]}));
  assert.doesNotMatch(plain,/Option valuation/);
 }));

const lane=(counted,unassessedDays,operations)=>[{right:0,counted,unassessedDays,
 work:{operations,pricedChoices:7,moves:11,factorSteps:3,maximumStates:4,peakBytes:2048}}];
const holding={tradeId:'T',tradeReference:'Trade 7',instrumentReference:'Instrument 8',instrumentType:'physical_gas',bindingId:'B',bookId:'A',book:'A',
 measure:'pv',measureLabel:'Present value'};
for(const kind of ['factor','named scenario'])
test(`a ${kind} report distinguishes missing and zero swing values and shows v2 operations and day coverage`,{skip:!browserAvailable,timeout:browserTestTimeout},()=>withBrowserPage(
 '<div id="host" style="width:1100px"></div>',async evaluate=>{
  const base=lane(null,2,17),partial=lane('0',1,19);
  if(kind==='factor'){
   const r=report({});
   r.factors[0].positions=[{...holding,values,swingRights:{base,up:partial,down:lane('89',0,21)}}];
   await heading(evaluate,r);
  }else{
   const amounts={base:'100',value:'105',pnl:'5',loss:'-5'},values={...amounts,display:amounts,currency:'USD',currencyReference:{code:'usd'}};
   const joint={kind:'scenarios',baseTotals:[{...holding,value:'100',display:'100',currency:'USD'}],
    samples:[{id:'stress',label:'Joint stress',shifts:[],totals:[{...holding,values}],positions:[{...holding,values,swingRights:{base,value:partial}}]}]};
   await evaluate(`(async()=>{const {renderJointResults,newJointView}=await import('/joint-risk-results-view.js');
    renderJointResults(document.querySelector('#host'),${JSON.stringify(joint)},newJointView(),()=>{},[]);})()`);
  }
  const grid=await evaluate("Array.from(document.querySelectorAll('.swing-risk-samples tr'),r=>Array.from(r.cells,c=>c.textContent))");
  assert.deepEqual(grid[0].slice(3),['Remaining-right value','Currency','Unassessed days','Counted operations']);
  assert.deepEqual(grid[1].slice(3),['Unassessed','USD','2','17']);
  assert.deepEqual(grid[2].slice(3),['0','USD','1','19']);
  if(kind==='factor')assert.deepEqual(grid[3].slice(3),['89','USD','0','21']);
 }));

test('volatility surface shock results render Vega and Relative vega separately and support vol-only custom setup with explicit default opt-in',{skip:!browserAvailable,timeout:browserTestTimeout},async()=>{
 const {readFile}=await import('node:fs/promises');
 const markup=(await readFile(new URL('../src/index.html',import.meta.url),'utf8')).replace(/<script\b[^>]*>[\s\S]*?<\/script>/g,'');
 await withBrowserPage(markup,async evaluate=>{
  const out=await evaluate(`(async()=>{
   const {setupRisk}=await import('/risk-view.js');
   const {setupRiskResults}=await import('/risk-results-view.js');
   const sent=[];
   const volTarget={id:'vol:def1:on',label:'Synthetic Gas Option (on)',target:{definitionRevisionId:'d1',product:{referenceCatalogId:'c1',referenceRevisionId:'r1',code:'on'}},
    surfaceRevisionId:'s1',bindingId:'b1',bindingRevision:1,productCode:'on',productName:'Synthetic Gas Option',definitionId:'def1',definitionVersion:1,definitionCode:'on_def',definitionName:'ON Def',
    model:'smile_quadratic_log_moneyness_v1',solverPolicy:'american_futures_option_crr_v1',activeSeriesCount:4,shockDefault:{id:'sd1',revision:2,basis:'relative',amount:'0.05'}};
   const catalog={limits:{maxHoldingsBumps:16,maxBooksBumps:64,maxStress:16,maxParts:4},pricingPolicy:{futuresOptions:{scenarioPolicy:'vol_surface_bound_v1'}},
    scenarioTargets:[],volSurfaceTargets:[volTarget],
    volatilityBumpConventions:{absolute:'parallel_vol_surface_absolute_v1',relative:'parallel_vol_surface_relative_v1'},
    volatilityStressConventions:{absolute:'annualized_volatility_parent_additive_v1',relative:'relative_annualized_volatility_parent_multiplicative_v1'},
    heldContractTargets:[],heldCurveTargets:[],heldContractsWithoutTarget:[],heldCurvesWithoutTarget:[],excludedPositions:[],
    bumpConvention:'symmetric_bump_v1',stressConvention:'parent_additive_v1',convention:'portfolio_instrument_repricing_v1',numericalPolicy:'exact_v1',
    context:{contextId:'c1',effectiveOn:'2026-10-16',knownAt:'2026-10-16T17:00:00Z',knownThrough:1},asOf:'2026-10-16T17:00:00Z'};
   const absVal={base:'1000',up:'1050',down:'950',upPnl:'50',downPnl:'-50',vega:'50',display:{base:'1000',up:'1050',down:'950',upPnl:'50',downPnl:'-50',vega:'50'},currency:'USD',currencyReference:{code:'usd'},vegaUnit:'USD / vol pt'};
   const relVal={base:'1000',up:'1090',down:'910',upPnl:'90',downPnl:'-90',relativeVega:'18',display:{base:'1000',up:'1090',down:'910',upPnl:'90',downPnl:'-90',relativeVega:'18'},currency:'USD',currencyReference:{code:'usd'},relativeVegaUnit:'USD / 1% vol'};
   const volReport={context:{contextId:'c1'},snapshotId:'s1',scenario:{id:'base',depth:1,isBase:false},excludedPositions:[],projectionPolicies:[],
    heldInstruments:1,work:{positionCount:1,uniqueValuations:1,scenarioCount:5,preparationScenarioCount:1,rebuiltCurveNodes:0,reusedCurveNodes:0,repeatedInstrumentReferences:0,quantityApplications:1,unitPricerCalls:5},connectedScenarios:[],
    factors:[],
    volatilityFactors:[
     {id:'vol:def1:on:absolute',label:'Synthetic Gas Option (on)',target:volTarget.target,surfaceRevisionId:'s1',productCode:'on',productName:'Synthetic Gas Option',basis:'absolute',measure:'vega',bump:'0.01',bumpConvention:'parallel_vol_surface_absolute_v1',
      totals:[{bookId:'A',book:'Options desk',measure:'futures_option_pv',measureLabel:'Futures option PV',values:absVal}],
      positions:[{tradeId:'t1',bindingId:'b1',bookId:'A',book:'Options desk',tradeReference:'TR-1',instrumentReference:'ON-C3',instrumentType:'futures_option',measure:'futures_option_pv',measureLabel:'Futures option PV',values:absVal}]},
     {id:'vol:def1:on:relative',label:'Synthetic Gas Option (on)',target:volTarget.target,surfaceRevisionId:'s1',productCode:'on',productName:'Synthetic Gas Option',basis:'relative',measure:'relativeVega',bump:'0.05',bumpConvention:'parallel_vol_surface_relative_v1',
      totals:[{bookId:'A',book:'Options desk',measure:'futures_option_pv',measureLabel:'Futures option PV',values:relVal}],
      positions:[{tradeId:'t1',bindingId:'b1',bookId:'A',book:'Options desk',tradeReference:'TR-1',instrumentReference:'ON-C3',instrumentType:'futures_option',measure:'futures_option_pv',measureLabel:'Futures option PV',values:relVal}]},
    ]};
   const scope={context:{snapshotId:'s1',contextId:'c1'},bookIds:['A'],portfolioIds:[],tradeIds:null};
   const risk=setupRisk({api:async(path,body)=>{if(path==='portfolio/risk/catalog')return catalog;if(path==='portfolio/risk/jobs')return [];if(path==='portfolio/risk'){sent.push(body);return volReport;}throw Error('unexpected '+path);},
    act:async w=>w(),busy:()=>false,zone:()=>'UTC',profile:()=>'risk',canRun:()=>true,canRecordShockDefaults:()=>false,scope:()=>scope,onDenied(){},onChange(){}});
   const mountHost=document.createElement('div');document.body.append(mountHost);risk.mountInto(mountHost);
   await risk.open();
   const $=s=>document.querySelector(s);
   $('input[name=risk-choice][value=custom]').checked=true;
   $('input[name=risk-choice][value=custom]').dispatchEvent(new Event('change'));
   const volVisible=!$('#risk-vol-custom').hidden&&!$('#risk-vol-stress').hidden;
   const blankBeforeDefault=$('#risk-vol-basis').value===''&&$('#risk-vol-size').value==='';
   // Select surface, click explicit Use active default button (populates relative 0.05), stage it via Add button.
   $('#risk-vol-target').value=volTarget.id;$('#risk-vol-target').dispatchEvent(new Event('change'));
   const defaultBtnShown=!$('#risk-vol-use-default').hidden;
   $('#risk-vol-use-default').click();
   const afterDefault=[$('#risk-vol-basis').value,$('#risk-vol-size').value];
   $('#risk-vol-add').click();await new Promise(r=>setTimeout(r,10));
   // H2: Add clears target, basis, and size so clicking Run directly with ONLY staged shocks succeeds!
   const clearedAfterAdd=[$('#risk-vol-target').value,$('#risk-vol-basis').value,$('#risk-vol-size').value];
   const stagedFormValid=$('#risk-form').checkValidity();
   $('#risk-form').requestSubmit($('#risk-run'));
   await new Promise(r=>setTimeout(r,30));
   // Now also add a second shock (absolute 0.01) + relative volatility stress layer and submit both.
   $('#risk-vol-target').value=volTarget.id;$('#risk-vol-target').dispatchEvent(new Event('change'));
   $('#risk-vol-basis').value='absolute';$('#risk-vol-basis').dispatchEvent(new Event('change'));
   $('#risk-vol-size').value='0.01';$('#risk-vol-size').dispatchEvent(new Event('input'));
   $('#risk-vol-add').click();await new Promise(r=>setTimeout(r,10));
   $('#risk-vol-stress-target').value=volTarget.id;$('#risk-vol-stress-target').dispatchEvent(new Event('change'));
   $('#risk-vol-stress-basis').value='relative';$('#risk-vol-stress-basis').dispatchEvent(new Event('change'));
   $('#risk-vol-stress-size').value='0.10';
   $('#risk-vol-stress-add').click();await new Promise(r=>setTimeout(r,10));
   const formValid=$('#risk-form').checkValidity();
   $('#risk-form').requestSubmit($('#risk-run'));
   await new Promise(r=>setTimeout(r,30));
   const resultsHost=document.createElement('div');resultsHost.style.width='1000px';document.body.append(resultsHost);
   const results=setupRiskResults(resultsHost,()=>'UTC');
   results.show(risk.current());
   const graphicChoices=[...resultsHost.querySelectorAll('.risk-vol-results select[aria-label="Risk graphic"] option')].map(o=>o.value);
   const chartChoices=[...resultsHost.querySelectorAll('.risk-vol-results select[aria-label="Volatility measure and native unit"] option')].map(o=>o.textContent);
   const tableText=resultsHost.querySelector('.risk-vol-result-table').textContent;
   resultsHost.querySelector('button[data-risk-vol-factor="vol:def1:on:relative"]').click();
   const detailHeading=resultsHost.querySelector('.risk-vol-factor-detail h3').textContent;
   return {volVisible,blankBeforeDefault,defaultBtnShown,afterDefault,clearedAfterAdd,stagedFormValid,formValid,stagedSent:sent[0],sent:sent[1],graphicChoices,chartChoices,tableText,detailHeading};
  })()`);
  assert.equal(out.volVisible,true);
  assert.equal(out.blankBeforeDefault,true);
  assert.equal(out.defaultBtnShown,true);
  assert.deepEqual(out.afterDefault,['relative','0.05']);
  assert.deepEqual(out.clearedAfterAdd,['','',''],'Add volatility shock clears target, basis, and size');
  assert.equal(out.stagedFormValid,true,'staged vol shock alone validates cleanly');
  assert.deepEqual(out.stagedSent.volatilityBumps.map(b=>[b.basis,b.size]),[['relative','0.05']]);
  assert.equal(out.formValid,true,'vol-only custom scenario validates cleanly without requiring a curve bump');
  assert.deepEqual(out.sent.bumps,[]);
  assert.equal(out.sent.volatilityBumps.length,2);
  assert.deepEqual(out.sent.volatilityBumps.map(b=>[b.basis,b.size,b.convention]),[
   ['relative','0.05','parallel_vol_surface_relative_v1'],
   ['absolute','0.01','parallel_vol_surface_absolute_v1'],
  ]);
  assert.deepEqual(out.sent.volatilityStress.map(s=>[s.size,s.convention]),[['0.10','relative_annualized_volatility_parent_multiplicative_v1']]);
  assert.deepEqual(out.graphicChoices,['bar','heatmap'],'vol-only report includes bar/heatmap graphic selector');
  assert.equal(out.chartChoices.length,2);
  assert.match(out.chartChoices[0],/USD \/ vol pt/);
  assert.match(out.chartChoices[1],/USD \/ 1% vol/);
  assert.match(out.tableText,/Absolute \(vega\)/);
  assert.match(out.tableText,/Relative \(relative vega\)/);
  assert.match(out.detailHeading,/Relative vega/);
 });
});

test('carry-over clears hidden stale volatility inputs when bound surfaces disappear so curve runs still submit cleanly',{skip:!browserAvailable,timeout:browserTestTimeout},async()=>{
 const {readFile}=await import('node:fs/promises');
 const markup=(await readFile(new URL('../src/index.html',import.meta.url),'utf8')).replace(/<script\b[^>]*>[\s\S]*?<\/script>/g,'');
 await withBrowserPage(markup,async evaluate=>{
  const out=await evaluate(`(async()=>{
   const {setupRisk}=await import('/risk-view.js');
   const sent=[];
   const curveTarget={id:'gas:jan',label:'Gas · Jan 2027',coordinate:'market_quote',kind:'contract',unit:'USD/MMBtu',curves:['gas'],deliveryFrom:'2027-01-01',deliveryTo:'2027-02-01',factor:{coordinate:'market_quote',target:{kind:'contract',curve:{revision:'r1',code:'gas'},contract:{revision:'r1',id:'c1'}}}};
   const volTarget={id:'vol:def1:on',label:'Synthetic Gas Option (on)',target:{definitionRevisionId:'d1',product:{referenceCatalogId:'c1',referenceRevisionId:'r1',code:'on'}},
    surfaceRevisionId:'s1',bindingId:'b1',bindingRevision:1,productCode:'on',productName:'Synthetic Gas Option',definitionId:'def1',definitionVersion:1,definitionCode:'on_def',definitionName:'ON Def',
    model:'smile_quadratic_log_moneyness_v1',solverPolicy:'american_futures_option_crr_v1',activeSeriesCount:4,shockDefault:{id:'sd1',revision:2,basis:'relative',amount:'0.05'}};
   let hasVol=true,snap='s1';
   const makeCatalog=()=>({limits:{maxHoldingsBumps:16,maxBooksBumps:64,maxStress:16,maxParts:4},pricingPolicy:{futuresOptions:{scenarioPolicy:hasVol?'vol_surface_bound_v1':'option_implied_volatility_held_v1'}},
    scenarioTargets:[curveTarget],volSurfaceTargets:hasVol?[volTarget]:[],
    volatilityBumpConventions:{absolute:'parallel_vol_surface_absolute_v1',relative:'parallel_vol_surface_relative_v1'},
    volatilityStressConventions:{absolute:'annualized_volatility_parent_additive_v1',relative:'relative_annualized_volatility_parent_multiplicative_v1'},
    heldContractTargets:[],heldCurveTargets:[],heldContractsWithoutTarget:[],heldCurvesWithoutTarget:[],excludedPositions:[],
    bumpConvention:'symmetric_bump_v1',stressConvention:'parent_additive_v1',convention:'portfolio_instrument_repricing_v1',numericalPolicy:'exact_v1',
    context:{contextId:'c1',effectiveOn:'2026-10-16',knownAt:'2026-10-16T17:00:00Z',knownThrough:1},asOf:'2026-10-16T17:00:00Z'});
   const curveReport={context:{contextId:'c1'},snapshotId:'s2',scenario:{id:'base',depth:0,isBase:true},excludedPositions:[],projectionPolicies:[],
    heldInstruments:1,work:{positionCount:1,uniqueValuations:1,scenarioCount:3,preparationScenarioCount:1,rebuiltCurveNodes:0,reusedCurveNodes:0,repeatedInstrumentReferences:0,quantityApplications:1,unitPricerCalls:3},connectedScenarios:[],
    factors:[{factor:curveTarget,bump:'0.25',totals:[],positions:[]}]};
   const risk=setupRisk({api:async(path,body)=>{if(path==='portfolio/risk/catalog')return makeCatalog();if(path==='portfolio/risk/jobs')return [];if(path==='portfolio/risk'){sent.push(body);return curveReport;}throw Error('unexpected '+path);},
    act:async w=>w(),busy:()=>false,zone:()=>'UTC',profile:()=>'risk',canRun:()=>true,canRecordShockDefaults:()=>false,scope:()=>({context:{snapshotId:snap,contextId:'c1'},bookIds:['A'],portfolioIds:[],tradeIds:null}),onDenied(){},onChange(){}});
   const mountHost=document.createElement('div');document.body.append(mountHost);risk.mountInto(mountHost);
   await risk.open();
   const $=s=>document.querySelector(s);
   $('input[name=risk-choice][value=custom]').checked=true;
   $('input[name=risk-choice][value=custom]').dispatchEvent(new Event('change'));
   $('#risk-factor').value=curveTarget.id;$('#risk-factor').dispatchEvent(new Event('change'));
   $('#risk-bump').value='0.25';$('#risk-bump').dispatchEvent(new Event('input'));
   // Populate unstaged volatility inputs so carry-over must drop & clear them when surfaces disappear.
   $('#risk-vol-target').value=volTarget.id;$('#risk-vol-target').dispatchEvent(new Event('change'));
   $('#risk-vol-basis').value='relative';$('#risk-vol-basis').dispatchEvent(new Event('change'));
   $('#risk-vol-size').value='0.05';$('#risk-vol-size').dispatchEvent(new Event('input'));
   hasVol=false;snap='s2';
   risk.inputsChanged(true);
   await risk.open();
   const hiddenCleared=$('#risk-vol-custom').hidden&&$('#risk-vol-basis').value===''&&$('#risk-vol-size').value==='';
   const carriedText=$('#risk-carried').textContent;
   $('#risk-form').requestSubmit($('#risk-run'));
   await new Promise(r=>setTimeout(r,30));
   return {hiddenCleared,carriedText,sent:sent[0]};
  })()`);
  assert.equal(out.hiddenCleared,true,'disappeared surface hides container and clears basis/size');
  assert.match(out.carriedText,/Synthetic Gas Option/);
  assert.equal(out.sent.bumps.length,1);
  assert.equal(out.sent.volatilityBumps,undefined);
 });
});

test('Risk offers explicit Option volatility dynamics under vol_surface_bound_v1, labels Sticky-moneyness delta/gamma, and clears on switch to held IV',{skip:!browserAvailable,timeout:browserTestTimeout},async()=>{
 const {readFile}=await import('node:fs/promises');
 const markup=(await readFile(new URL('../src/index.html',import.meta.url),'utf8')).replace(/<script\b[^>]*>[\s\S]*?<\/script>/g,'');
 await withBrowserPage(markup,async evaluate=>{
  const out=await evaluate(`(async()=>{
   const {setupRisk}=await import('/risk-view.js');
   const {setupRiskResults}=await import('/risk-results-view.js');
   const sent=[];
   const curveTarget={id:'gas:jan',label:'Gas · Jan 2027',coordinate:'market_quote',kind:'contract',unit:'USD/MMBtu',curves:['gas'],deliveryFrom:'2027-01-01',deliveryTo:'2027-02-01',factor:{coordinate:'market_quote',target:{kind:'contract',curve:{revision:'r1',code:'gas'},contract:{revision:'r1',id:'c1'}}}};
   const volTarget={id:'vol:def1:on',label:'Synthetic Gas Option (on)',target:{definitionRevisionId:'d1',product:{referenceCatalogId:'c1',referenceRevisionId:'r1',code:'on'}},
    surfaceRevisionId:'s1',bindingId:'b1',bindingRevision:1,productCode:'on',productName:'Synthetic Gas Option',definitionId:'def1',definitionVersion:1,definitionCode:'on_def',definitionName:'ON Def',
    model:'smile_quadratic_log_moneyness_v1',solverPolicy:'american_futures_option_crr_v1',transportWingRule:'model_continuation_v1',activeSeriesCount:4,shockDefault:{id:'sd1',revision:2,basis:'relative',amount:'0.05'}};
   let surfaceBound=true,snap='s1';
   const makeCatalog=()=>({limits:{maxHoldingsBumps:16,maxBooksBumps:64,maxStress:16,maxParts:4},
    pricingPolicy:{futuresOptions:{scenarioPolicy:surfaceBound?'vol_surface_bound_v1':'option_implied_volatility_held_v1'}},
    scenarioTargets:[curveTarget],volSurfaceTargets:surfaceBound?[volTarget]:[],
    volatilityDynamicsChoices:surfaceBound?[{id:'sticky_strike_v1',label:'Sticky strike (v1)'},{id:'sticky_moneyness_model_v1',label:'Sticky moneyness (model v1)'}]:[],
    volatilityBumpConventions:{absolute:'parallel_vol_surface_absolute_v1',relative:'parallel_vol_surface_relative_v1'},
    volatilityStressConventions:{absolute:'annualized_volatility_parent_additive_v1',relative:'relative_annualized_volatility_parent_multiplicative_v1'},
    heldContractTargets:[],heldCurveTargets:[],heldContractsWithoutTarget:[],heldCurvesWithoutTarget:[],excludedPositions:[],
    bumpConvention:'symmetric_bump_v1',stressConvention:'parent_additive_v1',convention:'portfolio_instrument_repricing_v1',numericalPolicy:'exact_v1',
    context:{contextId:'c1',effectiveOn:'2026-10-16',knownAt:'2026-10-16T17:00:00Z',knownThrough:1},asOf:'2026-10-16T17:00:00Z'});
   const val={base:'100',up:'103',down:'97.5',upPnl:'3',downPnl:'-2.5',delta:'22',gamma:'4',display:{base:'100',up:'103',down:'97.5',upPnl:'3',downPnl:'-2.5',delta:'22',gamma:'4'},currency:'USD',currencyReference:{code:'usd'},deltaUnit:'USD / MMBtu',gammaUnit:'USD / MMBtu²'};
   const smReport={context:{contextId:'c1'},snapshotId:'s1',scenario:{id:'base',depth:0,isBase:true},excludedPositions:[],projectionPolicies:[],
    scenarioPolicy:'vol_surface_bound_v1',volatilityDynamics:'sticky_moneyness_model_v1',deltaMeasure:'sticky_moneyness_delta',gammaMeasure:'sticky_moneyness_gamma',
    heldInstruments:1,work:{positionCount:1,uniqueValuations:1,scenarioCount:3,preparationScenarioCount:1,rebuiltCurveNodes:0,reusedCurveNodes:0,repeatedInstrumentReferences:0,quantityApplications:1,unitPricerCalls:3},connectedScenarios:[],
    factors:[{factor:curveTarget,bump:'0.25',totals:[{bookId:'A',book:'Options desk',measure:'futures_option_pv',measureLabel:'Futures option PV',values:val}],positions:[]}]};
   const risk=setupRisk({api:async(path,body)=>{if(path==='portfolio/risk/catalog')return makeCatalog();if(path==='portfolio/risk/jobs')return [];if(path==='portfolio/risk'){sent.push(body);return smReport;}throw Error('unexpected '+path);},
    act:async w=>w(),busy:()=>false,zone:()=>'UTC',profile:()=>'risk',canRun:()=>true,canRecordShockDefaults:()=>false,scope:()=>({context:{snapshotId:snap,contextId:'c1'},bookIds:['A'],portfolioIds:[],tradeIds:null}),onDenied(){},onChange(){}});
   const mountHost=document.createElement('div');document.body.append(mountHost);risk.mountInto(mountHost);
   await risk.open();
   const $=s=>document.querySelector(s);
   const boxVisible=!$('#risk-vol-dynamics-box').hidden;
   const initialDynamics=$('#risk-vol-dynamics').value;
   $('#risk-vol-dynamics').value='sticky_moneyness_model_v1';
   $('#risk-vol-dynamics').dispatchEvent(new Event('change'));
   const helpText=$('#risk-vol-dynamics-help').textContent;
   $('input[name=risk-choice][value=custom]').checked=true;
   $('input[name=risk-choice][value=custom]').dispatchEvent(new Event('change'));
   $('#risk-factor').value=curveTarget.id;$('#risk-factor').dispatchEvent(new Event('change'));
   $('#risk-bump').value='0.25';$('#risk-bump').dispatchEvent(new Event('input'));
   $('#risk-form').requestSubmit($('#risk-run'));
   await new Promise(r=>setTimeout(r,30));
   const resultsHost=document.createElement('div');resultsHost.style.width='1000px';document.body.append(resultsHost);
   const results=setupRiskResults(resultsHost,()=>'UTC');
   results.show(risk.current());
   const metricButtons=[...resultsHost.querySelectorAll('button[data-risk-metric]')].map(b=>b.textContent);
   // Switching to held IV hides dynamics box and clears volatilityDynamics from subsequent requests.
   surfaceBound=false;snap='s2';
   risk.inputsChanged(true);
   await risk.open();
   const hiddenAfterSwitch=$('#risk-vol-dynamics-box').hidden&&$('#risk-vol-dynamics').value==='';
   const carriedNotice=$('#risk-carried').textContent;
   $('#risk-form').requestSubmit($('#risk-run'));
   await new Promise(r=>setTimeout(r,30));
   return {boxVisible,initialDynamics,helpText,firstSent:sent[0],metricButtons,hiddenAfterSwitch,carriedNotice,secondSent:sent[1]};
  })()`);
  assert.equal(out.boxVisible,true);
  assert.equal(out.initialDynamics,'','Option volatility dynamics starts blank (zero silent default)');
  assert.match(out.helpText,/Model continuation \(v1\)/);
  assert.equal(out.firstSent.volatilityDynamics,'sticky_moneyness_model_v1');
  assert.ok(out.metricButtons.includes('Sticky-moneyness delta'));
  assert.ok(out.metricButtons.includes('Sticky-moneyness gamma'));
  assert.equal(out.hiddenAfterSwitch,true);
  assert.match(out.carriedNotice,/Sticky moneyness \(model v1\)/);
  assert.doesNotMatch(out.carriedNotice,/sticky_moneyness_model_v1/);
  assert.equal(out.secondSent.volatilityDynamics,undefined);
 });
});
