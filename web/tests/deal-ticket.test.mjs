import test from "node:test";
import assert from "node:assert/strict";

// A minimal DOM: the ticket view builds its elements through document.createElement and the properties below only.
class Element {
  constructor(tag) {
    this.tagName = tag.toUpperCase();
    this.children = [];
    this.dataset = {};
    this.attributes = {};
    this.className = "";
    this.text = "";
    this.value = "";
    this.disabled = false;
    this.title = "";
    this.style = {
      setProperty: (name, value) => {
        this.style[name] = value;
      },
    };
  }
  get classList() {
    const names = () => this.className.split(" ").filter(Boolean),
      set = (list) => {
        this.className = list.join(" ");
      };
    return {
      add: (...n) => set([...new Set([...names(), ...n])]),
      remove: (...n) => set(names().filter((x) => !n.includes(x))),
      contains: (n) => names().includes(n),
      toggle: (n, on = !names().includes(n)) => {
        set(
          on ? [...new Set([...names(), n])] : names().filter((x) => x !== n),
        );
        return on;
      },
    };
  }
  append(...children) {
    for (const child of children) {
      const node = typeof child === "string" ? new Text(child) : child;
      node.parentElement = this;
      this.children.push(node);
    }
  }
  replaceChildren(...children) {
    this.children = [];
    this.append(...children);
  }
  set textContent(value) {
    this.children = [];
    this.text = String(value);
  }
  get textContent() {
    return this.text + this.children.map((c) => c.textContent).join("");
  }
  setAttribute(name, value) {
    this.attributes[name] = String(value);
  }
  getAttribute(name) {
    return this.attributes[name] ?? null;
  }
  closest(selector) {
    const tags = selector.split(",").map((t) => t.toUpperCase());
    for (let n = this; n; n = n.parentElement)
      if (tags.includes(n.tagName)) return n;
    return null;
  }
}
class Text {
  constructor(value) {
    this.textContent = value;
    this.children = [];
    this.className = "";
    this.dataset = {};
    this.attributes = {};
  }
  getAttribute() {
    return null;
  }
}
const oldDocument = globalThis.document;
globalThis.document = {
  createElement: (tag) => new Element(tag),
  createTextNode: (value) => new Text(value),
};
const { bandRows, renderTicket } = await import("../dist/deal-ticket.js");
const { applyLookup, newTicket, setValue } =
  await import("../dist/ticket-model.js");
test.after(() => {
  globalThis.document = oldDocument;
});

const all = (root) => [root, ...root.children.flatMap(all)];
const byClass = (root, name) =>
  all(root).filter((n) => n.className.split(" ").includes(name));
const one = (root, name) => {
  const found = byClass(root, name);
  assert.equal(found.length, 1, `one .${name}`);
  return found[0];
};
const controls = (root) =>
  all(root).filter((n) => ["INPUT", "SELECT", "TEXTAREA"].includes(n.tagName));

const f = (id, label, over = {}) => ({
  id,
  label,
  meaning: `${label} meaning`,
  type: "text",
  unit: null,
  state: "editable",
  required: false,
  band: null,
  choices: null,
  dependsOn: [],
  lookup: null,
  soon: null,
  rule: null,
  ...over,
});
const description = {
  product: "synthetic_flow",
  version: 2,
  rowShape: "flow",
  levels: ["month", "day"],
  modes: ["new", "booked"],
  tradeColumns: [],
  tabs: [
    { id: "notes", label: "Notes", soon: null },
    {
      id: "balance",
      label: "Balance",
      soon: "Will compare nominated and actual days.",
    },
  ],
  tradeFields: [
    f("book", "Book", { type: "choice", choices: "books" }),
    f("agreement", "Agreement", {
      state: "soon",
      soon: "Will name the master agreement.",
    }),
  ],
  sides: [
    {
      kind: "leg",
      pill: "Physical",
      colour: "gas",
      min: 1,
      initial: 1,
      max: 2,
      columns: [],
      fields: [
        f("direction", "Direction", {
          band: "direction",
          type: "choice",
          choices: "directions",
        }),
        f("start", "From", { band: "start", type: "date" }),
        f("quantity", "Quantity", {
          band: "quantity",
          type: "decimal",
          unit: "quantity",
        }),
        f("price", "Price", {
          band: "price",
          state: "info",
          lookup: "market_price",
        }),
        f("point", "Point", { lookup: "point" }),
        f("meter", "Meter", { state: "soon", soon: "Will name the meter." }),
      ],
    },
    {
      kind: "cash",
      pill: "Cash",
      colour: "cash",
      min: 1,
      initial: 1,
      max: 2,
      columns: [],
      fields: [
        f("pay_direction", "Direction", {
          band: "direction",
          type: "choice",
          choices: "pay",
        }),
        f("pay_start", "From", {
          band: "start",
          state: "derived",
          rule: "Follows the source side.",
        }),
        f("pay_price", "Price", { band: "price", type: "decimal" }),
        f("pay_at", "Payment at", { band: "payment" }),
      ],
    },
    {
      kind: "index",
      pill: "Floating",
      colour: "neutral",
      min: 0,
      initial: 0,
      max: 0,
      columns: [],
      fields: [],
      soon: "Will price the gas at an index.",
    },
  ],
  sideLimits: [],
};
const status = { kind: "current", text: "Up to date" };
const noEvents = () =>
  new Proxy(
    {},
    { get: (_, name) => () => assert.fail(`unexpected ${String(name)} event`) },
  );
