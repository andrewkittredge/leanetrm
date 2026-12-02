import { mountSchedulePivot } from "./schedule-pivot-view.js";
import type { SchedulePivotResult } from "./schedule-pivot-model.js";
import {
  renderDataGrid,
  emptyGridLayout,
  type GridHandle,
} from "./data-grid.js";
import {
  exactText,
  inspectionRows,
  type InspectionRow,
  type Reference,
} from "./ppa-view.js";
import { ppaSideName } from "./ppa-side-label.js";
import { deliveryMonth } from "./market-view.js";
import { evidenceText } from "./evidence-display.js";
import { contractDateEvidence } from "./payment-date.js";
import { cloneRead } from "./read-references.js";
import type { Preview } from "./ppa-contract.js";

type Binding = Preview["bindings"][number];
type Side = Binding["sides"][number];
type Part = {
  binding: Binding;
  side: Side;
  month: string;
  total: number;
  offset: number;
  key: string;
  label: string;
};
type Entry = { part: Part; row: InspectionRow; offset: number };
type Api = <T>(path: string, body: unknown, signal?: AbortSignal) => Promise<T>;
const pageRows = 128,
  shownRows = 100,
  automaticRows = 4096,
  automaticRequests = 32;
const fields = [
  "definitions",
  "reference",
  "snapshot",
  "valuationAt",
  "knownAt",
  "pendingActuals",
  "coverage",
  "implementations",
  "powerLocations",
  "quantityRevisions",
  "actuals",
  "shapes",
  "assetVersions",
  "observations",
  "clockRules",
];
// Calculation graph/session IDs include a fresh read context. Compare the stable
// source pins and model policies, and normalize only draft membership identities.
function sideProof(side: Side) {
  const r = side.receipt;
  return (
    r && {
      instrument: r.instrument,
      slot: r.slot,
      coverage: r.coverage,
      model: r.model,
      numericalPolicy: r.numericalPolicy,
      retainedScheduleManifest: r.retainedScheduleManifest,
      factors: (
        r.factors as {
          payment: Record<string, unknown>;
          factor: string;
          source: string;
        }[]
      ).map((f) => {
        const { sideId, ...payment } = f.payment;
        return { ...f, payment };
      }),
    }
  );
}
function schedules(p: Preview) {
  return (
    p.receipt.schedules as {
      side: string;
      manifest: string | null;
      generator: string | null;
    }[]
  ).map((r) => ({
    members: p.bindings.flatMap((b) =>
      b.sides
        .filter((s) => s.sideId === r.side)
        .map((s) => [b.identity, s.role, s.ordinal]),
    ),
    manifest: r.manifest,
    generator: r.generator,
  }));
}
const same = (a: unknown, b: unknown) =>
  JSON.stringify(a) === JSON.stringify(b);
const el = <K extends keyof HTMLElementTagNameMap>(tag: K, text?: string) => {
  const n = document.createElement(tag);
  if (text !== undefined) n.textContent = text;
  return n;
};

