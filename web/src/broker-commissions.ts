import { renderRegularTable } from "./regular-table.js";
import { userTime } from "./user-time-display.js";
import {
  displayName,
  referenceName,
  friendly,
  distinctChoices,
} from "./market-view.js";
import {
  PendingCommand,
  actorTransport,
  type RequestCommand,
} from "./pending-command.js";
import { partyChoices } from "./trade-annotations.js";

// D494: broker commission schedule rows. Every term is chosen explicitly and judged by the backend; this view only lists
// and submits them.
type Api = <T>(path: string, body?: unknown) => Promise<T>;
type Broker = { id: string; revision: number; code: string; name: string };
type Product = {
  product: "futures" | "futures_option";
  code: string;
  name: string;
  quoteCurrency: string | null;
};
type Currency = { code: string; displayCode: string; name: string };
type Row = {
  id: string;
  revision: number;
  kind: string;
  broker: Broker;
  product: "futures" | "futures_option";
  productCode: string;
  validFrom: string;
  validTo: string | null;
  status: "active" | "withdrawn";
  basis: string;
  rate: string;
  currencyCode: string;
  decimalPlaces: number;
  rounding: string;
  dueRule: string;
  dueParameter: number | null;
  recordedAt: string | null;
};
type Directory = {
  canEdit: boolean;
  rows: Row[];
  brokers: Broker[];
  products: Product[];
  currencies: Currency[];
};
type Options = {
  api: Api;
  act: (work: () => Promise<void>) => Promise<void>;
  source: () => string;
  profile: () => string;
  busy: () => boolean;
  zone: () => string;
};

const kinds: [string, string][] = [
  ["execution_commission", "Execution commission · executing broker"],
  ["clearing_commission", "Clearing commission · clearing broker"],
];
const bases: [string, string][] = [
  ["per_lot_per_side_v1", "Per lot, each side"],
  ["flat_per_execution_v1", "Flat per execution"],
  ["per_round_turn_open_v1", "Per round turn, on opening lots"],
  ["per_notional_v1", "Per notional (futures only)"],
];
const dueRules: [string, string][] = [
  ["trade_date_utc_v1", "On the trade date"],
  ["next_month_day_utc_v1", "Day N of the next month"],
  ["trade_date_plus_days_utc_v1", "N calendar days after the trade date"],
];
const roundings: [string, string][] = [
  ["currency_minor_units_to_even_v1", "Once per execution, ties to even"],
];
const label = (list: [string, string][], value: string) =>
  list.find(([v]) => v === value)?.[1] ?? value;

function element<K extends keyof HTMLElementTagNameMap>(tag: K, text?: string) {
  const node = document.createElement(tag);
  if (text !== undefined) node.textContent = text;
  return node;
}
function choice(list: [string, string][], empty?: string) {
  const select = element("select");
  select.required = true;
  if (empty !== undefined) select.append(new Option(empty, ""));
  for (const [value, text] of list) select.append(new Option(text, value));
  return select;
}
function labelled(text: string, field: HTMLElement) {
  const wrapper = element("label", text);
  wrapper.append(field);
  return wrapper;
}
function action(text: string, click: () => void) {
  const b = element("button", text);
  b.type = "button";
  b.className = "secondary";
  b.onclick = click;
  return b;
}

/** The current revision of each row, in the order the backend lists them. */
export function currentRows(rows: readonly Row[]): Row[] {
  const heads = new Map<string, Row>();
  for (const row of rows)
    if ((heads.get(row.id)?.revision ?? 0) < row.revision)
      heads.set(row.id, row);
  return [...heads.values()];
}
/** How a row states its due date. */
export function dueText(row: Pick<Row, "dueRule" | "dueParameter">): string {
  return row.dueRule === "next_month_day_utc_v1"
    ? `Day ${row.dueParameter} of the next month`
    : row.dueRule === "trade_date_plus_days_utc_v1"
      ? `${row.dueParameter} days after the trade date`
      : label(dueRules, row.dueRule);
}

