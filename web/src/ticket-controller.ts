import type { TermSectionId } from "./ticket-types.js";
import { requireScheduleMembers } from "./ticket-schedule-members.js";
import {
  carryReadReferences,
  cloneRead,
  retainedKnowledge,
} from "./read-references.js";
import { setupExerciseAction } from "./ticket-exercise-action.js";
import { ticketFieldGroups } from "./ticket-field-groups.js";
import { isCalendarAuthoringRefusal } from "./side-calendar.js";
import {
  isCatalogueSource,
  type CatalogueSource,
} from "./market-navigation.js";
import {
  renderTicket,
  type TicketEntry,
  type TicketEvents,
  type TicketView,
} from "./deal-ticket.js";
import {
  quantityRecord,
  quantityRecordChoices,
  quantityRecordFields,
  recordedBy,
  type GasQuantityReceipt,
  type GasQuantityView,
} from "./gas-daily-quantities.js";
import {
  actorTransport,
  PendingCommand,
  restoreTradeRequest,
  type RequestCommand,
} from "./pending-command.js";
import {
  fieldVisible,
  acceptOffer,
  acceptPreview,
  addSide,
  applyLookup,
  draftOf,
  dropLookup,
  termFieldVisible,
  newTicket,
  nextPreview,
  removeSide,
  resolveChoice,
  setValue,
  setCalendarPolicy,
  ticketOf,
  type FieldValue,
  type TicketState,
  type TicketSide,
} from "./ticket-model.js";
import { previewed, reasonOf, type SchedulePanel } from "./ticket-preview.js";
import { retainedDays } from "./gas-retained-days.js";
import {
  renderSwingSplit,
  suggestedEntry,
  swingSplitTerms,
  type SwingSplitEntry,
  type SwingSplitRead,
} from "./gas-swing-split.js";
import type { GasMeasures } from "./lifecycle-text.js";
import type { LifecycleTarget } from "./lifecycle-model.js";
import type {
  FacilityAllocationTrack,
  ScheduleView,
  TicketChoice,
  TicketDescription,
  TicketDraft,
  TicketField,
  TicketLookup,
  TicketPreview,
  TicketReceipt,
  TicketTrade,
  TradeActions,
} from "./ticket-types.js";

// Runs one deal ticket against the ticket routes (docs/deal-ticket.md). A new ticket reads the choices each field lists, previews the whole
// draft and reads its lookups once edits settle, and books through the retained request protocol; a booked one reads its trade and shows it.
// Every value, choice, lookup and schedule is the backend's; the controller only keeps what the person sees in step with what they did.
type Api = <T>(
  path: string,
  body?: unknown,
  signal?: AbortSignal,
) => Promise<T>;
type Opened = {
  tradeId: string;
  bindingId: string;
  revision: number;
  product?: string;
};
type NewEntry = {
  booked: (receipt: { tradeId: string }) => void;
  amending?: Opened;
  initialDraft?: TicketDraft;
  sideLabels?: Readonly<Record<string, string>>;
  groupReview?: () => void;
};
// instant is the page's formatter for the instants the ticket shows.
export type TicketOptions = {
  api: Api;
  context: () => Record<string, unknown>;
  product: string;
  instant: (at: string) => string;
  zone: () => string;
  actor: () => string;
  readOnly?: boolean;
  exerciseWritable?: boolean;
  requireRetainedChoices?: boolean;
  retainedTarget?: LifecycleTarget;
  presentation?: "schedules" | "terms";
  onAmend?: () => void;
  sideSchedule?: (
    host: HTMLElement,
    side: TicketSide,
    slot: number,
    view: TicketView,
    context: Record<string, unknown>,
  ) => () => void;
} & ({ opened: Opened } | ({ opened?: undefined } & NewEntry));

export type TicketHandle = {
  unsaved(): boolean;
  pending(): boolean;
  reviewed?(): { draft: TicketDraft; definitionRevisionId: string } | undefined;
  destroy(): void;
};

/** Edits settle this long before the draft is previewed and its lookups read. */
const settleMs = 300;
const keyOf = (side: string | null, field: string) =>
  side === null ? field : `${side}.${field}`;
// A booking refused with one of these codes wrote nothing; any other failure leaves its outcome unknown.
export const definiteTicketRefusal = (code: string | undefined) =>
  isCalendarAuthoringRefusal(code) ||
  (!!code &&
    (code.startsWith("gas_") ||
      code.startsWith("ticket_") ||
      [
        "swing_right",
        "swing_model_scope",
        "swing_numerical_scope",
        "swing_feasibility",
        "swing_determination",
        "swing_conflict",
        "access_denied",
        "historical_read_only",
        "numeric_format",
        "request_format",
        "swap_context",
        "trade_party",
      ].includes(code)));

// A booking request outlives the ticket that sent it, per product and person, until its outcome is known.
const transports = new Map<
  string,
  ReturnType<typeof actorTransport<RequestCommand>>
>();
function requests(product: string, actor: () => string) {
  const owner = actor(),
    key = JSON.stringify([product, owner]);
  let transport = transports.get(key);
  if (!transport)
    transports.set(
      key,
      (transport = actorTransport<RequestCommand>(
        () => `deal-ticket-request:${product}:${owner}`,
        () => sessionStorage,
      )),
    );
  return transport;
}
// A booked side's day entry, recorded as a daily quantity revision; one awaiting its outcome outlives the ticket that sent it while the page
// is open, per product and trade, so a redrawn ticket offers to check or retry it.
type Entry = {
  side: string;
  day: string;
  values: Record<string, string>;
  pending: PendingCommand;
  text: string;
};
const entries = new Map<string, Entry>();
const retainedBooking = (product: string, actor: () => string) => {
  const saved = restoreTradeRequest(requests(product, actor).read());
  return saved && ["tickets/book", "tickets/amend"].includes(saved.path)
    ? saved
    : undefined;
};
/** Whether a booking of this product by this person awaits its outcome, whether or not its ticket is open. */
export const ticketBookingRetained = (product: string, actor: () => string) =>
  retainedBooking(product, actor) !== undefined;

// The control the person is in, by its side and field, so a redraw puts them back where they were with what they had typed.
type Focus = {
  side: string | null;
  termRow: string | null;
  termSection: string | null;
  field: string;
  value: string;
};
function focusIn(root: HTMLElement): Focus | undefined {
  const active = document.activeElement;
  if (
    !(
      active instanceof HTMLInputElement || active instanceof HTMLSelectElement
    ) ||
    !root.contains(active)
  )
    return;
  if (active instanceof HTMLInputElement && active.type === "checkbox") return;
  const field = active.closest<HTMLElement>("[data-field]")?.dataset.field;
  return field
    ? {
        side: active.closest<HTMLElement>("[data-side]")?.dataset.side ?? null,
        termSection:
          active.closest<HTMLElement>("[data-term-section]")?.dataset
            .termSection ?? null,
        termRow:
          active.closest<HTMLElement>("[data-term-row]")?.dataset.termRow ??
          null,
        field,
        value: active.value,
      }
    : undefined;
}
function refocus(root: HTMLElement, at: Focus | undefined) {
  if (!at) return;
  const scope =
    at.termRow !== null
      ? root.querySelector(
          `[data-term-section="${CSS.escape(at.termSection ?? "")}"] [data-term-row="${CSS.escape(at.termRow)}"]`,
        )
      : at.side === null
        ? root.querySelector(".ticket-strip")
        : root.querySelector(
            `.ticket-card[data-side="${CSS.escape(at.side)}"]`,
          );
  const control = scope?.querySelector<HTMLInputElement | HTMLSelectElement>(
    `[data-field="${CSS.escape(at.field)}"] .ticket-control`,
  );
  if (control && !control.disabled) {
    if (!(control instanceof HTMLSelectElement && control.multiple))
      control.value = at.value;
    control.focus({ preventScroll: true });
  }
}

