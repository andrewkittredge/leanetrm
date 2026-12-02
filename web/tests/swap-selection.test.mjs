import test from "node:test";
import assert from "node:assert/strict";
import {
  quantityChoice,
  deliveryChoices,
  filterSwapIndices,
} from "../dist/swap-selection.js";
import { linkedValue } from "../dist/choice-selection.js";
test("linked selectors preserve an offered choice and fill only an unambiguous replacement", () => {
  assert.equal(linkedValue(["a", "b"], "b"), "b");
  assert.equal(linkedValue(["a", "b"], "old"), "");
  assert.equal(linkedValue(["a"], "old"), "a");
  assert.equal(linkedValue([], "old"), "");
});
test("quantity selection uses the exact offered canonical specification, not list order", () => {
  const choices = [
    { specification: { code: "kwh", revision: "a" } },
    { specification: { code: "mwh", revision: "a" } },
  ];
  assert.equal(
    quantityChoice(choices, "mwh"),
    JSON.stringify(choices[1].specification),
  );
  assert.equal(
    quantityChoice(choices, "mwh", JSON.stringify(choices[0].specification)),
    JSON.stringify(choices[0].specification),
  );
  assert.equal(
    quantityChoice(
      [...choices, { specification: { code: "mwh", revision: "b" } }],
      "mwh",
    ),
    "",
  );
});
test("delivery choices preserve the backend sampling, averaging and exact period pairing", () => {
  const periods = [
    {
      resetFrequency: "daily",
      averagingMethod: "arithmetic",
      deliveryFrom: "2026-01-01",
      deliveryTo: "2026-02-01",
    },
    {
      resetFrequency: "daily",
      averagingMethod: "observation_arithmetic",
      deliveryFrom: "2026-03-01",
      deliveryTo: "2026-04-01",
    },
  ];
  assert.deepEqual(deliveryChoices(periods, "daily", "arithmetic"), {
    starts: ["2026-01-01"],
    ends: [],
  });
  assert.deepEqual(
    deliveryChoices(periods, "daily", "observation_arithmetic", "2026-03-01"),
    { starts: ["2026-03-01"], ends: ["2026-04-01"] },
  );
  assert.deepEqual(
    deliveryChoices(periods, "daily", "arithmetic", "2026-03-01").ends,
    [],
  );
});
test("index text filtering stays within commodity and exact revision", () => {
  const rows = [
    {
      commodity: "power",
      index: "north_hub",
      curve: "daily_north",
      definitionRevisionId: "a",
    },
    {
      commodity: "gas",
      index: "north_hub",
      curve: "daily_north",
      definitionRevisionId: "b",
    },
  ];
  assert.deepEqual(filterSwapIndices(rows, "power", "NORTH HUB", "a"), [
    rows[0],
  ]);
  assert.deepEqual(filterSwapIndices(rows, "power", "", "b"), []);
});

test("reference choices belong to one explicitly selected backend market", async () => {
  const { marketReferenceChoices } = await import("../dist/swap-selection.js");
  const a = { definitionRevisionId: "old", paymentCalendars: ["old-calendar"] },
    b = { definitionRevisionId: "demo", paymentCalendars: ["demo-calendar"] };
  assert.equal(marketReferenceChoices([a, b], "old"), a);
  assert.equal(marketReferenceChoices([a, b], "demo"), b);
  assert.throws(() => marketReferenceChoices([a, b], "missing"), /Reload/);
  assert.throws(() => marketReferenceChoices([a, a], "old"), /Reload/);
  assert.equal(marketReferenceChoices([a, b]), undefined);
});

test("index discovery searches authored names without merging equal labels or crossing revision boundaries", () => {
  const rows = [
    {
      commodity: "gas",
      index: "synthetic_a",
      indexName: "Regional daily assessment",
      curve: "curve_a",
      curveName: "Winter forward prices",
      definitionRevisionId: "a",
    },
    {
      commodity: "gas",
      index: "synthetic_b",
      indexName: "Regional daily assessment",
      curve: "curve_b",
      curveName: "Summer forward prices",
      definitionRevisionId: "a",
    },
    {
      commodity: "gas",
      index: "synthetic_a",
      indexName: "Regional daily assessment",
      curve: "curve_a",
      curveName: "Winter forward prices",
      definitionRevisionId: "b",
    },
  ];
  assert.deepEqual(
    filterSwapIndices(rows, "gas", "regional daily", "a"),
    rows.slice(0, 2),
  );
  assert.deepEqual(filterSwapIndices(rows, "gas", "Winter forward", "a"), [
    rows[0],
  ]);
  assert.deepEqual(filterSwapIndices(rows, "gas", "synthetic_b", "a"), [
    rows[1],
  ]);
});
