import { friendly, displayExactInstant } from "./market-view.js";

// Fields of the retained receipts displayed by the workbench. Unknown keys may
// be user-defined symbols or dictionary identities and must remain exact.
const fields = new Set(
  `body parameters request status result terms scope context receipt assumptions exclusions
 amount quantity numerator denominator value presentValue effectivePrice price priceUnit unit currency multiplier
 paymentDate paymentAt publishedAt fixingAt expectedReleaseAt valueAt month from to start end coverageFrom coverageTo effectiveAt knownAt knownFrom effectiveOn
 kind state quantityState fixingState economicClass coverage sideRole measure role ordinal coefficient
 source sources sourceId sourceContextId reference references revision revisionId catalogId definitionRevisionId
 referenceCatalogId referenceRevisionId snapshotId tradeId tradeReference bindingId instrumentId instrumentReference
 side sideId sideSlot slot members memberships rows periods payments resets inputs outputs lineage evidence
 policy policyId policyRevision settings proposal outcome operationId requestId runId generation version
 name label code symbol enabled changed found implementation convention numericalPolicy pricingPolicy
 discountMappingId discountCurve discountPolicy pillars spread lookup fixing observations observationIds
 quantityInputs quantitySpecification quantitySpecificationId allocation allocations allocationId allocationRevision
 hourlyProfile assets capacityVersions stages stage geometry location activities constraints profile
 horizon products optionCalibrations selectedIds explicitSubset pendingActuals valuationInputs identity
 definition referenceRevision definitionRevision paymentRule calendarPolicy delivery observation payment
 applicable calendar frequency rule days dayOfMonth dayBasis shortMonth adjustment hours membership
 resetFrequency averagingMethod paymentSchedule observationSchedule pricing quantitySchedule schedule
 retainedSchedule deliverySchedule priceApplication quantityKind priceKind linkedSlots slots
 energy capacity certificate units dayCount compounding interpolation extrapolation effectivePrice
 roundingDifference roundedAmount unroundedAmount settlement amountDue dueAt cashflows cashFlows
 preservedBindings uncertain path id delta gamma sensitivities`.split(/\s+/),
);
const classifications: Readonly<Record<string, readonly string[]>> = {
  kind: ["Delivery", "Payment", "Holding"],
  role: [
    "fixed_charge",
    "energy_delivery",
    "energy_charge",
    "capacity_delivery",
    "capacity_charge",
    "certificate_delivery",
    "certificate_charge",
    "physical_delivery",
    "consideration",
  ],
  quantityState: ["Forecast", "Metered", "Contractual", "Estimated"],
  fixingState: [
    "Fixed",
    "Projected",
    "Actual",
    "Modeled",
    "PublishedFixing",
    "Estimated",
  ],
  economicClass: ["Realised", "Estimated", "Held", "Unrealised"],
  coverage: [
    "Discounted",
    "HoldingValue",
    "OverdueBalance",
    "OverdueEstimate",
    "DeliveredValue",
    "UnpaidCashPresentValue",
  ],
  measure: [
    "PresentValue",
    "ExecutionPnl",
    "CompletePv",
    "ValueExcludingOverdue",
    "UnpaidCashPresentValue",
  ],
  status: [
    "queued",
    "running",
    "succeeded",
    "failed",
    "cancelled",
    "cancellation_requested",
    "outcome_unknown",
  ],
  state: [
    "draft",
    "published",
    "queued",
    "running",
    "succeeded",
    "failed",
    "cancelled",
    "cancellation_requested",
    "outcome_unknown",
    "Fixed",
    "Projected",
    "Actual",
    "Modeled",
    "PublishedFixing",
    "Estimated",
  ],
  pendingActuals: ["require_actuals_v1", "estimate_until_actual_v1"],
  adjustment: [
    "unadjusted",
    "following",
    "preceding",
    "modified_following",
    "modified_preceding",
  ],
};
const dictionaries = new Set(["parameters", "attributes", "variables"]);
// These fields identify instants in retained receipts. Generic range endpoints
// and payment/value dates require their consuming contract's timing convention.
const instantFields = new Set(
  "knownAt knownFrom knownTo asOf recordedAt effectiveAt fixingAt publishedAt expectedReleaseAt submittedAt executedAt receivedAt generatedAt rollAt expiry".split(
    " ",
  ),
);

/** A readable retained receipt follows profile changes without changing its source. */
export function evidenceView(value: unknown, zone: () => string) {
  const node = document.createElement("pre");
  node.dataset.userTimeEvidence = "";
  const refresh = () => {
    node.textContent = evidenceText(value, { timeZone: zone() });
  };
  node.addEventListener("user-time-change", refresh);
  refresh();
  return node;
}

/** Read-only receipt text. Never use this projection to construct or retry a command. */
export function evidenceText(
  value: unknown,
  options: { exactValues?: boolean; timeZone?: string } = {},
): string {
  const scalar = (item: unknown, key: string, literal: boolean) => {
    if (item === null) return "Not specified";
    if (item === undefined) return "Not supplied";
    if (typeof item === "boolean") return item ? "Yes" : "No";
    if (typeof item === "string" && options.exactValues)
      return JSON.stringify(item);
    if (
      typeof item === "string" &&
      !literal &&
      options.timeZone &&
      instantFields.has(key) &&
      /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?(?:Z|[+-]\d{2}:\d{2})$/.test(
        item,
      )
    )
      return displayExactInstant(item, options.timeZone);
    if (
      typeof item === "string" &&
      !literal &&
      classifications[key]?.includes(item)
    )
      return friendly(item);
    return String(item);
  };
  const lines: string[] = [];
  function visit(
    item: unknown,
    label: string,
    depth: number,
    key: string,
    literal = false,
  ) {
    const indent = "  ".repeat(depth),
      structure =
        options.exactValues && item !== null && typeof item === "object"
          ? Array.isArray(item)
            ? "List"
            : "Record"
          : "",
      prefix = label
        ? label + (structure ? " (" + structure.toLowerCase() + ")" : "") + ":"
        : structure;
    if (item !== null && typeof item === "object") {
      const entries = Array.isArray(item)
        ? item.map((v, i) => [String(i), v] as const)
        : Object.entries(item);
      if (!entries.length) {
        lines.push(
          indent +
            prefix +
            (prefix ? " " : "") +
            (Array.isArray(item) ? "No items" : "No fields"),
        );
        return;
      }
      if (prefix) lines.push(indent + prefix);
      const exact = literal || dictionaries.has(key);
      const labels = entries.map(([name]) =>
        Array.isArray(item)
          ? "Item " + (Number(name) + 1)
          : !exact && fields.has(name)
            ? friendly(name)
            : options.exactValues || !/^[A-Za-z][A-Za-z\d_]*$/.test(name)
              ? JSON.stringify(name)
              : name,
      );
      for (const [index, [name, child]] of entries.entries()) {
        const heading = labels[index],
          collision = labels.filter((other) => other === heading).length > 1;
        visit(
          child,
          heading + (collision ? " (field " + JSON.stringify(name) + ")" : ""),
          depth + (prefix ? 1 : 0),
          name,
          exact,
        );
      }
    } else
      lines.push(
        indent +
          prefix +
          (prefix ? " " : "") +
          scalar(item, key, literal).replaceAll("\n", "\n" + indent + "  "),
      );
  }
  visit(value, "", 0, "");
  return lines.join("\n");
}
