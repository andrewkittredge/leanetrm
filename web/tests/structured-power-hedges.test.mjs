import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";

test(
  "hedge workspace uses explicit native scope and displays backend net results without browser aggregation",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<main id="host"></main>', async (evaluate) => {
      const result = await evaluate(
        `(async()=>{const {setupStructuredPowerHedges}=await import('/structured-power-hedges-view.js');const host=document.getElementById('host'),calls=[];let last=Promise.resolve(),bad=false,error='';const api=async(path,body)=>{calls.push({path,body:structuredClone(body)});if(path==='physical/power-trades/catalog')return {snapshotId:'s',contextId:'certified',books:[{id:'b',name:'Synthetic book'}]};if(path==='portfolio/risk/scope')return {snapshotId:'s',contextId:'certified',trades:[{tradeId:'h',tradeReference:'HEDGE1',bookId:'b',product:'futures_option',available:true},{tradeId:'thermal',tradeReference:'OPTION2',bookId:'b',product:'heat_rate_call',available:true},{tradeId:'wrong',tradeReference:'REC1',bookId:'b',product:'rec_forward',available:true}],nextOffset:null};if(path==='portfolio/risk/catalog')return {pricingPolicy:{version:'explicit'},numericalPolicy:'exact_rational_portfolio_repricing_v1',bumpConvention:'absolute_symmetric_v1',context:{contextId:'certified'},scenarioTargets:[{id:'f',label:'Synthetic energy',unit:'USD/MWh',kind:'delivery_bucket',factor:{coordinate:'curve',target:{kind:'delivery_bucket',contractId:'c'}}}]};if(path==='time/inspect')return {candidates:body.localTime==='2026-11-01T01:30'?[{instant:'2026-11-01T06:30:00Z',offset:'-05:00'},{instant:'2026-11-01T07:30:00Z',offset:'-06:00'}]:[{instant:'2026-11-01T08:30:00Z',offset:'-06:00'}]};if(path==='amounts/display')return body.map(x=>x.value);if(path.endsWith('/hedges'))return {convention:body.convention,aggregationPolicy:body.aggregationPolicy,operatingTradeId:'o',hedgeTradeIds:['h'],valuation:{snapshotId:'s',context:{contextId:bad?'other-certificate':'certified'}},baseValues:[{role:'operating',measure:'remaining_operating_value',currency:{code:'usd'},value:'81/10'}],priceChanges:[{factor:'f',currency:{code:'usd'},deltaUnit:{order:1},gammaUnit:{order:2},operating:{upPnl:'5',downPnl:'-5',delta:'5',gamma:'0'},hedges:{upPnl:'-4',downPnl:'4',delta:'-4',gamma:'0'},net:{upPnl:'7/11',downPnl:'-7/11',delta:'7/11',gamma:'0'}}]};throw Error(path);};const widget=setupStructuredPowerHedges(host,{zone:()=> 'America/Chicago',api,act:work=>last=work().catch(e=>{error=e.message;}),busy:()=>false,source:()=>({snapshotId:'s',contextKey:'working'}),selected:()=>({tradeId:'o',bookId:'b',tradeReference:'RIGHT1'})});const control=t=>[...host.querySelectorAll('label')].find(x=>x.firstChild.textContent===t).querySelector('input,select');const click=async t=>{[...host.querySelectorAll('button')].find(x=>x.textContent===t).click();await last;};const set=(t,v)=>{const n=control(t);n.value=n.type==='datetime-local'?v.replace(/Z$/,''):v;n.dispatchEvent(new Event('change',{bubbles:true}));};await click('Load hedge books');const blank=control('Hedge report books').selectedOptions.length===0;control('Hedge report books').options[0].selected=true;await click('Load financial hedge choices');set('Financial hedge trades','h');await click('Load shared factor choices');set('Shared price factor','f');set('Absolute symmetric bump','1.000000000001');set('Hedge numerical policy','exact_rational_portfolio_repricing_v1');set('Hedge pricing policy','selected_catalog_policy');set('Hedge aggregation policy','shared_price_changes_v1');set('Hedge report convention','operating_right_price_hedge_v1');set('Factor bucket from','2026-11-01T01:30');set('Factor bucket exclusive end','2026-11-01T02:30');await click('Calculate price hedge report');const offsets=control('Factor bucket from').parentElement.querySelector('select');offsets.value='2026-11-01T06:30:00Z';offsets.dispatchEvent(new Event('change',{bubbles:true}));await click('Calculate price hedge report');const shown=host.textContent.includes('7/11'),summary=host.textContent.includes('RIGHT1');offsets.value='2026-11-01T07:30:00Z';offsets.dispatchEvent(new Event('change',{bubbles:true}));const offsetInvalidated=!host.textContent.includes('7/11');bad=true;set('Absolute symmetric bump','2');await click('Calculate price hedge report');return {offsetInvalidated,rejected:error.includes('certified context')&&!host.textContent.includes('7/11'),blank,optionHedges:[...control('Financial hedge trades').options].map(x=>x.value),wrongOffered:[...control('Financial hedge trades').options].some(x=>x.value==='wrong'),request:calls.find(x=>x.path.endsWith('/hedges')).body,scope:calls.find(x=>x.path==='portfolio/risk/catalog').body,net:shown,summary};})()`,
      );
      assert.equal(
        result.offsetInvalidated,
        true,
        "a different repeated-hour choice invalidates the report",
      );
      assert.equal(
        result.request.bumps[0].factor.target.from,
        "2026-11-01T06:30:00Z",
      );
      assert.equal(
        result.rejected,
        true,
        "a result from another certified context must never be displayed",
      );
      assert.equal(result.blank, true);
      assert.deepEqual(result.optionHedges, ["h", "thermal"]);
      assert.equal(result.wrongOffered, false);
      assert.deepEqual(result.request.hedgeTradeIds, ["h"]);
      assert.deepEqual(result.request.bookIds, ["b"]);
      assert.deepEqual(result.scope.tradeIds, ["o", "h"]);
      assert.equal(result.request.context.contextId, "certified");
      assert.equal(result.request.bumps[0].size, "1.000000000001");
      assert.equal(result.request.pricingPolicy.version, "explicit");
      assert.equal(result.net, true);
      assert.equal(result.summary, true);
    }),
);
