import { savedSideGroups } from "./side-layout-fixtures.mjs";
import test from "node:test";
import assert from "node:assert/strict";
import {
  operatingBooking,
  unchangedOperatingReview,
} from "../dist/structured-power-trades-model.js";

test("new operating booking carries exact parties, book and reviewed plan without quantity scaling", () => {
  const plan = {
    snapshotId: "selected",
    facilityId: "facility",
    facilityVersion: 2,
    valuation: { perspective: "resource_right_holder_v1" },
  };
  const fields = {
    bookId: "book",
    legalEntity: { id: "entity", revision: 3 },
    counterparty: { id: "party", revision: 4 },
    reason: "Synthetic new right",
    convention: "supplied_operating_right_trade_v1",
  };
  const request = operatingBooking("operation", fields, plan);
  assert.deepEqual(request, {
    operationId: "operation",
    tradeId: null,
    expectedRevision: 0,
    bookId: "book",
    legalEntityId: "entity",
    legalEntityRevision: 3,
    counterpartyId: "party",
    counterpartyRevision: 4,
    reason: "Synthetic new right",
    convention: "supplied_operating_right_trade_v1",
    plan,
  });
  assert.equal(Object.hasOwn(request, "quantity"), false);
  assert.throws(
    () => operatingBooking("operation", { ...fields, legalEntity: null }, plan),
    /exact legal entity/,
  );
  assert.throws(
    () => operatingBooking("operation", fields, { ...plan, valuation: null }),
    /valued operating plan/,
  );
});
test("review belongs to one exact plan and booking selection", () => {
  const body = {
    operationId: "request",
    bookId: "book",
    plan: { snapshotId: "snapshot", facilityVersion: 2 },
  };
  assert.equal(unchangedOperatingReview(body, structuredClone(body)), true);
  assert.equal(
    unchangedOperatingReview(body, { ...body, bookId: "other" }),
    false,
  );
  assert.equal(
    unchangedOperatingReview(body, {
      ...body,
      plan: { ...body.plan, facilityVersion: 3 },
    }),
    false,
  );
});

test("reviewed operating bookings retain explicit ordered composition instead of a legacy valuation", () => {
  const plan = {
    snapshotId: "selected",
    facilityId: "facility",
    facilityVersion: 2,
    valuation: null,
    composition: {
      implementation: "operating_side_composition_v2",
      sides: [{ key: "fee_b" }, { key: "fee_a" }],
    },
  };
  const fields = {
    bookId: "book",
    legalEntity: { id: "entity", revision: 3 },
    counterparty: { id: "party", revision: 4 },
    reason: "Synthetic independent Sides",
    convention: "supplied_operating_right_trade_v1",
  };
  assert.deepEqual(operatingBooking("operation", fields, plan).plan, plan);
  assert.equal(
    unchangedOperatingReview(plan, {
      ...plan,
      composition: {
        ...plan.composition,
        sides: [...plan.composition.sides].reverse(),
      },
    }),
    false,
  );
});

