import {
  createPivotBuilder,
  type PivotChoice,
  type PivotAxes,
} from "./pivot-builder.js";
import {
  renderDataGrid,
  emptyGridLayout,
  type GridHandle,
} from "./data-grid.js";
import {
  schedulePivotTable,
  type SchedulePivotSpec,
  type SchedulePivotResult,
} from "./schedule-pivot-model.js";
export type SchedulePivotHandle = ReturnType<typeof mountSchedulePivot>;
export function mountSchedulePivot(
  host: HTMLElement,
  o: {
    key: string;
    scopeLabel?: string;
    rows: HTMLElement;
    dimensions: readonly PivotChoice[];
    measures: readonly PivotChoice[];
    initial: PivotAxes;
    read: (
      spec: SchedulePivotSpec,
      signal: AbortSignal,
    ) => Promise<SchedulePivotResult>;
    onDenied: () => void;
    busy?: () => boolean;
    current?: () => boolean;
    fill?: boolean;
    onRows?: () => void;
  },
) {
  const root = document.createElement("section");
  root.className = "schedule-pivot";
  const menu = document.createElement("details");
  menu.className = "table-menu schedule-pivot-menu";
  const title = document.createElement("summary");
  title.textContent = "Pivot";
  const panel = document.createElement("div");
  panel.className = "table-menu-panel";
  menu.append(title, panel);
  const builder = createPivotBuilder(panel, {
    key: o.key,
    dimensions: o.dimensions,
    measures: o.measures,
    help: "Totals cover the complete selected schedule, including unread pages and unopened months. Components, exact quantity units and currencies remain separate. Missing values stay unavailable. Table filters hide result groups; they do not change the totals.",
  });
  builder.set(o.initial.groupBy, o.initial.measures, o.initial.splitBy);
  const apply = document.createElement("button");
  apply.textContent = "Apply pivot";
  apply.type = "button";
  apply.className = "schedule-pivot-apply";
  panel.append(apply);
  const back = document.createElement("button");
  back.textContent = "Show schedule rows";
  back.type = "button";
  back.className = "secondary schedule-pivot-back";
  back.hidden = true;
  const status = document.createElement("p");
  status.className = "schedule-pivot-status";
  status.hidden = true;
  const target = document.createElement("div");
  target.className = "schedule-pivot-table";
  target.hidden = true;
  root.append(menu, back, status, target);
  host.prepend(root);
  let controller: AbortController | undefined,
    grid: GridHandle | undefined,
    disposed = false;
  function stop() {
    controller?.abort();
    controller = undefined;
    grid?.destroy();
    grid = undefined;
    target.replaceChildren();
    status.removeAttribute("aria-busy");
  }
  function rows() {
    stop();
    root.classList.remove("active");
    o.rows.hidden = false;
    back.hidden = status.hidden = target.hidden = true;
    status.removeAttribute("role");
    apply.disabled = false;
    menu.open = false;
    o.onRows?.();
  }
  apply.onclick = () => {
    if (disposed || o.current?.() === false || o.busy?.()) return;
    stop();
    const axes = builder.get();
    status.hidden = false;
    status.setAttribute("role", "status");
    if (
      !axes.groupBy.some((d) => !axes.splitBy.includes(d)) ||
      !axes.measures.length
    ) {
      status.textContent = "Choose at least one row dimension and one measure.";
      return;
    }
    const spec: SchedulePivotSpec = {
        convention: "schedule_row_totals_v1",
        groupBy: axes.groupBy,
        measures: axes.measures,
      },
      mine = (controller = new AbortController());
    o.rows.hidden = true;
    root.classList.add("active");
    target.hidden = false;
    back.hidden = false;
    menu.open = false;
    apply.disabled = true;
    status.textContent = "Reading the complete schedule for this pivot…";
    status.setAttribute("aria-busy", "true");
    void (async () => {
      try {
        const result = await o.read(spec, mine.signal);
        if (disposed || controller !== mine || o.current?.() === false) return;
        if (JSON.stringify(result.spec) !== JSON.stringify(spec))
          throw Error(
            "The pivot response does not match the selected dimensions and measures.",
          );
        const table = schedulePivotTable(result, axes.splitBy, [
          ...o.dimensions,
          ...o.measures,
        ]);
        grid = renderDataGrid(
          target,
          o.key + "-table",
          JSON.stringify(spec),
          table.headers,
          table.rows,
          table.numeric,
          o.busy ?? (() => false),
          {
            keys: table.keys,
            rowKeys: table.rowKeys,
            displayRows: table.displayRows,
            columnGroups: table.columnGroups,
            pageSize: 100,
            layout: emptyGridLayout(),
            onLayout() {},
            fill: o.fill,
          },
        );
        status.textContent = `${result.rows.toLocaleString("en-US")} source records · ${result.groups.length.toLocaleString("en-US")} groups · Complete ${o.scopeLabel ?? "schedule"}. Filters affect displayed groups only.`;
      } catch (error) {
        if (disposed || controller !== mine || o.current?.() === false) return;
        if (
          [
            "access_denied",
            "position_unavailable",
            "position_revision",
            "position_facts",
            "side_schedule_missing",
          ].includes((error as { code?: string }).code ?? "")
        ) {
          stop();
          o.onDenied();
          return;
        }
        status.textContent =
          error instanceof Error ? error.message : String(error);
      } finally {
        if (controller === mine) {
          controller = undefined;
          apply.disabled = false;
          status.removeAttribute("aria-busy");
        }
      }
    })();
  };
  back.onclick = rows;
  return {
    dispose() {
      disposed = true;
      stop();
      root.remove();
    },
    active: () => root.classList.contains("active"),
  };
}
