import { cloneRead } from "./read-references.js";
import type { GridLayout } from "./data-grid.js";
import {
  type Arrangement,
  type DockRules,
  parseArrangement,
} from "./dock-model.js";
export const priceMeasureChoices = [
  ["executionPriceMin", "Minimum execution price"],
  ["executionPriceMax", "Maximum execution price"],
  [
    "executionPriceMean",
    "Arithmetic average execution price · 18 decimal places, ties to even",
  ],
  ["markMin", "Minimum curve price"],
  ["markMax", "Maximum curve price"],
  [
    "markMean",
    "Arithmetic average curve price · 18 decimal places, ties to even",
  ],
  ["fixedPriceMin", "Minimum fixed price"],
  ["fixedPriceMax", "Maximum fixed price"],
  [
    "fixedPriceMean",
    "Arithmetic average fixed price · 18 decimal places, ties to even",
  ],
] as const;
export const isPriceMeasure = (key: string) =>
  priceMeasureChoices.some((c) => c[0] === key);
export const priceMeanPolicy = "arithmetic_price_mean_to_even_18_v1";
export const blotterColumns = [
  ["portfolio", "Portfolio"],
  ["book", "Book"],
  ["market", "Market"],
  ["contract", "Contract"],
  ["commodity", "Commodity"],
  ["executed", "Executed"],
  ["tradeCount", "Trades"],
  ["lots", "Lots"],
  ["quantity", "Quantity"],
  ["unit", "Units"],
  ["priceUnit", "Price units"],
  ["executionPrice", "Execution price"],
  ["mark", "Curve price"],
  ["executionPnl", "Execution P&L"],
  ["commissions", "Commissions"],
  ["currency", "Currency"],
  ["settlement", "Settlement"],
  ["tradeReference", "Trade ID"],
  ["instrumentReference", "Instrument ID"],
  ["revision", "Revision"],
  ["instrumentType", "Instrument type"],
  ["fixedPrice", "Fixed price"],
  ["presentValue", "PV"],
  ["traderCode", "Trader ID"],
  ["trader", "Trader"],
  ["memo", "Memo"],
  ["tradeDate", "Trade date"],
  ["legalEntity", "Legal entity"],
  ["counterparty", "Counterparty"],
  ...priceMeasureChoices,
] as const;
export const groupChoices = [
  ["instrumentType", "Instrument type"],
  ["commodity", "Commodity"],
  ["portfolio", "Portfolio"],
  ["book", "Book"],
  ["market", "Market"],
  ["contract", "Dated contract"],
] as const;
export const measureChoices = [
  ["presentValue", "PV"],
  ["tradeCount", "Trades"],
  ["lots", "Lots · group by dated contract"],
  ["quantity", "Quantity"],
  ["executionPnl", "Execution P&L"],
  ...priceMeasureChoices,
] as const;
/** The only layout version this release saves and reads. Layouts of an earlier version are never migrated. */
const blotterVersion = 6 as const;
/** The Blotter's panes: the tabs of its dock. The positions grid is never collapsed. */
export const blotterPanes = ["summary", "grid", "details", "charts"] as const;
export const blotterDockRules: DockRules = {
  maxDepth: 3,
  fixed: ["grid"],
  ratioRange: [0.05, 0.95],
};
/** Summary strip over the grid over details beside charts; details start collapsed until a row is opened. */
export const defaultBlotterArrangement = (): Arrangement => {
  const group = (tab: string) => ({
    kind: "group" as const,
    tabs: [tab],
    active: tab,
  });
  return {
    layout: {
      kind: "split",
      direction: "column",
      ratio: 0.06,
      children: [
        group("summary"),
        {
          kind: "split",
          direction: "column",
          ratio: 0.6,
          children: [
            group("grid"),
            {
              kind: "split",
              direction: "column",
              ratio: 0.5,
              children: [group("details"), group("charts")],
            },
          ],
        },
      ],
    },
    collapsed: ["details"],
  };
};
/** The trade fields the desk's Trade, Market, Position, Price, Mark and Value columns present; a desk view always shows them. */
export const deskFields = [
  "instrumentType",
  "tradeReference",
  "commodity",
  "market",
  "contract",
  "lots",
  "quantity",
  "unit",
  "executionPrice",
  "fixedPrice",
  "mark",
  "executionPnl",
  "presentValue",
] as const;
/** How the desk groups trade rows; `null` is a flat list. Pivot views group by their own dimensions. */
export const rowGroups = ["book", "market", "instrumentType"] as const;
export type RowGroup = (typeof rowGroups)[number] | null;
export type BlotterView = {
  version: typeof blotterVersion;
  name: string;
  sidebar: boolean;
  mode: "trades" | "pivot";
  rowGroup: RowGroup;
  columns: string[];
  bookIds: string[];
  portfolioIds: string[];
  groupBy: string[];
  measures: string[];
  query: string;
  columnFilters: Record<string, string>;
  splitBy: string[];
  grid: GridLayout;
  panes: Arrangement;
  chart: {
    visible: boolean;
    measure: string;
    kind: "bar" | "line" | "heatmap";
  };
};
export const newBlotterView = (): BlotterView => ({
  version: blotterVersion,
  name: "Trade rows",
  sidebar: false,
  mode: "trades",
  rowGroup: "book",
  columns: [...deskFields],
  bookIds: [],
  portfolioIds: [],
  groupBy: [],
  measures: [],
  query: "",
  columnFilters: {},
  splitBy: [],
  grid: { order: ["tradeReference", "instrumentType"], widths: {}, sort: [] },
  panes: defaultBlotterArrangement(),
  chart: { visible: false, measure: "quantity", kind: "bar" },
});
/** The columns a pivot of these row dimensions and measures can show, each once, in display order. */
export const pivotColumns = (
  groupBy: readonly string[],
  measures: readonly string[],
) => [
  ...new Set([
    ...groupBy,
    ...measures,
    "instrumentType",
    "unit",
    "currency",
    ...(measures.some(isPriceMeasure) ? ["priceUnit"] : []),
  ]),
];
const isEarlierFormat = (layout: unknown) => {
  const version = (layout as { version?: unknown } | null)?.version;
  return (
    typeof version === "number" &&
    Number.isInteger(version) &&
    version >= 1 &&
    version < blotterVersion
  );
};
/** The stored layouts this release reads, and the names of those an earlier release saved. The earlier ones stay unavailable until they are saved again. */
export function readSavedViews(layouts: readonly unknown[]): {
  views: BlotterView[];
  earlier: string[];
} {
  const earlier = layouts.filter(isEarlierFormat).map((layout) => {
    const { name } = layout as { name?: unknown };
    if (typeof name !== "string" || !name)
      throw Error("Invalid saved blotter view.");
    return name;
  });
  return {
    views: parseBlotterViews(
      JSON.stringify(layouts.filter((layout) => !isEarlierFormat(layout))),
    ),
    earlier,
  };
}
/** The names of the saved views the person lists in the sidebar, in their saved order. */
export const sidebarViews = (views: readonly BlotterView[]) =>
  views.filter((v) => v.sidebar).map((v) => v.name);
