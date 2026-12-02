import { createPivotBuilder } from "./pivot-builder.js";
import { gridIdentity, renderDataGrid, type GridHandle } from "./data-grid.js";

type Choice = readonly [string, string];
// note: a line of the consumer's own under the toolbar, such as why one of its actions is not offered.
// body: the consumer's own content under the toolbar, such as panes, and rows: where in it the rows' title and table are drawn; their
// table takes the height `rows` gives it.
// rowGroups: how trade rows can be grouped; the Group by control, in the toolbar, also offers None, an empty value.
// lens: a control of the consumer's own in the toolbar, such as a choice of what the rows show.
type WorkspaceOptions = {
  key: string;
  rowMode: string;
  rowLabel: string;
  dimensions: readonly Choice[];
  measures: readonly Choice[];
  scopes: readonly Choice[];
  actions: readonly Choice[];
  pivotHelp: string;
  onApply: () => void;
  onScope: () => void;
  note?: HTMLElement;
  body: HTMLElement;
  rows: HTMLElement;
  rowGroups?: readonly Choice[];
  lens?: HTMLElement;
};

/** Shared presentation shell. Consumers supply authorized rows and server pivot operations. */
export function createTableWorkspace(
  host: HTMLElement,
  options: WorkspaceOptions,
) {
  if (!/^[a-z][a-z0-9-]*$/.test(options.key)) throw Error("Invalid table key.");
  const node = <K extends keyof HTMLElementTagNameMap>(
    tag: K,
    text?: string,
    id?: string,
  ) => {
    const result = document.createElement(tag);
    if (text !== undefined) result.textContent = text;
    if (id) result.id = options.key + "-" + id;
    return result;
  };
  const button = (label: string, id: string) => {
    const result = node("button", label, id);
    result.type = "button";
    result.className = "secondary";
    return result;
  };
  function icon(path: string) {
    const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
    svg.setAttribute("viewBox", "0 0 24 24");
    svg.setAttribute("aria-hidden", "true");
    const shape = document.createElementNS(svg.namespaceURI, "path");
    shape.setAttribute("d", path);
    svg.append(shape);
    return svg;
  }
  const icons: Record<string, string> = {
    settings: "M5 3h12l3 3v15H4V3h1m3 0v6h8V3M8 21v-8h8v8",
    columns: "M3 4h18v16H3zM9 4v16m6-16v16",
    scope: "M4 5h16M7 12h10m-7 7h4",
    pivot: "M4 4h16v16H4zM4 10h16M10 4v16m0-6h10",
    "chart-settings": "M4 3v17h17M8 16v-5m5 5V7m5 9V4",
  };
  const shell = node("section");
  shell.className = "table-workspace";
  shell.setAttribute("aria-label", options.rowLabel);
  const toolbar = node("div");
  toolbar.className = "table-workspace-toolbar";
  const saved = node("select", undefined, "saved");
  saved.setAttribute("aria-label", "Saved table view");
  saved.append(new Option("Current view · not saved", ""));
  toolbar.append(saved);
  const menus: HTMLDetailsElement[] = [];
  function menu(title: string, id: string) {
    const details = node("details", undefined, id),
      summary = node("summary", title),
      panel = node("div");
    if (icons[id]) summary.prepend(icon(icons[id]));
    panel.className = "table-menu-panel";
    details.className = "table-menu";
    details.append(summary, panel);
    toolbar.append(details);
    menus.push(details);
    details.addEventListener("toggle", () => {
      if (details.open)
        for (const other of menus) if (other !== details) other.open = false;
    });
    return panel;
  }
  function labeled(parent: HTMLElement, label: string, control: HTMLElement) {
    const wrap = node("div"),
      caption = node("label", label);
    if (control.id) caption.htmlFor = control.id;
    wrap.append(caption, control);
    parent.append(wrap);
  }
  const savePanel = menu("Save view", "settings"),
    name = node("input", undefined, "name");
  name.maxLength = 60;
  name.placeholder = "Name this view";
  labeled(savePanel, "View name", name);
  const sidebar = node("input", undefined, "sidebar");
  sidebar.type = "checkbox";
  const sidebarChoice = node("label");
  sidebarChoice.className = "table-menu-check";
  sidebarChoice.append(sidebar, " Pin to sidebar");
  savePanel.append(sidebarChoice);
  const saveActions = node("div");
  saveActions.className = "table-menu-actions";
  saveActions.append(
    button("Save view", "save"),
    button("Delete view", "delete"),
    button("Reload views", "views-reload"),
    button("Reset layout", "reset-layout"),
  );
  savePanel.append(saveActions);
  const note = node(
    "p",
    "Save your filters and layout as a named view. Pin it for one-click access from the sidebar. Dates and market inputs are selected separately.",
    "view-note",
  );
  note.className = "field-help";
  savePanel.append(note);
  const columnsPanel = menu("Columns", "columns"),
    columnChoices = node("div", undefined, "column-choices");
  columnChoices.className = "table-field-choices";
  columnsPanel.append(columnChoices);
  const columnNote = node(
    "p",
    "Filters on hidden columns stay active. Pivot units and currencies stay visible.",
  );
  columnNote.className = "field-help";
  columnsPanel.append(columnNote);
  const scopePanel = menu("Book / portfolio", "scope");
  for (const [key, label] of options.scopes) {
    const select = node("select", undefined, key);
    select.multiple = true;
    select.size = 4;
    labeled(scopePanel, label + " · none selected means all", select);
  }
  const scopeHelp = node(
    "p",
    "Choose portfolios to narrow the available books. No selection includes all readable books in that scope.",
  );
  scopeHelp.className = "field-help";
  scopePanel.append(scopeHelp);
  const scopeApply = button("Apply filters", "scope-apply");
  scopeApply.onclick = () => {
    options.onScope();
  };
  scopePanel.append(scopeApply);
  const pivotPanel = menu("Pivot", "pivot");
  const mode = node("select", undefined, "mode");
  mode.append(
    new Option(options.rowLabel, options.rowMode),
    new Option("Pivot table", "pivot"),
  );
  labeled(pivotPanel, "Display", mode);
  const builder = createPivotBuilder(pivotPanel, {
    key: options.key,
    dimensions: options.dimensions,
    measures: options.measures,
    help: options.pivotHelp,
  });
  builder.fields.hidden = true;
  const apply = button("Apply view", "apply");
  apply.onclick = () => options.onApply();
  pivotPanel.append(apply);
  const chartPanel = menu("Charts", "chart-settings"),
    show = node("input", undefined, "show-chart");
  show.type = "checkbox";
  labeled(chartPanel, "Show visual analysis", show);
  const chartMeasure = node("select", undefined, "chart-measure");
  chartMeasure.append(
    ...options.measures.map(([key, label]) => new Option(label, key)),
  );
  labeled(chartPanel, "Measure", chartMeasure);
  const chartKind = node("select", undefined, "chart-kind");
  chartKind.append(
    new Option("Grouped bars", "bar"),
    new Option("Line plot", "line"),
    new Option("Heatmap", "heatmap"),
  );
  labeled(chartPanel, "Plot style", chartKind);
  const chartHelp = node(
    "p",
    "Charts follow the selected pivot axes. Trade rows show dated contracts by book and market. Units and currencies have separate panels; table row filters do not change the chart.",
  );
  chartHelp.className = "field-help";
  chartPanel.append(chartHelp);
  const chartApply = button("Apply chart", "chart-apply");
  chartApply.onclick = () => options.onApply();
  chartPanel.append(chartApply);
  // The toolbar's own row of what the rows show: the lens, their grouping, and the grid's search and row count, then the actions.
  // Grouping and the search keep to one line, which wraps as one.
  if (options.lens) toolbar.append(options.lens);
  const rowControls = node("div");
  rowControls.className = "table-workspace-rows";
  toolbar.append(rowControls);
  if (options.rowGroups) {
    const wrap = node("label", undefined, "row-group-control"),
      caption = node("span", "Group by"),
      select = node("select", undefined, "row-group");
    wrap.className = "table-group-by";
    select.append(
      ...options.rowGroups.map(([key, label]) => new Option(label, key)),
      new Option("None", ""),
    );
    wrap.append(caption, select);
    rowControls.append(wrap);
  }
  const filters = node("div", undefined, "filters");
  filters.className = "table-workspace-filters";
  rowControls.append(filters);
  const actions = node("div");
  actions.className = "table-workspace-actions";
  for (const [id, label] of options.actions) actions.append(button(label, id));
  toolbar.append(actions);
  // One line above the rows: what they are, and the pivot's axes.
  const heading = node("div");
  heading.className = "table-workspace-heading";
  const title = node("h3", options.rowLabel, "table-title");
  title.className = "table-workspace-title";
  heading.append(title);
  const definition = node("div", undefined, "definition");
  definition.className = "table-view-definition";
  definition.hidden = true;
  const content = node("div", undefined, "rows");
  content.className = "table-wrap";
  options.rows.prepend(heading, definition, content);
  const stage = node("div");
  stage.className = "table-workspace-stage";
  stage.append(options.body);
  shell.append(toolbar, ...(options.note ? [options.note] : []), stage);
  host.replaceChildren(shell);
  shell.addEventListener("keydown", (event) => {
    if (event.key === "Escape") {
      const open = menus.find((m) => m.open);
      if (open) {
        open.open = false;
        open.querySelector("summary")?.focus();
      }
    }
  });
  function fillChoices(
    target: HTMLElement,
    choices: readonly Choice[],
    selected: string[],
    change: (values: string[]) => void,
    required: string[] = [],
  ) {
    const order = [...choices].sort(([a], [b]) => {
      const ai = selected.indexOf(a),
        bi = selected.indexOf(b);
      return (ai < 0 ? choices.length : ai) - (bi < 0 ? choices.length : bi);
    });
    target.replaceChildren(
      ...order.map(([key, label]) => {
        const row = node("label"),
          input = node("input");
        input.type = "checkbox";
        input.value = key;
        input.checked = selected.includes(key) || required.includes(key);
        input.disabled = required.includes(key);
        row.title = label;
        input.onchange = () =>
          change(
            Array.from(
              target.querySelectorAll<HTMLInputElement>("input:checked"),
              (n) => n.value,
            ),
          );
        row.append(input, document.createTextNode(label));
        return row;
      }),
    );
  }
  const setPivot = builder.set;
  type GridArguments =
    Parameters<typeof renderDataGrid> extends [HTMLElement, ...infer Rest]
      ? Rest
      : never;
  // The grid on screen, and what it was built for (gridIdentity).
  let grid: GridHandle | undefined,
    identity = "";
  // Builds the grid afresh: for its first rows, or rows of another kind, such as a pivot's in place of trade rows.
  function render(
    ...[key, scope, headers, rows, numeric, isBusy, gridOptions]: GridArguments
  ) {
    grid?.destroy();
    const built = { ...gridOptions, toolbarHost: filters, fill: true };
    grid = renderDataGrid(
      content,
      key,
      scope,
      headers,
      rows,
      numeric,
      isBusy,
      built,
    );
    identity = gridIdentity(key, scope, headers, numeric, built);
    return grid;
  }
  return {
    clear() {
      grid?.destroy();
      grid = undefined;
      identity = "";
      content.replaceChildren();
      definition.replaceChildren();
      definition.hidden = true;
    },
    describe(axes: { label: string; values: string[] }[]) {
      definition.replaceChildren(
        ...axes.map((axis) => {
          const group = node("div"),
            label = node("span", axis.label);
          group.append(
            label,
            ...(axis.values.length ? axis.values : ["None"]).map((value) =>
              node("strong", value),
            ),
          );
          return group;
        }),
      );
      definition.hidden = !axes.length;
    },
    busy(value: boolean) {
      content.inert = value;
    },
    /**
     * Changes the grid on screen in place when it was built for the same key, scope and columns, so the person keeps their place in it;
     * otherwise builds it afresh.
     */
    update(
      ...[
        key,
        scope,
        headers,
        rows,
        numeric,
        isBusy,
        gridOptions,
      ]: GridArguments
    ) {
      const next = { ...gridOptions, toolbarHost: filters, fill: true };
      if (
        !grid ||
        gridIdentity(key, scope, headers, numeric, next) !== identity
      )
        return render(key, scope, headers, rows, numeric, isBusy, gridOptions);
      void grid.reconfigure(rows, next);
      return grid;
    },
    /** Marks the rows on screen as no longer stating the current read, with the reason, or clears the mark (null). */
    stale(reason: string | null) {
      grid?.markStale(reason);
    },
    columns(
      choices: readonly Choice[],
      selected: string[],
      change: (values: string[]) => void,
      required: string[] = [],
    ) {
      fillChoices(columnChoices, choices, selected, change, required);
    },
    pivot: setPivot,
    closeMenus() {
      for (const menu of menus) menu.open = false;
    },
  };
}
