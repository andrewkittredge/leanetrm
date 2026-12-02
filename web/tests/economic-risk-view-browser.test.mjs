import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";
import { economicReport } from "./economic-report-fixture.mjs";

const scope = {
  context: {
    snapshotId: "source-snapshot",
    contextId: "source-context",
    convention: "trading_workspace_v1",
    knowledgeMode: "retained",
  },
  bookIds: ["book"],
  portfolioIds: [],
  tradeIds: null,
};
const choice = (value, label = value) => ({ value, label });
const setup = {
  scope,
  context: {
    contextId: "source-context",
    knownAt: "2026-11-02T16:00:00Z",
    effectiveOn: "2026-11-02",
  },
  asOf: "2026-11-02T15:00:00Z",
  convention: "portfolio_instrument_repricing_v1",
  numericalPolicy: "exact_rational_portfolio_repricing_v1",
  engineVersion: "synthetic-engine",
  sessions: [{ code: "close", version: 2, name: "Synthetic close" }],
  pricing: [
    {
      value: "native",
      label: "Native holdings",
      policy: { futuresConvention: "native_margin_remaining_value_v1" },
    },
  ],
  gasAccounts: [],
  projection: {
    implementation: "native_portfolio_economic_lifecycle_v1",
    horizonPolicy: "source_known_effective_session_schedule_v1",
    rateTimingPolicy: "linear_utc_day_discount_ratio_v1",
    eventMarketPolicy: "selected_contract_projection_curves_v1",
    policy: {
      implementation: "economic_lifecycle_projection_v1",
      numericalPolicy: "exact_residual_plus_horizon_cash_less_opening_v1",
      nonPriceInputs: "captured_rates_and_volatility_held_v1",
    },
    pricePaths: [
      choice("shock_then_hold_native_quotes_v1", "Apply each move, then hold"),
    ],
    cashDisposition: [
      choice("retain_scheduled_cash_outstanding_v1", "Keep cash outstanding"),
    ],
    cashAccumulation: [choice("nominal_currency_cash_v1", "Nominal cash")],
    inputExpiry: [
      choice("declared_curve_expiry_policy_v1", "Saved curve expiry treatment"),
    ],
    physicalDelivery: [
      choice(
        "retain_generated_delivery_until_observed_performance_v1",
        "Keep new delivery obligations",
      ),
    ],
  },
  risk: {
    quantilePolicy: "empirical_inverse_cdf_v1",
    tailPolicy: "signed_upper_loss_fractional_mass_uniform_ties_v1",
    methods: [
      {
        value: "economic_lifecycle_no_variable_factors_v1",
        label: "No variable factors · exact time carry",
        history: false,
        simulation: false,
      },
    ],
    simulation: {},
    drifts: [],
    limits: { maxPaths: 16384, maxFactors: 128, maxShockValues: 2000000 },
  },
};
const horizon = {
  openingAt: setup.asOf,
  contextId: "source-context",
  knownAt: setup.context.knownAt,
  closes: [
    { date: "2026-11-03", instant: "2026-11-03T15:00:00Z", offsetSeconds: 0 },
  ],
  session: { code: "close", version: 2 },
};
const prepared = {
  engineVersion: setup.engineVersion,
  source: { scope, pricingPolicy: setup.pricing[0].policy, projection: {} },
  horizon,
  products: [],
  books: [{ id: "book", name: "Synthetic book" }],
  factors: [],
  history: {},
  methods: setup.risk.methods.map((m) => m.value),
  parametricAvailable: false,
};
const selectSource = `for(const key of ['pricing','session','price-path','cash-disposition','cash-accumulation','input-expiry','physical-delivery']){const input=document.querySelector('[data-economic="'+key+'"]');input.selectedIndex=1;input.dispatchEvent(new Event('change',{bubbles:true}));}`;
const mount = `const {setupEconomicRisk}=await import('/economic-risk-view.js');window.desk=setupEconomicRisk(document.querySelector('#form'),document.querySelector('#result'),{api,act:async f=>{try{await f();}catch(e){errors.push(String(e));}},busy:()=>false,canRun:()=>true,identity:()=>actor,scope:()=>selected,instant:at=>new Intl.DateTimeFormat('en-US',{timeZone:'America/Chicago',dateStyle:'medium',timeStyle:'short'}).format(new Date(at)),zone:()=> 'America/Chicago',unconfirmed:()=>false,onShow(){},changed(){}});await desk.configure();desk.sync(true);`;
const settle = () => new Promise((r) => setTimeout(r, 40));
const fundingCurrency = {
  revision: {
    catalogId: "synthetic-reference",
    revisionId: "synthetic-version",
  },
  code: "usd",
};
const fundingChoice = {
  selection: {
    currency: fundingCurrency,
    snapshotId: scope.context.snapshotId,
    curve: {
      revision: {
        catalogId: "synthetic-market",
        revisionId: "synthetic-rates",
      },
      code: "funding",
    },
    mappingId: "synthetic-mapping",
    definitionId: "synthetic-definition",
    definitionVersion: 2,
  },
  label: "Synthetic funding · version 2",
  currencyLabel: "USD · synthetic version",
  sourceLabel: "Synthetic rates",
  effectiveAt: "2026-11-02T14:00:00Z",
};
const fundingSetup = {
  ...setup,
  projection: {
    ...setup.projection,
    implementation: "native_portfolio_economic_lifecycle_v2",
    cashFunding: true,
    cashAccumulation: [
      {
        ...choice("nominal_currency_cash_v1", "Nominal cash"),
        requiresFunding: false,
      },
      {
        ...choice(
          "selected_currency_curve_accumulated_cash_v1",
          "Accumulate using a selected curve",
        ),
        requiresFunding: true,
      },
    ],
  },
};
const physicalChoice = (tradeId, bindingId, method) => ({
  value: method,
  label: "Synthetic " + method,
  selection: {
    tradeId,
    bindingId,
    model: { implementation: method, levels: 37 },
    markInterpretation: "synthetic_explicit_mark",
  },
});
const physicalSetup = {
  ...setup,
  pricing: [
    {
      ...setup.pricing[0],
      requiresFuturesBindings: false,
      requiresOptionBindings: false,
    },
    {
      value: "physical",
      label: "Physical holdings",
      requiresFuturesBindings: true,
      requiresOptionBindings: true,
      policy: {
        nativeFutures: {
          economic: {
            implementation: "synthetic_economic_future",
            physical: [],
          },
        },
        futuresOptions: {
          physical: {
            implementation: "physical_futures_option_reference_value_v1",
            options: [],
          },
        },
      },
    },
  ],
  physicalBindings: {
    futures: [
      {
        tradeId: "future",
        bindingId: "future-binding",
        label: "TR-000101 · Synthetic future",
        choices: [physicalChoice("future", "future-binding", "saved_delivery")],
      },
    ],
    options: ["a", "b"].map((id) => ({
      tradeId: "option-" + id,
      bindingId: "option-binding-" + id,
      label: "TR-00020" + id + " · Synthetic option",
      choices: [
        physicalChoice(
          "option-" + id,
          "option-binding-" + id,
          "synthetic_tree_first",
        ),
        physicalChoice(
          "option-" + id,
          "option-binding-" + id,
          "synthetic_tree_second",
        ),
      ],
    })),
  },
};
const cashOptionChoice = (tradeId, bindingId, model) => ({
  value: model,
  label: "Reference stopping · cash future · " + model,
  selection: {
    tradeId,
    bindingId,
    model: {
      implementation: model,
      stopping: "synthetic_reference_stopping",
      funding: "synthetic_saved_due",
    },
  },
});
const cashOptionSetup = {
  ...setup,
  pricing: [
    {
      ...setup.pricing[0],
      requiresFuturesBindings: false,
      requiresOptionBindings: false,
      requiresCashOptionBindings: false,
    },
    {
      value: "cash-options",
      label: "Full cash option value",
      requiresFuturesBindings: false,
      requiresOptionBindings: false,
      requiresCashOptionBindings: true,
      policy: {
        nativeFutures: {
          economic: {
            implementation: "synthetic_economic_future",
            physical: [],
          },
        },
        futuresOptions: {
          cashFunding: {
            implementation: "cash_futures_option_reference_value_v1",
            options: [],
          },
        },
      },
    },
  ],
  optionModelHelp:
    "Reference stopping values the option. The selected event policy retains the right until a native event or expiry; holding may produce decision or time P&L.",
  cashOptionBindings: ["a", "b"].map((id) => ({
    tradeId: "cash-" + id,
    bindingId: "cash-binding-" + id,
    label: "TR-00030" + id + " · Synthetic cash option",
    choices: [
      cashOptionChoice(
        "cash-" + id,
        "cash-binding-" + id,
        "synthetic_cash_first",
      ),
      cashOptionChoice(
        "cash-" + id,
        "cash-binding-" + id,
        "synthetic_cash_second",
      ),
    ],
  })),
};
test(
  "cash options require each explicit native binding and keep funding separate from physical selections",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="form"></div><div id="result"></div>',
      async (evaluate) => {
        await evaluate(
          `(async()=>{window.actor='operator';window.selected=${JSON.stringify(scope)};window.errors=[];window.reads=[];window.originalSetup=${JSON.stringify(cashOptionSetup)};const api=async(path,body)=>{reads.push({path,body});if(path.endsWith('/setup'))return originalSetup;if(path.endsWith('/sources'))return {...${JSON.stringify(prepared)},source:body};throw Error('Unexpected '+path);};${mount}})()`,
        );
        await evaluate(selectSource);
        await evaluate(
          "(()=>{const p=document.querySelector('[data-economic=pricing]');p.value='cash-options';p.dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-economic=prepare]').click();})()",
        );
        await settle();
        assert.equal(
          await evaluate("reads.filter(r=>r.path.endsWith('/sources')).length"),
          0,
          "A missing cash model decision reached source preparation.",
        );
        assert.deepEqual(
          await evaluate(
            "[...document.querySelectorAll('[data-economic=cash-option-binding]')].map(s=>s.value)",
          ),
          ["", ""],
        );
        assert.match(
          await evaluate(
            "document.querySelector('[data-economic=physical-bindings]').textContent",
          ),
          /Reference stopping values.*decision or time P&L/,
        );
        await evaluate(
          "(()=>{const rows=document.querySelectorAll('[data-economic=cash-option-binding]');rows[0].selectedIndex=1;rows[1].selectedIndex=2;for(const row of rows)row.dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-economic=prepare]').click();})()",
        );
        await settle();
        const sent = await evaluate(
          "reads.find(r=>r.path.endsWith('/sources')).body.pricingPolicy",
        );
        assert.deepEqual(sent.futuresOptions.cashFunding.options, [
          cashOptionSetup.cashOptionBindings[0].choices[0].selection,
          cashOptionSetup.cashOptionBindings[1].choices[1].selection,
        ]);
        assert.equal("physical" in sent.futuresOptions, false);
        assert.deepEqual(await evaluate("originalSetup"), cashOptionSetup);
        await evaluate(
          "(()=>{const p=document.querySelector('[data-economic=pricing]');p.value='native';p.dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-economic=prepare]').click();})()",
        );
        await settle();
        assert.deepEqual(
          await evaluate(
            "reads.filter(r=>r.path.endsWith('/sources')).at(-1).body.pricingPolicy",
          ),
          setup.pricing[0].policy,
        );
        assert.equal(
          await evaluate(
            "[...document.querySelectorAll('[data-economic=cash-option-binding]')].every(s=>s.disabled)",
          ),
          true,
        );
        await evaluate("desk.reset()");
      },
    ),
);
for (const malformed of [
  "foreign-selection",
  "duplicate-binding",
  "missing-required-groups",
  "missing-capability-flag",
])
  test(
    "cash option setup refuses " + malformed,
    { skip: !browserAvailable, timeout: browserTestTimeout },
    () =>
      withBrowserPage(
        '<div id="form"></div><div id="result"></div>',
        async (evaluate) => {
          const config = structuredClone(cashOptionSetup);
          if (malformed === "foreign-selection")
            config.cashOptionBindings[0].choices[0].selection.bindingId =
              "foreign";
          else if (malformed === "duplicate-binding")
            config.cashOptionBindings.push(
              structuredClone(config.cashOptionBindings[0]),
            );
          else if (malformed === "missing-required-groups")
            delete config.cashOptionBindings;
          else delete config.pricing[0].requiresCashOptionBindings;
          await evaluate(
            `(async()=>{window.actor='operator';window.selected=${JSON.stringify(scope)};window.errors=[];window.reads=[];const api=async(path,body)=>{reads.push({path,body});if(path.endsWith('/setup'))return ${JSON.stringify(config)};throw Error('Unexpected '+path);};${mount.replace("await desk.configure();", "try{await desk.configure();}catch(error){errors.push(String(error));}")}})()`,
          );
          assert.ok(
            (await evaluate("errors")).length,
            "Malformed cash option metadata was accepted.",
          );
          assert.equal(
            await evaluate(
              "document.querySelector('[data-economic=prepare]').disabled",
            ),
            true,
          );
          assert.equal(
            await evaluate("reads.some(r=>r.path.endsWith('/sources'))"),
            false,
          );
          await evaluate("desk.reset()");
        },
      ),
  );
