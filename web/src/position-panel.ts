import { commissionFacts } from "./execution-commissions.js";
import { renderPhysicalSections } from "./physical-instrument.js";
import { replaceChangedChildren } from "./view-updates.js";
// The position's value, retained terms, each side's schedule, risk and revisions. What is shown is selected from the rows and
// reads the desk already holds; amounts stay the backend's exact strings in the backend's display text.
import {
  curvePoints,
  minus,
  quantityText,
  signOf,
  signedText,
  type CurveShape,
  type DeskRow,
  type Format,
  type Holding,
  type HoldingFormats,
} from "./desk-model.js";
import { publicText } from "./market-view.js";
import {
  adjustUnit,
  type AdjustDirection,
  type PositionAction,
} from "./position-actions.js";
import { gapsText, type LensCell, type RunGap } from "./risk-lens.js";
import { clearTabs, setupTabs, type SidePanel } from "./side-panel.js";

export const positionTabs = [
  ["terms", "Terms"],
  ["schedules", "Side schedules"],
  ["risk", "Risk"],
  ["history", "History"],
] as const;
export type PositionTab = (typeof positionTabs)[number][0];
// The Risk tab's results come from the risk run on the desk (D222), and the Risk report sets one up.
export const riskEmpty =
  "This position's risk comes from the risk run on the desk, and there is none yet. Run one from the Risk report.";

/**
 * What the run on the desk says of a position (D222): no run; a queued run under way; a run made at another close, context or books than
 * the read; one whose results are refused, or which has none, with why; a position the run leaves out, with its row's reason; or its
 * shocks, among the run's factors with results, and the parts that have none.
 */
export type PositionRisk =
  | { state: "none" }
  | { state: "running" }
  | { state: "elsewhere" }
  | { state: "failed" | "empty"; reason: string }
  | { state: "left"; reason: string }
  | { state: "outside"; covers: string }
  | {
      state: "shown";
      cell: LensCell;
      factors: number;
      gaps: readonly RunGap[];
    };
/** A figure of a shock's results: its display text, exact amount and unit, and, for a change, whether it is a gain or a loss. */
export type RiskFact = {
  label: string;
  text: string;
  exact: string;
  unit: string;
  sign?: "positive" | "negative" | "zero";
};
export type RiskTabView = {
  note: string;
  shocks: { title: string; detail: string; facts: RiskFact[] }[];
};
/**
 * The Risk tab: the results of the risk run on the desk for the position, which it says they come from; each shock that moves it, with its
 * size and unit, its base, up and down values, its changes, delta and gamma, each with its exact amount; or why it lists none. Each shock
 * is its own, and nothing is added across them; a part of the run with no results is named, and never read as moving nothing.
 */
export function riskTabView(
  risk: PositionRisk,
  formats: Pick<HoldingFormats, "money" | "factor">,
): RiskTabView {
  switch (risk.state) {
    case "none":
      return { note: riskEmpty, shocks: [] };
    case "running":
      return {
        note: "The risk run on the desk is under way: this position's results show here once it completes.",
        shocks: [],
      };
    case "elsewhere":
      return {
        note: "The risk run on the desk was made at another close, context or books than this Blotter read, so its results are not shown for this position.",
        shocks: [],
      };
    case "failed":
      return { note: risk.reason, shocks: [] };
    case "empty":
      return {
        note: `The risk run on the desk has no results. ${risk.reason}.`,
        shocks: [],
      };
    case "left":
      return {
        note: `The risk run on the desk leaves this position out, as this close cannot value it: ${risk.reason}.`,
        shocks: [],
      };
    case "outside":
      return {
        note: `This position is not in the risk run on the desk. ${risk.covers}`,
        shocks: [],
      };
  }
  const { cell, factors, gaps } = risk,
    moved = cell.shocks.length,
    from = "From the risk run on the desk: ",
    gap = gapsText(gaps);
  const several = "each on its own: nothing is added across them.",
    missing = gaps.length
      ? ` ${gap}, so no shock of ${gaps.length === 1 ? "it" : "them"} is listed.`
      : "";
  let note: string;
  if (moved === 0)
    note = gaps.length
      ? `${from}whether its shocks move this position is not known, as ${gap.charAt(0).toLowerCase()}${gap.slice(1)}.`
      : factors === 1
        ? `${from}its one shock does not move this position.`
        : `${from}none of its ${factors} shocks moves this position.`;
  else if (gaps.length)
    note =
      moved === 1
        ? `${from}one shock of the parts with results moves this position.${missing}`
        : `${from}${moved} shocks of the parts with results move this position, ${several}${missing}`;
  else
    note =
      moved === 1
        ? `${from}one of its ${factors} shocks moves this position.`
        : `${from}${moved} of its ${factors} shocks move this position, ${several}`;
  const fact = (
    label: string,
    exact: string,
    format: Format,
    unit: string,
    change = false,
  ): RiskFact => ({
    label,
    text: signedText(exact, format),
    exact,
    unit,
    ...(change ? { sign: signOf(exact) } : {}),
  });
  return {
    note,
    shocks: cell.shocks.map((s) => ({
      title: s.label,
      detail: `Shocked up and down by ±${s.bump} ${s.unit}, everything else held · ${s.measureLabel} in ${s.currency}`,
      facts: [
        fact("Base", s.base, formats.money, s.currency),
        fact("Up", s.upValue, formats.money, s.currency),
        fact("Down", s.downValue, formats.money, s.currency),
        fact("Up change", s.up, formats.money, s.currency, true),
        fact("Down change", s.down, formats.money, s.currency, true),
        fact("Delta", s.delta, formats.factor, s.deltaUnit),
        fact("Gamma", s.gamma, formats.factor, s.gammaUnit),
      ],
    })),
  };
}

