import { displayExactInstant } from "./market-view.js";
import { displayPaymentDate } from "./payment-date.js";

export type IndexedRow = Record<string, unknown>;
type Balance = {
  determinationId: string;
  documentId: string | null;
  amount: string;
  paid: string;
  applied: string;
  open: string;
  dueAt: string;
};
export type IndexedCrudeRead = {
  context: Record<string, unknown>;
  at: string;
  historical: boolean;
  display: { quantityUnit: string; currency: string };
  state: {
    version: number;
    canWrite: boolean;
    head: IndexedRow;
    assessment: IndexedRow;
    delivery?: IndexedRow;
    receipts: IndexedRow[];
    determinations: IndexedRow[];
    documents: IndexedRow[];
    invoices: IndexedRow[];
    cashPayments: IndexedRow[];
    creditApplications: IndexedRow[];
  };
  physical: { accepted: string; remaining: string; owned: string };
  cash: {
    currency: string;
    payable: string;
    receivable: string;
    paid: string;
    unissuedPayable: string;
    unissuedReceivable: string;
    balances: Balance[];
  };
  fee: null | {
    invoiced: string;
    paid: string;
    uninvoiced: string;
    invoices: {
      invoiceId: string;
      amount: string;
      paid: string;
      open: string;
      dueAt: string;
    }[];
  };
};
const node = <K extends keyof HTMLElementTagNameMap>(tag: K, text?: string) => {
  const n = document.createElement(tag);
  if (text !== undefined) n.textContent = text;
  return n;
};

/** Shared read-only presentation. Every quantity, price and cash amount comes
 * from the authorized server read; this component never totals or nets them. */
