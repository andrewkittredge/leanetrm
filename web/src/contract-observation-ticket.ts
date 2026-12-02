import { referenceName, distinctChoices } from "./market-view.js";
import { evidenceView } from "./evidence-display.js";
import { zonedField } from "./user-time.js";
import { userTime, setUserTime } from "./user-time-display.js";
import { cloneRead } from "./read-references.js";
import type { SideCalendarPolicy } from "./side-calendar.js";
import type { ReferenceKey } from "./swap-observations.js";
import type { PaymentInput } from "./swap-contract.js";
import type { ScheduledFloatingTerms } from "./scheduled-floating-editor.js";

export type ContractKey = {
  revision: { catalogId: string; revisionId: string };
  id: string;
};
export type ContractSelection = {
  mode: string;
  contract: ContractKey | null;
  promptOffset: number | null;
  roll: string | null;
  boundaries: { contract: ContractKey; rollAt: string }[] | null;
};
export type ContractObservationTerms = {
  implementation: string;
  historyPolicy: string;
  role: string;
  expiryPolicy: string;
  selection: ContractSelection;
  observations: {
    ordinal: number;
    from: string;
    to: string;
    fixingAt: string;
  }[];
};
export type ContractObservationSource = {
  definitionRevisionId: string;
  curve: string;
  name: string;
  commodity: string;
  quote: ReferenceKey;
  currencyCode: string;
  currency?: string;
  quantityCode: string;
  quantityChoices: { specification: ReferenceKey; unit: string }[];
  unit: string;
  quoteMultiplier: string;
  minimumPrice: string;
  maximumPrice: string;
  contracts: {
    contract: ContractKey;
    deliveryFrom: string;
    deliveryTo: string;
    expiry: string;
    eligibleFrom: string;
    label: string;
  }[];
  sequenceFrom: string;
  sequenceTo: string;
  selectionModes: string[];
  rollRules: string[];
  expiryPolicies: string[];
  historyPolicies: string[];
  roles: string[];
  clocks: { reference: ReferenceKey; label: string }[];
};

// This is a UI receipt, not a source resolver. Only backend-returned observation
// terms can become a new ticket source. Saved terms never rerun their selector.
export function contractObservationReceipt<T>(saved?: T) {
  let retained = saved === undefined ? undefined : cloneRead(saved),
    signature: string | undefined,
    terms: T | undefined;
  return {
    retained: () => (retained === undefined ? undefined : cloneRead(retained)),
    invalidate() {
      retained = undefined;
      signature = undefined;
      terms = undefined;
    },
    accept(request: unknown, value: T) {
      retained = undefined;
      signature = JSON.stringify(request);
      terms = cloneRead(value);
    },
    read(request: unknown): T {
      if (terms === undefined || signature !== JSON.stringify(request))
        throw Error(
          "Preview the current contract observations before pricing.",
        );
      return cloneRead(terms);
    },
  };
}

