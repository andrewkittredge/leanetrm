import test from "node:test";
import assert from "node:assert/strict";
import { requestRefusal, refusalParts } from "../dist/request-refusal.js";

const generic =
  "The app could not complete that request. Please refresh and try again.";

test("a refusal the page has no wording for shows the server's own explanation", () => {
  assert.equal(
    requestRefusal({
      code: "portfolio_context",
      message:
        "Select explicit books and a snapshot of the exact model and certified effective date.",
    }),
    "Select explicit books and a snapshot of the exact model and certified effective date.",
  );
});

test("a refusal without an explanation keeps the general advice", () => {
  assert.equal(requestRefusal({ code: "request_failed" }), generic);
  assert.equal(
    requestRefusal({ code: "preview_error", message: "  " }),
    generic,
  );
  assert.equal(requestRefusal({}), generic);
  // The server could not read what the page sent, so the page and the server disagree.
  assert.equal(
    requestRefusal({
      code: "request_format",
      message: "The request is incomplete or malformed.",
    }),
    generic,
  );
});

test("an incomplete scope names each affected trade once, grouped by why it was refused", () => {
  const text = requestRefusal({
    code: "pilot_close_inputs",
    message:
      "The complete selected scope contains unsupported or incompatible inputs; no partial report was admitted.",
    affectedBindings: [
      {
        tradeId: "080855b1-c98a-4dc8-a73b-dbaf7aa35de0",
        bindingId: "8b4f0069-d709-4265-9bd2-f24d7dfdb661",
        reason: "exact_bundle_whole_operation_v1",
      },
      {
        tradeId: "080855b1-c98a-4dc8-a73b-dbaf7aa35de0",
        bindingId: "11111111-d709-4265-9bd2-f24d7dfdb661",
        reason: "exact_bundle_whole_operation_v1",
      },
      {
        tradeId: "4045f650-79fe-4970-b8f8-1c705d02d1c0",
        bindingId: "c4b72f1f-6564-41dd-8d2f-c58b7b11f59b",
        reason: "exact_bundle_whole_operation_v1",
      },
      {
        tradeId: "6abf2a03-43a5-416c-aa17-098fa45830a2",
        bindingId: "cbba4072-76e2-42ab-813a-239645d5f996",
        reason: "missing_curve_view",
      },
    ],
  });
  assert.equal(
    text,
    [
      "The complete selected scope contains unsupported or incompatible inputs; no partial report was admitted.",
      "2 trades were booked under other reference or definition versions than the selected market data: 080855b1-c98a-4dc8-a73b-dbaf7aa35de0, 4045f650-79fe-4970-b8f8-1c705d02d1c0.",
      "1 trade needs a curve the selected market data omits: 6abf2a03-43a5-416c-aa17-098fa45830a2.",
      "Review the affected positions in the Blotter before choosing a different scope.",
    ].join("\n"),
  );
});

test("a PPA refusal retains an exact trade identifier when its readable reference is unavailable", () => {
  assert.equal(
    requestRefusal({
      code: "pilot_close_inputs",
      message: "No partial report was admitted.",
      affectedBindings: [
        {
          tradeId: "6abf2a03-43a5-416c-aa17-098fa45830a2",
          bindingId: "cbba4072-76e2-42ab-813a-239645d5f996",
          reason: "ppa_terms",
        },
      ],
    }),
    "No partial report was admitted.\n1 trade has PPA terms incompatible with the selected inputs: 6abf2a03-43a5-416c-aa17-098fa45830a2.\nReview the affected positions in the Blotter before choosing a different scope.",
  );
});

test("a refusal retains all mismatches and identifies trades from supplied references", () => {
  const text = requestRefusal({
    code: "ppa_definition_revision",
    message:
      "The complete selected scope requires incompatible exact revision pins; no valuation or mutation was performed.",
    affectedBindings: [
      null,
      {
        tradeId: "trade-a",
        tradeReference: "TR-000001",
        reason: "ppa_definition_revision",
        reasons: ["ppa_definition_revision", "ppa_reference_revision"],
      },
    ],
  });
  assert.match(text, /market-data version.*TR-000001/);
  assert.match(text, /reference-data version.*TR-000001/);
  assert.equal(text.match(/market-data version/g)?.length, 1);
  assert.doesNotMatch(text, /exact revision pins|ppa_definition_revision/);
});

test("a screen listing affected trades gets each trade once with every reason in words and no internal names", () => {
  assert.deepEqual(
    refusalParts({
      code: "ppa_definition_revision",
      message: "No valuation was performed.",
      scope: { scope: "books", selectedIds: ["book"] },
      affectedBindings: [
        null,
        {
          tradeId: "trade-a",
          tradeReference: "TR-000001",
          bindingId: "binding-1",
          reasons: ["ppa_definition_revision", "ppa_reference_revision"],
        },
        {
          tradeId: "trade-a",
          tradeReference: "TR-000001",
          bindingId: "binding-2",
          reason: "ppa_definition_revision",
        },
        { tradeId: "trade-b", bindingId: "binding-3", reason: "ppa_terms" },
      ],
    }),
    {
      message: "The selected market data does not match every trade.",
      trades: [
        [
          "TR-000001",
          "Uses a market-data version different from the selected prices; uses a reference-data version different from the selected inputs",
        ],
        ["trade-b", "Has PPA terms incompatible with the selected inputs"],
      ],
      advice:
        "Review the affected positions in the Blotter before choosing a different scope.",
    },
  );
  assert.deepEqual(refusalParts({ code: "ppa_scope", message: "Refused" }), {
    message: "Refused",
    trades: [],
    advice: "",
  });
});
