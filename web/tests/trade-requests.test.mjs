import test from "node:test";
import assert from "node:assert/strict";
import {
  knownTradeRejection,
  releasesRetained,
  retainedText,
  retryAllowed,
  tradeStatusPath,
} from "../dist/trade-requests.js";

test("only refusals that prove nothing was written release a retained booking or amendment", () => {
  for (const code of [
    "futures_input",
    "scheduled_quantity",
    "scheduled_swap_input",
    "scheduled_power",
    "swap_input",
    "trade_operation_conflict",
    "access_denied",
    "request_format",
    "request_too_large",
    "request_token",
  ])
    assert.equal(knownTradeRejection(code), true, code);
  for (const code of [
    undefined,
    "request_failed",
    "response_unknown",
    "futures_outcome_unknown",
    "swap_outcome_unknown",
  ])
    assert.equal(knownTradeRejection(code), false, String(code));
});

test("a request whose outcome is not known is named by what it is, so it can be told from another, and says what can be done about it", () => {
  assert.equal(
    retainedText({ label: "Swap amendment of TR-000016" }),
    "Swap amendment of TR-000016 · its outcome is not known. The identical request is retained: check its committed outcome or retry it before entering another booking.",
  );
  assert.equal(
    retainedText({ label: "New futures trade" }).startsWith(
      "New futures trade · ",
    ),
    true,
  );
  assert.equal(
    retainedText({}).startsWith("A trade request · "),
    true,
    "a request kept by an earlier visit that had no name still says what it is",
  );
});

test("retired settlement writers cannot retry; booking and amendment permissions remain independent", () => {
  const catalog = (canBook, canAmendTrades) => ({ canBook, canAmendTrades });
  for (const path of [
    "swaps/settlement/determine",
    "swaps/settlement/payment",
    "swaps/settlement/net",
  ])
    assert.equal(retryAllowed(path, catalog(true, true)), false, path);
  for (const path of ["futures/amend", "swaps/amend"]) {
    assert.equal(retryAllowed(path, catalog(false, true)), true, path);
    assert.equal(retryAllowed(path, catalog(true, false)), false, path);
  }
  for (const path of ["futures/book", "swaps/book"]) {
    assert.equal(retryAllowed(path, catalog(true, false)), true, path);
    assert.equal(retryAllowed(path, catalog(false, true)), false, path);
  }
  assert.equal(
    retryAllowed("swaps/book", undefined),
    false,
    "nothing is retried before a catalog says what the account may do",
  );
});

test("a refusal for good releases a retained request on a first send, and on a retry where the backend replays an earlier outcome before it refuses", () => {
  for (const path of [
    "swaps/settlement/determine",
    "swaps/settlement/payment",
    "swaps/settlement/net",
    "swaps/book",
    "swaps/amend",
  ]) {
    for (const code of [
      "settlement_version_conflict",
      "settlement_stale_preview",
      "swap_input",
      "request_format",
    ]) {
      assert.equal(
        releasesRetained(path, code, false),
        true,
        `${path} ${code}`,
      );
      assert.equal(
        releasesRetained(path, code, true),
        true,
        `${path} ${code} on a retry`,
      );
    }
    // A refusal of the caller rather than of the request says nothing of a retried original.
    for (const code of [
      "access_denied",
      "request_token",
      "historical_read_only",
    ])
      assert.equal(
        releasesRetained(path, code, true),
        false,
        `${path} ${code} on a retry`,
      );
    // Nor does an operation identity the backend holds for another actor or payload, which may be the original's own outcome.
    for (const code of [
      "trade_operation_conflict",
      "settlement_operation_conflict",
    ]) {
      assert.equal(
        releasesRetained(path, code, true),
        false,
        `${path} ${code} on a retry`,
      );
      assert.equal(
        releasesRetained(path, code, false),
        true,
        `${path} ${code}`,
      );
    }
  }
  // A futures booking or amendment is admitted before its earlier outcome is looked up, so a refused retry says nothing of the original.
  for (const path of ["futures/book", "futures/amend"])
    for (const code of [
      "futures_execution_policy",
      "futures_conflict",
      "access_denied",
    ]) {
      assert.equal(
        releasesRetained(path, code, false),
        true,
        `${path} ${code}`,
      );
      assert.equal(
        releasesRetained(path, code, true),
        false,
        `${path} ${code} on a retry`,
      );
    }
  for (const code of [undefined, "request_failed", "swap_outcome_unknown"])
    for (const retrying of [false, true])
      assert.equal(
        releasesRetained("swaps/book", code, retrying),
        false,
        String(code),
      );
});

