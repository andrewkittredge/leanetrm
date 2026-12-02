export type PivotChoice = readonly [string, string];
export type PivotAxes = {
  groupBy: string[];
  splitBy: string[];
  measures: string[];
};

/** Shared row/column field arrangement for the Blotter and schedule tables. No aggregation. */
export function createPivotBuilder(
  parent: HTMLElement,
  o: {
    key: string;
    dimensions: readonly PivotChoice[];
    measures: readonly PivotChoice[];
    help: string;
  },
) {
  const el = <K extends keyof HTMLElementTagNameMap>(tag: K, text?: string) => {
    const n = document.createElement(tag);
    if (text) n.textContent = text;
    return n;
  };
  const heading = el("div");
  heading.className = "pivot-builder-heading";
  const intro = el("div");
  intro.append(
    el("strong", "Build a pivot"),
    el(
      "p",
      "Arrange your rows, columns and values. Drag dimensions between axes or use the arrow controls.",
    ),
  );
  const swap = el("button", "Swap rows and columns");
  swap.type = "button";
  swap.id = o.key + "-swap-axes";
  swap.className = "text-button";
  heading.append(intro, swap);
  const fields = el("div");
  fields.id = o.key + "-pivot-fields";
  fields.className = "pivot-builder";
  function axis(id: string, label: string) {
    const fieldset = el("fieldset"),
      list = el("div");
    list.id = o.key + "-" + id;
    list.className = "table-field-choices";
    fieldset.append(el("legend", label), list);
    fields.append(fieldset);
    return list;
  }
  const rows = axis("dimensions", "Rows"),
    columns = axis("split-dimensions", "Columns"),
    measures = axis("measures", "Measures");
  const rules = el("details");
  rules.className = "pivot-calculation-help";
  rules.append(el("summary", "Units and calculation rules"), el("p", o.help));
  fields.append(rules);
  parent.append(heading, fields);
  const selected = (host: HTMLElement) =>
    Array.from(
      host.querySelectorAll<HTMLInputElement>("input:checked"),
      (n) => n.value,
    );
  function move(key: string, destination: HTMLElement, before?: HTMLElement) {
    for (const list of [rows, columns]) {
      const input = Array.from(
        list.querySelectorAll<HTMLInputElement>("input"),
      ).find((n) => n.value === key)!;
      input.checked = list === destination;
      if (list === destination) {
        destination.insertBefore(input.parentElement!, before ?? null);
        input.focus();
      }
    }
  }
  function fill(
    target: HTMLElement,
    choices: readonly PivotChoice[],
    chosen: string[],
  ) {
    const axis =
      target === rows ? "rows" : target === columns ? "columns" : undefined;
    const order = [...choices].sort(([a], [b]) => {
      const ai = chosen.indexOf(a),
        bi = chosen.indexOf(b);
      return (ai < 0 ? choices.length : ai) - (bi < 0 ? choices.length : bi);
    });
    target.replaceChildren(
      ...order.map(([key, label]) => {
        const row = el("label"),
          input = el("input");
        input.type = "checkbox";
        input.value = key;
        input.checked = chosen.includes(key);
        row.title = label;
        input.onchange = () => {
          if (axis && input.checked) {
            const other = target === rows ? columns : rows;
            const match = Array.from(
              other.querySelectorAll<HTMLInputElement>("input"),
            ).find((n) => n.value === key);
            if (match) match.checked = false;
          }
        };
        row.append(input, document.createTextNode(label));
        if (axis) {
          row.draggable = true;
          row.dataset.field = key;
          row.ondragstart = (e) => {
            e.dataTransfer?.setData("text/plain", key);
            row.classList.add("dragging");
          };
          row.ondragend = () => row.classList.remove("dragging");
          const transfer = el("button", axis === "rows" ? "→" : "←");
          transfer.type = "button";
          transfer.id = o.key + "-move-" + axis + "-" + key;
          transfer.className = "pivot-move";
          transfer.setAttribute(
            "aria-label",
            "Move " + label + " to " + (axis === "rows" ? "columns" : "rows"),
          );
          transfer.onclick = (e) => {
            e.preventDefault();
            move(key, target === rows ? columns : rows);
          };
          row.append(transfer);
        }
        return row;
      }),
    );
    if (axis) {
      target.ondragover = (e) => e.preventDefault();
      target.ondrop = (e) => {
        e.preventDefault();
        const key = e.dataTransfer?.getData("text/plain");
        if (key && o.dimensions.some((d) => d[0] === key)) {
          const before = (e.target as HTMLElement).closest<HTMLElement>(
            "label",
          );
          move(
            key,
            target,
            before?.parentElement === target ? before : undefined,
          );
        }
      };
    }
  }
  function set(
    groupBy: string[],
    selectedMeasures: string[],
    splitBy: string[] = [],
  ) {
    fill(
      rows,
      o.dimensions,
      groupBy.filter((d) => !splitBy.includes(d)),
    );
    fill(columns, o.dimensions, splitBy);
    fill(measures, o.measures, selectedMeasures);
  }
  const get = (): PivotAxes => ({
    groupBy: [...selected(rows), ...selected(columns)],
    splitBy: selected(columns),
    measures: selected(measures),
  });
  swap.onclick = () => {
    const r = selected(rows),
      c = selected(columns);
    set([...c, ...r], selected(measures), r);
  };
  set([], []);
  return { set, get, fields };
}
