import type { SchedulePivotHandle } from "./schedule-pivot-view.js";
import type { SchedulePivotResult } from "./schedule-pivot-model.js";
import { retainedKnowledge } from "./read-references.js";
import { displayPaymentDate } from "./payment-date.js";
import { numberText } from "./schedule-grid.js";
import { words as text } from "./lifecycle-text.js";
import type { GridHandle, GridLayout } from "./data-grid.js";
import type { Dock } from "./dock.js";
import {
  restoreArrangement,
  type Arrangement,
  type DockRules,
} from "./dock-model.js";
import {
  sentence,
  sideScheduleTable,
  type InspectedScheduleRow,
  type SchedulePart,
  type ScheduleTotals,
} from "./side-schedule-rows.js";
export type { InspectedScheduleRow } from "./side-schedule-rows.js";
type Api = <T>(path: string, body: unknown, signal?: AbortSignal) => Promise<T>;
export type SchedulePosition = {
  context: Record<string, unknown>;
  tradeId: string;
  bindingId: string;
  revision: number;
  instrumentType: string;
};
type Step = {
  unit?: unknown;
  currency?: unknown;
  quoteMultiplier?: string | null;
  valueUnitLabel?: string | null;
  key: string;
  role: string;
  operation: string;
  kind: string;
  value: string | null;
  presence: string;
  deliveryFrom: string | null;
  deliveryTo: string | null;
  start: string | null;
  end: string | null;
  observationFrom: string | null;
  observationTo: string | null;
  valueAt: string | null;
  paymentDate: string | null;
  contractFrom: string | null;
  contractTo: string | null;
  fixingAt: string | null;
  priceStates: string[];
  inputs: { port: string; key: string }[];
  bindings: {
    kind: string;
    market?: { curve: { code: string } } | null;
    code?: string | null;
  }[];
  lineage: { id: string }[];
  actualBatch?: string | null;
  actualRevision?: number | null;
  actualKnownAt?: string | null;
  parameters?: Record<string, string>;
};
type Page = {
  side: string;
  manifest: string;
  valuationAt: string;
  knownAt: string;
  offset: number;
  total: number;
  rows: InspectedScheduleRow[];
  totals?: ScheduleTotals;
};
type Calculation = {
  side: string;
  manifest: string;
  contribution: string;
  valueBasis: string;
  tradeQuantityScale: string;
  membershipNumerator: string;
  membershipDenominator: string;
  offset: number;
  total: number;
  rows: Step[];
};
type DeliveryWindow = { id: string; label: string };
type Side = {
  slot: number;
  sideId: string;
  family: string;
  manifest: string;
  windows: DeliveryWindow[];
};
type Identity = {
  tradeId: string;
  bindingId: string;
  revision: number;
  contextId: string;
  snapshotId: string;
};
type Directory = Identity & { sides: Side[] };
type Reply<T> = Identity & {
  sideSlot: number;
  sideId: string;
  manifest: string;
  window?: string | null;
  page: T;
};
// A part of the rows and what reading it still needs: a window's totals (`summary`) or its next page of rows.
// A part's problem is why its last read failed; `all` is the person's request to read a long Side past its first rows.
type Part = SchedulePart & { side: Side; problem?: string; all?: boolean };
type Task = { part: Part; summary: boolean };
// A grid of the rows: every Side's (`slot` null) or one Side's, in its own tab, keeping its own filters, layout and page.
type View = {
  id: string;
  slot: number | null;
  label: string;
  body: HTMLElement;
  rows: HTMLElement;
  pivot?: SchedulePivotHandle;
  grid?: GridHandle;
  shownAs?: string;
  layout: GridLayout;
};
const invalidates = (error: unknown) =>
  [
    "access_denied",
    "position_unavailable",
    "position_facts",
    "side_schedule_missing",
  ].includes((error as { code?: string })?.code ?? "");
const number = (value: string | null) =>
  value === null ? "—" : numberText(value);