export function setupBrokerCommissions(o: Options) {
  const root = document.getElementById("broker-commissions")!,
    summary = element("div"),
    editor = element("div"),
    message = element("p");
  message.setAttribute("role", "status");
  root.append(summary, editor, message);
  let generation = 0,
    dirty = false;
  const requests = new Map<
    string,
    {
      pending: PendingCommand;
      store: ReturnType<typeof actorTransport<RequestCommand>>;
    }
  >();
  const recovery = element("div"),
    retry = action("Retry original commission save", () => {
      if (!o.busy()) void o.act(() => send());
    });
  root.append(recovery);
  function owned(actor = o.profile()) {
    let state = requests.get(actor);
    if (state) return state;
    const store = actorTransport<RequestCommand>(
      () => `openetrm.commissions.request.${actor}`,
      () => sessionStorage,
    );
    const pending = new PendingCommand(
      (code) =>
        !!code &&
        [
          "commission_terms",
          "commission_overlap",
          "commission_stale",
          "commission_request_conflict",
          "access_denied",
          "desk_denied",
          "request_format",
          "request_too_large",
          "request_token",
          "historical_read_only",
          "definition_rejected",
        ].includes(code),
    );
    const saved = store.read();
    if (
      saved?.path === "commissions/schedule/save" &&
      typeof saved.operationId === "string" &&
      saved.operationId &&
      saved.body &&
      typeof saved.body === "object" &&
      !Array.isArray(saved.body) &&
      saved.body.row &&
      typeof saved.body.row === "object" &&
      !Array.isArray(saved.body.row)
    )
      pending.command = { ...saved, uncertain: true };
    state = { pending, store };
    requests.set(actor, state);
    return state;
  }
  function recover() {
    recovery.replaceChildren();
    if (owned().pending.command)
      recovery.append(
        element(
          "p",
          "A commission save awaits its original outcome. Retry the original request before saving other terms.",
        ),
        retry,
      );
  }
  const reset = () => {
    generation++;
    dirty = false;
    summary.replaceChildren();
    editor.replaceChildren();
    message.textContent = "";
    recover();
  };
  async function send() {
    const actor = o.profile(),
      state = owned(actor),
      command = state.pending.command;
    if (!command) return;
    const started = generation,
      previous = state.pending.sending();
    state.store.write(command);
    recover();
    try {
      const result = await o.api<{ revision: number }>(command.path, {
        ...command.body,
        operationId: command.operationId,
      });
      state.pending.clear();
      state.store.write(undefined);
      if (actor !== o.profile() || started !== generation) return;
      await load();
      message.textContent = `Saved revision ${result.revision}.`;
    } catch (error) {
      state.pending.failed((error as { code?: string }).code, previous);
      state.store.write(state.pending.command);
      throw error;
    } finally {
      if (actor === o.profile()) recover();
    }
  }
  async function load() {
    const request = ++generation,
      snapshotId = o.source(),
      actor = o.profile();
    recover();
    let d: Directory;
    try {
      d = await o.api<Directory>("commissions/schedule", {
        context: {
          snapshotId,
          convention: "contract_lot_execution_pnl_v2",
          knowledgeMode: "current",
        },
      });
    } catch (error) {
      // People who maintain parties without reading trades keep the rest of the page.
      if ((error as { status?: number }).status !== 403) throw error;
      if (request === generation && actor === o.profile()) {
        summary.replaceChildren(
          element("p", "Reading broker commissions requires trade access."),
        );
        editor.replaceChildren();
      }
      return;
    }
    if (
      request !== generation ||
      o.source() !== snapshotId ||
      actor !== o.profile()
    )
      return;
    dirty = false;
    summary.replaceChildren();
    editor.replaceChildren();
    const brokerKey = (b: Broker) => JSON.stringify([b.id, b.revision]);
    const productKey = (product: string, code: string) =>
      JSON.stringify([product, code]);
    const brokers = [
      ...new Map(
        [...d.rows.map((r) => r.broker), ...d.brokers].map((b) => [
          brokerKey(b),
          b,
        ]),
      ).values(),
    ];
    const brokerLabels = new Map(
      distinctChoices(
        brokers.map((b) => ({
          value: brokerKey(b),
          label: `${referenceName(b.name, b.code)} · revision ${b.revision}`,
        })),
      ).map((b) => [b.value, b.label]),
    );
    const productLabels = new Map(
      distinctChoices(
        d.products.map((p) => ({
          value: productKey(p.product, p.code),
          label: `${p.product === "futures" ? "Futures" : "Futures option"} · ${referenceName(p.name, p.code)}`,
        })),
      ).map((p) => [p.value, p.label]),
    );
    const currencyLabels = new Map(
      distinctChoices(
        d.currencies.map((c) => ({
          value: c.code,
          label: `${displayName(c.displayCode)} · ${referenceName(c.name, c.code)}`,
        })),
      ).map((c) => [c.value, c.label]),
    );
    const productName = (r: Pick<Row, "product" | "productCode">) =>
      productLabels.get(productKey(r.product, r.productCode)) ??
      `${r.product === "futures" ? "Futures" : "Futures option"} · ${friendly(r.productCode)}`;
    const currencyName = (code: string) =>
      currencyLabels.get(code) ?? friendly(code);
    const table = element("div");
    summary.append(table);
    renderRegularTable(
      table,
      "broker-commission-rows",
      snapshotId,
      [
        "Broker",
        "Commission",
        "Product",
        "Trade dates",
        "Basis",
        "Rate",
        "Rounding",
        "Due",
        "Status",
        "Revision",
        "Recorded",
        "",
      ],
      currentRows(d.rows).map((r) => [
        brokerLabels.get(brokerKey(r.broker))!,
        label(kinds, r.kind),
        productName(r),
        `${r.validFrom} to ${r.validTo ?? "open end"}`,
        label(bases, r.basis),
        `${r.rate} ${currencyName(r.currencyCode)}`,
        `${r.decimalPlaces} decimal places, ${label(roundings, r.rounding).toLowerCase()}`,
        dueText(r),
        r.status === "active" ? "Active" : "Withdrawn",
        String(r.revision),
        r.recordedAt ? userTime(r.recordedAt, o.zone()) : "—",
        d.canEdit ? action("Revise", () => form(r)) : "",
      ]),
      [],
      o.busy,
    );
    if (d.canEdit) summary.append(action("New commission row", () => form()));

    function form(previous?: Row) {
      if (o.busy() || owned().pending.command) return;
      const f = element("form");
      f.className = "card";
      f.append(
        element(
          "h3",
          previous
            ? `Revise commission row · revision ${previous.revision}`
            : "New commission row",
        ),
      );
      const fields = element("div");
      fields.className = "schedule-fields";
      f.append(fields);
      const add = <T extends HTMLElement>(text: string, node: T) => {
        fields.append(labelled(text, node));
        return node;
      };
      const kind = add("Commission", choice(kinds, "Choose…"));
      const broker = add("Broker", choice([]));
      partyChoices(
        broker,
        d.brokers,
        previous?.broker.id,
        previous?.broker.revision,
        previous?.broker.name,
      );
      const product = add(
        "Product",
        choice(
          d.products.map((p) => [
            JSON.stringify([p.product, p.code]),
            productName({ product: p.product, productCode: p.code }),
          ]),
          "Choose…",
        ),
      );
      const from = add("Trade dates from", element("input"));
      from.type = "date";
      from.required = true;
      const open = element("input");
      open.type = "checkbox";
      fields.append(labelled("Open end", open));
      const to = add("Trade dates to (exclusive)", element("input"));
      to.type = "date";
      const status = add(
        "Status",
        choice([
          ["active", "Active"],
          ["withdrawn", "Withdrawn"],
        ]),
      );
      const basis = add("Basis", choice(bases, "Choose…"));
      const rate = add("Rate", element("input"));
      rate.inputMode = "decimal";
      rate.required = true;
      rate.maxLength = 45;
      const currency = add("Currency", choice([...currencyLabels], "Choose…"));
      const places = add("Decimal places", element("input"));
      places.type = "number";
      places.min = "0";
      places.max = "12";
      places.required = true;
      const rounding = add("Rounding", choice(roundings, "Choose…"));
      const due = add("Due", choice(dueRules, "Choose…"));
      const parameter = add("Day or days", element("input"));
      parameter.type = "number";
      const syncEnd = () => {
        to.disabled = open.checked;
        to.required = !open.checked;
        if (open.checked) to.value = "";
      };
      const syncDue = () => {
        const needed =
          due.value === "next_month_day_utc_v1" ||
          due.value === "trade_date_plus_days_utc_v1";
        parameter.disabled = !needed;
        parameter.required = needed;
        parameter.min = "1";
        parameter.max = due.value === "next_month_day_utc_v1" ? "28" : "366";
        if (!needed) parameter.value = "";
      };
      open.onchange = syncEnd;
      due.onchange = syncDue;
      if (previous) {
        const retain = (
          select: HTMLSelectElement,
          value: string,
          caption: string,
        ) => {
          if (![...select.options].some((o) => o.value === value)) {
            const option = new Option(caption + " · retained", value);
            option.disabled = true;
            select.append(option);
          }
        };
        retain(
          product,
          productKey(previous.product, previous.productCode),
          productName(previous),
        );
        retain(
          currency,
          previous.currencyCode,
          currencyName(previous.currencyCode),
        );
        kind.value = previous.kind;
        broker.value = JSON.stringify([
          previous.broker.id,
          previous.broker.revision,
        ]);
        product.value = JSON.stringify([
          previous.product,
          previous.productCode,
        ]);
        kind.disabled = broker.disabled = product.disabled = true;
        from.value = previous.validFrom;
        open.checked = previous.validTo === null;
        to.value = previous.validTo ?? "";
        status.value = previous.status;
        basis.value = previous.basis;
        rate.value = previous.rate;
        currency.value = previous.currencyCode;
        places.value = String(previous.decimalPlaces);
        rounding.value = previous.rounding;
        due.value = previous.dueRule;
        parameter.value =
          previous.dueParameter === null ? "" : String(previous.dueParameter);
        const history = element("div");
        f.append(element("h4", "Revisions"), history);
        renderRegularTable(
          history,
          "broker-commission-history",
          snapshotId,
          [
            "Revision",
            "Trade dates",
            "Basis",
            "Rate",
            "Due",
            "Status",
            "Recorded",
          ],
          d.rows
            .filter((r) => r.id === previous.id)
            .map((r) => [
              String(r.revision),
              `${r.validFrom} to ${r.validTo ?? "open end"}`,
              label(bases, r.basis),
              `${r.rate} ${currencyName(r.currencyCode)}`,
              dueText(r),
              r.status === "active" ? "Active" : "Withdrawn",
              r.recordedAt ? userTime(r.recordedAt, o.zone()) : "—",
            ]),
          [],
          o.busy,
        );
      }
      syncEnd();
      syncDue();
      const submit = element("button", "Save revision");
      submit.type = "submit";
      f.append(
        submit,
        action("Cancel", () => {
          dirty = false;
          editor.replaceChildren();
        }),
      );
      editor.replaceChildren(f);
      f.scrollIntoView({ block: "nearest" });
      f.oninput = () => {
        dirty = true;
      };
      f.onsubmit = (e) => {
        e.preventDefault();
        void o.act(async () => {
          const [brokerId, brokerRevision] = JSON.parse(broker.value) as [
              string,
              number,
            ],
            [productKind, productCode] = JSON.parse(product.value) as [
              string,
              string,
            ];
          const row = {
            rowId: previous?.id ?? null,
            expectedRevision: previous?.revision ?? 0,
            kind: kind.value,
            brokerId,
            brokerRevision,
            product: productKind,
            productCode,
            validFrom: from.value,
            validTo: open.checked ? null : to.value,
            status: status.value,
            basis: basis.value,
            rate: rate.value,
            currencyCode: currency.value,
            decimalPlaces: Number(places.value),
            rounding: rounding.value,
            dueRule: due.value,
            dueParameter: parameter.disabled ? null : Number(parameter.value),
          };
          if (actor !== o.profile() || request !== generation)
            throw Error(
              "The commission editor belongs to another context. Reload it before saving.",
            );
          owned(actor).pending.begin("commissions/schedule/save", { row });
          await send();
        });
      };
    }
  }
  return { load, reset, edited: () => dirty || !!owned().pending.command };
}