/** An exact amount with its display text and sign. */
export type Signed = {
  text: string;
  exact: string;
  sign: "positive" | "negative" | "zero";
};
const signed = (exact: string, format: Format): Signed => ({
  text: signedText(exact, format),
  exact,
  sign: signOf(exact),
});

export type PositionSummary = {
  pill: DeskRow["pill"];
  reference: string;
  revision: string;
  book: string;
  market: string;
  commodity: { code: string; name: string };
  subtitle: string;
  /** The position's value with its measure, or why the close cannot value it. */
  value: { label: string; currency: string } & (
    | { amount: Signed; unavailable: null }
    | { amount: null; unavailable: string }
  );
  /**
   * The backend's mark less the price the position was done at, or nothing where the backend has none. A price move has its sign in
   * its text and no tone: which way it cuts depends on the position's direction, which the browser does not combine into a gain.
   */
  markMinusPrice: {
    text: string;
    exact: string;
    label: string;
    unit: string;
  } | null;
  facts: { label: string; text: string; unit: string | null }[];
};
/** The settlement state as the Blotter's trade columns state it. */
const settlementText = (settlement: string) =>
  publicText(settlement === "unprocessed" ? "Unprocessed" : settlement);

/**
 * The header, value and facts of a position, from its workspace row and the desk's own row for it. A position the close
 * cannot value says why in place of its value and has no mark less price: a row that has both is refused.
 */
export function positionSummary(
  h: Holding,
  row: DeskRow,
  formats: HoldingFormats,
): PositionSummary {
  if (row.unavailable !== null && h.markMinusPrice !== null)
    throw Error(
      "The Blotter returned a mark minus price for a position it cannot value.",
    );
  const label =
    row.measure === "Value excl. overdue"
      ? "Value excluding overdue cash"
      : row.measure === "PV"
        ? "Present value"
        : row.measure === "P&L"
          ? "Execution P&L"
          : row.measure;
  const value: PositionSummary["value"] =
    row.unavailable === null
      ? {
          label,
          currency: row.currency,
          amount: signed(row.value, formats.money),
          unavailable: null,
        }
      : {
          label,
          currency: row.currency,
          amount: null,
          unavailable: row.unavailable,
        };
  if (h.markMinusPrice !== null && row.priceUnit === null)
    throw Error("A mark minus price requires one explicit price unit.");
  const markMinusPrice =
    h.markMinusPrice === null
      ? null
      : {
          text: signedText(h.markMinusPrice, formats.markMinusPrice),
          exact: h.markMinusPrice,
          label: `Mark − ${row.priceLabel.toLowerCase()}`,
          unit: row.priceUnit!,
        };
  const facts: PositionSummary["facts"] = [
    ...(h.priceNavigation === false
      ? []
      : [
          // A scheduled swap whose fixed periods differ in price states none, by period, in that price unit; a swap with no fixed side has none.
          {
            label: `${row.priceLabel} price`,
            text:
              row.price !== null
                ? minus(formats.price(row.price))
                : (row.priceNote ?? "None"),
            unit:
              row.price === null && row.priceNote === null
                ? null
                : row.priceUnit,
          },
          // An option's mark is its settlement price at the close, which it is called.
          ...(row.mark !== null
            ? [
                {
                  label: row.pill === "OPT" ? "Settlement price" : "Mark",
                  text: minus(formats.mark(row.mark)),
                  unit: row.priceUnit,
                },
              ]
            : row.markNote !== null
              ? [{ label: "Mark", text: row.markNote, unit: null }]
              : []),
        ]),
    {
      label: "Quantity",
      text: quantityText(row, formats.quantity),
      unit: row.unit,
    },
    ...(h.instrumentType === "ppa" && h.unavailableReason === null
      ? [
          {
            label: "Complete PV",
            text:
              h.completePv === null
                ? "Unavailable while cash is overdue"
                : formats.money(h.completePv ?? h.presentValue!),
            unit: h.currency,
          },
          {
            label: "Overdue known",
            text: formats.money(h.overdueKnown!),
            unit: h.currency,
          },
          {
            label: "Overdue estimated",
            text: formats.money(h.overdueEstimated!),
            unit: h.currency,
          },
        ]
      : []),
    ...(typeof h.settlement === "string" && row.pill !== "OPT"
      ? [
          {
            label: "Settlement",
            text: settlementText(h.settlement),
            unit: null,
          },
        ]
      : []),
    // The trade's commissions, beside its value and never part of it (D496).
    ...(h.commissions ? commissionFacts(h.commissions, formats.money) : []),
  ];
  return {
    pill: row.pill,
    reference: row.reference,
    revision: row.revision,
    book: h.book,
    market: row.market,
    commodity: h.commodity,
    // A position with no single quantity states its note, which has no unit; a part that repeats the one before it is said once.
    subtitle: [
      row.delivery,
      row.side,
      row.quantity === null
        ? row.quantityNote
        : `${quantityText(row, formats.quantity)} ${row.unit}`,
    ]
      .filter((part, i, all) => part && part !== all[i - 1])
      .join(" · "),
    value,
    markMinusPrice,
    facts,
  };
}

const otherMarket =
  "The curve shape belongs to another market than the position.";
const ownShape = (shape: CurveShape, h: Holding) => {
  if (shape.curve !== h.curve) throw Error(otherMarket);
};
/**
 * The market and contract Open curve selects: a future is in its own contract; a swap is in the one contract of its delivery
 * period, when the curve shows exactly one, and otherwise names the curve alone.
 */
