import test from "node:test";
import assert from "node:assert/strict";
import {
  friendly,
  displayName,
  referenceName,
  curveName,
  setCurveNames,
  publicText,
} from "../dist/market-view.js";
import { referenceCalendarChoices } from "../dist/side-calendar.js";

test("equal readable choices remain distinguishable without changing their values", async () => {
  const { distinctChoices } = await import("../dist/market-view.js");
  const rows = [
      { value: "second-reference", label: "Synthetic party · revision 1" },
      { value: "first-reference", label: "Synthetic party · revision 1" },
    ],
    before = structuredClone(rows);
  const shown = distinctChoices(rows),
    reverse = distinctChoices([...rows].reverse());
  assert.notEqual(shown[0].label, shown[1].label);
  assert.equal(shown[0].label, reverse[1].label);
  assert.deepEqual(
    shown.map((r) => r.value),
    rows.map((r) => r.value),
  );
  assert.deepEqual(rows, before);
});

test("business labels separate technical words while retaining abbreviations and explicit versions", () => {
  for (const [code, label] of [
    ["cancellation_requested", "Cancellation requested"],
    ["outcome_unknown", "Outcome not confirmed"],
    ["not_configured", "Not configured"],
    ["HoldingValue", "Holding value"],
    ["UnpaidCashPresentValue", "Unpaid cash present value"],
    ["ppa_delivery", "PPA Delivery"],
    ["gas_to_power_v2", "Gas To Power · Version 2"],
    ["rec_inventory", "REC Inventory"],
    ["ppa_MWh_value", "PPA MWh Value"],
    ["ng_f27", "Ng F27"],
    ["p325", "P325"],
    ["openai_responses_v1", "OpenAI Responses · Version 1"],
    ["xai_responses_v1", "xAI Responses · Version 1"],
  ])
    assert.equal(friendly(code), label, code);
});

test("saved identifier-like names are readable without choosing or changing a reference", () => {
  const input = { code: "gas_index_7", name: "north_hub_daily" };
  assert.equal(referenceName(input.name, input.code), "North Hub Daily");
  assert.equal(
    referenceName("North Hub day-ahead", input.code),
    "North Hub day-ahead",
  );
  assert.deepEqual(input, { code: "gas_index_7", name: "north_hub_daily" });
  setCurveNames([{ code: "exact_curve_code", name: "north_hub_curve" }]);
  assert.equal(curveName("exact_curve_code"), "North Hub Curve");
  assert.throws(() => curveName("missing_curve"), /missing or inconsistent/);
  setCurveNames([]);
});

test("free text, exact unit symbols, model identifiers and expressions are not globally rewritten", () => {
  for (const value of [
    "E_A",
    "USD / MWh",
    "MODEL_2",
    "https://example.invalid/source_one",
    "hello_world@example.invalid",
    "@north_hub + 2",
    "9007199254740993000001/7",
  ])
    assert.equal(publicText(value), value);
});

test("calendar labels are readable while every exact reference and option value is preserved", () => {
  const reference = {
    revision: {
      catalogId: "00000000-0000-0000-0000-000000000001",
      revisionId: "00000000-0000-0000-0000-000000000002",
    },
    code: "all_days",
  };
  const rows = [
      {
        reference,
        code: "all_days",
        coverageFrom: "2026-01-01",
        coverageTo: "2027-01-01",
      },
    ],
    before = structuredClone(rows);
  const [choice] = referenceCalendarChoices(rows);
  assert.equal(choice.label, "All Days");
  assert.equal(
    choice.value,
    JSON.stringify([
      reference.revision.catalogId,
      reference.revision.revisionId,
      reference.code,
    ]),
  );
  assert.deepEqual(rows, before);
  assert.deepEqual(choice.reference, reference);
});

test("identifier labels retain conventional unit and currency spelling and exact time-zone names", () => {
  for (const [value, label] of [
    ["MWh", "MWh"],
    ["MMBtu", "MMBtu"],
    ["USD", "USD"],
    ["EUR", "EUR"],
    ["America/New_York", "America/New_York"],
    ["123", "123"],
  ])
    assert.equal(friendly(value), label);
});

test("calendar labels use actual publication facts and keep otherwise identical choices distinct", async () => {
  const { calendarChoiceLabels } = await import("../dist/side-calendar.js");
  const make = (id, knownFrom) => ({
    value: id,
    label: "All Days",
    reference: {
      revision: {
        catalogId: "00000000-0000-0000-0000-000000000001",
        revisionId: id,
      },
      code: "all_days",
    },
    coverageFrom: "2026-01-01",
    coverageTo: "2027-01-01",
    publication: {
      knownFrom,
      eventOrder: 2,
      catalogId: "00000000-0000-0000-0000-000000000001",
    },
  });
  const a = make(
      "00000000-0000-0000-0000-000000000002",
      "2026-01-01T12:00:00.000001Z",
    ),
    b = make(
      "00000000-0000-0000-0000-000000000003",
      "2026-01-01T12:00:00.000002Z",
    );
  const first = calendarChoiceLabels([a, b], "UTC");
  assert.notEqual(first.get(a.value), first.get(b.value));
  assert.match(first.get(a.value), /000001/);
  assert.match(first.get(b.value), /000002/);
  const c = { ...b, publication: { ...a.publication } },
    collision = calendarChoiceLabels([a, c], "UTC"),
    reverse = calendarChoiceLabels([c, a], "UTC");
  assert.notEqual(collision.get(a.value), collision.get(c.value));
  assert.equal(collision.get(a.value), reverse.get(a.value));
  for (const label of collision.values()) {
    assert.match(label, /Choice/);
    assert.doesNotMatch(label, /version [12]|00000000-|all_days/i);
  }
  assert.equal(a.reference.revision.revisionId, a.value);
});

test("choice labels never collide with authored names that resemble generated labels", async () => {
  const { distinctChoices } = await import("../dist/market-view.js");
  const rows = [
    { value: "a", label: "Shared" },
    { value: "b", label: "Shared" },
    { value: "c", label: "Choice 1 · Shared" },
    { value: "d", label: "Shared · Choice 1" },
  ];
  const shown = distinctChoices(rows),
    reversed = new Map(
      distinctChoices([...rows].reverse()).map((r) => [r.value, r.label]),
    );
  assert.equal(new Set(shown.map((r) => r.label)).size, 4);
  for (const row of shown) assert.equal(row.label, reversed.get(row.value));
});

test("names containing identifier words are readable while exact symbols and addresses remain intact", () => {
  assert.equal(
    displayName("Synthetic north_hub curve"),
    "Synthetic North Hub curve",
  );
  for (const name of [
    "USD/E_A",
    "America/New_York",
    "https://example.invalid/source_one",
    "hello_world@example.invalid",
  ])
    assert.equal(displayName(name), name);
});
