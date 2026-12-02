import { friendly, referenceName } from "./market-view.js";
import type { OperatingPriceContract } from "./structured-power-model.js";

// Format the named parts only. Financial unit text and exact multipliers are
// supplied by the managed catalog and are never parsed or rewritten here.
export function operatingQuoteLabel(
  quote: {
    code: string;
    quantityCode: string;
    currencyCode: string;
    multiplier?: string;
  },
  quantityName?: string,
): string {
  return `${friendly(quote.code)} · ${/^[a-z]{3}$/i.test(quote.currencyCode) ? quote.currencyCode.toUpperCase() : friendly(quote.currencyCode)} per ${referenceName(quantityName, quote.quantityCode)}${quote.multiplier === undefined ? "" : " × " + quote.multiplier}`;
}
export function operatingContractLabel(
  contract: Pick<
    OperatingPriceContract,
    | "curveCode"
    | "curveName"
    | "priceUnitLabel"
    | "deliveryFrom"
    | "deliveryTo"
    | "label"
  >,
): string {
  return contract.curveName === undefined ||
    contract.priceUnitLabel === undefined
    ? contract.label
    : `${referenceName(contract.curveName, contract.curveCode)} · ${contract.deliveryFrom} to ${contract.deliveryTo} · ${contract.priceUnitLabel}`;
}