import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";
test(
  "operating booking requires unchanged reviewed terms and retains an unknown save under the original actor",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<main id="host"></main>', async (evaluate) => {
      const result = await evaluate(
        `(async()=>{const {setupStructuredPowerTrades}=await import('/structured-power-trades-view.js');const host=document.getElementById('host'),calls=[];let last=Promise.resolve(),actor='alpha',unknown=true,receipt;const plan={snapshotId:'s',facilityId:'f',facilityVersion:2,valuation:{energyPrice:{fixedPrice:'100.000000000001'}}};const preview={valuation:{value:{numerator:'610',denominator:'1'},currency:{code:'usd'},sides:[{name:'discharge',coefficient:'1',grossValue:{numerator:'810',denominator:'1'},contribution:{numerator:'810',denominator:'1'}}]},limitations:['Supplied plan; no optimizer.']};const api=async(path,body)=>{calls.push({path,body:structuredClone(body)});if(path.endsWith('/catalog'))return {snapshotId:'s',contextId:'c',books:[{id:'b',name:'Book'}],legalEntities:[{id:'e',revision:2,name:'Entity'}],counterparties:[{id:'p',revision:3,name:'Party'}],convention:'supplied_operating_right_trade_v1',canBook:true};if(path==='amounts/display')return body.map(x=>x.value);if(path.endsWith('/preview')||path.endsWith('/valuation'))return preview;if(path.endsWith('/directory'))return {trades:[{tradeId:'trade',tradeReference:'RIGHT1',facilityName:'Saved facility',resourceKind:'battery',revision:1}],total:1,nextOffset:null};if(path.endsWith('/book')){receipt={operationId:body.operationId,tradeId:'trade',revision:1,instrumentId:'i',bindingId:'bind',changed:true};if(unknown){unknown=false;throw Object.assign(Error('Reply unknown'),{code:'response_unknown'});}return receipt;}if(path.endsWith('/status'))return receipt??null;if(path.endsWith('/get'))return {tradeId:'trade',revision:1,instrumentId:'i',bindingId:'bind',bookId:'b',facilityId:'f',facilityVersion:2,effectiveAt:'2021-01-01T00:00:00Z',tradeReference:'RIGHT1',resourceKind:'battery',facilityCode:'facility',facilityName:'Synthetic facility',book:'Book',terms:{},sides:[{slot:0,name:'Energy output',coefficient:'1',scheduleId:'schedule'}],sideGroups:${JSON.stringify(savedSideGroups("bind", ["Operating-right energy output"]))}};throw Error(path);};const widget=setupStructuredPowerTrades(host,{zone:()=> 'UTC',api,act:work=>last=(async()=>{try{await work();}catch(e){}})(),busy:()=>false,source:()=>({snapshotId:'s',contextKey:'working'}),identity:()=>actor,plan:()=>structuredClone(plan),changed:()=>{}});const field=t=>[...host.querySelectorAll('label')].find(x=>x.firstChild.textContent===t).querySelector('input,select');const set=(t,v)=>{const n=field(t);n.value=v;n.dispatchEvent(new Event('input',{bubbles:true}));};const click=async t=>{[...host.querySelectorAll('button')].find(x=>x.textContent===t).click();await last;};await widget.load();for(const [t,v]of Object.entries({'Operating trade book':'b','Operating trade legal entity':JSON.stringify(['e',2]),'Operating trade counterparty':JSON.stringify(['p',3]),'Operating trade convention':'supplied_operating_right_trade_v1','Operating trade reason':'Synthetic execution'}))set(t,v);const bookButton=[...host.querySelectorAll('button')].find(x=>x.textContent==='Book operating right');const before=bookButton.disabled;host.querySelector('form').requestSubmit();await last;const enabled=!bookButton.disabled;set('Saved operating trade book','b');await click('Show operating trades');field('Saved operating trade').value='trade';field('Saved operating trade').dispatchEvent(new Event('change'));await last;await click('Reprice saved operating trade');const savedBlocks=bookButton.disabled;host.querySelector('form').requestSubmit();await last;set('Operating trade reason','Changed execution');const stale=bookButton.disabled;host.querySelector('form').requestSubmit();await last;await click('Book operating right');const body=calls.find(x=>x.path.endsWith('/book')).body;actor='beta';widget.reset();await widget.load();const other=!widget.unconfirmed();actor='alpha';widget.reset();await widget.load();const original=widget.unconfirmed();await click('Check operating trade save');await click('Reprice saved operating trade');return {before,enabled,savedBlocks,stale,body,other,original,cleared:!widget.unconfirmed(),check:calls.find(x=>x.path.endsWith('/status')).body,priced:calls.find(x=>x.path.endsWith('/valuation')).body,visible:host.textContent.includes('RIGHT1')};})()`,
      );
      assert.equal(result.before, true);
      assert.equal(result.enabled, true);
      assert.equal(
        result.savedBlocks,
        true,
        "a saved trade valuation cannot stand in for reviewing a different new booking",
      );
      assert.equal(result.stale, true);
      assert.equal(result.body.tradeId, null);
      assert.equal(result.body.expectedRevision, 0);
      assert.equal(result.body.plan.facilityVersion, 2);
      assert.equal(
        result.body.plan.valuation.energyPrice.fixedPrice,
        "100.000000000001",
      );
      assert.equal(result.check.operationId, result.body.operationId);
      assert.equal(result.other, true);
      assert.equal(result.original, true);
      assert.equal(result.cleared, true);
      assert.deepEqual(result.priced, { snapshotId: "s", tradeId: "trade" });
      assert.equal(result.visible, true);
    }),
);
