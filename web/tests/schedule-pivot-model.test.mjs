import test from "node:test";
import assert from "node:assert/strict";
import { schedulePivotTable } from "../dist/schedule-pivot-model.js";
const spec = {
  convention: "schedule_row_totals_v1",
  groupBy: ["side", "month"],
  measures: ["quantity"],
};
const choices = [
  ["side", "Side"],
  ["month", "Month"],
  ["quantity", "Quantity"],
];
const group = (side, month, value, patch = {}) => ({
  dimensions: {
    side: { key: side, label: "Side" },
    month: { key: month, label: month },
  },
  kind: "Delivery",
  quantitySpecification: { revision: "v1", code: "energy" },
  quantityReferenceKind: "quantity_specification",
  currency: { code: "money" },
  quantityLabel: "MWh",
  currencyLabel: "USD",
  rows: 3,
  values: {
    quantity: { value, reason: value === null ? "missing_values" : null },
  },
  ...patch,
});
test("pivot reshapes exact server groups, keeps gaps and missing values distinct, and separates exact unit identities", () => {
  const groups = [
    group("a", "Jan", "1/3"),
    group("a", "Feb", null),
    group("b", "Jan", "5"),
    group("a", "Jan", "7", {
      quantitySpecification: { revision: "v2", code: "energy" },
    }),
  ];
  const table = schedulePivotTable(
    { spec, rows: 12, groups },
    ["month"],
    choices,
  );
  assert.equal(table.rows.length, 3);
  assert.equal(table.headers.length, 6);
  assert.ok(table.rows.some((r) => r.includes("1/3")));
  assert.ok(
    table.displayRows.some((r) => r.some((c) => c.includes("missing values"))),
  );
  assert.ok(
    table.displayRows.some((r) => r.includes("—")),
    "an absent cell has no invented zero",
  );
  assert.throws(
    () =>
      schedulePivotTable(
        { spec, rows: 6, groups: [groups[0], groups[0]] },
        ["month"],
        choices,
      ),
    /Duplicate/,
  );
});
test("a column-only pivot is refused and an empty result stays empty", () => {
  assert.throws(
    () =>
      schedulePivotTable(
        { spec, rows: 0, groups: [] },
        ["side", "month"],
        choices,
      ),
    /row dimension/,
  );
  assert.deepEqual(
    schedulePivotTable({ spec, rows: 0, groups: [] }, [], choices).rows,
    [],
  );
});

test("incomplete or malformed group counts cannot claim a complete source", () => {
  assert.throws(
    () =>
      schedulePivotTable(
        { spec, rows: 4, groups: [group("a", "Jan", "1")] },
        [],
        choices,
      ),
    /complete|count/,
  );
});

test("rowCount values must agree with their complete group metadata", () => {
  const counted = { ...spec, measures: ["rowCount"] };
  const g = group("a", "Jan", "1", {
    values: { rowCount: { value: "2", reason: null } },
  });
  assert.throws(
    () =>
      schedulePivotTable(
        { spec: counted, rows: 3, groups: [g] },
        [],
        [...choices, ["rowCount", "Rows"]],
      ),
    /count/i,
  );
  g.values.rowCount = { value: null, reason: "missing_values" };
  assert.throws(
    () =>
      schedulePivotTable(
        { spec: counted, rows: 3, groups: [g] },
        [],
        [...choices, ["rowCount", "Rows"]],
      ),
    /count/i,
  );
});
