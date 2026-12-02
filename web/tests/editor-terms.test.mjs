import { withSideSchedules } from "../dist/position-schedules.js";
import test from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import {
  tradeTerms,
  tradeHistory,
  tradeDetailView,
  tradeAmendState,
  readTradeView,
  holdsBinding,
  tradeAtPosition,
} from "../dist/trade-editor.js";
import { futuresDraftMarkets } from "../dist/futures-booking.js";
import {
  swapTerms,
  swapHistory,
  swapDetailView,
  swapAmendState,
  readSwapView,
  retainedIndex,
  sideTitle,
  holdsInstrument,
  swapAtPosition,
  valuationLine,
  valuationFacts,
  sideFacts,
  swapDraftMarkets,
} from "../dist/swap-editor.js";
import { setCurveNames } from "../dist/market-view.js";
const details = JSON.parse(
  readFileSync(
    new URL("./fixtures/trade-details.json", import.meta.url),
    "utf8",
  ),
);
setCurveNames([
  { code: "future", name: "Gas future" },
  { code: "daily_gas", name: "Daily gas" },
  { code: "daily_power", name: "Daily power" },
]);
const clone = (value) => structuredClone(value);
// The backend's display text is the caller's: each kind is tagged so a test sees which one a row asked for.
const formats = {
  money: (v) => `$:${v}`,
  quantity: (v) => `q:${v}`,
  price: (v) => `p:${v}`,
  mark: (v) => `m:${v}`,
  markMinusPrice: (v) => `d:${v}`,
};
const rowsOf = (sections, title) =>
  Object.fromEntries(sections.find((s) => s.title === title).rows);
// The price unit of the position a future's terms are read for: its currency per its quantity unit, as the desk row states it.
const unit = "USD/MMBtu (IT)";

test("a future's terms are its booking facts, its position and the contract terms of the editor, each exact, and its price in its unit", () => {
  const sections = tradeTerms(details.future, "UTC", formats, unit);
  assert.deepEqual(
    sections.map((s) => s.title),
    ["Trade", "Position", "Contract"],
  );
  assert.deepEqual(rowsOf(sections, "Trade"), {
    Trade: "TR-000001 · IN-000001",
    Revision: "1 · Booked",
    Book: "Synthetic portfolio · Book A",
    Trader: "Synthetic trader",
    Effective: "Dec 15, 2020, 4:00 PM",
    "Trade date · when booked": "2026-10-24",
    "Legal entity": "Synthetic entity 1",
    Counterparty: "Synthetic party 1",
    "Executed · when booked": "Oct 24, 2026, 5:53 AM",
    Memo: "None",
    "Clearing broker": "Not recorded",
    "Executing broker": "Not recorded",
    "Position effect": "Not recorded",
  });
  assert.deepEqual(rowsOf(sections, "Position"), {
    Lots: "2",
    "Execution price": "p:2.95 USD/MMBtu (IT)",
  });
  const contract = rowsOf(sections, "Contract");
  assert.equal(contract.Product, "Synthetic fixed-lot gas future");
  assert.equal(contract["Contract size"], "40 MMBtu (IT) per lot");
  assert.equal(contract["Generated price"], "m:3");
});

