import type { ContractDisplay } from "./contract-display.js";
export type Row = Record<string, string | number | null>;
export type ReferenceRevision = { catalogId: string; revisionId: string };
export type ReferenceSource = {
  referenceRevision: ReferenceRevision;
  definitionRevisionId: string;
};
export type ReferenceDisplay = {
  sourceRevision: ReferenceRevision;
  displayRevision: ReferenceRevision;
  version: number;
  references: Record<string, Row[]>;
};
export type Frame = {
  id: string;
  name: string;
  at: string;
  businessDate: string;
  originCloseId?: string | null;
  observationIds: string[];
  curveContracts: Record<string, string[]>;
};
export type Workspace = {
  referenceSources?: Record<string, ReferenceSource>;
  futuresConvention: string;
  curveNames?: { code: string; name: string }[] | null;
  powerCurveCodes: string[];
  unitCatalogError?: string | null;
  unitCatalog?: { revision: unknown; references: Record<string, Row[]> };
  referenceDisplay?: ReferenceDisplay | null;
  unitReferenceDisplay?: ReferenceDisplay | null;
  profile: string;
  example: { at: string; curve: string } | null;
  definitions: Record<string, Row[]>;
  references: Record<string, Row[]>;
  referenceScope?: "definition_closure" | "all_visible";
  observationScope?: "on_demand";
  observations: Row[];
  frames: FrameSummary[];
  initialFrameIds: string[];
};
import type { PricingNode } from "./pricing-view.js";
import type { FrameSummary } from "./market-navigation.js";

export type Point = {
  priceTick?: string;
  contractId?: string;
  futureOpenForBooking?: boolean;
  seriesId?: string;
  maturity?: string;
  deliveryFrom?: string;
  deliveryTo?: string;
  expiry?: string;
  value: string;
  quote?: string;
  lineage: string[];
  discountFactor?: string;
  displayDiscountFactor?: string;
  label?: string;
  mark?: string;
  actualDays?: number;
};
export type CurveFront = {
  contractId: string;
  deliveryFrom: string;
  deliveryTo: string;
  price: string;
};
/** A curve's counts and front, stated by the backend (D233): contracts for futures and forwards, maturities for rates. */
export type CurveSummary =
  | {
      kind: "contracts";
      contractCount: number;
      front: CurveFront | null;
      availability: "no_remaining_contracts" | "no_priced_contract" | null;
    }
  | {
      kind: "rates";
      maturityCount: number;
      firstMaturity: string | null;
      firstMark: string | null;
      markUnitLabel: string;
      dayCount: string;
    };
