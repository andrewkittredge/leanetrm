import test from "node:test";
import assert from "node:assert/strict";
import { readOptionView } from "../dist/futures-option-view.js";

// An option's Details name what it is: its product, its underlying future and the futures trades it booked, never their keys or codes.
const h = {
  tradeId: "5d4c1a2e-0000-4000-8000-000000000001",
  component: "option",
  tradeReference: "TR-000096",
  instrumentReference: "IN-000096",
  book: "Synthetic book",
  revision: "1",
  executedAt: "2026-10-16T18:00:00Z",
  booking: { tradeDate: "2026-10-16" },
  currency: "USD",
  exchange: { code: "synthetic_exchange", name: "Synthetic exchange" },
  product: "synthetic_on",
  productName: "Synthetic gas options",
  series: "synthetic_on_202701_c4.00",
  right: "call",
  strike: "4",
  expiryAt: "2026-12-28T19:30:00Z",
  underlyingSeries: "r_synthetic0opaque0series0code",
  underlyingName: "Synthetic gas futures · SG",
  deliveryFrom: "2027-01-01",
  deliveryTo: "2027-02-01",
  lifecycleState: "open",
  linkedFuturesTradeIds: ["5d4c1a2e-0000-4000-8000-000000000002"],
  linkedFuturesTrades: ["TR-000097"],
  actions: null,
};
const holding = {
  tradeId: h.tradeId,
  lots: "5",
  openLots: "4",
  events: [
    {
      kind: "exercise",
      businessAt: "2026-11-02T20:00:00Z",
      lots: "1",
      remainingLots: "4",
      futuresTradeId: "5d4c1a2e-0000-4000-8000-000000000002",
      futuresTradeReference: "TR-000097",
    },
  ],
  commissions: [
    {
      kind: "clearing_commission",
      status: "determined",
      reason: null,
      exactAmount: "-2.5",
      amount: "-2.5",
      currency: "usd",
      currencyDisplay: "USD",
      paymentDate: "2026-10-16",
      row: {
        id: "5d4c1a2e-0000-4000-8000-000000000004",
        revision: 1,
        basis: "per_lot_per_side_v1",
        rate: "0.5",
      },
      cash: "5d4c1a2e-0000-4000-8000-000000000005",
      recordedAt: "2026-10-16T18:00:00Z",
    },
    {
      kind: "execution_commission",
      status: "unassessed",
      reason: "no_schedule_row",
      exactAmount: null,
      amount: null,
      currency: null,
      currencyDisplay: null,
      paymentDate: null,
      row: null,
      cash: null,
      recordedAt: null,
    },
  ],
};
test("option details name the product, the underlying future and linked futures trades, and show no keys or codes", async () => {
  const read = await readOptionView(
    async () => holding,
    { snapshotId: "synthetic-close" },
    h,
    {
      writes: async () => ({ enabled: false, reason: "Read only." }),
      actor: () => "trader",
      recorded: () => {},
    },
  );
  const view = read.view("UTC"),
    rows = [...view.terms, ...view.history].flatMap((t) => t.rows),
    value = (label) => rows.find(([name]) => name === label)?.[1];
  assert.equal(value("Product"), "Synthetic gas options");
  assert.equal(
    value("Underlying future"),
    "Jan 2027 · Synthetic gas futures · SG",
  );
  assert.equal(value("Linked futures trades"), "TR-000097");
  assert.equal(value("Linked future"), "TR-000097");
  assert.equal(value("Series"), undefined);
  const shown = rows.map(([, v]) => String(v)).join(" ");
  for (const hidden of [
    h.tradeId,
    h.linkedFuturesTradeIds[0],
    h.underlyingSeries,
    h.series,
    h.product,
  ])
    assert.ok(!shown.includes(hidden), hidden);
});

test("option details list the trade's commissions as the futures editor does: an amount with its due date, or why it is unassessed", async () => {
  const read = await readOptionView(
    async () => holding,
    { snapshotId: "synthetic-close" },
    h,
    {
      writes: async () => ({ enabled: false, reason: "Read only." }),
      actor: () => "trader",
      recorded: () => {},
    },
  );
  const section = read.view("UTC").terms.find((t) => t.title === "Commissions");
  assert.deepEqual(section.rows, [
    ["Clearing commission", "−2.5 USD · due 2026-10-16"],
    [
      "Execution commission",
      "Unassessed · no commission row covers its trade date",
    ],
  ]);
});

test("the held option opens its exact product definition", async () => {
  const definitionRevisionId = "5d4c1a2e-0000-4000-8000-000000000003",
    opened = [];
  const read = await readOptionView(
    async () => holding,
    { snapshotId: "synthetic-close" },
    { ...h, definitionRevisionId },
    {
      writes: () => ({ enabled: false, reason: "Read only." }),
      actor: () => "trader",
      recorded() {},
      surface: (...args) => opened.push(args),
    },
  );
  read
    .view("UTC")
    .actions.find((action) => action.id === "option-trade-vol-surface")
    .run();
  assert.deepEqual(opened, [[h.product, definitionRevisionId]]);
});

for (const [mode, calibration, policy, method] of [
  [
    "solved",
    "Solved",
    "american_futures_option_crr_v1",
    "Cox–Ross–Rubinstein tree · Version 1",
  ],
  [
    "option_settlement_at_intrinsic_v1",
    "Settlement at intrinsic value · Version 1",
    "american_futures_option_leisen_reimer_v1",
    "Leisen–Reimer tree · Version 1",
  ],
  [
    "option_settlement_at_discounted_intrinsic_v1",
    "Settlement at discounted intrinsic value · Version 1",
    "european_futures_option_black76_v1",
    "Black 76 · Version 1",
  ],
])
  test(
    "option details show readable calibration and pricing method: " + mode,
    async () => {
      const source = {
        ...h,
        book: "Northern_book",
        productName: "Northern_gas_options",
        calibrationMode: mode,
        numericalPolicy: policy,
        lifecycleState: "partially_exercised",
      };
      const before = structuredClone(source);
      const read = await readOptionView(
        async () => holding,
        { snapshotId: "synthetic-close" },
        source,
        { actor: () => "trader", recorded() {}, surface: null },
      );
      const rows = read.view("UTC").terms.flatMap((t) => t.rows),
        value = (label) => rows.find(([name]) => name === label)?.[1];
      assert.equal(value("Book"), "Northern Book");
      assert.equal(value("Product"), "Northern Gas Options");
      assert.equal(value("Calibration mode"), calibration);
      assert.equal(value("Pricing method"), method);
      assert.equal(value("Lifecycle"), "Partially Exercised");
      assert.equal(value("Call / put"), "Call");
      assert.deepEqual(
        source,
        before,
        "display changes keep the exact source policies and identities",
      );
    },
  );