const draw = (over = {}) => {
  const host = new Element("section");
  renderTicket(host, {
    state: newTicket(description),
    mode: "new",
    actions: null,
    schedule: null,
    quantityUnit: null,
    instant: (at) => at,
    previous: null,
    summaries: [],
    links: [],
    entry: null,
    status,
    fieldErrors: {},
    choices: {},
    selectedSide: null,
    tab: "instrument",
    level: "month",
    closed: new Set(),
    on: noEvents(),
    ...over,
  });
  return host;
};

test("instrument setup stays above the sides while ownership follows them in an open entry form", () => {
  const state = newTicket({
    ...description,
    tradeFields: [f("book", "Book"), f("gas_setup", "Gas setup")],
  });
  const nodes = all(draw({ state }));
  assert.ok(
    nodes.findIndex((n) => n.dataset.field === "gas_setup") <
      nodes.findIndex((n) => n.className === "ticket-deck"),
  );
  assert.ok(
    nodes.findIndex((n) => n.className === "ticket-deck") <
      nodes.findIndex((n) => n.dataset.field === "book"),
  );
  assert.equal(
    controls(nodes.find((n) => n.dataset.field === "book"))[0].disabled,
    false,
  );
});

test("side details show declared prerequisites before their dependent selector", () => {
  const state = newTicket({
    ...description,
    sides: [
      {
        ...description.sides[0],
        fields: [
          f("forecast", "Forecast", { dependsOn: ["point"] }),
          f("point", "Point", { dependsOn: ["zone"] }),
          f("zone", "Zone", { dependsOn: ["pipeline"] }),
          f("pipeline", "Pipeline"),
        ],
      },
    ],
  });
  const own = one(draw({ state }), "ticket-own");
  assert.deepEqual(
    all(own)
      .filter((n) => n.dataset.field)
      .map((n) => n.dataset.field),
    ["pipeline", "zone", "point", "forecast"],
  );
});

test("a quantity field shows the unit the preview resolved, and none before", () => {
  const unit = (host) =>
    byClass(
      all(host).find((n) => n.dataset.field === "quantity" && n.dataset.band),
      "ticket-unit",
    ).map((n) => n.textContent);
  assert.deepEqual(unit(draw()), []);
  assert.deepEqual(unit(draw({ quantityUnit: "GJ" })), ["GJ"]);
});

test("band rows are the rows any shown kind uses, in the common band order", () => {
  assert.deepEqual(bandRows(description, ["leg", "cash"]), [
    "direction",
    "start",
    "quantity",
    "price",
    "payment",
  ]);
  assert.deepEqual(bandRows(description, ["cash"]), [
    "direction",
    "start",
    "price",
    "payment",
  ]);
  assert.deepEqual(bandRows(description, []), []);
});

test("every card has one row per band row, in order, and an unused slot is drawn as an empty grey slot", () => {
  const host = draw();
  const cards = byClass(host, "ticket-card");
  assert.deepEqual(
    cards.map((c) => c.dataset.side),
    ["leg-1", "cash-1"],
  );
  for (const card of cards)
    assert.deepEqual(
      all(card)
        .filter((n) => n.dataset.band)
        .map((n) => n.dataset.band),
      ["direction", "start", "quantity", "price", "payment"],
    );
  const [leg, cash] = cards;
  assert.ok(
    all(leg)
      .find((n) => n.dataset.band === "payment")
      .classList.contains("ticket-slot-empty"),
  );
  assert.ok(
    all(cash)
      .find((n) => n.dataset.band === "quantity")
      .classList.contains("ticket-slot-empty"),
  );
  assert.equal(
    all(leg).find((n) => n.dataset.band === "price").dataset.state,
    "info",
  );
  assert.equal(
    byClass(leg, "ticket-band-title")[0].textContent,
    "Common to all sides",
  );
  assert.deepEqual(
    all(byClass(leg, "ticket-own")[0])
      .filter((n) => n.dataset.field)
      .map((n) => n.dataset.field),
    ["point"],
    "supported side fields follow the band",
  );
});

