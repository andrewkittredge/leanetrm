import type { GridHandle, GridLayout, GridOptions } from "./data-grid.js";
import {
  displayInstant,
  displayName,
  distinctChoices,
  friendly,
} from "./market-view.js";

// What the backend states for a physical facility's directory row (D483). Every value is the native fact or the assessor's
// exact result: this module only names and draws them.
export type FacilitySummary = {
  quantity: string;
  quantityName: string;
  unit: string;
  basis: string;
  pointLabels: { value: string; label: string }[];
  minimum: string;
  maximum: string;
  rulesRevision: number;
  points: string[];
  assessment: string;
  breaches: number;
  closing: string | null;
  headroom: string | null;
  fillPercent: string | null;
  fillPolicy: string;
  measuredThrough: string | null;
  plan: string;
  source: string;
  reason: string | null;
};
export type DirectoryEntry = {
  id: string;
  label: string;
  revision: number | null;
  versionId?: string;
  summary?: FacilitySummary | null;
  unavailable?: string | null;
};
type Options = {
  key: string;
  noun: string;
  data: string;
  facility: boolean;
  create?: string;
  zone: () => string;
  busy: () => boolean;
  choose: (id: string) => boolean | Promise<boolean>;
};

// The backend's codes in the reader's terms. A code this screen does not know is shown as the backend named it, never under a known name.
const assessments: Record<string, string> = {
  within_limit: "Within limits",
  unassessed: "Unassessed",
};
const plans: Record<string, string> = {
  none: "No plan",
  chosen: "Chosen plan",
  reassessment_required: "Reassessment required",
};
const sources: Record<string, string> = {
  exact: "Exact source",
  reconciliation_required: "Source reconciliation required",
};
// A breach is counted by assessed interval: one condition that spans activity boundaries is several intervals.
export const assessmentText = (s: FacilitySummary) =>
  s.assessment === "breached"
    ? `${s.breaches} breached ${s.breaches === 1 ? "interval" : "intervals"}`
    : (assessments[s.assessment] ?? s.assessment);
export const planText = (code: string) => plans[code] ?? code;
export const sourceText = (code: string) => sources[code] ?? code;
const tone = (s: FacilitySummary) =>
  s.assessment === "breached"
    ? "danger"
    : s.assessment === "within_limit"
      ? "gain"
      : "neutral";

// State first: what a person scans for, then the facts that define the facility.
const facilityHeaders = [
  "Facility",
  "Assessment",
  "Closing level",
  "Fill",
  "Headroom",
  "Plan",
  "Source",
  "Measured through",
  "Inventory range",
  "Quantity",
  "Pipeline points",
  "Version",
];
const facilityKeys = [
  "label",
  "assessment",
  "closing",
  "fill",
  "headroom",
  "plan",
  "source",
  "measured",
  "range",
  "quantity",
  "points",
  "revision",
];
const basicHeaders = ["Name", "Version"],
  basicKeys = ["label", "revision"];

function chip(text: string, state: string, title?: string) {
  const n = document.createElement("span");
  n.className = "directory-state";
  n.dataset.state = state;
  n.textContent = text;
  if (title) n.title = title;
  return n;
}
function fill(summary: FacilitySummary) {
  const box = document.createElement("span");
  box.className = "directory-fill";
  const bar = document.createElement("span");
  bar.className = "directory-fill-bar";
  const level = document.createElement("i");
  // The bar only places the backend's displayed percentage; nothing is judged from it.
  level.style.width = `${Math.max(0, Math.min(100, Number(summary.fillPercent)))}%`;
  bar.append(level);
  box.append(bar, document.createTextNode(summary.closing!));
  box.title = `${summary.fillPercent}% of the inventory range`;
  return box;
}

