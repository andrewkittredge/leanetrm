import { referenceName, displayName, distinctChoices } from "./market-view.js";
import {
  swingContractDetails,
  swingDetails,
  type SwingContract,
  type SwingReport,
} from "./ticket-swing.js";
import type { TicketTermSection, TermSectionId } from "./ticket-types.js";
import { scheduleMembers } from "./ticket-schedule-members.js";
import {
  termFieldKey,
  fieldVisible,
  termFieldVisible,
  termValue,
} from "./ticket-model.js";
import { sideNavigation } from "./side-navigation.js";
import {
  sideCalendar,
  referenceCalendarChoices,
  type SideCalendarPolicy,
} from "./side-calendar.js";
import { paymentDateInput, displayPaymentDate } from "./payment-date.js";
import { facilityAllocationTrack } from "./facility-allocation-track.js";
import type {
  ExerciseGroup,
  ImbalanceReportRow,
  TicketScheduleEntry,
  FacilityAllocationTrack,
  ScheduleView,
  TicketChoice,
  TicketDescription,
  TicketField,
  TicketLink,
  TicketSummary,
  TradeActions,
} from "./ticket-types.js";
import {
  addSide,
  removeSide,
  type FieldValue,
  type TicketSide,
  type TicketState,
} from "./ticket-model.js";
import {
  numberText,
  resolvedUnit,
  scheduleGridData,
  scheduleTabs,
  sideKind,
  type ScheduleSide,
} from "./schedule-grid.js";
import {
  emptyGridLayout,
  renderDataGrid,
  sideColour,
  type GridHandle,
} from "./data-grid.js";
import { reasonOf } from "./ticket-preview.js";
import {
  imbalanceStateText,
  incompleteText,
  exerciseStateText,
  measureLines,
  type GasMeasures,
} from "./lifecycle-text.js";
import { sideCardHeader } from "./side-card.js";
import { localTimeValue } from "./user-time.js";
import {
  renderInstrumentSides,
  requireInstrumentSideGroups,
  type InstrumentSideGroup,
} from "./instrument-sides.js";
import {
  ticketFieldGroups,
  requireSideGroupMappings,
  type TicketFieldGroup,
} from "./ticket-field-groups.js";

// Draws a deal ticket from its backend description, the model's state and the latest preview: the trade strip, one card per side whose
// common band rows line up across the cards, and the schedule panel. Every value, aggregate and refusal is the backend's or the model's;
// the view only lays them out and reports what the person does.
export type TicketStatus = {
  kind: "current" | "updating" | "stale" | "refused";
  text: string;
};
export type TicketEvents = {
  calendar?(side: string, policy: SideCalendarPolicy): void;
  edit(side: string | null, field: string, value: string): void;
  editLocal(side: string | null, field: string, local: string): void;
  accept(side: string | null, field: string): void;
  selectSide(code: string): void;
  tab(id: string): void;
  level(l: string): void;
  toggle(row: string, open: boolean): void;
  addSide(kind: string): void;
  removeSide(code: string): void;
  preview(): void;
  book(): void;
  addTerm?(section: TermSectionId): void;
  editTerm?(
    section: TermSectionId,
    row: number,
    id: string,
    value: string | string[],
  ): void;
  removeTerm?(section: TermSectionId, row: number): void;
  enter(side: string, day: string, value: string): void;
  entryValue(field: string, value: string): void;
  record(): void;
  cancelEntry(): void;
  checkEntry(): void;
  retryEntry(): void;
  amend?(): void;
};
// A day's entry in a side's tab, as the person fills in its record: the fields the record takes, their values and choices, whether a record
// awaits its outcome (then only Check and Retry are offered) or is being sent, and what the last attempt said.
export type TicketEntry = {
  side: string;
  day: string;
  fields: TicketField[];
  values: Record<string, string>;
  choices: Record<string, TicketChoice[]>;
  pending: boolean;
  sending: boolean;
  text: string;
};
// fieldErrors and choices are keyed by the field id for a trade field and by "<side code>.<field id>" for a side field. Under the chosen
// level every schedule row is open but those in `closed`, the rows the person closed. quantityUnit is the unit the schedule's preview resolved,
// and instant the page's formatter for the instants the ticket shows. links are the schedule's quantity links, and entry the day entry open, if any.
export type TicketView = {
  scheduleEntries?: TicketScheduleEntry[];
  imbalanceRows?: ImbalanceReportRow[];
  unassessedDays?: number;
  state: TicketState;
  sideLabels?: Readonly<Record<string, string>>;
  groupedEntry?: boolean;
  mode: "new" | "booked" | "amend";
  presentation?: "schedules" | "terms";
  actions: TradeActions | null;
  schedule: ScheduleView | null;
  quantityUnit: string | null;
  instant: (at: string) => string;
  zone: string;
  previous: ScheduleView | null;
  summaries: TicketSummary[];
  links: TicketLink[];
  entry: TicketEntry | null;
  sideSchedule?: (host: HTMLElement, side: TicketSide) => () => void;
  facilityAllocations?: FacilityAllocationTrack[];
  sideGroups?: InstrumentSideGroup[];
  sideGroupsReason?: string | null;
  // A booked started-delivery gas trade's measures, with the currency its figures are in; none for any other trade.
  measures?: GasMeasures | null;
  currency?: string;
  groups?: ExerciseGroup[];
  swingContract?: SwingContract;
  swingRights?: SwingReport[];
  knownAt?: string;
  exerciseAction?: (host: HTMLElement) => void;

  status: TicketStatus;
  fieldErrors: Record<string, string>;
  choices: Record<string, TicketChoice[]>;
  selectedSide: string | null;
  tab: string;
  level: string;
  closed: ReadonlySet<string>;
  on: TicketEvents;
};

// The common band's rows, in order: TicketBand.Rows in TicketDescriptions.cs.
const band = [
  "direction",
  "start",
  "end",
  "product",
  "quantity",
  "price",
  "payment",
];
const levelLabels: Readonly<Record<string, string>> = {
  term: "Whole term",
  month: "Month",
  day: "Day",
  hour: "Hour",
};
const ownershipFields = new Set([
  "book",
  "legal_entity",
  "counterparty",
  "trade_date",
]);

