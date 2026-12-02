import { cloneRead } from "./read-references.js";
import type { SideCalendarPolicy } from "./side-calendar.js";
import type {
  TermSectionId,
  TicketTermDraft,
  TicketChoice,
  TicketDescription,
  TicketDraft,
  TicketField,
  TicketLookup,
} from "./ticket-types.js";

// The state of one deal ticket: the user's values, drawn from a backend description. Every function
// returns a new state; the description alone says which fields exist, which are editable and what depends on what.
export type Source = { kind: string; label: string };
export type FieldValue = {
  value: string;
  looked?: Source;
  offered?: { value: string; kind: string; label: string };
};
export type TicketSide = {
  kind: string;
  code: string;
  values: Record<string, FieldValue>;
  calendarPolicy?: SideCalendarPolicy;
};
// removed holds the codes of the sides taken off the ticket, which no later side is given.
export type TicketState = {
  description: TicketDescription;
  trade: Record<string, FieldValue>;
  sides: TicketSide[];
  removed: string[];
  notices: string[];
  previewSerial: number;
  exerciseRights?: TicketTermDraft[];
  swingRights?: TicketTermDraft[];
};

const sideCode = (kind: string, n: number) => `${kind}-${n}`;

function lowestFreeCode(sides: TicketSide[], removed: string[], kind: string) {
  let n = 1;
  while (
    sides.some((s) => s.code === sideCode(kind, n)) ||
    removed.includes(sideCode(kind, n))
  )
    n++;
  return sideCode(kind, n);
}

export function newTicket(d: TicketDescription): TicketState {
  const sides: TicketSide[] = [];
  for (const k of d.sides)
    for (let i = 0; i < k.initial; i++)
      sides.push({
        kind: k.kind,
        code: lowestFreeCode(sides, [], k.kind),
        values: {},
      });
  return {
    description: d,
    trade: {},
    sides,
    removed: [],
    notices: [],
    previewSerial: 0,
  };
}

function fieldsOf(s: TicketState, side: string | null): TicketField[] {
  if (side === null) return s.description.tradeFields;
  const found = s.sides.find((x) => x.code === side);
  if (!found) throw new Error(`The ticket has no side '${side}'.`);
  return s.description.sides.find((k) => k.kind === found.kind)!.fields;
}

function fieldOf(s: TicketState, side: string | null, id: string): TicketField {
  const field = fieldsOf(s, side).find((x) => x.id === id);
  if (!field)
    throw new Error(
      `The ticket has no field '${id}'${side === null ? "" : ` on side '${side}'`}.`,
    );
  return field;
}

function valuesOf(s: TicketState, side: string | null) {
  return side === null ? s.trade : s.sides.find((x) => x.code === side)!.values;
}

function withValues(
  s: TicketState,
  side: string | null,
  values: Record<string, FieldValue>,
  notices: string[] = s.notices,
): TicketState {
  return side === null
    ? { ...s, trade: values, notices }
    : {
        ...s,
        notices,
        sides: s.sides.map((x) => (x.code === side ? { ...x, values } : x)),
      };
}

// A dependent chosen under the old parent is cleared, never re-picked, and the user is told.
function clearDependents(
  fields: TicketField[],
  values: Record<string, FieldValue>,
  parent: TicketField,
  notices: string[],
) {
  for (const child of fields.filter((x) => x.dependsOn.includes(parent.id))) {
    if (values[child.id]?.value) {
      notices.push(
        `${child.label} was cleared because ${parent.label} changed.`,
      );
      values[child.id] = { value: "" };
    }
    clearDependents(fields, values, child, notices);
  }
}

export function setValue(
  s: TicketState,
  side: string | null,
  field: string,
  value: string,
): TicketState {
  const changed = fieldOf(s, side, field);
  if (changed.state !== "editable")
    throw new Error(`Field '${field}' is not editable.`);
  const values = { ...valuesOf(s, side), [field]: { value } };
  if (valuesOf(s, side)[field]?.value === value)
    return withValues(s, side, values);
  const notices = [...s.notices];
  clearDependents(fieldsOf(s, side), values, changed, notices);
  return withValues(s, side, values, notices);
}

// Reconcile a refreshed list with its retained choice and backend starting value.
// The backend decides which suggestions are suitable; the UI only checks membership.
export function resolveChoice(
  s: TicketState,
  side: string | null,
  field: string,
  choices: TicketChoice[],
  previous?: FieldValue,
  starting?: TicketLookup | null,
): TicketState {
  const spec = fieldOf(s, side, field),
    current = valuesOf(s, side)[field];
  if (spec.choices === null)
    throw Error(`Field '${field}' has no choice list.`);
  const listed = (v: FieldValue | undefined) =>
    !!v?.value && choices.some((c) => c.value === v.value);
  if (starting && !choices.some((c) => c.value === starting.value))
    throw Error(`The starting value for '${field}' is not an eligible choice.`);
  const suggestion = starting
    ? { value: starting.value, looked: starting.source }
    : undefined;
  const candidate = listed(current)
    ? current
    : listed(previous)
      ? previous
      : undefined;
  const next =
    suggestion && candidate?.looked?.kind === "suggestion"
      ? suggestion
      : (candidate ?? suggestion ?? { value: "" });
  return withValues(s, side, { ...valuesOf(s, side), [field]: next });
}

