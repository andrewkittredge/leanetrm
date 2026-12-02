import { evidenceText } from "./evidence-display.js";
import {
  sideCalendar,
  referenceCalendarChoices,
  type CalendarLocks,
} from "./side-calendar.js";
import { ppaQuantityEditor } from "./ppa-quantity-editor.js";
import { componentQuantity } from "./ppa-view.js";
import { referenceName, friendly } from "./market-view.js";
import type {
  Catalog,
  Member,
  Quantity,
  Side,
  Template,
  DataRow,
  PriceSettlement,
  Slot,
} from "./ppa-contract.js";
import type { PaymentInput } from "./swap-contract.js";
import { decorateSideCard, alignSideCard } from "./side-card.js";
import {
  ppaSideLabel,
  ppaSideName,
  quantityChoices,
} from "./ppa-side-label.js";
export const code = (r: DataRow, key = "code") => String(r[key] ?? "");
export const choices = (rows: DataRow[]) =>
  rows.map((r) => ({
    value: code(r),
    label: referenceName(code(r, "name"), code(r)),
  }));
export function readSettlementChoice(
  curveKind: string,
  mode: string,
  index: string,
): PriceSettlement | null {
  if (curveKind === "interval" || curveKind === "shaped") return null;
  if (curveKind !== "period") throw Error("Choose a supported price curve.");
  if (mode === "curve_target")
    return { mode, index: null, projectionPolicy: null };
  if (mode === "override") {
    if (!index) throw Error("Choose the override settlement index.");
    return { mode, index, projectionPolicy: "forward_curve_no_basis_v1" };
  }
  throw Error("Choose the period price settlement rule.");
}
export function selectChoices(
  node: HTMLSelectElement,
  rows: { value: string; label: string }[],
  value = "",
) {
  node.replaceChildren(
    new Option("Choose…", ""),
    ...rows.map((r) => new Option(r.label, r.value)),
  );
  node.value = value;
}
export function componentEditor(
  host: HTMLElement,
  catalog: Catalog,
  template: Template["members"][number],
  index: number,
  changed: () => void,
  zone: () => string,
  initial?: Member,
  composition?: {
    delivery: () => { clock: string; cadence: string };
    links: () => Slot[];
  },
) {
  const prefix = `ppa-component-${index}`;
  host.className = "card ppa-component";
  host.dataset.role = template.role;
  // Only static labels and generated numeric IDs enter markup; reference values use text/Option nodes.
  host.innerHTML = `<h3></h3><p class="ppa-link field-help"></p><div class="schedule-fields">
 <label data-section="quantity-choice">Amendment quantity source<select data-field="quantity-choice"></select></label><details class="ppa-retained-quantity" hidden><summary>Retained component quantity</summary><pre class="ppa-evidence"></pre></details><label>Component type<select data-field="side-kind"></select></label><label>Direction<select data-field="coefficient"><option value="">Choose…</option><option value="1">Receive</option><option value="-1">Pay</option></select></label>
 <label data-section="location">Delivery location<select data-field="location"></select></label>
 <label data-section="fixed">Fixed price convention<select data-field="price-kind"></select></label>
 <label data-section="priced">Price quantity specification<select data-field="price-quantity"></select></label>
 <label data-section="priced">Quote multiplier<input data-field="multiplier" inputmode="decimal"></label>
 <label data-section="flat">Contract price<input data-field="price" inputmode="decimal"></label>
 <label data-section="escalated">Initial price<input data-field="initial-price" inputmode="decimal"></label>
 <label data-section="escalated">Annual escalation rate<input data-field="rate" inputmode="decimal"></label>
 <label data-section="escalated">Anniversary base date<input data-field="base-date" type="date"></label>
 <label data-section="escalated">Compounding convention<select data-field="basis"></select></label>
 <label data-section="stepped">Price steps · one operating date,price per line<textarea data-field="steps" rows="3" placeholder="2031-11-01,40"></textarea></label>
 <label data-section="indexed">Price curve<select data-field="curve"></select></label>
 <label data-section="period-settlement">Settlement index rule<select data-field="settlement-mode"><option value="">Choose…</option><option value="curve_target">Curve target index</option><option value="override">Different index · project without basis</option></select></label>
 <label data-section="override-settlement">Override settlement index<select data-field="settlement-index"></select><span class="field-help">Projection uses the curve's forward marks. Basis to the selected index is unmodelled.</span></label>
 <label data-section="indexed">Index multiplier<input data-field="index-multiplier" inputmode="decimal"></label>
 <label data-section="indexed">Index adder<input data-field="adder" inputmode="decimal"></label>
 <label data-section="attribute">Attribute quantity specification<select data-field="attribute-quantity"></select></label>
 <label data-section="certificate">Certificates per energy unit<input data-field="conversion" inputmode="decimal"></label>
 <label data-section="certificate">Eligibility<select data-field="eligibility"></select></label>
 <label data-section="certificate">Holding policy<select data-field="holding"></select></label>
 <label data-section="certificate">Disposition<select data-field="disposition"></select></label>
 <label data-section="capacity">Capacity entitlement rule<select data-field="capacity-rule"></select></label>
 </div><h4>Payment dates · original delivery periods</h4><div class="schedule-fields">
 <label>Frequency<select data-field="frequency"></select></label><label>Date rule<select data-field="payment-rule"></select></label>
 <label>Days / day of following month<input data-field="payment-number" type="number" min="0" max="366"></label>
 <label data-section="lag">Day basis<select data-field="day-basis"></select></label>
 <label data-section="next">Short month<select data-field="short-month"></select></label>
 <label>Adjustment<select data-field="adjustment"></select></label>
</div>`;
  const field = (name: string) =>
    host.querySelector<
      HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement
    >(`[data-field="${name}"]`)!;
  const value = (name: string) => {
    const v = field(name).value;
    if (!v)
      throw Error(
        `Complete ${ppaSideLabel(template.role)}: ${friendly(name)}.`,
      );
    return v;
  };
  host.querySelector("h3")!.textContent = ppaSideLabel(template.role);
  decorateSideCard(
    host,
    host.querySelector("h3")!,
    ppaSideLabel(template.role),
    template.sideKind === "energy"
      ? "gas"
      : template.sideKind === "fixed"
        ? "cash"
        : "fee",
  );
  host.querySelector(".ppa-link")!.textContent = template.linkedSlots.length
    ? `Quantity follows ${template.linkedSlots.map((s) => ppaSideName(s.role, s.ordinal)).join(", ")}. Positive quantities retain their units; direction signs the value.`
    : "Uses the explicitly selected delivery quantity. Direction signs the value.";
  host
    .querySelectorAll<HTMLInputElement>("input,select,textarea")
    .forEach((n) => {
      n.id = prefix + "-" + n.dataset.field;
      n.autocomplete = "off";
    });
  const pick = (name: string, rows: { value: string; label: string }[]) =>
    selectChoices(field(name) as HTMLSelectElement, rows);
  const enums = (name: string, values: string[]) =>
    pick(
      name,
      values.map((value) => ({ value, label: friendly(value) })),
    );
  pick("location", choices(catalog.references.locations));
  pick(
    "price-quantity",
    quantityChoices(
      [
        ...catalog.references.quantityGroups.energy,
        ...catalog.references.quantityGroups.certificate,
        ...catalog.references.quantityGroups.capacity,
      ],
      catalog.references.units,
    ),
  );
  pick(
    "attribute-quantity",
    choices(
      template.sideKind === "certificate"
        ? catalog.references.quantityGroups.certificate
        : catalog.references.quantityGroups.capacity,
    ),
  );
  enums("quantity-choice", ["retained", "selected"]);
  field("quantity-choice").value = initial ? "retained" : "selected";
  if (initial && !template.linkedSlots.length) {
    host.querySelector<HTMLElement>(".ppa-retained-quantity")!.hidden = false;
    host.querySelector(".ppa-retained-quantity pre")!.textContent =
      evidenceText(initial.side.quantity);
  }
  enums("side-kind", template.sideKinds);
  field("side-kind").value =
    initial?.side.kind ??
    (template.sideKinds.length === 1 ? template.sideKinds[0] : "");
  enums(
    "price-kind",
    catalog.priceKinds.filter((k) => k !== "indexed"),
  );
  pick("curve", choices(catalog.definitionsMetadata.priceCurves));
  pick("settlement-index", choices(catalog.references.priceIndices));
  const selectedCurve = () =>
    catalog.definitionsMetadata.priceCurves.find(
      (c) => code(c) === field("curve").value,
    );
  const policies = catalog.authoringPolicies;
  for (const [name, values] of [
    ["basis", policies.escalationBases],
    ["eligibility", policies.certificateEligibility],
    ["holding", policies.certificateHolding],
    ["disposition", policies.certificateDisposition],
    ["capacity-rule", policies.capacityRules],
  ] as const)
    enums(name, values);
  const pay = catalog.paymentOptions;
  for (const [name, rows] of [
    ["frequency", pay.frequencies],
    ["payment-rule", pay.rules],
    ["day-basis", pay.dayBases],
    ["short-month", pay.shortMonths],
    ["adjustment", pay.adjustments],
  ] as const)
    pick(name, rows);
  const sideQuantity = composition
    ? ppaQuantityEditor(
        host,
        catalog,
        template,
        prefix,
        composition.delivery,
        composition.links,
        initial?.side.quantity,
      )
    : undefined;
  const calendar = sideCalendar({
    zone: zone,
    id: prefix + "-holiday-calendar",
    choices: () => referenceCalendarChoices(catalog.sideCalendars),
    purposes: () => ({
      delivery:
        (sideQuantity?.kind() ??
          (template.linkedSlots.length
            ? "slots"
            : initial?.side.quantity.kind)) !== "slots",
      observation: field("side-kind").value === "indexed",
      payment: true,
    }),
    locked: () => {
      const product = sideQuantity?.product();
      return product?.calendar
        ? ({ delivery: product.calendar } as unknown as CalendarLocks)
        : {};
    },
    changed,
  });
  calendar.restore(initial?.side.calendarPolicy);
  const [terms, payment] = host.querySelectorAll<HTMLElement>(
    ":scope>.schedule-fields",
  );
  const row = (name: string) => field(name).closest("label")!;
  alignSideCard(host, {
    direction: [row("coefficient")],
    product: [row("side-kind"), row("location"), calendar.element],
    quantity: [
      ...host.querySelectorAll<HTMLElement>(".ppa-side-quantity"),
      row("quantity-choice"),
      host.querySelector<HTMLElement>(".ppa-retained-quantity")!,
    ],
    price: [terms],
    payment: [host.querySelector<HTMLElement>("h4")!, payment],
  });
  function sync(busy = false) {
    sideQuantity?.sync(busy);
    calendar.sync(busy);
    const kind = field("side-kind").value,
      price = field("price-kind").value,
      rule = field("payment-rule").value;
    const active: Record<string, boolean> = {
      "quantity-choice":
        !composition && !!initial && !template.linkedSlots.length,
      location: kind === "energy",
      fixed: kind === "fixed",
      priced: kind === "fixed" || kind === "indexed",
      flat: kind === "fixed" && price === "flat",
      escalated: kind === "fixed" && price === "escalated",
      stepped: kind === "fixed" && price === "stepped",
      indexed: kind === "indexed",
      attribute: kind === "certificate" || kind === "capacity",
      certificate: kind === "certificate",
      capacity: kind === "capacity",
      lag: rule === "days_after_period_end",
      next: rule === "day_of_following_month",
    };
    active["period-settlement"] =
      kind === "indexed" && selectedCurve()?.kind === "period";
    active["override-settlement"] =
      active["period-settlement"] &&
      field("settlement-mode").value === "override";
    for (const label of host.querySelectorAll<HTMLElement>("[data-section]")) {
      label.hidden = !active[label.dataset.section!];
      label
        .querySelectorAll<HTMLInputElement>("input,select,textarea")
        .forEach((n) => (n.disabled = busy || !!label.hidden));
    }
  }
  function read(quantity: Quantity): Member {
    calendar.check();
    const rule = value("payment-rule"),
      lag = rule === "days_after_period_end",
      adjustment = value("adjustment"),
      dayBasis = lag ? value("day-basis") : null;
    const payment = {
      frequency: value("frequency"),
      rule,
      days: lag ? Number(value("payment-number")) : null,
      dayOfMonth: lag ? null : Number(value("payment-number")),
      dayBasis,
      shortMonth: lag ? null : value("short-month"),
      adjustment,
      calendar: null,
      implementation: pay.implementation,
    } as PaymentInput;
    const kind = value("side-kind"),
      side: Side = {
        calendarPolicy: calendar.read(),
        kind,
        quantity: sideQuantity
          ? sideQuantity.read()
          : componentQuantity<Quantity>(
              template.linkedSlots.length
                ? {
                    kind: "slots",
                    slots: template.linkedSlots,
                    sources: [],
                    assets: [],
                    stage: null,
                    capacity: null,
                    energy: null,
                    hours: null,
                  }
                : quantity,
              initial?.side.quantity,
              initial ? value("quantity-choice") : "selected",
            ),
        paymentRule: payment,
        location: kind === "energy" ? value("location") : null,
        fixedPrice: null,
        indexPrice: null,
        attribute: null,
      };
    if (side.quantity.kind === "profile") {
      if (!side.quantity.hours)
        throw Error("Choose the profile hours for this side.");
      side.quantity = {
        ...side.quantity,
        hours: { ...side.quantity.hours, calendar: null },
      };
    }
    if (kind === "fixed") {
      const mode = value("price-kind");
      side.fixedPrice = {
        kind: mode,
        quantity: value("price-quantity"),
        multiplier: value("multiplier"),
        price:
          mode === "stepped"
            ? null
            : value(mode === "escalated" ? "initial-price" : "price"),
        rate: mode === "escalated" ? value("rate") : null,
        baseDate: mode === "escalated" ? value("base-date") : null,
        basis: mode === "escalated" ? value("basis") : null,
        steps:
          mode === "stepped"
            ? value("steps")
                .split("\n")
                .filter(Boolean)
                .map((line) => {
                  const parts = line.split(",");
                  if (parts.length !== 2)
                    throw Error(
                      "Write each price step as operating date,price.",
                    );
                  return { from: parts[0].trim(), price: parts[1].trim() };
                })
            : [],
      };
    }
    if (kind === "indexed")
      side.indexPrice = {
        curve: value("curve"),
        quantity: value("price-quantity"),
        multiplier: value("multiplier"),
        indexMultiplier: value("index-multiplier"),
        adder: value("adder"),
        settlement: readSettlementChoice(
          String(selectedCurve()?.kind ?? ""),
          field("settlement-mode").value,
          field("settlement-index").value,
        ),
      };
    if (kind === "certificate" || kind === "capacity")
      side.attribute = {
        quantity: value("attribute-quantity"),
        conversion: kind === "certificate" ? value("conversion") : null,
        eligibility: kind === "certificate" ? value("eligibility") : null,
        holding: kind === "certificate" ? value("holding") : null,
        disposition: kind === "certificate" ? value("disposition") : null,
        rule: kind === "capacity" ? value("capacity-rule") : null,
      };
    return {
      role: template.role,
      ordinal: template.ordinal,
      coefficient: value("coefficient"),
      side,
    };
  }
  if (initial) {
    const s = initial.side,
      p = s.paymentRule,
      f = s.fixedPrice,
      i = s.indexPrice,
      a = s.attribute;
    const values: Record<string, unknown> = {
      coefficient: initial.coefficient,
      location: s.location,
      "price-kind": f?.kind,
      "price-quantity": f?.quantity ?? i?.quantity,
      multiplier: f?.multiplier ?? i?.multiplier,
      price: f?.price,
      "initial-price": f?.price,
      rate: f?.rate,
      "base-date": f?.baseDate,
      basis: f?.basis,
      steps: f?.steps.map((p) => p.from + "," + p.price).join("\n"),
      curve: i?.curve,
      "index-multiplier": i?.indexMultiplier,
      adder: i?.adder,
      "attribute-quantity": a?.quantity,
      conversion: a?.conversion,
      eligibility: a?.eligibility,
      holding: a?.holding,
      disposition: a?.disposition,
      "capacity-rule": a?.rule,
      frequency: p.frequency,
      "payment-rule": p.rule,
      "payment-number": p.days ?? p.dayOfMonth,
      "day-basis": p.dayBasis,
      "short-month": p.shortMonth,
      adjustment: p.adjustment,
    };
    for (const [name, v] of Object.entries(values))
      field(name).value = v == null ? "" : String(v);
    field("settlement-mode").value = i?.settlement?.mode ?? "";
    field("settlement-index").value = i?.settlement?.index ?? "";
  }
  field("curve").addEventListener("change", () => {
    field("settlement-mode").value = "";
    field("settlement-index").value = "";
  });
  host.addEventListener("input", () => {
    changed();
    sync();
  });
  host.addEventListener("change", () => {
    changed();
    sync();
  });
  sync();
  function currencyChanged(currency: string) {
    const curves = catalog.definitionsMetadata.priceCurves.filter(
      (c) =>
        (c.quote as unknown as { currency_code: string })?.currency_code ===
        currency,
    );
    pick("curve", choices(curves));
    pick(
      "settlement-index",
      choices(
        catalog.references.priceIndices.filter(
          (i) => i.currency_code === currency,
        ),
      ),
    );
    for (const name of [
      "price",
      "initial-price",
      "rate",
      "adder",
      "index-multiplier",
      "multiplier",
      "steps",
    ]) {
      const input = host.querySelector<HTMLInputElement | HTMLTextAreaElement>(
        `[data-field="${name}"]`,
      );
      if (input) input.value = "";
    }
    field("settlement-mode").value = "";
    field("settlement-index").value = "";
    changed();
    sync();
  }
  return {
    read,
    sync,
    template,
    currencyChanged,
    linkedSlots: () => sideQuantity?.linkedSlots() ?? template.linkedSlots,
  };
}
