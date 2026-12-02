import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";
const choices = {
  sessions: [{ code: "synthetic_close", name: "Synthetic close" }],
  books: [{ id: "book", name: "Synthetic book" }],
  futuresPolicies: [
    {
      id: "margin",
      revision: 2,
      mode: "review",
      fromAt: "2026-01-01T00:00:00Z",
      untilAt: "2027-01-01T00:00:00Z",
    },
  ],
  canEnroll: true,
  canSweepOptions: true,
  canDeliverPhysically: false,
  actions: ["futures.margin", "option.expiry", "swap.determine"],
  discoveryPolicy: "lifecycle_close_sweep_v1",
  swapDuePolicy: "swap_period_ended_by_close_business_day_v1",
  knowledgePolicy: "current_knowledge_at_execution_v1",
  maximumPage: 8,
  maximumTimeoutSeconds: 30,
  maximumAttempts: 3,
  minimumIntervalSeconds: 60,
  maximumIntervalSeconds: 3600,
};
test(
  "close sweep requires explicit selections and sends exactly the chosen terms",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<section id="host"></section>', async (evaluate) => {
      await evaluate(`(async()=>{const {setupCloseSweep}=await import('/close-sweep.js');window.sent=[];window.field=k=>document.querySelector('[data-close-sweep="'+k+'"]');
  window.view=setupCloseSweep(document.querySelector('#host'),{api:async(path,body)=>{if(path==='time/inspect')return{candidates:[{instant:body.localTime+(body.localTime.length===16?':00Z':'Z'),offset:'+00:00'}]};
   if(path==='lifecycle/sweeps/choices')return ${JSON.stringify(choices)};throw Error(path);},act:work=>window.waiting=work(),busy:()=>false,pending:()=>false,
   identity:()=>'actor',zone:()=>'UTC',mutate:async(path,body)=>{sent.push({path,body});}});})()`);
      assert.equal(await evaluate("field('enroll').disabled"), true);
      await evaluate("field('choices').click();waiting");
      assert.equal(
        await evaluate("field('session').value"),
        "",
        "No session is preselected",
      );
      assert.equal(
        await evaluate(
          "[...field('physical').options].find(o=>o.value==='dispatch').disabled",
        ),
        true,
        "Physical dispatch needs gas holdings authority",
      );
      await evaluate("field('futures.margin').click()");
      assert.equal(
        await evaluate(
          "field('futures-policy').required&&!field('futures-policy').disabled",
        ),
        true,
      );
      assert.equal(await evaluate("field('swap-due').disabled"), true);
      await evaluate(`field('option.expiry').click();field('session').selectedIndex=1;field('books').options[0].selected=true;field('futures-policy').selectedIndex=1;
  field('physical').value='exclude';field('discovery').selectedIndex=1;field('knowledge').selectedIndex=1;
  for(const [key,value] of Object.entries({name:'Synthetic EOD sweep',from:'2026-10-01',to:'2026-12-01',due:'2026-11-29T18:00:00',expires:'2026-12-01T00:00:00',
   interval:'300','page-size':'8',dispatch:'4',timeout:'30',attempts:'2'})){field(key).value=value;field(key).dispatchEvent(new Event('input',{bubbles:true}));}
  field('due').dispatchEvent(new Event('change',{bubbles:true}));`);
      assert.equal(await evaluate("field('enroll').disabled"), false);
      await evaluate("field('enroll').click();waiting");
      const sent = await evaluate("sent");
      assert.equal(sent.length, 1);
      assert.equal(sent[0].path, "lifecycle/sweeps/enroll");
      assert.deepEqual(sent[0].body.source, {
        session: "synthetic_close",
        from: "2026-10-01",
        to: "2026-12-01",
        bookIds: ["book"],
        actions: ["futures.margin", "option.expiry"],
        futuresPolicyId: "margin",
        futuresPolicyRevision: 2,
        swapDuePolicy: null,
        physicalDelivery: false,
        discoveryPolicy: "lifecycle_close_sweep_v1",
        knowledgePolicy: "current_knowledge_at_execution_v1",
        pageLimit: 8,
        dispatchLimit: 4,
        childTimeoutSeconds: 30,
        childMaximumAttempts: 2,
      });
      assert.equal(sent[0].body.schedule.intervalSeconds, 300);
      assert.equal(sent[0].body.schedule.dueAt, "2026-11-29T18:00:00Z");
    }),
);
test(
  "close sweep choices show readable distinct captions while retaining exact identities",
  { skip: !browserAvailable, timeout: browserTestTimeout },
  () =>
    withBrowserPage('<section id="host"></section>', async (evaluate) => {
      const offered = {
        ...choices,
        sessions: [
          { code: "daily_close_b", name: "Synthetic_close" },
          { code: "daily_close_a", name: "Synthetic_close" },
        ],
        books: [
          { id: "book_b", name: "Synthetic_book" },
          { id: "book_a", name: "Synthetic_book" },
        ],
        futuresPolicies: [
          "22222222-2222-4222-8222-222222222222",
          "11111111-1111-4111-8111-111111111111",
        ].map((id) => ({ ...choices.futuresPolicies[0], id })),
      };
      await evaluate(`(async()=>{const {setupCloseSweep}=await import('/close-sweep.js');window.offered=${JSON.stringify(offered)};
  window.field=k=>document.querySelector('[data-close-sweep="'+k+'"]');setupCloseSweep(document.querySelector('#host'),{
   api:async()=>offered,act:work=>window.waiting=work(),busy:()=>false,pending:()=>false,identity:()=>'actor',zone:()=>'UTC',mutate:async()=>{}});
  field('choices').click();await waiting;})()`);
      const read = () =>
        evaluate(
          `Object.fromEntries(['session','books','futures-policy'].map(key=>[key,[...field(key).options].filter(o=>o.value).map(o=>({value:o.value,label:o.textContent}))]))`,
        );
      const first = await read();
      assert.deepEqual(
        first.session.map((o) => o.value),
        ["daily_close_b", "daily_close_a"],
      );
      assert.deepEqual(
        first.books.map((o) => o.value),
        ["book_b", "book_a"],
      );
      assert.deepEqual(
        first["futures-policy"].map((o) => JSON.parse(o.value)),
        offered.futuresPolicies.map((p) => [p.id, p.revision]),
      );
      for (const rows of Object.values(first)) {
        assert.equal(new Set(rows.map((o) => o.label)).size, rows.length);
        assert.ok(
          rows.every(
            (o) =>
              !/[a-z0-9]_[a-z0-9]|[0-9a-f]{8}-[0-9a-f-]{27}/i.test(o.label),
          ),
          JSON.stringify(rows),
        );
      }
      assert.ok(
        first["futures-policy"].every((o) =>
          /Review · Version 2/.test(o.label),
        ),
      );
      await evaluate(
        "offered.sessions.reverse();offered.books.reverse();offered.futuresPolicies.reverse();field('choices').click();waiting",
      );
      const second = await read();
      for (const key of Object.keys(first))
        assert.deepEqual(
          second[key].toSorted((a, b) => a.value.localeCompare(b.value)),
          first[key].toSorted((a, b) => a.value.localeCompare(b.value)),
        );
    }),
);