/** The layout without columns that are shown for one read only and never saved in a view. */
export function withoutColumns(
  layout: GridLayout,
  keys: ReadonlySet<string>,
): GridLayout {
  return {
    order: layout.order.filter((k) => !keys.has(k)),
    widths: Object.fromEntries(
      Object.entries(layout.widths).filter(([k]) => !keys.has(k)),
    ),
    sort: layout.sort.filter((s) => !keys.has(s.key)),
  };
}
export function validLayoutField(key: string): boolean {
  if (typeof key !== "string") return false;
  if (blotterColumns.some((c) => c[0] === key)) return true;
  if (!key.startsWith("pivot:") || key.length > 512) return false;
  try {
    const [split, measure, ...extra] = JSON.parse(key.slice(6));
    const ids = JSON.parse(split);
    return (
      !extra.length &&
      Array.isArray(ids) &&
      ids.length > 0 &&
      ids.length <= 3 &&
      ids.every(
        (id) => typeof id === "string" && /^[a-z0-9_-]{1,80}$/i.test(id),
      ) &&
      measureChoices.some((c) => c[0] === measure)
    );
  } catch {
    return false;
  }
}
// The checks a saved view and a Blotter operation (blotter-operations.ts) share, so that one rule says what a sort, a filter or a scope may be.
export const validSort = (sort: unknown): sort is GridLayout["sort"] =>
  Array.isArray(sort) &&
  sort.length <= 16 &&
  !sort.some(
    (x: { key: string; direction: string }) =>
      !x || !validLayoutField(x.key) || !["asc", "desc"].includes(x.direction),
  ) &&
  new Set(sort.map((x: { key: string }) => x.key)).size === sort.length;
