import test from "node:test";
import assert from "node:assert/strict";
import { sideScheduleTable } from "../dist/side-schedule-rows.js";

// Two synthetic Sides: a daily gas Side read as one run, and a priced Side read in two monthly delivery windows. The page's own instant
// formatter is a stand-in; the table only hands it the backend's instants.
const instant = (at) => `[${at}]`;
const lifecycle = {
  delivery: "Scheduled",
  due: "NotDue",
  cash: "Remaining",
  economicClass: null,
  coverage: "Discounted",
  unavailableReason: null,
  fulfillment: null,
};
const row = (key, patch = {}) => ({
  key,
  kind: "Delivery",
  deliveryFrom: "2041-01-01",
  deliveryTo: "2041-01-02",
  start: null,
  end: null,
  valueAt: "2041-02-10T00:00:00Z",
  paymentAt: null,
  quantity: "100",
  price: "3.02",
  amount: "302",
  discountFactor: "1",
  presentValue: "302",
  quantityState: "contractual_quantity_v1",
  priceStates: ["Projected"],
  quantitySpecification: { code: "synthetic_mmbtu" },
  quantityLabel: "MMBtu",
  currency: { code: "synthetic_usd" },
  currencyLabel: "USD",
  priceUnitLabel: "USD/MMBtu",
  quoteMultiplier: null,
  operatingDate: "2041-01-01",
  paid: null,
  outstanding: null,
  lifecycle,
  ...patch,
});
const kindTotal = (kind, rows, quantity, amount) => ({
  kind,
  rows,
  quantity,
  quantitySpecification: { code: "synthetic_mmbtu" },
  quantityLabel: "MMBtu",
  quantityReason: null,
  amount,
  currency: { code: "synthetic_usd" },
  currencyLabel: "USD",
  amountReason: null,
});
const gas = {
  slot: 0,
  label: "Gas · Side 1",
  window: null,
  total: 2,
  rows: [
    row("1:0"),
    row("1:1", {
      deliveryFrom: "2041-01-02",
      deliveryTo: "2041-01-03",
      operatingDate: "2041-01-02",
      quantity: "-50",
      amount: "-151",
      presentValue: "-151",
    }),
  ],
  totals: {
    rows: 2,
    presentValue: "151",
    currency: { code: "synthetic_usd" },
    currencyLabel: "USD",
    presentValueReason: null,
    kinds: [kindTotal("Delivery", 2, "50", "151")],
  },
};
const hourly = (n, day) =>
  row(`4:${n}`, {
    deliveryFrom: null,
    deliveryTo: null,
    start: `${day}T0${n}:00:00Z`,
    end: `${day}T0${n + 1}:00:00Z`,
    operatingDate: day,
    quantity: "1",
    amount: "-40",
    presentValue: "-40",
  });
const january = {
  slot: 1,
  label: "Floating · Side 2",
  window: { id: "2041-01-01", label: "Jan 2041" },
  total: 744,
  rows: [hourly(0, "2041-01-01")],
  totals: {
    rows: 744,
    presentValue: "-29760",
    currency: { code: "synthetic_usd" },
    currencyLabel: "USD",
    presentValueReason: null,
    kinds: [kindTotal("Delivery", 744, "744", "-29760")],
  },
};
const february = {
  slot: 1,
  label: "Floating · Side 2",
  window: { id: "2041-02-01", label: "Feb 2041" },
  total: null,
  rows: [],
  totals: null,
};
const column = (table, key) => table.keys.indexOf(key);
const cell = (table, row, key) => table.displayRows[row][column(table, key)];

test("every Side and every delivery window is in one table, a window as a month row over the rows read so far", () => {
  const table = sideScheduleTable([gas, january, february], {
    instant,
    sides: true,
  });
  assert.deepEqual(table.rowKeys, [
    "0|1:0",
    "0|1:1",
    "1|2041-01-01",
    "1|2041-01-01|4:0",
    "1|2041-02-01",
  ]);
  assert.deepEqual(table.parents, [null, null, null, "1|2041-01-01", null]);
  assert.deepEqual(
    table.rows.map((r) => r[column(table, "side")]),
    [
      "Gas · Side 1",
      "Gas · Side 1",
      "Floating · Side 2",
      "Floating · Side 2",
      "Floating · Side 2",
    ],
  );
  assert.equal(cell(table, 2, "from"), "Jan 2041");
  assert.equal(
    cell(table, 2, "kind"),
    "Delivery · 744 rows",
    "a month row names its rows and how many there are",
  );
  assert.deepEqual(
    [
      cell(table, 2, "quantity"),
      cell(table, 2, "unit"),
      cell(table, 2, "amount"),
      cell(table, 2, "pv"),
      cell(table, 2, "currency"),
    ],
    ["744", "MMBtu", "-29,760", "-29,760", "USD"],
    "a month row shows the backend totals of all its rows, not of those read",
  );
  assert.equal(
    cell(table, 4, "kind"),
    "Reading…",
    "a window whose totals are not read yet says so and shows no figure",
  );
  assert.equal(cell(table, 4, "pv"), "");
  assert.equal(
    cell(table, 3, "from"),
    "[2041-01-01T00:00:00Z]",
    "an interval row shows its exact native start in the page zone",
  );
});

