import {
  renderDataGrid,
  emptyGridLayout,
  type GridHandle,
  type GridLayout,
} from "./data-grid.js";
import {
  actorTransport,
  PendingCommand,
  restoreTradeRequest,
  type RequestCommand,
} from "./pending-command.js";
import { cloneRead } from "./read-references.js";
import { zonedInput, utcInstantKey } from "./user-time.js";
type Api = <T>(path: string, body?: unknown) => Promise<T>;
type Currency = {
  revision: { catalogId: string; revisionId: string };
  code: string;
};
type Agreement = {
  id: string;
  revision: number;
  name: string;
  evidence: string;
  from_at: string;
  until_at: string;
  active: boolean;
  source_id: string;
};
type Trade = {
  trade_id: string;
  revision: number;
  reference_number: string;
  book_name: string;
};
type Source = { id: string; code: string; name: string };
type Directory = {
  agreements: Agreement[];
  trades: Trade[];
  sources: Source[];
};
type Line = { tradeId: string; determinationId: string; amount: string };
type Version = { tradeId: string; revision: number; version: number };
type Payment = {
  id: string;
  agreementRevision: number;
  reference: string;
  observedAt: string;
  amount: string;
  currency: Currency;
  events: {
    revision: number;
    kind: string;
    effectiveAt: string;
    evidence: string;
    allocations: Line[];
  }[];
};
type State = {
  agreement: Agreement;
  versions: Version[];
  obligations: (Line & {
    outstanding: string;
    dueAt: string;
    currency: Currency;
    membershipOrdinal: number;
    deliveryFrom: string;
    deliveryTo: string;
  })[];
  payments: Payment[];
};
type TableName = "agreements" | "obligations" | "settlements" | "history";
type TableView = {
  layout: GridLayout;
  filters?: ReturnType<GridHandle["state"]>;
};
type Application = Omit<Line, "amount"> & {
  priorApplication: string;
  application: string;
  change: string;
  outstandingBefore: string;
  outstandingAfter: string;
};
type Review = {
  applications?: Application[];
  previewHash: string;
  kind: string;
  tradeCount?: number;
  grossPaid?: string | null;
  grossReceived?: string | null;
  netCash?: string;
  acknowledged?: boolean;
  remaining?: { determinationId: string; amount: string }[];
};
const transports = new Map<
  string,
  ReturnType<typeof actorTransport<RequestCommand>>
