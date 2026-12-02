import { displayName, friendly, distinctChoices } from "./market-view.js";
import { zonedField } from "./user-time.js";
import { userTime, valueDate } from "./user-time-display.js";
import {
  actorTransport,
  PendingCommand,
  type RequestCommand,
} from "./pending-command.js";
import {
  amountText,
  prepareAmountDisplay,
  rationalText,
} from "./amount-display.js";
import {
  operatingQuoteLabel,
  operatingContractLabel,
} from "./operating-price-labels.js";
import {
  operatingPrice,
  type OperatingPriceContract,
} from "./structured-power-model.js";
import {
  mountFieldGroupLayout,
  type FieldGroupLayout,
} from "./field-group-layout.js";
import {
  requireBoundInstrumentSides,
  renderInstrumentSides,
  type InstrumentSideGroup,
} from "./instrument-sides.js";

type Api = <T>(path: string, body?: unknown) => Promise<T>;
type Party = { id: string; revision: number; name: string };
type Context = {
  snapshotId: string;
  convention: string;
  knowledgeMode: string;
  contextId?: string;
};
type Assignment = Pick<
  OperatingPriceContract,
  "curveCode" | "curveName" | "priceUnitLabel" | "deliveryFrom" | "deliveryTo"
> & {
  code: string;
  productCode: string;
  vintageFrom: string;
  vintageTo: string;
  quantityCode: string;
  currencyCode: string;
  label: string;
};
type Catalog = {
  ownerId: string;
  snapshotId: string;
  contextId: string;
  knownAt: string;
  definitionRevisionId: string;
  assignments: Assignment[];
  quotes: {
    code: string;
    label: string;
    quantityCode: string;
    currencyCode: string;
    multiplier?: string;
  }[];
  priceContracts: OperatingPriceContract[];
  fieldLayout: FieldGroupLayout;
  paymentImplementation: string;
  calendarImplementation: string;
  convention: string;
  books: { id: string; name: string }[];
  legalEntities: Party[];
  counterparties: Party[];
  canBook: boolean;
};
type Exact = { numerator: string; denominator: string };
type Side = {
  name: string;
  coefficient: string;
  grossValue: Exact;
  contribution: Exact;
  rows: {
    interval: { start: string; end: string };
    paymentAt: string;
    valueTiming: "Instant" | "UtcPaymentDay";
    quantity: Exact;
    price: Exact & { unit: unknown };
    priceUnitLabel: string;
    amount: Exact;
  }[];
};
type Preview = {
  snapshotId: string;
  contextId: string;
  knownAt: string;
  convention: string;
  productCode: string;
  vintageFrom: string;
  vintageTo: string;
  deliveryFrom: string;
  deliveryTo: string;
  quantity: Exact;
  valuation: {
    measure: string;
    perspective: string;
    currency: { code: string };
    value: Exact;
    sides: Side[];
  };
  limitations: string[];
};
type Receipt = {
  operationId: string;
  tradeId: string;
  revision: number;
  tradeReference: string;
  changed: boolean;
};
type Saved = {
  tradeId: string;
  instrumentId: string;
  revision: number;
  tradeReference: string;
  sides: {
    slot: number;
    name: string;
    coefficient: string;
    scheduleId: string;
  }[];
  sideGroups: InstrumentSideGroup[];
};
export type RecForwardOptions = {
  api: Api;
  act: (work: () => Promise<void>) => Promise<void>;
  busy: () => boolean;
  identity: () => string;
  snapshots: () => { id: string; label: string }[];
  context: (snapshotId: string) => Context;
  zone: () => string;
  changed: () => void;
  booked?: (id: string) => Promise<void>;
  openTrade?: (id: string, revision: number) => Promise<void>;
};

