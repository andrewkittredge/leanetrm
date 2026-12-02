import test from "node:test";
import assert from "node:assert/strict";
import {
  commissionCell,
  commissionFacts,
  commissionRows,
  commissionStripItems,
  determinable,
} from "../dist/execution-commissions.js";
import { brokerRows } from "../dist/execution-brokers.js";

const fee = (status, reason) => ({
  kind: "clearing_commission",
  status,
  reason,
});

test("Determine commissions is offered for a fee not yet determined or one no row covered", () => {
  assert.equal(determinable([fee("unassessed", "no_schedule_row")]), true);
  assert.equal(determinable([fee("undetermined", null)]), true);
  for (const reason of [
    "position_effect_missing",
    "notional_unavailable",
    "no_broker_recorded",
    "event_booked_future",
  ])
    assert.equal(determinable([fee("unassessed", reason)]), false, reason);
  assert.equal(determinable([fee("determined", null)]), false);
  assert.equal(determinable(undefined), false);
});

test("a per-notional fee without a positive notional in its row's currency says why it is unassessed", () => {
  assert.deepEqual(
    commissionRows([fee("unassessed", "notional_unavailable")]),
    [
      [
        "Clearing commission",
        "Unassessed · its per-notional row needs a positive notional in the row's currency",
      ],
    ],
  );
});

test("retained broker detail names are readable while their exact references stay unchanged", () => {
  const state = {
    clearingBroker: {
      id: "clearing",
      revision: 1,
      code: "clearing_code",
      name: "Clearing_broker",
    },
    executingBroker: {
      id: "executing",
      revision: 2,
      code: "executing_code",
      name: "Executing_broker",
    },
    positionEffect: "open",
  };
  const retained = structuredClone(state);
  assert.deepEqual(brokerRows(state), [
    ["Clearing broker", "Clearing Broker"],
    ["Executing broker", "Executing Broker"],
    ["Position effect", "Open"],
  ]);
  assert.deepEqual(state, retained);
});

// D496: a trade's commission line and the Blotter's totals, worded from the backend's exact amounts. A plain formatter keeps
// these checks about the words, not the display precision.
const usd = { revision: { catalogId: "c", revisionId: "r" }, code: "usd" },
  eur = { ...usd, code: "eur" };
const money = (value) => value;
const amounts = (...lines) =>
  lines.map(([currencyReference, currency, unpaid, paid]) => ({
    currencyReference,
    currency,
    unpaid,
    paid,
  }));
const kind = (k, status, reason = null) => ({ kind: k, status, reason });

test("a trade's commission line states per currency what is unpaid and what is paid", () => {
  const line = {
    complete: true,
    kinds: [kind("clearing_commission", "determined")],
    amounts: amounts([eur, "EUR", "-7.5", "0"], [usd, "USD", "0.27", "-3.3"]),
  };
  assert.deepEqual(commissionFacts(line, money), [
    { label: "Commissions unpaid", text: "−7.5", unit: "EUR" },
    { label: "Commissions paid", text: "0", unit: "EUR" },
    { label: "Commissions unpaid", text: "0.27", unit: "USD" },
    { label: "Commissions paid", text: "−3.3", unit: "USD" },
  ]);
  assert.equal(
    commissionCell(line, money),
    "−7.5 EUR unpaid · 0 paid; 0.27 USD unpaid · −3.3 paid",
  );
});

test("a commission not yet determined, or unassessed, is said with its reason and never reads as zero", () => {
  const line = {
    complete: false,
    kinds: [
      kind("clearing_commission", "unassessed", "no_schedule_row"),
      kind("execution_commission", "determined"),
    ],
    amounts: amounts([usd, "USD", "-2.2", "0"]),
  };
  assert.deepEqual(commissionFacts(line, money), [
    { label: "Commissions unpaid", text: "−2.2", unit: "USD" },
    { label: "Commissions paid", text: "0", unit: "USD" },
    {
      label: "Clearing commission",
      text: "Unassessed · no commission row covers its trade date",
      unit: null,
    },
  ]);
  assert.equal(
    commissionCell(line, money),
    "−2.2 USD unpaid · 0 paid · incomplete",
  );
  const none = {
    complete: false,
    kinds: [kind("clearing_commission", "undetermined")],
    amounts: [],
  };
  assert.deepEqual(commissionFacts(none, money), [
    { label: "Clearing commission", text: "Not yet determined", unit: null },
  ]);
  assert.equal(commissionCell(none, money), "Incomplete");
});

test("the summary strip states the Blotter's commission totals per currency, apart from P&L, and how many trades have one not determined", () => {
  const totals = {
    currencies: [
      {
        currencyReference: usd,
        currency: "USD",
        unpaid: "-4.54",
        paid: "0",
        trades: 2,
      },
    ],
    incompleteTrades: 0,
  };
  assert.deepEqual(commissionStripItems(totals, money), [
    {
      label: "Commissions unpaid",
      value: "−4.54",
      exact: "-4.54",
      currency: "USD",
      sign: "neg",
      state: "complete",
    },
    {
      label: "Commissions paid",
      value: "0",
      exact: "0",
      currency: "USD",
      sign: "zero",
      state: "complete",
    },
  ]);
  const partial = commissionStripItems(
    { ...totals, incompleteTrades: 1 },
    money,
  );
  assert.deepEqual(
    partial.map((i) => i.reason),
    [
      "1 trade has a commission not determined",
      "1 trade has a commission not determined",
    ],
  );
  assert.deepEqual(
    commissionStripItems({ currencies: [], incompleteTrades: 3 }, money),
    [
      {
        label: "Commissions",
        value: "Not determined",
        state: "complete",
        reason: "3 trades have a commission not determined",
      },
    ],
  );
  assert.deepEqual(
    commissionStripItems({ currencies: [], incompleteTrades: 0 }, money),
    [],
  );
});
