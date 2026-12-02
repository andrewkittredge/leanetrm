import { displayName, distinctChoices } from "./market-view.js";
import type { PublishedSourceReference } from "./custom-curve-model.js";

export type PublishedCurveLabel = {
  label: string;
  name?: string;
  reference: PublishedSourceReference;
};
const sourceKey = (source: PublishedSourceReference) =>
  JSON.stringify([
    source.catalogId,
    source.curveId,
    source.version,
    source.outputNode,
  ]);
/** Names come from the exact published version; all four reference members remain the identity. */
export function publishedCurveLabels<T extends PublishedCurveLabel>(
  sources: readonly T[],
): T[] {
  const labels = new Map(
    distinctChoices(
      sources.map((source) => ({
        value: sourceKey(source.reference),
        label:
          source.name === undefined
            ? source.label
            : `${displayName(source.name)} · Version ${source.reference.version}`,
      })),
    ).map((row) => [row.value, row.label]),
  );
  return sources.map((source) => ({
    ...source,
    label: labels.get(sourceKey(source.reference))!,
  }));
}
export type CompositionDescription = {
  lead: string;
  inputs: { weight: string; name: string; source: PublishedSourceReference }[];
  tail: string;
};
/** The backend supplies the policy prose and exact weights; only authored names are formatted here. */
export function compositionDescription(response: {
  description: string;
  descriptionParts?: CompositionDescription;
}): string {
  const parts = response.descriptionParts;
  if (!parts) return response.description;
  return (
    parts.lead +
    parts.inputs
      .map(
        (input) =>
          `${input.weight} × ${displayName(input.name)} (Version ${input.source.version})`,
      )
      .join("; ") +
    parts.tail
  );
}