export function openCurveTarget(
  h: Holding,
  row: DeskRow,
  shape: CurveShape | string | undefined,
): { curve: string; contractId: string | null } {
  if (h.priceNavigation === false)
    throw Error("This position does not expose commodity price navigation.");
  if (typeof shape === "object") ownShape(shape, h);
  if (row.pill === "FUT") return { curve: h.curve, contractId: h.contractId };
  if (typeof shape !== "object") return { curve: h.curve, contractId: null };
  const sparkline = curvePoints(shape, row);
  return {
    curve: h.curve,
    contractId:
      sparkline.state === "drawn" && sparkline.marks.length === 1
        ? shape.points![sparkline.marks[0]].contractId
        : null,
  };
}

/** What the Terms and History tabs show of one trade revision, drawn from its editor read: titled lists of exact facts. */
export type TermSection = {
  title: string;
  rows: readonly (readonly [label: string, value: string, title?: string])[];
};
export type DetailView = {
  termsLabel?: string;
  terms: TermSection[];
  history: TermSection[];
  /** Draws the independently retained side schedules; returns their disposer. */
  schedules?: (host: HTMLElement) => () => void;
  termsContent?: (host: HTMLElement) => () => void;
  scheduleKey?: string;
  /** What the Terms tab offers beside the revision's terms, as a swap's settlement and P&L view is offered; each opens in the panel's form part. */
  actions?: readonly { id: string; label: string; run: () => void }[];
};
/** Whether the editor can amend the revision, and why not when it cannot. */
export type AmendState =
  { allowed: true; reason: null } | { allowed: false; reason: string };
/** An editor read of a trade revision: its amendment state, and the views drawn from it in the person's time zone. */
export type DetailRead = {
  amend: AmendState;
  view: (zone: string) => DetailView;
  updatesBlocked?: () => boolean;
  unsaved?: () => boolean;
  sync?: () => void;
};

/**
 * Why Amend is not offered: first that the account cannot amend, then why the revision cannot be, once the editor has been read.
 * Nothing when it can be.
 */
export function amendNote(
  accountCanAmend: boolean,
  revision: AmendState | undefined,
): string | null {
  if (!accountCanAmend)
    return "This account cannot amend trades in this market context.";
  return revision && !revision.allowed
    ? `This position cannot be amended: ${revision.reason}`
    : null;
}
/** Why a position cannot be amended from the Blotter, or null: a PPA is amended in PPA bookings; another as the head's note says, from the
 *  revision once it is read. */
export const amendRefusal = (
  instrumentType: string,
  accountCanAmend: boolean,
  revision: AmendState | undefined,
) =>
  instrumentType === "ppa"
    ? "PPA amendments and terminations are made in PPA bookings."
    : amendNote(accountCanAmend, revision);
/**
 * The head's amendment control: Amend while there is nothing against it, none, with the reason in view, when there is, and Close
 * editor for as long as the form is open, which can always be closed.
 */
export function amendControl(state: {
  accountCanAmend: boolean;
  revision: AmendState | undefined;
  editing: boolean;
}): { label: "Amend" | "Close editor" | null; note: string | null } {
  if (state.editing) return { label: "Close editor", note: null };
  const note = amendNote(state.accountCanAmend, state.revision);
  return note === null ? { label: "Amend", note: null } : { label: null, note };
}
/**
 * What Open curve says beside its button when there is no curve to open: for a position that projects from several curves together,
 * or for a market Curves & prices does not list.
 */
export const curveNote = (listed: boolean, severalCurves = false) =>
  severalCurves
    ? "This position projects from several curves, so there is no one curve to open."
    : listed
      ? null
      : "Curves & prices does not list this position's market, so there is no curve to open.";

/**
 * What the panel draws a position from: the workspace row and its desk row, how its amounts read, its
 * commodity's color, and what the risk run on screen says of it.
 */
export type PositionInput = {
  holding: Holding;
  row: DeskRow;
  formats: HoldingFormats;
  color: string;
  risk: PositionRisk;
};

function el<K extends keyof HTMLElementTagNameMap>(
  tag: K,
  className?: string,
  text?: string,
) {
  const element = document.createElement(tag);
  if (className) element.className = className;
  if (text !== undefined) element.textContent = publicText(text);
  return element;
}
const failure = (error: unknown, fallback: string) =>
  error instanceof Error ? error.message : fallback;
type Detail = { key: string; position: string } & (
  | { state: "loading"; previous?: DetailRead }
  | { state: "ready"; read: DetailRead }
  | { state: "error"; message: string }
);

/**
 * The position view over the shell's head, tab strip and tab panel. The Terms and History tabs read the trade revision once, when
 * first shown, in the market context of the desk; a read made in another context, or of another position, is dropped. Amend
 * opens the position's amendment, whose form Terms shows in place of its read view for as long as it is open.
 */
