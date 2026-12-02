import { displayName } from "./market-view.js";
import { displayPaymentDate, paymentDateValue } from "./payment-date.js";
import { incompleteText, exercisePeriodText } from "./lifecycle-text.js";
import { numberText } from "./exact-number.js";
export { numberText } from "./exact-number.js";
import type {
  ScheduleView,
  ScheduleViewCell,
  TicketColumn,
  TicketDescription,
} from "./ticket-types.js";

// Draws a backend schedule view as grid data. Every value, aggregate and total is the backend's; the browser only picks the rows and columns
// of a tab and level and formats exact text for display.
export type ScheduleTab = {
  id: string;
  label: string;
  colour: string;
  soon: string | null;
};
export type ScheduleSide = { kind: string; code: string; name: string };
export type CellDecoration = {
  sources: string[];
  changed: boolean;
  delivered: boolean;
  evidence?: string[];
};
export type HeaderGroup = { title: string; colour: string; columns: number[] };
export const sourceLabels: Readonly<Record<string, string>> = Object.freeze({
  contract: "Contract",
  fwd: "Fwd",
  fixed: "Fixed",
  actual: "Actual",
  meter: "Meter",
  forecast: "Forecast",
  estimated: "Estimated",
  modeled: "Modeled",
  contingent: "contingent",
  elected: "Elected",
  undecided: "Undecided",
  nominated: "Nominated",
  confirmed: "Confirmed",
  scheduled: "Scheduled",
  allocated: "Allocated",
  allocated_final: "Allocated, final",
  allocated_provisional: "Allocated, provisional",
  delivered: "Delivered",
  assessed: "Assessed",
  unassessed: "Unassessed",
  not_applicable: "Day not ended",
});
const neutral = "neutral",
  numericMeasures = ["quantity", "price", "money"];

/** The symbol of a field's or column's declared unit (TicketField.unit), from the units the latest preview resolved; null when it declares
 *  none, or the preview has not resolved it yet. */
export function resolvedUnit(unit: string | null, quantityUnit: string | null) {
  if (unit === null) return null;
  if (unit !== "quantity")
    throw Error(`The ticket does not resolve the unit '${unit}'.`);
  return quantityUnit;
}

export const sideKind = (d: TicketDescription, kind: string) =>
  d.sides.find((k) => k.kind === kind) ??
  (() => {
    throw Error(`The ${d.product} description has no '${kind}' side kind.`);
  })();

export function scheduleTabs(
  d: TicketDescription,
  sides: ScheduleSide[],
): ScheduleTab[] {
  return [
    { id: "instrument", label: "Instrument", colour: neutral, soon: null },
    ...sides.map((s) => ({
      id: s.code,
      label: displayName(s.name),
      colour: sideKind(d, s.kind).colour,
      soon: null,
    })),
    ...d.tabs.map((t) => ({
      id: t.id,
      label: t.label,
      colour: neutral,
      soon: t.soon || null,
    })),
  ];
}

// What the page shows a schedule with: the quantity unit its preview resolved and the page's instant formatter.
export type ScheduleDisplay = {
  quantityUnit: string;
  instant: (at: string) => string;
};
const displayText = (
  column: TicketColumn,
  value: string,
  display: ScheduleDisplay,
) =>
  value === ""
    ? ""
    : column.measure === "time"
      ? display.instant(value)
      : column.measure === "payment_date"
        ? displayPaymentDate(value)
        : numberText(value);

