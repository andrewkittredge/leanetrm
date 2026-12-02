import { displayName, distinctChoices } from "./market-view.js";
import { numberText } from "./schedule-grid.js";
import { exactNumber } from "./exact-number.js";
import type { PivotChoice } from "./pivot-builder.js";
export type SchedulePivotSpec = {
  convention: "schedule_row_totals_v1";
  groupBy: string[];
  measures: string[];
};
export type SchedulePivotResult = {
  spec: SchedulePivotSpec;
  rows: number;
  groups: {
    dimensions: Record<string, { key: string; label: string }>;
    kind: string;
    quantitySpecification: unknown;
    quantityReferenceKind: string;
    currency: unknown;
    quantityLabel: string | null;
    currencyLabel: string | null;
    rows: number;
    values: Record<string, { value: string | null; reason: string | null }>;
  }[];
};
const canonical = (value: unknown): string =>
  JSON.stringify(value, (_k, v) =>
    v && typeof v === "object" && !Array.isArray(v)
      ? Object.fromEntries(
          Object.entries(v).sort(([a], [b]) => a.localeCompare(b)),
        )
      : v,
  );
/** Only place complete backend groups in cells; never combine values in the browser. */
export function schedulePivotTable(
  result: SchedulePivotResult,
  splitBy: string[],
  choices: readonly PivotChoice[],
) {
  const { spec, groups } = result,
    rowsBy = spec.groupBy.filter((d) => !splitBy.includes(d)),
    labels = Object.fromEntries(choices);
  if (!rowsBy.length) throw Error("Choose at least one row dimension.");
  if (
    spec.convention !== "schedule_row_totals_v1" ||
    !spec.measures.length ||
    new Set(spec.groupBy).size !== spec.groupBy.length ||
    new Set(spec.measures).size !== spec.measures.length ||
    new Set(splitBy).size !== splitBy.length ||
    splitBy.some((d) => !spec.groupBy.includes(d))
  )
    throw Error("Choose distinct supported pivot dimensions and measures.");
  // Counts are transport coverage metadata, not financial aggregation.
  if (
    !Number.isSafeInteger(result.rows) ||
    result.rows < 0 ||
    !Array.isArray(groups) ||
    groups.some((g) => !Number.isSafeInteger(g.rows) || g.rows < 1) ||
    groups.reduce((n, g) => n + g.rows, 0) !== result.rows
  )
    throw Error("The pivot groups do not cover the complete source row count.");
  const dimension = (g: (typeof groups)[number], key: string) => {
    const d = g.dimensions[key];
    if (!d?.key || !d.label) throw Error("A pivot dimension is missing.");
    return d;
  };
  const dimensionLabels = new Map<string, Map<string, string>>();
  for (const field of spec.groupBy) {
    const names = new Map<string, string>();
    for (const group of groups) {
      const d = dimension(group, field),
        prior = names.get(d.key);
      if (prior !== undefined && prior !== d.label)
        throw Error("A pivot reference has conflicting display names.");
      names.set(d.key, d.label);
    }
    dimensionLabels.set(
      field,
      new Map(
        distinctChoices(
          [...names].map(([value, label]) => ({
            value,
            label: displayName(label),
          })),
        ).map((c) => [c.value, c.label]),
      ),
    );
  }
  const shown = (g: (typeof groups)[number], field: string) =>
    dimensionLabels.get(field)!.get(dimension(g, field).key)!;
  const splits = new Map<string, string>();
  for (const g of groups)
    splits.set(
      canonical(splitBy.map((d) => dimension(g, d).key)),
      splitBy.map((d) => shown(g, d)).join(" / "),
    );
  if (!splitBy.length) splits.set("[]", "");
  const ordered = [...splits].sort(([a], [b]) => a.localeCompare(b));
  const currency =
    groups.some((g) => g.currency !== null) ||
    spec.measures.some((m) => m === "amount" || m === "presentValue");
  const fixed = [...rowsBy, "kind", "unit", ...(currency ? ["currency"] : [])];
  const keys = [...fixed],
    headers = fixed.map(
      (k) =>
        labels[k] ??
        (
          { kind: "Component", unit: "Unit", currency: "Currency" } as Record<
            string,
            string
          >
        )[k],
    );
  const columnGroups: Record<
    string,
    { key: string; title: string; measureTitle: string }
  > = {};
  for (const [split, title] of ordered)
    for (const m of spec.measures) {
      const key = canonical([split, m]);
      keys.push(key);
      headers.push(title ? title + " · " + labels[m] : labels[m]);
      if (title)
        columnGroups[key] = { key: split, title, measureTitle: labels[m] };
    }
  if (keys.length > 128)
    throw Error(
      "Choose fewer pivot columns; this view supports up to 128 columns.",
    );
  const numeric = keys.flatMap((_, i) => (i >= fixed.length ? [i] : [])),
    values = new Map<string, { raw: string[]; display: string[] }>(),
    filled = new Set<string>();
  for (const g of groups) {
    const rowKey = canonical([
        rowsBy.map((d) => dimension(g, d).key),
        g.kind,
        g.quantitySpecification,
        g.quantityReferenceKind,
        g.currency,
      ]),
      split = canonical(splitBy.map((d) => dimension(g, d).key)),
      cell = canonical([rowKey, split]);
    if (filled.has(cell))
      throw Error("Duplicate pivot cells cannot be combined in the browser.");
    filled.add(cell);
    if (!values.has(rowKey)) {
      const initial = [
        ...rowsBy.map((d) => shown(g, d)),
        g.kind,
        g.quantityLabel ?? "Not stated",
        ...(currency ? [g.currencyLabel ?? "Not stated"] : []),
      ];
      values.set(rowKey, {
        raw: [...initial, ...keys.slice(fixed.length).map(() => "")],
        display: [...initial, ...keys.slice(fixed.length).map(() => "—")],
      });
    }
    const row = values.get(rowKey)!;
    for (const m of spec.measures) {
      const value = g.values[m],
        index = keys.indexOf(canonical([split, m]));
      if (
        !value ||
        (value.value !== null &&
          (typeof value.value !== "string" ||
            !exactNumber(value.value) ||
            value.reason !== null)) ||
        (value.value === null && !value.reason)
      )
        throw Error("A pivot measure or its unavailable reason is missing.");
      if (
        m === "rowCount" &&
        (value.value !== String(g.rows) || value.reason !== null)
      )
        throw Error("The pivot row count does not match its source group.");
      row.raw[index] = value.value ?? "";
      row.display[index] =
        value.value === null
          ? "Unavailable · " + value.reason!.replaceAll("_", " ")
          : numberText(value.value);
    }
  }
  return {
    keys,
    headers,
    numeric,
    columnGroups,
    rowKeys: [...values.keys()],
    rows: [...values.values()].map((v) => v.raw),
    displayRows: [...values.values()].map((v) => v.display),
  };
}