test("a coming-soon field is a disabled control with a Coming soon tag, its hover text and no value", () => {
  let state = newTicket(description);
  state = {
    ...state,
    sides: state.sides.map((s) =>
      s.kind === "leg" ? { ...s, values: { meter: { value: "M-1" } } } : s,
    ),
  };
  const host = draw({ state });
  const meter = all(host).find((n) => n.dataset.field === "meter");
  const [control] = controls(meter);
  assert.equal(control.disabled, true);
  assert.equal(control.getAttribute("aria-disabled"), "true");
  assert.equal(control.value, "");
  assert.equal(control.title, "Will name the meter.");
  assert.equal(one(meter, "ticket-soon-tag").textContent, "Coming soon");
  const agreement = all(one(host, "ticket-upcoming")).find(
    (n) => n.dataset.field === "agreement",
  );
  assert.equal(controls(agreement)[0].title, "Will name the master agreement.");
});

test("a coming-soon side kind and tab are greyed, disabled and tagged, with their hover text, and do nothing when pressed", () => {
  const host = draw();
  assert.equal(
    one(host, "deal-ticket").dataset.ownControls,
    "",
    "the page's busy sweep leaves the ticket's controls as drawn",
  );
  const soon = (node, text) => {
    assert.ok(node.classList.contains("ticket-soon"));
    assert.equal(node.disabled, true);
    assert.equal(node.getAttribute("aria-disabled"), "true");
    assert.equal(node.title, text);
    assert.equal(one(node, "ticket-soon-tag").textContent, "Coming soon");
    node.onclick?.();
  };
  soon(
    all(one(host, "ticket-upcoming")).find(
      (n) => n.tagName === "BUTTON" && n.textContent.startsWith("Floating"),
    ),
    "Will price the gas at an index.",
  );
  soon(
    all(host).find((n) => n.dataset.tab === "balance"),
    "Will compare nominated and actual days.",
  );
  assert.equal(
    all(host).find((n) => n.dataset.tab === "notes").disabled,
    false,
  );
});

test("a looked-up value shows its chip, and an offered value is accepted only by its button", () => {
  let state = applyLookup(newTicket(description), "leg-1", "point", {
    value: "P-7",
    source: { kind: "reference", label: "Hub list" },
  });
  state = applyLookup(state, "leg-1", "price", {
    value: "3.25",
    source: { kind: "market", label: "Hub A · close 2041-01-02" },
  });
  const accepted = [];
  let host = draw({
    state,
    on: {
      ...noEvents(),
      accept: (side, field) => accepted.push([side, field]),
    },
  });
  const point = all(host).find((n) => n.dataset.field === "point");
  assert.equal(one(point, "ticket-chip").textContent, "Hub list");
  assert.equal(controls(point)[0].value, "P-7");
  assert.equal(
    one(
      all(host).find((n) => n.dataset.field === "price"),
      "ticket-chip",
    ).textContent,
    "Hub A · close 2041-01-02",
  );
  state = applyLookup(
    setValue(state, "leg-1", "point", "P-1"),
    "leg-1",
    "point",
    { value: "P-9", source: { kind: "reference", label: "Hub list" } },
  );
  host = draw({
    state,
    on: {
      ...noEvents(),
      accept: (side, field) => accepted.push([side, field]),
    },
  });
  const offer = one(
    all(host).find((n) => n.dataset.field === "point"),
    "ticket-offer",
  );
  assert.equal(offer.textContent, "Use P-9 (Hub list)");
  assert.deepEqual(accepted, []);
  offer.onclick();
  assert.deepEqual(accepted, [["leg-1", "point"]]);
});

test("editing a control sends the side, field and the control's value; a field error shows under it", () => {
  const edits = [];
  const host = draw({
    fieldErrors: {
      "leg-1.quantity": "Quantity must be positive.",
      book: "Choose a book.",
    },
    choices: { book: [{ value: "b-1", label: "East book" }] },
    on: { ...noEvents(), edit: (...a) => edits.push(a) },
  });
  const quantity = all(host).find(
    (n) => n.dataset.field === "quantity" && n.dataset.band,
  );
  const [input] = controls(quantity);
  input.value = "10000";
  input.onchange();
  assert.equal(
    one(quantity, "ticket-error").textContent,
    "Quantity must be positive.",
  );
  const book = all(host).find((n) => n.dataset.field === "book");
  assert.deepEqual(
    controls(book)[0].children.map((o) => [o.value, o.textContent]),
    [
      ["", "Choose…"],
      ["b-1", "East book"],
    ],
  );
  assert.equal(one(book, "ticket-error").textContent, "Choose a book.");
  assert.deepEqual(edits, [["leg-1", "quantity", "10000"]]);
});