export function mountContractObservationTicket(options: {
  host: HTMLElement;
  from: string;
  to: string;
  initial?: ScheduledFloatingTerms | null;
  retainedObservations?: unknown[];
  sources: () => ContractObservationSource[];
  zone: () => string;
  context: () => Record<string, unknown>;
  calendarPolicy: () => SideCalendarPolicy;
  payment: () => PaymentInput;
  spread: () => string;
  enabled: () => boolean;
  busy: () => boolean;
  api: <T>(path: string, body: unknown) => Promise<T>;
  run: (work: () => Promise<void>) => void;
  changed: () => void;
  quoteChanged: () => void;
}) {
  const prefix = "contract-source-" + crypto.randomUUID();
  const cadence = document.createElement("p");
  cadence.className = "field-help";
  cadence.textContent =
    "One observation on every calendar day of the complete delivery month, including weekends, with an arithmetic mean. No exchange-business-day calendar or holiday/weekend carry is inferred; missing required settlements block pricing.";
  options.host.append(cadence);
  function select(label: string, role: string) {
    const wrap = document.createElement("div"),
      caption = document.createElement("label"),
      control = document.createElement("select");
    control.id = prefix + "-" + role;
    control.dataset.role = role;
    caption.htmlFor = control.id;
    caption.textContent = label;
    wrap.append(caption, control);
    options.host.append(wrap);
    return control;
  }
  function input(label: string, role: string, type = "text") {
    const wrap = document.createElement("div"),
      caption = document.createElement("label"),
      control = document.createElement("input");
    control.id = prefix + "-" + role;
    control.dataset.role = role;
    control.type = type;
    caption.htmlFor = control.id;
    caption.textContent = label;
    wrap.append(caption, control);
    options.host.append(wrap);
    return control;
  }
  const curve = select("Futures settlement curve", "contract-curve"),
    mode = select("Contract selection", "contract-selection-mode"),
    contract = select("Dated contract", "contract-exact"),
    offset = input(
      "Zero-based offset from prompt",
      "contract-offset",
      "number",
    ),
    roll = select("Prompt roll rule", "contract-roll");
  offset.min = "0";
  offset.step = "1";
  const boundaries = document.createElement("fieldset");
  boundaries.append(document.createElement("legend"));
  boundaries.firstElementChild!.textContent = "Explicit earlier roll instants";
  options.host.append(boundaries);
  const expiry = select("After contract expiry", "contract-expiry-policy"),
    history = select("Settlement corrections", "contract-history-policy"),
    role = select("Observation source role", "contract-role"),
    clock = select("Fixing clock", "contract-clock"),
    time = input(
      "Daily fixing time in selected clock · HH:mm:ss",
      "contract-fixing-time",
      "time",
    );
  time.step = "1";
  const ambiguous = select(
      "Repeated local fixing time",
      "contract-ambiguous-time",
    ),
    invalid = select("Nonexistent local fixing time", "contract-invalid-time");
  const button = document.createElement("button");
  button.type = "button";
  button.dataset.role = "contract-preview";
  button.textContent = "Preview dated contract observations";
  options.host.append(button);
  const receipt = document.createElement("div");
  receipt.dataset.role = "contract-receipt";
  receipt.className = "table-wrap";
  receipt.setAttribute("role", "status");
  options.host.append(receipt);
  const source = () => options.sources().find((s) => s.curve === curve.value);
  const saved = options.initial?.contractObservations
    ? options.initial
    : undefined;
  const state = contractObservationReceipt(saved);
  let boundaryInputs: {
      contract: ContractKey;
      field: HTMLInputElement;
      time: ReturnType<typeof zonedField>;
    }[] = [],
    generation = 0,
    signature: string | undefined;
  const fill = (
    field: HTMLSelectElement,
    rows: { value: string; label: string }[],
    value = "",
  ) => {
    field.replaceChildren(
      new Option("Choose…", ""),
      ...distinctChoices(rows).map((r) => new Option(r.label, r.value)),
    );
    if (value && !rows.some((r) => r.value === value))
      field.append(new Option(value + " · retained, unavailable", value));
    field.value = value;
  };
  const labels: Record<string, string> = {
    exact: "Exact dated contract",
    prompt_offset: "Offset from prompt at each fixing",
    contract_expiry_roll_v1: "Roll at exchange expiry",
    explicit_contract_roll_v1: "Explicit earlier roll instants",
    require_live: "Require the selected contract to be live",
    carry_final_settlement: "Carry its official final settlement after expiry",
    visible_corrections_at_cutoff_v1:
      "Use corrections visible at the selected knowledge cutoff",
    daily_settlement: "Official daily exchange settlement",
    reject: "Reject; require an unambiguous valid fixing time",
  };
  const choices = (values: string[]) =>
    values.map((value) => ({ value, label: labels[value] ?? value }));
  function populate() {
    const s = source();
    fill(mode, choices(s?.selectionModes ?? []));
    fill(
      contract,
      (s?.contracts ?? []).map((c) => ({
        value: JSON.stringify(c.contract),
        label: c.label + " · expires " + c.expiry,
      })),
    );
    for (const option of contract.options) {
      const term = s?.contracts.find(
        (c) => JSON.stringify(c.contract) === option.value,
      );
      if (term)
        setUserTime(
          option,
          term.expiry,
          options.zone(),
          term.label + " · expires ",
        );
    }
    fill(roll, choices(s?.rollRules ?? []));
    fill(expiry, choices(s?.expiryPolicies ?? []));
    fill(history, choices(s?.historyPolicies ?? []));
    fill(role, choices(s?.roles ?? []));
    fill(
      clock,
      (s?.clocks ?? []).map((c) => ({
        value: JSON.stringify(c.reference),
        label: c.label,
      })),
    );
    offset.value = "";
    time.value = "";
    boundaries.replaceChildren();
    const legend = document.createElement("legend");
    legend.textContent = "Explicit earlier roll instants";
    boundaries.append(legend);
    boundaryInputs = (s?.contracts ?? []).map((c) => {
      const label = document.createElement("label"),
        field = document.createElement("input");
      field.dataset.role = "contract-roll-boundary";
      label.append(
        userTime(c.expiry, options.zone(), c.label + " · exchange expiry "),
        field,
      );
      boundaries.append(label);
      field.oninput = edit;
      const time = zonedField(field, options.zone, options.api);
      return { contract: c.contract, field, time };
    });
    sync();
  }
  function render(rows: unknown, retained = false) {
    receipt.replaceChildren();
    const values = Array.isArray(rows) ? rows : [];
    const message = document.createElement("p");
    message.textContent =
      `${values.length} daily observations. ` +
      (retained
        ? "Retained dated sources; loading does not rerun contract selection. Choose a clock, time and policies explicitly to replace them."
        : "Resolved by the backend. Review the fixing instants, dated contracts and exchange expiries.");
    receipt.append(message);
    const table = document.createElement("table"),
      head = document.createElement("thead"),
      header = document.createElement("tr");
    for (const title of [
      "Observation",
      "Fixing instant",
      "Contract delivery",
      "Expiry",
    ]) {
      const cell = document.createElement("th");
      cell.textContent = title;
      header.append(cell);
    }
    head.append(header);
    table.append(head);
    const body = document.createElement("tbody");
    for (const value of values) {
      const row = value as {
          from?: string;
          to?: string;
          fixingAt?: string;
          observation?: { from: string; to: string; fixingAt: string };
          contract?: {
            deliveryFrom: string;
            deliveryTo: string;
            expiry: string;
          };
        },
        o = row.observation ?? row,
        tr = document.createElement("tr");
      for (const text of [
        `${o.from ?? ""} – ${o.to ?? ""}`,
        o.fixingAt ? userTime(o.fixingAt, options.zone()) : "",
        row.contract
          ? `${row.contract.deliveryFrom} – ${row.contract.deliveryTo}`
          : "Retained in booked schedule",
        row.contract
          ? userTime(row.contract.expiry, options.zone())
          : "Retained in booked schedule",
      ]) {
        const cell = document.createElement("td");
        cell.append(text);
        tr.append(cell);
      }
      body.append(tr);
    }
    table.append(body);
    const scroll = document.createElement("div");
    scroll.className = "regular-table-scroll";
    scroll.append(table);
    receipt.append(scroll);
    const details = document.createElement("details"),
      summary = document.createElement("summary"),
      raw = evidenceView(rows, options.zone);
    summary.textContent = "Exact source references";
    raw.className = "swap-evidence";
    details.append(summary, raw);
    receipt.append(details);
  }
  function edit() {
    generation++;
    signature = undefined;
    state.invalidate();
    receipt.replaceChildren();
    options.changed();
    sync();
  }
  boundaries.addEventListener("change", edit);
  const all = [
    curve,
    mode,
    contract,
    offset,
    roll,
    expiry,
    history,
    role,
    clock,
    time,
    ambiguous,
    invalid,
  ];
  all.forEach((control) => {
    control.onchange = edit;
  });
  time.oninput = edit;
  offset.oninput = edit;
  curve.onchange = () => {
    edit();
    populate();
    options.quoteChanged();
  };
  mode.onchange = () => {
    edit();
    sync();
  };
  roll.onchange = () => {
    edit();
    sync();
  };
  function sync() {
    if (signature) {
      let current: string | undefined;
      try {
        current = JSON.stringify(request());
      } catch {
        /* Terms that no longer form a request differ from the previewed ones. */
      }
      if (current !== signature) {
        generation++;
        signature = undefined;
        state.invalidate();
        receipt.textContent =
          "Source terms or context changed. Preview the observations again.";
      }
    }
    const locked = !options.enabled() || options.busy();
    for (const control of all) control.disabled = locked;
    button.disabled = locked;
    contract.parentElement!.hidden = mode.value !== "exact";
    offset.parentElement!.hidden = mode.value !== "prompt_offset";
    roll.parentElement!.hidden = mode.value !== "prompt_offset";
    boundaries.hidden =
      mode.value !== "prompt_offset" ||
      roll.value !== "explicit_contract_roll_v1";
    boundaries.disabled = locked;
    boundaryInputs.forEach((b) => (b.field.disabled = locked));
  }
  function request() {
    const s = source();
    if (
      !s ||
      !mode.value ||
      !expiry.value ||
      !history.value ||
      !role.value ||
      !clock.value ||
      !time.value ||
      ambiguous.value !== "reject" ||
      invalid.value !== "reject"
    )
      throw Error(
        "Select the source, contract rule, expiry and correction policies, fixing clock and time, and clock-error policies.",
      );
    let selection: ContractSelection;
    if (mode.value === "exact") {
      if (!contract.value) throw Error("Choose the exact dated contract.");
      selection = {
        mode: "exact",
        contract: JSON.parse(contract.value),
        promptOffset: null,
        roll: null,
        boundaries: null,
      };
    } else {
      if (
        mode.value !== "prompt_offset" ||
        !/^\d+$/.test(offset.value) ||
        !Number.isSafeInteger(Number(offset.value)) ||
        !roll.value
      )
        throw Error(
          "Enter an explicit nonnegative prompt offset and roll rule.",
        );
      if (
        roll.value === "explicit_contract_roll_v1" &&
        boundaryInputs.some((b) => !b.field.value.trim())
      )
        throw Error(
          "Enter every explicit roll boundary in the profile timezone.",
        );
      selection = {
        mode: "prompt_offset",
        contract: null,
        promptOffset: Number(offset.value),
        roll: roll.value,
        boundaries:
          roll.value === "explicit_contract_roll_v1"
            ? boundaryInputs.map((b) => ({
                contract: b.contract,
                rollAt: b.time.resolved(),
              }))
            : null,
      };
    }
    return {
      calendarPolicy: options.calendarPolicy(),
      context: options.context(),
      definitionRevisionId: s.definitionRevisionId,
      commodity: s.commodity,
      curve: s.curve,
      currency: s.currencyCode,
      deliveryFrom: options.from,
      deliveryTo: options.to,
      paymentSchedule: options.payment(),
      spread: options.spread(),
      source: {
        implementation: "contract_observation_source_v1",
        historyPolicy: history.value,
        role: role.value,
        expiryPolicy: expiry.value,
        selection,
        fixingClock: {
          clock: JSON.parse(clock.value),
          time: time.value.length === 5 ? time.value + ":00" : time.value,
          ambiguousTime: ambiguous.value,
          invalidTime: invalid.value,
        },
      },
    };
  }
  button.onclick = () =>
    options.run(async () => {
      options.changed();
      const version = ++generation,
        context = JSON.stringify(options.context()),
        zone = options.zone();
      if (
        mode.value === "prompt_offset" &&
        roll.value === "explicit_contract_roll_v1"
      )
        await Promise.all(boundaryInputs.map((b) => b.time.instant()));
      if (
        version !== generation ||
        context !== JSON.stringify(options.context()) ||
        zone !== options.zone()
      )
        throw Error(
          "The observation terms changed while resolving roll times. Preview the current selection.",
        );
      const input = request();
      state.invalidate();
      receipt.textContent = "Resolving observation contracts…";
      const response = await options.api<{
        floating: ScheduledFloatingTerms;
        observations: unknown;
        fixingClock: unknown;
        available: boolean;
      }>("swaps/contract-observation-preview", input);
      if (
        version !== generation ||
        !options.host.isConnected ||
        JSON.stringify(input) !== JSON.stringify(request())
      )
        return;
      if (!response.available || !response.floating.contractObservations)
        throw Error(
          "The source preview did not return admitted observation terms.",
        );
      state.accept(input, response.floating);
      signature = JSON.stringify(input);
      render(response.observations);
    });
  fill(
    curve,
    options.sources().map((s) => ({
      value: s.curve,
      label:
        referenceName(s.name, s.curve) +
        " · " +
        s.currencyCode +
        "/" +
        s.unit +
        " × " +
        s.quoteMultiplier,
    })),
    saved?.curve ?? "",
  );
  populate();
  fill(ambiguous, choices(["reject"]));
  fill(invalid, choices(["reject"]));
  if (saved) {
    const terms = saved.contractObservations!;
    mode.value = terms.selection.mode;
    contract.value = terms.selection.contract
      ? JSON.stringify(terms.selection.contract)
      : "";
    offset.value =
      terms.selection.promptOffset === null
        ? ""
        : String(terms.selection.promptOffset);
    roll.value = terms.selection.roll ?? "";
    expiry.value = terms.expiryPolicy;
    history.value = terms.historyPolicy;
    role.value = terms.role;
    for (const b of boundaryInputs) {
      const at = terms.selection.boundaries?.find(
        (v) => JSON.stringify(v.contract) === JSON.stringify(b.contract),
      )?.rollAt;
      if (at) b.time.set(at);
      else b.time.clear();
    }
    render(options.retainedObservations ?? terms.observations, true);
  }
  sync();
  return {
    sync,
    quote: source,
    dispose() {
      generation++;
      state.invalidate();
    },
    invalidate: edit,
    read(): ScheduledFloatingTerms {
      const retained = state.retained();
      if (retained) return { ...retained, spread: options.spread() };
      return state.read(request());
    },
    restore() {
      throw Error(
        "Contract observation terms cannot be copied to different periods. Preview each period explicitly.",
      );
    },
  };
}
