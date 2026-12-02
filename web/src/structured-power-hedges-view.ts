import { zonedField } from "./user-time.js";
import { displayName } from "./market-view.js";
import { evidenceText } from "./evidence-display.js";
import { retainedKnowledge } from "./read-references.js";
import { amountText, prepareAmountDisplay } from "./amount-display.js";
import { scenarioShift, type ScenarioTarget } from "./risk-scenarios.js";

type Api = <T>(path: string, body?: unknown) => Promise<T>;
type Selected = { tradeId: string; bookId: string; tradeReference: string };
type Source = { snapshotId: string; contextKey: string };
type Options = {
  api: Api;
  zone: () => string;
  act: (work: () => Promise<void>) => Promise<void>;
  busy: () => boolean;
  source: () => Source;
  selected: () => Selected | undefined;
};
type Context = {
  snapshotId: string;
  convention: string;
  knowledgeMode: string;
  contextId: string;
};
type Catalog = {
  pricingPolicy: unknown;
  numericalPolicy: string;
  bumpConvention: string;
  context: { contextId: string };
  scenarioTargets: ScenarioTarget[];
};
type Changes = { upPnl: string; downPnl: string; delta: string; gamma: string };
type Report = {
  valuation: { snapshotId: string; context: { contextId: string } };
  operatingTradeId: string;
  hedgeTradeIds: string[];
  baseValues: {
    role: string;
    measure: string;
    currency: { code: string };
    value: string;
  }[];
  priceChanges: {
    factor: string;
    currency: { code: string };
    deltaUnit: unknown;
    gammaUnit: unknown;
    operating: Changes;
    hedges: Changes;
    net: Changes;
  }[];
};

