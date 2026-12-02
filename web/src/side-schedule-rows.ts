import type {
  DeliveryQuantityEvidence,
  ExercisePeriod,
} from "./ticket-types.js";
import { displayPaymentDate } from "./payment-date.js";
import { numberText } from "./exact-number.js";
import { sourceLabels } from "./schedule-grid.js";
import {
  coverageText,
  exercisePeriodText,
  quantityBasisText,
  words,
} from "./lifecycle-text.js";

// The rows of a position's Side schedules as one table: every Side, and every delivery window of a Side as a month row over its rows.
// Every value, total and state is the backend's; this module only places and words them.
type Lifecycle = {
  delivery: string;
  due: string | null;
  cash: string | null;
  economicClass: string | null;
  coverage: string | null;
  unavailableReason: string | null;
  fulfillment: string | null;
};
export type InspectedScheduleRow = {
  key: string;
  kind: string;
  deliveryFrom: string | null;
  deliveryTo: string | null;
  start: string | null;
  end: string | null;
  valueAt: string | null;
  paymentAt: string | null;
  paymentTiming?: "instant" | "utc_payment_day" | null;
  sourceQuantity?: string | null;
  sourceQuantityStates?: string[];
  quantityAdjustment?: { contract: string; ratio: string };
  quantityEvidence?: DeliveryQuantityEvidence[];
  quantity: string | null;
  price: string | null;
  amount: string | null;
  discountFactor: string | null;
  presentValue: string | null;
  quantityState: string | null;
  priceStates: string[];
  lifecycle: Lifecycle;
  exercisePeriods?: ExercisePeriod[];
  paid: string | null;
  outstanding: string | null;
  accrued?: string | null;
  remaining?: string | null;
  paidAt?: string | null;
  finalDetermination?: string | null;
  quantitySpecification: { code: string } | null;
  currency: { code: string } | null;
  priceUnitLabel?: string | null;
  currencyLabel?: string | null;
  quantityLabel?: string | null;
  quoteMultiplier: string | null;
  operatingDate: string | null;
};
type KindTotal = {
  kind: string;
  rows: number;
  quantity: string | null;
  quantitySpecification: { code: string } | null;
  quantityLabel?: string | null;
  quantityReason: string | null;
  amount: string | null;
  currency: { code: string } | null;
  currencyLabel?: string | null;
  amountReason: string | null;
};
export type ScheduleTotals = {
  rows: number;
  presentValue: string | null;
  currency: { code: string } | null;
  currencyLabel?: string | null;
  presentValueReason: string | null;
  kinds: KindTotal[];
};
/** Rows read of one Side, or of one of its delivery windows: `total` and `totals` are the backend's for all of its rows, null until read. */
export type SchedulePart = {
  slot: number;
  label: string;
  window: { id: string; label: string } | null;
  rows: InspectedScheduleRow[];
  total: number | null;
  totals: ScheduleTotals | null;
};

type Column = {
  key: string;
  title: string;
  numeric?: boolean;
  always?: boolean;
  value: (row: InspectedScheduleRow, instant: (at: string) => string) => string;
};
const blank = "";
/** A backend state or code worded as the start of a sentence. */
export const sentence = (value: string) => {
  const text = words(value);
  return text[0].toUpperCase() + text.slice(1);
};
const at = (
  value: string | null | undefined,
  instant: (at: string) => string,
) => (value ? instant(value) : blank);
// A row's payment shows as the instant it is paid at, or as its contractual payment day; any other timing is refused, never guessed.
function payment(row: InspectedScheduleRow, instant: (at: string) => string) {
  if (
    (row.paymentTiming != null &&
      !["instant", "utc_payment_day"].includes(row.paymentTiming)) ||
    (row.paymentAt === null && row.paymentTiming != null)
  )
    throw Error(
      "Reread the Side row with its explicit supported payment timing.",
    );
  if (row.paymentAt === null) return blank;
  return row.paymentTiming === "instant"
    ? instant(row.paymentAt)
    : displayPaymentDate(row.paymentAt);
}
const settlement = (cash: string | null) =>
  cash === null
    ? blank
    : cash === "NotApplicable"
      ? "Not applicable (physical delivery)"
      : sentence(cash);