export const validColumnFilters = (
  filters: unknown,
): filters is Record<string, string> =>
  !!filters &&
  typeof filters === "object" &&
  !Array.isArray(filters) &&
  !Object.entries(filters).some(
    ([key, value]) =>
      !validLayoutField(key) || typeof value !== "string" || value.length > 200,
  );
export const validIds = (v: unknown): v is string[] =>
  Array.isArray(v) &&
  v.length <= 256 &&
  !v.some(
    (x) =>
      typeof x !== "string" ||
      !/^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(x),
  ) &&
  new Set(v).size === v.length;
/** A position row's key: tradeId:bindingId (desk-model's rowKey), both identifiers. */
export const validPositionKey = (key: unknown): key is string =>
  typeof key === "string" &&
  /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}:[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(
    key,
  );
export const validViewName = (name: unknown): name is string =>
  typeof name === "string" && !!name.trim() && name.length <= 60;
/** Whether a display mode shows these columns: trade rows never a pivot's trade count or price measures; a pivot only its dimensions and
 *  measures, with their instrument types, units, currencies and quote units, always naming the units and currencies. */
export const columnsFitMode = (
  v: {
    mode: "trades" | "pivot";
    groupBy: readonly string[];
    measures: readonly string[];
  },
  columns: readonly string[],
) =>
  v.mode === "trades"
    ? !columns.some((c) => c === "tradeCount" || isPriceMeasure(c))
    : columns.every((c) =>
        [
          ...v.groupBy,
          ...v.measures,
          "instrumentType",
          "unit",
          "currency",
          "priceUnit",
        ].includes(c),
      ) &&
      columns.includes("unit") &&
      columns.includes("currency");
/** Whether a pivot of prices shows their quote units, as every price pivot must. */
export const quoteUnitsShown = (
  v: { mode: "trades" | "pivot"; measures: readonly string[] },
  columns: readonly string[],
) =>
  v.mode !== "pivot" ||
  !v.measures.some(isPriceMeasure) ||
  columns.includes("priceUnit");
export function parseBlotterViews(raw: string): BlotterView[] {
  const rows = JSON.parse(raw);
  if (!Array.isArray(rows) || rows.length > 20)
    throw Error("Saved blotter views could not be read.");
  const list = (
    value: unknown,
    allowed: readonly string[],
    max = allowed.length,
  ): string[] => {
    if (
      !Array.isArray(value) ||
      value.length > max ||
      value.some((x) => typeof x !== "string" || !allowed.includes(x)) ||
      new Set(value).size !== value.length
    )
      throw Error("Invalid saved view choices.");
    return [...value];
  };
  const ids = (v: unknown): string[] => {
    if (!validIds(v)) throw Error("Invalid saved book selection.");
    return [...v];
  };
  const result = rows.map((v) => {
    if (isEarlierFormat(v))
      throw Error("Saved blotter view is from an earlier version.");
    if (
      v?.version !== blotterVersion ||
      typeof v.sidebar !== "boolean" ||
      !validViewName(v.name) ||
      !["trades", "pivot"].includes(v.mode) ||
      typeof v.query !== "string" ||
      v.query.length > 200
    )
      throw Error("Invalid saved blotter view.");
    if (v.rowGroup !== null && !rowGroups.includes(v.rowGroup))
      throw Error("Invalid saved view choices.");
    const splitBy = list(
      v.splitBy,
      groupChoices.map((c) => c[0]),
    );
    const columns = list(
        v.columns,
        blotterColumns.map((c) => c[0]),
      ),
      groupBy = list(
        v.groupBy,
        groupChoices.map((c) => c[0]),
      ),
      measures = list(
        v.measures,
        measureChoices.map((c) => c[0]),
      );
    if (
      splitBy.some((d) => !groupBy.includes(d)) ||
      (splitBy.length &&
        (!groupBy.some((d) => !splitBy.includes(d)) || v.mode !== "pivot"))
    )
      throw Error("Choose separate pivot rows and columns.");
    if (!columnsFitMode({ mode: v.mode, groupBy, measures }, columns))
      throw Error("Saved columns must belong to the selected display mode.");
    if (!quoteUnitsShown({ mode: v.mode, measures }, columns))
      throw Error("Price pivots require their quote units.");
    if (
      !columns.length ||
      (v.mode === "pivot" &&
        (!groupBy.length ||
          !measures.length ||
          (measures.includes("lots") && !groupBy.includes("contract"))))
    )
      throw Error(
        "Choose pivot dimensions and measures; lots require dated-contract grouping.",
      );
    if (!validColumnFilters(v.columnFilters))
      throw Error("Invalid saved filters.");
    const panes = parseArrangement(v.panes, blotterPanes, blotterDockRules);
    const { grid, chart } = v;
    if (
      !grid ||
      !Array.isArray(grid.order) ||
      grid.order.length > 128 ||
      grid.order.some(
        (x: unknown) => typeof x !== "string" || !validLayoutField(x),
      ) ||
      new Set(grid.order).size !== grid.order.length ||
      !grid.widths ||
      typeof grid.widths !== "object" ||
      Array.isArray(grid.widths) ||
      Object.entries(grid.widths).some(
        ([key, width]) =>
          !validLayoutField(key) ||
          !Number.isInteger(width) ||
          Number(width) < 40 ||
          Number(width) > 3000,
      ) ||
      Object.keys(grid.widths).length > 128 ||
      !validSort(grid.sort)
    )
      throw Error("Invalid saved grid layout.");
    if (
      !chart ||
      typeof chart.visible !== "boolean" ||
      !measureChoices.some((c) => c[0] === chart.measure) ||
      !["bar", "line", "heatmap"].includes(chart.kind)
    )
      throw Error("Invalid saved chart choices.");
    if (
      chart.visible &&
      chart.measure === "lots" &&
      v.mode === "pivot" &&
      !groupBy.includes("contract")
    )
      throw Error("Lot charts require dated-contract grouping.");
    return {
      version: blotterVersion,
      name: v.name.trim(),
      sidebar: v.sidebar,
      mode: v.mode,
      rowGroup: v.rowGroup as RowGroup,
      columns,
      bookIds: ids(v.bookIds),
      portfolioIds: ids(v.portfolioIds),
      groupBy,
      measures,
      query: v.query,
      columnFilters: { ...v.columnFilters },
      splitBy,
      grid: cloneRead(grid),
      panes,
      chart: {
        visible: chart.visible,
        measure: chart.measure,
        kind: chart.kind,
      },
    };
  });
  if (new Set(result.map((v) => v.name)).size !== result.length)
    throw Error("Saved view names must be unique.");
  return result;
}
