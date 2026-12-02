import test from "node:test";
import assert from "node:assert/strict";
import { suggestedEntry, swingSplitTerms } from "../dist/gas-swing-split.js";

const cut = {
  periodFrom: "2041-01-01",
  periodThrough: "2041-01-31",
  keptDays: 15,
  periodDays: 31,
  limitPeriod: "delivery_month",
  totalBasis: "per_period_v1",
  totalMinimum: "29000",
  totalMaximum: "32000",
  changeCount: 10,
};
const read = {
  cut,
  kept: ["totalMinimum", "totalMaximum", "changeCount"],
  successor: ["totalMaximum", "changeCount"],
  budgets: ["stated", "shared"],
  suggestion: {
    kept: {
      totalMinimum: "14032.258064516129032258",
      totalMaximum: "15483.870967741935483871",
    },
    successor: {
      totalMinimum: "14967.741935483870967742",
      totalMaximum: "16516.129032258064516129",
    },
    belowStep: [],
  },
};

test("nothing is stated when the effective day cuts no coupled swing period", () => {
  assert.deepEqual(
    swingSplitTerms(null, {
      budget: "stated",
      kept: { changeCount: "3" },
      successor: {},
    }),
    {},
  );
  assert.deepEqual(
    swingSplitTerms(
      { cut: null, kept: [], successor: [], budgets: [], suggestion: null },
      { budget: "shared", kept: { changeCount: "3" }, successor: {} },
    ),
    {},
  );
});

test("the split sends the cut period and only the entered fields each binding states", () => {
  assert.deepEqual(
    swingSplitTerms(read, {
      budget: "stated",
      kept: { totalMinimum: "14000", changeCount: "", totalMaximum: "16500" },
      successor: { totalMinimum: "1", changeCount: "7" },
    }),
    {
      swingSplit: {
        periodFrom: "2041-01-01",
        kept: { totalMinimum: "14000", totalMaximum: "16500" },
        successor: { changeCount: "7" },
      },
    },
  );
  assert.deepEqual(
    swingSplitTerms(
      { ...read, successor: [] },
      {
        budget: "stated",
        kept: { changeCount: "3" },
        successor: { changeCount: "7" },
      },
    ),
    {
      swingSplit: {
        periodFrom: "2041-01-01",
        kept: { changeCount: "3" },
        successor: undefined,
      },
    },
  );
});

test("where a shared budget is offered nothing is sent until the person chooses, and entered limits do not choose", () => {
  assert.deepEqual(
    swingSplitTerms(read, {
      budget: null,
      kept: { changeCount: "3" },
      successor: { changeCount: "7" },
    }),
    {},
  );
});

test("a shared budget sends the cut period alone, whatever limits were typed", () => {
  assert.deepEqual(
    swingSplitTerms(read, {
      budget: "shared",
      kept: { changeCount: "3" },
      successor: {},
    }),
    { swingSplit: { periodFrom: "2041-01-01", shared: true } },
  );
  assert.deepEqual(
    swingSplitTerms(
      { ...read, budgets: ["shared"] },
      { budget: "shared", kept: {}, successor: {} },
    ),
    { swingSplit: { periodFrom: "2041-01-01", shared: true } },
  );
  assert.deepEqual(
    swingSplitTerms(
      { ...read, budgets: ["shared"] },
      { budget: "stated", kept: { changeCount: "3" }, successor: {} },
    ),
    {},
  );
});

test("a period an earlier amendment divided by statements takes statements with no choice", () => {
  assert.deepEqual(
    swingSplitTerms(
      { ...read, successor: [], budgets: ["stated"] },
      { budget: null, kept: { changeCount: "3" }, successor: {} },
    ),
    {
      swingSplit: {
        periodFrom: "2041-01-01",
        kept: { changeCount: "3" },
        successor: undefined,
      },
    },
  );
});

test("the suggestion fills the shown totals as the backend gave them and leaves changed days as typed", () => {
  assert.deepEqual(
    suggestedEntry(read, {
      budget: "stated",
      kept: { changeCount: "3", totalMinimum: "1" },
      successor: {},
    }),
    {
      budget: "stated",
      kept: {
        changeCount: "3",
        totalMinimum: "14032.258064516129032258",
        totalMaximum: "15483.870967741935483871",
      },
      successor: { totalMaximum: "16516.129032258064516129" },
    },
  );
});

test("a successor share the backend does not suggest is left as typed", () => {
  assert.deepEqual(
    suggestedEntry(
      { ...read, suggestion: { kept: read.suggestion.kept, successor: null } },
      { budget: "stated", kept: {}, successor: { totalMaximum: "2" } },
    ),
    {
      budget: "stated",
      kept: {
        totalMinimum: "14032.258064516129032258",
        totalMaximum: "15483.870967741935483871",
      },
      successor: { totalMaximum: "2" },
    },
  );
});

test("a side whose suggested totals would span less than one planning step is left as typed", () => {
  assert.deepEqual(
    suggestedEntry(
      {
        ...read,
        suggestion: {
          kept: null,
          successor: null,
          belowStep: ["kept", "successor"],
        },
      },
      { budget: "stated", kept: { totalMinimum: "1" }, successor: {} },
    ),
    { budget: "stated", kept: { totalMinimum: "1" }, successor: {} },
  );
});