/** Existing PPA inspection, over server-declared periods. No delivery calendar or valuation is derived here. */
export function mountPpaScheduleRows(
  host: HTMLElement,
  o: {
    api: Api;
    preview: Preview;
    request: Record<string, unknown>;
    zone: () => string;
    actor: () => string;
    busy: () => boolean;
    onDenied: () => void;
    quantityLabel: (r: Reference) => string;
  },
) {
  const owner = o.actor(),
    preview = cloneRead(o.preview),
    request = cloneRead(o.request),
    draft = request.scope === "draft";
  const status = el("p"),
    all = el("button", "Read all rows"),
    retry = el("button", "Retry rows"),
    target = el("div"),
    evidence = el("pre");
  status.setAttribute("role", "status");
  all.type = retry.type = "button";
  all.className = "secondary ppa-schedule-all";
  retry.className = "secondary ppa-schedule-retry";
  evidence.className = "ppa-evidence ppa-schedule-evidence";
  evidence.hidden = true;
  target.className = "ppa-schedule-table";
  const native = el("div");
  native.append(status, all, retry, target, evidence);
  host.replaceChildren(native);
  let disposed = false,
    reading: AbortController | undefined,
    grid: GridHandle | undefined,
    error = "",
    invalid = false,
    unlimited = false,
    requests = 0,
    timer: ReturnType<typeof setTimeout> | undefined;
  let entries: Entry[] = [],
    layout = emptyGridLayout(),
    parts: Part[] = [];
  const current = () => !disposed && owner === o.actor();
  const mismatch = () =>
    Object.assign(
      Error(
        "The schedule page does not match the selected valuation. Refresh and value the trade or draft again.",
      ),
      { code: "ppa_schedule_page" },
    );
  try {
    if (
      !["draft", "trades"].includes(String(request.scope)) ||
      (request.scope === "trades" &&
        (!Array.isArray(request.selectedIds) ||
          request.selectedIds.length !== 1))
    )
      throw mismatch();
    if (
      !preview.receipt ||
      fields.some((k) => preview.receipt[k] == null) ||
      !Array.isArray(preview.receipt.schedules) ||
      !preview.bindings.length ||
      (draft && preview.bindings.length !== 1)
    )
      throw mismatch();
    preview.bindings.forEach((binding, index) =>
      binding.sides.forEach((side) => {
        if (
          !binding.identity ||
          !binding.quantity ||
          !binding.coverage ||
          !side.receipt?.model ||
          !side.receipt.numericalPolicy ||
          !Array.isArray(side.receipt.factors)
        )
          throw mismatch();
        const months = new Map<string, number>();
        for (const p of side.measures.periods) {
          if (
            !/^\d{4}-\d{2}-01$/.test(p.month) ||
            !Number.isSafeInteger(p.rows) ||
            p.rows < 0
          )
            throw mismatch();
          const count = (months.get(p.month) ?? 0) + p.rows;
          if (!Number.isSafeInteger(count)) throw mismatch();
          months.set(p.month, count);
        }
        for (const [month, total] of months)
          if (total)
            parts.push({
              binding,
              side,
              month,
              total,
              offset: 0,
              key: JSON.stringify([
                draft
                  ? [side.role, side.ordinal]
                  : [binding.bindingId, side.sideId],
                month,
              ]),
              label: "Binding " + (index + 1),
            });
      }),
    );
    if (new Set(parts.map((p) => p.key)).size !== parts.length)
      throw mismatch();
  } catch (e) {
    error = (e as Error).message;
    invalid = true;
    parts = [];
  }
  const total = () => parts.reduce((sum, p) => sum + p.total, 0),
    complete = () => parts.every((p) => p.offset === p.total);
  const held = () =>
    !unlimited &&
    (entries.length >= automaticRows || requests >= automaticRequests) &&
    !complete();
  function sync() {
    if (!current()) return;
    const busy = !!reading;
    if (busy) status.setAttribute("aria-busy", "true");
    else status.removeAttribute("aria-busy");
    all.hidden = !!error || !held();
    all.disabled = busy;
    retry.hidden = !error || invalid;
    retry.disabled = busy;
    status.textContent =
      (invalid
        ? error
        : error
          ? `${entries.length.toLocaleString("en-US")} of ${total().toLocaleString("en-US")} native rows. Incomplete · filters cover loaded rows only. ${error}`
          : "") ||
      `${entries.length.toLocaleString("en-US")} of ${total().toLocaleString("en-US")} native rows. ${complete() ? "Complete · filters cover every record." : busy ? "Loading · filters cover loaded rows only." : "Paused · filters cover loaded rows only. Choose Read all rows to continue."}`;
  }
  function draw() {
    if (!current()) return;
    const headers = [
      "Binding",
      "Side",
      "Delivery month",
      "Start",
      "End",
      "Component",
      "Exact quantity",
      "Unit",
      "Quantity state",
      "Exact price · state",
      "Gross amount",
      "PV",
      "Currency",
      "Economic class",
      "Coverage",
      "Payment date / value instant",
    ];
    const keys = [
      "binding",
      "side",
      "month",
      "start",
      "end",
      "kind",
      "quantity",
      "unit",
      "quantityState",
      "price",
      "amount",
      "pv",
      "currency",
      "economicClass",
      "coverage",
      "payment",
    ];
    const shown = inspectionRows(
      entries.map((e) => e.row),
      o.zone(),
      o.quantityLabel,
    );
    const rows = entries.map((e, i) => {
      const r = e.row,
        d = shown[i];
      return [
        e.part.label,
        ppaSideName(e.part.side.role, e.part.side.ordinal),
        e.part.month,
        r.interval.start,
        r.interval.end,
        d[2],
        exactText(r.quantity),
        r.quantitySpecification ? o.quantityLabel(r.quantitySpecification) : "",
        d[4],
        d[5],
        exactText(r.amount),
        r.presentValue ? exactText(r.presentValue) : "",
        r.currency?.code.toUpperCase() ?? "",
        d[8],
        d[9],
        d[10],
      ];
    });
    const options = {
      keys,
      rowKeys: entries.map((e) => e.part.key + "|" + e.offset),
      pageSize: shownRows,
      searchText: rows.map((r, i) =>
        [...shown[i], deliveryMonth(r[2])].join(" "),
      ),
      layout,
      onLayout: (value: typeof layout) => (layout = value),
      displayRows: rows.map((r, i) =>
        r.map((v, c) =>
          c === 2
            ? deliveryMonth(v)
            : c === 3
              ? shown[i][0]
              : c === 4
                ? shown[i][1]
                : c === 11 && !v
                  ? "Unavailable"
                  : v,
        ),
      ),
      onRowOpen: (i: number) => {
        const e = entries[i];
        evidence.textContent = evidenceText(
          contractDateEvidence({
            binding: e.part.label,
            side: ppaSideName(e.part.side.role, e.part.side.ordinal),
            month: e.part.month,
            row: e.row,
          }),
          { timeZone: o.zone() },
        );
        evidence.hidden = false;
        return true;
      },
    };
    if (grid) void grid.reconfigure(rows, options);
    else
      grid = renderDataGrid(
        target,
        "ppa-native-schedules",
        owner,
        headers,
        rows,
        [6, 10, 11],
        o.busy,
        options,
      );
  }
  const redraw = () => {
    if (!grid) draw();
    else
      timer ??= setTimeout(() => {
        timer = undefined;
        draw();
      }, 600);
  };
  function validate(p: Preview, part: Part, limit: number) {
    try {
      if (
        !p.receipt ||
        !same(p.scope, preview.scope) ||
        fields.some((key) => !same(p.receipt[key], preview.receipt[key])) ||
        !same(schedules(p), schedules(preview))
      )
        throw mismatch();
      const b = draft
        ? p.bindings[0]
        : p.bindings.find((b) => b.bindingId === part.binding.bindingId);
      if (
        !b ||
        (draft && p.bindings.length !== 1) ||
        !same(
          [b.identity, b.quantity, b.coverage],
          [part.binding.identity, part.binding.quantity, part.binding.coverage],
        ) ||
        (!draft &&
          (b.tradeId !== part.binding.tradeId ||
            b.revision !== part.binding.revision))
      )
        throw mismatch();
      const side = b.sides.find((s) =>
          draft
            ? s.role === part.side.role && s.ordinal === part.side.ordinal
            : s.sideId === part.side.sideId,
        ),
        d = p.detail;
      if (
        !side ||
        !same(sideProof(side), sideProof(part.side)) ||
        side.coefficient !== part.side.coefficient ||
        !d ||
        d.bindingId !== b.bindingId ||
        d.sideId !== side.sideId ||
        d.month !== part.month ||
        d.offset !== part.offset ||
        d.limit !== limit ||
        d.total !== part.total ||
        !Array.isArray(d.rows) ||
        d.rows.length !== Math.min(limit, part.total - part.offset) ||
        d.hasMore !== part.offset + d.rows.length < part.total ||
        d.rows.some((r) => r.sideId !== side.sideId) ||
        (draft &&
          !same(d.draftSide, {
            role: part.side.role,
            ordinal: part.side.ordinal,
          })) ||
        (!draft && d.draftSide != null)
      )
        throw mismatch();
      return d.rows;
    } catch {
      throw mismatch();
    }
  }
  async function pump() {
    if (!current() || reading || error || invalid) return;
    const controller = new AbortController();
    reading = controller;
    sync();
    try {
      while (current() && !held()) {
        const part = parts.find((p) => p.offset < p.total);
        if (!part) break;
        const limit = Math.min(
          pageRows,
          unlimited ? pageRows : automaticRows - entries.length,
        );
        const reply = await o.api<Preview>(
          "ppa/inspect",
          {
            preview: { ...request, detailMonths: [part.month] },
            bindingId: draft ? null : part.binding.bindingId,
            sideId: draft ? null : part.side.sideId,
            ...(draft
              ? {
                  draftSide: {
                    role: part.side.role,
                    ordinal: part.side.ordinal,
                  },
                }
              : {}),
            offset: part.offset,
            limit,
          },
          controller.signal,
        );
        if (!current() || reading !== controller) return;
        const rows = validate(reply, part, limit);
        requests++;
        entries.push(
          ...rows.map((row, i) => ({ part, row, offset: part.offset + i })),
        );
        part.offset += rows.length;
        redraw();
        sync();
      }
    } catch (e) {
      if (!current() || reading !== controller) return;
      const code = (e as { code?: string }).code;
      if (code === "access_denied") {
        dispose();
        o.onDenied();
        return;
      }
      if (code?.startsWith("ppa_")) {
        entries = [];
        for (const part of parts) part.offset = 0;
        grid?.destroy();
        grid = undefined;
        target.replaceChildren();
        evidence.replaceChildren();
        evidence.hidden = true;
      }
      error = e instanceof Error ? e.message : String(e);
    } finally {
      if (current() && reading === controller) {
        reading = undefined;
        if (timer) {
          clearTimeout(timer);
          timer = undefined;
        }
        draw();
        sync();
      }
    }
  }
  all.onclick = () => {
    unlimited = true;
    void pump();
  };
  retry.onclick = () => {
    error = "";
    requests = 0;
    void pump();
  };
  function dispose() {
    disposed = true;
    pivot.dispose();
    reading?.abort();
    reading = undefined;
    if (timer) clearTimeout(timer);
    grid?.destroy();
    grid = undefined;
    host.replaceChildren();
  }
  const pivot = mountSchedulePivot(host, {
    key: "ppa-schedule-pivot-" + crypto.randomUUID(),
    rows: native,
    busy: o.busy,
    current,
    dimensions: [
      ["binding", "Binding"],
      ["side", "Side"],
      ["month", "Delivery month"],
      ["quantityState", "Quantity state"],
      ["economicClass", "Economic class"],
      ["coverage", "Coverage"],
    ],
    measures: [
      ["quantity", "Quantity"],
      ["amount", "Gross amount"],
      ["presentValue", "PV"],
      ["rowCount", "Records"],
    ],
    initial: {
      groupBy: ["side", "month"],
      splitBy: ["month"],
      measures: ["quantity", "presentValue"],
    },
    read: async (spec, signal) => {
      const p = await o.api<Preview & { pivot: SchedulePivotResult }>(
        "ppa/schedules/pivot",
        { preview: { ...request, detailMonths: [] }, pivot: spec },
        signal,
      );
      if (!current()) throw Error("This schedule selection has changed.");
      if (
        !p.receipt ||
        !same(p.scope, preview.scope) ||
        fields.some((k) => !same(p.receipt[k], preview.receipt[k])) ||
        !same(schedules(p), schedules(preview)) ||
        p.bindings.length !== preview.bindings.length
      )
        throw mismatch();
      for (let i = 0; i < preview.bindings.length; i++) {
        const old = preview.bindings[i],
          b = draft
            ? p.bindings[i]
            : p.bindings.find((b) => b.bindingId === old.bindingId);
        if (
          !b ||
          !same(
            [b.identity, b.quantity, b.coverage],
            [old.identity, old.quantity, old.coverage],
          ) ||
          (!draft &&
            (b.tradeId !== old.tradeId || b.revision !== old.revision)) ||
          b.sides.length !== old.sides.length
        )
          throw mismatch();
        for (const oldSide of old.sides) {
          const side = b.sides.find((s) =>
            draft
              ? s.role === oldSide.role && s.ordinal === oldSide.ordinal
              : s.sideId === oldSide.sideId,
          );
          if (
            !side ||
            side.coefficient !== oldSide.coefficient ||
            !same(sideProof(side), sideProof(oldSide))
          )
            throw mismatch();
        }
      }
      const labels = new Map(
        p.bindings.flatMap((b, i) =>
          b.sides.map((s) => [
            "value:" + b.bindingId + ":" + s.sideId,
            (p.bindings.length > 1 ? "Binding " + (i + 1) + " · " : "") +
              ppaSideName(s.role, s.ordinal),
          ]),
        ),
      );
      return {
        ...p.pivot,
        groups: p.pivot.groups.map((g) => ({
          ...g,
          dimensions: {
            ...g.dimensions,
            ...(g.dimensions.side
              ? {
                  side: {
                    ...g.dimensions.side,
                    label:
                      labels.get(g.dimensions.side.key) ??
                      g.dimensions.side.label,
                  },
                }
              : {}),
          },
        })),
      };
    },
    onDenied: () => {
      dispose();
      o.onDenied();
    },
  });
  sync();
  if (!error) void pump();
  return { dispose };
}