// Order only fields in this group; dependencies in the common band already appear above it.
function dependencyOrder(fields: TicketField[]): TicketField[] {
  const ordered: TicketField[] = [],
    done = new Set<string>(),
    visiting = new Set<string>(),
    byId = new Map(fields.map((f) => [f.id, f]));
  const visit = (f: TicketField) => {
    if (done.has(f.id)) return;
    if (visiting.has(f.id))
      throw Error(`Cyclic field dependency at '${f.id}'.`);
    visiting.add(f.id);
    for (const id of f.dependsOn) {
      const prerequisite = byId.get(id);
      if (prerequisite) visit(prerequisite);
    }
    visiting.delete(f.id);
    done.add(f.id);
    ordered.push(f);
  };
  for (const f of fields) visit(f);
  return ordered;
}

export function bandRows(d: TicketDescription, kinds: string[]): string[] {
  const used = new Set(
    kinds.flatMap((kind) =>
      sideKind(d, kind).fields.flatMap((f) =>
        f.state === "soon" || f.band === null ? [] : [f.band],
      ),
    ),
  );
  for (const row of used)
    if (!band.includes(row))
      throw Error(`Field band '${row}' is not a common band row.`);
  return band.filter((row) => used.has(row));
}

function el<K extends keyof HTMLElementTagNameMap>(
  tag: K,
  className?: string,
  text?: string,
) {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text !== undefined) node.textContent = text;
  return node;
}
const button = (className: string, text: string, click: () => void) => {
  const b = el("button", className, text);
  b.type = "button";
  b.onclick = () => click();
  return b;
};
// What the model refuses, as the reason an action is unavailable; null when it is allowed.
const refusal = (attempt: () => unknown) => {
  try {
    attempt();
    return null;
  } catch (error) {
    return reasonOf(error);
  }
};
const sideName = (d: TicketDescription, side: TicketSide) =>
  `${sideKind(d, side.kind).pill} · ${side.code}`;
const soonTag = () => el("span", "ticket-soon-tag", "Coming soon");
// A coming-soon side kind or tab: greyed, never pressed, with its hover text saying what it will do.
function soonButton(b: HTMLButtonElement, soon: string) {
  b.classList.add("ticket-soon");
  b.disabled = true;
  b.setAttribute("aria-disabled", "true");
  b.title = soon;
  b.onclick = null;
  b.append(soonTag());
  return b;
}

// These lists contain authored reference names. Formula, symbol and other exact-value lists keep their captions.
const namedChoiceLists = new Set([
  "books",
  "legal_entities",
  "counterparties",
  "gas_setups",
  "pricing_indices",
  "pipelines",
  "zones",
  "delivery_points",
  "gas_products",
  "usage_tariffs",
  "forecast_curves",
]);

// A date-time is entered as a local time in the user's zone; the controller resolves it to the instant the ticket holds.
function editor(
  f: TicketField,
  value: string,
  choices: TicketChoice[] | undefined,
  edit: (value: string) => void,
  zone?: string,
  editLocal?: (local: string) => void,
) {
  if (f.type === "payment_date") {
    const input = el("input", "ticket-control");
    input.type = "date";
    input.setAttribute("aria-label", f.label);
    const payment = paymentDateInput(input);
    if (value) payment.set(value);
    input.onchange = () => {
      if (!input.value) {
        edit("");
        return;
      }
      void payment.instant().then(edit);
    };
    return input;
  }
  if (f.type === "datetime" && zone && editLocal) {
    // A retained no-date selection can become invalid under a new description.
    // Leave the control empty; the backend must refuse it until explicitly entered.
    const absent = value === "none";
    const input = el("input", "ticket-control");
    input.type = "datetime-local";
    input.value = value && !absent ? localTimeValue(value, zone) : "";
    input.setAttribute("aria-label", `${f.label} · ${zone}`);
    input.onchange = () => editLocal(input.value);
    if (!f.allowNotApplicable) return input;
    const wrapper = el("div", "ticket-datetime"),
      label = el("label", "ticket-date-applicability"),
      none = el("input");
    none.type = "checkbox";
    none.checked = absent;
    none.dataset.role = "not-applicable";
    none.setAttribute("aria-label", `${f.label} · Not applicable`);
    none.onchange = () => edit(none.checked ? "none" : "");
    input.disabled = absent;
    label.append(none, "Not applicable");
    wrapper.append(input, label);
    return wrapper;
  }
  let control: HTMLInputElement | HTMLSelectElement;
  if (f.type === "choice") {
    const named = namedChoiceLists.has(f.choices ?? ""),
      select = el("select", "ticket-control"),
      options = [
        { value: "", label: "Choose…" },
        ...(choices ?? []).map((c) =>
          named ? { ...c, label: displayName(c.label) } : c,
        ),
      ];
    // A value the current choices do not list (a booked or looked-up value) stays shown as it is, never silently emptied.
    if (value && !options.some((c) => c.value === value))
      options.push({ value, label: value });
    for (const c of named ? distinctChoices(options) : options) {
      const option = el("option", undefined, c.label);
      option.value = c.value;
      select.append(option);
    }
    control = select;
  } else {
    const input = el("input", "ticket-control");
    input.type = f.type === "date" ? "date" : "text";
    if (f.type === "decimal") input.inputMode = "decimal";
    control = input;
  }
  control.value = value;
  control.setAttribute("aria-label", f.label);
  control.onchange = () => edit(control.value);
  return control;
}

const choiceText = (
  value: string,
  unit: string | null,
  choices: TicketChoice[] | undefined,
  named = false,
) => {
  const choice = choices?.find((c) => c.value === value),
    label =
      choice && named ? displayName(choice.label) : (choice?.label ?? value);
  return label && unit ? `${label} ${unit}` : label;
};
const sourceLabel = (source: { kind: string; label: string }) =>
  ["reference", "tariff"].includes(source.kind)
    ? displayName(source.label)
    : source.label;