type TradeActionId = Exclude<PositionAction["id"], "amend">;
const tradeActionIds: Record<TradeActionId, string> = {
  closeOut: "close-out",
  increase: "increase",
  reduce: "reduce",
  risk: "risk",
  terminate: "terminate",
  novate: "novate",
};
export function setupPositionPanel(
  shell: Pick<SidePanel, "element" | "form" | "reveal" | "focusForm">,
  o: {
    zone: () => string;
    busy: () => boolean;
    canAmend: () => boolean;
    leave?: () => Promise<boolean>;
    tabs?: readonly PositionTab[];
    /** Whether Curves & prices lists a market: a position in one it does not list has no curve to open. */
    curveListed: (curve: string) => boolean;
    shape?: (holding: Holding) => CurveShape | string | undefined;
    /** The market context the desk reads in, as a key: a trade read belongs to one. */
    context: () => string;
    read: (h: Holding, formats: HoldingFormats) => Promise<DetailRead>;
    /**
     * The amendment of a position, whose form the page puts in the shell's form part: `open` starts it, `shown` says whether the form of
     * a position is open, and `close` ends it, asking first when it holds edits.
     */
    amendment: {
      open: (h: Holding) => void;
      shown: (h: Holding) => boolean;
      close: () => Promise<void>;
    };
    openCurve?: (curve: string, contractId: string | null) => void;
    onDenied: () => void;
    /**
     * The position's trade actions beside Amend (position-actions.ts), where the page offers them: `list` says each with its state, and
     * the rest carry one out for the position as it was when the person asked. An adjustment's quantity is the person's text, as typed.
     */
    actions?: {
      list: (h: Holding) => PositionAction[];
      closeOut: (h: Holding) => void;
      adjust: (
        h: Holding,
        direction: AdjustDirection,
        quantity: string,
      ) => void;
      risk: (h: Holding) => void;
    };
  },
) {
  let input: PositionInput | undefined,
    tab: PositionTab = "terms",
    chosen: PositionTab = "terms",
    detail: Detail | undefined,
    generation = 0,
    tabs: ReturnType<typeof setupTabs> | undefined,
    actions:
      | {
          amend: HTMLButtonElement;
          open: HTMLButtonElement;
          note: HTMLElement;
          openNote: HTMLElement;
          trade: Map<TradeActionId, HTMLButtonElement>;
          tradeNote: HTMLElement | null;
        }
      | undefined;
  // Whether the last drawing found the position's amendment open, and whether the person has just opened it, which takes focus into it.
  let amending = false,
    focusOnOpen = false,
    reading: { key: string; done: Promise<unknown> } | undefined;
  // Schedule widgets release their reads and grids when their tab or position changes.
  let drawnSchedules: (() => void) | undefined,
    drawnScheduleKey: string | undefined,
    drawnTab: PositionTab | undefined;
  const takeDownSchedules = () => {
    drawnSchedules?.();
    drawnSchedules = undefined;
    drawnScheduleKey = undefined;
    drawnTab = undefined;
  };
  const view = () => shell.element("view");
  const positionKey = (at: PositionInput) =>
    JSON.stringify([
      at.holding.tradeId,
      at.holding.bindingId,
      at.holding.revision,
      at.holding.instrumentType,
    ]);
  const positionOf = (h: Holding) => `${h.tradeId}:${h.bindingId}`;
  const key = (at: PositionInput) =>
    JSON.stringify([positionKey(at), o.context()]);
  async function selectTab(id: string) {
    tabs?.mark(tab);
    if (id === tab || o.busy()) return;
    const started = generation;
    if (
      detail?.state === "ready" &&
      detail.read.unsaved?.() &&
      (!o.leave || !(await o.leave()))
    )
      return;
    if (started !== generation) return;
    chosen = tab = id as PositionTab;
    tabs?.mark(tab);
    paint();
    shell.element("body").scrollTop = 0;
  }

  function status(text: string, className = "side-panel-status") {
    const p = el("p", className, text);
    p.setAttribute("role", "status");
    return p;
  }
  function drawHead(at: PositionInput, now: PositionSummary) {
    shell
      .element("head")
      .classList.toggle("schedule-header", tab === "schedules");
    const kicker = el("div", "side-panel-kicker");
    kicker.append(
      el("span", `desk-pill desk-pill-${now.pill.toLowerCase()}`, now.pill),
      el("span", "side-panel-reference", now.reference),
      el("span", "side-panel-meta", `Revision ${now.revision} · ${now.book}`),
    );
    const title = el("h2", "side-panel-title"),
      dot = el("i", "commodity-dot");
    dot.style.background = at.color;
    dot.title = publicText(now.commodity.name);
    title.id = "side-panel-title";
    title.append(dot, el("span", undefined, now.market));
    const value = el("div", "side-panel-value"),
      figure = el("div", "side-panel-figure");
    figure.append(el("span", "side-panel-label", now.value.label));
    if (now.value.amount !== null) {
      const amount = el("p", "kpi-value"),
        text = el("span", "kpi-figure", now.value.amount.text);
      amount.dataset.sign = now.value.amount.sign;
      amount.title = publicText(
        `${now.value.amount.exact} ${now.value.currency}`,
      );
      amount.append(text, " ", el("small", undefined, now.value.currency));
      figure.append(amount);
    } else
      figure.append(
        el("p", "desk-chip", "Not valued"),
        el("p", "side-panel-reason", now.value.unavailable),
      );
    value.append(figure);
    if (now.markMinusPrice) {
      const delta = el("div", "side-panel-delta"),
        amount = el("b", undefined, now.markMinusPrice.text);
      delta.title = publicText(
        `${now.markMinusPrice.exact} ${now.markMinusPrice.unit}`,
      );
      delta.append(
        el("span", "side-panel-label", now.markMinusPrice.label),
        amount,
        el("small", undefined, now.markMinusPrice.unit),
      );
      value.append(delta);
    }
    const row = el("div", "side-panel-actions"),
      amend = el("button", o.actions ? "secondary" : undefined, "Amend"),
      open = el("button", "secondary", "Open curve"),
      note = el("p", "field-help side-panel-note"),
      openNote = el("p", "field-help side-panel-note");
    amend.type = open.type = "button";
    amend.id = "side-panel-amend";
    open.id = "side-panel-open-curve";
    note.id = "side-panel-amend-note";
    openNote.id = "side-panel-open-curve-note";
    note.hidden = openNote.hidden = true;
    amend.onclick = () => {
      if (o.amendment.shown(at.holding)) void o.amendment.close().then(sync);
      else o.amendment.open(at.holding);
    };
    open.onclick = () => {
      const target = openCurveTarget(at.holding, at.row, o.shape?.(at.holding));
      o.openCurve?.(target.curve, target.contractId);
    };
    // The trade actions the page offers sit around Amend in the order a trader reads them; the events not yet supported come last.
    const listed =
        o.actions?.list(at.holding).filter((action) => action.id !== "amend") ??
        [],
      tradeNote = el("p", "field-help side-panel-note");
    tradeNote.id = "side-panel-actions-note";
    tradeNote.hidden = true;
    const tradeButton = (action: PositionAction) => {
      const button = el(
        "button",
        action.state.kind === "soon" ? "ticket-soon" : "secondary",
        action.label,
      );
      button.type = "button";
      button.id = `side-panel-${tradeActionIds[action.id as TradeActionId]}`;
      if (action.state.kind === "soon") {
        button.disabled = true;
        button.setAttribute("aria-disabled", "true");
        button.title = `${action.label} is not offered yet.`;
        button.append(el("span", "ticket-soon-tag", "Coming soon"));
      }
      return button;
    };
    const before = listed.filter((a) => a.id === "closeOut").map(tradeButton),
      after = listed
        .filter((a) => a.id !== "closeOut" && a.state.kind !== "soon")
        .map(tradeButton),
      soon = listed.filter((a) => a.state.kind === "soon").map(tradeButton);
    row.append(...before, amend, ...after, open, ...soon);
    const parts = o.actions
      ? [
          kicker,
          title,
          el("p", "side-panel-sub", now.subtitle),
          value,
          row,
          adjustForm,
          tradeNote,
          note,
          openNote,
        ]
      : [
          kicker,
          title,
          el("p", "side-panel-sub", now.subtitle),
          value,
          row,
          note,
          openNote,
        ];
    replaceChangedChildren(shell.element("head"), parts, true);
    const head = shell.element("head"),
      found = <T extends HTMLElement>(id: string) =>
        head.querySelector<T>("#" + id);
    const trade = new Map<TradeActionId, HTMLButtonElement>();
    for (const action of listed) {
      const button = found<HTMLButtonElement>(
        `side-panel-${tradeActionIds[action.id as TradeActionId]}`,
      );
      if (button) trade.set(action.id as TradeActionId, button);
    }
    const run = (id: TradeActionId) => () => {
      if (!input || o.busy()) return;
      if (id === "closeOut") o.actions!.closeOut(input.holding);
      else if (id === "risk") o.actions!.risk(input.holding);
      else if (id === "increase" || id === "reduce") askQuantity(id);
    };
    for (const [id, button] of trade) button.onclick = run(id);
    actions = {
      amend: found<HTMLButtonElement>("side-panel-amend")!,
      open: found<HTMLButtonElement>("side-panel-open-curve")!,
      note: found("side-panel-amend-note")!,
      openNote: found("side-panel-open-curve-note")!,
      trade,
      tradeNote: found("side-panel-actions-note"),
    };
  }
  // The one row an adjustment's quantity is asked in, under the buttons: it is the panel's own and outlives each drawing of the head, so
  // that what the person has typed stays while the same position is drawn again. It is of the position as it was when the person asked,
  // and is given up when the adjustment is no longer offered.
  const adjustForm = el("form", "side-panel-adjust"),
    adjustLabel = el("label"),
    adjustQuantity = el("input"),
    adjustSubmit = el("button", undefined, "Draft trade"),
    adjustCancel = el("button", "secondary", "Cancel"),
    adjustNote = el("p", "field-help side-panel-adjust-note");
  adjustForm.id = "side-panel-adjust";
  adjustForm.hidden = true;
  adjustQuantity.id = "side-panel-adjust-quantity";
  adjustLabel.htmlFor = adjustQuantity.id;
  adjustQuantity.required = true;
  adjustQuantity.inputMode = "decimal";
  adjustQuantity.autocomplete = "off";
  adjustQuantity.maxLength = 64;
  adjustSubmit.type = "submit";
  adjustSubmit.id = "side-panel-adjust-submit";
  adjustCancel.type = "button";
  adjustCancel.id = "side-panel-adjust-cancel";
  adjustNote.id = "side-panel-adjust-note";
  adjustNote.setAttribute("role", "alert");
  adjustNote.hidden = true;
  adjustForm.append(
    adjustLabel,
    adjustQuantity,
    adjustSubmit,
    adjustCancel,
    adjustNote,
  );
  let adjusting: { direction: AdjustDirection; holding: Holding } | undefined;
  function sayRefusal(reason: string | null) {
    adjustNote.hidden = reason === null;
    adjustNote.textContent = reason === null ? "" : publicText(reason);
    if (reason === null) adjustQuantity.removeAttribute("aria-describedby");
    else adjustQuantity.setAttribute("aria-describedby", adjustNote.id);
  }
  function endAdjusting() {
    adjusting = undefined;
    adjustForm.hidden = true;
    adjustQuantity.value = "";
    sayRefusal(null);
  }
  function askQuantity(direction: AdjustDirection) {
    if (!input || !o.actions) return;
    const action = o.actions
      .list(input.holding)
      .find((a) => a.id === direction);
    if (action?.state.kind !== "enabled") return;
    adjusting = { direction, holding: input.holding };
    adjustLabel.textContent = publicText(
      `${action.label.replace(/…$/, "")}: quantity in ${adjustUnit(input.holding)}`,
    );
    sayRefusal(null);
    adjustForm.hidden = false;
    adjustQuantity.focus();
    adjustQuantity.select();
  }
  adjustCancel.onclick = () => {
    const back = adjusting && actions?.trade.get(adjusting.direction);
    endAdjusting();
    back?.focus();
  };
  adjustForm.onsubmit = (event) => {
    event.preventDefault();
    if (!adjusting || o.busy() || !o.actions) return;
    const asked = adjusting,
      quantity = adjustQuantity.value;
    endAdjusting();
    o.actions.adjust(asked.holding, asked.direction, quantity);
  };
  function drawRisk(host: HTMLElement, at: PositionInput) {
    const view = riskTabView(at.risk, at.formats);
    host.append(status(view.note));
    for (const shock of view.shocks) {
      const section = el("section", "side-panel-section side-risk-shock"),
        facts = el("dl", "side-panel-facts");
      for (const fact of shock.facts) {
        const item = el("div", "side-panel-fact"),
          text = el("dd"),
          figure = el("b", undefined, fact.text);
        figure.title = fact.exact;
        if (fact.sign) figure.dataset.sign = fact.sign;
        text.append(figure, " ", el("small", undefined, fact.unit));
        item.append(el("dt", undefined, fact.label), text);
        facts.append(item);
      }
      section.append(
        el("h3", undefined, shock.title),
        el("p", "field-help", shock.detail),
        facts,
      );
      host.append(section);
    }
  }
  function drawFacts(host: HTMLElement, now: PositionSummary) {
    const facts = el("dl", "side-panel-facts");
    for (const fact of now.facts) {
      const item = el("div", "side-panel-fact"),
        text = el("dd");
      text.append(
        el("b", undefined, fact.text),
        ...(fact.unit ? [" ", el("small", undefined, fact.unit)] : []),
      );
      item.append(el("dt", undefined, fact.label), text);
      facts.append(item);
    }
    host.append(facts);
  }
  // Terms and History are lists of titled sections of label and value rows, which fit the panel's width.
  function drawDetail(host: HTMLElement, at: PositionInput) {
    if (detail?.key !== key(at)) void load();
    if (
      !detail ||
      (detail.state === "loading" && (!detail.previous || tab !== "terms"))
    )
      return void host.append(status("Loading…"));
    if (detail.state === "error") {
      const retry = el("button", "secondary", "Retry");
      retry.type = "button";
      retry.id = "side-panel-retry";
      retry.onclick = () => void load();
      return void host.append(
        status(detail.message, "side-panel-status side-panel-error"),
        retry,
      );
    }
    const refreshing = detail.state === "loading",
      read = (detail.state === "ready" ? detail.read : detail.previous!).view(
        o.zone(),
      );
    const primary = shell
      .element("tabs")
      .querySelector<HTMLButtonElement>('[id$="-terms"]');
    if (primary) primary.textContent = read.termsLabel ?? "Terms";
    if (tab === "terms" && read.actions?.length) {
      const row = el("div", "side-panel-actions side-panel-terms-actions");
      for (const action of read.actions) {
        const button = el("button", "secondary", action.label);
        button.type = "button";
        button.id = action.id;
        button.disabled = o.busy() || refreshing;
        button.onclick = () => action.run();
        row.append(button);
      }
      host.append(row);
    }
    if (tab === "schedules") {
      if (read.schedules) {
        const schedules = el("div", "position-side-schedules");
        host.append(schedules);
        drawnSchedules = read.schedules(schedules);
        drawnTab = tab;
      } else
        host.append(
          status("No side schedule view is available for this instrument."),
        );
    } else
      renderPhysicalSections(host, tab === "terms" ? read.terms : read.history);
    if (refreshing) host.append(status("Refreshing position details…"));
  }
  function drawBody(at: PositionInput, now: PositionSummary) {
    const host = view();
    const scheduleKey =
      tab === "schedules" && detail?.state === "ready" && detail.key === key(at)
        ? detail.read.view(o.zone()).scheduleKey
        : undefined;
    if (scheduleKey !== undefined && drawnScheduleKey === key(at) + scheduleKey)
      return;
    const ready =
        detail?.state === "ready" && detail.key === key(at)
          ? detail.read
          : undefined,
      read = ready?.view(o.zone());
    const retained =
      detail?.state === "ready"
        ? detail.read
        : detail?.state === "loading"
          ? detail.previous
          : undefined;
    if (
      drawnSchedules &&
      drawnTab === tab &&
      detail?.position === positionKey(at) &&
      retained?.updatesBlocked?.()
    )
      return;
    takeDownSchedules();
    // The amendment's form is the Terms tab's content while it is open: the other tabs keep it, and its edits, out of sight. Travelling
    // along the tabs back to it is not opening it, so only an Amend press takes focus into it, into its first control.
    const form = tab === "terms" && amending;
    shell.form(form);
    if (form) {
      if (focusOnOpen) {
        focusOnOpen = false;
        shell.reveal();
        shell.focusForm();
      }
      return;
    }
    if (tab === "schedules") {
      host.replaceChildren();
      drawDetail(host, at);
      drawnScheduleKey =
        scheduleKey === undefined ? undefined : key(at) + scheduleKey;
    } else {
      const next = el("div");
      if (tab === "risk") drawRisk(next, at);
      else {
        if (tab === "terms") drawFacts(next, now);
        drawDetail(next, at);
      }
      replaceChangedChildren(host, [...next.childNodes], true);
      if (tab === "terms" && read?.termsContent) {
        drawnSchedules = read.termsContent(host);
        drawnTab = tab;
      }
    }
  }
  // Keyboard focus. A control of the panel that has it when the page goes busy is disabled with the rest of the page, and the browser
  // drops focus a moment later without a word; a redraw replaces the control that has it. So the id of the control that has focus is
  // kept while the page is busy or the panel is drawn again, and focus goes back to the control of that id once it is enabled, if
  // nothing else has taken focus by then.
  const controlParts = () => [
    shell.element("head"),
    shell.element("tabs"),
    shell.element("body"),
  ];
  let held: string | undefined;
  const focusLost = () => {
    const active = document.activeElement;
    return (
      active === null ||
      active === document.body ||
      active === document.documentElement
    );
  };
  // The control of the panel that has keyboard focus now.
  function focused() {
    const active = document.activeElement;
    return active instanceof HTMLElement &&
      active.id &&
      controlParts().some((part) => part.contains(active))
      ? active.id
      : undefined;
  }
  function refocus() {
    if (held === undefined || o.busy()) return;
    // An inline detail is detached while its grid row is rebuilt. Keep its
    // control until the row is attached and the busy grid becomes interactive.
    if (controlParts().some((part) => !part.isConnected)) return;
    const control = document.getElementById(held);
    // A control that is disabled while the page is busy is waited for; one that is gone, or focus that has moved, ends the wait.
    if (
      control &&
      controlParts().some((part) => part.contains(control)) &&
      focusLost()
    ) {
      if ((control as HTMLButtonElement).disabled) return;
      if (control.closest("[inert]")) return;
      control.focus({ preventScroll: true });
    }
    held = undefined;
  }
  // A position the panel cannot draw says so in place of its content: the page never keeps a half-drawn panel.
  function paint() {
    if (!input) return;
    const keep = focused() ?? held;
    try {
      const now = positionSummary(input.holding, input.row, input.formats);
      amending = o.amendment.shown(input.holding);
      drawHead(input, now);
      drawBody(input, now);
    } catch (error) {
      actions = undefined;
      takeDownSchedules();
      shell.form(false);
      shell.element("head").replaceChildren();
      view().replaceChildren(
        status(
          failure(error, "The position could not be shown."),
          "side-panel-status side-panel-error",
        ),
      );
    }
    sync();
    held = keep;
    refocus();
  }
  // Reads the trade revision of the position and draws it. Resolves to why it could not be read, or to nothing; it never rejects.
  function load(): Promise<unknown> {
    const at = input!,
      started = ++generation,
      position = positionKey(at);
    const previous =
      detail?.position === position
        ? detail.state === "ready"
          ? detail.read
          : detail.state === "loading"
            ? detail.previous
            : undefined
        : undefined;
    const loading: Detail = {
      key: key(at),
      position,
      state: "loading",
      previous,
    };
    detail = loading;
    const current = () => {
      if (started !== generation || !input) return false;
      try {
        return loading.key === key(input);
      } catch {
        return false;
      }
    };
    const done = (async () => {
      try {
        const read = await o.read(at.holding, at.formats);
        if (!current()) return;
        detail = { key: loading.key, position, state: "ready", read };
      } catch (error) {
        if (!current()) return;
        if ((error as { code?: string }).code === "access_denied") {
          o.onDenied();
          return error;
        }
        detail = {
          key: loading.key,
          position,
          state: "error",
          message: failure(error, "The trade could not be read."),
        };
        paint();
        return error;
      }
      paint();
    })();
    reading = { key: loading.key, done };
    return done;
  }
  function sync() {
    if (detail?.state === "ready") detail.read.sync?.();
    if (!input || !actions) return;
    const at = input,
      editing = o.amendment.shown(at.holding);
    // The amendment opened or closed, by the panel's own button or by the page: Terms shows its form, or its read view again.
    if (editing !== amending) {
      if (editing) {
        tab = "terms";
        tabs?.mark("terms");
        focusOnOpen = true;
      }
      paint();
      return;
    }
    const revision =
      detail?.state === "ready" && detail.key === key(at)
        ? detail.read.amend
        : undefined;
    const control = amendControl({
      accountCanAmend: o.canAmend(),
      revision,
      editing,
    });
    if (o.busy()) held = focused() ?? held;
    actions.amend.hidden = control.label === null;
    if (control.label !== null) actions.amend.textContent = control.label;
    actions.amend.disabled = o.busy();
    for (const button of view().querySelectorAll<HTMLButtonElement>(
      ".side-panel-terms-actions button",
    ))
      button.disabled =
        o.busy() || detail?.state === "loading" || detail?.key !== key(at);
    actions.note.hidden = control.note === null;
    actions.note.textContent =
      control.note === null ? "" : publicText(control.note);
    const several = at.row.severalCurves,
      listed = !several && o.curveListed(at.holding.curve);
    actions.open.hidden = !o.openCurve || at.holding.priceNavigation === false;
    actions.open.disabled =
      o.busy() || !listed || at.holding.priceNavigation === false;
    say(
      actions.openNote,
      actions.open,
      o.openCurve && at.holding.priceNavigation !== false
        ? curveNote(listed, several)
        : null,
    );
    syncTradeActions(at);
    if (!o.busy()) refocus();
  }
  // Each trade action as the page says it is now: offered, or disabled with its reason as its tip and in the line under the buttons.
  function syncTradeActions(at: PositionInput) {
    if (!actions || !o.actions) return;
    const reasons: string[] = [];
    for (const action of o.actions.list(at.holding)) {
      const button = actions.trade.get(action.id as TradeActionId);
      if (!button || action.state.kind === "soon") continue;
      const reason =
        action.state.kind === "disabled" ? action.state.reason : null;
      button.disabled = o.busy() || reason !== null;
      button.title = reason === null ? "" : publicText(reason);
      if (reason === null) button.removeAttribute("aria-describedby");
      else {
        button.setAttribute("aria-describedby", "side-panel-actions-note");
        if (!reasons.includes(reason)) reasons.push(reason);
      }
    }
    if (actions.tradeNote) {
      actions.tradeNote.hidden = reasons.length === 0;
      actions.tradeNote.textContent = publicText(reasons.join(" "));
    }
    // The quantity is asked only of a position that is still shown and whose adjustment is still offered.
    if (
      adjusting &&
      (positionOf(adjusting.holding) !== positionOf(at.holding) ||
        o.actions.list(at.holding).find((a) => a.id === adjusting!.direction)
          ?.state.kind !== "enabled")
    )
      endAdjusting();
    for (const control of [adjustQuantity, adjustSubmit, adjustCancel])
      control.disabled = o.busy();
  }
  // Shows a reason beside a button, and points the button at it for assistive technology; nothing shown and nothing pointed at for none.
  function say(note: HTMLElement, control: HTMLElement, reason: string | null) {
    note.hidden = reason === null;
    note.textContent = reason === null ? "" : publicText(reason);
    if (reason === null) control.removeAttribute("aria-describedby");
    else control.setAttribute("aria-describedby", note.id);
  }
  return {
    /**
     * Shows a position on its requested tab, or on the tab last chosen, Terms at first: a trader moving between positions keeps reading
     * the same tab of each. A position without Side schedules has no tab for them and opens on Terms, and the tab chosen comes back on
     * the next position that has it.
     */
    show(next: PositionInput, requested?: PositionTab) {
      const sides = next.holding.sideSchedules;
      if (typeof sides !== "boolean")
        throw Error(
          "The Blotter returned a position that does not say whether it has Side schedules.",
        );
      const available = positionTabs.filter(
          ([id]) =>
            (!o.tabs || o.tabs.includes(id)) && (id !== "schedules" || sides),
        ),
        start =
          requested ?? (chosen === "schedules" && !sides ? "terms" : chosen);
      if (!available.some(([id]) => id === start))
        throw Error("Choose an available position tab.");
      if (requested) chosen = requested;
      if (input && positionOf(input.holding) !== positionOf(next.holding))
        endAdjusting();
      input = next;
      tab = start;
      detail = undefined;
      held = undefined;
      generation++;
      tabs = setupTabs(shell.element("tabs"), available, {
        label: "Position details",
        panel: shell.element("body"),
        selected: start,
        select: (id) => void selectTab(id),
      });
      paint();
    },
    /** Whether the revision of this position the panel has read can be amended, once read; nothing for another position or before. */
    amendState(h: Holding): AmendState | undefined {
      return input &&
        input.holding.tradeId === h.tradeId &&
        input.holding.bindingId === h.bindingId &&
        detail?.state === "ready" &&
        detail.key === key(input)
        ? detail.read.amend
        : undefined;
    },
    /** Draws the same position again from a newer read of the desk. */
    update(next: PositionInput) {
      input = next;
      paint();
    },
    /** Reads again what the panel has read of its position, in the market context the desk reads in now, and says why it cannot. */
    async reload() {
      if (!input || detail === undefined) return;
      const failed = await (detail.state === "loading" &&
      reading?.key === key(input)
        ? reading.done
        : load());
      if (failed) throw failed;
    },
    /** Forgets the position: the panel is closed or left, or the reads it was drawn from no longer stand. */
    clear() {
      input = undefined;
      actions = undefined;
      detail = undefined;
      held = undefined;
      tabs = undefined;
      amending = focusOnOpen = false;
      generation++;
      endAdjusting();
      view().inert = false;
      takeDownSchedules();
      view().replaceChildren();
      shell.element("head").replaceChildren();
      clearTabs(shell.element("tabs"), shell.element("body"));
    },
    sync,
    /** Asks the quantity of an adjustment of the position shown, as its button does: for the row menu's item. */
    adjust(direction: AdjustDirection) {
      askQuantity(direction);
    },
    /**
     * Says why the backend refused an adjustment beside the quantity that was asked, in its row, for the person to correct. False where
     * the adjustment is no longer offered for the position shown: the reason is then the page's to say.
     */
    refuseAdjustment(
      direction: AdjustDirection,
      quantity: string,
      reason: string,
    ): boolean {
      askQuantity(direction);
      if (adjusting?.direction !== direction) return false;
      adjustQuantity.value = quantity;
      sayRefusal(reason);
      adjustQuantity.select();
      return true;
    },
    block(value: boolean) {
      if (value) held = focused() ?? held;
      view().inert = value;
      if (!value) refocus();
    },
    /** Completed read-only details can remain hidden until their Blotter passes its next freshness check. */
    retainable: () =>
      !!input &&
      detail?.state === "ready" &&
      detail.key === key(input) &&
      !amending &&
      !detail.read.unsaved?.() &&
      !detail.read.updatesBlocked?.(),
    /** Only edits enter the leave guard; transient reads do not. */
    unsaved: () => detail?.state === "ready" && !!detail.read.unsaved?.(),
    /** Keep a rendered operational edit or unresolved write in place. */
    updatesBlocked: () =>
      detail?.state === "ready" && !!detail.read.updatesBlocked?.(),
  };
}