>();
const policy = "explicit_cross_trade_swap_net_v1";
const node = <K extends keyof HTMLElementTagNameMap>(
  tag: K,
  text?: string,
  css?: string,
) => {
  const n = document.createElement(tag);
  if (text !== undefined) n.textContent = text;
  if (css) n.className = css;
  return n;
};
/** Money and eligibility are supplied by the managed preview. This view retains exact strings. */
export function mountCrossTradeNetting(
  root: HTMLElement,
  o: {
    api: Api;
    identity: () => string;
    context: () => Record<string, unknown>;
    historical: () => boolean;
    zone: () => string;
    permission: (name: string) => boolean;
    changed: () => void;
    committed?: () => void | Promise<void>;
    current: () => boolean;
  },
) {
  const actor = o.identity(),
    context = () => ({
      ...cloneRead(o.context()),
      convention: "independent_side_financial_swap_v2",
    }),
    viewKey = JSON.stringify(context());
  const live = () =>
    !disposed &&
    o.current() &&
    o.identity() === actor &&
    JSON.stringify(context()) === viewKey;
  let disposed = false,
    busy = false,
    epoch = 0,
    dirty = false,
    directory: Directory = { agreements: [], trades: [], sources: [] },
    state: State | undefined,
    selected: string | undefined;
  let reviewed:
    { preview: Record<string, unknown>; review: Review } | undefined;
  const pending = new PendingCommand(
    (code) =>
      !!code &&
      /^(netting_|settlement_|lifecycle_|futures_|trading_|historical_|access_denied$|request_denied$|definition_rejected$|revision_conflict$|invalid_request$)/.test(
        code,
      ),
  );
  let cached = transports.get(actor);
  if (!cached) {
    cached = actorTransport<RequestCommand>(
      () => "cross-trade-netting:" + actor,
      () => sessionStorage,
    );
    transports.set(actor, cached);
  }
  const transport = cached;
  pending.command = restoreTradeRequest(transport.read());
  const times: ReturnType<typeof zonedInput>[] = [];
  const tables = new Map<TableName, { grid: GridHandle; scope: string }>(),
    tableViews = new Map<string, TableView>();
  root.replaceChildren();
  root.classList.add("cross-netting");
  const heading = node("div", undefined, "netting-heading"),
    titles = node("div");
  titles.append(
    node("span", "PAYMENT OPERATIONS", "netting-eyebrow"),
    node("h2", "Cross-trade netting"),
    node(
      "p",
      "Settle eligible swap obligations together, with every allocation retained.",
    ),
  );
  const add = node("button", "New agreement", "secondary");
  add.dataset.netting = "new";
  heading.append(titles, add);
  const message = node("p", undefined, "netting-message");
  message.setAttribute("role", "status");
  const recovery = node("div", undefined, "operations-recovery"),
    retry = node("button", "Retry original request"),
    status = node("button", "Check outcome", "secondary");
  recovery.append(
    node(
      "p",
      "A request has an unconfirmed outcome. Its original details are retained.",
    ),
    status,
    retry,
  );
  const layout = node("div", undefined, "netting-layout"),
    nav = node("section", undefined, "netting-directory"),
    content = node("section", undefined, "netting-content");
  nav.setAttribute("aria-label", "Netting agreements");
  layout.append(nav, content);
  root.append(heading, recovery, message, layout);
  const allowed = (p: string) =>
    !o.historical() && o.permission(p) && o.permission("AmendTrade");
  function sync() {
    if (!live()) return;
    recovery.hidden = !pending.command;
    retry.disabled = busy || o.historical();
    status.disabled = busy;
    add.hidden = !allowed("ManageNettingAgreements");
    add.disabled = busy || !!pending.command;
    nav.inert = busy || !!pending.command;
    for (const button of content.querySelectorAll<HTMLButtonElement>("button"))
      button.disabled =
        busy ||
        !!pending.command ||
        (button.dataset.permission !== undefined &&
          !allowed(button.dataset.permission));
    for (const form of content.querySelectorAll("form"))
      form.inert = busy || !!pending.command || o.historical();
    for (const { grid } of tables.values()) grid.syncPagination();
    o.changed();
  }
  async function run<T>(work: () => Promise<T>) {
    if (busy || !live()) return;
    busy = true;
    sync();
    try {
      return await work();
    } catch (error) {
      if (live())
        message.textContent =
          error instanceof Error ? error.message : String(error);
    } finally {
      busy = false;
      sync();
    }
  }
  function invalidate() {
    dirty = true;
    epoch++;
    reviewed = undefined;
    content.querySelector("[data-netting-review]")?.remove();
    o.changed();
  }
  function input(
    parent: HTMLElement,
    label: string,
    value = "",
    type = "text",
  ) {
    const wrap = node("label", label),
      i = node("input");
    i.type = type;
    i.value = value;
    i.required = true;
    wrap.append(i);
    parent.append(wrap);
    return i;
  }
  function instant(parent: HTMLElement, label: string, value?: string) {
    const i = input(parent, `${label} · ${o.zone()}`, "", "datetime-local");
    i.step = "1";
    const t = zonedInput(i, o.zone, o.api);
    if (value) t.set(value);
    times.push(t);
    return t;
  }
  function reset() {
    epoch++;
    reviewed = undefined;
    dirty = false;
    times.length = 0;
    clearTable("obligations");
    clearTable("settlements");
    clearTable("history");
    content.replaceChildren();
    message.textContent = o.historical()
      ? "Historical view · retained agreements and settlement history are read only."
      : "";
  }
  function label(id: string) {
    const trade = directory.trades.find((t) => t.trade_id === id);
    return trade ? `${trade.reference_number} · ${trade.book_name}` : id;
  }
  function tableRegion(table: HTMLTableElement, label: string) {
    const region = node("div", undefined, "netting-table-scroll");
    region.tabIndex = 0;
    region.setAttribute("role", "region");
    region.setAttribute("aria-label", label);
    region.append(table);
    return region;
  }
  function clearTable(name: TableName) {
    const table = tables.get(name);
    if (!table) return;
    const view = tableViews.get(table.scope)!;
    view.filters = table.grid.state();
    if (table.grid.ready()) view.layout = table.grid.layout();
    table.grid.destroy();
    tables.delete(name);
  }
  function drawTable(
    name: TableName,
    parent: HTMLElement,
    title: string,
    headers: string[],
    rows: string[][],
    numeric: number[],
    keys: string[],
    rowKeys: string[],
    choose: (index: number) => boolean | Promise<boolean>,
    dates: number[] = [],
    detailId?: string,
  ) {
    clearTable(name);
    const scope = JSON.stringify([
      actor,
      viewKey,
      name,
      name === "agreements" ? null : state!.agreement.id,
      detailId,
    ]);
    let view = tableViews.get(scope);
    if (!view) {
      view = { layout: emptyGridLayout() };
      tableViews.set(scope, view);
    }
    const section = node("section", undefined, "netting-table-section"),
      heading = node("h4", title),
      host = node("div");
    host.dataset.nettingTable = name;
    host.setAttribute("aria-label", title);
    section.append(heading, host);
    parent.append(section);
    const select = (index: number) =>
      !live() || busy || pending.command ? false : choose(index);
    const displayRows = rows.map((row) =>
      row.map((value, column) =>
        dates.includes(column) ? displayTime(value) : value,
      ),
    );
    const values = rows.map((row) =>
      row.map((value, column) =>
        dates.includes(column) ? utcInstantKey(value) : value,
      ),
    );
    const grid = renderDataGrid(
      host,
      "netting-" + name,
      scope,
      headers,
      values,
      numeric,
      () => busy || !!pending.command || !live(),
      {
        keys,
        rowKeys,
        displayRows,
        searchText: displayRows.map((row) => row.join(" ")),
        pageSize: rows.length > 25 ? 25 : undefined,
        layout: view.layout,
        initial: view.filters,
        onLayout: (next) => (view!.layout = next),
        stretch: true,
        onRowOpen: select,
        onRowSelect: select,
      },
    );
    tables.set(name, { grid, scope });
    return grid;
  }
  function directoryView() {
    clearTable("agreements");
    nav.replaceChildren();
    const agreements = directory.agreements;
    const grid = drawTable(
      "agreements",
      nav,
      "Agreements",
      [
        "Agreement",
        "Status",
        "Revision",
        "Effective from",
        "Effective until",
        "Cash source",
      ],
      agreements.map((a) => [
        a.name,
        a.active ? "Active" : "Withdrawn",
        String(a.revision),
        a.from_at,
        a.until_at,
        directory.sources.find((s) => s.id === a.source_id)?.name ??
          a.source_id,
      ]),
      [2],
      ["name", "status", "revision", "from", "until", "source"],
      agreements.map((a) => a.id),
      async (index) => {
        if (dirty) {
          message.textContent =
            "Finish or cancel the current draft before selecting another agreement.";
          return false;
        }
        return (await run(() => open(agreements[index]))) === true;
      },
      [3, 4],
    );
    const index = agreements.findIndex((a) => a.id === selected);
    grid.selectRow(index < 0 ? null : index);
  }
  async function load() {
    const value = await o.api<Directory>("swaps/netting/read", {
      context: context(),
      agreementId: null,
      revision: null,
    });
    if (!live()) return;
    directory = value;
    directoryView();
    if (selected) {
      const a = directory.agreements.find((a) => a.id === selected);
      if (a) {
        await open(a);
        return;
      }
      state = undefined;
      selected = undefined;
    }
    reset();
    content.append(
      node(
        "div",
        "Select an agreement to view obligations, record a settlement, or trace its applications.",
        "netting-empty",
      ),
    );
  }
  async function open(a: Agreement) {
    const ticket = ++epoch;
    const value = await o.api<State>("swaps/netting/read", {
      context: context(),
      agreementId: a.id,
      revision: a.revision,
    });
    if (!live() || epoch !== ticket) return false;
    state = value;
    selected = a.id;
    tables
      .get("agreements")
      ?.grid.selectRow(
        directory.agreements.findIndex((item) => item.id === a.id),
      );
    showState();
    return true;
  }
  const displayTime = (value: string) =>
    new Intl.DateTimeFormat(undefined, {
      dateStyle: "medium",
      timeStyle: "short",
      timeZone: o.zone(),
    }).format(new Date(value));
  function facts(parent: HTMLElement, values: [string, string][]) {
    const list = node("dl", undefined, "netting-facts");
    for (const [label, value] of values)
      list.append(node("dt", label), node("dd", value));
    parent.append(list);
  }
  function detail(kind: "obligation" | "settlement", title: string) {
    clearTable("history");
    content.querySelector("[data-netting-detail]")?.remove();
    const panel = node("section", undefined, "netting-detail");
    panel.dataset.nettingDetail = kind;
    panel.setAttribute("aria-label", title);
    panel.append(node("h4", title));
    content.append(panel);
    return panel;
  }
  function showObligation(line: State["obligations"][number]) {
    tables.get("settlements")?.grid.selectRow(null);
    tables.get("settlements")?.grid.select(null);
    tables.get("obligations")?.grid.selectRow(state!.obligations.indexOf(line));
    const panel = detail("obligation", "Obligation details"),
      version = state!.versions.find((v) => v.tradeId === line.tradeId);
    facts(panel, [
      ["Trade", label(line.tradeId)],
      ["Determination", line.determinationId],
      [
        "Original contribution",
        `${line.amount} ${line.currency.code.toUpperCase()}`,
      ],
      [
        "Outstanding",
        `${line.outstanding} ${line.currency.code.toUpperCase()}`,
      ],
      ["Due", displayTime(line.dueAt)],
      ["Side", String(line.membershipOrdinal + 1)],
      ["Delivery from", line.deliveryFrom],
      ["Delivery to", line.deliveryTo],
      ["Trade revision", version ? String(version.revision) : "Unavailable"],
      ["Settlement version", version ? String(version.version) : "Unavailable"],
      ["Currency catalogue", line.currency.revision.catalogId],
      ["Currency revision", line.currency.revision.revisionId],
    ]);
    sync();
    return true;
  }
  function showPayment(p: Payment) {
    tables.get("obligations")?.grid.selectRow(null);
    tables.get("obligations")?.grid.select(null);
    tables.get("settlements")?.grid.selectRow(state!.payments.indexOf(p));
    const a = state!.agreement,
      last = p.events.at(-1)!,
      card = detail("settlement", "Settlement details"),
      top = node("div", undefined, "netting-section-heading"),
      name = node("div");
    name.append(
      node("strong", p.reference),
      node(
        "p",
        `${last.kind === "reverse" ? "Reversed" : "Recorded"} · application revision ${last.revision}`,
      ),
    );
    top.append(
      name,
      node(
        "strong",
        `${p.amount} ${p.currency.code.toUpperCase()}`,
        "netting-money",
      ),
    );
    card.append(top);
    facts(card, [
      ["Observed settlement", displayTime(p.observedAt)],
      ["Agreement revision", String(p.agreementRevision)],
      ["Payment ID", p.id],
      ["Currency catalogue", p.currency.revision.catalogId],
      ["Currency revision", p.currency.revision.revisionId],
    ]);
    const history = p.events.flatMap<{
      event: Payment["events"][number];
      line?: Line;
    }>((event) =>
      event.allocations.length
        ? event.allocations.map((line) => ({ event, line }))
        : [{ event, line: undefined }],
    );
    const eventName = (kind: string) =>
      kind === "amend"
        ? "Allocation repair"
        : kind === "reverse"
          ? "Reversal"
          : "Settlement";
    drawTable(
      "history",
      card,
      "Allocation history",
      [
        "Revision",
        "Action",
        "Effective time",
        "Trade",
        "Determination",
        "Applied amount",
        "Currency",
        "Evidence",
      ],
      history.map(({ event, line }) => [
        String(event.revision),
        eventName(event.kind),
        event.effectiveAt,
        line ? label(line.tradeId) : "",
        line?.determinationId ?? "",
        line?.amount ?? "",
        p.currency.code.toUpperCase(),
        event.evidence,
      ]),
      [0, 5],
      [
        "revision",
        "action",
        "effective",
        "trade",
        "determination",
        "amount",
        "currency",
        "evidence",
      ],
      history.map(({ event, line }) =>
        JSON.stringify([
          event.revision,
          line?.tradeId ?? null,
          line?.determinationId ?? null,
        ]),
      ),
      (index) => {
        const { event, line } = history[index];
        card.querySelector("[data-netting-allocation-detail]")?.remove();
        const exact = node("section");
        exact.dataset.nettingAllocationDetail = "";
        exact.append(node("h4", "Allocation details"));
        facts(exact, [
          ["Application revision", String(event.revision)],
          ["Action", eventName(event.kind)],
          ["Effective time", event.effectiveAt],
          ["Evidence", event.evidence],
          ...(line
            ? ([
                ["Trade", label(line.tradeId)],
                ["Determination", line.determinationId],
                [
                  "Applied amount",
                  `${line.amount} ${p.currency.code.toUpperCase()}`,
                ],
              ] as [string, string][])
            : ([
                [
                  "Applications",
                  "No gross applications retained in this event",
                ],
              ] as [string, string][])),
        ]);
        card.append(exact);
        tables.get("history")?.grid.selectRow(index);
        return true;
      },
      [2],
      p.id,
    );

    if (last.kind !== "reverse") {
      const actions = node("div", undefined, "netting-actions");
      for (const [kind, title] of [
        ["amend", "Repair allocations"],
        ["reverse", "Reverse settlement"],
      ] as const) {
        const button = node("button", title, "secondary");
        button.dataset.permission = "RecordNetSettlements";
        button.onclick = () =>
          void run(async () => {
            if (state?.agreement.revision !== p.agreementRevision) {
              const exact = await o.api<State>("swaps/netting/read", {
                context: context(),
                agreementId: a.id,
                revision: p.agreementRevision,
              });
              if (!live()) return;
              state = exact;
            }
            editPayment(p, kind);
          });
        actions.append(button);
      }
      card.append(actions);
    }
    sync();
    return true;
  }
  function showState() {
    if (!state) return;
    reset();
    const a = state.agreement;
    const header = node("div", undefined, "netting-section-heading"),
      text = node("div");
    text.append(
      node("h3", a.name),
      node(
        "p",
        `Revision ${a.revision} · ${a.active ? "Active" : "Withdrawn"}`,
      ),
    );
    header.append(text);
    const edit = node("button", "Edit agreement", "secondary");
    edit.dataset.permission = "ManageNettingAgreements";
    edit.onclick = () => editAgreement(a);
    header.append(edit);
    content.append(header, node("p", a.evidence, "netting-evidence"));
    const metrics = node("div", undefined, "netting-metrics");
    for (const [value, caption] of [
      [String(state.versions.length), "Enrolled trades"],
      [String(state.obligations.length), "Determined obligations"],
      [String(state.payments.length), "Observed settlements"],
    ]) {
      const tile = node("div");
      tile.append(node("strong", value), node("span", caption));
      metrics.append(tile);
    }
    content.append(metrics);
    const start = node("button", "Record net settlement");
    start.dataset.netting = "record";
    start.dataset.permission = "RecordNetSettlements";
    start.onclick = () => editPayment();
    content.append(start);
    const obligations = state.obligations,
      payments = state.payments;
    drawTable(
      "obligations",
      content,
      "Obligations",
      [
        "Trade",
        "Side",
        "Delivery from",
        "Delivery to",
        "Due",
        "Currency",
        "Outstanding",
      ],
      obligations.map((l) => [
        label(l.tradeId),
        String(l.membershipOrdinal + 1),
        l.deliveryFrom,
        l.deliveryTo,
        l.dueAt,
        l.currency.code.toUpperCase(),
        l.outstanding,
      ]),
      [1, 6],
      ["trade", "side", "from", "to", "due", "currency", "outstanding"],
      obligations.map((l) => l.determinationId),
      (index) => showObligation(obligations[index]),
      [4],
    );
    drawTable(
      "settlements",
      content,
      "Settlement history",
      [
        "Source reference",
        "Observed settlement",
        "Net amount",
        "Currency",
        "Status",
        "Application revision",
      ],
      payments.map((p) => [
        p.reference,
        p.observedAt,
        p.amount,
        p.currency.code.toUpperCase(),
        p.events.at(-1)!.kind === "reverse" ? "Reversed" : "Recorded",
        String(p.events.at(-1)!.revision),
      ]),
      [2, 5],
      ["reference", "observed", "amount", "currency", "status", "revision"],
      payments.map((p) => p.id),
      (index) => showPayment(payments[index]),
      [1],
    );
    sync();
  }
  function form(title: string, permission: string) {
    reset();
    dirty = true;
    content.append(node("h3", title));
    const f = node("form");
    f.dataset.netting = "form";
    const fields = node("div", undefined, "netting-fields");
    f.append(fields);
    const actions = node("div", undefined, "netting-actions"),
      review = node("button", "Review details"),
      cancel = node("button", "Cancel", "secondary");
    review.type = "submit";
    review.dataset.permission = permission;
    cancel.type = "button";
    cancel.onclick = () => {
      dirty = false;
      if (state) showState();
      else {
        reset();
        content.append(node("p", "Choose or create an agreement."));
      }
      sync();
    };
    actions.append(review, cancel);
    f.append(actions);
    content.append(f);
    f.addEventListener("input", invalidate);
    f.addEventListener("change", invalidate);
    return { f, fields, permission };
  }
  function editAgreement(a?: Agreement) {
    const { f, fields, permission } = form(
      a ? "Revise agreement" : "New netting agreement",
      "ManageNettingAgreements",
    );
    const id = a?.id ?? crypto.randomUUID(),
      sourceId = crypto.randomUUID();
    const name = input(fields, "Agreement name", a?.name),
      evidence = input(fields, "Eligibility evidence", a?.evidence);
    name.maxLength = 120;
    evidence.maxLength = 500;
    const from = instant(fields, "Effective from", a?.from_at),
      until = instant(fields, "Effective until", a?.until_at);
    const sourceWrap = node("label", "Cash source"),
      source = node("select");
    source.required = true;
    source.append(
      new Option("Choose a source…", ""),
      new Option("Register a source", "new"),
      ...directory.sources.map((s) => new Option(s.name, s.id)),
    );
    if (a) source.value = a.source_id;
    sourceWrap.append(source);
    fields.append(sourceWrap);
    const code = input(fields, "New source code"),
      sourceName = input(fields, "New source name");
    const updateSource = () => {
      const fresh = source.value === "new";
      code.parentElement!.hidden = !fresh;
      sourceName.parentElement!.hidden = !fresh;
      code.required = sourceName.required = fresh;
    };
    source.onchange = updateSource;
    updateSource();
    const statusWrap = node("label", "Agreement status"),
      active = node("select");
    active.append(
      new Option("Choose status…", ""),
      new Option("Active", "true"),
      new Option("Withdrawn", "false"),
    );
    active.required = true;
    if (a) active.value = String(a.active);
    statusWrap.append(active);
    fields.append(statusWrap);
    const members = node("fieldset", undefined, "netting-members");
    members.append(node("legend", "Explicit trade membership"));
    const checks = directory.trades.map((t) => {
      const label = node("label"),
        check = node("input");
      check.type = "checkbox";
      check.checked =
        !!a && !!state?.versions.some((v) => v.tradeId === t.trade_id);
      label.append(
        check,
        document.createTextNode(
          `${t.reference_number} · ${t.book_name} · revision ${t.revision}`,
        ),
      );
      members.append(label);
      return { check, t };
    });
    fields.append(members);
    f.onsubmit = (e) => {
      e.preventDefault();
      void run(async () => {
        const ticket = epoch,
          s = directory.sources.find((s) => s.id === source.value);
        const details = {
          agreementId: id,
          expectedRevision: a?.revision ?? 0,
          name: name.value,
          evidence: evidence.value,
          fromAt: await from.instant(),
          untilAt: await until.instant(),
          active: active.value === "true",
          policy,
          sourceId: s?.id ?? sourceId,
          sourceCode: s?.code ?? code.value,
          sourceName: s?.name ?? sourceName.value,
          members: checks
            .filter((x) => x.check.checked)
            .map((x) => ({ tradeId: x.t.trade_id, revision: x.t.revision })),
        };
        if (!live() || ticket !== epoch) return;
        await preview("agreement", details, permission, ticket);
      });
    };
    sync();
  }
  function editPayment(
    payment?: Payment,
    kind: "record" | "amend" | "reverse" = "record",
  ) {
    if (!state) return;
    const saved = state,
      { f, fields, permission } = form(
        kind === "record"
          ? "Record net settlement"
          : kind === "amend"
            ? "Repair payment allocations"
            : "Reverse settlement",
        "RecordNetSettlements",
      );
    fields.append(
      node(
        "p",
        kind === "amend"
          ? "A repair changes applications while preserving the observed cash."
          : kind === "reverse"
            ? "Reverses every current application and the recorded net cash as a settlement correction."
            : "Enter signed allocations and the observed net amount. Negative amounts are payments; positive amounts are receipts.",
        "netting-form-note",
      ),
    );
    const amount = input(fields, "Observed net amount", payment?.amount),
      reference = input(fields, "Source reference", payment?.reference);
    amount.inputMode = "decimal";
    amount.readOnly = !!payment;
    reference.readOnly = !!payment;
    const at = instant(
        fields,
        kind === "record"
          ? "Observed settlement time"
          : "Correction effective time",
      ),
      evidence = input(fields, "Settlement evidence");
    evidence.maxLength = 500;
    reference.maxLength = 200;
    const currencyWrap = node("label", "Settlement currency"),
      currency = node("select");
    currency.required = true;
    const currencies = [
      ...new Map(
        saved.obligations.map((l) => [JSON.stringify(l.currency), l.currency]),
      ).entries(),
    ];
    if (
      payment &&
      !currencies.some(([k]) => k === JSON.stringify(payment.currency))
    )
      currencies.push([JSON.stringify(payment.currency), payment.currency]);
    currency.append(
      new Option("Choose currency revision…", ""),
      ...currencies.map(
        ([k, c]) =>
          new Option(`${c.code.toUpperCase()} · ${c.revision.revisionId}`, k),
      ),
    );
    if (payment) {
      currency.value = JSON.stringify(payment.currency);
      currency.disabled = true;
    }
    currencyWrap.append(currency);
    fields.append(currencyWrap);
    const selections: {
      l: State["obligations"][number];
      check: HTMLInputElement;
      amount: HTMLInputElement;
    }[] = [];
    if (kind !== "reverse") {
      const lines = node("fieldset", undefined, "netting-members");
      lines.append(node("legend", "Gross obligation allocations"));
      for (const l of saved.obligations) {
        const row = node("label", undefined, "netting-allocation"),
          check = node("input"),
          value = node("input");
        check.type = "checkbox";
        check.setAttribute("aria-label", `Allocate ${label(l.tradeId)}`);
        value.inputMode = "decimal";
        value.setAttribute("aria-label", `Allocation for ${label(l.tradeId)}`);
        value.placeholder = "Signed amount";
        const prior = payment?.events
          .at(-1)
          ?.allocations.find((x) => x.determinationId === l.determinationId);
        if (prior) {
          check.checked = true;
          value.value = prior.amount;
        }
        value.required = check.checked;
        check.onchange = () => (value.required = check.checked);
        const description = node("span");
        description.append(
          node("strong", label(l.tradeId)),
          node(
            "small",
            `${l.outstanding} ${l.currency.code.toUpperCase()} outstanding · Side ${l.membershipOrdinal + 1} · ${l.deliveryFrom} to ${l.deliveryTo}`,
          ),
        );
        row.append(check, description, value);
        lines.append(row);
        selections.push({ l, check, amount: value });
      }
      fields.append(lines);
    }
    f.onsubmit = (e) => {
      e.preventDefault();
      void run(async () => {
        const ticket = epoch,
          allocations = selections
            .filter((x) => x.check.checked)
            .map((x) => ({
              tradeId: x.l.tradeId,
              determinationId: x.l.determinationId,
              amount: x.amount.value,
            }));
        const owners = new Set(
          [...allocations, ...(payment?.events.at(-1)?.allocations ?? [])].map(
            (x) => x.tradeId,
          ),
        );
        const details = {
          agreementId: saved.agreement.id,
          agreementRevision: saved.agreement.revision,
          paymentId: payment?.id ?? null,
          expectedPaymentRevision: payment?.events.at(-1)?.revision ?? 0,
          policy,
          currency: JSON.parse(currency.value),
          amount: amount.value,
          effectiveAt: await at.instant(),
          reference: reference.value,
          evidence: evidence.value,
          versions: saved.versions.filter((v) => owners.has(v.tradeId)),
          allocations,
        };
        if (!live() || ticket !== epoch) return;
        await preview(kind, details, permission, ticket);
      });
    };
    sync();
  }
  async function preview(
    kind: string,
    details: Record<string, unknown>,
    permission: string,
    ticket: number,
  ) {
    const request = { context: context(), kind, details },
      review = await o.api<Review>("swaps/netting/preview", request);
    if (!live() || ticket !== epoch) return;
    if (!/^[a-f0-9]{64}$/.test(review.previewHash) || review.kind !== kind)
      throw Error("The preview did not return an exact review identity.");
    if (
      kind === "agreement"
        ? typeof review.tradeCount !== "number" ||
          !Number.isSafeInteger(review.tradeCount) ||
          review.tradeCount < 2
        : typeof review.netCash !== "string" ||
          (!review.acknowledged && !Array.isArray(review.applications))
    )
      throw Error(
        "The preview did not return the complete financial review. Refresh and review again.",
      );
    reviewed = { preview: cloneRead(request), review };
    content.querySelector("[data-netting-review]")?.remove();
    const card = node("section", undefined, "netting-review");
    card.dataset.nettingReview = "";
    card.append(
      node("span", "REVIEW BEFORE RECORDING", "netting-eyebrow"),
      node(
        "h4",
        kind === "agreement"
          ? `${review.tradeCount} trades enrolled`
          : review.acknowledged
            ? "Existing fact acknowledged"
            : "Net cash movement",
      ),
    );
    if (kind !== "agreement") {
      card.append(
        node(
          "strong",
          `${review.netCash} ${(details.currency as Currency).code.toUpperCase()}`,
          "netting-total",
        ),
      );
      if (
        typeof review.grossPaid === "string" &&
        typeof review.grossReceived === "string"
      )
        card.append(
          node(
            "p",
            `Gross paid ${review.grossPaid} · Gross received ${review.grossReceived}`,
          ),
        );
      const table = node("table", undefined, "netting-table"),
        head = node("tr");
      for (const text of [
        "Trade / obligation",
        "Applied change",
        "Outstanding before",
        "Outstanding after",
      ])
        head.append(node("th", text));
      table.append(head);
      for (const l of review.applications ?? []) {
        const row = node("tr");
        for (const text of [
          label(l.tradeId),
          l.change,
          l.outstandingBefore,
          l.outstandingAfter,
        ])
          row.append(node("td", text));
        row.title = l.determinationId;
        table.append(row);
      }
      card.append(tableRegion(table, "Gross application changes"));
    }
    card.append(node("p", String(details.evidence)));
    const save = node(
      "button",
      kind === "reverse"
        ? "Record reversal"
        : kind === "amend"
          ? "Record allocation repair"
          : kind === "agreement"
            ? "Save agreement"
            : "Record settlement",
    );
    save.dataset.netting = "commit";
    save.dataset.permission = permission;
    save.onclick = () =>
      void run(async () => {
        if (!reviewed || !allowed(permission)) return;
        const command = pending.begin(
          "swaps/netting/record",
          {
            preview: reviewed.preview,
            previewHash: reviewed.review.previewHash,
          },
          undefined,
          "Cross-trade netting",
        );
        transport.write(command);
        await send(command);
      });
    card.append(save);
    content.append(card);
    sync();
  }
  // A disposed editor may finish after a remounted editor has started another request.
  function retain(command: RequestCommand) {
    if (transport.read()?.operationId === command.operationId)
      transport.write(pending.command);
  }
  async function accepted(
    command: RequestCommand,
    result: Record<string, unknown>,
  ) {
    if (
      result.operationId !== command.operationId ||
      typeof result.revision !== "number"
    )
      throw Error(
        "The response did not identify the retained operation. Check its outcome before proceeding.",
      );
    pending.clear();
    retain(command);
    dirty = false;
    reviewed = undefined;
    if (typeof result.agreementId === "string") selected = result.agreementId;
    if (o.identity() === actor) await o.committed?.();
    if (live()) {
      await load();
      message.textContent =
        "Recorded. The agreement and trade balances are up to date.";
    }
  }
  async function send(command: RequestCommand) {
    const uncertain = pending.sending();
    retain(command);
    try {
      const result = await o.api<Record<string, unknown>>(command.path, {
        ...command.body,
        operationId: command.operationId,
      });
      await accepted(command, result);
    } catch (error) {
      pending.failed((error as { code?: string }).code, uncertain);
      retain(command);
      throw error;
    }
  }
  retry.onclick = () =>
    void run(async () => {
      if (pending.command) await send(pending.command);
    });
  status.onclick = () =>
    void run(async () => {
      if (!pending.command) return;
      const result = await o.api<Record<string, unknown>>(
        "swaps/netting/status",
        { operationId: pending.command.operationId },
      );
      if (!live()) return;
      if (result.found === false) {
        message.textContent =
          "No committed outcome was found. The original request remains available for retry.";
        return;
      }
      await accepted(pending.command, result);
    });
  add.onclick = () => {
    if (dirty) {
      message.textContent = "Finish or cancel the current draft first.";
      return;
    }
    editAgreement();
  };
  void run(load);
  return {
    edited: () => dirty || !!pending.command,
    refresh: () => {
      for (const t of times) t.refresh();
      sync();
    },
    sync,
    dispose() {
      disposed = true;
      epoch++;
      for (const name of [...tables.keys()]) clearTable(name);
      tableViews.clear();
    },
    ready: () => !busy,
  };
}