const element = <K extends keyof HTMLElementTagNameMap>(
  tag: K,
  value?: string,
) => {
  const node = document.createElement(tag);
  if (value !== undefined) node.textContent = value;
  return node;
};
function lines(primary: string, details: string[]) {
  const box = element("div");
  box.className = "inspection-value";
  box.append(element("span", primary));
  details
    .filter(Boolean)
    .forEach((detail) => box.append(element("small", detail)));
  return box;
}
function table(
  host: HTMLElement,
  headers: string[],
  rows: (string | HTMLElement)[][],
  numeric: number[],
) {
  const grid = element("table"),
    head = element("thead"),
    titles = element("tr"),
    body = element("tbody");
  headers.forEach((title) => titles.append(element("th", title)));
  head.append(titles);
  body.append(
    ...rows.map((values) => {
      const row = element("tr");
      values.forEach((value, n) => {
        const cell = element("td");
        if (numeric.includes(n)) cell.className = "numeric";
        cell.append(value);
        row.append(cell);
      });
      return row;
    }),
  );
  grid.append(head, body);
  host.replaceChildren(grid);
}
// Rows are read as many as the API allows at once; the grid shows them a page at a time. A Side read as one run is read without being
// asked to its first rows only, and the rest when asked, so that opening a position never reads an unbounded schedule.
const pageRows = 128,
  shownRows = 100,
  automaticRows = 4096,
  redrawing = 600;
const sideLabel = (side: Side) =>
  `${text(side.family).replace(/^./, (c) => c.toUpperCase())} · Side ${side.slot + 1}`;
// The Side tabs' arrangement last made for each kind of trade, kept while the page is open. Below `groupsFrom` pixels the tabs share one
// group; from it they can stand side by side or one above another.
const arrangements = new Map<string, Arrangement>(),
  groupsFrom = 560;