function fieldRow(
  o: TicketView,
  f: TicketField,
  side: string | null,
  v: FieldValue | undefined,
) {
  const key = side === null ? f.id : `${side}.${f.id}`,
    value = v?.value ?? "",
    entry = o.mode !== "booked",
    unit = resolvedUnit(f.unit, o.quantityUnit);
  const labels = f.labelByChoice;
  const selected =
    labels && side !== null
      ? o.state.sides.find((s) => s.code === side)?.values[labels.field]?.value
      : undefined;
  const labelText =
    labels && selected !== undefined && Object.hasOwn(labels.labels, selected)
      ? labels.labels[selected]
      : f.label;
  const row = el("div", `ticket-field ticket-${f.state}`);
  row.dataset.field = f.id;
  row.dataset.state = f.state;
  const label = el("span", "ticket-label", labelText);
  label.title = f.meaning;
  const body = el("div", "ticket-body");
  row.append(label, body);
  const chip = () => {
    if (entry && v?.looked) {
      row.classList.add("ticket-looked");
      body.append(el("span", "ticket-chip", sourceLabel(v.looked)));
    }
  };
  if (f.state === "soon") {
    // Coming soon: it cannot be entered, holds no value and is never sent; its hover text says what it will do.
    const control = el("input", "ticket-control");
    control.disabled = true;
    control.setAttribute("aria-disabled", "true");
    control.setAttribute("aria-label", labelText);
    control.title = f.soon ?? "";
    row.title = f.soon ?? "";
    body.append(control, soonTag());
  } else if (f.state === "editable" && entry) {
    chip();
    body.append(
      editor(
        { ...f, label: labelText },
        value,
        o.choices[key],
        (next) => o.on.edit(side, f.id, next),
        o.zone,
        (local) => o.on.editLocal(side, f.id, local),
      ),
    );
    if (unit) body.append(el("span", "ticket-unit", unit));
    if (v?.offered)
      body.append(
        button(
          "ticket-offer",
          `Use ${f.type === "payment_date" ? displayPaymentDate(v.offered.value) : choiceText(v.offered.value, null, o.choices[key], namedChoiceLists.has(f.choices ?? ""))} (${sourceLabel(v.offered)})`,
          () => o.on.accept(side, f.id),
        ),
      );
  } else {
    chip();
    const shown =
      f.allowNotApplicable && value === "none"
        ? "Not applicable"
        : f.type === "choice"
          ? choiceText(
              value,
              unit,
              o.choices[key],
              namedChoiceLists.has(f.choices ?? ""),
            )
          : f.type === "datetime" && value
            ? o.instant(value)
            : f.type === "payment_date" && value
              ? displayPaymentDate(value)
              : value && unit
                ? `${value} ${unit}`
                : value;
    if (shown || (o.mode === "booked" && f.type === "choice" && value)) {
      const text = el("span", "ticket-value", shown);
      text.hidden = !shown;
      if (o.mode === "booked" && f.type === "choice") {
        text.dataset.choiceKey = key;
        text.dataset.choiceValue = value;
        text.dataset.choiceList = f.choices ?? "";
        if (unit) text.dataset.choiceUnit = unit;
      }
      body.append(text);
    }
    if ((f.state === "derived" || f.state === "info") && f.rule)
      body.append(el("span", "ticket-rule", f.rule));
  }
  if (o.fieldErrors[key]) {
    const error = el("p", "ticket-error", o.fieldErrors[key]);
    error.setAttribute("role", "alert");
    row.append(error);
  }
  return row;
}

function summary(s: TicketSummary) {
  const box = el("div", "ticket-summary");
  box.append(el("span", "ticket-summary-title", "Side summary · from preview"));
  for (const [label, value] of [
    ["Billed quantity", s.billedQuantity],
    ["Amount", s.amount],
    ["Against market", s.againstMarket],
  ] as const)
    if (value !== null) {
      const line = el("div", "ticket-summary-line");
      line.append(
        el("span", undefined, label),
        el("span", "ticket-number", numberText(value)),
      );
      box.append(line);
    }
  return box;
}

function measures(m: GasMeasures, currency: string) {
  const box = el("div", "ticket-summary ticket-measures");
  box.append(el("span", "ticket-summary-title", "Measures"));
  for (const { label, value } of measureLines(m, currency)) {
    const line = el("div", "ticket-summary-line");
    line.append(el("span", undefined, label));
    if (value) line.append(el("span", "ticket-number", value));
    box.append(line);
  }
  return box;
}

function card(o: TicketView, side: TicketSide, rows: string[]) {
  const d = o.state.description,
    kind = sideKind(d, side.kind),
    selected = o.selectedSide === side.code;
  const node = el("article", "ticket-card");
  node.dataset.side = side.code;
  node.dataset.kind = side.kind;
  node.classList.toggle("selected", selected);
  node.style.setProperty("--side-colour", sideColour(kind.colour));
  // A click on a card selects its side and that side's tab; a click on one of its controls is the control's.
  node.onclick = (event) => {
    if (
      (selected && o.tab === side.code) ||
      (event.target as HTMLElement).closest("input,select,button")
    )
      return;
    o.on.selectSide(side.code);
  };
  const head = sideCardHeader(
    o.sideLabels?.[side.code] ?? sideName(d, side),
    kind.pill,
  );
  if (o.mode !== "booked") {
    const reason = refusal(() => removeSide(o.state, side.code)),
      remove = button("ticket-remove", "Remove", () =>
        o.on.removeSide(side.code),
      );
    remove.disabled = reason !== null;
    remove.title = reason ?? `Remove ${sideName(d, side)}`;
    head.append(remove);
  }
  node.append(head, el("div", "ticket-band-title", "Common to all sides"));
  for (const row of rows) {
    const f = kind.fields.find(
      (x) =>
        x.band === row && x.state !== "soon" && fieldVisible(x, side.values),
    );
    // A kind without this term keeps its slot, so the row lines up with the other cards.
    const slot = f
      ? fieldRow(o, f, side.code, side.values[f.id])
      : el("div", "ticket-slot-empty");
    slot.dataset.band = row;
    node.append(slot);
  }
  const own = el("div", "ticket-own");
  for (const f of dependencyOrder(
    kind.fields.filter(
      (x) =>
        x.band === null && x.state !== "soon" && fieldVisible(x, side.values),
    ),
  ))
    own.append(fieldRow(o, f, side.code, side.values[f.id]));
  if (kind.calendarPurposes) {
    const id = "ticket-calendar-" + side.code;
    const calendar = sideCalendar({
      zone: () => o.zone,
      id,
      choices: () => referenceCalendarChoices(d.sideCalendars ?? []),
      purposes: () => kind.calendarPurposes!,
      changed: () => o.on.calendar?.(side.code, calendar.draft()),
    });
    calendar.restore(side.calendarPolicy);
    calendar.sync(o.mode === "booked");
    const refusal = o.fieldErrors[`${side.code}.calendar_policy`];
    if (refusal) {
      const error = el("p", "ticket-error", refusal);
      error.id = id + "-error";
      error.setAttribute("role", "alert");
      calendar.element.dataset.field = "calendar_policy";
      calendar.element.setAttribute("aria-describedby", error.id);
      calendar.element.append(error);
    }
    own.append(calendar.element);
  }
  const reported = o.summaries.find((s) => s.side === side.code);
  if (reported) own.append(summary(reported));
  const allocations =
    o.facilityAllocations?.filter((a) => a.sideCode === side.code) ?? [];
  if (allocations.length) own.append(facilityAllocationTrack(allocations));
  node.append(
    el("div", "ticket-band-title ticket-band-own", `${kind.pill} details`),
    own,
  );
  return node;
}

