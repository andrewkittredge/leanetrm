import { mountPpaScheduleRows } from "./ppa-schedule-rows.js";
import {
  renderDataGrid,
  emptyGridLayout,
  type GridHandle,
} from "./data-grid.js";
import { evidenceText } from "./evidence-display.js";
import { mountPpaCashPreview } from "./ppa-cash-preview.js";
import { renderRegularTable } from "./regular-table.js";
import { cloneRead } from "./read-references.js";
import { contractDateEvidence } from "./payment-date.js";
import {
  ppaSideLabel,
  ppaSideName,
  ppaMeasureLabel,
  ppaRoundingLabel,
  ppaPendingActualsLabel,
  quantityChoices,
} from "./ppa-side-label.js";
import { latestFrame, frameAt } from "./context-defaults.js";
import {
  componentEditor,
  choices,
  code,
  selectChoices,
} from "./ppa-components.js";
import {
  ReviewedPpaCommand,
  shownExact,
  exactText,
  labelText,
  measureRows,
  scheduleValueDate,
  quantityLabel,
} from "./ppa-view.js";
import type {
  Catalog,
  Frame,
  Terms,
  Quantity,
  MemberTemplate,
  Editor,
  Preview,
  Head,
  Binding,
} from "./ppa-contract.js";
import {
  clockLabel,
  deliveryMonth,
  displayExactInstant,
  displayInstant,
  friendly,
  type ClockRow,
  displayName,
} from "./market-view.js";
import { renderPricing, type PricingResult } from "./ppa-pricing.js";
import { sideAddButton, prepareSideDeck } from "./side-card.js";
import { zonedInput } from "./user-time.js";
import { refusalParts } from "./request-refusal.js";

