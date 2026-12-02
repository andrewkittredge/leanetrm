import { displayName } from "./market-view.js";
import type { FacilityProfile } from "./facility-profile.js";
import { operatingPlanValue } from "./structured-entry.js";
import { setupStructuredPowerHedges } from "./structured-power-hedges-view.js";
import {
  actorTransport,
  PendingCommand,
  type RequestCommand,
} from "./pending-command.js";
import { amountText, prepareAmountDisplay } from "./amount-display.js";
import {
  operatingBooking,
  unchangedOperatingReview,
  type OperatingParty,
} from "./structured-power-trades-model.js";
import {
  requireBoundInstrumentSides,
  renderInstrumentSides,
  type InstrumentSideGroup,
} from "./instrument-sides.js";

type Api = <T>(path: string, body?: unknown) => Promise<T>;
type Fraction = { numerator: string; denominator: string };
type Preview = {
  valuation: {
    value: Fraction;
    currency: { code: string };
    sides: {
      name: string;
      coefficient: string;
      grossValue: Fraction;
      contribution: Fraction;
    }[];
  } | null;
  limitations: string[];
};
type Receipt = {
  operationId: string;
  tradeId: string;
  revision: number;
  instrumentId: string;
  bindingId: string;
  changed: boolean;
};
type Booked = {
  tradeId: string;
  revision: number;
  instrumentId: string;
  bindingId: string;
  bookId: string;
  facilityId: string;
  facilityVersion: number;
  effectiveAt: string;
  tradeReference: string;
  resourceKind: string;
  facilityCode: string;
  facilityName: string;
  book: string;
  terms: ReturnType<typeof operatingBooking>;
  sides: {
    slot: number;
    name: string;
    coefficient: string;
    scheduleId: string;
  }[];
  sideGroups: InstrumentSideGroup[];
};
type Catalog = {
  facilityProfiles?: FacilityProfile[];
  snapshotId: string;
  contextId: string;
  books: { id: string; name: string }[];
  legalEntities: OperatingParty[];
  counterparties: OperatingParty[];
  convention: string;
  canBook: boolean;
};
type Options = {
  api: Api;
  act: (work: () => Promise<void>) => Promise<void>;
  busy: () => boolean;
  source: () => { snapshotId: string; contextKey: string };
  identity: () => string;
  plan: () => unknown;
  facility?: () => { id: string; version: number } | undefined;
  profileHost?: HTMLElement;
  profileChanged?: () => void;
  changed: () => void;
  zone: () => string;
  available?: () => boolean;
  canHedge?: () => boolean;
  admission?: () => { available: boolean; reason?: string };
  committed?: () => void;
  openTrade?: (tradeId: string, revision: number) => Promise<void>;
};
const prefix = "physical/power-trades/";
const fraction = (v: Fraction) =>
  v.denominator === "1" ? v.numerator : `${v.numerator}/${v.denominator}`;

