import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";
const context = {
  contextId: "10000000-0000-0000-0000-000000000001",
  snapshotId: "20000000-0000-0000-0000-000000000001",
  asOf: "2026-11-02T15:00:00Z",
  businessDate: "2026-11-02",
};
const base = {
  target: {
    handler: "financial_swap_net",
    scopeId: "30000000-0000-0000-0000-000000000001",
    bindingId: "40000000-0000-0000-0000-000000000001",
  },
  action: "swap.net",
  label: "Record observed net settlement",
  occurrenceId: "50000000-0000-0000-0000-000000000001",
  at: context.asOf,
  before: null,
  eligible: true,
  reason: null,
  revision: 1,
  stateVersion: 2,
  subject: {
    reference: "TR-000001",
    product: "Financial swap",
    bookId: "60000000-0000-0000-0000-000000000001",
    book: "Synthetic book",
  },
  policyId: "70000000-0000-0000-0000-000000000001",
  policyRevision: 1,
  selection: {
    snapshotId: context.snapshotId,
    profileId: "50000000-0000-0000-0000-000000000001",
    profileRevision: 1,
    net: {
      preview: {
        expectedVersion: 2,
        amount: "",
        allocations: [],
        reversesId: null,
      },
      effectiveAt: "",
      reference: "",
    },
  },
  requiredInputs: ["netSettlement", "effectiveAt", "reference"],
  inputChoices: {
    netDeterminationId: [
      { value: "fixed", label: "Fixed · -300 outstanding" },
      { value: "floating", label: "Floating · 350 outstanding" },
    ],
    reversesId: [
      { value: "original-net", label: "Synthetic original · 50 USD" },
    ],
  },
};
const discovery = (offer) => ({
  context,
  actions: [offer],
  policies: [
    {
      id: base.policyId,
      revision: 1,
      action: offer.action,
      mode: "review",
      from_at: "2026-01-01T00:00:00Z",
      until_at: "2027-01-01T00:00:00Z",
    },
  ],
  optionProfiles: [],
  swapProfiles: [],
  swapNetProfiles: [],
  marginPolicies: [],
  choices: {
    actions: [
      {
        code: offer.action,
        automatic: false,
        configurationPermission: "AmendTrade",
        executionPermission: "AmendTrade",
      },
    ],
    modes: ["manual", "review"],
    policyImplementation: "explicit_lifecycle_action_policy_v1",
    swapRounding: [],
    swapDue: [],
    swapRecognition: [],
    swapCorrection: [],
  },
});
const settle = () => new Promise((r) => setTimeout(r, 60));
async function open(
  evaluate,
  offer,
  details = {
    settlement: {
      amount: "50",
      grossPaid: "-300",
      grossReceived: "350",
      allocations: [
        { determinationId: "fixed", amount: "-300", remaining: "0" },
        { determinationId: "floating", amount: "350", remaining: "0" },
      ],
    },
  },
  zone = "America/Chicago",
) {
  await evaluate(
    `(async()=>{const {setupLifecycle}=await import('/lifecycle-view.js');window.sent=[];window.errors=[];const offer=${JSON.stringify(offer)};const api=async(path,body)=>{if(path==='lifecycle/view')return ${JSON.stringify(discovery(offer))};if(path==='time/inspect')return {candidates:[{instant:'2026-11-02T15:00:00Z',offset:'-06:00'}]};if(path==='lifecycle/preview'){sent.push(structuredClone(body));return {offer,hash:'a'.repeat(64),details:${JSON.stringify(details)}};}throw Error('Unexpected '+path);};window.desk=setupLifecycle(document.querySelector('#host'),{api,act:async f=>{try{await f();}catch(e){errors.push(String(e));}},busy:()=>false,identity:()=> 'operator',context:()=>({snapshotId:'header'}),historical:()=>false,zone:()=> ${JSON.stringify(zone)},permission:()=>true,changed(){}});await desk.load();})()`,
  );
  await settle();
  await evaluate(
    "document.querySelector('[data-lifecycle=rows] .tabulator-row').click()",
  );
  await settle();
}
test(
  "net action lets an operator enter gross lines and review each allocation before recording",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<div id="host"></div>', async (evaluate) => {
      await open(evaluate, base);
      assert.equal(
        await evaluate("!!document.querySelector('[data-net-mode]')"),
        true,
      );
      await evaluate(
        "(()=>{const mode=document.querySelector('[data-net-mode]');mode.value='net';mode.dispatchEvent(new Event('change'));document.querySelector('[data-net-add]').click();document.querySelector('[data-net-add]').click();const rows=document.querySelectorAll('[data-net-line]');for(const [i,id,amount] of [[0,'fixed','-300'],[1,'floating','350']]){rows[i].querySelector('select').value=id;rows[i].querySelector('input').value=amount;}document.querySelector('[data-net-amount]').value='50';const fields=[...document.querySelectorAll('label')];fields.find(x=>x.firstChild.textContent==='Observed payment time').querySelector('input').value='2026-11-02T09:00:00';fields.find(x=>x.firstChild.textContent==='Payment reference').querySelector('input').value='Synthetic net';document.querySelector('[data-lifecycle=panel] form').requestSubmit();})()",
      );
      await settle();
      assert.deepEqual(await evaluate("errors"), []);
      const request = await evaluate("sent[0]");
      assert.deepEqual(request.selection.net.preview.allocations, [
        { determinationId: "fixed", amount: "-300" },
        { determinationId: "floating", amount: "350" },
      ]);
      assert.equal(request.selection.net.preview.amount, "50");
      assert.equal(request.selection.net.reference, "Synthetic net");
      const review = await evaluate(
        "document.querySelector('[data-lifecycle-review]').textContent",
      );
      assert.match(review, /Gross paid.*-300/);
      assert.match(review, /Gross received.*350/);
      assert.match(review, /fixed.*-300.*floating.*350/i);
    }),
);
test(
  "single reversal selects the original native payment and retains its backend-supplied opposite amount",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<div id="host"></div>', async (evaluate) => {
      const offer = {
        ...base,
        target: { ...base.target, handler: "financial_swap" },
        action: "swap.payment",
        label: "Record observed payment",
        selection: {
          snapshotId: context.snapshotId,
          profileId: base.occurrenceId,
          profileRevision: 1,
          determination: null,
          payment: {
            expectedRevision: 1,
            expectedVersion: 3,
            determinationId: "",
            amount: "",
            effectiveAt: "",
            reference: "",
            reversesId: null,
          },
        },
        requiredInputs: [
          "determinationId",
          "amount",
          "effectiveAt",
          "reference",
        ],
        inputChoices: {
          determinationId: [
            { value: "native-contribution", label: "Synthetic contribution" },
          ],
          paymentReversal: [
            {
              value: JSON.stringify({
                determinationId: "native-contribution",
                amount: "-100",
                reversesId: "native-payment",
              }),
              label: "Synthetic received payment · 100 USD",
            },
          ],
        },
      };
      await open(evaluate, offer);
      assert.equal(
        await evaluate("!!document.querySelector('[data-payment-reversal]')"),
        true,
      );
      await evaluate(
        "(()=>{const reversal=document.querySelector('[data-payment-reversal]');reversal.selectedIndex=1;reversal.dispatchEvent(new Event('change'));const fields=[...document.querySelectorAll('label')];fields.find(x=>x.firstChild.textContent==='Observed payment time').querySelector('input').value='2026-11-02T09:00:00';fields.find(x=>x.firstChild.textContent==='Payment reference').querySelector('input').value='Synthetic reversal';document.querySelector('[data-lifecycle=panel] form').requestSubmit();})()",
      );
      await settle();
      assert.deepEqual(await evaluate("errors"), []);
      const request = await evaluate("sent[0]");
      assert.equal(request.selection.payment.reversesId, "native-payment");
      assert.equal(request.selection.payment.amount, "-100");
      assert.equal(
        request.selection.payment.determinationId,
        "native-contribution",
      );
    }),
);

