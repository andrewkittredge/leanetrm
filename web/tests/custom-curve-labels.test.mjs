import test from "node:test";
import assert from "node:assert/strict";
import {
  publishedCurveLabels,
  compositionDescription,
} from "../dist/custom-curve-labels.js";

const source = {
  catalogId: "catalog",
  curveId: "curve",
  version: 2,
  outputNode: "output_node",
};
test("published names keep exact source identities, versions and legacy captions", () => {
  const rows = [
      { name: "north_hub", label: "old code", reference: source },
      {
        name: "North Hub",
        label: "other code",
        reference: { ...source, catalogId: "other" },
      },
      {
        name: "north_hub",
        label: "old version",
        reference: { ...source, version: 1 },
      },
      {
        label: "Legacy exact_caption",
        reference: { ...source, curveId: "legacy" },
      },
    ],
    before = structuredClone(rows);
  const shown = publishedCurveLabels(rows),
    reversed = new Map(
      publishedCurveLabels([...rows].reverse()).map((r) => [
        JSON.stringify(r.reference),
        r.label,
      ]),
    );
  assert.equal(new Set(shown.map((r) => r.label)).size, 4);
  assert.equal(shown[2].label, "North Hub · Version 1");
  assert.equal(shown[3].label, "Legacy exact_caption");
  for (const row of shown)
    assert.equal(row.label, reversed.get(JSON.stringify(row.reference)));
  assert.deepEqual(
    shown.map((r) => r.reference),
    rows.map((r) => r.reference),
  );
  assert.deepEqual(rows, before);
});

test("composition captions format only names and retain backend policy prose, exact weights and references", () => {
  const parts = {
      lead: "Weighted sum of ",
      inputs: [
        {
          weight: "9007199254740993000001/7",
          name: "Weighted sum of north_hub",
          source,
        },
        {
          weight: "-3.00001",
          name: "7 × south_hub",
          source: { ...source, curveId: "second", version: 4 },
        },
      ],
      tail: ". Exact delivery policy_v1; keep E_A unchanged.",
    },
    before = structuredClone(parts);
  assert.equal(
    compositionDescription({
      description: "Original prose",
      descriptionParts: parts,
    }),
    "Weighted sum of 9007199254740993000001/7 × Weighted sum of North Hub (Version 2); -3.00001 × 7 × South Hub (Version 4). Exact delivery policy_v1; keep E_A unchanged.",
  );
  assert.deepEqual(parts, before);
  assert.equal(
    compositionDescription({ description: "Legacy exact_prose E_A" }),
    "Legacy exact_prose E_A",
  );
});
