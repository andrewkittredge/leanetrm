import test from "node:test";
import assert from "node:assert/strict";
import {
  displayExactInstant,
  referenceLabel,
  weekendDays,
  clockLabel,
} from "../dist/market-view.js";
import { gasInstrumentSections } from "../dist/physical-instrument.js";
import { lngInstrumentSections } from "../dist/lng-trade-view.js";

test("whole-minute instants with transport precision have the same readable label", () => {
  for (const zone of ["UTC", "America/Chicago"])
    assert.equal(
      displayExactInstant("2027-07-01T00:00:00.0000000Z", zone),
      displayExactInstant("2027-07-01T00:00:00Z", zone),
    );
  assert.match(
    displayExactInstant("2027-07-01T00:00:00.0000001Z", "UTC"),
    /00:00:00\.0000001/,
  );
});

test("reference clock and calendar identifiers have readable separators", () => {
  assert.equal(
    referenceLabel({ code: "every_day.America_New_York" }),
    "Every Day · America New York",
  );
});

test("gas side names and exact reference names are presentation only", () => {
  const facts = {
    head: {},
    physical: [
      {
        slot: 0,
        pipeline_code: "pipe_a",
        pipeline_name: "Northern pipeline",
        zone_code: "zone_a",
        zone_name: "Northern zone",
        point_code: "point_a",
        point_name: "Delivery point A",
        product_code: "natural_gas",
        product_name: "Natural gas",
        unit: "MMBtu",
        currency: "USD",
        multiplier: "1",
        curve_name: "Regional gas",
      },
    ],
    components: [
      {
        slot: 0,
        code: "purchase_delivery",
        role: "physical",
        direction: 1,
        quantity_basis: "per_operating_day",
        delivery_from: "2027-01-01",
        delivery_to: "2027-02-01",
        independent_quantity: "1.000000000000000001",
      },
      {
        slot: 1,
        code: "purchase_payment",
        role: "consideration",
        direction: -1,
        source_slot: 0,
        stage: "delivery",
        price: "2.000000000000000001",
        payment_at: "2027-02-02T00:00:00Z",
      },
    ],
  };
  const before = structuredClone(facts),
    sections = gasInstrumentSections(facts);
  assert.equal(sections[0].title, "Purchase Delivery");
  assert.equal(sections[1].title, "Purchase Payment");
  assert.deepEqual(
    sections[0].rows.find((r) => r[0] === "Pipeline"),
    ["Pipeline", "Northern pipeline"],
  );
  assert.equal(
    sections[1].rows.find((r) => r[0] === "Quantity source")[1],
    "Purchase Delivery",
  );
  assert.doesNotMatch(
    JSON.stringify(sections),
    /purchase_|pipe_a|zone_a|point_a|natural_gas/,
  );
  assert.deepEqual(facts, before);
});

test("cargo overview uses the retained unit symbol and readable quantity and conversion labels", () => {
  const detail = {
    head: {
      energy_quantity: "3285579.640000",
      request: {
        loadFrom: "2027-01-01T00:00:00Z",
        loadTo: "2027-01-02T00:00:00Z",
        dischargeFrom: "2027-02-01T00:00:00Z",
        dischargeTo: "2027-02-02T00:00:00Z",
        quantity: "70000",
        quantityUnit: "metric_tonne",
        quantityCode: "lng_discharge_mass_tonne",
        conversionCode: "lng_mmbtu_per_tonne",
        direction: "receive",
        considerationDirection: "pay",
        paymentAt: "2027-02-03T00:00:00Z",
      },
    },
    physical: {
      input_unit: "t",
      unit: "MMBtu",
      currency: "USD",
      multiplier: "1",
    },
  };
  const before = structuredClone(detail),
    rows = Object.fromEntries(lngInstrumentSections(detail, "UTC")[1].rows);
  assert.equal(rows["Original quantity"], "70000 t");
  assert.equal(rows["Gross discharge energy"], "3285579.640000 MMBtu");
  assert.doesNotMatch(
    JSON.stringify(rows),
    /metric_tonne|lng_discharge_mass_tonne|lng_mmbtu_per_tonne/,
  );
  assert.deepEqual(detail, before);
});

test("calendar weekday flags show named days without changing their Monday-first meaning", () => {
  assert.equal(weekendDays(96), "Saturday, Sunday");
  assert.equal(weekendDays("0"), "None");
  for (const [bit, day] of [
    "Monday",
    "Tuesday",
    "Wednesday",
    "Thursday",
    "Friday",
    "Saturday",
    "Sunday",
  ].entries())
    assert.equal(weekendDays(2 ** bit), day);
  assert.equal(
    weekendDays(127),
    "Monday, Tuesday, Wednesday, Thursday, Friday, Saturday, Sunday",
  );
  for (const invalid of [
    null,
    undefined,
    false,
    true,
    "",
    -1,
    128,
    1.5,
    "unknown",
  ])
    assert.throws(() => weekendDays(invalid));
});

test("a clock label uses spaces while its exact IANA identifier is retained", () => {
  const clock = {
    code: "eastern_clock",
    kind: "iana",
    iana_zone: "America/New_York",
  };
  assert.equal(clockLabel(clock), "America/New York");
  assert.equal(clock.iana_zone, "America/New_York");
});