test("clicking a card selects its side, and the selected side's tab is marked selected", () => {
  const selected = [];
  let host = draw({
    on: { ...noEvents(), selectSide: (code) => selected.push(code) },
  });
  const cash = byClass(host, "ticket-card")[1];
  cash.onclick({ target: controls(cash)[0] });
  assert.deepEqual(selected, [], "a click on a control is the control's");
  cash.onclick({ target: byClass(cash, "ticket-band-title")[0] });
  assert.deepEqual(selected, ["cash-1"]);
  host = draw({ selectedSide: "cash-1", tab: "cash-1" });
  const tabs = all(host).filter((n) => n.getAttribute("role") === "tab");
  assert.deepEqual(
    tabs.map((t) => [t.dataset.tab, t.getAttribute("aria-selected")]),
    [
      ["instrument", "false"],
      ["leg-1", "false"],
      ["cash-1", "true"],
      ["notes", "false"],
    ],
  );
  assert.ok(byClass(host, "ticket-card")[1].classList.contains("selected"));
  assert.deepEqual(
    byClass(one(host, "ticket-chips"), "ticket-side-chip").map(
      (c) => c.textContent,
    ),
    ["Physical · leg-1", "Cash · cash-1"],
  );
});

test("in booked mode nothing is editable, no chip is drawn and Amend and Close out are disabled with their reasons", () => {
  let state = applyLookup(
    setValue(newTicket(description), "leg-1", "quantity", "5000"),
    "leg-1",
    "point",
    { value: "P-7", source: { kind: "reference", label: "Hub list" } },
  );
  state = applyLookup(state, "leg-1", "price", {
    value: "3.25",
    source: { kind: "market", label: "Hub A" },
  });
  const actions = {
    amend: { allowed: false, reason: "Physical gas has no amendment yet." },
    closeOut: {
      allowed: false,
      reason: "Close-out is not offered for this trade.",
    },
    record: { allowed: false, reason: "No day quantities are recorded." },
  };
  const host = draw({ state, mode: "booked", actions, quantityUnit: "MMBtu" });
  for (const control of controls(host).filter(
    (c) => c.dataset.role !== "level",
  ))
    assert.equal(control.disabled, true, `${control.tagName} is disabled`);
  assert.equal(byClass(host, "ticket-chip").length, 0);
  assert.equal(byClass(host, "ticket-add").length, 0);
  assert.equal(
    one(
      all(host).find((n) => n.dataset.field === "quantity" && n.dataset.band),
      "ticket-value",
    ).textContent,
    "5000 MMBtu",
  );
  const buttons = all(one(host, "ticket-foot")).filter(
    (n) => n.tagName === "BUTTON",
  );
  assert.deepEqual(
    buttons.map((b) => [b.textContent, b.disabled, b.title]),
    [
      ["Amend", true, actions.amend.reason],
      ["Close out", true, actions.closeOut.reason],
    ],
  );
  assert.equal(one(host, "ticket-state").textContent, "Booked");
});

test("the strip names the trade state and never shows the product code", () => {
  const host = draw({ state: newTicket(description) });
  assert.equal(
    all(host).some((n) => n.textContent === description.product),
    false,
  );
  assert.equal(one(host, "ticket-state").textContent, "Draft");
});

test("the strip shows the status and the model's notices, and the ghost card offers the side kinds the model admits", () => {
  const added = [];
  const state = {
    ...newTicket(description),
    notices: ["Point was cleared because Zone changed."],
  };
  const host = draw({
    state,
    status: { kind: "refused", text: "Preview refused: no point." },
    on: { ...noEvents(), addSide: (kind) => added.push(kind) },
  });
  const line = one(host, "ticket-status");
  assert.equal(line.dataset.kind, "refused");
  assert.equal(line.textContent, "Preview refused: no point.");
  assert.deepEqual(
    byClass(host, "ticket-notice").map((n) => n.textContent),
    ["Point was cleared because Zone changed."],
  );
  const offers = all(one(host, "ticket-add")).filter(
    (n) => n.tagName === "BUTTON",
  );
  assert.deepEqual(
    offers.map((b) => [b.textContent, b.disabled]),
    [
      ["Physical", false],
      ["Cash", false],
    ],
  );
  offers[1].onclick();
  assert.deepEqual(added, ["cash"]);
  const full = draw({
    state: {
      ...state,
      sides: [...state.sides, { kind: "cash", code: "cash-2", values: {} }],
    },
  });
  const payment = all(one(full, "ticket-add")).filter(
    (n) => n.tagName === "BUTTON",
  )[1];
  assert.equal(payment.disabled, true);
  assert.match(payment.title, /at most 2 cash sides/);
});