test("a future's terms name its recorded clearing and executing brokers and its stated position effect", () => {
  const detail = clone(details.future);
  detail.state.brokers = {
    clearingBroker: {
      id: "d5000000-0000-0000-0000-000000000002",
      revision: 1,
      code: "party_2",
      name: "Synthetic party 2",
    },
    executingBroker: null,
    positionEffect: "close",
  };
  const rows = rowsOf(tradeTerms(detail, "UTC", formats, unit), "Trade");
  assert.deepEqual(
    [
      rows["Clearing broker"],
      rows["Executing broker"],
      rows["Position effect"],
    ],
    ["Synthetic party 2", "None", "Close"],
  );
});
test("a future's terms state each commission the backend determined, or why it is unassessed", () => {
  const detail = clone(details.future);
  detail.state.commissions = [
    {
      kind: "clearing_commission",
      status: "determined",
      reason: null,
      exactAmount: "-1.245",
      amount: "-1.24",
      currency: "usd",
      currencyDisplay: "USD",
      paymentDate: "2026-12-15",
      row: {
        id: "r1",
        revision: 1,
        basis: "per_lot_per_side_v1",
        rate: "0.415",
      },
      cash: "c1",
      recordedAt: null,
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
  ];
  assert.deepEqual(
    rowsOf(tradeTerms(detail, "UTC", formats, unit), "Commissions"),
    {
      "Clearing commission": "−1.24 USD · due 2026-12-15",
      "Execution commission":
        "Unassessed · no commission row covers its trade date",
    },
  );
  detail.state.commissions[1] = {
    ...detail.state.commissions[1],
    status: "undetermined",
    reason: null,
  };
  assert.equal(
    rowsOf(tradeTerms(detail, "UTC", formats, unit), "Commissions")[
      "Execution commission"
    ],
    "Not yet determined",
  );
  detail.state.commissions = [
    {
      ...detail.state.commissions[0],
      amount: "0",
      exactAmount: "0",
      cash: null,
    },
  ];
  assert.equal(
    rowsOf(tradeTerms(detail, "UTC", formats, unit), "Commissions")[
      "Clearing commission"
    ],
    "0 USD · due 2026-12-15 · no cash",
  );
});
test("a future's executed time follows the user's zone, and a contract the catalog no longer offers is said to be unavailable", () => {
  assert.equal(
    rowsOf(
      tradeTerms(details.future, "America/Chicago", formats, unit),
      "Trade",
    )["Executed · when booked"],
    "Oct 24, 2026, 12:53 AM",
  );
  const retained = {
    ...details.future,
    catalog: { ...details.future.catalog, contracts: [] },
  };
  assert.deepEqual(
    rowsOf(tradeTerms(retained, "UTC", formats, unit), "Contract"),
    {
      "Contract terms":
        "Retained contract terms are unavailable in this selectable catalog.",
    },
  );
});

test("a future's revisions are listed one by one with their instrument and facts, each as Terms states it, and what a revision lacks is said so", () => {
  const amended = clone(details.future);
  amended.history.push({
    ...clone(details.future.history[0]),
    revision: 2,
    kind: "amended",
    instrumentReference: "IN-000002",
    lots: "-3",
    executionPrice: "2.975",
    memo: "Synthetic note",
    reason: "Synthetic correction",
    traderCode: null,
    booking: {
      ...details.future.history[0].booking,
      legalEntity: null,
      tradeDate: null,
    },
  });
  const history = tradeHistory(amended, "UTC", formats);
  assert.deepEqual(
    history.map((entry) => entry.title),
    ["Revision 1 · Booked", "Revision 2 · Amended"],
  );
  assert.deepEqual(Object.fromEntries(history[0].rows), {
    Effective: "Dec 15, 2020, 4:00 PM",
    Recorded: "Oct 24, 2026, 5:53 AM",
    Book: "Book A",
    Instrument: "IN-000001",
    Lots: "2",
    "Execution price": "p:2.95 USD/MMBtu (IT)",
    "Trader ID": "trader",
    Memo: "None",
    "Trade date · when booked": "2026-10-24",
    "Legal entity": "Synthetic entity 1",
    Counterparty: "Synthetic party 1",
    Reason: "Initial booking",
  });
  assert.deepEqual(Object.fromEntries(history[1].rows), {
    Effective: "Dec 15, 2020, 4:00 PM",
    Recorded: "Oct 24, 2026, 5:53 AM",
    Book: "Book A",
    Instrument: "IN-000002",
    Lots: "−3",
    "Execution price": "p:2.975 USD/MMBtu (IT)",
    "Trader ID": "None",
    Memo: "Synthetic note",
    "Trade date · when booked": "Not recorded",
    "Legal entity": "None",
    Counterparty: "Synthetic party 1",
    Reason: "Synthetic correction",
  });
  assert.equal(
    Object.fromEntries(tradeTerms(amended, "UTC", formats, unit)[1].rows).Lots,
    "2",
    "Terms and History write a number alike",
  );
});

test("a future's revisions each state their price in the unit of their own contract, and say so when the catalog does not hold it", () => {
  const moved = clone(details.future);
  moved.catalog.contracts.push({
    ...moved.catalog.contracts[0],
    curve: "other_future",
    id: "50000000-0000-0000-0000-0000000000b2",
    unit: "MWh",
    quoteMultiplier: "100",
  });
  moved.history.push({
    ...clone(details.future.history[0]),
    revision: 2,
    kind: "amended",
    curve: "other_future",
    contractId: "50000000-0000-0000-0000-0000000000b2",
    executionPrice: "41.5",
  });
  const prices = (sections) =>
    sections.map(
      (section) => Object.fromEntries(section.rows)["Execution price"],
    );
  assert.deepEqual(
    prices(tradeHistory(moved, "UTC", formats)),
    ["p:2.95 USD/MMBtu (IT)", "p:41.5 USD/MWh × 100"],
    "an amendment can move a trade to another curve of the same currency: neither revision borrows the other's unit, or the position's",
  );
  moved.catalog.contracts.pop();
  assert.deepEqual(
    prices(tradeHistory(moved, "UTC", formats)),
    [
      "p:2.95 USD/MMBtu (IT)",
      "p:41.5 · unit unavailable: the contract of this revision is not in the catalog",
    ],
    "a contract the catalog does not hold leaves the unit unstated, never assumed",
  );
});

test("a revision of the position's own contract is written in the position's unit, though the catalog no longer holds the contract", () => {
  const expired = clone(details.future);
  expired.catalog.contracts = [];
  expired.history.push({
    ...clone(details.future.history[0]),
    revision: 2,
    kind: "amended",
    executionPrice: "2.975",
  });
  const prices = (sections) =>
    sections.map(
      (section) => Object.fromEntries(section.rows)["Execution price"],
    );
  assert.deepEqual(
    prices(tradeHistory(expired, "UTC", formats, unit)),
    ["p:2.95 USD/MMBtu (IT)", "p:2.975 USD/MMBtu (IT)"],
    "a contract not yet eligible, or expired, is not in the editor's catalog, and Terms states its unit all the same",
  );
  expired.history.push({
    ...clone(details.future.history[0]),
    revision: 3,
    kind: "amended",
    curve: "other_future",
    contractId: "50000000-0000-0000-0000-0000000000b2",
    executionPrice: "41.5",
  });
  assert.deepEqual(
    prices(tradeHistory(expired, "UTC", formats, unit)).at(-1),
    "p:41.5 · unit unavailable: the contract of this revision is not in the catalog",
    "another contract the catalog does not hold is still said to have no unit, and is not given the position's",
  );
  assert.deepEqual(
    prices(tradeHistory(expired, "UTC", formats)).slice(0, 2),
    [
      "p:2.95 · unit unavailable: the contract of this revision is not in the catalog",
      "p:2.975 · unit unavailable: the contract of this revision is not in the catalog",
    ],
    "with no position's unit, the catalog is all there is",
  );
});

test("the same contract identifiers in another definition cannot supply retained terms or history units", () => {
  const versioned = clone(details.future),
    original = versioned.catalog.contracts[0];
  versioned.catalog.contracts = [
    {
      ...original,
      definitionRevisionId: "another-definition",
      unit: "MWh",
      name: "Another contract version",
    },
  ];
  assert.deepEqual(
    rowsOf(tradeTerms(versioned, "UTC", formats, unit), "Contract"),
    {
      "Contract terms":
        "Retained contract terms are unavailable in this selectable catalog.",
    },
  );
  versioned.history.push({
    ...clone(versioned.history[0]),
    definitionRevisionId: "another-definition",
    revision: 2,
  });
  const prices = tradeHistory(versioned, "UTC", formats).map(
    (section) => Object.fromEntries(section.rows)["Execution price"],
  );
  assert.equal(
    prices[0],
    "p:2.95 · unit unavailable: the contract of this revision is not in the catalog",
  );
  assert.equal(prices[1], "p:2.95 USD/MWh");
});

test("a revision of a book the catalog no longer holds says so, and an hour the clock repeats is told apart", () => {
  const gone = clone(details.future);
  gone.catalog.books = [];
  assert.equal(
    Object.fromEntries(tradeHistory(gone, "UTC", formats)[0].rows).Book,
    "Unavailable book",
  );
  // Clocks in Chicago show 1:30 a.m. twice on 1 November 2026: once in daylight time, once an hour later in standard time.
  const repeated = clone(details.future);
  repeated.history[0].recordedAt = "2026-11-01T06:30:00+00:00";
  repeated.history.push({
    ...clone(repeated.history[0]),
    revision: 2,
    kind: "amended",
    recordedAt: "2026-11-01T07:30:00+00:00",
  });
  const [first, second] = tradeHistory(
    repeated,
    "America/Chicago",
    formats,
  ).map((entry) => Object.fromEntries(entry.rows).Recorded);
  assert.notEqual(
    first,
    second,
    "the same clock time at two instants is not given one label",
  );
});

test("the view of a future joins its terms and revisions, and its amendment state is its own", () => {
  const view = tradeDetailView(details.future, "UTC", formats, unit);
  assert.deepEqual(Object.keys(view), ["terms", "history"]);
  assert.deepEqual(
    view.terms,
    tradeTerms(details.future, "UTC", formats, unit),
  );
  assert.deepEqual(
    view.history,
    tradeHistory(details.future, "UTC", formats, unit),
  );
  assert.deepEqual(tradeAmendState(details.future), {
    allowed: true,
    reason: null,
  });
  const locked = {
    ...details.future,
    canAmend: false,
    amendUnavailableReason: "Settlement has been processed.",
  };
  assert.deepEqual(tradeAmendState(locked), {
    allowed: false,
    reason: "Settlement has been processed.",
  });
  assert.deepEqual(
    tradeAmendState({ ...locked, amendUnavailableReason: null }),
    { allowed: false, reason: "Read-only trade revision" },
  );
});

// What the desk row of each position says of it: the keys the position panel reads a trade revision by.
const heldFuture = (changes) => ({
  tradeId: details.future.state.tradeId,
  bindingId: details.future.state.bindingId,
  contractId: details.future.state.contractId,
  revision: "1",
  currency: "USD",
  unit: "MMBtu (IT)",
  quoteMultiplier: "1",
  ...changes,
});
const heldSwap = (changes) => ({
  tradeId: details.swap.state.tradeId,
  bindingId: "b0000000-0000-0000-0000-0000000000b1",
  contractId: details.swap.state.instrumentId,
  revision: "1",
  currency: "USD",
  unit: "MMBtu (IT)",
  quoteMultiplier: "1",
  ...changes,
});

test("a future is read from its own trade revision and binding, and shows its price in the unit the desk row states", async () => {
  const seen = [],
    api = async (path, body) => {
      seen.push([path, body]);
      return details.future;
    };
  const read = await readTradeView(
    api,
    { market: "context" },
    heldFuture(),
    formats,
  );
  assert.deepEqual(seen, [
    [
      "futures/editor",
      {
        context: { market: "context" },
        tradeId: details.future.state.tradeId,
        revision: 1,
      },
    ],
  ]);
  assert.deepEqual(read.amend, { allowed: true, reason: null });
  assert.equal(
    rowsOf(read.view("UTC").terms, "Position")["Execution price"],
    "p:2.95 USD/MMBtu (IT)",
  );
  const scaled = await readTradeView(
    api,
    {},
    heldFuture({ quoteMultiplier: "100" }),
    formats,
  );
  assert.equal(
    rowsOf(scaled.view("UTC").terms, "Position")["Execution price"],
    "p:2.95 USD/MMBtu (IT) × 100",
    "a quote multiplier is part of the unit",
  );
});

test("the editor's read of a trade is never shown for another binding of it: the position names its binding, and the read must too", async () => {
  const api = async () => details.future;
  await assert.rejects(
    readTradeView(
      api,
      {},
      heldFuture({ bindingId: "b0000000-0000-0000-0000-0000000000b2" }),
      formats,
    ),
    {
      message:
        "The editor read holds another binding of the trade than the position.",
    },
  );
});

test("a swap's terms are its booking facts, its structure and one section for each side, titled as the editor titles them", () => {
  const sections = swapTerms(details.swap, "UTC", formats);
  assert.deepEqual(
    sections.map((s) => s.title),
    ["Trade", "Structure", "Fixed side · Pay", "Floating side · Receive"],
  );
  assert.deepEqual(rowsOf(sections, "Trade"), {
    Trade: "TR-000011 · IN-000004",
    Revision: "1 · Booked",
    Book: "Synthetic portfolio · Book B",
    Trader: "Synthetic trader",
    Effective: "Dec 15, 2020, 4:00 PM",
    "Trade date · when booked": "2026-10-24",
    "Legal entity": "Synthetic entity 1",
    Counterparty: "Synthetic party 1",
    "Executed · when booked": "Oct 24, 2026, 5:53 AM",
    Memo: "None",
  });
  assert.deepEqual(rowsOf(sections, "Structure"), {
    Type: "Fixed for floating",
    Commodity: "Synthetic gas",
    Quantity: "q:100 MMBtu (IT)",
    Discounting: "Explicitly undiscounted",
  });
  assert.deepEqual(rowsOf(sections, "Fixed side · Pay"), {
    "Fixed price": "p:3 USD/MMBtu (IT)",
    Currency: "USD",
    Delivery: "Jan 2021",
    "Payment frequency": "Monthly",
    "Payment rule": "Day of the following month · day 18",
    "Short months": "Reject a missing day",
    Adjustment: "Unadjusted",
  });
  assert.deepEqual(rowsOf(sections, "Floating side · Receive"), {
    "Curve target index": "Price",
    "Price settlement": "Curve target index",
    "Projection curve": "Daily gas",
    "Reset frequency": "Daily",
    Averaging: "Arithmetic",
    Spread: "0 USD/MMBtu (IT)",
    "Projected prices": "Contractual projection curve",
    Currency: "USD",
    Delivery: "Jan 2021",
    "Payment frequency": "Monthly",
    "Payment rule": "Days after last delivery day · 46 days",
    "Day basis": "Calendar days",
    Adjustment: "Unadjusted",
  });
});

test("a swap with two floating sides shows each side with its own terms and direction", () => {
  const pair = clone(details.swap),
    terms = pair.state.terms;
  terms.swapType = "financial_floating_floating";
  terms.fixed = null;
  terms.fixedCoefficient = null;
  terms.firstCoefficient = "-1";
  terms.firstFloating = {
    ...clone(terms.floating),
    curve: "daily_power",
    spread: "0.1",
  };
  terms.floating = { ...terms.floating, spread: "0.2" };
  pair.catalog.indices.push({
    ...pair.catalog.indices[0],
    curve: "daily_power",
    unit: "MWh",
  });
  pair.valuation.sides = [
    { slot: 0, kind: "floating", coefficient: "-1", payments: [] },
    { slot: 1, kind: "floating", coefficient: "1", payments: [] },
  ];
  const sections = swapTerms(pair, "UTC", formats);
  assert.deepEqual(
    sections.map((s) => s.title),
    [
      "Trade",
      "Structure",
      "First floating side · Pay",
      "Second floating side · Receive",
    ],
  );
  assert.equal(rowsOf(sections, "Structure").Type, "Floating for floating");
  assert.equal(
    rowsOf(sections, "First floating side · Pay")["Projection curve"],
    "Daily power",
  );
  assert.equal(
    rowsOf(sections, "First floating side · Pay").Spread,
    "0.1 USD/MWh",
  );
  assert.equal(
    rowsOf(sections, "Second floating side · Receive")["Projection curve"],
    "Daily gas",
  );
  assert.equal(
    rowsOf(sections, "Second floating side · Receive").Spread,
    "0.2 USD/MMBtu (IT)",
  );
});

test("side titles name the side and its direction from the side's own coefficient, and show a coefficient they do not know as it is", () => {
  assert.equal(
    sideTitle({ slot: 0, kind: "fixed", coefficient: "-1" }, false),
    "Fixed side · Pay",
  );
  assert.equal(
    sideTitle({ slot: 1, kind: "floating", coefficient: "1" }, false),
    "Floating side · Receive",
  );
  assert.equal(
    sideTitle({ slot: 0, kind: "floating", coefficient: "1" }, true),
    "First floating side · Receive",
  );
  assert.equal(
    sideTitle({ slot: 1, kind: "floating", coefficient: "-1" }, true),
    "Second floating side · Pay",
  );
  assert.equal(
    sideTitle({ slot: 0, kind: "fixed", coefficient: "2" }, false),
    "Fixed side · coefficient 2",
  );
});

test("a swap whose retained index the catalog no longer holds says so instead of guessing a unit", () => {
  const gone = clone(details.swap);
  gone.catalog.indices = [];
  assert.throws(() => swapTerms(gone, "UTC", formats), {
    message: "The retained exact index definition is unavailable.",
  });
});

test("payment rows follow the schedule's own rule: a following-month rule names its day and short-month choice, a lag its days and basis", () => {
  const adjusted = clone(details.swap);
  Object.assign(adjusted.state.terms.fixed.paymentSchedule, {
    adjustment: "following",
    calendar: "holiday_calendar",
  });
  assert.deepEqual(
    Object.entries(
      rowsOf(swapTerms(adjusted, "UTC", formats), "Fixed side · Pay"),
    ).filter(([label]) => ["Adjustment", "Calendar"].includes(label)),
    [
      ["Adjustment", "Following"],
      ["Calendar", "Holiday Calendar"],
    ],
  );
});

test("a swap's revisions are listed one by one with their instrument and facts, its quantity as Terms states it, in the unit of that revision's own terms", () => {
  const amended = clone(details.swap),
    terms = details.swap.state.terms,
    swapUnit = retainedIndex(details.swap.catalog, terms, terms.floating).unit;
  amended.history.push({
    ...clone(details.swap.history[0]),
    revision: 2,
    kind: "amended",
    instrumentReference: "IN-000002",
    quantity: "-200",
    memo: "Synthetic note",
    reason: "Synthetic correction",
  });
  const history = swapHistory(amended, "UTC", formats);
  assert.deepEqual(
    history.map((entry) => entry.title),
    ["Revision 1 · Booked", "Revision 2 · Amended"],
  );
  const first = Object.fromEntries(history[0].rows);
  assert.deepEqual(first, {
    Effective: first.Effective,
    Recorded: first.Recorded,
    Instrument: details.swap.history[0].instrumentReference,
    Quantity: `q:100 ${swapUnit}`,
    "Trader ID": "trader",
    Memo: "None",
    "Trade date · when booked": "2026-10-24",
    "Legal entity": "Synthetic entity 1",
    Counterparty: "Synthetic party 1",
    Reason: "Initial booking",
  });
  assert.equal(
    first.Quantity,
    rowsOf(swapTerms(details.swap, "UTC", formats), "Structure").Quantity,
    "Terms and History write a quantity alike",
  );
  const plain = swapHistory(amended, "UTC", { ...formats, quantity: (v) => v });
  assert.deepEqual(
    plain[1].rows.filter(([label]) =>
      ["Instrument", "Quantity", "Memo", "Reason"].includes(label),
    ),
    [
      ["Instrument", "IN-000002"],
      ["Quantity", `−200 ${swapUnit}`],
      ["Memo", "Synthetic note"],
      ["Reason", "Synthetic correction"],
    ],
  );
});

test("the view of a swap joins its terms and revisions, and its amendment state is its own", () => {
  const view = swapDetailView(details.swap, "UTC", formats);
  assert.deepEqual(Object.keys(view), ["terms", "history"]);
  assert.deepEqual(view.terms, swapTerms(details.swap, "UTC", formats));
  assert.deepEqual(view.history, swapHistory(details.swap, "UTC", formats));
  assert.deepEqual(swapAmendState(details.swap), {
    allowed: true,
    reason: null,
  });
  assert.deepEqual(
    swapAmendState({
      ...details.swap,
      canAmend: false,
      amendUnavailableReason:
        "Only the latest eligible trade revision can be amended.",
    }),
    {
      allowed: false,
      reason: "Only the latest eligible trade revision can be amended.",
    },
  );
  assert.deepEqual(
    swapAmendState({
      ...details.swap,
      canAmend: false,
      amendUnavailableReason: null,
    }),
    { allowed: false, reason: "Read-only revision" },
  );
});

// What the app's api answers a swap's read with: the editor's read, the deal's display formats, and the amounts' display text.
const swapApi = (seen) => async (path, body) => {
  seen.push([path, body]);
  if (path === "trade-formats/read")
    return {
      roles: ["trade", "fixed", "floating"].map((role) => ({
        role,
        revision: 1,
        format: { money: 3, price: 4, quantity: 3, factor: 6 },
      })),
    };
  if (path === "amounts/display") return body.map((request) => request.value);
  return details.swap;
};
test("a swap is read from its own trade revision, and the read must hold the instrument the position is in", async () => {
  const seen = [],
    api = swapApi(seen);
  const read = await readSwapView(
    api,
    { market: "context" },
    heldSwap(),
    formats,
    { busy: () => false, act: async (work) => work(), settle: () => {} },
  );
  assert.deepEqual(seen[0], [
    "swaps/editor",
    {
      context: {
        market: "context",
        convention: "independent_side_financial_swap_v2",
      },
      tradeId: details.swap.state.tradeId,
      revision: 1,
    },
  ]);
  assert.deepEqual(read.amend, { allowed: true, reason: null });
  assert.deepEqual(
    read.view("UTC").terms.map((s) => s.title),
    ["Trade", "Structure", "Fixed side · Pay", "Floating side · Receive"],
  );
  await assert.rejects(
    readSwapView(
      api,
      {},
      heldSwap({ contractId: "c0000000-0000-0000-0000-0000000000c2" }),
      formats,
      { busy: () => false, act: async (work) => work(), settle: () => {} },
    ),
    {
      message:
        "The editor read holds another instrument of the trade than the position.",
    },
  );
});

test("a swap's read view also draws its valuation and schedules, from the deal's own display formats, which are read with it", async () => {
  const seen = [],
    read = await readSwapView(
      swapApi(seen),
      { market: "context" },
      heldSwap(),
      formats,
      { busy: () => false, act: async (work) => work(), settle: () => {} },
    );
  assert.deepEqual(
    seen.find(([path]) => path === "trade-formats/read"),
    [
      "trade-formats/read",
      {
        tradeId: details.swap.state.tradeId,
        context: {
          market: "context",
          convention: "independent_side_financial_swap_v2",
        },
      },
    ],
  );
  assert.equal(
    typeof withSideSchedules(
      read,
      async () => {},
      {},
      { ...heldSwap(), bindingId: "binding", instrumentType: "financial_swap" },
      () => {},
    ).view("UTC").schedules,
    "function",
    "the view has schedules to draw into the panel's Terms",
  );
  assert.equal(
    typeof tradeDetailView(details.future, "UTC", formats, unit).schedules,
    "undefined",
    "a future has none",
  );
});

test("the retained index of a side is the catalog's index of the swap's own definition revision, curve and index, and its absence is said", () => {
  const terms = details.swap.state.terms,
    catalog = details.swap.catalog;
  const found = retainedIndex(catalog, terms, terms.floating);
  assert.deepEqual(
    [found.curve, found.index, found.definitionRevisionId],
    [terms.floating.curve, terms.floating.index, terms.definitionRevisionId],
  );
  assert.throws(
    () => retainedIndex({ ...catalog, indices: [] }, terms, terms.floating),
    { message: "The retained exact index definition is unavailable." },
  );
  assert.throws(
    () =>
      retainedIndex(
        catalog,
        { ...terms, definitionRevisionId: "another" },
        terms.floating,
      ),
    { message: "The retained exact index definition is unavailable." },
  );
});

test("an editor read of a future holds the position's binding, or the editor refuses it, as the panel's own read does", () => {
  assert.doesNotThrow(() => holdsBinding(details.future, heldFuture()));
  assert.throws(
    () =>
      holdsBinding(
        details.future,
        heldFuture({ bindingId: "b0000000-0000-0000-0000-0000000000b2" }),
      ),
    {
      message:
        "The editor read holds another binding of the trade than the position.",
    },
  );
});

test("an editor read of a swap holds the position's instrument, or the editor refuses it, as the panel's own read does", () => {
  assert.doesNotThrow(() => holdsInstrument(details.swap, heldSwap()));
  assert.throws(
    () =>
      holdsInstrument(
        details.swap,
        heldSwap({ contractId: "c0000000-0000-0000-0000-0000000000c2" }),
      ),
    {
      message:
        "The editor read holds another instrument of the trade than the position.",
    },
  );
});

// The editor reads a revision for the position it was opened from. The position's own revision must be of the position's binding; an
// earlier revision may be of another, which a trade's amendment can make, and is read as it is, but never amended from this position.
test("a future's own revision must hold the position's binding, and an earlier one of another binding is read as it is, never amended", () => {
  const own = heldFuture(),
    another = heldFuture({
      bindingId: "b0000000-0000-0000-0000-0000000000b2",
      revision: "2",
    });
  assert.equal(tradeAtPosition(details.future, own, null).canAmend, true);
  assert.equal(
    tradeAtPosition(details.future, own, 1).canAmend,
    true,
    "the position's own revision, named",
  );
  assert.throws(() => tradeAtPosition(details.future, another, 2), {
    message:
      "The editor read holds another binding of the trade than the position.",
  });
  assert.throws(
    () => tradeAtPosition(details.future, another, null),
    {
      message:
        "The editor read holds another binding of the trade than the position.",
    },
    "its latest is its own revision",
  );
  const earlier = tradeAtPosition(details.future, another, 1);
  assert.equal(earlier.canAmend, false);
  assert.equal(
    earlier.amendUnavailableReason,
    "This revision belongs to another instrument of the trade than this position, so only the position's current revision can be amended.",
  );
  assert.equal(
    earlier.state.revision,
    details.future.state.revision,
    "what is read is shown as it is",
  );
  assert.equal(details.future.canAmend, true, "the read itself is not changed");
  const locked = {
    ...details.future,
    canAmend: false,
    amendUnavailableReason: "Settlement has been processed.",
  };
  assert.equal(
    tradeAtPosition(locked, own, 1).amendUnavailableReason,
    "Settlement has been processed.",
    "the backend's reason stands when the binding is the position's",
  );
});

test("a swap's own revision must hold the position's instrument, and an earlier one of another instrument is read as it is, never amended", () => {
  const own = heldSwap(),
    another = heldSwap({
      contractId: "c0000000-0000-0000-0000-0000000000c2",
      revision: "2",
    });
  assert.equal(swapAtPosition(details.swap, own, null).canAmend, true);
  assert.equal(swapAtPosition(details.swap, own, 1).canAmend, true);
  assert.throws(() => swapAtPosition(details.swap, another, 2), {
    message:
      "The editor read holds another instrument of the trade than the position.",
  });
  assert.throws(() => swapAtPosition(details.swap, another, null), {
    message:
      "The editor read holds another instrument of the trade than the position.",
  });
  const earlier = swapAtPosition(details.swap, another, 1);
  assert.equal(earlier.canAmend, false);
  assert.equal(
    earlier.amendUnavailableReason,
    "This revision belongs to another instrument of the trade than this position, so only the position's current revision can be amended.",
  );
  assert.equal(details.swap.canAmend, true);
});

// The words above a swap's schedules are the same wherever they are drawn, in the form of an amendment and in the read view of its terms.
test("a swap's valuation line states its PV and its notional, applied once to each side's delivery period, as the caller formats them in the currency and unit of the index they are priced from", () => {
  const text = (value, kind, role) => `${role ?? "trade"}.${kind}:${value}`,
    index = { currency: "USD", unit: "MWh" },
    value = details.swap.valuation;
  assert.equal(
    valuationLine(value, index, text),
    `Trade PV: trade.money:${value.presentValue} USD · notional: trade.quantity:${value.quantity} MWh total for each side’s delivery period.`,
  );
});

// The read view lists the same amounts as figures beside their labels and units, never adding them up.
test("a swap's valuation facts state its PV and per-side notional, and each side's facts its unit PV and contribution, as the caller formats them", () => {
  const text = (value, kind, role) => `${role ?? "trade"}.${kind}:${value}`,
    index = { currency: "USD", unit: "MWh" },
    value = details.swap.valuation,
    side = value.sides[0];
  assert.deepEqual(valuationFacts(value, index, text), [
    {
      label: "Trade PV",
      text: `trade.money:${value.presentValue}`,
      unit: "USD",
    },
    {
      label: "Notional · each side’s delivery period",
      text: `trade.quantity:${value.quantity}`,
      unit: "MWh",
    },
  ]);
  assert.deepEqual(sideFacts(side, index, text), [
    {
      label: "Side unit PV",
      text: `${side.kind}.money:${side.presentValue}`,
      unit: "USD/MWh",
    },
    {
      label: "Signed contribution",
      text: `${side.kind}.money:${side.contribution}`,
      unit: "USD/MWh",
    },
  ]);
});

// Price before booking marks the delivery of each market the draft is for on that market's curve.
test("a futures draft is for the market of the contract it was priced with, found by that contract's identity, whichever contract the form offers first", () => {
  const contracts = [
    {
      definitionRevisionId: "r1",
      id: "c1",
      curve: "future",
      deliveryFrom: "2021-01-01",
      deliveryTo: "2021-02-01",
    },
    {
      definitionRevisionId: "r1",
      id: "c2",
      curve: "future",
      deliveryFrom: "2021-02-01",
      deliveryTo: "2021-03-01",
    },
  ];
  assert.deepEqual(
    futuresDraftMarkets(contracts, {
      definitionRevisionId: "r1",
      curve: "future",
      contractId: "c2",
    }),
    [
      {
        definitionRevisionId: "r1",
        curve: "future",
        deliveryFrom: "2021-02-01",
        deliveryTo: "2021-03-01",
      },
    ],
  );
  assert.deepEqual(
    futuresDraftMarkets(contracts, {
      definitionRevisionId: "r1",
      curve: "future",
      contractId: "c1",
    }),
    [
      {
        definitionRevisionId: "r1",
        curve: "future",
        deliveryFrom: "2021-01-01",
        deliveryTo: "2021-02-01",
      },
    ],
  );
});

test("a contract is told apart by its curve as well as its id: two curves may number a contract alike", () => {
  const contracts = [
    {
      definitionRevisionId: "r1",
      id: "c1",
      curve: "a",
      deliveryFrom: "2021-01-01",
      deliveryTo: "2021-02-01",
    },
    {
      definitionRevisionId: "r1",
      id: "c1",
      curve: "b",
      deliveryFrom: "2021-02-01",
      deliveryTo: "2021-03-01",
    },
  ];
  assert.deepEqual(
    futuresDraftMarkets(contracts, {
      definitionRevisionId: "r1",
      curve: "b",
      contractId: "c1",
    }),
    [
      {
        definitionRevisionId: "r1",
        curve: "b",
        deliveryFrom: "2021-02-01",
        deliveryTo: "2021-03-01",
      },
    ],
  );
});

test("a draft whose contract the catalog does not hold has no market to mark, and says so rather than marking another contract's", () => {
  const contracts = [
    {
      definitionRevisionId: "r1",
      id: "c1",
      curve: "a",
      deliveryFrom: "2021-01-01",
      deliveryTo: "2021-02-01",
    },
  ];
  assert.throws(
    () =>
      futuresDraftMarkets(contracts, {
        definitionRevisionId: "r1",
        curve: "a",
        contractId: "c9",
      }),
    /not in the catalog/,
  );
  assert.throws(
    () =>
      futuresDraftMarkets([], {
        definitionRevisionId: "r1",
        curve: "a",
        contractId: "c1",
      }),
    /not in the catalog/,
  );
});

test("a swap draft is for the market of each floating side, with that side's delivery, in the revision it was entered against", () => {
  const floating = {
    curve: "daily_gas",
    deliveryFrom: "2021-01-01",
    deliveryTo: "2021-02-01",
  };
  assert.deepEqual(
    swapDraftMarkets({
      definitionRevisionId: "r1",
      floating,
      firstFloating: null,
      fixed: { deliveryFrom: "2021-01-01", deliveryTo: "2021-02-01" },
    }),
    [
      {
        curve: "daily_gas",
        deliveryFrom: "2021-01-01",
        deliveryTo: "2021-02-01",
        definitionRevisionId: "r1",
      },
    ],
    "the fixed side has no market of its own",
  );
  const first = {
    curve: "daily_power",
    deliveryFrom: "2021-01-01",
    deliveryTo: "2021-03-01",
  };
  assert.deepEqual(
    swapDraftMarkets({
      definitionRevisionId: "r1",
      floating,
      firstFloating: first,
      fixed: null,
    }).map((m) => [m.curve, m.deliveryTo]),
    [
      ["daily_power", "2021-03-01"],
      ["daily_gas", "2021-02-01"],
    ],
    "the first floating side comes first",
  );
});

test("two floating sides of one market and one delivery period are one market on the chart", () => {
  const side = {
    curve: "daily_gas",
    deliveryFrom: "2021-01-01",
    deliveryTo: "2021-02-01",
  };
  assert.equal(
    swapDraftMarkets({
      definitionRevisionId: "r1",
      floating: side,
      firstFloating: { ...side },
      fixed: null,
    }).length,
    1,
  );
  assert.equal(
    swapDraftMarkets({
      definitionRevisionId: "r1",
      floating: side,
      firstFloating: { ...side, deliveryTo: "2021-03-01" },
      fixed: null,
    }).length,
    2,
    "another period of the same market is marked too",
  );
});

// What the app's api answers the read of one swap with: its editor read, the deal's display formats and the amounts' display text.
const readOf = (detail) => async (path, body) =>
  path === "trade-formats/read"
    ? {
        roles: ["trade", "fixed", "floating"].map((role) => ({
          role,
          revision: 1,
          format: { money: 3, price: 4, quantity: 3, factor: 6 },
        })),
      }
    : path === "amounts/display"
      ? body.map((request) => request.value)
      : detail;
// A scheduled swap (D214) holds its quantities and prices by period: its terms state each side's quantity basis, unit and periods,
// and terms its periods share once, without one figure for the whole trade that the backend does not state.
test("a scheduled swap's terms are its booking facts, its structure by period, and each side with its basis, unit and every period", () => {
  const sections = swapTerms(details.scheduledSwap, "UTC", formats);
  assert.deepEqual(
    sections.map((s) => s.title),
    ["Trade", "Structure", "First side · Pay", "Second side · Receive"],
  );
  assert.equal(rowsOf(sections, "Trade").Trade, "TR-000021 · IN-000021");
  assert.deepEqual(rowsOf(sections, "Structure"), {
    Type: "Scheduled fixed for floating",
    Commodity: "Synthetic gas",
    Quantity: "By period",
    "Price application": "Period-average price × period quantity",
    Discounting: "Explicitly undiscounted",
  });
  assert.deepEqual(rowsOf(sections, "First side · Pay"), {
    "Quantity basis": "Explicit total for each period",
    "Quantity unit": "MMBtu (IT)",
    Periods: "2 monthly · Jan 1, 2021 – Feb 28, 2021",
    "Jan 2021": "q:100 MMBtu (IT) · fixed p:3 USD/MMBtu (IT)",
    "Feb 2021": "q:200 MMBtu (IT) · fixed p:3.2 USD/MMBtu (IT)",
    "Payment frequency": "Monthly",
    "Payment rule": "Day of the following month · day 18",
    "Short months": "Reject a missing day",
    Adjustment: "Unadjusted",
  });
  assert.deepEqual(rowsOf(sections, "Second side · Receive"), {
    "Quantity basis": "Explicit total for each period",
    "Quantity unit": "MMBtu (IT)",
    Periods: "2 monthly · Jan 1, 2021 – Feb 28, 2021",
    "Jan 2021": "q:150 MMBtu (IT) · Price · Daily gas",
    "Feb 2021": "q:100 MMBtu (IT) · Price · Daily gas",
    "Price settlement": "Curve target index",
    "Reset frequency": "Monthly",
    Averaging: "None",
    Spread: "0 USD/MMBtu (IT)",
    "Payment frequency": "Monthly",
    "Payment rule": "Day of the following month · day 18",
    "Short months": "Reject a missing day",
    Adjustment: "Unadjusted",
  });
});

test("a scheduled side whose periods differ in a term says it is by period, and a contract total names its allocation", () => {
  const varied = clone(details.scheduledSwap),
    second = varied.state.terms.scheduled.second;
  second.periods[1].floating.spread = "0.1";
  second.periods[1].floating.paymentSchedule = {
    ...second.periods[1].floating.paymentSchedule,
    dayOfMonth: 20,
  };
  Object.assign(varied.state.terms.scheduled.first, {
    basis: "contract_total",
    amount: "300",
    allocation: "calendar_days",
  });
  for (const p of varied.state.terms.scheduled.first.periods) p.amount = null;
  const sections = swapTerms(varied, "UTC", formats),
    first = rowsOf(sections, "First side · Pay"),
    floating = rowsOf(sections, "Second side · Receive");
  assert.deepEqual(
    [floating.Spread, floating["Payment rules"], floating["Payment rule"]],
    ["By period", "By period", undefined],
  );
  assert.deepEqual(
    [first["Quantity basis"], first["Contract total"], first["Jan 2021"]],
    [
      "One total for this side’s whole contract",
      "q:300 MMBtu (IT) · Proportion to calendar days in each monthly period",
      "fixed p:3 USD/MMBtu (IT)",
    ],
  );
});

test("a scheduled swap's revisions say its quantity is by period, and its view also draws its review", async () => {
  assert.equal(
    rowsOf(
      swapHistory(details.scheduledSwap, "UTC", formats),
      "Revision 1 · Booked",
    ).Quantity,
    "By period",
  );
  const read = await readSwapView(
    readOf(details.scheduledSwap),
    {},
    { ...heldSwap(), contractId: details.scheduledSwap.state.instrumentId },
    formats,
    { busy: () => false, act: async (work) => work(), settle: () => {} },
  );
  assert.equal(
    typeof withSideSchedules(
      read,
      async () => {},
      {},
      { ...heldSwap(), bindingId: "binding", instrumentType: "financial_swap" },
      () => {},
    ).view("UTC").schedules,
    "function",
  );
});

// A swap whose settlement lifecycle is under way (D215) is valued by it: its read has no pure valuation, and Terms states the lifecycle's measures.
test("a swap valued by its settlement lifecycle shows its terms, sides from its own directions, and the lifecycle's measures, and offers its settlement view", async () => {
  const settled = details.settledSwap,
    settle = [];
  const read = await readSwapView(readOf(settled), {}, heldSwap(), formats, {
    busy: () => false,
    act: async (work) => work(),
    settle: () => settle.push("settle"),
  });
  const view = read.view("UTC");
  assert.deepEqual(
    view.terms.map((s) => s.title),
    [
      "Trade",
      "Structure",
      "Fixed side · Pay",
      "Floating side · Receive",
      "Settlement lifecycle",
    ],
  );
  assert.deepEqual(
    rowsOf(view.terms, "Settlement lifecycle")["Remaining contractual value"],
    "$:-50 USD",
  );
  assert.equal(
    view.schedules,
    undefined,
    "a lifecycle valuation has no pure schedules to draw",
  );
  assert.deepEqual(
    view.actions.map((a) => [a.id, a.label]),
    [["side-panel-settlement", "Settlement and P&L"]],
  );
  view.actions[0].run();
  assert.deepEqual(settle, ["settle"]);
  assert.deepEqual(read.amend, {
    allowed: false,
    reason: settled.amendUnavailableReason,
  });
});

// D207: every swap's two memberships hold opposite directions, which the backend states; the page never works one out from the terms.
test("a swap valued by its settlement lifecycle takes each side's kind and direction from its read, and a read that states none is refused", () => {
  const settled = details.settledSwap;
  assert.deepEqual(
    swapTerms(settled, "UTC", formats)
      .map((s) => s.title)
      .slice(2, 4),
    ["Fixed side · Pay", "Floating side · Receive"],
  );
  const reversed = clone(settled);
  reversed.memberships = reversed.memberships.map((m) => ({
    ...m,
    coefficient: m.coefficient === "-1" ? "1" : "-1",
  }));
  assert.deepEqual(
    swapTerms(reversed, "UTC", formats)
      .map((s) => s.title)
      .slice(2, 4),
    ["Fixed side · Receive", "Floating side · Pay"],
    "the read's directions, not the terms'",
  );
  const unstated = clone(settled);
  delete unstated.memberships;
  assert.throws(() => swapTerms(unstated, "UTC", formats), {
    message: "The swap read did not state its sides.",
  });
});

test("every swap's Terms offer its settlement and P&L view", async () => {
  const read = await readSwapView(swapApi([]), {}, heldSwap(), formats, {
    busy: () => false,
    act: async (work) => work(),
    settle: () => {},
  });
  assert.deepEqual(
    read.view("UTC").actions.map((a) => a.label),
    ["Settlement and P&L"],
  );
});

test("supplemental scheduled terms use their selected market’s power units and clock labels", () => {
  const detail = clone(details.scheduledSwap),
    revision = detail.state.terms.definitionRevisionId;
  const quantity = { code: "demo_power" },
    clock = { code: "demo_clock" };
  Object.assign(detail.state.terms.scheduled.first, {
    quantity,
    power: { clock, product: "all_hours" },
  });
  detail.catalog.scheduledOptions = {
    powerQuantities: [{ specification: quantity, unit: "Wrong primary unit" }],
    clocks: [{ reference: clock, label: "Wrong primary clock" }],
  };
  detail.catalog.referenceChoices = [
    {
      definitionRevisionId: revision,
      commodities: [],
      paymentCalendars: [],
      powerQuantities: [{ specification: quantity, unit: "MW" }],
      clocks: [{ reference: clock, label: "Synthetic delivery clock" }],
    },
  ];
  const first = rowsOf(swapTerms(detail, "UTC", formats), "First side · Pay");
  assert.equal(first["Quantity unit"], "MW");
  assert.equal(
    first["Delivery hours"],
    "All actual delivery hours · clock Synthetic delivery clock",
  );
});

test("a retained factor swap states its factor units and derived quantities in the position panel", () => {
  const detail = clone(details.scheduledSwap),
    scheduled = detail.state.terms.scheduled;
  const reference = scheduled.first.quantity;
  const numerator = { ...reference, code: "factor_numerator" },
    denominator = { ...reference, code: "factor_denominator" };
  detail.catalog.indices[0].quantityChoices.push(
    { specification: numerator, unit: "TU" },
    { specification: denominator, unit: "PU" },
  );
  scheduled.factor = {
    value: "0.0035",
    numeratorQuantity: numerator,
    denominatorQuantity: denominator,
  };
  scheduled.second.basis = "factor_of_first_side_v1";
  for (const period of scheduled.second.periods) period.amount = null;
  const sections = swapTerms(detail, "UTC", formats),
    structure = rowsOf(sections, "Structure");
  assert.equal(structure["Contractual factor"], "0.0035 TU / PU");
  const second = sections.find((s) => s.title.startsWith("Second side"));
  assert.equal(
    Object.fromEntries(second.rows)["Quantity basis"],
    "Derived from first-side quantity × factor",
  );
  assert.ok(
    second.rows.some(([, value]) => value.includes("Derived quantity")),
  );
  assert.ok(
    !second.rows.some(([, value]) => value.includes("q: ")),
    "no blank entered quantity is shown for the derived side",
  );
});

test("each swap family exposes the selected override index and unmodelled basis beside its projection curve", () => {
  const selection = {
    mode: "override",
    index: "synthetic_override",
    projectionPolicy: "forward_curve_no_basis_v1",
  };
  const ordinary = clone(details.swap);
  ordinary.state.terms.floating.settlement = selection;
  assert.equal(
    rowsOf(swapTerms(ordinary, "UTC", formats), "Floating side · Receive")[
      "Price settlement"
    ],
    "Different index · Synthetic Override · forward curve projection, basis unmodelled",
  );
  const scheduled = clone(details.scheduledSwap);
  for (const period of scheduled.state.terms.scheduled.second.periods)
    period.floating.settlement = selection;
  assert.equal(
    rowsOf(swapTerms(scheduled, "UTC", formats), "Second side · Receive")[
      "Price settlement"
    ],
    "Different index · Synthetic Override · forward curve projection, basis unmodelled",
  );
});

test("scheduled dated observations display their explicit source without an index", () => {
  const detail = clone(details.scheduledSwap),
    revision = detail.state.terms.definitionRevisionId;
  const quote = detail.catalog.indices.find(
    (i) => i.definitionRevisionId === revision,
  );
  detail.catalog.contractObservationSources = [
    { ...quote, curve: "future", name: "Synthetic future" },
  ];
  for (const period of detail.state.terms.scheduled.second.periods) {
    Object.assign(period.floating, {
      curve: "future",
      index: null,
      settlement: null,
      resetFrequency: "daily",
      averagingMethod: "arithmetic",
      contractObservations: {
        implementation: "contract_observation_source_v1",
        role: "daily_settlement",
        historyPolicy: "visible_corrections_at_cutoff_v1",
        expiryPolicy: "require_live",
        selection: {
          mode: "prompt_offset",
          promptOffset: 0,
          roll: "contract_expiry_roll_v1",
          contract: null,
          boundaries: null,
        },
        observations: [],
      },
    });
  }
  const rows = rowsOf(
    swapTerms(detail, "UTC", formats),
    "Second side · Receive",
  );
  assert.match(rows["Jan 2021"], /Official daily exchange settlement/);
  assert.equal(rows["Price settlement"], "Official daily exchange settlement");
  assert.equal(rows.Spread, "0 USD/MMBtu (IT)");
});