export type PriceInputSelection = {
  snapshotId: string;
  source: {
    definitionRevisionId: string;
    referenceCatalogId: string;
    referenceRevisionId: string;
  };
  observationIds: string[];
  correctionsSupported: boolean;
};
export type CurveResult = {
  contractDisplay?: ContractDisplay;
  summary?: CurveSummary;
  kind?: "rates";
  convention?: {
    dayCount: string;
    compounding: string;
    interpolation: string;
    extrapolation: string;
  };
  markUnitLabel?: string;
  currency?: string;
  definition?: { id: string; version: number } | null;
  availability?: "no_remaining_contracts";
  trace?: PricingNode[];
  observationScope?: "selected_frame" | "curve_lineage_v1";
  observations?: Row[];
  inputSelection?: PriceInputSelection;
  snapshotId: string;
  curve: string;
  at: string;
  points: Point[];
  evaluated: number;
  numericalPolicy: string;
};
// The evaluated source owns these pins; a directory frame names only the
// primary source and cannot validate another source's prices.
export function priceSourceInputIds(
  result: CurveResult,
  workspace: Workspace,
): ReadonlySet<string> {
  const selection = result.inputSelection,
    source = selection?.source,
    revision = workspace.definitions.revisions?.[0];
  const validId = (id: unknown): id is string =>
    typeof id === "string" && id.length > 0;
  if (
    !["selected_frame", "curve_lineage_v1"].includes(
      result.observationScope ?? "",
    ) ||
    !selection ||
    selection.snapshotId !== result.snapshotId ||
    !source ||
    workspace.definitions.revisions?.length !== 1 ||
    !revision ||
    !validId(source.definitionRevisionId) ||
    source.definitionRevisionId !== revision.id ||
    !validId(source.referenceCatalogId) ||
    source.referenceCatalogId !== revision.reference_catalog_id ||
    !validId(source.referenceRevisionId) ||
    source.referenceRevisionId !== revision.reference_revision_id ||
    !Array.isArray(selection.observationIds) ||
    !selection.observationIds.every(validId) ||
    !Array.isArray(result.observations)
  )
    throw Error(
      "The selected price inputs are missing or inconsistent. Refresh and try again.",
    );
  const selected = new Set(selection.observationIds),
    rows = new Set(result.observations.map((row) => row.id));
  if (
    selected.size !== selection.observationIds.length ||
    rows.size !== result.observations.length ||
    !result.observations.every((row) => validId(row.id)) ||
    selection.observationIds.some((id) => !rows.has(id)) ||
    result.points.some(
      (point) =>
        !Array.isArray(point.lineage) ||
        point.lineage.some((id) => !selected.has(id)),
    )
  )
    throw Error(
      "A required source observation is missing from this market date.",
    );
  return selected;
}
/** A close's sample of a contract's history, with the observations behind it and when they were known (null until certified). */
export type HistoryPoint = {
  at: string;
  value: string | null;
  snapshotId: string;
  observationIds: string[];
  unavailableReason?: string | null;
  knownAt: string | null;
};
export const val = (row: Row, key: string) => String(row[key] ?? "—");
const UUID =
  /\b[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\b/gi;
export const publicText = (value: unknown) =>
  String(value).replace(UUID, "internal record");
const businessLabels: Readonly<Record<string, string>> = {
  cancellation_requested: "Cancellation requested",
  cancel_requested: "Cancellation requested",
  outcome_unknown: "Outcome not confirmed",
  not_configured: "Not configured",
  no_op: "No change",
  retry_wait: "Waiting to retry",
  in_progress: "In progress",
  HoldingValue: "Holding value",
  OverdueBalance: "Overdue balance",
  OverdueEstimate: "Estimated overdue balance",
  DeliveredValue: "Delivered value",
  UnpaidCashPresentValue: "Unpaid cash present value",
  due_cash_policy_required: "Complete PV is unavailable with overdue cash",
  option_settlement_at_intrinsic_v1:
    "Settlement at intrinsic value · Version 1",
  option_settlement_at_discounted_intrinsic_v1:
    "Settlement at discounted intrinsic value · Version 1",
  american_futures_option_crr_v1: "Cox–Ross–Rubinstein tree · Version 1",
  american_futures_option_leisen_reimer_v1: "Leisen–Reimer tree · Version 1",
  european_futures_option_black76_v1: "Black 76 · Version 1",
};
const abbreviations: Readonly<Record<string, string>> = {
  openai: "OpenAI",
  xai: "xAI",
  ai: "AI",
  api: "API",
  id: "ID",
  ids: "IDs",
  ppa: "PPA",
  pv: "PV",
  pnl: "P&L",
  rec: "REC",
  lng: "LNG",
  ngl: "NGL",
  tou: "TOU",
  utc: "UTC",
  iso: "ISO",
  mw: "MW",
  mwh: "MWh",
  mmbtu: "MMBtu",
};
// Format identifier-valued labels only. Exact symbols, formulas, URLs, free text
// and command values use their own display contracts, never this formatter.
export function friendly(code: unknown): string {
  const value = publicText(code);
  if (Object.hasOwn(businessLabels, value)) return businessLabels[value];
  if (Object.hasOwn(abbreviations, value.toLowerCase()))
    return abbreviations[value.toLowerCase()];
  if (/^[A-Za-z_+-]+(?:\/[A-Za-z_+-]+)+$/.test(value)) return value;
  return value
    .replace(/^test_/, "")
    .replace(/_v(\d+)$/, " · Version $1")
    .replace(/([A-Za-z_])\.([A-Za-z_])/g, "$1 · $2")
    .split("_")
    .map(
      (word) =>
        abbreviations[word.toLowerCase()] ??
        word
          .replace(/([a-z\d])([A-Z])/g, "$1 $2")
          .replace(/([A-Z])([A-Z][a-z])/g, "$1 $2"),
    )
    .join(" ")
    .replace(
      /\b[A-Za-z]+/g,
      (word) =>
        abbreviations[word.toLowerCase()] ??
        word[0].toUpperCase() + word.slice(1),
    );
}
export const displayName = (name: string) =>
  publicText(name)
    .split(/(\s+)/)
    .map((word) =>
      /^[A-Za-z][A-Za-z\d]*_(?:[A-Za-z\d]+_)*[A-Za-z\d]+$/.test(word)
        ? friendly(word)
        : word,
    )
    .join("");
// Older responses/catalogs may have only an identifier. Its readable fallback is
// presentation only; links, option values and commands always retain the exact code.
export const referenceName = (name: string | null | undefined, code: string) =>
  name && name !== code ? displayName(name) : friendly(code);
// Equal names are allowed. A choice number distinguishes only the offered choices and
// is never persisted or used as an identity. Reordering preserves each number.
export function distinctChoices<T extends { value: string; label: string }>(
  rows: readonly T[],
): T[] {
  const groups = new Map<string, Set<string>>(),
    reserved = new Set(rows.map((row) => row.label)),
    assigned = new Map<string, Map<string, string>>();
  for (const row of rows)
    groups.set(row.label, (groups.get(row.label) ?? new Set()).add(row.value));
  for (const label of [...groups.keys()].sort()) {
    const keys = [...groups.get(label)!].sort(),
      labels = new Map<string, string>();
    let number = 1;
    for (const key of keys) {
      let shown = label;
      if (keys.length > 1) {
        do {
          shown = "Choice " + number++ + " · " + label;
        } while (reserved.has(shown));
        reserved.add(shown);
      }
      labels.set(key, shown);
    }
    assigned.set(label, labels);
  }
  return rows.map((row) => ({
    ...row,
    label: assigned.get(row.label)!.get(row.value)!,
  }));
}
// A clock as people read it: its time zone, or its fixed offset from UTC; its code is never shown.
export type ClockRow = {
  code: string;
  kind?: string;
  iana_zone?: string | null;
  fixed_offset_seconds?: number | string | null;
};
export function clockLabel(clock: ClockRow): string {
  if (clock.iana_zone) return clock.iana_zone.replaceAll("_", " ");
  if (clock.kind !== "fixed_offset" || clock.fixed_offset_seconds == null)
    return friendly(clock.code);
  const seconds = Number(clock.fixed_offset_seconds);
  if (seconds === 0) return "UTC";
  const minutes = Math.abs(seconds) / 60,
    pad = (n: number) => String(n).padStart(2, "0");
  return `UTC${seconds < 0 ? "−" : "+"}${pad(Math.floor(minutes / 60))}:${pad(minutes % 60)}`;
}
export function exactRow(rows: Row[], key: string, value: string): Row {
  const matches = rows.filter((r) => r[key] === value);
  if (matches.length !== 1)
    throw Error(
      "Some market details are missing or inconsistent. Refresh and try again.",
    );
  return matches[0];
}
// A page read installs new arrays when its selection changes. Index only
// those snapshots, with the same missing/duplicate checks as exactRow.
const rowIndexes = new WeakMap<
  readonly Row[],
  Map<string, Map<string, Row | null>>
>();
export function indexedRow(
  rows: readonly Row[],
  key: string,
  value: string,
): Row {
  let columns = rowIndexes.get(rows);
  if (!columns) {
    columns = new Map();
    rowIndexes.set(rows, columns);
  }
  let index = columns.get(key);
  if (!index) {
    index = new Map();
    for (const row of rows) {
      const field = row[key];
      if (typeof field === "string")
        index.set(field, index.has(field) ? null : row);
    }
    columns.set(key, index);
  }
  const found = index.get(value);
  if (!found)
    throw Error(
      "Some market details are missing or inconsistent. Refresh and try again.",
    );
  return found;
}
// The name a reference row is shown by: its name, else its symbol or display code, else its code made readable.
export function referenceLabel(row: Row) {
  if (typeof row.name === "string")
    return referenceName(row.name.replace(/^Synthetic /, ""), String(row.code));
  if (typeof row.symbol === "string") return row.symbol;
  if (typeof row.display_code === "string") return row.display_code;
  return friendly(row.code);
}
// Overlay rows are for presentation only; callers retain the original financial rows.
export function displayReferenceRows(
  table: string,
  rows: Row[],
  display: ReferenceDisplay | null | undefined,
  source: ReferenceRevision,
): Row[] {
  if (!display) return rows;
  if (
    display.sourceRevision.catalogId !== source.catalogId ||
    display.sourceRevision.revisionId !== source.revisionId
  )
    throw Error(
      "Reference display details are inconsistent. Refresh and try again.",
    );
  const labels = display.references[table] ?? [],
    byCode = new Map<string, Row>();
  if (!labels.length) return rows;
  for (const label of labels) {
    if (typeof label.code !== "string" || byCode.has(label.code))
      throw Error(
        "Reference display details are inconsistent. Refresh and try again.",
      );
    byCode.set(label.code, label);
  }
  return rows.map((row) => ({ ...row, ...byCode.get(String(row.code)) }));
}
export function presentedReferences(workspace: Workspace) {
  if (!workspace.referenceDisplay) return workspace.references;
  const revision = workspace.definitions.revisions[0],
    source = {
      catalogId: val(revision, "reference_catalog_id"),
      revisionId: val(revision, "reference_revision_id"),
    };
  return Object.fromEntries(
    Object.entries(workspace.references).map(([table, rows]) => [
      table,
      displayReferenceRows(table, rows, workspace.referenceDisplay, source),
    ]),
  );
}
export function commodityName(code: string, workspace: Workspace) {
  const row = exactRow(
    presentedReferences(workspace).commodities,
    "code",
    code,
  );
  const name = displayName(val(row, "name").replace(/^Synthetic /, ""));
  return name.charAt(0).toUpperCase() + name.slice(1);
}
export type MarketType = "futures" | "forwards" | "mixed" | "rates";
export const allCurves = (workspace: Workspace) => [
  ...workspace.definitions.curves,
  ...(workspace.definitions.rate_curves ?? []),
];
// Display names are stored with each curve definition and served as a directory for
// the catalog. A missing or conflicting name is an error, never a code-derived guess.
const curveNames = new Map<string, string | null>();
export function setCurveNames(rows: { code: string; name: string }[]) {
  curveNames.clear();
  for (const row of rows)
    curveNames.set(
      row.code,
      curveNames.has(row.code) && curveNames.get(row.code) !== row.name
        ? null
        : row.name,
    );
}
export function curveName(code: unknown) {
  const name = curveNames.get(String(code));
  if (typeof name !== "string" || !name)
    throw Error(
      "Some market details are missing or inconsistent. Refresh and try again.",
    );
  return displayName(name);
}
export function displayDate(value: string) {
  return formatter({
    year: "numeric",
    month: "short",
    day: "numeric",
    timeZone: "UTC",
  }).format(new Date(value + "T00:00:00Z"));
}
export function pointDate(point: Point) {
  const date = point.maturity ?? point.deliveryFrom;
  if (!date) throw Error("This sample has no date.");
  return date;
}
export function pointIdentity(point: Point) {
  const id = point.seriesId ?? point.contractId;
  if (!id) throw Error("This sample is unavailable.");
  return id;
}
// Building a formatter costs far more than formatting with one, and a table can label tens of thousands
// of instants, so each set of options builds one formatter, reused for the rest of the page's life.
const formatters = new Map<string, Intl.DateTimeFormat>();
function formatter(options: Intl.DateTimeFormatOptions) {
  const key = JSON.stringify(options);
  let built = formatters.get(key);
  if (!built) {
    built = new Intl.DateTimeFormat("en", options);
    formatters.set(key, built);
  }
  return built;
}
export function displayInstant(value: string, zone: string, seconds = false) {
  return formatter({
    year: "numeric",
    month: "short",
    day: "numeric",
    hour: "numeric",
    minute: "2-digit",
    ...(seconds ? { second: "2-digit" } : {}),
    timeZone: zone,
  }).format(new Date(value));
}
// An actual instant in the user's zone: a whole minute as a date and time with its zone's short name, anything finer with every digit,
// including sub-millisecond text, and its UTC offset. Business/operating dates stay dates.
export function displayExactInstant(value: string, zone: string) {
  if (
    !/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?(?:Z|[+-]\d{2}:\d{2})$/.test(
      value,
    ) ||
    !Number.isFinite(Date.parse(value))
  )
    throw Error("The instant is invalid.");
  if (/T\d{2}:\d{2}:00(?:\.0{1,7})?(?:Z|[+-]\d{2}:\d{2})$/.test(value))
    return formatter({
      year: "numeric",
      month: "short",
      day: "numeric",
      hour: "numeric",
      minute: "2-digit",
      timeZone: zone,
      timeZoneName: "short",
    }).format(new Date(value));
  const parts = formatter({
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
    second: "2-digit",
    hourCycle: "h23",
    timeZone: zone,
    timeZoneName: "longOffset",
  }).formatToParts(new Date(value));
  const part = (type: string) => parts.find((p) => p.type === type)!.value;
  const fraction = value.match(/(\.\d+)(?:Z|[+-]\d{2}:\d{2})$/)?.[1] ?? "";
  const offset = part("timeZoneName")
    .replace("GMT", "UTC")
    .replace(/^UTC[+-]00:00$/, "UTC");
  return `${part("year")}-${part("month")}-${part("day")} ${part("hour")}:${part("minute")}:${part("second")}${fraction} ${offset}${zone === "UTC" ? "" : " · " + zone}`;
}
export function deliveryMonth(value: string) {
  return formatter({ month: "short", year: "numeric", timeZone: "UTC" }).format(
    new Date(value + "T00:00:00Z"),
  );
}
export function deliveryLabel(from: string, to: string, zone = "UTC") {
  // Physical windows carry exact exclusive UTC instants, not calendar dates.
  // Display their authoritative text without rounding fractional boundaries.
  if (from.includes("T") || to.includes("T")) {
    const utc =
      /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?(?:Z|\+00:00)$/;
    if (
      !utc.test(from) ||
      !utc.test(to) ||
      !Number.isFinite(Date.parse(from)) ||
      !Number.isFinite(Date.parse(to))
    )
      throw Error("The delivery period is invalid.");
    return `${displayExactInstant(from, zone)} – ${displayExactInstant(to, zone)} (exclusive)`;
  }
  const next = new Date(from + "T00:00:00Z"),
    end = new Date(to + "T00:00:00Z");
  if (
    !Number.isFinite(next.getTime()) ||
    !Number.isFinite(end.getTime()) ||
    next >= end
  )
    throw Error("The delivery period is invalid.");
  next.setUTCDate(next.getUTCDate() + 1);
  if (next.getTime() === end.getTime()) return displayDate(from);
  next.setTime(new Date(from + "T00:00:00Z").getTime());
  next.setUTCMonth(next.getUTCMonth() + 1);
  if (from.endsWith("-01") && next.getTime() === end.getTime())
    return deliveryMonth(from);
  end.setUTCDate(end.getUTCDate() - 1);
  return `${displayDate(from)} – ${displayDate(end.toISOString().slice(0, 10))}`;
}
export function historyPriceLabel(point: HistoryPoint) {
  if (point.value !== null) {
    if (point.unavailableReason)
      throw Error("The price history is inconsistent.");
    return point.value;
  }
  if (point.unavailableReason === "source_expired")
    return "Past marking cutoff";
  if (point.unavailableReason === "missing_observation")
    return "No saved price";
  throw Error("The price history availability is missing.");
}
// Display minutes (or seconds) without rounding or changing the underlying instant. Repeated
// local clocks get an offset only where needed (e.g. the autumn DST fold).
export function timeLabels(values: string[], zone: string, seconds = false) {
  const labels = values.map((v) => displayInstant(v, zone, seconds)),
    units = values.map((v) =>
      Math.floor(new Date(v).getTime() / (seconds ? 1000 : 60000)),
    );
  const identities = new Map<string, Set<number>>();
  labels.forEach((label, i) => {
    if (!identities.has(label)) identities.set(label, new Set());
    identities.get(label)!.add(units[i]);
  });
  return labels.map((label, i) =>
    identities.get(label)!.size < 2
      ? label
      : `${label} ${
          formatter({ timeZone: zone, timeZoneName: "shortOffset" })
            .formatToParts(new Date(values[i]))
            .find((p) => p.type === "timeZoneName")!.value
        }`,
  );
}
export function frameOptions(frames: FrameSummary[], zone: string) {
  const totals = new Map<number, number>(),
    counts = new Map<number, number>(),
    dates = timeLabels(
      frames.map((f) => f.at),
      zone,
    );
  const minutes = frames.map((f) =>
    Math.floor(new Date(f.at).getTime() / 60000),
  );
  minutes.forEach((m) => totals.set(m, (totals.get(m) ?? 0) + 1));
  return frames.map((f, i) => {
    const minute = minutes[i],
      number = (counts.get(minute) ?? 0) + 1;
    counts.set(minute, number);
    const version =
      number === 1
        ? "Original"
        : f.name === "Edited inputs"
          ? `Correction ${number - 1}`
          : `Saved version ${number}`;
    return {
      value: f.id,
      name: `${dates[i]}${totals.get(minute)! > 1 ? " · " + version : ""}`,
    };
  });
}
export function marketTypeName(kind: MarketType) {
  return {
    futures: "Futures",
    forwards: "Forward curves",
    mixed: "Mixed curves",
    rates: "Interest rates",
  }[kind];
}
export function quoteUnit(quoteCode: string, workspace: Workspace) {
  const refs = presentedReferences(workspace),
    quote = exactRow(refs.quote_specifications, "code", quoteCode),
    quantity = exactRow(
      refs.quantity_specifications,
      "code",
      val(quote, "quantity_code"),
    );
  const currency = exactRow(
      refs.currencies,
      "code",
      val(quote, "currency_code"),
    ),
    unit = exactRow(refs.units, "code", val(quantity, "unit_code"));
  return `${val(currency, "display_code")} / ${val(unit, "symbol")}${quote.multiplier === "1" ? "" : ` × ${val(quote, "multiplier")}`}`;
}
// The stored Monday-first calendar flags, rendered as day names without changing the mask.
export function weekendDays(value: unknown): string {
  const mask = Number(value);
  if (
    (typeof value !== "number" && typeof value !== "string") ||
    value === "" ||
    !Number.isInteger(mask) ||
    mask < 0 ||
    mask > 127
  )
    throw Error("The calendar weekend days are unavailable.");
  const days = [
    "Monday",
    "Tuesday",
    "Wednesday",
    "Thursday",
    "Friday",
    "Saturday",
    "Sunday",
  ].filter((_, i) => (mask & (1 << i)) !== 0);
  return days.length ? days.join(", ") : "None";
}
export const fieldNames: Record<string, string> = {
  eligible_from: "Trading eligibility from",
  qualification_source_code: "Qualification source",
  source_series_code: "Source contract code",
  usage_policy: "Usage policy",
  execution_venue: "Execution venue",
  eligibility_rule: "Eligibility rule",
  eligibility_offset_seconds: "Eligibility offset (seconds)",
  eligibility_tzdb_version: "Eligibility time-zone release",
  latitude: "Latitude (°)",
  longitude: "Longitude (°)",
  day_count: "Day count",
  compounding: "Compounding",
  display_code: "Code",
  display_minor_units: "Decimal places",
  code: "Name",
  name: "Description",
  symbol: "Symbol",
  dimension_code: "Measurement",
  commodity_code: "Commodity",
  basis_code: "Measurement basis",
  unit_code: "Unit",
  quantity_code: "Quantity",
  currency_code: "Currency",
  multiplier: "Price multiplier",
  trading_tick: "Trading tick",
  clearing_increment: "Settlement increment",
  minimum: "Minimum",
  maximum: "Maximum",
  kind: "Type",
  numerator_quantity_code: "Input quantity",
  denominator_quantity_code: "Output quantity",
  location_code: "Location",
  profile_code: "Delivery pattern",
  clock_code: "Market clock",
  calendar_code: "Calendar",
  type_code: "Location type",
  delivery_from: "Delivery starts",
  delivery_to: "Delivery ends",
  event_at: "Date and time",
  event_date: "Date",
  milestone: "Event",
  value_state: "Availability",
  definition_state: "Status",
  product_code: "Product",
  series_code: "Contract",
  series_label: "Contract month",
  exchange_code: "Exchange",
  source_code: "Source",
  lot_unit_code: "Contract unit",
  contract_size: "Contract size",
  lot_basis: "Quantity basis",
  quote_currency_code: "Price currency",
  quote_unit_code: "Price unit",
  quote_multiplier: "Price multiplier",
  outright_tick_size: "Trading tick",
  market_clock_code: "Market clock",
  trading_calendar_code: "Trading calendar",
  delivery_calendar_code: "Delivery calendar",
  settlement_calendar_code: "Settlement calendar",
  settlement_method: "Settlement method",
  clearing_house_code: "Clearing house",
  numerator: "Numerator",
  denominator: "Denominator",
  increment: "Rounding increment",
  tie_rule: "Rounding method",
  stage: "Applies to",
  retrieved_at: "Retrieved",
  locator: "Source",
  evidence: "Evidence",
  index_a_code: "First index",
  index_b_code: "Second index",
  quantity_basis: "Quantity basis",
  interval_minutes: "Interval (minutes)",
  utc_offset_minutes: "UTC offset (minutes)",
  zone_name: "Time zone",
  iana_zone: "Time zone",
  tzdb_version: "tzdb release",
  fixed_offset_seconds: "Fixed offset (seconds)",
  weekend_mask: "Weekend days",
  quantity_dimension_code: "Quantity measurement",
  icon_code: "Icon",
  coverage_from: "Covers from",
  coverage_to: "Covers until (excluded)",
  peak_start_hour: "Peak starts (hour beginning)",
  peak_end_hour: "Peak ends (hour beginning, excluded)",
  peak_saturday: "Saturday peak",
  business_date: "Date",
  date: "Date",
  is_business_day: "Business day",
};
export function publicColumns(rows: Row[]) {
  return rows.length
    ? Object.keys(rows[0])
        .filter(
          (k) =>
            !k.endsWith("_id") &&
            k !== "id" &&
            k !== "implementation" &&
            k !== "icon_code" &&
            !rows.some(
              (r) =>
                typeof r[k] === "string" && String(r[k]).match(UUID) !== null,
            ),
        )
        .map((key) => ({ key, name: fieldNames[key] ?? friendly(key) }))
    : [];
}

const summaryOf = (result: Pick<CurveResult, "summary">) =>
  result.summary ??
  (() => {
    throw Error("This curve has no summary. Refresh and try again.");
  })();
/** The summary tiles of a selected curve, from the backend's summary; the browser neither counts points nor reads the first one. */
export function summaryTiles(
  result: Pick<CurveResult, "summary">,
  settlement: string,
) {
  const summary = summaryOf(result),
    tiles: { name: string; value: string; numeric?: boolean }[] = [];
  if (summary.kind === "rates") {
    tiles.push({ name: "Maturities", value: String(summary.maturityCount) });
    if (summary.firstMaturity !== null && summary.firstMark !== null)
      tiles.push(
        { name: "First maturity", value: displayDate(summary.firstMaturity) },
        {
          name: `First zero rate (${summary.markUnitLabel})`,
          value: summary.firstMark,
          numeric: true,
        },
      );
    return [...tiles, { name: "Day count", value: summary.dayCount }];
  }
  if (summary.front)
    tiles.push(
      { name: "Contracts", value: String(summary.contractCount) },
      {
        name: "Front contract",
        value: deliveryLabel(
          summary.front.deliveryFrom,
          summary.front.deliveryTo,
        ),
      },
      { name: "Front price", value: summary.front.price, numeric: true },
    );
  else
    tiles.push({
      name: "Contracts",
      value:
        summary.availability === "no_priced_contract"
          ? "None priced"
          : "None remaining",
    });
  return [...tiles, { name: "Settlement", value: settlement }];
}
/** The count under a curve's chart, from the backend's summary. */
export function contractCountText(result: Pick<CurveResult, "summary">) {
  const summary = summaryOf(result),
    count =
      summary.kind === "rates" ? summary.maturityCount : summary.contractCount;
  return `${count} ${summary.kind === "rates" ? (count === 1 ? "rate sample" : "rate samples") : count === 1 ? "contract" : "contracts"}`;
}