test("a side summary from the preview shows its reported figures, and a missing figure is not drawn", () => {
  const host = draw({
    summaries: [
      {
        side: "cash-1",
        billedQuantity: "310000",
        amount: "-1057720.00",
        againstMarket: null,
      },
    ],
  });
  const summary = one(byClass(host, "ticket-card")[1], "ticket-summary");
  assert.deepEqual(
    byClass(summary, "ticket-summary-line").map((n) => n.textContent),
    ["Billed quantity310,000", "Amount-1,057,720.00"],
  );
  assert.equal(
    byClass(byClass(host, "ticket-card")[0], "ticket-summary").length,
    0,
  );
});

test("an information field without a looked-up value states its rule instead", () => {
  const informed = {
    ...description,
    tradeFields: [
      ...description.tradeFields,
      f("trade_date", "Trade date", {
        type: "date",
        state: "info",
        rule: "Assigned when booked.",
      }),
    ],
  };
  const host = draw({ state: newTicket(informed) });
  assert.deepEqual(
    byClass(host, "ticket-rule")
      .map((n) => n.textContent)
      .filter((t) => t === "Assigned when booked."),
    ["Assigned when booked."],
  );
});

const timed = {
  ...description,
  sides: description.sides.map((s) =>
    s.kind !== "cash"
      ? s
      : {
          ...s,
          fields: s.fields.map((x) =>
            x.id === "pay_at" ? { ...x, type: "datetime" } : x,
          ),
        },
  ),
};
test("a date-time field is entered as a local time in the user zone and sent for the controller to resolve", () => {
  const state = setValue(
      newTicket(timed),
      "cash-1",
      "pay_at",
      "2026-12-28T18:00:00Z",
    ),
    sent = [];
  const host = draw({
    state,
    zone: "America/Chicago",
    on: { ...noEvents(), editLocal: (...a) => sent.push(a) },
  });
  const [input] = controls(
    all(host).find((n) => n.dataset.field === "pay_at" && n.dataset.band),
  );
  assert.equal(input.type, "datetime-local");
  assert.equal(input.value, "2026-12-28T12:00");
  input.value = "2026-12-29T09:30";
  input.onchange();
  assert.deepEqual(sent, [["cash-1", "pay_at", "2026-12-29T09:30"]]);
});
test("a booked date-time shows through the page's instant formatter, never as its ISO text", () => {
  const state = setValue(
    newTicket(timed),
    "cash-1",
    "pay_at",
    "2026-12-28T18:00:00Z",
  );
  const actions = {
    amend: { allowed: false, reason: "No amendment." },
    closeOut: { allowed: false, reason: "No close-out." },
    record: { allowed: false, reason: "No day quantities." },
  };
  const host = draw({
    state,
    mode: "booked",
    actions,
    zone: "America/Chicago",
    instant: (at) => `shown ${at}`,
  });
  const row = all(host).find(
    (n) => n.dataset.field === "pay_at" && n.dataset.band,
  );
  assert.equal(
    one(row, "ticket-value").textContent,
    "shown 2026-12-28T18:00:00Z",
  );
});

test("unfinished ticket fields, side kinds and views stay inside one closed disclosure", () => {
  const host = draw(),
    upcoming = one(host, "ticket-upcoming");
  assert.equal(upcoming.tagName, "DETAILS");
  assert.equal(upcoming.getAttribute("open"), null);
  assert.equal(upcoming.children[0].textContent, "Coming soon");
  assert.deepEqual(
    all(one(host, "ticket-strip")).filter((n) => n.dataset.state === "soon"),
    [],
  );
  assert.deepEqual(
    byClass(host, "ticket-card").flatMap((c) =>
      all(c).filter((n) => n.dataset.state === "soon"),
    ),
    [],
  );
  assert.deepEqual(
    all(one(host, "ticket-add")).filter((n) =>
      n.className.split(" ").includes("ticket-soon"),
    ),
    [],
  );
  assert.deepEqual(
    all(one(host, "ticket-tabs")).filter((n) => n.dataset.tab === "balance"),
    [],
  );
  assert.deepEqual(
    all(upcoming)
      .filter((n) => n.dataset.field)
      .map((n) => n.dataset.field),
    ["agreement", "meter"],
  );
  assert.equal(all(upcoming).filter((n) => n.tagName === "BUTTON").length, 2);
});