// A qualified certificate forward is its own trade and delivery obligation.
// Booking this ticket never creates certificate ownership or registry evidence.
export function setupRecForward(host: HTMLElement, o: RecForwardOptions) {
  const el = <K extends keyof HTMLElementTagNameMap>(tag: K, text?: string) => {
    const n = document.createElement(tag);
    if (text !== undefined) n.textContent = text;
    return n;
  };
  const field = (parent: HTMLElement, title: string, n: HTMLElement) => {
    const label = el("label", title);
    label.append(n);
    parent.append(label);
    return n;
  };
  const select = (parent: HTMLElement, title: string) => {
    const n = field(parent, title, el("select")) as HTMLSelectElement;
    n.required = true;
    return n;
  };
  const input = (parent: HTMLElement, title: string, type = "text") => {
    const n = field(parent, title, el("input")) as HTMLInputElement;
    n.type = type;
    n.required = true;
    n.autocomplete = "off";
    return n;
  };
  const choices = (
    n: HTMLSelectElement,
    rows: { value: string; label: string }[],
    selected = "",
  ) => {
    n.replaceChildren(
      new Option("Choose…", ""),
      ...distinctChoices(rows).map((row) => new Option(row.label, row.value)),
    );
    n.value = rows.some((row) => row.value === selected) ? selected : "";
  };
  const button = (
    parent: HTMLElement,
    title: string,
    run: () => Promise<void>,
  ) => {
    const n = el("button", title);
    n.type = "button";
    n.onclick = () => void o.act(run);
    parent.append(n);
    return n;
  };
  const note = (parent: HTMLElement, text: string) => {
    const n = el("p", text);
    n.className = "field-help";
    parent.append(n);
    return n;
  };
  const grid = (parent: HTMLElement) => {
    const n = el("div");
    n.className = "schedule-fields";
    parent.append(n);
    return n;
  };
  host.classList.add("rec-forward");
  host.setAttribute("data-own-controls", "");
  host.replaceChildren(el("h3", "Standalone REC forward"));
  note(
    host,
    "Choose the certificate product and generation-vintage valuation assignment explicitly. The physical market-value Side and consideration Side remain independent. A saved trade creates a delivery obligation; inventory evidence is recorded separately.",
  );
  const marketFields = grid(host),
    snapshot = select(marketFields, "REC financial market close");
  button(host, "Load REC trade choices", async () => loadCatalog());
  note(
    host,
    "This financial close is separate from the working REC inventory business date.",
  );
  const form = el("form"),
    fields = grid(form);
  host.append(form);
  const assignment = select(
      fields,
      "REC asset and generation-vintage assignment",
    ),
    deliveryFrom = input(fields, "REC delivery from"),
    deliveryTo = input(fields, "REC delivery exclusive end"),
    quantity = input(fields, "REC certificate quantity"),
    physical = select(fields, "REC physical direction"),
    consideration = select(fields, "REC consideration direction"),
    mode = select(fields, "REC consideration pricing"),
    quote = select(fields, "REC consideration quote"),
    price = input(fields, "REC consideration fixed price"),
    contract = select(fields, "REC consideration market contract");
  const fromTime = zonedField(deliveryFrom, o.zone, o.api),
    toTime = zonedField(deliveryTo, o.zone, o.api);
  quantity.inputMode = "numeric";
  const asset = note(
    form,
    "Choose the exact asset assignment; generation vintage comes from that assignment.",
  );
  note(
    form,
    "Delivery window must be one complete unstarted UTC day (00:00 UTC to next-day 00:00 UTC, strictly after the selected financial close) covered by the selected assignment’s price contract.",
  );
  choices(physical, [
    { value: "receive", label: "Receive qualified certificates" },
    { value: "deliver", label: "Deliver qualified certificates" },
  ]);
  choices(consideration, [
    { value: "pay", label: "Pay consideration" },
    { value: "receive", label: "Receive consideration" },
  ]);
  const payment = select(fields, "REC consideration payment convention"),
    days = input(
      fields,
      "REC payment calendar days after delivery month",
      "number",
    ),
    calendar = select(fields, "REC Side calendars"),
    discount = select(fields, "REC discounting");
  days.min = "0";
  days.step = "1";
  const book = select(fields, "REC trade book"),
    entity = select(fields, "REC legal entity"),
    party = select(fields, "REC counterparty"),
    tradeDate = input(fields, "REC trade date", "date"),
    convention = select(fields, "REC trade convention");
  const layoutControls = new Map(
    Object.entries({
      assignment,
      deliveryFrom,
      deliveryTo,
      quantity,
      physical,
      consideration,
      mode,
      quote,
      price,
      contract,
      payment,
      days,
      calendar,
      discount,
      book,
      entity,
      party,
      tradeDate,
      convention,
    }).map(([id, control]) => [id, control.parentElement!]),
  );
  const actions = el("div");
  actions.className = "schedule-actions";
  form.append(actions);
  const reviewButton = button(actions, "Review REC forward", async () =>
      reviewTrade(),
    ),
    bookButton = button(actions, "Book REC forward", async () => bookTrade());
  button(host, "New REC forward", async () => {
    if (bank().pending.command)
      throw Error(
        "Resolve the original REC trade command before starting another draft.",
      );
    newDraft();
  });
  const unsupported = el("input");
  unsupported.disabled = true;
  unsupported.placeholder = "Coming soon";
  field(host, "REC trade amendments · Coming soon", unsupported);
  const status = note(
    host,
    "Select a financial close and load its authorized trade choices.",
  );
  status.setAttribute("role", "status");
  const output = el("div");
  host.append(output);
  const recovery = el("div");
  host.append(recovery);
  const savedOutput = el("div");
  savedOutput.dataset.recSideComposition = "";
  host.append(savedOutput);
  let catalog: Catalog | undefined,
    review: { body: Record<string, unknown>; key: string } | undefined,
    saved: Saved | undefined,
    generation = 0,
    edited = false,
    completed = false,
    ids = { operationId: crypto.randomUUID(), tradeId: crypto.randomUUID() };
  type Bank = {
    pending: PendingCommand;
    transport: ReturnType<typeof actorTransport<RequestCommand>>;
  };
  const banks = new Map<string, Bank>();
  function bank() {
    const identity = o.identity();
    let result = banks.get(identity);
    if (!result) {
      const transport = actorTransport<RequestCommand>(
          () => `openetrm.rec-forward.${identity}`,
          () => sessionStorage,
        ),
        pending = new PendingCommand(
          (code) =>
            !!code &&
            !["request_failed", "response_unknown"].includes(code) &&
            !code.endsWith("_outcome_unknown"),
        );
      const previous = transport.read();
      if (
        previous?.path === "rec/trades/book" &&
        previous.operationId &&
        previous.body
      )
        pending.command = previous;
      result = { pending, transport };
      banks.set(identity, result);
    }
    return result;
  }
  function context() {
    if (!snapshot.value)
      throw Error("Choose the REC financial market close explicitly.");
    return o.context(snapshot.value);
  }
  const key = () => JSON.stringify([o.identity(), context()]);
  function invalidate() {
    generation++;
    review = undefined;
    output.replaceChildren();
    sync();
  }
  function selectedAssignment() {
    return catalog?.assignments.find((a) => a.code === assignment.value);
  }
  function priceChoices() {
    const selected = selectedAssignment(),
      rows =
        catalog?.quotes.filter(
          (q) => q.quantityCode === selected?.quantityCode,
        ) ?? [];
    choices(
      quote,
      rows.map((q) => ({ value: q.code, label: operatingQuoteLabel(q) })),
      quote.value,
    );
    const contracts =
      catalog?.priceContracts.filter(
        (c) => c.quantityCode === selected?.quantityCode,
      ) ?? [];
    choices(
      contract,
      contracts.map((c) => ({
        value: JSON.stringify([c.curveCode, c.contractId]),
        label: operatingContractLabel(c),
      })),
      contract.value,
    );
    choices(
      mode,
      [
        { value: "fixed", label: "Fixed agreed consideration" },
        ...(contracts.length
          ? [
              {
                value: "selected_contract_flat_v1",
                label: "Selected market contract applied flat",
              },
            ]
          : []),
      ],
      mode.value,
    );
    asset.textContent = selected
      ? `${friendly(selected.productCode)} · generation vintage ${selected.vintageFrom} through exclusive ${selected.vintageTo} · price contract covers ${selected.deliveryFrom} through exclusive ${selected.deliveryTo}.`
      : "Choose the exact asset assignment; generation vintage comes from that assignment.";
    showPrice();
  }
  function showPrice() {
    const fixed = mode.value === "fixed",
      market = mode.value === "selected_contract_flat_v1";
    for (const n of [quote, price]) {
      n.parentElement!.hidden = !fixed;
      n.disabled = !fixed;
    }
    contract.parentElement!.hidden = !market;
    contract.disabled = !market;
  }
  function terms(from: string, to: string) {
    const a = selectedAssignment();
    if (!catalog || !a)
      throw Error(
        "Choose the exact certificate product and vintage assignment.",
      );
    if (
      payment.value !== "monthly_calendar_unadjusted" ||
      calendar.value !== "not_applicable" ||
      discount.value !== "undiscounted"
    )
      throw Error(
        "Select each explicit supported payment, calendar and discounting policy.",
      );
    return {
      definitionRevisionId: catalog.definitionRevisionId,
      assignmentCode: a.code,
      productCode: a.productCode,
      vintageFrom: a.vintageFrom,
      vintageTo: a.vintageTo,
      deliveryFrom: from,
      deliveryTo: to,
      quantity: quantity.value,
      physicalDirection: physical.value,
      considerationDirection: consideration.value,
      consideration: operatingPrice(
        mode.value,
        quote.value,
        price.value,
        catalog.priceContracts.find(
          (c) => JSON.stringify([c.curveCode, c.contractId]) === contract.value,
        ) ?? null,
      ),
      paymentRule: {
        frequency: "monthly",
        rule: "days_after_period_end",
        days: Number(days.value),
        dayOfMonth: null,
        dayBasis: "calendar_days",
        shortMonth: null,
        adjustment: "unadjusted",
        calendar: null,
        implementation: catalog.paymentImplementation,
      },
      calendarPolicy: {
        implementation: catalog.calendarImplementation,
        delivery: { applicable: false, calendar: null },
        observation: { applicable: false, calendar: null },
        payment: { applicable: false, calendar: null },
      },
      discounting: false,
    };
  }
  async function request() {
    if (!form.reportValidity())
      throw Error("Complete the exact REC trade terms and booking parties.");
    if (!catalog || convention.value !== catalog.convention)
      throw Error("Select the offered REC trade convention.");
    const e = catalog.legalEntities.find(
        (p) => JSON.stringify([p.id, p.revision]) === entity.value,
      ),
      c = catalog.counterparties.find(
        (p) => JSON.stringify([p.id, p.revision]) === party.value,
      );
    if (!e || !c) throw Error("Select the exact party revisions.");
    const token = generation,
      scope = key(),
      zone = o.zone(),
      [from, to] = await Promise.all([fromTime.instant(), toTime.instant()]);
    if (token !== generation || scope !== key() || zone !== o.zone())
      throw Error(
        "REC terms or context changed while resolving delivery times. Review again.",
      );
    return {
      context: context(),
      ...ids,
      ownerId: catalog.ownerId,
      bookId: book.value,
      tradeDate: tradeDate.value,
      legalEntityId: e.id,
      legalEntityRevision: e.revision,
      counterpartyId: c.id,
      counterpartyRevision: c.revision,
      terms: terms(from, to),
    };
  }
  async function reviewTrade() {
    if (completed)
      throw Error("Start a new REC forward before another booking.");
    const body = await request(),
      scope = key(),
      token = ++generation,
      result = await o.api<Preview>("rec/trades/preview", {
        context: body.context,
        terms: body.terms,
      });
    if (token !== generation || scope !== key()) return;
    await showValue(result, token, scope);
    if (token !== generation || scope !== key()) return;
    review = { body, key: scope };
    status.textContent =
      "Pricing review complete. Book records these exact terms and checks current booking authority and parties.";
    sync();
  }
  async function bookTrade() {
    if (!catalog?.canBook || !review)
      throw Error("Review an authorized REC forward first.");
    const body = await request();
    if (
      !review ||
      JSON.stringify(body) !== JSON.stringify(review.body) ||
      review.key !== key()
    ) {
      invalidate();
      throw Error("REC terms, parties or context changed. Review them again.");
    }
    const holder = bank();
    holder.pending.begin("rec/trades/book", body, () => ids.operationId);
    holder.transport.write(holder.pending.command);
    await send(holder);
  }
  async function send(holder: Bank) {
    const command = holder.pending.command;
    if (!command) return;
    const owner = o.identity(),
      scope = JSON.stringify([o.identity(), snapshot.value]),
      body = command.body as { context: Context },
      previous = holder.pending.sending();
    holder.transport.write(holder.pending.command);
    sync();
    try {
      const receipt = await o.api<Receipt>(command.path, command.body);
      holder.pending.clear();
      holder.transport.write(undefined);
      if (
        owner !== o.identity() ||
        scope !== JSON.stringify([o.identity(), snapshot.value])
      )
        return;
      completed = true;
      edited = false;
      review = undefined;
      await readSaved(receipt, body.context);
      await o.booked?.(receipt.tradeId);
      status.textContent = receipt.changed
        ? "REC forward saved. It creates no inventory holding."
        : "The same REC forward was already saved.";
    } catch (error) {
      holder.pending.failed((error as { code?: string }).code, previous);
      holder.transport.write(holder.pending.command);
      throw error;
    } finally {
      sync();
      o.changed();
    }
  }
  button(recovery, "Check REC trade command", async () => {
    const holder = bank(),
      command = holder.pending.command;
    if (!command) return;
    const owner = o.identity(),
      body = command.body as { ownerId: string; context: Context },
      receipt = await o.api<Receipt | null>("rec/trades/status", {
        operationId: command.operationId,
        ownerId: body.ownerId,
      });
    if (receipt) {
      holder.pending.clear();
      holder.transport.write(undefined);
      if (owner !== o.identity()) return;
      completed = true;
      edited = false;
      review = undefined;
      await readSaved(receipt, body.context);
    } else
      status.textContent =
        "No committed receipt is visible. Retry the original REC trade command.";
    sync();
    o.changed();
  });
  button(recovery, "Retry REC trade command", async () => send(bank()));
  const reprice = button(host, "Reprice saved REC forward", async () => {
    if (!saved) throw Error("Read a saved REC forward first.");
    const scope = key(),
      token = ++generation,
      result = await o.api<Preview>("rec/trades/valuation", {
        context: context(),
        tradeId: saved.tradeId,
        revision: saved.revision,
      });
    if (token === generation && scope === key())
      await showValue(result, token, scope);
  });
  const open = button(host, "Open REC forward in Blotter", async () => {});
  open.onclick = () => {
    if (saved && o.openTrade) void o.openTrade(saved.tradeId, saved.revision);
  };
  async function readSaved(
    receipt: Pick<Receipt, "tradeId" | "revision">,
    selectedContext = context(),
  ) {
    const owner = o.identity(),
      token = ++generation,
      result = await o.api<Saved>("rec/trades/get", {
        context: selectedContext,
        tradeId: receipt.tradeId,
        revision: receipt.revision,
      });
    if (token !== generation || owner !== o.identity()) return;
    if (
      result.tradeId !== receipt.tradeId ||
      result.revision !== receipt.revision
    )
      throw Error("The saved REC trade does not match its receipt.");
    const groups = requireBoundInstrumentSides(
      result.sideGroups,
      result.instrumentId,
    );
    saved = result;
    savedOutput.replaceChildren(
      el("h4", `${result.tradeReference} · revision ${result.revision}`),
    );
    renderInstrumentSides(savedOutput, groups, {
      zone: o.zone(),
      retained: true,
    });
    sync();
  }
  async function showValue(result: Preview, token: number, scope: string) {
    if (
      result.snapshotId !== snapshot.value ||
      result.convention !== "rec_forward_v1"
    )
      throw Error(
        "The REC valuation does not match this financial close and product contract.",
      );
    const value = result.valuation;
    await prepareAmountDisplay(
      {
        presentValue: value.value,
        quantity: result.quantity,
        sides: value.sides.map((s) => ({
          presentValue: s.grossValue,
          contribution: s.contribution,
          rows: s.rows.map((r) => ({
            quantity: r.quantity,
            price: r.price,
            cashAmount: r.amount,
          })),
        })),
      },
      (body) => o.api<string[]>("amounts/display", body),
    );
    if (token !== generation || scope !== key()) return;
    const text = (v: Exact, kind: "money" | "price" | "quantity") =>
      amountText(rationalText(v) ?? "Unavailable", kind);
    output.replaceChildren(
      el(
        "h4",
        `${friendly(value.measure)} · ${text(value.value, "money")} ${value.currency.code}`,
      ),
    );
    note(output, "").append(
      userTime(
        result.knownAt,
        o.zone(),
        `${friendly(result.productCode)} · vintage ${result.vintageFrom} through exclusive ${result.vintageTo} · ${text(result.quantity, "quantity")} native certificates · known at `,
      ),
    );
    table(
      output,
      ["Side", "Sign", "Gross value", "Signed contribution"],
      value.sides.map((s) => [
        s.name.replace(/_/g, " "),
        s.coefficient,
        text(s.grossValue, "money"),
        text(s.contribution, "money"),
      ]),
    );
    for (const side of value.sides) {
      const details = el("details");
      details.append(
        el("summary", `${side.name.replace(/_/g, " ")} · gross Side schedule`),
      );
      table(
        details,
        [
          "From",
          "Exclusive end",
          side.name === "physical_delivery" ? "Delivery value" : "Payment date",
          "Quantity",
          "Price",
          "Gross amount",
        ],
        side.rows.map((r) => [
          userTime(r.interval.start, o.zone()),
          userTime(r.interval.end, o.zone()),
          valueDate(r.paymentAt, r.valueTiming, o.zone()),
          text(r.quantity, "quantity"),
          text(r.price, "price") + " " + r.priceUnitLabel,
          text(r.amount, "money"),
        ]),
      );
      output.append(details);
    }
    for (const limitation of result.limitations) note(output, limitation);
  }
  function table(
    parent: HTMLElement,
    headers: string[],
    rows: (string | HTMLElement)[][],
  ) {
    const wrap = el("div");
    wrap.className = "table-wrap";
    const table = el("table"),
      head = el("tr");
    for (const title of headers) head.append(el("th", title));
    table.append(head);
    for (const values of rows) {
      const row = el("tr");
      for (const value of values) {
        const cell = el("td");
        cell.append(value);
        row.append(cell);
      }
      table.append(row);
    }
    wrap.append(table);
    parent.append(wrap);
  }
  async function loadCatalog() {
    const selected = context(),
      scope = key(),
      token = ++generation,
      result = await o.api<Catalog>("rec/trades/catalog", {
        context: selected,
      });
    if (token !== generation || scope !== key()) return;
    if (
      result.snapshotId !== selected.snapshotId ||
      !result.contextId ||
      result.convention !== "rec_forward_v1"
    )
      throw Error(
        "The REC catalog does not match the selected financial close.",
      );
    mountFieldGroupLayout(fields, result.fieldLayout, layoutControls);
    catalog = result;
    choices(
      assignment,
      result.assignments.map((a) => ({
        value: a.code,
        label: `${friendly(a.productCode)} · generation vintage ${a.vintageFrom} through exclusive ${a.vintageTo} · ${operatingContractLabel(a)}`,
      })),
    );
    choices(
      book,
      result.books.map((b) => ({ value: b.id, label: displayName(b.name) })),
    );
    for (const [control, rows] of [
      [entity, result.legalEntities],
      [party, result.counterparties],
    ] as const)
      choices(
        control,
        rows.map((p) => ({
          value: JSON.stringify([p.id, p.revision]),
          label: `${displayName(p.name)} · revision ${p.revision}`,
        })),
      );
    choices(payment, [
      {
        value: "monthly_calendar_unadjusted",
        label: "Monthly, calendar days after period end; unadjusted",
      },
    ]);
    choices(calendar, [
      {
        value: "not_applicable",
        label:
          "Delivery, observation and payment calendars explicitly not applicable",
      },
    ]);
    choices(discount, [
      { value: "undiscounted", label: "Explicitly undiscounted" },
    ]);
    choices(convention, [
      {
        value: result.convention,
        label: "Qualified REC forward; inventory evidence separate",
      },
    ]);
    priceChoices();
    invalidate();
    status.replaceChildren(
      userTime(
        result.knownAt,
        o.zone(),
        `REC financial close ${snapshot.selectedOptions[0]?.textContent ?? "Selected close"} · catalog known at `,
        ".",
      ),
    );
    sync();
  }
  function newDraft() {
    form.hidden = false;
    generation++;
    ids = { operationId: crypto.randomUUID(), tradeId: crypto.randomUUID() };
    completed = false;
    edited = false;
    review = undefined;
    saved = undefined;
    form.reset();
    fromTime.clear();
    toTime.clear();
    output.replaceChildren();
    savedOutput.replaceChildren();
    priceChoices();
    status.textContent =
      "New REC forward: select every commercial and booking term explicitly.";
    sync();
    o.changed();
  }
  assignment.onchange = () => {
    priceChoices();
    invalidate();
  };
  mode.onchange = () => {
    showPrice();
    invalidate();
  };
  form.oninput = form.onchange = () => {
    edited = true;
    invalidate();
    o.changed();
  };
  form.onsubmit = (e) => e.preventDefault();
  snapshot.onchange = () => {
    catalog = undefined;
    resetFields();
    invalidate();
    o.changed();
  };
  function resetFields() {
    for (const n of [
      assignment,
      quote,
      contract,
      mode,
      payment,
      calendar,
      discount,
      book,
      entity,
      party,
      convention,
    ])
      n.replaceChildren();
    form.reset();
    fromTime.clear();
    toTime.clear();
    showPrice();
  }
  function load() {
    const selected = snapshot.value;
    choices(
      snapshot,
      o.snapshots().map((row) => ({ value: row.id, label: row.label })),
      selected,
    );
    sync();
  }
  function sync() {
    host.inert = o.busy();
    const pending = !!bank().pending.command;
    recovery.hidden = !pending;
    reviewButton.disabled = !catalog || pending || completed;
    bookButton.disabled = !catalog?.canBook || !review || pending || completed;
    reprice.disabled = !saved || !snapshot.value;
    open.disabled = !saved || !o.openTrade;
  }
  function reset() {
    form.hidden = false;
    generation++;
    catalog = undefined;
    review = undefined;
    saved = undefined;
    edited = false;
    completed = false;
    ids = { operationId: crypto.randomUUID(), tradeId: crypto.randomUUID() };
    snapshot.replaceChildren();
    resetFields();
    output.replaceChildren();
    savedOutput.replaceChildren();
    asset.textContent =
      "Choose an exact certificate asset and vintage assignment.";
    status.textContent = "Choose the independent REC financial close.";
    sync();
  }
  showPrice();
  sync();
  return {
    root: host,
    load,
    reset,
    sync,
    begin: async (snapshotId: string) => {
      reset();
      load();
      if (![...snapshot.options].some((option) => option.value === snapshotId))
        throw Error("The selected Blotter close is unavailable for REC entry.");
      snapshot.value = snapshotId;
      await loadCatalog();
    },
    inspect: async (snapshotId: string, id: string, revision: number) => {
      reset();
      load();
      if (![...snapshot.options].some((option) => option.value === snapshotId))
        throw Error("The explicit saved-trade financial close is unavailable.");
      snapshot.value = snapshotId;
      completed = true;
      form.hidden = true;
      await readSaved({ tradeId: id, revision });
    },
    unsaved: () => edited || !!bank().pending.command,
    unconfirmed: () => !!bank().pending.command,
  };
}