function addCard(o: TicketView) {
  const node = el("div", "ticket-add");
  node.append(el("span", "ticket-add-title", "Add side"));
  for (const kind of o.state.description.sides.filter((k) => !k.soon)) {
    const reason = refusal(() => addSide(o.state, kind.kind)),
      offer = button("ticket-add-kind", kind.pill, () =>
        o.on.addSide(kind.kind),
      );
    offer.disabled = reason !== null;
    if (reason) offer.title = reason;
    offer.style.setProperty("--side-colour", sideColour(kind.colour));
    node.append(offer);
  }
  return node;
}

function tradeFields(o: TicketView, fields: TicketField[]) {
  const node = el("div", "ticket-trade-fields");
  for (const f of dependencyOrder(fields))
    node.append(fieldRow(o, f, null, o.state.trade[f.id]));
  return node;
}

function statusLine(status: TicketStatus) {
  const line = el("p", "ticket-status", status.text);
  line.dataset.kind = status.kind;
  line.setAttribute("role", "status");
  return line;
}

function strip(o: TicketView, fields: TicketField[]) {
  const view = o.schedule,
    node = el("header", "ticket-strip");
  const title = el("div", "ticket-title");
  // The panel heading names the product; the strip names only the trade's state.
  const nativeRows = view?.progressBasis === "native_schedule_rows_v1";
  const started = nativeRows ? "Booked · started" : "Booked · in delivery";
  const booked = !view
    ? "Booked"
    : view.delivered
      ? started
      : "Booked · forward";
  title.append(
    el(
      "strong",
      "ticket-state",
      o.mode === "amend" ? "Amendment" : o.mode === "new" ? "Draft" : booked,
    ),
  );
  node.append(title, tradeFields(o, fields));
  if (view?.delivered) {
    const progress = el("div", "ticket-progress"),
      bar = el("progress");
    bar.max = view.leaves;
    bar.value = view.deliveredLeaves;
    if (nativeRows) bar.setAttribute("aria-label", "Completed schedule rows");
    const unit = nativeRows ? "schedule rows completed" : "delivered";
    progress.append(
      bar,
      el(
        "span",
        "ticket-progress-text",
        `${view.deliveredLeaves} of ${view.leaves} ${unit}`,
      ),
      el(
        "span",
        "ticket-valuation",
        `Valued at ${o.instant(view.valuationAt)}`,
      ),
    );
    node.append(progress);
  }
  node.append(statusLine(o.status));
  return node;
}

function schedulePanel(o: TicketView, sides: ScheduleSide[]) {
  const d = o.state.description,
    panel = el("section", "ticket-schedule"),
    tabs = el("div", "ticket-tabs");
  tabs.setAttribute("role", "tablist");
  for (const t of scheduleTabs(d, sides).filter((t) => !t.soon)) {
    const tab = button("ticket-tab", t.label, () => o.on.tab(t.id));
    tab.dataset.tab = t.id;
    tab.setAttribute("role", "tab");
    tab.setAttribute("aria-selected", String(o.tab === t.id));
    tab.style.setProperty("--side-colour", sideColour(t.colour));
    tabs.append(tab);
  }
  const level = el("select", "ticket-level");
  level.dataset.role = "level";
  level.setAttribute("aria-label", "Row level");
  for (const l of o.schedule?.levels ?? d.levels) {
    const label = levelLabels[l];
    if (!label) throw Error(`The schedule has the unknown level '${l}'.`);
    const option = el("option", undefined, label);
    option.value = l;
    level.append(option);
  }
  level.value = o.level;
  level.onchange = () => o.on.level(level.value);
  const bar = el("div", "ticket-schedule-bar");
  bar.append(tabs);
  if (!(
    o.mode === "booked" &&
    o.sideSchedule &&
    sides.some((s) => s.code === o.tab)
  ))
    bar.append(level);
  const content = el("div", "ticket-grid");
  panel.append(bar, content);
  return { panel, content };
}

// Unsupported metadata stays discoverable without taking space among usable terms.
// Opening this disclosure is local presentation only: it reads and submits nothing.
function upcoming(o: TicketView) {
  const d = o.state.description,
    node = el("details", "ticket-upcoming");
  node.append(el("summary", undefined, "Coming soon"));
  function group(label: string, items: HTMLElement[]) {
    if (!items.length) return;
    const section = el("section", "ticket-upcoming-group");
    section.append(el("h4", undefined, label), ...items);
    node.append(section);
  }
  const fields = (listed: TicketField[], side: string | null) =>
    listed
      .filter((f) => f.state === "soon")
      .map((f) => fieldRow(o, f, side, undefined));
  group("Trade details", fields(d.tradeFields, null));
  for (const kind of d.sides) {
    const side = o.state.sides.find((s) => s.kind === kind.kind);
    if (!side) continue;
    group(`${kind.pill} fields`, fields(kind.fields, side.code));
    group(
      `${kind.pill} schedule columns`,
      kind.columns
        .filter((c) => c.soon)
        .map((c) => {
          const item = el("p", "ticket-upcoming-column", c.label);
          item.title = c.soon!;
          item.append(soonTag());
          return item;
        }),
    );
  }
  group(
    "Side types",
    d.sides
      .filter((k) => k.soon)
      .map((k) =>
        soonButton(
          button("ticket-add-kind", k.pill, () => {}),
          k.soon!,
        ),
      ),
  );
  group(
    "Views",
    d.tabs
      .filter((t) => t.soon)
      .map((t) => {
        const tab = soonButton(
          button("ticket-tab", t.label, () => {}),
          t.soon!,
        );
        tab.dataset.tab = t.id;
        return tab;
      }),
  );
  return node.children.length > 1 ? node : null;
}