test("the side-schedule presentation contains no instrument editor or operational entry controls", () => {
  const host = draw({
    mode: "booked",
    presentation: "schedules",
    actions: {
      amend: { allowed: false, reason: "Retained" },
      closeOut: { allowed: false, reason: "Retained" },
      record: { allowed: false, reason: "Read only" },
    },
  });
  assert.equal(byClass(host, "ticket-schedule").length, 1);
  assert.equal(byClass(host, "ticket-card").length, 0);
  assert.equal(byClass(host, "ticket-strip").length, 0);
  assert.equal(byClass(host, "ticket-record").length, 0);
});

test("a started-delivery trade draws its measures as separate figures with expected cash marked not added; a trade without them draws none", () => {
  const measures = {
    unrealized: "1445",
    realizedUnsettled: "-10855",
    total: "-9410",
    label: "Unrealized + realized unsettled",
    discounting: "undiscounted",
    expectedCash: [{ dueAt: "2026-11-10T00:00:00Z", amount: "-9300" }],
  };
  const shown = one(
    draw({
      mode: "booked",
      presentation: "schedules",
      measures,
      currency: "USD",
    }),
    "ticket-measures",
  );
  assert.deepEqual(
    byClass(shown, "ticket-summary-line").map((n) => n.textContent),
    [
      "Unrealized (remaining delivery)1,445 USD",
      "Realized, unsettled (delivered, not paid)-10,855 USD",
      "Unrealized + realized unsettled-9,410 USD",
      "Discountingundiscounted",
      "Expected cash by due date · not added to the total",
      "Due Nov 10, 2026-9,300 USD",
    ],
  );
  assert.equal(
    byClass(
      draw({
        mode: "booked",
        presentation: "schedules",
        measures: null,
        currency: "USD",
      }),
      "ticket-measures",
    ).length,
    0,
  );
  assert.equal(byClass(draw(), "ticket-measures").length, 0);
});

