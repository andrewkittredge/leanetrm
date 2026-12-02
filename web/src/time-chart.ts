import {
  dispose,
  init,
  registerIndicator,
  type Chart,
  type DeepPartial,
  type IndicatorCreateTooltipDataSourceParams,
  type IndicatorDrawParams,
  type KLineData,
  type Styles,
} from "./vendor/klinecharts.js";
import { palette } from "./chart-view.js";
import { displayInstant, timeLabels } from "./market-view.js";
import { plotNumber } from "./plot-number.js";
// Prices over time. The backend states every value (and every overlay value); this module only places them. It computes no
// statistic and no overlay: an overlay is drawn from the series the server returned, found by instant.

export type TimePoint = { at: string; value: string | null; label?: string };
export type OverlayPoint = {
  at: string;
  value: string | null;
  reason?: string | null;
};
export type OverlaySeries = {
  code: string;
  label: string;
  parameters: Record<string, number>;
  policy: string;
  series: Record<string, OverlayPoint[]>;
};
export type OverlayCatalog = {
  policy: string;
  overlays: {
    code: string;
    label: string;
    parameters: {
      name: string;
      label: string;
      minimum: number;
      maximum: number;
    }[];
    seriesNames: string[];
  }[];
};
export type OverlayRequest = {
  code: string;
  parameters: Record<string, number>;
};
/** An overlay as a read returns it: the definition's code, parameters, policy and series, before the catalog names it. */
export type OverlayAnswer = Omit<OverlaySeries, "label">;
export type TimeChartSpec = {
  title: string;
  unit: string;
  points: TimePoint[];
  overlays: OverlaySeries[];
  zone: string;
};
export type TimeChart = { update(spec: TimeChartSpec): void; dispose(): void };
export type TimeBar = { timestamp: number; close: number | null };

const instantOf = (at: string) => {
  const time = Date.parse(at);
  if (!Number.isFinite(time))
    throw Error(`A time chart needs an instant, not "${at}".`);
  return time;
};

/** One bar per backend point, in time order. A point without a price keeps a null close, which the chart draws as a gap. */
export function timeChartData(points: TimePoint[]): TimeBar[] {
  let previous = -Infinity;
  return points.map((point) => {
    const timestamp = instantOf(point.at);
    if (timestamp <= previous)
      throw Error(
        "A time chart needs points in ascending order with one point per instant.",
      );
    previous = timestamp;
    return {
      timestamp,
      close: point.value === null ? null : plotNumber(point.value),
    };
  });
}

/** Finds the values the backend returned for an instant. It does no arithmetic and never fills a missing value. */
export function overlayLookup(
  overlay: OverlaySeries,
): (timestamp: number) => Record<string, number | undefined> {
  const named = Object.entries(overlay.series).map(([name, points]) => {
    const byInstant = new Map<number, number | undefined>();
    for (const point of points) {
      const timestamp = instantOf(point.at);
      if (byInstant.has(timestamp))
        throw Error(`The ${overlay.label} series ${name} repeats an instant.`);
      byInstant.set(
        timestamp,
        point.value === null ? undefined : plotNumber(point.value),
      );
    }
    return [name, byInstant] as const;
  });
  return (timestamp) =>
    Object.fromEntries(
      named.map(([name, byInstant]) => [name, byInstant.get(timestamp)]),
    );
}

/** The exact strings the backend stated, by instant and series name: what a tooltip shows, never a re-rounded number. */
export function exactTexts(
  series: Record<string, OverlayPoint[]>,
): (timestamp: number) => Record<string, string | undefined> {
  const named = Object.entries(series).map(
    ([name, points]) =>
      [
        name,
        new Map(points.map((p) => [instantOf(p.at), p.value] as const)),
      ] as const,
  );
  return (timestamp) =>
    Object.fromEntries(
      named.map(([name, byInstant]) => [
        name,
        byInstant.get(timestamp) ?? undefined,
      ]),
    );
}

/**
 * The x-axis tick of each point, by instant, in the chart's zone: the time of day for a series within one day, otherwise the day,
 * with its year when the series spans several years. The crosshair and the legends name each point's full instant.
 */