function foot(o: TicketView) {
  const node = el("footer", "ticket-foot");
  if (o.mode !== "booked") {
    node.append(
      el(
        "span",
        "ticket-note",
        "Highlighted fields were filled from a lookup; edit one and the value is yours.",
      ),
      button("ticket-preview", "Preview", () => o.on.preview()),
      button(
        "ticket-book",
        o.mode === "amend" ? "Save amendment" : "Book",
        () => o.on.book(),
      ),
    );
    return node;
  }
  if (!o.actions) throw Error("A booked ticket needs its trade actions.");
  const amend = button("ticket-action", "Amend", () => o.on.amend?.());
  amend.disabled = !o.actions.amend.allowed || !o.on.amend;
  amend.title = o.actions.amend.allowed
    ? o.on.amend
      ? "Amend the latest gas trade revision."
      : "This trade view is read only."
    : o.actions.amend.reason;
  const close = button("ticket-action", "Close out", () => {});
  close.disabled = true;
  close.title = o.actions.closeOut.reason;
  node.append(amend, close);
  return node;
}

// The record of a day's entry: its fields, then Record or Cancel, or, while a record awaits its outcome, Check and Retry of that record.
function entryForm(o: TicketView, e: TicketEntry, name: string) {
  const node = el("section", "ticket-record");
  node.setAttribute("aria-label", `Record ${name} · ${e.day}`);
  node.append(el("strong", "ticket-record-title", `Record ${name} · ${e.day}`));
  const fields = el("div", "ticket-record-fields");
  for (const f of e.fields) {
    const row = el("label", "ticket-field ticket-editable");
    row.dataset.field = f.id;
    row.append(el("span", "ticket-label", f.label));
    const control = editor(f, e.values[f.id] ?? "", e.choices[f.id], (value) =>
      o.on.entryValue(f.id, value),
    );
    if (
      control instanceof HTMLInputElement ||
      control instanceof HTMLSelectElement
    )
      control.disabled = e.pending || e.sending;
    else control.inert = e.pending || e.sending;
    row.append(control);
    const unit = resolvedUnit(f.unit, o.quantityUnit);
    if (unit) row.append(el("span", "ticket-unit", unit));
    if (f.meaning) row.title = f.meaning;
    fields.append(row);
  }
  node.append(fields);
  if (e.text) {
    const line = el(
      "p",
      e.pending ? "ticket-record-status" : "ticket-error",
      e.text,
    );
    line.setAttribute("role", e.pending ? "status" : "alert");
    node.append(line);
  }
  const actions: [string, string, () => void][] = e.pending
    ? [
        ["ticket-record-check", "Check record status", o.on.checkEntry],
        ["ticket-record-retry", "Retry the original record", o.on.retryEntry],
      ]
    : [
        ["ticket-record-send", "Record", o.on.record],
        ["ticket-record-cancel", "Cancel", o.on.cancelEntry],
      ];
  for (const [className, text, run] of actions) {
    const b = button(className, text, run);
    b.disabled = e.sending;
    node.append(b);
  }
  return node;
}

// Reported balances and assessed amounts are supplied by the backend; missing amounts stay absent.
function imbalanceGrid(o: TicketView, content: HTMLElement) {
  const rows = o.imbalanceRows ?? [];
  if (!rows.length) {
    content.append(el("p", "muted", "This trade has no imbalance cash-out."));
    return;
  }
  const table = el("table", "ticket-imbalance"),
    head = el("thead"),
    header = el("tr");
  for (const label of [
    "Gas day",
    "Entry",
    "Reported balance",
    "Statements",
    "Day state",
    "Quantity",
    "Index",
    "Price",
    "Price state",
    "Amount",
    "Cash",
    "Paid",
    "Outstanding",
  ])
    header.append(el("th", undefined, label));
  head.append(header);
  table.append(head);
  const body = el("tbody");
  for (const row of rows) {
    const tr = el("tr");
    tr.dataset.day = row.day;
    tr.dataset.entry = row.entry;
    const amount = (value: string | null) =>
      value === null ? "—" : numberText(value);
    const values: Record<string, string> = {
      day: row.day,
      entry: row.balanceSide === "owed_to_us" ? "Owed to us" : "Owed by us",
      reported: amount(row.reportedBalance),
      statements:
        row.statements.map((statement) => statement.status).join(", ") || "—",
      state: imbalanceStateText(row.state, row.reason),
      quantity: amount(row.quantity),
      index: referenceName(undefined, row.index),
      price: amount(row.price),
      priceState: row.published ? "Published" : "Forecast",
      amount: amount(row.amount),
      cash:
        row.cashState === "UnassessedPaid"
          ? "Unassessed · payment recorded"
          : row.cashState.replace(/([a-z])([A-Z])/g, "$1 $2"),
      paid: amount(row.paid),
      outstanding: amount(row.outstanding),
    };
    for (const [key, value] of Object.entries(values)) {
      const cell = el("td", undefined, value);
      cell.dataset.column = key;
      tr.append(cell);
    }
    tr.title = row.statements
      .map(
        (statement) =>
          `${statement.accountId} · ${statement.statementId ?? "no statement"} · ${statement.evidence}`,
      )
      .join("\n");
    body.append(tr);
  }
  table.append(body);
  content.append(table);
}

