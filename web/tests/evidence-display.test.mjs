import test from "node:test";
import assert from "node:assert/strict";

test("receipt knowledge and business instants use the profile zone without changing date contracts or literal evidence", async () => {
  const { evidenceText } = await import("../dist/evidence-display.js");
  const instant = "2026-01-01T00:30:00.1234567Z";
  const receipt = {
    context: { knownAt: instant, asOf: instant, effectiveOn: "2026-01-01" },
    paymentAt: "2026-02-01T00:00:00Z",
    parameters: { knownAt: instant },
    evidence: instant,
  };
  const before = structuredClone(receipt),
    shown = evidenceText(receipt, { timeZone: "America/Chicago" });
  assert.match(
    shown,
    /Known At: 2025-12-31 18:30:00\.1234567 UTC-06:00 · America\/Chicago/,
  );
  assert.match(shown, /2026-01-01/);
  assert.match(shown, /Payment At: 2026-02-01T00:00:00Z/);
  assert.match(shown, /knownAt: 2026-01-01T00:30:00\.1234567Z/);
  assert.match(shown, /Evidence: 2026-01-01T00:30:00\.1234567Z/);
  assert.equal(
    evidenceText(receipt, { timeZone: "America/Chicago", exactValues: true }),
    evidenceText(receipt, { exactValues: true }),
  );
  assert.deepEqual(receipt, before);
});

test("receipts have readable field labels and classifications without changing their data", async () => {
  const { evidenceText } = await import("../dist/evidence-display.js");
  const receipt = {
      paymentDate: "2031-11-05",
      quantityState: "Forecast",
      coverage: "HoldingValue",
      presentValue: { numerator: "9007199254740993000001", denominator: "7" },
      priceUnit: "USD / MWh",
      expression: "@north_hub + E_A",
      body: "Use north_hub exactly",
      references: [
        "00000000-0000-0000-0000-000000000001",
        "00000000-0000-0000-0000-000000000002",
      ],
    },
    before = structuredClone(receipt);
  const text = evidenceText(receipt);
  assert.match(text, /Payment Date: 2031-11-05/);
  assert.match(text, /Quantity State: Forecast/);
  for (const value of [
    "9007199254740993000001",
    "Denominator: 7",
    "USD / MWh",
    "@north_hub + E_A",
    "Use north_hub exactly",
    ...receipt.references,
  ])
    assert.ok(text.includes(value), value);
  assert.doesNotMatch(text, /"paymentDate"|"quantityState"|\{/);
  assert.deepEqual(receipt, before);
});

test("approval details retain every exact scalar and dictionary key, including distinct references", async () => {
  const { evidenceText } = await import("../dist/evidence-display.js");
  const body = {
    kind: "fixed_floating",
    parameters: {
      E_A: "MODEL_2",
      E_B: "America/New_York",
      state: "outcome_unknown",
      id: "exact_first",
      ID: "exact_second",
    },
    code: "north_hub",
    enabled: false,
    amount: null,
  };
  const text = evidenceText(body, { exactValues: true });
  for (const value of [
    "fixed_floating",
    '"E_A": "MODEL_2"',
    '"E_B": "America/New_York"',
    '"state": "outcome_unknown"',
    '"id": "exact_first"',
    '"ID": "exact_second"',
    "north_hub",
    "Enabled: No",
    "Amount: Not specified",
  ])
    assert.ok(text.includes(value), value);
  assert.ok(text.indexOf("E_A") < text.indexOf("E_B"));
});

test("unknown classifications and ambiguous scalar or container types stay distinguishable", async () => {
  const { evidenceText } = await import("../dist/evidence-display.js");
  assert.match(
    evidenceText({ kind: "custom_kind", rule: "E_A" }),
    /custom_kind/,
  );
  assert.match(evidenceText({ kind: "custom_kind", rule: "E_A" }), /E_A/);
  const text = evidenceText(
    {
      body: { id: "first", ID: "second" },
      items: [false, "No", null, "Not specified", [], {}],
    },
    { exactValues: true },
  );
  assert.match(text, /ID: "first"/);
  assert.match(text, /"ID": "second"/);
  for (const value of [
    "No",
    '"No"',
    "Not specified",
    '"Not specified"',
    "(list): No items",
    "(record): No fields",
  ])
    assert.ok(text.includes(value), value);
});

test("an exact review cannot confuse a field key with nested structure or a decorated label", async () => {
  const { evidenceText } = await import("../dist/evidence-display.js");
  const exact = { exactValues: true };
  assert.notEqual(
    evidenceText({ body: { foo: { bar: "x" } } }, exact),
    evidenceText({ body: { "foo (record):\n      bar": "x" } }, exact),
  );
  const text = evidenceText(
    { body: { id: "first", ID: "second", 'ID ("id")': "third" } },
    exact,
  );
  const labels = text
    .split("\n")
    .filter((l) => /first|second|third/.test(l))
    .map((l) => l.slice(0, l.lastIndexOf(":")));
  assert.equal(new Set(labels).size, 3);
});

test("known retained membership roles are readable while approvals keep exact role values", async () => {
  const { evidenceText } = await import("../dist/evidence-display.js");
  const original = {
      memberships: [
        {
          role: "fixed_charge",
          coefficient: "-1",
          side: {
            quantity: { slots: [{ role: "energy_delivery", ordinal: 0 }] },
          },
        },
      ],
    },
    before = structuredClone(original);
  assert.match(evidenceText(original), /Role: Fixed Charge/);
  assert.match(evidenceText(original), /Role: Energy Delivery/);
  assert.match(
    evidenceText(original, { exactValues: true }),
    /Role: "fixed_charge"/,
  );
  assert.deepEqual(original, before);
});