export function axisLabels(
  points: readonly TimePoint[],
  zone: string,
): Map<number, string> {
  const part = (options: Intl.DateTimeFormatOptions) => {
    const format = new Intl.DateTimeFormat("en", {
      ...options,
      timeZone: zone,
    });
    return (at: string) =>
      format.format(new Date(at)).replaceAll("\u202f", " ");
  };
  const day = part({ year: "numeric", month: "2-digit", day: "2-digit" }),
    year = part({ year: "numeric" });
  const label =
    new Set(points.map((p) => day(p.at))).size < 2
      ? part({ hour: "numeric", minute: "2-digit" })
      : part({
          month: "short",
          day: "numeric",
          ...(new Set(points.map((p) => year(p.at))).size > 1
            ? { year: "numeric" }
            : {}),
        });
  return new Map(points.map((p) => [instantOf(p.at), label(p.at)]));
}

const sameParameters = (
  a: Record<string, number>,
  b: Record<string, number>,
) => {
  const entries = (p: Record<string, number>) =>
    JSON.stringify(Object.entries(p).sort(([x], [y]) => (x < y ? -1 : 1)));
  return entries(a) === entries(b);
};
/**
 * The overlays a read returned (a contract's history or a delivery period), each named by its catalog definition, in the order they were asked for. A read whose overlays do not
 * answer the request exactly, under the catalog's policy and with its series, is refused; over a conflicting series it returns none.
 */
export function answeredOverlays(
  requests: readonly OverlayRequest[],
  answers: readonly OverlayAnswer[] | undefined,
  catalog: OverlayCatalog,
  conflict = false,
): OverlaySeries[] {
  if (conflict) {
    if (answers !== undefined)
      throw Error(
        "The chart overlays do not match the ones chosen. Apply them again.",
      );
    return [];
  }
  const returned = answers ?? [];
  if (
    returned.length !== requests.length ||
    returned.some(
      (answer, i) =>
        answer.code !== requests[i].code ||
        !sameParameters(answer.parameters, requests[i].parameters) ||
        answer.policy !== catalog.policy,
    )
  )
    throw Error(
      "The chart overlays do not match the ones chosen. Apply them again.",
    );
  return returned.map((answer) => {
    const definition = catalog.overlays.find((d) => d.code === answer.code);
    if (!definition)
      throw Error(
        "An overlay is not in the overlay catalog. Refresh the page.",
      );
    if (
      JSON.stringify(Object.keys(answer.series).sort()) !==
      JSON.stringify([...definition.seriesNames].sort())
    )
      throw Error(
        "The chart overlays do not match the ones chosen. Apply them again.",
      );
    return { ...answer, label: definition.label };
  });
}

/** The definition and the parameters the read sent, for example "Simple moving average · 5". */
export function overlayLegend(
  overlay: Pick<OverlaySeries, "label" | "parameters">,
) {
  const entries = Object.entries(overlay.parameters).sort(([a], [b]) =>
    a < b ? -1 : 1,
  );
  return `${overlay.label} · ${entries.length === 1 ? entries[0][1] : entries.map(([name, value]) => `${name} ${value}`).join(", ")}`;
}

const reasonText = (reason: string | null | undefined) =>
  reason === "window_incomplete"
    ? "Waiting for a complete window"
    : reason
      ? `No value (${reason.replaceAll("_", " ")})`
      : "No value";
/** The latest price and each overlay's latest value as text, exactly as the backend states them. */
export function latestValues(
  spec: Pick<TimeChartSpec, "unit" | "points" | "overlays">,
) {
  const last = spec.points.at(-1);
  return [
    {
      name: "Price",
      value: last?.value == null ? "No price" : `${last.value} ${spec.unit}`,
    },
    ...spec.overlays.flatMap((overlay) =>
      Object.entries(overlay.series).map(([series, points]) => {
        const point = points.at(-1);
        return {
          name: `${overlayLegend(overlay)} · ${series}`,
          value: point?.value == null ? reasonText(point?.reason) : point.value,
        };
      }),
    ),
  ];
}

export type OverlayMenuState = {
  requests: OverlayRequest[];
  canApply: boolean;
  problem: string | null;
};
/**
 * What the menu would send. Explicit selection includes only checked definitions; a selected definition with a missing,
 * non-integer or out-of-range parameter blocks Apply. Without a selection set, only filled definitions are requested. Nothing is defaulted.
 */
