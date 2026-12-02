import { displayName, distinctChoices } from "./market-view.js";

// A currency as the reader's own scoped read of reference data names it (D124): its exact reference and its labels.
export type CurrencyReference = {
  catalogId: string;
  revisionId: string;
  code: string;
};
export type Currency = CurrencyReference & {
  displayCode: string;
  name: string;
  catalogCode: string;
  revisionKey: string;
};

export const currencyKey = (c: CurrencyReference) =>
  JSON.stringify([c.catalogId, c.revisionId, c.code]);
// Equal currency names stay distinct by exact reference; technical catalog/revision keys are never display names.
export function currencyLabels(choices: Currency[]) {
  return new Map(
    distinctChoices(
      choices.map((c) => ({
        value: currencyKey(c),
        label: `${c.displayCode} · ${displayName(c.name)}`,
      })),
    ).map((c) => [c.value, c.label]),
  );
}
