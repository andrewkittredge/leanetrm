import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";

test(
  "published curve choices use their names and versions, keep collisions distinct and submit exact references and weights",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<main id="host"></main>', async (evaluate) => {
      const result = await evaluate(`(async()=>{
  const {setupCurveBlend}=await import('/curve-blend.js');
  const sources=['curve_a','curve_b'].map(curveId=>({name:'north_hub',label:'north_hub ('+curveId+') · v2 · output_node',reference:{catalogId:'catalog',curveId,version:2,outputNode:'output_node'}})),before=JSON.stringify(sources);let request;
  const view=setupCurveBlend(value=>request=value,()=>{});document.getElementById('host').append(view.element);view.catalog(sources,[{value:'exact_sum_v1',label:'Weighted sum'}],[{value:'exact_periods_v1',label:'Exact periods'}]);
  const select=document.querySelector('.curve-blend-source'),labels=[...select.options].filter(o=>o.value).map(o=>o.textContent);select.value='1';document.querySelector('.curve-blend-weight').value='9007199254740993000001/7';document.getElementById('curve-blend-aggregation').value='exact_sum_v1';document.getElementById('curve-blend-alignment').value='exact_periods_v1';document.getElementById('curve-blend-build').click();
  return {labels,request,unchanged:before===JSON.stringify(sources)};
 })()`);
      assert.deepEqual(result.labels, [
        "Choice 1 · North Hub · Version 2",
        "Choice 2 · North Hub · Version 2",
      ]);
      assert.deepEqual(result.request, {
        aggregation: "exact_sum_v1",
        alignment: "exact_periods_v1",
        inputs: [
          {
            source: {
              catalogId: "catalog",
              curveId: "curve_b",
              version: 2,
              outputNode: "output_node",
            },
            weight: "9007199254740993000001/7",
          },
        ],
      });
      assert.equal(result.unchanged, true);
    }),
);

test(
  "booking choices with identical names keep readable, distinct labels and exact party revisions",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<div id="sample-trade-terms"></div>', async (evaluate) => {
      const result = await evaluate(`(async()=>{
  const {tradeAnnotations}=await import('/trade-annotations.js');
  const parties=[{id:'party-a',revision:2,code:'party_a',name:'same_party'},{id:'party-b',revision:2,code:'party_b',name:'same_party'}];
  const before=JSON.stringify(parties),view=tradeAnnotations('sample',()=> 'UTC');
  view.populate({id:'actor',revision:1,code:'actor',name:'Synthetic trader'},{legalEntities:parties,counterparties:parties});
  const select=document.getElementById('sample-counterparty'),rows=[...select.options].filter(o=>o.value).map(o=>({label:o.textContent,value:o.value}));
  select.value=rows[1].value;
  return {rows,selected:JSON.parse(select.value),unchanged:before===JSON.stringify(parties)};
 })()`);
      assert.equal(new Set(result.rows.map((r) => r.label)).size, 2);
      for (const row of result.rows) {
        assert.match(row.label, /^Choice [12] · Same Party · revision 2/);
        assert.doesNotMatch(row.label, /_|party-[ab]/);
      }
      assert.deepEqual(result.selected, ["party-b", 2]);
      assert.equal(result.unchanged, true);
    }),
);

test(
  "saved curve definitions with equal display names remain distinguishable and open their exact definitions",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<main id="host"></main>', async (evaluate) => {
      const result = await evaluate(`(async()=>{
  const {setupCurveDefinitionEditor}=await import('/curve-definition-editor.js');
  const definitions=['first_curve','second_curve'].map((code,i)=>({id:'definition-'+i,version:1,generation:1,state:'published',mappingGeneration:1,definition:{code,name:'shared_curve',contractKind:'interest_rate',contracts:null}}));
  const api=async path=>path==='curve-definitions/catalog'?{choices:[],maximumContracts:120,references:{commodityLocations:[],quotes:{},profiles:{},targets:{},futuresProducts:{},sources:[],currencies:[]}}:path==='date-schedules'?{contractDefinitions:[]}:{definitions,canEdit:false,canPublish:false};
  const view=setupCurveDefinitionEditor(api,work=>work(),()=> 'close',()=> 'UTC',()=>false);document.getElementById('host').append(view.element);await view.load();
  return [...document.querySelectorAll('#curve-definition-list .shortcut-saved-row')].map(row=>{const label=row.querySelector('strong').textContent;row.querySelector('button').click();return {label,code:document.getElementById('curve-definition-code').value};});
 })()`);
      assert.equal(new Set(result.map((r) => r.label)).size, 2);
      assert.deepEqual(
        result.map((r) => r.code),
        ["first_curve", "second_curve"],
      );
      for (const row of result) {
        assert.match(row.label, /^Choice [12] · Shared Curve$/);
        assert.doesNotMatch(row.label, /_|definition-/);
      }
    }),
);