export function overlayMenuState(
  catalog: OverlayCatalog,
  entered: Record<string, Record<string, string>>,
  enabled?: ReadonlySet<string>,
): OverlayMenuState {
  const requests: OverlayRequest[] = [];
  let problem: string | null = null;
  for (const definition of catalog.overlays) {
    const texts = definition.parameters.map(
      (p) => entered[definition.code]?.[p.name] ?? "",
    );
    if (
      enabled
        ? !enabled.has(definition.code)
        : texts.every((text) => text === "")
    )
      continue;
    const parameters: Record<string, number> = {};
    definition.parameters.forEach((p, i) => {
      const value = /^\d+$/.test(texts[i]) ? Number(texts[i]) : NaN;
      if (value >= p.minimum && value <= p.maximum) parameters[p.name] = value;
      else
        problem ??= `${definition.label}: ${p.label} is a whole number from ${p.minimum} to ${p.maximum}.`;
    });
    if (Object.keys(parameters).length === definition.parameters.length)
      requests.push({ code: definition.code, parameters });
  }
  return {
    requests,
    canApply: problem === null && requests.length > 0,
    problem,
  };
}

/** The overlay menu. It collects explicit parameters only; the page sends them with the next read. */
export function overlayMenu(
  host: HTMLElement,
  catalog: OverlayCatalog,
  onApply: (requests: OverlayRequest[]) => void,
) {
  const form = document.createElement("form");
  form.className = "overlay-menu";
  const entered: Record<string, Record<string, string>> = {},
    enabled = new Set<string>();
  let busy = false,
    applied = false;
  const controls: {
    toggle: HTMLInputElement;
    inputs: HTMLInputElement[];
    code: string;
  }[] = [];
  const status = document.createElement("p");
  status.className = "fine-print";
  status.setAttribute("role", "status");
  const apply = document.createElement("button");
  apply.type = "submit";
  apply.textContent = "Apply";
  const remove = document.createElement("button");
  remove.type = "button";
  remove.className = "secondary";
  remove.textContent = "Remove overlays";
  const refresh = () => {
    const state = overlayMenuState(catalog, entered, enabled);
    apply.disabled =
      busy || state.problem !== null || (!state.requests.length && !applied);
    remove.disabled = busy;
    status.textContent =
      state.problem ??
      "Windows count observations. Values come from the server; incomplete windows remain gaps.";
    for (const { toggle, inputs, code } of controls) {
      toggle.checked = enabled.has(code);
      toggle.disabled = busy;
      for (const input of inputs) input.disabled = busy || !toggle.checked;
    }
    return state;
  };
  for (const definition of catalog.overlays) {
    const group = document.createElement("fieldset");
    const name = document.createElement("legend");
    name.textContent = definition.label;
    group.append(name);
    const choice = document.createElement("label");
    choice.className = "overlay-toggle";
    const toggle = document.createElement("input");
    toggle.type = "checkbox";
    toggle.setAttribute("aria-label", definition.label);
    toggle.addEventListener("change", () => {
      if (toggle.checked) enabled.add(definition.code);
      else enabled.delete(definition.code);
      refresh();
    });
    choice.append(toggle, document.createTextNode("Show"));
    group.append(choice);
    const inputs: HTMLInputElement[] = [];
    for (const parameter of definition.parameters) {
      const label = document.createElement("label");
      label.textContent = parameter.label;
      const input = document.createElement("input");
      input.type = "text";
      input.inputMode = "numeric";
      input.autocomplete = "off";
      input.placeholder = `${parameter.minimum}–${parameter.maximum}`;
      input.setAttribute(
        "aria-label",
        `${definition.label} ${parameter.label}`,
      );
      input.addEventListener("input", () => {
        (entered[definition.code] ??= {})[parameter.name] = input.value;
        refresh();
      });
      inputs.push(input);
      label.append(input);
      group.append(label);
    }
    controls.push({ toggle, inputs, code: definition.code });
    form.append(group);
  }
  form.addEventListener("submit", (event) => {
    event.preventDefault();
    const state = refresh();
    if (!apply.disabled) {
      applied = state.requests.length > 0;
      refresh();
      onApply(state.requests);
    }
  });
  remove.addEventListener("click", () => {
    applied = false;
    enabled.clear();
    for (const key of Object.keys(entered)) delete entered[key];
    for (const { inputs } of controls)
      for (const input of inputs) input.value = "";
    refresh();
    onApply([]);
  });
  form.append(apply, remove, status);
  host.replaceChildren(form);
  refresh();
  return {
    sync(reading: boolean) {
      busy = reading;
      refresh();
    },
  };
}