for (const zone of ["America/Chicago", "Asia/Kathmandu"])
  test(
    "native swap determination review retains the contractual payment date in " +
      zone,
    { skip: !browserAvailable, timeout: browserTestTimeout },
    () =>
      withBrowserPage('<div id="host"></div>', async (evaluate) => {
        const offer = {
          ...base,
          target: { ...base.target, handler: "financial_swap" },
          action: "swap.determine",
          label: "Determine final payment",
          requiredInputs: [],
        };
        await open(
          evaluate,
          offer,
          {
            calculation: {
              amount: "-300.012345678901234567",
              currency: { code: "usd" },
              paymentAt: "2026-11-04T00:00:00Z",
            },
            previousTotal: "-280",
            proposedContribution: "-20.012345678901234567",
            settlement: { allocations: [{ amount: "7" }] },
          },
          zone,
        );
        await evaluate(
          "document.querySelector('[data-lifecycle=panel] form').requestSubmit()",
        );
        await settle();
        const review = await evaluate(
          "document.querySelector('[data-lifecycle-review]').textContent",
        );
        assert.match(review, /New contractual total.*-300\.012345678901234567/);
        assert.match(review, /Previous contractual total.*-280/);
        assert.match(review, /New contribution.*-20\.012345678901234567/);
        assert.match(review, /Contractual payment dateNov 4, 2026/);
        assert.doesNotMatch(review, /Contractual payment time/);
        assert.equal(
          await evaluate(
            "document.querySelector('[data-lifecycle-review] table')===null",
          ),
          true,
        );
      }),
  );