// Each linked side's receipt, delivery and fuel over the term, exactly as the backend reports them.
function linksGrid(
  o: TicketView,
  content: HTMLElement,
): GridHandle | undefined {
  if (!o.links.length) {
    content.append(el("p", "muted", "No side takes its quantity from a link."));
    return;
  }
  const unit = o.quantityUnit,
    rule = (l: TicketLink) =>
      o.choices[`${l.target}.link_formula`]?.find((c) => c.value === l.formula)
        ?.label ?? l.formula;
  const headers = [
    "Source",
    "Linked side",
    "Rule",
    "Fraction",
    ...["Receipt", "Delivery", "Fuel"].map((label) =>
      unit ? `${label} (${unit})` : label,
    ),
  ];
  const rows = o.links.map((l) => [
    l.source,
    l.target,
    l.formula,
    l.fraction,
    l.receipt,
    l.delivery,
    l.fuel,
  ]);
  return renderDataGrid(
    content,
    "deal-ticket-links",
    `${o.state.description.product}:links`,
    headers,
    rows,
    [3, 4, 5, 6],
    () => false,
    {
      keys: [
        "source",
        "target",
        "rule",
        "fraction",
        "receipt",
        "delivery",
        "fuel",
      ],
      displayRows: o.links.map((l, i) => [
        l.source,
        l.target,
        rule(l),
        ...rows[i].slice(3).map(numberText),
      ]),
      rowKeys: o.links.map((l) => l.target),
      layout: emptyGridLayout(),
      onLayout: () => {},
    },
  );
}

function groupedFields(
  o: TicketView,
  groups: TicketFieldGroup[],
  actual: InstrumentSideGroup[] | undefined,
) {
  const root = el("section", "ticket-strip ticket-grouped-fields");
  const targets: { label: string; target: HTMLElement }[] = [];
  for (const group of groups) {
    const card = el(
      "fieldset",
      group.kind === "agreement"
        ? "ticket-field-group"
        : "ticket-field-group instrument-side",
    );
    card.dataset.ticketFieldGroup = group.id;
    card.dataset.fieldGroupKind = group.kind;
    card.append(el("legend", undefined, group.label));
    const mapped =
      actual?.filter((member) => member.fieldGroupId === group.id) ?? [];
    card.append(
      tradeFields(
        o,
        group.fields.map((id) =>
          o.state.description.tradeFields.find((field) => field.id === id)!,
        ),
      ),
    );
    if (mapped.length)
      renderInstrumentSides(card, mapped, {
        zone: o.zone,
        retained: o.mode === "booked",
        disclosure: true,
      });
    root.append(card);
    if (group.id !== "agreement")
      targets.push({ label: group.label, target: card });
  }
  if (targets.length > 1)
    root.prepend(sideNavigation("Agreement components", targets));
  root.append(statusLine(o.status));
  return root;
}

function rightTerms(o: TicketView, spec: TicketTermSection) {
  const rights = o.state[spec.id] ?? [];
  const entry = o.mode !== "booked" && !o.groupedEntry;
  if (!entry && !rights.length) return null;
  const section = el("section", "ticket-exercise-terms");
  section.dataset.termSection = spec.id;
  section.append(el("h3", undefined, spec.label));
  rights.forEach((values, index) => {
    const group = el("fieldset", "ticket-field-group");
    group.dataset.termRow = String(index);
    group.append(el("legend", undefined, `${spec.label} ${index + 1}`));
    const fields = el("div", "ticket-trade-fields");
    group.append(fields);
    for (const f of spec.fields.filter((f) => termFieldVisible(f, values))) {
      const row = el("label", "ticket-field ticket-editable");
      row.dataset.field = f.id;
      const label = el(
        "span",
        "ticket-label",
        f.unit === "quantity" && o.quantityUnit
          ? `${f.label} (${o.quantityUnit})`
          : f.label,
      );
      label.title = f.meaning;
      row.append(label);
      const saved = termValue(values, f.id),
        listed = o.choices[f.id];
      if (!entry) {
        const current = Array.isArray(saved) ? saved : saved ? [saved] : [];
        const inline = el("span");
        if (!current.length && f.absentLabel)
          inline.append(el("span", "ticket-value", f.absentLabel));
        current.forEach((value, n) => {
          const retained = f.retainedLabels?.[value];
          const text = el(
            "span",
            "ticket-value",
            retained ??
              choiceText(
                value,
                null,
                listed,
                namedChoiceLists.has(f.choices ?? ""),
              ),
          );
          if (f.choices !== null) {
            text.title = value;
            if (!retained) {
              text.dataset.choiceKey = f.id;
              text.dataset.choiceValue = value;
              text.dataset.choiceList = f.choices ?? "";
            }
          }
          if (n) inline.append(document.createTextNode(", "));
          inline.append(text);
        });
        row.append(inline);
      } else if (f.type === "multiple_choice") {
        const select = el("select", "ticket-control");
        select.multiple = true;
        select.setAttribute("aria-label", f.label);
        const selected = Array.isArray(saved) ? saved : [];
        const options = [
          ...(listed ?? []),
          ...selected
            .filter(
              (value) => !listed?.some((option) => option.value === value),
            )
            .map((value) => ({ value, label: value })),
        ];
        for (const { value, label } of options) {
          const option = new Option(label, value);
          option.selected = selected.includes(value);
          select.append(option);
        }
        select.onchange = () => {
          const next = [...select.selectedOptions].map(
            (option) => option.value,
          );
          o.on.editTerm?.(spec.id, index, f.id, [
            ...selected.filter((value) => next.includes(value)),
            ...next.filter((value) => !selected.includes(value)),
          ]);
        };
        row.append(select);
      } else {
        row.append(
          editor(f, typeof saved === "string" ? saved : "", listed, (value) =>
            o.on.editTerm?.(spec.id, index, f.id, value),
          ),
        );
      }
      const issue =
        o.fieldErrors[termFieldKey(spec.id, index, f.id)] ??
        o.fieldErrors[f.id];
      if (issue) {
        const error = el("span", "ticket-error", issue);
        error.setAttribute("role", "alert");
        row.append(error);
      }
      fields.append(row);
    }
    if (entry)
      group.append(
        button(
          "ticket-remove-term secondary",
          `Remove ${spec.label.toLowerCase()} ${index + 1}`,
          () => o.on.removeTerm?.(spec.id, index),
        ),
      );
    section.append(group);
  });
  if (
    entry &&
    (spec.maximumRows === undefined || rights.length < spec.maximumRows)
  )
    section.append(
      button(
        "ticket-add-term secondary",
        `Add ${spec.label.toLowerCase()}`,
        () => o.on.addTerm?.(spec.id),
      ),
    );
  return section;
}