const tokenNames = [
  "--font",
  "--text",
  "--text-2",
  "--text-3",
  "--border",
  "--surface",
  "--accent",
] as const;
export type ChartTokens = Record<(typeof tokenNames)[number], string>;
/** The chart's colors, fonts and grid, from the page's CSS tokens. */
export function chartStyles(tokens: Partial<ChartTokens>): DeepPartial<Styles> {
  const token = (name: (typeof tokenNames)[number]) =>
    tokens[name] ||
    (() => {
      throw Error(`The time chart needs the ${name} token.`);
    })();
  const [font, text, text2, text3, border, surface, accent] =
    tokenNames.map(token);
  const line = { color: border },
    axis = {
      axisLine: line,
      tickLine: line,
      tickText: { color: text3, family: font },
    };
  const label = {
    color: surface,
    family: font,
    backgroundColor: text2,
    borderColor: text2,
  };
  return {
    grid: { horizontal: line, vertical: line },
    // Prices are drawn by the registered indicators below. The library's own candles are hidden because it cannot break a line at a gap.
    candle: {
      type: "area",
      area: {
        value: "unplotted",
        lineSize: 0,
        backgroundColor: "transparent",
        point: { show: false },
      },
      priceMark: { show: false },
      tooltip: { showRule: "none" },
    },
    indicator: {
      lines: [{ color: accent, size: 2, smooth: false }],
      lastValueMark: { show: false },
      tooltip: {
        title: { color: text2, family: font, showParams: false },
        legend: { color: text2, family: font },
      },
    },
    xAxis: axis,
    yAxis: axis,
    separator: { color: border },
    crosshair: {
      horizontal: { line: { color: text3 }, text: label },
      vertical: { line: { color: text3 }, text: label },
    },
    overlay: {
      line: { color: accent },
      text: { color: text, family: font },
      point: {
        color: accent,
        borderColor: surface,
        activeColor: accent,
        activeBorderColor: surface,
      },
    },
  };
}
const readTokens = (element: Element) => {
  const computed = getComputedStyle(element);
  return Object.fromEntries(
    tokenNames.map((name) => [name, computed.getPropertyValue(name).trim()]),
  ) as ChartTokens;
};

type Bar = KLineData & { price: number | null };
type Lookup = Shown & {
  lookup: (timestamp: number) => Record<string, number | undefined>;
};
type Shown = {
  colors: Record<string, string>;
  exact: (timestamp: number) => Record<string, string | undefined>;
  titles: Record<string, string>;
};
const priceIndicator = "openetrm_price",
  overlayIndicator = "openetrm_overlay";
