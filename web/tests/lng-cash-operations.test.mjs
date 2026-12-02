import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";

const energy = {
  code: "synthetic_energy",
  commodity_name: "Synthetic_LNG",
  basis_code: "gross_energy",
  unit_code: "mmbtu",
  symbol: "E_A",
  conversion_code: null,
};
const factor = (code) => ({
  code: "synthetic_mass",
  commodity_name: "Synthetic_LNG",
  basis_code: "discharge_mass",
  unit_code: "metric_tonne",
  symbol: "t",
  conversion_code: code,
  energy_per_mass: "50",
});
for (const example of [
  {
    name: "direct energy",
    stage: "load",
    choices: [energy],
    code: "synthetic_energy",
    unit: "mmbtu",
    conversion: null,
    label: "Synthetic LNG · Gross Energy · E_A",
  },
  {
    name: "equal conversion names",
    stage: "discharge",
    choices: [factor("factor_a"), factor("factor_b")],
    code: "synthetic_mass",
    unit: "metric_tonne",
    conversion: "factor_b",
    label:
      "Choice 2 · Synthetic LNG · Discharge Mass · t · Gross energy factor: 50 MMBtu/t",
  },
  {
    name: "reordered equal conversion names",
    stage: "discharge",
    choices: [factor("factor_b"), factor("factor_a")],
    code: "synthetic_mass",
    unit: "metric_tonne",
    conversion: "factor_b",
    label:
      "Choice 2 · Synthetic LNG · Discharge Mass · t · Gross energy factor: 50 MMBtu/t",
  },
])
  test(
    "a complete LNG certificate keeps its exact references and readable choice: " +
      example.name,
    { skip: !browserAvailable, timeout: browserTestTimeout },
    () =>
      withBrowserPage(
        '<div id="host"></div><div id="editor-shelf"></div>',
        async (evaluate) => {
          const result = await evaluate(`(async()=>{
  const {setupLngCashOperations}=await import('/lng-cash-operations.js');const calls=[],example=${JSON.stringify(example)};
  const detail={context:{effectiveOn:'2021-01-16'},historical:false,display:{quantityUnit:'MMBtu',currency:'USD'},
   state:{version:0,canWrite:true,head:{revision:1},contract:{billable_stage:'load',title_clause:'load',risk_clause:'load'},components:[],certificates:[],determinations:[],documents:[],cashPayments:[],creditApplications:[]},
   quantityOptions:example.choices,physical:{forecastEnergy:'49000',loadEnergy:null,dischargeEnergy:null},
   cash:{determined:'0',paid:'0',payable:'0',receivable:'0',unissuedPayable:'0',unissuedReceivable:'0',components:[]}};
  const api=async(path,body)=>{calls.push({path,body});if(path==='lng/cash/read')return detail;if(path==='time/inspect')return{candidates:[{instant:body.localTime+':00Z',offset:'+00:00'}]};if(path==='lng/cash/certificate/preview')return{previewHash:'reviewed',calculation:{data:{stage:body.stage,grossEnergy:'50000'},unchanged:false}};throw Error('Unexpected '+path);};
  let work;const page=setupLngCashOperations({api,act:f=>work=f(),busy:()=>false,actor:()=> 'synthetic_operator',zone:()=> 'UTC',context:()=>({knowledgeMode:'current'}),retained:()=>undefined,host:()=>document.querySelector('#host'),queue:async()=>{},pending:()=>undefined,changed(){}});
  await page.open('synthetic_trade','2021-01-16');const form=document.querySelector('[data-command]');
  for(const [name,value] of [['kind','certificate'],['businessKey','synthetic_certificate'],['effectiveAt','2021-01-16T15:00'],['evidence','Synthetic evidence'],['stage',example.stage],['previous','none'],['quantitySpec',JSON.stringify([example.code,example.conversion])],['quantity','50000'],['quality','conforming'],['qualityEvidence','Synthetic quality'],['completedAt','2021-01-05T00:00']]){
   const input=form.querySelector('[name='+name+']');input.value=value;input.dispatchEvent(new Event('input',{bubbles:true}));input.dispatchEvent(new Event('change',{bubbles:true}));
  }
  const invalid=[...form.querySelectorAll(':invalid')].map(input=>input.name||input.getAttribute('aria-label'));
  form.requestSubmit();await work;return{quantityLabel:form.querySelector('[name=quantitySpec]').selectedOptions[0].textContent,invalid,preview:calls.find(c=>c.path==='lng/cash/certificate/preview')?.body??null,enabled:!form.querySelector('[data-record]').disabled};
 })()`);
          assert.equal(result.quantityLabel, example.label);
          assert.equal(result.preview.quantityCode, example.code);
          assert.equal(result.preview.quantityUnit, example.unit);
          assert.deepEqual(result.invalid, []);
          assert.equal(result.enabled, true);
          assert.equal(result.preview.quantity, "50000");
          assert.equal(result.preview.conversionCode, example.conversion);
          assert.equal(result.preview.previousCertificateId, null);
        },
      ),
  );