const termSections: TermSectionId[] = ["exerciseRights", "swingRights"];
function savedTerms(
  description: TicketDescription,
  draft: Pick<TicketDraft, TermSectionId>,
) {
  const terms: Pick<TicketDraft, TermSectionId> = {};
  for (const id of termSections) {
    const rows = draft[id];
    if (!rows?.length) continue;
    const section = description.repeatableTerms?.find((t) => t.id === id);
    if (
      !section ||
      rows.some((row) =>
        Object.keys(row).some(
          (key) => !section.fields.some((f) => f.id === key),
        ),
      )
    )
      throw Error(
        `The ticket description does not preserve the saved ${id === "exerciseRights" ? "exercise right" : "swing right"} fields.`,
      );
    terms[id] = cloneRead(rows);
  }
  return terms;
}

// A draft the backend returned, such as a booked trade's, as a ticket whose every value is the person's.
export function ticketOf(
  d: TicketDescription,
  draft: TicketDraft,
): TicketState {
  if (draft.product !== d.product || draft.version !== d.version)
    throw new Error(
      `The draft is for ${draft.product} version ${draft.version}, not ${d.product} version ${d.version}.`,
    );
  const terms = savedTerms(d, draft);
  const values = (given: Record<string, string>) =>
    Object.fromEntries(
      Object.entries(given).map(([id, value]) => [id, { value }]),
    );
  for (const side of draft.sides)
    if (!d.sides.some((k) => k.kind === side.kind))
      throw new Error(`The ticket has no side kind '${side.kind}'.`);
  return {
    description: d,
    trade: values(draft.trade),
    sides: draft.sides.map((x) => ({
      kind: x.kind,
      code: x.code,
      ...(x.calendarPolicy
        ? { calendarPolicy: cloneRead(x.calendarPolicy) }
        : {}),
      values: values(x.values),
    })),
    removed: [],
    notices: [],
    previewSerial: 0,
    ...terms,
  };
}

export function applyLookup(
  s: TicketState,
  side: string | null,
  field: string,
  r: { value: string; source: Source },
): TicketState {
  if (!fieldOf(s, side, field).lookup)
    throw new Error(`Field '${field}' has no lookup.`);
  const current = valuesOf(s, side)[field];
  // A proposal of the value the person already holds is nothing to offer, and withdraws an earlier offer.
  if (current && !current.looked && current.value === r.value)
    return current.offered
      ? withValues(s, side, {
          ...valuesOf(s, side),
          [field]: { value: current.value },
        })
      : s;
  // Keep the original lookup source label when re-reading the same suggested value.
  if (
    current?.looked &&
    current.value === r.value &&
    (r.source.label === "Entered price" || r.source.label === "Retained price")
  )
    return s;
  const open = !current || current.value === "" || current.looked !== undefined;
  const next: FieldValue = open
    ? { value: r.value, looked: r.source }
    : { value: current.value, offered: { value: r.value, ...r.source } };
  return withValues(s, side, { ...valuesOf(s, side), [field]: next });
}

// A lookup that no longer resolves: the value it filled is emptied and its offer withdrawn; a value of the person's stays.
export function dropLookup(
  s: TicketState,
  side: string | null,
  field: string,
): TicketState {
  const current = valuesOf(s, side)[field];
  if (!current?.looked && !current?.offered) return s;
  return withValues(s, side, {
    ...valuesOf(s, side),
    [field]: { value: current.looked ? "" : current.value },
  });
}

export function acceptOffer(
  s: TicketState,
  side: string | null,
  field: string,
): TicketState {
  const offered = valuesOf(s, side)[field]?.offered;
  if (!offered) throw new Error(`Field '${field}' has no offered value.`);
  return withValues(s, side, {
    ...valuesOf(s, side),
    [field]: {
      value: offered.value,
      looked: { kind: offered.kind, label: offered.label },
    },
  });
}