// The hovered instant's legend rows: the exact backend strings, with no rounding, grouping or folding.
type Row = Record<string, number | null | undefined>;
const tooltipOf = ({
  chart,
  indicator,
  crosshair,
}: IndicatorCreateTooltipDataSourceParams<Row>) => {
  const shown = indicator.extendData as Shown,
    texts = shown.exact(
      crosshair.kLineData?.timestamp ?? crosshair.timestamp ?? NaN,
    );
  return {
    name: indicator.shortName,
    calcParamsText: "",
    features: [],
    legends: Object.entries(shown.titles).map(([key, title]) => ({
      title,
      value:
        texts[key] ?? chart.getStyles().indicator.tooltip.legend.defaultValue,
    })),
  };
};
/** Draw only supplied values. KLineCharts 10 drops a line with one segment; this renderer also preserves gaps at any zoom. */
export function drawServerLines({
  ctx,
  chart,
  indicator,
  xAxis,
  yAxis,
}: IndicatorDrawParams<Row, string, Shown>): boolean {
  const rows = indicator.result,
    range = chart.getVisibleRange();
  const from = Math.max(0, range.from - 1),
    to = Math.min(rows.length, range.to + 1);
  for (const [key, color] of Object.entries(indicator.extendData.colors)) {
    ctx.strokeStyle = color;
    ctx.fillStyle = color;
    ctx.lineWidth = 2;
    ctx.beginPath();
    let joined = false;
    for (let i = from; i < to; i++) {
      const value = rows[i][key];
      if (typeof value !== "number") {
        joined = false;
        continue;
      }
      const x = xAxis.convertToPixel(i),
        y = yAxis.convertToPixel(value);
      if (joined) ctx.lineTo(x, y);
      else ctx.moveTo(x, y);
      joined = true;
    }
    ctx.stroke();
    for (let i = from; i < to; i++) {
      const value = rows[i][key];
      if (
        typeof value === "number" &&
        typeof rows[i - 1]?.[key] !== "number" &&
        typeof rows[i + 1]?.[key] !== "number"
      ) {
        ctx.beginPath();
        ctx.arc(
          xAxis.convertToPixel(i),
          yAxis.convertToPixel(value),
          3,
          0,
          2 * Math.PI,
        );
        ctx.fill();
      }
    }
  }
  return true;
}
let registered = false;
function registerIndicators() {
  if (registered) return;
  registered = true;
  registerIndicator<Record<string, number | null | undefined>, string, Shown>({
    name: priceIndicator,
    figures: [{ key: "price", title: "Price: ", type: "line" }],
    calc: (bars) => bars.map((bar) => ({ price: (bar as Bar).price })),
    draw: drawServerLines,
    createTooltipDataSource: tooltipOf,
  });
  // The calc only looks values up by instant; calcParams name the series so the figures follow the definition.
  registerIndicator<Record<string, number | null | undefined>, string, Lookup>({
    name: overlayIndicator,
    calcParams: [],
    regenerateFigures: (names) =>
      names.map((name) => ({ key: name, title: `${name}: `, type: "line" })),
    calc: (bars, indicator) =>
      bars.map((bar) => indicator.extendData.lookup(bar.timestamp)),
    draw: drawServerLines,
    createTooltipDataSource: tooltipOf,
  });
}
const decimals = (points: TimePoint[]) =>
  Math.min(
    6,
    Math.max(0, ...points.map((p) => p.value?.split(".")[1]?.length ?? 0)),
  );

// The widest a bar may be drawn, so that a short history fills the chart instead of gathering at its right edge.
const widestBar = 240;
const tools = [
  { name: "horizontalStraightLine", label: "Horizontal line" },
  { name: "segment", label: "Trend line" },
  { name: "rayLine", label: "Ray" },
];

