import test from "node:test";
import assert from "node:assert/strict";
import { schedulePivotTable } from "../dist/schedule-pivot-model.js";
import {
  facilityDirectoryRows,
  facilityVersionKey,
} from "../dist/operating-facility-insight.js";
import { lngInstrumentSections } from "../dist/lng-trade-view.js";

test("equal facility names stay distinguishable and keep their labels when reordered", () => {
  const catalog = {
    locations: [
      { code: "location_a", label: "Shared_facility" },
      { code: "location_b", label: "Shared Facility" },
    ],
    kinds: [{ code: "battery", label: "Battery" }],
    clocks: [{ code: "utc", label: "UTC" }],
  };
  const versions = ["a", "b"].map((id) => ({
    id,
    version: 1,
    effectiveFrom: "2031-01-01T00:00:00Z",
    effectiveTo: "2032-01-01T00:00:00Z",
    terms: {
      facilityCode: "location_" + id,
      kind: "battery",
      clockCode: "utc",
      intervalMinutes: 60,
    },
  }));
  const before = structuredClone(versions),
    rows = facilityDirectoryRows(versions, catalog),
    reverse = facilityDirectoryRows([...versions].reverse(), catalog);
  assert.deepEqual(
    rows.map((r) => r[0]),
    ["Choice 1 · Shared Facility", "Choice 2 · Shared Facility"],
  );
  assert.deepEqual(
    reverse.map((r) => r[0]),
    [rows[1][0], rows[0][0]],
  );
  assert.deepEqual(versions, before);
  assert.deepEqual(versions.map(facilityVersionKey), ["a/1", "b/1"]);
});

test("retained LNG cash terms use the authoring captions without changing policies or fee amounts", () => {
  const cash = {
    billableStage: "discharge",
    titleClause: "load",
    riskClause: "discharge",
    quantityPolicy: "full_cargo_certified_energy_v1",
    duePolicy: "explicit_due_instant_v1",
    correctionDuePolicy: "explicit_per_determination_v1",
    roundingPolicy: "currency_minor_units_to_even_v1",
    fees: [
      {
        role: "freight",
        direction: "pay",
        amount: "20000.000000000001",
        basis: "fixed_per_cargo",
        stage: "load",
        paymentAt: "2031-02-01T00:00:00Z",
      },
    ],
  };
  const detail = {
    head: {
      request: {
        profile: "fixed_certified_cargo_cash_v1",
        certifiedCash: cash,
        loadFrom: "2031-01-01T00:00:00Z",
        loadTo: "2031-01-02T00:00:00Z",
        dischargeFrom: "2031-01-10T00:00:00Z",
        dischargeTo: "2031-01-11T00:00:00Z",
        quantity: "10",
        quantityCode: "mass",
        quantityUnit: "t",
        conversionCode: null,
        direction: "receive",
        considerationDirection: "pay",
        fixedPrice: "10",
        paymentAt: "2031-02-01T00:00:00Z",
      },
      energy_quantity: "500",
    },
    physical: { unit: "MMBtu", input_unit: "t" },
  };
  const before = structuredClone(detail),
    rows = Object.fromEntries(
      lngInstrumentSections(detail, "UTC").find(
        (s) => s.title === "Certified cash contract",
      ).rows,
    );
  assert.equal(rows["Billable certificate"], "Discharge certificate");
  assert.equal(rows["Title clause"], "At load");
  assert.equal(rows["Risk clause"], "At discharge");
  assert.equal(rows["Quantity policy"], "Full cargo certified gross energy");
  assert.equal(rows["Initial due policy"], "Explicit booked due instant");
  assert.equal(
    rows["Correction due policy"],
    "Explicit due instant for each correction",
  );
  assert.equal(rows.Rounding, "Currency minor units · ties to even");
  assert.match(
    rows.Freight,
    /Pay 20000\.000000000001 · Fixed amount per cargo · Load certificate/,
  );
  assert.deepEqual(detail, before);
});

test("pivot row and column names are readable while exact keys and unit symbols remain intact", () => {
  const result = {
    spec: {
      convention: "schedule_row_totals_v1",
      groupBy: ["pipeline", "point"],
      measures: ["contracted"],
    },
    rows: 1,
    groups: [
      {
        dimensions: {
          pipeline: { key: "pipeline_exact_key", label: "Northern_network" },
          point: { key: "point_exact_key", label: "Delivery_point" },
        },
        kind: "Delivery",
        quantitySpecification: { code: "energy" },
        quantityReferenceKind: "quantity",
        currency: null,
        quantityLabel: "E_A",
        currencyLabel: null,
        rows: 1,
        values: { contracted: { value: "12.125", reason: null } },
      },
    ],
  };
  const before = structuredClone(result),
    table = schedulePivotTable(
      result,
      ["point"],
      [
        ["pipeline", "Pipeline"],
        ["point", "Point"],
        ["contracted", "Contracted"],
      ],
    );
  assert.equal(table.rows[0][0], "Northern Network");
  assert.equal(table.rows[0][2], "E_A");
  assert.ok(table.headers.includes("Delivery Point · Contracted"));
  assert.equal(table.rows[0].at(-1), "12.125");
  assert.ok(table.rowKeys[0].includes("pipeline_exact_key"));
  assert.ok(table.keys.at(-1).includes("point_exact_key"));
  assert.deepEqual(result, before);
});

test("equal pivot names keep stable distinct labels across reordered exact reference groups", () => {
  const group = (id) => ({
    dimensions: {
      pipeline: { key: "pipeline_" + id, label: "Shared pipeline" },
      point: { key: "point_" + id, label: "Shared point" },
    },
    kind: "Delivery",
    quantitySpecification: { code: "energy" },
    quantityReferenceKind: "quantity",
    currency: null,
    quantityLabel: "E_A",
    currencyLabel: null,
    rows: 1,
    values: { contracted: { value: id === "a" ? "2" : "3", reason: null } },
  });
  const result = {
      spec: {
        convention: "schedule_row_totals_v1",
        groupBy: ["pipeline", "point"],
        measures: ["contracted"],
      },
      rows: 2,
      groups: [group("a"), group("b")],
    },
    before = structuredClone(result);
  const choices = [
      ["pipeline", "Pipeline"],
      ["point", "Point"],
      ["contracted", "Contracted"],
    ],
    first = schedulePivotTable(result, ["point"], choices),
    second = schedulePivotTable(
      { ...result, groups: [...result.groups].reverse() },
      ["point"],
      choices,
    );
  assert.deepEqual(
    first.rows.map((r) => r[0]),
    ["Choice 1 · Shared pipeline", "Choice 2 · Shared pipeline"],
  );
  assert.deepEqual(first.headers.slice(-2), [
    "Choice 1 · Shared point · Contracted",
    "Choice 2 · Shared point · Contracted",
  ]);
  assert.deepEqual(first.headers, second.headers);
  assert.deepEqual(
    Object.fromEntries(first.rowKeys.map((k, i) => [k, first.rows[i]])),
    Object.fromEntries(second.rowKeys.map((k, i) => [k, second.rows[i]])),
  );
  assert.deepEqual(result, before);
});