test(
  "crude pricing sources keep exact keys and distinguish readable names",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<main id="crude-setup-page"></main>', async (evaluate) => {
      const rows = await evaluate(`(async()=>{
  const {setupCrudeConfiguration}=await import('/crude-setup-editor.js');
  const sources=['first_curve','second_curve'].map(curve=>({definitionRevisionId:'revision',curve,name:'shared_assessment'}));
  const catalog={sideCalendars:[],contextSetups:[],proposals:[],versions:[],proposal:null,clocks:[],quantityPolicies:[],fieldDescriptions:{},canSave:true,canPublish:false,sources,deliveryReferences:{catalogId:'catalog',revisionId:'references',commodities:[],grades:[],locations:[],deliveryPoints:[],quantities:[],units:[],clocks:[]}};
  const view=setupCrudeConfiguration({api:async()=>catalog,act:work=>work(),busy:()=>false,actor:()=> 'actor',historical:()=>false,source:()=>({snapshotId:'close'}),marketLabel:()=> 'Working prices',zone:()=> 'UTC'});await view.load();
  return [...document.getElementById('cs-source').options].filter(o=>o.value).map(o=>({value:JSON.parse(o.value),label:o.textContent}));
 })()`);
      assert.deepEqual(
        rows.map((r) => r.value),
        [
          ["revision", "first_curve"],
          ["revision", "second_curve"],
        ],
      );
      assert.equal(new Set(rows.map((r) => r.label)).size, 2);
      for (const row of rows)
        assert.match(row.label, /^Choice [12] · Shared Assessment$/);
    }),
);

test(
  "LNG cargo details display readable terms without rewriting their original values",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<main id="lng-page"></main>', async (evaluate) => {
      const result = await evaluate(`(async()=>{
  const {setupPhysicalLng}=await import('/physical-lng-editor.js');
  const terms={loadFrom:'2027-01-03T00:00:00Z',loadTo:'2027-01-04T00:00:00Z',dischargeFrom:'2027-01-10T00:00:00Z',dischargeTo:'2027-01-11T00:00:00Z',paymentAt:'2027-02-01',physical:{loadFacility:'north_terminal',loadCustody:'north_custody',dischargeFacility:'south_terminal',dischargeCustody:'south_custody'},quantity:'980.125',quantityUnit:'metric_tonne',conversionCode:'cargo_energy_factor',incoterms:{edition:'incoterms_2020',rule:'incoterms_2020_cif',namedPlace:'south_port'},direction:'receive',considerationDirection:'pay',fixedPrice:'10.25001',profile:'fixed_gross_discharge_energy_v1'};
  const before=JSON.stringify(terms),requests=[],catalog={referenceCatalogId:'catalog',referenceRevisionId:'revision',sideCalendars:[],books:[],legalEntities:[],counterparties:[],profiles:[],commodities:[],products:[],custodyPoints:[],locations:[],quantities:[],units:[],clocks:[],conversions:[],incotermsEditions:[],incotermsRules:[],canBook:true};
  const api=async(path,body)=>{requests.push({path,body});return path==='lng/references'?catalog:path==='lng/directory'?{trades:[]}:{terms,revision:2,valuation:{presentValue:'49000.125',currency:'USD',energyQuantity:'9800',energyUnit:'MMBtu',sides:[{role:'physical_delivery',presentValue:'49000.125'}]}};};
  const view=setupPhysicalLng({api,act:work=>work(),source:()=>({snapshotId:'close'}),historical:()=>false,actor:()=> 'actor',zone:()=> 'UTC',busy:()=>false,canBook:()=>true});await view.inspect('exact-trade');
  return {text:document.getElementById('lng-terms').textContent,sides:document.getElementById('lng-sides').textContent,unchanged:before===JSON.stringify(terms),trade:requests.find(r=>r.path==='lng/editor').body.tradeId};
 })()`);
      assert.doesNotMatch(result.text, /_/);
      assert.match(result.text, /North Terminal/);
      assert.match(result.text, /Cargo Energy Factor/);
      assert.match(result.text, /980\.125/);
      assert.match(result.text, /10\.25001/);
      assert.match(result.text, /9800 MMBtu/);
      assert.match(result.sides, /Physical Delivery/);
      assert.equal(result.unchanged, true);
      assert.equal(result.trade, "exact-trade");
    }),
);

