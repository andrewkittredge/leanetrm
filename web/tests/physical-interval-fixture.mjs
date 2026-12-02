// An interval implementer supplies native rows and its own track names. No gas
// calendar, nominated-track convention or commodity registration is required.
const row = (key, start, end, contractual) => ({
  key,
  sideCode: "export",
  period: "2021-01-01",
  start,
  end,
  direction: "Deliver",
  location: {
    revision: { catalogId: "reference", revisionId: "version" },
    code: "synthetic_node",
  },
  locationLabel: "Synthetic node",
  quantitySpecification: {
    revision: { catalogId: "reference", revisionId: "version" },
    code: "energy",
  },
  unit: "MWh",
  contractual,
  selected: "0",
  selectedTrack: "metered",
  sourceStatus: "final",
  heads: [
    {
      id: "meter-" + key,
      kind: "metered",
      status: "final",
      quantity: "0",
      evidence: "Synthetic meter evidence",
    },
  ],
  attributes: { asset: "Synthetic plant" },
  origin: {
    slot: 0,
    sideId: "side",
    scheduleId: "schedule",
    programDigest: "digest",
    root: "output",
    instruction: 2,
    grid: 0,
    cell: Number(key),
    obligationId: null,
  },
});
export const delivery = {
  version: "physical_delivery_view_v1",
  tradeId: "trade",
  bindingId: "binding",
  revision: 1,
  periodLabel: "Operating day",
  selectionPolicy: "synthetic_metered_only_v1",
  tracks: [
    { code: "metered", label: "Metered" },
    { code: "accepted", label: "Accepted" },
  ],
  attributes: [{ code: "asset", label: "Asset" }],
  capabilities: [
    {
      code: "synthetic_power_operations",
      label: "Power actuals",
      implemented: false,
    },
  ],
  rows: [
    row("0", "2021-01-01T00:00:00Z", "2021-01-01T00:15:00Z", "1/3"),
    row(
      "1",
      "2021-01-01T00:15:00Z",
      "2021-01-01T00:30:00Z",
      "100.000000000000000001",
    ),
  ],
};
