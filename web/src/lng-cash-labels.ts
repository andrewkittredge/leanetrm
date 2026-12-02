import { displayName, friendly, distinctChoices } from "./market-view.js";
import { displayPaymentDate } from "./payment-date.js";
import type { LngCertifiedCash } from "./physical-lng-model.js";

export const lngCashCaptions = {
  billableStage: {
    load: "Load certificate",
    discharge: "Discharge certificate",
  },
  titleClause: { load: "At load", discharge: "At discharge" },
  riskClause: { load: "At load", discharge: "At discharge" },
  quantityPolicy: {
    full_cargo_certified_energy_v1: "Full cargo certified gross energy",
  },
  duePolicy: { explicit_due_instant_v1: "Explicit booked due instant" },
  correctionDuePolicy: {
    explicit_per_determination_v1: "Explicit due instant for each correction",
  },
  roundingPolicy: {
    currency_minor_units_to_even_v1: "Currency minor units · ties to even",
  },
  feeChoice: {
    none: "No independent charges",
    freight: "Fixed freight",
    handling: "Energy handling",
    both: "Fixed freight and energy handling",
  },
  basis: {
    fixed_per_cargo: "Fixed amount per cargo",
    certified_energy: "Rate per certified gross energy",
  },
} as const;
export function lngCashLabel(
  field: keyof typeof lngCashCaptions,
  value: unknown,
) {
  const captions: Readonly<Record<string, string>> = lngCashCaptions[field];
  return captions[String(value)] ?? friendly(value);
}
export function lngCashTerms(cash: LngCertifiedCash): [string, string][] {
  return [
    ["Billable certificate", lngCashLabel("billableStage", cash.billableStage)],
    ["Title clause", lngCashLabel("titleClause", cash.titleClause)],
    ["Risk clause", lngCashLabel("riskClause", cash.riskClause)],
    ["Quantity policy", lngCashLabel("quantityPolicy", cash.quantityPolicy)],
    ["Initial due policy", lngCashLabel("duePolicy", cash.duePolicy)],
    [
      "Correction due policy",
      lngCashLabel("correctionDuePolicy", cash.correctionDuePolicy),
    ],
    ["Rounding", lngCashLabel("roundingPolicy", cash.roundingPolicy)],
    ...cash.fees.map(
      (f) =>
        [
          friendly(f.role),
          `${friendly(f.direction)} ${f.amount} · ${lngCashLabel("basis", f.basis)} · ${lngCashLabel("billableStage", f.stage)} · due ${displayPaymentDate(f.paymentAt)}`,
        ] as [string, string],
    ),
  ];
}
export type LngQuantityChoice = {
  code: string;
  commodity_name: string;
  unit_code: string;
  basis_code: string;
  dimension_code: string;
  symbol: string;
  conversion_code: string | null;
  energy_per_mass: string | null;
};
/** Names describe this retained specification; symbols and factor values are stated verbatim. */
export function lngQuantityLabel(
  q: LngQuantityChoice,
  energyUnit: string,
): string {
  if (
    !q.commodity_name ||
    !q.basis_code ||
    !q.symbol ||
    (q.conversion_code !== null && (!q.energy_per_mass || !energyUnit))
  )
    throw Error(
      "The certificate quantity details are incomplete. Read the operating context again.",
    );
  return `${displayName(q.commodity_name)} · ${friendly(q.basis_code)} · ${q.symbol}${q.conversion_code === null ? "" : ` · Gross energy factor: ${q.energy_per_mass} ${energyUnit}/${q.symbol}`}`;
}

export const lngQuantityKey = (
  q: Pick<LngQuantityChoice, "code" | "conversion_code">,
) => JSON.stringify([q.code, q.conversion_code]);
/** One scope supplies the same exact-key labels to entry and retained certificate history. */
export function lngQuantityLabels(
  choices: LngQuantityChoice[],
  energyUnit: string,
): Map<string, string> {
  const rows = choices.map((q) => ({
    value: lngQuantityKey(q),
    label: lngQuantityLabel(q, energyUnit),
  }));
  if (new Set(rows.map((r) => r.value)).size !== rows.length)
    throw Error(
      "The certificate quantity references are ambiguous. Read the operating context again.",
    );
  return new Map(distinctChoices(rows).map((row) => [row.value, row.label]));
}