test(
  "an unavailable cash option displays the captured reason and blocks source preparation",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="form"></div><div id="result"></div>',
      async (evaluate) => {
        const config = structuredClone(cashOptionSetup);
        config.cashOptionBindings[0].choices = [];
        config.cashOptionBindings[0].unavailableReason =
          "Select the exact recorded cash-future source and margin profile.";
        await evaluate(
          `(async()=>{window.actor='operator';window.selected=${JSON.stringify(scope)};window.errors=[];window.reads=[];const api=async(path,body)=>{reads.push({path,body});if(path.endsWith('/setup'))return ${JSON.stringify(config)};throw Error('Unexpected '+path);};${mount}})()`,
        );
        await evaluate(selectSource);
        await evaluate(
          "(()=>{const p=document.querySelector('[data-economic=pricing]');p.value='cash-options';p.dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-economic=prepare]').click();})()",
        );
        await settle();
        assert.match(
          await evaluate(
            "document.querySelector('[data-economic=physical-bindings]').textContent",
          ),
          /exact recorded cash-future source/,
        );
        assert.equal(
          await evaluate(
            "document.querySelector('[data-economic=cash-option-binding]').disabled",
          ),
          true,
        );
        assert.equal(
          await evaluate("reads.some(r=>r.path.endsWith('/sources'))"),
          false,
        );
        await evaluate("desk.reset()");
      },
    ),
);
test(
  "cash and physical option choices remain independent when presentation search hides a holding",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="form"></div><div id="result"></div>',
      async (evaluate) => {
        const config = {
          ...physicalSetup,
          optionModelHelp: cashOptionSetup.optionModelHelp,
          cashOptionBindings: cashOptionSetup.cashOptionBindings,
          pricing: [
            { ...physicalSetup.pricing[0], requiresCashOptionBindings: false },
            {
              ...physicalSetup.pricing[1],
              requiresCashOptionBindings: true,
              policy: {
                ...physicalSetup.pricing[1].policy,
                futuresOptions: {
                  ...physicalSetup.pricing[1].policy.futuresOptions,
                  cashFunding:
                    cashOptionSetup.pricing[1].policy.futuresOptions
                      .cashFunding,
                },
              },
            },
          ],
        };
        await evaluate(
          `(async()=>{window.actor='operator';window.selected=${JSON.stringify(scope)};window.errors=[];window.reads=[];const api=async(path,body)=>{reads.push({path,body});if(path.endsWith('/setup'))return ${JSON.stringify(config)};if(path.endsWith('/sources'))return {...${JSON.stringify(prepared)},source:body};throw Error('Unexpected '+path);};${mount}})()`,
        );
        await evaluate(selectSource);
        await evaluate(
          "(()=>{const p=document.querySelector('[data-economic=pricing]');p.value='physical';p.dispatchEvent(new Event('change',{bubbles:true}));for(const n of document.querySelectorAll('[data-economic=future-binding],[data-economic=option-binding],[data-economic=cash-option-binding]')){n.selectedIndex=1;n.dispatchEvent(new Event('change',{bubbles:true}));}const search=document.querySelector('[data-economic=binding-search]');search.value='cash option';search.dispatchEvent(new Event('input',{bubbles:true}));document.querySelector('[data-economic=prepare]').click();})()",
        );
        await settle();
        const sent = await evaluate(
          "reads.find(r=>r.path.endsWith('/sources')).body.pricingPolicy",
        );
        assert.deepEqual(
          sent.futuresOptions.cashFunding.options,
          cashOptionSetup.cashOptionBindings.map((g) => g.choices[0].selection),
        );
        assert.deepEqual(
          sent.futuresOptions.physical.options,
          physicalSetup.physicalBindings.options.map(
            (g) => g.choices[0].selection,
          ),
        );
        assert.deepEqual(
          sent.nativeFutures.economic.physical,
          physicalSetup.physicalBindings.futures.map(
            (g) => g.choices[0].selection,
          ),
        );
        await evaluate("desk.reset()");
      },
    ),
);
test(
  "changing a cash option model invalidates a delayed period-cash funding receipt",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="form"></div><div id="result"></div>',
      async (evaluate) => {
        const config = {
          ...cashOptionSetup,
          projection: fundingSetup.projection,
        };
        await evaluate(
          `(async()=>{window.actor='operator';window.selected=${JSON.stringify(scope)};window.errors=[];window.reads=[];window.releaseFunding=null;const api=async(path,body)=>{reads.push({path,body});if(path.endsWith('/setup'))return ${JSON.stringify(config)};if(path.endsWith('/cash-funding'))return new Promise(resolve=>releaseFunding=()=>resolve({context:${JSON.stringify(setup.context)},snapshotId:${JSON.stringify(scope.context.snapshotId)},currencies:[${JSON.stringify(fundingCurrency)}],choices:[${JSON.stringify(fundingChoice)}]}));throw Error('Unexpected '+path);};${mount}})()`,
        );
        await evaluate(selectSource);
        await evaluate(
          "(()=>{const p=document.querySelector('[data-economic=pricing]');p.value='cash-options';p.dispatchEvent(new Event('change',{bubbles:true}));for(const row of document.querySelectorAll('[data-economic=cash-option-binding]')){row.selectedIndex=1;row.dispatchEvent(new Event('change',{bubbles:true}));}const cash=document.querySelector('[data-economic=cash-accumulation]');cash.selectedIndex=2;cash.dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-economic=funding-read]').click();})()",
        );
        await settle();
        await evaluate(
          "(()=>{const n=document.querySelector('[data-economic=cash-option-binding]');n.selectedIndex=2;n.dispatchEvent(new Event('change',{bubbles:true}));releaseFunding();})()",
        );
        await settle();
        assert.equal(
          await evaluate(
            "document.querySelectorAll('[data-economic=funding-curve]').length",
          ),
          0,
        );
        await evaluate(
          "document.querySelector('[data-economic=prepare]').click()",
        );
        await settle();
        assert.equal(
          await evaluate("reads.some(r=>r.path.endsWith('/sources'))"),
          false,
        );
        assert.match(
          (await evaluate("errors")).join(" "),
          /Read cash funding choices/,
        );
        await evaluate("desk.reset()");
      },
    ),
);
test(
  "physical setup shows the captured reason for an unavailable holding model",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="form"></div><div id="result"></div>',
      async (evaluate) => {
        const config = structuredClone(physicalSetup);
        config.physicalBindings.futures[0].choices = [];
        config.physicalBindings.futures[0].unavailableReason =
          "Select a source matrix containing the saved delivery mark definition.";
        await evaluate(
          `(async()=>{window.actor='operator';window.selected=${JSON.stringify(scope)};window.errors=[];window.reads=[];const api=async(path,body)=>{reads.push({path,body});if(path.endsWith('/setup'))return ${JSON.stringify(config)};throw Error('Unexpected '+path);};${mount}})()`,
        );
        await evaluate(selectSource);
        await evaluate(
          "(()=>{const p=document.querySelector('[data-economic=pricing]');p.value='physical';p.dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-economic=prepare]').click();})()",
        );
        await settle();
        assert.match(
          await evaluate(
            "document.querySelector('[data-economic=physical-bindings]').textContent",
          ),
          /Select a source matrix containing the saved delivery mark definition/,
        );
        assert.equal(
          await evaluate("reads.some(r=>r.path.endsWith('/sources'))"),
          false,
        );
        await evaluate("desk.reset()");
      },
    ),
);
test(
  "physical valuation requires each native binding and transports only its explicit server choice",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="form"></div><div id="result"></div>',
      async (evaluate) => {
        await evaluate(
          `(async()=>{window.actor='operator';window.selected=${JSON.stringify(scope)};window.errors=[];window.reads=[];window.originalSetup=${JSON.stringify(physicalSetup)};const api=async(path,body)=>{reads.push({path,body});if(path.endsWith('/setup'))return originalSetup;if(path.endsWith('/sources'))return {...${JSON.stringify(prepared)},source:body};throw Error('Unexpected '+path);};${mount}})()`,
        );
        await evaluate(selectSource);
        await evaluate(
          "(()=>{const pricing=document.querySelector('[data-economic=pricing]');pricing.value='physical';pricing.dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-economic=prepare]').click();})()",
        );
        await settle();
        assert.equal(
          await evaluate("reads.filter(r=>r.path.endsWith('/sources')).length"),
          0,
          "Missing binding decisions reached financial source preparation.",
        );
        assert.deepEqual(
          await evaluate(
            "[...document.querySelectorAll('[data-economic=future-binding],[data-economic=option-binding]')].map(s=>s.value)",
          ),
          ["", "", ""],
        );
        await evaluate(
          "(()=>{document.querySelector('[data-economic=future-binding]').selectedIndex=1;const options=document.querySelectorAll('[data-economic=option-binding]');options[0].selectedIndex=1;options[1].selectedIndex=2;for(const n of document.querySelectorAll('[data-economic=future-binding],[data-economic=option-binding]'))n.dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-economic=prepare]').click();})()",
        );
        await settle();
        const policy = await evaluate(
          "reads.find(r=>r.path.endsWith('/sources')).body.pricingPolicy",
        );
        assert.deepEqual(policy.nativeFutures.economic.physical, [
          physicalSetup.physicalBindings.futures[0].choices[0].selection,
        ]);
        assert.deepEqual(policy.futuresOptions.physical.options, [
          physicalSetup.physicalBindings.options[0].choices[0].selection,
          physicalSetup.physicalBindings.options[1].choices[1].selection,
        ]);
        assert.deepEqual(
          await evaluate("originalSetup"),
          physicalSetup,
          "Presentation mutated the captured backend template.",
        );
        await evaluate(
          "(()=>{const pricing=document.querySelector('[data-economic=pricing]');pricing.value='native';pricing.dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-economic=prepare]').click();})()",
        );
        await settle();
        assert.deepEqual(
          await evaluate(
            "reads.filter(r=>r.path.endsWith('/sources')).at(-1).body.pricingPolicy",
          ),
          setup.pricing[0].policy,
        );
        assert.equal(
          await evaluate(
            "[...document.querySelectorAll('[data-economic=future-binding],[data-economic=option-binding]')].every(s=>s.disabled)",
          ),
          true,
        );
        await evaluate("desk.reset()");
      },
    ),
);
for (const malformed of ["foreign-selection", "duplicate-binding"])
  test(
    "physical valuation refuses " + malformed + " setup metadata",
    { skip: !browserAvailable, timeout: browserTestTimeout },
    () =>
      withBrowserPage(
        '<div id="form"></div><div id="result"></div>',
        async (evaluate) => {
          const config = structuredClone(physicalSetup);
          if (malformed === "foreign-selection")
            config.physicalBindings.options[0].choices[0].selection.tradeId =
              "another-trade";
          else
            config.physicalBindings.options.push(
              structuredClone(config.physicalBindings.options[0]),
            );
          await evaluate(
            `(async()=>{window.actor='operator';window.selected=${JSON.stringify(scope)};window.errors=[];window.reads=[];const api=async(path,body)=>{reads.push({path,body});if(path.endsWith('/setup'))return ${JSON.stringify(config)};throw Error('Unexpected '+path);};${mount.replace("await desk.configure();", "try{await desk.configure();}catch(error){errors.push(String(error));}")}})()`,
          );
          assert.match((await evaluate("errors")).join(" "), /exact holding/);
          assert.equal(
            await evaluate(
              "document.querySelector('[data-economic=prepare]').disabled",
            ),
            true,
          );
          assert.equal(
            await evaluate("reads.some(r=>r.path.endsWith('/sources'))"),
            false,
          );
          await evaluate("desk.reset()");
        },
      ),
  );