// A presentation of shared native portfolio scenarios. No exposure, P&L or
// netting arithmetic is performed here; each figure is returned by the backend.
export function setupStructuredPowerHedges(host: HTMLElement, o: Options) {
  const el = <K extends keyof HTMLElementTagNameMap>(tag: K, text?: string) => {
    const n = document.createElement(tag);
    if (text !== undefined) n.textContent = text;
    return n;
  };
  const fields = el("div");
  fields.className = "schedule-fields";
  host.replaceChildren(
    el("h3", "Price hedges for a saved operating right"),
    el(
      "p",
      "Select a saved right, separate financial hedges and shared price shocks. This report holds the supplied operating plan fixed; it does not optimize dispatch or measure operating cost basis.",
    ),
    fields,
  );
  host.setAttribute("data-own-controls", "");
  const field = (title: string, control: HTMLElement) => {
    const label = el("label", title);
    label.append(control);
    fields.append(label);
    return control;
  };
  const select = (title: string, multiple = false) => {
    const n = field(title, el("select")) as HTMLSelectElement;
    n.multiple = multiple;
    return n;
  };
  const input = (title: string) =>
    field(title, el("input")) as HTMLInputElement;
  const choices = (
    n: HTMLSelectElement,
    rows: { value: string; label: string }[],
  ) => {
    n.replaceChildren(
      ...(n.multiple ? [] : [new Option("Choose…", "")]),
      ...rows.map((row) => new Option(row.label, row.value)),
    );
    if (!n.multiple) n.value = "";
    else for (const option of n.options) option.selected = false;
  };
  const selectedValues = (n: HTMLSelectElement) =>
    [...n.selectedOptions].map((option) => option.value);
  const actions = el("div");
  actions.className = "schedule-actions";
  host.append(actions);
  const button = (title: string, run: () => Promise<void>) => {
    const n = el("button", title);
    n.type = "button";
    n.onclick = () => void o.act(run);
    actions.append(n);
    return n;
  };
  const books = select("Hedge report books", true),
    hedges = select("Financial hedge trades", true),
    factor = select("Shared price factor"),
    bump = input("Absolute symmetric bump"),
    from = input("Factor bucket from"),
    to = input("Factor bucket exclusive end"),
    numerical = select("Hedge numerical policy"),
    pricing = select("Hedge pricing policy"),
    aggregation = select("Hedge aggregation policy"),
    convention = select("Hedge report convention");
  const fromTime = zonedField(from, o.zone, o.api),
    toTime = zonedField(to, o.zone, o.api);
  const status = el(
    "p",
    "Inspect a saved operating trade, then load the authorized hedge books.",
  );
  status.setAttribute("role", "status");
  host.append(status);
  const output = el("div");
  host.append(output);
  let context: Context | undefined,
    catalog: Catalog | undefined,
    generation = 0,
    scopeKey = "",
    nextOffset: number | null = null;
  const trades = new Map<
    string,
    {
      tradeId: string;
      tradeReference: string;
      bookId: string;
      product: string;
      available: boolean;
    }
  >();
  const key = () =>
    JSON.stringify([o.source().contextKey, o.selected()?.tradeId]);
  function ensure() {
    const main = o.selected();
    if (!main) throw Error("Inspect the saved operating-right trade first.");
    return main;
  }
  function clearResult() {
    generation++;
    output.replaceChildren();
  }
  function clearFactors() {
    catalog = undefined;
    for (const n of [factor, numerical, pricing, aggregation, convention])
      n.replaceChildren();
    clearResult();
  }
  const loadBooks = button("Load hedge books", async () => {
    ensure();
    reset();
    const source = o.source(),
      token = ++generation,
      selectedKey = key(),
      read = await o.api<{
        snapshotId: string;
        contextId: string;
        books: { id: string; name: string }[];
      }>("physical/power-trades/catalog", { snapshotId: source.snapshotId });
    if (token !== generation || selectedKey !== key()) return;
    if (read.snapshotId !== source.snapshotId || !read.contextId)
      throw Error("The hedge directory does not match the selected snapshot.");
    context = {
      snapshotId: source.snapshotId,
      convention: "trading_workspace_v1",
      ...retainedKnowledge(read),
    };
    scopeKey = selectedKey;
    choices(
      books,
      read.books.map((b) => ({ value: b.id, label: displayName(b.name) })),
    );
    status.textContent =
      "Choose every book to include, including the operating right’s book. No book is selected automatically.";
    sync();
  });
  const loadHedges = button("Load financial hedge choices", async () =>
    readTrades(0),
  );
  const more = button("More financial hedge choices", async () => {
    if (nextOffset !== null) await readTrades(nextOffset);
  });
  const loadFactors = button("Load shared factor choices", async () => {
    const main = ensure(),
      ids = selectedValues(hedges);
    if (!context || scopeKey !== key() || !ids.length)
      throw Error(
        "Choose at least one financial hedge under the current context.",
      );
    const token = ++generation,
      read = await o.api<Catalog>("portfolio/risk/catalog", {
        context,
        bookIds: selectedValues(books),
        portfolioIds: [],
        tradeIds: [main.tradeId, ...ids],
      });
    if (token !== generation || scopeKey !== key()) return;
    if (read.context.contextId !== context.contextId)
      throw Error(
        "The factor catalog belongs to a different certified context.",
      );
    catalog = read;
    choices(
      factor,
      read.scenarioTargets.map((t) => ({
        value: t.id,
        label: `${t.label} · ${t.unit}`,
      })),
    );
    choices(numerical, [
      {
        value: read.numericalPolicy,
        label: "Exact rational shared portfolio repricing",
      },
    ]);
    choices(pricing, [
      {
        value: "selected_catalog_policy",
        label: "Use this catalog’s explicit portfolio valuation policy",
      },
    ]);
    choices(aggregation, [
      {
        value: "shared_price_changes_v1",
        label:
          "Signed price changes under shared scenarios; currencies separate",
      },
    ]);
    choices(convention, [
      {
        value: "operating_right_price_hedge_v1",
        label: "Supplied operating right and selected financial hedges",
      },
    ]);
    status.textContent =
      "Choose a price factor, an absolute bump and each reporting policy.";
    showBucket();
    sync();
  });
  const calculate = button("Calculate price hedge report", async () => {
    const main = ensure(),
      target = catalog?.scenarioTargets.find((t) => t.id === factor.value),
      ids = selectedValues(hedges);
    if (
      !context ||
      !catalog ||
      scopeKey !== key() ||
      !target ||
      !ids.length ||
      !bump.value ||
      !numerical.value ||
      !pricing.value ||
      !aggregation.value ||
      !convention.value
    )
      throw Error(
        "Complete the selected hedge scope, factor bump and reporting policies.",
      );
    const token = ++generation,
      scope = key(),
      zone = o.zone(),
      bucket =
        target.kind === "delivery_bucket"
          ? { from: await fromTime.instant(), to: await toTime.instant() }
          : undefined;
    if (token !== generation || scope !== key() || zone !== o.zone())
      throw Error(
        "The hedge report changed while resolving its delivery period. Review the current fields.",
      );
    const read = await o.api<Report>("physical/power-trades/hedges", {
      context,
      bookIds: selectedValues(books),
      operatingTradeId: main.tradeId,
      hedgeTradeIds: ids,
      bumps: [
        scenarioShift(target, bump.value, catalog.bumpConvention, bucket),
      ],
      convention: convention.value,
      numericalPolicy: numerical.value,
      pricingPolicy: catalog.pricingPolicy,
      aggregationPolicy: aggregation.value,
    });
    if (token !== generation || scopeKey !== key()) return;
    if (
      read.valuation?.context.contextId !== context.contextId ||
      read.valuation.snapshotId !== context.snapshotId
    )
      throw Error(
        "The hedge result belongs to another certified context or financial close.",
      );
    if (
      read.operatingTradeId !== main.tradeId ||
      JSON.stringify(read.hedgeTradeIds) !== JSON.stringify(ids)
    )
      throw Error("The hedge result does not match the selected trades.");
    await prepareAmountDisplay(
      {
        base: read.baseValues.map((row) => ({ presentValue: row.value })),
        rows: read.priceChanges,
      },
      (body) => o.api<string[]>("amounts/display", body),
    );
    if (token !== generation || scopeKey !== key()) return;
    output.replaceChildren(
      el("h4", `${main.tradeReference} · shared price hedge report`),
    );
    table(
      ["Role", "Value measure", "Currency", "Native base value"],
      read.baseValues.map((row) => [
        row.role,
        row.measure.replace(/_/g, " "),
        row.currency.code,
        amountText(row.value, "money"),
      ]),
    );
    for (const row of read.priceChanges) {
      output.append(
        el(
          "h4",
          `${catalog!.scenarioTargets.find((t) => t.id === row.factor)?.label ?? row.factor} · ${row.currency.code}`,
        ),
      );
      table(
        ["Position group", "Up P&L", "Down P&L", "Delta", "Gamma"],
        (["operating", "hedges", "net"] as const).map((role) => [
          role,
          amountText(row[role].upPnl, "money"),
          amountText(row[role].downPnl, "money"),
          amountText(row[role].delta, "factor"),
          amountText(row[role].gamma, "factor"),
        ]),
      );
      const details = el("details");
      details.append(el("summary", "Exact derivative units"));
      const pre = el(
        "pre",
        evidenceText({ delta: row.deltaUnit, gamma: row.gammaUnit }),
      );
      details.append(pre);
      output.append(details);
    }
    status.textContent =
      "Backend values under the same immutable base/up/down scenarios. A fixed-price plan may have zero price-factor exposure.";
  });
  async function readTrades(offset: number) {
    const main = ensure(),
      ids = selectedValues(books);
    if (
      !context ||
      scopeKey !== key() ||
      !ids.length ||
      !ids.includes(main.bookId)
    )
      throw Error(
        "Choose an explicit book scope including the operating right’s book.",
      );
    const token = ++generation,
      read = await o.api<{
        snapshotId: string;
        contextId: string;
        trades: {
          tradeId: string;
          tradeReference: string;
          bookId: string;
          product: string;
          available: boolean;
        }[];
        nextOffset: number | null;
      }>("portfolio/risk/scope", {
        context,
        bookIds: ids,
        portfolioIds: [],
        tradeIds: null,
        offset,
        limit: 100,
      });
    if (token !== generation || scopeKey !== key()) return;
    if (
      read.contextId !== context.contextId ||
      read.snapshotId !== context.snapshotId
    )
      throw Error("The hedge trade page belongs to a different context.");
    if (offset === 0) trades.clear();
    for (const trade of read.trades)
      if (
        trade.available &&
        [
          "future",
          "financial_swap",
          "heat_rate",
          "futures_option",
          "heat_rate_call",
        ].includes(trade.product)
      )
        trades.set(trade.tradeId, trade);
    const previous = new Set(selectedValues(hedges));
    choices(
      hedges,
      [...trades.values()].map((t) => ({
        value: t.tradeId,
        label: `${t.tradeReference} · ${t.product.replace(/_/g, " ")}`,
      })),
    );
    for (const option of hedges.options)
      option.selected = previous.has(option.value);
    nextOffset = read.nextOffset;
    clearFactors();
    status.textContent =
      "Select one or more separate financial hedge trades. REC and physical trades are not offered as price hedges.";
    sync();
  }
  function table(headers: string[], rows: string[][]) {
    const wrap = el("div");
    wrap.className = "table-wrap";
    const table = el("table"),
      head = el("tr");
    for (const title of headers) head.append(el("th", title));
    table.append(head);
    for (const values of rows) {
      const row = el("tr");
      for (const value of values) row.append(el("td", value));
      table.append(row);
    }
    wrap.append(table);
    output.append(wrap);
  }
  function showBucket() {
    const active =
      catalog?.scenarioTargets.find((t) => t.id === factor.value)?.kind ===
      "delivery_bucket";
    for (const n of [from, to]) {
      n.parentElement!.hidden = !active;
      n.disabled = !active;
    }
  }
  books.onchange = () => {
    trades.clear();
    hedges.replaceChildren();
    nextOffset = null;
    clearFactors();
    sync();
  };
  hedges.onchange = () => {
    clearFactors();
    sync();
  };
  factor.onchange = () => {
    clearResult();
    showBucket();
  };
  fields.addEventListener("input", clearResult);
  fields.addEventListener("change", clearResult);
  function sync() {
    host.inert = o.busy();
    const main = !!o.selected();
    loadBooks.disabled = !main;
    loadHedges.disabled = !context;
    more.hidden = nextOffset === null;
    loadFactors.disabled = !context || !selectedValues(hedges).length;
    calculate.disabled = !catalog;
  }
  function reset() {
    generation++;
    context = undefined;
    catalog = undefined;
    scopeKey = "";
    nextOffset = null;
    trades.clear();
    for (const n of [
      books,
      hedges,
      factor,
      numerical,
      pricing,
      aggregation,
      convention,
    ])
      n.replaceChildren();
    bump.value = "";
    fromTime.clear();
    toTime.clear();
    output.replaceChildren();
    status.textContent =
      "Inspect a saved operating trade, then load the authorized hedge books.";
    showBucket();
    sync();
  }
  showBucket();
  sync();
  return { reset, sync };
}
