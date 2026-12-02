import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";
const context = {
  contextId: "context",
  asOf: "2026-11-02T15:00:00Z",
  businessDate: "2026-11-02",
  snapshotId: "snapshot",
};
const future = {
  trade_id: "trade",
  binding_id: "binding",
  revision: 1,
  book_name: "Synthetic book",
  trade_reference: 1,
  lots: "2",
  series_code: "synthetic",
  product_name: "Synthetic future",
  definition_revision_id: "definition",
  contract_id: "contract",
  settlement_method: "cash",
  sources: [
    {
      curve_code: "official",
      curve_name: "Official settlement",
      reference_catalog_id: "reference",
      reference_revision_id: "version",
      currency_code: "usd",
    },
  ],
};
const choices = {
  policyImplementation: "dated_futures_margin_policy_v2",
  opening: ["after_opening_instant"],
  ties: ["to_even"],
  roundingStages: ["payment_total"],
  roundingScopes: ["held_binding_difference_payment_total_v1"],
  phases: ["final"],
  adoption: ["native_execution_inception_v1"],
  delivery: {
    implementations: ["gas_future_physical_delivery_v1"],
    carrying: ["nominal_mark_v1"],
    principalScopes: ["delivery_cumulative_principal_total_v1"],
    correctionDuePolicies: ["contractual_principal_due_v1"],
  },
};
const base = {
  context,
  actions: [],
  policies: [],
  optionProfiles: [],
  swapProfiles: [],
  marginPolicies: [],
  futuresSetup: [future],
  deliveryProfiles: [],
  deliveryAccounts: [],
  choices: { actions: [], futures: choices },
};
const settle = () => new Promise((r) => setTimeout(r, 30));
async function mount(evaluate, data) {
  await evaluate(
    `(async()=>{const {mountLifecycleSettings}=await import('/lifecycle-settings.js');window.sent=[];window.errors=[];const data=${JSON.stringify(data)};window.view=mountLifecycleSettings(document.querySelector('#host'),data,{api:async(path,body)=>({candidates:[{instant:body.localTime+(body.localTime.length===16?':00Z':'Z'),offset:'+00:00'}]}),act:async f=>{try{await f();}catch(e){errors.push(String(e));}},zone:()=> 'UTC',permission:()=>true,queue:async(path,body)=>sent.push({path,body}),current:()=>true,changed(){},confirmDiscard:async()=>{window.asked=(window.asked??0)+1;return window.allow!==false;}});window.field=(label,host=document.querySelector('#host'))=>Array.from(host.querySelectorAll('label')).find(l=>l.firstChild.textContent===label)?.querySelector('input,select');const target=document.querySelector('#host>label select');target.value='future:0';target.dispatchEvent(new Event('change'));})()`,
  );
  await settle();
}
async function margin(evaluate) {
  await evaluate(
    `(()=>{field('Setup task').value='margin';field('Setup task').dispatchEvent(new Event('change'));window.form=Array.from(document.querySelectorAll('form')).find(f=>f.textContent.includes('Save new margin policy'));for(const [label,value] of [['Official settlement curve','0'],['Available for adoption from','2026-01-01T00:00:00'],['Available for adoption until (exclusive)','2027-01-01T00:00:00'],['First settlement','after_opening_instant'],['Cash rounding increment','0.01'],['Rounding ties','to_even'],['Rounding stage','payment_total'],['Rounding scope','held_binding_difference_payment_total_v1']])field(label,form).value=value;Array.from(form.querySelectorAll('button')).find(b=>b.textContent==='Add settlement occurrence').click();for(const [label,value] of [['Settlement time','2026-11-02T15:00:00'],['Payment due time','2026-11-03T15:00:00'],['Settlement type','final']])field(label,form).value=value;})()`,
  );
  await settle();
}
test(
  "cash margin policy requires an explicit continuation choice and sends the nullable v2 contract",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<div id="host"></div>', async (evaluate) => {
      await mount(evaluate, base);
      await margin(evaluate);
      await evaluate(
        "form.dispatchEvent(new Event('submit',{cancelable:true}))",
      );
      await settle();
      assert.equal(await evaluate("sent.length"), 0);
      await evaluate(
        "field('Settlement continuation',form).value='cash';form.dispatchEvent(new Event('submit',{cancelable:true}))",
      );
      await settle();
      assert.equal(await evaluate("sent.length"), 1);
      assert.equal((await evaluate("sent[0]")).body.policy.delivery, null);
      assert.equal(
        (await evaluate("sent[0]")).body.policy.implementation,
        "dated_futures_margin_policy_v2",
      );
    }),
);
test(
  "physical margin uses an exact saved delivery revision and keeps enrollment separate from performance authority",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<div id="host"></div>', async (evaluate) => {
      const profile = {
        profile: {
          id: "delivery",
          revision: 4,
          name: "Synthetic delivery",
          definition_revision_id: "definition",
          contract_id: "contract",
        },
        gas: { account_id: "account" },
      };
      await mount(evaluate, {
        ...base,
        futuresSetup: [
          {
            ...future,
            settlement_method: "physical",
            deliveryProfiles: [profile],
            deliveryAccounts: [],
          },
        ],
        deliveryProfiles: [profile],
      });
      await margin(evaluate);
      await evaluate(
        "field('Settlement continuation',form).value=JSON.stringify(['delivery',4]);form.dispatchEvent(new Event('submit',{cancelable:true}))",
      );
      await settle();
      assert.deepEqual((await evaluate("sent[0]")).body.policy.delivery, {
        id: "delivery",
        revision: 4,
      });
      assert.match(
        await evaluate("document.querySelector('#host').textContent"),
        /delivery obligation.*title|title.*delivery obligation/i,
      );
      assert.equal(
        (await evaluate("sent")).some(
          (r) =>
            r.path === "lifecycle/execute" ||
            r.path === "lifecycle/gas/configure",
        ),
        false,
      );
    }),
);
test(
  "delivery terms send only explicit saved account, principal and enrollment choices through the typed configuration operation",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<div id="host"></div>', async (evaluate) => {
      const account = {
        id: "account",
        code: "Synthetic inventory",
        legal_entity_name: "Synthetic owner",
        book_name: "Synthetic book",
      };
      const enrollment = {
        id: "policy",
        revision: 3,
        action: "gas.futures.delivery",
        mode: "review",
        from_at: "2026-01-01T00:00:00Z",
        until_at: "2027-01-01T00:00:00Z",
      };
      await mount(evaluate, {
        ...base,
        policies: [enrollment],
        futuresSetup: [
          {
            ...future,
            settlement_method: "physical",
            deliveryAccounts: [account],
            deliveryProfiles: [],
          },
        ],
      });
      await evaluate(
        "field('Setup task').value='delivery';field('Setup task').dispatchEvent(new Event('change'))",
      );
      await settle();
      assert.equal(
        await evaluate("document.querySelectorAll('form').length"),
        1,
      );
      await evaluate(
        `(()=>{const form=document.querySelector('form');for(const [label,value] of [['Delivery name','Synthetic obligation'],['Delivery implementation','gas_future_physical_delivery_v1'],['Ownership account','account'],['Delivery starts','2026-11-03T09:00:00'],['Delivery ends (exclusive)','2026-12-01T09:00:00'],['Principal payment due','2026-12-03T09:00:00'],['Delivery carrying value','nominal_mark_v1'],['Principal cash increment','0.01'],['Principal rounding ties','to_even'],['Principal calculation','delivery_cumulative_principal_total_v1'],['Principal corrections','contractual_principal_due_v1'],['Enrollment policy',JSON.stringify(['policy',3])]])field(label,form).value=value;form.dispatchEvent(new Event('submit',{cancelable:true}));})()`,
      );
      await settle();
      const sent = await evaluate("sent");
      assert.equal(sent.length, 1);
      assert.equal(sent[0].path, "lifecycle/futures/delivery/configure");
      const { profile, expectedRevision, context: actual } = sent[0].body;
      assert.deepEqual(actual, context);
      assert.equal(expectedRevision, 0);
      assert.equal(profile.accountId, "account");
      assert.equal(profile.actionPolicyId, "policy");
      assert.equal(profile.actionPolicyRevision, 3);
      assert.equal(profile.fromAt, "2026-11-03T09:00:00Z");
      assert.equal(profile.principalIncrement, "0.01");
      assert.equal(profile.contractId, "contract");
      assert.equal(profile.definitionRevisionId, "definition");
      assert.equal(Object.hasOwn(profile, "automatic"), false);
    }),
);
test(
  "switching futures setup tasks keeps the single edited form until discard is accepted",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<div id="host"></div>', async (evaluate) => {
      await mount(evaluate, {
        ...base,
        futuresSetup: [
          {
            ...future,
            settlement_method: "physical",
            deliveryAccounts: [],
            deliveryProfiles: [],
          },
        ],
      });
      await margin(evaluate);
      await evaluate(
        "window.allow=false;window.asked=0;field('Cash rounding increment',form).value='0.03';field('Cash rounding increment',form).dispatchEvent(new Event('input',{bubbles:true}));field('Setup task').value='delivery';field('Setup task').dispatchEvent(new Event('change'))",
      );
      await settle();
      assert.equal(await evaluate("asked"), 1);
      assert.equal(await evaluate("field('Setup task').value"), "margin");
      assert.equal(
        await evaluate("field('Cash rounding increment',form).value"),
        "0.03",
      );
      await evaluate(
        "allow=true;field('Setup task').value='delivery';field('Setup task').dispatchEvent(new Event('change'))",
      );
      await settle();
      assert.equal(
        await evaluate("document.querySelectorAll('form').length"),
        1,
      );
      assert.equal(await evaluate("field('Setup task').value"), "delivery");
      assert.deepEqual(await evaluate("sent"), []);
    }),
);