test(
  "a captured scope with no physical bindings keeps explicit empty selections and hides unused controls",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="form"></div><div id="result"></div>',
      async (evaluate) => {
        const config = {
          ...physicalSetup,
          physicalBindings: { futures: [], options: [] },
        };
        await evaluate(
          `(async()=>{window.actor='operator';window.selected=${JSON.stringify(scope)};window.errors=[];window.reads=[];const api=async(path,body)=>{reads.push({path,body});if(path.endsWith('/setup'))return ${JSON.stringify(config)};if(path.endsWith('/sources'))return {...${JSON.stringify(prepared)},source:body};throw Error('Unexpected '+path);};${mount}})()`,
        );
        await evaluate(selectSource);
        await evaluate(
          "(()=>{const p=document.querySelector('[data-economic=pricing]');p.value='physical';p.dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-economic=prepare]').click();})()",
        );
        await settle();
        const policy = await evaluate(
          "reads.find(r=>r.path.endsWith('/sources')).body.pricingPolicy",
        );
        assert.deepEqual(policy.nativeFutures.economic.physical, []);
        assert.deepEqual(policy.futuresOptions.physical.options, []);
        assert.equal(
          await evaluate(
            "document.querySelector('[data-economic=physical-bindings]').hidden",
          ),
          true,
        );
        assert.deepEqual(await evaluate("errors"), []);
        await evaluate("desk.reset()");
      },
    ),
);
test(
  "changing a physical binding choice invalidates an in-flight cash funding source",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="form"></div><div id="result"></div>',
      async (evaluate) => {
        const config = {
          ...physicalSetup,
          projection: fundingSetup.projection,
        };
        await evaluate(
          `(async()=>{window.actor='operator';window.selected=${JSON.stringify(scope)};window.errors=[];window.reads=[];window.releaseFunding=null;const api=async(path,body)=>{reads.push({path,body});if(path.endsWith('/setup'))return ${JSON.stringify(config)};if(path.endsWith('/cash-funding'))return new Promise(resolve=>releaseFunding=()=>resolve({context:${JSON.stringify(setup.context)},snapshotId:${JSON.stringify(scope.context.snapshotId)},currencies:[${JSON.stringify(fundingCurrency)}],choices:[${JSON.stringify(fundingChoice)}]}));if(path.endsWith('/sources'))return {...${JSON.stringify(prepared)},source:body};throw Error('Unexpected '+path);};${mount}})()`,
        );
        await evaluate(selectSource);
        await evaluate(
          "(()=>{const pricing=document.querySelector('[data-economic=pricing]');pricing.value='physical';pricing.dispatchEvent(new Event('change',{bubbles:true}));for(const n of document.querySelectorAll('[data-economic=future-binding],[data-economic=option-binding]')){n.selectedIndex=1;n.dispatchEvent(new Event('change',{bubbles:true}));}const cash=document.querySelector('[data-economic=cash-accumulation]');cash.selectedIndex=2;cash.dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-economic=funding-read]').click();})()",
        );
        await settle();
        await evaluate(
          "(()=>{const model=document.querySelector('[data-economic=option-binding]');model.selectedIndex=2;model.dispatchEvent(new Event('change',{bubbles:true}));releaseFunding();})()",
        );
        await settle();
        assert.equal(
          await evaluate(
            "document.querySelectorAll('[data-economic=funding-curve]').length",
          ),
          0,
        );
        await evaluate(
          "document.querySelector('[data-economic=prepare]').click()",
        );
        await settle();
        assert.equal(
          await evaluate("reads.some(r=>r.path.endsWith('/sources'))"),
          false,
        );
        assert.match(
          (await evaluate("errors")).join(" "),
          /Read cash funding choices/,
        );
        await evaluate("desk.reset()");
      },
    ),
);
test(
  "cash funding requires explicit captured choices and never aliases equal currency codes",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="form"></div><div id="result"></div>',
      async (evaluate) => {
        const other = {
          ...fundingChoice,
          selection: {
            ...fundingChoice.selection,
            currency: {
              ...fundingCurrency,
              revision: {
                ...fundingCurrency.revision,
                revisionId: "synthetic-other-version",
              },
            },
            mappingId: "synthetic-other-mapping",
          },
          currencyLabel: "USD · other synthetic version",
        };
        await evaluate(
          `(async()=>{window.actor='operator';window.selected=${JSON.stringify(scope)};window.errors=[];window.reads=[];const api=async(path,body)=>{reads.push({path,body});if(path.endsWith('/setup'))return ${JSON.stringify(fundingSetup)};if(path.endsWith('/cash-funding'))return {context:${JSON.stringify(setup.context)},snapshotId:${JSON.stringify(scope.context.snapshotId)},currencies:[${JSON.stringify(fundingCurrency)},${JSON.stringify(other.selection.currency)}],choices:[${JSON.stringify(fundingChoice)},${JSON.stringify(other)}]};if(path.endsWith('/sources'))return {...${JSON.stringify(prepared)},source:body};throw Error('Unexpected '+path);};${mount}})()`,
        );
        await evaluate(selectSource);
        await evaluate(
          "const cash=document.querySelector('[data-economic=cash-accumulation]');cash.selectedIndex=2;cash.dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-economic=prepare]').click()",
        );
        await settle();
        assert.equal(
          await evaluate("reads.filter(r=>r.path.endsWith('/sources')).length"),
          0,
        );
        assert.equal(
          await evaluate(
            "document.querySelector('[data-economic=funding-read]')?.textContent",
          ),
          "Read cash funding choices",
        );
        await evaluate(
          "document.querySelector('[data-economic=funding-read]').click()",
        );
        await settle();
        assert.equal(
          await evaluate(
            "Array.from(document.querySelectorAll('[data-economic=funding-curve]')).filter(n=>n.value==='').length",
          ),
          2,
        );
        assert.match(
          await evaluate(
            "document.querySelector('[data-economic=funding-curve]').textContent",
          ),
          /8:00 AM/,
        );
        assert.equal(
          "cashAccumulationSelections" in
            (await evaluate(
              "reads.find(r=>r.path.endsWith('/cash-funding')).body.projection",
            )),
          false,
        );
        await evaluate(
          "for(const n of document.querySelectorAll('[data-economic=funding-curve]')){n.selectedIndex=1;n.dispatchEvent(new Event('change',{bubbles:true}));}document.querySelector('[data-economic=prepare]').click()",
        );
        await settle();
        assert.deepEqual(
          await evaluate(
            "reads.find(r=>r.path.endsWith('/sources')).body.projection.cashAccumulationSelections",
          ),
          [fundingChoice.selection, other.selection],
        );
        await evaluate(
          "const n=document.querySelector('[data-economic=price-path]');n.dispatchEvent(new Event('change',{bubbles:true}));",
        );
        assert.equal(
          await evaluate(
            "document.querySelectorAll('[data-economic=funding-curve]').length",
          ),
          0,
        );
        await evaluate("desk.reset()");
      },
    ),
);
test(
  "explicit nominal cash sends an empty funding selection without reading curve choices",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="form"></div><div id="result"></div>',
      async (evaluate) => {
        await evaluate(
          `(async()=>{window.actor='operator';window.selected=${JSON.stringify(scope)};window.errors=[];window.reads=[];const api=async(path,body)=>{reads.push({path,body});if(path.endsWith('/setup'))return ${JSON.stringify(fundingSetup)};if(path.endsWith('/sources'))return {...${JSON.stringify(prepared)},source:body};throw Error('Unexpected '+path);};${mount}})()`,
        );
        await evaluate(selectSource);
        await evaluate(
          "document.querySelector('[data-economic=prepare]').click()",
        );
        await settle();
        assert.deepEqual(
          await evaluate(
            "reads.find(r=>r.path.endsWith('/sources')).body.projection.cashAccumulationSelections",
          ),
          [],
        );
        assert.equal(
          await evaluate(
            "document.querySelector('[data-economic=funding]').hidden",
          ),
          true,
        );
        assert.equal(
          await evaluate("reads.some(r=>r.path.endsWith('/cash-funding'))"),
          false,
        );
        await evaluate("desk.reset()");
      },
    ),
);
test(
  "late funding choices cannot restore changed financial settings or another actor",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="form"></div><div id="result"></div>',
      async (evaluate) => {
        await evaluate(
          `(async()=>{window.actor='operator';window.selected=${JSON.stringify(scope)};window.errors=[];window.releaseFunding=null;const api=async(path,body)=>{if(path.endsWith('/setup'))return ${JSON.stringify(fundingSetup)};if(path.endsWith('/cash-funding'))return new Promise(resolve=>releaseFunding=()=>resolve({context:${JSON.stringify(setup.context)},snapshotId:${JSON.stringify(scope.context.snapshotId)},currencies:[${JSON.stringify(fundingCurrency)}],choices:[${JSON.stringify(fundingChoice)}]}));throw Error('Unexpected '+path);};${mount}})()`,
        );
        await evaluate(selectSource);
        await evaluate(
          "(()=>{const n=document.querySelector('[data-economic=cash-accumulation]');n.selectedIndex=2;n.dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-economic=funding-read]').click();})()",
        );
        await settle();
        await evaluate(
          "actor='another-operator';desk.reset();releaseFunding()",
        );
        await settle();
        assert.equal(
          await evaluate(
            "document.querySelectorAll('[data-economic=funding-curve]').length",
          ),
          0,
        );
        assert.equal(
          await evaluate(
            "document.querySelector('[data-economic=run]').disabled",
          ),
          true,
        );
        await evaluate("desk.reset()");
      },
    ),
);
test(
  "a required currency without a captured funding curve blocks complete source preparation",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="form"></div><div id="result"></div>',
      async (evaluate) => {
        await evaluate(
          `(async()=>{window.actor='operator';window.selected=${JSON.stringify(scope)};window.errors=[];window.reads=[];const api=async(path,body)=>{reads.push({path,body});if(path.endsWith('/setup'))return ${JSON.stringify(fundingSetup)};if(path.endsWith('/cash-funding'))return {context:${JSON.stringify(setup.context)},snapshotId:${JSON.stringify(scope.context.snapshotId)},currencies:[${JSON.stringify(fundingCurrency)}],choices:[]};throw Error('Unexpected '+path);};${mount}})()`,
        );
        await evaluate(selectSource);
        await evaluate(
          "(()=>{const n=document.querySelector('[data-economic=cash-accumulation]');n.selectedIndex=2;n.dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-economic=funding-read]').click();})()",
        );
        await settle();
        assert.match(
          await evaluate(
            "document.querySelector('[data-economic=funding]').textContent",
          ),
          /No captured funding curve/,
        );
        await evaluate(
          "document.querySelector('[data-economic=prepare]').click()",
        );
        await settle();
        assert.equal(
          await evaluate("reads.some(r=>r.path.endsWith('/sources'))"),
          false,
        );
        assert.match(
          (await evaluate("errors")).join(" "),
          /Choose a cash funding curve/,
        );
        await evaluate("desk.reset()");
      },
    ),
);
test(
  "application busy completion preserves hidden method controls and native form submission validity",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="form"></div><div id="result"></div>',
      async (evaluate) => {
        await evaluate(
          `(async()=>{window.actor='operator';window.selected=${JSON.stringify(scope)};window.errors=[];const api=async(path,body)=>path.endsWith('/setup')?${JSON.stringify(setup)}:{...${JSON.stringify(prepared)},source:body};${mount}})()`,
        );
        await evaluate(selectSource);
        await evaluate(
          "document.querySelector('[data-economic=prepare]').click()",
        );
        await settle();
        await evaluate(
          "document.querySelector('[data-economic=method]').selectedIndex=1;document.querySelector('[data-economic=method]').dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-economic=confidence]').value='0.99';for(const busy of [true,false]){document.querySelectorAll('button,input,select,textarea').forEach(n=>{if(!n.closest('[data-own-controls]'))n.disabled=busy;});desk.sync(true);}",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('[data-economic=form]').checkValidity()",
          ),
          true,
          "Hidden history or simulation controls blocked a complete deterministic submission after application busy ended.",
        );
        await evaluate("desk.reset()");
      },
    ),
);
test(
  "economic setup requires explicit financial choices and displays the common horizon in the user zone",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="form"></div><div id="result"></div>',
      async (evaluate) => {
        await evaluate(
          `(async()=>{window.actor='operator';window.selected=${JSON.stringify(scope)};window.errors=[];window.reads=[];const api=async(path,body)=>{reads.push({path,body});if(path.endsWith('/setup'))return ${JSON.stringify(setup)};if(path.endsWith('/sources'))return {...${JSON.stringify(prepared)},source:body};throw Error('Unexpected '+path);};${mount}})()`,
        );
        assert.equal(
          await evaluate(
            "Array.from(document.querySelectorAll('[data-economic=source-fields] select')).every(s=>s.value==='')",
          ),
          true,
        );
        await evaluate(
          "document.querySelector('[data-economic=prepare]').click()",
        );
        await settle();
        assert.equal(
          await evaluate("reads.filter(r=>r.path.endsWith('/sources')).length"),
          0,
        );
        await evaluate(selectSource);
        await evaluate(
          "document.querySelector('[data-economic=prepare]').click()",
        );
        await settle();
        const sent = await evaluate(
          "reads.find(r=>r.path.endsWith('/sources')).body",
        );
        assert.equal(
          sent.projection.policy.physicalDelivery,
          "retain_generated_delivery_until_observed_performance_v1",
        );
        assert.deepEqual(sent.projection.gasOwned, []);
        assert.match(
          await evaluate(
            "document.querySelector('[data-economic=source-summary]').textContent",
          ),
          /9:00 AM.*America\/Chicago/,
        );
        assert.equal(
          await evaluate(
            "document.querySelector('[data-economic=method]').value",
          ),
          "",
        );
        await evaluate("desk.reset()");
      },
    ),
);
test(
  "a late complete-source read cannot restore another scope or actor",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="form"></div><div id="result"></div>',
      async (evaluate) => {
        await evaluate(
          `(async()=>{window.actor='operator-a';window.selected=${JSON.stringify(scope)};window.errors=[];window.release=null;const api=async(path,body)=>path.endsWith('/setup')?${JSON.stringify(setup)}:new Promise(resolve=>release=()=>resolve({...${JSON.stringify(prepared)},source:body}));${mount}})()`,
        );
        await evaluate(selectSource);
        await evaluate(
          "document.querySelector('[data-economic=prepare]').click()",
        );
        await settle();
        await evaluate(
          "actor='operator-b';selected={...selected,context:{...selected.context,contextId:'new-context'}};desk.reset();release()",
        );
        await settle();
        assert.equal(
          await evaluate(
            "document.querySelector('[data-economic=source-summary]').textContent",
          ),
          "",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('[data-economic=run]').disabled",
          ),
          true,
        );
      },
    ),
);
test(
  "lost economic job replies retain the exact actor-owned command across changed headers",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="form"></div><div id="result"></div>',
      async (evaluate) => {
        await evaluate(
          `(async()=>{window.actor='operator-a';window.selected=${JSON.stringify(scope)};window.errors=[];window.sent=[];window.fail=true;const api=async(path,body)=>{if(path.endsWith('/setup'))return ${JSON.stringify(setup)};if(path.endsWith('/sources'))return {...${JSON.stringify(prepared)},source:body};if(path==='portfolio/risk/jobs'){sent.push(structuredClone(body));if(fail)throw new TypeError('Lost response');return{id:'job',requestId:body.requestId,state:'queued',kind:'economic_lifecycle'};}throw Error('Unexpected '+path);};${mount}})()`,
        );
        await evaluate(selectSource);
        await evaluate(
          "document.querySelector('[data-economic=prepare]').click()",
        );
        await settle();
        await evaluate(
          "document.querySelector('[data-economic=method]').selectedIndex=1;document.querySelector('[data-economic=method]').dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-economic=confidence]').value='0.99';document.querySelector('[data-economic=queue]').click()",
        );
        await settle();
        const first = await evaluate("sent[0]");
        assert.equal(first.request.economic.history, null);
        assert.equal(first.request.economic.simulation, null);
        assert.deepEqual(first.request.economic.factors, []);
        await evaluate(
          "selected={...selected,context:{...selected.context,snapshotId:'changed-header'}};actor='operator-b';desk.reset();desk.sync()",
        );
        assert.equal(
          await evaluate(
            "document.querySelector('[data-economic=pending]').hidden",
          ),
          true,
        );
        await evaluate(
          "actor='operator-a';desk.reset();desk.sync();fail=false;document.querySelector('[data-economic=retry]').click()",
        );
        await settle();
        assert.deepEqual(await evaluate("sent"), [first, first]);
        await evaluate("desk.reset()");
      },
    ),
);
test(
  "the event-aware report shows signed economic tails, surviving wealth and the separate market diagnostic",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="form"></div><div id="result"></div>',
      async (evaluate) => {
        await evaluate(
          `(async()=>{window.actor='reader';window.selected=${JSON.stringify(scope)};window.errors=[];const api=async(path,body)=>path.endsWith('/setup')?${JSON.stringify(setup)}:path==='amounts/display'?body.map(r=>r.value):{id:'job',state:'completed',kind:'economic_lifecycle',result:${JSON.stringify(economicReport())}};${mount}await desk.openJob('job');})()`,
        );
        await settle();
        const text = await evaluate(
          "document.querySelector('#result').textContent",
        );
        assert.match(text, /Economic VaR/);
        assert.match(text, /-15/);
        assert.match(text, /No-shock P&L/);
        assert.match(text, /Horizon residual/);
        assert.match(text, /Period cash at horizon/);
        assert.match(text, /Market-only diagnostic/);
        assert.match(text, /complete lifecycle revaluation/);
        assert.match(text, /9:00 AM/);
        await evaluate("desk.reset()");
      },
    ),
);
test(
  "a retained option report shows the captured model and held-decision assumption as plain text",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="form"></div><div id="result"></div>',
      async (evaluate) => {
        const report = {
          ...economicReport(),
          optionModelHelp: cashOptionSetup.optionModelHelp + " <b>captured</b>",
        };
        await evaluate(
          `(async()=>{window.actor='reader';window.selected=${JSON.stringify(scope)};window.errors=[];const api=async(path,body)=>path.endsWith('/setup')?${JSON.stringify(setup)}:path==='amounts/display'?body.map(r=>r.value):{id:'job',state:'completed',kind:'economic_lifecycle',result:${JSON.stringify(report)}};${mount}await desk.openJob('job');})()`,
        );
        await settle();
        assert.match(
          await evaluate("document.querySelector('#result').textContent"),
          /Reference stopping values the option.*decision or time P&L.*<b>captured<\/b>/,
        );
        assert.equal(
          await evaluate("document.querySelectorAll('#result b').length"),
          0,
        );
        await evaluate("desk.financialChanged()");
        assert.match(
          await evaluate("document.querySelector('#result').textContent"),
          /decision or time P&L/,
        );
        await evaluate("desk.reset()");
      },
    ),
);
for (const help of ["", null, 42])
  test(
    "a retained option report refuses malformed assumption help " +
      JSON.stringify(help),
    { skip: !browserAvailable, timeout: browserTestTimeout },
    () =>
      withBrowserPage(
        '<div id="form"></div><div id="result"></div>',
        async (evaluate) => {
          const report = { ...economicReport(), optionModelHelp: help };
          await evaluate(
            `(async()=>{window.actor='reader';window.selected=${JSON.stringify(scope)};window.errors=[];const api=async(path,body)=>path.endsWith('/setup')?${JSON.stringify(setup)}:path==='amounts/display'?body.map(r=>r.value):{id:'job',state:'completed',kind:'economic_lifecycle',result:${JSON.stringify(report)}};${mount}try{await desk.openJob('job');}catch(error){errors.push(String(error));}})()`,
          );
          await settle();
          assert.ok(
            (await evaluate("errors")).length,
            "Malformed captured option assumptions reached a successful report.",
          );
          assert.equal(
            await evaluate("document.querySelector('#result canvas')===null"),
            true,
          );
          await evaluate("desk.reset()");
        },
      ),
  );