const columns: Column[] = [
  { key: "side", title: "Side", always: true, value: () => blank },
  {
    key: "from",
    title: "Delivery from",
    always: true,
    value: (r, i) =>
      r.start === null ? (r.deliveryFrom ?? blank) : i(r.start),
  },
  {
    key: "to",
    title: "To · exclusive",
    always: true,
    value: (r, i) => (r.end === null ? (r.deliveryTo ?? blank) : i(r.end)),
  },
  {
    key: "day",
    title: "Operating day",
    value: (r) => r.operatingDate ?? blank,
  },
  { key: "kind", title: "Row", always: true, value: (r) => sentence(r.kind) },
  { key: "payment", title: "Payment date / time", value: payment },
  {
    key: "quantity",
    title: "Quantity",
    numeric: true,
    always: true,
    value: (r) => r.quantity ?? blank,
  },
  {
    key: "unit",
    title: "Unit",
    value: (r) => r.quantityLabel ?? r.quantitySpecification?.code ?? blank,
  },
  {
    key: "basis",
    title: "Quantity basis",
    value: (r) =>
      r.quantityState === null ? blank : quantityBasisText(r.quantityState),
  },
  {
    key: "source",
    title: "Source quantity",
    numeric: true,
    value: (r) => r.sourceQuantity ?? blank,
  },
  {
    key: "sourceStates",
    title: "Source",
    value: (r) =>
      (r.sourceQuantityStates ?? [])
        .map((s) => sourceLabels[s] ?? sentence(s))
        .join(", "),
  },
  {
    key: "adjustment",
    title: "Contract quantity · ratio",
    value: (r) =>
      r.quantityAdjustment
        ? `${numberText(r.quantityAdjustment.contract)} · ${numberText(r.quantityAdjustment.ratio)}`
        : blank,
  },
  {
    key: "evidence",
    title: "Quantity evidence",
    value: (r) =>
      (r.quantityEvidence ?? [])
        .map((e) => `${e.reference} · ${e.revisionId}`)
        .join("; "),
  },
  {
    key: "price",
    title: "Price",
    numeric: true,
    always: true,
    value: (r) => r.price ?? blank,
  },
  {
    key: "priceUnit",
    title: "Price unit",
    value: (r) => r.priceUnitLabel ?? blank,
  },
  {
    key: "inputs",
    title: "Price inputs",
    value: (r) => r.priceStates.map(sentence).join(", "),
  },
  {
    key: "multiplier",
    title: "Quote multiplier",
    numeric: true,
    value: (r) => r.quoteMultiplier ?? blank,
  },
  {
    key: "df",
    title: "DF",
    numeric: true,
    value: (r) => r.discountFactor ?? blank,
  },
  {
    key: "amount",
    title: "Amount",
    numeric: true,
    always: true,
    value: (r) => r.amount ?? blank,
  },
  {
    key: "pv",
    title: "PV",
    numeric: true,
    always: true,
    value: (r) => r.presentValue ?? blank,
  },
  {
    key: "currency",
    title: "Currency",
    value: (r) => r.currencyLabel ?? r.currency?.code ?? blank,
  },
  {
    key: "delivery",
    title: "Delivery",
    value: (r) => sentence(r.lifecycle.delivery),
  },
  {
    key: "due",
    title: "Payment",
    value: (r) => (r.lifecycle.due ? sentence(r.lifecycle.due) : blank),
  },
  { key: "cash", title: "Cash", value: (r) => settlement(r.lifecycle.cash) },
  {
    key: "accrued",
    title: "Accrued",
    numeric: true,
    value: (r) => r.accrued ?? blank,
  },
  { key: "paid", title: "Paid", numeric: true, value: (r) => r.paid ?? blank },
  { key: "paidAt", title: "Paid on", value: (r, i) => at(r.paidAt, i) },
  {
    key: "outstanding",
    title: "Outstanding",
    numeric: true,
    value: (r) => r.outstanding ?? blank,
  },
  {
    key: "remaining",
    title: "To come (unrealized PV)",
    numeric: true,
    value: (r) => r.remaining ?? blank,
  },
  // A final determination is recorded beside the accrual and never replaces it.
  {
    key: "final",
    title: "Final determination · accrual unchanged",
    numeric: true,
    value: (r) => r.finalDetermination ?? blank,
  },
  {
    key: "fulfillment",
    title: "Fulfillment",
    value: (r) =>
      r.lifecycle.fulfillment ? sentence(r.lifecycle.fulfillment) : blank,
  },
  {
    key: "class",
    title: "Class",
    value: (r) =>
      r.lifecycle.economicClass ? sentence(r.lifecycle.economicClass) : blank,
  },
  {
    key: "coverage",
    title: "Coverage",
    value: (r) =>
      r.lifecycle.coverage ? coverageText(r.lifecycle.coverage) : blank,
  },
  {
    key: "exercise",
    title: "Exercise rights",
    value: (r) => (r.exercisePeriods ?? []).map(exercisePeriodText).join("; "),
  },
  {
    key: "unavailable",
    title: "Valuation unavailable",
    value: (r) =>
      r.lifecycle.unavailableReason
        ? sentence(r.lifecycle.unavailableReason)
        : blank,
  },
  { key: "calculation", title: "", always: true, value: () => blank },
];
const reasons: Readonly<Record<string, string>> = {
  missing_values: "missing values",
  mixed_units: "mixed units",
  mixed_currencies: "mixed currencies",
  no_rows: "no rows",
};
const untotalled = (reason: string | null) =>
  `Not totalled: ${reason === null ? "no total" : (reasons[reason] ?? sentence(reason))}`;