test("crude receipt-to-cash commands share authorized lifecycle recovery without becoming bookings", async () => {
  const {
    isLifecycleCommand,
    tradeStatusPath,
    retryAllowed,
    releasesRetained,
  } = await import("../dist/trade-requests.js");
  const { restoreTradeRequest } = await import("../dist/pending-command.js");
  for (const path of [
    "crude/operations/allocation",
    "crude/operations/receipt",
    "crude/operations/dispatch",
    "crude/operations/invoice/issue",
    "crude/operations/payment",
  ]) {
    assert.equal(isLifecycleCommand(path), true);
    assert.equal(tradeStatusPath(path), "crude/operations/status");
    assert.equal(
      retryAllowed(path, { canBook: true, canAmendTrades: false }),
      false,
    );
    assert.equal(
      retryAllowed(path, { canBook: false, canAmendTrades: true }),
      true,
    );
    const command = {
      operationId: "original",
      path,
      body: { quantity: "0.125", titleTransferred: true },
      uncertain: true,
    };
    assert.deepEqual(restoreTradeRequest(command), command);
    assert.equal(releasesRetained(path, "access_denied", true), false);
    assert.equal(releasesRetained(path, "crude_conflict", true), false);
  }
  assert.equal(isLifecycleCommand("crude/operations/invoice/preview"), false);
  assert.equal(
    restoreTradeRequest({
      operationId: "original",
      path: "crude/operations/unknown",
      body: {},
    }),
    undefined,
  );
});
test("an uncertain crude operation survives reference or lifecycle admission refusal on retry", () => {
  for (const path of [
    "crude/operations/allocation",
    "crude/operations/receipt",
    "crude/operations/dispatch",
    "crude/operations/invoice/issue",
    "crude/operations/payment",
  ]) {
    for (const code of [
      "crude_lifecycle_trade",
      "crude_lifecycle_context",
      "crude_lifecycle_profile",
    ])
      assert.equal(releasesRetained(path, code, true), false);
    assert.equal(
      releasesRetained(path, "crude_lifecycle_profile", false),
      true,
    );
  }
});
test("invoice void and payment record reversal retain exact identities through reload and uncertain retry", async () => {
  const { isLifecycleCommand, tradeStatusPath, retryAllowed } =
    await import("../dist/trade-requests.js");
  const { restoreTradeRequest } = await import("../dist/pending-command.js");
  for (const path of [
    "crude/operations/payment/reverse",
    "crude/operations/invoice/void",
  ]) {
    const command = {
      operationId: "original-correction",
      path,
      body: {
        reversalPolicy: "crude_record_correction_v1",
        paymentId: "exact-record",
      },
      uncertain: true,
    };
    assert.deepEqual(restoreTradeRequest(command), command);
    assert.equal(isLifecycleCommand(path), true);
    assert.equal(tradeStatusPath(path), "crude/operations/status");
    assert.equal(
      retryAllowed(path, { canAmendTrades: true, canBook: false }),
      true,
    );
    assert.equal(
      retryAllowed(path, { canAmendTrades: false, canBook: true }),
      false,
    );
    assert.equal(releasesRetained(path, "crude_lifecycle_trade", true), false);
  }
});

test("manual service configuration and operation retries retain their distinct capabilities", () => {
  assert.equal(
    retryAllowed("gas/operations/configure", {
      canAmendTrades: false,
      canConfigureGasServices: true,
    }),
    true,
  );
  assert.equal(
    retryAllowed("gas/operations/configure", { canAmendTrades: true }),
    false,
  );
  assert.equal(
    retryAllowed("gas/operations/record", {
      canAmendTrades: true,
      canRecordGasOperations: true,
    }),
    true,
  );
  assert.equal(
    retryAllowed("gas/operations/record", { canAmendTrades: true }),
    false,
  );
  assert.equal(knownTradeRejection("gas_operations_conflict"), true);
  assert.equal(
    releasesRetained("gas/operations/record", "gas_operations_conflict", true),
    false,
  );
});