for (const simulation of [false, true])
  test(
    `economic ${simulation ? "Monte Carlo" : "historical"} submits the complete captured factor order and matching explicit history`,
    { skip: !browserAvailable, timeout: browserTestTimeout },
    () =>
      withBrowserPage(
        '<div id="form"></div><div id="result"></div>',
        async (evaluate) => {
          const method = {
            value: simulation
              ? "economic_lifecycle_monte_carlo_full_revaluation_v1"
              : "economic_lifecycle_historical_full_revaluation_v1",
            label: simulation
              ? "Monte Carlo market moves"
              : "Historical market moves",
            history: true,
            simulation,
          };
          const config = {
            ...setup,
            risk: {
              ...setup.risk,
              methods: [method],
              drifts: [choice("zero_mean_drift_v1", "Zero mean")],
              simulation: {
                convention: "economic_lifecycle_monte_carlo_v1",
                numericalPolicy: "synthetic-numerical-policy",
                estimator: "synthetic-estimator",
                centering: "synthetic-centering",
                horizon: "synthetic-horizon",
                quantilePolicy: setup.risk.quantilePolicy,
                tailPolicy: setup.risk.tailPolicy,
                valuationPolicy:
                  "economic_lifecycle_residual_and_horizon_cash_v1",
                distribution: "synthetic-distribution",
                randomGenerator: "synthetic-generator",
                shockPolicy: "synthetic-rounding",
                samplingUncertainty: "synthetic-uncertainty",
              },
            },
          };
          const capabilities = {
            guided: {
              profile: {
                convention: "dated_factor_common_session_changes_v1",
                numericalPolicy: "synthetic-history-policy",
                basis: "synthetic-basis",
                revisions: "synthetic-heads",
                alignment: "synthetic-closes",
                transform: "synthetic-changes",
                missing: "synthetic-complete",
                regimes: "synthetic-fixed",
              },
              closeTime: "16:00:00",
            },
            priceTypes: [
              { code: "official_close_v1", label: "Official daily close" },
            ],
            clockPolicy: { ambiguousTime: "reject", invalidTime: "reject" },
            calendars: [
              {
                reference: { code: "calendar" },
                label: "Synthetic calendar",
                clock: "synthetic-clock",
                clockRule: { ianaZone: "America/Chicago" },
              },
            ],
          };
          const axes = [{ axis: "captured-b" }, { axis: "captured-a" }];
          const sampled = {
            ...prepared,
            factors: [
              {
                id: "a",
                label: "First required factor",
                unit: "native",
                factor: axes[1],
              },
              {
                id: "b",
                label: "Second required factor",
                unit: "native",
                factor: axes[0],
              },
            ],
            methods: [method.value],
            history: capabilities,
          };
          await evaluate(
            `(async()=>{window.actor='operator';window.selected=${JSON.stringify(scope)};window.errors=[];window.sent=[];const api=async(path,body)=>{if(path.endsWith('/setup'))return ${JSON.stringify(config)};if(path.endsWith('/sources'))return {...${JSON.stringify(sampled)},source:body};if(path.endsWith('/history')){const columns=[{id:'history-b',factor:{id:'b',factor:${JSON.stringify(axes[0])}}},{id:'history-a',factor:{id:'a',factor:${JSON.stringify(axes[1])}}}];return {engineVersion:'synthetic-engine',source:body.source,request:{...body.history,expectedManifestId:'a'.repeat(64)},horizon:${JSON.stringify(horizon)},manifest:{id:'a'.repeat(64),forecast:{contextId:'source-context',valuationAt:${JSON.stringify(setup.asOf)},knownAt:${JSON.stringify(setup.context.knownAt)}},policy:body.history.policy,columns,samples:[{id:'day-one'},{id:'day-two'}],rejected:[],available:true},columns,factors:${JSON.stringify(axes)},coverage:{available:true,factors:2,samples:2}};}if(path==='portfolio/risk/jobs'){sent.push(structuredClone(body));return {id:'job',requestId:body.requestId,state:'queued',kind:'economic_lifecycle'};}throw Error('Unexpected '+path);};${mount}})()`,
          );
          await evaluate(selectSource);
          await evaluate(
            "document.querySelector('[data-economic=prepare]').click()",
          );
          await settle();
          await evaluate(
            `(()=>{for(const key of ['method','calendar','history-close','price-type'${simulation ? ",'drift'" : ""}]){const input=document.querySelector('[data-economic="'+key+'"]');input.selectedIndex=1;input.dispatchEvent(new Event('change',{bubbles:true}));}for(const [key,value] of Object.entries({confidence:'0.95',from:'2026-10-01',to:'2026-11-01',minimum:'2'${simulation ? ",paths:'8',seed:'18446744073709551615'" : ""}}))document.querySelector('[data-economic="'+key+'"]').value=value;document.querySelector('[data-economic=queue]').click();})()`,
          );
          await settle();
          const sent = await evaluate("sent[0]");
          assert.ok(sent, await evaluate("errors"));
          assert.deepEqual(sent.request.economic.factors, axes);
          assert.equal(
            sent.request.economic.history.expectedManifestId,
            "a".repeat(64),
          );
          assert.deepEqual(sent.request.economic.history.policy.priceTypes, [
            "official_close_v1",
          ]);
          assert.equal(
            sent.request.economic.policy.implementation,
            method.value,
          );
          assert.equal("parametric" in sent.request, false);
          if (simulation) {
            assert.equal(
              sent.request.economic.simulation.seed,
              "18446744073709551615",
            );
            assert.equal(sent.request.economic.simulation.confidence, "0.95");
            assert.equal(sent.request.economic.simulation.paths, 8);
          } else assert.equal(sent.request.economic.simulation, null);
          await evaluate("desk.reset()");
        },
      ),
  );

