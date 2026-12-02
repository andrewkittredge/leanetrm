export const indexedCashFixture = () => ({
  context: {
    contextId: "synthetic-delivery-context",
    effectiveOn: "2032-03-14",
    knownAt: "2032-03-14T20:00:00Z",
  },
  at: "2032-03-14T23:59:59.999999Z",
  historical: false,
  state: {
    version: 8,
    canWrite: true,
    head: {
      trade_id: "synthetic-crude-trade",
      profile: "physical_crude_monthly_assessment_v1",
      revision: 1,
      quote_multiplier: "1",
      quantity_unit: "catalog volume unit",
    },
    assessment: {
      provisional_due_at: "2032-03-15T15:00:00Z",
      final_due_at: "2032-04-05T00:00:00Z",
    },
    receipts: [
      {
        id: "receipt",
        business_key: "Certified receipt",
        quantity: "400.000000000000000001",
        effective_at: "2032-03-14T08:00:00Z",
        evidence: "Custody certificate",
      },
    ],
    determinations: [
      {
        id: "determination",
        business_key: "Final assessment",
        receipt_id: "receipt",
        stage: 2,
        contribution: "-30000.01",
        due_at: "2032-04-05T00:00:00Z",
        evidence: "Reviewed final publication",
        price: {
          numerator: "900719925474099312345",
          denominator: "30000000000000000001",
        },
        observations: [
          {
            observedAt: "2032-03-14T12:00:00Z",
            value: "73.000000000000000001",
            observation_id: "exact-observation",
          },
        ],
      },
    ],
    documents: [
      {
        id: "document",
        business_key: "Supplier adjustment",
        determinations: ["determination"],
        adjusts: [],
        effective_at: "2032-03-14T14:00:00Z",
        evidence: "Supplier document",
      },
    ],
    invoices: [{ id: "fee", business_key: "Handling invoice" }],
    cashPayments: [
      {
        id: "payment",
        business_key: "Bank payment",
        determination_id: "determination",
        amount: "-10000.01",
        effective_at: "2032-03-14T15:00:00Z",
        evidence: "Bank reference",
      },
    ],
    creditApplications: [],
  },
  display: { quantityUnit: "catalog volume unit", currency: "CAD" },
  physical: {
    accepted: "400.000000000000000001",
    remaining: "599.999999999999999999",
    owned: "400.000000000000000001",
  },
  cash: {
    currency: "CAD",
    payable: "-20000",
    receivable: "0",
    paid: "-10000.01",
    unissuedPayable: "0",
    unissuedReceivable: "0",
    balances: [
      {
        determinationId: "determination",
        documentId: "document",
        amount: "-30000.01",
        paid: "-10000.01",
        applied: "0",
        open: "-20000",
        dueAt: "2032-04-05T00:00:00Z",
      },
    ],
  },
  fee: {
    invoiced: "-40",
    paid: "0",
    uninvoiced: "-60",
    invoices: [
      {
        invoiceId: "fee",
        amount: "-40",
        paid: "0",
        open: "-40",
        dueAt: "2032-04-05T00:00:00Z",
      },
    ],
  },
});
