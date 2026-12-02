import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";

test(
  "changing a lifecycle holding or swap period retains edits until discard is accepted",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<div id="host"></div>', async (evaluate) => {
      await evaluate(`(async()=>{const {mountLifecycleSettings}=await import('/lifecycle-settings.js');window.allow=false;window.asked=0;const offer=(id,handler,action)=>({target:{handler,scopeId:id,bindingId:id},action,label:action,occurrenceId:id,subject:{reference:id}});
 const data={actions:[offer('option','listed_option','option.expiry'),offer('swap','financial_swap','swap.determine')],policies:[],optionProfiles:[],swapProfiles:[],marginPolicies:[],choices:{actions:[{code:'option.expiry',configurationPermission:'AmendTrade'},{code:'swap.determine',configurationPermission:'AmendTrade'}],swapRounding:['round'],swapDue:['due'],swapRecognition:['recognize'],swapCorrection:['correct']},swapOccurrences:[0,1].map(i=>({trade_id:'swap',binding_id:'swap',occurrence_id:String(i),membership_ordinal:i,payment_ordinal:0,delivery_from:'2026-11-01',delivery_to:'2026-12-01',payment_at:'2026-12-02T15:00:00Z'}))};
 window.view=mountLifecycleSettings(document.querySelector('#host'),data,{api:async()=>({}),act:async f=>f(),zone:()=> 'America/Chicago',permission:()=>true,queue:async()=>{},current:()=>true,changed(){},confirmDiscard:async()=>{asked++;return allow;}});const target=document.querySelector('#host>label select');target.value='action:0';target.dispatchEvent(new Event('change'));})()`);
      await new Promise((r) => setTimeout(r, 20));
      await evaluate(
        "(()=>{const form=document.querySelector('form');form.dataset.draft='retained';form.querySelector('select').dispatchEvent(new Event('change',{bubbles:true}));const target=document.querySelector('#host>label select');target.value='action:1';target.dispatchEvent(new Event('change'));})()",
      );
      await new Promise((r) => setTimeout(r, 20));
      assert.equal(await evaluate("asked"), 1);
      assert.equal(
        await evaluate("document.querySelector('form').dataset.draft"),
        "retained",
      );
      assert.equal(
        await evaluate("document.querySelector('#host>label select').value"),
        "action:0",
      );
      await evaluate(
        "allow=true;document.querySelector('#host>label select').value='action:1';document.querySelector('#host>label select').dispatchEvent(new Event('change'))",
      );
      await new Promise((r) => setTimeout(r, 20));
      await evaluate(
        "(()=>{const period=Array.from(document.querySelectorAll('label')).find(l=>l.textContent.startsWith('Payment period')).querySelector('select');period.value='0';period.dispatchEvent(new Event('change'));})()",
      );
      await new Promise((r) => setTimeout(r, 20));
      await evaluate(
        "(()=>{const control=Array.from(document.querySelectorAll('label')).find(l=>l.textContent.startsWith('Cash rounding')).querySelector('select');control.value='round';control.dispatchEvent(new Event('change',{bubbles:true}));const period=Array.from(document.querySelectorAll('label')).find(l=>l.textContent.startsWith('Payment period')).querySelector('select');allow=false;period.value='1';period.dispatchEvent(new Event('change'));})()",
      );
      await new Promise((r) => setTimeout(r, 20));
      assert.equal(
        await evaluate(
          "Array.from(document.querySelectorAll('label')).find(l=>l.textContent.startsWith('Payment period')).querySelector('select').value",
        ),
        "0",
      );
      assert.equal(
        await evaluate(
          "Array.from(document.querySelectorAll('label')).find(l=>l.textContent.startsWith('Cash rounding')).querySelector('select').value",
        ),
        "round",
      );
      assert.equal(await evaluate("view.edited()"), true);
    }),
);

