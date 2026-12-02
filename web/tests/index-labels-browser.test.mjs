import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";

test(
  "index names replace technical codes throughout the publication editor without merging equal names",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await withBrowserPage(
      '<link rel="stylesheet" href="/vendor/tabulator.css"><link rel="stylesheet" href="/app.css"><main id="host"></main>',
      async (evaluate) => {
        await evaluate(`(async()=>{
   const {setupPricePublications}=await import('/price-publications-view.js');
   const revision={catalogId:'reference-catalog',revisionId:'reference-version'},ref=code=>({revision,code});
   window.requests=[];window.errors=[];window.running=Promise.resolve();
   window.catalog={catalogId:'market-catalog',references:revision,canEdit:true,canIngest:false,
    publishers:[{key:{catalogId:'market-catalog',id:'publisher',version:1},name:'Synthetic publisher'}],publications:[],
    commodities:[{reference:ref('synthetic_gas'),name:'Natural gas'}],
    indices:Array.from({length:27},(_,n)=>({key:ref('synthetic_index_'+n),commodity:ref('synthetic_gas'),location:ref('synthetic_hub'),
     quote:ref('synthetic_quote'),unit:{},unitLabel:'USD / MMBtu',commodityName:'Natural gas',locationName:'Regional hub',
     name:n<25?'Regional assessment '+(n+1):'Shared assessment'})),
    calendars:[{reference:ref('synthetic_calendar'),name:'Publication days'}],clocks:[{reference:ref('synthetic_clock'),name:'UTC'}],sources:[],implementations:['gas_daily_explicit_v1']};
   const api=async(path,body)=>{requests.push({path,body:structuredClone(body)});if(path.startsWith('price-publications?'))return structuredClone(catalog);
    if(path==='price-publications/save'){catalog.publications.push(body.definition);return body.definition;}throw Error(path);};
   const options={api,snapshot:()=> 'close',context:()=>({snapshotId:'close'}),identity:()=> 'synthetic-person',zone:()=> 'UTC',historical:()=>false,busy:()=>false,
    act:work=>window.running=Promise.resolve().then(work).catch(error=>errors.push(error.message)),confirm:async()=>true};
   window.editor=setupPricePublications(document.querySelector('#host'),options);await editor.load();
  })()`);
        assert.deepEqual(await evaluate("errors"), []);
        const text = await evaluate(
          "document.querySelector('#host').innerText",
        );
        assert.doesNotMatch(
          text,
          /synthetic_index_|synthetic_gas|synthetic_hub|synthetic_quote/,
        );
        assert.match(text, /Regional assessment 1/);
        assert.match(text, /Regional hub/);
        assert.equal(
          await evaluate(
            "document.querySelectorAll('[data-index=synthetic_index_25], [data-index=synthetic_index_26]').length",
          ),
          2,
        );
        assert.equal(
          await evaluate(
            "document.querySelectorAll('a[href*=synthetic_index_26]').length",
          ),
          2,
          "links keep their exact identifier",
        );
        await evaluate(`(()=>{
   const set=(id,value)=>{const field=document.getElementById(id);field.value=value;field.dispatchEvent(new Event('change',{bubbles:true}));};
   set('price-publications-name','Synthetic regional report');set('price-publications-publisher','publisher:1');
   set('price-publications-implementation','gas_daily_explicit_v1');set('price-publications-calendar','synthetic_calendar');set('price-publications-clock','synthetic_clock');
   document.querySelector('#price-publications-commodities input').click();
   document.querySelector('[data-index=synthetic_index_26]').click();
   const row=document.querySelector('[data-index=synthetic_index_26]').closest('tr');
   row.querySelector('input[aria-label$="vendor symbol"]').value='SYN';row.querySelector('input[aria-label$="statistic"]').value='Daily assessment';
   document.querySelector('#price-publications-form').requestSubmit();return running;
  })()`);
        assert.deepEqual(await evaluate("errors"), []);
        assert.equal(
          await evaluate(
            "requests.find(r=>r.path==='price-publications/save').body.definition.indices[0].key.code",
          ),
          "synthetic_index_26",
        );
      },
    );
  },
);

test(
  "captured power and unavailable settlement choices use readable labels while retaining exact values",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  async () => {
    await withBrowserPage(
      '<div id="capture"></div><div id="settlement"></div>',
      async (evaluate) => {
        const result = await evaluate(`(async()=>{
   const {setupPowerPublicationPreview}=await import('/power-publication-preview.js');
   const {mountPriceSettlement}=await import('/price-settlement.js');
   const key={revision:{catalogId:'synthetic_refs',revisionId:'synthetic_version'},code:'synthetic_power_index'};
   const publication={key:{catalogId:'synthetic_market',id:'publication',version:1},implementation:'power_placeholder_v1',indices:[{key}]};
   const options={zone:()=> 'UTC',api:async()=>({}),identity:()=> 'person',snapshot:()=> 'frame',historical:()=>false,busy:()=>false,act:async work=>work()};
   setupPowerPublicationPreview(document.querySelector('#capture'),options,()=>publication,ref=>ref.code===key.code?'Regional hourly price':'Unavailable').reset();
   const settlement=mountPriceSettlement(document.querySelector('#settlement'),'sample',{enabled:()=>true,indices:()=>[],changed(){}});
   settlement.restore({mode:'override',index:'synthetic_saved_index',projectionPolicy:'forward_curve_no_basis_v1'});
   const index=document.querySelector('#power-publication-index'),retained=document.querySelector('#sample-settlement-index');
   return{power:[...index.options].filter(o=>o.value).map(o=>[o.value,o.textContent]),retained:[...retained.options].filter(o=>o.value).map(o=>[o.value,o.textContent,o.disabled])};
  })()`);
        assert.deepEqual(result.power, [
          ["synthetic_power_index", "Regional hourly price"],
        ]);
        assert.deepEqual(result.retained, [
          [
            "synthetic_saved_index",
            "Synthetic Saved Index · unavailable here",
            true,
          ],
        ]);
      },
    );
  },
);