// Entry, review and exact saved-command recovery only. The managed operation
// owns physical feasibility, Side schedules, booking admission and valuation.
export function setupStructuredPowerTrades(host: HTMLElement, o: Options) {
  const el = <K extends keyof HTMLElementTagNameMap>(tag: K, text?: string) => {
    const node = document.createElement(tag);
    if (text !== undefined) node.textContent = text;
    return node;
  };
  const field = (parent: HTMLElement, title: string, control: HTMLElement) => {
    const label = el("label", title);
    label.append(control);
    parent.append(label);
    return control;
  };
  const select = (parent: HTMLElement, title: string) =>
    field(parent, title, el("select")) as HTMLSelectElement;
  const input = (parent: HTMLElement, title: string) => {
    const value = el("input");
    value.type = "text";
    value.required = true;
    field(parent, title, value);
    return value;
  };
  const choices = (
    control: HTMLSelectElement,
    rows: { value: string; label: string }[],
    selected = "",
    allowBlank = true,
  ) => {
    control.replaceChildren(
      ...(allowBlank ? [new Option("Choose…", "")] : []),
      ...rows.map((row) => new Option(row.label, row.value)),
    );
    control.value = rows.some((row) => row.value === selected) ? selected : "";
  };
  const button = (text: string, work: () => Promise<void>) => {
    const value = el("button", text);
    value.type = "button";
    value.onclick = () => void o.act(work);
    return value;
  };
  const note = (parent: HTMLElement, text: string) => {
    const value = el("p", text);
    value.className = "field-help";
    parent.append(value);
    return value;
  };
  let hedgeWorkspace: ReturnType<typeof setupStructuredPowerHedges> | undefined;
  const canRead = () => o.available?.() ?? true;
  let lastOwner = o.identity(),
    lastReadable = canRead();
  let catalog: Catalog | undefined,
    selected: Booked | undefined,
    generation = 0,
    edited = false,
    review:
      | { request: ReturnType<typeof operatingBooking>; scope: string }
      | undefined;
  type Bank = {
    pending: PendingCommand;
    transport: ReturnType<typeof actorTransport<RequestCommand>>;
  };
  const banks = new Map<string, Bank>();
  function bank() {
    const identity = o.identity();
    let result = banks.get(identity);
    if (!result) {
      const transport = actorTransport<RequestCommand>(
          () => `openetrm.operating-trade.${identity}`,
          () => sessionStorage,
        ),
        pending = new PendingCommand(
          (code) =>
            !!code &&
            !["request_failed", "response_unknown"].includes(code) &&
            !code.endsWith("_outcome_unknown"),
        );
      const saved = transport.read();
      if (saved?.path === prefix + "book" && saved.operationId && saved.body)
        pending.command = saved;
      result = { pending, transport };
      banks.set(identity, result);
    }
    return result;
  }
  host.setAttribute("data-own-controls", "");
  host.replaceChildren(el("h3", "Saved operating-right trades"));
  note(
    host,
    "Review the supplied plan above, select its booking parties and save one complete operating right. Financial hedges remain separate trades.",
  );
  const entry = el("form"),
    fields = el("div");
  fields.className = "schedule-fields";
  entry.append(fields);
  host.append(entry);
  const book = select(fields, "Operating trade book"),
    entity = select(fields, "Operating trade legal entity"),
    party = select(fields, "Operating trade counterparty"),
    convention = select(fields, "Operating trade convention"),
    reason = input(fields, "Operating trade reason");
  for (const control of [book, entity, party, convention])
    control.required = true;
  const profile = select(
    o.profileHost ?? fields,
    "Thermal facility pricing profile",
  );
  const pricing = o.profileHost ? undefined : note(fields, "");
  if (o.profileHost) {
    entry.id = "operating-trade-" + crypto.randomUUID();
    profile.setAttribute("form", entry.id);
  }
  function applicableProfiles() {
    const facility = o.facility?.();
    return (catalog?.facilityProfiles ?? []).filter(
      (p) =>
        p.kind === "thermal" &&
        p.facilityId === facility?.id &&
        p.version === facility.version,
    );
  }
  function selectedProfile() {
    return canRead() && lastOwner === o.identity()
      ? applicableProfiles().find((p) => p.id === profile.value)
      : undefined;
  }
  function describeProfile() {
    const p = selectedProfile();
    if (pricing)
      pricing.textContent = p
        ? "Fuel " +
          p.inputLocation +
          " · " +
          p.inputCurve +
          " / Power " +
          p.outputLocation +
          " · " +
          p.outputCurve
        : "";
  }
  function refreshProfiles() {
    const rows = applicableProfiles(),
      prior = profile.value;
    choices(
      profile,
      rows.map((p) => ({
        value: p.id,
        label:
          displayName(p.name) +
          " · " +
          p.inputLocation +
          " / " +
          p.outputLocation,
      })),
      rows.length === 1 ? rows[0].id : prior,
      rows.length !== 1,
    );
    profile.parentElement!.hidden = !rows.length;
    profile.required = rows.length > 0;
    describeProfile();
    if (prior !== profile.value) {
      invalidate();
      o.profileChanged?.();
    }
  }
  profile.onchange = () => {
    edited = true;
    describeProfile();
    invalidate();
    o.profileChanged?.();
    o.changed();
  };
  const actions = el("div");
  actions.className = "schedule-actions";
  entry.append(actions);
  const previewButton = el("button", "Review operating trade");
  previewButton.type = "submit";
  actions.append(previewButton);
  const bookButton = button("Book operating right", async () => {
    if (!review) throw Error("Review the exact operating trade first.");
    const current = await request(review.request.operationId);
    if (!review) throw Error("Review the changed operating trade again.");
    if (
      !unchangedOperatingReview(review.request, current) ||
      review.scope !== o.source().contextKey
    ) {
      invalidate();
      throw Error(
        "The plan, parties or context changed. Review the operating trade again.",
      );
    }
    const holder = bank();
    holder.pending.begin(
      prefix + "book",
      review.request,
      () => review!.request.operationId,
    );
    holder.transport.write(holder.pending.command);
    await send(holder);
  });
  actions.append(bookButton);
  const unsupported = el("input");
  unsupported.disabled = true;
  unsupported.placeholder = "Coming soon";
  field(host, "Operating-right amendments · Coming soon", unsupported);
  const admission = note(host, "");
  const status = note(host, "Select an authorized book and exact parties.");
  status.setAttribute("role", "status");
  const reviewResult = el("div");
  host.append(reviewResult);
  const recovery = el("div");
  host.append(recovery);
  recovery.append(
    button("Check operating trade save", async () => {
      const holder = bank(),
        command = holder.pending.command;
      if (!command) return;
      const owner = o.identity();
      const outcome = await o.api<Receipt | null>(prefix + "status", {
        operationId: command.operationId,
      });
      if (outcome) {
        holder.pending.clear();
        holder.transport.write(undefined);
        if (owner !== o.identity()) return;
        review = undefined;
        edited = false;
        o.committed?.();
        status.textContent = `Saved operating-right trade · revision ${outcome.revision}.`;
        await readTrade(outcome.tradeId);
      } else
        status.textContent =
          "No committed receipt is visible. Retry the original operating-trade command.";
      sync();
    }),
    button("Retry operating trade save", async () => send(bank())),
  );
  const list = el("div"),
    listFields = el("div");
  listFields.className = "schedule-fields";
  host.append(list);
  list.append(el("h4", "Inspect saved operating trades"), listFields);
  const filter = select(listFields, "Saved operating trade book"),
    trade = select(listFields, "Saved operating trade");
  const listActions = el("div");
  listActions.className = "schedule-actions";
  list.append(listActions);
  let offset = 0,
    nextOffset: number | null = null;
  listActions.append(
    button("Show operating trades", async () => readDirectory(0)),
    button("Next operating trades", async () => {
      if (nextOffset !== null) await readDirectory(nextOffset);
    }),
  );
  const detail = el("div");
  detail.dataset.operatingSideComposition = "";
  list.append(detail);
  const reprice = button("Reprice saved operating trade", async () => {
    if (!selected) throw Error("Inspect a saved operating trade first.");
    invalidate();
    const source = o.source(),
      token = ++generation,
      result = await o.api<Preview>(prefix + "valuation", {
        snapshotId: source.snapshotId,
        tradeId: selected.tradeId,
      });
    if (token !== generation || source.contextKey !== o.source().contextKey)
      return;
    await showValue(result);
  });
  listActions.append(reprice);
  const open = button("Open operating trade in Blotter", async () => {
    if (selected && o.openTrade)
      await o.openTrade(selected.tradeId, selected.revision);
  });
  listActions.append(open);
  open.onclick = () => {
    if (selected && o.openTrade)
      void o.openTrade(selected.tradeId, selected.revision);
  };
  async function request(operationId: string) {
    if (!entry.reportValidity())
      throw Error("Complete the operating-trade booking fields.");
    const e =
        catalog?.legalEntities.find(
          (row) => JSON.stringify([row.id, row.revision]) === entity.value,
        ) ?? null,
      c =
        catalog?.counterparties.find(
          (row) => JSON.stringify([row.id, row.revision]) === party.value,
        ) ?? null;
    const p = selectedProfile(),
      token = generation,
      owner = o.identity(),
      scope = o.source().contextKey;
    const plan = await o.plan();
    if (
      token !== generation ||
      owner !== o.identity() ||
      scope !== o.source().contextKey
    )
      throw Error(
        "The operating trade changed while resolving its plan. Review it again.",
      );
    if (
      p &&
      ((plan as { facilityId: string }).facilityId !== p.facilityId ||
        (plan as { facilityVersion: number }).facilityVersion !== p.version)
    )
      throw Error(
        "Choose the pricing profile for the facility version in the operating plan.",
      );
    return {
      ...(p ? { facilityProfileId: p.id } : {}),
      ...operatingBooking(
        operationId,
        {
          bookId: book.value,
          legalEntity: e,
          counterparty: c,
          reason: reason.value,
          convention: convention.value,
        },
        plan,
      ),
    };
  }
  entry.onsubmit = (event) => {
    event.preventDefault();
    void o.act(async () => {
      if (!catalog?.canBook)
        throw Error(
          "Operating-right booking is unavailable under this account or context.",
        );
      if (o.admission && !o.admission().available)
        throw Error(
          o.admission().reason ??
            "This operating-right booking profile is unavailable.",
        );
      const source = o.source(),
        token = ++generation,
        body = await request(crypto.randomUUID()),
        result = await o.api<Preview>(prefix + "preview", body);
      if (token !== generation || source.contextKey !== o.source().contextKey)
        return;
      await showValue(result);
      if (token !== generation || source.contextKey !== o.source().contextKey)
        return;
      review = { request: body, scope: source.contextKey };
      status.textContent =
        "The exact supplied plan and booking parties are reviewed. Book operating right records this complete right once.";
      sync();
    });
  };
  function invalidate() {
    generation++;
    review = undefined;
    reviewResult.replaceChildren();
    sync();
  }
  entry.oninput = () => {
    edited = true;
    invalidate();
    o.changed();
  };
  entry.onchange = () => {
    edited = true;
    invalidate();
    o.changed();
  };
  async function send(holder: Bank) {
    const command = holder.pending.command;
    if (!command) return;
    const owner = o.identity(),
      scope = o.source().contextKey,
      previous = holder.pending.sending();
    holder.transport.write(holder.pending.command);
    sync();
    try {
      const result = await o.api<Receipt>(command.path, command.body);
      holder.pending.clear();
      holder.transport.write(undefined);
      if (owner !== o.identity() || scope !== o.source().contextKey) return;
      review = undefined;
      edited = false;
      o.committed?.();
      status.textContent = result.changed
        ? `Operating-right trade saved · revision ${result.revision}.`
        : "The operating-right trade was already saved.";
      await readTrade(result.tradeId);
    } catch (error) {
      holder.pending.failed((error as { code?: string }).code, previous);
      holder.transport.write(holder.pending.command);
      throw error;
    } finally {
      sync();
      o.changed();
    }
  }
  async function showValue(result: Preview) {
    if (!result.valuation)
      throw Error(
        "A complete backend operating-right valuation is required for review.",
      );
    const value = result.valuation,
      scope = o.source().contextKey,
      token = generation;
    await prepareAmountDisplay(
      {
        presentValue: fraction(value.value),
        rows: value.sides.map((side) => ({
          presentValue: fraction(side.grossValue),
          contribution: fraction(side.contribution),
        })),
      },
      (body) => o.api<string[]>("amounts/display", body),
    );
    if (token !== generation || scope !== o.source().contextKey) return;
    reviewResult.replaceChildren(
      operatingPlanValue(
        amountText(fraction(value.value), "money"),
        value.currency.code,
      ),
    );
    const table = el("table"),
      head = el("tr");
    for (const label of ["Side", "Sign", "Gross value", "Signed contribution"])
      head.append(el("th", label));
    table.append(head);
    for (const side of value.sides) {
      const row = el("tr");
      for (const text of [
        side.name.replace(/_/g, " "),
        side.coefficient,
        amountText(fraction(side.grossValue), "money"),
        amountText(fraction(side.contribution), "money"),
      ])
        row.append(el("td", text));
      table.append(row);
    }
    const wrap = el("div");
    wrap.className = "table-wrap";
    wrap.append(table);
    reviewResult.append(wrap);
    for (const text of result.limitations) note(reviewResult, text);
  }
  async function readDirectory(at: number) {
    if (!filter.value) throw Error("Choose the saved-trade book scope.");
    const source = o.source(),
      token = ++generation,
      result = await o.api<{
        trades: Booked[];
        total: number;
        nextOffset: number | null;
      }>(prefix + "directory", {
        snapshotId: source.snapshotId,
        bookIds: filter.value === "all" ? [] : [filter.value],
        offset: at,
        limit: 50,
      });
    if (token !== generation || source.contextKey !== o.source().contextKey)
      return;
    offset = at;
    nextOffset = result.nextOffset;
    choices(
      trade,
      result.trades.map((row) => ({
        value: row.tradeId,
        label: `${row.tradeReference} · ${row.facilityName} · ${row.resourceKind} · revision ${row.revision}`,
      })),
      trade.value,
    );
    status.textContent = `${result.total} saved operating trades · page starting at ${offset + 1}.`;
  }
  async function readTrade(id: string) {
    invalidate();
    const source = o.source(),
      token = ++generation,
      result = await o.api<Booked>(prefix + "get", {
        snapshotId: source.snapshotId,
        tradeId: id,
      });
    if (token !== generation || source.contextKey !== o.source().contextKey)
      return;
    if (result.tradeId !== id)
      throw Error(
        "The operating contract reply does not match its selected trade.",
      );
    const groups = requireBoundInstrumentSides(
      result.sideGroups,
      result.bindingId,
    );
    selected = result;
    hedgeWorkspace?.reset();
    detail.replaceChildren(
      el("h4", `${result.tradeReference} · ${result.facilityName}`),
    );
    note(
      detail,
      `${result.resourceKind} · ${result.book} · trade revision ${result.revision} · facility version ${result.facilityVersion}`,
    );
    renderInstrumentSides(detail, groups, { zone: o.zone(), retained: true });
    sync();
  }
  trade.onchange = () =>
    void o.act(async () => {
      if (trade.value) await readTrade(trade.value);
    });
  async function load() {
    sync();
    if (!canRead()) return;
    const source = o.source(),
      owner = o.identity(),
      token = ++generation,
      result = await o.api<Catalog>(prefix + "catalog", {
        snapshotId: source.snapshotId,
      });
    if (
      token !== generation ||
      owner !== o.identity() ||
      !canRead() ||
      source.contextKey !== o.source().contextKey
    )
      return;
    catalog = result;
    refreshProfiles();
    choices(
      book,
      result.books.map((row) => ({
        value: row.id,
        label: displayName(row.name ?? "Name unavailable"),
      })),
      book.value,
    );
    choices(
      entity,
      result.legalEntities.map((row) => ({
        value: JSON.stringify([row.id, row.revision]),
        label: `${displayName(row.name ?? "Name unavailable")} · revision ${row.revision}`,
      })),
      entity.value,
    );
    choices(
      party,
      result.counterparties.map((row) => ({
        value: JSON.stringify([row.id, row.revision]),
        label: `${displayName(row.name ?? "Name unavailable")} · revision ${row.revision}`,
      })),
      party.value,
    );
    choices(
      convention,
      [
        {
          value: result.convention,
          label: "One complete supplied operating right",
        },
      ],
      convention.value,
    );
    choices(
      filter,
      [
        { value: "all", label: "All authorized books" },
        ...result.books.map((row) => ({
          value: row.id,
          label: displayName(row.name ?? "Name unavailable"),
        })),
      ],
      filter.value,
    );
    sync();
  }
  function sync() {
    const owner = o.identity(),
      readable = canRead();
    if (lastOwner !== owner || lastReadable !== readable) {
      lastOwner = owner;
      lastReadable = readable;
      reset();
      o.profileChanged?.();
      return;
    }
    host.hidden = !readable;
    if (o.profileHost)
      o.profileHost.hidden = host.hidden || !applicableProfiles().length;
    hedgeHost.hidden = !!o.canHedge && !o.canHedge();
    hedgeWorkspace?.sync();
    host.inert = o.busy();
    const pending = !!bank().pending.command,
      profile = o.admission?.();
    admission.textContent =
      profile && !profile.available
        ? (profile.reason ?? "This booking profile · Coming soon.")
        : "";
    previewButton.disabled =
      !catalog?.canBook || (!!profile && !profile.available) || pending;
    bookButton.disabled =
      !catalog?.canBook ||
      (!!profile && !profile.available) ||
      !review ||
      pending;
    recovery.hidden = !pending;
    reprice.disabled = !selected;
    open.disabled = !selected || !o.openTrade;
  }
  function reset() {
    hedgeWorkspace?.reset();
    generation++;
    catalog = undefined;
    selected = undefined;
    review = undefined;
    edited = false;
    entry.reset();
    profile.replaceChildren();
    profile.required = false;
    profile.parentElement!.hidden = true;
    describeProfile();
    for (const control of [book, entity, party, convention, filter, trade])
      control.replaceChildren();
    reason.value = "";
    detail.replaceChildren();
    reviewResult.replaceChildren();
    status.textContent = "Load operating trades under the selected context.";
    offset = 0;
    nextOffset = null;
    sync();
  }
  const hedgeHost = el("div");
  host.append(hedgeHost);
  hedgeWorkspace = setupStructuredPowerHedges(hedgeHost, {
    zone: o.zone,
    api: o.api,
    act: o.act,
    busy: o.busy,
    source: o.source,
    selected: () => selected,
  });
  sync();
  return {
    load,
    sync,
    reset,
    refreshProfiles,
    selectedProfile,
    contextChanged: reset,
    invalidate,
    selected: () => selected,
    unsaved: () => edited || !!bank().pending.command,
    unconfirmed: () => !!bank().pending.command,
  };
}