test("numeric columns sort and filter on the exact backend values while showing grouped numbers", () => {
  const table = sideScheduleTable([gas], { instant, sides: true });
  const pv = column(table, "pv");
  assert.ok(
    table.numeric.includes(pv) &&
      table.numeric.includes(column(table, "quantity")),
  );
  assert.deepEqual(
    [table.rows[1][pv], table.displayRows[1][pv]],
    ["-151", "-151"],
  );
  assert.equal(cell(table, 0, "basis"), "contract quantity");
});

test("a Side read as one run is totalled below the rows, by its backend totals", () => {
  const table = sideScheduleTable([gas, january], { instant, sides: true });
  assert.equal(
    table.totals.length,
    1,
    "only a Side read as one run has a whole-Side total; a windowed Side is totalled by its month rows",
  );
  const line = table.totals[0];
  assert.deepEqual(
    [
      line[column(table, "side")],
      line[column(table, "kind")],
      line[column(table, "quantity")],
      line[column(table, "amount")],
      line[column(table, "pv")],
    ],
    ["Gas · Side 1 · total", "Delivery · 2 rows", "50", "151", "151"],
  );
  const untotalled = sideScheduleTable(
    [
      {
        ...gas,
        totals: {
          ...gas.totals,
          presentValue: null,
          presentValueReason: "missing_values",
          kinds: [
            {
              ...gas.totals.kinds[0],
              quantity: null,
              quantityReason: "mixed_units",
            },
          ],
        },
      },
    ],
    { instant, sides: true },
  );
  assert.deepEqual(
    [
      untotalled.totals[0][column(table, "quantity")],
      untotalled.totals[0][column(table, "pv")],
    ],
    ["Not totalled: mixed units", "Not totalled: missing values"],
    "a total the backend leaves out says why, and is never shown as zero",
  );
});

test("a month row that has no total keeps its numeric cell empty for sorting, and says why", () => {
  const empty = {
    ...january,
    totals: {
      ...january.totals,
      presentValue: null,
      presentValueReason: "missing_values",
      kinds: [
        {
          ...january.totals.kinds[0],
          quantity: null,
          quantityReason: "mixed_units",
        },
      ],
    },
  };
  const table = sideScheduleTable([empty], { instant, sides: true });
  assert.deepEqual(
    [
      table.rows[0][column(table, "pv")],
      table.rows[0][column(table, "quantity")],
    ],
    ["", ""],
    "a numeric column holds only exact backend values",
  );
  assert.deepEqual(
    [cell(table, 0, "pv"), cell(table, 0, "quantity")],
    ["Not totalled: missing values", "Not totalled: mixed units"],
  );
});

test("a single selected Side names its total in a column it shows", () => {
  const table = sideScheduleTable([gas], { instant, sides: false });
  assert.equal(table.totals[0][column(table, "from")], "Total");
  assert.equal(table.visible[column(table, "side")], false);
});

test("columns no row fills are hidden, and the Side column is hidden for a single selected Side", () => {
  const table = sideScheduleTable([gas], { instant, sides: false });
  assert.equal(table.visible[column(table, "side")], false);
  assert.equal(
    table.visible[column(table, "paid")],
    false,
    "no row states a paid amount",
  );
  assert.equal(table.visible[column(table, "pv")], true);
  const paid = sideScheduleTable(
    [{ ...gas, rows: [row("1:0", { paid: "10" })] }],
    { instant, sides: false },
  );
  assert.equal(paid.visible[column(paid, "paid")], true);
});

test("a row that names an unsupported payment timing is refused rather than shown as a contractual date", () => {
  assert.throws(
    () =>
      sideScheduleTable(
        [
          {
            ...gas,
            rows: [
              row("1:0", {
                paymentAt: "2041-02-10T08:30:00Z",
                paymentTiming: "inferred_time",
              }),
            ],
          },
        ],
        { instant, sides: true },
      ),
    /payment timing/,
  );
  const timed = sideScheduleTable(
    [
      {
        ...gas,
        rows: [
          row("1:0", {
            paymentAt: "2041-02-10T08:30:00Z",
            paymentTiming: "instant",
          }),
          row("1:1", {
            paymentAt: "2041-02-10T00:00:00Z",
            paymentTiming: "utc_payment_day",
          }),
        ],
      },
    ],
    { instant, sides: true },
  );
  assert.deepEqual(
    [cell(timed, 0, "payment"), cell(timed, 1, "payment")],
    ["[2041-02-10T08:30:00Z]", "Feb 10, 2041"],
  );
});