const rowsText = (count: number) =>
  `${numberText(String(count))} ${count === 1 ? "row" : "rows"}`;
// The figures one row kind's totals fill: its quantity and amount, each in its unit, or why it has none.
function kindFigures(kind: KindTotal): Record<string, string> {
  return {
    kind: `${sentence(kind.kind)} · ${rowsText(kind.rows)}`,
    quantity: kind.quantity ?? untotalled(kind.quantityReason),
    unit:
      kind.quantity === null
        ? blank
        : (kind.quantityLabel ?? kind.quantitySpecification?.code ?? blank),
    amount: kind.amount ?? untotalled(kind.amountReason),
    currency:
      kind.amount === null
        ? blank
        : (kind.currencyLabel ?? kind.currency?.code ?? blank),
  };
}
// What a whole Side or window adds up to. With one row kind its quantity and amount stand beside the present value; with several, the
// row only counts them, and the kinds are left to their own rows.
function totalFigures(totals: ScheduleTotals): Record<string, string> {
  const value = {
    pv: totals.presentValue ?? untotalled(totals.presentValueReason),
    currency:
      totals.presentValue === null
        ? blank
        : (totals.currencyLabel ?? totals.currency?.code ?? blank),
  };
  if (totals.kinds.length === 1)
    return { ...kindFigures(totals.kinds[0]), ...value };
  return {
    kind: [
      rowsText(totals.rows),
      totals.kinds.map((k) => sentence(k.kind)).join(", "),
    ]
      .filter(Boolean)
      .join(" · "),
    ...value,
  };
}
const exact = (text: string) => /^-?\d/.test(text);

export function sideScheduleTable(
  parts: SchedulePart[],
  o: { instant: (at: string) => string; sides: boolean },
) {
  const rows: string[][] = [],
    rowKeys: string[] = [],
    parents: (string | null)[] = [],
    source: { part: SchedulePart; row: InspectedScheduleRow | null }[] = [];
  const line = (values: Record<string, string>) =>
    columns.map((c) => values[c.key] ?? blank);
  for (const part of parts) {
    const base = part.window
      ? `${part.slot}|${part.window.id}`
      : String(part.slot);
    if (part.window) {
      rows.push(
        line({
          side: part.label,
          from: part.window.label,
          ...(part.totals ? totalFigures(part.totals) : { kind: "Reading…" }),
        }),
      );
      rowKeys.push(base);
      parents.push(null);
      source.push({ part, row: null });
    }
    for (const row of part.rows) {
      rows.push(
        columns.map((c) =>
          c.key === "side" ? part.label : c.value(row, o.instant),
        ),
      );
      rowKeys.push(`${base}|${row.key}`);
      parents.push(part.window ? base : null);
      source.push({ part, row });
    }
  }
  const keys = columns.map((c) => c.key),
    numeric = columns.flatMap((c, n) => (c.numeric ? [n] : []));
  // A numeric column sorts and filters on exact backend values only: a reason in its place is shown, never sorted as a number.
  const exactValues = (values: string[]) =>
    values.map((text, n) =>
      columns[n].numeric && !exact(text) ? blank : text,
    );
  const display = (values: string[]) =>
    values.map((text, n) =>
      columns[n].numeric && exact(text) ? numberText(text) : text,
    );
  // A Side read as one run is totalled below the rows; a windowed Side is totalled by its month rows instead. The label goes where it
  // shows: the Side column, or the first date column when a ticket shows one Side without it.
  const label = o.sides ? "side" : "from";
  const totals = parts
    .filter((p) => !p.window && p.totals)
    .flatMap((p) => {
      const t = p.totals!,
        named = (name: string) =>
          o.sides
            ? `${p.label} · ${name}`
            : name.replace(/^./, (c) => c.toUpperCase());
      const lines =
        t.kinds.length > 1
          ? t.kinds.map((k) => ({
              ...kindFigures(k),
              [label]: named(sentence(k.kind)),
            }))
          : [];
      return [...lines, { ...totalFigures(t), [label]: named("total") }].map(
        (values) => display(line(values)),
      );
    });
  const visible = columns.map((c, n) =>
    c.key === "side"
      ? o.sides
      : !!c.always ||
        rows.some((r, i) => source[i].row !== null && r[n] !== blank),
  );
  return {
    keys,
    headers: columns.map((c) => c.title),
    numeric,
    rows: rows.map(exactValues),
    displayRows: rows.map(display),
    rowKeys,
    parents,
    visible,
    totals,
    source,
  };
}
