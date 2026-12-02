import {
  lngCashLabel,
  lngQuantityLabels,
  type LngQuantityChoice,
} from "./lng-cash-labels.js";
import { displayExactInstant, friendly } from "./market-view.js";
import { displayPaymentDate } from "./payment-date.js";
import {
  renderDataGrid,
  emptyGridLayout,
  type GridHandle,
} from "./data-grid.js";
export type LngCashRow = Record<string, unknown>;
type Balance = {
  determinationId: string;
  documentId: string | null;
  amount: string;
  paid: string;
  applied: string;
  open: string;
  dueAt: string;
};
export type LngCashRead = {
  context: Record<string, unknown>;
  at: string;
  historical: boolean;
  display: { quantityUnit: string; currency: string };
  state: {
    version: number;
    canWrite: boolean;
    head: LngCashRow;
    contract: LngCashRow;
    components: {
      slot: number;
      role: string;
      stage: string;
      basis: string;
      amount: string;
      direction: number;
      dueAt: string;
    }[];
    certificates: LngCashRow[];
    determinations: LngCashRow[];
    documents: LngCashRow[];
    cashPayments: LngCashRow[];
    creditApplications: LngCashRow[];
  };
  quantityOptions: LngQuantityChoice[];
  physical: {
    forecastEnergy: string;
    loadEnergy: string | null;
    dischargeEnergy: string | null;
  };
  cash: {
    determined: string;
    paid: string;
    payable: string;
    receivable: string;
    unissuedPayable: string;
    unissuedReceivable: string;
    components: {
      slot: number;
      determined: string;
      paid: string;
      payable: string;
      receivable: string;
      balances: Balance[];
    }[];
  };
};
const node = <K extends keyof HTMLElementTagNameMap>(tag: K, text?: string) => {
  const n = document.createElement(tag);
  if (text !== undefined) n.textContent = text;
  return n;
};