export function renderIndexedCrudeSummary(
  host: HTMLElement,
  detail: IndexedCrudeRead,
  zone: string,
) {
  const expanded = new Set(
    [
      ...host.querySelectorAll<HTMLDetailsElement>(
        "details[open][data-indexed-section]",
      ),
    ].map((d) => d.dataset.indexedSection),
  );
  host.replaceChildren();
  host.classList.add("indexed-crude-summary");
  const { state: s, physical, cash, fee, display } = detail;
  const label = (id: unknown, rows: IndexedRow[]) =>
    String(rows.find((r) => r.id === id)?.business_key ?? id);
  const instant = (value: unknown) => displayExactInstant(String(value), zone);
  function facts(title: string, values: [string, string][]) {
    const section = node("section"),
      list = node("dl");
    section.className = "card";
    list.className = "lifecycle-review-facts";
    section.append(node("h4", title), list);
    for (const [name, value] of values)
      list.append(node("dt", name), node("dd", value));
    return section;
  }
  function history(key: string, title: string) {
    const section = node("details");
    section.className = "card";
    section.dataset.indexedSection = key;
    section.open = expanded.has(key);
    section.append(node("summary", title));
    host.append(section);
    return section;
  }
  function table(
    parent: HTMLElement,
    title: string,
    headers: string[],
    rows: string[][],
  ) {
    const section = node("section");
    section.append(node("h4", title));
    parent.append(section);
    if (!rows.length) {
      const empty = node("p", "No records in the selected operating context.");
      empty.className = "empty-state";
      section.append(empty);
      return;
    }
    const wrap = node("div"),
      t = node("table");
    wrap.className = "indexed-crude-table";
    wrap.tabIndex = 0;
    wrap.setAttribute("role", "region");
    wrap.setAttribute("aria-label", title);
    t.setAttribute("aria-label", title);
    const head = t.createTHead().insertRow();
    for (const text of headers) {
      const th = node("th", text);
      th.scope = "col";
      head.append(th);
    }
    const body = t.createTBody();
    for (const row of rows) {
      const tr = body.insertRow();
      for (const text of row) tr.insertCell().textContent = text;
    }
    wrap.append(t);
    section.append(wrap);
  }
  const cards = node("div");
  cards.className = "indexed-crude-cards";
  host.append(cards);
  cards.append(
    facts("Owned inventory · " + display.quantityUnit, [
      ["Accepted", physical.accepted],
      ["Contract remaining", physical.remaining],
      ["Owned", physical.owned],
    ]),
    facts("Consideration cash · " + display.currency, [
      ["Issued payable", cash.payable],
      ["Issued receivable", cash.receivable],
      ["External cash", cash.paid],
      ["Unissued payable", cash.unissuedPayable],
      ["Unissued receivable", cash.unissuedReceivable],
    ]),
    facts("Booked payment dates", [
      [
        "Provisional",
        displayPaymentDate(String(s.assessment.provisional_due_at)),
      ],
      ["Final", displayPaymentDate(String(s.assessment.final_due_at))],
    ]),
  );
  const note = node(
    "p",
    "Cash is signed: negative amounts are payable or paid; positive amounts are receivable or received. Issued obligations and unissued determinations are shown separately.",
  );
  note.className = "field-help";
  host.append(note);
  const receipts = history(
    "receipts",
    "Accepted receipts · " + s.receipts.length,
  );
  table(
    receipts,
    "Receipt evidence",
    ["Reference", "Volume · " + display.quantityUnit, "Effective", "Evidence"],
    s.receipts.map((r) => [
      String(r.business_key),
      String(r.quantity),
      instant(r.effective_at),
      String(r.evidence),
    ]),
  );
  const prices = history(
    "pricing",
    "Price determinations and retained evidence · " + s.determinations.length,
  );
  table(
    prices,
    "Price determinations",
    [
      "Reference",
      "Receipt",
      "Stage",
      "Exact unit price · " +
        display.currency +
        " / " +
        String(s.head.quote_multiplier) +
        " " +
        display.quantityUnit,
      "Signed contribution · " + display.currency,
      "Due date",
      "Evidence",
    ],
    s.determinations.map((d) => {
      const price = d.price as IndexedRow;
      return [
        String(d.business_key),
        label(d.receipt_id, s.receipts),
        d.stage === 1 ? "Provisional" : "Final",
        `${price.numerator} / ${price.denominator}`,
        String(d.contribution),
        displayPaymentDate(String(d.due_at)),
        String(d.evidence),
      ];
    }),
  );
  table(
    prices,
    "Retained price evidence",
    [
      "Determination",
      "Observation time",
      "Observed price",
      "Observation receipt",
    ],
    s.determinations.flatMap((d) => {
      const observations = d.observations as IndexedRow[];
      return observations.length
        ? observations.map((v) => [
            String(d.business_key),
            instant(v.observedAt),
            String(v.value),
            String(v.observation_id),
          ])
        : [[String(d.business_key), "Booked provisional price", "—", "—"]];
    }),
  );
  const obligations = history(
    "cash",
    "Documents and gross obligations · " + s.documents.length,
  );
  table(
    obligations,
    "Gross obligations · " + display.currency,
    [
      "Determination",
      "Stage",
      "Issued document",
      "Contribution",
      "Paid",
      "Applied credit",
      "Open",
      "Due",
    ],
    cash.balances.map((b) => [
      label(b.determinationId, s.determinations),
      s.determinations.find((d) => d.id === b.determinationId)?.stage === 1
        ? "Provisional"
        : "Final",
      b.documentId ? label(b.documentId, s.documents) : "Unissued",
      b.amount,
      b.paid,
      b.applied,
      b.open,
      displayPaymentDate(b.dueAt),
    ]),
  );
  table(
    obligations,
    "Issued documents",
    ["Reference", "Determinations", "Adjusts", "Effective", "Evidence"],
    s.documents.map((d) => [
      String(d.business_key),
      (d.determinations as string[])
        .map((id) => label(id, s.determinations))
        .join(", "),
      (d.adjusts as string[]).map((id) => label(id, s.documents)).join(", ") ||
        "—",
      instant(d.effective_at),
      String(d.evidence),
    ]),
  );
  const payments = history(
    "payments",
    "External cash and reviewed credits · " +
      (s.cashPayments.length + s.creditApplications.length),
  );
  table(
    payments,
    "External cash history · " + display.currency,
    [
      "Reference",
      "Obligation allocations",
      "Signed amount",
      "Effective",
      "Evidence",
    ],
    s.cashPayments.map((p) => [
      String(p.business_key),
      p.allocations
        ? (p.allocations as IndexedRow[])
            .map(
              (a) =>
                `${label(a.determinationId, s.determinations)}: ${a.amount}`,
            )
            .join("; ")
        : label(p.determination_id, s.determinations),
      String(p.amount),
      instant(p.effective_at),
      String(p.evidence),
    ]),
  );
  table(
    payments,
    "Reviewed credit history · " + display.currency,
    ["Reference", "Payable", "Receivable", "Amount", "Effective", "Evidence"],
    s.creditApplications.map((a) => [
      String(a.business_key),
      label(a.payable_id, s.determinations),
      label(a.receivable_id, s.determinations),
      String(a.amount),
      instant(a.effective_at),
      String(a.evidence),
    ]),
  );
  if (fee) {
    const fees = history(
      "fee",
      "Separate fixed handling fee · " + display.currency,
    );
    fees.append(
      facts("Fee cash", [
        ["Invoiced", fee.invoiced],
        ["External cash", fee.paid],
        ["Uninvoiced", fee.uninvoiced],
      ]),
    );
    table(
      fees,
      "Fee invoices",
      ["Invoice", "Amount", "Paid", "Open", "Due"],
      fee.invoices.map((i) => [
        label(i.invoiceId, s.invoices),
        i.amount,
        i.paid,
        i.open,
        displayPaymentDate(i.dueAt),
      ]),
    );
  }
}