function exerciseGroups(groups: readonly ExerciseGroup[], currency?: string) {
  const section = el("section", "ticket-exercise-groups");
  section.append(el("h3", undefined, "Exercise groups"));
  const wrap = el("div", "table-wrap"),
    table = el("table"),
    head = el("thead"),
    headers = el("tr"),
    body = el("tbody");
  const money = (label: string) =>
    currency ? `${label} (${currency})` : label;
  for (const label of [
    "Right",
    "From",
    "To · exclusive",
    "State",
    money("Forward sum"),
    money("Gross counted"),
    "Model inputs",
  ]) {
    const th = el("th", undefined, label);
    th.scope = "col";
    headers.append(th);
  }
  head.append(headers);
  table.append(head, body);
  wrap.append(table);
  section.append(wrap);
  for (const group of groups) {
    const row = el("tr");
    row.dataset.from = group.from;
    row.dataset.state = group.state;
    for (const value of [
      String(group.right + 1),
      group.from,
      group.to,
      exerciseStateText(group.state),
      numberText(group.forwardSum),
      numberText(group.counted),
    ])
      row.append(el("td", undefined, value));
    const inputs = el("td");
    row.append(inputs);
    body.append(row);
    if (!group.inputs) continue;
    const detail = el("details");
    detail.append(el("summary", undefined, "View inputs"));
    const labels = {
      receives: "Receives",
      pays: "Pays",
      certain: "Certain",
      receivesVolatility: "Receives volatility",
      paysVolatility: "Pays volatility",
      correlation: "Correlation",
      years: "Years",
    } as const;
    const list = el("dl");
    for (const key of Object.keys(labels) as (keyof typeof labels)[]) {
      const value = group.inputs[key];
      if (value !== null)
        list.append(
          el("dt", undefined, labels[key]),
          el("dd", undefined, numberText(value)),
        );
    }
    detail.append(list);
    inputs.append(detail);
  }
  return section;
}