// Values are already calculated by the authorized backend. This view preserves
// gross obligations and the separate custody histories without netting in TS.
export function renderLngCashSummary(
  host: HTMLElement,
  detail: LngCashRead,
  zone: string,
  mode: "delivery" | "cash",
  scope: string,
) {
  const expanded = new Set(
    [...host.querySelectorAll<HTMLDetailsElement>("details[open]")].map(
      (d) => d.dataset.section,
    ),
  );
  host.replaceChildren();
  host.className = "indexed-crude-summary";
  const grids: GridHandle[] = [];
  const { state: s, physical: p, cash, display } = detail;
  const label = (id: unknown, rows: LngCashRow[]) =>
    String(rows.find((r) => r.id === id)?.business_key ?? id);
  const role = (slot: unknown) =>
    friendly(s.components.find((c) => c.slot === slot)?.role ?? String(slot));
  const quantityLabels = lngQuantityLabels(
    detail.quantityOptions,
    display.quantityUnit,
  );
  const quantity = (row: LngCashRow) => {
    const label = quantityLabels.get(
      JSON.stringify([row.quantity_code, row.conversion_code]),
    );
    if (!label)
      throw Error(
        "The certificate quantity reference is missing. Read the operating context again.",
      );
    return label;
  };
  const instant = (value: unknown) => displayExactInstant(String(value), zone);
  function facts(title: string, values: [string, string][]) {
    const section = node("section"),
      dl = node("dl");
    section.className = "card";
    dl.className = "lifecycle-review-facts";
    section.append(node("h4", title), dl);
    for (const [name, value] of values)
      dl.append(node("dt", name), node("dd", value));
    return section;
  }
  function history(key: string, title: string) {
    const section = node("details");
    section.className = "card";
    section.dataset.section = key;
    section.open = expanded.has(key);
    section.append(node("summary", title));
    host.append(section);
    return section;
  }
  function table(
    parent: HTMLElement,
    key: string,
    title: string,
    headers: string[],
    rows: string[][],
    numeric: number[] = [],
  ) {
    parent.append(node("h4", title));
    if (!rows.length) {
      parent.append(node("p", "No records in this operating context."));
      return;
    }
    const wrap = node("div"),
      record = node("div");
    wrap.dataset.lngTable = key;
    wrap.setAttribute("aria-label", title);
    record.dataset.lngRecord = key;
    parent.append(wrap, record);
    grids.push(
      renderDataGrid(
        wrap,
        "lng-cash-" + key,
        scope,
        headers,
        rows,
        numeric,
        () => false,
        {
          keys: headers,
          layout: emptyGridLayout(),
          onLayout() {},
          pageSize: 25,
          onRowOpen: (index) => {
            record.replaceChildren(
              facts(
                title,
                headers.map((header, column) => [header, rows[index][column]]),
              ),
            );
          },
          onRowEscape: () => record.replaceChildren(),
        },
      ),
    );
  }
  const cards = node("div");
  cards.className = "indexed-crude-cards";
  host.append(cards);
  cards.append(
    facts("Cargo energy · " + display.quantityUnit, [
      ["Booked forecast", p.forecastEnergy],
      ["Latest load certificate", p.loadEnergy ?? "Not recorded"],
      ["Latest discharge certificate", p.dischargeEnergy ?? "Not recorded"],
    ]),
    facts("Cash · " + display.currency, [
      ["Determined", cash.determined],
      ["External cash", cash.paid],
      ["Issued payable", cash.payable],
      ["Issued receivable", cash.receivable],
      ["Unissued payable", cash.unissuedPayable],
      ["Unissued receivable", cash.unissuedReceivable],
    ]),
    facts("Independent contractual clauses", [
      [
        "Billable stage",
        lngCashLabel("billableStage", s.contract.billable_stage),
      ],
      ["Title clause", lngCashLabel("titleClause", s.contract.title_clause)],
      ["Risk clause", lngCashLabel("riskClause", s.contract.risk_clause)],
    ]),
  );
  host.append(
    node(
      "p",
      "Certificates retain measurements and quality independently. Only conforming certificates can determine cash in this profile. Negative cash is payable or paid; positive cash is receivable or received.",
    ),
  );
  const certificates = history(
    "certificates",
    "Load and discharge certificate history · " + s.certificates.length,
  );
  certificates.open = mode === "delivery" || expanded.has("certificates");
  table(
    certificates,
    "certificates",
    "Custody certificates",
    [
      "Reference / revision",
      "Stage",
      "Original quantity / basis",
      "Gross energy · " + display.quantityUnit,
      "Quality",
      "Completed",
      "Quality evidence",
    ],
    s.certificates.map((r) => [
      `${r.business_key} · ${r.revision}`,
      lngCashLabel("billableStage", r.stage),
      `${r.original_quantity} · ${quantity(r)}`,
      String(r.gross_energy),
      friendly(r.quality),
      instant(r.completed_at),
      String(r.quality_evidence),
    ]),
    [3],
  );
  const obligations = history(
    "obligations",
    "Component obligations and issued documents",
  );
  obligations.open = mode === "cash" || expanded.has("obligations");
  table(
    obligations,
    "terms",
    "Independent cash terms",
    [
      "Component",
      "Certificate",
      "Basis",
      "Rate / amount",
      "Direction",
      "Initial due",
    ],
    s.components.map((c) => [
      friendly(c.role),
      lngCashLabel("billableStage", c.stage),
      lngCashLabel("basis", c.basis),
      c.amount,
      c.direction === -1 ? "Pay" : "Receive",
      displayPaymentDate(c.dueAt),
    ]),
    [3],
  );
  table(
    obligations,
    "obligations",
    "Gross obligations · " + display.currency,
    [
      "Component",
      "Determination",
      "Document",
      "Contribution",
      "Paid",
      "Applied credit",
      "Open",
      "Due",
    ],
    cash.components.flatMap((c) =>
      c.balances.map((b) => [
        role(c.slot),
        label(b.determinationId, s.determinations),
        b.documentId ? label(b.documentId, s.documents) : "Unissued",
        b.amount,
        b.paid,
        b.applied,
        b.open,
        displayPaymentDate(b.dueAt),
      ]),
    ),
    [3, 4, 5, 6],
  );
  const determinations = history(
    "determinations",
    "Certificate-linked cash determinations · " + s.determinations.length,
  );
  table(
    determinations,
    "determinations",
    "Determination evidence",
    [
      "Reference",
      "Component",
      "Certificate",
      "Full entitlement",
      "Contribution",
      "Effective",
      "Evidence",
    ],
    s.determinations.map((d) => [
      String(d.business_key),
      role(d.slot),
      label(d.certificate_id, s.certificates),
      String(d.rounded_total),
      String(d.contribution),
      instant(d.effective_at),
      String(d.evidence),
    ]),
    [3, 4],
  );
  table(
    obligations,
    "documents",
    "Issued documents",
    ["Reference", "Component", "Effective", "Evidence"],
    s.documents.map((d) => [
      String(d.business_key),
      role(d.slot),
      instant(d.effective_at),
      String(d.evidence),
    ]),
  );
  table(
    obligations,
    "document-items",
    "Document determinations",
    ["Document", "Determination"],
    s.documents.flatMap((d) =>
      (d.determinations as string[]).map((id) => [
        String(d.business_key),
        label(id, s.determinations),
      ]),
    ),
  );
  table(
    obligations,
    "adjustments",
    "Document adjustments",
    ["Document", "Adjusts document"],
    s.documents.flatMap((d) =>
      (d.adjusts as string[]).map((id) => [
        String(d.business_key),
        label(id, s.documents),
      ]),
    ),
  );
  const payments = history("payments", "External cash and credit applications");
  table(
    payments,
    "payments",
    "External payments · " + display.currency,
    ["Reference", "Component", "Amount", "Effective", "Evidence"],
    s.cashPayments.map((r) => [
      String(r.business_key),
      role(r.slot),
      String(r.amount),
      instant(r.effective_at),
      String(r.evidence),
    ]),
    [2],
  );
  table(
    payments,
    "allocations",
    "Payment allocations · " + display.currency,
    ["Payment", "Determination", "Amount"],
    s.cashPayments.flatMap((r) =>
      (r.allocations as LngCashRow[]).map((a) => [
        String(r.business_key),
        label(a.determinationId, s.determinations),
        String(a.amount),
      ]),
    ),
    [2],
  );
  table(
    payments,
    "credits",
    "Applied credits · " + display.currency,
    ["Reference", "Component", "Payable", "Receivable", "Amount", "Evidence"],
    s.creditApplications.map((r) => [
      String(r.business_key),
      role(r.slot),
      label(r.payable_id, s.determinations),
      label(r.receivable_id, s.determinations),
      String(r.amount),
      String(r.evidence),
    ]),
    [4],
  );
  return () => {
    for (const grid of grids) grid.destroy();
  };
}