test("a swing right renders one remaining value, explicit zero and a read-only intrinsic comparison", () => {
  const day = {
    day: "2027-01-01",
    exerciseAt: "2026-12-31T18:00:00Z",
    state: "elected",
    electedQuantity: "0",
    selectedQuantity: "75",
    revisionId: "election-a",
    quantityEvidence: [
      {
        source: "scheduled",
        revisionId: "schedule-b",
        reference: "selected meter reading",
      },
    ],
    operationalRecords: [
      {
        kind: "scheduled",
        status: "accepted",
        quantity: "75",
        evidence: {
          source: "scheduled",
          revisionId: "schedule-b",
          reference: "meter-c",
        },
      },
    ],
    forward: "5",
    physicalPerUnit: null,
    fixedPerUnit: null,
    plannedQuantity: null,
  };
  const period = {
    from: day.day,
    through: day.day,
    days: 1,
    limitPeriod: "term",
    totalBasis: "per_period_v1",
    changeCount: null,
    changesUsed: 0,
    appliedLower: "0",
    appliedUpper: "500",
    remainingLower: "0",
    remainingUpper: "500",
    elected: "0",
    remainingMinimum: "0",
    remainingMaximum: "200",
    planned: null,
    plannedChanges: null,
    missingDays: 0,
    blockedDays: 0,
    nextDeadline: null,
  };
  const swing = {
    right: 0,
    holder: "us",
    quantityPolicy: "swing_elected_delivery_quantity_v1",
    counted: "123.45",
    planningStep: "25",
    referenceQuantity: "200",
    dailyMinimum: "0",
    dailyMaximum: "200",
    scope: "assessed_open_days",
    periods: [period],
    modeledDays: 1,
    unassessedDays: 0,
    nextDeadline: null,
    comparison: {
      model: "best_plan_on_forwards_v1",
      scope: "assessed_forward_plan",
      plannedDays: 1,
      unassessedDays: 0,
      amount: "98.50",
    },
    pricing: {
      model: "gas_swing_one_factor_lognormal_v1",
      dayCount: "act_365_fixed_instant_v1",
      numericalPolicy: "swing_trinomial_6h_unit_reference_v2",
      marksConvention: "curve_marks_log_return_held_v1",
    },
    days: [day],
    marks: [],
    forwardInputs: [],
    work: { factorSteps: 0, maximumStates: 2, operations: 3 },
    estimate: { operations: 3, maximumPriceNodes: 1, peakBytes: 23888 },
  };
  const before = JSON.stringify(swing),
    host = draw({
      swingRights: [swing],
      quantityUnit: "MMBtu",
      currency: "USD",
      knownAt: "2026-12-01T02:00:00Z",
    });
  assert.equal(JSON.stringify(swing), before);
  assert.equal(host.textContent.split("123.45").length, 2);
  for (const value of [
    "Elected · 0",
    "75",
    "election-a",
    "schedule-b",
    "selected meter reading",
    "Selected quantity evidence",
    "Intrinsic",
    "98.5",
    "2026-12-01T02:00:00Z",
  ])
    assert.ok(host.textContent.includes(value), value);
  const detail = all(host).find(
    (n) => n.tagName === "DETAILS" && n.textContent.includes("Intrinsic"),
  );
  assert.ok(detail);
  assert.equal(controls(detail).length, 0);
  for (const value of [
    "Counted joint PV",
    "Assessed Open Days",
    "Best Plan On Forwards · Version 1",
    "Assessed Forward Plan",
    "No changed-day limit",
  ])
    assert.ok(host.textContent.includes(value), value);
  const zero = draw({
    swingRights: [
      {
        ...swing,
        counted: "0",
        periods: [
          { ...period, changeCount: 0, countRule: "differs_from_base_v1" },
        ],
      },
    ],
    quantityUnit: "MMBtu",
    currency: "USD",
  });
  assert.ok(
    zero.textContent.includes("0 USD") && zero.textContent.includes("0 / 0"),
  );
  const unknown = draw({
    swingRights: [
      {
        ...swing,
        counted: null,
        comparison: null,
        modeledDays: 0,
        unassessedDays: 1,
      },
    ],
    quantityUnit: "MMBtu",
    currency: "USD",
  });
  assert.ok(unknown.textContent.includes("Unassessed"));
  assert.ok(unknown.textContent.includes("No assessed plan"));
  const withdrawn = {
    ...day,
    state: "missing_election",
    selectedQuantity: null,
    electedQuantity: null,
    revisionId: "withdrawal-a",
    commercialEvidence: "Synthetic withdrawal evidence",
    quantityEvidence: [],
  };
  const retained = draw({
    swingRights: [{ ...swing, days: [withdrawn] }],
    quantityUnit: "MMBtu",
    currency: "USD",
  });
  for (const value of [
    "Withdrawn",
    "withdrawal-a",
    "Synthetic withdrawal evidence",
    "Missing election",
  ])
    assert.ok(retained.textContent.includes(value), value);
  const action = {
    allowed: false,
    reason: "Retained read",
    days: [
      {
        day: day.day,
        exerciseAt: day.exerciseAt,
        electedQuantity: null,
        effectiveRevision: "withdrawal-a",
        head: "future-head",
        evidence: "Synthetic withdrawal evidence",
        state: "missing_election",
      },
      {
        day: "2027-01-02",
        exerciseAt: "2027-01-01T18:00:00Z",
        effectiveRevision: null,
        head: null,
        electedQuantity: null,
        evidence: null,
        state: "period_unassessed",
      },
      {
        day: "2027-02-01",
        exerciseAt: "2027-01-31T18:00:00Z",
        effectiveRevision: null,
        head: null,
        electedQuantity: null,
        evidence: null,
        state: "undecided",
      },
    ],
    referenceQuantity: "200",
    dailyMinimum: "0",
    dailyMaximum: "200",
    planningStep: "25",
    periods: [
      {
        ...period,
        elected: "75",
        remainingMinimum: "25",
        remainingMaximum: "425",
      },
    ],
  };
  const contract = {
    source: "receipt",
    referenceQuantity: "200",
    priceUnit: "USD/MMBtu",
    days: [day],
    periodLabels: {
      period: "Whole term",
      basis: "Per period",
      changedDays: "No changed-day limit",
    },
    deadlineRule: "lead_before_first_gas_day_v1",
    leadHours: 6,
    planRule: "best_plan_on_forwards_v1",
  };
  for (const priced of [true, false]) {
    const view = draw({
      mode: "booked",
      actions: {
        recordSwing: action,
        record: { allowed: false },
        amend: { allowed: false },
        closeOut: { allowed: false },
      },
      swingContract: contract,
      swingRights: priced ? [{ ...swing, days: [withdrawn] }] : [],
      quantityUnit: "MMBtu",
      currency: "USD",
      knownAt: "2026-12-01T02:00:00Z",
    });
    for (const value of [
      "Withdrawn",
      "withdrawal-a",
      "Synthetic withdrawal evidence",
      "2026-12-01T02:00:00Z",
    ])
      assert.ok(view.textContent.includes(value), value);
    if (priced)
      assert.ok(
        view.textContent.includes("Lead Before First Gas Day · Version 1"),
      );
    if (!priced) {
      const grid = all(view).find(
        (n) => n.getAttribute("aria-label") === "Retained election days",
      );
      const body = all(grid).find((n) => n.tagName === "TBODY");
      assert.deepEqual(
        body.children.map((row) => [
          row.children[2].textContent,
          row.children.at(-1).textContent,
        ]),
        [
          ["Withdrawn", "Missing election"],
          ["No election", "Unassessed period"],
          ["No election", "Undecided · contingent"],
        ],
      );
      for (const value of ["25 – 425", "future-head"])
        assert.ok(view.textContent.includes(value), value);
    }
  }
});

