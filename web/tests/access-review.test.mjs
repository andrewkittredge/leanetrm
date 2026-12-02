import { test } from "node:test";
import assert from "node:assert/strict";
import {
  knownReviewRejection,
  releasesUncertain,
  reviewRows,
  reviewedMemberRows,
  reviewCsv,
} from "../dist/access-review.js";

const member = (name, login, roles, enabled = true) => ({
  id: "00000000-0000-4000-8000-00000000000" + login.length,
  login,
  name,
  kind: "human",
  enabled,
  version: 1,
  roles,
});
const review = {
  id: "11111111-1111-4111-8111-111111111111",
  at: "2026-03-01T14:05:09.123+00:00",
  reviewer: "Synthetic administrator",
  reviewerLogin: "synthetic_admin",
  note: "Quarterly review",
  accounts: 2,
  members: [
    member("Synthetic analyst", "synthetic_analyst", [
      "risk_analyst",
      "viewer",
    ]),
    member("Synthetic trader", "synthetic_trader", [], false),
  ],
};
const names = {
  role: (code) => ({ risk_analyst: "Risk analyst", viewer: "Viewer" })[code],
  kind: (code) => ({ human: "Human" })[code],
};

test("reviews list their instant in the chosen zone, reviewer, account count and note", () => {
  const [row] = reviewRows([review], "UTC");
  assert.match(row[0], /2026/);
  assert.deepEqual(row.slice(1), [
    "Synthetic administrator",
    "2",
    "Quarterly review",
  ]);
  assert.equal(reviewRows([{ ...review, reviewer: null }], "UTC")[0][1], "");
});
test("a review shows each confirmed account with its access and role names", () => {
  assert.deepEqual(reviewedMemberRows(review, names), [
    [
      "Synthetic analyst",
      "synthetic_analyst",
      "Human",
      "Active",
      "Risk analyst, Viewer",
    ],
    ["Synthetic trader", "synthetic_trader", "Human", "Suspended", "No roles"],
  ]);
});
test("the export keeps the exact instant, reviewer, logins and role codes, guarding spreadsheet formulas", () => {
  const csv = reviewCsv({ ...review, note: '=HYPERLINK("x")' });
  assert.match(csv, /"Confirmed at \(UTC\)","2026-03-01T14:05:09.123\+00:00"/);
  assert.match(csv, /"Confirmed by","Synthetic administrator"/);
  assert.match(csv, /"Reviewer login","synthetic_admin"/);
  assert.match(
    csv,
    /"Synthetic analyst","synthetic_analyst","human","Active","risk_analyst viewer"/,
  );
  assert.match(csv, /"'=HYPERLINK\(""x""\)"/);
});
test("only refusals that prove nothing was recorded release a confirmation", () => {
  for (const code of [
    "access_review_input",
    "access_review_stale",
    "access_review_conflict",
    "access_denied",
  ])
    assert.ok(knownReviewRejection(code), code);
  for (const code of [
    undefined,
    "request_failed",
    "preview_error",
    "administration_outcome_unknown",
  ])
    assert.ok(!knownReviewRejection(code), String(code));
});
test("input and staleness release even an uncertain confirmation; a conflict or denial does not prove the first attempt failed", () => {
  for (const code of ["access_review_input", "access_review_stale"])
    assert.ok(releasesUncertain(code), code);
  for (const code of [
    undefined,
    "access_review_conflict",
    "access_denied",
    "administration_outcome_unknown",
  ])
    assert.ok(!releasesUncertain(code), String(code));
});