let mounted = 0;
// One read-only inspector for native Side values. It shows every Side of the position in one table and each Side in a tab of its own,
// which can be dragged to stand beside or above the others; or only the one Side a ticket tab names. It reads without being asked: each
// Side read as one run to its first rows, and each delivery window as a month row of the backend's totals, whose own rows are read when
// it is opened. It pins the directory's certified context, reads one bounded page at a time, and requests calculation inputs only on
// demand.
export function mountSideScheduleInspection(
  host: HTMLElement,
  o: {
    api: Api;
    position: SchedulePosition;
    instant: (at: string) => string;
    onDenied: () => void;
    side?: { slot: number };
  },
) {
  const root = element("section"),
    status = element("p"),
    retry = element("button", "Retry"),
    readAll = element("button", "Read all rows"),
    group = element("button", "Group by Side"),
    panes = element("div"),
    evidence = element("section");
  root.className = "side-schedule-inspection";
  status.setAttribute("role", "status");
  retry.type = "button";
  retry.className = "secondary inspection-more";
  retry.hidden = true;
  readAll.type = "button";
  readAll.className = "secondary inspection-all";
  readAll.hidden = true;
  group.type = "button";
  group.className = "secondary inspection-group";
  group.setAttribute("aria-pressed", "false");
  panes.className = "inspection-panes";
  panes.id = `side-schedules-${++mounted}`;
  evidence.className = "inspection-evidence";
  root.append(
    status,
    retry,
    readAll,
    ...(o.side ? [] : [group]),
    panes,
    evidence,
  );
  host.append(root);
  let directory: Directory | undefined,
    parts: Part[] = [],
    queue: Task[] = [],
    context = { ...o.position.context };
  // The grid and dock modules are loaded with the first read: position views that only describe the inspector are also used where no
  // page is drawn. Each view's grid is updated in place while its columns stay the same (`shownAs`), keeping its filters, page and rows
  // opened; only the views in sight (`open`) are drawn.
  let grids: typeof import("./data-grid.js") | undefined,
    views: View[] = [],
    dock: Dock | undefined,
    open = new Set<string>();
  // The read under way and the calculation read under way; a read that is no longer the current one is dropped when it answers.
  let reading: AbortController | undefined,
    inspecting: AbortController | undefined,
    disposed = false;
  // Why the directory could not be read, which stops reading until the person asks again; the valuation the rows were read under; and
  // the drawing waiting while pages arrive, so that rows already shown are redrawn now and then rather than at every page.
  let problem: string | undefined,
    stamp: Pick<Page, "valuationAt" | "knownAt"> | undefined,
    pause: ReturnType<typeof setTimeout> | undefined,
    drawn = false;
  const opened = new Set<string>(),
    refusals = new Set<string>();
  const instant = (at: string | null) => (at === null ? "—" : o.instant(at));
  const identity = (reply: Identity) => {
    if (
      reply.tradeId !== o.position.tradeId ||
      reply.bindingId !== o.position.bindingId ||
      reply.revision !== o.position.revision ||
      reply.snapshotId !== o.position.context.snapshotId ||
      !reply.contextId ||
      (directory && reply.contextId !== directory.contextId)
    )
      throw Error(
        "The schedule response belongs to another position or financial context.",
      );
  };
  const read = <T>(
    slot: number | null,
    period: DeliveryWindow | null,
    contribution: string | null,
    offset: number,
    limit: number,
    signal: AbortSignal,
    totals = false,
  ) =>
    o.api<T>(
      "trading/side-schedules",
      {
        position: { ...o.position, context },
        sideSlot: slot,
        contribution,
        offset,
        limit,
        window: period?.id ?? null,
        ...(totals ? { totals: true } : {}),
      },
      signal,
    );
  const message = (error: unknown, fallback: string) =>
    error instanceof Error ? error.message : fallback;
  const partKey = (part: Part) =>
    part.window ? `${part.slot}|${part.window.id}` : String(part.slot);
  const complete = (part: Part) =>
    part.total !== null && part.rows.length >= part.total;
  const held = (part: Part) =>
    !part.window &&
    !part.all &&
    part.rows.length >= automaticRows &&
    !complete(part);
  // Whether a task still has something to read: a window's totals, or more rows of a part that has not failed and is not held for the person.
  const pending = (task: Task) =>
    !task.part.problem &&
    (task.summary
      ? task.part.totals === null
      : !complete(task.part) && !held(task.part));
  const count = (n: number) => numberText(String(n));
  function sync() {
    const failed = parts.filter((p) => p.problem),
      busy = reading !== undefined || queue.length > 0;
    retry.hidden = problem === undefined && !failed.length;
    retry.disabled = reading !== undefined;
    readAll.hidden = !parts.some(held);
    readAll.disabled = reading !== undefined;
    for (const view of views)
      if (reading) view.rows.setAttribute("aria-busy", "true");
      else view.rows.removeAttribute("aria-busy");
    // The status is announced when reading settles, not at every page.
    if (busy) status.setAttribute("aria-busy", "true");
    else status.removeAttribute("aria-busy");
    if (problem !== undefined) {
      status.textContent = problem;
      return;
    }
    if (!directory) {
      status.textContent = "Loading Side schedules…";
      return;
    }
    const runs = parts.filter((p) => !p.window),
      windows = parts.filter((p) => p.window);
    const shown = runs.reduce((n, p) => n + p.rows.length, 0),
      known = runs.reduce((n, p) => n + (p.total ?? p.rows.length), 0),
      summed = windows.filter((p) => p.totals).length;
    const extent = [
      runs.length
        ? runs.every(complete)
          ? `${count(shown)} rows`
          : `${count(shown)} of ${count(known)} rows${busy ? "" : " read"}`
        : "",
      windows.length
        ? summed < windows.length
          ? `${summed} of ${windows.length} delivery windows totalled`
          : `${windows.length} delivery windows · open one to read its rows`
        : "",
    ]
      .filter(Boolean)
      .join(" · ");
    const problems = failed
      .map(
        (p) =>
          `${p.label}${p.window ? " · " + p.window.label : ""} could not be read: ${p.problem}. `,
      )
      .join("");
    status.textContent = `${problems}${busy ? "Reading · " : ""}${extent}${stamp ? ` · Valued ${instant(stamp.valuationAt)} · Known ${instant(stamp.knownAt)}. Values include the signed membership and booked quantity.` : ""}${refusals.size ? " Valuation unavailable: " + [...refusals].join("; ") : ""}`;
  }
  // The first rows are drawn at once; while more arrive, the rows are redrawn at most every redrawing interval.
  const redraw = () => {
    if (!drawn) {
      draw();
      return;
    }
    pause ??= setTimeout(() => {
      pause = undefined;
      draw();
    }, redrawing);
  };
  function draw() {
    if (disposed || !grids) return;
    drawn = parts.some((p) => p.rows.length > 0);
    for (const view of views) if (open.has(view.id)) drawView(view);
  }
  function drawView(view: View) {
    if (disposed || !grids) return;
    const shown = sideScheduleTable(
      view.slot === null ? parts : parts.filter((p) => p.slot === view.slot),
      { instant: o.instant, sides: view.slot === null },
    );
    const cells = (index: number, column: number) => {
      const { part, row } = shown.source[index];
      if (!row) return null;
      if (shown.keys[column] === "calculation") {
        const inspect = element("button", "Calculation");
        inspect.type = "button";
        inspect.className = "inspection-calculation";
        inspect.disabled = row.lifecycle.unavailableReason !== null;
        inspect.onclick = () => void calculation(row, part as Part, 0);
        return inspect;
      }
      // An instant payment shows in the page zone; its exact instant stays in its title.
      if (
        shown.keys[column] === "payment" &&
        row.paymentTiming === "instant" &&
        row.paymentAt
      ) {
        const paid = element("span", shown.displayRows[index][column]);
        paid.title = row.paymentAt;
        return paid;
      }
      return null;
    };
    const sides = [...new Set(shown.source.map((s) => s.part.label))],
      scope = `${o.position.tradeId}:${o.position.bindingId}:${view.id}`;
    const grouped =
      view.slot === null && group.getAttribute("aria-pressed") === "true";
    const options = {
      keys: shown.keys,
      displayRows: shown.displayRows,
      rowKeys: shown.rowKeys,
      visible: shown.visible,
      cells,
      visual: [shown.keys.indexOf("calculation")],
      totals: shown.totals.length ? shown.totals : undefined,
      pageSize: shownRows,
      layout: view.layout,
      onLayout: (value: GridLayout) => {
        view.layout = value;
      },
      // In a Side tab the grid takes its pane's height and its rows scroll within it.
      fill: dock !== undefined,
      group: grouped
        ? {
            keys: shown.source.map((s) => s.part.label),
            order: sides,
            header: (side: string, count: number) =>
              element(
                "span",
                `${side} · ${count} ${count === 1 ? "row" : "rows"}`,
              ),
          }
        : undefined,
      tree: {
        parents: shown.parents,
        open: opened,
        onToggle: (key: string, expanded: boolean) => {
          if (expanded) {
            opened.add(key);
            follow(key);
          } else opened.delete(key);
        },
      },
    };
    const identity = grids.gridIdentity(
      "side-schedule-inspection",
      scope,
      shown.headers,
      shown.numeric,
      options,
    );
    if (view.grid && identity === view.shownAs) {
      void view.grid.reconfigure(shown.rows, options);
      return;
    }
    view.grid?.destroy();
    view.grid = grids.renderDataGrid(
      view.rows,
      "side-schedule-inspection",
      scope,
      shown.headers,
      shown.rows,
      shown.numeric,
      () => false,
      options,
    );
    view.shownAs = identity;
  }
  // Opening a month row reads the rest of its rows, before any other read still waiting.
  function follow(key: string) {
    const part = parts.find((p) => p.window && partKey(p) === key);
    if (!part) return;
    const task = { part, summary: false };
    if (!pending(task) || queue.some((t) => t.part === part && !t.summary))
      return;
    queue.unshift(task);
    void pump();
  }
  // Takes down the rows and inputs shown, and drops the reads under way.
  function reset() {
    reading?.abort();
    inspecting?.abort();
    reading = inspecting = undefined;
    queue = [];
    parts = [];
    stamp = undefined;
    refusals.clear();
    opened.clear();
    clearTimeout(pause);
    pause = undefined;
    drawn = false;
    for (const view of views) {
      view.pivot?.dispose();
      view.grid?.destroy();
    }
    dock?.destroy();
    dock = undefined;
    views = [];
    open.clear();
    panes.replaceChildren();
    evidence.replaceChildren();
    evidence.removeAttribute("aria-busy");
    evidence.inert = false;
    evidence.style.removeProperty("min-height");
  }
  // A refusal of the position itself takes down every row and control it gave, and tells the page.
  function fail(error: unknown) {
    problem = message(error, "The Side schedule could not be read.");
    if (invalidates(error)) {
      reset();
      directory = undefined;
      sync();
      retry.hidden = true;
      readAll.hidden = true;
      o.onDenied();
      return;
    }
    sync();
  }
  async function load() {
    const mine = (reading = new AbortController());
    problem = undefined;
    sync();
    try {
      const [value, grid, docks, pivots] = await Promise.all([
        read<Directory>(null, null, null, 0, pageRows, mine.signal),
        import("./data-grid.js"),
        o.side ? undefined : import("./dock.js"),
        import("./schedule-pivot-view.js"),
      ]);
      if (reading !== mine) return;
      grids = grid;
      identity(value);
      if (
        value.sides.some(
          (s) =>
            !Array.isArray(s.windows) ||
            s.windows.some((w) => !w.id || !w.label),
        )
      )
        throw Error("The Side directory has invalid delivery windows.");
      const shown = o.side
        ? value.sides.filter((s) => s.slot === o.side!.slot)
        : value.sides;
      if (!shown.length)
        throw Error(
          o.side
            ? "The selected native Side membership is unavailable."
            : "This position has no Side schedules.",
        );
      directory = value;
      context = { ...context, ...retainedKnowledge(value) };
      reading = undefined;
      parts = shown.flatMap((side) =>
        (side.windows.length ? side.windows : [null]).map((window) => ({
          side,
          slot: side.slot,
          label: sideLabel(side),
          window,
          rows: [],
          total: null,
          totals: null,
        })),
      );
      queue = parts.map((part) => ({ part, summary: part.window !== null }));
      const view = (id: string, slot: number | null, label: string): View => {
        const body = element("div"),
          rows = element("div");
        rows.className = "inspection-rows";
        body.append(rows);
        return {
          id,
          slot,
          label,
          body,
          rows,
          layout: { order: [], widths: {}, sort: [] },
        };
      };
      if (!docks) {
        views = [view("side", o.side!.slot, sideLabel(shown[0]))];
        panes.append(views[0].body);
        open = new Set(["side"]);
      } else {
        views = [
          view("all", null, "All Sides"),
          ...shown.map((side) =>
            view(`side-${side.slot}`, side.slot, sideLabel(side)),
          ),
        ];
        const ids = views.map((v) => v.id),
          kind = o.position.instrumentType,
          rules: DockRules = {
            maxDepth: 2,
            fixed: ids,
            ratioRange: [0.2, 0.8],
          };
        dock = docks.setupDock(panes, {
          tabs: views.map((v) => ({ id: v.id, label: v.label, body: v.body })),
          narrow: () => panes.clientWidth < groupsFrom,
          rules,
          label: "Sides",
          initial: restoreArrangement(arrangements.get(kind), ids, rules, {
            layout: { kind: "group", tabs: ids, active: "all" },
            collapsed: [],
          }),
          changed: (arrangement) => arrangements.set(kind, arrangement),
          opened: (ids) => {
            open = new Set(ids);
            draw();
          },
          shown: (id) => {
            const shownView = views.find((v) => v.id === id);
            if (shownView && open.has(id)) drawView(shownView);
          },
        });
        open = new Set(
          views.filter((v) => dock!.showing(v.id)).map((v) => v.id),
        );
      }
      for (const view of views)
        view.pivot = pivots.mountSchedulePivot(view.body, {
          key: panes.id + "-" + view.id + "-pivot",
          rows: view.rows,
          fill: !!dock,
          dimensions: [
            ["side", "Side"],
            ["window", "Delivery window"],
            ["operatingMonth", "Operating month"],
            ["operatingDay", "Operating day"],
            ["quantityState", "Quantity state"],
            ["delivery", "Delivery state"],
            ["cash", "Cash state"],
            ["coverage", "Coverage"],
          ],
          measures: [
            ["quantity", "Quantity"],
            ["amount", "Gross amount"],
            ["presentValue", "PV"],
            ["rowCount", "Records"],
          ],
          initial: {
            groupBy: [
              "side",
              ...(shown.some((s) => s.windows.length)
                ? ["window"]
                : ["operatingMonth"]),
            ],
            splitBy: shown.some((s) => s.windows.length)
              ? ["window"]
              : ["operatingMonth"],
            measures: ["quantity", "presentValue"],
          },
          read: async (pivot, signal) => {
            const reply = await o.api<
              Identity & { sideSlot: number | null; pivot: SchedulePivotResult }
            >(
              "trading/side-schedules/pivot",
              {
                position: { ...o.position, context },
                sideSlot: view.slot,
                pivot,
              },
              signal,
            );
            identity(reply);
            if (reply.sideSlot !== view.slot)
              throw Error("The pivot response belongs to another Side.");
            return reply.pivot;
          },
          onDenied: () =>
            fail(
              Object.assign(Error("Access to this schedule has ended."), {
                code: "access_denied",
              }),
            ),
          onRows: () => drawView(view),
        });
      draw();
      void pump();
    } catch (error) {
      if (reading === mine) {
        reading = undefined;
        fail(error);
      }
    }
  }
  // Reads what is waiting, one bounded page at a time, until nothing is: a Side to its last row or first rows, a window's totals with its
  // first row. A part whose read fails keeps its rows and says why, and the others are still read.
  async function pump() {
    while (!disposed && !reading && problem === undefined) {
      queue = queue.filter(pending);
      const task = queue[0];
      if (!task) break;
      const part = task.part,
        offset = part.rows.length;
      const mine = (reading = new AbortController());
      sync();
      try {
        const value = await read<Reply<Page>>(
          part.slot,
          part.window,
          null,
          offset,
          task.summary ? 1 : pageRows,
          mine.signal,
          part.totals === null,
        );
        if (reading !== mine) return;
        identity(value);
        const page = value.page;
        if (
          value.sideSlot !== part.slot ||
          value.sideId !== part.side.sideId ||
          value.manifest !== part.side.manifest ||
          page.manifest !== part.side.manifest ||
          (value.window ?? null) !== (part.window?.id ?? null) ||
          page.offset !== offset ||
          offset + page.rows.length > page.total ||
          (!page.rows.length && offset < page.total) ||
          (part.totals === null &&
            (!page.totals || page.totals.rows !== page.total))
        )
          throw Error("The response does not match this retained Side.");
        // A row whose values cannot be worded is refused before any of its page is shown.
        sideScheduleTable([{ ...part, rows: page.rows }], {
          instant: o.instant,
          sides: false,
        });
        part.rows.push(...page.rows);
        part.total = page.total;
        part.totals ??= page.totals ?? null;
        stamp = page;
        for (const row of page.rows)
          if (row.lifecycle.unavailableReason)
            refusals.add(sentence(row.lifecycle.unavailableReason));
        reading = undefined;
        redraw();
      } catch (error) {
        if (reading !== mine) return;
        reading = undefined;
        if (invalidates(error)) {
          fail(error);
          return;
        }
        part.problem = message(error, "The Side schedule could not be read.");
      }
    }
    // Once reading settles the rows are drawn at once, so the status never speaks of rows not yet shown.
    if (pause !== undefined && !reading) {
      clearTimeout(pause);
      pause = undefined;
      draw();
    }
    sync();
  }
  async function calculation(
    row: InspectedScheduleRow,
    part: Part,
    offset: number,
  ) {
    inspecting?.abort();
    const mine = (inspecting = new AbortController()),
      previousSteps = evidence.querySelector<HTMLElement>(".inspection-steps"),
      left = previousSteps?.scrollLeft ?? 0,
      top = previousSteps?.scrollTop ?? 0;
    if (previousSteps) evidence.style.minHeight = evidence.clientHeight + "px";
    else evidence.replaceChildren(element("p", "Reading calculation inputs…"));
    evidence.setAttribute("aria-busy", "true");
    evidence.inert = true;
    try {
      const value = await read<Reply<Calculation>>(
        part.slot,
        part.window,
        row.key,
        offset,
        32,
        mine.signal,
      );
      if (inspecting !== mine) return;
      identity(value);
      const detail = value.page;
      if (
        value.sideSlot !== part.slot ||
        value.sideId !== part.side.sideId ||
        value.manifest !== part.side.manifest ||
        detail.manifest !== part.side.manifest ||
        detail.contribution !== row.key ||
        detail.valueBasis !== "unit_side_v1" ||
        (value.window ?? null) !== (part.window?.id ?? null)
      )
        throw Error(
          "The calculation response belongs to another contribution or value basis.",
        );
      const caption = element(
        "p",
        `Unit Side calculation · ${part.label} · booked quantity scale ${number(detail.tradeQuantityScale)} · signed membership ${detail.membershipNumerator}/${detail.membershipDenominator}. The schedule above shows the resulting holding values. ${row.quantityEvidence !== undefined ? "It also applies the selected delivery quantities and accrual shown above; the retained unit calculation keeps the contract quantity." : ""}`,
      );
      const steps = element("div");
      steps.className = "inspection-steps table-wrap";
      table(
        steps,
        [
          "Step",
          "Operation",
          "Type",
          "Value",
          "Delivery from",
          "To",
          "Observation from",
          "To",
          "Value at",
          "Contract from",
          "To",
          "Fixing at",
          "Price state",
          "Source",
          "Inputs",
          "Parameters",
        ],
        detail.rows.map((step) => [
          step.key,
          text(step.operation).replace(/^./, (c) => c.toUpperCase()),
          text(step.kind),
          lines(number(step.value), [step.valueUnitLabel ?? ""]),
          step.start === null
            ? (step.deliveryFrom ?? "—")
            : instant(step.start),
          step.end === null ? (step.deliveryTo ?? "—") : instant(step.end),
          step.observationFrom ?? "—",
          step.observationTo ?? "—",
          step.paymentDate
            ? displayPaymentDate(step.paymentDate)
            : instant(step.valueAt),
          step.contractFrom ?? "—",
          step.contractTo ?? "—",
          instant(step.fixingAt),
          step.priceStates.map(text).join(", "),
          step.bindings
            .map((b) => b.market?.curve.code ?? b.code ?? text(b.kind))
            .join(", ") +
            (step.actualBatch
              ? ` · Actual batch ${step.actualBatch}, revision ${step.actualRevision ?? "—"}, known ${instant(step.actualKnownAt ?? null)}`
              : ""),
          step.inputs.map((i) => `${i.port}: ${i.key}`).join(", "),
          Object.entries(step.parameters ?? {})
            .map(([key, value]) => `${text(key)}: ${value}`)
            .join(", "),
        ]),
        [3],
      );
      const before = element("button", "Previous inputs"),
        after = element("button", "Next inputs");
      before.type = after.type = "button";
      before.disabled = offset === 0;
      after.disabled = offset + detail.rows.length >= detail.total;
      before.onclick = () =>
        void calculation(row, part, Math.max(0, offset - 32));
      after.onclick = () => void calculation(row, part, offset + 32);
      const buttons = element("div");
      buttons.className = "inspection-pager";
      buttons.append(
        before,
        element(
          "span",
          `${offset + 1}–${offset + detail.rows.length} of ${detail.total} calculation cells`,
        ),
        after,
      );
      evidence.replaceChildren(caption, steps, buttons);
      steps.scrollLeft = left;
      steps.scrollTop = top;
    } catch (error) {
      if (inspecting !== mine) return;
      if (invalidates(error)) fail(error);
      else
        evidence.replaceChildren(
          element(
            "p",
            message(error, "The calculation inputs could not be read."),
          ),
        );
    } finally {
      if (inspecting === mine) {
        inspecting = undefined;
        evidence.removeAttribute("aria-busy");
        evidence.inert = false;
      }
    }
  }
  retry.onclick = () => {
    if (!directory) {
      problem = undefined;
      void load();
      return;
    }
    for (const part of parts.filter((p) => p.problem)) {
      part.problem = undefined;
      queue.unshift({
        part,
        summary: part.window !== null && part.totals === null,
      });
    }
    void pump();
  };
  readAll.onclick = () => {
    for (const part of parts.filter(held)) {
      part.all = true;
      queue.push({ part, summary: false });
    }
    void pump();
  };
  group.onclick = () => {
    group.setAttribute(
      "aria-pressed",
      String(group.getAttribute("aria-pressed") !== "true"),
    );
    if (directory) draw();
  };
  void load();
  return () => {
    disposed = true;
    reset();
    root.remove();
  };
}