test("named ticket choices are readable and distinct while exact formula choices and unavailable values stay intact", () => {
  const described = {
    ...description,
    tradeFields: [
      f("tariff", "Tariff", { type: "choice", choices: "usage_tariffs" }),
      f("formula", "Formula", { type: "choice", choices: "link_formulas" }),
    ],
  };
  const rows = [
      { value: "tariff_a", label: "synthetic_tariff" },
      { value: "tariff_b", label: "Synthetic Tariff" },
    ],
    before = structuredClone(rows),
    edits = [];
  const state = setValue(
    newTicket(described),
    null,
    "tariff",
    "retained_unavailable",
  );
  const host = draw({
    description: described,
    state,
    choices: {
      tariff: rows,
      formula: [{ value: "exact_formula", label: "E_A + E_B" }],
    },
    on: { ...noEvents(), edit: (...a) => edits.push(a) },
  });
  const select = controls(
      all(host).find((n) => n.dataset.field === "tariff"),
    )[0],
    options = select.children.filter((n) => n.value);
  assert.deepEqual(
    options.map((n) => n.value),
    ["tariff_a", "tariff_b", "retained_unavailable"],
  );
  assert.deepEqual(
    options.map((n) => n.textContent),
    [
      "Choice 1 · Synthetic Tariff",
      "Choice 2 · Synthetic Tariff",
      "retained_unavailable",
    ],
  );
  select.value = "tariff_b";
  select.onchange();
  assert.deepEqual(edits, [[null, "tariff", "tariff_b"]]);
  assert.equal(
    controls(all(host).find((n) => n.dataset.field === "formula"))[0]
      .children[1].textContent,
    "E_A + E_B",
  );
  assert.deepEqual(rows, before);
  const booked = draw({
    mode: "booked",
    actions: {
      amend: { allowed: false, reason: "Read only" },
      closeOut: { allowed: false, reason: "Read only" },
      record: { allowed: false, reason: "Read only" },
    },
    state: setValue(state, null, "formula", "exact_formula"),
    choices: {
      tariff: rows,
      formula: [{ value: "exact_formula", label: "E_A + E_B" }],
    },
  });
  assert.equal(
    one(
      all(booked).find((n) => n.dataset.field === "formula"),
      "ticket-value",
    ).textContent,
    "E_A + E_B",
  );
  assert.equal(
    one(
      all(booked).find((n) => n.dataset.field === "tariff"),
      "ticket-value",
    ).textContent,
    "retained_unavailable",
  );
});

test("real tariff lookups and offers use the tariff name while acceptance retains the original field", () => {
  const described = {
      ...description,
      tradeFields: [
        f("tariff", "Tariff", {
          type: "choice",
          choices: "usage_tariffs",
          lookup: "eligible_tariff",
        }),
      ],
    },
    choices = {
      tariff: [
        { value: "synthetic_gas_usage_a", label: "synthetic_gas_usage_a" },
      ],
    };
  const lookup = {
    value: "synthetic_gas_usage_a",
    source: { kind: "tariff", label: "Tariff synthetic_gas_usage_a" },
  };
  const state = applyLookup(newTicket(described), null, "tariff", lookup),
    host = draw({ state, choices });
  assert.equal(
    one(host, "ticket-chip").textContent,
    "Tariff Synthetic Gas Usage A",
  );
  const offered = applyLookup(
      setValue(state, null, "tariff", "other_tariff"),
      null,
      "tariff",
      lookup,
    ),
    accepted = [];
  const view = draw({
      state: offered,
      choices,
      on: { ...noEvents(), accept: (...args) => accepted.push(args) },
    }),
    button = one(view, "ticket-offer");
  assert.equal(
    button.textContent,
    "Use Synthetic Gas Usage A (Tariff Synthetic Gas Usage A)",
  );
  button.onclick();
  assert.deepEqual(accepted, [[null, "tariff"]]);
  assert.equal(offered.trade.tariff.offered.value, "synthetic_gas_usage_a");
});