export function renderTicket(host: HTMLElement, o: TicketView) {
  const d = o.state.description,
    sides = o.state.sides,
    rows = bandRows(d, [...new Set(sides.map((s) => s.kind))]);
  if (
    d.sideGroupsRequired !== undefined &&
    typeof d.sideGroupsRequired !== "boolean"
  )
    throw Error("Reread the ticket Side composition requirement.");
  const groups =
    o.sideGroups !== undefined ||
    o.sideGroupsReason !== undefined ||
    (d.sideGroupsRequired && o.mode === "booked")
      ? requireInstrumentSideGroups(
          o.sideGroups,
          o.mode === "booked",
          o.sideGroupsReason,
        )
      : undefined;
  const fields = ticketFieldGroups(d);
  if (groups) requireSideGroupMappings(groups, fields);
  const cardNames: ScheduleSide[] = sides.map((s) => ({
    kind: s.kind,
    code: s.code,
    name: o.sideLabels?.[s.code] ?? sideName(d, s),
  }));
  const scheduled = scheduleMembers(o.state, o.scheduleEntries);
  const named: ScheduleSide[] = scheduled.map((s) => ({
    kind: s.kind,
    code: s.code,
    name: s.name ?? o.sideLabels?.[s.code] ?? sideName(d, s),
  }));
  // The ticket keeps its controls' states itself: a page's busy sweep leaves them as drawn.
  const root = el("div", "deal-ticket");
  root.dataset.mode = o.mode;
  root.dataset.ownControls = "";
  const notices = el("ul", "ticket-notices");
  for (const text of o.state.notices) {
    const n = el("li", "ticket-notice", text);
    n.setAttribute("role", "status");
    notices.append(n);
  }
  // Narrow containers stack the cards; these chips then jump between the sides.
  const chips = el("nav", "ticket-chips");
  chips.setAttribute("aria-label", "Sides");
  for (const s of cardNames) {
    const chip = button("ticket-side-chip", s.name, () =>
      o.on.selectSide(s.code),
    );
    chip.setAttribute("aria-pressed", String(o.selectedSide === s.code));
    chip.style.setProperty(
      "--side-colour",
      sideColour(sideKind(d, s.kind).colour),
    );
    chips.append(chip);
  }
  const deck = el("div", "ticket-deck");
  deck.style.setProperty("--band-rows", String(rows.length));
  deck.style.setProperty("--cards", String(sides.length));
  for (const side of sides) deck.append(card(o, side, rows));
  if (o.mode !== "booked" && d.sides.some((kind) => !kind.soon))
    deck.append(addCard(o));
  const { panel, content } = schedulePanel(o, named);
  if (o.presentation !== "schedules") {
    if (fields && !sides.length) {
      root.append(
        groupedFields(o, fields, groups),
        ...(o.state.notices.length ? [notices] : []),
      );
      const unmapped = groups?.filter((group) => group.fieldGroupId == null);
      if (unmapped?.length || groups?.length === 0)
        renderInstrumentSides(root, unmapped ?? groups, {
          zone: o.zone,
          retained: o.mode === "booked",
          reason: o.sideGroupsReason,
        });
    } else {
      const shown = d.tradeFields.filter((f) => f.state !== "soon"),
        ownership =
          o.mode === "booked"
            ? []
            : shown.filter((f) => ownershipFields.has(f.id));
      root.append(
        strip(
          o,
          shown.filter((f) => !ownership.includes(f)),
        ),
        ...(o.state.notices.length ? [notices] : []),
        ...(sides.length ? [chips] : []),
        ...(deck.children.length ? [deck] : []),
      );
      if (ownership.length) {
        const section = el("section", "ticket-ownership");
        section.append(
          el("h3", undefined, "Ownership and parties"),
          tradeFields(o, ownership),
        );
        root.append(section);
      }
      if (!sides.length && groups)
        renderInstrumentSides(root, groups, {
          zone: o.zone,
          retained: o.mode === "booked",
          reason: o.sideGroupsReason,
        });
    }
  }
  if (o.presentation === "schedules") root.append(statusLine(o.status));
  for (const spec of d.repeatableTerms ?? []) {
    const terms = rightTerms(o, spec);
    if (terms) root.append(terms);
  }
  const pricedGroups = o.groups ?? o.schedule?.groups;
  if (pricedGroups?.length)
    root.append(exerciseGroups(pricedGroups, o.currency));
  for (const right of o.swingRights ?? []) {
    if (!o.currency || !o.quantityUnit)
      throw Error(
        "A swing report requires its retained currency and quantity unit.",
      );
    root.append(
      swingDetails(
        right,
        o.quantityUnit,
        o.currency,
        o.instant,
        o.knownAt,
        o.swingContract,
      ),
    );
  }
  if (o.swingContract && !o.swingRights?.length && o.quantityUnit)
    root.append(
      swingContractDetails(
        o.swingContract,
        o.quantityUnit,
        o.instant,
        o.knownAt,
        o.mode === "booked" ? o.actions?.recordSwing : undefined,
      ),
    );
  o.exerciseAction?.(root);
  if (o.unassessedDays)
    root.append(el("p", "ticket-incomplete", incompleteText(o.unassessedDays)));
  if (o.measures) {
    if (!o.currency) throw Error("The trade measures require their currency.");
    root.append(measures(o.measures, o.currency));
  }
  if (o.presentation !== "terms") root.append(panel);
  const planned = upcoming(o);
  if (!o.presentation) root.append(...(planned ? [planned] : []), foot(o));

  host.replaceChildren(root);
  let grid: GridHandle | undefined, disposeSide: (() => void) | undefined;
  // Late labels for retained terms change only their text. In particular they never replace an editable daily quantity cell.
  function updateBookedChoiceLabels(choices: Record<string, TicketChoice[]>) {
    for (const text of root.querySelectorAll<HTMLElement>(
      "[data-choice-key]",
    )) {
      text.textContent = choiceText(
        text.dataset.choiceValue!,
        text.dataset.choiceUnit ?? null,
        choices[text.dataset.choiceKey!],
        namedChoiceLists.has(text.dataset.choiceList ?? ""),
      );
      text.hidden = !text.textContent;
    }
  }
  const shows =
    o.tab === "instrument" || scheduled.some((s) => s.code === o.tab);
  // A side added since the last preview has no values in its schedule yet; the grid draws the sides it holds.
  const previewed = named.filter(
    (s) =>
      o.schedule &&
      Object.keys(o.schedule.totals).some((key) =>
        key.startsWith(`${s.code}.`),
      ),
  );
  const unpreviewed = named.find(
    (s) => s.code === o.tab && !previewed.includes(s),
  );
  if (o.presentation === "terms")
    return { destroy: () => host.replaceChildren(), updateBookedChoiceLabels };
  if (
    o.mode === "booked" &&
    o.sideSchedule &&
    scheduled.some((s) => s.code === o.tab)
  )
    disposeSide = o.sideSchedule(
      content,
      scheduled.find((s) => s.code === o.tab)!,
    );
  else if (o.tab === "links") grid = linksGrid(o, content);
  else if (o.tab === "imbalance") imbalanceGrid(o, content);
  else if (!shows)
    content.append(
      el(
        "p",
        "muted",
        `${d.tabs.find((t) => t.id === o.tab)?.label ?? o.tab} is not drawn in this ticket yet.`,
      ),
    );
  else if (!o.schedule)
    content.append(
      el("p", "muted", "No schedule yet. Preview the trade to draw it."),
    );
  else if (unpreviewed)
    content.append(
      el("p", "muted", `${unpreviewed.name} is not in the last preview yet.`),
    );
  else {
    if (o.quantityUnit === null)
      throw Error(
        "A drawn schedule needs the quantity unit its preview resolved.",
      );
    const g = scheduleGridData(
      o.schedule,
      d,
      previewed,
      o.tab,
      o.level,
      { quantityUnit: o.quantityUnit, instant: o.instant },
      o.previous ?? undefined,
    );
    // In a side's tab, the day cells of a column the description makes an entry in this mode are inputs, when a booked trade records them;
    // a change opens that day's record.
    const side = sides.find((s) => s.code === o.tab),
      entered = side
        ? sideKind(d, side.kind).columns.map(
            (c) =>
              c.input.includes(o.mode) &&
              (o.mode !== "booked" || o.actions!.record.allowed),
          )
        : [];
    const cells = (r: number, c: number) => {
      if (!side || c === 0 || !entered[c - 1] || g.levels[r] !== "day")
        return null;
      // The entry opens empty: the drawn quantity is grouped and signed, and the record takes the backend's plain unsigned decimal.
      const input = el("input", "ticket-cell-input");
      input.placeholder = g.displayRows[r][c];
      input.inputMode = "decimal";
      input.setAttribute("aria-label", `${g.headers[c]} · ${g.keys[r]}`);
      input.disabled = !!o.entry?.pending || !!o.entry?.sending;
      input.onchange = () => o.on.enter(side.code, g.keys[r], input.value);
      return input;
    };
    grid = renderDataGrid(
      content,
      "deal-ticket-schedule",
      `${d.product}:${o.tab}`,
      g.headers,
      g.rows,
      g.numeric,
      () => false,
      {
        keys: g.columns,
        displayRows: g.displayRows,
        rowKeys: g.keys,
        layout: emptyGridLayout(),
        onLayout: () => {},
        headerGroups: g.headerGroups,
        totals: g.totals,
        decorate: (r, c) => g.decorations[r][c],
        cells,
        // The chosen level shows its rows open under their parents, except the rows the person closed; the rows they open or close are reported.
        tree: {
          parents: g.parents,
          open: new Set(
            g.parents.filter(
              (p): p is string => p !== null && !o.closed.has(p),
            ),
          ),
          onToggle: (row, open) => o.on.toggle(row, open),
        },
      },
    );
    if (o.status.kind === "stale") grid.markStale(o.status.text);
  }
  const open = o.entry && o.entry.side === o.tab ? o.entry : null;
  if (open)
    panel.append(
      entryForm(o, open, named.find((s) => s.code === open.side)!.name),
    );
  return {
    updateBookedChoiceLabels,
    destroy() {
      disposeSide?.();
      grid?.destroy();
      host.replaceChildren();
    },
  };
}