test(
  "operating price choices format named components while preserving exact units and keys",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<main id="sides"></main>', async (evaluate) => {
      const result = await evaluate(`(async()=>{
  const {setupOperatingSideCards}=await import('/structured-power-sides-view.js');
  const host=document.getElementById('sides'),catalog={maximumSides:8,compositionImplementation:'operating_side_composition_v2',paymentImplementation:'monthly_payment_date_rules_v1',sideChoices:['discharging_energy','charging_energy'].map(code=>({kind:'battery',code,label:code,quantityKind:'energy',allowedKinds:['payment','delivery']})),quotes:[{code:'energy_quote',label:'energy_quote · usd per native_energy × 1/1000',quantityCode:'native_energy',currencyCode:'usd',multiplier:'1/1000'}],priceContracts:[{curveCode:'north_power',curveName:'north_hub_power',contractId:'contract-exact',quoteCode:'energy_quote',quantityCode:'native_energy',currencyCode:'usd',deliveryFrom:'2027-01-01',deliveryTo:'2027-02-01',definitionRevisionId:'revision',label:'north_hub_power · 2027-01-01 to 2027-02-01 · USD/E_A',priceUnitLabel:'USD/E_A'}]};
  const before=JSON.stringify(catalog),view=setupOperatingSideCards(host,{catalog:()=>catalog,context:()=>({kind:'battery',energy:'native_energy',fuel:'',right:'',currency:'usd'}),changed:()=>{}});view.setEnabled(true);[...host.querySelectorAll('button')].find(b=>b.textContent==='Use battery sale/purchase payment preset').click();
  const field=title=>[...host.querySelector('[data-operating-side]').querySelectorAll('label')].find(n=>n.firstChild.textContent===title).querySelector('select');
  return {quote:[...field('Fixed-price quote').options].find(o=>o.value).textContent,quoteValue:[...field('Fixed-price quote').options].find(o=>o.value).value,contract:[...field('Market contract').options].find(o=>o.value).textContent,contractValue:JSON.parse([...field('Market contract').options].find(o=>o.value).value),unchanged:before===JSON.stringify(catalog)};
 })()`);
      assert.equal(
        result.quote,
        "Energy Quote · USD per Native Energy × 1/1000",
      );
      assert.equal(result.quoteValue, "energy_quote");
      assert.equal(
        result.contract,
        "North Hub Power · 2027-01-01 to 2027-02-01 · USD/E_A",
      );
      assert.deepEqual(result.contractValue, ["north_power", "contract-exact"]);
      assert.equal(result.unchanged, true);
    }),
);

test(
  "native market details use readable labels and retain the exact source when deriving a curve",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<main id="host"></main>', async (evaluate) => {
      const result = await evaluate(`(async()=>{
  const {setupNativeCurveInspector}=await import('/native-curve-inspector.js');
  const workspace={definitions:{curves:[{code:'north_hub',commodity_code:'natural_gas',location_code:'north_hub',quote_code:'gas_quote',profile_code:'all_days',settlement_target_code:'daily_index',rule:'direct_price',direct_source_code:'daily_source',direct_role:'daily_settlement'}],curve_members:[],contracts:[],curve_inputs:[]}},before=JSON.stringify(workspace);
  let selected;const view=setupNativeCurveInspector(()=>{},code=>selected=code,()=>false,x=>x);document.getElementById('host').append(view.element);view.show(workspace,{curve:'north_hub',reason:'Retained immutable source'},'North_hub daily',true);document.getElementById('native-curve-derive').click();
  return {text:view.element.textContent,selected,unchanged:JSON.stringify(workspace)===before};
 })()`);
      assert.match(result.text, /North Hub daily/);
      assert.match(result.text, /Daily Settlement/);
      assert.doesNotMatch(result.text, /_/);
      assert.equal(result.selected, "north_hub");
      assert.equal(result.unchanged, true);
    }),
);
