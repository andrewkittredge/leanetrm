import test from "node:test";
import assert from "node:assert/strict";
import { gasOperationTimeBound } from "../dist/gas-daily-quantities.js";

test("gasOperationTimeBound surfaces the exact selected As of close timestamp in the user zone", () => {
  const bound = gasOperationTimeBound("2021-01-15T16:00:00Z", "UTC");
  assert.match(
    bound,
    /Must be at or before the selected As of close \(.*Jan 15, 2021.*, UTC\)\./,
  );
});

test("gasOperationTimeBound falls back cleanly when asOf is absent", () => {
  assert.equal(
    gasOperationTimeBound(undefined, "America/Chicago"),
    " Must be at or before the selected As of market close.",
  );
});
