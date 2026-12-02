import test from "node:test";
import assert from "node:assert/strict";
import { apiRefusal } from "../dist/api-refusal.js";
import { PendingCommand } from "../dist/pending-command.js";
test("an unavailable crude publication clock explains the reference repair and retains refusal certainty", async () => {
  for (const status of [422, 500]) {
    const error = await apiRefusal(
      "crude/assessment/dates",
      new Response(JSON.stringify({ code: "clock_reference" }), { status }),
      true,
    );
    assert.match(error.message, /published clock rules/);
    assert.match(error.message, /reference revision/);
    assert.equal(error.code, status === 422 ? "clock_reference" : undefined);
  }
});
test("a coded server failure cannot become a definite booking rejection", async () => {
  const pending = new PendingCommand((code) => code === "lng_input");
  pending.begin("lng/book", { quantity: "980" }, () => "original");
  const before = pending.sending();
  const error = await apiRefusal(
    "lng/book",
    new Response(
      JSON.stringify({
        code: "lng_input",
        message: "Synthetic server failure",
      }),
      { status: 500 },
    ),
    false,
  );
  pending.failed(error.code, before);
  assert.equal(pending.command?.operationId, "original");
  assert.equal(pending.command?.uncertain, true);
});
test("a known first 4xx refusal permits editing while an uncertain retry remains retained", async () => {
  const error = await apiRefusal(
    "lng/book",
    new Response(
      JSON.stringify({
        code: "lng_input",
        message: "Choose compatible exact terms",
      }),
      { status: 422 },
    ),
    false,
  );
  const pending = new PendingCommand((code) => code === "lng_input");
  pending.begin("lng/book", {}, () => "first");
  pending.failed(error.code, pending.sending());
  assert.equal(pending.command, undefined);
  pending.begin("lng/book", {}, () => "unknown");
  pending.sending();
  pending.failed(error.code, pending.sending());
  assert.equal(pending.command.operationId, "unknown");
});
test("missing market data is not blamed on a curve, since a discount rate can be what is missing", async () => {
  const error = await apiRefusal(
    "swaps/price",
    new Response(
      JSON.stringify({
        code: "missing_observation",
        message: "A selected rate sample is missing.",
      }),
      { status: 422 },
    ),
    false,
  );
  assert.equal(error.code, "missing_observation");
  assert.doesNotMatch(error.message, /for this curve/);
  assert.match(error.message, /price or discount rate/);
});

test("a curve outside the selected close points to the shared calendar without changing its refusal code", async () => {
  const error = await apiRefusal(
    "evaluate",
    new Response(
      JSON.stringify({
        code: "curve_not_selected",
        message: "The selected inputs do not declare this curve as a root.",
      }),
      { status: 422 },
    ),
    false,
  );
  assert.equal(error.code, "curve_not_selected");
  assert.equal(
    error.message,
    "This curve is not covered by the selected close. Choose an available calendar date.",
  );
});

test("PPA refusal prose omits machine codes without changing definite or uncertain outcomes", async () => {
  const details = {
    code: "ppa_definition_revision",
    message: "Choose market data for the booked terms.",
    affectedBindings: [
      { tradeId: "saved-trade", reasons: ["ppa_definition_revision"] },
    ],
  };
  for (const status of [400, 500]) {
    const result = await apiRefusal(
      "ppa/preview",
      new Response(JSON.stringify(details), {
        status,
        headers: { "Content-Type": "application/json" },
      }),
      true,
    );
    assert.doesNotMatch(
      result.message,
      /ppa_definition_revision|\{"|affectedBindings/,
    );
    assert.match(
      result.message,
      /The selected market data does not match every trade/,
    );
    assert.doesNotMatch(
      result.message,
      /no .*change|nothing .*changed|no .*mutation/i,
    );
    assert.equal(result.code, status >= 500 ? undefined : details.code);
    assert.equal(result.status, status);
    assert.deepEqual(result.details, details);
  }
});
