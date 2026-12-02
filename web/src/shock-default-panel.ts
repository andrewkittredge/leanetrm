// D502: a curve's default price shock, as the curve editors and the risk report show and change it. The backend validates,
// resolves the default in force at a close and its knowledge cutoff, and records revisions; this module only collects and shows.
import { emptyGridLayout, renderDataGrid } from "./data-grid.js";
import { displayInstant, publicText } from "./market-view.js";
import { zonedField } from "./user-time.js";
import {
  shockDefaultText,
  shockDefaultValue,
  type ShockDefault,
  type ShockOwner,
} from "./shock-defaults.js";

type Api = <T>(path: string, body?: unknown) => Promise<T>;
type Revision = {
  id: string;
  revision: number;
  default: ShockDefault;
  effectiveAt: string | null;
  knownAt: string;
  reason: string;
};
type State = {
  stated: ShockOwner;
  owner: ShockOwner;
  status: "configured" | "missing";
  selected: Revision | null;
  headRevision: number;
};
type Setup = {
  context: unknown;
  asOf: string;
  states: State[];
  canEdit: boolean;
};

function failWith(message: string): never {
  throw Error(message);
}
function el<K extends keyof HTMLElementTagNameMap>(
  tag: K,
  text?: string,
): HTMLElementTagNameMap[K] {
  const node = document.createElement(tag);
  if (text !== undefined) node.textContent = text;
  return node;
}

/** The fields of a default, which the curve editors require to publish a version and the revise form reuses. */
export function shockDefaultFields(id: string, absoluteOnly: boolean) {
  const element = el("fieldset"),
    basis = el("select"),
    amount = el("input"),
    ticks = el("input"),
    help = el("p");
  element.className = "shock-default-fields";
  element.append(el("legend", "Default price shock"));
  basis.id = id + "-basis";
  amount.id = id + "-amount";
  ticks.id = id + "-ticks";
  basis.append(
    new Option("Choose how it is stated…", ""),
    new Option("Absolute amount in the curve's price unit", "absolute"),
    ...(absoluteOnly
      ? []
      : [new Option("Trading ticks of the shocked quote", "trading_ticks")]),
  );
  amount.type = "text";
  amount.inputMode = "decimal";
  amount.maxLength = 45;
  amount.autocomplete = "off";
  amount.placeholder = "Positive amount";
  ticks.type = "number";
  ticks.min = "1";
  ticks.max = "1000";
  ticks.step = "1";
  ticks.placeholder = "1 to 1000";
  const label = (text: string, control: HTMLElement) => {
    const node = el("label", text);
    node.htmlFor = control.id;
    return node;
  };
  const amountRow = el("div"),
    ticksRow = el("div");
  amountRow.append(label("Amount", amount), amount);
  ticksRow.append(label("Trading ticks", ticks), ticks);
  help.className = "field-help";
  help.textContent = absoluteOnly
    ? "Risk shocks this curve's output up and down by this amount unless a run states another size. A custom output has no trading tick."
    : "Risk shocks this curve up and down by this size unless a run states another. There is no built-in size.";
  const sync = () => {
    amountRow.hidden = basis.value !== "absolute";
    ticksRow.hidden = basis.value !== "trading_ticks";
  };
  basis.onchange = sync;
  const basisRow = el("div");
  basisRow.append(label("Stated as", basis), basis);
  element.append(basisRow, amountRow, ticksRow, help);
  sync();
  return {
    element,
    value: () =>
      shockDefaultValue(basis.value, amount.value, ticks.value, absoluteOnly),
    /** Shows a default, or clears the fields when there is none to show: nothing is filled in on the person's behalf. */
    set(value: ShockDefault | null) {
      basis.value = value?.basis ?? "";
      amount.value = value?.amount ?? "";
      ticks.value = value?.ticks ? String(value.ticks) : "";
      sync();
    },
    disabled(off: boolean) {
      for (const control of [basis, amount, ticks]) control.disabled = off;
    },
  };
}

/** The default in force for an owner at the selected close, as its editor pre-fills a new version from it; null when it has none. */
export async function currentShockDefault(
  api: Api,
  snapshotId: string,
  owner: ShockOwner,
): Promise<ShockDefault | null> {
  const setup = await api<Setup>("curve-shock-defaults/setup", {
    snapshotId,
    owners: [owner],
  });
  return setup.states[0]?.selected?.default ?? null;
}

/**
 * One owner's default: the revision in force at the selected close, its known revisions in a table, and, with publishing authority in
 * a working view, a form that records the next revision. A command keeps its request identity until it succeeds.
 */