test("physical receipt recovery keeps a request unless its native outcome matches the requested operation and trade", async () => {
  const { requirePhysicalReceipt } = await import("../dist/trade-requests.js");
  const samples = [
    [
      {
        path: "gas/operations/configure",
        operationId: "op",
        body: { preview: { tradeId: "gas", kind: "service" } },
      },
      { operationId: "op", tradeId: "gas", kind: "service", id: "terms" },
    ],
    [
      {
        path: "gas/operations/record",
        operationId: "op",
        body: { preview: { tradeId: "gas", kind: "nomination" } },
      },
      { operationId: "op", tradeId: "gas", kind: "nomination", id: "request" },
    ],
    [
      {
        path: "gas/billing/determine",
        operationId: "op",
        body: { preview: { tradeId: "gas" } },
      },
      { operationId: "op", tradeId: "gas", determinationId: "cash" },
    ],
    [
      {
        path: "gas/bills/issue",
        operationId: "op",
        body: { preview: { tradeId: "gas" } },
      },
      { operationId: "op", tradeId: "gas", billId: "bill" },
    ],
    [
      {
        path: "gas/payments/record",
        operationId: "op",
        body: { tradeId: "gas", bindingId: "kept" },
      },
      {
        operationId: "op",
        tradeId: "gas",
        bindingId: "kept",
        paymentId: "cash",
        revision: 1,
      },
    ],
    [
      {
        path: "gas/quantities/record",
        operationId: "op",
        body: { tradeId: "gas", obligationId: "receipt" },
      },
      {
        operationId: "op",
        tradeId: "gas",
        obligationId: "receipt",
        revisionId: "daily",
        revision: 2,
      },
    ],
    [
      {
        path: "crude/operations/invoice/issue",
        operationId: "op",
        body: { tradeId: "crude" },
      },
      { operationId: "op", tradeId: "crude", eventId: "invoice", version: 2 },
    ],
  ];
  for (const [command, receipt] of samples) {
    assert.doesNotThrow(
      () => requirePhysicalReceipt(command, receipt),
      command.path,
    );
    for (const bad of [
      null,
      {},
      { found: true },
      { ...receipt, operationId: "different" },
      { ...receipt, tradeId: "different" },
      {
        ...receipt,
        id: undefined,
        revisionId: undefined,
        eventId: undefined,
        determinationId: undefined,
        billId: undefined,
        paymentId: undefined,
      },
    ])
      assert.throws(
        () => requirePhysicalReceipt(command, bad),
        /retained status/,
        command.path,
      );
  }
  assert.throws(
    () =>
      requirePhysicalReceipt(samples[0][0], {
        ...samples[0][1],
        kind: "nomination",
      }),
    /retained status/,
  );
  assert.throws(
    () =>
      requirePhysicalReceipt(samples[5][0], {
        ...samples[5][1],
        obligationId: "delivery",
      }),
    /retained status/,
  );
  // A payment receipt names the binding the payment settles: one of another binding is not this request's outcome.
  assert.throws(
    () =>
      requirePhysicalReceipt(samples[4][0], {
        ...samples[4][1],
        bindingId: "latest",
      }),
    /retained status/,
  );
});

test("a gas payment request is a lifecycle command with its own status, refusals and retry rule", async () => {
  const {
    isLifecycleCommand,
    tradeStatusPath,
    knownTradeRejection,
    releasesRetained,
  } = await import("../dist/trade-requests.js");
  assert.equal(isLifecycleCommand("gas/payments/record"), true);
  assert.equal(tradeStatusPath("gas/payments/record"), "gas/payments/status");
  assert.equal(knownTradeRejection("gas_payment_occurrence"), true);
  assert.equal(
    releasesRetained("gas/payments/record", "gas_payment_occurrence", false),
    true,
  );
  // A settled cash-out's payment is revised only through its settlement: that refusal proves nothing was written.
  assert.equal(knownTradeRejection("gas_settlement_conflict"), true);
  const { restoreTradeRequest } = await import("../dist/pending-command.js");
  assert.equal(
    restoreTradeRequest({
      path: "gas/payments/record",
      operationId: "op",
      body: { tradeId: "gas", bindingId: "kept" },
      label: "Gas payment",
    }).path,
    "gas/payments/record",
  );
});

test("a monthly gas bill request is a lifecycle command with its own status, refusals and retry rule", async () => {
  const {
    isLifecycleCommand,
    tradeStatusPath,
    knownTradeRejection,
    releasesRetained,
    retryAllowed,
  } = await import("../dist/trade-requests.js");
  assert.equal(isLifecycleCommand("gas/bills/issue"), true);
  assert.equal(tradeStatusPath("gas/bills/issue"), "gas/bills/status");
  assert.equal(knownTradeRejection("gas_bill_incomplete"), true);
  assert.equal(
    releasesRetained("gas/bills/issue", "gas_bill_incomplete", false),
    true,
  );
  // A refused retry says nothing of the original, whose outcome only its status recovers.
  assert.equal(
    releasesRetained("gas/bills/issue", "gas_bill_incomplete", true),
    false,
  );
  assert.equal(retryAllowed("gas/bills/issue", { canAmendTrades: true }), true);
  assert.equal(retryAllowed("gas/bills/issue", { canBook: true }), false);
  const { restoreTradeRequest } = await import("../dist/pending-command.js");
  assert.equal(
    restoreTradeRequest({
      path: "gas/bills/issue",
      operationId: "op",
      body: { preview: { tradeId: "gas" } },
      label: "Gas bill",
    }).path,
    "gas/bills/issue",
  );
});

test("certified LNG operations retain the reviewed cash identity and route recovery to LNG", () => {
  for (const kind of [
    "certificate",
    "determination",
    "document",
    "payment",
    "credit_application",
  ]) {
    const path = "lng/cash/" + kind;
    assert.equal(tradeStatusPath(path), "lng/cash/status");
    assert.equal(retryAllowed(path, { canAmendTrades: true }), true);
    assert.equal(releasesRetained(path, "lng_cash_context", false), true);
    assert.equal(releasesRetained(path, "lng_cash_conflict", true), false);
  }
});
