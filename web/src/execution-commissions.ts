import {
  minus,
  signOf,
  signedText,
  stripSign,
  type Format,
  type StripItem,
} from "./desk-model.js";

// D494: a revision's broker commissions as the backend determined them. Amounts, dates and reasons are the backend's;
// this module only words them.
export type CommissionReason =
  | "no_broker_recorded"
  | "no_schedule_row"
  | "position_effect_missing"
  | "notional_unavailable"
  | "event_booked_future";
export type Commission = {
  kind: "clearing_commission" | "execution_commission";
  status: "determined" | "unassessed" | "undetermined";
  reason: CommissionReason | null;
  exactAmount: string | null;
  amount: string | null;
  currency: string | null;
  currencyDisplay: string | null;
  paymentDate: string | null;
  row: { id: string; revision: number; basis: string; rate: string } | null;
  cash: string | null;
  recordedAt: string | null;
};

const kinds = {
  clearing_commission: "Clearing commission",
  execution_commission: "Execution commission",
} as const;
const reasons: Record<CommissionReason, string> = {
  no_broker_recorded: "no broker is recorded on this revision",
  no_schedule_row: "no commission row covers its trade date",
  position_effect_missing:
    "its round-turn row needs an open or close position effect",
  notional_unavailable:
    "its per-notional row needs a positive notional in the row's currency",
  event_booked_future:
    "an option event booked this future; exercise and assignment fees are not supported",
};

/** Why a commission has no determined amount. */
const gap = (c: Pick<Commission, "status" | "reason">) =>
  c.status === "undetermined"
    ? "Not yet determined"
    : `Unassessed · ${reasons[c.reason!]}`;

/** One row per commission: a determined amount with its currency and due date, or why it is unassessed. */
export function commissionRows(
  list: readonly Commission[],
): [string, string][] {
  return list.map((c) => [
    kinds[c.kind],
    c.status === "determined"
      ? `${minus(c.amount!)} ${c.currencyDisplay ?? c.currency} · due ${c.paymentDate}${c.cash ? "" : " · no cash"}`
      : gap(c),
  ]);
}

/**
 * D496: a trade's commission line as a read states it: whether every applicable commission is determined, each one's state, and per
 * currency what of its commission cash is unpaid and what is paid, beside the trade's value and never part of it.
 */
export type CommissionLine = {
  complete: boolean;
  kinds: Pick<Commission, "kind" | "status" | "reason">[];
  amounts: {
    currencyReference: unknown;
    currency: string;
    unpaid: string;
    paid: string;
  }[];
};
/** The Blotter's commission totals: per currency, and how many trades' lines are incomplete. */
export type CommissionTotals = {
  currencies: {
    currencyReference: unknown;
    currency: string;
    unpaid: string;
    paid: string;
    trades: number;
  }[];
  incompleteTrades: number;
};

/** A trade's line as facts of its position: unpaid and paid per currency, then each commission that is not determined and why. */
export function commissionFacts(
  line: CommissionLine,
  money: Format,
): { label: string; text: string; unit: string | null }[] {
  return [
    ...line.amounts.flatMap((a) => [
      {
        label: "Commissions unpaid",
        text: minus(money(a.unpaid)),
        unit: a.currency,
      },
      {
        label: "Commissions paid",
        text: minus(money(a.paid)),
        unit: a.currency,
      },
    ]),
    ...line.kinds
      .filter((k) => k.status !== "determined")
      .map((k) => ({ label: kinds[k.kind], text: gap(k), unit: null })),
  ];
}

/** A trade's line in one Blotter cell: each currency's unpaid and paid amounts, marked incomplete while any commission is not determined. */
export function commissionCell(line: CommissionLine, money: Format): string {
  const text = line.amounts
    .map(
      (a) =>
        `${minus(money(a.unpaid))} ${a.currency} unpaid · ${minus(money(a.paid))} paid`,
    )
    .join("; ");
  return line.complete ? text : text ? `${text} · incomplete` : "Incomplete";
}

/**
 * The summary strip's commission figures: unpaid and paid per currency, apart from every value total, and how many trades have a
 * commission not yet determined, whose determined commissions the figures include.
 */
export function commissionStripItems(
  totals: CommissionTotals,
  money: Format,
): StripItem[] {
  const n = totals.incompleteTrades,
    reason = n
      ? {
          reason:
            n === 1
              ? "1 trade has a commission not determined"
              : `${n} trades have a commission not determined`,
        }
      : {};
  const figure = (
    label: string,
    exact: string,
    currency: string,
  ): StripItem => ({
    label,
    value: signedText(exact, money),
    exact,
    currency,
    sign: stripSign[signOf(exact)],
    state: "complete",
    ...reason,
  });
  if (!totals.currencies.length)
    return n
      ? [
          {
            label: "Commissions",
            value: "Not determined",
            state: "complete",
            ...reason,
          },
        ]
      : [];
  return totals.currencies.flatMap((t) => [
    figure("Commissions unpaid", t.unpaid, t.currency),
    figure("Commissions paid", t.paid, t.currency),
  ]);
}

/** Whether Determine commissions could settle a fee: one not yet determined, or left unassessed because no row covered it. */
export const determinable = (list: readonly Commission[] | undefined) =>
  !!list?.some(
    (c) =>
      c.status === "undetermined" ||
      (c.status === "unassessed" && c.reason === "no_schedule_row"),
  );