/** A searchable, sortable table of an operating consumer's records, opened one row at a time, in place of a drop-down. */
export function mountOperationDirectory(host: HTMLElement, o: Options) {
  const toolbar = document.createElement("div"),
    table = document.createElement("div");
  toolbar.className = "directory-toolbar";
  table.className = "operation-directory";
  table.setAttribute(`data-${o.data}`, "directory");
  const create = o.create ? document.createElement("button") : undefined;
  if (create) {
    create.type = "button";
    create.className = "secondary";
    create.textContent = o.create!;
    create.setAttribute(`data-${o.data}`, "new");
    create.onclick = () => void o.choose("");
    toolbar.append(create);
  }
  host.append(toolbar, table);
  let grid: GridHandle | undefined,
    layout: GridLayout | undefined,
    filters: { query: string; columns: (string | null)[] } | undefined,
    entries: DirectoryEntry[] = [],
    drawing = 0;
  const headers = o.facility ? facilityHeaders : basicHeaders,
    keys = o.facility ? facilityKeys : basicKeys;
  const revision = (e: DirectoryEntry) =>
    e.revision === null ? "" : String(e.revision);
  let pointNames = new Map<string, string>();
  const row = (e: DirectoryEntry) => {
    if (!o.facility) return [e.label, revision(e)];
    const s = e.summary;
    if (!s)
      return [
        e.label,
        e.unavailable ? "Unavailable" : "",
        "",
        "",
        "",
        "",
        "",
        "",
        "",
        "",
        "",
        revision(e),
      ];
    return [
      e.label,
      assessmentText(s),
      s.closing ?? "",
      s.fillPercent ?? "",
      s.headroom ?? "",
      planText(s.plan),
      sourceText(s.source),
      s.measuredThrough ? displayInstant(s.measuredThrough, o.zone()) : "",
      `${s.minimum} – ${s.maximum}`,
      `${displayName(s.quantityName)} · ${friendly(s.basis)} · ${s.unit}`,
      s.pointLabels.map((p) => pointNames.get(p.value)!).join(", "),
      revision(e),
    ];
  };
  return {
    /** Draws the rows in place, keeping the page, filters and sort, with the open one marked. An id no longer listed keeps a row of its own so the open record stays named. */
    async draw(next: DirectoryEntry[], selected: string) {
      const version = ++drawing;
      entries =
        selected && !next.some((e) => e.id === selected)
          ? [
              ...next,
              {
                id: selected,
                label: "Previously selected " + o.noun,
                revision: null,
              },
            ]
          : next;
      entries = distinctChoices(
        entries.map((e) => ({
          ...e,
          value: e.id,
          label: displayName(e.label),
        })),
      );
      pointNames = new Map(
        distinctChoices(
          entries
            .flatMap((e) => e.summary?.pointLabels ?? [])
            .map((p) => ({ ...p, label: displayName(p.label) })),
        ).map((p) => [p.value, p.label]),
      );
      const rows = entries.map(row),
        { renderDataGrid, gridIdentity, emptyGridLayout } =
          await import("./data-grid.js");
      if (version !== drawing) return;
      const options: GridOptions = {
        keys,
        rowKeys: entries.map((e) => e.id),
        layout: (layout ??= emptyGridLayout()),
        onLayout: (value) => {
          layout = value;
        },
        initial: filters,
        pageSize: 50,
        // State chips stand a little taller than text, and a wide table adds a horizontal scroll bar: room for both keeps every row of a page in view.
        rowHeight: o.facility ? 40 : 35,
        onRowOpen: (index) => {
          const id = entries[index]?.id;
          return id === undefined ? false : o.choose(id);
        },
        cells: (index, column) => {
          const s = entries[index]?.summary;
          if (!o.facility) return null;
          if (!s) {
            if (column === 1 && entries[index]?.unavailable)
              return chip(
                "Unavailable",
                "neutral",
                entries[index].unavailable!,
              );
            return null;
          }
          if (column === 1)
            return chip(assessmentText(s), tone(s), s.reason ?? undefined);
          if (column === 2 && s.closing !== null && s.fillPercent !== null)
            return fill(s);
          if (column === 3 && s.fillPercent !== null)
            return document.createTextNode(`${s.fillPercent}%`);
          if (column === 5 && s.plan !== "none")
            return chip(
              planText(s.plan),
              s.plan === "chosen" ? "gain" : "warn",
            );
          if (column === 6 && s.source !== "exact")
            return chip(sourceText(s.source), "warn");
          return null;
        },
        searchText: entries.map((e) =>
          [e.summary?.reason, e.unavailable].filter(Boolean).join(" "),
        ),
      };
      const numeric = o.facility ? [2, 3, 4, 11] : [1];
      if (
        grid &&
        table.dataset.identity ===
          gridIdentity(o.key, "directory", headers, numeric, options)
      )
        grid.reconfigure(rows, options);
      else {
        grid = renderDataGrid(
          table,
          o.key,
          "directory",
          headers,
          rows,
          numeric,
          o.busy,
          options,
        );
        table.dataset.identity = gridIdentity(
          o.key,
          "directory",
          headers,
          numeric,
          options,
        );
      }
      const at = entries.findIndex((e) => e.id === selected);
      grid.selectRow(at < 0 ? null : at);
    },
    sync() {
      if (create) create.disabled = o.busy();
      grid?.syncPagination();
    },
    /** Withdraws every row, as when a read is refused or the account changes; the person's filters are kept for the next rows. */
    clear() {
      drawing++;
      filters = grid?.state() ?? filters;
      entries = [];
      grid?.destroy();
      grid = undefined;
      table.replaceChildren();
      delete table.dataset.identity;
    },
  };
}
