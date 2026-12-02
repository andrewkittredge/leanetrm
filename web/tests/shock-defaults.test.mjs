import test from "node:test";
import assert from "node:assert/strict";
import { shockDefaultText, shockDefaultValue } from "../dist/shock-defaults.js";

// D502: the fields state a default by its basis and that basis's own field; the backend checks its range.
test("a default is stated by its basis and only that basis's field", () => {
  assert.deepEqual(shockDefaultValue("absolute", " 0.05 ", "7", false), {
    basis: "absolute",
    amount: "0.05",
    ticks: null,
  });
  assert.deepEqual(shockDefaultValue("trading_ticks", "0.05", " 3 ", false), {
    basis: "trading_ticks",
    amount: null,
    ticks: 3,
  });
});

test("nothing is stated on the person's behalf: a missing basis or value is refused by name", () => {
  assert.throws(() => shockDefaultValue("", "0.05", "", false), {
    message: "Choose how the curve's default price shock is stated.",
  });
  assert.throws(
    () => shockDefaultValue("absolute", "  ", "", false),
    /default shock amount/,
  );
  assert.throws(
    () => shockDefaultValue("trading_ticks", "", "1.5", false),
    /whole number of trading ticks/,
  );
  assert.throws(
    () => shockDefaultValue("trading_ticks", "", "", false),
    /whole number of trading ticks/,
  );
});

test("a custom curve's output has no trading tick, so ticks are refused for it", () => {
  assert.throws(
    () => shockDefaultValue("trading_ticks", "", "2", true),
    /no trading tick/,
  );
  assert.deepEqual(shockDefaultValue("absolute", "0.01", "", true), {
    basis: "absolute",
    amount: "0.01",
    ticks: null,
  });
});

test("a default reads as its size in the curve's own terms", () => {
  assert.equal(
    shockDefaultText({ basis: "absolute", amount: "0.25", ticks: null }),
    "±0.25 in the curve's price unit",
  );
  assert.equal(
    shockDefaultText({ basis: "trading_ticks", amount: null, ticks: 1 }),
    "±1 trading tick",
  );
  assert.equal(
    shockDefaultText({ basis: "trading_ticks", amount: null, ticks: 4 }),
    "±4 trading ticks",
  );
});
