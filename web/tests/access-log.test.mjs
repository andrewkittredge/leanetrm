import { test } from "node:test";
import assert from "node:assert/strict";
import {
  accessLogEvent,
  accessLogRows,
  accessLogCsv,
  dayAfter,
} from "../dist/access-log.js";

const signIn = (action, accepted = true) => ({
  at: "2026-03-01T14:05:09.123+00:00",
  source: "sign_in",
  entry: "00000000000000000007",
  action,
  accepted,
  person: "Synthetic analyst",
  login: "synthetic_analyst",
  actor: "Synthetic analyst",
  before: null,
  after: null,
});
test("sign-in events are named", () => {
  assert.equal(accessLogEvent(signIn("login")), "Signed in with password");
  assert.equal(accessLogEvent(signIn("logout")), "Signed out");
  assert.equal(accessLogEvent(signIn("reset")), "Password reset");
  assert.equal(
    accessLogEvent(signIn("disabled")),
    "Access suspended and sessions ended",
  );
  // A code the page does not know is shown as sent, not guessed.
  assert.equal(accessLogEvent(signIn("unforeseen_event")), "unforeseen_event");
});
test("account changes reuse the administration description", () => {
  const before = { name: "Synthetic", enabled: true, roles: ["viewer"] },
    after = { ...before, enabled: false };
  assert.equal(
    accessLogEvent({
      ...signIn("update"),
      source: "access_change",
      before,
      after,
    }),
    "Access suspended",
  );
  assert.equal(
    accessLogEvent({
      ...signIn("create"),
      source: "access_change",
      before: null,
      after,
    }),
    "Account created",
  );
});
test("a read of the log names its period", () => {
  assert.equal(
    accessLogEvent({
      ...signIn("read"),
      source: "log_read",
      period: { zone: "UTC", from: "2026-03-01", to: "2026-03-08" },
    }),
    "Read the access log from 2026-03-01 until 2026-03-08 (UTC)",
  );
});
test("rows show the instant in the chosen zone and the outcome", () => {
  const [row] = accessLogRows([signIn("login", false)], "UTC");
  assert.equal(row[3], "Signed in with password");
  assert.equal(row[4], "Refused");
  assert.match(row[0], /2026/);
  const [suspended] = accessLogRows(
    [{ ...signIn("disabled"), actor: null }],
    "UTC",
  );
  assert.equal(suspended[3], "Access suspended and sessions ended");
  assert.equal(suspended[5], "");
});
test("the export names its period and keeps exact UTC instants, guarding spreadsheet formulas", () => {
  const csv = accessLogCsv(
    {
      zone: "America/Chicago",
      from: "2026-03-01",
      to: "2026-03-02",
      utcFrom: "2026-03-01T06:00:00+00:00",
      utcTo: "2026-03-02T06:00:00+00:00",
    },
    [{ ...signIn("login"), person: '=HYPERLINK("x")' }],
    "2026-03-01",
  );
  assert.match(csv, /"Time zone","America\/Chicago"/);
  assert.match(csv, /"Last day","2026-03-01"/);
  assert.match(
    csv,
    /"2026-03-01T14:05:09.123\+00:00","sign_in","00000000000000000007"/,
  );
  assert.match(csv, /"'=HYPERLINK\(""x""\)"/);
});
test("the period ends at the start of the day after the last day, across month and leap-day ends", () => {
  assert.equal(dayAfter("2026-03-31"), "2026-04-01");
  assert.equal(dayAfter("2028-02-28"), "2028-02-29");
  assert.equal(dayAfter("2026-12-31"), "2027-01-01");
  assert.throws(() => dayAfter(""), /last day/);
});