/** Draws prices over time, with drawing tools. Drawings belong to the open chart and are not saved. */
export function renderTimeChart(
  host: HTMLElement,
  spec: TimeChartSpec,
): TimeChart {
  registerIndicators();
  const toolbar = document.createElement("div");
  toolbar.className = "time-chart-tools";
  toolbar.setAttribute("role", "toolbar");
  toolbar.setAttribute("aria-label", "Drawing tools");
  const canvas = document.createElement("div");
  canvas.className = "time-chart-canvas";
  const latest = document.createElement("dl");
  latest.className = "time-chart-latest";
  const body = document.createElement("div");
  body.className = "time-chart-body";
  body.append(canvas, latest);
  const note = document.createElement("p");
  note.className = "fine-print";
  note.textContent = "Drawings are not saved.";
  host.replaceChildren(toolbar, body, note);
  const started = init(canvas, {
    timezone: spec.zone,
    styles: chartStyles(readTokens(host)),
    layout: { barSpaceLimit: { min: 1, max: widestBar } },
    // Legends show the backend's strings as they are: no digit grouping and no folding of zeros.
    thousandsSeparator: { format: (value) => String(value) },
    decimalFold: { format: (value) => String(value) },
  });
  if (!started) throw Error("The time chart could not start.");
  const chart: Chart = started;
  let bars: Bar[] = [],
    fitting = 0;
  const button = (label: string, click: () => void) => {
    const b = document.createElement("button");
    b.type = "button";
    b.className = "secondary";
    b.textContent = label;
    b.addEventListener("click", click);
    toolbar.append(b);
    return b;
  };
  const drawing = document.createElement("select");
  drawing.setAttribute("aria-label", "Drawing tool");
  for (const tool of tools) {
    const option = document.createElement("option");
    option.value = tool.name;
    option.textContent = tool.label;
    drawing.append(option);
  }
  toolbar.append(drawing);
  button("Draw", () => {
    chart.createOverlay(drawing.value);
  });
  button("Fit chart", fit);
  const noteText = document.createElement("input");
  noteText.type = "text";
  noteText.placeholder = "Note text";
  noteText.setAttribute("aria-label", "Note text");
  const addNote = button("Text", () => {
    chart.createOverlay({
      name: "simpleAnnotation",
      extendData: noteText.value,
    });
  });
  addNote.disabled = true;
  noteText.addEventListener("input", () => {
    addNote.disabled = noteText.value.trim() === "";
  });
  toolbar.insertBefore(noteText, addNote);
  button("Clear drawings", () => {
    chart.removeOverlay();
  });
  chart.setDataLoader({ getBars: ({ callback }) => callback(bars, false) });
  // Every bar in view where the width allows, with a bar's room on either side; a longer series shows its latest bars.
  function fit() {
    const width = chart.getSize("candle_pane", "main")?.width;
    if (!width || !bars.length) return;
    const space = Math.max(1, Math.min(widestBar, width / (bars.length + 1)));
    chart.setBarSpace(space);
    chart.setOffsetRightDistance(space / 2);
  }
  const resize = new ResizeObserver(() => {
    chart.resize();
  });
  resize.observe(canvas);
  function update(next: TimeChartSpec) {
    const data = timeChartData(next.points);
    const names = timeLabels(
        next.points.map((p) => p.at),
        next.zone,
      ),
      labels = new Map(data.map((bar, i) => [bar.timestamp, names[i]]));
    const ticks = axisLabels(next.points, next.zone);
    chart.setFormatter({
      formatDate: ({ timestamp, type }) =>
        type === "xAxis"
          ? (ticks.get(timestamp) ?? "")
          : (labels.get(timestamp) ??
            displayInstant(new Date(timestamp).toISOString(), next.zone)),
    });
    // The library needs numeric open, high, low and close on each bar; they are never drawn. Only `price` (null at a gap) is.
    bars = data.map((bar) => ({
      timestamp: bar.timestamp,
      open: bar.close ?? 0,
      high: bar.close ?? 0,
      low: bar.close ?? 0,
      close: bar.close ?? 0,
      price: bar.close,
    }));
    // The axis has one decimal more than the stated prices, so that ticks between them stay distinct; no stated value is rounded by it.
    chart.setSymbol({
      ticker: next.title,
      pricePrecision: Math.min(6, decimals(next.points) + 1),
      volumePrecision: 0,
    });
    chart.setPeriod({ type: "minute", span: 1 });
    chart.removeIndicator();
    chart.resetData();
    // Fitted once the chart has laid out its axis, whose width depends on the data just loaded.
    cancelAnimationFrame(fitting);
    fitting = requestAnimationFrame(fit);
    // The indicators keep the precision of the stated prices (the axis has one decimal more, above); every legend value is the exact
    // backend string (see tooltipOf).
    const accent = readTokens(host)["--accent"];
    chart.createIndicator(
      {
        name: priceIndicator,
        shortName: `${next.title} (${next.unit})`,
        precision: decimals(next.points),
        paneId: "candle_pane",
        extendData: {
          colors: { price: accent },
          exact: exactTexts({ price: next.points }),
          titles: { price: "Price: " },
        },
        figures: [
          {
            key: "price",
            title: "Price: ",
            type: "line",
            styles: () => ({ color: accent }),
          },
        ],
      },
      true,
    );
    let color = 0;
    for (const overlay of next.overlays) {
      const series = Object.keys(overlay.series),
        colors = series.map(
          () => palette[1 + (color++ % (palette.length - 1))],
        );
      chart.createIndicator(
        {
          name: overlayIndicator,
          shortName: overlayLegend(overlay),
          calcParams: series,
          precision: decimals(next.points),
          paneId: "candle_pane",
          extendData: {
            colors: Object.fromEntries(
              series.map((name, i) => [name, colors[i]]),
            ),
            lookup: overlayLookup(overlay),
            exact: exactTexts(overlay.series),
            titles: Object.fromEntries(
              series.map((name) => [name, `${name}: `]),
            ),
          },
          figures: series.map((name, i) => ({
            key: name,
            title: `${name}: `,
            type: "line",
            styles: () => ({ color: colors[i] }),
          })),
        },
        true,
      );
    }
    latest.replaceChildren(
      ...latestValues(next).flatMap((row) => {
        const term = document.createElement("dt"),
          value = document.createElement("dd");
        term.textContent = row.name;
        value.textContent = row.value;
        return [term, value];
      }),
    );
  }
  update(spec);
  return {
    update,
    dispose() {
      cancelAnimationFrame(fitting);
      resize.disconnect();
      dispose(canvas);
      host.replaceChildren();
    },
  };
}
