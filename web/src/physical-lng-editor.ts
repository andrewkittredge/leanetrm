import { lngCashCaptions, lngCashTerms } from "./lng-cash-labels.js";
import { sideNavigation } from "./side-navigation.js";
import {
  sideCalendar,
  referenceCalendarChoices,
  isCalendarAuthoringRefusal,
  type SideCalendarCatalogRow,
} from "./side-calendar.js";
import { displayPaymentDate, paymentDateInput } from "./payment-date.js";
import {
  lngChoices,
  lngSelection,
  lngPhysicalFields,
  type LngReferences,
} from "./lng-selection.js";
import {
  lngConvention,
  lngRequest,
  restoreLngCommand,
  certifiedLngProfile,
  type LngCertifiedCash,
  type LngProfile,
  type LngFields,
} from "./physical-lng-model.js";
import { zonedInput } from "./user-time.js";
import {
  displayExactInstant,
  displayName,
  friendly,
  referenceName,
  distinctChoices,
} from "./market-view.js";
import {
  decorateSideCard,
  alignSideCard,
  prepareSideDeck,
} from "./side-card.js";
import {
  PendingCommand,
  actorTransport,
  type RequestCommand,
} from "./pending-command.js";
type Api = <T>(path: string, body?: unknown) => Promise<T>;
type Party = { id: string; revision: number; name: string };
type Catalog = LngReferences & {
  sideCalendars: SideCalendarCatalogRow[];
  profiles: LngProfile[];
  books: { id: string; name: string }[];
  legalEntities: Party[];
  counterparties: Party[];
  canBook: boolean;
};
type Source = {
  curveName: string;
  curve: string;
  currency: string;
  energyUnit: string;
  quoteMultiplier: string;
};
type Value = {
  presentValue: string;
  currency: string;
  energyQuantity: string;
  energyUnit: string;
  sides: { role: string; presentValue: string }[];
};
type Receipt = {
  tradeId: string;
  instrumentId: string;
  operationId: string;
  revision: number;
};
type DirectoryRow = {
  tradeId: string;
  tradeReference: string;
  revision: string;
  bookName: string;
  productName: string;
  loadFacilityName: string;
  dischargeFacilityName: string;
  quantity: string;
  quantityUnit: string;
  loadFrom: string;
  dischargeTo: string;
};
const dates = [
  "loadFrom",
  "loadTo",
  "dischargeFrom",
  "dischargeTo",
  "paymentAt",
] as const;
const referenceFields = [
  ...lngPhysicalFields,
  "quantityCode",
  "quantityUnit",
  "conversionCode",
  "edition",
  "rule",
  "namedPlace",
] as const;
export function setupPhysicalLng(o: {
  api: Api;
  act: (work: () => Promise<void>) => Promise<void>;
  source: () => { snapshotId: string };
  historical: () => boolean;
  actor: () => string;
  zone: () => string;
  busy: () => boolean;
  canBook: () => boolean;
  onBooked?: (trade: string) => Promise<void>;
}) {
  const root = document.getElementById("lng-page")!;
  const select = (key: string, label: string) =>
    `<label>${label}<select id="lng-${key}" required></select></label>`;
  const date = (key: string, label: string) =>
    `<label>${label} · <span class="lng-zone"></span><input id="lng-${key}" type="datetime-local" step="1" required></label>`;
  root.innerHTML = `<section class="card"><h2>Physical LNG cargo</h2><p>Book the forecast cargo and independent cash Sides. The certified cash profile supports load/discharge certificates and billing in Delivery and Billing & corrections.</p>
 <form id="lng-form"><fieldset><legend>Trade details</legend><div class="schedule-fields">${select("book", "Book")}${select("entity", "Legal entity")}${select("party", "Counterparty")}</div></fieldset>
 <article id="lng-cargo-side" class="instrument-side"><h3>Physical cargo Side</h3><fieldset><legend>Physical parameters</legend><div class="schedule-fields">${select("commodity", "Commodity")}${select("product", "Product")}${select("loadFacility", "Loading terminal")}${select("loadCustody", "Loading custody point")}${select("dischargeFacility", "Discharge terminal")}${select("dischargeCustody", "Discharge custody point")}${select("energyQuantityCode", "Pricing energy specification")}${select("clock", "Delivery clock")}</div><button id="lng-clear-references" type="button" class="text-button">Clear reference selections</button><p id="lng-selection-note" class="field-help" role="status"></p><dl id="lng-source"></dl></fieldset>
 <fieldset><legend>Cargo terms</legend><div class="schedule-fields">${select("profile", "Contract profile")}<label>Physical direction<select id="lng-direction" required><option value="">Choose…</option><option value="receive">Receive cargo</option><option value="deliver">Deliver cargo</option></select></label>${date("loadFrom", "Loading from")}${date("loadTo", "Loading to, exclusive")}${date("dischargeFrom", "Discharge from")}${date("dischargeTo", "Discharge to, exclusive")}<label>Forecast discharge quantity<input id="lng-quantity" inputmode="decimal" required></label>${select("quantityCode", "Input quantity specification")}${select("quantityUnit", "Input unit")}</div><div role="group" aria-label="Quantity conversion"><label><input type="radio" name="lng-conversion" value="direct" required>Direct gross discharge energy</label><label><input type="radio" name="lng-conversion" value="factor" required>Discharge mass with selected energy factor</label></div>${select("conversionCode", "Mass to gross discharge energy factor")}</fieldset>
 <fieldset><legend>Incoterms</legend><div class="schedule-fields">${select("edition", "Edition")}${select("rule", "Rule")}${select("namedPlace", "Named contractual place")}</div><p class="field-help">Saved contractual terms do not create title events or charges.</p></fieldset></article>
 <article id="lng-cash-side" class="instrument-side"><h3>Fixed consideration Side</h3><fieldset><legend>Cash terms</legend><div class="schedule-fields"><label>Cash direction<select id="lng-considerationDirection" required><option value="">Choose…</option><option value="pay">Pay consideration</option><option value="receive">Receive consideration</option></select></label><label>Fixed price<span id="lng-price-unit" class="label-unit"></span><input id="lng-fixedPrice" inputmode="decimal" required></label><label>Payment date<input id="lng-paymentAt" type="date" required></label></div></fieldset></article>
 <fieldset id="lng-certified-contract" hidden><legend>Certified cargo settlement</legend><p>Each certificate restates the full cargo. Select the billable stage independently from title and risk. Due instants are explicit; they are not inferred from Incoterms or completion. Every initial payment date must be on or after the UTC date when the discharge window ends.</p><div class="schedule-fields">${select("billableStage", "Billable certificate")}${select("quantityPolicy", "Certified quantity policy")}${select("duePolicy", "Initial due policy")}${select("correctionDuePolicy", "Correction due policy")}${select("roundingPolicy", "Cash rounding")}${select("titleClause", "Title transfer clause")}${select("riskClause", "Risk transfer clause")}${select("feeChoice", "Independent charges")}</div></fieldset>
 ${["freight", "handling"].map((role) => `<article id="lng-${role}-side" class="instrument-side" hidden><h3>${role === "freight" ? "Freight" : "Handling"} Side</h3><div class="schedule-fields">${select(role + "Stage", "Certificate stage")}${select(role + "Basis", "Charge basis")}${select(role + "Direction", "Cash direction")}<label>${role === "freight" ? "Amount per cargo" : "Rate per gross energy unit"}<input id="lng-${role}Amount" inputmode="decimal"></label><label>Payment date<input id="lng-${role}At" type="date"></label></div></article>`).join("")}
 <div class="schedule-actions"><button id="lng-preview" type="submit">Preview cargo</button><button id="lng-book-submit" type="button" disabled>Book reviewed cargo</button></div></form>
 <section id="lng-pending" hidden><h3>Submission awaiting confirmation</h3><p>The original request is retained. Check its status or retry it.</p><button id="lng-check" type="button">Check original status</button><button id="lng-retry" type="button">Retry original request</button></section><p id="lng-receipt" role="status"></p></section>
 <section id="lng-result" class="card" hidden><h3 id="lng-result-title"></h3><dl id="lng-terms"></dl><p id="lng-total"></p><div id="lng-sides" class="table-wrap"></div></section>
 <section id="lng-book-directory" class="card"><h3>Physical LNG bookings</h3><button id="lng-refresh" type="button">Refresh bookings</button><div id="lng-directory" class="table-wrap"></div></section>`;
  const get = <T extends HTMLElement = HTMLElement>(key: string) =>
    root.querySelector<T>("#lng-" + key)!;
  get("cargo-side").before(
    sideNavigation("Cargo Sides", [
      { label: "Physical cargo", target: get("cargo-side") },
      { label: "Fixed consideration", target: get("cash-side") },
    ]),
  );

  const input = (key: string) => get<HTMLInputElement | HTMLSelectElement>(key),
    val = (key: string) => input(key).value;
  const times = Object.fromEntries(
    dates.map((k) => [
      k,
      k === "paymentAt"
        ? paymentDateInput(get<HTMLInputElement>(k))
        : zonedInput(get<HTMLInputElement>(k), o.zone, o.api),
    ]),
  ) as Record<(typeof dates)[number], ReturnType<typeof zonedInput>>;
  for (const [key, tag, kind] of [
    ["cargo-side", "LNG", "gas"],
    ["cash-side", "Price", "cash"],
  ] as const) {
    const card = get(key);
    decorateSideCard(card, card.querySelector("h3")!, tag, kind);
  }
  const deck = document.createElement("div");
  deck.className = "entry-side-deck";
  get("cargo-side").before(deck);
  deck.append(
    get("cargo-side"),
    get("cash-side"),
    get("freight-side"),
    get("handling-side"),
  );
  prepareSideDeck(deck);
  const row = (...keys: string[]) =>
    keys.map((key) => input(key).closest("label")!);
  const parameters = get("cargo-side").querySelector<HTMLElement>("fieldset")!,
    conversion = get("cargo-side").querySelector<HTMLElement>(
      '[aria-label="Quantity conversion"]',
    )!;
  alignSideCard(get("cargo-side"), {
    direction: row("direction"),
    start: row("loadFrom", "loadTo"),
    end: row("dischargeFrom", "dischargeTo"),
    product: [parameters, ...row("profile")],
    quantity: [
      ...row("quantityCode", "quantityUnit"),
      conversion,
      ...row("conversionCode", "quantity"),
    ],
  });
  alignSideCard(get("cash-side"), {
    direction: row("considerationDirection"),
    price: row("fixedPrice"),
    payment: row("paymentAt"),
  });
  deck.parentElement!.after(input("book").closest("fieldset")!);
  let catalog: Catalog | undefined,
    reviewed: Record<string, unknown> | undefined,
    epoch = 0,
    referenceEpoch = 0,
    dirty = false,
    owner = o.actor(),
    zone = o.zone(),
    shown:
      | { value: Value; title: string; terms: Record<string, unknown> }
      | undefined,
    rows: DirectoryRow[] | undefined;
  const calendarControls = ["cargo-side", "cash-side"].map((key, index) => {
    const calendar = sideCalendar({
      zone: o.zone,
      id: index ? "lng-consideration-calendar" : "lng-delivery-calendar",
      choices: () => referenceCalendarChoices(catalog?.sideCalendars ?? []),
      purposes: () => ({
        delivery: true,
        observation: false,
        payment: index === 1,
      }),
      changed: invalidate,
    });
    get(key).append(calendar.element);
    return calendar;
  });
  const feeRoles = ["freight", "handling"] as const;
  const feeDates = Object.fromEntries(
    feeRoles.map((role) => [
      role,
      paymentDateInput(get<HTMLInputElement>(role + "At")),
    ]),
  ) as Record<(typeof feeRoles)[number], ReturnType<typeof paymentDateInput>>;
  const feeCalendars = feeRoles.map((role) => {
    const calendar = sideCalendar({
      zone: o.zone,
      id: "lng-" + role + "-calendar",
      choices: () => referenceCalendarChoices(catalog?.sideCalendars ?? []),
      purposes: () => ({ delivery: true, observation: false, payment: true }),
      changed: invalidate,
    });
    get(role + "-side").append(calendar.element);
    return calendar;
  });
  const certified = () => val("profile") === certifiedLngProfile;
  const feeEnabled = (role: string) =>
    certified() && [role, "both"].includes(val("feeChoice"));
  const pending = new PendingCommand(
    (code) =>
      isCalendarAuthoringRefusal(code) ||
      (!!code &&
        (code.startsWith("lng_") ||
          ["access_denied", "request_format", "trade_party"].includes(code))),
  );
  const transport = actorTransport<RequestCommand>(
    () => "physical-lng-request:" + o.actor(),
    () => sessionStorage,
  );
  const context = () => ({
    ...o.source(),
    convention: lngConvention,
    knowledgeMode: "current",
  });
  const conversionMode = () =>
    root.querySelector<HTMLInputElement>('input[name="lng-conversion"]:checked')
      ?.value ?? "";
  const selectedPhysical = () =>
    lngSelection(Object.fromEntries(lngPhysicalFields.map((k) => [k, val(k)])));
  const physical = () => {
    const selected = selectedPhysical();
    if (!catalog || !selected) throw Error("Choose every physical parameter.");
    return {
      referenceCatalogId: catalog.referenceCatalogId,
      referenceRevisionId: catalog.referenceRevisionId,
      ...selected,
    };
  };
  function options(
    key: string,
    values: { value: string; label: string }[],
    selected = "",
  ) {
    const n = get<HTMLSelectElement>(key);
    n.replaceChildren(
      new Option("Choose…", ""),
      ...distinctChoices(values).map((v) => new Option(v.label, v.value)),
    );
    n.value = values.some((v) => v.value === selected) ? selected : "";
  }
  function details(key: string, values: [string, string][]) {
    get(key).replaceChildren(
      ...values.flatMap(([label, value]) => {
        const dt = document.createElement("dt"),
          dd = document.createElement("dd");
        dt.textContent = label;
        dd.textContent = value;
        return [dt, dd];
      }),
    );
  }
  function persist() {
    transport.write(pending.command);
  }
  function invalidate() {
    epoch++;
    dirty = true;
    reviewed = undefined;
    get("result").hidden = true;
    sync();
  }
  function clearSource() {
    referenceEpoch++;
    get("source").replaceChildren();
    get("price-unit").textContent = "";
    get("selection-note").textContent =
      "Choose each physical parameter and the discharge dates to derive the pricing source.";
  }
  function showSource(value: Source) {
    details("source", [
      ["Pricing source · derived", referenceName(value.curveName, value.curve)],
      ["Quote multiplier", value.quoteMultiplier],
    ]);
    get("price-unit").textContent =
      `${value.currency} / ${value.energyUnit} · multiplier ${value.quoteMultiplier}`;
    get("selection-note").textContent =
      "Pricing is derived from the maintained physical mapping.";
  }
  const current = (
    g: number,
    a: string,
    c: ReturnType<typeof context>,
    z: string,
  ) =>
    g === epoch &&
    a === o.actor() &&
    z === o.zone() &&
    JSON.stringify(c) === JSON.stringify(context());
  async function resolveReferences() {
    if (
      !catalog ||
      !selectedPhysical() ||
      !val("dischargeFrom") ||
      !val("dischargeTo")
    )
      return;
    const g = epoch,
      a = owner,
      c = context(),
      z = o.zone(),
      r = referenceEpoch,
      p = physical();
    try {
      const [dischargeFrom, dischargeTo] = await Promise.all([
        times.dischargeFrom.instant(),
        times.dischargeTo.instant(),
      ]);
      if (!current(g, a, c, z) || r !== referenceEpoch) return;
      const result = await o.api<Source>("lng/resolve", {
        ...c,
        physical: p,
        dischargeFrom,
        dischargeTo,
      });
      if (current(g, a, c, z) && r === referenceEpoch) showSource(result);
    } catch (error) {
      if (current(g, a, c, z) && r === referenceEpoch) {
        clearSource();
        get("selection-note").textContent = (error as Error).message;
      }
    }
  }
  function sync() {
    if (zone !== o.zone()) {
      zone = o.zone();
      clearSource();
      Object.values(times).forEach((t) => t.refresh());
      epoch++;
      reviewed = undefined;
      if (shown?.title.startsWith("Booked"))
        render(shown.value, shown.title, shown.terms);
      else get("result").hidden = true;
      if (rows) renderDirectory(rows);
    }
    root
      .querySelectorAll(".lng-zone")
      .forEach((n) => (n.textContent = o.zone()));
    const locked = o.busy() || !!pending.command || o.historical() || !catalog;
    for (const n of get("form").querySelectorAll<
      HTMLInputElement | HTMLSelectElement
    >("input,select"))
      n.disabled = locked;
    calendarControls.forEach((calendar) => calendar.sync(locked));
    get("certified-contract").hidden = !certified();
    for (const f of get("certified-contract").querySelectorAll<
      HTMLInputElement | HTMLSelectElement
    >("input,select")) {
      f.disabled = locked || !certified();
      f.required = certified();
    }
    feeRoles.forEach((role, index) => {
      const enabled = feeEnabled(role);
      get(role + "-side").hidden = !enabled;
      for (const f of get(role + "-side").querySelectorAll<
        HTMLInputElement | HTMLSelectElement
      >(".schedule-fields input,.schedule-fields select")) {
        f.disabled = locked || !enabled;
        f.required = enabled;
      }
      feeCalendars[index].sync(locked || !enabled);
    });
    for (const key of referenceFields)
      get<HTMLSelectElement>(key).disabled =
        locked || get<HTMLSelectElement>(key).options.length <= 1;
    input("conversionCode").disabled =
      locked ||
      conversionMode() !== "factor" ||
      get<HTMLSelectElement>("conversionCode").options.length <= 1;
    input("conversionCode").required = conversionMode() === "factor";
    get<HTMLButtonElement>("clear-references").disabled = locked;
    get<HTMLButtonElement>("preview").disabled = locked || !selectedPhysical();
    get<HTMLButtonElement>("book-submit").disabled =
      locked || !reviewed || !catalog?.canBook;
    get("pending").hidden = !pending.command;
    get<HTMLButtonElement>("check").disabled = o.busy() || !pending.command;
    get<HTMLButtonElement>("retry").disabled =
      o.busy() || !pending.command || o.historical() || !o.canBook();
    get<HTMLButtonElement>("refresh").disabled = o.busy() || !catalog;
  }
  function reset() {
    calendarControls.forEach((calendar) => calendar.reset());
    feeCalendars.forEach((calendar) => calendar.reset());
    Object.values(feeDates).forEach((date) => date.clear());
    epoch++;
    referenceEpoch++;
    owner = o.actor();
    catalog = undefined;
    reviewed = undefined;
    shown = undefined;
    rows = undefined;
    dirty = false;
    pending.command = restoreLngCommand(transport.read());
    get<HTMLFormElement>("form").reset();
    Object.values(times).forEach((t) => t.clear());
    zone = o.zone();
    for (const key of [
      "book",
      "entity",
      "party",
      "profile",
      ...referenceFields,
    ])
      options(key, []);
    for (const key of ["source", "terms", "sides", "directory"])
      get(key).replaceChildren();
    for (const key of ["receipt", "selection-note", "price-unit", "total"])
      get(key).textContent = "";
    get("result").hidden = true;
    sync();
  }
  async function request() {
    const entity = catalog?.legalEntities.find(
        (p) => JSON.stringify([p.id, p.revision]) === val("entity"),
      ),
      party = catalog?.counterparties.find(
        (p) => JSON.stringify([p.id, p.revision]) === val("party"),
      );
    if (!entity || !party || !catalog?.books.some((b) => b.id === val("book")))
      throw Error("Choose the book, legal entity and counterparty.");
    const g = epoch,
      a = owner,
      c = context(),
      z = o.zone(),
      p = physical(),
      profile = catalog.profiles.find((p) => p.code === val("profile"));
    const fields: LngFields = {
      loadFrom: val("loadFrom"),
      loadTo: val("loadTo"),
      dischargeFrom: val("dischargeFrom"),
      dischargeTo: val("dischargeTo"),
      paymentAt: val("paymentAt"),
      quantity: val("quantity"),
      quantityCode: val("quantityCode"),
      quantityUnit: val("quantityUnit"),
      conversionMode: conversionMode(),
      conversionCode: val("conversionCode"),
      direction: val("direction"),
      considerationDirection: val("considerationDirection"),
      fixedPrice: val("fixedPrice"),
    };
    const header = {
        bookId: val("book"),
        legalEntityId: entity.id,
        legalEntityRevision: entity.revision,
        counterpartyId: party.id,
        counterpartyRevision: party.revision,
      },
      incoterms = {
        edition: val("edition"),
        rule: val("rule"),
        namedPlace: val("namedPlace"),
      };
    const resolved = Object.fromEntries(
      await Promise.all(dates.map(async (k) => [k, await times[k].instant()])),
    ) as Pick<LngFields, (typeof dates)[number]>;
    if (!current(g, a, c, z))
      throw Error(
        "The trade context changed. Preview the current terms again.",
      );
    referenceEpoch++;
    const result = await o.api<Source>("lng/resolve", {
      ...c,
      physical: p,
      dischargeFrom: resolved.dischargeFrom,
      dischargeTo: resolved.dischargeTo,
    });
    if (!current(g, a, c, z))
      throw Error("The physical selections changed. Preview again.");
    showSource(result);
    let cash: LngCertifiedCash | undefined;
    if (certified()) {
      if (!val("feeChoice"))
        throw Error(
          "Choose the independent charges, including an explicit no-charge selection.",
        );
      cash = {
        billableStage: val("billableStage"),
        quantityPolicy: val("quantityPolicy"),
        duePolicy: val("duePolicy"),
        correctionDuePolicy: val("correctionDuePolicy"),
        roundingPolicy: val("roundingPolicy"),
        titleClause: val("titleClause"),
        riskClause: val("riskClause"),
        fees: [],
      };
      for (const [index, role] of feeRoles.entries())
        if (feeEnabled(role))
          cash.fees.push({
            role,
            stage: val(role + "Stage"),
            basis: val(role + "Basis"),
            amount: val(role + "Amount"),
            direction: val(role + "Direction"),
            paymentAt: await feeDates[role].instant(),
            calendarPolicy: feeCalendars[index].read(),
          });
    }
    if (!current(g, a, c, z))
      throw Error("The cash terms changed. Preview again.");
    return {
      ...lngRequest(
        c,
        header,
        p,
        incoterms,
        profile,
        { ...fields, ...resolved },
        cash,
      ),
      deliveryCalendarPolicy: calendarControls[0].read(),
      considerationCalendarPolicy: calendarControls[1].read(),
    };
  }
  function render(value: Value, title: string, terms: Record<string, unknown>) {
    shown = { value, title, terms };
    get("result-title").textContent = title;
    get("total").textContent =
      `Contractual present value: ${value.presentValue} ${value.currency}`;
    const selected = terms.incoterms as {
        edition: string;
        rule: string;
        namedPlace: string;
      },
      p = terms.physical as Record<string, string>;
    details("terms", [
      [
        "Loading window",
        `${displayExactInstant(String(terms.loadFrom), o.zone())} to ${displayExactInstant(String(terms.loadTo), o.zone())} · exclusive`,
      ],
      [
        "Discharge window",
        `${displayExactInstant(String(terms.dischargeFrom), o.zone())} to ${displayExactInstant(String(terms.dischargeTo), o.zone())} · exclusive`,
      ],
      [
        "Loading terminal / custody",
        `${friendly(p.loadFacility)} / ${friendly(p.loadCustody)}`,
      ],
      [
        "Discharge terminal / custody",
        `${friendly(p.dischargeFacility)} / ${friendly(p.dischargeCustody)}`,
      ],
      [
        "Original quantity",
        `${terms.quantity} · ${friendly(terms.quantityUnit)}`,
      ],
      ["Gross discharge energy", `${value.energyQuantity} ${value.energyUnit}`],
      [
        "Mass-energy conversion",
        terms.conversionCode === null
          ? "Direct energy"
          : friendly(terms.conversionCode),
      ],
      [
        "Incoterms",
        `${friendly(selected.edition)} · ${friendly(selected.rule)} · ${friendly(selected.namedPlace)}`,
      ],
      [
        "Physical / cash direction",
        `${friendly(terms.direction)} / ${friendly(terms.considerationDirection)}`,
      ],
      ["Fixed price", String(terms.fixedPrice)],
      ["Payment date", displayPaymentDate(String(terms.paymentAt))],
      ["Profile", friendly(terms.profile)],
    ]);
    if (terms.certifiedCash) {
      const cash = terms.certifiedCash as LngCertifiedCash;
      for (const [name, value] of lngCashTerms(cash)) {
        const dt = document.createElement("dt"),
          dd = document.createElement("dd");
        dt.textContent = name;
        dd.textContent = value;
        get("terms").append(dt, dd);
      }
    }
    const table = document.createElement("table"),
      head = table.createTHead().insertRow();
    for (const label of ["Side", "Signed PV"]) {
      const th = document.createElement("th");
      th.textContent = label;
      head.append(th);
    }
    for (const side of value.sides) {
      const row = table.createTBody().insertRow();
      row.insertCell().textContent = friendly(side.role);
      row.insertCell().textContent = side.presentValue;
    }
    get("sides").replaceChildren(table);
    get("result").hidden = false;
  }
  async function open(tradeId: string) {
    const g = epoch,
      a = owner;
    const result = await o.api<{
      terms: Record<string, unknown>;
      valuation: Value;
      revision: number;
    }>("lng/editor", { context: context(), tradeId });
    if (g !== epoch || a !== o.actor()) return;
    reviewed = undefined;
    render(
      result.valuation,
      `Booked cargo · revision ${result.revision} · read only`,
      result.terms,
    );
    sync();
  }
  function renderDirectory(trades: DirectoryRow[]) {
    const table = document.createElement("table"),
      head = table.createTHead().insertRow();
    for (const label of [
      "Trade",
      "Book",
      "Product",
      "Loading / discharge",
      "Original quantity",
      "Voyage · " + o.zone(),
    ]) {
      const th = document.createElement("th");
      th.textContent = label;
      head.append(th);
    }
    const body = table.createTBody();
    for (const trade of trades) {
      const row = body.insertRow(),
        button = document.createElement("button");
      button.type = "button";
      button.className = "text-button";
      button.textContent = trade.tradeReference;
      button.onclick = () => void o.act(() => open(trade.tradeId));
      row.insertCell().append(button);
      for (const text of [
        displayName(trade.bookName),
        displayName(trade.productName),
        `${displayName(trade.loadFacilityName)} / ${displayName(trade.dischargeFacilityName)}`,
        `${trade.quantity} ${friendly(trade.quantityUnit)}`,
        `${displayExactInstant(trade.loadFrom, o.zone())} to ${displayExactInstant(trade.dischargeTo, o.zone())}`,
      ])
        row.insertCell().textContent = text;
    }
    get("directory").replaceChildren(table);
  }
  async function directory() {
    const g = epoch,
      a = owner,
      result = await o.api<{ trades: DirectoryRow[] }>(
        "lng/directory",
        context(),
      );
    if (g !== epoch || a !== o.actor()) return;
    rows = result.trades;
    renderDirectory(rows);
  }
  async function accept(
    receipt: Receipt,
    command: RequestCommand,
    actor: string,
  ) {
    if (
      actor !== o.actor() ||
      pending.command?.operationId !== command.operationId
    )
      return;
    if (
      receipt.operationId !== command.operationId ||
      typeof receipt.tradeId !== "string" ||
      typeof receipt.instrumentId !== "string" ||
      receipt.revision !== 1
    )
      throw Error(
        "The booking response could not be reconciled. Check the original status.",
      );
    pending.clear();
    persist();
    reviewed = undefined;
    dirty = false;
    get("receipt").textContent = `Cargo booked · revision ${receipt.revision}`;
    sync();
    const g = epoch;
    await open(receipt.tradeId);
    if (g !== epoch || actor !== o.actor()) return;
    await directory();
    if (g === epoch && actor === o.actor()) await o.onBooked?.(receipt.tradeId);
  }
  async function submit() {
    const command = pending.command,
      a = owner;
    if (!command || a !== o.actor())
      throw Error("The original request belongs to another identity.");
    const old = pending.sending();
    persist();
    sync();
    try {
      await accept(
        await o.api<Receipt>("lng/book", {
          ...command.body,
          operationId: command.operationId,
        }),
        command,
        a,
      );
    } catch (error) {
      if (
        a === o.actor() &&
        pending.command?.operationId === command.operationId
      ) {
        pending.failed((error as { code?: string }).code, old);
        persist();
      }
      throw error;
    } finally {
      sync();
    }
  }
  async function load() {
    reset();
    if (pending.command) {
      sync();
      return;
    }
    if (o.historical())
      throw Error("Return to working data to enter physical LNG cargo.");
    const g = epoch,
      a = owner;
    let result: Catalog;
    try {
      result = await o.api<Catalog>("lng/references", context());
    } catch (error) {
      if (
        g === epoch &&
        a === o.actor() &&
        (error as { code?: string }).code === "lng_reference_context"
      ) {
        get("selection-note").textContent =
          "Physical LNG reference data is not configured in this workspace yet. Configure an LNG delivery reference catalog before booking LNG cargoes.";
        sync();
        return;
      }
      throw error;
    }
    if (g !== epoch || a !== o.actor()) return;
    catalog = result;
    options(
      "book",
      result.books.map((b) => ({ value: b.id, label: displayName(b.name) })),
    );
    for (const [key, parties] of [
      ["entity", result.legalEntities],
      ["party", result.counterparties],
    ] as const)
      options(
        key,
        parties.map((p) => ({
          value: JSON.stringify([p.id, p.revision]),
          label: displayName(p.name),
        })),
      );
    const choices = lngChoices(result);
    for (const key of referenceFields) options(key, choices[key]);
    options(
      "profile",
      result.profiles.map((p) => ({
        value: p.code,
        label: referenceName(p.label, p.code),
      })),
    );
    cashChoices();
    clearSource();
    const missing = referenceFields.filter(
      (key) =>
        key !== "conversionCode" &&
        get<HTMLSelectElement>(key).options.length <= 1,
    );
    if (missing.length)
      get("selection-note").textContent =
        "Physical LNG reference data is incomplete in this workspace. Configure LNG products, terminals, custody points and Incoterms before booking.";
    sync();
    await directory();
  }
  function cashChoices() {
    const choices: Record<string, [string, string][]> = Object.fromEntries(
      Object.entries(lngCashCaptions)
        .filter(([key]) => key !== "basis")
        .map(([key, values]) => [key, Object.entries(values)]),
    );
    for (const role of feeRoles) {
      choices[role + "Stage"] = choices.billableStage;
      choices[role + "Direction"] = [
        ["pay", "Pay"],
        ["receive", "Receive"],
      ];
      choices[role + "Basis"] = [
        role === "freight"
          ? ["fixed_per_cargo", lngCashCaptions.basis.fixed_per_cargo]
          : ["certified_energy", lngCashCaptions.basis.certified_energy],
      ];
    }
    for (const [key, values] of Object.entries(choices))
      options(
        key,
        values.map(([value, label]) => ({ value, label })),
      );
  }
  const affectsSource = (target: EventTarget | null) =>
    target instanceof HTMLElement &&
    (
      [
        ...lngPhysicalFields,
        "dischargeFrom",
        "dischargeTo",
      ] as readonly string[]
    ).some((k) => target.id === "lng-" + k);
  get("form").oninput = (e) => {
    invalidate();
    if (affectsSource(e.target)) clearSource();
  };
  get("form").addEventListener("change", (e) => {
    invalidate();
    if (affectsSource(e.target)) {
      clearSource();
      void resolveReferences();
    }
    sync();
  });
  get("clear-references").onclick = () => {
    if (o.busy() || pending.command || !catalog) return;
    for (const key of referenceFields) input(key).value = "";
    invalidate();
    clearSource();
  };
  get<HTMLFormElement>("form").onsubmit = (e) => {
    e.preventDefault();
    void o.act(async () => {
      invalidate();
      const g = epoch,
        a = owner,
        body = await request();
      if (g !== epoch || a !== o.actor()) return;
      const result = await o.api<Value>("lng/preview", {
        ...body,
        operationId: crypto.randomUUID(),
      });
      if (g !== epoch || a !== o.actor()) return;
      reviewed = body;
      render(result, "Unbooked cargo preview", body);
      sync();
    });
  };
  get("book-submit").onclick = () =>
    void o.act(async () => {
      if (!reviewed)
        throw Error("Preview the exact current terms before booking.");
      pending.begin("lng/book", reviewed);
      persist();
      reviewed = undefined;
      await submit();
    });
  get("retry").onclick = () => void o.act(submit);
  get("check").onclick = () =>
    void o.act(async () => {
      const command = pending.command,
        a = owner;
      if (!command) return;
      const result = await o.api<Receipt | { found: false }>("lng/status", {
        operationId: command.operationId,
      });
      if (
        a !== o.actor() ||
        pending.command?.operationId !== command.operationId
      )
        return;
      if ("tradeId" in result) await accept(result, command, a);
      else
        get("receipt").textContent =
          "No completed booking found. Retry the original request.";
    });
  get("refresh").onclick = () => void o.act(directory);
  return {
    load,
    inspect: async (trade: string) => {
      await load();
      await open(trade);
    },
    reset,
    sync,
    pending: () => !!pending.command,
    unsaved: () => dirty || !!reviewed || !!pending.command,
  };
}
