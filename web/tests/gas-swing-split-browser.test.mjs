import test from "node:test";
import assert from "node:assert/strict";
import {
  browserAvailable,
  browserTestTimeout,
  withBrowserPage,
} from "./browser-page.mjs";

// The split section draws what the backend's split read says (D503): its refusal, and why it suggests no successor share,
// and the budgets it offers (D508).
const browser = { skip: !browserAvailable, timeout: browserTestTimeout };
const cut = {
  periodFrom: "2041-01-01",
  periodThrough: "2041-01-15",
  keptDays: 15,
  periodDays: 31,
  periodStart: "2041-01-01",
  periodEnd: "2041-01-31",
  calendarDays: 31,
  keptCut: true,
  stated: false,
  shared: false,
  limitPeriod: "delivery_month",
  totalBasis: "per_period_v1",
  totalMinimum: "29000",
  totalMaximum: "32000",
  changeCount: 10,
};
const kept = {
  totalMinimum: "14032.258064516129032258",
  totalMaximum: "15483.870967741935483871",
};
const read = (successor, successorWithheld, budgets = ["stated"]) => ({
  cut,
  kept: ["totalMinimum", "totalMaximum", "changeCount"],
  successor,
  budgets,
  suggestion: { kept, successor: null, belowStep: [], successorWithheld },
  withheld: null,
  refusal: null,
});
const draw = (value, budget = null) => `(async()=>{
 const {renderSwingSplit}=await import('/gas-swing-split.js'),host=document.querySelector('#host');
 renderSwingSplit(host,${JSON.stringify(value)},{budget:${JSON.stringify(budget)},kept:{},successor:{}},'MMBtu',{choose(){},edit(){},suggest(){}},false);
 const text=role=>host.querySelector('[data-role='+role+']')?.textContent??null;
 return {hidden:host.hidden,refusal:text('swing-split-refusal'),alert:host.querySelector('[data-role=swing-split-refusal]')?.getAttribute('role')??null,
  period:text('swing-split-period'),successor:text('swing-split-successor-withheld'),suggest:text('swing-split-suggest'),
  budgets:[...host.querySelectorAll('[data-role=swing-split-budget] input')].map(i=>[i.value,i.checked]),
  inputs:host.querySelectorAll('[data-role^=swing-split-] input:not([type=radio])').length,shared:text('swing-split-shared')};
})()`;
const page = '<div id="host" hidden></div>';

test(
  "a refused extension of a cut term shows the backend message alone",
  browser,
  () =>
    withBrowserPage(page, async (evaluate) => {
      const message =
        "The new terms run a swing source past 2041-01-31. Synthetic refusal text.";
      assert.deepEqual(
        await evaluate(
          draw({
            cut: null,
            kept: [],
            successor: [],
            budgets: [],
            suggestion: null,
            withheld: null,
            refusal: { code: "gas_amendment_swing_extension", message },
          }),
        ),
        {
          hidden: false,
          refusal: message,
          alert: "alert",
          period: null,
          successor: null,
          suggest: null,
          budgets: [],
          inputs: 0,
          shared: null,
        },
      );
    }),
);

// D508: where the backend offers a shared budget the section asks how the cut period is held, with neither way chosen, and
// shows the limits to state only once statements are chosen.
test(
  "the section offers both budgets unchosen and shows statements or the shared note only once chosen",
  browser,
  () =>
    withBrowserPage(page, async (evaluate) => {
      const both = read(["totalMinimum", "totalMaximum", "changeCount"], null, [
        "stated",
        "shared",
      ]);
      const open = await evaluate(draw(both));
      assert.deepEqual(
        [open.budgets, open.inputs, open.suggest, open.shared],
        [
          [
            ["stated", false],
            ["shared", false],
          ],
          0,
          null,
          null,
        ],
      );
      const stated = await evaluate(draw(both, "stated"));
      assert.deepEqual(
        [stated.budgets, stated.inputs, stated.suggest, stated.shared],
        [
          [
            ["stated", true],
            ["shared", false],
          ],
          6,
          "Suggest totals pro rata by days",
          null,
        ],
      );
      const shared = await evaluate(draw(both, "shared"));
      assert.deepEqual(
        [shared.budgets, shared.inputs, shared.suggest],
        [
          [
            ["stated", false],
            ["shared", true],
          ],
          0,
          null,
        ],
      );
      assert.match(
        shared.shared,
        /valued once, and each binding is attributed the share of that value its gas days bear/,
      );
      const kept = await evaluate(draw({ ...both, budgets: ["shared"] }));
      assert.deepEqual([kept.budgets, kept.inputs], [[["shared", false]], 0]);
    }),
);

test(
  "the successor note says why no share of the cut period is suggested for the new terms",
  browser,
  () =>
    withBrowserPage(page, async (evaluate) => {
      const days = await evaluate(
        draw(
          read(["totalMinimum", "totalMaximum", "changeCount"], "other_days"),
        ),
      );
      assert.equal(
        days.successor,
        "No totals are suggested for the new terms: their first period is not the rest of this period.",
      );
      assert.equal(days.suggest, "Suggest totals pro rata by days");
      assert.equal(days.refusal, null);
      const shape = await evaluate(
        draw(read(["totalMinimum", "totalMaximum"], "other_shape")),
      );
      assert.equal(
        shape.successor,
        "No totals are suggested for the new terms: their right limits periods another way.",
      );
      assert.equal(
        (
          await evaluate(
            draw(read(["totalMinimum", "totalMaximum", "changeCount"], null)),
          )
        ).successor,
        null,
      );
    }),
);