export function shockDefaultPanel(o: {
  api: Api;
  zone: () => string;
  snapshotId: () => string;
  owner: ShockOwner;
  label: string;
  absoluteOnly: boolean;
  onRecorded?: () => void;
}) {
  const element = el("section"),
    status = el("p"),
    table = el("div"),
    more = el("p"),
    form = el("form"),
    fields = shockDefaultFields("shock-default-revise", o.absoluteOnly);
  element.className = "shock-default-panel";
  status.className = "field-help";
  status.setAttribute("role", "status");
  more.className = "field-help";
  const effective = el("input"),
    fromStart = el("input"),
    reason = el("input"),
    record = el("button", "Record default"),
    error = el("p");
  fromStart.type = "checkbox";
  fromStart.id = "shock-default-from-start";
  effective.id = "shock-default-effective";
  reason.id = "shock-default-reason";
  reason.type = "text";
  reason.maxLength = 500;
  reason.required = true;
  reason.placeholder = "Why this default";
  record.type = "submit";
  error.className = "field-error";
  error.hidden = true;
  const startLabel = el("label");
  startLabel.append(fromStart, " From the curve's start");
  const effectiveLabel = el("label", "Effective");
  effectiveLabel.htmlFor = effective.id;
  const effectiveRow = el("div");
  effectiveRow.append(effectiveLabel, effective);
  const instant = zonedField(effective, o.zone, o.api);
  const reasonLabel = el("label", "Reason");
  reasonLabel.htmlFor = reason.id;
  const reasonRow = el("div");
  reasonRow.append(reasonLabel, reason);
  form.append(
    fields.element,
    startLabel,
    effectiveRow,
    reasonRow,
    record,
    error,
  );
  form.hidden = true;
  element.append(
    el("h4", publicText(`Default price shock · ${o.label}`)),
    status,
    table,
    more,
    form,
  );
  fromStart.onchange = () => {
    effectiveRow.hidden = fromStart.checked;
  };
  let setup: Setup | undefined,
    pending: { body: string; requestId: string } | undefined;

  async function load() {
    setup = await o.api<Setup>("curve-shock-defaults/setup", {
      snapshotId: o.snapshotId(),
      owners: [o.owner],
    });
    const state = setup.states[0];
    status.textContent = state.selected
      ? publicText(
          `In force at this close: ${shockDefaultText(state.selected.default)} (revision ${state.selected.revision}).`,
        )
      : state.headRevision
        ? "No revision is in force at this close: the known ones take effect later."
        : "This curve has no default price shock. A risk run asks for its size.";
    const history = await o.api<{ revisions: Revision[]; hasMore: boolean }>(
      "curve-shock-defaults/history",
      {
        context: setup.context,
        asOf: setup.asOf,
        owner: state.owner,
        offset: 0,
        limit: 25,
      },
    );
    table.replaceChildren();
    if (history.revisions.length)
      renderDataGrid(
        table,
        "curve-shock-default-history",
        "owner",
        ["Revision", "Default", "Effective", "Known", "Reason"],
        history.revisions.map((r) => [
          String(r.revision),
          shockDefaultText(r.default),
          r.effectiveAt
            ? displayInstant(r.effectiveAt, o.zone())
            : "From the curve's start",
          displayInstant(r.knownAt, o.zone()),
          publicText(r.reason),
        ]),
        [0],
        () => false,
        {
          keys: ["revision", "default", "effective", "known", "reason"],
          rowKeys: history.revisions.map((r) => r.id),
          layout: emptyGridLayout(),
          onLayout() {},
          pageSize: 25,
        },
      );
    more.textContent = history.hasMore ? "Older revisions are not shown." : "";
    more.hidden = !history.hasMore;
    // Only a revision whose predecessors all apply from the start may itself apply from the start.
    const head = history.revisions[0];
    fromStart.disabled = !!head?.effectiveAt;
    fromStart.checked = false;
    effectiveRow.hidden = fromStart.checked;
    fields.set(state.selected?.default ?? null);
    form.hidden = !setup.canEdit;
  }
  form.onsubmit = (event) => {
    event.preventDefault();
    void (async () => {
      error.hidden = true;
      record.disabled = true;
      try {
        if (!setup) throw Error("Read the curve's default first.");
        const command = {
          owner: setup.states[0].owner,
          expectedRevision: setup.states[0].headRevision,
          default: fields.value(),
          effectiveAt: fromStart.checked
            ? null
            : effective.value
              ? await instant.instant()
              : failWith(
                  "Choose when the default takes effect, or that it applies from the curve's start.",
                ),
          reason: reason.value.trim(),
        };
        if (!command.reason) throw Error("State why this default applies.");
        const body = JSON.stringify(command);
        if (pending?.body !== body)
          pending = { body, requestId: crypto.randomUUID() };
        await o.api("curve-shock-defaults/record", {
          context: setup.context,
          asOf: setup.asOf,
          command: { ...command, requestId: pending.requestId },
        });
        pending = undefined;
        reason.value = "";
        await load();
        o.onRecorded?.();
      } catch (failure) {
        error.textContent =
          failure instanceof Error ? failure.message : String(failure);
        error.hidden = false;
      } finally {
        record.disabled = false;
      }
    })();
  };
  return { element, load };
}