export function addSide(s: TicketState, kind: string): TicketState {
  const spec = s.description.sides.find((k) => k.kind === kind);
  if (!spec) throw new Error(`The ticket has no side kind '${kind}'.`);
  if (spec.soon) throw new Error(spec.soon);
  if (s.sides.filter((x) => x.kind === kind).length >= spec.max)
    throw new Error(`A ticket takes at most ${spec.max} ${kind} sides.`);
  for (const limit of s.description.sideLimits)
    if (
      limit.kinds.includes(kind) &&
      s.sides
        .filter((x) => limit.kinds.includes(x.kind))
        .reduce(
          (sum, side) =>
            sum +
            (s.description.sides.find((k) => k.kind === side.kind)!
              .entryCount ?? 1),
          0,
        ) +
        (spec.entryCount ?? 1) >
        limit.max
    )
      throw new Error(
        `A ticket takes at most ${limit.max} ${limit.kinds.join(" and ")} sides together.`,
      );
  return {
    ...s,
    sides: [
      ...s.sides,
      { kind, code: lowestFreeCode(s.sides, s.removed, kind), values: {} },
    ],
  };
}

// A choice that named the removed side is cleared with its dependents, and the user is told; the side's code is not given again.
export function removeSide(s: TicketState, code: string): TicketState {
  const side = s.sides.find((x) => x.code === code);
  if (!side) throw new Error(`The ticket has no side '${code}'.`);
  const min = s.description.sides.find((k) => k.kind === side.kind)!.min;
  if (s.sides.filter((x) => x.kind === side.kind).length <= min)
    throw new Error(`A ticket needs at least ${min} ${side.kind} sides.`);
  const notices = [...s.notices];
  let next: TicketState = {
    ...s,
    sides: s.sides.filter((x) => x !== side),
    removed: [...s.removed, code],
  };
  for (const at of [null, ...next.sides.map((x) => x.code)]) {
    const fields = fieldsOf(next, at),
      values = { ...valuesOf(next, at) };
    for (const named of fields.filter(
      (f) => f.choices !== null && values[f.id]?.value === code,
    )) {
      notices.push(
        `${named.label} was cleared because side ${code} was removed.`,
      );
      values[named.id] = { value: "" };
      clearDependents(fields, values, named, notices);
    }
    next = withValues(next, at, values, notices);
  }
  return next;
}

/** Visibility is a backend-declared presentation condition, shared by rendering and serialization. */
function visible(field: TicketField, value: (key: string) => unknown) {
  const condition = field.visibleWhen;
  return (
    !condition ||
    condition.values.some((option) => option === value(condition.field))
  );
}
export const fieldVisible = (
  field: TicketField,
  values: Record<string, FieldValue>,
) => visible(field, (id) => values[id]?.value ?? "");
export const termValue = (row: TicketTermDraft, field: string) => row[field];
export const termFieldVisible = (field: TicketField, row: TicketTermDraft) =>
  visible(field, (id) => termValue(row, id));
export const termFieldKey = (section: string, row: number, field: string) =>
  `${section}.${row}.${field}`;

// Editable fields with a value only: soon, info and derived fields never reach the backend.
function editable(fields: TicketField[], values: Record<string, FieldValue>) {
  return Object.fromEntries(
    fields
      .filter(
        (f) =>
          f.state === "editable" &&
          fieldVisible(f, values) &&
          values[f.id]?.value,
      )
      .map((f) => [f.id, values[f.id].value]),
  );
}

export function draftOf(s: TicketState): TicketDraft {
  const d = s.description,
    terms = savedTerms(d, s);
  for (const section of d.repeatableTerms ?? []) {
    if (terms[section.id])
      terms[section.id] = terms[section.id]!.map((row) =>
        Object.fromEntries(
          section.fields.flatMap((f) => {
            const value = termValue(row, f.id);
            return f.state === "editable" &&
              termFieldVisible(f, row) &&
              value?.length
              ? [[f.id, value]]
              : [];
          }),
        ),
      );
  }
  return {
    product: d.product,
    version: d.version,
    trade: editable(d.tradeFields, s.trade),
    sides: s.sides.map((x) => ({
      kind: x.kind,
      code: x.code,
      ...(x.calendarPolicy
        ? { calendarPolicy: cloneRead(x.calendarPolicy) }
        : {}),
      values: editable(
        d.sides.find((k) => k.kind === x.kind)!.fields,
        x.values,
      ),
    })),
    ...terms,
  };
}

export function nextPreview(s: TicketState): {
  state: TicketState;
  serial: number;
} {
  const serial = s.previewSerial + 1;
  return { state: { ...s, previewSerial: serial }, serial };
}

export function acceptPreview(s: TicketState, serial: number): boolean {
  return serial === s.previewSerial;
}

export function setCalendarPolicy(
  s: TicketState,
  side: string,
  calendarPolicy: SideCalendarPolicy,
): TicketState {
  if (!s.sides.some((x) => x.code === side))
    throw Error("Choose an existing Side.");
  return {
    ...s,
    sides: s.sides.map((x) =>
      x.code === side ? { ...x, calendarPolicy: cloneRead(calendarPolicy) } : x,
    ),
  };
}