test(
  "a known queue acknowledgement arriving after a same-account scope reset never restores the old report",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="form"></div><div id="result"></div>',
      async (evaluate) => {
        await evaluate(
          `(async()=>{window.actor='operator';window.selected=${JSON.stringify(scope)};window.errors=[];window.release=null;const api=async(path,body)=>{if(path.endsWith('/setup'))return ${JSON.stringify(setup)};if(path.endsWith('/sources'))return {...${JSON.stringify(prepared)},source:body};if(path==='portfolio/risk/jobs')return new Promise(resolve=>release=()=>resolve({id:'job',requestId:body.requestId,state:'queued',kind:'economic_lifecycle'}));throw Error('Unexpected '+path);};${mount}})()`,
        );
        await evaluate(selectSource);
        await evaluate(
          "document.querySelector('[data-economic=prepare]').click()",
        );
        await settle();
        await evaluate(
          "document.querySelector('[data-economic=method]').selectedIndex=1;document.querySelector('[data-economic=method]').dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-economic=confidence]').value='0.99';document.querySelector('[data-economic=queue]').click()",
        );
        await settle();
        await evaluate(
          "selected={...selected,context:{...selected.context,snapshotId:'other-header'}};desk.reset();release()",
        );
        await settle();
        assert.equal(
          await evaluate("document.querySelector('#result').textContent"),
          "",
        );
        assert.equal(await evaluate("desk.unconfirmed()"), false);
      },
    ),
);
test(
  "a self-consistent response for another snapshot cannot replace the result of this exact calculation",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="form"></div><div id="result"></div>',
      async (evaluate) => {
        await evaluate(
          `(async()=>{window.actor='operator';window.selected=${JSON.stringify(scope)};window.errors=[];window.sent=[];const api=async(path,body)=>{if(path.endsWith('/setup'))return ${JSON.stringify(setup)};if(path.endsWith('/sources'))return {...${JSON.stringify(prepared)},source:body};if(path==='portfolio/risk'){const report=${JSON.stringify(economicReport())};report.source={...body.context,snapshotId:'another-consistent-snapshot'};report.snapshotId=report.source.snapshotId;report.request=body.economic;report.pricingPolicy=body.pricingPolicy;return report;}if(path==='amounts/display')return body.map(r=>r.value);throw Error('Unexpected '+path);};${mount}})()`,
        );
        await evaluate(selectSource);
        await evaluate(
          "document.querySelector('[data-economic=prepare]').click()",
        );
        await settle();
        await evaluate(
          "document.querySelector('[data-economic=method]').selectedIndex=1;document.querySelector('[data-economic=method]').dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('[data-economic=confidence]').value='0.99';document.querySelector('[data-economic=run]').click()",
        );
        await settle();
        assert.equal(
          await evaluate("document.querySelector('#result').textContent"),
          "",
        );
        assert.match((await evaluate("errors")).join(" "), /match|captured/i);
        await evaluate("desk.reset()");
      },
    ),
);

