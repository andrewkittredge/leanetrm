import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";

test(
  "LNG history pages and filters records, opens evidence, and lists each document/payment child separately",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<div id="host"></div>', async (evaluate) => {
      await evaluate(`(async()=>{
  const {renderLngCashSummary}=await import('/lng-cash-summary.js');
  window.until=async f=>{for(let n=0;n<200;n++){if(f())return;await new Promise(r=>setTimeout(r,10));}throw Error('History did not become ready: '+f.toString());};
  const certificates=Array.from({length:55},(_,i)=>({id:'certificate-'+i,business_key:'Certificate '+i,revision:1,stage:'discharge',original_quantity:'980',quantity_code:'synthetic_mass',conversion_code:'factor_b',gross_energy:'49000',quality:'conforming',completed_at:'2021-01-16T00:00:00Z',quality_evidence:'Synthetic evidence '+i}));
  const detail={quantityOptions:['factor_b','factor_a'].map(conversion_code=>({code:'synthetic_mass',commodity_name:'Synthetic_LNG',basis_code:'discharge_mass',symbol:'t',conversion_code,energy_per_mass:'50'})),context:{effectiveOn:'2021-01-16'},display:{quantityUnit:'MMBtu',currency:'USD'},physical:{forecastEnergy:'49000',loadEnergy:'50000',dischargeEnergy:'49000'},cash:{determined:'-490000',paid:'-490000',payable:'0',receivable:'0',unissuedPayable:'0',unissuedReceivable:'0',components:[]},state:{contract:{billable_stage:'discharge',title_clause:'load',risk_clause:'discharge'},components:[],certificates,
   determinations:[{id:'d1',business_key:'Cash A',effective_at:'2021-01-16T00:00:00Z'},{id:'d2',business_key:'Cash B',effective_at:'2021-01-16T00:00:00Z'}],documents:[{id:'doc',business_key:'Invoice',slot:1,determinations:['d1','d2'],adjusts:[],effective_at:'2021-01-16T00:00:00Z',evidence:'Synthetic invoice'}],cashPayments:[{id:'pay',business_key:'Transfer',slot:1,amount:'-490000',allocations:[{determinationId:'d1',amount:'-489000'},{determinationId:'d2',amount:'-1000'}],effective_at:'2021-01-16T00:00:00Z',evidence:'Synthetic transfer'}],creditApplications:[]}};
  window.dispose=renderLngCashSummary(document.querySelector('#host'),detail,'UTC','delivery','synthetic_trade');
 })()`);
      assert.equal(
        await evaluate(
          "!!document.querySelector('[data-lng-table=certificates] .table-search')",
        ),
        true,
        "history has the shared filter controls",
      );
      await evaluate(
        "until(()=>document.querySelectorAll('[data-lng-table=certificates] .tabulator-row').length>0)",
      );
      assert.ok(
        await evaluate(
          "document.querySelectorAll('[data-lng-table=certificates] .tabulator-row').length<=25",
        ),
      );
      await evaluate(
        "document.querySelector('[data-lng-table=certificates] [data-page=last]').click();until(()=>document.querySelectorAll('[data-lng-table=certificates] .tabulator-row').length===5)",
      );
      await evaluate(
        "{const f=document.querySelector('[data-lng-table=certificates] .table-search');f.value='Certificate 53';f.dispatchEvent(new Event('input'));}until(()=>document.querySelectorAll('[data-lng-table=certificates] .tabulator-row').length===1)",
      );
      await evaluate(
        "document.querySelector('[data-lng-table=certificates] .tabulator-row').click();until(()=>document.querySelector('[data-lng-record]').textContent.includes('Synthetic evidence 53'))",
      );
      assert.match(
        await evaluate(
          "document.querySelector('[data-lng-record]').textContent",
        ),
        /Synthetic evidence 53/,
      );
      const evidence = await evaluate(
        "document.querySelector('[data-lng-record]').textContent",
      );
      assert.match(
        evidence,
        /980 · Choice 2 · Synthetic LNG · Discharge Mass · t/,
      );
      assert.match(evidence, /50 MMBtu\/t/);
      assert.doesNotMatch(evidence, /synthetic_mass|factor_a|factor_b/);
      await evaluate(
        "document.querySelector('[data-section=obligations]').open=true;document.querySelector('[data-section=payments]').open=true;until(()=>document.querySelectorAll('[data-lng-table=allocations] .tabulator-row').length===2)",
      );
      assert.deepEqual(
        await evaluate(
          "[...document.querySelectorAll('[data-lng-table=allocations] .tabulator-row')].map(r=>r.textContent)",
        ),
        ["TransferCash A-489000", "TransferCash B-1000"],
      );
      assert.deepEqual(
        await evaluate(
          "[...document.querySelectorAll('[data-lng-table=document-items] .tabulator-row')].map(r=>r.textContent)",
        ),
        ["InvoiceCash A", "InvoiceCash B"],
      );
      assert.equal(
        await evaluate(
          "document.querySelector('[data-lng-table=allocations] [aria-label=\"Filter Amount\"]').tagName",
        ),
        "INPUT",
        "cash amounts offer exact numerical comparison filters",
      );
      await evaluate(
        "{const f=document.querySelector('[data-lng-table=allocations] [aria-label=\"Filter Amount\"]');f.value='>=-1000';f.dispatchEvent(new Event('input'));}until(()=>document.querySelectorAll('[data-lng-table=allocations] .tabulator-row').length===1)",
      );
      assert.equal(
        await evaluate(
          "document.querySelector('[data-lng-table=allocations] .tabulator-row').textContent",
        ),
        "TransferCash B-1000",
      );
      await evaluate("dispose()");
    }),
);
