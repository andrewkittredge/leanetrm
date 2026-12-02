import {
  lngCashLabel,
  lngQuantityLabels,
  lngQuantityKey,
} from "./lng-cash-labels.js";
import { friendly, distinctChoices } from "./market-view.js";
import { cloneRead } from "./read-references.js";
import { paymentDateInput, displayPaymentDate } from "./payment-date.js";
import { zonedInput } from "./user-time.js";
import { certifiedLngProfile } from "./physical-lng-model.js";
import {
  renderLngCashSummary,
  type LngCashRead,
  type LngCashRow,
} from "./lng-cash-summary.js";
import type { RequestCommand } from "./pending-command.js";
type Api = <T>(path: string, body?: unknown) => Promise<T>;
const kinds = [
  ["certificate", "Record load or discharge certificate"],
  ["determination", "Determine component cash"],
  ["document", "Issue invoice or adjustment"],
  ["payment", "Record external payment or refund"],
  ["credit_application", "Apply reviewed credit"],
] as const;

export function setupLngCashOperations(o: {
  api: Api;
  act: (f: () => Promise<void>) => Promise<void>;
  busy: () => boolean;
  actor: () => string;
  zone: () => string;
  context: () => Record<string, unknown>;
  retained: () => Record<string, unknown> | undefined;
  host: () => HTMLElement;
  queue: (c: RequestCommand) => Promise<void>;
  pending: () => RequestCommand | undefined;
  changed: () => void;
}) {
  const root = document.createElement("section");
  root.id = "lng-cash-operations";
  root.className = "editing";
  root.hidden = true;
  document.getElementById("editor-shelf")!.append(root);
  root.innerHTML = `<h3 data-title>Certified LNG cargo</h3><form data-read><label>Operating business date<input name="businessDate" type="date" required></label><button type="submit">Read certificates and cash</button></form>
 <p data-message role="status"></p><div data-ledger></div><form data-command hidden><div class="schedule-fields">
 <label>Operation<select name="kind" required></select></label><label>Business reference<input name="businessKey" required maxlength="128"></label>
 <label>Effective time · <span data-zone></span><input name="effectiveAt" type="datetime-local" step="1" required></label><label>Evidence<input name="evidence" required maxlength="500"></label>
 <label data-for="certificate">Certificate stage<select name="stage"><option value="">Choose…</option><option value="load">Load</option><option value="discharge">Discharge</option></select></label>
 <label data-for="certificate">Preceding certificate<select name="previous"></select></label><label data-for="certificate">Quantity specification / conversion<select name="quantitySpec"></select></label>
 <label data-for="certificate">Certified original quantity<input name="quantity" inputmode="decimal"></label>
 <label data-for="certificate">Quality disposition<select name="quality"><option value="">Choose…</option><option value="conforming">Conforming</option><option value="off_specification">Off specification</option><option value="unassessed">Unassessed</option></select></label>
 <label data-for="certificate">Quality evidence<input name="qualityEvidence" maxlength="4096"></label><label data-for="certificate">Custody completed · <span data-zone></span><input name="completedAt" type="datetime-local" step="1"></label>
 <label data-for="determination document payment credit_application">Cash component<select name="slot"></select></label><label data-for="determination">Billable certificate<select name="certificate"></select></label>
 <label data-for="determination">Due date<input name="dueAt" type="date"></label><p data-for="determination">Use the booked date for initial cash and enter an explicit date for each correction.</p>
 <label data-for="document">Determinations to issue<select name="determinations" multiple></select></label><label data-for="document">Documents being adjusted<select name="adjusts" multiple></select></label>
 <label data-for="payment credit_application">Cash amount<input name="amount" inputmode="decimal"></label><div data-for="payment"><p>Enter each signed allocation. Allocations must exactly equal the external payment. Leave unused obligations blank.</p><div data-allocations></div></div>
 <label data-for="credit_application">Payable obligation<select name="payable"></select></label><label data-for="credit_application">Receivable obligation<select name="receivable"></select></label>
 </div><button type="submit">Review operation</button><button type="button" data-record disabled>Record reviewed operation</button></form><dl data-preview></dl>`;
  const get = <T extends HTMLElement>(s: string) => root.querySelector<T>(s)!;
  const field = (name: string) =>
    get<HTMLInputElement | HTMLSelectElement>(`[name="${name}"]`);
  const effective = zonedInput(
      field("effectiveAt") as HTMLInputElement,
      o.zone,
      o.api,
    ),
    completed = zonedInput(
      field("completedAt") as HTMLInputElement,
      o.zone,
      o.api,
    ),
    due = paymentDateInput(field("dueAt") as HTMLInputElement);
  let trade = "",
    mode: "delivery" | "cash" = "delivery",
    generation = 0,
    dirty = false,
    detail: LngCashRead | undefined,
    reviewed: Record<string, unknown> | undefined,
    readScope = "",
    zone = o.zone();
  let disposeSummary = () => {};
  function clearSummary() {
    disposeSummary();
    disposeSummary = () => {};
    get("[data-ledger]").replaceChildren();
  }
  function renderSummary() {
    disposeSummary();
    if (detail)
      disposeSummary = renderLngCashSummary(
        get("[data-ledger]"),
        detail,
        o.zone(),
        mode,
        readScope,
      );
  }
  const dates = new Map<string, string>(),
    key = () => o.actor() + ":" + trade;
  const scope = () => {
    try {
      return JSON.stringify([
        key(),
        field("businessDate").value,
        o.context(),
        o.retained(),
      ]);
    } catch {
      return "";
    }
  };
  const historical = () => {
    try {
      return o.context().knowledgeMode === "retained";
    } catch {
      return true;
    }
  };
  const label = (id: unknown, rows: LngCashRow[]) =>
    String(rows.find((r) => r.id === id)?.business_key ?? id);
  function offer(name: string, values: [string, string][]) {
    const target = field(name) as HTMLSelectElement;
    target.replaceChildren(
      ...(target.multiple ? [] : [new Option("Choose…", "")]),
      ...distinctChoices(
        values.map(([value, label]) => ({ value, label })),
      ).map(({ value, label }) => new Option(label, value)),
    );
  }
  function invalidate() {
    generation++;
    dirty = true;
    reviewed = undefined;
    get("[data-preview]").replaceChildren();
    sync();
    o.changed();
  }
  function context() {
    if (historical()) {
      const header = o.context(),
        retained = o.retained();
      if (!retained || retained.contextId !== header.contextId)
        throw Error("Reload the exact selected historical context.");
      return {
        effectiveOn: retained.effectiveOn,
        knowledgeMode: "retained",
        retained: cloneRead(retained),
        convention: "facility_business_date_end_utc_v1",
      };
    }
    if (!field("businessDate").value)
      throw Error("Choose the operating business date.");
    return {
      effectiveOn: field("businessDate").value,
      knowledgeMode: "current",
      retained: null,
      convention: "facility_business_date_end_utc_v1",
    };
  }
  function certificateChoices() {
    if (!detail) return;
    const stage = field("stage").value,
      head = detail.state.certificates.filter(
        (r) =>
          r.stage === stage &&
          !detail!.state.certificates.some((l) => l.previous_id === r.id),
      );
    offer("previous", [
      ["none", "No preceding certificate · first revision"],
      ...head.map(
        (r) =>
          [String(r.id), `${r.business_key} · revision ${r.revision}`] as [
            string,
            string,
          ],
      ),
    ]);
    const labels = lngQuantityLabels(
      detail.quantityOptions,
      detail.display.quantityUnit,
    );
    offer(
      "quantitySpec",
      detail.quantityOptions
        .filter(
          (q) =>
            stage === "discharge" ||
            (stage === "load" && q.conversion_code === null),
        )
        .map((q) => [lngQuantityKey(q), labels.get(lngQuantityKey(q))!]),
    );
  }
  function componentChoices() {
    if (!detail) return;
    const { state: s, cash, display } = detail,
      slot = Number(field("slot").value),
      component = s.components.find((c) => c.slot === slot),
      balances = cash.components.find((c) => c.slot === slot)?.balances ?? [];
    offer(
      "certificate",
      s.certificates
        .filter(
          (r) =>
            r.stage === component?.stage &&
            !s.certificates.some((l) => l.previous_id === r.id),
        )
        .map((r) => [
          String(r.id),
          `${r.business_key} · revision ${r.revision} · ${r.gross_energy} ${display.quantityUnit} · ${friendly(r.quality)}`,
        ]),
    );
    offer(
      "determinations",
      balances
        .filter((b) => !b.documentId)
        .map((b) => [
          b.determinationId,
          `${label(b.determinationId, s.determinations)} · ${b.amount} ${display.currency}`,
        ]),
    );
    offer(
      "adjusts",
      s.documents
        .filter((d) => d.slot === slot)
        .map((d) => [String(d.id), String(d.business_key)]),
    );
    const open = balances
      .filter((b) => b.documentId && b.open !== "0")
      .map(
        (b) =>
          [
            b.determinationId,
            `${label(b.determinationId, s.determinations)} · open ${b.open} ${display.currency}`,
          ] as [string, string],
      );
    for (const name of ["payable", "receivable"]) offer(name, open);
    get("[data-allocations]").replaceChildren(
      ...open.map(([id, text]) => {
        const label = document.createElement("label"),
          input = document.createElement("input");
        label.textContent = text;
        input.dataset.allocation = id;
        input.inputMode = "decimal";
        input.setAttribute("aria-label", text + " allocation");
        label.append(input);
        return label;
      }),
    );
  }
  function render() {
    if (!detail) return;
    renderSummary();
    offer(
      "kind",
      kinds
        .filter(([kind]) =>
          mode === "delivery" ? kind === "certificate" : kind !== "certificate",
        )
        .map(([value, text]) => [value, text]),
    );
    offer(
      "slot",
      detail.state.components.map((c) => [
        String(c.slot),
        `${friendly(c.role)} · ${lngCashLabel("billableStage", c.stage)} · ${lngCashLabel("basis", c.basis)}`,
      ]),
    );
    certificateChoices();
    componentChoices();
  }
  function sync() {
    if (readScope && readScope !== scope()) {
      generation++;
      detail = undefined;
      reviewed = undefined;
      readScope = "";
      clearSummary();
      get("[data-preview]").replaceChildren();
      get("[data-message]").textContent =
        "Read certificates and cash in the selected context again.";
    }
    if (zone !== o.zone()) {
      zone = o.zone();
      effective.refresh();
      completed.refresh();
      generation++;
      reviewed = undefined;
      get("[data-preview]").replaceChildren();
      if (detail) renderSummary();
    }
    const locked = o.busy() || !!o.pending(),
      kind = field("kind").value;
    for (const el of root.querySelectorAll("[data-zone]"))
      el.textContent = o.zone();
    for (const f of root.querySelectorAll<HTMLInputElement | HTMLSelectElement>(
      "input,select",
    ))
      f.disabled = locked;
    field("businessDate").disabled = locked || historical();
    get("[data-command]").hidden =
      !detail || detail.historical || !detail.state.canWrite;
    for (const section of root.querySelectorAll<HTMLElement>("[data-for]")) {
      const visible = section.dataset.for!.split(" ").includes(kind);
      section.hidden = !visible;
      for (const f of section.querySelectorAll<
        HTMLInputElement | HTMLSelectElement
      >("input,select")) {
        f.disabled = locked || !visible;
        f.required =
          visible &&
          !!f.name &&
          f.name !== "adjusts" &&
          !f.hasAttribute("data-allocation");
      }
    }
    get<HTMLButtonElement>("[data-record]").disabled = locked || !reviewed;
    get<HTMLButtonElement>("[data-command] button[type=submit]").disabled =
      locked || !detail;
    get<HTMLButtonElement>("[data-read] button").disabled = locked;
  }
  async function refresh() {
    sync();
    const request = { context: context(), tradeId: trade },
      g = ++generation,
      started = scope();
    readScope = started;
    detail = undefined;
    reviewed = undefined;
    clearSummary();
    get("[data-preview]").replaceChildren();
    get("[data-message]").textContent =
      "Reading the selected operating context…";
    sync();
    const result = await o.api<LngCashRead>("lng/cash/read", request);
    if (g !== generation || started !== scope()) return;
    detail = result;
    dates.set(key(), String(request.context.effectiveOn));
    dirty = false;
    render();
    get("[data-message]").textContent = result.historical
      ? "Historical knowledge · read only"
      : `Current knowledge · operating date ${request.context.effectiveOn}`;
    sync();
    o.changed();
  }
  get<HTMLFormElement>("[data-read]").onsubmit = (e) => {
    e.preventDefault();
    void o.act(refresh);
  };
  field("businessDate").onchange = () => {
    invalidate();
  };
  get("[data-command]").addEventListener("input", invalidate);
  get("[data-command]").addEventListener("change", (e) => {
    if (e.target === field("stage")) certificateChoices();
    if (e.target === field("slot")) componentChoices();
    invalidate();
  });
  get<HTMLFormElement>("[data-command]").onsubmit = (e) => {
    e.preventDefault();
    void o.act(async () => {
      sync();
      if (!detail || detail.historical)
        throw Error("Read the current operating date first.");
      const g = generation,
        started = scope(),
        selectedZone = o.zone(),
        kind = field("kind").value,
        slot = Number(field("slot").value);
      const ids = (name: string) =>
        [...(field(name) as HTMLSelectElement).selectedOptions].map(
          (x) => x.value,
        );
      let data: Record<string, unknown>;
      if (kind === "certificate") {
        const qty = detail.quantityOptions.find(
          (q) =>
            JSON.stringify([q.code, q.conversion_code]) ===
            field("quantitySpec").value,
        );
        if (!qty)
          throw Error("Choose an exact quantity specification and conversion.");
        data = {
          stage: field("stage").value,
          quantity: field("quantity").value,
          quantityCode: qty.code,
          quantityUnit: qty.unit_code,
          conversionCode: qty.conversion_code,
          previousCertificateId:
            field("previous").value === "none" ? null : field("previous").value,
          quality: field("quality").value,
          qualityEvidence: field("qualityEvidence").value,
          completedAt: await completed.instant(),
        };
      } else if (kind === "determination") {
        const component = detail.state.components.find((c) => c.slot === slot);
        if (!component) throw Error("Choose a cash component.");
        const entered = field("dueAt").value;
        due.set(component.dueAt);
        field("dueAt").value = entered;
        data = {
          slot,
          certificateId: field("certificate").value,
          dueAt: await due.instant(),
        };
      } else if (kind === "document")
        data = {
          slot,
          determinationIds: ids("determinations"),
          adjusts: ids("adjusts"),
        };
      else if (kind === "payment")
        data = {
          slot,
          amount: field("amount").value,
          allocations: [
            ...root.querySelectorAll<HTMLInputElement>("[data-allocation]"),
          ]
            .filter((i) => i.value !== "")
            .map((i) => ({
              determinationId: i.dataset.allocation!,
              amount: i.value,
            })),
        };
      else if (kind === "credit_application")
        data = {
          slot,
          payableId: field("payable").value,
          receivableId: field("receivable").value,
          amount: field("amount").value,
        };
      else throw Error("Choose an operation.");
      const body = {
        context: context(),
        tradeId: trade,
        expectedRevision: detail.state.head.revision,
        expectedVersion: detail.state.version,
        operationId: crypto.randomUUID(),
        businessKey: field("businessKey").value,
        profile: certifiedLngProfile,
        effectiveAt: await effective.instant(),
        evidence: field("evidence").value,
        ...data,
      };
      if (g !== generation || started !== scope() || selectedZone !== o.zone())
        return;
      const preview = await o.api<{
        previewHash: string;
        calculation: { data: LngCashRow; unchanged: boolean };
      }>("lng/cash/" + kind + "/preview", body);
      if (g !== generation || started !== scope() || selectedZone !== o.zone())
        return;
      reviewed = { ...body, previewHash: preview.previewHash };
      const d = preview.calculation.data,
        host = get("[data-preview]");
      host.replaceChildren();
      const lines: [string, string][] = [
        ["Review", kinds.find((k) => k[0] === kind)![1]],
        ["Reference", body.businessKey],
        ["Evidence", body.evidence],
      ];
      for (const [key, name] of [
        ["stage", "Certificate stage"],
        ["revision", "Certificate revision"],
        ["originalQuantity", "Original quantity"],
        ["grossEnergy", "Gross energy"],
        ["quality", "Quality"],
        ["roundedTotal", "Full component entitlement"],
        ["contribution", "Signed adjustment"],
        ["amount", "External cash / credit amount"],
      ] as const)
        if (d[key] !== undefined)
          lines.push([
            name,
            key === "stage"
              ? lngCashLabel("billableStage", d[key])
              : key === "quality"
                ? friendly(d[key])
                : String(d[key]),
          ]);
      if (d.dueAt)
        lines.push(["Due date", displayPaymentDate(String(d.dueAt))]);
      if (d.certificateId)
        lines.push([
          "Selected certificate",
          label(d.certificateId, detail.state.certificates),
        ]);
      if (d.allocations)
        for (const a of d.allocations as LngCashRow[])
          lines.push([
            "Allocation",
            `${label(a.determinationId, detail.state.determinations)} · ${a.amount} ${detail.display.currency}`,
          ]);
      if (preview.calculation.unchanged)
        lines.push([
          "Existing fact",
          "Identical business fact already recorded.",
        ]);
      for (const [name, value] of lines) {
        const dt = document.createElement("dt"),
          dd = document.createElement("dd");
        dt.textContent = name;
        dd.textContent = value;
        host.append(dt, dd);
      }
      sync();
      o.changed();
    });
  };
  get<HTMLButtonElement>("[data-record]").onclick = () =>
    void o.act(async () => {
      sync();
      if (!reviewed) throw Error("Review the current operation first.");
      const body = reviewed,
        g = generation,
        started = scope();
      try {
        await o.queue({
          path: "lng/cash/" + field("kind").value,
          operationId: String(body.operationId),
          body,
          label: "LNG " + kinds.find((k) => k[0] === field("kind").value)![1],
        });
      } catch (error) {
        if (
          g === generation &&
          started === scope() &&
          [
            "lng_cash_conflict",
            "lng_cash_context",
            "lng_cash_preview_changed",
          ].includes((error as { code?: string }).code ?? "")
        ) {
          reviewed = undefined;
          get("[data-message]").textContent =
            "The reviewed certificate or cash changed. Read the current operating date and review again.";
          sync();
          o.changed();
        }
        throw error;
      }
    });
  return {
    async open(
      id: string,
      businessDate?: string,
      view: "delivery" | "cash" = "delivery",
    ) {
      trade = id;
      mode = view;
      generation++;
      readScope = "";
      detail = undefined;
      reviewed = undefined;
      dirty = false;
      root.hidden = false;
      o.host().append(root);
      get("[data-title]").textContent =
        mode === "delivery"
          ? "LNG custody certificates"
          : "LNG billing and corrections";
      get<HTMLFormElement>("[data-command]").reset();
      effective.clear();
      completed.clear();
      due.clear();
      get("[data-preview]").replaceChildren();
      clearSummary();
      field("businessDate").value = historical()
        ? String(o.retained()?.effectiveOn ?? "")
        : (businessDate ?? dates.get(key()) ?? "");
      sync();
      if (field("businessDate").value) await refresh();
      else
        get("[data-message]").textContent =
          "Choose an operating business date to read certificates and cash.";
    },
    reset() {
      clearSummary();
      generation++;
      readScope = "";
      detail = undefined;
      reviewed = undefined;
      dirty = false;
      root.hidden = true;
      document.getElementById("editor-shelf")!.append(root);
    },
    sync,
    businessDate: () =>
      !root.hidden && detail && readScope === scope()
        ? String(detail.context.effectiveOn)
        : undefined,
    unsaved: () => dirty || !!reviewed,
  };
}
