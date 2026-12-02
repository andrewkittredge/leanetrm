import test from "node:test";
import assert from "node:assert/strict";
import { retainedDays } from "../dist/gas-retained-days.js";

const kept = {
    instrumentId: "kept",
    coverageFrom: null,
    coverageTo: "2041-02-01",
  },
  latest = {
    instrumentId: "latest",
    coverageFrom: "2041-02-01",
    coverageTo: null,
  };

test("before a day is stated, every binding keeps its days until the effective day", () => {
  assert.deepEqual(
    retainedDays(
      [{ instrumentId: "only", coverageFrom: null, coverageTo: null }],
      "",
    ),
    [
      "All gas days of these terms · current terms, kept before the effective day",
    ],
  );
  assert.deepEqual(retainedDays([kept, latest], ""), [
    "Gas days before 2041-02-01 · earlier terms, kept before the effective day",
    "Gas days from 2041-02-01 · current terms, kept before the effective day",
  ]);
});

test("a stated day cuts the binding that holds it, and the new terms take the days from it", () => {
  assert.deepEqual(
    retainedDays(
      [{ instrumentId: "only", coverageFrom: null, coverageTo: null }],
      "2041-03-01",
    ),
    [
      "Gas days before 2041-03-01 · current terms, kept as booked",
      "Gas days from 2041-03-01 · the terms stated below",
    ],
  );
  assert.deepEqual(retainedDays([kept, latest], "2041-02-10"), [
    "Gas days before 2041-02-01 · earlier terms, kept as booked",
    "Gas days from 2041-02-01 to 2041-02-09 · current terms, kept as booked",
    "Gas days from 2041-02-10 · the terms stated below",
  ]);
  // A day inside earlier terms cuts them, and the later binding keeps no day.
  assert.deepEqual(retainedDays([kept, latest], "2041-01-20"), [
    "Gas days before 2041-01-20 · earlier terms, kept as booked",
    "Gas days from 2041-01-20 · the terms stated below",
  ]);
  // The day after a month's end is computed on the calendar.
  assert.deepEqual(
    retainedDays(
      [{ instrumentId: "a", coverageFrom: "2041-02-01", coverageTo: null }],
      "2041-03-01",
    )[0],
    "Gas days from 2041-02-01 to 2041-02-28 · current terms, kept as booked",
  );
});