type Api = <T>(
  path: string,
  body?: unknown,
  signal?: AbortSignal,
) => Promise<T>;
type Options = {
  api: Api;
  act: (work: () => Promise<void>) => Promise<void>;
  busy: () => boolean;
  zone: () => string;
  actor: () => string;
  can: (permission: string) => boolean;
  historical: () => boolean;
  onBooked?: (tradeId: string) => Promise<void>;
};
export function setupPpa(options: Options) {
  const root = document.getElementById("ppa-page")!;
  root.innerHTML = `<div class="card"><h2>PPA workbench</h2><p>Choose market inputs and how to treat pending actuals before reviewing the trade.</p>
 <div class="schedule-fields"><label>Market inputs · exact PPA bundle<select id="ppa-frame" data-context-coordinate="Market inputs"></select></label><label>Pending delivered actuals<select id="ppa-pending-actuals"></select></label></div><p id="ppa-market-note" class="field-help" role="status"></p>
 <details class="floating-context"><summary>Context</summary><div class="header-context-panel"><div class="schedule-fields"><label>Knowledge cutoff · <span class="ppa-zone"></span><input id="ppa-known" data-context-coordinate="Knowledge cutoff" type="datetime-local" step="1"></label></div>
 <button id="ppa-latest" type="button" class="secondary">Use current knowledge</button><p id="ppa-pins" class="field-help"></p></div></details><div id="ppa-error" class="ppa-refusal" role="alert" hidden></div></div>
 <div id="ppa-pending" class="card" hidden><h3>Unconfirmed submission</h3><p>The original request is retained. Check its status or retry the same request; changing its terms would create a different operation.</p><pre id="ppa-pending-body" class="ppa-evidence"></pre><button id="ppa-status" type="button">Check original status</button> <button id="ppa-retry" type="button">Retry original submission</button></div>
 <div class="card" id="ppa-book-directory"><h3>PPA blotter</h3><p>PPA positions only. Individual trade values are explicitly scoped subsets; a book valuation must admit every retained PPA binding.</p>
 <label>Book<select id="ppa-book-filter"></select></label><div class="schedule-actions"><button id="ppa-list" type="button">Load PPA trades</button><button id="ppa-book-value" type="button">Value complete PPA book</button><button id="ppa-draft" type="button">Price an unbooked draft</button><button id="ppa-new" type="button">New PPA booking</button></div>
 <p id="ppa-directory-note" role="status"></p><div id="ppa-blotter" class="table-wrap"></div><div class="schedule-actions"><button id="ppa-list-prev" type="button">Previous trades</button><button id="ppa-list-next" type="button">Next trades</button></div></div>
 <section id="ppa-ticket" class="card" hidden><h2 id="ppa-mode">New PPA</h2>
 <form id="ppa-form"><fieldset class="entry-section" data-section="Composition"><legend>Composition</legend><label>Composition<select id="ppa-composition"></select></label></fieldset>
 <fieldset class="entry-section" data-section="Delivery and quantities"><legend>Original delivery terms and selected coverage</legend><div class="schedule-fields">
 <label>Delivery clock<select id="ppa-clock"></select></label><label>Native cadence<select id="ppa-cadence"></select></label><label>Original delivery from<input id="ppa-from" type="date"></label><label>Original delivery to · exclusive<input id="ppa-to" type="date"></label>
 <label>Coverage from · <span class="ppa-zone"></span><input id="ppa-coverage-from" type="datetime-local" step="60"></label><label>Coverage to · exclusive · <span class="ppa-zone"></span><input id="ppa-coverage-to" type="datetime-local" step="60"></label>
 <label>Contract MW<input id="ppa-mw" inputmode="decimal"></label><label>Contract quantity specification<select id="ppa-unit"></select></label><label>Currency<select id="ppa-currency"></select></label><label>Discounting<select id="ppa-discount"></select></label><label>Quantity source<select id="ppa-quantity-kind"></select></label>
 <label data-quantity="volume accredited">Normalization assets<select id="ppa-assets" multiple size="4"></select></label><label data-quantity="volume">Volume sources<select id="ppa-sources" multiple size="4"></select></label><label data-quantity="volume">Quantity stage<select id="ppa-stage"></select></label>
 <label data-quantity="profile">Profile capacity specification<select id="ppa-profile-capacity"></select></label><label data-quantity="profile">Profile energy specification<select id="ppa-profile-energy"></select></label><label data-quantity="profile">Hours<select id="ppa-hours"></select></label><label id="ppa-tou-label" data-quantity="profile">TOU product · version resolved from context<select id="ppa-tou"></select></label>
 </div><p class="field-help">Coverage is a half-open delivery segment. Original payment periods and certificate vintages remain attached to the full delivery terms. Any capacity side requires whole operating months. Every volume/accredited side must cover the same explicitly selected normalization asset set. Build from sides supports two to eight sides; break-even and monthly settlement are available only for qualified presets.</p><details><summary>Selected asset capacity and source policies</summary><pre id="ppa-quantity-evidence" class="ppa-evidence"></pre></details></fieldset>
 <fieldset class="entry-section" data-section="Sides and payments"><legend>Independent components and payment conventions</legend><p>Each component retains its own payment dates, units and direction. Supported combinations are supplied by the capability catalog and validated by the server.</p><div id="ppa-components" class="ppa-components entry-side-deck"><div id="ppa-side-adder" class="ticket-add" aria-label="Add PPA side"></div></div></fieldset>
 <fieldset class="entry-section" data-section="Trade terms"><legend>Ownership and parties</legend><div class="schedule-fields"><label>Book<select id="ppa-book"></select></label><label>Legal entity · eligible at selected market time<select id="ppa-entity"></select></label><label>Counterparty · eligible at selected market time<select id="ppa-counterparty"></select></label></div></fieldset>
 <fieldset class="entry-section" data-section="Preview and pricing"><legend>Validate and preview</legend><p id="ppa-preview-scope">Draft coverage only.</p><button id="ppa-preview" type="button">Validate and preview on server</button><p id="ppa-validation" role="status"></p><section id="ppa-break-even"><h3>Model break-even pricing</h3><p>Choose one flat fixed-price side. Pricing holds all other terms fixed and leaves booked trades untouched.</p><div class="schedule-fields"><label>Strike side<select id="ppa-price-side"></select></label><label>Valuation measure<select id="ppa-price-measure"></select></label><label>Quote decimal places<input id="ppa-price-decimals" type="number" min="0" max="18" step="1"></label><label>Quote rounding<select id="ppa-price-rounding"></select></label></div><button id="ppa-price-draft" type="button">Reprice draft and find model break-even</button></section></fieldset>
 <fieldset class="entry-section" data-section="Review and book"><legend>Review the exact submission</legend><label>Reason<input id="ppa-reason" maxlength="1000"></label><label>Memo<input id="ppa-memo" maxlength="2000"></label><p id="ppa-review-summary"></p><details><summary>Exact terms and valuation receipt</summary><pre id="ppa-reviewed" class="ppa-evidence"></pre></details><label><input id="ppa-confirm" type="checkbox"> I reviewed the exact terms, scope, units and retained obligations.</label><button id="ppa-submit" type="button">Book PPA</button></fieldset>
 <div class="schedule-actions"><button id="ppa-cancel" type="button" class="secondary">Close editor</button></div></form></section>
 <section id="ppa-pricing" class="card" hidden aria-live="polite"></section>
 <section id="ppa-result" class="card" hidden><h3>Server valuation</h3><p id="ppa-result-scope"></p><div id="ppa-measures" class="table-wrap"></div><h4>Gross amounts by economic class</h4><p class="field-help">These amounts include delivered physical value and distinguish estimated holdings. They are not the primary PV measure.</p><div id="ppa-breakdown" class="table-wrap"></div><h4>Original periods, payment dates and coverage</h4><div id="ppa-periods" class="table-wrap"></div><section id="ppa-preview-detail" hidden><h4>Native schedule records · all months and Sides</h4><p>Filter and page the signed native quantities, prices and gross values. Whole-trade measures remain above. Select a row for its exact provenance.</p><div id="ppa-preview-rows"></div></section><details><summary>Exact input receipt and source revisions</summary><pre id="ppa-receipt" class="ppa-evidence"></pre></details></section>
 <section id="ppa-inspection" class="card" hidden><h2>Inspect retained PPA</h2><p id="ppa-trade-title"></p><div id="ppa-bindings" class="table-wrap"></div><details open><summary>Revision history and preserved bindings</summary><div id="ppa-history" class="table-wrap"></div></details><details><summary>Exact retained terms and side memberships</summary><pre id="ppa-retained-terms" class="ppa-evidence"></pre></details>
 <div class="schedule-actions"><button id="ppa-value-trade" type="button">Value this trade subset</button><button id="ppa-amend" type="button">Amend forward coverage</button><button id="ppa-terminate-open" type="button">Terminate forward coverage</button></div>
 <div id="ppa-termination" hidden><label>Termination boundary · <span class="ppa-zone"></span><input id="ppa-termination-at" type="datetime-local" step="60"></label><label>Termination reason<input id="ppa-termination-reason" maxlength="1000"></label><p>Only delivery at or after the chosen boundary is removed. Earlier payments and holdings remain.</p><button id="ppa-terminate-review" type="button">Review termination</button><pre id="ppa-termination-review" class="ppa-evidence"></pre><label><input id="ppa-termination-confirm" type="checkbox"> Confirm the exact boundary and preserved obligations.</label><button id="ppa-terminate" type="button">Submit termination</button></div>
 <div id="ppa-cash-preview"></div><div class="schedule-fields"><label>Binding to amend<select id="ppa-detail-binding"></select></label></div></section>`;
  const get = <T extends HTMLElement = HTMLElement>(id: string) =>
    root.querySelector<T>("#" + id)!;
  const sideAdder = get("ppa-side-adder");
  prepareSideDeck(get("ppa-components"));
  const field = (id: string) => get<HTMLInputElement | HTMLSelectElement>(id);
  const value = (id: string) => {
    const v = field(id).value;
    if (!v) {
      const label = get(id).closest("label");
      throw Error(`Choose ${label ? labelText(label) : id}.`);
    }
    return v;
  };
  const selected = (id: string) =>
    [...get<HTMLSelectElement>(id).selectedOptions]
      .map((o) => o.value)
      .filter(Boolean);
  const choose = (
    id: string,
    rows: { value: string; label: string }[],
    v = "",
  ) => selectChoices(get<HTMLSelectElement>(id), rows, v);
  const enums = (id: string, rows: string[]) =>
    choose(
      id,
      rows.map((value) => ({ value, label: friendly(value) })),
      field(id).value,
    );
  const known = zonedInput(
      get<HTMLInputElement>("ppa-known"),
      options.zone,
      options.api,
    ),
    coverageFrom = zonedInput(
      get<HTMLInputElement>("ppa-coverage-from"),
      options.zone,
      options.api,
    ),
    coverageTo = zonedInput(
      get<HTMLInputElement>("ppa-coverage-to"),
      options.zone,
      options.api,
    ),
    terminationAt = zonedInput(
      get<HTMLInputElement>("ppa-termination-at"),
      options.zone,
      options.api,
    );
  let frames: Frame[] = [],
    catalog: Catalog | undefined,
    generation = 0,
    detail: Editor | undefined,
    amending = false,
    draftOnly = false;
  let cashPreview: ReturnType<typeof mountPpaCashPreview> | undefined;
  let amendTerms: Terms | undefined, inspectOnSelect: string | undefined;
  /** Whether the open ticket holds a change of the user's since it was opened. */
  let edited = false;
  let componentSequence = 0;
  let components: ReturnType<typeof componentEditor>[] = [],
    reviewed:
      | {
          terms: Terms;
          quantity: string;
          coverageFrom: string;
          coverageTo: string;
          previewBody: Record<string, unknown>;
        }
      | undefined;
  let nativeRows: ReturnType<typeof mountPpaScheduleRows> | undefined,
    periodGrid: GridHandle | undefined;
  let directoryOffset = 0,
    directoryTotal = 0;
  // The book whose PPA trades the list shows, once loaded.
  let listed: string | undefined;
  const commands = new Map<string, ReviewedPpaCommand>();
  const command = () => {
    const key = options.actor();
    let p = commands.get(key);
    if (!p) {
      p = new ReviewedPpaCommand(sessionStorage, "openetrm.ppa.request." + key);
      commands.set(key, p);
    }
    return p;
  };
  const show = (id: string, on: boolean) => (get(id).hidden = !on);
  const table = (
    id: string,
    headers: string[],
    rows: (string | HTMLElement)[][],
  ) => {
    const target = get(id);
    target.replaceChildren();
    const t = document.createElement("table"),
      head = document.createElement("thead"),
      body = document.createElement("tbody");
    const tr = document.createElement("tr");
    for (const h of headers) {
      const c = document.createElement("th");
      c.scope = "col";
      c.textContent = h;
      tr.append(c);
    }
    head.append(tr);
    for (const row of rows) {
      const tr = document.createElement("tr");
      for (const cell of row) {
        const td = document.createElement("td");
        if (typeof cell === "string") td.textContent = cell;
        else td.append(cell);
        tr.append(td);
      }
      body.append(tr);
    }
    t.append(head, body);
    target.append(t);
  };
  function clearResults() {
    nativeRows?.dispose();
    nativeRows = undefined;
    periodGrid?.destroy();
    periodGrid = undefined;
    show("ppa-pricing", false);
    get("ppa-pricing").replaceChildren();
    show("ppa-preview-detail", false);
    get("ppa-preview-rows").replaceChildren();
    show("ppa-result", false);
    for (const id of [
      "ppa-measures",
      "ppa-breakdown",
      "ppa-periods",
      "ppa-receipt",
      "ppa-result-scope",
    ])
      get(id).replaceChildren();
  }

  function clearCashPreview() {
    cashPreview?.dispose();
    cashPreview = undefined;
    get("ppa-cash-preview").replaceChildren();
  }
  function invalidate() {
    clearCashPreview();
    generation++;
    reviewed = undefined;
    command().invalidate();
    get<HTMLInputElement>("ppa-confirm").checked = false;
    get<HTMLInputElement>("ppa-termination-confirm").checked = false;
    get("ppa-reviewed").textContent = "";
    get("ppa-review-summary").textContent = "";
    get("ppa-validation").textContent = "";
    clearResults();
    sync();
  }
  // A read may finish after a policy, identity or page change. Fence failures as well as results.
  async function currentRead(work: (current: () => boolean) => Promise<void>) {
    const g = generation,
      owner = options.actor(),
      current = () => g === generation && owner === options.actor();
    try {
      await work(current);
    } catch (error) {
      if (current()) throw error;
    }
  }
  // A refusal's message, a table of the trades it affects and what to do about them.
  function showRefusal(error: Parameters<typeof refusalParts>[0]) {
    const parts = refusalParts(error),
      host = get("ppa-error"),
      message = document.createElement("p");
    message.textContent = parts.message;
    host.replaceChildren(message);
    if (parts.trades.length) {
      const table = document.createElement("div"),
        advice = document.createElement("p");
      advice.textContent = parts.advice;
      host.append(table, advice);
      // A trade without a readable reference is named by its exact identifier. Table text hides identifiers, so each name is its own element.
      const rows = parts.trades.map(([name, why]) => {
        const trade = document.createElement("span");
        trade.textContent = name;
        return [trade, why];
      });
      renderRegularTable(
        table,
        "ppa-refusal-trades",
        "ppa",
        ["Trade", "Why it was refused"],
        rows,
        [],
        () => false,
        { noColumnFilter: [0] },
      );
    }
  }
  async function safe(work: () => Promise<void>) {
    show("ppa-error", false);
    try {
      await work();
    } catch (e) {
      const error = e as Error & {
        details?: Record<string, unknown>;
        code?: string;
      };
      if (error.code === "access_denied") reset();
      else clearResults();
      showRefusal(error.details ?? error);
      show("ppa-error", true);
      throw e;
    }
  }
  const act = (work: () => Promise<void>) => void options.act(() => safe(work));
  function reset() {
    clearCashPreview();
    inspectOnSelect = undefined;
    generation++;
    catalog = undefined;
    detail = undefined;
    listed = undefined;
    reviewed = undefined;
    amending = false;
    draftOnly = false;
    amendTerms = undefined;
    components = [];
    frames = [];
    clearResults();
    for (const id of [
      "ppa-ticket",
      "ppa-inspection",
      "ppa-termination",
      "ppa-error",
      "ppa-pending",
    ])
      show(id, false);
    get("ppa-blotter").replaceChildren();
    get("ppa-directory-note").textContent = "";
    get("ppa-pins").textContent = "";
    get("ppa-pending-body").textContent = "";
    get("ppa-components").replaceChildren();
    for (const id of [
      "ppa-bindings",
      "ppa-history",
      "ppa-retained-terms",
      "ppa-trade-title",
      "ppa-reviewed",
      "ppa-review-summary",
      "ppa-quantity-evidence",
      "ppa-termination-review",
    ])
      get(id).replaceChildren();
    for (const n of root.querySelectorAll<HTMLSelectElement>("select"))
      n.replaceChildren();
    get<HTMLFormElement>("ppa-form").reset();
    choose("ppa-frame", []);
    known.clear();
    coverageFrom.clear();
    coverageTo.clear();
    terminationAt.clear();
    directoryTotal = 0;
    refresh();
  }
  let displayZone = options.zone();
  function refresh() {
    if (displayZone !== options.zone()) {
      displayZone = options.zone();
      invalidate();
    }
    root
      .querySelectorAll(".ppa-zone")
      .forEach((n) => (n.textContent = options.zone()));
    known.refresh();
    coverageFrom.refresh();
    coverageTo.refresh();
    terminationAt.refresh();
    if (detail) renderInspection();
    if (frames.length)
      choose(
        "ppa-frame",
        frames.map((f) => ({
          value: f.id,
          label: `${displayName(f.name)} · ${displayInstant(f.at, options.zone())}${f.ppaBundle ? " · retained bundle" : ""}`,
        })),
        field("ppa-frame").value,
      );
  }
  const pin = () => {
    if (!catalog) throw Error("Choose authorized market inputs.");
    return {
      snapshotId: value("ppa-frame"),
      definitionRevisionId: catalog.definitions.revisionId,
      referenceCatalogId: catalog.reference.catalogId,
      referenceRevisionId: catalog.reference.revisionId,
    };
  };
  async function load(at?: string) {
    reset();
    if (options.historical())
      throw Error(
        "Return to working data to use PPA operations. Choose Known at here for certified historical inspection.",
      );
    const g = generation;
    const result = await options.api<Frame[]>("ppa/frames");
    if (g !== generation) return false;
    frames = result;
    choose(
      "ppa-frame",
      frames.map((f) => ({
        value: f.id,
        label: `${displayName(f.name)} · ${displayInstant(f.at, options.zone())}${f.ppaBundle ? " · retained bundle" : ""}`,
      })),
      at === undefined ? latestFrame(frames) : frameAt(frames, at),
    );
    sync();
    if (field("ppa-frame").value) return loadCatalog();
    get("ppa-pins").textContent =
      "Choose the exact PPA market frame to continue.";
    return true;
  }

  async function loadCatalog() {
    const frame = value("ppa-frame"),
      available = frames,
      requested = inspectOnSelect;
    reset();
    inspectOnSelect = requested;
    frames = available;
    choose(
      "ppa-frame",
      frames.map((f) => ({
        value: f.id,
        label: `${displayName(f.name)} · ${displayInstant(f.at, options.zone())}${f.ppaBundle ? " · retained bundle" : ""}`,
      })),
      frame,
    );
    const g = generation;
    const result = await options.api<Catalog>("ppa/catalog", {
      snapshotId: frame,
    });
    if (g !== generation) return false;
    catalog = result;
    known.set(result.knownAt);
    populate();
    get("ppa-pins").textContent =
      `Market and reference versions are fixed to the selected close. Limit: ${result.limits.requestRows.toLocaleString()} schedule rows per calculation.`;
    sync();
    if (inspectOnSelect) await inspectTrade(inspectOnSelect);
    else if (
      root.classList.contains("embedded-trade") &&
      !root.classList.contains("inspect-trade") &&
      !command().command?.uncertain
    )
      openNew();
    return true;
  }
  function changedKnowledge() {
    invalidate();
    detail = undefined;
    listed = undefined;
    get("ppa-blotter").replaceChildren();
    get("ppa-directory-note").textContent = "";
    directoryOffset = 0;
    directoryTotal = 0;
    for (const id of [
      "ppa-bindings",
      "ppa-history",
      "ppa-retained-terms",
      "ppa-trade-title",
      "ppa-termination-review",
    ])
      get(id).replaceChildren();
    show("ppa-inspection", false);
    show("ppa-termination", false);
    if (amending) {
      amending = false;
      amendTerms = undefined;
      show("ppa-ticket", false);
    }
    sync();
  }

  function populate() {
    if (!catalog) return;
    const c = catalog;
    choose(
      "ppa-book-filter",
      c.books.map((b) => ({
        value: b.id,
        label: `${displayName(b.portfolio)} · ${displayName(b.name)}`,
      })),
      field("ppa-book-filter").value,
    );
    choose(
      "ppa-book",
      c.books.map((b) => ({
        value: b.id,
        label: `${displayName(b.portfolio)} · ${displayName(b.name)}`,
      })),
      field("ppa-book").value,
    );
    for (const [id, rows] of [
      ["ppa-entity", c.legalEntities],
      ["ppa-counterparty", c.counterparties],
    ] as const)
      choose(
        id,
        rows.map((p) => ({
          value: JSON.stringify([p.id, p.revision]),
          label: displayName(p.name),
        })),
        field(id).value,
      );
    choose(
      "ppa-composition",
      c.compositionTemplates.map((t) => ({ value: t.id, label: t.label })),
      field("ppa-composition").value,
    );
    choose(
      "ppa-clock",
      c.references.clocks.map((r) => ({
        value: String(r.code),
        label: clockLabel(r as ClockRow),
      })),
      field("ppa-clock").value,
    );
    for (const id of ["ppa-unit", "ppa-profile-capacity"])
      choose(
        id,
        quantityChoices(
          c.references.quantityGroups.contract,
          c.references.units,
        ),
        field(id).value,
      );
    choose(
      "ppa-profile-energy",
      quantityChoices(c.references.quantityGroups.energy, c.references.units),
      field("ppa-profile-energy").value,
    );
    for (const [id, rows] of [
      ["ppa-currency", c.references.currencies],
      ["ppa-assets", c.definitionsMetadata.generationAssets],
      ["ppa-sources", c.definitionsMetadata.volumeSources],
    ] as const)
      choose(id, choices(rows), field(id).value);
    choose(
      "ppa-cadence",
      c.cadences.map((n) => ({ value: String(n), label: `${n} minutes` })),
    );
    choose(
      "ppa-discount",
      c.authoringPolicies.discounting.map((v) => ({
        value: String(v),
        label: v ? "Currency default discount curve" : "No discounting",
      })),
    );
    enums("ppa-stage", c.authoringPolicies.quantityStages);
    enums("ppa-hours", c.authoringPolicies.hourMemberships);
    choose(
      "ppa-pending-actuals",
      c.policies.pendingActuals.map((value) => ({
        value,
        label: ppaPendingActualsLabel(value),
      })),
      field("ppa-pending-actuals").value,
    );
    choose(
      "ppa-price-measure",
      c.breakEven.measures.map((value) => ({
        value,
        label: ppaMeasureLabel(value),
      })),
      field("ppa-price-measure").value,
    );
    choose(
      "ppa-price-rounding",
      c.breakEven.quoteRounding.map((value) => ({
        value,
        label: ppaRoundingLabel(value),
      })),
      field("ppa-price-rounding").value,
    );
    choose(
      "ppa-tou",
      c.contextTouVersions.map((t) => ({
        value: JSON.stringify([t.id, t.version]),
        label: friendly(t.code),
      })),
    );
  }
  const composed = () => template()?.id === "composed_sides_v1";
  function template() {
    return catalog?.compositionTemplates.find(
      (t) => t.id === field("ppa-composition").value,
    );
  }
  function renderComponents(initial?: Terms) {
    components = [];
    componentSequence = 0;
    get("ppa-components").replaceChildren(sideAdder);
    const t = template();
    if (!catalog || !t) {
      optionalChoices();
      return;
    }
    const members = initial
      ? initial.memberships.map((m) => ({
          source: composed()
            ? {
                ...t.optionalMembers.find((s) => s.role === m.role)!,
                ordinal: m.ordinal,
              }
            : [...t.members, ...t.optionalMembers].find(
                (s) => s.role === m.role && s.ordinal === m.ordinal,
              ),
          member: m,
        }))
      : t.members.map((source) => ({ source, member: undefined }));
    for (const m of members) {
      if (!m.source)
        throw Error(
          "The retained component is not in this installed capability catalog. Exact terms remain available for inspection.",
        );
      addComponent(m.source, m.member);
    }
    enums(
      "ppa-quantity-kind",
      t.members
        .find((m) => m.quantityKinds.some((k) => k !== "slots"))
        ?.quantityKinds.filter((k) => k !== "slots") ?? [],
    );
    optionalChoices();
    quantityControls();
  }
  function optionalChoices() {
    const title = document.createElement("span");
    title.className = "ticket-add-title";
    title.textContent = "Add side";
    sideAdder.replaceChildren(title);
    const available =
      template()?.optionalMembers.filter(
        (m) =>
          composed() || !components.some((c) => c.template.role === m.role),
      ) ?? [];
    for (const member of available) {
      const button = sideAddButton(
        ppaSideLabel(member.role),
        () =>
          act(async () => {
            if (command().command?.uncertain || components.length >= 8) return;
            edited = true;
            invalidate();
            const ordinal = composed()
              ? Array.from({ length: 8 }, (_, i) => i).find(
                  (i) =>
                    !components.some(
                      (c) =>
                        c.template.role === member.role &&
                        c.template.ordinal === i,
                    ),
                )!
              : member.ordinal;
            addComponent({ ...member, ordinal });
            optionalChoices();
            sync();
          }),
        options.busy() ||
          !!command().command?.uncertain ||
          (composed() && components.length >= 8),
      );
      button.dataset.addRole = member.role;
      sideAdder.append(button);
    }
    if (!available.length) {
      const note = document.createElement("p");
      note.className = "field-help";
      note.textContent = template()
        ? "All sides supported by this composition are present."
        : "Choose a composition to see its supported sides.";
      sideAdder.append(note);
    }
  }

  function addComponent(
    source: MemberTemplate,
    initial?: Terms["memberships"][number],
  ) {
    const host = document.createElement("section");
    get("ppa-components").insertBefore(host, sideAdder);
    const component = componentEditor(
      host,
      catalog!,
      source,
      componentSequence++,
      invalidate,
      options.zone,
      initial,
      composed()
        ? {
            delivery: () => ({
              clock: field("ppa-clock").value,
              cadence: field("ppa-cadence").value,
            }),
            links: () =>
              components
                .filter(
                  (c) => !["fixed", "indexed"].includes(c.template.sideKind),
                )
                .map((c) => ({
                  role: c.template.role,
                  ordinal: c.template.ordinal,
                })),
          }
        : undefined,
    );
    components.push(component);
    if (template()?.optionalMembers.some((m) => m.role === source.role)) {
      const remove = document.createElement("button");
      remove.type = "button";
      remove.className = "secondary";
      remove.textContent = "Remove " + ppaSideLabel(source.role);
      remove.onclick = () => {
        if (options.busy() || command().command?.uncertain) return;
        if (
          components.some(
            (c) =>
              c !== component &&
              c
                .linkedSlots()
                .some(
                  (s) =>
                    s.role === component.template.role &&
                    s.ordinal === component.template.ordinal,
                ),
          )
        ) {
          get("ppa-validation").textContent =
            "Remove or change the sides linked to this quantity before removing it.";
          return;
        }
        components = components.filter((c) => c !== component);
        host.remove();
        edited = true;
        invalidate();
        optionalChoices();
      };
      host.append(remove);
    }
  }

  function quantityControls() {
    const kind = composed() ? "composed" : field("ppa-quantity-kind").value;
    field("ppa-quantity-kind").closest<HTMLElement>("label")!.hidden =
      composed();
    root
      .querySelectorAll<HTMLElement>("[data-quantity]")
      .forEach(
        (n) => (n.hidden = !n.dataset.quantity!.split(" ").includes(kind)),
      );
    if (
      composed() ||
      (amending &&
        amendTerms?.memberships.some((m) =>
          ["volume", "accredited"].includes(m.side.quantity.kind),
        ))
    )
      field("ppa-assets").closest<HTMLElement>("label")!.hidden = false;
    get("ppa-tou-label").hidden =
      kind !== "profile" || field("ppa-hours").value === "all";
    if (catalog) {
      const assets = selected("ppa-assets"),
        sources = selected("ppa-sources");
      get("ppa-quantity-evidence").textContent = evidenceText({
        hourlyProfile: amendTerms?.memberships.find(
          (m) => m.side.quantity.hourlyProfile,
        )?.side.quantity.hourlyProfile,
        assets: catalog.definitionsMetadata.generationAssets.filter((r) =>
          assets.includes(code(r)),
        ),
        capacityVersions: catalog.definitionsMetadata.assetVersions.filter(
          (r) => assets.includes(code(r, "asset_code")),
        ),
        sources: catalog.definitionsMetadata.volumeSources.filter((r) =>
          sources.includes(code(r)),
        ),
      });
    }
    sync();
  }
  function quantity(): Quantity {
    const kind = value("ppa-quantity-kind");
    const assets = selected("ppa-assets");
    if (kind !== "profile" && !assets.length)
      throw Error("Select every normalization asset explicitly.");
    const q: Quantity = {
      kind,
      sources: [],
      stage: null,
      capacity: null,
      energy: null,
      hours: null,
      slots: [],
      assets: [],
    };
    if (kind === "volume") {
      q.sources = selected("ppa-sources");
      if (!q.sources.length)
        throw Error("Select volume sources for every asset.");
      q.stage = value("ppa-stage");
    } else if (kind === "profile") {
      const membership = value("ppa-hours"),
        tou = membership === "all" ? null : JSON.parse(value("ppa-tou"));
      q.capacity = value("ppa-profile-capacity");
      q.energy = value("ppa-profile-energy");
      q.hours = {
        membership,
        calendar: "",
        touProduct: tou?.[0] ?? null,
        touVersion: tou?.[1] ?? null,
      };
    } else if (kind === "accredited") q.assets = assets;
    else throw Error("Choose a catalog quantity source.");
    const retained = amending
      ? amendTerms?.memberships.find((m) => m.side.quantity.hourlyProfile)?.side
          .quantity.hourlyProfile
      : undefined;
    if (kind === "profile" && retained) q.hourlyProfile = cloneRead(retained);
    return q;
  }
  function terms(): Terms {
    const q = composed() ? undefined : quantity(),
      discount = value("ppa-discount"),
      { snapshotId, ...selectedRevisions } = pin();
    const revisions =
      amending && amendTerms
        ? {
            definitionRevisionId: amendTerms.definitionRevisionId,
            referenceCatalogId: amendTerms.referenceCatalogId,
            referenceRevisionId: amendTerms.referenceRevisionId,
          }
        : selectedRevisions;
    const memberships = components.map((component) => {
      const member = component.read(q!);
      if (
        !component.template.quantityKinds.includes(member.side.quantity.kind) &&
        !component.template.linkedSlots.length
      )
        throw Error(
          `${ppaSideLabel(component.template.role)} requires ${component.template.quantityKinds.map(friendly).join(" or ")} quantities.`,
        );
      return member;
    });
    const needsAssets = memberships.some((m) =>
      ["volume", "accredited"].includes(m.side.quantity.kind),
    );
    const chosenAssets = selected("ppa-assets"),
      oldAssets = amendTerms?.normalizationAssets;
    const normalizationAssets = needsAssets
      ? oldAssets &&
        oldAssets.length === chosenAssets.length &&
        oldAssets.every((a) => chosenAssets.includes(a))
        ? [...oldAssets]
        : chosenAssets
      : [];
    if (composed() && !needsAssets && chosenAssets.length)
      throw Error(
        "Profile-only sides use a one-MW contract basis. Clear the unused normalization assets.",
      );
    if (needsAssets && !normalizationAssets.length)
      throw Error(
        "Select every normalization asset for the retained and selected component sources.",
      );
    return {
      ...revisions,
      delivery: {
        clock: value("ppa-clock"),
        intervalMinutes: Number(value("ppa-cadence")),
        from: value("ppa-from"),
        to: value("ppa-to"),
      },
      currency: value("ppa-currency"),
      unitQuantity: value("ppa-unit"),
      discounting: discount === "true",
      implementation: amending
        ? amendTerms!.implementation
        : template()!.implementation,
      normalizationAssets,
      memberships,
    };
  }

  function strikeChoices() {
    choose(
      "ppa-price-side",
      components
        .filter((c) => c.template.role === catalog?.breakEven.selectedRole)
        .map((c) => ({
          value: JSON.stringify({
            role: c.template.role,
            ordinal: c.template.ordinal,
          }),
          label: ppaSideName(c.template.role, c.template.ordinal),
        })),
      field("ppa-price-side").value,
    );
  }

  function openNew(pricing = false) {
    if (!catalog) throw Error("Choose market inputs first.");
    invalidate();
    detail = undefined;
    amending = false;
    draftOnly = pricing;
    amendTerms = undefined;
    get<HTMLFormElement>("ppa-form").reset();
    populate();
    if (!pricing) field("ppa-composition").value = "composed_sides_v1";
    renderComponents();
    get("ppa-mode").textContent = pricing
      ? "Unbooked PPA draft"
      : "New PPA booking";
    get("ppa-preview-scope").textContent =
      "Draft selected delivery coverage only. No trade has been booked.";
    get("ppa-submit").textContent = "Book PPA";
    show("ppa-ticket", true);
    show("ppa-inspection", false);
    sync();
    edited = false;
  }
  function valuation(
    p: Preview,
    label: string,
    request?: Record<string, unknown>,
  ) {
    get("ppa-result-scope").textContent =
      label +
      " · " +
      (p.scope.explicitSubset
        ? "Explicit trade subset"
        : "Complete requested PPA scope") +
      ". The primary measure excludes overdue cash and delivered physical value; complete PV is unavailable when due cash lacks an explicit settlement policy.";
    table(
      "ppa-measures",
      ["Measure", `Exact amount · ${p.currency.code.toUpperCase()}`],
      measureRows(p),
    );
    table(
      "ppa-breakdown",
      ["Binding", "Class", `Gross amount · ${p.currency.code.toUpperCase()}`],
      p.bindings.flatMap((b, n) =>
        (b.measures.classes ?? []).map((c) => [
          `Binding ${n + 1}`,
          friendly(c.kind),
          shownExact(c.amount, "money"),
        ]),
      ),
    );
    periodGrid?.destroy();
    const periods = p.bindings.flatMap((b, index) =>
      b.sides.flatMap((s) =>
        (s.measures.periods ?? []).map((period) => ({
          binding: "Binding " + (index + 1),
          side: ppaSideName(s.role, s.ordinal),
          period,
        })),
      ),
    );
    const periodRows = periods.map(({ binding, side, period }) => [
      binding,
      side,
      period.month,
      friendly(period.kind),
      friendly(period.quantityState),
      friendly(period.economicClass),
      friendly(period.coverage),
      scheduleValueDate(period, options.zone()),
      exactText(period.quantity),
      quantityLabel(period.quantitySpecification, catalog!),
      exactText(period.amount),
      period.presentValue ? exactText(period.presentValue) : "",
    ]);
    periodGrid = renderDataGrid(
      get("ppa-periods"),
      "ppa-periods",
      options.actor(),
      [
        "Binding",
        "Side",
        "Original month",
        "Component",
        "Quantity state",
        "Economic class",
        "Coverage",
        "Payment date / value instant",
        "Quantity",
        "Unit",
        `Gross amount · ${p.currency.code.toUpperCase()}`,
        `PV · ${p.currency.code.toUpperCase()}`,
      ],
      periodRows,
      [8, 10, 11],
      options.busy,
      {
        keys: [
          "binding",
          "side",
          "month",
          "kind",
          "state",
          "class",
          "coverage",
          "payment",
          "quantity",
          "unit",
          "amount",
          "pv",
        ],
        layout: emptyGridLayout(),
        onLayout() {},
        pageSize: 100,
        searchText: periodRows.map((row) => deliveryMonth(row[2])),
        displayRows: periodRows.map((row) =>
          row.map((v, i) =>
            i === 2 ? deliveryMonth(v) : i === 11 && !v ? "Unavailable" : v,
          ),
        ),
      },
    );
    nativeRows?.dispose();
    nativeRows = undefined;
    show("ppa-preview-detail", !!request && request.scope !== "books");
    if (request && request.scope !== "books")
      nativeRows = mountPpaScheduleRows(get("ppa-preview-rows"), {
        api: options.api,
        preview: p,
        request,
        zone: options.zone,
        actor: options.actor,
        busy: options.busy,
        onDenied: reset,
        quantityLabel: (r) => quantityLabel(r, catalog!),
      });

    get("ppa-receipt").textContent = evidenceText(
      contractDateEvidence(p.receipt),
      { timeZone: options.zone() },
    );
    show("ppa-result", true);
  }
  async function previewDraft() {
    invalidate();
    return currentRead(async (current) => {
      const t = terms(),
        mw = value("ppa-mw"),
        from = await coverageFrom.instant(),
        to = await coverageTo.instant(),
        cutoff = await known.instant();
      const body = {
        ...pin(),
        scope: "draft",
        selectedIds: [],
        explicitSubset: false,
        terms: t,
        quantity: mw,
        coverageFrom: from,
        coverageTo: to,
        knownAt: cutoff,
        pendingActuals: value("ppa-pending-actuals"),
        detailMonths: [],
      };
      if (!current()) return;
      const validated = await options.api<{
        identity: string;
        capability: unknown;
      }>("ppa/validate", {
        snapshotId: body.snapshotId,
        terms: t,
        quantity: mw,
        coverageFrom: from,
        coverageTo: to,
      });
      if (!current()) return;
      const result = await options.api<Preview>("ppa/preview", body);
      if (!current()) return;
      reviewed = {
        terms: t,
        quantity: mw,
        coverageFrom: from,
        coverageTo: to,
        previewBody: body,
      };
      valuation(
        result,
        amending
          ? "Replacement coverage preview; earlier bindings remain unchanged"
          : "Unbooked draft preview",
        body,
      );
      get("ppa-review-summary").textContent =
        `${amending ? "Amendment" : "New booking"} · ${mw} MW · ${t.currency.toUpperCase()} · ${displayExactInstant(from, options.zone())} to ${displayExactInstant(to, options.zone())} exclusive · ${t.memberships.length} independent components. Book: ${get<HTMLSelectElement>("ppa-book").selectedOptions[0]?.textContent}. ${amending ? "Original booking parties retained." : `Legal entity: ${get<HTMLSelectElement>("ppa-entity").selectedOptions[0]?.textContent}; counterparty: ${get<HTMLSelectElement>("ppa-counterparty").selectedOptions[0]?.textContent}.`}`;
      get("ppa-validation").textContent = "Terms validated on the server.";
      get("ppa-reviewed").textContent = evidenceText(
        {
          scope: amending ? "Replacement coverage only" : "New booking",
          terms: t,
          quantity: mw,
          coverageFrom: from,
          coverageTo: to,
          valuationInputs: body,
          identity: validated.identity,
        },
        { exactValues: true },
      );
      sync();
    });
  }
  async function priceDraft() {
    invalidate();
    const g = generation;
    try {
      const t = terms(),
        snapshotId = value("ppa-frame"),
        quantity = value("ppa-mw"),
        pendingActuals = value("ppa-pending-actuals"),
        selectedSide = JSON.parse(value("ppa-price-side")),
        measure = value("ppa-price-measure"),
        quoteDecimalPlaces = Number(value("ppa-price-decimals")),
        quoteRounding = value("ppa-price-rounding");
      const from = await coverageFrom.instant(),
        to = await coverageTo.instant(),
        cutoff = await known.instant();
      if (g !== generation) return;
      const result = await options.api<PricingResult>("ppa/break-even", {
        snapshotId,
        terms: t,
        quantity,
        coverageFrom: from,
        coverageTo: to,
        knownAt: cutoff,
        pendingActuals,
        selectedSide,
        measure,
        quoteDecimalPlaces,
        quoteRounding,
      });
      if (g !== generation) return;
      show("ppa-pricing", true);
      renderPricing(
        get("ppa-pricing"),
        result,
        (r) => quantityLabel(r, catalog!),
        options.zone(),
      );
    } catch (error) {
      if (g !== generation) return;
      throw error;
    }
  }
  async function storedRequest(ids: string[], scope = "trades") {
    return {
      ...pin(),
      scope,
      selectedIds: ids,
      explicitSubset: scope === "trades",
      terms: null,
      quantity: null,
      coverageFrom: null,
      coverageTo: null,
      knownAt: await known.instant(),
      pendingActuals: value("ppa-pending-actuals"),
      detailMonths: [],
    };
  }
  async function directory(offset = 0) {
    const book = value("ppa-book-filter"),
      g = generation,
      cutoff = await known.instant();
    const result = await options.api<{
      heads: Head[];
      bindings: Binding[];
      total: number;
    }>("ppa/directory", {
      snapshotId: pin().snapshotId,
      bookIds: [book],
      knownAt: cutoff,
      offset,
      limit: 32,
    });
    if (g !== generation) return;
    directoryOffset = offset;
    directoryTotal = result.total;
    listed = book;
    table(
      "ppa-blotter",
      [
        "Trade",
        "Revision",
        "Event",
        "Exact revisions",
        "Bindings",
        "Complete PV",
        "Value excl. overdue",
        "Overdue known",
        "Overdue estimated",
        "Actions",
      ],
      result.heads.map((h) => {
        const panel = document.createElement("span"),
          inspect = document.createElement("button"),
          price = document.createElement("button");
        inspect.textContent = "Inspect";
        inspect.type = "button";
        inspect.dataset.trade = h.trade_id;
        inspect.onclick = () => act(() => inspectTrade(h.trade_id));
        price.textContent = "Value subset";
        price.type = "button";
        price.onclick = () =>
          act(() =>
            currentRead(async (current) => {
              const request = await storedRequest([h.trade_id]);
              if (!current()) return;
              const p = await options.api<Preview>("ppa/preview", request);
              if (!current()) return;
              valuation(p, "Single trade " + h.trade_id, request);
              const tr = panel.closest("tr")!;
              measureRows(p).forEach(
                (r, i) =>
                  (tr.cells[5 + i].textContent =
                    r[1] + " " + p.currency.code.toUpperCase()),
              );
            }),
          );
        panel.append(inspect, price);
        return [
          h.trade_id,
          String(h.revision),
          String(h.event_kind ?? ""),
          `${h.definition_revision_id} / ${h.reference_revision_id}`,
          String(
            result.bindings.filter((b) => b.trade_id === h.trade_id).length,
          ),
          "Not valued",
          "Not valued",
          "Not valued",
          "Not valued",
          panel,
        ];
      }),
    );
    get("ppa-directory-note").textContent =
      `${result.total} PPA trades in the complete selected book scope; showing ${result.heads.length} from offset ${offset}. No values are inferred for unpriced rows.`;
    sync();
  }
  async function inspectTrade(id: string) {
    invalidate();
    const g = generation;
    const result = await options.api<Editor>("ppa/editor", {
      snapshotId: pin().snapshotId,
      tradeId: id,
      knownAt: await known.instant(),
    });
    if (g !== generation) return;
    detail = result;
    show("ppa-ticket", false);
    show("ppa-termination", false);
    show("ppa-inspection", true);
    renderInspection();
  }
  function renderInspection() {
    if (!detail) return;
    const result = detail;
    cashPreview?.dispose();
    cashPreview = mountPpaCashPreview(get("ppa-cash-preview"), {
      api: options.api,
      act,
      editor: result,
      snapshot: () => pin().snapshotId,
      known: () => known.instant(),
      capability: catalog!.settlementPreview,
      can:
        options.can("ProposeSettlementDeterminations") && !options.historical(),
      busy: options.busy,
      useCurrentKnowledge: async () => {
        const g = generation,
          c = await options.api<Catalog>("ppa/catalog", {
            snapshotId: pin().snapshotId,
          });
        if (g !== generation) return;
        generation++;
        clearResults();
        known.set(c.knownAt);
      },
    });
    get("ppa-trade-title").dataset.tradeId = result.tradeId;
    get("ppa-trade-title").textContent =
      `Booked PPA · revision ${result.head.revision} · knowledge ${displayInstant(result.knownAt, options.zone())}`;
    table(
      "ppa-bindings",
      [
        "Binding",
        "Instrument",
        "Coverage from",
        "Coverage to · exclusive",
        "Contract MW",
      ],
      result.bindings.map((b) => [
        b.binding_id,
        b.instrument_id,
        displayInstant(b.coverage_from, options.zone()),
        displayInstant(b.coverage_to, options.zone()),
        b.quantity,
      ]),
    );
    table(
      "ppa-history",
      [
        "Revision",
        "Binding",
        "Instrument",
        "Coverage from",
        "Coverage to · exclusive",
        "Contract MW",
      ],
      result.revisionBindings.flatMap((r) =>
        r.bindings.map((b) => [
          String(r.revision),
          b.bindingId,
          b.instrumentId,
          displayInstant(b.coverageFrom, options.zone()),
          displayInstant(b.coverageTo, options.zone()),
          b.quantity,
        ]),
      ),
    );
    get("ppa-retained-terms").textContent = evidenceText(result.instruments, {
      timeZone: options.zone(),
    });
    choose(
      "ppa-detail-binding",
      result.bindings.map((b) => ({
        value: b.binding_id,
        label: `${displayInstant(b.coverage_from, options.zone())} → ${displayInstant(b.coverage_to, options.zone())} · ${b.quantity} MW`,
      })),
    );
    sync();
  }
  async function valueTrade() {
    if (!detail) throw Error("Inspect a trade first.");
    const id = detail.tradeId;
    return currentRead(async (current) => {
      const request = await storedRequest([id]);
      if (!current()) return;
      const p = await options.api<Preview>("ppa/preview", request);
      if (!current()) return;
      valuation(p, "Trade " + id, request);
      sync();
    });
  }
  function openAmend() {
    if (!detail || !catalog) throw Error("Inspect a retained trade first.");
    const b = detail.bindings.find(
      (b) => b.binding_id === field("ppa-detail-binding").value,
    );
    if (!b)
      throw Error("Select the binding to replace from its forward boundary.");
    const envelope = detail.instruments.find(
      (i) => i.instrumentId === b.instrument_id,
    );
    if (!envelope) throw Error("Retained exact terms are unavailable.");
    const t = envelope.terms;
    const match =
      t.implementation === "ppa_composed_instrument_v1"
        ? catalog.compositionTemplates.find((c) => c.id === "composed_sides_v1")
        : catalog.compositionTemplates.find(
            (c) =>
              c.id !== "composed_sides_v1" &&
              c.members.every((m) =>
                t.memberships.some(
                  (s) =>
                    s.role === m.role &&
                    s.ordinal === m.ordinal &&
                    m.sideKinds.includes(s.side.kind),
                ),
              ) &&
              t.memberships.every((s) =>
                [...c.members, ...c.optionalMembers].some(
                  (m) => m.role === s.role && m.ordinal === s.ordinal,
                ),
              ),
          );
    if (!match)
      throw Error(
        "This retained composition cannot be amended by the installed PPA ticket.",
      );
    invalidate();
    amending = true;
    draftOnly = false;
    amendTerms = t;
    populate();
    field("ppa-composition").value = match.id;
    field("ppa-book").value = detail.head.book_id;
    const booking = (
      detail.head as unknown as { booking?: Record<string, unknown> }
    ).booking;
    if (booking) {
      field("ppa-entity").value = JSON.stringify([
        booking.legalEntityId,
        booking.legalEntityRevision,
      ]);
      field("ppa-counterparty").value = JSON.stringify([
        booking.counterpartyId,
        booking.counterpartyRevision,
      ]);
    }
    for (const [id, v] of [
      ["ppa-clock", t.delivery.clock],
      ["ppa-cadence", t.delivery.intervalMinutes],
      ["ppa-from", t.delivery.from],
      ["ppa-to", t.delivery.to],
      ["ppa-unit", t.unitQuantity],
      ["ppa-currency", t.currency],
      ["ppa-discount", String(t.discounting)],
      ["ppa-mw", b.quantity],
    ] as const)
      field(id).value = String(v);
    renderComponents(t);
    const q = t.memberships.find((m) => m.side.quantity.kind !== "slots")!.side
      .quantity;
    field("ppa-quantity-kind").value = q.kind;
    for (const id of ["ppa-assets", "ppa-sources"])
      for (const o of get<HTMLSelectElement>(id).options)
        o.selected = (
          id === "ppa-assets" ? t.normalizationAssets : q.sources
        ).includes(o.value);
    field("ppa-stage").value = q.stage ?? "";
    field("ppa-profile-capacity").value = q.capacity ?? "";
    field("ppa-profile-energy").value = q.energy ?? "";
    field("ppa-hours").value = q.hours?.membership ?? "";
    const retainedTou = q.hours?.touProduct
      ? JSON.stringify([q.hours.touProduct, q.hours.touVersion])
      : "";
    const tou = field("ppa-tou") as HTMLSelectElement;
    if (
      retainedTou &&
      !Array.from(tou.options).some((o) => o.value === retainedTou)
    ) {
      const retained = new Option("Retained TOU binding", retainedTou);
      retained.disabled = true;
      tou.append(retained);
    }
    tou.value = retainedTou;
    coverageFrom.set(b.coverage_from);
    coverageTo.set(b.coverage_to);
    field("ppa-reason").value = "";
    field("ppa-memo").value = "";
    quantityControls();
    get("ppa-mode").textContent = "Amend forward coverage";
    get("ppa-submit").textContent = "Submit amendment";
    get("ppa-preview-scope").textContent =
      "Replacement coverage only; earlier bindings retain their original payments and holdings. Coverage from is the amendment boundary. Coverage to may move later, within the delivery term entered here; an earlier end is a termination.";
    show("ppa-ticket", true);
    sync();
    edited = false;
  }
  function pendingView() {
    const c = command().command;
    show("ppa-pending", !!c?.uncertain);
    get("ppa-pending-body").textContent = c?.uncertain
      ? evidenceText(c, { exactValues: true })
      : "";
  }
  async function send() {
    const holder = command(),
      c = holder.command;
    if (!c) throw Error("Review and confirm a request first.");
    const prior = holder.sending();
    pendingView();
    try {
      const result = await options.api<{ tradeId: string; revision: number }>(
        c.path,
        { ...c.body, operationId: c.operationId },
      );
      holder.complete();
      pendingView();
      show("ppa-ticket", false);
      show("ppa-termination", false);
      get("ppa-directory-note").textContent =
        `Saved trade ${result.tradeId} · revision ${result.revision}.`;
      if (catalog) {
        const fresh = await options.api<Catalog>("ppa/catalog", {
          snapshotId: pin().snapshotId,
        });
        known.set(fresh.knownAt);
        await inspectTrade(result.tradeId);
      }
      await options.onBooked?.(result.tradeId);
    } catch (e) {
      holder.failed((e as { code?: string }).code, prior);
      pendingView();
      throw e;
    }
  }
  async function submit() {
    if (draftOnly)
      throw Error("This is an unbooked pricing draft. Open a new PPA to book.");
    if (!reviewed || !get<HTMLInputElement>("ppa-confirm").checked)
      throw Error("Validate and preview the current terms, then confirm them.");
    const entity = amending ? null : JSON.parse(value("ppa-entity")),
      party = amending ? null : JSON.parse(value("ppa-counterparty"));
    const r = reviewed;
    command().review(amending ? "ppa/amend" : "ppa/book", {
      snapshotId: pin().snapshotId,
      tradeId: amending ? detail!.tradeId : null,
      expectedRevision: amending ? detail!.head.revision : null,
      bookId: value("ppa-book"),
      boundaryAt: amending ? r.coverageFrom : null,
      coverageFrom: r.coverageFrom,
      coverageTo: r.coverageTo,
      quantity: r.quantity,
      reason: value("ppa-reason"),
      memo: field("ppa-memo").value,
      booking: amending
        ? null
        : {
            legalEntityId: entity[0],
            legalEntityRevision: entity[1],
            counterpartyId: party[0],
            counterpartyRevision: party[1],
          },
      terms: r.terms,
    });
    await send();
  }
  async function reviewTermination() {
    if (!detail) throw Error("Inspect a trade first.");
    command().invalidate();
    const g = generation,
      body = {
        snapshotId: pin().snapshotId,
        tradeId: detail.tradeId,
        expectedRevision: detail.head.revision,
        bookId: detail.head.book_id,
        boundaryAt: await terminationAt.instant(),
        coverageFrom: null,
        coverageTo: null,
        quantity: null,
        reason: value("ppa-termination-reason"),
        memo: "",
        booking: null,
        terms: null,
      };
    if (g !== generation) return;
    command().review("ppa/terminate", body);
    get("ppa-termination-review").textContent = evidenceText(
      { request: body, preservedBindings: detail.bindings },
      { exactValues: true },
    );
    sync();
  }
  function sync() {
    cashPreview?.sync();
    show(
      "ppa-break-even",
      !!catalog?.breakEven.compositions.includes(
        field("ppa-composition").value,
      ),
    );
    const busy = options.busy(),
      pending = !!command().command?.uncertain,
      blocked = busy || pending;
    field("ppa-frame").disabled = blocked || !frames.length;
    field("ppa-pending-actuals").disabled = blocked || !catalog;
    get("ppa-market-note").hidden = !!catalog;
    get("ppa-market-note").textContent = frames.length
      ? "Select the exact PPA market inputs to open the ticket. Bundles at the same time remain separate choices."
      : "No authorized PPA market inputs are available.";
    for (const id of [
      "ppa-new",
      "ppa-draft",
      "ppa-price-draft",
      "ppa-preview",
      "ppa-amend",
      "ppa-terminate-open",
      "ppa-terminate-review",
    ])
      get<HTMLButtonElement>(id).disabled = blocked || !catalog;
    get<HTMLButtonElement>("ppa-draft").disabled =
      blocked || !catalog || !options.can("ReadTrades");
    get<HTMLButtonElement>("ppa-price-draft").disabled =
      blocked ||
      !catalog ||
      !catalog.breakEven.compositions.includes(field("ppa-composition").value);
    get<HTMLButtonElement>("ppa-new").disabled =
      blocked || !catalog || !options.can("BookTrade");
    get<HTMLButtonElement>("ppa-amend").disabled =
      blocked || !detail || !options.can("AmendTrade");
    get<HTMLButtonElement>("ppa-terminate-open").disabled =
      blocked || !detail || !options.can("AmendTrade");
    for (const input of get("ppa-form").querySelectorAll<HTMLInputElement>(
      "input,select,textarea",
    ))
      input.disabled = blocked;
    for (const label of root.querySelectorAll<HTMLElement>("[data-quantity]"))
      label
        .querySelectorAll<HTMLInputElement>("input,select")
        .forEach((n) => (n.disabled = blocked || !!label.hidden));
    field("ppa-composition").disabled = blocked || amending;
    for (const c of components) c.sync(blocked);
    get<HTMLButtonElement>("ppa-submit").hidden = draftOnly;
    get<HTMLInputElement>("ppa-confirm").closest<HTMLElement>("label")!.hidden =
      draftOnly;
    get<HTMLButtonElement>("ppa-submit").disabled =
      blocked ||
      draftOnly ||
      !reviewed ||
      !get<HTMLInputElement>("ppa-confirm").checked ||
      !options.can(amending ? "AmendTrade" : "BookTrade");
    get<HTMLButtonElement>("ppa-terminate").disabled =
      blocked ||
      command().command?.path !== "ppa/terminate" ||
      !get<HTMLInputElement>("ppa-termination-confirm").checked ||
      !options.can("AmendTrade");
    strikeChoices();
    optionalChoices();
    get<HTMLButtonElement>("ppa-list-prev").disabled =
      busy || directoryOffset === 0;
    get<HTMLButtonElement>("ppa-list-next").disabled =
      busy || directoryOffset + 32 >= directoryTotal;
    get<HTMLButtonElement>("ppa-retry").disabled = busy || !pending;
    get<HTMLButtonElement>("ppa-status").disabled = busy || !pending;
    get<HTMLButtonElement>("ppa-value-trade").disabled = busy || !detail;
    get<HTMLButtonElement>("ppa-list").disabled = busy || !catalog;
    get<HTMLButtonElement>("ppa-book-value").disabled = busy || !catalog;
    pendingView();
  }
  function clearDirectory() {
    listed = undefined;
    directoryOffset = directoryTotal = 0;
    get("ppa-blotter").replaceChildren();
    get("ppa-directory-note").textContent = "";
    sync();
  }
  field("ppa-currency").addEventListener("change", () => {
    for (const component of components)
      component.currencyChanged(field("ppa-currency").value);
    invalidate();
  });
  field("ppa-pending-actuals").onchange = () => {
    invalidate();
    clearDirectory();
  };
  field("ppa-book-filter").onchange = () => {
    invalidate();
    clearDirectory();
  };
  field("ppa-frame").onchange = () =>
    act(async () => {
      await loadCatalog();
    });
  get("ppa-latest").onclick = () =>
    act(async () => {
      const c = await options.api<Catalog>("ppa/catalog", {
        snapshotId: pin().snapshotId,
      });
      changedKnowledge();
      known.set(c.knownAt);
    });
  field("ppa-known").addEventListener("input", changedKnowledge);
  get("ppa-known").nextElementSibling?.addEventListener(
    "change",
    changedKnowledge,
  );
  get("ppa-draft").onclick = () => act(async () => openNew(true));
  get("ppa-price-draft").onclick = () => act(priceDraft);
  get("ppa-new").onclick = () => act(async () => openNew());
  field("ppa-composition").onchange = () => {
    invalidate();
    renderComponents();
  };
  for (const id of [
    "ppa-quantity-kind",
    "ppa-hours",
    "ppa-assets",
    "ppa-sources",
  ])
    field(id).addEventListener("change", quantityControls);

  get("ppa-form").addEventListener("input", (e) => {
    edited = true;
    if (
      ["ppa-confirm", "ppa-reason", "ppa-memo"].includes(
        (e.target as HTMLElement).id,
      )
    ) {
      sync();
      return;
    }
    invalidate();
  });
  get<HTMLFormElement>("ppa-form").onsubmit = (e) => e.preventDefault();
  get("ppa-cancel").onclick = () => {
    if (!command().command?.uncertain) {
      invalidate();
      show("ppa-ticket", false);
    }
  };

  get("ppa-preview").onclick = () => act(previewDraft);
  get("ppa-submit").onclick = () => act(submit);
  get("ppa-confirm").onchange = sync;
  get("ppa-list").onclick = () => act(() => directory());
  get("ppa-list-prev").onclick = () =>
    act(() => directory(directoryOffset - 32));
  get("ppa-list-next").onclick = () =>
    act(() => directory(directoryOffset + 32));
  get("ppa-book-value").onclick = () =>
    act(() =>
      currentRead(async (current) => {
        const request = await storedRequest(
          [value("ppa-book-filter")],
          "books",
        );
        if (!current()) return;
        const result = await options.api<Preview>("ppa/preview", request);
        if (current()) valuation(result, "Complete selected PPA book");
      }),
    );
  get("ppa-value-trade").onclick = () => act(valueTrade);
  get("ppa-amend").onclick = () => act(async () => openAmend());
  get("ppa-terminate-open").onclick = () => {
    invalidate();
    show("ppa-termination", true);
    get("ppa-termination-review").textContent = "";
  };
  get("ppa-terminate-review").onclick = () => act(reviewTermination);
  get("ppa-terminate").onclick = () =>
    act(async () => {
      if (
        !get<HTMLInputElement>("ppa-termination-confirm").checked ||
        command().command?.path !== "ppa/terminate"
      )
        throw Error("Review and confirm the termination.");
      await send();
    });
  get("ppa-termination-confirm").onchange = sync;
  function changedTermination() {
    generation++;
    command().invalidate();
    get<HTMLInputElement>("ppa-termination-confirm").checked = false;
    get("ppa-termination-review").textContent = "";
    sync();
  }
  for (const id of ["ppa-termination-at", "ppa-termination-reason"])
    field(id).addEventListener("input", changedTermination);
  get("ppa-termination-at").nextElementSibling?.addEventListener(
    "change",
    changedTermination,
  );
  get("ppa-retry").onclick = () => act(send);
  get("ppa-status").onclick = () =>
    act(async () => {
      const c = command().command;
      if (!c) throw Error("No retained request.");
      const result = await options.api<{
        status?: string;
        tradeId?: string;
        revision?: number;
      }>("ppa/status", { operationId: c.operationId });
      get("ppa-pending-body").textContent = evidenceText(
        { request: c, status: result },
        { exactValues: true },
      );
      if (result.tradeId) {
        command().complete();
        pendingView();
        get("ppa-directory-note").textContent =
          `Confirmed saved trade ${result.tradeId} · revision ${result.revision}.`;
        if (!catalog) return;
        const fresh = await options.api<Catalog>("ppa/catalog", {
          snapshotId: pin().snapshotId,
        });
        known.set(fresh.knownAt);
        await inspectTrade(result.tradeId);
        await options.onBooked?.(result.tradeId);
      }
    });
  // What the page shows, as the assistant reads it: the inspected trade's revision, else the listed book's PPA trades.
  const shown = () => ({
    trade:
      detail && !get("ppa-inspection").hidden
        ? { tradeId: detail.tradeId, revision: detail.head.revision }
        : null,
    book: listed ?? null,
  });
  refresh();
  return {
    load,
    reset,
    refresh,
    sync,
    shown,
    pending: () => !!command().command?.uncertain,
    async begin(at: string) {
      if (!(await load(at))) return;
      if (catalog && get("ppa-ticket").hidden && !command().command?.uncertain)
        openNew();
    },
    async inspect(at: string, tradeId: string) {
      if (!(await load(at))) return;
      inspectOnSelect = tradeId;
      if (catalog) await inspectTrade(tradeId);
    },
    unsaved: () =>
      (edited && !get("ppa-ticket").hidden) ||
      !get("ppa-termination").hidden ||
      !!command().command?.uncertain,
  };
}
