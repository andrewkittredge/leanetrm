import { referenceName, distinctChoices } from "./market-view.js";
import {
  operatingParameterFields,
  type StructuredPowerVersion,
} from "./structured-power-model.js";
import { userTime } from "./user-time-display.js";

type Choice = { code: string; label: string };
export type FacilityLabels = {
  locations: Choice[];
  clocks: Choice[];
  kinds: Choice[];
};
export const facilityVersionKey = (value: StructuredPowerVersion) =>
  `${value.id}/${value.version}`;
const named = (choices: Choice[], code: string) =>
  referenceName(choices.find((x) => x.code === code)?.label, code);
export function facilityDirectoryRows(
  versions: StructuredPowerVersion[],
  catalog: FacilityLabels,
) {
  const names = distinctChoices(
    versions.map((v) => ({
      value: v.id,
      label: named(catalog.locations, v.terms.facilityCode),
    })),
  );
  return versions.map((v, i) => [
    names[i].label,
    named(catalog.kinds, v.terms.kind),
    String(v.version),
    v.effectiveFrom,
    v.effectiveTo,
    named(catalog.clocks, v.terms.clockCode),
    String(v.terms.intervalMinutes),
  ]);
}

/** A schematic of saved parameters, never an estimate of dispatch, live state or availability. */
export function renderOperatingFacilityInsight(
  host: HTMLElement,
  value: StructuredPowerVersion | undefined,
  catalog: FacilityLabels | undefined,
  zone: string,
) {
  host.replaceChildren();
  host.hidden = !value || !catalog;
  if (!value || !catalog) return;
  const el = <K extends keyof HTMLElementTagNameMap>(tag: K, text?: string) => {
    const node = document.createElement(tag);
    if (text !== undefined) node.textContent = text;
    return node;
  };
  const t = value.terms,
    parameters = t[t.kind] ?? {},
    fields = operatingParameterFields(t.kind);
  const text = (key: string) => {
    const v = parameters[key],
      field = fields.find((x) => x.key === key);
    return v == null
      ? "Not supplied"
      : (field?.choices?.find(([code]) => code === v)?.[1] ?? String(v));
  };
  const header = el("header");
  header.append(
    el("p", "SAVED FACILITY · " + named(catalog.kinds, t.kind)),
    el("h3", named(catalog.locations, t.facilityCode)),
    el(
      "p",
      `Version ${value.version} · ${t.intervalMinutes} minute intervals · ${named(catalog.clocks, t.clockCode)}`,
    ),
  );
  host.append(header);
  const dates = el("p");
  dates.append(
    "Effective ",
    userTime(value.effectiveFrom, zone),
    " to ",
    userTime(value.effectiveTo, zone),
    " · end exclusive",
  );
  host.append(dates);
  const layout = el("div");
  layout.className = "operating-insight-layout";
  host.append(layout);
  const figure = el("figure"),
    svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
  svg.setAttribute("viewBox", "0 0 660 200");
  svg.setAttribute("role", "img");
  const labels = {
    battery: ["Grid charging", "Stored energy", "Grid discharge"],
    thermal: ["Fuel input", "Thermal generation", "Power output"],
    solar: ["Production", "Solar output right", "Delivery quantity"],
  }[t.kind];
  const details = {
    battery: [
      text("maximumChargeMw") + " MW",
      text("minimumStoredMwh") + " – " + text("maximumStoredMwh") + " MWh",
      text("maximumDischargeMw") + " MW",
    ],
    thermal: [
      "Heat rate " + text("consumptionHeatRate"),
      "Saved operating limits",
      text("minimumOutputMw") + " – " + text("maximumOutputMw") + " MW",
    ],
    solar: ["Supplied forecast", text("stage"), "Explicit entitlement"],
  }[t.kind];
  svg.setAttribute(
    "aria-label",
    labels.map((l, i) => l + ": " + details[i]).join(" → "),
  );
  const shape = (tag: string, attrs: Record<string, string>, text?: string) => {
    const node = document.createElementNS(svg.namespaceURI, tag);
    for (const [key, value] of Object.entries(attrs))
      node.setAttribute(key, value);
    if (text !== undefined) node.textContent = text;
    svg.append(node);
  };
  for (let i = 0; i < 3; i++) {
    const x = 10 + i * 225;
    shape("rect", {
      x: String(x),
      y: "35",
      width: "190",
      height: "125",
      rx: "16",
      class: "operating-flow-node",
    });
    shape(
      "text",
      {
        x: String(x + 95),
        y: "83",
        "text-anchor": "middle",
        class: "operating-flow-label",
      },
      labels[i],
    );
    shape(
      "text",
      {
        x: String(x + 95),
        y: "115",
        "text-anchor": "middle",
        class: "operating-flow-value",
      },
      details[i],
    );
    if (i < 2)
      shape("path", {
        d: `M ${x + 195} 95 h 22 m -7 -6 l 7 6 -7 6`,
        class: "operating-flow-arrow",
      });
  }
  figure.append(
    svg,
    el(
      "figcaption",
      "Physical relationship schematic. Saved limits, not live telemetry or a dispatch instruction.",
    ),
  );
  layout.append(figure);
  const facts = el("div");
  facts.className = "operating-insight-facts";
  facts.append(el("h4", "Saved operating limits"));
  const keys = {
    battery: [
      "maximumChargeMw",
      "maximumDischargeMw",
      "minimumStoredMwh",
      "maximumStoredMwh",
    ],
    thermal: [
      "minimumOutputMw",
      "maximumOutputMw",
      "rampUpMwPerHour",
      "rampDownMwPerHour",
    ],
    solar: ["stage"],
  }[t.kind];
  const tiles = el("dl");
  tiles.className = "operating-limit-tiles";
  for (const key of keys) {
    const tile = el("div");
    tile.append(
      el("dt", fields.find((f) => f.key === key)!.label),
      el("dd", text(key)),
    );
    tiles.append(tile);
  }
  facts.append(tiles);
  layout.append(facts);
  const guidance = {
    battery:
      "A supplied plan needs opening stored energy, charge/discharge instructions and terminal bounds. Efficiencies and throughput policy are checked by the backend.",
    thermal:
      "A supplied plan needs opening commitment, elapsed time, output and availability. The backend checks starts, ramps, minimum up/down times and fuel quantities.",
    solar:
      "A supplied plan needs production, entitlement and delivery/payment choices. Saved measurement stage alone does not establish installed capacity, actual generation or certificate inventory.",
  }[t.kind];
  const note = el("p", guidance);
  note.className = "field-help";
  host.append(note);
  const disclosure = el("details");
  disclosure.append(el("summary", "All saved parameters"));
  const table = el("table");
  table.className = "operating-parameter-table";
  const head = el("thead"),
    hr = el("tr");
  hr.append(el("th", "Parameter"), el("th", "Saved value"));
  head.append(hr);
  const body = el("tbody");
  for (const field of fields) {
    const row = el("tr");
    row.append(el("th", field.label), el("td", text(field.key)));
    body.append(row);
  }
  table.append(head, body);
  disclosure.append(table);
  host.append(disclosure);
}