test(
  "net settings select exact native currency and saved policies without recording cash",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<div id="host"></div>', async (evaluate) => {
      await evaluate(`(async()=>{const {mountLifecycleSettings}=await import('/lifecycle-settings.js');window.sent=[];window.errors=[];const offer={target:{handler:'financial_swap_net',scopeId:'swap',bindingId:'binding'},action:'swap.net',label:'Record observed net settlement',occurrenceId:'profile',revision:3,subject:{reference:'TR-000001'}};
 const data={actions:[offer],policies:[{id:'policy',revision:2,action:'swap.net',mode:'review',from_at:'2026-01-01T00:00:00Z',until_at:'2027-01-01T00:00:00Z'}],optionProfiles:[],swapProfiles:[],swapNetProfiles:[],marginPolicies:[],choices:{actions:[{code:'swap.net',configurationPermission:'AmendTrade'}],swapNet:['explicit_same_due_swap_net_v1'],swapRounding:['currency_minor_units_to_even_v1'],swapDue:['swap_due_nominal_v1'],swapRecognition:['swap_completed_period_trading_pnl_v1'],swapCorrection:['swap_explicit_correction_due_v1']},swapOccurrences:[{trade_id:'swap',binding_id:'binding',reference_catalog_id:'ref-catalog',reference_revision_id:'ref-revision',currency_code:'usd',decimal_places:2}]};
 window.view=mountLifecycleSettings(document.querySelector('#host'),data,{api:async()=>({}),act:async f=>{try{await f();}catch(e){errors.push(String(e));}},zone:()=> 'America/Chicago',permission:()=>true,queue:async(path,body)=>sent.push({path,body}),current:()=>true,changed(){},confirmDiscard:async()=>true},offer);})()`);
      await new Promise((r) => setTimeout(r, 30));
      assert.match(
        await evaluate("document.querySelector('form').textContent"),
        /Saving these settings records no cash/,
      );
      await evaluate(
        "(()=>{for(const select of document.querySelectorAll('form select')){select.selectedIndex=1;select.dispatchEvent(new Event('change',{bubbles:true}));}document.querySelector('form').requestSubmit();})()",
      );
      await new Promise((r) => setTimeout(r, 30));
      assert.deepEqual(await evaluate("errors"), []);
      const [result] = await evaluate("sent");
      assert.equal(result.path, "lifecycle/swaps/net/configure");
      assert.equal(result.body.originRevision, 3);
      assert.equal(result.body.policyId, "policy");
      assert.equal(result.body.policyRevision, 2);
      assert.equal(result.body.referenceCatalogId, "ref-catalog");
      assert.equal(result.body.referenceRevisionId, "ref-revision");
      assert.equal(result.body.currency, "usd");
      assert.equal(result.body.decimalPlaces, 2);
      assert.equal(result.body.netPolicy, "explicit_same_due_swap_net_v1");
      assert.equal(result.body.expectedRevision, 0);
    }),
);

test(
  "a reused side template edits its own independent membership profile",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<div id="host"></div>', async (evaluate) => {
      await evaluate(`(async()=>{const {mountLifecycleSettings}=await import('/lifecycle-settings.js');window.sent=[];window.errors=[];
 const offer={target:{handler:'financial_swap',scopeId:'swap',bindingId:'binding'},action:'swap.determine',label:'Determine',occurrenceId:'shared-template',profileId:'second-profile',revision:1,subject:{reference:'Synthetic swap'}};
 const policy={id:'policy',revision:1,action:'swap.determine',mode:'review',from_at:'2026-01-01T00:00:00Z',until_at:'2027-01-01T00:00:00Z'};
 const periods=[0,1].map(i=>({trade_id:'swap',binding_id:'binding',occurrence_id:'shared-template',origin_revision:1,membership_ordinal:i,payment_ordinal:0,delivery_from:'2026-11-01',delivery_to:'2026-12-01',payment_at:'2026-12-02T15:00:00Z',reference_catalog_id:'ref',reference_revision_id:'ref-version',currency_code:'usd',decimal_places:2}));
 const profiles=periods.map((p,i)=>({...p,id:i?'second-profile':'first-profile',action:'swap.determine',revision:i?1:5,policy_id:'policy',policy_revision:1,rounding_policy:'round',due_policy:'due',recognition_policy:'recognize',correction_policy:'correct'}));
 const data={actions:[offer],policies:[policy],optionProfiles:[],swapProfiles:profiles,marginPolicies:[],choices:{actions:[{code:'swap.determine',configurationPermission:'AmendTrade'}],swapRounding:['round'],swapDue:['due'],swapRecognition:['recognize'],swapCorrection:['correct']},swapOccurrences:periods};
 mountLifecycleSettings(document.querySelector('#host'),data,{api:async()=>({}),act:async f=>{try{await f();}catch(e){errors.push(String(e));}},zone:()=> 'America/Chicago',permission:()=>true,queue:async(path,body)=>sent.push({path,body}),current:()=>true,changed(){},confirmDiscard:async()=>true},offer);})()`);
      await new Promise((r) => setTimeout(r, 20));
      await evaluate(
        "(()=>{const s=Array.from(document.querySelectorAll('label')).find(l=>l.textContent.startsWith('Payment period')).querySelector('select');s.value='1';s.dispatchEvent(new Event('change'));})()",
      );
      await new Promise((r) => setTimeout(r, 20));
      await evaluate("document.querySelector('form').requestSubmit()");
      await new Promise((r) => setTimeout(r, 20));
      assert.deepEqual(await evaluate("errors"), []);
      const [result] = await evaluate("sent");
      assert.equal(result.path, "lifecycle/swaps/configure");
      assert.equal(result.body.profileId, "second-profile");
      assert.equal(result.body.expectedRevision, 1);
      assert.equal(result.body.membershipOrdinal, 1);
    }),
);