export function setupTicket(host: HTMLElement, o: TicketOptions): TicketHandle {
  const owner = o.actor();
  const entry: NewEntry | undefined = o.opened ? undefined : o,
    saved =
      entry && !entry.groupReview
        ? retainedBooking(o.product, () => owner)
        : undefined;
  const prior = saved?.path === "tickets/amend" ? saved.body : undefined;
  const retained =
    prior &&
    typeof prior.tradeId === "string" &&
    typeof prior.bindingId === "string" &&
    typeof prior.expectedRevision === "number"
      ? {
          tradeId: prior.tradeId,
          bindingId: prior.bindingId,
          revision: prior.expectedRevision,
        }
      : undefined;
  const amendment = retained ?? entry?.amending,
    mode = entry ? (amendment ? "amend" : "new") : "booked";
  let reason = typeof prior?.reason === "string" ? prior.reason : "";
  // The amendment the trade read offers, and for the running amendment the gas day the new terms start; a retained request keeps its own.
  const replace = "future_gas_composition_replace_v1",
    forward = "running_gas_composition_forward_v1";
  let policy: string | undefined,
    effectiveDay =
      typeof prior?.effectiveDay === "string" ? prior.effectiveDay : "";
  let definitionRevisionId =
    typeof prior?.definitionRevisionId === "string"
      ? prior.definitionRevisionId
      : undefined;
  const view = document.createElement("div"),
    booking = document.createElement("section");
  booking.className = "ticket-booking";
  booking.setAttribute("role", "status");
  booking.hidden = true;
  const loading = document.createElement("p");
  loading.className = "side-panel-status";
  loading.textContent = "Loading the ticket…";
  view.append(loading);
  const reasonLabel = document.createElement("label"),
    reasonField = document.createElement("input");
  reasonLabel.className = "trade-editor-actions";
  reasonLabel.append("Amendment reason", reasonField);
  reasonField.dataset.role = "amendment-reason";
  reasonField.maxLength = 500;
  reasonField.required = true;
  reasonField.value = reason;
  reasonField.oninput = () => {
    reason = reasonField.value;
    change((s) => s, []);
  };
  // A running amendment states its effective gas day; the days each binding keeps are shown and cannot be edited here.
  const forwardTerms = document.createElement("section"),
    effectiveLabel = document.createElement("label"),
    effectiveField = document.createElement("input"),
    kept = document.createElement("ul");
  forwardTerms.hidden = true;
  effectiveLabel.className = "trade-editor-actions";
  effectiveField.type = "date";
  effectiveField.required = true;
  effectiveField.dataset.role = "effective-day";
  effectiveField.value = effectiveDay;
  effectiveLabel.append("Effective gas day", effectiveField);
  kept.dataset.role = "retained-days";
  kept.setAttribute("aria-label", "Gas days kept as booked");
  // A swing period the effective day cuts is divided by the limits the person states for each binding (D503) or kept as one
  // shared budget (D508), as the person chooses.
  const splitHost = document.createElement("section");
  splitHost.dataset.role = "swing-split";
  splitHost.hidden = true;
  forwardTerms.append(effectiveLabel, kept, splitHost);
  const priorSplit = prior?.swingSplit as
    | {
        shared?: boolean;
        kept?: SwingSplitEntry["kept"];
        successor?: SwingSplitEntry["successor"];
      }
    | undefined;
  let split: SwingSplitRead | null = null,
    splitEntry: SwingSplitEntry = {
      budget: priorSplit?.shared
        ? "shared"
        : priorSplit?.kept || priorSplit?.successor
          ? "stated"
          : null,
      kept: { ...priorSplit?.kept },
      successor: { ...priorSplit?.successor },
    };
  let bindings: Parameters<typeof retainedDays>[0] = [];
  const drawKept = () =>
    kept.replaceChildren(
      ...retainedDays(bindings, effectiveDay).map((text) => {
        const li = document.createElement("li");
        li.textContent = text;
        return li;
      }),
    );
  effectiveField.oninput = () => {
    effectiveDay = effectiveField.value;
    drawKept();
    change((s) => s, []);
  };
  host.replaceChildren(
    ...(mode === "amend" ? [reasonLabel, forwardTerms] : []),
    view,
    booking,
  );
  const transport =
    entry && !entry.groupReview ? requests(o.product, () => owner) : undefined;
  const pending = new PendingCommand(definiteTicketRefusal);
  if (saved) pending.command = { ...saved, uncertain: true };
  reasonField.disabled = effectiveField.disabled = !!saved;
  let alive = true,
    d: TicketDescription | undefined,
    state: TicketState | undefined,
    actions: TradeActions | null = null,
    drawn: ReturnType<typeof renderTicket> | undefined;
  let initialDescription: TicketDescription | undefined,
    descriptionRead: AbortController | undefined,
    descriptionSerial = 0,
    descriptionPending = false,
    descriptionRefusal: string | undefined;
  const current = () => alive && o.actor() === owner;
  let drawnKey = "",
    drawnSchedules: [ScheduleView | null, ScheduleView | null] = [null, null];
  let userInteracted = mode !== "new" || !!entry?.initialDraft;
  let panel: SchedulePanel = {
    schedule: null,
    quantityUnit: null,
    previous: null,
    summaries: [],
    links: [],
    errors: {},
    status: {
      kind: "current",
      text: entry
        ? "Not previewed yet. Fill in the trade terms to preview."
        : "Reading the booked trade…",
    },
  };
  const choices: Record<string, TicketChoice[]> = {},
    choiceErrors: Record<string, string> = {},
    lookupErrors: Record<string, string> = {},
    asked = new Map<string, number>();
  const retainedChoices = new Map<string, FieldValue>(),
    choiceEdits = new Map<string, number>();
  const clearedChoices = new Set<string>();
  // Local date-times whose resolution is out or was refused, by field, with the latest entry's number: none may be booked as an earlier instant.
  const unresolved = new Set<string>(),
    entered = new Map<string, number>();
  const lifetime = new AbortController(),
    choiceReads = new Map<string, AbortController>();
  host.dataset.userTimeTicket = "";
  host.addEventListener("user-time-change", () => draw(), {
    signal: lifetime.signal,
  });
  let drawnZone = o.zone();
  let fieldReads: Promise<void> = Promise.resolve(),
    lookupRead: AbortController | undefined,
    previewRead: AbortController | undefined;
  // Field reads share a server session lock. Dispatch one at a time so queued
  // fields do not spend their transport deadline waiting behind obsolete work.
  function readField<T>(
    path: string,
    body: unknown,
    signal: AbortSignal,
  ): Promise<T> {
    const result = fieldReads.then(() => {
      signal.throwIfAborted();
      return o.api<T>(path, body, signal);
    });
    fieldReads = result.then(
      () => {},
      () => {},
    );
    return result;
  }
  function cancelPreview() {
    previewRead?.abort();
    lookupRead?.abort();
    lookupRead = undefined;
    looked = undefined;
  }
  let sideSlots: Record<string, number> | undefined,
    scheduleContext: Record<string, unknown> | undefined;
  let selectedSide: string | null = null,
    tab = mode === "booked" && o.sideSchedule ? "" : "instrument",
    level = "",
    closed = new Set<string>();
  // The selection the booked schedule shows, as the trade read reports it, and the day entry open, if any.
  const entryKey =
    o.opened && !o.readOnly
      ? JSON.stringify([o.product, owner, o.opened.tradeId])
      : undefined;
  let facilityAllocations: FacilityAllocationTrack[] = [];
  let measures: GasMeasures | null = null,
    currency: string | undefined,
    quantityPolicy: string | undefined,
    day = entryKey ? entries.get(entryKey) : undefined,
    recording = false;
  // The draft the ticket opened with, the last one previewed without refusal, and the one whose lookups were read last.
  let opened = "",
    bookable: string | undefined,
    looked: string | undefined;
  let previewSource: CatalogueSource | undefined;
  let settling: ReturnType<typeof setTimeout> | undefined,
    queued = false,
    sending = false,
    booked: string | undefined,
    said = "";
  const draft = () => draftOf(state!),
    sent = () => JSON.stringify(draft());
  const previewIdentity = (value: TicketDraft = draft()) =>
    JSON.stringify(
      mode === "amend" ? [value, reason, effectiveDay, splitEntry] : value,
    );
  const amendmentTerms = () => {
    if (!amendment) return {};
    if (!definitionRevisionId)
      throw Error(
        "The amendment requires its exact retained gas definition revision.",
      );
    if (!policy)
      throw Error("The amendment requires the policy its trade read offers.");
    return {
      tradeId: amendment.tradeId,
      bindingId: amendment.bindingId,
      expectedRevision: amendment.revision,
      definitionRevisionId,
      reason,
      policy,
      ...(policy === forward
        ? { effectiveDay, ...swingSplitTerms(split, splitEntry) }
        : {}),
    };
  };
  const drawSplit = () =>
    renderSwingSplit(
      splitHost,
      split,
      splitEntry,
      panel.quantityUnit,
      {
        choose: (budget) => {
          splitEntry = { ...splitEntry, budget };
          drawSplit();
          change((s) => s, []);
        },
        edit: (part, field, value) => {
          splitEntry = {
            ...splitEntry,
            [part]: { ...splitEntry[part], [field]: value },
          };
          change((s) => s, []);
        },
        suggest: () => void suggestSplit(),
      },
      blocked(),
    );
  // The cut swing period the stated terms meet at the effective day, read again with each preview.
  async function readSplit(value: TicketDraft, signal: AbortSignal) {
    if (!amendment || policy !== forward || !effectiveDay) {
      if (split) {
        split = null;
        drawSplit();
      }
      return;
    }
    // A refused read leaves the section empty: the preview of the same terms shows that refusal.
    let read: SwingSplitRead | null;
    try {
      read = await o.api<SwingSplitRead>(
        "tickets/amend-split",
        { context: o.context(), draft: value, ...amendmentTerms() },
        signal,
      );
    } catch {
      if (signal.aborted) return;
      read = null;
    }
    if (JSON.stringify(read) !== JSON.stringify(split)) {
      split = read;
      drawSplit();
    }
  }
  async function suggestSplit() {
    if (blocked()) return;
    try {
      const read = await o.api<SwingSplitRead>(
        "tickets/amend-split",
        { context: o.context(), draft: draft(), ...amendmentTerms() },
        lifetime.signal,
      );
      split = read;
      splitEntry = suggestedEntry(read, splitEntry);
      drawSplit();
      change((s) => s, []);
    } catch (error) {
      if (!lifetime.signal.aborted) say(reasonOf(error));
    }
  }
  const blocked = () =>
    !current() ||
    o.readOnly ||
    !entry ||
    !state ||
    !!pending.command ||
    sending ||
    booked !== undefined;
  const descriptionReady = () =>
    !descriptionPending && descriptionRefusal === undefined;
  const previewCurrent = () =>
    descriptionReady() &&
    settling === undefined &&
    bookable !== undefined &&
    bookable === previewIdentity();
  const descriptionSelectors = () =>
    initialDescription?.tradeFields.filter((f) => f.refreshDescription) ?? [];
  const selectedDescriptionKey = () =>
    JSON.stringify(
      descriptionSelectors().map((f) => [
        f.id,
        state?.trade[f.id]?.value ?? "",
      ]),
    );
  const electionAction = (kind: "exercise" | "swing") =>
    o.product === "physical_gas" && o.opened
      ? setupExerciseAction({
          kind,
          zone: o.zone,
          api: o.api,
          context: o.context,
          current,
          signal: lifetime.signal,
          owner,
          tradeId: o.opened.tradeId,
          bindingId: o.opened.bindingId,
          revision: o.opened.revision,
          writable: o.exerciseWritable === true,
          reread: readTrade,
        })
      : undefined;
  const exercise = electionAction("exercise"),
    swing = electionAction("swing");
  const contextKey = () => {
    try {
      return JSON.stringify(o.context());
    } catch {
      return undefined;
    }
  };

  function draw() {
    queued = false;
    if (!current() || !d || !state) return;
    const levels = panel.schedule?.levels ?? d.levels;
    if (!levels.includes(level)) {
      level = levels[0];
      closed = new Set();
    }
    const shown: TicketView = {
      state,
      mode,
      presentation: o.presentation,
      sideLabels: entry?.sideLabels,
      groupedEntry: !!entry?.groupReview,
      actions,
      scheduleEntries: panel.scheduleEntries,
      imbalanceRows: panel.imbalanceRows,
      unassessedDays: panel.unassessedDays,
      schedule: panel.schedule,
      groups: panel.groups,
      swingRights: panel.swingRights,
      swingContract: panel.swingContract,
      knownAt: panel.knownAt,
      quantityUnit: panel.quantityUnit,
      instant: o.instant,
      zone: o.zone(),
      previous: panel.previous,
      summaries: panel.summaries,
      links: panel.links,
      sideGroups: panel.sideGroups,
      sideGroupsReason: panel.sideGroupsReason,
      facilityAllocations,
      measures,
      currency: mode === "booked" ? currency : (panel.currency ?? currency),
      exerciseAction: (host) => {
        exercise?.mount(host);
        swing?.mount(host);
      },
      entry: entryView(),
      status: panel.status,

      fieldErrors: entry
        ? { ...choiceErrors, ...lookupErrors, ...panel.errors }
        : {},
      choices,
      selectedSide,
      tab,
      level,
      closed,
      on,
    };
    if (mode === "booked" && o.sideSchedule)
      shown.sideSchedule = (target, side) => {
        const slot = sideSlots?.[side.code];
        if (slot === undefined)
          throw Error("The selected Side has no exact native membership.");
        if (!scheduleContext)
          throw Error(
            "The Side schedule requires its certified ticket context.",
          );
        return o.sideSchedule!(target, side, slot, shown, scheduleContext);
      };
    // An answer that changes nothing on screen draws nothing again, so the person keeps their place in the ticket and its schedule.
    // The schedules are compared by the preview they came from; everything else by its content.
    // Booked choices label retained fields; only the read-only links grid also consumes those labels.
    const labelsOnly = mode === "booked" && tab !== "links";
    const key = JSON.stringify({
      ...shown,
      choices: labelsOnly ? null : shown.choices,
      schedule: null,
      previous: null,
      closed: [...closed],
    });
    if (
      !drawn ||
      key !== drawnKey ||
      shown.schedule !== drawnSchedules[0] ||
      shown.previous !== drawnSchedules[1]
    ) {
      // A local wall time from the previous zone must not overwrite the converted
      // model value when restoring focus. Other unfinished fields keep their text.
      const zoneChanged = drawnZone !== shown.zone;
      const at =
        zoneChanged &&
        document.activeElement instanceof HTMLInputElement &&
        document.activeElement.type === "datetime-local"
          ? undefined
          : focusIn(view);
      drawnZone = shown.zone;
      drawn?.destroy();
      drawn = undefined;
      // A view the ticket cannot draw says why in its place.
      try {
        drawn = renderTicket(view, shown);
      } catch (error) {
        fail(error);
        return;
      }
      drawnKey = key;
      drawnSchedules = [shown.schedule, shown.previous];
      refocus(view, at);
    }
    if (labelsOnly) drawn?.updateBookedChoiceLabels(choices);
    const submit = view.querySelector<HTMLButtonElement>(".ticket-book");
    if (submit) {
      submit.hidden = !!entry?.groupReview;
      submit.disabled =
        !!entry?.groupReview ||
        blocked() ||
        hasUnresolvedFields() ||
        !previewCurrent();
    }
    if (entry?.groupReview && entry.initialDraft) {
      for (const control of view.querySelectorAll<HTMLElement>(
        ".ticket-add,.ticket-remove",
      ))
        control.hidden = true;
      for (const side of entry.initialDraft.sides) {
        const card = view.querySelector<HTMLElement>(
          '[data-side="' + CSS.escape(side.code) + '"]',
        );
        for (const key of Object.keys(side.values))
          for (const control of card?.querySelectorAll<
            HTMLInputElement | HTMLSelectElement
          >(
            ' [data-field="' +
              CSS.escape(key) +
              '"] input,[data-field="' +
              CSS.escape(key) +
              '"] select,[data-field="' +
              CSS.escape(key) +
              '"] button',
          ) ?? [])
            control.disabled = true;
      }
      entry.groupReview();
    }
    const preview = view.querySelector<HTMLButtonElement>(".ticket-preview");
    if (preview) preview.disabled = blocked() || !descriptionReady();
    if (!descriptionReady())
      for (const control of view.querySelectorAll<
        HTMLInputElement | HTMLSelectElement
      >("input,select")) {
        const field =
          control.closest<HTMLElement>("[data-field]")?.dataset.field;
        control.disabled =
          blocked() || !descriptionSelectors().some((f) => f.id === field);
      }
    view.inert = !!entry && blocked();
    reasonField.disabled = effectiveField.disabled = blocked();
    for (const control of splitHost.querySelectorAll<
      HTMLInputElement | HTMLButtonElement
    >("input,button"))
      control.disabled = blocked();
    drawBooking();
  }
  // Answers that arrive together are drawn once.
  function later() {
    if (!queued) {
      queued = true;
      setTimeout(draw);
    }
  }
  function fail(error: unknown) {
    if (!current()) return;
    const note = document.createElement("p");
    note.className = "side-panel-status side-panel-error";
    note.setAttribute("role", "alert");
    note.textContent = reasonOf(error);
    view.replaceChildren(note);
  }
  function drawBooking() {
    const command = pending.command,
      noun = command?.path === "tickets/amend" ? "amendment" : "booking",
      text = command
        ? `${said ? said + " " : ""}The ${noun} request is kept with its original terms until its outcome is known.`
        : said;
    booking.hidden = !text;
    booking.replaceChildren();
    if (!text) return;
    const line = document.createElement("p");
    line.textContent = text;
    booking.append(line);
    if (!command) return;
    for (const [label, run] of [
      [`Check ${noun} status`, check],
      [`Retry the original ${noun}`, send],
    ] as const) {
      const button = document.createElement("button");
      button.type = "button";
      button.className = "secondary";
      button.textContent = label;
      button.disabled = sending;
      button.onclick = () => void run();
      booking.append(button);
    }
  }
  function say(text: string) {
    said = text;
    draw();
    drawBooking();
  }

  function requireDescriptionSelection(
    answer: TicketDescription,
    value?: TicketDraft,
  ) {
    const selectors = (initialDescription ?? answer).tradeFields.filter(
      (field) => field.refreshDescription,
    );
    if (!selectors.length) return;
    const expected = selectors
        .filter((field) => value?.trade[field.id] !== undefined)
        .map((field) => [field.id, value!.trade[field.id]]),
      selected = answer.selection;
    if (
      !selected ||
      typeof selected !== "object" ||
      Array.isArray(selected) ||
      Object.keys(selected).length !== expected.length ||
      expected.some(([field, chosen]) => selected[field] !== chosen)
    )
      throw Error(
        "The ticket description did not attest the exact explicit selection. Choose the profile again.",
      );
  }
  async function selectedDescription(value: TicketDraft, signal: AbortSignal) {
    const context = o.context(),
      at = JSON.stringify(context),
      answer = await o.api<TicketDescription>(
        "tickets/description",
        { context, product: o.product, draft: value },
        signal,
      );
    if (at !== contextKey())
      throw Error(
        "The ticket context changed. Reload its description before continuing.",
      );
    if (
      answer.product !== o.product ||
      answer.version !== initialDescription?.version ||
      descriptionSelectors().some(
        (f) =>
          !answer.tradeFields.some(
            (next) => next.id === f.id && next.refreshDescription,
          ),
      )
    )
      throw Error(
        "The selected ticket description did not retain its product, version and explicit selector.",
      );
    requireDescriptionSelection(answer, value);
    return answer;
  }
  async function refreshDescription() {
    if (!state || !initialDescription) return;
    const serial = ++descriptionSerial,
      selection = selectedDescriptionKey();
    descriptionRead?.abort();
    const controller = (descriptionRead = new AbortController()),
      signal = AbortSignal.any([lifetime.signal, controller.signal]);
    descriptionPending = true;
    descriptionRefusal = undefined;
    clearTimeout(settling);
    settling = undefined;
    for (const controller of choiceReads.values()) controller.abort();
    choiceReads.clear();
    for (const key of unresolved) {
      entered.set(key, (entered.get(key) ?? 0) + 1);
      lookupErrors[key] =
        "The ticket profile changed. Re-enter this time under the current terms.";
    }
    d = initialDescription;
    state = { ...state, description: d };
    panel = {
      schedule: null,
      quantityUnit: null,
      previous: null,
      summaries: [],
      links: [],
      errors: {},
      status: {
        kind: "updating",
        text: "Reading the selected contract profile…",
      },
    };
    draw();
    try {
      const answer = await selectedDescription(draft(), signal);
      if (
        signal.aborted ||
        serial !== descriptionSerial ||
        !current() ||
        selection !== selectedDescriptionKey()
      )
        return;
      d = answer;
      state = nextPreview({ ...state, description: answer }).state;
      descriptionPending = false;
      panel = {
        ...panel,
        sideGroups: undefined,
        sideGroupsReason: undefined,
        status: { kind: "updating", text: "Updating…" },
      };
      draw();
      settle();
      void readChoices(listed());
    } catch (error) {
      if (
        signal.aborted ||
        serial !== descriptionSerial ||
        !current() ||
        selection !== selectedDescriptionKey()
      )
        return;
      descriptionPending = false;
      descriptionRefusal = reasonOf(error);
      panel = previewed(panel, { refused: error });
      draw();
    } finally {
      if (descriptionRead === controller) descriptionRead = undefined;
    }
  }

  // The fields that list choices: in a booked ticket only those holding a value, whose labels it shows.
  function fieldsOf(side: string | null) {
    return side === null
      ? d!.tradeFields
      : d!.sides.find(
          (k) => k.kind === state!.sides.find((s) => s.code === side)!.kind,
        )!.fields;
  }
  function valuesOf(side: string | null) {
    return side === null
      ? state!.trade
      : state!.sides.find((s) => s.code === side)!.values;
  }
  function everyField(
    pick: (f: TicketField, side: string | null) => boolean,
  ): [string | null, TicketField][] {
    return [null, ...state!.sides.map((s) => s.code)].flatMap((side) =>
      fieldsOf(side)
        .filter((f) => fieldVisible(f, valuesOf(side)) && pick(f, side))
        .map((f) => [side, f] as [string | null, TicketField]),
    );
  }
  function hasUnresolvedFields() {
    return (
      everyField((field, side) => unresolved.has(keyOf(side, field.id)))
        .length > 0
    );
  }
  const termFields = (id?: TermSectionId) =>
    d?.repeatableTerms
      ?.filter((section) => !id || section.id === id)
      .flatMap((section) => section.fields) ?? [];
  const termChoices = (): [null, TicketField][] =>
    d?.repeatableTerms
      ?.filter((section) => state?.[section.id]?.length)
      .flatMap((section) =>
        section.fields
          .filter((f) => f.choices !== null && (entry || !f.retainedLabels))
          .map((f) => [null, f] as [null, TicketField]),
      ) ?? [];
  const termRefresh = (field: string) =>
    termChoices().filter(([, f]) => f.refreshOn?.includes(field));
  const listed = () => [
    ...everyField(
      (f, side) =>
        f.choices !== null &&
        (entry ? f.state === "editable" : !!valuesOf(side)[f.id]?.value),
    ),
    ...termChoices(),
  ];
  // The fields that depend on a field of the same side, however indirectly: their lists change with it.
  function dependents(
    side: string | null,
    field: string,
  ): [string | null, TicketField][] {
    const found = new Map<string, [string | null, TicketField]>(),
      all = [null, ...state!.sides.map((s) => s.code)].flatMap((at) =>
        fieldsOf(at).map((f) => [at, f] as [string | null, TicketField]),
      );
    for (
      const parents: [string | null, string][] = [[side, field]];
      parents.length;
    ) {
      const [scope, parent] = parents.shift()!;
      for (const [at, child] of all.filter(
        ([at, f]) =>
          [
            ...f.dependsOn,
            ...(f.refreshOn ?? []),
            ...(f.visibleWhen ? [f.visibleWhen.field] : []),
          ].includes(parent) &&
          (!fieldsOf(at).some((f) => f.id === parent) || at === scope),
      )) {
        const key = keyOf(at, child.id);
        if (found.has(key)) continue;
        found.set(key, [at, child]);
        parents.push([at, child.id]);
      }
    }
    return [...found.values()].filter(([, f]) => f.choices !== null);
  }
  function dependencyFilled(side: string | null, parent: string) {
    if (fieldsOf(side).some((f) => f.id === parent))
      return !!valuesOf(side)[parent]?.value;
    return everyField((f) => f.id === parent).some(
      ([at, f]) => !!valuesOf(at)[f.id]?.value,
    );
  }
  async function readChoices(targets: [string | null, TicketField][]) {
    await Promise.all(
      targets.map(async ([side, f]) => {
        const key = keyOf(side, f.id),
          n = (asked.get(key) ?? 0) + 1;
        asked.set(key, n);
        choiceReads.get(key)?.abort();
        choiceReads.delete(key);
        // A list whose parent has no value yet lists nothing and is not asked for.
        const term = side === null && termFields().includes(f);
        if (
          !term &&
          (!fieldVisible(f, valuesOf(side)) ||
            f.dependsOn.some((parent) => !dependencyFilled(side, parent)))
        ) {
          delete choices[key];
          delete choiceErrors[key];
          return;
        }
        const controller = new AbortController(),
          signal = AbortSignal.any([lifetime.signal, controller.signal]),
          edit = choiceEdits.get(key);
        choiceReads.set(key, controller);
        try {
          const r = await readField<{
            choices: TicketChoice[];
            startingValue?: TicketLookup | null;
            selectionConflict?: string;
          }>(
            "tickets/choices",
            { context: o.context(), draft: draft(), side, field: f.id },
            signal,
          );
          if (signal.aborted || asked.get(key) !== n || !current()) return;
          choices[key] = r.choices;
          delete choiceErrors[key];
          if (r.selectionConflict && choiceEdits.get(key) === edit) {
            if (userInteracted) choiceErrors[key] = r.selectionConflict;
            later();
            return;
          }
          if (
            !term &&
            entry &&
            state &&
            choiceEdits.get(key) === edit &&
            !blocked()
          ) {
            const before = sent();
            state = resolveChoice(
              state,
              side,
              f.id,
              r.choices,
              retainedChoices.get(key),
              clearedChoices.has(key) ? null : r.startingValue,
            );
            retainedChoices.delete(key);
            if (sent() !== before) {
              state = nextPreview(state).state;
              bookable = undefined;
              cancelPreview();
              if (userInteracted) {
                panel = {
                  ...panel,
                  sideGroups: undefined,
                  sideGroupsReason: undefined,
                  status: { kind: "updating", text: "Updating…" },
                };
                settle();
              }
              void readChoices(dependents(side, f.id));
            }
          }
        } catch (error) {
          if (signal.aborted || asked.get(key) !== n) return;
          choices[key] = [];
          if (userInteracted) choiceErrors[key] = reasonOf(error);
        } finally {
          if (choiceReads.get(key) === controller) choiceReads.delete(key);
        }
        later();
      }),
    );
  }
  // Every lookup reads the whole draft, so all of them are read again once it changed.
  async function readLookups() {
    const asking = sent();
    if (asking === looked) return;
    looked = asking;
    lookupRead?.abort();
    const controller = (lookupRead = new AbortController()),
      signal = AbortSignal.any([lifetime.signal, controller.signal]),
      context = o.context();
    const answers = await Promise.all(
      everyField((f) => f.lookup !== null)
        .filter(
          ([side, f]) =>
            f.state !== "editable" || !clearedChoices.has(keyOf(side, f.id)),
        )
        .map(async ([side, f]) => {
          try {
            return {
              side,
              f,
              found: await readField<TicketLookup>(
                "tickets/lookup",
                { context, draft: JSON.parse(asking), side, field: f.id },
                signal,
              ),
            };
          } catch (error) {
            return { side, f, found: undefined, refused: reasonOf(error) };
          }
        }),
    );
    // Answers for a draft since edited are dropped, and that draft counts as unread, so returning to it reads its lookups again.
    if (signal.aborted || lookupRead !== controller) return;
    lookupRead = undefined;
    if (!alive || !state || sent() !== asking) {
      if (looked === asking) looked = undefined;
      return;
    }
    const refresh = new Map<string, [string | null, TicketField]>();
    for (const a of answers) {
      const key = keyOf(a.side, a.f.id);
      if (a.found) {
        const before = valuesOf(a.side)[a.f.id]?.value,
          children = dependents(a.side, a.f.id).map(([at, f]) => ({
            at,
            f,
            value: valuesOf(at)[f.id],
          }));
        state = applyLookup(state, a.side, a.f.id, a.found);
        delete lookupErrors[key];
        if (
          a.f.state === "editable" &&
          before !== valuesOf(a.side)[a.f.id]?.value
        )
          for (const child of children) {
            const key = keyOf(child.at, child.f.id);
            if (child.value?.value) retainedChoices.set(key, child.value);
            refresh.set(key, [child.at, child.f]);
          }
      } else {
        state = dropLookup(state, a.side, a.f.id);
        lookupErrors[key] = a.refused!;
      }
    }
    // A lookup that filled a term changed the draft, which is previewed in turn.
    if (sent() !== asking) {
      state = nextPreview(state).state;
      bookable = undefined;
      previewRead?.abort();
      panel = {
        ...panel,
        sideGroups: undefined,
        sideGroupsReason: undefined,
        status: { kind: "updating", text: "Updating…" },
      };
      settle();
    }
    if (refresh.size) void readChoices([...refresh.values()]);
    draw();
  }
  function settle() {
    clearTimeout(settling);
    settling = setTimeout(() => void preview(), settleMs);
  }
  async function preview() {
    clearTimeout(settling);
    settling = undefined;
    if (!state || blocked() || !descriptionReady()) return;
    previewRead?.abort();
    const controller = (previewRead = new AbortController()),
      signal = AbortSignal.any([lifetime.signal, controller.signal]);
    const next = nextPreview(state),
      value = draftOf(next.state),
      asking = previewIdentity(value);
    state = next.state;
    panel = {
      ...panel,
      sideGroups: undefined,
      sideGroupsReason: undefined,
      status: { kind: "updating", text: "Updating…" },
    };
    draw();
    void readLookups();
    await readSplit(value, signal);
    if (signal.aborted) return;
    const body = { context: o.context(), draft: value, ...amendmentTerms() };
    let outcome: { preview: TicketPreview } | { refused: unknown };
    try {
      outcome = {
        preview: await o.api<TicketPreview>(
          amendment ? "tickets/amend-preview" : "tickets/preview",
          body,
          signal,
        ),
      };
    } catch (error) {
      outcome = { refused: error };
    }
    // Only the latest preview is drawn: an answer that arrives after a newer edit or preview is discarded.
    if (
      signal.aborted ||
      !alive ||
      !state ||
      !acceptPreview(state, next.serial)
    )
      return;
    try {
      if ("preview" in outcome && !isCatalogueSource(outcome.preview.source))
        throw Error("The preview did not identify its exact trade terms.");
      panel = previewed(panel, outcome, {
        sideGroupsRequired: d?.sideGroupsRequired,
        fieldGroups: d ? ticketFieldGroups(d) : undefined,
        retained: false,
      });
      bookable = "preview" in outcome ? asking : undefined;
      previewSource = "preview" in outcome ? outcome.preview.source : undefined;
    } catch (error) {
      panel = previewed(panel, { refused: error });
      bookable = undefined;
    }
    draw();
  }
  // One change of the person's: it is drawn at once, any preview still out is outrun, and the draft previews once changes settle.
  function change(
    apply: (s: TicketState) => TicketState,
    lists: "all" | [string | null, TicketField][],
    describe = false,
  ) {
    if (!state || blocked() || (!describe && !descriptionReady())) return;
    userInteracted = true;
    try {
      state = nextPreview(apply({ ...state, notices: [] })).state;
    } catch (error) {
      state = { ...state, notices: [reasonOf(error)] };
      draw();
      return;
    }
    bookable = undefined;
    cancelPreview();
    if (describe) {
      said = "";
      void refreshDescription();
      return;
    }
    said = "";
    panel = {
      ...panel,
      sideGroups: undefined,
      sideGroupsReason: undefined,
      status: { kind: "updating", text: "Updating…" },
    };
    draw();
    settle();
    void readChoices(lists === "all" ? listed() : lists);
  }
  const retry = () =>
    listed().filter(([side, f]) => keyOf(side, f.id) in choiceErrors);
  const on: TicketEvents = {
    calendar: (side, policy) =>
      change((s) => setCalendarPolicy(s, side, policy), "all"),
    amend: o.onAmend,
    edit: (side, field, value) => {
      const key = keyOf(side, field);
      choiceEdits.set(key, (choiceEdits.get(key) ?? 0) + 1);
      retainedChoices.delete(key);
      entered.set(key, (entered.get(key) ?? 0) + 1);
      unresolved.delete(key);
      delete lookupErrors[key];
      if (value) clearedChoices.delete(key);
      else clearedChoices.add(key);
      if (state)
        for (const [at, f] of dependents(side, field)) {
          const prior = valuesOf(at)[f.id];
          if (prior?.value) retainedChoices.set(keyOf(at, f.id), prior);
        }
      change(
        (s) => setValue(s, side, field, value),
        side === null
          ? "all"
          : [...dependents(side, field), ...termRefresh(field), ...retry()],
        side === null &&
          fieldsOf(null).some((f) => f.id === field && f.refreshDescription),
      );
    },
    // A local date-time is resolved in the user's zone by the managed resolver; a time the clock repeats or skips is refused, not guessed.
    editLocal: (side, field, local) => {
      const key = keyOf(side, field),
        zone = o.zone(),
        n = (entered.get(key) ?? 0) + 1;
      entered.set(key, n);
      delete lookupErrors[key];
      if (!local) {
        unresolved.delete(key);
        on.edit(side, field, "");
        return;
      }
      unresolved.add(key);
      draw();
      const latest = () => {
        if (!current() || entered.get(key) !== n) return false;
        if (zone === o.zone()) return true;
        lookupErrors[key] =
          "The display time zone changed. Re-enter this time in the current zone.";
        draw();
        return false;
      };
      void o
        .api<{ candidates: { instant: string }[] }>("time/inspect", {
          localTime: local,
          timeZone: zone,
        })
        .then(
          (result) => {
            if (!latest()) return;
            if (result.candidates.length === 1) {
              unresolved.delete(key);
              on.edit(side, field, result.candidates[0].instant);
              return;
            }
            lookupErrors[key] =
              result.candidates.length === 0
                ? `${local} does not occur in ${zone}; the clock skips it.`
                : `${local} occurs twice in ${zone}; choose a time the clock does not repeat.`;
            draw();
          },
          (error) => {
            if (latest()) {
              lookupErrors[key] = reasonOf(error);
              draw();
            }
          },
        );
    },
    accept: (side, field) => change((s) => acceptOffer(s, side, field), []),
    selectSide: (code) => {
      selectedSide = tab = code;
      draw();
    },
    tab: (id) => {
      tab = id;
      if (state!.sides.some((s) => s.code === id)) selectedSide = id;
      draw();
    },
    level: (next) => {
      level = next;
      closed = new Set();
      draw();
    },
    toggle: (row, open) => {
      if (open) closed.delete(row);
      else closed.add(row);
    },
    addTerm: (section) =>
      change((s) => ({ ...s, [section]: [...(s[section] ?? []), {}] }), "all"),
    editTerm: (section, index, id, value) =>
      change(
        (s) => ({
          ...s,
          [section]: s[section]?.map((row, n) => {
            if (n !== index) return row;
            const next = { ...row, [id]: value };
            return Object.fromEntries(
              termFields(section)
                .filter(
                  (f) => termFieldVisible(f, next) && Object.hasOwn(next, f.id),
                )
                .map((f) => [f.id, next[f.id as keyof typeof next]]),
            );
          }),
        }),
        [...dependents(null, id), ...termRefresh(id)],
      ),
    removeTerm: (section, index) =>
      change(
        (s) => ({ ...s, [section]: s[section]?.filter((_, n) => n !== index) }),
        "all",
      ),
    addSide: (kind) => change((s) => addSide(s, kind), "all"),
    removeSide: (code) => {
      if (selectedSide === code) selectedSide = null;
      if (tab === code) tab = "instrument";
      for (const read of [choices, choiceErrors, lookupErrors])
        for (const key of Object.keys(read))
          if (key.startsWith(`${code}.`)) delete read[key];
      for (const key of [...unresolved])
        if (key.startsWith(`${code}.`)) unresolved.delete(key);
      for (const [key, controller] of choiceReads)
        if (key.startsWith(`${code}.`)) {
          controller.abort();
          choiceReads.delete(key);
        }
      change((s) => removeSide(s, code), "all");
    },
    preview: () => {
      userInteracted = true;
      void preview();
    },
    book: () => {
      userInteracted = true;
      void book();
    },
    enter: (side, at, value) => {
      if (
        !current() ||
        !entryKey ||
        !actions?.record.allowed ||
        day?.pending.command ||
        recording
      )
        return;
      day = {
        side,
        day: at,
        values: { quantity: value },
        pending: new PendingCommand(definiteTicketRefusal),
        text: "",
      };
      entries.set(entryKey, day);
      draw();
    },
    entryValue: (field, value) => {
      if (day && !day.pending.command) day.values[field] = value;
    },
    cancelEntry: () => {
      if (!day || day.pending.command || recording) return;
      entries.delete(entryKey!);
      day = undefined;
      draw();
    },
    record: () => void record(),
    checkEntry: () => void checkRecord(),
    retryEntry: () => void sendRecord(),
  };

  function entryView(): TicketEntry | null {
    return day
      ? {
          side: day.side,
          day: day.day,
          fields: quantityRecordFields,
          values: day.values,
          choices: quantityRecordChoices,
          pending: !!day.pending.command,
          sending: recording,
          text: day.text,
        }
      : null;
  }
  // A day's record is built against the trade revision and the day's previous record of its kind as the daily quantity read returns them now.
  async function record() {
    const at = day;
    if (
      !current() ||
      o.readOnly ||
      !at ||
      at.pending.command ||
      recording ||
      !o.opened ||
      !quantityPolicy
    )
      return;
    recording = true;
    at.text = "";
    draw();
    try {
      // The day is recorded under the binding this ticket opened, the one that governs it.
      const read = await o.api<GasQuantityView>("gas/quantities/read", {
        context: o.context(),
        tradeId: o.opened.tradeId,
        bindingId: o.opened.bindingId,
        selectionPolicy: quantityPolicy,
        includeHistory: false,
      });
      if (!current()) return;
      const row = read.rows.find(
        (r) => r.sideCode === at.side && r.day === at.day,
      );
      if (!row)
        throw Error(
          `The trade has no daily quantity for ${at.side} on ${at.day}.`,
        );
      const v = at.values;
      at.pending.begin(
        "gas/quantities/record",
        quantityRecord(o.context(), read, row, {
          kind: v.kind ?? "",
          status: v.status ?? "",
          quantity: v.quantity ?? "",
          evidence: v.evidence ?? "",
        }),
      );
    } catch (error) {
      at.text = `Record refused: ${reasonOf(error)}`;
    } finally {
      recording = false;
    }
    if (at.pending.command) await sendRecord();
    else draw();
  }
  async function sendRecord() {
    const at = day,
      command = at?.pending.command;
    if (!current() || o.readOnly || !at || !command || recording) return;
    const uncertain = at.pending.sending();
    recording = true;
    at.text = "";
    draw();
    try {
      const r = await o.api<GasQuantityReceipt>(command.path, {
        ...command.body,
        operationId: command.operationId,
      });
      recording = false;
      await recorded(at, command, r);
    } catch (error) {
      recording = false;
      if (!current()) return;
      at.pending.failed((error as { code?: string }).code, uncertain);
      at.text = at.pending.command
        ? `The quantity record is not confirmed: ${reasonOf(error)}`
        : `Record refused: ${reasonOf(error)}`;
      draw();
    }
  }
  async function checkRecord() {
    const at = day,
      command = at?.pending.command;
    if (!current() || o.readOnly || !at || !command || recording) return;
    try {
      const r = await o.api<GasQuantityReceipt | { found: false }>(
        "gas/quantities/status",
        { operationId: command.operationId },
      );
      if (!current()) return;
      if ("revisionId" in r) await recorded(at, command, r);
      else {
        at.text =
          "No accepted quantity record was found. Retry the original record.";
        draw();
      }
    } catch (error) {
      if (!current()) return;
      at.text = `The record status could not be read: ${reasonOf(error)}`;
      draw();
    }
  }
  // Once recorded, the ticket reads the trade again and draws the backend's schedule; the cells that moved are marked.
  async function recorded(
    at: Entry,
    command: RequestCommand,
    r: GasQuantityReceipt,
  ) {
    // A replacement ticket holds the same retained Entry. Only its own status or
    // retry response may settle it; an abandoned view cannot strand its controls.
    if (!current()) return;
    if (!recordedBy({ ...command.body, operationId: command.operationId }, r)) {
      at.text =
        "The record response could not be reconciled with its command. Check its status.";
      draw();
      return;
    }
    at.pending.clear();
    entries.delete(entryKey!);
    day = undefined;
    said = `Quantity revision ${r.revision} recorded${r.unchanged ? " · existing business fact retained" : ""}.`;
    try {
      await readTrade();
    } catch (error) {
      fail(error);
    }
  }
  async function readTrade() {
    const requested = o.context(),
      at = JSON.stringify(requested);
    const r = await o.api<TicketTrade>(
      "tickets/trade",
      { context: requested, product: o.product, ...(o.opened ?? amendment)! },
      lifetime.signal,
    );
    if (!current() || at !== contextKey()) return;
    if (amendment && !r.actions.amend.allowed)
      throw Error(r.actions.amend.reason);
    if (amendment) {
      if (typeof r.definitionRevisionId !== "string" || !r.definitionRevisionId)
        throw Error(
          "The amendment requires its exact retained gas definition revision.",
        );
      definitionRevisionId = r.definitionRevisionId;
      const offered = r.actions.amend.policy;
      if (offered !== replace && offered !== forward)
        throw Error("The trade read did not name a supported amendment.");
      // A retained request resends its own body; any new request takes the amendment the trade read offers now.
      policy = offered;
      if (policy === forward) {
        if (
          !Array.isArray(r.bindings) ||
          !r.bindings.length ||
          r.bindings[r.bindings.length - 1]!.instrumentId !==
            amendment.bindingId
        )
          throw Error(
            "A running amendment starts from the trade's latest terms and shows every binding it keeps.",
          );
        bindings = r.bindings;
        forwardTerms.hidden = false;
        drawKept();
      }
    }
    // A trade that records day quantities names the selection its schedule shows, whether or not this reader may record one here.
    if (
      r.actions.record.allowed &&
      !(typeof r.quantityPolicy === "string" && r.quantityPolicy)
    )
      throw Error(
        "A booked read that offers day entries must name the quantity selection its schedule shows.",
      );
    if (mode === "booked" && (o.sideSchedule || o.presentation === "terms")) {
      if (
        r.snapshotId !== requested.snapshotId ||
        !r.context?.contextId ||
        !r.context.effectiveOn ||
        !r.context.knownAt ||
        (requested.knowledgeMode === "retained" &&
          r.context.contextId !== requested.contextId)
      )
        throw Error(
          "The booked schedule response does not match its certified snapshot and context.",
        );
      scheduleContext = {
        ...requested,
        snapshotId: r.snapshotId,
        ...retainedKnowledge(r.context),
      };
    }
    if (descriptionSelectors().length) {
      d = await selectedDescription(r.draft, lifetime.signal);
      if (!current()) return;
    }
    if (o.retainedTarget) {
      const expected = o.retainedTarget,
        target = r.lifecycleTarget;
      if (
        !o.readOnly ||
        expected.scopeId !== o.opened?.tradeId ||
        expected.bindingId !== o.opened?.bindingId ||
        target?.handler !== expected.handler ||
        target.scopeId !== expected.scopeId ||
        target.bindingId !== expected.bindingId
      )
        throw Error(
          "The saved terms reply did not retain the exact retained target. Refresh the selected agreement.",
        );
    }
    if (o.requireRetainedChoices) {
      const fields = d!.tradeFields.filter((field) => field.choices !== null),
        labels = r.retainedChoices;
      const invalid = () =>
        Error(
          "Reread the exact retained choice labels for these saved terms; new-entry discovery cannot replace them.",
        );
      if (
        !o.readOnly ||
        !o.opened ||
        d!.sides.length ||
        r.draft.sides.length ||
        !labels ||
        typeof labels !== "object" ||
        Array.isArray(labels) ||
        Object.keys(labels).length !== fields.length ||
        Object.keys(labels).some(
          (id) => !fields.some((field) => field.id === id),
        )
      )
        throw invalid();
      for (const field of fields) {
        const list = labels[field.id],
          choice = list?.[0];
        if (
          !Array.isArray(list) ||
          list.length !== 1 ||
          !choice ||
          Object.keys(choice).length !== 2 ||
          typeof choice.value !== "string" ||
          choice.value !== r.draft.trade[field.id] ||
          !choice.value ||
          typeof choice.label !== "string" ||
          !choice.label.trim()
        )
          throw invalid();
      }
      for (const key of Object.keys(choices)) delete choices[key];
      for (const field of fields)
        choices[field.id] = cloneRead(labels[field.id]);
    }
    state = ticketOf(d!, r.draft);
    actions = o.readOnly
      ? {
          ...r.actions,
          record: { allowed: false, reason: "This trade window is read only." },
        }
      : r.actions;
    quantityPolicy = r.quantityPolicy ?? undefined;
    if (mode === "booked" && o.sideSchedule) {
      sideSlots = r.sideSlots;
      requireScheduleMembers(state, r.scheduleEntries, sideSlots);
      if (tab === "") {
        if (!state.sides.length)
          throw Error("This trade has no Side schedules.");
        selectedSide = tab = state.sides[0].code;
      }
    }
    for (const [editor, action] of [
      [exercise, r.actions.recordExercise],
      [swing, r.actions.recordSwing],
    ] as const) {
      if (!editor) continue;
      if (
        action?.allowed &&
        (action.readContextId !== r.context.contextId ||
          action.tradeId !== o.opened!.tradeId ||
          action.instrumentId !== o.opened!.bindingId ||
          action.expectedRevision !== o.opened!.revision)
      )
        throw Error(
          "The election action did not match the exact booked trade and retained read.",
        );
      editor?.select(
        action ? carryReadReferences(action, r.context) : undefined,
        requested,
        r.quantityUnit,
      );
    }
    measures = r.measures ?? null;
    currency = r.currency;
    facilityAllocations = o.presentation ? [] : r.facilityAllocations;
    panel = previewed(
      panel,
      { preview: r },
      {
        sideGroupsRequired: d?.sideGroupsRequired,
        fieldGroups: d ? ticketFieldGroups(d) : undefined,
        retained: mode === "booked",
      },
    );
    if (panel.status.kind === "current")
      panel = {
        ...panel,
        status: {
          kind: "current",
          text: amendment
            ? policy === forward
              ? "State the terms from the effective gas day, enter a reason and preview before saving a new revision."
              : "Edit the retained terms, enter a reason and preview before saving a new revision."
            : "Booked terms and their retained schedule.",
        },
      };

    draw();
  }

  function retain() {
    transport!.write(pending.command);
  }
  async function book() {
    if (!state || blocked() || entry?.groupReview) return;
    if (hasUnresolvedFields()) {
      say("Book once every local time you entered resolves to one instant.");
      return;
    }
    if (!previewCurrent()) {
      say("Save once the preview of your latest change is up to date.");
      return;
    }
    pending.begin(amendment ? "tickets/amend" : "tickets/book", {
      context: o.context(),
      draft: draft(),
      ...(!amendment
        ? { definitionRevisionId: previewSource?.definitionRevisionId }
        : {}),
      ...amendmentTerms(),
    });
    retain();
    await send();
  }
  async function send() {
    const command = pending.command;
    if (!current() || !command || sending) return;
    const uncertain = pending.sending();
    retain();
    sending = true;
    said = "";
    draw();
    try {
      const r = await o.api<TicketReceipt>(command.path, {
        ...command.body,
        operationId: command.operationId,
      });
      sending = false;
      receipt(command, r);
    } catch (error) {
      sending = false;
      if (!current()) return;
      pending.failed((error as { code?: string }).code, uncertain);
      retain();
      say(
        pending.command
          ? `The booking is not confirmed: ${reasonOf(error)}`
          : `Booking refused: ${reasonOf(error)}`,
      );
    }
  }
  async function check() {
    const command = pending.command;
    if (!current() || !command || sending) return;
    try {
      const profile = (command.body.draft as TicketDraft | undefined)?.trade
        ?.profile;
      const r = await o.api<TicketReceipt | { found: false }>(
        "tickets/status",
        {
          operationId: command.operationId,
          product: o.product,
          ...(typeof profile === "string" ? { profile } : {}),
        },
      );
      if ("tradeId" in r) receipt(command, r);
      else say("No completed booking was found. Retry the original booking.");
    } catch (error) {
      say(`The booking status could not be read: ${reasonOf(error)}`);
    }
  }
  function receipt(command: RequestCommand, r: TicketReceipt) {
    // A remounted ticket reconciles the retained request itself. An old reply
    // cannot clear or overwrite a newer request owned by that same actor.
    if (!current()) return;
    const expected =
      command.path === "tickets/amend"
        ? Number(command.body.expectedRevision) + (r.unchanged ? 0 : 1)
        : 1;
    if (
      r.operationId !== command.operationId ||
      r.revision !== expected ||
      typeof r.tradeId !== "string" ||
      (command.path === "tickets/amend" && r.tradeId !== command.body.tradeId)
    ) {
      say(
        "The trade response could not be reconciled with its request. Check its status.",
      );
      return;
    }
    pending.clear();
    retain();
    booked = r.tradeId;
    say(
      command.path === "tickets/amend"
        ? r.unchanged
          ? `No contract changes · revision ${r.revision} retained.`
          : `Amendment saved · revision ${r.revision}.`
        : "Trade booked.",
    );
    entry!.booked({ tradeId: r.tradeId });
  }

  async function load() {
    try {
      const context = o.context(),
        at = JSON.stringify(context);
      d = await o.api<TicketDescription>(
        "tickets/description",
        { context, product: o.product },
        lifetime.signal,
      );
      if (!current()) return;
      if (at !== contextKey())
        throw Error(
          "The ticket context changed. Reload its description before continuing.",
        );
      if (d.product !== o.product)
        throw Error(
          "The ticket description did not match the explicitly requested product.",
        );
      requireDescriptionSelection(d);
      initialDescription = d;
      level = d.levels[0];
      if (o.opened) await readTrade();
      else {
        // A booking whose outcome is unknown opens with the exact terms it was sent with, to be checked or retried, never edited.
        if (saved) {
          // Terms the ticket cannot show still leave the request to be checked or retried.
          if (descriptionSelectors().length) {
            d = await selectedDescription(
              saved.body.draft as TicketDraft,
              lifetime.signal,
            );
            if (!current()) return;
          }
          try {
            state = ticketOf(d, saved.body.draft as TicketDraft);
          } catch (error) {
            fail(error);
            drawBooking();
            return;
          }
        } else if (amendment) {
          if (!d.modes.includes("amend"))
            throw Error("This ticket does not support amendments.");
          await readTrade();
        } else
          state = entry?.initialDraft
            ? ticketOf(d, entry.initialDraft)
            : newTicket(d);
        opened = sent();
      }
      draw();
      if (!o.requireRetainedChoices) void readChoices(listed());
    } catch (error) {
      fail(error);
      drawBooking();
    }
  }
  view.inert = !!entry && blocked();
  drawBooking();
  void load();
  return {
    reviewed: () =>
      state &&
      !blocked() &&
      !hasUnresolvedFields() &&
      previewCurrent() &&
      previewSource
        ? {
            draft: draft(),
            definitionRevisionId: previewSource.definitionRevisionId,
          }
        : undefined,
    unsaved: () =>
      !!exercise?.unsaved() ||
      !!swing?.unsaved() ||
      !!day ||
      (!!entry &&
        !!state &&
        booked === undefined &&
        (!!pending.command || sent() !== opened || (!!amendment && !!reason))),
    pending: () =>
      !!exercise?.pending() ||
      !!swing?.pending() ||
      recording ||
      !!pending.command ||
      !!day?.pending.command,
    destroy() {
      alive = false;
      lifetime.abort();
      clearTimeout(settling);
      drawn?.destroy();
      delete host.dataset.userTimeTicket;
      host.replaceChildren();
    },
  };
}