export function scheduleGridData(
  view: ScheduleView,
  d: TicketDescription,
  sides: ScheduleSide[],
  tab: string,
  level: string,
  display: ScheduleDisplay,
  previous?: ScheduleView,
) {
  const depth = view.levels.indexOf(level);
  if (depth < 0) throw Error(`The schedule has no ${level} rows.`);
  const groups: {
    title: string;
    colour: string;
    columns: { key: string; column: TicketColumn }[];
  }[] = [];
  const sideGroup = (s: ScheduleSide) => {
    const kind = sideKind(d, s.kind);
    return {
      title: s.name,
      colour: kind.colour,
      columns: kind.columns
        .filter((column) => !column.soon)
        .map((column) => ({ key: `${s.code}.${column.id}`, column })),
    };
  };
  if (tab === "instrument")
    groups.push(...sides.map(sideGroup), {
      title: "Trade",
      colour: neutral,
      columns: d.tradeColumns.map((column) => ({
        key: `trade.${column.id}`,
        column,
      })),
    });
  else {
    const side = sides.find((s) => s.code === tab);
    if (!side) throw Error(`Tab '${tab}' does not show a schedule.`);
    groups.push(sideGroup(side));
  }
  const columns = groups.flatMap((g) => g.columns);
  const headers = [
    "Period",
    ...columns.map(({ column }) => {
      const unit = resolvedUnit(column.unit, display.quantityUnit);
      return unit ? `${column.label} (${unit})` : column.label;
    }),
  ];
  let at = 1;
  const headerGroups: HeaderGroup[] =
    tab === "instrument"
      ? groups.map((g) => ({
          title: g.title,
          colour: g.colour,
          columns: g.columns.map(() => at++),
        }))
      : [];
  const numeric = columns.flatMap(({ column }, i) =>
    numericMeasures.includes(column.measure) ? [i + 1] : [],
  );
  const valueOf = (cells: Record<string, ScheduleViewCell>, key: string) => {
    const found = cells[key];
    if (!found) throw Error(`The schedule view has no '${key}' value.`);
    for (const source of found.sources)
      if (!Object.hasOwn(sourceLabels, source))
        throw Error(`Unknown value source: ${source}`);
    return found;
  };
  const before = new Map(previous?.rows.map((r) => [r.key, r.cells]));
  const shown = view.rows.filter((r) => {
    const n = view.levels.indexOf(r.level);
    if (n < 0)
      throw Error(`Schedule row ${r.key} has the unknown level ${r.level}.`);
    return n <= depth;
  });
  const rows: string[][] = [],
    displayRows: string[][] = [],
    decorations: (CellDecoration | null)[][] = [];
  for (const r of shown) {
    const found = columns.map(({ key }) => valueOf(r.cells, key)),
      prior = before.get(r.key);
    // The grid's raw presentation strings also feed filters and hover text.
    // Keep standard payments date-only there without changing the source view.
    const values = found.map((c, i) =>
      c.value && columns[i].column.measure === "payment_date"
        ? paymentDateValue(c.value)
        : (c.value ?? ""),
    );
    rows.push([r.key, ...values]);
    displayRows.push([
      r.level === "term" ? "Whole term" : r.key,
      ...values.map((v, i) => displayText(columns[i].column, v, display)),
    ]);
    decorations.push([
      null,
      ...found.map((c, i) => {
        const evidence = [
          ...(c.unassessedDays ? [incompleteText(c.unassessedDays)] : []),
          ...(c.quantityEvidence ?? []).map(
            (e) => `${e.reference} · ${e.revisionId}`,
          ),
          ...(c.exercisePeriods ?? []).map(exercisePeriodText),
        ];
        return {
          sources: c.sources.map((s) => sourceLabels[s]),
          ...(evidence.length ? { evidence } : {}),
          changed:
            previous !== undefined &&
            (prior?.[columns[i].key]?.value ?? null) !== c.value,
          delivered: r.delivered,
        };
      }),
    ]);
  }
  // In delivery the backend splits its totals into delivered and remaining; the grid pins them above the total, in that order.
  if ((view.delivered === null) !== (view.remaining === null))
    throw Error(
      "The schedule view reports delivered and remaining together or not at all.",
    );
  const totalRow = (label: string, cells: Record<string, ScheduleViewCell>) => [
    label,
    ...columns.map(({ key, column }) =>
      displayText(column, valueOf(cells, key).value ?? "", display),
    ),
  ];
  const totals = [
    ...(view.delivered && view.remaining
      ? [
          totalRow("Delivered", view.delivered),
          totalRow("Remaining", view.remaining),
        ]
      : []),
    totalRow(
      view.unassessedDays
        ? "Subtotal · " + incompleteText(view.unassessedDays)
        : "Total",
      view.totals,
    ),
  ];
  return {
    headers,
    rows,
    displayRows,
    parents: shown.map((r) => r.parent),
    keys: shown.map((r) => r.key),
    levels: shown.map((r) => r.level),
    columns: ["period", ...columns.map((c) => c.key)],
    numeric,
    headerGroups,
    totals,
    decorations,
  };
}