test(
  "a lifecycle change discards prepared current sources while preserving captured reports",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage(
      '<div id="form"></div><div id="result"></div>',
      async (evaluate) => {
        await evaluate(
          `(async()=>{window.actor='reader';window.selected=${JSON.stringify(scope)};window.errors=[];const api=async(path,body)=>path.endsWith('/setup')?${JSON.stringify(setup)}:path==='amounts/display'?body.map(r=>r.value):{id:'job',state:'completed',kind:'economic_lifecycle',result:${JSON.stringify(economicReport())}};${mount}await desk.openJob('job');})()`,
        );
        await settle();
        const captured = await evaluate(
          "document.querySelector('#result').textContent",
        );
        await evaluate("desk.financialChanged()");
        assert.equal(
          await evaluate("document.querySelector('#result').textContent"),
          captured,
        );
        assert.equal(await evaluate("desk.jobId()"), "job");
        assert.equal(await evaluate("desk.canDownload()"), true);
        assert.equal(
          await evaluate(
            "document.querySelector('[data-economic=run]').disabled",
          ),
          true,
        );
        assert.equal(
          await evaluate(
            "document.querySelector('[data-economic=prepare]').disabled",
          ),
          true,
        );
        assert.match(
          await evaluate(
            "document.querySelector('[data-economic=note]').textContent",
          ),
          /Lifecycle facts changed.*Captured reports/,
        );
        await evaluate("desk.reset()");
      },
    ),
);
